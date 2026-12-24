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
- A row under a folded heading, group or course is not in the list either, backups and archives included.

## The Human Interface Guidelines, read live 2026-12-24

- Lists and tables: a table for moving through a hierarchy "persistently highlights the selected row".
- Search fields: "If possible, start search immediately when a person types."; − is asked again after each letter.
- Keyboards: it says nothing of Return or Delete. "Respect standard keyboard shortcuts": F2 stays Rename's key and Return keeps the Finder's meaning.
- Sidebars: nothing on a filtered selection.

## For the Windows clerk

Unit classes: SidebarDeleteKeyContractTests SidebarRowInTheListTests ReferenceGroupRowTests SubjectMenusContractTests RemoveAndRestoreAskNothingTests AcceleratorDialogGateTests ReferenceInterfaceTests ReferenceGroupActionsTests SharedRuleContractTests

Window classes: ReferenceGroupsUiTests SidebarDeleteKeyUiTests SidebarNamesUiTests AcceleratorUnderDialogUiTests MenuBarReachUiTests ReferenceCourseUiTests

Watch for: F2 shown beside Rename Group… with a group selected and beside Rename otherwise, never on both; folding a course over its selected section greys − once the fold is done.

Must-fail rows: `vm-tools/guest/213-ab-mustfail.json` (Mac, 6) and `vm-tools/guest/213-ab-win-mustfail.json` (Windows, 8).

## Help

Nothing in the pages changed. The Help writer owes `reference-groups` one line each for 213.8 and 213.9 (packet 213-I).

## Proof

On this Mac, 2026-12-24, one held run: the six Mac rows put in together turned every new test red; the code put back, ten classes (107 tests) passed, the real window's Return and − among them. The whole suite and `verify.sh` were not run. No Windows code has met a compiler.
