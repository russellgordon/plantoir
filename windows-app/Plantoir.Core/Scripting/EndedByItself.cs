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

    /// <summary>
    /// <see cref="Judge"/> for one run. A run that opened before Windows last
    /// started cannot have written after it: a later stamped line is another
    /// writer's (a launcher, a scheduled deploy, the outside door) after the
    /// power cut, so the run is judged from its opening (the 1084 review's L2).
    /// </summary>
    public static Ending JudgeRun(EndedRun run, DateTime windowsStarted, string? crashRecord)
    {
        DateTime lastLine = run.Opened < windowsStarted && run.LastLine >= windowsStarted ? run.Opened : run.LastLine;
        return Judge(lastLine, windowsStarted, crashRecord);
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
    public static string EndedLine(EndedRun run, Ending ending, string? crashRecord, bool fromEventLog = false)
    {
        string line = "Plantoir (pid " + run.ProcessId + ", opened " + DateText.Stamp(run.Opened) + EndedMarker;
        return ending switch
        {
            Ending.QuitUnexpectedly when fromEventLog => line + ": it quit unexpectedly; the event log's record " + crashRecord,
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

    /// <summary>What the launch's judging found: the newest run offered a report, how it ended, and when.</summary>
    public sealed record Offer(EndedRun Run, Ending Ending, DateTime EndedAt);

    /// <summary>
    /// At launch, before this run's "Plantoir opened": every run that ended
    /// by itself is written as <c>app ended by itself</c>, and the newest one
    /// offered a report is returned. A run whose process is still Plantoir
    /// (a second copy) is skipped and writes nothing. A crash record is
    /// Plantoir's own (an exception it saw) or Windows' (the Application
    /// log's "Application Error" entry for that pid, which a crash Plantoir
    /// never sees, such as a WinUI fail-fast, still leaves); both are kept in
    /// <c>crash-&lt;pid&gt;.txt</c> beside the trail for the report.
    /// </summary>
    public static Offer? JudgeAtLaunch()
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
        Offer? offered = null;
        foreach (EndedRun run in UnclosedRuns(text.Split('\n')))
        {
            if (StillRunning(run.ProcessId)) continue;
            string recordPath = System.IO.Path.Combine(ActivityTrail.CurrentLogDirectory, CrashRecordName(run.ProcessId));
            string? own = null;
            DateTime endedAt = run.LastLine;
            if (System.IO.File.Exists(recordPath) && System.IO.File.GetLastWriteTime(recordPath) >= run.Opened)
            {
                own = ReadRecord(recordPath);
                endedAt = System.IO.File.GetLastWriteTime(recordPath);
            }
            (string Text, DateTime At)? windows = WindowsRecord(run.ProcessId, run.Opened);
            if (own is null && windows is { } found) endedAt = found.At;
            string? content = CrashRecordContent(own, windows?.Text);
            string? recordName = null;
            if (content is not null && (windows is null || TryWriteRecord(recordPath, content)))
            {
                recordName = CrashRecordName(run.ProcessId);
            }
            Ending ending = JudgeRun(run, started, recordName);
            ActivityTrail.Note(ActivityTrail.Event.AppEndedByItself, EndedLine(run, ending, recordName, fromEventLog: own is null));
            if (IsOffered(ending)) offered = new Offer(run, ending, endedAt);
        }
        return offered;
    }

    private static string? ReadRecord(string path)
    {
        try { return System.IO.File.ReadAllText(path); }
        catch (System.IO.IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static bool TryWriteRecord(string path, string content)
    {
        try
        {
            System.IO.File.WriteAllText(path, content);
            return true;
        }
        catch (System.IO.IOException error)
        {
            ActivityTrail.Note(ActivityTrail.Event.AppEndedByItself, "could not keep the crash record " + System.IO.Path.GetFileName(path) + ": " + error.GetType().Name);
            return false;
        }
        catch (UnauthorizedAccessException error)
        {
            ActivityTrail.Note(ActivityTrail.Event.AppEndedByItself, "could not keep the crash record " + System.IO.Path.GetFileName(path) + ": " + error.GetType().Name);
            return false;
        }
    }

    /// <summary>Plantoir's own record, then Windows', or null when there is neither.</summary>
    public static string? CrashRecordContent(string? own, string? windows)
    {
        if (string.IsNullOrEmpty(own) && string.IsNullOrEmpty(windows)) return null;
        if (string.IsNullOrEmpty(windows)) return own;
        if (string.IsNullOrEmpty(own)) return windows;
        return own + "\n" + windows;
    }

    /// <summary>
    /// The values of an "Application Error" event 1000, in order: the app's
    /// name, version and stamp, the module's name, version and stamp, the
    /// exception code, the offset, the process id (decimal, or hex with 0x on
    /// older Windows), its creation time, the app's path, the module's path.
    /// </summary>
    public static bool IsWindowsRecordOf(IReadOnlyList<string> values, int processId)
    {
        if (values.Count < 9) return false;
        if (!string.Equals(values[0], "Plantoir.exe", StringComparison.OrdinalIgnoreCase)) return false;
        string spelled = values[8].Trim();
        int pid;
        bool read = spelled.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? int.TryParse(spelled.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out pid)
            : int.TryParse(spelled, NumberStyles.None, CultureInfo.InvariantCulture, out pid);
        return read && pid == processId;
    }

    /// <summary>Windows' record as plain text: what crashed and where, never the computer's name. The report cleans the paths.</summary>
    public static string WindowsRecordText(IReadOnlyList<string> values)
    {
        string At(int index) => index < values.Count ? values[index] : "";
        return "Windows' record of the crash (Application Error, event 1000)\n"
            + "application: " + At(0) + " " + At(1) + "\n"
            + "module: " + At(3) + " " + At(4) + "\n"
            + "exception code: " + At(6) + "\n"
            + "offset: " + At(7) + "\n"
            + "application path: " + At(10) + "\n"
            + "module path: " + At(11) + "\n";
    }

    /// <summary>The file names of the crash records the trail's "app ended by itself" lines name, oldest first.</summary>
    public static IReadOnlyList<string> CrashRecordNames(string trail)
    {
        var names = new List<string>();
        foreach (string line in trail.Split('\n'))
        {
            if (!line.Contains(EndedMarker, StringComparison.Ordinal)) continue;
            var match = System.Text.RegularExpressions.Regex.Match(line, @"\bcrash-\d+\.txt\b");
            if (match.Success && !names.Contains(match.Value)) names.Add(match.Value);
        }
        return names;
    }

    /// <summary>
    /// Windows' record of a crash of <paramref name="processId"/> since the run
    /// opened, read with wevtutil (no setting changed, nothing waited for); null
    /// when there is none or the log cannot be read.
    /// </summary>
    private static (string Text, DateTime At)? WindowsRecord(int processId, DateTime opened)
    {
        if (!OperatingSystem.IsWindows()) return null;
        int seconds = (int)Math.Min(int.MaxValue / 1000, Math.Max(60, (DateTime.Now - opened).TotalSeconds + 60));
        string query = "*[System[Provider[@Name='Application Error'] and (EventID=1000) and TimeCreated[timediff(@SystemTime) <= " + (seconds * 1000L) + "]]]";
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            foreach (string argument in new[] { "qe", "Application", "/q:" + query, "/f:xml", "/rd:true", "/c:50" }) start.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(start);
            if (process is null) return null;
            string xml = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            var root = System.Xml.Linq.XElement.Parse("<events>" + xml + "</events>");
            foreach (var entry in root.Elements())
            {
                var values = new List<string>();
                DateTime at = DateTime.Now;
                foreach (var element in entry.Descendants())
                {
                    if (element.Name.LocalName == "Data") values.Add(element.Value);
                    if (element.Name.LocalName == "TimeCreated" && DateTime.TryParse((string?)element.Attribute("SystemTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime utc))
                        at = utc.ToLocalTime();
                }
                if (at >= opened && IsWindowsRecordOf(values, processId)) return (WindowsRecordText(values), at);
            }
            return null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or System.IO.IOException or System.Xml.XmlException or InvalidOperationException)
        {
            ActivityTrail.Note(ActivityTrail.Event.AppEndedByItself, "could not read the event log for the run of pid " + processId + ": " + error.GetType().Name);
            return null;
        }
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
