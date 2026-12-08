import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(__file__))

from unity_assets import (Clip, Controller, Curve, blend, condition_holds, discarded_tiles, fully_dissolved,
                          parse_unity_yaml, prefab_renderer_overrides, IF, IFNOT)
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


if __name__ == "__main__":
    unittest.main()
