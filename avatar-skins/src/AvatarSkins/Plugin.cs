using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace AvatarSkins
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInProcess("PummelParty.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> Folder;
        internal static ConfigEntry<string> Assignment;
        internal static ConfigEntry<string> OwnFile;
        internal static ConfigEntry<string> LanguageCfg;
        /// <summary>Runtime switch (F8), not saved.</summary>
        internal static bool Active = true;
        internal static ConfigEntry<float> Size;
        internal static ConfigEntry<bool> HideHatCfg, HideCapeCfg;
        internal static ConfigEntry<string> ShaderMode;
        internal static ConfigEntry<KeyboardShortcut> ToggleKey, CycleKey;
        private string _toast;
        private float _toastUntil;
        internal static ConfigEntry<float> GlitterCfg, OutlineCfg, ExposureCfg, ShadeCfg;
        internal static ConfigEntry<string> FitCfg;
        internal static string FitMode => FitCfg?.Value ?? "head";
        internal static float GlitterFactor => GlitterCfg?.Value ?? 1f;
        internal static float OutlineFactor => OutlineCfg?.Value ?? 1f;
        internal static bool HideHat => HideHatCfg.Value;
        internal static bool HideCape => HideCapeCfg.Value;
        private Harmony _harmony;

        internal static string AvatarDir =>
            string.IsNullOrWhiteSpace(Folder.Value)
                ? Path.Combine(Path.Combine(Paths.BepInExRootPath, "data"), "avatar-skins")
                : Folder.Value;

        private void Awake()
        {
            Log = Logger;
            const string s = ConfigCompat.AvatarsSection;
            ConfigEntry<T> B<T>(string key, T def, string desc) => ConfigMigrator.Bind(Config, s, key, def, desc);
            Enabled = B("Enabled", true, "Show custom avatars.");
            Folder = B("Folder", "", "Folder with the .vrm files. Empty = BepInEx/data/avatar-skins in the game folder.");
            Assignment = B("Assignment", "",
                "Player → file, e.g. \"PlayerOne=Split.vrm; PlayerTwo=Other.vrm\". Without an entry <player name>.vrm is used.");
            OwnFile = B("OwnAvatar", "",
                "File for your own player, independent of your player name, e.g. \"Split.vrm\".");
            Size = B("Scale", 1.0f, "Factor on the automatic size (all avatars; per avatar: \"scale\" in <Name>.json).");
            FitCfg = B("FitTo", "head", "Automatic size: head = head as high as on the game figure, hips = hips as high.");
            HideHatCfg = B("HideHat", true, "Hide the game figure's hat while an avatar is shown (the hat is moved onto the avatar's head unless hidden).");
            HideCapeCfg = B("HideCape", false, "Hide the game figure's cape while an avatar is shown.");
            ShaderMode = B("Shader", "auto",
                "auto = toon shader from avatarskins.shaders (rim, matcap, emission, glitter, outline), else the game figure's shader; toon; game; Standard; or a shader name.");
            GlitterCfg = B("Glitter", 1.0f, "Factor on glitter brightness (toon shader). 0 = off.");
            OutlineCfg = B("Outline", 1.0f, "Factor on outline width (toon shader). 0 = off.");
            ExposureCfg = B("Brightness", 0.65f, "Toon shader brightness (1 = full light, lower = darker).");
            ShadeCfg = B("Shading", 0.35f, "Shading towards the light direction: 0 = flat, 1 = full shadow side.");
            ToonShader.ApplyGlobals(ExposureCfg.Value, ShadeCfg.Value);
            ExposureCfg.SettingChanged += (_, __) => ToonShader.ApplyGlobals(ExposureCfg.Value, ShadeCfg.Value);
            ShadeCfg.SettingChanged += (_, __) => ToonShader.ApplyGlobals(ExposureCfg.Value, ShadeCfg.Value);
            ToggleKey = B("ToggleKey", new KeyboardShortcut(KeyCode.F8), "Temporarily switch avatars on/off (only for you, not saved).");
            CycleKey = B("CycleKey", new KeyboardShortcut(KeyCode.F7),
                "Cycle your own avatar (all files in the folder, then the default figure). Saved as OwnAvatar.");
            LanguageCfg = B("Language", "auto", "Language of in-game texts: auto (system language), en, de.");
            Loc.Language = Loc.Resolve(LanguageCfg.Value, Application.systemLanguage.ToString());
            LanguageCfg.SettingChanged += (_, __) => Loc.Language = Loc.Resolve(LanguageCfg.Value, Application.systemLanguage.ToString());
            Active = Enabled.Value;
            MaterialFactory.Mode = ShaderMode.Value.Trim().ToLowerInvariant() == "standard" ? "Standard" : ShaderMode.Value.Trim();
            if (MaterialFactory.Mode.Equals("auto", StringComparison.OrdinalIgnoreCase)) MaterialFactory.Mode = "auto";
            if (MaterialFactory.Mode.Equals("game", StringComparison.OrdinalIgnoreCase) || MaterialFactory.Mode.Equals("spiel", StringComparison.OrdinalIgnoreCase)) MaterialFactory.Mode = "game";
            if (MaterialFactory.Mode.Equals("toon", StringComparison.OrdinalIgnoreCase)) MaterialFactory.Mode = "toon";
            ToonShader.Load(Path.GetDirectoryName(Info.Location), AvatarDir);

            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            _harmony.PatchAll(typeof(Patches));
            Application.onBeforeRender += AvatarDriver.ApplyAll;
            Directory.CreateDirectory(AvatarDir);
            AvatarSync.BindConfig(Config);
            bool sync = ConfigMigrator.Bind(Config, ConfigCompat.SyncSection, "Enabled", true, "Share avatars with other players (Steam, only players with this mod).").Value;
            ConfigMigrator.RemoveObsolete(Config);
            if (sync)
                gameObject.AddComponent<AvatarSync>();
            var files = Directory.GetFiles(AvatarDir).Select(Path.GetFileName).Where(f => f.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)).ToArray();
            Logger.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded. Folder: {AvatarDir}, files: {string.Join(", ", files)}");
        }

        private void Update()
        {
            if (CycleKey.Value.IsDown())
                CycleOwn();
            if (ToggleKey.Value.IsDown())
            {
                Active = !Active;
                Logger.LogInfo("avatars " + (Active ? "on" : "off") + $" ({AvatarDriver.All.Count} shown)");
                if (!Active)
                {
                    foreach (var d in AvatarDriver.All.ToArray())
                        if (d != null)
                        { d.Release(); Destroy(d.gameObject); }
                }
                else
                {
                    Patches.RefreshAll();
                }
            }
        }

        private void CycleOwn()
        {
            string[] files = Directory.Exists(AvatarDir) ? Directory.GetFiles(AvatarDir).Select(Path.GetFileName).ToArray() : new string[0];
            string next = AvatarCycle.Next(files, OwnFile.Value);
            OwnFile.Value = next; // BepInEx saves the config right away
            string label = next.Length > 0 ? Path.GetFileNameWithoutExtension(next) : Loc.T("Default figure");
            Logger.LogInfo("own avatar: " + label);
            _toast = Loc.F("Avatar: {0}", label);
            _toastUntil = Time.realtimeSinceStartup + 2.5f;
            if (Active)
                Patches.RefreshAll();
        }

        private void OnGUI()
        {
            if (_toast == null || Time.realtimeSinceStartup > _toastUntil)
                return;
            var style = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width / 2f - 200, 40, 400, 44), _toast, style);
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= AvatarDriver.ApplyAll;
            _harmony?.UnpatchSelf();
        }
    }
}
