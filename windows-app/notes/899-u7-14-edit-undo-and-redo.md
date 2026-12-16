# #899 u7-14 (U7g, #989, Mac): Edit ▸ Undo and Edit ▸ Redo for the one list

Writer started 04:19 on 2026-12-16; hard stop 05:25 (director's prompt).
Branch `issue/899-u7-14-edit-undo-and-redo`, from `origin/issue/899-u7-19-rename-records-live` (b450c52be) with `origin/issue/899-u7-10c-rows` merged in first.

## HIG, read live on 2026-12-16 (developer.apple.com, the pages' own JSON)

- Undo and redo: "Place undo and redo commands in the Edit menu and support the standard keyboard shortcuts. Mac users expect to find undo and redo at the top of the Edit menu; they also expect to use Command–Z and Shift–Command–Z to perform undo and redo, respectively."
- Undo and redo: "If you provide undo and redo menu items, you can modify the menu item labels to identify the result. For example, a document-based app might use menu item labels like Undo Typing or Redo Bold."
- Undo and redo: "Show the results of an undo or redo. ... it's crucial to highlight the result of each undo and redo to keep people from thinking that the action had no effect" (why the step's course is shown afterwards, ruling 11).
- The menu bar, Edit menu: "Undo: Reverses the effect of the previous user operation." "For a text entry operation, you might append the word Typing to give Undo Typing." "Redo: Reverses the effect of the previous Undo operation."
- The menu bar: "Keeping menu items visible helps people learn what actions your app supports, even if they're unavailable in the current context. If a menu bar item isn't actionable, disable the action instead of hiding it from the menu." (greyed, never hidden, in a sheet).
- Alerts: "Write a title that clearly and succinctly describes the situation." "avoid overly long titles that wrap to more than two lines." (the one sentence said, `undoScheduleStartsAtTheNextLogin`, is three sentences: its first is the alert's title, the rest its message; no new words).

## Premise check (re-done at this base)

- No `.undoRedo` command group existed: true. Replaced only in live mode (`EditUndoCommands`, `EditUndoMode.isLive`, the one seam; `forTheApp()` gives nil with the switch off, so the Edit menu is the system's own exactly as today: `testWithTheSwitchOffTheEditMenuIsAsToday`).
- `undoNewestAndRederive` / `redoNewestAndRederive`: the product path is now `UndoLeaseTaking.move` (u7-12, u7-10c), which judges, takes the lease and calls them; the menu calls that. Changed from the brief.
- `UndoOutcome`: as described. The words: only `AssistWording.undoScheduleStartsAtTheNextLogin` exists. `undo.wording` has no sentence for a refused Undo or Redo (ruling 13, 20, 22), for another change under way on the Undo itself, for the list unavailable, or for a rollover left apart (2026-11-19 ruling 3, "the section stays on its new website"). PARKED below; nothing written.
- Section ▸ Undo Last Change and Undo Getting Ready: untouched.
- Help: `help/menu-paths.json` (`editUndo`, `editRedo`, system) and `help/system-menus.json`. No page uses the ids yet: F's `--release` refuses an unused id, so u7-21's help pass must use them.

## Built

- `mac-app/QuartzTeachers/App/EditUndoCommands.swift`: the items (⌘Z, ⇧⌘Z, visible Buttons in `CommandGroup(replacing: .undoRedo)`; no hidden key catcher), titled and greyed from u7-13's `UndoMenuState.answers`; while a text field (an editable `NSTextView`, the field editor included) has focus, the field's own title ("Undo Typing") and `undo:`/`redo:` down the responder chain, greyed plain when it has nothing to undo, never the step; while a sheet or alert is open, the list's items greyed plain. Chosen: judged again, `UndoLeaseTaking.move` off the main actor, the step's course shown once (its window to the front, the course selected), `undoScheduleStartsAtTheNextLogin` said once, the menu refreshed. "For u7-15" call point for `afterUndoMove`, no call.
- Focus is not observed, so the items are told to draw again at focus points: text begins, ends or changes editing, a window becomes or resigns key, a sheet begins or ends, a menu begins tracking. No timer, no polling.

## Rider 2

1. LOW 2: contract `menuAnswerCasesHow` and `Reason899U7_13` say the " (CODE)" is decided when the menu reads.
2. LOW 3: one rule. `UndoMenuFront` carries the front window's folder as `FolderIdentity.canonicalPath` spells it (`UndoMenuFront.canonicalFolderPath`, called by `WorkspaceModel.workspaceURL`'s didSet once per folder); the step's path is canonicalised when judged, off the main actor; the id-based and the second path-based comparison are gone, and the contract cases run the app's rule from a spelling that is not the disk's.
3. LOW 1's test: OWED. Killed at "the second move" (before the commit), the window does not list ICS3U before recovery, so no unsaved edit can be made to it there; and the helper's backup carries the same settings as the course, so recovery's keys and the teacher's could not be told apart. Needs a fixture whose backup differs in settings, and a kill point where the course is listed (perhaps "record done").
4. LOW 4: `NSWindow.willCloseNotification` is a refresh point; `answersShown` (observed, read by `answers`) is bumped at every answer, so a menu reading `answers` draws again even when the judged value is equal (`testClosingAWindowRedrawsTheMenu`, by `withObservationTracking`). The items also draw again when a menu begins tracking.
- The head step's full check at every activation on a large course: NOT measured (owed).

## For documentation 12 (Windows)

Ctrl+Z / Ctrl+Y on Windows (Ctrl+Shift+Z too where the platform offers it); a focused text box keeps its own undo; while a dialog is open the app-wide items are greyed. New contract cases: none on this branch (the rule changes are text in `menuAnswerCasesHow` and `Reason899U7_13`).

## Parked (questions for Russell, no words written)

- What Plantoir says after an Undo or Redo is refused (a page changed by hand, missing content: rulings 13, 20, 22), after "another change is under way", after "the list could not be read", and after a rollover's Undo that leaves a section on its new website (2026-11-19 ruling 3). None of these sentences is in the contract; the menu says nothing for them today.

## Set aside

- None. (Checked: no editable web content in the app, `git grep contenteditable` finds nothing; the one `TextEditor`, the footer editor, is an `NSTextView`. Which fields really have focus in the main window and the sheets is still to be measured in a real window, with the UI class.)

## Owed (u7-14b)

- `EditUndoMenuUiTests`, not written: a DEBUG launch seam beside `UndoUITestSeam` (`--ui-test-undo-live`, with `--state-dir`: `EditUndoMode.isLiveForATest = true`, `JournaledStep.modeOverride = .live`, and the app's `editUndo` model made in `init` AFTER the seam, not as the property's initial value, which runs before it); then Publish Pages and Edit ▸ "Undo Publish Pages" puts the page back; ⌘Z in a sheet's text field undoes typing and leaves the step; the course's folder unreachable, "Undo" greyed plain; and the real-window measurement of which fields have focus in the main window and the sheets. Under `vm-tools/runs/SCREEN.lock`.
- LOW 1's test (above) and the activation-cost measurement (above).

## Runs

- Rider 2: 13 classes (UndoMenuAnswerTests and the source readers of the files changed, BackupTests among them) passed; UndoLaunchRecoveryTests failed only on the LOW 1 test, since removed.
- Tests first: EditUndoCommandsTests red in a real build, 6 of 8 tests, 12 failures, each for the missing behaviour.
- After: 20 of 20 classes passed (EditUndoCommandsTests, UndoMenuAnswerTests, MenuBarTreeTests, SubjectMenusHIGTests and the source-scanning classes). Debug app rebuilt, `Plantoir.debug.dylib` 04:33, not launched.
- Gates owed: both (contracts/ changed: text only).
