using System;
using System.Collections.Generic;
using ModMenue.Logic;
using Xunit;

namespace ModMenue.Tests
{
    public class NameFormatTests
    {
        [Theory]
        [InlineData("PausemenueKnopfFuerAlle", "Pausemenue Knopf Fuer Alle")]
        [InlineData("show_hats", "Show hats")]
        [InlineData("UIScale", "UI Scale")]
        [InlineData("Key", "Key")]
        [InlineData("MaxSize2", "Max Size 2")]
        public void Readable(string input, string expected) => Assert.Equal(expected, NameFormat.Humanize(input));

        [Fact]
        public void PluginTitleWithoutGameName() => Assert.Equal("Host Tools", NameFormat.PluginTitle("Host Tools (Pummel Party)"));

        [Fact]
        public void Numbers()
        {
            Assert.Equal("3", NameFormat.Number(3.0, true));
            Assert.Equal("0.35", NameFormat.Number(0.35, false));
            Assert.Equal("1", NameFormat.Number(1.0, false));
        }
    }

    public class MenuNavTests
    {
        private static MenuNav Nav(params bool[] sel)
        {
            var n = new MenuNav();
            n.SetRows(sel, 60f, 300f);
            return n;
        }

        [Fact]
        public void RestoreRestoresSelectionAndScroll()
        {
            var sel = new bool[20];
            for (int i = 0; i < 20; i++) sel[i] = true;
            var n = new MenuNav();
            n.SetRows(sel, 60f, 300f);
            n.Restore(12, 600f);
            Assert.Equal(12, n.Selected);
            Assert.Equal(600f, n.Scroll);
        }

        [Fact]
        public void RestoreClampsToNewRows()
        {
            var n = Nav(true, false, true);
            n.Restore(1, 9999f);
            Assert.Equal(2, n.Selected);
            Assert.Equal(0f, n.Scroll);
        }

        [Fact]
        public void StartsOnFirstSelectableRow() => Assert.Equal(1, Nav(false, true, true).Selected);

        [Fact]
        public void SkipsHeadings()
        {
            var n = Nav(true, false, true);
            n.Move(1);
            Assert.Equal(2, n.Selected);
            n.Move(-1);
            Assert.Equal(0, n.Selected);
        }

        [Fact]
        public void WrapsAroundAtTheEnd()
        {
            var n = Nav(false, true, true);
            n.Move(-1);
            Assert.Equal(2, n.Selected);
            n.Move(1);
            Assert.Equal(1, n.Selected);
        }

        [Fact]
        public void SelectionStaysOnScreen()
        {
            var sel = new bool[20];
            for (int i = 0; i < sel.Length; i++) sel[i] = true;
            var n = new MenuNav();
            n.SetRows(sel, 60f, 300f);
            for (int i = 0; i < 10; i++) n.Move(1);
            Assert.Equal(10, n.Selected);
            Assert.True(n.Scroll <= 10 * 60f);
            Assert.True(n.Scroll + 300f >= 11 * 60f);
            Assert.InRange(n.Scroll, 0f, n.MaxScroll);
        }

        [Fact]
        public void EmptyPageWithoutSelection()
        {
            var n = Nav(false, false);
            Assert.Equal(-1, n.Selected);
            n.Move(1);
            Assert.Equal(-1, n.Selected);
        }

        [Fact]
        public void MouseSelectsOnlySelectable()
        {
            var n = Nav(true, false, true);
            Assert.False(n.Select(1));
            Assert.True(n.Select(2));
            Assert.Equal(2, n.Selected);
        }

        [Fact]
        public void ScrollLimits()
        {
            var n = Nav(true, true, true, true, true, true, true, true);
            n.ScrollBy(-5);
            Assert.Equal(0f, n.Scroll);
            n.ScrollBy(100);
            Assert.Equal(n.MaxScroll, n.Scroll);
        }
    }

    public class InputTimingTests
    {
        [Fact]
        public void RepeatsAfterPause()
        {
            var r = new Repeater();
            Assert.Equal(1, r.Step(1, 0f));
            Assert.Equal(0, r.Step(1, 0.2f));
            Assert.Equal(1, r.Step(1, 0.36f));
            Assert.Equal(0, r.Step(1, 0.40f));
            Assert.Equal(1, r.Step(1, 0.46f));
            Assert.Equal(0, r.Step(0, 0.5f));
            Assert.Equal(-1, r.Step(-1, 0.51f));
        }

        [Fact]
        public void HoldTriggersOnce()
        {
            var h = new HoldTrigger(0.6f);
            Assert.False(h.Update(true, 0f));
            Assert.False(h.Update(true, 0.3f));
            Assert.InRange(h.Progress, 0.49f, 0.51f);
            Assert.True(h.Update(true, 0.61f));
            Assert.False(h.Update(true, 2f));
            Assert.False(h.Update(false, 2.1f));
            Assert.False(h.Update(true, 2.2f));
            Assert.True(h.Update(true, 2.9f));
        }

        [Fact]
        public void ShortPressDoesNotTrigger()
        {
            var h = new HoldTrigger(0.6f);
            Assert.False(h.Update(true, 0f));
            Assert.False(h.Update(false, 0.2f));
            Assert.False(h.Update(true, 0.3f));
            Assert.False(h.Update(true, 0.8f));
        }
    }

    public class NumberStepTests
    {
        [Fact]
        public void RangeInTwentiethSteps()
        {
            Assert.Equal(0.05, NumberStep.Size(0.5, 0, 1, false), 6);
            Assert.Equal(5, NumberStep.Size(50, 0, 100, true), 6);
        }

        [Fact]
        public void LimitsAreKept()
        {
            Assert.Equal(1.0, NumberStep.Apply(0.98, 1, 0, 1, false), 6);
            Assert.Equal(0.0, NumberStep.Apply(0.02, -1, 0, 1, false), 6);
        }

        [Fact]
        public void WithoutRange()
        {
            Assert.Equal(4.0, NumberStep.Apply(3, 1, null, null, true));
            Assert.Equal(0.6, NumberStep.Apply(0.5, 1, null, null, false), 6);
            Assert.Null(NumberStep.Fraction(3, null, null));
            Assert.Equal(0.5f, NumberStep.Fraction(5, 0, 10).Value, 3);
        }

        [Fact]
        public void SnapsToGrid() => Assert.Equal(0.35, NumberStep.Apply(0.33, 0, 0, 1, false), 6);
    }

    public class KeyConflictTests
    {
        [Fact]
        public void UsedByFindsOthersWithTheSameKey()
        {
            var keys = new[] { ("menu", "F4", "Mod Menu: Key"), ("skip", "F3", "Host Tools: End minigame"), ("save", "LeftControl + F6", "Host Tools: Save") };
            Assert.Equal(new[] { "Mod Menu: Key" }, KeyConflicts.UsedBy("F4", keys, "skip"));
            Assert.Equal(new[] { "Host Tools: Save" }, KeyConflicts.UsedBy("F6 + LeftControl", keys, "skip"));
            Assert.Empty(KeyConflicts.UsedBy("F3", keys, "skip"));   // the own key does not count
            Assert.Empty(KeyConflicts.UsedBy("F9", keys, "skip"));
            Assert.Empty(KeyConflicts.UsedBy("None", keys, "skip")); // no key is always allowed
        }

        [Fact]
        public void FindsDuplicateKey()
        {
            var r = KeyConflicts.Find(new[]
            {
                ("a", "F4", "Mod Menu: Key"),
                ("b", "F4", "Avatar Skins: StatusKey"),
                ("c", "F3", "Host Tools: End minigame"),
                ("d", "None", "X"),
                ("e", "None", "Y"),
            });
            Assert.Equal(new[] { "Avatar Skins: StatusKey" }, r["a"]);
            Assert.Equal(new[] { "Mod Menu: Key" }, r["b"]);
            Assert.False(r.ContainsKey("c"));
            Assert.False(r.ContainsKey("d"));
        }

        [Fact]
        public void ModifierOrderDoesNotMatter() =>
            Assert.Equal(KeyConflicts.Normalize("F6 + LeftControl"), KeyConflicts.Normalize("LeftControl+F6"));
    }

    public class ItemSpecTests
    {
        [Fact]
        public void ButtonWithTextAndAction()
        {
            bool ran = false;
            var s = ItemSpec.Parse(new Dictionary<string, object>
            {
                ["kind"] = "Button", ["Label"] = "Speichern", ["Run"] = (Action)(() => ran = true), ["Key"] = "F5",
                ["Blocked"] = (Func<string>)(() => "nur Host"),
            }, out string err);
            Assert.Null(err);
            Assert.Equal(ItemKind.Button, s.Kind);
            Assert.Equal("Speichern", s.Label());
            Assert.Equal("nur Host", s.Blocked());
            s.Run();
            Assert.True(ran);
        }

        [Fact]
        public void ToggleNeedsGetAndSet()
        {
            Assert.Null(ItemSpec.Parse(new Dictionary<string, object> { ["Kind"] = "Toggle", ["Label"] = "X" }, out string err));
            Assert.NotNull(err);
            bool v = false;
            var s = ItemSpec.Parse(new Dictionary<string, object>
            {
                ["Kind"] = "Toggle", ["Label"] = (Func<string>)(() => "Brille"),
                ["Get"] = (Func<bool>)(() => v), ["Set"] = (Action<bool>)(b => v = b),
            }, out err);
            s.SetBool(!s.GetBool());
            Assert.True(v);
        }

        [Fact]
        public void ChoiceWithOptions()
        {
            int v = 0;
            var s = ItemSpec.Parse(new Dictionary<string, object>
            {
                ["Kind"] = "Choice", ["Label"] = "Frisur", ["Options"] = new[] { "kurz", "lang" },
                ["Get"] = (Func<int>)(() => v), ["Set"] = (Action<int>)(i => v = i),
            }, out string err);
            Assert.Null(err);
            Assert.Equal(1, ItemSpec.Cycle(s.GetInt(), 1, s.Options.Length));
            Assert.Equal(1, ItemSpec.Cycle(0, -1, 2));
        }

        [Fact]
        public void UnusableIsRejected()
        {
            Assert.Null(ItemSpec.Parse("text", out string e1));
            Assert.NotNull(e1);
            Assert.Null(ItemSpec.Parse(new Dictionary<string, object> { ["Kind"] = "Rad", ["Label"] = "x" }, out string e2));
            Assert.Contains("Rad", e2);
            Assert.Null(ItemSpec.Parse(new Dictionary<string, object> { ["Kind"] = "Info" }, out string e3));
            Assert.NotNull(e3);
        }
    }

    public class ShapeArtTests
    {
        private static byte A(ShapeArt s, int x, int y) => s.Rgba[(y * s.Width + x) * 4 + 3];
        private static byte R(ShapeArt s, int x, int y) => s.Rgba[(y * s.Width + x) * 4];

        [Fact]
        public void BoxCentreLightAndOpaque()
        {
            var s = ShapeArt.RoundedBox();
            Assert.Equal(255, A(s, 48, 48));
            Assert.True(R(s, 48, 48) > 200);
        }

        [Fact]
        public void BoxOutlineDark()
        {
            var s = ShapeArt.RoundedBox();
            // left edge: the area starts at pad 11, the outline 5 px outside of it
            Assert.Equal(255, A(s, 8, 48));
            Assert.True(R(s, 8, 48) < 60);
        }

        [Fact]
        public void BoxCornersEmptyAndBorderFits()
        {
            var s = ShapeArt.RoundedBox();
            Assert.Equal(0, A(s, 0, 95));
            Assert.True(s.Border > 20 && s.Border < 48);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OutlineAndShadowAreNotCutOff(bool shadow)
        {
            // nothing may be drawn at the texture edge, otherwise the corners look jagged and uneven
            var s = ShapeArt.RoundedBox(64, 16f, 4f, shadow, 2);
            for (int i = 0; i < s.Width; i++)
            {
                Assert.Equal(0, A(s, i, 0));
                Assert.Equal(0, A(s, i, s.Height - 1));
                Assert.Equal(0, A(s, 0, i));
                Assert.Equal(0, A(s, s.Width - 1, i));
            }
            Assert.True(s.Border < s.Width / 2f);
        }

        [Fact]
        public void CircleWithShadowFits()
        {
            var d = ShapeArt.Disc();
            for (int i = 0; i < d.Width; i++)
                Assert.Equal(0, A(d, i, 0));
        }

        [Fact]
        public void TrianglePointsRight()
        {
            var t = ShapeArt.Triangle();
            Assert.True(A(t, 20, 24) > 200);
            Assert.Equal(0, A(t, 44, 6));
        }

        [Fact]
        public void CircleIsRound()
        {
            var d = ShapeArt.Disc();
            Assert.Equal(255, A(d, 32, 32));
            Assert.Equal(0, A(d, 1, 62));
        }
    }
}

namespace ModMenue.Tests
{
    public class LangTests
    {
        [Theory]
        [InlineData(LanguageSetting.Auto, "de", "de")]
        [InlineData(LanguageSetting.Auto, "de-AT", "de")]
        [InlineData(LanguageSetting.Auto, "en", "en")]
        [InlineData(LanguageSetting.Auto, "fr", "en")]
        [InlineData(LanguageSetting.Auto, null, "en")]
        [InlineData(LanguageSetting.Deutsch, "en", "de")]
        [InlineData(LanguageSetting.English, "de", "en")]
        public void Language(LanguageSetting s, string game, string expected) => Assert.Equal(expected, Lang.Resolve(s, game));

        [Fact]
        public void AllTextsInBothLanguages()
        {
            foreach (var kv in Lang.Texts)
            {
                Assert.False(string.IsNullOrWhiteSpace(kv.Value.De), kv.Key);
                Assert.False(string.IsNullOrWhiteSpace(kv.Value.En), kv.Key);
            }
        }

        [Fact]
        public void LanguageTagBeforeGeneralTag()
        {
            object[] tags = { "ModMenu.Label=Allgemein", "ModMenu.Label.en=English", 5 };
            Assert.Equal("English", Lang.FromTags(tags, "Label", "en"));
            Assert.Equal("Allgemein", Lang.FromTags(tags, "Label", "de"));
            Assert.Null(Lang.FromTags(tags, "Detail", "de"));
            Assert.Null(Lang.FromTags(null, "Label", "de"));
        }
    }

    public class IconTests
    {
        [Fact]
        public void EveryIconHasContentAndEmptyCorners()
        {
            foreach (IconKind k in System.Enum.GetValues(typeof(IconKind)))
            {
                var art = ShapeArt.Icon(k);
                Assert.Equal(128, art.Width);
                int filled = 0;
                for (int i = 0; i < 128 * 128; i++)
                    if (art.Rgba[i * 4 + 3] == 255 && art.Rgba[i * 4] > 200)
                        filled++;
                Assert.True(filled > 1500, k + ": too little area (" + filled + ")");
                Assert.Equal(0, art.Rgba[3]); // bottom left corner empty
            }
        }

        [Fact]
        public void KnownModsHaveOwnIcons()
        {
            Assert.Equal(IconKind.Crown, Icons.ForPlugin("hosttools.pummelparty"));
            Assert.Equal(IconKind.Star, Icons.ForPlugin("irgendwas"));
        }

        [Fact]
        public void FinerRenderingKeepsTheShape()
        {
            var a = ShapeArt.RoundedBox(64, 16f, 4f, false, 1);
            var b = ShapeArt.RoundedBox(64, 16f, 4f, false, 4);
            Assert.Equal(256, b.Width);
            Assert.Equal(a.Border * 4, b.Border, 0);
            Assert.Equal(a.Rgba[(32 * 64 + 32) * 4 + 3], b.Rgba[(128 * 256 + 128) * 4 + 3]);
        }
    }
}

namespace ModMenue.Tests
{
    public class SectionMergeTests
    {
        private static string H(string s) => s.StartsWith("#") ? s.Substring(1) : null;

        [Fact]
        public void SameSectionsAreMerged()
        {
            var rows = new[] { "#Avatar", "a1", "#Sync", "s1", "#avatar", "a2" };
            Assert.Equal(new[] { "#Avatar", "a1", "a2", "#Sync", "s1" }, SectionMerge.Apply(rows, H));
        }

        [Fact]
        public void SingleSectionWithoutHeading()
        {
            Assert.Equal(new[] { "x", "y" }, SectionMerge.Apply(new[] { "#Bedienung", "x", "y" }, H));
        }

        [Fact]
        public void LooseRowsOnTopAndEmptySectionsRemoved()
        {
            var rows = new[] { "knopf", "#Leer", "#Einstellungen", "e1" };
            Assert.Equal(new[] { "knopf", "#Einstellungen", "e1" }, SectionMerge.Apply(rows, H));
        }
    }
}
