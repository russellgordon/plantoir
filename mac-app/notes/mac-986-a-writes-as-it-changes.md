# Mac #986 a: a finished change in Course Settings is written at once

Started 23:45 on 2026-12-22; hard stop 01:45. Base `origin/dev` 14e36f706. Contract commit b8b344c43, pushed first.

## HIG, read live 2026-12-22
- File management: "In general, avoid making people take an explicit action to save their work. Instead, automatically perform periodic saves while they're editing and when they close a file or switch to another app."
- Undo and redo: "Let people undo multiple times. People generally expect to undo every action they've performed since taking a logical step like opening a document or saving their work."
- Text fields: "The appropriate time to check the data depends on the context: when entering an email address, it's best to validate when people switch to another field".
- Alerts: "You need to help people quickly understand the situation, so be complete and specific, without being verbose." OK is the ruled button.

## How it works
- `Models/SettingsAutosave.swift` is the one writer. The form has ONE observer (`onChange` of the whole of `values`); it works out which top-level settings changed since it last looked, so one action is one step whatever it touches.
- A typed setting is left out while its field has the keyboard; other settings changed meanwhile are still written. `writtenWhenTheEditEnds(key)` is the one modifier typed fields carry. The emoji field needs none: its value is always one whole emoji.
- Each change is kept on its own and written when the write before it ended. The write is still `writeAsOneStepOffTheMainActor`, given `only:` the one change.
- During a rename, a restore or an Undo of the same course a change waits for that to end (observed, not timed), then is written as the form has it then.
- A failure is tried once more at once, then `couldNotBeSaved` raises the alert. The change stays on screen and the next write carries it; Return in that field tries it again.
- The page keeps the autosave (`CourseSettingsSession`), so a field left by going to Planning is still written.
- The trail's `settings saved` line gains "; changed: <keys>".
- `holdingProblem` in the form is nil: nothing is held back. `SaveEnablement` and `whatEnablesSave` go with Save itself (986-b).
- The Save button keeps its own failure sentence beside it until 986-b takes it away.

## Tests
- `SettingsAutosaveTests` (13), seen red in two halves by switching off the autosave's entry points: the typed half, then the rest. The no-change test is green either way by its nature, and the contract-words test was never red.
- Two real-window tests in `SaveEnablesTests` asserted what #986 replaces (Save enabled after a toggle; a destination edit held back). They now assert the change is in the file.
- Green: the 14 settings, Undo and wording classes beside it, and `CourseDetailTab`/`PlanningTabTests`.

## Not done, set aside
- Choose… for the deploy folder, pressed while the typed folder field beside it has the keyboard, is written when that field is left. The typed field goes with the chooser-only piece.

## Fixes after the review (started 00:06 on 2026-12-23, hard stop 01:06)
- H1: `CourseSettingsSession` makes a new autosave when the page shows a different `Course` object (every Undo and Redo reads the courses again). A field that kept the keyboard is handed over; the earlier autosave finishes what it holds. The form also looks once as it appears.
- M1: adding a folder is one `addFolder` step: the folder's tree and the settings members together. `Change.folders` carries the folder; Add's spinner and notice wait for that write. If it fails, the next write carries both.
- M2: a finished change never creates a missing settings file (`planWrite(onlyIfItIsThere:)`); it counts as a failed write.
- LOW 1: one window test types into all six fields of the real form. LOW 2: the offer names only the change that stopped, and Put It Back keeps what is being typed. LOW 3: nothing is written behind that offer. LOW 7, LOW 8 done.
- Left: LOW 4 and LOW 5 (986-b), LOW 6 (986-e).
- The contract is unchanged. `undo-action-steps.json` and `undo-traces.json` still record `addFolder` as its `createTree` alone; the step from Add's press now also holds `editJSON` members.
- Seen red: every new test, each before its fix or with the fix taken out.
