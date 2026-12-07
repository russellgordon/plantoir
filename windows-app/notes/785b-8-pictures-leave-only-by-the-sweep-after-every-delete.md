# 785b-8 (#785): pictures leave only by the sweep, after every delete

Branch `issue/785b-8-pictures-leave-only-by-the-sweep-after-every-delete`, stacked on 5b's
429a5fe98 (piece 7 is NOT built: it waits on Russell's decision about the sizes shown; this
piece leans on nothing of 7's, so nothing was done without). Writer: Opus.

## For PROGRESS

Every door that removes a backup's zip starts exactly ONE sweep of the working folder's
shared Media store after the zip is gone, off the main actor, awaited by nothing, never
waiting for the store's lock: `WorkspaceModel.deleteBackups` (one or several) after its
removal loop, `CourseArchiver.pruneBackups` after both `removeAllButTheNewest` calls (every
saved copy, in the app, the assistant and the MCP server), and `WorkspaceModel.pointAtFolder`
when a window opens a working folder. One starter, `SharedMediaSweeping.start`
(`Models/SharedMedia/SharedMediaSweeping.swift`), `@concurrent` sweep. Nothing else deletes
under `.shared-media/`; `SharedMediaSweepRule` is unchanged. The trail is bounded: a busy
store writes no `shared backup Media swept` line; any other kept-everything reason writes it
once per working folder per reason per run of the app (`OSAllocatedUnfairLock` memo keyed by
the store's path and the line). New `backups.sharedMedia.sweepRunsWhen`; the event's `why`
in `shared-rules.json`; doc 09's store section. Nothing new on screen, so no HIG page applies.

## For documentation 12

#912's owed item 2, for Windows: never delete under `.shared-media/` except through the
sweep. Start the sweep once after a delete (one backup or several: one sweep for the whole
delete, after every zip is gone), once after each pruning, and once when a window opens a
working folder; off the UI thread, never awaited by the door, never waiting for the lock (a
busy store deletes nothing). Trail: no line for a busy store; other kept-everything reasons
once per folder per reason per run; removals every time; nothing for a sweep with nothing to
do. The words are `backups.sharedMedia.sweepRunsWhen`. Checked: no Windows file reads
`sweepRunsWhen` (`grep -rl sweepRunsWhen windows-app` is empty), so Windows stays green.

## Measured

One `SharedMediaStore.sweep()` of a store holding 10 small backups of a 300-picture course
(310 store files, 20 KB each), Apple M4 Pro, Debug test host: 383, 389, 386, 390, 392 ms
(about 385 ms), off the main actor. Written in doc 09.

## Must-fail lines

Log: `windows-app/notes/785b-8-mustfail.log` (each sabotage built, run, failing line kept,
restored with `git checkout`; the M3 entry appears twice: see M3).

- M1 (no start in `deleteBackups`): RED, `testDeletingOneBackupIsFollowedByOneSweep` "q,
  needed by A alone, is gone", `testDeletingSeveral…` count 7 vs 8, the survive guard's
  "one"/"several" doors, the list test's trail count.
- M2 (no start in `pruneBackups`): RED, `testPruningIsFollowedByOneSweep` and the guard's
  "prune" door.
- M3 (start moved before the loop): first run GREEN by a timing race: `start` is `nonisolated`, so
  the task runs on the global executor, and the removal loop happened to win it. Added a test seam `SharedMediaSweeping.whenStarting` (called at the moment
  of the start; nothing in the product sets it) and an assertion in
  `testDeletingOneBackupIsFollowedByOneSweep` that A's zip was already gone at the one start.
  Second run RED at line 53: `XCTAssertEqual failed … one sweep, started after the zip was gone`.
- M4 (one start per deleted item): RED, count 13 vs 12.
- M5 (busy store writes its line again): RED, `testTheSweepNeverWaitsForTheLock` "a busy
  store writes no trail line".
- M6 (`undoHonouredFor` one day): RED, `SharedMediaContractTests` lines 105 and 140
  (`testEverySweepCaseIsDecidedAsTheContractSays`); restored.
- M7 (`sweepOffTheMainActor` `@MainActor`): RED, `testTheSweepRunsOffTheMainThread`.

- M8 (review 1, L1: `forgetWhenFoundUnneeded(list.checksums)` removed from step 3): RED,
  `testAPictureListedAgainWaitsAgainAfterItsBackupIsDeleted` line 211 "x waits again from the
  delete's sweep, not from 15 days ago"; restored.

## Runs

- Tests first (efe0c6206) on the base: compiled, 8 tests, 13 failures. Quoted:
  `XCTAssertFalse failed - q, needed by A alone, is gone` (one, several, prune, open),
  `XCTAssertEqual failed: ("0") is not equal to ("1") - one sweep for the whole delete`,
  `("0") is not equal to ("1") - one kept-everything line`, `XCTUnwrap failed … a sweep was
  started`, `("nil") is not equal to ("Optional(false)")`. The tests-first commit declared
  `SharedMediaSweeping` with its seams only and no `start` (as 5b's tests-first used seams
  that kept the base's behaviour). Guards green on the base: `p`, `r`, `s` survive in every
  door of `testAPictureAnyRemainingBackupNeedsSurvivesEveryDoor`, and B and the other
  computer's backup restore whole; the list test was red on the base only for the trail count.
- With the code, after merging `origin/dev` (merge 4afe2aba5): the brief's 12 classes, 236
  tests, 0 failures (SharedMediaSweepDoorTests 8, SharedMediaStoreTests 32, UndoWriterScanTests
  6 among them). Final run after the M3 seam: the same 12 classes, 236 tests, 0 failures.

- Review 1 fixes. Tests first (dfa3b7e5b): compiled, `SharedMediaSweepDoorTests` 9 tests, 1
  failure, line 211 (L1's sequence: the picture went at the delete's sweep). With the fixes: the
  same 12 classes, 237 tests, 0 failures.

## Review 1 (L1 to L4)

- L1: a backup being written now drops the pictures it lists from this computer's sweep record
  (`SharedMediaStore.forgetWhenFoundUnneeded`, step 3, under the shared lock; two writers take
  turns by an exclusive `flock` on the store's folder). With a sweep that finds a file needed
  dropping its moment already (`decide`), the wait always runs from the latest moment a picture
  stopped being needed. `decide`, `sweepCases` and `honoured` unchanged; no new case: the sweep
  rule's "the first sweep to find a file unneeded writes the moment down" already reads this
  way. For the director: `writeRule` does not name this step; one clause after "a pending list
  naming every checksum" ("and this computer's sweep record forgets when it found them
  unneeded") would, at the next contract edit.
- L2: `keptLinesWritten` moved to the store's stored properties; `sweepOffTheMainActor` has a
  doc comment.
- L3: the four seams of `SharedMediaSweeping` and their uses are behind `#if DEBUG`.
- L4: M3's explanation above corrected.

## For U5

The delete door removes only the zip, one `FileManager.default.removeItem(at: item.fileURL)`
per backup inside its loop, and starts the sweep once after the loop; it never touches
`lists/backup-<zip>.json` or anything in the store (the list copy is the sweep's, honoured by
its own moment). A comment at the removal names what U5 inserts there, BEFORE the zip leaves
`_backups/`: `SharedMediaStore.keepForUndo(stepID:checksums:writtenAt:)` with
`list(ofBackupNamed:zipURL:).checksums`; the sweep after the delete then keeps those pictures
by the Undo list (61 days). Nothing of U5 is built or called.

## For #1063

The cap's removals go through the delete door, so the sweep follows them with no new code
(said in `SharedMediaSweeping`'s doc comment).

## Left for the next piece

Piece 7 (sizes) is not built; this branch does not depend on it. Help (piece 9) unchanged.

## Parked

- Question for Russell (edge case, not built): a picture listed ONLY by another computer's new
  backup, whose zip is deleted on that computer before any sweep here sees it, keeps this
  computer's old moment; the 14-day shared wait from that old moment still applies.

## For the director

- The fixture's restore check uses `WholeCourseRestore.restore(fromZipAt:courseCode:coursesDirectoryURL:)`
  and `picturesNotPutBack == []`, as the brief asked.
- `OSAllocatedUnfairLock`: the brief pointed at `SetUpRecord.swift`, which does not exist on
  this branch; nothing in the app used it before. Added `import os` to `SharedMediaStore.swift`.
- The memo's key is the store's path plus the kept line's words (which carry the reason).
- sweepCases: 38 rows, every one green and unedited (`honoured` unedited too, checked by
  comparing the JSON with 429a5fe98). `SharedMediaSweepRule.swift` diff is empty.
- `contracts/` touched: both gates at batch gate D.
