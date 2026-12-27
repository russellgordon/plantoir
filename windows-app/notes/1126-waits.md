# 1126: a Windows test waits for the thing itself

Branch `issue/1126-windows-waits-on-events`, from `origin/dev` f6936af5e. No contract change, no words a teacher reads.

**The rule.** A window test waits with `DrivenApp.Until` for what it is about to check, or for the event before it, up to `DrivenApp.LongEnough` (60 s, reached only when the thing never comes). It never pauses for a guessed time, and no one test starts the app more than twice.

## Done

- **#1126's last listed place:** `MainWindow.RunAutomationHooks` acts once the window's content is `Loaded` (five waits of 1.5 s). `--details` opens the panel at once; its 3 s waited for nothing. New `AutomationHooksUiTests`: no window test went through these hooks before, whatever the older notes say.
- **One ceiling.** 29 classes gave up after 10, 15 or 20 s; about 300 asserted waits after 1 to 30 s. Those are `LongEnough` now. The `Retry` calls still shorter are counted by file in the scan (`ShortRetries`): a look that something does not happen, a press made again, a reading only reported, and a few still to be raised.
- **The forty-rows test** is three tests of two launches each.
- **Pauses before a check that can come late**, replaced: Copy a Page's list, the question at Deploy (ticks, focus, Cancel), the picker's and the plan's tables, the stop question, All Backups, the printable pages, the Problems tab's scroll. Unit tests: `McpLeavingTests`, `QuitConfirmationTests` (the launcher says that it runs), `UndoRemoveCourseStepTests` (the moment itself), `DeployedFolderShowsTests` (the dropped exceptions noted), and the 5 and 10 s ceilings of `ToolchainReadinessTests`, `WorkLeaseContractTests` and the deployed folder's two.
- **Product, #1022's:** `SectionVerbDialog.Show` waits its turn in the window's line; it once gave up after 1.5 s and the answer was lost.
- `WindowTestsWaitOnTheThingTests` counts the pauses left, file by file; the counts only go down. It counts FlaUI's `Wait.UntilInputIsProcessed` too, which waits for no input: it sleeps for 100 ms.
- **"Only once"** is `DrivenApp.StaysSo`: once the box is as it should be, it is watched for a second. The Problems tab's scroll is read when two looks agree, and waited for after coming back.
- Copy a Page's list is waited for until its FIRST row is the page meant (`ListOffersFirst`).

## Brought up to the later tree, 2026-12-27 (written, not built)

- The joined tests take the one ceiling: `MenuBarUiTests` whole (its dialogs, menus and items are what most classes wait through), and fifteen classes more. Kept short on purpose, and counted: Back and Forward's five seconds (`PreviewStartPage`), and two looks that something does NOT happen (`DialogHelp`, `LinksChecklist`).
- **The app:** a timed wait says why at the end of its line, after `// timed: `; `AppWaitsOnTheThingTests` fails for one with no reason. 47 lines carry one; none was a guess that an event could replace. `MarketingShotCapturer` is passed over: it only takes the website's pictures.
- **The reds of 25 December** (`1126-win-proof-2`, no message was kept, so each is by reading):
  - `LaterClassesAtDeploy.CancelDeploysNothing...`, red both goes: probably this branch's own. It took away 2 s after Cancel and pressed Deploy again while the first question was still closing: its rows are found again, or the app, seeing a dialog up, asks nothing. It now waits until the question is gone.
  - `LaterClassesAtDeploy.ReturnWithEverythingTicked...`, red both goes: #1201, a file held by the check for Undo; mended in `dev`.
  - `PageTables`, two, red once: the plan's table was measured as its dialog opened, and the log read 800 ms after the answer. Both wait for the thing now (`DrivenApp.AtRest`, the box the app logs).
  - `StopByKeyboard.EscapeOnADeploy...`, red once: one look of 0.3 s for Cancel decided that the deploy had stopped. It is asked until it is answered.
  - `ProblemsTab.ThreeHundredRows...`, red once: probably its own limit, 2 s for 300 rows, on a VM beside two others. The limit is what is tested and stays.
  - `LaterClassesAtDeploy.PublishPagesNeverAsks...` and `CopyAPageEndToEnd.TheRefusals...`, red on the first go only: NOT explained.
- `DrivenApp.StaysSo` failed when its last look was not answered; it looks again now.

- **After the review (2026-12-27):** `ClassDatesPresses.ReDateClassesComesUpAsClassDatesCloses` shows the Section menu's dialog coming up as another closes. Copy a Page waits until its picker has the keyboard before it types (probably the cause of `TheRefusals`), and Deploy is pressed once it is live and no dialog is up (probably that of `PublishPagesNeverAsks`). A reason after `// timed: ` that only says "let it settle" is refused. Five helpers that took 15 or 20 s as a number take the one ceiling.

## Left, for a next piece

1. **A pause, then a check that can come late:** `PlanTableUiTests` (the resize), `WindowMinimumUiTests.Settle`, `PanelHeightUnderSqueezeUiTests`, `PlanningTabUiTests` 320, `StopByKeyboardUiTests` (the ComboBox opened), `ReferenceCourseUiTests`, `SettingsUiTests` and `PublishingDestinationsUiTests` (after a close). `CourseSettingsAutosaveUiTests` 472 needs something that says the courses were read again.
2. **Tab, then a pause, then where the focus is** (it should wait for the focus to move): `AboutDialogLinks`, `FixWithButtons`, `FolderTrail`, `PlanTable`, `ProblemsTab`.
3. **Shared key presses with a pause after them:** `CopyAPageEscapeUiTests.PressEscape`, `QuestionDialogKeysUiTests.Press`, `StopByKeyboardUiTests.Press`, `MenuBar.Close`.
4. **Short ceilings:** the others `ShortRetries` counts. `Wait.UntilInputIsProcessed` before a check that can come late: `CoverageTab`, `SectionSettings`, `ClubSettings`, `PlanningTab`, `MarksPoolRemoval`, `CourseSettingsAutosave`, `MyProgressSettings`, `NewCourseClubBox`.
5. **Unit tests:** `ConPtyLongLineTests` 227 and `DeployedFolderServerTests` 306.

**Not to replace:** a held key or a pointer at rest (`HeldKeys`, `FixWithButtons`' glide, the Ctrl-click of `AllBackups`, Alt held in `PreviewStartPage`), and a look that something did not happen (`AcceleratorUnderDialog`, `SidebarDeleteKey`, `QuestionDialogKeys`' 1.5 s and 45 s, `AssertStillDeploying`, `ReturningToASectionMidDeploy`, opening a course writes nothing). Too short there is a check that proves less, never a false red.

## #1096

Nothing to write: the audit, its fixes and `SharedStateScanTests` are in `dev` (3n-4, 3n-5, 1096-b). Owed were only its must-fail rows, never run.

## For the VM run

- `CopyAPageEndToEndUiTests` and `LaterClassesAtDeployUiTests` go first, cold: `TheRefusals` and `PublishPagesNeverAsks` were red on a first go only, and no message was kept.
- For any red KEEP the whole failure message with its line, `startup.log`, the activity trail, and which element had the keyboard, before the second go writes over them.
- `ClassDatesPresses.ReDateClassesComesUpAsClassDatesCloses` prints each refusal ("a dialog keeps its turn"). Two or more for the one dialog: wait on the closing dialog's own `Closed`, as `3n-waits.md` says.
