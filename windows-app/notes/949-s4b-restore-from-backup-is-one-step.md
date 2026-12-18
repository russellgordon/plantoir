# #949 S4b (Windows): Restore from Backup of a whole course is one step

Brief: `vm-tools/briefs/2026-12-17-win-S4b-restore-from-backup-is-one-step.md`. Branch `issue/949-s4b-restore-from-backup-is-one-step` from S4a bd6aa8dfb. Started 20:57, hard stop 22:57 (brief: 120 minutes; prompt: 23:15).

## As built

- `UndoDoor`: `Perform(UndoOpsDraft)` split into `BeginOps` (read back, paths, blobs, heldBy, recovery, begin) and the make; `BeginOnly(draft)` begins a step whose change the action makes itself, `CloseBegun(seq, ...)` closes it (`applied`; `failed`/`begin`/`actionStopped`; `interrupted`/`begin`/`setAsideByARestore`/paths). `Journal` exposed for the step id.
- `RestoreSwap.Hooks.BeginTheStep(payload, isAnArrival)`: called after the unpack, the different-course check, the settings, the pictures, the archive's flush and the third ask, once the arrival is decided, before the `swapping` record, which carries the step it returns (`journalStep`). A throw refuses the restore with nothing moved.
- `Undo/UndoRestoreBackupStep.cs` (new): over a course with a safety archive, one `replaceContents` at `courses/<CODE>` (before: the safety archive, `inZip` the course folder's name, the live listing; after: the backup, `inZip` the unpacked folder, the payload's listing; `leftOut` and `addOns` from `CourseArchiver.HoldWhatTheArchiveLeavesOut`, made internal); as an arrival one `createTree` held by the backup where it is (no move); `PicturesToHold` for a small backup (as Delete Backup). No step for a folder there with no archive (set aside). Close: applied, interrupted when the swap stopped part way, otherwise failed (and the leftOut zip deleted).
- `CourseRestorer.RestoreWholeCourse` (internal overload with the list, for tests) makes the step through the hook; `RestoreWholeCourseFrom` closes it; another change holding the list refuses with Restore Course's Win-36 sentence and trail line, as S3.
- `UndoRestoreSetAside.SwapHoldingTheList(ownStep:)`: the swap never sets aside the restore's own step.
- Get Ready's Restore Course goes through the same door, so it makes the step too (as the mac's one door).

## Not done

- Redo of a SMALL backup's arrival: the pictures from the store before the listing check (the mac's `UndoHeldByZip.putBackPictures`); not built, not tested (done-item 3 half).
- Recovery settling the course's unfinished restore before judging an arrival's `createTree` (S4a did it for `replaceContents` only); kill tests not copied.
- S4a's leftovers: recovery's put-back of a mixed step's contents (mac `UndoRecovery` 1254), the two-op tests, the small-backup pictures test on Redo.
- The trail lines `course restore kept files` / `course restore stopped part way` for an Undo or Redo of a restore: not checked here.
- The test of the record's `journalStep` at `swapping` and of the begin before the first move (the mac's kill-point test); the VM look (window capture) not taken.
- The S4a review (`vm-tools/briefs/2026-12-17-review-949-s4a.md`, read at 22:20): HIGH 0, MEDIUM 0, so nothing to fix here; its six LOWs left as listed there (1 no trail lines for what an Undo's own restore keeps, 2 the in-lock set-aside passes `trail: null`, 3 every other failure noted as "could not finish", 4 test 12's hand-made record, 5 S4a's notes contradict themselves, 6 stale comments).

## Tests

`UndoRestoreFromBackupStepTests` (5) and `UndoArrivalFromBackupsStepTests` (2), one file, tests-first 55fa86370: red by build (the internal `RestoreWholeCourse` overload absent; the file also lacked two usings, added at 0cdad054a, so its red is not a clean one). Writer scan entry added for the new file.

VM A, runs/s4b-5 at e336fc918: 12 classes (the 7 new tests, `UndoReplaceContentsTests`, `UndoHeldByZipTests`, `UndoRestoreFromArchivedStepTests`, `RestoreWholeCourseContractTests`, `RestoreTrailTests`, `UndoWriterScanTests`, `RestoreSettleTests`, `CourseRestorerStagedTests`, `SmallBackupSentenceTests`, `NamedGapLedgerTests`), 316 passed of 317, 1 skipped, 0 failed. s4b-3 found that the older restore tests keep their backup outside the working folder; such a backup now makes no step (see Set aside). s4b-4 was lost to Windows Update restarting VM A.

## Must-fail

`windows-app/notes/949-s4b-mustfail.json`, 10 rows, every `old` found once (script). Not run.

## Set aside (from the mac; nothing built)

- A course folder there with no settings: no archive, the old copy kept whole in Backups, no step. Trail: the restore's own line.
- A page saved between the safety archive and the swap: Undo offered, then refused by the listing check, nothing moved. Trail: "undo or redo refused … changed since".
- Undo of a restore of a course kept for reference leaves it unlocked (S4a's line).
- The backup renamed by hand before Redo: Redo greyed (identity).
- A backup outside the working folder (never in the app, where Backups is inside it; only older tests do it): no step, the restore goes ahead as before. Trail: the restore's own line, no step on the list.
