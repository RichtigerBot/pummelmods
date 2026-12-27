using System;
using System.Linq;
using HostTools;
using Xunit;

public class SaveBackupsTests
{
    private static readonly DateTime T = new DateTime(2026, 11, 28, 21, 30, 5);

    [Fact]
    public void File_name_and_back()
    {
        string n = SaveBackups.FileName(T, 6);
        Assert.Equal("BoardSaves_20261128-213005_Zug07.pps", n);
        Assert.Equal(T, SaveBackups.ParseTime(n));
    }

    [Theory]
    [InlineData("BoardSaves.pps")]
    [InlineData("other.txt")]
    [InlineData("BoardSaves_broken.pps")]
    [InlineData(null)]
    public void Other_files_have_no_time(string n)
    {
        Assert.Null(SaveBackups.ParseTime(n));
    }

    [Fact]
    public void Count_limit_oldest_first()
    {
        var names = Enumerable.Range(0, 5).Select(i => SaveBackups.FileName(T.AddMinutes(i), i)).ToList();
        var del = SaveBackups.SelectToDelete(names, keepCount: 3, maxAgeDays: 0, now: T.AddHours(1));
        Assert.Equal(new[] { names[1], names[0] }, del);
    }

    [Fact]
    public void Age_limit()
    {
        var alt = SaveBackups.FileName(T.AddDays(-40), 0);
        var neu = SaveBackups.FileName(T.AddDays(-1), 1);
        var del = SaveBackups.SelectToDelete(new[] { alt, neu }, 0, 30, T);
        Assert.Equal(new[] { alt }, del);
    }

    [Fact]
    public void Newest_always_stays()
    {
        var alt = SaveBackups.FileName(T.AddDays(-100), 0);
        Assert.Empty(SaveBackups.SelectToDelete(new[] { alt }, 1, 30, T));
    }

    [Fact]
    public void Other_files_are_never_deleted()
    {
        var del = SaveBackups.SelectToDelete(new[] { "BoardSaves.pps", "note.txt" }, 1, 1, T);
        Assert.Empty(del);
    }

    [Fact]
    public void Zero_means_no_limit()
    {
        var names = Enumerable.Range(0, 10).Select(i => SaveBackups.FileName(T.AddDays(-i * 50), i)).ToList();
        Assert.Empty(SaveBackups.SelectToDelete(names, 0, 0, T));
    }
}

public class SaveRequestTests
{
    [Fact]
    public void Queue_and_force_on_save()
    {
        var r = new SaveRequest();
        Assert.Equal(SaveHint.Queued, r.Press(true, true));
        Assert.True(r.Pending);
        Assert.True(r.OnGameSave(gameWantsDisk: false, out bool manual));
        Assert.True(manual);
        Assert.False(r.Pending);
    }

    [Fact]
    public void Without_request_the_game_decides()
    {
        var r = new SaveRequest();
        Assert.False(r.OnGameSave(false, out bool m1));
        Assert.False(m1);
        Assert.True(r.OnGameSave(true, out bool m2));
        Assert.False(m2);
    }

    [Fact]
    public void Press_twice()
    {
        var r = new SaveRequest();
        r.Press(true, true);
        Assert.Equal(SaveHint.AlreadyQueued, r.Press(true, true));
    }

    [Fact]
    public void Not_host_or_no_board()
    {
        var r = new SaveRequest();
        Assert.Equal(SaveHint.NotHost, r.Press(false, true));
        Assert.Equal(SaveHint.NoBoard, r.Press(true, false));
        Assert.False(r.Pending);
    }

    [Fact]
    public void Message_only_on_manual_save()
    {
        Assert.Equal("Spielstand gespeichert (Zug 3).", SaveRequest.Saved(2, true, false));
        Assert.Null(SaveRequest.Saved(2, false, false));
        Assert.Equal("Game saved (turn 3).", SaveRequest.Saved(2, true, true));
    }

    [Theory]
    [InlineData(SaveHint.Queued, "Spielstand wird zu Beginn des nächsten Zugs gespeichert.", "The game will be saved at the start of the next turn.")]
    [InlineData(SaveHint.AlreadyQueued, "Speichern ist schon vorgemerkt.", "Saving is already queued.")]
    [InlineData(SaveHint.NotHost, "Nur der Host kann speichern.", "Only the host can save.")]
    [InlineData(SaveHint.NoBoard, "Speichern geht nur während einer Brett-Partie.", "Saving only works during a board match.")]
    public void Hint_text_in_both_languages(SaveHint hint, string de, string en)
    {
        Assert.Equal(de, SaveRequest.Text(hint, false));
        Assert.Equal(en, SaveRequest.Text(hint, true));
    }
}
