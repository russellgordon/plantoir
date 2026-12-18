# S5c (#949, Windows): Restore Section is one step

Start 04:38; hard stop 06:38.

Brief: `vm-tools/briefs/2026-12-17-win-S5c-restore-section-is-one-step.md`. Base 94de0ed46 (S5b's head, `dev` 3d51e59c2 in it). Branch `issue/949-s5c-restore-section-is-one-step`. No `contracts/` change. INTERIM-OK: no interim compatibility; the menu always passes its archive, so the step is always made in the app (a call with no archive, tests only, makes none).

## Scope as done: the menu half only

Token budget passed 60k before the assistant half started, so per the brief the assistant half (the button "Restore Section 2" with no question, key `restoreSectionInTheAssistant`, its held zips, the done line, `restoreSectionPutsItBack`, ledger rows `Reason899M6`, the `AssistSectionRestore` and `CourseRestorer.cs` scan entries leaving W9, `UndoMenuAssistantWindows`, the hand-over trail line check) becomes S5d. No interface touched here, so no HIG or Microsoft guidance read.

## As built (menu)

- `Undo/UndoRestoreSectionStep.cs` (new; the mac's `UndoRestoreSectionStep`): action `restoreFromBackup`, madeBy `menu`, holds `section`, section N. Ops: one `replaceContents` at `courses/<CODE>/section<N>`, `outside` from `UndoReplaceContents.OutsidePaths` (called, not copied; S5b's fix to it applies), before = the safety archive (`inZip` the course folder's name, listing `SectionListing` of the live course), after = the backup (listing of the staged payload), `leftOut` = `HoldWhatTheArchiveLeavesOut` (the whole course's, NOT filtered to `section<N>/` as the Mac does; only the section is swapped from it), no add-ons; then each planned page by `UndoLineOps.ForAFile`. Begin through `BeginOnly`; close `applied`; `interrupted` with the set-aside reason on `SectionRestoreStoppedPartWay`; else `failed`/`actionStopped` (left-out zip deleted).
- `CourseRestorer.RestoreSectionFromTheMenu(…, safetyArchive, undo)`: after every refusal, the unpack and `.staged`: plan the pages (`PlanPerSectionKeysFromTheMenu`), begin the step (another change under way -> Restore Section's existing `RefusedForAnotherChange` sentence and trail line; a list that cannot take it (`UndoStepRefusedException`) -> the restore goes ahead with no step, the Mac's u7-6b-2 shadow; no new sentence; whether the door writes "undo could not record a step" for a `BeginOnly` refusal was not checked), record `journalStep`, swap with `ownStep`, `WritePlannedKeys` inside the lock (written only where the bytes still read as planned, else counted not saved). Files outside the section's folder that the restore replaces are left out of the plan.
- `SwapSectionHoldingTheList` takes `ownStep` and hands it to `UndoRestoreSetAside.SwapHoldingTheList`.
- `MenuSectionRestore.Run` passes the archive it made.
- The settle (`isTheMenus`) still calls the old `RestorePerSectionKeysFromTheMenu`; the Mac made it one walk. Not changed.
- Scan: `UndoRestoreSectionStep.cs` entry (1, door).

## Old path, kept or changed (the Mac's 14 points)

1-5, 7, 9-13: kept (no line of them changed). 6: CHANGED, plan then write. 8: kept, all but the restore's own step. 14: added, the begin and close.

## Tests

`UndoRestoreSectionStepTests` (new, 6, of the Mac's 11 in kind): one step of the section and its op (outside expected as the contract's: no links checklist, the published-pages folder in); the shared page in the step; Undo and Redo byte for byte (whole course); not set aside by its own swap; a failed swap closes failed; a refused restore makes no step. Tests first bab1b72c7 (red by build: `safetyArchive:`/`undo:` absent; not run red by the writer).

## Must-fail rows

`windows-app/notes/949-s5c-mustfail.json`: 9 rows, each `old` found once at 8210bb074. Not run. Not written: "the menu passes no archive" (no test drives `MenuSectionRestore.Run` with a list; that wiring is unproven by test). Short of the brief's 12: the assistant's rows go with S5d.

## Not done (unproven)

- The assistant half (S5d).
- No kill test of the step across the swap; no test of a page changed between plan and write (set aside); no `MenuSectionRestore.Run` test with a step.
- `leftOut` not filtered to the section.

## Questions for Russell

- none

## Set aside

- A shared page edited between the plan and the write in the lock: not written, counted as not saved, Undo greyed for it. Trail: the restore's "pages not saved" line.
- A section folder missing when the assistant restore begins: the before zip holds only outside files (S5d's). Trail: "undo could not record a step" if the zip fails.
- A CR LF page under `.publish_state/section<N>.published-pages/`: the assistant route rewrites it, the menu route does not.

## Runs (VM A)

- `s5c-1` at 8210bb074 (14 classes): 187 of 193, 5 failed: the scan count (CourseRestorer.cs 20 -> 21, fixed), three menu tests whose list could not take the step and the restore refused (fixed: the restore goes ahead with no step, as the Mac), and `SectionSwapTests.AWayBackThatDoesNotFinish...` (below).
- `s5c-2` at 3f1b96dd1 (S5b's 4e193af50 merged in; 15 classes, the 14 plus UndoReplaceContentsSectionShapeTests): 195 of 197, 1 failed, 1 skipped. The one failure is `SectionSwapTests.AWayBackThatDoesNotFinishKeepsTheSetAsideFilesBesideTheBackupsAndSaysWhere` ("the file the way back could not move is kept"), the assistant route, which this piece does not change.
- `s5c-3` at 94de0ed46 (S5b's old head, without this piece), SectionSwapTests: the same test fails the same way (13 of 14). Explained and unrelated: it predates S5c.
- Not run: ContractTests, AssistTests, AssistSectionRestoreTests (the assistant half), OneSectionRestoreTests (does not exist on Windows).
