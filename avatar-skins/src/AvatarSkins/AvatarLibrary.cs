using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace AvatarSkins
{
    /// <summary>Loaded avatar: invisible template plus paths of the humanoid bones. Instances share meshes and materials.</summary>
    internal sealed class AvatarTemplate
    {
        public string File;
        public GameObject Root;
        /// <summary>VRM bone → path relative to the template.</summary>
        public Dictionary<string, string> BonePaths = new Dictionary<string, string>();
        public int Triangles;
        /// <summary>Scale factor from the file.</summary>
        public float Scale = 1f;
        /// <summary>In-game menu of the avatar (empty if the VRM has none).</summary>
        public ExpressionData Expressions = new ExpressionData();
        /// <summary>Material → slot name used by the menu's effects.</summary>
        public Dictionary<Material, string> SlotOf = new Dictionary<Material, string>();
        /// <summary>Materials the menu swaps onto a slot, by MaterialData.VariantKey.</summary>
        public Dictionary<string, Material> Variants = new Dictionary<string, Material>();

        /// <summary>Node that only carries the swappable materials (blender_export.VARIANT_HOLDER): not shown.</summary>
        public const string VariantHolder = "AvatarSkinsVariants";
        /// <summary>All images of the file (menu icons are among them), by glTF image index.</summary>
        public Texture2D[] Images = new Texture2D[0];
        public Material[] Materials = new Material[0];

        public Texture2D Image(int index) => index >= 0 && index < Images.Length ? Images[index] : null;
    }

    /// <summary>Loads VRM/glb files once and builds Unity objects from them.</summary>
    internal static class AvatarLibrary
    {
        private static readonly Dictionary<string, AvatarTemplate> Cache = new Dictionary<string, AvatarTemplate>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static GameObject _holder;

        /// <summary>Already loaded template for a file, or null (does not load).</summary>
        public static AvatarTemplate Cached(string path) =>
            path != null && Cache.TryGetValue(path, out var t) && t.Root != null ? t : null;

        public static AvatarTemplate Get(string path, Material gameMaterial)
        {
            if (Cache.TryGetValue(path, out var t) && t.Root != null)
                return t;
            if (Failed.Contains(path))
                return null;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var model = AvatarModel.FromGlb(Glb.Parse(File.ReadAllBytes(path)));
                if (!model.HumanBones.ContainsKey("hips"))
                    throw new InvalidDataException("No humanoid mapping (VRM) found.");
                t = Build(model, gameMaterial);
                t.File = path;
                Cache[path] = t;
                Plugin.Log.LogInfo($"avatar loaded: {Path.GetFileName(path)} ({t.Triangles} triangles, {model.Materials.Count} materials, {sw.ElapsedMilliseconds} ms)");
                return t;
            }
            catch (Exception e)
            {
                Failed.Add(path);
                Plugin.Log.LogError($"avatar {Path.GetFileName(path)} could not be loaded: {e}");
                return null;
            }
        }

        /// <summary>Frees a loaded avatar with its textures, materials and meshes, unless a figure wears it.</summary>
        public static void Unload(string path)
        {
            if (!Cache.TryGetValue(path, out var t)
                || AvatarDriver.All.Any(d => d != null && string.Equals(d.File, path, StringComparison.OrdinalIgnoreCase)))
                return;
            Cache.Remove(path);
            if (t.Root != null)
            {
                foreach (var smr in t.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    UnityEngine.Object.Destroy(smr.sharedMesh);
                foreach (var mf in t.Root.GetComponentsInChildren<MeshFilter>(true))
                    UnityEngine.Object.Destroy(mf.sharedMesh);
                UnityEngine.Object.Destroy(t.Root);
            }
            foreach (var m in t.Materials)
                if (m != null)
                    UnityEngine.Object.Destroy(m);
            foreach (var tex in t.Images)
                if (tex != null)
                    UnityEngine.Object.Destroy(tex);
        }

        public static void Clear()
        {
            foreach (var t in Cache.Values)
                if (t.Root != null)
                    UnityEngine.Object.Destroy(t.Root);
            Cache.Clear();
            Failed.Clear();
        }

        private static GameObject Holder
        {
            get
            {
                if (_holder == null)
                {
                    _holder = new GameObject("AvatarSkins.Vorlagen");
                    _holder.SetActive(false);
                    UnityEngine.Object.DontDestroyOnLoad(_holder);
                }
                return _holder;
            }
        }

        private static AvatarTemplate Build(AvatarModel model, Material gameMaterial)
        {
            var t = new AvatarTemplate { Scale = model.Scale, Expressions = model.Expressions };
            var root = new GameObject("Avatar");
            root.transform.SetParent(Holder.transform, false);
            t.Root = root;

            var objs = new Transform[model.Nodes.Count];
            for (int i = 0; i < model.Nodes.Count; i++)
                objs[i] = new GameObject(string.IsNullOrEmpty(model.Nodes[i].Name) ? "node" + i : model.Nodes[i].Name).transform;
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                var n = model.Nodes[i];
                objs[i].SetParent(n.Parent >= 0 ? objs[n.Parent] : root.transform, false);
                objs[i].localPosition = new Vector3(n.Translation[0], n.Translation[1], n.Translation[2]);
                objs[i].localRotation = new Quaternion(n.Rotation[0], n.Rotation[1], n.Rotation[2], n.Rotation[3]);
                objs[i].localScale = new Vector3(n.Scale[0], n.Scale[1], n.Scale[2]);
            }

            var textures = new Texture2D[model.Images.Count];
            for (int i = 0; i < model.Images.Count; i++)
            {
                if (model.Images[i] == null)
                    continue;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (ImageConversion.LoadImage(tex, model.Images[i], true))
                {
                    tex.name = "img" + i;
                    textures[i] = tex;
                }
            }
            t.Images = textures;
            var mats = new Material[model.Materials.Count];
            for (int i = 0; i < mats.Length; i++)
            {
                mats[i] = MaterialFactory.Create(model.Materials[i], textures, gameMaterial);
                if (mats[i] != null && model.Materials[i].Slot != null)
                    t.SlotOf[mats[i]] = model.Materials[i].Slot;
                var mdv = model.Materials[i];
                if (mats[i] != null && mdv.VariantName != null)
                    t.Variants[MaterialData.VariantKey(mdv.VariantMesh, mdv.VariantSlot, mdv.VariantName)] = mats[i];
            }

            t.Materials = mats;

            for (int i = 0; i < model.Nodes.Count; i++)
            {
                var n = model.Nodes[i];
                if (n.Mesh < 0 || n.Name == AvatarTemplate.VariantHolder)
                    continue;
                var md = model.Meshes[n.Mesh];
                SkinData skin = n.Skin >= 0 ? model.Skins[n.Skin] : null;
                var mesh = BuildMesh(md, skin);
                foreach (var prim in md.Primitives)
                    t.Triangles += prim.Indices.Length / 3;
                var subMats = new Material[md.Primitives.Count];
                for (int p = 0; p < subMats.Length; p++)
                {
                    int mi = md.Primitives[p].Material;
                    subMats[p] = mi >= 0 && mi < mats.Length ? mats[mi] : MaterialFactory.Fallback(gameMaterial);
                }
                if (skin != null)
                {
                    var smr = objs[i].gameObject.AddComponent<SkinnedMeshRenderer>();
                    var bones = new Transform[skin.Joints.Length];
                    for (int j = 0; j < bones.Length; j++)
                        bones[j] = objs[skin.Joints[j]];
                    smr.bones = bones;
                    smr.sharedMesh = mesh;
                    smr.sharedMaterials = subMats;
                    smr.updateWhenOffscreen = true;
                    if (model.HumanBones.TryGetValue("hips", out int hipsNode))
                        smr.rootBone = objs[hipsNode];
                }
                else
                {
                    objs[i].gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    objs[i].gameObject.AddComponent<MeshRenderer>().sharedMaterials = subMats;
                }
            }

            foreach (var kv in model.HumanBones)
                if (kv.Value >= 0 && kv.Value < objs.Length)
                    t.BonePaths[kv.Key] = PathOf(objs[kv.Value], root.transform);
            return t;
        }

        private static Mesh BuildMesh(MeshData md, SkinData skin)
        {
            int vcount = 0;
            foreach (var p in md.Primitives)
                vcount += p.VertexCount;
            var verts = new Vector3[vcount];
            var normals = new Vector3[vcount];
            var uvs = new Vector2[vcount];
            var weights = skin != null ? new BoneWeight[vcount] : null;
            bool hasNormals = true;
            var subIdx = new List<int[]>();
            int baseV = 0;
            foreach (var p in md.Primitives)
            {
                int n = p.VertexCount;
                for (int v = 0; v < n; v++)
                {
                    verts[baseV + v] = new Vector3(p.Positions[v * 3], p.Positions[v * 3 + 1], p.Positions[v * 3 + 2]);
                    if (p.Normals != null)
                        normals[baseV + v] = new Vector3(p.Normals[v * 3], p.Normals[v * 3 + 1], p.Normals[v * 3 + 2]);
                    if (p.Uv != null)
                        uvs[baseV + v] = new Vector2(p.Uv[v * 2], p.Uv[v * 2 + 1]);
                    if (weights != null && p.Joints != null && p.Weights != null)
                        weights[baseV + v] = MakeWeight(p.Joints, p.Weights, v);
                }
                hasNormals &= p.Normals != null;
                var idx = new int[p.Indices.Length];
                for (int k = 0; k < idx.Length; k++)
                    idx[k] = p.Indices[k] + baseV;
                subIdx.Add(idx);
                baseV += n;
            }
            var mesh = new Mesh { name = md.Name };
            if (vcount > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.subMeshCount = subIdx.Count;
            for (int s = 0; s < subIdx.Count; s++)
                mesh.SetTriangles(subIdx[s], s, false);
            if (hasNormals)
                mesh.normals = normals;
            else
                mesh.RecalculateNormals();
            if (weights != null)
            {
                mesh.boneWeights = weights;
                var bp = new Matrix4x4[skin.Joints.Length];
                for (int j = 0; j < bp.Length; j++)
                    bp[j] = ToMatrix(skin.Bindposes, j * 16);
                mesh.bindposes = bp;
            }
            AddBlendShapes(mesh, md, vcount);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Morph targets (shape keys the in-game menu switches) as blendshapes, full at weight 100.</summary>
        private static void AddBlendShapes(Mesh mesh, MeshData md, int vcount)
        {
            for (int t = 0; t < md.TargetNames.Count; t++)
            {
                var deltas = new Vector3[vcount];
                bool any = false;
                int baseV = 0;
                foreach (var p in md.Primitives)
                {
                    var d = t < p.Targets.Count ? p.Targets[t] : null;
                    if (d != null)
                    {
                        any = true;
                        for (int v = 0; v < p.VertexCount; v++)
                            deltas[baseV + v] = new Vector3(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
                    }
                    baseV += p.VertexCount;
                }
                string name = md.TargetNames[t];
                if (any && mesh.GetBlendShapeIndex(name) < 0)
                    mesh.AddBlendShapeFrame(name, 100f, deltas, null, null);
            }
        }

        private static BoneWeight MakeWeight(int[] joints, float[] w, int v)
        {
            float sum = w[v * 4] + w[v * 4 + 1] + w[v * 4 + 2] + w[v * 4 + 3];
            if (sum <= 0)
                sum = 1;
            return new BoneWeight
            {
                boneIndex0 = joints[v * 4], weight0 = w[v * 4] / sum,
                boneIndex1 = joints[v * 4 + 1], weight1 = w[v * 4 + 1] / sum,
                boneIndex2 = joints[v * 4 + 2], weight2 = w[v * 4 + 2] / sum,
                boneIndex3 = joints[v * 4 + 3], weight3 = w[v * 4 + 3] / sum,
            };
        }

        /// <summary>Spaltenweise float[16] → Matrix4x4.</summary>
        private static Matrix4x4 ToMatrix(float[] m, int o)
        {
            var r = new Matrix4x4();
            for (int c = 0; c < 4; c++)
                for (int row = 0; row < 4; row++)
                    r[row, c] = m[o + c * 4 + row];
            return r;
        }

        private static string PathOf(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent)
                parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }
    }

    internal static class MaterialFactory
    {
        public static string Mode = "auto";
        private static Material _fallback;

        private static Material _invisible;

        /// <summary>Material for submeshes the in-game menu hides: the toon shader with everything clipped (a null
        /// material would render the error shader). Null without the toon shader.</summary>
        public static Material Invisible
        {
            get
            {
                if (_invisible == null && ToonShader.Shader != null)
                {
                    _invisible = new Material(ToonShader.Shader) { name = "AvatarSkins.Hidden" };
                    _invisible.SetFloat("_Cutoff", 2f);
                    _invisible.SetOverrideTag("RenderType", RenderTags.HiddenType); // not in decal passes (023)
                    _invisible.SetFloat("_OutlineWidth", 0f);
                    _invisible.SetShaderPassEnabled("ForwardAdd", false);
                    _invisible.SetShaderPassEnabled("Always", false);
                    _invisible.SetShaderPassEnabled("ShadowCaster", false);
                }
                return _invisible;
            }
        }

        public static Material Fallback(Material game)
        {
            if (_fallback == null)
                _fallback = Create(new MaterialData { Name = "fallback" }, new Texture2D[0], game);
            return _fallback;
        }

        public static Material Create(MaterialData md, Texture2D[] textures, Material game)
        {
            if (ToonShader.Shader != null && (Mode == "auto" || Mode == "toon"))
                return ToonShader.Create(md, textures);
            Texture2D tex = md.Image >= 0 && md.Image < textures.Length ? textures[md.Image] : null;
            Material m = null;
            bool useGame = game != null && (Mode == "game" || (Mode == "auto" && game.HasProperty("_MainTex")));
            if (useGame)
                m = new Material(game);
            else
            {
                var sh = Shader.Find(Mode != "auto" && Mode != "game" ? Mode : "Standard");
                if (sh != null)
                    m = new Material(sh);
                else if (game != null)
                    m = new Material(game);
                else
                    m = new Material(Shader.Find("Diffuse") ?? Shader.Find("Sprites/Default"));
            }
            m.name = "Avatar_" + md.Name;
            if (m.HasProperty("_MainTex"))
                m.mainTexture = tex;
            if (m.HasProperty("_Color"))
                m.color = new Color(md.Color[0], md.Color[1], md.Color[2], md.Color[3]);
            if (md.AlphaMode == "MASK" && m.HasProperty("_Cutoff"))
            {
                m.SetFloat("_Cutoff", md.AlphaCutoff);
                if (m.shader.name == "Standard")
                {
                    m.SetFloat("_Mode", 1);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue = 2450;
                }
            }
            else if (md.AlphaMode == "BLEND" && m.shader.name == "Standard")
            {
                m.SetFloat("_Mode", 2); // Fade
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHABLEND_ON");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = 3000;
            }
            if (m.shader.name == "Standard")
            {
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            }
            return m;
        }
    }
}
