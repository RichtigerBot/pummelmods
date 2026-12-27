using System.Collections.Generic;
using System.Linq;
using AvatarSkins;
using Xunit;

public class EmoteTests
{
    [Fact]
    public void Catalog_ids_are_unique_and_never_zero()
    {
        var ids = EmoteCatalog.All.Select(e => (int)e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.DoesNotContain(0, ids); // 0 = stop
    }

    [Fact]
    public void Every_emote_is_in_a_wheel_group_and_each_group_fits_one_ring()
    {
        Assert.All(EmoteCatalog.All, e => Assert.Contains(e.Group, EmoteCatalog.Groups));
        Assert.All(EmoteCatalog.Groups, g => Assert.InRange(EmoteCatalog.InGroup(g).Count, 1, RadialMenu.MaxPerRing));
        Assert.Contains(EmoteCatalog.All, e => e.Group == EmoteCatalog.Dance);
        Assert.Contains(EmoteCatalog.All, e => e.Group == EmoteCatalog.Gesture);
        Assert.Contains(EmoteCatalog.All, e => e.Group == EmoteCatalog.Taunt);
    }

    [Fact]
    public void Labels_and_groups_have_a_German_text()
    {
        foreach (var t in EmoteCatalog.All.Select(e => e.Label).Concat(EmoteCatalog.Groups).Concat(EmoteCatalog.All.Select(e => e.Missing)).Concat(new[] { "Emotes" }))
            Assert.True(Loc.German.ContainsKey(t), "missing German text: " + t);
    }

    [Fact]
    public void Swing_dance_is_read_from_the_game_files_others_come_with_the_figure()
    {
        Assert.EndsWith("swingdancing.fbx.bundle", EmoteCatalog.ById(1).Bundle);
        Assert.All(EmoteCatalog.All.Where(e => e.Id != 1), e => Assert.Null(e.Bundle));
    }

    [Fact]
    public void Lobby_card_figure_counts_as_standing_a_spawn_drop_as_airborne()
    {
        Assert.False(EmoteRules.Airborne(hasGrounded: true, grounded: false, idleState: true));  // lobby card: never grounded, idle
        Assert.True(EmoteRules.Airborne(hasGrounded: true, grounded: false, idleState: false));  // spawn drop, jump
        Assert.False(EmoteRules.Airborne(hasGrounded: true, grounded: true, idleState: false));  // on the ground
        Assert.False(EmoteRules.Airborne(hasGrounded: false, grounded: false, idleState: false)); // score screen controller
    }

    [Fact]
    public void Host_decides_about_emotes_in_minigames_score_screen_stays_free()
    {
        Assert.True(EmoteRules.Allowed(inMinigame: false, hostAllowsMinigames: false));
        Assert.False(EmoteRules.Allowed(inMinigame: true, hostAllowsMinigames: false));
        Assert.True(EmoteRules.Allowed(inMinigame: true, hostAllowsMinigames: true));
        Assert.False(EmoteRules.MinigamePhase(0));  // None
        Assert.True(EmoteRules.MinigamePhase(1));   // WaitingForLoad
        Assert.True(EmoteRules.MinigamePhase(7));   // Playing
        Assert.True(EmoteRules.MinigamePhase(8));   // PreScoreScreen
        Assert.False(EmoteRules.MinigamePhase(9));  // ShowScoreScreen
        Assert.True(EmoteRules.MinigamePhase(11));  // RoundStartWait
        Assert.True(EmoteRules.ParseMinigameRule("1"));
        Assert.True(EmoteRules.ParseMinigameRule(""));   // host without this version
        Assert.False(EmoteRules.ParseMinigameRule("0"));
        Assert.Contains(" Allow emotes during minigames (host)", Loc.German.Keys);
    }

    [Fact]
    public void Clip_is_picked_by_name_ignoring_case()
    {
        var e = new EmoteDef { Id = 99, Clips = new[] { "Missing", "TwoHandWave" } };
        Assert.Equal("twohandwave", EmoteCatalog.PickClip(e, new List<string> { "Victory1", "twohandwave" }));
        Assert.Null(EmoteCatalog.PickClip(e, new List<string> { "Victory1" }));
        Assert.Contains("SwingDancing", EmoteCatalog.WantedClips());
        Assert.Contains("swingdancing", EmoteCatalog.WantedClips());
    }

    [Fact]
    public void Running_emote_continues_while_nothing_changes()
    {
        Assert.Equal(EmoteEnd.None, EmoteRules.Check(2f, 3f, 1, 0.01f, 0f, false, "PlayTurns/7", "PlayTurns/7"));
    }

    [Fact]
    public void Moving_stops_the_emote_after_a_short_grace()
    {
        Assert.Equal(EmoteEnd.Moved, EmoteRules.Check(1f, 3f, 1, 0.2f, 0f, false, "", ""));
        Assert.Equal(EmoteEnd.None, EmoteRules.Check(0.1f, 3f, 1, 0.2f, 0f, false, "", "")); // first moment: the clip may nudge
    }

    [Theory]
    [InlineData(0.41f)]  // ice floe on Winterglow, crest to trough
    [InlineData(-0.41f)]
    public void Floating_ground_does_not_stop_the_emote(float height)
    {
        Assert.Equal(EmoteEnd.None, EmoteRules.Check(1f, 3f, 1, 0f, height, false, "PlayTurns/7", "PlayTurns/7"));
    }

    [Fact]
    public void Falling_far_or_walking_on_floating_ground_stops_the_emote()
    {
        Assert.Equal(EmoteEnd.Moved, EmoteRules.Check(1f, 3f, 1, 0f, -1f, false, "", ""));
        Assert.Equal(EmoteEnd.Moved, EmoteRules.Check(1f, 3f, 1, 0.06f, 0.2f, false, "", ""));
    }

    [Fact]
    public void Next_turn_or_board_state_stops_the_emote()
    {
        Assert.Equal(EmoteEnd.Turn, EmoteRules.Check(1f, 3f, 1, 0f, 0f, false, "PlayTurns/7", "PlayTurns/8"));
        Assert.Equal(EmoteEnd.Turn, EmoteRules.Check(1f, 3f, 1, 0f, 0f, false, "PlayTurns/7", "Minigame/7"));
    }

    [Fact]
    public void An_action_of_the_game_stops_the_emote_at_once()
    {
        Assert.Equal(EmoteEnd.Action, EmoteRules.Check(0.05f, 3f, 1, 0f, 0f, true, "", ""));
    }

    [Fact]
    public void Emote_plays_once_and_ends_it_never_loops_by_itself()
    {
        Assert.Equal(EmoteEnd.None, EmoteRules.Check(2.9f, 3f, 1, 0f, 0f, false, "", ""));
        Assert.Equal(EmoteEnd.Finished, EmoteRules.Check(3f, 3f, 1, 0f, 0f, false, "", ""));
        Assert.Equal(EmoteEnd.None, EmoteRules.Check(2f, 1f, 3, 0f, 0f, false, "", "")); // short clip: a few rounds
        Assert.Equal(EmoteEnd.Finished, EmoteRules.Check(3f, 1f, 3, 0f, 0f, false, "", ""));
        Assert.All(EmoteCatalog.All, e => Assert.InRange(e.Repeat, 1, 3));
    }

    [Fact]
    public void Wheel_key_stops_a_running_emote_otherwise_opens_the_wheel()
    {
        Assert.True(EmoteRules.KeyStops(wheelOpen: false, emoteRunning: true));
        Assert.False(EmoteRules.KeyStops(wheelOpen: false, emoteRunning: false));
        Assert.False(EmoteRules.KeyStops(wheelOpen: true, emoteRunning: true));
    }

    [Fact]
    public void Others_are_told_when_the_player_stops_or_moves()
    {
        Assert.True(EmoteRules.SendStop(EmoteEnd.Key));
        Assert.True(EmoteRules.SendStop(EmoteEnd.Moved));
        Assert.True(EmoteRules.SendStop(EmoteEnd.Turn));
        Assert.True(EmoteRules.SendStop(EmoteEnd.Action));
        Assert.False(EmoteRules.SendStop(EmoteEnd.Finished)); // they end it themselves at the same time
        Assert.False(EmoteRules.SendStop(EmoteEnd.Remote));
        Assert.False(EmoteRules.SendStop(EmoteEnd.Replaced)); // the new emote replaces it there too
    }

    [Fact]
    public void Emote_message_round_trips_and_stop_is_id_zero()
    {
        var b = SyncProtocol.Encode(SyncProtocol.Kind.Emote, SyncProtocol.NoSha, 4, 12);
        Assert.True(SyncProtocol.TryDecode(b, out var k, out _, out var id, out var seq, out _));
        Assert.Equal(SyncProtocol.Kind.Emote, k);
        Assert.Equal(4, id);
        Assert.Equal(12, seq);
        Assert.True(SyncProtocol.TryDecode(SyncProtocol.Encode(SyncProtocol.Kind.Emote, SyncProtocol.NoSha, 0, 13), out _, out _, out var stop, out _, out _));
        Assert.Equal(0, stop);
        var unknown = (byte[])b.Clone();
        unknown[0] = 7;
        Assert.False(SyncProtocol.TryDecode(unknown, out _, out _, out _, out _, out _)); // newer kinds are dropped
    }
}
