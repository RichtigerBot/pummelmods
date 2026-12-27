using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

public class GlbTests
{
    /// <summary>Small glb: one triangle skinned to two joints, one material with an image, VRM 0 humanoid.</summary>
    internal static byte[] MakeGlb(bool vrm1 = false)
    {
        var bin = new MemoryStream();
        var w = new BinaryWriter(bin);
        // 0: positions (3 × VEC3 float)
        foreach (float f in new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }) w.Write(f);
        // 36: UV (3 × VEC2)
        foreach (float f in new float[] { 0, 0, 1, 0, 0, 0.25f }) w.Write(f);
        // 60: indices ushort 0,1,2 + 2 bytes padding
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)2); w.Write((ushort)0);
        // 68: JOINTS_0 ubyte VEC4 × 3
        for (int i = 0; i < 3; i++) { w.Write((byte)1); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); }
        // 80: WEIGHTS_0 ubyte normalised VEC4 × 3
        for (int i = 0; i < 3; i++) { w.Write((byte)255); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); }
        // 92: inverseBindMatrices 2 × MAT4 (identity, second with translation x=2)
        float[] id = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        foreach (float f in id) w.Write(f);
        float[] t = (float[])id.Clone(); t[12] = 2;
        foreach (float f in t) w.Write(f);
        // 220: image (4 bytes)
        w.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        w.Flush();
        byte[] b = bin.ToArray();

        var ext = vrm1
            ? new JObject { ["VRMC_vrm"] = new JObject { ["humanoid"] = new JObject { ["humanBones"] = new JObject { ["hips"] = new JObject { ["node"] = 1 } } } } }
            : new JObject { ["VRM"] = new JObject { ["humanoid"] = new JObject { ["humanBones"] = new JArray { new JObject { ["bone"] = "hips", ["node"] = 1 }, new JObject { ["bone"] = "spine", ["node"] = 2 } } } } };
        var js = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" },
            ["nodes"] = new JArray
            {
                new JObject { ["name"] = "Body", ["mesh"] = 0, ["skin"] = 0 },
                new JObject { ["name"] = "Hips", ["translation"] = new JArray(1, 2, 3), ["rotation"] = new JArray(0.1, 0.2, 0.3, 0.9), ["children"] = new JArray(2) },
                new JObject { ["name"] = "Spine", ["matrix"] = new JArray(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 5, 6, 7, 1) },
            },
            ["meshes"] = new JArray { new JObject { ["name"] = "m", ["primitives"] = new JArray { new JObject {
                ["attributes"] = new JObject { ["POSITION"] = 0, ["TEXCOORD_0"] = 1, ["JOINTS_0"] = 3, ["WEIGHTS_0"] = 4 },
                ["indices"] = 2, ["material"] = 0 } } } },
            ["skins"] = new JArray { new JObject { ["joints"] = new JArray(1, 2), ["inverseBindMatrices"] = 5 } },
            ["materials"] = new JArray { new JObject { ["name"] = "Hoodie", ["alphaMode"] = "MASK",
                ["pbrMetallicRoughness"] = new JObject { ["baseColorTexture"] = new JObject { ["index"] = 0 }, ["baseColorFactor"] = new JArray(1, 0.5, 0.5, 1) } } },
            ["textures"] = new JArray { new JObject { ["source"] = 0 } },
            ["images"] = new JArray { new JObject { ["bufferView"] = 6, ["mimeType"] = "image/png" } },
            ["bufferViews"] = new JArray
            {
                V(0, 36), V(36, 24), V(60, 6), V(68, 12), V(80, 12), V(92, 128), V(220, 4),
            },
            ["accessors"] = new JArray
            {
                A(0, 5126, 3, "VEC3"), A(1, 5126, 3, "VEC2"), A(2, 5123, 3, "SCALAR"), A(3, 5121, 3, "VEC4"),
                A(4, 5121, 3, "VEC4", normalized: true), A(5, 5126, 2, "MAT4"),
            },
            ["buffers"] = new JArray { new JObject { ["byteLength"] = b.Length } },
            ["extensions"] = ext,
        };
        return Pack(js, b);
    }

    /// <summary>JSON and binary buffer as a glb file.</summary>
    internal static byte[] Pack(JObject js, byte[] b)
    {
        byte[] jb = Encoding.UTF8.GetBytes(js.ToString(Newtonsoft.Json.Formatting.None));
        int jpad = (4 - jb.Length % 4) % 4;
        int bpad = (4 - b.Length % 4) % 4;
        var o = new MemoryStream();
        var ow = new BinaryWriter(o);
        ow.Write(0x46546C67u); ow.Write(2u); ow.Write((uint)(12 + 8 + jb.Length + jpad + 8 + b.Length + bpad));
        ow.Write((uint)(jb.Length + jpad)); ow.Write(0x4E4F534Au); ow.Write(jb); for (int i = 0; i < jpad; i++) ow.Write((byte)' ');
        ow.Write((uint)(b.Length + bpad)); ow.Write(0x004E4942u); ow.Write(b); for (int i = 0; i < bpad; i++) ow.Write((byte)0);
        ow.Flush();
        return o.ToArray();
    }

    private static JObject V(int off, int len) => new JObject { ["buffer"] = 0, ["byteOffset"] = off, ["byteLength"] = len };

    private static JObject A(int view, int ct, int count, string type, bool normalized = false)
    {
        var a = new JObject { ["bufferView"] = view, ["componentType"] = ct, ["count"] = count, ["type"] = type };
        if (normalized) a["normalized"] = true;
        return a;
    }

    [Fact]
    public void Reads_sparse_accessors()
    {
        // Blender writes morph targets sparse: no bufferView (all 0), then 2 changed vertices (index 1 and 3)
        var bin = new MemoryStream();
        var w = new BinaryWriter(bin);
        w.Write((ushort)1); w.Write((ushort)3);                       // 0: indices
        foreach (float f in new float[] { 1, 2, 3, 4, 5, 6 }) w.Write(f); // 4: values
        var js = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" },
            ["bufferViews"] = new JArray { V(0, 4), V(4, 24) },
            ["accessors"] = new JArray { new JObject {
                ["componentType"] = 5126, ["count"] = 4, ["type"] = "VEC3",
                ["sparse"] = new JObject {
                    ["count"] = 2,
                    ["indices"] = new JObject { ["bufferView"] = 0, ["componentType"] = 5123 },
                    ["values"] = new JObject { ["bufferView"] = 1 } } } },
            ["buffers"] = new JArray { new JObject { ["byteLength"] = 28 } },
        };
        var g = Glb.Parse(Pack(js, bin.ToArray()));
        Assert.Equal(new float[] { 0, 0, 0, 1, 2, 3, 0, 0, 0, 4, 5, 6 }, g.ReadFloats(0));
    }

    [Fact]
    public void Reads_accessors()
    {
        var g = Glb.Parse(MakeGlb());
        Assert.Equal(new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, g.ReadFloats(0));
        Assert.Equal(new[] { 0, 1, 2 }, g.ReadInts(2));
        Assert.Equal(1f, g.ReadFloats(4)[0], 3);
        Assert.Equal(new[] { 1, 0, 0, 0 }, g.ReadInts(3).Take(4));
    }

    [Fact]
    public void Humanoid_vrm0_and_vrm1()
    {
        Assert.Equal(new Dictionary<string, int> { ["hips"] = 1, ["spine"] = 2 }, Glb.Parse(MakeGlb()).HumanBones());
        Assert.Equal(new Dictionary<string, int> { ["hips"] = 1 }, Glb.Parse(MakeGlb(vrm1: true)).HumanBones());
    }

    [Fact]
    public void Not_glb_throws()
    {
        Assert.Throws<InvalidDataException>(() => Glb.Parse(new byte[30]));
        Assert.Throws<InvalidDataException>(() => Glb.Parse(new byte[3]));
    }

    [Fact]
    public void Model_in_unity_coordinates()
    {
        var m = AvatarModel.FromGlb(Glb.Parse(MakeGlb()));
        Assert.Equal(3, m.Nodes.Count);
        Assert.Equal(0, m.Nodes[2].Parent < 0 ? -1 : 0); // spine has a parent
        Assert.Equal(1, m.Nodes[2].Parent);
        Assert.Equal(new float[] { -1, 2, 3 }, m.Nodes[1].Translation);
        Assert.Equal(new float[] { 0.1f, -0.2f, -0.3f, 0.9f }, m.Nodes[1].Rotation);
        Assert.Equal(new float[] { -5, 6, 7 }, m.Nodes[2].Translation); // from matrix
        var p = m.Meshes[0].Primitives[0];
        Assert.Equal(new float[] { -1, 0, 0, 0, 1, 0, 0, 0, 1 }, p.Positions);
        Assert.Equal(new[] { 0, 2, 1 }, p.Indices); // reversed order
        Assert.Equal(1f, p.Uv[1]); // v = 1 - 0
        Assert.Equal(0.75f, p.Uv[5]);
        Assert.Equal(0, m.Materials[0].Image);
        Assert.Equal("MASK", m.Materials[0].AlphaMode);
        Assert.Equal(0.5f, m.Materials[0].Color[1]);
        Assert.Equal(4, m.Images[0].Length);
        Assert.Equal(new[] { 1, 2 }, m.Skins[0].Joints);
        Assert.Equal(-2f, m.Skins[0].Bindposes[16 + 12]); // translation x mirrored
        Assert.Equal(1, m.TriangleCount);
    }

    [Fact]
    public void Mirroring_a_matrix_is_self_inverse()
    {
        float[] m = Enumerable.Range(1, 16).Select(i => (float)i).ToArray();
        var c = (float[])m.Clone();
        Coords.Matrix(c, 0);
        Assert.Equal(-m[1], c[1]);   // r1,c0
        Assert.Equal(m[0], c[0]);    // r0,c0
        Assert.Equal(-m[12], c[12]); // r0,c3 (Translation x)
        Assert.Equal(m[5], c[5]);
        Coords.Matrix(c, 0);
        Assert.Equal(m, c);
    }
}

public class BoneMapTests
{
    [Fact]
    public void Fingers_follow_the_index_finger()
    {
        Assert.Equal("leftIndexProximal", BoneMap.FingerSource("leftMiddleProximal"));
        Assert.Equal("rightIndexDistal", BoneMap.FingerSource("rightLittleDistal"));
        Assert.Null(BoneMap.FingerSource("leftUpperArm"));
    }

    [Fact]
    public void Hands_and_fingers_turn_with_the_forearm()
    {
        Assert.Equal("leftLowerArm", BoneMap.FollowsArm("leftHand"));
        Assert.Equal("rightLowerArm", BoneMap.FollowsArm("rightLittleDistal"));
        Assert.Equal("leftLowerArm", BoneMap.FollowsArm("leftThumbProximal"));
        foreach (string b in new[] { "leftLowerArm", "leftFoot", "rightUpperLeg", "head", null })
            Assert.Null(BoneMap.FollowsArm(b));
    }

    [Fact]
    public void Without_upperChest_chest_takes_Spine2()
    {
        var r = BoneMap.Resolve(new[] { "hips", "spine", "chest", "leftRingIntermediate", "tail" });
        Assert.Equal("Hips", r["hips"]);
        Assert.Equal("Spine2", r["chest"]);
        Assert.Equal("LeftHandIndex2", r["leftRingIntermediate"]);
        Assert.False(r.ContainsKey("tail"));
    }

    [Fact]
    public void With_upperChest_chest_keeps_Spine1()
    {
        var r = BoneMap.Resolve(new[] { "chest", "upperChest" });
        Assert.Equal("Spine1", r["chest"]);
        Assert.Equal("Spine2", r["upperChest"]);
    }
}

public class AssignmentTests
{
    [Fact]
    public void Reads_config()
    {
        var a = AvatarAssignment.Parse("PlayerOne = Split.vrm; PlayerTwo=two ;broken; =x");
        Assert.Equal("Split.vrm", a["playerone"]);
        Assert.Equal("two", a["PlayerTwo"]);
        Assert.Equal(2, a.Count);
    }

    [Fact]
    public void Cleans_names()
    {
        Assert.Equal("Player Two", AvatarAssignment.CleanName("<color=#ff0000>Player Two</color>"));
        Assert.Equal("a_b", AvatarAssignment.CleanName("a/b"));
        Assert.Equal("Split.vrm", AvatarAssignment.Short("Split.vrm"));
        Assert.Equal("tiramisu_pup…", AvatarAssignment.Short("tiramisu_pup_light_v3.vrm"));
        Assert.Equal("", AvatarAssignment.Short(null));
    }

    [Fact]
    public void Finds_file()
    {
        var files = new[] { "Split.vrm", "playerone.vrm", "Other.glb" };
        var map = AvatarAssignment.Parse("PlayerTwo=Split");
        Assert.Equal("Split.vrm", AvatarAssignment.Resolve("PlayerTwo", map, files));
        Assert.Equal("playerone.vrm", AvatarAssignment.Resolve("PlayerOne", map, files));
        Assert.Equal("Other.glb", AvatarAssignment.Resolve("other", map, files));
        Assert.Null(AvatarAssignment.Resolve("Nobody", map, files));
        Assert.Null(AvatarAssignment.Resolve("PlayerTwo", AvatarAssignment.Parse("PlayerTwo=missing.vrm"), files));
        Assert.Null(AvatarAssignment.Resolve("", map, files));
    }

    [Fact]
    public void Own_avatar_independent_of_name()
    {
        var files = new[] { "Split.vrm", "Penelope.vrm" };
        var map = AvatarAssignment.Parse("");
        Assert.Equal("Split.vrm", AvatarAssignment.Resolve("Penelope", true, "Split", map, files));
        Assert.Equal("Penelope.vrm", AvatarAssignment.Resolve("Penelope", false, "Split", map, files));
        Assert.Equal("Penelope.vrm", AvatarAssignment.Resolve("Penelope", true, "missing.vrm", map, files));
        Assert.Equal("Penelope.vrm", AvatarAssignment.Resolve("Penelope", true, "", map, files));
    }
}

public class RealFileTests
{
    /// <summary>Only with AVATAR_TEST_FILE=/path/to/file.vrm (avatar files do not belong in the repo).</summary>
    [Fact]
    public void Loads_real_file_if_given()
    {
        string path = Environment.GetEnvironmentVariable("AVATAR_TEST_FILE");
        if (string.IsNullOrEmpty(path))
            return;
        var m = AvatarModel.FromGlb(Glb.Parse(File.ReadAllBytes(path)));
        Assert.True(m.HumanBones.ContainsKey("hips"));
        Assert.True(m.TriangleCount > 1000);
        Assert.NotEmpty(m.Skins);
        var resolved = BoneMap.Resolve(m.HumanBones.Keys);
        Assert.Equal("Spine2", resolved["chest"]);
        Console.WriteLine($"nodes {m.Nodes.Count}, meshes {m.Meshes.Count}, triangles {m.TriangleCount}, materials {m.Materials.Count}, images {m.Images.Count}, humanoid {m.HumanBones.Count}, mapped {resolved.Count}");
    }
}

namespace AvatarSkins.Tests
{
    public class ToonDataTests
    {
        [Xunit.Fact]
        public void Without_extras_null()
        {
            Xunit.Assert.Null(ToonData.FromExtras(Newtonsoft.Json.Linq.JObject.Parse("{\"name\":\"a\"}")));
        }

        [Xunit.Fact]
        public void Reads_tiling_blinking_and_light_of_an_emission()
        {
            var js = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""emission"":[{""map"":5,""strength"":1,
              ""mapSt"":[5,5,0,0],""maskSt"":[10,10,-0.3,0],""blink"":[0.4,1,2,0.5],""lightBased"":[1,0,0,0.5]}]}}}");
            var e = ToonData.FromExtras(js).Emissions[0];
            Xunit.Assert.Equal(new float[] { 5, 5, 0, 0 }, e.MapSt);
            Xunit.Assert.Equal(new[] { 10, 10, -0.3f, 0 }, e.MaskSt);
            Xunit.Assert.Equal(new[] { 0.4f, 1, 2, 0.5f }, e.Blink);
            Xunit.Assert.Equal(new[] { 1, 0, 0, 0.5f }, e.LightBased);
        }

        [Xunit.Fact]
        public void Reads_all_parts_and_limits_count()
        {
            var js = Newtonsoft.Json.Linq.JObject.Parse(@"{""name"":""Body_Body"",""extras"":{""avatarSkinsToon"":{
              ""rim"":[{""color"":[1,0.5,0.5,1],""width"":0.7,""mask"":-1},{""width"":0.3,""mask"":4},{""width"":0.1}],
              ""matcap"":[{""tex"":2,""mask"":-1,""add"":0.5,""hue"":0.73},{""tex"":3},{""tex"":3},{""tex"":3},{""tex"":3}],
              ""emission"":[{""map"":5,""mask"":6,""strength"":2,""baseColor"":true,""pan"":[0,-2.7]}],
              ""glitter"":{""frequency"":2000,""minMaxSize"":[0.2,0.4]},
              ""outline"":{""width"":0.25,""color"":[0.75,0.65,0.65,1],""mask"":7}}}}");
            var t = ToonData.FromExtras(js);
            Xunit.Assert.Equal(2, t.Rims.Count);
            Xunit.Assert.Equal(0.7f, t.Rims[0].Width);
            Xunit.Assert.Equal(0.5f, t.Rims[0].Color[1]);
            Xunit.Assert.Equal(4, t.Rims[1].Mask);
            Xunit.Assert.Equal(1f, t.Rims[1].Brightness);
            Xunit.Assert.Equal(4, t.Matcaps.Count);
            Xunit.Assert.Equal(0.73f, t.Matcaps[0].Hue);
            Xunit.Assert.Equal(-1, t.Matcaps[0].Mask);
            Xunit.Assert.Equal(new[] { 2, 3, 3, 3 }, System.Linq.Enumerable.ToArray(t.MatcapImages()));
            Xunit.Assert.True(t.Emissions[0].BaseColor);
            Xunit.Assert.Equal(-2.7f, t.Emissions[0].Pan[1]);
            Xunit.Assert.Equal(0f, t.Emissions[0].MaskPan[0]);
            Xunit.Assert.Equal(new float[] { 1, 1, 0, 0 }, t.Emissions[0].MapSt);   // files without the newer values
            Xunit.Assert.Equal(new float[] { 1, 1, 0, 0 }, t.Emissions[0].Blink);
            Xunit.Assert.Equal(new float[] { 1, 1, 0, 1 }, t.Emissions[0].LightBased);
            Xunit.Assert.Equal(2000f, t.Glitter.Frequency);
            Xunit.Assert.Equal(0.4f, t.Glitter.MinMaxSize[1]);
            Xunit.Assert.Equal(0.25f, t.Outline.Width);
            Xunit.Assert.Equal(7, t.Outline.Mask);
        }

        [Xunit.Fact]
        public void Rim_blend_mode_goes_into_shader_slot()
        {
            var t = ToonData.FromExtras(Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""rim"":[{""mode"":2},{}]}}}"));
            Xunit.Assert.Equal(2, t.Rims[0].Mode);
            Xunit.Assert.Equal(3f, t.Rims[0].ShaderOn);   // multiply
            Xunit.Assert.Equal(0, t.Rims[1].Mode);        // old files without mode: add as before
            Xunit.Assert.Equal(1f, t.Rims[1].ShaderOn);
            var clamped = ToonData.FromExtras(Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""rim"":[{""mode"":9},{""mode"":-3}]}}}"));
            Xunit.Assert.Equal(4, clamped.Rims[0].Mode);
            Xunit.Assert.Equal(0, clamped.Rims[1].Mode);
        }

        [Xunit.Fact]
        public void Reads_lighting()
        {
            var js = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""lighting"":{""kind"":""toon"",""strength"":1.5,""border"":0.55,""blur"":0,""color"":[0.7,0.7,0.8,1]}}}}");
            var l = ToonData.FromExtras(js).Lighting;
            Xunit.Assert.Equal(1, l.Kind);
            Xunit.Assert.Equal(1f, l.Strength);        // clamped
            Xunit.Assert.Equal(0.0001f, l.Blur);       // never 0 (division in the shader)
            Xunit.Assert.Equal(0.8f, l.Color[2]);
            var ramp = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""lighting"":{""kind"":""ramp"",""tex"":4,""offset"":-0.2}}}}");
            Xunit.Assert.Equal(4, ToonData.FromExtras(ramp).Lighting.Tex);
            var noTex = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""lighting"":{""kind"":""ramp"",""tex"":-1}}}}");
            Xunit.Assert.Null(ToonData.FromExtras(noTex).Lighting);   // flat instead
            Xunit.Assert.Null(ToonData.FromExtras(Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{}}}")).Lighting);
        }

        [Xunit.Fact]
        public void Reads_normal_map()
        {
            var js = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""normal"":{""tex"":3,""scale"":0.5,""st"":[2,2,0.5,0]}}}}");
            var n = ToonData.FromExtras(js).Normal;
            Xunit.Assert.Equal(3, n.Tex);
            Xunit.Assert.Equal(0.5f, n.Scale);
            Xunit.Assert.Equal(new[] { 2f, 2f, 0.5f, 0f }, n.St);
            var missing = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""normal"":{""tex"":-1,""scale"":1}}}}");
            Xunit.Assert.Null(ToonData.FromExtras(missing).Normal);
        }

        [Xunit.Fact]
        public void Null_textures_become_minus_one()
        {
            var js = Newtonsoft.Json.Linq.JObject.Parse(@"{""extras"":{""avatarSkinsToon"":{""matcap"":[{""tex"":null,""mask"":null}]}}}");
            var t = ToonData.FromExtras(js);
            Xunit.Assert.Equal(-1, t.Matcaps[0].Tex);
            Xunit.Assert.Empty(t.Rims);
            Xunit.Assert.Null(t.Glitter);
        }
    }
}

namespace AvatarSkins.Tests
{
    public class OwnPlayerTests
    {
        [Xunit.Theory]
        [Xunit.InlineData(true, false, 0, true)]   // me
        [Xunit.InlineData(true, true, 0, false)]   // host's bot
        [Xunit.InlineData(true, false, 1, false)]  // second local human (split screen)
        [Xunit.InlineData(false, false, 0, false)] // other player
        public void Only_first_local_human(bool local, bool ai, int idx, bool expected)
            => Xunit.Assert.Equal(expected, AvatarAssignment.IsOwn(local, ai, idx));
    }
}

namespace AvatarSkins.Tests
{
    public class SizeFitTests
    {
        [Xunit.Theory]
        [Xunit.InlineData("kopf", "head")]
        [Xunit.InlineData("", "head")]
        [Xunit.InlineData(null, "head")]
        [Xunit.InlineData("huefte", "hips")]
        [Xunit.InlineData("H\u00fcfte", "hips")]
        public void Reference_bone(string mode, string bone) => Xunit.Assert.Equal(bone, SizeFit.Bone(mode));

        [Xunit.Fact]
        public void Factors_multiply()
        {
            Xunit.Assert.Equal(0.5f * 0.8f * 1.25f, SizeFit.Scale(1f, 2f, 0.8f, 1.25f), 5);
            Xunit.Assert.Equal(0.5f, SizeFit.Scale(1f, 2f, 0f, -1f), 5);   // invalid factors = 1
            Xunit.Assert.Equal(0.9f, SizeFit.Scale(1f, 0f, 0.9f, 1f), 5);  // without height only the factor
        }
    }
}

namespace AvatarSkins.Tests
{
    public class AvatarCycleTests
    {
        private static readonly string[] Files = { "split.vrm", "Katrana.vrm", "notes.txt", "Bloom.glb" };

        [Xunit.Theory]
        [Xunit.InlineData("", "Bloom.glb")]            // default figure -> first file
        [Xunit.InlineData("Bloom.glb", "Katrana.vrm")]
        [Xunit.InlineData("Split", "")]                 // without extension, last file -> default figure
        [Xunit.InlineData("gone.vrm", "Bloom.glb")]    // unknown -> first file
        public void Order(string current, string expected)
            => Xunit.Assert.Equal(expected, AvatarCycle.Next(Files, current));
    }

    public class SyncProtocolTests
    {
        private static readonly string ShaA = new string('a', 64), ShaB = new string('b', 63) + "c";

        [Fact]
        public void Member_data_round_trip()
        {
            var m = new SyncProtocol.Member { Version = "0.4.0", NetUserId = 2, Name = "Player|Two", Sha = ShaA, Size = 123 };
            var d = SyncProtocol.DecodeMember(SyncProtocol.EncodeMember(m));
            Assert.Equal("0.4.0", d.Version);
            Assert.Equal(2, d.NetUserId);
            Assert.Equal("Player/Two", d.Name); // separator in the name is replaced
            Assert.Equal(ShaA, d.Sha);
            Assert.Equal(123, d.Size);
        }

        [Fact]
        public void Member_data_without_avatar()
        {
            var d = SyncProtocol.DecodeMember(SyncProtocol.EncodeMember(new SyncProtocol.Member { NetUserId = 0, Name = "x" }));
            Assert.Equal("", d.Sha);
            Assert.Equal(0, d.Size);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("avsk1|0.3.5|1|x")]           // old probe
        [InlineData("avsk2|v|notANumber|x||0")]
        public void Foreign_member_data_is_rejected(string s) => Assert.Null(SyncProtocol.DecodeMember(s));

        [Fact]
        public void Approval_list_filters_and_limits()
        {
            var set = SyncProtocol.DecodeApproved(SyncProtocol.EncodeApproved(new[] { ShaA, "broken", ShaB }));
            Assert.Equal(new HashSet<string> { ShaA, ShaB }, set);
            var many = Enumerable.Range(0, 500).Select(i => i.ToString("x64"));
            Assert.True(SyncProtocol.EncodeApproved(many).Length <= SyncProtocol.MaxLobbyValue);
        }

        [Fact]
        public void Message_round_trip()
        {
            var data = new byte[] { 9, 8, 7, 6 };
            var b = SyncProtocol.Encode(SyncProtocol.Kind.Chunk, ShaB, 5, 17, data, 1, 3);
            Assert.True(SyncProtocol.TryDecode(b, out var k, out var sha, out var idx, out var total, out var off));
            Assert.Equal(SyncProtocol.Kind.Chunk, k);
            Assert.Equal(ShaB, sha);
            Assert.Equal(5, idx);
            Assert.Equal(17, total);
            Assert.Equal(new byte[] { 8, 7, 6 }, b.Skip(off).ToArray());
            Assert.False(SyncProtocol.TryDecode(new byte[] { 9, 1, 2 }, out _, out _, out _, out _, out _));
            Assert.True(SyncProtocol.TryDecode(SyncProtocol.Encode(SyncProtocol.Kind.Have, ShaA, 0, 0), out var kh, out _, out _, out _, out _));
            Assert.Equal(SyncProtocol.Kind.Have, kh);
            Assert.Equal("21.0 MB in 14.0 s (1.50 MB/s)", Download.Rate(21 * 1048576L, 14));
        }

        [Fact]
        public void Download_window_retry_and_assembly()
        {
            int cs = SyncProtocol.ChunkSize;
            var src = new byte[cs * 10 + 5];
            new Random(1).NextBytes(src);
            var d = new Download(ShaA, src.Length, 42, 0);
            Assert.Equal(11, d.Total);
            var first = d.Requests(0);
            Assert.Equal(Enumerable.Range(0, Download.Window), first);   // at most the window size
            Assert.Empty(d.Requests(1));                                    // nothing new, nothing timed out
            Assert.False(d.Accept(0, src, 0, 10, 1));                       // wrong size
            for (int i = 1; i < Download.Window; i++)
                Assert.True(d.Accept(i, src, i * cs, cs, 1));
            var next = d.Requests(2);                                       // 0 still missing, window moves on
            Assert.Equal(new[] { 8, 9, 10 }, next);
            Assert.Equal(new[] { 0 }, d.Requests(2 + Download.Timeout + 0.1).Where(i => i == 0)); // timed out → again
            Assert.True(d.Accept(0, src, 0, cs, 9));
            Assert.True(d.Accept(8, src, 8 * cs, cs, 9));
            Assert.True(d.Accept(9, src, 9 * cs, cs, 9));
            Assert.True(d.Accept(10, src, 10 * cs, 5, 9));
            Assert.True(d.Accept(10, src, 10 * cs, 5, 9));                  // duplicates do no harm
            Assert.True(d.Complete);
            Assert.Equal(src, d.Data);
        }

        [Fact]
        public void Visibility_and_download_rules()
        {
            var ok = new HashSet<string> { ShaA };
            var no = new HashSet<string> { ShaB };
            Assert.True(SyncRules.Visible(ShaA, false, ok, no));
            Assert.False(SyncRules.Visible(ShaB, true, ok, no));             // rejected, also for the host
            string fresh = new string('d', 64);
            Assert.True(SyncRules.Visible(fresh, true, ok, no));               // host: preview
            Assert.False(SyncRules.Visible(fresh, false, ok, no));             // others: only after approval
            Assert.False(SyncRules.Visible("", true, ok, no));
            Assert.True(SyncRules.ShouldDownload(fresh, 100, 1000, false, no));
            Assert.False(SyncRules.ShouldDownload(fresh, 2000, 1000, false, no));
            Assert.False(SyncRules.ShouldDownload(fresh, 100, 1000, true, no));
            Assert.False(SyncRules.ShouldDownload(ShaB, 100, 1000, false, no));
            Assert.Equal("shares no avatar", SyncRules.Status("", 0, 1000, false, -1, false, ok, no));
            Assert.Equal("rejected", SyncRules.Status(ShaB, 100, 1000, true, -1, true, ok, no));
            Assert.Equal("too large", SyncRules.Status(fresh, 2000, 1000, false, -1, false, ok, no));
            Assert.Equal("loading 40 %", SyncRules.Status(fresh, 100, 1000, false, 40, false, ok, no));
            Assert.Equal("shown", SyncRules.Status(ShaA, 100, 1000, true, -1, false, ok, no));
            Assert.Equal("waiting for the host's approval", SyncRules.Status(fresh, 100, 1000, true, -1, false, ok, no));
            Assert.Equal(new[] { "B" }, SyncRules.MissingAt(new Dictionary<string, bool> { ["A"] = true, ["B"] = false }));
            Assert.Equal("waiting for your approval", SyncRules.Status(fresh, 100, 1000, true, -1, true, ok, no));
            Loc.Language = "de";
            try { Assert.Equal("wartet auf deine Freigabe", SyncRules.Status(fresh, 100, 1000, true, -1, true, ok, no)); }
            finally { Loc.Language = "en"; }
        }

        [Fact]
        public void Trusted_steam_ids()
        {
            var ids = SyncRules.ParseSteamIds(" 76561198000000001, 76561198000000002;abc 123 76561198000000001");
            Assert.Equal(new HashSet<ulong> { 76561198000000001, 76561198000000002 }, ids);   // garbage and too small numbers dropped
            Assert.Empty(SyncRules.ParseSteamIds(""));
            Assert.Empty(SyncRules.ParseSteamIds(null));
            var back = SyncRules.ParseSteamIds(SyncRules.FormatSteamIds(ids));
            Assert.Equal(ids, back);
        }

        [Fact]
        public void Readable_key_label()
        {
            Assert.Equal("F6", SyncRules.KeyLabel("F6", new string[0]));
            Assert.Equal("Ctrl+F6", SyncRules.KeyLabel("F6", new[] { "LeftControl" }));
            Assert.Equal("Shift+F4", SyncRules.KeyLabel("F4", new[] { "RightShift" }));
            Loc.Language = "de";
            try { Assert.Equal("Strg+F6", SyncRules.KeyLabel("F6", new[] { "LeftControl" })); }
            finally { Loc.Language = "en"; }
        }

        [Fact]
        public void Translations_keep_placeholders()
        {
            foreach (var kv in Loc.German)
                for (int i = 0; i < 4; i++)
                    Assert.True(kv.Key.Contains("{" + i) == kv.Value.Contains("{" + i), kv.Key);
            Assert.Equal("de", Loc.Resolve("auto", "German"));
            Assert.Equal("en", Loc.Resolve("auto", "French"));
            Assert.Equal("de", Loc.Resolve("de", "English"));
            Assert.Equal("en", Loc.Resolve("en", "German"));
            Assert.Equal("Unknown text", Loc.T("Unknown text"));
        }
    }

    public class AvatarSettingsTests
    {
        [Fact]
        public void Old_german_json_keys_are_read()
        {
            var de = AvatarSettings.FromJson("{\"groesse\": 1.2, \"helligkeit\": 0.7, \"hutHoehe\": 2, \"umhangAusblenden\": true}");
            Assert.Equal(1.2f, de.Size);
            Assert.Equal(0.7f, de.Exposure);
            Assert.Equal(2f, de.HatHeight);
            Assert.True(de.HideCape);
            var en = AvatarSettings.FromJson("{\"scale\": 1.5, \"groesse\": 1.2, \"hatScale\": 0.5, \"hideHat\": false}");
            Assert.Equal(1.5f, en.Size);   // English wins
            Assert.Equal(0.5f, en.HatSize);
            Assert.False(en.HideHat);
        }

        [Fact]
        public void Compact_round_trip()
        {
            var a = new AvatarSettings { Size = 1.1f, Exposure = 0.7f, Shade = 0.35f, HatSize = 0.5f, HatHeight = 1.2f, HideHat = true, HideCape = false };
            Assert.Equal("g=1.1;e=0.7;s=0.35;k=0.5;y=1.2;h=1;c=0", a.Encode());
            var b = AvatarSettings.Decode(a.Encode());
            Assert.Equal(a.Encode(), b.Encode());
        }

        [Fact]
        public void Values_are_clamped_and_nonsense_ignored()
        {
            var a = AvatarSettings.Decode("g=99;e=-1;s=5;h=yes;x=1;broken");
            Assert.Equal(3f, a.Size);
            Assert.Equal(0.05f, a.Exposure);
            Assert.Equal(1f, a.Shade);
            Assert.Null(a.HideHat);
            Assert.True(AvatarSettings.Decode("").IsEmpty);
        }

        [Fact]
        public void Json_file()
        {
            var a = AvatarSettings.FromJson("{\"groesse\": 1.2, \"helligkeit\": 0.6, \"hutGroesse\": 9, \"umhangAusblenden\": true}");
            Assert.Equal("g=1.2;e=0.6;k=3;c=1", a.Encode());
            Assert.True(AvatarSettings.FromJson("not json").IsEmpty);
            Assert.Equal("/x/Split.json", AvatarSettings.SidecarPath("/x/Split.vrm"));
            Assert.Equal(@"C:\a.b\Gemini.json", AvatarSettings.SidecarPath(@"C:\a.b\Gemini.vrm"));
        }

        [Fact]
        public void Settings_in_member_data()
        {
            var m = new SyncProtocol.Member { NetUserId = 1, Name = "x", Sha = new string('a', 64), Size = 5, Settings = "g=1.5;h=0" };
            var d = SyncProtocol.DecodeMember(SyncProtocol.EncodeMember(m));
            Assert.Equal("g=1.5;h=0", d.Settings);
            Assert.Equal("", SyncProtocol.DecodeMember("avsk2|v|1|x||0").Settings); // older 0.4.x without the field
        }
    }

    public class ConfigCompatTests
    {
        [Fact]
        public void Old_perf_log_key_of_0_8_0_is_removed()
        {
            // 0.8.0 wrote "PerfLogSeconds = 10" for everyone: it must not be taken over, so recording is off after the update
            Assert.Contains(new KeyValuePair<string, string>("Debug", "PerfLogSeconds"), ConfigCompat.Obsolete);
            Assert.Null(ConfigCompat.Find("Debug", "PerfLogEvery"));
        }

        [Fact]
        public void Old_radial_key_R_becomes_F()
        {
            var r = ConfigCompat.Find("Avatars", "RadialMenuKey").Value;
            Assert.Equal("Avatars", r.OldSection);
            Assert.Equal("RadialKey", r.OldKey);
            Assert.Equal("F", ConfigCompat.MapValue("RadialMenuKey", "R"));
            Assert.Equal("F", ConfigCompat.MapValue("RadialMenuKey", " r "));
            Assert.Equal("G", ConfigCompat.MapValue("RadialMenuKey", "G"));                         // chosen on purpose
            Assert.Equal("R + LeftShift", ConfigCompat.MapValue("RadialMenuKey", "R + LeftShift")); // not the old default
            Assert.Equal("R", ConfigCompat.MapValue("ToggleKey", "R"));                             // other keys untouched
        }

        [Fact]
        public void Renames_unique_and_english()
        {
            var news = new HashSet<string>();
            var olds = new HashSet<string>();
            foreach (var r in ConfigCompat.Renames)
            {
                Assert.True(news.Add(r.Section + "/" + r.Key), r.Key);
                Assert.True(olds.Add(r.OldSection + "/" + r.OldKey), r.OldKey);
                Assert.Matches("^[A-Za-z]+$", r.Key);
            }
            Assert.Equal("Eigener", ConfigCompat.Find("Avatars", "OwnAvatar").Value.OldKey);
            Assert.Equal("Aktiv", ConfigCompat.Find("Sync", "Enabled").Value.OldKey);
            Assert.Null(ConfigCompat.Find("Avatars", "Unknown"));
        }

        [Fact]
        public void Old_values_are_translated()
        {
            Assert.Equal("head", ConfigCompat.MapValue("FitTo", "kopf"));
            Assert.Equal("hips", ConfigCompat.MapValue("FitTo", "huefte"));
            Assert.Equal("hips", ConfigCompat.MapValue("FitTo", "Hüfte"));
            Assert.Equal("game", ConfigCompat.MapValue("Shader", "spiel"));
            Assert.Equal("toon", ConfigCompat.MapValue("Shader", "toon"));
            Assert.Equal("F6 + LeftControl", ConfigCompat.MapValue("RejectKey", "F6 + LeftControl"));
            Assert.Equal("hips", SizeFit.Bone(ConfigCompat.MapValue("FitTo", "huefte")));
            Assert.Equal("head", SizeFit.Bone("head"));
        }
    }
}

public class ServerSourceTests
{
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void Url_and_switch()
    {
        Assert.Equal("https://avatars.example.org/x", ServerSource.NormalizeUrl(" https://avatars.example.org/x/ "));
        Assert.Null(ServerSource.NormalizeUrl("ftp://host"));
        Assert.Null(ServerSource.NormalizeUrl("avatars.example.org"));
        Assert.Null(ServerSource.NormalizeUrl(""));
        var s = new ServerSource("https://a.example/", "tok");
        Assert.True(s.Enabled);
        Assert.Equal("https://a.example/v1/avatars/" + Sha, s.AvatarUrl(Sha));
        Assert.Equal("Bearer tok", s.AuthHeader);
        Assert.False(new ServerSource("https://a.example", " ").Enabled);
        Assert.False(new ServerSource("", "tok").Enabled);
        Assert.Equal("off (no [Sync] SourceUrl)", new ServerSource("", "tok").State());
    }

    [Fact]
    public void Download_falls_back_and_retries()
    {
        var s = new ServerSource("https://a.example", "tok");
        Assert.True(s.ShouldTry(Sha, 0));
        Assert.False(s.ShouldTry("nope", 0));
        Assert.Equal(ServerSource.Outcome.Missing, s.DownloadResult(Sha, 404, 10));
        Assert.False(s.ShouldTry(Sha, 20));                                   // P2P meanwhile
        Assert.True(s.ShouldTry(Sha, 10 + ServerSource.MissingRetry));
        Assert.Equal(ServerSource.Outcome.RetryLater, s.DownloadResult(Sha, 0, 100, "timeout"));
        Assert.Equal("on, last error: no connection (timeout)", s.State());
        Assert.False(s.ShouldTry(Sha, 150));
        Assert.Equal(ServerSource.Outcome.Done, s.DownloadResult(Sha, 200, 300));
        Assert.Equal("on", s.State());
        Assert.Equal(ServerSource.Outcome.Done, ServerSource.Classify(206));
    }

    [Fact]
    public void Wrong_token_turns_server_off()
    {
        var s = new ServerSource("https://a.example", "tok");
        Assert.Equal(ServerSource.Outcome.WrongToken, s.DownloadResult(Sha, 401, 0));
        Assert.False(s.Enabled);
        Assert.False(s.ShouldTry(Sha, 1000));
        Assert.False(s.ShouldUpload(Sha, 1000));
        Assert.Equal("token rejected, check [Sync] SourceToken", s.State());
    }

    [Fact]
    public void Upload_once_with_pause_after_errors()
    {
        var s = new ServerSource("https://a.example", "tok");
        Assert.True(s.ShouldUpload(Sha, 0));
        Assert.Equal(ServerSource.Outcome.RetryLater, s.UploadResult(Sha, 507, 0));
        Assert.False(s.ShouldUpload(Sha, 100));
        Assert.True(s.ShouldUpload(Sha, ServerSource.UploadRetry));
        Assert.Equal(ServerSource.Outcome.Done, s.UploadResult(Sha, 201, 400));
        Assert.True(s.IsUploaded(Sha));
        Assert.False(s.ShouldUpload(Sha, 10000));
        var t = new ServerSource("https://a.example", "tok");
        Assert.Equal(ServerSource.Outcome.GiveUp, t.UploadResult(Sha, 422, 0));   // server refuses the file: do not retry
        // 413 with the reason in the status window (before: only "HTTP 413")
        var u = new ServerSource("https://a.example", "tok");
        Assert.Equal(ServerSource.Outcome.GiveUp, u.UploadResult(Sha, 413, 0, null, "{\"error\": \"larger than 40 MB\"}"));
        Assert.Equal("on, last error: HTTP 413: larger than 40 MB", u.State());
        Assert.Equal("HTTP 413: too large for the proxy in front of the server", ServerSource.Describe(413, null, "<html><head><title>413 Request Entity Too Large</title>"));
        Assert.Equal("HTTP 500", ServerSource.Describe(500, "x", ""));
        Assert.False(t.ShouldUpload(Sha, 10000));
        Assert.Equal("on, last error: HTTP 422", t.State());
    }
}

public class GlbTriangleTests
{
    [Fact]
    public void Counts_triangles_from_json_only()
    {
        byte[] data = GlbTests.MakeGlb();
        var json = Glb.ReadJson(new MemoryStream(data));
        Assert.Equal(1, Glb.TriangleCount(json));
        Assert.Equal(Glb.TriangleCount(Glb.Parse(data).Json), Glb.TriangleCount(json));
        var j = JObject.Parse(@"{""accessors"":[{""count"":30},{""count"":12}],""meshes"":[{""primitives"":[
            {""attributes"":{""POSITION"":0},""indices"":1},{""attributes"":{""POSITION"":0}},{""attributes"":{""POSITION"":0},""mode"":1}]}]}");
        Assert.Equal(4 + 10, Glb.TriangleCount(j));   // indexed, unindexed; lines ignored
        Assert.Throws<InvalidDataException>(() => Glb.ReadJson(new MemoryStream(new byte[] { 1, 2, 3 })));
    }
}

public class DownloadMissingTests
{
    [Fact]
    public void Short_missing_answers_keep_the_download()
    {
        var d = new Download(new string('a', 64), SyncProtocol.ChunkSize * 3L, 1, 0);
        Assert.False(d.OwnerMissing(1));                       // first "not offered": keep going
        Assert.False(d.OwnerMissing(1 + Download.MissingGrace - 1));
        var chunk = new byte[SyncProtocol.ChunkSize];
        Assert.True(d.Accept(0, chunk, 0, chunk.Length, 25));  // chunks arrive again
        Assert.False(d.OwnerMissing(26));                      // timer starts over
        Assert.True(d.OwnerMissing(26 + Download.MissingGrace));
        Assert.Equal(1, d.Received);
    }
}

public class InviteCodeTests
{
    [Fact]
    public void Roundtrip_and_tolerant_input()
    {
        string code = InviteCode.Encode("https://avatars.example.org/", "tok+en/with=chars");
        Assert.StartsWith("AVS1-", code);
        Assert.DoesNotContain("=", code);
        Assert.True(InviteCode.TryDecode("  \"" + code.Substring(0, 10) + "\n" + code.Substring(10) + "\" ", out var url, out var token));
        Assert.Equal("https://avatars.example.org", url);
        Assert.Equal("tok+en/with=chars", token);
    }

    [Fact]
    public void Rejects_invalid_codes()
    {
        Assert.Null(InviteCode.Encode("ftp://x", "t"));
        Assert.Null(InviteCode.Encode("https://x", " "));
        Assert.False(InviteCode.TryDecode(null, out _, out _));
        Assert.False(InviteCode.TryDecode("hello", out _, out _));
        Assert.False(InviteCode.TryDecode("AVS1-!!!", out _, out _));
        string noToken = "AVS1-" + Convert.ToBase64String(Encoding.UTF8.GetBytes("https://x\n")).TrimEnd('=');
        Assert.False(InviteCode.TryDecode(noToken, out _, out _));
        string badUrl = "AVS1-" + Convert.ToBase64String(Encoding.UTF8.GetBytes("file:///etc\ntok")).TrimEnd('=');
        Assert.False(InviteCode.TryDecode(badUrl, out _, out _));
    }
}

public class SyncRulesShareTests
{
    [Fact]
    public void Always_share_and_friend_approval()
    {
        var confirmed = new HashSet<string> { "a" };
        Assert.True(SyncRules.OwnConfirmed("b", true, confirmed));
        Assert.True(SyncRules.OwnConfirmed("a", false, confirmed));
        Assert.False(SyncRules.OwnConfirmed("b", false, confirmed));
        Assert.False(SyncRules.OwnConfirmed(null, true, confirmed));
        Assert.Equal("Steam friend", SyncRules.AutoApproveReason(false, false, true));
        Assert.Equal("trusted Steam ID", SyncRules.AutoApproveReason(false, true, true));
        Assert.Null(SyncRules.AutoApproveReason(false, false, false));
    }
}

public class UpdateInfoTests
{
    private static string Rel(string tag, string ver, string digest = null, bool pre = false, bool draft = false, string asset = null)
        => $@"{{""tag_name"":""{tag}"",""prerelease"":{(pre ? "true" : "false")},""draft"":{(draft ? "true" : "false")},""html_url"":""https://github.com/x"",
              ""assets"":[{{""name"":""{asset ?? "AvatarSkins-PummelParty-" + ver + ".zip"}"",""size"":1234,
              ""digest"":""{digest ?? "sha256:" + new string('a', 64)}"",""browser_download_url"":""https://github.com/x/{ver}.zip""}}]}}";

    [Fact]
    public void Picks_highest_stable_release_with_digest()
    {
        string json = "[" + string.Join(",",
            Rel("avatar-skins-v0.7.3", "0.7.3"),
            Rel("avatar-skins-v0.10.0", "0.10.0", pre: true),
            Rel("avatar-skins-v0.9.0", "0.9.0", digest: "md5:abc"),
            Rel("avatar-skins-v0.8.1", "0.8.1", draft: true),
            Rel("host-tools-v9.0.0", "9.0.0"),
            Rel("avatar-skins-v0.8.0", "0.8.0"),
            Rel("avatar-skins-v0.8.2", "0.8.2", asset: "Other.zip")) + "]";
        var r = UpdateInfo.Latest(json);
        Assert.Equal("0.8.0", r.Version);
        Assert.Equal(new string('a', 64), r.Sha256);
        Assert.Equal("https://github.com/x/0.8.0.zip", r.ZipUrl);
        Assert.Null(UpdateInfo.Latest("not json"));
        Assert.Null(UpdateInfo.Latest("[]"));
    }

    [Fact]
    public void Version_compare_and_offer()
    {
        Assert.True(UpdateInfo.Compare("0.10.0", "0.9.9") > 0);
        Assert.Equal(0, UpdateInfo.Compare("0.8", "0.8.0"));
        Assert.True(UpdateInfo.Compare("0.7.3", "x") > 0);
        Assert.Null(UpdateInfo.ParseVersion("0.8.0-beta"));
        var r = new UpdateInfo.Release { Version = "0.8.0" };
        Assert.True(UpdateInfo.ShouldOffer(r, "0.7.3", ""));
        Assert.False(UpdateInfo.ShouldOffer(r, "0.8.0", ""));
        Assert.False(UpdateInfo.ShouldOffer(r, "0.7.3", "0.8.0"));
        Assert.False(UpdateInfo.ShouldOffer(null, "0.7.3", ""));
    }

    [Fact]
    public void Only_plugin_and_patcher_files_are_updated()
    {
        const string root = "AvatarSkins-PummelParty-0.8.0/Into-the-game-folder/";
        Assert.Equal("plugins/AvatarSkins/AvatarSkins.dll", UpdateInfo.TargetFor(root + "BepInEx/plugins/AvatarSkins/AvatarSkins.dll"));
        Assert.Equal("patchers/AvatarSkins/AvatarSkins.Updater.dll", UpdateInfo.TargetFor(root + "BepInEx/patchers/AvatarSkins/AvatarSkins.Updater.dll"));
        Assert.Null(UpdateInfo.TargetFor(root + "BepInEx/core/BepInEx.dll"));
        Assert.Null(UpdateInfo.TargetFor(root + "BepInEx/plugins/Other/x.dll"));
        Assert.Null(UpdateInfo.TargetFor(root + "BepInEx/plugins/AvatarSkins/../../core/BepInEx.dll"));
        Assert.Null(UpdateInfo.TargetFor(root + "BepInEx/plugins/AvatarSkins/"));
        Assert.Null(UpdateInfo.TargetFor(root + "BepInEx/data/avatar-skins/PUT-VRM-FILES-HERE.txt"));
        Assert.Null(UpdateInfo.TargetFor("AvatarSkins-PummelParty-0.8.0/Converter/BepInEx/plugins/AvatarSkins/x.dll"));
    }

    [Fact]
    public void Apply_moves_only_complete_staging()
    {
        string root = Path.Combine(Path.GetTempPath(), "avs-upd-" + Guid.NewGuid().ToString("N"));
        try
        {
            string stage = Path.Combine(root, UpdateApply.StagingDir);
            var log = new List<string>();
            Directory.CreateDirectory(Path.Combine(stage, "plugins", "AvatarSkins"));
            File.WriteAllText(Path.Combine(stage, "plugins", "AvatarSkins", "AvatarSkins.dll"), "new");
            Assert.Null(UpdateApply.Apply(root, null, log.Add));           // no ready.txt: incomplete, removed
            Assert.False(Directory.Exists(stage));

            Directory.CreateDirectory(Path.Combine(root, "plugins", "AvatarSkins"));
            File.WriteAllText(Path.Combine(root, "plugins", "AvatarSkins", "AvatarSkins.dll"), "old");
            Directory.CreateDirectory(Path.Combine(stage, "plugins", "AvatarSkins"));
            Directory.CreateDirectory(Path.Combine(stage, "patchers", "AvatarSkins"));
            File.WriteAllText(Path.Combine(stage, "plugins", "AvatarSkins", "AvatarSkins.dll"), "new");
            File.WriteAllText(Path.Combine(stage, "patchers", "AvatarSkins", "AvatarSkins.Updater.dll"), "new patcher");
            File.WriteAllText(Path.Combine(stage, UpdateApply.ReadyFile), "0.8.0\n");
            string self = Path.Combine(root, "patchers", "AvatarSkins", "AvatarSkins.Updater.dll");
            Assert.Equal("0.8.0", UpdateApply.Apply(root, self, log.Add));
            Assert.Equal("new", File.ReadAllText(Path.Combine(root, "plugins", "AvatarSkins", "AvatarSkins.dll")));
            Assert.False(File.Exists(self));                               // running patcher is skipped
            Assert.False(Directory.Exists(stage));
            Assert.Null(UpdateApply.Apply(root, self, log.Add));           // nothing staged
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}

public class FrameStatsTests
{
    [Fact]
    public void Average_and_one_percent_low()
    {
        var s = new FrameStats();
        for (int i = 0; i < 99; i++) s.Add(0.01f);   // 100 fps
        s.Add(0.05f);                                 // one 50 ms hitch
        Assert.Equal(100, s.Count);
        Assert.InRange(s.AvgFps, 96, 97);             // 100 frames in 1.04 s
        Assert.InRange(s.Low1Fps, 19.9, 20.1);
        Assert.InRange(s.MaxMs, 49.9, 50.1);
        s.Add(0); s.Add(-1);                           // ignored
        Assert.Equal(100, s.Count);
        s.Clear();
        Assert.Equal(0, s.AvgFps);
    }
}

public class PerfRulesTests
{
    [Fact]
    public void Bottleneck_classification()
    {
        Assert.Equal("gpu", PerfRules.Bottleneck(20, 8, 19, false));
        Assert.Equal("cpu", PerfRules.Bottleneck(20, 19, 6, false));
        Assert.Equal("vsync/cap", PerfRules.Bottleneck(4.2, 2, 2, true));
        Assert.Equal("mixed", PerfRules.Bottleneck(20, 14, 13, false));
        Assert.Equal("unknown", PerfRules.Bottleneck(20, 0, 0, false));
        Assert.Equal("", PerfRules.Bottleneck(0, 5, 5, false));
    }

    [Fact]
    public void Folder_link_and_status_key_clash_with_the_mod_menu()
    {
        Assert.Equal("file:///Z:/home/user/Pummel%20Party/BepInEx/data/avatar-skins/",
            FolderLink.Url(@"Z:\home\user\Pummel Party\BepInEx\data\avatar-skins"));
        Assert.Equal("file:///C:/a%23b/", FolderLink.Url("C:/a#b/"));
        Assert.Equal("file:///home/x/", FolderLink.Url("/home/x"));
        // winebrowser needs the drive letter; a Unix path URL reached xdg-open as "file://home\user\…" (nothing opened)
        Assert.Equal("file:///Z:/home/user/Pummel%20Party/", FolderLink.WineUrl(@"Z:\home\user\Pummel Party"));
        Assert.Equal("file:///Z:/home/user/x/", FolderLink.WineUrl("/home/user/x"));
        Assert.Equal("file:///C:/Games/avatars/", FolderLink.WineUrl(@"C:\Games\avatars"));
        Assert.True(FolderLink.StatusKeyClashes("F4", false, true));
        Assert.False(FolderLink.StatusKeyClashes("F4", true, true));
        Assert.False(FolderLink.StatusKeyClashes("F4", false, false));
        Assert.False(FolderLink.StatusKeyClashes("F6", false, true));
    }
}
