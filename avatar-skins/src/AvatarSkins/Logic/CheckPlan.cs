using System;
using System.Collections.Generic;
using System.Linq;

namespace AvatarSkins
{
    /// <summary>Task 028: which pictures the avatar check takes, one per menu entry and value.</summary>
    public static class CheckPlan
    {
        public sealed class Shot
        {
            public ExpressionControl Control;
            public int Value;
            /// <summary>Other entries needed to see the effect (a colour of clothes that are off by default).</summary>
            public Dictionary<string, int> With = new Dictionary<string, int>();

            public Dictionary<string, int> State => new Dictionary<string, int>(With) { [Control.Param] = Value };
        }

        public static List<Shot> Shots(ExpressionData data)
        {
            var res = new List<Shot>();
            foreach (var c in data.Controls)
            {
                var with = Companion(data, c);
                foreach (int v in Values(c))
                    res.Add(new Shot { Control = c, Value = v, With = with });
            }
            return res;
        }

        /// <summary>Every value but the default; sliders only their ends.</summary>
        public static IEnumerable<int> Values(ExpressionControl c) =>
            (c.IsRadial ? new[] { 0, ExpressionData.RadialSteps } : Enumerable.Range(0, c.Count)).Where(v => v != c.Default);

        private static bool Visible(ExpressionResult r, string mesh, string slot)
        {
            if (r.Meshes.TryGetValue(mesh, out bool on) && !on)
                return false;
            if (slot == null)
                return true;
            if (!r.SlotVisible(mesh, slot))
                return false;
            if (ExpressionData.BaseSlot(slot) != slot || !r.Slots.TryGetValue(mesh, out var slots))
                return true;
            // a whole material: its split-off tiles may all be off
            var tiles = slots.Where(kv => kv.Key != slot && ExpressionData.BaseSlot(kv.Key) == slot).ToList();
            return tiles.Count == 0 || tiles.Any(kv => kv.Value);
        }

        /// <summary>(mesh, slot or null) of everything the entry changes; bones are always seen (null).</summary>
        private static List<KeyValuePair<string, string>> Targets(ExpressionControl c)
        {
            var set = new HashSet<KeyValuePair<string, string>>();
            void Add<T>(Dictionary<string, Dictionary<string, T>> d)
            {
                foreach (var m in d)
                    foreach (string s in m.Value.Keys)
                        set.Add(new KeyValuePair<string, string>(m.Key, s));
            }
            foreach (var e in c.Effects)
            {
                if (e.Bones.Count > 0)
                    return null;
                foreach (string m in e.Meshes.Keys)
                    set.Add(new KeyValuePair<string, string>(m, null));
                foreach (var m in e.Shapes)
                    if (m.Value.Count > 0)
                        set.Add(new KeyValuePair<string, string>(m.Key, null));
                Add(e.Slots);
                Add(e.Materials);
                Add(e.Colors);
                Add(e.Decals);
                Add(e.Emissions);
                foreach (var l in e.Layers.Values)
                    Add(l);
            }
            return set.ToList();
        }

        private static Dictionary<string, int> Companion(ExpressionData data, ExpressionControl c)
        {
            var none = new Dictionary<string, int>();
            var targets = Targets(c);
            if (targets == null || targets.Count == 0)
                return none;
            bool Seen(Dictionary<string, int> with)
            {
                foreach (int v in Values(c).Concat(new[] { c.Default }))
                {
                    var r = data.Resolve(new Dictionary<string, int>(with) { [c.Param] = v });
                    if (targets.Any(t => Visible(r, t.Key, t.Value)))
                        return true;
                }
                return false;
            }
            if (Seen(none))
                return none;
            var meshes = new HashSet<string>(targets.Select(t => t.Key));
            foreach (var other in data.Controls)
            {
                if (other.Param == c.Param || !other.Effects.Any(e => e.Meshes.Keys.Any(meshes.Contains) || e.Slots.Keys.Any(meshes.Contains)))
                    continue;
                foreach (int v in Values(other))
                {
                    var with = new Dictionary<string, int> { [other.Param] = v };
                    if (Seen(with))
                        return with;
                }
            }
            return none;
        }
    }

    /// <summary>Task 028: compares two pictures (RGBA, 4 bytes per pixel) of the avatar check.</summary>
    public static class CheckDiff
    {
        public const int Threshold = 12;

        public sealed class Result
        {
            /// <summary>Changed pixels (without the ones that flicker anyway), pixels of the figure before and after.</summary>
            public int Changed, Before, After;
            /// <summary>Error shader pink after, pure white that was not there before.</summary>
            public int Pink, NewWhite;
            public string Flag;
        }

        private static bool Differs(byte[] a, byte[] b, int i) =>
            Math.Abs(a[i] - b[i]) > Threshold || Math.Abs(a[i + 1] - b[i + 1]) > Threshold || Math.Abs(a[i + 2] - b[i + 2]) > Threshold;

        /// <summary>Pixels that move without a change (glitter, running glow): those that differ between pictures of one state.</summary>
        public static void AddNoise(bool[] noise, byte[] a, byte[] b)
        {
            for (int p = 0; p < noise.Length; p++)
                noise[p] |= Differs(a, b, p * 4);
        }

        /// <summary>Adds one view to the result. back = background colour.</summary>
        public static void Compare(Result r, byte[] before, byte[] after, bool[] noise, byte[] back)
        {
            bool Figure(byte[] x, int i) => Math.Abs(x[i] - back[0]) > 3 || Math.Abs(x[i + 1] - back[1]) > 3 || Math.Abs(x[i + 2] - back[2]) > 3;
            bool White(byte[] x, int i) => x[i] > 250 && x[i + 1] > 250 && x[i + 2] > 250;
            for (int p = 0, i = 0; p < noise.Length; p++, i += 4)
            {
                if (Figure(before, i)) r.Before++;
                if (Figure(after, i)) r.After++;
                if (after[i] > 230 && after[i + 1] < 25 && after[i + 2] > 230) r.Pink++;
                if (White(after, i) && !White(before, i)) r.NewWhite++;
                if (!noise[p] && Differs(before, after, i)) r.Changed++;
            }
        }

        /// <summary>What a person should look at, null if the picture is as expected.</summary>
        public static string Flag(Result r)
        {
            if (r.Pink > 50)
                return "pink";
            if (r.Before > 0 && r.After < r.Before * 0.3f)
                return "gone";
            if (r.Changed < 8)
                return "same";
            if (r.NewWhite > Math.Max(200, r.After * 0.03f))
                return "white";
            return null;
        }
    }
}
