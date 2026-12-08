# 873-8b: what a restore set aside is never removed before Undo's seam has had it, and before what could not be kept is marked kept (#873, the mac's #909 and #899), 2026-12-07

Branch `issue/873-8b-the-copy-reaches-undo-before-it-goes`, stacked on `issue/873-8a-undo-sets-aside-what-a-whole-course-restore-replaced` at 5a2e931ae. Tests first: 7eea7fbd7 (built in VM A before it was pushed). Code: 5a2cdb7ba.

## For PROGRESS

- `RestoreSwap.Hooks.KeepingWhatWasReplaced` (`Action<string>?`, null in the app and on every door; the mac's `context.keepingWhatWasReplaced`, the contract's `undoSeam`). Called once in `FinishAfterTheCommit`, in the listing branch, after `KeepInANotInTheArchiveFolder` moved everything it picked and before the copy is removed, with the set-aside copy's path (the mac's 1314). Not on the keep-whole branch (`KeepsWhatWasReplaced`), not when the gather did not move everything.
- The settle's `Finish` passes `Hooks.Real with { KeepingWhatWasReplaced = seams.KeepingWhatWasReplaced }`; `RestoreSettle.Seams.KeepingWhatWasReplaced` is a test's seam, null in the app.
- Review 2a, LOW 2: `SwapSectionHoldingTheList` takes the `RestoreStaging` (instead of its aside path) and sets `staging.KeepAside = !kept.EverythingMoved` the moment `SwapSectionInPlace` returns, before `thenInsideTheLock`; the two assignments after the call (assistant route and menu route) are gone. A throw inside the lock after a part keep leaves the copy in staging with the left-out folder that did not move.

## For documentation 12

The whole-course finish hands Undo's seam the set-aside copy before it removes it (null on every door), and a one-section restore marks its copy kept from the left-out keep's result before anything else runs inside the list's lock.

## Must-fail lines

`vm-tools/guest/873-8b-mustfail.json`, four rows, every `old` ASCII and once at the head (checked by script). Not run by the writer.

1. The seam called after the copy is removed (moved after the removal): `RestoreWholeCourseContractTests.ARestoreArchivedFirstHandsUndosSeamTheSetAsideCopyOnceBeforeItGoes` (the copy read at the seam is empty).
2. The seam called on the keep-whole branch: `RestoreWholeCourseContractTests.ARestoreWithNoArchiveOverACourseNeverHandsUndosSeamTheCopy`.
3. The keep's result set after `thenInsideTheLock` again, assistant route (the in-lock set removed, the old assignment back): `SectionRestoreTests.AThrowInsideTheLockAfterAPartLeftOutKeepKeepsTheCopyWithTheGitThatDidNotMove`.
4. The same, menu route: `MenuSectionRestoreTests.AThrowInsideTheLockAfterAPartLeftOutKeepOnTheMenusRouteKeepsTheCopyWithTheGitThatDidNotMove`.

## Runs (VM A)

Tests first 7eea7fbd7: app build x64 succeeded; red: `RestoreWholeCourseContractTests` 1 failed of 112 (`ARestoreArchivedFirstHandsUndosSeam...`; the no-archive test green, as it should be), `RestoreSettleTests` 1 failed of 50 (`ADoneRecordsSettleHandsUndosSeam...`), `SectionRestoreTests` filter (it matches `MenuSectionRestoreTests` too) 2 failed of 35 (both routes' `AThrowInsideTheLockAfterAPartLeftOutKeep...`). `winvm.sh suite` printed no failure messages, so the failing lines are not recorded; each test passed after the code alone changed.

Code 5a2cdb7ba, once each: app build succeeded; `RestoreWholeCourseContractTests` 112/112, `RestoreRecordTests` 13/13, `RestoreSettleTests` 50/50, `SectionRestoreTests` 35/35 (with `MenuSectionRestoreTests`), `MenuSectionRestoreTests` 18/18, `SectionSwapTests` 13/13, `OneSectionRestoreContractTests` 20/20, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `UndoStackContractTests` 125/125, `UndoRestoreSetAsideSectionTests` 21/21. `RestoreKillTests` not run (the director's).

## Left for the next piece

Nothing of this brief.

## For the director

None parked. (Noted, not built: the one-section seam in `SwapSectionInPlace` is still called after the left-out keep whatever `EverythingMoved` says, as the brief left it.)

## Self-check

1. One invariant (the copy reaches Undo's seam before it goes; the section keep's result marked before anything else in the lock); nothing out of scope. No `contracts/` change, no Mac change.
2. One call of the seam, in `FinishAfterTheCommit`, after the gather moved everything and before the removal; none on the keep-whole branch; null on every door (only the settle's test seam and test hooks set it).
3. The section keep's result is set in `SwapSectionHoldingTheList` before `thenInsideTheLock`, the one function both routes call; a test for each route.
4. The tests-first commit compiled in VM A; its red tests are named above. Every must-fail `old` is ASCII and occurs once at the head.
5. No run left going; only VM A's lock, mine, taken and released; VM A parked.
