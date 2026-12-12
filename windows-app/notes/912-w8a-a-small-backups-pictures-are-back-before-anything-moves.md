# #912 W8a (Windows): a whole-course restore of a small backup has its pictures back before anything moves

## Base

`origin/issue/912-w7b-an-undo-step-keeps-its-pictures-and-a-listed-picture-waits-again` at 83ac88895, with `origin/dev` eb495c1ae merged in (f34f65972, clean). Branch `issue/912-w8a-a-small-backups-pictures-are-back-before-anything-moves`.

Commits: the review's LOWs 1 to 3 first, as their own pair (tests 3274426ae, product 36934c4f2); then tests first f603effee (seams only: `Restored.PicturesNotPutBack`, the trail's `MediaNotPutBack` phrase; the fault case and both ledger rows), product 31c70ded2.

## Mac files copied

- `mac-app/QuartzTeachers/Models/WholeCourseRestore.swift` 320 to 425 (`mediaRestore` held, the one `defer`, `putMediaBack`, `refuseUnlessMediaWasPutBack`), 57 to 72 (`mediaNotPutBack` phrase), 554 to 571 (`noteLeftAsItWas(_ error:)`).
- `RestoreSwap.swift` 1107 to 1123 (unpack, settings, put back, guard, flush, `beforeTheSwap`).
- `SharedMedia/SharedMediaStore.swift` 1813 to 1825 (`fill`'s trail line), 919 and 1458 to 1545 (`checksumsOfMedia` walks with `namesLeftOut: []`, LOW 3); `SharedMediaTrail.swift` 74 to 84 (`backupMediaNotFoundLine`).
- Tests: `CourseRestorerStagedTests.swift` 566 to 680; `RestoreWholeCourseContractTests.swift` 733 to 768 (the small-backup fault fixture).

## Where Windows differs

- One engine function instead of a context closure: `RestoreSwap.Restore` calls W6's `PutPicturesBack` and `RefuseUnlessItsMediaWasPutBack` itself, at the marked place (`RestoreSwap.cs` 539 to 545).
- The store's restore is ended in one `finally` (`RestoreSwap.cs` 599) around the whole body and `SwapWithItsWayBack`, instead of a `defer`.
- `hooks.Reached("media")` is a Windows step name for the order test; the Mac has no step there.
- The trail line's course comes from `ActivityTrail.Note(…, course, 0)`'s `Place`, so `BackupMediaNotFoundLine` starts at "restoring"; the written line is the Mac's word for word.
- W6's names held as built: `SharedMediaStore(coursesFolder)`, `PutPicturesBack(unpacked, payload, currentCourseFolder, backupFileName, holding)`, `RefuseUnlessItsMediaWasPutBack(unpacked, backupFileName)`, `SharedMediaRestore.End`. No difference from the brief.
- Each picture's source is a path in the course as it is now (review of W5 to W7a), so the put-back runs before the swap, never after; the order test pins it.
- LOW 3: `SharedMediaWalk.MediaLeavingOutNothing` (a restore's search) skips only a link to a folder; the backup's own walk is unchanged.

## Recovery after a kill

The put-back (`RestoreSwap.cs` 539 to 545) comes before the `swapping` record (568 to 572). A kill before it leaves an `unpacking` record the settle clears with the staging; the OS lets go of a killed process's lock. No code, no kill test (785b-6a's note holds).

## Runs

- First run, VM B, `vm-tools/win-proof.sh` label `912-w8a-classes` on 31c70ded2: the plain runtime refetch REFUSED (`FETCH-RUNTIME-EXIT 1`: #1066 raised wrangler, a base pin), so the app did not build (`BUILD-APP-EXIT 1`); the tests built. Tests-first f603effee built (`RED-CHECK 6 failed of 7`, test 7 the guard). Classes 408 of 409: `RestoreRecordTests.TheRecordsAreUnpackingThenSwappingThenDoneAfterTheLastMove` pins the steps exactly and now meets "media"; fixed in df16a5d00 (the test's list gains "media" after "unpack").
- Second run, VM B, on df16a5d00 (`winvm.sh` lock, sync, `guest/912-w8a-full-fetch.ps1`, `guest/912-w8a-classes.ps1`, park, unlock): the FULL fetch (runtime deleted, `fetch-runtime.ps1` re-run) exit 0, `[OK] Native runtime ready`; app build exit 0. Classes: `WholeCourseRestoreSmallBackupTests`, `RestoreWholeCourseContractTests`, `RestoreKillTests`, `RestoreSettleTests`, `RestoreTrailTests`, `RestoreRecordTests`, `KeptCopiesTests`, `UndoRestoreSetAsideTests`, `WholeCourseRestoreInTheBackgroundTests`, `SharedMediaRestoreTests`, `SharedMediaRestoreContractTests`, `SharedMediaWriterTests`, `SharedMediaLockTests`, `SharedMediaSweepTests`, `SharedMediaWalkTests`, `UndoWriterScanTests`, `DialogTitleScanTests`, `NamedGapLedgerTests`, `ContractTests`: **409 of 409**, 0 skipped (the list-deny test ran). The parked VM B went back to its snapshot 02, so its runtime is the old one again: the next run on B needs the full fetch too.
- `UndoWriterScanTests` asked for no new writer.

## Must-fail rows

`vm-tools/guest/912-w8a-mustfail.json`, ASCII, each `old` found exactly once (counted: 1, 1, 1, 1+1, 1, 1, 1, 1, 1). Not run by the writer.

- R1 the put-back never runs, the guard kept: tests 1, 4, 5 (each refused with `MediaNotPutBack`).
- R2 `Fill` runs when `CanBeRestored` is false: tests 2, 3 (not refused).
- R3 the store's restore ended straight after the guard: test 5.
- R4 put-back and guard moved after the `swapping` record (two edits): test 6.
- R5 `SharedMediaProblem` out of the `catch … when` filter: tests 2, 3 (the error becomes `LeftAsItWas`).
- R6 `Fill`'s trail line removed: test 4.
- L1 `NamesIn` returns no names instead of stopping: `SharedMediaSweepTests.ABackupsFolderThatCannotBeListedStopsTheSweep` (skips where a list deny does not bite; it bit in W5's VM).
- L2 the record's reader catches only `JsonException`: `ARecordWithARepeatedKeyIsReadAsEmptyAndTheSweepGoesOn`.
- L3 the restore's search uses the zip's walk again: `SharedMediaRestoreTests.TheSearchOfTheCourseLooksUnderEveryName`.

Test 7 (`AWholeZipNeverTouchesTheStore`) is a guard, green on the base.

## For documentation 12

- A whole-course restore of a small backup fills the unpacked copy's Media before the `swapping` record and holds the store's shared lock until `Restore` returns or throws (one `finally`).
- A `SharedMediaProblem` keeps its kind through the engine; the trail's `course restore left as it was` says "the backup's pictures could not be put back" for `MediaNotPutBack`, "it could not finish" for any other.
- `backup Media not found` is written inside `Fill`: the course, the backup's file name, a count of how many, never a picture's name.

## Set aside

- A store that cannot be read at all while a small backup is restored (a denied `_backups\.shared-media`): a teacher reaches it only by changing folder permissions by hand; if never handled, the restore is refused with W6's words rather than the pictures' sentence.

## Parked

None.

## Self-check

1. Tests-first commit f603effee built in VM B before the push (the proof's red check built it, after the runtime fetch it runs, which refused; the full fetch ran in the second run). 2. `git grep -n "\.End()\|\.Dispose()" -- windows-app/Plantoir.Core/Models/RestoreSwap.cs`: one `mediaRestore?.End()` (599); the other two are the course hold's mutex. 3. `git diff --stat` on `contracts/` and `mac-app/`: empty. 4. Must-fail rows ASCII, each `old` once. 5. No string a teacher reads added (the trail phrase is the Mac's, the line the contract's); the trail carries a count and a file name; no interim sentence. 6. Edge cases only in "Set aside".
