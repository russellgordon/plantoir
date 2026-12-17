# Mac B (#1092, then the Mac A review fixes)

Started 18:45; hard stop 21:05 (100 minutes, moved 40 later by the director). Base `issue/899-mac-a-approved-words` 2aa83919a. Branch `issue/899-mac-b-three-rulings`.

## Done: #1092, Round 37 number 10

- Contract: `undo.wording` gains `removeCourseObsidianQuestion`, `redoRemoveCourseObsidianQuestion`, `removeCourseObsidianHoldButton` ("Close Obsidian and Remove"), `removeCourseObsidianDidNotClose`, `redoRemoveCourseObsidianDidNotClose` (by `redoRenameCourseObsidianDidNotClose`'s pattern), `removeCourseObsidianWhy`.
- Remove Course (and the only-section removal, which is a course removal): when the course is open in Obsidian (`FolderActions.openVaultWouldBeStranded`, the rename's test) the Obsidian question is asked IN PLACE of the plain "Remove …?" question, so the teacher is asked once. That question's scheduled-deploy warning is not added to it (a question ends the alert). Both are the writer's choices: for Russell.
- On yes: `ScheduledDeployCleanup.removeCourseClosingObsidian` through `WorkspaceModel.closingObsidian(stopIfStillRunning: true)`: quit first, the archive and step made only after; still running: nothing written, the alert "Obsidian didn’t close" with `removeCourseObsidianDidNotClose`, trail `removal blocked` "<CODE> · did not remove the course, because Obsidian was still open".
- Redo Remove Course: `UndoObsidianHold.Question.redoRemoveCourse`, asked for a Redo of a `removeCourse` step's `removeTree` at a course's folder; the Edit menu's own path asks and says the did-not-close sentence.
- Tests: `RemoveCourseAsksAboutObsidianTests` (6), `UndoObsidianHoldTests` (23): 29 of 29.
- Windows half: ledger `Reason1092MacB` (S6). Windows classes: `UndoWordingHeldHereTests`, `NamedGapLedgerTests`.

## Done: Mac A review H1 (Help builds again)

`help/tests/test_build_help.py` (verify.sh's Help check): 14 of 14, OK. Changed Help sentences, for Russell:
- `help/pages/start-of-year.md`, "Undo it": old "Choose Edit > Undo. The pages go back to how they were." then the Undo… button's steps, "That button's undo ends at the first of these: …", "The sheet says of the last one: {undoEndsWhenYouQuit}". New: "To take this back, choose Edit > Undo. The pages go back to how they were." (Round 36 number 1); the button's passage goes; "After that, the backup made before the change is the way back. See …" stays.
- `help/pages/make-room.md`, step 6: old "Read the plan. It includes this sentence: {makingRoomCannotBeUndoneFromTheMenu}". New: "Read the plan." Picture make-room-2's alt text: old "…with its sentence about Undo Last Change and the Make Room button." New "…with the Make Room button." The picture itself still shows the dropped sentence: it is re-shot later.
- `help/controls.json`: the control `startOfYearUndo` (the dropped Undo… button) goes.

## Not done (hard stop on tokens)

Mac A review H2, M1, the deploy.py LOW; Mac B items 2 (Round 37 number 11), 3 (#1091), 4 (Round 35 number 1 with Round 37 number 8), 5 (Round 35 number 2). M2: no change, director's call.
