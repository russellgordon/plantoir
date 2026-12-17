# #949 E8 (Windows): a moved working folder is found through File > Open Recent

Branch `issue/949-e8-a-moved-folder-is-found` from E7's head 154cacb3c (E5, E6). Started 13:57; hard stop 15:47 (110 minutes, E5's review fixes first).

## What changed
- `UndoReach.Root(folder, recents, clock)` (the mac's `UndoReach.root(for:recents:)`): the step's own path when the folder there carries its id; otherwise the ONE Open Recent folder (`AppSettings.RecentFolders`, newest first) carrying it, never one inside `$Recycle.Bin` or on a drive not connected; none or two or more: null (Undo greyed plain). A step with no id: its own path, as before.
- Readers: `UndoJournalChecks.FolderIsReachable`, `UndoJournal.ReachedRoot` (the two tidy-ups that read `PathAtTheTime`), `UndoRecovery.RootOf` (so the menu's judging, the move and the lease), `UndoMenuJudged.WorkingFolder`. `UndoRestoreSetAside` 317 is left: its `UndoWorkingFolder` is built from the restore's own root now, not a step's.
- Round 30's line, said once per folder id until the count changes: "undo could not reach the working folder of a step: not at its own path; <n> recent folders carry its id" (`UndoReach.Diagnostic`, set to `App.LogDiagnostic`).
- `plantoir-mcp`: it reads the same `settings.json` through `AppSettings.Current`, so the rule is the same in both processes; its steps are made at the session's own folder, which is found at its own path first.
- Ledger: `UndoReachCases` let go except the bookmark row, held under `Reason949E8` (Windows keeps paths; the teacher reopens the folder at its new place and then it is found). `Reason899U7_18` removed.

## Tests
`UndoReachCasesTests` (replays 7 of the 8 rows), `UndoReachTests` (6, new). Tests first: 6ef0dd7d3 (a stub `UndoReach` that looks only at the own path). Seen RED at 6ef0dd7d3 (5 of 7 failed; the own-path and Recycle Bin cases pass on the stub by construction). Green at 3be0de388 in VM A: every class with Undo in its name, 2193 of 2194 (1 skipped, as before), and AssistUndoIsEditUndo, EditUndoMenu*, UndoMenuAnswer*, NamedGapLedger; the app builds (x64 Debug). Must-fail: `vm-tools/guest/949-e8-mustfail.json`, 6 rows, not run.

## Set aside
- The Open Recent list read while another thread replaces it, or the MCP server's settings read once at its start (a folder reopened after the server started is not among its recents). Line: in the app, the Round 30 line above; in the server, none (it sets no `UndoReach.Diagnostic`).
- A duplicated folder (two copies both opened) or a folder moved while Plantoir was closed and not reopened: greyed plain, by the rule. Line: the Round 30 line with its count.
