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


def strip_vertex_colors(mesh) -> int:
    """Remove all colour attributes: the mod does not use them, and FBX imports can carry dozens (Kuroshi: 25 = most of the file)."""
    attrs = mesh.color_attributes
    n = len(attrs)
    while len(attrs):
        attrs.remove(attrs[0])
    return n


def apply_shapes(obj, mesh_spec):
    keys = obj.data.shape_keys
    if not keys:
        return
    blocks = keys.key_blocks
    for k in blocks:
        k.value = 0.0
    for i, v in mesh_spec.get("blendshapes_by_index", {}).items():
        j = int(i) + 1  # Blender: basis at index 0
        if j < len(blocks):
            blocks[j].value = float(v) / 100.0
    for name, v in mesh_spec.get("blendshapes_by_name", {}).items():
        if name in blocks:
            blocks[name].value = float(v) / 100.0
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.shape_key_remove(all=True, apply_mix=True)
    obj.select_set(False)


def delete_hidden_faces(obj, mesh_spec):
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
            doomed.append(f)
            continue
        tiles = s["discard_tiles"]
        if tiles:
            ch = s["discard_uv"]
            if ch >= len(uv_layers):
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


def bake_decal_pixels(base, w, h, layers, mask=None, mask_st=(1, 1, 0, 0)):
    """Apply decals to base pixels (n, 4) in sRGB (n = w * h, row 0 at the bottom).
    layers: [(decal dict, texture array (th, tw, 4) in sRGB or None)]; mask: (mh, mw, 4) or None."""
    ys, xs = np.divmod(np.arange(w * h), w)
    u = (xs + 0.5) / w
    v = (ys + 0.5) / h
    rgb = srgb_to_linear(base[:, :3].astype(np.float32))
    mvals = sample(mask, u * mask_st[0] + mask_st[2], v * mask_st[1] + mask_st[3]) if mask is not None else None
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


def alpha_pixels(px, w, h, s, mask=None):
    """Poiyomi alpha map and alpha mod applied to the alpha channel of px (n, 4), row 0 at the bottom.
    mask: (mh, mw, 4) array of the alpha map or None."""
    a = px[:, 3].astype(np.float32)
    am = s.get("alpha_mask")
    if am and mask is not None:
        ys, xs = np.divmod(np.arange(w * h), w)
        st = am.get("st") or (1, 1, 0, 0)
        m = sample(mask, (xs + 0.5) / w * st[0] + st[2], (ys + 0.5) / h * st[1] + st[3])[:, 0]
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
    for d in s.get("decals", []):
        t = load_image(d.get("texture"), max_tex) if d.get("texture") else None
        if d.get("texture") and t is None:
            continue  # decal texture missing in the project: Unity would show nothing either
        layers.append((d, image_array(t) if t is not None else None))
    if not layers:
        return
    m = load_image(s.get("decal_mask"), max_tex)
    w, h = img.size
    px = image_array(img).reshape(-1, 4)
    px = bake_decal_pixels(px, w, h, layers, image_array(m) if m is not None else None, s.get("decal_mask_st") or (1, 1, 0, 0))
    img.pixels.foreach_set(px.ravel())
    img.update()
    log("decals baked:", img.name, len(layers))


def hue_rotate(img, amount, tint, max_size):
    """Rotate hue (HSV) and multiply with colour; shrinks to max_size."""
    if max_size and max(img.size) > max_size:
        f = max_size / max(img.size)
        img.scale(max(1, int(img.size[0] * f)), max(1, int(img.size[1] * f)))
    if (not amount or amount % 1.0 == 0) and all(abs(c - 1) < 1e-3 for c in tint[:3]):
        return img
    px = np.empty(len(img.pixels), dtype=np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(-1, 4)
    rgb = px[:, :3]
    if amount and amount % 1.0:
        rgb = hsv_rotate(rgb, amount)
    rgb = rgb * np.array(tint[:3], dtype=np.float32)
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
            hue_rotate(img, 0, [1, 1, 1, 1], max_tex)  # only shrink; the viewer applies hue and colour
        else:
            hue_rotate(img, s.get("hue_shift", 0), s.get("color", [1, 1, 1, 1]), max_tex)
        if s.get("decals"):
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
    elif s.get("decals"):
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
    for o in list(bpy.data.objects):
        inactive = o.type == "MESH" and not viewer and not spec["meshes"].get(o.name, {}).get("active", True)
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
            apply_shapes(o, ms)
            delete_hidden_faces(o, ms)
        # replace materials
        for i, m in enumerate(o.data.materials):
            base = slot_key(m.name, ms["slots"]) if m else None
            s = ms["slots"].get(base) if base else None
            if s is None and m is not None:
                fix_fbx_textures(m, spec.get("textures_by_name", {}), max_tex)
                base = m.name
            if s is not None:
                o.data.materials[i] = build_material(f"{o.name}_{base}", s, max_tex, viewer)
            if viewer and o.data.materials[i] is not None:
                if s is None:
                    o.data.materials[i] = o.data.materials[i].copy()  # one material per mesh and slot
                o.data.materials[i]["avatarSkinsSlot"] = base
                o.data.materials[i]["avatarSkinsMesh"] = o.name
        if viewer:
            continue
        if decimate < 0.999:
            mod = o.modifiers.new("dec", "DECIMATE")
            mod.ratio = decimate
            bpy.context.view_layer.objects.active = o
            bpy.ops.object.modifier_apply(modifier=mod.name)
            log(o.name, "after decimate:", len(o.data.polygons))
        # remove empty material slots
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.material_slot_remove_unused()
        o.select_set(False)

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
    log("faces total:", total)
    bpy.ops.export_scene.gltf(
        filepath=win(out_path), export_format="GLB", export_skins=True, export_morph=False,
        export_animations=False, export_yup=True, export_apply=False, export_texcoords=True,
        export_normals=True, export_materials="EXPORT", export_image_format="AUTO",
        export_def_bones=False, export_extras=False)
    log("written:", out_path)


if __name__ == "__main__":  # Blender runs the script as __main__; tests import it
    main()
