using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using ModMenue.Logic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ModMenue
{
    /// <summary>
    /// The menu, laid out like the game's own: title bar at the top, one large button per mod on the left (main menu),
    /// the settings as fields on the right (lobby), description below them, controls in the bar at the bottom.
    /// Mouse, keyboard and controller; own input without EventSystem, so nothing depends on the game.
    /// </summary>
    internal static class MenuView
    {
        // sizes at 1080 pixels screen height and menu size 1; the height adapts, the width of the content is fixed
        private const float BarTop = 92f, BarBottom = 84f, BarLine = 5f, Margin = 26f;
        private const float ContentW = 1300f, PanelW = ContentW - Style.TabW - 30f;
        private const float TabX = (Style.TabW - ContentW) / 2f, PanelX = (ContentW - PanelW) / 2f, TabStep = Style.TabH + 14f;
        private const float RowH = 60f, RowGap = 8f, ViewW = PanelW - 48f, Pad = 14f;
        private const float DescH = 100f;
        private const float ViewInsetTop = BarTop + Margin + Pad, ViewInsetBottom = BarBottom + Margin + DescH + 10f + Pad;
        private const float FadeTime = 0.12f;

        public static bool IsOpen { get; private set; }
        public static bool Capturing { get; private set; }

        private static GameObject _root;
        private static CanvasGroup _group;
        private static CanvasScaler _scaler;
        private static RectTransform _viewport, _content, _tabsRoot, _close, _hints, _scrollTrack, _scrollThumb;
        private static TextMeshProUGUI _desc, _pageTitle, _title, _closeLabel;
        private static Image _closeEdge, _closeBg;

        private static List<Page> _pages = new List<Page>();
        private static int _page;
        private static string _lastGuid;
        private static int _lastSel = -1;   // position when closing, for the next opening
        private static float _lastScroll;
        private static string _lang = "de";
        private static readonly MenuNav Nav = new MenuNav();
        private static readonly List<RowView> Rows = new List<RowView>();
        private static readonly List<TabView> Tabs = new List<TabView>();
        private static readonly Repeater VRep = new Repeater(), HRep = new Repeater();
        private static Vector3 _lastMouse;
        private static bool _releasing;
        private static bool _cursorVisible;
        private static CursorLockMode _cursorLock;
        private static Row _captureRow;
        private static float _flashUntil;
        private static string _flash;
        private static KeyCode[] _captureKeys;
        private static float _openedAt;
        private static float _height;       // of the canvas in design pixels
        private static bool _padHints;      // the hints at the bottom show the controller

        private static string T(string key) => Lang.T(key, _lang);

        // ---------- open / close ----------

        public static void Open(string guid)
        {
            Style.Ensure();
            EnsureRoot();
            // before building, texts below an inactive object measure a tenth of their size (see Toasts.Add)
            _root.SetActive(true);
            Relayout();
            _lang = Plugin.CurrentLanguage();
            _title.text = T("Title");
            _closeLabel.text = T("Close");
            BuildHints();
            _pages = Pages.Build(_lang);
            string remembered = _lastGuid;
            int index = FindPage(guid ?? _lastGuid);
            BuildTabs();
            ShowPage(index >= 0 ? index : 0);
            if (_pages.Count > 0 && _lastSel >= 0 && _pages[_page].Guid == remembered && (guid == null || guid == remembered))
                Nav.Restore(_lastSel, _lastScroll);
            if (!IsOpen)
            {
                _cursorVisible = Cursor.visible;
                _cursorLock = Cursor.lockState;
                _openedAt = Time.unscaledTime;
                _group.alpha = 0f;
            }
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            IsOpen = true;
            _releasing = false;
            _lastMouse = Input.mousePosition;
            InputBlock.Hold();
        }

        public static void Close()
        {
            if (!IsOpen)
                return;
            IsOpen = false;
            _lastSel = Nav.Selected;
            _lastScroll = Nav.Scroll;
            Capturing = false;
            _captureRow = null;
            if (_root != null)
                _root.SetActive(false);
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLock;
            _releasing = true; // give input back only when nothing is pressed any more (otherwise e.g. Esc → pause menu)
        }

        public static void Destroy()
        {
            InputBlock.Release();
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        /// <summary>Every frame from Plugin.Update.</summary>
        public static void Tick()
        {
            if (!IsOpen)
            {
                if (_releasing && !Input.anyKey && !PadInput.AnyHeld)
                {
                    InputBlock.Release();
                    _releasing = false;
                }
                return;
            }
            InputBlock.Hold();
            HandleInput();
            if (IsOpen)
                Refresh();
        }

        private static int FindPage(string guid) => guid == null ? -1 : _pages.FindIndex(p => p.Guid == guid);

        private static float ViewH => _height - ViewInsetTop - ViewInsetBottom;

        // ---------- input ----------

        private static void HandleInput()
        {
            float now = Time.unscaledTime;
            if (Capturing)
            {
                CaptureKey();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) || PadInput.B)
            {
                Close();
                return;
            }

            int pageDir = 0;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.PageUp) || (Input.GetKeyDown(KeyCode.Tab) && shift) || PadInput.LB)
                pageDir = -1;
            else if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.PageDown) || (Input.GetKeyDown(KeyCode.Tab) && !shift) || PadInput.RB)
                pageDir = 1;
            if (pageDir != 0 && _pages.Count > 0)
                ShowPage(ItemSpec.Cycle(_page, pageDir, _pages.Count));

            int v = Input.GetKey(KeyCode.UpArrow) ? 1 : Input.GetKey(KeyCode.DownArrow) ? -1 : PadInput.Vertical;
            int vs = VRep.Step(v, now);
            if (vs != 0)
                Nav.Move(-vs);

            int h = Input.GetKey(KeyCode.RightArrow) ? 1 : Input.GetKey(KeyCode.LeftArrow) ? -1 : PadInput.Horizontal;
            int hs = HRep.Step(h, now);
            if (hs != 0)
                Adjust(SelectedRow(), hs);

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space) || PadInput.A)
                Activate(SelectedRow());

            HandleMouse();
        }

        private static void HandleMouse()
        {
            Vector3 mp = Input.mousePosition;
            bool moved = (mp - _lastMouse).sqrMagnitude > 4f;
            _lastMouse = mp;
            ShowHintsFor(PadInput.AnyHeld || PadInput.Vertical != 0 || PadInput.Horizontal != 0, moved || Input.anyKeyDown);

            if (Toasts.Covers(mp))
                return;

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                Nav.ScrollBy(-wheel * 1.5f);

            bool click = Input.GetMouseButtonDown(0);
            if (click && Hit(_close, mp))
            {
                Close();
                return;
            }
            if (!moved && !click)
                return;

            for (int i = 0; i < Tabs.Count; i++)
                if (Hit(Tabs[i].Rect, mp))
                {
                    if (click && i != _page)
                        ShowPage(i);
                    return;
                }

            if (!Hit(_viewport, mp))
                return;
            for (int i = 0; i < Rows.Count; i++)
            {
                RowView rv = Rows[i];
                if (!rv.Row.Selectable || !Hit(rv.Rect, mp))
                    continue;
                Nav.Select(i);
                if (!click)
                    return;
                if (rv.Left != null && Hit(rv.Left.rectTransform, mp, 12f))
                    Adjust(rv.Row, -1);
                else if (rv.Right != null && Hit(rv.Right.rectTransform, mp, 12f))
                    Adjust(rv.Row, 1);
                else
                    Activate(rv.Row);
                return;
            }
        }

        private static bool Hit(RectTransform rt, Vector2 screen, float grow = 0f) => Ui.Hit(rt, screen, grow);

        private static Row SelectedRow() => Nav.Selected >= 0 && Nav.Selected < Rows.Count ? Rows[Nav.Selected].Row : null;

        private static void Activate(Row row)
        {
            if (row == null || !row.Selectable)
                return;
            string blocked = row.BlockedReason();
            if (blocked != null)
            {
                Flash(blocked);
                return;
            }
            if (row.Kind == RowKind.Key)
            {
                Capturing = true;
                _captureRow = row;
                return;
            }
            Run(row.Activate);
            if (row.Entry != null && row.Entry == Plugin.Language)
                Reopen();
        }

        private static void Adjust(Row row, int dir)
        {
            if (row == null || row.Adjust == null)
                return;
            string blocked = row.BlockedReason();
            if (blocked != null)
            {
                Flash(blocked);
                return;
            }
            Run(() => row.Adjust(dir));
            if (row.Entry != null && row.Entry == Plugin.Language)
                Reopen();
        }

        /// <summary>After switching the language, rebuild everything and keep the selection.</summary>
        private static void Reopen()
        {
            _lastSel = Nav.Selected;
            _lastScroll = Nav.Scroll;
            Open(null);
        }

        private static void Run(Action action)
        {
            if (action == null)
                return;
            try
            {
                action();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Menu action: " + e);
                Flash(string.Format(T("Error"), (e.InnerException ?? e).Message));
            }
        }

        private static void Flash(string text)
        {
            _flash = text;
            _flashUntil = Time.unscaledTime + 2.5f;
        }

        private static void CaptureKey()
        {
            if (_captureRow?.Entry == null)
            {
                Capturing = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) || PadInput.B)
            {
                Capturing = false;
                return;
            }
            KeyboardShortcut? result = null;
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
                result = KeyboardShortcut.Empty;
            else
            {
                if (_captureKeys == null)
                    _captureKeys = ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
                        .Where(k => k != KeyCode.None && k < KeyCode.Mouse0 && !IsModifier(k)).Distinct().ToArray();
                foreach (KeyCode k in _captureKeys)
                    if (Input.GetKeyDown(k))
                    {
                        KeyCode[] mods = new[] { KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt }
                            .Where(Input.GetKey).ToArray();
                        result = new KeyboardShortcut(k, mods);
                        break;
                    }
            }
            if (!result.HasValue)
                return;
            // Do not accept keys that are already used (otherwise e.g. a mod could block the menu key)
            List<string> used = KeyConflicts.UsedBy(result.Value.ToString(), Pages.AllKeys(_pages), _captureRow.Id);
            if (used.Count > 0)
            {
                Flash(string.Format(T("Taken"), string.Join(", ", used)));
                return; // keep waiting for a key
            }
            _captureRow.Entry.BoxedValue = result.Value;
            Capturing = false;
            Pages.RefreshConflicts(_pages);
        }

        private static bool IsModifier(KeyCode k) =>
            k == KeyCode.LeftControl || k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift
            || k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr || k == KeyCode.LeftCommand
            || k == KeyCode.RightCommand || k == KeyCode.LeftWindows || k == KeyCode.RightWindows;

        // ---------- refresh the display ----------

        /// <summary>Fit the canvas to menu size and screen; true if the visible height has changed.</summary>
        private static bool Relayout()
        {
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            // at least as wide as the content, also with a large menu on a narrow screen
            float height = Mathf.Max(1080f / Mathf.Max(0.1f, Plugin.Scale.Value), (ContentW + 40f) / aspect);
            if (Mathf.Abs(height - _height) < 0.5f)
                return false;
            _height = height;
            _scaler.referenceResolution = new Vector2(height * 16f / 9f, height);
            return true;
        }

        private static void Refresh()
        {
            float t = Time.unscaledTime;
            _group.alpha = Mathf.Clamp01((t - _openedAt) / FadeTime);
            if (Relayout()) // menu size or resolution changed: visible right away
            {
                int sel0 = Nav.Selected;
                float scroll0 = Nav.Scroll;
                SetNavRows();
                Nav.Restore(sel0, scroll0);
                LayoutTabs();
            }
            _content.anchoredPosition = new Vector2(0f, Nav.Scroll);
            Page page = _pages.Count > 0 ? _pages[_page] : null;
            Color accent = page?.Color ?? Color.white;

            float viewH = ViewH;
            for (int i = 0; i < Rows.Count; i++)
            {
                RowView rv = Rows[i];
                float top = i * RowH - Nav.Scroll;
                bool visible = top + RowH > -10f && top < viewH + 10f;
                if (rv.Rect.gameObject.activeSelf != visible)
                    rv.Rect.gameObject.SetActive(visible);
                if (visible)
                    rv.Update(i == Nav.Selected, accent, t, Capturing && rv.Row == _captureRow);
            }

            // scroll bar
            float max = Nav.MaxScroll;
            _scrollTrack.gameObject.SetActive(max > 0.5f);
            if (max > 0.5f)
            {
                float thumb = Mathf.Max(60f, viewH * viewH / (viewH + max));
                _scrollThumb.sizeDelta = new Vector2(6f, thumb);
                _scrollThumb.anchoredPosition = new Vector2(0f, -(viewH - thumb) * (Nav.Scroll / max));
            }

            for (int i = 0; i < Tabs.Count; i++)
                Tabs[i].Update(i == _page, Hit(Tabs[i].Rect, Input.mousePosition));

            bool closeHover = Hit(_close, Input.mousePosition);
            _closeBg.color = closeHover ? Style.Off : Style.Field;
            _closeEdge.color = closeHover ? Color.white : Style.Off;
            _closeLabel.color = closeHover ? Color.white : Style.Off;

            _desc.text = Describe(SelectedRow());
        }

        private static string Tint(Color c, string text) => $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{text}</color>";

        private static string Describe(Row row)
        {
            var parts = new List<string>();
            if (_flash != null && Time.unscaledTime < _flashUntil)
                parts.Add(Tint(Style.Warn, _flash));
            if (row == null)
                return parts.Count > 0 ? parts[0] : "";
            if (Capturing && row == _captureRow)
                return string.Join("\n", parts.Concat(new[] { Tint(Style.On, T("Capture")) }));
            string blocked = row.BlockedReason();
            if (blocked != null && parts.Count == 0)
                parts.Add(Tint(Style.Warn, string.Format(T("Blocked"), blocked)));
            if (row.Conflicts != null && row.Conflicts.Count > 0)
                parts.Add(Tint(Style.Off, string.Format(T("Conflict"), string.Join(", ", row.Conflicts))));
            if (!string.IsNullOrEmpty(row.Detail))
                parts.Add(row.Detail.Trim());
            if (row.Kind == RowKind.Key)
                parts.Add(Tint(Style.TextDim, T("KeyHelp")));
            return string.Join("\n", parts);
        }

        // ---------- building ----------

        private static void ShowPage(int index)
        {
            _page = Mathf.Clamp(index, 0, Math.Max(0, _pages.Count - 1));
            Capturing = false;
            foreach (RowView rv in Rows)
                UnityEngine.Object.Destroy(rv.Rect.gameObject);
            Rows.Clear();
            if (_pages.Count == 0)
            {
                SetNavRows();
                _pageTitle.text = T("NoMods");
                return;
            }
            Page page = _pages[_page];
            _lastGuid = page.Guid;
            _pageTitle.text = page.Title + "  " + Tint(Style.TextDim, "<size=70%>" + page.Version + "</size>");
            for (int i = 0; i < page.Rows.Count; i++)
                Rows.Add(RowView.Create(page.Rows[i], _content, i));
            SetNavRows();
        }

        private static void SetNavRows() => Nav.SetRows(Rows.Select(r => r.Row.Selectable).ToList(), RowH, ViewH);

        private static void BuildTabs()
        {
            foreach (TabView tv in Tabs)
                UnityEngine.Object.Destroy(tv.Rect.gameObject);
            Tabs.Clear();
            foreach (Page page in _pages)
                Tabs.Add(new TabView(page, _tabsRoot));
            LayoutTabs();
        }

        /// <summary>One below the other; with many mods the buttons shrink so that all stay visible.</summary>
        private static void LayoutTabs()
        {
            float room = _height - BarTop - BarBottom - 2f * Margin;
            float s = Mathf.Min(1f, room / Mathf.Max(1f, Tabs.Count * TabStep - (TabStep - Style.TabH)));
            for (int i = 0; i < Tabs.Count; i++)
            {
                Tabs[i].Rect.localScale = new Vector3(s, s, 1f);
                Tabs[i].Rect.anchoredPosition = new Vector2(0f, -i * TabStep * s);
            }
        }

        private static void ShowHintsFor(bool pad, bool keyboardOrMouse)
        {
            bool now = pad || (_padHints && !keyboardOrMouse);
            if (now == _padHints)
                return;
            _padHints = now;
            BuildHints();
        }

        /// <summary>Controls in the bottom bar, from the right: key in a small frame, what it does beside it.</summary>
        private static void BuildHints()
        {
            for (int i = _hints.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_hints.GetChild(i).gameObject);
            var hints = _padHints
                ? new[] { ("A", "HintRun"), ("LB / RB", "HintPage"), (T("DPad"), "HintSelect") }
                : new[] { ("Enter", "HintRun"), ("Q / E", "HintPage"), (T("Arrows"), "HintSelect") };
            float x = 0f;
            foreach ((string key, string what) in hints)
            {
                TextMeshProUGUI text = Ui.Text("Hint", _hints, T(what), 25f, Style.Text, TextAlignmentOptions.Right, true);
                float w = text.GetPreferredValues(text.text, 600f, 0f).x + 4f;
                RightAligned(text.rectTransform, x, w, 40f);
                x -= w + 12f;
                RectTransform cap = Ui.Rect("Key", _hints, Vector2.zero, Vector2.zero);
                TextMeshProUGUI label = Ui.Text("Label", cap, key, 22f, Style.Text, TextAlignmentOptions.Center, false);
                w = Mathf.Max(40f, label.GetPreferredValues(key, 600f, 0f).x + 24f);
                RightAligned(cap, x, w, 40f);
                Ui.Stretch(label.rectTransform);
                Ui.Stretch(Ui.Img("Edge", cap, Style.Thin, Style.LineDim).rectTransform);
                x -= w + 34f;
            }
        }

        private static void RightAligned(RectTransform rt, float x, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            _height = 0f;
            _root = new GameObject("ModMenue.Menu");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            _scaler = _root.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 1f;
            _group = _root.AddComponent<CanvasGroup>();
            Transform root = _root.transform;

            // darkened game with the triangle pattern of the pause menu
            Ui.Stretch(Ui.Fill("Dim", root, null, new Color(0.03f, 0.028f, 0.025f, 0.80f)).rectTransform);
            Image pattern = Ui.Fill("Pattern", root, Style.Triangles, new Color(1f, 1f, 1f, 0.035f));
            pattern.type = Image.Type.Tiled;
            Ui.Stretch(pattern.rectTransform);

            // title bar
            RectTransform top = Bar("Top", root, 1f, BarTop);
            RectTransform titles = Ui.Rect("Titles", top, Vector2.zero, new Vector2(ContentW, BarTop));
            // Both titles stand on one line. The "Midline" alignments of TextMeshPro centre the visible letters, so the height
            // would change with every text (g, y, p); the others use the font's own line and stay in place.
            const float baseline = -17f;
            _title = Ui.Text("Title", titles, "", 50f, Style.Text, TextAlignmentOptions.BaselineLeft, true);
            Ui.Stretch(_title.rectTransform);
            _title.rectTransform.anchoredPosition = new Vector2(0f, baseline);
            Image divider = Ui.Fill("Divider", titles, null, Style.Line);
            divider.rectTransform.anchoredPosition = new Vector2(PanelX - PanelW / 2f - 15f, 0f);
            divider.rectTransform.sizeDelta = new Vector2(3f, 50f);
            _pageTitle = Ui.Text("Page", titles, "", 40f, Style.Text, TextAlignmentOptions.BaselineLeft, true);
            _pageTitle.rectTransform.anchoredPosition = new Vector2(PanelX + 5f, baseline);
            _pageTitle.rectTransform.sizeDelta = new Vector2(PanelW - 10f, BarTop);
            _pageTitle.overflowMode = TextOverflowModes.Ellipsis;

            // bottom bar: close on the left like "Leave" in the lobby, controls on the right
            RectTransform bottom = Bar("Bottom", root, 0f, BarBottom);
            RectTransform controls = Ui.Rect("Controls", bottom, Vector2.zero, new Vector2(ContentW, BarBottom));
            _close = Ui.Rect("Close", controls, new Vector2(-ContentW / 2f + 120f, 0f), new Vector2(240f, 54f));
            _closeBg = Ui.Fill("Bg", _close, null, Style.Field);
            Ui.Stretch(_closeBg.rectTransform);
            _closeEdge = Ui.Img("Edge", _close, Style.Thin, Style.Off);
            Ui.Stretch(_closeEdge.rectTransform);
            _closeLabel = Ui.Text("Label", _close, "", 32f, Style.Off, TextAlignmentOptions.Center, true);
            Ui.Stretch(_closeLabel.rectTransform);
            _hints = Ui.Rect("Hints", controls, Vector2.zero, new Vector2(ContentW, BarBottom));

            // mods on the left
            _tabsRoot = Ui.Column("Tabs", root, TabX, Style.TabW, BarTop + Margin, BarBottom + Margin);

            // settings on the right
            RectTransform panel = Ui.Column("Panel", root, PanelX, PanelW, BarTop + Margin, BarBottom + Margin + DescH + 10f);
            Ui.Stretch(Ui.Fill("Bg", panel, null, Style.Panel).rectTransform);
            _viewport = Ui.Column("View", root, PanelX - 4f, ViewW + 8f, ViewInsetTop, ViewInsetBottom);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _content = Ui.Rect("Content", _viewport, Vector2.zero, new Vector2(ViewW, 0f));
            _content.anchorMin = _content.anchorMax = _content.pivot = new Vector2(0.5f, 1f);

            _scrollTrack = Ui.Column("Scroll", root, PanelX + PanelW / 2f - 13f, 6f, ViewInsetTop, ViewInsetBottom);
            Ui.Stretch(Ui.Fill("Track", _scrollTrack, null, new Color(1f, 1f, 1f, 0.12f)).rectTransform);
            _scrollThumb = Ui.Fill("Thumb", _scrollTrack, null, Style.TextDim).rectTransform;
            _scrollThumb.anchorMin = _scrollThumb.anchorMax = _scrollThumb.pivot = new Vector2(0.5f, 1f);

            // description
            RectTransform desc = Ui.Rect("Desc", root, Vector2.zero, new Vector2(PanelW, DescH));
            desc.anchorMin = desc.anchorMax = new Vector2(0.5f, 0f);
            desc.anchoredPosition = new Vector2(PanelX, BarBottom + Margin + DescH / 2f);
            Ui.Stretch(Ui.Fill("Bg", desc, null, Style.Panel).rectTransform);
            Ui.Stretch(Ui.Img("Edge", desc, Style.Thin, Style.LineDim).rectTransform);
            _desc = Ui.Text("Text", desc, "", 24f, Style.Text, TextAlignmentOptions.Left, false);
            Ui.Stretch(_desc.rectTransform, 20f, 8f);
            _desc.enableAutoSizing = true; // long texts a bit smaller instead of cut off
            _desc.fontSizeMin = 17f;
            _desc.fontSizeMax = 24f;
            _desc.enableWordWrapping = true;
            _desc.overflowMode = TextOverflowModes.Ellipsis;

            _root.SetActive(false);
        }

        /// <summary>Dark bar over the whole width with a white line towards the middle; side 1 = top, 0 = bottom.</summary>
        private static RectTransform Bar(string name, Transform root, float side, float height)
        {
            RectTransform bar = Ui.Rect(name, root, Vector2.zero, new Vector2(0f, height));
            bar.anchorMin = new Vector2(0f, side);
            bar.anchorMax = new Vector2(1f, side);
            bar.pivot = new Vector2(0.5f, side);
            Ui.Stretch(Ui.Fill("Bg", bar, null, Style.Bar).rectTransform);
            RectTransform line = Ui.Fill("Line", bar, null, Style.Line).rectTransform;
            line.anchorMin = new Vector2(0f, 1f - side);
            line.anchorMax = new Vector2(1f, 1f - side);
            line.pivot = new Vector2(0.5f, 1f - side);
            line.anchoredPosition = Vector2.zero;
            line.sizeDelta = new Vector2(0f, BarLine);
            return bar;
        }

        // ---------- mods on the left ----------

        /// <summary>Button like in the main menu: icon tile in the mod's colour, name beside it.</summary>
        private sealed class TabView
        {
            public readonly RectTransform Rect;
            private readonly RectTransform _body;
            private readonly Image _plate, _tile, _frame, _icon;
            private readonly TextMeshProUGUI _label;
            private readonly Color _color;
            private float _out;

            public TabView(Page page, RectTransform parent)
            {
                _color = page.Color;
                const float w = Style.TabW, h = Style.TabH, tile = Style.TabTile;
                Rect = Ui.Rect("Tab " + page.Title, parent, Vector2.zero, new Vector2(w, h));
                Rect.anchorMin = Rect.anchorMax = Rect.pivot = new Vector2(0.5f, 1f);
                _body = Ui.Rect("Body", Rect, Vector2.zero, new Vector2(w, h));
                _plate = Ui.Fill("Plate", _body, Style.TabPlate, Style.Bar);
                Ui.Stretch(_plate.rectTransform);
                _tile = Ui.Fill("Tile", _body, Style.Facets, _color);
                _tile.rectTransform.anchoredPosition = new Vector2(-w / 2f + 3f + (tile - 1f) / 2f, 0f);
                _tile.rectTransform.sizeDelta = new Vector2(tile - 1f, h - 6f);
                _frame = Ui.Fill("Frame", _body, Style.TabFrame, Style.Line);
                Ui.Stretch(_frame.rectTransform);
                _icon = Ui.Img("Icon", _body, Style.Icon(page.Icon), Color.white);
                _icon.rectTransform.anchoredPosition = new Vector2(-w / 2f + tile / 2f + 3f, 0f);
                _icon.rectTransform.sizeDelta = new Vector2(50f, 50f);
                _label = Ui.Text("Label", _body, page.Title, 36f, Style.Text, TextAlignmentOptions.Left, true);
                _label.rectTransform.anchoredPosition = new Vector2(tile / 2f + 4f, 0f);
                _label.rectTransform.sizeDelta = new Vector2(w - tile - 46f, h);
                _label.enableAutoSizing = true;
                _label.fontSizeMin = 20f;
                _label.fontSizeMax = 36f;
                _label.overflowMode = TextOverflowModes.Ellipsis;
            }

            public void Update(bool selected, bool hover)
            {
                bool light = selected || hover;
                _tile.color = light ? _color : Style.Darker(_color, 0.6f);
                _frame.color = selected ? Style.Line : hover ? Style.TextDim : Style.LineDim;
                _plate.color = selected ? Style.FieldSelected : Style.Bar;
                _icon.color = light ? Color.white : Style.TextDim;
                _label.color = light ? Style.Text : Style.TextDim;
                _out = Mathf.Lerp(_out, selected ? 14f : 0f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
                _body.anchoredPosition = new Vector2(_out, 0f);
            }
        }

        // ---------- rows ----------

        /// <summary>Row like in the lobby: a field with the name, beside it a field with the value and arrows. Actions span both.</summary>
        private sealed class RowView
        {
            public Row Row;
            public RectTransform Rect;
            public Image Left, Right;
            private Field _name, _field;
            private Image _bar, _icon;
            private TextMeshProUGUI _label, _value;

            private const float H = RowH - RowGap;
            private const float ValueW = 330f, NameW = ViewW - ValueW - RowGap;

            public static RowView Create(Row row, RectTransform parent, int index)
            {
                var rv = new RowView { Row = row };
                rv.Rect = Ui.Rect("Row " + index, parent, new Vector2(0f, -index * RowH - H / 2f), new Vector2(ViewW, H));
                rv.Rect.anchorMin = rv.Rect.anchorMax = new Vector2(0.5f, 1f);
                switch (row.Kind)
                {
                    case RowKind.Header:
                        rv._label = Ui.Text("Label", rv.Rect, "", 28f, Style.Text, TextAlignmentOptions.BottomLeft, true);
                        Ui.Stretch(rv._label.rectTransform, 2f, 8f);
                        rv._bar = Ui.Fill("Line", rv.Rect, null, Style.Line);
                        rv._bar.rectTransform.anchoredPosition = new Vector2(0f, -H / 2f + 5f);
                        rv._bar.rectTransform.sizeDelta = new Vector2(ViewW, 3f);
                        return rv;
                    case RowKind.Info:
                        rv._label = Ui.Text("Label", rv.Rect, "", 23f, Style.TextDim, TextAlignmentOptions.Left, false);
                        Ui.Stretch(rv._label.rectTransform, 2f, 0f);
                        rv._label.enableWordWrapping = true;
                        rv._label.enableAutoSizing = true;
                        rv._label.fontSizeMin = 16f;
                        rv._label.fontSizeMax = 23f;
                        rv._label.overflowMode = TextOverflowModes.Ellipsis;
                        return rv;
                    case RowKind.Button:
                        rv.BuildButton();
                        return rv;
                }

                rv._name = new Field(rv.Rect, -ViewW / 2f + NameW / 2f, NameW);
                rv._label = Ui.Text("Label", rv._name.Rect, "", 27f, Style.Text, TextAlignmentOptions.Left, true);
                Shrink(rv._label, 16f, 18f, 27f);
                rv._field = new Field(rv.Rect, ViewW / 2f - ValueW / 2f, ValueW);
                rv._value = Ui.Text("Value", rv._field.Rect, "", 27f, Style.Text, TextAlignmentOptions.Center, true);
                switch (row.Kind)
                {
                    case RowKind.Toggle:
                        Shrink(rv._value, 16f, 18f, 27f);
                        rv._icon = Ui.Img("Mark", rv._field.Rect, Style.Icon(IconKind.Check), Style.On);
                        rv._icon.rectTransform.anchoredPosition = new Vector2(-ValueW / 2f + 31f, 0f);
                        rv._icon.rectTransform.sizeDelta = new Vector2(30f, 30f);
                        break;
                    case RowKind.Number:
                    case RowKind.Choice:
                        Shrink(rv._value, 52f, 16f, 27f);
                        rv.Left = ArrowOf(rv._field.Rect, -1f);
                        rv.Right = ArrowOf(rv._field.Rect, 1f);
                        if (row.Kind == RowKind.Number)
                        {
                            rv._bar = Ui.Fill("Bar", rv._field.Rect, null, Color.white);
                            RectTransform b = rv._bar.rectTransform;
                            b.anchorMin = b.anchorMax = b.pivot = Vector2.zero;
                            b.anchoredPosition = new Vector2(4f, 4f);
                        }
                        break;
                    case RowKind.Key:
                        Shrink(rv._value, 16f, 16f, 27f);
                        break;
                }
                return rv;
            }

            /// <summary>Like "Load Save" in the lobby: icon on the left, text in the middle, key on the right.</summary>
            private void BuildButton()
            {
                _name = new Field(Rect, 0f, ViewW);
                _icon = Ui.Img("Go", _name.Rect, Style.Icon(IconKind.Play), Color.white);
                _icon.rectTransform.anchoredPosition = new Vector2(-ViewW / 2f + 32f, 0f);
                _icon.rectTransform.sizeDelta = new Vector2(30f, 30f);
                _label = Ui.Text("Label", _name.Rect, "", 29f, Style.Text, TextAlignmentOptions.Center, true);
                Shrink(_label, 130f, 18f, 29f);
                if (string.IsNullOrEmpty(Row.KeyHint))
                    return;
                RectTransform cap = Ui.Rect("Key", _name.Rect, new Vector2(ViewW / 2f - 62f, 0f), new Vector2(100f, 34f));
                Ui.Stretch(Ui.Img("Edge", cap, Style.Thin, Style.LineDim).rectTransform);
                _value = Ui.Text("Label", cap, Row.KeyHint, 21f, Style.TextDim, TextAlignmentOptions.Center, false);
                Shrink(_value, 6f, 13f, 21f);
            }

            private static void Shrink(TextMeshProUGUI t, float inset, float min, float max)
            {
                Ui.Stretch(t.rectTransform, inset, 0f);
                t.enableAutoSizing = true;
                t.fontSizeMin = min;
                t.fontSizeMax = max;
                t.overflowMode = TextOverflowModes.Ellipsis;
            }

            private static Image ArrowOf(RectTransform parent, float side)
            {
                Image img = Ui.Img("Arrow", parent, Style.Arrow, Color.white);
                img.rectTransform.anchoredPosition = new Vector2(side * (ValueW / 2f - 28f), 0f);
                img.rectTransform.sizeDelta = new Vector2(38f, 38f);
                if (side < 0f)
                    img.rectTransform.localEulerAngles = new Vector3(0f, 0f, 180f);
                return img;
            }

            public void Update(bool selected, Color accent, float t, bool capturing)
            {
                _label.text = Row.SafeLabel();
                if (Row.Kind == RowKind.Header || Row.Kind == RowKind.Info)
                    return;

                bool blocked = Row.BlockedReason() != null;
                _name.Show(selected, blocked);
                _label.color = blocked ? Style.TextBlocked : Style.Text;
                if (Row.Kind == RowKind.Button)
                {
                    _icon.color = blocked ? Style.TextBlocked : selected ? Color.white : Style.TextDim;
                    return;
                }

                _field.Show(selected, blocked);
                Color text = blocked ? Style.TextBlocked : Style.Text;
                Color arrow = blocked ? Style.TextBlocked : selected ? Color.white : Style.TextDim;
                if (Left != null) Left.color = arrow;
                if (Right != null) Right.color = arrow;
                switch (Row.Kind)
                {
                    case RowKind.Toggle:
                        bool on = SafeBool(Row.On);
                        _value.text = Lang.T(on ? "On" : "Off", Pages.CurrentLang);
                        text = blocked ? text : on ? Style.On : Style.TextDim;
                        _icon.sprite = Style.Icon(on ? IconKind.Check : IconKind.Close);
                        _icon.color = text;
                        break;
                    case RowKind.Number:
                    case RowKind.Choice:
                        _value.text = SafeText(Row.Value);
                        if (_bar != null)
                        {
                            float f = SafeFraction(Row.Fraction) ?? 0f;
                            _bar.rectTransform.sizeDelta = new Vector2((ValueW - 8f) * f, 5f);
                            _bar.color = blocked ? Style.TextBlocked : Color.Lerp(accent, Color.white, 0.25f);
                        }
                        break;
                    case RowKind.Key:
                        _value.text = capturing ? Lang.T("CapturePill", Pages.CurrentLang) : SafeText(Row.Value);
                        if (capturing)
                            _field.Edge(Color.Lerp(Style.On, Color.white, 0.5f + 0.5f * Mathf.Sin(t * 8f)));
                        else if (Row.Conflicts != null && Row.Conflicts.Count > 0)
                        {
                            _field.Edge(Style.Off);
                            text = Style.Off;
                        }
                        break;
                }
                _value.color = text;
            }

            private static bool SafeBool(Func<bool> f)
            {
                try { return f != null && f(); } catch (Exception) { return false; }
            }

            private static string SafeText(Func<string> f)
            {
                try { return f?.Invoke() ?? ""; } catch (Exception e) { return "! " + e.Message; }
            }

            private static float? SafeFraction(Func<float?> f)
            {
                try { return f?.Invoke(); } catch (Exception) { return null; }
            }
        }

        /// <summary>Dark field with a grey border; selected: lighter with the thick white border of the pause menu.</summary>
        private sealed class Field
        {
            public readonly RectTransform Rect;
            private readonly Image _bg, _edge;

            public Field(RectTransform parent, float x, float w)
            {
                Rect = Ui.Rect("Field", parent, new Vector2(x, 0f), new Vector2(w, RowH - RowGap));
                _bg = Ui.Fill("Bg", Rect, null, Style.Field);
                Ui.Stretch(_bg.rectTransform);
                _edge = Ui.Img("Edge", Rect, Style.Thin, Style.LineDim);
                Ui.Stretch(_edge.rectTransform);
            }

            public void Show(bool selected, bool blocked)
            {
                _bg.color = selected ? Style.FieldSelected : Style.Field;
                _edge.sprite = selected ? Style.Thick : Style.Thin;
                _edge.color = selected ? (blocked ? Style.TextDim : Style.Line) : blocked ? Style.Darker(Style.LineDim, 0.6f) : Style.LineDim;
            }

            public void Edge(Color color) => _edge.color = color;
        }
    }

    /// <summary>Small helpers for uGUI.</summary>
    internal static class Ui
    {
private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Is the point on the screen inside the element? (Overlay canvas: world corners are screen pixels.)</summary>
        public static bool Hit(RectTransform rt, Vector2 screen, float grow = 0f)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy)
                return false;
            rt.GetWorldCorners(Corners);
            float g = grow * rt.lossyScale.x;
            // min/max instead of corner 0/2: rotated elements (left arrow, 180°) have their corners swapped
            float x0 = Mathf.Min(Corners[0].x, Corners[2].x), x1 = Mathf.Max(Corners[0].x, Corners[2].x);
            float y0 = Mathf.Min(Corners[0].y, Corners[2].y), y1 = Mathf.Max(Corners[0].y, Corners[2].y);
            return screen.x >= x0 - g && screen.x <= x1 + g && screen.y >= y0 - g && screen.y <= y1 + g;
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Stretch to the size of the parent; positive values move inwards, negative outwards.</summary>
        public static void Stretch(RectTransform rt, float insetX = 0f, float insetY = float.NaN)
        {
            if (float.IsNaN(insetY))
                insetY = insetX;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(insetX, insetY);
            rt.offsetMax = new Vector2(-insetX, -insetY);
        }

        public static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            RectTransform rt = Rect(name, parent, Vector2.zero, new Vector2(100f, 100f));
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = sprite != null && sprite.border == Vector4.zero;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Area that fills its rectangle: plain colour without a sprite, otherwise the graphic without slicing.</summary>
        public static Image Fill(string name, Transform parent, Sprite sprite, Color color)
        {
            Image img = Img(name, parent, sprite, color);
            img.type = Image.Type.Simple;
            img.preserveAspect = false;
            return img;
        }

        /// <summary>Fixed width at x from the middle, full height minus the insets.</summary>
        public static RectTransform Column(string name, Transform parent, float x, float w, float top, float bottom)
        {
            RectTransform rt = Rect(name, parent, Vector2.zero, Vector2.zero);
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(x - w / 2f, bottom);
            rt.offsetMax = new Vector2(x + w / 2f, -top);
            return rt;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string text, float size, Color color,
            TextAlignmentOptions align, bool shadowed)
        {
            RectTransform rt = Rect(name, parent, Vector2.zero, new Vector2(200f, 50f));
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (Style.Font != null)
                tmp.font = Style.Font;
            if (shadowed && Style.Shadowed != null)
                tmp.fontSharedMaterial = Style.Shadowed;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = true;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
