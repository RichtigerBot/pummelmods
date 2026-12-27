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

import vrcfury
from custom_shaders import GLASS_ALPHA, eye_texture, material_kind
from toon_params import IDENTITY_ST, Props, alpha, decals, rgba_levels, toon_params
from unity_assets import (Clip, Controller, GuidIndex, Material, expression_defaults, hidden_tiles, textures_by_name,
                          fully_dissolved, load_unity_yaml, prefab_renderer_overrides, read_guid)


def effective_anim(mat: Material, renderer_anim: dict[str, float], locked: bool = False) -> dict[str, float]:
    """Animated values that reach the material. An animation addresses every material of the renderer, but a locked
    Poiyomi shader only keeps the properties marked as animated ("_XAnimated": 1, or 2 = renamed "_X_<name>"), the rest
    are constants (Ember: the skin tone entry fades a decal of the skin, not the eye colour layer of the same name)."""
    tags = getattr(mat, "tags", None) or {}
    if "poiyomi" not in tags.get("OriginalShader", "").lower() or not (locked or "OptimizedShaderFolder" in tags):
        return renderer_anim
    marks = {k[:-len("Animated")]: v for k, v in tags.items() if k.endswith("Animated") and v in ("1", "2")}
    if not marks:
        return renderer_anim
    renamed = tuple(k + "_" for k, v in marks.items() if v == "2")

    def reaches(key):
        prop = key.partition(".")[0]
        return not prop.startswith("_") or marks.get(prop) == "1" or (renamed and prop.startswith(renamed))
    return {k: v for k, v in renderer_anim.items() if reaches(k)}


def material_values(mat: Material, renderer_anim: dict[str, float]) -> dict[str, float]:
    """Material floats after applying the animator values (only properties the material has)."""
    floats = dict(mat.floats)
    for prop, v in renderer_anim.items():
        if prop in floats:
            floats[prop] = v
    return floats


def material_colors(mat: Material, renderer_anim: dict[str, float]) -> dict[str, tuple]:
    """Material colours after applying animated components ("_DecalColor.r"; only colours the material has)."""
    colors = dict(mat.colors)
    for key, v in renderer_anim.items():
        prop, _, comp = key.rpartition(".")
        if prop in colors and comp in ("r", "g", "b", "a"):
            c = list(colors[prop]) + [1.0] * (4 - len(colors[prop]))
            c["rgba".index(comp)] = v
            colors[prop] = tuple(c)
    return colors


def pick(floats: dict[str, float], base: str, suffix: str | None) -> float:
    """Poiyomi renames animated properties (base_suffix). Renamed variant first."""
    if suffix and f"{base}_{suffix}" in floats:
        return floats[f"{base}_{suffix}"]
    return floats.get(base, 0.0)


def fully_clipped(floats: dict[str, float], suffix: str | None) -> bool:
    """Alpha cutoff above 1 in a non-opaque Poiyomi mode clips every pixel: creators hide clothes this way
    (FERN: _Cutoff_TShirt = 1.001). Opaque mode (_Mode 0) does not clip."""
    if pick(floats, "_Mode", suffix) < 0.5:
        return False
    return pick(floats, "_Cutoff", suffix) > 1.0


def color_adjust(floats: dict[str, float], suffix: str | None, tint=None) -> dict | None:
    """Poiyomi "Color Adjust" (gamma, saturation, brightness; Poiyomi 10+ also chromatize and tint, RGBA with the strength
    as alpha) if switched on and not neutral. Poiyomi 7 has no toggle; there the values count whenever they differ from
    neutral. Hue stays separate (hue_shift)."""
    def val(base, default):
        if suffix and f"{base}_{suffix}" in floats:
            return float(floats[f"{base}_{suffix}"])
        return float(floats.get(base, default))
    if any(k == "_MainColorAdjustToggle" or k.startswith("_MainColorAdjustToggle_") for k in floats) \
            and val("_MainColorAdjustToggle", 0) < 0.5:
        return None
    res = {}
    gamma, sat, br = val("_MainGamma", 1.0), val("_Saturation", 0.0), val("_MainBrightness", 0.0)
    if abs(gamma - 1) > 1e-3:
        res["gamma"] = round(gamma, 4)
    if abs(sat) > 1e-3:
        res["saturation"] = round(sat, 4)
    if abs(br) > 1e-3:
        res["brightness"] = round(br, 4)
    if abs(val("_MainChromatize", 0.0)) > 1e-3:
        res["chromatize"] = round(val("_MainChromatize", 0.0), 4)
    if tint and tint[3] > 1e-3:
        res["tint"] = [float(x) for x in tint]
    return res or None


def name_suffix(material_name: str | None) -> str | None:
    """Poiyomi's default suffix for renamed (animated) properties: the material name without special characters
    ("Hair 2" -> _DecalBlendAlpha_Hair2)."""
    return re.sub(r"[^A-Za-z0-9]", "", material_name or "") or None


def own_suffix(material_name: str | None, props) -> str | None:
    """The material's own suffix among the property names. Newer Poiyomi versions drop spaces, keep "_" and write other
    characters as hex code ("!LesiBody" -> 21LesiBody, "Sweater, Boots" -> Sweater2CBoots), older ones drop them all."""
    name = re.sub(r"\s", "", material_name or "")
    coded = "".join(c if c == "_" or (c.isascii() and c.isalnum()) else f"{ord(c):02X}" for c in name)
    for sfx in dict.fromkeys((coded, name_suffix(material_name))):
        if sfx and any(k.endswith("_" + sfx) for k in props):
            return sfx
    return None


def tagged_suffix(mat) -> str | None:
    """Suffix the creator typed in or that a renamed or copied material kept (tag thry_rename_suffix): the locked shader
    uses it, whatever the material is called (Zephyr: "Body Tex" with _Matcap3Intensity_BodyNoTatts)."""
    sfx = (getattr(mat, "tags", None) or {}).get("thry_rename_suffix")
    return sfx if sfx and any(k.endswith("_" + sfx) for k in (*mat.floats, *mat.colors)) else None


def suffix_of(floats: dict[str, float], material_name: str | None = None) -> str | None:
    """Suffix of the renamed Poiyomi properties. Copied materials keep the renamed values of their originals
    (Hair, Hair1, Hair2 …): the suffix from the material's own name wins when the material has it."""
    own = own_suffix(material_name, floats)
    if own:
        return own
    for k in floats:
        if k.startswith("_UVTileDissolveAlpha_Row") and k.count("_") >= 4:
            return k.split("_", 4)[4]  # _UVTileDissolveAlpha_Row2_0_O2DBikini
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
    found = [prop for prop in renderer_anim if prop in floats]
    own = own_suffix(material_name, found)
    if own:
        return own
    for prop in found:
        sfx = suffix_of({prop: 0.0})
        if sfx:
            return sfx
    return None


def on_mesh(path: str, mesh: str, foreign=()) -> bool:
    """Animation path (from the avatar root) points at the mesh object: same name, also when nested in the FBX,
    but not inside an object from another file (a prop with its own "Body")."""
    if path == mesh:
        return True
    return path.endswith("/" + mesh) and not any(path == f or path.startswith(f + "/") for f in foreign)


def blender_alias(mesh: str, meshes) -> str | None:
    """Name the animations may use for a mesh that Blender exported with a duplicate suffix: "Body.001" is called
    "Body" in the avatar when a prefab renames it (Tiramisu pup). Only if no other mesh is called that."""
    m = re.match(r"^(.*)\.\d{3}$", mesh)
    if not m or m.group(1) in meshes:
        return None
    return m.group(1)


def mesh_aliases(mesh: str, renderers: dict) -> tuple:
    """Other names the animations may use for a mesh: the Blender duplicate suffix (blender_alias) and the object
    name in the avatar when a prefab or the scene renames the FBX object ("H - Hair" is "Hair 1" in Kuroshi)."""
    named = (renderers.get(mesh) or {}).get("object_name")
    res = [blender_alias(mesh, renderers)] + ([named] if named not in renderers else [])  # never another mesh's name
    res = [a for a in res if a and a != mesh]
    return tuple(dict.fromkeys(res))


def on_mesh_or_alias(path: str, mesh: str, alias, foreign=()) -> bool:
    """alias: None, one name or several (mesh_aliases)."""
    names = (alias,) if isinstance(alias, str) else (alias or ())
    return on_mesh(path, mesh, foreign) or any(on_mesh(path, a, foreign) for a in names)


def mesh_active(anim: dict, mesh: str, foreign=(), alias: str | None = None, scene: dict | None = None) -> bool:
    """False if the FX state switches the renderer's object off (m_IsActive) or disables the renderer (m_Enabled).
    Animation paths are relative to the avatar root; the mesh object is matched by its name.
    scene (unpacked avatars): its parents, and what is off in the saved scene and must be switched on by the FX."""
    for (path, attr), v in anim.items():
        if attr in ("m_IsActive", "m_Enabled") and v < 0.5 and on_mesh_or_alias(path, mesh, alias, foreign):
            return False
    if not scene:
        return True
    if any(anim.get((p, "m_IsActive"), 1.0) < 0.5 for p in scene["parents"]):
        return False
    own = {attr for (path, attr) in anim if attr in ("m_IsActive", "m_Enabled") and on_mesh_or_alias(path, mesh, alias, foreign)}
    if scene["disabled"] and "m_Enabled" not in own:
        return False
    return all((p, "m_IsActive") in anim or (p not in scene["parents"] and "m_IsActive" in own) for p in scene["off"])


def main_color(colors: dict[str, tuple], sfx: str | None, renderer_anim: dict[str, float]) -> tuple:
    """Main colour (_Color, renamed _Color_<suffix>). A material may carry several renamed copies (Underwear 1:
    _Color_Underwear and _Color_Underwear1): if only one of them is animated, that one counts (FERN "Underwear White")."""
    animated = sorted({k.rpartition(".")[0] for k in renderer_anim if k.startswith("_Color_")} & set(colors))
    if sfx and f"_Color_{sfx}" in animated:
        return colors[f"_Color_{sfx}"]
    if len(animated) == 1:
        return colors[animated[0]]
    return colors.get(f"_Color_{sfx}") if sfx and f"_Color_{sfx}" in colors else colors.get("_Color", (1, 1, 1, 1))


def slot_entry(mat_path: str, mat: Material, renderer_anim: dict[str, float], idx: GuidIndex) -> dict:
    locked = "/optimizedshaders/" in (idx.get(getattr(mat, "shader", None)) or "").replace("\\", "/").lower()
    renderer_anim = effective_anim(mat, renderer_anim, locked)
    floats = material_values(mat, renderer_anim)
    if mat.floats.get("_EnableOutlines", 1) < 0.5 and (
            locked or "OptimizedShaderFolder" in (getattr(mat, "tags", None) or {})):
        floats["_EnableOutlines"] = 0.0  # locked without outlines: the shader has no such pass an animation could show (Roxi)
    name = mat.name or os.path.basename(mat_path)[:-4]
    tagged = tagged_suffix(mat)
    anim_sfx = tagged or animated_suffix(floats, renderer_anim, name)
    sfx = anim_sfx or suffix_of(floats, name)
    hue = 0.0
    if pick(floats, "_MainHueShiftToggle", sfx) >= 0.5:
        hue = pick(floats, "_MainHueShift", sfx) % 1.0
    tex = idx.get(mat.textures.get("_MainTex"))
    colors = material_colors(mat, renderer_anim)
    color = Props(floats, colors, {}, sfx, None).theme("_Color", list(main_color(colors, sfx, renderer_anim)))
    tile_uv, tiles = hidden_tiles(floats, anim_sfx, renderer_anim)
    entry = {
        "unity_material": os.path.basename(mat_path),
        "texture": tex,
        "color": list(color),
        "hue_shift": round(hue, 4),
        "hidden": fully_dissolved(floats, bool(idx.get(mat.textures.get("_DissolveMask")))) or fully_clipped(floats, sfx),
        "discard_uv": tile_uv,
        "discard_tiles": [list(t) for t in tiles],
        "toon": toon_params(floats, colors, mat.textures, sfx, idx.get, mat.tex_st, mat.keywords),
    }
    props = Props(floats, colors, mat.textures, sfx, idx.get)
    # a tint limited by its own texture is left out: applied everywhere it would colour the wrong parts
    adj = color_adjust(floats, sfx, None if props.t("_MainTintTexture") else props.c("_MainTintColor", (1, 1, 1, 0)))
    if adj:
        entry["color_adjust"] = adj
        mask = idx.get(mat.textures.get("_MainColorAdjustTexture"))
        if mask:
            entry["color_adjust_mask"] = mask
            levels = rgba_levels(props, "_MainColorAdjustTexture")
            if levels:
                entry["color_adjust_mask_levels"] = levels
    entry.update(alpha(props, mat.tex_st))
    kind = material_kind(mat, idx) if not tex else None
    if kind == "eye":
        from convert import cache_dir  # noqa: PLC0415
        entry["texture"] = eye_texture(mat, os.path.join(cache_dir(), "generated"))
        entry["color"] = [1.0, 1.0, 1.0, 1.0]
    elif kind == "glass":
        entry.update(alpha_mode="BLEND", alpha_cutoff=0.0, color=[*entry["color"][:3], GLASS_ALPHA])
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
        levels = rgba_levels(props, "_DecalMask")
        if levels:
            entry["decal_mask_levels"] = levels
    if skipped:
        entry["decals_skipped"] = skipped
    return entry


def material_swaps(anim: dict, mesh: str, alias: str | None, foreign, idx) -> dict[int, str]:
    """Material slot → material file the FX swaps in (m_Materials.Array.data[i], FERN "Lace Underwear")."""
    from unity_assets import MATERIAL_SLOT_ATTR, material_guid  # noqa: PLC0415
    out = {}
    for (path, attr), v in anim.items():
        m = MATERIAL_SLOT_ATTR.match(attr)
        if m and on_mesh_or_alias(path, mesh, alias, foreign):
            p = idx.get(material_guid(v) or "")
            if p and p.lower().endswith(".mat"):
                out[int(m.group(1))] = p
    return out


def is_removed(fbx_mat: str, unity_name: str, cfg: dict) -> bool:
    """Parts removed via "hide_materials" in the avatar config (FBX or Unity material name)."""
    hide = {h.lower() for h in cfg.get("hide_materials", [])}
    return fbx_mat.lower() in hide or unity_name.lower() in hide


def bone_scales(anim: dict) -> dict[str, float]:
    """Scale the FX sets per transform (m_LocalScale.x), by the transform's name. Creators switch hair styles, ears,
    tails and glasses by scaling their bone to 0 (FERN: "Hair Short", "Ears Cat")."""
    return {path.rsplit("/", 1)[-1]: round(float(v), 4) for (path, attr), v in anim.items()
            if attr == "m_LocalScale.x" and path}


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

    @functools.lru_cache(None)
    def clip_at(self, path: str):
        return Clip.load(path) if path and os.path.exists(path) else None

    @functools.lru_cache(None)
    def params_of(self, path: str) -> list[dict]:
        from project_config import expression_params  # noqa: PLC0415
        return expression_params(path)

    def unsaved(self, cfg: dict) -> set[str]:
        """Expression parameters VRChat neither saves nor shows in the menu: internal ones a driver sets while loading
        (Ember "HasLoaded"), whose default must not be restored afterwards."""
        path = cfg.get("expressions")
        if not path:
            return set()
        return self._unsaved(path, cfg.get("menu") if isinstance(cfg.get("menu"), str) else None) - set(cfg.get("param_overrides", {}))

    @functools.lru_cache(None)
    def _unsaved(self, path: str, menu: str | None) -> frozenset:
        from project_config import menu_controls  # noqa: PLC0415
        shown = {m["param"] for m in menu_controls(menu, self.idx)} if menu else set()
        for _, doc in self.yaml(path).values():
            if isinstance(doc, dict) and isinstance(doc.get("parameters"), list):
                return frozenset(p["name"] for p in doc["parameters"] if p.get("name") and not int(p.get("saved", 1) or 0)) - shown
        return frozenset()

    @functools.lru_cache(None)
    def motion_docs(self, g):
        p = self.idx.get(g)
        return self.yaml(p) if p and p.lower().endswith((".asset", ".blendtree", ".controller")) else None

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
            self._controllers[path] = Controller(self.yaml(path), self.clip, self.motion_docs)
        return self._controllers[path]

    @functools.lru_cache(None)
    def textures_near(self, folder: str) -> dict[str, str]:
        return textures_by_name(self.idx.paths.values(), folder)

    def build(self, cfg: dict) -> dict:
        params = expression_defaults(self.yaml(cfg["expressions"])) if cfg.get("expressions") else {}
        vf = cfg.get("vrcfury") or {}
        for t in vf.get("toggles", []):
            params.setdefault(t["param"], t["default"])
        params.update(cfg.get("param_overrides", {}))
        fx_params = dict(params, **vrcfury.fx_params(vf, params))
        # switched in the menu after loading, the one being evaluated (param_last) last
        last = list(cfg.get("param_last", ()))
        changed = [k for k in cfg.get("param_overrides", {}) if k not in last] + last
        anim = self.controller(cfg["fx"]).evaluate(fx_params, changed=changed, keep=self.unsaved(cfg)) if cfg.get("fx") else {}
        # VRCFury's toggles and controllers are added after the avatar's FX layers and win
        anim.update(vrcfury.evaluate(vf, params, list(cfg["renderers"]), self.controller, self.clip_at, self.params_of))
        meshes = {}
        foreign = cfg.get("foreign_paths") or ()
        for mesh, rcfg in cfg["renderers"].items():
            alias = mesh_aliases(mesh, cfg["renderers"])
            renderer_anim = {a[len("material."):]: v for (p, a), v in anim.items()
                             if on_mesh_or_alias(p, mesh, alias, foreign) and a.startswith("material.")}
            shapes_by_name = {a[len("blendShape."):]: v for (p, a), v in anim.items()
                              if on_mesh_or_alias(p, mesh, alias, foreign) and a.startswith("blendShape.")}
            swaps = material_swaps(anim, mesh, alias, foreign, self.idx)
            slots = {}
            for i, (fbx_mat, mat_path) in enumerate(rcfg["materials"].items()):
                mat_path = swaps.get(i) or mat_path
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
                            "blendshapes_by_name": shapes_by_name, "active": mesh_active(anim, mesh, foreign, alias, rcfg.get("scene"))}
        return {"name": cfg["name"], "fbx": cfg["fbx"], "params": params, "meshes": meshes, "bones": bone_scales(anim),
                "remove_meshes": cfg.get("remove_meshes", []), "scale": cfg.get("scale", 1.0),
                # for materials kept from the FBX: find their textures by file name, like Unity does
                "textures_by_name": self.textures_near(os.path.dirname(cfg["fbx"]))}


def build_spec_project(cfg: dict) -> dict:
    """Build spec from an automatically generated config (project_config.py): paths are already resolved.
    With menu entries also the expression table for the in-game menu (task 003)."""
    builder = SpecBuilder(cfg["project"])
    spec = builder.build(cfg)
    if cfg.get("menu") or cfg.get("vrcfury"):
        seen: dict = {}
        spec["expressions"] = expression_table(cfg, builder, spec["params"], seen)
        gone = drop_never_shown(spec, spec["expressions"])
        if gone:
            print("Meshes left out (off in the avatar and not in the menu): " + ", ".join(gone))
        dropped = drop_unshowable_swaps(spec, spec["expressions"], seen)
        if dropped:
            print("Expressions left out (they switch to a material the game cannot show, e.g. a procedural eye "
                  "shader without texture): " + ", ".join(dropped))
        variants = material_variants(spec, spec["expressions"], seen)
        if variants:
            spec["variants"] = variants
    return spec


def drop_never_shown(spec: dict, expr: dict) -> list[str]:
    """Takes out meshes that are off by default and that no menu entry switches on, with everything the entries would
    change on them; entries without any other effect go too. Returns the mesh names."""
    effs = [e for c in expr.get("controls", []) for e in c.get("effects", [])]
    shown = {m for e in effs for m, on in e.get("meshes", {}).items() if on}
    gone = [m for m, ms in spec["meshes"].items() if not ms.get("active", True) and m not in shown]
    if not gone:
        return []
    for e in effs + [expr.get("base") or {}]:
        for kind in [k for k in e if k != "bones"]:
            for m in gone:
                e[kind].pop(m, None)
            if not e[kind]:
                del e[kind]
    expr["controls"] = [c for c in expr.get("controls", []) if any(c["effects"])]
    for m in gone:
        expr.get("split", {}).pop(m, None)
        del spec["meshes"][m]
    return gone


def drop_unshowable_swaps(spec: dict, expr: dict, seen: dict) -> list[str]:
    """Removes swaps of a textured slot to a material without texture (FERN "Eye Shader": a procedural eye shader, which
    would show plain white), with everything else the entry does to that slot. Entries that do nothing else go; their
    names are returned (Sigrid's hair colours stay although the cat ear has no texture in one of them)."""
    dropped, keep = [], []
    for c in expr.get("controls", []):
        bad = set()
        for e in c.get("effects", []):
            for mesh, slots in e.get("materials", {}).items():
                for slot, name in slots.items():
                    base = spec["meshes"].get(mesh, {}).get("slots", {}).get(slot) or {}
                    entry = seen.get((mesh, slot, name))
                    if entry is not None and base.get("texture") and not entry.get("texture"):
                        bad.add((mesh, slot))
        if bad:
            for e in c["effects"]:
                for kind in [k for k in e if k not in ("meshes", "bones", "shapes")]:
                    for mesh, slot in bad:
                        e[kind].get(mesh, {}).pop(slot, None)
                        if not e[kind].get(mesh, True):
                            del e[kind][mesh]
                    if not e[kind]:
                        del e[kind]
        (keep if not bad or any(c["effects"]) else dropped).append(c)
    if dropped:
        expr["controls"] = keep
    return [c["name"] for c in dropped]


def material_variants(spec: dict, expr: dict, seen: dict) -> dict:
    """Materials the menu swaps in (effects "materials"), with their slot values from the state that showed them:
    {mesh: {slot: [{"name": Unity material, "slot": slot entry}]}}. The default material is not repeated."""
    from viewer import material_name  # noqa: PLC0415
    out: dict = {}
    for c in expr.get("controls", []):
        for e in c.get("effects", []):
            for mesh, slots in e.get("materials", {}).items():
                for slot, name in slots.items():
                    base = spec["meshes"].get(mesh, {}).get("slots", {}).get(slot)
                    entry = seen.get((mesh, slot, name))
                    if not name or base is None or entry is None or material_name(base) == name:
                        continue
                    lst = out.setdefault(mesh, {}).setdefault(slot, [])
                    if all(v["name"] != name for v in lst):
                        lst.append({"name": name, "slot": entry})
    return out


def expression_table(cfg: dict, builder: SpecBuilder, params: dict, seen: dict | None = None) -> dict:
    """seen (optional) collects the slot entries of swapped-in materials: (mesh, slot, material name) → entry."""
    import expressions  # noqa: PLC0415
    from project_config import avatar_options  # noqa: PLC0415
    from viewer import viewer_state  # noqa: PLC0415
    base = dict(cfg.get("param_overrides", {}))
    try:
        opts = avatar_options(cfg)
        from viewer import material_name  # noqa: PLC0415

        def evaluate(o):
            sp = builder.build(dict(cfg, param_overrides={**base, **o}, param_last=list(o)))
            if seen is not None:
                for mesh, ms in sp["meshes"].items():
                    for slot, entry in ms["slots"].items():
                        seen.setdefault((mesh, slot, material_name(entry)), entry)
            return viewer_state(sp)
        return expressions.table(opts["menu"], params, evaluate, menu_icons=opts.get("menu_icons"))
    except Exception as e:  # the menu is an extra: the avatar itself must still convert
        print(f"Expressions not read: {e}")
        return {"controls": []}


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
