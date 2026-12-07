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
- Runs 7 to 9 (VM A, heads b85a88c8a and 2a0c35e8b): NOT GREEN, and not because of the test. Run 7's line was 195 (a find on window 2, E_UNEXPECTED); 2a0c35e8b makes window 2's finds take a COMException as "not yet" and finds window 2 again after the rename; run 8 then failed reading window 1's own handle (0x80040201). Cause: the APP CRASHES when the held rename ends (Application Error 0xc000027b in combase.dll, runs 7 and 8). Run 9 with `PLANTOIR_UI_KEEP=1`, startup.log: `App.UnhandledException: Deferral already completed.` at `CourseSettingsView.OpenRenameFolderDialog`'s PrimaryButtonClick handler, `finally { deferral.Complete(); }` (CourseSettingsView.xaml.cs line 450): something completes the sheet's deferral (closes the sheet) while `RenameFolderAsync` is awaited, so the handler's own Complete throws on the UI thread. So "window 1's sheet closes once the release file exists" in run 5 was not proof: `FindOrNull` reads a dead app as absent.

- The crash, found and fixed (heads 9dba54aae, f4005508b). Cause: the Rename sheet held WinUI's button-click deferral across the whole rename, and another ContentDialog shown and answered on the UI thread meanwhile (window 2's Restore from Backup… alert; every window shares the one UI thread) leaves that pending deferral marked completed, so the handler's own `Complete` threw "Deferral already completed." Evidence (VM A, Debug logging not committed): one press, one deferral, no `Closing` on the sheet before the throw; the same run with the alert step removed passed and the app lived.
- Without the hold: yes, a teacher can reach it on `dev` today. Two windows on one course, a rename slow enough (a large course on a synced vault reads every page off the UI thread) and any dialog shown and answered in the other window meanwhile (a refusal alert, any confirmation) crash the app when the rename ends. The hold only makes the window wide.
- Fix: the press sets `args.Cancel` at once and holds no deferral; the sheet stays up while the rename runs and is closed by `Hide` when the rename ends whole (or before the put-back alert); a failure keeps it open with its problem line, as before. A second press while the rename runs starts nothing (`renaming`, a guard against a second start, not against a double close: there is no deferral left to close twice). Nothing a teacher sees changes.
- The UI class: after the release, besides the sheet's absence, it asserts the app's process is still running (`FindOrNull` reads a crashed app as an absent sheet). Save after the rename is checked in window 1 (ruling). Red before the fix (run 9 and the diagnostic run above: the crash); at f4005508b the nine unit classes 208 of 208, and `RenameFolderBusyUiTests` 1 of 1 in two consecutive runs (VM A).

## Left for the next piece / For the director

- The UI class is green (see "Runs"); "Save goes ahead" is checked in window 1, as ruled.

- Fixed (was parked): the Rename sheet's deferral crash; see "Runs".
- PARKED: Cancel or Escape on the Rename sheet while a rename runs now closes the sheet while the rename carries on (20a1's subject); a teacher reaches it by pressing Cancel during a slow rename.
- PARKED: other ContentDialogs that hold a button-click deferral across a long await may crash the same way when a dialog is answered in another window meanwhile; not surveyed.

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
