using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>
    /// Per-avatar settings. The owner defines them in a file next to the VRM
    /// (<c>Split.vrm</c> → <c>Split.json</c>), the sync distributes them compactly ("g=1.1;e=0.7;s=0.35;h=1;c=0").
    /// Unset values fall back to the local config. The VRM checksum does not change,
    /// so nothing is transferred again when they change.
    /// </summary>
    public sealed class AvatarSettings
    {
        public float? Size, Exposure, Shade, HatSize, HatHeight;
        /// <summary>Default hat size on the avatar head (the Pummel figure has a much larger head).</summary>
        public const float DefaultHatSize = 0.45f;
        /// <summary>Raise the hat by this multiple of the neck→head bone distance (the VRM head bone sits at the base of the skull).</summary>
        public const float DefaultHatHeight = 1.0f;
        public bool? HideHat, HideCape;
        /// <summary>In-game menu state (task 003): parameter → value index; null = all defaults.</summary>
        public Dictionary<string, int> Expr;
        public const int MaxExpr = 128;

        public static readonly AvatarSettings Empty = new AvatarSettings();

        public bool IsEmpty => Size == null && Exposure == null && Shade == null && HatSize == null && HatHeight == null && HideHat == null && HideCape == null
            && (Expr == null || Expr.Count == 0);

        /// <summary>Clamps all values to sensible ranges (also against nonsense from other players).</summary>
        public AvatarSettings Clamped()
        {
            return new AvatarSettings
            {
                Size = Size.HasValue ? Clamp(Size.Value, 0.3f, 3f) : (float?)null,
                Exposure = Exposure.HasValue ? Clamp(Exposure.Value, 0.05f, 3f) : (float?)null,
                Shade = Shade.HasValue ? Clamp(Shade.Value, 0f, 1f) : (float?)null,
                HatSize = HatSize.HasValue ? Clamp(HatSize.Value, 0.05f, 3f) : (float?)null,
                HatHeight = HatHeight.HasValue ? Clamp(HatHeight.Value, -3f, 5f) : (float?)null,
                HideHat = HideHat,
                HideCape = HideCape,
                Expr = CleanExpr(Expr),
            };
        }

        public string Encode()
        {
            var parts = new List<string>();
            if (Size.HasValue) parts.Add("g=" + F(Size.Value));
            if (Exposure.HasValue) parts.Add("e=" + F(Exposure.Value));
            if (Shade.HasValue) parts.Add("s=" + F(Shade.Value));
            if (HatSize.HasValue) parts.Add("k=" + F(HatSize.Value));
            if (HatHeight.HasValue) parts.Add("y=" + F(HatHeight.Value));
            if (HideHat.HasValue) parts.Add("h=" + (HideHat.Value ? "1" : "0"));
            if (HideCape.HasValue) parts.Add("c=" + (HideCape.Value ? "1" : "0"));
            if (Expr != null && Expr.Count > 0)
            {
                var keys = new List<string>(Expr.Keys);
                keys.Sort(StringComparer.Ordinal);
                var items = new List<string>();
                foreach (var key in keys)
                    items.Add(Uri.EscapeDataString(key) + ":" + Expr[key].ToString(CultureInfo.InvariantCulture));
                parts.Add("x=" + string.Join(",", items));
            }
            return string.Join(";", parts);
        }

        public static AvatarSettings Decode(string s)
        {
            var res = new AvatarSettings();
            if (string.IsNullOrEmpty(s))
                return res;
            foreach (var part in s.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0)
                    continue;
                string k = part.Substring(0, eq).Trim(), v = part.Substring(eq + 1).Trim();
                switch (k)
                {
                    case "g": res.Size = P(v); break;
                    case "e": res.Exposure = P(v); break;
                    case "s": res.Shade = P(v); break;
                    case "k": res.HatSize = P(v); break;
                    case "y": res.HatHeight = P(v); break;
                    case "h": res.HideHat = B(v); break;
                    case "c": res.HideCape = B(v); break;
                    case "x":
                        res.Expr = new Dictionary<string, int>();
                        foreach (var item in v.Split(','))
                        {
                            int c = item.LastIndexOf(':');
                            if (c > 0 && int.TryParse(item.Substring(c + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                            {
                                try { res.Expr[Uri.UnescapeDataString(item.Substring(0, c))] = n; }
                                catch (Exception) { }
                            }
                        }
                        break;
                }
            }
            return res.Clamped();
        }

        /// <summary>File next to the VRM: {"scale": 1.1, "brightness": 0.7, "shading": 0.35, "hatScale": 0.45, "hatHeight": 1, "hideHat": true, "hideCape": false}. Old German keys (groesse, helligkeit, …) are still read.</summary>
        public static AvatarSettings FromJson(string json)
        {
            var res = new AvatarSettings();
            if (string.IsNullOrWhiteSpace(json))
                return res;
            JObject o;
            try { o = JObject.Parse(json); }
            catch (Exception) { return res; }
            // English keys; old German keys are still read
            JToken T(string key) => o[key] ?? o[ConfigCompat.OldSidecarKey(key)];
            res.Size = Num(T("scale"));
            res.Exposure = Num(T("brightness"));
            res.Shade = Num(T("shading"));
            res.HatSize = Num(T("hatScale"));
            res.HatHeight = Num(T("hatHeight"));
            res.HideHat = Bool(T("hideHat"));
            res.HideCape = Bool(T("hideCape"));
            if (o["expressions"] is JObject ex)
            {
                res.Expr = new Dictionary<string, int>();
                foreach (var p in ex.Properties())
                    if (p.Value.Type == JTokenType.Integer)
                        res.Expr[p.Name] = (int)p.Value;
            }
            return res.Clamped();
        }

        /// <summary>Path of the settings file for a VRM.</summary>
        public static string SidecarPath(string vrmPath)
        {
            int dot = vrmPath.LastIndexOf('.');
            int sep = Math.Max(vrmPath.LastIndexOf('/'), vrmPath.LastIndexOf('\\'));
            return (dot > sep ? vrmPath.Substring(0, dot) : vrmPath) + ".json";
        }

        /// <summary>At most MaxExpr entries, names up to 64 characters, values 0–255; null if empty.</summary>
        private static Dictionary<string, int> CleanExpr(Dictionary<string, int> e)
        {
            if (e == null)
                return null;
            var res = new Dictionary<string, int>();
            foreach (var kv in e)
                if (res.Count < MaxExpr && !string.IsNullOrEmpty(kv.Key) && kv.Key.Length <= 64 && kv.Value >= 0 && kv.Value <= 255)
                    res[kv.Key] = kv.Value;
            return res.Count > 0 ? res : null;
        }

        private static float Clamp(float v, float lo, float hi) => float.IsNaN(v) ? lo : Math.Max(lo, Math.Min(hi, v));
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static float? P(string v) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : (float?)null;
        private static bool? B(string v) => v == "1" ? true : v == "0" ? false : (bool?)null;
        private static float? Num(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (float)t : (float?)null;
        private static bool? Bool(JToken t) => t != null && t.Type == JTokenType.Boolean ? (bool)t : (bool?)null;
    }
}
