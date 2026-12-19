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

## Fix round (review M1 and L1 to L5), 2026-12-18
Started 20:58, hard stop 21:48 (50 minutes). Brief `vm-tools/briefs/2026-12-18-eve-batch-1-fix-the-sweep-rule-on-windows.md`; base 5e56ed7bd.
- M1: `folderLeg`, `opKinds.folderDeploy` and `keptPlaceSweepCasesHow` now say liveness is judged by the process id alone, whatever the name: kept while any process with that id runs. `WorkLease.cs` has no public helper that answers by the id alone (`OwnerIsAlive` with no name answers false at 463-466; `IsAliveOnThisMachine` is private and takes a name), so for Windows the contract says "a check by the process id alone" and names `OwnerIsAlive` only as what it is not; batch 7 builds it. The Mac's `ProcessLiveness.ownerIsAlive` stays named.
- Premise reconciled: the brief says a pid "not decimal digits" is kept, while Round 39 number 5's earlier rule and case 8 remove a name whose pid cannot be read. Both kept: a name with NO pid part (`deploy-<uuid>`, the dev-build leftover, case 8, unchanged) is removed; a pid part present but not decimal digits is kept (new case 12).
- L1: `folderLeg` is now the field list (each field whole), then Undo/Redo/changed since, then the sweep sentences, then "The rows are undo.keptPlaceSweepCases."
- L2: `scheduledDeployCancellation.order` says only what S2 did, and that Round 37 number 11's Archived listing is E3g's.
- L3: cases 10 (pid 0, `zero`), 11 (`cannotTell`), 12 (`notDigits`), all kept; existing numbers unchanged; the new process values named in the How.
- L4: the new `XCTAssertNil(ours[key])` cannot be aimed at alone: any held key put into `ours` also fails `XCTAssertEqual(ours, wording)`, since `wording` skips held keys. It stays for its message. Row 4 now aims at the new `saidOnlyOnWindows` check instead (a Round 40 row deleted from the contract while the Mac still skips it), which only that check sees.
- L5: Mac `saidOnlyOnWindows` entries are now each asserted still a contract sentence. Windows `UndoWordingHeldHereTests` looks for each sentence also as a C# literal writes it (`\n`, `\"`, `\\` escaped), so the Redo Remove Course hold turns red when Windows says it; the ledger reason no longer says "removed by hand". New must-fail row 7 (Windows) is that break.
- `Plantoir --write-contracts contracts`: see Runs below.

### Runs (fix round)
- Mac (xlock, `.dd`): with must-fail row 4 applied by hand, `UndoSweepFindingsTests` red at the new `saidOnlyOnWindows` assertion (line 357) only; restored. Then UndoSweepFindingsTests, RemoveCourseAsksAboutObsidianTests, ScheduledDeployCleanupTests, UndoOpKindsTests: 99 tests, 0 failures. `Plantoir --write-contracts contracts`: no byte changed.
- Windows (VM B, checkout read back as c73528d60): the five classes' filter (`~ContractTests` matches every contract class): 1995 passed of 1995. Row 7 applied in a local probe commit 4c69f1209 (never pushed, ref deleted): `UndoWordingHeldHereTests` red, 1 of 1. VM parked and unlocked.

## Second round (re-review M2, L6, L7), started 21:38, hard stop 22:08
- M2: `folderLeg` now says how a name is read: "The part of a name after deploy- is read this way: if the whole of it is a UUID (8-4-4-4-12 hexadecimal digits, either case), the name has no <pid>; otherwise, if it is <x>-<UUID>, <x> is the <pid>; a name of any other shape is kept." Echoed in `keptPlaceSweepCasesHow` (new process value `otherShape`) and `opKinds.folderDeploy`. Case 8's and 12's `why` name their shapes (their names already are a bare UUID and `x42-<UUID>`). New case 13: `deploy-foo`, kept.
- L7: the Windows parenthesis says "given no name and any kind but import".
- L6: nothing here; batch 5 removes its ledger row by hand (the hold misses concatenated, raw and verbatim literals).
- Runs: Mac four classes 99 tests, 0 failures; `--write-contracts` no byte changed. Windows VM B at e99282563 (read back): 1995 of 1995 passed (first attempt printed no totals and was re-run). VM parked, unlocked.
