using System;
using System.Collections;
using System.Collections.Generic;

namespace ModMenue.Logic
{
    public enum ItemKind { Header, Info, Button, Toggle, Choice }

    /// <summary>
    /// An entry another mod reports through <c>ModMenuItems()</c>. Interface without a shared DLL:
    /// every mod returns <c>IDictionary&lt;string, object&gt;</c> with these keys (case does not matter):
    /// Kind ("Header" | "Info" | "Button" | "Toggle" | "Choice"), Section, Label (string or Func&lt;string&gt;),
    /// Detail, Key, Blocked (Func&lt;string&gt;: null = available, otherwise the reason), Run (Action),
    /// Get (Func&lt;bool&gt; or Func&lt;int&gt;), Set (Action&lt;bool&gt; or Action&lt;int&gt;), Options (string[]).
    /// </summary>
    public sealed class ItemSpec
    {
        public ItemKind Kind;
        public string Section;
        public Func<string> Label;
        public string Detail;
        public string Key;
        public Func<string> Blocked;
        public Action Run;
        public Func<bool> GetBool;
        public Action<bool> SetBool;
        public Func<int> GetInt;
        public Action<int> SetInt;
        public string[] Options;

        /// <summary>Reads a reported entry. Unusable entries: null and the reason in <paramref name="error"/>.</summary>
        public static ItemSpec Parse(object raw, out string error)
        {
            error = null;
            if (!(raw is IDictionary dict))
            {
                error = "not an IDictionary";
                return null;
            }
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry e in dict)
                if (e.Key is string k)
                    d[k] = e.Value;

            var spec = new ItemSpec();
            string kind = Get(d, "Kind") as string ?? "Button";
            if (!Enum.TryParse(kind, true, out spec.Kind))
            {
                error = "unknown kind '" + kind + "'";
                return null;
            }
            object label = Get(d, "Label");
            if (label is Func<string> lf)
                spec.Label = lf;
            else if (label != null)
            {
                string s = label.ToString();
                spec.Label = () => s;
            }
            else
            {
                error = "Label missing";
                return null;
            }
            spec.Section = Get(d, "Section") as string;
            spec.Detail = Get(d, "Detail") as string;
            spec.Key = Get(d, "Key") as string;
            spec.Blocked = Get(d, "Blocked") as Func<string>;

            switch (spec.Kind)
            {
                case ItemKind.Button:
                    spec.Run = Get(d, "Run") as Action;
                    if (spec.Run == null)
                        error = "Button without Run";
                    break;
                case ItemKind.Toggle:
                    spec.GetBool = Get(d, "Get") as Func<bool>;
                    spec.SetBool = Get(d, "Set") as Action<bool>;
                    if (spec.GetBool == null || spec.SetBool == null)
                        error = "Toggle needs Get (Func<bool>) and Set (Action<bool>)";
                    break;
                case ItemKind.Choice:
                    spec.GetInt = Get(d, "Get") as Func<int>;
                    spec.SetInt = Get(d, "Set") as Action<int>;
                    spec.Options = Get(d, "Options") as string[];
                    if (spec.GetInt == null || spec.SetInt == null || spec.Options == null || spec.Options.Length == 0)
                        error = "Choice needs Get (Func<int>), Set (Action<int>) and Options (string[])";
                    break;
            }
            return error == null ? spec : null;
        }

        /// <summary>Next index of a choice, wrapping around.</summary>
        public static int Cycle(int current, int dir, int count)
        {
            if (count <= 0)
                return 0;
            int i = (current + dir) % count;
            return i < 0 ? i + count : i;
        }

        private static object Get(Dictionary<string, object> d, string key) => d.TryGetValue(key, out object v) ? v : null;
    }
}
