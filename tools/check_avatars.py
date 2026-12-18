"""Checks the in-game menu of converted avatars without the game (task 028): does every entry have its targets in the file
(meshes, slots, shapes, bones, materials, decals …) and does it change anything? With --projects also: which entries of
the avatar's VRChat menu are missing in the file.

  python3 tools/check_avatars.py out/test -o out/check [--projects <folder with Unity projects> …]
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import struct
import sys

from vrm_patch import _TILE_SUFFIX

MAX_CONTROLS = 256  # ExpressionData.MaxControls: the game ignores entries after that
LAYERS = ("rgbmasks", "matcaps", "glitter", "post")
PAINT = ("colors", "decals", "emissions") + LAYERS
VARIANT_HOLDER = "AvatarSkinsVariants"


def base_slot(slot: str) -> str:
    """Slot name without the suffix of a split-off UV tile (ExpressionData.BaseSlot)."""
    return _TILE_SUFFIX.sub("", slot)


def read_json(path: str) -> dict:
    """Only the JSON part of a glb/vrm (the files are large)."""
    with open(path, "rb") as f:
        magic, _, _ = struct.unpack("<4sII", f.read(12))
        size, kind = struct.unpack("<I4s", f.read(8))
        if magic != b"glTF" or kind != b"JSON":
            raise ValueError("not a glb 2 file")
        return json.loads(f.read(size))


class Model:
    """What the mod finds in the file (AvatarLibrary.Build, AvatarDriver.SetupExpressions)."""

    def __init__(self, js: dict):
        self.js = js
        self.nodes = {n.get("name", "") for n in js.get("nodes", [])}
        self.meshes: dict[str, dict] = {}
        self.variants: dict[tuple, set] = {}
        mats, acc = js.get("materials", []), js.get("accessors", [])
        for m in mats:
            v = (m.get("extras") or {}).get("avatarSkinsVariant")
            if v:
                self.variants.setdefault((v.get("mesh"), v.get("slot")), set()).add(v.get("name"))
        for n in js.get("nodes", []):
            if "mesh" not in n or n.get("name") == VARIANT_HOLDER:
                continue
            mesh = js["meshes"][n["mesh"]]
            e = self.meshes.setdefault(n.get("name", ""), {"slots": {}, "shapes": {}})
            names = (mesh.get("extras") or {}).get("targetNames", [])
            for p in mesh.get("primitives", []):
                m = mats[p["material"]] if "material" in p else {}
                slot = (m.get("extras") or {}).get("avatarSkinsSlot")
                if slot is not None:
                    e["slots"].setdefault(slot, []).append(m)
                for i, name in enumerate(names):
                    t = p.get("targets", [])
                    a = acc[t[i]["POSITION"]] if i < len(t) and "POSITION" in t[i] else {}
                    size = max([abs(x) for x in a.get("min", [0]) + a.get("max", [0])], default=0)
                    e["shapes"][name] = max(e["shapes"].get(name, 0), size)
        ex = ((js.get("extras") or {}).get("avatarSkins") or {}).get("expressions") or {}
        self.all_controls = ex.get("controls", [])
        self.base = flat(ex.get("base") or {})

    def materials(self, mesh: str, slot: str) -> list[dict]:
        """Materials a colour effect of this slot reaches: its tile copies and swapped-in materials too."""
        slots = self.meshes.get(mesh, {}).get("slots", {})
        own = [m for s, ms in slots.items() if base_slot(s) == base_slot(slot) for m in ms]
        var = [m for m in self.js.get("materials", [])
               if ((m.get("extras") or {}).get("avatarSkinsVariant") or {}).get("mesh") == mesh
               and m["extras"]["avatarSkinsVariant"].get("slot") == base_slot(slot)]
        return own + var


def loadable(c: dict) -> str | None:
    """Reason why the game would drop this entry when loading, else None (ExpressionData.FromJson)."""
    effs = c.get("effects") or []
    if not c.get("param"):
        return "ohne Parameter"
    if len(effs) < 2:
        return "weniger als zwei Werte"
    if c.get("kind") == "radial":
        v = c.get("values") or []
        if len(v) != len(effs) or sorted(v) != v:
            return "Stützwerte passen nicht"
    elif len(c.get("options") or []) != len(effs):
        return "Optionen und Effekte passen nicht"
    return None


def flat(effect: dict) -> dict:
    """Effect as {key: value}; keys are tuples (kind, mesh, slot, number, field …)."""
    res = {}
    for k in ("meshes", "bones"):
        for name, v in (effect.get(k) or {}).items():
            res[(k, name)] = v
    for k in ("slots", "materials", "shapes"):
        for mesh, d in (effect.get(k) or {}).items():
            for name, v in d.items():
                res[(k, mesh, name)] = v
    for mesh, d in (effect.get("colors") or {}).items():
        for slot, fields in d.items():
            for f, v in fields.items():
                res[("colors", mesh, slot, f)] = v
    for k in PAINT[1:]:
        for mesh, d in (effect.get(k) or {}).items():
            for slot, nums in d.items():
                for num, fields in nums.items():
                    for f, v in fields.items():
                        res[(k, mesh, slot, int(num), f)] = v
    return res


def default_effect(c: dict) -> dict:
    effs = [flat(e) for e in c["effects"]]
    if c.get("kind") != "radial":
        return effs[max(0, min(c.get("default", 0), len(effs) - 1))]
    pos = c.get("default", 0) / 100  # nearest sample is enough here
    return effs[min(range(len(effs)), key=lambda i: abs(c["values"][i] - pos))]


def missing(model: Model, key: tuple, value, base) -> str | None:
    """Why this effect reaches nothing in the file, else None. base = material names that need no variant."""
    kind = key[0]
    if kind == "bones":
        return None if key[1] in model.nodes else f"Knochen „{key[1]}“ fehlt"
    mesh = model.meshes.get(key[1])
    if mesh is None:
        return f"Mesh „{key[1]}“ fehlt"
    if kind == "meshes":
        return None
    if kind == "shapes":
        if key[2] not in mesh["shapes"]:
            return f"Form „{key[1]}/{key[2]}“ fehlt"
        return None if mesh["shapes"][key[2]] > 1e-7 else f"Form „{key[1]}/{key[2]}“ bewegt nichts"
    if kind == "slots":
        if key[2] in mesh["slots"]:
            return None
        if base_slot(key[2]) != key[2] and any(base_slot(s) == base_slot(key[2]) for s in mesh["slots"]):
            return f"UV-Kachel „{key[1]}/{key[2]}“ hat keine Flächen"
        return f"Material-Slot „{key[1]}/{key[2]}“ fehlt"
    mats = model.materials(key[1], key[2])
    if not mats:
        return f"Material-Slot „{key[1]}/{key[2]}“ fehlt"
    if kind == "materials":
        if value in base or value in model.variants.get((key[1], base_slot(key[2])), ()):
            return None
        return f"Tauschmaterial „{value}“ für {key[1]}/{key[2]} fehlt"
    if kind == "colors":
        return None
    extras = [m.get("extras") or {} for m in mats]
    toon = [e.get("avatarSkinsToon") or {} for e in extras]
    where = f"{key[1]}/{key[2]}"
    if kind == "decals":
        ok = any(d.get("index") == key[3] for e in extras for d in (e.get("avatarSkinsDecals") or {}).get("decals", []))
        return None if ok else f"Decal {key[3]} auf {where} fehlt"
    if kind == "emissions":
        return None if any(d.get("index") == key[3] for t in toon for d in t.get("emission", [])) else f"Emission {key[3]} auf {where} fehlt"
    if kind == "matcaps":
        return None if any(d.get("index") == key[3] for t in toon for d in t.get("matcap", [])) else f"Matcap {key[3]} auf {where} fehlt"
    part = {"glitter": "glitter", "rgbmasks": "rgbMask", "post": "post"}[kind]
    return None if any(t.get(part) for t in toon) else f"{part} auf {where} fehlt"


def check(js: dict, max_controls: int = MAX_CONTROLS) -> dict:
    """{"controls": n, "findings": [{"level", "entry", "param", "text"}]}; levels: fehler (does nothing or is lost),
    teilweise (some targets missing), hinweis (changes only something hidden at default)."""
    model = Model(js)
    found = []

    def add(level, c, text):
        path = " / ".join(x for x in (c.get("path"), c.get("name")) if x)
        found.append({"level": level, "entry": path, "param": c.get("param", ""), "text": text})

    good = []
    for c in model.all_controls:
        why = loadable(c)
        if why:
            add("fehler", c, "Das Spiel lädt den Eintrag nicht: " + why)
        elif len(good) >= max_controls:
            add("fehler", c, f"Über der Grenze von {max_controls} Einträgen, fehlt im Spiel")
        else:
            good.append(c)
    seen: dict[str, str] = {}
    default: dict = dict(model.base)
    for c in good:
        if c["param"] in seen:
            add("fehler", c, f"Gleicher Parameter wie „{seen[c['param']]}“")
        seen.setdefault(c["param"], c.get("name", ""))
        default.update(default_effect(c))

    def visible(state: dict, key: tuple) -> bool:
        if key[0] == "bones":
            return True
        if not state.get(("meshes", key[1]), True):
            return False
        if key[0] in ("meshes", "shapes"):
            return True
        slots = [s for s in model.meshes[key[1]]["slots"] if s == key[2] or (key[0] != "slots" and base_slot(s) == base_slot(key[2]))]
        return any(state.get(("slots", key[1], s), True) for s in slots)

    for c in good:
        effs = [flat(e) for e in c["effects"]]
        keys = {k for e in effs for k in e}
        changing = {k for k in keys if len({json.dumps(e.get(k, default.get(k)), sort_keys=True) for e in effs}) > 1}
        if not changing:
            add("fehler", c, "Alle Werte machen dasselbe")
            continue
        own = default_effect(c)
        problems, works = set(), set()
        for k in changing:
            base = {own.get(k)} if k[0] == "materials" else ()
            why = {missing(model, k, e[k], base) for e in effs if k in e} - {None}
            problems |= why
            if not why:
                works.add(k)
        if not works:
            add("fehler", c, "Ohne Wirkung: " + _some(problems))
            continue
        if problems:
            add("teilweise", c, _some(problems))
        if not any(visible({**default, **e}, k) for e in effs for k in works):
            add("hinweis", c, "Ändert nur Teile, die im Standard ausgeblendet sind")
    return {"controls": len(good), "total": len(model.all_controls), "findings": found}


def _some(texts, n=3) -> str:
    t = sorted(texts)
    return "; ".join(t[:n]) + (f" und {len(t) - n} weitere" if len(t) > n else "")


def compare_menu(menu: list[dict], params: dict, js: dict) -> dict:
    """Entries of the VRChat menu that the file does not offer: {"menu": number of parameters, "missing": [(label, reason)]}."""
    import expressions  # noqa: PLC0415
    ctrls, skipped = expressions.controls(menu, params)
    have = {c.get("param") for c in Model(js).all_controls}
    gone = [(" / ".join(x for x in (c["path"], c["name"]) if x), "keine Wirkung gefunden") for c in ctrls if c["param"] not in have]
    return {"menu": len(ctrls) + len(skipped), "missing": gone + [(s, "Art nicht unterstützt") for s in skipped]}


def project_menu(project: str) -> tuple[list[dict], dict]:
    from project_config import avatar_options, build_config  # noqa: PLC0415
    cfg = build_config(project)
    opts = avatar_options(cfg)
    return opts["menu"], {p["name"]: p.get("default", 0.0) for p in opts["params"]}


def report(results: dict) -> str:
    n = {lv: sum(f["level"] == lv for r in results.values() for f in r.get("findings", [])) for lv in ("fehler", "teilweise", "hinweis")}
    out = ["# Datenprüfung der Avatar-Menüs", "",
           f"{len(results)} Avatare, {sum(r.get('controls', 0) for r in results.values())} Einträge. "
           f"Ohne Wirkung: {n['fehler']}, teilweise: {n['teilweise']}, nur Hinweis: {n['hinweis']}.", ""]
    none = [a for a, r in results.items() if not r.get("total") and "error" not in r]
    if none:
        out += ["Ohne Menü: " + ", ".join(none), ""]
    for name, r in results.items():
        if "error" in r:
            out += [f"## {name}", "", f"- Nicht lesbar: {r['error']}", ""]
            continue
        cmp_ = r.get("compare")
        if not r["findings"] and not (cmp_ and (cmp_.get("missing") or cmp_.get("error"))):
            continue
        out += [f"## {name} ({r['controls']} Einträge)", ""]
        out += [f"- **{f['level']}** {f['entry']}: {f['text']}" for f in r["findings"]]
        if cmp_ and cmp_.get("error"):
            out.append(f"- Vergleich mit dem Projekt nicht möglich: {cmp_['error']}")
        elif cmp_:
            out += [f"- **fehlt gegenüber VRChat** {label}: {why}" for label, why in cmp_["missing"]]
        out.append("")
    return "\n".join(out)


def main(argv) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("avatars", nargs="+", help="VRM files or folders")
    ap.add_argument("-o", "--out", default="out/check")
    ap.add_argument("--projects", nargs="*", default=[], help="folders with the Unity projects (read only)")
    a = ap.parse_args(argv[1:])
    files = []
    for p in a.avatars:
        files += sorted(glob.glob(os.path.join(glob.escape(p), "*.vrm"))) if os.path.isdir(p) else [p]
    projects = {}
    if a.projects:
        from convert import safe_name  # noqa: PLC0415
        from projects import is_unity_project  # noqa: PLC0415
        for d in a.projects:
            for q in [d] + sorted(glob.glob(os.path.join(glob.escape(d), "*"))):
                if is_unity_project(q):
                    projects[safe_name(os.path.basename(q.rstrip("/"))).replace(" ", "_")] = q
    results = {}
    for f in files:
        name = os.path.splitext(os.path.basename(f))[0]
        try:
            js = read_json(f)
            results[name] = check(js)
        except (OSError, ValueError, KeyError, IndexError) as e:
            results[name] = {"error": str(e), "controls": 0}
            continue
        proj = projects.get(name.removeprefix("test_"))
        if proj:
            try:
                results[name]["compare"] = compare_menu(*project_menu(proj), js)
            except (Exception, SystemExit) as e:  # one broken project must not stop the run
                results[name]["compare"] = {"error": f"{type(e).__name__}: {e}"}
    os.makedirs(a.out, exist_ok=True)
    with open(os.path.join(a.out, "daten.json"), "w", encoding="utf-8") as f:
        json.dump(results, f, ensure_ascii=False, indent=1)
    text = report(results)
    with open(os.path.join(a.out, "daten.md"), "w", encoding="utf-8") as f:
        f.write(text)
    print(text.split("\n")[2])
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
