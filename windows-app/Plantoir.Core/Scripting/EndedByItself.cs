using System;
using System.Collections.Generic;

namespace Plantoir.Core.Scripting;

/// <summary>#1084 (Round 31): a run that opened and never closed, judged once at the next launch.</summary>
public static class EndedByItself
{
    public enum Ending { QuitUnexpectedly, ForcedToQuit, ComputerStartedAgain }

    public sealed record EndedRun(int ProcessId, DateTime Opened, DateTime LastLine);

    public static IReadOnlyList<EndedRun> UnclosedRuns(IReadOnlyList<string> lines) => Array.Empty<EndedRun>();

    public static Ending Judge(DateTime lastLine, DateTime windowsStarted, string? crashRecord) => Ending.ForcedToQuit;

    public static bool IsOffered(Ending ending) => true;

    public static string EndedLine(EndedRun run, Ending ending, string? crashRecord) => "";

    public static string CrashRecordText(Exception thrown) => thrown.ToString();
}
