using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    public enum RadialKind { Submenu, Toggle, Option, Slider }

    /// <summary>One slice of the radial: opens a submenu, switches a toggle, picks one value of a choice or opens a slider.</summary>
    public sealed class RadialEntry
    {
        public string Label = "";
        public RadialKind Kind;
        public RadialNode Child;
        public ExpressionControl Control;
        public int Value;
        /// <summary>Image index in the VRM, -1 = text only.</summary>
        public int Icon = -1;

        /// <summary>Lit (toggle on, option chosen); submenus never.</summary>
        public bool IsActive(Func<ExpressionControl, int> get) =>
            Kind == RadialKind.Toggle ? get(Control) == 1 : Kind == RadialKind.Option && get(Control) == Value;
    }

    public sealed class RadialNode
    {
        public string Title = "";
        public RadialNode Parent;
        public readonly List<RadialEntry> Entries = new List<RadialEntry>();
    }

    /// <summary>
    /// Radial quick menu for the avatar's expressions (task 003), like the VRChat expression menu: menu paths
    /// ("Clothes / Tops") become submenus, a toggle is one slice, a choice opens a submenu with one slice per value.
    /// More than <see cref="MaxPerRing"/> entries continue in a "More" submenu. No Unity, tested.
    /// </summary>
    public static class RadialMenu
    {
        public const int MaxPerRing = 8;
        public const string MoreLabel = "More…";

        public static RadialNode Build(ExpressionData data, string title)
        {
            var root = new RadialNode { Title = title };
            if (data == null)
                return root;
            var subs = new Dictionary<string, RadialNode>();
            foreach (var c in data.Controls)
            {
                var node = Path(root, c.Path, subs, data.Icons);
                if (c.IsRadial)
                {
                    node.Entries.Add(new RadialEntry { Label = c.Name, Kind = RadialKind.Slider, Control = c, Icon = c.Icon });
                    continue;
                }
                if (c.IsToggle && c.Count == 2)
                {
                    node.Entries.Add(new RadialEntry { Label = c.Name, Kind = RadialKind.Toggle, Control = c, Icon = c.Icon });
                    continue;
                }
                var choice = new RadialNode { Title = c.Name, Parent = node };
                for (int i = 0; i < c.Count; i++)
                    choice.Entries.Add(new RadialEntry { Label = c.Options[i], Kind = RadialKind.Option, Control = c, Value = i,
                                                         Icon = ExpressionData.OptionIcon(c, i) });
                node.Entries.Add(new RadialEntry { Label = c.Name, Kind = RadialKind.Submenu, Child = choice, Icon = c.Icon });
            }
            Paginate(root);
            return root;
        }

        private static RadialNode Path(RadialNode root, string path, Dictionary<string, RadialNode> subs, Dictionary<string, int> icons)
        {
            var node = root;
            string key = "", menuPath = "";
            foreach (string raw in (path ?? "").Split(new[] { " / " }, StringSplitOptions.None))
            {
                string seg = raw.Trim();
                if (seg.Length == 0)
                    continue;
                key += "\n" + seg;
                menuPath = menuPath.Length == 0 ? seg : menuPath + " / " + seg;
                if (!subs.TryGetValue(key, out var child))
                {
                    subs[key] = child = new RadialNode { Title = seg, Parent = node };
                    node.Entries.Add(new RadialEntry { Label = seg, Kind = RadialKind.Submenu, Child = child,
                                                       Icon = icons.TryGetValue(menuPath, out int ic) ? ic : -1 });
                }
                node = child;
            }
            return node;
        }

        private static void Paginate(RadialNode node)
        {
            foreach (var e in node.Entries)
                if (e.Child != null)
                    Paginate(e.Child);
            if (node.Entries.Count <= MaxPerRing)
                return;
            var more = new RadialNode { Title = node.Title, Parent = node };
            var rest = node.Entries.GetRange(MaxPerRing - 1, node.Entries.Count - (MaxPerRing - 1));
            node.Entries.RemoveRange(MaxPerRing - 1, rest.Count);
            foreach (var e in rest)
            {
                if (e.Child != null && e.Child.Parent == node)
                    e.Child.Parent = more;
                more.Entries.Add(e);
            }
            node.Entries.Add(new RadialEntry { Label = MoreLabel, Kind = RadialKind.Submenu, Child = more });
            Paginate(more);
        }

        /// <summary>Angle of slice i in degrees, clockwise from the top.</summary>
        public static float AngleOf(int index, int count) => count <= 0 ? 0f : index * 360f / count;

        public const int HitCentre = -2, HitNone = -1;

        /// <summary>Centre of slice i on screen (y down), radius r around (cx, cy).</summary>
        public static void SlotCentre(int index, int count, float cx, float cy, float r, out float x, out float y)
        {
            double a = AngleOf(index, count) * Math.PI / 180.0;
            x = cx + (float)Math.Sin(a) * r;
            y = cy - (float)Math.Cos(a) * r;
        }

        /// <summary>What a click at (px, py) (screen, y down) hits: a ring segment between the hub and the outer radius
        /// (the whole segment, no gaps), the hub = <see cref="HitCentre"/>, or nothing = <see cref="HitNone"/>.</summary>
        public static int HitAt(float px, float py, int count, float cx, float cy, float outer, float hub)
        {
            float dx = px - cx, dy = cy - py, d2 = dx * dx + dy * dy;
            if (d2 <= hub * hub)
                return HitCentre;
            return d2 <= outer * outer ? IndexAt(dx, dy, count, 0f) : HitNone;
        }

        /// <summary>True if the pointer (screen, y down) is on the radial (plus a small margin). Clicks there belong to
        /// the menu only; clicks beside it go to the game.</summary>
        public static bool Covers(float px, float py, float cx, float cy, float outer)
        {
            float reach = outer * 1.02f;
            return (px - cx) * (px - cx) + (py - cy) * (py - cy) <= reach * reach;
        }

        /// <summary>Slider value (0–100) for a direction (x right, y up), clockwise from the top like VRChat's radial puppet.
        /// Does not jump across the top: from a high value it stays at 100, from a low one at 0.</summary>
        public static int SliderValue(float x, float y, int previous)
        {
            double a = Math.Atan2(x, y) * 180.0 / Math.PI;
            if (a < 0)
                a += 360.0;
            int v = (int)Math.Round(a / 360.0 * ExpressionData.RadialSteps);
            if (previous >= 75 && v < 25)
                return ExpressionData.RadialSteps;
            if (previous <= 25 && v > 75)
                return 0;
            return Math.Max(0, Math.Min(v, ExpressionData.RadialSteps));
        }

        /// <summary>Slider value after mouse wheel notches (up = +1 % each), clamped to 0–100.</summary>
        public static int SliderStep(int value, float wheel)
        {
            int steps = wheel > 0 ? (int)Math.Ceiling(wheel) : (int)Math.Floor(wheel);
            return Math.Max(0, Math.Min(value + steps, ExpressionData.RadialSteps));
        }

        /// <summary>Slice under direction (x right, y up); -1 inside the dead zone or without entries.</summary>
        public static int IndexAt(float x, float y, int count, float deadZone)
        {
            if (count <= 0 || x * x + y * y < deadZone * deadZone)
                return -1;
            double a = Math.Atan2(x, y) * 180.0 / Math.PI; // 0 = up, clockwise
            if (a < 0)
                a += 360.0;
            double slice = 360.0 / count;
            return (int)Math.Floor((a + slice / 2) / slice) % count;
        }
    }

    /// <summary>Where the user is in the radial and what a click does.</summary>
    public sealed class RadialNav
    {
        public RadialNode Root { get; private set; }
        public RadialNode Current { get; private set; }
        /// <summary>Open slider (its entry), null in the normal menu.</summary>
        public RadialEntry Slider { get; private set; }

        public RadialNav(RadialNode root)
        {
            Root = Current = root;
        }

        /// <summary>Enters a submenu, switches a toggle or picks an option (set(control, value)). Returns false for an invalid index.</summary>
        public bool Activate(int index, Func<ExpressionControl, int> get, Action<ExpressionControl, int> set)
        {
            if (Current == null || index < 0 || index >= Current.Entries.Count)
                return false;
            var e = Current.Entries[index];
            switch (e.Kind)
            {
                case RadialKind.Submenu:
                    Current = e.Child;
                    break;
                case RadialKind.Toggle:
                    set(e.Control, get(e.Control) == 1 ? 0 : 1);
                    break;
                case RadialKind.Slider:
                    Slider = e;
                    break;
                default:
                    set(e.Control, e.Value);
                    break;
            }
            return true;
        }

        /// <summary>Closes an open slider, else one level up; false at the top (then the radial closes).</summary>
        public bool Back()
        {
            if (Slider != null)
            {
                Slider = null;
                return true;
            }
            if (Current?.Parent == null)
                return false;
            Current = Current.Parent;
            return true;
        }

        /// <summary>Same position in a rebuilt tree (after the avatar or its menu changed): by entry positions, else the top.</summary>
        public void Rebase(RadialNode root)
        {
            var titles = new List<int>();
            for (var n = Current; n != null && n.Parent != null; n = n.Parent)
                titles.Insert(0, n.Parent.Entries.FindIndex(e => e.Child == n));
            Root = Current = root;
            Slider = null;
            foreach (int i in titles)
            {
                if (i < 0 || Current == null || i >= Current.Entries.Count || Current.Entries[i].Child == null)
                {
                    Current = root;
                    return;
                }
                Current = Current.Entries[i].Child;
            }
        }
    }
}
