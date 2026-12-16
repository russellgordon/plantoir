# #899 u7-18: Open Recent is the second place a step's folder is looked for (Mac)

Started 01:45 on 2026-12-16; hard stop 02:45 (brief: 60 minutes; the run's 04:40 stop is later). Branch `issue/899-u7-18-open-recent-reach` from `origin/issue/899-u7-11-no-lock-wait-on-the-main-actor` (c9999fb15) with `origin/day16/integration-27` (5ada433f6) merged in as the first commit (3f4016871).

## Premise check (at 3f4016871)

- `FolderIdentityFile.swift` `UndoReach`: one place only (the step's own path). TRUE.
- Open Recent's list: `RecentWorkingFolders.shared`, now in `Models/RecentWorkingFolders.swift` (not `App/FileCommands.swift`, which only reads it). It is main-actor bound (the target's default isolation), so it cannot be read from `UndoReach.root`, which runs off the main actor (u7-11). CHANGED: the list keeps a thread-safe copy, `RecentWorkingFolders.listForUndo` (`Mutex`), written at every change of `entries` by the shared list only.
- An entry stands for where it leads NOW (`RememberedFolder.observe`: bookmark first, path second, a Trash refused), not only its stored path: Open Recent opens it that way, so Undo looks in the same folder the teacher would open. Added rows for a bookmark-followed move and for a Trash.
- `reachCases` did not exist (u7-13 has not merged): added as a block, `undo.reachCases`, for u7-13 to extend.
- F7 (two recents with one id): kept, a row.

## For PROGRESS

u7-18: Undo finds a working folder moved since the step was made through File ▸ Open Recent, when exactly one recent folder carries the step's id; otherwise greyed plain as for an unplugged drive.

## For documentation 12

Windows' `UndoReach` equivalent looks at the step's own path (folder-id equal), then at its recent working folders list, each entry where it leads now (a Recycle Bin or a drive not connected leads nowhere), and returns the folder only when exactly one carries the id (two spellings of one folder count once). Contract: `shared-rules.json` → `undo.reachCases` (8 rows, new; `reachCasesHow`). Held on Windows: `NamedGapLedger.UndoReachCases` under `Reason899U7_18`, every row by name; `UndoReachCasesTests.EveryReachCaseIsHeldByName` keeps the names in step (it turns red if a row is added or renamed without the ledger).

## Runs

- Tests first (b44b1d78f), `UndoReachOpenRecentTests`, RED, 3 of 7 failing:
  - `testAMovedFolderIsFoundThroughARecentEntry: XCTAssertEqual failed: ("nil") is not equal to ("Optional(".../Moved")")`
  - `testEveryReachCase: 'a moved folder is found through its Open Recent entry': reached none, not .../case2/Recent 1`, `'a folder moved after it was last opened is found through its entry's bookmark': reached none, not .../case3/Moved 0`
  - `testTheCallersFormReadsOpenRecentOffTheMainActor: XCTAssertEqual failed: ("nil") is not equal to (".../Moved")`
- Head: UndoReachOpenRecentTests 7, RecentWorkingFoldersTests 8, NewWindowOnAFolderTests 7, UndoJournalContractTests 21, UndoStoreHoldTests 14: 5 of 5 classes, 57 tests, 0 failures.
- `python3 scripts/test_make_undo_traces.py`: 40 OK (no trace change: reachCases are not action traces).
- Windows: not run here (no VM build); the new C# test and ledger rows are owed to the Windows run.

## Must-fail lines

`windows-app/notes/899-u7-18-mustfail.json`, 6 rows, each `find` exactly once (checked by script): second place ignored; two matches reachable; id not checked on the recent; recent preferred over the original path; a recent into a Trash reached; the callers' form never sees the menu's list. Not run by the writer.

## Set aside

- A recent entry on a network share that is not mounted: `.withoutMounting` leaves its path, which is missing, so it is not reached; the teacher reaches it by opening a folder on a share and unmounting it; Undo stays greyed until it is mounted (as ruling 10 for a drive).

## Parked

none

## For the director

- The lookup is not gated by the switch's mode: it is a read, and shadow recovery that finds a moved folder by its id acts on the very folder the step was made in.
- Both gates owed (contracts/ touched). The Windows suite owes `UndoReachCasesTests` and `NamedGapLedgerTests`.

## Self-check

1. One invariant; files: FolderIdentityFile.swift, RecentWorkingFolders.swift, the test, the contract, the ledger and its names test, notes, documentation 09. Yes.
2. Tests-first commit compiles, seen red (above). Yes.
3. Own classes only, once green; no gate, no suite, no UI class. Yes.
4. Must-fail rows written, every `find` unique, none run. Yes.
5. House style grep empty; MARK sections present. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. Every new row in the Mac's replay and held on Windows by exact name (checked by script, byte for byte). Yes.
8. Set aside filled.
