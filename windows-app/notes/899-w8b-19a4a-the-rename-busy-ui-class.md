# W8b-19a4a: a rename held part way, seen from a second window (#899, Windows #949)

Base: `origin/issue/899-w8b-19a3-both-assistants-refuse-during-a-rename` (b6ac9c4a8); base merge of `origin/dev`: c05c1d71b. Tests-first commit: 0bf59c407.

## Built

- `SpecialFolderRenamer.HoldsItsPlanForTestsUntil` (string, release file), `PlanIsHeldForTests` (probe event) and `HoldThePlanForTests()`, all inside `#if DEBUG`; `Rename` calls the hold first, before `Moves`, so the claim (taken by `RenameHoldingTheCourse`) holds while the plan waits. The wait is a `FileSystemWatcher` (Created, Renamed) set up first, then one `File.Exists` look; no sleep, no poll.
- `App.xaml.cs`'s `#if DEBUG` block reads `--rename-folder-holds-its-plan-for-tests <release file>` with `ArgumentAfter`.
- `DrivenApp.ClickMiddleOf` and `BringToFront` take an optional other top-level window (File ▸ New Window's).

## For PROGRESS

- Windows #899 W8b piece 19a4a: a Debug-only launch argument holds a Rename folder after its claim and before its plan until a release file exists; `RenameFolderBusyUiTests` drives it from a second window. The 19a2 line now names the preview starts.

## For documentation 12

Done in this piece (section "While a folder is renamed, the app refuses its course's other work at the click"; the "Held." line; the `Reason899W8RelinkedLink` line in the past tense).

## Must-fail lines

`vm-tools/guest/899-w8b-19a4a-mustfail.json`: 1 wait removed (unit), 2 argument outside `#if DEBUG` (source test), 3 Save's refusal removed (`"suite": "ui"`).

## Runs (VM A)

- Tests-first 0bf59c407: `RenameFolderHeldForTestsTests` 2 of 2 failed (the source test: the argument absent; the hold: the probe never raised, 30 s).
- 3a962ace5: the nine unit classes 208 of 208 passed.
- UI class: NOT GREEN. Runs 1 to 6 (heads 3a962ace5 to 2c2631479). Proven in run 5: window 2's Save line reads the sentence and Restore from Backup… shows it in an alert with no question while the rename is held; window 1's sheet closes once the release file exists. Not yet passing: the after-rename half. Run 1 and 5: window 2's Course Settings did not come back after the backup row had been selected (clicks landed, no dialog open). Run 6 (Save after in window 1, Restore after from window 2's backup pane): a `COMException` E_UNEXPECTED, line not yet read (`C:\vm-setup\ui-run.txt` in VM A until the next run).

## Left for the next piece / For the director

- Finish the UI class's after-rename half (read run 6's stack; wrap the find in a COMException retry as `FirstOrNullOnce` does). Stopped at the 80k stop figure.
- Question: after the rename, may "Save goes ahead" be shown in window 1 (the claim is per course in every window) rather than window 2, whose sidebar holds the backup row? Recommendation: yes.

## For the next piece

19b2, 20a2 and 20b2 reuse `--rename-folder-holds-its-plan-for-tests <release file>` (App.xaml.cs) and its member `SpecialFolderRenamer.HoldsItsPlanForTestsUntil`; `PlanIsHeldForTests` says when the hold has begun.

## Self-check

1. One invariant; nothing out of scope touched. Yes.
2. Debug only: `git grep` shows App.xaml.cs's `#if DEBUG` block and the UI class only. Yes.
3. The hold waits on an event. Yes; the UI class waits through `Retry` on element state (one 2 s absence check, as `AssertAbsent` does).
4. The sentence read by key. Yes (both tests).
5. Tests-first compiles; red: `RenameFolderHeldForTestsTests` (2). Yes.
6. Must-fail `old` texts occur once. Yes (checked).
7. Three riding lows fixed. Yes.
8. No run going; VM A parked and unlocked (my lock only). Yes.
