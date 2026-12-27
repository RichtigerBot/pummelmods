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
        internal static ConfigEntry<bool> Enabled, AutoLoadout;
        internal static ConfigEntry<string> VrchatDataCfg;
        internal static ConfigEntry<string> Folder;
        internal static ConfigEntry<string> Assignment;
        internal static ConfigEntry<string> OwnFile;
        internal static ConfigEntry<string> LanguageCfg;
        /// <summary>Runtime switch (F8), not saved.</summary>
        internal static bool Active = true;
        /// <summary>Raised when a config value changes that the avatars were built with; drivers then rebuild.</summary>
        internal static int ConfigVersion;
        private static ConfigReaction _pending = ConfigReaction.None;
        private static float _pendingAt;
        private static bool _pendingActive;
        internal static ConfigEntry<float> Size;
        internal static ConfigEntry<bool> HideHatCfg, HideCapeCfg, HideExtrasCfg, PreciseBoundsCfg;
        internal static bool PreciseBounds => PreciseBoundsCfg?.Value ?? false;
        internal static ConfigEntry<bool> CastShadowsCfg, ExtraLightsCfg;
        /// <summary>Bumped when a render option changes; drivers re-apply shadows/passes.</summary>
        internal static int RenderOptionsVersion = 1;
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
        internal static bool HideExtras => HideExtrasCfg.Value;
        private Harmony _harmony;

        internal static string AvatarDir =>
            string.IsNullOrWhiteSpace(Folder.Value)
                ? Path.Combine(Path.Combine(Paths.BepInExRootPath, "data"), "avatar-skins")
                : Folder.Value;

        /// <summary>Entries for the mod menu (modmenue.pummelparty, found by reflection; see ../mod-menue/README.md).</summary>
        public System.Collections.IEnumerable ModMenuItems() => ExpressionMenu.Items();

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
            VrchatDataCfg = B("VRChatData", "", "Folder LocalAvatarData of VRChat for \"Import VRChat settings\". Empty = search the usual places (Windows, Proton).");
            AutoLoadout = B("AutoLoadout", true, "On joining a lobby, put the game's first loadout (preset A) on your slot. If its colour is taken, your colour from joining stays.");
            HideExtrasCfg = B("HideExtras", true,
                "Hide the game figure's body extra cosmetic (sits on a figure bone, mostly the hips, and would float next to the avatar).");
            PreciseBoundsCfg = B("PreciseBounds", false,
                "Recompute the avatar bounds every frame (old behaviour, costs a lot of CPU with large avatars). Off = measured once, kept fixed.");
            CastShadowsCfg = B("CastShadows", true,
                "Avatars cast shadows. Each shadow-casting light draws every avatar again (point lights 6 times): off = faster with many avatars.");
            ExtraLightsCfg = B("ExtraLights", true,
                "Toon shader: additional lights (lamps, effects) light the avatar in an extra pass per light. Off = only the main light, faster.");
            CastShadowsCfg.SettingChanged += (_, __) => RenderOptionsVersion++;
            ExtraLightsCfg.SettingChanged += (_, __) => RenderOptionsVersion++;
            ShaderMode = B("Shader", "auto",
                "auto = toon shader from avatarskins.shaders (rim, matcap, emission, glitter, outline), else the game figure's shader; toon; game; Standard; or a shader name.");
            GlitterCfg = B("Glitter", 1.0f, "Factor on glitter brightness (toon shader). 0 = off.");
            OutlineCfg = B("Outline", 1.0f, "Factor on outline width (toon shader). 0 = off (the outline pass is skipped, faster).");
            OutlineCfg.SettingChanged += (_, __) => RenderOptionsVersion++;
            ExposureCfg = B("Brightness", 0.65f, "Toon shader brightness (1 = full light, lower = darker).");
            ShadeCfg = B("Shading", 0.35f, "Shading towards the light direction: 0 = flat, 1 = full shadow side. Materials with their own shading (Poiyomi ramp/toon/realistic) reach full strength from 0.5.");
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
            // values changed while the game runs (mod menu, config editors) take effect at once
            Config.SettingChanged += (_, e) =>
            {
                if (e.ChangedSetting.Definition.Section != s)
                    return;
                var r = ConfigReactions.Of(e.ChangedSetting.Definition.Key);
                if (r == ConfigReaction.None)
                    return;
                if (r == ConfigReaction.Active)
                    _pendingActive = true;
                else if (r > _pending)
                    _pending = r;
                _pendingAt = Time.realtimeSinceStartup + 0.3f; // sliders: once after the last change
            };
            MaterialFactory.Mode = ShaderModeOf(ShaderMode.Value);
            ToonShader.Load(Path.GetDirectoryName(Info.Location), AvatarDir);

            _harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            _harmony.PatchAll(typeof(Patches));
            _harmony.PatchAll(typeof(LobbyPresetPatch));
            Application.onBeforeRender += AvatarDriver.ApplyAll;
            Directory.CreateDirectory(AvatarDir);
            AvatarSync.BindConfig(Config);
            bool sync = ConfigMigrator.Bind(Config, ConfigCompat.SyncSection, "Enabled", true, "Share avatars with other players (Steam, only players with this mod).").Value;
            ConfigMigrator.RemoveObsolete(Config);
            Updater.BindConfig(Config);
            gameObject.AddComponent<Updater>();
            PerfMonitor.BindConfig(Config);
            gameObject.AddComponent<PerfMonitor>();
            ExpressionRadial.BindConfig(Config);
            gameObject.AddComponent<ExpressionRadial>();
            EmoteWheel.BindConfig(Config); // task 030
            gameObject.AddComponent<EmotePlayer>();
            gameObject.AddComponent<EmoteWheel>();
            PerfRecorder.BindConfig(Config);
            gameObject.AddComponent<PerfRecorder>();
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
                SetActive(!Active);
            if ((_pending != ConfigReaction.None || _pendingActive) && Time.realtimeSinceStartup >= _pendingAt)
            {
                var r = _pending;
                bool active = _pendingActive;
                _pending = ConfigReaction.None;
                _pendingActive = false;
                if (active && Enabled.Value != Active)
                    SetActive(Enabled.Value);
                if (r != ConfigReaction.None)
                    ApplyConfigChange(r);
            }
        }

        private void ApplyConfigChange(ConfigReaction r)
        {
            Logger.LogInfo("config changed: " + r);
            if (r == ConfigReaction.Reload)
            {
                MaterialFactory.Mode = ShaderModeOf(ShaderMode.Value);
                foreach (var d in AvatarDriver.All.ToArray())
                    if (d != null)
                    { d.Release(); Destroy(d.gameObject); }
                AvatarLibrary.Clear();
            }
            ConfigVersion++;
            if (Active)
                Patches.RefreshAll();
        }

        private void SetActive(bool on)
        {
            Active = on;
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

        private static string ShaderModeOf(string v)
        {
            v = (v ?? "").Trim();
            if (v.Equals("standard", StringComparison.OrdinalIgnoreCase)) return "Standard";
            if (v.Equals("auto", StringComparison.OrdinalIgnoreCase)) return "auto";
            if (v.Equals("game", StringComparison.OrdinalIgnoreCase) || v.Equals("spiel", StringComparison.OrdinalIgnoreCase)) return "game";
            if (v.Equals("toon", StringComparison.OrdinalIgnoreCase)) return "toon";
            return v;
        }

        private void CycleOwn()
        {
            string[] files = Directory.Exists(AvatarDir) ? Directory.GetFiles(AvatarDir).Select(Path.GetFileName).ToArray() : new string[0];
            string next = AvatarCycle.Next(files, OwnFile.Value);
            OwnFile.Value = next; // BepInEx saves the config right away
            string label = next.Length > 0 ? Path.GetFileNameWithoutExtension(next) : Loc.T("Default figure");
            Logger.LogInfo("own avatar: " + label);
            string note = Loc.F("Avatar: {0}", label);
            if (!Notice.Show(note))
            {
                _toast = note;
                _toastUntil = Time.realtimeSinceStartup + 2.5f;
            }
            if (Active)
                Patches.RefreshAll();
        }

        private void OnGUI()
        {
            if (_toast == null || Time.realtimeSinceStartup > _toastUntil)
                return;
            GUISkin old = GameSkin.Begin();
            var style = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width / 2f - 200, 40, 400, 48), _toast, style);
            GUI.skin = old;
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= AvatarDriver.ApplyAll;
            _harmony?.UnpatchSelf();
        }
    }
}
