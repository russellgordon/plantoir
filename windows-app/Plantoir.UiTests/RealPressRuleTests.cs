using System.Drawing;
using System.Runtime.InteropServices;

namespace Plantoir.UiTests;

/// <summary>
/// The rule of every press (#1139, <see cref="RealPress"/>), pinned WITHOUT a
/// desktop: the order of its looks, that a press is given up and says why,
/// that a control which comes free is pressed, and what counts as hitting it.
/// </summary>
public class RealPressRuleTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(250);

    private sealed class Pretend : IPressTarget
    {
        public List<string> Asked { get; } = new();
        public Func<bool> Enabled = () => true;
        public Func<Rectangle> Where = () => new Rectangle(100, 200, 100, 20);
        public Func<string?> Cover = () => null;
        public Action Front = () => { };
        public bool Offscreen;

        public string Name => "Deploy";
        public bool IsEnabled { get { Asked.Add("enabled"); return Enabled(); } }
        public void ComeIntoView() => Asked.Add("into view");
        public void ComeToTheFront() { Asked.Add("to the front"); Front(); }
        public Rectangle Box { get { Asked.Add("box"); return Where(); } }
        public bool IsOffscreen => Offscreen;
        public Rectangle? Within => new Rectangle(0, 0, 800, 600);
        public void PointAt(Point at) => Asked.Add($"pointer at {at.X},{at.Y}");
        public string? InTheWayAt(Point at) { Asked.Add($"what is at {at.X},{at.Y}"); return Cover(); }
    }

    private static string Refusal(Pretend control) =>
        Assert.Throws<ClickWouldMissException>(() => { RealPress.WhenItWouldLand(control, Short); }).Message;

    [Fact]
    public void TheLooksAreMadeInTheOrderThatMakesEachOneTrue()
    {
        var control = new Pretend();
        Assert.Equal(new Point(150, 210), RealPress.WhenItWouldLand(control, Short));
        Assert.Equal(new[] { "enabled", "into view", "to the front", "box", "pointer at 150,210", "what is at 150,210", "box" }, control.Asked);
    }

    [Fact]
    public void AGreyedControlIsNotPressedAndTheRestIsNotAsked()
    {
        var control = new Pretend { Enabled = () => false };
        Assert.Contains("Deploy is greyed", Refusal(control));
        Assert.All(control.Asked, asked => Assert.Equal("enabled", asked));
    }

    [Fact]
    public void ACoveredControlIsNotPressedAndTheRefusalNamesTheCover() =>
        Assert.Contains("Deploy is covered by the dialog \"About Plantoir\"",
                        Refusal(new Pretend { Cover = () => "the dialog \"About Plantoir\"" }));

    [Fact]
    public void AControlThatIsStillOffScreenAfterScrollingIsNotPressed()
    {
        var control = new Pretend { Offscreen = true };
        Assert.Contains("off screen", Refusal(control));
        Assert.Contains("into view", control.Asked);
        Assert.DoesNotContain("what is at 150,210", control.Asked);
    }

    [Fact]
    public void AControlThatKeepsMovingIsNotPressed()
    {
        int top = 200;
        Assert.Contains("still moving", Refusal(new Pretend { Where = () => new Rectangle(100, top++, 100, 20) }));
    }

    [Fact]
    public void ACoverThatGoesAwayIsWaitedOut()
    {
        int looks = 0;
        Assert.Equal(new Point(150, 210),
                     RealPress.WhenItWouldLand(new Pretend { Cover = () => ++looks < 3 ? "a dialog closing" : null }, TimeSpan.FromSeconds(10)));
        Assert.Equal(3, looks);
    }

    [Fact]
    public void UiAutomationNotAnsweringIsSaidAndNeverTakenForAFreeControl() =>
        Assert.Contains("UI Automation did not answer about Deploy",
                        Refusal(new Pretend { Cover = () => throw new COMException("Operation timed out.", unchecked((int)0x80131505)) }));

    [Fact]
    public void AControlTheWindowDrewAgainIsSaidToBeGoneAtOnce()
    {
        int looks = 0;
        var control = new Pretend { Cover = () => { looks++; throw new COMException("gone", unchecked((int)0x80040201)); } };
        Assert.Contains("Deploy is gone", Refusal(control));
        Assert.Equal(1, looks);
    }

    [Fact]
    public void AWindowThatCannotComeInFrontEndsThePressWithItsOwnWords()
    {
        var control = new Pretend { Front = () => throw new InvalidOperationException("Plantoir could not be brought in front") };
        var error = Assert.Throws<InvalidOperationException>(() => { RealPress.WhenItWouldLand(control, Short); });
        Assert.Contains("could not be brought in front", error.Message);
        Assert.DoesNotContain("box", control.Asked);
    }

    // ---- What counts as hitting it ----------------------------------------

    /// <summary>A small window: a form with a button and its words, a row with its title and a button of its own, a dialog, and a page.</summary>
    private static readonly Dictionary<string, string> InsideOf = new()
    {
        ["form"] = "window", ["deploy"] = "form", ["deploy's words"] = "deploy",
        ["row"] = "window", ["row's title"] = "row", ["row's button"] = "row",
        ["dialog"] = "window", ["dialog's words"] = "dialog",
        ["web view"] = "window",
        // As a page's own tree may be: its parents lead to the window, not to the view that shows it.
        ["page"] = "window", ["page's link"] = "page",
    };

    private static bool Lands(string control, string hit) => RealPress.WouldLand(
        control, hit,
        one => InsideOf.GetValueOrDefault(one),
        one => one == "web view" ? new[] { "page" } : InsideOf.Where(pair => pair.Value == one).Select(pair => pair.Key),
        (one, other) => one == other,
        one => one is "deploy" or "row" or "row's button");

    [Theory]
    [InlineData("deploy", "deploy")]
    [InlineData("deploy", "deploy's words")]
    [InlineData("row's title", "row")]
    [InlineData("web view", "page's link")]
    public void ThePointerIsOnIt(string control, string hit) => Assert.True(Lands(control, hit));

    [Theory]
    [InlineData("deploy", "dialog")]
    [InlineData("deploy", "dialog's words")]
    [InlineData("deploy", "form")]
    [InlineData("deploy", "window")]
    [InlineData("row's button", "row")]
    [InlineData("row's title", "row's button")]
    [InlineData("web view", "dialog")]
    public void ThePointerIsOnSomethingElse(string control, string hit) => Assert.False(Lands(control, hit));
}
