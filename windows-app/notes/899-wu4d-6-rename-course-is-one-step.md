# #899 Win-26: Rename Course is one Undo step (Windows copy of U4d-6 and U4d-6y)

Writer: Opus, 2026-12-13, started 19:39, hard stop 21:19 (the prompt's 100 minutes). Base: Win-25's head 2fd73efd8 (one stack). Branch `issue/899-wu4d-6-rename-course-is-one-step`.

## Old path, kept or dropped (listed before code)

`CourseRenamer.Rename` and its caller (`SidebarPane.xaml.cs`, Rename Course) at 2fd73efd8, in order:
1. Caller: Obsidian asked to quit when open; still open: "Obsidian didn’t close" / "{code} was not renamed, because Obsidian is still open. Close Obsidian, then rename the course again." KEPT (caller unchanged).
2. The new code normalised; `CourseCodeValidator.Problem` thrown as `InvalidOperationException(problem)`. KEPT, before anything is planned.
3. Empty or the same code: the quiet outcome, nothing done. KEPT.
4. Something already at `courses/<NEW>`: "There is already something called {newCode} in this working folder." KEPT.
5. The scheduler asked for this working folder's tasks of the course (`TaskScheduling.InFolder` + `SameCode`). KEPT, before the step.
6. `course_code` set in memory and `Configuration.Write` (whole file) FIRST; refused: "The course's settings could not be saved: {message}". CHANGED: planned as one `editJSON` named at the new place from the bytes read now (`PlanRecordOnDisk`), inside the step; the same sentence when the settings cannot be read or planned. The in-memory copy follows only once the step lands (`FinishRecord`).
7. `Directory.Move` with its put-back of the settings; refused: "The course's folder could not be renamed: {message}". CHANGED: the step's `move` op (listing by `ForMove`, Win-24), FIRST in the step; a refused step (or a listing that cannot be read) throws the same sentence with the step's reason. No put-back needed: the step is whole or nothing.
8. `BuildOutputLocation.MoveBuild` (best-effort, silent) after the rename. KEPT, only after the step lands.
9. Each task `TaskScheduling.Cancel`ed by its real name, then the trail line `ScheduledDeployTurnedOff` "turned off: the course was renamed to {newCode}" (old code, its section) per task turned off. CHANGED: each task one `external` op `scheduledDeploy:<task name>` from its value now to nothing, inside the step; a task whose value cannot be read is not planned and is named not turned off; a task the scheduler refuses to remove at the make is dropped from the step and the step made again without it (at most once per planned task), named not turned off. The trail lines KEPT, written after the step lands, one per task turned off. ALSO CHANGED (left out of this list until the Win-26 review, LOW 2): a task the scheduler listed but that is gone when it is read (`reading.NotSet`) used to go through `TaskScheduling.Cancel`, which failed with "cannot find" and named the section as not turned off; now it is skipped and the section is named as neither turned off nor not turned off (the Mac's `.notSet: continue`).
10. The outcome's stopped and unstopped lists, sorted, and `NoticeAfterRenaming`'s words. KEPT.
11. Caller: `RegisterVault` at the new path, `Workspace.Reload`, selection, refresh, the notice; any exception: "Could not rename course" with its message. KEPT.

## What landed

- `CourseRenamer.Rename` makes ONE step (`renameCourse`, made by `menu`, holds `course`, course the NEW code, no section): `MoveFolder` of `courses/<OLD>` to `courses/<NEW>` (listing by `ForMove`), then `PlanRecordOnDisk` of `course_code` named at `courses/<NEW>/course_config.json` from the bytes read now, then each scheduled publish one `external` op `scheduledDeploy:<task name>` from its value read now (`UndoScheduledDeployPlaces.Read`) to nothing. A place refusal (`couldNotWrite` naming a planned target) drops that op and makes the step again, at most once per planned schedule (the mac's `make(lettingGoOfUpTo:)`). After it lands: `FinishRecord`, `MoveBuild`, then one `ScheduledDeployTurnedOff` trail line per schedule turned off (today's words). No `Directory.Move` or `Configuration.Write` left in the file (grep).
- `UndoActionStep`: `SetExternal`, `ForgetExternal`, `PlansExternal`; external ops after the trees and before the recomputes, never counted in `pageCount` (the mac's makeAsOps); a step made without a record sets them through `UndoAppExternalPlaces` in the same swap. A refusal naming an external target is never looked for on the disk.
- `UndoFormat.ExternalFamiliesThisVersionKnows` gains `scheduledDeploy`.
- Ledger: `renameCourse` converted (`UndoActionStepsOnWindowsTests.Converted`, laid from the recorded folder move); `action-271` to `action-276` no longer held. `renameCourseWithASchedule` and `action-277` to `action-282` stay held (the mac's `{plist, script}` value).
- `UndoWriterScanTests`: `CourseRenamer.cs` row removed (no writing call left).
- Bytes: `course_config.json` after a rename equals today's write for an ordinary (mac-spelled) file; a HAND-SPACED file now keeps its spacing (only the code changes), where today's `Configuration.Write` re-spelled it (`AHandSpacedSettingsFileKeepsItsSpacing`). A refused rename now leaves the settings byte for byte (today's put-back re-spelled them).
- Still on the UI thread (Win-27).

## Runs (VM B; commit line checked after every sync)

- c7cb834a9 (tests first, pushed, compiles), `899-wu4d-6-classes.ps1 Own`: 5 failed, 1 passed of 6 (`TheBuiltSiteAndTheTrailFollowTheStep` passes against today's order, as it should: it asserts the outcome, the refused case pins the order).
- 2e8bbd0a6, `Own`: 6 of 6. `All` (the brief's 11 classes, `ModelTests`, `KeptCopiesTests`, `SharedRuleContractTests`, `NamedGapLedgerTests`): 563 passed, 0 failed.
- bb7ebc78d (ledger), `UndoActionStepsOnWindowsTests` 52 of 52; `All` 563 passed, 0 failed.

## Must-fail rows (written, not run)

`vm-tools/guest/899-wu4d-6-mustfail.json`, 5 rows, each `old` once at the head, ASCII only, each `new` read to compile: (1) the settings written before the step; (2) the member named at the old place; (3) a schedule cancelled outside the step; (4) `MoveBuild` before the step; (5) the trail line before the step. Rows 1, 4, 5 bite the refused case (refused at plan, the listing unreadable under a locked page).

## Left for a later piece (not built here)

- The stand-apart rule at Undo and Redo (Win-25's note): a `scheduledDeploy` op found changed since, whose moment has gone by, or that Task Scheduler refuses, is left apart (`leftApart`) instead of refusing the Undo. Windows' check has no `leftApart` yet; today such an Undo is refused whole (nothing changed). Split: one piece for `UndoCheck`'s plan (the op left out and named) and the outcome, with the contract's `leftApart` cases.
- Schtasks' own words (`LastRefusal`) on the sheet: the rename names an unremoved schedule in today's notice ("may still try to deploy under the old name") without schtasks' words, as today's did.

## Parked

None.

## Set aside

- A course with no `course_config.json`: today's rename wrote a new one; now the settings cannot be read and the rename is refused with today's "The course's settings could not be saved" sentence. A teacher reaches it only by deleting the file by hand.
- A settings file that is a link: NOT followed by the rename (corrected after the Win-26 review, LOW 3). The plan is made at the new place, which does not exist yet, so `FileALinkLeadsTo` returns that path unchanged and the `editJSON` names the link's own place after the move, as the Mac's `planRecordOnDisk(... at: destinationURL/...)` does.
