using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// Task 030: the emote wheel, separate from the expressions radial. Its key opens it; with the wheel closed and an emote
    /// running the same key stops the emote. Top level: dances, gestures, taunts; a click on an emote plays it and closes.
    /// </summary>
    internal sealed class EmoteWheel : MonoBehaviour
    {
        internal static ConfigEntry<KeyboardShortcut> WheelKey;
        internal static ConfigEntry<bool> WheelPad;
        internal static bool OpenNow;

        private string _group; // null = top level
        private int _hover = RadialMenu.HitNone;
        private Vector2 _stick;
        private bool _cursorVisible;
        private CursorLockMode _cursorLock;
        private readonly RadialAnim _anim = new RadialAnim();
        private readonly HashSet<ControllerMap> _blocked = new HashSet<ControllerMap>();
        private readonly List<UnityEngine.EventSystems.EventSystem> _uiBlocked = new List<UnityEngine.EventSystems.EventSystem>();
        private int _uiUnblockFrame;

        internal static void BindConfig(ConfigFile cfg)
        {
            const string s = ConfigCompat.AvatarsSection;
            WheelKey = ConfigMigrator.Bind(cfg, s, "EmoteWheelKey", new KeyboardShortcut(KeyCode.G),
                "Opens the emote wheel (dances, gestures, taunts). While an emote runs, the same key stops it. Moving stops it too.");
            WheelPad = ConfigMigrator.Bind(cfg, s, "EmoteWheelPad", true,
                "Controller: the left stick button opens the emote wheel and stops a running emote (left stick points, A chooses, B goes back).");
        }

        private List<string> Labels(out int count)
        {
            var l = new List<string>();
            if (_group == null)
                foreach (var g in EmoteCatalog.Groups)
                    l.Add(g);
            else
                foreach (var e in EmoteCatalog.InGroup(_group))
                    l.Add(e.Label);
            count = l.Count;
            return l;
        }

        private static void Layout(out Vector2 c, out float outer, out float hub)
        {
            outer = Mathf.Min(Screen.height * 0.33f, 480f);
            c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            hub = outer * RadialArt.Hub;
        }

        private static Vector2 Pointer => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

        private void ReadPad(out bool toggle, out Vector2 stick, out bool a, out bool b)
        {
            stick = Vector2.zero;
            toggle = a = b = false;
            if (!WheelPad.Value || !ReInput.isReady)
                return;
            try
            {
                foreach (Joystick j in ReInput.controllers.Joysticks)
                {
                    var t = j.GetTemplate<IGamepadTemplate>();
                    if (t == null)
                        continue;
                    toggle |= t.leftStick.press.justPressed;
                    a |= t.actionBottomRow1.justPressed;
                    b |= t.actionBottomRow2.justPressed;
                    Vector2 v = t.leftStick.value;
                    if (v.sqrMagnitude > stick.sqrMagnitude)
                        stick = v;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("emote wheel controller: " + e.Message);
                WheelPad.Value = false;
            }
        }

        private void Update()
        {
            bool key = WheelKey.Value.MainKey != KeyCode.None && WheelKey.Value.IsDown();
            ReadPad(out bool padToggle, out Vector2 stick, out bool padA, out bool padB);
            var player = EmotePlayer.Instance;

            if (!OpenNow)
            {
                if (_uiBlocked.Count > 0 && Time.frameCount > _uiUnblockFrame)
                    SetUiBlocked(false);
                if (!(key || padToggle) || player == null)
                    return;
                if (EmoteRules.KeyStops(false, EmotePlayer.OwnRunning != null))
                    player.StopOwn(EmoteEnd.Key);
                else if (!ExpressionRadial.OpenNow && !AvatarCheck.Running && EmotePlayer.AllowedNow && !EmotePlayer.OwnAirborne())
                    Open(); // not while spawning or jumping (the figure would hang at that height)
                return;
            }
            if (key || padToggle || Input.GetKeyDown(KeyCode.Escape) || ExpressionRadial.OpenNow || !EmotePlayer.AllowedNow)
            {
                Close();
                return;
            }
            Block();
            Layout(out Vector2 c, out float outer, out float hub);
            Vector2 m = Pointer;
            SetUiBlocked(RadialMenu.Covers(m.x, m.y, c.x, c.y, outer));
            Labels(out int count);
            if (stick.sqrMagnitude > 0.2f)
            {
                _stick = stick;
                int i = RadialMenu.IndexAt(stick.x, stick.y, count, 0.3f);
                _hover = i < 0 ? RadialMenu.HitCentre : i;
            }
            else
            {
                _stick = Vector2.zero;
                _hover = RadialMenu.HitAt(m.x, m.y, count, c.x, c.y, outer, hub);
            }
            bool choose = Input.GetMouseButtonDown(0) || padA;
            bool back = Input.GetMouseButtonDown(1) || padB || (choose && _hover == RadialMenu.HitCentre);
            if (back)
            {
                if (_group != null)
                    _group = null;
                else
                    Close();
            }
            else if (choose && _hover >= 0 && _hover < count)
            {
                if (_group == null)
                {
                    _group = EmoteCatalog.Groups[_hover];
                    _hover = RadialMenu.HitNone;
                }
                else
                {
                    var e = EmoteCatalog.InGroup(_group)[_hover];
                    if (EmotePlayer.Available(e))
                    {
                        player.PlayOwn(e);
                        Close();
                    }
                }
            }
            else if (choose && _hover == RadialMenu.HitNone)
                Close();
        }

        private void LateUpdate()
        {
            if (!OpenNow)
                return;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            _anim.Tick(Time.unscaledDeltaTime, _group == null ? 0 : 1, ExpressionRadial.AnimationCfg == null || ExpressionRadial.AnimationCfg.Value);
        }

        private void Open()
        {
            OpenNow = true;
            _group = null;
            _hover = RadialMenu.HitNone;
            _stick = Vector2.zero;
            _cursorVisible = Cursor.visible;
            _cursorLock = Cursor.lockState;
            EmotePlayer.ScanClips();
            _anim.Start();
        }

        private void Close()
        {
            if (!OpenNow)
                return;
            OpenNow = false;
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLock;
            Unblock();
            _uiUnblockFrame = Time.frameCount; // one frame later: the closing click must not reach the game
        }

        private void Awake() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnDestroy() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;

        private void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            Close();
            SetUiBlocked(false);
        }

        private void OnDisable()
        {
            Close();
            SetUiBlocked(false);
        }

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
            catch (Exception e) { Plugin.Log.LogWarning("emote wheel input block: " + e.Message); }
        }

        private void Unblock()
        {
            foreach (var m in _blocked)
                try { if (m != null) m.enabled = true; }
                catch (Exception) { }
            _blocked.Clear();
        }

        private void SetUiBlocked(bool block)
        {
            try
            {
                if (block && _uiBlocked.Count == 0)
                {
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
                Plugin.Log.LogWarning("emote wheel UI block: " + e.Message);
                _uiBlocked.Clear();
            }
        }

        private static readonly Color White = Color.white;

        private void OnGUI()
        {
            if (!OpenNow)
                return;
            int depth = GUI.depth;
            GUI.depth = -1000;
            var t = RadialView.Theme;
            Layout(out Vector2 c, out float outer, out float hub);
            int font = Mathf.RoundToInt(Mathf.Clamp(outer * 0.06f, 13f, 30f));
            var matrix = GUI.matrix;
            RadialView.Alpha = _anim.OpenAlpha;
            Scale(c, _anim.OpenScale);
            RadialView.Wheel(c, outer);
            Scale(c, _anim.LevelScale);
            RadialView.Alpha = _anim.OpenAlpha * _anim.LevelAlpha;

            var labels = Labels(out int count);
            var emotes = _group != null ? EmoteCatalog.InGroup(_group) : null;
            var running = EmotePlayer.OwnRunning;
            float middle = outer * (RadialArt.Hub + 0.95f) / 2f;
            float width = count <= 2 ? outer * 0.62f : Mathf.Min(outer * 0.5f, 2 * middle * Mathf.Sin(Mathf.PI / count) * 0.88f);
            for (int i = 0; i < count; i++)
            {
                bool hover = i == _hover;
                bool on = emotes != null && running != null && emotes[i].Id == running.Id;
                if (on)
                    RadialView.Segment(c, outer, i, count, new Color(RadialView.On.r, RadialView.On.g, RadialView.On.b, 0.13f));
                if (hover)
                    RadialView.Segment(c, outer, i, count, RadialView.Hex(t.Accent, 0.26f));
                if (on)
                    RadialView.Edge(c, outer, i, count, RadialView.On);
                else if (hover)
                    RadialView.Edge(c, outer, i, count, RadialView.Hex(t.Accent));
                if (count > 1)
                    RadialView.Divider(c, outer, RadialMenu.AngleOf(i, count) + 180f / count, RadialView.Hex(t.Glow, 0.3f));
            }
            for (int i = 0; i < count; i++)
            {
                RadialMenu.SlotCentre(i, count, c.x, c.y, middle, out float px, out float py);
                bool ok = emotes == null || EmotePlayer.Available(emotes[i]);
                float lineH = font * 1.3f;
                RadialView.Text(new Rect(px - width / 2, py - lineH * 1.5f, width, lineH * 3), Loc.T(labels[i]), font,
                    ok ? White : RadialView.Hex(t.TextDim, 0.6f));
                if (emotes == null)
                    for (int k = -1; k <= 1; k++)
                        RadialView.Disc(new Vector2(px + k * outer * 0.028f, py + outer * 0.13f), outer * 0.0085f, RadialView.Hex(i == _hover ? t.Accent : t.TextDim));
                else if (!ok)
                    RadialView.Text(new Rect(px - width / 2, py + lineH * 0.6f, width, lineH), Loc.T(emotes[i].Missing),
                        Mathf.RoundToInt(font * 0.7f), RadialView.Hex(t.TextDim, 0.8f));
            }
            GUI.matrix = matrix;
            RadialView.Alpha = _anim.OpenAlpha;

            bool hubHover = _hover == RadialMenu.HitCentre;
            if (hubHover)
                RadialView.Disc(c, hub * 0.9f, RadialView.Hex(t.PanelRow, 0.55f));
            RadialView.Rim(c, hub * 0.9f, RadialView.Hex(hubHover ? t.Accent : t.Glow, hubHover ? 1f : 0.45f));
            float w = hub * 1.4f;
            RadialView.Text(new Rect(c.x - w / 2, c.y - hub * 0.42f, w, hub * 0.6f), Loc.T(_group ?? "Emotes"), font, White);
            RadialView.Text(new Rect(c.x - w / 2, c.y + hub * 0.46f - font * 0.7f, w, font * 1.4f), Loc.T(_group != null ? "Back" : "Close"),
                Mathf.RoundToInt(font * 0.8f), hubHover ? White : RadialView.Hex(t.TextDim));
            if (_stick.sqrMagnitude > 0.0001f)
            {
                var dir = _stick.normalized;
                RadialView.Disc(new Vector2(c.x + dir.x * hub, c.y - dir.y * hub), outer * 0.024f, RadialView.Hex(t.Accent));
            }
            RadialView.Alpha = 1f;
            GUI.depth = depth;
        }

        private static void Scale(Vector2 c, float scale)
        {
            if (Mathf.Abs(scale - 1f) > 0.0005f)
                GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), c);
        }
    }
}
