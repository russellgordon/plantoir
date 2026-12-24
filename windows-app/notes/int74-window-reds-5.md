# The reds of VM A's run at 9d2041618, read against tree fifteen (fba5fc08b)

Log: `vm-tools/runs/vma-int74-2026-12-24.txt`. Written, not built: nothing below was compiled or run. F fixed since, P product, T stale test, R race, ? not explained.

| Test | | Cause | What changed |
|---|---|---|---|
| UndoWriterScan.EveryWriterIsTheDoor… | F | the lists lacked the restore's new writes | 55116433e; the four counts match the log's |
| RestoreWholeCourse.EveryOtherWordingKey… | F | `sectionNeedsItsCourse` not named | a808cc268 |
| UndoFigureAddOns.ASecondPress… | R, likely | the test never made sure both offers were up | the second press waits for the first's offer; a red says which course was added to. Why one step was missing is not proven |
| DeployFolder.DeployIsGreyedForAFolderThatIsGone… | P | since #828 the pointer reaching Deploy has the leases looked at; every look redraws the page, which gave the tooltip again under the resting pointer | `SetTheTip`: the same words are not given again (Deploy and Preview) |
| WholeCourseRestore.ARestoreThatKept… | T | ruling 211 question 21 (#1163), `wording.joins`: the alert has Show in File Explorer beside OK | the button expected, its words from the contract |
| AcceleratorUnderDialog (two messages) | P suspected, and R | after the second window closed the main window's element was not available; once a look timed out | see below; the look is asked again; a Plantoir that ended is said |
| Autosave.ClosingOneWindow… web address | P suspected | nothing written once one of two windows closed; not the box (on 2026-12-23 it was the school's name) | see below; the message tells "ended" from "not written" and gives the log's end |
| Autosave.TheFooterUndoneBack… | ? | Ctrl+Z straight after the first write took nothing back | nothing fixed; the message says where the keyboard is and gives the log's end |
| Autosave.QuittingAfterAnUndo… | ? | a typed "b" never reached the box (also 2026-12-23) | the same message |
| Autosave.AWriteThatFails… | ? | Plantoir still open after 60 s | nothing |
| Autosave.AChangeIsInTheFile… | R | Undo pressed while still grey | left to #1139: its `PressMenuItem` waits for the item |
| WholeCourseRestore.TryAgain… | R | a look that timed out ended the test | asked again (`DrivenApp.Once`) |
| WholeCourseRestore.CheckAgain… | ? | the course not listed in 15 s | the message names the dialog on screen |
| MenuGreysUnderADialog | T | an account that is missing greys Deploy (#1129) | left to #1139, which rewrote it |
| CoverageTab.TheMapShows… | R | the arrow key went elsewhere | left to #1139, which waits for the keyboard. The class's other red was never named |
| Settings.TheAccountId… | R | Plantoir could not be brought in front of a window with no name | left to #1139 (`DrivenApp`); its branch does not change `BringToFront` |
| SectionAndClasses.TheClassesMenu… | R | a look at the menu bar's titles timed out | left to #1139 (`MenuBarUiTests`); its branch does not change `MenuBarTitles`, which needs `DrivenApp.Once` |

## Closing one of two windows (suspected, not proven)

Closing takes the window from the front, which has the Edit menu judged off its thread. `JudgeTheEditMenuAgain` then read `Content` with no look at `IsClosed`. It is `async void` and outside its `try`, so an exception there would end Plantoir, and a change still being written with it. That fits both reds, but no crash record was kept from the run. The guard is right either way; the two window tests decide.

## For the clerk

Unit: `DeployFolderTests`, `EditMenuWindowTests`, `EditMenuTakenBoxTests`, `DeployHeldElsewhereTests`, `UndoFigureAddOnsStepTests`, `UndoWriterScanTests`, `RestoreWholeCourseContractTests`.

Window: `DeployFolderUiTests`, `WholeCourseRestoreUiTests`, `AcceleratorUnderDialogUiTests` (three times), `CourseSettingsAutosaveUiTests` (`ClosingOneWindow…` and `TheFooterUndoneBack…` three times each; keep the whole message, and any crash record in the run's state folder). After #1139 is in: `MenuGreysUnderADialogUiTests`, `CoverageTabUiTests`, `SettingsUiTests`, `SectionAndClassesUiTests`.

Rows: `vm-tools/guest/reds5-mustfail.json`, 1 to 3 unit, 4 window.
