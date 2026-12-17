using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Things the shared contract names that this app has not built yet, each one
/// NAMED, each one owned by an open issue milestoned for a LATER release than
/// the one being cut.
/// </summary>
/// <remarks>
/// <para><b>What it does.</b> Everything not listed here is asserted exactly as
/// it was before — the ledger removes named keys from one comparison and
/// touches nothing else. It is not a way of making a suite green; it is a way
/// of making a suite green <i>and</i> keeping a written obligation that fails
/// loudly the moment it is either met or withdrawn.</para>
///
/// <para><b>Three rules, and the last two are what make it short-lived.</b>
/// (a) A key that is not in the ledger is still asserted as before. (b) The
/// test FAILS if a ledgered thing has started existing on Windows, saying to
/// delete the entry — so an entry cannot outlive the fix it is waiting for.
/// (c) The test FAILS if a ledger entry names something the contract no longer
/// contains — so an entry cannot outlive the requirement either. Modelled on
/// <c>KnownToBeDropped</c> in <c>AssistSurfaceContractTests</c>, which has the
/// same mend-check and for the same reason: a list of exceptions with no way of
/// noticing it is stale becomes a record of what once went wrong.</para>
///
/// <para><b>Why this is NOT done with the contract's own <c>appliesOn</c>.</b>
/// <c>shared-rules.json</c> lets an entry say <c>appliesOn: ["mac"]</c>, and
/// <c>ContractTests.SharedRules_ActivityTrailEvents_Exist</c> honours it. That
/// is the right tool for a difference that is DELIBERATE and permanent — "built
/// site moved out of the working folder" is mac-only because Windows has never
/// built inside the working folder, so there is no moment to record. None of the
/// gaps listed below is like that. Windows OWES every one of them, on the milestone
/// its entry names, and writing <c>appliesOn: ["mac"]</c> would therefore be a lie in the file both
/// platforms read as the truth. It would also be a permanent one: <c>appliesOn</c>
/// has no mend-check, so on the day Windows implemented the event the contract
/// would still say the event was none of its business, both suites would stay
/// green, and nothing anywhere would notice. Softening the contract to quiet a
/// suite removes the very signal the contract exists to give.</para>
///
/// <para><b>A second option, rejected — declare the event with no call site.</b>
/// It has a precedent here: <c>ActivityTrail.Event</c> carries
/// <c>ItemExcluded</c>, <c>ItemReIncluded</c> and <c>RemovalBlocked</c>,
/// declared with the site-health work purely so this same trail test was green,
/// and the comment beside them disclaims itself as precedent in as many words
/// ("a note that they are owed a caller, not a precedent"). It was rejected for
/// #158 for a stronger reason than tidiness, and the difference is MEASURED
/// rather than remembered: all three were declared in <c>ef844171</c> at 08:17
/// on 2026-08-25 and all three got their first <c>ActivityTrail.Note</c> call
/// in <c>18b02264</c> at 08:45 the same morning — <b>28 minutes</b>, inside one
/// piece of work. The unit-word rename is a whole feature a MILESTONE away, so
/// the declaration would sit there with nothing to write it until v1.3.0. And
/// an event that is named but never recorded
/// tells the contract that a line exists which no teacher's trail will ever
/// carry — a green test asserting a trail that cannot happen, which is worse
/// than a red one, because the next person to ask "does Windows record this?"
/// gets yes. <c>FolderProblemFound</c> sat dead for months exactly that way. A
/// ledger entry says the opposite and says it out loud: this is NOT recorded
/// here yet, and here is who owes it.</para>
///
/// <para><b>The boundary — when an entry is allowed.</b> Only when an OPEN
/// issue, milestoned LATER than the release being cut, owns the work. Never for
/// a difference a teacher can see at the current milestone: that is a defect to
/// fix or a release to hold, and a ledger entry would be a way of shipping it
/// quietly. Never as a substitute for the issue, either — the entry names the
/// issue, and the issue is where the work is tracked. If the issue is closed,
/// or gets pulled into the release being cut, the entry goes and the assertion
/// comes back.</para>
///
/// <para><b>The catch-up to mac 1.7.1 (#481, 2026-10-15).</b> Windows is
/// catching up from 1.4.5 to the mac's 1.7.1 in batches, and an entry may name
/// work a LATER BATCH of that catch-up owns, on the milestone that work shipped
/// in on the mac (v1.5.0 … v1.7.1). Every one of those must be gone by the
/// 1.7.1 cut, and that is not left to memory:
/// <c>NamedGapLedgerTests</c> read <c>&lt;Version&gt;</c> from
/// <c>Plantoir.csproj</c> and failed for any entry whose milestone was not
/// LATER than the version being built, so setting the version to 1.7.1 turned
/// every v1.5.0–v1.7.1 entry still here red. Since #862 (2026-11-13)
/// <c>&lt;Version&gt;</c> names the release in progress, so
/// <c>NamedGapLedgerTests.EveryEntryIsOwedByAMilestoneLaterThanTheLastWindowsRelease</c>
/// compares with the last release Windows SHIPPED (<c>site.json</c> and
/// <c>updates/windows.xml</c>), and <c>publish.ps1 -Sign</c> runs it against
/// <c>&lt;Version&gt;</c> and refuses the cut. This replaced the single
/// "Windows: parity with mac v1.4.0" milestone, whose burn-down list the
/// ledger was until v1.4.0 shipped.</para>
/// </remarks>
internal static class NamedGapLedger
{
    // Area names are constants rather than loose strings so that a typo at a
    // call site is a compile error. A mistyped area would match no entry, the
    // gap would never be checked in either direction, and the entry would sit
    // here for ever — which is precisely the failure the mend-checks exist to
    // prevent.

    /// <summary><c>shared-rules.json</c> → <c>activityTrail.mustRecord</c>, by event name.</summary>
    internal const string ActivityTrailEvents = "shared-rules.json → activityTrail.mustRecord";

    /// <summary>
    /// <c>course-management.json</c> → the word keys of <c>deleteBackup</c> and
    /// <c>deleteArchive</c>, dotted (<c>deleteArchive.title</c>), read by
    /// enumeration in <c>UndoDeleteBackupStepTests</c> (#899 W9d, sweep item 1).
    /// </summary>
    internal const string DeleteWordKeys = "course-management.json → deleteBackup and deleteArchive word keys";

    /// <summary><c>shared-rules.json</c> → <c>specialNames.platformWording.keys</c>, by key.</summary>
    internal const string PlatformWordedKeys = "shared-rules.json → specialNames.platformWording.keys";

    /// <summary><c>assist-wording.json</c> → <c>wording</c>, by key: a sentence with no same-named member on <c>AssistWording</c> or <c>ClassChangeWording</c>.</summary>
    internal const string AssistWordingKeys = "assist-wording.json → wording";

    /// <summary><c>file-formats.json</c> → <c>courseConfigKeys.keys</c>, by key.</summary>
    internal const string CourseConfigKeys = "file-formats.json → courseConfigKeys.keys";

    /// <summary><c>app-rules.json</c> → <c>modelTiers.requirements</c>, by <c>rule</c>.</summary>
    internal const string ModelTierRequirements = "app-rules.json → modelTiers.requirements";

    /// <summary><c>class-planning.json</c> → <c>sectionIndexPointer.dateCases</c>, by case <c>name</c>.</summary>
    internal const string FrontPageDateCases = "class-planning.json → sectionIndexPointer.dateCases";

    /// <summary><c>class-planning.json</c> → <c>todaysClassOnTheFrontPage.wording</c>, by key: a sentence this app does not say (<c>TodaysClassContractTests.TheSentencesAreTheContracts</c>).</summary>
    internal const string TodaysClassWording = "class-planning.json → todaysClassOnTheFrontPage.wording";

    /// <summary><c>shared-rules.json</c> → <c>gradedFolders.newCourse.cases</c>, by case <c>name</c>.</summary>
    internal const string GradedFoldersNewCourseCases = "shared-rules.json → gradedFolders.newCourse.cases";

    /// <summary><c>toolchain.json</c> → <c>pins</c> that name a <c>windowsRuntimeContains</c>, by <c>pin</c>.</summary>
    internal const string ToolchainRuntimePins = "toolchain.json → pins (windowsRuntimeContains)";

    /// <summary><c>assist-cases.json</c> → <c>scenarios.cases</c>, by case <c>name</c>.</summary>
    internal const string AssistScenarios = "assist-cases.json → scenarios.cases";

    /// <summary><c>course-management.json</c> → <c>backups.pruneCases</c>, by case <c>name</c>.</summary>
    internal const string BackupPruneCases = "course-management.json → backups.pruneCases";

    /// <summary><c>course-management.json</c> → <c>backups.restoreWholeCourse.faultCases</c>, by case <c>name</c> (<c>RestoreWholeCourseContractTests.EveryFaultCase</c>).</summary>
    internal const string RestoreWholeCourseFaultCases = "course-management.json → backups.restoreWholeCourse.faultCases";

    /// <summary><c>course-management.json</c> → <c>backups.restoreWholeCourse.wording</c>, by key; <c>joins</c> is no sentence and is not listed (<c>RestoreWholeCourseContractTests.EveryOtherWordingKeyIsHeldByName</c>).</summary>
    internal const string RestoreWholeCourseWording = "course-management.json → backups.restoreWholeCourse.wording";

    /// <summary><c>course-management.json</c> → <c>backups.restoreWholeCourse.reasonCases</c>, by case <c>name</c> (<c>RestoreWholeCourseContractTests.EveryReasonCase</c>).</summary>
    internal const string RestoreWholeCourseReasonCases = "course-management.json → backups.restoreWholeCourse.reasonCases";

    /// <summary><c>course-management.json</c> → <c>backups.restoreWholeCourse.recoveryCases</c>, by case <c>name</c>: a row marked <c>"kind": "section"</c> (the mac's u7-6a: a one-section restore writes #909's record and is settled by the same rule) whose record this app does not write yet, because its <see cref="Plantoir.Core.Models.RestoreRecord"/> has no <c>section</c> or <c>route</c> key. A held row must still stop at that key (<c>RestoreWholeCourseContractTests.EveryRecoveryCase</c>); the rule's decision is asserted for every row, held or not.</summary>
    internal const string RestoreWholeCourseRecoveryCases = "course-management.json → backups.restoreWholeCourse.recoveryCases";

    /// <summary><c>course-management.json</c> → <c>zipNames.cases</c>, by case <c>name</c> (the file name).</summary>
    internal const string ZipNameCases = "course-management.json → zipNames.cases";

    // Wired in by step 0 of v2.0.0 (2026-11-13, #787): every area below holds
    // only what a later piece of the same release builds, and each is read by
    // the test named in its summary.

    /// <summary><c>assist-wording.json</c> → <c>wording</c>, by key: a sentence this app HAS a member for and says in older words (<c>ContractTests.SaidAsTheContract</c>); a held sentence must still differ.</summary>
    internal const string AssistWordingSaidDifferently = "assist-wording.json → wording (said in older words here)";

    /// <summary><c>app-rules.json</c> → <c>credentialPrompts.cases</c>, by <c>prompt</c>: a prompt that matches no request here yet (<c>ContractTests.AppRules_CredentialPrompts_MatchesContract</c>); a held prompt must match nothing.</summary>
    internal const string CredentialPromptCases = "app-rules.json → credentialPrompts.cases";

    /// <summary><c>app-rules.json</c> → <c>credentialRequests.requests</c> and <c>credentialPrompts.everyRequest</c>, by <c>name</c> (<c>ContractTests.AppRules_CredentialRequests_MatchesContract</c>, <c>PublishAndLauncherContractTests.EachCredentialIsHiddenOrShownAsTheContractSays</c>).</summary>
    internal const string CredentialRequestNames = "app-rules.json → credentialRequests.requests";

    /// <summary><c>app-rules.json</c> → <c>launcherFlags.preview</c>, by the flag's name before the space (<c>ContractTests.AppRules_LauncherFlags_MatchesContract</c>).</summary>
    internal const string PreviewLauncherFlags = "app-rules.json → launcherFlags.preview";

    /// <summary><c>app-rules.json</c> → <c>launcherFlags.deployExtras</c>, by the flag's name before the space (<c>PublishAndLauncherContractTests.TheDeployLauncherAcceptsTheExtraFlagsTheContractGivesIt</c>).</summary>
    internal const string DeployLauncherExtras = "app-rules.json → launcherFlags.deployExtras";

    /// <summary><c>shared-rules.json</c> → <c>deployWhileItsSectionDeploys.sentences.launcher</c>, by key: a launcher line the app cannot read as its refusal yet (<c>DeployWhileItsSectionDeploysTests.EveryLauncherSentenceCarriesAMarkerTheAppReads</c>).</summary>
    internal const string LauncherRefusalSentences = "shared-rules.json → deployWhileItsSectionDeploys.sentences.launcher";

    /// <summary><c>shared-rules.json</c> → <c>referenceCourses.codeUniqueWithinAGroup.cases</c>, by case <c>name</c> (<c>ReferenceCourseTests.ACodeIsUniqueWithinOneSchoolYearGroup</c>).</summary>
    internal const string ShelfCodeCases = "shared-rules.json → referenceCourses.codeUniqueWithinAGroup.cases";

    /// <summary><c>shared-rules.json</c> → <c>referenceCourses.wording</c>, by key: missing here or said differently (<c>ReferenceCourseTests.EverySentenceIsTheContracts</c>).</summary>
    internal const string ShelfWording = "shared-rules.json → referenceCourses.wording";

    /// <summary><c>shared-rules.json</c> → <c>referenceCourses.importing.wording</c>, by key: missing here or said differently (<c>ReferenceImportTests.EverySentenceIsTheContracts</c>).</summary>
    internal const string ImportWording = "shared-rules.json → referenceCourses.importing.wording";

    /// <summary><c>shared-rules.json</c> → <c>referenceCourses.replacing.wording</c>, by key: a sentence of Replace It…, which Windows does not have yet (<c>ContractTests.SharedRules_AlreadyBeingReplaced_IsHeldForReplace</c>).</summary>
    internal const string ReplaceWording = "shared-rules.json → referenceCourses.replacing.wording";

    /// <summary><c>shared-rules.json</c> → <c>startOfYear.wording</c>, by key: a sentence the Get Ready sheet does not say yet (#899's restore offer).</summary>
    internal const string StartOfYearSheetWording = "shared-rules.json → startOfYear.wording";

    /// <summary><c>shared-rules.json</c> → <c>linksChecklist.wording</c>, by key: a sentence the links checklist does not say yet (<c>LinksChecklistWordingContractTests.EveryKeyIsAMemberWithTheContractsWords</c>).</summary>
    internal const string LinksChecklistSheetWording = "shared-rules.json → linksChecklist.wording";

    /// <summary>shared-rules.json → undo.wording: a sentence Windows does not say yet (read by <c>UndoWordingHeldHereTests</c>).</summary>
    internal const string UndoWordingHeldHere = "shared-rules.json → undo.wording";

    /// <summary><c>shared-rules.json</c> → <c>subjectMenus.items</c>, by item name (both facts of <c>SubjectMenusContractTests</c>).</summary>
    internal const string SubjectMenuItems = "shared-rules.json → subjectMenus.items";

    /// <summary><c>shared-rules.json</c> → <c>specialNames.platformWording.machine.usedIn</c>, by entry (<c>MachineWordContractTests.EverySentenceTheContractWritesWithTheMachineIsSaidFilled</c>).</summary>
    internal const string MachineWordUsedIn = "shared-rules.json → specialNames.platformWording.machine.usedIn";

    /// <summary><c>app-rules.json</c> → <c>outsideAgents.planAUnit.buttons</c>, by <c>assistant</c> (<c>PlanAUnitTests.TheWordsAreTheContracts</c>).</summary>
    internal const string PlanAUnitButtons = "app-rules.json → outsideAgents.planAUnit.buttons";

    // Wired in by #884's first part (2026-11-13, after the mac's #783 and
    // #850 merged): each area below holds only what #884 or #889 builds.

    /// <summary>
    /// <c>app-rules.json</c> → <c>outsideAgents.agents</c>, by agent <c>key</c>: an
    /// outside door this app does not have yet. "Has it" is read from
    /// <c>SubjectMenuRules.ReviseTarget</c> and <c>CourseActivity.ReviseItem</c>
    /// (<see cref="OutsideDoorsHeld"/>), so the entry closes the day either
    /// gains the door. Read by <c>CodexLauncherTests.TheOutsideDoorsPassWhatTheContractSays</c>,
    /// <c>ContractTests.TheOutsideAgentsMenuTitles_AreTheContracts</c>,
    /// <c>FixWithAssistantContractTests.PiecesAndBoundsAreTheContracts</c> (the
    /// <c>fixWith.buttons</c>, keyed alike), <c>SubjectMenusContractTests.Situation</c>
    /// (<c>reviseBlocked</c>) and <c>DoorCourseHoldTests.TheReviseCasesAreTheContracts</c>
    /// (a case's <c>item</c>).
    /// </summary>
    internal const string OutsideDoors = "app-rules.json → outsideAgents.agents";

    /// <summary><c>shared-rules.json</c> → <c>subjectMenus.situationKeys</c>, by key: a situation this app cannot be in yet, so a case that names it is not run (<c>SubjectMenusContractTests</c>, <c>SidebarDeleteKeyContractTests</c>).</summary>
    internal const string SubjectMenuSituationKeys = "shared-rules.json → subjectMenus.situationKeys";

    /// <summary><c>shared-rules.json</c> → <c>activityTrail.mustRecord</c>, by event: an event this app records, whose <c>line</c> it writes in older words (<c>DoorCourseHoldTests.TheTrailLineIsTheContracts</c>); a held line must still differ.</summary>
    internal const string TrailLineSaidDifferently = "shared-rules.json → activityTrail.mustRecord line (said in older words here)";

    /// <summary><c>app-rules.json</c> → <c>outsideAgents.fixWith.greetingCases</c>, by case <c>name</c>: a message carrying a sentence the mac added to Fix with…'s text that this app does not say yet, held while it is the contract's message with exactly that sentence left out (<c>FixWithAssistantContractTests.GreetingCases</c>, <c>HeldGreetingCasesAreStillTheContracts</c>). Empty since #895 brought <c>greetingHandoutsSentence</c> here (its six cases were the first held); kept, with its hook, for the next such sentence.</summary>
    internal const string FixWithGreetingCases = "app-rules.json → outsideAgents.fixWith.greetingCases";

    /// <summary>
    /// <c>app-rules.json</c> → <c>outsideAgents.fixWith</c>, by key: a sentence of
    /// the Fix with… buttons this app says only in part, because the rest names
    /// something it does not have yet (<c>FixWithAssistantContractTests.PiecesAndBoundsAreTheContracts</c>).
    /// A held sentence must still differ from the contract's (Windows' machine
    /// word filled in), and must be exactly its first sentence. Wired in by
    /// #990's Windows half (2026-11-19) for <c>notInstalledHelp</c>.
    /// </summary>
    internal const string FixWithWordsSaidDifferently = "app-rules.json → outsideAgents.fixWith (said in part here)";

    /// <summary>
    /// <c>windows-app/test_launcher_rules.ps1</c>'s rows, by <c>"&lt;list&gt;\t&lt;name&gt;"</c>,
    /// the list spelled as the runner's <c>Report</c> names it (per launcher:
    /// <c>deployWhileItsSectionDeploys/deploy.ps1</c>, …). Handed to the runner by
    /// <c>LauncherRulesContractTests</c> in <c>PLANTOIR_LEDGERED_LAUNCHER_CASES</c>;
    /// a held row prints <c>ledgered</c> while it fails in the shape it is held
    /// for, and <c>CLOSED</c> (a failure) the day it passes.
    /// </summary>
    internal const string LauncherRunnerRows = "windows-app/test_launcher_rules.ps1 → Report rows";

    // Wired in by #868's held-by-name piece (2026-11-13, after the mac's
    // #835 part 3, #855, #839 and #902 merged).

    /// <summary>
    /// <c>shared-rules.json</c> → <c>quittingWhileWorkIsUnderWay.cases</c>, by case
    /// <c>name</c>: a case naming <c>assistantsBeingSetUp</c>, which this app
    /// cannot have yet (<c>QuitConfirmationTests.EveryQuitCaseIsDecidedAsTheContractSays</c>).
    /// A held case must name a set-up and must still be decided DIFFERENTLY
    /// here; every other case is asserted exactly.
    /// </summary>
    internal const string QuitCases = "shared-rules.json → quittingWhileWorkIsUnderWay.cases";

    // Wired in by the fourth hold of the night (2026-11-14, branch
    // issue/hold4-after-the-macs-fourteen, after the mac's fourteen pieces
    // merged at cadd8eb11): each area below holds only what a named
    // `windows` issue of v2.0.0 builds.

    /// <summary>
    /// <c>shared-rules.json</c> → <c>subjectMenus.items</c>, by item name: an item
    /// the contract RENAMED that this app still carries under its older name,
    /// which <see cref="SubjectMenuItemsOlderNames"/> gives. Read by both facts
    /// of <c>SubjectMenusContractTests</c>: the older name must be here and gone
    /// from the contract, it stands in the held name's place in the item list,
    /// and it must be enabled exactly where every case enables the held name.
    /// </summary>
    internal const string SubjectMenuItemsUnderAnOlderName = "shared-rules.json → subjectMenus.items (said under an older name here)";

    // Wired in by the mac's u7-21 for #899 (2026-12-17): the contract
    // WITHDREW these, and this app still has them until its own copy of
    // u7-21 takes them out. Checked by StillHereAfterTheContractWithdrewIt.

    /// <summary><c>shared-rules.json</c> → <c>subjectMenus.items</c>, by item name: an item the contract withdrew that this app still has (<c>SubjectMenusContractTests</c>, <c>SubjectMenuLayoutContractTests</c>).</summary>
    internal const string SubjectMenuItemsStillHere = "shared-rules.json → subjectMenus.items (withdrawn there, still here)";

    /// <summary><c>shared-rules.json</c> → <c>subjectMenus.situationKeys</c>, by key: a situation the contract withdrew that this app still reads; a case cannot name it, so it is false in every case (<c>SubjectMenusContractTests</c>).</summary>
    internal const string SubjectMenuSituationKeysStillHere = "shared-rules.json → subjectMenus.situationKeys (withdrawn there, still here)";

    /// <summary><c>shared-rules.json</c> → <c>startOfYear.wording</c>, by key: a sentence the contract withdrew that this app still says (<c>StartOfYearTests.EverySentenceIsTheContracts</c>).</summary>
    internal const string StartOfYearWordingStillHere = "shared-rules.json → startOfYear.wording (withdrawn there, still here)";

    /// <summary><c>assist-wording.json</c> → <c>wording</c>, by key: a sentence the contract withdrew that this app still says (<c>ContractTests.AssistWording_MatchesContract</c>).</summary>
    internal const string AssistWordingStillHere = "assist-wording.json → wording (withdrawn there, still here)";

    /// <summary><c>assist-cases.json</c> → <c>undoFiles.presses</c> steps, by field: a field the contract withdrew that this app still answers (<c>UndoFilesContractTests</c>).</summary>
    internal const string UndoPressFieldsStillHere = "assist-cases.json → undoFiles.presses steps (withdrawn there, still here)";

    /// <summary>
    /// <c>app-rules.json</c> → <c>credentialRequests.requests</c>, by <c>name</c>: a
    /// request this app has whose <c>explanation</c> or <c>steps</c> it says in
    /// older words (<c>ContractTests.AppRules_CredentialRequests_MatchesContract</c>).
    /// A held request must still differ there, keeps the contract's number of
    /// steps, and has every other field compared exactly.
    /// </summary>
    internal const string CredentialRequestsSaidDifferently = "app-rules.json → credentialRequests.requests (said in older words here)";

    /// <summary>
    /// <c>app-rules.json</c> → <c>failureExplanations.cases</c>, by the case's
    /// <c>why</c> up to its first colon (the cases carry no name): an output
    /// this app does not recognise yet (<c>ContractTests.AppRules_FailureExplanations_MatchesContract</c>).
    /// A held case must be explained by NOTHING here, the contract's honest
    /// fallback (the raw output is shown), never by some other sentence.
    /// </summary>
    internal const string FailureExplanationCases = "app-rules.json → failureExplanations.cases (by why, to its first colon)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>sectionProblems.kinds</c>, by <c>kind</c>: a
    /// Problems-tab kind this app has no label for yet
    /// (<c>SectionProblemsContractTests.KindsAndScopesAreTheContracts</c>,
    /// <c>TheRulesAreTheContracts</c>). "Has it" is <c>SectionProblemsWording.KindLabels</c>.
    /// </summary>
    internal const string SectionProblemKinds = "shared-rules.json → sectionProblems.kinds";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>printablePages.agentGuidance.words</c>, by
    /// key: a sentence of the guidance sheet this app says in older words
    /// (<c>AgentGuidanceTests.TheAskWordsAreTheContractsAndNameNoMachinery</c>);
    /// a held sentence must still differ, and is still checked for the machinery.
    /// </summary>
    internal const string AgentGuidanceWordsSaidDifferently = "shared-rules.json → printablePages.agentGuidance.words (said in older words here)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>workLeases.liveness.cases</c>, by case
    /// <c>name</c>: a case this app decides the other way today
    /// (<c>WorkLeaseContractTests.EveryLivenessCaseIsDecidedAsTheContractSays</c>).
    /// A held case must still be decided opposite to <c>expect</c>, and the
    /// number met must equal the entries; every other case is decided exactly.
    /// </summary>
    internal const string LeaseLivenessCases = "shared-rules.json → workLeases.liveness.cases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.checkCases</c>, by case <c>name</c>:
    /// a case whose op is of a kind this app's reader does not know yet (U2's
    /// six kinds, Windows' W6). A held case must still be answered
    /// <c>notReadable</c> both ways here, never guessed at, and must still
    /// differ from the contract (<c>UndoCheckContractTests.EveryCheckCase</c>).
    /// </summary>
    internal const string UndoCheckCases = "shared-rules.json → undo.checkCases";

    /// <summary>
    /// <c>file-formats.json</c> → <c>undoJournal.folding.moves</c>, each row keyed
    /// <c>from --on--&gt; to</c> (<c>UndoFoldMovesContractTests.TheTableIsTheContracts</c>):
    /// a row the mac's fold has and Windows' <c>UndoFold.Moves</c> does not yet.
    /// </summary>
    internal const string UndoFoldMoves = "file-formats.json → undoJournal.folding.moves";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.checkCases</c>, by case <c>name</c>:
    /// an editJSON case whose file or key path this app is not measured to
    /// read as the mac's Foundation reads it (#899 W6 review 2). A held case
    /// must be answered <c>cannotTell</c> both ways here, never judged, and
    /// must still differ from the contract (<c>UndoCheckContractTests.EveryCheckCase</c>).
    /// </summary>
    internal const string UndoCheckCasesRefusedHere = "shared-rules.json → undo.checkCases (refused here as cannot tell)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.checkCases</c>, by case <c>name</c>:
    /// a move case this app reads and judges, whose places the mac lists by
    /// the course-folder rule (U4d-6x: from and to both a course's own folder)
    /// and this app lists every item at, as before. A held case must still be
    /// answered <c>changedSince</c> both ways here, the verdict listing every
    /// item gives, and must still differ from the contract
    /// (<c>UndoCheckContractTests.EveryCheckCase</c>).
    /// </summary>
    internal const string UndoCheckCasesListedEveryItem = "shared-rules.json → undo.checkCases (every item listed here)";

    /// <summary>
    /// <c>undo-json-cases.json</c> → <c>editJSONCases</c>, by case
    /// <c>name</c>: a move whose bytes the mac writes and this app is not
    /// measured to write the same (#899 W6 review 2). A held case must be
    /// REFUSED here (no bytes at all, never bytes of its own), and the
    /// contract's result must still be bytes (<c>UndoOpKindsContractTests.EveryEditJsonCase</c>).
    /// </summary>
    internal const string UndoEditJsonCasesRefusedHere = "undo-json-cases.json → editJSONCases (refused here)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.stackCases</c>, by case <c>name</c>:
    /// a case that needs a call or a key this replay does not know yet (U2's
    /// op kinds, W6). A held case must still stop at that call or key
    /// (<c>UndoStackContractTests.EveryStackCase</c>).
    /// </summary>
    internal const string UndoStackCases = "shared-rules.json → undo.stackCases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.stepCases</c>, by case <c>name</c>:
    /// a case whose <c>step</c> this replay does not make yet (the mac's
    /// u7-9: a deploy set for later, set again or cancelled). A held case
    /// must still stop at the key or step it does not know
    /// (<c>UndoStepContractTests.EveryStepCase</c>).
    /// </summary>
    internal const string UndoStepCases = "shared-rules.json → undo.stepCases";

    /// <summary>
    /// <c>undo-traces.json</c> → <c>traces</c>, by trace <c>name</c>: a trace
    /// holding a call this replay does not know yet (U2's <c>move</c>, W6).
    /// A held trace is still replayed and asserted call by call up to that
    /// call, and must still stop there (<c>UndoTraceContractTests.EveryCallOfEveryTrace</c>).
    /// </summary>
    internal const string UndoTraces = "undo-traces.json → traces";

    /// <summary>
    /// <c>undo-traces.json</c> → <c>actionTraces</c>, by trace <c>name</c>: a
    /// trace whose recorded step has <c>moves</c> (U3b's rollover, W7c),
    /// which this replay does not make yet (a step with <c>members</c> it
    /// makes as its recorded ops since W8-11, Add folder's <c>trees</c> by the
    /// Windows action since W8-13, and Rename folder's <c>folderMoves</c> by
    /// the Windows action, each folder laid at its from, since W8b-16). A held trace must still stop
    /// at its step (<c>UndoActionTraceContractTests.EveryCallOfEveryActionTrace</c>).
    /// </summary>
    internal const string UndoActionTraces = "undo-traces.json → actionTraces";

    /// <summary>
    /// <c>undo-action-steps.json</c> → <c>steps</c>, by step <c>name</c>
    /// (#899 W7b1): a recorded step whose Windows action does not make its
    /// step through the door yet, so the Windows action run on the mac's
    /// fixture (<c>UndoActionStepsOnWindowsTests.TheWindowsActionLeavesTheRecordedStep</c>)
    /// leaves no such step. A held step must still fail there.
    /// </summary>
    internal const string UndoActionStepsOnWindows = "undo-action-steps.json → steps (the Windows action on the mac's fixture)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>obsidianAddOnsForFigures.vaultCases</c>,
    /// by case <c>name</c> (#899 U4d-9): a case whose outcome the mac's one
    /// step changed and Windows' install does not meet yet
    /// (<c>ObsidianFigureAddOnsTests.EveryVaultCase</c>). A held case must
    /// still fail there.
    /// </summary>
    internal const string ObsidianVaultCases = "shared-rules.json → obsidianAddOnsForFigures.vaultCases";

    /// <summary>
    /// <c>class-planning.json</c> → <c>duplicatingAsTheNextClass.cases</c>, by
    /// case <c>name</c>: a case whose <c>expectUndoEntries</c> this app does
    /// not record, because the entry is the old in-memory list's and Windows'
    /// final form is the journal step (W7 for #899). A held case must still
    /// record NO entry here, and everything else it says is asserted exactly
    /// (<c>AddClassContractTests.TheMenusCopyIsTheContracts</c>). Wired in by
    /// #927 (2026-11-20).
    /// </summary>
    internal const string MenuCopyUndoEntries = "class-planning.json → duplicatingAsTheNextClass (expectUndoEntries)";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.recoveryCases</c>, by case <c>name</c>:
    /// a case that needs a key this replay does not check yet (U2b's
    /// <c>withAMove</c>, <c>withATree</c>, <c>withAPreference</c>,
    /// <c>recoveredBy</c>: W6). A held case must still stop at that key
    /// (<c>UndoRecoveryContractTests.EveryRecoveryCase</c>).
    /// </summary>
    internal const string UndoRecoveryCases = "shared-rules.json → undo.recoveryCases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.listingCases</c>, by case <c>name</c>:
    /// a case that needs a key this replay does not check yet (the mac's
    /// U4c-5 <c>place</c> and <c>recordedTree</c>: a course's own folder
    /// leaves out its built site). A held case must still stop at that key
    /// (<c>UndoOpKindsContractTests.EveryListingCase</c>).
    /// </summary>
    internal const string UndoListingCases = "shared-rules.json → undo.listingCases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.trashCases</c>, by case <c>name</c>:
    /// the mac's U5a <c>trash</c> op (a file moved to the Trash, put back by
    /// one rename). Windows reads <c>trash</c> since W9a (Win-7): no row is held.
    /// </summary>
    internal const string UndoTrashCases = "shared-rules.json → undo.trashCases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.storeHeldCases</c>, by case <c>name</c>:
    /// the mac's U5d <c>storeHeld</c> op (a step holds pictures of the 785
    /// store). Windows reads <c>storeHeld</c> since W9b (Win-8): no row is held.
    /// </summary>
    internal const string UndoStoreHeldCases = "shared-rules.json → undo.storeHeldCases";
    internal const string UndoHeldByCases = "shared-rules.json → undo.heldByCases";
    internal const string UndoReplaceContentsCases = "shared-rules.json → undo.replaceContentsCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.replacementPairCases</c>, by case <c>name</c>: the mac's u7-7a replacement pair (a removeTree then a createTree at one path, judged and moved as one). Windows' reader still reads two ops at one path as an unreadable step, so every row is held.</summary>
    internal const string UndoReplacementPairCases = "shared-rules.json → undo.replacementPairCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.reachCases</c>, by case <c>name</c>: the mac's u7-18, where a step's working folder is looked for (its own path first, then the ONE File ▸ Open Recent folder carrying its id). Windows looks only at the step's own path until its copy, so every row is held.</summary>
    internal const string UndoReachCases = "shared-rules.json → undo.reachCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.holdCases</c>, by case <c>name</c>: the mac's u7-12, an Undo or Redo takes the work lease its step's <c>holds</c> names while it runs, and is not available while anything else holds it. Windows takes no lease for an Undo until its copy, so every row is held.</summary>
    internal const string UndoHoldCases = "shared-rules.json → undo.holdCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.menuAnswerCases</c>, by case <c>name</c>: the mac's u7-13, what Edit ▸ Undo and Edit ▸ Redo show for the front window (greyed plain, greyed titled, or enabled and titled, the course in brackets for another course or window), computed off the UI thread. Windows has no Edit ▸ Undo until its copy, so every row is held.</summary>
    internal const string UndoMenuAnswerCases = "shared-rules.json → undo.menuAnswerCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.menuTitleCases</c>, by action key (with " section N" for a row that carries a section): the mac's u7-13, each step's Undo and Redo title. Windows names no step until its copy, so every row is held.</summary>
    internal const string UndoMenuTitleCases = "shared-rules.json → undo.menuTitleCases";

    /// <summary><c>shared-rules.json</c> → <c>undo.replaceContentsSectionShapeCases</c>, by case <c>name</c>: the mac's u7-6b-1 <c>replaceContents</c> at a section's own folder with <c>outside</c>. Windows' reader treats <c>replaceContents</c> as unknown until W9, so every row is held.</summary>
    internal const string UndoReplaceContentsSectionShapeCases = "shared-rules.json → undo.replaceContentsSectionShapeCases";

    /// <summary>
    /// <c>shared-rules.json</c> → <c>undo.deployOfferCases</c>, by case <c>name</c>:
    /// the mac's U6a offer to deploy a section after a live Undo. Windows has
    /// no copy of U6 yet, so every row is held.
    /// </summary>
    internal const string UndoDeployOfferCases = "shared-rules.json → undo.deployOfferCases";

    /// <summary>
    /// The older name each <see cref="SubjectMenuItemsUnderAnOlderName"/> entry
    /// is said under here. Every entry has exactly one, and every name here has
    /// an entry (<c>NamedGapLedgerTests</c>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> SubjectMenuItemsOlderNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Empty since #927 brought Add Class… (2026-11-20); kept, with its
            // hook, for the next item the contract renames.
        };

    // The milestones, spelled EXACTLY as their GitHub titles. NamedGapLedgerTests
    // parses each entry's milestone as a version and requires it to be LATER
    // than the last Windows release (and, at a signed cut, than
    // Plantoir.csproj's <Version>, #862); anything that is not a version fails
    // there. (Until 2026-10-15 every entry named one milestone, "Windows:
    // parity with mac v1.4.0", and the ledger was its burn-down list.)
    private const string V150 = "v1.5.0";
    private const string V171 = "v1.7.1";
    private const string V180 = "v1.8.0";
    private const string V191 = "v1.9.1";
    private const string V193 = "v1.9.3";
    private const string V200 = "v2.0.0";

    /// <summary>
    /// One thing the contract names and this app does not have yet.
    /// </summary>
    /// <param name="Area">Which contract list the key belongs to.</param>
    /// <param name="Key">The event name or sentence key, spelled as the contract spells it.</param>
    /// <param name="Issue">The open GitHub issue that owns the work.</param>
    /// <param name="Milestone">The milestone that issue carries, spelled as its
    /// GitHub title ("v1.6.0"). It must be LATER than the last release Windows
    /// shipped, which <c>NamedGapLedgerTests</c> checks in every run, and later
    /// than <c>Plantoir.csproj</c>'s <c>&lt;Version&gt;</c> at a signed cut,
    /// where <c>publish.ps1 -Sign</c> refuses an entry still here
    /// (<c>contracts/README.md</c> → "Named gaps").</param>
    /// <param name="Reason">Why it is not built here yet, in a sentence.</param>
    internal sealed record Entry(string Area, string Key, int Issue, string Milestone, string Reason);

    /// <summary>Several keys of one area owned by one issue, for one reason.</summary>
    private static IEnumerable<Entry> Owed(string area, int issue, string milestone, string reason, params string[] keys) =>
        keys.Select(key => new Entry(area, key, issue, milestone, reason));

    // Reasons, one per owning issue, as `private const string` beside the
    // milestones above. EMPTY since 2026-11-10, when #720 took mac #698's
    // regenerated contract (obsidianIsNotOnThisMachine, said with {machine}
    // filled) and deleted the two entries #690 had held against #698 (v1.9.1)
    // from 2026-10-28: obsidianIsNotOnThisMac and the scenario "open in
    // Obsidian on a Mac without Obsidian presses nothing (#610)". Empty
    // before that from 2026-10-22, when #581 landed its four Obsidian
    // add-on events (held open earlier that day); empty from 2026-10-16, when
    // #548 closed the sixteen plan-table sentences (mac #524) that #551's
    // piece held open that morning; and empty from 2026-10-15, when the
    // catch-up to mac 1.7.1, #481, closed its last two.
    //
    // Two held open by #734 on 2026-11-11, for the Windows 1.9.3 catch-up:
    // each is a later piece of the same release, so each goes when that piece
    // lands (and this test fails, saying so, the moment its event exists).
    // #736's ("asked an assistant to fix problems") went the same day, with
    // the Fix with… buttons that write it.

    // Step 0 of v2.0.0 (2026-11-13, #787): the reds the mac's v2.0.0 work
    // brought, each owned by the open `windows` issue that builds it later in
    // the same run. Each piece deletes its own entries as it lands, and the
    // ledger fails, naming the entry, the moment a held thing exists here.
    private const string Reason801 = "the course's Planning tab, its unit plans and Plan a Unit are #801's piece of v2.0.0, not built here yet";
    private const string Reason811 = "a section's Coverage tab is #811's piece of v2.0.0, not built here yet";
    private const string Reason820 = "Open in Browser on a unit plan is #820's piece of v2.0.0, not built here yet";
    private const string Reason823 = "making a course straight onto the reference shelf and importing a backup or archive zip are #823's piece of v2.0.0; until it lands Windows cannot import a zip, so its own import sentence is the true one";
    private const string Reason824 = "sharing a course's unit plans (with #848's look before a share) is #824's piece of v2.0.0, not built here yet";
    private const string Reason826 = "replacing a reference course is #826's piece of v2.0.0, not built here yet";
    private const string Reason827 = "the groups a teacher makes on the reference shelf are #827's piece of v2.0.0, not built here yet";
    private const string Reason884 = "GitHub Copilot as a third outside assistant (the mac's #783) is #884's piece of v2.0.0; Windows has no Copilot door yet";

    // #884's first part (2026-11-13): the mac's #783 and #850 merged into dev.
    private const string Reason884Door = "GitHub Copilot as a third outside door (its launcher, detection, menu items and buttons) is #884's piece of v2.0.0, not built here yet";
    private const string Reason884Naming = "naming the assistant at work through {assistant} needs plantoir-mcp to write the door's key as the assist lease's fifth line (#884 item 7, with WorkLease); until then every Windows hold names none, and the contract's anyAssistant for that names GitHub Copilot, which a Windows teacher cannot open yet, so the older 'Claude or Codex' words stay the true ones";

    // #868's held-by-name piece (2026-11-13): the mac's #835 part 3 and #855 merged into dev.
    private const string Reason868Sections = "a build, preview or deploy holding only its own section (a work lease's sixth line, the mac's #835 part 3) is #868's piece of v2.0.0; until it lands every Windows lease holds the whole course and a lease's sixth line is read as course-wide, so no hold here is ever on one section and the course-wide sentence is the true one";
    private const string Reason903 = "setting up Claude Code, Codex or GitHub Copilot from Settings (the mac's #855) is #903's piece of v2.0.0; Windows has no set-up yet, so none can be under way, recorded or quit through";
    private const string Reason903SetUpItem = "a Fix with… button dimmed because its assistant is missing names Settings ▸ Other Assistants in its second sentence (the mac's #990), the page Revise With ▸ Set Up an Assistant… opens; that page and the set-up behind it are #903's piece of v2.0.0, so until it lands Windows says the first sentence alone rather than send a teacher looking for a page that is not there";

    // The fourth hold (2026-11-14): the mac's fourteen pieces merged at cadd8eb11.
    private const string Reason920 = "the invented sample names on the surname and website-address sheets (the mac's #891) are #920's piece of v2.0.0, with the colour pickers and the switch; until it lands Windows' sheets carry the older example names, which name nothing a teacher acts on";
    private const string Reason921 = "Settings ▸ Deploying, the tokens checked before they are saved and the Cloudflare token's end date (the mac's #696), are #921's piece of v2.0.0; until it lands Windows shows no end date and warns of none, so its older words for the TTL step are the true ones, and it records, says and explains none of the pane's events, problems or refusals";
    private const string Reason936 = "PhET simulations and the kept-downloads folder (the mac's #674) are #936's piece of v2.0.0; until it lands Windows reads no PLANTOIR_DOWNLOADED: line, explains no stop for a simulation (the raw output is shown) and has no Science simulation row on the Problems tab";
    // The same hold, after the mac's stack 13 (956defd43, #800, #829, #897 piece B, #904).
    private const string Reason829 = "a lease whose start is in WHOLE seconds, compared on whole seconds (the one deploy.sh writes since the mac's #829), is #956's piece of v2.0.0 (Windows' issue for the mac's #829, now closed); until it lands nothing on Windows writes such a lease (deploy.ps1 takes none yet, and this app's own leases carry the start to the microsecond), so no hold here is read as gone this way";
    // The same hold, brought up to dev 39d83a0a7 (2026-11-18): stack 14's #901 piece 901a and #952.
    // #873 re-cut (2026-12-07): one reason per piece that owns the rest of restoreWholeCourse.
    private const string Reason873R5wNoAssistantSafetyCopy = "the assistant window's form of the held-file sentence: no assistant tool on Windows makes a safety copy of a whole course before a restore (873-R5w searched Assist and the assistant window; Get Ready's Restore Course is the app's own restore and shows the app's alert), so there is nowhere on Windows that says it yet";
    private const string Reason901 = "a built site that leaves off the course's files no published page uses, with its trail line and the build that stops at the follow limit (the mac's #901 piece 901a, shared code in build_site.py and site_files.py), is #901's piece of v2.0.0 to check and finish on Windows; until it lands this app records no 'site leaves off files' line and explains no follow-limit stop (the raw output is shown, the contract's honest fallback)";
    private const string Reason921NetlifyStep = "the Netlify token's TTL step now says that the next deploy names a saved token that no longer works and that Settings shows whether it still works (the mac's #696, corrected by #952); Windows' Settings shows neither until #921 lands, so its older words for that step are the true ones here";
    private const string Reason899Measured = "Windows refuses these editJSON cases until its key order and number reading are measured to match the mac's Foundation (#899 W6 review 2): the mac sorts keys beyond ASCII by Unicode collation, takes canonically equivalent keys (an accent written two ways, the Kelvin sign and K) and a key or text with a byte-order mark in front for one, and reads a number with an exponent and more than 17 digits, or more than 38 without, as a decimal number or not at all; Windows answers cannot tell, or refuses to write, rather than guess";
    private const string Reason899W4cWithW7 = "the merge of the mac's U3b and U3c for #899 (2026-11-20): a rollover's Undo needs no content from the list, so no kept original is looked for for a moveApart or a setAside, and a rollover's Undo that leaves its record apart never touches another step's kept original, which is still used by its hash; Windows runs these once both W4c (kept-original recovery) and W7 (the rollover as a step) have landed, whichever is later; until then this replay does not know the calls and keys those cases use";
    private const string Reason899W28Rollover = "the mac's U3b for #899: the step is the rollover (rollOverTurningOffASchedule), whose site markers are the op kind moveApart, which Windows' replay makes only with W7c; the scheduled publish left apart at Undo and Redo is built on Windows by Win-28";
    private const string Reason899W7U3b = "the mac's U3b for #899 (2026-11-20): the rollover as one step, whose site markers are the op kind moveApart (judged as move, but an Undo or Redo that finds it changed since leaves it and goes on with the rest: Russell's ruling of 2026-11-19 on Q3, #959), and a step's moveApart ops move as a group, all left apart when any one is changed since (the director's decision of 2026-11-20); a leftover no deploy reads is the op kind setAside, judged as move and standing apart ON ITS OWN, never one of that group, and a deploy set for later put back whose job will start only at the next login is named in startsAtTheNextLogin with its own sentence, undoScheduleStartsAtTheNextLogin (U3b's fix round three, 2026-11-20; which record a deploy reads is undo.netlifyRecordCases, which W7 runs as well); Windows' W7 for #899 builds it (documentation 12, the W7 row); until it lands this app's reader takes moveApart for a kind it does not know, which the contract makes a barrier that is never acted on and never a reason to clear, so nothing it reads is guessed at";
    // the Windows copy of U4c
    // The Windows copy of the mac's #899 u7-22: a change refused because another is still being made.
    private const string Reason899U7_22 = "the mac's u7-22 for #899 (2026-12-15; Win-36 copies it): an action refused because the Undo list is held by another change to the course (the list's lock held, or a step left part way to settle first) says its own first paragraph from undo.wording.refusedForAnotherChange, names filled in, ending with endingForTheCourse when a step of the same course is left part way and with endingWhenTheListIsBusy when the list's lock is held (it covers every course, so no course is named; whenTheListIsBusy), then waitAMoment as a second short paragraph (Round 15 rulings 2 and 3, Round 18), and a restore refused for that reason writes restoreCourseTrailLine or restoreSectionTrailLine, or their WhenTheListIsBusy forms, to the activity trail; Win-36 (2026-12-16) says every sentence whose action makes an Undo step on Windows today (addSection, unitWord, both restores and their trail lines, renameCourse, copyPage, newCourse, timetable, renameFolder, saveCourseSettings, redateClasses, makeRoomForClasses); removeCourse, removeSection, deployLaterSet and deployLaterCancelled are said once their actions make a step on Windows, so the member stays held";
    // the Windows copy of u7-12
    private const string Reason899U7_12 = "the mac's u7-12 for #899 (2026-12-16): an Undo or Redo of a step takes, for as long as it runs, the work lease its step's holds names (section: that section's, written as a build lease naming the section; course: course-wide; a step with no course: none) and lets it go however it ends; while another program's lease of any kind holding that section (or naming no sections), or this copy's preview, preview build, deploy, working in-app assistant, whole-course restore, a copy of the course into a backup (u7-12b), rename, or another Undo of it, holds it, the step's availability is heldElsewhere (greyed, its title still naming the step), and a lease taken between the menu and the choice is refused as anotherChangeIsUnderWay; Windows takes no lease for an Undo until its copy; since the mac's M4 (Round 26) a preview that is only up holds nothing, in this copy or another program, and a preview being built still does";

    // the Windows copy of u7-13
    private const string Reason899U7_13 = "the mac's u7-13 for #899 (2026-12-16): one value says what Edit > Undo and Edit > Redo show for the front window, enabled or greyed and the title (\"Undo \" or \"Redo \" and the name of the action the teacher took, \" (CODE)\" for a step in another course or window, or plain), the step's answer judged off the main actor from the list and the head step's own checks at the refresh points (a change to the list, becoming the active app, another window in front, a window closing), while the \" (CODE)\" is decided when the menu reads the answer (each time it opens), from the front window as it is then, never at a refresh point; Windows' copy of U7 computes the same answer off the UI thread and replays these (documentation 12)";

    // the Windows copy of u7-18
    private const string Reason899U7_18 = "the mac's u7-18 for #899 (2026-12-16): a step's working folder is found first at the path the step was made at, taken only when the folder there carries the step's id (courses/.internal/folder-id), and otherwise at the ONE folder in the recent list (each entry where it leads now: its bookmark first, its path second, never into a Recycle Bin or onto a drive not connected) that carries the id; none, or two or more (a duplicated folder), is not reached and Undo is greyed plain (ruling 10); Windows looks only at the step's own path until its copy reads its recent list by this rule";

    // The Windows copy of the mac's #899 u7-19c: the items greyed while a course's Unit word is renamed.
    private const string Reason899U7_19c = "the mac's u7-19c for #899 (2026-12-16): while a course's Unit word is being renamed, every item a Rename folder greys is greyed, Restore Whole Course, Rename Course and the assistant's Put Back among them, with unitWordRenameUnderWayMenuReason under each (Round 19 number 1); Windows greys nothing for a Unit word rename yet, so the sentence is held until its copy says it";
    private const string Reason899U4c = "the mac's U4c for #899 (2026-12-11): New Course and the reference courses as Undo steps; a course's own folder (a createTree at courses/<name>, read from the op's path alone) is listed without .merged_output at its top, the site a build makes there, which goes with the folder when it is taken out; a change to a file of the working folder that belongs to no course (courses/.internal/reference-shelf.json, the Reference Courses shelf's arrangement) is one step with no course, no section and no holds, recorded, read back, undone and redone like any other (file-formats.json -> undoJournal.stepKeys.holds), and New Group, Rename Group, Move to Group, Remove Group and Start the Groups Again are each one such step, the last a moves step; a reference course made in the New Course wizard lands as one course step holding the take-in and the shelf's arrival together (U4c-9); New Course and Install Example Course land as one course step holding the take-in (U4c-7), and Keep a Copy for Reference as one course step holding the take-in and the shelf's arrival together (U4c-10), and Import for Reference lands each course it brings in as its own such step, in the order they landed (U4c-11); Windows' copy of U4c builds them and teaches this replay the call changeTheShelfWithNoCourse and the keys place, recordedTree, theShelfAfterEachCall and theShelfStepCarries (documentation 12); until it lands this replay does not know them; and the mac's u7-7a (2026-12-15): a REPLACEMENT PAIR, a removeTree immediately followed by a createTree at the very same path, is one place judged and moved as one (file-formats.json -> undoJournal.opKinds.wholeOps, the second exception; undo.replacementPairCases): after when the place holds the createTree's folder, before when it holds the removeTree's, changed since otherwise; undone by taking the folder there out first and renaming the other in, redone the mirror, the folder taken out deleted only once both are in; recovery puts a folder set aside back into a free place, and deletes it when the place already holds the folder the work was moving to; Windows' copy reads the pair, judges, moves and recovers it the same way and replays these rows; until then its reader treats two ops at one path as an unreadable step";
    // the Windows copy of U5
    // the Windows copy of the mac's M0 (#899, one mode)
    // The Windows copy of the mac's u7-25: what Edit > Undo and Redo say when they do not go ahead.
    private const string Reason899U7_25 = "the mac's u7-25 for #899 (2026-12-16, Round 21 numbers 1 to 3, Round 28 number 4): an Undo or Redo of Edit > Undo or Edit > Redo refused for a page changed since says editUndoRefusedChangedSince (or its Redo), then editUndoEarlierChangesGone as a second paragraph when the list was cleared; one refused because another change is under way says editUndoStillWorking (or its Redo) naming the course; one whose list could not be read says editUndoListUnreadable (or its Redo, 'your PC'); and every Undo or Redo of the menu that did not move the step it named writes the trail line 'undo or redo refused' (the course and section, the item's title, the reason, whether the list was cleared); Windows has no Edit > Undo yet, so the sentences and the event are held until its copy";
    private const string Reason1084Mac = "the mac's #1084 (2026-12-16, Round 31): at launch a run that opened and never closed is judged once and written as 'app ended by itself' (quit unexpectedly with the system's crash record, forced to quit, the computer started again since, or a run from Xcode), and after a crash or a Force Quit the Report a Problem dialog is offered (problemReportDialog.wording) with 'report offered after it ended by itself' for the offer and the answer; Windows has no launch check yet, so both events are held until its copy";
    private const string Reason1083Mac = "the mac's #1083 Piece 1 (2026-12-16, Round 30): an error caught on the Undo, Redo, launch recovery and small-backup paths that used to be dropped writes the trail line 'action met an error' once per step per launch (the action, the step's fixed words, the kind of error by type and code, what Plantoir does next); Windows' UndoRecovery.cs catches and UndoAtLaunch.Recover write it in #1083 Piece 2, so the event is held until then";
    private const string Reason899M2 = "the mac's M2 for #899 (2026-12-16, Round 24): Edit > Undo and Edit > Redo read the list of the front window's working folder only (the topmost window with a folder open, so the Settings window in front reads the folder window behind it; with no folder window, the no-folder list), each Undo or Redo of the Edit menu that moves the step it named writes the trail line 'undid or redid a change' (the course and section and the item's title), and a Rename Unit Word of a course holds its steps (undo.holdCases, thisCopy what renameUnitWord); Windows has no Edit > Undo yet and takes no lease for an Undo, so the event and the row are held until its copy";
    private const string Reason899M6 = "the mac's M6 for #899 (2026-12-16, Round 27 number 1): the assistant window's Restore Section N acts at once with no question first and is ONE Undo step (\"Undo Restore Section\"), so its button reads \"Restore Section 2\" with no ellipsis and the sentence that names it, restoreSectionPutsItBack, names it so; Windows' assistant window still asks first, so its sentence keeps the ellipsis until its copy of M6";
    private const string Reason899M6HandOver = "the mac's M6 for #899 (2026-12-16, Round 30, carrying M5's set-aside cases): when steps made with no working folder open join the list of the folder just opened, one trail line says how many and their action keys; Windows has no no-folder list until W5, so the event is held until then";
    private const string Reason899OneMode = "the mac's M0 for #899 (2026-12-16, Round 25 number 2): there is one mode, and it is live; a step the list cannot record refuses the action before anything changes, and the trail line 'undo could not record a step' ends 'Nothing was changed.'; Windows still has the record-only (shadow) mode and writes 'The change went ahead (the list is not in use yet).' until W0";
    // the Windows copy of U7
    private const string Reason1071D4c = "the mac's #1071 D4c (2026-12-17): deploy.sh takes --one-page <folder> (launcherFlags.deployExtras), Plantoir's own way to upload the one page an Undo of a section's first deploy stands in for the class site; deploy.ps1 parses it with Windows' copy of #1071 (with Reason899U7's Undo copy)";
    private const string Reason1071D2 = "the mac's #1071 D2 (2026-12-17): the Undo list's format holds a deploy (shared-rules.json -> undo.deployStep): the external family website, the op kind folderDeploy, the scheduleRan line that takes a Schedule Deploy step off the list when its deploy runs (fold row done -> ranOut), the website check and greyed rows and the deploySection step shapes; Windows reads none of it until its copy of #1071 (with Reason899U7's Undo copy)";
    private const string Reason899U7_21 = "the mac's u7-21 for #899 (2026-12-17): Section > Undo Last Change and Section > Undo Getting Ready for the Start of the Year leave the Section menu and the row's context menu, because Edit > Undo takes back a change made from any menu, Get Ready among them (the shape of 2026-11-13); the contract's subjectMenus drops both items, their place in the layout and the situation keys lastChangeIsHere and hasStartOfYearUndo, and startOfYear.wording drops undoMenuItem; Windows takes them out in its own copy of u7-21, once its Edit > Undo is built, so each is held here as still present";
    private const string Reason899U7_28 = "the mac's u7-28 for #899 (2026-12-17): after an Undo of Roll Over to a New Year whose new website was deployed since, one alert in Russell's words (Round 22 number 1; shared-rules.json -> undo.wording: undoRollOverNewWebsiteTitle, undoRollOverNewWebsiteMessage, Keep Website and Delete Website), Keep Website changing nothing and Delete Website deleting the website on its host and putting last year's record back; the trail writes the answer under 'undid or redid a change'; Windows' copy of U7 asks it, and until then says none of the four";
    private const string Reason899U7_27 = "the mac's u7-27 for #899 (2026-12-17): with Section > Undo Last Change gone from the menus (u7-21), its own path goes too: the menu's sentences for an undo (undidFromTheMenu, undidPartlyFromTheMenu, couldNotUndoFromTheMenu, undoIsStillAvailableFromTheMenu, nothingToUndoFromTheMenu and its club twin), its answer's title (menuUndoLastChangeTitle) and the trail ending each press names (undoFiles.presses expectEnding) leave the contract; the outside assistants' undo_last_change and its conversation sentences stay; Windows takes them out in its own copy of u7-21, once its Edit > Undo is built, so each is held here as still present";
    private const string Reason899U7 = "the mac's u7-9 for #899 (2026-12-13): setting a deploy for later (scheduleDeploy, made by the sheet or either assistant) and cancelling one (cancelScheduledDeploy, made by the menu or either assistant) are each ONE section step whose one op is the external target scheduledDeploy:<label>, standing apart: a set from not set (or, setting the section again, from the earlier job) to the new job, a cancel from the job to not set; Undo puts the schedule back as it was (a job whose moment has passed is left apart and named), Redo does it again; a step of external ops alone names no file (undo-action-steps.json's scheduleDeploy, scheduleDeployReplacing and cancelScheduledDeploy, whose traces have no hashed path and no hand edit); Windows' copy of U7 makes its Task Scheduler task the same step and replays these (documentation 12); until then this replay makes no such step";
    // the Windows copy of U6
    private const string Reason899U6 = "the mac's U6a for #899 (2026-12-12): after a live Undo that leaves ONE section's website showing what was undone (rule.deployed answers offerToDeploy for that section alone; a page inside section<N>/ is asked of section N only, any other page of every section), one alert in Russell's words (shared-rules.json -> undo.deployOffer: title, message, Deploy the default and Cancel), Deploy pressing that section's own Deploy and Cancel changing nothing, each answer a trail line 'undo offered to deploy'; noOffer, cannotTell, a shadow step and a deploy's own step (action key deploySection) offer nothing; a Redo, and one move that leaves two or more sections out of step, write the trail line only; Windows' copy of U6 builds it as a ContentDialog (Deploy primary, Cancel close) and replays these cases (documentation 12); until then nothing here offers; and the mac's u7-15 (2026-12-16): Edit > Undo shows the alert in the window Undo was chosen in, Deploy selecting that section there (as a click on its row) and starting its deploy as its Deploy button does, no alert when that section's Deploy is greyed (trail line only); With deploys on the list (#1071), the offer is reached only when the deploy that carried the change is not on this computer's list: one typed in Terminal, or one made on another computer that shares the working folder.";
    private const string Reason899U5 = "the mac's U5a for #899 (2026-12-12): a file moved to the Trash is one op kind, trash {kind, path, resultingPath, identity} (file-formats.json -> undoJournal.opKinds.trash): Undo renames that very file back from the Recycle Bin place it went to, Redo renames it back to that same place, anything else at either end is changed since, a folder is refused and a failed call records nothing; Windows' copy (W9) reads the kind, takes the identity from the NTFS file ID, size and last-write time, and replays these cases (documentation 12); and the mac's U5d (2026-12-12): a step can hold pictures of the 785 store, op kind storeHeld {kind, store, listName} (file-formats.json -> undoJournal.opKinds.storeHeld), the hold written inside the step's begin before anything changes (through the trash door, before the trash call) and released only by the prune that deletes the step's content, a hold that cannot be written refusing the step with nothing changed; Windows' copy (W9) writes and releases it the same way and replays these cases; and the mac's u7-5a (2026-12-13): a course's contents replaced in place, op kind replaceContents {kind, path, before, after, leftOut?, addOns?, blobs} (file-formats.json -> undoJournal.opKinds.replaceContents), judged by the course's listing and its zips' identity (undo.replaceContentsCases) and moved only by the whole-course restore; Windows' copy (W9) reads the kind and replays these cases; until then its reader treats replaceContents as unknown; and the mac's u7-6a (2026-12-13): a one-section restore (Restore Section N, the assistant window's) writes #909's record before its first move, kind section with its section and route (file-formats.json -> restoreRecord.fields.section, route), done after its last move and stopped before a kept set-aside copy, and RestoreSettle decides it by the same rule (course-management.json -> backups.restoreWholeCourse.recoveryCases, the rows marked kind section), finishing a done record by writing the section's keys again from the backup and discarding its built site, and keeping a stopped one's copy as Section N before a restore; Windows' copy (W9) writes and settles the record the same way and replays these rows; until then its section restores write no record; and the mac's u7-6b-1 (2026-12-13): replaceContents may name a section's own folder, courses/<CODE>/section<N>, with outside [path] (the section's files outside its folder that a restore brings back), listed as the section's items plus each outside path, moved by the one-section swap with route undo, which writes no per-section keys and discards no built site after its commit or in a settle of its done record (undo.replaceContentsSectionShapeCases; restoreRecord.fields.route); Windows' copy (W9) reads and moves it the same way and replays these cases; and the mac's u7-6b-2 (2026-12-15): Restore Section N from Restore from Backup is ONE step (file-formats.json -> undoJournal.opKinds.replaceContents, the u7-6b-2 clause: the section's replaceContents before the safety archive, then the shared pages planned before the swap and written in the list's lock exactly as planned), a section's op naming outside files other than the restore's own list greys (the two cannotTell rows of undo.replaceContentsCases), and three engine rules now said in the contract: a heldBy zip's small-backup pictures put back before the listing check (opKinds.removeTree), RestoreSettle before recovery judges an arrival from Backups (opKinds.replaceContents), and restoreRecord.fields.journalStep written at swapping; Windows' copy (W9) makes the step, judges and recovers the same way and replays these rows; and the mac's u7-8 (2026-12-16): Back Up Now is not a step and clears nothing (Russell, Round 10 of 2026-12-13; shared-rules.json -> undo.rule.clearing, and undo.stepCases' backUpNow row, key listAfter): with steps on the list, Back Up Now from the menu or the assistant's back_up_course writes nothing to the list, live and in shadow, its prune included; Windows' copy (W9) pins the same with its own Back Up and replays this row";
    private const string Reason899MenuCopy = "the menu's copy of a class as the next class (#927, the mac's #897 piece A) is ONE undo entry on the mac's old in-memory list; the night-3 ruling (no new action gets an entry in the old lists, no interim states) leaves it to the journal step the mac's U3a defines, so Windows records no entry for it on the old list, and Undo Last Change does not take the copy back: it takes back the change BEFORE the copy, the menu's last change with an entry (an Add Class… as the next class, say, whose page it removes unless edited since; the course copy saved before the copy is the way back). Since W7b2-3 the copy IS that journal step (duplicateAsTheNextClass, made by the menu); Edit ▸ Undo offering it is W11b's, and until then no Windows control takes it back";

    /// <summary>
    /// The outside doors the contract names that this app does not have,
    /// checked both ways (<see cref="GapsIn(string, IEnumerable{string}, IEnumerable{string})"/>):
    /// a door is "here" when <c>SubjectMenuRules.ReviseTarget</c> or
    /// <c>CourseActivity.ReviseItem</c> carries it.
    /// </summary>
    internal static IReadOnlyCollection<string> OutsideDoorsHeld(IEnumerable<string> namedByTheContract) =>
        GapsIn(OutsideDoors, namedByTheContract, OutsideDoorsHere());

    /// <summary>The door keys this app has, read from its two Revise enums.</summary>
    internal static IEnumerable<string> OutsideDoorsHere() =>
        Enum.GetValues<Plantoir.Core.Models.SubjectMenuRules.ReviseTarget>().Select(Plantoir.Core.Models.SubjectMenuRules.ContractName)
            .Concat(Enum.GetValues<Plantoir.Core.Models.CourseActivity.ReviseItem>().Select(item => item.ToString().ToLowerInvariant()))
            .Distinct();

    /// <summary>A launcher-runner row key, as the runner builds it: the list label, a TAB, the case name.</summary>
    private static string Row(string list, string name) => list + "\t" + name;

    /// <summary>One case of a launcher list that BOTH launchers run, held for each.</summary>
    private static IEnumerable<string> BothLaunchers(string list, params string[] names) =>
        new[] { "deploy.ps1", "preview.ps1" }.SelectMany(launcher => names.Select(name => Row(list + "/" + launcher, name)));

    private static readonly Entry[] Entries = new IEnumerable<Entry>[]
    {
        // ---- step 0 of v2.0.0: activityTrail.mustRecord (22; "course
        // restored from a backup" is built in step 0 itself, ruling F3;
        // #799's "site built again before deploying" went when #799 landed).
        Owed(ActivityTrailEvents, 823, V200, Reason823,
             "course created for reference", "course could not be created for reference", "zip could not be read for reference"),
        Owed(ActivityTrailEvents, 826, V200, Reason826,
             "reference course replaced", "reference course could not be replaced", "unfinished replace of a reference course put right"),
        Owed(ActivityTrailEvents, 827, V200, Reason827,
             "reference group made", "reference group renamed", "reference group removed", "reference course moved to a group",
             "reference groups not changed", "reference groups started again"),
        Owed(ActivityTrailEvents, 801, V200, Reason801, "looked at a course's unit plans", "asked an assistant to plan a unit"),
        Owed(ActivityTrailEvents, 820, V200, Reason820, "opened a unit plan in the browser"),
        // 790a (2026-11-13): Plan a Unit's third button arrived with the mac's #783.
        Owed(PlanAUnitButtons, 884, V200, Reason884, "copilot"),
        Owed(ActivityTrailEvents, 811, V200, Reason811,
             "looked at a section's curriculum coverage", "asked to make a section's coverage map again"),
        Owed(ActivityTrailEvents, 824, V200, Reason824,
             "unit plans shared", "unit plan share refused", "unit plan sharing stopped", "unit plan password changed"),

        // ---- step 0: assist-wording.json → wording. #828's
        // deployRefusedWhileItsSectionIsBeingBuilt and #854's two sentences
        // in #835's words (courseIsBeingBuiltElsewhere,
        // deployRefusedWhileALaterDeployWorks) landed with 828a.

        // ---- step 0: app-rules.json → credentials and launcher flags
        // (#828's --for-deploy landed with 828a)
        Owed(CredentialPromptCases, 824, V200, Reason824,
             "Choose a username for these unit plans: ",
             "Please choose a username of 1 to 32 letters, digits, dots, dashes or underscores: ",
             "Choose a password for these unit plans (8 to 64 characters): ",
             "Please choose a password of 8 to 64 letters, digits, spaces or symbols: "),
        Owed(CredentialRequestNames, 824, V200, Reason824, "unitPlanUsername", "unitPlanPassword"),
        Owed(DeployLauncherExtras, 1071, V200, Reason1071D4c, "--one-page"),
        Owed(DeployLauncherExtras, 824, V200, Reason824,
             "--plans", "--protect", "--remove-password", "--change-password", "--send-answer-keys-openly",
             "--password-only", "--include-answer-keys", "--stop-sharing", "--year"),

        // ---- step 0: shared-rules.json → deployWhileItsSectionDeploys, and
        // the launcher runner's rows: none held open. #828's fifteen
        // launcherCases rows, its two "already being built" sentences and
        // their rows, and #854's two "later" sentences, their rows and the
        // "later" trail line all landed with 828a (2026-11-13).

        // ---- step 0: the reference shelf (#823, #827)
        Owed(ShelfCodeCases, 827, V200, Reason827,
             "the same code in one made group", "the same code in a made group and in a year group",
             "the same code in two made groups"),
        Owed(ShelfWording, 827, V200, Reason827, "codeAlreadyInThatGroup"),
        Owed(SubjectMenuItems, 827, V200, Reason827, "moveToGroup"),
        // #912 night-5w rider (pm round 6 Q1): the mac's second-Replace
        // sentence; Windows has no Replace It… yet.
        Owed(ReplaceWording, 826, V200, Reason826, "alreadyBeingReplaced"),
        Owed(ImportWording, 823, V200, Reason823,
             "explanation", "zipCouldNotBeOpened", "zipIsNotSafeToOpen", "zipHoldsNoCourse", "zipHoldsSeveralCourses",
             "zipIsFarLargerThanACourse", "zipNeedsMoreRoom", "chooserMessage", "importForReferenceMenuItem"),

        // ---- step 0: specialNames.platformWording.machine.usedIn (#811)
        Owed(MachineWordUsedIn, 811, V200, Reason811,
             "shared-rules.json:coverageTab.tab.words.cannotShowDescription", "shared-rules.json:coverageTab.tab.words.noObsidian"),
        // The unit-plan username request's explanation took {machine} on the
        // mac (#863, dev 5df8602dc); the request itself is held for #824 above,
        // and is said filled when that piece adds it.
        Owed(MachineWordUsedIn, 824, V200, Reason824,
             "app-rules.json:credentialRequests.requests[7].explanation"),

        // ---- #884's first part (2026-11-13): what the mac's #783 (GitHub
        // Copilot, and the busy sentences naming the assistant) and #850
        // (Open in Browser for a deployed folder) brought. The two doors'
        // PLANTOIR_DOOR_ASSISTANT was built at once, not held.
        Owed(OutsideDoors, 884, V200, Reason884Door, "copilot"),
        Owed(SubjectMenuItems, 884, V200, Reason884Door, "courseReviseWithCopilot", "sectionReviseWithCopilot"),
        Owed(AssistWordingSaidDifferently, 884, V200, Reason884Naming,
             "availableOnceYouFinishRevisingWithClaude", "finishTheClaudeSessionFirst",
             "claudeIsRevisingTheCourseRename", "claudeIsRevisingTheCourseRestore", "claudeIsRevisingTheCourseAddSection",
             "backupKeptForAClaudeSession", "backupsKeptForAClaudeSession",
             "finishTheClaudeSessionToDeleteItsBackup", "finishTheClaudeSessionToDeleteItsBackups"),
        Owed(TrailLineSaidDifferently, 884, V200, Reason884Naming, "outside session held a course"),
        Owed(TrailLineSaidDifferently, 899, V200, Reason899OneMode, "undo could not record a step"),
        Owed(AssistWordingSaidDifferently, 899, V200, Reason899M6, "restoreSectionPutsItBack"),
        Owed(ActivityTrailEvents, 899, V200, Reason899M2, "undid or redid a change"),
        Owed(ActivityTrailEvents, 899, V200, Reason899M6HandOver, "undo moved changes made with no folder open"),
        Owed(ActivityTrailEvents, 899, V200, Reason899U7_25, "undo or redo refused"),
        Owed(ActivityTrailEvents, 1083, V200, Reason1083Mac, "action met an error"),
        Owed(ActivityTrailEvents, 1084, V200, Reason1084Mac, "app ended by itself"),
        Owed(ActivityTrailEvents, 1084, V200, Reason1084Mac, "report offered after it ended by itself"),

        // ---- #868's held-by-name piece (2026-11-13): what the mac's #835
        // part 3 (holds narrow to the section) and #855 (Set Up an
        // Assistant…) brought. #839's Help and #902 turned nothing red here.
        Owed(AssistWordingKeys, 868, V200, Reason868Sections, "sectionIsBeingBuiltElsewhere"),
        Owed(ActivityTrailEvents, 903, V200, Reason903,
             "outside assistant set-up opened", "outside assistant set-up record set aside", "outside assistant set-up started",
             "outside assistant set up", "outside assistant could not be set up", "outside assistant set-up settled",
             "outside assistant sign-in opened", "outside assistant sign-in checked", "outside assistant removed"),
        Owed(QuitCases, 903, V200, Reason903, "an outside assistant is being set up"),
        // #990's Windows half (2026-11-19): the dimmed button's help text.
        Owed(FixWithWordsSaidDifferently, 903, V200, Reason903SetUpItem, "notInstalledHelp"),

        // ---- the fourth hold (2026-11-14): what the mac's fourteen pieces
        // brought at cadd8eb11. #891's two wizard tests were made to read the
        // contract without the switch (test code only, #920 item 3); the
        // redactor's 24 cases are NOT held: a credential shape that leaks is
        // a defect (#941), never a gap.
        Owed(ActivityTrailEvents, 921, V200, Reason921,
             "deploy token changed in Settings", "deploy token removed in Settings",
             "deploy token change refused in Settings", "old deploy token kept in Settings",
             "Cloudflare token end date learned"),
        Owed(ActivityTrailEvents, 936, V200, Reason936,
             "files for the site downloaded", "files for the site could not be downloaded"),
        Owed(UndoEditJsonCasesRefusedHere, 899, V200, Reason899Measured,
             "a new object's keys beyond ASCII: the mac sorts them by Unicode collation (an emoji first, \u00e9 between E and f, a full-width \uff21 beside A, \u00df after ss, a tab passed over)",
             "a new object holding \u00e9 written two ways (one character, and e with a combining accent): the mac takes them for one key",
             "a key path part beyond ASCII finds the member the file spells another way (\u00e9 as one character in the op, e with a combining accent in the file)",
             "a key path part beyond ASCII, spelled as the file spells it",
             "the Kelvin sign in a file's key is the letter K to the mac: the member is found and its value moved",
             "a file's key that starts with a byte-order mark (written \\ufeff) is the key without it to the mac: the member is found and its value moved"),
        Owed(UndoCheckCasesRefusedHere, 899, V200, Reason899Measured,
             "editJSON: a file's number spelled with an exponent and more than 17 digits is read by the mac as a decimal number, whose double is not the nearest one: the step's value is that double",
             "editJSON: a file's number spelled with an exponent and more than 17 digits, the step's value its nearest double, which the mac does not read from it",
             "editJSON: a member holding an object whose key is \u00e9 written as e with a combining accent, the step's value \u00e9 as one character",
             "editJSON: a key path part \u00e9 as one character, the file's key e with a combining accent, the step having added the member",
             "editJSON: a member holding text that starts with a byte-order mark (written \\ufeff), which the mac reads without it",
             "editJSON: a file's key that is the Kelvin sign, the key path the letter K, the step having added the member",
             "editJSON: another member's number written with 168 digits after the point, which the mac cannot read: the file is not JSON there"),
        // ---- U2b (the mac's U2b for #899, 2026-11-19): the six op kinds and
        // recompute run were held here from 2026-11-19 (60 checkCases, 19
        // stackCases, 15 traces, 21 recoveryCases) and went when Windows' W6
        // built them (2026-11-20).
        Owed(UndoCheckCases, 899, V200, Reason899W7U3b,
             "moveApart (U3b): judged as move is: the place it left free, the place it went holding it: as the step left it",
             "moveApart (U3b): back where it was, the other place free",
             "moveApart (U3b): a deploy wrote a new marker in the place it left: changed since, as for move (the STEP leaves it apart, stackCases)",
             "setAside (U3b): judged as move is: the place it left free, the place it went holding it: as the step left it",
             "setAside (U3b): back where it was, the other place free",
             "setAside (U3b): its kept copy deleted by hand: changed since, as for move (the STEP leaves it apart on its own, stackCases)"),
        Owed(UndoStackCases, 899, V200, Reason899W7U3b,
             "U3b, Q3 (Russell, 2026-11-19; #959): a rollover onto a new website, a deploy writes a new marker in its place, Undo: the rest is taken back, both markers kept, the marker named as left apart, and the step leaves the undo side",
             "U3b, Q3: and the step before it can still be undone",
             "U3b, Q3: Redo takes the rest forward again and leaves both markers again",
             "U3b: with no deploy between, Undo puts the marker back with the rest and leaves nothing apart",
             "U3b, records as a group (the director's decision, 2026-11-20, on #899): a rollover onto new websites on two hosts, a deploy that reaches one host only, Undo: BOTH records are left apart, never one back and one not, so the section is never split across two websites; the rest is taken back",
             "U3b, records as a group: with no deploy between, both records go back with the rest and nothing is left apart",
             "U3b, records as a group: Redo after that Undo takes the rest forward and leaves both records where they are",
             "U3b, a leftover on its own (the review of U3b's fixes, LOW 3): a rollover that set a leftover aside, its kept copy deleted by hand, Undo: the record and the rest go back, the leftover is left as it is and named, and never keeps the record apart",
             "U3b, a leftover on its own: Redo after that Undo takes the record and the rest forward, and leaves the leftover and names it again",
             "U3b, a leftover is never one of the records: a deploy fills the record's place, Undo: the record stays apart, the leftover goes back with the rest",
             "U3b, a leftover: with nothing changed between, Undo puts the record and the leftover back with the rest and leaves nothing apart",
             "U3b: a deploy set for later put back at Undo whose job the computer will not start now, and which cannot be taken away again, starts at the next login: named as such, never as left apart and never as simply back (the re-review of U3b's fixes, LOW 2); the rest is taken back"),
        Owed(AssistWordingKeys, 899, V200, Reason899W7U3b, "undoScheduleStartsAtTheNextLogin"),
        // Win-28 (#899) builds the stand-apart rule for a scheduled publish at
        // Undo and Redo (UndoLeftApartTests); this row's step is the
        // rollover, whose marker ops are moveApart, which the replay does not
        // make until W7c: held for the rollover alone.
        Owed(UndoStackCases, 899, V200, Reason899W28Rollover,
             "U3b: a deploy set for later that cannot be set again at Undo (launchd refuses it) is left as it is and named as left apart, as a record is; the rest is taken back and the Undo is never refused for it"),
        // The rollover's traces (moves) below fail by the replay's own guard,
        // which names the part of the step it does not make yet, before any
        // door is asked (part three, review 1, LOW 2): they can pass only once
        // that guard is taken out for moves (W7c). Rename folder's steps and
        // their traces (folderMoves) pass since W8b-15b and W8b-16.
        Owed(UndoActionStepsOnWindows, 899, V200, Reason899W7U3b, "rollOverOntoANewWebsite", "rollOverKeepingTheWebsite"),
        Owed(UndoActionTraces, 899, V200, Reason899W7U3b,
             "action-121", "action-122", "action-123", "action-124", "action-125", "action-126",
             "action-127", "action-128", "action-129", "action-130", "action-131", "action-132"),
        Owed(UndoStackCases, 899, V200, Reason899W4cWithW7,
             "U3b with U3c: the Undo of a rollover of only its records, a leftover and the year, with the list's content gone, needs nothing from it (each record and leftover is a rename judged by its hash, the school year a member derived from the file), so no kept original is looked for and the Undo goes, never refused for content missing",
             "U3c with U3b: a later rollover's Undo that leaves its record apart keeps an earlier page's kept original beside it, untouched",
             "U3c with U3b: an earlier page's kept original, the only copy of what it held, outlives a later rollover's Undo that leaves its record apart, and that page's Undo is then put back from it"),
        // ---- U3c (the mac's U3c for #899, 2026-11-20): its 4 trail events, 12
        // stackCases and 10 recoveryCases were held here under a reason then
        // named Reason899W4c (later named Reason899U4aContentGone, which held
        // only U4a's three rows) and went when Windows' W4c built them
        // (2026-11-20, night). U4a's two (a) rows went when W8-10 taught the
        // replay afterContentGone and keptBesideThePage (2026-11-26), with
        // that constant; the (b) row went when W8-10b built the thinning of kept
        // copies (2026-11-27), with Reason899U4aThinning. The
        // U4b2-4 row (two pages named index.md) was held under
        // Reason899W4cKeptLineByPath until W8-9 built the kept line by path
        // (2026-11-26), and that constant went with it. The kept-file alert's
        // four keys were held under Reason899W4cKeptAlert until W7b2-9 built
        // the alert (2026-11-25).
        // The U4c-2 row (a step with no course over the Reference Courses
        // shelf's file) was held under Reason899U4c until W-U4c-2 taught this
        // replay changeTheShelfWithNoCourse, theShelfAfterEachCall and
        // theShelfStepCarries (2026-12-13).
        // U4c-3: the shelf's five group changes, each one step with no course;
        // Windows has no action that makes them through the door yet, and the
        // Start the Groups Again traces hold a `moves` step this replay does
        // not make yet (the rollover's guard above).
        Owed(UndoActionStepsOnWindows, 899, V200, Reason899U4c,
             "newReferenceGroup", "renameReferenceGroup", "moveToReferenceGroup", "removeReferenceGroup", "startReferenceGroupsAgain",
             // U4c-9: a reference course made in the New Course wizard, one
             // course step holding the shelf's arrival and the take-in.
             "newCourseForReference",
             // (U4c-7: New Course records its step since Win-6, Install
             // Example Course since Win-12.)
             // U4c-10: Keep a Copy for Reference, one course step holding the
             // shelf's arrival and the take-in.
             "keepACopyForReference",
             // U4c-11: Import for Reference, one course step per course
             // landed (two recorded from one import).
             "importForReference", "importForReferenceSecondCourse"),
        // U4d-1: Copy a Page, one course step of new files (pages and a
        // picture). Its traces (action-229 to action-234) are writeFile ops
        // only, which this replay already makes, so they are not held.
        // U4d-2: Add Section, one course step of a made folder, a page's
        // editLine ops and the settings' editJSON ops. Converted on Windows
        // by Win-16 (#899): its step and its traces (action-235 to
        // action-240) are made by the Windows action, so neither is held.
        // U4d-3: the unit-word rename, one course step of file moves, the
        // pages they carry (named at the new name, after the move), the
        // linking pages and the word. Converted on Windows by Win-17
        // (#899): its step and its traces (action-241 to action-246) are
        // made by the Windows action, the replay laying each moved page at
        // its move's from, so neither is held.
        // U4d-5: a preview's found folders, one course step (action key
        // preview since U4d-5b2) of the settings' editJSON ops and a folder
        // note's page; U4d-5b2: the same step with a front page dated and
        // quoted (previewDatedAndQuoted, pages only). Converted on Windows by
        // Win-18 (#899): both steps and their traces (action-247 to
        // action-258) are made by the Windows lander from the report the
        // recording carries, so neither is held. U4d-9: adding figure
        // add-ons, one course step of made folders and the list. Converted
        // on Windows by Win-21 (#899): its step, its traces (action-259 to
        // action-264) and the vault case "a write fails: nothing is written,
        // not the list, not the add-ons" are met by the Windows pass, so
        // none is held. U4d-6: Rename Course, converted on Windows by
        // Win-26 (#899), so renameCourse is not held; renameCourseWithASchedule
        // is not held either (Win-29): its external at scheduledDeploy is
        // matched by WindowsActionsOnTheMacFixture.MatchTheExternal, which
        // skips only the mac's {plist, script} value, by its target, and why.
        // U4d-10a: one press of a Site Health repair, one course step of the
        // Media folder made and a new front page. Converted on Windows by
        // Win-22 (#899): its step and its traces (action-265 to action-270)
        // are made by the Windows repair, so neither is held. U4d-6y: Rename Course is one course
        // step of the course folder's move and course_code, with a schedule
        // also that publish turned off (externals); its traces (action-271
        // to action-282) hold a folder move and members. Converted on Windows
        // by Win-26 (#899): action-271 to action-276 are made by the Windows
        // rename, so they are not held; action-277 to action-282 are made by
        // the Windows rename too, its schedule laid in Windows' {xml, job}
        // form, and are not held either (Win-29).
        // u7-9: a deploy set for later, set again and cancelled, each one
        // section step of one external op and no file. Not converted here, so
        // held by name, and their traces (action-283 to action-300) too;
        // positional, re-checked after each make_undo_traces.py.
        Owed(UndoActionStepsOnWindows, 899, V200, Reason899U7, "scheduleDeploy", "scheduleDeployReplacing", "cancelScheduledDeploy"),
        Owed(SubjectMenuItemsStillHere, 899, V200, Reason899U7_21, "undoGettingReady", "undoLastChange"),
        Owed(SubjectMenuSituationKeysStillHere, 899, V200, Reason899U7_21, "hasStartOfYearUndo", "lastChangeIsHere"),
        Owed(StartOfYearWordingStillHere, 899, V200, Reason899U7_21, "undoMenuItem"),
        Owed(AssistWordingStillHere, 899, V200, Reason899U7_27,
             "couldNotUndoFromTheMenu", "menuUndoLastChangeTitle", "nothingToUndoFromTheMeetingsMenu",
             "nothingToUndoFromTheMenu", "undidFromTheMenu", "undidPartlyFromTheMenu", "undoIsStillAvailableFromTheMenu"),
        Owed(UndoPressFieldsStillHere, 899, V200, Reason899U7_27, "expectEnding"),
        Owed(UndoStepCases, 899, V200, Reason899U7,
             "a deploy set for later is one step: Undo takes the job away",
             "a cancelled deploy for later is one step: Undo sets the job again while its moment is ahead",
             "setting the section again replaces its job: Undo brings back the earlier job",
             "Undo of a cancel once the job's moment has passed leaves it apart and names it",
             "launchd refuses the job as it is set: nothing is recorded and nothing is left"),
        // u7-8: Back Up Now's row, run on the Mac through the real window.
        Owed(UndoStepCases, 899, V200, Reason899U5,
             "Back Up Now is not a step: the Undo list is exactly as it was, nothing cleared"),
        Owed(UndoActionTraces, 899, V200, Reason899U7,
             "action-283", "action-284", "action-285", "action-286", "action-287", "action-288",
             "action-289", "action-290", "action-291", "action-292", "action-293", "action-294",
             "action-295", "action-296", "action-297", "action-298", "action-299", "action-300"),
        // Every trace of a step this replay does not make yet (New Course's,
        // action-163 to action-168, are replayed since Win-6, Install Example
        // Course's, action-169 to action-174, since Win-12): the shelf's five
        // group changes (action-175 to action-204), the wizard's reference
        // course (action-205 to action-210) and Keep a Copy for Reference
        // (action-211 to action-216) and Import for Reference's two courses
        // (action-217 to action-228, U4c-11); positional, re-checked after
        // each make_undo_traces.py (U4c-10).
        Owed(UndoActionTraces, 899, V200, Reason899U4c,
             "action-175", "action-176", "action-177", "action-178", "action-179", "action-180",
             "action-181", "action-182", "action-183", "action-184", "action-185", "action-186",
             "action-187", "action-188", "action-189", "action-190", "action-191", "action-192",
             "action-193", "action-194", "action-195", "action-196", "action-197", "action-198",
             "action-199", "action-200", "action-201", "action-202", "action-203", "action-204",
             "action-205", "action-206", "action-207", "action-208", "action-209", "action-210",
             "action-211", "action-212", "action-213", "action-214", "action-215", "action-216",
             "action-217", "action-218", "action-219", "action-220", "action-221", "action-222",
             "action-223", "action-224", "action-225", "action-226", "action-227", "action-228"),
        Owed(MachineWordUsedIn, 921, V200, Reason921, "shared-rules.json:deployTokens.words.problemCouldNotSave"),
        Owed(CredentialRequestsSaidDifferently, 921, V200, Reason921, "cloudflareToken"),
        Owed(CredentialRequestsSaidDifferently, 920, V200, Reason920, "teacherSurname", "siteName", "siteNameConflict"),
        Owed(FailureExplanationCases, 936, V200, Reason936,
             "#674 keptDownloads.stop, notReady (phetFences.stop.passFails)",
             "#674 keptDownloads.stop, one simulation, offline",
             "#674 keptDownloads.stop, three on three pages, offline (one simulation twice)",
             "#674 keptDownloads.stop, eleven, offline",
             "#674 keptDownloads.stop, one that arrived as something else"),
        Owed(FailureExplanationCases, 921, V200, Reason921,
             "GitHub #696, the second ruling and review MUST 1",
             "GitHub #696, the paste rule (deployTokens.paste), in deploy.ps1's shape"),
        Owed(SectionProblemKinds, 936, V200, Reason936, "phetSimulationsNotReady"),
        // #927 (2026-11-20): the menu's copy records no entry on the old list.
        Owed(MenuCopyUndoEntries, 899, V200, Reason899MenuCopy,
             "the copy is the section's next class, and nothing else moves",
             "a course-level page with the same title is not the source",
             "a class page with no numbers in its name can be duplicated",
             "a numbered course's copy is its next number",
             "a source carrying a per-section publish key still gives a hidden copy"),
        Owed(LeaseLivenessCases, 956, V200, Reason829,
             "#829: a deploy typed in Terminal - bash, its start in whole seconds - is alive while that bash runs"),
        // Stack 14 (dev 39d83a0a7), folded into the same hold on 2026-11-18.
        Owed(ActivityTrailEvents, 901, V200, Reason901, "site leaves off files no published page uses"),
        Owed(FailureExplanationCases, 901, V200, Reason901,
             "#901 piece 901a, shared-rules.json -> siteFiles.followed.limitsRule",
             "The same stop in a preview (siteFiles.words.followLimitStoppedPreview), lifted the same way."),
        Owed(CredentialRequestsSaidDifferently, 921, V200, Reason921NetlifyStep, "netlifyToken"),

        // #873 re-cut (2026-12-07): the whole-course restore's fault cases and sentences, held by the piece that owns each.
        // The unpacker's own words and the pictures not put back landed with #912 W8b: none is held open.
        // Re-owned from #873 to #1069 (#873 review R-b, M3): #873 closes in window D, this sentence is #1069's.
        Owed(RestoreWholeCourseWording, 1069, V200, Reason873R5wNoAssistantSafetyCopy,
             "safetyCopyBlockedByAnOpenFileAssistant"),

        // #899 u7-22 (2026-12-15): a change refused for another says so; Win-36.
        // refusedForAnotherChange is an object, so UndoWordingHeldHereTests never finds it said here: removed by hand once its last four sentences are said (Win-36).
        Owed(UndoWordingHeldHere, 899, V200, Reason899U7_22, "refusedForAnotherChange"),

        // #899 u7-23 (2026-12-15): the greying of a whole-course restore from a backup is said on Windows
        // since Win-37 (CourseRestoreGreysTests reads restoreCourseUnderWayMenuReason by name): none is held.

        // #899 u7-19c (2026-12-16): the greying of a Unit word rename.
        Owed(UndoWordingHeldHere, 899, V200, Reason899U7_19c, "unitWordRenameUnderWayMenuReason"),

        // #899 u7-25 (2026-12-16): what Edit > Undo and Redo say when they do not go ahead.
        Owed(UndoWordingHeldHere, 899, V200, Reason899U7_25,
             "editUndoRefusedChangedSince", "editRedoRefusedChangedSince", "editUndoEarlierChangesGone",
             "editUndoStillWorking", "editRedoStillWorking", "editUndoListUnreadable", "editRedoListUnreadable"),

        // #899 U4d-6 (2026-12-12): Rename Course's under-way sentences are read
        // by name on Windows since Win-27 (CourseRenameUnderWayTests): none is held.

        // #899 U5a (2026-12-12): a file moved to the Trash as one op; every row runs on Windows since W9a (Win-7, UndoTrashOpTests).

        // #899 U5c (2026-12-13): Delete Archive's trail line and title are Windows' since W9e (Win-11,
        // UndoDeleteArchiveStepTests); Delete Backup's words since W9d: none is held.
        // #899 U6a (2026-12-12): the offer to deploy after an Undo; Windows copies U6 later.
        Owed(UndoDeployOfferCases, 899, V200, Reason899U6,
             "an undo that hides a page a website shows offers to deploy that section",
             "cancel changes nothing",
             "none when the website already shows what the undo leaves",
             "none for a change to what a page says (cannot tell)",
             "none when the record cannot be read (cannot tell)",
             "none for an undo of a deploy's own step",
             "a redo offers by the same rule",
             "two sections out of step: no alert, a trail line only",
             "a page inside section 1's folder is asked of section 1 only: an undo of a later unpublish offers nothing though section 2 is deployed"),
        Owed(ActivityTrailEvents, 899, V200, Reason899U6, "undo offered to deploy"),

        // #899 u7-2 (2026-12-13): a folder held by a zip (heldBy on removeTree and createTree); the Windows copy of u7-2 reads it at W9.
        Owed(UndoHeldByCases, 899, V200, Reason899U5,
             "undo makes the folder again from that very zip",
             "redo takes it out again",
             "the zip gone: greyed, nothing written",
             "the zip replaced by an identical copy: the identity differs, greyed",
             "the folder in the zip lists differently: greyed",
             "killed after the unzip, before the rename: recovery leaves the place empty and nothing beside it",
             "a folder made from a zip (a restore): undo takes it out",
             "a folder made from a zip: redo makes it again from the zip",
             "a folder made from a zip: redo with the zip gone is greyed",
             "a folder made from a zip: undo with the zip gone is greyed, the folder kept",
             "redo with the zip gone is greyed, the folder kept",
             "the prune of backups keeps a zip a step on the list names",
             "a zip in the held place goes when its step leaves the list",
             "a zip in the held place stays while its step is on the list",
             "a removeTree without heldBy is unchanged: undo makes the folder from the list"),
        // #899 u7-6b-1 (2026-12-13): replaceContents at a section's own folder, naming its outside files; the Windows copy reads it at W9.
        Owed(UndoReplaceContentsSectionShapeCases, 899, V200, Reason899U5,
             "a section's own folder with its outside files",
             "a course's own folder with no outside, as u7-5a",
             "a section's folder that names no outside files",
             "outside on a course's own folder",
             "a folder inside the course that is not a section's",
             "an outside path inside the section's folder",
             "an outside path in another course",
             "the same outside path twice"),
        // #899 u7-12 (2026-12-16): an Undo takes its step's lease; the Windows copy of u7-12 takes it.
        Owed(UndoHoldCases, 899, V200, Reason899U7_12,
             "a section step while another program previews its section is available",
             "a section step while another program builds its section is not available",
             "a section step while this copy previews its section is available",
             "a course step while this copy previews a section of the course is available",
             "a section step while this copy builds a preview of its section is not available",
             "a section step while this copy deploys its section is not available",
             "a section step while the assistant is working on its section is not available",
             "a section step while another section is held is available",
             "a section step while a lease naming no sections holds the course is not available",
             "a course step while any section of the course is held is not available",
             "a course step of a section while one other section is held is not available",
             "a step while its course is being renamed is not available",
             "a step while its course is being restored is not available",
             "a section step while this copy backs up its course is not available",
             "a step while its course's Unit word is being renamed is not available",
             "a step with no course is available whatever is held",
             "nothing held is available",
             "an undo holds its section while it runs and lets it go when done",
             "an undo refused at the move lets its lease go",
             "a redo holds its section by the same rule",
             "a lease taken between the menu and the choice is refused as another change, and let go",
             "a lease taken between the judging and the take is refused as another change, and let go"),
        // #899 u7-13 (2026-12-16): what Edit > Undo and Redo show; the Windows copy of u7-13 computes it.
        Owed(UndoMenuAnswerCases, 899, V200, Reason899U7_13,
             "nothing on the list: Undo is greyed and plain",
             "nothing undone: Redo is greyed and plain",
             "a working folder that cannot be reached: greyed, plain, the step not named (ruling 10)",
             "a step this version cannot read at the head: greyed, plain",
             "a step whose section something else holds: greyed, its title naming the step (u7-12)",
             "a page changed outside Plantoir since: greyed, its title naming the step (round 4)",
             "the step in the front window's course: enabled, named for the action",
             "the step in another course: the course named (ruling 11)",
             "the step in another window's working folder: the course named (ruling 11)",
             "no Plantoir window in front: the course named (ruling 11)",
             "a Settings change: plain Undo, enabled (Q-T)",
             "a step undone: Redo enabled and named for the action",
             "a step undone whose page was changed since: Redo greyed, its title naming the step",
             "a redo refused and dropped: Redo greyed and plain (ruling 20)",
             "an action key Round 20 named: Add Folder, enabled"),
        // #1071 D2 (2026-12-17): the scheduleRan line's fold row (a Schedule Deploy step leaves the list when its deploy runs); Windows' copy of #1071 D6 folds it.
        Owed(UndoFoldMoves, 1071, V200, Reason1071D2,
             "done, holding an external op that sets scheduledDeploy:<job> --scheduleRan (with that job)--> ranOut (off the list, nothing shown)"),
        // #899 u7-28 (2026-12-17): the website question's four sentences, held by name (the sweep of tree 35, LOW 7).
        Owed(UndoWordingHeldHere, 899, V200, Reason899U7_28,
             "undoRollOverNewWebsiteTitle", "undoRollOverNewWebsiteMessage",
             "undoRollOverNewWebsiteKeepButton", "undoRollOverNewWebsiteDeleteButton"),
        // #1071 D4d: undo.stoodInCases is read by no Windows replay yet; held whole (Reason1071D4d: the mac's #1071 D4d, 2026-12-17: stoodIn on the undoing and undone lines of an Undo of a first deploy; Windows' copy of #1071 folds it).
        // #1071 D2: undo.websiteCheckCases, undo.websiteReachCases and undo.deployStepCases are read by no Windows replay yet; held whole under Reason1071D2.
        // #1071 D2: the external family website and the op kind folderDeploy are unknown to Windows' reader (an unreadable op, a barrier) until its copy of #1071.
        // #899 u7-13 (2026-12-16): each step's Undo and Redo title; the Windows copy of u7-13 names them.
        Owed(UndoMenuTitleCases, 899, V200, Reason899U7_13,
             "newCourse",
             "installExampleCourse",
             "keepACopyForReference",
             "importForReference",
             "replaceReferenceCourse",
             "newReferenceGroup",
             "renameReferenceGroup",
             "moveToReferenceGroup",
             "removeReferenceGroup",
             "startReferenceGroupsAgain",
             "addSection",
             "copyAPage",
             "renameUnitWord",
             "renameCourse",
             "preview",
             "changeSetting",
             "deleteBackup",
             "deleteArchive",
             "publishPages",
             "hidePages",
             "publishClassForADate",
             "addNextClass",
             "addNextClassInANewUnit",
             "duplicateAsTheNextClass",
             "addClasses",
             "duplicateClass",
             "reDateClasses",
             "makeRoomForClasses",
             "rollOver",
             "getReadyForTheStartOfTheYear",
             "scheduleDeploy",
             "cancelScheduledDeploy",
             "deploySection",
             "setSchoolYear",
             "saveCourseSettings",
             "restoreFromBackup",
             "restoreFromArchive",
             "removeCourse",
             "removeSection",
             "rememberTimetable",
             "addCurriculumMentions",
             "writeHowITeach",
             "startHowITeachPage",
             "showTodaysClassOnTheFrontPage",
             "notTodayOnTheFrontPage",
             "answerTheLinksChecklist",
             "keepClassesDatedLater",
             "addFolder",
             "renameFolder",
             "addFigureAddOns",
             "repairSiteHealth",
             "restoreFromBackup section 2",
             "restoreSectionInTheAssistant section 2"),
        // #899 u7-18 (2026-12-16): Open Recent is the second place a step's folder is looked for; the Windows copy of u7-18 reads its recent list.
        Owed(UndoReachCases, 899, V200, Reason899U7_18,
             "the folder at the step's own path is reached there",
             "a moved folder is found through its Open Recent entry",
             "a folder moved after it was last opened is found through its entry's bookmark",
             "an Open Recent folder carrying another id is not reached",
             "two Open Recent folders carrying the id are not reached",
             "the folder at the step's own path wins over an Open Recent entry",
             "with Open Recent empty a moved folder is not reached",
             "an Open Recent entry leading into a Trash is not reached"),
        // #899 u7-7a (2026-12-15): a replacement pair, a removeTree then a createTree at one path; the Windows copy of u7-7a reads it.
        Owed(UndoReplacementPairCases, 899, V200, Reason899U4c,
             "a removeTree then a createTree at one path",
             "a pair after an op elsewhere",
             "a createTree then a removeTree at one path",
             "a pair not adjacent",
             "two createTrees at one path",
             "two removeTrees at one path",
             "a third op inside the place",
             "a second createTree after the pair",
             "a createTree inside the folder taken out",
             "the new folder as the step left it",
             "the old folder as the undo left it",
             "the new folder changed since",
             "an empty folder at the place",
             "nothing at the place"),
        // #899 u7-5a (2026-12-13): a course's contents replaced in place (replaceContents); the Windows copy of u7-5a reads it at W9.
        Owed(UndoReplaceContentsCases, 899, V200, Reason899U5,
             "undo: the course as the restore left it, both zips that very zip",
             "undo with a leftOut zip that is that very zip",
             "undo: a page edited since, greyed",
             "undo: the safety archive gone, greyed",
             "undo: the safety archive replaced by a copy, greyed",
             "undo: the leftOut zip gone, greyed",
             "undo with the backup gone still runs: only the safety archive is opened, and Redo is then greyed",
             "undo: an unsettled restore of the course, greyed",
             "undo: the course already as it was, greyed",
             "redo: the course as the undo left it, both zips that very zip",
             "redo: the backup trashed, greyed",
             "redo: the backup replaced by a copy, greyed",
             "redo with the safety archive gone still runs: only the backup is opened",
             "redo: a file added since, greyed",
             "redo: an unsettled restore of the course, greyed",
             "undo: a section's op naming outside files other than the restore's own list cannot be told, greyed",
             "redo: a section's op naming outside files other than the restore's own list cannot be told, greyed"),
        // #899 u7-6a (2026-12-13): a one-section restore's record (kind section, section, route); the Windows copy of u7-6a writes it at W9.
        Owed(RestoreWholeCourseRecoveryCases, 899, V200, Reason899U5,
             "a section restore's swapping record, its owner gone: put back whole as it was, the section and its files outside the folder (#899 u7-6a)",
             "a section restore's done record, its owner gone: finished, the section's keys written again from the backup and its built site discarded (#899 u7-6a)",
             "a section restore's stopped record: its set-aside copy kept as Section N before a restore, never removed (#899 u7-6a)",
             "another computer's section record, three days old: left, as a whole restore's is (#899 u7-6a)"),

        // ---- activityTrail.mustRecord. #514's two events ("preview started
        // at the page last viewed", "preview start page chosen in Settings")
        // landed with batch 6; #581's four (Obsidian's add-ons for diagrams
        // and graphs) with #581. "problems changed" landed with #734, "asked
        // an assistant to fix problems" with #736, and "deploy refused for the
        // Cloudflare Account ID" with #739: none is held open.

        // ---- specialNames.platformWording.keys

        // ---- file-formats.json → courseConfigKeys: none held open. The four
        // print_* keys landed with #496's batch 5B (Course Settings → Printing).

        // ---- toolchain.json → pins: none held open. pagedjs, functionPlot
        // and nodeTikzjax (and latinModern, newly watched) landed in
        // fetch-runtime.ps1 with #503's batch 5A; pyodide (#455) with #568,
        // never ledgered: the fetch landed in the same piece as the pin.

        // ---- class-planning.json → sectionIndexPointer.dateCases (pointAt cases)

        // ---- shared-rules.json → gradedFolders.newCourse.cases (#317's runner)

        // ---- app-rules.json → modelTiers.requirements

        // ---- assist-wording.json → wording: none held open. The Section
        // menu's sentences landed with #489's 2B, the Deploy question's
        // seventeen (mac #475) with 2C, mac #524's sixteen plan-table
        // sentences (plan*, menuPlan*) with #548's plan table, and #690's
        // obsidianIsNotOnThisMac (held 2026-10-28) went with #720.

        // ---- assist-cases.json → scenarios.cases: none held open. #475's
        // three landed with #489's 2C; #690's "on a Mac without Obsidian"
        // went with #720.
    }.SelectMany(group => group).ToArray();

    /// <summary>Every entry, for <c>NamedGapLedgerTests</c>.</summary>
    internal static IReadOnlyList<Entry> All => Entries;

    /// <summary>
    /// The other direction of <see cref="GapsIn(string, IEnumerable{string}, IEnumerable{string})"/>,
    /// for a key the contract WITHDREW that this app still has (the mac's
    /// u7-21): every entry under <paramref name="area"/> must be gone from the
    /// contract (else delete it: the contract has it again) and still here
    /// (else delete it: this app took it out). Returns the keys the caller
    /// leaves out of what this app has before it compares.
    /// </summary>
    internal static IReadOnlyCollection<string> StillHereAfterTheContractWithdrewIt(
        string area,
        IEnumerable<string> namedByTheContract,
        IEnumerable<string> implementedHere)
    {
        var contract = namedByTheContract.ToHashSet(StringComparer.Ordinal);
        var here = implementedHere.ToHashSet(StringComparer.Ordinal);
        var mine = Entries.Where(entry => entry.Area == area).ToList();
        foreach (var entry in mine)
        {
            Assert.False(contract.Contains(entry.Key),
                $"{entry.Area} → \"{entry.Key}\" is in the contract again: delete its entry in NamedGapLedger (#{entry.Issue}).");
            Assert.True(here.Contains(entry.Key),
                $"{entry.Area} → \"{entry.Key}\" is gone from this app too: delete its entry in NamedGapLedger (#{entry.Issue}).");
        }
        return mine.Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The keys held under <paramref name="area"/>, unchecked; the fact that reads the whole list checks them.</summary>
    internal static IReadOnlySet<string> KeysHeldIn(string area) =>
        Entries.Where(entry => entry.Area == area).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The entry holding <paramref name="key"/> open under <paramref name="area"/>,
    /// or null. For a runner that cannot collect its results into one
    /// comparison — a theory, where each case is its own test — and so checks
    /// the "it now passes" direction itself, with <see cref="ClosedMessage"/>.
    /// </summary>
    internal static Entry? Holding(string area, string key) => Holding(area, key, Entries);

    /// <summary><see cref="Holding(string, string)"/> over entries a test makes up, so the mechanism stays proved whatever the ledger holds.</summary>
    internal static Entry? Holding(string area, string key, IEnumerable<Entry> entries) =>
        entries.FirstOrDefault(entry => entry.Area == area && entry.Key == key);

    /// <summary>
    /// The contract-direction half of <see cref="GapsIn"/> alone: every entry
    /// under <paramref name="area"/> names something the contract still has.
    /// Paired with <see cref="Holding"/> by a theory's runner.
    /// </summary>
    internal static void StillNamed(string area, IEnumerable<string> namedByTheContract) => StillNamed(area, namedByTheContract, Entries);

    /// <summary><see cref="StillNamed(string, IEnumerable{string})"/> over entries a test makes up.</summary>
    internal static void StillNamed(string area, IEnumerable<string> namedByTheContract, IEnumerable<Entry> entries)
    {
        var contract = namedByTheContract.ToHashSet(StringComparer.Ordinal);
        foreach (var entry in entries.Where(entry => entry.Area == area))
            Assert.True(contract.Contains(entry.Key), WithdrawnMessage(entry));
    }

    /// <summary>
    /// Checks the ledger's entries for one contract list, in BOTH directions,
    /// and returns the keys the caller may leave out of its own comparison.
    /// </summary>
    /// <param name="area">One of the area constants on this class.</param>
    /// <param name="namedByTheContract">Every key the contract names in that list.</param>
    /// <param name="implementedHere">Every key this app actually has.</param>
    internal static IReadOnlyCollection<string> GapsIn(
        string area,
        IEnumerable<string> namedByTheContract,
        IEnumerable<string> implementedHere) => GapsIn(area, namedByTheContract, implementedHere, Entries);

    /// <summary><see cref="GapsIn(string, IEnumerable{string}, IEnumerable{string})"/> over entries a test makes up.</summary>
    internal static IReadOnlyCollection<string> GapsIn(
        string area,
        IEnumerable<string> namedByTheContract,
        IEnumerable<string> implementedHere,
        IEnumerable<Entry> entries)
    {
        var contract = namedByTheContract.ToHashSet(StringComparer.Ordinal);
        var here = implementedHere.ToHashSet(StringComparer.Ordinal);
        var mine = entries.Where(entry => entry.Area == area).ToList();

        foreach (var entry in mine)
        {
            Assert.True(contract.Contains(entry.Key), WithdrawnMessage(entry));
            Assert.False(here.Contains(entry.Key), ClosedMessage(entry));
        }

        return mine.Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>What to say when an entry names something the contract no longer has.</summary>
    internal static string WithdrawnMessage(Entry entry)
    {
        // What brings you here depends on WHICH list, and the message says
        // only what is possible for that one. `activityTrail.mustRecord`
        // has per-platform scoping, so there are two causes wanting
        // opposite responses: the contract dropped the key (delete the
        // entry) or somebody SCOPED it away with `appliesOn` — which
        // ContractTests applies BEFORE calling in, so it arrives looking
        // identical, and is the softening this ledger exists to catch.
        // `specialNames.platformWording.keys` is a flat array of strings
        // with no scoping mechanism at all, so naming `appliesOn` there
        // would send its reader hunting for something that cannot exist.
        string whyThisHappened =
            $"NamedGapLedger holds \"{entry.Key}\" open under {entry.Area}, and the contract no " +
            "longer names it. ";

        whyThisHappened += entry.Area == ActivityTrailEvents
            ? "Two different things cause that, and they want opposite responses. (1) The " +
              "contract dropped the key outright — the requirement went away, so delete this " +
              "entry from windows-app/Plantoir.Tests/NamedGapLedger.cs and say so on issue " +
              $"#{entry.Issue}. (2) Somebody scoped it away from this platform instead, with an " +
              "`appliesOn` that no longer lists \"windows\" — ContractTests filters this list by " +
              "`appliesOn` BEFORE calling in here, so that arrives looking exactly like (1). " +
              "Check `git log -p contracts/shared-rules.json` before believing (1): scoping is " +
              "the softening this ledger exists to prevent, it has no mend-check of its own, and " +
              $"issue #{entry.Issue} ({entry.Milestone}) says this platform owes the work. If " +
              "that is what happened, put the contract back and leave this entry alone."
            : "A gap can only be held open against something the contract still asks for, so " +
              "the requirement went away: delete this entry from " +
              "windows-app/Plantoir.Tests/NamedGapLedger.cs and say so on issue " +
              $"#{entry.Issue}. (This list is a flat array of keys with no per-platform scoping, " +
              "so unlike activityTrail.mustRecord there is no `appliesOn` here for the key to " +
              "have been hidden behind — a key missing from it really is a key withdrawn.)";
        return whyThisHappened;
    }

    /// <summary>
    /// For a theory case held open by name: runs the case's own assertions,
    /// and passes only while they still FAIL, and fail for the named gap (the
    /// failure's message carries one of <paramref name="gapWords"/>). A held
    /// case that passes is the gap closing (<see cref="ClosedMessage"/>); one
    /// that fails for any other reason is a real failure, reported as itself.
    /// </summary>
    internal static void HeldCaseStillStopsAtItsGap(Entry held, Action runTheCase, params string[] gapWords)
    {
        Exception? stopped = null;
        try { runTheCase(); }
        catch (Exception failure) { stopped = failure; }
        Assert.True(stopped is not null, ClosedMessage(held));
        bool namesTheGap = gapWords.Any(word => stopped!.Message.Contains(word, StringComparison.Ordinal));
        Assert.True(namesTheGap,
            $"\"{held.Key}\" is held open (issue #{held.Issue}: {held.Reason}) for the gap it names, " +
            $"and it failed for another reason, which is a real failure: {stopped!.Message}");
    }

    /// <summary>What to say when a ledgered thing has started existing on this side.</summary>
    internal static string ClosedMessage(Entry entry) =>
        $"\"{entry.Key}\" is ledgered as not built here yet (issue #{entry.Issue}, " +
        $"{entry.Milestone}: {entry.Reason}) — and it now EXISTS on this side. That is the " +
        "gap closing. Delete this entry from windows-app/Plantoir.Tests/NamedGapLedger.cs so " +
        $"the full assertion comes back, and say so on issue #{entry.Issue}.";
}
