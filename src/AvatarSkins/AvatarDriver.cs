using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// Sits on the avatar instance under the game figure. Right before rendering it transfers the rotations of the
    /// game figure bones to the avatar's humanoid bones (change relative to the rest pose, in figure space).
    /// </summary>
    internal sealed class AvatarDriver : MonoBehaviour
    {
        private sealed class Link
        {
            public string Name;
            public Transform Av;
            public Transform Pp;
        public Quaternion PpRestInv;   // inverse rest rotation of the game figure (figure space)
        public Quaternion AvRest;      // rest rotation of the avatar (figure space), aligned
            public int Depth;
        }

        public string File;
        public Component Owner;
        /// <summary>Your own figure or a clone of it: only these follow the expressions menu. Another player may wear the
        /// same file (a shared avatar with the same checksum resolves to the file in your avatar folder).</summary>
        internal bool Own;
        /// <summary>Per-avatar settings (compact), to detect changes.</summary>
        public string SettingsKey = "";
        private AvatarSettings _settings = AvatarSettings.Empty;
        // game figure hat on the avatar head (unless hidden)
        private Link _head, _neck;
        private GameObject _hatObj;
        private Vector3 _hatRelPos, _hatOrigPos, _hatOrigScale;
        private Quaternion _hatRelRot, _hatOrigRot;
        private GameObject _hatHiddenByUs;
        private bool HideHatNow => _settings.HideHat ?? Plugin.HideHat;
        private bool HideCapeNow => _settings.HideCape ?? Plugin.HideCape;
        private Func<GameObject> _extra;
        /// <summary>Body extra cosmetic of the game figure (hangs on a figure bone, mostly the hips) hidden by us.</summary>
        private readonly List<Renderer> _extraRenderers = new List<Renderer>();
        /// <summary>Other renderers on the game figure, logged once each (to find parts that float next to the avatar).</summary>
        private static readonly HashSet<string> ForeignLogged = new HashSet<string>();
        private int _extraScanFrame;
        private Transform _ppRoot;
        private SkinnedMeshRenderer _ppRenderer;
        private readonly List<Link> _links = new List<Link>();
        private Link _hips;
        private Vector3 _hipsOffset;
        private Renderer[] _renderers;
        private Func<GameObject> _hat;
        private Func<Component> _cape;
        private bool _ok, _released;
        private readonly List<Renderer> _capeRenderers = new List<Renderer>();
        private int _capeScanFrame;
        /// <summary>Animators of the game figure with their original culling mode.</summary>
        private readonly List<KeyValuePair<Animator, AnimatorCullingMode>> _animators = new List<KeyValuePair<Animator, AnimatorCullingMode>>();

        public static readonly HashSet<AvatarDriver> All = new HashSet<AvatarDriver>();

        // performance (F9 window)
        /// <summary>Debug: hide all avatars without unloading them (game figures shown instead).</summary>
        internal static bool HideAllForTest;
        /// <summary>Plugin.ConfigVersion when built; a different value means rebuild.</summary>
        internal int ConfigVersion { get; private set; }
        internal int Triangles { get; private set; }
        internal bool Visible { get; private set; }
        internal int MaterialCount { get; private set; }
        private SkinnedMeshRenderer[] _skinned = new SkinnedMeshRenderer[0];
        private sealed class ExprRenderer
        {
            public Renderer R;
            public string Mesh;
            public Material[] Original;
            public string[] Slots;
            /// <summary>Per slot: materials the menu can swap in, by Unity material name (null = none).</summary>
            public Dictionary<string, Material>[] Variants;
        }
        private readonly List<ExprRenderer> _expr = new List<ExprRenderer>();
        private readonly HashSet<Renderer> _exprHidden = new HashSet<Renderer>();
        /// <summary>Own copies of materials whose colour the menu changes (each player has their own colours).</summary>
        private readonly List<Material> _exprMaterials = new List<Material>();
        /// <summary>Transforms the menu scales (hair styles, ears …), by name.</summary>
        /// <summary>What an entry may have left behind is set back to these (task 028).</summary>
        private readonly Dictionary<Material, Material> _exprSource = new Dictionary<Material, Material>();
        private readonly Dictionary<string, HashSet<string>> _exprShapes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Vector3> _exprBoneScale = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        private readonly Dictionary<string, Transform> _exprBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
        private ExpressionData _exprData = new ExpressionData();
        private int _boundsFrame = -1;
        private int _renderOptions;
        private bool _boundsFixed;
        internal int SkinnedCount => _skinned.Length;
        /// <summary>Debug clone (F9): follows the figure's pose at an offset, touches nothing of the figure.</summary>
        internal bool IsClone { get; private set; }
        /// <summary>Clone position next to the figure, in figure space.</summary>
        internal Vector3 CloneOffset;
        /// <summary>Bounds follow the mesh every frame (showcase clone far below the figure: the fixed bounds would stay
        /// at the figure, and a camera at the clone would cull it).</summary>
        internal bool TrackBounds;
        /// <summary>Task 020: showcase figure on its own: frozen in the game figure's rest pose, not parented to the figure,
        /// does not follow its animation or visibility.</summary>
        internal bool Standalone { get; private set; }
        /// <summary>Facing of a standalone figure (world, horizontal).</summary>
        internal Vector3 Front { get; private set; } = Vector3.forward;

        /// <summary>Middle of the body (between hips and head), the axis to turn around; tail, wings and hair do not count.</summary>
        internal Vector3 BodyAxis
        {
            get
            {
                if (_hips?.Av == null)
                    return transform.position;
                return _head?.Av != null ? (_hips.Av.position + _head.Av.position) * 0.5f : _hips.Av.position;
            }
        }

        /// <summary>Makes this clone standalone: rest pose once, hips at <paramref name="hipsWorld"/>, no parent.</summary>
        internal void Freeze(Vector3 hipsWorld)
        {
            if (!_ok || _ppRoot == null)
                return;
            Quaternion root = _ppRoot.rotation;
            foreach (var l in _links) // sorted by depth: parents first
                if (l.Av != null)
                    l.Av.rotation = root * l.AvRest;
            Front = Vector3.ProjectOnPlane(_ppRoot.forward, Vector3.up).sqrMagnitude > 1e-6f
                ? Vector3.ProjectOnPlane(_ppRoot.forward, Vector3.up).normalized : Vector3.forward;
            transform.SetParent(null, true);
            if (_hips?.Av != null)
                transform.position += hipsWorld - _hips.Av.position;
            else
                transform.position = hipsWorld;
            Standalone = true;
        }

        public bool Init(Component owner, Transform ppRoot, SkinnedMeshRenderer ppRenderer, AvatarTemplate t, AvatarSettings settings,
            Func<GameObject> hat, Func<Component> cape, Func<GameObject> extra = null, bool clone = false)
        {
            IsClone = clone;
            ConfigVersion = Plugin.ConfigVersion;
            Owner = clone ? null : owner;
            _extra = extra;
            _settings = settings ?? AvatarSettings.Empty;
            SettingsKey = _settings.Encode();
            float size = _settings.Size ?? Plugin.Size.Value;
            File = t.File;
            _ppRoot = ppRoot;
            _ppRenderer = ppRenderer;
            _hat = hat;
            _cape = cape;

            // game figure bones by name
            var ppBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var tr in ppRoot.GetComponentsInChildren<Transform>(true))
                if (tr.name.StartsWith(BoneMap.Prefix, StringComparison.Ordinal) && !ppBones.ContainsKey(tr.name))
                    ppBones[tr.name.Substring(BoneMap.Prefix.Length)] = tr;

            // rest pose of the game figure from the bind poses (figure space)
            var ppRest = new Dictionary<Transform, Matrix4x4>();
            var bones = ppRenderer.bones;
            var bind = ppRenderer.sharedMesh != null ? ppRenderer.sharedMesh.bindposes : new Matrix4x4[0];
            Matrix4x4 rootFromRenderer = ppRoot.worldToLocalMatrix * ppRenderer.transform.localToWorldMatrix;
            for (int i = 0; i < bones.Length && i < bind.Length; i++)
                if (bones[i] != null)
                    ppRest[bones[i]] = rootFromRenderer * bind[i].inverse;

            // avatar bones
            var av = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var kv in t.BonePaths)
            {
                var tr = transform.Find(kv.Value);
                if (tr != null)
                    av[kv.Key] = tr;
            }
            var source = BoneMap.Resolve(av.Keys);

            Transform P(string vrm) => source.TryGetValue(vrm, out var s) && ppBones.TryGetValue(s, out var tr) ? tr : null;
            bool Has(string vrm) => av.ContainsKey(vrm) && P(vrm) != null && ppRest.ContainsKey(P(vrm));
            Vector3 PpPos(string vrm) => ppRest[P(vrm)].GetColumn(3);
            Vector3 AvPos(string vrm) => _ppRoot.InverseTransformPoint(av[vrm].position);

            foreach (string need in new[] { "hips", "head", "leftUpperArm", "rightUpperArm", "leftFoot" })
                if (!Has(need))
                {
                    Plugin.Log.LogWarning($"avatar {System.IO.Path.GetFileName(File)}: bone '{need}' missing on avatar or game figure.");
                    return false;
                }

            // 1) Blickrichtung angleichen (Avatar-Wurzel drehen)
            transform.SetParent(ppRoot, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            Quaternion Frame(Vector3 l, Vector3 r, Vector3 hips, Vector3 head)
            {
                Vector3 up = (head - hips).normalized;
                Vector3 right = Vector3.ProjectOnPlane(r - l, up).normalized;
                return Quaternion.LookRotation(Vector3.Cross(right, up), up);
            }
            Quaternion ppFrame = Frame(PpPos("leftUpperArm"), PpPos("rightUpperArm"), PpPos("hips"), PpPos("head"));
            Quaternion avFrame = Frame(AvPos("leftUpperArm"), AvPos("rightUpperArm"), AvPos("hips"), AvPos("head"));
            transform.localRotation = ppFrame * Quaternion.Inverse(avFrame);

            // 2) size: match head or hip height above the feet, then factors from file and config
            string fitBone = SizeFit.Bone(Plugin.FitMode);
            float ppH = Vector3.Dot(PpPos(fitBone) - PpPos("leftFoot"), ppFrame * Vector3.up);
            float avH = Vector3.Dot(AvPos(fitBone) - AvPos("leftFoot"), ppFrame * Vector3.up);
            float scale = SizeFit.Scale(ppH, avH, t.Scale, size);
            transform.localScale = Vector3.one * scale;

            // 3) feet at foot height, hips above hips
            Vector3 d = PpPos("hips") - AvPos("hips");
            Vector3 up0 = ppFrame * Vector3.up;
            float footDy = Vector3.Dot(PpPos("leftFoot") - AvPos("leftFoot"), up0);
            transform.localPosition += Vector3.ProjectOnPlane(d, up0) + up0 * footDy;

            // 4) links with rest pose correction (A vs. T pose)
            Quaternion rootInv = Quaternion.Inverse(_ppRoot.rotation);
            foreach (var kv in av)
            {
                var pp = P(kv.Key);
                if (pp == null || !ppRest.ContainsKey(pp))
                    continue;
                Matrix4x4 rest = ppRest[pp];
                Quaternion ppRestRot = Quaternion.LookRotation(rest.GetColumn(2), rest.GetColumn(1));
                Quaternion avRest = rootInv * kv.Value.rotation;
                Quaternion corr = Quaternion.identity;
                string turned = BoneMap.FollowsArm(kv.Key) ?? kv.Key;
                if (BoneMap.DirectionChild.TryGetValue(turned, out string child) && Has(child) && Has(turned))
                {
                    Vector3 avDir = AvPos(child) - AvPos(turned);
                    Vector3 ppDir = PpPos(child) - PpPos(turned);
                    if (avDir.sqrMagnitude > 1e-8f && ppDir.sqrMagnitude > 1e-8f)
                        corr = Quaternion.FromToRotation(avDir, ppDir);
                }
                _links.Add(new Link
                {
                    Name = kv.Key, Av = kv.Value, Pp = pp,
                    PpRestInv = Quaternion.Inverse(ppRestRot),
                    AvRest = corr * avRest,
                    Depth = DepthOf(kv.Value),
                });
            }
            _links.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            _hips = _links.Find(l => l.Name == "hips");
            _head = _links.Find(l => l.Name == "head");
            _neck = _links.Find(l => l.Name == "neck");
            _hipsOffset = AvPos("hips") - PpPos("hips");

            // The game figure is hidden with forceRenderingOff. Animators with culling "BasedOnRenderers"
            // would then stop and the bones stay in the rest pose (T pose). So always keep them animating.
            var anims = new HashSet<Animator>(ppRoot.GetComponentsInChildren<Animator>(true));
            for (var p = ppRoot; p != null; p = p.parent)
                foreach (var a in p.GetComponents<Animator>())
                    anims.Add(a);
            foreach (var a in anims)
                if (!clone && a != null && a.cullingMode != AnimatorCullingMode.AlwaysAnimate)
                {
                    _animators.Add(new KeyValuePair<Animator, AnimatorCullingMode>(a, a.cullingMode));
                    a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

            _renderers = GetComponentsInChildren<Renderer>(true);
            _skinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Triangles = t.Triangles;
            MaterialCount = 0;
            foreach (var r in _renderers)
                MaterialCount += r.sharedMaterials.Length;
            // per-avatar brightness/shading: overrides the global shader values for these renderers only
            if (_settings.Exposure.HasValue || _settings.Shade.HasValue)
            {
                var block = new MaterialPropertyBlock();
                foreach (var r in _renderers)
                {
                    r.GetPropertyBlock(block);
                    block.SetFloat("_AvatarSkinsExposure", _settings.Exposure ?? Plugin.ExposureCfg.Value);
                    block.SetFloat("_AvatarSkinsShade", _settings.Shade ?? Plugin.ShadeCfg.Value);
                    r.SetPropertyBlock(block);
                }
            }
            SetupExpressions(t);
            ApplyExpressions(_settings.Expr);
            int layer = ppRenderer.gameObject.layer;
            foreach (var tr in GetComponentsInChildren<Transform>(true))
                tr.gameObject.layer = layer;
            _ok = true;
            All.Add(this);
            Apply();
            return true;
        }

        private void SetupExpressions(AvatarTemplate t)
        {
            _exprData = t.Expressions ?? new ExpressionData();
            _expr.Clear();
            _exprBones.Clear();
            foreach (var m in _exprMaterials)
                if (m != null)
                    Destroy(m);
            _exprMaterials.Clear();
            _exprSource.Clear();
            _exprShapes.Clear();
            _exprBoneScale.Clear();
            if (_exprData.IsEmpty)
                return;
            foreach (var e in _exprData.Controls.SelectMany(c => c.Effects).Concat(new[] { _exprData.Base }))
                foreach (var m in e.Shapes)
                {
                    if (!_exprShapes.TryGetValue(m.Key, out var set))
                        _exprShapes[m.Key] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.UnionWith(m.Value.Keys);
                }
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in _exprData.Controls)
                foreach (var e in c.Effects)
                    names.UnionWith(e.Bones.Keys);
            if (names.Count > 0)
                foreach (var tr in GetComponentsInChildren<Transform>(true))
                    if (names.Contains(tr.name) && !_exprBones.ContainsKey(tr.name))
                    {
                        _exprBones[tr.name] = tr;
                        _exprBoneScale[tr.name] = tr.localScale;
                    }
            foreach (var r in _renderers)
            {
                if (r == null)
                    continue;
                var mats = r.sharedMaterials;
                var slots = new string[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                    slots[i] = mats[i] != null && t.SlotOf.TryGetValue(mats[i], out string sl) ? sl : null;
                // materials whose colour, decals, emission, colour masks … a menu entry sets: a copy per avatar instance
                var variants = new Dictionary<string, Material>[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    if (slots[i] == null)
                        continue;
                    bool paints = _exprData.Paints(r.gameObject.name, slots[i]);
                    if (paints)
                    {
                        var source = mats[i];
                        mats[i] = new Material(source);
                        _exprMaterials.Add(mats[i]);
                        _exprSource[mats[i]] = source;
                    }
                    // swappable materials of the slot (FERN "Lace Underwear"); tile copies use their slot's
                    string prefix = MaterialData.VariantKey(r.gameObject.name, ExpressionData.BaseSlot(slots[i]), "");
                    foreach (var kv in t.Variants)
                        if (kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                        {
                            var vm = kv.Value;
                            if (paints)
                            {
                                vm = new Material(vm);
                                _exprMaterials.Add(vm);
                                _exprSource[vm] = kv.Value;
                            }
                            (variants[i] ?? (variants[i] = new Dictionary<string, Material>(StringComparer.Ordinal)))[kv.Key.Substring(prefix.Length)] = vm;
                        }
                }
                r.sharedMaterials = mats;
                _expr.Add(new ExprRenderer { R = r, Mesh = r.gameObject.name, Original = mats, Slots = slots, Variants = variants });
            }
        }

        /// <summary>Sets meshes, submeshes and blendshapes for a menu state (parameter → value index).</summary>
        internal void ApplyExpressions(IDictionary<string, int> state)
        {
            _exprHidden.Clear();
            if (_exprData.IsEmpty)
                return;
            var res = _exprData.Resolve(state ?? new Dictionary<string, int>());
            var hidden = MaterialFactory.Invisible;
            foreach (var e in _expr)
            {
                if (e.R == null)
                    continue;
                if (res.Meshes.TryGetValue(e.Mesh, out bool on) && !on)
                    _exprHidden.Add(e.R);
                var mats = (Material[])e.Original.Clone();
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (e.Slots[i] == null)
                        continue;
                    // swapped-in material, if a menu entry asks for one the slot has
                    string name = res.MaterialOf(e.Mesh, e.Slots[i]);
                    if (name != null && e.Variants[i] != null && e.Variants[i].TryGetValue(name, out var vm))
                        mats[i] = vm;
                    if (_exprMaterials.Contains(mats[i]))
                    {
                        ToonShader.RestoreMenuValues(mats[i], _exprSource.TryGetValue(mats[i], out var source) ? source : null);
                        ToonShader.ApplyColor(mats[i], res.ColorOf(e.Mesh, e.Slots[i]));
                        ToonShader.ApplyDecals(mats[i], res.DecalsOf(e.Mesh, e.Slots[i]));
                        ToonShader.ApplyEmissions(mats[i], res.EmissionsOf(e.Mesh, e.Slots[i]));
                        ToonShader.ApplyLayers(mats[i], res, e.Mesh, e.Slots[i]);
                    }
                    if (hidden != null && !res.SlotVisible(e.Mesh, e.Slots[i]))
                        mats[i] = hidden;
                    changed |= mats[i] != e.Original[i];
                }
                e.R.sharedMaterials = changed ? mats : e.Original;
                if (e.R is SkinnedMeshRenderer smr && smr.sharedMesh != null && _exprShapes.TryGetValue(e.Mesh, out var used))
                {
                    res.Shapes.TryGetValue(e.Mesh, out var shapes);
                    foreach (string shape in used) // also those no entry sets now: back to 0
                    {
                        int idx = smr.sharedMesh.GetBlendShapeIndex(shape);
                        if (idx >= 0)
                            smr.SetBlendShapeWeight(idx, shapes != null && shapes.TryGetValue(shape, out float w) ? w : 0f);
                    }
                }
            }
            foreach (var r in _exprHidden)
                r.enabled = false;
            foreach (var kv in _exprBones)
                if (kv.Value != null)
                    kv.Value.localScale = res.Bones.TryGetValue(kv.Key, out float scale) ? Vector3.one * scale : _exprBoneScale[kv.Key];
        }

        private static int DepthOf(Transform t)
        {
            int d = 0;
            for (var x = t; x != null; x = x.parent)
                d++;
            return d;
        }

        private void OnDestroy()
        {
            Release();
            foreach (var m in _exprMaterials)
                if (m != null)
                    Destroy(m);
            _exprMaterials.Clear();
        }

        /// <summary>
        /// Restore game figure, hat and cape right away. Call before replacing: Destroy only takes effect at frame end,
        /// otherwise the new driver measures the already shrunk hat and shrinks it again.
        /// </summary>
        public void Release()
        {
            if (_released)
                return;
            _released = true;
            _ok = false;
            All.Remove(this);
            if (IsClone)
                return;
            if (_ppRenderer != null)
                _ppRenderer.forceRenderingOff = false;
            foreach (var kv in _animators)
                if (kv.Key != null)
                    kv.Key.cullingMode = kv.Value;
            foreach (var r in _capeRenderers)
                if (r != null)
                    r.forceRenderingOff = false;
            ShowExtras();
            RestoreHat();
            if (_hatHiddenByUs != null)
                _hatHiddenByUs.SetActive(true);
            _hatHiddenByUs = null;
            foreach (var r in _renderers ?? new Renderer[0])
                if (r != null)
                    r.enabled = false;
        }

        private void RestoreHat()
        {
            if (_hatObj == null)
                return;
            var t = _hatObj.transform;
            t.localPosition = _hatOrigPos;
            t.localRotation = _hatOrigRot;
            t.localScale = _hatOrigScale;
            _hatObj = null;
        }

        /// <summary>
        /// Move the hat from the game figure's head onto the avatar's head: same placement relative to the head bone,
        /// distance and size times hatScale (the Pummel figure has a much larger head).
        /// </summary>
        private void FitHat()
        {
            var hat = _hat?.Invoke();
            if (hat != _hatObj)
            {
                RestoreHat();
                if (hat == null || _head?.Pp == null)
                    return;
                var t0 = hat.transform;
                _hatObj = hat;
                _hatOrigPos = t0.localPosition;
                _hatOrigRot = t0.localRotation;
                _hatOrigScale = t0.localScale;
                _hatRelPos = _head.Pp.InverseTransformPoint(t0.position);
                _hatRelRot = Quaternion.Inverse(_head.Pp.rotation) * t0.rotation;
            }
            if (_hatObj == null || _head?.Av == null || !_hatObj.activeInHierarchy)
                return;
            float k = _settings.HatSize ?? AvatarSettings.DefaultHatSize;
            var t = _hatObj.transform;
            t.localScale = _hatOrigScale * k;
            // The avatar head bone sits at the base of the skull: raise by hatHeight × (neck→head) along the head's up axis
            float neckLen = _neck?.Av != null ? Vector3.Distance(_neck.Av.position, _head.Av.position)
                : _hips?.Av != null ? Vector3.Distance(_hips.Av.position, _head.Av.position) * 0.15f : 0f;
            Vector3 up = _head.Pp.rotation * _hatRelRot * Vector3.up;
            float lift = (_settings.HatHeight ?? AvatarSettings.DefaultHatHeight) * neckLen;
            t.position = _head.Av.position + _head.Pp.TransformVector(_hatRelPos) * k + up * lift;
            t.rotation = _head.Pp.rotation * _hatRelRot;
        }

        /// <summary>From Application.onBeforeRender for all drivers.</summary>
        public void Apply()
        {
            if (!_ok)
                return;
            if (Standalone)
            {
                Visible = true;
                foreach (var r in _renderers)
                    if (r != null && r.enabled == _exprHidden.Contains(r))
                        r.enabled = !_exprHidden.Contains(r);
                UpdateBounds();
                if (_renderOptions != Plugin.RenderOptionsVersion)
                    ApplyRenderOptions();
                return;
            }
            if (_ppRoot == null || _ppRenderer == null)
            {
                Destroy(gameObject);
                return;
            }
            bool visible = _ppRenderer.enabled && _ppRenderer.gameObject.activeInHierarchy && !HideAllForTest;
            Visible = visible;
            if (IsClone)
            {
                ApplyClone(visible);
                return;
            }
            _ppRenderer.forceRenderingOff = !HideAllForTest;
            foreach (var r in _renderers)
                if (r != null && r.enabled != (visible && !_exprHidden.Contains(r)))
                    r.enabled = visible && !_exprHidden.Contains(r);
            if (HideHatNow)
            {
                RestoreHat();
                var hat = _hat?.Invoke();
                if (hat != null && hat.activeSelf)
                {
                    hat.SetActive(false);
                    _hatHiddenByUs = hat;
                }
            }
            else if (_hatHiddenByUs != null)
            {
                // setting changed live: show a hat we hid ourselves again
                _hatHiddenByUs.SetActive(true);
                _hatHiddenByUs = null;
            }
            if (HideCapeNow)
                HideCape();
            else if (_capeRenderers.Count > 0)
            {
                foreach (var r in _capeRenderers)
                    if (r != null)
                        r.forceRenderingOff = false;
                _capeRenderers.Clear();
            }
            if (visible)
                HandleExtras();
            else
                ShowExtras();
            if (!visible)
                return;

            Quaternion root = _ppRoot.rotation;
            Quaternion rootInv = Quaternion.Inverse(root);
            foreach (var l in _links)
            {
                if (l.Av == null || l.Pp == null)
                    continue;
                Quaternion delta = rootInv * l.Pp.rotation * l.PpRestInv;
                l.Av.rotation = root * delta * l.AvRest;
            }
            if (_hips?.Av != null && _hips.Pp != null)
            {
                Vector3 ppHips = _ppRoot.InverseTransformPoint(_hips.Pp.position);
                _hips.Av.position = _ppRoot.TransformPoint(ppHips + _hipsOffset);
            }
            if (!HideHatNow)
                FitHat();
            UpdateBounds();
            if (_renderOptions != Plugin.RenderOptionsVersion)
                ApplyRenderOptions();
        }

        private void ApplyClone(bool visible)
        {
            foreach (var r in _renderers)
                if (r != null && r.enabled != (visible && !_exprHidden.Contains(r)))
                    r.enabled = visible && !_exprHidden.Contains(r);
            if (!visible)
                return;
            Quaternion root = _ppRoot.rotation;
            Quaternion rootInv = Quaternion.Inverse(root);
            foreach (var l in _links)
            {
                if (l.Av == null || l.Pp == null)
                    continue;
                l.Av.rotation = root * (rootInv * l.Pp.rotation * l.PpRestInv) * l.AvRest;
            }
            if (_hips?.Av != null && _hips.Pp != null)
            {
                Vector3 ppHips = _ppRoot.InverseTransformPoint(_hips.Pp.position);
                _hips.Av.position = _ppRoot.TransformPoint(ppHips + _hipsOffset + CloneOffset);
            }
            UpdateBounds();
            if (_renderOptions != Plugin.RenderOptionsVersion)
                ApplyRenderOptions();
        }

        /// <summary>Shadows, outline pass and additional-light pass from the config (live switchable).</summary>
        private void ApplyRenderOptions()
        {
            _renderOptions = Plugin.RenderOptionsVersion;
            var cast = Plugin.CastShadowsCfg.Value ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            bool outline = Plugin.OutlineFactor > 0, extra = Plugin.ExtraLightsCfg.Value;
            foreach (var r in _renderers)
            {
                if (r == null)
                    continue;
                r.shadowCastingMode = cast;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m == MaterialFactory.Invisible)
                        continue;
                    m.SetShaderPassEnabled("Always", outline);   // OUTLINE pass of the toon shader
                    m.SetShaderPassEnabled("ForwardAdd", extra);
                }
            }
        }

        /// <summary>
        /// updateWhenOffscreen recomputes the bounds from all skinned vertices on the CPU every frame (expensive with
        /// 200k+ triangles). Default: measure them a few frames after showing, enlarge generously (poses, ragdoll)
        /// and keep them fixed relative to the root bone. [Avatars] PreciseBounds = true restores the old behaviour.
        /// </summary>
        private void UpdateBounds()
        {
            if (Plugin.PreciseBounds || TrackBounds)
            {
                if (_boundsFixed || _boundsFrame >= 0)
                {
                    foreach (var smr in _skinned)
                        if (smr != null) smr.updateWhenOffscreen = true;
                    _boundsFixed = false;
                    _boundsFrame = -1;
                }
                return;
            }
            if (_boundsFixed)
                return;
            if (_boundsFrame < 0)
            {
                _boundsFrame = Time.frameCount + 3;
                return;
            }
            if (Time.frameCount < _boundsFrame)
                return;
            foreach (var smr in _skinned)
            {
                if (smr == null)
                    continue;
                var b = smr.localBounds;
                float pad = b.extents.magnitude * 0.5f;
                smr.localBounds = new Bounds(b.center, b.size * 1.5f + Vector3.one * pad);
                smr.updateWhenOffscreen = false;
            }
            _boundsFixed = true;
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<ClothAttachments, List<ClothAttachment>> CapeAttachments =
            HarmonyLib.AccessTools.FieldRefAccess<ClothAttachments, List<ClothAttachment>>("m_activeAttachments");

        /// <summary>
        /// The cape mesh hangs on the neck bone (not under the CapeController) and has a Cloth component.
        /// Hide all renderers under the figure's Cloth objects; search the list again about every second.
        /// Some capes (Royal Cape: WhiteClothBall) also spawn decorations through ClothAttachments; those sit next to
        /// the cape on the neck bone, not under it, and are hidden as well.
        /// </summary>
        private void HideCape()
        {
            if (Time.frameCount >= _capeScanFrame)
            {
                _capeScanFrame = Time.frameCount + 60;
                foreach (var cloth in _ppRoot.GetComponentsInChildren<Cloth>(true))
                {
                    AddCapeRenderers(cloth.gameObject);
                    foreach (var att in cloth.GetComponentsInChildren<ClothAttachments>(true))
                    {
                        List<ClothAttachment> list;
                        try { list = CapeAttachments(att); }
                        catch (Exception) { list = null; }
                        if (list != null)
                            foreach (var a in list)
                                if (a?.obj != null)
                                    AddCapeRenderers(a.obj);
                    }
                }
            }
            for (int i = _capeRenderers.Count - 1; i >= 0; i--)
            {
                var r = _capeRenderers[i];
                if (r == null) { _capeRenderers.RemoveAt(i); continue; }
                r.forceRenderingOff = true;
            }
        }

        private void AddCapeRenderers(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r != null && !_capeRenderers.Contains(r) && !r.transform.IsChildOf(transform))
                    _capeRenderers.Add(r);
        }

        /// <summary>
        /// The figure's body extra cosmetic hangs on a figure bone (mostly the hips) and floats next to the larger avatar:
        /// hidden while the avatar is shown ([Avatars] HideExtras). Other renderers on the figure are logged once.
        /// </summary>
        private void HandleExtras()
        {
            if (Time.frameCount >= _extraScanFrame)
            {
                _extraScanFrame = Time.frameCount + 60;
                var extra = _extra?.Invoke();
                var hat = _hat?.Invoke();
                foreach (var r in _ppRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r == _ppRenderer || r.transform.IsChildOf(transform) || _capeRenderers.Contains(r) || _extraRenderers.Contains(r))
                        continue;
                    if (extra != null && r.transform.IsChildOf(extra.transform))
                    {
                        if (Plugin.HideExtras)
                            _extraRenderers.Add(r);
                        continue;
                    }
                    if ((hat != null && r.transform.IsChildOf(hat.transform)) || r.GetComponentInParent<Cloth>() != null || !r.enabled || !r.gameObject.activeInHierarchy)
                        continue;
                    string path = PathFrom(_ppRoot, r.transform);
                    if (ForeignLogged.Count < 200 && ForeignLogged.Add(path))
                        Plugin.Log.LogInfo($"figure part next to the avatar: {path} ({r.GetType().Name}, {r.sharedMaterial?.name ?? "no material"}, size {r.bounds.size.magnitude:0.00})");
                }
            }
            for (int i = _extraRenderers.Count - 1; i >= 0; i--)
            {
                var r = _extraRenderers[i];
                if (r == null) { _extraRenderers.RemoveAt(i); continue; }
                r.forceRenderingOff = Plugin.HideExtras;
            }
        }

        private void ShowExtras()
        {
            foreach (var r in _extraRenderers)
                if (r != null)
                    r.forceRenderingOff = false;
            _extraRenderers.Clear();
        }

        private static string PathFrom(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent)
                parts.Add(x.name.Replace("mixamorig:", ""));
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>Time spent in ApplyAll since the last read (F9 window).</summary>
        internal static readonly System.Diagnostics.Stopwatch ApplyTime = new System.Diagnostics.Stopwatch();

        public static void ApplyAll()
        {
            if (All.Count == 0)
                return;
            ApplyTime.Start();
            try { ApplyAllInner(); }
            finally { ApplyTime.Stop(); }
        }

        private static void ApplyAllInner()
        {
            foreach (var d in new List<AvatarDriver>(All))
            {
                try
                {
                    if (d == null)
                        All.Remove(d);
                    else
                        d.Apply();
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("Avatar aktualisieren: " + e);
                    if (d != null)
                        d._ok = false;
                }
            }
        }
    }
}
