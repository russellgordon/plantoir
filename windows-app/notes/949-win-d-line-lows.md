# 949 Windows D line lows and #1112 (wdlows)

Started 02:51; hard stop 04:06 (75 minutes).

- #1112: DONE. PowerShellText (Models) is the one quoting function, used by TaskScheduling.PsQuote and FolderContainers.LauncherRunningFor (the same fault, found by grep); the wrapper is now written UTF-8 with a BOM, since Windows PowerShell read the BOM-less file in the ANSI code page (accents were broken too, seen red). The scheduled task's own command line carries only the task name (course code, section, folder id): no change. No root *.ps1 change.
- Batch 7 L1 (read-only file in a kept folder): DONE. `UndoFolderDeploy.DeleteClearingReadOnlyMarks`, used by `UndoKeptPlaceSweep` and `UndoDeployRecord.RemoveKeptPlaces`; a refusal still writes the trail line. The first red of its test was for the wrong reason (no step listed, so the sweep never ran); the setup was corrected; must-fail row 4 is its proof.
- Batch 7 L2 (row for the unreadable-step stop): DONE, new test `AStepThatCannotBeReadStopsTheSweep`, row 5.
- D4c3 one-read read-back: NOT DONE (budget): it changes the website-host interface, the fake and the recovery watcher; too large for what was left.
- Sweep of int/49, D6b review, D5a/D5a2/D5b review, Fix D, Fix C, D3b, D4a1 L2/L3, D4c3 LOW 2, batch 3: NOT DONE (budget).

## Part 2 (wdlows2, branch issue/949-d-line-lows-2, base 30b6ae95e)

Started 03:37; hard stop 04:37.

- Sweep of int/49, `App.xaml.cs` comment: DONE. A deploy set for later runs no recovery here but does open the list to record its step (D6a2).
- Sweep of int/49, `UndoRedoChangedSince.Candidate`: DONE. It offers by the menu's own given-up rule (`UndoDoor.GivenUpOnBy`, shared with `JudgeForTheMenu`), so a Redo Deploy this process left part way is asked about. Test `UndoDeployFolderTests.ARedoDeployLeftPartWayIsTheOneTheHostIsAskedAbout`, seen red on the base product.
- Sweep of int/49, point (c) at `UndoMenuAnswer.cs` 317: WRONG AS FEARED. Test `AStepLeftPartWayThatAFactGreysShowsItsLine` passes on the base product: an Undo Deploy left part way (file still in use, and after) that an offline fact greys shows the offline line under the item; the plan check there does not judge the part-way files changed since. No product change; the test stays as proof.
- Review of #1112 L1: DONE. `ScheduledWrapperRunTests.RunWrapper` asserts the file the product wrote starts with EF BB BF; must-fail row 2 (corrected) reverts `TaskScheduling.cs` 1041.
- Review of #1112 L2: DONE. `UndoKeptPlaceSweepTests.AKeptFolderNoOpNamesHoldingAReadOnlyFileIsRemoved`; row 3.
- Review of #1112 L3: DONE. The sweep test's `finally` clears both read-only files.
- D6b review (three lows and row 7), D5a/D5a2/D5b review, D4c3 LOW 2, batch 3's test, Fix D, Fix C, D3b, D4a1 L2/L3: NOT DONE (budget). For D6b's row 7: `DeployCommand.Arguments` drops `--keep-replaced-in` for every web leg (`DeployCommand.cs` 76-92), so that row's mutation cannot make a web leg carry it; a test with a folder leg BEFORE a web leg (kept places `[kept, null]`) makes the same mutation red, since the folder leg then gets the last entry, null.
