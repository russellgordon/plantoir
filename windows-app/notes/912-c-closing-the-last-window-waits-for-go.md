# #912 C: closing the last window while the start of the year's Go runs waits for Go, then closes

Russell's ruling of 2026-12-12, round 6: "Wait for Go to finish, then close, as Rename Folder does."

## Base

`origin/dev` 1a9a99139. Branch `issue/912-C-closing-the-last-window-waits-for-go`. Tests-first commit 174694e67 (with an empty stub `StartOfYearGoing`: it marks nothing and its wait never ends, so the commit compiles and the tests are red). Code c208cec1d; UI test 29b9ef19f.

## Copied from 20b1

- `Plantoir.Core/Models/CourseActivity.cs` 432 to 461 (`WhenEveryFolderRenameSwapEnds`, `_swapsEndWaiters`, waiters taken under the gate and completed outside it) into `StartOfYearGoing.WhenEveryGoEnds` and `End`.
- `Plantoir/MainWindow.xaml.cs` 696 to 703 (the swap's wait block) into the Go wait block after it; the second-close guard at 615; the `catch` at 717.
- `Plantoir.Core/Models/SpecialFolderRenamer.cs` 88 to 100 (`HoldThePlanForTests`, a `FileSystemWatcher` and one look) into `StartOfYearGoing.HoldForTests`.
- `Plantoir.UiTests/RenameFolderCloseUiTests.cs` case (b) into `StartOfYearCloseUiTests`; the course and the sheet's opening from `StartOfYearRestoreOfferUiTests`.

## Built

- `Plantoir.Core/Models/StartOfYearGoing.cs` (new, kept out of `CourseActivity.cs` for #1067): `Begin()` returns a mark whose first `Dispose` ends that Go (an `Interlocked` flag, so a second is harmless); `AnyIsRunning`; `WhenEveryGoEnds()`, already complete when none runs, else a `TaskCompletionSource` (continuations asynchronous) completed outside the lock by the end that leaves none running. Debug only: `HoldsForTestsUntil` and `HoldForTests()`.
- `StartOfYearDialog`: `IDisposable goingMark = StartOfYearGoing.Begin();` after `goIsRunning = true;` (and the wheel), just before Go's `try`/`Task.Run`; `goingMark.Dispose();` first in the existing `finally`, beside `goIsRunning = false;`. Debug only: `GoAndSayWhereItStopped` calls `StartOfYearGoing.HoldForTests()` first, inside the `Task.Run`, before Go changes anything.
- `MainWindow.AskBeforeQuittingThroughWork`: `bool waitsForGo = !Services.SessionEnding.IsEnding && StartOfYearGoing.AnyIsRunning;` on the line after the swap decision (20b1's test allows nothing but that decision right after `pass.GoAhead()`); the close goes through only when no copy, swap or Go waits; otherwise `args.Cancel = true` synchronously, then the copy's and the swap's waits as before, then `_waitingForGo = true`, a diagnostic, `await StartOfYearGoing.WhenEveryGoEnds();`, the flag cleared before `Close()`, a diagnostic. `_waitingForGo` cleared in the `catch`.
- **The second-close guard is a line of its own**, `if (_waitingForGo) { args.Cancel = true; pass.NotAQuit(); return; }`, right after 20b1's `if (_waitingForCopies || _waitingForSwaps) …`, because `FolderRenameCloseTests.TheHandlersSecondCloseBranchAsksNothingAndRefusesNothingWhileEitherWaitIsUnderWay` pins 20b1's line letter for letter. Same behaviour as adding the flag to that condition.
- `App.xaml.cs`, `#if DEBUG`: `--start-of-year-go-holds-for-tests <release file>` sets `StartOfYearGoing.HoldsForTestsUntil`. No product path sets it.
- Nothing new is drawn or asked: the sheet keeps its wheel and greyed Cancel. A window opened while the close waits takes the quit back exactly as for the swap (the existing `App.ClosingThisQuits(this)` tail).

## Tests first, red

VM B, after the full fetch (`912-w8a-full-fetch.ps1`: FULL-FETCH-EXIT 0, BUILD-APP-EXIT 0), at 174694e67: BUILD-EXIT 0, then `StartOfYearCloseTests` "Failed: 4, Passed: 1, Total: 5":
- `AWaitForGoWithNoneRunningCompletesAtOnce` line 40 ("a wait with no Go running does not complete at once").
- `TheWaitEndsWhenTheLastGoEnds` line 54 ("one Go still runs, but none is recorded").
- `TheSheetMarksGoForExactlyItsRun` line 85 ("the sheet does not mark Go between goIsRunning = true; and Go's Task.Run").
- `TheLastWindowsCloseWaitsForGoAfterTheQuitGoesAhead` line 103 ("a second close while the close waits for Go is not answered before the question").
- `NoTimedWaitStandsInForGo` passes (a guard).

## Runs

VM B at 29b9ef19f, once: `vm-tools/guest/912-c-classes.ps1` (the brief's eleven classes plus every class in the 80 files `git grep -l 'RepositoryRoot, "windows-app"' -- windows-app/Plantoir.Tests` lists, this piece's new file included; 81 classes in all): "Passed! - Failed: 0, Passed: 1116, Skipped: 0, Total: 1116". UI project BUILT (UI-BUILD-EXIT 0). UI, not run (teacher's order for this run: no UI tests anywhere): `StartOfYearCloseUiTests` (new), `RenameFolderCloseUiTests`, `StartOfYearRestoreOfferUiTests`. VM B parked and unlocked.

## Must-fail rows

`vm-tools/guest/912-c-mustfail.json`, five rows, ASCII only, each `old` occurs exactly once at c208cec1d (counted): R1 `WhenEveryGoEnds` always `Task.CompletedTask` (red: `TheWaitEndsWhenTheLastGoEnds`); R2 the sheet makes a stand-in mark instead of `Begin()` (red: `TheSheetMarksGoForExactlyItsRun`); R3 the close's `await StartOfYearGoing.WhenEveryGoEnds();` removed; R4 `!Services.SessionEnding.IsEnding &&` dropped; R5 the `_waitingForGo` guard line removed (R3 to R5 red: `TheLastWindowsCloseWaitsForGoAfterTheQuitGoesAhead`). Not run by me.

## HIG

Nothing new is drawn. Microsoft Learn, "Guidelines for progress controls": "The *indeterminate* state for ProgressRing shows that an operation is underway, blocks user interaction with the app, and its completion time is unknown." The sheet's existing indeterminate ring (W14) fits a close that waits for Go, so it stays as it is. Apple HIG "Progress indicators" did not load as text (the page is script-rendered); nothing on the Windows side depends on it, since nothing is added.

## For documentation 12

- The last window's close waits, after the quit question and `pass.GoAhead()`, for the start of the year's Go from the Get Ready sheet (`StartOfYearGoing.WhenEveryGoEnds`, an event), as it waits for a Rename folder's swap; never while the session ends; a second close asks nothing (#912 C).
- Only the sheet's Go is marked: the assistant's Go and Undo Getting Ready are not waited for (set aside).

## For PROGRESS

#912 C: closing the last window while Get Ready's Go runs waits for Go to finish, then closes, as for a Rename folder's swap.

## Set aside

- A window that is not the last, closed during Go: the window closes and Go finishes unseen. Teacher reaches it with two windows open. What could go wrong: the result or the part-way offer is never shown (the backup is in Backups).
- Go stopping part way while the close waits: the sheet turns into the offer and the window then closes, so the offer goes as Leave As It Is. Teacher reaches it by closing during a Go that then fails part way. What could go wrong: the course is left half ready with only the backup to show for it.
- The assistant's Go and Undo Getting Ready during a close: not marked, so the close does not wait. Teacher reaches it by asking the assistant, then closing. What could go wrong: the same half-done course the ruling fixed for the sheet.
- A quit to install an update during Go: not a window close through this handler. What could go wrong: Go cut short by the installer's quit.
- Signing out during Go: the close does not wait (Windows ends the process anyway). What could go wrong: Go cut short; the backup is in Backups.
- A Go that never ends (a hung copy): the close waits for as long as Go runs, with the sheet's wheel up; a second close asks nothing. Teacher reaches it only if Go itself hangs. What could go wrong: Plantoir cannot be closed except from Task Manager.

## Parked

None.

## Self-check

1. Tests-first commit 174694e67 built in VM B after the full fetch, before push: yes.
2. `git grep -n "StartOfYearGoing.Begin()" -- windows-app/Plantoir`: one product call (`StartOfYearDialog.cs` 102).
3. No `Task.Delay`, `Thread.Sleep` or timer added: yes (the hold is a `FileSystemWatcher` and one look, Debug only).
4. `git diff --stat origin/dev -- contracts mac-app`: empty.
5. Must-fail rows ASCII, each `old` once: yes.
6. No sentence a teacher reads added (two diagnostic lines only); edge cases only in "Set aside": yes.
