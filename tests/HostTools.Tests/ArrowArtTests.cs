using HostTools.Logic;
using Xunit;

namespace HostTools.Tests
{
    public class ArrowArtTests
    {
        private static readonly ArrowArt Art = new ArrowArt();
        private const int N = ArrowArt.Size;

        private static byte A(byte[] layer, int x, int y) => layer[(y * N + x) * 4 + 3];

        [Fact]
        public void LayersHaveTheRightSize()
        {
            Assert.Equal(N * N * 4, Art.Back.Length);
            Assert.Equal(N * N * 4, Art.Fill.Length);
            Assert.Equal(N * N * 4, Art.Gloss.Length);
        }

        [Fact]
        public void ShaftCentreIsFilled()
        {
            Assert.Equal(255, A(Art.Fill, 64, 85));
            Assert.Equal(255, A(Art.Back, 64, 85)); // the outline lies as a full area below the fill
        }

        [Fact]
        public void CornersAreEmpty()
        {
            Assert.Equal(0, A(Art.Back, 2, 125));
            Assert.Equal(0, A(Art.Fill, 2, 125));
            Assert.Equal(0, A(Art.Fill, 125, 2));
        }

        [Fact]
        public void OutlineSurroundsTheFill()
        {
            // just outside the fill at the left of the head: outline yes, fill no
            int x = 22 - 6 - 3, y = 64;
            Assert.Equal(0, A(Art.Fill, x, y));
            Assert.Equal(255, A(Art.Back, x, y));
            int i = (y * N + x) * 4;
            Assert.True(Art.Back[i] < 60 && Art.Back[i + 1] < 60 && Art.Back[i + 2] < 60, "outline is dark");
        }

        [Fact]
        public void TipPointsDown()
        {
            Assert.True(A(Art.Fill, 64, 20) > 0, "fill reaches down to the tip");
            Assert.Equal(0, A(Art.Fill, 30, 20)); // empty next to the tip
        }

        [Fact]
        public void FillIsLighterAtTheTopThanAtTheTip()
        {
            byte top = Art.Fill[(98 * N + 64) * 4];
            byte bottom = Art.Fill[(30 * N + 64) * 4];
            Assert.True(top > bottom);
        }

        [Fact]
        public void GlossOnlyInsideTheFill()
        {
            for (int i = 0; i < N * N; i++)
                if (Art.Gloss[i * 4 + 3] > 0)
                    Assert.True(Art.Fill[i * 4 + 3] > 0);
        }

        [Fact]
        public void DistanceIsNegativeInside()
        {
            Assert.True(ArrowArt.SignedDistance(64, 80) < 0);
            Assert.True(ArrowArt.SignedDistance(5, 5) > 0);
        }
    }
}
