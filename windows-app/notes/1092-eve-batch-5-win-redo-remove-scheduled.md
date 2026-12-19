# #1092 eve batch 5 (Windows): Redo Remove Course's Obsidian question says the course's scheduled deploys (Round 39 number 3)

Started 01:39 on 2026-12-19; hard stop 03:09. Base a6fdcaab1 (`origin/base/eve-batch-5-on-e3f`). VM A (`vma`), lock owner `web5`.

## What landed
- `UndoObsidianHold.RedoRemoveCourseWithScheduledDeploysWords`: the contract's `redoRemoveCourseObsidianQuestionWithScheduledDeploys`, letter for letter.
- `UndoObsidianHold.QuestionText(Request)`: the question as it is asked now. For Redo Remove Course it reads, at the Redo, the course's deploys set for later in this working folder by Remove Course's own rule (`ScheduledDeployRemoval.ScheduledSections`, the course being its folder's name and the working folder the folder's grandparent, as the Mac's batch 4 does) and fills `{scheduledDeploys}` with Remove Course's own sentence (`ScheduledDeployRemoval.ConfirmationCourseRemoved`); none set: the plain Redo row. Every other question is unchanged.
- `EditMenuUndo.ObsidianFor` (the Edit menu and "redo that") asks `QuestionText(request)`. Title, buttons, Escape, Cancel and "did not close" are E3f's, unchanged.
- Ledger: `Reason1071EveBatch1RedoRemoveCourseQuestion` and its `UndoWordingHeldHere` row removed.

## Tests (in `RemoveCourseAsksAboutObsidianTests`, now in the `SharedActivityState` collection for its stand-in scheduler)
`RedoWithAScheduledDeploySaysItInTheQuestion` (one section, several), `RedoWithNoScheduledDeployAsksThePlainQuestion`, `RedoReadsTheDeploysAtTheRedo`, `TheRowIsTheContracts`. No real Obsidian and no real scheduled task: vaults handed in, `FakeScheduler`.

Seen red at the tests-first commit 97f6c1e9e (stubs only, so it compiled), VM A: 3 of 19 failed (`RedoReadsTheDeploysAtTheRedo`, `RedoWithAScheduledDeploySaysItInTheQuestion`, `TheRowIsTheContracts`); `RedoWithNoScheduledDeployAsksThePlainQuestion` passed at once (the plain question was already right).

Must-fail rows (7, not run by the writer): `vm-tools/guest/1092-eb5-mustfail.json`.

## Set aside
- Deploys that cannot be read at the Redo (the scheduler does not answer): the plain question's own rule decides, as Remove Course's.
