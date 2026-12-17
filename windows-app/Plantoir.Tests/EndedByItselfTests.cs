using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1084 (Round 31), the Windows copy of the mac's <c>EndedByItselfTests</c>:
/// at launch a run of Plantoir that opened and never closed is judged once.
/// A crash (Plantoir's own record of it, or Windows') is offered a report,
/// even when the PC started again since; End task is offered a report; a
/// restart, a shut down or a power cut with no crash record never is, and a
/// quit, an update or a sign out wrote "app closed" and is never judged.
/// </summary>
public sealed class EndedByItselfTests
{
    private static readonly DateTime Opened = new(2026, 12, 16, 21, 12, 3);

    private static string Line(DateTime when, string words) => DateText.Stamp(when) + " · " + words;

    private static string OpenedLine(int pid, DateTime when, string version = "2.0.0") =>
        Line(when, "Plantoir opened — Plantoir " + version + " · pid " + pid + " · C:\\Program Files\\Plantoir\\Plantoir.exe");

    private static List<string> ARunThatStopped(int pid = 4711) => new()
    {
        OpenedLine(pid, Opened),
        Line(Opened.AddSeconds(1), "running on Windows 11"),
        Line(Opened.AddMinutes(28), "ICS3U/1 · built the website"),
    };

    /// <summary>A run with no closed line is found, with its pid, opened time and last line. MUST FAIL if none is found.</summary>
    [Fact]
    public void ARunThatNeverClosedIsFound()
    {
        var run = Assert.Single(EndedByItself.UnclosedRuns(ARunThatStopped()));
        Assert.Equal(4711, run.ProcessId);
        Assert.Equal(Opened, run.Opened);
        Assert.Equal(Opened.AddMinutes(28), run.LastLine);
    }

    /// <summary>Quit, update and sign out each wrote "app closed": never judged. MUST FAIL if a closed run is offered.</summary>
    [Theory]
    [InlineData(QuitConfirmation.ClosingReason.ByTheTeacher)]
    [InlineData(QuitConfirmation.ClosingReason.ToInstallANewVersion)]
    [InlineData(QuitConfirmation.ClosingReason.AskedByWindows)]
    public void AClosedRunIsNeverJudged(QuitConfirmation.ClosingReason reason)
    {
        var lines = ARunThatStopped();
        lines.Add(Line(Opened.AddMinutes(29), ActivityTrail.ClosedLine(reason, 4711)));
        Assert.Empty(EndedByItself.UnclosedRuns(lines));
    }

    /// <summary>The judged line marks the run: offered once. MUST FAIL if a judged run is found again.</summary>
    [Fact]
    public void AJudgedRunIsNeverJudgedAgain()
    {
        var lines = ARunThatStopped();
        var run = Assert.Single(EndedByItself.UnclosedRuns(lines));
        lines.Add(Line(Opened.AddDays(1), EndedByItself.EndedLine(run, EndedByItself.Ending.ForcedToQuit, null)));
        Assert.Empty(EndedByItself.UnclosedRuns(lines));
    }

    /// <summary>A version before 1.8.0 wrote no closed line: its runs are never judged. MUST FAIL if one is.</summary>
    [Fact]
    public void ARunOfAVersionBeforeOneEightIsNeverJudged()
    {
        var lines = new List<string> { OpenedLine(4711, Opened, "1.7.2") };
        Assert.Empty(EndedByItself.UnclosedRuns(lines));
    }

    /// <summary>
    /// The 1084 review's L2: a run opened before Windows last started, whose
    /// last line is stamped after it (another writer, a launcher or a scheduled
    /// deploy, wrote it after the power cut), ended with the computer, never by
    /// End task. With a crash record it still quit unexpectedly. MUST FAIL
    /// with the run judged by a line written after the start of Windows.
    /// </summary>
    [Fact]
    public void ALineWrittenAfterWindowsStartedIsNotTheRunsLastLine()
    {
        DateTime windowsStarted = Opened.AddHours(3);
        var run = new EndedByItself.EndedRun(4711, Opened, windowsStarted.AddMinutes(5));
        Assert.Equal(EndedByItself.Ending.ComputerStartedAgain, EndedByItself.JudgeRun(run, windowsStarted, null));
        Assert.Equal(EndedByItself.Ending.QuitUnexpectedly, EndedByItself.JudgeRun(run, windowsStarted, "crash-4711.txt"));
        var stillUp = new EndedByItself.EndedRun(4711, Opened, Opened.AddMinutes(28));
        Assert.Equal(EndedByItself.Ending.ForcedToQuit, EndedByItself.JudgeRun(stillUp, Opened.AddDays(-2), null));
    }

    /// <summary>The decision, in the contract's order. MUST FAIL if any branch changes.</summary>
    [Theory]
    [InlineData(true, false, EndedByItself.Ending.QuitUnexpectedly)]
    [InlineData(true, true, EndedByItself.Ending.QuitUnexpectedly)]
    [InlineData(false, true, EndedByItself.Ending.ComputerStartedAgain)]
    [InlineData(false, false, EndedByItself.Ending.ForcedToQuit)]
    public void TheDecision(bool crashRecord, bool startedSince, EndedByItself.Ending expected)
    {
        DateTime lastLine = Opened.AddMinutes(28);
        DateTime windowsStarted = startedSince ? lastLine.AddMinutes(5) : lastLine.AddDays(-2);
        Assert.Equal(expected, EndedByItself.Judge(lastLine, windowsStarted, crashRecord ? "crash-4711.txt" : null));
    }

    /// <summary>Only a crash or End task is offered a report. MUST FAIL if a restart is.</summary>
    [Fact]
    public void OnlyACrashOrEndTaskIsOffered()
    {
        Assert.True(EndedByItself.IsOffered(EndedByItself.Ending.QuitUnexpectedly));
        Assert.True(EndedByItself.IsOffered(EndedByItself.Ending.ForcedToQuit));
        Assert.False(EndedByItself.IsOffered(EndedByItself.Ending.ComputerStartedAgain));
    }

    /// <summary>The line opens as the contract's example does. MUST FAIL if the shape changes.</summary>
    [Fact]
    public void TheLineIsTheContractsShape()
    {
        var run = Assert.Single(EndedByItself.UnclosedRuns(ARunThatStopped()));
        Assert.Equal("Plantoir (pid 4711, opened 2026-12-16 21:12:03) ended by itself: it quit unexpectedly; Plantoir's crash record crash-4711.txt",
                     EndedByItself.EndedLine(run, EndedByItself.Ending.QuitUnexpectedly, "crash-4711.txt"));
    }

    /// <summary>
    /// What an unhandled exception leaves: the types and stack frames, never
    /// the message (it can hold a page's path or text). MUST FAIL if the
    /// message reaches the record.
    /// </summary>
    [Fact]
    public void TheOwnRecordCarriesTypesAndFramesNeverTheMessage()
    {
        Exception thrown;
        try
        {
            try { throw new IOException("C:\\Users\\teacher\\Plantoir\\courses\\ICS3U\\secret page.md"); }
            catch (IOException inner) { throw new InvalidOperationException("Student Name wrote this", inner); }
        }
        catch (InvalidOperationException outer) { thrown = outer; }

        string record = EndedByItself.CrashRecordText(thrown);

        Assert.Contains("InvalidOperationException", record);
        Assert.Contains("IOException", record);
        Assert.Contains(nameof(TheOwnRecordCarriesTypesAndFramesNeverTheMessage), record);
        Assert.DoesNotContain("secret page", record);
        Assert.DoesNotContain("Student Name", record);
        Assert.DoesNotContain("teacher", record);
    }
}
