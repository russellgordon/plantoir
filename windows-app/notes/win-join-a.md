# Four Windows pieces joined for one build: #1156 and #1157, #936, #828, #1043

Branch `batch/win-join-a` from `origin/int/69-tenth-window` 6466fb53b, joined 2026-12-24. **WRITTEN, NOT BUILT: nothing here has met a compiler.** Merged in this order: `batch/win-1156-1157` 8f3c3b94b (reviewed, fix round in), `issue/936-win` eb2209d34, `issue/828-win` e26a09817, `issue/1043-win` ec34f5022 (these three not reviewed). Each piece's own note stands beside this one; this note replaces their class lists.

## Unit classes (55), one line

UndoRenameCourseStepTests KeptCopiesTests UndoRecoveryContractTests UndoDoorTests UndoLeftApartTests UndoWriterScanTests PreviewReportFileTests BuildOutputLocationTests ActivityTrailWiringTests SiteFilesReportTests BuildMachineLinesTests LauncherRunnerCaptureTests ScheduledWrapperRunTests ScheduledHealthFindingsTests ContractTests NamedGapLedgerTests TrailLinesContractTests MachineLineLengthContractTests RealStateTripwireTests KeptDownloadsReportTests SectionProblemsContractTests FixWithAssistantContractTests DeployHeldElsewhereTests LauncherLeaseTests LeaseWatcherTests PreviewWhileDeployingTests DeployFolderTests FolderRenameButtonsTests CopyGreysPreviewAndDeployTests CourseRestoreGreysTests UndoNothingStartsWhileUndoingTests WorkLeaseContractTests BackupStoppedTests BackUpNowHeldFileTests BackUpNowCouldNotBeSavedTests RollOverLastStepTests RollOverRecordsTests SharedMediaWriterTests SharedMediaWordingContractTests SmallBackupSentenceTests BackupDoorTests LinksChecklistRefusedCopyTests AddClassContractTests DuplicateClassTests ClubNounTests ToolAnswerTests AssistWorkspaceTests HeldFilesTests RestoreWholeCourseContractTests QuestionDialogScanTests DialogTitleScanTests MachineWordContractTests DefaultButtonScanTests BackupsContractTests UndoScheduledDeployRunStepTests

`AssistTests`, which `1043.md` names, is a file; its class is `AssistWorkspaceTests`. The last four are scans and contract lists the join touches, in no piece's note.

## Window classes

SectionVerbsUiTests OutsideDeployGreysUiTests DeployFolderUiTests

## Must-fail rows

`vm-tools/guest/`: `win-1156-1157-mustfail.json` (14), `936-win-mustfail.json` (21), `828-win-mustfail.json`, `1043-win-mustfail.json` (10). Each `find` is once in the joined tree and each test named exists. Changed for the join: 1156-1157 row 10; 936 rows 4, 8, 10, 11, 12, 13, 17, and new row 21. Row 10 of the first and row 8 of the second are now the same break: run one.

## Hands-on steps still owed

- **#936 item 5, in a VM:** the first preview of a page with a `phet` block (`gas-properties`), online, then again with `.downloaded` removed and the VM's network adapter off: the stop is explained, the previous site is left, and one trail line is written each time. Record the seconds and the connection; put the adapter back.
- #1156, #1157, #828, #1043: none beyond the window classes. Wake is not wired to look at the leases again (#828).
- **Mac:** `AssistContractTests` and `ContractTextShapeTests`, for the new key in `course-management.json`; the Help book, for the one token below. No Xcode build was made.

## Conflicts, and how each was settled

- `SiteFilesReport.cs`, `SiteFilesReportTests.cs` (both added): #1157's pair, whole.
- `BuildMachineLines.cs`: both new markers; one `SITE_FILES` arm.
- `FailureExplainer.cs`: both stops, downloads asked first; one `FollowLimitStopExplanation`, over 936's `LiftedLine`.
- `BuildMachineLinesTests.cs`: both markers' rows, `SITE_FILES` once; both names in the reader list.
- `NamedGapLedger.cs`: the entries and reasons of #936 and #901 are gone; 1157's comments kept.
- 828 and 1043 merged with no conflict.

## Changed beyond the conflicts

- `ActivityTrail.cs`: `SiteLeavesOffFilesNoPublishedPageUses` was in the enum and in `KeyFor` twice; once now.
- `KeptDownloadsReport.cs`: its event is picked by a `switch`, which `ActivityTrailWiringTests` counts as recorded; `? :` it does not.
- `MachineLineFields.cs`: `IsTrue` had no caller left; removed.
- `TaskScheduling.cs`: a scheduled leg that builds again hands over its `PLANTOIR_DOWNLOADED:` line too, as 1157 made it do for the site files line; pinned in `ScheduledWrapperRunTests`.
- `help/pages/school-year.md`: #1043's contract now holds the sentence "Wait a moment, then try again.", which this page typed out, so `help/build_help.py --check` failed. That key is Windows only and about backups, so the page now says "Wait a moment and try again." in its own words (review LOW 1).
- Documentation 12: the builds folder's sweeps now include what a rename set aside.

## Checked by script on the Mac

Trail events (enum, `KeyFor`, contract, ledger), the 17 problem kinds, the five `DeployHeldElsewhereHelp` names, the Undo writer scan's counts for changed files, `help/build_help.py --check`, and the Python contract, site files, PhET, machine line, section problems and tool surface tests: all agree.
