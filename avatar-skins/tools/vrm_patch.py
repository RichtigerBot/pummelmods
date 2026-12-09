"""Add the VRM 0.x humanoid extension to a glb.

Usage: python3 vrm_patch.py in.glb out.vrm "<title>" <fbx.meta>
The bone mapping comes from the humanDescription of the Unity FBX meta file.
"""
from __future__ import annotations

import json
import re
import struct
import sys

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
    for i, n in enumerate(js.get("nodes", [])):
        by_name.setdefault(n.get("name"), i)
    bones, missing = [], []
    for human_name, bone in human.items():
        vb = vrm_bone_name(human_name)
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


_BLENDER_SUFFIX = re.compile(r"\.\d{3}$")


def spec_lookup(name: str, by_name: dict):
    """Value for a glb material name (<Mesh>_<FBX material>), also with Blender's .NNN suffix."""
    if name in by_name:
        return by_name[name]
    return by_name.get(_BLENDER_SUFFIX.sub("", name))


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


def add_toon(js: dict, binary: bytes, spec: dict, max_side: int = 512, encode=encode_image) -> tuple[bytes, int]:
    """Attach toon descriptions from the spec to the glb materials (extras.avatarSkinsToon).
    Material names in the glb: <Mesh>_<FBX material>. Returns (new BIN, number of materials)."""
    from toon_params import replace_textures
    by_name = {}
    for mesh, ms in spec.get("meshes", {}).items():
        for slot, s in ms.get("slots", {}).items():
            if s.get("toon") is not None:
                by_name[f"{mesh}_{slot}"] = s["toon"]
    cache: dict[str, int] = {}

    def index_of(path):
        nonlocal binary
        if not path:
            return -1
        if path not in cache:
            try:
                data, mime = encode(path, max_side)
            except Exception as e:  # missing/unreadable texture: effect without texture
                print(f"Texture skipped: {path} ({e})")
                cache[path] = -1
                return -1
            cache[path], binary = append_image(js, binary, data, mime)
        return cache[path]

    count = 0
    for m in js.get("materials", []):
        toon = spec_lookup(m.get("name", ""), by_name)
        if toon is None:
            continue
        m.setdefault("extras", {})["avatarSkinsToon"] = replace_textures(toon, index_of)
        count += 1
    return binary, count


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
    if spec_path:
        with open(spec_path, encoding="utf-8") as f:
            spec = json.load(f)
        binary, n = add_toon(js, binary, spec)
        print(f"Alpha modes: {set_alpha_modes(js, spec)}")
        set_scale(js, spec.get("scale", 1.0))
        print(f"Toon values on {n} materials, images total: {len(js.get('images', []))}")
    with open(dst, "wb") as f:
        f.write(write_glb(js, binary))
    print(f"VRM geschrieben: {dst}, Knochen: {len(human) - len(missing)}" + (f", fehlend: {missing}" if missing else ""))


if __name__ == "__main__":
    main(sys.argv)
