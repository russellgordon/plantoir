# Mac B (#1092, then the Mac A review fixes)

Started 18:45; hard stop 21:05 (100 minutes, moved 40 later by the director). Base `issue/899-mac-a-approved-words` 2aa83919a. Branch `issue/899-mac-b-three-rulings`.

## Done: #1092, Round 37 number 10

- Contract: `undo.wording` gains `removeCourseObsidianQuestion`, `redoRemoveCourseObsidianQuestion`, `removeCourseObsidianHoldButton` ("Close Obsidian and Remove"), `removeCourseObsidianDidNotClose`, `redoRemoveCourseObsidianDidNotClose` (by `redoRenameCourseObsidianDidNotClose`'s pattern), `removeCourseObsidianWhy`.
- Remove Course (and the only-section removal, which is a course removal): when the course is open in Obsidian (`FolderActions.openVaultWouldBeStranded`, the rename's test) the Obsidian question is asked IN PLACE of the plain "Remove …?" question, so the teacher is asked once. That question's scheduled-deploy warning is not added to it (a question ends the alert). Both are the writer's choices: for Russell.
- On yes: `ScheduledDeployCleanup.removeCourseClosingObsidian` through `WorkspaceModel.closingObsidian(stopIfStillRunning: true)`: quit first, the archive and step made only after; still running: nothing written, the alert "Obsidian didn’t close" with `removeCourseObsidianDidNotClose`, trail `removal blocked` "<CODE> · did not remove the course, because Obsidian was still open".
- Redo Remove Course: `UndoObsidianHold.Question.redoRemoveCourse`, asked for a Redo of a `removeCourse` step's `removeTree` at a course's folder; the Edit menu's own path asks and says the did-not-close sentence.
- Tests: `RemoveCourseAsksAboutObsidianTests` (6), `UndoObsidianHoldTests` (23): 29 of 29.
- Windows half: ledger `Reason1092MacB` (S6). Windows classes: `UndoWordingHeldHereTests`, `NamedGapLedgerTests`.
