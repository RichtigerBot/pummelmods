using System.Linq;
using AvatarSkins;
using Xunit;

public class RadialArtTests
{
    private const int N = 200;

    private static byte Alpha(byte[] px, int x, int y) => px[(y * N + x) * 4 + 3]; // y up

    [Fact]
    public void Segment_is_centred_on_up_and_keeps_its_gap()
    {
        var px = RadialArt.Segment(N, 90, 0.4f, 1f, 4);
        Assert.Equal(N * N * 4, px.Length);
        Assert.Equal(255, Alpha(px, 100, 170));  // up
        Assert.Equal(0, Alpha(px, 100, 30));     // down
        Assert.Equal(0, Alpha(px, 170, 100));    // right: the next segment
        Assert.Equal(0, Alpha(px, 100, 110));    // hub
        Assert.Equal(0, Alpha(px, 149, 149));    // on the border line: gap
        Assert.Equal(0, Alpha(px, 2, 197));      // outside the circle
        var half = RadialArt.Segment(N, 180, 0.4f, 1f, 4);
        Assert.Equal(255, Alpha(half, 150, 120));
        Assert.Equal(0, Alpha(half, 150, 80));
        Assert.Equal(255, Alpha(RadialArt.Segment(N, 360, 0.4f, 1f, 4), 100, 30)); // one entry: whole ring
    }

    [Fact]
    public void Wheel_has_hub_ring_and_glowing_edge()
    {
        foreach (var t in RadialTheme.All)
        {
            var px = RadialArt.Wheel(N, t);
            int At(int x, int y) => px[(y * N + x) * 4] << 16 | px[(y * N + x) * 4 + 1] << 8 | px[(y * N + x) * 4 + 2];
            Assert.Equal(t.Hub, At(100, 100));
            Assert.NotEqual(t.Hub, At(100, 150));
            Assert.Equal(0, Alpha(px, 0, 0));
            int Sum(int c) => (c >> 16) + ((c >> 8) & 255) + (c & 255);
            Assert.True(Sum(At(100, 197)) > Sum(At(100, 180)) + 60); // edge brighter than the ring
        }
    }

    [Fact]
    public void Slider_arc_is_complete_with_few_pieces()
    {
        for (int v = 0; v <= 100; v++)
        {
            var p = RadialArt.ArcPieces(v);
            Assert.Equal(v, p.Sum(x => x.Value));
            Assert.True(p.Count <= 11);
            int at = 0;
            foreach (var x in p)
            {
                Assert.Equal(at, x.Key); // no hole, no overlap
                at += x.Value;
            }
        }
    }

    [Fact]
    public void Unknown_theme_names_fall_back()
    {
        Assert.Equal("Violet", RadialTheme.Find(" violet ").Name);
        Assert.Same(RadialTheme.All[0], RadialTheme.Find("nope"));
        Assert.Same(RadialTheme.All[0], RadialTheme.Find(null));
    }
}
