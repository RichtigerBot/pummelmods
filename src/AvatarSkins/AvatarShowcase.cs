using System.Collections.Generic;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// Task 020: the own avatar large next to the radial menu. A clone of it (Patches.SpawnClone, frozen) stands
    /// far below the scene on its own layer with its own light; a camera renders only that layer into a texture drawn left
    /// of the radial. Drag with the mouse to turn the view, wheel = zoom at the pointer, right drag = move,
    /// double click = whole avatar again. Expression changes reach the clone like the own avatar
    /// (ExpressionMenu.ApplyOwn applies to your own drivers of the file). Numbers: Logic/ShowcaseMath.cs.
    /// </summary>
    [DefaultExecutionOrder(10000)] // after the avatar drivers moved the clone
    internal sealed class AvatarShowcase : MonoBehaviour
    {
        private const int Layer = 31;
        private const float Below = 5000f;
        private const float Fov = 28f;

        private AvatarDriver _clone;
        private Camera _cam;
        private RenderTexture _rt;
        private Light _light;
        private readonly List<Light> _shutOut = new List<Light>();
        private float _yaw;
        private bool _drag;
        private bool _move;
        private Vector2 _last;
        private float _clickAt;
        // zoom (ShowcaseMath.ZoomAt): where the view is heading and what is shown now
        private float _visible = 1f, _visibleNow = 1f;
        private Vector2 _pan, _panNow;
        private bool _framed;
        private bool _check, _locked; // task 028
        private Color _back;
        private Vector3 _centre;
        private float _dist = 1f, _size = 1f;
        private Rect _rect;
        private Renderer[] _renderers = new Renderer[0];

        internal bool Visible => _clone != null && _rect.width > 0;

        /// <summary>Starts the showcase for the own avatar file; false if there is no own figure or no room.</summary>
        internal bool Show(string path, float reach)
        {
            Hide();
            ShowcaseMath.Rect(Screen.width, Screen.height, reach, out float x, out float y, out float w, out float h);
            _rect = new Rect(x, y, w, h);
            return Build(path);
        }

        /// <summary>Task 028: the avatar check uses the same figure, light and camera, but fixed pictures of w × h pixels.</summary>
        internal bool BeginCheck(string path, int w, int h, Color32 back)
        {
            Hide();
            _check = true;
            _back = back;
            _rect = new Rect(0, 0, w, h);
            return Build(path);
        }

        /// <summary>Keeps the framing from now on, so that two pictures only differ where the avatar does.</summary>
        internal void LockFrame() => _locked = true;

        /// <summary>Menu state and view angle for the next picture; read it at the end of the next frame.</summary>
        internal void SetCheck(Dictionary<string, int> state, float yaw)
        {
            _yaw = yaw;
            var data = AvatarLibrary.Cached(_clone.File)?.Expressions;
            if (data != null && !data.IsEmpty)
                _clone.ApplyExpressions(data.Clean(state));
        }

        internal byte[] Read(Texture2D into)
        {
            var old = RenderTexture.active;
            RenderTexture.active = _rt;
            into.ReadPixels(new Rect(0, 0, _rt.width, _rt.height), 0, 0, false);
            RenderTexture.active = old;
            return into.GetRawTextureData();
        }

        /// <summary>The view as it is now (zoom, angle) as JPG, at most 900 pixels high; null without a preview (task 029).</summary>
        internal byte[] Snapshot()
        {
            if (!Visible || _rt == null)
                return null;
            int h = Mathf.Min(900, _rt.height), w = Mathf.Max(1, _rt.width * h / _rt.height);
            var small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var old = RenderTexture.active;
            try
            {
                Graphics.Blit(_rt, small);
                RenderTexture.active = small;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return tex.EncodeToJPG(88);
            }
            finally
            {
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(small);
                Destroy(tex);
            }
        }

        private bool Build(string path)
        {
            float w = _rect.width, h = _rect.height;
            if (w <= 0 || path == null || Patches.LocalOwner == null)
                return false;
            _clone = Patches.SpawnClone(path, Vector3.zero);
            if (_clone == null)
                return false;
            _clone.Freeze(new Vector3(0, -Below, 0)); // own figure: no link to the lobby figure, no idle sway
            _clone.gameObject.name = "Avatar showcase";
            _clone.TrackBounds = true;
            foreach (var smr in _clone.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            var data = _check ? null : ExpressionMenu.Data(out _);
            if (data != null)
                _clone.ApplyExpressions(data.Clean(ExpressionMenu.State()));

            // Rendered larger than shown and averaged by the mipmaps: cut-out hair gets no smoothing from MSAA. A format without
            // alpha: the cut-outs left half-transparent pixels, through which the game showed as hard specks.
            int k = ShowcaseMath.Supersample(w, h);
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGB32;
            if (_check)
                _rt = new RenderTexture((int)w, (int)h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8, name = "AvatarCheck" };
            else
                _rt = new RenderTexture(Mathf.Max(64, (int)w * k), Mathf.Max(64, (int)h * k), 24, format)
                    { antiAliasing = k >= 4 ? 1 : 4, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, name = "AvatarShowcase" };
            var go = new GameObject("AvatarShowcase camera");
            go.transform.SetParent(transform, false);
            _cam = go.AddComponent<Camera>();
            _cam.cullingMask = 1 << Layer;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.renderingPath = RenderingPath.Forward;
            _cam.fieldOfView = Fov;
            _cam.targetTexture = _rt;
            _cam.depth = -50;
            var lightGo = new GameObject("AvatarShowcase light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localRotation = Quaternion.Euler(28f, 24f, 0f); // from the viewer's upper left
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Directional;
            _light.shadows = LightShadows.None;
            _light.renderMode = LightRenderMode.ForcePixel;
            _light.cullingMask = 1 << Layer;
            Refresh();
            _yaw = 0;
            _visible = _visibleNow = 1f;
            _pan = _panNow = Vector2.zero;
            _framed = false;
            Frame();
            return true;
        }

        internal void Hide()
        {
            _drag = _move = _check = _locked = false;
            if (_clone != null)
            {
                _clone.Release();
                Destroy(_clone.gameObject);
            }
            _clone = null;
            if (_cam != null)
                Destroy(_cam.gameObject); // and the light below it
            _cam = null;
            _light = null;
            foreach (var l in _shutOut)
                if (l != null)
                    l.cullingMask |= 1 << Layer;
            _shutOut.Clear();
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
            }
            _rt = null;
        }

        /// <summary>True if the point (screen, y down) is on the preview (clicks there belong to the menu).</summary>
        internal bool Covers(Vector2 p) => Visible && ShowcaseMath.Inside(p.x, p.y, _rect.x, _rect.y, _rect.width, _rect.height);

        /// <summary>Turns, zooms and moves the view; returns true while it uses the mouse.</summary>
        internal bool HandleMouse()
        {
            if (!Visible)
                return false;
            var p = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool over = Covers(p);
            Vector2 d = p - _last;
            _last = p;
            if (over && Input.GetMouseButtonDown(0))
            {
                _drag = true;
                d = Vector2.zero;
                if (Time.unscaledTime - _clickAt < 0.3f)
                {
                    _visible = 1f; // double click: whole avatar
                    _pan = Vector2.zero;
                }
                _clickAt = Time.unscaledTime;
            }
            if (over && Input.GetMouseButtonDown(1))
            {
                _move = true;
                d = Vector2.zero;
            }
            _drag &= Input.GetMouseButton(0);
            _move &= Input.GetMouseButton(1);
            if (_drag)
                _yaw = ShowcaseMath.Orbit(_yaw, d.x, 0.4f * Mathf.Sqrt(_visible)); // slower when close
            if (_move)
            {
                _pan.x = ShowcaseMath.ClampPan(_pan.x - 2f * d.x / _rect.width * _visible, _visible);
                _pan.y = ShowcaseMath.ClampPan(_pan.y + 2f * d.y / _rect.height * _visible, _visible);
                _panNow = _pan;
            }
            float wheel = Input.mouseScrollDelta.y;
            if (over && Mathf.Abs(wheel) > 0.01f)
                ShowcaseMath.ZoomAt(wheel, 2f * (p.x - _rect.center.x) / _rect.width, -2f * (p.y - _rect.center.y) / _rect.height,
                    ref _visible, ref _pan.x, ref _pan.y);
            return _drag || _move || over;
        }

        internal void Draw()
        {
            if (Visible && _rt != null)
            {
                const float radius = 14f;
                GUI.DrawTexture(_rect, _rt, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, RadialView.Alpha), 0, radius);
                RadialView.Frame(_rect, RadialView.Hex(RadialView.Theme.Glow, 0.55f), 1.5f, radius);
                if (_rect.Contains(Event.current.mousePosition) && !_drag && !_move)
                {
                    int font = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.0145f, 11f, 26f));
                    RadialView.Text(new Rect(_rect.x + 8, _rect.yMax - font * 3.2f, _rect.width - 16, font * 2.8f),
                        Loc.T(_visible < 1f ? "Double click: whole avatar" : "Wheel: zoom · drag: turn · right drag: move"),
                        font, RadialView.Hex(RadialView.Theme.TextDim), TextAnchor.LowerCenter);
                }
            }
        }

        private void LateUpdate()
        {
            if (_clone == null)
                return;
            if (Time.frameCount % 30 == 0)
                Refresh(); // parts the driver adds or swaps later
            Frame();
        }

        private void Frame()
        {
            if (_cam == null || _clone == null)
                return;
            // zoomed in: keep the framing, so switching a part on does not move the view
            if (!_locked && (!_framed || (_visible >= 1f && _visibleNow > 0.999f)))
                Measure();
            if (!_framed)
                return;
            float t = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            _visibleNow = Mathf.Lerp(_visibleNow, _visible, t);
            _panNow = Vector2.Lerp(_panNow, _pan, t);
            float halfH = _dist * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad), halfW = halfH * _rect.width / Mathf.Max(1f, _rect.height);
            var cam = _cam.transform;
            cam.position = _centre + Quaternion.AngleAxis(_yaw, Vector3.up) * _clone.Front * _dist;
            cam.LookAt(_centre, Vector3.up);
            cam.position += cam.right * (_panNow.x * halfW) + cam.up * (_panNow.y * halfH);
            _cam.fieldOfView = ShowcaseMath.ZoomFov(Fov, _visibleNow);
            _cam.nearClipPlane = Mathf.Max(0.01f, _dist * 0.05f);
            _cam.farClipPlane = _dist * 4f + _size;
        }

        /// <summary>Turning axis (the body), height and distance for the whole avatar.</summary>
        private void Measure()
        {
            bool any = false;
            var b = new Bounds();
            var sizes = new float[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r != null && r.enabled && r.gameObject.activeInHierarchy && !r.forceRenderingOff)
                    sizes[i] = r.bounds.size.magnitude;
            }
            var use = ShowcaseMath.FrameParts(sizes);
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (!use[i])
                    continue;
                if (!any) { b = _renderers[i].bounds; any = true; }
                else b.Encapsulate(_renderers[i].bounds);
            }
            if (!any)
                return;
            // turn around the body: the middle of the bounds lies behind it with a tail, wings or long hair
            Vector3 axis = _clone.BodyAxis;
            float width = ShowcaseMath.TurnWidth(b.min.x, b.max.x, b.min.z, b.max.z, axis.x, axis.z);
            _dist = ShowcaseMath.Distance(b.size.y, width, Fov, _rect.width / Mathf.Max(1f, _rect.height));
            _centre = new Vector3(axis.x, b.center.y, axis.z);
            _size = b.size.magnitude;
            _framed = true;
        }

        private void Refresh()
        {
            SetLayer(_clone.transform);
            _renderers = _clone.GetComponentsInChildren<Renderer>(true);
            ApplyLight(); // also picks up config changes and new lights (every 30 frames)
        }

        private static void SetLayer(Transform t)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
                c.gameObject.layer = Layer;
        }

        /// <summary>
        /// The preview has only its own light. The game's lights (several of them directional: they reach everywhere, each adds
        /// up to half the full light on top) made skin and white parts clip to pure white, whatever the exposure factor, because
        /// the toon shader limits the light only after the exposure. So: the game's lights leave out the preview's layer while
        /// it is shown, fixed ambient light instead of probes, and the factor is also the upper limit (_LightCap).
        /// </summary>
        private void ApplyLight()
        {
            foreach (var l in FindObjectsOfType<Light>())
                if (l != _light && (l.cullingMask & (1 << Layer)) != 0)
                {
                    l.cullingMask &= ~(1 << Layer);
                    _shutOut.Add(l);
                }
            float f = ExpressionRadial.ShowcaseLightCfg != null ? ExpressionRadial.ShowcaseLightCfg.Value : 0.5f;
            ShowcaseMath.Light(f, out float ambient, out float direct);
            if (_light != null)
            {
                float g = Mathf.LinearToGammaSpace(direct);
                _light.color = new Color(g, g, g);
                _light.intensity = 1f;
            }
            if (_cam != null)
                _cam.backgroundColor = _check ? _back : RadialView.Hex(RadialView.Theme.Panel);
            var block = new MaterialPropertyBlock();
            // the same from all sides; in a gamma project the shader converts it to linear like the light colour
            var sh = new Vector4(0, 0, 0, QualitySettings.activeColorSpace == ColorSpace.Gamma ? Mathf.LinearToGammaSpace(ambient) : ambient);
            foreach (var r in _renderers)
            {
                if (r == null)
                    continue;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.CustomProvided;
                r.GetPropertyBlock(block);
                foreach (string n in new[] { "unity_SHAr", "unity_SHAg", "unity_SHAb" })
                    block.SetVector(n, sh);
                foreach (string n in new[] { "unity_SHBr", "unity_SHBg", "unity_SHBb", "unity_SHC" })
                    block.SetVector(n, Vector4.zero);
                block.SetFloat("_AvatarSkinsExposure", 1f);
                block.SetFloat("_LightCap", ambient + direct);
                block.SetFloat("_MinLight", ambient);
                r.SetPropertyBlock(block);
            }
        }

        private void OnDestroy() => Hide();
    }
}
