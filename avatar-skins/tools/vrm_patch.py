"""Add the VRM 0.x humanoid extension to a glb.

Usage: python3 vrm_patch.py in.glb out.vrm "<title>" <fbx.meta>
The bone mapping comes from the humanDescription of the Unity FBX meta file.
"""
from __future__ import annotations

import json
import os
import re
import struct
import sys
import zlib

GLB_MAGIC = 0x46546C67
CHUNK_JSON = 0x4E4F534A
CHUNK_BIN = 0x004E4942


def read_glb(data: bytes) -> tuple[dict, bytes]:
    magic, version, length = struct.unpack_from("<III", data, 0)
    if magic != GLB_MAGIC or version != 2:
        raise ValueError("not a glb 2 file")
    off = 12
    js, binary = None, b""
    while off < length:
        clen, ctype = struct.unpack_from("<II", data, off)
        chunk = data[off + 8: off + 8 + clen]
        if ctype == CHUNK_JSON:
            js = json.loads(chunk.decode("utf-8"))
        elif ctype == CHUNK_BIN:
            binary = bytes(chunk)
        off += 8 + clen
    if js is None:
        raise ValueError("glb without JSON")
    return js, binary


def write_glb(js: dict, binary: bytes) -> bytes:
    jb = json.dumps(js, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    jb += b" " * ((4 - len(jb) % 4) % 4)
    bb = binary + b"\0" * ((4 - len(binary) % 4) % 4)
    total = 12 + 8 + len(jb) + (8 + len(bb) if bb else 0)
    out = struct.pack("<III", GLB_MAGIC, 2, total) + struct.pack("<II", len(jb), CHUNK_JSON) + jb
    if bb:
        out += struct.pack("<II", len(bb), CHUNK_BIN) + bb
    return out


def vrm_bone_name(unity_human_name: str) -> str:
    """'Left Thumb Proximal' -> 'leftThumbProximal', 'LeftUpperLeg' -> 'leftUpperLeg'."""
    parts = re.findall(r"[A-Z][a-z]*|[a-z]+", unity_human_name.replace(" ", ""))
    s = "".join(parts)
    return s[:1].lower() + s[1:]


def humanoid_from_meta(meta_text: str) -> dict[str, str]:
    """humanName -> boneName from the humanDescription of a Unity meta file."""
    import yaml
    d = yaml.safe_load(meta_text)
    human = d["ModelImporter"]["humanDescription"]["human"]
    return {h["humanName"]: h["boneName"] for h in human}


REQUIRED = ["hips", "spine", "head", "leftUpperArm", "leftLowerArm", "leftHand", "rightUpperArm", "rightLowerArm",
            "rightHand", "leftUpperLeg", "leftLowerLeg", "leftFoot", "rightUpperLeg", "rightLowerLeg", "rightFoot"]


def add_vrm(js: dict, human: dict[str, str], title: str) -> list[str]:
    """Adds extensions.VRM; returns missing bones (not in the glb)."""
    by_name = {}
    nodes = js.get("nodes", [])
    for mesh_pass in (False, True):  # bones before meshes of the same name (Koda: bone "Head" and mesh "Head")
        for i, n in enumerate(nodes):
            if ("mesh" in n) == mesh_pass:
                by_name.setdefault(n.get("name"), i)
    bones, missing = [], []
    for human_name, bone in human.items():
        vb = vrm_bone_name(human_name)
        if bone not in by_name:
            # Unity numbers a bone whose name a mesh already has ("Head 1"); Blender keeps "Head" (task 018)
            bone = re.sub(r" \d+$", "", bone)
        if bone in by_name:
            bones.append({"bone": vb, "node": by_name[bone], "useDefaultValues": True})
        else:
            missing.append(f"{vb}={bone}")
    have = {b["bone"] for b in bones}
    lacking = [r for r in REQUIRED if r not in have]
    if lacking:
        raise ValueError("required bones missing: " + ", ".join(lacking))
    js.setdefault("extensionsUsed", [])
    if "VRM" not in js["extensionsUsed"]:
        js["extensionsUsed"].append("VRM")
    js.setdefault("extensions", {})["VRM"] = {
        "exporterVersion": "avatar-skins",
        "specVersion": "0.0",
        "meta": {"title": title, "version": "1", "author": "", "allowedUserName": "OnlyAuthor",
                 "violentUssageName": "Disallow", "sexualUssageName": "Disallow",
                 "commercialUssageName": "Disallow", "licenseName": "Other"},
        "humanoid": {"humanBones": sorted(bones, key=lambda b: b["bone"])},
    }
    return missing


def append_image(js: dict, binary: bytes, data: bytes, mime: str) -> tuple[int, bytes]:
    """Append an image as bufferView to the BIN chunk; returns (image index, new BIN)."""
    pad = (4 - len(binary) % 4) % 4
    binary = binary + b"\0" * pad
    offset = len(binary)
    binary += data
    bufs = js.setdefault("buffers", [{"byteLength": 0}])
    views = js.setdefault("bufferViews", [])
    views.append({"buffer": 0, "byteOffset": offset, "byteLength": len(data)})
    bufs[0]["byteLength"] = len(binary)
    images = js.setdefault("images", [])
    images.append({"bufferView": len(views) - 1, "mimeType": mime})
    return len(images) - 1, binary


def encode_image(path: str, max_side: int) -> tuple[bytes, str]:
    """Shrink an image and encode it as PNG."""
    from PIL import Image
    import io
    from toon_params import MASK_PREFIX
    if path.startswith(MASK_PREFIX):
        return calculated_mask(json.loads(path[len(MASK_PREFIX):]), max_side), "image/png"
    with Image.open(path) as im:
        im.load()
        if max(im.size) > max_side:
            f = max_side / max(im.size)
            im = im.resize((max(1, int(im.size[0] * f)), max(1, int(im.size[1] * f))), Image.LANCZOS)
        if im.mode not in ("RGB", "RGBA"):
            im = im.convert("RGBA")
        buf = io.BytesIO()
        im.save(buf, "PNG", optimize=True)
        return buf.getvalue(), "image/png"


def tiled(im, st, size):
    """Grey image repeated with Unity's tiling and offset (x, y, offset x, offset y; V runs upwards)."""
    from PIL import Image
    w, h = size
    tw, th = (max(1, min(n, round(s / max(abs(k), 1e-3)))) for n, s, k in zip(im.size, size, st))
    px = im.resize((tw, th), Image.LANCZOS).tobytes()
    cols = [int((((x + 0.5) / w * st[0] + st[2]) % 1.0) * tw) % tw for x in range(w)]
    rows = [int((1.0 - ((1.0 - (y + 0.5) / h) * st[1] + st[3]) % 1.0) * th) % th for y in range(h)]
    return Image.frombytes("L", size, b"".join(bytes([px[r * tw + c] for c in cols]) for r in rows))


def calculated_mask(spec: dict, max_side: int) -> bytes:
    """PNG (grey as RGB) of a mask from toon_params.mask. An unreadable texture counts as white, as a missing one."""
    from PIL import Image, ImageChops
    import io
    from toon_params import mask_pixels

    if spec.get("rgba"):  # all four channels, each with its own levels
        from toon_params import apply_levels
        with Image.open(spec["tex"]) as im:
            im = im.convert("RGBA")
        f = min(1.0, max_side / max(im.size))
        im = im.resize((max(1, int(im.size[0] * f)), max(1, int(im.size[1] * f))), Image.LANCZOS)
        im = Image.merge("RGBA", [ch.point([int(max(0.0, min(1.0, apply_levels(x / 255, lv))) * 255 + 0.5) for x in range(256)]) if lv else ch
                                  for ch, lv in zip(im.split(), spec["rgba"])])
        buf = io.BytesIO()
        im.save(buf, "PNG", optimize=True)
        return buf.getvalue()

    def channel(d):
        if not d or not d.get("tex"):
            return None
        try:
            with Image.open(d["tex"]) as im:
                return im.convert("RGBA").getchannel(d["channel"])
        except OSError as e:
            print(f"Mask skipped: {d['tex']} ({e})")
            return None

    def brightness(path):
        if not path:
            return None
        try:
            with Image.open(path) as im:
                r, g, b = im.convert("RGB").split()
                return ImageChops.lighter(ImageChops.lighter(r, g), b)
        except OSError as e:
            print(f"Mask skipped: {path} ({e})")
            return None

    own, glob, bright = channel(spec), channel(spec.get("global")), brightness(spec.get("bright"))
    big = [im.size for im in (own, glob, bright) if im]
    w, h = max(big) if big else (4, 4)
    f = min(1.0, max_side / max(w, h))
    size = (max(1, int(w * f)), max(1, int(h * f)))
    if own and spec.get("st"):
        own = tiled(own, spec["st"], size)
    data = [im.resize(size, Image.LANCZOS).tobytes() if im else None for im in (own, glob, bright)]
    buf = io.BytesIO()
    Image.frombytes("L", size, mask_pixels(spec, data[0], data[1], size[0] * size[1], data[2])).convert("RGB").save(buf, "PNG", optimize=True)
    return buf.getvalue()


_BLENDER_SUFFIX = re.compile(r"\.\d{3}$")


_TILE_SUFFIX = re.compile(r"#t\d+_\d+$")


PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
PNG_CHANNELS = {0: 1, 2: 3, 4: 2, 6: 4}


def png_rows(raw: bytes, stride: int, bpp: int, height: int):
    """Rows of an unpacked, not interlaced PNG without their row filter."""
    prev = bytearray(stride)
    for y in range(height):
        at = y * (stride + 1)
        kind, row = raw[at], bytearray(raw[at + 1:at + 1 + stride])
        if kind == 1:
            for i in range(bpp, stride):
                row[i] = (row[i] + row[i - bpp]) & 255
        elif kind == 2:
            row = bytearray((a + b) & 255 for a, b in zip(row, prev))
        elif kind == 3:
            for i in range(stride):
                row[i] = (row[i] + ((row[i - bpp] if i >= bpp else 0) + prev[i] >> 1)) & 255
        elif kind == 4:
            for i in range(stride):
                a, b, c = (row[i - bpp], prev[i], prev[i - bpp]) if i >= bpp else (0, prev[i], 0)
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                row[i] = (row[i] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        yield row
        prev = row


def png_to_8bit(data: bytes) -> bytes:
    """A PNG with 16 bits per channel as one with 8 (several times smaller, no visible difference); others unchanged."""
    if data[:8] != PNG_SIGNATURE:
        return data
    w, h, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", data[16:29])
    if depth != 16 or interlace or color not in PNG_CHANNELS:
        return data
    off, idat, keep = 8, [], []
    while off + 8 <= len(data):
        n, kind = struct.unpack(">I4s", data[off:off + 8])
        if kind == b"IDAT":
            idat.append(data[off + 8:off + 8 + n])
        elif kind in (b"sRGB", b"gAMA", b"cHRM", b"iCCP"):  # how the values are meant; must stay the same
            keep.append((kind, data[off + 8:off + 8 + n]))
        off += 12 + n
    ch = PNG_CHANNELS[color]
    cost = bytes(min(x, 256 - x) for x in range(256))
    out, prev = bytearray(), bytes(w * ch)
    for row in png_rows(zlib.decompress(b"".join(idat)), w * ch * 2, ch * 2, h):
        row = bytes((a * 65280 + b * 255 + 32895) >> 16 for a, b in zip(row[::2], row[1::2]))  # rounded value / 257
        sub = bytes((a - b) & 255 for a, b in zip(row, bytes(ch) + row))
        up = bytes((a - b) & 255 for a, b in zip(row, prev))
        kind, best = min(((0, row), (1, sub), (2, up)), key=lambda x: sum(x[1].translate(cost)))
        out.append(kind)
        out += best
        prev = row
    chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))  # noqa: E731
    return PNG_SIGNATURE + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, color, 0, 0, 0)) + \
        b"".join(chunk(k, d) for k, d in keep) + chunk(b"IDAT", zlib.compress(bytes(out), 9)) + chunk(b"IEND", b"")


def shrink_images(js: dict, binary: bytes) -> tuple[bytes, int]:
    """Writes 16-bit images as 8-bit and packs the buffer again; returns (buffer, saved bytes). The mod does not share
    files above 60 MB, and 16-bit textures alone were 30 MB of Ember."""
    new = {}
    for im in js.get("images", []):
        v = im.get("bufferView")
        if v is not None and v not in new:
            view = js["bufferViews"][v]
            at = view.get("byteOffset", 0)
            old = binary[at:at + view["byteLength"]]
            small = png_to_8bit(old)
            if len(small) < len(old):
                new[v] = small
    if not new:
        return binary, 0
    packed = repack(js, binary, new)
    return packed, len(binary) - len(packed)


def repack(js: dict, binary: bytes, new: dict) -> bytes:
    """Writes the buffer again with new contents for some buffer views (index -> bytes; b"" = no longer used)."""
    parts, size = [], 0
    for i, view in enumerate(js["bufferViews"]):
        at = view.get("byteOffset", 0)
        data = new[i] if i in new else binary[at:at + view["byteLength"]]
        view["byteOffset"], view["byteLength"] = size, len(data)
        data += b"\0" * (-len(data) % 4)
        parts.append(data)
        size += len(data)
    js["buffers"][0]["byteLength"] = size
    return b"".join(parts)


FIT_BYTES = 57 * 1024 * 1024  # the mod does not share files above 60 MB


def fit_size(js: dict, binary: bytes, limit: int = FIT_BYTES) -> tuple[bytes, int]:
    """Makes a file that is too big to share fit: equal images are stored once, then the biggest textures are halved, down
    to 512 pixels; normal maps and masks first, colours only after them. Returns (buffer, halved images)."""
    if len(binary) <= limit:
        return binary, 0
    from PIL import Image  # noqa: PLC0415
    import io  # noqa: PLC0415

    def content(v):
        at = js["bufferViews"][v].get("byteOffset", 0)
        return binary[at:at + js["bufferViews"][v]["byteLength"]]

    first, new = {}, {}
    for im in js.get("images", []):
        v = im.get("bufferView")
        if v is None:
            continue
        keep = first.setdefault(content(v), v)
        if keep != v:
            im["bufferView"], new[v] = keep, b"\0\0\0\0"  # an empty view is not allowed
    colours = set()
    for m in js.get("materials", []):
        t = (m.get("pbrMetallicRoughness", {}).get("baseColorTexture") or {}).get("index")
        if t is not None:
            colours.add(js["images"][js["textures"][t]["source"]].get("bufferView"))
    size = len(binary) - sum(js["bufferViews"][v]["byteLength"] - 4 for v in new)
    halved = 0
    mime = {im["bufferView"]: im.get("mimeType") for im in js.get("images", []) if "bufferView" in im}
    for v in sorted(first.values(), key=lambda v: (v in colours, -js["bufferViews"][v]["byteLength"])):
        if size <= limit:
            break
        if mime.get(v) != "image/png":
            continue
        old = content(v)
        with Image.open(io.BytesIO(old)) as im:
            if max(im.size) <= 512 or im.mode not in ("RGB", "RGBA", "L", "LA"):
                continue
            buf = io.BytesIO()
            im.resize((max(1, im.size[0] // 2), max(1, im.size[1] // 2)), Image.LANCZOS).save(buf, "PNG", optimize=True)
        if len(buf.getvalue()) < len(old):
            new[v] = buf.getvalue()
            size -= len(old) - len(new[v])
            halved += 1
    return repack(js, binary, new), halved


def canonical_material(name: str) -> str:
    """glb material name without Blender's .NNN suffix; a split-off UV tile keeps its "#t<row>_<col>"."""
    m = _TILE_SUFFIX.search(name)
    base, tile = (name[:m.start()], m.group(0)) if m else (name, "")
    return _BLENDER_SUFFIX.sub("", base) + tile


def spec_lookup(name: str, by_name: dict):
    """Value for a glb material name (<Mesh>_<FBX material>), also with Blender's .NNN suffix; split-off UV tiles
    (…#t<row>_<col>) use the values of their material."""
    if name in by_name:
        return by_name[name]
    untiled = _TILE_SUFFIX.sub("", name)  # "Body_Material.001#t0_1": the FBX name itself may end in .001
    if untiled in by_name:
        return by_name[untiled]
    return by_name.get(_TILE_SUFFIX.sub("", canonical_material(name)))


ICON_SIDE = 128  # px, radial icons


def embed_icons(js: dict, binary: bytes, expr: dict, encode=encode_image) -> bytes:
    """Menu icons (texture paths from the converter) become images in the glb; in expr the paths are replaced by
    image indices (-1 / dropped when missing). Same file → same image."""
    cache: dict[str, int] = {}

    def index_of(path):
        nonlocal binary
        if not path:
            return -1
        if path not in cache:
            try:
                data, mime = encode(path, ICON_SIDE)
                cache[path], binary = append_image(js, binary, data, mime)
            except Exception as e:  # noqa: BLE001  unreadable icon: entry without picture
                print(f"Icon skipped: {path} ({e})")
                cache[path] = -1
        return cache[path]

    for c in expr.get("controls", []):
        c["icon"] = index_of(c.get("icon"))
        if "option_icons" in c:
            c["option_icons"] = [index_of(p) for p in c["option_icons"]]
    icons = {k: index_of(v) for k, v in (expr.get("icons") or {}).items()}
    expr["icons"] = {k: v for k, v in icons.items() if v >= 0}
    return binary


VARIANT_SEP = "@v"  # <slot>@v<k>: material the menu swaps in (same names as blender_export.variant_material_name)


def base_slot(slot: str) -> str:
    return slot.split(VARIANT_SEP)[0]


def with_variants(spec: dict) -> dict:
    """Spec with the swapped-in materials as extra slots (<slot>@v<k>), so toon, alpha, colour and decal values
    are looked up for them like for any material."""
    variants = spec.get("variants") or {}
    if not variants:
        return spec
    meshes = {}
    for mesh, ms in spec.get("meshes", {}).items():
        slots = dict(ms.get("slots", {}))
        for slot, lst in variants.get(mesh, {}).items():
            for k, v in enumerate(lst):
                slots[f"{slot}{VARIANT_SEP}{k}"] = v["slot"]
        meshes[mesh] = dict(ms, slots=slots)
    return dict(spec, meshes=meshes)


def add_variant_extras(js: dict, spec: dict) -> int:
    """Marks the swapped-in materials (extras.avatarSkinsVariant: mesh, slot, Unity material name); the mod puts them
    on the slot when a menu entry asks for that material. Returns the count."""
    names = {f"{mesh}_{slot}{VARIANT_SEP}{k}": {"mesh": mesh, "slot": slot, "name": v["name"]}
             for mesh, slots in (spec.get("variants") or {}).items() for slot, lst in slots.items() for k, v in enumerate(lst)}
    n = 0
    for m in js.get("materials", []):
        v = names.get(canonical_material(m.get("name", "")))
        if v:
            m.setdefault("extras", {})["avatarSkinsVariant"] = v
            n += 1
    return n


def add_expressions(js: dict, expr: dict) -> int:
    """In-game menu (task 003): extras.avatarSkins.expressions, and on each material the slot name it belongs to
    (extras.avatarSkinsSlot, as used in the effects). Returns the number of menu entries."""
    controls = expr.get("controls", [])
    if not controls:
        return 0
    out = {"controls": controls}
    if expr.get("base"):
        out["base"] = expr["base"]
    if expr.get("icons"):
        out["icons"] = expr["icons"]
    js.setdefault("extras", {}).setdefault("avatarSkins", {})["expressions"] = out
    mats, meshes = js.get("materials", []), js.get("meshes", [])
    used = effect_slots(controls)
    for node in js.get("nodes", []):
        if "mesh" not in node:
            continue
        prefix = node.get("name", "") + "_"
        for prim in meshes[node["mesh"]].get("primitives", []):
            if "material" not in prim:
                continue
            m = mats[prim["material"]]
            slot = menu_slot(m.get("name", ""), prefix, used.get(node.get("name", ""), set()))
            if slot is not None:
                m.setdefault("extras", {})["avatarSkinsSlot"] = slot
    return len(controls)


def effect_slots(controls: list) -> dict[str, set]:
    """Mesh -> slot names the menu effects use (colors, decals, materials …)."""
    res: dict[str, set] = {}
    for c in controls:
        for e in c.get("effects") or []:
            for v in e.values():
                if isinstance(v, dict):
                    for mesh, slots in v.items():
                        if isinstance(slots, dict):
                            # also without the tile: ANZO "Material.016#t0_0" lost its ".016" and the entry did nothing
                            res.setdefault(mesh, set()).update(slots, (_TILE_SUFFIX.sub("", s) for s in slots))
    return res


def menu_slot(mat_name: str, prefix: str, used: set) -> str | None:
    """Slot name of a glb material as the effects use it. FBX slot names may end in ".001" themselves (mizuki's body
    "Material.001"): such a name stays when the menu uses it; otherwise Blender's duplicate suffix goes. A split-off
    UV tile keeps its "#t<row>_<col>"."""
    m = _TILE_SUFFIX.search(mat_name)
    base, tile = (mat_name[:m.start()], m.group(0)) if m else (mat_name, "")
    if not base.startswith(prefix):
        return None
    raw = base[len(prefix):]
    return (raw if raw in used else _BLENDER_SUFFIX.sub("", raw)) + tile


def set_alpha_modes(js: dict, spec: dict) -> dict[str, int]:
    """glTF alphaMode/alphaCutoff from the spec (Blender 5 writes BLEND for every material with linked alpha) and the
    material colour's alpha as baseColorFactor alpha. Returns a count per mode."""
    by_name = {}
    for mesh, ms in spec.get("meshes", {}).items():
        for slot, s in ms.get("slots", {}).items():
            if s.get("alpha_mode"):
                by_name[f"{mesh}_{slot}"] = s
    counts: dict[str, int] = {}
    for m in js.get("materials", []):
        s = spec_lookup(m.get("name", ""), by_name)
        if s is None:
            continue
        mode = s["alpha_mode"]
        m["alphaMode"] = mode
        m.pop("alphaCutoff", None)
        if mode == "MASK":
            m["alphaCutoff"] = float(s.get("alpha_cutoff", 0.5))
        if mode == "BLEND" and s.get("zwrite"):  # value = alpha below which nothing is drawn (it would still hide what is behind)
            m.setdefault("extras", {})["avatarSkinsZWrite"] = round(min(0.99, max(0.02, float(s.get("alpha_cutoff") or 0))), 4)
        if mode != "OPAQUE":
            pbr = m.setdefault("pbrMetallicRoughness", {})
            f = list(pbr.get("baseColorFactor", [1.0, 1.0, 1.0, 1.0]))
            color = s.get("color") or []
            f[3] = float(color[3]) if len(color) > 3 else 1.0
            if f != [1.0, 1.0, 1.0, 1.0]:
                pbr["baseColorFactor"] = f
        counts[mode] = counts.get(mode, 0) + 1
    return counts


def patch_alpha_file(path: str, spec_path: str):
    """set_alpha_modes on a glb file in place (3D preview model)."""
    with open(spec_path, encoding="utf-8") as f:
        spec = json.load(f)
    with open(path, "rb") as f:
        js, binary = read_glb(f.read())
    counts = set_alpha_modes(js, spec)
    with open(path, "wb") as f:
        f.write(write_glb(js, binary))
    return counts


def runtime_slots(expr: dict | None, kind: str) -> set[str]:
    """<Mesh>_<slot> of the materials whose effects of this kind ("colors", "decals", "emissions", "rgbmasks",
    "matcaps", "glitter", "post") the menu changes."""
    out = set()
    for c in (expr or {}).get("controls", []):
        for e in c.get("effects", []):
            for mesh, slots in e.get(kind, {}).items():
                out.update(f"{mesh}_{slot}" for slot in slots)
    return out


def add_toon(js: dict, binary: bytes, spec: dict, max_side: int = 512, encode=encode_image,
             expr: dict | None = None) -> tuple[bytes, int]:
    """Attach toon descriptions from the spec to the glb materials (extras.avatarSkinsToon).
    Material names in the glb: <Mesh>_<FBX material>. Dark emissions (strength 0) only stay where the menu
    turns them up. Returns (new BIN, number of materials)."""
    from toon_params import replace_textures
    by_name = {f"{mesh}_{slot}": runtime_toon(s["toon"], f"{mesh}_{base_slot(slot)}", expr)
               for mesh, ms in spec.get("meshes", {}).items() for slot, s in ms.get("slots", {}).items()
               if s.get("toon") is not None}
    cache: dict[tuple, int] = {}

    def index_of(path, side=max_side):
        nonlocal binary
        if not path:
            return -1
        if (path, side) not in cache:
            try:
                data, mime = encode(path, side)
            except Exception as e:  # missing/unreadable texture: effect without texture
                print(f"Texture skipped: {path} ({e})")
                cache[(path, side)] = -1
                return -1
            cache[(path, side)], binary = append_image(js, binary, data, mime)
        return cache[(path, side)]

    count = 0
    for m in js.get("materials", []):
        toon = spec_lookup(m.get("name", ""), by_name)
        if toon is None:
            continue
        rgb = toon.get("rgbMask")
        out = replace_textures({k: v for k, v in toon.items() if k != "rgbMask"}, index_of)
        if rgb:  # colour masks lie in the main texture's UV space: as sharp as the decals
            out["rgbMask"] = replace_textures(rgb, lambda p: index_of(p, DECAL_SIDE))
        m.setdefault("extras", {})["avatarSkinsToon"] = out
        count += 1
    return binary, count


def runtime_toon(toon: dict, name: str, expr: dict | None) -> dict:
    """Drops what is invisible unless the menu changes it for this material (<Mesh>_<slot>): dark emissions,
    glitter at brightness 0, matcaps without blend amount, colour mask layers with alpha 0, post processing at its neutral values."""
    from toon_params import POST_DEFAULT, matcap_visible
    toon = dict(toon)
    if name not in runtime_slots(expr, "matcaps") and not all(matcap_visible(m) for m in toon.get("matcap", [])):
        toon["matcap"] = [m for m in toon["matcap"] if matcap_visible(m)]
    if name not in runtime_slots(expr, "emissions") and any(e.get("strength", 0) <= 0 for e in toon.get("emission", [])):
        toon["emission"] = [e for e in toon["emission"] if e.get("strength", 0) > 0]
    g = toon.get("glitter")
    if g and g.get("brightness", 0) <= 0 and name not in runtime_slots(expr, "glitter"):
        del toon["glitter"]
    rgb = toon.get("rgbMask")
    if rgb and name not in runtime_slots(expr, "rgbmasks"):
        layers = [l for l in rgb.get("layers", []) if (l.get("color") or [1, 1, 1, 1])[3] > 0]
        if layers:
            toon["rgbMask"] = dict(rgb, layers=layers)
        else:
            del toon["rgbMask"]
    pp = toon.get("post")
    if pp and name not in runtime_slots(expr, "post") and all(pp.get(k) == v for k, v in POST_DEFAULT.items()):
        del toon["post"]
    return toon


def set_bone_scales(js: dict, bones: dict) -> list[str]:
    """Bakes the FX default scale of transforms into the nodes (scale 0 hides hair styles, ears etc. that the
    menu shows again). Humanoid bones stay. Returns the names of the changed nodes."""
    human = {b["node"] for b in js.get("extensions", {}).get("VRM", {}).get("humanoid", {}).get("humanBones", [])}
    done = []
    for i, n in enumerate(js.get("nodes", [])):
        v = bones.get(n.get("name"))
        if v is None or i in human or abs(v - 1.0) <= 1e-3 or n.get("name") in done:
            continue
        n["scale"] = [float(v)] * 3
        n.pop("matrix", None)
        done.append(n["name"])
    return done


def add_color_defaults(js: dict, spec: dict, expr: dict) -> int:
    """Materials whose colour the menu changes (effects "colors"): the default hue, tint and colour adjust as
    extras.avatarSkinsColor (with the alpha mod), applied by the shader (the export leaves them out of the texture). Returns the count."""
    from viewer import adjust_triple  # noqa: PLC0415
    by_name = {}
    for c in expr.get("controls", []):
        for e in c.get("effects", []):
            for mesh, slots in e.get("colors", {}).items():
                for slot in slots:
                    for key, s in spec.get("meshes", {}).get(mesh, {}).get("slots", {}).items():
                        if base_slot(key) == slot:  # with its swapped-in materials
                            by_name[f"{mesh}_{key}"] = s
    n = 0
    for m in js.get("materials", []):
        s = spec_lookup(m.get("name", ""), by_name)
        if s is None:
            continue
        color = list(s.get("color") or [1, 1, 1])
        m.setdefault("extras", {})["avatarSkinsColor"] = {
            "hue": round(float(s.get("hue_shift", 0.0)) % 1.0, 4), "tint": [float(x) for x in color[:3]],
            "adjust": adjust_triple(s.get("color_adjust")), "alphaMod": round(float(s.get("alpha_mod", 0.0)), 4)}
        n += 1
    return n


DECAL_SIDE = 1024  # px, decal textures and masks drawn by the shader


def add_runtime_decals(js: dict, binary: bytes, spec: dict, expr: dict, encode=encode_image) -> tuple[bytes, int]:
    """Materials whose decals the menu changes (effects "decals"): all their decals as extras.avatarSkinsDecals
    (texture, placement, blend, default colour/fade/hue); the shader draws them, the export does not bake them.
    Returns (new BIN, number of materials)."""
    from toon_params import decal_geometry, rgba_mask  # noqa: PLC0415
    names = runtime_slots(expr, "decals")
    by_name = {}
    for mesh, ms in spec.get("meshes", {}).items():
        for slot, s in ms.get("slots", {}).items():
            if f"{mesh}_{base_slot(slot)}" in names and s.get("decals"):
                by_name[f"{mesh}_{slot}"] = s
    cache: dict[str, int] = {}

    def index_of(path):
        nonlocal binary
        if not path:
            return -1
        if path not in cache:
            try:
                data, mime = encode(path, DECAL_SIDE)
                cache[path], binary = append_image(js, binary, data, mime)
            except Exception as e:  # noqa: BLE001  missing texture: Unity shows nothing either
                print(f"Decal texture skipped: {path} ({e})")
                cache[path] = -1
        return cache[path]

    n = 0
    for m in js.get("materials", []):
        s = spec_lookup(m.get("name", ""), by_name)
        if s is None:
            continue
        decals = []
        for i, d in enumerate(s["decals"][:4]):
            tex = index_of(d.get("texture")) if d.get("texture") else -1
            if d.get("texture") and tex < 0:
                continue
            rect, rot = decal_geometry(d)
            decals.append({"index": int(d.get("index", i)), "tex": tex, "st": [float(x) for x in d.get("st") or [1, 1, 0, 0]],
                           "rect": rect, "rot": rot, "tiled": bool(d.get("tiled")), "blend": int(d.get("blend", 0)),
                           "maskChannel": int(d.get("maskChannel", 0)) % 4, "color": [float(x) for x in d.get("color", [1, 1, 1, 1])],
                           "alpha": float(d.get("alpha", 1.0)), "hue": round(float(d.get("hue", 0.0)) % 1.0, 4)})
        m.setdefault("extras", {})["avatarSkinsDecals"] = {
            "mask": index_of(rgba_mask(s.get("decal_mask"), s.get("decal_mask_levels"))), "maskST": [float(x) for x in s.get("decal_mask_st") or [1, 1, 0, 0]],
            "decals": decals}
        n += 1
    return binary, n


def set_scale(js: dict, scale: float):
    """Scale factor of the avatar for the mod (extras.avatarSkins.scale); 1 = automatic fit."""
    js.setdefault("extras", {}).setdefault("avatarSkins", {})["scale"] = float(scale or 1.0)


def main(argv):
    src, dst, title, meta = argv[1], argv[2], argv[3], argv[4]
    spec_path = argv[5] if len(argv) > 5 else None
    from unity_assets import read_text  # noqa: PLC0415
    human = humanoid_from_meta(read_text(meta))
    with open(src, "rb") as f:
        js, binary = read_glb(f.read())
    missing = add_vrm(js, human, title)
    expr_path = src + ".expressions.json"
    expr = None
    if os.path.exists(expr_path):
        with open(expr_path, encoding="utf-8") as f:
            expr = json.load(f)
    if spec_path:
        with open(spec_path, encoding="utf-8") as f:
            spec = with_variants(json.load(f))
        nv = add_variant_extras(js, spec)
        if nv:
            print(f"Material variants: {nv}")
        binary, n = add_toon(js, binary, spec, expr=expr)
        print(f"Alpha modes: {set_alpha_modes(js, spec)}")
        set_scale(js, spec.get("scale", 1.0))
        hidden = set_bone_scales(js, spec.get("bones", {}))
        if hidden:
            print(f"Bone scales from the FX default: {', '.join(hidden)}")
        print(f"Toon values on {n} materials, images total: {len(js.get('images', []))}")
    if expr is not None:
        binary = embed_icons(js, binary, expr)
        if spec_path:
            n = add_color_defaults(js, spec, expr)
            if n:
                print(f"Colour at runtime: {n} materials")
            binary, n = add_runtime_decals(js, binary, spec, expr)
            if n:
                print(f"Decals at runtime: {n} materials")
        used = {c.get("icon", -1) for c in expr.get("controls", [])}
        used |= {i for c in expr.get("controls", []) for i in c.get("option_icons", [])} | set(expr["icons"].values())
        print(f"Menu entries for the game: {add_expressions(js, expr)} (icons: {len(used - {-1})})")
    binary, saved = shrink_images(js, binary)
    if saved > 0:
        print(f"16-bit images stored with 8 bits: {saved / 1048576:.1f} MB less")
    before = len(binary)
    binary, n = fit_size(js, binary)
    if len(binary) < before:
        print(f"Too big to share, made smaller: {before / 1048576:.1f} → {len(binary) / 1048576:.1f} MB, {n} textures halved")
    with open(dst, "wb") as f:
        f.write(write_glb(js, binary))
    print(f"VRM geschrieben: {dst}, Knochen: {len(human) - len(missing)}" + (f", fehlend: {missing}" if missing else ""))


if __name__ == "__main__":
    main(sys.argv)
