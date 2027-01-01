using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// Every sentence the assistant says to a teacher about deploying, previewing
/// and agreeing to things — matching contracts/assist-wording.json.
/// </summary>
public static partial class AssistWording
{
    // MARK: - Agreeing to something

    /// <summary>
    /// The IMMEDIATE deploy's approval card, said before "Shall I deploy?".
    /// It leads by saying it happens now (#193): the small assistant sent "Deploy
    /// at 6:30 AM" to the immediate deploy 10 trials of 10, and a card naming no
    /// time put nothing in front of the teacher to contradict them.
    /// </summary>
    public const string DeployApproval =
        "This happens now. Students will see what is deployed. Be certain to review changes you have made.";

    /// <summary>The question under the deploy card.</summary>
    public const string DeployQuestion = "Shall I deploy?";

    /// <summary>
    /// The question under a SCHEDULED deploy's card (#260) — it names a moment
    /// that is not now, and the immediate question reads as now.
    /// </summary>
    public const string ScheduleQuestion = "Shall I schedule the deploy?";

    /// <summary>The question under a plan card.</summary>
    public const string PlanQuestion = "Shall I go ahead?";

    /// <summary>What the teacher's own bubble says when they press the deploy card's Go.</summary>
    public const string DeployAccepted = "Deploy";

    /// <summary>The same, for a plan.</summary>
    public const string PlanAccepted = "Go";

    /// <summary>The same, for either card's Cancel.</summary>
    public const string Cancelled = "Cancel";

    /// <summary>A cancelled DEPLOY.</summary>
    public const string DeployWasCancelled = "Deploy cancelled.";

    /// <summary>A cancelled PLAN.</summary>
    public const string PlanWasCancelled = "Left as it was — nothing was changed.";

    // MARK: - Deploying

    // ---- A re-date's reply (#357 / mac #343; class-planning.json ->
    // reDatingASection.reportedCounts). The contract stores the sentences
    // with example numbers; the counts are the classes and the pages they
    // use whose dates were WRITTEN.

    public static string ReDated(int classes, int pages) =>
        $"Re-dated {classes} {(classes == 1 ? "class" : "classes")} and {pages} {(pages == 1 ? "page" : "pages")} they use.";

    public static string ReDatedOnlyPagesTheyUse(int pages) =>
        $"Every class was already on its day, so only the {pages} {(pages == 1 ? "page" : "pages")} they use " +
        $"{(pages == 1 ? "was" : "were")} re-dated.";

    public static string EveryPageIsAlreadyOnItsDay(string course, string section) =>
        $"Every page in {course} Section {section} is already on the day it should be.";

    /// <summary>
    /// Which of the three a re-date that wrote these counts says. Empty when no
    /// date was written and a page was DECLINED: that page is not on its day,
    /// so the sentence naming it is the whole reply (the mac's
    /// <c>sayingWhatWasReDated</c>, <c>anyDeclined</c>; #1118).
    /// </summary>
    internal static string ReDatedSummary(string course, string section, int classes, int pages, bool anyDeclined = false) =>
        classes == 0 && pages == 0 && anyDeclined ? ""
        : classes > 0 ? ReDated(classes, pages)
        : pages > 0 ? ReDatedOnlyPagesTheyUse(pages)
        : EveryPageIsAlreadyOnItsDay(course, section);

    /// <summary>The same in the course's noun: what a club's teacher reads (#1027 review 3, M1).</summary>
    internal static string ReDatedSummary(string course, string section, int classes, int pages, ClassNoun noun,
                                          bool anyDeclined = false) =>
        noun != ClassNoun.Meeting || (classes == 0 && pages == 0)
            ? ReDatedSummary(course, section, classes, pages, anyDeclined)
        : classes > 0 ? ReDatedForAMeeting(classes, pages)
        : ReDatedOnlyPagesTheyUseForAMeeting(pages);

    public static string Deployed(string course, string section) =>
        $"{course} Section {section} is deployed. Students can reach it now.";

    // ---- A windowless deploy or rebuild that met a question (#391 / mac #378)
    // The launchers run --non-interactive with nobody at a window, so a
    // question (a site name, the surname, a token) is refused with exit 3
    // rather than waiting for ever on a terminal nobody reads.

    public static string DeployNeedsAnAnswer(string course, string section) =>
        $"{course} Section {section} needs one answer before it can be deployed from here, so nothing was sent to " +
        "students. Deploy it once from its window in Plantoir, where the question can be answered; after that it can " +
        "be deployed from here.";

    public static string DeployNeedsAnAnswerAt(string course, string section, string destinations) =>
        $"{course} Section {section} was not deployed to {destinations}: it needs one answer there that can only be " +
        "given from its window in Plantoir. Deploy it once from there; after that it can be deployed from here.";


    public static string PreviewBuildNeedsAnAnswer(string course, string section) =>
        $"The preview for {course} Section {section} needs one answer before it can be built from here. Build it " +
        "once from its window in Plantoir, where the question can be answered.";

    /// <summary>#386 / mac #381: a preview of a section this app is deploying.</summary>
    public static string SectionIsBeingDeployed(string course, string section) =>
        $"{course} Section {section} is being deployed right now. Preview it once the deploy has finished.";

    public static string CouldNotBuildBeforeDeploying(string course, string section) =>
        $"{course} Section {section} could not be built, so nothing was sent to students. {WhereTheOutputIs}";

    public static string DeployDidNotFinish(string course, string section) =>
        $"The deploy of {course} Section {section} did not finish. {WhereTheOutputIs}";

    /// <summary>
    /// #467 / mac #439: every leg that ran was refused because a scheduled
    /// deploy's run is still deploying this section. Said instead of "did not
    /// finish" (and, for a refused build leg, instead of "could not be
    /// built"), by the window's assistant and plantoir-mcp's deploy_section.
    /// Named as RUNNING since #835 (Windows #854, #868): a schedule that has
    /// not fired holds nothing.
    /// </summary>
    public static string DeployRefusedWhileALaterDeployWorks(string course, string section) =>
        $"{course} Section {section} is still being deployed by a scheduled deploy that is still running, " +
        "so it was not deployed again. Try again once that deploy has finished.";

    /// <summary>The same refusal when another deploy of the section was in the way (#467 / mac #439).</summary>
    public static string DeployRefusedWhileItsSectionDeploys(string course, string section) =>
        $"{course} Section {section} is already being deployed, so it was not deployed again. " +
        "Try again once that deploy has finished.";

    /// <summary>
    /// The same refusal when another BUILD of the section was in the way (mac
    /// #729, Windows #828): the launcher's <c>buildingDeploy</c> or
    /// <c>buildingBuild</c> line, an assistant's rebuild or one typed at a
    /// command line.
    /// </summary>
    public static string DeployRefusedWhileItsSectionIsBeingBuilt(string course, string section) =>
        $"{course} Section {section} is already being built, so it was not deployed. " +
        "Try again once that build has finished.";

    /// <summary>
    /// Said only when a course has MORE THAN ONE deploy destination
    /// configured and every one of them succeeded — a course with exactly
    /// one destination (the overwhelming majority) always uses
    /// <see cref="Deployed"/> above instead, unchanged, so nothing about a
    /// teacher's experience changes unless they opted into redundancy.
    /// </summary>
    public static string DeployedToMultipleDestinations(string course, string section, int destinationCount) =>
        $"{course} Section {section} is deployed to all {destinationCount} destinations you " +
        "configured. Students can reach it now.";

    /// <summary>
    /// Said when a multi-destination deploy finished with SOME destinations
    /// succeeding and others not. <paramref name="failedDestinations"/> is
    /// already joined into words ("Cloudflare Pages" or "Cloudflare Pages
    /// and your folder") by the caller, which is the one place that knows
    /// the list — this table only ever holds whole sentences, never
    /// list-joining logic.
    /// </summary>
    public static string DeployPartiallySucceeded(string course, string section, string failedDestinations) =>
        $"{course} Section {section} deployed to some of its destinations, but not " +
        $"{failedDestinations}. {WhereTheOutputIs}";

    /// <summary>Said when a multi-destination deploy finished and NONE of its destinations succeeded.</summary>
    public static string DeployToMultipleDestinationsDidNotFinish(string course, string section) =>
        $"The deploy of {course} Section {section} did not finish, on any of its destinations. {WhereTheOutputIs}";

    /// <summary>Where the copy went, after "back up this course".</summary>
    /// <remarks>
    /// Names the FILE and where to find it, not a path. This used to be
    /// "Backed up to courses/_backups/ICS3U/ICS3U_backup_….zip", which is a
    /// location on disk rather than an answer — and rule 1 of CLAUDE.md keeps
    /// the machinery out of what a teacher reads. It became a teacher's
    /// sentence rather than a caller's the day "back up this course" turned
    /// into a fixed phrasing. The contract has pinned these words since the
    /// tool arrived; the mac has always said them.
    /// <para>The backup is named by when it was made, as the Backups list shows
    /// it (ruling 211.23): a small backup reads as its whole twin.</para>
    /// </remarks>
    public static string BackedUpCourse(string course, string fileName) =>
        $"Backed up {course}. The backup made {Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups(fileName).When} is in Backups, and restoring " +
        "from it puts the whole course back as it is right now.";

    /// <summary>
    /// A section could not be put back, because the backup could not be read.
    /// The backup is named by when it was made (ruling 223.3).
    /// </summary>
    public static string BackupCouldNotBeRead(string fileName) =>
        Plantoir.Core.SharedMedia.SharedMediaWording.WithBackup("The backup of {CODE} made {WHEN} could not be read.", fileName);

    /// <summary>
    /// Said instead of the briefing when this section has already had it, in
    /// this conversation.
    /// </summary>
    /// <remarks>
    /// <para><b>Written for the TEACHER, who is who reads it.</b> The sentence
    /// this replaced was addressed to a model — "Don’t repeat it — carry on
    /// with what the teacher asked" — which was harmless only while
    /// <c>explain_publishing</c> was MCP-only and a model was the only caller.
    /// A fixed phrasing ("what does publishing mean?") lets a teacher call it
    /// directly, and a tool result is rendered as an ordinary assistant
    /// bubble: there is no channel here that only a model sees. The mac made
    /// and corrected the same mistake, and the wording is the contract's, so
    /// both apps now say one thing.</para>
    ///
    /// <para>"In this conversation" is the truth on this side too, since
    /// 2026-09-09 — see <c>AssistWorkspace.NoteExplainedThisConversation</c>.
    /// It used to be a file on disk, which made the sentence a lie a month
    /// later and, worse, meant a teacher who ASKED the question got this
    /// instead of an answer.</para>
    /// </remarks>
    public static string PublishingAlreadyExplained(string course, string section) =>
        $"I explained that for {course} Section {section} earlier in this conversation.";

    /// <summary>
    /// What <c>explain_publishing</c> says the first time for a section — to an
    /// outside assistant, and to a teacher who asks "what does publishing mean?"
    /// (#157; GUI-IMPROVEMENTS row 455 is where the mac said it first).
    /// </summary>
    /// <remarks>
    /// <para>This replaced <c>Briefing.Words</c>, this app's own three-paragraph
    /// answer, on 2026-10-01: the two apps said different things to a teacher
    /// asking the same fixed question, and a difference a teacher can see is
    /// matched to the mac rather than ledgered. What was lost, deliberately: the
    /// old answer named where the course deploys. The mac's sentence names no
    /// destination, so it cannot disagree with the one the deploy uses, which is
    /// the risk the old comment was guarding against.</para>
    /// </remarks>
    public const string WhatPublishingMeans =
        "Publishing a page decides whether students can see it in this section's website. " +
        "Deploying sends the whole website out to the web. They are different acts: a page can be " +
        "published for days and still not be online, and deploying puts everything already published " +
        "in front of students straight away. Plantoir opens the preview after a change so the teacher " +
        "can look it over first, which is the safer order.";

    /// <summary>
    /// What <c>list_courses</c> says when the working folder has no courses (#157).
    /// It says what to do next, because a caller that reads "no courses" and
    /// stops leaves the teacher where they started. It replaced "This working
    /// folder has no courses yet." on 2026-10-01.
    /// </summary>
    public const string NoCoursesYet =
        "This working folder has no courses in it yet. Add one in Plantoir, and it will appear here.";

    /// <summary>What hiding pages did (ruling 132): the state they are in now, the word the plan the teacher agreed to uses.</summary>
    public static string PagesAreNowHidden(int count) => count == 1 ? PageIsNowHidden : $"{count} pages are now hidden.";

    /// <summary>The same for one page.</summary>
    public const string PageIsNowHidden = "1 page is now hidden.";

    /// <summary>The section check's answer when no page students can see links to one they cannot (ruling 132).</summary>
    public const string EveryLinkWorks =
        "None of the published pages link to hidden pages, so every link works for students.";

    public static string SectionIsBusy(string course, string section) =>
        $"{course} Section {section} is busy in Plantoir. Wait for that to finish, then deploy.";

    public static string CourseIsBusy(string course) =>
        $"{course} is busy in Plantoir — a preview or a deploy is running. Wait for that to finish, then ask again.";

    // ---- What an OUTSIDE assistant meets (#436, mac #433) -----------------
    // shared-rules.json → workLeases.declining.outsideChanges.whatIsSaid. The
    // mac owns these words; copied, and pinned by ContractTests.

    /// <summary>Anything an outside assistant asked for, held back because a site of the course is being BUILT.</summary>
    public static string CourseIsBeingBuilt(string course) =>
        $"Plantoir is building the {course} website right now, for a preview or a deploy, so nothing was changed. Ask again once it has finished.";

    /// <summary>
    /// A change written (or a rebuild asked for) while a preview is only being
    /// SERVED: never a refusal word — the change succeeded, and the open
    /// preview was left exactly as it was.
    /// </summary>
    public static string ChangesAreSavedPreviewShowsTheOldPages(string course, string section) =>
        $"Your changes to {course} Section {section} are saved. The preview open in Plantoir still shows the pages as they were — press Stop Preview, then Preview, to see them.";

    /// <summary>A change written, and a build of the course started between the check at the door and the write.</summary>
    public static string ChangesAreSavedWhileTheCourseIsBuilt(string course, string section) =>
        $"Your changes to {course} Section {section} are saved. Plantoir is building the {course} website right now; press Preview once that has finished to see them.";

    /// <summary>Appended to an outside deploy's success sentence when a preview of the course was being served ("if": a lease may name no section, and the preview may have ended meanwhile).</summary>
    public static string DeployClosedAnOpenPreview(string course, string section) =>
        $"If a preview of {course} Section {section} was open in Plantoir, deploying closed it — press Preview there to open it again.";

    /// <summary>
    /// "schedule a deploy" with no time (#424): asked, never guessed and never
    /// a deploy now. Windows' own sentence until the mac adopts a key for it
    /// (proposed in bundle A's mac issue); the example it names is one the
    /// deploy-at-a-time family accepts, so typing it back schedules.
    /// </summary>
    public const string ScheduleADeployNeedsATime =
        "What time should this section deploy? Say it with the time, for example “deploy tomorrow at 6:30 am”, and I’ll set it up for you to agree to.";

    // ---- Settler S3's pointer (#440, mac AssistWording.nextClassNeedsItsOwnPhrasing) ----

    /// <summary>
    /// Settler S3's answer in a course whose unit word is "Unit": nothing was
    /// added, and the two sentences that do it — both answered in code. The
    /// days sentence names the course's LATEST unit (the plain next page's),
    /// never a fixed number: "Unit 4" typed back in a Unit 2 course would start
    /// Unit 4 at Day 1 and skip Unit 3. The contract holds the INSTANCE for a
    /// latest unit of 2 (assist-wording.json); <see cref="AssistNextClassUnits.Pointer"/>
    /// picks among the three forms.
    /// </summary>
    public static string NextClassNeedsItsOwnPhrasing(ClassNoun noun, int latestUnit) =>
        $"Nothing was added. I add one {Singular(noun)} at a time, after the last one in your latest unit. " +
        $"To start a new unit, say “Start a new unit”. To add several days to Unit {latestUnit}, " +
        $"say “Add five more days to Unit {latestUnit}”.";

    /// <summary>
    /// S3's answer in a course with its own unit word ("Module"): the quoted
    /// sentences still say "unit", because the cards read the word unit as the
    /// course's own word — and the sentence says so.
    /// </summary>
    public static string NextClassNeedsItsOwnPhrasingInAModuleCourse(string unitWord, ClassNoun noun, int latestUnit)
    {
        string word = unitWord.ToLowerInvariant();
        return $"Nothing was added. I add one {Singular(noun)} at a time, after the last one in your latest {word}. " +
               $"To start a new {word}, say “Start a new unit”. To add several days to {unitWord} {latestUnit}, " +
               $"say “Add five more days to Unit {latestUnit}”, since I read the word unit as {unitWord} here.";
    }

    /// <summary>S3's answer in a numbered course (#274), which has no units: one page at a time.</summary>
    public static string NextClassNeedsItsOwnPhrasingInANumberedCourse(ClassNoun noun) =>
        $"Nothing was added. This course numbers its pages one after another and has no units, so I add one " +
        $"{Singular(noun)} at a time: say “Add the next {Singular(noun)} page” once for each one you want.";

    /// <summary>"class" or "meeting", as the mac's <c>ClassNoun.singular</c>.</summary>
    private static string Singular(ClassNoun noun) => noun == ClassNoun.Meeting ? "meeting" : "class";

    // ---- Both doors hold the course (#468, mac #458) ----------------------
    //
    // Each names the assistant that is working on the course through one slot,
    // filled by OutsideAssistantNaming.Named from the holds' own fifth lines
    // (doorCourseHold.naming, the mac's #783). The in-app window's own server
    // holds the course too, and its cause gets the window's own words
    // (WindowHoldWording, beside WindowServers), never these. The keys keep
    // "Claude" in their names, as the contract's do.

    /// <summary>Under a greyed Revise item while an outside session holds the course.</summary>
    public static string AvailableOnceYouFinishRevisingWithClaude(string assistant) =>
        $"Available once you finish revising with {assistant}";

    /// <summary>The title of the refusal a door gives at click time while the course is held.</summary>
    public static string CourseIsAlreadyBeingRevised(string course) => $"{course} is already being revised.";

    /// <summary>The message under <see cref="CourseIsAlreadyBeingRevised"/> when an outside session holds it.</summary>
    public static string FinishTheClaudeSessionFirst(string assistant) =>
        $"A {assistant} session is working on this course already. Finish that session, then start again here.";

    /// <summary>Rename Course, refused while an outside session holds the course.</summary>
    public static string ClaudeIsRevisingTheCourseRename(string course, string assistant) =>
        $"A {assistant} session is working on {course} right now. Finish that session, then rename.";

    /// <summary>Restoring a backup, refused while an outside session holds the course.</summary>
    public static string ClaudeIsRevisingTheCourseRestore(string course, string assistant) =>
        $"A {assistant} session is working on {course} right now. Finish that session, then restore.";

    /// <summary>Add Section, refused while an outside session holds the course.</summary>
    public static string ClaudeIsRevisingTheCourseAddSection(string course, string assistant) =>
        $"A {assistant} session is working on {course} right now. Finish that session, then add the section.";

    /// <summary>One backup kept among several because an outside session made it (the contract's words; not shown on Windows since Delete Backup asks nothing).</summary>
    public static string BackupKeptForAClaudeSession(string course, string assistant) =>
        $"One of these is kept: a {assistant} session still open on {course} made it.";

    /// <summary>Several kept because an outside session made them (the contract's words; not shown on Windows since Delete Backup asks nothing).</summary>
    public static string BackupsKeptForAClaudeSession(string course, int count, string assistant) =>
        $"{count} of these are kept: a {assistant} session still open on {course} made them.";

    /// <summary>After a delete (or a single Delete Backup) that kept one backup an outside session made.</summary>
    public static string FinishTheClaudeSessionToDeleteItsBackup(string course, string assistant) =>
        $"Finish the {assistant} session working on {course} first. It made this backup, so it was kept.";

    /// <summary>After a delete that kept several backups an outside session made.</summary>
    public static string FinishTheClaudeSessionToDeleteItsBackups(string course, string assistant) =>
        $"Finish the {assistant} session working on {course} first. It made these backups, so they were kept.";

    // ---- A publish that stops part way (#436 item 2, mac #412) ------------

    /// <summary>
    /// A publish (marking pages) that stopped part way. <paramref name="what"/>
    /// is "Unit 1" or "the pages you named".
    /// </summary>
    public static string PublishStoppedPartWay(string what, string problem) =>
        $"Only part of {what} was changed before this stopped: {problem}";

    /// <summary>
    /// What a change of several class pages that stopped part way is called in
    /// <see cref="PublishStoppedPartWay"/> (#1031): the contract's
    /// <c>partWay…</c> keys and their <c>ForAMeeting</c> twins.
    /// </summary>
    public static string PartWay(PartWayWhat what, ClassNoun noun)
    {
        return what switch
        {
            PartWayWhat.TheClassDates => PartWayTheClassDates(noun),
            PartWayWhat.TheClasses => PartWayTheClasses(noun),
            PartWayWhat.TheClassesAndTheCopy => PartWayTheClassesAndTheCopy(noun),
            PartWayWhat.TheCopyOfTheClass => PartWayTheCopyOfTheClass(noun),
            PartWayWhat.TheSectionsClassDates => PartWayTheSectionsClassDates(noun),
            PartWayWhat.TheClassesYouMadeRoomAmong => PartWayTheClassesYouMadeRoomAmong(noun),
            PartWayWhat.TheClassesYouAskedFor => PartWayTheClassesYouAskedFor(noun),
            _ => throw new ArgumentOutOfRangeException(nameof(what), what, null),
        };
    }

    /// <summary>The pointer to Restore Section — said only in Plantoir's OWN assistant window, which has the button.</summary>
    public static string RestoreSectionPutsItBack(string section) =>
        $"A copy from before this conversation changed anything is saved — Restore Section {section} puts the section back.";

    /// <summary>A publish by date with a start and no end, refused.</summary>
    public static string OpenEndedPublishRefused(string day) =>
        $"That asks to publish every class from {day} to the end of the course, which is almost certainly not what was meant. For ONE day's class, use publish_class_on with that date. For a stretch of classes, give both onOrAfter and before. To publish particular pages, name them.";

    /// <summary>
    /// Added after a sentence saying some destinations were not reached, when
    /// the others DID go out, so a teacher is not left thinking nothing happened
    /// (mac #378/#396; Bundle 1 ruling 8 placed it with #400). Its caller is the
    /// "needs an answer at" sentence #391 brings; until then only the contract
    /// walker reads it.
    /// </summary>
    public static string DeployWentOutTo(string destinations) =>
        $"It did go out to {destinations}.";

    /// <summary>
    /// What the WINDOW says when Preview or Deploy is declined because another
    /// program on this computer is building, deploying or previewing the
    /// course (#289, mac #156). An assistant is told <see cref="CourseIsBusy"/>
    /// instead: on Windows both assistants are <c>plantoir-mcp</c>, the process
    /// talking to the program whose course is busy.
    /// </summary>
    public static string CourseIsBeingBuiltElsewhere(string course) =>
        $"{course} is being previewed or deployed somewhere else on this computer right now — by an assistant " +
        "working from another app, another copy of Plantoir, or a scheduled deploy that is running. Both would build the same " +
        "pages in the same place, so doing it here as well would spoil both. Try again once that has finished.";

    /// <summary>The same for a preview, when the other program's lease names the section (#868, mac #835): only this section waits.</summary>
    public static string SectionIsBeingBuiltElsewhere(string course, string section) =>
        $"{course} Section {section} is being previewed or deployed somewhere else on this computer right now — by an assistant " +
        "working from another app, another copy of Plantoir, or a scheduled deploy that is running. Both would build the same " +
        "pages in the same place, so doing it here as well would spoil both. Try again once that has finished.";

    // MARK: - Previewing

    public static string PreviewIsRebuilding(string course, string section) =>
        $"The preview for {course} Section {section} is rebuilding now, and will appear in that section's window when it is ready.";

    public static string BuiltWithNoWindowOpen(string course, string section) =>
        $"Rebuilt the site for {course} Section {section}. Open that section in Plantoir and press Preview to look it over — no window is showing it at the moment.";

    public static string RebuiltForACallerWithNoWindow(string course, string section) =>
        $"Rebuilt the preview for {course} Section {section}. Open that section in Plantoir to look it over.";

    public static string PreviewDidNotBuild(string course, string section) =>
        $"The preview for {course} Section {section} did not finish building. {WhereTheOutputIs}";

    /// <summary>
    /// A preview build that failed, said to a caller that has no window and
    /// so cannot be pointed at the output (#481): an outside assistant over
    /// <c>rebuild_preview</c>, <c>publish_pages</c> or <c>unpublish_pages</c>.
    /// Said when nothing in the output has a plainer reason.
    /// </summary>
    public static string PreviewDidNotBuildForACallerWithNoWindow(string course, string section) =>
        $"The preview for {course} Section {section} did not finish building. Build it once from its window in Plantoir to see what stopped it.";

    /// <summary>
    /// The same failure when <see cref="Plantoir.Core.Scripting.FailureExplainer"/>
    /// recognises its cause; <paramref name="reason"/> is that explanation (#481).
    /// </summary>
    public static string PreviewDidNotBuildBecause(string course, string section, string reason) =>
        $"The preview for {course} Section {section} did not finish building: {reason}";

    // MARK: - Taking something back

    public static string Undid(string whatHappened) =>
        $"Earlier, you {whatHappened}. Then you asked me to undo that, and I have done so.";

    /// <summary>
    /// Said after a section restore that left one shared page's setting as it
    /// was, because its settings have no column-0 place for a new line (#308,
    /// the mac's #182/#186). Past tense and counted, never named.
    /// </summary>
    public static string SharedPageWhoseSettingCouldNotBePutBack(string section) =>
        SharedPagesWhoseSettingsCouldNotBePutBack(1, section);

    /// <summary>The same, for several pages — the mac's one function, split by key here so the walk finds both.</summary>
    public static string SharedPagesWhoseSettingsCouldNotBePutBack(int count, string section) => count == 1
        ? $"One shared page kept the setting it has now for Section {section}: the settings at the top of it are written in a way I can’t add to, so I left that page exactly as it is."
        : $"{count} shared pages kept the settings they have now for Section {section}: the settings at the top of them are written in a way I can’t add to, so I left those pages exactly as they are.";

    // ---- Pages the writer declined (#308, the mac's #186) ------------------

    /// <summary>
    /// Pages a publish or a hide could not write a setting into — their
    /// settings have no column-0 place for a new line — NAMED, on the plan and
    /// in the reply, so "already hidden" or "done" is never said about them.
    /// One page, or several: the mac's one function, two keys so the walk
    /// finds both renderings.
    /// </summary>
    public static string PagesWhoseSettingsCannotBeAddedTo(IReadOnlyList<string> pages) => pages.Count == 1
        ? $"I can’t add to the settings at the top of “{pages[0]}”, so that page stays exactly as it is. Open it in Obsidian to set it there."
        : PagesWhoseSettingsCannotBeAddedToNamingSeveral(pages);

    /// <summary>Several declined pages: three named, then how many more.</summary>
    public static string PagesWhoseSettingsCannotBeAddedToNamingSeveral(IReadOnlyList<string> pages) =>
        $"I can’t add to the settings at the top of {NamedFew(pages)}, so those pages stay exactly as they are. Open them in Obsidian to set them there.";

    /// <summary>
    /// A class page a re-date or a make-room could not give its new date — said
    /// instead of "stays exactly as it is", because by then the page may have
    /// been renamed and moved.
    /// </summary>
    public static string PageWhoseNewDateCouldNotBeSet(string page) =>
        $"I couldn’t set the new date on “{page}”: the settings at the top of it are written in a way I can’t add to. Open it in Obsidian to set the date there.";

    /// <summary>Several pages whose new dates could not be set.</summary>
    public static string PagesWhoseNewDatesCouldNotBeSet(IReadOnlyList<string> pages) => pages.Count == 1
        ? PageWhoseNewDateCouldNotBeSet(pages[0])
        : $"I couldn’t set the new dates on {NamedFew(pages)}: the settings at the top of them are written in a way I can’t add to. Open them in Obsidian to set the dates there.";

    /// <summary>
    /// Pages a make-room could not finish writing (#422) — a rename whose new
    /// name was taken, a save that failed (read-only, open elsewhere). Named by
    /// the name each page has NOW. Proposed from here (#422); the mac adopted
    /// it as <c>wording.pagesAChangeCouldNotFinish</c> (#425) and its words are
    /// the source now: "…before it goes on your website", because publishing
    /// marks a page and what the teacher checks before is the DEPLOY (#436).
    /// </summary>
    public static string PagesAChangeCouldNotFinish(IReadOnlyList<string> pages) => pages.Count == 1
        ? $"I couldn’t finish changing “{pages[0]}”, so look it over in Obsidian before it goes on your website."
        : PagesAChangeCouldNotFinishNamingSeveral(pages);

    /// <summary>The same, for several pages: three named, then how many more.</summary>
    public static string PagesAChangeCouldNotFinishNamingSeveral(IReadOnlyList<string> pages) =>
        $"I couldn’t finish changing {NamedFew(pages)}, so look them over in Obsidian before they go on your website.";

    /// <summary>“a”, “a” and “b”, “a”, “b” and “c”, then “a”, “b”, “c” and 2 more.</summary>
    private static string NamedFew(IReadOnlyList<string> pages, int most = 3) =>
        pages.Count <= most
            ? PublishPlan.Listing(pages)
            : string.Join(", ", pages.Take(most).Select(p => $"“{p}”")) + $" and {pages.Count - most} more";

    // ---- Already in that state (#346, the mac's #174) ----------------------

    public const string AlreadyPublishedOne = "It's already been published.";
    public const string AlreadyHiddenOne = "It's already hidden.";
    public const string AlreadyPublishedSeveral = "They have already been published.";
    public const string AlreadyHiddenSeveral = "They have already been hidden.";
    public static string UnitAlreadyPublished(string unitWord, int unit) => $"{unitWord} {unit} has already been published.";
    public static string UnitAlreadyHidden(string unitWord, int unit) => $"{unitWord} {unit} is already hidden.";

    // ---- Making room (#346, the mac's #185) -------------------------------

    // A page Make Room adds is hidden until the teacher PUBLISHES it, not until
    // it is written (ruling 221.8). The heading over the plan's new pages:
    public const string MakeRoomPlanNewPage = "New, and hidden until you publish it:";
    public const string MakeRoomPlanNewPages = "New, and hidden until you publish them:";

    // The same said once the room is made, before LookTheSectionOverBeforePublishing.
    public const string MadeRoomNewPageIsHidden = "The new page is hidden until you publish it.";
    public const string MadeRoomNewPagesAreHidden = "The new pages are hidden until you publish them.";

    // ---- Adding class pages: a new page is hidden (ruling 222.5) ----------

    /// <summary>The line inside the note every new class page carries.</summary>
    public const string NewClassPageNote = "This page is hidden from students. Write it, then publish it when it is ready.";

    // The plan's line, before the pages are added.
    public const string AddClassesPlanNewPageIsHidden = "It starts hidden, so students do not see it until you publish it.";
    public const string AddClassesPlanNewPagesAreHidden = "They start hidden, so students do not see them until you publish them.";

    // The same, once they are added.
    public const string AddedClassesNewPageIsHidden =
        "It is hidden, so nothing changed on the site. Write it, then publish it when it is ready.";
    public const string AddedClassesNewPagesAreHidden =
        "They are hidden, so nothing changed on the site. Write them, then publish them when they are ready.";

    /// <summary>The make-room reply's last line. Windows said "…before you deploy it." until #346; it says the mac's now.</summary>
    public const string LookTheSectionOverBeforePublishing = "Look the section over in Plantoir before you deploy.";

    public static string UndidPartly(string whatHappened, int leftAlone)
    {
        string pages = leftAlone == 1 ? "one page" : $"{leftAlone} pages";
        return $"Earlier, you {whatHappened}. You have asked me to undo that, and I have put back everything I still recognised — but I left {pages} alone, because they have been edited since.";
    }

    public static string CouldNotUndo(string whatHappened, int leftAlone)
    {
        string pages = leftAlone == 1 ? "that page has" : $"those {leftAlone} pages have";
        return $"Earlier, you {whatHappened}, and you have asked me to undo that — but I have not changed anything, because {pages} been edited since. Putting my old copy back would throw away that newer work.";
    }

    public const string UndoIsStillAvailable =
        "That change is still on the list, so you can ask me to undo it again once you have dealt with the pages I left alone.";

    public const string NothingToUndo =
        "There is nothing on my undo list — I have not changed any pages in this conversation yet. Anything older is in Plantoir's Backups list.";

    // #949 E5: the assistant window's replies to "undo that" and "redo that",
    // which are Edit > Undo and Redo on its working folder (Round 34 number 1,
    // Round 37 numbers 2 and 3). assist-wording.json carries the four and
    // the two Cancel replies below (#1090).

    /// <summary>After "undo that" moved a step; <paramref name="title"/> is the menu's own item title ("Undo Add Section").</summary>
    public static string EditUndoDone(string title) =>
        $"Done: {title}. To put it back, say “redo that” or choose Edit > Redo.";

    /// <summary>After "redo that" moved a step; <paramref name="title"/> is the menu's own item title ("Redo Add Section").</summary>
    public static string EditRedoDone(string title) =>
        $"Done: {title}. To take it back again, say “undo that” or choose Edit > Undo.";

    public const string NothingToUndoInThisWorkingFolder =
        "There is nothing to undo in this working folder right now. Anything older is in Plantoir's Backups list.";

    public const string NothingToRedoInThisWorkingFolder =
        "There is nothing to redo in this working folder right now.";

    /// <summary>Round 37 number 3: Cancel chosen at the Obsidian question after "undo that"; <paramref name="title"/> is the item's title ("Undo Rename Course").</summary>
    public static string EditUndoCancelled(string title) =>
        $"Plantoir did not undo {TheStepIn(title, "Undo ")}, because you chose Cancel.";

    /// <summary>Round 37 number 3: the same after "redo that" ("Redo Rename Course").</summary>
    public static string EditRedoCancelled(string title) =>
        $"Plantoir did not redo {TheStepIn(title, "Redo ")}, because you chose Cancel.";

    private static string TheStepIn(string title, string verb) =>
        title.StartsWith(verb, StringComparison.Ordinal) ? title[verb.Length..] : title;

    public const string ACreatedPageCanBeTakenBack =
        "“Undo that” takes the page away again, as long as you have not written anything in it yet. Once you have, it is yours and I will leave it alone.";

    public const string UndoDoesNotReachTheLiveSite =
        "If you had already deployed this section, undoing it here does not change what students see. Deploy again when you want the live site to match.";

    // MARK: - Curriculum connections (#1070)

    /// <summary>
    /// Asked to add expectations to a class page, or to plan it (ruling 145,
    /// word for word; <c>shared-rules.json</c> → <c>curriculumRules.connectionForms.assistant.onAClassPage</c>).
    /// The same in a club: the sentence is about where connections go, and has
    /// one wording.
    /// </summary>
    public const string CurriculumConnectionsGoOnActivities =
        "Curriculum connections go on the activities a class page links to, not on the class page itself, so nothing was added.";

    // MARK: - Asking for the class dates

    public const string MayIAskForYourDates = "May I ask you for your class dates?";

    /// <summary>The dates card's button that opens Class Dates (#987, D9; the mac's giveDatesButton): it was "Enter Class Dates" here, "Yes" on the mac.</summary>
    public const string GiveDatesButton = "Add Dates…";

    /// <summary>The dates card's decline (#987 review; the mac's declineDatesButton): "Not Now", the title on offers Plantoir raised by itself.</summary>
    public const string DeclineDatesButton = "Not Now";

    public const string DatesNotGivenYet =
        "Right you are. I will not be able to date new classes until I have them — say “I have a revised list of class dates” whenever you would like to give them.";

    // MARK: - Rolling a section over to a new year

    /// <summary>The question a rollover asks, and the only one it asks.</summary>
    /// <remarks>
    /// Neither answer is guessed, which is the whole decision (Russell,
    /// 2026-09-08). A teacher who keeps one address across years has every
    /// link anybody saved still working; a teacher who starts fresh leaves
    /// last year's site up for last year's students. Both are ordinary things
    /// to want, and the sentence says nothing about which is better.
    /// </remarks>
    public const string RolloverWebsiteQuestion =
        "Which address should the new class use?";

    /// <summary>The same question in a club (ruling 201): <see cref="RollOverWords.WebsiteQuestion"/> chooses.</summary>
    public const string RolloverWebsiteQuestionForAMeeting =
        "Which address should the new club use?";

    /// <summary>
    /// The sentence that means "roll over, and start a new website".
    /// </summary>
    /// <remarks>
    /// Named rather than typed, because the assistant's own reply offers it
    /// back to the teacher word for word — a phrasing a teacher is TOLD to say
    /// and a phrasing <see cref="AssistCardCommand"/> accepts must be the same
    /// string, or the feature invites a sentence it then does not understand.
    /// </remarks>
    public const string RolloverSayToStartANewWebsite =
        "roll this section over onto a new website";

    /// <summary>The sentence that means "roll over, and keep last year's website".</summary>
    public const string RolloverSayToKeepTheSameWebsite =
        "roll this section over, keeping the same website";

    /// <summary>The sentence every new-website reply begins with.</summary>
    /// <remarks>
    /// Named so a contract case can assert it whichever way the reply ends.
    /// </remarks>
    public const string RolloverIsOnANewWebsite =
        "This section is no longer tied to the old website.";

    /// <summary>Confirming a new website, when the section had one to be cut loose from. It names no file (ruling 189), so <paramref name="keptAs"/> is not said.</summary>
    public static string RolloverStartedANewWebsite(string keptAs) =>
        RolloverIsOnANewWebsite + " Plantoir keeps the old website's details" +
        ", so you can go back to it. The next time you deploy this section, Plantoir will ask " +
        "what to call the new website.";

    /// <summary>Confirming a new website for a section that had never been deployed.</summary>
    public const string RolloverHadNoWebsiteYet =
        "This section had not been deployed anywhere yet, so there was no website to move away " +
        "from. The first time you deploy it, Plantoir will ask what to call it.";

    /// <summary>Confirming the same website.</summary>
    public const string RolloverKeptTheSameWebsite =
        "This section still deploys to the old website, so every link anybody " +
        "saved keeps working. Nothing goes out until you deploy.";

    /// <summary>What a teacher is told when the question was never answered.</summary>
    /// <remarks>
    /// The honest half of the feature, and the reason it is a sentence rather
    /// than silence. The re-dating has already happened by the time the
    /// question appears, so an offer a teacher ignores — or one that cannot
    /// appear at all, which is every request arriving over MCP — must not
    /// leave them believing the website was dealt with.
    /// </remarks>
    public const string RolloverWebsiteNotDecided =
        "I have not changed which website this section deploys to — deploying it will still " +
        "go to the old website. Ask me to roll it over again if you would like to choose.";

    /// <summary>
    /// The reply when a new address needs a word and none that can be used was
    /// given (#915, ruling 209.5): this and the next two, a paragraph each.
    /// </summary>
    public static string RolloverNeedsAWord(string example) =>
        $"The new website needs a short word to tell it from the old one, such as \u201c{example}\u201d.";

    /// <summary>The second paragraph: the sentence the built-in window reads the word from.</summary>
    public static string RolloverSayTheWord(string example) =>
        $"To choose it, say \u201c{RolloverSayToStartANewWebsite}, {example}\u201d.";

    /// <summary>The third paragraph.</summary>
    public const string RolloverUntilAWordIsChosen =
        "Until then, this section still deploys to the old website.";

    /// <summary>A destination that could not be released, so the section is still pinned to it.</summary>
    /// <remarks>
    /// Its own sentence because the alternative said the opposite. A marker
    /// that exists and cannot be moved used to produce the same empty result
    /// as one that was never there, so a teacher was told "this section had
    /// not been deployed anywhere yet" about a section that is still
    /// deploying over last year's site — a lie about the one fact this whole
    /// feature turns on. It names no file (ruling 189), so
    /// <paramref name="stillPinned"/> is not said.
    /// </remarks>
    public static string RolloverCouldNotStartANewWebsite(string stillPinned) =>
        "I could not start a new website for this section, so deploying it will still " +
        "replace the old website. Ask me to try again in a moment.";

    /// <summary>
    /// A website record that exists and could not be READ, so whether the
    /// section is still tied to last year's website cannot be told (#899
    /// night-2w; Russell's words of 2026-12-12, round 5 Q-N2). Without the
    /// file's name, so it is the same for every destination.
    /// </summary>
    public const string RolloverCouldNotTell =
        "I could not read the file that records which website this section deploys to, so I could not tell " +
        "whether the section is still tied to the old website. Nothing about its website was changed.\n\n" +
        "Wait for the working folder to finish syncing, then ask me again to roll the section over and start a new website.";

    /// <summary>
    /// Added when releasing a website turned off a deploy that was set to
    /// happen on its own.
    /// </summary>
    /// <remarks>
    /// A section cut loose has no agreed website, and a scheduled run has
    /// nobody to ask, so it would silently create a website nobody named while
    /// the address students actually read stopped updating.
    /// </remarks>
    public const string RolloverTurnedOffTheScheduledPublish =
        "This section was set to deploy on its own. Starting a new website turned that off — " +
        "set it again from the section's menu once you have deployed the new website for the " +
        "first time.";

    /// <summary>When turning that scheduled deploy off did NOT work.</summary>
    /// <remarks>
    /// The dangerous state, and so the one that must not be described by the
    /// sentence above. A deploy still set to run has nobody to ask what the
    /// new website should be called, so it would go ahead and make one — the
    /// exact outcome turning it off exists to prevent.
    /// </remarks>
    public const string RolloverCouldNotTurnOffTheScheduledPublish =
        "This section was also set to deploy on its own, and Plantoir could not turn that off. " +
        "It may still try to deploy, and it has no way to ask what the new website should be " +
        "called — turn it off from the section's menu.";

    // MARK: - Class planning (hoisted 2026-09-30, #157)
    //
    // Sentences this app already said inline, word for word as the contract
    // has them, moved here under their contract key so the walker compares
    // them. Nothing a teacher reads changed. Dates are handed in already
    // formatted, exactly as the call sites formatted them before.

    public const string EveryDateIsSpokenFor =
        "Every recorded date is spoken for, so another class cannot be dated until more dates are recorded.";

    public static string MovedToLaterDays(int moved) => $"Moved to later class days — {moved}:";

    public static string MovesAndBecomesADraft(string page, string day) =>
        $"“{page}” moves to {day} and is hidden from students because it has no class date.";

    public static string PublishedTheClassOn(string day) => $"Published the class on {day}.";

    /// <summary>
    /// The same line when a day has more than one class (ruling 223.13).
    /// <paramref name="count"/> is how many of them this answer published; for
    /// one, or none (only a page they link to needed it), today's sentence stays.
    /// </summary>
    public static string PublishedTheClassesOn(int count, string day) =>
        count < 2 ? PublishedTheClassOn(day) : $"Published the {count} classes on {day}.";

    public static string ReDatingOntoTheDatesOnFile(string course, string section) =>
        $"{course} Section {section}: re-dating onto the class dates on file.";

    /// <summary>The same line when a timetable came with the call (ruling 350.4).</summary>
    public static string ReDatingOntoTheNewTimetable(string course, string section) =>
        $"{course} Section {section}: re-dating onto the dates in the new timetable.";

    /// <summary>What becomes of the dates on file when a timetable came with the call.</summary>
    public const string ReDatingReplacesTheDatesOnFile = "They would replace the class dates on file.";

    /// <summary>The same for a section with no dates on file yet (ruling 352.1).</summary>
    public const string ReDatingBecomesTheDatesOnFile = "They would become the class dates on file.";

    /// <summary>What "undo that" does not bring back after that re-date.</summary>
    public const string ReDatingUndoLeavesTheDatesOnFile =
        "“Undo that” would put the pages back, but not the class dates. You can change those with Classes ▸ Class Dates…";

    /// <summary>The same when the section also rolls over to a new website, which "undo that" takes back first.</summary>
    public const string ReDatingUndoTwiceLeavesTheDatesOnFile =
        "“Undo that”, said twice, would put the website and the pages back, but not the class dates. You can change those with Classes ▸ Class Dates…";

    public static string TheNextWouldFallOn(string day, string dayName) =>
        $"The next class would fall on {day} ({dayName}).";

    // MARK: - The walk stops at a class page (#203 / #342, mac #173 / #201)

    /// <summary>
    /// One linked class a PUBLISH stopped at, said on the plan and in the
    /// reply, and only about a class students cannot certainly see already:
    /// "publish it when you get to that class" is false about a published one.
    /// </summary>
    public static string LinkedClassWasLeftAlone(IReadOnlyList<string> classes) =>
        $"{PublishPlan.Listing(classes)} is a class of its own, so it stays as it is \u2014 publish it when you get to that class.";

    /// <summary>Several linked classes a publish stopped at. Two keys for one function: one rendering cannot show both branches.</summary>
    public static string LinkedClassesWereLeftAlone(IReadOnlyList<string> classes) =>
        $"{PublishPlan.Listing(classes)} are classes of their own, so they stay as they are \u2014 publish each one when you get to it.";

    /// <summary>
    /// A linked class an UNPUBLISH left visible, under "N linked page(s) stay
    /// visible:". Only for a class students can see; a hidden linked class is
    /// not mentioned.
    /// </summary>
    public static string LinkedClassStaysVisible(string page) =>
        $"\u201c{page}\u201d stays published, because it is a class of its own.";

    // MARK: - What a page links to (#305 / mac #167)

    /// <summary>The heading over the list of links, said only when there is a list.</summary>
    public static string PageLinksTo(string page) => $"\u201c{page}\u201d links to:";

    /// <summary>Nothing to list.</summary>
    public static string PageLinksToNothing(string page) => $"\u201c{page}\u201d doesn\u2019t link to any other page.";

    /// <summary>After a linked page students cannot see.</summary>
    public const string LinkedPageIsADraft = "hidden, so students can\u2019t open it yet";

    /// <summary>After a link that leads nowhere, shown as the teacher wrote it.</summary>
    public const string LinkedPageIsMissing = "no page is called this, so the link leads nowhere";

    /// <summary>More than one page shows that title: never a guess. Followed by where each one is.</summary>
    public static string MorePagesThanOneAreCalled(string course, string section, string page) =>
        $"More than one page in {course} Section {section} is called \u201c{page}\u201d, so I haven\u2019t chosen one. " +
        "Ask again using the name at the end of one of these:";

    /// <summary>The page was found and could not be opened.</summary>
    public static string PageCouldNotBeRead(string page) =>
        $"\u201c{page}\u201d could not be opened, so I can\u2019t say what it links to.";

    // MARK: - A page list that names no page (#352 / mac #197)

    /// <summary>
    /// A publish whose page list was nothing but a word meaning every page
    /// ("all", "everything" …) and no dates. <paramref name="example"/> is
    /// something the teacher can type next — "Publish Unit 3".
    /// </summary>
    public static string EveryPageIsNotAPageToPublish(string example) =>
        $"Nothing was published, because I need to know which pages. Say which ones — for example “{example}”.";

    /// <summary>The hiding half of <see cref="EveryPageIsNotAPageToPublish"/>.</summary>
    public static string EveryPageIsNotAPageToHide(string example) =>
        $"Nothing was hidden, because I need to know which pages. Say which ones — for example “{example}”.";

    /// <summary>The one name given matched no page. The teacher's sentence, not the model's "use list_pages".</summary>
    public static string NoPageCalled(string course, string section, string page) =>
        $"No page in {course} Section {section} is called “{page}”. Check the name as the sidebar shows it and ask again.";

    /// <summary>
    /// Two or more names, none of which matched. <paramref name="pages"/> is
    /// already joined with "or" — "is called “a” and “b”" would say one page
    /// has two names.
    /// </summary>
    public static string NoPagesCalled(string course, string section, string pages) =>
        $"No page in {course} Section {section} is called {pages}. Check the names as the sidebar shows them and ask again.";

    /// <summary>“a” or “b”, “a”, “b” or “c”.</summary>
    internal static string ListingEither(IReadOnlyList<string> names)
    {
        var quoted = names.Select(name => $"“{name}”").ToList();
        return quoted.Count <= 1
            ? string.Concat(quoted)
            : string.Join(", ", quoted.Take(quoted.Count - 1)) + " or " + quoted[^1];
    }
    // MARK: - The assistant's copy of a course (#360, mac #351)

    /// <summary>Said while the conversation's first copy of the course is being zipped.</summary>
    public static string BackingUpFirst(string course) =>
        $"Saving a copy of {course} first, so this can be undone — a course with lots of pictures can take a minute.";

    /// <summary>Another program is zipping a copy of the course, so a build or deploy waits.</summary>
    public static string CourseIsBeingCopied(string course) =>
        $"A copy of {course} is being saved in Plantoir. Wait for that to finish, then ask again.";

    /// <summary>The plan no longer fits once the copy was saved, so nothing was changed.</summary>
    public static string ChangedWhileSavingACopy(string course, string section) =>
        $"Nothing was changed: {course} Section {section} changed while a copy of it was being saved, so what I worked out no longer fits. Ask again and I’ll work it out afresh.";

    // MARK: - Getting a section ready for the start of the year (#355, mac #96)

    /// <summary>The fresh backup for the act could not be made, so nothing was written.</summary>
    public static string StartOfYearNeedsABackup(string course) =>
        $"Nothing was changed. Plantoir could not save a copy of {course} first, and this change is too large to make without one.";

    /// <summary>The write was called without the plan's code; the plan follows.</summary>
    public static string StartOfYearNeedsItsPlan(string course, string section) =>
        $"Nothing was changed. Getting {course} Section {section} ready for the start of the year needs the code from its plan. Show the teacher the plan below, and when they agree, call prepare_for_start_of_year again with its code.";

    /// <summary>The code no longer fits the section as it stands; the current plan follows.</summary>
    public static string StartOfYearPlanHasChanged(string course, string section) =>
        $"Nothing was changed. {course} Section {section} is not what that plan described any more, so its code no longer fits. Show the teacher the plan below, which is how things stand now, and pass its code when they agree.";

    // MARK: - The How I Teach page (#340, mac #209)

    public static string HowITeachAlreadyWritten(string course) =>
        $"Nothing was saved: {course} already has a How I Teach page, and a teacher's own page is never replaced without their agreement. Use plan_write_how_i_teach, show the teacher what it says, and pass the mark it gives as replacing only if they agree to replace their page.";

    /// <summary>The answer when another program saved the page in the same instant (#1068), in place of <see cref="HowITeachSaved"/>.</summary>
    public const string HowITeachAnotherChange =
        "Another change reached the How I Teach page as it was saved. The page holds the new text. The likely cause is Obsidian, or a sync service. Open the page in Obsidian to check it.";

    public static string HowITeachBriefing(string course) =>
        $"These courses have a How I Teach page — the teacher's own account of how the course is taught. Read it with read_how_i_teach before drafting or revising anything in that course, and keep to it:\n  {course}";

    public const string HowITeachCarriesNoSettings =
        "Nothing was saved: pass the page's words only, without a --- settings block at the top. Plantoir writes the page's settings itself.";

    public static string HowITeachChangedSincePlanned(string course) =>
        $"Nothing was saved: the How I Teach page for {course} is not the one that was planned — it has changed since, or that is not its mark. Plan again with plan_write_how_i_teach and show the teacher before replacing it.";

    public static string HowITeachCutShort(string course, string path) =>
        $"The How I Teach page for {course} is longer than one answer can carry, so it stops here. The rest is in {path} — read it with your own tools.";

    /// <summary>Read by the model alone, in a club: the last line of its instructions (#1041).</summary>
    public const string InstructionsSayMeeting =
        "In this course a class is called a meeting. When you write to the teacher, say \"meeting\" and \"meetings\", never \"class\" or \"classes\".";

    public const string HowITeachDraftingBrief =
        "If you offer to draft it: offer first, and draft only if the teacher says yes. Before drafting, read the course's own pages with the plantoir tools — the section's landing page, class pages from at least two different units, and a few of its warm-ups, tasks and discussions where there are any; if a course kept for reference has the same code, read that too. Write in the teacher's own first person. Say what the pages SHOW — how a class is shaped, whether ideas are explored before they are named, how practice and feedback work, the kinds of page that keep coming back and what each is for, and how the pages speak to students — and never invent what they do not show. Aim for 200 to 500 words. Show the teacher the whole draft and change it until they agree. Then save it with plan_write_how_i_teach and write_how_i_teach, never with your own file tools, so it is kept off the website, backed up first and can be undone.";

    public static string HowITeachEmpty(string course) =>
        $"{course}’s How I Teach page has been started but has nothing written in it yet, so there is nothing to keep to. The teacher can write it in Obsidian, or you can offer to draft one; saving a draft fills the empty page, and needs no replacing mark.";

    public static string HowITeachIsNeverPublished(string course) =>
        $"The How I Teach page for {course} is never put on the website — it is for you and your assistant. To share something like it with students, make a page with a different name.";

    public const string HowITeachListedAsNotWritten =
        "  How I Teach page: not written yet";

    public const string HowITeachListedAsWritten =
        "  How I Teach page: yes";

    public static string HowITeachMissing(string course) =>
        $"{course} has no How I Teach page yet. It would be a page named exactly “How I Teach”, at the top of the {course} course folder beside its other pages — only a page with exactly that name, in exactly that place, is kept off the website. The teacher can write it there in Obsidian, or you can offer to draft one.";

    public const string HowITeachNeedsWords =
        "Nothing was saved: the page's text is empty. Pass the words of the page as text.";

    /// <summary>Follows <see cref="HowITeachAnotherChange"/> when the two versions differ.</summary>
    public static string HowITeachOtherVersionKept(string kept) => $"The other version is kept beside it as {kept}.";

    public static string HowITeachPlanCreates(string course, string path) =>
        $"This would save a new How I Teach page for {course} at {path}, set so it is never put on the website. Show the teacher the whole text and wait for them to agree before calling write_how_i_teach.";

    public static string HowITeachPlanReplaces(string course, string path, string words, string changed, string mark) =>
        $"{course} already has a How I Teach page, at {path} ({words} words, last changed {changed}). Saving would REPLACE what it says; any settings at its top are kept. Show the teacher the whole new text, tell them it replaces the page they have, and only if they agree call write_how_i_teach with replacing: “{mark}”.";

    public static string HowITeachRead(string course, string text) =>
        $"Here is the How I Teach page for {course}: the teacher's own account of how this course is taught. Keep to it in anything you draft or revise for {course}. It is never put on the website.\n\n{text}";

    public static string HowITeachSaved(string course) =>
        $"Saved the How I Teach page for {course}. It’s in the course folder beside your other pages, so you can change it in Obsidian any time. It’s never put on your website.";

    public const string HowITeachTooLong =
        "Nothing was saved: that is longer than a How I Teach page can be (8000 characters). Make it shorter and show the teacher again.";
    // MARK: - A reply that cannot be acted on (#196)

    /// <summary>
    /// The engine stopped the reply part way, or its arguments could not be
    /// read. Nothing ran. Names no limit (rule 1); the advice addresses the
    /// cause.
    /// </summary>
    public const string AnswerWasCutOff =
        "I didn't get to the end of that, so I haven't changed anything. " +
        "Ask me again — a shorter sentence, or fewer pages at a time.";

    /// <summary>
    /// A finished reply named a tool and wrote NOTHING for it, and the tool
    /// needs more than the window supplies (#262). Nothing ran.
    /// </summary>
    public const string AnswerLeftOutWhatItWasFor =
        "I did not work out which pages, day or time you meant, so nothing was done. Please ask me again.";

    /// <summary>
    /// A call over MCP named no course — missing or blank (#262) — rather than
    /// "There is no course called “”".
    /// </summary>
    public const string NoCourseNamed = "No course was named, so nothing was done.";

    /// <summary>
    /// A call over MCP named no section, for a course with more than one
    /// (#885, the mac's #865). <paramref name="sections"/> is the phrase
    /// "Sections 1 and 2" or "Sections 1, 2 and 3". Said by
    /// <c>plantoir-mcp</c>'s call filter (<c>MissingArguments</c>) in place of
    /// the SDK's "An error occurred invoking …", which named nothing.
    /// </summary>
    public static string NoSectionNamed(string course, string sections) =>
        $"No section was named. {course} has {sections}; say which one.";

    /// <summary>A call over MCP named no section, for a course that has none (#885, the mac's #865).</summary>
    public static string NoSectionNamedAndNoSections(string course) =>
        $"No section was named, and {course} has no sections.";

    /// <summary><c>add_classes</c> or its plan with no unit (#885, the mac's #865).</summary>
    public const string AddClassesNeedsAUnit =
        "No unit was named. Which unit should the class pages be added to? Give its number, for example 4.";

    /// <summary><c>add_classes</c> or its plan with no count (#885, the mac's #865).</summary>
    public const string AddClassesNeedsACount = "No number of class pages was given. How many should be added?";

    /// <summary>
    /// The model answered with the teacher's own request (#217). Deliberately
    /// GENERAL: the guard fires on any request answered in plain words, so
    /// advice about pages or verbs would be false for a whole class of them.
    /// </summary>
    public const string DidNotFollowThat =
        "I didn't follow that, so I haven't changed anything. Try saying it again in different words.";

    /// <summary>
    /// The turn asked the model <c>shared-rules.json</c> → <c>assistantLapLimit</c>
    /// → <c>mostModelRequestsPerTurn</c> times and had not finished (#720, the
    /// mac's #689). "Nothing was changed" is true because every write ends
    /// the turn (<c>AssistToolRunner.WriteTools</c>, pinned by
    /// <c>AssistLapCapTests</c>), so only reads came before a lap. Names no
    /// number: a teacher cannot act on a limit they cannot see.
    /// </summary>
    public const string WentRoundWithoutFinishing =
        "I've gone round several times without finishing, so nothing was changed. Tell me what you'd like me to do next.";

    /// <summary>
    /// Said on the scheduled card, the schedule dialog and the tool's result
    /// when the section already has a deploy set (#261). <paramref name="moment"/>
    /// is written the way the card writes its own.
    /// </summary>
    public static string ScheduleReplaces(string moment) => $"This replaces the deploy already set for {moment}.";

    // MARK: - A time asked about, or spelled for the teacher (#281, #288)

    /// <summary>"deploy at 6:30": morning or evening? Nothing is set; the two sentences named are ones the family accepts.</summary>
    public static string MorningOrEvening(AssistTimeQuestion question) =>
        $"Is that {question.Clock} in the morning or in the evening? Nothing is set yet. " +
        $"Say “{question.SayMorning}” or “{question.SayEvening}”.";

    /// <summary>
    /// A time the family can read but does not set, answered with the one
    /// sentence to type — naming the teacher's own spelling, or, when only a
    /// comma stands in the way, saying so.
    /// </summary>
    public static string SayTheTimeAs(AssistTimeRespelling respelling) =>
        respelling.CommaIsTheOnlyDifference
            ? SayTheTimeAsWithoutTheComma(respelling.Say)
            : $"To set a deploy for “{respelling.Written}”, say it as “{respelling.Say}”. Nothing is set yet.";

    /// <summary>The spelling reply when a comma is all that stands in the way.</summary>
    public static string SayTheTimeAsWithoutTheComma(string say) =>
        $"To set that deploy, say it as “{say}”, without the comma. Nothing is set yet.";

    // MARK: - A call the model made for another course (#180)

    /// <summary>
    /// The model named a course that IS in this working folder but is not
    /// this window's. Nothing ran. <paramref name="otherCourse"/> is spelled
    /// the way the working folder spells it, never the way the model wrote
    /// it — a teacher told to open "mcv4u" is sent looking for something
    /// their sidebar does not show.
    /// </summary>
    public static string AskedAboutAnotherCourse(string course, string otherCourse) =>
        $"This window is for {course}, so nothing was done for {otherCourse}. " +
        $"Open {otherCourse}'s section in Plantoir and ask me there.";

    /// <summary>
    /// The model named a course KEPT FOR REFERENCE (#241). The local assistant
    /// is never offered on one, so the #180 sentence's "open that course and
    /// ask me there" would be advice nobody can follow; this says what the
    /// course is instead.
    /// </summary>
    public static string AskedAboutAReferenceCourse(string course, string otherCourse) =>
        $"{otherCourse} is kept for reference, so I can't work in it. This window is for {course}.";

    /// <summary>
    /// A deploy of a course kept for reference, refused at the door before
    /// anything is stopped, built or uploaded (#241). The same words as
    /// <c>referenceCourses.refusal.sentence</c>.
    /// </summary>
    public static string DeployRefusedForAReferenceCourse(string course) =>
        $"{course} is kept for reference, so it is never deployed. Deploy the course you are teaching instead.";

    /// <summary>
    /// The model named a code that is no course in this working folder — a
    /// typo, or one it invented. Deliberately gives no "open it" advice:
    /// there is nothing to open.
    /// </summary>
    public static string AskedAboutACourseThatIsNotHere(string course, string otherCourse) =>
        $"There is no course called {otherCourse} in this working folder, so nothing was done. " +
        $"This window is for {course}.";

    // MARK: - Shared fragments

    public const string WhereTheOutputIs = "The output is in that section's window in Plantoir.";

    public const string NothingToDo = "I am not sure what to do with that.";

    // MARK: - Help ▸ Publishing and Deploying (#488; the mac's #457 batch B)

    /// <summary>The Help menu item's title; it opens Help's own page (#991).</summary>
    public const string PublishingAndDeployingTitle = "Publishing and Deploying";

    // MARK: - Open in Obsidian from the assistant (#690; the mac's #610)

    /// <summary>The section window's Open in Obsidian opened the page its preview shows; <paramref name="page"/> is its name.</summary>
    public static string OpenedThePageInObsidian(string page) =>
        $"Opened {page} in Obsidian.";

    /// <summary>The press went ahead with no preview page on screen, so it opened the section as before.</summary>
    public static string OpenedTheSectionNoPageShowing(string course, string section) =>
        $"No page of the preview was showing, so Obsidian opened {course} Section {section} instead.";

    /// <summary>The page on screen could not be matched to one of the course's files (any other fallback).</summary>
    public static string OpenedTheSectionPageNotFound(string course, string section) =>
        $"Obsidian opened {course} Section {section}, because the page on screen could not be matched to one of the course's own pages.";

    /// <summary>A question (the add-ons offer, the reopen question, a reference course's note, another dialog) is up in the window first.</summary>
    public static string ObsidianOpensAfterTheQuestion(string course, string section) =>
        $"There is a question waiting in the {course} Section {section} window. Obsidian opens once you have answered it.";

    /// <summary>The press was turned away: the course is still being opened (its add-ons scan is running).</summary>
    public static string ObsidianIsAlreadyOpening(string course) =>
        $"Obsidian is already opening {course}. It will be on screen in a moment.";

    /// <summary>
    /// The contract's <c>obsidianIsNotOnThisMachine</c> as the contract writes
    /// it, <c>{machine}</c> and all (mac #698; <c>specialNames.platformWording.machine.usedIn</c>).
    /// </summary>
    private const string ObsidianIsNotOnThisMachineContract =
        "Obsidian is not on this {machine}, so there is nothing to open the page in. Install it from obsidian.md, then ask again.";

    /// <summary>
    /// Obsidian is not installed, so the window's button is greyed out and the
    /// verb refuses rather than pressing it. The computer is named with
    /// <see cref="Plantoir.Core.Models.MachineWord"/>'s "PC" (#720, the mac's #698).
    /// A method, not a field: the contract carries the placeholder, and
    /// <c>ContractTests</c> compares string fields verbatim.
    /// </summary>
    public static string ObsidianIsNotOnThisMachine() =>
        Plantoir.Core.Models.MachineWord.Fill(ObsidianIsNotOnThisMachineContract);

    /// <summary>
    /// The press went ahead but failed before Obsidian was handed anything
    /// (the add-ons scan, the add-ons pass or the open threw): nothing was
    /// opened, and the teacher is sent to the section's own button (#720, the mac's #698).
    /// </summary>
    public static string OpenInObsidianDidNotOpen(string course, string section) =>
        $"Something went wrong before Obsidian could open {course} Section {section}, so nothing was opened. Press Open in Obsidian in that section's window to try again.";

    /// <summary>What an assistant outside Plantoir is told: the server has no window and no preview to read (#690).</summary>
    public static string OpenInObsidianIsInTheSectionWindow(string course, string section) =>
        $"Opening a page in Obsidian happens in Plantoir itself: open {course} Section {section} there and press Open in Obsidian. Nothing was opened.";

    /// <summary>No main window of this working folder could show the section.</summary>
    public static string OpenInObsidianFoundNoWindow(string course, string section) =>
        $"Open {course} Section {section} in Plantoir, then ask again. No window is showing it, so nothing was opened in Obsidian.";
}

/// <summary>The words naming classes that a change stopped part way is told by (#1031).</summary>
public enum PartWayWhat
{
    TheClassDates,
    TheClasses,
    TheClassesAndTheCopy,
    TheCopyOfTheClass,
    TheSectionsClassDates,
    TheClassesYouMadeRoomAmong,
    TheClassesYouAskedFor,
}
