# #899 W-U4c-4: a locked tree is taken out whole (Windows)

Branch `issue/899-wu4c-4-a-locked-tree-is-taken-out-whole`, base `origin/dev` ccb71d831. Tests-first commit 6545d4d7c. Brief: `vm-tools/briefs/2026-12-13-win-2-a-locked-tree-is-taken-out-whole.md`. The Mac's twin: `windows-app/notes/899-u4c-4-a-locked-tree-is-taken-out-whole.md`.

## For PROGRESS

Windows: when the Undo door deletes a folder it took out (a reference course's, whose pages carry `ReferenceLock`'s deny entries), the lock is lifted inside that folder only once it has its `-gone` name, then the folder is deleted whole; the same where an earlier `-gone` leftover is deleted first and where recovery finishes a cut-short delete. A folder at its place or under its `-orig` name never loses its lock. Switch off; nothing a teacher sees changes; no word changes.

## For documentation 12

- **What blocks the delete on Windows.** Not the read-only attribute: `ReferenceLock` (`Plantoir.Core/Models/ReferenceLock.cs`) puts an explicit DENY entry on each page (`FileMask`, `Delete` included) and a `DeleteSubdirectoriesAndFiles` deny on each folder holding one. `UndoLinks.RemoveFolder` already deletes by handle with read-only ignored, so only the deny entries stop it.
- **The one function.** `UndoSwap.LiftTheLockInside(gone)` calls `ReferenceLock.Unlock` on the folder, and does nothing unless the folder's name ends `-gone` (a second guard against a lift on a teacher's folder). `Unlock`, not `Clear`: the read-only attribute does not block the delete, and a file inside may be a hard link to a page elsewhere, whose attribute `Clear` would change.
- **Where, exactly three sites** (all in `UndoSwap.cs`): `RemoveAFolderTakenOut`, before deleting an earlier `-gone` leftover; `RemoveAFolderTakenOut`, after the rename to `-gone` AND after the `whileDeletingAFolder` stop, so a cut-short delete leaves the lock on and recovery must lift it; `TidyLeftovers`, for a staged folder whose name ends `-gone` (a `-new` folder never held a lock). Three lifts, each on a `-gone` folder only.
- **A lock that will not lift:** the delete fails and the `-gone` folder stays for a later tidy; no sentence, no retry loop.
- **Redo** of a reference course's `createTree` builds it unlocked (test 5); `ReferenceCourseUpkeep` locks it at its next pass (the Mac's question for U7 stands).

No contract key added or changed; no ledger row moves.

## Runs

VM B, `vm-tools/guest/899-wu4c-4-classes.ps1` (own classes plus every source-scan class, one `dotnet test` filter: 92 classes).

- Tests first (6545d4d7c), `UndoLockedTreeTests`: 4 of 5 RED, the guard (`ARefusedStepLeavesEveryLockAsItWas`) green as briefed: `RecoveryFinishesTheDeleteOfALockedTree` line 205 (TidyLeftovers false), `UndoTakesOutALockedTreeWhole` line 149, `AnEarlierLockedLeftoverIsDeletedFirst` line 228 and `RedoMakesTheFolderAgainUnlocked` line 247 (a staged `-gone` folder left).
- 44cb6905b: 1,252 of 1,252 passed, once (7 min 28 s). `UndoWriterScanTests` unchanged: `ReferenceLock.Unlock` is not a writing call by its rules.

## Must-fail

`vm-tools/guest/899-wu4c-4-mustfail.json`, 3 rows, every `old` found exactly once at the head (checked by script). Written, not run (the clerk runs them):

1. the lift at the delete after the rename to `-gone` removed → `UndoTakesOutALockedTreeWhole`;
2. the lift moved onto the `-orig` folder right after the rename aside (`ReferenceLock.Unlock(candidate)`, the guard in `LiftTheLockInside` bypassed as a careless move would) → `ARefusedStepLeavesEveryLockAsItWas`;
3. the lift in recovery's tidy removed → `RecoveryFinishesTheDeleteOfALockedTree`.

No kill-and-recover harness row is owed: test 3 stops at the `whileDeletingAFolder` seam, which is where a killed process would stop.

## Set aside

- A file a teacher locked by hand with a deny entry of another shape: `Unlock` removes only our shape, so the delete fails and the `-gone` folder stays for a later tidy.
- A synced folder re-setting the entry during upload: the same.
- A hard link inside the taken-out folder to a page elsewhere: `Unlock` removes our deny entry, which the link shares with that page (an ACL belongs to the file, not the name); reached only by hand-made hard links in a reference course.
- A link inside (#1055: no code).

## Self-check

One invariant; tests-first commit compiles and was seen red; own classes plus source-scan only; rows written, counted, not run; no `Task.Delay` or timed waits; no new sentence on a failure path; `dev` merged in; switch off, nothing a teacher sees changes; no link code (#1055); three lifts added, each on a `-gone` folder only; Set aside filled.
