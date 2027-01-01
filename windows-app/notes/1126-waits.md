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

## The waits that were left, 2026-12-28 (written, not built)

- **A click on a thing found by its id** (58 places, the sidebar's rows and the tabs with them) waits until it is laid out and on screen, and looks for it anew each time: `DrivenApp.ClickOnceShown`. It takes the place of the Problems tab's and the Planning tab's own helpers. Probably the red of 2026-12-28, "sectionTabProblems is off screen".
- **"It is still there"** is `DrivenApp.IsThere` under `StaysSo`: it throws when the tree does not answer, where `FindOrNull` says null, which reads as "gone".
- **Tab, then where the keyboard is:** `DrivenApp.MoveTheKeyboard` waits until something else has it.
- **Shared key presses** wait for nothing themselves; each caller waits for what the key does, or watches with `StaysSo` that it does nothing. `MenuBar.Close(app)` waits for the menu to go. Where a pause after a press was part of a look that nothing happened, that look is longer by as much.
- **A pause before a check that can come late:** a resize (the plan's table, the Done panel), a list or a menu closing, a page scrolled to, the page made anew after an Undo (its tab is another element then), a combo box opened.
- **Short ceilings** on what is known to come are `LongEnough`, also those handed to `FindOrNull`, which the scan does not see.
- **The map after an Undo** (`CoverageTab.AFolderTakenOutOfTheWebsite...`, red once on 2026-12-28): one look decided whether to press the tab, and may have seen the old page. It is asked again now. **`ReferenceGroups.AGroupsRowIsSelected...`** (a null reference, once): the Course menu was looked for once. Both by reading.
- **`ReDateClassesComesUpAsClassDatesCloses`** shows that the dialog comes up, not that it waits: with a dialog that gives up while another has the place it stayed green, as WinUI had given the place back by then. That must-fail row is retired; a break that always goes red there is only the row before it. The waiting is `DialogLineTests`'.
- `ConPtyLongLineTests` waits for the last words its child prints.

## Two window tests at once, 2026-12-31 (#1022)

- `ARefusedRebuildIsSaidOnce`, `RebuildPreviewThatStartsNothing` and `PreviewThatCannotStart` were not in the collection "drives the real app", so xUnit ran them side by side. Two Plantoirs were up: both previews were given port 8081 and the second ended with `listen EADDRINUSE 127.0.0.1:8081`. An open menu that closed by itself, seen once, is probably the other window taking the front. They are in the collection now, and `EveryClassThatStartsPlantoirRunsAlone` asks it of every class.

## Left, because the app gives nothing to wait on

1. **A menu's items judged again:** `MenuBar.Open` pauses 300 ms after the first item shows. The app would have to say on the menu bar that the opening judgement is done.
2. **Reload Courses:** `CourseSettingsAutosaveUiTests`, 2 s. The app would have to say, on the trail or on the sidebar, that the courses were read again.
3. **The toolbar laid out after a resize:** `WindowMinimumUiTests.Settle`, 800 ms, used by nine classes. The app would have to say which width the toolbar was last laid out for.

## Not to replace

- **The input itself:** a held key or button, a pointer at rest or on its way (`HeldKeys`, `FixWithButtons`' glide, `AllBackups`' Ctrl+click, Alt held in `PreviewStartPage`, `MenuAccessKey`), and a tenth of a second between two presses that no check reads (`CourseSettingsAutosave`, `SectionSettings`, `MyProgressSettings`, `NewCourseClubBox`).
- **A look that something did NOT happen:** `AcceleratorUnderDialog`, `SidebarDeleteKey`, `QuestionDialogKeys`, `StopByKeyboard.AssertStillDeploying`, `ReturningToASectionMidDeploy`, `GettingReady`, `MenuBar`'s key under a dialog, opening a course writes nothing, `DeployedFolderServerTests`' "said once". Too short there is a check that proves less, never a false red.
- **Tab through a page that holds a web view** (`CoverageTab`, `PlanningTab`'s 30 presses): the web page need not say where the keyboard is.
- **The time between two looks** of a loop that waits for the thing (`DrivenApp`, `PageTables`, the first install's).

## #1096

Nothing to write: the audit, its fixes and `SharedStateScanTests` are in `dev` (3n-4, 3n-5, 1096-b). Owed were only its must-fail rows, never run.

## For the VM run

- `CopyAPageEndToEndUiTests` and `LaterClassesAtDeployUiTests` go first, cold: `TheRefusals` and `PublishPagesNeverAsks` were red on a first go only, and no message was kept.
- For any red KEEP the whole failure message with its line, `startup.log`, the activity trail, and which element had the keyboard, before the second go writes over them.
- `ClassDatesPresses.ReDateClassesComesUpAsClassDatesCloses` prints each refusal ("a dialog keeps its turn"). Two or more for the one dialog: wait on the closing dialog's own `Closed`, as `3n-waits.md` says.

## Joined to the later tree, 2026-12-31 (written, not built)

- `PressMenuBarItem` waits until the item is lit, so two callers that press a GREYED one no longer use it: `ReturningToASectionMidDeploy` (the end of its deploy would have lit it, and a second deploy begun) and `PageTables.OpenThePicker` (it opens the menu again until the item is lit).
- `ChangeLeftPartWayTable.AtTheSmallestWindow...` could not fail: a ContentDialog cuts off what is above its buttons, never the buttons. It now makes the same dialog taller, and asks that the list grows and that the likely cause under it was whole.
- `MenuAccessKey.AnEditItemActs...` types C or P once that letter is drawn. Its red ("Copy did not give the keyboard back") came in one go of two; by reading only.

## Seven window tests red at tree thirty-two, 2026-12-31 (written, not built)

- **A removal's band:** the test waits for the clock on the section's row before it removes, as the deploy was set behind the app's back; a red says whether Task Scheduler still holds the deploy.
- **Settings' Help button** is waited for until it is on screen: each pane is given a new one.
- **The new browser's page:** a stop clears what the pane last loaded (`ForgetWhatThePaneLoaded`, a test run only), so "loaded" is the new browser's own.
- **A look the tree refuses** (E_UNEXPECTED) in the assistant's remove question is asked again, and is never "gone". `CoverageTab` reads the trail through `MenuBar.Trail`, beside the app's own writing.
- **Two that were out of date:** the folders sheet's "Done" is read as text since #886; the Section menu's gaps round three ways, and its separators are read all the same.
