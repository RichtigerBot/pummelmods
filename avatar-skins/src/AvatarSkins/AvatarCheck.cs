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
    /// Task 028: runs through all avatars of the folder, switches every menu entry once and takes a picture (front and back)
    /// with the game's own shaders. Started in the F9 window, needs a lobby (own figure). Writes per avatar
    /// BepInEx/data/avatar-check/&lt;name&gt;/result.json and one jpg per value; tools/check_report.py makes the overview.
    /// Finished avatars are skipped until their file changes, so a run can be stopped and continued.
    /// Only a clone of its own is used: the own figure, its settings and other players are not touched.
    /// </summary>
    internal sealed class AvatarCheck : MonoBehaviour
    {
        private const int W = 300, H = 460;
        private static readonly byte[] Back = { 90, 100, 120 };

        internal static bool Running { get; private set; }
        internal static string Status = "";
        private static AvatarCheck _instance;
        private AvatarShowcase _view;
        private Texture2D _read, _both;

        internal static string Dir => Path.Combine(BepInEx.Paths.BepInExRootPath, "data", "avatar-check");

        internal static void Toggle(List<string> files)
        {
            if (Running)
            {
                Stop("stopped");
                return;
            }
            if (Patches.LocalOwner == null)
            {
                Status = Loc.T("Your figure is not known yet (show your avatar once).");
                return;
            }
            var go = new GameObject("AvatarCheck");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AvatarCheck>();
            Running = true;
            _instance.StartCoroutine(_instance.Run(files));
        }

        private static void Stop(string why)
        {
            Running = false;
            Status = Loc.F("Avatar check: {0}", Loc.T(why));
            Plugin.Log.LogInfo("avatar check: " + why);
            if (_instance != null)
                Destroy(_instance.gameObject);
            _instance = null;
        }

        private void Awake() => UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnSceneChanged(UnityEngine.SceneManagement.Scene a, UnityEngine.SceneManagement.Scene b) => Stop("stopped");

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;
            Running = false;
            string mark = Path.Combine(Dir, "running.txt");
            if (File.Exists(mark)) // stopped or quit, not crashed: do this avatar again next time
                File.Delete(mark);
            if (_read != null) Destroy(_read);
            if (_both != null) Destroy(_both);
        }

        private IEnumerator Run(List<string> files)
        {
            _view = gameObject.AddComponent<AvatarShowcase>();
            _read = new Texture2D(W, H, TextureFormat.RGBA32, false);
            _both = new Texture2D(2 * W, H, TextureFormat.RGBA32, false);
            Directory.CreateDirectory(Dir);
            string mark = Path.Combine(Dir, "running.txt");
            if (File.Exists(mark)) // the game ended in the middle of this avatar: do not try it again
            {
                string name = File.ReadAllText(mark).Trim();
                if (name.Length > 0 && !File.Exists(ResultPath(name)))
                    Write(name, new JObject { ["error"] = "game ended during this avatar" });
                File.Delete(mark);
            }
            int n = 0;
            foreach (string file in files)
            {
                n++;
                string name = Path.GetFileNameWithoutExtension(file);
                if (File.Exists(ResultPath(name)) && File.GetLastWriteTimeUtc(ResultPath(name)) > File.GetLastWriteTimeUtc(file))
                    continue;
                Status = $"{n}/{files.Count} {name}";
                File.WriteAllText(mark, name);
                yield return null;
                // an exception must not end the whole run (yield is not allowed inside try/catch)
                var steps = CheckOne(file, name, Status);
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"avatar check {name}: {e}");
                        Write(name, new JObject { ["error"] = e.Message });
                        break;
                    }
                    if (!more)
                        break;
                    yield return steps.Current;
                }
                _view.Hide();
                yield return null; // Destroy takes effect
                AvatarLibrary.Unload(file);
                File.Delete(mark);
                yield return Resources.UnloadUnusedAssets();
            }
            Stop("done");
        }

        private static string ResultPath(string name) => Path.Combine(Path.Combine(Dir, name), "result.json");

        private static void Write(string name, JObject o)
        {
            Directory.CreateDirectory(Path.Combine(Dir, name));
            File.WriteAllText(ResultPath(name), o.ToString());
        }

        private IEnumerator CheckOne(string file, string name, string status)
        {
            string dir = Path.Combine(Dir, name);
            if (Directory.Exists(dir))
                foreach (string old in Directory.GetFiles(dir, "*.jpg"))
                    File.Delete(old);
            Directory.CreateDirectory(dir);
            if (!_view.BeginCheck(file, W, H, new Color32(Back[0], Back[1], Back[2], 255)))
            {
                Write(name, new JObject { ["error"] = "could not be loaded (see log)" });
                yield break;
            }
            for (int i = 0; i < 12; i++) // bounds settle
                yield return null;
            _view.LockFrame();
            var data = AvatarLibrary.Cached(file)?.Expressions ?? new ExpressionData();

            // the state without changes, several times: what differs there moves on its own
            byte[][] baseView = { null, null };
            bool[][] noise = { new bool[W * H], new bool[W * H] };
            var empty = new Dictionary<string, int>();
            for (int k = 0; k < 5; k++)
                for (int side = 0; side < 2; side++)
                {
                    _view.SetCheck(empty, side * 180f);
                    for (int i = 0; i < 4; i++)
                        yield return null;
                    yield return new WaitForEndOfFrame();
                    var px = _view.Read(_read);
                    if (baseView[side] == null)
                        baseView[side] = px;
                    else
                        CheckDiff.AddNoise(noise[side], baseView[side], px);
                }
            Save(baseView, Path.Combine(dir, "base.jpg"));
            var start = new CheckDiff.Result();
            for (int side = 0; side < 2; side++)
                CheckDiff.Compare(start, baseView[side], baseView[side], noise[side], Back);

            var shots = CheckPlan.Shots(data);
            var list = new JArray();
            string withKey = "";
            byte[][] before = baseView;
            int done = 0;
            foreach (var shot in shots)
            {
                Status = $"{status}: {++done}/{shots.Count}";
                string key = string.Join("|", shot.With.Select(kv => kv.Key + "=" + kv.Value).ToArray());
                if (key != withKey)
                {
                    withKey = key;
                    before = baseView;
                    if (key.Length > 0)
                    {
                        before = new byte[2][];
                        for (int side = 0; side < 2; side++)
                        {
                            _view.SetCheck(shot.With, side * 180f);
                            yield return null;
                            yield return new WaitForEndOfFrame();
                            before[side] = _view.Read(_read);
                        }
                        Save(before, Path.Combine(dir, $"{done:0000}-before.jpg"));
                    }
                }
                string beforeImg = key.Length == 0 ? "base.jpg" : list.Count > 0 && (string)list.Last["with"] == key
                    ? (string)list.Last["before"] : $"{done:0000}-before.jpg";
                var after = new byte[2][];
                var r = new CheckDiff.Result();
                for (int side = 0; side < 2; side++)
                {
                    _view.SetCheck(shot.State, side * 180f);
                    yield return null; // one frame for skinning and shapes
                    yield return new WaitForEndOfFrame();
                    after[side] = _view.Read(_read);
                    CheckDiff.Compare(r, before[side], after[side], noise[side], Back);
                }
                string img = $"{done:0000}.jpg";
                Save(after, Path.Combine(dir, img));
                var c = shot.Control;
                list.Add(new JObject
                {
                    ["param"] = c.Param, ["name"] = c.Name, ["path"] = c.Path, ["kind"] = c.Kind, ["value"] = shot.Value,
                    ["option"] = c.IsRadial ? shot.Value + " %" : shot.Value < c.Options.Length ? c.Options[shot.Value] : "",
                    ["with"] = key, ["before"] = beforeImg, ["image"] = img, ["changed"] = r.Changed, ["figure"] = r.After,
                    ["pink"] = r.Pink, ["white"] = r.NewWhite, ["flag"] = CheckDiff.Flag(r),
                });
            }
            Write(name, new JObject
            {
                ["version"] = MyPluginInfo.PLUGIN_VERSION, ["controls"] = data.Controls.Count, ["figure"] = start.Before,
                ["pink"] = start.Pink, ["shots"] = list,
            });
            Plugin.Log.LogInfo($"avatar check {name}: {shots.Count} pictures, {list.Count(x => (string)x["flag"] != null)} to look at");
        }

        /// <summary>Front and back side by side.</summary>
        private void Save(byte[][] views, string path)
        {
            var px = new byte[2 * W * H * 4];
            for (int y = 0; y < H; y++)
                for (int side = 0; side < 2; side++)
                    Buffer.BlockCopy(views[side], y * W * 4, px, (y * 2 + side) * W * 4, W * 4);
            _both.LoadRawTextureData(px);
            File.WriteAllBytes(path, ImageConversion.EncodeToJPG(_both, 80));
        }
    }
}
