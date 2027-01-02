namespace Plantoir.Core.Models;

/// <summary>
/// Which items in the menu bar's File, Course, Section and View menus can be
/// used right now — decided in ONE pure place, from facts the window gathers
/// (#488, the mac's #457; <c>contracts/shared-rules.json</c> →
/// <c>subjectMenus</c>, run by <c>SubjectMenusContractTests</c>).
/// </summary>
/// <remarks>
/// <para><b>Presence follows the computer, enablement follows the selection.</b>
/// Since #990 "Revise With ▸ Claude…" is DRAWN on every computer, and dimmed
/// where Claude is not installed (<see cref="EnabledInTheMenuBar"/>); until
/// then it was left out. Whether it can be USED otherwise depends on what is
/// selected, and that is this type's main job. The
/// menu bar GREYS what does not apply rather than hiding it, because a menu
/// whose items come and go with the selection cannot be learned; the sidebar's
/// context menus keep HIDING, because they are about one row.</para>
///
/// <para><b>A dialog greys everything</b> (<see cref="Situation.SheetIsUp"/>).
/// Measured on this PC for #488 (documentation/12-windows-app.md → "Menus, the
/// Section menu's functions and #475 on Windows"): WinUI did NOT deliver a menu
/// item's key with a ContentDialog up, unlike the mac, where a menu key fired
/// behind a sheet — but the rule is the contract's, and <c>MainWindow.Invoke</c> (the mac's <c>MenuRoute.run</c>)
/// asks the window again at the click whatever this said, which is the guard
/// that counts.</para>
///
/// <para>The item and situation names are the contract's own, PascalCased:
/// <see cref="ContractName(Item)"/> and <see cref="ItemNamed"/> map them both
/// ways. "Finder" and "Terminal" in two names are the mac's neutral words for
/// what Windows calls Show in File Explorer and Open in Terminal; renaming them
/// here would break the mapping and buy nothing a teacher sees.</para>
/// </remarks>
public static class SubjectMenuRules
{
    /// <summary>What kind of sidebar row is selected.</summary>
    public enum Row { None, Course, Section, Backup, Archived, AllBackups, ReferenceGroup, ArchivedGroup, ArchivedSection }

    /// <summary>What kind of group a selected group's row is (<see cref="Row.ReferenceGroup"/>): a school year's, the one for no school year, or one the teacher made.</summary>
    public enum GroupKind { None, Year, NoYear, Made }

    /// <summary>The outside assistants and the local one, for the Revise With items.</summary>
    public enum ReviseTarget { Claude, Codex, Copilot, LocalAssistant }

    /// <summary>Every item whose enablement is decided here, in the contract's order.</summary>
    public enum Item
    {
        // File
        OpenWorkingFolder,
        OpenRecent,
        NewCourse,
        ImportCoursesForReference,
        RestoreFromArchive,
        ReloadCourses,
        // Course
        AddSection,
        CopyAPage,
        Rename,
        SetSchoolYear,
        MoveToGroup,
        KeepACopyForReference,
        /// <summary>Course ▸ Rename Group… and Remove Group (rulings 209.17 and 210): they act on the group whose own row is selected, never on a selected course's.</summary>
        RenameGroup,
        RemoveGroup,
        BackUpNow,
        RestoreFromBackup,
        CourseReviseWithClaude,
        CourseReviseWithCodex,
        CourseReviseWithCopilot,
        CourseReviseWithLocalAssistant,
        CourseOpenInObsidian,
        CourseShowInFinder,
        CourseNewTerminalAtFolder,
        DeleteBackup,
        DeleteArchive,
        RemoveCourse,
        // Section
        Preview,
        Deploy,
        OpenInBrowser,
        /// <summary>Section ▸ Stop Showing Deployed Folder (#889, the mac's #850): live while this app shows the section's deployed folder.</summary>
        StopShowingDeployedFolder,
        /// <summary>Section ▸ Draw a Circuit (#487, ruling 305.2): the simulator's empty sheet, in the preview. Live while the section's preview shows.</summary>
        DrawACircuit,
        ScheduleDeploy,
        /// <summary>Section ▸ Change Deploy Time… (#525): the Schedule Deploy dialog, already holding the time that was set. Live only while a deploy is scheduled.</summary>
        ChangeDeployTime,
        CancelScheduledDeploy,
        /// <summary>Section ▸ Check Website (#1233): whether what runs on the deployed website's pages works.</summary>
        CheckWebsite,
        GetReadyForTheStartOfTheYear,
        PublishPagesLinksLeadTo,
        SectionReviseWithClaude,
        SectionReviseWithCodex,
        SectionReviseWithCopilot,
        SectionReviseWithLocalAssistant,
        SectionOpenInObsidian,
        SectionShowInFinder,
        SectionNewTerminalAtFolder,
        RemoveSection,
        // Section: the assistant's own functions (mac #457 batch B; #489 here).
        PublishPages,
        HidePages,
        PublishClassForADate,
        RebuildPreview,
        /// <summary>
        /// Classes ▸ Add Class… (#927, the mac's #897 piece A): ONE item whose
        /// dialog asks how the class is added (<see cref="AddClassWay"/>). It
        /// replaced Add Next Class and is live exactly where that was, since
        /// its first way always can be chosen.
        /// </summary>
        AddClass,
        ReDateClasses,
        MakeRoomForClasses,
        ClassDates,
        /// <summary>
        /// Classes ▸ Roll Over… (#954, the mac's #897 piece B):
        /// live exactly where Re-date Classes… is, with no situation key of
        /// its own (<c>subjectMenus.rollOverSheet</c>).
        /// </summary>
        RollOverToANewYear,
        // View
        Back,
        Forward,
        ReloadPage,
    }

    /// <summary>
    /// Everything the rule needs to know, gathered by the window when the menu
    /// is refreshed and again at the click. Each property is a
    /// <c>situationKeys</c> entry of the contract, with its default.
    /// </summary>
    public sealed record Situation
    {
        /// <summary>A Plantoir window is in front with a working folder open.</summary>
        public bool HasFolder { get; init; }
        /// <summary>That folder is on a drive that is not connected, as the last look found it (#1068, ruling 225.5; <see cref="WorkingFolderDrive"/>).</summary>
        public bool FolderIsAway { get; init; }
        /// <summary>The folder's tools are still being copied, or the copy failed (#473 here, #476 on the mac).</summary>
        public bool FolderGettingReady { get; init; }
        /// <summary>A ContentDialog is up on the window.</summary>
        public bool SheetIsUp { get; init; }
        public Row Row { get; init; } = Row.None;
        /// <summary>The selected course, or the selected section's course, is kept for reference.</summary>
        public bool KeptForReference { get; init; }
        /// <summary>Rename and Add Section must wait: a Rename folder, previewing, deploying, or an assistant holds the course (#458/#468); on a backup or archived row, a Rename folder of its course holds the restore (#899 W8b-19b1).</summary>
        public bool StructuralHold { get; init; }
        /// <summary>The course is previewing or deploying.</summary>
        public bool Busy { get; init; }
        /// <summary>A copy of the course is being zipped (#351).</summary>
        public bool Copying { get; init; }
        /// <summary>No whole copy of the course can be made now with its materials in it, as the last look found (#1257, <see cref="MaterialsHolds"/>).</summary>
        public bool MaterialsHeld { get; init; }
        /// <summary>The course of the selected archive, or one of the selected group's, is being restored, so its archive cannot be deleted (#1257).</summary>
        public bool Restoring { get; init; }
        /// <summary>The selected section is the course's only one, so Remove Section removes the course.</summary>
        public bool IsTheOnlySection { get; init; }
        /// <summary>A deploy of the course is running, any section of it, by this app or another program (#1152): Rename and Add Section wait for it too (ruling 209.19).</summary>
        public bool Deploying { get; init; }
        /// <summary>A deploy stands in the way of the selected section's own preview (<see cref="CourseActivity.SectionIsBeingDeployed"/>): Rebuild Preview waits.</summary>
        public bool SectionDeploying { get; init; }
        /// <summary>A Rename folder, or another long change, holds the selected course, or the selected section's course (#1067): Get Ready, Publish Pages That Links Lead To, Copy a Page and the assistant's eight functions (ruling 209.18) wait for it.</summary>
        public bool FolderRenameUnderWay { get; init; }
        /// <summary>The selected section has a deploy scheduled.</summary>
        public bool HasSchedule { get; init; }
        /// <summary>The selected section's last build left a links checklist (#379).</summary>
        public bool HasLinksOffer { get; init; }
        /// <summary>Which Revise targets are greyed for a reason (#458).</summary>
        public IReadOnlySet<ReviseTarget> ReviseBlocked { get; init; } = new HashSet<ReviseTarget>();
        public bool ObsidianInstalled { get; init; }
        /// <summary>The section window's Preview (or Stop Preview) button is enabled.</summary>
        public bool PreviewButtonEnabled { get; init; }
        /// <summary>The section window's Deploy button would be enabled.</summary>
        public bool DeployButtonEnabled { get; init; }
        /// <summary>The section window is showing a preview.</summary>
        public bool PreviewIsShowing { get; init; }
        /// <summary>A preview of the selected section is running, building or showing.</summary>
        public bool PreviewIsRunning { get; init; }
        /// <summary>One of the assistant's functions is running on the selected section.</summary>
        public bool VerbIsRunning { get; init; }
        /// <summary>The selected section's deployed folder can be opened in the browser (<c>deployedFolderInBrowser.offeredCases</c> says offered, #889).</summary>
        public bool DeployedFolderReady { get; init; }
        /// <summary>This app is showing the selected section's deployed folder in the browser (#889).</summary>
        public bool DeployedFolderShown { get; init; }
        /// <summary>The selected section has a website on Netlify, Cloudflare Pages or GitHub Pages whose address is known (<c>websiteCheck.website</c>, #1233).</summary>
        public bool HasWebsiteToCheck { get; init; }
        /// <summary>That website is being checked now (#1233).</summary>
        public bool WebsiteCheckIsRunning { get; init; }
        public bool CanGoBack { get; init; }
        public bool CanGoForward { get; init; }
        /// <summary>The selected group's kind; none on every other row.</summary>
        public GroupKind GroupKind { get; init; }
        /// <summary>The groups cannot be changed now (their file cannot be read, or a newer Plantoir wrote it).</summary>
        public bool GroupsCannotChange { get; init; }
        /// <summary>Something holds the selected made group: a course of it is busy or open in Obsidian, or it is being removed.</summary>
        public bool GroupHeld { get; init; }
    }

    /// <summary>
    /// Whether Get Ready for the Start of the Year… and Publish Pages That
    /// Links Lead To… wait: ONE rule, asked by the menu bar and by Review… on
    /// the section's page (<see cref="CourseActivity.TheHiddenPagesListWaits"/>,
    /// #991, <c>linksChecklist.offeredWhen.onDemand</c>), so two ways to one
    /// list cannot disagree. The mac's <c>startOfYearGroupWaits</c>.
    /// </summary>
    public static bool StartOfYearGroupWaits(Situation situation) => situation.Deploying || situation.FolderRenameUnderWay;

    /// <summary>
    /// #949 E2b (the mac's u7-12b): <paramref name="situation"/> with an Undo
    /// or Redo of this copy folded in. While any part of the course is
    /// undone its course items wait (Rename, Add Section, Keep a Copy, Back
    /// Up Now, Remove Course, Restore…); while the
    /// section itself is undone, its Preview, Deploy and other items wait
    /// too, and a sibling section's do not. Greyed only: no reason is added.
    /// </summary>
    public static Situation WhileUndoing(Situation situation, bool aPartOfTheCourseIsUndone, bool theSectionIsUndone)
    {
        if (!aPartOfTheCourseIsUndone && !theSectionIsUndone) return situation;
        bool onASection = situation.Row == Row.Section;
        // On a section row, the items keyed by these facts that are the
        // section's own (Remove Section, Get Ready) wait only for its own
        // move, so a sibling stays free; on any other row, for any part.
        bool itsOwnWorkIsUndone = onASection ? theSectionIsUndone : aPartOfTheCourseIsUndone;
        var folded = situation with
        {
            StructuralHold = situation.StructuralHold || aPartOfTheCourseIsUndone,
            Busy = situation.Busy || aPartOfTheCourseIsUndone,
            Copying = situation.Copying || itsOwnWorkIsUndone,
            FolderRenameUnderWay = situation.FolderRenameUnderWay || itsOwnWorkIsUndone,
        };
        if (!onASection || !theSectionIsUndone) return folded;
        return folded with
        {
            PreviewButtonEnabled = false,
            DeployButtonEnabled = false,
            Deploying = true,
            VerbIsRunning = true,
            ReviseBlocked = new HashSet<ReviseTarget> { ReviseTarget.Claude, ReviseTarget.Codex, ReviseTarget.Copilot, ReviseTarget.LocalAssistant },
        };
    }

    /// <summary>The items that can be used in <paramref name="situation"/>.</summary>
    /// <param name="previewTakesCommands">
    /// The preview is the tab on screen: Back, Forward and Reload never reach
    /// one under Coverage or Problems (<c>coverageTab.tab.notLayered</c>). Not
    /// one of the contract's <c>situationKeys</c>, so it is asked beside them.
    /// </param>
    public static IReadOnlySet<Item> Enabled(Situation situation, bool previewTakesCommands = true)
    {
        var enabled = new HashSet<Item>();
        if (situation.SheetIsUp) return enabled;

        bool isLive = !situation.KeptForReference;
        bool isCourse = situation.Row == Row.Course;
        bool isSection = situation.Row == Row.Section;
        bool isCourseOrSection = isCourse || isSection;

        // File. Open Working Folder… and Open Recent are live in any window
        // without a dialog. (The mac's "no window" case does not exist here:
        // the menu bar lives inside a window, and closing the last one quits.)
        enabled.Add(Item.OpenWorkingFolder);
        enabled.Add(Item.OpenRecent);
        if (situation.HasFolder && !situation.FolderGettingReady) enabled.Add(Item.NewCourse);
        if (situation.HasFolder)
        {
            enabled.Add(Item.ImportCoursesForReference);
            enabled.Add(Item.ReloadCourses);
        }
        // On a backup or archived row, StructuralHold is the row's course
        // under a Rename folder (#899 W8b-19b1, the mac's #909): the restore waits.
        // A group in Archived waits while any course in it does (#1002).
        if (situation.Row is Row.Archived or Row.ArchivedGroup && !situation.StructuralHold) enabled.Add(Item.RestoreFromArchive);

        // Course: with a section selected these act on its course.
        if (isCourseOrSection)
        {
            // A Rename folder of the course holds Copy a Page (#1067); a
            // preview or an open assistant (StructuralHold) does not.
            if (!situation.FolderRenameUnderWay) enabled.Add(Item.CopyAPage);
            if (isLive && !situation.StructuralHold && !situation.Deploying)
            {
                enabled.Add(Item.AddSection);
                enabled.Add(Item.Rename);
            }
            if (!isLive)
            {
                enabled.Add(Item.SetSchoolYear);
                enabled.Add(Item.MoveToGroup);
            }
            if (isLive && !situation.Busy) enabled.Add(Item.KeepACopyForReference);
            if (!situation.Copying && !situation.MaterialsHeld) enabled.Add(Item.BackUpNow);
        }
        // A group of the shelf, its own row selected (ruling 210): a year's
        // name is its year, and only a group the teacher made can be removed.
        if (situation.Row == Row.ReferenceGroup && !situation.GroupsCannotChange)
        {
            if (situation.GroupKind is GroupKind.NoYear or GroupKind.Made) enabled.Add(Item.RenameGroup);
            if (situation.GroupKind == GroupKind.Made && !situation.GroupHeld) enabled.Add(Item.RemoveGroup);
        }
        if (situation.Row == Row.Backup && !situation.Copying && !situation.StructuralHold) enabled.Add(Item.RestoreFromBackup);
        // The Revise and folder group acts on the course ROW only: with a
        // section selected the Section menu's copy is the live one, so the two
        // Open in Obsidian items are never enabled at once.
        if (isCourse && isLive)
        {
            if (!situation.ReviseBlocked.Contains(ReviseTarget.Claude)) enabled.Add(Item.CourseReviseWithClaude);
            if (!situation.ReviseBlocked.Contains(ReviseTarget.Codex)) enabled.Add(Item.CourseReviseWithCodex);
            if (!situation.ReviseBlocked.Contains(ReviseTarget.Copilot)) enabled.Add(Item.CourseReviseWithCopilot);
            // The local assistant works per SECTION: never live on a course row.
        }
        if (isCourse && situation.ObsidianInstalled) enabled.Add(Item.CourseOpenInObsidian);
        if (isCourse || situation.Row == Row.Backup || situation.Row == Row.Archived) enabled.Add(Item.CourseShowInFinder);
        if (isCourse) enabled.Add(Item.CourseNewTerminalAtFolder);
        if (situation.Row == Row.Backup) enabled.Add(Item.DeleteBackup);
        // A group in Archived is deleted whole (#1002, ruling 269.2).
        // Not while the course is being restored: its archive is being read (#1257).
        if (situation.Row is Row.Archived or Row.ArchivedGroup && !situation.Restoring) enabled.Add(Item.DeleteArchive);
        if (isCourse && !situation.Copying && !situation.MaterialsHeld) enabled.Add(Item.RemoveCourse);

        // Section
        if (isSection)
        {
            if (situation.PreviewButtonEnabled) enabled.Add(Item.Preview);
            if (situation.DeployButtonEnabled && isLive) enabled.Add(Item.Deploy);
            // One Open in Browser for both (#889, the mac's #850, Russell
            // 2026-11-13): the preview while one shows, the deployed folder
            // otherwise. Stop writes nothing, so nothing holds it back.
            if (situation.PreviewIsShowing || situation.DeployedFolderReady) enabled.Add(Item.OpenInBrowser);
            if (situation.DeployedFolderShown) enabled.Add(Item.StopShowingDeployedFolder);
            // The preview's own server answers it, so it is there while one shows.
            if (situation.PreviewIsShowing) enabled.Add(Item.DrawACircuit);
            // None of the three on a course kept for reference: nothing deploys from one,
            // and the menu bar may not disagree with its row (the mac's ruling
            // on #457's implementation review).
            if (isLive && !situation.HasSchedule) enabled.Add(Item.ScheduleDeploy);
            if (isLive && situation.HasSchedule)
            {
                enabled.Add(Item.ChangeDeployTime);
                enabled.Add(Item.CancelScheduledDeploy);
            }
            if (isLive && situation.HasWebsiteToCheck && !situation.WebsiteCheckIsRunning && !situation.SectionDeploying)
                enabled.Add(Item.CheckWebsite);
            // Get Ready and the links checklist wait for a deploy
            // and for a Rename folder of the course (#1067).
            if (isLive && !StartOfYearGroupWaits(situation))
            {
                enabled.Add(Item.GetReadyForTheStartOfTheYear);
                if (situation.HasLinksOffer) enabled.Add(Item.PublishPagesLinksLeadTo);
            }
            if (isLive)
            {
                if (!situation.ReviseBlocked.Contains(ReviseTarget.Claude)) enabled.Add(Item.SectionReviseWithClaude);
                if (!situation.ReviseBlocked.Contains(ReviseTarget.Codex)) enabled.Add(Item.SectionReviseWithCodex);
                if (!situation.ReviseBlocked.Contains(ReviseTarget.Copilot)) enabled.Add(Item.SectionReviseWithCopilot);
                if (!situation.ReviseBlocked.Contains(ReviseTarget.LocalAssistant)) enabled.Add(Item.SectionReviseWithLocalAssistant);
            }
            // The assistant's functions: each writes to the section, so none on
            // a course kept for reference, none while it deploys, a copy is
            // being zipped or a folder rename runs (ruling 209.18), and one at
            // a time. Rebuild Preview writes only the built site, so it is live
            // on a reference course; it waits for a copy, a folder rename, and
            // a deploy in its own section's way (ruling 209.19).
            bool verbsMayRun = isLive && !situation.Deploying && !situation.Copying && !situation.VerbIsRunning
                               && !situation.FolderRenameUnderWay;
            if (verbsMayRun)
            {
                enabled.Add(Item.PublishPages);
                enabled.Add(Item.HidePages);
                enabled.Add(Item.PublishClassForADate);
                // Add Class…: live where Add Next Class was; which of its
                // ways can be chosen is the dialog's, decided when it opens.
                enabled.Add(Item.AddClass);
                enabled.Add(Item.ReDateClasses);
                enabled.Add(Item.RollOverToANewYear);
                enabled.Add(Item.MakeRoomForClasses);
                enabled.Add(Item.ClassDates);
            }
            if (situation.PreviewIsRunning && situation.PreviewButtonEnabled && !situation.VerbIsRunning
                && !situation.SectionDeploying && !situation.Copying && !situation.FolderRenameUnderWay)
                enabled.Add(Item.RebuildPreview);
            if (situation.ObsidianInstalled) enabled.Add(Item.SectionOpenInObsidian);
            enabled.Add(Item.SectionShowInFinder);
            enabled.Add(Item.SectionNewTerminalAtFolder);
            // Not on a course kept for reference (interface.whatIsWithheld).
            if (isLive && !situation.Copying && !(situation.MaterialsHeld && situation.IsTheOnlySection)) enabled.Add(Item.RemoveSection);
        }

        // View: the embedded preview's own navigation.
        if (situation.PreviewIsShowing && previewTakesCommands)
        {
            enabled.Add(Item.ReloadPage);
            if (situation.CanGoBack) enabled.Add(Item.Back);
            if (situation.CanGoForward) enabled.Add(Item.Forward);
        }
        return situation.FolderIsAway ? KeepWhatNeedsNoFolder(enabled, situation.PreviewIsRunning) : enabled;
    }

    /// <summary>The items that need nothing from the working folder (<c>subjectMenus.whileTheFolderIsAway.staysLive</c>).</summary>
    public static readonly IReadOnlySet<Item> NeedNoFolder = new HashSet<Item>
    {
        Item.OpenWorkingFolder, Item.OpenRecent, Item.Preview, Item.OpenInBrowser,
        Item.StopShowingDeployedFolder, Item.Back, Item.Forward, Item.ReloadPage,
    };

    /// <summary>
    /// Whether <paramref name="item"/> asks for the working folder before it begins
    /// (<c>aCommandWhileTheFolderIsAway</c>, #1068): all but those that need none,
    /// and Preview and Back Up Now, which say it in their own words.
    /// </summary>
    public static bool AsksForTheFolder(Item item) => item != Item.BackUpNow && !NeedNoFolder.Contains(item);

    /// <summary>
    /// The enabled items that stay enabled while the working folder's drive is
    /// not connected (#1068, ruling 225.5). Preview stays only as Stop Preview:
    /// starting one reads the folder.
    /// </summary>
    private static HashSet<Item> KeepWhatNeedsNoFolder(HashSet<Item> enabled, bool previewIsRunning)
    {
        var kept = new HashSet<Item>();
        foreach (var item in enabled)
        {
            if (!NeedNoFolder.Contains(item)) continue;
            if (item == Item.Preview && !previewIsRunning) continue;
            kept.Add(item);
        }
        return kept;
    }

    // ---- Add Class…'s dialog (#927, the mac's #897 piece A) ----------------------

    /// <summary>
    /// How Add Class… adds the class, in the dialog's order
    /// (<c>subjectMenus.addClassSheet.ways</c>).
    /// </summary>
    public enum AddClassWay { NextInThisUnit, InANewUnit, AsACopyOfAClass }

    /// <summary>
    /// What the dialog decides its ways from, read when it OPENS, never per
    /// drawing of the menu (<c>addClassSheet.factDefaults</c>).
    /// </summary>
    public sealed record AddClassFacts
    {
        /// <summary>The course names its class pages with one number (a club's Week 3): it has no units.</summary>
        public bool ClassPagesAreNumbered { get; init; }
        /// <summary>A unit-word rename stopped part way, as the rename itself judges it, without clearing a stale record.</summary>
        public bool UnitWordRenameUnfinished { get; init; }
        /// <summary>The section has at least one page in its class folders.</summary>
        public bool HasAClassPage { get; init; }
    }

    /// <summary>Why a way is greyed (<c>addClassSheet.greyedBecause</c>).</summary>
    public enum AddClassGreyedBecause { TheCourseHasNoUnits, ThereIsNoClassToCopy, ARenameIsUnfinished }

    /// <summary>Which line a way is drawn with (<c>addClassSheet.labels</c>).</summary>
    public enum AddClassLabel { NextInTheUnitUnderWay, NextInANumberedCourse, InANewUnitInTheCoursesWord, InANewUnitPlainly, AsACopy }

    /// <summary>One line under the ways (<c>addClassSheet.reasonLines</c>).</summary>
    public enum AddClassReasonLine
    {
        TheCourseHasNoUnits,
        ThereIsNoClassToCopy,
        ARenameHoldsBackANewUnitAndACopy,
        ARenameHoldsBackANewUnit,
        ARenameHoldsBackACopy,
    }

    /// <summary>The ways that can be chosen, in the dialog's order.</summary>
    public static IReadOnlyList<AddClassWay> AddClassWays(AddClassFacts facts) =>
        Enum.GetValues<AddClassWay>().Where(way => WhyGreyed(way, facts) is null).ToList();

    /// <summary>
    /// Why <paramref name="way"/> cannot be chosen, or null when it can: one
    /// reason per way, the first that applies (<c>addClassSheet.greyedRule</c>).
    /// The next class in this unit keeps Add Next Class's rule and is never greyed.
    /// </summary>
    public static AddClassGreyedBecause? WhyGreyed(AddClassWay way, AddClassFacts facts) => way switch
    {
        AddClassWay.InANewUnit when facts.ClassPagesAreNumbered => AddClassGreyedBecause.TheCourseHasNoUnits,
        AddClassWay.InANewUnit when facts.UnitWordRenameUnfinished => AddClassGreyedBecause.ARenameIsUnfinished,
        AddClassWay.AsACopyOfAClass when !facts.HasAClassPage => AddClassGreyedBecause.ThereIsNoClassToCopy,
        AddClassWay.AsACopyOfAClass when facts.UnitWordRenameUnfinished => AddClassGreyedBecause.ARenameIsUnfinished,
        _ => null,
    };

    /// <summary>The line <paramref name="way"/> is drawn with (<c>addClassSheet.labelRule</c>).</summary>
    public static AddClassLabel Label(AddClassWay way, AddClassFacts facts) => way switch
    {
        AddClassWay.NextInThisUnit => facts.ClassPagesAreNumbered ? AddClassLabel.NextInANumberedCourse : AddClassLabel.NextInTheUnitUnderWay,
        AddClassWay.InANewUnit => facts.ClassPagesAreNumbered ? AddClassLabel.InANewUnitPlainly : AddClassLabel.InANewUnitInTheCoursesWord,
        _ => AddClassLabel.AsACopy,
    };

    /// <summary>
    /// The lines under the ways, in the ways' order: one per reason, then ONE
    /// rename line naming exactly the ways the rename holds back
    /// (<c>addClassSheet.reasonLineRule</c>), so finishing the rename is never
    /// promised to bring back a way greyed for another reason.
    /// </summary>
    public static IReadOnlyList<AddClassReasonLine> ReasonLines(AddClassFacts facts)
    {
        var lines = new List<AddClassReasonLine>();
        bool holdsANewUnit = false, holdsACopy = false;
        foreach (var way in Enum.GetValues<AddClassWay>())
        {
            switch (WhyGreyed(way, facts))
            {
                case AddClassGreyedBecause.TheCourseHasNoUnits: lines.Add(AddClassReasonLine.TheCourseHasNoUnits); break;
                case AddClassGreyedBecause.ThereIsNoClassToCopy: lines.Add(AddClassReasonLine.ThereIsNoClassToCopy); break;
                case AddClassGreyedBecause.ARenameIsUnfinished:
                    if (way == AddClassWay.InANewUnit) holdsANewUnit = true; else holdsACopy = true;
                    break;
            }
        }
        if (holdsANewUnit && holdsACopy) lines.Add(AddClassReasonLine.ARenameHoldsBackANewUnitAndACopy);
        else if (holdsANewUnit) lines.Add(AddClassReasonLine.ARenameHoldsBackANewUnit);
        else if (holdsACopy) lines.Add(AddClassReasonLine.ARenameHoldsBackACopy);
        return lines;
    }

    /// <summary>
    /// The outside door a Revise With item opens, or null for every other
    /// item (the local assistant is Plantoir's own and runs wherever this app
    /// does).
    /// </summary>
    public static ReviseTarget? OutsideDoorOf(Item item) => item switch
    {
        Item.CourseReviseWithClaude or Item.SectionReviseWithClaude => ReviseTarget.Claude,
        Item.CourseReviseWithCodex or Item.SectionReviseWithCodex => ReviseTarget.Codex,
        Item.CourseReviseWithCopilot or Item.SectionReviseWithCopilot => ReviseTarget.Copilot,
        _ => null,
    };

    /// <summary>
    /// Whether the MENU BAR's item can be pressed on this computer (#990, the
    /// mac's D11): the rule's answer (<see cref="Enabled"/>) AND, for a Revise
    /// With item that opens an outside door, that door's assistant is
    /// installed. Every item is drawn whatever this computer has; one whose
    /// assistant is missing is dimmed, never left out
    /// (<c>app-rules.json</c> → <c>outsideAgents.hiddenWhenNotInstalled</c>,
    /// false since #990). A row's context menu HIDES such an item instead
    /// (<c>hiddenInContextMenusWhenNotInstalled</c>), which is not this.
    /// </summary>
    public static bool EnabledInTheMenuBar(Item item, IReadOnlySet<Item> enabledByTheRule, Func<ReviseTarget, bool> isInstalled)
    {
        if (!enabledByTheRule.Contains(item)) return false;
        return OutsideDoorOf(item) is not { } door || isInstalled(door);
    }

    /// <summary>The contract's name for an item: the enum name with its first letter lowered.</summary>
    public static string ContractName(Item item) => Camel(item.ToString());

    /// <summary>The item the contract calls <paramref name="name"/>, or null.</summary>
    public static Item? ItemNamed(string name) =>
        Enum.GetValues<Item>().Cast<Item?>().FirstOrDefault(item => ContractName(item!.Value) == name);

    /// <summary>The contract's name for a row (<c>none</c>, <c>allBackups</c>, …).</summary>
    public static string ContractName(Row row) => Camel(row.ToString());

    /// <summary>The contract's name for a group's kind (<c>none</c>, <c>year</c>, <c>noYear</c>, <c>made</c>).</summary>
    public static string ContractName(GroupKind kind) => Camel(kind.ToString());

    /// <summary>The contract's name for a Revise target (<c>claude</c>, <c>codex</c>, <c>localAssistant</c>).</summary>
    public static string ContractName(ReviseTarget target) => Camel(target.ToString());

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
