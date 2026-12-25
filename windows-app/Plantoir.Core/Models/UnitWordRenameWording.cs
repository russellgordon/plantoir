using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// What the Rename… sheet for a course's word for a unit says — every
/// sentence from <c>shared-rules.json → specialNames.renameUnitWord</c>, word
/// for word (the mac's <c>UnitWordRenameWording</c>). Pinned by
/// <c>UnitWordRenameContractTests</c>.
/// </summary>
public static class UnitWordRenameWording
{
    public const string FieldLabel = "What do you call a unit?";
    public const string RenameButton = "Rename…";
    public static string SheetTitle(string word) => $"Rename “{word}”";
    public static string RowCaption(string word) => $"Class pages are named “{word} 1, Day 1”.";

    /// <summary>The row's caption in a NUMBERED course (#274): the one-number shape, never "Day".</summary>
    public static string RowCaptionNumbered(string word, ClassNoun noun = ClassNoun.Class) =>
        $"{ClassPageSchemes.Say(noun, "Class", "Meeting")} pages are named “{word} 1”, “{word} 2” and so on.";

    /// <summary>
    /// Under the DISABLED Rename… in a numbered course (#274): a club's word,
    /// folder, heading and noun are one choice made in the wizard.
    /// </summary>
    public const string RenameLockedNumbered =
        "This course numbers its pages one after another, so its word was chosen when the course was made and cannot be renamed here.";

    public const string LookingOver = "Looking over the course’s pages…";

    // ---- Refusals

    public const string ProblemEmpty = "Type the word this course uses for a unit.";
    public const string ProblemUnchanged = "That is already this course’s word.";

    public static string ProblemMustFinishFirst(string target) =>
        $"Plantoir is part way through renaming to “{target}”. Finish that first — press Rename with “{target}” — and then rename again.";

    public static string ProblemPageInTheWay(string code, int section, string name) =>
        $"{code} Section {section} already has a page called “{name}”, so the pages cannot be renamed. Move or rename that page first.";

    public static string ProblemPageUnreadable(string code, int section, string name) =>
        $"“{name}” in {code} Section {section} could not be read, so nothing was renamed. Wait for the working folder to finish syncing, then try again.";

    public const string ProblemRecordNotWritten =
        "Nothing was renamed, because the working folder could not be written to. Check that it is available, then try again.";

    // ---- Two refusals with a message of their own (rulings 224.3 and 224.G5)

    /// <summary><c>problems.aFullDisk.title.windows</c>.</summary>
    public const string DiskIsFullTitle = "Nothing was renamed, because your PC’s disk is full.";

    /// <summary><c>problems.aFullDisk.sentence</c>.</summary>
    public const string DiskIsFullSentence = "Make some room, then choose Try Again.";

    /// <summary><c>problems.aPageInUse.title</c>; <paramref name="page"/> has no <c>.md</c>.</summary>
    public static string PageInUseTitle(string page) => $"Nothing was renamed, because “{page}” is in use.";

    public static FactsQuestion DiskIsFull => new(DiskIsFullTitle, DiskIsFullSentence, [], BackupStopped.TryAgainButton, BackupStopped.CancelButton);

    /// <param name="program">The one program using the page; null when Windows does not name one, and then there is no row.</param>
    public static FactsQuestion PageInUse(string page, string? program) =>
        new(PageInUseTitle(page), BackupStopped.CloseThatFile,
            program is null ? [] : [new FactsQuestionRow(BackupStopped.InUseBy, program)],
            BackupStopped.TryAgainButton, BackupStopped.CancelButton);

    public static string ProblemBusy(string code) =>
        $"{code} is previewing or deploying right now. Stop that first, then rename.";

    // ---- What would be renamed, as rows, before Rename is pressed (ruling 225.1)

    public const string ClassPagesLabel = "Class pages";
    public const string NewNamesLabel = "New names";
    public const string NewClassPagesLabel = "New class pages";
    public const string LinksLabel = "Links";
    public const string NotChangedLabel = "Not changed";

    /// <summary>The value of the class pages' row, or the links', when there are none.</summary>
    public const string None = "None";

    /// <summary>
    /// What a teacher would otherwise report as a defect: a page called
    /// "Unit 2 Test", or a sentence saying "by the end of Unit 3", keeps its word.
    /// </summary>
    public const string NotChanged = "Other pages and sentences that mention a unit";

    /// <summary>
    /// The rows that follow the word in the box. Only a value changes as the
    /// teacher types: which rows there are is decided by the pages found. An
    /// empty box reads as the course's present word; with no page to rename
    /// only the course's settings change, so nothing is said of links.
    /// </summary>
    public static IReadOnlyList<FactsQuestionRow> Rows(UnitWordSurvey survey, string currentWord, string typed)
    {
        string newWord = typed.Trim();
        if (newWord.Length == 0) newWord = currentWord;
        var notChanged = new FactsQuestionRow(NotChangedLabel, NotChanged);
        if (survey.Pages == 0)
            return
            [
                new FactsQuestionRow(ClassPagesLabel, None),
                new FactsQuestionRow(NewClassPagesLabel, $"“{newWord} 1, Day 1” and so on"),
                notChanged,
            ];
        return
        [
            new FactsQuestionRow(ClassPagesLabel, $"{survey.Pages}, in {SectionsPhrase(survey.Sections)}"),
            new FactsQuestionRow(NewNamesLabel, $"“{currentWord} 1, Day 1” becomes “{newWord} 1, Day 1”"),
            new FactsQuestionRow(LinksLabel, LinksToChange(survey.Links)),
            notChanged,
        ];
    }

    /// <summary>The value of the links' row.</summary>
    public static string LinksToChange(int count) => count == 0 ? None : $"{count}, changed to match";

    /// <summary>“Section 1”, “Sections 1 and 3”, “Sections 1, 2 and 4”.</summary>
    public static string SectionsPhrase(IReadOnlyList<int> sections) => sections.Count switch
    {
        0 => "no section",
        1 => $"Section {sections[0]}",
        _ => $"Sections {string.Join(", ", sections.Take(sections.Count - 1))} and {sections[^1]}",
    };

    // ---- Done

    public static string Done(string oldWord, string newWord, UnitWordRenameOutcome outcome)
    {
        var parts = new List<string> { $"“{oldWord}” is now “{newWord}”." };
        parts.Add(outcome.PagesRenamed switch
        {
            0 => "No class page needed renaming, so only this course’s settings changed.",
            1 => "One class page was renamed.",
            _ => $"{outcome.PagesRenamed} class pages were renamed.",
        });
        if (outcome.PagesRenamed > 0 || outcome.LinksRewritten > 0 || outcome.PagesNotWritten > 0)
        {
            parts.Add(outcome.LinksRewritten switch
            {
                0 => "No links needed updating.",
                1 => "One link was updated to match.",
                _ => $"{outcome.LinksRewritten} links were updated to match.",
            });
            if (outcome.PagesNotWritten == 1) parts.Add("One page could not be written, so its links still use the old names.");
            else if (outcome.PagesNotWritten > 1) parts.Add($"{outcome.PagesNotWritten} pages could not be written, so their links still use the old names.");
            parts.Add(DonePublish);
        }
        parts.Add(DoneBackup);
        return string.Join(" ", parts);
    }

    public const string DonePublish = "Deploy each section for its website to use the new names.";
    public const string DoneBackup = "A backup of the whole course was saved first, and is listed under Backups.";

    public static string InterruptedRename(string oldWord, string newWord) =>
        $"Plantoir started renaming “{oldWord}” to “{newWord}” and did not finish — some class pages have the new word, and this course’s settings still use the old one. Press Rename to finish.";

    public static string HalfDone(int renamed, int total, string name, string reason) =>
        $"Plantoir renamed {renamed} of {total} class pages and then could not rename “{name}”: {reason}. Press Rename to finish the rest.";

    public static string SettingsNotWritten(string newWord, string reason) =>
        $"Every class page now says “{newWord}”, but Plantoir could not write the change to this course’s settings: {reason}. Press Rename to finish.";
}
