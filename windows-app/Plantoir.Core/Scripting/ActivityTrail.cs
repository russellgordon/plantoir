using System;
using System.IO;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

public static class ActivityTrail
{
    public enum Event
    {
        AppOpened,

        /// <summary>
        /// Plantoir closed (#565, mac #560): why — quit by the teacher, to
        /// install a new version, or asked to close by Windows — and the pid
        /// of its own "app opened" line. Written once, and only by a process
        /// that wrote that line (<see cref="NoteClosed"/>).
        /// </summary>
        AppClosed,
        /// <summary>#1084: a run that opened and never closed, judged once at the next launch (<see cref="EndedByItself"/>).</summary>
        AppEndedByItself,
        /// <summary>#1084: the report offered at launch after a run ended by itself, then the teacher's answer (<see cref="ReportOffer"/>).</summary>
        ReportOfferedAfterItEndedByItself,
        Machine,
        Helpers,
        WorkingFolderOpened,
        SettingsSaved,

        /// <summary>Show on Front Page rewrote the section's class line (#406, mac #397). File names only.</summary>
        PutTodaysClassOnTheFrontPage,

        /// <summary>The question was answered and the front page was NOT changed — which answer, and why (#406).</summary>
        LeftTheFrontPageAsItWas,

        /// <summary>A front page a change was refused, changed at the section's next preview or deploy with nothing said on screen (#1175, rulings 227.5, 230.1 and 230.2). File names only.</summary>
        ChangedAFrontPageLeftBehind,

        /// <summary>A change moved the section's pages, the front page could not follow, and that was said (#1175). File names only.</summary>
        FrontPageStillShowsAnotherClass,
        SettingsCouldNotBeSaved,
        TaskStarted,
        TaskFinished,
        AskedForACredential,
        /// <summary>Sharing unit plans (#824, the mac's #709): the four lines <see cref="Models.PlanShareReport"/> writes.</summary>
        UnitPlansShared,
        UnitPlanShareRefused,
        UnitPlanSharingStopped,
        UnitPlanPasswordChanged,
        AssistantOpened,
        /// <summary>
        /// An outside session's server took its assist lease on the
        /// course its door was opened from (#468, mac #458). Written by
        /// <c>plantoir-mcp</c> for a DOOR only, never for this app's own
        /// window's server; the course and the assistant, and nothing else. There is no matching
        /// "let go" line: every ordinary way of ending a session kills the
        /// server (measured on the mac), so its absence would be read as a
        /// session still open.
        /// </summary>
        OutsideSessionHeldACourse,
        AssistantReady,
        AssistantWouldNotStart,
        AssistantAsked,
        AssistantMatchedAFixedPhrase,
        AssistantChoseATool,
        AssistantCouldNotAnswer,
        /// <summary>
        /// The model named a tool that exists but was not on the list it was
        /// shown, and the turn was refused with nothing run (#350 / mac #327).
        /// Carries the course, the section and the tool IN WORDS — never the
        /// teacher's sentence and never the argument values.
        /// </summary>
        AssistantNamedAToolItWasNotOffered,
        /// <summary>
        /// A publish or hide named no page the section has (only words
        /// meaning every page, or names that all matched nothing) and was
        /// refused (#352 / mac #197). Carries the word or HOW MANY names
        /// missed; never the names themselves.
        /// </summary>
        AssistantNamedNoPage,
        /// <summary>The links checklist was shown (#392/#399/#405): counts per group, listed under another page, shown ticked, the occasion. Never a page's name.</summary>
        OfferedToPublishPagesThatLinksLeadTo,
        /// <summary>The links checklist's Publish: counts, and the PLACES of the published pages (at most ten), never page content.</summary>
        PublishedPagesThatLinksLedTo,
        /// <summary>Not Now, or Publish with rows left: every page left hidden, the followers in brackets. Written only when above 0.</summary>
        LeftPagesHiddenThatLinksLeadTo,
        /// <summary>
        /// The model's call named a course other than this window's, and the
        /// turn was refused (#180). Carries this window's course and section,
        /// the course AS THE MODEL SPELT IT, and the tool it had chosen —
        /// never the teacher's sentence and never the argument values. The
        /// pair of codes is what tells the guard doing its job apart from a
        /// model slip refused at the teacher's expense.
        /// </summary>
        AssistantWasAskedAboutAnotherCourse,
        /// <summary>
        /// The model's reply could not be acted on and nothing was run from
        /// it (#196). One event, two sentences: the engine STOPPED it part
        /// way (a question about how much it was asked to write), or it
        /// finished and its arguments could not be read (a question about the
        /// model). Carries course, section and the tool it had begun to name —
        /// never what it had begun to write, which is page titles.
        /// </summary>
        AssistantAnswerWasCutOff,
        /// <summary>
        /// The model answered with the teacher's own request (#217); nothing
        /// ran and the turn was taken back out of the conversation. Carries
        /// course and section only — never the sentence (<c>assistant asked</c>
        /// has it) and never page content. Not folded into "answer was cut
        /// off": this answer FINISHED, and a line describing something else is
        /// worse than none.
        /// </summary>
        AssistantRepeatedTheRequestBack,
        /// <summary>
        /// One teacher action asked the model
        /// <c>assistantLapLimit.mostModelRequestsPerTurn</c> times without
        /// finishing (#720, the mac's #689): the turn was stopped, nothing more
        /// ran, and it was taken back out of the conversation. Carries course,
        /// section, the count and the tool it last chose in words — never the
        /// sentence and never argument values. Not "answer was cut off": every
        /// answer in the turn finished, and none was the last.
        /// </summary>
        AssistantWentRoundWithoutFinishing,
        AppSettingsOpened,
        AssistantModelChosen,
        AssistantModelDownloadStarted,
        AssistantModelDownloaded,
        AssistantModelDownloadFailed,
        AssistantModelRemoved,
        AssistantModelDownloadStopped,
        AssistantConfirmationChanged,
        SectionContentMarkedPublished,
        /// <summary>
        /// A section's leftover website-builder processes were ended.
        /// Carries the course, the section, and HOW MANY — the count is the
        /// point. Stopping a preview, closing a window or cancelling a
        /// publish asks the launcher to end whatever that section still has
        /// running, and nothing else on the trail separates "there was
        /// nothing left to stop" from "a build was still going and was
        /// ended". Those are the two competing explanations when a teacher
        /// reports a publish that stopped halfway.
        /// </summary>
        SectionProcessesReclaimed,
        /// <summary>
        /// A course folder was renamed from inside Plantoir. Carries the OLD
        /// and NEW folder names and the course - never anything from inside
        /// the folder. A rename is the one moment Plantoir witnesses the
        /// change, so it is the one line that can explain a course whose
        /// configuration stopped matching what is on disk.
        /// </summary>
        FolderRenamed,
        /// <summary>
        /// Adding a name to a course's folder list CREATED the folder. Recorded
        /// because the old behaviour was to write a configuration entry
        /// pointing at nothing, and a teacher who remembers the old behaviour
        /// needs to be able to see which it was.
        /// </summary>
        FolderCreated,
        /// <summary>
        /// A course was made — by the New Course wizard or by Add Example
        /// Course. One line per course made, written AFTER the course has
        /// landed as its one Undo step (#899, U4c-7 and Win-6: setup builds it
        /// in a hidden staged folder, taken in at courses/&lt;CODE&gt; by one
        /// rename), never before the launcher starts and never for a run that
        /// failed, was stopped or could not be put in place; Add Example
        /// Course names the code the run reported. Carries the code and which of the three
        /// starting points it began from; never the name the teacher typed.
        /// Before this a creation left only "started setup.ps1" with empty
        /// arguments, which is how mac #248 stayed invisible for five weeks.
        /// </summary>
        CourseCreated,
        /// <summary>
        /// Course Settings' "Create and Open" made an EMPTY How I Teach page,
        /// or could not, and why (#360, mac #329). Opening a page that is
        /// there writes nothing.
        /// </summary>
        HowITeachPageStarted,
        /// <summary>
        /// The assistant zipped a course: the backup's file name and how long
        /// it took in seconds, one decimal, never its size (785b-7) — or that it
        /// could not, and why (#360, mac #351). One line per REAL zip; the
        /// conversation's copy reused by a later write writes nothing.
        /// </summary>
        AssistantBackedUpACourse,
        /// <summary>
        /// Which curriculum coverage maps a build wrote (#345, mac #128): each
        /// map's title, the folder it was built from and how many expectations
        /// it shows — or that it wrote none. From the build's PLANTOIR_MAPS:
        /// line, for a run the app starts and for a scheduled publish.
        /// </summary>
        CurriculumMapsBuilt,
        /// <summary>
        /// A section was got ready for the start of the year (#355, mac #96):
        /// where it was asked from, how many classes and other pages went into
        /// draft (first used later / nothing students can see links to), how
        /// many were left, the backup's file name, whether the preview was
        /// rebuilt. Never a page's name — the backup is how anyone finds them.
        /// </summary>
        SectionMadeReadyForTheStartOfTheYear,
        /// <summary>A start-of-year change was undone: from where, how many pages put back, how many left because they changed since.</summary>
        StartOfYearChangeUndone,
        /// <summary>
        /// Getting ready was asked for and nothing was changed, with the reason
        /// (changedSinceShown, deployUnderWay, folderRenameUnderWay,
        /// backupFailed, writeFailed, noFirstClass, missingPlanCode,
        /// nothingToDo) — "I pressed the button and nothing happened" leaves
        /// no file changed to show it.
        /// </summary>
        StartOfYearNotDone,
        /// <summary>
        /// The APP reopened a working folder at launch rather than the teacher
        /// choosing one (#320). Carries the path (redacted) and which it was —
        /// the window's own folder or the last working folder. A window opened
        /// beside another (Ctrl+N) inherits a folder and writes nothing.
        /// </summary>
        WorkingFolderReopened,
        /// <summary>
        /// A remembered working folder could not be reopened, so the window shows
        /// the picker with a sentence. Carries the reason key, which folder it
        /// was, and the path (redacted): the drive gets plugged back in and the
        /// permission granted, so they cannot be looked for afterwards.
        /// </summary>
        WorkingFolderNotReopened,
        /// <summary>
        /// A working folder was recognised as kept in sync by a cloud service.
        /// Carries the service's name — never the folder's path, which is a
        /// teacher's own filing and is redacted from the trail anyway.
        /// </summary>
        SyncedFolderNoticed,
        /// <summary>
        /// The teacher chose to use the synced folder anyway. Recorded because
        /// it is a decision Plantoir then remembers and stops asking about,
        /// and a teacher reporting "it never warned me" is asking about
        /// exactly this line.
        /// </summary>
        SyncedFolderAccepted,
        /// <summary>
        /// A folder a feature depends on was missing, renamed or emptied.
        /// Carries the check's NAME, never its wording.
        /// </summary>
        FolderProblemFound,
        /// <summary>
        /// A folder a feature depends on was put back, at the teacher's
        /// request — or, since #584, a section front page's title the BUILD
        /// put quotes around without being asked (<c>PLANTOIR_REPAIRED:</c>,
        /// <see cref="Plantoir.Core.Models.BuildRepairReport"/>). Separate from
        /// FolderProblemFound: one says something is wrong, the other says
        /// somebody acted on it.
        /// </summary>
        FolderProblemRepaired,
        /// <summary>
        /// A repair the teacher ASKED for that did not happen. Carries the
        /// course, the section and what was in the way -- never anything from
        /// inside it. Written today from ONE place only: the refusal when a
        /// folder named index.md sits where the front page belongs. A repair
        /// that simply failed (read-only volume, permissions) still records
        /// nothing, deliberately; the event is named for the OUTCOME rather
        /// than for its one cause so that gap can be closed later without a
        /// rename on either platform.
        /// </summary>
        FolderProblemNotRepaired,
        /// <summary>
        /// A build rewrote some of the teacher's own pages with their class's
        /// date (#279; the rule is the shared Python's). Carries the course,
        /// the section, the count and the pages' places in the course folder
        /// -- never anything written on them. Read from the build's
        /// PLANTOIR_DATED: line: from the console for a run the app watches
        /// (ScriptRunner), and from a scheduled publish's record
        /// (ScheduledHealthFindings).
        /// </summary>
        PagesDatedByTheBuild,
        /// <summary>
        /// An outside assistant read a course's How I Teach page (#340, mac
        /// #209): the course and the word count, or that there was none or it
        /// was empty -- never a word of it.
        /// </summary>
        HowITeachPageRead,
        /// <summary>
        /// An outside assistant saved a course's How I Teach page: created or
        /// replaced, the word counts, and the backup made first. Never the
        /// words -- the question it answers is "did I write this, or did an
        /// assistant?".
        /// </summary>
        HowITeachPageWritten,
        /// <summary>
        /// A build dropped a How I Teach page the course's settings had listed
        /// for the site (the build's PLANTOIR_KEPT_OFF: line), so a page
        /// earlier builds published is now kept back. The pages' places only.
        /// </summary>
        HowITeachPageKeptOff,
        /// <summary>
        /// A build left files or folders kept by Undo off the website (#1068,
        /// rulings 211.11 and 218.1; the build's PLANTOIR_KEPT_BY_UNDO: line). How many, never a name.
        /// </summary>
        PagesKeptByUndoLeftOff,
        /// <summary>
        /// A build could not set up a site's diagrams (#566, ruling 232.1; the
        /// build's PLANTOIR_DIAGRAMS: line). Which part, and the computer's own reason.
        /// </summary>
        DiagramsCouldNotBeSetUp,
        /// <summary>
        /// A teacher put a section back to how it was when an assistant
        /// conversation started. Carries the course, the section and the
        /// backup's file name -- never a page. The one line that explains a
        /// section whose pages are older than the conversation that changed
        /// them; without it the trail shows six changes and then nothing.
        /// </summary>
        SectionRestored,

        /// <summary>
        /// Undo's recovery settled a step whose work stopped part way (#899
        /// W3, <c>undo.rule.recovery</c>): it put back what had taken effect,
        /// or found a file changed by hand since and cleared the list. Counts
        /// only, never page text.
        /// </summary>
        UndoRolledBack,
        /// <summary>
        /// Undo's recovery found a teacher's folder a stopped step had set
        /// aside (#899 W6, U2b's kinds): being put back in its place though it
        /// changed while aside, with what changed, or kept under a visible
        /// name beside its place because something else holds that place,
        /// both named. Written just before the rename. Never page text.
        /// </summary>
        UndoFoundAFolderSetAside,
        /// <summary>
        /// Undo's recovery kept a page a stopped step removed or moved away
        /// under a visible name beside its place, <c>&lt;name&gt; (kept by Undo).md</c>,
        /// because something else now holds that place (#899 W8b-21c, U4b3
        /// kept-original-named): the place and the visible name. Written just
        /// before the rename. Never page text.
        /// </summary>
        UndoKeptAPageUnderAVisibleName,
        /// <summary>
        /// Undo's recovery closed a step that stopped part way and could not
        /// be put back (what it needs is no longer in the list, and no kept
        /// original matches), and cleared the list: naming each kept original
        /// left beside its page, read after the tidy (#899 W4c, the mac's U3c).
        /// </summary>
        UndoCouldNotPutBack,
        /// <summary>
        /// A restore replaced files of a step left in flight (#899, the mac's
        /// restore piece; <c>UndoRestoreSetAside</c>): the step set aside,
        /// closed or only for the files replaced, once per step, with how
        /// many files were set aside and how many are still settled as before.
        /// Nothing is shown to the teacher, so this line is the only place it
        /// is said. Counts only, never page text.
        /// </summary>
        UndoSetAsideByARestore,
        /// <summary>
        /// Undo's recovery settled a step and left a kept original beside a
        /// page because it is the only copy of what it holds, each with its
        /// page, its hidden name and why (#899 W4c). Never page text.
        /// </summary>
        UndoKeptWhatAPageHeld,
        /// <summary>
        /// An Undo or Redo put a page back from what was kept beside it, and
        /// the list would not take all the step needs, so what it could not
        /// keep stays beside the page, named (#899 W4c). Never page text.
        /// </summary>
        UndoKeptWhatItReplaced,
        /// <summary>
        /// An Undo or Redo refused because the newest step is one recovery
        /// has just tried and left part way (a file in use, a page it cannot
        /// read now), naming the file; the list kept (#899 W4c, W3's LOW 4).
        /// </summary>
        UndoRefusedForAChangeLeftPartWay,
        /// <summary>
        /// Edit ▸ Undo or Edit ▸ Redo moved the step it named: the course and
        /// section and the item's title (#949 E1, the mac's M2).
        /// </summary>
        UndidOrRedidAChange,
        /// <summary>
        /// Edit ▸ Undo or Edit ▸ Redo did not move the step it named: the course
        /// and section, the item's title, the reason, whether the list was
        /// cleared (#949 E3, the mac's u7-25).
        /// </summary>
        UndoOrRedoRefused,
        /// <summary>
        /// After Edit ▸ Undo or Redo moved a step, a section's website no
        /// longer matches (#949 E6, the mac's U6a): which section, whether the
        /// offer was shown and what the teacher chose, or why nothing was
        /// offered. Never page text.
        /// </summary>
        UndoOfferedToDeploy,
        /// <summary>
        /// An error caught on the Undo, Redo or launch recovery paths that
        /// used to be dropped (#1083, Round 30): the action, the step's fixed
        /// words, the action's key, the kind of error by type and HResult, and
        /// what Plantoir does next. Once per step per launch. Never page text,
        /// a person's name, a token or the system's own sentence.
        /// </summary>
        ActionMetAnError,
        /// <summary>
        /// The list could not take a daily action's step, or a file it writes
        /// cannot be named in one: the action's key, the course and section, a
        /// word for why, and what became of the change (#899 W7a). Never page text.
        /// </summary>
        UndoCouldNotRecordAStep,
        /// <summary>
        /// Steps made with no working folder open joined the list of the folder
        /// just opened (#949 W5, the mac's M6, Round 30): how many, and their
        /// action keys in order. Never page text.
        /// </summary>
        UndoMovedChangesMadeWithNoFolderOpen,
        /// <summary>
        /// A whole course was put back, from one of its backups (Restore…) or
        /// from Archived: the code it shows, its folder, the zip's FILE NAME,
        /// what became of the course as it was first (the archive made of it,
        /// or that there was none; a restore from Archived uses its archive
        /// up), and whether the course that came back is kept for reference.
        /// Written once the restore has happened; a refused one writes
        /// nothing. Never a page. Windows had the restores and wrote no line
        /// for either until step 0 of v2.0.0 (the mac's #572 closed the same
        /// gap): <c>CourseRestorer.RestoredTrailLine</c>.
        /// </summary>
        CourseRestoredFromABackup,
        AssistantEngineSaid,
        // The three below are named by contracts/shared-rules.json ->
        // activityTrail.mustRecord, which SharedRules_ActivityTrailEvents_Exist
        // pins as a set. They are declared here, with the site-health work, so
        // that suite is green; their call sites arrive with the Course
        // Settings exclusion and protection work. Declaring an event with no
        // caller is exactly what left FolderProblemFound dead for months --
        // so this is a note that they are owed a caller, not a precedent.

        /// <summary>
        /// A teacher removes a folder or file in Course Settings, taking it
        /// out of previews and deploys. Carries the course, the scope and the
        /// name -- never anything written on the page.
        /// </summary>
        ItemExcluded,
        /// <summary>
        /// A teacher adds a previously excluded folder or file back. To be
        /// recorded ONLY when the name really was excluded: an ordinary add is
        /// not a re-inclusion, and a trail line saying it was would be
        /// believed.
        /// </summary>
        ItemReIncluded,
        /// <summary>
        /// A teacher tries to remove or untick something a feature depends on
        /// and is shown why it cannot go. "I could not remove the folder" is a
        /// report support will receive; this line says which rule refused.
        /// </summary>
        RemovalBlocked,
        /// <summary>
        /// A rollover cut a section loose from last year's website. Carries
        /// the course, the section and — when there was a website to move away
        /// from — where last year's details were kept.
        /// </summary>
        /// <remarks>
        /// The same act turns off any publish that was set to happen on its
        /// own, so a teacher whose overnight publish stops happening has one
        /// line explaining both.
        /// </remarks>
        SectionStartedANewWebsite,
        /// <summary>
        /// A rollover kept last year's website. The OTHER answer, and the one
        /// a problem report is more likely to be about: a teacher writing in
        /// weeks later to say last year's class site was replaced is
        /// describing this branch.
        /// </summary>
        SectionKeptItsWebsite,
        /// <summary>
        /// A publish set to happen on its own stopped because it needed an
        /// answer. Carries the course, the section and which destination
        /// stopped — never the question's own text.
        /// </summary>
        /// <remarks>
        /// The one thing that can happen to a scheduled publish that a teacher
        /// would otherwise never find out about: it runs with the app closed,
        /// so a question it could not ask is seen by nobody. The question's
        /// TEXT is deliberately left out — it comes from a launcher's console,
        /// and a line naming a credential prompt would put a teacher's own
        /// words on the trail.
        /// </remarks>
        ScheduledPublishNeededAnAnswer,
        /// <summary>
        /// A publish set to happen on its own did not finish, for any reason
        /// other than a question — a revoked token, a network that was down, a
        /// build that failed. Carries the course, the section and which
        /// destination stopped.
        /// </summary>
        /// <remarks>
        /// <para>The same silence as <see cref="ScheduledPublishNeededAnAnswer"/>
        /// from a different cause, and a SEPARATE event on purpose. That one's
        /// own wording says a question went unasked, so filing a revoked token
        /// under it would make the trail say something untrue about the one run
        /// a teacher is trying to understand.</para>
        ///
        /// <para>Added 2026-09-09 when Russell widened the readout to ANY
        /// failed scheduled publish: a teacher should learn their overnight
        /// publish did not happen whatever the reason, because the SILENCE is
        /// the complaint rather than the cause. Recording only the question
        /// case leaves an ordinary overnight failure exactly as silent as it
        /// was before.</para>
        /// </remarks>
        ScheduledPublishDidNotFinish,
        /// <summary>
        /// A publish set to happen on its own went out. Carries the course, the
        /// section, and where it published.
        /// </summary>
        /// <remarks>
        /// The positive case, here for the same reason as the two failures read
        /// the other way round: a scheduled publish that leaves NO trace cannot
        /// be told from one that never happened. Without this line the trail
        /// can answer "why did my site not update?" and cannot answer "did
        /// it?", and a teacher wondering whether last night's publish went out
        /// has nowhere to look.
        /// </remarks>
        ScheduledPublishFinished,
        /// <summary>
        /// A build was declined because ANOTHER program on this computer holds
        /// the course's build, publish or preview lease (#289, mac #156).
        /// Carries the course, the section, what was asked for, what the other
        /// holds and its process id — never anything written on a page.
        /// Also (#386, mac #381): a PREVIEW refused because this copy of the
        /// app was deploying that same section (lineWhenItsSectionIsBeingDeployed).
        /// </summary>
        BuildDeclinedCourseBusyElsewhere,
        /// <summary>
        /// An outside assistant (through plantoir-mcp) made a
        /// change, asked for a rebuild, or deployed while a preview of the
        /// course was only being SERVED (#436, mac #433). The change and the
        /// rebuild left the open preview exactly as it was; the deploy went
        /// ahead and may have closed that section's preview. Carries the
        /// course, the section and which of the three — never a page.
        /// </summary>
        OutsideAssistantWorkedWhileAPreviewWasOpen,
        /// <summary>Settings ▸ Other Assistants came on show, and from where (#903). Nothing is offered unasked.</summary>
        OutsideAssistantSetUpOpened,
        /// <summary>Plantoir's record of the assistants it set up could not be read and was kept aside, with the name it was given.</summary>
        OutsideAssistantSetUpRecordSetAside,
        /// <summary>The teacher chose Download and Set Up, for which assistant.</summary>
        OutsideAssistantSetUpStarted,
        /// <summary>An assistant's programs are in place and made by its maker, and how many seconds it took.</summary>
        OutsideAssistantSetUp,
        /// <summary>A set-up that did not finish, and why; never what it printed.</summary>
        OutsideAssistantCouldNotBeSetUp,
        /// <summary>A set-up a quit or a crash cut short was completed, or taken away.</summary>
        OutsideAssistantSetUpSettled,
        /// <summary>An assistant's sign-in window was opened.</summary>
        OutsideAssistantSignInOpened,
        /// <summary>Exit codes only: never the account.</summary>
        OutsideAssistantSignInChecked,
        /// <summary>What Plantoir's set-up had added was taken away. Counts only, never a path.</summary>
        OutsideAssistantRemoved,
        /// <summary>
        /// The window read a serving preview's end as closed by another
        /// program's deploy — an outside assistant's deploy_section or a
        /// deploy set for later — rather than as a failure (#436, mac #433's
        /// stack review): it had been serving, its output shows the server
        /// ended the way build_site.stop_preview_serving ends it, and another
        /// program held a build lease on the course. Course and section only.
        /// </summary>
        PreviewClosedForADeploy,
        /// <summary>
        /// A publish set for later found the course being built or published
        /// elsewhere and waited for it (#289). Carries how long, for whom, and
        /// whether it then went ahead or stood down — a publish that went out
        /// ten minutes late looks, from outside, exactly like one that misfired.
        /// </summary>
        ScheduledPublishWaitedForTheCourse,
        /// <summary>
        /// A deploy the teacher set to happen on its own was turned off by
        /// something other than them asking: the course or the section was
        /// removed (#239), the day it was set for had gone by, the course was
        /// still busy after the wait, or it could not deploy the way the course
        /// is set now. Carries the course, the section and WHICH.
        /// </summary>
        ScheduledDeployTurnedOff,
        /// <summary>
        /// Reading the folder tried to turn off a deploy a course kept for
        /// reference still had set, and Task Scheduler would not let it go
        /// (#890). Carries the course, the section and why it was to go off.
        /// </summary>
        ScheduledDeployCouldNotBeTurnedOff,
        /// <summary>
        /// A new scheduled deploy replaced one already set for the section
        /// (#261). Carries course, section, the old moment and the new one —
        /// written where the task is written, from a reading taken before the
        /// old one was removed, and only once the new one was accepted.
        /// </summary>
        ScheduledDeployReplaced,
        /// <summary>
        /// When Plantoir opened, a scheduled deploy whose time had passed had
        /// not begun, and Windows was asked to start it (#1179). Carries the
        /// course, the section and when it had been set for.
        /// </summary>
        MissedScheduledDeployStarted,
        /// <summary>
        /// A scheduled deploy could not be set (#261). Carries course, section,
        /// the moment asked for and, when one was already set, whether it
        /// still stands.
        /// </summary>
        ScheduledDeployCouldNotBeSet,
        /// <summary>
        /// A publish set for later read the course's settings when it ran
        /// (#347, mac #323) and found them different from what the teacher was
        /// told, or stood down over them. Written only when something differs.
        /// </summary>
        ScheduledPublishReadTheCoursesSettings,
        /// <summary>
        /// Quitting asked first, because a publish or a preview build was under
        /// way (#231). Carries what, in the words shown, and which button was
        /// pressed — "I closed it and it would not close" is the Keep Working
        /// branch and nothing else explains it. Never written when Windows is
        /// logging off: nothing is asked then.
        /// </summary>
        QuitAskedAboutWorkUnderWay,
        /// <summary>
        /// Course Settings' Preview Again rebuilt the open previews of the
        /// course (#272): which sections, or that none was still open.
        /// </summary>
        PreviewAgainAfterSettingsSaved,
        /// <summary>
        /// A remembered timetable named a date that cannot be a class date —
        /// the file was written by this app before #144, on a PC whose
        /// regional format uses another calendar — and was set aside, so the
        /// assistant asks for the timetable again and rewrites it. Windows
        /// only (`appliesOn: ["windows"]`): only this app ever wrote such a
        /// file.
        /// </summary>
        RememberedTimetableSetAside,
        SectionAdded,
        PageSettingsLeftAsTheyWere,
        /// <summary>
        /// Making room for a class could not finish every page (#422): a
        /// rename whose new name was taken, a save that failed. Carries the
        /// course, section and counts by kind — never a page's name.
        /// </summary>
        MakingRoomDidNotFinishEveryPage,
        ClassCopyNotMade,
        WordForAUnitRenamed,
        /// <summary>
        /// A preview never appeared (#233 / mac #225, #278 / mac #235): its
        /// server started and it then said nothing for the contract's 45 s,
        /// or no address was ever announced — or, from preview.ps1, every
        /// address was taken (#286). Carries the course, the section, how long
        /// it was quiet and which of the things was true.
        /// </summary>
        PreviewDidNotAppear,
        /// <summary>
        /// A preview start asked for while the same window's own start was
        /// still waiting for a stop or still building did nothing (#928, the
        /// mac's #812). Carries the course and the section.
        /// </summary>
        PreviewAlreadyStarting,
        /// <summary>
        /// A repair's Preview Again started nothing: its page went away or
        /// Plantoir was quitting before the old preview had stopped, or a later
        /// Preview Again took its place (#928, the mac's #813). Carries which.
        /// </summary>
        PreviewAgainAbandoned,
        /// <summary>
        /// A preview's run never started (#928, #1022 item 1, the mac's #812
        /// review): the sentence the teacher was shown under "Cannot Preview
        /// Yet", then what they were not shown (the launcher's file, or the
        /// system's description of the error).
        /// </summary>
        PreviewCouldNotStart,
        /// <summary>
        /// Any run that could not be launched (#930): the launcher's file name
        /// and what lies behind it. Written where each run is launched, so a
        /// deploy, a set-up, an assistant's run and a scheduled one leave it too.
        /// </summary>
        RunCouldNotBeLaunched,
        /// <summary>
        /// deploy.py made a section's Cloudflare Pages project again because it
        /// was gone from the account (#395). Carries the project and the
        /// address the site answers at now — the address can change.
        /// </summary>
        CloudflareProjectMadeAgain,
        /// <summary>
        /// A teacher deleted a website a class left behind at Roll Over, or
        /// Cloudflare did not delete it (#723): its address and which, and why
        /// not. Never the account, the token or Cloudflare's own words.
        /// </summary>
        OldWebsiteDeleted,

        /// <summary>
        /// A build left course files off its site because no page students can
        /// see uses them, or was stopped at the follow limit (#901, Windows
        /// #1157): the counts of the build's PLANTOIR_SITE_FILES: line, read by
        /// <see cref="Plantoir.Core.Models.SiteFilesReport"/>. Never a file's name.
        /// </summary>
        SiteLeavesOffFilesNoPublishedPageUses,

        /// <summary>A build stopped because Plantoir could not open one of the course's folders (#870, <c>PLANTOIR_FOLDER_NOT_OPENED:</c>). Never the folder's name.</summary>
        FolderCouldNotBeOpenedForABuild,
        /// <summary>
        /// The end date of the teacher's Cloudflare token the app keeps has
        /// changed (#921, mac #696): the date, or that there is none, and what
        /// read it (<c>deployTokens.trail</c>). Never the token.
        /// </summary>
        CloudflareTokenEndDateLearned,
        /// <summary>A deploy token was added or changed in Settings (#921): the service, and how many class websites it cannot reach. Never the token.</summary>
        DeployTokenChangedInSettings,
        /// <summary>A deploy token was removed in Settings (#921): the service.</summary>
        DeployTokenRemovedInSettings,
        /// <summary>A pasted deploy token was not saved (#921): the service and the problem's key.</summary>
        DeployTokenChangeRefusedInSettings,
        /// <summary>The old deploy token was kept (#921), because the new one cannot reach some class websites: the service and how many.</summary>
        OldDeployTokenKeptInSettings,
        /// <summary>
        /// Keep a Copy for Reference… made a reference course (#241): the
        /// folder it was given, the code and year it shows, how many sections,
        /// which course it came from, and — only when there were any — the
        /// Obsidian add-ons left behind, by folder name.
        /// </summary>
        CourseKeptForReference,
        /// <summary>
        /// Keep a Copy was pressed and no copy was made (#241 / mac #287):
        /// written ONCE, from the catch around the whole act, with the
        /// sentence the teacher was shown.
        /// </summary>
        CourseCouldNotBeKeptForReference,
        /// <summary>The New Course wizard made a course straight onto the Reference Courses shelf (#823): its folder, code, year and sections.</summary>
        CourseCreatedForReference,
        /// <summary>Create Reference Course ended with no course on the shelf (#823): the code, the folder when one was chosen, and the sentence shown.</summary>
        CourseCouldNotBeCreatedForReference,
        /// <summary>Set School Year… re-filed a reference course: the code, the folder, the year before and after.</summary>
        ReferenceCourseSchoolYearChanged,
        /// <summary>
        /// A pass found a reference course's pages unlocked and locked them
        /// again, or some would not stay locked — written only when a pass
        /// actually did something. The answer to "my reference course let me
        /// edit a page".
        /// </summary>
        ReferenceCoursePagesLockedAgain,
        /// <summary>A group made on the Reference Courses shelf (#827), by name.</summary>
        ReferenceGroupMade,
        /// <summary>A group on the shelf renamed: the old name and the new.</summary>
        ReferenceGroupRenamed,
        /// <summary>A group removed, and how many courses went to Archived with it (#1002).</summary>
        ReferenceGroupRemoved,
        /// <summary>A reference course moved to another group: the code, the folder, from and to.</summary>
        ReferenceCourseMovedToAGroup,
        /// <summary>A change to the shelf's groups that was refused, with the sentence shown.</summary>
        ReferenceGroupsNotChanged,
        /// <summary>An arrangement that could not be read was moved aside, and under what name.</summary>
        ReferenceGroupsStartedAgain,
        /// <summary>Import Courses for Reference… brought a course in (#244): the folder it was read from, the folder it was given, code, year, sections.</summary>
        CourseImportedForReference,
        /// <summary>A course the import summary lists as not imported, with the sentence it showed — written before every early way out.</summary>
        CourseCouldNotBeImportedForReference,
        /// <summary>A backup or archive zip chosen in Import Courses for Reference… that could not be read for a course (#823): its file name and the sentence shown.</summary>
        ZipCouldNotBeReadForReference,
        /// <summary>A staging folder an unfinished import left was removed when the working folder was read.</summary>
        UnfinishedImportForReferenceTidiedAway,
        /// <summary>The teacher pressed Stop: the course in hand was not kept, and was removed.</summary>
        CourseImportForReferenceStopped,
        /// <summary>A course on the Reference Courses shelf was replaced (#826): its folder, code and group, where the new one came from, what the old one held and its backup's file name.</summary>
        ReferenceCourseReplaced,
        /// <summary>A replace that did not happen: the course, the sentence the teacher was shown, and a count, never a page's name.</summary>
        ReferenceCourseCouldNotBeReplaced,
        /// <summary>A replace left part way, settled when the working folder was read: put back, or its old copy tidied away.</summary>
        UnfinishedReplaceOfAReferenceCoursePutRight,
        /// Copy a Page from This Course… finished (#247 / mac #207): ONE line at
        /// the end of a copy, in every outcome — the course the pages came from
        /// by folder name, the course and folder they landed in, the counts, and
        /// the backup's file name. Never a page's title or a picture's name: on
        /// disk a copied page looks exactly like one the teacher typed, and this
        /// is the only answer to "where did this come from?".
        /// </summary>
        PagesCopiedFromAnotherCourse,
        /// <summary>
        /// Several backups (or one) were deleted from All Backups (#283 / mac
        /// #242): the course codes, how many (no size, 785b-7), each deleted
        /// file's NAME, and any kept because an open
        /// assistant conversation can restore from it or that could not be
        /// deleted. A teacher's backups are never pruned, so a backup that has
        /// gone was deleted by somebody — and this line is the only answer to
        /// "my backups vanished".
        /// </summary>
        BackupsDeleted,

        /// <summary>
        /// The limit on what a working folder's backups use moved Plantoir's
        /// own oldest ones to the Recycle Bin, or could not (#1063). Never a size.
        /// </summary>
        BackupsMovedForSpace,

        /// <summary>
        /// The five newest rule deleted nothing, because Plantoir could not tell
        /// which older backups are still needed (ruling 209.24N).
        /// </summary>
        OlderBackupsKept,

        /// <summary>The teacher chose another limit in File ▸ Settings ▸ Backups (#1063).</summary>
        BackupSpaceLimitChosen,

        /// <summary>
        /// Delete Archive (#899 W9e, the mac's U5c): the archive sent to the
        /// Recycle Bin as one Undo step, or deleted for good after the
        /// no-Recycle-Bin question; one line per delete that sent or deleted it.
        /// </summary>
        ArchiveDeleted,
        /// <summary>
        /// The scheduled-publish toast (#324 / mac #212, #306): posted or could
        /// not be sent, and what a CLICK on it did — the section shown, in which
        /// window, or only Plantoir brought forward and why. Never the toast's
        /// text, never the working folder's path.
        /// </summary>
        ScheduledPublishNotification,
        /// <summary>
        /// The first launch whose version differs from the last launch's (#337 /
        /// mac #204): from which version to which, and how — by its own updater
        /// or by hand. "It broke after the update" needs to know WHEN.
        /// </summary>
        AppUpdated,
        /// <summary>#337: a new version found (once per version per launch): found, running, who asked, important.</summary>
        UpdateFound,
        /// <summary>#337: Check for Updates… found nothing new (only when the teacher asked).</summary>
        UpdateCheckFoundNothingNew,
        /// <summary>#337: the teacher's answer to the offer: install, skip this version, not now.</summary>
        UpdateAnswered,
        /// <summary>#337: the install waited, naming the work in the teacher's words, and the version waiting.</summary>
        UpdateHeldWhileWorkIsUnderWay,
        /// <summary>#337: from which version to which, and when — the last line the old version writes.</summary>
        UpdateInstalling,
        /// <summary>#337: a quit with work under way set the prepared update aside.</summary>
        UpdateSetAside,
        /// <summary>#337: the update stopped, in a plain category with the detail in brackets; the daily check's at most once per launch.</summary>
        UpdateStopped,
        /// <summary>
        /// #473: the app copied its tools into a working folder in the
        /// background (or could not finish): the folder (redacted), files
        /// brought up to date, files that failed, seconds, and the outcome in
        /// the sentence; since #559 also how many files were compared and how
        /// many read in full. Written when something changed or failed, or
        /// any file was read in full to compare it (#559). Both platforms
        /// since the mac's #476; the counts are Windows-only until #663.
        /// </summary>
        WorkingFolderToolsCopied,
        /// <summary>
        /// File ▸ Open Recent ▸ Clear Menu emptied the list of working folders
        /// opened (#488, the mac's #457): how many it held. The list is only
        /// ever added to otherwise, so "Open Recent is empty and I never cleared
        /// it" has no answer without this line.
        /// </summary>
        RecentWorkingFoldersCleared,
        /// <summary>
        /// One of the assistant's functions run from the menu bar (#489, the
        /// mac's #457 batch B): where the item is (Section ▸ Publish Pages…),
        /// how it ended — carried out, changed nothing, took the last change
        /// back, took part of the last change back (an undo that kept its
        /// entry, #550), cancelled at the plan, rebuilt, not rebuilt — and
        /// counts, never a page's title. "Carried out" covers a change that
        /// wrote and then stopped part way, too (#550, the mac's #531). The
        /// assistant's own lines are written by its
        /// conversation, which the menu does not have; without this a page
        /// published from the menu is a page nobody can say who published.
        /// </summary>
        RanFromAMenu,
        /// <summary>
        /// The copy the Section menu saves before EVERY change it makes (#489):
        /// the backup's FILE NAME (<c>_menu-section&lt;N&gt;</c>) and seconds, never
        /// its size (785b-7); or that it could not, and why. Answers "where did this zip
        /// come from" and "why did Publish take ten seconds".
        /// </summary>
        SectionMenuBackedUpACourse,
        /// <summary>
        /// The question about classes dated after the next class (#475):
        /// where it was asked (Deploy, the in-app assistant's deploy, Section ▸
        /// Publish Pages…), how many were flagged, and the answer — how many
        /// hidden, how many kept published, or cancelled. Counts, never a
        /// title. Answers "why did my class disappear from the site?" and "why
        /// does it keep asking me?".
        /// </summary>
        LaterClassesAsked,
        /// <summary>
        /// The dialog a deploy shows before it starts, for the website address
        /// or a last name (#1019), was answered: which, and Deploy or Cancel.
        /// Never the address or the name typed. "I pressed Deploy and nothing
        /// happened" is answered here.
        /// </summary>
        WebsiteAddressAskedAtDeploy,
        /// <summary>
        /// Cancel at Deploy took back the hide of the classes unticked there
        /// (#1068, ruling 240.3): how many were published again, or how many
        /// could not be, and their PLACES. Without it the trail says that they
        /// were hidden and never what became of them.
        /// </summary>
        UntickedClassesAfterCancel,
        /// <summary>
        /// A scheduled deploy went out with classes dated after the next class
        /// (#475): nobody is awake to ask, so it goes as it is, and this
        /// records the PLACES (at most ten, then how many more). Written only
        /// once the wrapper's success record says it deployed.
        /// </summary>
        LaterClassesWentOut,
        /// <summary>
        /// An assistant's deploy was refused while classes dated after the next
        /// class wait on an answer in the section's window (#475): how many.
        /// Without it, "why didn't Claude deploy it?" has no answer on the trail.
        /// </summary>
        LaterClassesHeldADeployBack,
        /// <summary>
        /// File ▸ Settings ▸ Deploying changed the Cloudflare Account ID (#491,
        /// the mac's #457 item 4): cleared, changed, or changed to something not
        /// yet a valid ID — NEVER the ID. Written when the teacher leaves the
        /// field, switches section, closes Settings or quits, so typing writes
        /// one line rather than one per key. A deploy to Cloudflare that suddenly
        /// fails for every course is answered by this line.
        /// </summary>
        CloudflareAccountIdChangedInSettings,
        /// <summary>
        /// The Deploy button (or the in-app assistant pressing it) was refused
        /// because the Cloudflare Account ID is missing or not a whole ID (#739,
        /// the mac's #668): by KIND, never the ID
        /// (<see cref="Plantoir.Core.Models.PublishingDestinations.AccountIdRefusalTrailLine"/>).
        /// Since #1129 the button is greyed instead, so the line is written only
        /// for the in-app assistant, or an answer that changed at the press. A windowless MCP
        /// deploy refuses with the same sentence and writes no line.
        /// </summary>
        DeployRefusedForTheCloudflareAccountId,
        /// <summary>
        /// Help was asked for (#491, #886), and what came of it: shown in the
        /// Help window, not shown, or opened in the browser instead. A teacher who looked for help just before something went
        /// wrong is a teacher whose report should say so.
        /// </summary>
        PlantoirHelpOpened,

        // ---- Printable pages (#496; the mac's #454), one block ----
        /// <summary>
        /// The preview handed a page to the teacher's web browser (#496): the
        /// course and section, the page the teacher was ON, and why — to print
        /// it (the way of printing and, when landscape, the paper) or a link
        /// that opens in a new window, by its KIND only (the page's own PDF,
        /// another page of the site, another site). Never where a link led.
        /// </summary>
        PreviewPageOpenedInBrowser,
        /// <summary>
        /// Section ▸ Draw a Circuit (#487) put the drawing page where the
        /// preview's page was: the course and section, nothing of the circuit.
        /// </summary>
        OpenedThePageForDrawingACircuit,
        /// <summary>
        /// Plantoir asked before adding its section to a teacher's own
        /// AGENTS.md or CLAUDE.md at the working folder's root (#496): the
        /// file's NAME and the answer, added or not now.
        /// </summary>
        GuidanceFileAskedAbout,
        /// <summary>
        /// The guidance for assistants could not be written into a working
        /// folder (#496): how many problems, and the first (a file or a
        /// skill's folder, and the system's reason). It holds nothing back,
        /// so this line and a quiet notice are its only record.
        /// </summary>
        GuidanceCouldNotBeWritten,

        // ---- Preview at Last Viewed (#514; the mac's #504), one block ----
        /// <summary>
        /// A teacher's press of Preview asked for the page last viewed, or
        /// the page is opened, or the front page opened instead and why —
        /// gone, did not answer, nothing remembered, the front page was the
        /// page last viewed, today's class was just put on it. The page's
        /// PLACE (its decoded path), never its words. Falling back is silent
        /// on screen, so this line is its only record.
        /// </summary>
        PreviewStartedAtThePageLastViewed,
        /// <summary>
        /// File ▸ Settings ▸ Preview changed where a press of Preview opens
        /// (#514): the front page or the page last viewed. One line per
        /// change, so "Preview opened somewhere odd" can be answered.
        /// </summary>
        PreviewStartPageChosenInSettings,

        /// <summary>
        /// What a build did about the section's My Progress page (#599, mac
        /// #545): made it and how many pages count, or made none and why. Read
        /// from the build's <c>PLANTOIR_MY_PROGRESS:</c> line by the console
        /// reader and by the scheduled publish's log reader. Never a page's words.
        /// </summary>
        MyProgressPageBuilt,

        /// <summary>
        /// A build downloaded something its pages use for the first time (a
        /// PhET simulation; #936, the mac's #674): how many, how large and how
        /// long. Read from <c>PLANTOIR_DOWNLOADED:</c> by
        /// <c>KeptDownloadsReport</c>. Never a page's name.
        /// </summary>
        FilesForTheSiteDownloaded,

        /// <summary>A build stopped because such a download could not be had, and why. Same line, same reader.</summary>
        FilesForTheSiteCouldNotBeDownloaded,

        // ---- Obsidian's add-ons for diagrams and graphs (#581; the mac's #495) ----
        /// <summary>
        /// Open in Obsidian asked the one question about the add-ons, and the
        /// answer (Add Them, Not Now, Not Now and don't ask again) — or did NOT
        /// ask because Obsidian opens the course inside a larger vault, said
        /// once per course per run. A teacher who asks "why does Obsidian show
        /// my graph as code?" is answered by it.
        /// </summary>
        ObsidianAddOnsOffered,
        /// <summary>
        /// A pass over a course: which add-ons were added, by name and version,
        /// at Open in Obsidian, after a preview or after reopening — or why
        /// nothing was (a refusal, the teacher's own copy, a failed write),
        /// said once per course per run. Never a page's words.
        /// </summary>
        ObsidianAddOnsAdded,
        /// <summary>
        /// The reopen question was answered: Obsidian was reopened, Later was
        /// chosen, or Obsidian did not close and so nothing was written.
        /// </summary>
        ObsidianReopenedForAddOns,
        /// <summary>File ▸ Settings ▸ Obsidian turned the add-ons on or off — the only way back from "Don't ask again".</summary>
        ObsidianAddOnsSettingChanged,
        /// <summary>
        /// "Stop the deploy?" or "Stop this share?" was turned off by its
        /// "Don't ask again" box with the stop, or on or off in File ▸
        /// Settings ▸ Deploying ▸ Stopping (#1009, the mac's #988). While one
        /// is off Escape stops that task at once, so "Escape stopped my deploy
        /// without asking" is answered here. Words: <c>stopQuestions.trail</c>.
        /// </summary>
        StopQuestionSettingChanged,
        /// <summary>
        /// "Close Obsidian to open {course}?" was answered (#1003, the mac's
        /// #995): the course and what came of it - opened after closing
        /// Obsidian, Cancel, nothing to close by then, Obsidian did not close,
        /// or it closed and the course could not be added to its list.
        /// </summary>
        ObsidianClosingAsked,

        // ---- Open in Obsidian opens the page the preview shows (#681; the mac's #518) ----
        /// <summary>
        /// A SECTION's Open in Obsidian went ahead: the place of the file it
        /// opened for the page the preview showed (with "(hidden from
        /// students)" when that file is hidden), or why it opened the section
        /// as before. Written once per press by
        /// <see cref="Plantoir.Core.Models.PreviewedPageSource.NoteThePress"/>;
        /// never for a course press, never for a press turned away while the
        /// add-ons scan runs. Never anything written on the page.
        /// </summary>
        PageOpenedInObsidian,

        // ---- Runnable Swift on Windows (#570; the mac's #493) ----
        /// <summary>
        /// The first preview with a Swift block got Swift ready on this PC:
        /// how many seconds it took and how much was downloaded, read from
        /// <c>swift_windows_fetch.py</c>'s <c>PLANTOIR_SWIFT:</c> line by
        /// <see cref="Plantoir.Core.Models.SwiftGotReady"/>. Dates when the PC
        /// gained about 0.9 GB.
        /// </summary>
        SwiftGotReady,
        /// <summary>
        /// Getting Swift ready failed, and why (offline, noRoom, damaged, busy,
        /// unpack, waited): every Swift block then says it is not ready, and this line
        /// says whether it was the network, the disk or the download.
        /// </summary>
        SwiftCouldNotBeGotReady,
        /// <summary>
        /// A section's set of problems CHANGED (#734, the mac's #717): written
        /// once per alert key, by <see cref="Plantoir.Core.Models.SectionProblems"/>
        /// when the app first reads the record — counts and the kinds' names,
        /// never a page — and, as a second line of the same event, the answer
        /// the teacher gave the alert (Show, the repair, or Not Now).
        /// </summary>
        ProblemsChanged,
        /// <summary>
        /// A check of a deployed class website ended (#1233): why it began, how
        /// it ended, counts and kinds, never a page or an address
        /// (<see cref="Plantoir.Core.Models.WebsiteCheckRules.TrailLine"/>).
        /// </summary>
        WebsiteChecked,
        /// <summary>
        /// Fix with Claude… or Fix with Codex… on a section's Problems tab
        /// opened its door (#736, the mac's #717 part two): which assistant,
        /// how many problems went and their KINDS, how many the message
        /// names and how many were left out — never a page or a row's words
        /// (<see cref="Plantoir.Core.Assist.FixWithAssistant.TrailLine"/>).
        /// Written after the door's own "assistant opened" line; a door that
        /// did not open writes nothing here.
        /// </summary>
        AskedAnAssistantToFixProblems,
        /// <summary>
        /// The course page's Planning tab appeared (#801, the mac's #708): once
        /// for each appearance, the course and how many unit plans it offered,
        /// or the list only, or nothing to show; in its place the could-not-show
        /// line when the guarded view could not be made; and, once for each
        /// appearance, how many files of the plan's look could not be brought
        /// up to date. Never a plan's title
        /// (<see cref="Plantoir.Core.Models.PlanningTab.AppearanceTrailText"/>).
        /// </summary>
        UnitPlansLookedAt,
        /// <summary>
        /// Plan a Unit with Claude… or Plan a Unit with Codex… on an empty
        /// Planning tab opened its door (#801): the course and which assistant,
        /// after the door's own "assistant opened" line; a door that did not
        /// open writes nothing here (<see cref="Plantoir.Core.Assist.PlanAUnit.TrailText"/>).
        /// </summary>
        AskedAnAssistantToPlanAUnit,
        /// <summary>
        /// Open in Browser on the Planning tab handed a page to the default
        /// browser, or the PC could not (#820): the course and the KIND of page,
        /// never its name. A refusal writes nothing (<see cref="Plantoir.Core.Models.PlanInTheBrowser.Press"/>).
        /// </summary>
        UnitPlanOpenedInBrowser,
        /// <summary>
        /// A section's Coverage tab appeared (#811, the mac's #793): counts and
        /// states only (<see cref="Plantoir.Core.Models.CoverageTabTrail.LookedText"/>),
        /// or that the map could not be shown.
        /// </summary>
        SectionCoverageLookedAt,
        /// <summary>
        /// Make the Map (Again) on a section's Coverage tab was pressed (#811, the
        /// mac's #793): that it was, then, as a further line, how it came out
        /// (<see cref="Plantoir.Core.Models.CoverageTabTrail"/>). Written by
        /// <see cref="Plantoir.Core.Models.SectionCoverage"/>. Never anything on a page.
        /// </summary>
        AskedToMakeTheCoverageMapAgain,
        /// <summary>
        /// A deploy BUILT the section's site first (#799, the mac's #768 and
        /// #748 part 2): the course and section and WHY, one of
        /// <c>buildFreshness.reuseTheLastBuild.reasons</c>, never a page, a
        /// path or a command (<see cref="BuiltBeforeDeployingWords"/>). Written
        /// once per build, by whichever code ran it: the app after its own
        /// build first (<see cref="MultiDestinationDeployRunner"/>, and the
        /// windowless deploy in <c>AssistWorkspace</c>), the scheduled wrapper
        /// after its build, and <c>deploy.ps1</c> after its own. It answers
        /// "why was this morning's deploy slow?" days later.
        /// </summary>
        SiteBuiltAgainBeforeDeploying,
        /// <summary>
        /// A one-section restore moved a file and then could not move every
        /// file back, so the section may hold some files from the backup and
        /// some as they were (#911, the mac's #897 C): the course, the section
        /// and where the set-aside files are kept, as a path inside the
        /// working folder. Never a page. <see cref="SectionRestoreStoppedPartWayLine"/>.
        /// </summary>
        SectionRestoreStoppedPartWay,
        /// <summary>
        /// A whole-course restore that did not go ahead and was said to the
        /// teacher (#873, the mac's #909 I4): the backup's file name and why,
        /// as a fixed phrase. <see cref="CourseRestoreLeftAsItWasLine"/>.
        /// </summary>
        CourseRestoreLeftAsItWas,
        /// <summary>
        /// A whole-course restore moved a file and could not move every file
        /// back (#873, the mac's #909): where the set-aside files are kept.
        /// <see cref="CourseRestoreStoppedPartWayLine"/>.
        /// </summary>
        CourseRestoreStoppedPartWay,
        /// <summary>
        /// A backup could not be saved (#912 W9, the mac's 785b-3 and MP3):
        /// the course, the backup's file name ("a backup" from Back Up Now),
        /// and the program's or the system's own words, which the teacher's
        /// sentence never carries. <see cref="BackupCouldNotBeSavedLine"/>.
        /// </summary>
        BackupCouldNotBeSaved,
        /// <summary>
        /// A small backup was saved, its Media files kept once (#912 W13a, the mac's
        /// 785b-5b): the course, the backup's file name, and how many pictures were
        /// already saved and how many were added; never a size or a picture's name.
        /// Written by <c>SharedMediaStore.WriteSmallBackup</c>. <see cref="BackupKeptItsMediaOnceLine"/>.
        /// </summary>
        BackupKeptItsMediaOnce,
        /// <summary>
        /// A whole-course restore that worked kept files beside the backups
        /// (#873, the mac's #909): why, and where. <see cref="CourseRestoreKeptFilesLine"/>.
        /// </summary>
        CourseRestoreKeptFiles,
        /// <summary>
        /// A small backup's restore could not find every picture it lists (#912
        /// W8a, the mac's 785b-6a): the backup's file name and how many of how
        /// many, never which. <see cref="BackupMediaNotFoundLine"/>.
        /// </summary>
        BackupMediaNotFound,
        /// <summary>
        /// A restore on Windows renamed pictures (or folders inside Media) whose names
        /// Windows does not allow, and changed the pages that show them (#912
        /// night-4w; count only, never a name: Russell, 2026-12-12 pm round 7 Q5). Windows only.
        /// <see cref="Plantoir.Core.Models.PictureNamesWindowsAllows.RenamedLine"/>.
        /// </summary>
        PicturesRenamedForWindows,
        /// <summary>
        /// The Licence Agreement step was answered (#1018): agreed to, or
        /// closed without agreeing. Windows only.
        /// <see cref="Plantoir.Core.Models.LicenceAgreement"/>.
        /// </summary>
        LicenceAgreementAnswered,
        /// <summary>
        /// What a sweep of the shared Media store removed, or why it removed none
        /// (#912 W14, the mac's 785b-7 and 785b-8): a count of pictures, never a
        /// size, a folder inside the store or a picture's name. Written inside
        /// <c>SharedMediaStore.Sweep</c>. <see cref="SharedMediaSweptLine"/>.
        /// </summary>
        SharedMediaSwept,
        /// <summary>
        /// The next reading settled a restore that had not finished (#873, the
        /// mac's #909): the course and the backup's file name, what was found
        /// in plain words, what was done and where anything was kept; or that
        /// another computer's restore was left as it is, once per opening.
        /// Written by the settle in Core. <see cref="UnfinishedRestoreSettledLine"/>.
        /// </summary>
        UnfinishedRestoreSettled,
        /// <summary>
        /// A one-section restore that worked kept folders backups leave out
        /// (#873, the mac's #909): how many, and where, never which.
        /// <see cref="SectionRestoreKeptFilesLine"/>.
        /// </summary>
        SectionRestoreKeptFiles,
        /// <summary>
        /// #889 (the mac's #850): a section's deployed folder was opened in
        /// the web browser, from where (the result, the Section menu, the
        /// toolbar, the sidebar), whether it was already shown and whether its
        /// address moved. Counts only, never a path or an address
        /// (<see cref="Plantoir.Core.Models.DeployedFolderTrail"/>).
        /// </summary>
        DeployedFolderOpenedInTheWebBrowser,
        /// <summary>#889: a deployed folder is no longer shown, and why (Stop, quitting, the folder gone, it stopped on its own), with counts.</summary>
        DeployedFolderNoLongerShown,
        /// <summary>#889: a deployed folder could not be opened, and why, in a few words.</summary>
        DeployedFolderCouldNotBeOpened,

        // ---- Tips (#851), each written by Plantoir.Core.Models.TipsModel. A tip is named by its title ----
        /// <summary>A tip was shown, one line a tip.</summary>
        TipShown,
        /// <summary>A tip went away, and whether its own button was pressed.</summary>
        TipClosed,
        /// <summary>The switch in Settings was changed.</summary>
        TipsTurnedOffOrOn,
        /// <summary>Help ▸ Show Tips Again.</summary>
        TipsShownAgain,
    }

    public static string KeyFor(Event @event) => @event switch
    {
        Event.AppOpened => "app opened",
        Event.AppClosed => "app closed",
        Event.AppEndedByItself => "app ended by itself",
        Event.ReportOfferedAfterItEndedByItself => "report offered after it ended by itself",
        Event.Machine => "machine described",
        Event.Helpers => "helpers described",
        Event.WorkingFolderOpened => "working folder opened",
        Event.SettingsSaved => "settings saved",
        Event.PutTodaysClassOnTheFrontPage => "put today's class on the front page",
        Event.LeftTheFrontPageAsItWas => "left the front page as it was",
        Event.ChangedAFrontPageLeftBehind => "changed a front page left behind",
        Event.FrontPageStillShowsAnotherClass => "front page still shows another class",
        Event.SettingsCouldNotBeSaved => "settings could not be saved",
        Event.TaskStarted => "task started",
        Event.TaskFinished => "task finished",
        Event.AskedForACredential => "asked for a publishing credential",
        Event.UnitPlansShared => "unit plans shared",
        Event.UnitPlanShareRefused => "unit plan share refused",
        Event.UnitPlanSharingStopped => "unit plan sharing stopped",
        Event.UnitPlanPasswordChanged => "unit plan password changed",
        Event.AssistantOpened => "assistant opened",
        Event.OutsideSessionHeldACourse => "outside session held a course",
        Event.AssistantReady => "assistant ready",
        Event.AssistantWouldNotStart => "assistant would not start",
        Event.AssistantAsked => "assistant asked",
        Event.AssistantMatchedAFixedPhrase => "assistant matched a fixed phrase",
        Event.AssistantChoseATool => "assistant chose a tool",
        Event.AssistantCouldNotAnswer => "assistant could not answer",
        Event.AssistantNamedAToolItWasNotOffered => "assistant named a tool it was not offered",
        Event.AssistantNamedNoPage => "assistant named no page it could find",
        Event.OfferedToPublishPagesThatLinksLeadTo => "offered to publish pages that links lead to",
        Event.PublishedPagesThatLinksLedTo => "published pages that links led to",
        Event.LeftPagesHiddenThatLinksLeadTo => "left pages hidden that links lead to",
        Event.AssistantWasAskedAboutAnotherCourse => "assistant was asked about another course",
        Event.AssistantAnswerWasCutOff => "assistant answer was cut off",
        Event.AssistantRepeatedTheRequestBack => "assistant repeated the request back",
        Event.AssistantWentRoundWithoutFinishing => "assistant went round without finishing",
        Event.AppSettingsOpened => "app settings opened",
        Event.AssistantModelChosen => "assistant model chosen",
        Event.AssistantModelDownloadStarted => "assistant model download started",
        Event.AssistantModelDownloaded => "assistant model downloaded",
        Event.AssistantModelDownloadFailed => "assistant model download failed",
        Event.AssistantModelRemoved => "assistant model removed",
        Event.AssistantModelDownloadStopped => "assistant model download stopped",
        Event.AssistantConfirmationChanged => "assistant confirmation changed",
        Event.SectionContentMarkedPublished => "section content marked published",
        Event.SectionProcessesReclaimed => "section processes reclaimed",
        Event.FolderRenamed => "folder renamed",
        Event.FolderCreated => "folder created",
        Event.CourseCreated => "course created",
        Event.HowITeachPageStarted => "How I Teach page started",
        Event.AssistantBackedUpACourse => "assistant backed up a course",
        Event.CurriculumMapsBuilt => "curriculum maps built",
        Event.SectionMadeReadyForTheStartOfTheYear => "section made ready for the start of the year",
        Event.StartOfYearChangeUndone => "start of the year change undone",
        Event.StartOfYearNotDone => "start of the year not done",
        Event.WorkingFolderReopened => "working folder reopened",
        Event.WorkingFolderNotReopened => "working folder not reopened",
        Event.SyncedFolderNoticed => "synced folder noticed",
        Event.SyncedFolderAccepted => "synced folder accepted",
        Event.FolderProblemFound => "folder problem found",
        Event.FolderProblemRepaired => "folder problem repaired",
        Event.FolderProblemNotRepaired => "folder problem not repaired",
        Event.PagesDatedByTheBuild => "pages dated by the build",
        Event.HowITeachPageRead => "How I Teach page read",
        Event.HowITeachPageWritten => "How I Teach page written",
        Event.HowITeachPageKeptOff => "How I Teach page kept off the website",
        Event.PagesKeptByUndoLeftOff => "pages kept by Undo left off the website",
        Event.DiagramsCouldNotBeSetUp => "diagrams could not be set up",
        Event.SectionRestored => "section restored",
        Event.UndoRolledBack => "undo rolled back",
        Event.UndoFoundAFolderSetAside => "undo found a folder set aside",
        Event.UndoKeptAPageUnderAVisibleName => "undo kept a page under a visible name",
        Event.UndoCouldNotPutBack => "undo could not put back a change that stopped",
        Event.UndoSetAsideByARestore => "undo set aside a change a restore replaced",
        Event.UndoKeptWhatAPageHeld => "undo kept what a page held",
        Event.UndoKeptWhatItReplaced => "undo kept what it replaced",
        Event.UndoRefusedForAChangeLeftPartWay => "undo refused for a change left part way",
        Event.UndidOrRedidAChange => "undid or redid a change",
        Event.UndoOrRedoRefused => "undo or redo refused",
        Event.UndoOfferedToDeploy => "undo offered to deploy",
        Event.ActionMetAnError => "action met an error",
        Event.UndoCouldNotRecordAStep => "undo could not record a step",
        Event.UndoMovedChangesMadeWithNoFolderOpen => "undo moved changes made with no folder open",
        Event.CourseRestoredFromABackup => "course restored from a backup",
        Event.AssistantEngineSaid => "assistant engine said",
        Event.ItemExcluded => "item excluded",
        Event.ItemReIncluded => "item re-included",
        Event.RemovalBlocked => "removal blocked",
        Event.SectionStartedANewWebsite => "section started a new website",
        Event.SectionKeptItsWebsite => "section kept its website",
        Event.ScheduledPublishNeededAnAnswer => "scheduled publish needed an answer",
        Event.ScheduledPublishDidNotFinish => "scheduled publish did not finish",
        Event.ScheduledPublishFinished => "scheduled publish finished",
        Event.BuildDeclinedCourseBusyElsewhere => "build declined, course busy elsewhere",
        Event.OutsideAssistantWorkedWhileAPreviewWasOpen => "outside assistant worked while a preview was open",
        Event.OutsideAssistantSetUpOpened => "outside assistant set-up opened",
        Event.OutsideAssistantSetUpRecordSetAside => "outside assistant set-up record set aside",
        Event.OutsideAssistantSetUpStarted => "outside assistant set-up started",
        Event.OutsideAssistantSetUp => "outside assistant set up",
        Event.OutsideAssistantCouldNotBeSetUp => "outside assistant could not be set up",
        Event.OutsideAssistantSetUpSettled => "outside assistant set-up settled",
        Event.OutsideAssistantSignInOpened => "outside assistant sign-in opened",
        Event.OutsideAssistantSignInChecked => "outside assistant sign-in checked",
        Event.OutsideAssistantRemoved => "outside assistant removed",
        Event.PreviewClosedForADeploy => "preview closed for a deploy",
        Event.ScheduledPublishWaitedForTheCourse => "scheduled publish waited for the course",
        Event.ScheduledDeployTurnedOff => "scheduled deploy turned off",
        Event.ScheduledDeployCouldNotBeTurnedOff => "scheduled deploy could not be turned off",
        Event.ScheduledDeployReplaced => "scheduled deploy replaced",
        Event.MissedScheduledDeployStarted => "missed scheduled deploy started",
        Event.ScheduledDeployCouldNotBeSet => "scheduled deploy could not be set",
        Event.ScheduledPublishReadTheCoursesSettings => "scheduled publish read the course's settings",
        Event.QuitAskedAboutWorkUnderWay => "quit asked about work under way",
        Event.PreviewAgainAfterSettingsSaved => "preview again after settings saved",
        Event.RememberedTimetableSetAside => "remembered timetable set aside",
        Event.SectionAdded => "section added",
        Event.PageSettingsLeftAsTheyWere => "page settings left as they were",
        Event.MakingRoomDidNotFinishEveryPage => "making room did not finish every page",
        Event.ClassCopyNotMade => "class copy not made",
        Event.WordForAUnitRenamed => "word for a unit renamed",
        Event.PreviewDidNotAppear => "preview did not appear",
        Event.PreviewAlreadyStarting => "preview already starting",
        Event.PreviewAgainAbandoned => "preview again abandoned",
        Event.PreviewCouldNotStart => "preview could not start",
        Event.RunCouldNotBeLaunched => "run could not be launched",
        Event.CloudflareProjectMadeAgain => "cloudflare project made again",
        Event.OldWebsiteDeleted => "old website deleted",
        Event.SiteLeavesOffFilesNoPublishedPageUses => "site leaves off files no published page uses",
        Event.FolderCouldNotBeOpenedForABuild => "folder could not be opened for a build",
        Event.CloudflareTokenEndDateLearned => "Cloudflare token end date learned",
        Event.DeployTokenChangedInSettings => "deploy token changed in Settings",
        Event.DeployTokenRemovedInSettings => "deploy token removed in Settings",
        Event.DeployTokenChangeRefusedInSettings => "deploy token change refused in Settings",
        Event.OldDeployTokenKeptInSettings => "old deploy token kept in Settings",
        Event.CourseKeptForReference => "course kept for reference",
        Event.CourseCouldNotBeKeptForReference => "course could not be kept for reference",
        Event.CourseCreatedForReference => "course created for reference",
        Event.CourseCouldNotBeCreatedForReference => "course could not be created for reference",
        Event.ReferenceCourseSchoolYearChanged => "reference course school year changed",
        Event.ReferenceCoursePagesLockedAgain => "reference course pages locked again",
        Event.ReferenceGroupMade => "reference group made",
        Event.ReferenceGroupRenamed => "reference group renamed",
        Event.ReferenceGroupRemoved => "reference group removed",
        Event.ReferenceCourseMovedToAGroup => "reference course moved to a group",
        Event.ReferenceGroupsNotChanged => "reference groups not changed",
        Event.ReferenceGroupsStartedAgain => "reference groups started again",
        Event.CourseImportedForReference => "course imported for reference",
        Event.CourseCouldNotBeImportedForReference => "course could not be imported for reference",
        Event.ZipCouldNotBeReadForReference => "zip could not be read for reference",
        Event.UnfinishedImportForReferenceTidiedAway => "unfinished import for reference tidied away",
        Event.CourseImportForReferenceStopped => "course import for reference stopped",
        Event.ReferenceCourseReplaced => "reference course replaced",
        Event.ReferenceCourseCouldNotBeReplaced => "reference course could not be replaced",
        Event.UnfinishedReplaceOfAReferenceCoursePutRight => "unfinished replace of a reference course put right",
        Event.PagesCopiedFromAnotherCourse => "pages copied from another course",
        Event.BackupsDeleted => "backups deleted",
        Event.BackupsMovedForSpace => "backups moved to the Trash for space",
        Event.OlderBackupsKept => "older backups kept",
        Event.BackupSpaceLimitChosen => "backup space limit chosen in Settings",
        Event.ArchiveDeleted => "archive deleted",
        Event.ScheduledPublishNotification => "scheduled publish notification",
        Event.AppUpdated => "app updated",
        Event.UpdateFound => "update found",
        Event.UpdateCheckFoundNothingNew => "update check found nothing new",
        Event.UpdateAnswered => "update answered",
        Event.UpdateHeldWhileWorkIsUnderWay => "update held while work is under way",
        Event.UpdateInstalling => "update installing",
        Event.UpdateSetAside => "update set aside",
        Event.UpdateStopped => "update stopped",
        Event.WorkingFolderToolsCopied => "working folder tools copied",
        Event.RecentWorkingFoldersCleared => "recent working folders cleared",
        Event.RanFromAMenu => "ran from a menu",
        Event.SectionMenuBackedUpACourse => "section menu backed up a course",
        Event.LaterClassesAsked => "asked about classes dated after the next class",
        Event.WebsiteAddressAskedAtDeploy => "asked for the website address or a last name before deploying",
        Event.UntickedClassesAfterCancel => "unticked classes after Cancel at Deploy",
        Event.LaterClassesWentOut => "deployed with classes dated after the next class",
        Event.LaterClassesHeldADeployBack => "a deploy was held back for classes dated after the next class",
        Event.CloudflareAccountIdChangedInSettings => "Cloudflare account ID changed in Settings",
        Event.DeployRefusedForTheCloudflareAccountId => "deploy refused for the Cloudflare Account ID",
        Event.PlantoirHelpOpened => "opened Plantoir Help",
        Event.PreviewPageOpenedInBrowser => "preview page opened in the web browser",
        Event.OpenedThePageForDrawingACircuit => CircuitDrawing.TrailWords,
        Event.GuidanceFileAskedAbout => "asked before adding guidance to a file",
        Event.GuidanceCouldNotBeWritten => "guidance for assistants could not be written",
        Event.PreviewStartedAtThePageLastViewed => "preview started at the page last viewed",
        Event.PreviewStartPageChosenInSettings => "preview start page chosen in Settings",
        Event.MyProgressPageBuilt => "my progress page built",
        Event.FilesForTheSiteDownloaded => "files for the site downloaded",
        Event.FilesForTheSiteCouldNotBeDownloaded => "files for the site could not be downloaded",
        Event.ObsidianAddOnsOffered => "obsidian add-ons offered",
        Event.ObsidianAddOnsAdded => "obsidian add-ons added",
        Event.ObsidianReopenedForAddOns => "obsidian reopened for add-ons",
        Event.ObsidianAddOnsSettingChanged => "obsidian add-ons setting changed",
        Event.StopQuestionSettingChanged => "stop question setting changed",
        Event.ObsidianClosingAsked => "asked to close Obsidian to open a course",
        Event.PageOpenedInObsidian => "page opened in Obsidian",
        Event.SwiftGotReady => "Swift got ready on this computer",
        Event.SwiftCouldNotBeGotReady => "Swift could not be got ready",
        Event.ProblemsChanged => "problems changed",
        Event.WebsiteChecked => "website checked",
        Event.AskedAnAssistantToFixProblems => "asked an assistant to fix problems",
        Event.UnitPlansLookedAt => "looked at a course's unit plans",
        Event.AskedAnAssistantToPlanAUnit => "asked an assistant to plan a unit",
        Event.UnitPlanOpenedInBrowser => "opened a unit plan in the browser",
        Event.SectionCoverageLookedAt => "looked at a section's curriculum coverage",
        Event.AskedToMakeTheCoverageMapAgain => "asked to make a section's coverage map again",
        Event.SiteBuiltAgainBeforeDeploying => "site built again before deploying",
        Event.SectionRestoreStoppedPartWay => "section restore stopped part way",
        Event.CourseRestoreLeftAsItWas => "course restore left as it was",
        Event.CourseRestoreStoppedPartWay => "course restore stopped part way",
        Event.BackupCouldNotBeSaved => "backup could not be saved",
        Event.BackupKeptItsMediaOnce => "backup kept its Media files once",
        Event.CourseRestoreKeptFiles => "course restore kept files",
        Event.BackupMediaNotFound => "backup Media not found",
        Event.PicturesRenamedForWindows => "pictures renamed for Windows",
        Event.LicenceAgreementAnswered => "licence agreement answered",
        Event.SharedMediaSwept => "shared backup Media swept",
        Event.UnfinishedRestoreSettled => "unfinished restore settled",
        Event.SectionRestoreKeptFiles => "section restore kept files",
        Event.DeployedFolderOpenedInTheWebBrowser => "deployed folder opened in the web browser",
        Event.DeployedFolderNoLongerShown => "deployed folder no longer shown",
        Event.DeployedFolderCouldNotBeOpened => "deployed folder could not be opened",
        Event.TipShown => "tip shown",
        Event.TipClosed => "tip closed",
        Event.TipsTurnedOffOrOn => "tips turned off or on",
        Event.TipsShownAgain => "tips shown again",
        _ => throw new ArgumentOutOfRangeException(nameof(@event)),
    };

    public static string DefaultLogDirectory =>
        Plantoir.Core.Models.AppDataRoot.Combine("Logs");

    public static string DefaultLogPath => Path.Combine(DefaultLogDirectory, "activity.txt");

    /// <summary>Written under <see cref="_lock"/>; read without it by <see cref="CurrentLogPath"/>, so volatile.</summary>
    private static volatile string? _customLogPath;
    private static readonly object _lock = new();

    public static void SetCustomLogPathForTesting(string? path)
    {
        lock (_lock)
        {
            _customLogPath = path;
        }
    }

    public static string CurrentLogPath => _customLogPath ?? DefaultLogPath;

    /// <summary>The folder <see cref="CurrentLogPath"/> is in: what every
    /// launcher is handed as PLANTOIR_TRAIL_DIR (#682,
    /// <see cref="LauncherEnvironment"/>). A launcher always writes
    /// <c>activity.txt</c> there, which is why a test that wants a launcher's
    /// lines in its scratch trail names that file.
    ///
    /// <para>A test that sets its trail at <c>%TEMP%\plantoir-trail-&lt;guid&gt;.txt</c>
    /// (BuildMachineLinesTests, ConPtyLongLineTests, MachineLineLengthContractTests
    /// and others) makes <c>%TEMP%</c> itself the log directory for its run.
    /// Harmless: those tests run no launcher that writes a trail line, and
    /// nothing reads <c>%TEMP%\activity.txt</c>. A test that DOES want a
    /// launcher's lines gives its trail a folder of its own, ending in
    /// <c>activity.txt</c>.</para></summary>
    public static string CurrentLogDirectory => Path.GetDirectoryName(CurrentLogPath)!;

    public const string PromptPrefix = "  asked: ";

    public static void Note(Event @event, string what, DateTime? moment = null)
    {
        DateTime when = moment ?? DateTime.Now;
        Append(SafeTrailLine($"{DateText.Stamp(when)} · {what}", keepingLineBreaks: false));
    }

    /// <summary>A line about one course: <see cref="Place"/> puts the course,
    /// and the section when one was named, in front of <paramref name="what"/>.</summary>
    public static void Note(Event @event, string what, string course, int section, DateTime? moment = null)
    {
        DateTime when = moment ?? DateTime.Now;
        Append(SafeTrailLine($"{DateText.Stamp(when)} · {Place(course, section)}{what}", keepingLineBreaks: false));
    }

    /// <summary>
    /// The assistant's question: a stamped line naming the course, then the
    /// teacher's sentence on ONE line behind <see cref="PromptPrefix"/>
    /// (<c>courseNameCharacters.trailLines.promptCases</c>, #821). The
    /// sentence is put on one line before it goes behind the prefix, so a
    /// sentence on two lines can no longer put its second line on the trail
    /// with no prefix, where a report sent with the prompts left out still
    /// carried it. The record's own line break between its two lines stays.
    /// </summary>
    public static void NotePrompt(string prompt, string course, int section, DateTime? moment = null)
    {
        Append(PromptRecord(prompt, course, section, moment ?? DateTime.Now));
    }

    /// <summary>
    /// The record <see cref="NotePrompt"/> writes, without writing it. Each of
    /// its two lines goes through <see cref="SafeTrailLine"/> on its RAW text
    /// (<c>trailLines.order</c>: redact, clean, redact again), never cleaned
    /// first: cleaning the sentence before redacting it turned a NUL inside a
    /// token into a space and wrote the token's tail (lane E review 1, M1).
    /// The joined record is then put through once more, keeping its one line
    /// break; redacting again changes nothing (<c>redactedAgainCases</c>).
    /// </summary>
    public static string PromptRecord(string prompt, string course, int section, DateTime moment)
    {
        string head = SafeTrailLine($"{DateText.Stamp(moment)} · {Place(course, section)}asked a question", keepingLineBreaks: false);
        string asked = PromptPrefix + SafeTrailLine(prompt, keepingLineBreaks: false).Trim();
        return SafeTrailLine(head + "\n" + asked, keepingLineBreaks: true);
    }

    /// <summary>
    /// What goes in front of a line about one course: <c>ICS3U/2 · </c> for a
    /// section, <c>ICS3U · </c> when no section was named, and nothing when
    /// there is no course either (<c>shared-rules.json</c> →
    /// <c>activityTrail.lineShape.placeCases</c>, #946, the mac's #879 and its
    /// <c>ActivityTrail.place</c>). A section is numbered from 1, so 0 or less
    /// is "none was named": a line that names no section used to be written
    /// <c>ICS3U/0</c>, a section that does not exist. Every trail line about
    /// a course gets its place here, from the window, the headless door and
    /// the built-in assistant alike; no caller builds its own.
    /// </summary>
    public static string Place(string course, int section)
    {
        string trimmedCourse = course.Trim();
        if (trimmedCourse.Length == 0) return "";
        if (section <= 0) return $"{trimmedCourse} · ";
        return $"{trimmedCourse}/{section} · ";
    }

    /// <summary>
    /// <paramref name="line"/> as the trail may hold it: one line (unless
    /// <paramref name="keepingLineBreaks"/>) and redacted
    /// (<c>courseNameCharacters.trailLines.order</c>, #821, the mac's
    /// <c>ProblemReportStore.safeTrailLine</c>). Every line this file writes
    /// goes through here and nowhere else.
    ///
    /// <para>A line with nothing to clean is redacted once, as it always was.
    /// A line that holds a control is redacted, cleaned, and redacted again.
    /// The first pass takes a secret with a control INSIDE it whole (the
    /// redactor's <c>\S+</c> reads a NUL, an ESC or a DEL as part of the
    /// value; cleaning first turned it into a space and the tail was written:
    /// <c>Bearer abc123</c> NUL <c>SECRETTAIL</c>). The second pass takes a
    /// secret a control was HIDING (a NUL after <c>Bearer</c>, an isolate
    /// inside <c>CLOUDFLARE_API_TOKEN</c>, an override before an email's
    /// <c>@</c>). Each order alone leaks one shape; both together leak
    /// neither, and redacting twice changes nothing
    /// (<c>problemReportRedaction.redactedAgainCases</c>).</para>
    ///
    /// <para><b>Not caught by any order</b> (<c>trailLines.knownLimits</c>,
    /// written down so nobody believes the trail catches them, and not
    /// tested as passing): a rule that matches a run of particular
    /// characters (an email, a Netlify token, an account ID, the
    /// 40-character run) cut short by a control in the middle of the value,
    /// and <c>labelledSecret</c> / <c>bearerHeader</c> when that control is
    /// white space to the redactor (tab, LF, CR, VT, FF, U+0085, U+2028,
    /// U+2029).</para>
    /// </summary>
    public static string SafeTrailLine(string line, bool keepingLineBreaks)
    {
        string cleanedLine = OneLineText.Cleaned(line, keepingLineBreaks);
        if (cleanedLine == line) return LogRedactor.Redacting(line);
        string redactedOnce = LogRedactor.Redacting(line);
        string cleanedAfterRedacting = OneLineText.Cleaned(redactedOnce, keepingLineBreaks);
        return LogRedactor.Redacting(cleanedAfterRedacting);
    }

    // ---- The headless path's task lines (#774) ------------------------------

    /// <summary>
    /// <c>task started</c>'s words, as the window's <c>ScriptRunner</c> writes
    /// them: "started preview.ps1 COMP 1 --build-only". The arguments are
    /// written as they are and redacted with the whole line on the way in
    /// (<see cref="SafeTrailLine"/>), so <c>--account</c> and any token never
    /// reach the file. Shared with <c>plantoir-mcp.exe</c>'s
    /// <c>LauncherRunner</c>, which has no <c>ScriptRunner</c> (ConPTY and a
    /// window's synchronisation context), so the headless door and the window
    /// say the same sentence.
    /// </summary>
    public static string TaskStartedWords(string launcherFile, IReadOnlyList<string> arguments) =>
        arguments.Count > 0 ? $"started {launcherFile} {string.Join(" ", arguments)}" : $"started {launcherFile}";

    /// <summary><c>task finished</c>'s words: "finished deploy.ps1 — succeeded after 12s".</summary>
    public static string TaskFinishedWords(string launcherFile, string outcome, TimeSpan? elapsed) =>
        $"finished {launcherFile} — {outcome}{(elapsed is { } took ? DurationWords(took) : "")}";

    /// <summary>What lies behind a run whose launcher is not in the working folder.</summary>
    public static string NoSuchLauncher(string launcherFile) => "the working folder has no " + launcherFile;

    /// <summary>
    /// What lies behind a launch the system refused: Windows' own description
    /// of the error alone, since the exception's message can carry the whole
    /// command line.
    /// </summary>
    public static string WhatTheSystemSaid(Exception error) =>
        "the system said: " + (error is System.ComponentModel.Win32Exception refused
            ? new System.ComponentModel.Win32Exception(refused.NativeErrorCode).Message
            : error.Message);

    /// <summary>
    /// The one line of a run that could not be launched (#930), and never on
    /// the console. Returns the detail, for the caller that keeps it.
    /// </summary>
    public static string NoteRunCouldNotBeLaunched(string launcherFile, string detail, string course = "", int section = 0)
    {
        Note(Event.RunCouldNotBeLaunched, $"{launcherFile} could not be launched: {detail}", course, section);
        return detail;
    }

    /// <summary>How long a task took, in the window's words: " after 12s", " after 3m 4s".</summary>
    public static string DurationWords(TimeSpan elapsed) =>
        elapsed.TotalSeconds < 60
            ? $" after {Math.Max(1, (int)elapsed.TotalSeconds)}s"
            : $" after {(int)elapsed.TotalMinutes}m {elapsed.Seconds}s";

    /// <summary>
    /// A run that ended at a question there was no answer for: a launcher that
    /// refused at it (exit 3, <c>activityTrail.mustRecord</c> → "task finished"
    /// → <c>why</c>, #378), or one the app ended there (#1019). The headless
    /// path always runs its launchers with <c>--non-interactive</c>.
    /// </summary>
    public static string StoppedAtAQuestionNobodyCouldAnswer(int exitCode) =>
        $"stopped at a question nobody was there to answer (exit {exitCode})";

    /// <summary>A headless run whose caller stopped waiting for it (the assistant's call was cancelled): the launcher was ended part way.</summary>
    public const string StoppedBeforeItFinished = "stopped before it finished";

    /// <summary>The outcome of a headless run that exited, in the window's words.</summary>
    public static string HeadlessOutcome(int exitCode) =>
        ScriptRunner.FinishedOutcome(exitCode, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: false);

    /// <summary>
    /// The course and section a launcher's arguments name: every launcher
    /// takes the course code first and the section number second
    /// (<c>PreviewCommand.BuildOnlyArguments</c>, <c>DeployCommand.Arguments</c>).
    /// No course when the first argument is a flag; section 0 (none, for
    /// <see cref="Place"/>) when the second is not a number.
    /// </summary>
    public static (string Course, int Section) PlaceOfLauncherArguments(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith('-')) return ("", 0);
        int section = 0;
        if (arguments.Count > 1)
            int.TryParse(arguments[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out section);
        return (arguments[0], section);
    }

    /// <summary>
    /// The words for <c>start of the year not done</c> when Go stopped part
    /// way (#899 W8c-2a, #1068): the mac's <c>startOfYearStoppedPartWayLine</c>
    /// word for word. <paramref name="where"/> is "from the app" and its kin;
    /// the backup's name only, and no page's.
    /// </summary>
    public static string StartOfYearStoppedPartWayLine(string where, string backupFileName) =>
        $"stopped part way getting ready for the start of the year {where} — some pages were hidden; backup {backupFileName}";

    /// <summary>The words for <c>section restore stopped part way</c>: the mac's <c>sectionRestoreStoppedPartWayLine</c> word for word.</summary>
    public static string SectionRestoreStoppedPartWayLine(string keptAt) =>
        "a section restore stopped part way and could not move every file back; the section may hold " +
        "some files from the backup and some as they were; the files set aside are kept in " + keptAt;

    /// <summary>Why a restore that worked kept files (<c>course restore kept files</c>): the mac's <c>KeptBecause</c>.</summary>
    public enum KeptBecause { NoArchive, NotInTheArchive }

    /// <summary>The mac's <c>KeptBecause</c> phrases, word for word.</summary>
    public static string Phrase(KeptBecause why) => why switch
    {
        KeptBecause.NoArchive => "no archive was made of what was in the course folder, so all of it is kept",
        _ => "the archive made first does not hold them as they are (added or changed while it was made, a kind backups leave out, or an archive that could not be read)",
    };

    /// <summary>The words for <c>course restore kept files</c>: the mac's <c>courseRestoreKeptFilesLine</c> word for word. A path where files are kept, never a page.</summary>
    public static string CourseRestoreKeptFilesLine(string keptAt, KeptBecause why) =>
        "a whole-course restore kept files instead of removing them, because " + Phrase(why) + "; they are in " + keptAt;

    /// <summary>The words for <c>section restore kept files</c>: the mac's <c>sectionRestoreKeptFilesLine</c> word for word. A count and a path, never which folders.</summary>
    public static string SectionRestoreKeptFilesLine(string keptAt, int folders)
    {
        if (folders == 1)
            return "a one-section restore kept 1 folder backups leave out, from inside the section, instead of " +
                   "removing it; it is in " + keptAt;
        return "a one-section restore kept " + folders.ToString(System.Globalization.CultureInfo.InvariantCulture) +
               " folders backups leave out, from inside the section, instead of removing them; they are in " + keptAt;
    }

    /// <summary>Writes <c>section restore kept files</c> after <c>section restored</c>, on either route (the mac's <c>noteSectionRestoreKeptFiles</c>); nothing when none was kept.</summary>
    public static void NoteSectionRestoreKeptFiles(string? keptAt, int folders, string course, int section)
    {
        if (keptAt is null || folders <= 0) return;
        Note(Event.SectionRestoreKeptFiles, SectionRestoreKeptFilesLine(keptAt, folders), course, section);
    }

    /// <summary>
    /// The words for <c>course restore stopped part way</c>: the mac's
    /// <c>courseRestoreStoppedPartWayLine</c> word for word, at the restore,
    /// or at the next reading when a put-back could not move every file back.
    /// </summary>
    public static string CourseRestoreStoppedPartWayLine(string keptAt, bool atTheNextReading = false)
    {
        string line = "a whole-course restore stopped part way and could not move every file back";
        if (atTheNextReading) line += " when the restore that did not finish was put back at the next reading";
        return line + "; the course may hold some files from the backup and some as they were; the files set aside are kept in " + keptAt;
    }

    /// <summary>
    /// What a settle found, in plain words (873-7c): never the record's phase
    /// word (Russell, 2026-12-07, ruling 3). One for each phase a record can
    /// be in, and one for a folder with no record.
    /// </summary>
    public const string FoundBeforeAnythingMoved = "before anything of the course had moved";
    public const string FoundPartWayThroughMoving = "part way through moving the course's files";
    public const string FoundAfterEveryFileMoved = "after every file had moved";
    public const string FoundAfterItStopped = "after it had stopped part way";
    public const string FoundNoRecord = "a folder a restore had set aside, with no record of it";

    /// <summary>The plain phrase for a record's phase, or for no record; null for a phase this build does not know.</summary>
    public static string? FoundPhrase(string? phase, bool hasRecord)
    {
        if (!hasRecord) return FoundNoRecord;
        return phase switch
        {
            RestoreRecord.Unpacking => FoundBeforeAnythingMoved,
            RestoreRecord.Swapping => FoundPartWayThroughMoving,
            RestoreRecord.Done => FoundAfterEveryFileMoved,
            RestoreRecord.Stopped => FoundAfterItStopped,
            _ => null,
        };
    }

    /// <summary>
    /// The words for <c>unfinished restore settled</c>: the mac's
    /// <c>unfinishedRestoreSettledLine</c>, with what was found in plain words
    /// instead of the phase in brackets. Where anything was kept is a path
    /// inside the working folder; never a size, never a page.
    /// </summary>
    public static string UnfinishedRestoreSettledLine(RestoreSettle.Settled outcome)
    {
        string line = "found ";
        if (outcome.Found == FoundNoRecord)
        {
            line += FoundNoRecord;
        }
        else
        {
            line += "a restore of " + (outcome.Course ?? "");
            if (!string.IsNullOrEmpty(outcome.Backup)) line += " from " + outcome.Backup;
            line += " that did not finish";
            if (!string.IsNullOrEmpty(outcome.Found)) line += " " + outcome.Found;
        }
        switch (outcome.Action)
        {
            case RestoreSettleRule.Action.PutBack:
                line += ": put back as it was";
                break;
            case RestoreSettleRule.Action.Finish:
                line += ": it had happened, and what was left of it was tidied away";
                if (outcome.KeptAt is { } finishedKeptAt) line += "; what it had set aside is kept in " + finishedKeptAt;
                break;
            case RestoreSettleRule.Action.Remove:
                line += ": it had moved nothing, and was removed";
                break;
            case RestoreSettleRule.Action.Keep:
                line += ": kept";
                if (outcome.KeptAt is { } keptAt) line += " in " + keptAt;
                break;
            case RestoreSettleRule.Action.Leave:
                line += ": left as it is, because another computer started it; nothing here was moved";
                break;
        }
        if (outcome.NewcomersKeptAt is { } newcomers) line += "; files made in the course meanwhile are kept in " + newcomers;
        return line;
    }

    /// <summary>
    /// Writes what one settle did (the mac's <c>settleUnfinishedRestores</c>
    /// loop): <c>unfinished restore settled</c>; <c>course restore stopped
    /// part way</c> at the next reading when it says so; <c>course restore
    /// kept files</c> when it finished a restore and kept files.
    /// </summary>
    public static void NoteSettled(RestoreSettle.Settled outcome)
    {
        Note(Event.UnfinishedRestoreSettled, UnfinishedRestoreSettledLine(outcome));
        if (outcome.Says == RestoreSettleRule.Saying.StoppedPartWay && outcome.KeptAt is { } sectionKeptAt && outcome.Section is { } section)
            Note(Event.SectionRestoreStoppedPartWay, SectionRestoreStoppedPartWayLine(sectionKeptAt), outcome.Course ?? "", section);   // a one-section restore's own line (the mac's u7-6a)
        else if (outcome.Says == RestoreSettleRule.Saying.StoppedPartWay && outcome.KeptAt is { } stoppedKeptAt)
            Note(Event.CourseRestoreStoppedPartWay, CourseRestoreStoppedPartWayLine(stoppedKeptAt, atTheNextReading: true), outcome.Course ?? "", 0);
        if (outcome.Action == RestoreSettleRule.Action.Finish && outcome.KeptAt is { } keptAt)
        {
            var why = outcome.Says == RestoreSettleRule.Saying.KeptWhatWasInTheFolder ? KeptBecause.NoArchive : KeptBecause.NotInTheArchive;
            Note(Event.CourseRestoreKeptFiles, CourseRestoreKeptFilesLine(keptAt, why), outcome.Course ?? "", 0);
        }
    }

    /// <summary>
    /// The words for <c>backup Media not found</c> after the course in front: the
    /// mac's <c>backupMediaNotFoundLine</c> word for word. The count, never which,
    /// and no word of where they were looked for.
    /// </summary>
    public static string BackupMediaNotFoundLine(string backupFileName, int missing, int listed) =>
        "restoring " + backupFileName + ": " + missing + " of " + listed + " Media files could not be found";

    /// <summary>
    /// The words for <c>shared backup Media swept</c>: the mac's
    /// <c>sharedMediaSweptLine</c> word for word. A count of pictures, no size
    /// and no word of how they are kept (785b-7).
    /// </summary>
    public static string SharedMediaSweptLine(Plantoir.Core.SharedMedia.SharedMediaStore.SweepResult result)
    {
        if (result.KeptEverything is { } why)
            return "removed no pictures: " + SharedMediaKeptWords(why);
        string pictures = result.FilesDeleted == 1 ? "1 picture" : result.FilesDeleted + " pictures";
        string line = "removed " + pictures + " no backup needs";
        if (result.LeftoversRemoved > 0)
            line += "; removed " + result.LeftoversRemoved + " left by a backup that stopped part way";
        return line;
    }

    /// <summary>
    /// Whether a sweep writes its line: only when pictures or leftovers went
    /// (the mac's <c>sweptLineIsWritten</c>, 785b-7 review 2, LOW 1).
    /// </summary>
    public static bool SweptLineIsWritten(int filesDeleted, int leftoversRemoved) =>
        filesDeleted > 0 || leftoversRemoved > 0;

    /// <summary>
    /// Why a sweep kept everything: the mac's <c>sharedMediaKeptWords</c>. A
    /// backup is named by its FILE name; a part of what Plantoir keeps for
    /// backups is never named, by folder, file or the system's own words
    /// (785b-7 review 2, MEDIUM 1).
    /// </summary>
    public static string SharedMediaKeptWords(Plantoir.Core.SharedMedia.SharedMediaSweepRule.KeptEverything why) =>
        why.Reason switch
        {
            Plantoir.Core.SharedMedia.SharedMediaSweepRule.KeptEverythingReason.ABackupCouldNotBeRead => why.Detail + " could not be read",
            Plantoir.Core.SharedMedia.SharedMediaSweepRule.KeptEverythingReason.TheStoreIsBusy => "a backup was being saved or put back",
            _ => "something Plantoir keeps for backups could not be read",
        };

    /// <summary>
    /// The words for <c>backup could not be saved</c> after the course in
    /// front: the mac's <c>backupCouldNotBeSavedLine</c> word for word
    /// ("ICS3U · could not save a backup: …"). The program's or the system's
    /// own words, for the trail only.
    /// </summary>
    public static string BackupCouldNotBeSavedLine(string backupFileName, string detail) =>
        "could not save " + backupFileName + ": " + detail;

    /// <summary>
    /// The words for <c>backup kept its Media files once</c> after the course in front:
    /// the mac's <c>backupKeptItsMediaOnceLine</c> word for word ("ICS3U · saved
    /// ICS3U_backup_…_shared-media.zip: 118 pictures already saved, 2 added"). Counts
    /// only: no size, since no backup shows one, and no word of how the pictures are kept.
    /// </summary>
    public static string BackupKeptItsMediaOnceLine(string backupFileName, int alreadyKept, int added) =>
        "saved " + backupFileName + ": " + alreadyKept + " pictures already saved, " + added + " added";

    /// <summary>
    /// The words for <c>course restore left as it was</c>: the mac's
    /// <c>courseRestoreLeftAsItWasLine</c> word for word. The fixed phrase for
    /// why, the item's name for a lock at the top, when a refusal was asked,
    /// and where newcomers were kept. Never a size (Russell, 2026-12-07,
    /// ruling 5), never a page.
    /// </summary>
    public static string CourseRestoreLeftAsItWasLine(string backup, string why, string? detail, string? asked, string? newcomersKeptAt)
    {
        string line = "a whole-course restore from " + backup + " did not go ahead, and the course was left as it was: " + why;
        if (detail is not null) line += " (" + detail + ")";
        if (asked is not null) line += ", asked " + asked;
        if (newcomersKeptAt is not null) line += "; files made in the course meanwhile are kept in " + newcomersKeptAt;
        return line;
    }

    /// <summary>
    /// The words for <c>section restored</c> when Restore in Archived put a
    /// section in the place of the one that was there (#1162, the mac's
    /// <c>restoredASectionFromArchivedLine</c> word for word): the archive's
    /// file name, and the copy made of the section first.
    /// </summary>
    public static string RestoredASectionFromArchivedLine(string archiveFileName, string copyFileName) =>
        $"put the section back from {archiveFileName}, from Archived; that archive is used up; the section as it was is in Archived as {copyFileName}";

    /// <summary>
    /// The words for <c>section restored</c> from Restore from Backup…'s
    /// "Restore Section N" (#911, the mac's <c>restoredOneSectionFromTheMenuLine</c>
    /// word for word): the backup's file name, the archive made of the whole
    /// course first, and counts of shared pages hidden and not saved, never which.
    /// </summary>
    public static string RestoredOneSectionFromTheMenuLine(string backupFileName, string? archiveFileName, int pagesMadeSinceHidden, int pagesNotSaved)
    {
        string line = $"put the section back from {backupFileName}, from Restore from Backup…";
        if (archiveFileName is not null) line += $"; the course as it was is in Archived as {archiveFileName}";
        if (pagesMadeSinceHidden == 1) line += "; 1 shared page made since the backup is now hidden from this section";
        else if (pagesMadeSinceHidden > 1) line += $"; {pagesMadeSinceHidden} shared pages made since the backup are now hidden from this section";
        if (pagesNotSaved == 1) line += "; 1 shared page could not be saved and is as it was";
        else if (pagesNotSaved > 1) line += $"; {pagesNotSaved} shared pages could not be saved and are as they were";
        return line;
    }

    /// <summary>What making room is called in the trail, in the course's own noun (#1031).</summary>
    public static string MakingRoomAct(Plantoir.Core.Models.ClassNoun noun) =>
        Plantoir.Core.Models.ClassPageSchemes.Say(noun, "making room for a class", "making room for a meeting");

    /// <summary>What a re-date is called in the trail, in the course's own noun (#1031).</summary>
    public static string ReDatingAct(Plantoir.Core.Models.ClassNoun noun) =>
        Plantoir.Core.Models.ClassPageSchemes.Say(noun, "re-dating classes", "re-dating meetings");

    /// <summary><c>class copy not made</c>, the place still held a lesson (<c>lineThePlaceIsTaken</c>).</summary>
    public static string CopyPlaceTakenLine(Plantoir.Core.Models.ClassNoun noun) =>
        Plantoir.Core.Models.ClassPageSchemes.Say(noun,
            "did not copy a class — the page the copy would have become still held a lesson, and other classes may already have moved",
            "did not copy a meeting — the page the copy would have become still held a lesson, and other meetings may already have moved");

    /// <summary><c>class copy not made</c>, the copy might have been seen (<c>lineNotCertainlyHidden</c>).</summary>
    public static string CopyNotCertainlyHiddenLine(Plantoir.Core.Models.ClassNoun noun) =>
        $"did not copy a {Plantoir.Core.Models.ClassPageSchemes.Say(noun, "class", "meeting")} — the copy could not be made certainly hidden, " +
        "and a copy of a published lesson must never arrive where students can read it";

    /// <summary>The words for `page settings left as they were`, the mac's <c>pageSettingsLeftAsTheyWereLine</c> word for word.</summary>
    public static string PageSettingsLeftAsTheyWereLine(string act, int pages) =>
        $"left the settings of {(pages == 1 ? "1 page" : $"{pages} pages")} as they were while {act}: no room at the top for a new setting";

    /// <summary>
    /// The words of <c>site built again before deploying</c> after the course
    /// and section, which <see cref="Note(Event, string, string, int, DateTime?)"/>
    /// puts in front: the contract's <c>line</c> with <c>whyWords</c> for
    /// <paramref name="reason"/>, or <c>lineWhenItHadNotBeenBuilt</c> for
    /// <c>neverBuilt</c>. A reason the contract does not name gets the
    /// toolchain's words, which is what deploy.ps1 says for a check that
    /// failed, never a sentence of its own. Pinned against the contract by
    /// <c>BuiltBeforeDeployingTrailTests</c>.
    /// </summary>
    public static string BuiltBeforeDeployingWords(string reason) => reason switch
    {
        "neverBuilt" => "built the website before deploying it — it had not been built yet",
        _ => "built the website again before deploying it — " + reason switch
        {
            "pages" => "something in the course had changed since it was last built",
            "preview" => "the last build was made by a preview",
            "clock" => "its last build was dated later than now, so the computer's clock had changed",
            "frontPageUnreadable" => "its front page could not be read",
            _ => "Plantoir had been updated since it was last built",
        },
    };

    /// <summary>Writes <c>site built again before deploying</c> for one build.</summary>
    public static void NoteBuiltBeforeDeploying(string course, int section, string reason) =>
        Note(Event.SiteBuiltAgainBeforeDeploying, BuiltBeforeDeployingWords(reason), course, section);

    public static void NoteLaunch()
    {
        Note(Event.AppOpened, "Plantoir opened — " + ProblemReportEnvironment.AppDescription);
        Note(Event.Machine, "running on " + ProblemReportEnvironment.SystemDescription);
        Note(Event.Helpers, "using " + ProblemReportEnvironment.HelperDescription);
        System.Threading.Interlocked.Exchange(ref _openedLineWritten, 1);
    }

    // 1 once this process wrote "Plantoir opened"; 1 once it wrote "Plantoir closed".
    private static int _openedLineWritten;
    private static int _closedLineWritten;

    /// <summary>
    /// "Plantoir closed — quit by the teacher · pid 4711" (#565, mac #560;
    /// <c>mustRecord</c> → "app closed"). On the SAME guard as the opened line:
    /// only a process that wrote "Plantoir opened" writes it, so a scheduled
    /// run or a marketing capture leaves no unpaired close; and only ONCE,
    /// because every window hears the end of a session and the last window's
    /// close may follow it.
    /// </summary>
    /// <param name="sessionEndingWait">Given only at the end of a session
    /// (WM_ENDSESSION), where Windows ends a process that does not answer
    /// within a few seconds (#565 plan review, item 5): the whole wait — this
    /// process's own lock and the writers' lock together — is capped at it,
    /// and the line is tried once, since there is no later moment to retry.
    /// Without it (the ordinary quit) the line waits for this process's lock
    /// as every line does, and is counted as written only once it has been.</param>
    /// <returns>True when the line was written by this call.</returns>
    public static bool NoteClosed(QuitConfirmation.ClosingReason reason, TimeSpan? sessionEndingWait = null)
    {
        if (System.Threading.Volatile.Read(ref _openedLineWritten) == 0) return false;
        string line = ClosedLine(reason, Environment.ProcessId);
        if (sessionEndingWait is { } wait)
        {
            if (System.Threading.Interlocked.Exchange(ref _closedLineWritten, 1) == 1) return false;
            return Note(Event.AppClosed, line, wait, capsThisProcess: true);
        }
        if (System.Threading.Volatile.Read(ref _closedLineWritten) == 1) return false;
        if (!Note(Event.AppClosed, line, WritersWait, capsThisProcess: false)) return false;
        System.Threading.Volatile.Write(ref _closedLineWritten, 1);
        return true;
    }

    /// <summary>A line written with its own wait for the writers' lock; true when it was written.</summary>
    private static bool Note(Event @event, string what, TimeSpan lockWait, bool capsThisProcess) =>
        Append(SafeTrailLine($"{DateText.Stamp(DateTime.Now)} · {what}", keepingLineBreaks: false), lockWait, capsThisProcess);

    /// <summary>The close line's words; the contract's <c>line</c> is this with reason "quit by the teacher".</summary>
    public static string ClosedLine(QuitConfirmation.ClosingReason reason, int processId) =>
        $"Plantoir closed — {QuitConfirmation.Words(reason)} · pid {processId}";

    /// <summary>
    /// The words of <c>action met an error</c> (#1083): <c>launch recovery met
    /// an error locking the undo list: IOException 0x80070020. It tries again
    /// at the next opening.</c> The action's key, when known, in brackets.
    /// </summary>
    internal static string ActionMetAnErrorWords(string action, string step, string? about, string? errorKind, string next)
    {
        string words = action + " met an error " + step;
        if (!string.IsNullOrEmpty(about)) words += " (" + about + ")";
        if (!string.IsNullOrEmpty(errorKind)) words += ": " + errorKind;
        return words + ". " + next;
    }

    /// <summary>The kind of an error for a trail line: its type and HResult (<c>IOException 0x80070020</c>), never its message, which can carry the home folder.</summary>
    internal static string ErrorKind(Exception error) =>
        error.GetType().Name + " 0x" + error.HResult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>For tests: forget that this process wrote either line.</summary>
    internal static void ResetOpenAndCloseForTests(bool opened)
    {
        System.Threading.Volatile.Write(ref _openedLineWritten, opened ? 1 : 0);
        System.Threading.Volatile.Write(ref _closedLineWritten, 0);
    }

    /// <summary>
    /// The one lock every WRITER of the trail takes, across processes: the
    /// app, <c>plantoir-mcp.exe</c> and a scheduled run are separate
    /// processes writing one file, and <c>lock</c> covers threads of one.
    /// </summary>
    /// <remarks>
    /// <para><b>Measured, #303 (this Windows PC: Intel Core i5-8365U, 4 cores /
    /// 8 threads, 15.7 GB, NTFS, Windows 11 Pro 25H2 build 26200,
    /// 2026-09-30).</b> Two processes calling <see cref="Note(Event, string, DateTime?)"/>
    /// 500 times each, started on the same tick, five rounds: the old
    /// <c>File.AppendAllText</c> (which opens with <c>FileShare.Read</c>, so the
    /// second writer's open throws a sharing violation into an empty
    /// <c>catch</c>) kept <b>4,444 of 5,000</b>; three processes × three lines ×
    /// 100 bursts, the mac's shape, kept <b>682 of 900</b>. With this mutex:
    /// every line, both shapes (numbers in documentation/09 → "Two writers at
    /// once").</para>
    /// <para><b>REJECTED, measured:</b> <c>FileShare.ReadWrite</c> with one
    /// <c>Write</c> per line and no lock. The issue's first candidate, on the
    /// reasoning that an append-mode write lands at end-of-file — but .NET's
    /// <c>FileMode.Append</c> opens for ordinary write and keeps its OWN
    /// position, so two writers open at the same end and the second
    /// overwrites the first: 4,512 of 5,000, and 180 of 270. A retry loop on
    /// the sharing violation was rejected unmeasured, as the issue says: a
    /// guessed delay that still drops the line after its last retry.</para>
    /// <para><c>Local\</c>, not <c>Global\</c>: the trail is per user
    /// (<c>%LOCALAPPDATA%</c>), and every writer runs in the teacher's own
    /// session. Tests redirect the PATH, not the lock — one lock for every
    /// trail file on the machine costs nothing at one line at a time.</para>
    /// </remarks>
    private const string WritersMutexName = @"Local\PlantoirActivityTrail";

    // ---- The trim (#1083, activityTrail.lineShape.trim) --------------------

    /// <summary>The days the trail keeps, counted back from its newest line.</summary>
    internal const int KeptDays = 30;
    /// <summary>A backstop for a runaway writer: past this many lines the oldest go, down to <see cref="KeptLines"/>.</summary>
    internal const int MostLines = 6000;
    internal const int KeptLines = 4000;

    /// <summary>A whole-file trim is tried after this many lines of one process, for the cap.</summary>
    private const int LinesBetweenCapChecks = 500;
    private static int _linesSinceCapCheck;

    /// <summary>
    /// <paramref name="text"/> as the trim keeps it (the mac's
    /// <c>ProblemReportStore.trimmed</c>). First the days: once the oldest
    /// line is more than half a day past <see cref="KeptDays"/> before the
    /// newest, every line older than that goes, with the untimed lines of a
    /// turn written under it. Then the cap. Neither ever takes the newest
    /// "Plantoir opened" line or what follows it, which the next launch reads
    /// to judge how that run ended (#1084), unless that run alone is past
    /// the cap.
    /// </summary>
    internal static string Trimmed(string text)
    {
        string[] lines = text.Split('\n');
        int firstKept = FirstLineWithinTheDays(lines);
        int newestOpened = NewestOpenedLine(lines);
        if (newestOpened >= 0 && firstKept > newestOpened) firstKept = newestOpened;
        if (lines.Length - firstKept > MostLines) firstKept = lines.Length - KeptLines;
        // The cap too keeps the newest run whole while that run alone is within it (the 1084 review's L1).
        if (newestOpened >= 0 && firstKept > newestOpened && lines.Length - newestOpened <= MostLines) firstKept = newestOpened;
        if (firstKept <= 0) return text;
        return string.Join("\n", lines, firstKept, lines.Length - firstKept);
    }

    /// <summary>The moment a trail line was written, read from its stamp, or null for a line with none.</summary>
    internal static DateTime? MomentOf(string line)
    {
        if (line.Length < DateText.StampFormat.Length || !char.IsDigit(line[0])) return null;
        // The culture on the same line as the read (DateTextTests' rule, #144).
        string stamp = line.Substring(0, DateText.StampFormat.Length);
        if (DateTime.TryParseExact(stamp, DateText.StampFormat, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime moment))
        {
            return moment;
        }
        return null;
    }

    private static int FirstLineWithinTheDays(string[] lines)
    {
        DateTime? newest = null;
        for (int index = lines.Length - 1; index >= 0 && newest is null; index--) newest = MomentOf(lines[index]);
        DateTime? oldest = null;
        for (int index = 0; index < lines.Length && oldest is null; index++) oldest = MomentOf(lines[index]);
        if (newest is null || oldest is null) return 0;
        DateTime cutoff = newest.Value.AddDays(-KeptDays);
        if (oldest.Value >= cutoff.AddHours(-12)) return 0;
        for (int index = 0; index < lines.Length; index++)
        {
            if (MomentOf(lines[index]) is { } moment && moment >= cutoff) return index;
        }
        return lines.Length;
    }

    private static int NewestOpenedLine(string[] lines)
    {
        for (int index = lines.Length - 1; index >= 0; index--)
        {
            if (IsOpenedLine(lines[index])) return index;
        }
        return -1;
    }

    /// <summary>True for a stamped "Plantoir opened — " line.</summary>
    internal static bool IsOpenedLine(string line) =>
        MomentOf(line) is not null && line.AsSpan(DateText.StampFormat.Length).StartsWith(" · Plantoir opened — ", StringComparison.Ordinal);

    /// <summary>
    /// Called by <see cref="Append(string, TimeSpan, bool)"/> with the writers'
    /// lock held. The whole file is read only when its first line is past
    /// the days and their slack, or every <see cref="LinesBetweenCapChecks"/>
    /// lines of this process for the cap; otherwise only its first line.
    /// </summary>
    private static void TrimIfDue(string path)
    {
        bool forTheCap = ++_linesSinceCapCheck >= LinesBetweenCapChecks;
        if (!forTheCap && !FirstLineIsPastTheDays(path)) return;
        _linesSinceCapCheck = 0;
        string text;
        using (var reading = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(reading, System.Text.Encoding.UTF8))
        {
            text = reader.ReadToEnd();
        }
        string kept = Trimmed(text);
        if (kept.Length == text.Length) return;
        byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(kept);
        using var writing = new FileStream(path, FileMode.Truncate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        writing.Write(bytes, 0, bytes.Length);
    }

    private static bool FirstLineIsPastTheDays(string path)
    {
        byte[] start = new byte[DateText.StampFormat.Length];
        int read;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            read = stream.Read(start, 0, start.Length);
        }
        DateTime? oldest = MomentOf(System.Text.Encoding.ASCII.GetString(start, 0, read));
        return oldest is { } moment && moment < DateTime.Now.AddDays(-KeptDays).AddHours(-12);
    }

    private static readonly TimeSpan WritersWait = TimeSpan.FromSeconds(5);

    private static void Append(string line) => Append(line, WritersWait, capsThisProcess: false);

    /// <param name="capsThisProcess">True for the end-of-session line only: the
    /// wait then caps this process's own lock too. Every other line waits for
    /// it as long as it takes, as before. Said by every caller, never defaulted.</param>
    /// <returns>True when the line reached the file.</returns>
    private static bool Append(string line, TimeSpan wait, bool capsThisProcess)
    {
        // The wait caps BOTH locks: this process's own (another thread may be
        // inside its own mutex wait) and the writers' mutex across processes,
        // so the end-of-session line's 500 ms is the whole wait (#565 review).
        // A line that cannot get this process's lock in time is dropped rather
        // than written beside another thread's half-written one.
        var started = System.Diagnostics.Stopwatch.StartNew();
        if (!System.Threading.Monitor.TryEnter(_lock, capsThisProcess ? wait : System.Threading.Timeout.InfiniteTimeSpan)) return false;
        try
        {
            try
            {
                string path = CurrentLogPath;
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(line + Environment.NewLine);

                using var writers = new System.Threading.Mutex(false, WritersMutexName);
                bool held = false;
                try
                {
                    TimeSpan left = capsThisProcess ? wait - started.Elapsed : wait;
                    try { held = writers.WaitOne(left > TimeSpan.Zero ? left : TimeSpan.Zero); }
                    catch (System.Threading.AbandonedMutexException) { held = true; }   // a writer died holding it: ours now

                    // Written even when the wait timed out: a line that might
                    // interleave is better than a line certainly lost. Five
                    // seconds is far beyond one line's append (sub-millisecond).
                    using var stream = new FileStream(path, FileMode.Append, FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Dispose();
                    try { TrimIfDue(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    return true;
                }
                finally
                {
                    if (held) writers.ReleaseMutex();
                }
            }
            catch
            {
                // Never fail caller if log write fails
                return false;
            }
        }
        finally
        {
            System.Threading.Monitor.Exit(_lock);
        }
    }
}
