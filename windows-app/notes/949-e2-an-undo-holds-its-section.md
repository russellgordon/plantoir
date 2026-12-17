# #949 E2 (Windows): an Undo holds its step's section while it runs, and is greyed while another holds it

Writer started 04:29 on 2026-12-17; hard stop 06:29 (brief: 120 minutes); hand-back by 06:15.
Branch `issue/949-e2-an-undo-holds-its-section` from `origin/day16/win-next` d013412a9 (E1a to E1f with their review fixes).
INTERIM-OK: Russell never uses an unfinished build; nothing here is a switch or a "meanwhile".

## Split taken: E2a here, E2b owed

The brief's split point. This branch is E2a: the hold rule, the take, the
menu's greying, recovery's holds, M2's hold. **E2b owes "nothing starts while
undoing"** (u7-12b): `CourseActivity.SectionIsBeingUndone(folder, course, section)`
and `CourseIsBeingUndone`, the callers greyed section-precise (Preview, Deploy,
the section's menu items, Rename, Restore, Back Up Now, Course Settings' Save)
through `SubjectMenuRules` and the section window, `UndoNothingStartsWhileUndoingTests`,
and must-fail row 5 (Preview not greyed while its section is undone). The
question's data is already here (`CourseActivity._undoMoves`).

## Premise check (one line each)

- Preview being BUILT: exists (`CourseActivity.BeginPreviewBuild`, section). Held.
- Preview only up: exists (`PreviewLeases`, and another program's `preview` lease). Holds nothing (M4).
- Deploy: exists (`CourseActivity.BeginPublish`, section). Held.
- In-app assistant at work: exists (`AssistActivity.ReportWork` / `IsWorking`, section). Held; its server's `assist` lease is another program's and holds the course.
- Whole-course restore: exists (`CourseActivity.BeginRestore`). Held.
- Copy of the course into a backup: zipping was the window's own mark only (`SidebarPane._zipping`); Core had no record. Added `CourseActivity.BeginCopy`, taken inside `CourseArchiver.BackUpCourse`, so every zip of a course holds it (Back Up Now, both restores' archives, a step's backup).
- Rename Course / Rename folder: exist (`FolderRenameClaim`, one per code). Held course-wide.
- Rename Unit Word: the rename exists, no record of it ran. Added `CourseActivity.BeginUnitWordRename`, held for `UnitWordRenamer.Rename`'s whole run.
- Another Undo of this copy: new (`CourseActivity.BeginUndoMove` / `EndUndoMove`).
- Another program's lease: `WorkLease.LiveLeasesOfOthers`; any kind but `preview` holds. A Windows lease file names no sections (#868, `Reason868Sections`), so another program's lease holds the whole course; no `holdCases` row needs a section-precise outside lease, so none stays held.
- The Undo's own lease for other programs: a `build` lease file of the course (course-wide for the same reason).

## What was built

- `Plantoir.Core/Undo/UndoStepLease.cs`: `UndoStepLease` (`Of`, `Meets`), `UndoHoldsInThisCopy.Now(excluding)`, `UndoLeaseCheck.IsHeld`, `UndoLeaseTaking.Move` (recover holding, judge with holds, named step, held → another change, take, look again, move, let go in `finally`; seams `AfterTheJudging`, `AfterTheTake`), `UndoRecoveryLeases.RecoverHolding` / `StepsRecoveryMayMove`.
- `Plantoir.Core/Models/CourseActivity.Undo.cs` (partial): undo moves, copies, Unit word renames, `UndoHoldsNow`, the event `UndoHoldsChanged`.
- `UndoMenuJudged.Lease`, `IsHeldElsewhere`; `UndoMenuReading.WithHolds` (greyed, title kept, `Seq` dropped by `Shown`).
- `EditUndoMenu.Move` goes through `UndoLeaseTaking.Move`; `UndoForThisProcess.RecoverAtLaunch` through `RecoverHolding` (so `UndoLists.RecoverEveryListAtLaunch` holds).
- The redraw: `EditMenuUndo.ListGivenBack` is also raised on `CourseActivity.UndoHoldsChanged` (a build, a copy, a Unit word rename, an Undo, begun or ended), `PublishChanged`, `FolderRenameChanged` (renames, restores) and `AssistActivity.Changed` (an assistant's turn): an event at each, no timer. Another program's lease is read at the next refresh point (activation, a list change, a hold here).

## Ledger rows let go

`UndoHoldCases` (all 22, the table key removed), `UndoMenuAnswerCases` "a step whose section something else holds" (replayed through `WithHolds`). `Reason899U7_12` and `Reason949E2` removed.

## Parked

- None that needs words: no new sentence; a refusal backstop is today's `AnotherChangeIsUnderWay`.

## Set aside

- Two copies choosing Undo of one course in the same instant: each takes, looks again, finds the other; both answer another change is under way. Reached by two Plantoir windows of two installs on one folder. Trail line: none (a refusal writes no line, E1's rule); a second try works.
- A section step while another program builds a sibling section is greyed on Windows (outside leases are course-wide until #868). Reached by Claude Code building section 2 while section 1 is undone. Trail line: none; greyed for the seconds of the build.

## Runs (VM B, on the director's word; VM A was held)

- Tests first 5792d6a75 (the take stubbed): UndoHoldCasesTests, UndoLeaseTakingTests, UndoRecoveryHoldsTests: RED, 6 of 10 failing (every not-available hold row; judging and menu backstops ended Undone; no lease seen while it ran; no exception through the hold; recovery held nothing).
- Head af2b29039: UndoHoldCasesTests, UndoLeaseTakingTests, UndoRecoveryHoldsTests, UndoMenuAnswerCasesTests, EditUndoMenuTests, EditUndoCommandsTests, SubjectMenusContractTests, NamedGapLedgerTests, WorkLeaseContractTests, UndoForThisProcessTests, UndoListPerFolderTests, ContractTests, DateTextTests, CourseSettingsHeldFileTests: 137 passed, 0 failed.
- Source readers and neighbours: BackupOccasionTests, BackupProblemTitleTests, FolderRenameCloseTests, FolderRenameHaltTests, FolderRenameWalkTests, LauncherRulesContractTests, SmallBackupSentenceTests, UndoWriterScanTests, CloudflareAccountInSettingsTests, EditMenuWindowTests, EditUndoMenuSettingsStepTests, NoBackupShowsASizeTests, ScheduledDeployCancellationTests, SmallBackupListingTests, UndoDeleteBackupStepTests, UndoMadeFolderCheckTests, UndoOneModeTests, UndoUnitWordRenameStepTests, UnitWordRenameContractTests, BackUpNowHeldFileTests, BackUpNowCouldNotBeSavedTests, CourseArchiverWalkTests, CourseRestoreGreysTests, CourseRenameUnderWayTests, AssistantRefusesDuringARenameTests, ActivityTrailWiringTests, QuitConfirmationTests, PreviewCommandTests: 235 passed, 1 skipped, 0 failed.
- No `PreviewLease*Tests` class exists; WorkLeaseContractTests is the lease class.

## Must-fail rows

`windows-app/notes/949-e2-mustfail.json`, 6 rows (brief rows 1, 2, 3, 4, 6, 7), each `old` found exactly once (checked by script). Row 5 (Preview not greyed while undone) is E2b's. Not run by the writer.

## Gates

Windows suite at the merge window. No Mac gate: `contracts/` unchanged.

## Self-check

Every exit lets the lease go (`finally`; recovery's too) and the list's lock is the door's own as before; nothing waits on a timer or runs on the UI thread (judging and the move on the thread pool); greyed items keep their titles; no new sentence.
