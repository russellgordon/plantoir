using System;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>Delete Archive (#899 W9e): tests first, today's delete for good.</summary>
public static class ArchiveDeleter
{
    public sealed record Outcome(bool Deleted, string? Problem)
    {
        public bool AskAboutDeletingForGood { get; init; }
        public bool DeletedForGood { get; init; }
    }

    public static Outcome Delete(ArchivedItem item, string workingFolder) =>
        Delete(item, workingFolder, UndoForThisProcess.Current.Door(), UndoRecycleBinForThisProcess.Current);

    internal static Outcome Delete(ArchivedItem item, string workingFolder, UndoDoor door, IUndoRecycleBin bin)
    {
        try { CourseRestorer.DeleteArchive(item); return new Outcome(true, null); }
        catch (Exception error) { return new Outcome(false, error.Message); }
    }

    public static Outcome DeleteForGood(ArchivedItem item) => Delete(item, "", null!, null!);

    public static bool WritesATrailLine(Outcome outcome) => false;

    public static string TrailLine(ArchivedItem item, Outcome outcome) => "";
}
