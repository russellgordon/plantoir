# #899 W9d (Win-10): Delete Backup asks nothing and sends each backup to the Recycle Bin as one Undo step

Writer, 2026-12-16. Started 01:51, **hard stop 03:41** (110 minutes, the prompt's). Base: `origin/issue/899-w9c-several-files-in-one-recycle-step` 928ded54e. Branch `issue/899-w9d-delete-backup-to-the-recycle-bin`.
Hard stop moved to **04:01** by the coordinator (Win-9's review riders added, 2026-12-16).

## Riders first (each its own commit, pushed before the rest)

- **Win-8's three lows** (fb4af1c3c, `2026-12-16-review-win-8.md`): LOW 1, the trash door's hold is released inside the list's lock (a `try { ... } catch { ReleaseIfHeld(); throw; }` around everything after the hold in the lambda; the outer catch no longer releases). LOW 2, one clock read: `madeAt` read once in `Begin` and in the trash lambda, passed to `HoldThePictures` (the hold's `writtenAt`) and `BeginLine` (the step's `madeAt`). LOW 3, `UndoCheck.StateOf` answers `Neither` for `storeHeld`, as the mac's.
- **Rider 2, the size policy errs on the side of asking** (tests first 38160cfcf, code c0c77f977): when `RecycleBinSize` is present under HKCU or HKLM, the limit is the SMALLER of `MaxCapacity` and that percentage of the drive's size (both present: the smallest of the three); a value that is not a whole number from 0 to 100, or a drive whose size cannot be read, is no Recycle Bin. The seam gains `IUndoRecycleBinSettings.CapacityOf` (the system's: `GetDiskFreeSpaceExW` on the file's folder). Tests in `UndoTrashOpTests`: `TheSizePolicyLimitsTheBinToTheSmallerOfItsShareAndTheDrivesOwnLimit` (6 rows, replacing Win-9's `TheSizePolicyLeavesTheDrivesOwnLimit`), `ASizePolicyOutsideZeroToAHundredMeansNoRecycleBin` (4), `ASizePolicyOnADriveOfUnknownSizeMeansNoRecycleBin`, `ABackupOverTheSizePolicysShareIsNeverHandedToTheCall`. Must-fail row W9d-R2. No measurement.

## Win-9 review riders (coordinator, 2026-12-16; `2026-12-16-review-win-9.md`)

- **(1) No file of one step pushes another out** (tests first cc9b388c2, code 6e9757524): the several-files door keeps a running total per volume (`IUndoRecycleBin.VolumeFor`, a default member answering null, so every file of an unknown drive counts against one total; the system's reads the file's volume as the size check does) of what this step sent; a file that would take it over that volume's limit is `NoRecycleBin`, never handed to the call, and the rest go on. Shadow's no-record path keeps the same total. Before the begin, every sent file is checked once more (`UndoCheck.TrashPairState`, as straight after its call); one not there is left out of the step: put back when it can be (`NotAFileUndoCanBringBack`, as the loop tells a file it cannot vouch for), else `NoLongerAtItsPlace` (true: it is neither at its place nor in the bin). Tests `UndoTrashSeveralTests` 13 and 14; must-fail rows W9d-V1, W9d-V1b.
- **(2) LOW 2, a missing BitBucket volume key on a fixed drive**: no documented call writes it. `SHQueryRecycleBin` is documented (learn.microsoft.com, shellapi.h) only as "Retrieves the size of the Recycle Bin and the number of items in it, for a specified drive"; nothing documents it, or any other shell call, as creating `BitBucket\Volume\{GUID}` without a delete. Win-9's measurement saw the shell write `MaxCapacity=19` back only during a recycle call. So the code keeps `NoRecycleBin` for a missing key (fixed and removable drives alike): the teacher is asked, never a delete for good unasked. No commit.
- **(3) LOW 1, tests for the shadow case** (4120c8da6, pins, green on Win-9's code by design): `InShadowAnUnwritableHoldSendsEachWithNoRecord`, `InShadowAnUnwritableBeginSendsEachWithNoRecord` (files sent, one went-ahead trail line, no new step). Must-fail row W9d-L1.

## Premise check (at Win-9's head 928ded54e)

True as written: `SidebarPane.xaml.cs` `DeleteBackupsLabel` with "…", `ConfirmDeleteBackups` (a confirmation, "deleted for good"), the row menu's "Delete Backup…", `ConfirmDeleteBackup` (its confirmation and "Deleting it removes {code} for good"); `MainWindow.Menus.cs` "Delete Backup…"; `MainWindow.xaml.cs` the pane's "Delete Backup…"; `SidebarPane.Menus.cs` the Delete key; `BackupDeleter.Delete` removing each zip with `File.Delete`. One premise the brief did not state: the app project (`Plantoir`, WinUI) is not built by the unit suite and sees none of Core's internals, so the door is reached through a public `BackupDeleter.Delete(asked, held, courses, workingFolder)` that makes the door from `UndoForThisProcess.Current` and the Recycle Bin from `UndoRecycleBinForThisProcess.Current` (the shell's, or a folder of the run's own under `--state-dir`, the mac's `UndoTrashLocation.forThisProcess` and `UndoFolderTrash`). This is the first Windows app action through the Undo door.

What the mac kept after the delete, kept here: the alert for backups an open assistant conversation holds and the one for a Claude or Codex session's (`DoorCourseHoldTests`' after-alert pins, `SessionKeptLines(nothingGoes: true)`, `KeptSentence` for one backup); the failure alert `BackupProblemTitle.DeletingBackups(n)`. What the mac removed, removed here: both confirmations, the "is deleted for good" and "The courses themselves stay put." lines, the only-remaining-copy warning ("Deleting it removes {code} for good"), and the window-held lines in the confirmation (they now show after the delete, in the words they had).

## HIG, read live 2026-12-16 (developer.apple.com, alerts.json and menus.json)

- Alerts: "Avoid displaying alerts for common, undoable actions, even when they’re destructive." Both confirmations go.
- Alerts: "Use the destructive style to identify a button that performs a destructive action people didn’t deliberately choose." and "For example, when people deliberately choose a destructive action — such as Empty Trash — the resulting alert doesn’t apply the destructive style to the Empty Trash button because the button performs the person’s original intent." The question's Delete is plain (`DialogButtons.AskWithNoDefault`: no default, never the accent; the focus on Cancel).
- Alerts: "If there’s a destructive action, include a Cancel button to give people a clear, safe way to avoid the action." Cancel is the dialog's Close button, which Esc presses.
- Menus: "Append an ellipsis to a menu item’s label when the action requires more information before it can complete." Delete Backup asks for none: the ellipsis goes from the Course menu, the backup row's menu, the pane's button, All Backups' button and its row menu ("Delete").

## The piece (tests first c43e34979, code 0a389bc16)

- `BackupDeleteWording` (Core, new): every word of `deleteBackup` held as the contract words it and turned into Windows' in ONE place, `ForWindows` (round 13: "the Finder" to "File Explorer", "Trash" to "Recycle Bin"). `UndoDeleteBackupStepTests.EveryWordOfDeleteBackupIsTheContractsWithRound13` enumerates `titles.*`, the question's string keys, `notMoved.*.*`, and `deleteArchive`'s word keys through `NamedGapLedger` (new area **`DeleteWordKeys`**, "course-management.json → deleteBackup and deleteArchive word keys"; `deleteArchive.title` held under `Reason899U5c` until W9e).
- `BackupDeleter.Delete`: kept backups as before; every other one through `PerformTrashingEach` as ONE step (`deleteBackup`, `backupCount`, `menu`, class A, `holds: course` for one course), the pictures of each small backup held (`ListOfBackupNamed(...).Checksums`). Reasons as the mac's `moveToTheTrash`: the three internal cases one sentence with `{action}` the command for how many were LEFT; `NotAFileUndoCanBringBack` and (several) `NoRecycleBin` the Recycle Bin sentence; `NoLongerAtItsPlace` the system's own sentence (`Win32Exception(2)`: "The system cannot find the file specified."); a failed call its own error. ONE backup with `NoRecycleBin`: `AskAboutDeletingForGood`, nothing done. `DeleteForGood` after Delete: `CourseRestorer.DeleteBackup`, no step, `DeletedForGood`. `InTheRecycleBinWithoutAStep`: one gone from its place counts as deleted, as the mac.
- Trail: "moved 1 backup of ICS3U to the Recycle Bin: …", "deleted 1 backup of ICS3U: …" after the question.
- `SidebarPane`: `DeleteBackup` and `DeleteBackups` ask nothing; `FinishBackupDeletion` (trail, selection, reload, other windows, failures, kept) shared.

## Tests that pinned the old behaviour and changed with it

`BackupsContractTests` (deletes through `TestBackupDeleter`, the door with a stand-in Recycle Bin; the trail lines; `BackupDeleterTests.OneFileThatWillNotDeleteIsReportedAndTheOthersStillGo` through a failing bin), `SharedMediaSweepDoorTests` (every delete through `TestBackupDeleter`; q is kept by the delete's step, as the mac's `unlessHeldByTheDeleteStep`; the lock test deletes a whole backup, which asks for no store lock; test 10 reads the real hold, no stand-in `KeepForUndo`), `MenuSectionRestoreClickTests` (the pane's button), `UndoWriterScanTests` (`BackupDeleter.cs` is `notAStep`, `UndoRecycleBinForThisProcess.cs` `door`), `AllBackupsUiTests` (no confirmation step; titles with no ellipsis). `DoorCourseHoldTests`, `NoBackupShowsASizeTests`, `FolderRenameButtonsTests`: unchanged.

UI class for the clerk (under `runs/SCREEN.lock`, in a VM): `AllBackupsUiTests`.

## Set aside

- Several backups on a drive with no Recycle Bin: each named with the Recycle Bin sentence, nothing deleted for good (the mac's set-aside).
- A mix of reasons in one delete: the failure alert for one backup shows its reason; for several, one line per backup (Windows' existing form), each with its own reason, the `{action}` counted over all left.
- An assistant starting to hold a backup while the no-Recycle-Bin question is open: Delete removes it for good anyway (checks nothing again, as the mac).
- A file the Recycle Bin pushes out of itself between the second check and the begin (milliseconds): recorded, Undo refused whole.

## Parked

- None new (Win-9's OneDrive online-only question stands, PARKED 11).

## Must-fail rows

`vm-tools/guest/899-w9d-mustfail.json`, 14 rows, each `old` found exactly once at the head (checked by script): W9d-1 (a confirmation back), -2 (`File.Delete` instead of the door), -3 (one step per backup), -4 (the question for a permission error), -4b (the size check left out: a backup over the limit is sent, no question), -4c (`FOF_WANTNUKEWARNING` in the call's flags), -5 (the hold left out), -6 (the ellipsis back), -7 and -7b ("Trash" or "the Finder" left in a Windows sentence), -R2 (rider 2), -V1 and -V1b (Win-9 review rider 1), -L1 (Win-9 review LOW 1). None run by me.

## Runs (VM A and B, `vm-tools/win-proof.sh`, no must-fail rows)

- Rider 2 tests first 38160cfcf (`UndoTrashOpTests`): `RED-CHECK 11 failed of 40 at 38160cfcf RED ...TheSizePolicyLimitsTheBinToTheSmallerOfItsShareAndTheDrivesOwnLimit ...ASizePolicyOnADriveOfUnknownSizeMeansNoRecycleBin ...ABackupOverTheSizePolicysShareIsNeverHandedToTheCall ...ASizePolicyOutsideZeroToAHundredMeansNoRecycleBin`; at c0c77f977, UndoTrashOpTests, UndoStoreHoldTests, UndoTrashSeveralTests, UndoWriterScanTests: `CLASSES 93 passed of 93`.
- Win-9 review rider 1 tests first cc9b388c2 (`UndoTrashSeveralTests`): `RED-CHECK 2 failed of 14 at cc9b388c2 RED ...ASentFileGoneFromTheRecycleBinBeforeTheStepIsLeftOutOfIt ...AFileThatWouldPushAnotherOfTheStepOutIsNeverHandedToTheCall`. At 6e9757524 Win-9's `OneOfThreeTooBigLeavesTheOtherTwoInOneStep` went red, as the running total means it to (its limit was the second file's size alone); it now gives the first two room together (2e2a779dd).
- W9d tests first: c43e34979 **did not build** (the journal's `memory` parameter is required: CS7036 in `UndoDeleteBackupStepTests.cs` and `TestBackupDeleter.cs`). Fixed on the branch at 31f662a23; the red run is at **859928af0** on the side branch `issue/899-w9d-red-check` (c43e34979 with that one fix, nothing else): `RED-CHECK 12 failed of 15 at 859928af0 RED ...SeveralOnADriveWithNoRecycleBinAreNamedNotAsked ...ABusyListNamesEveryOneWithTheCommandForHowManyWereLeft ...InShadowADeleteNeverFailsForTheList ...ThreeBackupsAreOneStep (+8 more)` (green there: the permission-error, delete-for-good and titles tests, whose code the stub already had). Tests 16 to 18 (the interface pins, e5d97cf88) were written after the code: pins, not tests first.
- The app project builds at every head run (`BUILD-APP-EXIT 0`).
- Class list: `vm-tools/guest/899-w9d-classes.txt` (109 classes: the brief's twelve, BackupDeleterTests, UndoOpKindsContractTests, UndoStackContractTests, NamedGapLedgerTests, CourseSettingsHeldFileTests, UndoTrashOpTests and every source-scan class).
- Head 2e2a779dd, the 109 classes: `CLASSES 1672 passed of 1673 (1 failed, 0 skipped) ...ToolchainReadinessTests.ACopyStillWaitingItsTurnIsNotWaitedForAndDoesNotStartOnceTheCloseBegins` (a close-and-copy timing test, untouched by this piece; it passed in the head run before, 31f662a23). Rerun alone (VM A, from 02:59): no RUN_DONE after 45 minutes; stopped at 03:44, VM A parked and unlocked. Owed: that class again at a clerk's run.

## For the clerk

`vm-tools/win-proof.sh vma w9d <head> "$(cat vm-tools/guest/899-w9d-classes.txt)" --red 859928af0 --red-classes UndoDeleteBackupStepTests --mustfail vm-tools/guest/899-w9d-mustfail.json`; the riders' red checks: `--red 38160cfcf --red-classes UndoTrashOpTests` and `--red cc9b388c2 --red-classes UndoTrashSeveralTests`. UI class `AllBackupsUiTests` once under `runs/SCREEN.lock`. Gates: PC suite only (no `contracts/` change).

## Self-check

One invariant plus the riders asked for; every sentence a teacher sees is `deleteBackup`'s with round 13's substitutions, or one Windows already showed (the kept alerts, `BackupProblemTitle`); no `contracts/` change; no `rm` with a wildcard, no stash, no force-push; only my own files in a stand-in Recycle Bin, none in a real one.
