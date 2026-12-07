# W8b-19a4c: the Links checklist offer and Get Ready's Go and Undo refuse while a folder is renamed (#899, Windows #949)

Brief: `vm-tools/briefs/2026-12-06-899-w8b-19a4c-links-offer-and-get-ready-refuse.md`. Base: 19a4b 0f58b6ce6 (already holds `origin/dev` 986fa1187). Tests first 6f69e3d9d; code 32b13b2b4. **`contracts/` changed: one clause.**

## Built

- **The Links checklist offer** (`LinksChecklistDialog.cs` `OfferAsync`): `CourseActivity.FolderRenameRefusal(workspacePath, course.Code)` asked first, before the deploy question and before the sheet is opened, offered or noted (`AssistWorkspace.NoteOffered` not reached); asked again after the answer, just before the second deploy question, so nothing is published. Each returns the sentence in the place `LinksChecklistWording.DeployUnderWay` is returned; the callers show it as today.
- **Get Ready's Go** (`StartOfYearDialog.cs` `Go`): the one function first, before `IsPublishing`; refused, the trail line `ActivityTrail.Event.StartOfYearNotDone` "did not get ready for the start of the year from the app — nothing was changed (folderRenameUnderWay)" and the sentence returned. `PrepareForStartOfYear` is not reached: nothing written, no backup.
- **Get Ready's Undo** (`StartOfYearDialog.cs` `UndoAsync`): the one function after the two "the undo has ended" checks (unchanged) and before `IsPublishing`; and again after the sheet's answer, immediately before `AssistWorkspace.UndoStartOfYear`. A refusal puts nothing back and does not end the session undo.
- **Contract clause**: `activityTrail.mustRecord` "start of the year not done" `carries` now lists `folderRenameUnderWay (Windows since #899 W8b-19a4c; the Mac owes it)`; `ActivityTrail.cs`'s `StartOfYearNotDone` comment says the same.
- **Low 1** (19a2 review 2): `RebuildPreviewAsync` answers the rename sentence before the alert is awaited (`_ = ShowPreviewRefusal(renaming); return renaming;`), as `RunTheAutomatedStart` sets `decided` before it shows. `ShowPreviewRefusal` goes through `ShowDialogSafelyAsync`, which catches, so the discarded task never throws.
- **Low 2** (19a3 review 2, wording): `AssistToolRunner.cs` comment and `AssistantRefusesDuringARenameTests` summary now cite the Mac's `AssistSiteWork` 161 and 278 for the tools, its `bringThePreviewUpToDate` reached by `rebuild_preview` only.
- **Behaviour tests**: not reachable without a window. `Plantoir.Tests` references `Plantoir.Core` and `Plantoir.Mcp` only, not the WinUI app where `LinksChecklistDialog` and `StartOfYearDialog` live, so `Go` stays private and the tests read the source: the entry-point rows, a test that every deploy question in the three acts has its own rename question since the previous one, a test that Undo asks again between `await show(` and `UndoStartOfYear(` with no `StartOfYearSessionUndo.End(` in between, and a test that Go's trail line with `(folderRenameUnderWay)` comes after the ask and before `PrepareForStartOfYear(` and that the contract's `carries` holds the reason.
- **Interface reading.** Microsoft Learn, Dialog controls: "Use dialogs to notify users of important information or to request confirmation or additional info before an action can be completed." and "There can only be one ContentDialog open per window at a time." Apple HIG, Alerts: "Use alerts sparingly." and "If you need to provide only information, prefer finding an alternative way to communicate it within the relevant context." Followed: no new dialog or alert; each refusal is the sentence returned where the act already returns its deploy refusal, and the callers show it exactly as today. No new surface, button, question or confirmation.

## For PROGRESS

W8b-19a4c: the Links checklist offer and Get Ready's Go and Undo refuse with `renameFolderUnderWay` through the one function while a Rename folder holds the course; all three are entry points of `FolderRenameRefusalTests`; Go's trail reason is `folderRenameUnderWay`.

## For documentation 12

- The Links checklist offer: refused before it is offered and again at its Publish press, with the rename sentence, while a Rename folder holds the course.
- Get Ready's Go: refused at the press with the rename sentence; nothing written, no backup; the trail records `folderRenameUnderWay`.
- Get Ready's Undo: refused as the sheet opens and again at its Undo press; nothing put back; the undo stays available for after the rename.

## For the director

- The Mac owes the five acts of ruling 1 (Copy a Page into the course, Rename Unit Word, the Links checklist offer, Get Ready's Go and Undo) and the trail reason `folderRenameUnderWay`, as the contract clause says.

## Tests first, red

At 6f69e3d9d (VM A), `FolderRenameRefusalTests` 7 failed of 25: `EveryEntryPointAsksTheOneRefusalBeforeItAsksOrWrites`; `EachDeployQuestionHasItsOwnRenameQuestionJustBeforeIt` (all three rows: Links, Go, Undo); `GetReadysUndoAsksTheRenameAgainAfterTheSheetsAnswer`; `GetReadysGoRefusedForARenameWritesTheTrailLineWithItsReasonBeforeAnythingIsWritten`; `RebuildPreviewAnswersTheRenameBeforeTheAlertIsAwaited`.

## Must-fail lines

`vm-tools/guest/899-w8b-19a4c-mustfail.json`, five rows, each `old` found exactly once at 32b13b2b4 (checked by script), each tested by `FolderRenameRefusalTests`: the Links first ask moved below its deploy question; the Links second ask removed; Go's ask removed; Undo's second ask removed; `RebuildPreviewAsync` awaiting the alert again. Run by the clerk.

## Runs (VM A)

- 32b13b2b4, unit, the brief's classes (filter `~ContractTests` matches every contract class, so the run is wider than the list): 1631 passed of 1632. The one failure, `PublishAndLauncherContractTests.EveryQuestionTheMacDeployLauncherAsksIsGuardedAtTheTopLevel`, reads the Mac's `deploy.sh`, which this piece does not touch; recorded, not chased.
- 32b13b2b4, app (`774-app-build.ps1`, x64 Debug): Build succeeded.
- VM A parked on its 02 and suspended; lock released (it named this branch).

## Parked questions

None.

## Self-check

1. One invariant; Copy a Page, Unit Word, Get Ready's sheet opening, greying, the UI class and the Mac untouched.
2. One function: the three acts call `CourseActivity.FolderRenameRefusal` at every place they ask `IsPublishing`, the rename first (a test); `git grep CourseIsRenamingAFolder` shows only `CourseActivity.cs` (the function and 19a1's calls).
3. The sentence by key through the function; the trail reason `folderRenameUnderWay`; the contract clause and `ActivityTrail.cs`'s comment agree.
4. Nothing offered, noted, written, backed up, put back or ended by a refusal.
5. No new surface, no invisible control, no confirmation.
6. The tests-first commit compiles (it ran); its red tests are named above.
7. Every must-fail `old` occurs exactly once at 32b13b2b4.
8. Both riding lows done (low 1 with a test; low 2 comment only).
9. No run going; only my own lock taken and released; VM A parked.
- No ledger row; `NotEntryPoints` holds no "not among this piece's acts" row; no Mac change.
