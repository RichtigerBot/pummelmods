"""Stand-ins for shaders the game cannot run. A material without a main texture would show plain white there: procedural
eyes (NeonGamer "Heart Eye", "Abyssal": Mizuki, Kuroshi, Muru) get a drawn iris, crystal and glass shaders become clear."""
from __future__ import annotations

import hashlib
import json
import math
import os
import re

GLASS_ALPHA = 0.2
_kinds: dict[str, str | None] = {}


def shader_kind(source: str) -> str | None:
    """"eye", "glass" or None (known toon shaders, everything else) from a .shader file's text."""
    m = re.search(r'\bShader\s*"([^"]+)"', source)
    name = m.group(1).lower() if m else ""
    if not name or any(k in name for k in ("poiyomi", "liltoon", "standard")):
        return None
    if re.search(r"(^|[^a-z])eyes?([^a-z]|$)", name):
        return "eye"
    if "GrabPass" in source or re.search(r'"Queue"\s*=\s*"Transparent', source) or "glass" in name:
        return "glass"
    return None


def material_kind(mat, idx) -> str | None:
    path = idx.get(getattr(mat, "shader", None))
    if not path or not path.lower().endswith(".shader"):
        return None
    if path not in _kinds:
        with open(path, encoding="utf-8", errors="replace") as f:
            _kinds[path] = shader_kind(f.read())
    return _kinds[path]


def eye_texture(mat, folder: str) -> str | None:
    """PNG of a simple iris: these shaders draw around the middle of UV0. Heart pupil for "Heart Eye" materials."""
    try:
        from PIL import Image, ImageDraw  # noqa: PLC0415
    except ImportError:
        return None
    color = [max(0.0, c) for c in (mat.colors.get("_MainColor") or (1, 1, 1, 1))[:3]]
    top = max(max(color), 1e-3)
    color = [c / top for c in color]
    pupil = min(0.6, max(0.1, mat.floats.get("_PupilSize", 0.3)))
    heart = "_PedalVisibility" in mat.floats or "_PedalVisability" in mat.floats
    key = hashlib.sha256(json.dumps(["eye1", color, pupil, heart]).encode()).hexdigest()[:16]
    path = os.path.join(folder, f"eye-{key}.png")
    if os.path.isfile(path):
        return path
    n = 512
    im = Image.new("RGB", (n, n), (6, 6, 8))
    d = ImageDraw.Draw(im)

    def disc(r, c, x=0.5, y=0.5):
        d.ellipse([(x - r) * n, (y - r) * n, (x + r) * n, (y + r) * n], fill=tuple(int(255 * max(0.0, min(1.0, v))) for v in c))

    for i in range(64):  # dark rim, brighter towards the middle
        r = 0.46 * (1 - i / 64)
        disc(r, [c * (0.10 + 0.55 * min(1.0, i / 26)) for c in color])
    for k in range(72):  # fine iris lines
        a = 2 * math.pi * k / 72
        r0, r1 = 0.17 + 0.05 * (k % 3), 0.40 - 0.03 * (k % 2)
        d.line([(0.5 + r0 * math.cos(a)) * n, (0.5 + r0 * math.sin(a)) * n, (0.5 + r1 * math.cos(a)) * n, (0.5 + r1 * math.sin(a)) * n],
               fill=tuple(int(255 * c * (0.42 if k % 2 else 0.85)) for c in color), width=3)
    size = 0.2 + 0.25 * pupil

    def heart_points(s):
        pts = []
        for k in range(90):
            t = 2 * math.pi * k / 90
            pts.append(((0.5 + s * 16 * math.sin(t) ** 3 / 34) * n,
                        (0.5 - s * (13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)) / 34) * n))
        return pts

    if heart:
        d.polygon(heart_points(size * 1.12), fill=tuple(int(255 * c) for c in color))
        d.polygon(heart_points(size), fill=(4, 4, 6))
    else:
        disc(size * 0.5, (0.015, 0.015, 0.02))
    disc(0.045, (1, 1, 1), 0.38, 0.33)
    os.makedirs(folder, exist_ok=True)
    im.resize((256, 256), Image.LANCZOS).save(path)
    return path
