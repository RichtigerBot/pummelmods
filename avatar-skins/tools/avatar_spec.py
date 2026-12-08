"""Create the build spec (JSON) for the Blender conversion from a VRChat Unity project.

Usage: python3 avatar_spec.py avatars/split.json out/split_spec.json
Reads the Unity project only.
"""
from __future__ import annotations

import functools
import json
import os
import sys

from toon_params import toon_params
from unity_assets import (Clip, Controller, GuidIndex, Material, discarded_tiles, expression_defaults,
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


def suffix_of(floats: dict[str, float]) -> str | None:
    for k in floats:
        if k.startswith("_UDIMDiscardRow") or k.startswith("_MainHueShift_") or k.startswith("_DissolveAlpha_"):
            parts = k.split("_")
            # _UDIMDiscardRow0_2_Hoodie -> ['', 'UDIMDiscardRow0', '2', 'Hoodie']
            if k.startswith("_UDIMDiscardRow") and len(parts) >= 4:
                return "_".join(parts[3:])
            if k.startswith(("_MainHueShift_", "_DissolveAlpha_")):
                return k.split("_", 2)[2]
    return None


def slot_entry(mat_path: str, mat: Material, renderer_anim: dict[str, float], idx: GuidIndex) -> dict:
    floats = material_values(mat, renderer_anim)
    sfx = suffix_of(floats)
    hue = 0.0
    if pick(floats, "_MainHueShiftToggle", sfx) >= 0.5:
        hue = pick(floats, "_MainHueShift", sfx) % 1.0
    tex = idx.get(mat.textures.get("_MainTex"))
    color = mat.colors.get("_Color", (1, 1, 1, 1))
    return {
        "unity_material": os.path.basename(mat_path),
        "texture": tex,
        "color": list(color),
        "hue_shift": round(hue, 4),
        "hidden": fully_dissolved(floats),
        "discard_uv": int(floats.get("_UDIMDiscardUV", 0)),
        "discard_tiles": [list(t) for t in discarded_tiles(floats)],
        "cutout": floats.get("_Mode", 0) >= 1,
        "toon": toon_params(floats, mat.colors, mat.textures, sfx, idx.get),
    }


def is_removed(fbx_mat: str, unity_name: str, cfg: dict) -> bool:
    """Parts removed via "hide_materials" in the avatar config (FBX or Unity material name)."""
    hide = {h.lower() for h in cfg.get("hide_materials", [])}
    return fbx_mat.lower() in hide or unity_name.lower() in hide


def build_spec_project(cfg: dict) -> dict:
    """Build spec from an automatically generated config (project_config.py): paths are already resolved."""
    idx = GuidIndex(cfg["project"])

    @functools.lru_cache(None)
    def clip(g):
        p = idx.get(g)
        return Clip.load(p) if p and p.endswith(".anim") else None

    params = expression_defaults(load_unity_yaml(cfg["expressions"])) if cfg.get("expressions") else {}
    params.update(cfg.get("param_overrides", {}))
    anim = Controller(load_unity_yaml(cfg["fx"]), clip).evaluate(params) if cfg.get("fx") else {}
    meshes = {}
    for mesh, rcfg in cfg["renderers"].items():
        renderer_anim = {a[len("material."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("material.")}
        shapes_by_name = {a[len("blendShape."):]: v for (p, a), v in anim.items() if p == mesh and a.startswith("blendShape.")}
        slots = {}
        for fbx_mat, mat_path in rcfg["materials"].items():
            removed = is_removed(fbx_mat, os.path.basename(mat_path or "")[:-4], cfg)
            if mat_path:
                slots[fbx_mat] = slot_entry(mat_path, Material.load(mat_path), renderer_anim, idx)
            elif removed:
                slots[fbx_mat] = {"unity_material": None, "texture": None, "color": [1, 1, 1, 1], "hue_shift": 0.0,
                                  "hidden": True, "discard_uv": 0, "discard_tiles": [], "cutout": False, "toon": None}
            else:
                continue  # no Unity material: Blender keeps the material from the FBX
            if removed:
                slots[fbx_mat]["hidden"] = True
        meshes[mesh] = {"slots": slots, "blendshapes_by_index": rcfg.get("blendshapes_by_index", {}),
                        "blendshapes_by_name": shapes_by_name}
    return {"name": cfg["name"], "fbx": cfg["fbx"], "params": params, "meshes": meshes,
            "remove_meshes": cfg.get("remove_meshes", []), "scale": cfg.get("scale", 1.0)}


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
        print(f"{mesh}: {len(vis)}/{len(m['slots'])} Materialien sichtbar; verborgene Kacheln: "
              + ", ".join(f"{n}{s['discard_tiles']}" for n, s in m["slots"].items() if s["discard_tiles"]))


if __name__ == "__main__":
    main(sys.argv)
