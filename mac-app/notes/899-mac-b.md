# Mac B (#1092, then the Mac A review fixes)

Started 18:45; hard stop 21:05 (100 minutes, moved 40 later by the director). Base `issue/899-mac-a-approved-words` 2aa83919a. Branch `issue/899-mac-b-three-rulings`.

## Done: #1092, Round 37 number 10

- Contract: `undo.wording` gains `removeCourseObsidianQuestion`, `redoRemoveCourseObsidianQuestion`, `removeCourseObsidianHoldButton` ("Close Obsidian and Remove"), `removeCourseObsidianDidNotClose`, `redoRemoveCourseObsidianDidNotClose` (by `redoRenameCourseObsidianDidNotClose`'s pattern), `removeCourseObsidianWhy`.
- Remove Course (and the only-section removal, which is a course removal): when the course is open in Obsidian (`FolderActions.openVaultWouldBeStranded`, the rename's test) the Obsidian question is asked IN PLACE of the plain "Remove …?" question, so the teacher is asked once. That question's scheduled-deploy warning is not added to it (a question ends the alert). Both are the writer's choices: for Russell.
- On yes: `ScheduledDeployCleanup.removeCourseClosingObsidian` through `WorkspaceModel.closingObsidian(stopIfStillRunning: true)`: quit first, the archive and step made only after; still running: nothing written, the alert "Obsidian didn’t close" with `removeCourseObsidianDidNotClose`, trail `removal blocked` "<CODE> · did not remove the course, because Obsidian was still open".
- Redo Remove Course: `UndoObsidianHold.Question.redoRemoveCourse`, asked for a Redo of a `removeCourse` step's `removeTree` at a course's folder; the Edit menu's own path asks and says the did-not-close sentence.
- Tests: `RemoveCourseAsksAboutObsidianTests` (6), `UndoObsidianHoldTests` (23): 29 of 29.
- Windows half: ledger `Reason1092MacB` (S6). Windows classes: `UndoWordingHeldHereTests`, `NamedGapLedgerTests`.

## Done: Mac A review H1 (Help builds again)

`help/tests/test_build_help.py` (verify.sh's Help check): 14 of 14, OK. Changed Help sentences, for Russell:
- `help/pages/start-of-year.md`, "Undo it": old "Choose Edit > Undo. The pages go back to how they were." then the Undo… button's steps, "That button's undo ends at the first of these: …", "The sheet says of the last one: {undoEndsWhenYouQuit}". New: "To take this back, choose Edit > Undo. The pages go back to how they were." (Round 36 number 1); the button's passage goes; "After that, the backup made before the change is the way back. See …" stays.
- `help/pages/make-room.md`, step 6: old "Read the plan. It includes this sentence: {makingRoomCannotBeUndoneFromTheMenu}". New: "Read the plan." Picture make-room-2's alt text: old "…with its sentence about Undo Last Change and the Make Room button." New "…with the Make Room button." The picture itself still shows the dropped sentence: it is re-shot later.
- `help/controls.json`: the control `startOfYearUndo` (the dropped Undo… button) goes.

## Not done (hard stop on tokens)

Mac A review H2, M1, the deploy.py LOW; Mac B items 2 (Round 37 number 11), 3 (#1091), 4 (Round 35 number 1 with Round 37 number 8), 5 (Round 35 number 2). M2: no change, director's call.

## Done: Mac A review H2, M1, the deploy.py LOW, L5, L6, and the director's two proof findings (third writer, started 18:53, hard stop 20:23)

- H2: `UndoCheck`'s folder leg refuses `.couldNotWrite(path: op.destination)`, so the deploy's folder is named ("Plantoir could not undo Deploy, because “<folder>” could not be changed. …"); the file inside goes on the trail (`UndoFolderDeploy.noteTheFileThatCouldNotBeWritten`). Test `UndoDeployFolderAndFirstTests.testAFolderThatCannotBeWrittenNamesTheDeploysFolder` (a read-only folder inside the destination, through the menu's model).
- M1: `EditUndoWording.isTheTeachersOwn` replaces `isATeachersPageOrFolder`: any file with no hidden part is named as the Finder shows it (a page without ".md"; `IMG_0042.JPG`, `clip.mp4`, "Unit 1. Introduction"). Not named: hidden parts, Plantoir's own extensions (css, scss, js, mjs, ts, json; `course_config.json` is "this course's settings" before that), and non-file targets ("preference:…"). `EditUndoForTheWindow.refusedWithoutWords`: the window shows no line for such a refusal (the model is told nothing changed), never "nothing to undo"; `AssistAgent.execute` shows no empty line. Tests: `testAnyFileOfTheTeachersIsNamedAsTheFinderShowsIt`, `testAFileOfPlantoirsOwnIsNeverNamed` (was `testAFileThatIsNotAPageIsNeverNamed`), `testTheWindowNeverSaysNothingToUndoForAStepStillOnTheList`.
- Plain "Undo" (a Settings change): NOT changed. Its only op is this Mac's preference ("preference:<key>"), never `course_config.json`, so "this course's settings" would be untrue; and no words are ruled for a refusal with no action name. Still silent in the menu, no line in the window. For Russell.
- deploy.py (41cc7a912's LOW): `wait_until_netlify_can_publish` returns `NetlifyWait`; 401/403 "tokenRefused", 404 "siteGone", "error"/"rejected" final, each GET given only the time left (`netlify_api(timeout=)`), the 60 seconds called a ceiling, not Netlify's; `upload_one_page` prints the cause and a ` Details:` line (Netlify's answer, never the token). These are log lines only (the app reads the exit status). `scripts/test_deploy*.py`: all OK. `verify-deploy.sh` NOT run (real sites; it never runs `--one-page`).
- Proof finding 1 (Windows ClubNounTests): contract side for `EveryClassSentenceInTheContractHasAClubFormOrAReason` (`staysClass.otherClassesMoved` was stale once the sentence stopped saying class: removed from `AssistContract.wordingThatStaysClass` and the generated file); test side for `TheThreeResultLinesAreTheMacsInAClub` (looked for the dropped "Because other classes moved").
- Proof finding 2: every row of `899-mac-a-mustfail.json` and `899-mac-b-mustfail.json` names one test method and one class; rows 16 to 18 added (H2, M1 naming, M1 window).
- Mac classes run: `TheWordsApprovedOn1217Tests`, `UndoDeployFolderAndFirstTests`, `EditUndoCommandsTests`, `AssistUndoIsEditUndoTests` (75 of 75); `ClubNounTests`, `AssistContractTests`, `UndoWebsiteOpFormatTests` (43 of 43); `UndoDeployRealHostsTests` (2 skipped, opt-in). `scripts/test_contracts.py` OK.
- Windows classes to run: `ClubNounTests`, `ContractTests`, `DuplicationWordingTests`, `AssistUndoIsEditUndoTests` (and a build: `AssistWording.Meetings.cs`, `AssistWording.Menu.cs` blank lines only). Windows still names only pages and folders in a refusal; the wider naming is Mac only (no contract case: the rule lives in Swift).
- Not done: L1 (`contentMissing`'s "Wait a moment" next step: words are Russell's), L3, L4.

## Set aside

- A refusal while another change is under way with no course known still makes the window say "nothing to undo". Log: "another change was under way".

## Done: Round 37 number 11 and #1091 (fourth writer, started 19:04, hard stop 20:44)

- Round 37 number 11: Remove Course and Remove Section make their archive in Archived, rename it into the held place (same name) before the step, and plan the step's own move of it back (`CourseArchiver.holdTheArchiveForItsMove`); `heldBy.zip` names it in Archived, so u7-4's `zipNow` reads it there going back and at the move's `from` going forward. Undo takes it off Archived, Redo lists it again (that very file), as often as asked. Refused before the step is written: renamed back (`putTheArchiveBack`). The list's prune: the `from` copy in the held place is deleted once an undone step leaves the list; for a step failed, rolled back or interrupted it is renamed back into Archived (`UndoHeldByZip.putBack`), so a refused or settled-back removal leaves its archive listed, as before. A section whose folder was already gone keeps the old way (no `removeTree`, the archive stays listed): set aside.
- Contract: `file-formats.json` -> `undoJournal.opKinds.removeTree` and `shared-rules.json` -> `scheduledDeployCancellation.order`, Round 37 sentences (prose only).
- #1091: Remove Scheduled Deploy asks nothing first, from the Section menu and the right-click menu: `SidebarView.cancelScheduledDeploy` at once (already one Undo step, u7-9). Every way a teacher removes a schedule on the Mac is that step (both doors of the command; the assistants' cancel_scheduled_deploy, which never asked); Plantoir's own turn-offs (overdue, kept for reference) never asked. The five words of the question stay in `removingOne.words` for Windows' `RemovalQuestionsContractTests` until S6; the rule says so.
- Tests: `UndoRemoveCourseStepTests` (20: four new, eight changed), `ScheduledDeployCleanupTests` (`testRemovingAScheduledDeploySaysRemoveAndAsksNothing`), `UndoWriterScanTests` (two counts with reasons). Run: those plus `UndoRestoreFromArchivedStepTests`, `CourseArchiverTests`, `RemoveCourseAsksAboutObsidianTests`, `SubjectMenuLayoutTests`, `AlertKeysTests`: 111 of 111 (1 skipped). Must-fail rows 3 to 7.
- Windows: ledger comments for E3g and #1091 (S6), no new key. Classes to run: `NamedGapLedgerTests`, `RemovalQuestionsContractTests`, `ContractTests`.
- Help, listed not changed: `help/pages/schedule-deploy.md` "Remove a scheduled deploy" step 2 (the alert and its Remove button); `help/controls.json` `removeScheduledDeployQuestion`, `removeScheduledDeployButton` and the Cancel control.

### Set aside
- Remove Section of a section whose folder is already gone: its archive stays listed after Undo. Log: "removed section <N>" with no folder taken out.
- Two removals of one course in the same second share an archive name (an older behaviour, not this piece's). Log: two "removed" lines in one second.
- A file already in the held place by the archive's name: the removal fails. Log: "Could not remove" with "already exists".

## Done: Round 35 number 1 with Round 37 number 8, and Round 35 number 2 (fifth writer, started 19:05)

- Contract: `undo.wording` gains `undoRollOverNewWebsiteNotDeletedTitle` ("The new website wasn't deleted", no stop, as ruled), `undoRollOverNewWebsiteNotDeletedMessage` (`{host}`, `{section}`), `undoRollOverNewWebsiteTryAgainButton`, and the object `undoRollOverNewWebsiteNotDeletedHost` (Netlify, Cloudflare). Ledger: `Reason899MacBS7c`, Windows' S7c; Try Again not held (Windows already says "Try Again").
- `UndoNewWebsiteAfterRollOver.afterTheUndo` takes `tellNotDeleted`: after a failed Delete Website the alert, Try Again (default, trailing) asks the host again and a second failure shows the same alert; Keep Website (leading, Escape) ends it, nothing more said. One trail line at the end as before. The menu's alert: `EditUndoCommandsModel.showTheNewWebsiteWasNotDeleted`.
- One alert for every way the deletion fails (no answer, no token, no Cloudflare account, a 403): the ruled words say "didn't answer". For Russell.
- Round 35 number 2: the report's list gains "  · The computer's own record of the crash, if there was one, with your account name taken out." after "what kind of Mac this is" (Windows had it from E3d). No contract home: the list is in each app's code.
- Found and fixed: `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts` was red since #1092 (its five sentences missing from the test's list; `removeCourseObsidianWhy` is prose and is skipped like `note`).
- Tests: `UndoNewWebsiteAfterRollOverTests` (`testAFailedDeletionSaysSoAndKeepWebsiteLeavesIt`, `testTryAgainAsksTheHostAgainUntilItDeletes`, `testKeepWebsiteAfterATryAgainStopsAsking`, `testTheNotDeletedWordsForBothHostsAreRuled`; `testADeletionTurnedDownLeavesTheRecord` replaced), `ProblemReportTests.testTheNoteNamesTheComputersRecordOfTheCrash`. Must-fail rows 8 to 11; row 12 for L5.
- Windows classes to run: `UndoWordingHeldHereTests`, `NamedGapLedgerTests`, `ContractTests`.
- Not done: the Get Ready sheet's dead undo mode (item C), for tokens.

## Done: the review's LOWs (2026-12-17-review-899-mac-b.md)

- L2: the doc comments of `noteALeftoverNotRepaired` and `waitUntil` are back over their own functions.
- L4: `ScheduledDeployRequest`'s doc (removing asks nothing, #1091); test 20's comment says it calls the release directly; the long `UndoObsidianHold` comment line wrapped.
- L5: the sidebar's plain-or-Obsidian choice is `RemovalRequest.askingAboutObsidianIfOpenThere`, tested by `RemoveCourseAsksAboutObsidianTests.testTheSidebarAsksAboutObsidianOnlyForACourseOpenThere`.
- L3, for Russell: an Undo or Redo refused about one of Plantoir's own files (a stylesheet, a json record) still says nothing, in the menu and the window; its words are his. Likewise a Settings change's plain "Undo" (above).
- L1, Help changed only where a sentence became untrue (Help build 14 of 14 OK):
  - `help/pages/schedule-deploy.md`, "Remove a scheduled deploy" step 2. Old: "An alert titled {{control:removeScheduledDeployQuestion}} opens. It says when the deploy was set for. Press {{control:removeScheduledDeployButton}}, or press {{control:removeScheduledDeployCancel}} to keep the deploy." New: "The scheduled deploy is removed. To take this back, choose {{menu:editUndo}}." The three controls stay in `help/controls.json`, now unused (a warning).
  - `help/pages/rename-remove.md`, "Remove a course" step 3 gains at its end: "If the course is open in Obsidian, the alert asks instead whether to close Obsidian and remove the course."
  - Listed, not changed: `start-of-year.md` "Undo it" lacks Round 36's deployed-since sentence; `make-room.md`'s "Choose Edit > Undo to take this back." under "The way back is the backup"; `putThemBack` unused; `help/outline.json` and `help/scenes.json` still describe Make Room's dropped sentence.
- Left as it is (with Russell): the Obsidian question in place of "Remove ICS3U?".

### Set aside
- None new for these items. A deletion failing for a reason other than no answer shows the same words; log: "offered, not deleted (<why>)".

## Done: the red Mac gate on 6b0470847 (fifth writer, started 21:23, hard stop 22:45)

- The two "unexpected exit" stops were crashes, not timeouts: `Plantoir-2026-12-17-200631.ips` (SIGSEGV in `UndoFoldCache.read`, on `journal.folderURL.standardizedFileURL`) and `-200908.ips` (SIGTRAP in `UndoJournalLocation.noFolderURL`). In both, the app's own `UndoMenuState.refresh()` ran `UndoMenuReading.judgedAnswers` off the main actor (a refresh point, a holds change) while the test's `tearDown` set `UndoJournalLocation.folderOverride` and removed folders on the main actor. The override was an unguarded `nonisolated(unsafe) static var URL?`; a read overlapping a write took a URL already freed. It is now kept under a lock (`UndoAppSeams.swift`). Test first: `UndoListPerFolderTests.testTheListsPlaceIsReadWholeWhileATestChangesIt`, must-fail row 13 (crashes unguarded, same stack as the gate's second crash; mac-proof prints it NOT-RUN because a crash leaves no "failed" line, the log's "Failing tests:" names it).
- Row 9: `false && await` does not compile; the row now sets `tryingToDelete = false` and discards the alert's answer. It then went red and crashed on `told[2]`; the test compares the alerts only when four were told.
- The Swift gate's 40 idle minutes: see the hand-back; nothing changed.

### Set aside
- `ActivityTrail.store` is also a `nonisolated(unsafe)` static a test sets on the main actor while off-main code may write a line; no crash names it.
