using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #912 C (Russell's ruling of 2026-12-12, round 6: "Wait for Go to finish,
/// then close, as Rename Folder does."): while the start of the year's Go runs
/// from the Get Ready sheet, a close of the last window that goes ahead waits,
/// on an event, for Go to end, then closes; nothing is asked or shown; never
/// while Windows ends the session; a second close while it waits asks nothing.
/// The record is <see cref="StartOfYearGoing"/>, a copy of
/// <c>CourseActivity.WhenEveryFolderRenameSwapEnds</c>; the window's half is
/// read from the source, as <c>FolderRenameCloseTests</c> reads it.
/// </summary>
public sealed class StartOfYearCloseTests
{
    // MARK: - Functions

    private static string WithoutComments(params string[] parts)
    {
        string relative = string.Join("/", parts);
        string path = Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray());
        return UndoWriterScanTests.WithoutComments(File.ReadAllText(path), relative);
    }

    /// <summary>The text of the member that starts with <paramref name="signature"/>, up to its closing brace at four spaces.</summary>
    private static string MemberBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} is not in the source");
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{signature} has no end");
        return source.Substring(start, end - start);
    }

    [Fact]
    public void AWaitForGoWithNoneRunningCompletesAtOnce()
    {
        Assert.False(StartOfYearGoing.AnyIsRunning);
        Assert.True(StartOfYearGoing.WhenEveryGoEnds().IsCompleted, "a wait with no Go running does not complete at once");
    }

    [Fact]
    public void TheWaitEndsWhenTheLastGoEnds()
    {
        IDisposable first = StartOfYearGoing.Begin();
        IDisposable second = StartOfYearGoing.Begin();
        try
        {
            Task wait = StartOfYearGoing.WhenEveryGoEnds();
            Assert.False(wait.IsCompleted, "the wait ended with two Gos running");

            first.Dispose();
            Assert.True(StartOfYearGoing.AnyIsRunning, "one Go still runs, but none is recorded");
            Assert.False(wait.IsCompleted, "the wait ended while a Go still runs");

            // Ending the same Go twice changes nothing.
            first.Dispose();
            Assert.True(StartOfYearGoing.AnyIsRunning, "a Go ended twice counted as two");
            Assert.False(wait.IsCompleted, "a Go ended twice ended the wait");

            second.Dispose();
            Assert.True(wait.IsCompleted, "the wait did not end when the last Go ended");
            Assert.False(StartOfYearGoing.AnyIsRunning);

            second.Dispose();
            Assert.False(StartOfYearGoing.AnyIsRunning);
            Assert.True(StartOfYearGoing.WhenEveryGoEnds().IsCompleted);
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    [Fact]
    public void TheSheetMarksGoForExactlyItsRun()
    {
        string sheet = WithoutComments("Plantoir", "Views", "StartOfYearDialog.cs");
        // The other mark covers Finish and Put Everything Back (#1068).
        int settling = sheet.IndexOf("async Task SettleWhatIsLeft(", StringComparison.Ordinal);
        int press = sheet.IndexOf("dialog.PrimaryButtonClick +=", StringComparison.Ordinal);
        Assert.True(settling >= 0 && press > settling, "the sheet's presses were not found");
        Assert.Contains("StartOfYearGoing.Begin()", sheet[settling..press]);
        sheet = sheet[press..];
        int running = sheet.IndexOf("goIsRunning = true;", StringComparison.Ordinal);
        int begin = sheet.IndexOf("StartOfYearGoing.Begin()", StringComparison.Ordinal);
        int go = sheet.IndexOf("Task.Run(() => GoAndSayWhereItStopped(", StringComparison.Ordinal);
        Assert.True(running >= 0 && go > running, "the sheet's Go no longer runs in Task.Run after goIsRunning: this test is out of date");
        Assert.True(begin > running && begin < go, "the sheet does not mark Go between goIsRunning = true; and Go's Task.Run");
        Assert.Equal(begin, sheet.LastIndexOf("StartOfYearGoing.Begin()", StringComparison.Ordinal));

        int finallyAfterGo = sheet.IndexOf("finally", go, StringComparison.Ordinal);
        int notRunning = sheet.IndexOf("goIsRunning = false;", go, StringComparison.Ordinal);
        Assert.True(finallyAfterGo > go && notRunning > finallyAfterGo, "Go's finally does not clear goIsRunning");
        string finallyBlock = sheet.Substring(finallyAfterGo, notRunning - finallyAfterGo);
        Assert.Contains(".Dispose();", finallyBlock);
    }

    [Fact]
    public void TheLastWindowsCloseWaitsForGoAfterTheQuitGoesAhead()
    {
        string handler = MemberBody(WithoutComments("Plantoir", "MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");

        int guard = handler.IndexOf("if (_waitingForGo) { args.Cancel = true; pass.NotAQuit(); return; }", StringComparison.Ordinal);
        int question = handler.IndexOf("QuitConfirmation.ShouldAsk(", StringComparison.Ordinal);
        Assert.True(guard >= 0 && guard < question, "a second close while the close waits for Go is not answered before the question");

        int goAhead = handler.IndexOf("pass.GoAhead();", StringComparison.Ordinal);
        int decide = handler.IndexOf("bool waitsForGo = !Services.SessionEnding.IsEnding && StartOfYearGoing.AnyIsRunning;", StringComparison.Ordinal);
        Assert.True(goAhead >= 0 && decide > goAhead, "the close does not ask whether Go runs, and the session goes on, after pass.GoAhead()");

        int goesThrough = handler.IndexOf("pass.TheCloseGoesThrough();", decide, StringComparison.Ordinal);
        Assert.True(goesThrough > decide, "the close goes through before it has asked whether Go runs");
        string upToThrough = handler.Substring(decide, goesThrough - decide);
        Assert.Contains("!waitsForGo", upToThrough);

        int waitStart = handler.IndexOf("_waitingForGo = true;", decide, StringComparison.Ordinal);
        int awaitAt = handler.IndexOf("await StartOfYearGoing.WhenEveryGoEnds();", decide, StringComparison.Ordinal);
        int waitEnd = handler.IndexOf("_waitingForGo = false;", decide, StringComparison.Ordinal);
        int close = handler.IndexOf("Close();", waitEnd + 1, StringComparison.Ordinal);
        Assert.True(waitStart > decide && awaitAt > waitStart && waitEnd > awaitAt && close > waitEnd,
            "the close does not wait for Go's end, clearing its flag, before Close()");
        int cancelled = handler.IndexOf("args.Cancel = true;", goesThrough, StringComparison.Ordinal);
        Assert.True(cancelled > goesThrough && cancelled < waitStart, "the close is not cancelled before the wait for Go");

        int caught = handler.LastIndexOf("catch (Exception ex)", StringComparison.Ordinal);
        Assert.True(caught > close, "the handler has no catch after the close");
        Assert.Contains("_waitingForGo = false;", handler.Substring(caught));
    }

    [Fact]
    public void NoTimedWaitStandsInForGo()
    {
        string going = WithoutComments("Plantoir.Core", "Models", "StartOfYearGoing.cs");
        Assert.DoesNotContain("Task.Delay", going);
        Assert.DoesNotContain("Thread.Sleep", going);
        Assert.DoesNotContain("Timer", going);

        string handler = MemberBody(WithoutComments("Plantoir", "MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        int waitStart = handler.IndexOf("_waitingForGo = true;", StringComparison.Ordinal);
        int waitEnd = handler.IndexOf("_waitingForGo = false;", waitStart + 1, StringComparison.Ordinal);
        if (waitStart < 0 || waitEnd < 0) return;   // no wait yet: test 4 says so
        string wait = handler.Substring(waitStart, waitEnd - waitStart);
        Assert.DoesNotContain("Task.Delay", wait);
        Assert.DoesNotContain("Thread.Sleep", wait);
        Assert.DoesNotContain("Timer", wait);
    }

    // #912 n9w (round 7 Q8: "Quit waits for the whole of Go, the copy
    // included, asking nothing. (The "still saving a copy" question on Quit
    // goes for Go and for the assistant's run.)").

    [Fact]
    public void TheAssistantsRunIsMarkedForExactlyItsCall()
    {
        Assert.False(StartOfYearGoing.AnyIsRunning);
        IDisposable? planning = StartOfYearGoing.BeginForTool("plan_prepare_for_start_of_year");
        Assert.Null(planning);
        Assert.False(StartOfYearGoing.AnyIsRunning, "the plan, which changes nothing, was marked as a run");

        IDisposable? run = StartOfYearGoing.BeginForTool(StartOfYearGoing.AssistantsRunTool);
        Assert.Equal("prepare_for_start_of_year", StartOfYearGoing.AssistantsRunTool);
        try
        {
            Assert.True(StartOfYearGoing.AnyIsRunning, "the assistant's start-of-year run is not marked, so a quit would not wait for it");
            Assert.False(StartOfYearGoing.WhenEveryGoEnds().IsCompleted, "a quit's wait would not wait for the assistant's run");
        }
        finally
        {
            run?.Dispose();
        }
        Assert.False(StartOfYearGoing.AnyIsRunning, "the assistant's run stays marked after its call");
    }

    [Fact]
    public void TheBuiltInAssistantsCallIsMarkedFromBeforeItIsSent()
    {
        string client = MemberBody(WithoutComments("Plantoir", "Services", "McpClient.cs"), "public async Task<Plantoir.Core.Assist.AssistToolAnswer> CallTool(");
        int mark = client.IndexOf("using IDisposable? assistantsRun = StartOfYearGoing.BeginForTool(name);", StringComparison.Ordinal);
        int sent = client.IndexOf("await Call(\"tools/call\"", StringComparison.Ordinal);
        Assert.True(sent >= 0, "CallTool no longer sends tools/call: this test is out of date");
        Assert.True(mark >= 0 && mark < sent, "the built-in assistant's call is not marked before it is sent, so a quit during its copy would not wait");
    }

    [Fact]
    public void ARunsOwnCopyIsNeverCountedByTheQuitQuestion()
    {
        // The question counts only the window's own zips (Back Up Now, the
        // restores' archives); Go's copy and the assistant's never join them.
        string window = MemberBody(WithoutComments("Plantoir", "MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        Assert.Contains("var underWay = CourseActivity.UnderWay() with { Copies = SidebarPane.CopiesBeingSaved(Workspace.Courses), SetUps = App.AssistantSetUps.NamesBeingSetUp };", window);
        foreach (string[] file in new[]
                 {
                     new[] { "Plantoir", "Views", "StartOfYearDialog.cs" },
                     new[] { "Plantoir.Core", "Assist", "AssistWorkspace.StartOfYear.cs" },
                 })
        {
            string text = WithoutComments(file);
            Assert.DoesNotContain("_zipping", text);
            Assert.DoesNotContain("ZipKey(", text);
        }
    }
}
