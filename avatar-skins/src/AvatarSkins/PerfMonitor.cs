using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// F9: small performance window (FPS, avatars, triangles, time in the mod) and an A/B benchmark that measures
    /// the same scene with different settings. While open, a summary goes to the log every 10 s ("[Perf]").
    /// </summary>
    internal sealed class PerfMonitor : MonoBehaviour
    {
        internal static ConfigEntry<KeyboardShortcut> PerfKey;

        private bool _open;
        private readonly FrameStats _window = new FrameStats();
        private float _windowStart;
        private string _last = "";
        private double _applyMs, _applyMark;
        private static double ApplyNow => AvatarDriver.ApplyTime.Elapsed.TotalMilliseconds;
        private string _bench;
        private bool _benchRunning;
        private readonly List<string> _benchLines = new List<string>();

        // debug clones: more avatars without more players
        private readonly List<AvatarDriver> _clones = new List<AvatarDriver>();
        private int _cloneFile;
        private string _cloneMsg;

        private List<string> _fileCache = new List<string>();
        private float _fileCacheAt = -100f;

        /// <summary>Avatar files for clones; read at most every 5 s (OnGUI runs several times per frame).</summary>
        private List<string> CloneFiles()
        {
            if (Time.realtimeSinceStartup - _fileCacheAt < 5f)
                return _fileCache;
            _fileCacheAt = Time.realtimeSinceStartup;
            var list = _fileCache = new List<string>();
            try
            {
                string dir = Plugin.AvatarDir;
                bool Avatar(string f) => f.EndsWith(".vrm", System.StringComparison.OrdinalIgnoreCase) || f.EndsWith(".glb", System.StringComparison.OrdinalIgnoreCase);
                list.AddRange(System.IO.Directory.GetFiles(dir).Where(Avatar).OrderBy(f => f));
                string cache = System.IO.Path.Combine(dir, "cache");
                if (System.IO.Directory.Exists(cache))
                    list.AddRange(System.IO.Directory.GetFiles(cache).Where(Avatar).OrderBy(f => f));
            }
            catch (System.Exception) { }
            return list;
        }

        private static string Short(string path)
        {
            string n = System.IO.Path.GetFileNameWithoutExtension(path);
            return n.Length == 64 ? Loc.F("shared {0}…", n.Substring(0, 8)) : n;
        }

        private void AddClones(int n)
        {
            _clones.RemoveAll(c => c == null);
            var files = CloneFiles();
            if (files.Count == 0) { _cloneMsg = Loc.T("No avatar files."); return; }
            if (Patches.LocalOwner == null) { _cloneMsg = Loc.T("Your figure is not known yet (show your avatar once)."); return; }
            string path = files[_cloneFile % files.Count];
            for (int i = 0; i < n; i++)
            {
                int k = _clones.Count;
                // grid behind and beside your figure, 5 per row
                var offset = new Vector3(((k % 5) - 2) * 1.0f, 0f, -(1 + k / 5) * 1.0f);
                var d = Patches.SpawnClone(path, offset);
                if (d == null) { _cloneMsg = Loc.T("Clone failed (see log)."); break; }
                _clones.Add(d);
            }
            Plugin.Log.LogInfo($"[Perf] clones: {_clones.Count} ({Short(path)})");
        }

        private void RemoveClones()
        {
            foreach (var c in _clones)
                if (c != null) { c.Release(); Destroy(c.gameObject); }
            _clones.Clear();
            Plugin.Log.LogInfo("[Perf] clones removed");
        }

        /// <summary>Tools for finding converter problems: "Looks wrong" below the radial and the avatar check here. Off for normal players.</summary>
        internal static ConfigEntry<bool> DevToolsCfg;
        internal static bool DevTools => DevToolsCfg != null && DevToolsCfg.Value;

        internal static void BindConfig(ConfigFile cfg)
        {
            DevToolsCfg = ConfigMigrator.Bind(cfg, "Debug", "DevTools", false,
                "Developer tools: \"Looks wrong\" below the radial, avatar check (F9). Can be switched in the F9 window.");
            PerfKey = ConfigMigrator.Bind(cfg, "Debug", "PerfKey", new KeyboardShortcut(KeyCode.F9),
                "Performance window: FPS, avatars, triangles, time in the mod, benchmark.");
        }

        private void Update()
        {
            if (PerfKey.Value.IsDown())
            {
                _open = !_open;
                _window.Clear();
                _windowStart = Time.realtimeSinceStartup;
                _applyMark = ApplyNow;
                Plugin.Log.LogInfo("[Perf] window " + (_open ? "on" : "off") + ". " + Environment());
            }
            if (!_open && !_benchRunning)
                return;
            _window.Add(Time.unscaledDeltaTime);
            float span = Time.realtimeSinceStartup - _windowStart;
            if (span >= 1f && !_benchRunning)
            {
                _applyMs = System.Math.Max(0, ApplyNow - _applyMark) / System.Math.Max(1, _window.Count);
                _last = _window.Summary();
                if (Mathf.FloorToInt(Time.realtimeSinceStartup / 10f) != Mathf.FloorToInt((Time.realtimeSinceStartup - span) / 10f))
                    Plugin.Log.LogInfo($"[Perf] {_last}; mod {_applyMs:0.00} ms/frame; {Scene()}");
                _window.Clear();
                _applyMark = ApplyNow;
                _windowStart = Time.realtimeSinceStartup;
            }
        }

        private static string Scene()
        {
            var all = AvatarDriver.All.Where(d => d != null).ToList();
            var vis = all.Where(d => d.Visible).ToList();
            return $"avatars {vis.Count}/{all.Count} visible, {vis.Sum(d => d.Triangles):N0} triangles, " +
                   $"{vis.Sum(d => d.MaterialCount)} materials, {vis.Sum(d => d.SkinnedCount)} skinned meshes, " +
                   $"bounds {(Plugin.PreciseBounds ? "every frame" : "fixed")}, shadows {(Plugin.CastShadowsCfg.Value ? "on" : "off")}, outline {(Plugin.OutlineFactor > 0 ? "on" : "off")}, extra lights {(Plugin.ExtraLightsCfg.Value ? "on" : "off")}";
        }

        private static string Environment()
            => $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), {SystemInfo.processorType} x{SystemInfo.processorCount}, " +
               $"{Screen.width}x{Screen.height}, vSync {QualitySettings.vSyncCount}, target {Application.targetFrameRate}, " +
               $"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, skin weights {QualitySettings.skinWeights}, " +
               $"compute {SystemInfo.supportsComputeShaders}";

        /// <summary>Same scene, 5 s per variant: as configured / bounds every frame / bounds fixed / avatars hidden.</summary>
        private IEnumerator Benchmark()
        {
            _benchRunning = true;
            _benchLines.Clear();
            bool precise = Plugin.PreciseBoundsCfg.Value, shadows = Plugin.CastShadowsCfg.Value, extra = Plugin.ExtraLightsCfg.Value;
            float outline = Plugin.OutlineCfg.Value;
            var weights = QualitySettings.skinWeights;
            void Reset()
            {
                Plugin.PreciseBoundsCfg.Value = precise; Plugin.CastShadowsCfg.Value = shadows; Plugin.ExtraLightsCfg.Value = extra;
                Plugin.OutlineCfg.Value = outline; AvatarDriver.HideAllForTest = false; QualitySettings.skinWeights = weights;
            }
            void Passes() { Plugin.CastShadowsCfg.Value = false; Plugin.OutlineCfg.Value = 0f; Plugin.ExtraLightsCfg.Value = false; }
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            // uncapped while measuring, otherwise all variants end at the monitor refresh rate
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 1000;
            var variants = new (string name, System.Action set)[]
            {
                ("as configured", () => Reset()),
                ("bounds every frame", () => { Reset(); Plugin.PreciseBoundsCfg.Value = true; }),
                ("bounds fixed", () => { Reset(); Plugin.PreciseBoundsCfg.Value = false; }),
                ("bounds fixed, 4 bone weights", () => { Reset(); Plugin.PreciseBoundsCfg.Value = false; QualitySettings.skinWeights = SkinWeights.FourBones; }),
                ("bounds fixed, 2 bone weights", () => { Reset(); Plugin.PreciseBoundsCfg.Value = false; QualitySettings.skinWeights = SkinWeights.TwoBones; }),
                ("bounds fixed, no shadows/outline/lights", () => { Reset(); Plugin.PreciseBoundsCfg.Value = false; Passes(); }),
                ("avatars hidden", () => { Reset(); AvatarDriver.HideAllForTest = true; }),
            };
            Plugin.Log.LogInfo("[Perf] benchmark start (vSync off while measuring). " + Environment() + "; " + Scene());
            try
            {
                foreach (var v in variants)
                {
                    v.set();
                    _bench = Loc.F("Benchmark: {0} …", v.name);
                    yield return new WaitForSecondsRealtime(1.5f);   // settle (bounds are measured after 3 frames)
                    var stats = new FrameStats();
                    double mark = ApplyNow;
                    float end = Time.realtimeSinceStartup + 4.5f;
                    while (Time.realtimeSinceStartup < end)
                    {
                        yield return null;
                        stats.Add(Time.unscaledDeltaTime);
                    }
                    double mod = System.Math.Max(0, ApplyNow - mark) / System.Math.Max(1, stats.Count);
                    string line = $"{v.name}: {stats.Summary()}, mod {mod:0.00} ms/frame";
                    _benchLines.Add(line);
                    Plugin.Log.LogInfo("[Perf] " + line);
                }
            }
            finally
            {
                Reset();
                QualitySettings.vSyncCount = vsync;
                Application.targetFrameRate = target;
                _benchRunning = false;
                _bench = null;
            }
        }

        private void OnGUI()
        {
            if (!_open)
                return;
            GUISkin old = GameSkin.Begin();
            var r = new Rect(10, 10, 580, 420 + 22 * _benchLines.Count);
            GUILayout.BeginArea(r, GUI.skin.box);
            var st = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            GUILayout.Label($"Avatar Skins – Performance ({PerfKey.Value})", new GUIStyle(st) { fontStyle = FontStyle.Bold });
            GUILayout.Label(_last.Length > 0 ? _last : "…", st);
            GUILayout.Label(Loc.F("Mod: {0:0.00} ms per frame", _applyMs), st);
            GUILayout.Label(Scene(), st);
            var rec = PerfRecorder.Instance;
            if (rec != null && rec.Bottleneck.Length > 0)
                GUILayout.Label(Loc.F("Bottleneck (last {0} s): {1}", PerfRecorder.PerfLogSecondsCfg.Value, rec.Bottleneck), st);
            GUILayout.BeginHorizontal();
            if (Plugin.PreciseBoundsCfg.Value && GUILayout.Button(Loc.T("Bounds every frame is on (slow): switch off")))
                Plugin.PreciseBoundsCfg.Value = false;
            bool sh = GUILayout.Toggle(Plugin.CastShadowsCfg.Value, Loc.T(" Shadows"));
            if (sh != Plugin.CastShadowsCfg.Value && !_benchRunning) Plugin.CastShadowsCfg.Value = sh;
            bool ol = GUILayout.Toggle(Plugin.OutlineCfg.Value > 0, Loc.T(" Outline"));
            if (ol != Plugin.OutlineCfg.Value > 0 && !_benchRunning) Plugin.OutlineCfg.Value = ol ? 1f : 0f;
            bool ex = GUILayout.Toggle(Plugin.ExtraLightsCfg.Value, Loc.T(" Extra lights"));
            if (ex != Plugin.ExtraLightsCfg.Value && !_benchRunning) Plugin.ExtraLightsCfg.Value = ex;
            bool h = GUILayout.Toggle(AvatarDriver.HideAllForTest, Loc.T(" Hide avatars (test)"));
            if (h != AvatarDriver.HideAllForTest && !_benchRunning) AvatarDriver.HideAllForTest = h;
            GUILayout.EndHorizontal();
            // clones
            _clones.RemoveAll(c => c == null);
            var files = CloneFiles();
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.F("Clones: {0}", _clones.Count), st, GUILayout.Width(90));
            if (GUILayout.Button(files.Count > 0 ? Short(files[_cloneFile % files.Count]) : "–", GUILayout.Width(170)) && files.Count > 0)
                _cloneFile = (_cloneFile + 1) % files.Count;
            if (GUILayout.Button("+1")) AddClones(1);
            if (GUILayout.Button("+5")) AddClones(5);
            if (GUILayout.Button(Loc.T("Remove"))) RemoveClones();
            GUILayout.EndHorizontal();
            if (_cloneMsg != null)
                GUILayout.Label(_cloneMsg, st);
            if (_benchRunning)
                GUILayout.Label(_bench ?? "", st);
            else if (GUILayout.Button(Loc.T("Benchmark (about 45 s, keep the scene still)")))
                StartCoroutine(Benchmark());
            bool dev = GUILayout.Toggle(DevTools, Loc.T(" Developer tools (Looks wrong, avatar check)"));
            if (dev != DevTools) DevToolsCfg.Value = dev;
            // task 028
            if (DevTools && !_benchRunning && GUILayout.Button(Loc.T(AvatarCheck.Running ? "Stop avatar check" : "Check all avatars (pictures of every menu entry)")))
                AvatarCheck.Toggle(files.Where(f => System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f)) != "cache").ToList());
            if (DevTools && AvatarCheck.Status.Length > 0)
                GUILayout.Label(AvatarCheck.Status, st);
            foreach (var l in _benchLines)
                GUILayout.Label(l, st);
            GUILayout.EndArea();
            GUI.skin = old;
        }
    }
}
