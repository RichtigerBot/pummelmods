using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// The own avatar's in-game menu (task 003): current state from &lt;Name&gt;.json next to the VRM ("expressions"),
    /// changing it writes the file and applies it at once to the own avatar. The sync then sends it to the others.
    /// </summary>
    internal static class ExpressionMenu
    {
        private static string _cachePath;
        private static DateTime _cacheStamp;
        private static Dictionary<string, int> _cacheState = new Dictionary<string, int>();

        internal static string OwnPath
        {
            get
            {
                string file = Plugin.OwnFile?.Value;
                return string.IsNullOrEmpty(file) ? null : Path.Combine(Plugin.AvatarDir, file);
            }
        }

        /// <summary>Menu of the own avatar, or null with a reason.</summary>
        internal static ExpressionData Data(out string reason)
        {
            reason = null;
            string path = OwnPath;
            if (path == null || !File.Exists(path))
            {
                reason = Loc.T("No own avatar set (OwnAvatar).");
                return null;
            }
            var t = AvatarLibrary.Cached(path);
            if (t == null)
            {
                reason = Loc.T("Avatar not loaded yet: join a lobby or game.");
                return null;
            }
            if (t.Expressions == null || t.Expressions.IsEmpty)
            {
                reason = Loc.T("This avatar has no menu. Convert it again with the current converter.");
                return null;
            }
            return t.Expressions;
        }

        /// <summary>Icon of the own avatar's menu (image index from the VRM), or null.</summary>
        internal static Texture2D Icon(int index)
        {
            string path = OwnPath;
            return index < 0 || path == null ? null : AvatarLibrary.Cached(path)?.Image(index);
        }

        /// <summary>Current state of the own avatar (cached by file time).</summary>
        internal static Dictionary<string, int> State()
        {
            string path = OwnPath;
            if (path == null)
                return new Dictionary<string, int>();
            string sc = AvatarSettings.SidecarPath(path);
            DateTime stamp = File.Exists(sc) ? File.GetLastWriteTimeUtc(sc) : DateTime.MinValue;
            if (sc != _cachePath || stamp != _cacheStamp)
            {
                _cachePath = sc;
                _cacheStamp = stamp;
                try { _cacheState = stamp != DateTime.MinValue ? AvatarSettings.FromJson(File.ReadAllText(sc)).Expr ?? new Dictionary<string, int>() : new Dictionary<string, int>(); }
                catch (Exception) { _cacheState = new Dictionary<string, int>(); }
            }
            return _cacheState;
        }

        /// <summary>Shown name of a choice value; "–" (the avatar's default state, no menu entry) reads "Default".</summary>
        internal static string OptionLabel(string option) => option == "–" ? Loc.T("Default") : Loc.T(option);

        internal static int Get(ExpressionControl c) => ExpressionData.ValueOf(c, State());

        internal static void Set(ExpressionControl c, int value)
        {
            var state = new Dictionary<string, int>(State()) { [c.Param] = value };
            Write(state);
        }

        internal static void Reset() => Write(new Dictionary<string, int>());

        private static readonly ResetUndo _resetUndo = new ResetUndo();

        private static Dictionary<string, int> Changed() => Data(out _)?.Clean(State());

        /// <summary>What the button below the radial does now.</summary>
        internal static ResetUndo.Action ResetAction() => _resetUndo.For(OwnPath, Changed());

        /// <summary>All entries of the own avatar back to default, or that reset undone.</summary>
        internal static void ResetOrUndo()
        {
            var state = _resetUndo.Run(OwnPath, Changed());
            if (state != null)
                Write(state);
        }

        /// <summary>Shows a value on the own avatar without saving it (slider while dragging); Set saves it.</summary>
        internal static void Preview(ExpressionControl c, int value)
        {
            string path = OwnPath;
            var data = Data(out _);
            if (path == null || data == null)
                return;
            ApplyOwn(path, data.Clean(new Dictionary<string, int>(State()) { [c.Param] = value }));
        }

        private static void ApplyOwn(string path, Dictionary<string, int> state)
        {
            foreach (var d in AvatarDriver.All)
                if (d != null && string.Equals(d.File, path, StringComparison.OrdinalIgnoreCase))
                    d.ApplyExpressions(state);
        }

        private static void Write(Dictionary<string, int> state)
        {
            string path = OwnPath;
            var data = Data(out _);
            if (path == null || data == null)
                return;
            state = data.Clean(state);
            string sc = AvatarSettings.SidecarPath(path);
            try
            {
                JObject o;
                try { o = File.Exists(sc) ? JObject.Parse(File.ReadAllText(sc)) : new JObject(); }
                catch (Exception) { o = new JObject(); }
                if (state.Count > 0)
                    o["expressions"] = JObject.FromObject(state);
                else
                    o.Remove("expressions");
                File.WriteAllText(sc, o.ToString());
                _cachePath = null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("saving expressions: " + e.Message);
                return;
            }
            // at once for the own avatar (and debug clones); the sync picks up the file and refreshes the rest
            ApplyOwn(path, state);
        }

        /// <summary>Entries for the mod menu (modmenue.pummelparty), section "Expressions".</summary>
        /// <summary>Opens the avatar folder (config Folder, else BepInEx/data/avatar-skins). Under Proton Wine hands it to its explorer.</summary>
        private static void OpenFolder()
        {
            try
            {
                string dir = Plugin.AvatarDir;
                System.IO.Directory.CreateDirectory(dir);
                FolderOpener.Open(dir);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Open folder failed: " + e.Message);
            }
        }

        private static string _importStatus;
        private static List<VrcLocalData.Candidate> _vrcFiles;
        private static string _vrcFilesFor;
        private static float _vrcFilesAt;
        private static string _vrcChosen; // file picked in the menu, null = the best one

        /// <summary>VRChat files that fit the own avatar; searched again after 30 s or for another avatar.</summary>
        private static List<VrcLocalData.Candidate> VrcFiles(ExpressionData data, bool fresh = false)
        {
            string own = OwnPath;
            if (fresh || _vrcFiles == null || _vrcFilesFor != own || UnityEngine.Time.realtimeSinceStartup - _vrcFilesAt > 30f)
            {
                if (_vrcFilesFor != own)
                    _vrcChosen = null;
                var folders = VrcLocalData.Folders(Plugin.VrchatDataCfg.Value,
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), BepInEx.Paths.GameRootPath,
                    Environment.GetEnvironmentVariable("HOME"));
                try { _vrcFiles = VrcLocalData.FindAll(data, folders); }
                catch (Exception e) { _vrcFiles = new List<VrcLocalData.Candidate>(); Plugin.Log.LogWarning("VRChat files: " + e.Message); }
                if (_vrcFiles.Count == 0)
                    Plugin.Log.LogInfo("VRChat import: nothing found in " + string.Join("; ", folders.ToArray()));
                _vrcFilesFor = own;
                _vrcFilesAt = UnityEngine.Time.realtimeSinceStartup;
            }
            return _vrcFiles;
        }

        private static int ChosenIndex(List<VrcLocalData.Candidate> files)
        {
            int i = _vrcChosen == null ? -1 : files.FindIndex(c => c.File == _vrcChosen);
            return i < 0 ? 0 : i;
        }

        /// <summary>Task 021: menu values from VRChat's LocalAvatarData (the file that fits the avatar best).</summary>
        internal static void ImportVrchat()
        {
            try
            {
                var data = Data(out string reason);
                if (data == null)
                {
                    _importStatus = reason;
                    return;
                }
                var files = VrcFiles(data, true);
                if (files.Count == 0)
                {
                    _importStatus = Loc.T("No VRChat settings found for this avatar.");
                    return;
                }
                var pick = files[ChosenIndex(files)];
                string file = pick.File;
                var values = pick.Values;
                var r = VrcLocalData.ToState(data, values);
                var state = new Dictionary<string, int>(State());
                foreach (var kv in r.State)
                    state[kv.Key] = kv.Value;
                Write(state);
                _importStatus = Loc.F("{0} of {1} entries taken from VRChat ({2}).", r.Matched, data.Controls.Count,
                    File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm"));
                Plugin.Log.LogInfo($"VRChat import: {file}: {r.Matched}/{data.Controls.Count}" +
                    (r.Unmatched.Count > 0 ? ", values without option: " + string.Join(", ", r.Unmatched.ToArray()) : ""));
            }
            catch (Exception e)
            {
                _importStatus = e.Message;
                Plugin.Log.LogWarning("VRChat import: " + e);
            }
        }

        internal static IEnumerable Items()
        {
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = "Avatar Skins", ["Label"] = Loc.T("Open VRM folder"),
                ["Detail"] = Plugin.AvatarDir, ["Run"] = (Action)OpenFolder,
            };
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = "Avatar Skins", ["Label"] = Loc.T("Sync window (status, approvals)"),
                ["Detail"] = Loc.T("Opens the previous Avatar Skins window. Its functions move into this menu step by step."),
                ["Run"] = (Action)AvatarSync.TogglePanel,
            };
            string section = Loc.T("Expressions");
            var data = Data(out string reason);
            if (data == null)
            {
                yield return new Dictionary<string, object> { ["Kind"] = "Info", ["Section"] = section, ["Label"] = reason };
                yield break;
            }
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = section, ["Label"] = Loc.T("Import VRChat settings"),
                ["Detail"] = _importStatus ?? Loc.T("Takes the values you last used for this avatar in VRChat (LocalAvatarData)."),
                ["Run"] = (Action)ImportVrchat,
            };
            var vrcFiles = VrcFiles(data);
            if (vrcFiles.Count > 1) // several uploads of this avatar: the player picks which one
            {
                var labels = vrcFiles.Select(f => f.Label).ToArray();
                yield return new Dictionary<string, object>
                {
                    ["Kind"] = "Choice", ["Section"] = section, ["Label"] = Loc.T("VRChat file"),
                    ["Detail"] = Loc.T("Several VRChat uploads fit this avatar. Newest first; pick the one you wore."),
                    ["Options"] = labels,
                    ["Get"] = (Func<int>)(() => ChosenIndex(vrcFiles)),
                    ["Set"] = (Action<int>)(v => _vrcChosen = vrcFiles[Math.Max(0, Math.Min(v, vrcFiles.Count - 1))].File),
                };
            }
            foreach (var c in data.Controls)
            {
                var ctl = c;
                var item = new Dictionary<string, object>
                {
                    ["Section"] = section,
                    ["Label"] = ctl.Name,
                    ["Detail"] = ctl.Path,
                };
                if (ctl.IsRadial)
                {
                    // the mod menu has no slider: steps of 10 %
                    var steps = new string[11];
                    for (int i = 0; i < steps.Length; i++)
                        steps[i] = (i * 10) + " %";
                    item["Kind"] = "Choice";
                    item["Options"] = steps;
                    item["Get"] = (Func<int>)(() => (int)Math.Round(Get(ctl) / 10.0));
                    item["Set"] = (Action<int>)(v => Set(ctl, Math.Max(0, Math.Min(v, 10)) * 10));
                }
                else if (ctl.IsToggle && ctl.Count == 2)
                {
                    item["Kind"] = "Toggle";
                    item["Get"] = (Func<bool>)(() => Get(ctl) == 1);
                    item["Set"] = (Action<bool>)(v => Set(ctl, v ? 1 : 0));
                }
                else
                {
                    var opts = new string[ctl.Options.Length];
                    for (int i = 0; i < opts.Length; i++)
                        opts[i] = OptionLabel(ctl.Options[i]);
                    item["Kind"] = "Choice";
                    item["Options"] = opts;
                    item["Get"] = (Func<int>)(() => Get(ctl));
                    item["Set"] = (Action<int>)(v => Set(ctl, v));
                }
                yield return item;
            }
            yield return new Dictionary<string, object>
            {
                ["Kind"] = "Button", ["Section"] = section, ["Label"] = Loc.T("Reset expressions"), ["Run"] = (Action)Reset,
            };
        }
    }
}
