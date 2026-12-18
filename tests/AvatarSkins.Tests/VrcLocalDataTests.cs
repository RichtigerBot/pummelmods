using System.IO;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

public class VrcLocalDataTests
{
    private static ExpressionData Menu() => ExpressionData.FromJson(JObject.Parse(@"{""controls"": [
        {""name"": ""Tops"", ""param"": ""Tops"", ""kind"": ""choice"", ""values"": [0, 1, 2], ""options"": [""–"", ""Shirt"", ""None""],
         ""effects"": [{}, {}, {}]},
        {""name"": ""Hood"", ""param"": ""Hood"", ""kind"": ""toggle"", ""values"": [1, 0], ""options"": [""off"", ""on""], ""default"": 0,
         ""effects"": [{}, {}]},
        {""name"": ""Hue"", ""param"": ""Hair Hue"", ""kind"": ""radial"", ""values"": [0, 0.5, 1], ""effects"": [{}, {}, {}]}
    ]}"));

    private const string File1 = @"{""eyeHeight"": 1.2, ""animationParameters"": [
        {""name"": ""VRCEmote"", ""value"": 0}, {""name"": ""Tops"", ""value"": 2}, {""name"": ""Hood"", ""value"": 0},
        {""name"": ""Hair Hue"", ""value"": 0.374}, {""name"": ""Other"", ""value"": true}]}";

    [Fact]
    public void Values_become_menu_state()
    {
        var v = VrcLocalData.Parse(File1);
        Assert.Equal(5, v.Count);
        Assert.Equal(1f, v["Other"]);
        var r = VrcLocalData.ToState(Menu(), v);
        Assert.Equal(3, r.Matched);
        Assert.Equal(2, r.State["Tops"]);
        Assert.Equal(1, r.State["Hood"]);        // inverted toggle: value 0 is "on"
        Assert.Equal(37, r.State["Hair Hue"]);   // 0–1 → percent
        var odd = VrcLocalData.ToState(Menu(), VrcLocalData.Parse(@"{""animationParameters"": [{""name"": ""Tops"", ""value"": 7}]}"));
        Assert.Equal(new[] { "Tops" }, odd.Unmatched);
        Assert.Empty(VrcLocalData.Parse("not json"));
        Assert.Empty(VrcLocalData.Parse(@"{""x"": 1}"));
    }

    [Fact]
    public void Best_file_is_the_one_with_the_most_menu_parameters()
    {
        string dir = Path.Combine(Path.GetTempPath(), "vrc-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "usr_1"));
        try
        {
            File.WriteAllText(Path.Combine(dir, "usr_1", "avtr_a"), File1);
            File.WriteAllText(Path.Combine(dir, "usr_1", "avtr_b"), @"{""animationParameters"": [{""name"": ""VRCEmote"", ""value"": 0}, {""name"": ""Tops"", ""value"": 1}]}");
            string best = VrcLocalData.FindBest(Menu(), new[] { dir, Path.Combine(dir, "missing") }, out var values);
            Assert.EndsWith("avtr_a", best);
            Assert.Equal(2f, values["Tops"]);
            File.Delete(Path.Combine(dir, "usr_1", "avtr_a"));
            Assert.Null(VrcLocalData.FindBest(Menu(), new[] { dir }, out _)); // 1 shared parameter is not enough
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void All_fitting_uploads_are_listed_newest_first()
    {
        string dir = Path.Combine(Path.GetTempPath(), "vrc-" + System.Guid.NewGuid().ToString("N"));
        string proton = Path.Combine(dir, "compatdata", "438100", "usr_1");
        Directory.CreateDirectory(Path.Combine(dir, "usr_1"));
        Directory.CreateDirectory(proton);
        try
        {
            string old = Path.Combine(dir, "usr_1", "avtr_old"), test = Path.Combine(proton, "avtr_test");
            File.WriteAllText(old, File1);
            File.WriteAllText(test, File1.Replace(@"""Hood"", ""value"": 0", @"""Hood"", ""value"": 1"));
            File.WriteAllText(Path.Combine(dir, "usr_1", "avtr_other"), @"{""animationParameters"": [{""name"": ""Tops"", ""value"": 1}]}");
            File.SetLastWriteTimeUtc(old, new System.DateTime(2026, 12, 17, 21, 29, 0));
            File.SetLastWriteTimeUtc(test, new System.DateTime(2026, 12, 17, 21, 31, 0));
            var all = VrcLocalData.FindAll(Menu(), new[] { dir, Path.Combine(dir, "compatdata") });
            Assert.Equal(2, all.Count);                    // the same file found twice counts once, the other avatar not at all
            Assert.EndsWith("avtr_test", all[0].File);     // newest first, the default
            Assert.Equal("Linux", all[0].Source);
            Assert.Equal("Windows", all[1].Source);
            Assert.Equal(1f, all[0].Values["Hood"]);
            Assert.Equal(0f, all[1].Values["Hood"]);
            Assert.Contains("avtr_old", all[1].Label);
            Assert.EndsWith("avtr_test", VrcLocalData.FindBest(Menu(), new[] { dir }, out _));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_file_of_another_avatar_is_not_taken()
    {
        Assert.Equal(50, VrcLocalData.MinScore(99));
        Assert.Equal(4, VrcLocalData.MinScore(7));
        Assert.Equal(3, VrcLocalData.MinScore(3));
        Assert.Equal(1, VrcLocalData.MinScore(1));
    }

    [Fact]
    public void Folders_for_windows_and_proton()
    {
        var f = VrcLocalData.Folders("", @"C:\Users\x\AppData\Local", @"Z:\home\user\.local\share\Steam\steamapps\common\Pummel Party", "/home/user");
        Assert.Equal("C:/Users/x/AppData/Local/../LocalLow/VRChat/VRChat/LocalAvatarData", f[0]);
        Assert.Equal("Z:/home/user/.local/share/Steam/steamapps/compatdata/438100/pfx/drive_c/users/steamuser/AppData/LocalLow/VRChat/VRChat/LocalAvatarData", f[1]);
        Assert.Equal(2, f.Count); // the game library is the same as ~/.local/share/Steam
        Assert.Equal("D:/vrc", VrcLocalData.Folders(@"D:\vrc\", null, null, null)[0]);
    }
}
