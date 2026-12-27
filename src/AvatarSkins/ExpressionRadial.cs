using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// Radial quick menu for the own avatar's expressions (task 003): F (or the right stick button) opens and closes
    /// it. Mouse: the cursor is shown, click an entry to choose it, click the centre or right click to go back.
    /// Controller: left stick points, A chooses, B goes back. Sliders (VRChat radial puppets): hold the mouse button on
    /// the ring and turn, mouse wheel ±1 %, or turn the left stick; saved on release.
    /// Look (task 025): a wheel of ring segments in a colour theme, drawn by RadialView.
    /// Logic: Logic/RadialMenu.cs.
    /// </summary>
    [DefaultExecutionOrder(-30000)] // before the EventSystem, so a click on the radial never reaches the game's UI
    internal sealed class ExpressionRadial : MonoBehaviour
    {
        internal static ConfigEntry<KeyboardShortcut> RadialKey;
        internal static ConfigEntry<bool> RadialPad;

        private bool _open;
        /// <summary>The radial is open (the emote wheel does not open meanwhile).</summary>
        internal static bool OpenNow;
        private AvatarShowcase _showcase;
        internal static ConfigEntry<bool> ShowcaseCfg;
        internal static ConfigEntry<float> ShowcaseLightCfg;
        private ExpressionData _data;
        private RadialNav _nav;
        private string _reason;
        private Vector2 _stick;
        private int _hover = RadialMenu.HitNone;
        private bool _cursorVisible;
        private CursorLockMode _cursorLock;
        private static PropertyInfo _menuOpen;
        private static bool _menuLooked;
        private readonly HashSet<ControllerMap> _blocked = new HashSet<ControllerMap>();
        // open slider: shown value, not saved yet while dragging
        private ExpressionControl _slider;
        private int _sliderValue;
        private bool _sliderDirty, _dragging, _padDragging;
        private float _wheelUntil;
        private readonly AvatarPicker _picker = new AvatarPicker(); // task 024: avatar list right of the radial
        internal static ConfigEntry<bool> AnimationCfg;
        private readonly RadialAnim _anim = new RadialAnim(); // task 026
        private readonly ReportButtons _report = new ReportButtons(); // task 029
        private float _reshowAt;
        private string _shownPath;

        internal static void BindConfig(ConfigFile cfg)
        {
            const string s = ConfigCompat.AvatarsSection;
            // was "RadialKey" = R until 0.8.1; R is also the game's "View Map" (Host Tools): an old R becomes F once (ConfigCompat)
            RadialKey = ConfigMigrator.Bind(cfg, s, "RadialMenuKey", new KeyboardShortcut(KeyCode.F),
                "Opens and closes the radial expressions menu of your avatar (click an entry, right click = back).");
            RadialPad = ConfigMigrator.Bind(cfg, s, "RadialPad", true,
                "Controller: the right stick button opens and closes the radial menu (left stick points, A chooses, B goes back).");
            ShowcaseCfg = ConfigMigrator.Bind(cfg, s, "RadialShowcase", true,
                "Show your avatar large next to the radial menu (drag with the mouse to turn it).");
            ShowcaseLightCfg = ConfigMigrator.Bind(cfg, s, "RadialShowcaseLight", 0.5f,
                "Brightness of the large avatar next to the radial menu (it has its own light): 0.5 = about as in the lobby, 0.8 = full, lower = darker.");
            AvatarPicker.OpenCfg = ConfigMigrator.Bind(cfg, s, "RadialListOpen", true,
                "The avatar list next to the radial menu is unfolded (a click on its header changes and saves this).");
            AvatarPicker.FavouritesCfg = ConfigMigrator.Bind(cfg, s, "RadialFavourites", "",
                "Avatars with a star in that list (shown first), file names separated by |.");
            AnimationCfg = ConfigMigrator.Bind(cfg, s, "RadialAnimation", true,
                "Short animation when the radial menu opens and when you enter or leave a submenu.");
            var names = new List<string>();
            foreach (var t in RadialTheme.All)
                names.Add(t.Name);
            AvatarPicker.ThemeCfg = ConfigMigrator.Bind(cfg, s, "RadialTheme", RadialTheme.All[0].Name,
                "Colours of the radial menu: " + string.Join(", ", names) + " (also the dots below the avatar list).");
            RadialView.UseTheme(AvatarPicker.ThemeCfg.Value);
            AvatarPicker.ThemeCfg.SettingChanged += (_, __) => RadialView.UseTheme(AvatarPicker.ThemeCfg.Value);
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
        private static void Layout(out Vector2 c, out float outer, out float hub)
        {
            outer = Mathf.Min(Screen.height * 0.375f, 560f);
            c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            hub = outer * RadialArt.Hub;
        }

        /// <summary>Button below the wheel: all entries of this avatar back to default (task 027).</summary>
        private static Rect ResetRect(Vector2 c, float outer) =>
            new Rect(c.x - outer * 0.36f, c.y + outer * 1.07f, outer * 0.72f, outer * 0.11f);

        /// <summary>Pointer in IMGUI coordinates (y down).</summary>
        private static Vector2 Pointer => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

        private void Update()
        {
            bool key = RadialKey.Value.MainKey != KeyCode.None && RadialKey.Value.IsDown();
            ReadPad(out bool padToggle, out Vector2 stick, out bool padA, out bool padB);

            if (!_open)
            {
                if (_uiBlocked.Count > 0 && Time.frameCount > _uiUnblockFrame)
                    SetUiBlocked(false); // one frame later: the click that closed the radial must not reach the game
                if ((key || padToggle) && !ModMenuOpen && Plugin.Active && !AvatarCheck.Running && !EmoteWheel.OpenNow)
                    Open();
                return;
            }
            bool typing = _picker.Typing || _report.Writing; // letters and Esc belong to the text field
            if (typing)
                key = false;
            if (key || padToggle || (Input.GetKeyDown(KeyCode.Escape) && !typing) || ModMenuOpen || !Plugin.Active)
            {
                Close();
                return;
            }
            Block();
            BlockUiUnderPointer();
            Refresh();
            if (_reshowAt <= 0f && ShowcaseMath.AvatarChanged(_shownPath, ExpressionMenu.OwnPath))
            {
                // own avatar switched while open (F7, config): rebuild the preview once the new avatar is attached
                _shownPath = ExpressionMenu.OwnPath;
                if (_showcase != null)
                    _showcase.Hide();
                _reshowAt = Time.realtimeSinceStartup + 0.8f;
            }
            if (_reshowAt > 0f && Time.realtimeSinceStartup >= _reshowAt)
            {
                _reshowAt = 0f; // the new avatar is attached by now (config change → rebuild after 0.3 s)
                ShowShowcase();
            }
            if (_report.Writing)
            {
                _hover = RadialMenu.HitNone;
                return; // the window handles its clicks in OnGUI
            }
            Layout(out Vector2 c, out float outer, out float hub);
            if (!_dragging && _picker.Covers(Pointer, outer)) // a slider drag may pass over the list or the preview
            {
                _hover = RadialMenu.HitNone;
                return; // the list handles its clicks in OnGUI
            }
            if (!_dragging && _showcase != null && _showcase.HandleMouse())
                return; // the mouse turns or zooms the large avatar: no menu click
            if (_nav != null && !_dragging && Input.GetMouseButtonDown(0) && ResetRect(c, outer).Contains(Pointer))
            {
                CommitSlider(); // a value just changed by the wheel belongs to what can be undone
                _wheelUntil = 0f;
                ExpressionMenu.ResetOrUndo();
                if (_slider != null)
                    _sliderValue = ExpressionMenu.Get(_slider);
                return;
            }
            if (_nav != null && !_dragging && Input.GetMouseButtonDown(0) && _report.Covers(Pointer, c, outer))
            {
                CommitSlider(); // the report names the value shown
                _wheelUntil = 0f;
                _report.Click(Pointer, c, outer, MenuPath, _showcase);
                return;
            }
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
                Vector2 m = Pointer;
                _hover = RadialMenu.HitAt(m.x, m.y, count, c.x, c.y, outer, hub);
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
                var chosen = _hover < count ? _nav.Current.Entries[_hover].Control : null; // null: a submenu
                _nav.Activate(_hover, ExpressionMenu.Get, ExpressionMenu.Set);
                if (chosen != null)
                    _report.Used(chosen);
                if (_nav.Slider != null)
                {
                    _slider = _nav.Slider.Control;
                    _sliderValue = ExpressionMenu.Get(_slider);
                    _sliderDirty = _dragging = _padDragging = false;
                }
            }
        }

        /// <summary>Open submenu ("Clothes / Tops"), "" at the top.</summary>
        private string MenuPath
        {
            get
            {
                string path = "";
                for (var n = _nav?.Current; n?.Parent != null; n = n.Parent)
                    path = path.Length == 0 ? n.Title : n.Title + " / " + path;
                return path;
            }
        }

        private void UpdateSlider(Vector2 stick, bool padA, bool padB)
        {
            Layout(out Vector2 c, out float outer, out float hub);
            Vector3 m = Input.mousePosition; // y up
            float dx = m.x - c.x, dy = m.y - c.y;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            bool inCentre = dist <= hub;
            _hover = inCentre ? RadialMenu.HitCentre : RadialMenu.HitNone;
            if (Input.GetMouseButtonDown(1) || padA || padB || (Input.GetMouseButtonDown(0) && inCentre))
            {
                CommitSlider();
                _nav.Back();
                return;
            }
            if (Input.GetMouseButtonDown(0) && dist <= outer)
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
                int depth = -1;
                if (_nav != null)
                {
                    depth = _nav.Slider != null ? 1 : 0;
                    for (var n = _nav.Current; n?.Parent != null; n = n.Parent)
                        depth++;
                }
                _anim.Tick(Time.unscaledDeltaTime, depth, AnimationCfg == null || AnimationCfg.Value);
            }
        }

        private void Open()
        {
            _open = true;
            OpenNow = true;
            _stick = Vector2.zero;
            _hover = RadialMenu.HitNone;
            _data = null;
            _nav = null;
            _cursorVisible = Cursor.visible;
            _cursorLock = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            Refresh();
            _picker.Reload();
            _anim.Start();
            _reshowAt = 0f;
            ShowShowcase();
        }

        private void ShowShowcase()
        {
            _shownPath = ExpressionMenu.OwnPath;
            if (ShowcaseCfg != null && !ShowcaseCfg.Value)
                return;
            try
            {
                if (_showcase == null)
                    _showcase = gameObject.AddComponent<AvatarShowcase>();
                Layout(out _, out float outer, out _);
                _showcase.Show(ExpressionMenu.OwnPath, outer);
            }
            catch (Exception e) { Plugin.Log.LogWarning("avatar showcase: " + e.Message); }
        }

        /// <summary>Another avatar from the list; the list stays open.</summary>
        private void ChooseAvatar(string file)
        {
            Plugin.OwnFile.Value = file; // saved by BepInEx; the config reaction rebuilds the avatars
            Plugin.Log.LogInfo("own avatar (list): " + (file.Length > 0 ? file : "default figure"));
            CommitSlider();
            _slider = null;
            _data = null;
            _nav = null;
            if (_showcase != null)
                _showcase.Hide();
            _reshowAt = Time.realtimeSinceStartup + 0.8f;
        }

        private void Close()
        {
            if (!_open)
                return;
            _open = false;
            OpenNow = false;
            CommitSlider();
            _picker.StopTyping();
            _report.Close();
            _dragging = _padDragging = false;
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLock;
            Unblock();
            _uiUnblockFrame = Time.frameCount;
            if (_showcase != null)
                _showcase.Hide();
        }

        private readonly List<UnityEngine.EventSystems.EventSystem> _uiBlocked = new List<UnityEngine.EventSystems.EventSystem>();
        private int _uiUnblockFrame;

        /// <summary>The game's UI (uGUI EventSystems) gets no clicks while the pointer is on the radial; beside it, it does.</summary>
        private void BlockUiUnderPointer()
        {
            Layout(out Vector2 c, out float outer, out _);
            Vector2 m = Pointer;
            SetUiBlocked(_dragging || RadialMenu.Covers(m.x, m.y, c.x, c.y, outer)
                || (_nav != null && (ResetRect(c, outer).Contains(m) || _report.Covers(m, c, outer)))
                || (_showcase != null && _showcase.Covers(m)) || _picker.Covers(m, outer));
        }

        private void SetUiBlocked(bool block)
        {
            try
            {
                if (block && _uiBlocked.Count == 0)
                {
                    // all of them: the game may keep one per local player
                    foreach (var es in FindObjectsOfType<UnityEngine.EventSystems.EventSystem>())
                        if (es.enabled)
                        {
                            es.enabled = false;
                            _uiBlocked.Add(es);
                        }
                }
                else if (!block && _uiBlocked.Count > 0)
                {
                    foreach (var es in _uiBlocked)
                        if (es != null)
                            es.enabled = true;
                    _uiBlocked.Clear();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("radial UI block: " + e.Message);
                _uiBlocked.Clear();
            }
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

        private void Awake() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnDestroy() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;

        /// <summary>Match ends, lobby → board …: close at once, the figure and the EventSystems are being destroyed.</summary>
        private void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            try
            {
                Close();
                SetUiBlocked(false);
                if (_showcase != null)
                    _showcase.Hide();
            }
            catch (Exception e) { Plugin.Log.LogWarning("radial scene change: " + e.Message); }
        }

        private void OnDisable()
        {
            Close();
            SetUiBlocked(false);
        }

        // drawing

        private static readonly Color White = Color.white;

        private void OnGUI()
        {
            if (!_open)
                return;
            int depth = GUI.depth;
            GUI.depth = -1000;
            RadialView.Alpha = _anim.OpenAlpha;
            if (_showcase != null)
                _showcase.Draw();
            Layout(out Vector2 c, out float outer, out float hub);
            int font = Mathf.RoundToInt(Mathf.Clamp(outer * 0.054f, 13f, 30f));
            var matrix = GUI.matrix;
            ScaleAround(c, _anim.OpenScale);
            RadialView.Wheel(c, outer);
            if (_nav == null)
            {
                float w = outer * 1.3f, h = outer * 0.5f;
                RadialView.Panel(new Rect(c.x - w / 2, c.y - h / 2, w, h), RadialView.Hex(RadialView.Theme.Hub, 0.97f), 14f);
                RadialView.Text(new Rect(c.x - w * 0.46f, c.y - h * 0.45f, w * 0.92f, h * 0.9f), _reason, font, White);
            }
            else if (_nav.Slider != null)
                DrawSlider(c, outer, hub, font);
            else
                DrawEntries(c, outer, hub, font);
            GUI.matrix = matrix;
            RadialView.Alpha = _anim.OpenAlpha;
            if (_nav != null)
            {
                DrawReset(ResetRect(c, outer), font);
                if (PerfMonitor.DevTools)
                {
                    _report.Draw(c, outer, font);
                    _report.DrawWindow(c, outer, font, MenuPath, _showcase);
                }
                else
                    _report.Close();
            }
            else
                _report.Close();
            var type = Event.current.type; // while writing the list is only shown
            if (!_report.Writing || type == EventType.Repaint || type == EventType.Layout)
                _picker.Draw(outer, font, ChooseAvatar); // last: choosing changes _nav
            RadialView.Alpha = 1f;
            GUI.depth = depth;
        }

        private static void DrawReset(Rect r, int font)
        {
            var t = RadialView.Theme;
            var action = ExpressionMenu.ResetAction();
            bool on = action != ResetUndo.Action.Nothing, hover = on && r.Contains(Event.current.mousePosition);
            float radius = r.height / 2;
            RadialView.Panel(r, RadialView.Hex(hover ? t.PanelRow : t.Panel, on ? 0.96f : 0.6f), radius);
            RadialView.Frame(r, RadialView.Hex(hover ? t.Accent : t.Glow, on ? 0.8f : 0.3f), 1.5f, radius);
            string label = action == ResetUndo.Action.Reset ? "Reset avatar"
                : action == ResetUndo.Action.Undo ? "Undo reset" : "Everything at default";
            RadialView.Label(r, Loc.T(label), Mathf.RoundToInt(font * 0.85f), on ? White : RadialView.Hex(t.TextDim, 0.8f), TextAnchor.MiddleCenter, on);
        }

        private static void ScaleAround(Vector2 c, float scale)
        {
            if (Mathf.Abs(scale - 1f) > 0.0005f)
                GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), c);
        }

        private void DrawEntries(Vector2 c, float outer, float hub, int font)
        {
            var t = RadialView.Theme;
            var entries = _nav.Current.Entries;
            int count = entries.Count;
            var matrix = GUI.matrix;
            ScaleAround(c, _anim.LevelScale);
            RadialView.Alpha = _anim.OpenAlpha * _anim.LevelAlpha;
            float middle = outer * (RadialArt.Hub + 0.95f) / 2f; // centre of the ring
            // room for icon and label: the width of the segment there
            float width = count <= 2 ? outer * 0.62f : Mathf.Min(outer * 0.5f, 2 * middle * Mathf.Sin(Mathf.PI / count) * 0.88f);
            for (int i = 0; i < count; i++)
            {
                var e = entries[i];
                bool hover = i == _hover, active = e.IsActive(ExpressionMenu.Get);
                if (active)
                    RadialView.Segment(c, outer, i, count, new Color(RadialView.On.r, RadialView.On.g, RadialView.On.b, 0.13f));
                if (hover)
                    RadialView.Segment(c, outer, i, count, RadialView.Hex(t.Accent, 0.26f));
                if (active)
                    RadialView.Edge(c, outer, i, count, RadialView.On);
                else if (hover)
                    RadialView.Edge(c, outer, i, count, RadialView.Hex(t.Accent));
                if (count > 1)
                    RadialView.Divider(c, outer, RadialMenu.AngleOf(i, count) + 180f / count, RadialView.Hex(t.Glow, 0.3f));
            }
            for (int i = 0; i < count; i++)
            {
                var e = entries[i];
                bool hover = i == _hover;
                RadialMenu.SlotCentre(i, count, c.x, c.y, middle, out float px, out float py);
                string label = e.Kind == RadialKind.Option ? ExpressionMenu.OptionLabel(e.Label)
                    : e.Label == RadialMenu.MoreLabel ? Loc.T(e.Label) : e.Label;
                var icon = ExpressionMenu.Icon(e.Icon);
                float s = outer * (hover ? 0.25f : 0.225f), lineH = font * 1.3f;
                float below; // bottom of the label
                if (icon != null)
                {
                    RadialView.Icon(new Rect(px - s / 2, py - outer * 0.07f - s / 2, s, s), icon);
                    var box = new Rect(px - width / 2, py + outer * 0.055f, width, lineH * 2);
                    RadialView.Text(box, label, Mathf.RoundToInt(font * 0.9f), White, TextAnchor.UpperCenter);
                    below = py + outer * 0.2f;
                }
                else
                {
                    RadialView.Text(new Rect(px - width / 2, py - lineH * 1.5f, width, lineH * 3), label, font, White);
                    below = py + outer * 0.145f;
                }
                if (e.Kind == RadialKind.Slider)
                    RadialView.Text(new Rect(px - width / 2, below - lineH / 2, width, lineH), ExpressionMenu.Get(e.Control) + " %",
                        Mathf.RoundToInt(font * 0.8f), RadialView.Hex(t.Accent));
                else if (e.Kind == RadialKind.Submenu)
                    for (int k = -1; k <= 1; k++) // three dots: opens a submenu
                        RadialView.Disc(new Vector2(px + k * outer * 0.028f, below), outer * 0.0085f, RadialView.Hex(hover ? t.Accent : t.TextDim));
            }

            GUI.matrix = matrix;
            DrawHub(c, hub, _nav.Current.Title, font, _nav.Current.Parent != null);
            if (_stick.sqrMagnitude > 0.0001f) // controller: where the stick points
            {
                var dir = _stick.normalized;
                RadialView.Disc(new Vector2(c.x + dir.x * hub, c.y - dir.y * hub), outer * 0.024f, RadialView.Hex(t.Accent));
            }
        }

        private void DrawHub(Vector2 c, float hub, string title, int font, bool back, string value = null)
        {
            var t = RadialView.Theme;
            bool hover = _hover == RadialMenu.HitCentre;
            if (hover)
                RadialView.Disc(c, hub * 0.9f, RadialView.Hex(t.PanelRow, 0.55f));
            RadialView.Rim(c, hub * 0.9f, RadialView.Hex(hover ? t.Accent : t.Glow, hover ? 1f : 0.45f));
            float w = hub * 1.4f;
            if (value == null)
                RadialView.Text(new Rect(c.x - w / 2, c.y - hub * 0.42f, w, hub * 0.6f), title, font, White);
            else
            {
                RadialView.Text(new Rect(c.x - w / 2, c.y - hub * 0.62f, w, hub * 0.42f), title, Mathf.RoundToInt(font * 0.85f), RadialView.Hex(t.TextDim));
                RadialView.Text(new Rect(c.x - w / 2, c.y - hub * 0.2f, w, hub * 0.45f), value, Mathf.RoundToInt(font * 1.6f), White);
            }
            var dim = hover ? White : RadialView.Hex(t.TextDim);
            float y = c.y + hub * 0.46f;
            RadialView.Text(new Rect(c.x - w / 2, y - font * 0.7f, w, font * 1.4f), Loc.T(back ? "Back" : "Close"), Mathf.RoundToInt(font * 0.8f), dim);
            if (back)
                RadialView.Chevron(new Vector2(c.x, c.y + hub * 0.7f), hub * 0.2f, 270, dim);
        }

        /// <summary>Slider: the ring fills clockwise up to the value, a knob at its end, the value in the hub.</summary>
        private void DrawSlider(Vector2 c, float outer, float hub, int font)
        {
            var t = RadialView.Theme;
            int value = _slider != null ? _sliderValue : 0;
            var matrix = GUI.matrix;
            ScaleAround(c, _anim.LevelScale);
            RadialView.Alpha = _anim.OpenAlpha * _anim.LevelAlpha;
            RadialView.Arc(c, outer, 100, RadialView.Hex(t.Hub));
            RadialView.Arc(c, outer, value, RadialView.Hex(t.Accent));
            RadialMenu.SlotCentre(value, ExpressionData.RadialSteps, c.x, c.y, outer * 0.70f, out float kx, out float ky);
            bool held = _dragging || _padDragging;
            RadialView.Disc(new Vector2(kx, ky), outer * (held ? 0.105f : 0.095f), RadialView.Hex(t.Hub));
            RadialView.Disc(new Vector2(kx, ky), outer * (held ? 0.085f : 0.075f), White);
            GUI.matrix = matrix;
            DrawHub(c, hub, _nav.Slider.Label, font, true, value + " %");
        }
    }
}
