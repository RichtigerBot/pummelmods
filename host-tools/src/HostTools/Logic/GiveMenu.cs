using System;
using System.Collections.Generic;
using System.Linq;

namespace HostTools.Logic
{
    public enum GiveArea { Players, Items }

    /// <summary>
    /// State of the "give gifts" window without Unity: which players are ticked, which tile is chosen, the amount,
    /// where the keyboard focus is and how far the item grid is scrolled.
    /// </summary>
    public sealed class GiveMenu
    {
        private readonly HashSet<int> _selected = new HashSet<int>();
        private int[] _players = new int[0];
        private readonly float _rowHeight, _viewHeight;
        /// <summary>Amount per <see cref="GiftKind"/>, kept while another kind is chosen.</summary>
        private readonly int[] _amounts = { Gifts.Start(GiftKind.Item), Gifts.Start(GiftKind.Keys), Gifts.Start(GiftKind.Trophies) };

        public GiveMenu(int columns, float rowHeight, float viewHeight)
        {
            Columns = columns;
            _rowHeight = rowHeight;
            _viewHeight = viewHeight;
        }

        public int Columns { get; }
        public GiveArea Area { get; private set; } = GiveArea.Players;
        /// <summary>Focused row in the player list.</summary>
        public int PlayerRow { get; private set; }
        /// <summary>Tiles in the grid: keys, trophies, then the items (see <see cref="Gifts"/>).</summary>
        public int ItemCount { get; private set; }
        /// <summary>Chosen tile, -1 if there is none.</summary>
        public int Item { get; private set; } = -1;
        public GiftKind Kind => Gifts.KindAt(Item);
        public int Amount => _amounts[(int)Kind];
        public float Scroll { get; private set; }

        public ICollection<int> Selected => _selected;
        public bool IsSelected(int playerId) => _selected.Contains(playerId);

        public int Rows => (ItemCount + Columns - 1) / Columns;
        public float MaxScroll => Math.Max(0f, Rows * _rowHeight - _viewHeight);

        /// <summary>Players in display order. Ticks of players who are gone disappear.</summary>
        public void SetPlayers(IEnumerable<int> ids)
        {
            _players = ids.ToArray();
            _selected.IntersectWith(_players);
            PlayerRow = Clamp(PlayerRow, 0, Math.Max(0, _players.Length - 1));
        }

        public void SetItems(int count, int item)
        {
            ItemCount = count;
            SelectItem(count == 0 ? -1 : Clamp(item, 0, count - 1));
        }

        public void All() => _selected.UnionWith(_players);
        public void None() => _selected.Clear();

        public void TogglePlayer(int row)
        {
            if (row < 0 || row >= _players.Length)
                return;
            Area = GiveArea.Players;
            PlayerRow = row;
            if (!_selected.Remove(_players[row]))
                _selected.Add(_players[row]);
        }

        public void ClickItem(int index)
        {
            if (index < 0 || index >= ItemCount)
                return;
            Area = GiveArea.Items;
            SelectItem(index);
        }

        public void SwitchArea() => Area = Area == GiveArea.Players && ItemCount > 0 ? GiveArea.Items : GiveArea.Players;

        /// <summary>Arrow keys: dx to the right, dy downwards. The player list is left of the item grid.</summary>
        public void Move(int dx, int dy)
        {
            if (Area == GiveArea.Players)
            {
                if (dx > 0 && ItemCount > 0)
                    Area = GiveArea.Items;
                else if (_players.Length > 0)
                    PlayerRow = Clamp(PlayerRow + dy, 0, _players.Length - 1);
                return;
            }
            if (Item < 0 || (dx < 0 && Item % Columns == 0))
            {
                Area = GiveArea.Players;
                return;
            }
            int next = Item;
            if (dx < 0 || (dx > 0 && Item % Columns < Columns - 1 && Item + 1 < ItemCount))
                next += dx;
            if (dy < 0 && next >= Columns)
                next -= Columns;
            else if (dy > 0 && next / Columns < Rows - 1)
                next = Math.Min(next + Columns, ItemCount - 1); // last row may be shorter
            SelectItem(next);
        }

        /// <summary>Change the amount of the chosen kind by whole steps.</summary>
        public void ChangeAmount(int steps) =>
            _amounts[(int)Kind] = Clamp(Amount + steps * Gifts.Step(Kind), Gifts.Step(Kind), Gifts.Max(Kind));

        public void ScrollBy(float delta) => Scroll = Math.Max(0f, Math.Min(MaxScroll, Scroll + delta));

        private void SelectItem(int index)
        {
            Item = index;
            if (index >= 0)
            {
                float top = index / Columns * _rowHeight;
                if (top < Scroll)
                    Scroll = top;
                else if (top + _rowHeight > Scroll + _viewHeight)
                    Scroll = top + _rowHeight - _viewHeight;
            }
            ScrollBy(0f);
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }

    /// <summary>Held direction: one step right away, repeats quickly after a short pause.</summary>
    public sealed class KeyRepeat
    {
        public const float FirstDelay = 0.35f, Interval = 0.09f;
        private int _dir;
        private float _next;

        public int Step(int dir, float now)
        {
            bool changed = dir != _dir;
            _dir = dir;
            if (dir == 0 || (!changed && now < _next))
                return 0;
            _next = now + (changed ? FirstDelay : Interval);
            return dir;
        }
    }

    /// <summary>What the mouse cursor looked like / what the game wants, for opening and closing the window.</summary>
    public struct CursorSnapshot
    {
        public bool Visible;
        /// <summary>Value of Unity's CursorLockMode (0 = free, 1 = locked).</summary>
        public int Lock;
        /// <summary>The game captures the mouse (first person etc.) and is not paused.</summary>
        public bool Captured;
        /// <summary>The first player used a controller last; the game hides the cursor then.</summary>
        public bool Controller;

        /// <summary>
        /// Cursor after closing: as before, unless the game's own reasons changed while the window was open.
        /// Then what the game would have set itself.
        /// </summary>
        public static CursorSnapshot AfterClose(CursorSnapshot before, bool captured, bool controller)
        {
            var after = new CursorSnapshot { Captured = captured, Controller = controller, Visible = before.Visible, Lock = before.Lock };
            if (captured || captured != before.Captured || controller != before.Controller)
            {
                bool hidden = captured || controller;
                after.Visible = !hidden;
                after.Lock = hidden ? 1 : 0;
            }
            return after;
        }
    }
}
