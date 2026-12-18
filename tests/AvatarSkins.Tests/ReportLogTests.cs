using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

/// <summary>Task 029: notes "looks wrong" from the radial menu.</summary>
public class ReportLogTests
{
    private static readonly ExpressionControl Coat = new ExpressionControl
        { Name = "Coat", Path = "Clothes / Tops", Param = "coat", Kind = "toggle", Options = new[] { "off", "on" } };

    private static JObject Report(string id, string note = null, ExpressionControl c = null) =>
        ReportLog.Build(id, new DateTime(2026, 12, 16, 18, 5, 0), "0.8.1", "test_Mika.vrm", null, "Clothes", c, 1,
            new Dictionary<string, int> { ["coat"] = 1, ["hue"] = 40 }, note);

    [Fact]
    public void Report_names_entry_value_and_state()
    {
        var o = Report("a", "  Ärmel fehlt\r\nlinks ", Coat);
        Assert.Equal("on", (string)o["entry"]["option"]);
        Assert.Equal("Clothes / Tops", (string)o["entry"]["path"]);
        Assert.Equal(40, (int)o["state"]["hue"]);
        Assert.Equal("Ärmel fehlt\nlinks", (string)o["note"]);
        Assert.Null(Report("b")["entry"]); // whole avatar
        Assert.Equal("", (string)Report("b")["note"]);
        Assert.Equal(ReportLog.MaxNote, ReportLog.CleanNote(new string('x', 900)).Length);
        Assert.Equal("35 %", ReportLog.Option(new ExpressionControl { Kind = "radial" }, 35));
    }

    [Fact]
    public void Reports_are_appended_and_only_the_wanted_one_is_taken_back()
    {
        string dir = Path.Combine(Path.GetTempPath(), "reports-" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "reports.jsonl");
        try
        {
            Assert.False(ReportLog.Remove(file, "a"));
            ReportLog.Append(file, Report("a", "Zeile 1\nZeile 2"));
            File.AppendAllText(file, "{\"id\":\"brok"); // the game ended while writing
            ReportLog.Append(file, Report("b"));
            ReportLog.Append(file, Report("c"));
            Assert.Equal(4, File.ReadAllLines(file).Length);
            Assert.True(ReportLog.Remove(file, "b"));
            var lines = File.ReadAllLines(file);
            Assert.Equal(3, lines.Length);
            Assert.Equal("Zeile 1\nZeile 2", (string)JObject.Parse(lines[0])["note"]);
            Assert.Equal("{\"id\":\"brok", lines[1]);
            Assert.Equal("c", (string)JObject.Parse(lines.Last())["id"]);
            Assert.False(ReportLog.Remove(file, "b"));
        }
        finally { Directory.Delete(dir, true); }
    }
}
