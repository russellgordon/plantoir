using System.Text.RegularExpressions;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// One place for a dialog in a window (#1022 item 2, #1126): a dialog that
/// must wait is shown by the closing of the one before it, once, in the order
/// it began to wait. No test here waits on a clock.
/// </summary>
public class DialogLineTests
{
    /// <summary>A window's place, as data. As in WinUI, showing a second dialog throws.</summary>
    private sealed class FakeSlot : IDialogSlot
    {
        private TaskCompletionSource? _up;
        public int CaughtUp;
        /// <summary>How often anyone waited on the place itself: only the first in line does.</summary>
        public int Waits;
        public readonly List<string> Shown = new();

        public bool IsHeld => _up is not null;
        public Task UntilItIsFree(CancellationToken leaves) { Interlocked.Increment(ref Waits); return (_up?.Task ?? Task.CompletedTask).WaitAsync(leaves); }
        public Task UntilTheWindowHasCaughtUp() { CaughtUp++; return Task.CompletedTask; }

        /// <summary>Shows a dialog; it completes when <see cref="Close"/> is called.</summary>
        public Func<Task<string>> Show(string name) => async () =>
        {
            if (_up is not null) throw new InvalidOperationException("Only a single ContentDialog can be open at any time.");
            var mine = _up = new TaskCompletionSource();
            Shown.Add(name);
            await mine.Task;
            return name;
        };

        public void Close()
        {
            var closing = _up;
            _up = null;
            closing!.SetResult();
        }
    }

    private static readonly TimeSpan ABackstop = TimeSpan.FromSeconds(10);

    /// <summary>Runs the test's own turns one after another, as a window's thread does.</summary>
    private static async Task Until(Func<bool> isSo)
    {
        using var backstop = new CancellationTokenSource(ABackstop);
        while (!isSo())
        {
            Assert.False(backstop.IsCancellationRequested, "it never came");
            await Task.Yield();
        }
    }

    [Fact]
    public async Task WithNothingUpItIsShownAtOnce()
    {
        var slot = new FakeSlot();
        var turn = new DialogLine().InTurnAsync(slot, () => true, slot.Show("a"));
        Assert.Equal(new[] { "a" }, slot.Shown);
        slot.Close();
        Assert.Equal(new DialogTurn<string>(true, "a"), await turn.WaitAsync(ABackstop));
    }

    /// <summary>First in, first shown, each by the closing of the one before it.</summary>
    [Fact]
    public async Task ThoseWaitingAreShownInTheOrderTheyBeganToWait()
    {
        var slot = new FakeSlot();
        var line = new DialogLine();
        _ = slot.Show("already up")();
        var first = line.InTurnAsync(slot, () => true, slot.Show("first"));
        var second = line.InTurnAsync(slot, () => true, slot.Show("second"));
        var third = line.InTurnAsync(slot, () => true, slot.Show("third"));
        Assert.Equal(new[] { "already up" }, slot.Shown);

        slot.Close();
        await Until(() => slot.Shown.Count == 2);
        slot.Close();
        await first.WaitAsync(ABackstop);
        await Until(() => slot.Shown.Count == 3);
        slot.Close();
        await second.WaitAsync(ABackstop);
        await Until(() => slot.Shown.Count == 4);
        slot.Close();
        await third.WaitAsync(ABackstop);
        Assert.Equal(new[] { "already up", "first", "second", "third" }, slot.Shown);
        Assert.Equal(1, slot.Waits);
    }

    /// <summary>A dialog that opened in the same beat: the turn is kept, however often it happens, and the dialog shown once.</summary>
    [Fact]
    public async Task ATurnLostToAnotherDialogIsNotATryUsedUp()
    {
        var slot = new FakeSlot();
        int refusals = 0;
        Func<Task<string>> show = () =>
        {
            if (refusals < 25) _ = slot.Show("another")();   // it gets in first
            return slot.Show("mine")();
        };
        var turn = new DialogLine().InTurnAsync(slot, () => true, show, refused: _ => refusals++);
        for (int closing = 1; closing <= 25; closing++)
        {
            int soFar = closing;
            await Until(() => refusals == soFar);
            slot.Close();
        }
        await Until(() => slot.Shown.Contains("mine"));
        slot.Close();
        Assert.True((await turn.WaitAsync(ABackstop)).WasShown);
        Assert.Single(slot.Shown, name => name == "mine");
        Assert.Equal(0, slot.CaughtUp);
    }

    [Fact]
    public async Task OneNoLongerWantedAtItsTurnIsNotShownAndTheNextIs()
    {
        var slot = new FakeSlot();
        var line = new DialogLine();
        bool wanted = true;
        _ = slot.Show("already up")();
        var gone = line.InTurnAsync(slot, () => wanted, slot.Show("gone"));
        var next = line.InTurnAsync(slot, () => true, slot.Show("next"));
        wanted = false;
        slot.Close();
        Assert.False((await gone.WaitAsync(ABackstop)).WasShown);
        await Until(() => slot.Shown.Contains("next"));
        slot.Close();
        await next.WaitAsync(ABackstop);
        Assert.Equal(new[] { "already up", "next" }, slot.Shown);
    }

    /// <summary>One that leaves goes at once, and the one behind it does not get past those still in front.</summary>
    [Fact]
    public async Task OneThatLeavesIsDroppedAndTheOrderStands()
    {
        var slot = new FakeSlot();
        var line = new DialogLine();
        using var leaves = new CancellationTokenSource();
        _ = slot.Show("already up")();
        var first = line.InTurnAsync(slot, () => true, slot.Show("first"));
        var left = line.InTurnAsync(slot, () => true, slot.Show("left"), leaves.Token);
        var last = line.InTurnAsync(slot, () => true, slot.Show("last"));
        leaves.Cancel();
        Assert.False((await left.WaitAsync(ABackstop)).WasShown);

        slot.Close();
        await Until(() => slot.Shown.Count == 2);
        Assert.Equal("first", slot.Shown[1]);
        slot.Close();
        await first.WaitAsync(ABackstop);
        await Until(() => slot.Shown.Count == 3);
        slot.Close();
        await last.WaitAsync(ABackstop);
        Assert.Equal(new[] { "already up", "first", "last" }, slot.Shown);
        Assert.Equal(1, slot.Waits);
    }

    /// <summary>Refused with no dialog up: once more when the window has caught up, then said, and the line goes on.</summary>
    [Fact]
    public async Task ADialogThatCannotBeShownIsSaidAndHoldsUpNobody()
    {
        var slot = new FakeSlot();
        var line = new DialogLine();
        int tries = 0;
        Func<Task<string>> broken = () => { tries++; throw new InvalidOperationException("no"); };
        await Assert.ThrowsAsync<InvalidOperationException>(() => line.InTurnAsync(slot, () => true, broken).WaitAsync(ABackstop));
        Assert.Equal(2, tries);
        Assert.Equal(1, slot.CaughtUp);

        var next = line.InTurnAsync(slot, () => true, slot.Show("next"));
        await Until(() => slot.Shown.Count == 1);
        slot.Close();
        Assert.True((await next.WaitAsync(ABackstop)).WasShown);
    }

    /// <summary>A window that closes leaves nobody waiting in it, and nothing joins after.</summary>
    [Fact]
    public async Task AClosedWindowsLineIsEmptyAndStaysSo()
    {
        var slot = new FakeSlot();
        var line = new DialogLine();
        _ = slot.Show("already up")();
        var first = line.InTurnAsync(slot, () => true, slot.Show("first"));
        var second = line.InTurnAsync(slot, () => true, slot.Show("second"));
        Assert.False(line.IsEmptied);
        line.Empty();   // the dialog that was up never says it closed
        Assert.False((await first.WaitAsync(ABackstop)).WasShown);
        Assert.False((await second.WaitAsync(ABackstop)).WasShown);
        slot.Close();
        Assert.False((await line.InTurnAsync(slot, () => true, slot.Show("late")).WaitAsync(ABackstop)).WasShown);
        Assert.Equal(new[] { "already up" }, slot.Shown);
        Assert.True(line.IsEmptied);
    }

    // MARK: - The app's own places

    private static string AppSource(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    private static string Method(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start > 0, "no " + signature);
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    /// <summary>
    /// Every place that once looked again on a clock for another dialog to
    /// close now waits its turn. The Section menu's dialog has a fact of its own below.
    /// </summary>
    [Theory]
    [InlineData("MainWindow.Guidance.cs", "private async System.Threading.Tasks.Task AskAboutTheNextFileAsync()")]
    [InlineData("MainWindow.xaml.cs", "private async void AskBeforeQuittingThroughWork(")]
    [InlineData("Views/TaskProgressView.xaml.cs", "private async System.Threading.Tasks.Task AskQuestion(")]
    [InlineData("Views/PlanShareDialog.cs", "public async Task ShowUntilDone()")]
    public void APlaceThatMustNotLoseItsDialogWaitsItsTurn(string file, string signature)
    {
        string body = Method(AppSource(file.Split('/')), signature);
        Assert.Contains("DialogGate.InTurnAsync(", body);
        Assert.DoesNotContain("Task.Delay", body);
    }

    /// <summary>
    /// The Section menu's dialog holds the answer to a change just made. It
    /// once looked ten times, 150 ms apart, then gave up without a word.
    /// </summary>
    [Fact]
    public void TheSectionMenusDialogWaitsItsTurnHoweverLongThatIs()
    {
        string dialog = AppSource("Views", "SectionVerbDialog.cs");
        Assert.Matches(new Regex(@"private async Task Show\(\) =>\s*await DialogGate\.ShowInTurnAsync\(\(\) => _dialog, "), dialog);
        Assert.DoesNotContain("_dialog.ShowAsync(", dialog);
        Assert.DoesNotContain("Task.Delay", dialog);
    }

    [Fact]
    public void TheRepairsReportWaitsItsTurn()
    {
        string view = AppSource("Views", "SectionDetailView.xaml.cs");
        Assert.Matches(new Regex(@"Task<ContentDialogResult\?> ShowHealthDialogAsync\([^\n]*\) =>\s*DialogGate\.ShowInTurnAsync\("), view);
    }

    /// <summary>The guidance question has no timer left, and Keep Working asks it again.</summary>
    [Fact]
    public void TheGuidanceQuestionComesBackOnKeepWorkingAndNotOnATimer()
    {
        Assert.DoesNotContain("CreateTimer", AppSource("MainWindow.Guidance.cs"));
        string quitting = Method(AppSource("MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        Assert.Matches(new Regex(@"if \(!quit\)\s*\{\s*//[^\n]*\n\s*_ = AskAboutTheNextFileAsync\(\);"), quitting);
        Assert.Matches(new Regex(@"if \(_quitQuestionUp\) \{ pass\.NotAQuit\(\); return; \}"), quitting);
    }

    /// <summary>The closing window empties its line, after its view has handed a script's question on.</summary>
    [Fact]
    public void AClosingWindowEmptiesItsLine()
    {
        string window = AppSource("MainWindow.xaml.cs");
        int handsOn = window.IndexOf("LetGoAsTheWindowCloses(); }", StringComparison.Ordinal);
        int empties = window.IndexOf("DialogGate.EmptyTheLine(_dialogRoot);", StringComparison.Ordinal);
        Assert.True(handsOn > 0 && empties > handsOn);
    }

    /// <summary>A question refused with no dialog up is asked again at the panel's next tick, never dropped.</summary>
    [Fact]
    public void AScriptsQuestionRefusedTwiceIsAskedAgain()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Matches(new Regex(@"_questionRefused = runner;\s*EnsureTicking\(true\);"), Method(panel, "private async System.Threading.Tasks.Task AskQuestion("));
        Assert.Matches(new Regex(@"_questionRefused = null;\s*if \(!isWorking\) EnsureTicking\(false\);\s*AskIfStillWaiting\(refused\);"), panel);
    }

    /// <summary>Why Preview Again was refused is read again at its turn: a refusal no longer true is not shown.</summary>
    [Fact]
    public void TheRepairsRefusalIsReadAgainAtItsTurn()
    {
        string view = AppSource("Views", "SectionDetailView.xaml.cs");
        Assert.Contains("(now = readAgain()) is not null", Method(view, "private async Task PresentRepairOutcomeAsync("));
        string again = Method(view, "private SiteHealthRepair.Outcome? TheRepairsRefusalAsItStandsNow()");
        Assert.Contains("WhyTheRepairCannotBePreviewedNow(notesIt: false)", again);
        Assert.Contains("SectionTabBar.AlertsWait(ShownTab)", again);
    }

    /// <summary>A view that leaves hands its question on BEFORE it leaves the line, or nobody would ask it.</summary>
    [Fact]
    public void AQuestionIsHandedOnBeforeItsViewLeavesTheLine()
    {
        string leaving = Method(AppSource("Views", "TaskProgressView.xaml.cs"), "internal void LetGo()");
        int handedOn = leaving.IndexOf("QuestionAskers.HandOn(asked, this);", StringComparison.Ordinal);
        int leaves = leaving.IndexOf("_leaves.Cancel();", StringComparison.Ordinal);
        Assert.True(handedOn > 0 && leaves > handedOn);
    }
}
