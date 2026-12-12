# #899 late-2 (U5a, Mac): a file moved to the Trash is one op that Undo can put back

Brief: `vm-tools/briefs/2026-12-12-late-2-the-trash-op.md`. Base `origin/dev` 3b31a91e7.

## For PROGRESS

The Mac's Undo list knows the op kind `trash`: a FILE moved to the Trash is one op; Undo renames that very file back, Redo renames it back to the same Trash place, anything else at either end is changed since, a folder is refused and a failed trash call records nothing. Nothing a teacher sees changes; no action uses it yet (U5b, U5c).

## For documentation 12

What Windows must do (W9), without reading the Swift:

- **Shape** (`file-formats.json` → `undoJournal.opKinds.trash`, now out of `reserved`): `{kind: "trash", path, resultingPath, identity}`. `path` is inside the working folder by path's rules; `resultingPath` is absolute (on Windows the full path with its drive, as the Recycle Bin call gives it back); `identity` is `{size, fileNumber, modified}`. On Windows: `size` the file's length, `fileNumber` the NTFS file ID (`GetFileInformationByHandle`, high and low parts as one 64-bit number), `modified` the last-write time in 100-nanosecond ticks. Read just before the call; compared only with the same machine's reading. No digest: a backup can be gigabytes and hashing it at every check would make the Edit menu wait.
- **Reading**: an op of kind `trash` is readable when it has `path` (path's rules), an absolute `resultingPath`, an `identity`, and no `from`, `to` or `target`. It names no blob. It is a whole op (`wholeOps`): no other op of the step may name its path.
- **Judging** (one function for the check and the re-check just before the rename): path free AND the file with that identity at `resultingPath` = as the step left it; the file with that identity at the path AND `resultingPath` free = as before; either end unreadable = cannot tell; anything else (Trash emptied, something else at the path, another file under the same name in the Trash, a folder at either end) = changed since.
- **Undo**: one rename `resultingPath` → path that never replaces (`MoveFileEx` without `MOVEFILE_REPLACE_EXISTING`), making the path's missing parent folder. **Redo**: one rename path → `resultingPath` the same way, never a second Recycle Bin call, so the recorded op stays true.
- **Making**: inside the list's lock read the identity, make the Recycle Bin call, then write the begin holding the one op, then `applied`. A folder or nothing at the path is refused before anything changes. A call that fails throws its own error unchanged and records nothing. A call that gives back a place the op cannot hold, or a begin that cannot be written, renames the file back and records nothing. If that rename back fails too, nothing is recorded and the caller is told the file is in the Recycle Bin at `resultingPath` with no step for it (the Mac's `JournaledWriteOutcome.inTheTrashWithoutAStep(resultingPath:)`), never "nothing changed". The Finder's Put Back (that very file back at the path, the Recycle Bin place free) is as before: Undo passes over the op as already done.
- **Cases**: `shared-rules.json` → `undo.trashCases` (8 rows, schema in `undo.trashCasesNote`). Held by exact name in `NamedGapLedger.cs` under `UndoTrashCases` / `Reason899U5`. No Windows test reads `trashCases` yet: W9 adds the reader (a theory over the rows that calls `NamedGapLedger.StillNamed(UndoTrashCases, …)` and `Holding`), as `UndoOpKindsContractTests` does for `listingCases`. Windows' reader keeps treating `trash` as unknown until then (`UndoDoorTests` line 179 uses a reserved-shape trash op as its unknown example; at W9 that example must change to `storeHeld`).
- `laterPieces.U5` rewritten to say what U5a landed and what U5b, U5c and U5d still owe.

## Runs

- Tests first, commit ab416a81b: `UndoTrashOpTests` RED, 10 tests, 27 failures, e.g. `XCTAssertEqual failed: ("refused(QuartzTeachers.UndoRefusal.notReadable)") is not equal to ("applied(seq: 1)")` (testThePathTakenIsChangedSinceAndBothAreLeft), `XCTAssertThrowsError failed: did not throw an error` (testAFailedTrashCallRecordsNothing), `XCTAssertEqual failed: ("nil") is not equal to ("Optional("trash")")` (testTrashIsAKnownKind).
- At the head 43b3d8ffb: UndoTrashOpTests 10, UndoWriterScanTests 6, UndoJournalContractTests 39, UndoJournalCoreTests 18, UndoOpKindsTests 21: 94 of 94 passed. `origin/dev` was still 3b31a91e7 at hand-back (no merge commit needed). `scripts/` untouched: no Windows pre-check.
- `python3 scripts/test_make_undo_traces.py`: 39 tests OK; no trace stale.
- Review fixes (the three LOWs of `vm-tools/briefs/2026-12-12-n6-late2-review.md`): tests first, commit 5b7c058ba: `testAFileThatCannotBePutBackIsSaidToBeInTheTrash` RED, `XCTAssertEqual failed: ("refused(QuartzTeachers.UndoRefusal.notReadable)") is not equal to ("inTheTrashWithoutAStep(resultingPath: "…/Trash/ICS3U 2026-12-01.zip")")`. After the fix, the same five classes: 95 of 95 passed; `test_make_undo_traces.py` OK. Must-fail row 6 added (6 rows, each `find` once). The contract's trash sentence now says the Finder's Put Back is as before (Undo passes over it as done) and names the new answer; no case name changed, so Windows' held names are unchanged.

## Must-fail lines

`windows-app/notes/899-late-2-mustfail.json`, 6 rows, each `find` exactly once at the head (checked by script). Row 4 is "the call's error is swallowed" rather than "the op is still recorded": the op is built only from what a successful call returns, so there is no single line whose change records an op after a failed call.

## Set aside

- The app stopped between the trash call and the begin line (a crash in that instant): how a teacher reaches it: Delete Backup and the Mac losing power at that moment; what goes wrong: the backup is in the Trash and Edit ▸ Undo does not offer it (the Finder's Put Back still does).
- A working folder on a volume whose Trash gives back a path on another volume (some network shares, external drives): how: Delete Backup there; what goes wrong: the step is never recorded. The file in the other volume's Trash has a new file number, so the check just after the call does not find it as the step left it; the rename back across volumes fails (EXDEV), and the door answers `.inTheTrashWithoutAStep` naming where the file is (corrected after the review; it said Undo would be refused as "in use"). Undo never reaches it; nothing is lost (the Finder's Put Back still works).

## Parked

None.

## For U7

None.

## For the director

- `contracts/` touched: both gates.
- `UndoWriterScanTests` gains `Models/Undo/UndoTrashOp.swift` (1 call, door). The seam's method is `moveToTrash(_:)` so only the real `trashItem(` counts.

## Self-check

1. One invariant; files: UndoTrashOp.swift (new), UndoFormat.swift, UndoCheck.swift, UndoOpKinds.swift, the two contracts, the new test class, the scan entry, ledger rows, notes, documentation 09.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only, no gate, no whole suite, no UI class.
4. Must-fail rows written, every `find` unique; none run by me.
5. House style: no GCD, map, filter, reduce or `$0` in my lines; MARK sections in every type I authored.
6. Switch off; nothing offered; no interim state; no link code; nothing a teacher sees.
7. Every trashCases row replayed on the Mac and held on Windows by exact name (checked by script).
8. Set aside filled.
