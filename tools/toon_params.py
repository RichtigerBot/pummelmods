"""Translate Poiyomi material values into a small, shader-neutral description for the mod's toon shader.

Textures are given as paths; vrm_patch.py embeds them and replaces them with image indices.
Only part of Poiyomi is reproduced: 2 rim lights, 4 matcaps, 2 emissions, glitter, outline.
"""
from __future__ import annotations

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


def toon_params(floats: dict, colors: dict, textures: dict, suffix: str | None, tex_path) -> dict:
    """Description for the toon shader. tex_path: guid -> file path or None."""
    p = Props(floats, colors, textures, suffix, tex_path)
    res = {
        "rim": rims(p),
        "matcap": matcaps(p),
        "emission": emissions(p),
    }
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
