"""Blender script: convert an FBX into a glb following the build spec (avatar_spec.py).

Usage (convert.py does this; native or under Wine with paths as Z:/…):
  blender -b --factory-startup --python blender_export.py -- spec.json out.glb|- [max_tex] [decimate] [preview.png|-] [viewer]

Mode "viewer": model for the live 3D preview. Keeps shape keys, all faces and the original textures (no hue shift,
no colour tint); every material gets the extra "avatarSkinsSlot" (material name in the spec), so the viewer can apply
toggles itself.
"""
import colorsys  # noqa: F401  (fallback without numpy)
import json
import math
import os
import re
import sys

import bmesh
import bpy

try:
    import numpy as np
except ImportError:  # pragma: no cover
    np = None

# Below the mod's default [Sync] MaxTriangles (300000): heavier avatars are not shown to the other players.
MAX_TRIANGLES = 280_000
MIN_RATIO = 0.2     # no mesh is reduced below a fifth of its triangles
SMALL_MESH = 2_000  # small meshes (eyes, teeth, buttons) are never reduced


def triangle_budget(counts: dict, target: int, min_ratio: float = MIN_RATIO, small: int = SMALL_MESH,
                    fixed: dict | None = None) -> dict:
    """Decimate ratio per mesh so the total stays at or below target. The largest meshes are reduced first (all down
    to a common cap), none below min_ratio, small ones never. fixed: triangles per mesh that stay anyway (moved by
    shape keys), so the other meshes give more. {} = nothing to do."""
    total = sum(counts.values())
    if target <= 0 or total <= target:
        return {}
    fixed = fixed or {}

    def keep_n(name, n, cap):
        return n if n <= small else max(min(n, cap), n * min_ratio, min(n, fixed.get(name, 0)))

    def kept(cap):
        return sum(keep_n(name, n, cap) for name, n in counts.items())

    lo, hi = 0, max(counts.values())  # kept(hi) = total > target
    if kept(0) <= target:
        while hi - lo > 1:
            mid = (lo + hi) // 2
            if kept(mid) <= target:
                lo = mid
            else:
                hi = mid
    return {name: keep_n(name, n, lo) / n for name, n in counts.items() if n > small and keep_n(name, n, lo) < n}


HIDDEN_SHARE = 0.3  # of the budget for parts that are off by default, if it is not enough for all
STATIC_KEEP = (0.5, 0.35, MIN_RATIO)  # kept of the part no shape key moves; the first one that fits the budget

CROWDED = 0.8       # of the budget: if the least of all meshes needs more, big meshes that shape keys move as a whole
BIG_MOVING = 30_000  # (hair a hat flattens, Mizuki: 64000) may lose half, otherwise the clothes would pay for them


def least(counts: dict, floors: dict) -> int:
    """Triangles left when every mesh is reduced as far as triangle_budget may (floors = its "fixed")."""
    return int(sum(n if n <= SMALL_MESH else max(n * MIN_RATIO, min(n, floors.get(m, 0))) for m, n in counts.items()))


STRIP_KEEP = 0.4     # of a mesh made of narrow open strips (hair cards): with less they shrink and gaps open (Kuroshi)
STRIP_BORDER = 0.4  # share of the vertices on an open edge that makes a mesh one of strips


def is_strips(border: int, total: int, tris: int) -> bool:
    return tris > SMALL_MESH and border > STRIP_BORDER * total


def strip_floor(obj) -> int:
    """Least triangles of a mesh made of open strips, 0 for other meshes."""
    n = triangles(obj)
    count: dict = {}
    for p in obj.data.polygons:
        for e in p.edge_keys:
            count[e] = count.get(e, 0) + 1
    border = {v for e, c in count.items() if c == 1 for v in e}
    return int(n * STRIP_KEEP) if is_strips(len(border), len(obj.data.vertices), n) else 0


def body_floors(counts: dict, moving: dict, target: int, strips: dict | None = None) -> dict:
    """body_floors_plain, where meshes of open strips (strips: least triangles) keep theirs if everything still fits."""
    need = {m: n for m, n in (strips or {}).items() if n and m in counts}
    for share in (1.0, 0.75) if need else ():  # 40 %, else at least 30 %
        for keep in STATIC_KEEP:
            floors = {m: int(moving[m] + keep * (n - moving[m])) for m, n in counts.items() if moving.get(m, 0) > 0}
            floors.update({m: max(int(n * share), floors.get(m, 0)) for m, n in need.items()})
            if target <= 0 or least(counts, floors) <= target:
                return floors
    return body_floors_plain(counts, moving, target)


def make_room(counts: dict, hidden: set, target: int, moving, strips: dict) -> tuple[int, dict, bool]:
    """(target, moving triangles, coarse) that leave visible hair strips their share: as given, else counting only moves
    one can see (coarse), else with the reserve up to what the game shows. moving: function(coarse) -> dict."""
    need = {m: n for m, n in strips.items() if n and m not in hidden}
    first = (target, moving(False), False)
    if not need or target <= 0 or sum(counts.values()) <= target:
        return first
    for goal, coarse in ((target, False), (target, True), (int(target * OVER_BUDGET), True)):
        mv = first[1] if not coarse else moving(True)
        on, _ = split_budget(counts, hidden, goal, mv, strips)
        floors = body_floors({m: n for m, n in counts.items() if m not in hidden}, mv, on, strips)
        res = (goal, mv, coarse)
        if all(floors.get(m, 0) >= n for m, n in need.items()):
            return res
    return res  # at least the most room there is


def body_floors_plain(counts: dict, moving: dict, target: int) -> dict:
    """Least triangles per mesh with shape keys. Their moving part stays whole, so a plain ratio takes everything from
    the rest: a body lost its arms that way (Mika, skin stretched from the arm to the hip). Keeps a share of the rest."""
    floors = {}
    for keep in STATIC_KEEP:
        floors = {m: int(moving[m] + keep * (n - moving[m])) for m, n in counts.items() if moving.get(m, 0) > 0}
        if least(counts, floors) <= target:
            break
    if target > 0 and least(counts, floors) > CROWDED * target:
        floors.update({m: n // 2 for m, n in counts.items() if n > BIG_MOVING and moving.get(m, 0) > 0.9 * n})
    return floors


OVER_BUDGET = 1.05  # the game shows up to 300000 triangles to others, the target is 280000


def split_budget(counts: dict, hidden: set, target: int, moving: dict | None = None, strips: dict | None = None) -> tuple[int, int]:
    """(target for the parts shown by default, target for the hidden ones): together at most target, so clothes the
    menu can switch on do not cost the visible parts more than HIDDEN_SHARE. If the bodies (moving: triangles moved by
    shape keys) then do not fit, the hidden parts give more, down to the least they need."""
    moving = moving or {}
    on_c = {m: n for m, n in counts.items() if m not in hidden}
    off_c = {m: n for m, n in counts.items() if m in hidden}
    on, off = sum(on_c.values()), sum(off_c.values())
    if target <= 0 or on + off <= target:
        return target, target
    share = min(off, max(target - on, int(target * HIDDEN_SHARE)))
    need = least(on_c, body_floors(on_c, moving, target, strips))
    off_need = least(off_c, body_floors_plain(off_c, moving, 0))
    share = min(share, max(target - need, off_need))
    if share < off_need:  # many clothes: their least is more than the share; they get it if the visible parts leave room
        tight = least(on_c, body_floors(on_c, moving, target - off_need, strips))
        if tight + off_need <= target:
            share = min(target - tight, int(off_need * 1.02))
        elif target - share + off_need > OVER_BUDGET * target:  # both do not fit: the visible parts give what they can (Mizuki)
            share = max(share, min(off_need, target - tight))
    return target - share, share


def triangles(obj) -> int:
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


SHAPE_MOVE_EPS = 1e-5  # metres: a shape key moves a vertex more than this
COARSE_MOVE_EPS = 3e-4  # the same when hair strips need the room (make_room): nobody sees less than 0.3 mm


def moving_vertices(deltas, eps: float | None = None):
    """Bool per vertex: some shape key moves it. deltas: list of (name, n×3 array)."""
    import numpy as np  # noqa: PLC0415
    if not deltas:
        return None
    eps = SHAPE_MOVE_EPS if eps is None else eps
    move = np.zeros(len(deltas[0][1]), dtype=bool)
    for _, d in deltas:
        move |= (np.abs(d) > eps).any(axis=1)
    return move


FACE_MAX = 16000  # triangles of a face that are kept; more than that is no plain face
_HEAD_BONE = re.compile(r"(^|[^a-z])head$", re.I)
_BODY_BONE = re.compile(r"hips?|pelvis|spine|chest|thigh|(upper|lower|up)[ _.]*leg|knee", re.I)
_HAIR_SLOT = re.compile(r"hair(?![ _]?cap)|bang|fringe|scalp|ponytail|braid|beard", re.I)


def face_polygons(polys, slots, head, body_share: float, name: str) -> list[int]:
    """Indices of a body's face polygons. Collapsing them tears lips, nose and eye sockets along the UV seams (Mizuki: a
    face of 1463 triangles). polys: list of (vertex indices, material index), slots: material names, head: bool per
    vertex, body_share: part of the vertices on the trunk and legs. A mesh of its own only counts as "Face" or "Head"."""
    if body_share < 0.1 and not re.fullmatch(r"(face|head)([ _.]?(mesh|\d+))*", name.strip(), re.I):
        return []
    res = [i for i, (vs, mi) in enumerate(polys)
           if all(head[v] for v in vs) and not (mi < len(slots) and _HAIR_SLOT.search(slots[mi]))]
    return res if sum(len(polys[i][0]) - 2 for i in res) <= FACE_MAX else []


def face_vertices(obj):
    """Bool per vertex: belongs to the face and is kept out of the reduction."""
    import numpy as np  # noqa: PLC0415
    n = len(obj.data.vertices)
    res = np.zeros(n, dtype=bool)
    names = [g.name for g in obj.vertex_groups]
    heads = {i for i, g in enumerate(names) if _HEAD_BONE.search(g)}
    trunk = {i for i, g in enumerate(names) if _BODY_BONE.search(g)}
    if not heads or not n:
        return res
    head, body = [False] * n, 0
    for v in obj.data.vertices:
        w = sum(g.weight for g in v.groups)
        head[v.index] = w > 0 and sum(g.weight for g in v.groups if g.group in heads) > 0.5 * w
        body += w > 0 and sum(g.weight for g in v.groups if g.group in trunk) > 0.5 * w
    polys = [(tuple(p.vertices), p.material_index) for p in obj.data.polygons]
    slots = [m.name if m else "" for m in obj.data.materials]
    for i in face_polygons(polys, slots, head, body / n, obj.name):
        res[list(polys[i][0])] = True
    return res


def shape_moving_triangles(obj) -> int:
    """Triangles kept out of the reduction by with_shape_keys: a shape key moves them, or they are the face."""
    keys = obj.data.shape_keys
    face = face_vertices(obj)
    if not keys or len(keys.key_blocks) < 2:
        return sum(len(p.vertices) - 2 for p in obj.data.polygons if any(face[v] for v in p.vertices))
    import numpy as np  # noqa: PLC0415
    blocks = keys.key_blocks
    n = len(obj.data.vertices)
    basis = np.empty(n * 3, np.float32)
    blocks[0].data.foreach_get("co", basis)
    deltas = []
    for kb in blocks[1:]:
        a = np.empty(n * 3, np.float32)
        kb.data.foreach_get("co", a)
        deltas.append((kb.name, (a - basis).reshape(-1, 3)))
    move = moving_vertices(deltas) | face
    return sum(len(p.vertices) - 2 for p in obj.data.polygons if any(move[v] for v in p.vertices))


def keep_static(obj, mod, keep) -> bool:
    """Vertex group for the decimate modifier that leaves the vertices in keep (bool per vertex) alone."""
    if mod is None or keep is None or not keep.any():
        return False
    group = obj.vertex_groups.new(name="avatarskins_static")
    static = [i for i, k in enumerate(keep) if not k]
    if static:
        group.add(static, 1.0, "REPLACE")
    mod.vertex_group = group.name
    mod.vertex_group_factor = 1000.0
    # the weights only order the collapses (static edges first); the ratio must leave room for the kept part
    polys = obj.data.polygons
    frac = sum(1 for p in polys if any(keep[v] for v in p.vertices)) / max(1, len(polys))
    old_ratio = mod.ratio
    mod.ratio = min(1.0, max(old_ratio, frac))
    log(f"{obj.name}: {int(keep.sum())} of {len(keep)} vertices kept out of the reduction, shape keys and face "
        f"(ratio {old_ratio:.2f} → {mod.ratio:.2f})")
    return True


def drop_group(obj, used: bool) -> None:
    g = obj.vertex_groups.get("avatarskins_static") if used else None  # the modifier rebuilt the mesh: look it up again
    if g is not None:
        obj.vertex_groups.remove(g)


def with_shape_keys(obj, apply, mod=None, floor=None):
    """Run apply() (e.g. a decimate modifier) on a mesh with shape keys, which Blender refuses: remove the keys,
    apply, then rebuild each key from the delta of the nearest original vertex.
    With a decimate modifier (mod), vertices a key moves are kept out of the reduction (vertex group with a high
    factor): a collapsed vertex would get the delta of a wrong neighbour, and clothes that a key folds into the
    body (FERN joggers) would tear when shown. floor: triangles the mesh may go down to even if more of them move."""
    keys = obj.data.shape_keys
    if not keys or len(keys.key_blocks) < 2:
        group = keep_static(obj, mod, face_vertices(obj) if mod is not None else None)
        apply()
        drop_group(obj, group)
        return
    import numpy as np  # noqa: PLC0415
    from mathutils import kdtree  # noqa: PLC0415
    blocks = keys.key_blocks
    n = len(obj.data.vertices)
    basis = np.empty(n * 3, np.float32)
    blocks[0].data.foreach_get("co", basis)
    basis = basis.reshape(-1, 3)
    basis_name = blocks[0].name
    deltas = []
    for kb in blocks[1:]:
        a = np.empty(n * 3, np.float32)
        kb.data.foreach_get("co", a)
        deltas.append((kb.name, a.reshape(-1, 3) - basis))
    obj.shape_key_clear()
    move = moving_vertices(deltas)
    if mod is not None and move is not None:
        move = move | face_vertices(obj)
    if mod is not None and move is not None and floor is not None and floor < 0.9 * sum(
            len(p.vertices) - 2 for p in obj.data.polygons if any(move[v] for v in p.vertices)):
        move = None  # moves as a whole and may shrink (body_floors): Blender would skip every vertex outside the group
    group = keep_static(obj, mod, move)
    apply()
    drop_group(obj, group)
    tree = kdtree.KDTree(n)
    for i, c in enumerate(basis):
        tree.insert(c, i)
    tree.balance()
    m = len(obj.data.vertices)
    co = np.empty(m * 3, np.float32)
    obj.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    near = np.fromiter((tree.find(c)[1] for c in co), dtype=np.int64, count=m)
    obj.shape_key_add(name=basis_name, from_mix=False)
    for name, d in deltas:
        kb = obj.shape_key_add(name=name, from_mix=False)
        kb.data.foreach_set("co", (co + d[near]).ravel())


def reduce_triangles(meshes, target: int) -> None:
    """Decimate (collapse) the heaviest meshes until the avatar has at most target triangles."""
    floors = body = None
    for _ in range(2):  # the modifier hits the ratio only roughly: one more pass if still above
        counts = {o.name: triangles(o) for o in meshes}
        if floors is None:  # from the original meshes: the second pass must not go below them either
            strips = {o.name: strip_floor(o) for o in meshes}
            body = body_floors(counts, {o.name: shape_moving_triangles(o) for o in meshes}, target, strips)
            if any(strips.values()):
                log("made of open strips:", ", ".join(f"{m} (at least {body.get(m, 0)} of {counts[m]})" for m, n in strips.items() if n))
            floors = {m: max(body.get(m, 0), int(n * MIN_RATIO) if n > SMALL_MESH else n) for m, n in counts.items()}
        ratios = triangle_budget(counts, target, fixed=floors)
        if not ratios:
            break
        log(f"triangles: {sum(counts.values())} above {target}, reducing:",
            ", ".join(f"{n} {counts[n]}→{int(counts[n] * r)}" for n, r in sorted(ratios.items(), key=lambda kv: -counts[kv[0]])))
        for o in meshes:
            r = ratios.get(o.name)
            if r is None:
                continue
            mod = o.modifiers.new("budget", "DECIMATE")
            mod.ratio = r
            mod.use_collapse_triangulate = True
            bpy.context.view_layer.objects.active = o
            with_shape_keys(o, lambda: bpy.ops.object.modifier_apply(modifier=mod.name), mod, body.get(o.name))
    total = sum(triangles(o) for o in meshes)
    if target > 0 and total > target:
        log(f"triangles: still {total} (limit {target}); other players may not see this avatar")


def win(p):
    """Unix path for Blender under Wine (drive Z:); unchanged for native Blender."""
    if p and os.name == "nt" and p.startswith("/"):
        return "Z:" + p
    return p


def log(*a):
    print("[export]", *a, flush=True)


_BLENDER_SUFFIX = re.compile(r"\.\d{3}$")


def slot_key(name, slots):
    """Spec slot for a material name in Blender. FBX names may contain dots ("Material.003", "Met.001"), so the exact
    name comes first; then without the ".NNN" Blender adds for duplicates; then names Blender cut at 63 bytes."""
    if not name:
        return None
    if name in slots:
        return name
    base = _BLENDER_SUFFIX.sub("", name)
    if base in slots:
        return base
    if len(name.encode("utf-8")) >= 63:
        long = [k for k in slots if k.startswith(base)]
        if len(long) == 1:
            return long[0]
    return None


def best_texture(name, textures_by_name):
    """Project path for a texture file name from the FBX (Unity also finds textures by file name)."""
    return textures_by_name.get(os.path.basename((name or "").replace("\\", "/")).lower())


def remove_unused_slots(obj) -> int:
    """Removes material slots no face uses, on the mesh data (task 018: bpy.ops.object.material_slot_remove_unused
    failed its poll in 4 of 93 projects: "context is incorrect"). Highest index first, so the lower indices the faces
    use stay valid; Mesh.materials.pop moves the faces' indices above the removed one down. Returns how many."""
    mats = obj.data.materials
    used = {p.material_index for p in obj.data.polygons}
    removed = 0
    for i in reversed(range(len(mats))):
        if i not in used:
            mats.pop(index=i)
            removed += 1
    return removed


def strip_vertex_colors(mesh) -> int:
    """Remove all colour attributes: the mod does not use them, and FBX imports can carry dozens (Kuroshi: 25 = most of the file)."""
    attrs = mesh.color_attributes
    n = len(attrs)
    while len(attrs):
        attrs.remove(attrs[0])
    return n


VARIANT_HOLDER = "AvatarSkinsVariants"  # mesh object that only carries the swappable materials (the mod skips it)


def variant_material_name(mesh: str, slot: str, k: int) -> str:
    """Name of a swapped-in material in the glb: short, Blender cuts material names at 63 bytes."""
    return f"{mesh}_{slot}@v{k}"


def variant_slot(s: dict, runtime_color: bool, runtime_decals: bool) -> dict:
    """Slot entry of a swapped-in material, treated like its slot (colour/decals at runtime when the menu changes them)."""
    if runtime_color:
        s = runtime_color_slot(s)
    if runtime_decals and s.get("decals"):
        s = dict(s, decals=[])
    return s


def add_variant_holder(spec, need, max_tex):
    """Materials the menu swaps in (spec "variants") on a tiny hidden mesh, so the glTF export writes them;
    vrm_patch marks them (extras.avatarSkinsVariant)."""
    variants = spec.get("variants") or {}
    mats = []
    for mesh, slots in variants.items():
        for slot, lst in slots.items():
            for k, v in enumerate(lst):
                s = variant_slot(v["slot"], slot in need["colors"].get(mesh, ()), slot in need["decals"].get(mesh, ()))
                mats.append(build_material(variant_material_name(mesh, slot, k), s, max_tex))
    if not mats:
        return
    me = bpy.data.meshes.new(VARIANT_HOLDER)
    verts, faces = [], []
    for i in range(len(mats)):  # one tiny triangle per material, at the origin
        verts += [(0, 0, 0), (1e-4, 0, 0), (0, 1e-4, 0)]
        faces.append((3 * i, 3 * i + 1, 3 * i + 2))
    me.from_pydata(verts, [], faces)
    me.uv_layers.new(name="UVMap")
    for m in mats:
        me.materials.append(m)
    for i, poly in enumerate(me.polygons):
        poly.material_index = i
    obj = bpy.data.objects.new(VARIANT_HOLDER, me)
    bpy.context.scene.collection.objects.link(obj)
    log("material variants:", ", ".join(m.name for m in mats))


def expression_needs(spec) -> dict:
    """What the in-game menu (task 003) switches and the export therefore must keep: meshes, slots, shape keys
    ("#i" = FBX index or name) per mesh, and the UV tiles to split into slots of their own."""
    expr = spec.get("expressions") or {}
    need = {"meshes": set(), "slots": {}, "shapes": {}, "split": expr.get("split", {}), "colors": {}, "decals": {}}
    for c in expr.get("controls", []):
        for e in c.get("effects", []):
            need["meshes"].update(e.get("meshes", {}))
            for mesh, slots in e.get("slots", {}).items():
                need["slots"].setdefault(mesh, set()).update(sl.split("#t")[0] for sl in slots)
            for mesh, shapes in e.get("shapes", {}).items():
                need["shapes"].setdefault(mesh, set()).update(shapes)
            for mesh, slots in e.get("colors", {}).items():
                need["colors"].setdefault(mesh, set()).update(slots)
            for mesh, slots in e.get("decals", {}).items():
                need["decals"].setdefault(mesh, set()).update(slots)
    return need


def runtime_color_slot(s: dict) -> dict:
    """Slot whose colour the menu changes: hue, tint, colour adjust and the alpha mod are not baked, the shader
    applies them (vrm_patch.add_color_defaults writes the default values)."""
    c = list(s.get("color") or [1, 1, 1, 1])
    return dict(s, hue_shift=0.0, color=[1.0, 1.0, 1.0, c[3] if len(c) > 3 else 1.0], color_adjust=baked_only(s.get("color_adjust")),
                alpha_mod=None)


def baked_only(adj: dict | None) -> dict | None:
    """The part of a colour adjust neither the mod's shader nor the 3D preview can apply: it is always baked."""
    return {k: v for k, v in (adj or {}).items() if k in ("chromatize", "tint")} or None


def visible_decals(s: dict) -> list[dict]:
    """Decals that show in this state (faded ones stay in the spec for the menu)."""
    return [d for d in s.get("decals", []) if d.get("alpha", 1.0) * (d.get("color") or [1, 1, 1, 1])[3] > 1e-3]


def shape_block_name(key, names):
    """Shape key name for "#i" (FBX index; Blender has the basis at 0) or a name; None if unknown."""
    if key.startswith("#"):
        j = int(key[1:]) + 1
        return names[j] if j < len(names) else None
    return key if key in names else None


def rename_shapes(expr, renames) -> dict:
    """Effects with Blender shape key names instead of FBX indices; unknown keys are dropped."""
    effects = [expr.get("base") or {}]
    for c in expr.get("controls", []):
        effects += c.get("effects", [])
    for e in effects:
        for mesh, shapes in list(e.get("shapes", {}).items()):
            m = renames.get(mesh, {})
            e["shapes"][mesh] = {m[k]: v for k, v in shapes.items() if m.get(k)}
    return expr


def apply_shapes(obj, mesh_spec, keep=()):
    """Bake the chosen blendshape weights into the mesh. Shape keys in keep (switched in game) stay as shape keys,
    on top of the baked shape. Returns {key in keep: shape key name}."""
    keys = obj.data.shape_keys
    if not keys:
        return {}
    blocks = keys.key_blocks
    names = [k.name for k in blocks]
    for k in blocks:
        k.value = 0.0
    for i, v in mesh_spec.get("blendshapes_by_index", {}).items():
        j = int(i) + 1  # Blender: basis at index 0
        if j < len(blocks):
            blocks[j].value = float(v) / 100.0
    for name, v in mesh_spec.get("blendshapes_by_name", {}).items():
        if name in blocks:
            blocks[name].value = float(v) / 100.0
    renames = {k: shape_block_name(k, names) for k in keep}
    kept = {n for n in renames.values() if n and n != names[0]}
    if not kept:
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.shape_key_remove(all=True, apply_mix=True)
        obj.select_set(False)
        return {}
    import numpy as np  # noqa: PLC0415
    n = len(obj.data.vertices) * 3

    def co(kb):
        a = np.empty(n, np.float32)
        kb.data.foreach_get("co", a)
        return a
    basis = co(blocks[0])
    mix = basis.copy()
    for kb in blocks[1:]:
        if kb.name not in kept and kb.value:
            mix += (co(kb) - basis) * kb.value
    for kb in blocks[1:]:
        if kb.name in kept:
            kb.data.foreach_set("co", mix + co(kb) - basis)
    blocks[0].data.foreach_set("co", mix)
    obj.data.vertices.foreach_set("co", mix)
    for kb in [kb for kb in blocks[1:] if kb.name not in kept]:
        obj.shape_key_remove(kb)
    for kb in obj.data.shape_keys.key_blocks:
        kb.value = 0.0
    log(obj.name, "shape keys kept for the menu:", len(kept))
    return {k: v for k, v in renames.items() if v in kept}


def uv_channel(wanted: int, count: int) -> int | None:
    """UV layer for the tiles. Materials may name a channel the mesh does not have (Gemini's hair: UV2 with layers 0 and 1,
    its hair styles work in VRChat all the same): then the last one. Never the texture's own layer 0 instead of another."""
    if wanted < count:
        return wanted
    return count - 1 if count >= 2 else None


def delete_hidden_faces(obj, mesh_spec, keep_slots=(), split=None):
    """keep_slots: hidden slots the menu can show (kept); split: {slot: {"tiles": ...}} switchable tiles (kept)."""
    split = split or {}
    slots = mesh_spec["slots"]
    me = obj.data
    names = [slot_key(m.name, slots) or "" if m else "" for m in me.materials]
    bm = bmesh.new()
    bm.from_mesh(me)
    uv_layers = list(bm.loops.layers.uv.values())
    doomed = []
    for f in bm.faces:
        mname = names[f.material_index] if f.material_index < len(names) else ""
        s = slots.get(mname)
        if s is None:
            continue
        if s["hidden"]:
            if mname not in keep_slots:
                doomed.append(f)
            continue
        switchable = split.get(mname, {}).get("tiles", [])
        tiles = [t for t in s["discard_tiles"] if list(t) not in switchable]
        if tiles:
            ch = uv_channel(s["discard_uv"], len(uv_layers))
            if ch is None:
                continue
            uv = uv_layers[ch]
            u = sum(l[uv].uv.x for l in f.loops) / len(f.loops)
            v = sum(l[uv].uv.y for l in f.loops) / len(f.loops)
            if [int(math.floor(v)), int(math.floor(u))] in tiles:
                doomed.append(f)
    if doomed:
        bmesh.ops.delete(bm, geom=doomed, context="FACES")
    bm.to_mesh(me)
    bm.free()
    log(obj.name, "faces removed:", len(doomed), "left:", len(me.polygons))


def split_tiles(obj, split, bases):
    """Move the faces of switchable UV tiles into copies of their material ("<material>#t<row>_<col>")."""
    if not split:
        return
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    uv_layers = list(bm.loops.layers.uv.values())
    new_index = {}
    moved = 0
    for f in bm.faces:
        base = bases[f.material_index] if f.material_index < len(bases) else None
        sp = split.get(base)
        ch = uv_channel(sp["uv"], len(uv_layers)) if sp else None
        if ch is None:
            continue
        uv = uv_layers[ch]
        u = sum(l[uv].uv.x for l in f.loops) / len(f.loops)
        v = sum(l[uv].uv.y for l in f.loops) / len(f.loops)
        tile = [int(math.floor(v)), int(math.floor(u))]
        if tile not in sp["tiles"]:
            continue
        key = (f.material_index, tile[0], tile[1])
        if key not in new_index:
            src = me.materials[f.material_index]
            m = src.copy()
            m.name = f"{src.name}#t{tile[0]}_{tile[1]}"
            me.materials.append(m)
            new_index[key] = len(me.materials) - 1
        f.material_index = new_index[key]
        moved += 1
    bm.to_mesh(me)
    bm.free()
    log(obj.name, "switchable UV tiles:", len(new_index), "faces:", moved)


def hsv_rotate(rgb, amount):
    """Rotate the hue of an (n, 3) array (HSV, vectorised)."""
    mx = rgb.max(1)
    mn = rgb.min(1)
    d = mx - mn
    h = np.zeros_like(mx)
    nz = d > 1e-6
    r, g, b = rgb[:, 0], rgb[:, 1], rgb[:, 2]
    m = nz & (mx == r)
    h[m] = ((g[m] - b[m]) / d[m]) % 6
    m = nz & (mx == g) & ~(mx == r)
    h[m] = (b[m] - r[m]) / d[m] + 2
    m = nz & (mx == b) & ~(mx == r) & ~(mx == g)
    h[m] = (r[m] - g[m]) / d[m] + 4
    h = (h / 6.0 + amount) % 1.0
    s = np.where(mx > 1e-6, d / np.maximum(mx, 1e-6), 0)
    v = mx
    i = np.floor(h * 6).astype(int) % 6
    f = h * 6 - np.floor(h * 6)
    p = v * (1 - s)
    q = v * (1 - f * s)
    t = v * (1 - (1 - f) * s)
    return np.stack([
        np.choose(i, [v, q, p, p, t, v]),
        np.choose(i, [t, v, v, q, p, p]),
        np.choose(i, [p, p, t, v, v, q]),
    ], 1)


# ------------------------------------------------------------------ decals (Poiyomi, baked into the main texture)

def srgb_to_linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(c):
    c = np.clip(c, 0.0, None)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def decal_uv(u, v, d):
    """Poiyomi decalUV(): rotate around the decal centre, then map the decal rectangle to 0..1."""
    so = d.get("side") or [0, 0, 0, 0]
    so = (-so[0], so[1], -so[2], so[3])
    px, py = d["position"]
    sx, sy = d["scale"]
    cx, cy = px + (so[0] + so[1]) / 2, py + (so[2] + so[3]) / 2
    th = math.radians(d.get("rotation", 0.0))
    cs, sn = math.cos(th), math.sin(th)
    x, y = u - cx, v - cy
    ru, rv = x * cs - y * sn + cx, x * sn + y * cs + cy
    lo_u, lo_v = -sx / 2 + px + so[0], -sy / 2 + py + so[2]
    hi_u, hi_v = sx / 2 + px + so[1], sy / 2 + py + so[3]
    du = (ru - lo_u) / (hi_u - lo_u) if abs(hi_u - lo_u) > 1e-9 else np.full_like(ru, -1.0)
    dv = (rv - lo_v) / (hi_v - lo_v) if abs(hi_v - lo_v) > 1e-9 else np.full_like(rv, -1.0)
    return du, dv


def sample(tex, u, v, repeat=True):
    """Bilinear sample of an (h, w, 4) array at uv (repeat or clamp); row 0 is the bottom like in Unity/Blender."""
    h, w = tex.shape[:2]
    if repeat:
        u, v = u % 1.0, v % 1.0
    x = np.clip(u, 0, 1) * w - 0.5
    y = np.clip(v, 0, 1) * h - 0.5
    x0 = np.floor(x).astype(int)
    y0 = np.floor(y).astype(int)
    fx = (x - x0)[:, None]
    fy = (y - y0)[:, None]
    if repeat:
        x0 %= w
        y0 %= h
        x1 = (x0 + 1) % w
        y1 = (y0 + 1) % h
    else:
        x1 = np.clip(x0 + 1, 0, w - 1)
        y1 = np.clip(y0 + 1, 0, h - 1)
        x0 = np.clip(x0, 0, w - 1)
        y0 = np.clip(y0, 0, h - 1)
    top = tex[y0, x0] * (1 - fx) + tex[y0, x1] * fx
    bot = tex[y1, x0] * (1 - fx) + tex[y1, x1] * fx
    return top * (1 - fy) + bot * fy


def blend_colors(base, blend, mode):
    """Poiyomi customBlend() (linear colours, (n, 3))."""
    if mode == 1:
        return np.minimum(base, blend)
    if mode == 2:
        return base * blend
    if mode == 5:
        return np.maximum(base, blend)
    if mode == 6:
        return 1 - (1 - base) * (1 - blend)
    if mode == 7:
        return np.maximum(base - blend, 0)
    if mode == 8:
        return np.minimum(base + blend, 1)
    if mode == 9:
        return np.where(base < 0.5, 2 * base * blend, 1 - 2 * (1 - base) * (1 - blend))
    if mode == 19:
        return base / np.maximum(blend, 1e-4)
    if mode == 20:
        return base + base * blend
    return blend  # 0: replace


def bake_decal_pixels(base, w, h, layers, mask=None, mask_st=(1, 1, 0, 0), mask_levels=None):
    """Apply decals to base pixels (n, 4) in sRGB (n = w * h, row 0 at the bottom).
    layers: [(decal dict, texture array (th, tw, 4) in sRGB or None)]; mask: (mh, mw, 4) or None."""
    ys, xs = np.divmod(np.arange(w * h), w)
    u = (xs + 0.5) / w
    v = (ys + 0.5) / h
    rgb = srgb_to_linear(base[:, :3].astype(np.float32))
    mvals = sample(mask, u * mask_st[0] + mask_st[2], v * mask_st[1] + mask_st[3]) if mask is not None else None
    if mvals is not None:
        mvals = level_values(mvals, mask_levels)
    for d, tex in layers:
        du, dv = decal_uv(u, v, d)
        inside = np.ones_like(du) if d.get("tiled") else ((du >= 0) & (du <= 1) & (dv >= 0) & (dv <= 1)).astype(np.float32)
        if not inside.any():
            continue
        st = d.get("st") or [1, 1, 0, 0]
        col = sample(tex, du * st[0] + st[2], dv * st[1] + st[3], repeat=bool(d.get("tiled"))) \
            if tex is not None else np.ones((len(du), 4), np.float32)
        c = np.array(d["color"], np.float32)
        drgb = srgb_to_linear(col[:, :3]) * srgb_to_linear(c[:3])  # texture and colour are sRGB; Unity works linear
        if d.get("hue"):
            drgb = srgb_to_linear(hsv_rotate(linear_to_srgb(drgb), d["hue"]))
        if d.get("adjust"):
            drgb = srgb_to_linear(color_adjust_pixels(linear_to_srgb(drgb), d["adjust"]))
        a = col[:, 3] * c[3] * d.get("alpha", 1.0) * inside
        if mvals is not None:
            a = a * mvals[:, d.get("maskChannel", 0) % 4]
        a = np.clip(a, 0, 1)[:, None]
        rgb = rgb * (1 - a) + blend_colors(rgb, drgb, d.get("blend", 0)) * a
    out = base.copy()
    out[:, :3] = np.clip(linear_to_srgb(rgb), 0, 1)
    return out


def image_array(img):
    px = np.empty(len(img.pixels), dtype=np.float32)
    img.pixels.foreach_get(px)
    return px.reshape(img.size[1], img.size[0], 4)


def load_image(path, max_size):
    if not path or not os.path.exists(win(path)):
        return None
    img = bpy.data.images.load(win(path), check_existing=True)
    if max_size and max(img.size) > max_size:
        img = img.copy()
        f = max_size / max(img.size)
        img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))
    return img


def level_values(x, levels):
    """(n, 4) mask values after Poiyomi 11's mask levels (toon_params.rgba_levels, None = neutral)."""
    if not levels:
        return x
    from toon_params import apply_levels
    steps = np.linspace(0, 1, 1025)
    out = np.array(x, dtype=np.float32)
    for c, lv in enumerate(levels):
        if lv:
            table = np.array([apply_levels(v, lv) for v in steps], np.float32)
            out[:, c] = np.interp(out[:, c], steps, table)
    return out


def alpha_map_values(m, am):
    """(n,) values of the alpha map from its (n, 4) samples, before strength and offset."""
    m = level_values(m, am.get("levels"))
    ch = am.get("channels") or [1, 0, 0, 0]
    blends = {0: lambda a, b: b, 1: np.subtract, 2: np.multiply, 3: lambda a, b: a / np.maximum(b, 1e-4),
              4: np.minimum, 5: np.maximum, 6: lambda a, b: (a + b) / 2, 7: np.add}  # as toon_params.MASK_BLENDS
    a = m[:, 0] * ch[0]
    for c in (1, 2, 3):
        if ch[c]:
            a = a + (blends[am.get("channel_blend", 2)](a, m[:, c]) - a) * ch[c]
    if am.get("range"):
        lo, hi = am["range"]
        a = np.clip((a - lo) / max(hi - lo, 1e-4), 0, 1)
    return np.power(np.clip(a, 0, None), am["gamma"]) if am.get("gamma") else a


def alpha_pixels(px, w, h, s, mask=None):
    """Poiyomi alpha map and alpha mod applied to the alpha channel of px (n, 4), row 0 at the bottom.
    mask: (mh, mw, 4) array of the alpha map or None."""
    a = px[:, 3].astype(np.float32)
    am = s.get("alpha_mask")
    if am and mask is not None:
        ys, xs = np.divmod(np.arange(w * h), w)
        st = am.get("st") or (1, 1, 0, 0)
        m = sample(mask, (xs + 0.5) / w * st[0] + st[2], (ys + 0.5) / h * st[1] + st[3])
        m = alpha_map_values(m, am)
        m = np.clip(m * am.get("scale", 1.0) + am.get("offset", 0.0), 0, 1)
        if am.get("invert"):
            m = 1 - m
        mode = am.get("mode", 2)
        a = m if mode == 1 else a * m if mode == 2 else np.clip(a + m, 0, 1) if mode == 3 else np.clip(a - m, 0, 1)
    if s.get("alpha_mod"):
        a = np.clip(a + s["alpha_mod"], 0, 1)
    out = px.copy()
    out[:, 3] = a
    return out


def bake_alpha(img, s, max_tex):
    """Bake the slot's alpha map / alpha mod into the alpha channel of the main texture image."""
    am = s.get("alpha_mask")
    if not am and not s.get("alpha_mod"):
        return
    m = load_image(am.get("texture"), max_tex) if am else None
    w, h = img.size
    px = alpha_pixels(image_array(img).reshape(-1, 4), w, h, s, image_array(m) if m is not None else None)
    img.pixels.foreach_set(px.ravel())
    img.update()
    log("alpha baked:", img.name)


def bake_decals(img, s, max_tex):
    """Bake the slot's Poiyomi decals into the main texture image (after hue shift and tint, like Poiyomi)."""
    layers = []
    for d in visible_decals(s):
        t = load_image(d.get("texture"), max_tex) if d.get("texture") else None
        if d.get("texture") and t is None:
            continue  # decal texture missing in the project: Unity would show nothing either
        layers.append((d, image_array(t) if t is not None else None))
    if not layers:
        return
    m = load_image(s.get("decal_mask"), max_tex)
    w, h = img.size
    px = image_array(img).reshape(-1, 4)
    px = bake_decal_pixels(px, w, h, layers, image_array(m) if m is not None else None, s.get("decal_mask_st") or (1, 1, 0, 0),
                           s.get("decal_mask_levels"))
    img.pixels.foreach_set(px.ravel())
    img.update()
    log("decals baked:", img.name, len(layers))


# OKLab (Björn Ottosson, public domain): linear sRGB → cone response → lightness and two colour axes
_OK_LMS = np.array([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566],
                    [0.0883024619, 0.2817188376, 0.6299787005]])
_OK_LAB = np.array([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099],
                    [0.0259040371, 0.7827717662, -0.8086757660]])
_OK_LMS_INV, _OK_LAB_INV = np.linalg.inv(_OK_LMS), np.linalg.inv(_OK_LAB)


def to_oklab(lin):
    return np.cbrt(np.asarray(lin, np.float64) @ _OK_LMS.T) @ _OK_LAB.T


def from_oklab(lab):
    return (lab @ _OK_LAB_INV.T) ** 3 @ _OK_LMS_INV.T


def chromatize(lin, amount):
    """Poiyomi 10+ "Chromatize" on (n, 3) linear colours: OKLab chroma × (1 + amount), amount a number or (n,). Lightness
    and hue stay; colours that would leave the displayable range get the largest chroma that still fits."""
    lab = to_oklab(lin)
    want = np.maximum(1.0 + np.broadcast_to(np.asarray(amount, np.float64), (len(lab),)), 0.0)

    def scaled(k):
        return from_oklab(lab * np.stack([np.ones_like(k), k, k], axis=1))
    out = scaled(want)
    bad = ((out < -1e-4) | (out > 1 + 1e-4)).any(axis=1) & (want > 1)
    if bad.any():
        lo, hi = np.ones_like(want), want.copy()
        for _ in range(12):
            mid = (lo + hi) / 2
            c = scaled(mid)
            fits = ((c >= -1e-4) & (c <= 1 + 1e-4)).all(axis=1)
            lo, hi = np.where(fits, mid, lo), np.where(fits, hi, mid)
        out = np.where(bad[:, None], scaled(lo), out)
    return np.clip(out, 0, 1).astype(np.float32)


def tint_pixels(lin, tint):
    """Poiyomi 10+ "Tint" on (n, 3) linear colours: lightness stays, the hue becomes the tint's, the chroma is scaled by the
    tint's saturation; tint = sRGB colour and strength."""
    t = srgb_to_linear(np.clip(np.array([tint[:3]], np.float32), 0, 1))
    hue = to_oklab(t)[0, 1:]
    top, length = float(t.max()), float(np.hypot(*hue))
    saturation = 1 - float(t.min()) / top if top > 1e-4 else 0.0
    lab = to_oklab(lin)
    chroma = np.hypot(lab[:, 1], lab[:, 2]) * saturation
    direction = hue / length if length > 1e-6 else np.zeros(2)
    out = np.clip(from_oklab(np.column_stack([lab[:, 0], chroma * direction[0], chroma * direction[1]])), 0, 1)
    return (lin + (out - lin) * min(float(tint[3]), 1.0)).astype(np.float32)


def color_adjust_pixels(rgb, adj, mask=None):
    """Poiyomi "Color Adjust" on (n, 3) sRGB values, computed in linear space like the shader:
    gamma, saturation (towards luma 0.3/0.59/0.11), chromatize, tint, brightness (× (1 + b), clamped). mask: (n, 4) RGBA
    of _MainColorAdjustTexture (R chromatize, G brightness, B saturation, A gamma) or None."""
    lin = srgb_to_linear(np.clip(rgb, 0.0, 1.0))
    ones = np.ones(len(lin), dtype=lin.dtype)
    mg, mb, ma = (ones, ones, ones) if mask is None else (mask[:, 1], mask[:, 2], mask[:, 3])
    gamma = float(adj.get("gamma", 1.0))
    if abs(gamma - 1) > 1e-6:
        lin = lin + (np.power(np.abs(lin), gamma) - lin) * ma[:, None]
    sat = float(adj.get("saturation", 0.0))
    if sat:
        luma = (lin @ np.array([0.3, 0.59, 0.11], dtype=lin.dtype))[:, None]
        lin = lin + (luma - lin) * (-sat * mb)[:, None]
    if adj.get("chromatize"):
        lin = chromatize(np.clip(lin, 0, 1), float(adj["chromatize"]) * (1.0 if mask is None else mask[:, 0]))
    if adj.get("tint"):
        lin = tint_pixels(np.clip(lin, 0, 1), adj["tint"])
    br = float(adj.get("brightness", 0.0))
    if br:
        lin = np.clip(lin + (lin * (1 + br) - lin) * mg[:, None], 0.0, 1.0)
    return linear_to_srgb(lin).astype(rgb.dtype)


def load_mask_pixels(path, size):
    """RGBA pixels of a mask texture scaled to size (w, h), or None."""
    if not path or not os.path.exists(win(path)):
        return None
    m = bpy.data.images.load(win(path), check_existing=False)
    try:
        m.colorspace_settings.name = "Non-Color"
        if tuple(m.size) != tuple(size):
            m.scale(int(size[0]), int(size[1]))
        px = np.empty(len(m.pixels), dtype=np.float32)
        m.pixels.foreach_get(px)
        return px.reshape(-1, 4)
    finally:
        bpy.data.images.remove(m)


def hue_rotate(img, amount, tint, max_size, adjust=None, adjust_mask=None, mask_levels=None):
    """Rotate hue (HSV), multiply with colour and apply Poiyomi's colour adjustment; shrinks to max_size."""
    if max_size and max(img.size) > max_size:
        f = max_size / max(img.size)
        img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))
    if (not amount or amount % 1.0 == 0) and all(abs(c - 1) < 1e-3 for c in tint[:3]) and not adjust:
        return img
    px = np.empty(len(img.pixels), dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(-1, 4)
    rgb = px[:, :3]
    if amount and amount % 1.0:
        rgb = hsv_rotate(rgb, amount)
    rgb = rgb * np.array(tint[:3], dtype=np.float32)
    if adjust:
        m = load_mask_pixels(adjust_mask, img.size)
        rgb = color_adjust_pixels(rgb, adjust, m if m is None else level_values(m, mask_levels))
        log("colour adjusted:", img.name, adjust)
    px[:, :3] = np.clip(rgb, 0, 1)
    img.pixels.foreach_set(px.ravel())
    img.update()
    return img


def build_material(name, s, max_tex, viewer=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = 0.8
    if s.get("texture") and os.path.exists(win(s["texture"])) or (s.get("texture") and os.path.exists(s["texture"])):
        path = win(s["texture"])
        img = bpy.data.images.load(path, check_existing=False)
        img.name = name
        if viewer:
            # only shrink; the viewer applies hue and colour, but no chromatize or tint
            hue_rotate(img, 0, [1, 1, 1, 1], max_tex, baked_only(s.get("color_adjust")), s.get("color_adjust_mask"),
                       s.get("color_adjust_mask_levels"))
        else:
            hue_rotate(img, s.get("hue_shift", 0), s.get("color", [1, 1, 1, 1]), max_tex,
                       s.get("color_adjust"), s.get("color_adjust_mask"), s.get("color_adjust_mask_levels"))
        if visible_decals(s):
            bake_decals(img, s, max_tex)
        if s.get("cutout"):
            bake_alpha(img, s, max_tex)
        img.pack()  # embed after change
        img.file_format = "PNG"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if s.get("cutout"):
            # Blender 5 ignores blend_method and always exports BLEND; vrm_patch.set_alpha_modes sets the real mode
            nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    elif visible_decals(s):
        # no main texture: a plain texture in the material colour, so the decals have something to sit on
        c = s.get("color", [1, 1, 1, 1]) if not viewer else [1, 1, 1, 1]
        size = min(max_tex or 1024, 1024)
        img = bpy.data.images.new(name, size, size, alpha=True)
        img.pixels.foreach_set(np.tile(np.array([c[0], c[1], c[2], 1.0], np.float32), size * size))
        bake_decals(img, s, max_tex)
        img.pack()
        img.file_format = "PNG"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    elif not viewer:
        c = s.get("color", [1, 1, 1, 1])
        if s.get("color_adjust"):
            c = color_adjust_pixels(np.array([c[:3]], dtype=np.float32), s["color_adjust"])[0].tolist()
        bsdf.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
    return mat


def fix_fbx_textures(mat, textures_by_name, max_tex):
    """Material kept from the FBX (no Unity material): its texture paths are usually the author's (C:/Users/…).
    Look the file name up in the project like Unity does; drop the texture if it is not there (Blender would show
    magenta), so the material colour remains."""
    if not mat.use_nodes or not mat.node_tree:
        return
    nt = mat.node_tree
    for node in list(nt.nodes):
        if node.type != "TEX_IMAGE" or not node.image or node.image.packed_file:
            continue
        img = node.image
        if os.path.isfile(bpy.path.abspath(img.filepath)):
            continue
        found = best_texture(img.filepath, textures_by_name)
        if found and os.path.isfile(win(found)):
            img.filepath = win(found)
            img.reload()
            hue_rotate(img, 0, [1, 1, 1, 1], max_tex)
            img.pack()
            log("texture found by name:", mat.name, "->", os.path.basename(found))
        else:
            nt.nodes.remove(node)
            log("texture missing, colour only:", mat.name)


def render_preview(path, width=560, height=560):
    """Preview image from the front (Workbench, texture colours, transparent background)."""
    from mathutils import Vector
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and len(o.data.polygons)]
    if not meshes:
        return
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    mid = (lo + hi) / 2
    h, w = hi.z - lo.z, hi.x - lo.x
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("AvatarSkinsPreview")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = max(h, w * height / width) * 1.06
    cam = bpy.data.objects.new("AvatarSkinsPreview", cam_data)
    scene.collection.objects.link(cam)
    # Unity avatars face -Y in Blender after the FBX import
    cam.location = (mid.x, lo.y - max(h, w) * 2, mid.z)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cam_data.clip_end = max(h, w) * 10
    scene.camera = cam
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "TEXTURE"
    try:
        sh.show_cavity = True
    except AttributeError:
        pass
    scene.render.film_transparent = True
    scene.render.resolution_x, scene.render.resolution_y = width, height
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = win(path)
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)  # do not export
    bpy.data.cameras.remove(cam_data)
    log("preview:", path)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    spec_path, out_path = argv[0], argv[1]
    max_tex = int(argv[2]) if len(argv) > 2 else 1024
    decimate = float(argv[3]) if len(argv) > 3 else 1.0
    preview = argv[4] if len(argv) > 4 and argv[4] != "-" else None
    viewer = len(argv) > 5 and argv[5] == "viewer"
    with open(spec_path, encoding="utf-8") as f:
        spec = json.load(f)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=win(spec["fbx"]), automatic_bone_orientation=False, use_anim=False)

    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    if preview and out_path == "-":
        # picture only: the default look, without the parts and materials the menu could switch on
        spec.pop("expressions", None)
        spec.pop("variants", None)
    need = expression_needs(spec) if not viewer else {"meshes": set(), "slots": {}, "shapes": {}, "split": {}, "colors": {}, "decals": {}}
    renames = {}
    for o in list(bpy.data.objects):
        inactive = o.type == "MESH" and not viewer and not spec["meshes"].get(o.name, {}).get("active", True) \
            and o.name not in need["meshes"]
        if o.type == "MESH" and (o.name not in spec["meshes"] or inactive):
            log("removing", o.name)
            bpy.data.objects.remove(o, do_unlink=True)
        elif o.type not in ("MESH", "ARMATURE"):
            bpy.data.objects.remove(o, do_unlink=True)

    for o in [o for o in bpy.data.objects if o.type == "MESH"]:
        ms = spec["meshes"][o.name]
        n_colors = strip_vertex_colors(o.data)
        if n_colors:
            log(o.name, "vertex colour layers removed:", n_colors)
        if not viewer:
            renames[o.name] = apply_shapes(o, ms, need["shapes"].get(o.name, ()))
            delete_hidden_faces(o, ms, need["slots"].get(o.name, ()), need["split"].get(o.name))
        # replace materials
        bases = []
        for i, m in enumerate(o.data.materials):
            base = slot_key(m.name, ms["slots"]) if m else None
            s = ms["slots"].get(base) if base else None
            if s is None and m is not None:
                fix_fbx_textures(m, spec.get("textures_by_name", {}), max_tex)
                base = m.name
            bases.append(base)
            if s is not None:
                if base in need["colors"].get(o.name, ()):
                    s = runtime_color_slot(s)
                    log("colour at runtime:", f"{o.name}_{base}")
                if base in need["decals"].get(o.name, ()) and s.get("decals"):
                    s = dict(s, decals=[])  # the shader draws them (vrm_patch.add_runtime_decals)
                    log("decals at runtime:", f"{o.name}_{base}")
                o.data.materials[i] = build_material(f"{o.name}_{base}", s, max_tex, viewer)
            if viewer and o.data.materials[i] is not None:
                if s is None:
                    o.data.materials[i] = o.data.materials[i].copy()  # one material per mesh and slot
                o.data.materials[i]["avatarSkinsSlot"] = base
                o.data.materials[i]["avatarSkinsMesh"] = o.name
        if viewer:
            continue
        split_tiles(o, need["split"].get(o.name), bases)
        if decimate < 0.999:
            mod = o.modifiers.new("dec", "DECIMATE")
            mod.ratio = decimate
            bpy.context.view_layer.objects.active = o
            with_shape_keys(o, lambda: bpy.ops.object.modifier_apply(modifier=mod.name), mod)
            log(o.name, "after decimate:", len(o.data.polygons))
        remove_unused_slots(o)

    if not viewer:
        objs = [o for o in bpy.data.objects if o.type == "MESH"]
        hidden = {o.name for o in objs if not spec["meshes"].get(o.name, {}).get("active", True)}
        counts, strips = {o.name: triangles(o) for o in objs}, {o.name: strip_floor(o) for o in objs}

        def moving(coarse):
            global SHAPE_MOVE_EPS
            SHAPE_MOVE_EPS = COARSE_MOVE_EPS if coarse else 1e-5
            return {o.name: shape_moving_triangles(o) for o in objs}
        goal, moved, coarse = make_room(counts, hidden, int(spec.get("max_triangles", MAX_TRIANGLES)), moving, strips)
        if coarse:
            log(f"more room for hair strips: shape keys below {COARSE_MOVE_EPS * 1000} mm do not count, target {goal}")
        on, off = split_budget(counts, hidden, goal, moved, strips)
        reduce_triangles([o for o in objs if o.name not in hidden], on)
        if hidden:
            reduce_triangles([o for o in objs if o.name in hidden], off)
        add_variant_holder(spec, need, max_tex)

    if preview:
        try:
            render_preview(preview)
        except Exception as e:  # noqa: BLE001  the preview is optional
            log("preview failed:", e)
    if out_path == "-":
        return
    if viewer:
        bpy.ops.export_scene.gltf(
            filepath=win(out_path), export_format="GLB", export_skins=False, export_morph=True,
            export_morph_normal=False, export_animations=False, export_yup=True, export_apply=False,
            export_texcoords=True, export_normals=True, export_materials="EXPORT", export_image_format="AUTO",
            export_extras=True)
        log("written:", out_path)
        return
    log("bones:", ",".join(b.name for b in arm.data.bones))
    total = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH")
    log("faces total:", total, "triangles:", sum(triangles(o) for o in bpy.data.objects if o.type == "MESH"))
    if spec.get("expressions"):  # for vrm_patch: the menu with Blender's shape key names
        with open(out_path + ".expressions.json", "w", encoding="utf-8") as f:
            json.dump(rename_shapes(spec["expressions"], renames), f, ensure_ascii=False)
    bpy.ops.export_scene.gltf(
        filepath=win(out_path), export_format="GLB", export_skins=True, export_morph=any(renames.values()),
        export_morph_normal=False,
        export_animations=False, export_yup=True, export_apply=False, export_texcoords=True,
        export_normals=True, export_materials="EXPORT", export_image_format="AUTO",
        export_def_bones=False, export_extras=False)
    log("written:", out_path)


if __name__ == "__main__":  # Blender runs the script as __main__; tests import it
    main()
