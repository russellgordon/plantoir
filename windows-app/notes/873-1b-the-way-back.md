# 873-1b: the way back of a whole-course restore never loses an original (#873, the mac's #909), 2026-12-07

Branch `issue/873-1b-the-way-back` from 1a's head efe35475e. Brief `vm-tools/briefs/2026-12-07-873-1b-the-way-back-never-loses-an-original.md`.

## For PROGRESS

- Built, `Plantoir.Core/Models/RestoreSwap.cs`: `WayBack` is the mac's 959 branch for branch and returns `WayBackResult(EveryFileIsBack, Newcomers)`: an `out` move whose course end is taken moves the newcomer into `<id>\made while the restore was unfinished\` at its path inside the course, then puts the original back; a failed move back sets every-file-is-back false and goes on, except the two settings stops (the course's own settings not put back over a mix; the backup's settings that will not move out stop the way back). `WayBackDidNotFinishIsNotBuiltYet` is gone.
- `SwapWithItsWayBack`: all back: `KeepNewcomers` (to `_backups\<CODE>\<CODE> made while a restore was unfinished <stamp>`), `Failure.LeftAsItWas(reason, newcomersKeptAt)`; not all back: `KeepTheSetAside` (the set-aside copy to `<CODE> before a restore <stamp>`, newcomers to their own folder, staging removed; when a keep's move fails the staging folder stays and its path is said), `Failure.StoppedPartWay(keptAt, holdsSomethingToOpen)`.
- One function moves into the backups folder: `MoveToTheBackupsFolder` (with `UnusedPlaceInTheBackupsFolder`: `<name> <ArchiveStamp>`, then ` (2)` and on, a rename on the courses' volume, null when it cannot). One says whether a folder holds a file: `HoldsAnyFile` (any depth, hidden and dot-named included). Names: `StoppedRestoreName`, `NewcomersKeptName`.
- `RestoreWholeCourseWording.cs`: `NewcomersKept`, `StoppedPartWay`, `StoppedPartWayNothingToOpen`, `NotInTheSidebar`, `RestoreAgainToPutItRight`; `Problem(failure, code, settingsAreBack, archived)` joins as `wording.joins` says (the mac's `CourseRestorer.Problem` 87 to 114).
- Door: `RestoreWholeCourseFrom(..., archived)` reads `settingsAreBack` from the course after the way back; `RestoreWholeCourse` passes `archived: archivedFirst is not null` (it now calls `RestoreWholeCourseFrom` directly, RestoreBackup's one call). The alert (`SidebarPane.xaml.cs` 2072) already says a `RestoreException`'s message: no change there.
- The one-section `KeepTheSetAsideFiles` is unchanged; 3c may move it onto `MoveToTheBackupsFolder`.

## For documentation 12

- A whole-course restore whose way back does not finish keeps every original in `courses\_backups\<CODE>\<CODE> before a restore <stamp>` (newcomers in `... made while a restore was unfinished <stamp>`), leaves a mix without its settings, and says `stoppedPartWay` with the path.

## Tests

- `RestoreWholeCourseContractTests`: the replay lays `failBack` (the j-th move back throws; the newcomer's move counts, as the mac's hooks count it) and `intruder` (written into the course just before the first move in); checks `settingsInTheCourse`, `course: mix` (not as it was, not the backup's, every original in the course or in a kept folder at its path inside the course), and `says` `stoppedPartWay+notInTheSidebar` and `leftAsItWas+newcomersKept` (prefix up to the stamp). `EachSentenceOfTheWayBackIsTheContracts` (five keys), `TheKeptFoldersAreNamedAsTheContractNamesThem`. Own facts: `TheBackupsSettingsThatWillNotLeaveStopTheWayBack` (the forward hook makes the last move in, then throws; the first move back fails: the course stays the backup's whole), `AKeptFolderHoldingOnlyHiddenFilesIsNamed`, `ANameAlreadyTakenInTheBackupsFolderGetsANumber`, `AStoppedRestoreOfAnArchivedCourseSaysWhereItIs`.
- Row 13 on Windows: the intruder makes `.obsidian\workspace.json` in the course after `.obsidian` moved aside, so the first move in (`Directory.Move` onto an existing folder) throws an `IOException`; that is the forward failure, and the way back meets the taken course end, keeps the newcomer and puts the original back.
- Ledger: rows 6, 7, 8, 13 and the five wording keys out; `Reason873WayBack` removed (no row used it); `Reason873` no longer says the restore keeps no files aside. `UndoWriterScanTests`: `RestoreSwap.cs` 8 to 10 (the newcomer's folder and the shelf).

## Red lines (tests first)

- Tests-first commit **e698b80fe** (compiles; stubs throw), VM A, `RestoreWholeCourseContractTests`: 14 failed of 37: `EveryFaultCase` rows 6, 7, 8, 13; `EachSentenceOfTheWayBackIsTheContracts` x5; `TheKeptFoldersAreNamedAsTheContractNamesThem`; `TheBackupsSettingsThatWillNotLeaveStopTheWayBack`; `AKeptFolderHoldingOnlyHiddenFilesIsNamed`; `ANameAlreadyTakenInTheBackupsFolderGetsANumber`; `AStoppedRestoreOfAnArchivedCourseSaysWhereItIs`.

## Runs (VM A, 77735d6d3, once each)

App build (x64 Debug): succeeded, 0 errors. `RestoreWholeCourseContractTests` 37/37, `CourseBackupTests` 15/15, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78: 143 of 143.

## Must-fail lines

`vm-tools/guest/873-1b-mustfail.json`, six rows as the brief lists them (row 2 is proven by the own fact `TheBackupsSettingsThatWillNotLeaveStopTheWayBack`); every `old` ASCII and checked to occur once at the head. Outcomes: for the clerk's proof.

## Parked questions

- None.

## Self-check

1. One invariant; nothing out of scope touched (no record, locks, settle, trail, written-into-the-backup's-items keep, one-section keep).
2. One function moves into the backups folder (`MoveToTheBackupsFolder`); one says whether a folder holds a file (`HoldsAnyFile`); one makes the sentence (`RestoreWholeCourseWording.Problem`).
3. Every expectation and sentence read from the contract by name or key; rows and keys out of the ledger; `Reason873` rewritten so it stays true.
4. The tests-first commit e698b80fe compiles; its red tests named above.
5. Every must-fail `old` is ASCII and occurs exactly once at the head.
6. No run left going; VM A's lock was mine and is released; the VM is parked.
