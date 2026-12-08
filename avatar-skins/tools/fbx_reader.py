"""Minimal reader for binary FBX files: objects, connections, material slots per mesh object.

Only what the conversion needs (names, classes, connections). Arrays are skipped.
"""
from __future__ import annotations

import struct
import zlib

MAGIC = b"Kaydara FBX Binary  \x00"


class FbxArray:
    """Array property; unpacked only when needed."""
    __slots__ = ("kind", "length", "encoding", "raw")
    _fmt = {"f": "f", "d": "d", "l": "q", "i": "i", "b": "b"}

    def __init__(self, kind, length, encoding, raw):
        self.kind, self.length, self.encoding, self.raw = kind, length, encoding, raw

    def values(self) -> tuple:
        data = zlib.decompress(self.raw) if self.encoding == 1 else self.raw
        return struct.unpack(f"<{self.length}{self._fmt[self.kind]}", data[:self.length * struct.calcsize(self._fmt[self.kind])])


class Node:
    __slots__ = ("name", "props", "children")

    def __init__(self, name, props, children):
        self.name, self.props, self.children = name, props, children

    def find(self, name):
        return next((c for c in self.children if c.name == name), None)

    def __repr__(self):
        return f"Node({self.name!r}, {self.props!r}, {len(self.children)} Kinder)"


def _read_prop(data, off):
    t = data[off:off + 1]
    off += 1
    simple = {b"Y": ("<h", 2), b"C": ("<?", 1), b"I": ("<i", 4), b"F": ("<f", 4), b"D": ("<d", 8), b"L": ("<q", 8)}
    if t in simple:
        fmt, n = simple[t]
        return struct.unpack_from(fmt, data, off)[0], off + n
    if t in (b"f", b"d", b"l", b"i", b"b"):
        length, enc, clen = struct.unpack_from("<III", data, off)
        off += 12
        return FbxArray(t.decode(), length, enc, data[off:off + clen]), off + clen
    if t in (b"S", b"R"):
        (n,) = struct.unpack_from("<I", data, off)
        off += 4
        raw = data[off:off + n]
        return (raw.decode("utf-8", "replace") if t == b"S" else raw), off + n
    raise ValueError(f"unknown FBX property type {t!r} at {off - 1}")


def _read_node(data, off, v64):
    if v64:
        end, nprops, plen = struct.unpack_from("<QQQ", data, off)
        off += 24
    else:
        end, nprops, plen = struct.unpack_from("<III", data, off)
        off += 12
    nlen = data[off]
    off += 1
    if end == 0:
        return None, off + nlen
    name = data[off:off + nlen].decode("ascii", "replace")
    off += nlen
    props = []
    pend = off + plen
    for _ in range(nprops):
        p, off = _read_prop(data, off)
        props.append(p)
    off = pend
    children = []
    sentinel = 25 if v64 else 13
    while off < end - sentinel or (off < end and data[off:end] != b"\x00" * (end - off)):
        child, off = _read_node(data, off, v64)
        if child is None:
            break
        children.append(child)
    return Node(name, props, children), end


def parse(data: bytes) -> list[Node]:
    if not data.startswith(MAGIC):
        raise ValueError("not a binary FBX file (ASCII FBX is not supported)")
    (version,) = struct.unpack_from("<I", data, 23)
    v64 = version >= 7500
    off = 27
    nodes = []
    while off < len(data):
        node, off = _read_node(data, off, v64)
        if node is None:
            break
        nodes.append(node)
    return nodes


def _clean(name: str) -> str:
    # "Hoodie\x00\x01Material" -> "Hoodie"
    return name.split("\x00\x01")[0]


class FbxScene:
    def __init__(self, nodes: list[Node]):
        self.objects: dict[int, tuple[str, str, Node]] = {}  # id -> (class, name, node)
        objs = next((n for n in nodes if n.name == "Objects"), None)
        for o in objs.children if objs else []:
            if len(o.props) >= 2 and isinstance(o.props[0], int):
                self.objects[o.props[0]] = (o.name, _clean(o.props[1]), o)
        self.links: list[tuple[str, int, int, str | None]] = []  # (type, child, parent, property)
        conns = next((n for n in nodes if n.name == "Connections"), None)
        for c in conns.children if conns else []:
            if c.name == "C" and len(c.props) >= 3:
                self.links.append((c.props[0], c.props[1], c.props[2], c.props[3] if len(c.props) > 3 else None))

    @staticmethod
    def load(path: str) -> "FbxScene":
        with open(path, "rb") as f:
            return FbxScene(parse(f.read()))

    def children_of(self, parent: int, cls: str | None = None) -> list[int]:
        """Children in connection order (the FBX SDK numbers material slots the same way)."""
        return [k for (t, k, p, _) in self.links if p == parent and k in self.objects
                and (cls is None or self.objects[k][0] == cls)]

    def mesh_models(self) -> dict[str, list[str]]:
        """Mesh object (model with geometry) -> material names in slot order."""
        res = {}
        for oid, (cls, name, node) in self.objects.items():
            if cls != "Model" or len(node.props) < 3 or node.props[2] != "Mesh":
                continue
            res[name] = [self.objects[m][1] for m in self.children_of(oid, "Material")]
        return res

    def unity_slots(self) -> dict[str, list[str]]:
        """Material slots as Unity creates them: in the order in which the materials first appear in the faces;
        unused materials are dropped."""
        res = {}
        for oid, (cls, name, node) in self.objects.items():
            if cls != "Model" or len(node.props) < 3 or node.props[2] != "Mesh":
                continue
            mats = [self.objects[m][1] for m in self.children_of(oid, "Material")]
            geo = next(iter(self.children_of(oid, "Geometry")), None)
            order = first_use_order(self.objects[geo][2] if geo is not None else None, len(mats))
            res[name] = [mats[i] for i in order if i < len(mats)]
        return res

    def material_textures(self) -> dict[str, list[str]]:
        """Material name -> file names of the connected textures (without path)."""
        res = {}
        for oid, (cls, name, node) in self.objects.items():
            if cls != "Material":
                continue
            files = []
            for t in self.children_of(oid, "Texture"):
                tnode = self.objects[t][2]
                fn = tnode.find("RelativeFilename") or tnode.find("FileName")
                if fn is not None and fn.props:
                    files.append(str(fn.props[0]).replace("\\", "/").rsplit("/", 1)[-1])
            res[name] = files
        return res


def first_use_order(geometry: Node | None, count: int) -> list[int]:
    """Material indices in order of first appearance (LayerElementMaterial); without data 0..count-1."""
    lem = geometry.find("LayerElementMaterial") if geometry is not None else None
    if lem is None:
        return list(range(count))
    mapping = lem.find("MappingInformationType")
    arr = lem.find("Materials")
    if arr is None or not arr.props:
        return list(range(count))
    vals = arr.props[0].values() if isinstance(arr.props[0], FbxArray) else tuple(arr.props)
    if mapping is not None and mapping.props and mapping.props[0] == "AllSame":
        vals = vals[:1]
    seen, order = set(), []
    for v in vals:
        if v not in seen:
            seen.add(v)
            order.append(v)
    return order
