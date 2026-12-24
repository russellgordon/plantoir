using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>How freely a row in a list editor may be removed.</summary>
public enum ProtectionKind
{
    /// <summary>It may go: − removes it at once, asking nothing. Edit > Undo brings it back.</summary>
    Ordinary,
    /// <summary>A feature would break: − and the tick are greyed, and the row's ⓘ explains.</summary>
    Blocked,
}

/// <summary>
/// What happens when a teacher presses minus on one row, or unticks one box.
///
/// <para>What the course needs is GREYED, never refused
/// (<c>specialNames.neededItemsAreGreyed</c>, #986 f), and never silently: the
/// row carries an ⓘ whose flyout says in plain words what depends on the
/// folder and names the switch to turn off first.</para>
///
/// <para>A class rather than a Swift-style enum with payloads, which C# has
/// no equivalent of. The payload is the sentence, and there is exactly one
/// per case.</para>
/// </summary>
public sealed record ItemProtection
{
    public ProtectionKind Kind { get; private init; }

    /// <summary>What the ⓘ explains. Empty unless Blocked.</summary>
    public string Reason { get; private init; } = "";

    public static readonly ItemProtection Ordinary = new() { Kind = ProtectionKind.Ordinary };

    public static ItemProtection Blocked(string reason) =>
        new() { Kind = ProtectionKind.Blocked, Reason = reason };

    public bool IsBlocked => Kind == ProtectionKind.Blocked;
}

/// <summary>Which list a row belongs to — the rules differ per list.</summary>
public enum ItemList
{
    SharedFolders,
    SharedFiles,
    PerSectionFolders,
    PerSectionFiles,
    /// <summary>The Marks checklist, where the "row" is a tick rather than a minus.</summary>
    GradedFolders,
}

/// <summary>
/// Everything the protection rules need to know, gathered once so the rules
/// themselves stay a pure function of it.
///
/// <para><paramref name="InWizard"/> chooses between two nearly identical sets
/// of sentences. They differ only in which switch they name, because the New
/// Course wizard and Course Settings call the same setting different things —
/// and a sentence naming a switch the teacher cannot see is worse than no
/// sentence.</para>
///
/// <para><paramref name="CurriculumCoverageEnabled"/> and
/// <paramref name="CurriculumPagesEnabled"/> are EFFECTIVE values, not raw
/// switch positions. In the wizard a parent switch being off leaves its
/// children disabled but still reading true, and blocking on a disabled
/// switch is a deadlock: the teacher is told to turn off a control they
/// cannot reach.</para>
/// </summary>
public sealed record ProtectionContext(
    bool InWizard,
    bool CurriculumCoverageEnabled,
    bool CurriculumPagesEnabled,
    string Jurisdiction,
    string? ResolvedCurriculumFolder,
    IReadOnlyList<string> GradedFolders,
    IReadOnlyList<string> PerSectionFolders,
    /// <summary>
    /// The class folder protected besides the literal "All Classes": the
    /// recorded <c>class_folder</c> (in the wizard, a club's own row), or null.
    /// Never the first-per-section-folder guess (#431,
    /// <see cref="ClassFolderRule.ProtectedName"/>).
    /// </summary>
    string? ResolvedClassFolder = null,
    /// <summary>
    /// The checklist's walk of the course on disk, every occurrence kept
    /// (<see cref="GradedFolderChoices.WalkedFolders"/>). Null where there is
    /// no disk — the New Course wizard — which keeps the old count-the-pool
    /// floor; with a walk, the floor asks whether the pool would SURVIVE the
    /// gesture (<c>gradedFolders.floor</c>, #348).
    /// </summary>
    IReadOnlyList<WalkedFolder>? Walk = null,
    /// <summary>The shared folder list, for "after" a removal. Needed only with <see cref="Walk"/>.</summary>
    IReadOnlyList<string>? SharedFolders = null,
    /// <summary>
    /// Whether the course has been asked about marks (<c>graded_folders</c>
    /// present). A course never asked has the pool the historical rule infers
    /// from what is offered, before AND after.
    /// </summary>
    bool PoolWasAsked = true,
    /// <summary>
    /// Every curriculum folder the course resolves to
    /// (<c>curriculumFoldersResolution</c>'s <c>resolved</c>, #345). Null keeps
    /// the single <see cref="ResolvedCurriculumFolder"/>.
    /// </summary>
    IReadOnlyList<string>? ResolvedCurriculumFolders = null,
    /// <summary>In the wizard: the folder the payload declares, whose pages are installed while the curriculum switch is on.</summary>
    string? DeclaredPayloadFolder = null,
    /// <summary>The course's own word for a class, which a blocked row's sentence uses (#1031).</summary>
    ClassNoun Noun = ClassNoun.Class);

/// <summary>
/// The context Course Settings protects its rows with, built in Core so the
/// contract's floor cases run through exactly what the page asks
/// (<c>CourseSettingsView.Protection</c> is a call to this).
/// </summary>
public static class CourseSettingsProtection
{
    public static ProtectionContext For(CourseConfiguration config, IReadOnlyList<WalkedFolder> walk,
                                        string? courseDirectory = null) => For(config, walk,
        CurriculumFolderRule.ForCourse(config, courseDirectory));

    /// <summary>
    /// The context, with the curriculum folders decided from the disk
    /// (<see cref="CurriculumFolderRule.ForCourse"/>: which shared folders hold
    /// an expectation page). Without a course folder, the by-name rule.
    /// </summary>
    public static ProtectionContext For(CourseConfiguration config, IReadOnlyList<WalkedFolder> walk,
                                        CurriculumFolderRule.Resolution curriculum) => new(
        InWizard: false,
        CurriculumCoverageEnabled: config.OverallIncludesCurriculumCoverage,
        // Course Settings has no curriculum-PAGES switch - that choice is made
        // once, in the wizard - so it can never be the reason here.
        CurriculumPagesEnabled: false,
        Jurisdiction: SpecialNames.DefaultJurisdiction,
        ResolvedCurriculumFolder: curriculum.Resolved.FirstOrDefault(),
        GradedFolders: config.MaterializedGradedFolders(
            GradedFolderChoices.For(config, GradedFolderChoices.NamesIn(walk))),
        PerSectionFolders: config.PerSectionFolders,
        // The recorded name only, never the guess (#431).
        ResolvedClassFolder: ClassFolderRule.ProtectedName(config.ClassFolder),
        Walk: walk,
        SharedFolders: config.SharedFolders,
        PoolWasAsked: config.GradedFolders is not null,
        ResolvedCurriculumFolders: curriculum.Resolved,
        Noun: config.ClassNoun);

    /// <summary>The walk Course Settings takes, with the course's own exclusions applied.</summary>
    public static List<WalkedFolder> Walk(CourseConfiguration config, string? courseDirectory) =>
        GradedFolderChoices.WalkedFolders(courseDirectory,
            config.ExcludedItems(CourseConfiguration.SharedScope),
            config.ExcludedItems(CourseConfiguration.PerSectionScope));
}

/// <summary>
/// The protection rules themselves: given a name, which list it is in, and
/// the course's state, what happens when the teacher tries to remove it.
///
/// <para>Pinned by <c>contracts/shared-rules.json</c> -> <c>specialNames</c>
/// and by <c>ItemProtectionTests</c>.</para>
/// </summary>
public static class ItemProtectionRule
{
    /// <summary>The one per-section folder that can never go.</summary>
    public const string SectionIndexFileName = "index.md";

    public static ItemProtection For(string name, ItemList list, ProtectionContext context)
    {
        if (string.IsNullOrEmpty(name)) return ItemProtection.Ordinary;

        switch (list)
        {
            case ItemList.PerSectionFiles:
                // A section with no index.md cannot be published at all. The
                // GUI half of a defect the build already knew about.
                return name.Equals(SectionIndexFileName, StringComparison.OrdinalIgnoreCase)
                    ? ItemProtection.Blocked(SpecialNames.SectionIndexFileBlocked)
                    : ItemProtection.Ordinary;

            case ItemList.PerSectionFolders:
                return PerSectionFolderProtection(name, context);

            case ItemList.SharedFolders:
                return SharedFolderProtection(name, context);

            case ItemList.GradedFolders:
                // Unticking, not removing: only the floor applies.
                return MarksFloorProtection(name, list, context) ?? ItemProtection.Ordinary;

            default:
                return ItemProtection.Ordinary;
        }
    }

    private static ItemProtection PerSectionFolderProtection(string name, ProtectionContext context)
    {
        // EXACTLY the folder called "All Classes", case-insensitively, and no
        // other. The next-class button and the schedule write pages into it,
        // so a confirmation would be asking the teacher to break both. Every
        // other per-section folder — including other names that mention
        // classes — stays as removable as it ever was.
        // The folder this course actually uses, and the literal "All Classes"
        // for every course that never recorded one. Blocking only the literal
        // was right until `class_folder` existed; now that a course can call
        // its class folder "All Days", blocking only "All Classes" would let a
        // teacher remove the very folder the next-class button and the
        // schedule write into.
        if (name.Equals(ClassFolderRule.FallbackName, StringComparison.OrdinalIgnoreCase)
            || (context.ResolvedClassFolder is { } used
                && name.Equals(used, StringComparison.OrdinalIgnoreCase)))
            return ItemProtection.Blocked(SpecialNames.ClassFolderBlockedFor(name, context.Noun));

        // Never `per_section_folders: []`: a section with no folder has
        // nowhere for its lessons to go.
        if (context.PerSectionFolders.Count <= 1)
            return ItemProtection.Blocked(ClassPageSchemes.Say(
                context.Noun, SpecialNames.LastPerSectionFolderBlocked, SpecialNames.LastPerSectionFolderBlockedForAMeeting));

        return MarksFloorProtection(name, ItemList.PerSectionFolders, context)
               ?? ItemProtection.Ordinary;
    }

    private static ItemProtection SharedFolderProtection(string name, ProtectionContext context)
    {
        // A curriculum folder not blocked as one is still asked the marks
        // floor, like any other folder (curriculumFolderProtection, 3).
        if (CurriculumFolderProtection(name, context) is { IsBlocked: true } needed) return needed;
        return MarksFloorProtection(name, ItemList.SharedFolders, context) ?? ItemProtection.Ordinary;
    }

    /// <summary>
    /// The marks floor, or null when it does not apply. While the coverage map
    /// is on, the LAST folder counting for marks cannot go: an empty pool
    /// shows every expectation as never evaluated, which looks like a bug in
    /// the map rather than a choice the teacher made.
    /// </summary>
    /// <remarks>
    /// <para>With a walk of the disk (Course Settings), the floor is "would the
    /// pool SURVIVE", not "is this the last pooled name" (#348, the mac's
    /// #152): refused when, before the gesture, some pooled name names a folder
    /// the walk found, and after it none does. Counting names cut both ways —
    /// a pooled name whose folder had been deleted refused its own removal on
    /// the strength of a folder that was not there (F4), and let the last REAL
    /// folder go while it sat in the pool beside it (F5, F6). Without a walk
    /// (the wizard, which has no disk and reconciles its pool on every
    /// removal) the old count stands.</para>
    /// </remarks>
    private static ItemProtection? MarksFloorProtection(string name, ItemList list, ProtectionContext context)
    {
        if (!context.CurriculumCoverageEnabled) return null;
        if (context.Walk is { } walk)
        {
            var (poolAfter, walkAfter) = MarksFloor.After(name, list, context, walk);
            bool countsEveryName = walk.Count == 0;
            if (!MarksFloor.AnyFound(context.GradedFolders, walk, countsEveryName)) return null;
            if (MarksFloor.AnyFound(poolAfter, walkAfter, countsEveryName)) return null;
            return ItemProtection.Blocked(context.InWizard
                ? SpecialNames.LastGradedFolderBlockedWizard
                : SpecialNames.LastGradedFolderBlocked);
        }
        if (!IsGraded(name, context)) return null;
        if (context.GradedFolders.Count > 1) return null;

        return ItemProtection.Blocked(context.InWizard
            ? SpecialNames.LastGradedFolderBlockedWizard
            : SpecialNames.LastGradedFolderBlocked);
    }

    private static bool IsGraded(string name, ProtectionContext context) =>
        context.GradedFolders.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <c>specialNames.curriculumFolderProtection</c> (#345): for a shared
    /// folder among the resolved curriculum folders — (1) the ONLY one while
    /// the map is on is blocked; (2) in the wizard, the payload's declared
    /// folder while its pages are being installed is blocked; (3) otherwise it
    /// is ordinary as a curriculum folder, and the marks floor decides. Null
    /// for a folder that is not a curriculum folder here.
    /// </summary>
    public static ItemProtection? CurriculumFolderProtection(string name, ProtectionContext context)
    {
        var resolved = context.ResolvedCurriculumFolders
                       ?? (context.ResolvedCurriculumFolder is { } one ? new[] { one } : Array.Empty<string>());
        if (!resolved.Contains(name, StringComparer.Ordinal)) return null;

        if (context.CurriculumCoverageEnabled && resolved.Count == 1)
            return ItemProtection.Blocked(context.InWizard
                ? SpecialNames.CurriculumFolderBlockedByCoverageMap
                : SpecialNames.CurriculumFolderBlockedByCoverageSetting);
        if (context.InWizard && context.CurriculumPagesEnabled
            && (context.DeclaredPayloadFolder is null
                || string.Equals(context.DeclaredPayloadFolder, name, StringComparison.OrdinalIgnoreCase)))
            return ItemProtection.Blocked(SpecialNames.CurriculumFolderBlockedByCurriculumPages(context.Jurisdiction));
        return ItemProtection.Ordinary;
    }
}
