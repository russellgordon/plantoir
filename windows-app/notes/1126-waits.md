# 1126: a Windows test waits for the thing itself

Branch `issue/1126-windows-waits-on-events`, from `origin/dev` f6936af5e. No contract change, no words a teacher reads.

**The rule.** A window test waits with `DrivenApp.Until` for what it is about to check, or for the event before it, up to `DrivenApp.LongEnough` (60 s, reached only when the thing never comes). It never pauses for a guessed time, and no one test starts the app more than twice.

## Done

- **#1126's last listed place:** `MainWindow.RunAutomationHooks` acts once the window's content is `Loaded` (five waits of 1.5 s). `--details` opens the panel at once; its 3 s waited for nothing. New `AutomationHooksUiTests`: no window test went through these hooks before, whatever the older notes say.
- **One ceiling.** 29 classes gave up after 10, 15 or 20 s; about 220 asserted waits after 1 to 30 s. All are `LongEnough` now.
- **The forty-rows test** is three tests of two launches each.
- **Pauses before a check that can come late**, replaced: Copy a Page's list, the question at Deploy (ticks, focus, Cancel), the picker's and the plan's tables, the stop question, All Backups, the printable pages, the Problems tab's scroll. Unit tests: `McpLeavingTests`, `QuitConfirmationTests` (the launcher says that it runs), `UndoRemoveCourseStepTests` (the moment itself), `DeployedFolderShowsTests` (the dropped exceptions noted), and the 5 and 10 s ceilings of `ToolchainReadinessTests`, `WorkLeaseContractTests` and the deployed folder's two.
- `WindowTestsWaitOnTheThingTests` counts the pauses left, file by file; the counts only go down.

## Left, for a next piece

1. **A pause, then a check that can come late:** `PlanTableUiTests` (the resize), `WindowMinimumUiTests.Settle`, `PanelHeightUnderSqueezeUiTests`, `PageTablesUiTests` (the wider window), `PlanningTabUiTests` 320, `StopByKeyboardUiTests` (the ComboBox opened), `ReferenceCourseUiTests`, `SettingsUiTests` and `PublishingDestinationsUiTests` (after a close). `CourseSettingsAutosaveUiTests` 472 needs something that says the courses were read again.
2. **Tab, then a pause, then where the focus is** (it should wait for the focus to move): `AboutDialogLinks`, `FixWithButtons`, `FolderTrail`, `PlanTable`, `ProblemsTab`.
3. **Shared key presses with a pause after them:** `CopyAPageEscapeUiTests.PressEscape`, `QuestionDialogKeysUiTests.Press`, `StopByKeyboardUiTests.Press`, `MenuBar.Close`.
4. **Short ceilings** in `MenuBarUiTests` (another branch holds the file) and wherever the result is put in a variable first.
5. **Unit tests:** `ConPtyLongLineTests` 227 and `DeployedFolderServerTests` 306.
6. **Product, #1022's:** `SectionVerbDialog.Show` (steps in `3n-waits.md`, 1).

**Not to replace:** a held key or a pointer at rest (`HeldKeys`, `FixWithButtons`' glide, the Ctrl-click of `AllBackups`, Alt held in `PreviewStartPage`), and a look that something did not happen (`AcceleratorUnderDialog`, `SidebarDeleteKey`, `QuestionDialogKeys`' 1.5 s and 45 s, `AssertStillDeploying`, `ReturningToASectionMidDeploy`, opening a course writes nothing). Too short there is a check that proves less, never a false red.

## #1096

Nothing to write: the audit, its fixes and `SharedStateScanTests` are in `dev` (3n-4, 3n-5, 1096-b). Owed were only its must-fail rows, never run.
