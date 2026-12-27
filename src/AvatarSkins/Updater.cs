using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Networking;

namespace AvatarSkins
{
    /// <summary>
    /// Looks for a newer release on GitHub at game start and asks before downloading it. The files go to
    /// BepInEx/AvatarSkins-update; the patcher (BepInEx/patchers/AvatarSkins) moves them into place at the next start,
    /// because the loaded plugin DLL cannot be replaced while the game runs.
    /// </summary>
    internal sealed class Updater : MonoBehaviour
    {
        internal static ConfigEntry<bool> CheckCfg;
        internal static ConfigEntry<string> SkipCfg;

        private const string PatcherRel = "patchers/AvatarSkins/AvatarSkins.Updater.dll";

        private UpdateInfo.Release _offer;
        private string _message;
        private float _messageUntil;
        private bool _busy;
        private bool _asCard; // shown by the mod menu, not here
        private UnityWebRequest _req;

        internal static void BindConfig(ConfigFile cfg)
        {
            CheckCfg = ConfigMigrator.Bind(cfg, "Update", "Check", true, "At game start: look for a newer version on GitHub and ask before installing it.");
            SkipCfg = ConfigMigrator.Bind(cfg, "Update", "Skip", "", "Version you chose to skip (no more question for it).");
        }

        private static void Log(string msg) => Plugin.Log.LogInfo("[Update] " + msg);
        private static string Staging => Path.Combine(Paths.BepInExRootPath, UpdateInfo.StagingDir);

        private void Start()
        {
            if (CheckCfg.Value)
                StartCoroutine(Check());
        }

        private IEnumerator Check()
        {
            yield return new WaitForSecondsRealtime(5f);
            using (var req = UnityWebRequest.Get(UpdateInfo.ReleasesUrl))
            {
                req.SetRequestHeader("Accept", "application/vnd.github+json");
                req.SetRequestHeader("User-Agent", "AvatarSkins-Updater");
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Log($"check failed: {req.error}");
                    yield break;
                }
                var rel = UpdateInfo.Latest(req.downloadHandler.text);
                if (rel == null)
                {
                    Log("no release found");
                    yield break;
                }
                string staged = StagedVersion();
                if (!UpdateInfo.ShouldOffer(rel, MyPluginInfo.PLUGIN_VERSION, SkipCfg.Value))
                {
                    Log($"latest {rel.Version}, running {MyPluginInfo.PLUGIN_VERSION}" + (SkipCfg.Value == rel.Version ? " (skipped)" : ""));
                    yield break;
                }
                if (staged == rel.Version)
                {
                    Log($"{rel.Version} is already downloaded, installed at the next game start");
                    Show(Loc.F("Avatar Skins {0} is installed at the next game start.", rel.Version), 8);
                    yield break;
                }
                Log($"update available: {rel.Version} (running {MyPluginInfo.PLUGIN_VERSION})");
                _offer = rel;
            }
        }

        private static string StagedVersion()
        {
            try
            {
                string f = Path.Combine(Staging, UpdateInfo.ReadyFile);
                return File.Exists(f) ? File.ReadAllText(f).Trim() : null;
            }
            catch (Exception) { return null; }
        }

        private IEnumerator Download(UpdateInfo.Release rel)
        {
            _busy = true;
            byte[] data = null;
            using (_req = UnityWebRequest.Get(rel.ZipUrl))
            {
                _req.SetRequestHeader("User-Agent", "AvatarSkins-Updater");
                yield return _req.SendWebRequest();
                if (_req.result == UnityWebRequest.Result.Success)
                    data = _req.downloadHandler.data;
                else
                    Log($"download failed: {_req.error}");
            }
            _req = null;
            _busy = false;
            if (data == null)
            {
                Show(Loc.T("Update download failed. Next try at the next game start."), 8, "warn");
                yield break;
            }
            string sha;
            using (var h = SHA256.Create())
                sha = BitConverter.ToString(h.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            if (sha != rel.Sha256)
            {
                Log($"checksum mismatch: {sha} instead of {rel.Sha256}");
                Show(Loc.T("Update download damaged (checksum). Next try at the next game start."), 8, "warn");
                yield break;
            }
            try
            {
                int n = Stage(data, rel.Version);
                Log($"{rel.Version} downloaded ({data.Length / 1024} KB, {n} files), installed at the next game start");
                Show(Loc.F("Avatar Skins {0} downloaded. It is installed when you restart the game.", rel.Version), 10, "ok");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Update] " + e);
                Show(Loc.T("Update could not be saved (see log)."), 8, "warn");
            }
        }

        /// <summary>Unpacks plugin and patcher files into the staging folder; ready.txt last (marks it complete).</summary>
        private static int Stage(byte[] zip, string version)
        {
            string dir = Staging;
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            int n = 0;
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                foreach (var e in archive.Entries)
                {
                    string rel = UpdateInfo.TargetFor(e.FullName);
                    if (rel == null || e.FullName.EndsWith("/"))
                        continue;
                    string dst = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
                    // No patcher yet (installed before 0.8.0): put it in place right away, it is not loaded yet.
                    string final = Path.Combine(Paths.BepInExRootPath, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (rel == PatcherRel && !File.Exists(final))
                        dst = final;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    using (var src = e.Open())
                    using (var f = File.Create(dst))
                        src.CopyTo(f);
                    n++;
                }
            }
            if (n == 0)
                throw new InvalidDataException("no plugin files in the release zip");
            File.WriteAllText(Path.Combine(dir, UpdateInfo.ReadyFile), version);
            return n;
        }

        private void Show(string text, float seconds, string kind = null)
        {
            if (Notice.Show(text, kind, seconds))
                return;
            _message = text;
            _messageUntil = Time.realtimeSinceStartup + seconds;
        }

        private void Update()
        {
            _asCard = false;
            if (_busy)
                _asCard = Notice.Card("update", null, Loc.F("Downloading update … {0} %", (int)((_req != null ? _req.downloadProgress : 0f) * 100)));
            else if (_offer != null)
                _asCard = Notice.Card("update", Loc.F("Avatar Skins {0} is available (you have {1}).", _offer.Version, MyPluginInfo.PLUGIN_VERSION),
                    Loc.T("Download now? It is installed at the next game start."), null,
                    new[] { "+" + Loc.T("Download"), Loc.T("Later"), Loc.T("Skip this version") }, Answer);
        }

        /// <summary>Answer to the offer: 0 = download, 1 = later, 2 = skip this version.</summary>
        private void Answer(int button)
        {
            var rel = _offer;
            if (rel == null)
                return;
            _offer = null;
            if (button == 0)
                StartCoroutine(Download(rel));
            else if (button == 2)
            {
                SkipCfg.Value = rel.Version;
                Log($"{rel.Version} skipped");
            }
        }

        private void OnGUI()
        {
            if (_asCard)
                return;
            if (_offer == null && (_message == null || Time.realtimeSinceStartup > _messageUntil) && !_busy)
                return;
            var r = new Rect(Screen.width - 460, 20, 440, _offer != null ? 150 : 70);
            GUISkin old = GameSkin.Begin();
            GUILayout.BeginArea(r, GUI.skin.box);
            var text = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            if (_busy)
            {
                float p = _req != null ? _req.downloadProgress : 0f;
                GUILayout.Label(Loc.F("Downloading update … {0} %", (int)(p * 100)), text);
            }
            else if (_offer != null)
            {
                GUILayout.Label(Loc.F("Avatar Skins {0} is available (you have {1}).", _offer.Version, MyPluginInfo.PLUGIN_VERSION), text);
                GUILayout.Label(Loc.T("Download now? It is installed at the next game start."), text);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(Loc.T("Download"), GUILayout.Height(28)))
                    Answer(0);
                if (GUILayout.Button(Loc.T("Later"), GUILayout.Height(28)))
                    Answer(1);
                if (GUILayout.Button(Loc.T("Skip this version"), GUILayout.Height(28)))
                    Answer(2);
                GUILayout.EndHorizontal();
            }
            else
                GUILayout.Label(_message, text);
            GUILayout.EndArea();
            GUI.skin = old;
        }
    }
}
