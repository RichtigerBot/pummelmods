using HostTools.Logic;
using Xunit;

namespace HostTools.Tests
{
    public class LookAroundTests
    {
        [Fact]
        public void KeyTogglesOnAndOff()
        {
            var l = new LookAround();
            Assert.Equal(LookAroundStep.None, l.Step(true, true, false, false));
            Assert.Equal(LookAroundStep.Enter, l.Step(true, true, false, true));
            Assert.True(l.Active);
            Assert.Equal(LookAroundStep.None, l.Step(true, true, false, false));
            Assert.Equal(LookAroundStep.Exit, l.Step(true, true, false, true));
            Assert.Equal("key", l.LastExitReason);
            Assert.False(l.Active);
        }

        [Fact]
        public void OnOwnTurnTheGameAppliesNotTheMod()
        {
            var l = new LookAround();
            Assert.Equal(LookAroundStep.None, l.Step(true, true, true, true));
            Assert.False(l.Active);
        }

        [Fact]
        public void ReturnsWhenItIsYourTurn()
        {
            var l = new LookAround();
            l.Step(true, true, false, true);
            Assert.Equal(LookAroundStep.Exit, l.Step(true, true, true, false));
            Assert.Equal("own turn", l.LastExitReason);
        }

        [Fact]
        public void StaysOpenWhileOthersPlayOrAct()
        {
            var l = new LookAround();
            l.Step(true, true, false, true);
            for (int i = 0; i < 100; i++)
                Assert.Equal(LookAroundStep.None, l.Step(true, true, false, false));
            Assert.True(l.Active);
        }

        [Fact]
        public void ReturnsWhenLeavingTheBoard()
        {
            var l = new LookAround();
            l.Step(true, true, false, true);
            Assert.Equal(LookAroundStep.Exit, l.Step(true, false, false, false));
            Assert.Equal("left the board", l.LastExitReason);
        }

        [Fact]
        public void DisabledDoesNothingAndEndsRunningView()
        {
            var l = new LookAround();
            Assert.Equal(LookAroundStep.None, l.Step(false, true, false, true));
            l.Step(true, true, false, true);
            Assert.Equal(LookAroundStep.Exit, l.Step(false, true, false, false));
        }

        [Fact]
        public void NotOnBoardNoEntry()
        {
            var l = new LookAround();
            Assert.Equal(LookAroundStep.None, l.Step(true, false, false, true));
        }

        [Theory]
        [InlineData("PlayTurns", true)]
        [InlineData("SpawnGoal", true)]
        [InlineData("KillersTurn", true)]
        [InlineData("DetermineTurnOrder", true)]
        [InlineData("RunPersistentItems", true)] // between turns – this caused the constant jumping back
        [InlineData("PrePlayTurns", true)]
        [InlineData("AddingReconnectingPlayers", true)]
        [InlineData("Minigame", false)]
        [InlineData("SelectingMinigame", false)]
        [InlineData("ShowMinigameResults", false)]
        [InlineData("EndingGame", false)]
        [InlineData("PummelAwards", false)]
        [InlineData(null, false)]
        public void AllowedBoardStates(string state, bool allowed) =>
            Assert.Equal(allowed, LookAround.IsAllowedBoardState(state));

        [Fact]
        public void TransitionRunsFromZeroToOne()
        {
            var b = new Blend(0.5f);
            b.Start(10f);
            Assert.Equal(0f, b.Progress(10f));
            Assert.Equal(0.5f, b.Progress(10.25f), 3);
            Assert.False(b.Done(10.4f));
            Assert.True(b.Done(10.5f));
            Assert.Equal(1f, b.Progress(99f));
            Assert.Equal(0f, b.Progress(5f));
        }
    }
}
