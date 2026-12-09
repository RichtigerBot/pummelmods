import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(__file__))

from unity_assets import (Clip, Controller, Curve, blend, condition_holds, discarded_tiles, fully_dissolved,
                          parse_unity_yaml, prefab_renderer_overrides, decode_text, IF, IFNOT)
from vrm_patch import add_vrm, read_glb, vrm_bone_name, write_glb
from avatar_spec import pick, suffix_of

CONTROLLER = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!91 &9100000
AnimatorController:
  m_Name: FX
  m_AnimatorParameters:
  - m_Name: Hoodie
    m_Type: 4
    m_DefaultBool: 0
  - m_Name: Hue
    m_Type: 1
    m_DefaultFloat: 0
  m_AnimatorLayers:
  - m_Name: Hoodie
    m_StateMachine: {fileID: 100}
  - m_Name: Hue
    m_StateMachine: {fileID: 200}
--- !u!1107 &100
AnimatorStateMachine:
  m_ChildStates: []
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 10}
--- !u!1102 &10
AnimatorState:
  m_Name: New State
  m_Speed: 1
  m_Transitions:
  - {fileID: 1}
  - {fileID: 2}
  m_Motion: {fileID: 0}
--- !u!1102 &11
AnimatorState:
  m_Name: True
  m_Speed: -1
  m_Transitions:
  - {fileID: 3}
  m_Motion: {fileID: 7400000, guid: clipA, type: 2}
--- !u!1102 &12
AnimatorState:
  m_Name: False
  m_Speed: 1
  m_Transitions:
  - {fileID: 4}
  m_Motion: {fileID: 7400000, guid: clipA, type: 2}
--- !u!1101 &1
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 12}
--- !u!1101 &2
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 11}
--- !u!1101 &3
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 12}
--- !u!1101 &4
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 11}
--- !u!1107 &200
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 20}
--- !u!1102 &20
AnimatorState:
  m_Name: Blend
  m_Speed: 1
  m_Transitions: []
  m_Motion: {fileID: 206}
--- !u!206 &206
BlendTree:
  m_BlendType: 0
  m_BlendParameter: Hue
  m_Childs:
  - m_Motion: {fileID: 7400000, guid: hue0, type: 2}
    m_Threshold: 0
  - m_Motion: {fileID: 7400000, guid: hue1, type: 2}
    m_Threshold: 1
"""


def clips(guid):
    if guid == "clipA":
        return Clip("hoodie", [Curve("Main", "material._UDIMDiscardRow0_2_Hoodie", [(0.0, 1.0), (0.0167, 0.0)])])
    if guid == "hue0":
        return Clip("h0", [Curve("Main", "material._MainHueShift_Hoodie", [(0.0, 0.0)])])
    if guid == "hue1":
        return Clip("h1", [Curve("Main", "material._MainHueShift_Hoodie", [(0.0, 1.0)])])
    return None


class ControllerTests(unittest.TestCase):
    def setUp(self):
        self.ctrl = Controller(parse_unity_yaml(CONTROLLER), clips)

    def test_parameter_on_ends_in_opposite_state_like_unity(self):
        # Hoodie=1: New -> True -> False (If Hoodie) -> stays; False plays forward -> end value 0
        v = self.ctrl.evaluate({"Hoodie": 1})
        self.assertEqual(v[("Main", "material._UDIMDiscardRow0_2_Hoodie")], 0.0)

    def test_parameter_off(self):
        # Hoodie=0: New -> False -> True (IfNot) -> stays; True backwards -> start value 1
        v = self.ctrl.evaluate({"Hoodie": 0})
        self.assertEqual(v[("Main", "material._UDIMDiscardRow0_2_Hoodie")], 1.0)

    def test_1d_blendtree_interpolates(self):
        v = self.ctrl.evaluate({"Hue": 0.73})
        self.assertAlmostEqual(v[("Main", "material._MainHueShift_Hoodie")], 0.73)

    def test_conditions(self):
        self.assertTrue(condition_holds(IF, 1, 0))
        self.assertFalse(condition_holds(IFNOT, 1, 0))

    def test_blend_missing_keys(self):
        self.assertEqual(blend({"a": 0}, {"a": 2, "b": 5}, 0.5), {"a": 1, "b": 5})


class MaterialTests(unittest.TestCase):
    def test_tiles_only_when_udim_on(self):
        f = {"_UDIMDiscardRow1_2_Mask": 1, "_UDIMDiscardRow0_0": 0}
        self.assertEqual(discarded_tiles(f), [])
        f["_EnableUDIMDiscardOptions"] = 1
        self.assertEqual(discarded_tiles(f), [(1, 2)])

    def test_dissolve(self):
        self.assertTrue(fully_dissolved({"_DissolveAlpha_FishnetArm": 1}))
        self.assertFalse(fully_dissolved({"_DissolveAlpha": 0.5, "_AudioLinkDissolveAlphaBand": 1}))

    def test_suffix_and_pick(self):
        f = {"_UDIMDiscardRow0_2_Hoodie": 0, "_MainHueShift": 0.1, "_MainHueShift_Hoodie": 0.7}
        self.assertEqual(suffix_of(f), "Hoodie")
        self.assertEqual(pick(f, "_MainHueShift", "Hoodie"), 0.7)
        self.assertEqual(pick(f, "_MainHueShift", None), 0.1)


PREFAB = """%YAML 1.1
--- !u!1001 &5
PrefabInstance:
  m_Modification:
    m_Modifications:
    - target: {fileID: 77, guid: fbx1, type: 3}
      propertyPath: m_Materials.Array.data[1]
      value:
      objectReference: {fileID: 2100000, guid: matB, type: 2}
    - target: {fileID: 77, guid: fbx1, type: 3}
      propertyPath: m_BlendShapeWeights.Array.data[3]
      value: 100
      objectReference: {fileID: 0}
    - target: {fileID: 77, guid: fbx1, type: 3}
      propertyPath: m_LocalPosition.x
      value: 1
      objectReference: {fileID: 0}
  m_SourcePrefab: {fileID: 100100000, guid: fbx1, type: 3}
"""


class ToonTests(unittest.TestCase):
    def props(self):
        floats = {"_EnableRimLighting": 1, "_RimWidth": 0.7, "_RimBrightness": 0.5,
                  "_MatcapEnable": 1, "_MatcapIntensity": 1, "_MatcapAdd": 0.5,
                  "_Matcap2Enable": 1, "_Matcap2Intensity": 0, "_Matcap2Add": 1,
                  "_Matcap3Enable": 1, "_Matcap3Intensity": 1,
                  "_EnableEmission": 1, "_EmissionStrength": 2, "_EmissionStrength_Hair": 3,
                  "_EnableOutlines": 1, "_LineWidth": 0.25,
                  "_GlitterEnable": 0, "_GlitterBrightness": 1}
        colors = {"_EmissionColor": (1, 0, 0, 1), "_LineColor_Hair": (0.5, 0.5, 0.5, 1)}
        textures = {"_Matcap": "g1", "_EmissionMap": "g2"}
        return floats, colors, textures

    def test_selection_and_suffix(self):
        from toon_params import toon_params
        f, c, t = self.props()
        res = toon_params(f, c, t, "Hair", {"g1": "/a/mc.png", "g2": "/a/em.png"}.get)
        self.assertEqual(len(res["rim"]), 1)
        self.assertEqual(res["rim"][0]["width"], 0.7)
        # matcap 2 without intensity and 3 without blend amount are dropped
        self.assertEqual([m["tex"] for m in res["matcap"]], ["/a/mc.png"])
        self.assertEqual(res["emission"][0]["strength"], 3.0)
        self.assertEqual(res["emission"][0]["map"], "/a/em.png")
        self.assertEqual(res["outline"]["color"], [0.5, 0.5, 0.5, 1.0])
        self.assertNotIn("glitter", res)

    def test_replace_textures(self):
        from toon_params import texture_paths, replace_textures
        toon = {"matcap": [{"tex": "/x.png", "mask": None, "color": [1, 1, 1, 1]}], "emission": [{"map": "/y.png"}]}
        self.assertEqual(sorted(texture_paths(toon)), ["/x.png", "/y.png"])
        idx = {"/x.png": 3, "/y.png": 4}
        r = replace_textures(toon, lambda p: idx.get(p, -1))
        self.assertEqual(r["matcap"][0]["tex"], 3)
        self.assertEqual(r["matcap"][0]["mask"], -1)
        self.assertEqual(r["emission"][0]["map"], 4)

    def test_add_toon_embeds_images_once(self):
        from vrm_patch import add_toon
        js = {"materials": [{"name": "Body_Skin"}, {"name": "Body_Skin.001"}, {"name": "Hair_Hair"}],
              "buffers": [{"byteLength": 3}], "bufferViews": [], "images": [{"uri": "x"}]}
        spec = {"meshes": {"Body": {"slots": {"Skin": {"toon": {"matcap": [{"tex": "/m.png", "mask": "/m.png"}]}}}}}}
        binary, n = add_toon(js, b"abc", spec, encode=lambda p, s: (b"PNGDATA", "image/png"))
        self.assertEqual(n, 2)
        self.assertEqual(len(js["images"]), 2)
        self.assertEqual(js["materials"][0]["extras"]["avatarSkinsToon"]["matcap"][0], {"tex": 1, "mask": 1})
        self.assertEqual(js["bufferViews"][0]["byteOffset"], 4)
        self.assertEqual(binary[4:], b"PNGDATA")
        self.assertEqual(js["buffers"][0]["byteLength"], len(binary))


class ProjectConfigTests(unittest.TestCase):
    def test_first_use_order(self):
        from fbx_reader import Node, first_use_order
        geo = Node("Geometry", [], [Node("LayerElementMaterial", [], [
            Node("MappingInformationType", ["ByPolygon"], []), Node("Materials", [2, 2, 0, 3, 0, 2], [])])])
        self.assertEqual(first_use_order(geo, 4), [2, 0, 3])  # 1 unused
        self.assertEqual(first_use_order(None, 3), [0, 1, 2])

    def test_assignment_name_before_materials(self):
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "gA", 1: "gB"}, 22: {0: "gC"}}
        ov.blendshapes = {33: {5: 100.0}}
        slots = {"Body": ["Skin", "Nails"], "Hair": ["Hair"], "Face": ["Face"]}
        shapes = {"Body": 0, "Hair": 0, "Face": 10}
        names = {"gA": "Skin", "gB": "Nails", "gC": "Haare"}
        res = assign_targets(ov, slots, shapes, names.get)
        self.assertEqual(res["Body"], 11)
        self.assertEqual(res["Face"], 33)   # blendshape index only matches Face
        self.assertEqual(res["Hair"], 22)
        res2 = assign_targets(ov, slots, shapes, names.get, {22: "Body", 11: "Hair"})
        self.assertEqual(res2["Body"], 22)  # same object name wins

    def test_targets_with_extra_material_layers(self):
        # Rosary: the hair renderer has two materials (Hair 1, Hair 2) on a mesh with one submesh
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "gA", 1: "gB"}, 22: {0: "gH1", 1: "gH2"}}
        slots = {"Body": ["Skin", "Nails"], "Hair": ["Hair Vamp"]}
        names = {"gA": "Skin", "gB": "Nails", "gH1": "Hair 1", "gH2": "Hair 2"}
        res = assign_targets(ov, slots, {"Body": 0, "Hair": 0}, names.get)
        self.assertEqual(res, {"Body": 11, "Hair": 22})

    def test_unpacked_inactive_parts(self):
        from project_config import Unpacked
        docs = {
            1: (1, {"m_Name": "Avatar", "m_IsActive": 1}), 2: (4, {"m_GameObject": {"fileID": 1}, "m_Children": [{"fileID": 4}, {"fileID": 6}]}),
            3: (1, {"m_Name": "Body", "m_IsActive": 1}), 4: (4, {"m_GameObject": {"fileID": 3}, "m_Children": []}),
            5: (1, {"m_Name": "Toy", "m_IsActive": 0}), 6: (4, {"m_GameObject": {"fileID": 5}, "m_Children": []}),
            7: (137, {"m_GameObject": {"fileID": 3}, "m_Enabled": 1, "m_Mesh": {"fileID": 9, "guid": "fbx"},
                      "m_Materials": [{"fileID": 2100000, "guid": "m1"}], "m_BlendShapeWeights": [0, 50]}),
            8: (137, {"m_GameObject": {"fileID": 5}, "m_Enabled": 1, "m_Mesh": {"fileID": 10, "guid": "fbx"}}),
        }
        up = Unpacked(docs, 1)
        self.assertEqual(up.names, {7: "Body"})
        self.assertEqual(up.inactive, ["Toy"])
        self.assertEqual(up.ov.materials[7], {0: "m1"})
        self.assertEqual(up.ov.blendshapes[7], {1: 50.0})


class HideTests(unittest.TestCase):
    def test_hide_materials(self):
        from avatar_spec import is_removed
        cfg = {"hide_materials": ["Wings"]}
        self.assertTrue(is_removed("Wings", "Wings", cfg))
        self.assertTrue(is_removed("Shorrts", "wings", cfg))
        self.assertFalse(is_removed("Horns", "Horns", cfg))
        self.assertFalse(is_removed("Wings", "Wings", {}))


class PrefabTests(unittest.TestCase):
    def test_overrides(self):
        ov = prefab_renderer_overrides(parse_unity_yaml(PREFAB), "fbx1")
        self.assertEqual(ov[77].materials, {1: "matB"})
        self.assertEqual(ov[77].blendshapes, {3: 100.0})
        self.assertEqual(prefab_renderer_overrides(parse_unity_yaml(PREFAB), "andere"), {})


class RenamedTileTests(unittest.TestCase):
    def test_animated_suffix_wins_over_leftovers(self):
        from avatar_spec import animated_suffix
        from unity_assets import discarded_tiles
        # Rosary hair: plain, _Hair (old) and _Hair1 (animated) variants with different values
        floats = {"_EnableUDIMDiscardOptions": 1.0,
                  "_UDIMDiscardRow2_2": 1.0, "_UDIMDiscardRow2_2_Hair": 0.0, "_UDIMDiscardRow2_2_Hair1": 0.0,
                  "_UDIMDiscardRow1_1": 0.0, "_UDIMDiscardRow1_1_Hair": 1.0, "_UDIMDiscardRow1_1_Hair1": 0.0,
                  "_UDIMDiscardRow3_0": 1.0}
        anim = {"_UDIMDiscardRow2_2_Hair1": 0.0}
        sfx = animated_suffix(floats, anim)
        self.assertEqual(sfx, "Hair1")
        self.assertEqual(discarded_tiles(floats, sfx), [(3, 0)])  # 3_0 has no _Hair1 variant: plain value
        self.assertEqual(discarded_tiles(floats), [(1, 1), (2, 2), (3, 0)])  # without suffix: as before
        self.assertIsNone(animated_suffix(floats, {"_Color": 1.0}))


class EncodingTests(unittest.TestCase):
    def test_utf8_and_bom(self):
        self.assertEqual(decode_text("m_Name: Crème".encode("utf-8")), "m_Name: Crème")
        self.assertEqual(decode_text(b"\xef\xbb\xbfm_Name: A"), "m_Name: A")

    def test_windows_1252_fallback(self):
        text = decode_text("--- !u!21 &2100000\nMaterial:\n  m_Name: Crème\n".encode("cp1252"))
        self.assertIn("Crème", text)
        self.assertEqual(parse_unity_yaml(text)[2100000][1]["m_Name"], "Crème")


class ViewerTests(unittest.TestCase):
    SPEC = {"meshes": {"Main": {
        "slots": {"Hoodie": {"hidden": False, "discard_tiles": [[1, 2]], "discard_uv": 1, "hue_shift": 0.25,
                             "color": [1, 0.5, 0.5, 1], "toon": {"x": 1}, "texture": "/p/t.png"},
                  "Wings": {"hidden": True, "discard_tiles": [], "discard_uv": 0, "hue_shift": 0.0, "color": [1, 1, 1, 1]}},
        "blendshapes_by_index": {"3": 100}, "blendshapes_by_name": {"Squish": 50.0}}}, "remove_meshes": []}

    def test_state_from_spec(self):
        import viewer
        st = viewer.viewer_state(self.SPEC)
        m = st["meshes"]["Main"]
        self.assertEqual(m["slots"]["Hoodie"], {"hidden": False, "tiles": [[1, 2]], "uv": 1, "hue": 0.25, "color": [1.0, 0.5, 0.5]})
        self.assertTrue(m["slots"]["Wings"]["hidden"])
        self.assertEqual(m["shapesByIndex"], {"3": 100.0})
        self.assertEqual(m["shapesByName"], {"Squish": 50.0})

    def test_model_key_ignores_toggles(self):
        import convert
        cfg = {"fbx": "/p/a.fbx", "renderers": {"Main": {}}, "avatar": "x", "project": "/p", "name": "A", "scale": 1.0}
        k = convert.viewer_key(cfg)
        self.assertEqual(k, convert.viewer_key(dict(cfg, param_overrides={"Hoodie": 0}, hide_materials=["Wings"], name="B", scale=2)))
        self.assertNotEqual(k, convert.viewer_key(dict(cfg, fbx="/p/b.fbx")))

    def test_static_paths_stay_inside(self):
        import viewer
        self.assertTrue(viewer.safe_static("index.html"))
        self.assertTrue(viewer.safe_static("vendor/three.module.js"))
        for bad in ("../viewer.py", "vendor/../../viewer.py", "/etc/passwd", "..\\viewer.py", "", "vendor"):
            self.assertIsNone(viewer.safe_static(bad), bad)

    def test_server(self):
        import json as _json
        import threading
        import urllib.error
        import urllib.request
        import viewer
        srv = viewer.ViewerServer({"hint": "x"})
        try:
            get = lambda path: urllib.request.urlopen(srv.url + path, timeout=5)  # noqa: E731
            self.assertIn(b"importmap", get("").read())
            with self.assertRaises(urllib.error.HTTPError):  # without the token
                urllib.request.urlopen(srv.url.rsplit("/", 2)[0] + "/index.html", timeout=5)
            with self.assertRaises(urllib.error.HTTPError):  # no model yet
                get("model.glb")
            snap = _json.load(get("state"))
            self.assertIsNone(snap["model"])
            threading.Timer(0.2, lambda: srv.set_state({"meshes": {}})).start()
            nxt = _json.load(get(f"state?since={snap['version']}"))  # long poll: returns after the change
            self.assertEqual(nxt["state"], {"meshes": {}})
            self.assertGreater(nxt["version"], snap["version"])
            self.assertEqual(nxt["texts"], {"hint": "x"})
            srv.set_model(__file__, "k1")
            self.assertEqual(get("model.glb").read()[:6], open(__file__, "rb").read()[:6])
        finally:
            srv.close()


class VrmTests(unittest.TestCase):
    def test_bone_names(self):
        self.assertEqual(vrm_bone_name("Left Thumb Proximal"), "leftThumbProximal")
        self.assertEqual(vrm_bone_name("LeftUpperLeg"), "leftUpperLeg")
        self.assertEqual(vrm_bone_name("Hips"), "hips")

    def _human(self):
        names = ["Hips", "Spine", "Head", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm",
                 "RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg",
                 "RightLowerLeg", "RightFoot"]
        return {n: "b_" + n for n in names}

    def test_glb_roundtrip_with_vrm(self):
        human = self._human()
        js = {"asset": {"version": "2.0"}, "nodes": [{"name": b} for b in human.values()]}
        data = write_glb(js, b"\x01\x02\x03")
        js2, bin2 = read_glb(data)
        self.assertEqual(bin2[:3], b"\x01\x02\x03")
        self.assertEqual(len(data) % 4, 0)
        missing = add_vrm(js2, dict(human, LeftEye="gibtsnicht"), "Test")
        self.assertEqual(missing, ["leftEye=gibtsnicht"])
        bones = {b["bone"]: b["node"] for b in js2["extensions"]["VRM"]["humanoid"]["humanBones"]}
        self.assertEqual(bones["hips"], 0)
        self.assertIn("VRM", js2["extensionsUsed"])

    def test_required_bones(self):
        human = self._human()
        del human["Head"]
        js = {"nodes": [{"name": b} for b in human.values()]}
        with self.assertRaises(ValueError):
            add_vrm(js, human, "x")



class ProjectsTests(unittest.TestCase):
    def _proj(self, root, name, sdk=True, version="2022.3.22f1"):
        import json as _j
        p = os.path.join(root, *name.split("/"))
        os.makedirs(os.path.join(p, "Assets"))
        os.makedirs(os.path.join(p, "ProjectSettings"))
        os.makedirs(os.path.join(p, "Packages"))
        with open(os.path.join(p, "ProjectSettings", "ProjectVersion.txt"), "w") as f:
            f.write(f"m_EditorVersion: {version}\n")
        with open(os.path.join(p, "Packages", "vpm-manifest.json"), "w") as f:
            _j.dump({"dependencies": {"com.vrchat.avatars" if sdk else "com.vrchat.worlds": {"version": "3.7.0"}}}, f)
        return p

    def test_detection_and_lists(self):
        import json as _j
        import tempfile
        import projects
        with tempfile.TemporaryDirectory() as t:
            drive = os.path.join(t, "drive")
            a = self._proj(drive, "Users/x/Projekte/Avatar A")
            w = self._proj(drive, "Users/x/Projekte/Welt", sdk=False)
            self.assertTrue(projects.is_avatar_project(a))
            self.assertFalse(projects.is_avatar_project(w))
            self.assertEqual(projects.unity_version(a), "2022.3.22f1")
            # Windows lists on a mounted drive
            user = os.path.join(drive, "Users", "x")
            dirs = projects.registry_dirs(user, "win32")
            os.makedirs(dirs["vcc"][0])
            os.makedirs(dirs["hub"][0])
            with open(os.path.join(dirs["vcc"][0], "settings.json"), "w") as f:
                _j.dump({"userProjects": ["C:\\Users\\x\\Projekte\\Avatar A", "C:\\Users\\x\\Projekte\\Welt"]}, f)
            with open(os.path.join(dirs["vcc"][0], "vcc.liteDb"), "wb") as f:
                f.write(b"\x00\x01Path\x00" + "C:\\Users\\x\\Projekte\\Avatar A".encode() + b"\x00\x07junk")
            with open(os.path.join(dirs["hub"][0], "projects-v1.json"), "w") as f:
                _j.dump({"data": {"C:/Users/x/Projekte/Welt": {"path": "C:/Users/x/Projekte/Welt"}}}, f)
            found = projects.registry_paths(dirs, drive)
            paths = {os.path.normpath(p) for p, _ in found}
            self.assertIn(os.path.normpath(a), paths)
            self.assertIn(os.path.normpath(w), paths)
            # folder scan
            self.assertEqual(sorted(projects.scan_dir(os.path.join(drive, "Users"))), sorted([a, w]))

    def test_map_windows_path(self):
        import projects
        self.assertEqual(projects.map_windows_path("D:\\VRC\\Proj", "/mnt/d"), os.path.join("/mnt/d", "VRC", "Proj"))
        self.assertEqual(projects.map_windows_path("/home/x/Proj", "/mnt/d"), "/home/x/Proj")
        self.assertEqual(projects.map_windows_path("C:\\x", None), "C:\\x")

    def test_hub_formats(self):
        import json as _j
        import tempfile
        import projects
        with tempfile.TemporaryDirectory() as t:
            p = os.path.join(t, "projects-v1.json")
            with open(p, "w") as f:
                _j.dump({"data": {"/a/b": {"title": "b"}, "/c": {"path": "/c"}}}, f)
            self.assertEqual(sorted(projects.read_hub(p)), ["/a/b", "/c"])
            self.assertEqual(projects.read_hub(os.path.join(t, "missing.json")), [])


class I18nTests(unittest.TestCase):
    def test_placeholders_match(self):
        import re
        import i18n
        for en, de in i18n.DE.items():
            self.assertEqual(sorted(re.findall(r"\{\w*\}", en)), sorted(re.findall(r"\{\w*\}", de)), en)

    def test_resolve_and_fallback(self):
        import i18n
        self.assertEqual(i18n.resolve("auto", "de"), "de")
        self.assertEqual(i18n.resolve("", "en"), "en")
        self.assertEqual(i18n.resolve("Deutsch", "en"), "de")
        self.assertEqual(i18n.resolve("en", "de"), "en")
        old = i18n.LANGUAGE
        try:
            i18n.LANGUAGE = "de"
            self.assertEqual(i18n.T("Cancel"), "Abbrechen")
            self.assertEqual(i18n.T("{n} project(s) found.", n=3), "3 Projekt(e) gefunden.")
            self.assertEqual(i18n.T("Unknown text"), "Unknown text")
            i18n.LANGUAGE = "en"
            self.assertEqual(i18n.T("{n} project(s) found.", n=3), "3 project(s) found.")
        finally:
            i18n.LANGUAGE = old

    def test_gui_texts_have_translations(self):
        import re
        import i18n
        here = os.path.dirname(os.path.abspath(__file__))
        for f in ("converter_gui.py", "convert.py"):
            with open(os.path.join(here, f), encoding="utf-8") as fh:
                src = fh.read()
            for m in re.finditer(r'\bT\(\s*("(?:[^"\\]|\\.)*"(?:\s*"(?:[^"\\]|\\.)*")*)', src):
                text = eval("(" + m.group(1) + ")")  # noqa: S307  literal from our own source
                self.assertIn(text, i18n.DE, f"{f}: {text!r}")


class SampleFixTests(unittest.TestCase):
    """Bugs from the sample of VRChat projects (task 008)."""

    def test_swapped_renderers_with_same_slot_count(self):
        # Lesi: body and accessories have 4 slots each, Unity names only contain the FBX names
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "s", 1: "b", 2: "m", 3: "ba"}, 22: {0: "bo", 1: "t", 2: "bi", 3: "n"}}
        slots = {"Base": ["Skin", "Thong", "Bikini", "Nails"], "Acc": ["Metal", "Bow", "Melon", "Bandaid"]}
        names = {"s": "!LesiSteel", "b": "!LesiBow", "m": "!LesiMelon", "ba": "!LesiBandaids",
                 "bo": "!LesiBody", "t": "!LesiThongMaid", "bi": "!LesiBikiniMaid", "n": "!LesiNails"}
        for order in (ov.materials, dict(reversed(list(ov.materials.items())))):
            ov.materials = order
            self.assertEqual(assign_targets(ov, slots, {"Base": 0, "Acc": 0}, names.get), {"Base": 22, "Acc": 11})

    def test_swapped_renderers_shared_word(self):
        # Ray: cat tail and glasses have 3 slots each; only "Straps" / "Tail Strap" connects them
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "si", 1: "gl", 2: "le"}, 22: {0: "hp", 1: "ts", 2: "si"}}
        slots = {"Tail": ["1", "Straps", "Metal"], "Glasses": ["Metal.001", "Material.002", "Material"]}
        names = {"si": "M Silver", "gl": "Glasses", "le": "Lens", "hp": "Hair Pink 3", "ts": "Tail Strap"}
        for order in (ov.materials, dict(reversed(list(ov.materials.items())))):
            ov.materials = order
            self.assertEqual(assign_targets(ov, slots, {"Tail": 0, "Glasses": 0}, names.get), {"Tail": 22, "Glasses": 11})

    def test_single_slot_parts_by_object_name(self):
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "j"}, 22: {0: "sh"}, 33: {0: "he"}}
        slots = {"Bottoms - Shorts": ["Nonsense SET"], "Top - Jersey": ["FABRIC 1_FRONT_1360.002"], "C | Heels": ["Material.001"]}
        names = {"j": "Jersey", "sh": "Shorts", "he": "Heels"}
        res = assign_targets(ov, slots, {k: 0 for k in slots}, names.get)
        self.assertEqual(res, {"Bottoms - Shorts": 22, "Top - Jersey": 11, "C | Heels": 33})

    def test_tie_broken_by_similarity(self):
        from project_config import Overrides, assign_targets
        ov = Overrides()
        ov.materials = {11: {0: "big"}, 22: {0: "small"}}
        slots = {"Rings": ["Rings"], "Status Rings Small": ["Status Rings Small"]}
        names = {"big": "Status Ring Big", "small": "Status Ring Smoll"}
        for order in (ov.materials, dict(reversed(list(ov.materials.items())))):
            ov.materials = order
            self.assertEqual(assign_targets(ov, slots, {k: 0 for k in slots}, names.get)["Status Rings Small"], 22)

    def test_name_score(self):
        from project_config import name_score
        self.assertEqual(name_score("Skin", "skin"), 2)
        self.assertEqual(name_score("!LesiThongMaid", "Thong"), 1)
        self.assertEqual(name_score("Tail Strap", "Straps"), 1)
        self.assertEqual(name_score("Hair 1", "Hair Vamp"), 1)  # "hair"
        self.assertEqual(name_score("M Silver", "Metal"), 0)
        self.assertEqual(name_score("ab", "abc"), 0)  # too short to count
        self.assertEqual(name_score(None, "Skin"), 0)
        self.assertEqual(name_score("!LesiSteel", "Lesi_base", shared_part=False), 0)
        # tie-breaker: the more similar name wins (Killjoy)
        from project_config import name_similarity
        self.assertGreater(name_similarity("Status Ring Smoll", "Status Rings Small"), name_similarity("Status Ring Smoll", "Rings"))

    def _blender_export(self):
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export
        return blender_export

    def test_strip_vertex_colors(self):
        be = self._blender_export()

        class Attrs(list):
            def remove(self, a):
                list.remove(self, a)

        mesh = type("M", (), {})()
        mesh.color_attributes = Attrs(["Col", "Col.001", "Col.002"])
        self.assertEqual(be.strip_vertex_colors(mesh), 3)
        self.assertEqual(len(mesh.color_attributes), 0)
        self.assertEqual(be.strip_vertex_colors(mesh), 0)

    def test_slot_key_keeps_dots(self):
        be = self._blender_export()
        slots = {"Material.003": 1, "Met.001": 1, "Skin": 1, "x" * 70: 1}
        self.assertEqual(be.slot_key("Material.003", slots), "Material.003")
        self.assertEqual(be.slot_key("Met.001", slots), "Met.001")
        self.assertEqual(be.slot_key("Skin.001", slots), "Skin")   # duplicate name renamed by Blender
        self.assertIsNone(be.slot_key("Material", slots))
        self.assertIsNone(be.slot_key("Material.004", slots))
        self.assertEqual(be.slot_key("x" * 63, slots), "x" * 70)   # cut at 63 bytes by Blender
        self.assertIsNone(be.slot_key("", slots))

    def test_texture_by_file_name(self):
        be = self._blender_export()
        from unity_assets import textures_by_name
        paths = ["/p/Assets/Other/Tex/Face.png", "/p/Assets/Avi/FBX/Textures/Face.png", "/p/Assets/Avi/Body.PNG",
                 "/p/Assets/Avi/Body.mat", "/p/Assets/Avi/Matcap.bmp"]
        idx = textures_by_name(paths, "/p/Assets/Avi/FBX")
        self.assertEqual(idx["face.png"], "/p/Assets/Avi/FBX/Textures/Face.png")  # closest to the FBX
        self.assertIn("matcap.bmp", idx)
        self.assertNotIn("body.mat", idx)
        self.assertEqual(be.best_texture("C:\\Users\\x\\Desktop\\body.png", idx), "/p/Assets/Avi/Body.PNG")
        self.assertIsNone(be.best_texture("C:/Users/x/missing.png", idx))

    def test_empty_project(self):
        import tempfile
        from project_config import has_avatar_files
        with tempfile.TemporaryDirectory() as d:
            os.makedirs(os.path.join(d, "Assets", "Avi"))
            open(os.path.join(d, "Assets", ".gitkeep"), "w").close()
            self.assertFalse(has_avatar_files(d))
            open(os.path.join(d, "Assets", "Avi", "Avi.prefab"), "w").close()
            self.assertTrue(has_avatar_files(d))


def _serialized_file(renderers: dict) -> bytes:
    """Tiny Unity serialized file (format 22, type trees) with GameObjects and SkinnedMeshRenderers."""
    import struct

    def tree(nodes):
        buf, offs = b"", {}
        for _, t, n in nodes:
            for w in (t, n):
                if w not in offs:
                    offs[w] = len(buf)
                    buf += w.encode() + b"\0"
        out = struct.pack("<ii", len(nodes), len(buf))
        for i, (lvl, t, n) in enumerate(nodes):
            out += struct.pack("<HBBIIiiIQ", 1, lvl, 0, offs[t], offs[n], -1, i, 0, 0)
        return out + buf + struct.pack("<i", 0)

    go_tree = tree([(0, "GameObject", "Base"), (1, "string", "m_Name")])
    smr_tree = tree([(0, "SkinnedMeshRenderer", "Base"), (1, "PPtr<GameObject>", "m_GameObject"),
                     (2, "int", "m_FileID"), (2, "SInt64", "m_PathID")])
    data, objs = b"", []
    for i, (fid, name) in enumerate(renderers.items()):
        go = struct.pack("<i", len(name)) + name.encode()
        go += b"\0" * (-len(go) % 4)
        objs.append((1000 + i, len(data), len(go), 0))
        data += go
        smr = struct.pack("<iq", 0, 1000 + i) + b"\0" * 4
        objs.append((fid, len(data), 12, 1))
        data += smr
    meta = b"2022\0" + struct.pack("<i?i", -2, True, 2)
    for cid, tr in ((1, go_tree), (137, smr_tree)):
        meta += struct.pack("<i?h", cid, False, -1) + b"\0" * 16 + tr
    meta += struct.pack("<i", len(objs))
    for pid, start, size, ti in objs:
        meta += b"\0" * (-(48 + len(meta)) % 4) + struct.pack("<qqIi", pid, start, size, ti)
    data_off = 48 + len(meta) + (-(48 + len(meta)) % 16)
    head = struct.pack(">IIII", 0, 0, 22, 0) + b"\0\0\0\0" + struct.pack(">Iqqq", len(meta), data_off + len(data), data_off, 0)
    return head + meta + b"\0" * (data_off - 48 - len(meta)) + data


class UnityLibraryTests(unittest.TestCase):
    def test_renderer_names_from_library(self):
        import tempfile
        import unity_library as U
        guid = "499dc50bf1d482f4894ee6d7097e84ba"
        art = "756a6ca9acdeaf5db07f62396506094f"
        with tempfile.TemporaryDirectory() as d:
            lib = os.path.join(d, "Library")
            os.makedirs(os.path.join(lib, "Artifacts", art[:2]))
            with open(os.path.join(lib, "Artifacts", art[:2], art), "wb") as f:
                f.write(_serialized_file({7646063988023458864: "Lesi_base", -8278386855047272662: "Lesi_hair"}))
            with open(os.path.join(lib, "ArtifactDB"), "wb") as f:  # GUID, then the artifact hash 80 bytes later
                f.write(b"\x11" * 64 + U._guid_bytes(guid) + b"\0" * 64 + bytes.fromhex(art) + b"\0" * 64)
            self.assertEqual(U.fbx_renderer_names(d, guid),
                             {7646063988023458864: "Lesi_base", -8278386855047272662: "Lesi_hair"})
            self.assertEqual(U.fbx_renderer_names(d, "ab" * 16), {})  # GUID not in the database
        self.assertEqual(U.fbx_renderer_names("/nonexistent", guid), {})

    def test_guid_byte_order(self):
        from unity_library import _guid_bytes
        self.assertEqual(_guid_bytes("499dc50bf1d482f4894ee6d7097e84ba")[:4].hex(), "94d95cb0")


class DecalTests(unittest.TestCase):
    def _be(self):
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export
        return blender_export

    def test_decal_values(self):
        from toon_params import Props, decals
        floats = {"_DecalEnabled": 1, "_DecalBlendType": 2, "_DecalRotation": 90,
                  "_DecalEnabled1": 1, "_DecalBlendAlpha1": 0,                      # faded out by a toggle
                  "_DecalEnabled2": 1, "_DecalTexture2UV": 1,                       # other UV channel: skipped
                  "_DecalEnabled3": 1, "_DecalBlendType3": 18, "_DecalBlendAlpha3_Tattoo": 0.5}  # 7.3 subtract
        colors = {"_DecalColor": (1, 0, 0, 1), "_DecalPosition": (0.25, 0.75, 0, 0), "_DecalScale": (0.5, 0.5, 1, 0)}
        textures = {"_DecalTexture": "g1"}
        p = Props(floats, colors, textures, "Tattoo", {"g1": "/p/decal.png"}.get)
        res, skipped = decals(p, {"_DecalTexture": [2, 2, 0, 0]})
        self.assertEqual(skipped, 1)
        self.assertEqual(len(res), 2)
        d0, d3 = res
        self.assertEqual(d0["texture"], "/p/decal.png")
        self.assertEqual((d0["blend"], d0["rotation"], d0["position"], d0["scale"], d0["st"]),
                         (2, 90, [0.25, 0.75], [0.5, 0.5], [2, 2, 0, 0]))
        self.assertEqual((d3["blend"], d3["alpha"], d3["maskChannel"], d3["texture"]), (7, 0.5, 3, None))

    def test_decal_uv(self):
        import numpy as np
        be = self._be()
        d = {"position": [0.5, 0.5], "scale": [0.5, 0.25], "rotation": 0}
        u, v = be.decal_uv(np.array([0.5, 0.25, 0.75]), np.array([0.5, 0.375, 0.625]), d)
        np.testing.assert_allclose(u, [0.5, 0, 1], atol=1e-6)
        np.testing.assert_allclose(v, [0.5, 0, 1], atol=1e-6)
        d["rotation"] = 90  # a point right of the centre ends up above it
        u, v = be.decal_uv(np.array([0.6]), np.array([0.5]), dict(d, scale=[1, 1]))
        np.testing.assert_allclose([u[0], v[0]], [0.5, 0.6], atol=1e-6)

    def test_bake_replace_multiply_alpha_mask(self):
        import numpy as np
        be = self._be()
        w = h = 8
        base = np.ones((w * h, 4), np.float32)
        red = {"position": [0.5, 0.5], "scale": [0.5, 0.5], "color": [1, 0, 0, 1], "blend": 0}
        out = be.bake_decal_pixels(base, w, h, [(red, None)]).reshape(h, w, 4)
        np.testing.assert_allclose(out[4, 4, :3], [1, 0, 0], atol=1e-5)  # centre
        np.testing.assert_allclose(out[0, 0, :3], [1, 1, 1], atol=1e-5)  # outside the decal
        half = dict(red, alpha=0.5)
        out = be.bake_decal_pixels(base, w, h, [(half, None)]).reshape(h, w, 4)
        self.assertTrue(0.5 < out[4, 4, 1] < 0.8)  # mixed in linear space, shown as sRGB
        grey = np.full((w * h, 4), 0.5, np.float32)
        mul = dict(red, color=[0.5, 1, 1, 1], blend=2, scale=[1, 1])
        out = be.bake_decal_pixels(grey, w, h, [(mul, None)]).reshape(h, w, 4)
        self.assertLess(out[4, 4, 0], 0.5)
        np.testing.assert_allclose(out[4, 4, 1:3], [0.5, 0.5], atol=1e-5)
        mask = np.zeros((2, 2, 4), np.float32)
        mask[:, :, 1] = 1  # only channel G open
        out = be.bake_decal_pixels(base, w, h, [(dict(red, maskChannel=0), None)], mask).reshape(h, w, 4)
        np.testing.assert_allclose(out[4, 4, :3], [1, 1, 1], atol=1e-5)
        out = be.bake_decal_pixels(base, w, h, [(dict(red, maskChannel=1), None)], mask).reshape(h, w, 4)
        np.testing.assert_allclose(out[4, 4, :3], [1, 0, 0], atol=1e-5)

    def test_bake_texture_and_tiling(self):
        import numpy as np
        be = self._be()
        w = h = 8
        base = np.zeros((w * h, 4), np.float32)
        tex = np.zeros((2, 2, 4), np.float32)
        tex[..., 1] = 1
        tex[..., 3] = 1
        tex[1, :, 3] = 0  # upper half transparent
        d = {"position": [0.5, 0.5], "scale": [0.5, 0.5], "color": [1, 1, 1, 1], "blend": 8}
        out = be.bake_decal_pixels(base, w, h, [(d, tex)]).reshape(h, w, 4)
        self.assertGreater(out[2, 3, 1], 0.9)   # lower part of the decal: green added
        self.assertLess(out[5, 3, 1], 0.1)      # upper part: transparent
        out = be.bake_decal_pixels(base, w, h, [(dict(d, tiled=True), tex)]).reshape(h, w, 4)
        self.assertGreater(out[0, 0, 1], 0.5)   # tiled: repeats outside the rectangle

    def test_blend_modes(self):
        import numpy as np
        be = self._be()
        b, c = np.array([[0.25, 0.5, 0.75]]), np.array([[0.5, 0.5, 0.5]])
        np.testing.assert_allclose(be.blend_colors(b, c, 1), [[0.25, 0.5, 0.5]])
        np.testing.assert_allclose(be.blend_colors(b, c, 5), [[0.5, 0.5, 0.75]])
        np.testing.assert_allclose(be.blend_colors(b, c, 7), [[0, 0, 0.25]])
        np.testing.assert_allclose(be.blend_colors(b, c, 8), [[0.75, 1, 1]])
        np.testing.assert_allclose(be.blend_colors(b, c, 20), [[0.375, 0.75, 1.125]])


class AlphaTests(unittest.TestCase):
    def _alpha(self, floats, textures=None, st=None):
        from toon_params import Props, alpha
        return alpha(Props(floats, {}, textures or {}, None, {"g": "/p/mask.png"}.get), st or {})

    def test_modes(self):
        self.assertEqual(self._alpha({}), {"alpha_mode": "OPAQUE"})
        self.assertEqual(self._alpha({"_Mode": 1, "_Cutoff": 0.3}), {"alpha_mode": "MASK", "alpha_cutoff": 0.3})
        self.assertEqual(self._alpha({"_Mode": 1}), {"alpha_mode": "MASK", "alpha_cutoff": 0.5})
        self.assertEqual(self._alpha({"_Mode": 2, "_Cutoff": 0.002}), {"alpha_mode": "BLEND", "alpha_cutoff": 0.0})
        self.assertEqual(self._alpha({"_Mode": 3})["alpha_mode"], "BLEND")
        self.assertEqual(self._alpha({"_Mode": 9, "_Cutoff": 0.1}), {"alpha_mode": "BLEND", "alpha_cutoff": 0.1})
        # Force Opaque overrides every preset (Poiyomi sets alpha to 1 before clip/blend)
        self.assertEqual(self._alpha({"_Mode": 1, "_AlphaForceOpaque": 1}), {"alpha_mode": "OPAQUE"})

    def test_alpha_map_and_mod(self):
        a = self._alpha({"_Mode": 2, "_AlphaMod": -0.25, "_AlphaMaskInvert": 1, "_AlphaMaskScale": 2},
                        {"_AlphaMask": "g"}, {"_AlphaMask": [2, 1, 0, 0]})
        self.assertEqual(a["alpha_mod"], -0.25)
        self.assertEqual(a["alpha_mask"], {"texture": "/p/mask.png", "mode": 2, "invert": True, "scale": 2.0,
                                           "offset": 0.0, "st": [2, 1, 0, 0]})
        self.assertNotIn("alpha_mask", self._alpha({"_Mode": 2, "_MainAlphaMaskMode": 0}, {"_AlphaMask": "g"}))
        self.assertNotIn("alpha_mask", self._alpha({"_Mode": 2, "_AlphaMaskUV": 1}, {"_AlphaMask": "g"}))

    def test_alpha_pixels(self):
        import numpy as np
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export as be
        px = np.ones((2, 4), np.float32) * [1, 1, 1, 0.8]
        mask = np.zeros((1, 2, 4), np.float32)
        mask[0, 1] = 1  # left half black, right half white
        s = {"alpha_mask": {"mode": 2, "invert": False, "scale": 1.0, "offset": 0.0, "st": [1, 1, 0, 0]}}
        np.testing.assert_allclose(be.alpha_pixels(px, 2, 1, s, mask)[:, 3], [0, 0.8])
        s["alpha_mask"]["invert"] = True
        np.testing.assert_allclose(be.alpha_pixels(px, 2, 1, s, mask)[:, 3], [0.8, 0])
        s["alpha_mask"].update(mode=1, invert=False)
        np.testing.assert_allclose(be.alpha_pixels(px, 2, 1, s, mask)[:, 3], [0, 1])
        np.testing.assert_allclose(be.alpha_pixels(px, 2, 1, {"alpha_mod": 0.5})[:, 3], [1, 1])
        np.testing.assert_allclose(be.alpha_pixels(px, 2, 1, {"alpha_mod": -0.3})[:, 3], [0.5, 0.5], atol=1e-6)
        np.testing.assert_allclose(px[:, 3], [0.8, 0.8])  # input unchanged

    def test_set_alpha_modes(self):
        from vrm_patch import set_alpha_modes
        spec = {"meshes": {"Body": {"slots": {
            "Skin": {"alpha_mode": "OPAQUE", "color": [1, 1, 1, 1]},
            "Hair": {"alpha_mode": "MASK", "alpha_cutoff": 0.3, "color": [1, 1, 1, 1]},
            "Veil": {"alpha_mode": "BLEND", "color": [1, 0.5, 1, 0.4]}}}}}
        js = {"materials": [{"name": "Body_Skin", "alphaMode": "BLEND"},
                            {"name": "Body_Hair.001", "alphaMode": "BLEND"},
                            {"name": "Body_Veil", "alphaMode": "BLEND",
                             "pbrMetallicRoughness": {"baseColorFactor": [1, 1, 1, 1]}},
                            {"name": "Other", "alphaMode": "BLEND"}]}
        counts = set_alpha_modes(js, spec)
        self.assertEqual(counts, {"OPAQUE": 1, "MASK": 1, "BLEND": 1})
        skin, hair, veil, other = js["materials"]
        self.assertEqual(skin["alphaMode"], "OPAQUE")
        self.assertEqual((hair["alphaMode"], hair["alphaCutoff"]), ("MASK", 0.3))
        self.assertEqual(veil["pbrMetallicRoughness"]["baseColorFactor"], [1, 1, 1, 0.4])
        self.assertEqual(other["alphaMode"], "BLEND")  # not from Unity: left as Blender wrote it


class NormalMapTests(unittest.TestCase):
    def test_normal(self):
        import tempfile
        from toon_params import Props, normal, replace_textures, texture_paths, toon_params
        with tempfile.TemporaryDirectory() as d:
            nm, hm = os.path.join(d, "n.png"), os.path.join(d, "h.png")
            open(nm + ".meta", "w").write("TextureImporter:\n  convertToNormalMap: 0\n")
            open(hm + ".meta", "w").write("TextureImporter:\n  convertToNormalMap: 1\n")
            paths = {"n": nm, "h": hm}.get

            def p(floats, tex="n"):
                return Props(floats, {}, {"_BumpMap": tex}, None, paths)
            self.assertEqual(normal(p({"_BumpScale": 0.5}), {"_BumpMap": [2, 2, 0, 0]}),
                             {"tex": nm, "scale": 0.5, "st": [2, 2, 0, 0]})
            self.assertEqual(normal(p({}), {})["scale"], 1.0)
            self.assertIsNone(normal(p({"_BumpScale": 0}), {}))
            self.assertIsNone(normal(p({"_BumpMapUV": 1}), {}))
            self.assertIsNone(normal(p({}, "h"), {}))  # made from a greyscale image
            self.assertIsNone(normal(p({}, None), {}))
            toon = toon_params({}, {}, {"_BumpMap": "n"}, None, paths, {})
            self.assertIn(nm, texture_paths(toon))
            self.assertEqual(replace_textures(toon, lambda path: 7)["normal"]["tex"], 7)


# Av3Creator pattern: toggles wait for HasLoaded, which a parameter driver sets in a state reached only when IsLocal
LOADED_CONTROLLER = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!91 &9100000
AnimatorController:
  m_AnimatorParameters:
  - m_Name: IsLocal
    m_Type: 4
    m_DefaultBool: 0
  - m_Name: HasLoaded
    m_Type: 4
    m_DefaultBool: 0
  - m_Name: Shirt
    m_Type: 4
    m_DefaultBool: 0
  m_AnimatorLayers:
  - m_Name: HasLoaded
    m_StateMachine: {fileID: 100}
  - m_Name: Toggle Shirt
    m_StateMachine: {fileID: 200}
--- !u!1107 &100
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 10}
--- !u!1102 &10
AnimatorState:
  m_Name: Buffer
  m_Speed: 1
  m_Transitions:
  - {fileID: 1}
  m_Motion: {fileID: 0}
--- !u!1101 &1
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: IsLocal
    m_EventTreshold: 0
  m_DstState: {fileID: 11}
--- !u!1102 &11
AnimatorState:
  m_Name: Local
  m_Speed: 1
  m_Transitions: []
  m_StateMachineBehaviours:
  - {fileID: 500}
  m_Motion: {fileID: 0}
--- !u!114 &500
MonoBehaviour:
  parameters:
  - type: 0
    name: HasLoaded
    value: 1
--- !u!1107 &200
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 20}
--- !u!1102 &20
AnimatorState:
  m_Name: Initialize
  m_Speed: 1
  m_Transitions:
  - {fileID: 2}
  m_Motion: {fileID: 0}
--- !u!1101 &2
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Shirt
    m_EventTreshold: 0
  - m_ConditionMode: 1
    m_ConditionEvent: HasLoaded
    m_EventTreshold: 0
  m_DstState: {fileID: 21}
--- !u!1102 &21
AnimatorState:
  m_Name: On
  m_Speed: 1
  m_Transitions: []
  m_Motion: {fileID: 7400000, guid: shirtOn, type: 2}
"""


class VrcStateTests(unittest.TestCase):
    def _ctrl(self):
        def clip(g):
            return Clip("on", [Curve("Shirt", "m_IsActive", [(0.0, 1.0)]), Curve("Hat", "m_IsActive", [(0.0, 0.0)])]) \
                if g == "shirtOn" else None
        return Controller(parse_unity_yaml(LOADED_CONTROLLER), clip)

    def test_has_loaded_driver_starts_toggles(self):
        c = self._ctrl()
        self.assertEqual(c.settle({"Shirt": 1})["HasLoaded"], 1.0)
        v = c.evaluate({"Shirt": 1})
        self.assertEqual(v[("Shirt", "m_IsActive")], 1.0)
        self.assertEqual(c.evaluate({"Shirt": 1, "IsLocal": 0}), {})  # remote view before loading: nothing

    def test_driver_types(self):
        p = {"a": 1.0, "s": 0.5}
        Controller.apply_driver(p, {"type": 1, "name": "a", "value": 2})
        Controller.apply_driver(p, {"type": 3, "name": "c", "source": "s", "convertRange": 1,
                                    "sourceMin": 0, "sourceMax": 1, "destMin": 0, "destMax": 10})
        Controller.apply_driver(p, {"type": 2, "name": "r", "valueMin": 0, "valueMax": 1})
        self.assertEqual(p, {"a": 3.0, "s": 0.5, "c": 5.0})

    def test_mesh_active(self):
        from avatar_spec import mesh_active
        anim = {("Hat", "m_IsActive"): 0.0, ("Root/Shoes", "m_Enabled"): 0.0, ("Shirt", "m_IsActive"): 1.0}
        self.assertFalse(mesh_active(anim, "Hat"))
        self.assertFalse(mesh_active(anim, "Shoes"))
        self.assertTrue(mesh_active(anim, "Shirt"))
        self.assertTrue(mesh_active(anim, "Body"))

    def test_dissolve_needs_toggle(self):
        self.assertTrue(fully_dissolved({"_DissolveAlpha": 1}))
        self.assertFalse(fully_dissolved({"_DissolveAlpha": 1, "_EnableDissolve": 0}))
        self.assertTrue(fully_dissolved({"_DissolveAlpha_Shirt": 1, "_EnableDissolve": 1}))

    def test_suffix_from_material_name(self):
        from avatar_spec import animated_suffix, name_suffix
        self.assertEqual(name_suffix("Hair 2"), "Hair2")
        floats = {"_DecalBlendAlpha_Hair": 0, "_DecalBlendAlpha_Hair2": 0}
        anim = {"_DecalBlendAlpha_Hair": 1.0, "_DecalBlendAlpha_Hair2": 0.0}  # both materials sit on one renderer
        self.assertEqual(animated_suffix(floats, anim, "Hair 2"), "Hair2")
        self.assertEqual(animated_suffix(floats, anim, "Hair"), "Hair")
        self.assertEqual(suffix_of({"_MainHueShift_Hair": 0, "_MainHueShift_Hair2": 0}, "Hair 2"), "Hair2")

    def test_vrc_clamp(self):
        from unity_assets import vrc_clamp
        self.assertEqual(vrc_clamp(1, 10), 1.0)
        self.assertEqual(vrc_clamp(0, 300), 255.0)
        self.assertEqual(vrc_clamp(2, 0.4), 1.0)


class BlenderLogTests(unittest.TestCase):
    def test_failure_written_to_file(self):
        import tempfile
        from unittest import mock
        import convert
        with tempfile.TemporaryDirectory() as d, mock.patch.object(convert, "cache_dir", lambda: d):
            seen = []
            path = convert.report_blender_failure(["a", "Error: boom"], ["blender", "-b"], seen.append)
            self.assertEqual(open(path, encoding="utf-8").read(), "blender -b\n\na\nError: boom\n")
            self.assertEqual(seen[:2], ["a", "Error: boom"])
            self.assertIn(path, seen[-1])
            seen.clear()
            convert.report_blender_failure([], ["blender"], seen.append)
            self.assertIn("Blender", seen[0])  # nothing printed: hint instead of an empty log


if __name__ == "__main__":
    unittest.main()
