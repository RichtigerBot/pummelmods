"""Translate Poiyomi material values into a small, shader-neutral description for the mod's toon shader.

Textures are given as paths; vrm_patch.py embeds them and replaces them with image indices.
Only part of Poiyomi is reproduced: shading (lighting mode), 2 rim lights, 4 matcaps, 2 emissions, glitter, outline,
RGBA colour masks and part of the post processing (tint, hue, saturation, brightness).
"""
from __future__ import annotations

import colorsys
import json
import math
import re

MAX_RIM = 2
MAX_MATCAP = 4
MAX_EMISSION = 2
# The game renders without bloom/tonemapping: emission beyond ~1.5 only clips to white (patchy).
EMISSION_CAP = 1.5


def emission_level(color: list[float], strength: float) -> tuple[list[float], float]:
    """Split an HDR colour into a colour <= 1 and its intensity; total strength softly limited to EMISSION_CAP."""
    k = max(max(color[:3]), 1.0)
    level = EMISSION_CAP * math.tanh(k * strength / EMISSION_CAP)
    return [round(x / k, 4) for x in color[:3]] + list(color[3:]), round(level, 4)


def theme_saturation(rgb, amount: float) -> list[float]:
    """Saturation of a Poiyomi 11 theme colour: below 0 towards grey, above 0 towards the pure hue of the same peak."""
    lo, hi = min(rgb), max(rgb)
    if abs(amount) < 1e-4 or hi - lo < 1e-4:
        return list(rgb)
    if amount < 0:
        grey = 0.3 * rgb[0] + 0.59 * rgb[1] + 0.11 * rgb[2]
        return [x + (grey - x) * min(-amount, 1.0) for x in rgb]
    t, dim = min(amount, 1.0), 1.0 + 0.35 * max(amount - 1.0, 0.0)
    return [(x + ((x - lo) / (hi - lo) * hi - x) * t) / dim for x in rgb]


class Props:
    """Access to material values; renamed (animated) variants with a suffix take precedence."""

    def __init__(self, floats: dict, colors: dict, textures: dict, suffix: str | None, tex_path):
        self.floats, self.colors, self.textures, self.suffix = floats, colors, textures, suffix
        self.tex_path = tex_path

    @property
    def modern(self) -> bool:
        """Poiyomi 10 or newer: Unity saves every property of the shader, and this one came with 10.0. (_RimSharpness is
        no sign of an older one: upgraded materials keep the old value.)"""
        return "_RimLinear" in self.floats

    def f(self, name: str, default: float = 0.0) -> float:
        if self.suffix and f"{name}_{self.suffix}" in self.floats:
            return float(self.floats[f"{name}_{self.suffix}"])
        return float(self.floats.get(name, default))

    def theme(self, name: str, color: list[float]) -> list[float]:
        """Poiyomi "Global Theme": a colour with a theme index 1–4 shows that theme colour (its hue, saturation and value
        shifted) instead of its own; alpha stays. Higher ones need AudioLink, which the game does not have."""
        i = int(self.f(f"{name}ThemeIndex")) - 1
        if not 0 <= i <= 3:
            return color
        rgb = self.c(f"_GlobalThemeColor{i}")[:3]
        k = max(max(rgb), 1.0)  # HDR: Poiyomi takes the exposure off first
        if self.f(f"_GlobalThemeSaturationMethod{i}") >= 0.5:  # Poiyomi 11: other saturation, brightness instead of value
            h, s, v = colorsys.rgb_to_hsv(*(max(x, 0.0) / k for x in rgb))
            rgb = theme_saturation(colorsys.hsv_to_rgb((h + self.f(f"_GlobalThemeHue{i}")) % 1.0, s, v),
                                   self.f(f"_GlobalThemeSaturation{i}"))
            k *= max(self.f(f"_GlobalThemeBrightness{i}") + 1.0, 0.0)
            return [round(x * k, 4) for x in rgb] + list(color[3:])
        h, s, v = colorsys.rgb_to_hsv(*(max(x, 0.0) / k for x in rgb))
        clamp = lambda x: max(0.0, min(1.0, x))  # noqa: E731
        rgb = colorsys.hsv_to_rgb((h + self.f(f"_GlobalThemeHue{i}")) % 1.0, clamp(s + self.f(f"_GlobalThemeSaturation{i}")),
                                  clamp(v + self.f(f"_GlobalThemeValue{i}")))
        return [round(x * k, 4) for x in rgb] + list(color[3:])

    def c(self, name: str, default=(1.0, 1.0, 1.0, 1.0)) -> list[float]:
        color = self._c(name, default)
        return color if name.startswith("_GlobalTheme") else self.theme(name, color)

    def _c(self, name: str, default) -> list[float]:
        if self.suffix and f"{name}_{self.suffix}" in self.colors:
            return [round(float(x), 4) for x in self.colors[f"{name}_{self.suffix}"]]
        return [round(float(x), 4) for x in self.colors.get(name, default)]

    def t(self, name: str) -> str | None:
        return self.tex_path(self.textures.get(name))

    def on(self, name: str) -> bool:
        return self.f(name) >= 0.5


MASK_PREFIX = "mask:"  # a "texture path" that stands for a calculated mask (JSON behind it), see mask_pixels

# Poiyomi "Global Mask" blending: own mask a, global mask b (both 0–1)
MASK_BLENDS = {0: lambda a, b: b, 1: lambda a, b: a - b, 2: lambda a, b: a * b, 3: lambda a, b: a / b if b else 1.0,
               4: min, 5: max, 6: lambda a, b: (a + b) / 2, 7: lambda a, b: a + b}


LEVELS_NEUTRAL = [0.0, 1.0, 0.5, 0.0, 1.0]


def mask_levels(p: Props, name: str, channel: int) -> list[float] | None:
    """Poiyomi 11 "Mask Levels" of one channel of a mask texture (_<mask>ML…): [input min, input max, midpoint, output min,
    output max], plus 1 at the end when the levels themselves invert. None = neutral, or an older Poiyomi."""
    def v(key, default):
        return p.c(f"{name}ML{key}", (default,) * 4)[channel]
    lo, hi, mid = v("InputMin", 0.0), v("InputMax", 1.0), v("Midpoint", 0.5)
    low, high = v("BoundsMin", 0.0), v("BoundsMax", 1.0)
    if v("Normalize", 0.0) > 0.5 and high > low:  # the input range refers to the values the texture really has
        lo, hi = round(low + (high - low) * lo, 4), round(low + (high - low) * hi, 4)
    res = [lo, hi, mid, v("OutputMin", 0.0), v("OutputMax", 1.0)]
    if v("Invert", 0.0) > 0.5:
        return res + [1.0]
    return None if res == LEVELS_NEUTRAL else res


def rgba_levels(p: Props, name: str) -> list | None:
    """mask_levels of all four channels, None when all are neutral."""
    res = [mask_levels(p, name, i) for i in range(4)]
    return res if any(res) else None


def apply_levels(x: float, levels, invert: bool = False) -> float:
    """Mask value 0–1 after its levels; invert = the mask's own invert switch (acts before the output range)."""
    lo, hi, mid, out_lo, out_hi = (levels or LEVELS_NEUTRAL)[:5]
    t = max(0.0, min(1.0, (x - lo) / (hi - lo))) if hi - lo > 1e-5 else float(x >= hi)
    if mid != 0.5 and t > 0:
        t **= math.log(0.5) / math.log(max(0.01, min(0.99, mid)))
    if invert or (levels and len(levels) > 5):
        t = 1.0 - t
    return out_lo + (out_hi - out_lo) * t


def mask(p: Props, name: str, invert: str, global_name: str, channel: str | None = None) -> str | None:
    """Mask of an effect: the texture path, or a MASK_PREFIX string when the mod's shader (red channel only) cannot use
    the texture as it is: other channel, inverted, or joined with one of the 16 channels of the material's four
    "Global Mask" textures (Sable: without it the tattoo glow covers the whole skin). Global masks only on UV0."""
    tex = p.t(name)
    ch, inv = int(p.f(channel or f"{name}Channel")) % 4, p.on(invert)
    levels = mask_levels(p, name, ch) if tex else None
    n = int(p.f(global_name))
    glob = None
    if 1 <= n <= 16 and int(p.f(f"_GlobalMaskTexture{(n - 1) // 4}UV")) == 0:
        blend = int(p.f(f"{global_name}BlendType", 2))
        glob = {"tex": p.t(f"_GlobalMaskTexture{(n - 1) // 4}"), "channel": (n - 1) % 4, "blend": blend if blend in MASK_BLENDS else 2}
        glob_levels = mask_levels(p, f"_GlobalMaskTexture{(n - 1) // 4}", (n - 1) % 4) if glob["tex"] else None
        if glob_levels:
            glob["levels"] = glob_levels
        if glob["tex"] is None and glob["blend"] == 2:
            glob = None  # no texture = white: changes nothing
    if not inv and glob is None and levels is None and (ch == 0 or tex is None):
        return tex
    spec = {"tex": tex, "channel": ch, "invert": inv, "global": glob}
    if levels:
        spec["levels"] = levels
    return MASK_PREFIX + json.dumps(spec, sort_keys=True)


def mask_pixels(spec: dict, own: bytes | None, glob: bytes | None, n: int, bright: bytes | None = None) -> bytes:
    """n grey values of a calculated mask; own/glob = the channel's values (None = no texture, white), bright = brightness
    of a colour texture that is multiplied in."""
    blend = MASK_BLENDS[spec["global"]["blend"]] if spec.get("global") else None
    # tables: only 256 different input values
    own_t = [apply_levels(x / 255, spec.get("levels"), bool(spec.get("invert"))) for x in range(256)]
    glob_t = [apply_levels(x / 255, spec["global"].get("levels")) for x in range(256)] if blend else None
    res = bytearray(n)
    for i in range(n):
        a = own_t[own[i]] if own else own_t[255]
        if blend:
            a = blend(a, glob_t[glob[i]] if glob else 1.0)
        if bright:
            a = max(0.0, min(1.0, a)) * bright[i] / 255
        res[i] = int(max(0.0, min(1.0, a)) * 255 + 0.5)
    return bytes(res)


def _hue(p: Props, enabled: str, value: str) -> float:
    return round(p.f(value) % 1.0, 4) if p.on(enabled) else 0.0


# Blend modes as in Poiyomi's own rim style (_RimPoiBlendMode): add, replace, multiply, mixed, screen.
RIM_MODES = ("add", "replace", "multiply", "mixed", "screen")
_LIL_RIM_MODE = {0: 1, 1: 0, 2: 4, 3: 2}  # lilToon style (_RimBlendMode): replace, add, screen, multiply


def rim_mode(p: Props, n: str) -> int:
    """Index into RIM_MODES. Style 0 = Poiyomi, 1 = UTS2 (always adds), 2 = lilToon."""
    style = int(p.f(f"_Rim{n}Style", 0))
    if style == 2:
        return _LIL_RIM_MODE.get(int(p.f(f"_Rim{n}BlendMode", 1)), 0)
    if style == 0:
        m = int(p.f(f"_RimPoi{n}BlendMode", 0))
        return m if 0 <= m < len(RIM_MODES) else 0
    return 0


def rims(p: Props) -> list[dict]:
    res = []
    for n, enable in (("", "_EnableRimLighting"), ("2", "_EnableRim2Lighting")):
        if not p.on(enable):
            continue
        pre = f"_Rim{n}"
        sharpness = p.f(f"{pre}Sharpness", 0.25)
        if p.modern and int(p.f(f"{pre}Style")) == 0:
            # Poiyomi 10 replaced the sharpness by a blur measured from the rim's edge; the mod's shader wants the inner end
            edge = -0.05 + 1.05 * p.f(f"{pre}Width", 0.8)
            if edge <= 0:
                continue  # Poiyomi 10+: width 0 switches the rim light off
            sharpness = max(0.0, min(1.0, edge - p.f(f"{pre}Blur", 0.65)))
        rim_mask = mask(p, f"{pre}Mask", f"{pre}MaskInvert", f"{pre}GlobalMask")
        if p.t(f"{pre}Tex"):  # colour texture of the rim light: its brightness goes into the mask (Zephyr: black = no light)
            spec = json.loads(rim_mask[len(MASK_PREFIX):]) if (rim_mask or "").startswith(MASK_PREFIX) else \
                {"tex": rim_mask, "channel": 0, "invert": False, "global": None}
            rim_mask = MASK_PREFIX + json.dumps({**spec, "bright": p.t(f"{pre}Tex")}, sort_keys=True)
        res.append({
            "mode": rim_mode(p, n),
            "color": p.c(f"{pre}LightColor"),
            "width": round(p.f(f"{pre}Width", 0.8), 4),
            "sharpness": round(sharpness, 4),
            "brightness": round(p.f(f"{pre}Brightness", 1.0), 4),
            "baseMix": round(p.f(f"{pre}BaseColorMix", 0.0), 4),
            "blend": round(p.f(f"{pre}BlendStrength", 1.0), 4),
            "power": round(p.f(f"{pre}Power", 1.0), 4),
            "mask": rim_mask,
        })
    return res[:MAX_RIM]


def matcaps(p: Props) -> list[dict]:
    res = []
    for i, n in enumerate(("", "2", "3", "4")):
        enable = f"_Matcap{n}Enable"
        if not p.on(enable):
            continue
        pre = f"_Matcap{n}"
        entry = {
            "index": i,  # Poiyomi matcap number 0–3 (key of the menu effects)
            "tex": p.t(pre),
            "mask": mask(p, f"{pre}Mask", f"{pre}MaskInvert", f"{pre}MaskGlobalMask"),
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
        # invisible ones (all blend amounts 0) stay: the menu may turn them on; vrm_patch drops them elsewhere
        res.append(entry)
    return res[:MAX_MATCAP]


def matcap_visible(m: dict) -> bool:
    """False when the matcap changes nothing (intensity or all blend amounts 0)."""
    return m.get("intensity", 1.0) > 0 and max(m.get(k, 0.0) for k in MATCAP_BLENDS + ("addToLight", "emission")) > 0


MATCAP_BLENDS = ("replace", "multiply", "add", "screen")


def standard_emission(p: Props, keywords) -> list[dict]:
    """Unity Standard / VRChat Mobile emission (task 018: 52 slots in 3 of 93 projects lost it): on with the _EMISSION
    keyword, HDR _EmissionColor times _EmissionMap. Only for shaders without Poiyomi's _EnableEmission."""
    if "_EMISSION" not in keywords or "_EnableEmission" in p.floats:
        return []
    color = p.c("_EmissionColor", (0.0, 0.0, 0.0, 1.0))
    if max(color[:3]) <= 0:
        return []
    color, level = emission_level(color, 1.0)
    return [{"index": 0, "map": p.t("_EmissionMap"), "mask": None, "color": color, "strength": level,
             "baseColor": False, "replace": False, "pan": [0.0, 0.0], "maskPan": [0.0, 0.0], "hue": 0.0}]


def saturate(color: list[float], amount: float) -> list[float]:
    """Poiyomi's emission saturation (-1 = grey), here on the colour only: exact for grey emission maps."""
    if abs(amount) < 1e-4:
        return color
    grey = 0.3 * color[0] + 0.59 * color[1] + 0.11 * color[2]
    return [round(max(0.0, x + (grey - x) * -amount), 4) for x in color[:3]] + list(color[3:])


def tiling(tex_st: dict | None, name: str) -> list[float]:
    return [round(float(x), 5) for x in (tex_st or {}).get(name, IDENTITY_ST)]


def pulse(p: Props, n: str, strength: float, peak: float) -> tuple[float, dict]:
    """Poiyomi "Blinking" (sine between two factors) and "Light Based" (other factor in the light than in the dark) of an
    emission: (strength at the brightest point, values for the shader with both factors relative to it). peak = brightest
    colour component. The softly limited strength stays the limit, so the factors shrink along with it."""
    blink = glow = None
    if p.on(f"_EmissionBlinkingEnabled{n}"):
        blink = [max(p.f(f"_EmissiveBlink_Min{n}", 0.0), 0.0), max(p.f(f"_EmissiveBlink_Max{n}", 1.0), 0.0)]
    if p.on(f"_EnableGITDEmission{n}"):
        glow = [max(p.f(f"_GITDEMinEmissionMultiplier{n}", 1.0), 0.0), max(p.f(f"_GITDEMaxEmissionMultiplier{n}", 0.0), 0.0)]
    top_b, top_g = max(blink or [1.0]), max(glow or [1.0])
    top = strength * top_b * top_g

    def share(x):
        if peak * top > 0:
            return round(emission_level([peak] * 3, strength * x)[1] / emission_level([peak] * 3, top)[1], 4)
        return round(x / (top_b * top_g), 4) if top_b * top_g > 0 else 0.0
    out = {}
    if blink:
        out["blink"] = [share(blink[0] * top_g), share(blink[1] * top_g),
                        round(p.f(f"_EmissiveBlink_Velocity{n}", 4.0), 4), round(p.f(f"_EmissionBlinkingOffset{n}"), 4)]
    if glow:
        out["lightBased"] = [share(glow[0] * top_b), share(glow[1] * top_b),
                             round(p.f(f"_GITDEMinLight{n}", 0.0), 4), round(p.f(f"_GITDEMaxLight{n}", 1.0), 4)]
    return top, out


def emissions(p: Props, keywords=frozenset(), tex_st: dict | None = None) -> list[dict]:
    res = standard_emission(p, keywords)
    for e in res:
        if tiling(tex_st, "_EmissionMap") != list(IDENTITY_ST):
            e["mapSt"] = tiling(tex_st, "_EmissionMap")
    for i, n in enumerate(("", "1", "2", "3")):
        if not p.on(f"_EnableEmission{n}"):
            continue
        strength = max(p.f(f"_EmissionStrength{n}"), 0.0)
        color = saturate(p.c(f"_EmissionColor{n}"), p.f(f"_EmissionSaturation{n}") if p.on(f"_EmissionHueShiftEnabled{n}") else 0.0)
        strength, extra = pulse(p, n, strength, max(color[:3]))
        emask = mask(p, f"_EmissionMask{n}", f"_EmissionMaskInvert{n}", f"_EmissionMask{i}GlobalMask")
        map_st, mask_st = tiling(tex_st, f"_EmissionMap{n}"), tiling(tex_st, f"_EmissionMask{n}")
        if emask and emask.startswith(MASK_PREFIX) and mask_st != list(IDENTITY_ST):
            spec = json.loads(emask[len(MASK_PREFIX):])
            if spec["global"] and spec["tex"]:  # the global mask is not tiled: the tiling goes into the calculated mask
                emask, mask_st = MASK_PREFIX + json.dumps(dict(spec, st=mask_st), sort_keys=True), list(IDENTITY_ST)
        if map_st != list(IDENTITY_ST):
            extra["mapSt"] = map_st
        if mask_st != list(IDENTITY_ST):
            extra["maskSt"] = mask_st
        # dark emissions stay (strength 0): the menu may turn them up; vrm_patch drops them elsewhere
        color, level = emission_level(color, strength) if max(color[:3]) > 0 else (list(color[:3]) + list(color[3:]), 0.0)
        res.append({
            "index": i,
            "map": p.t(f"_EmissionMap{n}"),
            "mask": emask,
            "color": color,
            "strength": level,
            "baseColor": p.on(f"_EmissionBaseColorAsMap{n}"),
            "replace": p.on(f"_EmissionReplace{i}"),
            "pan": [round(x, 4) for x in p.c(f"_EmissionMap{n}Pan", (0, 0, 0, 0))[:2]],
            "maskPan": [round(x, 4) for x in p.c(f"_EmissionMask{n}Pan", (0, 0, 0, 0))[:2]],
            "hue": _hue(p, f"_EmissionHueShiftEnabled{n}", f"_EmissionHueShift{n}"),
            **extra,
        })
    res.sort(key=lambda e: e["strength"] <= 0)  # bright ones first when more than MAX_EMISSION are on
    return res[:MAX_EMISSION]


def glitter(p: Props) -> dict | None:
    """Glitter; brightness 0 stays (the menu may turn it up, FERN "Oily Skin"), vrm_patch drops it elsewhere."""
    if not p.on("_GlitterEnable"):
        return None
    mm = p.c("_GlitterMinMaxSize", (0.1, 0.5, 0, 1))
    return {
        "color": p.c("_GlitterColor"),
        "mask": mask(p, "_GlitterMask", "_GlitterMaskInvert", "_GlitterMaskGlobalMask"),
        "frequency": round(p.f("_GlitterFrequency", 300), 4),
        "size": round(p.f("_GlitterSize", 0.3), 4),
        "minMaxSize": [round(mm[0], 4), round(mm[1], 4)],
        "brightness": round(max(p.f("_GlitterBrightness", 1), 0.0), 4),
        "surfaceColor": round(p.f("_GlitterUseSurfaceColor"), 4),
        "bias": round(p.f("_GlitterBias", 0.8), 4),
        "jitter": round(p.f("_GlitterJitter", 1), 4),
        "angle": round(p.f("_GlitterAngleRange", 90), 4),
    }


RGB_CHANNELS = ("Red", "Green", "Blue", "Alpha")


def rgba_mask(tex: str | None, levels: list | None) -> str | None:
    """A mask of which all four channels are used: the texture, or a MASK_PREFIX string with its levels."""
    return MASK_PREFIX + json.dumps({"tex": tex, "rgba": levels}, sort_keys=True) if tex and levels else tex


def rgb_mask(p: Props, tex_st: dict) -> dict | None:
    """Poiyomi "RGBA Color Masking": up to 4 layers (red, green, blue, alpha), each colour × its texture blended onto the
    base colour where its channel of the mask texture is set (no mask = white). Only a mask texture on UV0 (not vertex
    colours). Layers with colour alpha 0 stay (FERN: lipstick toggles fade them in), vrm_patch drops them elsewhere.
    "index" = 0–3 (red … alpha)."""
    if not p.on("_RGBMaskEnabled") or int(p.f("_RGBMaskType")) != 0 or int(p.f("_RGBMaskUV")) != 0:
        return None
    vertex = p.c("_RGBMaskVertexMask", (0, 0, 0, 0))  # Poiyomi 11: vertex colours per channel instead of _RGBMaskType
    layers = []
    for i, ch in enumerate(RGB_CHANNELS):
        if p.f(f"_RGBA{ch}Enable", 1.0) < 0.5 or int(p.f(f"_{ch}TextureUV")) != 0:
            continue
        if f"_RGBA{ch}BlendType" in p.floats:
            blend = int(p.f(f"_RGBA{ch}BlendType"))
        else:  # before Poiyomi 9: one switch for all layers
            blend = 2 if p.on("_RGBBlendMultiplicative") else 0
        channel = int(p.f(f"_Rgb{ch}MaskChannel", i)) % 4 if i < 3 else 3
        if blend not in DECAL_BLENDS or vertex[channel] >= 0.5:
            continue
        layers.append({
            "index": i,
            "tex": p.t(f"_{ch}Texture"),
            "st": [round(x, 6) for x in tex_st.get(f"_{ch}Texture", IDENTITY_ST)],
            "color": p.c(f"_{ch}Color", (1, 1, 1, 1)),
            "blend": blend,
            "channel": channel,
        })
    if not layers:
        return None
    return {"mask": rgba_mask(p.t("_RGBMask"), rgba_levels(p, "_RGBMask")), "maskSt": [round(x, 6) for x in tex_st.get("_RGBMask", IDENTITY_ST)], "layers": layers}


POST_DEFAULT = {"tint": [1.0, 1.0, 1.0], "hue": 0.0, "saturation": 1.0, "brightness": 1.0}


def post(p: Props) -> dict | None:
    """Poiyomi post processing, the part the shader reproduces: tint (× RGB), hue, saturation, brightness."""
    if not p.on("_PostProcess"):
        return None
    tint = [round(a * b, 4) for a, b in zip(p.c("_PPTint")[:3], p.c("_PPRGB")[:3])]
    return {"tint": tint, "hue": round(p.f("_PPHue") % 1.0, 4), "saturation": round(p.f("_PPSaturation", 1.0), 4),
            "brightness": round(p.f("_PPBrightness", 1.0), 4)}


def outline(p: Props) -> dict | None:
    if not p.on("_EnableOutlines") or p.f("_LineWidth") <= 0:
        return None
    off = int(p.f("_OutlineMaskChannel")) > 3  # Poiyomi 11: 4 = no size mask
    return {"width": round(p.f("_LineWidth"), 4), "color": p.c("_LineColor"),
            "mask": None if off else mask(p, "_OutlineMask", "", "")}


# Poiyomi decal blend modes that can be baked (numbers of 8.x/9.x); 7.3 numbered subtract/divide 18/19
DECAL_BLENDS = {0, 1, 2, 5, 6, 7, 8, 9, 19, 20}
LEGACY_DECAL_BLEND = {18: 7}
IDENTITY_ST = [1.0, 1.0, 0.0, 0.0]


# Poiyomi 8/9 rendering presets (_Mode): 0 Opaque, 1 Cutout, 9 TransClipping, 2 Fade, 3 Transparent, 4 Additive,
# 5 Soft Additive, 6 Multiplicative, 7 2x Multiplicative. Additive/multiplicative are approximated with alpha blending.
CUTOUT_MODES = {1}
CLIPPED_BLEND_MODES = {9}


def visible_cutoff(p: Props) -> float:
    """Alpha cutoff for the exported material. Above 1 clips every pixel: that is how creators hide clothes
    (FERN: _Cutoff_TShirt = 1.001), and the menu shows those slots again. Then the plain _Cutoff counts, else 0.5."""
    cut = p.f("_Cutoff", 0.5)
    if cut > 1.0:
        base = float(p.floats.get("_Cutoff", 0.5))
        cut = base if base <= 1.0 else 0.5
    return round(cut, 4)


def alpha_map_mix(p: Props) -> dict:
    """Poiyomi 10+: the alpha map may mix all four channels and has a range and a gamma. Only what is not neutral."""
    res = {}
    channels = [round(p.f(f"_AlphaMask{c}", 1.0 if c == "R" else 0.0), 4) for c in "RGBA"]
    if channels != [1.0, 0.0, 0.0, 0.0]:
        blend = int(p.f("_AlphaMaskChannelBlendMode", 2))
        res.update(channels=channels, channel_blend=blend if blend in MASK_BLENDS else 2)
    span = p.c("_AlphaMaskMinMax", (0, 1, 0, 1))[:2]
    if span != [0.0, 1.0]:
        res["range"] = span
    if abs(p.f("_AlphaMaskGamma", 1.0) - 1.0) > 1e-3:
        res["gamma"] = round(p.f("_AlphaMaskGamma", 1.0), 4)
    levels = rgba_levels(p, "_AlphaMask")
    if levels:
        res["levels"] = levels
    return res


def alpha(p: Props, tex_st: dict) -> dict:
    """How the material uses alpha: glTF alphaMode (OPAQUE/MASK/BLEND), cutoff and the Poiyomi alpha map/offset to
    bake into the main texture's alpha channel."""
    mode = int(p.f("_Mode"))
    if mode <= 0 or p.on("_AlphaForceOpaque"):  # Poiyomi sets alpha to 1 before clipping/blending
        return {"alpha_mode": "OPAQUE"}
    cutoff = visible_cutoff(p) if mode in CUTOUT_MODES | CLIPPED_BLEND_MODES else 0.0
    if mode in CUTOUT_MODES and cutoff <= 0:
        # clip(alpha - 0) removes nothing (Lesi's legs under an alpha map) unless alpha to coverage thins out the
        # samples; the game draws without it, half coverage is the closest threshold (Muru's rings, ripped tank top)
        if not p.on("_AlphaToCoverage") and not p.on("_AlphaToMask"):  # _AlphaToMask: Poiyomi 7
            return {"alpha_mode": "OPAQUE"}
        cutoff = 0.5
    res = {"alpha_mode": "MASK" if mode in CUTOUT_MODES else "BLEND", "alpha_cutoff": cutoff}
    if res["alpha_mode"] == "BLEND" and p.on("_ZWrite"):
        res["zwrite"] = True  # parts of one mesh hide each other by depth (Rosary: the iris lies in front of the white)
    if abs(p.f("_AlphaMod")) > 1e-4:
        res["alpha_mod"] = round(p.f("_AlphaMod"), 4)
    mask, mask_mode = p.t("_AlphaMask"), int(p.f("_MainAlphaMaskMode", 2))
    if mask and 1 <= mask_mode <= 4 and int(p.f("_AlphaMaskUV")) == 0:
        res["alpha_mask"] = {"texture": mask, "mode": mask_mode, "invert": p.on("_AlphaMaskInvert"),
                             "scale": p.f("_AlphaMaskBlendStrength", p.f("_AlphaMaskScale", 1.0)), "offset": p.f("_AlphaMaskValue"),
                             "st": list(tex_st.get("_AlphaMask", IDENTITY_ST)), **alpha_map_mix(p)}
    return res


def image_size(path: str | None) -> tuple[int, int] | None:
    try:
        from PIL import Image  # noqa: PLC0415
        with Image.open(path) as im:
            return im.size
    except (ImportError, OSError, AttributeError):
        return None


def decal_scale(p: Props, i: int, n: str, tex: str | None) -> list[float]:
    """Scale of a decal; Poiyomi 10+ can fit it to the texture's aspect ratio (1 = shrink, 2 = grow)."""
    sx, sy = p.c(f"_DecalScale{n}", (1, 1, 1, 0))[:2]
    mode = int(p.f(f"_Decal{i}AspectRatioMode"))
    size = image_size(tex) if mode in (1, 2) and tex else None
    if size and size[0] != size[1]:
        wide, short = size[0] > size[1], min(size) / max(size)
        if mode == 1:
            sx, sy = (sx, sy * short) if wide else (sx * short, sy)
        else:
            sx, sy = (sx / short, sy) if wide else (sx, sy / short)
    return [round(sx, 6), round(sy, 6)]


def decal_adjust(p: Props, n: str) -> dict:
    """Poiyomi 10+ "Color Adjust" of one decal (same keys as avatar_spec.color_adjust), {} when off or neutral."""
    if not p.on(f"_DecalColorAdjustEnabled{n}"):
        return {}
    res = {"gamma": p.f(f"_DecalGamma{n}", 1.0) - 1.0, "saturation": p.f(f"_DecalSaturation{n}"),
           "chromatize": p.f(f"_DecalChromatize{n}"), "brightness": p.f(f"_DecalBrightness{n}")}
    res = {k: round(v + (k == "gamma"), 4) for k, v in res.items() if abs(v) > 1e-3}
    return {"adjust": res} if res else {}


def decals(p: Props, tex_st: dict) -> tuple[list[dict], int]:
    """Poiyomi decals (up to 4) for baking into the main texture: placement in UV space, colour, blend mode, alpha.
    Only decals on UV0 with a bakeable blend mode; returns (decals, number skipped). Animated values (toggles that
    fade a decal via its alpha) are already in the floats. Faded decals stay in the list (alpha 0, the menu may fade
    them in); "index" is the Poiyomi decal number 0–3."""
    res, skipped = [], 0
    for i, n in enumerate(("", "1", "2", "3")):
        if not p.on(f"_DecalEnabled{n}"):
            continue
        color = p.c(f"_DecalColor{n}")
        alpha = p.f(f"_DecalBlendAlpha{n}", 1.0)
        blend = int(p.f(f"_DecalBlendType{n}"))
        blend = LEGACY_DECAL_BLEND.get(blend, blend)
        if int(p.f(f"_DecalTexture{n}UV")) != 0 or blend not in DECAL_BLENDS:
            skipped += 1
            continue
        res.append({
            "index": i,
            "texture": p.t(f"_DecalTexture{n}"),
            "st": [round(x, 6) for x in tex_st.get(f"_DecalTexture{n}", IDENTITY_ST)],
            "color": color,
            "alpha": round(alpha, 4),
            "position": p.c(f"_DecalPosition{n}", (0.5, 0.5, 0, 0))[:2],
            "scale": decal_scale(p, i, n, p.t(f"_DecalTexture{n}")),
            "rotation": round(p.f(f"_DecalRotation{n}"), 4),
            "side": p.c(f"_DecalSideOffset{n}", (0, 0, 0, 0)),
            "tiled": p.on(f"_DecalTiled{n}"),
            "blend": blend,
            "hue": _hue(p, f"_DecalHueShiftEnabled{n}", f"_DecalHueShift{n}"),
            "maskChannel": int(p.f(f"_Decal{i}MaskChannel", i)),
            **decal_adjust(p, n),
        })
    return res, skipped


def decal_geometry(d: dict) -> tuple[list[float], list[float]]:
    """Placement of a decal for the shader, same maths as blender_export.decal_uv: rect = (lo u, lo v, hi u, hi v)
    of the decal rectangle, rot = (centre u, centre v, cos, sin) of the rotation around it."""
    so = d.get("side") or [0, 0, 0, 0]
    so = (-so[0], so[1], -so[2], so[3])
    px, py = d["position"]
    sx, sy = d["scale"]
    th = math.radians(d.get("rotation", 0.0))
    rot = [px + (so[0] + so[1]) / 2, py + (so[2] + so[3]) / 2, math.cos(th), math.sin(th)]
    rect = [-sx / 2 + px + so[0], -sy / 2 + py + so[2], sx / 2 + px + so[1], sy / 2 + py + so[3]]
    return [round(x, 6) for x in rect], [round(x, 6) for x in rot]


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


# Poiyomi _LightingMode: 0 TextureRamp, 1 Multilayer Math, 2 Wrapped, 3 Skin, 4 ShadeMap, 5 Flat, 6 Realistic,
# 7 Cloth, 8 SDF, 9 PBR (Poiyomi 11). The mod's shader knows four kinds: flat (the mod's global shading setting), toon (shadow colour
# with border and blur), ramp (texture by half Lambert) and lambert (with wrap).
LIGHT_KINDS = ("flat", "toon", "ramp", "lambert")


def lighting(p: Props) -> dict | None:
    """Shading of the material; None = flat (the mod's global shading setting decides, as before)."""
    if "_LightingMode" not in p.floats:
        return None
    mode = int(p.f("_LightingMode", 5))
    strength = max(0.0, min(1.0, p.f("_ShadowStrength", 1.0))) if mode != 9 else 1.0  # PBR has no shadow strength
    if strength < 0.01 or mode in (5, 7, 8):
        return None  # flat, or modes not reproduced (cloth, SDF face shadows)
    res = {"kind": "", "strength": round(strength, 4), "border": 0.5, "blur": 0.1, "offset": 0.0, "wrap": 0.0,
           "color": [1.0, 1.0, 1.0, 1.0]}
    if mode == 0:
        tex = p.t("_ToonRamp")
        if tex:
            res.update(kind="ramp", tex=tex, offset=round(p.f("_ShadowOffset", 0.0), 4))
        else:  # Poiyomi's default ramp lies in the Poiyomi package: a soft step to grey
            res.update(kind="toon", border=round(0.5 - p.f("_ShadowOffset", 0.0) * 0.5, 4), blur=0.3,
                       color=[0.6, 0.6, 0.6, 1.0])
    elif mode == 1:
        res.update(kind="toon", border=round(p.f("_ShadowBorder", 0.5), 4), blur=round(p.f("_ShadowBlur", 0.1), 4),
                   color=p.c("_ShadowColor", (0.7, 0.75, 0.85, 1.0)))
    elif mode == 4:
        res.update(kind="toon", border=round(p.f("_BaseColor_Step", 0.5), 4),
                   blur=round(max(p.f("_BaseShade_Feather", 0.0001), 0.0001), 4), color=p.c("_1st_ShadeColor"))
    elif mode == 2:
        res.update(kind="lambert", wrap=round(max(0.0, p.f("_LightingWrappedWrap", 0.0)), 4))
    else:  # 3 skin, 6 realistic, 9 PBR (only its shading, no reflections)
        res.update(kind="lambert")
    if res["kind"] == "toon" and min(res["color"][:3]) > 0.99:
        return None  # white shadow colour: no shading at all
    return res


def toon_params(floats: dict, colors: dict, textures: dict, suffix: str | None, tex_path, tex_st: dict | None = None,
                keywords=frozenset()) -> dict:
    """Description for the toon shader. tex_path: guid -> file path or None; tex_st: tiling/offset per texture."""
    p = Props(floats, colors, textures, suffix, tex_path)
    res = {
        "rim": rims(p),
        "matcap": matcaps(p),
        "emission": emissions(p, keywords, tex_st),
    }
    n = normal(p, tex_st or {})
    if n:
        res["normal"] = n
    light = lighting(p)
    if light:
        res["lighting"] = light
    g = glitter(p)
    if g:
        res["glitter"] = g
    rgb = rgb_mask(p, tex_st or {})
    if rgb:
        res["rgbMask"] = rgb
    pp = post(p)
    if pp:
        res["post"] = pp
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
