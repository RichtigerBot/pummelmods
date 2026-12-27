using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using ModMenue.Logic;

namespace ModMenue
{
    /// <summary>Text = only in the config file, never becomes a row.</summary>
    internal enum RowKind { Header, Info, Button, Toggle, Choice, Number, Key, Text }

    /// <summary>One row in the menu, whether from a config or reported by a mod.</summary>
    internal sealed class Row
    {
        public RowKind Kind;
        public string Id;
        public Func<string> Label;
        public string Detail;
        public string KeyHint;
        public Func<string> Blocked;
        /// <summary>Shown on the right (value).</summary>
        public Func<string> Value;
        /// <summary>Enter/A/click.</summary>
        public Action Activate;
        /// <summary>← → (dir -1/+1).</summary>
        public Action<int> Adjust;
        public Func<bool> On;
        public Func<float?> Fraction;
        public ConfigEntryBase Entry;
        public List<string> Conflicts;

        public bool Selectable => Kind != RowKind.Header && Kind != RowKind.Info;

        public string BlockedReason()
        {
            try
            {
                return Blocked?.Invoke();
            }
            catch (Exception e)
            {
                return string.Format(Lang.T("Error", Pages.CurrentLang), e.Message);
            }
        }

        public string SafeLabel()
        {
            try
            {
                return Label?.Invoke() ?? "";
            }
            catch (Exception e)
            {
                return string.Format(Lang.T("Error", Pages.CurrentLang), e.Message);
            }
        }
    }

    internal sealed class Page
    {
        public string Guid;
        public IconKind Icon;
        public string Title;
        public string Version;
        public UnityEngine.Color Color;
        public readonly List<Row> Rows = new List<Row>();
    }

    /// <summary>Build pages from all loaded plugins: reported entries at the top, below them the config by sections.</summary>
    internal static class Pages
    {
        public const string HideTag = "ModMenu.Hide";

        private static readonly string[] Order =
        {
            "hosttools.pummelparty", "minigameskip.pummelparty", "avatarskins.pummelparty", "gametracking.pummelparty",
        };

        internal static string CurrentLang => _lang;
        private static string _lang = "de";

        public static List<Page> Build(string lang)
        {
            _lang = lang;
            var plugins = Chainloader.PluginInfos.Values
                .Where(p => p?.Instance != null)
                .OrderBy(p => Rank(p.Metadata.GUID))
                .ThenBy(p => p.Metadata.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var pages = new List<Page>();
            foreach (PluginInfo info in plugins)
            {
                var page = new Page
                {
                    Guid = info.Metadata.GUID,
                    Title = NameFormat.PluginTitle(info.Metadata.Name),
                    Version = info.Metadata.Version?.ToString(),
                    Icon = Icons.ForPlugin(info.Metadata.GUID),
                    Color = Style.ColorOf(info.Metadata.GUID),
                };
                AddItems(page, info.Instance);
                AddConfig(page, info.Instance.Config);
                var merged = SectionMerge.Apply(page.Rows, r => r.Kind == RowKind.Header ? r.SafeLabel() : null);
                page.Rows.Clear();
                page.Rows.AddRange(merged);
                if (page.Rows.Count == 0)
                    continue;
                pages.Add(page);
            }
            MarkConflicts(pages);
            return pages;
        }

        private static int Rank(string guid)
        {
            if (guid == MyPluginInfo.PLUGIN_GUID)
                return 1000; // the menu itself last
            int i = Array.IndexOf(Order, guid);
            return i >= 0 ? i : 100;
        }

        // ---------- entries reported by mods ----------

        private static void AddItems(Page page, BaseUnityPlugin plugin)
        {
            MethodInfo m = plugin.GetType().GetMethod("ModMenuItems",
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (m == null)
                return;
            IEnumerable items;
            try
            {
                items = m.Invoke(m.IsStatic ? null : plugin, null) as IEnumerable;
            }
            catch (Exception e)
            {
                Plugin.LogOnce("items:" + page.Guid, $"{page.Title}: ModMenuItems failed: {e.InnerException ?? e}");
                string failed = Lang.T("ItemsFailed", _lang);
                page.Rows.Add(new Row { Kind = RowKind.Info, Label = () => failed });
                return;
            }
            if (items == null)
                return;
            string section = null;
            int n = 0;
            foreach (object raw in items)
            {
                ItemSpec spec = ItemSpec.Parse(raw, out string error);
                if (spec == null)
                {
                    Plugin.LogOnce($"item:{page.Guid}:{n}", $"{page.Title}: entry {n} skipped: {error}");
                    n++;
                    continue;
                }
                if (spec.Section != null && spec.Section != section)
                {
                    section = spec.Section;
                    string s = section;
                    page.Rows.Add(new Row { Kind = RowKind.Header, Label = () => s });
                }
                page.Rows.Add(FromSpec(spec, page.Guid + "#" + n));
                n++;
            }
        }

        private static Row FromSpec(ItemSpec spec, string id)
        {
            var row = new Row
            {
                Id = id,
                Label = spec.Label,
                Detail = spec.Detail,
                KeyHint = spec.Key,
                Blocked = spec.Blocked,
            };
            switch (spec.Kind)
            {
                case ItemKind.Header:
                    row.Kind = RowKind.Header;
                    break;
                case ItemKind.Info:
                    row.Kind = RowKind.Info;
                    break;
                case ItemKind.Button:
                    row.Kind = RowKind.Button;
                    row.Activate = spec.Run;
                    break;
                case ItemKind.Toggle:
                    row.Kind = RowKind.Toggle;
                    row.On = spec.GetBool;
                    row.Activate = () => spec.SetBool(!spec.GetBool());
                    row.Adjust = _ => row.Activate();
                    break;
                case ItemKind.Choice:
                    row.Kind = RowKind.Choice;
                    row.Value = () =>
                    {
                        int i = spec.GetInt();
                        return i >= 0 && i < spec.Options.Length ? spec.Options[i] : "?";
                    };
                    row.Adjust = dir => spec.SetInt(ItemSpec.Cycle(spec.GetInt(), dir, spec.Options.Length));
                    row.Activate = () => row.Adjust(1);
                    break;
            }
            return row;
        }

        // ---------- Config ----------

        private static void AddConfig(Page page, ConfigFile config)
        {
            if (config == null)
                return;
            var entries = new List<ConfigEntryBase>();
            foreach (ConfigDefinition def in config.Keys)
            {
                ConfigEntryBase e = config[def];
                if (e != null && !HasTag(e, HideTag))
                    entries.Add(e);
            }
            // Texts can only be changed in the file. Only their names are listed at the end: no value, it may be a token.
            List<string> fileOnly = entries.Where(e => KindOf(e) == RowKind.Text).Select(LabelOf).ToList();
            entries.RemoveAll(e => KindOf(e) == RowKind.Text);
            // sections in order of first appearance, SectionMerge moves "Debug" to the end
            foreach (string section in entries.Select(e => e.Definition.Section).Distinct().ToList())
            {
                List<ConfigEntryBase> own = entries.Where(x => x.Definition.Section == section).ToList();
                string title = own.Select(SectionOf).FirstOrDefault(t => t != null) ?? NameFormat.Humanize(section);
                // an entry may name its own section; without a tag it stays in that of the entry before it
                string current = null;
                foreach (ConfigEntryBase e in own)
                {
                    string wanted = SectionOf(e) ?? current ?? title;
                    if (wanted != current)
                    {
                        current = wanted;
                        page.Rows.Add(new Row { Kind = RowKind.Header, Label = () => wanted });
                    }
                    page.Rows.Add(FromEntry(e, page.Guid));
                }
            }
            if (fileOnly.Count == 0)
                return;
            string head = Lang.T("FileOnlyTitle", _lang), names = string.Join(", ", fileOnly);
            page.Rows.Add(new Row { Kind = RowKind.Header, Label = () => head });
            page.Rows.Add(new Row { Kind = RowKind.Info, Label = () => names });
        }

        private static string SectionOf(ConfigEntryBase e) => Lang.FromTags(e.Description?.Tags, "Section", _lang);

        private static bool HasTag(ConfigEntryBase e, string tag)
        {
            object[] tags = e.Description?.Tags;
            return tags != null && tags.Any(t => t is string s && s.Equals(tag, StringComparison.OrdinalIgnoreCase));
        }

        private static string LabelOf(ConfigEntryBase e) =>
            Lang.FromTags(e.Description?.Tags, "Label", _lang) ?? NameFormat.Humanize(e.Definition.Key);

        private static string DetailOf(ConfigEntryBase e) =>
            Lang.FromTags(e.Description?.Tags, "Detail", _lang) ?? e.Description?.Description;

        private static RowKind KindOf(ConfigEntryBase e)
        {
            Type t = e.SettingType;
            if (t == typeof(bool))
                return RowKind.Toggle;
            if (t == typeof(KeyboardShortcut))
                return RowKind.Key;
            if (t.IsEnum && !t.IsDefined(typeof(FlagsAttribute), false))
                return RowKind.Choice;
            if (e.Description?.AcceptableValues is AcceptableValueBase a && ListValues(a) is Array list && list.Length > 0)
                return RowKind.Choice;
            return IsNumber(t) ? RowKind.Number : RowKind.Text;
        }

        private static Row FromEntry(ConfigEntryBase e, string guid)
        {
            string label = LabelOf(e);
            var row = new Row
            {
                Id = guid + "/" + e.Definition.Section + "/" + e.Definition.Key,
                Label = () => label,
                Detail = DetailOf(e),
                Entry = e,
                Kind = KindOf(e),
            };
            Type t = e.SettingType;
            AcceptableValueBase acceptable = e.Description?.AcceptableValues;

            if (row.Kind == RowKind.Toggle)
            {
                row.On = () => (bool)e.BoxedValue;
                row.Activate = () => e.BoxedValue = !(bool)e.BoxedValue;
                row.Adjust = _ => row.Activate();
            }
            else if (row.Kind == RowKind.Key)
            {
                row.Value = () => KeyText((KeyboardShortcut)e.BoxedValue);
                // Activate: capture a key (done by the view)
            }
            else if (row.Kind == RowKind.Choice && t.IsEnum)
            {
                Array values = Enum.GetValues(t);
                row.Value = () => NameFormat.Humanize(e.BoxedValue.ToString());
                row.Adjust = dir =>
                {
                    int i = Array.IndexOf(values, e.BoxedValue);
                    e.BoxedValue = values.GetValue(ItemSpec.Cycle(i, dir, values.Length));
                };
                row.Activate = () => row.Adjust(1);
            }
            else if (row.Kind == RowKind.Choice)
            {
                Array list = ListValues(acceptable);
                row.Value = () => Convert.ToString(e.BoxedValue, System.Globalization.CultureInfo.InvariantCulture);
                row.Adjust = dir =>
                {
                    int i = Array.IndexOf(list, e.BoxedValue);
                    e.BoxedValue = list.GetValue(ItemSpec.Cycle(i, dir, list.Length));
                };
                row.Activate = () => row.Adjust(1);
            }
            else
            {
                bool isInt = t != typeof(float) && t != typeof(double) && t != typeof(decimal);
                double? min = null, max = null;
                if (acceptable != null)
                {
                    min = ToDouble(Prop(acceptable, "MinValue"));
                    max = ToDouble(Prop(acceptable, "MaxValue"));
                }
                row.Value = () => NameFormat.Number(ToDouble(e.BoxedValue) ?? 0, isInt);
                row.Fraction = () => NumberStep.Fraction(ToDouble(e.BoxedValue) ?? 0, min, max);
                row.Adjust = dir =>
                {
                    double v = NumberStep.Apply(ToDouble(e.BoxedValue) ?? 0, dir, min, max, isInt);
                    e.BoxedValue = Convert.ChangeType(v, t, System.Globalization.CultureInfo.InvariantCulture);
                };
            }
            return row;
        }

        public static string KeyText(KeyboardShortcut k)
        {
            if (k.MainKey == UnityEngine.KeyCode.None)
                return "–";
            var parts = k.Modifiers.Select(KeyName).ToList();
            parts.Add(KeyName(k.MainKey));
            return string.Join(" + ", parts);
        }

        public static string KeyName(UnityEngine.KeyCode k)
        {
            switch (k)
            {
                case UnityEngine.KeyCode.LeftControl:
                case UnityEngine.KeyCode.RightControl: return Lang.T("Ctrl", _lang);
                case UnityEngine.KeyCode.LeftShift:
                case UnityEngine.KeyCode.RightShift: return Lang.T("Shift", _lang);
                case UnityEngine.KeyCode.LeftAlt: return "Alt";
                case UnityEngine.KeyCode.RightAlt: return "AltGr";
                case UnityEngine.KeyCode.Return: return "Enter";
                case UnityEngine.KeyCode.Escape: return "Esc";
                case UnityEngine.KeyCode.Space: return Lang.T("Space", _lang);
                default:
                    string s = k.ToString();
                    return s.StartsWith("Alpha") ? s.Substring(5) : s;
            }
        }

        private static Array ListValues(AcceptableValueBase a)
        {
            Type t = a.GetType();
            if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(AcceptableValueList<>))
                return null;
            return Prop(a, "AcceptableValues") as Array;
        }

        private static object Prop(object o, string name) =>
            o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(o, null);

        private static bool IsNumber(Type t) =>
            t == typeof(int) || t == typeof(float) || t == typeof(double) || t == typeof(long) || t == typeof(short)
            || t == typeof(byte) || t == typeof(uint) || t == typeof(ushort) || t == typeof(ulong) || t == typeof(sbyte)
            || t == typeof(decimal);

        private static double? ToDouble(object o)
        {
            if (o == null)
                return null;
            try
            {
                return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---------- keys used twice ----------

        /// <summary>All keys of all pages: (Id, key, "Mod: entry").</summary>
        public static List<(string Id, string Key, string Name)> AllKeys(List<Page> pages)
        {
            var keys = new List<(string, string, string)>();
            foreach (Page p in pages)
                foreach (Row r in p.Rows)
                    if (r.Kind == RowKind.Key && r.Entry != null)
                        keys.Add((r.Id, ((KeyboardShortcut)r.Entry.BoxedValue).ToString(), p.Title + ": " + r.SafeLabel()));
            return keys;
        }

        private static void MarkConflicts(List<Page> pages)
        {
            var rows = new Dictionary<string, Row>();
            foreach (Page p in pages)
                foreach (Row r in p.Rows)
                    if (r.Kind == RowKind.Key && r.Entry != null)
                        rows[r.Id] = r;
            Dictionary<string, List<string>> conflicts = KeyConflicts.Find(AllKeys(pages));
            foreach (Row r in rows.Values)
                r.Conflicts = conflicts.TryGetValue(r.Id, out var list) ? list : null;
        }

        /// <summary>Re-check after a key was changed.</summary>
        public static void RefreshConflicts(List<Page> pages) => MarkConflicts(pages);
    }
}
