"""Find an avatar in a VRChat Unity project and create the build spec (avatar config) without manual work.

Usage: python3 project_config.py <unity project> <out.json> [--avatar TEXT] [--name NAME] [--hide MAT ...]
                                 [--scale F] [--set PARAM=VALUE ...] [--list]

Steps (read-only):
1. Avatar candidates: scene instances with a blueprintId (uploaded) before prefabs with a VRCAvatarDescriptor.
2. Follow the prefab chain down to the FBX; map material and blendshape overrides of all levels onto the
   FBX objects (the outer level wins).
3. Read the FBX itself: mesh objects, material slots in Unity order, blendshape count.
4. Assign override targets (fileIDs) to the meshes (via material names and slot/blendshape count).
5. Materials per slot: override, else externalObjects of the FBX meta, else a .mat with the same name.
"""
from __future__ import annotations

import argparse
import difflib
import functools
import glob
import json
import os
import re
import sys

from fbx_reader import FbxScene
from unity_assets import GuidIndex, load_unity_yaml, read_guid, ref_guid

_MAT_SLOT = re.compile(r"^m_Materials\.Array\.data\[(\d+)\]$")
_SHAPE = re.compile(r"^m_BlendShapeWeights\.Array\.data\[(\d+)\]$")
EXTS = (".mat", ".anim", ".png", ".jpg", ".jpeg", ".tga", ".psd", ".controller", ".asset", ".fbx", ".prefab", ".unity")


def norm(name: str | None) -> str:
    return re.sub(r"[^a-z0-9]", "", (name or "").lower())


class Overrides:
    """Overrides per FBX object (fileID): material slots and blendshape weights."""

    def __init__(self):
        self.materials: dict[int, dict[int, str | None]] = {}
        self.blendshapes: dict[int, dict[int, float]] = {}
        self.names: dict[int, str] = {}  # GameObject fileID -> m_Name set by a prefab or scene ("Hair 1")
        self.removed: set[int] = set()  # GameObjects and components a prefab or scene deleted
        self.active: dict[int, bool] = {}  # GameObject fileID -> m_IsActive set by a prefab or scene (Xilo: spare clothes off)
        self.enabled: dict[int, bool] = {}  # renderer fileID -> m_Enabled set by a prefab or scene

    def merge(self, other: "Overrides"):
        for fid, m in other.materials.items():
            self.materials.setdefault(fid, {}).update(m)
        for fid, b in other.blendshapes.items():
            self.blendshapes.setdefault(fid, {}).update(b)
        self.names.update(other.names)
        self.removed |= other.removed
        self.active.update(other.active)
        self.enabled.update(other.enabled)

    def targets(self) -> set[int]:
        return set(self.materials) | set(self.blendshapes)


class Project:
    def __init__(self, root: str):
        self.assets = root if os.path.basename(os.path.normpath(root)) == "Assets" else os.path.join(root, "Assets")
        if not os.path.isdir(self.assets):
            raise SystemExit(f"No Assets folder in {root}")
        self.idx = GuidIndex(self.assets, EXTS)
        self._docs: dict[str, dict] = {}

    def docs(self, path: str) -> dict:
        if path not in self._docs:
            self._docs[path] = load_unity_yaml(path)
        return self._docs[path]

    def guid_of(self, path: str) -> str | None:
        return read_guid(path + ".meta")

    # ------------------------------------------------------------ prefab chains

    def source_chain_fbx(self, guid: str | None, depth=0) -> str | None:
        """Path of the FBX a prefab (guid) is ultimately based on."""
        p = self.idx.get(guid)
        if not p or depth > 10:
            return None
        if p.lower().endswith(".fbx"):
            return p
        if not p.lower().endswith(".prefab"):
            return None
        for fid, inst in self.instances(p):
            fbx = self.source_chain_fbx(ref_guid(inst.get("m_SourcePrefab")), depth + 1)
            if fbx and self.is_humanoid(fbx):
                return fbx
        return None

    def instances(self, path: str):
        return [(fid, doc) for fid, (cls, doc) in self.docs(path).items() if cls == 1001]

    def is_humanoid(self, fbx: str) -> bool:
        try:
            with open(fbx + ".meta", encoding="utf-8", errors="ignore") as f:
                txt = f.read()
        except OSError:
            return False
        return "humanName: Hips" in txt

    def map_to_fbx(self, guid: str, fid: int, fbx_guid: str, depth=0) -> int | None:
        """fileID of an object in prefab guid -> fileID in the FBX (via m_CorrespondingSourceObject)."""
        if guid == fbx_guid:
            return fid
        p = self.idx.get(guid)
        if not p or not p.lower().endswith(".prefab") or depth > 10:
            return None
        entry = self.docs(p).get(fid)
        if not entry:
            return None
        src = entry[1].get("m_CorrespondingSourceObject") or {}
        g, f = ref_guid(src), int(src.get("fileID", 0) or 0)
        if not g or not f:
            return None
        return self.map_to_fbx(g, f, fbx_guid, depth + 1)

    def instance_overrides(self, inst: dict, fbx_guid: str, depth=0) -> Overrides:
        """Overrides of a prefab instance including all inner levels, mapped to FBX fileIDs."""
        res = Overrides()
        src = ref_guid(inst.get("m_SourcePrefab"))
        p = self.idx.get(src)
        if p and p.lower().endswith(".prefab") and depth < 10:
            for _, inner in self.instances(p):
                if self.source_chain_fbx(ref_guid(inner.get("m_SourcePrefab"))) or ref_guid(inner.get("m_SourcePrefab")) == fbx_guid:
                    res.merge(self.instance_overrides(inner, fbx_guid, depth + 1))
        own = Overrides()
        for m in (inst.get("m_Modification") or {}).get("m_Modifications", []) or []:
            tgt = m.get("target") or {}
            fid = self.map_to_fbx(ref_guid(tgt) or src, int(tgt.get("fileID", 0) or 0), fbx_guid)
            if fid is None:
                continue
            path = str(m.get("propertyPath", ""))
            mm, sm = _MAT_SLOT.match(path), _SHAPE.match(path)
            if mm:
                own.materials.setdefault(fid, {})[int(mm.group(1))] = ref_guid(m.get("objectReference"))
            elif sm:
                own.blendshapes.setdefault(fid, {})[int(sm.group(1))] = float(m.get("value") or 0)
            elif path == "m_Name" and m.get("value"):
                own.names[fid] = str(m.get("value"))
            elif path == "m_IsActive":
                own.active[fid] = str(m.get("value")).strip() not in ("0", "")
            elif path == "m_Enabled":
                own.enabled[fid] = str(m.get("value")).strip() not in ("0", "")
        mod = inst.get("m_Modification") or {}
        for ref in (mod.get("m_RemovedGameObjects") or []) + (mod.get("m_RemovedComponents") or inst.get("m_RemovedComponents") or []):
            fid = self.map_to_fbx(ref_guid(ref) or src, int(ref.get("fileID", 0) or 0), fbx_guid) if isinstance(ref, dict) else None
            if fid is not None:
                own.removed.add(fid)
        res.merge(own)
        return res

    # ------------------------------------------------------------ avatar descriptor

    @staticmethod
    def descriptor(docs: dict) -> dict | None:
        for cls, doc in docs.values():
            if cls == 114 and isinstance(doc, dict) and "expressionParameters" in doc:
                return doc
        return None

    def candidates(self) -> list[dict]:
        """Avatar candidates, best first: every prefab instance with a VRCAvatarDescriptor (in a scene or prefab),
        plus scene instances of prefabs that contain a descriptor."""
        res = []
        desc_prefabs: dict[str, dict] = {}
        files = sorted(glob.glob(os.path.join(self.assets, "**", "*.prefab"), recursive=True)) + \
            sorted(glob.glob(os.path.join(self.assets, "**", "*.unity"), recursive=True))
        texts = {}
        for path in files:
            try:
                with open(path, encoding="utf-8", errors="ignore") as f:
                    texts[path] = f.read()
            except OSError:
                pass
        # 1) descriptors directly in files
        for path, txt in texts.items():
            if "expressionParameters:" not in txt:
                continue
            try:
                docs = self.docs(path)
            except Exception:
                continue
            for fid, (cls, d) in docs.items():
                if cls != 114 or not isinstance(d, dict) or "expressionParameters" not in d:
                    continue
                go = int((d.get("m_GameObject") or {}).get("fileID", 0) or 0)
                godoc = docs.get(go, (0, {}))[1]
                inst_fid = int((godoc.get("m_PrefabInstance") or {}).get("fileID", 0) or 0)
                inst = docs[inst_fid][1] if inst_fid in docs else {}
                if inst_fid not in docs:
                    inst_fid = None  # unpacked avatar: objects are directly in the file
                mods = (inst.get("m_Modification") or {}).get("m_Modifications", []) or []
                bp = next((str(dd.get("blueprintId") or "") for c2, dd in docs.values()
                           if c2 == 114 and isinstance(dd, dict) and "blueprintId" in dd
                           and int((dd.get("m_GameObject") or {}).get("fileID", 0) or 0) == go), "")
                bp = bp or next((str(m.get("value") or "") for m in mods if m.get("propertyPath") == "blueprintId"), "")
                name = next((str(m.get("value") or "") for m in mods if m.get("propertyPath") == "m_Name"), "")
                name = name or str(godoc.get("m_Name") or "")
                c = {"file": path, "instance": inst_fid, "gameobject": go, "descriptor": d, "blueprint": bp,
                     "label": name or os.path.splitext(os.path.basename(path))[0]}
                res.append(c)
                if path.lower().endswith(".prefab"):
                    desc_prefabs[self.guid_of(path)] = c
        # 2) scene instances of descriptor prefabs
        for path, txt in texts.items():
            if not path.lower().endswith(".unity") or not any(g and g in txt for g in desc_prefabs):
                continue
            for fid, inst in self.instances(path):
                inner = desc_prefabs.get(ref_guid(inst.get("m_SourcePrefab")))
                if not inner or inner["instance"] is None:
                    continue
                mods = (inst.get("m_Modification") or {}).get("m_Modifications", []) or []
                bp = next((str(m.get("value") or "") for m in mods if m.get("propertyPath") == "blueprintId"), "")
                name = next((str(m.get("value") or "") for m in mods if m.get("propertyPath") == "m_Name"), "")
                res.append({"file": path, "instance": fid, "gameobject": None, "descriptor": inner["descriptor"], "blueprint": bp or inner["blueprint"],
                            "label": name or inner["label"]})

        res.sort(key=candidate_rank)
        return res


DEMO_WORDS = ("gogo", "goavatr", "go demo", "demo", "example", "sample")
QUEST_WORDS = ("quest", "android")


def candidate_rank(c: dict) -> tuple:
    """Sort key, best first: no demo avatar of an add-on (GoGo Loco brings uploaded ones, so this beats the
    blueprint), PC before Quest/Android, uploaded before not uploaded, scene before prefab, short path first."""
    low = c["file"].replace("\\", "/").lower()
    i = low.rfind("/assets/")
    rel = low[i:] if i >= 0 else low  # only inside the project: "Examples/MyProject" must not mark everything as demo
    both = (c.get("label") or "").lower() + " " + rel
    demo = any(w in both for w in DEMO_WORDS)
    quest = any(w in both for w in QUEST_WORDS)
    return (demo, quest, not (c.get("blueprint") or "").startswith("avtr_"), not low.endswith(".unity"), len(low))


class Unpacked:
    """Renderers of an unpacked avatar: per renderer (fileID) name, materials, blendshapes, mesh source."""

    def __init__(self, docs: dict, root_go: int):
        self.names: dict[int, str] = {}
        self.mesh_guid: dict[int, str | None] = {}
        self.ov = Overrides()
        self.inactive: list[str] = []
        # renderers that are off in the scene (task 028): the menu may switch them on; same fields as above
        self.off_names: dict[int, str] = {}
        self.off_ov = Overrides()
        # renderer -> {"parents": paths of the objects above it, "off": inactive ones of them and itself, "disabled": bool}
        self.scene: dict[int, dict] = {}
        self._chain: dict[int, list] = {}
        gos = self._hierarchy(docs, root_go)
        for fid, (cls, d) in docs.items():
            if cls != 137 or not isinstance(d, dict):
                continue
            go = int((d.get("m_GameObject") or {}).get("fileID", 0) or 0)
            if go not in gos:
                continue
            name = str(docs.get(go, (0, {}))[1].get("m_Name") or fid)
            enabled = bool(int(d.get("m_Enabled", 1) or 0))
            chain = self._chain[go]
            self.scene[fid] = {"parents": [p for p, _ in chain[:-1]], "off": [p for p, on in chain if not on],
                               "disabled": not enabled}
            names, ov = self.names, self.ov
            if not gos[go] or not enabled:
                self.inactive.append(name)
                names, ov = self.off_names, self.off_ov
            else:
                self.mesh_guid[fid] = ref_guid(d.get("m_Mesh"))
            names[fid] = name
            ov.materials[fid] = {i: ref_guid(m) for i, m in enumerate(d.get("m_Materials") or [])}
            ov.blendshapes[fid] = {i: float(w) for i, w in enumerate(d.get("m_BlendShapeWeights") or []) if w}

    def _hierarchy(self, docs: dict, root_go: int) -> dict[int, bool]:
        """GameObject -> active (including parents), for root_go and all descendants. The avatar root itself counts as
        active: creators often save a scene with one avatar variant switched off, which says nothing about its parts."""
        tr_of_go = {}
        for fid, (cls, d) in docs.items():
            if cls == 4 and isinstance(d, dict):
                tr_of_go[int((d.get("m_GameObject") or {}).get("fileID", 0) or 0)] = fid
        res = {}
        stack = [(root_go, True, [])]
        while stack:
            go, parent_active, above = stack.pop()
            if go in res or go not in docs:
                continue
            active = parent_active and (go == root_go or bool(int(docs[go][1].get("m_IsActive", 1) or 0)))
            res[go] = active
            chain = [] if go == root_go else above + [((above[-1][0] + "/" if above else "") + str(docs[go][1].get("m_Name") or ""),
                                                       bool(int(docs[go][1].get("m_IsActive", 1) or 0)))]
            self._chain[go] = chain
            tr = docs.get(tr_of_go.get(go), (0, {}))[1]
            for ch in tr.get("m_Children") or []:
                cd = docs.get(int(ch.get("fileID", 0) or 0), (0, {}))[1]
                stack.append((int((cd.get("m_GameObject") or {}).get("fileID", 0) or 0), active, chain))
        return res


def blendshape_counts(scene: FbxScene) -> dict[str, int]:
    res = {}
    for oid, (cls, name, node) in scene.objects.items():
        if cls != "Model" or len(node.props) < 3 or node.props[2] != "Mesh":
            continue
        n = 0
        for g in scene.children_of(oid, "Geometry"):
            for d in scene.children_of(g, "Deformer"):
                n += len(scene.children_of(d, "Deformer"))
        res[name] = n
    return res


def name_score(unity_mat: str | None, fbx_slot: str, shared_part=True) -> int:
    """2 = same name, 1 = one contains the other ("Thong" in "!LesiThongMaid") or both share 4 characters
    ("Straps" / "Tail Strap"), else 0. Decides between renderers with the same slot count, which would otherwise
    be a tie (Lesi: body and accessories swapped)."""
    a, b = norm(unity_mat), norm(fbx_slot)
    if not a or not b:
        return 0
    if a == b:
        return 2
    short, long = sorted((a, b), key=len)
    if len(short) >= 3 and short in long:
        return 1
    return 1 if shared_part and any(short[i:i + 4] in long for i in range(len(short) - 3)) else 0


def name_similarity(unity_mat: str | None, fbx_slot: str) -> float:
    """0–1, only to break ties between equal scores ("Status Rings Small" is closer to "Status Ring Smoll" than
    "Rings" is)."""
    a, b = norm(unity_mat), norm(fbx_slot)
    return difflib.SequenceMatcher(None, a, b).ratio() if a and b else 0.0


def xxh64(data: bytes) -> int:
    """xxHash64 with seed 0 (Unity's hash for ids inside imported files)."""
    mask = (1 << 64) - 1
    p1, p2, p3 = 11400714785074694791, 14029467366897019727, 1609587929392839161
    p4, p5 = 9650029242287828579, 2870177450012600261
    rot = lambda x, b: ((x << b) | (x >> (64 - b))) & mask  # noqa: E731
    word = lambda k, size: int.from_bytes(data[k:k + size], "little")  # noqa: E731
    step = lambda acc, w: rot((acc + w * p2) & mask, 31) * p1 & mask  # noqa: E731
    n, i = len(data), 0
    if n >= 32:
        v = [(p1 + p2) & mask, p2, 0, -p1 & mask]
        while i + 32 <= n:
            for k in range(4):
                v[k] = step(v[k], word(i + 8 * k, 8))
            i += 32
        h = (rot(v[0], 1) + rot(v[1], 7) + rot(v[2], 12) + rot(v[3], 18)) & mask
        for x in v:
            h = ((h ^ step(0, x)) * p1 + p4) & mask
    else:
        h = p5
    h = (h + n) & mask
    while i + 8 <= n:
        h = (rot(h ^ step(0, word(i, 8)), 27) * p1 + p4) & mask
        i += 8
    if i + 4 <= n:
        h = (rot(h ^ (word(i, 4) * p1 & mask), 23) * p2 + p3) & mask
        i += 4
    while i < n:
        h = rot(h ^ (data[i] * p5 & mask), 11) * p1 & mask
        i += 1
    h = (h ^ (h >> 33)) * p2 & mask
    h = (h ^ (h >> 29)) * p3 & mask
    return h ^ (h >> 32)


def _file_id(text: str) -> int:
    h = xxh64(text.encode("utf-8"))
    return h - (1 << 64) if h >> 63 else h


def mesh_file_id(name: str) -> int:
    """fileID Unity gives the mesh of that name inside an imported FBX (signed 64 bit)."""
    return _file_id(f"Type:Mesh->{name}0")


def renderer_file_id(name: str) -> int:
    """fileID of the renderer on the object of that name directly below the FBX root (prefab instances refer to it)."""
    return _file_id(f"Type:SkinnedMeshRenderer->//RootNode/root/{name}/SkinnedMeshRenderer0")


def object_file_id(name: str) -> int:
    """fileID of the GameObject of that name directly below the FBX root."""
    return _file_id(f"Type:GameObject->//RootNode/root/{name}0")


def mesh_ids(fbx: str, meshes) -> dict[int, str]:
    """m_Mesh fileID -> mesh name: the computed ids, and the numbers older projects keep in the .meta file."""
    res = {}
    try:
        with open(fbx + ".meta", encoding="utf-8", errors="ignore") as f:
            text = f.read()
        for fid, name in re.findall(r"^    (43\d{5}): (.+)$", text, re.M) + \
                re.findall(r"first:\s+43: (-?\d+)\s+second: (.+)", text):
            name = name.strip().strip("'\"")
            if name in meshes:
                res[int(fid)] = name
    except OSError:
        pass
    res.update({mesh_file_id(m): m for m in meshes})
    return res


def assign_targets(ov: Overrides, slots: dict[str, list[str]], shapes: dict[str, int], mat_name,
                   names: dict[int, str] | None = None, fixed: dict[int, str] | None = None) -> dict[str, int]:
    """Override target (fileID) per mesh name. Same object name first, else scoring by equal material
    names per slot and matching slot/blendshape count. fixed: fileID -> mesh name known for certain."""
    scores = [(1000, 0.0, fid, mesh) for fid, mesh in (fixed or {}).items() if mesh in slots]
    for fid, n in (names or {}).items():
        for mesh in slots:
            if norm(mesh) == norm(n):
                scores.append((100, 0.0, fid, mesh))
    for fid in ov.targets():
        mats = ov.materials.get(fid, {})
        bss = ov.blendshapes.get(fid, {})
        for mesh, names in slots.items():
            if bss and max(bss) >= max(shapes.get(mesh, 0), 1):
                continue
            # Unity allows more materials than submeshes (extra layers on the last submesh, e.g. hair):
            # possible, but a worse match than an equal count
            # material name vs. FBX slot name, or else vs. the object name ("Bottoms - Shorts" / "Shorts.mat"); for the
            # object name only containment counts: a shared prefix ("Lesi_base" / "!LesiSteel") says nothing
            s = sum(max(name_score(mat_name(g), names[i]), name_score(mat_name(g), mesh, shared_part=False))
                    for i, g in mats.items() if i < len(names))
            s += 1 if mats and max(mats) == len(names) - 1 else 0
            s -= 1 if mats and max(mats) >= len(names) else 0
            s += 1 if bss and max(bss) < shapes.get(mesh, 0) else 0
            sim = sum(name_similarity(mat_name(g), names[i]) for i, g in mats.items() if i < len(names))
            scores.append((s, sim, fid, mesh))
    res, used = {}, set()
    for s, sim, fid, mesh in sorted(scores, key=lambda x: (-x[0], -x[1])):
        if mesh in res or fid in used:
            continue
        res[mesh] = fid
        used.add(fid)
    return res


def mat_file(path: str | None) -> str | None:
    """Only real .mat files: a slot can point at a material embedded in the FBX (the FBX's guid), which has no
    material document of its own; then the fallbacks apply (by name, else Blender keeps the FBX material)."""
    return path if path and path.lower().endswith(".mat") else None


def default_materials(project: Project, fbx: str) -> dict[str, str]:
    """FBX material name -> .mat path according to externalObjects of the meta file."""
    import yaml
    try:
        with open(fbx + ".meta", encoding="utf-8", errors="ignore") as f:
            meta = yaml.safe_load(f)
    except Exception:
        return {}
    res = {}
    ext = (meta or {}).get("ModelImporter", {}).get("externalObjects") or []
    for e in ext if isinstance(ext, list) else []:
        first, second = e.get("first") or {}, e.get("second") or {}
        if first.get("type", "").endswith("Material") and first.get("name"):
            p = project.idx.get(ref_guid(second))
            if p:
                res[first["name"]] = p
    return res


EMPTY_PROJECT = "The project is empty (no scenes or prefabs in Assets)."


def has_avatar_files(root: str) -> bool:
    """False for an empty project (only .gitkeep etc.): then "no avatar found" would be misleading."""
    assets = os.path.join(root, "Assets")
    return any(next(glob.iglob(os.path.join(assets, "**", pat), recursive=True), None) for pat in ("*.prefab", "*.unity"))


def filter_candidates(cands: list[dict], avatar: str) -> list[dict]:
    """Candidates whose name or file contains the text; an exact name comes first ("FERN" before "FERN Winter")."""
    a = avatar.lower()
    hits = [c for c in cands if a in (c["label"] + " " + c["file"]).lower()]
    return [c for c in hits if c["label"].lower() == a] + [c for c in hits if c["label"].lower() != a]


def build_config(root: str, avatar: str | int | None = None, name: str | None = None, hide=(), scale=1.0,
                 params=None, log=print) -> dict:
    pr = Project(root)
    cands = pr.candidates()
    if isinstance(avatar, int):
        cands = cands[avatar:avatar + 1] + [c for i, c in enumerate(cands) if i != avatar]  # index from candidates()
    elif avatar:
        cands = filter_candidates(cands, avatar)
    if not cands:
        if not has_avatar_files(root):
            raise SystemExit(EMPTY_PROJECT)
        raise SystemExit("No avatar (VRCAvatarDescriptor) found" + (f" for '{avatar}'" if avatar else ""))
    c = cands[0]
    desc = c["descriptor"] or {}
    names: dict[int, str] = {}
    object_names: dict[int, str] = {}  # renderer fileID -> object name in the avatar, if renamed there
    inactive: list[str] = []
    scene_state: dict[int, dict] = {}
    if c["instance"] is not None:
        inst = pr.docs(c["file"])[c["instance"]][1]
        src = ref_guid(inst.get("m_SourcePrefab"))
        src_path = pr.idx.get(src) or ""
        fbx = src_path if src_path.lower().endswith(".fbx") else pr.source_chain_fbx(src)
        if not fbx:
            raise SystemExit(f"No humanoid FBX found behind {os.path.relpath(c['file'], pr.assets)}")
        fbx_guid = pr.guid_of(fbx)
        ov = pr.instance_overrides(inst, fbx_guid)
        # which renderer is which: the real object names from Unity's import, if the Library has them
        from unity_library import fbx_renderer_names  # noqa: PLC0415
        names = fbx_renderer_names(root, fbx_guid)
        from unity_library import fbx_renderer_objects  # noqa: PLC0415
        object_names = {r: ov.names[g] for r, g in fbx_renderer_objects(root, fbx_guid).items() if g in ov.names}
    else:
        up = Unpacked(pr.docs(c["file"]), c["gameobject"])
        counts: dict[str, int] = {}
        for g in up.mesh_guid.values():
            p = pr.idx.get(g) or ""
            if p.lower().endswith(".fbx") and pr.is_humanoid(p):
                counts[g] = counts.get(g, 0) + 1
        if not counts:
            raise SystemExit(f"No humanoid FBX found for the meshes of {c['label']}")
        fbx_guid = max(counts, key=counts.get)
        fbx = pr.idx.get(fbx_guid)
        other = [up.names[f] for f, g in up.mesh_guid.items() if g != fbx_guid]
        if other:
            log(f"Note: meshes from other files are not included: {other}")
        keep = {f for f, g in up.mesh_guid.items() if g == fbx_guid}
        ov = Overrides()
        ov.materials = {f: m for f, m in up.ov.materials.items() if f in keep}
        ov.blendshapes = {f: b for f, b in up.ov.blendshapes.items() if f in keep}
        names = {f: up.names[f] for f in keep}
        object_names = dict(names)
        inactive = up.inactive
        scene_state = up.scene
        off = {f for f in up.off_names if ref_guid(pr.docs(c["file"])[f][1].get("m_Mesh")) == fbx_guid}
        off_names = {f: up.off_names[f] for f in off}
        off_ov = Overrides()
        off_ov.materials = {f: m for f, m in up.off_ov.materials.items() if f in off}
        off_ov.blendshapes = {f: b for f, b in up.off_ov.blendshapes.items() if f in off}

    scene = FbxScene.load(fbx)
    slots = scene.unity_slots()
    shapes = blendshape_counts(scene)
    mat_name = lambda g: os.path.basename(pr.idx.get(g) or "")[:-4]  # noqa: E731
    fixed = {}
    if c["instance"] is None:  # which mesh a renderer shows, whatever the objects are called (Sigrid: "♦Bangs" = 瀏海)
        ids = mesh_ids(fbx, slots)
        for f in set(names) | set(off_names):
            mesh = ids.get(int((pr.docs(c["file"])[f][1].get("m_Mesh") or {}).get("fileID", 0) or 0))
            if mesh:
                fixed[f] = mesh
    else:
        # parts this variant of the avatar deleted (Miyuki: the scene holds two, each without the other one's body)
        gone = [m for m in slots if ov.removed & {object_file_id(m), renderer_file_id(m)}]
        if gone:
            log(f"Deleted in the avatar: {gone}")
            slots = {m: n for m, n in slots.items() if m not in gone}
        ids = {renderer_file_id(m): m for m in slots}
        fixed = {f: ids[f] for f in ov.targets() if f in ids}
        off_meshes = {}
        # parts the avatar switches off (task 033, Xilo: spare tops, sweater, bodysuit): the menu switches them on
        for m in slots:
            off, disabled = ov.active.get(object_file_id(m)) is False, ov.enabled.get(renderer_file_id(m)) is False
            if off or disabled:
                name = ov.names.get(object_file_id(m), m)
                inactive.append(name)
                off_meshes[m] = {"parents": [], "off": [name] if off else [], "disabled": disabled}
    targets = assign_targets(ov, slots, shapes, mat_name, names, fixed)
    if c["instance"] is not None:
        scene_state.update({targets[m]: st for m, st in off_meshes.items() if targets.get(m) is not None})
    if c["instance"] is None:
        # unpacked: only meshes that appear as renderers in the avatar; the ones that are off there get what is left
        # over and stay only if the menu can switch them on (avatar_spec.drop_never_shown)
        rest = {m: n for m, n in slots.items() if m not in targets}
        ov.materials.update(off_ov.materials)
        ov.blendshapes.update(off_ov.blendshapes)
        taken = set(targets.values())  # a mesh that is not in the avatar must not get a renderer twice (Astrid "Heart")
        free = lambda d: {f: x for f, x in d.items() if f not in taken}  # noqa: E731
        left = Overrides()
        left.materials, left.blendshapes = free(off_ov.materials), free(off_ov.blendshapes)
        targets.update(assign_targets(left, rest, shapes, mat_name, free(off_names), free(fixed)))
        object_names.update(off_names)
        slots = {m: n for m, n in slots.items() if m in targets}
    if inactive:
        log(f"Hidden in the avatar: {inactive}")
    defaults = default_materials(pr, fbx)
    by_name = {}
    for g, p in pr.idx.paths.items():
        if p.lower().endswith(".mat"):
            by_name.setdefault(norm(os.path.basename(p)[:-4]), p)

    renderers = {}
    for mesh, names in slots.items():
        fid = targets.get(mesh)
        mats = ov.materials.get(fid, {}) if fid is not None else {}
        slot_mats = {}
        for i, fbx_name in enumerate(names):
            p = mat_file(pr.idx.get(mats.get(i)) if i in mats else None)
            p = p or mat_file(defaults.get(fbx_name)) or by_name.get(norm(fbx_name))
            slot_mats[fbx_name] = p
        renderers[mesh] = {
            "file_id": str(fid) if fid is not None else None,
            "materials": slot_mats,
            "blendshapes_by_index": {str(k): v for k, v in sorted((ov.blendshapes.get(fid, {}) if fid is not None else {}).items())},
        }
        st = scene_state.get(fid)
        if st and (st["parents"] or st["off"] or st["disabled"]):
            renderers[mesh]["scene"] = st
        if object_names.get(fid) and object_names[fid] != mesh:
            renderers[mesh]["object_name"] = object_names[fid]

    def layer(kind):
        for l in desc.get("baseAnimationLayers") or []:
            if int(l.get("type", -1)) == kind and not int(l.get("isDefault", 0) or 0):
                return pr.idx.get(ref_guid(l.get("animatorController")))
        return None

    from unity_library import fbx_object_names  # noqa: PLC0415
    from vrcfury import Walker, collect  # noqa: PLC0415
    project_root = os.path.dirname(pr.assets)
    fbx_guid = pr.guid_of(fbx)
    walker = Walker(pr, functools.lru_cache(None)(lambda g: fbx_object_names(project_root, g)),
                    {(fbx_guid, fid): mesh for mesh, fid in targets.items()})
    try:
        vf = collect(walker, c["file"], c["instance"], c["gameobject"], log)
    except Exception as e:  # noqa: BLE001  unusual prefab structure: convert without VRCFury
        log(f"VRCFury not read: {e}")
        vf = {}
    # objects from other files (props, toys, accessories): their children may share a name with an avatar mesh
    foreign = sorted({i["prefix"] for i in walker.fbx_instances if i["fbx"] != fbx and i["prefix"]}
                     | {r["path"] for r in walker.renderers if r["path"]
                        and pr.idx.get(ref_guid(r["doc"].get("m_Mesh"))) not in (fbx, None)})

    fx = layer(5) if int(desc.get("customizeAnimationLayers", 0) or 0) else None
    exp = pr.idx.get(ref_guid(desc.get("expressionParameters")))
    menu = pr.idx.get(ref_guid(desc.get("expressionsMenu")))
    cfg = {
        "name": name or re.sub(r"[^\w\- ]", "", c["label"]).strip() or "Avatar",
        "project": pr.assets,
        "avatar": {"file": c["file"], "instance": c["instance"], "blueprint": c["blueprint"]},
        "fbx": fbx,
        "fx": fx,
        "expressions": exp,
        "menu": menu,
        "hide_materials": list(hide),
        "scale": scale,
        "param_overrides": params or {},
        "renderers": renderers,
        "vrcfury": vf,
        "foreign_paths": foreign,
    }
    log(f"Avatar: {c['label']} ({os.path.relpath(c['file'], pr.assets)}"
        + (f", {c['blueprint']}" if c["blueprint"] else "") + ")")
    log(f"FBX: {os.path.relpath(fbx, pr.assets)}; FX: {os.path.relpath(fx, pr.assets) if fx else '-'}; "
        f"Parameter: {os.path.relpath(exp, pr.assets) if exp else '-'}")
    for mesh, r in renderers.items():
        missing = [n for n, p in r["materials"].items() if not p]
        log(f"  {mesh}: {len(r['materials'])} slots, target {r['file_id'] or '-'}"
            + (f", without material: {missing}" if missing else ""))
    if len(cands) > 1:
        log("More candidates (choose with --avatar): " + "; ".join(x["label"] for x in cands[1:6]))
    return cfg


MENU_TYPES = {101: "button", 102: "toggle", 103: "submenu", 201: "twoaxis", 202: "fouraxis", 203: "radial"}
PARAM_TYPES = {0: "int", 1: "float", 2: "bool"}


def menu_controls(menu_path: str | None, idx: GuidIndex, prefix="", seen=None, icons: dict | None = None) -> list[dict]:
    """Entries of the expressions menu (recursive): label, parameter, value, kind, icon (texture path or None).
    icons, if given, gets the icon of each submenu by its label ("Clothes / Upper")."""
    seen = seen if seen is not None else set()
    if not menu_path or menu_path in seen or not os.path.exists(menu_path):
        return []
    seen.add(menu_path)
    res = []
    try:
        docs = load_unity_yaml(menu_path)
    except Exception:
        return res
    for _, doc in docs.values():
        if not isinstance(doc, dict) or not isinstance(doc.get("controls"), list):
            continue
        for c in doc["controls"]:
            if not isinstance(c, dict):
                continue
            label = prefix + (re.sub(r"<[^>]*>", "", str(c.get("name") or "")).strip() or "?")
            kind = MENU_TYPES.get(int(c.get("type", 0) or 0), "")
            param = str((c.get("parameter") or {}).get("name") or "")
            icon = idx.get(ref_guid(c.get("icon"))) if c.get("icon") else None
            if kind == "submenu":
                if icons is not None and icon:
                    icons.setdefault(label, icon)
                res += menu_controls(idx.get(ref_guid(c.get("subMenu"))), idx, label + " / ", seen, icons)
            if kind == "radial":
                subs = c.get("subParameters") or []
                param = str((subs[0] or {}).get("name") or "") if subs and isinstance(subs[0], dict) else param
            if param and kind in ("button", "toggle", "radial"):
                res.append({"label": label, "param": param, "value": float(c.get("value", 1) or 0), "kind": kind, "icon": icon})
    return res


def expression_params(path: str | None) -> list[dict]:
    """Parameters of a VRCExpressionParameters asset: name, type, default."""
    res = []
    if path and os.path.exists(path):
        for _, doc in load_unity_yaml(path).values():
            if isinstance(doc, dict) and isinstance(doc.get("parameters"), list):
                for p in doc["parameters"]:
                    if isinstance(p, dict) and p.get("name"):
                        res.append({"name": str(p["name"]), "type": PARAM_TYPES.get(int(p.get("valueType", 1) or 0), "float"),
                                    "default": float(p.get("defaultValue", 0) or 0)})
    return res


def avatar_options(cfg: dict) -> dict:
    """What can be set when converting: menu entries, expression parameters, materials (parts)."""
    from vrcfury import options as vrcfury_options  # noqa: PLC0415
    params = expression_params(cfg.get("expressions"))
    idx = GuidIndex(cfg["project"]) if cfg.get("menu") or cfg.get("vrcfury") else None
    icons: dict = {}
    menu = menu_controls(cfg.get("menu"), idx, icons=icons) if cfg.get("menu") else []
    known = {p["name"] for p in params}
    menu = [m for m in menu if m["param"] in known]
    if cfg.get("vrcfury"):
        vp, vm = vrcfury_options(cfg["vrcfury"], idx, menu_controls, functools.lru_cache(None)(expression_params))
        params += [p for p in vp if p["name"] not in known and not known.add(p["name"])]
        menu += vm
    mats = sorted({m for r in cfg.get("renderers", {}).values() for m in r.get("materials", {})}, key=str.lower)
    return {"params": params, "menu": menu, "materials": mats, "menu_icons": icons}


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("project")
    ap.add_argument("out", nargs="?")
    ap.add_argument("--avatar")
    ap.add_argument("--name")
    ap.add_argument("--hide", nargs="*", default=[])
    ap.add_argument("--scale", type=float, default=1.0)
    ap.add_argument("--set", nargs="*", default=[], help="expression parameter, e.g. Wings=1")
    ap.add_argument("--list", action="store_true", help="only list candidates")
    a = ap.parse_args(argv[1:])
    if a.list:
        for c in Project(a.project).candidates():
            print(f"{c['label']}\t{c['blueprint']}\t{c['file']}")
        return
    params = {}
    for s in a.set:
        k, _, v = s.partition("=")
        params[k] = float(v)
    cfg = build_config(a.project, a.avatar, a.name, a.hide, a.scale, params)
    with open(a.out, "w", encoding="utf-8") as f:
        json.dump(cfg, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main(sys.argv)
