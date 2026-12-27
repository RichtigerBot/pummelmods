using System.Collections.Generic;
using BepInEx.Configuration;
using System.Reflection;

namespace AvatarSkins
{
    /// <summary>
    /// Binds config entries under their English names and takes over the value of the old German
    /// key once (see <see cref="ConfigCompat"/>). BepInEx keeps unknown keys as "orphaned entries";
    /// they are read via reflection, copied and removed so the file only holds the new names.
    /// </summary>
    internal static class ConfigMigrator
    {
        private static Dictionary<ConfigDefinition, string> Orphans(ConfigFile cfg)
            => typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(cfg, null) as Dictionary<ConfigDefinition, string>;

        public static ConfigEntry<T> Bind<T>(ConfigFile cfg, string section, string key, T def, string desc)
        {
            string old = null;
            var r = ConfigCompat.Find(section, key);
            var orph = Orphans(cfg);
            if (r != null && orph != null && !(r.Value.OldSection == section && r.Value.OldKey == key))
            {
                var oldDef = new ConfigDefinition(r.Value.OldSection, r.Value.OldKey);
                if (orph.TryGetValue(oldDef, out var v))
                {
                    orph.Remove(oldDef);
                    if (!orph.ContainsKey(new ConfigDefinition(section, key)))
                        old = v;
                }
            }
            var e = cfg.Bind(section, key, def, new ConfigDescription(desc, null, MenuTexts.Tags(section, key)));
            if (old != null)
            {
                e.SetSerializedValue(ConfigCompat.MapValue(key, old));
                Plugin.Log.LogInfo($"Config: [{r.Value.OldSection}] {r.Value.OldKey} → [{section}] {key} = {e.GetSerializedValue()}");
                cfg.Save();
            }
            return e;
        }

        /// <summary>Removes keys that no longer exist.</summary>
        public static void RemoveObsolete(ConfigFile cfg)
        {
            var orph = Orphans(cfg);
            if (orph == null)
                return;
            bool changed = false;
            foreach (var kv in ConfigCompat.Obsolete)
                changed |= orph.Remove(new ConfigDefinition(kv.Key, kv.Value));
            if (changed)
                cfg.Save();
        }
    }
}
