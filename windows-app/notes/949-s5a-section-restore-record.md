# S5a (#949, Windows): a section restore is recorded and settled

Started 02:45; hard stop 04:15.

Brief: `vm-tools/briefs/2026-12-17-win-S5a-a-section-restore-is-recorded-and-settled.md`. Base: S4b's head 7cdbda8fa (S4b not merged yet). Branch `issue/949-s5a-section-restore-record`.

## Premise check

True at 7cdbda8fa, line numbers moved: `RestoreRecord` had no `section`/`route`; both routes (`RestoreSectionFromTheMenu`, `RestoreSectionSayingWhatWasKept`) already used one `RestoreStaging` (`backup/`, `as-it-was/`), so no layout change was needed on Windows; `RestoreSettleRule.Decide` is kind-blind and stays so. Undo's recovery (`UndoReplaceContents`) calls `RestoreSettle.Settle(..., onlyCourse)`, the one settle path, so it settles a section record with the same finish (nothing to add there).

## What was built

- `RestoreRecord`: `section`, `route`, `SectionKind`, `MenuRoute`, `AssistantRoute`.
- `CourseRestorer`: `SectionRecord` (kind section, section, route, `from: backups`, computer, owner); `PlanTheSectionsMoves` (section's children out in name order, treated outside files out, backup's children in in name order, `fromTheBackup` outside files in, relative to `courses/`); `SwapSectionInPlace` makes the planned moves after writing the record (`RestoreRecord.Write`: temporary file, flush, write-through rename) as `swapping`, writes `done` after the last move (a failed write is a failed move), writes `stopped` before `WayBackDidNotFinish`. `RestoreStaging.Finish` removes the record with staging unless the aside copy stays (a `done` record whose left-out folder could not move, or a stopped copy that could not reach `_backups`). `FinishASectionAfterItsCommit`: the route's keys from `backup/<CODE>/`, the built site's discard (menu: marker kept), the left-out folders, staging removed (left with its record when a kept folder cannot move).
- `RestoreSettle`: a section's `finish` runs `FinishASectionAfterItsCommit` and sets nothing aside; a section's `keep` (this computer's stopped record) and a blocked way back keep `as-it-was` through `CourseRestorer.KeepTheSetAsideFiles` (`Section N before a restore <stamp>`, trail line `section restore stopped part way`); `putBack` unchanged; `Settled.Section` set from the record; `Sentence` says `OneSectionRestoreWording.StoppedPartWay` / `StoppedPartWayNothingToOpen` (via `StoppedPartWaySentence`, archived false) for a section's `stoppedPartWay`; `didNotFinish` stays the whole restore's sentence.
- `NamedGapLedger`: the four `RestoreWholeCourseRecoveryCases` section rows let go.
- No `contracts/` change. Nothing a teacher sees changes when nothing is killed. INTERIM-OK: no interim compatibility.

## Tests

- `SectionRestoreSettleTests` (new, 5): the record before the first move (menu, with the outside files in it), the assistant window's record, a kill before every move and after `done` settled whole (page, timetable, section key), a stopped record kept as `Section 1 before a restore`, a way back that fails keeps the copy. The Mac's fifth (another computer's record left) is covered by the contract row replay, not repeated.
- `CourseRestorerTests` and `OneSectionRestoreTests` do not exist on Windows; `SectionRestoreTests` and `MenuSectionRestoreTests` run in their place.
- Tests-first 50977f09c (seams: `RestoreRecord.Section`/`Route`, `Settled.Section`). 273962987 sharpened the tests (outside files, the section key) after the red run was queued; those added asserts are covered by must-fail rows 4, 7, 8.

## Runs

- `s5a-1` at 6123a60e1 (vma): RED-CHECK 5 of 5 red at 50977f09c. Classes 315 of 319 (1 skipped), 3 failed: `SectionRestoreSettleTests.AKillAtEveryPointIsSettledWhole`, `SectionRestoreTests.NoSectionDoorCallsTheStore`, `MenuSectionRestoreTests.AWayBackThatDoesNotFinishOnTheMenusRouteSaysTheArchiveIsInArchived`. The proof file carries no failure messages; not diagnosed (token cap reached). Leads: the menu way-back test holds the first entry moved aside, and the plan now orders children `StringComparer.Ordinal` (was the folder's own order); `NoSectionDoorCallsTheStore` scans the bodies of `RestoreStaging` and the routes (check what it forbids beyond SharedMedia names, lines 408-412); the kill test may trip on a record or newcomers left after a put-back.
- `s5a-2` at 0aa26ba82 (sharpened tests): queued, result to `vm-tools/runs/s5a-2.proof.txt`; not read by the writer.
- Not run: `RestoreSettleTests`, `RestoreWholeCourseContractTests`, `UndoRestoreSetAsideSectionTests`, `UndoWriterScanTests`, `NamedGapLedgerTests` passed in `s5a-1` (they are in its 315).

## Must-fail rows

`windows-app/notes/949-s5a-mustfail.json`: 8 rows, the Mac's eight re-aimed at the Windows code; each `old` found exactly once at 0aa26ba82. Not run by the writer.

## Second writer

Started 02:56; hard stop 04:11.

- `NoSectionDoorCallsTheStore`: the test was stale since S3 (it scanned `Extract`, folded by S3 into `RestoreAsOneStep` and `MakeTheRestore`); failed on the base too. Fixed by merging `origin/dev` 3d51e59c2, which carries that test change (no conflict). Test changed, not product.
- `s5a-2` (0aa26ba82): the same 3 failed of 47; it printed no WHY lines.
- `s5a-3` (ea2636741, the three classes): took VM A's lock at 03:00, gave no result by 04:06; not retried (hard stop 04:11). Lock left as it is.
- Leads not proven: `AKillAtEveryPointIsSettledWhole` ends each snapshot with `Directory.GetDirectories(restoring)`, but a settle that removes staging also removes the empty `restoring` folder (`RestoreSwap.RemoveTheStagingFoldersWhenEmpty`, three levels), so that call likely throws `DirectoryNotFoundException` (test wrong, if so). The menu way-back test: not diagnosed.
- Final class run of the s5a-1 list: not done.

## Third writer

Started 04:12; hard stop 05:12.

- `AKillAtEveryPointIsSettledWhole` (`DirectoryNotFoundException` on `restoring`): a settle that removes the last staging folder removes `restoring` too, and the test's after-settle listing did not allow for it; the mac's test reads a missing folder as holding no record. Test changed, not product.
- `AWayBackThatDoesNotFinishOnTheMenusRouteSaysTheArchiveIsInArchived` ("Sequence contains no elements"): the `First()` was the test's own hook; the moves now go in name order (ordinal, the mac's `sortedByName`), so the empty `All Classes` folder moves first and holds no file to hold. The hook now holds the first moved entry that holds a file. Test changed, not product.
- Must-fail row 9 added (the way back's failure swallowed); not run.
- `s5a-5` at 1879ad0d3 (vma, the eight classes): 318 passed of 319, 0 failed, 1 skipped.

## Questions for Russell

- none

## Set aside

- Killed after `done`, before the swap's set-aside of Undo steps in flight: the settle finishes the section but sets aside nothing. Trail: the settle's line for the course ("restore" settle line) only.
- A settle that keeps left-out folders (`.git`, `node_modules` inside the section) says nothing to the teacher; the left-out keep's trail lines are written (corrected by S5b's second writer: as S5a left it the settle returned no `KeptAt`, so neither line was written; the S5a review, LOW 2).
- A section restore does not hold the course; a whole restore started meanwhile sees the section's record and refuses as another restore under way. Trail: the restore's refusal line.
- A `done` record kept because a left-out folder could not move is finished at the next launch: the section's keys are written again from the backup if `backup/` is still there (the live restore removes `backup/`, so in practice the keys are not rewritten). Trail: none beyond the settle; says nothing.
