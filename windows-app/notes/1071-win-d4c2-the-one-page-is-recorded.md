# #1071 D4c2 (Windows): the one page an Undo stood in is recorded, and Redo and recovery judge by it

Writer, 2026-12-19. Started 00:33, hard stop 02:23 (110 minutes). Base ec9bae952 (D4c1's head).
Brief: `vm-tools/briefs/2026-12-18-eve-win-D4c2-the-one-page-is-recorded.md`. Tests first: 32feecf25 and 7a375b38d (red: did not compile, `UndoFoldedStep`/`UndoLine` have no `StoodIn`).

## What landed
- Format (`UndoFormat.cs`): `UndoLine.StoodIn`, read from `undoing` and `undone` only, the contract's `eventKeys.stoodIn` letter for letter (`{target: {site|project, version}}` at the line's top level, as the Mac's `UndoEventLine.stoodIn`); a value that is not an object of objects, or the key on any other line, is passed over.
- Fold (`UndoFold.cs`): `UndoFoldedStep.StoodIn`, the newest per target, kept from every `undoing`/`undone` line whatever the line does to the step's place (the Mac's `UndoFold.swift` 395). A second `undoing` on a step already undoing was already ignored by the state switch, so it moves nothing.
- Writing (`UndoDoor.cs`): Netlify's drafts on the `undoing` line; at a Cloudflare upload a second `undoing` line naming it (written under the list's lock from the swap, through `UndoMovePlaces.WriteAtTheUpload`); every one page made on `undone`. A second line not written goes to the support log as the Mac's, letter for letter: "Undo met an error naming the one page at its upload: <kind>. The undone line names it instead."
- Judging: `IUndoExternalPlaces.StoodIn(target)` (default null); `UndoMovePlaces` answers this move's one page, else the step's recorded one (`NoteRecorded`). The door notes `record.StoodIn` before the check. `UndoCheck.WholeStateOf` passes it to `UndoDeployStep.UndoVerdictOf`; a Redo of a first deploy expects the one page in the swap (the Mac's `expected = stoodIn`). D5b's asking (`UndoRedoChangedSince.ReasonFromTheHostAsync`, now given the folded record) passes it to `RedoVerdictOf`, so the menu and the move agree: Redo Deploy after an Undo of a first deploy is offered and puts the first deploy back.
- Recovery (`UndoWebsiteRecovery.SettleAsync`): each cut-off step's recorded one page is noted, so an Undo cut off after its page went live is settled undone (the contract's row 3), not "changed by hand"; with no page named it is not settled as undone.
- Riders: the Job Object kills its tree when its last handle closes (`UndoProcessTree`, read back by `KillsOnClose`); the one page's folder must lie directly inside the builds folder, else it is never made or removed (`UndoOnePage.LiesInsideTheBuildsFolder`).
- Ledger: the `NamedGapLedger.cs` comment says `stoodInCases` is replayed by `UndoFirstDeployStandInTests.TheStoodInCasesFoldAsTheContractSays`; `Reason1071D4d` dropped.

## Not done (out of budget)
- Item 5 (a Cloudflare upload whose answer was lost, read back under the lease and recorded) and the second half of item 4 (`OnePageLive`, the one page known by Cloudflare's "Plantoir one page" message when the lines name none). The brief's tests `ACloudflareUploadWhoseAnswerIsLostIsReadBackAndRecorded`, `ACutOffCloudflareUndoIsKnownByTheOnePagesMessage`, `TheOnePagesMessageIsReadFromCloudflaresAnswer` are not written.
- Rider (2), a test proving the wait on the Job Object with a stub child holding the output pipe, is not written.
- D4c1 review low (3) left, as the director said: on both platforms the launcher uploads to the section record's site and checks the step's site only afterwards.

## Tests
VM B at 74c60f759 (see the hand-back for the last run). Classes: UndoFirstDeployStandInTests, UndoWebsiteRecoveryTests, UndoDeployWebHostTests, UndoFormatTests, UndoDeployStepTests, UndoWriterScanTests, NamedGapLedgerTests, UndoDeployGreyedTests, EditUndoMenuTests, UndoWebsiteHostOverHttpsTests. The x64 app built (exit 0) at 75f2220b5.
Must-fail rows: `vm-tools/guest/1071-wd4c2-mustfail.json`, 11 (the brief's row 6, the message matched loosely, is not there: the message reading is not built); not run here.

## Set aside (very unlikely)
- Two cut-off website steps naming the same target with different one pages in one settling: the places hold one per target, the newest noted. No line shows it.
