using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// What a teacher reads when the copy of a course an action saves first could
/// not be saved, so the action changed nothing (#1043, Russell's rulings 103,
/// 104 and 154): the title, one row for the file and the program holding it
/// when they can be said, and one sentence. In the contract as
/// <c>course-management.json</c> → <c>backups.stoppedByTheBackup</c>. Never a
/// path and never the system's own message.
/// </summary>
/// <param name="Title">What could not be done, and what was therefore left alone.</param>
/// <param name="Sentence">What to do.</param>
/// <param name="Rows">The file and the program; none when neither can be said.</param>
public sealed record BackupStopped(string Title, string Sentence, IReadOnlyList<FactsQuestionRow> Rows)
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>What the action did not do, which ends the title (<c>wording.notDone</c>).</summary>
    public enum NotDone { NothingChanged, NoDatesChanged, PageNotChanged, NothingMoved, NoPagesCreated, NothingCopied, NothingRenamed }

    // ---- The contract's words --------------------------------------------------------

    public const string TitleTemplate = "{CODE} could not be backed up, so {NOT_DONE}.";
    public const string InUse = "In use";
    public const string InUseBy = "In use by";
    public const string FileByProgram = "{NAME}, by {PROGRAM}";
    public const string CloseThatFile = "Close that file, or wait a moment if OneDrive is copying it, then try again.";
    public const string WaitAMoment = "Wait a moment, then try again.";
    public const string AnyOther = "Make sure your working folder is available and has free space, then try again.";
    public const string TryAgainButton = "Try Again";
    public const string CancelButton = "Cancel";

    /// <summary>The end of the title.</summary>
    public static string Ending(NotDone notDone) => notDone switch
    {
        NotDone.NothingChanged => "nothing was changed",
        NotDone.NoDatesChanged => "no dates were changed",
        NotDone.PageNotChanged => "the page was not changed",
        NotDone.NothingMoved => "nothing was moved",
        NotDone.NoPagesCreated => "no pages were created",
        NotDone.NothingCopied => "nothing was copied",
        NotDone.NothingRenamed => "nothing was renamed",
        _ => throw new ArgumentOutOfRangeException(nameof(notDone), notDone, null),
    };

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The same words for an assistant, which has no sheet: a paragraph each.</summary>
    public string AsText
    {
        get
        {
            var paragraphs = new List<string> { Title };
            foreach (FactsQuestionRow row in Rows) paragraphs.Add($"{row.DrawnLabel} {row.Value}.");
            paragraphs.Add(Sentence);
            return string.Join("\n\n", paragraphs);
        }
    }

    /// <summary>The same as the standard sheet.</summary>
    public FactsQuestion AsQuestion => new(Title, Sentence, Rows, TryAgainButton, CancelButton);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>What to say for <paramref name="error"/>, which stopped the copy of <paramref name="course"/>.</summary>
    /// <param name="programs">Who holds a file; Windows' own answer when null.</param>
    internal static BackupStopped For(Course course, NotDone notDone, Exception error, IProgramUsingAFile? programs = null)
    {
        string title = TitleTemplate.Replace("{CODE}", course.Code, StringComparison.Ordinal)
                                    .Replace("{NOT_DONE}", Ending(notDone), StringComparison.Ordinal);
        if (TheHeldFile(course, error, programs ?? ProgramUsingAFileByRestartManager.ForTheApp) is { } held)
        {
            bool canBeSeen = CanBeSeen(course.DirectoryPath, held.Path);
            return new BackupStopped(title, canBeSeen ? CloseThatFile : WaitAMoment,
                                     RowsFor(canBeSeen ? Path.GetFileName(held.Path) : null, held.Program));
        }
        // A picture that cannot be read, or a count, has an approved sentence of its own.
        string sentence = CourseArchiver.IsAPlainBackUpFailure(error) ? AnyOther : error.Message;
        return new BackupStopped(title, sentence, []);
    }

    /// <summary>One row for what can be said, or none.</summary>
    /// <param name="fileName">The file's own name; null for one the teacher cannot see.</param>
    /// <param name="program">The one program holding it; null when Windows does not name one.</param>
    internal static IReadOnlyList<FactsQuestionRow> RowsFor(string? fileName, string? program)
    {
        if (fileName is null) return program is null ? [] : [new FactsQuestionRow(InUseBy, program)];
        string value = program is null
            ? fileName
            : FileByProgram.Replace("{PROGRAM}", program, StringComparison.Ordinal).Replace("{NAME}", fileName, StringComparison.Ordinal);
        return [new FactsQuestionRow(InUse, value)];
    }

    /// <summary>
    /// The file another program held, and that program when Windows names one;
    /// null when the copy failed for another reason. The zip says which file
    /// it was; a picture, read before the zip is made, is asked about here.
    /// </summary>
    private static (string Path, string? Program)? TheHeldFile(Course course, Exception error, IProgramUsingAFile programs)
    {
        if (FileThatWasHeld(error) is { } file) return (file, programs.WhoHolds(file).Name);
        if (error is not SharedMediaProblem { Case: SharedMediaProblemCase.MediaUnreadable, Named: { } insideMedia }) return null;
        string picture = Path.Combine(course.DirectoryPath, SharedMediaList.MediaFolderName,
                                      insideMedia.Replace('/', Path.DirectorySeparatorChar));
        FileHolders holders = programs.WhoHolds(picture);
        return holders.AnotherHolderFound || HeldFiles.IsHeld(picture) ? (picture, holders.Name) : null;
    }

    /// <summary>The file the zip was reading when another program's hold stopped it, whole; null for any other failure.</summary>
    internal static string? FileThatWasHeld(Exception error) =>
        (error as FileHeldOpenException ?? error.InnerException as FileHeldOpenException)?.FilePath;

    /// <summary>Whether a teacher can see a file of the course: nothing in its path inside the course begins with a dot, and it is not marked hidden.</summary>
    internal static bool CanBeSeen(string courseFolder, string path)
    {
        foreach (string part in Path.GetRelativePath(courseFolder, path).Split('/', '\\'))
        {
            if (part.StartsWith('.')) return false;
        }
        try { return (File.GetAttributes(path) & FileAttributes.Hidden) == 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }   // its name is all there is to go by
    }

    // ---- From the menu's server to the window ------------------------------------------

    /// <summary>As it travels in <c>_meta</c> (<see cref="AssistToolAnswer.BackupStoppedKey"/>).</summary>
    public JsonObject ToJson()
    {
        var rows = new JsonArray();
        foreach (FactsQuestionRow row in Rows) rows.Add(new JsonObject { ["label"] = row.Label, ["value"] = row.Value });
        return new JsonObject { ["title"] = Title, ["sentence"] = Sentence, ["rows"] = rows };
    }

    /// <summary>Back out of a <c>_meta</c> value; null when missing or not this shape, and the text is then shown.</summary>
    public static BackupStopped? FromJson(JsonNode? node)
    {
        if (node is not JsonObject sent || TextOf(sent["title"]) is not { } title || TextOf(sent["sentence"]) is not { } sentence
            || sent["rows"] is not JsonArray list) return null;
        var rows = new List<FactsQuestionRow>();
        foreach (JsonNode? item in list)
        {
            if (item is not JsonObject row || TextOf(row["label"]) is not { } label || TextOf(row["value"]) is not { } value) return null;
            rows.Add(new FactsQuestionRow(label, value));
        }
        return new BackupStopped(title, sentence, rows);
    }

    private static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
