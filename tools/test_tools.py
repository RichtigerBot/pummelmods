import json
import os
import sys
import tempfile
import unittest
import types

sys.path.insert(0, os.path.dirname(__file__))

from unity_assets import (Clip, Controller, Curve, blend, condition_holds, discarded_tiles, fully_dissolved,
                          parse_unity_yaml, prefab_renderer_overrides, decode_text, IF, IFNOT)
from vrm_patch import add_vrm, read_glb, vrm_bone_name, write_glb
from avatar_spec import pick, suffix_of
import toon_params as toon_mod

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

    def test_child_time_scale_plays_the_clip_backwards(self):
        # Tiramisu "Stitched Top" (A3C optimizer): a direct tree with a 1D toggle tree; both children are the same clip,
        # threshold 0 backwards (time scale -1: first key, off), threshold 1 forwards (last key, on)
        yaml_text = """%YAML 1.1
--- !u!91 &9100000
AnimatorController:
  m_AnimatorParameters:
  - m_Name: Top
    m_Type: 1
    m_DefaultFloat: 1
  - m_Name: Blend
    m_Type: 1
    m_DefaultFloat: 1
  m_AnimatorLayers:
  - m_Name: Toggles
    m_StateMachine: {fileID: 100}
--- !u!1107 &100
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 10}
--- !u!1102 &10
AnimatorState:
  m_Name: Direct
  m_Speed: 1
  m_Transitions: []
  m_Motion: {fileID: 205}
--- !u!206 &205
BlendTree:
  m_BlendType: 4
  m_Childs:
  - m_Motion: {fileID: 206}
    m_DirectBlendParameter: Blend
--- !u!206 &206
BlendTree:
  m_BlendType: 0
  m_BlendParameter: Top
  m_Childs:
  - m_Motion: {fileID: 7400000, guid: top, type: 2}
    m_Threshold: 0
    m_TimeScale: -1
  - m_Motion: {fileID: 7400000, guid: top, type: 2}
    m_Threshold: 1
    m_TimeScale: 1
"""
        top = Clip("top", [Curve("Top", "m_IsActive", [(0.0, 0.0), (0.0167, 1.0)])])
        ctrl = Controller(parse_unity_yaml(yaml_text), lambda g: top if g == "top" else None)
        self.assertEqual(ctrl.evaluate({})[("Top", "m_IsActive")], 1.0)
        self.assertEqual(ctrl.evaluate({"Top": 0})[("Top", "m_IsActive")], 0.0)

    def test_motion_time_reaches_clips_in_blendtree(self):
        # FERN "Eye L Hue": state with motion time (parameter EyeHue) plays a blend tree with one clip whose end
        # value darkens the eye completely. EyeHue = 0 must give the clip's start, not its end.
        yaml_text = """%YAML 1.1
--- !u!91 &9100000
AnimatorController:
  m_AnimatorParameters:
  - m_Name: EyeHue
    m_Type: 1
    m_DefaultFloat: 0
  m_AnimatorLayers:
  - m_Name: Eye
    m_StateMachine: {fileID: 100}
--- !u!1107 &100
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 10}
--- !u!1102 &10
AnimatorState:
  m_Name: Hue
  m_Speed: 1
  m_Transitions: []
  m_TimeParameterActive: 1
  m_TimeParameter: EyeHue
  m_Motion: {fileID: 206}
--- !u!206 &206
BlendTree:
  m_BlendType: 0
  m_BlendParameter: EyeHue
  m_Childs:
  - m_Motion: {fileID: 7400000, guid: eye, type: 2}
    m_Threshold: 0
"""
        eye = Clip("eye", [Curve("Body", "material._MainBrightness_EyeL", [(0.0, 0.0), (0.85, 2.0), (1.0, -1.0)])])
        ctrl = Controller(parse_unity_yaml(yaml_text), lambda g: eye if g == "eye" else None)
        self.assertEqual(ctrl.evaluate({})[("Body", "material._MainBrightness_EyeL")], 0.0)
        self.assertAlmostEqual(ctrl.evaluate({"EyeHue": 0.5})[("Body", "material._MainBrightness_EyeL")], 2 * 0.5 / 0.85, places=4)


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
    def test_emission_level(self):
        L = toon_mod.emission_level
        color, level = L([9.5, 9.5, 9.5, 1], 3)  # HDR white x3 (FERN tattoo): no longer hundreds
        self.assertEqual(color, [1.0, 1.0, 1.0, 1])
        self.assertAlmostEqual(level, toon_mod.EMISSION_CAP, places=3)
        color, level = L([4, 0.18, 0, 1], 2.5)  # HDR orange: hue kept, not clipped per channel
        self.assertEqual(color[:3], [1.0, 0.045, 0.0])
        self.assertLessEqual(level, toon_mod.EMISSION_CAP)
        self.assertAlmostEqual(L([1, 0, 0, 1], 0.5)[1], 0.5, delta=0.04)  # small values almost unchanged

    def test_read_guid_without_meta(self):
        from unity_assets import read_guid
        self.assertIsNone(read_guid("/does/not/exist.prefab.meta"))

    def test_standard_emission(self):
        # VRChat Mobile / Unity Standard: on via the _EMISSION keyword, HDR _EmissionColor x _EmissionMap
        tp = toon_mod.toon_params
        colors = {"_EmissionColor": (2.0, 1.0, 0.0, 1.0)}
        tex = {"_EmissionMap": "g1"}
        path = {"g1": "/em.png"}.get
        e = tp({}, colors, tex, None, path, keywords=frozenset({"_EMISSION"}))["emission"]
        self.assertEqual(len(e), 1)
        self.assertEqual(e[0]["map"], "/em.png")
        self.assertEqual(e[0]["color"][:3], [1.0, 0.5, 0.0])
        self.assertGreater(e[0]["strength"], 1.0)
        self.assertEqual(tp({}, colors, tex, None, path)["emission"], [])  # keyword off
        self.assertEqual(tp({}, {"_EmissionColor": (0, 0, 0, 1)}, tex, None, path,
                            keywords=frozenset({"_EMISSION"}))["emission"], [])  # black
        # Poiyomi: its own switch counts, not the keyword
        self.assertEqual(tp({"_EnableEmission": 0}, colors, tex, None, path,
                            keywords=frozenset({"_EMISSION"}))["emission"], [])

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
        # matcap 2 without intensity and 3 without blend amount stay (the menu may turn them on), but are invisible
        self.assertEqual([m["tex"] for m in res["matcap"]], ["/a/mc.png", None, None])
        self.assertEqual([m["tex"] for m in res["matcap"] if toon_mod.matcap_visible(m)], ["/a/mc.png"])
        self.assertEqual(res["emission"][0]["strength"], toon_mod.emission_level([1, 0, 0, 1], 3)[1])  # suffix wins
        self.assertEqual(res["emission"][0]["map"], "/a/em.png")
        self.assertEqual(res["outline"]["color"], [0.5, 0.5, 0.5, 1.0])
        self.assertNotIn("glitter", res)

    def test_rim_blend_mode(self):
        from toon_params import RIM_MODES, toon_params
        f = {"_EnableRimLighting": 1, "_RimPoiBlendMode": 2, "_EnableRim2Lighting": 1, "_Rim2Style": 2, "_Rim2BlendMode": 3}
        res = toon_params(f, {}, {}, None, lambda g: None)
        self.assertEqual([RIM_MODES[r["mode"]] for r in res["rim"]], ["multiply", "multiply"])  # Poiyomi and lilToon style
        f = {"_EnableRimLighting": 1, "_RimStyle": 1, "_RimPoiBlendMode": 2, "_EnableRim2Lighting": 1, "_RimPoi2BlendMode": 9}
        res = toon_params(f, {}, {}, None, lambda g: None)
        self.assertEqual([r["mode"] for r in res["rim"]], [0, 0])  # UTS2 adds; unknown value → add

    def test_lighting_modes(self):
        from toon_params import lighting, Props
        L = lambda f, c=None, t=None: lighting(Props(f, c or {}, t or {}, None, lambda g: g and f"/tex/{g}.png"))  # noqa: E731
        self.assertIsNone(L({}))                                         # not Poiyomi
        self.assertIsNone(L({"_LightingMode": 5, "_ShadowStrength": 1}))  # flat: the mod's global setting
        self.assertIsNone(L({"_LightingMode": 1, "_ShadowStrength": 0}))  # no strength
        r = L({"_LightingMode": 1, "_ShadowStrength": 0.5, "_ShadowBorder": 0.55, "_ShadowBlur": 0.85},
              {"_ShadowColor": (0.7, 0.7, 0.7, 1)})
        self.assertEqual((r["kind"], r["strength"], r["border"], r["blur"], r["color"]), ("toon", 0.5, 0.55, 0.85, [0.7, 0.7, 0.7, 1.0]))
        r = L({"_LightingMode": 0, "_ShadowStrength": 1, "_ShadowOffset": -0.2}, t={"_ToonRamp": "ramp"})
        self.assertEqual((r["kind"], r["tex"], r["offset"]), ("ramp", "/tex/ramp.png", -0.2))
        self.assertEqual(L({"_LightingMode": 0, "_ShadowStrength": 1})["kind"], "toon")  # ramp of the Poiyomi package missing
        self.assertIsNone(L({"_LightingMode": 4, "_ShadowStrength": 1}, {"_1st_ShadeColor": (1, 1, 1, 1)}))  # white: no shadow
        self.assertEqual(L({"_LightingMode": 2, "_ShadowStrength": 1, "_LightingWrappedWrap": 1})["wrap"], 1.0)
        self.assertEqual(L({"_LightingMode": 6, "_ShadowStrength": 1})["kind"], "lambert")
        self.assertIsNone(L({"_LightingMode": 8, "_ShadowStrength": 1}))  # SDF: not reproduced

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
        spec = {"meshes": {"Body": {"slots": {"Skin": {"toon": {"matcap": [{"tex": "/m.png", "mask": "/m.png", "replace": 1}]}}}}}}
        binary, n = add_toon(js, b"abc", spec, encode=lambda p, s: (b"PNGDATA", "image/png"))
        self.assertEqual(n, 2)
        self.assertEqual(len(js["images"]), 2)
        self.assertEqual(js["materials"][0]["extras"]["avatarSkinsToon"]["matcap"][0], {"tex": 1, "mask": 1, "replace": 1})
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

    def test_candidate_rank(self):
        from project_config import candidate_rank
        cands = [
            {"label": "GoAvatrCoat", "file": "/p/Assets/Synne/GoAvatar.unity", "blueprint": "avtr_go"},
            {"label": "Synne Quest", "file": "/p/Assets/Synne/Synne.unity", "blueprint": "avtr_q"},
            {"label": "Synne", "file": "/p/Assets/Synne/Synne.prefab", "blueprint": ""},
            {"label": "Synne", "file": "/p/Assets/Synne/Synne.unity", "blueprint": "avtr_pc"},
        ]
        order = [c["blueprint"] or "prefab" for c in sorted(cands, key=candidate_rank)]
        self.assertEqual(order, ["avtr_pc", "prefab", "avtr_q", "avtr_go"])
        # a project below a folder like "Samples" or "demo-work" must not turn every candidate into a demo
        for c in cands:
            c["file"] = c["file"].replace("/p/", "/home/x/sample-work/")
        order = [c["blueprint"] or "prefab" for c in sorted(cands, key=candidate_rank)]
        self.assertEqual(order, ["avtr_pc", "prefab", "avtr_q", "avtr_go"])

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
        # Valentina: avatar root saved inactive in the scene → its parts still count as active
        docs[1] = (1, {"m_Name": "Avatar", "m_IsActive": 0})
        up = Unpacked(docs, 1)
        self.assertEqual(up.names, {7: "Body"})
        self.assertEqual(up.inactive, ["Toy"])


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
        self.assertEqual(m["slots"]["Hoodie"], {"hidden": False, "tiles": [[1, 2]], "uv": 1, "hue": 0.25, "color": [1.0, 0.5, 0.5],
                                                  "adjust": [1.0, 0.0, 0.0], "alpha_mod": 0.0, "material": "", "decals": {}, "emissions": {},
                                                  "rgbmasks": {}, "matcaps": {}})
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

    def test_unity_numbered_bone_name(self):
        # Koda: a mesh is called "Head", so Unity's meta names the bone "Head 1"; the glb has bone and mesh "Head"
        human = dict(self._human(), Head="Head 1")
        nodes = [{"name": "Head", "mesh": 0}] + [{"name": b} for b in self._human().values() if b != "b_Head"]
        nodes.append({"name": "Head"})
        js = {"nodes": nodes}
        self.assertEqual(add_vrm(js, human, "x"), [])
        bones = {b["bone"]: b["node"] for b in js["extensions"]["VRM"]["humanoid"]["humanBones"]}
        self.assertEqual(bones["head"], len(nodes) - 1)  # the bone, not the mesh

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

    def test_triangle_budget(self):
        be = self._blender_export()
        kuroshi = {"Circle.012": 130130, "Circle.015": 101178, "Tail.011": 82638, "Text.003": 63712,
                   "Circle.016": 30236, "Eyes": 1500}
        r = be.triangle_budget(kuroshi, 280000)
        kept = {n: c * r.get(n, 1.0) for n, c in kuroshi.items()}
        self.assertLessEqual(sum(kept.values()), 280000)
        self.assertGreater(sum(kept.values()), 279000)         # not more than needed
        self.assertNotIn("Eyes", r)                              # small meshes stay
        self.assertNotIn("Circle.016", r)                        # below the cap, untouched
        self.assertLess(kept["Circle.012"], 130130)              # largest first
        self.assertAlmostEqual(kept["Circle.012"], kept["Circle.015"], delta=1)
        self.assertEqual(be.triangle_budget(kuroshi, 500000), {})   # already below
        # a mesh whose triangles mostly stay (shape keys) leaves more of the cut to the others
        f = be.triangle_budget(kuroshi, 280000, fixed={"Circle.012": 120000})
        kept_f = {n: c * f.get(n, 1.0) for n, c in kuroshi.items()}
        self.assertGreaterEqual(kept_f["Circle.012"], 120000 - 1)
        self.assertLessEqual(sum(kept_f.values()), 280000)
        self.assertLess(kept_f["Circle.015"], kept["Circle.015"])
        self.assertEqual(be.triangle_budget(kuroshi, 0), {})        # 0 = off
        floor = be.triangle_budget({"A": 100000, "B": 1000}, 5000)  # unreachable: minimum ratio
        self.assertAlmostEqual(floor["A"], be.MIN_RATIO)

    def test_remove_unused_slots(self):
        be = self._blender_export()

        class Mats(list):
            def pop(self, index):
                list.pop(self, index)
                for p in polys:  # like Blender: faces above the removed slot move down
                    if p.material_index > index:
                        p.material_index -= 1

        class Poly:
            def __init__(self, i):
                self.material_index = i

        polys = [Poly(1), Poly(3), Poly(1)]
        mesh = types.SimpleNamespace(materials=Mats(["a", "b", "c", "d", "e"]), polygons=polys)
        self.assertEqual(be.remove_unused_slots(types.SimpleNamespace(data=mesh)), 3)
        self.assertEqual(list(mesh.materials), ["b", "d"])
        self.assertEqual([p.material_index for p in polys], [0, 1, 0])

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


class ColorAdjustTests(unittest.TestCase):
    def _be(self):
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export
        return blender_export

    def test_values_from_material(self):
        from avatar_spec import color_adjust
        # Poiyomi 9: toggle on, animated (renamed) saturation wins
        f = {"_MainColorAdjustToggle": 1, "_Saturation_Body": -0.5, "_Saturation": 0, "_MainBrightness": 0.3, "_MainGamma": 1}
        self.assertEqual(color_adjust(f, "Body"), {"saturation": -0.5, "brightness": 0.3})
        # toggle off → nothing, even with values
        self.assertIsNone(color_adjust({"_MainColorAdjustToggle": 0, "_Saturation": 1}, None))
        # neutral → nothing
        self.assertIsNone(color_adjust({"_MainColorAdjustToggle": 1, "_Saturation": 0, "_MainBrightness": 0, "_MainGamma": 1}, None))
        # Poiyomi 7: no toggle, values count
        self.assertEqual(color_adjust({"_Saturation": 0.2, "_MainGamma": 2}, None), {"gamma": 2.0, "saturation": 0.2})

    def test_pixels(self):
        import numpy as np
        be = self._be()
        red = np.array([[1.0, 0.0, 0.0]], dtype=np.float32)
        grey = be.color_adjust_pixels(red, {"saturation": -1})
        self.assertAlmostEqual(float(grey[0, 0]), float(grey[0, 1]), places=4)   # fully desaturated
        self.assertAlmostEqual(float(grey[0, 1]), float(grey[0, 2]), places=4)
        mid = np.array([[0.5, 0.5, 0.5]], dtype=np.float32)
        brighter = be.color_adjust_pixels(mid, {"brightness": 0.3})
        lin = be.srgb_to_linear(np.float32(0.5)) * 1.3
        self.assertAlmostEqual(float(brighter[0, 0]), float(be.linear_to_srgb(lin)), places=4)
        self.assertAlmostEqual(float(be.color_adjust_pixels(np.ones((1, 3), np.float32), {"brightness": 1})[0, 0]), 1.0, places=4)
        self.assertLess(float(be.color_adjust_pixels(mid, {"gamma": 2})[0, 0]), 0.5)     # gamma > 1 darkens
        # mask channel G = 0 switches brightness off for that pixel
        mask = np.array([[1, 0, 1, 1], [1, 1, 1, 1]], dtype=np.float32)
        two = be.color_adjust_pixels(np.vstack([mid, mid]), {"brightness": 0.3}, mask)
        self.assertAlmostEqual(float(two[0, 0]), 0.5, places=4)
        self.assertGreater(float(two[1, 0]), 0.5)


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
        self.assertEqual(len(res), 3)  # the faded one stays (alpha 0): the menu may fade it in
        d0, d1, d3 = res
        self.assertEqual((d1["index"], d1["alpha"], d3["index"]), (1, 0, 3))
        be = self._be()
        self.assertEqual([d["index"] for d in be.visible_decals({"decals": res})], [0, 3])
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

    def test_shader_geometry_matches_the_bake(self):
        import numpy as np
        from toon_params import decal_geometry
        be = self._be()
        d = {"position": [0.4, 0.6], "scale": [0.5, 0.25], "rotation": 30, "side": [0.05, 0.1, 0.0, 0.02]}
        u, v = np.array([0.3, 0.45, 0.7]), np.array([0.5, 0.62, 0.4])
        want = be.decal_uv(u, v, d)
        rect, rot = decal_geometry(d)
        x, y = u - rot[0], v - rot[1]  # what the shader does
        ru, rv = x * rot[2] - y * rot[3] + rot[0], x * rot[3] + y * rot[2] + rot[1]
        got = ((ru - rect[0]) / (rect[2] - rect[0]), (rv - rect[1]) / (rect[3] - rect[1]))
        np.testing.assert_allclose(got, want, atol=1e-5)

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

    def test_hidden_by_cutoff_exports_a_visible_cutoff(self):
        from toon_params import Props, alpha
        # FERN jacket: hidden by default with 1.001; the menu switches the slot on, so it must not stay clipped
        p = Props({"_Mode": 1, "_Cutoff": 0.4, "_Cutoff_Jacket": 1.001}, {}, {}, "Jacket", lambda g: None)
        self.assertEqual(alpha(p, {})["alpha_cutoff"], 0.4)
        self.assertEqual(self._alpha({"_Mode": 1, "_Cutoff": 1.001})["alpha_cutoff"], 0.5)
        self.assertEqual(self._alpha({"_Mode": 1, "_Cutoff": 0.7})["alpha_cutoff"], 0.7)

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


EXCLUSIVE_CONTROLLER = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!91 &9100000
AnimatorController:
  m_AnimatorParameters:
  - m_Name: Hoodie
    m_Type: 4
    m_DefaultBool: 1
  - m_Name: Shirt
    m_Type: 4
    m_DefaultBool: 0
  m_AnimatorLayers:
  - m_Name: Hoodie
    m_StateMachine: {fileID: 300}
  - m_Name: Shirt
    m_StateMachine: {fileID: 400}
--- !u!1107 &300
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 3000}
--- !u!1102 &3000
AnimatorState:
  m_Name: New State
  m_Speed: 1
  m_Transitions:
  - {fileID: 3001}
  - {fileID: 3002}
  m_Motion: {fileID: 0}
--- !u!1101 &3001
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 3006}
--- !u!1101 &3002
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 3005}
--- !u!1102 &3005
AnimatorState:
  m_Name: True
  m_Speed: -1
  m_Transitions:
  - {fileID: 3003}
  m_Motion: {fileID: 7400000, guid: hoodie, type: 2}
--- !u!1101 &3003
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 3006}
--- !u!1102 &3006
AnimatorState:
  m_Name: False
  m_Speed: 1
  m_Transitions:
  - {fileID: 3004}
  m_StateMachineBehaviours:
  - {fileID: 3009}
  m_Motion: {fileID: 7400000, guid: hoodie, type: 2}
--- !u!1101 &3004
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Hoodie
    m_EventTreshold: 0
  m_DstState: {fileID: 3005}
--- !u!114 &3009
MonoBehaviour:
  parameters:
  - type: 0
    name: Shirt
    value: 0
--- !u!1107 &400
AnimatorStateMachine:
  m_AnyStateTransitions: []
  m_EntryTransitions: []
  m_DefaultState: {fileID: 4000}
--- !u!1102 &4000
AnimatorState:
  m_Name: New State
  m_Speed: 1
  m_Transitions:
  - {fileID: 4001}
  - {fileID: 4002}
  m_Motion: {fileID: 0}
--- !u!1101 &4001
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Shirt
    m_EventTreshold: 0
  m_DstState: {fileID: 4006}
--- !u!1101 &4002
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Shirt
    m_EventTreshold: 0
  m_DstState: {fileID: 4005}
--- !u!1102 &4005
AnimatorState:
  m_Name: True
  m_Speed: -1
  m_Transitions:
  - {fileID: 4003}
  m_Motion: {fileID: 7400000, guid: shirt, type: 2}
--- !u!1101 &4003
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 1
    m_ConditionEvent: Shirt
    m_EventTreshold: 0
  m_DstState: {fileID: 4006}
--- !u!1102 &4006
AnimatorState:
  m_Name: False
  m_Speed: 1
  m_Transitions:
  - {fileID: 4004}
  m_StateMachineBehaviours:
  - {fileID: 4009}
  m_Motion: {fileID: 7400000, guid: shirt, type: 2}
--- !u!1101 &4004
AnimatorStateTransition:
  m_Conditions:
  - m_ConditionMode: 2
    m_ConditionEvent: Shirt
    m_EventTreshold: 0
  m_DstState: {fileID: 4005}
--- !u!114 &4009
MonoBehaviour:
  parameters:
  - type: 0
    name: Hoodie
    value: 0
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
        self.assertFalse(fully_dissolved({"_DissolveAlpha": 1}, masked=True))  # Astrid: only the feet
        self.assertFalse(fully_dissolved({"_DissolveAlpha": 1, "_EnableDissolve": 0}))
        self.assertTrue(fully_dissolved({"_DissolveAlpha_Shirt": 1, "_EnableDissolve": 1}))

    def test_cutoff_above_one_hides(self):
        from avatar_spec import fully_clipped
        # FERN: each top has its own renamed cutoff; 1.001 hides, the plain _Cutoff copy does not count
        self.assertTrue(fully_clipped({"_Mode": 1, "_Cutoff": 0.5, "_Cutoff_TShirt": 1.001}, "TShirt"))
        self.assertFalse(fully_clipped({"_Mode": 1, "_Cutoff": 1.001, "_Cutoff_TubeTop": 0.687}, "TubeTop"))
        self.assertFalse(fully_clipped({"_Mode": 0, "_Cutoff": 1.001}, None))  # opaque: no clipping
        self.assertFalse(fully_clipped({"_Mode": 1, "_Cutoff": 1.0}, None))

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


class UnityPackageTests(unittest.TestCase):
    SDK = "a" * 32       # script of a known package, since 3.7.0
    FURY = "b" * 32      # script of a known package, in every version
    UNKNOWN = "c" * 32   # script nobody knows
    TEX = "d" * 32       # texture that is not in the package
    MAT_G = "1" * 32
    SHADER_G = "2" * 32

    @staticmethod
    def make_package(path, entries):
        """entries: list of (guid, pathname, asset bytes or None, meta bytes or None)."""
        import io
        import tarfile
        with tarfile.open(path, "w:gz") as t:
            def add(name, data):
                ti = tarfile.TarInfo(name)
                ti.size = len(data)
                t.addfile(ti, io.BytesIO(data))
            for g, pathname, asset, meta in entries:
                add(f"{g}/pathname", pathname.encode())
                if asset is not None:
                    add(f"{g}/asset", asset)
                if meta is not None:
                    add(f"{g}/asset.meta", meta)

    def table(self):
        return {"packages": {"com.vrchat.base": {"name": "VRChat SDK - Base", "versions": ["3.5.0", "3.7.0"]},
                             "com.vrcfury.vrcfury": {"name": "VRCFury", "versions": ["1.1"]}},
                "guids": {self.SDK: ["com.vrchat.base", "3.7.0"], self.FURY: ["com.vrcfury.vrcfury", ""]}}

    def sample(self, d):
        mat = (f"%YAML 1.1\n--- !u!21 &2100000\nMaterial:\n  m_Shader: {{fileID: 4800000, guid: {self.SHADER_G}, type: 3}}\n"
               f"  m_SavedProperties:\n    m_TexEnvs:\n    - _MainTex:\n        m_Texture: {{fileID: 2800000, guid: {self.TEX}, type: 3}}\n").encode()
        prefab = (f"%YAML 1.1\n--- !u!114 &1\nMonoBehaviour:\n  m_Script: {{fileID: 11500000, guid: {self.SDK}, type: 3}}\n"
                  f"--- !u!114 &2\nMonoBehaviour:\n  m_Script: {{fileID: 11500000, guid: {self.FURY}, type: 3}}\n"
                  f"--- !u!114 &3\nMonoBehaviour:\n  m_Script: {{fileID: 11500000, guid: {self.UNKNOWN}, type: 3}}\n"
                  f"  unityVersion: 2022.3.22f1\n").encode()
        shader = b'Shader "Hidden/Locked/.poiyomi/Poiyomi Toon/x"\n{ Properties { shader_master_label ("Poiyomi 9.2.79", Float) = 0 } }\n'
        meta = lambda g: f"fileFormatVersion: 2\nguid: {g}\n".encode()  # noqa: E731
        pkg = os.path.join(d, "test.unitypackage")
        self.make_package(pkg, [
            (self.MAT_G, "Assets/Model/Body.mat", mat, meta(self.MAT_G)),
            ("3" * 32, "Assets/Model/Avatar.prefab", prefab, meta("3" * 32)),
            (self.SHADER_G, "Assets/Model/Locked/Poiyomi Toon.shader", shader, meta(self.SHADER_G)),
            ("4" * 32, "Assets/Model", None, meta("4" * 32)),
            ("5" * 32, "../evil.txt", b"x", None),
            ("6" * 32, "Assets/../../evil2.txt", b"x", None),
            ("7" * 32, "/etc/evil3", b"x", None),
            ("8" * 32, "C:/evil4", b"x", None),
        ])
        return pkg

    def test_safe_relpath(self):
        from unitypackage import safe_relpath
        self.assertEqual(safe_relpath("Assets/A/b.mat"), "Assets/A/b.mat")
        self.assertEqual(safe_relpath("Assets\\A\\.\\b.mat"), "Assets/A/b.mat")
        for bad in ("../x", "Assets/../../x", "/etc/passwd", "C:/x", "Other/x", ""):
            self.assertIsNone(safe_relpath(bad), bad)

    def test_extract_is_safe_and_reused(self):
        import tempfile
        from unitypackage import MARKER, extract
        with tempfile.TemporaryDirectory() as d:
            pkg = self.sample(d)
            dest = os.path.join(d, "work", "pkg")
            extract([pkg], dest, log=lambda *_: None)
            self.assertTrue(os.path.isfile(os.path.join(dest, "Assets", "Model", "Body.mat")))
            self.assertTrue(os.path.isfile(os.path.join(dest, "Assets", "Model", "Body.mat.meta")))
            self.assertTrue(os.path.isdir(os.path.join(dest, "ProjectSettings")))
            found = [os.path.join(r, f) for r, _, fs in os.walk(d) for f in fs if "evil" in f]
            self.assertEqual(found, [])
            # same package again: kept, not unpacked a second time
            stamp = os.path.join(dest, "keep")
            open(stamp, "w").close()
            extract([pkg], dest, log=lambda *_: None)
            self.assertTrue(os.path.exists(stamp))
            self.assertTrue(os.path.exists(os.path.join(dest, MARKER)))

    def test_dependencies_and_report(self):
        import tempfile
        from unitypackage import dependencies, extract, format_report
        with tempfile.TemporaryDirectory() as d:
            root = extract([self.sample(d)], os.path.join(d, "w"), log=lambda *_: None)
            r = dependencies(root, self.table())
        self.assertEqual(r["unity"], "2022.3.22f1")
        by = {p["id"]: p for p in r["packages"]}
        self.assertEqual(set(by), {"com.vrchat.base", "com.vrcfury.vrcfury", "com.poiyomi.toon"})
        self.assertEqual(by["com.vrchat.base"]["min_version"], "3.7.0")
        self.assertEqual(by["com.vrcfury.vrcfury"]["min_version"], "")
        self.assertEqual(by["com.poiyomi.toon"]["locked_versions"], ["9.2.79"])
        self.assertEqual((r["unknown_scripts"], r["unknown_shaders"], r["missing_textures"]), (1, 0, 1))
        text = format_report(r)
        self.assertIn("Unity 2022.3.22f1", text)
        self.assertIn("VRChat SDK - Base (com.vrchat.base): at least 3.7.0", text)
        self.assertIn("1 script(s) of unknown packages", text)

    def test_build_table_since(self):
        import json
        import tempfile
        from unitypackage import build_table
        with tempfile.TemporaryDirectory() as d:
            dirs = []
            for ver, guids in (("3.5.0", ["e" * 32]), ("3.7.0", ["e" * 32, "f" * 32]), ("3.10.1", ["e" * 32, "f" * 32])):
                p = os.path.join(d, ver)
                os.makedirs(os.path.join(p, "Runtime"))
                with open(os.path.join(p, "package.json"), "w") as f:
                    json.dump({"name": "com.vrchat.base", "version": ver, "displayName": "Base"}, f)
                for i, g in enumerate(guids):
                    with open(os.path.join(p, "Runtime", f"S{i}.cs.meta"), "w") as f:
                        f.write(f"guid: {g}\n")
                dirs.append(p)
            ignored = os.path.join(d, "worlds")
            os.makedirs(ignored)
            with open(os.path.join(ignored, "package.json"), "w") as f:
                json.dump({"name": "com.vrchat.worlds", "version": "1.0"}, f)
            t = build_table(dirs + [ignored])
        self.assertEqual(t["guids"]["e" * 32], ["com.vrchat.base", ""])
        self.assertEqual(t["guids"]["f" * 32], ["com.vrchat.base", "3.7.0"])  # 3.10.1 > 3.7.0 numerically
        self.assertEqual(t["packages"]["com.vrchat.base"]["versions"], ["3.5.0", "3.7.0", "3.10.1"])
        self.assertNotIn("com.vrchat.worlds", t["packages"])

    def test_numeric_names_stay_text(self):
        docs = parse_unity_yaml("%YAML 1.1\n--- !u!21 &2100000\nMaterial:\n  m_Name: 1\n"
                                "--- !u!91 &9100000\nAnimatorController:\n  m_Name: 2.5\n  m_AnimatorParameters:\n"
                                "  - m_Name: 3\n    m_Type: 4\n    m_DefaultBool: 1\n")
        self.assertEqual(docs[2100000][1]["m_Name"], "1")
        self.assertEqual(docs[9100000][1]["m_Name"], "2.5")

    def test_exact_avatar_name_first(self):
        from project_config import filter_candidates
        cands = [{"label": n, "file": "/x/FERN Open Me.unity"} for n in ("FERN Winter (NO SPS-PP)", "FERN (NO SPS-PP)", "FERN Winter", "FERN")]
        self.assertEqual([c["label"] for c in filter_candidates(cands, "fern")][0], "FERN")
        self.assertEqual([c["label"] for c in filter_candidates(cands, "Winter")], ["FERN Winter (NO SPS-PP)", "FERN Winter"])
        self.assertEqual(len(filter_candidates(cands, "Open Me")), 4)  # file name still matches

    def test_real_table_loads(self):
        from unitypackage import load_table
        t = load_table()
        self.assertIn("com.vrchat.avatars", t["packages"])
        self.assertTrue(all(len(v) == 2 for v in t["guids"].values()))


class VrcFuryTests(unittest.TestCase):
    FBX = "f" * 32
    CTRL = "c" * 32
    VF = "d9e94e501a2d4c95bff3d5601013d923"

    def _project(self, d):
        """Avatar prefab = instance of an FBX; added child "Toggles" with a VRCFury toggle and a full controller."""
        os.makedirs(os.path.join(d, "Assets"))
        meta = lambda g: f"fileFormatVersion: 2\nguid: {g}\n"  # noqa: E731
        for name, g, body in (("Avatar.fbx", self.FBX, "x"), ("FX.controller", self.CTRL, "%YAML 1.1\n")):
            with open(os.path.join(d, "Assets", name), "w") as f:
                f.write(body)
            with open(os.path.join(d, "Assets", name + ".meta"), "w") as f:
                f.write(meta(g))
        prefab = f"""%YAML 1.1
--- !u!1001 &100
PrefabInstance:
  m_Modification:
    m_TransformParent: {{fileID: 0}}
    m_Modifications:
    - target: {{fileID: 900, guid: {self.FBX}, type: 3}}
      propertyPath: m_LocalPosition.x
      value: 0
    - target: {{fileID: 901, guid: {self.FBX}, type: 3}}
      propertyPath: m_IsActive
      value: 0
  m_SourcePrefab: {{fileID: 100100000, guid: {self.FBX}, type: 3}}
--- !u!4 &101 stripped
Transform:
  m_CorrespondingSourceObject: {{fileID: 900, guid: {self.FBX}, type: 3}}
  m_PrefabInstance: {{fileID: 100}}
--- !u!1 &102 stripped
GameObject:
  m_CorrespondingSourceObject: {{fileID: 901, guid: {self.FBX}, type: 3}}
  m_PrefabInstance: {{fileID: 100}}
--- !u!137 &103 stripped
SkinnedMeshRenderer:
  m_CorrespondingSourceObject: {{fileID: 950, guid: {self.FBX}, type: 3}}
  m_PrefabInstance: {{fileID: 100}}
  m_GameObject: {{fileID: 102}}
--- !u!1 &200
GameObject:
  m_Name: Toggles
  m_IsActive: 1
--- !u!4 &201
Transform:
  m_GameObject: {{fileID: 200}}
  m_Father: {{fileID: 101}}
  m_Children: []
--- !u!114 &202
MonoBehaviour:
  m_GameObject: {{fileID: 200}}
  m_Script: {{fileID: 11500000, guid: {self.VF}, type: 3}}
  content:
    rid: 1
  references:
    version: 2
    RefIds:
    - rid: 1
      type: {{class: Toggle, ns: VF.Model.Feature, asm: VRCFury}}
      data:
        name: Clothes/Jacket
        state:
          actions:
          - rid: 2
          - rid: 3
        slider: 0
        defaultOn: 0
        useGlobalParam: 0
    - rid: 2
      type: {{class: ObjectToggleAction, ns: VF.Model.StateAction, asm: VRCFury}}
      data:
        obj: {{fileID: 102}}
        mode: 0
    - rid: 3
      type: {{class: BlendShapeAction, ns: VF.Model.StateAction, asm: VRCFury}}
      data:
        blendShape: Shrink
        blendShapeValue: 100
        renderer: {{fileID: 0}}
        allRenderers: 1
--- !u!114 &203
MonoBehaviour:
  m_GameObject: {{fileID: 200}}
  m_Script: {{fileID: 11500000, guid: {self.VF}, type: 3}}
  content:
    rid: 5
  references:
    version: 2
    RefIds:
    - rid: 5
      type: {{class: FullController, ns: VF.Model.Feature, asm: VRCFury}}
      data:
        controllers:
        - controller:
            id: {self.CTRL}|Assets/FX.controller
            objRef: {{fileID: 9100000, guid: {self.CTRL}, type: 2}}
          type: 5
        - controller:
            objRef: {{fileID: 9100000, guid: {self.CTRL}, type: 2}}
          type: 0
        menus: []
        prms: []
        globalParams:
        - Glow
        rootObjOverride: {{fileID: 0}}
        rewriteBindings:
        - from: Old
          to: New
          delete: 0
--- !u!114 &204
MonoBehaviour:
  m_GameObject: {{fileID: 200}}
  m_Script: {{fileID: 11500000, guid: {self.VF}, type: 3}}
  content:
    rid: 7
  references:
    version: 2
    RefIds:
    - rid: 7
      type: {{class: ArmatureLink, ns: VF.Model.Feature, asm: VRCFury}}
      data:
        propBone: {{fileID: 200}}
        linkTo:
        - useBone: 1
          bone: 10
          useObj: 0
          obj: {{fileID: 0}}
        removeBoneSuffix: _Hat
"""
        with open(os.path.join(d, "Assets", "Avatar.prefab"), "w") as f:
            f.write(prefab)
        return os.path.join(d, "Assets", "Avatar.prefab")

    def test_collect_from_prefab_instance(self):
        import tempfile
        from project_config import Project
        from vrcfury import Walker, collect
        with tempfile.TemporaryDirectory() as d:
            path = self._project(d)
            pr = Project(d)
            # the jacket object is known only through its renderer, which the converter matched to the mesh
            w = Walker(pr, renderer_mesh={(self.FBX, 950): "Jacket"})
            vf = collect(w, path, 100, None, log=lambda *a: None)
        t, = vf["toggles"]
        self.assertEqual((t["name"], t["param"], t["default"], t["slider"]), ("Clothes/Jacket", "VRCFury: Clothes/Jacket", 0.0, False))
        self.assertEqual(t["actions"][0], {"type": "object", "path": "Jacket", "mode": "on", "active": True})
        self.assertEqual(t["actions"][1]["type"], "blendshape")
        c, = vf["controllers"]
        self.assertEqual(c["root"], "Toggles")
        self.assertEqual([os.path.basename(p) for p in c["fx"]], ["FX.controller"])  # only the FX layer
        self.assertEqual(c["global"], ["Glow"])
        self.assertEqual(c["rewrite"], [["Old", "New", False]])
        self.assertEqual(vf["links"], [{"owner": "Toggles", "prop_bone": "Toggles", "targets": [{"human": "Head"}], "suffix": "_Hat"}])
        # switched off in the instance: the object's own state, for visibility checks along the path
        self.assertIs(w.own_active["Jacket"], False)
        self.assertIs(w.own_active["Toggles"], True)
        self.assertEqual([os.path.basename(i["fbx"]) for i in w.fbx_instances], ["Avatar.fbx"])

    def test_evaluate_default_and_chosen(self):
        import vrcfury
        vf = {"toggles": [
            {"name": "Jacket", "param": "VRCFury: Jacket", "slider": False, "default": 0.0, "actions": [
                {"type": "object", "path": "Jacket", "mode": "on", "active": True},
                {"type": "blendshape", "renderer": None, "name": "Shrink", "value": 100.0}]},
            {"name": "Bare", "param": "VRCFury: Bare", "slider": False, "default": 0.0, "actions": [
                {"type": "object", "path": "Socks", "mode": "off", "active": True},
                {"type": "fxfloat", "name": "Glow", "value": 1.0}]},
            {"name": "Hue", "param": "VRCFury: Hue", "slider": True, "default": 0.25, "actions": [
                {"type": "material", "renderer": "Body", "prop": "_MainHueShift", "ptype": 0, "value": 1.0}]},
        ], "controllers": []}
        ev = lambda p: vrcfury.evaluate(vf, p, ["Body", "Jacket"], None, None, lambda p: [])  # noqa: E731
        v = ev({})
        self.assertEqual(v[("Jacket", "m_IsActive")], 0.0)   # turned on by a toggle that is off -> off
        self.assertEqual(v[("Socks", "m_IsActive")], 1.0)    # turned off by a toggle that is off -> on
        self.assertNotIn(("Body", "blendShape.Shrink"), v)    # off: scene value stays
        self.assertEqual(v[("Body", "material._MainHueShift")], 0.25)  # slider blends from 0
        v = ev({"VRCFury: Jacket": 1, "VRCFury: Bare": 1})
        self.assertEqual(v[("Jacket", "m_IsActive")], 1.0)
        self.assertEqual(v[("Socks", "m_IsActive")], 0.0)
        self.assertEqual(v[("Body", "blendShape.Shrink")], 100.0)
        self.assertEqual(vrcfury.fx_params(vf, {"VRCFury: Bare": 1}), {"Glow": 1.0})

    def test_full_controller_paths_and_params(self):
        import vrcfury
        seen = {}

        class Ctrl:
            def evaluate(self, p):
                seen.update(p)
                return {("Old/Coat", "m_IsActive"): 0.0, ("Gone", "m_IsActive"): 0.0, ("", "m_Enabled"): 1.0}
        vf = {"toggles": [], "controllers": [{"root": "Kit", "fx": ["fx"], "menus": [], "params": ["p"], "global": ["Glow"],
                                              "rewrite": [["Old", "New", False], ["Gone", "", True]]}]}
        own = [{"name": "Coat", "type": "bool", "default": 1.0}]
        v = vrcfury.evaluate(vf, {"Glow": 1.0, "Other": 1.0, "Coat": 0.0}, [], lambda p: Ctrl(), None, lambda p: own)
        self.assertEqual(v, {("Kit/New/Coat", "m_IsActive"): 0.0, ("Kit", "m_Enabled"): 1.0})
        self.assertEqual(seen, {"Coat": 0.0, "Glow": 1.0})  # own defaults, chosen value, global; not "Other"

    def test_nested_mesh_path_matches(self):
        from avatar_spec import mesh_active, on_mesh
        from avatar_spec import blender_alias
        self.assertEqual(blender_alias("Body.001", ["Body.001", "Top.001"]), "Body")
        self.assertIsNone(blender_alias("Body.001", ["Body", "Body.001"]))  # a real "Body" exists
        self.assertIsNone(blender_alias("Body", ["Body"]))
        self.assertFalse(mesh_active({("Body", "m_IsActive"): 0.0}, "Body.001", alias="Body"))
        self.assertTrue(on_mesh("Kit/Jacket", "Jacket"))
        self.assertFalse(on_mesh("Kit/MyJacket", "Jacket"))
        self.assertFalse(mesh_active({("Kit/Jacket", "m_IsActive"): 0.0}, "Jacket"))
        # Mika: a spring joint prop (own FBX) has a child "Body" that the FX switches off; the avatar's Body stays
        anim = {("Springjoint L/BadRomance-Springjoint/Body", "m_IsActive"): 0.0}
        self.assertTrue(mesh_active(anim, "Body", ["Springjoint L/BadRomance-Springjoint"]))
        self.assertFalse(mesh_active(anim, "Body"))
        self.assertFalse(on_mesh("Springjoint L/BadRomance-Springjoint/Body", "Body", ["Springjoint L/BadRomance-Springjoint"]))

    def test_renamed_object_is_an_alias(self):
        # Kuroshi: the scene renames the FBX object "H - Hair" to "Hair 1"; the hair animations use "Hair 1"
        from avatar_spec import mesh_active, mesh_aliases, on_mesh_or_alias
        from project_config import Overrides
        renderers = {"H - Hair": {"object_name": "Hair 1"}, "Body": {}, "Top": {"object_name": "Body"}}
        self.assertEqual(mesh_aliases("H - Hair", renderers), ("Hair 1",))
        self.assertEqual(mesh_aliases("Top", renderers), ())  # never another mesh's name
        self.assertTrue(on_mesh_or_alias("Hair 1", "H - Hair", mesh_aliases("H - Hair", renderers)))
        self.assertFalse(mesh_active({("Hair 1", "m_IsActive"): 0.0}, "H - Hair", alias=("Hair 1",)))
        inner, outer = Overrides(), Overrides()
        inner.names, outer.names = {5: "Hair"}, {5: "Hair 1"}
        inner.merge(outer)
        self.assertEqual(inner.names, {5: "Hair 1"})  # the outer level (scene) wins


class ExpressionTests(unittest.TestCase):
    MENU = [
        {"label": "Horns", "param": "Horns", "value": 1, "kind": "toggle"},
        {"label": "Outfit / Jacket", "param": "Outfit", "value": 1, "kind": "toggle"},
        {"label": "Outfit / Dress", "param": "Outfit", "value": 2, "kind": "toggle"},
        {"label": "Hue", "param": "Hue", "value": 0, "kind": "radial"},
        {"label": "Nothing", "param": "Nothing", "value": 1, "kind": "toggle"},
    ]

    @staticmethod
    def state(p):
        def slot(hidden, hue=0.0):
            return {"hidden": hidden, "tiles": [], "uv": 0, "hue": hue, "color": [1, 1, 1]}
        outfit = p.get("Outfit", 0)
        skin = slot(False, 0.2 if outfit == 2 else 0.0)
        skin["tiles"] = [[0, 1]] if outfit == 1 else []
        body = {"slots": {"Horn": slot(not p.get("Horns", 1)), "Skin": skin},
                "shapesByName": {"Breast_small": 100.0 if outfit == 1 else 0.0}, "shapesByIndex": {}}
        return {"meshes": {"Body": body, "Jacket": {"slots": {}, "shapesByName": {}, "shapesByIndex": {}}},
                "remove": [] if outfit == 1 else ["Jacket"]}

    def test_embedded_fbx_material_is_not_a_material_file(self):
        from project_config import mat_file
        self.assertEqual(mat_file("A/Skin.mat"), "A/Skin.mat")
        self.assertEqual(mat_file("A/Skin.MAT"), "A/Skin.MAT")
        self.assertIsNone(mat_file("MODEL STUFF/Tiramisu.fbx"))  # slot uses the material inside the FBX
        self.assertIsNone(mat_file(None))

    def test_same_named_choices_use_the_parameter(self):
        import expressions
        menu = [{"label": "Clothes / Upper / Shirt", "param": "Tops", "value": 1, "kind": "toggle"},
                {"label": "Clothes / Upper / None", "param": "Tops", "value": 2, "kind": "toggle"},
                {"label": "Clothes / Upper / Jacket", "param": "Upper", "value": 1, "kind": "toggle"},
                {"label": "Clothes / Upper / Sweater", "param": "Upper", "value": 2, "kind": "toggle"}]
        ctrls, _ = expressions.controls(menu, {})
        self.assertEqual([(c["path"], c["name"]) for c in ctrls], [("Clothes", "Tops"), ("Clothes", "Upper")])

    def test_controls_group_by_param(self):
        import expressions
        ctrls, skipped = expressions.controls(self.MENU, {"Horns": 1, "Outfit": 0})
        horns, outfit, hue, nothing = ctrls  # menu order
        self.assertEqual((horns["kind"], horns["values"], horns["default"]), ("toggle", [0.0, 1.0], 1))
        self.assertEqual((outfit["kind"], outfit["name"], outfit["values"], outfit["options"], outfit["default"]),
                         ("choice", "Outfit", [0.0, 1.0, 2.0], ["–", "Jacket", "Dress"], 0))
        self.assertEqual(nothing["default"], 0)
        self.assertEqual(skipped, [])

    def test_radial_becomes_a_slider(self):
        import expressions
        menu = [{"label": "Body / Chest", "param": "Chest", "value": 1, "kind": "radial"},
                {"label": "Body / Chest again", "param": "Chest", "value": 1, "kind": "radial"},
                {"label": "Presets / Cute", "param": "Preset", "value": 1, "kind": "button"}]
        ctrls, skipped = expressions.controls(menu, {"Chest": 0.3})
        self.assertEqual(ctrls, [{"name": "Chest", "path": "Body", "param": "Chest", "kind": "radial",
                                  "values": [0.0, 0.25, 0.5, 0.75, 1.0], "options": [], "default": 30, "icon": None}])
        self.assertEqual(skipped, ["Presets / Cute (button)"])

        def state(p):  # blendshape follows the parameter, a part appears from 0.5 on
            x = p["Chest"]
            return {"meshes": {"Body": {"slots": {"Big": {"hidden": x < 0.5, "tiles": [], "uv": 0, "hue": 0, "color": [1, 1, 1]}},
                                        "shapesByName": {"Chest": 100 * x}, "shapesByIndex": {}}}, "remove": []}
        t = expressions.table(menu, {"Chest": 0.3}, lambda o: state(dict({"Chest": 0.3}, **o)), log=lambda *_: None)
        effs = t["controls"][0]["effects"]
        self.assertEqual([e["shapes"]["Body"]["Chest"] for e in effs], [0.0, 25.0, 50.0, 75.0, 100.0])
        self.assertEqual([e["slots"]["Body"]["Big"] for e in effs], [False, False, True, True, True])

    def test_table_effects(self):
        import expressions
        params = {"Horns": 1, "Outfit": 0}
        log = []
        t = expressions.table(self.MENU, params, lambda o: self.state(dict(params, **o)), log=log.append)
        horns, outfit = t["controls"]  # "Nothing" has no effect and is left out
        self.assertEqual(horns["effects"], [{"slots": {"Body": {"Horn": False}}}, {"slots": {"Body": {"Horn": True}}}])
        # every value sets everything any value touches, so switching back restores the baseline
        # switchable UV tiles become slots of their own
        plain = {"Body": {"Skin": {"hue": 0.0}}}  # only the hue changes between the values
        self.assertEqual(outfit["effects"][0], {"meshes": {"Jacket": False}, "shapes": {"Body": {"Breast_small": 0.0}},
                                                "slots": {"Body": {"Skin#t0_1": True}}, "colors": plain})
        self.assertEqual(outfit["effects"][1], {"meshes": {"Jacket": True}, "shapes": {"Body": {"Breast_small": 100.0}},
                                                "slots": {"Body": {"Skin#t0_1": False}}, "colors": plain})
        self.assertEqual(t["split"], {"Body": {"Skin": {"uv": 0, "tiles": [[0, 1]]}}})
        # hue change on Dress: switched at runtime by the shader
        self.assertEqual(outfit["effects"][2]["colors"]["Body"]["Skin"]["hue"], 0.2)
        self.assertNotIn("partial", outfit)
        self.assertTrue(any("Nothing (no effect)" in l for l in log))

    def test_colour_runs_in_the_shader(self):
        import expressions
        from blender_export import expression_needs, runtime_color_slot
        from vrm_patch import add_color_defaults
        expr = {"controls": [{"effects": [{"colors": {"Hair": {"H": {"hue": 0.0, "tint": [1, 1, 1], "adjust": [1, -1, -0.85]}}}},
                                          {"colors": {"Hair": {"H": {"hue": 0.5, "tint": [1, 1, 1], "adjust": [1, 0, 0]}}}}]}]}
        self.assertEqual(expression_needs({"expressions": expr})["colors"], {"Hair": {"H"}})
        s = {"hue_shift": 0.3, "color": [1, 0.5, 0.5, 0.8], "color_adjust": {"saturation": -1.0}, "texture": "x.png",
             "alpha_mod": -0.525}
        self.assertEqual(runtime_color_slot(s), {"hue_shift": 0.0, "color": [1.0, 1.0, 1.0, 0.8], "color_adjust": None,
                                                 "texture": "x.png", "alpha_mod": None})  # nothing baked
        js = {"materials": [{"name": "Hair_H"}, {"name": "Hair_H#t0_1"}, {"name": "Hair_Fur"}]}
        spec = {"meshes": {"Hair": {"slots": {"H": s, "Fur": {}}}}}
        self.assertEqual(add_color_defaults(js, spec, expr), 2)
        self.assertEqual(js["materials"][1]["extras"]["avatarSkinsColor"],
                         {"hue": 0.3, "tint": [1.0, 0.5, 0.5], "adjust": [1.0, -1.0, 0.0], "alphaMod": -0.525})
        # FERN "Lenses Dark": only the alpha mod changes (-0.525 → -0.02)
        def lens(mod):
            return {"meshes": {"Extras": {"slots": {"Lenses": {"hidden": False, "alpha_mod": mod}}}}}
        effs, _ = expressions.effects([lens(-0.525), lens(-0.02)])
        self.assertEqual(effs[1], {"colors": {"Extras": {"Lenses": {"alphaMod": -0.02}}}})
        self.assertNotIn("extras", js["materials"][2])

    def test_animated_colour_components(self):
        import types
        from avatar_spec import material_colors
        mat = types.SimpleNamespace(colors={"_DecalColor": (1, 1, 1, 1), "_EmissionColor1_H1": (1, 0, 0, 1)})
        # FERN "Skin Tone" animates the decal colour per component; unknown properties stay out
        got = material_colors(mat, {"_DecalColor.r": 0.5, "_DecalColor.b": 0.25, "_EmissionColor1_H1.a": 0.0,
                                    "_Other.r": 1.0, "_DecalBlendAlpha": 1.0})
        self.assertEqual(got, {"_DecalColor": (0.5, 1, 0.25, 1), "_EmissionColor1_H1": (1, 0, 0, 0.0)})
        self.assertEqual(mat.colors["_DecalColor"], (1, 1, 1, 1))  # the material itself is untouched

    def test_decals_and_emission_run_in_the_shader(self):
        import expressions
        from blender_export import expression_needs
        from toon_params import Props, emissions
        from vrm_patch import add_runtime_decals, add_toon
        # FERN: "Tattoo" fades decal 2 and turns emission 1 down; the hair emission is enabled at strength 0
        em = emissions(Props({"_EnableEmission1": 1, "_EmissionStrength1": 0}, {"_EmissionColor1": (1, 0, 0, 1)}, {}, None, lambda g: None))
        self.assertEqual((len(em), em[0]["index"], em[0]["strength"]), (1, 1, 0.0))

        def state(on):
            slot = {"hidden": False, "decals": {"0": [1.0, [1, 1, 1, 1], 0.0], "2": [1.0 if on else 0.0, [1, 0, 0, 1], 0.25]},
                    "emissions": {"1": [[1, 1, 1], 1.5, 0.0]} if on else {}}
            return {"meshes": {"Body": {"slots": {"Body": slot}}}}
        effs, unsupported = expressions.effects([state(False), state(True)])
        self.assertEqual(unsupported, [])
        # only the fields that change: another slider may set the hue of the same decal
        self.assertEqual(effs[0]["decals"], {"Body": {"Body": {"2": {"alpha": 0.0}}}})
        self.assertEqual(effs[0]["emissions"], {"Body": {"Body": {"1": {"strength": 0.0}}}})
        effs2, _ = expressions.effects([
            {"meshes": {"H": {"slots": {"H": {"hidden": False, "hue": 0.1, "color": [1, 1, 1], "adjust": [1.0, -1.0, b]}}}}}
            for b in (-0.5, 0.5)])
        self.assertEqual(effs2[1]["colors"], {"H": {"H": {"brightness": 0.5}}})
        self.assertEqual(effs[1]["emissions"]["Body"]["Body"]["1"]["strength"], 1.5)
        expr = {"controls": [{"effects": effs}]}
        self.assertEqual(expression_needs({"expressions": expr})["decals"], {"Body": {"Body"}})
        # dark emissions stay only where the menu turns them up
        dark = {"emission": [{"index": 1, "strength": 0.0, "map": None, "mask": None}]}
        spec = {"meshes": {"Body": {"slots": {"Body": {"toon": dark, "decal_mask": "/m.png", "decal_mask_st": [1, 1, 0, 0],
                                                       "decals": [{"index": 0, "texture": "/t.png", "position": [0.5, 0.5],
                                                                   "scale": [1, 1], "color": [1, 1, 1, 1], "alpha": 1.0, "blend": 2},
                                                                  {"index": 2, "texture": "/missing.png", "position": [0.5, 0.5],
                                                                   "scale": [1, 1], "color": [1, 1, 1, 1], "alpha": 0.0}]},
                                              "Head": {"toon": dark}}}}}
        js = {"materials": [{"name": "Body_Body"}, {"name": "Body_Head"}], "images": [], "bufferViews": []}

        def encode(path, side):
            if "missing" in path:
                raise OSError("gone")
            return b"png", "image/png"
        _, n = add_toon(js, b"", spec, encode=encode, expr=expr)
        self.assertEqual(n, 2)
        self.assertEqual(len(js["materials"][0]["extras"]["avatarSkinsToon"]["emission"]), 1)
        self.assertEqual(js["materials"][1]["extras"]["avatarSkinsToon"]["emission"], [])
        _, n = add_runtime_decals(js, b"", spec, expr, encode=encode)
        self.assertEqual(n, 1)
        d = js["materials"][0]["extras"]["avatarSkinsDecals"]
        self.assertGreaterEqual(d["mask"], 0)
        self.assertEqual([x["index"] for x in d["decals"]], [0])  # texture missing: left out
        self.assertEqual((d["decals"][0]["rect"], d["decals"][0]["rot"], d["decals"][0]["blend"]), ([0, 0, 1, 1], [0.5, 0.5, 1, 0], 2))
        self.assertNotIn("avatarSkinsDecals", js["materials"][1].get("extras", {}))

    def test_colour_masks_and_effects_run_in_the_shader(self):
        import expressions, viewer
        from toon_params import Props, toon_params
        from vrm_patch import add_toon
        # FERN head: RGBA colour mask without mask texture, lipstick layers faded out (alpha 0), freckles on alpha
        floats = {"_RGBMaskEnabled": 1, "_RGBARedBlendType": 2, "_RGBAGreenBlendType": 2, "_RGBABlueBlendType": 2,
                  "_RGBAAlphaBlendType": 2, "_RGBABlueEnable": 0, "_RgbGreenMaskChannel": 1, "_Matcap3Enable": 1,
                  "_Matcap3Replace": 1, "_Matcap3Intensity": 1, "_GlitterEnable": 1, "_GlitterBrightness": 0,
                  "_PostProcess": 1, "_PPSaturation_Head": 0.25, "_PPBrightness": 1}
        colors = {"_RedColor_Head": (1, 0, 0, 0), "_GreenColor": (0, 1, 0, 0), "_AlphaColor": (0.5, 0.3, 0.2, 1),
                  "_Matcap3Color_Head": (1, 1, 1, 1)}
        textures = {"_RedTexture": "red", "_GreenTexture": "green", "_AlphaTexture": "freckles", "_Matcap3": "mc"}
        t = toon_params(floats, colors, textures, "Head", lambda g: g and f"/t/{g}.png")
        rgb = t["rgbMask"]
        self.assertEqual(rgb["mask"], None)
        self.assertEqual([(l["index"], l["channel"], l["blend"], l["tex"]) for l in rgb["layers"]],
                         [(0, 0, 2, "/t/red.png"), (1, 1, 2, "/t/green.png"), (3, 3, 2, "/t/freckles.png")])
        self.assertEqual(rgb["layers"][0]["color"], [1, 0, 0, 0])  # suffixed colour wins
        self.assertEqual([m["index"] for m in t["matcap"]], [2])
        self.assertEqual(t["glitter"]["brightness"], 0.0)
        self.assertEqual(t["post"], {"tint": [1.0, 1.0, 1.0], "hue": 0.0, "saturation": 0.25, "brightness": 1.0})
        # Poiyomi before 9: one switch for all layers; vertex colour masks are not reproduced
        old = toon_params({"_RGBMaskEnabled": 1, "_RGBBlendMultiplicative": 1}, {}, {}, None, lambda g: None)
        self.assertEqual({l["blend"] for l in old["rgbMask"]["layers"]}, {2})
        self.assertNotIn("rgbMask", toon_params({"_RGBMaskEnabled": 1, "_RGBMaskType": 1}, {}, {}, None, lambda g: None))

        st = viewer.toon_runtime(t)
        self.assertEqual((st["rgbmasks"]["3"], st["matcaps"]["2"], st["glitter"], st["post"]),
                         ([0.5, 0.3, 0.2, 1.0], [[1.0, 1.0, 1.0, 1.0], [1.0, 0.0, 0.0, 0.0], 0.0, 1.0], 0.0, [0.0, 0.25, 1.0]))

        def state(lips, sclera, oily, grey, bright):
            slot = {"hidden": False, "rgbmasks": {"0": [1, 0, 0, lips]}, "matcaps": {"2": [[sclera] * 3 + [1], [1, 0, 0, 0]]},
                    "glitter": oily, "post": [0.0, grey, bright]}
            return {"meshes": {"Body": {"slots": {"Head": slot}}}}
        effs, unsupported = expressions.effects([state(0, 1, 0.1, 1, 1), state(1, 0, 0, 0, 1)])
        self.assertEqual(unsupported, [])
        self.assertEqual(effs[1], {"rgbmasks": {"Body": {"Head": {"0": {"color": [1.0, 0.0, 0.0, 1.0]}}}},
                                   "matcaps": {"Body": {"Head": {"2": {"color": [0.0, 0.0, 0.0, 1.0]}}}},
                                   "glitter": {"Body": {"Head": {"0": {"brightness": 0.0}}}},
                                   "post": {"Body": {"Head": {"0": {"saturation": 0.0}}}}})

        hidden = viewer.toon_runtime({"matcap": [{"index": 3, "color": [1, 0, 0, 0.5], "intensity": 1, "replace": 0}]})
        self.assertEqual(hidden["matcaps"]["3"], [[1.0, 0.0, 0.0, 0.5], [0.0, 0.0, 0.0, 0.0], 0.0, 1.0])  # colour counts while off
        # a matcap switched on (FERN "Latex Suit": Replace 0 → 1) and one switched off (missing = mix 0)
        on = {"meshes": {"Body": {"slots": {"Body": {"hidden": False, "matcaps": {"3": [[1, 1, 1, 1], [1, 0, 0, 0]]}}}}}}
        off = {"meshes": {"Body": {"slots": {"Body": {"hidden": False, "matcaps": {}}}}}}
        effs2, _ = expressions.effects([off, on])
        self.assertEqual(effs2[1], {"matcaps": {"Body": {"Body": {"3": {"mix": [1.0, 0.0, 0.0, 0.0]}}}}})
        self.assertEqual(effs2[0], {"matcaps": {"Body": {"Body": {"3": {"mix": [0.0, 0.0, 0.0, 0.0]}}}}})
        latex = dict(t, matcap=[dict(t["matcap"][0], index=3, replace=0.0)])
        for e, kept in ((effs2, 1), (None, 0)):
            js = {"materials": [{"name": "Body_Body"}], "images": [], "bufferViews": []}
            add_toon(js, b"", {"meshes": {"Body": {"slots": {"Body": {"toon": latex}}}}}, encode=lambda p, s: (b"png", "image/png"),
                     expr={"controls": [{"effects": e}]} if e else None)
            self.assertEqual(len(js["materials"][0]["extras"]["avatarSkinsToon"]["matcap"]), kept)

        # invisible parts stay only where the menu changes them
        spec = {"meshes": {"Body": {"slots": {"Head": {"toon": t}, "Body": {"toon": t}}}}}
        js = {"materials": [{"name": "Body_Head"}, {"name": "Body_Body"}], "images": [], "bufferViews": []}
        sides = []

        def encode(path, side):
            sides.append((path, side))
            return b"png", "image/png"
        add_toon(js, b"", spec, encode=encode, expr={"controls": [{"effects": effs}]})
        head, body = (m["extras"]["avatarSkinsToon"] for m in js["materials"])
        self.assertEqual([l["index"] for l in head["rgbMask"]["layers"]], [0, 1, 3])
        self.assertEqual([l["index"] for l in body["rgbMask"]["layers"]], [3])
        self.assertIn("glitter", head)
        self.assertNotIn("glitter", body)
        self.assertIn("post", head)
        self.assertIn("post", body)  # saturation 0.25 is no neutral value
        self.assertIn(("/t/red.png", 1024), sides)
        self.assertIn(("/t/mc.png", 512), sides)
        neutral = dict(t, post={"tint": [1.0, 1.0, 1.0], "hue": 0.0, "saturation": 1.0, "brightness": 1.0})
        js = {"materials": [{"name": "Body_Body"}], "images": [], "bufferViews": []}
        add_toon(js, b"", {"meshes": {"Body": {"slots": {"Body": {"toon": neutral}}}}}, encode=encode, expr=None)
        self.assertNotIn("post", js["materials"][0]["extras"]["avatarSkinsToon"])

    def test_main_colour_follows_the_animated_renamed_copy(self):
        from avatar_spec import main_color
        colors = {"_Color": (1, 1, 1, 1), "_Color_Underwear": (0.1, 0.1, 0.1, 1), "_Color_Underwear1": (0.5, 0.5, 0.5, 1)}
        # FERN "Underwear 1": suffix from the name is Underwear1, the animation drives _Color_Underwear
        self.assertEqual(main_color(colors, "Underwear1", {"_Color_Underwear.r": 0.1}), (0.1, 0.1, 0.1, 1))
        self.assertEqual(main_color(colors, "Underwear1", {}), (0.5, 0.5, 0.5, 1))
        self.assertEqual(main_color(colors, "Underwear1", {"_Color_Underwear.r": 1, "_Color_Underwear1.r": 1}), (0.5, 0.5, 0.5, 1))
        self.assertEqual(main_color({"_Color": (0, 1, 0, 1)}, None, {"_Color_X.r": 1}), (0, 1, 0, 1))

    def test_material_swaps_become_variants(self):
        import unity_assets
        from avatar_spec import material_swaps, material_variants
        from blender_export import variant_material_name, variant_slot
        from vrm_patch import VARIANT_SEP, add_variant_extras, add_color_defaults, with_variants
        # FERN "Lace Underwear": an object reference curve on m_Materials.Array.data[0]
        clip = unity_assets.Clip.from_doc({"m_Name": "Swap", "m_PPtrCurves": [
            {"curve": [{"time": 0, "value": {"fileID": 2100000, "guid": "lace", "type": 2}}],
             "attribute": "m_Materials.Array.data[0]", "path": "Underwear"},
            {"curve": [{"time": 0, "value": {"fileID": 0}}], "attribute": "m_Sprite", "path": "X"}]})
        anim = clip.sample(None)
        self.assertEqual(list(anim), [("Underwear", "m_Materials.Array.data[0]")])
        self.assertEqual(unity_assets.material_guid(anim[("Underwear", "m_Materials.Array.data[0]")]), "lace")
        idx = {"lace": "/p/Underwear.mat"}
        self.assertEqual(material_swaps(anim, "Underwear", None, (), idx), {0: "/p/Underwear.mat"})
        self.assertEqual(material_swaps(anim, "Body", None, (), idx), {})

        # state and effects: the slot's material name switches
        import expressions
        def st(name):
            return {"meshes": {"Underwear": {"slots": {"Underwear": {"hidden": False, "material": name}}}}}
        effs, unsupported = expressions.effects([st("Underwear"), st("Underwear 1")])
        self.assertEqual(unsupported, [])
        self.assertEqual(effs[1], {"materials": {"Underwear": {"Underwear": "Underwear 1"}}})

        # only materials other than the default become variants, with the slot values of the state that showed them
        spec = {"meshes": {"Underwear": {"slots": {"Underwear": {"unity_material": "Underwear.mat", "color": [0.1, 0.1, 0.1, 1]}}}}}
        lace = {"unity_material": "Underwear 1.mat", "color": [1, 1, 1, 1], "hue_shift": 0.2, "decals": [{"index": 0}]}
        seen = {("Underwear", "Underwear", "Underwear 1"): lace}
        expr = {"controls": [{"effects": effs + [{"colors": {"Underwear": {"Underwear": {"tint": [1, 1, 1]}}}}]}]}
        v = material_variants(spec, expr, seen)
        self.assertEqual(v, {"Underwear": {"Underwear": [{"name": "Underwear 1", "slot": lace}]}})
        self.assertEqual(variant_material_name("Underwear", "Underwear", 0), "Underwear_Underwear" + VARIANT_SEP + "0")
        self.assertEqual(variant_slot(lace, True, True), dict(lace, hue_shift=0.0, color=[1.0, 1.0, 1.0, 1], color_adjust=None,
                                                              alpha_mod=None, decals=[]))
        full = with_variants(dict(spec, variants=v))
        self.assertEqual(sorted(full["meshes"]["Underwear"]["slots"]), ["Underwear", "Underwear@v0"])
        js = {"materials": [{"name": "Underwear_Underwear"}, {"name": "Underwear_Underwear@v0.001"}]}
        self.assertEqual(add_variant_extras(js, full), 1)
        self.assertEqual(js["materials"][1]["extras"]["avatarSkinsVariant"],
                         {"mesh": "Underwear", "slot": "Underwear", "name": "Underwear 1"})
        self.assertEqual(add_color_defaults(js, full, expr), 2)  # the variant gets its own default colour

        # FERN "Eye Shader": swaps to a procedural eye shader without texture, which would show white: left out
        from avatar_spec import drop_unshowable_swaps
        eye = {"meshes": {"Body": {"slots": {"Eye L": {"unity_material": "Eye L.mat", "texture": "/p/eye.png"}}}}}
        ex = {"controls": [{"name": "Eye Shader", "effects": [{"materials": {"Body": {"Eye L": "Eye L"}}},
                                                              {"materials": {"Body": {"Eye L": "EyeSL"}}}]},
                           {"name": "Other", "effects": [{}, {"meshes": {"Body": False}}]}]}
        seen2 = {("Body", "Eye L", "Eye L"): {"texture": "/p/eye.png"}, ("Body", "Eye L", "EyeSL"): {"texture": None}}
        self.assertEqual(drop_unshowable_swaps(eye, ex, seen2), ["Eye Shader"])
        self.assertEqual([c["name"] for c in ex["controls"]], ["Other"])
        self.assertEqual(js["materials"][1]["extras"]["avatarSkinsColor"]["hue"], 0.2)

    def test_bone_scale_switches_hair_styles(self):
        import expressions
        from avatar_spec import bone_scales
        from vrm_patch import set_bone_scales
        # FERN: the hair styles hang on bones under Head; the FX scales the chosen one to 1, the others to 0
        anim = {("Armature/Hips/Head/Hair Short", "m_LocalScale.x"): 1.0, ("Armature/Hips/Head/Hair Short", "m_LocalScale.y"): 1.0,
                ("Armature/Hips/Head/Hair Long", "m_LocalScale.x"): 0.0, ("Hair", "m_Enabled"): 1.0}
        self.assertEqual(bone_scales(anim), {"Hair Short": 1.0, "Hair Long": 0.0})
        # Unity keeps transform scale in m_ScaleCurves (vector keys), not in m_FloatCurves
        from unity_assets import Clip
        clip = Clip.from_doc({"m_Name": "Cat Ears", "m_ScaleCurves": [
            {"path": "Armature/Head/Ears Cat", "curve": {"m_Curve": [{"time": 0, "value": {"x": 1, "y": 1, "z": 1}}]}},
            {"path": "Armature/Head/Ears Puppy", "curve": {"m_Curve": [{"time": 0, "value": {"x": 0, "y": 0, "z": 0}}]}}]})
        self.assertEqual(clip.sample(None), {("Armature/Head/Ears Cat", "m_LocalScale.x"): 1.0,
                                             ("Armature/Head/Ears Puppy", "m_LocalScale.x"): 0.0})
        menu = [{"label": "Hair / Short", "param": "Hair", "value": 0, "kind": "toggle"},
                {"label": "Hair / Long", "param": "Hair", "value": 1, "kind": "toggle"}]

        def state(p):
            long_ = p.get("Hair", 0) == 1
            return {"meshes": {}, "remove": [], "bones": {"Hair Short": 0.0 if long_ else 1.0, "Hair Long": 1.0 if long_ else 0.0}}
        t = expressions.table(menu, {"Hair": 0}, lambda o: state(dict({"Hair": 0}, **o)), log=lambda *_: None)
        self.assertEqual(t["controls"][0]["effects"], [{"bones": {"Hair Long": 0.0, "Hair Short": 1.0}},
                                                       {"bones": {"Hair Long": 1.0, "Hair Short": 0.0}}])
        # not animated in one state = rest scale 1
        effs, _ = expressions.effects([{"bones": {}}, {"bones": {"Glasses": 0.0}}])
        self.assertEqual(effs, [{"bones": {"Glasses": 1.0}}, {"bones": {"Glasses": 0.0}}])
        # the default is baked into the VRM nodes, humanoid bones never
        js = {"nodes": [{"name": "Head"}, {"name": "Hair Long", "scale": [1, 1, 1]}, {"name": "Hair Short"}],
              "extensions": {"VRM": {"humanoid": {"humanBones": [{"bone": "head", "node": 0}]}}}}
        self.assertEqual(set_bone_scales(js, {"Hair Long": 0.0, "Hair Short": 1.0, "Head": 0.0}), ["Hair Long"])
        self.assertEqual(js["nodes"][1]["scale"], [0.0, 0.0, 0.0])
        self.assertNotIn("scale", js["nodes"][0])


class ExpressionExportTests(unittest.TestCase):
    def test_needs_and_rename(self):
        import blender_export as be
        expr = {"controls": [{"effects": [
            {"meshes": {"Jacket": False}, "slots": {"Body": {"Horn": False, "Skin#t0_1": True}},
             "shapes": {"Body": {"#2": 0.0, "Smile": 100.0}}}]}], "split": {"Body": {"Skin": {"uv": 0, "tiles": [[0, 1]]}}}}
        need = be.expression_needs({"expressions": expr})
        self.assertEqual(need["meshes"], {"Jacket"})
        self.assertEqual(need["slots"], {"Body": {"Horn", "Skin"}})
        self.assertEqual(need["shapes"], {"Body": {"#2", "Smile"}})
        names = ["Basis", "A", "B", "C"]
        self.assertEqual((be.shape_block_name("#2", names), be.shape_block_name("Smile", names), be.shape_block_name("#9", names)),
                         ("C", None, None))
        out = be.rename_shapes(expr, {"Body": {"#2": "C"}})
        self.assertEqual(out["controls"][0]["effects"][0]["shapes"], {"Body": {"C": 0.0}})

    def test_moving_vertices(self):
        import numpy as np
        import blender_export as be
        d1 = np.array([[0, 0, 0], [0.01, 0, 0], [0, 0, 0]], np.float32)
        d2 = np.array([[0, 0, 0], [0, 0, 0], [0, 0, 1e-7], ], np.float32)  # below the threshold
        self.assertEqual(be.moving_vertices([("Pants", d1), ("Tiny", d2)]).tolist(), [False, True, False])
        self.assertIsNone(be.moving_vertices([]))

    def test_vrm_slots_and_lookup(self):
        import vrm_patch as vp
        self.assertEqual(vp.canonical_material("Body_Skin.001#t0_1"), "Body_Skin#t0_1")
        self.assertEqual(vp.spec_lookup("Body_Skin.002#t1_0", {"Body_Skin": 7}), 7)
        self.assertEqual(vp.spec_lookup("Body_Material.001#t0_1", {"Body_Material.001": 8, "Body_Material": 9}), 8)
        js = {"nodes": [{"name": "Body", "mesh": 0}, {"name": "Armature"}],
              "meshes": [{"primitives": [{"material": 0}, {"material": 1}]}],
              "materials": [{"name": "Body_Skin.001"}, {"name": "Body_Skin#t0_1"}]}
        self.assertEqual(vp.add_expressions(js, {"controls": [{"name": "Outfit"}], "split": {}}), 1)
        self.assertEqual([m["extras"]["avatarSkinsSlot"] for m in js["materials"]], ["Skin", "Skin#t0_1"])
        self.assertEqual(js["extras"]["avatarSkins"]["expressions"], {"controls": [{"name": "Outfit"}]})
        self.assertEqual(vp.add_expressions({}, {"controls": []}), 0)
        # mizuki: the body slot is really called "Material.001" in the FBX; grayscale only reached the head before
        ctl = {"name": "Gray Scale", "effects": [{"colors": {"Body": {"Head": {}, "Material.001": {"saturation": -0.25}}}}]}
        js = {"nodes": [{"name": "Body", "mesh": 0}],
              "meshes": [{"primitives": [{"material": 0}, {"material": 1}, {"material": 2}]}],
              "materials": [{"name": "Body_Material.001"}, {"name": "Body_Material.001#t0_1"}, {"name": "Body_Head.002"}]}
        vp.add_expressions(js, {"controls": [ctl]})
        self.assertEqual([m["extras"]["avatarSkinsSlot"] for m in js["materials"]],
                         ["Material.001", "Material.001#t0_1", "Head"])

    def test_menu_icons(self):
        import expressions
        import vrm_patch as vp
        menu = [{"label": "Clothes / Hat", "param": "Hat", "value": 1, "kind": "toggle", "icon": "hat.png"},
                {"label": "Clothes / Top / Shirt", "param": "Top", "value": 1, "kind": "toggle", "icon": "shirt.png"},
                {"label": "Clothes / Top / None", "param": "Top", "value": 2, "kind": "toggle", "icon": None}]
        ctrls, _ = expressions.controls(menu, {})
        used = expressions.attach_icons(ctrls, {"Clothes": "clothes.png", "Clothes / Top": "top.png", "Other": "x.png"})
        hat, top = ctrls
        self.assertEqual(hat["icon"], "hat.png")
        self.assertEqual((top["icon"], top["option_icons"]), ("top.png", [None, "shirt.png", None]))  # "–" first
        self.assertEqual(used, {"Clothes": "clothes.png"})  # only submenus on the way to a control
        self.assertNotIn("menu_path", top)
        js = {}
        expr = {"controls": ctrls, "icons": dict(used, Broken="missing.png")}
        enc = lambda p, side: (b"png:" + p.encode(), "image/png") if p != "missing.png" else (_ for _ in ()).throw(OSError("gone"))  # noqa: E731
        binary = vp.embed_icons(js, b"", expr, enc)
        self.assertEqual(len(js["images"]), 4)  # hat, top, shirt, clothes; same file once
        self.assertEqual(top["option_icons"][0], -1)
        self.assertEqual(expr["icons"], {"Clothes": 3})
        self.assertIn(b"png:shirt.png", binary)


class ExclusiveToggleTests(unittest.TestCase):
    """Split (Bambi): hoodie and shirt switch each other off by drivers; loading passes "shirt on" once."""
    def _ctrl(self):
        def clip(g):  # discard the tile at the start, show it at the end (played backwards = hidden)
            return Clip(g, [Curve("Main", f"material._Discard_{g}", [(0.0, 1.0), (1 / 60, 0.0)])])
        return Controller(parse_unity_yaml(EXCLUSIVE_CONTROLLER), clip)

    def test_toggle_survives_driver_passed_while_loading(self):
        c = self._ctrl()
        self.assertEqual(c.settle({"Hoodie": 1, "Shirt": 0})["Hoodie"], 1)
        self.assertEqual(c.evaluate({"Hoodie": 1, "Shirt": 0})[("Main", "material._Discard_hoodie")], 0.0)
        self.assertEqual(c.evaluate({"Hoodie": 0, "Shirt": 0})[("Main", "material._Discard_hoodie")], 1.0)

    def test_switching_one_on_switches_the_other_off(self):
        c = self._ctrl()
        p = c.settle({"Hoodie": 1, "Shirt": 1}, changed=["Shirt"])  # shirt clicked on while the hoodie is on
        self.assertEqual((p["Hoodie"], p["Shirt"]), (0, 1))
        v = c.evaluate({"Hoodie": 1, "Shirt": 1}, changed=["Shirt"])
        self.assertEqual(v[("Main", "material._Discard_hoodie")], 1.0)
        self.assertEqual(v[("Main", "material._Discard_shirt")], 0.0)


class SharedEffectTests(unittest.TestCase):
    def test_default_value_leaves_shared_targets_to_the_other_entry(self):
        import expressions
        hoodie = {"kind": "toggle", "default": 1, "effects": [{"slots": {"Main": {"Hoodie": False}}},
                                                              {"slots": {"Main": {"Hoodie": True}}}]}
        shirt = {"kind": "toggle", "default": 0, "effects": [
            {"slots": {"Main": {"Hoodie": True}, "Sec": {"Shirt": False}}},
            {"slots": {"Main": {"Hoodie": False}, "Sec": {"Shirt": True}}}]}
        expressions.drop_shared_defaults([hoodie, shirt])
        self.assertEqual(shirt["effects"][0], {"slots": {"Sec": {"Shirt": False}}})  # shirt off: hoodie decides
        self.assertEqual(shirt["effects"][1]["slots"]["Main"], {"Hoodie": False})     # shirt on hides the hoodie
        self.assertEqual(hoodie["effects"], [{"slots": {"Main": {"Hoodie": False}}}, {}])


class CheckAvatarsTest(unittest.TestCase):
    """Task 028: data check of the in-game menu."""

    @staticmethod
    def model(controls, **extra):
        mat = lambda name, slot, **ex: {"name": name, "extras": dict({"avatarSkinsSlot": slot}, **ex)}  # noqa: E731
        return {"nodes": [{"name": "Hips"}, {"name": "Body", "mesh": 0}, {"name": "Coat", "mesh": 1}],
                "meshes": [{"primitives": [{"material": 0, "targets": [{"POSITION": 0}, {"POSITION": 1}]},
                                           {"material": 1, "targets": [{"POSITION": 0}, {"POSITION": 1}]}],
                            "extras": {"targetNames": ["Slim", "Empty"]}},
                           {"primitives": [{"material": 2}]}],
                "accessors": [{"min": [0, 0, 0], "max": [0, 0.1, 0]}, {"min": [0, 0, 0], "max": [0, 0, 0]}],
                "materials": [mat("Body_Skin", "Skin", avatarSkinsDecals={"decals": [{"index": 1}]}),
                              mat("Body_Skin#t0_1", "Skin#t0_1"), mat("Coat_Cloth", "Cloth")],
                "extras": {"avatarSkins": {"expressions": dict({"controls": controls}, **extra)}}}

    @staticmethod
    def toggle(name, off, on, default=0):
        return {"name": name, "param": name, "kind": "toggle", "values": [0, 1], "options": ["off", "on"],
                "default": default, "effects": [off, on]}

    def levels(self, *controls, **extra):
        import check_avatars as ca
        return {(f["param"], f["level"]) for f in ca.check(self.model(list(controls), **extra))["findings"]}

    def test_entries_without_effect_are_found(self):
        t = self.toggle
        self.assertEqual(self.levels(
            t("ok", {"slots": {"Body": {"Skin#t0_1": False}}}, {"slots": {"Body": {"Skin#t0_1": True}}}),
            t("decal", {"decals": {"Body": {"Skin": {"1": {"alpha": 0.0}}}}}, {"decals": {"Body": {"Skin": {"1": {"alpha": 1.0}}}}}),
            t("bone", {"bones": {"Gone": 0.0}}, {"bones": {"Gone": 1.0}}),
            t("tile", {"slots": {"Body": {"Skin#t2_2": False}}}, {"slots": {"Body": {"Skin#t2_2": True}}}),
            t("flat", {"shapes": {"Body": {"Empty": 0}}}, {"shapes": {"Body": {"Empty": 100}}}),
            t("same", {"shapes": {"Body": {}}}, {"shapes": {"Body": {}}}),
            t("half", {"shapes": {"Body": {"Slim": 0, "Nope": 0}}}, {"shapes": {"Body": {"Slim": 100, "Nope": 100}}}),
        ), {("bone", "fehler"), ("tile", "fehler"), ("flat", "fehler"), ("same", "fehler"), ("half", "teilweise")})

    def test_entries_for_hidden_parts_are_a_hint(self):
        coat = self.toggle("coat", {"meshes": {"Coat": False}}, {"meshes": {"Coat": True}})
        hue = self.toggle("hue", {"colors": {"Coat": {"Cloth": {"hue": 0.0}}}}, {"colors": {"Coat": {"Cloth": {"hue": 0.5}}}})
        self.assertEqual(self.levels(coat, hue), {("hue", "hinweis")})

    def test_limit_and_broken_entries(self):
        import check_avatars as ca
        many = [self.toggle(f"p{i}", {"meshes": {"Coat": False}}, {"meshes": {"Coat": True}}) for i in range(3)]
        r = ca.check(self.model(many), max_controls=2)
        self.assertEqual((r["controls"], r["total"], len(r["findings"])), (2, 3, 1))
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AvatarSkins", "Logic", "ExpressionData.cs"),
                  encoding="utf-8") as f:
            self.assertIn(f"MaxControls = {ca.MAX_CONTROLS};", f.read())  # same limit as the mod

    def test_missing_against_the_vrchat_menu(self):
        import check_avatars as ca
        menu = [{"param": "coat", "kind": "toggle", "value": 1.0, "label": "Clothes / Coat"},
                {"param": "hat", "kind": "toggle", "value": 1.0, "label": "Clothes / Hat"},
                {"param": "spin", "kind": "button", "value": 1.0, "label": "Spin"}]
        r = ca.compare_menu(menu, {}, self.model([self.toggle("coat", {}, {})]))
        self.assertEqual(r["menu"], 3)
        self.assertEqual([m[0] for m in r["missing"]], ["Clothes / Hat", "Spin (button)"])

    def test_slot_names_ending_in_digits_with_a_tile(self):
        import vrm_patch
        used = vrm_patch.effect_slots([{"effects": [{"slots": {"Body": {"Material.016#t0_0": False}}}]}])["Body"]
        self.assertEqual(vrm_patch.menu_slot("Body_Material.016#t0_0", "Body_", used), "Material.016#t0_0")
        self.assertEqual(vrm_patch.menu_slot("Body_Skin.001#t0_0", "Body_", used), "Skin#t0_0")

    def test_uv_tile_dissolve_hides_tiles(self):
        from avatar_spec import suffix_of
        from unity_assets import hidden_tiles
        f = {"_EnableDissolve": 1, "_UVTileDissolveEnabled": 1, "_UVTileDissolveDiscardAtMax": 1, "_UVTileDissolveUV": 1,
             "_UVTileDissolveAlpha_Row2_0": 1, "_UVTileDissolveAlpha_Row2_0_O2DBikini": 0, "_UVTileDissolveAlpha_Row0_1": 1,
             "_UVTileDissolveAlpha_Row0_2": 0.8, "_UDIMDiscardUV": 2, "_UDIMDiscardRow3_3": 1}
        self.assertEqual(suffix_of({"_UVTileDissolveAlpha_Row2_0_O2DBikini": 0, "_UVTileDissolveAlpha_Row2_0": 0}), "O2DBikini")
        self.assertEqual(hidden_tiles(f, "O2DBikini", {}), (1, [(0, 1)]))             # own variant decides, 0.8 stays visible
        both = dict(f, _EnableUDIMDiscardOptions=1)
        self.assertEqual(hidden_tiles(both, None, {}), (2, [(3, 3)]))                  # two channels: the animated one
        self.assertEqual(hidden_tiles(both, None, {"_UVTileDissolveAlpha_Row0_1": 1})[0], 1)
        self.assertEqual(hidden_tiles(dict(both, _UDIMDiscardUV=1), None, {}), (1, [(0, 1), (2, 0), (3, 3)]))
        for off in ("_EnableDissolve", "_UVTileDissolveEnabled", "_UVTileDissolveDiscardAtMax"):
            self.assertEqual(hidden_tiles(dict(f, **{off: 0}), None, {}), (2, []))

    def test_clip_inside_the_controller(self):
        docs = {1: (91, {"m_AnimatorLayers": []}),
                7: (74, {"m_Name": "on", "m_FloatCurves": [{"path": "Top", "attribute": "m_IsActive",
                                                              "curve": {"m_Curve": [{"time": 0, "value": 1}]}}]})}
        ctrl = Controller(docs, lambda g: None)
        self.assertEqual(ctrl._motion_values({"fileID": 7}, {}, 1.0, None), {("Top", "m_IsActive"): 1.0})

    def test_direct_blend_tree_adds_its_children(self):
        from unity_assets import add_weighted
        k, sc, swap = ("Main", "material._DecalBlendAlpha1"), ("Ear", "m_LocalScale.x"), ("Top", "m_Materials.Array.data[0]")
        r = add_weighted([(1.0, {k: 1.0, sc: 1.0, swap: 3.0}), (1.0, {k: 0.0, sc: 1.0}), (0.3, {swap: 9.0})])
        self.assertEqual(r, {k: 1.0, sc: 1.0, swap: 3.0})  # Gemini: the sibling with 0 does not win

    def test_blend_trees_in_their_own_file(self):
        clip = Clip("on", [Curve("Ring", "m_IsActive", [(0.0, 0.0), (1.0, 1.0)])])
        child = lambda th, speed: {"m_Motion": {"fileID": 1, "guid": "clip"}, "m_Threshold": th, "m_TimeScale": speed}  # noqa: E731
        asset = {5: (206, {"m_BlendType": 4, "m_Childs": [{"m_Motion": {"fileID": -6}, "m_DirectBlendParameter": "One"}]}),
                 -6: (206, {"m_BlendType": 0, "m_BlendParameter": "Ring", "m_Childs": [child(0, -1), child(1, 1)]})}
        ctrl = Controller({1: (91, {"m_AnimatorLayers": []})}, lambda g: clip if g == "clip" else None, lambda g: asset if g == "trees" else None)
        for v in (0.0, 1.0):
            self.assertEqual(ctrl._motion_values({"fileID": 5, "guid": "trees"}, {"One": 1.0, "Ring": v}, 1.0, None), {("Ring", "m_IsActive"): v})

    def test_material_swaps_follow_the_slider(self):
        a, b = ("Hair", "m_Materials.Array.data[0]"), 0.5
        c = Clip("mats", [Curve(a[0], a[1], [(0.0, 3.0), (0.5, 4.0), (1.0, 27.0)], step=True)])
        self.assertEqual([c.sample(t)[a] for t in (0.0, 0.4, 0.5, 0.9, None)], [3.0, 3.0, 4.0, 4.0, 27.0])
        self.assertEqual((blend({a: 3.0}, {a: 27.0}, 0.4)[a], blend({a: 3.0}, {a: 27.0}, b)[a]), (3.0, 27.0))

    def test_internal_parameters_keep_what_the_driver_set(self):
        docs = {1: (91, {"m_AnimatorLayers": [{"m_StateMachine": {"fileID": 2}}]}),
                2: (1107, {"m_DefaultState": {"fileID": 3}, "m_ChildStates": [{"m_State": {"fileID": 3}}]}),
                3: (1102, {"m_Name": "Local", "m_StateMachineBehaviours": [{"fileID": 4}]}),
                4: (114, {"parameters": [{"type": 0, "name": "HasLoaded", "value": 1}]})}
        ctrl = Controller(docs, lambda g: None)
        self.assertEqual(ctrl._settle({"HasLoaded": 0.0})[0]["HasLoaded"], 0.0)
        self.assertEqual(ctrl._settle({"HasLoaded": 0.0}, keep={"HasLoaded"})[0]["HasLoaded"], 1.0)  # Ember

    def test_suffix_with_hex_codes(self):
        from avatar_spec import own_suffix
        self.assertEqual(own_suffix("!LesiBody", ["_DecalBlendAlpha_21LesiBody"]), "21LesiBody")
        self.assertEqual(own_suffix("Sweater, Boots", ["_UDIMDiscardRow0_2_Sweater2CBoots"]), "Sweater2CBoots")
        self.assertEqual(own_suffix("_SKIN", ["_Matcap4Multiply__SKIN"]), "_SKIN")
        self.assertEqual(own_suffix("M! Hair", ["_MainHueShift_MHair"]), "MHair")  # older Poiyomi
        self.assertIsNone(own_suffix("Hair", ["_MainHueShift_Other"]))

    def test_parts_that_are_off_in_the_scene(self):
        from avatar_spec import drop_never_shown, mesh_active
        st = {"parents": ["Set"], "off": ["Set", "Set/Skirt"], "disabled": False}
        on = {("Set", "m_IsActive"): 1.0, ("Set/Skirt", "m_IsActive"): 1.0}
        self.assertFalse(mesh_active({}, "Skirt", scene=st))
        self.assertFalse(mesh_active({("Set/Skirt", "m_IsActive"): 1.0}, "Skirt", scene=st))   # the parent is still off
        self.assertTrue(mesh_active(on, "Skirt", scene=st))
        self.assertFalse(mesh_active({**on, ("Set", "m_IsActive"): 0.0}, "Skirt", scene=dict(st, off=[])))
        self.assertFalse(mesh_active(on, "Skirt", scene=dict(st, disabled=True)))
        skirt = self.toggle("skirt", {"meshes": {"Skirt": False}}, {"meshes": {"Skirt": True}})
        hue = self.toggle("hue", {"colors": {"Toy": {"T": {"hue": 0.0}}}}, {"colors": {"Toy": {"T": {"hue": 0.5}}}})
        spec = {"meshes": {"Body": {"active": True}, "Skirt": {"active": False}, "Toy": {"active": False}}}
        expr = {"controls": [skirt, hue], "split": {"Toy": {}}}
        self.assertEqual(drop_never_shown(spec, expr), ["Toy"])
        self.assertEqual((sorted(spec["meshes"]), [c["param"] for c in expr["controls"]], expr["split"]), (["Body", "Skirt"], ["skirt"], {}))

    def test_only_the_unshowable_slot_is_left_out(self):
        from avatar_spec import drop_unshowable_swaps
        spec = {"meshes": {"Hair": {"slots": {"H": {"texture": "h.png"}}}, "Ear": {"slots": {"E": {"texture": "e.png"}}}}}
        seen = {("Hair", "H", "White"): {"texture": "w.png"}, ("Ear", "E", "Plain"): {"texture": None}}
        hair = self.toggle("hair", {}, {"materials": {"Hair": {"H": "White"}, "Ear": {"E": "Plain"}}, "colors": {"Ear": {"E": {"hue": 0.5}}}})
        ear = self.toggle("ear", {}, {"materials": {"Ear": {"E": "Plain"}}})
        expr = {"controls": [hair, ear]}
        self.assertEqual(drop_unshowable_swaps(spec, expr, seen), ["ear"])
        self.assertEqual(expr["controls"][0]["effects"][1], {"materials": {"Hair": {"H": "White"}}})

    def test_unity_ids_tell_the_mesh(self):
        from project_config import Overrides, assign_targets, mesh_file_id, mesh_ids, renderer_file_id, xxh64
        import tempfile
        self.assertEqual((xxh64(b""), xxh64(b"a")), (0xEF46DB3751D8E999, 0xD24EC4F1A98C6E5B))
        self.assertEqual(mesh_file_id("Body"), 2959467708922500008)
        self.assertEqual(mesh_file_id("\u700f\u6d77"), -8863242136047248085)  # Sigrid's bangs
        self.assertEqual((renderer_file_id("Body"), renderer_file_id("Hair")), (1630794972795428178, -7823293702887809713))
        with tempfile.TemporaryDirectory() as d:
            fbx = os.path.join(d, "a.fbx")
            with open(fbx + ".meta", "w", encoding="utf-8") as f:
                f.write("ModelImporter:\n  fileIDToRecycleName:\n    4300002: Top\n    4300004: Gone\n")
            ids = mesh_ids(fbx, ["Top", "Body"])
        self.assertEqual((ids[4300002], ids[mesh_file_id("Body")], 4300004 in ids), ("Top", "Body", False))
        ov = Overrides()
        ov.materials = {1: {0: "g"}, 2: {0: "g"}}
        slots = {"Short": ["a"], "Bangs": ["b"]}
        self.assertEqual(assign_targets(ov, slots, {}, lambda g: "a", {1: "Short", 2: "x"}, {1: "Bangs", 2: "Short"}), {"Bangs": 1, "Short": 2})

    def test_16_bit_images_become_8_bit(self):
        import random
        import struct
        import zlib
        from vrm_patch import png_rows, png_to_8bit, shrink_images
        rnd, w, h, bpp = random.Random(1), 5, 10, 8
        rows = [bytes(rnd.randrange(256) for _ in range(w * bpp)) for _ in range(h)]
        raw, prev = b"", bytes(w * bpp)
        for y, row in enumerate(rows):  # every row filter once
            kind = y % 5
            out = bytearray()
            for i, x in enumerate(row):
                a, b, c = row[i - bpp] if i >= bpp else 0, prev[i], prev[i - bpp] if i >= bpp else 0
                p = a + b - c
                paeth = min((abs(p - a), 0, a), (abs(p - b), 1, b), (abs(p - c), 2, c))[2]
                out.append((x - (0, a, b, (a + b) // 2, paeth)[kind]) & 255)
            raw, prev = raw + bytes([kind]) + bytes(out), row
        chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))  # noqa: E731
        png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 16, 6, 0, 0, 0)) + \
            chunk(b"gAMA", struct.pack(">I", 45455)) + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b"")
        small = png_to_8bit(png)
        self.assertEqual((small[24], small[25]), (8, 6))
        self.assertIn(b"gAMA", small)
        at = small.index(b"IDAT")
        data = zlib.decompress(small[at + 4:at + 4 + struct.unpack(">I", small[at - 4:at])[0]])
        want = [bytes(round(struct.unpack(">H", r[i:i + 2])[0] / 257) for i in range(0, len(r), 2)) for r in rows]
        self.assertEqual([bytes(r) for r in png_rows(data, w * 4, 4, h)], want)
        self.assertEqual(png_to_8bit(small), small)
        js = {"images": [{"bufferView": 1}], "buffers": [{"byteLength": 0}],
              "bufferViews": [{"byteLength": 3}, {"byteOffset": 4, "byteLength": len(png)}, {"byteOffset": 4 + len(png), "byteLength": 2}]}
        out, saved = shrink_images(js, b"abc\0" + png + b"xy")
        cut = [out[v["byteOffset"]:v["byteOffset"] + v["byteLength"]] for v in js["bufferViews"]]
        self.assertEqual(cut, [b"abc", small, b"xy"])
        self.assertTrue(all(v["byteOffset"] % 4 == 0 for v in js["bufferViews"]) and saved > 0)

    def test_budget_keeps_the_visible_parts(self):
        be = ToolsHelper.blender_export()
        self.assertEqual(be.split_budget({"A": 100, "B": 50}, {"B"}, 200), (200, 200))       # enough for all
        self.assertEqual(be.split_budget({"A": 180, "B": 10}, {"B"}, 185), (175, 10))
        on, off = be.split_budget({"A": 300, "B": 300}, {"B"}, 300)
        self.assertEqual((on, off), (210, 90))

    def test_driver_of_a_state_breaks_the_circle(self):
        """Ember: Dress -> Jacket -> Dress …; entering "Jacket" switches the dress off."""
        def tr(fid, to, *conds):
            return (1101, {"m_DstState": {"fileID": to}, "m_IsExit": 0, "m_Conditions": [
                {"m_ConditionMode": m, "m_ConditionEvent": e, "m_EventTreshold": 0} for m, e in conds]})

        def state(name, trs, clip, off=None):
            return (1102, {"m_Name": name, "m_Speed": 1, "m_Motion": {"fileID": 7400000, "guid": clip},
                           "m_Transitions": [{"fileID": t} for t in trs],
                           "m_StateMachineBehaviours": [{"fileID": off}] if off else []})
        docs = {
            1: (91, {"m_AnimatorParameters": [], "m_AnimatorLayers": [
                {"m_Name": "Alt", "m_DefaultWeight": 1, "m_StateMachine": {"fileID": 2}}]}),
            2: (1107, {"m_DefaultState": {"fileID": 10}, "m_AnyStateTransitions": [], "m_EntryTransitions": []}),
            10: state("None", [20, 21], "none"), 11: state("Dress", [22], "dress", 31), 12: state("Jacket", [23], "jacket", 30),
            20: tr(20, 12, (1, "Jacket")), 21: tr(21, 11, (1, "Dress")),
            22: tr(22, 12, (1, "Jacket")), 23: tr(23, 11, (1, "Dress")),
            30: (114, {"parameters": [{"type": 0, "name": "Dress", "value": 0}]}),
            31: (114, {"parameters": [{"type": 0, "name": "Jacket", "value": 0}]}),
        }
        clips = {n: types.SimpleNamespace(sample=lambda t, n=n: {("Tops/" + n, "m_IsActive"): 1.0}) for n in ("none", "dress", "jacket")}
        c = Controller(docs, clips.get)
        self.assertEqual(list(c.evaluate({"Dress": 1.0, "Jacket": 0.0})), [("Tops/dress", "m_IsActive")])
        self.assertEqual(list(c.evaluate({"Dress": 1.0, "Jacket": 1.0}, changed=["Jacket"])), [("Tops/jacket", "m_IsActive")])

    def test_locked_materials_ignore_unmarked_animations(self):
        from avatar_spec import effective_anim
        anim = {"_DecalBlendAlpha": 0.0, "_DecalHueShift": 0.4, "_Cutoff_Shirt": 1.0, "_Color.r": 0.2}
        tags = {"OriginalShader": ".poiyomi/Poiyomi Toon", "OptimizedShaderFolder": "Eyes", "_DecalHueShiftAnimated": "1", "_CutoffAnimated": "2"}
        mat = lambda t: types.SimpleNamespace(tags=t)  # noqa: E731
        self.assertEqual(effective_anim(mat(tags), anim), {"_DecalHueShift": 0.4, "_Cutoff_Shirt": 1.0})
        self.assertEqual(effective_anim(mat({}), anim), anim)                                     # not locked
        self.assertEqual(effective_anim(mat({**tags, "_DecalHueShiftAnimated": "", "_CutoffAnimated": "0"}), anim), anim)  # no marks known

    def test_rim_colour_texture_dims_the_rim(self):
        """Zephyr: a white rim light with a black colour texture shows nothing."""
        from toon_params import MASK_PREFIX, Props, mask_pixels, rims
        floats = {"_EnableRimLighting": 1, "_RimWidth": 1}
        get = {"b": "/tex/black.png", "m": "/tex/mask.png"}.get
        self.assertIsNone(rims(Props(floats, {}, {}, None, get))[0]["mask"])
        m = rims(Props(floats, {}, {"_RimTex": "b", "_RimMask": "m"}, None, get))[0]["mask"]
        spec = json.loads(m[len(MASK_PREFIX):])
        self.assertEqual((spec["tex"], spec["bright"]), ("/tex/mask.png", "/tex/black.png"))
        self.assertEqual(list(mask_pixels(spec, bytes([255, 128, 255]), None, 3, bytes([0, 255, 255]))), [0, 128, 255])

    def test_locked_shader_without_outlines(self):
        """Roxi: the metal was locked with outlines off; the animator switches them on for the whole mesh."""
        from avatar_spec import slot_entry
        def outline(own, path="/x/OptimizedShaders/ab/Poiyomi Toon.shader"):
            from unity_assets import Material
            mat = Material("Silver", {"_EnableOutlines": own, "_LineWidth": 1.0}, {}, {"_MainTex": "t"})
            mat.tags = {"OriginalShader": ".poiyomi/Poiyomi Toon", "_EnableOutlinesAnimated": "1"}
            mat.shader = "s"
            return slot_entry("/x/Silver.mat", mat, {"_EnableOutlines": 1.0}, {"s": path, "t": "/x/t.png"})["toon"].get("outline")
        self.assertIsNone(outline(0.0))
        self.assertEqual(outline(1.0)["width"], 1.0)
        self.assertEqual(outline(0.0, "/x/Poiyomi.shader")["width"], 1.0)   # not locked

    def test_face_is_kept_out_of_the_reduction(self):
        import blender_export as be
        polys = [((0, 1, 2), 0), ((1, 2, 3), 0), ((0, 1, 2), 1), ((2, 3, 4), 0)]
        head = [True, True, True, True, False]
        self.assertEqual(be.face_polygons(polys, ["Head", "Hair Front"], head, 0.6, "Body"), [0, 1])
        self.assertEqual(be.face_polygons(polys, ["Head", "Hair Front"], head, 0.0, "Hair"), [])       # a mesh of its own: hair
        self.assertEqual(be.face_polygons(polys, ["Head", "Hair Front"], head, 0.0, "Face"), [0, 1])
        self.assertEqual(be.face_polygons(polys[:1] * (be.FACE_MAX + 1), ["Head"], head, 0.6, "Body"), [])

    def test_stand_ins_for_custom_shaders(self):
        from custom_shaders import eye_texture, shader_kind
        self.assertEqual(shader_kind('Shader"!Neon/Eye Shaders/Heart Eye"\n{'), "eye")
        self.assertEqual(shader_kind('Shader "Shader Forge/Crystal Shader" { SubShader { GrabPass{ } } }'), "glass")
        self.assertIsNone(shader_kind('Shader "Hidden/Locked/.poiyomi/Poiyomi Toon/Eye" { GrabPass{ } }'))
        self.assertIsNone(shader_kind('Shader "Custom/Grey" { Tags { "Queue"="Geometry" } }'))
        try:
            from PIL import Image
        except ImportError:
            return
        mat = types.SimpleNamespace(colors={"_MainColor": (2.0, 1.0, 1.0, 1.0)}, floats={"_PupilSize": 0.34, "_PedalVisibility": 0.4})
        with tempfile.TemporaryDirectory() as d:
            path = eye_texture(mat, d)
            self.assertEqual(eye_texture(mat, d), path)
            with Image.open(path) as im:
                self.assertEqual(im.size, (256, 256))
                self.assertLess(max(im.getpixel((128, 128))), 20)   # pupil
                self.assertLess(max(im.getpixel((2, 2))), 20)       # rim
                r, g, _ = im.getpixel((128, 190))
                self.assertGreater(r, g)                            # tinted iris

    def test_blending_with_depth(self):
        from toon_params import Props, alpha
        from vrm_patch import set_alpha_modes
        a = alpha(Props({"_Mode": 9, "_Cutoff": 0.01, "_ZWrite": 1}, {}, {}, None, lambda g: None), {})
        self.assertTrue(a["zwrite"])
        self.assertNotIn("zwrite", alpha(Props({"_Mode": 2, "_ZWrite": 0}, {}, {}, None, lambda g: None), {}))
        js = {"materials": [{"name": "Body_Eyes#t1_3"}]}
        set_alpha_modes(js, {"meshes": {"Body": {"slots": {"Eyes": a}}}})
        self.assertEqual(js["materials"][0]["extras"], {"avatarSkinsZWrite": 0.02})

    def test_big_files_are_made_to_fit(self):
        """Mizuki: 237 textures, 74 MB. The mod does not share files above 60 MB."""
        try:
            from PIL import Image
        except ImportError:
            self.skipTest("Pillow missing")
        import io
        import random
        from vrm_patch import fit_size
        rnd = random.Random(1)

        def png(side):
            buf = io.BytesIO()
            Image.frombytes("RGB", (side, side), rnd.randbytes(side * side * 3)).save(buf, "PNG")
            return buf.getvalue()

        colour, mask, icon = png(1024), png(1024), png(128)
        js = {"buffers": [{}], "bufferViews": [], "images": [],
              "textures": [{"source": 0}], "materials": [{"pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}]}
        binary = b""
        for d in (colour, mask, mask, icon):  # the mask twice: stored once
            js["bufferViews"].append({"byteOffset": len(binary), "byteLength": len(d)})
            js["images"].append({"bufferView": len(js["bufferViews"]) - 1, "mimeType": "image/png"})
            binary += d + bytes(-len(d) % 4)
        view = lambda b, i: b[js["bufferViews"][js["images"][i]["bufferView"]]["byteOffset"]:][:js["bufferViews"][js["images"][i]["bufferView"]]["byteLength"]]  # noqa: E731
        self.assertEqual(fit_size(js, binary, len(binary)), (binary, 0))
        out, n = fit_size(js, binary, 6_500_000)
        self.assertEqual((n, view(out, 1), view(out, 2)), (0, mask, mask))    # sharing the double one is enough
        self.assertLess(len(out), 6_500_000)
        out, n = fit_size(js, out, 5_000_000)
        self.assertEqual((n, view(out, 0), view(out, 3)), (1, colour, icon))  # the mask gives way before the colours
        self.assertEqual(Image.open(io.BytesIO(view(out, 2))).size, (512, 512))

    def test_global_masks(self):
        """Sable: the matcap and emission of the tattoos are limited by a Poiyomi global mask only."""
        from toon_params import MASK_PREFIX, Props, emissions, mask_pixels, matcaps
        tex = {"_GlobalMaskTexture0": "g0", "_GlobalMaskTexture1": "g1", "_MatcapMask": "m"}
        f = {"_MatcapEnable": 1, "_Matcap2Enable": 1, "_Matcap3Enable": 1, "_Matcap4Enable": 1, "_EnableEmission1": 1,
             "_Matcap2MaskGlobalMask": 1, "_Matcap2MaskGlobalMask_Body": 2, "_Matcap3MaskInvert": 1, "_Matcap4MaskGlobalMask": 9,
             "_EmissionMask1GlobalMask": 8, "_EmissionMask1GlobalMaskBlendType": 0}
        p = Props(f, {}, tex, "Body", lambda g: f"/{g}.png" if g else None)
        m = [x["mask"] for x in matcaps(p)]
        spec = lambda x: json.loads(x[len(MASK_PREFIX):])  # noqa: E731
        self.assertEqual(m[0], "/m.png")                        # a plain mask stays a path
        self.assertEqual(spec(m[1])["global"], {"tex": "/g0.png", "channel": 1, "blend": 2})
        self.assertTrue(spec(m[2])["invert"])
        self.assertIsNone(m[3])                                 # global texture 3 is empty (white)
        self.assertEqual(spec(emissions(p)[0]["mask"])["global"], {"tex": "/g1.png", "channel": 3, "blend": 0})
        px = lambda blend, **kw: list(mask_pixels({"global": {"blend": blend}, **kw}, bytes([0, 128, 255]), bytes([255, 128, 0]), 3))  # noqa: E731
        self.assertEqual(px(2), [0, 64, 0])
        self.assertEqual(px(2, invert=True), [255, 64, 0])
        self.assertEqual([px(0), px(5), px(4), px(1)], [[255, 128, 0], [255, 128, 255], [0, 128, 0], [0, 0, 255]])
        try:
            from PIL import Image
        except ImportError:
            return
        import io
        from vrm_patch import encode_image
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "g.png")
            Image.new("RGBA", (8, 4), (10, 200, 30, 255)).save(path)
            data, mime = encode_image(MASK_PREFIX + json.dumps({"tex": None, "channel": 0, "invert": False,
                                                                "global": {"tex": path, "channel": 1, "blend": 2}}), 4)
            im = Image.open(io.BytesIO(data))
            self.assertEqual((mime, im.size, im.getpixel((0, 0))), ("image/png", (4, 2), (200, 200, 200)))

    def test_bodies_keep_their_unmoved_part(self):
        """Mika: the second pass took everything from the arms, which no shape key moves."""
        be = ToolsHelper.blender_export()
        counts = {"Body": 145058, "Sleeve": 38440, **{f"Part{i}": 8000 for i in range(14)}}
        moving = {"Body": 85000}
        self.assertEqual(be.body_floors(counts, moving, 280000), {"Body": 115029})          # half of the 60058 unmoved
        self.assertEqual(be.body_floors(counts, moving, 140000), {"Body": 106020})          # 115029 does not fit: 35 %
        self.assertEqual(be.body_floors({"Coat": 50000}, {}, 10), {})                       # no shape keys: as before
        # Mizuki: a hat moves all of the hair; it gives way only when the rest would be left with next to nothing
        hair, hat = {"Hair": 64000, "Body": 57000, "Coat": 160000}, {"Hair": 64000, "Body": 20000}
        self.assertEqual(be.body_floors(hair, hat, 280000)["Hair"], 64000)
        self.assertEqual(be.body_floors(hair, hat, 130000), {"Hair": 32000, "Body": 32950})
        # many hidden clothes: they get their least if the visible parts leave room
        many = {f"Boots{i}": 20000 for i in range(25)}
        # both groups need more than there is: the visible body goes down to its least before the sum runs away
        need = 110000 // be.SMALL_MESH
        crowd = {f"C{i}": be.SMALL_MESH for i in range(2 * need)}
        moving = {"Body": 150000, **{f"C{i}": be.SMALL_MESH for i in range(need)}}
        on, off = be.split_budget({"Body": 200000, **{k: v for k, v in crowd.items() if k in moving}}, set(crowd), 280000, moving)
        self.assertGreater(off, int(280000 * be.HIDDEN_SHARE))
        self.assertLess(on + need * be.SMALL_MESH, 280000 * 1.05)
        on, off = be.split_budget({"Body": 200000, **many}, set(many), 280000)
        self.assertGreaterEqual(off, 100000)
        self.assertEqual(on + off, 280000)
        hidden = {f"Boots{i}": 20000 for i in range(8)}
        on, off = be.split_budget({**counts, **hidden}, set(hidden), 280000, moving)
        self.assertGreaterEqual(on, be.least(counts, {"Body": 115029}))                     # the body fits
        self.assertGreaterEqual(off, be.least(hidden, {}))                                  # and the boots keep a fifth
        self.assertEqual(on + off, 280000)
        left = {"Body": 121000, "Sleeve": 20000}                                            # second pass
        ratio = be.triangle_budget(left, 137000, fixed={"Body": 115029}).get("Body", 1.0)
        self.assertGreaterEqual(left["Body"] * ratio, 115028)

    def test_cutout_without_threshold_shows_everything(self):
        from toon_params import Props, alpha
        mat = lambda **f: alpha(Props({"_Mode": 1, **f}, {}, {}, None, lambda g: None), {})  # noqa: E731
        self.assertEqual(mat(_Cutoff=0)["alpha_mode"], "OPAQUE")
        for a2c in ({"_AlphaToCoverage": 1}, {"_AlphaToMask": 1}):  # Poiyomi 8 / 7
            self.assertEqual(mat(_Cutoff=0, **a2c), {"alpha_mode": "MASK", "alpha_cutoff": 0.5})
        self.assertEqual(mat(_Cutoff=0.5)["alpha_mode"], "MASK")

    def test_global_theme_colours(self):
        from toon_params import Props, saturate
        p = Props({"_EmissionColorThemeIndex": 2, "_GlobalThemeHue1": 0, "_GlobalThemeHue1_Hair": 0.5, "_GlobalThemeSaturation1": 0,
                   "_DecalColorThemeIndex": 5}, {"_EmissionColor": (1, 1, 1, 0.5), "_GlobalThemeColor1": (2, 0, 0, 1), "_DecalColor": (0, 1, 0, 1)},
                  {}, "Hair", None)
        self.assertEqual(p.c("_EmissionColor"), [0.0, 2.0, 2.0, 0.5])     # hue shifted, HDR and own alpha kept
        self.assertEqual(p.c("_DecalColor"), [0, 1, 0, 1])                  # AudioLink theme: own colour
        self.assertEqual(saturate([1.0, 0.0, 0.0, 1.0], -1.0), [0.3, 0.3, 0.3, 1.0])

    def test_missing_uv_channel_uses_the_last(self):
        be = ToolsHelper.blender_export()
        self.assertEqual([be.uv_channel(1, 3), be.uv_channel(2, 2), be.uv_channel(3, 2)], [1, 1, 1])
        self.assertIsNone(be.uv_channel(1, 1))  # only the texture's own layer: no tiles

    def test_shared_defaults_are_kept_as_base(self):
        import expressions
        a = self.toggle("a", {"shapes": {"Body": {"Slim": 100}}, "bones": {"Ear": 1.0}}, {"shapes": {"Body": {"Slim": 0}}, "bones": {"Ear": 0.0}})
        b = self.toggle("b", {"shapes": {"Body": {"Slim": 100}}}, {"shapes": {"Body": {"Slim": 50}}})
        base = expressions.drop_shared_defaults([a, b])
        self.assertEqual(base, {"shapes": {"Body": {"Slim": 100}}})
        self.assertEqual(a["effects"][0], {"bones": {"Ear": 1.0}})

    def test_picture_overview(self):
        import tempfile
        import check_report as cr
        shot = lambda name, flag: {"param": name, "name": name, "path": "Clothes", "value": 1, "option": "on", "with": "",  # noqa: E731
                                   "before": "base.jpg", "image": f"{name}.jpg", "flag": flag}
        with tempfile.TemporaryDirectory() as d:
            for av, text in (("test_A & B", json.dumps({"controls": 2, "shots": [shot("Coat", None), shot("Hat<", "same")]})), ("test_Bad", "{")):
                os.makedirs(os.path.join(d, av))
                with open(os.path.join(d, av, "result.json"), "w", encoding="utf-8") as f:
                    f.write(text)
            out, data = os.path.join(d, "o.html"), os.path.join(d, "daten.json")
            with open(data, "w", encoding="utf-8") as f:
                json.dump({"test_C": {"findings": []}}, f)
            cr.main(["", d, "-d", data, "-o", out])
            with open(out, encoding="utf-8") as f:
                page = f.read()
        self.assertLess(page.index("test_Bad"), page.index("test_A &amp; B"))  # broken ones first
        self.assertLess(page.index("Hat&lt;: on"), page.index("Coat: on"))     # flagged before the rest
        self.assertIn("test_A%20%26%20B/Coat.jpg", page)
        self.assertIn("Noch nicht im Spiel geprüft: test_C", page)


class ToolsHelper:
    @staticmethod
    def blender_export():
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export
        return blender_export


class ConverterCheckTests(unittest.TestCase):
    """Findings of task 032."""

    def test_strips_keep_more_triangles(self):
        be = ToolsHelper.blender_export()
        self.assertTrue(be.is_strips(66237, 113923, 140322))    # Kuroshi's hair: cards
        self.assertFalse(be.is_strips(7257, 54458, 101631))     # Marsh's hair: closed strands
        counts = {"Hair": 140322, "Outfit 1": 142098, "zAccs": 108150, "Outfit 2": 101661, "Body": 67042}
        moving = {"Outfit 1": 14768, "zAccs": 16434, "Outfit 2": 31739, "Body": 18506}
        strips = {"Hair": 56128, "Body": 0}
        floors = be.body_floors(counts, moving, 280000, strips)
        self.assertEqual(floors["Hair"], 56128)
        self.assertLessEqual(be.least(counts, floors), 280000)
        self.assertLess(floors["Outfit 1"], be.body_floors(counts, moving, 280000)["Outfit 1"])
        self.assertEqual(be.body_floors(counts, moving, 170000, strips), be.body_floors(counts, moving, 170000))  # does not fit
        self.assertEqual(be.body_floors(counts, moving, 280000, {"Body": 0}), be.body_floors(counts, moving, 280000))

    def test_room_for_strips(self):
        be = ToolsHelper.blender_export()
        counts = {"Hair": 140322, "Outfit 1": 142098, "zAccs": 108150, "Outfit 2": 101661, "Body": 67042}
        fine = {"Outfit 1": 62500, "zAccs": 50800, "Outfit 2": 58000, "Body": 36700}
        seen = {"Outfit 1": 57400, "zAccs": 43900, "Outfit 2": 48700, "Body": 31900}
        goal, mv, coarse = be.make_room(counts, set(), 280000, lambda c: seen if c else fine, {"Hair": 56128})
        self.assertEqual((goal, mv, coarse), (294000, seen, True))
        self.assertGreaterEqual(be.body_floors(counts, mv, goal, {"Hair": 56128})["Hair"], 42000)
        self.assertEqual(be.make_room(counts, set(), 280000, lambda c: fine, {"Body": 0}), (280000, fine, False))
        self.assertEqual(be.make_room(counts, {"Hair"}, 280000, lambda c: fine, {"Hair": 56128})[2], False)

    def test_deleted_parts_of_a_variant(self):
        import project_config as pc
        self.assertEqual(pc.object_file_id("Body_SFW"), 445979976004858733)
        self.assertEqual(pc.object_file_id("Body"), 635547659545568360)
        pr = pc.Project.__new__(pc.Project)
        pr.idx = {}
        ref = lambda i: {"fileID": i, "guid": "f" * 32, "type": 3}  # noqa: E731
        inst = {"m_SourcePrefab": ref(100100000), "m_Modification": {"m_Modifications": [],
                "m_RemovedGameObjects": [ref(445979976004858733), {"fileID": 5, "guid": "a" * 32}], "m_RemovedComponents": []}}
        self.assertEqual(pr.instance_overrides(inst, "f" * 32).removed, {445979976004858733})

    def test_parts_switched_off_in_the_avatar_instance(self):
        # task 033, Xilo: the scene switches spare clothes off via prefab overrides; the menu must switch them on again
        import project_config as pc
        from avatar_spec import mesh_active
        pr = pc.Project.__new__(pc.Project)
        pr.idx = {}
        ref = lambda i: {"fileID": i, "guid": "f" * 32, "type": 3}  # noqa: E731
        sweater, pants = pc.object_file_id("Clothing- Sweater"), pc.object_file_id("Clothing- Pants")
        mods = [{"target": ref(sweater), "propertyPath": "m_IsActive", "value": "0"},
                {"target": ref(pants), "propertyPath": "m_IsActive", "value": "1"},
                {"target": ref(pc.renderer_file_id("Hat")), "propertyPath": "m_Enabled", "value": 0}]
        ov = pr.instance_overrides({"m_SourcePrefab": ref(100100000), "m_Modification": {"m_Modifications": mods}}, "f" * 32)
        self.assertIs(ov.active[sweater], False)
        self.assertIs(ov.active[pants], True)
        self.assertIs(ov.enabled[pc.renderer_file_id("Hat")], False)
        scene = {"parents": [], "off": ["Clothing- Sweater"], "disabled": False}
        self.assertFalse(mesh_active({}, "Clothing- Sweater", scene=scene))                                   # idle: off
        self.assertTrue(mesh_active({("Clothing- Sweater", "m_IsActive"): 1.0}, "Clothing- Sweater", scene=scene))  # menu: on

    def test_suffix_from_the_material_tag(self):
        from avatar_spec import tagged_suffix
        from unity_assets import Material
        mat = Material("Body Tex", {"_Matcap3Intensity_BodyNoTatts": 0.0, "_Matcap3Intensity_BodyTex": 1.0}, {}, {})
        self.assertIsNone(tagged_suffix(mat))
        mat.tags = {"thry_rename_suffix": "BodyNoTatts"}
        self.assertEqual(tagged_suffix(mat), "BodyNoTatts")
        mat.tags = {"thry_rename_suffix": "Other"}   # nothing is renamed that way
        self.assertIsNone(tagged_suffix(mat))

    def test_theme_index_with_suffix(self):
        from toon_params import Props
        p = Props({"_DecalColor3ThemeIndex": 0, "_DecalColor3ThemeIndex__SKIN": 1},
                  {"_GlobalThemeColor0": (1, 0, 0, 1), "_DecalColor3": (1, 1, 1, 1)}, {}, "_SKIN", None)
        self.assertEqual(p.c("_DecalColor3")[:3], [1, 0, 0])

    def test_emission_tiling_blinking_and_light(self):
        import json
        from toon_params import MASK_PREFIX, Props, emission_level, emissions
        one = {"_EmissionColor": (1, 1, 1, 1)}
        plain = emissions(Props({"_EnableEmission": 1, "_EmissionStrength": 1}, one, {}, None, lambda g: g))[0]
        self.assertFalse({"mapSt", "maskSt", "blink", "lightBased"} & set(plain))
        f = {"_EnableEmission": 1, "_EmissionStrength": 0.5, "_EmissionBlinkingEnabled": 1, "_EmissiveBlink_Min": 1, "_EmissiveBlink_Max": 3,
             "_EmissiveBlink_Velocity": 2}
        st = {"_EmissionMap": (5, 5, 0, 0), "_EmissionMask": (10, 10, -0.3, 0)}
        e = emissions(Props(f, one, {"_EmissionMap": "m", "_EmissionMask": "k"}, None, lambda g: g), tex_st=st)[0]
        self.assertEqual((e["mapSt"], e["maskSt"]), ([5, 5, 0, 0], [10, 10, -0.3, 0]))
        self.assertEqual(e["strength"], emission_level([1, 1, 1], 1.5)[1])
        self.assertAlmostEqual(e["blink"][0] * e["strength"], emission_level([1, 1, 1], 0.5)[1], places=3)
        self.assertEqual(e["blink"][1:], [1.0, 2.0, 0.0])
        # Jun's blush: glows in the dark only; dark emissions keep the ratio for the menu
        e = emissions(Props({"_EnableEmission": 1, "_EmissionStrength": 0, "_EnableGITDEmission": 1}, one, {}, None, lambda g: g))[0]
        self.assertEqual((e["strength"], e["lightBased"]), (0.0, [1.0, 0.0, 0.0, 1.0]))
        # with a global mask the tiling is part of the calculated mask
        f = {"_EnableEmission": 1, "_EmissionStrength": 1, "_EmissionMask0GlobalMask": 1, "_EmissionMask0GlobalMaskBlendType": 2}
        e = emissions(Props(f, one, {"_EmissionMask": "k", "_GlobalMaskTexture0": "g"}, None, lambda g: g), tex_st=st)[0]
        self.assertNotIn("maskSt", e)
        self.assertEqual(json.loads(e["mask"][len(MASK_PREFIX):])["st"], [10, 10, -0.3, 0])

    def test_tiled_mask(self):
        from PIL import Image
        from vrm_patch import tiled
        im = Image.frombytes("L", (2, 2), bytes([10, 20, 30, 40]))  # top row first
        self.assertEqual(tiled(im, (2, 2, 0, 0), (4, 4)).tobytes(), bytes([10, 20] * 2 + [30, 40] * 2) * 2)
        self.assertEqual(tiled(im, (1, 1, 0.5, 0), (2, 2)).tobytes(), bytes([20, 10, 40, 30]))
        self.assertEqual(tiled(im, (1, -1, 0, 0), (2, 2)).tobytes(), bytes([30, 40, 10, 20]))


class Poiyomi11Tests(unittest.TestCase):
    """Poiyomi 10 and 11 (Toon and Pro): new and renamed material values."""

    TEX = staticmethod({"g": "/p/a.png", "m": "/p/m.png"}.get)

    @staticmethod
    def blender():
        import types
        for mod in ("bpy", "bmesh"):
            sys.modules.setdefault(mod, types.ModuleType(mod))
        import blender_export
        return blender_export

    def props(self, floats, colors=None, textures=None):
        from toon_params import Props
        return Props(floats, colors or {}, textures or {}, None, self.TEX)

    def test_rim_blur_replaces_sharpness(self):
        from toon_params import rims
        old = {"_EnableRimLighting": 1, "_RimWidth": 0.8, "_RimSharpness": 0.25}
        # upgraded by Poiyomi: blur = edge (0.79) - sharpness; the old sharpness may still be in the file
        new = {**old, "_RimLinear": 0, "_RimBlur": 0.54, "_RimSharpness": 0.9}
        self.assertEqual(rims(self.props(old)), rims(self.props(new)))
        self.assertEqual(rims(self.props({**new, "_RimWidth": 0})), [])  # width 0 = off
        self.assertEqual(rims(self.props({**old, "_RimBlur": 0.1}))[0]["sharpness"], 0.25)  # 9.3 has a blur for another style

    def test_mask_levels(self):
        from toon_params import MASK_PREFIX, apply_levels, mask, mask_levels, mask_pixels
        neutral = {"_AMLInputMin": (0,) * 4, "_AMLInputMax": (1,) * 4, "_AMLMidpoint": (0.5,) * 4, "_AMLOutputMin": (0,) * 4,
                   "_AMLOutputMax": (1,) * 4, "_AMLNormalize": (0,) * 4}
        self.assertEqual(mask(self.props({}, neutral, {"_A": "m"}), "_A", "_AInvert", "_AGlobalMask"), "/p/m.png")
        colors = {**neutral, "_AMLInputMin": (0.5, 0, 0, 0), "_AMLOutputMax": (0.5, 1, 1, 1)}
        spec = json.loads(mask(self.props({}, colors, {"_A": "m"}), "_A", "_AInvert", "_AGlobalMask")[len(MASK_PREFIX):])
        self.assertEqual(spec["levels"], [0.5, 1.0, 0.5, 0.0, 0.5])
        self.assertEqual(list(mask_pixels(spec, bytes([0, 255]), None, 2)), [0, 128])
        self.assertEqual(list(mask_pixels({**spec, "invert": True}, bytes([0, 255]), None, 2)), [128, 0])  # output range stays
        # normalised: the range counts between the darkest and brightest value of the texture
        p = self.props({}, {**neutral, "_AMLNormalize": (1,) * 4, "_AMLBoundsMin": (0.2,) * 4, "_AMLBoundsMax": (0.6,) * 4})
        self.assertEqual(mask_levels(p, "_A", 0), [0.2, 0.6, 0.5, 0.0, 1.0])
        self.assertAlmostEqual(apply_levels(0.25, [0, 1, 0.25, 0, 1]), 0.5)  # the midpoint becomes 0.5

    def test_global_mask_levels(self):
        from toon_params import MASK_PREFIX, mask, mask_pixels
        p = self.props({"_AGlobalMask": 1}, {"_GlobalMaskTexture0MLInvert": (1, 0, 0, 0)}, {"_A": "m", "_GlobalMaskTexture0": "g"})
        spec = json.loads(mask(p, "_A", "_AInvert", "_AGlobalMask")[len(MASK_PREFIX):])
        self.assertEqual(list(mask_pixels(spec, bytes([255, 255]), bytes([255, 0]), 2)), [0, 255])

    def test_rgba_mask_levels_and_vertex_colours(self):
        import io
        from PIL import Image
        from toon_params import MASK_PREFIX, rgb_mask
        from vrm_patch import encode_image
        f = {"_RGBMaskEnabled": 1}
        c = {"_RGBMaskMLInvert": (0, 1, 0, 0), "_RGBMaskVertexMask": (0, 0, 1, 0)}
        res = rgb_mask(self.props(f, c, {"_RGBMask": "m"}), {})
        self.assertEqual([x["index"] for x in res["layers"]], [0, 1, 3])  # blue depends on vertex colours
        spec = json.loads(res["mask"][len(MASK_PREFIX):])
        with tempfile.TemporaryDirectory() as d:
            spec["tex"] = os.path.join(d, "m.png")
            Image.new("RGBA", (2, 2), (10, 20, 30, 40)).save(spec["tex"])
            data, _ = encode_image(MASK_PREFIX + json.dumps(spec), 64)
        self.assertEqual(Image.open(io.BytesIO(data)).getpixel((0, 0)), (10, 235, 30, 40))
        self.assertEqual(rgb_mask(self.props(f, {}, {"_RGBMask": "m"}), {})["mask"], "/p/m.png")

    def test_pbr_lighting_and_outline_mask(self):
        from toon_params import MASK_PREFIX, lighting, outline
        res = lighting(self.props({"_LightingMode": 9, "_ShadowStrength": 0}))
        self.assertEqual((res["kind"], res["strength"]), ("lambert", 1.0))
        f = {"_EnableOutlines": 1, "_LineWidth": 1}
        self.assertEqual(outline(self.props(f, {}, {"_OutlineMask": "m"}))["mask"], "/p/m.png")
        self.assertIsNone(outline(self.props({**f, "_OutlineMaskChannel": 4}, {}, {"_OutlineMask": "m"}))["mask"])
        m = outline(self.props({**f, "_OutlineMaskChannel": 2}, {}, {"_OutlineMask": "m"}))["mask"]
        self.assertEqual(json.loads(m[len(MASK_PREFIX):])["channel"], 2)

    def test_theme_colours(self):
        base = {"_XThemeIndex": 1}
        colors = {"_GlobalThemeColor0": (0.5, 0.25, 0.25, 1)}
        get = lambda **f: self.props({**base, **f}, colors).c("_X")  # noqa: E731
        self.assertEqual(get(_GlobalThemeSaturationMethod0=1), [0.5, 0.25, 0.25, 1.0])
        self.assertEqual(get(_GlobalThemeSaturationMethod0=1, _GlobalThemeBrightness0=1), [1.0, 0.5, 0.5, 1.0])
        self.assertEqual(get(_GlobalThemeSaturationMethod0=1, _GlobalThemeSaturation0=1), [0.5, 0.0, 0.0, 1.0])
        grey = get(_GlobalThemeSaturationMethod0=1, _GlobalThemeSaturation0=-1)
        self.assertEqual(len(set(grey[:3])), 1)

    def test_alpha_map_mix(self):
        import numpy as np
        from toon_params import alpha
        be = self.blender()
        f = {"_Mode": 2, "_AlphaMaskBlendStrength": 1, "_AlphaMaskR": 0, "_AlphaMaskG": 1, "_AlphaMaskB": 0, "_AlphaMaskA": 0,
             "_AlphaMaskChannelBlendMode": 0, "_AlphaMaskGamma": 2}
        am = alpha(self.props(f, {"_AlphaMaskMinMax": (0.5, 1, 0, 1)}, {"_AlphaMask": "m"}), {})["alpha_mask"]
        got = be.alpha_map_values(np.array([[1, 0.25, 0, 0], [0, 0.75, 0, 0], [0, 1, 0, 0]], np.float32), am)
        np.testing.assert_allclose(got, [0, 0.25, 1], atol=1e-5)
        neutral = {**f, "_AlphaMaskR": 1, "_AlphaMaskG": 0, "_AlphaMaskGamma": 1}
        self.assertEqual(set(alpha(self.props(neutral, {}, {"_AlphaMask": "m"}), {})["alpha_mask"]),
                         {"texture", "mode", "invert", "scale", "offset", "st"})

    def test_chromatize_and_tint(self):
        import numpy as np
        be = self.blender()
        lin = np.array([[0.4, 0.2, 0.1], [0.3, 0.3, 0.3], [0.9, 0.1, 0.05]], np.float32)
        np.testing.assert_allclose(be.from_oklab(be.to_oklab(lin)), lin, atol=1e-5)
        grey = be.chromatize(lin, -1)
        np.testing.assert_allclose(grey, grey[:, :1].repeat(3, 1), atol=1e-3)
        strong = be.chromatize(lin, 10)
        self.assertTrue(((strong >= 0) & (strong <= 1)).all())
        np.testing.assert_allclose(strong[1], lin[1], atol=1e-3)  # grey has no colour to strengthen
        np.testing.assert_allclose(be.to_oklab(strong)[:, 0], be.to_oklab(lin)[:, 0], atol=1e-2)  # lightness stays
        blue = be.tint_pixels(lin, [0, 0, 1, 1])
        self.assertGreater(blue[0, 2], blue[0, 0])
        np.testing.assert_allclose(be.tint_pixels(lin, [0, 0, 1, 0]), lin)
        adj = {"gamma": 1.2, "chromatize": 0.5}
        self.assertEqual(be.runtime_color_slot({"color_adjust": adj})["color_adjust"], {"chromatize": 0.5})
        self.assertIsNone(be.runtime_color_slot({"color_adjust": {"gamma": 1.2}})["color_adjust"])

    def test_decal_fit_and_adjust(self):
        from PIL import Image
        from toon_params import Props, decals
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, "d.png")
            Image.new("RGB", (4, 2)).save(path)
            f = {"_DecalEnabled": 1, "_DecalColorAdjustEnabled": 1, "_DecalSaturation": -1, "_DecalGamma": 1}

            def one(**kw):
                return decals(Props({**f, **kw}, {}, {"_DecalTexture": "d"}, None, {"d": path}.get), {})[0][0]
            self.assertEqual(one()["scale"], [1, 1])
            self.assertEqual(one(_Decal0AspectRatioMode=1)["scale"], [1, 0.5])
            self.assertEqual(one(_Decal0AspectRatioMode=2)["scale"], [2, 1])
            self.assertEqual(one()["adjust"], {"saturation": -1.0})
            self.assertNotIn("adjust", one(_DecalColorAdjustEnabled=0))

    def test_package_table_knows_poiyomi_11(self):
        from unitypackage import load_table
        t = load_table()
        self.assertEqual(t["guids"]["57f087a000b2c1687ba083ae4f8854de"], ["poiyomi-pro", "11.0"])
        self.assertEqual(t["guids"]["1f5101c921ac040249ec82dc99b45ea6"], ["com.poiyomi.toon", "11.0"])


if __name__ == "__main__":
    unittest.main()
