using static SteadyLaser.Core.PointerShortcut;

namespace SteadyLaser.Core.Tests;

public class PointerShortcutTests
{
    private const int Ctrl = 0x1D, L = 0x26, A = 0x1E, P = 0x19, Win = 0x5B;
    private readonly PointerShortcut _keys = new();

    /// <summary>A whole shortcut as the remote types it; what its letter meant.</summary>
    private Press? Type(int modifier, int letter)
    {
        var extended = modifier == Win;
        Assert.Null(_keys.Key(modifier, extended, down: true));
        var result = _keys.Key(letter, false, down: true);
        Assert.Null(_keys.Key(letter, false, down: false));
        Assert.Null(_keys.Key(modifier, extended, down: false));
        return result;
    }

    /// <summary>Ctrl in the remote's Windows mode, the Windows key in its Mac mode.</summary>
    [Theory, InlineData(Ctrl), InlineData(Win)]
    public void AHoldStartsAndEnds(int modifier)
    {
        Assert.Equal(Press.Down, Type(modifier, L));
        Assert.Equal(Press.Up, Type(modifier, A));
    }

    /// <summary>The Annotate key types Ctrl+P … Ctrl+A: no laser, and its end is only ever an end.</summary>
    [Fact]
    public void AnnotateNeverStartsAHold()
    {
        Assert.Null(Type(Ctrl, P));
        Assert.Equal(Press.Up, Type(Ctrl, A));
    }

    [Fact]
    public void LettersAloneAreNothing()
    {
        Assert.Null(_keys.Key(L, false, true));
        Assert.Null(_keys.Key(A, false, true));
    }

    [Fact]
    public void ResetForgetsAModifierLeftDown()
    {
        _keys.Key(Ctrl, false, true);
        _keys.Reset();
        Assert.Null(_keys.Key(L, false, true));
    }
}
