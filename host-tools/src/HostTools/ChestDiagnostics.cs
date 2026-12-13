using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace HostTools
{
    /// <summary>
    /// Task 017: on the host, recomputes why a new chest (or weapon space) lands on a certain node,
    /// and writes the scoring to a file. Read only, changes nothing in the game.
    /// </summary>
    internal static class ChestDiagnostics
    {
        private static ConfigEntry<bool> _enabled;
        private static string _file;
        private static int _replacingIndex = -1;

        private static readonly AccessTools.FieldRef<GameBoardController, List<BoardNode>> PotentialRef =
            AccessTools.FieldRefAccess<GameBoardController, List<BoardNode>>("m_potentialGoalBoardNodes");
        private static readonly AccessTools.FieldRef<GameBoardController, BoardNode[]> WeaponNodesRef =
            AccessTools.FieldRefAccess<GameBoardController, BoardNode[]>("weaponNodes");
        private static readonly AccessTools.FieldRef<GameBoardController, BoardNodeTransition[]> TransitionsRef =
            AccessTools.FieldRefAccess<GameBoardController, BoardNodeTransition[]>("m_boardDistanceCheckingAllowedTransitions");

        public static void Bind(ConfigFile cfg)
        {
            _enabled = cfg.Bind("Diagnostics", "ChestLog", true,
                MenuText.Desc("Host: bei jeder neuen Truhe die Wertung aller möglichen Felder nach BepInEx/data/host-tools/chest-log schreiben. Nur lesend.",
                    "Truhen-Log", "Chest log",
                    "Host: log the score of all possible spaces for every new chest to BepInEx/data/host-tools/chest-log. Read only.", "Diagnose", "Diagnostics"));
        }

        private static string LogDir =>
            Path.Combine(Path.Combine(Path.Combine(Paths.BepInExRootPath, "data"), "host-tools"), "chest-log");

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.Start))]
        private static void BoardStart()
        {
            _file = null;
            _replacingIndex = -1;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.SpawnNewGoal))]
        private static void BeforeSpawnNewGoal(int index) => _replacingIndex = index;

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), nameof(GameBoardController.SpawnNewGoal))]
        private static void AfterSpawnNewGoal() => _replacingIndex = -1;

        [HarmonyPostfix, HarmonyPatch(typeof(GameBoardController), "GetGoalSpawnNodeIndex")]
        private static void AfterGetGoalSpawnNodeIndex(GameBoardController __instance, bool isWeapon, short __result)
        {
            try
            {
                if (!_enabled.Value)
                    return;
                Write(__instance, isWeapon, __result);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Chest diagnostics: " + e);
            }
        }

        private static void Write(GameBoardController board, bool isWeapon, short chosen)
        {
            var transitions = TransitionsRef(board);
            BoardNode[] goals = board.GoalNode ?? new BoardNode[0];
            BoardNode[] weapons = WeaponNodesRef(board) ?? new BoardNode[0];

            var players = new List<(string Name, BoardNode Node)>();
            for (int k = 0; k < GameManager.PlayerCount; k++)
            {
                GamePlayer gp = GameManager.GetPlayerAt(k);
                players.Add((gp?.Name ?? ("Player " + k), gp?.BoardObject?.CurrentNode));
            }

            var candidates = new List<SpawnCandidate>();
            foreach (BoardNode node in PotentialRef(board))
            {
                bool occupied = false;
                foreach (BoardNode g in goals)
                    if (g != null && g.NodeID == node.NodeID)
                        occupied = true;

                var terms = new List<SpawnTerm>();
                if (!occupied)
                {
                    foreach (var p in players)
                        if (p.Node != null)
                            terms.Add(new SpawnTerm("from " + p.Name, board.DistToNode(p.Node, node, transitions)));
                    for (int l = 0; l < goals.Length; l++)
                    {
                        if (goals[l] == null)
                            continue;
                        terms.Add(new SpawnTerm($"to chest {l}", board.DistToNode(node, goals[l], transitions)));
                        terms.Add(new SpawnTerm($"from chest {l}", board.DistToNode(goals[l], node, transitions)));
                    }
                    for (int m = 0; m < weapons.Length; m++)
                        if (weapons[m] != null)
                            terms.Add(new SpawnTerm($"from weapon space {m}", board.DistToNode(weapons[m], node, transitions)));
                }
                candidates.Add(new SpawnCandidate(node.NodeID, Label(node), occupied, terms));
            }

            string kind = isWeapon ? "Weapon space" : "Chest";
            string header = $"{DateTime.Now:HH:mm:ss} turn {board.CurTurnNum}: {SpawnDiagnosis.NewObject(isWeapon)}";
            if (!isWeapon && _replacingIndex >= 0 && _replacingIndex < goals.Length && goals[_replacingIndex] != null)
                header += $" (replaces chest {_replacingIndex} on {Label(goals[_replacingIndex])})";

            var playerLines = new List<string>();
            foreach (var p in players)
                playerLines.Add(p.Name + " on " + (p.Node != null ? Label(p.Node) : "?"));
            var objectLines = new List<string>();
            for (int l = 0; l < goals.Length; l++)
                if (goals[l] != null)
                    objectLines.Add($"Chest {l} on {Label(goals[l])}");

            string report = SpawnDiagnosis.Report(header, candidates, chosen, playerLines, objectLines: objectLines);
            Directory.CreateDirectory(LogDir);
            if (_file == null)
            {
                string map = GameManager.CurMap != null ? GameManager.CurMap.mapName : "?";
                _file = Path.Combine(LogDir, $"Chests_{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                File.AppendAllText(_file, $"Map: {map}\n\n");
            }
            File.AppendAllText(_file, report + "\n");
            Plugin.Log.LogInfo("Chest diagnostics: " + SpawnDiagnosis.Summary(kind, candidates, chosen) + " → " + _file);
        }

        private static string Label(BoardNode n) => $"node {n.NodeID} ({n.CurrentNodeType}, {n.name})";
    }
}
