using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// One row of the "Folders Plantoir uses" sheet.
/// </summary>
/// <param name="Name">What the folder or file is called in THIS course.</param>
/// <param name="What">What it is for, in four or five words.</param>
/// <param name="Why">What happens if it is renamed, moved or written over.</param>
public readonly record struct SpecialFolderEntry(string Name, string What, string Why);

/// <summary>
/// What Plantoir does with particular folders in THIS course — the answer to
/// "What else does Plantoir use my folders for?" in Course Settings.
///
/// <para><b>It names the folders this course actually has, never the rule that
/// finds them.</b> Saying "any folder whose name mentions the curriculum"
/// invites a teacher to get creative with it, and turns an implementation
/// detail into a promise the product then has to keep. Saying "your
/// expectations live in Ontario Curriculum" tells them the thing they can act
/// on. It is also why the sheet is per-COURSE rather than one static help
/// page: the answers genuinely differ. One course grades "Tasks", another
/// "Tests" and "Thinking Tasks"; one calls its class folder "All Classes",
/// another "Lessons".</para>
///
/// <para>The rules and the sentences are
/// <c>contracts/shared-rules.json</c> → <c>specialFoldersHelp</c>, run by
/// <c>SpecialFoldersHelpContractTests</c>. This type is deliberately pure and
/// lives in Core rather than beside the dialog: the wording is the part that
/// must match the mac, and a rule buried in a XAML code-behind cannot be
/// tested against the contract.</para>
///
/// <para><b>Every name comes from the course's own resolved rules</b>
/// (<see cref="ClassFolderRule"/>, <see cref="CourseConfiguration.ResolvedCurriculumFolder"/>,
/// <see cref="CourseConfiguration.MaterializedGradedFolders"/>) rather than
/// from the raw configuration keys. That matters most for the curriculum
/// folder: a course whose <c>curriculum_folder</c> key was never written still
/// HAS a curriculum folder as far as the build is concerned, and telling that
/// teacher to go and create one they already have is the one failure a sheet
/// about folder names cannot afford.</para>
/// </summary>
public static class SpecialFoldersHelp
{
    /// <summary>The button in Course Settings that opens the sheet. Here
    /// rather than in the view because it is a sentence a teacher reads, and
    /// the mac says the same words — see the contract.</summary>
    public const string OpenedBy = "What else does Plantoir use my folders for?";

    /// <summary>The button that closes it. The MECHANISM differs (a sheet on
    /// the mac, a dialog here); the label does not.</summary>
    public const string DismissedBy = "Done";

    /// <summary>The sheet's title. Shared wording — see the contract.</summary>
    public const string Title = "Folders Plantoir uses";

    /// <summary>The sentence under the title.</summary>
    public const string Intro =
        "Renaming or deleting one of these changes what appears on your site. "
        + "Everything else in your course is yours to arrange however you like.";

    /// <summary>What the curriculum row says when the course has no curriculum
    /// folder at all — the single row allowed to describe rather than name,
    /// and only in that case.</summary>
    public const string NoCurriculumFolderYet = "Your curriculum folder";

    /// <summary>What a list of names reads as when there are none.</summary>
    public const string NoneChosen = "None chosen";

    /// <summary>
    /// One row per thing a teacher can break by renaming it in Obsidian, in
    /// the order the contract fixes. No row is ever omitted: the curriculum
    /// row falls back to <see cref="NoCurriculumFolderYet"/> rather than
    /// disappearing, because a course with no curriculum folder is exactly
    /// the course whose coverage map is missing.
    /// </summary>
    /// <summary>The coverage row's name while the course has no map yet.</summary>
    public const string CoveragePlaceholder = "Curriculum Coverage";

    /// <summary>The coverage row's explanation when the course has more than one map (#345).</summary>
    public const string CoverageWhyForSeveral =
        "Do not write your own pages with these names — they are replaced each time, so anything you put there would be lost.";

    /// <param name="curriculum">
    /// The course's curriculum folders, decided from the disk
    /// (<see cref="CurriculumFolderRule.ForCourse"/>, #345): the curriculum row
    /// lists every resolved folder and the coverage row every map's title.
    /// Null reads the folders by name alone — no folder is known to hold a page.
    /// </param>
    public static IReadOnlyList<SpecialFolderEntry> Entries(CourseConfiguration config,
                                                            CurriculumFolderRule.Resolution? curriculum = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        curriculum ??= CurriculumFolderRule.Resolve(config.CurriculumFolders, config.SharedFolders, null);

        var rows = new List<SpecialFolderEntry>
        {
            new(Listed(ClassFolderRule.Names(config.ClassFolder, config.PerSectionFolders)),
                "Your lessons",
                ClassPageSchemes.Say(config.ClassNoun, "Each day's class page lives here. Plantoir puts new classes in this ",
                                     "Each day's meeting page lives here. Plantoir puts new meetings in this ")
                + "folder, keeps them in date order, and uses them to work out which "
                + "pages your course actually teaches."),

            new(curriculum.Resolved.Count > 0
                    ? Listed(curriculum.Resolved)
                    : NoCurriculumFolderYet,
                "Your curriculum expectations",
                "One page per expectation. The curriculum map is built from these — "
                + "without them there is nothing to measure your lessons against, and "
                + "the map is left out."),

            // Deliberately the TOP-LEVEL lists, not the walked pool the Marks
            // checklist offers: this sheet is handed a configuration and has no
            // course folder to walk, and the mac's own row
            // (`SpecialFoldersHelpView.gradedFolderNames`) reads the same two
            // lists. So a course that has never been asked can see fewer names
            // here than it sees ticked one section above — true on both
            // platforms, and gone the moment the teacher saves. Widening it is
            // a shared decision, written up in documentation/09-mac-app.md rather than
            // taken on one platform.
            new(Listed(config.MaterializedGradedFolders(
                    config.SharedFolders.Concat(config.PerSectionFolders))),
                "Work that counts for marks",
                "The curriculum map shows an expectation as evaluated when a page in "
                + "one of these addresses it. You choose these above."),

            new("Media",
                "Images and files you add to pages",
                "Plantoir looks after this one itself and keeps it out of your sidebar. "
                + "If it goes missing, pictures stop appearing on your site."),

            new("index.md",
                "The page a folder opens on",
                "Every section has one, and so does each folder. It is the way in, "
                + "not a lesson."),

            new("Key Links.md",
                "The shortcuts in your sidebar",
                "Plantoir adds the curriculum map to this list when it builds your "
                + "site. Your own copy is left exactly as you wrote it."),

            new(curriculum.Titles.Count > 0 ? Listed(curriculum.Titles) : CoveragePlaceholder,
                "Written for you, every time you build",
                curriculum.Titles.Count > 1
                    ? CoverageWhyForSeveral
                    : "Do not write your own page with this name — it is replaced each time, "
                      + "so anything you put there would be lost."),
        };

        return rows;
    }

    /// <summary>
    /// Several folder names, said the way a person would say them: "A",
    /// "A and B", "A, B and C". A bracketed comma-separated list is a data
    /// structure showing through, and these are read aloud in a teacher's
    /// head.
    /// </summary>
    public static string Listed(IEnumerable<string>? names)
    {
        // IsNullOrEmpty, not IsNullOrWhiteSpace, to match the mac exactly. The
        // stricter test is tempting and would differ only on a folder named
        // entirely of spaces, which Windows will not create — so it would buy
        // nothing and leave the two apps disagreeing on an input no contract
        // case can justify pinning.
        var kept = (names ?? Enumerable.Empty<string>())
            .Where(name => !string.IsNullOrEmpty(name))
            .ToList();

        if (kept.Count == 0) return NoneChosen;
        if (kept.Count == 1) return kept[0];
        return string.Join(", ", kept.Take(kept.Count - 1)) + " and " + kept[^1];
    }
}
