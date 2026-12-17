# #899 u7-19: live, a rename writes no rename record

Writer started 04:03, hard stop 05:20 (by the clock). Branch `issue/899-u7-19-rename-records-live` from u7-10c's head d1effb6f5.

## For PROGRESS

Live, Rename Folder and Rename Unit Word write no rename record; a rename killed part way is settled all or none by the list's recovery alone. Shadow keeps its record unchanged until u7-21 deletes shadow mode.

## Premise check (at d1effb6f5)

- Still true: both claims (`RenameRecordClaim`, `UnitWordRenameRecordClaim`) wrote the record in every mode; scan entries `SpecialFolderRenamer.swift` (5) and `UnitWordRenamer.swift` (4) said `waitsFor: U7 (the rename record ...)`.
- Changed since the brief: the live kill-point tests already existed (`UndoRenameFolderStepTests.killARename`, `UndoUnitWordRenameStepTests.killTheRename`, both live, both recover with `UndoRecovery.recoverAndRederive` as launch recovery does since u7-10 to u7-10c) and were green: live recovery already settled every kill point whole. What was missing was only that the record was still written live, and two unit-word record tests (4, 4b) ran LIVE while pinning the record. So the piece is the claim's mode guard plus the tests, not new recovery code.
- Rename Course: no record (checked: only the two renamers, the two restores that read it, and the settings sheet use `renameMarkerURL` / the claims).
- Deviation from the brief: no new class `UndoRenameLiveRecoveryTests`. The kill-point fixtures live in the two existing classes; the new tests are there, and the live record checks are inside their existing kill helpers, so every kill point already listed is covered without copying fixtures.

## For documentation 12 (Windows)

Windows copies: the folder-rename and unit-word-rename record claims read the mode once when created and, in live mode, write no record (`renameIsStarting` returns at once); put-back and clear behave as before (with no record of this run's own, they touch nothing except, on a whole folder rename, an earlier record of the same rename, as today). Shadow: unchanged. No contract key added or changed; no ledger row needed (no new contract case).

## Runs

- Tests-first commit 2a6b4fa94, seen RED (`.dd/run-red.log`): 65 tests, 21 failures, every one "a live rename wrote a rename record": `UndoRenameFolderStepTests` testLiveARenameWritesNoRenameRecordWhileItIsMade, testLiveARenameKilledBetweenItsSectionsIsSettledByTheListAlone, testARenameKilledBetweenItsMovesIsWholeAfterRecovery, testARenameKilledBetweenItsMovesAndItsPagesIsWholeAfterRecovery, testARenameKilledBeforeAppliedIsWholeAfterAfterRecovery, testARenameKilledBeforeAnyOfItsSwapsIsWholeAfterRecovery; `UndoUnitWordRenameStepTests` testLiveTheRenameWritesNoRecord, testARenameKilledBeforeEachOfItsSwapsIsWholeAfterRecovery (at beforeSwap(0) to (8) and beforeApplied).
- Green: 147 of 147 (one fix after the first green run: `testWhileARenameRunsAnotherWindowsCopyOfTheCourseIsHeldToo` read the record live; now compares it as optional, nil before and after). Classes UndoRenameFolderStepTests, UndoUnitWordRenameStepTests, UndoWriterScanTests, BackupTests (reads UnitWordRenamer.swift), SpecialFolderRenamerTests, RestoreDuringAFolderRenameTests).

## Must-fail lines

`windows-app/notes/899-u7-19-mustfail.json`, 5 rows, each `find` exactly once at the head (checked by script), aimed at code: record written live (folder, unit word); live recovery skips a rename; shadow record path changed; between-sections result differs (shadow reading). Not run by the writer.

## Set aside

none

## Parked

none

## For U7

- u7-21 deletes the record, both claims, `interruptedRenameTarget` and the scan entries (`waitsFor: U7n`).

## For the director

- Gates: Mac gate only (no `contracts/`).

## Self-check

1. One invariant; files: the two renamers, two test classes (one cross-window test's record check made live-correct), the scan reasons, documentation 09, these notes. 2. Tests-first seen red (above). 3. Own classes and source readers only, no gate. 4. Five rows, finds unique, none run. 5. House style: no GCD, no map/filter/reduce/$0; MARK sections added (Computed properties) in both claims. 6. Switch off, nothing offered, no teacher-visible change. 7. No contract row. 8. Set aside: none.
