namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The cases of <see cref="SharedMediaProblem"/>, one per case of the mac's
/// <c>SharedMediaStore.Problem</c> (785b-3), in its order.
/// </summary>
public enum SharedMediaProblemCase
{
    NotASmallBackupName,
    NameAlreadyTaken,
    MediaUnreadable,
    MediaFolderUnreadable,
    MediaNameCannotBeKept,
    MediaChangedWhileBeingSaved,
    StoreCopyDidNotMatch,
    MediaHasTooManyEntries,
    CouldNotSave,
    BackupFolderUnreadable,
    BackupDidNotReadBack,
    RestoreFolderUnreadable,
    CouldNotMakeAFolder,
    ListUnreadable,
    CouldNotKeepForUndo,
    MediaNotPutBack,
}

/// <summary>
/// What went wrong in the shared Media store (#912 W3), in words a teacher can
/// be shown: the mac's <c>SharedMediaStore.Problem</c>. Every one of them means
/// nothing was published. <see cref="Message"/> is built only from
/// <see cref="SharedMediaWording"/>'s templates, which are
/// <c>backups.sharedMedia.wording</c>'s; a program's or the system's own words
/// travel separately in <see cref="ProgramWords"/>, for the trail only, and never
/// reach the sentence (THE MODEL, line 4).
/// </summary>
public sealed class SharedMediaProblem : Exception
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Which problem this is.</summary>
    public SharedMediaProblemCase Case { get; }

    /// <summary>
    /// The backup's file name (<c>NotASmallBackupName</c>, <c>NameAlreadyTaken</c>,
    /// <c>ListUnreadable</c>, <c>MediaNotPutBack</c>) or the path inside the course
    /// (<c>MediaUnreadable</c>, <c>MediaNameCannotBeKept</c>,
    /// <c>MediaChangedWhileBeingSaved</c>, <c>StoreCopyDidNotMatch</c>,
    /// <c>CouldNotMakeAFolder</c>); null for the other cases.
    /// </summary>
    public string? Named { get; }

    /// <summary>The limit passed, for <c>MediaHasTooManyEntries</c>; zero otherwise.</summary>
    public int Count { get; }

    /// <summary>
    /// A program's or the system's own words (<c>CouldNotSave</c>,
    /// <c>CouldNotKeepForUndo</c>), for the trail only; null when none were given.
    /// </summary>
    public string? ProgramWords { get; }

    // ---- Computed properties -------------------------------------------------------

    /// <summary>The sentence a teacher reads: a contract template, filled.</summary>
    public override string Message
    {
        get
        {
            switch (Case)
            {
                case SharedMediaProblemCase.NotASmallBackupName:
                    return SharedMediaWording.NotASmallBackupName;
                case SharedMediaProblemCase.NameAlreadyTaken:
                    return SharedMediaWording.WithBackup(SharedMediaWording.NameAlreadyTaken, Named!);
                case SharedMediaProblemCase.MediaUnreadable:
                    return SharedMediaWording.WithPath(SharedMediaWording.MediaUnreadable, Named!);
                case SharedMediaProblemCase.MediaFolderUnreadable:
                    return SharedMediaWording.WithPath(SharedMediaWording.MediaFolderUnreadableOnWindows, Named!);
                case SharedMediaProblemCase.MediaNameCannotBeKept:
                    return SharedMediaWording.WithPath(SharedMediaWording.MediaNameCannotBeKept, Named!);
                case SharedMediaProblemCase.MediaChangedWhileBeingSaved:
                    return SharedMediaWording.WithPath(SharedMediaWording.MediaChangedWhileBeingSaved, Named!);
                case SharedMediaProblemCase.StoreCopyDidNotMatch:
                    return SharedMediaWording.WithPath(SharedMediaWording.CopyDidNotMatch, Named!);
                case SharedMediaProblemCase.MediaHasTooManyEntries:
                    return SharedMediaWording.WithCount(SharedMediaWording.TooManyEntries, Count);
                case SharedMediaProblemCase.CouldNotSave:
                    return SharedMediaWording.CouldNotSave;
                case SharedMediaProblemCase.BackupFolderUnreadable:
                    return SharedMediaWording.BackupFolderUnreadable;
                case SharedMediaProblemCase.BackupDidNotReadBack:
                    return SharedMediaWording.BackupDidNotReadBack;
                case SharedMediaProblemCase.RestoreFolderUnreadable:
                    return SharedMediaWording.RestoreFolderUnreadable;
                case SharedMediaProblemCase.CouldNotMakeAFolder:
                    return SharedMediaWording.WithPath(SharedMediaWording.CouldNotMakeAFolder, Named!);
                case SharedMediaProblemCase.ListUnreadable:
                    return SharedMediaWording.WithBackup(SharedMediaWording.ListUnreadable, Named!);
                case SharedMediaProblemCase.CouldNotKeepForUndo:
                    return SharedMediaWording.CouldNotKeepForUndo;
                case SharedMediaProblemCase.MediaNotPutBack:
                    return SharedMediaWording.WithBackup(SharedMediaWording.MediaNotPutBack, Named!);
                default:
                    throw new ArgumentOutOfRangeException(nameof(Case), Case, null);
            }
        }
    }

    // ---- Initializer ---------------------------------------------------------------

    private SharedMediaProblem(SharedMediaProblemCase problemCase, string? named, int count, string? programWords, Exception? cause = null)
        : base(null, cause)
    {
        Case = problemCase;
        Named = named;
        Count = count;
        ProgramWords = programWords;
    }

    // ---- Functions -----------------------------------------------------------------

    public static SharedMediaProblem NotASmallBackupName(string fileName) =>
        new(SharedMediaProblemCase.NotASmallBackupName, fileName, 0, null);

    public static SharedMediaProblem NameAlreadyTaken(string fileName) =>
        new(SharedMediaProblemCase.NameAlreadyTaken, fileName, 0, null);

    public static SharedMediaProblem MediaUnreadable(string path) =>
        new(SharedMediaProblemCase.MediaUnreadable, path, 0, null);

    /// <summary>A folder inside Media that cannot be listed (#912 night-6w): the file's reason, then the folder's own ending.</summary>
    public static SharedMediaProblem MediaFolderUnreadable(string path) =>
        new(SharedMediaProblemCase.MediaFolderUnreadable, path, 0, null);

    public static SharedMediaProblem MediaNameCannotBeKept(string path) =>
        new(SharedMediaProblemCase.MediaNameCannotBeKept, path, 0, null);

    public static SharedMediaProblem MediaChangedWhileBeingSaved(string path) =>
        new(SharedMediaProblemCase.MediaChangedWhileBeingSaved, path, 0, null);

    public static SharedMediaProblem StoreCopyDidNotMatch(string path) =>
        new(SharedMediaProblemCase.StoreCopyDidNotMatch, path, 0, null);

    public static SharedMediaProblem MediaHasTooManyEntries(int count) =>
        new(SharedMediaProblemCase.MediaHasTooManyEntries, null, count, null);

    /// <summary>A program or the system failed; <paramref name="programWords"/> is its own message, for the trail only.
    /// <paramref name="cause"/> is kept as the inner exception, so a caller can tell a file another program holds from any other failure (#958).</summary>
    public static SharedMediaProblem CouldNotSave(string programWords, Exception? cause = null) =>
        new(SharedMediaProblemCase.CouldNotSave, null, 0, programWords, cause);

    public static SharedMediaProblem BackupFolderUnreadable() =>
        new(SharedMediaProblemCase.BackupFolderUnreadable, null, 0, null);

    public static SharedMediaProblem BackupDidNotReadBack() =>
        new(SharedMediaProblemCase.BackupDidNotReadBack, null, 0, null);

    public static SharedMediaProblem RestoreFolderUnreadable() =>
        new(SharedMediaProblemCase.RestoreFolderUnreadable, null, 0, null);

    public static SharedMediaProblem CouldNotMakeAFolder(string path) =>
        new(SharedMediaProblemCase.CouldNotMakeAFolder, path, 0, null);

    public static SharedMediaProblem ListUnreadable(string fileName) =>
        new(SharedMediaProblemCase.ListUnreadable, fileName, 0, null);

    /// <summary>Undo's hold on a step's files could not be written, whatever the reason; <paramref name="programWords"/> is for the trail only.</summary>
    public static SharedMediaProblem CouldNotKeepForUndo(string programWords) =>
        new(SharedMediaProblemCase.CouldNotKeepForUndo, null, 0, programWords);

    public static SharedMediaProblem MediaNotPutBack(string fileName) =>
        new(SharedMediaProblemCase.MediaNotPutBack, fileName, 0, null);
}
