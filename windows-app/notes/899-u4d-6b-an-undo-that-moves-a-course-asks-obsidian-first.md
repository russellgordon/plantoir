# #899 U4d-6b: an Undo that moves or takes away a course's folder asks about Obsidian first (Mac), 2026-12-12

Base: the top of the chain, `origin/issue/899-u4d-8-an-unfinished-new-course-is-named-as-one` (79bd312d3), as the director named it in place of the brief's row 6 head. `origin/dev` (1a9a99139) was already in it and had not moved at hand-back, so there is no merge commit. Branch `issue/899-u4d-6b-an-undo-that-moves-a-course-asks-obsidian-first`. Russell's round 13 words were used, letter for letter. They replace round 1 Q-R and the director's answers.

## For PROGRESS

`UndoObsidianHold` (new, `Models/Undo/UndoObsidianHold.swift`, nonisolated, writes nothing) answers, for a step and a direction, whether Obsidian must be closed first. It answers yes in two cases. First, an op moves a folder whose `from` or `to` is `courses/<name>` (`UndoTreeListing.Rule.forPlace`). Second, for an Undo only, an op is a `createTree` at `courses/<name>`. Either way, an open vault must also be stranded by moving the folder where it is now (`FolderActions.openVaultWouldBeStranded`, now `nonisolated`; the open vaults are passed in).

A yes carries four things: the question (`undoRenameCourse`, `redoRenameCourse`, `undoNewCourse`, `undoInstallExampleCourse`, `undoImportForReference`, `undoKeepACopyForReference`), the folder's absolute path now, where it ends up (`movedTo(path)` or `takenOut`), and the vaults. A second entry point reads the journal's offer without its lock, as `UndoMadeFolderCheck` does.

The words live in `CourseRenamer.obsidianQuestion(for:openVaultCount:)`, `obsidianHoldTitle(course:)` and `obsidianHoldButton(for:)`. The rename's close, act, repoint and reopen sequence is now `WorkspaceModel.closingObsidian(from:after:openVaultPaths:calls:act:)`. `renameClosingObsidian` calls it with the real calls, and its calls and their order are unchanged (test 6). Nothing is offered: the switch stays off, and the alert is U7's.

## For documentation 12

What Windows must build. It is unbuilt, and window F's PC run proves it.

- **The check.** It takes a step, a direction (undo or redo), the working folder's root and the open vault paths, and it never reads Obsidian itself. Go through the ops in order:
  - A `move` whose `from` or `to` is exactly `courses/<name>` (two parts): the place now is `to` for an Undo and `from` for a Redo, and the place after is the other one. If any open vault equals the place now, or sits under it (`<place>/`), ask. The question is `undoRenameCourse` for an Undo and `redoRenameCourse` for a Redo.
  - A `createTree` at `courses/<name>`, for an Undo only: if a vault is stranded the same way, ask, and the folder is taken out. The question follows `action.key`: `installExampleCourse`, `importForReference` and `keepACopyForReference` get their own, and anything else gets `undoNewCourse`.
  - A Redo of a `createTree` never asks.
  - A vault on the whole `courses` folder is not stranded.
  - The first op that asks gives the answer. With no such op, nothing is asked.
- **The words.** Contract keys added to `shared-rules.json` → `undo.wording`: `undoRenameCourseObsidianQuestion`, `undoNewCourseObsidianQuestion`, `undoInstallExampleCourseObsidianQuestion`, `undoImportForReferenceObsidianQuestion`, `undoKeepACopyForReferenceObsidianQuestion`, `undoObsidianHoldTitle` (`{course}` is the folder's name now), `undoObsidianHoldUndoButton` and `undoObsidianHoldRedoButton`. The `note` gained one sentence saying so. Each question has two paragraphs split at the blank line, and the words are the same whatever the number of vaults. Redo Rename Course uses the forward rename's own question (`CourseRenamer.cs`), word for word.
- **The sequence**, exactly as the rename's today:
  1. Quit Obsidian and wait.
  2. Run the act.
  3. Only if the act worked and the folder moved, repoint the registry from the old place to the new one.
  4. Reopen every vault. Vaults outside the folder come first, in the order given. Then the folder's own vaults at their new paths. If the act failed, every vault reopens where it was. If the folder was taken out, its own vaults are left out.
- **What turns red on Windows: nothing.** Windows reads `undo.wording` by named key only (grep: `FolderRenameClaimTests`, `SpecialFolderRenamerTests` and others). No Windows test reads every key, so the eight new keys choke nothing, and no ledger row or `Reason899U4d` clause is needed. No `undo.obsidianHoldCases` were added, because the cases above are the Mac's `UndoObsidianHoldTests`. Contract cases would need a Windows reader, which is the Windows copy's to add.

## Runs

- **Tests first, 7c7246f43** (`UndoObsidianHoldTests` against stubs): 20 tests, 25 failures, 17 tests red. Some of the red lines:
  - `UndoObsidianHoldTests.swift:107 testUndoRenameCourseWithTheCourseOpenAsksTheRenamesUndoQuestion : XCTAssertEqual failed: ("noQuestion") is not equal to ("closeObsidianFirst(...undoRenameCourse, from: ".../courses/ICS4U", after: ...movedTo(".../courses/ICS3U")...`
  - `:160 testUndoNewCourseWithItsVaultOpenAsksTheNewCourseQuestion : ("noQuestion") is not equal to ("closeObsidianFirst(...undoNewCourse...takenOut...`
  - `:215 testTheWordsAreTheContracts : XCTUnwrap failed ... undoRenameCourseObsidianQuestion`
  - `:267 testTheActRunsAfterTheQuitThenRepointThenReopenWithTheMovedVaultLast : ("[]") is not equal to ("["quit", "act", "repoint ...`
  - `:342 testTheRenamesOwnPathMakesTodaysCallsInTodaysOrder : ("[]") is not equal to ("["quit", "repoint ...`

  Green at the stub, as they must be: the four no-question tests (2 and 4) and `testRedoNewCourseAsksNothing`.
- **Head, once:** 186 of 186 passed, `** TEST SUCCEEDED **`. The classes: `UndoObsidianHoldTests`, `UndoMadeFolderCheckTests`, `CourseRenameInterfaceTests`, `CourseRenamerTests`, `ObsidianNeverClosedUnaskedTests`, `UndoSweepFindingsTests` (it pins every `undo.wording` key, so the eight were added to its table), `FolderRenameRefusesLinksAndGetReadyTests`, `UndoWriterScanTests`, `UndoRenameCourseStepTests`, and the other source-text readers of `WorkspaceModel.swift` (`BackupProblemTitleTests`, `BackupTests`, `CourseArchiverTests`, `NoBackupShowsASizeTests`, `PreferencesSeamTripwireTests`, `PrintablePagesTests`, `SectionRunsTests`, `WorkingFolderReachTests`).
- **Not run:** `test_make_undo_traces.py`, because no undo rows, traces or action steps were touched. No UI test was run, and nothing was launched.

## Must-fail lines

`windows-app/notes/899-u4d-6b-mustfail.json` has 4 rows, and every `find` occurs exactly once at the head (checked by script). None was run by me.

1. The stranded test is dropped: `testNoVaultOpenAsksNothing`.
2. The course-folder test is dropped, so any folder move counts: `testRenameFolderAsksNothingWhateverIsOpen`.
3. The vaults are repointed when the act failed: `testAnActThatFailsRepointsNothingAndReopensEveryVaultWhereItWas`.
4. A `createTree`'s Redo is treated as taking the folder out: `testRedoNewCourseAsksNothing`.

## Set aside

- **Obsidian opened after the check said no.** How a teacher reaches it: Obsidian is opened on the course after the check answered no and before the Undo runs. What goes wrong: the Undo moves the folder, and Obsidian shows missing files until it is reopened. (Brief.)
- **A vault on a folder inside the course** (a section opened as its own vault). It is stranded the same way, and the check uses the rename's own test, so it asks. It is tested. (Brief.)
- **A course-folder move or `createTree` made by an action other than these five** (none exists today; Archive and Restore are U5's). How a teacher reaches it: only through a future action. What goes wrong: it would get the rename's question (for a move) or New Course's (for a `createTree`).
- **A vault path written in another form** (for example `/var` against `/private/var`). Today's rename compares the same way. How a teacher reaches it: only if Obsidian's list holds a vault under a different spelling of the same folder. What goes wrong: nothing is asked.
- **A step that both moves and takes out course folders.** No action makes one. What goes wrong: only the first op that asks is answered.

## Parked

None.

## For U7

- Call `UndoObsidianHold.answer(in:direction:openVaultPaths:)` with `FolderActions.openVaultPathsNow` when Undo or Redo is chosen.
- On a request, show an alert with:
  - title `obsidianHoldTitle(course: request.courseFolderName)`;
  - message `obsidianQuestion(for: request.question, openVaultCount: request.openVaultPaths.count)`;
  - buttons `obsidianHoldButton(for: direction)` and Cancel, with Cancel on Escape.
- On a yes, call `WorkspaceModel.closingObsidian(from: request.from, after: request.after, openVaultPaths: request.openVaultPaths)` with the Undo or Redo as `act`. The act returns true when the step was undone or redone. A refused step returns false, and the vaults then reopen where they were.
- Ask again just before closing, as #995's question does (`testTheAnswerLooksAgainBeforeClosing`).
- Undo and Redo of a step with externals must reach launchd on the main actor (6y's note).

## For the director

- HIG "Alerts" and "Undo and redo" were consulted, but developer.apple.com served only page titles to the fetch, which is JavaScript-rendered. I used the sections' known guidance instead: name the action in the button, Cancel on Escape, keep informative text short. The two-paragraph layout follows the rename's own question.
- The title and button words are Russell's round 13 answers, put in the contract now so U7 does not wait. Nothing shows them yet.
- Round 13's words have no "open your vaults again" ending, so the brief's "with each ending" applies only to Redo Rename Course, whose forward question keeps its two endings (tested).
- The brief's "repoint only when `to` exists" is read as: the folder moved, not taken out. The rename's own act reports failure when there is no working folder, which keeps today's no-repoint path.

## Self-check

1. One invariant. Files changed: `UndoObsidianHold.swift` (new), `CourseRenamer.swift`, `WorkspaceModel.swift`, `FolderActions.swift` (one `nonisolated`), `shared-rules.json` (undo.wording), the new test class, `UndoSweepFindingsTests` (its table), documentation 09, these notes and the must-fail JSON.
2. The tests-first commit 7c7246f43 compiles and was seen red (lines above).
3. Own classes and source-text readers only, run once, green. No gate, no whole suite, no UI class, nothing launched.
4. Must-fail rows are in the JSON, every `find` is unique, and none was run by me.
5. House-style grep is empty for my lines, and MARK sections are present in the new types.
6. Switch off, nothing offered, no interim state, no link code, nothing a teacher sees.
7. No contract case was added. The new wording keys are read by name on Windows, so nothing needs holding (grep).
8. Set aside filled.
9. The rename's Obsidian path makes the same calls in the same order (`testTheRenamesOwnPathMakesTodaysCallsInTodaysOrder`, `testARenameThatFailsReopensEveryVaultWhereItWas`).
10. Nothing inside the check reads the open vaults or quits Obsidian. Vaults are passed in, and the quit is only in `ObsidianCalls.real`.
