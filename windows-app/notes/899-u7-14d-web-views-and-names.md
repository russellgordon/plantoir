# #899 u7-14d (Mac): typing in a web view keeps its own undo; the course shown after a move; the Edit menu's names

Started 20:54, hard stop 22:24 (2026-12-16). Base 23864989b (u7-19d's head). Scope: brief items 1, 2 and 5 (item 0 done on the base, item 3 is u7-14b, item 4 done).

## Item 1 (HIGH 1): measured first
In a real window (under `runs/SCREEN.lock`), a throwaway AppKit program with an `NSTextField` and a `WKWebView` holding a `<textarea>` and an `<input type=search>` (the code runner's text area and input box, the preview's search box), typed into with real key events posted to the process. Never committed as a test. What it showed, for both boxes:
- the window's first responder is the `WKWebView` itself (not a subview), and its `undoManager` is the window's;
- focused with nothing typed: cannot undo; after typing "abc": "Undo Typing"; after `undo:` sent down the chain (`NSApp.sendAction(undo:, to: nil)`, target the window): the box is empty and the items read "Undo" / "Redo Typing"; `redo:` puts it back;
- after the box loses focus inside the page, the web view stays first responder and still offers "Undo Typing" (the page's own undo, as Safari does).
Built: `EditUndoFocus.reading(firstResponder:sheetOrAlertIsOpen:)`: an editable `NSTextView` is typing (nothing to undo greys the item); inside a `WKWebView`, both items are the page's while its undo manager can undo or redo (any typing history: a second Command-Z after undoing the typing does nothing, the sweep of int31 item 1); with none at all they are the list's step, named (the review's MEDIUM 1: a preview or plan clicked to read no longer greys Edit > Undo). Measured again: the first letter typed posts `NSUndoManagerDidCloseUndoGroup` once, so the menu redraws while the web view keeps the focus. Undo-manager notifications (group closed, undo, redo) are focus points, since web typing posts no text notification.

## Item 2
- LOW 6: `UndoMenuJudgedAnswer.courseAfterTheMove`: after Undo Rename Course the old code, after Redo the new; after Undo New Course (or Redo Remove Course) none. `showTheCourse` reads the window's courses again first, selects the course as it is now called, and when it is gone clears a selection that named it (a selection on another course stays).
- LOW 8: proved real for the web view (focus leaves it with no text notification) and closed for every case: each window's `firstResponder` is watched by KVO from the first time it becomes key, so any focus change redraws the items.

## Item 5: Round 20, all of it (`contracts/` changed: both gates owed)
Every action key named letter for letter; only `changeSetting` stays plain. One section from a backup: "Undo Restore from Backup" (no count). Every name with Class or Classes follows the course's own `class_noun` (Add Meeting, Add Meetings, Re-date Meetings, Show Today's Meeting...), read from its `course_config.json` when judged, as the commands themselves do (`SubjectMenuLayout`); Round 27 says "as everywhere". Round 27 number 1's "Undo Restore Section": the assistant window's Restore Section N makes no step today, so left. Windows: `undo.menuTitleCases` is already held by action key in `NamedGapLedger.cs`; new rows reuse held keys, so no ledger change.

## Parked
- none

## Set aside
- A web view first responder after its box lost focus still offers the page's own "Undo Typing", so Command-Z then undoes the page's typing, not the list's step: the web view's own behaviour, as in Safari; the teacher clicks elsewhere to reach the list.
- The code box focused, nothing typed, Command-Z: takes the list's named step (named in the menu), which Redo puts back.
