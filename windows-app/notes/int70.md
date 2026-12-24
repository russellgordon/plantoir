# Tree eleven: the Windows join, deploy accounts, a new address, sidebar marks

Branch `int/70-eleventh-window`, joined 2026-12-24. **WRITTEN, NOT BUILT: no compiler, on either platform, has met this tree.** Merged, in order: `batch/win-join-a` fafb2238e; `batch/win-3d-5` 128103827 (#1129, #921); `issue/915-b-new-address-win` 2d0f1eed7; `issue/1089-b-sidebar-row-marks-win` e25c5112c. The last three hold their Mac halves. Each piece's own note stands; this one replaces their class lists.

## Unit classes, one line

UndoRenameCourseStepTests KeptCopiesTests UndoRecoveryContractTests UndoDoorTests UndoLeftApartTests UndoWriterScanTests PreviewReportFileTests BuildOutputLocationTests ActivityTrailWiringTests SiteFilesReportTests BuildMachineLinesTests LauncherRunnerCaptureTests ScheduledWrapperRunTests ScheduledHealthFindingsTests ContractTests NamedGapLedgerTests TrailLinesContractTests MachineLineLengthContractTests RealStateTripwireTests KeptDownloadsReportTests SectionProblemsContractTests FixWithAssistantContractTests DeployHeldElsewhereTests LauncherLeaseTests LeaseWatcherTests PreviewWhileDeployingTests DeployFolderTests FolderRenameButtonsTests CopyGreysPreviewAndDeployTests CourseRestoreGreysTests UndoNothingStartsWhileUndoingTests WorkLeaseContractTests BackupStoppedTests BackUpNowHeldFileTests BackUpNowCouldNotBeSavedTests RollOverLastStepTests RollOverRecordsTests SharedMediaWriterTests SharedMediaWordingContractTests SmallBackupSentenceTests BackupDoorTests LinksChecklistRefusedCopyTests AddClassContractTests DuplicateClassTests ClubNounTests ToolAnswerTests AssistWorkspaceTests HeldFilesTests RestoreWholeCourseContractTests QuestionDialogScanTests DialogTitleScanTests MachineWordContractTests DefaultButtonScanTests BackupsContractTests UndoScheduledDeployRunStepTests SharedMediaFilesTests ToolchainReadinessTests RestoreSettleTests ReferenceImportTests DeployTokenPanelTests DeployAccountWordingContractTests DeployTokenWordingContractTests DeployAccountNeedContractTests DeployTokenLauncherContractTests PublishingDestinationsContractTests HeadlessCloudflareDeployTests MultiDestinationDeployRunnerTests CloudflareAccountInSettingsTests ClassesDatedLaterAtDeployTests RefusedEntryTests AssistantReadsSettingsAtTheCallTests UndoSettingsStepTests LauncherRulesContractTests PublishAndLauncherContractTests NetlifyTokenStepTests DeployTakesOnePageTests PublishedPagesRecordTests TaskSchedulingTests PythonToolchainTests OutputParserTests QuestionParserTests FailureExplainerTests CursorMoveLineBreaksTests TranscriptBuilderTests TaskMilestoneTests TaskMilestoneLauncherMarkerTests StopQuestionsContractTests RollOverAddressWordTests RollOverFromTheMenuTests RollOverCustomDomainTests RolloverWebsiteTests UndoRolloverStepTests UndoNewWebsiteAfterRollOverTests AssistSurfaceContractTests AssistCardCommandTests OneSectionRestoreContractTests MenuSectionRestoreTests UndoSectionContentsTests ReferenceCopierTests SectionRowMarkTests LeaseNoticeTests SectionProblemsSourceTests FolderRenameShownTests WholeCourseRestoreInTheBackgroundTests SectionDeployRunSourceTests CourseRenameUnderWayTests PlanShareDialogStepTests MachineWorkTests LeaseReleaseTests

## Window classes

SectionVerbsUiTests OutsideDeployGreysUiTests DeployFolderUiTests PublishingDestinationsUiTests SettingsUiTests ProblemsTabUiTests SidebarNamesUiTests SidebarDeleteKeyUiTests

## Must-fail rows

`vm-tools/guest/`: `win-1156-1157` (14), `936-win` (21), `828-win` (11), `1043-win` (11), `3d-4-win` (46), `915-win` (25), `win-1089` (19), each `-mustfail.json`. Mac: `mac-1089` (9), `mac-915` (14), `mac-3d-1-2` (33), and `mac-app/notes/3d-deploy-accounts-mustfail.json` (33). Every `find` is once in this tree and every test named exists. Changed for the join: 828 row 8 re-aimed, row 10 dropped (1089 row 18 is the same break).

## Mac classes owed, after a build

AssistContractTests ContractTextShapeTests AdditionalDeployTargetsTests CloudflareAccountInSettingsTests CloudflareDeployTests DeployAccountNeedTests DeployFolderTests DeployTokenTests HeadlessDeployAnswersTests MultiDestinationDeployRunnerTests PlaceholderFieldNamesTests PublishingDestinationsTests QuestionKeysTests ScheduledDeployTests SharedRulesContractTests UndoNothingStartsWhileUndoingTests RefusedEntryTests RollOverAddressWordTests RollOverCustomDomainTests RollOverFromTheMenuTests UndoWriterScanTests SectionRowMarkTests SectionProblemsTests LeaseWatcherTests PreviewLeaseTests SectionRunsTests RowMenusLeaveOutTests FolderRenameGreysRowMenuTests SidebarWidthTests SidebarDeleteKeyTests CourseActivityTests AccessibilityTreeTests ActivityTrailWiringTests WorkLeaseLivenessTests AppRulesContractTests FileFormatsContractTests WorkLeaseDecliningTests

Also the three Mac must-fail files above, and `verify-deploy.sh`.

## Hands-on steps still owed

- `verify-deploy.ps1` before the merge: `deploy.ps1`, `deploy.sh` and `scripts/deploy.py` all changed.
- #936 item 5 in a VM (`win-join-a.md`).
- #1129: the by-eye list in `3d-5-deploy-pane.md`, on a machine with no saved token; how long Deploy waits on the token store, on the PC.
- #915: `windows-roll-over-word-empty.png`, `windows-roll-over-word-used.png`, `windows-roll-over-word.png`, from SectionVerbsUiTests.
- #1089: the window, light, dark and high contrast: a section's row with no mark, ring, checkmark, glasses, warning and clock, selected and not; a folded course's row with the ring; a long course code beside it. Look for: the glasses as heavy as the clock, their bridge meeting the lenses; one row height; the mark at the trailing edge; the ring still with Animation effects off.

## Conflicts, and how each was settled

- `SectionButtons.Deploy`: grey for another program's hold (#828) or for an account or a token (#1129). When both hold, the hold is said, then a folder that is gone, then the account: the order of the Mac's `deployHelp`; the contract gives none. The account's banner shows either way.
- `SectionDetailView.xaml.cs`: both callers pass the hold and the account.
- `ActivityTrail.cs`: both sides' events, once. `NamedGapLedger.cs`: #921, #936 and #901 all gone.
- The three source-reading tests: the joined call.
- `WorkLease.cs`, `file-formats.json` (#828, #1089): the agreed six lines; three case names now say "an older Windows Plantoir's".

## Changed beyond the conflicts

Tests that would have been red on their own branches:
- `DeployFolderTests` and `UndoSettingsStepTests` still read source #1129 had changed.
- `PlanShareDialogStepTests` still read the warning #1089 had changed; `UndoWriterScanTests` lacked `SectionVisits.cs` and had 1 for `LeaseFiles.cs`, which has 4.

For the join: `DeployAccountWordingContractTests` calls Deploy with a `DeployHold`; a new test in `DeployHeldElsewhereTests` pins the two greys and their order.

From the confirmation of #1089: the rings are looked at when the window is activated (Windows 10 before 2004 has no notice); one more `sidebarRowMarks` case; `ProblemsTabUiTests` accepts the row's own words when Windows does not list the glasses.

## Checked by script on the Mac

The Undo writer scan's counts (both platforms), the dialog counts, the trail's events, source texts that tests read, `help/build_help.py --check` (0 failures), and twelve Python test files: all agree.

## Set aside

- `app-rules.json` → `configurationRules.deployFolderRow.whenDeployIsGreyed` still says a missing Account ID does not grey Deploy; #1129 made it so.
- Try Again after a backup that stopped a rollover (#1043) does not look first whether the word was used meanwhile (#915). The plan it asks for refuses, so nothing is written.
