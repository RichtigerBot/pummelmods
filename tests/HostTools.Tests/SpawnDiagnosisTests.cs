using System.Linq;
using HostTools;
using Xunit;

public class SpawnDiagnosisTests
{
    private static SpawnCandidate C(int id, params int[] dists) =>
        new SpawnCandidate(id, "node " + id, false, dists.Select((d, i) => new SpawnTerm("Q" + i, d)));

    [Fact]
    public void Score_is_smallest_distance()
    {
        var c = new SpawnCandidate(1, "A", false, new[] { new SpawnTerm("Anna", 7), new SpawnTerm("chest 2", 3) });
        Assert.Equal(3, c.Score);
        Assert.Equal("chest 2", c.Limiting.Source);
    }

    [Fact]
    public void Occupied_node_has_minus_1000()
    {
        var c = new SpawnCandidate(1, "A", true, new[] { new SpawnTerm("Anna", 7) });
        Assert.Equal(SpawnDiagnosis.Occupied, c.Score);
        Assert.Null(c.Limiting);
    }

    [Fact]
    public void Ranking_descending()
    {
        var r = SpawnDiagnosis.Rank(new[] { C(1, 2), C(2, 9), C(3, 5) });
        Assert.Equal(new[] { 2, 3, 1 }, r.Select(c => c.NodeId));
    }

    [Fact]
    public void Limit_is_score_at_rank_15()
    {
        var cands = Enumerable.Range(1, 20).Select(i => C(i, i)).ToList();
        var r = SpawnDiagnosis.Rank(cands);
        Assert.Equal(6, SpawnDiagnosis.PoolCutoff(r));
    }

    [Fact]
    public void Limit_with_fewer_than_15_nodes_is_last()
    {
        var r = SpawnDiagnosis.Rank(new[] { C(1, 4), C(2, 8) });
        Assert.Equal(4, SpawnDiagnosis.PoolCutoff(r));
        Assert.Null(SpawnDiagnosis.PoolCutoff(SpawnDiagnosis.Rank(new SpawnCandidate[0])));
    }

    [Fact]
    public void Report_names_chosen_node_with_rank_and_reason()
    {
        var cands = new[]
        {
            new SpawnCandidate(1, "node 1", false, new[] { new SpawnTerm("Anna", 12) }),
            new SpawnCandidate(2, "node 2", false, new[] { new SpawnTerm("Anna", 4), new SpawnTerm("Ben", 9) }),
        };
        string rep = SpawnDiagnosis.Report("Chest 0", cands, 2, new[] { "Anna on node 7" });
        Assert.Contains("Chosen: node 2, rank 2, score 4 (Anna)", rep);
        Assert.Contains("Players: Anna on node 7", rep);
        Assert.Contains("*  2. node 2", rep);
    }

    [Fact]
    public void Report_warns_on_distance_1000()
    {
        var cands = new[] { C(1, 1000, 1000), C(2, 3) };
        string rep = SpawnDiagnosis.Report("T", cands, 1, null);
        Assert.Contains("1 nodes have at least one distance of 1000", rep);
        Assert.Contains("[1000]", rep);
    }

    [Fact]
    public void Report_shows_tie_at_the_limit()
    {
        var cands = Enumerable.Range(1, 10).Select(i => C(i, 9))
            .Concat(Enumerable.Range(11, 10).Select(i => C(i, 5))).ToList();
        string rep = SpawnDiagnosis.Report("T", cands, 3, null);
        Assert.Contains("10 nodes have exactly this score, 5 of them get into the pool at random", rep);
    }

    [Fact]
    public void Tie_with_one_slot_in_singular()
    {
        var cands = Enumerable.Range(1, 14).Select(i => C(i, 20))
            .Concat(Enumerable.Range(15, 2).Select(i => C(i, 9))).ToList();
        string rep = SpawnDiagnosis.Report("T", cands, 3, null);
        Assert.Contains("2 nodes have exactly this score, 1 of them gets into the pool at random", rep);
    }

    [Fact]
    public void Chests_on_the_board_not_as_players()
    {
        string rep = SpawnDiagnosis.Report("T", new[] { C(1, 3) }, 1, new[] { "Anna on node 7" },
            objectLines: new[] { "Chest 0 on node 14" });
        Assert.Contains("On the board: Chest 0 on node 14", rep);
        Assert.DoesNotContain("Players: (Chest", rep);
        Assert.DoesNotContain("Players: Chest", rep);
    }

    [Theory]
    [InlineData(false, "new chest")]
    [InlineData(true, "new weapon space")]
    public void Heading_names_the_object(bool isWeapon, string expected) =>
        Assert.Equal(expected, SpawnDiagnosis.NewObject(isWeapon));

    [Fact]
    public void Report_shows_chosen_also_outside_the_list()
    {
        var cands = Enumerable.Range(1, 40).Select(i => C(i, 100 - i)).ToList();
        string rep = SpawnDiagnosis.Report("T", cands, 40, null, listTop: 5);
        Assert.Contains("* 40. node 40", rep);
        Assert.Contains("  …", rep);
    }

    [Fact]
    public void Fallback_when_node_not_possible()
    {
        string rep = SpawnDiagnosis.Report("T", new[] { C(1, 3) }, 99, null);
        Assert.Contains("node 99 (not among the possible nodes", rep);
        Assert.Contains("fallback", SpawnDiagnosis.Summary("Chest", new[] { C(1, 3) }, 99));
    }

    [Fact]
    public void Summary_one_line()
    {
        string s = SpawnDiagnosis.Summary("Chest", new[] { C(1, 3), C(2, 8) }, 1);
        Assert.Equal("Chest: node 1, rank 2 of 2, score 3 (Q0).", s);
    }
}
