# #899 Win-32: each Settings choice is one step (Windows copy of the mac's U4d-7b, first half)

Base: Win-31's head f54050515 (`day16/win-line`). Started 22:38, hard stop 00:08. Brief edited by W2 of `2026-12-16-undo-per-folder-ORDER.md`: the step joins the frontmost folder. Shadow struck (Round 25): no shadow test, row or sentence.

## What landed

- `AppSettings.ChangeAsAStep(member, before, after)` (private): the one writer of the six choices. ONE step, action `changeSetting`, maker `sheet`, of one `external` op `preference:<member>`. With a folder window in front it is `UndoActionStep.WithNoCourse(folder)` (begin carries `workingFolder`, no course, section or holds); with none, Win-31's `WithNoWorkingFolder`. Windows has one list until W1, so the step lands there carrying the folder.
- Through it: `ChangePreviewOpensAt` (now returns bool), `ChangeObsidianFigureAddOns`, `ChangeAssistantModelChoice` and `ChangeAssistantAsksBeforeChanging` (new), and `ChangeAsksBeforeStopping` (both questions). No `Save()` for these any more: the step's own set writes the one member into `settings.json` (`UndoAppSettingsPlaces`, the store) and into the running copy.
- The store: `%LOCALAPPDATA%\Plantoir\settings.json`, read by `UndoAppSettingsPlaces`, named `preference:<member>` by the member as `AppSettings` spells it (`PreviewOpensAt`, not the mac's `previewOpensAt`). `AppSettings.SettingsStepMembers` maps the contract's seven keys to the members.
- Following the store: after `UndoAppSettingsPlaces.Write` gives the running copy the member, it calls `AppSettings.FollowTheStore(member)`, which gives the change notice (`PreviewOpensAtChanged`, `StopQuestionSettingChanged`, `CloudflareAccountIdChanged`). It makes no step. While a Settings step is being made on this thread (`t_makingAStep`) it gives none: the Change method gives the notice once, to its own copy's listeners, as before.
- Tests that call a Change method on a plain `new AppSettings()` (`StopQuestionsContractTests`) now record a step on this process's list and write the one member to `AppSettings.DefaultPath`, where `Save()` wrote the whole file before. For the director: the same machine state, plus the list.
- The app: `App.OnLaunched` sets `AppSettings.Current = App.Settings`. Before this they were two copies, and an Undo's set went to a copy no window showed, which the next `Save()` would have written over. `MainWindow.InFrontAt` is stamped on each activation; `App.FrontmostWorkingFolder` asks `AppSettings.FolderInFront`, the newest window that is not closed with a folder Ready. Settings is not a `MainWindow`, so with Settings in front the window behind it counts.
- Panes: a refused step (`IOException`: the list held, a disk that will not take it) returns false and changes nothing. Each pane then shows the stored value again: Preview's radio buttons, the Obsidian check box (with a guard so putting it back is not a choice), the Assistant switch and the model radio buttons, and the Deploying stop boxes. The door writes its own trail line for a list that failed. A list held by another change is refused with no line, as Win-36's actions are.

## Old path, kept or dropped (rule 1)

- Preview: store write (now the step), `PreviewOpensAtChanged` (now from the set), trail line `PreviewStartPageChosenInSettings`: all kept.
- Obsidian toggle: store write (step), trail line `ObsidianAddOnsSettingChanged` only on a change: kept. No offer is started from the toggle today.
- Assistant switch: store write (step), trail line `AssistantConfirmationChanged`, `UpdateUI()`: kept. Its trail line is now written only when the value changed (before, every Toggled wrote it).
- Model choice: store write (step), trail line `AssistantModelChosen`, `UpdateUI()`: kept.
- Stop questions: store write (step), `StopQuestionSettingChanged` (from the set), trail line from `StopQuestionWording.SetAsked`: kept. The question's own "Don't ask again" goes through the same `ChangeAsksBeforeStopping`, so it is a step too (Win-33 tests it as an outside caller).
- Left for Win-33: the Account ID (`ChangeCloudflareAccountId` still saves on each letter), the `ObsidianFigureAddOnsAnswer` setter used by the offer (`ObsidianWorld`, still `Save()`), and "Add Them" riding the add-ons pass.

## Tests

`UndoSettingsStepTests` (9): each of the six choices is one step of its member, before and after as stored; a choice joins the frontmost window's folder; the folder in front is the newest window with a folder; a value already stored makes no step; Undo and Redo show in the settings object, give the notice, and make no step; the contract table's seven keys are Windows' and none is off the list; the off-the-list members make no step; the stored spelling is today's `Save()` spelling (text and boolean); a refused step leaves the stored value shown.

Tests first 216c30029 (the API as stubs with the old writes, so it compiles), seen red in VM B: 5 of 9 failed (no step recorded: `EachChoice...`, `AChoiceJoins...`, `UndoAndRedo...`; the refused step reported as a change; the value not in the step's store).

At the head 41b7d33e3, VM B, once (`vm-tools/guest/899-win-32-classes.ps1`, 92 classes: `UndoSettingsStepTests`, `UndoStepWithNoFolderTests`, `UndoOpKindsContractTests`, `UndoWriterScanTests`, every class `git grep -l AppSettings` finds, and every class that reads the source of a file changed here): 1194 of 1194 passed. The run before the fix failed 2 in `StopQuestionsContractTests` (it reads the pane's `SetAsked` calls as written; the notice on a plain `AppSettings`): fixed. A first run hung in the test build's MSBuild nodes and was killed; the script now builds the tests on one node first.

## Must-fail rows

`windows-app/notes/899-win-32-mustfail.json`, 6 rows, each `old` once at the head (checked by script). Not run by me.

## Set aside

- Two Settings windows changing one choice in the same instant (Settings is one window on Windows). Support log: the door's refusal, no line of ours.
- A stored value no member type can carry (a hand-edited `settings.json`): `Load` already falls back to defaults for the whole file. Support log: none.
- `plantoir-mcp.exe` changing `settings.json` between the copy's read and the step: the door refuses "changed since", the pane shows this copy's value, not the file's. Support log: none (no line is written for a refusal).
- An open Settings pane during an Undo: Windows has no Edit ▸ Undo yet (W11, HELD), so only the notices are wired. The Preview and Deploying panes follow them; the Assistant and Obsidian panes show the stored value when next opened. That is for the Edit ▸ Undo piece (W3).

## Parked

None.
