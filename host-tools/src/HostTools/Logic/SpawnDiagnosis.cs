using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace HostTools
{
    /// <summary>A distance that goes into the score of a node (e.g. "Spieler Anna → Feld").</summary>
    public sealed class SpawnTerm
    {
        public SpawnTerm(string source, int distance)
        {
            Source = source;
            Distance = distance;
        }

        public string Source { get; }
        public int Distance { get; }
    }

    /// <summary>A possible node for a new chest, with all distances as in the game.</summary>
    public sealed class SpawnCandidate
    {
        public SpawnCandidate(int nodeId, string label, bool occupiedByGoal, IEnumerable<SpawnTerm> terms)
        {
            NodeId = nodeId;
            Label = label;
            OccupiedByGoal = occupiedByGoal;
            Terms = terms?.ToList() ?? new List<SpawnTerm>();
        }

        public int NodeId { get; }
        public string Label { get; }
        /// <summary>A chest is already on it: the game then gives -1000.</summary>
        public bool OccupiedByGoal { get; }
        public IReadOnlyList<SpawnTerm> Terms { get; }

        public int Score => OccupiedByGoal ? SpawnDiagnosis.Occupied
            : Terms.Count == 0 ? 0
            : Terms.Min(t => t.Distance);

        /// <summary>The distance that decides the score (the smallest).</summary>
        public SpawnTerm Limiting => OccupiedByGoal || Terms.Count == 0 ? null : Terms.OrderBy(t => t.Distance).First();

        public bool HasUnreachable => Terms.Any(t => t.Distance >= SpawnDiagnosis.Unreachable);
    }

    /// <summary>
    /// Recomputes the node choice of GameBoardController.GetGoalSpawnNodeIndex: score = smallest distance,
    /// sorted descending, random among the first <see cref="PoolSize"/>.
    /// </summary>
    public static class SpawnDiagnosis
    {
        public const int PoolSize = 15;
        public const int Occupied = -1000;
        public const int Unreachable = 1000;

        /// <summary>Ranking as in the game (descending by score; on a tie the order in the game is random).</summary>
        public static List<SpawnCandidate> Rank(IEnumerable<SpawnCandidate> candidates) =>
            candidates.OrderByDescending(c => c.Score).ThenBy(c => c.NodeId).ToList();

        /// <summary>Smallest score that can end up in the pool, for sure or through a tie.</summary>
        public static int? PoolCutoff(IReadOnlyList<SpawnCandidate> ranked) =>
            ranked.Count == 0 ? (int?)null : ranked[System.Math.Min(ranked.Count, PoolSize) - 1].Score;

        /// <summary>Part of the heading: "new chest" or "new weapon space".</summary>
        public static string NewObject(bool isWeapon) => isWeapon ? "new weapon space" : "new chest";

        public static string Report(string header, IEnumerable<SpawnCandidate> candidates, int chosenNodeId,
            IEnumerable<string> playerLines, int listTop = 25, IEnumerable<string> objectLines = null)
        {
            var ranked = Rank(candidates);
            var sb = new StringBuilder();
            sb.AppendLine("=== " + header);
            foreach (string p in playerLines ?? Enumerable.Empty<string>())
                sb.AppendLine("Players: " + p);
            foreach (string o in objectLines ?? Enumerable.Empty<string>())
                sb.AppendLine("On the board: " + o);

            int? cutoff = PoolCutoff(ranked);
            int free = ranked.Count(c => !c.OccupiedByGoal);
            sb.AppendLine($"Possible nodes: {ranked.Count} (free: {free}). Pool: the best {System.Math.Min(ranked.Count, PoolSize)}.");
            if (cutoff.HasValue)
            {
                int tiedAbove = ranked.Count(c => c.Score > cutoff.Value);
                int tiedAt = ranked.Count(c => c.Score == cutoff.Value);
                int slots = System.Math.Min(ranked.Count, PoolSize) - tiedAbove;
                sb.AppendLine(tiedAt > slots
                    ? $"Pool limit: score {cutoff}. {tiedAt} nodes have exactly this score, {slots} of them {(slots == 1 ? "gets" : "get")} into the pool at random."
                    : $"Pool limit: score {cutoff}.");
            }

            int unreachable = ranked.Count(c => !c.OccupiedByGoal && c.HasUnreachable);
            if (unreachable > 0)
                sb.AppendLine($"Note: {unreachable} nodes have at least one distance of {Unreachable} (no path found, counts as far away).");

            int idx = ranked.FindIndex(c => c.NodeId == chosenNodeId);
            if (idx < 0)
                sb.AppendLine($"Chosen: node {chosenNodeId} (not among the possible nodes, fallback of the game).");
            else
            {
                var c = ranked[idx];
                sb.AppendLine($"Chosen: {c.Label}, rank {idx + 1}, score {c.Score}{LimitText(c)}.");
            }

            sb.AppendLine("Ranking (rank. node: score, limited by; * = chosen, | = pool limit):");
            int shown = System.Math.Min(ranked.Count, listTop);
            for (int i = 0; i < ranked.Count; i++)
            {
                if (i >= shown && i != idx)
                    continue;
                if (i == idx && idx > shown)
                    sb.AppendLine("  …");
                var c = ranked[i];
                string mark = i == idx ? "*" : " ";
                sb.AppendLine($" {mark}{i + 1,3}. {c.Label}: {Display(c)}{LimitText(c)}{(c.HasUnreachable && !c.OccupiedByGoal ? " [1000]" : "")}");
                if (i == PoolSize - 1 && ranked.Count > PoolSize)
                    sb.AppendLine("  | ----- pool limit -----");
            }
            if (ranked.Count > shown && idx < shown)
                sb.AppendLine($"  … {ranked.Count - shown} more");
            return sb.ToString();
        }

        /// <summary>One line for the BepInEx log.</summary>
        public static string Summary(string kind, IEnumerable<SpawnCandidate> candidates, int chosenNodeId)
        {
            var ranked = Rank(candidates);
            int idx = ranked.FindIndex(c => c.NodeId == chosenNodeId);
            if (idx < 0)
                return $"{kind}: node {chosenNodeId} (fallback), {ranked.Count} possible nodes.";
            var c = ranked[idx];
            return $"{kind}: {c.Label}, rank {idx + 1} of {ranked.Count}, score {c.Score}{LimitText(c)}.";
        }

        private static string Display(SpawnCandidate c) => c.OccupiedByGoal ? "occupied" : c.Score.ToString();

        private static string LimitText(SpawnCandidate c)
        {
            var l = c.Limiting;
            return l == null ? "" : $" ({l.Source})";
        }
    }
}
