INVARIANT: the keyboard and the − button treat a selected group as they treat a selected course, but only while the selected row is one the list is showing; whatever cannot act is grey, and the Mac and Windows answer every case alike.

# 213-A and 213-B: a selected group's keys, and a row the filter hides (#1014, #1164)

Branch `issue/213-ab-group-keys`, from `int/73-fourteenth-window`. Rulings 213.8, 213.9, 213.10. Contract, Mac, and Windows (**written, not built**).

| Ruling | What | Mac | Windows |
|---|---|---|---|
| 213.8 | Return (F2 on Windows) on a selected group opens Rename Group, through Rename Group…'s own rule. Nothing on a school year's own group. | `SubjectMenuRules.returnKeyItem`, `SidebarView.beginRenamingFromTheKeyboard`. Tests: `SidebarMinusButtonTests.testReturnRunsTheItemTheContractNames`, `SidebarRowInTheListTests.testReturnRenamesAndTheRealMinusButtonRemovesAGroup` | `SidebarDeleteKey.RenameKeyItem`; `MainWindow.Menus.cs` moves F2 between Rename and Rename Group…, as it moves Ctrl+Shift+O, so the menu shows it. Tests: `SidebarDeleteKeyContractTests`, `SidebarRowInTheListTests.F2MovesToRenameGroupWhileAGroupIsSelected` |
| 213.9 | − removes a selected group as the menu does; its help is the ruled sentence. | `SubjectMenuRules.minusButtonItem`, `SidebarView`. Tests: `SidebarMinusButtonTests`, the real button in `SidebarRowInTheListTests` | `SidebarDeleteKey.MinusButtonItem`, `SidebarPane.xaml` (tooltip and accessible name). Tests: `SidebarDeleteKeyContractTests` |
| 213.10 | − and Delete act only on a row in the list. The course stays open and the menus still act. | `Models/SidebarRowInTheList.swift`, `SidebarView.deleteCommand` (nil dims Edit ▸ Delete). Tests: `SidebarRowInTheListTests` | `SidebarTreePath.InTheList`, `SidebarPane.RowInTheList`, asked by −, Delete and the highlight. Tests: `SidebarRowInTheListTests` |

Contract: `shared-rules.json` → `sidebarDeleteKey`: `minusButton` (7 cases), `renameKey` (10), `rowInTheList` (24, with the working folder they run on).

## Readings

- Return is the list's key on the Mac, so on a course the filter hides it does nothing: a course is renamed in its row. F2 on Windows is the menu item's own key, so it acts wherever that item acts, a hidden course included.
- **Rename on a course the filter hides** (review M1). On the Mac, Course ▸ Rename set the edit going in a row that was not there. It now clears the Filter box first (`WorkspaceModel.beginRenamingSelectedCourse`), and the row comes back with its field. Windows opened its dialog and worked, but left the course hidden; `OpenRenameCourseDialog` now clears the box too. Ruling 217.11 says so.
- Windows: a fold asks for one ruling of the menus (`_foldRuling`, a `RedrawOnce`), however many rows opened.
- A row under a folded heading, group or course is not in the list either, backups and archives included.

## The Human Interface Guidelines, read live 2026-12-24

- Lists and tables: a table for moving through a hierarchy "persistently highlights the selected row".
- Search fields: "If possible, start search immediately when a person types."; − is asked again after each letter.
- Keyboards: it says nothing of Return or Delete. "Respect standard keyboard shortcuts": F2 stays Rename's key and Return keeps the Finder's meaning.
- Sidebars: nothing on a filtered selection.

## For the Windows clerk

Unit classes: SidebarDeleteKeyContractTests SidebarRowInTheListTests ReferenceGroupRowTests SubjectMenusContractTests RemoveAndRestoreAskNothingTests AcceleratorDialogGateTests ReferenceInterfaceTests ReferenceGroupActionsTests SharedRuleContractTests

With the four edits others owed this branch (#1165, #1172, #1022, #884): the classes their own notes name (`win-window-reds-4.md`, `1172-words-and-late-deploy.md`, `3n-waits.md`, `884-copilot.md`).

Window classes: ReferenceGroupsUiTests SidebarDeleteKeyUiTests SidebarNamesUiTests AcceleratorUnderDialogUiTests MenuBarReachUiTests ReferenceCourseUiTests

Watch for: in a window that opened on the folder picker, both courses' sections showing once a folder is chosen; the filter clearing behind the rename dialog, with the dialog's box keeping the keyboard; F2 shown beside Rename Group… with a group selected and beside Rename otherwise, never on both; folding a course over its selected section greys − once the fold is done.

Must-fail rows: `vm-tools/guest/213-ab-mustfail.json` (Mac, 8) and `vm-tools/guest/213-ab-win-mustfail.json` (Windows, 10).

## Help

`reference-groups` says 213.8 and 213.9 in the review's words; their two lines in `help/MOVING.md` are gone.

## Proof

On this Mac, 2026-12-24, one held run: the six Mac rows put in together turned every new test red; the code put back, ten classes (54 tests) passed, the real window's Return and − among them. The whole suite and `verify.sh` were not run. No Windows code has met a compiler.

The review's fixes, same day: with all eight Mac rows in, the rename, − and contract tests went red. The first rename test, which renamed twice in one test, failed 2 of 8 repeats: its second field, opened the moment the first went, did not take the keyboard. It is two tests now, each on a fresh folder.

`testTheRealDeleteKeyWaitsForTheRow` presses the real key and pins what the teacher sees, but it stays green with our guard taken out: with no row highlighted, the list sends no Delete at all. The guard, and the nil that dims Edit ▸ Delete, are pinned by source in `SidebarDeleteKeyTests.testTheSidebarRunsTheMenuItem`.

**Owed on the Mac:** `SidebarRowInTheListTests` whole, on a Mac whose keyboard is free (it drives the window). On the second Mac at 40956a26d both rename tests passed, once, and the Delete test failed: its second press came before the command was live. It now waits for the key window and a live −, and has not been run since. At the merged head (72bae3ea7) only the classes that need no window were run: 14 tests, 0 failures.
