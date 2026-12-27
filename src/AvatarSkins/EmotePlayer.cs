using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace AvatarSkins
{
    /// <summary>
    /// Plays emotes (task 030) on game figures: a game animation clip over the figure's own Animator (Playables), as long as
    /// the emote runs. The avatar copies the figure's bones, so it emotes too. Works for the normal figure as well.
    /// </summary>
    internal sealed class EmotePlayer : MonoBehaviour
    {
        private sealed class Figure
        {
            public int Uid;
            public bool Local;
        }

        private sealed class Run
        {
            public EmoteDef Def;
            public Animator Anim;
            public Transform Body;
            public PlayableGraph Graph;
            public AnimationClipPlayable Clip;
            public float Length;
            public float Start;
            public Vector3 Pos;
            public string TurnKey;
            public bool Local;
            public bool RootMotion;
            /// <summary>Controller state when the emote started; another state = the game started an action.</summary>
            public int StartState;
            /// <summary>Figure bones and their pose at the start: put back when the emote ends.</summary>
            public Transform[] Bones;
            public Vector3[] BonePos;
            public Quaternion[] BoneRot;
        }

        /// <summary>Idle states of the figure controller (BoardAC): the game switches between them by itself.</summary>
        private static readonly HashSet<int> IdleStates = new HashSet<int>
        {
            Animator.StringToHash("Base Layer.Idle.Idle0"),
            Animator.StringToHash("Base Layer.Idle.Idle1"),
            Animator.StringToHash("Base Layer.Idle.Idle2"),
        };

        internal static EmotePlayer Instance;
        /// <summary>Game figures (PlayerAnimation, PlayerCosmetics) with the net user ID of their owner.</summary>
        private static readonly Dictionary<Component, Figure> Figures = new Dictionary<Component, Figure>();
        /// <summary>Own copies of the game clips (stay when the scene that loaded them unloads).</summary>
        private static readonly Dictionary<string, AnimationClip> Clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> Wanted = EmoteCatalog.WantedClips();
        private readonly List<Run> _runs = new List<Run>();
        private float _scanAt;
        private int _localSeq;

        /// <summary>Remembers which player a figure belongs to (also without avatar). uid -1 = bot.</summary>
        internal static void Register(Component figure, int uid, bool local)
        {
            if (figure == null)
                return;
            Figures[figure] = new Figure { Uid = uid, Local = local };
        }

        internal static void Unregister(Component figure)
        {
            if (figure != null)
                Figures.Remove(figure);
        }

        internal static bool Available(EmoteDef e) => EmoteCatalog.PickClip(e, Clips.Keys) != null;

        /// <summary>Your own emote that is running (null = none).</summary>
        internal static EmoteDef OwnRunning => Instance?._runs.FirstOrDefault(r => r.Local)?.Def;

        private static readonly int GroundedParam = Animator.StringToHash("Grounded");

        /// <summary>The figure is in the air (spawn drop, jump, fall): an emote would freeze it at that height.</summary>
        private static bool Airborne(Animator a)
        {
            try
            {
                foreach (var p in a.parameters)
                    if (p.nameHash == GroundedParam && p.type == AnimatorControllerParameterType.Bool)
                        return EmoteRules.Airborne(true, a.GetBool(GroundedParam), IdleStates.Contains(a.GetCurrentAnimatorStateInfo(0).fullPathHash));
            }
            catch (Exception) { }
            return false; // controllers without "Grounded" (score screen) stand still
        }

        /// <summary>A minigame is loading or being played (its score screen does not count).</summary>
        internal static bool InMinigame()
        {
            try
            {
                var m = GameManager.Minigame;
                return m != null && m.isActiveAndEnabled && EmoteRules.MinigamePhase((int)m.State);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Emotes possible right now (host rule for minigames).</summary>
        internal static bool AllowedNow => EmoteRules.Allowed(InMinigame(), AvatarSync.EmotesInMinigames);

        /// <summary>One of your figures is in the air right now: the emote wheel does not open.</summary>
        internal static bool OwnAirborne()
        {
            foreach (var kv in Figures)
            {
                if (kv.Key == null || !kv.Value.Local || !kv.Key.gameObject.activeInHierarchy)
                    continue;
                var a = kv.Key.GetComponent<Animator>();
                if (a != null && a.isActiveAndEnabled && Airborne(a))
                    return true;
            }
            return false;
        }

        private void Awake()
        {
            Instance = this;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnSceneChanged;
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnSceneChanged;
            StopAll(EmoteEnd.Scene, false);
        }

        private void Start() => StartCoroutine(Preload());

        /// <summary>Clips the game only loads in one minigame (swing dance): read once from the game's own bundle file and
        /// copied. The bundle is closed again right away, so the game can load it itself later.</summary>
        private System.Collections.IEnumerator Preload()
        {
            yield return new WaitForSecondsRealtime(3f);
            foreach (var e in EmoteCatalog.All)
            {
                if (e.Bundle == null || Available(e))
                    continue;
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, "aa/StandaloneWindows64/" + e.Bundle);
                if (!System.IO.File.Exists(path))
                {
                    Plugin.Log.LogWarning($"emote \"{e.Label}\": game file missing ({e.Bundle})");
                    continue;
                }
                var load = AssetBundle.LoadFromFileAsync(path);
                yield return load;
                var bundle = load.assetBundle;
                if (bundle == null)
                {
                    Plugin.Log.LogInfo($"emote \"{e.Label}\": bundle busy, taken from the game later");
                    continue;
                }
                var assets = bundle.LoadAllAssetsAsync<AnimationClip>();
                yield return assets;
                try
                {
                    foreach (var o in assets.allAssets)
                        if (o is AnimationClip c)
                            Keep(c);
                }
                finally { bundle.Unload(false); }
                Plugin.Log.LogInfo($"emote \"{e.Label}\": " + (Available(e) ? "loaded from the game files" : "clip not in the bundle"));
            }
        }

        private static bool Keep(AnimationClip c)
        {
            if (c == null || !Wanted.Contains(c.name) || Clips.ContainsKey(c.name))
                return false;
            var copy = Instantiate(c);
            copy.name = c.name;
            copy.hideFlags = HideFlags.HideAndDontSave;
            Clips[c.name] = copy;
            return true;
        }

        private void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            StopAll(EmoteEnd.Scene, false); // the others change scene too
            _scanAt = Time.unscaledTime + 1.5f;
        }

        /// <summary>Copies the wanted game clips that are loaded right now.</summary>
        internal static void ScanClips()
        {
            try
            {
                int added = 0;
                foreach (var c in Resources.FindObjectsOfTypeAll<AnimationClip>())
                {
                    if (Keep(c))
                        added++;
                }
                if (added > 0)
                    Plugin.Log.LogInfo($"emotes: {added} game animations found, {Clips.Count}/{Wanted.Count} known");
            }
            catch (Exception e) { Plugin.Log.LogWarning("emote clips: " + e.Message); }
        }

        /// <summary>Turn and board state: an emote ends when this changes.</summary>
        private static string TurnKey()
        {
            try
            {
                var b = GameManager.Board;
                if (b == null)
                    return "";
                var p = b.CurPlayer;
                return b.BoardState + "/" + (p != null ? p.GetInstanceID() : 0);
            }
            catch (Exception) { return ""; }
        }

        /// <summary>Starts your own emote on all your figures and tells the others.</summary>
        internal void PlayOwn(EmoteDef def)
        {
            StopRuns(r => r.Local, EmoteEnd.Replaced);
            int n = PlayOn(f => f.Local, def, true);
            Plugin.Log.LogInfo($"emote \"{def.Label}\" on {n} own figure(s)");
            AvatarSync.SendEmote(def.Id, ++_localSeq);
        }

        /// <summary>Stops your own emote (key) and tells the others.</summary>
        internal void StopOwn(EmoteEnd why)
        {
            if (StopRuns(r => r.Local, why) > 0)
                AvatarSync.SendEmote(0, ++_localSeq);
        }

        /// <summary>Another player started (id &gt; 0) or stopped (0) an emote.</summary>
        internal void Remote(int uid, int id, string who)
        {
            if (uid < 0)
                return;
            StopRuns(r => !r.Local && RunUid(r) == uid, id == 0 ? EmoteEnd.Remote : EmoteEnd.Replaced);
            if (id == 0)
                return;
            if (!AllowedNow)
            {
                Plugin.Log.LogInfo($"emote of \"{who}\" ignored: not allowed during minigames");
                return;
            }
            var def = EmoteCatalog.ById(id);
            if (def == null)
            {
                Plugin.Log.LogInfo($"emote {id} of \"{who}\" unknown (newer mod version?)");
                return;
            }
            ScanClips();
            int n = PlayOn(f => !f.Local && f.Uid == uid, def, false);
            Plugin.Log.LogInfo($"emote \"{def.Label}\" of \"{who}\" on {n} figure(s)");
        }

        private readonly Dictionary<Run, int> _runUid = new Dictionary<Run, int>();
        private int RunUid(Run r) => _runUid.TryGetValue(r, out int u) ? u : -1;

        private int PlayOn(Func<Figure, bool> which, EmoteDef def, bool local)
        {
            string name = EmoteCatalog.PickClip(def, Clips.Keys);
            if (name == null)
            {
                Plugin.Log.LogInfo($"emote \"{def.Label}\": animation not loaded yet");
                return 0;
            }
            var clip = Clips[name];
            int n = 0;
            foreach (var kv in Figures.ToList())
            {
                if (kv.Key == null)
                {
                    Figures.Remove(kv.Key);
                    continue;
                }
                if (!which(kv.Value) || !kv.Key.gameObject.activeInHierarchy)
                    continue;
                var anim = kv.Key.GetComponent<Animator>() ?? kv.Key.GetComponentInChildren<Animator>();
                if (anim == null || !anim.isActiveAndEnabled || _runs.Any(r => r.Anim == anim))
                    continue;
                if (Airborne(anim))
                {
                    Plugin.Log.LogInfo("emote skipped: figure in the air");
                    continue;
                }
                try
                {
                    var run = Begin(anim, kv.Key.transform, BonesOf(kv.Key), def, clip, local);
                    _runs.Add(run);
                    _runUid[run] = kv.Value.Uid;
                    n++;
                }
                catch (Exception e) { Plugin.Log.LogWarning("emote start: " + e.Message); }
            }
            return n;
        }

        private static Transform[] BonesOf(Component figure)
        {
            SkinnedMeshRenderer r = figure is PlayerAnimation pa ? pa.skinnedRenderer : figure is PlayerCosmetics pc ? pc.skinnedRenderer : null;
            return r != null ? r.bones.Where(b => b != null).ToArray() : new Transform[0];
        }

        private static Run Begin(Animator anim, Transform body, Transform[] bones, EmoteDef def, AnimationClip clip, bool local)
        {
            var graph = PlayableGraph.Create("AvatarSkins emote");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(false);
            var output = AnimationPlayableOutput.Create(graph, "emote", anim);
            output.SetSourcePlayable(playable);
            var run = new Run
            {
                Def = def, Anim = anim, Body = body, Graph = graph, Clip = playable, Length = clip.length,
                Start = Time.time, Pos = body.position, TurnKey = TurnKey(), Local = local, RootMotion = anim.applyRootMotion,
                StartState = anim.GetCurrentAnimatorStateInfo(0).fullPathHash, Bones = bones,
                BonePos = bones.Select(b => b.localPosition).ToArray(), BoneRot = bones.Select(b => b.localRotation).ToArray(),
            };
            anim.applyRootMotion = false; // the figure stays where the game put it
            graph.Play();
            return run;
        }

        private void Update()
        {
            if (_scanAt > 0f && Time.unscaledTime >= _scanAt)
            {
                _scanAt = 0f;
                ScanClips();
            }
            if (_runs.Count == 0)
                return;
            if (!AllowedNow)
            {
                StopAll(EmoteEnd.Turn, true); // a minigame started where the host does not allow emotes
                return;
            }
            string turn = TurnKey();
            bool ownEnded = false;
            EmoteEnd ownWhy = EmoteEnd.None;
            for (int i = _runs.Count - 1; i >= 0; i--)
            {
                var r = _runs[i];
                EmoteEnd end;
                if (r.Anim == null || r.Body == null || !r.Anim.isActiveAndEnabled || !r.Graph.IsValid())
                    end = EmoteEnd.Scene;
                else
                {
                    float t = Time.time - r.Start;
                    if (r.Def.Repeat > 1 && r.Length > 0.01f && r.Clip.GetTime() >= r.Length)
                        r.Clip.SetTime(r.Clip.GetTime() % r.Length); // next round of a short clip
                    Vector3 off = r.Body.position - r.Pos;
                    end = EmoteRules.Check(t, r.Length, r.Def.Repeat, new Vector2(off.x, off.z).magnitude, off.y, Acted(r), r.TurnKey, turn);
                }
                if (end == EmoteEnd.None)
                    continue;
                if (r.Local && !ownEnded)
                {
                    ownEnded = true;
                    ownWhy = end;
                }
                Stop(r);
                _runs.RemoveAt(i);
            }
            if (ownEnded && OwnRunning == null)
            {
                Plugin.Log.LogInfo("own emote ended: " + ownWhy);
                if (EmoteRules.SendStop(ownWhy))
                    AvatarSync.SendEmote(0, ++_localSeq);
            }
        }

        /// <summary>The game's controller left the state the emote started in for something that is not idle
        /// (jump, hit, dice, item, running…). It keeps running under the emote.</summary>
        private static bool Acted(Run r)
        {
            try
            {
                int now = r.Anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
                if (now != r.StartState && !IdleStates.Contains(now))
                    return true;
                if (r.Anim.IsInTransition(0))
                {
                    int next = r.Anim.GetNextAnimatorStateInfo(0).fullPathHash;
                    return next != r.StartState && !IdleStates.Contains(next);
                }
            }
            catch (Exception) { }
            return false;
        }

        private int StopRuns(Func<Run, bool> which, EmoteEnd why)
        {
            int n = 0;
            for (int i = _runs.Count - 1; i >= 0; i--)
                if (which(_runs[i]))
                {
                    Stop(_runs[i]);
                    _runs.RemoveAt(i);
                    n++;
                }
            if (n > 0)
                Plugin.Log.LogInfo($"emote stopped ({why}) on {n} figure(s)");
            return n;
        }

        private void StopAll(EmoteEnd why, bool tell)
        {
            bool own = _runs.Any(r => r.Local);
            StopRuns(_ => true, why);
            if (tell && own)
                AvatarSync.SendEmote(0, ++_localSeq);
        }

        private void Stop(Run r)
        {
            _runUid.Remove(r);
            try
            {
                if (r.Graph.IsValid())
                    r.Graph.Destroy();
                // back to the pose before the emote, then let the game's controller write its own pose right away
                for (int i = 0; i < r.Bones.Length; i++)
                    if (r.Bones[i] != null)
                    {
                        r.Bones[i].localPosition = r.BonePos[i];
                        r.Bones[i].localRotation = r.BoneRot[i];
                    }
                if (r.Anim != null)
                {
                    r.Anim.applyRootMotion = r.RootMotion;
                    if (r.Anim.isActiveAndEnabled)
                        r.Anim.Update(0f);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("emote stop: " + e.Message); }
        }
    }
}
