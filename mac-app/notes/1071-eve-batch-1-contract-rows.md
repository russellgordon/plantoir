# #1071 eve batch 1: the ruled rows are in the contract

Started 20:36, hard stop 22:06 (90 minutes). Base e8e92b859 (`origin/int/47-deploy`). Brief `vm-tools/briefs/2026-12-18-eve-batch-1-both-contract-the-ruled-rows-are-in-the-contract.md`, with the premise check's corrections.

## Rows (letter for letter from 2026-12-12-RULINGS-pm)
- Round 39 number 3: `undo.wording.redoRemoveCourseObsidianQuestionWithScheduledDeploys`; `removeCourseObsidianWhy`'s last sentence now says when Redo asks it.
- Round 39 number 7: `editUndoKeptFilesDeleted`, `editRedoKeptFilesDeleted`, object `keptFilesDeleted {why}`.
- Round 40 number 2 (Windows only): `editUndoDeployWebsiteFileInUseByAProgram`, `editRedoDeployWebsiteFileInUseByAProgram`, `editUndoDeployWebsiteFileInUseByAnotherProgram`, `editRedoDeployWebsiteFileInUseByAnotherProgram`, object `windowsRound40 {why}`. D4a1 was not in the base (no commit of it on `EditUndoWording.cs`), so no `InlineData` was added: D4a1 adds it.
- Round 39 number 5: `undo.deployStep.folderLeg` and `file-formats.json -> undoJournal.opKinds.folderDeploy` name keptIn `deploy-<pid>-<uuid>` and state the sweep; the premise check's two tightenings are in (decimal digits; pid 0 or untellable kept; the existing liveness helpers). New `undo.keptPlaceSweepCasesHow` and `undo.keptPlaceSweepCases` (nine rows, the brief's list).
- `scheduledDeployCancellation.order`: the "Windows, until its copy of u7-3" sentences replaced; the two `removalFailedAfterTurningItOff*` rows stay.

## Holds
- Mac `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts`: `saidOnlyOnWindows` gains the four Round 40 rows; new `notYetSaidOnTheMac` (redoRemoveCourseObsidianQuestionWithScheduledDeploys for batch 4; editUndoKeptFilesDeleted, editRedoKeptFilesDeleted for batch 2), each asserted still a contract sentence and absent from `ours`.
- Windows `NamedGapLedger`: two `UndoWordingHeldHere` rows (the kept-files pair, batch 3; the Redo question, batch 5, removed by hand since its paragraph breaks are never found said). No row for the Round 40 four.
- Sweep cases: no test on either platform walks every `*Cases` list (premise check's grep, empty), so no hold.

## Derived files
`shared-rules.json` and `file-formats.json` are authored. `Plantoir --write-contracts contracts` run after the edits: no byte changed.

## Runs
- Mac (through xlock, own derived data `.dd`): UndoSweepFindingsTests, RemoveCourseAsksAboutObsidianTests, ScheduledDeployCleanupTests, UndoOpKindsTests: 99 tests, 0 failures. The red states are must-fail rows 1 and 2 (not run by the writer).
- Windows: see the hand-back.

Must-fail rows: `mac-app/notes/1071-eve-batch-1-mustfail.json` (rows 1-4 Mac, 5-6 Windows).
