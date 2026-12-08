# 873-9d2: one lease file per folder, course and kind for this process, written by the first holder and removed by the last (the mac's `WorkLeaseRegistry`; 6a's parked line 3), 2026-12-07

Branch `issue/873-9d2-one-lease-file-held-while-any-holder-holds`, stacked on `origin/issue/873-9d1-the-archive-is-made-in-the-background` at ec41c8ebc. Tests first: 3625d7a69 (built and run red in VM A before it was pushed). Product: 4375b3a0e, then the head named in the hand-back (LOW 1's UI test and these notes). No `contracts/` change, no mac change.

## Built

- `WorkLease.HoldersOfEachFile` (a count per lease path, case-insensitive) under `HoldersLock`. `Take` adds one; it writes the file only when the count goes from 0 to 1, so the body (and line 3, its moment) stays as the first holder wrote it. `Held.Dispose`, under the same lock, takes one away and deletes the file only when the count returns to 0; `_done` is read and set under the lock, so a second dispose of one holder changes nothing. Each `Held` keeps its own `Claim` (its own moment) for this process's own asks.
- No caller changed, no new kind, no section line (the mac's sixth line stays the mac's).
- Rides with (review 3c): LOW 2, `CourseRestorer.RestoreWholeCourse` decides the archive by `WhatHappensToTheCourseNow(...) == ArchivedFirst` alone (the `current is not null &&` before it removed; `current!` inside, which that answer guarantees). No behaviour change. LOW 1, `RestoreSectionDialogUiTests.KeyboardFocusComesBackToRestoreWhenRestoreSectionIsRefusedAfterItsQuestion`: Restore… focused, Space, an `assist` lease of the test's own live process written while the question is up (no window's server, so `ClaudeIsRevisingTheCourseRestore`), Enter, the refusal shown, Escape, focus back on Restore…, nothing archived; the lease removed in `finally`.
- The restore test sits in `WholeCourseRestoreInTheBackgroundTests` (where 9d1's held archive, `HoldTheArchive`, lives), not `RestoreWholeCourseContractTests` as the brief named.

## Mac lines copied

- `mac-app/QuartzTeachers/Models/WorkLeaseRegistry.swift` 21 to 22: "One file per folder, course and kind: two sections of one course previewing keep ONE `preview` lease, ending one keeps it, ending both" removes it → the count per path.
- Same file, 26: "Adding a section keeps the moments already there (and line 3 ...)" → `Take` writes only at 0 to 1.
- `reconcile` 162 to 200, `CourseActivity.swift` `beginRestore` 194 and `endRestore` 212 → the restore's `using` lease and a Preview's `Take` share one counted file.

## Red lines (tests first, 3625d7a69, VM A)

- `WorkLeaseContractTests` 3 of 9: `TwoHoldersInThisProcessShareOneFileThatStaysWithItsFirstBodyUntilTheLastLetsGo`, `AnotherProgramsBuildTakenBetweenTheTwoTakesIsDeclinedByTheFirstClaimsMoment`, `AHolderDisposedTwiceDoesNotRemoveTheFileAnotherHolderHolds`.
- `WholeCourseRestoreInTheBackgroundTests` 1 of 9: `ABuildLeaseTakenAndLetGoDuringTheArchiveLeavesTheRestoresLeaseUntilTheRestoreEnds`.

## Runs

VM A, once each (after `refetch-runtime.ps1`), at 4375b3a0e: WholeCourseRestoreInTheBackgroundTests 9/9, RestoreWholeCourseContractTests 126/126, FolderRenameRefusalTests 25/25, PublishAndLauncherContractTests 15/16 (the known #1034 `EveryQuestionTheMacDeployLauncherAsksIsGuardedAtTheTopLevel` only), NamedGapLedgerTests 8/8, UndoWriterScanTests 5/5, UndoOpKindsContractTests 78/78. At 4b8cb7be5: WorkLeaseContractTests 9/9 (its first send printed a Parallels line; `ready`, then sent once more), UI RestoreSectionDialogUiTests 3/3 (LOW 1's test green: 9b's fix holds).

## Must-fail lines

`vm-tools/guest/873-9d2-mustfail.json`, three rows, ASCII, each `old` once at the head. Not run by the writer.

1. Dispose deletes whatever the count (`if (holders > 0)` to `< 0`): `TwoHoldersInThisProcessShareOneFileThatStaysWithItsFirstBodyUntilTheLastLetsGo` (and the restore test).
2. `Take` rewrites at any count (`if (holders == 0)` to `>= 0`): `AnotherProgramsBuildTakenBetweenTheTwoTakesIsDeclinedByTheFirstClaimsMoment` (line 3 is the second take's moment; the first-body assertion of row 1's test too).
3. A second dispose decrements again (`if (_done) return;` to `if (_done && false) return;`): `AHolderDisposedTwiceDoesNotRemoveTheFileAnotherHolderHolds`.

## For documentation 12

A work lease's file is shared by every holder of the same course and kind in one Plantoir: the first writes it, the last removes it, and its moment stays the first one's.
So a Preview pressed while a whole-course restore makes its archive no longer removes the restore's build lease when it ends, and another program's build stays declined until the restore ends.

## Self-check

1. One invariant; no caller changed (LOW 2 is a tidy of one condition, no behaviour change).
2. The count under one lock (`HoldersLock`), for take, dispose and the done flag; first body kept.
3. Tests-first commit compiled in VM A; red tests named above; every must-fail `old` ASCII and once at the head.
4. Only VM A's lock, which names this piece, taken and given back; the VM parked; no run left going.
