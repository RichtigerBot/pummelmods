using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// Radial quick menu for the own avatar's expressions (task 003): R (or the right stick button) opens and closes
    /// it. Mouse: the cursor is shown, click an entry to choose it, click the centre or right click to go back.
    /// Controller: left stick points, A chooses, B goes back. Sliders (VRChat radial puppets): hold the mouse button on
    /// the ring and turn, mouse wheel ±1 %, or turn the left stick; saved on release. Look follows the mod menu (modmenue.pummelparty).
    /// Logic: Logic/RadialMenu.cs.
    /// </summary>
    internal sealed class ExpressionRadial : MonoBehaviour
    {
        internal static ConfigEntry<KeyboardShortcut> RadialKey;
        internal static ConfigEntry<bool> RadialPad;

        private static readonly Color Ink = Hex(0x1c172b), Window = Hex(0x2b2140), Row = Hex(0x45376e),
            Selected = Hex(0xffd23f), On = Hex(0x3fd16b), Off = Hex(0xe5484d), TextDim = Hex(0xb9b0d6);

        private bool _open;
        private ExpressionData _data;
        private RadialNav _nav;
        private string _reason;
        private Vector2 _stick;
        private int _hover = RadialMenu.HitNone;
        private bool _cursorVisible;
        private CursorLockMode _cursorLock;
        private Texture2D _disc;
        private static PropertyInfo _menuOpen;
        private static bool _menuLooked;
        private readonly HashSet<ControllerMap> _blocked = new HashSet<ControllerMap>();
        // open slider: shown value, not saved yet while dragging
        private ExpressionControl _slider;
        private int _sliderValue;
        private bool _sliderDirty, _dragging, _padDragging;
        private float _wheelUntil;

        internal static void BindConfig(ConfigFile cfg)
        {
            const string s = ConfigCompat.AvatarsSection;
            RadialKey = ConfigMigrator.Bind(cfg, s, "RadialKey", new KeyboardShortcut(KeyCode.R),
                "Opens and closes the radial expressions menu of your avatar (click an entry, right click = back).");
            RadialPad = ConfigMigrator.Bind(cfg, s, "RadialPad", true,
                "Controller: the right stick button opens and closes the radial menu (left stick points, A chooses, B goes back).");
        }

        /// <summary>The mod menu is open: then the radial does not react (found by reflection, no reference).</summary>
        private static bool ModMenuOpen
        {
            get
            {
                if (!_menuLooked)
                {
                    _menuLooked = true;
                    _menuOpen = Type.GetType("ModMenue.Api, ModMenue")?.GetProperty("IsOpen", BindingFlags.Public | BindingFlags.Static);
                }
                try { return _menuOpen != null && (bool)_menuOpen.GetValue(null, null); }
                catch (Exception) { return false; }
            }
        }

        private static void ReadPad(out bool toggle, out Vector2 stick, out bool a, out bool b)
        {
            stick = Vector2.zero;
            toggle = a = b = false;
            if (!RadialPad.Value || !ReInput.isReady)
                return;
            try
            {
                foreach (Joystick j in ReInput.controllers.Joysticks)
                {
                    var t = j.GetTemplate<IGamepadTemplate>();
                    if (t == null)
                        continue;
                    toggle |= t.rightStick.press.justPressed;
                    a |= t.actionBottomRow1.justPressed;
                    b |= t.actionBottomRow2.justPressed;
                    Vector2 v = t.leftStick.value;
                    if (v.sqrMagnitude > stick.sqrMagnitude)
                        stick = v;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("radial controller: " + e.Message);
                RadialPad.Value = false;
            }
        }

        /// <summary>Screen layout (IMGUI, y down), shared by drawing and clicking.</summary>
        private static void Layout(out Vector2 c, out float r, out float item, out float mid)
        {
            r = Mathf.Min(Screen.height * 0.3f, 380f);
            c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            item = r * 0.5f;
            mid = r * 0.62f;
        }

        private void Update()
        {
            bool key = RadialKey.Value.MainKey != KeyCode.None && RadialKey.Value.IsDown();
            ReadPad(out bool padToggle, out Vector2 stick, out bool padA, out bool padB);

            if (!_open)
            {
                if ((key || padToggle) && !ModMenuOpen && Plugin.Active)
                    Open();
                return;
            }
            if (key || padToggle || Input.GetKeyDown(KeyCode.Escape) || ModMenuOpen || !Plugin.Active)
            {
                Close();
                return;
            }
            Block();
            Refresh();
            if (_nav == null)
            {
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || padA || padB)
                    Close();
                return;
            }

            if (_nav.Slider != null)
            {
                UpdateSlider(stick, padA, padB);
                return;
            }

            int count = _nav.Current.Entries.Count;
            if (stick.sqrMagnitude > 0.2f)
            {
                _stick = stick;
                int i = RadialMenu.IndexAt(stick.x, stick.y, count, 0.3f);
                _hover = i < 0 ? RadialMenu.HitCentre : i;
            }
            else
            {
                if (_stick != Vector2.zero)
                    _stick = Vector2.zero;
                Layout(out Vector2 c, out float r, out float item, out float mid);
                Vector3 m = Input.mousePosition;
                _hover = RadialMenu.HitAt(m.x, Screen.height - m.y, count, c.x, c.y, r, item * 1.12f, mid);
            }

            bool choose = Input.GetMouseButtonDown(0) || padA;
            bool back = Input.GetMouseButtonDown(1) || padB || (choose && _hover == RadialMenu.HitCentre);
            if (back)
            {
                if (!_nav.Back())
                    Close();
            }
            else if (choose && _hover >= 0)
            {
                _nav.Activate(_hover, ExpressionMenu.Get, ExpressionMenu.Set);
                if (_nav.Slider != null)
                {
                    _slider = _nav.Slider.Control;
                    _sliderValue = ExpressionMenu.Get(_slider);
                    _sliderDirty = _dragging = _padDragging = false;
                }
            }
        }

        private void UpdateSlider(Vector2 stick, bool padA, bool padB)
        {
            Layout(out Vector2 c, out float r, out float item, out float mid);
            Vector3 m = Input.mousePosition; // y up
            float dx = m.x - c.x, dy = m.y - c.y;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            bool inCentre = dist <= mid / 2;
            _hover = inCentre ? RadialMenu.HitCentre : RadialMenu.HitNone;
            if (Input.GetMouseButtonDown(1) || padA || padB || (Input.GetMouseButtonDown(0) && inCentre))
            {
                CommitSlider();
                _nav.Back();
                return;
            }
            if (Input.GetMouseButtonDown(0) && dist <= r + item)
                _dragging = true;
            if (_dragging)
            {
                if (Input.GetMouseButton(0))
                    SetSlider(RadialMenu.SliderValue(dx, dy, _sliderValue));
                else
                {
                    _dragging = false;
                    CommitSlider();
                }
            }
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && !_dragging)
            {
                SetSlider(RadialMenu.SliderStep(_sliderValue, wheel));
                _wheelUntil = Time.unscaledTime + 0.6f; // saved once the wheel rests
            }
            else if (_wheelUntil > 0f && Time.unscaledTime > _wheelUntil)
            {
                _wheelUntil = 0f;
                CommitSlider();
            }
            if (stick.sqrMagnitude > 0.5f)
            {
                _stick = stick;
                _padDragging = true;
                SetSlider(RadialMenu.SliderValue(stick.x, stick.y, _sliderValue));
            }
            else
            {
                _stick = Vector2.zero;
                if (_padDragging)
                {
                    _padDragging = false;
                    CommitSlider();
                }
            }
        }

        private void SetSlider(int value)
        {
            if (_slider == null || value == _sliderValue)
                return;
            _sliderValue = value;
            _sliderDirty = true;
            ExpressionMenu.Preview(_slider, value);
        }

        /// <summary>Saves the slider value (file, sync) once the user lets go.</summary>
        private void CommitSlider()
        {
            if (_slider != null && _sliderDirty)
                ExpressionMenu.Set(_slider, _sliderValue);
            _sliderDirty = false;
        }

        private void LateUpdate()
        {
            // the game hides and locks the cursor again on its own
            if (_open)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
        }

        private void Open()
        {
            _open = true;
            _stick = Vector2.zero;
            _hover = RadialMenu.HitNone;
            _data = null;
            _nav = null;
            _cursorVisible = Cursor.visible;
            _cursorLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            Refresh();
        }

        private void Close()
        {
            if (!_open)
                return;
            _open = false;
            CommitSlider();
            _dragging = _padDragging = false;
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLock;
            Unblock();
        }

        /// <summary>Menu of the current own avatar; rebuilt when it changes, keeping the position.</summary>
        private void Refresh()
        {
            var data = ExpressionMenu.Data(out _reason);
            if (data == _data && (data == null) == (_nav == null))
                return;
            _data = data;
            if (data == null)
            {
                _nav = null;
                return;
            }
            string path = ExpressionMenu.OwnPath;
            var root = RadialMenu.Build(data, path != null ? System.IO.Path.GetFileNameWithoutExtension(path) : Loc.T("Expressions"));
            if (_nav == null)
                _nav = new RadialNav(root);
            else
                _nav.Rebase(root);
        }

        /// <summary>The game gets no input while the radial is open (otherwise clicks and the stick also move the figure).</summary>
        private void Block()
        {
            if (!ReInput.isReady)
                return;
            try
            {
                foreach (Player p in ReInput.players.Players)
                    foreach (ControllerMap m in p.controllers.maps.GetAllMaps())
                        if (m.enabled)
                        {
                            m.enabled = false;
                            _blocked.Add(m);
                        }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("radial input block: " + e.Message);
            }
        }

        private void Unblock()
        {
            foreach (var m in _blocked)
                try { if (m != null) m.enabled = true; }
                catch (Exception) { }
            _blocked.Clear();
        }

        private void OnDisable() => Close();

        // drawing

        private Texture2D Disc
        {
            get
            {
                if (_disc != null)
                    return _disc;
                const int n = 128;
                _disc = new Texture2D(n, n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var px = new Color32[n * n];
                float c = (n - 1) / 2f, r = n / 2f - 1f;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                        byte a = (byte)(Mathf.Clamp01(r - d + 0.5f) * 255);
                        px[y * n + x] = new Color32(255, 255, 255, a);
                    }
                _disc.SetPixels32(px);
                _disc.Apply(true, true);
                return _disc;
            }
        }

        private void Circle(Vector2 centre, float size, Color fill, float border)
        {
            var old = GUI.color;
            GUI.color = Ink;
            GUI.DrawTexture(new Rect(centre.x - size / 2, centre.y - size / 2, size, size), Disc);
            GUI.color = fill;
            float s = size - 2 * border;
            GUI.DrawTexture(new Rect(centre.x - s / 2, centre.y - s / 2, s, s), Disc);
            GUI.color = old;
        }

        private static void Text(Rect r, string text, int size, Color color, Color outline)
        {
            var st = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true, clipping = TextClipping.Overflow };
            st.normal.textColor = outline;
            int o = Mathf.Max(1, size / 10);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0)
                        GUI.Label(new Rect(r.x + dx * o, r.y + dy * o, r.width, r.height), text, st);
            st.normal.textColor = color;
            GUI.Label(r, text, st);
        }

        private void OnGUI()
        {
            if (!_open)
                return;
            int depth = GUI.depth;
            GUI.depth = -1000;
            Layout(out Vector2 c, out float R, out float item, out float mid);
            float border = Mathf.Max(3f, R * 0.018f);
            int font = Mathf.RoundToInt(Mathf.Clamp(R * 0.065f, 13f, 26f));

            var bg = GUI.color;
            GUI.color = new Color(Window.r, Window.g, Window.b, 0.85f);
            float back = 2 * R + item * 1.15f;
            GUI.DrawTexture(new Rect(c.x - back / 2, c.y - back / 2, back, back), Disc);
            GUI.color = bg;

            if (_nav == null)
            {
                Circle(c, R * 0.9f, Window, border);
                Text(new Rect(c.x - R * 0.4f, c.y - R * 0.3f, R * 0.8f, R * 0.6f), _reason ?? "", font, Color.white, Ink);
                GUI.depth = depth;
                return;
            }

            if (_nav.Slider != null)
            {
                DrawSlider(c, R, item, mid, border, font);
                GUI.depth = depth;
                return;
            }

            var entries = _nav.Current.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                RadialMenu.SlotCentre(i, entries.Count, c.x, c.y, R, out float px, out float py);
                var p = new Vector2(px, py);
                bool hover = i == _hover;
                float size = hover ? item * 1.12f : item;
                Circle(p, size, hover ? Selected : Row, border);
                string label = e.Kind == RadialKind.Option ? ExpressionMenu.OptionLabel(e.Label) : e.Label == RadialMenu.MoreLabel ? Loc.T(e.Label) : e.Label;
                float w = size * 0.86f;
                var icon = ExpressionMenu.Icon(e.Icon);
                if (icon != null)
                {
                    // the creator's icon (VRChat menu) on top, a smaller label below it
                    float s = size * 0.5f;
                    GUI.DrawTexture(new Rect(p.x - s / 2, p.y - size * 0.36f, s, s), icon, ScaleMode.ScaleToFit, true);
                    Text(new Rect(p.x - w / 2, p.y + size * 0.15f, w, size * 0.24f), label, Mathf.RoundToInt(font * 0.75f),
                         hover ? Ink : Color.white, hover ? Selected : Ink);
                }
                else
                {
                    Text(new Rect(p.x - w / 2, p.y - size * 0.3f, w, size * 0.6f), label, font, hover ? Ink : Color.white, hover ? Selected : Ink);
                }
                // state: toggles green/red, chosen option green, submenus three dots (without icon)
                var dot = new Vector2(p.x + size * 0.33f, p.y - size * 0.33f);
                if (e.Kind == RadialKind.Submenu)
                {
                    if (icon == null)
                        Text(new Rect(p.x - w / 2, p.y + size * 0.18f, w, size * 0.25f), "•••", font, hover ? Ink : TextDim, hover ? Selected : Ink);
                }
                else if (e.Kind == RadialKind.Slider)
                {
                    string pct = ExpressionMenu.Get(e.Control) + " %";
                    if (icon == null)
                        Text(new Rect(p.x - w / 2, p.y + size * 0.18f, w, size * 0.25f), pct, Mathf.RoundToInt(font * 0.8f), hover ? Ink : TextDim, hover ? Selected : Ink);
                }
                else if (e.Kind == RadialKind.Toggle)
                    Circle(dot, size * 0.24f, e.IsActive(ExpressionMenu.Get) ? On : Off, border * 0.8f);
                else if (e.IsActive(ExpressionMenu.Get))
                    Circle(dot, size * 0.24f, On, border * 0.8f);
            }

            // centre: title, back / close
            bool centreHover = _hover == RadialMenu.HitCentre;
            Circle(c, centreHover ? mid * 1.05f : mid, centreHover ? Row : Window, border);
            Text(new Rect(c.x - mid * 0.42f, c.y - mid * 0.3f, mid * 0.84f, mid * 0.36f), _nav.Current.Title, font, Selected, Ink);
            string hint = _nav.Current.Parent != null ? Loc.T("Back") : Loc.T("Close");
            Text(new Rect(c.x - mid * 0.42f, c.y + mid * 0.02f, mid * 0.84f, mid * 0.3f), hint, Mathf.RoundToInt(font * 0.8f), centreHover ? Color.white : TextDim, Ink);

            // pointer
            if (_stick.sqrMagnitude > 0.0001f)
            {
                var dir = _stick.normalized;
                float len = Mathf.Min(_stick.magnitude, 1f) * mid * 0.5f;
                Circle(new Vector2(c.x + dir.x * len, c.y - dir.y * len), R * 0.07f, Selected, border * 0.7f);
            }
            GUI.depth = depth;
        }

        /// <summary>Slider: ring of dots lit up to the value, a knob at the value, the value in the centre.</summary>
        private void DrawSlider(Vector2 c, float R, float item, float mid, float border, int font)
        {
            const int dots = 40;
            int value = _slider != null ? _sliderValue : 0;
            for (int i = 0; i < dots; i++)
            {
                RadialMenu.SlotCentre(i, dots, c.x, c.y, R, out float x, out float y);
                bool lit = value > 0 && i * 100 <= value * dots;
                Circle(new Vector2(x, y), item * 0.2f, lit ? Selected : Row, border * 0.6f);
            }
            RadialMenu.SlotCentre(value, ExpressionData.RadialSteps, c.x, c.y, R, out float kx, out float ky);
            Circle(new Vector2(kx, ky), item * 0.45f, _dragging || _padDragging ? Selected : On, border);

            bool centreHover = _hover == RadialMenu.HitCentre;
            Circle(c, centreHover ? mid * 1.05f : mid, centreHover ? Row : Window, border);
            Text(new Rect(c.x - mid * 0.42f, c.y - mid * 0.36f, mid * 0.84f, mid * 0.3f), _nav.Slider.Label, font, Selected, Ink);
            Text(new Rect(c.x - mid * 0.42f, c.y - mid * 0.08f, mid * 0.84f, mid * 0.3f), value + " %", Mathf.RoundToInt(font * 1.3f), Color.white, Ink);
            Text(new Rect(c.x - mid * 0.42f, c.y + mid * 0.18f, mid * 0.84f, mid * 0.22f), Loc.T("Back"), Mathf.RoundToInt(font * 0.75f), centreHover ? Color.white : TextDim, Ink);
        }

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}
