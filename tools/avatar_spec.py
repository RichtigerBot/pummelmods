"""Create the build spec (JSON) for the Blender conversion from a VRChat Unity project.

Usage: python3 avatar_spec.py avatars/split.json out/split_spec.json
Reads the Unity project only.
"""
from __future__ import annotations

import functools
import json
import os
import re
import sys

from toon_params import IDENTITY_ST, Props, alpha, decals, toon_params
from unity_assets import (Clip, Controller, GuidIndex, Material, discarded_tiles, expression_defaults, textures_by_name,
                          fully_dissolved, load_unity_yaml, prefab_renderer_overrides, read_guid)


def material_values(mat: Material, renderer_anim: dict[str, float]) -> dict[str, float]:
    """Material floats after applying the animator values (only properties the material has)."""
    floats = dict(mat.floats)
    for prop, v in renderer_anim.items():
        if prop in floats:
            floats[prop] = v
    return floats


def pick(floats: dict[str, float], base: str, suffix: str | None) -> float:
    """Poiyomi renames animated properties (base_suffix). Renamed variant first."""
    if suffix and f"{base}_{suffix}" in floats:
        return floats[f"{base}_{suffix}"]
    return floats.get(base, 0.0)


def name_suffix(material_name: str | None) -> str | None:
    """Poiyomi's default suffix for renamed (animated) properties: the material name without special characters
    ("Hair 2" -> _DecalBlendAlpha_Hair2)."""
    return re.sub(r"[^A-Za-z0-9]", "", material_name or "") or None


def suffix_of(floats: dict[str, float], material_name: str | None = None) -> str | None:
    """Suffix of the renamed Poiyomi properties. Copied materials keep the renamed values of their originals
    (Hair, Hair1, Hair2 …): the suffix from the material's own name wins when the material has it."""
    own = name_suffix(material_name)
    if own and any(k.endswith("_" + own) for k in floats):
        return own
    for k in floats:
        if k.startswith("_UDIMDiscardRow") or k.startswith("_MainHueShift_") or k.startswith("_DissolveAlpha_"):
            parts = k.split("_")
            # _UDIMDiscardRow0_2_Hoodie -> ['', 'UDIMDiscardRow0', '2', 'Hoodie']
            if k.startswith("_UDIMDiscardRow") and len(parts) >= 4:
                return "_".join(parts[3:])
            if k.startswith(("_MainHueShift_", "_DissolveAlpha_")):
                return k.split("_", 2)[2]
    return None


def animated_suffix(floats: dict[str, float], renderer_anim: dict[str, float], material_name: str | None = None) -> str | None:
    """Suffix of the renamed Poiyomi properties the FX controller animates on this material (…_Hair1), if any.
    Several materials on one renderer each carry the others' renamed values: the material's own name decides."""
    own = name_suffix(material_name)
    found = [prop for prop in renderer_anim if prop in floats]
    if own and any(prop.endswith("_" + own) for prop in found):
        return own
    for prop in found:
        sfx = suffix_of({prop: 0.0})
        if sfx:
            return sfx
    return None


def mesh_active(anim: dict, mesh: str) -> bool:
    """False if the FX state switches the renderer's object off (m_IsActive) or disables the renderer (m_Enabled).
    Animation paths are relative to the avatar root; the mesh object is matched by its name."""
    for (path, attr), v in anim.items():
        if attr in ("m_IsActive", "m_Enabled") and v < 0.5 and (path == mesh or path.endswith("/" + mesh)):
            return False
    return True


def slot_entry(mat_path: str, mat: Material, renderer_anim: dict[str, float], idx: GuidIndex) -> dict:
    floats = material_values(mat, renderer_anim)
    name = mat.name or os.path.basename(mat_path)[:-4]
    anim_sfx = animated_suffix(floats, renderer_anim, name)
    sfx = anim_sfx or suffix_of(floats, name)
    hue = 0.0
    if pick(floats, "_MainHueShiftToggle", sfx) >= 0.5:
        hue = pick(floats, "_MainHueShift", sfx) % 1.0
    tex = idx.get(mat.textures.get("_MainTex"))
    color = mat.colors.get("_Color", (1, 1, 1, 1))
    entry = {
        "unity_material": os.path.basename(mat_path),
        "texture": tex,
        "color": list(color),
        "hue_shift": round(hue, 4),
        "hidden": fully_dissolved(floats),
        "discard_uv": int(floats.get("_UDIMDiscardUV", 0)),
        "discard_tiles": [list(t) for t in discarded_tiles(floats, anim_sfx)],
        "toon": toon_params(floats, mat.colors, mat.textures, sfx, idx.get, mat.tex_st),
    }
    props = Props(floats, mat.colors, mat.textures, sfx, idx.get)
    entry.update(alpha(props, mat.tex_st))
    entry["cutout"] = entry["alpha_mode"] != "OPAQUE"  # texture alpha is used (exported with the image)
    # decals are baked into the main texture (blender_export.bake_decals); only where the main texture is not tiled
    found, skipped = decals(props, mat.tex_st)
    main_st = mat.tex_st.get("_MainTex", IDENTITY_ST)
    if found and any(abs(a - b) > 1e-6 for a, b in zip(main_st, IDENTITY_ST)):
        skipped, found = skipped + len(found), []
    if found:
        entry["decals"] = found
        entry["decal_mask"] = idx.get(mat.textures.get("_DecalMask"))
        entry["decal_mask_st"] = mat.tex_st.get("_DecalMask", IDENTITY_ST)
    if skipped:
        entry["decals_skipped"] = skipped
    return entry


def is_removed(fbx_mat: str, unity_name: str, cfg: dict) -> bool:
    """Parts removed via "hide_materials" in the avatar config (FBX or Unity material name)."""
    hide = {h.lower() for h in cfg.get("hide_materials", [])}
    return fbx_mat.lower() in hide or unity_name.lower() in hide


class SpecBuilder:
    """Builds specs for automatically generated configs (project_config.py). Keeps the parsed project files, so
    rebuilding after a toggle change (live 3D preview) only re-evaluates the controller."""

    def __init__(self, project: str):
        self.project = project
        self.idx = GuidIndex(project)
        self._yaml: dict[str, dict] = {}
        self._materials: dict[str, Material] = {}
        self._controllers: dict[str, Controller] = {}

    @functools.lru_cache(None)
    def clip(self, g):
        p = self.idx.get(g)
        return Clip.load(p) if p and p.endswith(".anim") else None

    def yaml(self, path: str) -> dict:
        if path not in self._yaml:
            self._yaml[path] = load_unity_yaml(path)
        return self._yaml[path]

    def material(self, path: str) -> Material:
        if path not in self._materials:
            self._materials[path] = Material.load(path)
        return self._materials[path]

    def controller(self, path: str) -> Controller:
        if path not in self._controllers:
            self._controllers[path] = Controller(self.yaml(path), self.clip)
        return self._controllers[path]

    @functools.lru_cache(None)
    def textures_near(self, folder: str) -> dict[str, str]:
        return textures_by_name(self.idx.paths.values(), folder)

    def build(self, cfg: dict) -> dict:
        params = expression_defaults(self.yaml(cfg["expressions"])) if cfg.get("expressions") else {}
        params.update(cfg.get("param_overrides", {}))
        anim = self.controller(cfg["fx"]).evaluate(params) if cfg.get("fx") else {}
        meshes = {}
        for mesh, rcfg in cfg["renderers"].items():
            renderer_anim = {a[len("material."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("material.")}
            shapes_by_name = {a[len("blendShape."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("blendShape.")}
            slots = {}
            for fbx_mat, mat_path in rcfg["materials"].items():
                removed = is_removed(fbx_mat, os.path.basename(mat_path or "")[:-4], cfg)
                if mat_path:
                    slots[fbx_mat] = slot_entry(mat_path, self.material(mat_path), renderer_anim, self.idx)
                elif removed:
                    slots[fbx_mat] = {"unity_material": None, "texture": None, "color": [1, 1, 1, 1], "hue_shift": 0.0,
                                      "hidden": True, "discard_uv": 0, "discard_tiles": [], "cutout": False, "toon": None}
                else:
                    continue  # no Unity material: Blender keeps the material from the FBX
                if removed:
                    slots[fbx_mat]["hidden"] = True
            meshes[mesh] = {"slots": slots, "blendshapes_by_index": rcfg.get("blendshapes_by_index", {}),
                            "blendshapes_by_name": shapes_by_name, "active": mesh_active(anim, mesh)}
        return {"name": cfg["name"], "fbx": cfg["fbx"], "params": params, "meshes": meshes,
                "remove_meshes": cfg.get("remove_meshes", []), "scale": cfg.get("scale", 1.0),
                # for materials kept from the FBX: find their textures by file name, like Unity does
                "textures_by_name": self.textures_near(os.path.dirname(cfg["fbx"]))}


def build_spec_project(cfg: dict) -> dict:
    """Build spec from an automatically generated config (project_config.py): paths are already resolved."""
    return SpecBuilder(cfg["project"]).build(cfg)


def build_spec(cfg: dict, cfg_dir: str) -> dict:
    if "project" in cfg:
        return build_spec_project(cfg)
    assets = cfg["assets"]
    root = os.path.join(assets, cfg.get("root", ""))
    idx = GuidIndex(root)
    fbx_guid = read_guid(os.path.join(assets, cfg["fbx"]) + ".meta")

    @functools.lru_cache(None)
    def clip(g):
        p = idx.get(g)
        return Clip.load(p) if p and p.endswith(".anim") else None

    ctrl = Controller(load_unity_yaml(os.path.join(assets, cfg["fx"])), clip)
    params = expression_defaults(load_unity_yaml(os.path.join(assets, cfg["expressions"])))
    params.update(cfg.get("param_overrides", {}))
    anim = ctrl.evaluate(params)

    overrides = prefab_renderer_overrides(load_unity_yaml(os.path.join(assets, cfg["prefab"])), fbx_guid)
    by_name_mat = {}
    for g, p in idx.paths.items():
        if p.endswith(".mat"):
            by_name_mat.setdefault(os.path.basename(p)[:-4], p)

    meshes = {}
    for mesh, rcfg in cfg["renderers"].items():
        ov = overrides.get(int(rcfg["file_id"]))
        if ov is None:
            raise SystemExit(f"No prefab override for {mesh} ({rcfg['file_id']})")
        renderer_anim = {a[len("material."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("material.")}
        shapes_by_name = {a[len("blendShape."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("blendShape.")}
        slot_mats = {i: idx.get(g) for i, g in ov.materials.items()}
        by_unity_name = {os.path.basename(p)[:-4]: p for p in slot_mats.values() if p}
        slots = {}
        for fbx_mat in rcfg["fbx_materials"]:
            unity_name = rcfg.get("alias", {}).get(fbx_mat, cfg.get("alias", {}).get(fbx_mat, fbx_mat))
            mat_path = by_unity_name.get(unity_name) or by_name_mat.get(unity_name)
            if not mat_path:
                raise SystemExit(f"Material for {mesh}/{fbx_mat} ({unity_name}) not found")
            slots[fbx_mat] = slot_entry(mat_path, Material.load(mat_path), renderer_anim, idx)
            if is_removed(fbx_mat, unity_name, cfg):
                slots[fbx_mat]["hidden"] = True
        meshes[mesh] = {
            "slots": slots,
            "blendshapes_by_index": {str(k): v for k, v in sorted(ov.blendshapes.items())},
            "blendshapes_by_name": shapes_by_name,
        }
    return {
        "name": cfg["name"],
        "fbx": os.path.join(assets, cfg["fbx"]),
        "params": params,
        "meshes": meshes,
        "remove_meshes": cfg.get("remove_meshes", []),
        "scale": cfg.get("scale", 1.0),
    }


def main(argv):
    cfg_path, out_path = argv[1], argv[2]
    with open(cfg_path, encoding="utf-8") as f:
        cfg = json.load(f)
    spec = build_spec(cfg, os.path.dirname(cfg_path))
    os.makedirs(os.path.dirname(out_path) or ".", exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(spec, f, ensure_ascii=False, indent=1)
    for mesh, m in spec["meshes"].items():
        vis = [n for n, s in m["slots"].items() if not s["hidden"]]
        print(f"{mesh}: {len(vis)}/{len(m['slots'])} materials visible; hidden tiles: "
              + ", ".join(f"{n}{s['discard_tiles']}" for n, s in m["slots"].items() if s["discard_tiles"]))


if __name__ == "__main__":
    main(sys.argv)
