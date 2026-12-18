using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    public sealed class NodeData
    {
        public string Name;
        public int Parent = -1;
        public float[] Translation = { 0, 0, 0 };
        /// <summary>Unity-Quaternion x, y, z, w.</summary>
        public float[] Rotation = { 0, 0, 0, 1 };
        public float[] Scale = { 1, 1, 1 };
        public int Mesh = -1;
        public int Skin = -1;
    }

    public sealed class PrimitiveData
    {
        public float[] Positions;
        public float[] Normals;
        public float[] Uv;
        public int[] Joints;
        public float[] Weights;
        public int[] Indices;
        public int Material = -1;
        /// <summary>Morph target position deltas (Unity coordinates), one per mesh target name; null entries allowed.</summary>
        public readonly List<float[]> Targets = new List<float[]>();
        public int VertexCount => Positions.Length / 3;
    }

    public sealed class MeshData
    {
        public string Name;
        public readonly List<PrimitiveData> Primitives = new List<PrimitiveData>();
        /// <summary>Morph target names (extras.targetNames), become blendshapes.</summary>
        public readonly List<string> TargetNames = new List<string>();
    }

    public sealed class SkinData
    {
        public int[] Joints;
        /// <summary>16 values per joint, column-major (like glTF), already in Unity coordinates.</summary>
        public float[] Bindposes;
    }

    public sealed class MaterialData
    {
        public string Name;
        public int Image = -1;
        public float[] Color = { 1, 1, 1, 1 };
        public string AlphaMode = "OPAQUE";
        public float AlphaCutoff = 0.5f;
        /// <summary>BLEND that also writes depth (extras.avatarSkinsZWrite = alpha limit), 0 = plain blending.</summary>
        public float ZWriteCutoff;
        public bool DoubleSided;
        /// <summary>Toon shader values, null if none.</summary>
        public ToonData Toon;
        /// <summary>Slot name for the in-game menu (extras.avatarSkinsSlot), null if none.</summary>
        public string Slot;
        /// <summary>Default main colour applied by the shader (extras.avatarSkinsColor), null if baked into the texture.</summary>
        public ColorSetting RuntimeColor;
        /// <summary>Decals the shader draws (extras.avatarSkinsDecals), null if baked into the texture.</summary>
        public DecalData RuntimeDecals;
        /// <summary>Material the menu swaps onto a slot (extras.avatarSkinsVariant): mesh, slot and Unity material name;
        /// null if it is an ordinary material.</summary>
        public string VariantMesh, VariantSlot, VariantName;

        /// <summary>Key of a swapped-in material: mesh, slot (without tile suffix) and material name.</summary>
        public static string VariantKey(string mesh, string slot, string name) => mesh + "\n" + slot + "\n" + name;
    }

    /// <summary>
    /// Avatar data from a glb/VRM, converted to the Unity coordinate system (X mirrored, UV V flipped,
    /// triangles reversed). No Unity dependency.
    /// </summary>
    public sealed class AvatarModel
    {
        public readonly List<NodeData> Nodes = new List<NodeData>();
        public readonly List<MeshData> Meshes = new List<MeshData>();
        public readonly List<SkinData> Skins = new List<SkinData>();
        public readonly List<MaterialData> Materials = new List<MaterialData>();
        public readonly List<byte[]> Images = new List<byte[]>();
        public Dictionary<string, int> HumanBones = new Dictionary<string, int>();
        /// <summary>Avatar scale factor from extras.avatarSkins.scale (converter, --scale), default 1.</summary>
        public float Scale = 1f;
        /// <summary>In-game menu from extras.avatarSkins.expressions (empty if none).</summary>
        public ExpressionData Expressions = new ExpressionData();

        public int TriangleCount
        {
            get
            {
                int n = 0;
                foreach (var m in Meshes)
                    foreach (var p in m.Primitives)
                        n += p.Indices.Length / 3;
                return n;
            }
        }

        public static AvatarModel FromGlb(Glb glb)
        {
            var model = new AvatarModel();
            var js = glb.Json;

            var nodes = js["nodes"] as JArray ?? new JArray();
            for (int i = 0; i < nodes.Count; i++)
                model.Nodes.Add(ReadNode((JObject)nodes[i]));
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i]["children"] is JArray ch)
                    foreach (var c in ch)
                        model.Nodes[(int)c].Parent = i;

            if (js["meshes"] is JArray meshes)
                foreach (JObject m in meshes)
                    model.Meshes.Add(ReadMesh(glb, m));

            if (js["skins"] is JArray skins)
                foreach (JObject s in skins)
                    model.Skins.Add(ReadSkin(glb, s));

            var textures = js["textures"] as JArray;
            if (js["materials"] is JArray mats)
                foreach (JObject m in mats)
                    model.Materials.Add(ReadMaterial(m, textures));

            if (js["images"] is JArray imgs)
                foreach (JObject im in imgs)
                    model.Images.Add(im["bufferView"] != null ? glb.ReadView((int)im["bufferView"]) : null);

            model.HumanBones = glb.HumanBones();
            float? sc = (float?)(js["extras"]?["avatarSkins"]?["scale"]);
            if (sc.HasValue && sc.Value > 0.01f && sc.Value < 100f)
                model.Scale = sc.Value;
            model.Expressions = ExpressionData.FromJson(js["extras"]?["avatarSkins"]?["expressions"]);
            return model;
        }

        private static NodeData ReadNode(JObject n)
        {
            var d = new NodeData { Name = (string)n["name"] ?? "" };
            if (n["matrix"] is JArray mat)
            {
                var m = new float[16];
                for (int i = 0; i < 16; i++)
                    m[i] = (float)mat[i];
                Decompose(m, out var t, out var r, out var s);
                d.Translation = t;
                d.Rotation = r;
                d.Scale = s;
            }
            else
            {
                if (n["translation"] is JArray t)
                    d.Translation = new[] { (float)t[0], (float)t[1], (float)t[2] };
                if (n["rotation"] is JArray r)
                    d.Rotation = new[] { (float)r[0], (float)r[1], (float)r[2], (float)r[3] };
                if (n["scale"] is JArray s)
                    d.Scale = new[] { (float)s[0], (float)s[1], (float)s[2] };
            }
            d.Translation = Coords.Position(d.Translation);
            d.Rotation = Coords.Rotation(d.Rotation);
            d.Mesh = (int?)n["mesh"] ?? -1;
            d.Skin = (int?)n["skin"] ?? -1;
            return d;
        }

        private static MeshData ReadMesh(Glb glb, JObject m)
        {
            var md = new MeshData { Name = (string)m["name"] ?? "" };
            if (m["extras"]?["targetNames"] is JArray names)
                foreach (var n in names)
                    md.TargetNames.Add((string)n ?? "");
            foreach (JObject p in (JArray)m["primitives"])
            {
                int mode = (int?)p["mode"] ?? 4;
                if (mode != 4)
                    continue; // triangles only
                var attrs = (JObject)p["attributes"];
                if (attrs["POSITION"] == null)
                    continue;
                var pd = new PrimitiveData
                {
                    Positions = Coords.Positions(glb.ReadFloats((int)attrs["POSITION"])),
                    Material = (int?)p["material"] ?? -1,
                };
                if (attrs["NORMAL"] != null)
                    pd.Normals = Coords.Positions(glb.ReadFloats((int)attrs["NORMAL"]));
                if (attrs["TEXCOORD_0"] != null)
                    pd.Uv = Coords.Uvs(glb.ReadFloats((int)attrs["TEXCOORD_0"]));
                if (attrs["JOINTS_0"] != null)
                    pd.Joints = glb.ReadInts((int)attrs["JOINTS_0"]);
                if (attrs["WEIGHTS_0"] != null)
                    pd.Weights = glb.ReadFloats((int)attrs["WEIGHTS_0"]);
                int[] idx;
                if (p["indices"] != null)
                    idx = glb.ReadInts((int)p["indices"]);
                else
                {
                    idx = new int[pd.VertexCount];
                    for (int i = 0; i < idx.Length; i++)
                        idx[i] = i;
                }
                pd.Indices = Coords.FlipWinding(idx);
                if (p["targets"] is JArray targets)
                    foreach (var t in targets)
                    {
                        int? acc = (int?)t["POSITION"];
                        var d = acc.HasValue ? Coords.Positions(glb.ReadFloats(acc.Value)) : null;
                        pd.Targets.Add(d != null && d.Length == pd.Positions.Length ? d : null);
                    }
                md.Primitives.Add(pd);
            }
            return md;
        }

        private static SkinData ReadSkin(Glb glb, JObject s)
        {
            var joints = new List<int>();
            foreach (var j in (JArray)s["joints"])
                joints.Add((int)j);
            float[] ibm;
            if (s["inverseBindMatrices"] != null)
                ibm = glb.ReadFloats((int)s["inverseBindMatrices"]);
            else
            {
                ibm = new float[joints.Count * 16];
                for (int i = 0; i < joints.Count; i++)
                    for (int k = 0; k < 4; k++)
                        ibm[i * 16 + k * 5] = 1;
            }
            if (ibm.Length != joints.Count * 16)
                throw new InvalidDataException("inverseBindMatrices do not match the joint count.");
            for (int i = 0; i < joints.Count; i++)
                Coords.Matrix(ibm, i * 16);
            return new SkinData { Joints = joints.ToArray(), Bindposes = ibm };
        }

        private static MaterialData ReadMaterial(JObject m, JArray textures)
        {
            var md = new MaterialData
            {
                Name = (string)m["name"] ?? "",
                AlphaMode = (string)m["alphaMode"] ?? "OPAQUE",
                AlphaCutoff = (float?)m["alphaCutoff"] ?? 0.5f,
                ZWriteCutoff = Math.Max(0f, Math.Min(0.99f, (float?)m["extras"]?["avatarSkinsZWrite"] ?? 0f)),
                DoubleSided = (bool?)m["doubleSided"] ?? false,
            };
            var pbr = m["pbrMetallicRoughness"] as JObject;
            if (pbr?["baseColorFactor"] is JArray f)
                md.Color = new[] { (float)f[0], (float)f[1], (float)f[2], (float)f[3] };
            int? tex = (int?)pbr?["baseColorTexture"]?["index"];
            if (tex.HasValue && textures != null && tex.Value < textures.Count)
                md.Image = (int?)textures[tex.Value]["source"] ?? -1;
            md.Toon = ToonData.FromExtras(m);
            md.Slot = (string)m["extras"]?["avatarSkinsSlot"];
            md.RuntimeColor = ColorSetting.FromJson(m["extras"]?["avatarSkinsColor"]);
            md.RuntimeDecals = DecalData.FromJson(m["extras"]?["avatarSkinsDecals"]);
            if (m["extras"]?["avatarSkinsVariant"] is JObject v && v["mesh"]?.Type == JTokenType.String
                && v["slot"]?.Type == JTokenType.String && v["name"]?.Type == JTokenType.String)
            {
                md.VariantMesh = (string)v["mesh"];
                md.VariantSlot = (string)v["slot"];
                md.VariantName = (string)v["name"];
            }
            return md;
        }

        /// <summary>Decomposes a glTF matrix (column-major) into T, R (glTF quaternion), S. No shear.</summary>
        internal static void Decompose(float[] m, out float[] t, out float[] r, out float[] s)
        {
            t = new[] { m[12], m[13], m[14] };
            float sx = Len(m[0], m[1], m[2]), sy = Len(m[4], m[5], m[6]), sz = Len(m[8], m[9], m[10]);
            s = new[] { sx, sy, sz };
            float r00 = m[0] / sx, r10 = m[1] / sx, r20 = m[2] / sx;
            float r01 = m[4] / sy, r11 = m[5] / sy, r21 = m[6] / sy;
            float r02 = m[8] / sz, r12 = m[9] / sz, r22 = m[10] / sz;
            float tr = r00 + r11 + r22;
            float x, y, z, w;
            if (tr > 0)
            {
                float q = (float)Math.Sqrt(tr + 1) * 2;
                w = 0.25f * q; x = (r21 - r12) / q; y = (r02 - r20) / q; z = (r10 - r01) / q;
            }
            else if (r00 > r11 && r00 > r22)
            {
                float q = (float)Math.Sqrt(1 + r00 - r11 - r22) * 2;
                w = (r21 - r12) / q; x = 0.25f * q; y = (r01 + r10) / q; z = (r02 + r20) / q;
            }
            else if (r11 > r22)
            {
                float q = (float)Math.Sqrt(1 + r11 - r00 - r22) * 2;
                w = (r02 - r20) / q; x = (r01 + r10) / q; y = 0.25f * q; z = (r12 + r21) / q;
            }
            else
            {
                float q = (float)Math.Sqrt(1 + r22 - r00 - r11) * 2;
                w = (r10 - r01) / q; x = (r02 + r20) / q; y = (r12 + r21) / q; z = 0.25f * q;
            }
            r = new[] { x, y, z, w };
        }

        private static float Len(float a, float b, float c) => (float)Math.Sqrt(a * a + b * b + c * c);
    }

        /// <summary>Conversion glTF (right-handed) → Unity (left-handed) by mirroring the X axis.</summary>
    public static class Coords
    {
        public static float[] Position(float[] p) => new[] { -p[0], p[1], p[2] };

        public static float[] Positions(float[] p)
        {
            var r = (float[])p.Clone();
            for (int i = 0; i < r.Length; i += 3)
                r[i] = -r[i];
            return r;
        }

        /// <summary>Quaternion under X mirroring: (x, -y, -z, w).</summary>
        public static float[] Rotation(float[] q) => new[] { q[0], -q[1], -q[2], q[3] };

        public static float[] Uvs(float[] uv)
        {
            var r = (float[])uv.Clone();
            for (int i = 1; i < r.Length; i += 2)
                r[i] = 1f - r[i];
            return r;
        }

        public static int[] FlipWinding(int[] idx)
        {
            var r = (int[])idx.Clone();
            for (int i = 0; i + 2 < r.Length; i += 3)
            {
                int t = r[i + 1];
                r[i + 1] = r[i + 2];
                r[i + 2] = t;
            }
            return r;
        }

        /// <summary>Matrix (column-major, from offset) in place: S·M·S with S = diag(-1, 1, 1, 1).</summary>
        public static void Matrix(float[] m, int offset)
        {
            for (int c = 0; c < 4; c++)
                for (int r = 0; r < 4; r++)
                    if ((r == 0) != (c == 0))
                        m[offset + c * 4 + r] = -m[offset + c * 4 + r];
        }
    }
}
