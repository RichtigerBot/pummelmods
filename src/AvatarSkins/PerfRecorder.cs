using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AvatarSkins
{
    /// <summary>
    /// Long-term performance log for a whole session: every [Debug] PerfLogEvery one CSV row in
    /// BepInEx/AvatarSkins-perf/perf-&lt;start&gt;.csv with FPS, CPU/GPU frame time (bottleneck), draw calls, memory,
    /// garbage collection, scene/minigame and the avatars; every minute also object counts (meshes, materials,
    /// textures, animators, figures) to find what grows over a match. Cheap per frame; the counts cost a few ms once a minute.
    /// </summary>
    internal sealed class PerfRecorder : MonoBehaviour
    {
        internal static ConfigEntry<int> PerfLogSecondsCfg;
        internal static PerfRecorder Instance;

        private readonly FrameStats _frames = new FrameStats();
        private float _start, _windowStart, _nextCounts;
        private double _cpuSum, _gpuSum, _mainSum, _renderSum, _setpassSum, _drawSum, _trisSum, _allocSum;
        private int _cpuN, _gpuN, _mainN, _renderN, _statN;
        private int _gcStart;
        private string _file;
        private string _counts = "";
        private bool _skipFrame, _reported;
        private double _applyMark;
        private readonly FrameTiming[] _timing = new FrameTiming[1];

        private ProfilerRecorder _main, _render, _setpass, _draw, _tris, _gcUsed, _gcReserved, _sysUsed, _gfxUsed, _gcAlloc;

        internal string LastRow { get; private set; } = "";
        internal string Bottleneck { get; private set; } = "";

        internal static void BindConfig(ConfigFile cfg)
        {
            // 0.8.0 had "PerfLogSeconds" = 10 for everyone; the new key starts off, the old one is removed (ConfigCompat.Obsolete)
            PerfLogSecondsCfg = ConfigMigrator.Bind(cfg, "Debug", "PerfLogEvery", 0,
                "Write a performance row (CSV in BepInEx/AvatarSkins-perf) every N seconds for the whole session. 0 = off.");
        }

        private const string Header =
            "time_s,clock,scene,last_minigame,fps_avg,fps_low1,frame_ms,frame_max_ms,frames,cpu_ms,gpu_ms,main_thread_ms,render_thread_ms," +
            "bottleneck,mod_ms,setpass,drawcalls,tris_rendered_k,gc_used_mb,gc_reserved_mb,system_used_mb,gfx_used_mb,gc_alloc_kb_per_frame," +
            "gc_collections,avatars,avatars_visible,avatar_tris_k,meshes,materials,textures,skinned_renderers,animators_active,gameobjects,player_figures";

        private void Start()
        {
            Instance = this;
            if (PerfLogSecondsCfg.Value <= 0)
                return;
            try
            {
                string dir = Path.Combine(Paths.BepInExRootPath, "AvatarSkins-perf");
                Directory.CreateDirectory(dir);
                // keep the last 20 sessions
                foreach (var old in Directory.GetFiles(dir, "perf-*.csv").OrderByDescending(f => f).Skip(19))
                    File.Delete(old);
                _file = Path.Combine(dir, "perf-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv");
                File.WriteAllText(_file, Header + "\n");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Perf] no CSV: " + e.Message);
                _file = null;
            }
            _main = Rec(ProfilerCategory.Internal, "Main Thread");
            _render = Rec(ProfilerCategory.Internal, "Render Thread");
            _setpass = Rec(ProfilerCategory.Render, "SetPass Calls Count");
            _draw = Rec(ProfilerCategory.Render, "Draw Calls Count");
            _tris = Rec(ProfilerCategory.Render, "Triangles Count");
            _gcUsed = Rec(ProfilerCategory.Memory, "GC Used Memory");
            _gcReserved = Rec(ProfilerCategory.Memory, "GC Reserved Memory");
            _sysUsed = Rec(ProfilerCategory.Memory, "System Used Memory");
            _gfxUsed = Rec(ProfilerCategory.Memory, "Gfx Used Memory");
            _gcAlloc = Rec(ProfilerCategory.Memory, "GC Allocated In Frame");
            Plugin.Log.LogInfo($"[Perf] recording every {PerfLogSecondsCfg.Value} s to {_file}; counters: main {_main.Valid}, render {_render.Valid}, " +
                               $"setpass {_setpass.Valid}, draw {_draw.Valid}, gc {_gcUsed.Valid}, gfx {_gfxUsed.Valid}");
            _start = _windowStart = Time.realtimeSinceStartup;
            _nextCounts = _start + 5f;
            _gcStart = GC.CollectionCount(0);
            _applyMark = AvatarDriver.ApplyTime.Elapsed.TotalMilliseconds;
        }

        private static ProfilerRecorder Rec(ProfilerCategory cat, string name)
        {
            try { return ProfilerRecorder.StartNew(cat, name, 4); }
            catch (Exception) { return default; }
        }

        private void OnDestroy()
        {
            foreach (var r in new[] { _main, _render, _setpass, _draw, _tris, _gcUsed, _gcReserved, _sysUsed, _gfxUsed, _gcAlloc })
                if (r.Valid) r.Dispose();
        }

        private void Update()
        {
            if (_file == null)
                return;
            if (_skipFrame) { _skipFrame = false; return; }   // the object count hitch would distort the 1 % low
            _frames.Add(Time.unscaledDeltaTime);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
            {
                if (_timing[0].cpuFrameTime > 0) { _cpuSum += _timing[0].cpuFrameTime; _cpuN++; }
                if (_timing[0].gpuFrameTime > 0) { _gpuSum += _timing[0].gpuFrameTime; _gpuN++; }
            }
            if (_main.Valid && _main.LastValue > 0) { _mainSum += _main.LastValue / 1e6; _mainN++; }
            if (_render.Valid && _render.LastValue > 0) { _renderSum += _render.LastValue / 1e6; _renderN++; }
            _setpassSum += _setpass.Valid ? _setpass.LastValue : 0;
            _drawSum += _draw.Valid ? _draw.LastValue : 0;
            _trisSum += _tris.Valid ? _tris.LastValue : 0;
            _allocSum += _gcAlloc.Valid ? _gcAlloc.LastValue : 0;
            _statN++;

            float now = Time.realtimeSinceStartup;
            if (now >= _nextCounts)
            {
                _nextCounts = now + 60f;
                _counts = CountObjects();
                _skipFrame = true;
            }
            int every = Math.Max(1, PerfLogSecondsCfg.Value);
            if (now - _windowStart >= every)
                Flush(now);
        }

        private void Flush(float now)
        {
            string Avg(double sum, int n) => n > 0 ? (sum / n).ToString("0.00", CultureInfo.InvariantCulture) : "";
            string Mb(ProfilerRecorder r) => r.Valid ? (r.LastValue / 1048576.0).ToString("0", CultureInfo.InvariantCulture) : "";
            double frameMs = _frames.AvgMs;
            double cpu = _cpuN > 0 ? _cpuSum / _cpuN : _mainN > 0 ? _mainSum / _mainN : 0;
            double gpu = _gpuN > 0 ? _gpuSum / _gpuN : 0;
            Bottleneck = PerfRules.Bottleneck(frameMs, cpu, gpu, QualitySettings.vSyncCount > 0 || Application.targetFrameRate > 0);
            double applyNow = AvatarDriver.ApplyTime.Elapsed.TotalMilliseconds;
            double modMs = Math.Max(0, applyNow - _applyMark) / Math.Max(1, _frames.Count);
            _applyMark = applyNow;
            var drivers = AvatarDriver.All.Where(d => d != null).ToList();
            var vis = drivers.Where(d => d.Visible).ToList();
            string minigame = "";
            try { minigame = GameManager.CurrentMinigameDef != null ? GameManager.CurrentMinigameDef.minigameName : ""; } catch (Exception) { }
            var row = new List<string>
            {
                (now - _start).ToString("0", CultureInfo.InvariantCulture), DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Csv(SceneManager.GetActiveScene().name), Csv(minigame),
                _frames.AvgFps.ToString("0", CultureInfo.InvariantCulture), _frames.Low1Fps.ToString("0", CultureInfo.InvariantCulture),
                frameMs.ToString("0.00", CultureInfo.InvariantCulture), _frames.MaxMs.ToString("0.0", CultureInfo.InvariantCulture),
                _frames.Count.ToString(CultureInfo.InvariantCulture),
                Avg(_cpuSum, _cpuN), Avg(_gpuSum, _gpuN), Avg(_mainSum, _mainN), Avg(_renderSum, _renderN), Bottleneck,
                modMs.ToString("0.00", CultureInfo.InvariantCulture),
                Avg(_setpassSum, _statN), Avg(_drawSum, _statN),
                _statN > 0 ? (_trisSum / _statN / 1000).ToString("0", CultureInfo.InvariantCulture) : "",
                Mb(_gcUsed), Mb(_gcReserved), Mb(_sysUsed), Mb(_gfxUsed),
                _statN > 0 ? (_allocSum / _statN / 1024).ToString("0.0", CultureInfo.InvariantCulture) : "",
                (GC.CollectionCount(0) - _gcStart).ToString(CultureInfo.InvariantCulture),
                drivers.Count.ToString(CultureInfo.InvariantCulture), vis.Count.ToString(CultureInfo.InvariantCulture),
                (vis.Sum(d => (long)d.Triangles) / 1000).ToString(CultureInfo.InvariantCulture),
            };
            string line = string.Join(",", row) + "," + _counts;
            if (!_reported)
            {
                _reported = true;
                Plugin.Log.LogInfo($"[Perf] frame timing: cpu {(_cpuN > 0 ? "yes" : "no")}, gpu {(_gpuN > 0 ? "yes" : "no")}; first row: {line}");
            }
            LastRow = line;
            _counts = _counts.Length > 0 ? string.Join(",", _counts.Split(',').Select(_ => "")) : "";
            if (_file != null)
            {
                try { File.AppendAllText(_file, line + "\n"); }
                catch (Exception e) { Plugin.Log.LogWarning("[Perf] CSV: " + e.Message); _file = null; }
            }
            _frames.Clear();
            _cpuSum = _gpuSum = _mainSum = _renderSum = _setpassSum = _drawSum = _trisSum = _allocSum = 0;
            _cpuN = _gpuN = _mainN = _renderN = _statN = 0;
            _gcStart = GC.CollectionCount(0);
            _windowStart = now;
        }

        private static string Csv(string s) => (s ?? "").Replace(",", " ").Replace("\n", " ");

        private static string CountObjects()
        {
            try
            {
                int Count<T>() where T : UnityEngine.Object => Resources.FindObjectsOfTypeAll<T>().Length;
                int animActive = UnityEngine.Object.FindObjectsOfType<Animator>().Count(a => a.isActiveAndEnabled);
                int figures = UnityEngine.Object.FindObjectsOfType<PlayerAnimation>().Length;
                int gos = UnityEngine.Object.FindObjectsOfType<Transform>().Length;
                return string.Join(",", new[] { Count<Mesh>(), Count<Material>(), Count<Texture>(), Count<SkinnedMeshRenderer>(), animActive, gos, figures }
                    .Select(n => n.ToString(CultureInfo.InvariantCulture)));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Perf] counts: " + e.Message);
                return ",,,,,,";
            }
        }
    }
}
