# 873-3: a whole-course restore holds its course, and its record says where it is before each step (#873, the mac's #909), 2026-12-07

Branch `issue/873-3-the-record-and-the-hold` from 2's head 336450767. Brief `vm-tools/briefs/2026-12-07-873-3-the-record-and-the-hold.md`.

## For PROGRESS

- Built, `Plantoir.Core/Models/RestoreSwap.cs`: `Restore` takes the course's hold first (`HoldTheCourse`; refused: `Failure.AnotherRestoreUnderWay`, nothing written), lets go however it ends (`using`, `LetGo`, same thread), makes the staging folder, and writes the record before each step: `unpacking` before the unpack; `swapping` with every planned move before the first move (a failure to write it: the staging goes, the error is the restore's); `done` after the last move (a failure ignored: the record stays `swapping`, the `knownLimits` case); `stopped` after a way back that did not finish, before `KeepTheSetAside` (a failure ignored). The archive made first is flushed after the settings check and the #912 comment, before the plan and the `swapping` record. `RemoveStaging` removes the record (and a left temporary) with the staging folder.
- `Plantoir.Core/Models/RestoreRecord.cs` (new): the record, its one writer (`Write`: `.restore.json.tmp`, `Flush`, `UndoSwap.Rename(..., replace: true)` over `restore.json`), its one reader (`Read`: absent key null, unknown key ignored, the mac's records read), `Flush` (`FileStream.Flush(true)`, the record's temporary and the archive), `MomentText` (the mac's `momentText`: ISO 8601, milliseconds, `Z`). Keys as `restoreRecord.fields`; nulls left out, as the mac leaves them out; `archiveBegan`, `leftOutOnPurpose`, `keepsWhatWasReplaced`, `writtenAfter` and `journalStep` are read, never written here.
- `Plantoir.Core/Models/ThisComputer.cs` (new): `ThisComputer.Id`, `HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid` from the 64-bit view, `unknown-windows` when it does not read (the mac's `unknown-mac`). The one function #912's store reuses.
- `RestoreWholeCourseWording.AnotherRestoreUnderWay`; `Problem` says it for `Failure.AnotherRestoreUnderWay`. Nothing new on screen: the alert at `SidebarPane.xaml.cs` 2072 says the `RestoreException` as before.
- Doors: `RestoreWholeCourseFrom(zip, code, courses, hooks, archivedFirst, fromArchived)`; `RestoreWholeCourse` passes the archive's path; the Archived whole-course route passes `fromArchived: true` (the record says `from: archived`). `CourseActivity.BeginRestore` stays as it was (the in-process hold Rename folder reads).
- `RestoreSwap.Hooks` gained `Reached` (`record <phase>` before each record, `unpack`, `keep`) and `Flushed` (each file flushed), both null in the app.

## The hold's design, and what was rejected

- A named mutex, `Local\Plantoir-restore-` and the lower-case hex SHA-256 of the full path of `courses\_backups\<CODE>` lower-cased (one spelling for every copy of the app in this session; the folder itself is not made), taken with `WaitOne(0)`. Held by another thread or process: refused. Abandoned (its holder died): taken, as the mac's `flock` is let go when its process ends. A mutex that cannot be made at all: the restore goes ahead unheld, as the mac's `notHeld`. Taken before the staging folder or the record exists, so a restore that loses writes nothing. A mutex is re-entrant on its owner thread, so a second restore on the SAME thread is not refused; the engine is synchronous and the app runs one restore per call, so that cannot happen in the app; the tests take the other hold on a dedicated thread.
- Rejected: a lock FILE (litter in a folder a teacher sees and OneDrive syncs; the mac rejected one in `restoring\` for a removal race); a new lease kind (a contract row nobody has ruled); `CourseActivity.BeginRestore` alone (it does not see another process). Another computer is not held by this (a synced folder carries no lock); its record is what 873-6's third refusal counts.

## The flushes

- Each record: written to `.restore.json.tmp`, `FileStream.Flush(true)` (FlushFileBuffers, which needs a handle that may write; nothing is written through it), then `UndoSwap.Rename(replace: true)`: the POSIX-semantics rename or `MoveFileEx` with `MOVEFILE_WRITE_THROUGH`. Windows gives no handle on a folder to flush, so the write-through rename stands for the mac's folder flush.
- The archive made first: flushed the same way before the `swapping` record. A flush that fails is no refusal: the archive was written and closed whole by `CourseArchiver`, and only whether it has left the disk's own cache is in question; refusing would refuse a restore the teacher asked for over that alone.

## For documentation 12

- The hold: a whole-course restore holds its course with a named mutex (`Local\Plantoir-restore-<sha256 of courses\_backups\<CODE>>`) before anything is written; another restore of it on this computer is refused with `anotherRestoreUnderWay`, nothing written.
- The record: `courses\.internal\restoring\<id>\restore.json`, in `restoreRecord`'s shape, says `unpacking`, `swapping` (with every move), `done` or `stopped` before each step; it goes with the staging folder; the mac's records read here.
- The flush: each record goes to `.restore.json.tmp`, `Flush(true)`, and a write-through rename over `restore.json`; the archive made first is flushed before the first move.

## Tests

- `RestoreWholeCourseContractTests`: the replay lays `heldByAnotherRestore` (the hold taken through `RestoreSwap.HoldTheCourse` on a dedicated thread, let go there after the case; `HoldOnAnotherThread`), checks `says` `anotherRestoreUnderWay` equal to the filled template, and that `courses\.internal\restoring` was never made. `AnotherRestoreUnderWayIsTheContracts`. Ledger: row 18 and `anotherRestoreUnderWay` out; `Reason873Record` removed (no row used it); `Reason873Settle` no longer says Windows writes no record.
- `RestoreRecordTests` (new, 11): swapping with row 1's moves in order before the first move (and the record's other fields); unpacking before the unpack; unpacking, swapping, then done after the last move, each read from its flushed temporary; stopped before the keep (row 6's faults); keys a subset of `restoreRecord.fields` and `version` the example's; the example reads back with its every value; only the required keys (the absent keys read from `absentKeys`) read with nulls, an unknown key ignored; the archive flushed before the swapping record; each record flushed as the temporary then renamed over; a second restore while the first holds the course refused, writing nothing; the hold let go after success, left as it was, stopped part way and refused.
- `UndoWriterScanTests`: `RestoreSwap.cs` 12 to 14 (the staging folder made under the hold; the record removed with it); `RestoreRecord.cs` 2 (the temporary written; opened to be flushed).

## Red lines (tests first)

- Tests-first commit **1527ef745** (compiles; the hold, the record's writer, reader and flush, `ThisComputer.Id` and the sentence are stubs that throw), VM A. `RestoreRecordTests`: 11 failed of 11 (every test). `RestoreWholeCourseContractTests` (on 93f9136da, the same tests but for a helper thread in `RestoreRecordTests` that let a stub's exception crash the test host; amended to 1527ef745 before any push): 2 failed of 45: `EveryFaultCase` row 18 (`another restore of the course on this computer holds it`), `AnotherRestoreUnderWayIsTheContracts`.

## Runs (VM A, once each)

App build (x64 Debug): succeeded. On 591716ab6: `RestoreWholeCourseContractTests` 45/45, `RestoreRecordTests` 11/11, `CourseBackupTests` 15/15, `FolderRenameClaimTests` 13/13, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78: 175 of 175.

## Must-fail lines

`vm-tools/guest/873-3-mustfail.json`, six rows as the brief lists them; row 4's test is `RestoreRecordTests.EachRecordIsFlushedAsTheTemporaryThenRenamedOver`. Every `old` ASCII and checked to occur once at the head. Outcomes: for the clerk's proof.

## Parked questions

- A same-thread second restore is not refused (a mutex is re-entrant on its owner thread). Reached only if the app ever ran a restore from inside another restore's step on the same thread; no door does.

## Self-check

1. One invariant; nothing out of scope touched (no settle, no third refusal, no 3b keys, no `writtenAfter`, no `journalStep`, no trail lines, no Undo lock).
2. One function each: `RestoreSwap.HoldTheCourse`, `RestoreSwap.LetGo`, `RestoreRecord.Write`, `RestoreRecord.Read`, `ThisComputer.Id`; the durable rename is `UndoSwap.Rename`; one flush, `RestoreRecord.Flush`.
3. The record's shape read from `restoreRecord` (fields, example, absentKeys) in the tests, never retyped; the mac's `example` reads back.
4. The hold is taken before anything is written and let go on every ending (`TheHoldIsLetGoHoweverTheRestoreEnds`: success, left as it was, stopped part way, refused).
5. The tests-first commit 1527ef745 compiles; its red tests named above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head.
7. No run left going; VM A's lock was mine and is released; the VM is parked.
