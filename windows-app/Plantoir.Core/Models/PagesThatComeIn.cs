namespace Plantoir.Core.Models;

/// <summary>
/// A page that comes into a course takes the form that course has now (#1070,
/// ruling 234.1; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.pagesThatComeIn</c>): a page copied from
/// another course, and one section restored or put back from Archived. The
/// rewrite is Course Settings' own, class pages left; nothing is said. It is
/// made on what is about to come in, never on what it comes from.
/// </summary>
internal static class PagesThatComeIn
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>A copied page's text in the form of the course it goes into.</summary>
    /// <param name="place">Where it goes, from the course's folder down.</param>
    internal static string CopiedPage(string text, string place, CourseConfiguration course) =>
        ClassFolderRule.IsClassPage(place, ClassFoldersOf(course)) ? text : course.CurriculumConnections.AppliedToATeachersPage(text);

    /// <summary>
    /// Every page of a section's unpacked copy put in the form of the course it
    /// goes into, before the restore's step begins. A page that is not UTF-8 is
    /// left as it is. True when any page was changed: the copy is then no longer
    /// what the backup or the archive holds, so Redo must be given a zip of it.
    /// </summary>
    /// <param name="sectionFolder">The section's own folder in the unpacked copy, whatever it is called there.</param>
    internal static bool PutASectionInTheFormOf(CourseConfiguration course, string sectionFolder, int section)
    {
        IReadOnlyList<string> classFolders = ClassFoldersOf(course);
        bool wasChanged = false;
        foreach (string page in PagePaths.MarkdownPages(sectionFolder, descendsIntoLinks: false,
                     folderNotOpened: (folder, systemWords) => throw new IOException(Path.GetFileName(folder) + ": " + systemWords)))
        {
            string place = Path.Combine("section" + section, Path.GetRelativePath(sectionFolder, page));
            if (ClassFolderRule.IsClassPage(place, classFolders)) continue;
            HeldFiles.FileBytes read = HeldFiles.ReadBytes(page);
            if (read.Data is not { } before) throw HeldFiles.Refusal(page, read);
            if (CurriculumConnectionChange.Rewritten(before, course.CurriculumConnections) is not { } after) continue;
            HeldFiles.WhileHeld(() => File.WriteAllBytes(page, after), page);
            wasChanged = true;
        }
        return wasChanged;
    }

    private static IReadOnlyList<string> ClassFoldersOf(CourseConfiguration course) =>
        ClassFolderRule.Names(course.ClassFolder, course.PerSectionFolders);
}
