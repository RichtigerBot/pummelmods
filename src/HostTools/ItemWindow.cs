using System;
using System.Collections.Generic;
using System.Linq;
using HostTools.Logic;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HostTools
{
    /// <summary>
    /// Window "give gifts" (task 025): players with ticks on the left; keys, trophies and the active items with the game's
    /// own icons on the right. The icons are only referenced from the running game, never copied or saved.
    /// Own input without EventSystem; what may be given and how is decided in <see cref="ItemGiver"/>.
    /// </summary>
    internal static class ItemWindow
    {
        // sizes at 1920×1080, the canvas scales with the screen height
        private const float WinW = 1240f, WinH = 860f, BarH = 78f;
        private const float ListTop = 282f, ListH = 480f, HeadY = 314f;
        private const float PlayersX = -428f, PlayersW = 336f;
        private const float GridX = 172f, GridW = 792f, CellW = 132f, CellH = 120f, Gap = 8f;
        private const int Columns = 6;
        private const float BarY = -262f;

        public static bool IsOpen { get; private set; }

        private static readonly GiveMenu Menu = new GiveMenu(Columns, CellH, ListH);
        private static readonly KeyRepeat HRep = new KeyRepeat(), VRep = new KeyRepeat();

        private static GameObject _root;
        private static RectTransform _window, _playerList, _viewport, _grid, _scrollThumb;
        private static TextMeshProUGUI _title, _playersHead, _itemsHead, _amountLabel, _amount, _status, _footer;
        private static Button _all, _none, _minus, _plus, _give, _close;
        private static readonly List<Button> Buttons = new List<Button>();
        private static readonly List<PlayerRow> PlayerRows = new List<PlayerRow>();
        private static readonly List<ItemCell> Cells = new List<ItemCell>();

        private static List<GamePlayer> _players = new List<GamePlayer>();
        private static ItemDetails[] _items = new ItemDetails[0];
        private static GiftKind _kind;              // choice, kept between openings
        private static ItemDetails _item;           // last chosen item
        private static GameBoardController _board;  // ticks are kept only within one match
        private static int _openedFrame;
        private static bool _english;

        private static CursorSnapshot _cursor;
        private static bool _cursorPending;  // cursor still has to be given back
        private static bool _releasing;      // input still has to be given back

        // ---------- open / close ----------

        public static void Open()
        {
            if (IsOpen)
                return;
            UiKit.Ensure();
            EnsureRoot();
            _english = MenuBridge.English;
            if (!ReferenceEquals(_board, GameManager.Board))
            {
                _board = GameManager.Board;
                Menu.None();
            }
            SetTexts();
            Rebuild();
            _root.SetActive(true);
            if (!_cursorPending)
                _cursor = new CursorSnapshot
                {
                    Visible = Cursor.visible, Lock = (int)Cursor.lockState, Captured = Captured(), Controller = ControllerActive(),
                };
            _cursorPending = true;
            _releasing = false;
            _openedFrame = Time.frameCount;
            IsOpen = true;
            InputBlock.Hold();
            ShowCursor();
        }

        /// <summary>
        /// Close. Cursor and input go back to the game right away or, if the mod menu has taken over, once that is closed.
        /// </summary>
        public static void Close()
        {
            if (!IsOpen)
                return;
            IsOpen = false;
            _releasing = true;
            if (_root != null)
                _root.SetActive(false);
            if (!MenuBridge.IsOpen)
                RestoreCursor();
        }

        public static void Destroy()
        {
            Close();
            RestoreCursor();
            InputBlock.Release();
            _releasing = false;
            if (_root != null)
                UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        /// <summary>Every frame from Plugin.Update.</summary>
        public static void Tick()
        {
            if (IsOpen && MenuBridge.IsOpen)
                Close(); // never two windows reading the same keys
            if (!IsOpen)
            {
                if (!_releasing || MenuBridge.IsOpen)
                    return;
                RestoreCursor();
                // Only when nothing is pressed any more, otherwise e.g. Esc would also open the pause menu.
                if (!Input.anyKey && !PadState.Read().AnyHeld)
                {
                    InputBlock.Release();
                    _releasing = false;
                }
                return;
            }
            InputBlock.Hold();
            if (!ReferenceEquals(_items, ItemGiver.ActiveItems()) || !_players.SequenceEqual(ItemGiver.Players()))
                Rebuild(); // someone left or the item list is new
            if (Time.frameCount != _openedFrame) // the key press that opened the window does not count
                HandleInput();
            if (IsOpen)
                Refresh();
        }

        /// <summary>From Plugin.LateUpdate: after the game, which hides the cursor every frame in some situations.</summary>
        public static void LateTick()
        {
            if (IsOpen)
                ShowCursor();
        }

        private static void ShowCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private static void RestoreCursor()
        {
            if (!_cursorPending)
                return;
            _cursorPending = false;
            CursorSnapshot after = CursorSnapshot.AfterClose(_cursor, Captured(), ControllerActive());
            Cursor.lockState = (CursorLockMode)after.Lock;
            Cursor.visible = after.Visible;
        }

        private static bool Captured() => GameManager.CaptureInput && !GameManager.IsGamePaused;

        private static bool ControllerActive() => ControllerFocus.LastControllerType[0] == ControllerType.Joystick;

        // ---------- input ----------

        private static void HandleInput()
        {
            PadState pad = PadState.Read();
            if (Input.GetKeyDown(KeyCode.Escape) || pad.B)
            {
                Close();
                return;
            }
            float now = Time.unscaledTime;
            int h = HRep.Step(Input.GetKey(KeyCode.RightArrow) ? 1 : Input.GetKey(KeyCode.LeftArrow) ? -1 : pad.Horizontal, now);
            int v = VRep.Step(Input.GetKey(KeyCode.DownArrow) ? 1 : Input.GetKey(KeyCode.UpArrow) ? -1 : pad.Vertical, now);
            if (h != 0)
                Menu.Move(h, 0);
            if (v != 0)
                Menu.Move(0, v);
            if (Input.GetKeyDown(KeyCode.Tab))
                Menu.SwitchArea();
            if ((Input.GetKeyDown(KeyCode.Space) || pad.A) && Menu.Area == GiveArea.Players)
                Menu.TogglePlayer(Menu.PlayerRow);
            if (Input.GetKeyDown(KeyCode.KeypadPlus) || Input.GetKeyDown(KeyCode.Plus) || Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.PageUp) || pad.RB)
                Menu.ChangeAmount(1);
            if (Input.GetKeyDown(KeyCode.KeypadMinus) || Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.PageDown) || pad.LB)
                Menu.ChangeAmount(-1);
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || pad.X)
                Give();

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
                Menu.ScrollBy(-wheel * CellH * 0.5f);
            if (Input.GetMouseButtonDown(0))
                Click(Input.mousePosition);
        }

        private static void Click(Vector2 mouse)
        {
            foreach (Button b in Buttons)
                if (UiKit.Hit(b.Rect, mouse))
                {
                    b.Run();
                    return;
                }
            for (int i = 0; i < PlayerRows.Count; i++)
                if (UiKit.Hit(PlayerRows[i].Rect, mouse))
                {
                    Menu.TogglePlayer(i);
                    return;
                }
            if (!UiKit.Hit(_viewport, mouse))
                return; // cells scrolled out of view are not clickable
            for (int i = 0; i < Cells.Count; i++)
                if (UiKit.Hit(Cells[i].Rect, mouse))
                {
                    Menu.ClickItem(i);
                    return;
                }
        }

        private static void Give()
        {
            bool ok = ItemGiver.Give(Menu.Selected, Menu.Kind, ItemAt(Menu.Item), Menu.Amount, out string message);
            ShowStatus(message, ok ? UiKit.On : UiKit.Warn);
        }

        /// <summary>Item of the tile, null for keys and trophies.</summary>
        private static ItemDetails ItemAt(int tile) =>
            tile >= Gifts.Lead && tile - Gifts.Lead < _items.Length ? _items[tile - Gifts.Lead] : null;

        private static void ShowStatus(string text, Color color)
        {
            _status.text = text;
            _status.color = color;
        }

        // ---------- display ----------

        private static void Refresh()
        {
            _kind = Menu.Kind;
            _item = ItemAt(Menu.Item) ?? _item;
            Vector2 mouse = Input.mousePosition;
            bool overGrid = UiKit.Hit(_viewport, mouse);
            for (int i = 0; i < PlayerRows.Count; i++)
                PlayerRows[i].Refresh(Menu.IsSelected(_players[i].GlobalID),
                    Menu.Area == GiveArea.Players && i == Menu.PlayerRow, UiKit.Hit(PlayerRows[i].Rect, mouse));
            for (int i = 0; i < Cells.Count; i++)
                Cells[i].Refresh(i == Menu.Item, Menu.Area == GiveArea.Items, overGrid && UiKit.Hit(Cells[i].Rect, mouse));
            foreach (Button b in Buttons)
                b.Refresh(UiKit.Hit(b.Rect, mouse));

            _grid.anchoredPosition = new Vector2(0f, Menu.Scroll);
            bool scrolls = Menu.MaxScroll > 0.5f;
            _scrollThumb.parent.gameObject.SetActive(scrolls);
            if (scrolls)
            {
                float thumb = Mathf.Max(60f, ListH * ListH / (ListH + Menu.MaxScroll));
                _scrollThumb.sizeDelta = new Vector2(6f, thumb);
                _scrollThumb.anchoredPosition = new Vector2(0f, (ListH - thumb) * (0.5f - Menu.Scroll / Menu.MaxScroll));
            }

            _amount.text = Menu.Amount.ToString();
            _playersHead.color = Menu.Area == GiveArea.Players ? UiKit.Light : UiKit.Dim;
            _itemsHead.color = Menu.Area == GiveArea.Items ? UiKit.Light : UiKit.Dim;
            _give.Active = Menu.Selected.Count > 0 && Menu.Item >= 0;
        }

        private static void SetTexts()
        {
            _title.text = _english ? "Give gifts" : "Geschenke verteilen";
            _playersHead.text = _english ? "Players" : "Spieler";
            _itemsHead.text = _english ? "Gifts" : "Geschenke";
            _all.Label.text = _english ? "All" : "Alle";
            _none.Label.text = _english ? "None" : "Keine";
            _amountLabel.text = _english ? "Amount" : "Anzahl";
            _give.Label.text = _english ? "Give" : "Geben";
            _footer.text = _english
                ? $"Arrows: move · Space: tick player · + / -: amount · Enter: give · Esc or {ItemGiver.KeyName}: close"
                : $"Pfeile: bewegen · Leertaste: Spieler an/aus · + / -: Anzahl · Enter: geben · Esc oder {ItemGiver.KeyName}: schließen";
            string teams = !GameManager.PlayingTeamMode ? ""
                : _english ? " Team mode: once per team, shared by its members." : " Team-Modus: einmal pro Team, in den gemeinsamen Vorrat.";
            ShowStatus((_english ? "Every grant is announced in chat." : "Jede Vergabe wird im Chat angesagt.") + teams, UiKit.Dim);
        }

        private static void Rebuild()
        {
            foreach (PlayerRow r in PlayerRows)
                UnityEngine.Object.Destroy(r.Rect.gameObject);
            PlayerRows.Clear();
            foreach (ItemCell c in Cells)
                UnityEngine.Object.Destroy(c.Rect.gameObject);
            Cells.Clear();

            _players = ItemGiver.Players();
            _items = ItemGiver.ActiveItems();
            Menu.SetPlayers(_players.Select(p => (int)p.GlobalID));
            int chosen = (int)_kind - 1; // keys and trophies: the first two tiles
            if (_kind == GiftKind.Item)
            {
                chosen = Array.IndexOf(_items, _item);
                if (chosen < 0)
                    chosen = Array.FindIndex(_items, i => !i.isWorkshop && i.enumReference == Items.Shotgun);
                chosen = Gifts.Lead + Mathf.Max(0, chosen);
            }
            Menu.SetItems(Gifts.Lead + _items.Length, chosen);

            float step = Mathf.Min(60f, ListH / Mathf.Max(1, _players.Count)); // 8 players fit exactly
            for (int i = 0; i < _players.Count; i++)
                PlayerRows.Add(new PlayerRow(_players[i], _playerList, ListH / 2f - (i + 0.5f) * step, step - Gap));
            for (int i = 0; i < Gifts.Lead; i++)
            {
                GiftKind kind = Gifts.KindAt(i);
                Sprite icon = ItemGiver.CurrencyIcon(kind, out Color tint);
                Cells.Add(new ItemCell(Gifts.Name(kind, _english), icon, tint, _grid, i));
            }
            for (int i = 0; i < _items.Length; i++)
                Cells.Add(new ItemCell(_items[i].TranslatedName, ItemIcon(_items[i]), Color.white, _grid, Gifts.Lead + i));
        }

        /// <summary>The game's own icon, null if the item has none (e.g. broken workshop item): then only the name.</summary>
        private static Sprite ItemIcon(ItemDetails item)
        {
            try
            {
                Sprite s = item.Icon;
                return s != null && s.texture != null ? s : null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Give gifts: no icon for {item.itemNameToken}: {e.Message}");
                return null;
            }
        }

        private static void EnsureRoot()
        {
            if (_root != null)
                return;
            Buttons.Clear();
            PlayerRows.Clear();
            Cells.Clear();
            _root = new GameObject("HostTools.GiveGifts");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 990; // below the mod menu (1000) and its toasts
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            // The game's UI reads the mouse directly, not through Rewired: this area catches the clicks on its buttons below.
            _root.AddComponent<GraphicRaycaster>();
            Image dim = UiKit.Plain("Dim", _root.transform, Vector2.zero, Vector2.zero, new Color(0.03f, 0.028f, 0.025f, 0.6f));
            UiKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            _window = UiKit.Plain("Window", _root.transform, Vector2.zero, new Vector2(WinW, WinH), UiKit.Window).rectTransform;
            UiKit.Edge(_window, UiKit.LineDim);
            // title bar with the white line below it, like at the top of the game's menus
            float barY = (WinH - BarH) / 2f;
            UiKit.Plain("Bar", _window, new Vector2(0f, barY), new Vector2(WinW - 5f, BarH - 5f), UiKit.Bar);
            UiKit.Plain("Line", _window, new Vector2(0f, barY - BarH / 2f), new Vector2(WinW - 5f, 4f), UiKit.Line);
            _title = UiKit.Text("Title", _window, new Vector2(-WinW / 2f + 330f, barY), new Vector2(600f, 64f), "", 44f, 24f, UiKit.Light,
                TextAlignmentOptions.Left);

            float listY = ListTop - ListH / 2f;
            _playersHead = UiKit.Text("PlayersHead", _window, new Vector2(PlayersX - 95f, HeadY), new Vector2(140f, 40f), "", 30f, 18f,
                UiKit.Light, TextAlignmentOptions.Left);
            _itemsHead = UiKit.Text("ItemsHead", _window, new Vector2(GridX - GridW / 2f + 149f, HeadY), new Vector2(290f, 40f), "", 30f, 18f,
                UiKit.Light, TextAlignmentOptions.Left);

            _playerList = UiKit.Rect("Players", _window, new Vector2(PlayersX, listY), new Vector2(PlayersW, ListH));
            _viewport = UiKit.Rect("View", _window, new Vector2(GridX, listY), new Vector2(GridW, ListH));
            _viewport.gameObject.AddComponent<RectMask2D>();
            _grid = UiKit.Rect("Grid", _viewport, Vector2.zero, new Vector2(GridW, ListH));
            RectTransform track = UiKit.Plain("Scroll", _window, new Vector2(GridX + GridW / 2f + 14f, listY), new Vector2(6f, ListH),
                new Color(1f, 1f, 1f, 0.12f)).rectTransform;
            _scrollThumb = UiKit.Plain("Thumb", track, Vector2.zero, new Vector2(6f, 60f), UiKit.Dim).rectTransform;

            _all = AddButton("All", new Vector2(PlayersX + 21f, HeadY), new Vector2(90f, 42f), 24f, UiKit.Light, Menu.All);
            _none = AddButton("None", new Vector2(PlayersX + 121f, HeadY), new Vector2(94f, 42f), 24f, UiKit.Light, Menu.None);
            _close = AddButton("Close", new Vector2(WinW / 2f - 46f, barY), new Vector2(52f, 50f), 32f, UiKit.Off, Close);
            _close.Label.text = "X";

            _amountLabel = UiKit.Text("AmountLabel", _window, new Vector2(PlayersX - 98f, BarY), new Vector2(140f, 50f), "", 30f, 18f,
                UiKit.Light, TextAlignmentOptions.Left);
            _minus = AddButton("Minus", new Vector2(PlayersX + 6f, BarY), new Vector2(56f, 54f), 36f, UiKit.Light, () => Menu.ChangeAmount(-1));
            _minus.Label.text = "-";
            _amount = UiKit.Text("Amount", _window, new Vector2(PlayersX + 73f, BarY), new Vector2(66f, 54f), "1", 36f, 24f, UiKit.Light,
                TextAlignmentOptions.Center);
            _plus = AddButton("Plus", new Vector2(PlayersX + 140f, BarY), new Vector2(56f, 54f), 36f, UiKit.Light, () => Menu.ChangeAmount(1));
            _plus.Label.text = "+";
            _give = AddButton("Give", new Vector2(GridX, BarY), new Vector2(GridW - Gap, 60f), 36f, UiKit.On, Give);

            RectTransform status = UiKit.Plain("Status", _window, new Vector2(0f, -338f), new Vector2(WinW - 48f, 62f), UiKit.Field).rectTransform;
            UiKit.Edge(status, UiKit.LineDim);
            _status = UiKit.Text("Text", status, Vector2.zero, new Vector2(WinW - 84f, 52f), "", 25f, 15f, UiKit.Light, TextAlignmentOptions.Center, false);
            _status.enableWordWrapping = true;
            _footer = UiKit.Text("Footer", _window, new Vector2(0f, -396f), new Vector2(WinW - 60f, 30f), "", 22f, 14f, UiKit.Dim,
                TextAlignmentOptions.Center, false);
            _root.SetActive(false);
        }

        private static Button AddButton(string name, Vector2 pos, Vector2 size, float font, Color color, Action run)
        {
            var b = new Button(name, _window, pos, size, font, color, run);
            Buttons.Add(b);
            return b;
        }

        /// <summary>Dark field with coloured border and text, like the buttons at the bottom of the lobby; filled under the mouse.</summary>
        private sealed class Button
        {
            public readonly RectTransform Rect;
            public readonly TextMeshProUGUI Label;
            public readonly Action Run;
            /// <summary>Greyed out if false; a click still explains why.</summary>
            public bool Active = true;
            private readonly Image _bg, _edge;
            private readonly Color _color;

            public Button(string name, Transform parent, Vector2 pos, Vector2 size, float font, Color color, Action run)
            {
                _bg = UiKit.Plain(name, parent, pos, size, UiKit.Field);
                _edge = UiKit.Edge(_bg.transform, color);
                _color = color;
                Rect = _bg.rectTransform;
                Label = UiKit.Text("Label", Rect, Vector2.zero, size - new Vector2(16f, 8f), "", font, 14f, color, TextAlignmentOptions.Center);
                Run = run;
            }

            public void Refresh(bool hover)
            {
                Color c = Active ? _color : UiKit.Blocked;
                bool plain = !Active || _color == UiKit.Light;
                _bg.color = !hover ? UiKit.Field : plain ? UiKit.FieldLight : new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, 1f);
                _edge.color = hover ? UiKit.Line : plain ? UiKit.LineDim : c;
                Label.color = hover && Active ? UiKit.Line : c;
            }
        }

        private sealed class PlayerRow
        {
            public readonly RectTransform Rect;
            private readonly Image _bg, _edge, _boxEdge;
            private readonly GameObject _tick;

            public PlayerRow(GamePlayer player, Transform parent, float y, float height)
            {
                Rect = UiKit.Rect("Player", parent, new Vector2(0f, y), new Vector2(PlayersW, height));
                _bg = UiKit.Plain("Bg", Rect, Vector2.zero, new Vector2(PlayersW, height), UiKit.Field);
                Image box = UiKit.Plain("Box", Rect, new Vector2(-PlayersW / 2f + 38f, 0f), new Vector2(34f, 34f), UiKit.Field);
                _boxEdge = UiKit.Edge(box.transform, UiKit.LineDim);
                // tick made of two bars, the font may not have the character
                _tick = UiKit.Rect("Tick", box.transform, Vector2.zero, new Vector2(38f, 38f)).gameObject;
                Bar(new Vector2(-6f, -3f), 11f, -45f);
                Bar(new Vector2(4.4f, 0.7f), 20f, 50f);

                Color color = player.Color.uiColor;
                color.a = 1f;
                UiKit.Plain("Color", Rect, new Vector2(-PlayersW / 2f + 7f, 0f), new Vector2(9f, height - 5f), color);
                string name = player.Name + (player.IsAI ? " (Bot)" : "");
                if (GameManager.PlayingTeamMode && player.GameTeam != null)
                    name += " · " + player.GameTeam.TeamName;
                UiKit.Text("Name", Rect, new Vector2(29f, 0f), new Vector2(PlayersW - 78f, height), name, 27f, 15f, UiKit.Light, TextAlignmentOptions.Left);
                _edge = UiKit.Edge(Rect, UiKit.LineDim);
            }

            private void Bar(Vector2 pos, float length, float angle) =>
                UiKit.Plain("Bar", _tick.transform, pos, new Vector2(length, 5f), UiKit.On).rectTransform.localEulerAngles = new Vector3(0f, 0f, angle);

            public void Refresh(bool ticked, bool focused, bool hover)
            {
                UiKit.SetEdge(_edge, focused ? UiKit.Line : hover ? UiKit.Dim : UiKit.LineDim, focused);
                _bg.color = hover || ticked ? UiKit.FieldLight : UiKit.Field;
                _boxEdge.color = ticked ? UiKit.On : UiKit.LineDim;
                _tick.SetActive(ticked);
            }
        }

        private sealed class ItemCell
        {
            public readonly RectTransform Rect;
            private readonly Image _bg, _edge;
            private readonly TextMeshProUGUI _name;

            public ItemCell(string name, Sprite icon, Color tint, Transform parent, int index)
            {
                float w = CellW - Gap, h = CellH - Gap;
                Rect = UiKit.Rect("Item", parent,
                    new Vector2(-GridW / 2f + (index % Columns + 0.5f) * CellW, ListH / 2f - (index / Columns + 0.5f) * CellH), new Vector2(w, h));
                _bg = UiKit.Plain("Bg", Rect, Vector2.zero, new Vector2(w, h), UiKit.Field);
                var layout = new TileLayout(h, icon != null);
                if (icon != null)
                {
                    // uGUI cuts the sprite out of its atlas itself
                    Image img = UiKit.Plain("Icon", Rect, new Vector2(0f, layout.IconY), new Vector2(w - 24f, layout.IconH), tint);
                    img.sprite = icon;
                    img.preserveAspect = true;
                }
                _name = UiKit.Text("Name", Rect, new Vector2(0f, layout.NameY), new Vector2(w - 14f, layout.NameH), name, 20f, 13f, UiKit.Light, TextAlignmentOptions.Center);
                _name.enableWordWrapping = true;
                _edge = UiKit.Edge(Rect, UiKit.LineDim);
            }

            public void Refresh(bool chosen, bool areaFocused, bool hover)
            {
                // the chosen item stays green, also while the players have the focus
                UiKit.SetEdge(_edge, chosen ? (areaFocused ? UiKit.Line : UiKit.On) : hover ? UiKit.Dim : UiKit.LineDim, chosen);
                _bg.color = chosen || hover ? UiKit.FieldLight : UiKit.Field;
                _name.color = chosen ? UiKit.On : UiKit.Light;
            }
        }
    }
}
