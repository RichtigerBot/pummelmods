"""Read Unity project files (YAML) and compute the default state of a VRChat avatar.

Read-only. Result: per sub-model the materials per slot (texture, colour, hue),
hidden UDIM tiles and blendshape values, as the avatar looks without any toggles.
"""
from __future__ import annotations

import glob
import os
import re
from dataclasses import dataclass, field

import yaml

try:
    _Loader = yaml.CSafeLoader
except AttributeError:  # pragma: no cover
    _Loader = yaml.SafeLoader

_HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?\s*$", re.M)


def parse_unity_yaml(text: str) -> dict[int, tuple[int, dict]]:
    """fileID -> (classID, content). Content is the object under the type name (e.g. AnimatorState)."""
    out: dict[int, tuple[int, dict]] = {}
    heads = list(_HEADER.finditer(text))
    for i, h in enumerate(heads):
        body = text[h.end(): heads[i + 1].start() if i + 1 < len(heads) else len(text)]
        doc = yaml.load(body, Loader=_Loader)
        if isinstance(doc, dict) and len(doc) == 1:
            doc = next(iter(doc.values()))
        if isinstance(doc, dict) and doc.get("m_Name") is not None and not isinstance(doc["m_Name"], str):
            doc["m_Name"] = str(doc["m_Name"])  # names like "1" or "2.5" arrive as numbers
        out[int(h.group(2))] = (int(h.group(1)), doc or {})
    return out


def decode_text(data: bytes) -> str:
    """Unity writes UTF-8, but files from older tools or hand edits can be Windows-1252 (e.g. "è" as 0xE8)."""
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    try:
        return data.decode("utf-8")
    except UnicodeDecodeError:
        return data.decode("cp1252", errors="replace")


def read_text(path: str) -> str:
    with open(path, "rb") as f:
        return decode_text(f.read())


def load_unity_yaml(path: str) -> dict[int, tuple[int, dict]]:
    return parse_unity_yaml(read_text(path))


def read_guid(meta_path: str) -> str | None:
    with open(meta_path, encoding="utf-8", errors="ignore") as f:
        m = re.search(r"^guid: (\w+)", f.read(), re.M)
    return m.group(1) if m else None


IMAGE_EXTS = (".png", ".jpg", ".jpeg", ".tga", ".psd", ".bmp", ".tif", ".tiff")


def textures_by_name(paths, near: str) -> dict[str, str]:
    """Image file name (lower case) -> path; with duplicates the one closest to `near` (e.g. the FBX folder)."""
    near_parts = os.path.normpath(near).split(os.sep)

    def closeness(p):
        parts = os.path.normpath(p).split(os.sep)
        common = 0
        for a, b in zip(parts, near_parts):
            if a != b:
                break
            common += 1
        return (common, -len(parts))

    res: dict[str, str] = {}
    for p in paths:
        if not p.lower().endswith(IMAGE_EXTS):
            continue
        k = os.path.basename(p).lower()
        if k not in res or closeness(p) > closeness(res[k]):
            res[k] = p
    return res


class GuidIndex:
    """guid -> path for all files below an Assets folder."""

    def __init__(self, assets_dir: str, exts=(".mat", ".anim", ".controller", ".asset", ".fbx", ".prefab") + IMAGE_EXTS):
        self.paths: dict[str, str] = {}
        for meta in glob.glob(os.path.join(assets_dir, "**", "*.meta"), recursive=True):
            target = meta[:-5]
            if target.lower().endswith(exts):
                g = read_guid(meta)
                if g:
                    self.paths[g] = target

    def get(self, guid: str | None) -> str | None:
        return self.paths.get(guid) if guid else None


def ref_guid(ref) -> str | None:
    return ref.get("guid") if isinstance(ref, dict) else None


# ---------------------------------------------------------------- materials

@dataclass
class Material:
    name: str
    floats: dict[str, float]
    colors: dict[str, tuple[float, float, float, float]]
    textures: dict[str, str | None]  # property -> guid
    tex_st: dict = field(default_factory=dict)  # property -> [scale x, scale y, offset x, offset y]

    @staticmethod
    def from_doc(doc: dict) -> "Material":
        props = doc.get("m_SavedProperties", {}) or {}

        def flat(key):
            res = {}
            for entry in props.get(key, []) or []:
                for k, v in entry.items():
                    res[k] = v
            return res

        floats = {k: float(v) for k, v in flat("m_Floats").items()}
        colors = {k: (float(v.get("r", 1)), float(v.get("g", 1)), float(v.get("b", 1)), float(v.get("a", 1)))
                  for k, v in flat("m_Colors").items() if isinstance(v, dict)}
        texenvs = {k: v for k, v in flat("m_TexEnvs").items() if isinstance(v, dict)}
        textures = {k: ref_guid(v.get("m_Texture")) for k, v in texenvs.items()}

        def st(v):
            sc, of = v.get("m_Scale") or {}, v.get("m_Offset") or {}
            return [float(sc.get("x", 1)), float(sc.get("y", 1)), float(of.get("x", 0)), float(of.get("y", 0))]

        return Material(doc.get("m_Name", ""), floats, colors, textures, {k: st(v) for k, v in texenvs.items()})

    @staticmethod
    def load(path: str) -> "Material":
        docs = load_unity_yaml(path)
        for cls, doc in docs.values():
            if cls == 21:
                return Material.from_doc(doc)
        raise ValueError("no material in " + path)


_TILE = re.compile(r"^_UDIMDiscardRow(\d)_(\d)(?:_.+)?$")


def discarded_tiles(floats: dict[str, float], suffix: str | None = None) -> list[tuple[int, int]]:
    """Hidden UDIM tiles (row, column) when UDIM discard is on. Without suffix renamed variants (…_Hoodie) count
    too. With the suffix the animations use (…_Hair1), that variant decides per tile and older leftovers of
    earlier renames (…_Hair) are ignored; tiles without that variant fall back to the plain property."""
    if floats.get("_EnableUDIMDiscardOptions", 0) < 0.5:
        return []
    tiles = set()
    if suffix:
        cells = {(int(m.group(1)), int(m.group(2))) for k in floats if (m := _TILE.match(k))}
        for r, c in cells:
            v = floats.get(f"_UDIMDiscardRow{r}_{c}_{suffix}", floats.get(f"_UDIMDiscardRow{r}_{c}", 0.0))
            if v >= 0.5:
                tiles.add((r, c))
        return sorted(tiles)
    for k, v in floats.items():
        m = _TILE.match(k)
        if m and v >= 0.5:
            tiles.add((int(m.group(1)), int(m.group(2))))
    return sorted(tiles)


def fully_dissolved(floats: dict[str, float]) -> bool:
    """Poiyomi dissolve fully dissolved (e.g. _DissolveAlpha_FishnetArm = 1). Only if dissolve is switched on
    (_EnableDissolve, also an animated copy with suffix); materials without the toggle count as switched on."""
    enables = [v for k, v in floats.items() if re.match(r"^_EnableDissolve(?:_.+)?$", k)]
    if enables and max(enables) < 0.5:
        return False
    for k, v in floats.items():
        if re.match(r"^_DissolveAlpha(?:_.+)?$", k) and v >= 0.99:
            return True
    return False


# ---------------------------------------------------------------- animations

@dataclass
class Curve:
    path: str
    attribute: str
    keys: list[tuple[float, float]]

    def at(self, t: float | None) -> float:
        """Value at time t; None = end."""
        if not self.keys:
            return 0.0
        if t is None or t >= self.keys[-1][0]:
            return self.keys[-1][1]
        if t <= self.keys[0][0]:
            return self.keys[0][1]
        for (t0, v0), (t1, v1) in zip(self.keys, self.keys[1:]):
            if t0 <= t <= t1:
                return v0 if t1 == t0 else v0 + (v1 - v0) * (t - t0) / (t1 - t0)
        return self.keys[-1][1]


@dataclass
class Clip:
    name: str
    curves: list[Curve]

    @property
    def length(self) -> float:
        return max((c.keys[-1][0] for c in self.curves if c.keys), default=0.0)

    @staticmethod
    def from_doc(doc: dict) -> "Clip":
        curves = []
        for fc in doc.get("m_FloatCurves", []) or []:
            keys = [(float(k["time"]), float(k["value"])) for k in (fc.get("curve", {}) or {}).get("m_Curve", []) or []]
            curves.append(Curve(str(fc.get("path", "")), str(fc.get("attribute", "")), keys))
        # Transform scale lives in its own list with vector keys; as m_LocalScale.x like Unity's float binding
        # (hair styles, ears and tails are switched by scaling their bone to 0)
        for sc in doc.get("m_ScaleCurves", []) or []:
            keys = []
            for k in (sc.get("curve", {}) or {}).get("m_Curve", []) or []:
                v = k.get("value")
                if isinstance(v, dict) and "x" in v:
                    keys.append((float(k["time"]), float(v["x"])))
            curves.append(Curve(str(sc.get("path", "")), "m_LocalScale.x", keys))
        return Clip(doc.get("m_Name", ""), curves)

    @staticmethod
    def load(path: str) -> "Clip":
        for cls, doc in load_unity_yaml(path).values():
            if cls == 74:
                return Clip.from_doc(doc)
        raise ValueError("no AnimationClip in " + path)

    def sample(self, normalized: float | None) -> dict[tuple[str, str], float]:
        """normalized: 0..1 (fraction of the length), None = end."""
        t = None if normalized is None else normalized * self.length
        return {(c.path, c.attribute): c.at(t) for c in self.curves}


# ---------------------------------------------------------------- animator controller

# AnimatorConditionMode
IF, IFNOT, GREATER, LESS, EQUALS, NOTEQUAL = 1, 2, 3, 4, 6, 7


def blend(a: dict, b: dict, w: float) -> dict:
    """Linear blend of two result dicts (w=0 → a, w=1 → b); missing keys taken from the other."""
    out = {}
    for k in set(a) | set(b):
        if k in a and k in b:
            out[k] = a[k] + (b[k] - a[k]) * w
        else:
            out[k] = a.get(k, b.get(k))
    return out


def condition_holds(mode: int, value: float, threshold: float) -> bool:
    if mode == IF:
        return value != 0
    if mode == IFNOT:
        return value == 0
    if mode == GREATER:
        return value > threshold
    if mode == LESS:
        return value < threshold
    if mode == EQUALS:
        return value == threshold
    if mode == NOTEQUAL:
        return value != threshold
    return False


# VRChat's built-in parameters as seen by the wearer of a loaded avatar standing on the ground (IsLocal: many FX
# controllers only start their toggles after a local "has loaded" parameter driver)
VRC_BUILTIN = {"IsLocal": 1.0, "Grounded": 1.0, "Upright": 1.0, "TrackingType": 3.0, "VRMode": 0.0, "AFK": 0.0,
               "Seated": 0.0, "InStation": 0.0, "MuteSelf": 0.0, "IsOnFriendsList": 0.0}


class Controller:
    """Evaluates an animator controller for fixed parameter values (final state after settling), including
    VRChat's built-in parameters and avatar parameter drivers of the states it passes."""

    def __init__(self, docs: dict[int, tuple[int, dict]], clip_loader):
        self.docs = docs
        self.clip_loader = clip_loader  # guid -> Clip | None
        ctrl = next(doc for cls, doc in docs.values() if cls == 91)
        self.layers = ctrl.get("m_AnimatorLayers", []) or []
        self.defaults = {}
        for p in ctrl.get("m_AnimatorParameters", []) or []:
            t = p.get("m_Type")
            if t == 1:
                v = float(p.get("m_DefaultFloat", 0))
            elif t == 3:
                v = float(p.get("m_DefaultInt", 0))
            else:
                v = 1.0 if p.get("m_DefaultBool") else 0.0
            self.defaults[str(p.get("m_Name"))] = v

    def _obj(self, ref):
        if not isinstance(ref, dict):
            return None
        fid = ref.get("fileID")
        if not fid:
            return None
        return self.docs.get(int(fid), (None, None))[1]

    def _conds_ok(self, transition: dict, params: dict) -> bool:
        conds = transition.get("m_Conditions", []) or []
        if not conds:
            return False  # exit-time transitions only: do not follow (no loops)
        for c in conds:
            v = params.get(c.get("m_ConditionEvent"), 0.0)
            if not condition_holds(int(c.get("m_ConditionMode", 0)), float(v), float(c.get("m_EventTreshold", 0))):
                return False
        return True

    def _resolve_state(self, sm: dict, params: dict):
        """Target state when entering a state machine (entry transitions, otherwise default)."""
        for tref in sm.get("m_EntryTransitions", []) or []:
            tr = self._obj(tref)
            if tr and self._conds_ok(tr, params):
                return self._dest(tr, params)
        dst = self._obj(sm.get("m_DefaultState"))
        return dst

    def _dest(self, tr: dict, params: dict):
        st = self._obj(tr.get("m_DstState"))
        if st:
            return st
        sub = self._obj(tr.get("m_DstStateMachine"))
        if sub:
            return self._resolve_state(sub, params)
        return None

    def layer_state(self, layer: dict, params: dict) -> dict | None:
        path = self.layer_path(layer, params)
        return path[-1] if path else None

    def layer_path(self, layer: dict, params: dict, start: dict | None = None) -> list[dict]:
        """States the layer passes through until it settles (last = final state). Without start from the entry,
        with start from that state (a running animator: exit transitions then lead back to the entry)."""
        sm = self._obj(layer.get("m_StateMachine"))
        if not sm:
            return []
        any_trs = [self._obj(r) for r in sm.get("m_AnyStateTransitions", []) or []]
        state = start if start is not None else self._resolve_state(sm, params)
        path = [state] if state is not None else []
        for _ in range(16):
            nxt = None
            for tr in any_trs:
                if tr and self._conds_ok(tr, params):
                    cand = self._dest(tr, params)
                    if cand is not None and cand is not state:
                        nxt = cand
                        break
            if nxt is None and state is not None:
                for tref in state.get("m_Transitions", []) or []:
                    tr = self._obj(tref)
                    if tr and self._conds_ok(tr, params):
                        nxt = self._dest(tr, params)
                        if nxt is None and start is not None and tr.get("m_IsExit"):
                            nxt = self._resolve_state(sm, params)
                        break
            if nxt is None or nxt is state:
                break
            state = nxt
            path.append(state)
        return path

    def drivers(self, state: dict) -> list[dict]:
        """VRCAvatarParameterDriver entries of a state (MonoBehaviours with 'parameters')."""
        res = []
        for ref in state.get("m_StateMachineBehaviours", []) or []:
            b = self._obj(ref)
            if isinstance(b, dict) and isinstance(b.get("parameters"), list):
                res.extend(p for p in b["parameters"] if isinstance(p, dict))
        return res

    @staticmethod
    def apply_driver(params: dict, d: dict) -> None:
        """Set (0), Add (1) and Copy (3, with optional range conversion); Random (2) is skipped (not reproducible)."""
        name = d.get("name")
        if not name:
            return
        t = int(d.get("type", 0) or 0)
        v = float(d.get("value", 0) or 0)
        if t == 0:
            params[name] = v
        elif t == 1:
            params[name] = params.get(name, 0.0) + v
        elif t == 3 and d.get("source"):
            x = params.get(d["source"], 0.0)
            if int(d.get("convertRange", 0) or 0):
                s0, s1 = float(d.get("sourceMin", 0)), float(d.get("sourceMax", 0))
                d0, d1 = float(d.get("destMin", 0)), float(d.get("destMax", 0))
                x = d0 if s1 == s0 else d0 + (x - s0) / (s1 - s0) * (d1 - d0)
            params[name] = x

    def _motion_values(self, motion_ref, params: dict, speed: float, time_param: str | None) -> dict:
        guid = ref_guid(motion_ref)
        if guid:
            clip = self.clip_loader(guid)
            if clip is None:
                return {}
            if time_param is not None:
                return clip.sample(max(0.0, min(1.0, params.get(time_param, 0.0))))
            return clip.sample(None if speed >= 0 else 0.0)
        tree = self._obj(motion_ref)
        if not tree:
            return {}
        # motion time (normalized time of the state) applies to every clip in the tree
        children = tree.get("m_Childs", []) or []
        btype = int(tree.get("m_BlendType", 0))
        result: dict = {}
        if btype == 4:  # Direct
            for ch in children:
                w = params.get(ch.get("m_DirectBlendParameter"), 0.0)
                if w > 0.5:
                    result.update(self._motion_values(ch.get("m_Motion"), params, _child_speed(speed, ch), time_param))
            return result
        if btype == 0 and children:  # 1D: linear between the two neighbours
            v = params.get(tree.get("m_BlendParameter"), 0.0)
            kids = sorted(children, key=lambda ch: float(ch.get("m_Threshold", 0)))
            ths = [float(ch.get("m_Threshold", 0)) for ch in kids]
            if v <= ths[0]:
                return self._motion_values(kids[0].get("m_Motion"), params, _child_speed(speed, kids[0]), time_param)
            if v >= ths[-1]:
                return self._motion_values(kids[-1].get("m_Motion"), params, _child_speed(speed, kids[-1]), time_param)
            for i in range(len(kids) - 1):
                if ths[i] <= v <= ths[i + 1]:
                    w = 0.0 if ths[i + 1] == ths[i] else (v - ths[i]) / (ths[i + 1] - ths[i])
                    a = self._motion_values(kids[i].get("m_Motion"), params, _child_speed(speed, kids[i]), time_param)
                    b = self._motion_values(kids[i + 1].get("m_Motion"), params, _child_speed(speed, kids[i + 1]), time_param)
                    return blend(a, b, w)
        if children:  # 2D etc.: first child
            return self._motion_values(children[0].get("m_Motion"), params, _child_speed(speed, children[0]), time_param)
        return result

    def settle(self, overrides: dict | None = None, rounds: int = 8, changed=None) -> dict:
        """Parameter values after the parameter drivers of all passed states have run (until nothing changes)."""
        return self._settle(overrides, rounds, changed)[0]

    def _settle(self, overrides: dict | None, rounds: int = 8, changed=None) -> tuple[dict, list | None]:
        """(params, final state per layer or None = from the entry with these params).
        Loading runs from the entry and may pass states whose drivers switch menu parameters off (Split: the shirt
        layer passes "shirt on" with Shirt=0 and its driver sets Hoodie=0). VRChat then restores the saved menu
        values, so the given values are set again and the running layers continue from their states.
        changed: parameters the user switched afterwards, in this order (one by one, like clicks in the menu), so
        switching the shirt on turns the hoodie off instead of the restored hoodie winning."""
        want = dict(overrides or {})
        changed = [k for k in dict.fromkeys(changed or ()) if k in want]
        params = dict(self.defaults)
        params.update(VRC_BUILTIN)
        params.update(want)
        for _ in range(rounds):
            before = dict(params)
            for layer in self.layers:
                for state in self.layer_path(layer, params):
                    for d in self.drivers(state):
                        self.apply_driver(params, d)
            if params == before:
                break
        if all(params.get(k) == v for k, v in want.items()):
            return params, None
        states = [self.layer_state(layer, params) for layer in self.layers]
        steps = [{k: v for k, v in want.items() if k not in changed}] + [{k: want[k]} for k in changed]
        for step in steps:
            params.update(step)
            for _ in range(rounds):
                before = (dict(params), [id(s) for s in states])
                for i, layer in enumerate(self.layers):
                    path = self.layer_path(layer, params, start=states[i]) if states[i] is not None else []
                    for state in path[1:]:
                        for d in self.drivers(state):
                            self.apply_driver(params, d)
                    if path:
                        states[i] = path[-1]
                if (params, [id(s) for s in states]) == before:
                    break
        return params, states

    def evaluate(self, overrides: dict | None = None, changed=None) -> dict[tuple[str, str], float]:
        params, states = self._settle(overrides, changed=changed)
        values: dict[tuple[str, str], float] = {}
        for i, layer in enumerate(self.layers):
            state = states[i] if states is not None else self.layer_state(layer, params)
            if not state:
                continue
            tp = state.get("m_TimeParameter") if state.get("m_TimeParameterActive") else None
            values.update(self._motion_values(state.get("m_Motion"), params, float(state.get("m_Speed", 1)), tp))
        return values


def _child_speed(speed: float, child: dict) -> float:
    """Speed of a blend tree child: the state's speed times the child's time scale. Toggle optimizers (A3C) put the
    same clip in twice, played backwards (time scale -1: stays at the first key = off) and forwards (on)."""
    try:
        return speed * float(child.get("m_TimeScale", 1) or 1)
    except (TypeError, ValueError):
        return speed


def vrc_clamp(value_type: int, v: float) -> float:
    """VRChat's ranges for expression parameters: Int (0) 0..255, Float (1) -1..1, Bool (2) 0/1."""
    if value_type == 0:
        return float(max(0, min(255, int(v))))
    if value_type == 1:
        return max(-1.0, min(1.0, v))
    return 1.0 if v else 0.0


def expression_defaults(docs: dict[int, tuple[int, dict]]) -> dict[str, float]:
    """Default values from VRCExpressionParameters (MonoBehaviour with 'parameters')."""
    for _, doc in docs.values():
        if isinstance(doc, dict) and isinstance(doc.get("parameters"), list):
            return {p["name"]: vrc_clamp(int(p.get("valueType", 1) or 0), float(p.get("defaultValue", 0) or 0))
                    for p in doc["parameters"] if p.get("name")}
    return {}


# ---------------------------------------------------------------- prefab overrides

_MAT_SLOT = re.compile(r"^m_Materials\.Array\.data\[(\d+)\]$")
_SHAPE = re.compile(r"^m_BlendShapeWeights\.Array\.data\[(\d+)\]$")


@dataclass
class RendererOverrides:
    materials: dict[int, str] = field(default_factory=dict)  # slot -> material guid
    blendshapes: dict[int, float] = field(default_factory=dict)  # index -> value


def prefab_renderer_overrides(docs: dict[int, tuple[int, dict]], source_guid: str) -> dict[int, RendererOverrides]:
    """Overrides of a prefab instance (model with source_guid), grouped by target fileID."""
    res: dict[int, RendererOverrides] = {}
    for cls, doc in docs.values():
        if cls != 1001:
            continue
        mod = doc.get("m_Modification", {}) or {}
        src = ref_guid(doc.get("m_SourcePrefab"))
        if src != source_guid:
            continue
        for m in mod.get("m_Modifications", []) or []:
            tgt = int((m.get("target") or {}).get("fileID", 0))
            path = str(m.get("propertyPath", ""))
            mm = _MAT_SLOT.match(path)
            sm = _SHAPE.match(path)
            if mm:
                res.setdefault(tgt, RendererOverrides()).materials[int(mm.group(1))] = ref_guid(m.get("objectReference"))
            elif sm:
                res.setdefault(tgt, RendererOverrides()).blendshapes[int(sm.group(1))] = float(m.get("value") or 0)
    return res


# ---------------------------------------------------------------- hue

def hue_shift_amount(floats: dict[str, float], anim: dict[str, float]) -> float:
    """Poiyomi hue shift of the main texture (0..1 = one turn), 0 when off."""
    def val(name):
        for k, v in anim.items():
            if k == name or k.startswith(name + "_"):
                return v
        for k, v in floats.items():
            if k == name or k.startswith(name + "_"):
                return v
        return 0.0

    if val("_MainHueShiftToggle") < 0.5:
        return 0.0
    return val("_MainHueShift") % 1.0
