using HostTools.Logic;
using Xunit;

namespace HostTools.Tests
{
    public class ArrowPlacementTests
    {
        private const float W = 1920, H = 1080, M = 60;

        [Fact]
        public void OnScreenAbovePlayerPointingDown()
        {
            var a = ArrowPlacement.Compute(500, 400, false, W, H, M);
            Assert.True(a.OnScreen);
            Assert.Equal(500, a.X);
            Assert.Equal(400, a.Y);
            Assert.Equal(0, a.Angle);
        }

        [Fact]
        public void OffRightAtRightEdgePointingRight()
        {
            var a = ArrowPlacement.Compute(3000, H / 2, false, W, H, M);
            Assert.False(a.OnScreen);
            Assert.Equal(W - M, a.X, 2);
            Assert.Equal(H / 2, a.Y, 2);
            Assert.Equal(-90, a.Angle, 2); // arrow pointing down, 90° counter-clockwise = right
        }

        [Fact]
        public void OffTopAtTopEdgePointingUp()
        {
            var a = ArrowPlacement.Compute(W / 2, -500, false, W, H, M);
            Assert.False(a.OnScreen);
            Assert.Equal(M, a.Y, 2);
            Assert.Equal(180, System.Math.Abs(a.Angle), 2);
        }

        [Fact]
        public void OffBottomLeftStaysInFrame()
        {
            var a = ArrowPlacement.Compute(-4000, 5000, false, W, H, M);
            Assert.False(a.OnScreen);
            Assert.InRange(a.X, M - 0.01f, W - M + 0.01f);
            Assert.InRange(a.Y, M - 0.01f, H - M + 0.01f);
            Assert.True(a.X <= M + 0.01f || a.Y >= H - M - 0.01f);
            Assert.InRange(a.Angle, 0.01f, 90f); // to the bottom left
        }

        [Fact]
        public void BehindCameraMirroredAndAtEdge()
        {
            // projection on the right, but behind the camera: the player is actually on the left
            var a = ArrowPlacement.Compute(1500, H / 2, true, W, H, M);
            Assert.False(a.OnScreen);
            Assert.Equal(M, a.X, 2);
            Assert.Equal(90, a.Angle, 2);
        }

        [Fact]
        public void BehindCameraExactlyCentredPointsDown()
        {
            var a = ArrowPlacement.Compute(W / 2, H / 2, true, W, H, M);
            Assert.False(a.OnScreen);
            Assert.Equal(H - M, a.Y, 2);
            Assert.Equal(0, a.Angle, 2);
        }
    }
}
