# W8b-20b1: a close that goes ahead halts what only plans and waits only for a swap (#899, Windows #949)

Base: `origin/issue/899-w8b-20a2-cancel-halts-a-planning-rename` (724595a75; `origin/dev` already in it). Tests-first commit: 77483a2f6 (compiles; stubs that halt nothing and wait for nothing). Code: c1f55f2db.

## Built

- `FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(QuitGoingAhead quit, bool sessionIsEnding)` (Core): THE close's decision, as the mac's `AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans`. Only when `quit.HasGoneAhead`: every run in `RunsUnderWay()` is halted through 20a2's one halt `HaltIfStillPlanning()` (a swap begun refuses it and carries on), then answers whether a swap is under way (`CourseActivity.AnyFolderRenameSwapIsUnderWay()`) and the session is not ending.
- `CourseActivity.WhenEveryFolderRenameSwapEnds()`: a `TaskCompletionSource` completed, outside the gate, by the claim's end (`EndFolderRename`, and `Reset`) that leaves no swapping claim; already complete when none swaps (the mac's `waitForEveryFolderRenameSwap`). No poll, no timer.
- `MainWindow.AskBeforeQuittingThroughWork`: right after `pass.GoAhead()`, with nothing between, `bool waitsForSwaps = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(QuitGoingAhead.Shared, SessionEnding.IsEnding)`. If neither the copy nor a swap waits, the close goes through. Otherwise `args.Cancel = true` before any await; the tools copy's wait as before (only when it waits), then the swap's wait (`_waitingForSwaps`, awaiting the event), then the copy's existing tail (`HandOnToTheNextPass` if the close still quits, `Close()`). Copy first, then swaps: the mac's `waitForWorkUnderWay` order. The swap's wait shows nothing new: the rename's own sheet keeps its ring (19b3).
- Second close: `if (_waitingForCopies || _waitingForSwaps) { args.Cancel = true; pass.NotAQuit(); return; }`, before the question: it asks nothing and leaves the first close to finish (the mac's `answerWhileAQuitGoesAhead`, `.terminateLater`).
- **What the caller added (20a2's parked question):** a teacher leaves a planning rename by closing the WINDOW. `MainWindow.Closed` now calls `CourseSettingsView.HaltTheRenameStillPlanningAsTheWindowCloses()` (`_renameRun?.HaltIfStillPlanning()`) beside `LetGo()`, for any window, last or not; the last window's halt already happened in the Core function. 20a2's count test in `FolderRenameHaltTests` now expects three calls in the view. `RenameFolderWindowCloseUiTests` (new): rename held while planning in window 2, window 2 closed with its sheet up; window 1's Save works again before the plan is let go; after release nothing on disk changed; the process is alive at each step.
- The swap hook: no new product hook was needed. The tests hold a swap in the `swapBegins` delegate `SpecialFolderRenamer.Rename` already takes (after `RenameSwapBegins`), as `FolderRenameHaltTests` does. `FolderRenameRun.ForgetEveryRunForTests()` (internal) resets the registry.
- A rename is not in `CourseActivity.UnderWay` (unchanged), so no question is added or changed.

## THE flag, and "For documentation 12"

THE flag is `QuitGoingAhead.Shared.HasGoneAhead`, set by `pass.GoAhead()` after the question; no second flag. The Core function reads it, so a close called off (Keep Working, or a close that is not the quit) halts nothing. Windows differs from the mac in one way: a window opened while the close waited takes the quit back (#928), and the flag clears as it does today. A plan halted before that stays halted; it lost nothing (the course was given back, nothing written). Documentation 12's "nothing clears the flag" was written for the mac, where a quit gone ahead is never called off.

## A session ending

The swap's wait follows the tools copy's rule: not while `SessionEnding.IsEnding` (Windows ends the process at sign-out whatever the window does; holding the close only shows "this app is preventing shutdown"). Planning renames are still halted. Parked below.

## Platform lines followed (read 2026-12-06)

- Apple HIG, Feedback: "Warn people when they initiate a task that can cause data loss that's unexpected and irreversible." and "Alerts can lose their impact if you use them too often or to deliver unimportant information." A planning rename halted loses nothing, and a swap waited for finishes whole, so nothing is asked.
- Apple HIG, The menu bar, Quit: "Quits your app." (the close goes ahead; it only waits for what may not be cut short).
- Microsoft Learn, `AppWindow.Closing`: "Occurs when a window is being closed through a system affordance."; `AppWindowClosingEventArgs.Cancel`: "Set this property to `true` to cancel the system close operation when the app exits its `Closing` event handler." (hence `args.Cancel = true` before any await, and `Close()` again once the swap ends).
- Microsoft Learn, Commanding basics: "Be careful of how much your app uses confirmation dialogs; they can be very helpful when the user makes a mistake, but they are a hindrance whenever the user is trying to perform an action intentionally."

## Red lines (77483a2f6, VM A)

`FolderRenameCloseTests` 6 failed of 8: the planning halt (not halted), the swap wait (no wait), the second close in Core (no wait answered), the handler's second-close branch (absent), the handler's decision after GoAhead (absent), the window's close halt (absent). The called-off and counts tests pass on the stub by design (they pin what must not change).

## Runs (c1f55f2db, VM A)

- Unit: `FullyQualifiedName~Rename` 361 of 361 (`FolderRenameCloseTests`, `FolderRenameHaltTests`, `FolderRenameClaimTests`, `SpecialFolderRenamerTests` and every other rename class); `QuitGoingAheadTests` 9/9; `QuitConfirmationTests` 5/5; `NamedGapLedgerTests` 8/8; `UndoWriterScanTests` 5/5; `UndoOpKindsContractTests` 78/78; `DialogTitleScanTests` 7/7; `QuestionDialogScanTests` 16/16.
- `774-app-build.ps1` Build succeeded. UI: `RenameFolderWindowCloseUiTests` 1/1, `RenameFolderCancelUiTests` 1/1, `RenameFolderUnderWayUiTests` 1/1, `RenameFolderBusyUiTests` 1/1. VM A parked (suspended) and unlocked.

## Must-fail

`vm-tools/guest/899-w8b-20b1-mustfail.json`, eight rows, ASCII only, each `old` once at c1f55f2db (checked): 1 the close waits for a planning rename; 2 the halt without THE flag (a called-off close halts); 3 the wait a poll with `Task.Delay`; 4 the wait ends before the swap ends; 5 a second close goes on to the question; 6 a swap added to `UnderWay`'s counts; 7 the window's close does not halt (source test); 8 (`suite: ui`) the same through `RenameFolderWindowCloseUiTests`. Not run by me.

## For the next piece (20b2)

- The Core close function: `FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans`; THE flag it reads: `QuitGoingAhead.HasGoneAhead`. 20b2's refusal of a swap after the flag belongs in `CourseActivity.RenameSwapBegins` (its one lock).
- The swap hook: the `swapBegins` delegate (`FolderRenameCloseTests.StartASwapHeld`); 20b2's Debug-only held swap is the window's version of it.
- The window's own close halt: `CourseSettingsView.HaltTheRenameStillPlanningAsTheWindowCloses`.
- 20b2's planned UI class name `RenameFolderCloseUiTests` is free; mine is `RenameFolderWindowCloseUiTests`.

## For the director

- Parked: signing out during a rename's swap: the close does not hold for it (the copy's rule), so Windows may end the process mid-swap and the rename's recovery takes over at the next launch. Is that right for a swap? (Teacher reaches it by signing out while a Rename folder's sheet shows its ring after the swap began.)
- Parked: a swap waited for by the last window's close that then cannot finish shows the Put It Back alert, which the close's second pass takes down as the window closes. Should the close keep the window up for it? (Teacher reaches it by closing the window during a swap that fails part-way.)
- Parked: a non-last window closed during its rename's swap: the halt is refused, the swap finishes in the background with no sheet to show its result. (Teacher reaches it with two windows, closing the renaming one after the swap began.)

## Self-check

1. One invariant (plus the window's own close halt the caller assigned from 20a2); no swap refusal after the flag, no Rename disabled (20b2's). Yes.
2. One Core function decides; the handler calls it on the line after `pass.GoAhead()`. Yes.
3. THE flag `QuitGoingAhead.HasGoneAhead`; no second flag (`_waitingForSwaps` is the window's "a wait is under way" for the second close, as `_waitingForCopies`). Yes.
4. Halts only what plans (the one halt refuses a swap); waits only for swaps; on a `TaskCompletionSource`; no poll, no timer. Yes.
5. A second close asks nothing and leaves the first to finish; a called-off close halts nothing (THE flag read inside). Yes.
6. No new question, sentence, banner or control; no confirmation; no `contracts/` change; no ledger row. Yes.
7. Tests-first commit compiles; 6 of 8 red, named above; every must-fail `old` once. Yes.
8. No run left going; VM A's lock mine, released; VM A parked. Yes.
