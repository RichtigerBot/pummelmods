"""Expressions for the in-game menu (task 003): which menu entries exist and what each value changes.

The converter evaluates the avatar once with the baseline parameters and once per menu entry and value with only
that parameter changed (SpecBuilder.build). The difference to the baseline is stored as an effect table; the mod
only sets states and does not evaluate animators itself. Interactions between entries are approximated: the mod
applies the entries in menu order, later ones win.
"""
from __future__ import annotations

# what the mod can switch in stage 1
SUPPORTED = ("meshes", "slots", "material", "shapes", "tiles", "bones", "color", "decal", "emission", "rgbmask", "matcap", "glitter",
             "post")
BONE_EPS = 1e-3  # local scale
# a radial (slider, parameter 0–1) is evaluated at these values; the mod interpolates in between
RADIAL_SAMPLES = (0.0, 0.25, 0.5, 0.75, 1.0)
SHAPE_EPS = 0.5  # blendshape weights 0–100


def _split(label: str) -> tuple[str, str]:
    path, _, name = label.rpartition(" / ")
    return path, name or label


def controls(menu: list[dict], params: dict[str, float]) -> tuple[list[dict], list[str]]:
    """Group menu entries by parameter: one toggle per single entry, one choice per parameter with several entries.
    A radial becomes a slider ("radial", default in percent). Returns (controls, skipped labels); buttons are left out."""
    by_param: dict[str, list[dict]] = {}
    radials: dict[str, dict] = {}
    order: list[str] = []  # menu order: later entries win in the mod
    skipped = []
    for m in menu:
        p = m["param"]
        if m["kind"] == "radial" and p not in by_param:
            if p not in radials:
                path, name = _split(m["label"])
                base = min(1.0, max(0.0, float(params.get(p, 0.0))))
                radials[p] = {"name": name, "path": path, "param": p, "kind": "radial", "values": list(RADIAL_SAMPLES),
                              "options": [], "default": int(round(base * 100)), "icon": m.get("icon")}
                order.append(p)
            continue
        if m["kind"] != "toggle" or p in radials:
            skipped.append(f'{m["label"]} ({m["kind"]})')
            continue
        if p not in by_param:
            order.append(p)
        by_param.setdefault(p, []).append(m)
    res = []
    for param in order:
        if param in radials:
            res.append(radials[param])
            continue
        entries = by_param[param]
        base = float(params.get(param, 0.0))
        values = []
        for e in entries:
            if e["value"] not in [v for _, v in values]:
                values.append((e["label"], float(e["value"])))
        icon_of = {}
        for e in entries:
            icon_of.setdefault(float(e["value"]), e.get("icon"))
        if len(values) == 1:
            label, on = values[0]
            off = 0.0 if on != 0 else 1.0
            path, name = _split(label)
            res.append({"name": name, "path": path, "param": param, "kind": "toggle",
                        "values": [off, on], "options": ["off", "on"], "default": 1 if base == on else 0,
                        "icon": icon_of.get(on)})
            continue
        paths = {_split(l)[0] for l, _ in values}
        path = paths.pop() if len(paths) == 1 else ""
        if base not in [v for _, v in values]:
            values.insert(0, ("–", base))
        name = path.rpartition(" / ")[2] if path else param
        res.append({"name": name, "path": path.rpartition(" / ")[0] if path else "", "param": param, "kind": "choice",
                    "values": [v for _, v in values], "options": [_split(l)[1] for l, _ in values],
                    "default": [v for _, v in values].index(base),
                    "menu_path": path, "option_icons": [icon_of.get(v) for _, v in values]})
    # two choices in the same submenu with the same name (FERN: "Upper" for tops and jackets): name them by parameter
    seen: dict = {}
    for c in res:
        seen.setdefault((c["path"], c["name"]), []).append(c)
    for group in seen.values():
        if len(group) > 1:
            for c in group:
                if c["kind"] == "choice":
                    c["name"] = c["param"]
    return res, skipped


def _flat(state: dict) -> dict:
    """viewer_state → flat {(kind, mesh, key): value} of what the mod can switch, plus what it cannot (tiles, colour)."""
    flat = {}
    removed = set(state.get("remove", []))
    for mesh, m in state.get("meshes", {}).items():
        flat[("meshes", mesh, "")] = mesh not in removed
        for slot, s in m.get("slots", {}).items():
            flat[("slots", mesh, slot)] = not s["hidden"]
            flat[("tiles", mesh, slot)] = (s.get("uv", 0), tuple(map(tuple, s.get("tiles", []))))
            if s.get("material"):
                flat[("material", mesh, slot)] = s["material"]
            flat[("color", mesh, slot)] = (round(s.get("hue", 0.0) % 1.0, 3), tuple(round(c, 3) for c in s.get("color", [1, 1, 1])[:3]),
                                           tuple(round(c, 3) for c in s.get("adjust", [1.0, 0.0, 0.0])),
                                           round(s.get("alpha_mod", 0.0), 3))
            for i, (a, c, h) in s.get("decals", {}).items():
                flat[("decal", mesh, f"{slot}#{i}")] = (round(a, 3), tuple(round(x, 3) for x in c), round(h % 1.0, 3))
            for i, (c, st, h) in s.get("emissions", {}).items():
                flat[("emission", mesh, f"{slot}#{i}")] = (tuple(round(x, 3) for x in c), round(st, 3), round(h % 1.0, 3))
            for i, c in s.get("rgbmasks", {}).items():
                flat[("rgbmask", mesh, f"{slot}#{i}")] = (tuple(round(x, 3) for x in c),)
            for i, (c, mix, *more) in s.get("matcaps", {}).items():
                flat[("matcap", mesh, f"{slot}#{i}")] = (tuple(round(x, 3) for x in c), tuple(round(x, 3) for x in mix),
                                                              round((more or [0.0])[0] % 1.0, 3), round(more[1] if len(more) > 1 else 1.0, 3))
            if "glitter" in s:
                flat[("glitter", mesh, f"{slot}#0")] = (round(s["glitter"], 3),)
            if "post" in s:
                h, sat, b = s["post"]
                flat[("post", mesh, f"{slot}#0")] = (round(h % 1.0, 3), round(sat, 3), round(b, 3))
        for k, v in m.get("shapesByName", {}).items():
            flat[("shapes", mesh, k)] = float(v)
        for k, v in m.get("shapesByIndex", {}).items():
            flat[("shapes", mesh, "#" + str(k))] = float(v)
    for k, v in state.get("bones", {}).items():
        flat[("bones", "", k)] = float(v)
    return flat


# fields of the colour/decal/emission tuples in _flat and their value when the slot has none in a state
# (glitter and post processing have one per slot, number 0)
FIELDS = {"color": ("hue", "tint", "adjust", "alphaMod"), "decal": ("alpha", "color", "hue"), "emission": ("color", "strength", "hue"),
          "rgbmask": ("color",), "matcap": ("color", "mix", "hue", "intensity"), "glitter": ("brightness",), "post": ("hue", "saturation", "brightness")}
DEFAULTS = {"color": (0.0, (1.0, 1.0, 1.0), (1.0, 0.0, 0.0), 0.0), "decal": (0.0, (1.0, 1.0, 1.0, 1.0), 0.0),
            "emission": ((1.0, 1.0, 1.0), 0.0, 0.0), "rgbmask": ((1.0, 1.0, 1.0, 0.0),), "matcap": ((1.0, 1.0, 1.0, 1.0), (0.0, 0.0, 0.0, 0.0), 0.0, 1.0),
            "glitter": (0.0,), "post": (0.0, 1.0, 1.0)}
# key of each kind in the effects (JSON)
EFFECT_KEY = {"color": "colors", "decal": "decals", "emission": "emissions", "rgbmask": "rgbmasks", "matcap": "matcaps",
              "glitter": "glitter", "post": "post"}


def _changed_fields(kind: str, values: list) -> set[str]:
    """Names of the fields that differ between the values (missing = DEFAULTS); adjust split into its parts."""
    rows = []
    for v in values:
        d = dict(zip(FIELDS[kind], v if v else DEFAULTS[kind]))
        if kind == "color":
            d.update(zip(("gamma", "saturation", "brightness"), d.pop("adjust")))
        rows.append(d)
    return {f for f in rows[0] if any(r[f] != rows[0][f] for r in rows[1:])}


def _differs(kind: str, a, b) -> bool:
    if kind == "shapes":
        return abs((a or 0.0) - (b or 0.0)) > SHAPE_EPS
    if kind == "bones":  # not animated = rest scale 1
        return abs((1.0 if a is None else a) - (1.0 if b is None else b)) > BONE_EPS
    return a != b


def effects(states: list[dict]) -> tuple[list[dict], list[str]]:
    """Per value of one control: the assignments of everything any value changes compared to the others.
    Returns (one effect per value, unsupported kinds that also change)."""
    flats = [_flat(s) for s in states]
    keys = set().union(*flats)
    touched = sorted(k for k in keys if any(_differs(k[0], f.get(k), flats[0].get(k)) for f in flats[1:]))
    unsupported = sorted({k[0] for k in touched if k[0] not in SUPPORTED})
    changed = {k: _changed_fields(k[0], [f.get(k) for f in flats]) for k in touched if k[0] in FIELDS}
    res = []
    for f in flats:
        eff: dict = {}
        for kind, mesh, key in touched:
            if kind not in SUPPORTED:
                continue
            v = f.get((kind, mesh, key))
            if kind == "meshes":
                eff.setdefault("meshes", {})[mesh] = bool(v)
            elif kind == "slots":
                eff.setdefault("slots", {}).setdefault(mesh, {})[key] = bool(v)
            elif kind == "material":  # the FX swaps the slot's material (name of the Unity material)
                eff.setdefault("materials", {}).setdefault(mesh, {})[key] = v or ""
            elif kind == "tiles":  # discarded UV tiles of a slot: uv channel and [row, column] pairs
                uv, tiles = v if v else (0, ())
                eff.setdefault("tiles", {}).setdefault(mesh, {})[key] = {"uv": uv, "tiles": [list(t) for t in tiles]}
            elif kind in FIELDS:  # colour, decal, emission …: only the fields this control changes (later ones win per field)
                vals = dict(zip(FIELDS[kind], v if v else DEFAULTS[kind]))
                if kind == "color":  # adjust is (gamma, saturation, brightness): separate sliders change parts of it
                    vals.update(zip(("gamma", "saturation", "brightness"), vals.pop("adjust")))
                out = {f: (list(x) if isinstance(x, tuple) else x) for f, x in vals.items() if f in changed[(kind, mesh, key)]}
                if kind == "color":
                    eff.setdefault("colors", {}).setdefault(mesh, {})[key] = out
                else:
                    slot, _, i = key.rpartition("#")
                    eff.setdefault(EFFECT_KEY[kind], {}).setdefault(mesh, {}).setdefault(slot, {})[i] = out
            elif kind == "bones":  # local scale of a transform by name (0 hides what it carries)
                eff.setdefault("bones", {})[key] = round(1.0 if v is None else v, 4)
            else:
                eff.setdefault("shapes", {}).setdefault(mesh, {})[key] = round(v or 0.0, 2)
        res.append(eff)
    return res, unsupported


def tile_slot(slot: str, tile) -> str:
    """Name of the material slot that the export splits off for one switchable UV tile [row, column]."""
    return f"{slot}#t{int(tile[0])}_{int(tile[1])}"


def tiles_to_slots(effs: list[dict], split: dict) -> None:
    """Switchable UV tiles become slots of their own (the export moves their faces to a copy of the material), so
    the mod only switches submeshes. Fills split {mesh: {slot: {"uv": n, "tiles": [...]}}}."""
    union: dict = {}
    for eff in effs:
        for mesh, slots in eff.get("tiles", {}).items():
            for slot, t in slots.items():
                u = union.setdefault((mesh, slot), {"uv": t["uv"], "tiles": []})
                u["tiles"] += [list(x) for x in t["tiles"] if list(x) not in u["tiles"]]
    for (mesh, slot), u in union.items():
        s = split.setdefault(mesh, {}).setdefault(slot, {"uv": u["uv"], "tiles": []})
        s["tiles"] += [t for t in u["tiles"] if t not in s["tiles"]]
    for eff in effs:
        tiles = eff.pop("tiles", {})
        for (mesh, slot), u in union.items():
            hidden = tiles.get(mesh, {}).get(slot, {}).get("tiles", [])
            for t in u["tiles"]:
                eff.setdefault("slots", {}).setdefault(mesh, {})[tile_slot(slot, t)] = list(t) not in [list(h) for h in hidden]


def attach_icons(ctrls: list[dict], menu_icons: dict) -> dict:
    """Icons (texture paths) for the game menu: a choice gets the icon of its own submenu, and every submenu on the
    way to a control keeps its icon. Returns {submenu path: icon} for the paths the controls use."""
    used = {}
    for c in ctrls:
        mp = c.pop("menu_path", None)
        if c["kind"] == "choice":
            c["icon"] = menu_icons.get(mp) if mp else None
        parts = [p for p in c["path"].split(" / ") if p] if c["path"] else []
        for i in range(1, len(parts) + 1):
            key = " / ".join(parts[:i])
            if menu_icons.get(key):
                used[key] = menu_icons[key]
    return used


def _entries(eff: dict):
    """(kind, mesh, key) → value of one effect; meshes and bones have no inner level."""
    for kind, d in eff.items():
        for mesh, v in d.items():
            if isinstance(v, dict) and kind not in ("meshes", "bones"):
                for key, x in v.items():
                    yield (kind, mesh, key), x
            else:
                yield (kind, mesh, ""), v


def _remove(eff: dict, k) -> None:
    kind, mesh, key = k
    if kind in ("meshes", "bones") or not isinstance(eff.get(kind, {}).get(mesh), dict):
        eff.get(kind, {}).pop(mesh, None)
    else:
        eff[kind][mesh].pop(key, None)
        if not eff[kind][mesh]:
            del eff[kind][mesh]
    if kind in eff and not eff[kind]:
        del eff[kind]


def _merge(into: dict, new: dict) -> None:
    for k, v in new.items():
        if isinstance(v, dict):
            _merge(into.setdefault(k, {}), v)
        else:
            into[k] = v


def drop_shared_defaults(ctrls: list[dict]) -> dict:
    """The mod resolves all entries from the base state, later entries win. A toggle or choice that also changes
    what another entry switches must not set it in its default value, else it always wins (Split: "Shirt" off
    showed the hoodie, so the "Hoodie" entry had no effect). Its other values keep it where they differ.
    Returns the dropped defaults as one effect: the state below all entries (task 028: without it nothing set a
    blendshape or decal back when the entry was switched off again)."""
    dropped: dict = {}
    owners: dict = {}
    for n, c in enumerate(ctrls):
        for eff in c["effects"]:
            for k, _ in _entries(eff):
                owners.setdefault(k, set()).add(n)
    for c in ctrls:
        if c["kind"] not in ("toggle", "choice"):
            continue
        effs, d = c["effects"], c["default"]
        base = dict(_entries(effs[d]))
        for k, v in base.items():
            if len(owners.get(k, ())) < 2:
                continue
            kind, mesh, key = k
            _merge(dropped, {kind: {mesh: {key: v} if key else v}})
            for i, eff in enumerate(effs):
                if i == d or dict(_entries(eff)).get(k) == v:
                    _remove(eff, k)
    return dropped


def table(menu: list[dict], params: dict[str, float], evaluate, log=print, menu_icons: dict | None = None) -> dict:
    """evaluate(overrides) → viewer_state of the avatar with these parameter values on top of the baseline.
    Leaves out controls without any switchable effect."""
    ctrls, skipped = controls(menu, params)
    out, split = [], {}
    for c in ctrls:
        states = [evaluate({c["param"]: v}) for v in c["values"]]
        effs, unsupported = effects(states)
        tiles_to_slots(effs, split)
        if unsupported:
            c["partial"] = unsupported
            log(f'Expression "{c["name"]}": not switchable in game yet: {", ".join(unsupported)}')
        if not any(effs):
            skipped.append(f'{c["name"]} (no effect)')
            continue
        c["effects"] = effs
        out.append(c)
    base = drop_shared_defaults(out)
    if skipped:
        log("Expressions not in the game menu: " + ", ".join(skipped))
    icons = attach_icons(out, menu_icons or {})
    return {"controls": out, "split": split, "icons": icons, "base": base}
