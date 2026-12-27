using AvatarSkins;
using Xunit;

public class ShowcaseMathTests
{
    [Fact]
    public void Avatar_list_sits_right_of_the_radial()
    {
        ShowcaseMath.PickerRect(1920, 1080, 405, out float x, out float y, out float w, out float maxH);
        Assert.InRange(x, 1920 / 2f + 405, 1920 / 2f + 405 + 60); // right next to it, no overlap
        Assert.InRange(w, 380, 400);
        Assert.True(x + w <= 1920 && y >= 0 && y + maxH <= 1080);
        ShowcaseMath.PickerRect(2560, 1080, 405, out _, out _, out float w2, out _);
        Assert.Equal(w, w2);                             // same width on a wider screen
        ShowcaseMath.PickerRect(1440, 1080, 405, out _, out _, out float w3, out _);
        Assert.InRange(w3, 200, 300);                    // 4:3: narrower, still there
        ShowcaseMath.PickerRect(1100, 1080, 405, out _, out _, out w, out _);
        Assert.Equal(0, w);                              // no room
    }

    [Fact]
    public void Preview_follows_an_avatar_switch()
    {
        Assert.True(ShowcaseMath.AvatarChanged("/a/Split.vrm", "/a/FERN.vrm"));   // F7
        Assert.True(ShowcaseMath.AvatarChanged("/a/Split.vrm", null));            // default figure
        Assert.False(ShowcaseMath.AvatarChanged("/a/split.vrm", "/a/Split.vrm"));
        Assert.False(ShowcaseMath.AvatarChanged(null, ""));
    }

    [Fact]
    public void Avatar_list_is_as_long_as_its_entries()
    {
        Assert.Equal(3 * 30 + 2 * 4, ShowcaseMath.ListHeight(3, 30, 4, 600));
        Assert.Equal(600, ShowcaseMath.ListHeight(90, 30, 4, 600));  // long list scrolls
    }

    [Fact]
    public void Scrollbar_thumb_and_offset_match()
    {
        ShowcaseMath.Thumb(0, 300, 400, out _, out float none);
        Assert.Equal(0, none);                                  // everything fits: no bar
        ShowcaseMath.Thumb(1600, 2000, 400, out float at, out float length);
        Assert.Equal(80, length, 3);                            // a fifth is visible
        Assert.Equal(320, at, 3);                               // at the end
        Assert.Equal(1600, ShowcaseMath.ScrollFromThumb(at, 2000, 400), 1);
        Assert.Equal(1600, ShowcaseMath.ScrollFromThumb(9999, 2000, 400), 1);
        Assert.Equal(0, ShowcaseMath.ScrollFromThumb(-5, 2000, 400));
        Assert.Equal(0, ShowcaseMath.ScrollTo(0, 40, 2000, 400));
        Assert.Equal(820, ShowcaseMath.ScrollTo(25, 40, 2000, 400)); // row centre 1020 in the middle
        Assert.Equal(1600, ShowcaseMath.ScrollTo(49, 40, 2000, 400));
    }

    [Fact]
    public void Preview_light_never_exceeds_full_light()
    {
        ShowcaseMath.Light(0.5f, out float a, out float d);
        Assert.Equal(0.62f, a + d, 3);
        Assert.True(a > 0.2f && d > 0.2f);        // some shape, no black side
        ShowcaseMath.Light(5f, out a, out d);
        Assert.Equal(1f, a + d, 3);               // white stays white, nothing clips
        ShowcaseMath.Light(0f, out a, out d);
        Assert.Equal(0.05f, a + d, 3);
    }

    [Fact]
    public void Turning_around_the_body_still_fits_the_avatar()
    {
        // body at 0/0, nothing behind it: like the bounds
        Assert.Equal(1.2f, ShowcaseMath.TurnWidth(-0.6f, 0.6f, -0.2f, 0.2f, 0, 0), 3);
        // hair reaches a little farther back than the arms to the side: both sides fit
        Assert.Equal(1.4f, ShowcaseMath.TurnWidth(-0.6f, 0.6f, -0.7f, 0.2f, 0, 0), 3);
        // long tail: limited, the figure does not get tiny
        Assert.Equal(1.25f * 1.7f, ShowcaseMath.TurnWidth(-0.6f, 0.6f, -1.5f, 0.2f, 0, 0), 3);
    }

    [Fact]
    public void Zoom_keeps_the_spot_below_the_pointer()
    {
        float v = 1f, x = 0f, y = 0f;
        const float px = 0.1f, py = 0.8f;                 // pointer on the face
        for (int i = 0; i < 5; i++)
        {
            float sx = x + px * v, sy = y + py * v;
            ShowcaseMath.ZoomAt(1, px, py, ref v, ref x, ref y);
            Assert.Equal(sx, x + px * v, 4);
            Assert.Equal(sy, y + py * v, 4);
        }
        Assert.InRange(v, 0.39f, 0.41f);
        for (int i = 0; i < 50; i++)
            ShowcaseMath.ZoomAt(3, px, py, ref v, ref x, ref y);
        Assert.Equal(ShowcaseMath.MinVisible, v, 4);      // limit
        for (int i = 0; i < 50; i++)
            ShowcaseMath.ZoomAt(-1, -0.5f, 0.3f, ref v, ref x, ref y);
        Assert.Equal(1f, v);                              // all the way out: whole avatar, centred
        Assert.Equal(0f, x, 4);
        Assert.Equal(0f, y, 4);
    }

    [Fact]
    public void Zoomed_view_stays_inside_the_frame()
    {
        Assert.Equal(0.75f, ShowcaseMath.ClampPan(5f, 0.25f), 4);
        Assert.Equal(-0.75f, ShowcaseMath.ClampPan(-5f, 0.25f), 4);
        Assert.Equal(0f, ShowcaseMath.ClampPan(0.4f, 1f), 4);
        Assert.Equal(28f, ShowcaseMath.ZoomFov(28f, 1f), 3);
        Assert.InRange(ShowcaseMath.ZoomFov(28f, 0.5f), 14f, 14.4f);
    }

    [Fact]
    public void Preview_is_supersampled_within_a_limit()
    {
        Assert.Equal(4, ShowcaseMath.Supersample(490, 790));     // 1080p
        Assert.Equal(2, ShowcaseMath.Supersample(1150, 1858));   // 4K
    }

    [Fact]
    public void Avatar_choices_are_sorted_with_the_figure_last()
    {
        var c = AvatarCycle.Choices(new[] { "test_Zephyr.vrm", "notes.txt", "Test_Aimi.vrm", "b.glb" });
        Assert.Equal(new[] { "b.glb", "Test_Aimi.vrm", "test_Zephyr.vrm", "" }, c);
        Assert.True(AvatarCycle.IsCurrent("test_Zephyr.vrm", "test_Zephyr"));
        Assert.True(AvatarCycle.IsCurrent("", " "));
        Assert.False(AvatarCycle.IsCurrent("b.glb", "test_Zephyr.vrm"));
    }

    [Fact]
    public void A_part_stretched_to_the_figure_is_not_framed()
    {
        // log: Accessoires 5014.37, Body 2.99, Hair 3.10, Main 2.90, Secondary 2.31; 0 = hidden part
        var use = ShowcaseMath.FrameParts(new[] { 5014.37f, 2.99f, 3.10f, 2.90f, 2.31f, 0f });
        Assert.Equal(new[] { false, true, true, true, true, false }, use);
        Assert.Equal(new[] { true }, ShowcaseMath.FrameParts(new[] { 1.5f }));
        Assert.Empty(ShowcaseMath.FrameParts(new float[0]));
    }

    [Fact]
    public void Preview_sits_left_of_the_radial()
    {
        ShowcaseMath.Rect(1920, 1080, 475, out float x, out float y, out float w, out float h);
        Assert.True(w > 300 && h > w);
        Assert.True(x + w <= 1920 / 2f - 475);          // does not overlap the radial
        Assert.True(x >= 0 && y >= 0 && y + h <= 1080);
        ShowcaseMath.Rect(800, 600, 380, out _, out _, out float w2, out _);
        Assert.Equal(0, w2);                              // no room: no preview
    }

    [Fact]
    public void Camera_distance_and_turning()
    {
        float near = ShowcaseMath.Distance(1.0f, 0.4f, 28, 0.62f);
        Assert.True(ShowcaseMath.Distance(2.0f, 0.4f, 28, 0.62f) > near * 1.9f);   // twice as tall: about twice as far
        Assert.True(ShowcaseMath.Distance(1.0f, 3.0f, 28, 0.62f) > near);          // wide (wings): further away
        Assert.Equal(40f, ShowcaseMath.Orbit(0, 100), 3);
        Assert.Equal(-160f, ShowcaseMath.Orbit(170, 75), 3);                        // wraps around
        Assert.True(ShowcaseMath.Inside(5, 5, 0, 0, 10, 10));
        Assert.False(ShowcaseMath.Inside(5, 5, 0, 0, 0, 0));
    }

    [Fact]
    public void Menu_does_not_change_another_player_with_the_same_avatar()
    {
        const string own = "/a/Xilo.vrm";
        Assert.True(ShowcaseMath.OwnMenuApplies(true, "/a/xilo.vrm", own));
        Assert.False(ShowcaseMath.OwnMenuApplies(false, own, own));     // same file, other player
        Assert.False(ShowcaseMath.OwnMenuApplies(true, "/a/Split.vrm", own));
        Assert.False(ShowcaseMath.OwnMenuApplies(true, own, null));
    }
}

namespace AvatarSkins.Tests
{
    public class RenderTagsTests
    {
        [Xunit.Fact]
        public void Hidden_parts_use_a_render_type_no_replacement_shader_knows()
        {
            Xunit.Assert.DoesNotContain(RenderTags.HiddenType, RenderTags.KnownTypes);
            Xunit.Assert.False(string.IsNullOrEmpty(RenderTags.HiddenType));
        }
    }
}

namespace AvatarSkins.Tests
{
    public class ToonShaderSourceTests
    {
        private static string Shader([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
            System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(here), "..", "..",
                "unity", "AvatarSkinsShaders", "Assets", "AvatarSkins", "AvatarSkinsToon.shader"));

        /// <summary>Task 035: a vertex with outline mask 0 was sent out of view on its own; its triangles stretched to the
        /// screen centre (stripes on the score screen). Only the material-wide width may drop the pass; the mask clips per pixel.</summary>
        [Xunit.Fact]
        public void Outline_mask_does_not_move_single_vertices_out_of_view()
        {
            string s = Shader();
            string pass = s.Substring(s.IndexOf("Name \"OUTLINE\"", System.StringComparison.Ordinal));
            pass = pass.Substring(0, pass.IndexOf("ENDCG", System.StringComparison.Ordinal));
            Xunit.Assert.DoesNotContain("w > 0 ?", pass);
            Xunit.Assert.Contains("_OutlineWidth > 0 ?", pass);
            Xunit.Assert.Contains("clip(tex2D(_OutlineMask", pass);
        }
    }
}
