# 3n: Windows waits on events (#1022 item 2, #1126)

Branch `issue/3n-win-waits`, from `origin/int/74-fifteenth-window` 3f7350714. Written, not built: no machine. No contract change, no new words.
Row numbers are those of `vm-tools/reference/1016-windows-timed-waits.md`.

## 3n-1, the dialog slot

**In my own words:** a window has room for one dialog. Whoever finds the room taken stands in one line for that window, and the CLOSING of the dialog before it, not a clock, lets the next in; each comes up once, in the order it began to wait, and one that is no longer wanted when its turn comes never shows.

| Row | Place | Now |
|---|---|---|
| 1 | guidance question, 2 s timer | done: in the line; Keep Working and activation ask again |
| 4 | quit question, 20 looks of 50 ms | done: in the line. The work under way is read again at its turn; nothing left means it quits unasked. A second Close meanwhile adds nothing |
| 10, 11 | a script's question, 200 ms and 500 ms | done: in the line; leaving the view leaves the line, after the question is handed on |
| 16 | `SectionVerbDialog.Show`, 10 x 150 ms | **left**: file held by another writer; steps below |
| 17, 18 | problems alert, checklist | already gone (#991: `SectionProblemsView`) |
| 19 | repair's report, 5 x 150 ms | done: `ShowInTurnAsync` |
| 43 | assistant's Open in Obsidian, 300 ms | done: waits on the closing; the ten minutes stay |
| new | `PlanShareDialog`, 200 ms | done: in the line |
| 20a, 20b | `WaitForPreviewServer` | already done (#1016, #1011; `PreviewWaitWakesOnTheRunTests`) |

#1126's eight: `PreviewStopper`, `TaskProgressView` (two) and `NewCourseCreator` done here; `SectionDetailView` 1155 and 1314 gone with #991, 1675 is row 19; `MainWindow` 667 is row 3, left.

HIG, Alerts, and WinUI's dialog guidance were not re-read live: nothing drawn, no word and no button changes; only when a dialog comes up.

**What a machine must show:** a dialog refused while no dialog's popup is open is tried again after one low-priority turn of the window's thread, then given up. If the VM shows WinUI refusing for longer than that after a close, the wait belongs on the closing dialog's own `Closed`, not on a delay.

## 3n-2, the other looks

**In my own words:** what waits for a thing ending is woken by that thing's end; a clock only ever says how long is too long.

- Row 25, stop sweeps: done, `StopSweeps` (Core). Row 5, Obsidian's processes: done, on `ProgramsGone` with the 3 s. Row 34, the wizard's answers: done, woken by output; 600 ms of quiet stays (measured).
- `DeployedFolderShows.CandidatesForTests`: gone; the addresses to try are given at construction.
- #1022's low "four ways out still answer rebuilding": already done, `RebuildPreviewAsync` returns `PreviewDidNotBuild` on each.

## Left, with steps

1. **Row 16.** In `SectionVerbDialog.Show`, replace the loop by `await DialogGate.ShowInTurnAsync(_dialog, () => _dialog.XamlRoot, () => true);`. Add `SectionVerbDialog.cs`, `private async Task Show()` to the theory in `DialogLineTests` (its text is `ShowInTurnAsync(`, so give it a fact of its own), and take the bullet out of documentation 12.
2. **Row 3, automation hooks** (`MainWindow.RunAutomationHooks`, five of 1.5 s and one of 3 s). Not written blind: every interface suite starts through them. One `WindowIsUpAsync()` that completes on the root's `Loaded` (at once when `IsLoaded`), awaited in place of each 1.5 s, before `FolderIsReadyForAutomation`; `--details` waits for the shown runner's `IsRunning` through `WatchTheStanding`. Then run every interface suite.
3. **Row 27a, `SidebarPane.ReassertExpansion`:** file held by another writer. Set each row open from `TreeView.ContainerContentChanging`, drop the timer.
4. **#1022's lows:** `AssistToolRunner` marks a refusal `ShownInTheWindow` even when its dialog failed: `RebuildPreviewInApp` must hand back whether it was shown. And a deploy, set-up or new-course run that cannot launch writes its reason nowhere: note `LaunchProblem` on the trail where `ScriptRunner` sets it.
5. **3n-3 (#1037), 3n-4 (#1096):** not started; the brief stands. #1150's `ListenersOnTheirThreads` belongs in 3n-4's notes.

## For a clerk

Build the app and the tests. Classes: DialogLineTests, WaitsOnTheThingItselfTests, ObsidianOpenRouteTests, ObsidianRouteSourceTests, ObsidianNeverClosedUnaskedTests, DeployedFolderShowsTests, QuitConfirmationTests, QuitGoingAheadTests, PlanShareDialogStepTests, PlanShareRunnerTests, SectionDeployRunSourceTests, QuestionAskersTests, QuestionDialogScanTests, FolderRenameCloseTests, StartOfYearCloseTests, SettingsAutosaveTests, PreviewStartRecordTests, CourseFolderNotOpenedTests, UndoWriterScanTests, AcceleratorDialogGateTests.
Interface: GuidanceQuitUiTests, QuestionDialogKeysUiTests, PlanShareUiTests, FixWithButtonsUiTests, ReturningToASectionMidDeployUiTests, NewCourseWizardUiTests, WizardToPreviewUiTests, CourseFolderNotOpenedUiTests.
Must-fail rows: `vm-tools/guest/3n-win-mustfail.json` (8).
