# Mac M1: the Undo leftovers (#1047, #959, #961) and the Mac riders

Started 22:18 on 2026-12-22; hard stop 00:48. Base 14e36f706. The red runs were made with the new fields declared and not yet used.

## #1047: a link that leads nowhere
`UndoPlaces.staysInside` answers "inside" for one, as Windows does. The refusal had no test of its own; `testALinkThatLeadsNowhereCountsAsInside` is new (red: both checks). `UndoMaintainers.rederive` now names its op, a rename in effect. `UndoTrashOp` (no op made yet) and `UndoCheck`'s last case (a plain file target) have no op to name and stay as they are.

## #959: a rollover, a deploy, then Undo
**Edit > Undo already behaves as the issue asks.** Seen on `dev`, before any change:
- `testAnUndoAfterADeployTakesBackTheRestAndLeavesBothMarkers` (already there): the dates and the record come back, both markers stay, the marker is named as left apart, the step leaves the Undo side, and the change before the rollover is offered and undone.
- `testAfterADeployUndoTwiceReachesTheChangeBeforeTheRollover` (new, green on `dev`): the same with the deploy as its own step. The first Undo takes the deploy back, the second the rollover with the marker left apart, the third the change before it.

**Today's in-memory undo is now used only by an outside assistant** (`undo_last_change` over MCP; the window's "undo that" is Edit > Undo). There the fault was still whole, and worse. Measured on `dev`, rollover onto a new website, a new marker, then three undos:
1. "put back everything I still recognised, but I left one page alone": last year's kept record was DELETED, the dates not back;
2. and 3. "I have not changed anything": 2 changes still on the list, the dates never reachable.

Fixed here: the deletion. Its website entry (and the entry for old records no deploy reads) records only the half that left the marker's place, as the menu's has since #897. So the undo refuses with the existing sentence and the kept record stays. With no deploy between, the marker goes back and the kept copy stays beside it, where nothing reads it.

**Ruled and built (Russell, Round 42 number 13).** The undo gives up on the website, says so and takes that entry off its list; the next one puts the dates back. A website record stands apart in that list as it does on the Undo list (`AssistStandsApart`: `website` for the section's records, all together, as `moveApart`; `noDeployReads` for an old record, on its own, as `setAside`).
- **What it says** is the second and third sentences of the question Edit > Undo asks (`UndoNewWebsiteAfterRollOver.stillOnline`, now one constant for both): "The new website you deployed is still online, and this section still uses it. Last year's website was not changed." Nothing says the change is still on the list. When the record now there does not name a new website (rewritten by hand, unreadable), those words may be untrue, so the existing "I have not changed anything" sentence answers instead.
- **Contract:** `assist-cases.json` → `undoFiles.websiteGivenUp`, 5 rows (the fifth is the ordinary sentence, `couldNotUndo`, when the record names no new website), for both platforms: Windows copies them.
- Red with the two new rules switched off: 3 of the 4 rows (the one with no deploy since never fails), and the walk through the assistant.

## #961: permissions
A file written over keeps its own, and a moved file (the marker, on the Undo list) is renamed, so both were right already. A file made where nothing is was always 644.
- **Format change:** `permissions` on `writeFile` ops only: octal, no leading zero (`"600"`), written only for an op that removes its file or records one already made, and only when it is not 644. `file-formats.json` → `undoJournal.opKinds.writeFile`; rows in `shared-rules.json` → `undo.permissionsCases`. `unknown.keys` says a known kind never gains such a key: no version with the list has shipped, so this is still version 1's own shape.
- **The cases are Mac only.** The Mac's rule needs nothing of the read-only attribute, so Windows has no case to copy; it ignores a key it does not know.
- An outside assistant's undo does the same (`AssistSavedFile.permissions`), the marker being its real case. `UndoWriterScanTests` allows that file 3 writing calls, was 2: the third sets the permissions.
- Not covered: files inside a folder the list makes again from its own content (`createTree`, `removeTree` without a zip) are 644, since a listing carries no permissions.

## Riders
- #1114 part b: L1, test 23 now says what is so: the held archive goes with the first removal's step (its Redo is cleared), so nothing is written over. Asserting that it was kept failed, so the old byte check never ran; that the second archive takes another name is checked as before. L2, the note corrected. L3, `unusedArchiveName` is private.
- #1111 part b LOW 1: `testARedoCutInTheFolderBeforeTheStepsPagesIsRolledBack` stands the cut in before the step's pages; must-fail row 6.
- #1111 already paid on `dev`: part a L1 (the comment), L3 and L4 (part a2); part a2 L2 and L3 (part a3).
- #1111 not done: part a2 L1 (the settle's lease), part b LOW 2 (a put-back count lost when the settle does not close) and LOW 3 (a second folder left half moved behind the first's exception; needs a fixture with two folders). Each changes recovery and wants its own piece. Part a L2 was "leave it".

- Lows of this branch's own review: a file put back from its kept original has its permissions (L1); the marker, the checklist's answers and a deploy's fragment are each proven through their real callers (L3). L2 is left, as `deploy.py` writes the same way.

Must-fail rows: `vm-tools/guest/mac-m1-mustfail.json` (13), not run.
