# 873-2: a lock at the top of a course changes nothing and is named; a lock deeper inside is no obstacle (#873, the mac's #909), 2026-12-07

Branch `issue/873-2-locks-at-the-top` from 1b's head df39ee66f. Brief `vm-tools/briefs/2026-12-07-873-2-a-lock-at-the-top-changes-nothing.md`.

## For PROGRESS

- Built, `Plantoir.Core/Models/RestoreSwap.cs`: `WhatRefused(stopped, course, courses)` decides once, after a way back that put every file back, what refused the failed move (the mac's `lockedItemName` with `folderRefusesChanges`): the course folder (it denies this account adding an entry), the top-level item's lock (it denies this account its own Delete, which a rename needs), or a program holding it open (a sharing or lock violation, 32 or 33, or an access denied that no deny entry explains). Only a move OUT names an item. `Failure.LeftAsItWas` carries it (`RefusedItem`, `CourseFolderRefuses`, `InUse`). `ClearWhatStopsTheRemoval(root)` clears the read-only attribute and this account's explicit deny entries that refuse a delete (Delete; DeleteSubdirectoriesAndFiles) on every item before `as-it-was\` (and `backup\`) is removed, links and junctions neither followed nor changed (`FileAttributes.ReparsePoint`, `ReferenceLock.Unfiltered`); `RemoveStaging` calls it before `DeleteTree`.
- `RestoreWholeCourseWording.cs`: `LeftAsItWasLocked`, `LeftAsItWasFolderLocked`, `LeftAsItWasInUse`, `UnlockIt` (`placeholders.unlockInTheFileManager.windows`); `Problem` says folder, then item, then in use (the mac's `problem` order, in use last): `leftAsItWasFolderLocked` + space + `unlockIt`, `leftAsItWasLocked` + space + `unlockIt`, or `leftAsItWasInUse`. Nothing new on screen: the alert at `SidebarPane.xaml.cs` 2072 already says the message.

## For documentation 12

- A whole-course restore refused at the top by a deny entry on the course folder or a top-level item, or by a program holding a top-level item open, leaves the course as it was and names the folder or the item (locked: with the File Explorer words; in use: close it there).
- A deny entry or the read-only attribute deeper inside is no obstacle: the old copy is cleared of this account's delete-refusing deny entries and the read-only attribute, then removed.

## What was measured (VM A, `Windows 11`, drive C: NTFS, unelevated user session, scratch folders under %TEMP%; 2026-12-07)

- Read-only attribute alone on a top-level FILE: `File.Move` succeeds; on a FOLDER (`attrib +r`): `Directory.Move` succeeds. It is no obstacle, so it is not a lock on Windows (own fact `TheReadOnlyAttributeAloneAtTheTopIsNoObstacle`).
- `lockedAtTop` (file) laid as a deny of `Delete` on the file plus a deny of `DeleteSubdirectoriesAndFiles` (ContainerInherit, so not `ReferenceLock`'s shape) on the course folder: the file's rename gives `UnauthorizedAccessException` HRESULT 0x80070005 (5); its siblings, file and folder, move out and back.
- `readOnlyAtTop` (folder) laid the same on the folder: `Directory.Move` gives `IOException` HRESULT 0x80070005 (5); siblings move.
- `readOnlyCourseFolder` laid as a deny of `WriteData, AppendData, DeleteSubdirectoriesAndFiles` (ContainerInherit) on the course folder plus a deny of `Delete` inherited to its children only (InheritOnly): a file out gives 5 (`UnauthorizedAccessException`), a folder out 5 (`IOException`), adding a file 5.
- `lockedInside` laid as a deny of `Delete` on the deep file and `DeleteSubdirectoriesAndFiles` (ContainerInherit) on its folder: the top-level folder moves; deleting the deep file afterwards gives 5; after clearing those two entries it deletes.
- A top-level file opened with `FileShare.None`: `File.Move` gives `IOException` 0x80070020 (32, sharing violation). A top-level folder with a file inside open (`FileShare.None`, and again with `ReadWrite, Delete` sharing): `Directory.Move` gives `IOException` 0x80070005 (5), as the 2026-11-14 measurement said.
- Why each laying is this shape: the contract's Mac words are `chmod 0555` and Finder's Locked; Windows' lock is a deny entry (ReferenceLock's comment, design A5). A file's own Delete deny alone is overridden by the parent's FILE_DELETE_CHILD, so the course folder also denies `DeleteSubdirectoriesAndFiles`; that alone does not stop siblings, which keep their own Delete. Every folder entry inherits to subfolders so that `ReferenceLock.Unlock` (run before the first move, matching `InheritanceFlags.None` only) does not take it off.
- Does `unlockInTheFileManager.windows` undo each laying? No, for none of them: unticking Read-only does nothing (the attribute never stopped a rename), and an added Allow `Modify` for the user (what "give yourself Modify on the Security tab" adds) left the rename refused with 5 for `lockedAtTop` and for `readOnlyCourseFolder`, because a deny entry wins over an allow. What undoes it in File Explorer is removing the deny entry (Security, Advanced). Parked below; the words are not changed.

## Tests

- `RestoreWholeCourseContractTests`: the replay lays `readOnlyCourseFolder`, `lockedAtTop`, `readOnlyAtTop`, `lockedInside` as above, checks `lockedName` and `says` `leftAsItWasLocked` (equal to the filled template for ICS3U and `lockedName`, a space, `unlockIt`) and `leftAsItWasFolderLocked` (same shape); every deny entry the test lays is removed in a `finally` and again in `Dispose` (every explicit deny for this account under the test's root). `EachSentenceOfALockIsTheContracts` (four keys). Own facts: `ATopLevelFileHeldOpenIsNamedAsInUse`, `ATopLevelFolderWithAFileHeldOpenInsideIsNamedAsInUse`, `TheReadOnlyAttributeAloneAtTheTopIsNoObstacle`.
- Ledger: rows 9 to 12 and the four wording keys out; `Reason873Locks` removed (no row used it). `UndoWriterScanTests`: `RestoreSwap.cs` 10 to 12 (the two `SetAccessControl` of the clearing).

## Red lines (tests first)

- Tests-first commit **893c5adea** (compiles; the four wording functions are stubs), VM A, `RestoreWholeCourseContractTests`: 10 failed of 44: `EveryFaultCase` rows 9, 10, 11, 12; `EachSentenceOfALockIsTheContracts` x4; `ATopLevelFileHeldOpenIsNamedAsInUse`; `ATopLevelFolderWithAFileHeldOpenInsideIsNamedAsInUse`. `TheReadOnlyAttributeAloneAtTheTopIsNoObstacle` passed there: it pins the measured fact, which `DeleteTree` already met.

## Runs (VM A, ea5810f1c, once each)

App build (x64 Debug): succeeded. `RestoreWholeCourseContractTests` 44/44, `ReferenceLockTests` 11/11, `CourseBackupTests` 15/15, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5 (first run on 28b7cee7e failed on the count, fixed in ea5810f1c and run again), `UndoOpKindsContractTests` 78/78: 161 of 161. Also `ModelTests.RestoreSurvivesReadonlyFilesAndUntraversableLinks` 1/1.

## Must-fail lines

`vm-tools/guest/873-2-mustfail.json`, five rows as the brief lists them; every `old` ASCII and checked to occur once at the head. Outcomes: for the clerk's proof.

## Parked questions

- `unlockInTheFileManager.windows` does not undo a Windows lock as measured: untick Read-only has no effect on a rename, and Allow Modify loses to a deny entry; File Explorer's way is Security, Advanced, remove the Deny entry. A teacher reaches it by denying themselves Delete on a course item in File Explorer's Security tab, then restoring. Words not changed.
- A move IN refused with access denied (the backup's item, not the course folder) is said as plain `leftAsItWas` with the reason, naming nothing: should it name anything? Reached only by a deny entry inside `courses\.internal\restoring\`.

## Self-check

1. One invariant; nothing out of scope touched (no record, hold, refusals before the swap, trail, clearing locks at the top before the swap).
2. One function decides what refused (`RestoreSwap.WhatRefused`); one clears what would stop the removal (`RestoreSwap.ClearWhatStopsTheRemoval`); neither follows a link.
3. Every sentence compared with the contract by key (`unlockIt` with `placeholders.unlockInTheFileManager.windows`); rows 9 to 12 and the four keys out of the ledger; the constant no row used is gone.
4. Every deny entry a test lays is removed in teardown, pass or fail (`finally` and `Dispose`); none has `ReferenceLock`'s shape (every folder entry inherits; file entries deny `Delete` alone, not `FileMask`).
5. The tests-first commit 893c5adea compiles; its red tests named above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head.
7. No run left going; VM A's lock was mine and is released; the VM is parked. The NTFS disk checked once (`Get-Volume C`: NTFS).
