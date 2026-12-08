"""Blender script: convert an FBX into a glb following the build spec (avatar_spec.py).

Usage (convert.py does this; native or under Wine with paths as Z:/…):
  blender -b --factory-startup --python blender_export.py -- spec.json out.glb|- [max_tex] [decimate] [preview.png]
"""
import colorsys  # noqa: F401  (fallback without numpy)
import json
import math
import os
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
    names = [m.name.split(".")[0] if m else "" for m in me.materials]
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
        # vectorised HSV rotation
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
        out = np.stack([
            np.choose(i, [v, q, p, p, t, v]),
            np.choose(i, [t, v, v, q, p, p]),
            np.choose(i, [p, p, t, v, v, q]),
        ], 1)
        rgb = out
    rgb = rgb * np.array(tint[:3], dtype=np.float32)
    px[:, :3] = np.clip(rgb, 0, 1)
    img.pixels.foreach_set(px.ravel())
    img.update()
    return img


def build_material(name, s, max_tex):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = 0.8
    if s.get("texture") and os.path.exists(win(s["texture"])) or (s.get("texture") and os.path.exists(s["texture"])):
        path = win(s["texture"])
        img = bpy.data.images.load(path, check_existing=False)
        img.name = name
        hue_rotate(img, s.get("hue_shift", 0), s.get("color", [1, 1, 1, 1]), max_tex)
        img.pack()  # embed after change
        img.file_format = "PNG"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if s.get("cutout"):
            nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
            mat.blend_method = "CLIP"
    else:
        c = s.get("color", [1, 1, 1, 1])
        bsdf.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
    return mat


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
    with open(spec_path, encoding="utf-8") as f:
        spec = json.load(f)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=win(spec["fbx"]), automatic_bone_orientation=False, use_anim=False)

    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    for o in list(bpy.data.objects):
        if o.type == "MESH" and o.name not in spec["meshes"]:
            log("removing", o.name)
            bpy.data.objects.remove(o, do_unlink=True)
        elif o.type not in ("MESH", "ARMATURE"):
            bpy.data.objects.remove(o, do_unlink=True)

    for o in [o for o in bpy.data.objects if o.type == "MESH"]:
        ms = spec["meshes"][o.name]
        apply_shapes(o, ms)
        delete_hidden_faces(o, ms)
        # replace materials
        for i, m in enumerate(o.data.materials):
            base = m.name.split(".")[0] if m else ""
            s = ms["slots"].get(base)
            if s is not None:
                o.data.materials[i] = build_material(f"{o.name}_{base}", s, max_tex)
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
    log("bones:", ",".join(b.name for b in arm.data.bones))
    total = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH")
    log("faces total:", total)
    bpy.ops.export_scene.gltf(
        filepath=win(out_path), export_format="GLB", export_skins=True, export_morph=False,
        export_animations=False, export_yup=True, export_apply=False, export_texcoords=True,
        export_normals=True, export_materials="EXPORT", export_image_format="AUTO",
        export_def_bones=False, export_extras=False)
    log("written:", out_path)


main()
