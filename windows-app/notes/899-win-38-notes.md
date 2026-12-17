# Win-38 (#899): every finish of background work asks which folder the window shows

Started 20:23, hard stop 21:48. VM A only (lock win-38).

- Item 1 premise: holds. File > Open Working Folder and Open Recent are always enabled (`SubjectMenuRules` 188-190), so the folder can be switched while Back Up Now or a restore zips.
- Item 0: both deletes reload when something failed too; a file already gone from disk leaves the list with nothing said (Round 27 item 6: `BackupDeleter.Outcome.AlreadyGone`, `ArchiveDeleter.Outcome.WasAlreadyGone`). Sweep LOWs 1 to 4 done.
- Item 2: Back Up Now, Restore Section N and (same invariant) the whole-course restore guard their reload, selection and state.
- Item 3: `RefreshTheOtherWindowsOn` for both deletes, matched with `WorkingFolder.IsTheSame`.
- Item 5: measured in the test run on .NET 9 in VM A: `Win32Exception(2).Message` ends with a full stop (`TheNoSuchFileSentenceEndsWithAFullStop`). The held-open sentence comes the same way (`Win32Exception(32)`), not measured on its own. No change.
- Item 6: last three commits. Words in `contracts/course-management.json` `deleteBackup.oneDriveOnlineOnlyQuestion`; both gates owed.
- Classes run at e61817061: 97 of 97 (BackgroundFinishFolderTests, OneDriveOnlineOnlyBackupTests, ConfirmationFolderGuardTests, UndoDeleteBackupStepTests, UndoDeleteArchiveStepTests, BackupsContractTests, NamedGap*, *Ledger*, UndoTrashSeveralTests); app builds, 0 errors.
- Red: 85500c7ae is a real red; item 6's tests-first commit adda83a5d is red by a build failure (the tests name the new parameter).

## Parked
- Back Up Now finishing after the window moved to another folder: the "is backed up" message is now not shown (its sentence names this window's sidebar). Should it be shown anyway?
- OneDrive question: no title (the ruling gives one sentence); straight apostrophes as ruled, where the contract's other words use curly ones. Right?
- Delete Archive of an archive OneDrive keeps online only: ask the same question?
- Several backups, some kept online only: named with notAFileUndoCanBringBack and left. Right words?

## Set aside
- Folder switched while Back Up Now's held-file alert is up, then Try Again: the retry backs up with the new folder's state read afresh; reached only by Ctrl+O under a modal alert; the retry may act in the new folder.
