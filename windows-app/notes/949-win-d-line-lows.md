# 949 Windows D line lows and #1112 (wdlows)

Started 02:51; hard stop 04:06 (75 minutes).

- #1112: DONE. PowerShellText (Models) is the one quoting function, used by TaskScheduling.PsQuote and FolderContainers.LauncherRunningFor (the same fault, found by grep); the wrapper is now written UTF-8 with a BOM, since Windows PowerShell read the BOM-less file in the ANSI code page (accents were broken too, seen red). The scheduled task's own command line carries only the task name (course code, section, folder id): no change. No root *.ps1 change.
- Batch 7 L1 (read-only file in a kept folder): DONE. `UndoFolderDeploy.DeleteClearingReadOnlyMarks`, used by `UndoKeptPlaceSweep` and `UndoDeployRecord.RemoveKeptPlaces`; a refusal still writes the trail line. The first red of its test was for the wrong reason (no step listed, so the sweep never ran); the setup was corrected; must-fail row 4 is its proof.
- Batch 7 L2 (row for the unreadable-step stop): DONE, new test `AStepThatCannotBeReadStopsTheSweep`, row 5.
- D4c3 one-read read-back: NOT DONE (budget): it changes the website-host interface, the fake and the recovery watcher; too large for what was left.
- Sweep of int/49, D6b review, D5a/D5a2/D5b review, Fix D, Fix C, D3b, D4a1 L2/L3, D4c3 LOW 2, batch 3: NOT DONE (budget).
