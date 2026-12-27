using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>
    /// Old German config names → new English names. Old configs keep working: on start the
    /// old value is copied to the new key once and the old key is removed from the file.
    /// </summary>
    public static class ConfigCompat
    {
        public struct Rename
        {
            public string OldSection, OldKey, Section, Key;
            public Rename(string os, string ok, string s, string k) { OldSection = os; OldKey = ok; Section = s; Key = k; }
        }

        public const string AvatarsSection = "Avatars";
        public const string SyncSection = "Sync";

        public static readonly Rename[] Renames =
        {
            new Rename("Avatare", "Aktiv", AvatarsSection, "Enabled"),
            new Rename("Avatare", "Ordner", AvatarsSection, "Folder"),
            new Rename("Avatare", "Zuordnung", AvatarsSection, "Assignment"),
            new Rename("Avatare", "Eigener", AvatarsSection, "OwnAvatar"),
            new Rename("Avatare", "Groesse", AvatarsSection, "Scale"),
            new Rename("Avatare", "Massstab", AvatarsSection, "FitTo"),
            new Rename("Avatare", "HutAusblenden", AvatarsSection, "HideHat"),
            new Rename("Avatare", "UmhangAusblenden", AvatarsSection, "HideCape"),
            new Rename("Avatare", "Shader", AvatarsSection, "Shader"),
            new Rename("Avatare", "Glitzer", AvatarsSection, "Glitter"),
            new Rename("Avatare", "Umriss", AvatarsSection, "Outline"),
            new Rename("Avatare", "Helligkeit", AvatarsSection, "Brightness"),
            new Rename("Avatare", "Schatten", AvatarsSection, "Shading"),
            new Rename("Avatare", "Taste", AvatarsSection, "ToggleKey"),
            new Rename("Avatare", "WechselTaste", AvatarsSection, "CycleKey"),
            new Rename("Sync", "Aktiv", SyncSection, "Enabled"),
            new Rename("Sync", "MaxMB", SyncSection, "MaxMB"),
            new Rename("Sync", "MaxDreiecke", SyncSection, "MaxTriangles"),
            new Rename("Sync", "Geteilt", SyncSection, "Shared"),
            new Rename("Sync", "FreigabeTaste", SyncSection, "ApproveKey"),
            new Rename("Sync", "AblehnenTaste", SyncSection, "RejectKey"),
            new Rename("Sync", "AenderungenInPartie", SyncSection, "AllowChangesInMatch"),
            new Rename("Sync", "VorschauVorFreigabe", SyncSection, "PreviewBeforeApproval"),
            new Rename("Sync", "VertrauteSteamIDs", SyncSection, "TrustedSteamIDs"),
            new Rename("Sync", "StatusTaste", SyncSection, "StatusKey"),
            new Rename(AvatarsSection, "RadialKey", AvatarsSection, "RadialMenuKey"), // 0.8.2: default R → F
        };

        /// <summary>Old keys that no longer exist at all (removed from the file).</summary>
        public static readonly KeyValuePair<string, string>[] Obsolete =
        {
            new KeyValuePair<string, string>("Avatare", "Wechseln"),
            new KeyValuePair<string, string>("Sync", "SteamProbe"),
            new KeyValuePair<string, string>("Debug", "PerfLogSeconds"), // 0.8.0: 10 for everyone, now "PerfLogEvery" = 0
        };

        public static Rename? Find(string section, string key)
        {
            foreach (var r in Renames)
                if (r.Section == section && r.Key == key)
                    return r;
            return null;
        }

        /// <summary>Translates old German option values (kopf/huefte, spiel) to the new English ones.</summary>
        public static string MapValue(string newKey, string value)
        {
            string v = (value ?? "").Trim();
            string l = v.ToLowerInvariant();
            switch (newKey)
            {
                case "FitTo":
                    return l == "kopf" ? "head" : l.StartsWith("hü") || l.StartsWith("hue") ? "hips" : v;
                case "Shader":
                    return l == "spiel" ? "game" : v;
                case "RadialMenuKey": // the old default R is the game's "View Map"; a key chosen on purpose stays
                    return l == "r" ? "F" : v;
            }
            return value;
        }

        /// <summary>Per-avatar JSON next to the VRM: English key and old German key (still read).</summary>
        public static readonly KeyValuePair<string, string>[] SidecarKeys =
        {
            new KeyValuePair<string, string>("scale", "groesse"),
            new KeyValuePair<string, string>("brightness", "helligkeit"),
            new KeyValuePair<string, string>("shading", "schatten"),
            new KeyValuePair<string, string>("hatScale", "hutGroesse"),
            new KeyValuePair<string, string>("hatHeight", "hutHoehe"),
            new KeyValuePair<string, string>("hideHat", "hutAusblenden"),
            new KeyValuePair<string, string>("hideCape", "umhangAusblenden"),
        };

        public static string OldSidecarKey(string key)
        {
            foreach (var kv in SidecarKeys)
                if (kv.Key == key)
                    return kv.Value;
            return null;
        }

        /// <summary>Approval lists: new file name → old file name (renamed on start if only the old one exists).</summary>
        public const string ApprovedFile = "approved.txt", OldApprovedFile = "freigaben.txt";
        public const string RejectedFile = "rejected.txt", OldRejectedFile = "abgelehnt.txt";
    }
}
