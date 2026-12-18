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
