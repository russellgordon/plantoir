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
        public Func<bool> View = () => false;
        public bool ComeIntoView() { Asked.Add("into view"); return View(); }
        public string? DialogUp { get { Asked.Add("dialog"); return "About Plantoir"; } }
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
        string[] aLook = ["enabled", "into view", "to the front", "box", "pointer at 150,210", "what is at 150,210", "box"];
        Assert.Equal(aLook.Concat(aLook), control.Asked);   // two looks alike
    }

    [Fact]
    public void AGreyedControlIsNotPressedAndTheRestIsNotAsked()
    {
        var control = new Pretend { Enabled = () => false };
        Assert.Contains("Deploy is greyed", Refusal(control));
        // The dialog's title is asked for the message only, once the press has been given up.
        Assert.Equal("dialog", control.Asked[^1]);
        Assert.All(control.Asked.SkipLast(1), asked => Assert.Equal("enabled", asked));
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
        int boxes = 0;   // still within each look, elsewhere at the next: given up too, and in time
        Assert.Contains("still moving", Refusal(new Pretend { Where = () => new Rectangle(100, 200 + boxes++ / 2, 100, 20) }));
    }

    [Fact]
    public void ACoverThatGoesAwayIsWaitedOut()
    {
        int looks = 0;
        Assert.Equal(new Point(150, 210),
                     RealPress.WhenItWouldLand(new Pretend { Cover = () => ++looks < 3 ? "a dialog closing" : null }, TimeSpan.FromSeconds(10)));
        Assert.Equal(4, looks);   // the third is clear, and so is the one after it
    }

    [Fact]
    public void UiAutomationNotAnsweringIsSaidAndNeverTakenForAFreeControl() =>
        Assert.Contains("UI Automation did not answer about Deploy",
                        Refusal(new Pretend { Cover = () => throw new COMException("Operation timed out.", unchecked((int)0x80131505)) }));

    private static COMException NotAvailable => new("gone", unchecked((int)0x80040201));

    [Fact]
    public void AControlTheWindowDrewAgainIsSaidToBeGoneAtOnce()
    {
        var control = new Pretend { Where = () => throw NotAvailable };
        Assert.Contains("Deploy is gone", Refusal(control));
        Assert.Single(control.Asked, asked => asked == "enabled");   // one look
    }

    [Fact]
    public void ACoverThatClosesWhileItIsLookedAtIsLookedAtAgain()
    {
        int looks = 0;
        var control = new Pretend
        {
            Cover = () =>
            {
                if (++looks < 3) throw NotAvailable;
                return null;
            },
        };
        Assert.Equal(new Point(150, 210), RealPress.WhenItWouldLand(control, TimeSpan.FromSeconds(10)));
        Assert.Equal(4, looks);   // the third is clear, and so is the one after it
    }

    /// <summary>On a slow machine one look can use up the whole patience, and a cover that went away in it settles nothing.</summary>
    [Fact]
    public void ALookThatOnlySawTheCoverGoIsNotTheLastWord()
    {
        int looks = 0;
        var control = new Pretend
        {
            Cover = () =>
            {
                if (++looks > 1) return "the dialog \"About Plantoir\"";
                Thread.Sleep(Short * 2);
                throw NotAvailable;
            },
        };
        Assert.Contains("Deploy is covered by the dialog", Refusal(control));
    }

    /// <summary>A menu still opening: its item stands still within one look and is elsewhere at the next.</summary>
    [Fact]
    public void AControlElsewhereAtTheNextLookIsLookedAtAgain()
    {
        int boxes = 0;
        var control = new Pretend { Where = () => new Rectangle(100, ++boxes <= 2 ? 180 : 200, 100, 20) };
        Assert.Equal(new Point(150, 210), RealPress.WhenItWouldLand(control, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void AMenuThatTakesThePressIsWaitedForUntilItHasClosed()
    {
        int looks = 0;
        RealPress.WaitForItsMenuToClose(new Pretend { Cover = () => ++looks < 3 ? null : "the window" }, new Point(150, 210), TimeSpan.FromSeconds(10));
        Assert.Equal(3, looks);
    }

    [Fact]
    public void AMenuThatDidNotTakeThePressIsSaid()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => RealPress.WaitForItsMenuToClose(new Pretend(), new Point(150, 210), Short));
        Assert.Contains("the menu did not take the press", error.Message);
    }

    [Fact]
    public void AMenuItemThatIsGoneHasClosed() =>
        RealPress.WaitForItsMenuToClose(new Pretend { Cover = () => throw NotAvailable },
                                        new Point(150, 210), Short);

    [Fact]
    public void ACoverThatNeverStopsClosingIsNotCalledTheControlBeingGone()
    {
        string refusal = Refusal(new Pretend { Cover = () => throw NotAvailable });
        Assert.Contains("What was over Deploy went away", refusal);
        Assert.DoesNotContain("Deploy is gone", refusal);
    }

    [Fact]
    public void TheDialogThatIsUpIsAskedForOnceWhenThePressIsGivenUp()
    {
        var control = new Pretend { Cover = () => "something with no name of its own" };
        Assert.Contains("The dialog \"About Plantoir\" is up.", Refusal(control));
        Assert.Equal("dialog", control.Asked[^1]);
        Assert.Single(control.Asked, asked => asked == "dialog");
    }

    [Fact]
    public void TheTimeALongFormTakesToScrollIsNotTakenFromThePatience()
    {
        int looks = 0;
        var control = new Pretend
        {
            View = () =>
            {
                if (looks > 0) return false;
                Thread.Sleep(Short * 2);
                return true;
            },
            Cover = () => ++looks < 2 ? "a header still sliding" : null,
        };
        Assert.Equal(new Point(150, 210), RealPress.WhenItWouldLand(control, Short));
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
        // And as the preview's was measured to be: its parents do lead to the view.
        ["preview"] = "window", ["document"] = "preview", ["paragraph"] = "document",
        ["link"] = "paragraph", ["link's words"] = "link", ["page's own menu"] = "document",
        // And with the view standing twice above the link, one inside the other.
        ["outer view"] = "window", ["inner view"] = "outer view", ["inner document"] = "inner view", ["inner link"] = "inner document",
    };

    private static bool Lands(string control, string hit) => RealPress.WouldLand(
        control, hit,
        one => InsideOf.GetValueOrDefault(one),
        one => one == "web view" ? new[] { "page" } : InsideOf.Where(pair => pair.Value == one).Select(pair => pair.Key),
        (one, other) => one == other,
        one => one is "deploy" or "row" or "row's button" or "link" or "inner link",
        one => one is "web view" or "preview" or "outer view" or "inner view",
        one => one is "page" or "document" or "inner document" or "window");   // a window is a pane too

    [Theory]
    [InlineData("deploy", "deploy")]
    [InlineData("deploy", "deploy's words")]
    [InlineData("row's title", "row")]
    [InlineData("web view", "page's link")]
    [InlineData("link", "link's words")]
    [InlineData("link", "preview")]      // in the web view, and clear: the pointer finds only the view
    [InlineData("link", "document")]
    [InlineData("inner link", "outer view")]   // what the pointer found in VM C, 2026-12-24
    [InlineData("inner link", "inner view")]
    [InlineData("inner link", "inner document")]
    public void ThePointerIsOnIt(string control, string hit) => Assert.True(Lands(control, hit));

    [Theory]
    [InlineData("deploy", "dialog")]
    [InlineData("deploy", "dialog's words")]
    [InlineData("deploy", "form")]
    [InlineData("deploy", "window")]
    [InlineData("row's button", "row")]
    [InlineData("row's title", "row's button")]
    [InlineData("web view", "dialog")]
    [InlineData("link", "dialog")]            // in the web view, under a dialog
    [InlineData("link", "dialog's words")]
    [InlineData("link", "window")]
    [InlineData("inner link", "window")]
    [InlineData("inner link", "preview")]
    [InlineData("link", "web view")]          // another web view, over its own
    [InlineData("link", "page's own menu")]
    [InlineData("link", "paragraph")]
    [InlineData("deploy", "preview")]         // outside the web view, under it
    [InlineData("deploy", "document")]
    [InlineData("deploy", "link")]
    public void ThePointerIsOnSomethingElse(string control, string hit) => Assert.False(Lands(control, hit));
}
