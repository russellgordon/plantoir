# #1063 and #1145: what Plantoir keeps and deletes (the Windows half)

Written on 2026-12-23, not built and not run. Branch `issue/1063-1145-backups-win`, on `origin/issue/1145-keep-five-holds` 0f94f5a68. Rulings 180 to 182, 192, 194, 200; words from the contract.

## What Windows did before

Keep-five asked the Undo list only, and its sweep was skipped when the list did not read. `HeldBackups` knew open assistant windows and other sessions' records, for Delete Backup alone. No limit, no Backups pane. Nothing read `pruneHolds`, `spaceLimit` or `howLongItStays`.

## What is built

- `BackupHolds`: the one question and the one lock (`Gate`). Every hold in the app is taken inside it: a conversation's, a course being copied or put back, a Restore question, a restore, a backup waiting for its pass.
- `CourseArchiver.PruneBackups` and `PruneEveryCourse`: listed, asked and deleted inside the lock. The sweep always follows.
- `BackupSpaceKeeper`: one pass at a time for each folder; the pruning at an opening waits its turn too.
- `BackupItem.PaneRowsFor`, All Backups' Kept column, `BackupsSettingsPane`, `BackupSpaceNews` (windows read again; the one alert).

## Where Windows differs from the Mac

- `plantoir-mcp` saves the copies of the app's OWN assistant and menus, and removes none. `McpClient.CallTool` starts their passes when the call ends (`CopiesSavedByAServer`).
- That server's `assist` lease is another program's, so the assistant's copies made since a Plantoir assistant window opened stay until it closes. This also covers the moment between a copy being saved and its being recorded.
- Another program's `copy` lease holds the course, as its `build` lease does: Windows has a kind of its own for a copy.
- Settings that do not read remove nothing (`StoredBackupSpace`): `AppSettings.Load` would answer 1 GB for a teacher's No Limit.
- A backup too large for the Recycle Bin, with the others of its pass, is not handed to the shell. One kept online only stays, because Delete Backup asks about those.

These are the contract's too (`spaceLimit.onWindows`).

## After the review (fix round 1)

- The one alert waits in its window while another dialog is up (`ShowTheBackupSpaceAlert`), lets what follows that dialog go first, and looks again at whether it was answered and whether the window still shows the folder. Back Up Now's dialogs wait too.
- `CopiesSavedByAServer` goes by the moment the call began: the copies stamped since are held until the call ends (`BackupHolds.HoldWhatACallSaves`), and the backups are listed once, after it.
- Left as they are, the same on the Mac: a window can pause while a removal holds `Gate` (taking a hold has to wait for it), and a line on the Undo list this version cannot read stops the removals even after the list is cleared. Both keep more, never less.

## When other branches merge

- #823 (a zip opened for reference) takes `BackupHolds.Hold` round its reading of the zip: `ReferenceZipSource.OpenHeld`, the only door the app can open one by (`KeepFiveHoldsTests.ABackupOpenedForReferenceIsHeldWhileItIsRead`).
- #1002 f draws rows with a colon after each label: `MainWindow.FactRows` should then use that code.

## To prove

Classes: `KeepFiveHoldsTests`, `BackupSpaceLimitTests`, `BackupsShownTests` (new); `BackupsContractTests`, `ContractTests`, `ModelTests`, `UndoHeldByZipTests`, `UndoBackUpNowIsNotAStepTests`, `UndoSettingsStepTests`, `UndoWriterScanTests`, `SharedMediaSweepDoorTests`, `SmallBackupListingTests`, `BackupOccasionTests`, `NoBackupShowsASizeTests`, `RestoreWholeCourseContractTests`, `DefaultButtonScanTests`, `DialogTitleScanTests`, `BackgroundFinishFolderTests`, `BackUpNowHeldFileTests`, `BackUpNowCouldNotBeSavedTests`, `MenuSectionRestoreClickTests`, `QuestionDialogScanTests`, `ConfirmationFolderGuardTests`, `SubjectMenusContractTests`; UI: `AllBackupsUiTests`, `SettingsUiTests`. Rows: `vm-tools/guest/1063-1145-win-mustfail.json`. No picture of the pane, All Backups, Settings or the alert has been looked at.
