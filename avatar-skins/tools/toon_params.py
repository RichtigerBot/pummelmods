"""Translate Poiyomi material values into a small, shader-neutral description for the mod's toon shader.

Textures are given as paths; vrm_patch.py embeds them and replaces them with image indices.
Only part of Poiyomi is reproduced: 2 rim lights, 4 matcaps, 2 emissions, glitter, outline.
"""
from __future__ import annotations

import re

MAX_RIM = 2
MAX_MATCAP = 4
MAX_EMISSION = 2


class Props:
    """Access to material values; renamed (animated) variants with a suffix take precedence."""

    def __init__(self, floats: dict, colors: dict, textures: dict, suffix: str | None, tex_path):
        self.floats, self.colors, self.textures, self.suffix = floats, colors, textures, suffix
        self.tex_path = tex_path

    def f(self, name: str, default: float = 0.0) -> float:
        if self.suffix and f"{name}_{self.suffix}" in self.floats:
            return float(self.floats[f"{name}_{self.suffix}"])
        return float(self.floats.get(name, default))

    def c(self, name: str, default=(1.0, 1.0, 1.0, 1.0)) -> list[float]:
        if self.suffix and f"{name}_{self.suffix}" in self.colors:
            return [round(float(x), 4) for x in self.colors[f"{name}_{self.suffix}"]]
        return [round(float(x), 4) for x in self.colors.get(name, default)]

    def t(self, name: str) -> str | None:
        return self.tex_path(self.textures.get(name))

    def on(self, name: str) -> bool:
        return self.f(name) >= 0.5


def _hue(p: Props, enabled: str, value: str) -> float:
    return round(p.f(value) % 1.0, 4) if p.on(enabled) else 0.0


def rims(p: Props) -> list[dict]:
    res = []
    for n, enable in (("", "_EnableRimLighting"), ("2", "_EnableRim2Lighting")):
        if not p.on(enable):
            continue
        pre = f"_Rim{n}"
        res.append({
            "color": p.c(f"{pre}LightColor"),
            "width": round(p.f(f"{pre}Width", 0.8), 4),
            "sharpness": round(p.f(f"{pre}Sharpness", 0.25), 4),
            "brightness": round(p.f(f"{pre}Brightness", 1.0), 4),
            "baseMix": round(p.f(f"{pre}BaseColorMix", 0.0), 4),
            "blend": round(p.f(f"{pre}BlendStrength", 1.0), 4),
            "power": round(p.f(f"{pre}Power", 1.0), 4),
            "mask": p.t(f"{pre}Mask"),
        })
    return res[:MAX_RIM]


def matcaps(p: Props) -> list[dict]:
    res = []
    for n in ("", "2", "3", "4"):
        enable = f"_Matcap{n}Enable"
        if not p.on(enable):
            continue
        pre = f"_Matcap{n}"
        entry = {
            "tex": p.t(pre),
            "mask": p.t(f"{pre}Mask"),
            "color": p.c(f"{pre}Color"),
            "intensity": round(p.f(f"{pre}Intensity", 1.0), 4),
            "border": round(p.f(f"{pre}Border", 0.43), 4),
            "replace": round(p.f(f"{pre}Replace"), 4),
            "multiply": round(p.f(f"{pre}Multiply"), 4),
            "add": round(p.f(f"{pre}Add"), 4),
            "screen": round(p.f(f"{pre}Screen"), 4),
            "addToLight": round(p.f(f"{pre}AddToLight"), 4),
            "emission": round(p.f(f"{pre}EmissionStrength"), 4),
            "baseMix": round(p.f(f"{pre}BaseColorMix"), 4),
            "hue": _hue(p, f"{pre}HueShiftEnabled", f"{pre}HueShift"),
        }
        # Leave out when without effect (all blend amounts 0)
        if entry["intensity"] <= 0 or max(entry["replace"], entry["multiply"], entry["add"], entry["screen"],
                                           entry["addToLight"], entry["emission"]) <= 0:
            continue
        res.append(entry)
    return res[:MAX_MATCAP]


def emissions(p: Props) -> list[dict]:
    res = []
    for i, n in enumerate(("", "1", "2", "3")):
        if not p.on(f"_EnableEmission{n}"):
            continue
        strength = p.f(f"_EmissionStrength{n}")
        color = p.c(f"_EmissionColor{n}")
        if strength <= 0 or max(color[:3]) <= 0:
            continue
        res.append({
            "map": p.t(f"_EmissionMap{n}"),
            "mask": p.t(f"_EmissionMask{n}"),
            "color": color,
            "strength": round(strength, 4),
            "baseColor": p.on(f"_EmissionBaseColorAsMap{n}"),
            "replace": p.on(f"_EmissionReplace{i}"),
            "pan": [round(x, 4) for x in p.c(f"_EmissionMap{n}Pan", (0, 0, 0, 0))[:2]],
            "maskPan": [round(x, 4) for x in p.c(f"_EmissionMask{n}Pan", (0, 0, 0, 0))[:2]],
            "hue": _hue(p, f"_EmissionHueShiftEnabled{n}", f"_EmissionHueShift{n}"),
        })
    return res[:MAX_EMISSION]


def glitter(p: Props) -> dict | None:
    if not p.on("_GlitterEnable") or p.f("_GlitterBrightness") <= 0:
        return None
    mm = p.c("_GlitterMinMaxSize", (0.1, 0.5, 0, 1))
    return {
        "color": p.c("_GlitterColor"),
        "mask": p.t("_GlitterMask"),
        "frequency": round(p.f("_GlitterFrequency", 300), 4),
        "size": round(p.f("_GlitterSize", 0.3), 4),
        "minMaxSize": [round(mm[0], 4), round(mm[1], 4)],
        "brightness": round(p.f("_GlitterBrightness", 1), 4),
        "surfaceColor": round(p.f("_GlitterUseSurfaceColor"), 4),
        "bias": round(p.f("_GlitterBias", 0.8), 4),
        "jitter": round(p.f("_GlitterJitter", 1), 4),
        "angle": round(p.f("_GlitterAngleRange", 90), 4),
    }


def outline(p: Props) -> dict | None:
    if not p.on("_EnableOutlines") or p.f("_LineWidth") <= 0:
        return None
    return {"width": round(p.f("_LineWidth"), 4), "color": p.c("_LineColor"), "mask": p.t("_OutlineMask")}


# Poiyomi decal blend modes that can be baked (numbers of 8.x/9.x); 7.3 numbered subtract/divide 18/19
DECAL_BLENDS = {0, 1, 2, 5, 6, 7, 8, 9, 19, 20}
LEGACY_DECAL_BLEND = {18: 7}
IDENTITY_ST = [1.0, 1.0, 0.0, 0.0]


# Poiyomi 8/9 rendering presets (_Mode): 0 Opaque, 1 Cutout, 9 TransClipping, 2 Fade, 3 Transparent, 4 Additive,
# 5 Soft Additive, 6 Multiplicative, 7 2x Multiplicative. Additive/multiplicative are approximated with alpha blending.
CUTOUT_MODES = {1}
CLIPPED_BLEND_MODES = {9}


def alpha(p: Props, tex_st: dict) -> dict:
    """How the material uses alpha: glTF alphaMode (OPAQUE/MASK/BLEND), cutoff and the Poiyomi alpha map/offset to
    bake into the main texture's alpha channel."""
    mode = int(p.f("_Mode"))
    if mode <= 0 or p.on("_AlphaForceOpaque"):  # Poiyomi sets alpha to 1 before clipping/blending
        return {"alpha_mode": "OPAQUE"}
    res = {"alpha_mode": "MASK" if mode in CUTOUT_MODES else "BLEND",
           "alpha_cutoff": round(p.f("_Cutoff", 0.5), 4) if mode in CUTOUT_MODES | CLIPPED_BLEND_MODES else 0.0}
    if abs(p.f("_AlphaMod")) > 1e-4:
        res["alpha_mod"] = round(p.f("_AlphaMod"), 4)
    mask, mask_mode = p.t("_AlphaMask"), int(p.f("_MainAlphaMaskMode", 2))
    if mask and 1 <= mask_mode <= 4 and int(p.f("_AlphaMaskUV")) == 0:
        res["alpha_mask"] = {"texture": mask, "mode": mask_mode, "invert": p.on("_AlphaMaskInvert"),
                             "scale": p.f("_AlphaMaskScale", 1.0), "offset": p.f("_AlphaMaskValue"),
                             "st": list(tex_st.get("_AlphaMask", IDENTITY_ST))}
    return res


def decals(p: Props, tex_st: dict) -> tuple[list[dict], int]:
    """Poiyomi decals (up to 4) for baking into the main texture: placement in UV space, colour, blend mode, alpha.
    Only decals on UV0 with a bakeable blend mode; returns (decals, number skipped). Animated values (toggles that
    fade a decal via its alpha) are already in the floats."""
    res, skipped = [], 0
    for i, n in enumerate(("", "1", "2", "3")):
        if not p.on(f"_DecalEnabled{n}"):
            continue
        color = p.c(f"_DecalColor{n}")
        alpha = p.f(f"_DecalBlendAlpha{n}", 1.0)
        if alpha * color[3] <= 1e-3:
            continue  # faded out (e.g. a toggle that is off)
        blend = int(p.f(f"_DecalBlendType{n}"))
        blend = LEGACY_DECAL_BLEND.get(blend, blend)
        if int(p.f(f"_DecalTexture{n}UV")) != 0 or blend not in DECAL_BLENDS:
            skipped += 1
            continue
        res.append({
            "texture": p.t(f"_DecalTexture{n}"),
            "st": [round(x, 6) for x in tex_st.get(f"_DecalTexture{n}", IDENTITY_ST)],
            "color": color,
            "alpha": round(alpha, 4),
            "position": p.c(f"_DecalPosition{n}", (0.5, 0.5, 0, 0))[:2],
            "scale": p.c(f"_DecalScale{n}", (1, 1, 1, 0))[:2],
            "rotation": round(p.f(f"_DecalRotation{n}"), 4),
            "side": p.c(f"_DecalSideOffset{n}", (0, 0, 0, 0)),
            "tiled": p.on(f"_DecalTiled{n}"),
            "blend": blend,
            "hue": _hue(p, f"_DecalHueShiftEnabled{n}", f"_DecalHueShift{n}"),
            "maskChannel": int(p.f(f"_Decal{i}MaskChannel", i)),
        })
    return res, skipped


def is_height_map(path: str) -> bool:
    """Unity creates the normal map from a greyscale image (import setting) - the file itself is no normal map."""
    try:
        with open(path + ".meta", encoding="utf-8", errors="replace") as f:
            return re.search(r"convertToNormalMap: 1", f.read()) is not None
    except OSError:
        return False


def normal(p: Props, tex_st: dict) -> dict | None:
    """Poiyomi normal map (_BumpMap): only UV0 and real normal maps (not created from a height map)."""
    tex = p.t("_BumpMap")
    scale = p.f("_BumpScale", 1.0)
    if not tex or abs(scale) < 1e-3 or int(p.f("_BumpMapUV")) != 0 or is_height_map(tex):
        return None
    return {"tex": tex, "scale": round(scale, 4), "st": [round(x, 4) for x in tex_st.get("_BumpMap", IDENTITY_ST)]}


def toon_params(floats: dict, colors: dict, textures: dict, suffix: str | None, tex_path, tex_st: dict | None = None) -> dict:
    """Description for the toon shader. tex_path: guid -> file path or None; tex_st: tiling/offset per texture."""
    p = Props(floats, colors, textures, suffix, tex_path)
    res = {
        "rim": rims(p),
        "matcap": matcaps(p),
        "emission": emissions(p),
    }
    n = normal(p, tex_st or {})
    if n:
        res["normal"] = n
    g = glitter(p)
    if g:
        res["glitter"] = g
    o = outline(p)
    if o:
        res["outline"] = o
    return res


def texture_paths(toon: dict) -> list[str]:
    """All texture paths of a description (for embedding)."""
    out = []

    def walk(x):
        if isinstance(x, dict):
            for k, v in x.items():
                if k in ("tex", "mask", "map") and isinstance(v, str):
                    out.append(v)
                else:
                    walk(v)
        elif isinstance(x, list):
            for v in x:
                walk(v)
    walk(toon)
    return out


def replace_textures(toon: dict, index_of) -> dict:
    """Copy with texture paths replaced by image indices (missing -> -1)."""
    if isinstance(toon, dict):
        return {k: (index_of(v) if k in ("tex", "mask", "map") and (isinstance(v, str) or v is None) else replace_textures(v, index_of))
                for k, v in toon.items()}
    if isinstance(toon, list):
        return [replace_textures(v, index_of) for v in toon]
    return toon
