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
    /// The menu: one page per mod on the left (with icon), the rows on the right, the description of the selection at the bottom.
    /// Mouse, keyboard and controller; own input without EventSystem, so nothing depends on the game.
    /// </summary>
    internal static class MenuView
    {
        // sizes at 1920×1080
        private const float WinW = 1160f, WinH = 760f;
        private const float RowH = 56f, RowGap = 6f;
        private const float ViewX = 140f, ViewW = 820f, ViewTop = 280f, ViewBottom = -232f;
        private const float TabX = -418f, TabW = 250f, TabH = 56f, TabStep = 66f, TabTop = 262f;
        private const float DescH = 78f, DescY = -WinH / 2f + 92f;

        public static bool IsOpen { get; private set; }
        public static bool Capturing { get; private set; }

        private static GameObject _root;
        private static RectTransform _window, _viewport, _content, _tabsRoot, _marker, _close, _scrollTrack, _scrollThumb;
        private static TextMeshProUGUI _desc, _footer, _pageTitle, _title, _tabHint;
        private static Image _pageTitleBg, _pageIcon, _closeBg;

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

        private static string T(string key) => Lang.T(key, _lang);

        // ---------- open / close ----------

        public static void Open(string guid)
        {
            Style.Ensure();
            EnsureRoot();
            _lang = Plugin.CurrentLanguage();
            _title.text = T("Title");
            _footer.text = T("Footer");
            _tabHint.text = T("PageHint");
            _pages = Pages.Build(_lang);
            string remembered = _lastGuid;
            int index = FindPage(guid ?? _lastGuid);
            BuildTabs();
            ShowPage(index >= 0 ? index : 0);
            if (_pages.Count > 0 && _lastSel >= 0 && _pages[_page].Guid == remembered && (guid == null || guid == remembered))
                Nav.Restore(_lastSel, _lastScroll);
            _window.localScale = Vector3.one * Plugin.Scale.Value;
            _root.SetActive(true);
            if (!IsOpen)
            {
                _cursorVisible = Cursor.visible;
                _cursorLock = Cursor.lockState;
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

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                Nav.ScrollBy(-wheel * 1.5f);

            bool click = Input.GetMouseButtonDown(0);
            if (click && Hit(_close, mp, 6f))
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

        private static readonly Vector3[] Corners = new Vector3[4];

        private static bool Hit(RectTransform rt, Vector2 screen, float grow = 0f)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy)
                return false;
            rt.GetWorldCorners(Corners);
            float g = grow * _root.transform.lossyScale.x;
            // min/max instead of corner 0/2: rotated elements (left arrow, 180°) have their corners swapped
            float x0 = Mathf.Min(Corners[0].x, Corners[2].x), x1 = Mathf.Max(Corners[0].x, Corners[2].x);
            float y0 = Mathf.Min(Corners[0].y, Corners[2].y), y1 = Mathf.Max(Corners[0].y, Corners[2].y);
            return screen.x >= x0 - g && screen.x <= x1 + g && screen.y >= y0 - g && screen.y <= y1 + g;
        }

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
            if (row.Kind == RowKind.Text)
            {
                Flash(T("FileOnly"));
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

        private static void Refresh()
        {
            float t = Time.unscaledTime;
            _window.localScale = Vector3.one * Plugin.Scale.Value; // size visible right away, not only at the next opening
            _content.anchoredPosition = new Vector2(0f, Nav.Scroll);
            Page page = _pages.Count > 0 ? _pages[_page] : null;
            Color accent = page?.Color ?? Style.PageColors[0];

            float viewH = ViewTop - ViewBottom;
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

            // selection marker left of the row
            Row sel = SelectedRow();
            _marker.gameObject.SetActive(sel != null);
            if (sel != null)
                _marker.anchoredPosition = new Vector2(-ViewW / 2f - 8f + Mathf.Sin(t * 7f) * 5f, -Nav.Selected * RowH - (RowH - RowGap) / 2f);

            // scroll bar
            float max = Nav.MaxScroll;
            _scrollTrack.gameObject.SetActive(max > 0.5f);
            if (max > 0.5f)
            {
                float total = viewH + max;
                float thumb = Mathf.Max(60f, viewH * viewH / total);
                float y = -(viewH - thumb) * (Nav.Scroll / max);
                _scrollThumb.sizeDelta = new Vector2(14f, thumb);
                _scrollThumb.anchoredPosition = new Vector2(0f, y);
                _scrollThumb.GetComponent<Image>().color = accent;
            }

            for (int i = 0; i < Tabs.Count; i++)
                Tabs[i].Update(i == _page, t);

            bool closeHover = Hit(_close, Input.mousePosition, 6f);
            _close.localScale = Vector3.one * (closeHover ? 1.12f : 1f);
            _closeBg.color = closeHover ? Color.Lerp(Style.Off, Color.white, 0.15f) : Style.Off;

            _desc.text = Describe(sel);
        }

        private static string Describe(Row row)
        {
            var parts = new List<string>();
            if (_flash != null && Time.unscaledTime < _flashUntil)
                parts.Add($"<color=#ff8a1f>{_flash}</color>");
            if (row == null)
                return parts.Count > 0 ? parts[0] : "";
            if (Capturing && row == _captureRow)
                return string.Join("\n", parts.Concat(new[] { "<color=#ffd23f>" + T("Capture") + "</color>" }));
            string blocked = row.BlockedReason();
            if (blocked != null)
                parts.Add("<color=#ff8a1f>" + string.Format(T("Blocked"), blocked) + "</color>");
            if (row.Conflicts != null && row.Conflicts.Count > 0)
                parts.Add("<color=#ff6b6b>" + string.Format(T("Conflict"), string.Join(", ", row.Conflicts)) + "</color>");
            if (!string.IsNullOrEmpty(row.Detail))
                parts.Add(row.Detail.Trim());
            if (row.Kind == RowKind.Key)
                parts.Add("<color=#b9b0d6>" + T("KeyHelp") + "</color>");
            else if (!string.IsNullOrEmpty(row.KeyHint))
                parts.Add("<color=#b9b0d6>" + string.Format(T("Direct"), row.KeyHint) + "</color>");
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
                Nav.SetRows(new bool[0], RowH, ViewTop - ViewBottom);
                _pageTitle.text = T("NoMods");
                _pageIcon.gameObject.SetActive(false);
                return;
            }
            Page page = _pages[_page];
            _lastGuid = page.Guid;
            _pageTitle.text = page.Title;
            _pageTitleBg.color = page.Color;
            _pageIcon.gameObject.SetActive(true);
            _pageIcon.sprite = Style.Icon(page.Icon);
            for (int i = 0; i < page.Rows.Count; i++)
                Rows.Add(RowView.Create(page.Rows[i], _content, i));
            Nav.SetRows(page.Rows.Select(r => r.Selectable).ToList(), RowH, ViewTop - ViewBottom);
        }

        private static void BuildTabs()
        {
            foreach (TabView tv in Tabs)
                UnityEngine.Object.Destroy(tv.Rect.gameObject);
            Tabs.Clear();
            for (int i = 0; i < _pages.Count; i++)
                Tabs.Add(TabView.Create(_pages[i], _tabsRoot, i));
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            _root = new GameObject("ModMenue.Menu");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            // darkened background: the menu stands out clearly from the game
            Image dim = Ui.Img("Dim", _root.transform, null, new Color(0.04f, 0.02f, 0.08f, 0.7f));
            Ui.Stretch(dim.rectTransform);

            _window = Ui.Rect("Window", _root.transform, Vector2.zero, new Vector2(WinW, WinH));
            Ui.Stretch(Ui.Img("Bg", _window, Style.Box, Style.Window).rectTransform, -12f);
            // inner, slightly lighter area behind the list: gives depth
            float panelTop = ViewTop + 66f, panelBottom = DescY - DescH / 2f - 12f;
            RectTransform panel = Ui.Rect("Panel", _window, new Vector2(ViewX, (panelTop + panelBottom) / 2f),
                new Vector2(ViewW + 60f, panelTop - panelBottom));
            Ui.Stretch(Ui.Img("Bg", panel, Style.BoxFlat, Style.Field).rectTransform);

            // title ribbon top left, slightly slanted
            RectTransform ribbon = Ui.Rect("Ribbon", _window, new Vector2(TabX, WinH / 2f + 2f), new Vector2(310f, 80f));
            ribbon.localEulerAngles = new Vector3(0f, 0f, 3f);
            Ui.Stretch(Ui.Img("Bg", ribbon, Style.Box, Style.Selected).rectTransform, -6f);
            _title = Ui.Text("Title", ribbon, "", 44f, Color.white, TextAlignmentOptions.Center, true);
            Ui.Stretch(_title.rectTransform, 12f, 0f);
            _title.enableAutoSizing = true;
            _title.fontSizeMin = 26f;
            _title.fontSizeMax = 44f;

            // close button top right
            _close = Ui.Rect("Close", _window, new Vector2(WinW / 2f - 8f, WinH / 2f - 8f), new Vector2(60f, 60f));
            _closeBg = Ui.Img("Bg", _close, Style.Disc, Style.Off);
            Ui.Stretch(_closeBg.rectTransform);
            Image x = Ui.Img("X", _close, Style.Icon(IconKind.Close), Color.white);
            Ui.Stretch(x.rectTransform, 16f);

            // side bar
            _tabsRoot = Ui.Rect("Tabs", _window, Vector2.zero, new Vector2(WinW, WinH));
            _tabHint = Ui.Text("TabHint", _window, "", 19f, Style.TextDim, TextAlignmentOptions.Center, false);
            _tabHint.rectTransform.anchoredPosition = new Vector2(TabX, DescY);
            _tabHint.rectTransform.sizeDelta = new Vector2(TabW, 60f);

            // page title above the list, with icon
            RectTransform head = Ui.Rect("PageTitle", _window, new Vector2(ViewX, ViewTop + 34f), new Vector2(ViewW, 50f));
            _pageTitleBg = Ui.Img("Bg", head, Style.BoxFlat, Style.PageColors[0]);
            Ui.Stretch(_pageTitleBg.rectTransform);
            _pageIcon = Ui.Img("Icon", head, null, Color.white);
            _pageIcon.rectTransform.anchoredPosition = new Vector2(-ViewW / 2f + 38f, 2f);
            _pageIcon.rectTransform.sizeDelta = new Vector2(54f, 54f);
            _pageTitle = Ui.Text("Text", head, "", 31f, Color.white, TextAlignmentOptions.Center, true);
            Ui.Stretch(_pageTitle.rectTransform, 80f, 0f);

            // list with clipping
            float viewH = ViewTop - ViewBottom;
            _viewport = Ui.Rect("View", _window, new Vector2(ViewX, ViewBottom + viewH / 2f), new Vector2(ViewW + 80f, viewH));
            _viewport.gameObject.AddComponent<RectMask2D>();
            _content = Ui.Rect("Content", _viewport, Vector2.zero, new Vector2(ViewW + 80f, 0f));
            _content.anchorMin = _content.anchorMax = new Vector2(0.5f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;

            _marker = Ui.Rect("Marker", _content, Vector2.zero, new Vector2(30f, 30f));
            _marker.anchorMin = _marker.anchorMax = new Vector2(0.5f, 1f);
            Ui.Stretch(Ui.Img("Img", _marker, Style.Triangle, Style.Selected).rectTransform);

            _scrollTrack = Ui.Rect("Scroll", _window, new Vector2(ViewX + ViewW / 2f + 22f, ViewBottom + viewH / 2f), new Vector2(14f, viewH));
            Ui.Stretch(Ui.Img("Track", _scrollTrack, Style.BoxFlat, Style.Row).rectTransform);
            _scrollThumb = Ui.Img("Thumb", _scrollTrack, Style.BoxFlat, Style.PageColors[0]).rectTransform;
            _scrollThumb.anchorMin = _scrollThumb.anchorMax = new Vector2(0.5f, 1f);
            _scrollThumb.pivot = new Vector2(0.5f, 1f);

            // description
            RectTransform desc = Ui.Rect("Desc", _window, new Vector2(ViewX, DescY), new Vector2(ViewW, DescH));
            Ui.Stretch(Ui.Img("Bg", desc, Style.BoxFlat, Style.Description).rectTransform);
            _desc = Ui.Text("Text", desc, "", 21f, Color.white, TextAlignmentOptions.MidlineLeft, false);
            Ui.Stretch(_desc.rectTransform, 18f, 10f);
            _desc.enableAutoSizing = true; // long texts a bit smaller instead of cut off
            _desc.fontSizeMin = 16f;
            _desc.fontSizeMax = 21f;
            _desc.lineSpacing = -4f;
            _desc.enableWordWrapping = true;
            _desc.overflowMode = TextOverflowModes.Ellipsis;

            _footer = Ui.Text("Footer", _window, "", 19f, Style.TextDim, TextAlignmentOptions.Center, false);
            _footer.rectTransform.anchoredPosition = new Vector2(0f, -WinH / 2f + 24f);
            _footer.rectTransform.sizeDelta = new Vector2(WinW - 60f, 30f);

            _root.SetActive(false);
        }

        // ---------- page tabs ----------

        private sealed class TabView
        {
            public RectTransform Rect;
            private RectTransform _body;
            private Image _bg, _icon;
            private TextMeshProUGUI _label;
            private Page _page;
            private bool? _wasSelected;

            public static TabView Create(Page page, RectTransform parent, int index)
            {
                var tv = new TabView { _page = page };
                tv.Rect = Ui.Rect("Tab " + page.Title, parent, new Vector2(TabX, TabTop - index * TabStep), new Vector2(TabW, TabH));
                tv._body = Ui.Rect("Body", tv.Rect, Vector2.zero, new Vector2(TabW, TabH));
                tv._bg = Ui.Img("Bg", tv._body, Style.BoxFlat, page.Color);
                Ui.Stretch(tv._bg.rectTransform);
                tv._icon = Ui.Img("Icon", tv._body, Style.Icon(page.Icon), Color.white);
                tv._icon.rectTransform.anchoredPosition = new Vector2(-TabW / 2f + 32f, 1f);
                tv._icon.rectTransform.sizeDelta = new Vector2(48f, 48f);
                tv._label = Ui.Text("Label", tv._body, page.Title, 25f, Color.white, TextAlignmentOptions.MidlineLeft, false);
                tv._label.rectTransform.anchoredPosition = new Vector2(28f, 0f);
                tv._label.rectTransform.sizeDelta = new Vector2(TabW - 78f, TabH);
                tv._label.enableAutoSizing = true;
                tv._label.fontSizeMin = 16f;
                tv._label.fontSizeMax = 25f;
                tv._label.overflowMode = TextOverflowModes.Ellipsis;
                return tv;
            }

            public void Update(bool selected, float t)
            {
                if (_wasSelected != selected)
                {
                    _wasSelected = selected;
                    // selected: game font with outline; otherwise plain, but light and easy to read
                    _label.fontSharedMaterial = selected && Style.Outlined != null ? Style.Outlined : Style.Font != null ? Style.Font.material : _label.fontSharedMaterial;
                }
                _bg.color = selected ? _page.Color : Style.Darker(_page.Color, 0.55f);
                _label.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.82f);
                _icon.color = selected ? Color.white : new Color(0.85f, 0.85f, 0.85f, 1f);
                _body.anchoredPosition = new Vector2(selected ? 12f : 0f, 0f);
                float s = selected ? 1.05f + 0.01f * Mathf.Sin(t * 5f) : 1f;
                _body.localScale = new Vector3(s, s, 1f);
                float wobble = selected ? Mathf.Sin(t * 3f) * 4f : 0f;
                _icon.rectTransform.localEulerAngles = new Vector3(0f, 0f, wobble);
            }
        }

        // ---------- rows ----------

        private sealed class RowView
        {
            public Row Row;
            public RectTransform Rect;
            public Image Left, Right;
            private RectTransform _body;
            private Image _bg, _pill, _bar, _knob, _line;
            private TextMeshProUGUI _label, _value;

            private const float RightEdge = ViewW / 2f - 18f;
            private const float PillW = 220f;

            public static RowView Create(Row row, RectTransform parent, int index)
            {
                var rv = new RowView { Row = row };
                float h = RowH - RowGap;
                rv.Rect = Ui.Rect("Row " + index, parent, new Vector2(0f, -index * RowH - h / 2f), new Vector2(ViewW, h));
                rv.Rect.anchorMin = rv.Rect.anchorMax = new Vector2(0.5f, 1f);
                rv._body = Ui.Rect("Body", rv.Rect, Vector2.zero, new Vector2(ViewW, h));

                switch (row.Kind)
                {
                    case RowKind.Header:
                        rv._label = Ui.Text("Label", rv._body, "", 23f, Color.white, TextAlignmentOptions.BottomLeft, false);
                        Ui.Stretch(rv._label.rectTransform, 10f, 7f);
                        rv._label.characterSpacing = 4f;
                        rv._line = Ui.Img("Line", rv._body, Style.BoxFlat, Color.white);
                        rv._line.rectTransform.anchoredPosition = new Vector2(0f, -h / 2f + 3f);
                        rv._line.rectTransform.sizeDelta = new Vector2(ViewW - 16f, 5f);
                        return rv;
                    case RowKind.Info:
                        rv._label = Ui.Text("Label", rv._body, "", 21f, Style.TextDim, TextAlignmentOptions.MidlineLeft, false);
                        Ui.Stretch(rv._label.rectTransform, 20f, 0f);
                        rv._label.overflowMode = TextOverflowModes.Ellipsis;
                        return rv;
                }

                rv._bg = Ui.Img("Bg", rv._body, Style.BoxFlat, Style.Row);
                Ui.Stretch(rv._bg.rectTransform);
                rv._label = Ui.Text("Label", rv._body, "", 24f, Color.white, TextAlignmentOptions.MidlineLeft, false);
                rv._label.rectTransform.anchoredPosition = new Vector2(-ViewW / 2f + 22f + 240f, 0f);
                rv._label.rectTransform.sizeDelta = new Vector2(480f, h);
                rv._label.overflowMode = TextOverflowModes.Ellipsis;

                switch (row.Kind)
                {
                    case RowKind.Toggle:
                        rv._pill = Pill(rv._body, RightEdge - 60f, 120f, Style.On);
                        rv._value = Ui.Text("Value", rv._pill.rectTransform, "", 21f, Color.white, TextAlignmentOptions.Center, true);
                        Ui.Stretch(rv._value.rectTransform);
                        rv._knob = Ui.Img("Knob", rv._pill.rectTransform, Style.Disc, Color.white);
                        rv._knob.rectTransform.sizeDelta = new Vector2(44f, 44f);
                        break;
                    case RowKind.Number:
                    case RowKind.Choice:
                        rv.Right = Ui.Img("Right", rv._body, Style.Triangle, Color.white);
                        rv.Right.rectTransform.anchoredPosition = new Vector2(RightEdge - 14f, 0f);
                        rv.Right.rectTransform.sizeDelta = new Vector2(30f, 30f);
                        rv._pill = Pill(rv._body, RightEdge - 34f - PillW / 2f, PillW, Style.Field);
                        if (row.Kind == RowKind.Number)
                        {
                            rv._bar = Ui.Img("Bar", rv._pill.rectTransform, Style.BoxFlat, Style.PageColors[0]);
                            rv._bar.rectTransform.anchorMin = new Vector2(0f, 0f);
                            rv._bar.rectTransform.anchorMax = new Vector2(0f, 1f);
                            rv._bar.rectTransform.pivot = new Vector2(0f, 0.5f);
                            rv._bar.rectTransform.anchoredPosition = Vector2.zero;
                        }
                        rv._value = Ui.Text("Value", rv._pill.rectTransform, "", 22f, Color.white, TextAlignmentOptions.Center, false);
                        Ui.Stretch(rv._value.rectTransform, 10f, 0f);
                        rv._value.overflowMode = TextOverflowModes.Ellipsis;
                        rv.Left = Ui.Img("Left", rv._body, Style.Triangle, Color.white);
                        rv.Left.rectTransform.anchoredPosition = new Vector2(RightEdge - 34f - PillW - 20f, 0f);
                        rv.Left.rectTransform.sizeDelta = new Vector2(30f, 30f);
                        rv.Left.rectTransform.localEulerAngles = new Vector3(0f, 0f, 180f);
                        break;
                    case RowKind.Key:
                        rv._pill = Pill(rv._body, RightEdge - 105f, 210f, Style.KeyCap);
                        rv._value = Ui.Text("Value", rv._pill.rectTransform, "", 22f, Style.Ink, TextAlignmentOptions.Center, false);
                        Ui.Stretch(rv._value.rectTransform, 10f, 0f);
                        rv._value.overflowMode = TextOverflowModes.Ellipsis;
                        break;
                    case RowKind.Button:
                        Image go = Ui.Img("Go", rv._body, Style.Triangle, Color.white);
                        go.rectTransform.anchoredPosition = new Vector2(RightEdge - 14f, 0f);
                        go.rectTransform.sizeDelta = new Vector2(34f, 34f);
                        rv._knob = go; // display only; a click anywhere on the row triggers it
                        if (!string.IsNullOrEmpty(row.KeyHint))
                        {
                            rv._pill = Pill(rv._body, RightEdge - 50f - 55f, 110f, Style.KeyCap);
                            rv._value = Ui.Text("Value", rv._pill.rectTransform, row.KeyHint, 20f, Style.Ink, TextAlignmentOptions.Center, false);
                            Ui.Stretch(rv._value.rectTransform, 8f, 0f);
                        }
                        break;
                    case RowKind.Text:
                        rv._value = Ui.Text("Value", rv._body, "", 21f, Style.TextDim, TextAlignmentOptions.MidlineRight, false);
                        rv._value.rectTransform.anchoredPosition = new Vector2(RightEdge - 150f, 0f);
                        rv._value.rectTransform.sizeDelta = new Vector2(300f, h);
                        rv._value.overflowMode = TextOverflowModes.Ellipsis;
                        break;
                }
                return rv;
            }

            private static Image Pill(RectTransform parent, float x, float w, Color c)
            {
                Image img = Ui.Img("Pill", parent, Style.BoxFlat, c);
                img.rectTransform.anchoredPosition = new Vector2(x, 0f);
                img.rectTransform.sizeDelta = new Vector2(w, 40f);
                return img;
            }

            public void Update(bool selected, Color accent, float t, bool capturing)
            {
                string label = Row.SafeLabel();
                if (Row.Kind == RowKind.Header)
                {
                    _label.text = label.ToUpperInvariant();
                    _label.color = Color.Lerp(accent, Color.white, 0.3f);
                    _line.color = accent;
                    return;
                }
                _label.text = label;
                if (Row.Kind == RowKind.Info)
                    return;

                bool blocked = Row.BlockedReason() != null;
                bool conflict = Row.Conflicts != null && Row.Conflicts.Count > 0;
                Color bg = selected ? Style.Selected : blocked ? Style.RowBlocked : Style.Row;
                if (selected && blocked)
                    bg = Style.Darker(Style.Selected, 0.72f);
                _bg.color = bg;
                _label.color = selected ? Style.Ink : blocked ? Style.TextBlocked : Color.white;
                float s = selected ? 1.015f + 0.006f * Mathf.Sin(t * 6f) : 1f;
                _body.localScale = new Vector3(s, s, 1f);
                Color arrow = selected ? Style.Ink : Color.white;
                if (Left != null) Left.color = arrow;
                if (Right != null) Right.color = arrow;

                switch (Row.Kind)
                {
                    case RowKind.Toggle:
                        bool on = SafeBool(Row.On);
                        _pill.color = blocked ? Style.Darker(on ? Style.On : Style.Off, 0.6f) : on ? Style.On : Style.Off;
                        _value.text = Lang.T(on ? "On" : "Off", Pages.CurrentLang);
                        _value.rectTransform.offsetMin = new Vector2(on ? 0f : 40f, 0f);
                        _value.rectTransform.offsetMax = new Vector2(on ? -40f : 0f, 0f);
                        _knob.rectTransform.anchoredPosition = new Vector2(on ? 38f : -38f, 0f);
                        break;
                    case RowKind.Number:
                    case RowKind.Choice:
                        _value.text = SafeText(Row.Value);
                        if (_bar != null)
                        {
                            float? f = SafeFraction(Row.Fraction);
                            _bar.gameObject.SetActive(f.HasValue && f.Value > 0.001f);
                            if (f.HasValue)
                            {
                                _bar.rectTransform.sizeDelta = new Vector2(Mathf.Max(36f, PillW * f.Value), 0f);
                                _bar.color = Style.Darker(accent, 0.75f);
                            }
                        }
                        break;
                    case RowKind.Key:
                        if (capturing)
                        {
                            _value.text = Lang.T("CapturePill", Pages.CurrentLang);
                            _pill.color = Color.Lerp(Style.Warn, Style.Selected, 0.5f + 0.5f * Mathf.Sin(t * 8f));
                        }
                        else
                        {
                            _value.text = SafeText(Row.Value);
                            _pill.color = conflict ? Style.Off : Style.KeyCap;
                        }
                        _value.color = conflict && !capturing ? Color.white : Style.Ink;
                        break;
                    case RowKind.Button:
                        _knob.color = selected ? Style.Ink : blocked ? Style.TextBlocked : accent;
                        _knob.rectTransform.anchoredPosition = new Vector2(RightEdge - 14f + (selected ? Mathf.Sin(t * 7f) * 4f : 0f), 0f);
                        break;
                    case RowKind.Text:
                        _value.text = SafeText(Row.Value);
                        _value.color = selected ? Style.Ink : Style.TextDim;
                        break;
                }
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
    }

    /// <summary>Small helpers for uGUI.</summary>
    internal static class Ui
    {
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

        public static TextMeshProUGUI Text(string name, Transform parent, string text, float size, Color color,
            TextAlignmentOptions align, bool outlined)
        {
            RectTransform rt = Rect(name, parent, Vector2.zero, new Vector2(200f, 50f));
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (Style.Font != null)
                tmp.font = Style.Font;
            if (outlined && Style.Outlined != null)
                tmp.fontSharedMaterial = Style.Outlined;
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
