# Mac riders, 2026-12-17 (#899, #1071)

Started 03:53, hard stop 05:08 (05:28 by the director's leave: the build lock was his for 22 minutes). Base `origin/day16/mac-line` 6b7427889 (#1071 D7). Branch `issue/899-riders-d17`.

## Closed here
- D7 review LOW 1: coming to the front now forgets every asking (`askedTheHost.removeAll()`), so a folder not in front at the activation is asked again when it is. Test D7-11.
- D7 review LOW 2: each asking removes itself when answered. Test D7-12 (`askingsUnanswered`).
- D7 review LOW 3: an asking number per Redo; an older asking landing last is dropped. Test D7-13.
- D7 must-fail row 2 stayed green: the test did not wait for the held reading to be taken. The asking runs on its own Task, so it read the website only after the test had put 5a9e01 back; the late answer never said "changed". No second guard. `HeldWebsiteHost.untilHeld()` now lets the test wait; row 1 here re-proves it.
- D7 must-fail row 4 never ended: with nothing marked asked, each answer refreshed the menu, the refresh asked again, and `hostAnswered()` never emptied. The same answer again now refreshes nothing, so the row fails on the count. Row 5 here.
- D7 row 3's line is gone (the flag no longer sits in that `if`); row 2 here replaces it.
- Sweep 34 LOW 6 and sweep 33 LOW 3 (the same): `briefingInInstructions.appliesOnWhy` says Windows sends its own fixed instructions, never the How I Teach list.
- Sweep 34 LOW 7: `action met an error`'s step words are "among them", with #1071's deploy words.

## Already closed
- Sweep 34 LOW 5 (D5 fixes). Sweep 33 item 1 (the director), LOW 2 (u7-26: "undo that" greyed while a sheet is open).
- u7-26 review LOW 1 (`removeKeptPlaces` writes its line). u7-25 LOW, M3 LOWs, M5 LOW, M6 L1: all in the tree.

## Left
- Sweep 34 LOW 8, sweep 33 LOW 4: Windows ledger, not the Mac's.
- M6 L2 and L3: noted only by the review. #1083 LOW 1 (per-line trim cost, not needed at real rates) and LOW 2 (a kept clause when nothing was deleted, rare).

## Parked (words without a ruling)
- Sweep 34 item 4 and sweep 33 LOW 5: PARKED 16's.
- Sweep 33 LOW 6: Help, `local-assistant.md` 84 and `report.md` step 5.

## Proven
Mac classes green: UndoDeployGreyedTests, EditUndoCommandsTests, UndoMenuAnswerTests, UndoMenuFrontFolderTests, UndoMainActorNeverWaitsTests, UndoWriterScanTests (its release check skipped, the baseline), SharedRulesContractTests. Must-fail rows: `windows-app/notes/899-riders-d17-mustfail.json` (5), rows 1 and 5 seen failing here by hand.
