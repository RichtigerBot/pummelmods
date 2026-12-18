using System.Collections.Generic;
using AvatarSkins;
using Xunit;

public class ResetUndoTests
{
    private static Dictionary<string, int> S(params int[] v)
    {
        var d = new Dictionary<string, int>();
        for (int i = 0; i < v.Length; i++) d["p" + i] = v[i];
        return d;
    }

    [Fact]
    public void Reset_empties_the_state_and_can_be_taken_back()
    {
        var r = new ResetUndo();
        Assert.Equal(ResetUndo.Action.Nothing, r.For("a.vrm", S()));   // already at default
        Assert.Null(r.Run("a.vrm", S()));
        Assert.Equal(ResetUndo.Action.Reset, r.For("a.vrm", S(1, 40)));
        Assert.Empty(r.Run("a.vrm", S(1, 40)));
        Assert.Equal(ResetUndo.Action.Undo, r.For("A.vrm", S()));
        Assert.Equal(S(1, 40), r.Run("a.vrm", S()));
        Assert.Equal(ResetUndo.Action.Nothing, r.For("a.vrm", S()));   // only once
    }

    [Fact]
    public void Undo_belongs_to_its_avatar_and_not_over_new_changes()
    {
        var r = new ResetUndo();
        r.Run("a.vrm", S(1));
        Assert.Equal(ResetUndo.Action.Nothing, r.For("b.vrm", S()));
        Assert.Equal(ResetUndo.Action.Reset, r.For("a.vrm", S(0, 2))); // changed since: the button resets again
        Assert.Equal(ResetUndo.Action.Nothing, r.For(null, S(1)));
    }
}
