# #1001, packet H1: every sentence on the second page reads as he accepted it (rulings 211, 132)

Branch `issue/1001-words`, from `int/74-fifteenth-window` at 63f05f020. Windows is written by reading, NOT BUILT.

## Premise check

| Entry | Contract key | On 63f05f020 | Accepted | State |
|---|---|---|---|---|
| 19A | `shared-rules` `scheduledDeployCancellation.wording.settingCaption` | A deploy set to happen on its own runs at the time you chose. If this Mac was off or asleep then, it runs the deploy the next time this computer wakes instead. This setting identifies how long after your chosen time the deploy is still worth doing. If your computer wakes after this time, Plantoir will cancel the scheduled deploy. | A scheduled deploy runs at the time you chose. If this Mac was off or asleep then, the deploy runs when it next wakes, unless more time than this has passed. After that, Plantoir cancels the scheduled deploy. | TO DO, done |
| 19B | `shared-rules` `specialNames.renameUnitWord.problems.pageUnreadable` | “{name}” in {code} Section {n} could not be read, so nothing was renamed. If the course is kept in iCloud Drive, wait for it to finish downloading and try again. | “{name}” in {code} Section {n} could not be read, so nothing was renamed. Wait for the working folder to finish syncing, then try again. | TO DO, done |
| 19C | `fixWith.notInstalledHelp` | Mac and contract already so; Windows said only "Not set up on this PC." | "Not set up on this PC. To set it up, see Settings ▸ Other Assistants." | TO DO on Windows, done |
| 20 | `shared-rules` `specialNames.renameUnitWord.explanation` | This renames every class page on your Mac, in every section, and points your pages’ links at the new names. It happens straight away. To change it back, rename it again; a backup of the whole course is saved first, as a last resort. | This renames every class page on your Mac, in every section, and points your pages’ links at the new names. It happens straight away. | TO DO, done |
| 23 | `assist-wording` `wording.backedUpCourse` | Backed up {course} to {course}_backup_2026-09-08_190000.zip. It is in Plantoir's Backups list, and restoring from it puts the whole course back as it is right now. | Backed up {course}. The backup made {when} is in Backups, and restoring from it puts the whole course back as it is right now. | TO DO, done |
| 23 | `assist-wording` `wording.thePlaceForTheCopyIsStillTakenNamingTheBackup` | “{copy}” is still there — the class that had to move out of the way did not, and I will not write over a lesson. Nothing was copied, but other classes may already have moved. The copy of the course made before any of this is {course}_backup_2026-09-08_190000.zip, in Plantoir's Backups list. Look the section over in Plantoir. | “{copy}” is still there — the class that had to move out of the way did not, and I will not write over a lesson. Nothing was copied, but other classes may already have moved. The copy of the course made before any of this is the backup of {course} made {when}, in Plantoir's Backups list. Look the section over in Plantoir. | TO DO, done |
| 23 | `assist-wording` `wording.theCopyCouldNotBeMadeHiddenNamingTheBackup` | “{page}” was not copied — I could not be certain the copy would start hidden, and a lesson students can already see must not turn up somewhere new where they can read it. A blank class page called “{copy}” is waiting on that day instead, and it is hidden. Other classes may already have moved. The copy of the course made before any of this is {course}_backup_2026-09-08_190000.zip, in Plantoir's Backups list. Look the section over in Plantoir. | “{page}” was not copied — I could not be certain the copy would start hidden, and a lesson students can already see must not turn up somewhere new where they can read it. A blank class page called “{copy}” is waiting on that day instead, and it is hidden. Other classes may already have moved. The copy of the course made before any of this is the backup of {course} made {when}, in Plantoir's Backups list. Look the section over in Plantoir. | TO DO, done |
| 23 | `shared-rules` `copyingAPageBetweenCourses.wording.theBackupTaken` | A copy of {course} from before this is saved as {named}. | A copy of {course} from before this is saved as the backup of {course} made {when}. | TO DO, done |
| 23 | `shared-rules` `startOfYear.wording.takeThisBack` | To take this back, choose Edit > Undo. After that, the backup “{backup}” is the way back. | To take this back, choose Edit > Undo. After that, the backup of {course} made {when} is the way back. | TO DO, done |
| 23 | `shared-rules` `startOfYear.wording.restoreOffer` | Restore Course puts {course} back as it was before you pressed Hide These Pages, from the backup “{backup}”. The course as it is now moves to Archived, at the bottom of the sidebar, so nothing is lost. | Restore Course puts {course} back as it was before you pressed Hide These Pages, from the backup of {course} made {when}. The course as it is now moves to Archived, at the bottom of the sidebar, so nothing is lost. | TO DO, done |
| 25A | `assist-wording` `wording.classDatesCouldNotBeSaved` | The class dates for {course} Section {section} could not be saved, so they are NOT remembered: {reason} | The class dates for {course} Section {section} could not be saved. Check that the working folder is available, then give them again. | TO DO, done |
| 25B | `course-management` `backups.sharedMedia.wording.tooManyEntries` | The course's Media folder holds more than {COUNT} files and folders, so no backup was saved. | The course’s Media folder holds more than {COUNT} files and folders, so no backup was saved. Move what you no longer need out of Media, then try again. | TO DO, done |
| 25C | `course-management` `backups.sharedMedia.wording.restoreFolderUnreadable` | A folder the restore needs could not be opened, so nothing was changed. | A folder the restore needs could not be opened, so nothing was changed. Wait for the working folder to finish syncing, then try again. | TO DO, done |
| 25D | `shared-rules` `referenceCourses.wording.cannotTellBecauseUnreadable` | its settings file could not be read | Plantoir could not read {course}’s settings, so it could not tell whether the course is kept for reference. Nothing was deployed. Open Course Settings and check them. | TO DO, done |
| 25E | `shared-rules` `specialNames.renameUnitWord.problems.recordNotWritten` | Plantoir could not write its note of the rename under way ({reason}), so nothing was renamed. Check that the working folder can be written to, then try again. | Nothing was renamed, because the working folder could not be written to. Check that it is available, then try again. | TO DO, done |
| 26B | `shared-rules` `specialNames.sectionIndexFileBlocked.reason` | Every section needs an index.md page for its home page. Without it, the section cannot be deployed. | Every section needs its front page. Without it, the section cannot be deployed. | TO DO, done |
| 26C | `shared-rules` `sectionProblems.words.fixedInTheSource` | Fixed in the source — preview or deploy this section to update it. | Fixed on the page — preview or deploy this section to update it. | TO DO, done |
| 26D | `shared-rules` `specialNames.curriculumFolderBlockedByCoverageSetting.reason` | The curriculum coverage map needs this folder to show your expectations. To remove it, turn off “Include the curriculum coverage map” in Settings first. | The curriculum coverage map needs this folder to show your expectations. To remove it, turn off “Include the curriculum coverage map” first. | TO DO, done |
| 26E | `shared-rules` `specialNames.lastGradedFolderBlocked.reason` | At least one folder must count for marks while the curriculum coverage map is enabled. To remove or uncheck this folder, choose another graded folder under Marks first, or turn off “Include the curriculum coverage map”. | At least one folder must count for marks while the curriculum coverage map is turned on. To remove or untick this folder, tick another folder under Marks first, or turn off “Include the curriculum coverage map”. | TO DO, done |
| 26F | `course-management` `courseCode.problems[6].expectProblem` | A course named ICS4U already exists. If that's last year's, keep a copy of it for reference and then remove it. | A course with the code ICS4U already exists. If that’s last year’s, keep a copy of it for reference and then remove it. | TO DO, done |
| 26G | `assist-wording` `wording.classDatesOnFileUnreadable` | The remembered timetable for {course} Section {section} has an entry that cannot be read — the file is not readable JSON. It is being ignored rather than half-trusted. Record the class dates again. | The class dates remembered for {course} Section {section} could not be read, so they are being ignored. Record the class dates again. | TO DO, done |
| 26H | `app-rules` `outsideAgents.setUp.wording.recordUnreadable` | Already set up. Plantoir couldn’t read its note of what it had set up, so it uses {tool} as it is and leaves it alone. | Already set up. Plantoir uses it as it is and leaves it alone. | TO DO, done |
| F6 | `shared-rules` `unitPlanning.share.words.answerKeysLeftOut` | {n} answer key(s) left out. Protect the plans with a password, or tick Include Answer Keys, to share them. | {n} answer keys left out. Protect the plans with a password, or tick Include Answer Keys, to share them. / One: 1 answer key left out. Protect the plans with a password, or tick Include Answer Keys, to share it. | TO DO, done |
| F6 | `shared-rules` `unitPlanning.share.words.answerKeysRowValue` | Includes {n} answer key(s) | Includes {n} answer keys / One: Includes 1 answer key | TO DO, done |
| F6 | `shared-rules` `unitPlanning.share.wordsForTheTables.shareCounts` | {shared} document(s) will be shared and {heldBack} held back. | {shared} documents will be shared and {heldBack} held back. / One: 1 document will be shared and {heldBack} held back. | TO DO, done |
| F6 | `shared-rules` `unitPlanning.share.openShareLists.keysHeldBackUnattended` | {n} answer key(s) were held back, because nobody is here to look at the lists and these plans have no password. To send them anyway, share again with --send-answer-keys-openly. | {n} answer keys were held back, because nobody is here to look at the lists and these plans have no password. To send them anyway, share again with --send-answer-keys-openly. / One: 1 answer key was held back, because nobody is here to look at the lists and these plans have no password. To send it anyway, share again with --send-answer-keys-openly. | TO DO, done |
| F6 | `shared-rules` `unitPlanning.share.refusals.checkFound` | These plans were not shared, because {n} thing(s) in them need fixing first. | These plans were not shared, because {n} things in them need fixing first. / One: These plans were not shared, because 1 thing in them needs fixing first. | TO DO, done |
| F6 | `shared-rules` `codeRunnerBlocks.words.notLiveCapped` | {count} page(s) with code students run take their input in a box before Run on this Cloudflare website, which can be set up for only so many pages - publishing to Netlify lets every page ask as the program runs | {count} pages with code students run take their input in a box before Run on this Cloudflare website, which can be set up for only so many pages - publishing to Netlify lets every page ask as the program runs / One: 1 page with code students run takes its input in a box before Run on this Cloudflare website, which can be set up for only so many pages - publishing to Netlify lets every page ask as the program runs | TO DO, done |
| F7 | `assist-wording` `wording.unusedDatesRunShort` | Only 1 unused class date remain in the timetable, so the last 2 can’t be dated. Add more class dates and ask again. | Only 1 unused class date remains in the timetable, so the last 2 can’t be dated. Add more class dates and ask again. | TO DO, done |
| F8 | `assist-wording` `wording.sectionIsBusy` | {course}-S{section} is already busy in Plantoir. Wait for that to finish, then deploy. | {course} Section {section} is busy in Plantoir. Wait for that to finish, then deploy. | TO DO, done |
| F4 | 18 alert titles across `app-rules`, `class-planning`, `course-management`, `shared-rules` | a whole sentence with no full stop | the same with its full stop; two lose their title capitals | TO DO, done. ALREADY SO: `restoredTitle`, `notChangedTitle`, `cannotShowTitle`, the folder-not-opened titles. Fragments ("Could not …") are not sentences and stay |
| F10 | `linksChecklist.wording` …ForAMeeting, `siteHealth.checks[1]` …ForAMeeting | | | ALREADY SO (#1031) |
| F14 | `app-rules` `failureExplanations` ("Part of this course folder is a link…") | the case and the code on both platforms | gone | TO DO, done |
| F15 | `scheduledDeployCancellation.removingOne.words` | five words neither app said | only `menuItem` | TO DO in the contract, done; the three Help controls that read them, used by no page, went too |

Meeting twins follow their class sentence. No entry was SUPERSEDED and none was a CONFLICT.

The three strings of ruling 132: `assist-wording` `everyLinkWorks`, `pageIsNowHidden`, `pagesAreNowHidden`, said by both
assistants. Windows' tool titles are "Hide pages" and "Plan hiding pages". The two lows of the draftwords review are done.

## What a reviewer should know

- **23:** a sentence is still given the backup's file name and says when it was made as the Backups list does
  (`SharedMediaWording.shownInBackups`, both platforms); the contract holds `{when}`, because a date reads as each computer
  writes it. The activity record keeps the file name. **Still naming a file, on neither the page nor the work list:**
  `startOfYear.wording.writeFailed` (#1068's writer has it), the unreadable backup of a section restore
  (`AssistSectionRestore`), and the Mac's detail after `start_of_year` ("The course was backed up first, as “…”").
- **25A, 25E:** the computer's own report goes to the activity record with the event that was there (`actionMetAnError`).
  25E on the Mac: `UnitWordRenamer.carryOut` says it when the step is refused because a place could not be written to (a page,
  its folder, the Undo list), in the system's alert over the sheet (`unitWordNotRenamed`, Cancel and Try Again). Windows says
  it for its record and, now, for a refused step that could write nothing beside a page. A page changed since the plan, or
  one that cannot be read just now, still says what the door says (on the Mac the system's words); it is recorded on the Mac.
  A save refused because another change is under way keeps its own ruled sentence (Round 18) on every surface: checking
  the working folder would be the wrong advice.
- **25D:** `cannotTellBecauseUnreadable` is now the whole sentence, on one line, in `deploy.sh`, `deploy.ps1`, `deploy.py`.
  Sharing unit plans says "Nothing was shared."; Windows' gate for an assistant's change leaves that sentence out, since
  neither was asked for. These two are the accepted words with only what did not happen changed. The odd-value refusal
  ("its settings say something other than true or false") is not on the page and is as it was.
- **F4, titles that were in code:** the report that could not be saved, the two after a course is renamed
  (`problemMessages.afterRenamingACourse`) and "{course} is already being revised." on both; eleven Windows alone shows
  (`problemMessages.titlesOnWindowsAlone`, `AlertTitles.cs`). Only the full stop is new; "can't" and "couldn't" keep their
  straight apostrophes (F3 is not this packet's). A test on each platform looks in the source for a title that is a sentence
  without its full stop (`AlertLookTests`, `AlertTitleFullStopTests`). Left, as no alert's title: Windows' banner "Your
  scheduled deploy did not go out" and its twin, the Mac's window notices "This folder is not ready" and "The assistant could
  not start", "Unit Plans Can’t Be Shown", "The Map Can’t Be Shown" (empty tabs), and fragments.
- **25D and a share:** `deploy.sh` checks the settings before it reads its options, so a share through it says "Nothing was
  deployed."; "Nothing was shared." is `share_plan.py`'s own (L1, as before the branch).
- **26G** is never said on Windows, whose `TimetableMemory.Read` answers nothing for a damaged file (L2, as before the branch).
- **19C** names Settings ▸ Other Assistants, so #903 must be in the same release (L5).
- **F6:** `refusalsOfOne` is apart from `refusals`, whose keys are the marker words an app reads. The activity record's
  and the build log's own "(s)" lines are left: neither is a sentence on the page.
- **19C:** the Settings page the Windows help names is #903's, not built yet; the ledger row went.
- **132 on Windows:** after hiding with a preview up, the answer goes on "Rebuilt the preview of … Section …." as a second
  sentence, because "is now hidden" cannot take the old "and rebuilt".

## Owed

- **Launchers changed** (`deploy.sh`, `deploy.ps1`, `scripts/`): `verify-deploy` on both platforms and `win-precheck.sh`.
- Windows build, and the clerk's classes: ContractTests, ClubNounTests, ToolAnswerTests, DeclinedPagesAreNamedTests, AssistTests,
  AssistUndoComesForwardTests, DuplicationWordingTests, SmallBackupSentenceTests, SharedMediaWordingContractTests, StartOfYearTests,
  TheWordsDroppedOn1217Tests, SubjectMenuLayoutTests, FixWithAssistantContractTests, NewCourseClaimTests, OnlineOnlyAskedFirstTests,
  ReferenceMarkerAgreementTests, ReferenceRefusalTests, RemovalQuestionsContractTests, UndoNewCourseStepTests,
  UndoUnitWordRenameStepTests, UnitWordRenameContractTests, TimetableMemoryTests, RefusedForAnotherChangeTests, SaveThatStoppedTests,
  PlanShareWindowContractTests, DuplicateClassTests, AlertTitleFullStopTests, QuestionDialogScanTests, ReportOfferTests,
  ProblemReportSaveTests, SameWordsAsTheMacTests, BackupsShownTests, ModelTests, FolderRenameRefusalTests, UndoClassDatesStepTests;
  window classes StartOfYearRestoreOfferUiTests, MenuGreysUnderADialogUiTests.
- Must-fail rows: `vm-tools/guest/h1-mustfail.json`, 20; 15 to 17 are Windows', 18 to 20 the Mac's.

## Run

- Mac, at the last code commit: 3657 tests, 1 skipped, 0 failures. An earlier run of 63 classes (1171 tests) had three reds,
  all tests that pinned old behaviour (`AssistBackupOffTheMainActorTests`, `PlanSharingTests`, `RefusedForAnotherChangeTests`);
  each was corrected and all three classes ran in the last run. The new tests were not run against the old code: the rows do that.
- Python: `test_reference_course`, `test_share_plan` (141), `test_isolation_headers`, `test_contracts`, the setup and deploy
  tests, `website/shots`: green. Help: check 0 failures, 210 tests green.
- After the review's fixes (M1, M2), with the tree merged: 46 classes, 642 tests, 24 skipped, two reds. One was a pinned title in
  `CourseRenamerTests`, corrected and run again with the touched classes. The other is the tree's own: `UndoWriterScanTests`
  allows `SharedMediaStore.swift` 34 writing calls and it has 29 since 6300d7223. The new tests were seen red first on the Mac
  (25E; both title tests), the product broken by hand.
- Left of H1: nothing.
