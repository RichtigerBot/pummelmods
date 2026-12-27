using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>One emote of the emote wheel (task 030): a game animation clip found by name.</summary>
    public sealed class EmoteDef
    {
        /// <summary>Number sent to the other players (1..255, 0 = stop). Never reuse a number for another emote.</summary>
        public byte Id;
        /// <summary>English label (key for <see cref="Loc"/>).</summary>
        public string Label = "";
        /// <summary>Kind shown in the wheel: dance, gesture or taunt.</summary>
        public string Group = "";
        /// <summary>Clip names in the game, first match wins (exact, case-insensitive).</summary>
        public string[] Clips = new string[0];
        /// <summary>How often the clip plays in a row (very short clips more than once). Then the emote ends; it never restarts by itself.</summary>
        public int Repeat = 1;
        /// <summary>Shown in the wheel while the game has not loaded the clip yet (English, key for <see cref="Loc"/>).</summary>
        public string Missing = "not loaded yet";
        /// <summary>Asset bundle of the clip below StreamingAssets/aa/StandaloneWindows64, loaded by the mod at start when the
        /// game itself only loads it in one minigame (null = the figure's controller brings it along).</summary>
        public string Bundle;
    }

    /// <summary>Why an emote ended (logged; local reasons are sent as "stop" to the others).</summary>
    public enum EmoteEnd { None, Key, Moved, Turn, Action, Finished, Scene, Remote, Replaced }

    public static class EmoteRules
    {
        /// <summary>Distance in metres the figure may move sideways before the emote stops.</summary>
        public const float MoveTolerance = 0.05f;
        /// <summary>Height in metres the ground may carry a standing figure up or down: ice floes on the board float on waves
        /// (up to 0.41 m on Winterglow). Jumps and falls end the emote through the game's controller state.</summary>
        public const float HeightTolerance = 0.6f;
        /// <summary>Movement is ignored right after the start (the clip itself may nudge the figure).</summary>
        public const float MoveGrace = 0.25f;

        /// <summary>
        /// Checks a running emote. <paramref name="moved"/> is the sideways distance and <paramref name="height"/> the height
        /// difference of the figure from where the emote started, <paramref name="turnKey"/> changes when the turn or the board state changes, <paramref name="acted"/> is
        /// true when the game started an action on the figure (jump, hit, dice, item…). The emote plays
        /// <paramref name="repeat"/> times, then ends; the figure goes back to the game's own pose.
        /// </summary>
        public static EmoteEnd Check(float elapsed, float clipLength, int repeat, float moved, float height, bool acted, string startTurnKey, string turnKey)
        {
            if (startTurnKey != turnKey)
                return EmoteEnd.Turn;
            if (acted)
                return EmoteEnd.Action;
            if (elapsed >= MoveGrace && (moved > MoveTolerance || Math.Abs(height) > HeightTolerance))
                return EmoteEnd.Moved;
            if (elapsed >= Duration(clipLength, repeat))
                return EmoteEnd.Finished;
            return EmoteEnd.None;
        }

        public static float Duration(float clipLength, int repeat) => Math.Max(0.1f, clipLength) * Math.Max(1, repeat);

        /// <summary>
        /// The figure hangs in the air (spawn drop, jump, fall): an emote would freeze it there. The lobby card figure never
        /// sets "Grounded" but stands in an idle state, so only "not grounded and not idle" counts.
        /// </summary>
        public static bool Airborne(bool hasGrounded, bool grounded, bool idleState) => hasGrounded && !grounded && !idleState;

        /// <summary>Minigame phases in which the host's rule applies (from loading to the end of play; the score screen is free).</summary>
        public static bool MinigamePhase(int state) => state >= 1 && state <= 8 || state >= 10;

        /// <summary>Emotes are possible now: outside minigames always, in a minigame only if the host allows it.</summary>
        public static bool Allowed(bool inMinigame, bool hostAllowsMinigames) => !inMinigame || hostAllowsMinigames;

        /// <summary>Lobby value of the host's rule: missing (host without this version) counts as allowed.</summary>
        public static bool ParseMinigameRule(string lobbyValue) => lobbyValue != "0";

        /// <summary>The wheel key: with the wheel closed and an emote running it stops the emote, otherwise it opens the wheel.</summary>
        public static bool KeyStops(bool wheelOpen, bool emoteRunning) => !wheelOpen && emoteRunning;

        /// <summary>Reasons the others learn by a "stop" message (they cannot see a key press or a timeout themselves).</summary>
        public static bool SendStop(EmoteEnd end) =>
            end == EmoteEnd.Key || end == EmoteEnd.Moved || end == EmoteEnd.Turn || end == EmoteEnd.Action;
    }

    public static class EmoteCatalog
    {
        /// <summary>Wheel order. Ids are part of the network protocol: add new ones at the end with a new number.</summary>
        public static readonly IReadOnlyList<EmoteDef> All = new List<EmoteDef>
        {
            // clip names, lengths and loop flags from the game's bundles (Pummel Party 1.14, scanned 2026-12-26)
            Preload(E(1, "Swing dance", Dance, 1, "SwingDancing"), "minigames-rockinrhythm_assets_assets/minigames/rhythm/swingdancing.fbx.bundle"),        // 18.1 s, Rockin' Rhythm (loaded once that minigame ran)
            E(2, "Victory dance", Dance, 1, "Victory1"),          // 8.5 s, score screen
            E(3, "Victory pose", Dance, 1, "Victory2"),           // 4.5 s
            E(4, "Wave", Gesture, 1, "TwoHandWave"),              // 3.2 s
            E(5, "Look around", Gesture, 1, "IdleLookOverShoulder"),
            E(6, "Bored", Gesture, 1, "IdleKickGround"),
            E(7, "Shadow boxing", Gesture, 3, "PunchingLeft"),   // 1.05 s, three times
            E(8, "Disappointed", Taunt, 1, "Defeat1"),
            E(9, "Sad", Taunt, 1, "Defeat2"),
            E(10, "Despair", Taunt, 1, "Defeat3"),
            E(11, "Dizzy", Taunt, 1, "DizzyIdle"),
            E(12, "Agony", Taunt, 1, "Agony"),
            E(13, "Ew!", Taunt, 1, "SpatInFace"),
            E(14, "Ground slam", Taunt, 1, "Slam"),
            E(15, "Belly flop", Taunt, 1, "HardLanding"),
        };

        public const string Dance = "Dances", Gesture = "Gestures", Taunt = "Taunts";
        /// <summary>Group order in the wheel.</summary>
        public static readonly string[] Groups = { Dance, Gesture, Taunt };

        private static EmoteDef E(byte id, string label, string group, int repeat, params string[] clips) =>
            new EmoteDef { Id = id, Label = label, Group = group, Repeat = repeat, Clips = clips };

        private static EmoteDef Preload(EmoteDef e, string bundle)
        {
            e.Bundle = bundle;
            return e;
        }

        public static List<EmoteDef> InGroup(string group)
        {
            var l = new List<EmoteDef>();
            foreach (var e in All)
                if (e.Group == group)
                    l.Add(e);
            return l;
        }

        public static EmoteDef ById(int id)
        {
            foreach (var e in All)
                if (e.Id == id)
                    return e;
            return null;
        }

        /// <summary>First clip name of the emote that is available (case-insensitive), otherwise null.</summary>
        public static string PickClip(EmoteDef e, ICollection<string> available)
        {
            if (e == null || available == null)
                return null;
            foreach (var want in e.Clips)
                foreach (var have in available)
                    if (string.Equals(want, have, StringComparison.OrdinalIgnoreCase))
                        return have;
            return null;
        }

        /// <summary>All clip names the catalog looks for (to keep copies of them when a scene loads them).</summary>
        public static HashSet<string> WantedClips()
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in All)
                foreach (var c in e.Clips)
                    s.Add(c);
            return s;
        }
    }
}
