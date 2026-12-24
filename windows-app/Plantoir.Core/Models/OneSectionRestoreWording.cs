namespace Plantoir.Core.Models;

/// <summary>
/// The sentences of a one-section restore (#911): the mac's
/// <c>OneSectionRestoreWording</c>, word for word. Every one is a template in
/// <c>contracts/course-management.json</c> → <c>backups.restoreOneSection.wording</c>,
/// and <c>OneSectionRestoreContractTests</c> fills each template from the JSON
/// and compares it with what is here, so nothing is retyped into a test.
/// Kept out of the assistant's wording, as on the mac: they are the restore
/// dialog's and the restorer's, not the assistant's.
/// </summary>
public static class OneSectionRestoreWording
{
    /// <summary><c>wording.title</c>: the title of both restore questions.</summary>
    public static string Title(string course) => $"Restore {course} from this backup?";

    /// <summary><c>wording.message</c>: the question's one sentence (R43-86); its facts are <see cref="Rows"/>.</summary>
    public static string Message(int section) =>
        $"Section {section} can go back on its own, or the whole course can.";

    /// <summary>
    /// The question's facts, in the contract's order (<c>questionRows</c>).
    /// <paramref name="madeBy"/> is the backup's own <see cref="BackupMaker.DescriptionFor"/>,
    /// <paramref name="when"/> its <see cref="BackupItem.WhenDescription"/>.
    /// </summary>
    public static IReadOnlyList<FactsQuestionRow> Rows(string course, int section, string madeBy, string when,
                                                       ClassNoun noun = ClassNoun.Class) =>
    [
        new("Backed up", when),
        new("Made", FactsQuestion.StartingWithACapital(madeBy)),
        new($"Section {section}",
            $"Its pages, settings, {ClassPageSchemes.Say(noun, "class", "meeting")} dates and record of what was published go back, and changes since then are undone, including work done in Obsidian"),
        new("Other sections", "Change only with Restore Whole Course"),
        new(RestoreWholeCourseWording.AsItIsNowLabel(course), RestoreWholeCourseWording.MovesToArchived),
        new("This backup", "Kept"),
    ];

    /// <summary>The whole question for a backup made for one section: three buttons, none the default (R43-83).</summary>
    public static FactsQuestion Question(string course, int section, string madeBy, string when,
                                         ClassNoun noun = ClassNoun.Class) => new(
        Title(course),
        Message(section),
        Rows(course, section, madeBy, when, noun),
        Action: RestoreSectionButton(section),
        Cancel: "Cancel",
        OtherAction: RestoreWholeCourseButton);

    /// <summary><c>wording.restoreSectionButton</c>; not a default (R43-83).</summary>
    public static string RestoreSectionButton(int section) => $"Restore Section {section}";

    /// <summary><c>wording.restoreWholeCourseButton</c>.</summary>
    public const string RestoreWholeCourseButton = "Restore Whole Course";

    /// <summary><c>wording.doneTitle</c>.</summary>
    public static string DoneTitle(int section, string course) => $"Section {section} of {course} is back.";

    /// <summary>
    /// The finished sentence (<c>wording.done</c>, then each of the
    /// <c>hiddenSince…</c>, <c>notPutBack…</c>, <c>notSaved…</c> and
    /// <c>websiteUnchanged</c> pieces that applies, in that order, each after
    /// a blank line: <c>wording.doneJoin</c>).
    /// </summary>
    public static string Done(int section, string when, OneSectionRestore.Outcome outcome)
    {
        string text = $"Section {section} is back to how it was on {when}. Nothing in your other sections changed.";
        if (outcome.PagesMadeSinceHidden == 1)
            text += $"\n\nOne shared page that is not in the backup is now hidden from Section {section}, because the backup has no page at that place.";
        else if (outcome.PagesMadeSinceHidden > 1)
            text += $"\n\n{outcome.PagesMadeSinceHidden} shared pages that are not in the backup are now hidden from Section {section}, because the backup has no pages at those places.";
        if (outcome.PagesNotPutBack == 1)
            text += $"\n\nOne shared page kept the setting it has now for Section {section}: the settings at the top of it are written in a way Plantoir cannot add to, so that page was left exactly as it is.";
        else if (outcome.PagesNotPutBack > 1)
            text += $"\n\n{outcome.PagesNotPutBack} shared pages kept the settings they have now for Section {section}: the settings at the top of them are written in a way Plantoir cannot add to, so those pages were left exactly as they are.";
        if (outcome.PagesNotSaved == 1)
            text += $"\n\nOne shared page could not be saved, so it was left as it is. Its setting for Section {section} may not be what the backup had.";
        else if (outcome.PagesNotSaved > 1)
            text += $"\n\n{outcome.PagesNotSaved} shared pages could not be saved, so they were left as they are. Their settings for Section {section} may not be what the backup had.";
        if (outcome.WebsiteRecordDiffers)
            text += $"\n\nSection {section} still goes to the website address it has now. A restore does not change where students read it.";
        if (LeftOutKept(outcome.LeftOutFoldersKept ?? [], outcome.LeftOutFoldersKeptAt) is { } kept)
            text += "\n\n" + kept;
        return text;
    }

    /// <summary><c>wording.leftOutKeptOne</c>: <paramref name="name"/> the kept folder's path inside the section, parts joined by <c>/</c>; <paramref name="kept"/> the kept folder's own name.</summary>
    public static string LeftOutKeptOne(string name, string kept) =>
        $"Backups leave out the folder \u201c{name}\u201d, so it was not put back. It is kept in \u201c{kept}\u201d beside your backups.";

    /// <summary><c>wording.leftOutKeptMany</c>.</summary>
    public static string LeftOutKeptMany(int count, string kept) =>
        $"Backups leave out {count} folders in this section, so they were not put back. They are kept in \u201c{kept}\u201d beside your backups.";

    /// <summary>
    /// Russell's sentence for the folders backups leave out that a
    /// one-section restore kept beside the backups (#909, ruled 2026-11-26;
    /// the mac's <c>leftOutKept</c>): <paramref name="inside"/> each kept
    /// folder's path inside the section, <paramref name="keptAt"/> the kept
    /// folder's path inside the working folder, of which only its own name
    /// is said (<c>wording.doneJoin</c>). Null when none was kept.
    /// </summary>
    public static string? LeftOutKept(IReadOnlyList<string> inside, string? keptAt)
    {
        if (keptAt is null || inside.Count == 0) return null;
        string[] parts = keptAt.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        string keptName = parts[parts.Length - 1];
        if (inside.Count == 1) return LeftOutKeptOne(inside[0], keptName);
        return LeftOutKeptMany(inside.Count, keptName);
    }

    /// <summary><c>wording.fromArchivedTitle</c>: the alert after a section came back from Archived over one that held a folder Archived leaves out (#1162, ruling 217 number 2).</summary>
    public static string FromArchivedTitle(int section, string course) => $"Section {section} of {course} is back.";

    /// <summary>
    /// That alert's message, <c>fromArchivedLeftOutKeptOne</c> or
    /// <c>fromArchivedLeftOutKeptMany</c>, its values as <see cref="LeftOutKept"/>'s,
    /// whose words are a restore from a backup's. Null when none was kept:
    /// nothing is shown then.
    /// </summary>
    public static string? FromArchivedLeftOutKept(int section, IReadOnlyList<string> inside, string? keptAt)
    {
        if (keptAt is null || inside.Count == 0) return null;
        string[] parts = keptAt.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        string keptName = parts[parts.Length - 1];
        if (inside.Count == 1)
            return $"The folder \u201c{inside[0]}\u201d that was in Section {section} is kept in \u201c{keptName}\u201d beside your backups. Copies in Archived leave it out.";
        return $"{inside.Count} folders that were in Section {section} are kept in \u201c{keptName}\u201d beside your backups. Copies in Archived leave them out.";
    }

    /// <summary><c>wording.notMadeForThisSection</c>: only a caller that skips the dialog's offer meets it.</summary>
    public static string NotMadeForThisSection(int section) =>
        $"This backup was not made for Section {section}. Restore Whole Course puts every section back together instead.";

    /// <summary><c>wording.foldersChanged</c>.</summary>
    public static string FoldersChanged(int section, string course) =>
        $"Section {section} cannot be put back on its own, because a folder this backup's course had has been renamed or removed in {course} since. Restore Whole Course puts every section back together instead.";

    /// <summary><c>wording.namingChanged</c>.</summary>
    public static string NamingChanged(int section, string course, ClassNoun noun = ClassNoun.Class) =>
        $"Section {section} cannot be put back on its own, because the {ClassPageSchemes.Say(noun, "class", "meeting")} pages of {course} are named differently now than they were in this backup. Restore Whole Course puts every section back together instead.";

    /// <summary><c>wording.busy</c>: the Section menu or the assistant is changing this section.</summary>
    public static string Busy(int section, string course) =>
        $"Section {section} of {course} is being changed right now. Wait for that to finish, then restore.";

    /// <summary><c>wording.sectionNotInCourse</c>.</summary>
    public static string SectionNotInCourse(int section, string course) =>
        $"{course} has no Section {section} now, so there is nowhere to put it back. Restore Whole Course puts every section back together instead.";

    /// <summary><c>wording.renameUnfinished</c>.</summary>
    public static string RenameUnfinished(int section, string course) =>
        $"Section {section} cannot be put back on its own while a rename in {course} has not finished. Finish it in Course Settings, or Restore Whole Course instead.";

    /// <summary><c>wording.leftAsItWas</c>: the swap failed and every file was put back where it was.</summary>
    public static string LeftAsItWas(int section, string reason) =>
        $"Section {section} was left as it was, because the restore could not finish: {reason}";

    /// <summary><c>wording.stoppedPartWay</c>: <paramref name="keptAt"/> is a path inside the working folder, quoted because the folder's name has spaces.</summary>
    public static string StoppedPartWay(int section, string keptAt) =>
        $"The restore of Section {section} stopped part way, so Section {section} may now hold some files from the backup " +
        $"and some as they were. Nothing was deleted: the files that were set aside are in the folder \"{keptAt}\" inside your working folder.";

    /// <summary><c>wording.stoppedPartWayNothingToOpen</c>: every page went back, and only Plantoir's own records are left set aside.</summary>
    public static string StoppedPartWayNothingToOpen(int section) =>
        $"The restore of Section {section} stopped part way, so Section {section} may now hold some files from the backup " +
        "and some as they were. Nothing was deleted, and none of your pages are left set aside.";

    /// <summary><c>wording.stoppedPartWayArchived</c>: added after a stopped sentence on the menu's route, which archives the whole course first.</summary>
    public const string StoppedPartWayArchived =
        "The course as it was before you pressed Restore is in Archived, at the bottom of the sidebar.";
}
