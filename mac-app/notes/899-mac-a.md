# #899 Mac A: the words approved on 2026-12-17 (parts 1 to 3 done, part 4 as ruled; Get Ready's undo mode checked, not removed)

Started 17:31; hard stop 19:11. Base `origin/dev` a501f60e3. Branch `issue/899-mac-a-approved-words`.

## Done: Round 33 numbers 1 and 2

- `undo.wording` gains Windows' eight keys (same names, Windows' words): `editUndoCouldNotBeChanged`, `editRedoCouldNotBeChanged`, `editUndoDiskFull`, `editRedoDiskFull` ("your {computer}'s disk"), and the four `undo…ObsidianDidNotClose`; and two new keys, `editUndoSettingsCouldNotBeChanged`, `editRedoSettingsCouldNotBeChanged` ("this course's settings", the words approved in the dialog of 2026-12-17).
- `UndoRefusal.couldNotWrite` carries `diskIsFull` (default false); the staging write in `UndoCheck` sets it on ENOSPC or EDQUOT. Trail reason: "nothing could be written to X, because the disk is full".
- `EditUndoWording.couldNotGoAhead`: full disk says so; `course_config.json` is "this course's settings"; a teacher's page (".md") or folder (no extension, no part starting with a dot) is named; anything else, `notReadable`, and a plain "Undo" (a Settings change) say nothing. A folder deploy's failed folder is named by the same rule.
- Tests: `TheWordsApprovedOn1217Tests` (9), `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts` (contract rows). Ran with `EditUndoCommandsTests`: 55 of 55.
- Must-fail: `899-mac-a-mustfail.json`, 4 rows.

## Windows side (director runs in a VM)

Classes now: `TheWordsDroppedOn1217Tests`, `EditUndoTheWordsOfRound33Tests`, `EditUndoSaysWhyTests`, `ContractTests`, `StartOfYearTests`, `SmallBackupSentenceTests`.

Part 1's note:

`NamedGapLedger.cs` (the `UndoWordingAheadOfTheContract` row goes), `TheWordsDroppedOn1217Tests` (contract comparisons in its place), a comment in `EditUndoWording.cs`. Windows says nothing for `course_config.json`; the two settings keys are the Mac's until S-line names the program (Round 37 number 7). Classes: `TheWordsDroppedOn1217Tests`, `EditUndoTheWordsOfRound33Tests`, `EditUndoSaysWhyTests`, `ContractTests`.

## Correction (second writer, started 18:00, hard stop 19:40)

Round 33 number 1 approved "this Mac's disk" for the Mac and "your PC's disk" for Windows. `editUndoDiskFull` and `editRedoDiskFull` now carry `{disk}`, and `undo.wording.diskFullDisk` holds both (`mac`, `windows`). Mac: `EditUndoWording.diskFullDisk`; Windows: `EditUndoWording.DiskFullDisk`, filled in `Fill`. New tests: `testTheContractCarriesBothDisksWords`, `testAFullDiskDuringTheStagingWriteIsReportedAsAFullDisk` (through `UndoJournal.undoNewest` and `UndoCheck`'s staging write, ENOSPC kill point), Windows `TheDiskIsWindowsOwnWordsInTheContract`.

## Done: Round 33 number 3 (Get Ready)

- `startOfYear.wording`: `takeThisBack` ("To take this back, choose Edit > Undo. After that, the backup “{backup}” is the way back.") replaces `undoAvailable`; `undoButtonAfterward` and `undoEndsWhenYouQuit` dropped (the rule's `undo.app` prose follows).
- Mac: the finished sheet's "Undo…" button and `offerUndo` go; the sheet says `takeThisBack`; "This undo is kept only while Plantoir is open" is no longer said on the plan, the result or the undo sheet.
- Windows: `StartOfYearWording.TakeThisBack` in `ByKey` (FinishedText uses it), the two constants and `UndoButtonAfterward` go, ledger row `StartOfYearWordingNotSaidHere` goes (`TheWordsDroppedOn1217Tests` now counts 4 rows), `SmallBackupSentenceTests` names `TakeThisBack`.
- Mac classes run: `TheWordsApprovedOn1217Tests`, `UndoSweepFindingsTests`, `StartOfYearTests`, `SharedMediaContractTests`, `StartOfYearPlanTableTests`: all pass (111 tests across the two runs). `scripts/test_contracts.py` OK.
- Left in the Mac: the sheet's undo mode (`StartOfYearSheetMode.undo`, `undoReady`, `StartOfYearUndoRegistry`) is now reached by no control in the app (the section menu's item went in u7-21); only tests open it. Not removed here.

## Done: Round 34 numbers 1 to 3, with Round 37 number 2 (third writer, 18:20)

- `assist-wording.json`: `editUndoDone`, `editRedoDone` (placeholder `{title}`, the item's own title), `nothingToUndoInThisWorkingFolder`, `nothingToRedoInThisWorkingFolder` (#1090, Windows' keys). `AssistToolRunner.outcome(ofTheWindows:direction:)` says them; a greyed Redo no longer ends in silence.
- Make Room: the four `makingRoomCannotBeUndone*` keys and the Mac's plan lines go; `class-planning.json` drops `undoRule.planWarns`; `assist-cases.json` drops the scenario proposed from Windows (#530). `laterClassesKeptNote` (and ForAMeeting) keep their first sentence.
- Undo Deploy: `undoNotAnsweredNext` / `redoNotAnsweredNext` end "…then choose Edit ▸ Undo Deploy again." / "Redo Deploy again."; the contract's `parked` line goes.
- Mac classes run: `AssistUndoIsEditUndoTests`, `AssistContractTests`, `MakeRoomForClassesTests`, `MenuVoiceTests`, `ClassPlanningContractTests`, `AssistScenarioTests`, `UndoDeployWebHostTests`, `UndoWebsiteOpFormatTests`, `DeployAsksAboutLaterClassesTests`: 115 of 115. `scripts/test_contracts.py` OK.
- Windows: `ContractTests` (WindowsOnlyWording loses four; the two methods compared by hand; `makingRoomCannotBeUndone` pair goes), `NamedGapLedger` (E3d's three rows and `Reason949E3d` go), the four `MakingRoomCannotBeUndone*` constants go; `TheWordsDroppedOn1217Tests` (0 not-said rows), `DuplicationWordingTests`, `DuplicateClassTests`, `ClubNounTests`, `InsertClassesTests`, `ClassPlanningContractTests` check the phrase is absent.

## Done: Round 37 numbers 3 and 5, Round 34 number 3's last sentence (fourth writer, started 18:29, hard stop 19:59)

- Round 37 number 3: `assist-wording.json` gains `editUndoCancelled` / `editRedoCancelled` ("Plantoir did not undo {step}, because you chose Cancel."; placeholder `step`, the item's title less its Undo or Redo). `EditUndoForTheWindow.cancelled(title:)` is answered when Cancel is chosen at the Obsidian question; `AssistToolRunner.outcome(ofTheWindows:)` says it; Edit > Undo itself says nothing (the menu speaks only for `.refused`). Tests: `EditUndoCommandsTests.testCancelAtTheObsidianQuestionIsSaidInTheWindowOnly`, `testCancelAtTheObsidianQuestionFromTheMenuSaysNothing`.
- Round 37 number 5: `otherClassesMoved` is now "The copy made before any of it is in Plantoir's Backups list." (contract and `AssistWording`). Checked by `AssistContractTests` (generated wording against the file).
- Round 37 number 6: NOT built (Russell, Round 37 number 14: not on either platform). The Mac's reply stays "There is nothing to undo…" while a sheet is open.
- Round 34 number 3 / Round 37 number 15: a website op whose before is "unknown" with the website still showing the deploy is verdict `beforeUnknown` (`UndoDeployStep.undoVerdict`); `UndoCheck` refuses `UndoRefusal.websiteBeforeUnknown(target:)` after any change since; it clears the list as changedSince did (ruling 13, `answerARefusal`). Alert `beforeUnknown`: title `undoNotAnsweredTitle` ("Section {number}’s website could not be put back.", ruled in Round 37 number 15), message `undoBeforeUnknownMessage`, no Next line. Before unknown with a later deploy live stays changedSince (new contract row). Redo never reaches it (an Undo of such a step never moves it): `alertWords(.beforeUnknown, redo: true)` is nil. Contract: `undo.websiteCheckCases` (row changed, row added), `undo.deployStep.alerts.beforeUnknown`, `words.undoBeforeUnknownMessage`. Trail reason: "<target> could not be put back, because what it showed before the deploy was never read".
- Mac classes run (this writer): `EditUndoCommandsTests`, `AssistUndoIsEditUndoTests`, `AssistContractTests`, `MakeRoomForClassesTests`, `ClassPlanningContractTests` (93 of 93); `UndoDeployWebHostTests`, `UndoWebsiteOpFormatTests`, `UndoDeployStepTests`, `EditUndoCommandsTests`, `TheWordsApprovedOn1217Tests`, `UndoSweepFindingsTests`, `UndoActionStepsTests`, `LinksChecklistTests` (134 of 134). `scripts/test_contracts.py` OK. Must-fail rows 12 to 15.
- Windows (same commit as the contract): `ContractTests` compares the two Cancel replies with the contract (`EditUndoCancelled("Undo {step}")`) and `WindowsOnlyWording` drops them; `ClassChangeWording.OtherClassesMoved` and the comment in `AssistWorkspace.cs` take the S line's own hunk from d84634d9f letter for letter, so the merge is clean. When the S line (949-s2/s3/s4a) merges: its `Reason949Round37` constant and ledger row, and its `ContractTests` `SaidAsTheContract(... "otherClassesMoved" ...)` line, go; `DuplicationWordingTests` goes back to `Key("otherClassesMoved")`. Windows' `EditUndoAnotherMessageIsOpen` pair (S line) is Round 37 number 14's to take out. Website rows: Windows holds them whole (Reason1071D2), nothing to change.
- Windows classes to run: `ContractTests`, `AssistUndoIsEditUndoTests`, `DuplicationWordingTests`, `DuplicateClassTests`, `ClassPlanningContractTests`, `TheWordsDroppedOn1217Tests`, plus part 1 to 3's: `EditUndoTheWordsOfRound33Tests`, `EditUndoSaysWhyTests`, `StartOfYearTests`, `SmallBackupSentenceTests`, `ClubNounTests`, `InsertClassesTests`.

## Not done

- The Get Ready sheet's undo mode. Checked: the only places that build a `StartOfYearRequest` are `SidebarView.swift` lines 1287 and 2382, both `mode: .getReady`; nothing in `QuartzTeachers` names `StartOfYearSheetMode.undo`, `StartOfYearPreparation.undo` or `whatAnUndoWouldDo` outside the sheet itself; the assistant (`AssistChangeHistory`) only mentions it in a comment. So no control opens it; only tests do (38 references in `StartOfYearTests`, `FolderRenameRefusesLinksAndGetReadyTests`, `UndoActionStepsTests`, `StartOfYearPlanTableTests`, `StartOfYearRestoreOfferTests`, `UndoReadAheadTests`, `PageTablesSheetTests`). Not removed within this writer's budget. Removal touches: `StartOfYearUndoRegistry.swift` (whole file; xcodegen), the sheet's `mode`, stages `undoReady` / `undone`, `undo()` and their view branches, `StartOfYearPreparation` step 5 (`record`), `whatAnUndoWouldDo`, `undo`, `Undone`, `CourseActivity`'s `deployStarted`, `StartOfYearWording`'s eight undo words, and the contract's `startOfYear.wording` keys `undoTitle`, `undoIntro`, `undoSkipped`, `undoAllAlreadyBack`, `undoButton`, `undone`, `undoLeftSome`, `undoHasEnded` and `startOfYear.undo.app`. Windows still says them (`StartOfYear.cs` ByKey) until its u7-21, so they would join the ledger's `StartOfYearWordingStillHere` row under `Reason899U7_21`.

## Help pages

Part 4: none. No page in `documentation/` or `website/` quotes “Undo that” will not take this back, the Cancel reply or the before-unknown alert (searched 2026-12-17).

Part 3: any Help page or `documentation/10-local-ai-assistant.md` passage that says Make Room "cannot be taken back" ("The PLAN says it too"), quotes the later classes note's second sentence, or names "Edit ▸ Undo Deploy Section N": new words above.


None changed by part 1 (Help does not quote the refusal sentences). Part 2: the website's day-to-day.html, Start of the Year, mirrors the old `undoAvailable` (`website/build.py` PUBLISH_MEANS_MARKING_A_PAGE names its phrase); its new words: "To take this back, choose Edit > Undo. After that, the backup “…” is the way back." Help's Get Ready page, if it names the sheet's Undo button, says the same.

## Set aside

- A Settings change's Undo that cannot write its file: nothing said. Log: "Undo of the setting … from the Edit menu was refused: nothing could be written to …".
- A full disk while making a staged folder tree (`makeTree`) says "could not be changed". Log: "nothing could be written to <folder>".
- A page or folder whose name holds a dot is not named. Log: "… is in use by another program".
- A website op with before "unknown" found at the moment of Redo: never reached (the Undo never moves such a step). Log: "Redo … was refused: … changed since".

