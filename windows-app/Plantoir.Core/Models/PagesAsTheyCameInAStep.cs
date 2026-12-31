using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Keeps a course's record of pages as they came (<see cref="PagesAsTheyCame"/>)
/// true when Plantoir itself writes the text of a page (#1194,
/// <c>pagesAsTheyCame.whoWritesIt</c>): the new digest is added in the same step
/// as the page, so Undo of the step finds and leaves every file as it was.
/// </summary>
/// <remarks>
/// Nothing is ever taken out. A record that cannot be read or written stops
/// nothing and is not said: all it costs is a tip that stays away.
/// <para>Not for the form of the curriculum connections: that change is outside
/// Undo, and is read instead (<c>pagesAsTheyCame.eitherForm</c>).</para>
/// </remarks>
internal sealed class PagesAsTheyCameInAStep
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _path;
    private readonly byte[]? _record;
    private readonly IReadOnlySet<string> _known;
    private readonly bool _canBeWritten;
    private readonly List<string> _added = [];

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The record as the step will leave it; the same bytes when nothing new is in it.</summary>
    internal byte[]? RecordAfter => PagesAsTheyCame.Adding(_added, _record);

    // ---- Initializer -----------------------------------------------------------------

    /// <summary>Reads the record of the course in <paramref name="courseFolder"/> as it is now. One kept online only is not brought down.</summary>
    internal PagesAsTheyCameInAStep(string courseFolder)
    {
        _path = PagesAsTheyCame.RecordPath(courseFolder);
        FileAttributes attributes = 0;
        try { attributes = File.GetAttributes(_path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // the read says what is there
        HeldFiles.FileBytes read = OneDriveFile.IsOnlineOnly(attributes)
            ? new HeldFiles.FileBytes(HeldFiles.ReadOutcome.CouldNotReadNow, null)
            : HeldFiles.ReadBytes(_path);
        _record = read.Data;
        _known = PagesAsTheyCame.DigestsIn(_record);
        _canBeWritten = read.Outcome != HeldFiles.ReadOutcome.CouldNotReadNow && (attributes & FileAttributes.ReadOnly) == 0;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether a page of this course is as it came.</summary>
    internal bool IsAsItCame(byte[] page) => PagesAsTheyCame.IsAsItCame(page, _known);

    /// <summary>Plantoir changes a page from <paramref name="before"/> to <paramref name="after"/>: still as it came if it was. A page the teacher changed is left out.</summary>
    internal void Changed(byte[] before, byte[] after)
    {
        if (IsAsItCame(before)) Made(after);
    }

    /// <summary>Plantoir writes a page of its own, or brings in one that was as it came where it was.</summary>
    internal void Made(byte[] page)
    {
        if (PagesAsTheyCame.DigestOf(page) is { } digest) _added.Add(digest);
    }

    /// <summary>Plans the record into the step, when it holds something new.</summary>
    internal void PlanInto(UndoActionStep step)
    {
        if (_added.Count == 0 || !_canBeWritten) return;
        byte[]? after = RecordAfter;
        if (after is null || ReferenceEquals(after, _record)) return;
        step.WriteBesideThePages(_path, after, plannedFrom: _record);
    }
}
