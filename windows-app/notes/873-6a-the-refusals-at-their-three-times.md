# 873-6a: a whole-course restore is refused, in one order, before the archive, after it, and immediately before the swap (#873, the mac's #909), 2026-12-07

Branch `issue/873-6a-the-refusals-three-times`, stacked on `issue/873-5-a-settle-moves-only-its-own` at 16a4ab3e2. Tests first: 35a1d8e7c. Code: 4cf0cc125.

## For PROGRESS

- Built, in `Plantoir.Core/Models/CourseRestorer.cs`: `WholeCourseRefusal` holds all six refusals and `WholeCourseRefusalFacts` all six facts (`UnsettledRestore`, `EarlierRestoreLeftOver`, `BuildingElsewhere` new, defaulting to false); `FirstWholeCourseRefusal` asks them in `refusalWhy`'s order; `ContractNameOf` names all six; `RefusalSentence` gives each its own sentence by key; `RefuseIfAnyApplies` is the one ask, thrown as `RestoreException`.
- `WholeCourseRefusalFactsNow(folder, code, ownStaging, claim)`: the records through `RestoreSettle.UnsettledRecord` (new; 4a's `FactsOf` and 5's `RecordFile` and `ClaimedByALiveSettler`, never a second reading), and `BuildingElsewhere` from `WorkLease.InTheWay(Asker.ABuild, …, claim)` with the restore's own build claim.
- `RestoreWholeCourse`: a course-wide `WorkLease.Take(…, Building)` right after `CourseActivity.BeginRestore` and before the first ask, disposed however it ends; asked before the archive (nothing archived), after it (`JustAfterTheArchive` test seam; the archive stays), and through `RestoreSwap.Hooks.BeforeTheSwap`, which `RestoreSwap.Restore` calls with its own staging folder after the archive's flush and before the arrival is decided; a throw there goes to the engine's catch, which removes the staging, and nothing has moved.
- The Archived whole course (`CourseRestorer.Restore`, an arrival): the same lease and the same function, asked before the unpack and at `BeforeTheSwap`. No archive is made on that route, so it has no second ask.
- The click (`SidebarPane.AskWhichRestore`): its one read of the facts now also shows the three new refusals, before the confirmation, in the alert a restore's failure is said in (`BackupProblemTitle.Restoring`) with `RefusalSentence`. Every later ask is said by `RestoreWholeCourse`'s catch at the same alert.
- `RestoreWholeCourseWording.AnEarlierRestoreDidNotFinish`.
- Ledger: `faultCases` "refused immediately before the swap" and `wording.anEarlierRestoreDidNotFinish` out; `Reason873Refusals` now names only 6b's space check.
- `FolderRenameRefusalTests.TheWholeCourseRestoreRunIsRefusedWithTheSentenceAndWritesNothingWhileARenameHolds` makes `courses\.internal\activity` before it takes its picture: the lease taken first makes that folder.

## For documentation 12

A whole-course restore takes a course-wide build lease first, then asks one refusal function, in `refusalWhy`'s order, before the archive, after it, and immediately before the swapping record (`Hooks.BeforeTheSwap`, with its own staging, whose record is not counted).
A record of the course this computer wrote whose writer is gone (or this process) and no live settler holds is `anEarlierRestoreDidNotFinish`; any other unsettled record is `anotherRestoreUnderWay`; another program's build, publish or preview lease taken before the restore's is `courseIsBeingBuiltElsewhere`.

## Red lines (tests first)

35a1d8e7c, VM B: app build succeeded, tests build succeeded (the first tests-first commit 59d332a6f did not compile, `new CourseConfiguration()`; amended before any push).

- `RestoreRefusalContractTests` 10 failed of 16: `EveryRefusalCase` rows 4, 5 and 6; `EveryRefusalIsSaidByItsOwnSentence`; all six door facts.
- `RestoreWholeCourseContractTests` 2 failed of 90: `EveryFaultCase` "refused immediately before the swap"; `AnEarlierRestoreDidNotFinishIsTheContracts`.
- Row 8 ("several at once") was green before the code: busy already came first. Must-fail row 1 turns it red.

## Runs (VM B, once each, on 4cf0cc125)

App x64 build, unit tests and UI tests built. `RestoreRefusalContractTests` 16 of 16, `RestoreWholeCourseContractTests` 90 of 90, `FolderRenameRefusalTests` 25 of 25, `FolderRenameClaimTests` 13 of 13, `RestoreSettleTests` 34 of 34, `StartOfYearTests` 19 of 19, `NamedGapLedgerTests` 8 of 8, `UndoWriterScanTests` 5 of 5, `UndoOpKindsContractTests` 78 of 78, `DialogTitleScanTests` 7 of 7, `QuestionDialogScanTests` 16 of 16. 311 of 311.

## Contract cases now run

`refusalCases` 1 to 8 by name in `RestoreRefusalContractTests.EveryRefusalCase` (only row 7 ran before, in `FolderRenameRefusalTests`, which stays); `faultCases` "refused immediately before the swap" in `EveryFaultCase`; `wording.anEarlierRestoreDidNotFinish` in `AnEarlierRestoreDidNotFinishIsTheContracts`.

## Must-fail lines

`vm-tools/guest/873-6a-mustfail.json`, five rows, each `old` ASCII and once at the head (checked by script). Not run by the writer.

1. The order changed (an unsettled restore before busy): `RestoreRefusalContractTests.EveryRefusalCase`, row "several at once" (8) says `anotherRestoreUnderWay`.
2. The third refusal counting the restore's own record: `ARestoresOwnUnpackingRecordDoesNotRefuseItAtTheThirdTime` (its own record read as left over).
3. A left-over record said as `anotherRestoreUnderWay`: `EveryRefusalCase`, row 6.
4. The seam not called before the swap: `RestoreWholeCourseContractTests.EveryFaultCase`, "refused immediately before the swap" (the restore goes through).
5. The lease not taken: `TheRestoresBuildLeaseIsTakenFirstAndGoneOnceItEnds`.

## For the clerk

`win-proof.sh vmb 873-6a 4cf0cc125 RestoreRefusalContractTests,RestoreWholeCourseContractTests,FolderRenameRefusalTests,FolderRenameClaimTests,RestoreSettleTests,StartOfYearTests,NamedGapLedgerTests,UndoWriterScanTests,UndoOpKindsContractTests,DialogTitleScanTests,QuestionDialogScanTests --red 35a1d8e7c --red-classes RestoreRefusalContractTests,RestoreWholeCourseContractTests --mustfail guest/873-6a-mustfail.json`

## Parked questions

- A second whole-course restore of the same course started in another window of this same Plantoir while the first is unpacking reads the first's record as "this process" and says `anEarlierRestoreDidNotFinish` rather than `anotherRestoreUnderWay` (the Mac reads it the same way). Reached by two windows on one working folder, Restore from Backup… on the same course in both within seconds.
- 5's `ClaimedByALiveSettler` counts a claim held by this very process as live, so a record this process is settling is `anotherRestoreUnderWay`; the Mac's `unsettledRecord` counts its own settler as not alive (`leftOver`). Windows follows 5's reading as the brief asks. Reached only if a restore is asked during this process's own settle pass at `Reload`.
- The restore's build lease and a build lease this same process takes for the course share one file name (`ICS3U.build.<pid>.lease`), so whichever is disposed first removes the other's file. Busy refuses a restore while this app previews or deploys the course, but a preview begun during the restore is not refused by the lease. Reached by pressing Preview while a restore runs.

## Self-check

1. One invariant: the lease, the one refusal and its three asks; no space check, trail line, Undo lock or alert title touched.
2. One refusal function (`RefuseIfAnyApplies` over `FirstWholeCourseRefusal`), asked three times; one seam (`Hooks.BeforeTheSwap`); records read through 4a's `FactsOf` and 5's claim reading.
3. Every case and sentence read from the contract by name or key; the ledger is true (`NamedGapLedgerTests`).
4. A test each: nothing archived (`ARecordThisComputerWrote…`), the archive kept (`ARestoreRefusedAfterTheArchive…`), the staging gone and the course as it was (`EveryFaultCase` 17).
5. The tests-first commit 35a1d8e7c compiled in VM B before it was pushed; its red tests are named above.
6. Every must-fail `old` is ASCII and occurs exactly once at the head (script).
7. No run left going; only VM B's lock, mine, taken and released; VM B parked.
