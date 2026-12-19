# #1071 D3a1 (Windows): Undo Deploy and Redo Deploy put a website back, through one seam

Writer, 2026-12-18. Started 19:05, hard stop 21:05. Base `origin/dev` 52bc7e991.
Brief: `vm-tools/briefs/2026-12-18-eve-win-D3a1-undo-deploy-puts-a-website-back.md`.

## What landed
- `Plantoir.Core/Undo/UndoWebsiteHost.cs` (new): `UndoWebsiteLive` (version / nothing / not answered),
  `IUndoWebsiteHost` with `Live`, `MakeLive`, `LiveAheadAsync` only, `UndoNoWebsiteHost` (answers nothing,
  calls nothing), `UndoWebsiteReadings` (a lock around a dictionary), `UndoWebsiteReadAheadHost`,
  `UndoWebsitePlace`, `UndoMovePlaces`. All copy the mac's `UndoWebsiteHost.swift` (5-59, 98, 121, 371, 438).
- `IUndoExternalPlaces.ReadWebsite(target, expecting)`: a default interface member answering cannot tell, so
  every existing place (and test fake) is unchanged; `UndoMovePlaces` answers it. The website family sits in
  front of `UndoAppExternalPlaces` (as the mac's `UndoMovePlaces` sits in front of `UndoAppPreferences`),
  not inside it: the readings belong to one move, and the app's router is made fresh per door.
- `UndoCheck.WholeStateOf`: the website case reads through `ReadWebsite` and maps D1b's `UndoVerdictOf`
  (cannot tell, changed since for a site gone). FolderDeploy is still cannot tell (D4a's).
- `UndoCheck.Plan`: a website leg is judged on its own: a first deploy (before null) is not readable until
  D4c; changed since joins the pages in the way (clears, ruling 13); "unknown" before on an Undo is
  `PlanResult.WebsiteBeforeUnknown` (reported after any change since, Round 34 number 3; clears); cannot tell
  keeps the list. Legs go to `Ready.Websites`, in op order whichever way the step moves.
- `UndoDoor.TargetsOf`: website legs first, before every file and whole op (`undo.deployStep.order`).
- `UndoSwap`: a website leg is read again just before it is set, through the readings; no answer is cannot
  tell now. The existing reverse of external writes sets an earlier leg back when a later one is turned down.
- `EditUndoWording.WebsiteWords`: the three alerts' contract words via `UndoDeployStep.AlertWords`; a
  CouldNotWrite or CannotTellNow on a website leg is the host alert naming that leg; a Redo changed since
  says nothing (Round 12 R1), trail line only.
- `EditUndoMenu.Move`: reads ahead every website of the head step (awaited, off the UI thread) BEFORE
  `UndoLeaseTaking.Move` takes the lock, and passes the places through (`UndoForThisProcess.Door(places)`).
  The host is `UndoNoWebsiteHost` until D3a2 passes the real one (the menu's new `website` parameter).

## The read-ahead host, as the mac's
Inside the lock `Live` answers from the reading, and asks the host only for a site never read ahead (the
mac's recovery case). `MakeLive` asks the host; taken, the reading becomes that version, so the swap's
re-read and a roll-back's re-read see it; turned down, the reading is forgotten.

## Tests
`UndoDeployWebHostTests` (15, new; `FakeWebsiteHost` in the same file). Not copied from the mac's 21:
the cut-off recovery and schedule tests (D3b), the request cap (D3a2), the record-offer and show-the-section
tests (the door-level tests here cannot see the window; the menu already shows a moved section's result
as for any section step). The lock test proves its probe sees a held lock, then counts every host
reading against it: none inside, two read ahead.
Classes run on vmb at 8385aa283: 583 passed, 1 skipped (pre-existing), of 584.

## Set aside (very unlikely; the mac's)
- The website changed between the reading and the swap: refused changed since ("undo or redo refused").
- A second leg failing and its setting back failing too (the journal's failed/interrupted).
- The host deleting the earlier version between menu and click (Round 9 Q3's second alert; "undo or redo refused").
