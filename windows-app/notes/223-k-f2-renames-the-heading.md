# 223-K: F2 renames the selected success criteria heading (ruling 223.17)

Written, not built. Branch `fix/win-f2-renames-the-heading`, from `int/74-fifteenth-window` at d01b11612.

## Premise check

- `MyProgressSettingsView.ListKeyDown` hears Delete only, and 222-C's `SpendF2` is not on this list: F2 went on to the Course menu and opened Rename for the course. Holds.
- 222-C is in the tree. No sentence was needed: the menu shows "F2" beside "Rename", as ruled.

## What changed

- `Views/MyProgressSettingsView.cs`: F2 is taken on its way down (`PreviewKeyDown`, as 222-C found necessary) and marked handled before anything is asked. One heading selected: its row opens for typing. None or several selected, the placeholders, the list switched off, + and -, and a row being typed in: nothing.
- A marked row is open already, so F2 gives its box the keyboard. By `Rename` a new marked row would have opened the other heading of that name.
- A heading's open menu hears F2 itself (`HearKeysIn`). It opens the heading the menu is for, once the menu's `Closed` has come; before that the menu could take the keyboard back from the new box. The menu for several rows has no Rename, and F2 there does nothing.
- `Views/FormBuilders.cs`: `SpendF2` and `HearKeysIn` are `internal` now. Nothing else there.
- The switch above the list is not in the list: F2 there is still the Course menu's (222.10, "Everywhere else").

## For the clerk

- Build the app, Plantoir.Tests and Plantoir.UiTests.
- `ListTablesSourceTests`, `SameWordsAsTheMacTests`, `RefusedEntryTests`, `SettingsAutosaveTests`, `AcceleratorDialogGateTests`, `HarnessSourceRuleTests`.
- In the window: `MyProgressSettingsUiTests`, `FolderListF2UiTests`.
- Must-fail rows: `vm-tools/guest/223-k-mustfail.json` (1 to 8 by source, 9 and 10 in the window).
