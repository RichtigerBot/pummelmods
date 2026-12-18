using System.Collections.Generic;
using System.IO;
using AvatarSkins;
using Xunit;

public class AvatarSearchTests
{
    private static readonly List<string> Files = new List<string> { "Ember PC.vrm", "FERN.vrm", "test_Mika.vrm", "test_Miyuki.vrm", "" };
    private static string Name(string f) => f.Length == 0 ? "Default figure" : Path.GetFileNameWithoutExtension(f);

    [Fact]
    public void Search_finds_all_words_in_any_case()
    {
        var none = new List<string>();
        Assert.Equal(Files, AvatarSearch.Rows(Files, "", none, Name));
        Assert.Equal(new[] { "test_Mika.vrm", "test_Miyuki.vrm" }, AvatarSearch.Rows(Files, " MI ", none, Name));
        Assert.Equal(new[] { "Ember PC.vrm" }, AvatarSearch.Rows(Files, "pc emb", none, Name));
        Assert.Equal(new[] { "" }, AvatarSearch.Rows(Files, "default", none, Name));
        Assert.Empty(AvatarSearch.Rows(Files, "vrm", none, Name));  // the name counts, not the extension
    }

    [Fact]
    public void Favourites_come_first()
    {
        var favs = AvatarSearch.Favourites("TEST_miyuki.vrm|gone.vrm|FERN.vrm");
        Assert.Equal(new[] { "FERN.vrm", "test_Miyuki.vrm", "Ember PC.vrm", "test_Mika.vrm", "" }, AvatarSearch.Rows(Files, "", favs, Name));
        Assert.Equal(new[] { "test_Miyuki.vrm", "test_Mika.vrm" }, AvatarSearch.Rows(Files, "mi", favs, Name));
    }

    [Fact]
    public void Star_switches_a_favourite_and_keeps_missing_files()
    {
        string cfg = AvatarSearch.Toggle(null, "a; b=1.vrm");
        Assert.Equal("a; b=1.vrm", cfg);
        cfg = AvatarSearch.Toggle(cfg + "|gone.vrm", "C.vrm");
        Assert.Equal("a; b=1.vrm|gone.vrm|C.vrm", cfg);
        Assert.Equal("a; b=1.vrm|gone.vrm", AvatarSearch.Toggle(cfg, "c.VRM"));
        Assert.Equal(cfg, AvatarSearch.Toggle(cfg, ""));            // the game's figure has no star
        Assert.False(AvatarSearch.IsFavourite(AvatarSearch.Favourites(""), ""));
    }

    [Fact]
    public void Typing_edits_the_query()
    {
        Assert.Equal("ab", AvatarSearch.Type("a", 'b'));
        Assert.Equal("a", AvatarSearch.Type("ab", '\b'));
        Assert.Equal("", AvatarSearch.Type("", '\b'));
        Assert.Equal("a", AvatarSearch.Type("a", '\n'));
        Assert.Equal(40, AvatarSearch.Type(new string('x', 40), 'y').Length);
    }

    [Fact]
    public void Animation_runs_only_when_the_level_changes()
    {
        var a = new RadialAnim();
        a.Start();
        a.Tick(2f, 0, true);                          // long frame while the preview is built
        Assert.InRange(a.OpenAlpha, 0.1f, 0.6f);
        Assert.Equal(1f, a.LevelAlpha);               // opening is no level change
        for (int i = 0; i < 20; i++) a.Tick(0.02f, 0, true);
        Assert.Equal(1f, a.OpenScale, 4);
        a.Tick(0.016f, 1, true);                      // into a submenu: grows
        Assert.True(a.LevelAlpha < 0.1f && a.LevelScale < 0.85f);
        for (int i = 0; i < 20; i++) a.Tick(0.016f, 1, true);
        Assert.Equal(1f, a.LevelScale, 4);
        a.Tick(0.016f, 0, true);                      // back: shrinks
        Assert.True(a.LevelScale > 1.05f);
        a.Tick(0.016f, 1, false);                     // switched off
        Assert.Equal(1f, a.LevelScale, 4);
        Assert.Equal(1f, a.LevelAlpha, 4);
    }

    [Fact]
    public void Star_is_filled_or_hollow()
    {
        const int n = 64;
        byte At(byte[] px, int x, int y) => px[(y * n + x) * 4 + 3];
        var full = RadialArt.Star(n, true);
        var line = RadialArt.Star(n, false);
        Assert.Equal(255, At(full, 32, 32));
        Assert.Equal(0, At(line, 32, 32));
        Assert.Equal(0, At(full, 2, 2));
        Assert.True(At(full, 32, 56) > 200 && At(line, 32, 56) > 200); // top point
        Assert.Equal(0, At(full, 32, 8));                              // notch at the bottom
    }
}
