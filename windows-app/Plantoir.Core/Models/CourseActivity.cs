namespace Plantoir.Core.Models;

/// <summary>
/// The cross-window answer to "is this course busy right now?" — previews
/// via PreviewLeases (held for the preview's whole life), publishes via the
/// begin/end records here. Adding a section re-runs the course setup, which
/// rewrites the course's folders and files while a preview or publish may be
/// mid-copy of those very files; the Add Section entry points decline while
/// their course is busy anywhere. Mirrors the mac app's CourseActivity
/// (row 104). The same code in a different working folder is a different
/// course, so every question carries the folder path — and one folder however
/// it is spelled is one folder: every comparison goes through
/// <see cref="WorkingFolder.IsTheSame"/>, never <c>==</c> (#769, mac #189).
/// </summary>
public static partial class CourseActivity
{
    private sealed record PublishRecord(string FolderPath, string CourseCode, int SectionNumber);

    private static readonly List<PublishRecord> _publishes = new();
    private static readonly object _gate = new();

    /// <summary>
    /// Record a publish for its whole life: dispose the token on EVERY exit
    /// path (success, failure, a build that never reached publishing).
    /// Disposing twice is harmless.
    /// </summary>
    public static IDisposable BeginPublish(string folderPath, string courseCode, int sectionNumber)
    {
        var record = new PublishRecord(folderPath, courseCode, sectionNumber);
        lock (_gate) _publishes.Add(record);
        PublishChanged?.Invoke();
        return new PublishToken(record);
    }

    /// <summary>
    /// Raised, outside the gate, when a deploy from this app begins and when
    /// it ends (#1067 B): an open right-click menu and every window's menu bar
    /// grey or ungrey what a deploy holds, as they do for a Rename folder
    /// (<see cref="FolderRenameChanged"/>). Never raised for a second end.
    /// Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? PublishChanged;

    /// <summary>
    /// Raised, outside every gate, when a preview of a course in this app
    /// takes its lease and when it lets go (<see cref="PreviewLeases"/>,
    /// #1076): an open right-click menu greys or ungreys what a preview holds
    /// the moment it starts or ends. Never raised for a second release.
    /// Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? PreviewChanged;

    /// <summary>
    /// Raised when this app's assistant window starts holding its course
    /// (its server has taken its lease and answers) and when it stops (the
    /// server has exited) (<see cref="Assist.WindowServers"/>, #1076).
    /// Another program's assistant is read from disk, and
    /// <see cref="Assist.LeaseWatcher.Changed"/> says when to.
    /// Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? AssistChanged;

    /// <summary>Raised by <see cref="PreviewLeases"/>, outside its gate, when a lease is taken or let go.</summary>
    internal static void PreviewLeasesChanged() => PreviewChanged?.Invoke();

    /// <summary>Raised by <see cref="Assist.WindowServers"/> when one of this app's window servers starts or stops holding its course.</summary>
    internal static void WindowServerHoldChanged() => AssistChanged?.Invoke();

    private sealed class PublishToken(PublishRecord record) : IDisposable
    {
        private PublishRecord? _record = record;
        public void Dispose()
        {
            bool ended = false;
            lock (_gate)
            {
                if (_record is not null)
                {
                    _publishes.Remove(_record);
                    _record = null;
                    ended = true;
                }
            }
            if (ended) PublishChanged?.Invoke();
        }
    }

    // ---- Preview BUILDS, for the quit question (#231, mac #232) ------------

    private static readonly List<PublishRecord> _previewBuilds = new();

    /// <summary>
    /// Record a preview being BUILT — from the press until its page first
    /// answers, or the run ends. Not the port lease: that is held for as long
    /// as the preview is OPEN, and an open preview is not work that can be lost.
    /// A publish's own build is not recorded here; the publish already is.
    /// </summary>
    public static IDisposable BeginPreviewBuild(string folderPath, string courseCode, int sectionNumber)
    {
        var record = new PublishRecord(folderPath, courseCode, sectionNumber);
        lock (_gate) _previewBuilds.Add(record);
        // #949 E2: a preview being built holds its section for an Undo, so
        // the Edit menu is judged again when the build begins and ends.
        UndoHoldsChanged?.Invoke();
        return new Token(() =>
        {
            bool ended;
            lock (_gate) ended = _previewBuilds.Remove(record);
            if (ended) UndoHoldsChanged?.Invoke();
        });
    }

    /// <summary>
    /// Whether this copy of the app is building a preview of this section, from
    /// any window (#1089). Whoever draws from this asks again at
    /// <see cref="UndoHoldsChanged"/>, raised as a build begins and ends.
    /// </summary>
    public static bool IsBuildingAPreviewOf(string folderPath, string courseCode, int sectionNumber)
    {
        lock (_gate)
            return _previewBuilds.Any(b => WorkingFolder.IsTheSame(b.FolderPath, folderPath) &&
                                           string.Equals(b.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) &&
                                           b.SectionNumber == sectionNumber);
    }

    private sealed class Token(Action end) : IDisposable
    {
        private Action? _end = end;
        public void Dispose() { _end?.Invoke(); _end = null; }
    }

    /// <summary>What this app has under way right now, for the quit question.</summary>
    public static QuitConfirmation.UnderWay UnderWay()
    {
        List<PlanWorkRecord> planWork;
        QuitConfirmation.UnderWay underWay;
        lock (_gate)
        {
            planWork = _planWork.ToList();
            // Each section once however many starts hold a claim on it
            // (previewBuildRecord.rule, #928): a window's start beside the
            // assistant's rebuild is one preview being built — and one folder
            // however it is spelled, through SectionKey (#769). Copies being
            // saved are the window's mark, not Core's: the quit question adds
            // them (SidebarPane.CopiesBeingSaved, 873-9d1f).
            // A run of the unit plans' launcher is a publish as well, and is
            // named for what it does, never as a section being deployed (#863).
            underWay = new QuitConfirmation.UnderWay
            {
                Deploys = _publishes.Where(p => p.SectionNumber != PlanSharing.LeaseSection).Select(p => new QuitConfirmation.SectionAtWork(p.CourseCode, p.SectionNumber)).ToList(),
                PreviewBuilds = _previewBuilds.DistinctBy(b => SectionKey.For(b.FolderPath, b.CourseCode, b.SectionNumber))
                    .Select(b => new QuitConfirmation.SectionAtWork(b.CourseCode, b.SectionNumber)).ToList(),
                PreviewsOpen = PreviewLeases.Active.Count(),
                DeployedFoldersShown = DeployedFolderShows.Shared.Count,
                Shares = CoursesWith(planWork, PlanWork.Sharing),
                PasswordChanges = CoursesWith(planWork, PlanWork.ChangingPassword),
                Stops = CoursesWith(planWork, PlanWork.Stopping),
                LaterTries = LaterTries(planWork),
            };
        }
        // Outside the gate: this reads each share's own record on disk.
        return underWay with { SharesPastTakingBack = SharesPastTakingBack(planWork) };
    }

    public static bool IsPreviewing(string folderPath, string courseCode) =>
        PreviewLeases.Active.Any(l => WorkingFolder.IsTheSame(l.FolderPath, folderPath) && l.CourseCode == courseCode);

    public static bool IsPublishing(string folderPath, string courseCode)
    {
        lock (_gate) return _publishes.Any(p => WorkingFolder.IsTheSame(p.FolderPath, folderPath) && p.CourseCode == courseCode);
    }

    /// <summary>
    /// Whether any section of the course is being deployed: by this app's
    /// windows, or, from the course's publish lease on disk, by the assistant
    /// (which deploys in a process of its own) or a deploy set for later
    /// (#991, <c>linksChecklist.offeredWhen.onDemand</c>). Whoever draws from
    /// this asks again at <see cref="PublishChanged"/>, for this app's, and at
    /// <see cref="Assist.LeaseWatcher.Changed"/>, for another program's.
    /// </summary>
    public static bool IsBeingDeployed(string folderPath, string courseCode) =>
        IsPublishing(folderPath, courseCode)
        || IsBeingDeployedElsewhere(folderPath, courseCode);

    /// <summary>
    /// Whether ANOTHER program is deploying the course: its live publish
    /// lease (#1152), or a section of it: a lease that names no section holds
    /// every one (<c>previewWhileItsSectionDeploys.layers.button</c>).
    /// </summary>
    /// <param name="sectionNumber">Only a deploy that holds this section (#868); null for one of any section.</param>
    public static bool IsBeingDeployedElsewhere(string folderPath, string courseCode, int? sectionNumber = null) =>
        Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Publishing, sectionNumber);

    /// <summary>
    /// Whether THIS copy of the app is deploying exactly this section — the
    /// window's own Deploy or another window's (#386 / mac #381,
    /// <c>shared-rules.json → previewWhileItsSectionDeploys</c>, layer
    /// <c>window</c>). The SECTION, not the course: section 1 may still be
    /// previewed while section 2 deploys from the same app. Another program's
    /// deploy is the work leases' to refuse.
    /// </summary>
    public static bool IsPublishingSection(string folderPath, string courseCode, int sectionNumber)
    {
        lock (_gate)
            return _publishes.Any(p => WorkingFolder.IsTheSame(p.FolderPath, folderPath) && p.CourseCode == courseCode &&
                                       p.SectionNumber == sectionNumber);
    }

    /// <summary>
    /// Whether a deploy stands in the way of THIS section's preview, so that
    /// Rebuild Preview waits (<c>subjectMenus.situationKeys.sectionDeploying</c>,
    /// ruling 209.19): this app deploying the section itself, or another
    /// program whose lease holds this section (#868). The question the
    /// section's Preview button is greyed by.
    /// </summary>
    public static bool SectionIsBeingDeployed(string folderPath, string courseCode, int sectionNumber) =>
        IsPublishingSection(folderPath, courseCode, sectionNumber)
        || IsBeingDeployedElsewhere(folderPath, courseCode, sectionNumber);

    /// <summary>
    /// True when an assistant is working on this course in another process.
    /// Unlike previews and publishes this is read from disk, because the MCP
    /// server has its own memory and neither side can see the other's.
    /// </summary>
    public static bool IsAssisting(string folderPath, string courseCode) =>
        Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Assisting);

    /// <summary>
    /// Another process is running a build of this course right now.
    ///
    /// The question Preview and Deploy ask before starting. Note what it does
    /// NOT ask: whether a conversation is open. A teacher previewing a section
    /// while asking the assistant to change it is the intended way to use both,
    /// and only the few seconds of an actual build are exclusive.
    /// </summary>
    /// <param name="sectionNumber">Only a build that holds this section (#868); null for one of any section.</param>
    public static bool IsBuildingElsewhere(string folderPath, string courseCode, int? sectionNumber = null) =>
        Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Building, sectionNumber);

    /// <summary>
    /// The reason under an item greyed while this course deploys (the mac's
    /// <c>CourseActivity.availableOnceDeployCompleted</c>); the deployed folder's
    /// Open in Browser shows it too (#889, <c>offeredCases</c> "a deploy of the
    /// section is running").
    /// </summary>
    public const string AvailableOnceDeployCompleted = "Available once deploy completed";

    /// <summary>The reason under an item greyed while this course is previewed (<c>courseSettings.whyGreyed.wording.preview</c>).</summary>
    public const string AvailableOncePreviewCompleted = "Available once preview completed";

    /// <summary>The same while it is both previewed and deployed (<c>whyGreyed.wording.previewAndDeploy.windows</c>).</summary>
    public const string AvailableOncePreviewAndDeployComplete = "Available once preview and deploy complete";

    /// <summary>The same while a copy of it is being saved (<c>whyGreyed.wording.copy</c>).</summary>
    public const string AvailableOnceTheCopyIsSaved = "Available once the copy is saved";

    /// <summary>
    /// Another program is at work on the course, and it is no preview, deploy
    /// or copy: a lease does not say which of the others it is
    /// (<c>courseSettings.whyGreyed.wording.anotherProgram</c>, ruling 240.2).
    /// </summary>
    public const string AvailableOnceAnotherProgramHasFinished = "Available once another program has finished with this course";

    /// <summary>
    /// Whether Review… on a section's page is greyed (#991): the same facts as
    /// the menu bar's Publish Pages That Links Lead To…, through the same rule
    /// (<see cref="SubjectMenuRules.StartOfYearGroupWaits"/>).
    /// </summary>
    public static bool TheHiddenPagesListWaits(string folderPath, string courseCode, int section) =>
        SubjectMenuRules.StartOfYearGroupWaits(SubjectMenuRules.WhileUndoing(
            new SubjectMenuRules.Situation
            {
                HasFolder = true,
                Row = SubjectMenuRules.Row.Section,
                Deploying = IsBeingDeployed(folderPath, courseCode),
                FolderRenameUnderWay = FolderRenameUnderWayOn(SubjectMenuRules.Row.Section, folderPath, courseCode),
            },
            CourseIsBeingUndone(folderPath, courseCode), SectionIsBeingUndone(folderPath, courseCode, section)));

    /// <summary>
    /// The short line naming what stands in the way of structural work on
    /// this course, or null when it is free.
    /// </summary>
    public static string? BusyReason(string folderPath, string courseCode)
    {
        // A Rename folder of the course is said FIRST, as the mac's
        // structuralHoldReason does (#899 W8b-19b1), then a whole-course
        // restore of it (#899 Win-37, the mac's u7-23).
        if (LongChangeMenuReason(folderPath, courseCode) is { } renaming) return renaming;
        bool previewing = IsPreviewing(folderPath, courseCode);
        bool publishing = IsPublishing(folderPath, courseCode);
        if (previewing && publishing) return AvailableOncePreviewAndDeployComplete;
        if (previewing) return AvailableOncePreviewCompleted;
        if (publishing) return AvailableOnceDeployCompleted;
        // Said in the app's voice, naming the thing the teacher started rather
        // than the process that holds the lease — and since #468 naming WHICH
        // thing: an outside session, or this app's own assistant window.
        return ReviseHoldReason(folderPath, courseCode);
    }

    // ---- Who holds a course's assist lease (#468, mac #458) ---------------

    /// <summary>
    /// True when an outside assistant's session — an outside <c>plantoir-mcp</c>,
    /// not one of this app's window servers (<see cref="Assist.WindowServers"/>)
    /// — holds a live assist lease on the course. The mac's
    /// <c>isRevisedElsewhere</c>.
    /// </summary>
    public static bool IsRevisedElsewhere(string folderPath, string courseCode) =>
        RevisingAssistant(folderPath, courseCode) is not null;

    /// <summary>
    /// The name a busy sentence says for the outside sessions holding the
    /// course (<c>doorCourseHold.naming</c>), or null when none does. The
    /// mac's <c>revisingAssistant</c>.
    /// </summary>
    public static string? RevisingAssistant(string folderPath, string courseCode)
    {
        var keys = AssistLeases(folderPath, courseCode)
            .Where(lease => Assist.WindowServers.Find(lease.Pid) is null)
            .Select(lease => lease.Assistant)
            .ToList();
        return keys.Count == 0 ? null : Assist.OutsideAssistantNaming.Named(keys);
    }

    /// <summary>This app's assistant window holding the course through its own server, or null.</summary>
    public static Assist.WindowServers.Entry? WindowRevising(string folderPath, string courseCode) =>
        AssistLeases(folderPath, courseCode).Select(lease => Assist.WindowServers.Find(lease.Pid)).FirstOrDefault(entry => entry is not null);

    private static IEnumerable<Assist.WorkLease.Other> AssistLeases(string folderPath, string courseCode) =>
        Assist.WorkLease.LiveLeasesOfOthers(folderPath)
            .Where(lease => lease.Kind == Assist.WorkLease.Assisting
                            && string.Equals(lease.Course, courseCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The sentence under a greyed item while an assistant holds the course,
    /// or null: an outside session first (the teacher may not have it in
    /// front of them), else this app's own window — whose hold stays, only in
    /// its own words.
    /// </summary>
    public static string? ReviseHoldReason(string folderPath, string courseCode)
    {
        if (RevisingAssistant(folderPath, courseCode) is { } assistant)
            return Assist.AssistWording.AvailableOnceYouFinishRevisingWithClaude(assistant);
        if (WindowRevising(folderPath, courseCode) is { } window)
            return Assist.WindowHoldWording.AvailableOnceTheAssistantCloses(window.CourseCode, window.SectionNumber);
        return null;
    }

    /// <summary>The four Revise items on a course (<c>doorCourseHold.reviseCases</c> → <c>item</c>).</summary>
    public enum ReviseItem { Claude, Codex, Copilot, Local }

    /// <summary>
    /// The pure rule of <c>doorCourseHold.reviseCases</c> on Windows: an
    /// outside session greys EVERY item with
    /// <see cref="Assist.AssistWording.AvailableOnceYouFinishRevisingWithClaude"/>.
    /// The mac's <c>reviseUnavailableReason</c> minus its <c>active</c> half,
    /// which describes the mac's lease-less, one-at-a-time window; Windows'
    /// window holds a lease of its own and is answered by
    /// <see cref="ReviseHoldReason"/>.
    /// </summary>
    /// <param name="revisingAssistant">The assistant's name for the slot, or null when nothing holds the course.</param>
    public static string? ReviseUnavailableReason(ReviseItem item, string? revisingAssistant) =>
        revisingAssistant is null ? null : Assist.AssistWording.AvailableOnceYouFinishRevisingWithClaude(revisingAssistant);

    /// <summary>The structural work an assist lease holds (<c>doorCourseHold.holds.structuralWork</c>).</summary>
    public enum StructuralWork { Rename, Restore, AddSection }

    /// <summary>
    /// The refusal for structural work held ONLY by an assistant (not by a
    /// preview or deploy, which keep their own sentences), or null: the
    /// contract's <c>claudeIsRevisingTheCourse*</c> for an outside session,
    /// the window's own words for this app's window. The mac's
    /// <c>structuralHoldReason</c>.
    /// </summary>
    public static string? AssistHoldRefusal(string folderPath, string courseCode, StructuralWork work)
    {
        if (RevisingAssistant(folderPath, courseCode) is { } assistant)
            return work switch
            {
                StructuralWork.Rename => Assist.AssistWording.ClaudeIsRevisingTheCourseRename(courseCode, assistant),
                StructuralWork.Restore => Assist.AssistWording.ClaudeIsRevisingTheCourseRestore(courseCode, assistant),
                _ => Assist.AssistWording.ClaudeIsRevisingTheCourseAddSection(courseCode, assistant),
            };
        if (WindowRevising(folderPath, courseCode) is { } window)
            return work switch
            {
                StructuralWork.Rename => Assist.WindowHoldWording.CloseTheAssistantThenRename(window.CourseCode, window.SectionNumber),
                StructuralWork.Restore => Assist.WindowHoldWording.CloseTheAssistantThenRestore(window.CourseCode, window.SectionNumber),
                _ => Assist.WindowHoldWording.CloseTheAssistantThenAddSection(window.CourseCode, window.SectionNumber),
            };
        return null;
    }

    /// <summary>A preview or a deploy of the course is running in this app — the half of <see cref="BusyReason"/> that is not an assistant.</summary>
    public static bool IsPreviewingOrPublishing(string folderPath, string courseCode) =>
        IsPreviewing(folderPath, courseCode) || IsPublishing(folderPath, courseCode);

    // ---- A Rename folder holds its course (#899 W8b-19a1, mac U4b) ---------

    /// <summary>
    /// One Rename folder's claim on its course, from the click until the
    /// rename ends however it ends: the mac's <c>FolderRenameRecord</c>.
    /// Keyed by working folder and course code, and seen by every window of
    /// this app. <see cref="IsSwapping"/> turns true once the step's check and
    /// swap begin. Disposing gives the course back; twice is harmless, and an
    /// ended claim never begins its swap.
    /// </summary>
    public sealed class FolderRenameClaim : IDisposable
    {
        internal FolderRenameClaim(string folderPath, string courseCode)
        {
            FolderPath = folderPath;
            CourseCode = courseCode;
        }

        public string FolderPath { get; }
        public string CourseCode { get; }
        internal bool IsSwapping { get; set; }
        /// <summary>Half of a Rename Course's claim (#899 Win-27), not a Rename folder's: chooses the words only.</summary>
        internal bool IsCourseRename { get; init; }

        public void Dispose() => EndFolderRename(this);
    }

    /// <summary>
    /// A Rename Course's claim on its course (#899 Win-27, the mac's pm-5):
    /// TWO Rename folder claims, one under the old code and one under the
    /// new, taken and given back together, both marked swapping from the
    /// start. Reusing the Rename folder's store makes every act that greys
    /// or refuses during a Rename folder do so during a Rename Course, and a
    /// quit wait for it (<see cref="WhenEveryFolderRenameSwapEnds"/>); only
    /// the words are chosen by kind. Disposing gives the course back; twice
    /// is harmless.
    /// </summary>
    public sealed class CourseRenameClaim : IDisposable
    {
        internal CourseRenameClaim(FolderRenameClaim underTheOldCode, FolderRenameClaim underTheNewCode)
        {
            UnderTheOldCode = underTheOldCode;
            UnderTheNewCode = underTheNewCode;
        }

        internal FolderRenameClaim UnderTheOldCode { get; }
        internal FolderRenameClaim UnderTheNewCode { get; }

        public void Dispose() => EndCourseRename(this);
    }

    /// <summary>
    /// Records that a Rename Course has begun, claiming the course under its
    /// old code and its new one in one turn of the gate, and returns the
    /// claim; null, taking nothing, when either code is already claimed by a
    /// rename or a whole-course restore holds either, or once the close has
    /// gone ahead. The mac's <c>beginCourseRename</c> (pm-5).
    /// </summary>
    public static CourseRenameClaim? BeginCourseRename(string folderPath, string oldCode, string newCode)
    {
        CourseRenameClaim claim;
        lock (_gate)
        {
            if (QuitGoingAhead.Shared.HasGoneAhead) return null;
            if (CourseIsRenamingAFolderLocked(folderPath, oldCode) || CourseIsRenamingAFolderLocked(folderPath, newCode)) return null;
            if (CourseIsBeingRestoredLocked(folderPath, oldCode) || CourseIsBeingRestoredLocked(folderPath, newCode)) return null;
            var underTheOldCode = new FolderRenameClaim(folderPath, oldCode) { IsCourseRename = true, IsSwapping = true };
            var underTheNewCode = new FolderRenameClaim(folderPath, newCode) { IsCourseRename = true, IsSwapping = true };
            _folderRenames.Add(underTheOldCode);
            _folderRenames.Add(underTheNewCode);
            claim = new CourseRenameClaim(underTheOldCode, underTheNewCode);
        }
        FolderRenameChanged?.Invoke();
        return claim;
    }

    /// <summary>Gives a Rename Course's claim back under both codes, however the rename ended. Safe to call twice.</summary>
    public static void EndCourseRename(CourseRenameClaim claim)
    {
        bool ended;
        List<TaskCompletionSource> swapsEnded;
        lock (_gate)
        {
            bool endedOld = _folderRenames.Remove(claim.UnderTheOldCode);
            bool endedNew = _folderRenames.Remove(claim.UnderTheNewCode);
            ended = endedOld || endedNew;
            swapsEnded = TakeSwapWaitersIfNoneSwapsLocked();
        }
        CompleteSwapWaiters(swapsEnded);
        if (ended) FolderRenameChanged?.Invoke();
    }

    /// <summary>True while the course, under this code, is held by a Rename Course (not a Rename folder).</summary>
    public static bool CourseIsBeingRenamed(string folderPath, string courseCode)
    {
        lock (_gate)
            return _folderRenames.Any(r => r.IsCourseRename && r.CourseCode == courseCode && WorkingFolder.IsTheSame(r.FolderPath, folderPath));
    }

    /// <summary>
    /// The reason under an item a rename of the course greys, or null when
    /// none holds it: <c>renameCourseUnderWayMenuReason</c> while Rename
    /// Course holds it, else <c>renameFolderUnderWayMenuReason</c>.
    /// </summary>
    public static string? RenameMenuReason(string folderPath, string courseCode)
    {
        if (!CourseIsRenamingAFolder(folderPath, courseCode)) return null;
        return CourseIsBeingRenamed(folderPath, courseCode)
            ? SpecialNames.RenameCourseUnderWayMenuReason
            : SpecialNames.RenameFolderUnderWayMenuReason;
    }

    /// <summary>
    /// True while a LONG change holds the course, in any window (#899 Win-37,
    /// the mac's <c>longChangeIsUnderWay</c>; Round 16 ruling 1): a Rename
    /// folder or a Rename Course of it, a whole-course restore of it from a
    /// backup, or a Rename Unit Word of it (#949 E7). Everything a rename greys reads this, so a restore greys the
    /// same items; quick changes grey nothing.
    /// </summary>
    public static bool LongChangeIsUnderWay(string folderPath, string courseCode) =>
        CourseIsRenamingAFolder(folderPath, courseCode) || CourseIsBeingRestored(folderPath, courseCode)
        || CourseIsRenamingItsUnitWord(folderPath, courseCode);

    /// <summary>
    /// The reason under an item a long change of the course greys, or null
    /// when none holds it, in the mac's order (u7-23: rename, then restore):
    /// <see cref="RenameMenuReason"/>, else
    /// <c>undo.wording.restoreCourseUnderWayMenuReason</c> while the course
    /// is being restored (Round 17), else
    /// <c>undo.wording.unitWordRenameUnderWayMenuReason</c> while its Unit word
    /// is being renamed (#949 E7).
    /// </summary>
    public static string? LongChangeMenuReason(string folderPath, string courseCode)
    {
        if (RenameMenuReason(folderPath, courseCode) is { } renaming) return renaming;
        if (CourseIsBeingRestored(folderPath, courseCode)) return SpecialNames.RestoreCourseUnderWayMenuReason;
        // #949 E7 (the mac's u7-19c, Round 19 number 1): a Rename Unit Word
        // greys what a Rename folder greys, with its own reason, said last.
        if (CourseIsRenamingItsUnitWord(folderPath, courseCode)) return SpecialNames.UnitWordRenameUnderWayMenuReason;
        return null;
    }

    /// <summary>
    /// Why Course Settings' Unit word Rename… is greyed, or null when it is
    /// not (#899 Win-37, Round 23 number 4): while the course is being renamed
    /// (<c>renameCourseUnderWayMenuReason</c>) or restored
    /// (<c>restoreCourseUnderWayMenuReason</c>). A Rename folder keeps its
    /// refusal at the sheet's click, as the mac's does.
    /// </summary>
    public static string? UnitWordRenameWaits(string folderPath, string courseCode)
    {
        if (CourseIsBeingRenamed(folderPath, courseCode)) return SpecialNames.RenameCourseUnderWayMenuReason;
        if (CourseIsBeingRestored(folderPath, courseCode)) return SpecialNames.RestoreCourseUnderWayMenuReason;
        return null;
    }

    /// <summary>
    /// Why the Rename Folder sheet's Rename waits, or null when it does not
    /// (ruling 282.1; the mac's <c>whyAFolderRenameWaits</c>, its words and its
    /// order): a folder of the course or the course itself is being renamed,
    /// the course is being restored, its Unit word is being renamed, or a copy
    /// of it is being saved, by this app or by another program.
    /// </summary>
    public static string? FolderRenameWaits(string folderPath, string courseCode)
    {
        if (FolderRenameRefusal(folderPath, courseCode) is { } renaming) return renaming;
        if (CourseIsBeingRestored(folderPath, courseCode)) return SpecialNames.RestoreCourseUnderWayMenuReason;
        if (CourseIsRenamingItsUnitWord(folderPath, courseCode)) return SpecialNames.UnitWordRenameUnderWayMenuReason;
        bool copying;
        lock (_gate) copying = _copies.Any(copy => IsTheCourse(copy.FolderPath, copy.CourseCode, folderPath, courseCode));
        return copying || Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Copying)
            ? Assist.AssistWording.CourseIsBeingCopiedFromTheMenu(courseCode)
            : null;
    }

    private static readonly List<FolderRenameClaim> _folderRenames = new();

    /// <summary>
    /// Raised, outside the gate, when a Rename folder's claim begins, begins
    /// its swap, or ends (#899 W8b-19b1), and when a whole-course restore
    /// begins or ends (#899 Win-37): each window re-applies what a long
    /// change greys on its own thread. Never raised for a refused claim, a
    /// refused swap, or a second end. Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? FolderRenameChanged;

    /// <summary>
    /// The structural hold a sidebar row's menus read (<c>subjectMenus.situationKeys.structuralHold</c>),
    /// as the mac's <c>SidebarView</c> sets it: a course or section row's is
    /// <see cref="BusyReason"/>; a backup or archived row's is a Rename folder
    /// of the row's course (the mac's <c>restoreOfABackupWaits</c>, less the
    /// copy, which <c>copying</c> carries); an archived row's is
    /// <see cref="RestoreFromArchivedWaits(string, string)"/>.
    /// </summary>
    public static bool StructuralHoldOn(SubjectMenuRules.Row row, string folderPath, string courseCode) =>
        row switch
        {
            SubjectMenuRules.Row.Course or SubjectMenuRules.Row.Section => BusyReason(folderPath, courseCode) is not null,
            SubjectMenuRules.Row.Backup => LongChangeIsUnderWay(folderPath, courseCode),
            SubjectMenuRules.Row.Archived => RestoreFromArchivedWaits(folderPath, courseCode),
            _ => false,
        };

    /// <summary>
    /// The facts Restore in Archived waits for (#1162,
    /// <c>restoreWholeCourse.fromArchivedWaitsCases</c>), since the course that
    /// is there now is replaced: each is something that would refuse it.
    /// </summary>
    internal sealed record RestoreFromArchivedFacts(bool BusyHere = false, bool LongChange = false, bool Undoing = false, bool HeldByASession = false);

    /// <summary>
    /// Whether an archived row is a SECTION whose course is not in the sidebar
    /// (<c>fromArchivedSectionCases</c>, ruling 213 number 1): there is nothing
    /// to put it into, so its Restore is grey at every door.
    /// </summary>
    public static bool ASectionWithoutItsCourse(ArchivedItem item, IEnumerable<Course> courses) =>
        item.SectionNumber is not null && !courses.Any(course => string.Equals(course.Code, item.CourseCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether Restore in Archived is grey, given <paramref name="facts"/>.</summary>
    internal static bool RestoreFromArchivedWaits(RestoreFromArchivedFacts facts) =>
        facts.BusyHere || facts.LongChange || facts.Undoing || facts.HeldByASession;

    /// <summary>Whether Restore in Archived is grey for this course now: the row's, the pane's and the File menu's alike (the mac's <c>restoreFromArchivedWaits</c>).</summary>
    public static bool RestoreFromArchivedWaits(string folderPath, string courseCode) =>
        RestoreFromArchivedWaits(new RestoreFromArchivedFacts(
            BusyHere: IsPreviewingOrPublishing(folderPath, courseCode),
            LongChange: LongChangeIsUnderWay(folderPath, courseCode)
                        || Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Copying),
            Undoing: CourseIsBeingUndone(folderPath, courseCode),
            HeldByASession: AssistHoldRefusal(folderPath, courseCode, StructuralWork.Restore) is not null));

    /// <summary>
    /// The menus' <c>subjectMenus.situationKeys.folderRenameUnderWay</c> for a
    /// sidebar row (#1067), as the mac's <c>SidebarView</c> sets it: a course or
    /// section row reads a Rename folder of its course; a backup or archived
    /// row never does (its course's rename is its <see cref="StructuralHoldOn"/>).
    /// </summary>
    public static bool FolderRenameUnderWayOn(SubjectMenuRules.Row row, string folderPath, string courseCode) =>
        row is SubjectMenuRules.Row.Course or SubjectMenuRules.Row.Section
        && LongChangeIsUnderWay(folderPath, courseCode);

    /// <summary>
    /// The sentence an act on a course is refused with at the click while a
    /// Rename folder of it is under way: <c>undo.wording.renameFolderUnderWay</c>,
    /// <c>{course}</c> filled. The mac's <c>folderRenameIsUnderWay(course:)</c>.
    /// </summary>
    public static string FolderRenameIsUnderWay(string course) =>
        SpecialNames.RenameFolderUnderWay.Replace("{course}", course);

    /// <summary>
    /// Records that a Rename folder of the course has begun and returns its
    /// claim, or null when one is already under way for the course, from any
    /// window: one rename at a time per course folder. The mac's
    /// <c>beginFolderRename</c>.
    /// </summary>
    public static FolderRenameClaim? BeginFolderRename(string folderPath, string courseCode)
    {
        FolderRenameClaim claim;
        lock (_gate)
        {
            if (CourseIsRenamingAFolderLocked(folderPath, courseCode)) return null;
            claim = new FolderRenameClaim(folderPath, courseCode);
            _folderRenames.Add(claim);
        }
        FolderRenameChanged?.Invoke();
        return claim;
    }

    /// <summary>
    /// Records that a rename's check and swap have begun. False, marking
    /// nothing, when the claim is no longer held. The mac's
    /// <c>folderRenameSwapBegins</c>.
    /// </summary>
    public static bool FolderRenameSwapBegins(FolderRenameClaim claim)
    {
        bool began;
        lock (_gate)
        {
            if (!MarkSwappingLocked(claim, out began)) return false;
        }
        if (began) FolderRenameChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// THE swap mark, under <c>_gate</c> (19a2 review 1, LOW 2): false,
    /// marking nothing, when the claim is no longer held; otherwise marks it
    /// swapping, <paramref name="began"/> true the first time.
    /// </summary>
    private static bool MarkSwappingLocked(FolderRenameClaim claim, out bool began)
    {
        began = false;
        if (!_folderRenames.Contains(claim)) return false;
        began = !claim.IsSwapping;
        claim.IsSwapping = true;
        return true;
    }

    /// <summary>
    /// The one place a rename passes from planning to its swap: refused once
    /// the close has gone ahead (THE flag, <see cref="QuitGoingAhead.HasGoneAhead"/>,
    /// #899 W8b-20b2), while a whole-course restore of the same course is
    /// under way in any window, and when the claim is no longer held; refused,
    /// nothing is marked. The mac's <c>FolderRenameRun.swapBegins</c>.
    /// </summary>
    public static bool RenameSwapBegins(FolderRenameClaim claim)
    {
        // The restore check and the swap mark in one turn of the gate, as the
        // mac's are in one main-actor turn (19a1's review, LOW 1): a restore
        // that takes its claim in between can no longer go ahead beside it.
        // THE flag is read in the same entry (#899 W8b-20b2): the close sets
        // it before it asks, under this gate, whether a swap is under way, so
        // a swap either begins before that question (and is waited for) or
        // reads the flag set (and is refused, writing nothing).
        bool swapBegan;
        lock (_gate)
        {
            if (QuitGoingAhead.Shared.HasGoneAhead) return false;
            if (CourseIsBeingRestoredLocked(claim.FolderPath, claim.CourseCode)) return false;
            if (!MarkSwappingLocked(claim, out swapBegan)) return false;
        }
        if (swapBegan) FolderRenameChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// THE halt's decision (#899 W8b-20a2; called only by
    /// <see cref="FolderRenameRun.HaltIfStillPlanning"/>): in ONE entry of
    /// the gate, as <see cref="RenameSwapBegins"/> decides in one, it refuses
    /// a claim whose swap has begun, and otherwise ends the claim (the course
    /// is given back at once) and cancels the plan's token. So a halt lands
    /// either before the swap (the swap is then refused to the ended claim,
    /// and the rename writes nothing) or after it (the halt is refused).
    /// True for a claim already ended: nothing is left to halt.
    /// </summary>
    internal static bool EndFolderRenameIfStillPlanning(FolderRenameClaim claim, CancellationTokenSource halting)
    {
        bool ended;
        lock (_gate)
        {
            if (_folderRenames.Contains(claim) && claim.IsSwapping) return false;
            ended = _folderRenames.Remove(claim);
            halting.Cancel();
        }
        if (ended) FolderRenameChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Whether a rename holding <paramref name="claim"/> may still be halted:
    /// the sheet's Cancel is enabled exactly then (the mac's
    /// <c>canBeHalted</c>). True with no claim or an ended one.
    /// </summary>
    public static bool FolderRenameCanBeHalted(FolderRenameClaim? claim)
    {
        if (claim is null) return true;
        lock (_gate) return !(_folderRenames.Contains(claim) && claim.IsSwapping);
    }

    /// <summary>
    /// Waiting for every swap under way to end (#899 W8b-20b1): completed,
    /// outside the gate, by the claim's end that leaves no swap under way
    /// (the mac's <c>folderRenameSwapWaiters</c>).
    /// </summary>
    private static readonly List<TaskCompletionSource> _swapsEndWaiters = new();

    /// <summary>Whether any rename's swap has begun and not ended, in any window (the mac's <c>anyFolderRenameSwapIsUnderWay</c>).</summary>
    public static bool AnyFolderRenameSwapIsUnderWay()
    {
        lock (_gate) return AnySwapLocked();
    }

    /// <summary>
    /// A task that completes as the last rename whose swap has begun ends:
    /// what a close that went ahead waits on (#899 W8b-20b1; the mac's
    /// <c>waitForEveryFolderRenameSwap</c>). An event, never a poll or a
    /// timed wait; completed already when no swap is under way.
    /// </summary>
    public static Task WhenEveryFolderRenameSwapEnds()
    {
        lock (_gate)
        {
            if (!AnySwapLocked()) return Task.CompletedTask;
            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _swapsEndWaiters.Add(waiter);
            return waiter.Task;
        }
    }

    /// <summary>Under <c>_gate</c>: whether any claim held has begun its swap.</summary>
    private static bool AnySwapLocked()
    {
        foreach (FolderRenameClaim claim in _folderRenames)
        {
            if (claim.IsSwapping) return true;
        }
        return false;
    }

    /// <summary>Under <c>_gate</c>: once no swap is under way, takes every waiter, for completing outside the gate.</summary>
    private static List<TaskCompletionSource> TakeSwapWaitersIfNoneSwapsLocked()
    {
        var waiters = new List<TaskCompletionSource>();
        if (AnySwapLocked()) return waiters;
        waiters.AddRange(_swapsEndWaiters);
        _swapsEndWaiters.Clear();
        return waiters;
    }

    private static void CompleteSwapWaiters(List<TaskCompletionSource> waiters)
    {
        foreach (TaskCompletionSource waiter in waiters) waiter.TrySetResult();
    }

    /// <summary>Records that a rename has ended, however it ended. Safe to call twice. The mac's <c>endFolderRename</c>.</summary>
    public static void EndFolderRename(FolderRenameClaim claim)
    {
        bool ended;
        List<TaskCompletionSource> swapsEnded;
        lock (_gate)
        {
            ended = _folderRenames.Remove(claim);
            swapsEnded = TakeSwapWaitersIfNoneSwapsLocked();
        }
        CompleteSwapWaiters(swapsEnded);
        if (ended) FolderRenameChanged?.Invoke();
    }

    /// <summary>
    /// THE refusal every act on a course says at its click while a Rename
    /// folder of it is under way, in any window (#899 W8b-19a2, the mac's
    /// U4b2-6): <see cref="FolderRenameIsUnderWay"/> for the course, or null
    /// when no rename holds it. Every act asks this one function, never
    /// <see cref="CourseIsRenamingAFolder"/> itself.
    /// </summary>
    public static string? FolderRenameRefusal(string folderPath, string courseCode)
    {
        if (!CourseIsRenamingAFolder(folderPath, courseCode)) return null;
        // A Rename Course says the course's own sentence (#899 Win-27):
        // undo.wording.renameCourseUnderWay, {course} the code asked under.
        if (CourseIsBeingRenamed(folderPath, courseCode)) return SpecialNames.RenameCourseUnderWay.Replace("{course}", courseCode);
        return FolderRenameIsUnderWay(courseCode);
    }

    /// <summary>
    /// What a course's sidebar row says is under way, as its spinner's
    /// accessible name and tooltip, or null when nothing is (#899 W8b-19b3,
    /// the mac's <c>SidebarView.workUnderWay</c>): a Rename folder of the
    /// the mac's <c>SidebarView.workUnderWay</c>, 2604 to 2606): a copy of the
    /// course being saved first (<see cref="SavingACopySidebarRow"/>; 873-9d1),
    /// then a Rename folder of the course,
    /// <c>undo.wording.renameFolderUnderWaySidebarRow</c>. A copy is this
    /// app's own zip of the course (<paramref name="zippingHere"/>: Back Up
    /// Now, a one-section restore's archive, a whole-course restore's archive)
    /// or another program's <c>copy</c> lease, as the mac shows it for every copy.
    /// </summary>
    public static string? WorkUnderWay(string folderPath, string courseCode, bool zippingHere)
    {
        if (zippingHere || Assist.WorkLease.IsHeld(folderPath, courseCode, Assist.WorkLease.Copying)) return SavingACopySidebarRow;
        if (!CourseIsRenamingAFolder(folderPath, courseCode)) return null;
        return CourseIsBeingRenamed(folderPath, courseCode)
            ? SpecialNames.RenameCourseUnderWaySidebarRow
            : SpecialNames.RenameFolderUnderWaySidebarRow;
    }

    /// <summary>
    /// The accessible name and tooltip of a course row's spinner while a copy
    /// of the course is being saved: the mac's literal "Saving a copy"
    /// (<c>mac-app/QuartzTeachers/Views/SidebarView.swift</c> 2606, the first
    /// answer of <c>workUnderWay</c>). Not in the contract yet: the director
    /// carries it there with the next mac piece that touches <c>SidebarView</c>.
    /// </summary>
    public const string SavingACopySidebarRow = "Saving a copy";

    /// <summary>
    /// The accessible name of the Rename sheet's spinner while the rename runs:
    /// <c>undo.wording.renameFolderUnderWaySpinner</c>. The mac's <c>renamingSpinnerLabel</c>.
    /// </summary>
    public static string RenamingSpinnerLabel => SpecialNames.RenameFolderUnderWaySpinner;

    /// <summary>True while a Rename folder of the course is under way, in any window. The mac's <c>courseIsRenamingAFolder</c>.</summary>
    public static bool CourseIsRenamingAFolder(string folderPath, string courseCode)
    {
        lock (_gate) return CourseIsRenamingAFolderLocked(folderPath, courseCode);
    }

    private static bool CourseIsRenamingAFolderLocked(string folderPath, string courseCode) =>
        _folderRenames.Any(r => r.CourseCode == courseCode && WorkingFolder.IsTheSame(r.FolderPath, folderPath));

    /// <summary>True once a rename of the course has begun its check and swap. The mac's <c>folderRenameIsSwapping</c>.</summary>
    public static bool FolderRenameIsSwapping(string folderPath, string courseCode)
    {
        lock (_gate)
            return _folderRenames.Any(r => r.IsSwapping && r.CourseCode == courseCode && WorkingFolder.IsTheSame(r.FolderPath, folderPath));
    }

    // ---- A whole-course restore holds its course (#899 W8b-19a1, mac #909) --

    private static readonly List<PublishRecord> _restores = new();

    /// <summary>
    /// Records that a whole course has started being restored from a backup,
    /// for its whole run: dispose on every exit. The mac's
    /// <c>beginRestore</c> and <c>endRestore</c>.
    /// </summary>
    public static IDisposable BeginRestore(string folderPath, string courseCode)
    {
        var record = new PublishRecord(folderPath, courseCode, 0);
        // Inside the one lock of every removal of a backup (#1063, BackupHolds).
        lock (BackupHolds.Gate)
        {
            lock (_gate) _restores.Add(record);
        }
        // #899 Win-37: each window re-applies what a long change greys, when
        // the restore begins and when it ends, however it ends (the token is
        // disposed on every exit; a second dispose raises nothing).
        FolderRenameChanged?.Invoke();
        return new Token(() =>
        {
            bool ended;
            List<TaskCompletionSource> waiters;
            lock (_gate)
            {
                ended = _restores.Remove(record);
                waiters = TakeRestoreWaitersLocked();
            }
            CompleteSwapWaiters(waiters);
            if (ended) FolderRenameChanged?.Invoke();
        });
    }

    /// <summary>Whoever waits for restores to end: the quit (#1257). Each is completed, outside the gate, as any restore ends, and asks again.</summary>
    private static readonly List<TaskCompletionSource> _restoreEndWaiters = new();

    /// <summary>
    /// Whether a quit waits for the restore of a course, in any window (#1257,
    /// the mac's <c>anyRestoreHoldsAQuit</c>): it runs off the window's thread,
    /// so a close could land in the middle of it. Not while the copy of the
    /// course as it is is being zipped: the quit asks about that copy, as
    /// about any other, and nothing has moved.
    /// </summary>
    public static bool AnyRestoreHoldsAQuit()
    {
        lock (_gate) return AnyRestoreHoldsAQuitLocked();
    }

    /// <summary>The same, of one course: its copy is made, or none was needed, so the quit waits for it and does not ask.</summary>
    public static bool ARestoreHoldsAQuit(string folderPath, string courseCode)
    {
        lock (_gate)
        {
            foreach (PublishRecord restore in _restores)
                if (IsTheCourse(restore.FolderPath, restore.CourseCode, folderPath, courseCode) && HoldsAQuitLocked(restore)) return true;
            return false;
        }
    }

    /// <summary>
    /// Completes once no restore holds a quit: what a close that went ahead
    /// waits on, as <see cref="WhenEveryFolderRenameSwapEnds"/> is for a
    /// rename. An event, never a poll or a timed wait; it asks again after
    /// each end, since another restore may be under way.
    /// </summary>
    public static async Task WhenNoRestoreHoldsAQuit()
    {
        while (true)
        {
            TaskCompletionSource waiter;
            lock (_gate)
            {
                if (!AnyRestoreHoldsAQuitLocked()) return;
                waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _restoreEndWaiters.Add(waiter);
            }
            await waiter.Task;
        }
    }

    private static bool AnyRestoreHoldsAQuitLocked()
    {
        foreach (PublishRecord restore in _restores)
            if (HoldsAQuitLocked(restore)) return true;
        return false;
    }

    private static bool HoldsAQuitLocked(PublishRecord restore)
    {
        foreach (PublishRecord copy in _copies)
            if (IsTheCourse(copy.FolderPath, copy.CourseCode, restore.FolderPath, restore.CourseCode)) return false;
        return true;
    }

    private static List<TaskCompletionSource> TakeRestoreWaitersLocked()
    {
        var waiters = new List<TaskCompletionSource>(_restoreEndWaiters);
        _restoreEndWaiters.Clear();
        return waiters;
    }

    /// <summary>True while a whole course is being restored, in any window: a Rename folder of it may not begin its swap. The mac's <c>courseIsBeingRestored</c>.</summary>
    public static bool CourseIsBeingRestored(string folderPath, string courseCode)
    {
        lock (_gate) return CourseIsBeingRestoredLocked(folderPath, courseCode);
    }

    /// <summary>THE restore question, under <c>_gate</c> (19a2 review 1, LOW 2).</summary>
    private static bool CourseIsBeingRestoredLocked(string folderPath, string courseCode) =>
        _restores.Any(r => r.CourseCode == courseCode && WorkingFolder.IsTheSame(r.FolderPath, folderPath));

    public static void Reset()
    {
        List<TaskCompletionSource> swapsEnded;
        List<TaskCompletionSource> restoresEnded;
        lock (_gate)
        {
            _publishes.Clear(); _planWork.Clear(); _previewBuilds.Clear(); _folderRenames.Clear(); _restores.Clear();
            swapsEnded = TakeSwapWaitersIfNoneSwapsLocked();
            restoresEnded = TakeRestoreWaitersLocked();
        }
        CompleteSwapWaiters(swapsEnded);
        CompleteSwapWaiters(restoresEnded);
        ResetTheUndoHolds();
        PreviewLeases.Reset();
    }
}
