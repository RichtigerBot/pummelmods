"""Object names of an imported FBX from Unity's Library folder (read-only, no dependencies).

Prefab instances of an FBX name their renderers only by fileID. Since Unity 2019 these IDs are computed from the
object names, and the FBX meta file no longer lists them (internalIDToNameTable is empty). Unity keeps the
imported FBX as a serialized file in Library/Artifacts; Library/ArtifactDB says which artifact belongs to which
asset (the GUID of the asset, then the hash of the artifact a few bytes later). This module reads just enough of
both to map renderer fileID -> object name. Without a Library (project never opened) the result is empty and the
converter falls back to comparing material names.
"""
import os
import struct

PRIM = {"SInt8": "b", "UInt8": "B", "char": "c", "bool": "?", "SInt16": "h", "short": "h", "UInt16": "H",
        "unsigned short": "H", "SInt32": "i", "int": "i", "UInt32": "I", "unsigned int": "I", "Type*": "I",
        "SInt64": "q", "long long": "q", "UInt64": "Q", "unsigned long long": "Q", "FileSize": "Q",
        "float": "f", "double": "d"}


class R:
    def __init__(self, d, pos=0, end="<"):
        self.d, self.p, self.e = d, pos, end

    def u(self, fmt):
        v = struct.unpack_from(self.e + fmt, self.d, self.p)
        self.p += struct.calcsize(self.e + fmt)
        return v[0] if len(v) == 1 else v

    def cstr(self):
        i = self.d.index(b"\0", self.p)
        s = self.d[self.p:i].decode("utf-8", "replace")
        self.p = i + 1
        return s

    def align(self):
        self.p = (self.p + 3) & ~3


class Node:
    __slots__ = ("type", "name", "size", "level", "flags", "children")

    def __init__(self, t, n, size, level, flags):
        self.type, self.name, self.size, self.level, self.flags, self.children = t, n, size, level, flags, []


def read_tree(r):
    n_nodes, buf_size = r.u("i"), r.u("i")
    raw = [r.u("HBBIIiiiQ") for _ in range(n_nodes)]
    buf = r.d[r.p:r.p + buf_size]
    r.p += buf_size

    def s(off):
        if off & 0x80000000:
            return COMMON.get(off & 0x7fffffff, f"?{off & 0x7fffffff}")
        return buf[off:buf.index(b"\0", off)].decode()

    nodes = [Node(s(x[3]), s(x[4]), x[5], x[1], x[7]) for x in raw]
    stack = []
    for nd in nodes:
        while stack and stack[-1].level >= nd.level:
            stack.pop()
        if stack:
            stack[-1].children.append(nd)
        stack.append(nd)
    return nodes[0] if nodes else None


# Unity's common string table (offsets used with the high bit set); only what we need is relevant
_COMMON = ("AABB\0AnimationClip\0AnimationCurve\0AnimationState\0Array\0Base\0BitField\0bitset\0bool\0char\0ColorRGBA\0"
           "Component\0data\0deque\0double\0dynamic_array\0FastPropertyName\0first\0float\0Font\0GameObject\0"
           "Generic Mono\0GradientNEW\0GUID\0GUIStyle\0int\0list\0long long\0map\0Matrix4x4f\0MdFour\0MonoBehaviour\0"
           "MonoScript\0m_ByteSize\0m_Curve\0m_EditorClassIdentifier\0m_EditorHideFlags\0m_Enabled\0"
           "m_ExtensionPtr\0m_GameObject\0m_Index\0m_IsArray\0m_IsStatic\0m_MetaFlag\0m_Name\0m_ObjectHideFlags\0"
           "m_PrefabInternal\0m_PrefabParentObject\0m_Script\0m_StaticEditorFlags\0m_Type\0m_Version\0Object\0pair\0"
           "PPtr<Component>\0PPtr<GameObject>\0PPtr<Material>\0PPtr<MonoBehaviour>\0PPtr<MonoScript>\0PPtr<Object>\0"
           "PPtr<Prefab>\0PPtr<Sprite>\0PPtr<TextAsset>\0PPtr<Texture>\0PPtr<Texture2D>\0PPtr<Transform>\0Prefab\0"
           "Quaternionf\0Rectf\0RectInt\0RectOffset\0second\0set\0short\0size\0SInt16\0SInt32\0SInt64\0SInt8\0staticvector\0"
           "string\0TextAsset\0TextMesh\0Texture\0Texture2D\0Transform\0TypelessData\0UInt16\0UInt32\0UInt64\0UInt8\0"
           "unsigned int\0unsigned long long\0unsigned short\0vector\0Vector2f\0Vector3f\0Vector4f\0m_ScriptingClassIdentifier\0"
           "Gradient\0Type*\0int2_storage\0int3_storage\0BoundsInt\0m_CorrespondingSourceObject\0m_PrefabInstance\0"
           "m_PrefabAsset\0FileSize\0Hash128\0RenderingLayerMask\0")
COMMON = {}
_o = 0
for _w in _COMMON.split("\0")[:-1]:
    COMMON[_o] = _w
    _o += len(_w) + 1


def read_value(r, nd):
    t = nd.type
    if t in PRIM:
        v = r.u(PRIM[t])
    elif t == "string":
        n = r.u("i")
        v = r.d[r.p:r.p + n].decode("utf-8", "replace")
        r.p += n
        r.align()
        return v
    elif nd.children and nd.children[0].type == "Array":
        arr = nd.children[0]
        n = r.u("i")
        el = arr.children[1]
        if el.type in PRIM and not el.children:
            fmt = PRIM[el.type]
            v = list(struct.unpack_from(r.e + fmt * n, r.d, r.p))
            r.p += struct.calcsize(r.e + fmt * n) if n else 0
        else:
            v = [read_value(r, el) for _ in range(n)]
        if arr.flags & 0x4000:
            r.align()
    elif t == "TypelessData":
        n = r.u("i")
        r.p += n
        v = None
    else:
        v = {c.name: read_value(r, c) for c in nd.children}
    if nd.flags & 0x4000:
        r.align()
    return v


def load(path):
    with open(path, "rb") as f:
        d = f.read()
    h = R(d, 0, ">")
    h.u("I"); h.u("I"); ver = h.u("I"); h.u("I")
    assert ver >= 22, ver
    big = h.u("B"); h.p += 3
    meta_size = h.u("I"); file_size = h.u("q"); data_off = h.u("q"); h.u("q")
    r = R(d, h.p, ">" if big else "<")
    r.cstr(); r.u("i")
    tt = r.u("?")
    types = []
    for _ in range(r.u("i")):
        cid = r.u("i"); r.u("?"); sti = r.u("h")
        if cid == 114:
            r.p += 16
        r.p += 16
        tree = read_tree(r) if tt else None
        if tt:
            n_dep = r.u("i")  # type dependencies
            r.p += 4 * n_dep
        types.append((cid, tree))
    objs = {}
    for _ in range(r.u("i")):
        r.align()
        pid = r.u("q"); start = r.u("q"); size = r.u("I"); ti = r.u("i")
        objs[pid] = (data_off + start, size, types[ti])
    return d, objs, r.e


def renderer_names(path: str) -> dict:
    """fileID of every (Skinned)MeshRenderer in a serialized file -> name of its GameObject."""
    d, objs, e = load(path)
    res = {}
    for pid, (off, size, (cid, tree)) in objs.items():
        if cid not in (137, 23) or tree is None:
            continue
        go = read_value(R(d, off, e), tree)["m_GameObject"]["m_PathID"]
        if go in objs:
            g_off, _, (_, g_tree) = objs[go]
            res[pid] = read_value(R(d, g_off, e), g_tree)["m_Name"]
    return res


def renderer_objects(path: str) -> dict:
    """fileID of every (Skinned)MeshRenderer in a serialized file -> fileID of its GameObject."""
    d, objs, e = load(path)
    return {pid: read_value(R(d, off, e), tree)["m_GameObject"]["m_PathID"]
            for pid, (off, size, (cid, tree)) in objs.items() if cid in (137, 23) and tree is not None}


def object_names(path: str) -> dict:
    """fileID of every GameObject in a serialized file -> its name."""
    d, objs, e = load(path)
    return {pid: read_value(R(d, off, e), tree)["m_Name"] for pid, (off, size, (cid, tree)) in objs.items()
            if cid == 1 and tree is not None}


def _guid_bytes(guid: str) -> bytes:
    """Unity stores GUIDs with the two hex digits of each byte swapped."""
    return bytes(int(guid[i + 1] + guid[i], 16) for i in range(0, 32, 2))


def artifact_candidates(library: str, guid: str) -> list:
    """Artifact files that ArtifactDB lists for an asset GUID, newest first."""
    try:
        with open(os.path.join(library, "ArtifactDB"), "rb") as f:
            db = f.read()
    except OSError:
        return []
    key = _guid_bytes(guid)
    found = set()
    i = db.find(key)
    while i >= 0:
        window = db[i + 16:i + 256]
        for j in range(0, len(window) - 15, 4):
            h = window[j:j + 16].hex()
            p = os.path.join(library, "Artifacts", h[:2], h)
            if h[:2] != "00" and os.path.isfile(p):
                found.add(p)
        i = db.find(key, i + 1)
    return sorted(found, key=os.path.getmtime, reverse=True)


def fbx_renderer_names(project: str, fbx_guid: str) -> dict:
    """fileID -> object name for the renderers of an imported FBX; {} if the Library does not tell."""
    library = os.path.join(project, "Library")
    for path in artifact_candidates(library, fbx_guid):
        try:
            names = renderer_names(path)
        except Exception:  # noqa: BLE001  unknown format version or not a model artifact
            continue
        if names:
            return names
    return {}


def fbx_renderer_objects(project: str, fbx_guid: str) -> dict:
    """fileID renderer -> fileID GameObject for an imported FBX; {} if the Library does not tell."""
    library = os.path.join(project, "Library")
    for path in artifact_candidates(library, fbx_guid):
        try:
            res = renderer_objects(path)
        except Exception:  # noqa: BLE001
            continue
        if res:
            return res
    return {}


def fbx_object_names(project: str, fbx_guid: str) -> dict:
    """fileID -> name for the GameObjects of an imported FBX; {} if the Library does not tell."""
    library = os.path.join(project, "Library")
    for path in artifact_candidates(library, fbx_guid):
        try:
            names = object_names(path)
        except Exception:  # noqa: BLE001
            continue
        if names:
            return names
    return {}
