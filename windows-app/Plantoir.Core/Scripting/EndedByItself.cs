using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// #1084 (Round 31), the Windows copy of the mac's <c>EndedByItself</c>: at
/// launch, before this run writes its own "Plantoir opened" line, every run
/// that opened and never closed, and was never judged, is judged once and
/// written as <c>app ended by itself</c>; that line marks it judged. The
/// decision is the contract's (<c>mustRecord</c> → "app ended by itself"):
/// a crash record for that pid → quit unexpectedly (a crash then a restart
/// is still a crash); else Windows started again after the run's last line
/// → a restart, a shut down or a power cut, no report offered; else End task.
/// </summary>
public static class EndedByItself
{
    public enum Ending { QuitUnexpectedly, ForcedToQuit, ComputerStartedAgain }

    public sealed record EndedRun(int ProcessId, DateTime Opened, DateTime LastLine);

    private const string OpenedWords = " · Plantoir opened — Plantoir ";
    private const string ClosedWords = " · Plantoir closed — ";
    private const string EndedStart = " · Plantoir (pid ";
    private const string EndedMarker = ") ended by itself";

    /// <summary>The runs, oldest first, that opened and never closed and were never judged.</summary>
    public static IReadOnlyList<EndedRun> UnclosedRuns(IReadOnlyList<string> lines)
    {
        var open = new List<(int Pid, DateTime Opened, DateTime Last)>();
        var judged = new HashSet<(int, DateTime)>();
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');
            if (ActivityTrail.MomentOf(line) is not { } moment) continue;
            string words = line.Substring(DateText.StampFormat.Length);
            if (words.StartsWith(OpenedWords, StringComparison.Ordinal))
            {
                if (PidAfter(words, " · pid ") is { } pid && JudgedVersion(words.Substring(OpenedWords.Length)))
                {
                    open.Add((pid, moment, moment));
                }
            }
            else if (words.StartsWith(ClosedWords, StringComparison.Ordinal))
            {
                if (PidAfter(words, " · pid ") is { } pid) open.RemoveAll(run => run.Pid == pid);
            }
            else if (words.StartsWith(EndedStart, StringComparison.Ordinal) && words.Contains(EndedMarker, StringComparison.Ordinal))
            {
                int comma = words.IndexOf(", opened ", StringComparison.Ordinal);
                if (comma > 0 && int.TryParse(words.AsSpan(EndedStart.Length, comma - EndedStart.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int pid)
                    && ActivityTrail.MomentOf(words.Substring(comma + ", opened ".Length)) is { } openedAt)
                {
                    judged.Add((pid, openedAt));
                }
            }
            else if (open.Count > 0)
            {
                // A line of the newest open run (launchers and the outside door write too; the newest run is the one still going).
                var newest = open[open.Count - 1];
                open[open.Count - 1] = (newest.Pid, newest.Opened, moment);
            }
        }
        var result = new List<EndedRun>();
        foreach (var run in open)
        {
            if (!judged.Contains((run.Pid, run.Opened))) result.Add(new EndedRun(run.Pid, run.Opened, run.Last));
        }
        return result;
    }

    private static int? PidAfter(string words, string marker)
    {
        int at = words.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return null;
        int start = at + marker.Length;
        int end = start;
        while (end < words.Length && char.IsAsciiDigit(words[end])) end++;
        if (end == start) return null;
        return int.Parse(words.AsSpan(start, end - start), CultureInfo.InvariantCulture);
    }

    /// <summary>A version before 1.8.0 wrote no "app closed" line, so its runs are never judged.</summary>
    private static bool JudgedVersion(string afterName)
    {
        int end = afterName.IndexOf(' ');
        string spelled = end < 0 ? afterName : afterName.Substring(0, end);
        return Version.TryParse(spelled, out Version? version) && version >= new Version(1, 8, 0);
    }

    /// <summary>The contract's order: a crash record wins, then a start of Windows since the run's last line, else End task.</summary>
    public static Ending Judge(DateTime lastLine, DateTime windowsStarted, string? crashRecord)
    {
        if (!string.IsNullOrEmpty(crashRecord)) return Ending.QuitUnexpectedly;
        if (windowsStarted > lastLine) return Ending.ComputerStartedAgain;
        return Ending.ForcedToQuit;
    }

    /// <summary>A report is offered after a crash or End task, never after a restart, a shut down or a power cut.</summary>
    public static bool IsOffered(Ending ending) => ending != Ending.ComputerStartedAgain;

    /// <summary>The words of <c>app ended by itself</c>.</summary>
    public static string EndedLine(EndedRun run, Ending ending, string? crashRecord)
    {
        string line = "Plantoir (pid " + run.ProcessId + ", opened " + DateText.Stamp(run.Opened) + EndedMarker;
        return ending switch
        {
            Ending.QuitUnexpectedly => line + ": it quit unexpectedly; Plantoir's crash record " + crashRecord,
            Ending.ComputerStartedAgain => line + ": the PC started again since (a restart, a shut down or a power cut); no report offered",
            _ => line + ": it was forced to quit (no crash record)",
        };
    }

    /// <summary>The file name of the record an unhandled exception leaves for the run of <paramref name="processId"/>.</summary>
    public static string CrashRecordName(int processId) => "crash-" + processId + ".txt";

    /// <summary>
    /// What Plantoir writes when an exception goes unhandled: each exception's
    /// type and its stack frames (method names only, no file paths), the
    /// inner ones after. Never a message: it can hold a page's path or text.
    /// </summary>
    public static string CrashRecordText(Exception thrown)
    {
        var text = new StringBuilder();
        Exception? current = thrown;
        while (current is not null)
        {
            text.Append(current.GetType().FullName).Append(" 0x").Append(current.HResult.ToString("X8", CultureInfo.InvariantCulture)).Append('\n');
            var trace = new System.Diagnostics.StackTrace(current, fNeedFileInfo: false);
            foreach (var frame in trace.GetFrames())
            {
                var method = frame.GetMethod();
                if (method is null) continue;
                text.Append("   at ").Append(method.DeclaringType?.FullName).Append('.').Append(method.Name).Append('\n');
            }
            current = current.InnerException;
        }
        return text.ToString();
    }

    /// <summary>
    /// At launch, before this run's "Plantoir opened": every run that ended
    /// by itself is written as <c>app ended by itself</c>, and the newest one
    /// offered a report is returned. A run whose process is still Plantoir
    /// (a second copy) is skipped and writes nothing.
    /// </summary>
    public static (EndedRun Run, Ending Ending)? JudgeAtLaunch()
    {
        string path = ActivityTrail.CurrentLogPath;
        if (!System.IO.File.Exists(path)) return null;
        string text;
        using (var stream = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete))
        using (var reader = new System.IO.StreamReader(stream, Encoding.UTF8))
        {
            text = reader.ReadToEnd();
        }
        DateTime started = WindowsStarted();
        (EndedRun Run, Ending Ending)? offered = null;
        foreach (EndedRun run in UnclosedRuns(text.Split('\n')))
        {
            if (StillRunning(run.ProcessId)) continue;
            string record = System.IO.Path.Combine(ActivityTrail.CurrentLogDirectory, CrashRecordName(run.ProcessId));
            string? recordName = System.IO.File.Exists(record) && System.IO.File.GetLastWriteTime(record) >= run.Opened
                ? CrashRecordName(run.ProcessId) : null;
            Ending ending = Judge(run.LastLine, started, recordName);
            ActivityTrail.Note(ActivityTrail.Event.AppEndedByItself, EndedLine(run, ending, recordName));
            if (IsOffered(ending)) offered = (run, ending);
        }
        return offered;
    }

    private static bool StillRunning(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            return !process.HasExited && string.Equals(process.ProcessName, self.ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>Writes this run's own record of an unhandled exception beside the trail; never throws.</summary>
    public static void WriteCrashRecord(Exception? thrown)
    {
        if (thrown is null) return;
        try
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(ActivityTrail.CurrentLogDirectory, CrashRecordName(Environment.ProcessId)),
                CrashRecordText(thrown));
        }
        catch (System.IO.IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>When Windows last started: now less the time since it started (sleep included).</summary>
    public static DateTime WindowsStarted() => DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
}
