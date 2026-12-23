# Windows #986 a: a finished change in Course Settings is written at once

Started 00:02 on 2026-12-23; hard stop 02:02. Branch `issue/986-a-writes-as-it-changes-win`, one commit on the Mac's fd72e04a1, whose contract records Add folder as one step. The Mac decided the cases, and its review (H1, M1, M2) was built in from the start.

## Guidance, read live 2026-12-23
- Apple, File management: "avoid making people take an explicit action to save their work. Instead, automatically perform periodic saves while they're editing and when they close a file or switch to another app."
- Apple, Undo and redo: "People generally expect to undo every action they've performed since taking a logical step".
- Windows, Guidelines for app settings: "When a user changes a setting, the app should immediately reflect the change — don't require a confirmation button."

## How it works
- `Plantoir.Core/Models/SettingsAutosave.cs` is the one writer. `MarkChanged()` in `CourseSettingsView` is the one place a change is noticed. What changed is worked out against the file as last read or written, plus what is being written and what waits, so an Undo under the page leaves nothing stale (H1).
- A typed setting waits while its field has the keyboard (`FollowTypedField`, `FollowTheEdit`); Enter or leaving it ends the edit; the footer also after two seconds.
- `CourseConfiguration.WriteOneChangeAsync` reads, plans and makes one step off the window's thread, then changes the copy on it.
- Adding a folder is one `addFolder` step: the folder and the list's change (M1).
- A settings file that is gone is never made again (M2): a failed write.
- A rename, restore or Undo of the course is waited for by its own notice (`CourseActivity.UntilNothingElseChangesTheCourse`).
- The page going away, the window losing the front, and a window closing end the edit under way; a quit waits for the write (`AskBeforeQuittingThroughWork`, with the Settings wait it already had). This is the Windows part of 986-c.
- Course Settings and Undo redraw the whole form here. The redraw gives the keyboard and the caret back to the typed field that had them.

## Tests
- `SettingsAutosaveTests` (16): 12 seen red with the writer switched off; the other four are source scans and the no-change test.
- `CourseSettingsAutosaveUiTests` (1, opt-in, real window): a switch, Undo and the switch again, Enter, leaving a field, closing mid-edit. Passed in the VM.
- `UndoActionStepsOnWindowsTests` and the traces run Course Settings' own Add for `addFolder`, on the recorded settings file.
- Must-fail rows: `vm-tools/guest/win-986-a-mustfail.json` (16), not run by the writer.

## For 986-b
- Save, Revert, the menu items, `SettingsSaveState`, `settings save held back` (its call can no longer be reached) and the unsaved-settings sentences are still there, as on the Mac: the contract still names them.
- These opt-in window tests press Save or read whether it is enabled, and go with it: `CourseSettingsSaveUiTests`, `PrintablePagesUiTests`, `MarksPoolRemovalUiTests`, `SettingsUiTests.CourseSettingsSaveFollowsTheIdTypedInSettings`, `RenameFolderBusyUiTests`, `RenameFolderCancelUiTests`, `RenameFolderWindowCloseUiTests`, `RenameFolderUnderWayUiTests`.

## Undo's bytes
Undo gives the file back byte for byte when the member it puts back was spelled as the member rule spells it (compact). A list spelled over several lines comes back on one line, as every settings step already does.

## After the review (2026-12-23, started 00:38, hard stop 01:48)
- H1: a value a write could not keep is forgotten as soon as the setting is changed, so the same choice made again is written; a folder being tried again is planned once, and not at all when its name has left the list.
- M1: the write that stopped ends only when Put It Back or Not Now is chosen (or the window closes), so nothing is written behind the question. Put It Back takes back only what the stopped change held; what waited is written next. The Mac keeps only the setting being typed; here the alert itself ends the edit, so everything else changed meanwhile stays.
- M2: a field is written on leaving only when something was typed in it in this window (`TypedText`), the emoji field too.
- Lows done: 1, 2, 3 (Save's and Revert's own redraws go with 986-b), 5, 7, 8.
- Lows left: 4 (an alert behind another open dialog: needs a real-window proof of WinUI's Closed order) and 6 (a rider, as the review says).
- Left: the other window's page does not redraw when its copy is read again, as before this branch; it writes nothing stale.
- As on the Mac, Enter on a value left with Not Now does not try it again; changing it does.

## Set aside
- Right-clicking in a typed field may count as leaving it.
- Undo chosen while a write is under way.
- Two fields of one setting (the website addresses) wait for each other.
- A write that fails after the page is gone shows no alert, only a line in the support log.
