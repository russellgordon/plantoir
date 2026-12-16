# #899 u7-7a (Mac): one folder replaced by another at one place (a replacement pair)

Started 23:54 on 2026-12-15 (with the u7-23 fix first), hard stop 02:14 (140 minutes, the prompt's). Merges of `origin/day15/mac-stack`: e52abab2a (40a33695d), a98b32203 (ababd46b7). Base: `issue/899-u7-23-greyed-while-the-course-is-restored` ed2fdb572 with `origin/day15/mac-stack` 40a33695d merged (e52abab2a). Brief: `vm-tools/briefs/2026-12-13-u7-7a-one-folder-replaced-by-another-at-one-place.md`.

## Step 0: premise check (what changed since 2026-12-13)

- No pair exists yet at this base: `UndoStep.wholeOpsStandAlone` (UndoFormat.swift, now about 375) still refused any second op at a tree's path; `git grep -i "replacement pair"` found nothing. The premise holds.
- Line numbers moved: `UndoCheck.plan` 213, the whole-op judgement about 328, `wholeTarget` 622 (was 632), the tree swap steps (`.takeTree`, `.takeInTree`, `.makeTree`) about 1328 to 1400; `UndoRecovery.fileStates` 791, `settle` 970, `noteAnAsideFolder` 595 (was 586). `takingIn` is keyed by path (UndoCheck 223, 662): no clash, since in one direction only one side of a pair makes its folder.
- Since the brief: u7-5a added `replaceContents` (a kind of its own, judged by `UndoReplaceContents`, skipped by the plan), and u7-2 to u7-6b-2 added `heldBy` with `leftOut` (in the held place only) and `addOns`, unpacked by `UndoHeldByZip.unpack` beside the place before the swap. None of it already meets this piece.
- The stop condition does not hold: the plan appends whole targets in op order (reversed for an Undo), so a pair's take-out already comes before its take-in in both directions, and `UndoSwap.swap` already checks "nothing at the place" at the take-in's turn, after the take-out. No other whole target's swap changes.
- What was missing, beyond the reader and the judgement: recovery. `fileStates` judged each tree op alone (the second overwrote the first), and a stop after the take-in and before the delete left the folder taken out beside a whole place, which `tidyLeftovers` would have kept under a visible name ("TST1O (kept by Undo)"). Both are now pair-aware.

## The invariant (as built)

A `removeTree` immediately followed by a `createTree` at the same path (spelled alike, byte for byte) is one REPLACEMENT PAIR (`UndoOp.isReplacementPair`, `replacementPairs`, `replacementPair(holding:in:)`), read as one place by `wholeOpsStandAlone`; any other two ops at one path stay unreadable. Judged as one place (`UndoCheck.replacementPairState`): after when it holds the createTree's folder, before when it holds the removeTree's, cannot tell when a reading cannot be made, changed since otherwise (nothing at the place included). Both ops are judged by that one state in the plan and in recovery's `fileStates`. Moved by the existing swap in op order. Recovery: `UndoRecovery.finishTheTakeOutOfAReplacementPair`, before the tidy, deletes a folder set aside under this work's `-orig` name when the place holds the folder the work was moving to and the folder aside lists as the one it was moving from; anything else is the tidy's (a folder aside whose place is free is renamed back). A new kill point `UndoKillPoint.afterTheLastSwap` (every rename made, nothing tidied) proves it.

## For PROGRESS

u7-7a: a replacement pair (removeTree then createTree at one path) is read, judged and moved as one; recovery finishes or takes it back by its staged names. No door records one yet (u7-7b).

## For documentation 12 (what Windows must do)

- Reader: in the wholeOps check, let a `removeTree` and the `createTree` right after it at the same path share the path; nothing else may name it or anything inside it (the contract's second exception, `file-formats.json` -> `undoJournal.opKinds.wholeOps`).
- Judge both ops by the pair's one state (`undo.replacementPairCases`, the `placeHolds` rows); either side's `heldBy` zip checked as for that op alone.
- Move in op order (Undo: reversed), the folder there taken out first, the other made beside the place and renamed in; on a refusal the folder taken out goes back; it is deleted from `-gone` only when both are in.
- Recovery: before the tidy, delete a `-orig` folder of the work when the place holds the folder being moved to and the aside lists as the one being moved from; judge the pair as one place.
- Contract keys added: `shared-rules.json` -> `undo.replacementPairCasesHow`, `undo.replacementPairCases` (14 rows); `file-formats.json` -> `undoJournal.opKinds.wholeOps` text. Held: `NamedGapLedger.cs` -> `UndoReplacementPairCases`, every row by name, under `Reason899U4c` (a u7-7a clause added to it); `UndoReplacementPairCasesTests` keeps the names in step. No Windows code changed. Windows suite not run here (Mac writer); the clerk or the director's pre-check confirms the ledger rows.

## Runs

- Tests first, 774da68e0 (the test class, the contract rows, and two compile stubs: the kill point case and `replacementPairState` answering the createTree's state alone). Red in a real build, 00:07: `testAPairReadsAndNoOtherTwoOpsAtOnePlaceDo` ("XCTAssertTrue failed - a pair", "a pair after another op"), `testEveryReplacementPairCaseReplays` (readable false for the two pair rows; changedSince/alreadyBack verdicts), and every step test at "the pair was not made: refused(...)", the pair read as unreadable.
- Fixture corrections after red (no assertion changed): the left-out zip moved into the held place (a `leftOut` outside it is unreadable, u7-3); the stopped work and recovery made through a journal of a gone process (`UndoContractReplay.goneProcess`), as the recovery cases do, since recovery settles only a dead process's steps; `.internal` and the held place left out of the "nothing beside" checks; a Redo stops at `afterTheUnzip` too (the point is passed with or without an unzip).
- Green at c3663a067: UndoReplacementPairTests 8 of 8, and 14 of 14 classes (183 tests). After merging `origin/day15/mac-stack` ababd46b7 (a98b32203): 15 of 15 classes, 194 tests, 0 failures (the 14 plus UndoRestoreSectionStepTests). `python3 scripts/test_make_undo_traces.py`: 40 OK, no traces owed.

## Must-fail lines

`windows-app/notes/899-u7-7a-mustfail.json`, 5 rows, every `find` once at the head (checked by script), ASCII. Not run by the writer.

## The review's three LOWs (2026-12-16)

- L1: recovery's finish of a pair now judges both the place and the folder set aside with the list, as the swap does (`writer.journal` passed in; the aside by `UndoCheck.isStillToTakeOut` with `madeTree(outgoingSha)`). Test first, 6dcc87376: the afterTheLastSwap row of `testAStopAtEachPointThenRecoveryLeavesOneWholeFolder` for an Undo of a new course whose `.obsidian/workspace.json` Obsidian rewrote; red in a real build, 00:27 ("[\"TST1O\", \"TST1O (kept by Undo)\"]" is not equal to "[\"TST1O\"]"), green after the fix.
- L2: must-fail row 1 loosens both clauses of the pair skip (any order, any distance); "made, then taken out" and "a pair not adjacent" then read. Row 4's find follows the new call. Row 6 added for L1 (the aside judged by its listing alone).
- L3: `file-formats.json` wholeOps says "by its listing, or as made" for both sides, for the take-out checked aside, and for recovery's aside test.
- Runs: 14 of 14 classes (UndoReplacementPairTests, UndoHeldByZipTests, UndoMadeFolderCheckTests, UndoObsidianFirstOpenTests, JournaledStepTests, UndoRemoveCourseStepTests, UndoRestoreFromBackupStepTests, RestoreRecoveryTests, UndoJournalContractTests, UndoFilesContractTests, FileFormatsContractTests, SharedRulesContractTests, ContractTextShapeTests, UndoWriterScanTests), 222 tests, 0 failures. `test_make_undo_traces.py` OK. Must-fail: 6 rows, each find once.

## Set aside

- A pair whose two paths differ only in case or Unicode normalisation: read as unreadable (exact bytes). A teacher reaches it only if a door ever records the two sides differently spelled; the step would be greyed.
- Recovery when the folder aside lists as neither side (edited by hand while a stopped pair waited): left to the tidy, which keeps it under a visible name beside the place, as for every tree op.

## Parked

None.

## For u7-7b

- An Undo of Replace Reference Course makes the old reference course again from its zip or the list, its files unlocked (the list keeps no lock). The door must lock it again after the Undo, and after a Redo the new one, as Replace locks it today; or say why not.

## For the director

- Contract touched: both gates.
- The kill point `afterTheLastSwap` is new (JournaledWrite.swift, checked in `UndoSwap.swap` before the tidy).

## Self-check

1. One invariant; outside the brief's files only notes, documentation 09, the held ledger rows and their name test. Yes.
2. Tests-first commit compiles, seen red (lines above). Yes.
3. Own classes and the source readers of changed files only, through xlock; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows written, every find unique; none run by me. Yes.
5. House style: no `map`/`filter`/`reduce`/`$0`/GCD in my lines; MARK sections present. Yes.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change. Yes.
7. New contract rows replayed by the Mac (`testEveryReplacementPairCaseReplays`) and held by exact name under `Reason899U4c` (written by script from the contract). Yes.
8. Set aside filled. Yes.
