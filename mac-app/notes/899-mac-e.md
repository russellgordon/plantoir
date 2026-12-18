# 899 Mac E, Round 38

Started 07:21 (hard stop 09:11).

Base a5fccc5fc. Branch `issue/899-mac-e-round-38`. Apple HIG, Alerts, read live 2026-12-18 (through `alerts.json`): "If the title is a complete sentence, use sentence-style capitalization and appropriate ending punctuation"; "keep it as short as possible, using complete sentences". The in-use sentences are shown the way the other Undo refusals are (the menu's alert, title the first sentence, message the second; the window's line), no new control.

## Done: Round 38 number 1 (a file in use names who uses it)

- What the Mac can name honestly: only Obsidian, when a vault open in Obsidian (`FolderActions.openVaultPathsNow`, the Obsidian hold's reading) holds the file. macOS keeps no record of which program holds a file open, so every other case is "another program". No name is guessed.
- `EditUndoWording.inUseByAProgram` / `inUseByAnotherProgram` (title and message, as the neighbours). Said for `fileIsInUse` of a file that is not the teacher's own (Plantoir's own files, hidden ones such as `.obsidian/workspace.json`); a teacher's page, folder or file keeps Round 33's "“X” could not be changed", the settings file keeps "this course's settings". A plain "Undo"/"Redo" says the same with "this change"; on the Mac a Settings change writes only this Mac's preferences, so it is not reached today.
- Plainly not another program: a failed rename now reads its error number (`UndoSwap.refusal(forAFailedChangeOf:failure:)`, at the swap's rename and the five exclusive renames): EPERM (a Finder-locked file), EACCES, EROFS are `couldNotWrite`; ENOSPC/EDQUOT `couldNotWrite` with `diskIsFull` (says "this Mac's disk is full"). Only other errors are `fileIsInUse`. For a teacher's page the sentence is the same as before; the trail now says "nothing could be written to …" for these instead of "is in use by another program".

## Done: Round 38 number 2

`removeCourseObsidianQuestion(scheduledDeployWarning:)`: the plain question's own sentence (`warningForConfirmation`, same condition: a deploy set for later in this working folder), in its own paragraph above "Proceed, closing Obsidian for you?"; the sentence before it then ends its paragraph at "should be closed.". Without one the question is as before. Redo Remove Course: not changed (see Questions).

## Done: Round 38 number 4

"The new website wasn't deleted." in the contract, `UndoNewWebsiteAfterRollOver.notDeletedTitle` and its two tests.

## Done: Round 38 number 6

`DataRaceOptOutTripwireTests` counts `@preconcurrency` (pattern `@preconcurrency\b`), zero allowed in app and tests; `1094-opt-outs.md` updated.

## Help and documentation

None changed: no page in `help/` or `documentation/09-mac-app.md` quotes or contradicts these sentences (searched 2026-12-18).

## For Windows

- Added `undo.wording.editUndoInUseByAProgram`, `editRedoInUseByAProgram` (`{action}`, `{program}`), `editUndoInUseByAnotherProgram`, `editRedoInUseByAnotherProgram` (`{action}`), objects `inUseProgram` (placeholder, `obsidian`) and `inUseSettingsChangeAction` (`words`: "this change"). Windows: say them for a file in use (they replace Round 37 number 7's "OneDrive is using this course's settings" pattern only for a file that is not a page; Windows' own detection fills `{program}`), or hold them in `NamedGapLedger`.
- Added `removeCourseObsidianQuestionWithScheduledDeploys` (`{scheduledDeploys}` = `confirmationCourseRemovedOneSection`/`SeveralSections`); prose in `removeCourseObsidianWhy`. Windows: compose its Obsidian question from it when the course has a scheduled deploy.
- Changed `undoRollOverNewWebsiteNotDeletedTitle`: now ends with a full stop. Windows: its constant gains the stop.
- Tests likely red until then (by grep): `UndoWordingHeldHereTests`, `NamedGapLedgerTests` (new keys neither said nor held), `ContractTests`, any test holding the title's old words.

## Questions for Russell

1. A file that cannot be changed because it is locked in the Finder (error EPERM) or read-only / no permission (EACCES, EROFS), and is not one of the teacher's pages: today says nothing. Proposed: "Plantoir could not undo Publish Pages, because one of this course's files is locked. Unlock it in the Finder, then choose Edit > Undo again." and "…because one of this course's files is read-only. …" (the Mac tells EPERM from EACCES/EROFS, nothing finer).
2. A file of Plantoir's own that could not be read just now (`cannotTellNow`, for example a cloud file not downloaded) or whose kept copy is gone (`contentMissing`): today says nothing. Proposed: "Plantoir could not undo Publish Pages, because one of this course's files could not be read just now. Wait a moment, then choose Edit > Undo again." (no proposal for the second: its own words).
3. A teacher's own page in use still says Round 33's "“Unit 1, Day 1” could not be changed." Should it now follow Round 38 ("because another program is using “Unit 1, Day 1”. Close any program that has this course open…"), as Windows does under Round 37 number 7?
4. Redo Remove Course turns the course's scheduled deploys off again (the step's own ops, after Undo set them again). Should its Obsidian question say so too, in the same place?
5. A Settings change's plain "Undo" refused for a reason other than a file in use (the setting changed since): still says nothing.

## Set aside

- A rename refused with an error not listed (EBUSY, a cloud provider's own) is called in use; log: "<file> is in use by another program".

## Tests run

Run 1: `TheWordsApprovedOn1217Tests`, `UndoSweepFindingsTests`, `RemoveCourseAsksAboutObsidianTests`, `UndoNewWebsiteAfterRollOverTests`, `DataRaceOptOutTripwireTests`, `AlertKeysTests`, `EditUndoCommandsTests`, `UndoLockedTreeTests`, `UndoOpKindsTests`, `UndoObsidianHoldTests`, `UndoDeployFolderAndFirstTests`: 172 of 172. Run 2 (the swap's paths): `UndoJournalCoreTests`, `JournaledStepTests`, `PublishStoppedPartWayTests`, `UndoActionStepsTests`, `UndoShadowPublishTests`, `UndoRemoveCourseStepTests`, `ScheduledDeployCleanupTests`: 121 of 121. `scripts/test_contracts.py` OK. Must-fail: `899-mac-e-mustfail.json`, 8 rows (not run).
