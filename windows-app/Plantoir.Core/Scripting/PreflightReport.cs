using System;
using System.Collections.Generic;
using System.IO;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The report file one preview the app starts names for its build (#899
/// Win-19, the Windows copy of the mac's U4d-P2 and U4d-Q's sweep rule):
/// a new hidden <c>.preflight-changes-&lt;GUID&gt;.json</c> in the working
/// folder's builds folder, outside every course, passed to
/// <c>preview.ps1</c> as <c>--report-preflight-changes &lt;file&gt;</c>.
/// On the run's one <c>PLANTOIR_PREFLIGHT_CHANGES: {"sha256": …}</c> line
/// the file is read once, removed, and its bytes handed to
/// <see cref="PreviewReportStep"/> (Win-18's lander) with this run's maker;
/// a file never read is removed when the run ends (<see cref="Finish"/>).
/// </summary>
/// <remarks>
/// While a report is named and not yet finished its file name is "in use",
/// so the sweep of the builds folder keeps it and its <c>.tmp-&lt;pid&gt;</c>
/// (<c>shared-rules.json</c> → <c>buildOutputLocation.keptDownloadsSurviveTheSweep</c>,
/// <c>reportFilesInUse</c>) and removes any other report file. The sweep runs
/// each time a new report is named, the one moment this process touches that
/// builds folder for a preview. The names in use are this process's own.
/// </remarks>
public sealed class PreflightReport
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The flag a preview the app starts passes, with the file (<c>launcherFlags.preview</c>).</summary>
    public const string Flag = "--report-preflight-changes";

    /// <summary>How every report file's name starts (the mac's <c>PreviewSettingsStep.reportFilePrefix</c>).</summary>
    public const string FilePrefix = ".preflight-changes-";

    /// <summary>The file names of the reports this process has named and not yet finished.</summary>
    private static readonly List<string> NamesNamedNow = new();
    private static readonly object NamesGate = new();

    private readonly Course _course;
    private readonly UndoStepMaker _maker;
    private readonly UndoForThisProcess? _undo;
    private readonly UndoDoor? _door;
    private bool _wasHanded;
    private bool _isFinished;

    /// <summary>The file the build writes its whole report to.</summary>
    public string FilePath { get; }

    // ---- Initializer -----------------------------------------------------------------

    private PreflightReport(string filePath, Course course, UndoStepMaker maker, UndoForThisProcess? undo, UndoDoor? door)
    {
        FilePath = filePath;
        _course = course;
        _maker = maker;
        _undo = undo;
        _door = door;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// A new report for a preview of <paramref name="course"/> in
    /// <paramref name="workingFolder"/>, its step made by
    /// <paramref name="madeBy"/> (<c>sheet</c> for the section window's
    /// Preview, as the mac's <c>UndoStepMaker.sheet</c>).
    /// </summary>
    public static PreflightReport ForAPreview(string workingFolder, Course course, string madeBy) =>
        InBuildsFolder(BuildOutputLocation.BuildsRootFor(workingFolder), course,
                       new UndoStepMaker(madeBy, PreviewReportStep.ActionKey), undo: null, door: null);

    /// <summary>A new report in <paramref name="buildsRoot"/>: the leftovers swept, then a new name taken and counted as in use.</summary>
    internal static PreflightReport InBuildsFolder(string buildsRoot, Course course, UndoStepMaker maker,
                                                   UndoForThisProcess? undo, UndoDoor? door)
    {
        BuildOutputLocation.DiscardLeftoverReportFiles(buildsRoot, NamesInUse());
        string name = FilePrefix + Guid.NewGuid().ToString("D") + ".json";
        lock (NamesGate) NamesNamedNow.Add(name);
        return new PreflightReport(Path.Combine(buildsRoot, name), course, maker, undo, door);
    }

    /// <summary>The file names of the reports a run in this process still names.</summary>
    public static IReadOnlyList<string> NamesInUse()
    {
        lock (NamesGate) return NamesNamedNow.ToArray();
    }

    /// <summary>Whether a builds-folder entry is a report file, or the temporary copy the build writes one through.</summary>
    public static bool IsAReportFile(string name) => name.StartsWith(FilePrefix, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="line"/> is the build's report line (its prefix, then a space).</summary>
    public static bool IsTheLine(string line) =>
        line.Trim().StartsWith(PreviewReportStep.MarkerPrefix + " ", StringComparison.Ordinal);

    /// <summary>
    /// Hands the run's report line over, ONCE: the file is read once and
    /// removed whatever comes next, then its bytes are landed as the one
    /// preview step. A second line lands nothing. A missing or unreadable
    /// file lands nothing.
    /// </summary>
    internal PreviewReportLanding Hand(string line)
    {
        return PreviewReportLanding.Nothing;   // tests-first: not handed yet
#pragma warning disable CS0162
        if (_wasHanded || _isFinished) return PreviewReportLanding.Nothing;
        _wasHanded = true;
        string? sha = PreviewReportStep.Sha256InLine(line.Trim());
        byte[]? bytes = ReadOnce(FilePath);
        RemoveTheFile();
        if (sha is null || bytes is null) return PreviewReportLanding.Nothing;
        return PreviewReportStep.Land(bytes, sha, _course, _maker, _undo, _door);
#pragma warning restore CS0162
    }

    /// <summary>
    /// For a run that ends before its output is read line by line (an
    /// assistant's build through <c>plantoir-mcp</c>): hands the line the run
    /// printed, if any, then finishes. Answers the sentences to show, or null
    /// when no step was made.
    /// </summary>
    internal PreviewReportLanding HandAfterTheRun(string? line)
    {
        PreviewReportLanding landing = PreviewReportLanding.Nothing;
        if (line is not null) landing = Hand(line);
        Finish();
        return landing;
    }

    /// <summary>The run has ended: a file never read is removed, and the name is no longer in use.</summary>
    public void Finish()
    {
        if (_isFinished) return;
        _isFinished = true;
        string name = Path.GetFileName(FilePath);
        lock (NamesGate) NamesNamedNow.Remove(name);
    }

    private void RemoveTheFile()
    {
        try { File.Delete(FilePath); }
        catch (Exception) { /* in the builds folder, outside every course: the next sweep takes it */ }
    }

    private static byte[]? ReadOnce(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (Exception) { return null; }
    }
}
