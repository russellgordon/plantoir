# 899 Mac E, Round 38

Started 07:21 (hard stop 09:11).

Base a5fccc5fc. Branch `issue/899-mac-e-round-38`. Apple HIG, Alerts, read live 2026-12-18 (through `alerts.json`): "If the title is a complete sentence, use sentence-style capitalization and appropriate ending punctuation"; "keep it as short as possible, using complete sentences". The in-use sentences are shown the way the other Undo refusals are (the menu's alert, title the first sentence, message the second; the window's line), no new control.

## Done: Round 38 numbers 1, 8 and 9 (what the Mac says when a change could not be made)

- Round 38 number 8 (Russell, about 08:00): on a Mac one program cannot stop another changing a file, so the Mac has no "in use by another program" case. The four `…InUseBy…` sentences are Windows only; the Mac never says them and never names a program (the review's HIGH 1). The naming code (`isInsideAVaultOpenInObsidian`, `inUseParts`, `obsidianProgramName`, `inUseByAProgram`, `inUseByAnotherProgram`, the `openVaultPaths` / `workingFolderPath` parameters of `whatToSay` and `couldNotGoAhead`) is gone.
- For a file that is not the teacher's own (and a Settings change's plain item, "this change"), `EditUndoWording.wordsForAFileNotTheTeachers`: EPERM says `editUndoFileLocked`, EACCES / EROFS `editUndoFileReadOnly` (Round 38 number 9, `UndoWriteProblem` on `couldNotWrite`, set only by `UndoSwap.refusal(forAFailedChangeOf:failure:)`), a cause the Mac cannot tell (`fileIsInUse`) the plain fallback `editUndoCouldNotTellWhy`; Redo by the same pattern. A full disk says `editUndoDiskFull`. The staging write beside a file and the kept copy of the old one now keep their error number (`UndoSwap.refusal(forAFailedWriteBeside:failure:)`, `refusal(forAFailedChangeOf:failure:)`), so a read-only folder says read-only (re-review MEDIUM 1); a write whose cause is still not told (`.notTold`, for example a tree that could not be made) and a file that could not be read just now (`cannotTellNow`, re-review LOW 1) say the plain fallback. A Settings change's plain item still says nothing for those two (it writes only this Mac's preferences).
- A teacher's page, folder or file keeps Round 33's "“X” could not be changed"; the settings file keeps "this course's settings".
- A delete Undo must make (no staged copy) reads its error number too (`UndoSwap.removeAndTellWhyNot`, review LOW 1), so a Finder-locked file says "locked".
- The sentences are Swift copies, compared letter for letter with the contract by `TheWordsApprovedOn1217Tests` and `UndoSweepFindingsTests`, as every other Undo sentence is (the app does not read `undo.wording` at run time).

## Done: Round 38 number 2

`removeCourseObsidianQuestion(scheduledDeployWarning:)`: the plain question's own sentence (`warningForConfirmation`, same condition: a deploy set for later in this working folder), in its own paragraph above "Proceed, closing Obsidian for you?"; the sentence before it then ends its paragraph at "should be closed.". Without one the question is as before. Redo Remove Course: not changed (see Questions).

## Done: Round 38 number 4

"The new website wasn't deleted." in the contract, `UndoNewWebsiteAfterRollOver.notDeletedTitle` and its two tests.

## Done: Round 38 number 6

`DataRaceOptOutTripwireTests` counts `@preconcurrency` (pattern `@preconcurrency\b`), zero allowed in app and tests; `1094-opt-outs.md` updated.

## Help and documentation

None changed: no page in `help/` or `documentation/09-mac-app.md` quotes or contradicts these sentences (searched 2026-12-18).

## For Windows

- Added `undo.wording.editUndoInUseByAProgram`, `editRedoInUseByAProgram` (`{action}`, `{program}`), `editUndoInUseByAnotherProgram`, `editRedoInUseByAnotherProgram` (`{action}`), objects `inUseProgram` (placeholder, `obsidian`) and `inUseSettingsChangeAction` (`words`: "this change"). WINDOWS ONLY (Round 38 number 8): say them for a file in use, Windows' own detection filling `{program}`.
- Added, MAC ONLY (Round 38 numbers 8 and 9): `editUndoCouldNotTellWhy`, `editRedoCouldNotTellWhy`, `editUndoFileLocked`, `editRedoFileLocked`, `editUndoFileReadOnly`, `editRedoFileReadOnly` (`{action}`). Windows: hold them in `NamedGapLedger`.
- Added `removeCourseObsidianQuestionWithScheduledDeploys` (`{scheduledDeploys}` = `confirmationCourseRemovedOneSection`/`SeveralSections`); prose in `removeCourseObsidianWhy`. Windows: compose its Obsidian question from it when the course has a scheduled deploy.
- Changed `undoRollOverNewWebsiteNotDeletedTitle`: now ends with a full stop. Windows: its constant gains the stop.
- Tests likely red until then (by grep): `UndoWordingHeldHereTests`, `NamedGapLedgerTests` (new keys neither said nor held), `ContractTests`, any test holding the title's old words.

## Questions for Russell

1. A file of Plantoir's own that could not be read just now (`cannotTellNow`, for example a cloud file not downloaded) says the plain fallback for now; one whose kept copy is gone (`contentMissing`) says nothing. Proposed for the first: "Plantoir could not undo Publish Pages, because one of this course's files could not be read just now. Wait a moment, then choose Edit > Undo again." (no proposal for the second: its own words).
2. A teacher's own page that could not be changed for a reason the Mac cannot tell still says Round 33's "“Unit 1, Day 1” could not be changed." Keep it (it names the page), or say the plain fallback?
3. Redo Remove Course turns the course's scheduled deploys off again (the step's own ops, after Undo set them again). Should its Obsidian question say so too, in the same place?
4. A Settings change's plain "Undo" refused because the setting changed since: still says nothing.
5. The course's own settings file (review LOW 2) still says "because this course's settings could not be changed. Wait a moment, …", whatever the cause, before the locked, read-only or fallback sentences. Windows says "because OneDrive is using this course's settings" (Round 37 number 7). Should the Mac's settings file say the locked / read-only sentences when it can tell, and the fallback otherwise?

## Set aside

- A rename refused with an error not listed (EBUSY, EIO, a cloud provider's own) is `fileIsInUse` inside (the plain fallback on screen); its trail line still says "<file> is in use by another program" (the trail is not the teacher's sentence; not changed).

## Review fixes (2026-12-18, after `2026-12-18-review-899-mac-e.md`)

HIGH 1 (by Round 38 number 8: no in-use case on the Mac, no program named), MEDIUM 1 (row 8 now removes `"@preconcurrency",` from `optOutSpellings`, so the `contains` assertion fails), LOW 1 (the delete's error number), LOW 2 (question 5). Round 38 number 9's two sentences added. Must-fail rows 1, 2, 3, 4, 8 changed, rows 9 to 11 added; 11 rows, not run.

Fix round 2 (re-review): MEDIUM 1 and LOW 1 fixed; must-fail row 3's find updated, row 12 added (the staging write's number dropped); `899-mac-a-mustfail.json`'s disk-full row follows the renamed `stagingFailure`. 12 rows, not run.

## Tests run

Run 1: `TheWordsApprovedOn1217Tests`, `UndoSweepFindingsTests`, `RemoveCourseAsksAboutObsidianTests`, `UndoNewWebsiteAfterRollOverTests`, `DataRaceOptOutTripwireTests`, `AlertKeysTests`, `EditUndoCommandsTests`, `UndoLockedTreeTests`, `UndoOpKindsTests`, `UndoObsidianHoldTests`, `UndoDeployFolderAndFirstTests`: 172 of 172. Run 2 (the swap's paths): `UndoJournalCoreTests`, `JournaledStepTests`, `PublishStoppedPartWayTests`, `UndoActionStepsTests`, `UndoShadowPublishTests`, `UndoRemoveCourseStepTests`, `ScheduledDeployCleanupTests`: 121 of 121. `scripts/test_contracts.py` OK. Must-fail: `899-mac-e-mustfail.json`, 8 rows (not run).

Run 3 (after the review fixes and Round 38 numbers 8 and 9): run 1 and run 2 classes plus `CourseRenamerTests` (19 classes): 305 of 305. `scripts/test_contracts.py` OK. Must-fail: 11 rows, not run.

Run 4 (fix round 2): the same 19 classes: 307 of 307 (`UndoCoreChecks.keepingTheOriginalWithNoRoomIsCouldNotWrite` now expects the kept copy's disk full / read-only). `scripts/test_contracts.py` OK. Must-fail: 12 rows, not run.
