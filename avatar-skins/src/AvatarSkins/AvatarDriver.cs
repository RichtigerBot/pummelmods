using System;
using System.Collections.Generic;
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

        public bool Init(Component owner, Transform ppRoot, SkinnedMeshRenderer ppRenderer, AvatarTemplate t, AvatarSettings settings,
            Func<GameObject> hat, Func<Component> cape)
        {
            Owner = owner;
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
                if (BoneMap.DirectionChild.TryGetValue(kv.Key, out string child) && Has(child) && Has(kv.Key))
                {
                    Vector3 avDir = AvPos(child) - AvPos(kv.Key);
                    Vector3 ppDir = PpPos(child) - PpPos(kv.Key);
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
                if (a != null && a.cullingMode != AnimatorCullingMode.AlwaysAnimate)
                {
                    _animators.Add(new KeyValuePair<Animator, AnimatorCullingMode>(a, a.cullingMode));
                    a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

            _renderers = GetComponentsInChildren<Renderer>(true);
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
            int layer = ppRenderer.gameObject.layer;
            foreach (var tr in GetComponentsInChildren<Transform>(true))
                tr.gameObject.layer = layer;
            _ok = true;
            All.Add(this);
            Apply();
            return true;
        }

        private static int DepthOf(Transform t)
        {
            int d = 0;
            for (var x = t; x != null; x = x.parent)
                d++;
            return d;
        }

        private void OnDestroy() => Release();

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
            if (_ppRenderer != null)
                _ppRenderer.forceRenderingOff = false;
            foreach (var kv in _animators)
                if (kv.Key != null)
                    kv.Key.cullingMode = kv.Value;
            foreach (var r in _capeRenderers)
                if (r != null)
                    r.forceRenderingOff = false;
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
            if (_ppRoot == null || _ppRenderer == null)
            {
                Destroy(gameObject);
                return;
            }
            bool visible = _ppRenderer.enabled && _ppRenderer.gameObject.activeInHierarchy;
            _ppRenderer.forceRenderingOff = true;
            foreach (var r in _renderers)
                if (r != null && r.enabled != visible)
                    r.enabled = visible;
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
        }

        /// <summary>
        /// The cape mesh hangs on the neck bone (not under the CapeController) and has a Cloth component.
        /// Hide all renderers under the figure's Cloth objects; search the list again about every second.
        /// </summary>
        private void HideCape()
        {
            if (Time.frameCount >= _capeScanFrame)
            {
                _capeScanFrame = Time.frameCount + 60;
                foreach (var cloth in _ppRoot.GetComponentsInChildren<Cloth>(true))
                    foreach (var r in cloth.GetComponentsInChildren<Renderer>(true))
                        if (r != null && !_capeRenderers.Contains(r) && !r.transform.IsChildOf(transform))
                            _capeRenderers.Add(r);
            }
            for (int i = _capeRenderers.Count - 1; i >= 0; i--)
            {
                var r = _capeRenderers[i];
                if (r == null) { _capeRenderers.RemoveAt(i); continue; }
                r.forceRenderingOff = true;
            }
        }

        public static void ApplyAll()
        {
            if (All.Count == 0)
                return;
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
