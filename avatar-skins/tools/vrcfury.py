"""VRCFury components of an avatar: toggles and full controllers, resolved for the converter.

VRCFury adds menu toggles and whole FX controllers only when the avatar is uploaded, so they are not in the
avatar's own FX controller. Without them, parts that a toggle switches off by default stay visible, and colours or
blendshapes from merged controllers are missing.

Two steps:
- `collect()` walks the avatar's hierarchy across nested prefabs (needs the project) and turns every VRCFury
  component into plain data: object references become paths relative to the avatar root, assets become file
  paths. The result is stored in the avatar config ("vrcfury").
- `evaluate()` computes the default state (or the state for chosen parameters) from that data alone.

VRCFury's rules used here: a toggle that is off leaves everything in the scene state, except that objects it
turns on (mode TurnOn) are off and objects it turns off (TurnOff) are on. Merged controllers and toggles come
after the avatar's own FX layers and win. Animation paths of a full controller are relative to the object it sits
on (or its rootObjOverride); the converter matches objects by name at the end of the path, so the prefix is safe.
"""
from __future__ import annotations

import os

from unity_assets import ref_guid

SCRIPT_GUID = "d9e94e501a2d4c95bff3d5601013d923"  # VF.Model.VRCFury
FX_LAYER = 5  # VRCAvatarDescriptor.AnimLayerType.FX
TRANSFORMS = (4, 224)
OBJ_MODES = {0: "on", 1: "off", 2: "flip"}
# UnityEngine.HumanBodyBones (index) -> humanName in the FBX import settings
HUMAN_BONES = ["Hips", "LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg", "LeftFoot", "RightFoot",
               "Spine", "Chest", "Neck", "Head", "LeftShoulder", "RightShoulder", "LeftUpperArm", "RightUpperArm",
               "LeftLowerArm", "RightLowerArm", "LeftHand", "RightHand", "LeftToes", "RightToes", "LeftEye",
               "RightEye", "Jaw"] + [""] * 30 + ["UpperChest"]  # ObjectToggleAction.Mode: TurnOn, TurnOff, Toggle


def join(prefix: str, name: str) -> str:
    return name if not prefix else f"{prefix}/{name}"


def _fid(ref) -> int:
    return int((ref or {}).get("fileID", 0) or 0) if isinstance(ref, dict) else 0


def asset_guid(ref) -> str | None:
    """GUID of a VRCFury asset reference ({objRef, guid, id: "guid|path"}) or of a plain Unity reference."""
    if not isinstance(ref, dict):
        return None
    for g in (ref_guid(ref.get("objRef")), ref.get("guid"), str(ref.get("id") or "").split("|")[0], ref_guid(ref)):
        if g and len(str(g)) == 32:
            return str(g)
    return None


def resolve_refs(doc: dict) -> list[dict]:
    """Features of a VRCFury component with all [SerializeReference] entries ({rid: n}) filled in; each feature
    and action carries its class name under "_class"."""
    refs = {r.get("rid"): r for r in ((doc.get("references") or {}).get("RefIds") or []) if isinstance(r, dict)}

    def res(v, depth=0):
        if depth > 30:
            return None
        if isinstance(v, dict):
            if set(v) == {"rid"}:
                r = refs.get(v["rid"])
                if not r:
                    return None
                d = dict(r.get("data") or {})
                d["_class"] = str((r.get("type") or {}).get("class") or "")
                return res(d, depth + 1)
            return {k: res(x, depth + 1) for k, x in v.items()}
        if isinstance(v, list):
            return [res(x, depth + 1) for x in v]
        return v

    items = [res(doc.get("content"))] if doc.get("content") else []
    items += [res(f) for f in ((doc.get("config") or {}).get("features") or [])]
    return [i for i in items if isinstance(i, dict) and i.get("_class")]


class Walker:
    """Objects of an avatar across prefab nesting. paths: (file, fileID) -> path of the GameObject relative to the
    avatar root, for GameObjects and their components (also stripped ones from prefab instances)."""

    def __init__(self, project, fbx_names=None, renderer_mesh=None):
        self.pr = project
        self.fbx_names = fbx_names or (lambda guid: {})   # FBX guid -> {GameObject fileID: name}
        self.renderer_mesh = renderer_mesh or {}           # (FBX guid, renderer fileID) -> mesh name
        self.paths: dict[tuple[str, int], str] = {}
        self.active: dict[str, bool] = {}
        self.own_active: dict[str, bool] = {}  # path -> the object's own m_IsActive in the scene (parents not included)
        self.fbx_instances: list[dict] = []    # FBX prefab instances: file, inst, fbx, prefix, stack (outer instances)
        self.renderers: list[dict] = []        # SkinnedMeshRenderers defined in a file (unpacked): file, fid, doc, path
        self.stack: list[tuple[str, int]] = []
        self.components: list[tuple[str, int, dict, str]] = []  # (file, fileID, doc, owner path)
        self.root_hints: set[int] = set()  # stripped GameObject of the avatar root (holds the descriptor)
        self._index: dict[str, dict] = {}
        self._seen: set = set()

    def index(self, path: str) -> dict:
        if path in self._index:
            return self._index[path]
        docs = self.pr.docs(path)
        tr_of_go, children, nested, comps = {}, {}, {}, {}
        for fid, (cls, d) in docs.items():
            if not isinstance(d, dict):
                continue
            if cls in TRANSFORMS:
                tr_of_go[_fid(d.get("m_GameObject"))] = fid
                if "m_Father" in d:
                    children.setdefault(_fid(d.get("m_Father")), []).append(fid)
            elif cls == 1001:
                parent = _fid((d.get("m_Modification") or {}).get("m_TransformParent"))
                nested.setdefault(parent, []).append(fid)
            if cls not in TRANSFORMS and cls != 1 and "m_GameObject" in d:
                comps.setdefault(_fid(d.get("m_GameObject")), []).append(fid)
        ix = {"docs": docs, "tr_of_go": tr_of_go, "children": children, "nested": nested, "comps": comps}
        self._index[path] = ix
        return ix

    # ------------------------------------------------------------ walking

    def walk_go(self, path: str, go: int, prefix: str, active=True, depth=0):
        """A GameObject that is defined in this file, with its components, children and nested prefabs."""
        if (path, go) in self._seen or depth > 60:
            return
        self._seen.add((path, go))
        ix = self.index(path)
        d = ix["docs"].get(go, (0, {}))[1]
        own = bool(int(d.get("m_IsActive", 1) or 0)) if depth else True
        active = active and own
        self.own_active.setdefault(prefix, own)
        self._register(path, go, prefix, active)
        tr = ix["tr_of_go"].get(go)
        for ch in ix["children"].get(tr, []) if tr else []:
            cgo = _fid(ix["docs"][ch][1].get("m_GameObject"))
            name = str(ix["docs"].get(cgo, (0, {}))[1].get("m_Name") or "")
            self.walk_go(path, cgo, join(prefix, name), active, depth + 1)
        for inst in ix["nested"].get(tr, []) if tr else []:
            self.walk_instance(path, inst, join(prefix, self.instance_name(path, inst)), active, depth + 1)

    def _register(self, path: str, go: int, prefix: str, active: bool):
        ix = self.index(path)
        self.paths[(path, go)] = prefix
        self.active[prefix] = active
        for c in ix["comps"].get(go, []):
            self.paths[(path, c)] = prefix
            cls, cd = ix["docs"][c]
            if ref_guid(cd.get("m_Script")) == SCRIPT_GUID and (path, c) not in self._seen:
                self._seen.add((path, c))
                self.components.append((path, c, cd, prefix))
            if cls == 137 and "m_Mesh" in cd:
                self.renderers.append({"file": path, "fid": c, "doc": cd, "path": prefix})

    def source_root(self, src: str):
        """Root of a prefab file: ("go", fileID) or ("instance", fileID) for prefab variants."""
        ix = self.index(src)
        for fid, (cls, d) in ix["docs"].items():
            if cls in TRANSFORMS and "m_Father" in d and not _fid(d.get("m_Father")) and not _fid(d.get("m_PrefabInstance")):
                return "go", _fid(d.get("m_GameObject"))
        for inst in ix["nested"].get(0, []):
            return "instance", inst
        return None, 0

    def instance_name(self, path: str, inst: int) -> str:
        d = self.index(path)["docs"][inst][1]
        src = self.pr.idx.get(ref_guid(d.get("m_SourcePrefab"))) or ""
        names = [str(m.get("value") or "") for m in ((d.get("m_Modification") or {}).get("m_Modifications") or [])
                 if isinstance(m, dict) and m.get("propertyPath") == "m_Name"]
        if src.lower().endswith(".prefab"):
            kind, root = self.source_root(src)
            if kind == "go":
                own = [str(m.get("value") or "") for m in ((d.get("m_Modification") or {}).get("m_Modifications") or [])
                       if isinstance(m, dict) and m.get("propertyPath") == "m_Name" and _fid(m.get("target")) == root]
                return own[0] if own else str(self.index(src)["docs"].get(root, (0, {}))[1].get("m_Name") or "")
            if kind == "instance":
                return names[0] if names else self.instance_name(src, root)
        return names[0] if names else os.path.splitext(os.path.basename(src))[0]

    def walk_instance(self, path: str, inst: int, prefix: str, active=True, depth=0):
        """A prefab instance: first everything in its source (prefab or FBX), then what this file adds to it."""
        if (path, inst) in self._seen or depth > 60:
            return
        self._seen.add((path, inst))
        ix = self.index(path)
        d = ix["docs"][inst][1]
        guid = ref_guid(d.get("m_SourcePrefab"))
        src = self.pr.idx.get(guid) or ""
        self.stack.append((path, inst))
        try:
            self._walk_instance(path, inst, d, guid, src, prefix, active, depth)
        finally:
            self.stack.pop()

    def _walk_instance(self, path, inst, d, guid, src, prefix, active, depth):
        ix = self.index(path)
        if src.lower().endswith(".prefab"):
            kind, root = self.source_root(src)
            if kind == "go":
                self.walk_go(src, root, prefix, active, depth + 1)
            elif kind == "instance":
                self.walk_instance(src, root, prefix, active, depth + 1)
        elif src.lower().endswith(".fbx"):
            for fid, name in self.fbx_names(guid).items():
                self.paths.setdefault((src, fid), join(prefix, name))
            self.fbx_instances.append({"file": path, "inst": inst, "fbx": src, "guid": guid, "prefix": prefix,
                                       "stack": list(self.stack)})
        # stripped objects of this instance: same path as their source object
        stripped = [(fid, dd) for fid, (cls, dd) in ix["docs"].items()
                    if isinstance(dd, dict) and _fid(dd.get("m_PrefabInstance")) == inst and "m_CorrespondingSourceObject" in dd]
        mods = [m for m in ((d.get("m_Modification") or {}).get("m_Modifications") or []) if isinstance(m, dict)]
        # without names for the source objects (FBX without Library): Unity always stores the position of the
        # instance root, so those targets are the root transform; a renamed object gets its name from m_Name
        root_src = {_fid(m.get("target")) for m in mods
                    if str(m.get("propertyPath")) in ("m_LocalPosition.x", "m_RootOrder", "m_LocalRotation.w")}
        renamed = {_fid(m.get("target")): str(m.get("value") or "") for m in mods if m.get("propertyPath") == "m_Name"}
        for fid, dd in stripped:
            sref = dd.get("m_CorrespondingSourceObject") or {}
            spath = self.pr.idx.get(ref_guid(sref)) or ""
            p = self.paths.get((spath, _fid(sref)))
            if p is None:
                mesh = self.renderer_mesh.get((ref_guid(sref), _fid(sref)))
                p = join(prefix, mesh) if mesh else None
                if p is not None and "m_GameObject" in dd:
                    self.paths.setdefault((path, _fid(dd.get("m_GameObject"))), p)
            if p is None and (_fid(sref) in root_src or fid in self.root_hints):
                p = prefix
            if p is not None:
                self.paths.setdefault((path, fid), p)
        for fid, dd in stripped:
            if (path, fid) not in self.paths:
                sfid = _fid(dd.get("m_CorrespondingSourceObject"))
                self.paths[(path, fid)] = join(prefix, renamed[sfid]) if renamed.get(sfid) else join(prefix, f"?{sfid}")
        # switched on/off in this instance: overrides the source's own state
        by_source = {(ref_guid(dd.get("m_CorrespondingSourceObject")), _fid(dd.get("m_CorrespondingSourceObject"))): fid
                     for fid, dd in stripped}
        for m in mods:
            if m.get("propertyPath") == "m_IsActive":
                tg = m.get("target") or {}
                key = (ref_guid(tg) or guid, _fid(tg))
                p = self.paths.get((path, by_source[key])) if key in by_source else \
                    self.paths.get((self.pr.idx.get(key[0]) or "", key[1]))
                if p is not None:
                    self.own_active[p] = bool(int(float(m.get("value") or 0)))
        # what this file adds: components on stripped objects, children of stripped transforms, nested prefabs
        for fid, dd in stripped:
            p = self.paths.get((path, fid))
            if p is None:
                continue
            for c in ix["comps"].get(fid, []):
                self.paths[(path, c)] = p
                cd = ix["docs"][c][1]
                if ref_guid(cd.get("m_Script")) == SCRIPT_GUID and (path, c) not in self._seen:
                    self._seen.add((path, c))
                    self.components.append((path, c, cd, p))
            for ch in ix["children"].get(fid, []):
                cgo = _fid(ix["docs"][ch][1].get("m_GameObject"))
                name = str(ix["docs"].get(cgo, (0, {}))[1].get("m_Name") or "")
                self.walk_go(path, cgo, join(p, name), active, depth + 1)
            for n in ix["nested"].get(fid, []):
                self.walk_instance(path, n, join(p, self.instance_name(path, n)), active, depth + 1)


# ---------------------------------------------------------------- features -> data

def collect(walker: Walker, avatar_file: str, instance: int | None, gameobject: int | None, log=print) -> dict:
    """Toggles and full controllers in the avatar (see module docstring); {} if there are none."""
    if instance is not None:
        if gameobject:
            walker.root_hints.add(gameobject)
        walker.walk_instance(avatar_file, instance, "")
    elif gameobject:
        walker.walk_go(avatar_file, gameobject, "")
    idx = walker.pr.idx
    toggles, controllers, links, skipped = [], [], [], {}
    unresolved = 0

    def obj(file, ref):
        return walker.paths.get((file, _fid(ref))) if _fid(ref) else None

    def actions(file, owner, state) -> list[dict]:
        nonlocal unresolved
        res = []
        for a in (state or {}).get("actions") or []:
            if not isinstance(a, dict):
                continue
            cls = a.get("_class")
            if cls == "ObjectToggleAction":
                p = obj(file, a.get("obj"))
                if p is None:
                    unresolved += 1
                    continue
                res.append({"type": "object", "path": p, "mode": OBJ_MODES.get(int(a.get("mode", 0) or 0), "on"),
                            "active": walker.active.get(p, True)})
            elif cls == "BlendShapeAction":
                r = None if int(a.get("allRenderers", 1) or 0) else obj(file, a.get("renderer"))
                res.append({"type": "blendshape", "renderer": r, "name": str(a.get("blendShape") or ""),
                            "value": float(a.get("blendShapeValue", 100) or 0)})
            elif cls == "MaterialPropertyAction":
                r = None if int(a.get("affectAllMeshes", 0) or 0) else obj(file, a.get("renderer2")) or obj(file, a.get("renderer"))
                if r is None and not int(a.get("affectAllMeshes", 0) or 0):
                    unresolved += 1
                    continue
                ptype = int(a.get("propertyType", 0) or 0)
                if ptype == 1:
                    c = a.get("valueColor") or {}
                    value = [float(c.get(k, 0) or 0) for k in "rgba"]
                elif ptype in (2, 3):
                    v = a.get("valueVector") or {}
                    value = [float(v.get(k, 0) or 0) for k in "xyzw"]
                else:
                    value = float(a.get("value", 0) or 0)
                res.append({"type": "material", "renderer": r, "prop": str(a.get("propertyName") or ""),
                            "ptype": ptype, "value": value})
            elif cls == "AnimationClipAction":
                p = idx.get(asset_guid(a.get("clip") or a.get("motion")))
                if p and p.lower().endswith(".anim"):
                    res.append({"type": "clip", "clip": p, "root": owner})
                else:
                    unresolved += 1
            elif cls == "FxFloatAction":
                res.append({"type": "fxfloat", "name": str(a.get("name") or ""), "value": float(a.get("value", 0) or 0)})
            else:
                skipped[cls] = skipped.get(cls, 0) + 1
        return res

    for file, _, doc, owner in walker.components:
        for f in resolve_refs(doc):
            cls = f["_class"]
            if cls == "Toggle":
                name = str(f.get("name") or "").strip() or owner or "Toggle"
                slider = bool(int(f.get("slider", 0) or 0))
                default = float(f.get("defaultSliderValue", 0) or 0) if slider else (1.0 if int(f.get("defaultOn", 0) or 0) else 0.0)
                glob = str(f.get("globalParam") or "") if int(f.get("useGlobalParam", 0) or 0) else ""
                toggles.append({"name": name, "param": glob or f"VRCFury: {name}", "slider": slider, "default": default,
                                "actions": actions(file, owner, f.get("state"))})
            elif cls == "FullController":
                ctrls = [c for c in (f.get("controllers") or []) if isinstance(c, dict)]
                if asset_guid(f.get("controller")):
                    ctrls.append({"controller": f.get("controller"), "type": FX_LAYER})
                fx = [idx.get(asset_guid(c.get("controller"))) for c in ctrls if int(c.get("type", -1) or 0) == FX_LAYER]
                fx = [p for p in fx if p and p.lower().endswith(".controller")]
                menus = [(m.get("menu"), str(m.get("prefix") or "")) for m in (f.get("menus") or []) if isinstance(m, dict)]
                if asset_guid(f.get("menu")):
                    menus.append((f.get("menu"), ""))
                prms = [p.get("parameters") for p in (f.get("prms") or []) if isinstance(p, dict)]
                if asset_guid(f.get("parameters")):
                    prms.append(f.get("parameters"))
                root = obj(file, f.get("rootObjOverride")) if _fid(f.get("rootObjOverride")) else owner
                controllers.append({
                    "root": owner if root is None else root,
                    "fx": fx,
                    "menus": [[idx.get(asset_guid(m)), pre] for m, pre in menus if idx.get(asset_guid(m))],
                    "params": [idx.get(asset_guid(p)) for p in prms if idx.get(asset_guid(p))],
                    "global": [str(g) for g in (f.get("globalParams") or []) if g is not None],
                    "rewrite": [[str(r.get("from") or ""), str(r.get("to") or ""), bool(int(r.get("delete", 0) or 0))]
                                for r in (f.get("rewriteBindings") or []) if isinstance(r, dict)],
                })
            elif cls == "ArmatureLink":
                targets = []
                for lt in f.get("linkTo") or []:
                    if not isinstance(lt, dict):
                        continue
                    if int(lt.get("useObj", 0) or 0) and obj(file, lt.get("obj")) is not None:
                        targets.append({"path": obj(file, lt.get("obj"))})
                    elif int(lt.get("useBone", 1) or 0):
                        b = int(lt.get("bone", 0) or 0)
                        targets.append({"human": HUMAN_BONES[b] if 0 <= b < len(HUMAN_BONES) else ""})
                if not targets and "boneOnAvatar" in f:  # older versions: one bone
                    b = int(f.get("boneOnAvatar", 0) or 0)
                    targets.append({"human": HUMAN_BONES[b] if 0 <= b < len(HUMAN_BONES) else ""})
                links.append({"owner": owner, "prop_bone": obj(file, f.get("propBone")),
                              "targets": targets, "suffix": str(f.get("removeBoneSuffix") or "")})
            else:
                skipped[cls] = skipped.get(cls, 0) + 1
    if not toggles and not controllers and not links:
        return {}
    n_fx = sum(len(c["fx"]) for c in controllers)
    log(f"VRCFury: {len(toggles)} toggles, {len(controllers)} full controllers ({n_fx} FX), {len(links)} armature links"
        + (f", {unresolved} references not found" if unresolved else ""))
    return {"toggles": toggles, "controllers": controllers, "links": links, "unresolved": unresolved, "skipped": skipped}


# ---------------------------------------------------------------- evaluation

def rebind(path: str, root: str, rewrite: list) -> str | None:
    """Animation path of a full controller -> path from the avatar root (None: binding deleted)."""
    for frm, to, delete in rewrite:
        if frm and (path == frm or path.startswith(frm + "/")):
            if delete:
                return None
            path = to + path[len(frm):]
            break
    return join(root, path) if path else root


def toggle_weight(t: dict, params: dict) -> float:
    v = float(params.get(t["param"], t["default"]))
    return max(0.0, min(1.0, v)) if t["slider"] else (1.0 if v >= 0.5 else 0.0)


def fx_params(vf: dict, params: dict) -> dict:
    """FX parameters that switched-on toggles set (FxFloatAction)."""
    res = {}
    for t in vf.get("toggles", []):
        if toggle_weight(t, params) > 0:
            for a in t["actions"]:
                if a["type"] == "fxfloat" and a["name"]:
                    res[a["name"]] = a["value"]
    return res


def controller_params(c: dict, params: dict, params_of) -> dict:
    """Parameters for one full controller: its own defaults, then the avatar's values for global ones and for
    names it has (chosen in the menu or set by a toggle)."""
    own = {q["name"]: q["default"] for p in c["params"] for q in params_of(p)}
    res = dict(own)
    every = "*" in c.get("global", [])
    for k, v in params.items():
        if every or k in own or k in c.get("global", []):
            res[k] = v
    return res


def evaluate(vf: dict, params: dict, meshes, controller, clip, params_of) -> dict:
    """Animated values from VRCFury: {(path, attribute): value}, like Controller.evaluate.
    controller(path) -> Controller, clip(path) -> Clip, params_of(parameters asset path) -> [{name, type, default}]."""
    values: dict = {}
    if not vf:
        return values
    params = dict(params)
    params.update(fx_params(vf, params))
    for c in vf.get("controllers", []):
        p = controller_params(c, params, params_of)
        for fx in c["fx"]:
            try:
                anim = controller(fx).evaluate(p)
            except Exception:  # noqa: BLE001  broken or unusual controller: leave it out
                continue
            for (path, attr), v in anim.items():
                np = rebind(path, c["root"], c.get("rewrite", []))
                if np is not None:
                    values[(np, attr)] = v
    for t in vf.get("toggles", []):
        w = toggle_weight(t, params)
        for a in t["actions"]:
            kind = a["type"]
            if kind == "object":
                on = w > 0
                if a["mode"] == "on":
                    values[(a["path"], "m_IsActive")] = 1.0 if on else 0.0
                elif a["mode"] == "off":
                    values[(a["path"], "m_IsActive")] = 0.0 if on else 1.0
                elif on:
                    values[(a["path"], "m_IsActive")] = 0.0 if a.get("active", True) else 1.0
            elif w <= 0:
                continue
            elif kind == "blendshape":
                for m in ([a["renderer"]] if a["renderer"] else meshes):
                    values[(m, "blendShape." + a["name"])] = a["value"] * w
            elif kind == "material":
                for m in ([a["renderer"]] if a["renderer"] else meshes):
                    if isinstance(a["value"], list):
                        if w >= 0.5:
                            for k, v in zip("rgba" if a["ptype"] == 1 else "xyzw", a["value"]):
                                values[(m, f"material.{a['prop']}.{k}")] = v
                    else:
                        # a slider blends from the resting value to the set one; sliders in practice move hue
                        # shifts and offsets whose resting value is 0
                        values[(m, "material." + a["prop"])] = a["value"] * w
            elif kind == "clip" and w >= 0.5:
                cl = clip(a["clip"])
                if cl is not None:
                    for (path, attr), v in cl.sample(0.0).items():
                        values[(join(a["root"], path) if path else a["root"], attr)] = v
    return values


def options(vf: dict, idx, menu_controls, params_of) -> tuple[list[dict], list[dict]]:
    """Parameters and menu entries VRCFury adds (for the converter window)."""
    params, menu = [], []
    for t in vf.get("toggles", []):
        params.append({"name": t["param"], "type": "float" if t["slider"] else "bool", "default": t["default"]})
        menu.append({"label": t["name"], "param": t["param"], "value": 1.0, "kind": "radial" if t["slider"] else "toggle"})
    for c in vf.get("controllers", []):
        own = [q for p in c["params"] for q in params_of(p)]
        known = {q["name"] for q in own}
        params += own
        for path, prefix in c["menus"]:
            pre = prefix.strip().strip("/")
            menu += [m for m in menu_controls(path, idx, pre + " / " if pre else "") if m["param"] in known]
    return params, menu
