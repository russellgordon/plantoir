# #899 late-3 (U5d, Mac): a step holds its pictures in the store

Brief: `vm-tools/briefs/2026-12-12-late-3-a-step-holds-its-pictures-in-the-store.md`. Base: late-2's head 1180c454e (branch `issue/899-late-2-the-trash-op`, its review LOWs fixed). Branch `issue/899-late-3-a-step-holds-its-pictures`, made in the late-2 worktree (`wt-899-late-2`) to reuse its build.

## For PROGRESS

The Mac's Undo list knows the op kind `storeHeld`: a step can hold pictures of the 785 store. The hold is written inside the step's begin, before anything changes, and released only by the prune that deletes the step's own content; a hold that cannot be written refuses the step with nothing changed. Plantoir's own sweep of the store is never a step. Nothing a teacher sees changes; no action holds pictures yet (Delete Backup is U5b).

## For documentation 12

What Windows must do (W9), without reading the Swift:

- **Shape** (`file-formats.json` → `undoJournal.opKinds.storeHeld`, out of `reserved`; `reserved` now holds only its note): `{kind: "storeHeld", store, listName}`. `store` is exactly `courses/_backups/.shared-media`; `listName` is `undo-<stepID>.json`, stepID `<computer id>-<seq>` (the list's own `computer-id` file and the step's seq), a name the store's seam takes (letters, digits, `-`, `_`, `.`, not starting with `.`). No `path`, no `blobs`, no other kind's keys: anything else is unreadable.
- **Making**: the door gains a set of checksums to hold (Mac: `UndoOpsDraft.picturesToHold`). Inside the list's lock, after the step's number is known and before the begin is written: write the hold whole with the store's `KeepForUndo(stepID, checksums, writtenAt: the step's madeAt)`, then append the `storeHeld` op to the step's ops (after the caller's ops). A throw refuses the step as "could not record the step": nothing changed, nothing on the list, and the store writes whole so nothing is left. A begin that cannot be written removes the hold it just wrote. A draft with pictures and no working folder is refused before anything (notReadable).
- **Undo, Redo, every check**: the op is skipped (judged as it is, never in the way); nothing is changed for it. Recovery treats it like `recompute` when it asks whether a step changes only files (or files and moves).
- **Release**: in the prune, after the content deletion and before the segment deletion, LIVE only: for every step in the fold that is readable and whose content is no longer needed (the same `stillNeeds` rule as its blobs: off the list, whether pruned, cleared, dropped or failed), for each `storeHeld` op whose `store` is the exact path and whose list name is usable, and whose working folder resolves now, remove `lists/<listName>` (`ReleaseForUndo`). Idempotent. A step this version cannot read keeps its hold; in shadow nothing is released (the hold ends by its own 61 days).
- **Cases**: `shared-rules.json` → `undo.storeHeldCases` (7 rows, schema in `undo.storeHeldCasesNote`). Held by exact name in `NamedGapLedger.cs` under the new area `UndoStoreHeldCases` with `Reason899U5` (one clause added for U5d). No Windows test reads them yet: W9 adds the reader, as for `trashCases`. Windows' reader keeps treating `storeHeld` as unknown until then; its `UndoDoorTests` unknown example (a reserved-shape `trash` op) needs another unknown kind at W9, since both are now defined.
- `laterPieces.U5` rewritten: U5a and U5d landed; U5b and U5c still owed.

## Runs

- Tests first, commit 6fa0555d6 (with the format, the draft field and the store constant so it compiles): `UndoStoreHoldTests` RED, 7 tests, 8 failures, e.g. `XCTAssertEqual failed: ("applied(seq: 1)") is not equal to ("couldNotRecordTheStep")` (testAHoldThatCannotBeWrittenRefusesTheStep), `caught error: ... The file “undo-…-1.json” couldn’t be opened` (testTheHoldIsWrittenBeforeTheFirstSwap), `XCTAssertTrue failed` (testAStepStillOnTheListKeepsItsHold, testUndoAndRedoLeaveTheHold), `("["Media/a.png"]") is not equal to ("[]")` (testTheSweepKeepsAHeldPictureNoBackupLists). Tests 4 and 5 were green there (nothing was ever held, so nothing to release); test 7 was red, so it is a real test, not only a guard.
- At the head: UndoStoreHoldTests 8, UndoWriterScanTests 6, UndoTrashOpTests 11, UndoJournalContractTests 39, UndoJournalCoreTests 18, UndoOpKindsTests 21, SharedMediaContractTests 22, SharedMediaStoreTests 32: 157 of 157 (one contract row's `pageEndsAt` corrected and its class rerun, 8 of 8). `python3 scripts/test_make_undo_traces.py` OK. `scripts/` untouched: no Windows pre-check.

## Must-fail lines

`windows-app/notes/899-late-3-mustfail.json`, 6 rows, each `find` exactly once at the head (checked by script; rows 3 and 5 share one `find` line, each applied alone). Row 1 stands for "the hold written after the first swap": one replacement cannot move it, so it removes the hold from the begin, which the same test catches.

## Set aside

- Two Macs carrying one `computer-id` (a cloned list folder) writing one hold name (F6 on #899): how: a list folder copied to a second Mac; what goes wrong: one Mac's prune could release the other's hold early. Ruled for Windows "Build nothing; rely on the identifier" (#912 ORDER Q2); same here.
- A working folder that cannot be reached when the prune releases (a drive unplugged): the record is pruned, its segment later deleted, and the hold is never released by the list; it ends by its own 61 days. Nothing is lost; pictures are kept up to 61 days longer.

## Parked

None.

## For U7

- In shadow the prune releases nothing; a hold written in shadow ends by its 61 days. Nothing changed for shadow.

## For the director

- `contracts/` touched: both gates, in one window with late-2.
- This branch also carries documentation 09's sentence for late-2's LOW 2 (the U5a paragraph), since documentation was not touched in JOB 1.
- Scan entries flipped: `SharedMedia/SharedMediaStore.swift` (36) and `SharedMedia/SharedMediaFiles.swift` (3) are `notAStep`; counts unchanged.

## Self-check

1. One invariant; files: JournaledWrite.swift, UndoFormat.swift, UndoCheck.swift, UndoRecovery.swift, SharedMediaStore.swift (one constant), the two contracts, the new test class, the scan entries, the ledger rows, notes, documentation 09.
2. Tests-first commit compiles and was seen red (lines above).
3. Own classes only (and the source-text readers), no gate, no whole suite, no UI class.
4. Must-fail rows written, every `find` unique; none run by me.
5. House style: no GCD, map, filter, reduce or `$0` in my lines; MARK sections in the new test class; touched types keep theirs.
6. Switch off; nothing offered; no interim state; no link code; nothing a teacher sees.
7. Every storeHeldCases row replayed on the Mac and held on Windows by exact name (checked by script, byte for byte).
8. Set aside filled.
