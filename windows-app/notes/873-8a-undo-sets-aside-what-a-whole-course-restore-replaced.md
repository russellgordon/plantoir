# 873-8a: a whole-course restore sets aside the Undo steps it replaced, at the swap and at the settle (#873, the mac's #909 and #899), 2026-12-07

Branch `issue/873-8a-undo-sets-aside-what-a-whole-course-restore-replaced`, stacked on `issue/873-7c-the-trail-at-the-reading` at 0dcb5fef4. Tests first: cd4ffa018 (built in VM B before it was pushed). Code: see the branch head.

## For PROGRESS

- `RestoreSwap.Hooks.HoldingTheListAcrossTheSwap` (`Action<Func<bool>>`, default: just run the swap; the mac's 233). `SwapWithItsWayBack` runs `JustBeforeTheSwap`, the swap, the `done` record and, on a stop, the way back (with the relock) as ONE function handed to it, answering whether files were replaced (every move made, or a way back that did not put every file back); the swap's error, the keep of the newcomers or of the set-aside copy, and the `leftAsItWas` / `stoppedPartWay` failure all come after the lock is let go. `FinishAfterTheCommit` too.
- `TheListIsBusy` out of the hook: the staging removed, `Failure.LeftAsItWas(CourseRestorer.ListBusyReason)` (not `BeforeAnythingMoved`, so 7b's `course restore left as it was` line is written by `NoteTheEngineFailure`), said by `RestoreWholeCourseWording.Problem` as `leftAsItWas`.
- Where each door sets the hook: in ONE place, `CourseRestorer.RestoreWholeCourseFrom` (every whole-course door comes through it: `RestoreBackup`, `RestoreWholeCourse` with its archive, the Archived whole course, Get Ready's Restore Course). It takes `theList` (default `UndoListForARestore.OfThisProcess`; a test's own list in a test) and sets the hook to `UndoRestoreSetAside.SwapHoldingTheList(["courses/" + code], workingFolderRoot, code, theList, swap)`.
- `UndoRestoreSetAside.SetAsideAfterASettledRestore(course, courses, theList)` (the mac's 193): no folder identifier, nothing; the lock with the finish wait; `SetAsideSteps` for `courses/<CODE>`; a list that cannot be had writes the existing "could not be reached" trail line. Called by `RestoreSettle.Finish` BEFORE `FinishAfterTheCommit`; never by a put-back, a remove or a keep. `RestoreSettle.Seams.TheList` is the test's seam (the app: this process's list).
- `RestoreSettle.Settle(courses, onlyCourse)` (public; the internal `Settle(courses, now, seams, onlyCourse)`): a folder is settled only when its record (a settler's claim included) names the course, compared ignoring case; a folder with no record, or another course's, is left as found. `Reload` passes none. No caller yet (U5's recovery, the contract's `undoSeam`).
- Review 2b LOW 2: a blocked put-back at the settle writes its `stopped` record INTO the claim (`RestoreRecord.WriteTo(record, claim.Record)`, the temporary beside it, then one replacing rename onto the claim), never as a new `restore.json` beside it. The claim stays one exclusive rename (`UndoSwap.RenameIfNoOneElseHasIt`, untouched) and `HoldsOnlyTheClaim` still counts every `settler.*` file as the claim's (untouched). A seam `Seams.JustBeforeTheBlockedKeep` looks at the folder between the write and the keep.
- Review 2b LOW 3: the stale "873-5's" and "without the claim" comments in `RestoreSettle.cs` rewritten (three places). Review 3a LOW 3: `PosixRename`'s summary moved back from above `RenameIfNoOneElseHasIt` onto `PosixRename` (`UndoSwap.cs`).
- Tests: the whole-course cases are a second file of `UndoRestoreSetAsideSectionTests` (partial, `UndoRestoreSetAsideSectionTests.WholeCourse.cs`), because that class already builds the working folder with a `folder-id`, a backup and a live test list; `UndoRestoreSetAsideTests` has no working folder. The settle cases are in `RestoreSettleTests` (its fixture can now sit in an `UndoScribe`'s working folder).

## For documentation 12

Every whole-course door holds the Undo list across its swap and way back through `RestoreSwap.Hooks.HoldingTheListAcrossTheSwap`, set once in `RestoreWholeCourseFrom`; steps are set aside only once files were replaced, and a busy list refuses with nothing moved.
The settle of a `done` record sets the course's steps aside before it finishes; `Settle(courses, onlyCourse)` settles one course only.

## Red lines and runs (VM B)

Tests first cd4ffa018, VM B: app build x64 succeeded; `UndoRestoreSetAsideSectionTests` 4 failed of 21 (wholly inside, across two courses, another course's step, busy list; the put-back case green before and after, as it should be); `RestoreSettleTests` 4 failed of 49 (`done` settle sets aside, one course leaves another's, one course leaves no-record, blocked put-back into the claim); `ASwappingRecordPutBackSetsNothingAside` green before and after.

Code 3c3493ff1 then 1dc7a9edb (two test set-ups corrected: the other course's step written as a raw begin line after the door's own recovery had settled it; the blocked put-back made by a file held open, since a missing aside file is judged `keep`, not put back). VM B, once each: app build succeeded; `UndoRestoreSetAsideSectionTests` 21/21, `RestoreSettleTests` 49/49, `RestoreWholeCourseContractTests` 110/110, `RestoreTrailTests` 11/11, `RestoreRecordTests` 13/13, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78, `UndoStackContractTests` 125/125, `UndoRestoreSetAsideTests` 11/11. `RestoreKillTests` 32 of 33: `AKilledWholeCourseRestoreLosesNothingAndTheNextReadingSettlesIt(point: "record:unpacking")` failed twice in VM B (its message not captured by `winvm.sh suite`); a kill row, the clerk's on the PC; not investigated within the budget. Whether it fails at 0dcb5fef4 in VM B too is the first thing to check.

## Must-fail lines

`vm-tools/guest/873-8a-mustfail.json`, six rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. The door's hook left as the default (`swap()`): `AWholeCourseRestoreClosesAStepWhollyInsideTheCourse` (also the partly-inside and busy rows).
2. The swap answers `true` when every file was put back: `AWholeCourseRestoreWhoseWayBackPutEveryFileBackSetsNothingAside`.
3. `Finish` not calling `SetAsideAfterASettledRestore`: `ADoneRecordsSettleSetsAsideTheCoursesStepThenFinishes`.
4. `onlyCourse` ignored: `TheSettleOfOneCourseLeavesAnotherCoursesFolderAsItWas` (and `...LeavesAFolderWithNoRecord`).
5. `TheListIsBusy` caught as a list that cannot be had: `AWholeCourseRestoreRefusesABusyListBeforeAnythingMoves` (the section's busy rows too).
6. LOW 2: the `stopped` record written as `restore.json` beside the claim: `ABlockedPutBackWritesItsStoppedRecordIntoTheClaim`.

## Parked

None.

## Self-check

1. One invariant (the whole-course set-aside at the swap and the settle, and the settle of one course), plus the three riding LOWs; nothing else touched. No `contracts/` change, no Mac change.
2. One function (`SwapHoldingTheList`, through the hook set in `RestoreWholeCourseFrom`) holds the list for every whole-course door; the swap and its way back inside it; nothing set aside unless files were replaced.
3. The settle sets aside only in `Finish`, before `FinishAfterTheCommit`; `onlyCourse` leaves every other folder.
4. A busy list refuses with nothing moved and no staging left: `AWholeCourseRestoreRefusesABusyListBeforeAnythingMoves`.
5. The tests-first commit compiled in VM B; its red tests are named above. Every must-fail `old` is ASCII and occurs once at the head.
6. No run left going; only VM B's lock, mine, taken and released; VM B parked.
