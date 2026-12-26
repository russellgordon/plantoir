using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #851, 237.1: what a window draws of the tip that is showing, with drawings
/// that say when they have left, as a TeachingTip's Unloaded does. The real
/// ones are <c>TipsUiTests</c>'.
/// </summary>
public sealed class TipOnScreenTests
{
    /// <summary>A tip drawn, and whether it got as far as the screen.</summary>
    private sealed class Drawing(Tip tip)
    {
        public Tip Tip { get; } = tip;
        public bool IsOnScreen { get; set; } = true;
    }

    private static readonly Tip First = TipRules.All[1];
    private static readonly Tip Second = TipRules.All.Single(tip => tip.Audience == TipAudience.AfterTheFirst);

    private readonly List<Drawing> _made = new();
    private readonly List<Drawing> _takenAway = new();
    private readonly TipOnScreen<Drawing> _screen;
    private readonly object _tab = new();

    public TipOnScreenTests()
    {
        _screen = new TipOnScreen<Drawing>(
            draw: tip =>
            {
                var drawing = new Drawing(tip);
                _made.Add(drawing);
                return drawing;
            },
            takeAway: drawing =>
            {
                _takenAway.Add(drawing);
                return drawing.IsOnScreen;
            });
    }

    /// <summary>MUST FAIL with the next drawn while the last is still leaving.</summary>
    [Fact]
    public void TheNextIsDrawnOnlyWhenTheLastHasLeft()
    {
        _screen.Show(First, _tab);
        _screen.Show(Second, _tab);
        _screen.Show(Second, _tab);
        Assert.Equal(First, Assert.Single(_made).Tip);
        Assert.Same(_made[0], Assert.Single(_takenAway));

        Assert.True(_screen.HasLeft(_made[0]), "it was waited for");
        _screen.Show(Second, _tab);
        Assert.Equal(new[] { First, Second }, _made.Select(drawing => drawing.Tip));
        Assert.True(_screen.IsDrawn(_made[1]));
    }

    /// <summary>One taken away before it was ever on the screen never says it left. MUST FAIL with it waited for: the window would draw no tip again.</summary>
    [Fact]
    public void OneThatNeverReachedTheScreenIsNotWaitedFor()
    {
        _screen.Show(First, _tab);
        _made[0].IsOnScreen = false;

        _screen.Show(Second, _tab);

        Assert.Equal(new[] { First, Second }, _made.Select(drawing => drawing.Tip));
    }

    /// <summary>The page made anew after an Undo has the same tab at a new control: the same tip is drawn there. MUST FAIL with the place not looked at.</summary>
    [Fact]
    public void ATipWhoseControlWasMadeAnewIsDrawnAtTheNewOne()
    {
        _screen.Show(First, _tab);
        _screen.Show(First, _tab);
        Assert.Single(_made);

        object sameTabMadeAnew = new();
        _screen.Show(First, sameTabMadeAnew);
        Assert.False(_screen.IsDrawn(_made[0]));
        _screen.HasLeft(_made[0]);
        _screen.Show(First, sameTabMadeAnew);
        Assert.Equal(new[] { First, First }, _made.Select(drawing => drawing.Tip));
    }

    /// <summary>What the teacher closed went by itself, and is told once; what the window took away did not.</summary>
    [Fact]
    public void OnlyOneStillDrawnGoesByItself()
    {
        _screen.Show(First, _tab);
        Assert.True(_screen.WentByItself(_made[0]));
        Assert.False(_screen.WentByItself(_made[0]));
        Assert.False(_screen.HasLeft(_made[0]));

        _screen.Show(Second, _tab);
        _screen.Show(null, null);
        Assert.False(_screen.WentByItself(_made[1]));
        Assert.True(_screen.HasLeft(_made[1]));
    }
}
