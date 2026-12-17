using System;

namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher is told about the folders and files a course is built from:
/// which ones a feature depends on and so cannot simply be removed, what
/// adding or removing one actually does, and how the lists in Course Settings
/// relate to what they do in Obsidian.
///
/// <para><b>Every sentence here is pinned to
/// <c>contracts/shared-rules.json</c> -> <c>specialNames</c> by
/// <c>SpecialNamesContractTests</c>.</b> They are written out in C# rather
/// than read from the contract at runtime for the same reason
/// <c>AssistWording</c> is: the contract is generated FROM the macOS app, so a
/// changed sentence must fail a Windows build rather than change a teacher's
/// screen on a machine the tests never ran on.</para>
///
/// <para><b>Each blocked sentence NAMES the switch to turn off first.</b> That
/// is the whole design: removal is never silently greyed out, and clicking
/// minus never auto-flips a related switch behind a dialog. The teacher is
/// told in plain words what depends on the folder and which control to change,
/// and then they decide. It also means these sentences and the app's actual
/// switch labels have to agree — see the note on
/// <see cref="CurriculumFolderBlockedByCoverageSetting"/>.</para>
/// </summary>
public static class SpecialNames
{
    // ---- Blocked: the curriculum folder ---------------------------------

    /// <summary>
    /// Course Settings, while the coverage map is on.
    ///
    /// <para><b>This sentence renamed a Windows switch.</b> It named "Publish
    /// the curriculum coverage map" while the Course Settings toggle here was
    /// called "Include Curriculum Coverage map", so the ⓘ would have sent a
    /// teacher looking for a control that did not exist under that name. The
    /// LABEL was changed to match the contract rather than the sentence
    /// changed to match the label: the contract is generated from the macOS
    /// app, so the mac's wording is the product's wording, and a Windows-only
    /// paraphrase is drift rather than a decision. Since v1.4.4 (#443, #441)
    /// the sentence and the switch both say "Include the curriculum coverage
    /// map", the wizard's words: the map is included in the website, and
    /// "publish" is kept for marking a page.</para>
    /// </summary>
    public const string CurriculumFolderBlockedByCoverageSetting =
        "The curriculum coverage map needs this folder to show your expectations. To remove it, turn off “Include the curriculum coverage map” in Settings first.";

    /// <summary>
    /// New Course wizard, while curriculum PAGES are on. The jurisdiction is
    /// the province the course's code belongs to, so the sentence names the
    /// switch a BC teacher can actually see.
    /// </summary>
    public static string CurriculumFolderBlockedByCurriculumPages(string jurisdiction) =>
        $"This folder holds your curriculum expectations. To remove it, turn off “Include {jurisdiction} curriculum pages” first.";

    /// <summary>New Course wizard, while the coverage MAP is on.</summary>
    public const string CurriculumFolderBlockedByCoverageMap =
        "This folder holds your curriculum expectations for the coverage map. To remove it, turn off “Include the curriculum coverage map” first.";

    // ---- Blocked: the marks floor ---------------------------------------

    /// <summary>
    /// Course Settings: the last folder that counts for marks, while the
    /// coverage map is on. The LONGEST sentence in this file, and the one to
    /// size a flyout against.
    /// </summary>
    public const string LastGradedFolderBlocked =
        "At least one folder must count for marks while the curriculum coverage map is enabled. To remove or uncheck this folder, choose another graded folder under Marks first, or turn off “Include the curriculum coverage map”.";

    /// <summary>The same floor in the wizard, naming the wizard's own switch.</summary>
    public const string LastGradedFolderBlockedWizard =
        "At least one folder must count for marks while the curriculum coverage map is enabled. To remove or uncheck this folder, choose another graded folder under Marks first, or turn off “Include the curriculum coverage map”.";

    // ---- Blocked: the per-section floor ---------------------------------

    /// <summary>
    /// The folder named "All Classes" is never removable — Russell's decision
    /// on 2026-08-24, replacing a rule that made class folders merely
    /// consequential when alternatives existed. The next-class button and the
    /// schedule write pages into that folder, so a confirmation would be
    /// asking the teacher to break both. EXACTLY that name, compared
    /// case-insensitively: every other per-section folder, including other
    /// names that mention classes, is as removable as before.
    /// </summary>
    public const string ClassFolderBlocked =
        "“All Classes” holds your class pages and lessons — the pages the next-class button and the schedule write to. It cannot be removed; other per-section folders can.";

    public const string LastPerSectionFolderBlocked =
        "Each section needs at least one folder for its class pages and lessons. Add another per-section folder first before removing this one.";

    public const string SectionIndexFileBlocked =
        "Every section needs an index.md page for its home page. Without it, the section cannot be deployed.";

    // ---- Consequential: ask first, then do it ---------------------------

    public static string RemoveGradedFolderTitle(string name) => $"Remove “{name}”?";

    public const string RemoveGradedFolderMessage =
        "This folder holds work that counts for marks. Removing it will take it out of your course’s marks pool.";

    public static string RemoveCurriculumFolderTitle(string name) => $"Remove “{name}”?";

    public const string RemoveCurriculumFolderMessage =
        "This folder holds your curriculum expectations. Removing it means expectations will not be available if you later enable curriculum coverage.";

    /// <summary>
    /// Asked, not refused, when the coverage map is on and the course has
    /// ANOTHER curriculum folder with a map (#345, the mac's #128). It does not
    /// promise that another map stays: on the default LCS course (College Board
    /// empty) that sentence was false in both directions.
    /// </summary>
    public static string RemoveCurriculumFolderWithItsMapTitle(string name) => $"Remove “{name}”?";

    public const string RemoveCurriculumFolderWithItsMapMessage =
        "This folder holds curriculum expectations with a coverage map of their own. Removing it takes that map off your website.";

    // ---- The switch labels these sentences name -------------------------

    /// <summary>
    /// The Course Settings coverage switch's label, kept here BESIDE the
    /// sentence that names it so the two cannot drift apart unnoticed. A test
    /// asserts the sentence contains this string.
    /// </summary>
    public const string CoverageSwitchLabelInSettings = "Include the curriculum coverage map";

    /// <summary>The wizard's coverage switch label, same reasoning.</summary>
    public const string CoverageSwitchLabelInWizard = "Include the curriculum coverage map";

    /// <summary>The wizard's curriculum-pages switch label, for one jurisdiction.</summary>
    public static string CurriculumPagesSwitchLabel(string jurisdiction) =>
        $"Include {jurisdiction} curriculum pages";

    /// <summary>
    /// The jurisdiction named in the wizard's curriculum switch, when nothing
    /// better is known. Ontario is the default because that is the catalog
    /// every unrecognised code falls back to.
    /// </summary>
    public const string DefaultJurisdiction = "Ontario";

    // ---- Renaming a folder ------------------------------------------
    // Every sentence below is the contract's own, taken from it rather than
    // retyped, and pinned by SpecialFolderRenamerTests. The refusals are all
    // checked before anything on disk is touched.

    public const string RenameProblemEmpty =
        "Type the folder’s new name.";

    public const string RenameProblemUnchanged =
        "That is already this folder’s name.";

    /// <summary>Windows adds the backslash to the two the contract names, because on this platform it is a separator too.</summary>
    public const string RenameProblemHasSeparator =
        "A folder’s name cannot contain “/” or “:”.";

    public const string RenameProblemIsHidden =
        "A name starting with a dot makes the folder hidden, and Plantoir would stop finding it.";

    public const string RenameProblemIsMedia =
        "Plantoir looks after the Media folder itself, so nothing else can be called Media.";

    /// <summary>Carries {name}.</summary>
    public const string RenameProblemAlreadyUsed =
        "This course already has a folder called “{name}”.";

    /// <summary>Carries {name}.</summary>
    public const string RenameProblemLooksLikeASection =
        "“{name}” is what Plantoir calls a section’s own folder, so it cannot be used here.";

    /// <summary>Carries {name}.</summary>
    public const string RenameProblemDestinationExists =
        "There is already something called “{name}” beside it. Move or rename that first.";

    /// <summary>
    /// A name Windows itself will not accept. Carries {name}.
    ///
    /// <para>NOT in the contract, and written here knowingly — the handoff's
    /// "Sentences the contract does not carry" list is where this kind
    /// belongs. The contract's `hasSeparator` names only "/" and ":", because
    /// those are the two that matter on the mac. Windows additionally refuses
    /// <c>&lt; &gt; " | ? *</c>, a trailing dot or space, and the device names
    /// (CON, PRN, NUL, AUX, COM1…) it has reserved since DOS.</para>
    ///
    /// <para>Without this, <c>CON</c> passes every check and fails at the move
    /// with whatever the operating system says; and <c>Tasks.</c> is worse
    /// still, because Windows strips the trailing dot, so
    /// <c>Directory.Exists</c> finds the ORIGINAL folder and the teacher is
    /// told "There is already something called Tasks. beside it" about the
    /// folder they are renaming.</para>
    /// </summary>
    public const string RenameProblemWindowsWontAllowIt =
        "Windows does not allow a folder to be called \u201c{name}\u201d. Try another name.";

    /// <summary>The sheet's title. Carries {name}.</summary>
    public const string RenameSheetTitle =
        "Rename “{name}”";

    /// <summary>
    /// What the sheet explains before the teacher commits.
    ///
    /// <para>The contract's sentence says "on your Mac", which is that
    /// platform's wording rather than a shared one — the same deliberate
    /// difference as "Setting up this Mac" against "Setting up this PC" in
    /// app-rules.json's markerOrigins. Said here as "on this PC". Flagged in
    /// documentation/09-mac-app.md so the contract can mark it platform-specific, rather than
    /// leaving the next reader to conclude that Windows drifted.</para>
    /// </summary>
    public const string RenameExplanation =
        "This renames the folder on this PC — in every section that has one — and points your pages’ links at the new name. It happens straight away, so Cancel in Settings will not undo it.";

    /// <summary>Carries {old} and {new}.</summary>
    public const string RenameDone =
        "“{old}” is now “{new}”.";

    /// <summary>
    /// A rename refused with nothing changed: <c>shared-rules.json</c> →
    /// <c>undo.wording.renameFolderNothingWasChanged</c>, carries {old} and
    /// {said}. This and the three part-way sentences below are pinned to
    /// the contract by key (<c>SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey</c>;
    /// #899 W8b-18b).
    /// </summary>
    public const string RenameFolderNothingWasChanged =
        "“{old}” was not renamed, and nothing was changed: {said}";

    /// <summary>
    /// <c>undo.wording.renameFolderUnderWay</c>: an act on a course refused at
    /// its click while a Rename folder of it is under way. Carries {course}.
    /// Pinned by key (<c>SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey</c>;
    /// #899 W8b-19a1, moved there in 19b3).
    /// </summary>
    public const string RenameFolderUnderWay =
        "A folder in {course} is being renamed right now. Try again once the rename has finished.";

    /// <summary>
    /// <c>undo.wording.renameFolderUnderWayMenuReason</c>: the reason under an
    /// item greyed while a Rename folder of its course is under way (the mac's
    /// <c>CourseActivity.availableOnceTheFolderIsRenamed</c>). Pinned by key
    /// (<c>SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey</c>;
    /// #899 W8b-19b1, moved there in 19b3).
    /// </summary>
    public const string RenameFolderUnderWayMenuReason = "Available once the folder rename has finished";

    /// <summary>
    /// <c>undo.wording.renameFolderUnderWaySidebarRow</c>: the accessible name
    /// and tooltip of the spinner on a course's sidebar row while a Rename
    /// folder of it is under way (the mac's <c>SidebarView.workUnderWay</c>).
    /// Pinned by key (<c>SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey</c>;
    /// #899 W8b-19b3).
    /// </summary>
    public const string RenameFolderUnderWaySidebarRow = "Renaming a folder";

    /// <summary>
    /// <c>undo.wording.renameCourseUnderWay</c>: said by anything that still
    /// reaches a course under its old code or its new one while Rename Course
    /// is under way, <c>{course}</c> the code it is asked under (#899 Win-27,
    /// the mac's pm-5; Russell's words, 2026-12-12 round 1). Pinned by key
    /// (<c>CourseRenameUnderWayTests</c>).
    /// </summary>
    public const string RenameCourseUnderWay = "{course} is being renamed right now. Try again once the rename has finished.";

    /// <summary><c>undo.wording.renameCourseUnderWayMenuReason</c>: the reason under every item a Rename Course greys.</summary>
    public const string RenameCourseUnderWayMenuReason = "Available once the course rename has finished";

    /// <summary>
    /// <c>undo.wording.restoreCourseUnderWayMenuReason</c>: the reason under
    /// every item a whole-course restore greys, the same items a Rename Course
    /// greys (#899 Win-37, the mac's u7-23; Round 17). Pinned by key
    /// (<c>CourseRestoreGreysTests</c>).
    /// </summary>
    public const string RestoreCourseUnderWayMenuReason = "Available once the course restore has finished";

    /// <summary>
    /// <c>undo.wording.unitWordRenameUnderWayMenuReason</c>: the reason under
    /// every item a Rename Unit Word greys, the same items a Rename folder
    /// greys (#949 E7, the mac's u7-19c; Round 19 number 1). Pinned by key
    /// (<c>UnitWordRenameGreysTests</c>).
    /// </summary>
    public const string UnitWordRenameUnderWayMenuReason = "Available once the Unit word has been renamed";

    /// <summary><c>undo.wording.renameCourseUnderWaySidebarRow</c>: the spoken name and tooltip of the course row's ring while Rename Course is under way.</summary>
    public const string RenameCourseUnderWaySidebarRow = "Renaming the course";

    /// <summary>
    /// <c>undo.wording.renameFolderUnderWaySpinner</c>: the accessible name of
    /// the Rename sheet's spinner while the rename runs (the mac's
    /// <c>CourseActivity.renamingSpinnerLabel</c>). Pinned by key, beside the
    /// other three (#899 W8b-19b3).
    /// </summary>
    public const string RenameFolderUnderWaySpinner = "Renaming";

    /// <summary><c>undo.wording.renameFolderStoppedPartWay</c>: part way, no folder at the new name. Carries {old} and {said}.</summary>
    public const string RenameFolderStoppedPartWay =
        "“{old}” was not renamed, and Plantoir could not put everything back as it was: {said}";

    /// <summary><c>undo.wording.renameFolderRenamedOnlyInPart</c>: part way, this rename's folders named at the new name. Carries {old}, {new}, {places} and {said}.</summary>
    public const string RenameFolderRenamedOnlyInPart =
        "“{old}” was renamed only in part, and Plantoir could not put everything back as it was. Still called “{new}”: {places}. {said}";

    /// <summary><c>undo.wording.renameFolderMayBeRenamedInPart</c>: part way, none known at the new name but some it could not tell. Carries {old}, {new}, {places} and {said}.</summary>
    public const string RenameFolderMayBeRenamedInPart =
        "“{old}” may have been renamed only in part, and Plantoir could not put everything back as it was. Plantoir could not tell whether this rename left these called “{new}”: {places}. {said}";

    public const string RenameRelinkedOne =
        "One page had links pointing into it, and they now point at the new name.";

    /// <summary>Carries {count}.</summary>
    public const string RenameRelinkedMany =
        "{count} pages had links pointing into it, and they now point at the new name.";

    public const string RenameRelinkedNone =
        "No page linked into it by name, so nothing else needed changing.";

    /// <summary>"your Mac" in the contract; "this PC" here, as above.</summary>
    public const string RenameNothingWasThere =
        "There was no folder by that name on this PC, so only this course’s settings changed. Make it in Obsidian when you need it.";

    /// <summary>
    /// Adding a name creates the folder; the teacher is told so. Since #580 the
    /// folder arrives with its index page and a page to duplicate
    /// (<see cref="FolderScaffold"/>); the message is unchanged, and its reason
    /// is <c>specialNames.addCreatesTheFolder.why</c> in the contract.
    /// </summary>
    public const string AddCreatesTheFolder =
        "Plantoir made the folder “{name}” for you. Open it in Obsidian to put pages in it.";

    /// <summary>Removal excludes; it has never deleted anything, and teachers could not tell.</summary>
    public const string RemoveLeavesTheFolderOnDisk =
        "“{name}” and everything in it stays on this PC — this only takes it off your website. Add it back here to include it again.";

    /// <summary>
    /// The caption under the four Content Structure lists in Course Settings.
    ///
    /// <para>The two apps had worded this rule differently since the day it was
    /// written and neither pinned it; this wording was proposed from Windows
    /// 2026-09-07 and is now <c>specialNames.contentStructureTip</c>. It says
    /// "folders and files" because the caption sits under four lists of which
    /// two are file lists, and exclusion works identically for both — the
    /// earlier sentences on BOTH platforms promised only the folder half.</para>
    ///
    /// <para>Unlike its neighbours this is not a removal-blocked sentence, so
    /// it carries no <c>reason</c> key in the contract and
    /// <c>NoBlockedSentenceInTheContractIsUnusedHere</c> steps over it. It is
    /// also deliberately absent from
    /// <c>TheLongestSentenceIsStillTheOneTheFlyoutWasSizedFor</c>: it is a
    /// caption that wraps, not a flyout sentence, and it is far longer than the
    /// one that test exists to name.</para>
    /// </summary>
    public const string ContentStructureTip =
        "Tip: you can also simply create new folders and files in Obsidian — they’re added to your site automatically the next time you preview. The exception is anything you remove here: it stays off your site, even if you make it again in Obsidian, until you add it back here.";

    /// <summary>
    /// Shown inside the rename sheet when it opens on a rename that stopped
    /// after the folders moved: the field is filled with the name it was
    /// heading for, and this says why. Proposed to the contract from Windows
    /// 2026-09-07 (<c>specialNames.renameFolder.interruptedRename</c>); the mac
    /// pre-fills silently.
    /// </summary>
    public const string RenameInterrupted =
        "Plantoir started renaming “{old}” to “{new}” and did not finish — the folder has its new name, but this course’s settings still use the old one. Press Rename to finish.";
}
