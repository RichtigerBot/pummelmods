using System;
using System.Collections.Generic;

namespace ModMenue.Logic
{
    /// <summary>
    /// Selection and scrolling in a page: only selectable rows are visited, the selection stays on screen.
    /// All heights in the same units (pixels at the reference resolution).
    /// </summary>
    public sealed class MenuNav
    {
        private bool[] _selectable = new bool[0];
        private float _rowHeight = 1f, _viewHeight = 1f;

        public int Selected { get; private set; } = -1;
        public float Scroll { get; private set; }
        public int Count => _selectable.Length;

        public void SetRows(IList<bool> selectable, float rowHeight, float viewHeight, int keepIndex = 0)
        {
            _selectable = new bool[selectable.Count];
            selectable.CopyTo(_selectable, 0);
            _rowHeight = Math.Max(1f, rowHeight);
            _viewHeight = Math.Max(1f, viewHeight);
            Scroll = 0f;
            Selected = -1;
            int start = Math.Max(0, Math.Min(keepIndex, Count - 1));
            Selected = FindFrom(start, +1);
            if (Selected < 0)
                Selected = FindFrom(start, -1);
            KeepVisible();
        }

        /// <summary>One row further (dir = +1 down, -1 up); at the end jump to the other side.</summary>
        public void Move(int dir)
        {
            if (Selected < 0 || dir == 0)
                return;
            int next = FindFrom(Selected + dir, dir);
            if (next < 0)
                next = FindFrom(dir > 0 ? 0 : Count - 1, dir);
            if (next >= 0)
                Selected = next;
            KeepVisible();
        }

        /// <summary>Select directly (mouse). Rows that cannot be selected are ignored.</summary>
        public bool Select(int index)
        {
            if (index < 0 || index >= Count || !_selectable[index])
                return false;
            Selected = index;
            return true;
        }

        /// <summary>Restore the remembered position (after closing/opening): selection and scroll, both clamped.</summary>
        public void Restore(int selected, float scroll)
        {
            if (Count == 0)
                return;
            int start = Math.Max(0, Math.Min(selected, Count - 1));
            int sel = FindFrom(start, +1);
            if (sel < 0)
                sel = FindFrom(start, -1);
            Selected = sel;
            Scroll = Clamp(scroll, 0f, MaxScroll);
            KeepVisible();
        }

        /// <summary>Mouse wheel: in rows; the selection stays where it is.</summary>
        public void ScrollBy(float rows)
        {
            Scroll = Clamp(Scroll + rows * _rowHeight, 0f, MaxScroll);
        }

        public float MaxScroll => Math.Max(0f, Count * _rowHeight - _viewHeight);

        private void KeepVisible()
        {
            if (Selected < 0)
            {
                Scroll = 0f;
                return;
            }
            float top = Selected * _rowHeight;
            float bottom = top + _rowHeight;
            // half a row of space, so you can see that there is more
            float pad = _rowHeight * 0.5f;
            if (top - pad < Scroll)
                Scroll = top - pad;
            if (bottom + pad > Scroll + _viewHeight)
                Scroll = bottom + pad - _viewHeight;
            Scroll = Clamp(Scroll, 0f, MaxScroll);
        }

        private int FindFrom(int start, int dir)
        {
            for (int i = start; i >= 0 && i < Count; i += dir)
                if (_selectable[i])
                    return i;
            return -1;
        }

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
