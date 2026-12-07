# W8b-19b2b: the Restore buttons grey during a rename (#899, Windows #949)

Branch `issue/899-w8b-19b2b-the-restore-buttons-grey-during-a-rename`, stacked on 19b2 (426228954, which holds `origin/dev`). Tests first 16038a545; code 01b26a392; two test-pin fixes d77f67c38 and 7f1df7cd0; these notes (below).

## What the mac does, and what Windows now does

1. **Backup pane's Restore…**: mac `MainWindowView.swift` 214, `.prominentButton(isEnabled: !workspace.restoreOfABackupWaits(item.courseCode))` (`WorkspaceModel.swift` 2453: copying OR `isRenamingAFolder`). No reason shown. Windows: `MainWindow.ShowBackupPane`, `bool enabled = !Sidebar.RestoreWaits(...) && !Sidebar.RenameHolds(SubjectMenuRules.Row.Backup, ...)`. No reason shown.
2. **Archived pane's Restore…**: mac `MainWindowView.swift` 193, `!workspace.restoreFromArchivedWaits(item.courseCode)` (`WorkspaceModel.swift` 2460: `isRenamingAFolder`). No reason shown. Windows: the archived `EmptyState` in `ShowDetailForSelection` now passes `actionEnabled: !Sidebar.RenameHolds(SubjectMenuRules.Row.Archived, ...)`.
3. **All Backups' Restore…**: mac `AllBackupsView.swift` 229, `.disabled(chosen.count != 1 || workspace.restoreOfABackupWaits(chosen[0].courseCode))`. Windows: `SidebarPane.ShowAllBackups`, read as the context menu opens: `restoreItem.IsEnabled = Chosen() is [var one] && !RenameHolds(SubjectMenuRules.Row.Backup, one.CourseCode)`.
4. **Order beside Save**: mac `CourseSettingsView.swift` 432 to 449: the press-time `saveProblem`, then "saveWaitsForTheRename", then "saveHeldBackReason". Windows: `SettingsSaveState.State.Sentence` now says `SpecialNames.RenameFolderUnderWayMenuReason` before a destination problem's sentence; `WaitsForTheRename` is the rename alone (an unsaved change is already implied by `Decide`). The held-back check is still found, so the trail line is still written.

One rule for every control: `SidebarPane.RenameHolds` (made `internal`, its doc comment put back above it; 19b1 had left it between `RestoreWaits`'s doc comment and `RestoreWaits`), which calls 19b1's `CourseActivity.StructuralHoldOn`. No new rule function.

**The redraw**: each `MainWindow` subscribes a second handler, `RestorePaneChanged`, to `CourseActivity.FolderRenameChanged`; on its own `DispatcherQueue` it redraws the pane when a backup or archived entry is selected (`ShowDetailForSelection`, as Restore…'s question already does, so `ShowBackupPane`'s focus carrying applies). Let go on `Closed` beside 19b1's. All Backups' menu is read as it opens, so needs no subscription.

## Guidance read

- Microsoft Learn, Buttons (read 2026-12-06): "Make sure the purpose and state of a button are clear to the user." Followed: the standard disabled state of `Button` and `MenuFlyoutItem`, never hidden; no invisible control.
- No reason is shown on any of the three, as on the mac (the brief's "with the rename reason, exactly as the Mac does": the mac shows none, so Windows shows none; see Parked).

## Tests (in `FolderRenameButtonsTests`)

- `TheBackupPanesRestoreIsDisabledWhileTheCourseIsRenamingAFolder`, `TheArchivedPanesRestoreIsDisabledWhileTheCourseIsRenamingAFolder`, `AllBackupsRestoreIsDisabledWhileTheChosenBackupsCourseIsRenamingAFolder`, `TheWindowRedrawsABackupOrArchivedPaneOnTheChangeNoticeAndLetsGo`: source pins (the views are not in the test project).
- `ARenameHoldsTheRestoreControlsOfItsCourseOnlyAndOnlyWhileItRuns`: a real claim on ICS3U holds the Backup and Archived rows of ICS3U, not MPM2D, and lets go the moment it ends (green before and after: it proves the rule the controls read).
- `ADestinationProblemsSentenceStillComesFirstDuringARename` became `TheRenameReasonComesBeforeADestinationProblemsSentence`.
- `MenuSectionRestoreClickTests.EveryRestoreIsGreyedWhileTheQuestionIsAsked`: its backup-pane pin now carries the rename; its sidebar-row pin was stale since 19b1 (19b1 added `&& !RenameHolds(...)` and a second comment line, and this class was not in 19b1's or 19b2's run lists). Fixed in d77f67c38 and 7f1df7cd0.

## Runs (VM A, one session each)

- Red at 16038a545 (`FolderRenameButtonsTests`, `MenuSectionRestoreClickTests`): 6 failed of 26: the four pins above, `TheRenameReasonComesBeforeADestinationProblemsSentence` (Assert.Equal: the held-back sentence was said), and `EveryRestoreIsGreyedWhileTheQuestionIsAsked`.
- At 01b26a392: `774-app-build.ps1` Build succeeded; 12 classes 196 of 197 (the stale 19b1 pin).
- At 7f1df7cd0: the 12 classes (`FolderRenameGreysTests`, `FolderRenameButtonsTests`, `FolderRenameRefusalTests`, `UndoWriterScanTests`, `UndoOpKindsContractTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`, `MenuSectionRestoreClickTests`, `ReferenceInterfaceTests`, `SidebarDeleteKeyContractTests`, `CourseSettingsSaveTests`, `FolderRenameClaimTests`) 197 passed of 197. The last two commits change tests only, so the app build at 01b26a392 stands.

## Must-fail

`vm-tools/guest/899-w8b-19b2b-mustfail.json`, five rows (each `old` occurs once at 7f1df7cd0): backup pane left enabled; archived pane left enabled; All Backups left enabled; the pane not redrawn on the notice; the destination's sentence first. Each goes red in its own `FolderRenameButtonsTests` test.

## Parked

1. The brief says "disabled with the rename reason"; the mac shows no reason on any of the three, so none is shown. Should Windows add the reason (tooltip and `HelpText`, as Preview and Deploy) where the mac has none?
2. All Backups' Restore… on Windows does not read `RestoreWaits` (a copy being zipped, a question asked); the mac's `restoreOfABackupWaits` includes the copy. Add it? A teacher reaches it by opening All Backups while Back Up Now zips the course.
3. The archived pane is redrawn on the notice; a focused archived Restore… loses keyboard focus when it greys, as the backup pane's is carried (`ShowBackupPane`). Carry it too?

## Self-check

1. Each new test went red before its fix (red run above); the ownership test proves the rule and was green on purpose.
2. Every subscription let go: `RestorePaneChanged` on `Closed`, pinned by test.
3. No string written in C# that the contract holds; no new sentence.
4. Another course's controls proven untouched (`ARenameHoldsTheRestoreControlsOfItsCourseOnlyAndOnlyWhileItRuns`).
5. `dev` is in the branch (`git merge-base --is-ancestor origin/dev HEAD` true).
6. No run left going; VM A's lock was mine and is released; VM A parked.
