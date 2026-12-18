using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>Task 024/025: panel right of the radial with all avatar files. Always there while the radial is open; a click
    /// on the header folds it up (remembered: [Avatars] RadialListOpen). Search field, favourites with a star come first
    /// (task 026, Logic/AvatarSearch.cs). Below the list the colour themes.</summary>
    internal sealed class AvatarPicker
    {
        internal static ConfigEntry<bool> OpenCfg;
        internal static ConfigEntry<string> ThemeCfg;
        internal static ConfigEntry<string> FavouritesCfg;

        private const float Pad = 8f;
        private const int StarColour = 0xffc94d;
        private List<string> _files = new List<string>();
        private List<string> _rows = new List<string>(); // shown: search hits, favourites first
        private List<string> _favs = new List<string>();
        private string _query = "";
        private bool _typing;
        private float _scroll;
        private bool _scrollToCurrent;
        private bool _drag;
        private float _grab;

        private static bool Expanded => OpenCfg == null || OpenCfg.Value;
        private static float RowH => Mathf.Round(Mathf.Clamp(Screen.height * 0.036f, 28f, 52f));
        private static float HeaderH => Mathf.Round(RowH * 1.55f);
        private static float SearchH => Mathf.Round(RowH * 1.2f);
        private static float FooterH => Mathf.Round(RowH * 1.25f);

        /// <summary>The search field has the keyboard.</summary>
        internal bool Typing => _typing;

        internal void StopTyping() => _typing = false;

        private void UpdateRows()
        {
            _favs = AvatarSearch.Favourites(FavouritesCfg?.Value);
            _rows = AvatarSearch.Rows(_files, _query, _favs, NameOf);
        }

        private void Search(string query)
        {
            if (query == _query)
                return;
            _query = query;
            _scroll = 0f;
            _scrollToCurrent = query.Length == 0;
            UpdateRows();
        }

        /// <summary>Reads the avatar folder again (each time the radial opens).</summary>
        internal void Reload()
        {
            _drag = _typing = false;
            _query = "";
            _scrollToCurrent = true;
            try
            {
                string dir = Plugin.AvatarDir;
                _files = AvatarCycle.Choices(Directory.Exists(dir) ? Directory.GetFiles(dir).Select(Path.GetFileName) : null);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("avatar list: " + e.Message);
                _files = AvatarCycle.Choices(null);
            }
            UpdateRows();
        }

        private void Layout(float reach, out Rect panel, out float listH)
        {
            ShowcaseMath.PickerRect(Screen.width, Screen.height, reach, out float x, out float y, out float w, out float maxH);
            listH = 0;
            float h = HeaderH;
            if (Expanded)
            {
                listH = ShowcaseMath.ListHeight(Mathf.Max(1, _rows.Count), RowH, 0, maxH - HeaderH - SearchH - FooterH);
                h += SearchH + listH + FooterH;
            }
            panel = new Rect(x, y, w, w > 0 ? h : 0);
        }

        internal bool Covers(Vector2 p, float reach)
        {
            Layout(reach, out Rect panel, out _);
            return panel.width > 0 && (_drag || panel.Contains(p));
        }

        private static string NameOf(string file) =>
            string.IsNullOrWhiteSpace(file) ? Loc.T("Default figure") : Path.GetFileNameWithoutExtension(file.Trim());

        /// <summary>Draws the panel and handles its clicks; chosen(file) when another avatar is picked ("" = game figure).</summary>
        internal void Draw(float reach, int font, Action<string> chosen)
        {
            Layout(reach, out Rect panel, out float listH);
            if (panel.width <= 0)
                return;
            var t = RadialView.Theme;
            var ev = Event.current;
            string cur = Plugin.OwnFile?.Value ?? "";
            int small = Mathf.RoundToInt(font * 0.72f), mid = Mathf.RoundToInt(font * 0.9f);
            float pad = Pad * 2;

            RadialView.Panel(panel, RadialView.Hex(t.Panel, 0.96f), 14f);
            RadialView.Frame(panel, RadialView.Hex(t.Glow, 0.55f), 1.5f, 14f);

            // header: current avatar, folds the list
            var header = new Rect(panel.x, panel.y, panel.width, HeaderH);
            if (header.Contains(ev.mousePosition))
                RadialView.Panel(new Rect(header.x + 4, header.y + 4, header.width - 8, header.height - 8), RadialView.Hex(t.PanelRow, 0.55f), 10f);
            float textW = header.width - 2 * pad - HeaderH * 0.5f;
            RadialView.Label(new Rect(header.x + pad, header.y + header.height * 0.12f, textW, header.height * 0.34f),
                Loc.T("Avatars"), small, RadialView.Hex(t.TextDim));
            RadialView.Label(new Rect(header.x + pad, header.y + header.height * 0.44f, textW, header.height * 0.46f),
                NameOf(cur), mid, Color.white, TextAnchor.MiddleLeft, true);
            RadialView.Chevron(new Vector2(header.xMax - pad - 6, header.center.y), RowH * 0.6f, Expanded ? 0 : 180, RadialView.Hex(t.Accent));
            if (GUI.Button(header, GUIContent.none, GUIStyle.none) && OpenCfg != null)
            {
                OpenCfg.Value = !OpenCfg.Value; // BepInEx saves it: remembered
                _scrollToCurrent = true;
                _typing = false;
                return;
            }
            if (!Expanded)
                return;

            DrawSearch(new Rect(panel.x, header.yMax, panel.width, SearchH), mid, cur, chosen);
            DrawList(new Rect(panel.x, header.yMax + SearchH, panel.width, listH), mid, cur, chosen);
            DrawThemes(new Rect(panel.x, panel.yMax - FooterH, panel.width, FooterH), small);
        }

        /// <summary>Search field: click it and type; Enter wears the first hit, Esc clears and leaves it.</summary>
        private void DrawSearch(Rect r, int font, string cur, Action<string> chosen)
        {
            var t = RadialView.Theme;
            var ev = Event.current;
            var box = new Rect(r.x + Pad, r.y + 2, r.width - 2 * Pad, r.height - 8);
            var clear = new Rect(box.xMax - box.height, box.y, box.height, box.height);
            if (ev.type == EventType.MouseDown && ev.button == 0)
            {
                _typing = box.Contains(ev.mousePosition); // a click elsewhere ends typing
                if (_typing)
                {
                    if (_query.Length > 0 && clear.Contains(ev.mousePosition))
                        Search("");
                    ev.Use();
                }
            }
            else if (_typing && ev.type == EventType.KeyDown)
            {
                if (ev.keyCode == KeyCode.Escape)
                {
                    Search("");
                    _typing = false;
                }
                else if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)
                {
                    _typing = false;
                    if (_query.Trim().Length > 0 && _rows.Count > 0 && !AvatarCycle.IsCurrent(_rows[0], cur))
                        chosen(_rows[0]);
                }
                else if (ev.keyCode == KeyCode.Backspace)
                    Search(AvatarSearch.Type(_query, '\b'));
                else if (ev.character != '\0' && ev.character != '\b')
                    Search(AvatarSearch.Type(_query, ev.character));
                ev.Use();
            }
            RadialView.Panel(box, RadialView.Hex(t.PanelRow, _typing ? 0.75f : 0.4f), 8f);
            if (_typing)
                RadialView.Frame(box, RadialView.Hex(t.Accent, 0.9f), 1.5f, 8f);
            bool caret = _typing && Time.unscaledTime % 1f < 0.55f;
            var text = new Rect(box.x + 10, box.y, box.width - 10 - box.height, box.height);
            if (_query.Length == 0 && !_typing)
                RadialView.Label(text, Loc.T("Search…"), font, RadialView.Hex(t.TextDim));
            else
                RadialView.Label(text, _query + (caret ? "|" : ""), font, Color.white);
            if (_query.Length > 0)
                RadialView.Label(clear, "×", Mathf.RoundToInt(font * 1.3f),
                    clear.Contains(ev.mousePosition) ? RadialView.Hex(t.Accent) : RadialView.Hex(t.TextDim), TextAnchor.MiddleCenter);
        }

        private void DrawList(Rect list, int font, string cur, Action<string> chosen)
        {
            var t = RadialView.Theme;
            var ev = Event.current;
            float rowH = RowH, content = _rows.Count * rowH;
            if (_scrollToCurrent)
            {
                _scrollToCurrent = false;
                _scroll = ShowcaseMath.ScrollTo(Mathf.Max(0, _rows.FindIndex(f => AvatarCycle.IsCurrent(f, cur))), rowH, content, list.height);
            }
            _scroll = ShowcaseMath.ClampScroll(_scroll, content, list.height);
            bool inside = list.Contains(ev.mousePosition);
            if (ev.type == EventType.ScrollWheel && inside)
            {
                _scroll = ShowcaseMath.ClampScroll(_scroll + ev.delta.y * rowH, content, list.height);
                ev.Use();
            }
            ShowcaseMath.Thumb(_scroll, content, list.height, out float at, out float length);
            bool bar = length > 0;
            const float barW = 6f;
            if (bar)
                DrawBar(new Rect(list.xMax - Pad - barW, list.y, barW, list.height), at, length, content);

            if (_rows.Count == 0)
                RadialView.Label(list, Loc.T("No match"), font, RadialView.Hex(t.TextDim), TextAnchor.MiddleCenter);
            string pick = null, star = null;
            GUI.BeginGroup(list);
            Vector2 mouse = ev.mousePosition;
            float rowW = list.width - 2 * Pad - (bar ? barW + Pad : 0);
            int first = Mathf.Max(0, (int)(_scroll / rowH)), last = Mathf.Min(_rows.Count - 1, (int)((_scroll + list.height) / rowH));
            for (int i = first; i <= last; i++)
            {
                string f = _rows[i];
                bool current = AvatarCycle.IsCurrent(f, cur);
                var row = new Rect(Pad, i * rowH - _scroll, rowW, rowH);
                var fill = new Rect(row.x, row.y + 1, row.width, row.height - 2);
                if (current)
                {
                    RadialView.Panel(fill, RadialView.Hex(t.PanelRow), 8f);
                    RadialView.Panel(new Rect(row.x + 6, row.y + rowH * 0.28f, 4, rowH * 0.44f), RadialView.Hex(t.Accent), 2f);
                }
                else if (inside && !_drag && row.Contains(mouse))
                    RadialView.Panel(fill, RadialView.Hex(t.PanelRow, 0.6f), 8f);
                if (f.Length > 0) // not for the game's own figure
                {
                    var spot = new Rect(row.xMax - rowH, row.y, rowH, rowH);
                    bool fav = AvatarSearch.IsFavourite(_favs, f), over = inside && !_drag && spot.Contains(mouse);
                    if (fav || (inside && !_drag && row.Contains(mouse)))
                        RadialView.Star(spot.center, rowH * (over ? 0.62f : 0.52f), fav, RadialView.Hex(fav || over ? StarColour : t.TextDim));
                    if (GUI.Button(spot, GUIContent.none, GUIStyle.none)) // before the row: gets the click first
                        star = f;
                }
                RadialView.Label(new Rect(row.x + 18, row.y, row.width - 20 - rowH, rowH), NameOf(f), font,
                    current ? RadialView.Hex(t.Accent) : Color.white, TextAnchor.MiddleLeft, current);
                if (GUI.Button(row, GUIContent.none, GUIStyle.none) && !current)
                    pick = f;
            }
            GUI.EndGroup();
            if (star != null && FavouritesCfg != null)
            {
                FavouritesCfg.Value = AvatarSearch.Toggle(FavouritesCfg.Value, star); // BepInEx saves it
                UpdateRows();
            }
            if (pick != null)
                chosen(pick);
        }

        /// <summary>Flat scrollbar: a rounded track and thumb; drag the thumb or click the track.</summary>
        private void DrawBar(Rect track, float at, float length, float content)
        {
            var t = RadialView.Theme;
            var ev = Event.current;
            var grip = new Rect(track.x - 6, track.y, track.width + 6 + Pad, track.height); // easier to hit
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (ev.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (ev.button != 0 || !grip.Contains(ev.mousePosition))
                        break;
                    float y = ev.mousePosition.y - track.y;
                    _grab = y >= at && y <= at + length ? y - at : length / 2;
                    _drag = true;
                    GUIUtility.hotControl = id;
                    _scroll = ShowcaseMath.ScrollFromThumb(y - _grab, content, track.height);
                    ev.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id)
                        break;
                    _scroll = ShowcaseMath.ScrollFromThumb(ev.mousePosition.y - track.y - _grab, content, track.height);
                    ev.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id)
                        break;
                    GUIUtility.hotControl = 0;
                    _drag = false;
                    ev.Use();
                    break;
            }
            if (_drag && !Input.GetMouseButton(0))
                _drag = false; // released outside the window
            RadialView.Panel(track, RadialView.Hex(t.PanelRow, 0.35f), 3f);
            RadialView.Panel(new Rect(track.x, track.y + at, track.width, length),
                RadialView.Hex(_drag || grip.Contains(ev.mousePosition) ? t.Accent : t.Glow, 0.9f), 3f);
        }

        private static void DrawThemes(Rect r, int font)
        {
            var now = RadialView.Theme;
            RadialView.Panel(new Rect(r.x + Pad * 2, r.y + 3, r.width - Pad * 4, 1), RadialView.Hex(now.Glow, 0.35f), 0f);
            RadialView.Label(new Rect(r.x + Pad * 2, r.y + 3, r.width * 0.4f, r.height - 3), Loc.T("Colours"), font, RadialView.Hex(now.TextDim));
            float rad = r.height * 0.24f, step = rad * 3.2f;
            float x = r.xMax - Pad * 2 - rad - (RadialTheme.All.Length - 1) * step;
            foreach (var t in RadialTheme.All)
            {
                var c = new Vector2(x, r.center.y + 1.5f);
                if (t == now)
                    RadialView.Rim(c, rad * 1.45f, Color.white);
                RadialView.Disc(c, rad, RadialView.Hex(t.Glow));
                if (GUI.Button(new Rect(c.x - step / 2, r.y, step, r.height), GUIContent.none, GUIStyle.none) && ThemeCfg != null)
                    ThemeCfg.Value = t.Name;
                x += step;
            }
        }
    }
}
