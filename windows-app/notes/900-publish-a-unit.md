**Invariant: in Publish Pages… and Hide Pages… a teacher ticks or clears a whole unit or folder by the box beside its name, with the Mac's groups, order, words, states, keys and result.**

# #900: publish or hide a whole unit (Windows half)

Branch `issue/900-publish-a-unit-windows`, from `int/74-fifteenth-window` e5e57cebd. Started 13:59, 2026-12-24, hard stop 15:49. **Written, not built**: no .NET on the machine it was written on.

## What is where

- `Plantoir.Core/Models/PageTickTree.cs`: the rule, from `PageTickTree.swift`.
- `Plantoir.Core/Models/PageTickChoice.cs`: what one dialog has ticked, open and searched for (the Mac's sheet model).
- `AssistWorkspace.PagesToTick`: the pages offered and every class of the section, each file read once and none planned. On the window's thread, as the Mac reads its pages.
- `Views/GroupTickBox.cs`: the three-state box and the chevron. `Views/TickTable.cs`, `TickRow.cs`: rows of a tree. `Views/SectionVerbDialog.cs`: `BuildChecklist`.
- Help: `help/controls.json` names the two groups by the constants in `AssistWording.Menu.cs`, which the dialog draws.

## Differs from the Mac's note

- The box: `OnToggle` is replaced, not `Click` handled. Every press, a screen reader's too, comes to `OnToggle` once, before `Click`; replacing it means the mixed state is never drawn by WinUI's own cycle.
- The line about ticks the search hides takes one row from the table, so the dialog keeps its height, which is Windows' standing rule for this dialog.
- Right on an open group goes to its first row, and Left on a page to its group, as in File Explorer.

Microsoft's pages read live on 2026-12-24: Tree view (chevron right and down; a parent's box is indeterminate when some children are selected) and Check box (use indeterminate for a group; never let a person set it directly). File Explorer's keys are from memory.

## For the clerk

1. Build the app and the tests.
2. `PageTickTreeTests`, `ContractTests`, `ClubNounTests`, `SectionVerbsTests`, `ClassPlanningContractTests`, `PageTablesTests`, `SectionProblemsSourceTests`, `ClassesDatedLaterAtDeployTests`, `SaveThatStoppedTests`, `BackupStoppedTests`, `RefusedEntryTests`, `DialogTitleScanTests`, `QuestionDialogScanTests`, `UndoWriterScanTests`, `FontSizeFloorScanTests`, `SameWordsAsTheMacTests`.
3. In the window: `PublishAUnitUiTests` (new, 3), `PageTablesUiTests`, `PlanTableUiTests`, `SectionVerbsUiTests`, `LaterClassesAtDeployUiTests`, `RealTrailUntouchedUiTests`.
4. `vm-tools/guest/900-win-mustfail.json`: 16 rows; 10 to 12 need the window. `777-win-mustfail.json`'s rows on `TickRow.cs` name lines this replaced; row 16 here stands in for them.

`PublishAUnitUiTests` presses with a real pointer through `DrivenApp.MiddleOf`'s guard, aimed at the square. The `RealPress` helper is on `issue/219-no-icon-on-windows`, not on this tree; move the one method `PressTheSquare` to it when both are in.

## Not measured

- Whether `DefaultCheckBoxStyle` and `DefaultButtonStyle` are found for the derived controls (a plain look, never a broken one, if not).
- Narrator by ear: a group's name, then checked, partially checked or not checked, then its count.
- The dialog's height with the extra line at larger text sizes, where the line may wrap.
