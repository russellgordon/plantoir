# #899 int26 sweep fix (Mac): a whole-course Restore from Backup refused for another change says so

Writer started 01:20 on 2026-12-16; hard stop 02:40. Base `origin/day16/integration-26` (4d79a6c20). Sweep: `vm-tools/briefs/2026-12-16-sweep-int26.md`.

## MEDIUM 1

- `UndoRestoreBackupStep.begin` (whole course, in place and arriving): live, what `JournaledWrite.beginOps` throws is mapped by `UndoRestoreSectionStep.refusal(for:)`, as the section's step maps it: a held lock is `theListIsBusy`, a step of the course left part way `anotherChangeIsUnderWay`, anything else `couldNotRecordTheStep` with the `nothingWasChanged` trail line. The step's own planning (and a shelf that cannot be written, after the begin) keeps its own words.
- `WholeCourseRestore.restore`, last `catch`: a refusal for another change writes `restoreCourseTrailLine(course:listIsBusy:)` and throws `Problem.refusedForAnotherChange(restoreCourse(course:listIsBusy:))`, `listIsBusy` from the error. Every other error keeps its line.
- Tests first (`RefusedForAnotherChangeTests`, through `WorkspaceModel.restoreBackup`): in place and arriving with the list's lock really held; in place with a list that cannot be written.

## Every other caller that begins a step (git grep of `beginOps(`, `withLock(`)

- `UndoRestoreBackupStep.begin`: said the raw `UndoJournalError` ("…UndoJournalError error 0."). Fixed here.
- `UndoRestoreSectionStep.begin` (Restore Section from a backup): already mapped (`refusal(for:)`); says u7-22's sentence.
- `JournaledWrite.perform` / `performOps` (the files and ops doors, `JournaledStep.make`: Add Section, the unit word, Rename Course, the removals, New Course, Deploy Later, the timetable, Copy a Page, Restore from Archived): return outcomes, never a raw error; u7-22's sentences.
- `UndoTrashOp.perform` (Delete Backup, Delete Archive): a held lock is `.couldNotRecordTheStep`, never raw; Delete Backup and Delete Archive say Round 11's "for a moment" sentence for it and for a busy list alike.
- `UndoRestoreSetAside.swapHoldingTheList`: a held lock before the swap is `TheListIsBusy` (mapped); any other error is a trail line only.
- `UndoStoppedStep.judgeAtOnce`, `putBackAtOnce`, `UndoRecovery` (174), the steps' `finish`: verdicts or trail lines, no begin, nothing raw shown.
- Not fixed, no ruled words: none found that shows a raw list error.

## LOWs

2 to 6 in one commit (contract explanations only; `NamedGapLedger.cs` holds `restoreCourseUnderWayMenuReason` under `Reason899U7_23` for Win-37; comments and notes). LOW 1: 899-u7-5a rows 1 and 8, 899-u5b row 17, 899-u4d-1 row 3, 1067-M4 rows 1 to 3, 899-u7-4 rows 17 and 18 re-aimed, none retired; each `find` once (script). (899-u7-5a row 1 and 1067-M4 row 3 were stale before this window too.)

## Must-fail rows

`windows-app/notes/899-u7-sweep26-mustfail.json`, 3 rows, each `find` once (script), written, not run.

## Proof

Tests first, seen red in a real build (01:30): in place and arriving read "The operation couldn’t be completed. (QuartzTeachers.UndoJournalError error 5.)" and the trail "it could not finish"; the unwritable list read Cocoa's file sentence with no "nothing was changed" line. After the fix (01:33 to 01:36): 12 classes, 223 tests, 3 failures, all `UndoSectionContentsTests.testTheSectionOpReadsAndWritesBackByteForByte` (an unsorted `JSONEncoder` compared byte for byte: same length, keys in another order; no code of this piece). Run again alone: 2 of 2 classes, 23 tests, 0 failures. Gates owed: both (`contracts/` changed).

## Set aside

- `journal.computerID()` throwing after the begin is written (both restore steps): the restore does not go ahead and the teacher reads the raw error. The list read its own computer id a moment earlier; a teacher reaches it only if that file vanishes between the two reads.
