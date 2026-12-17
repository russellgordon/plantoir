# #899 W9e (Win-11): Delete Archive asks nothing and sends the archive to the Recycle Bin as one Undo step

Writer, 2026-12-16. Started 03:45, **hard stop 05:25** (the prompt's). Base: `origin/issue/899-w9d-delete-backup-to-the-recycle-bin` 9d7557028 (Win-10). Branch `issue/899-w9e-delete-archive-to-the-recycle-bin`.

## Win-10 review riders (coordinator, 2026-12-16; `2026-12-16-review-win-10.md`), their own commits

The coordinator's message came after W9e's two commits were pushed, so the riders follow them (no history rewrite).

- Tests first **34b93a607** (`UndoDeleteBackupStepTests` 19 to 21; the stub `UndoSystemRecycleBin.FailureFor` keeps today's answer), code **277c23b5d**; after the measurement, tests first **709e039a4** (test 21's measured rows), code **4b8b490a2**.
- **MEDIUM 1**: one helper, `SidebarPane.TheTeacherChoseDeleteForGood(fileName, askedIn)`, holds the no-Recycle-Bin question; the row's Delete Backup, All Backups with ONE backup chosen (which asked nothing before) and Delete Archive all ask through it, as the mac's model asks from every caller. Pin (19), must-fail row W9d-R1.
- **LOW 2**: every delete and delete for good runs in `Task.Run`, awaited; the question, the trail line and the list's refresh stay on the window's thread; `_aDeleteIsUnderWay` makes a second click meanwhile do nothing. Pin (20), row W9d-R2.
- **LOW 1**: `UndoSystemRecycleBin.FailureFor(perform, post)`: a sharing violation from `PerformOperations` or from `PostDeleteItem`'s result (now kept by the sink) is `Win32Exception(32)`'s sentence; any other Win32-facility HRESULT the system's own sentence for its code; never "Exception from HRESULT". Test (21), row W9d-R3. The measurement (a held-open file through the shell's call) is `vm-tools/guest/899-w9e-held-open-measure.ps1`, run once in VM B; its result is under Runs.

## Premise check (at 9d7557028)

True as written: `SidebarPane.ConfirmDeleteArchive` (a confirmation, "is deleted for good", "Deleting it removes {code} for good", the only-remaining-copy survey `IsOnlyRemainingCopy`, used by nothing else); "Delete Archive…" in `MainWindow.Menus.cs`, the row's menu (`SidebarPane.xaml.cs`) and the pane (`MainWindow.xaml.cs`); `SidebarPane.Menus.cs` the Delete key; `CourseRestorer.DeleteArchive` = `File.Delete`; the ledger's `Owed(ActivityTrailEvents, … "archive deleted")` and `Owed(DeleteWordKeys, … "deleteArchive.title")` under `Reason899U5c`. What the mac kept after U5c: only the "Could not delete the archive" alert; nothing else of the confirmation. Removed here as there: the confirmation, its three sentences, `IsOnlyRemainingCopy`.

Classes that pinned today's words (`git grep` "Delete Archive…", "ConfirmDeleteArchive", "is deleted for good"): `FolderRenameButtonsTests` (the pane's button, changed), `UndoDeleteBackupStepTests` (the enumeration: `deleteArchive.title` now read here, not held), `DialogTitleScanTests` and `QuestionDialogScanTests` (the SidebarPane census, 17 to 16 and 4 to 3, with MEDIUM 1's one helper).

## HIG, read live 2026-12-16 (developer.apple.com, alerts.json, menus.json, undo-and-redo.json)

- Alerts: "Avoid displaying alerts for common, undoable actions, even when they’re destructive." The confirmation goes.
- Alerts: "Use the destructive style to identify a button that performs a destructive action people didn’t deliberately choose." The question's Delete is plain (`DialogButtons.AskWithNoDefault`: no default, never the accent, the focus on Cancel).
- Alerts: "If there’s a destructive action, include a Cancel button to give people a clear, safe way to avoid the action." Cancel is the dialog's Close button, which Esc presses.
- Menus: "Append an ellipsis to a menu item’s label when the action requires more information before it can complete." Delete Archive asks for none: no ellipsis in the Course menu, the row's menu, the pane.
- Undo and redo: "People expect undo and redo to let them reverse their recent actions, so they’re likely to try undoing — often multiple times — until something changes." One step per Delete Archive.

## The piece (tests first 9743913e8, code 0d5fd0754)

- `ArchiveDeleter` (Core, new): `Delete(item, workingFolder)` through `PerformTrashingEach` with the one path, so the size check before the call and the not-sent cases are Win-10's door unchanged; draft `deleteArchive`, `menu`, class A, `holds: course`, no section (the mac's), no `PicturesToHold`. `NoRecycleBin` (off, or over the limit): `AskAboutDeletingForGood`, nothing done. Other cases: `deleteBackup.notMoved`'s one form with `archive` and `Delete Archive`, the system's no-such-file sentence, or the call's own error. `DeleteForGood`: `CourseRestorer.DeleteArchive`, no step. `TrailLine`: "moved the archive of ICS3U Section 2 to the Recycle Bin: …" (round 13 through `BackupDeleteWording.ForWindows`), "deleted the archive of …" after the question.
- `BackupDeleteWording.DeleteArchiveTitle` / `ForArchiveKey`: `deleteArchive.title` held as the contract words it.
- `ActivityTrail.Event.ArchiveDeleted` ("archive deleted"), written once per delete that sent or deleted it.
- Ledger: both `Reason899U5c` rows and the constant gone (nothing else named it). `DeleteWordKeys` stays as an area with no rows (the enumeration test still asks it).

## Must-fail rows

`vm-tools/guest/899-w9e-mustfail.json`, 11 rows, each `old` found exactly once at the head (checked by script): W9e-1 (confirmation back), -2 (`File.Delete` instead of the door), -3 (question for a permission error), -3b (question skipped for a too-big archive), -4 (trail line dropped), -5 (ellipsis back), -6 (reason says backup); W9d-R1, -R2, -R3, -R3b (the review riders). `899-w9d-mustfail.json` W9d-1's `old` re-anchored for the new guard line (it no longer matched). None run by me.

## Runs (VM B, `vm-tools/win-proof.sh`, no must-fail rows)

- W9e: tests first 9743913e8 BUILT and red: `RED-CHECK 9 failed of 27 at 9743913e8 RED ...UndoDeleteArchiveStepTests.TheReasonsNameTheArchiveAndDeleteArchive ...TheTrailLinesSayMovedToTheRecycleBinOrDeleted ...APermissionErrorIsTheCallsOwnSentenceAndAsksNothing ...TheTitleCarriesNoEllipsis (+5 more)` (the 8 of the new class but the too-big one's "never handed" half, and the enumeration test). At 0d5fd0754, the 112 classes of `vm-tools/guest/899-w9e-classes.txt`: `CLASSES 1722 passed of 1722`, `BUILD-APP-EXIT 0` (`runs/w9e-a.proof.txt`).
- Measurement, `vm-tools/guest/899-w9e-held-open-measure.ps1` in VM B (`runs/w9e-held-open-measure.txt`), a file of the script's own held open with FileShare None, Read and ReadWrite: each `perform=0x80270027 postResult=0x80270027 newPath= stillThere=True` (never sent, nothing in the Recycle Bin). Today that showed "Exception from HRESULT: 0x80270027"-style text; now `Win32Exception(32)`: "The process cannot access the file because it is being used by another process". No measurement in the suite.
- Riders: tests first 34b93a607 BUILT and red: `RED-CHECK 4 failed of 21 at 34b93a607 RED ...ABackupHeldOpenIsTheSystemsOwnSharingViolationSentence ...BothCallersOfOneBackupAskTheQuestion ...NeitherDeleteAsksBeforeItActs ...TheDeleteRunsOffTheWindowsThread` (`runs/w9e-b.proof.txt`). That run's head e780c4108 had `BUILD-APP-EXIT 1`: the under-way field had landed in `SidebarRow`, not `SidebarPane` (CS0103, seen by `guest/899-w9e-build-app.ps1` in VM A); fixed at e9f6a2350. 709e039a4's red is test 21's measured rows only (green code there would need 0x80270027 known), not run alone.
- Head b907465de (origin/dev 7ac9fd0e6 merged in), the 112 classes: `BUILD-APP-EXIT 0`, `CLASSES 1725 passed of 1725` (`runs/w9e-d.proof.txt`). At e780c4108 (app not building) CourseSettingsHeldFileTests (3) and LauncherRulesContractTests (1) had failed; both classes 32 of 32 at origin/dev (`runs/w9e-dev-check.proof.txt`) and green at the head.

## For the clerk

`vm-tools/win-proof.sh vmb w9e-clerk b907465de "$(cat vm-tools/guest/899-w9e-classes.txt)" --red 9743913e8 --red-classes UndoDeleteArchiveStepTests --mustfail vm-tools/guest/899-w9e-mustfail.json`; the riders' red: `--red 34b93a607 --red-classes UndoDeleteBackupStepTests`; Win-10's rows again: `--mustfail vm-tools/guest/899-w9d-mustfail.json` (W9d-1 re-aimed as a one-line find). Every `old` in both files is one line.

## UI

UI classes: none new (`AllBackupsUiTests` from Win-10 still owed a desktop run; it now also goes through the shared question). Gates: PC suite only (no `contracts/` change by this branch; the merge of `origin/dev` brings dev's own).

## Set aside

- Two windows on one working folder: Delete Archive in one leaves the row in the other's Archived list until it reloads (as the mac's set-aside).
- The shell reporting success but no new item (`PostDeleteItem` with no item and a success result): still "The Recycle Bin did not say where the file went." Not seen in any measurement; reached only if the shell misbehaves.

## Parked

- None new (Win-9's OneDrive online-only question stands, PARKED 11).

## Self-check

One invariant plus the review's three riders; every sentence a teacher sees is a contract sentence with round 13's substitutions or one Windows already showed ("Could not delete the archive", the system's own sentences); no `contracts/` change by this branch; no `rm` with a wildcard, no stash, no force-push; only my own files in a stand-in Recycle Bin, and the measurement's own temp files (never sent while held).
