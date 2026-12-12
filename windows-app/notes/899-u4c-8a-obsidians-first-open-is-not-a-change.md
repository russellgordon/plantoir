# U4c-8a: obsidians-first-open-is-not-a-change (#899, Mac)

Branch `issue/899-u4c-8a-obsidians-first-open-is-not-a-change`, based on `c7ca20711` (U4c-11's branch; `origin/dev` did not yet hold it at the start). Tests first `94421a499`, code `79a5f5f65`.

## For PROGRESS

A course's own folder (`courses/<name>`) counts as unchanged since it was made when the only differences are what Obsidian writes on its own at a first open (measured 2026-12-12). Undo New Course (and every `createTree` of a course folder) is no longer refused as changed since after a bare open in Obsidian; a theme chosen, a core plugin switched on, a file added under `.obsidian`, a page deleted or a lesson written still are. Nothing a teacher sees changed: the switch stays off.

## For documentation 12

What Windows must do (the Windows copy of U4c-8a), without reading the Swift:

- Read the table from `contracts/shared-rules.json` → `undo.obsidianFirstOpen` (`layoutFile`, `addsOnItsOwn`: per settings file, member name to value). If mirrored in C#, test it equal to the contract.
- One function, the Windows `isAsMade(made listing, made bytes of the files named in addsOnItsOwn, reading now, folder path, rule)`:
  1. Not a folder that can be listed: false.
  2. Listing hash equal to the made one: true.
  3. Rule is not the course-folder rule (path not exactly `courses/<name>`): false.
  4. The set of folders, and the links by path and hash, must be equal; the set of file paths must be equal.
  5. For each file whose hash differs: `layoutFile` passes with any content; a file named in `addsOnItsOwn` passes when both the made bytes and the current bytes (read from the folder now) parse as JSON objects (as `editJSON` parses) and the current object holds every made member at an equal value (as `editJSON` compares values) and every other member is in that file's table at exactly the table's value; any other file fails.
- Call it wherever a take-out of a tree is judged: the plan's whole-op state for a tree present at its place (when the list is at hand, and only for the course-folder rule), and both of the swap's checks of a take-out (after a failed rename aside, on the place; after the rename aside, on the staged name). The take-in check, the make-tree check and the listing, blobs and redo stay exact and unchanged.
- `file-formats.json` → `undoJournal.opKinds.createTree` gained one clause: "or, for a course's own folder, when it is as made by shared-rules.json -> undo.obsidianFirstOpen".
- New contract keys: `undo.obsidianFirstOpen`, `undo.asMadeCasesHow`, `undo.asMadeCasesTree` (the made folder for every case), `undo.asMadeCases` (17 cases: `name`, `place`, `changed` path to text or null for removed, `asMade`). Windows reads none of them yet, so no Windows test turns red and no ledger row was added; the Windows copy adds a replay of `asMadeCases` (made tree at `place`, read with contents as the made side, apply `changed`, ask isAsMade).

## Runs

- Red at `94421a499` (`UndoObsidianFirstOpenTests`, `UndoJournalContractTests`): 30 tests, 12 failures, in `testAsMadeCases`, `testACorePluginSettingTheTeacherChoseIsAChange` ("the table's members only, at its values"), `testObsidiansMeasuredFirstOpenIsNotAChange` (refused changedSince, "Undo left the course"), `testOnlyTheLayoutRewrittenIsNotAChange`, `testRedoMakesTheCourseAsItWasMade` (refused changedSince, then nothingToRedo). Log `.dd/run-red.log`.
- Green at `79a5f5f65`: `UndoObsidianFirstOpenTests`, `UndoCourseListingTests`, `UndoTakeInTreeTests`, `UndoLockedTreeTests`, `UndoJournalContractTests`, `UndoWriterScanTests` (reads the changed Swift as source), `UndoOpKindsTests` (constructs `.takeTree`), `SharedRulesContractTests`, `FileFormatsContractTests`: 175 of 175 passed. Log `.dd/run-green.log`.
- `python3 scripts/test_make_undo_traces.py`: OK (no undo row moved; `undo-traces.json` untouched).

## Must-fail lines

`windows-app/notes/899-u4c-8a-mustfail.json`, 4 rows (every `find` checked unique by script): 1 unlisted members accepted; 2 table values not compared; 3 the swap's check after the rename aside exact; 4 the tolerance applied to `.everyItem`. Not run by the writer.

## Take-out sites (self-check 10)

- `UndoOpKinds.swift` `UndoCheck.wholeState` (tree present): now `isAsMade` when the list is given and the rule is `.courseFolder`. Callers: the plan (`UndoCheck.plan`, passes its journal) and recovery's `fileStates` (passes its journal when it has one). `UndoRecovery.census` calls `fileStates` without a list and stays exact (a count only).
- `UndoCheck.swift` swap `.takeTree`, failed rename aside and the folder renamed aside: now `UndoCheck.isStillToTakeOut` (isAsMade with the made side carried in `.takeTree(made:)`, exact when none is carried).
- `UndoCheck.swift` `.takeInTree` after its rename (`placed.listingSha != listingSha`): a take-in, stays exact.
- `UndoCheck.swift` tidy of a folder set aside (`matched`, about line 1980): only decides whether a trail line names what changed; stays exact, so a course put back after Obsidian's open says what changed.
- `UndoCheck.swift:497` (`op.listingSha != nil` for a move) and `UndoFormat.swift:957` (op shape): not judgements of a folder.
- `UndoOpKinds.swift` folder `move` sides (`UndoMoveSide.read`, `listing.sha == op.listingSha`): a move, not a take-out; out of scope.

## Set aside

- A later Obsidian adds another member at first open: reads as changed since and Undo New Course greys after a bare open until the table gains the member (one contract line). Safe direction: nothing is lost.
- A teacher who switches a new core plugin on and off again leaves `"footnotes": false`: read as Obsidian's own, so Undo stays available; the course is otherwise as made.
- Obsidian opened on a phone or tablet through a synced folder writes `workspace-mobile.json`: not measured; reads as changed since.
- A course opened while Obsidian's first-open write is half done: the swap's own check after its rename aside reads it again.
- A settings file whose made bytes are missing from the content store (pruned or damaged list): the plan reads no made side and the folder is judged by its listing alone (changed since); the take-out itself needs every blob anyway.

## Parked

None.

## For the director

- contracts/ touched (`shared-rules.json`, `file-formats.json`): both gates, window D.
- No `NamedGapLedger.cs` row: Windows reads none of the new keys, so nothing turns red there; the ORDER's "held on Windows by exact name" has nothing to hold until the Windows copy adds a reader.

## Self-check

1. One invariant; files: `UndoOpKinds.swift`, `UndoCheck.swift`, `UndoRecovery.swift`, the two contracts, tests, documentation 09, these notes. Yes.
2. Tests-first commit `94421a499` compiled and was seen red (above). Yes.
3. Own classes only, once green, no gate, no whole suite, no UI class. Yes.
4. Must-fail rows in the JSON, every `find` unique, none run. Yes.
5. House style grep empty; MARK sections in every new type. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. New contract rows run in the Mac replay (`testAsMadeCases`); Windows does not read them, nothing to hold. Yes.
8. Set aside filled. Yes.
9. Made listing and blobs unchanged (`text`, `parse`, take-in, `makeTree` untouched). Yes.
10. Every take-out site listed above. Yes.
11. The measured table appears once in the contract, quoted in documentation 09. Yes.
