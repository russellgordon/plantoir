# 873-1a: one staged engine for every whole-course restore, and a failed forward move puts every file back (#873, the mac's #909), 2026-12-07

Branch `issue/873-1a-the-staged-swap` from `dev` 45c54a98e. Brief `vm-tools/briefs/2026-12-07-873-1a-the-staged-swap-puts-every-file-back.md`.

## For PROGRESS

- Built: `Plantoir.Core/Models/RestoreSwap.cs` (new): `Restore` unpacks into `courses\.internal\restoring\<GUID>\backup\`, reads the unpacked settings, plans (`PlanCourseSwap`, `SettingsAtTheEdge`, ordinal; an arrival is one move), then `SwapWithItsWayBack` (one call: unlock and discard built sites before the first move; `Swap`; on `SwapStopped` the `WayBack`, lock again, remove staging, `Failure.LeftAsItWas`; after every move `ClearRenameRecord`, lock again, remove staging). `WayBack` judges each move by its two ends as the mac's 959; a move back that fails or a taken course end throws `WayBackDidNotFinishIsNotBuiltYet` (1b replaces it; the staging folder is then left whole). `UnpackBesideTheCourses` is the one unpack (the section's `RestoreStaging.Unpack` and the Archived section's `Extract` call it); `RemoveStaging` and `RemoveTheStagingFoldersWhenEmpty` (the non-recursive deletes, shared with `RestoreStaging.Finish`). `ReasonWithoutStagingPaths`, `MentionsStaging` (the mac's markers).
- `Plantoir.Core/Models/RestoreWholeCourseWording.cs` (new): `LeftAsItWas`, `Problem` (failure to `RestoreException`).
- Doors: `CourseRestorer.RestoreBackup` is now one call to `RestoreWholeCourseFrom` (the `%TEMP%` staging and the delete loop are gone); the Archived whole-course branch goes through the engine (an arrival), then `DiscardBuilds` as before; the zip is still deleted only after success. The Archived SECTION branch's `Extract` now unpacks beside the courses through the one unpack instead of `%TEMP%` (needed for "GetTempPath is empty in CourseRestorer.cs"; the section is still moved in whole, as before).
- Settings reader: `CourseConfiguration.Load` (the one reader `CourseConfiguration.ReadBytes`, then `FromBytes`), as `Workspace.ReadCourse` reads a course to list it.
- `LockAgainIfKeptForReference` and `PayloadIn` became `internal` (the engine calls them).

## For documentation 12

- The engine: every whole-course restore goes through `RestoreSwap.Restore`: unpacked and its settings read beside the course before anything moves, the course's items renamed aside (settings first) and the backup's in (settings last), a failed move put back last first and said as `leftAsItWas`, nothing deleted until every move is made; staging under `courses\.internal\restoring\<id>\`.
- The doors: Restore from Backup…, Restore Whole Course and Get Ready's Restore Course (through `RestoreBackup`) and Restore from Archive… of a whole course (an arrival) all call `CourseRestorer.RestoreWholeCourseFrom`.

## Tests

- New `Plantoir.Tests/RestoreWholeCourseContractTests.cs`: the replay over every `faultCases` name (lays `failForward`, `noCourse`, `backupSettingsUnreadable`; checks `expectMoves`, `course`, `kept`, `staging`, `says`, `trail`); `trail` is checked only when its event is not held under `ActivityTrailEvents`, and every event this table names is held until 873-7, so none is checked yet. Plus `TheContractHoldsTheFaultCases`, `EveryHeldFaultCaseIsStillInTheContract`, `LeftAsItWasIsTheContractsSentence`, `EveryOtherWordingKeyIsHeldByName`, `KeptInPlaceIsTheContracts`, `AReasonThatNamesAStagingFolderIsNotShown` (reasonCases row 2), own facts `EveryMoveStaysInsideTheCourses`, `AnArchivedCourseWhoseSettingsDoNotReadIsRefused`.
- Ledger: areas `RestoreWholeCourseFaultCases`, `RestoreWholeCourseWording`; held fault cases 6, 7, 8, 13 (873-1b), 9 to 12 (873-2), 18 (873-3), 19 (873-3b), 17 (873-6) under 873, 15 under 912; every wording key but `leftAsItWas` (and `joins`, not a sentence) held under its piece. `Reason873` rewritten (no longer says the restore empties the course first or stages nothing). The new small-backup reason is `Reason912SmallBackupRestore` (a `Reason912` already existed).
- `UndoWriterScanTests`: `CourseRestorer.cs` 34 to 22; `RestoreSwap.cs` 8 under W9.
- Existing tests changed: none. `RestoreReplacesContentsInPlaceKeepsTheFolderAndTheZip`, `RestoreSurvivesReadonlyFilesAndUntraversableLinks` (its `.merged_output` now goes aside and is deleted with the set-aside copy), `KeptCopiesTests` all pass unchanged.

## Red lines (tests first)

- The tests-first commit 9f6f2d254 did NOT compile (my new `Reason912` clashed with an existing constant). It is on the branch and was pushed before the clash was seen, so it could not be rewritten (no force-push). The compiling tests-first commit is **d1c0afca5** (9f6f2d254 plus the rename), pushed as branch `issue/873-1a-tests-first`; use it as `--red`. On the branch the same rename is 5e2d91f28.
- On d1c0afca5, VM A, `RestoreWholeCourseContractTests`: 11 failed of 27: `EveryFaultCase` rows 1 to 5, 14, 16; `KeptInPlaceIsTheContracts`; `AReasonThatNamesAStagingFolderIsNotShown`; `EveryMoveStaysInsideTheCourses`; `AnArchivedCourseWhoseSettingsDoNotReadIsRefused` (all the stub's `NotImplementedException`). The 12 held rows passed (stopped at their gap words).

## Runs (VM A, 5e2d91f28, once each)

App build (x64 Debug): succeeded. `RestoreWholeCourseContractTests` 27/27, `ArchiveRoundTripTests` 3/3, `CourseBackupTests` 15/15, `KeptCopiesTests` 12/12, `StartOfYearTests` 19/19, `FolderRenameClaimTests` 13/13, `FolderRenameRefusalTests` 25/25, `NamedGapLedgerTests` 8/8, `UndoWriterScanTests` 5/5, `UndoOpKindsContractTests` 78/78: 205 of 205.

## Must-fail lines

`vm-tools/guest/873-1a-mustfail.json`, seven rows as the brief lists them; every `old` ASCII and checked to occur once at the head. Outcomes: for the clerk's proof.

## Parked questions

- A way back that does not finish (`WayBackDidNotFinishIsNotBuiltYet`) is not a `RestoreException`, so until 1b lands the alert's catch in `SidebarPane` may not say it; a teacher reaches it only when a move back fails after a move forward failed (a file locked mid-restore). Left for 1b, which replaces the exception.

## Self-check

1. One invariant; nothing out of scope touched (no record, hold, keeps, settle, refusals, trail, Undo lock); the old empty-first `%TEMP%` path is gone, not beside the new one. The Archived section's `Extract` was moved off `%TEMP%` onto the shared unpack (behaviour otherwise unchanged).
2. One engine for all three doors (`RestoreWholeCourseFrom`); one unpack (`UnpackBesideTheCourses`) for the whole course, the section's staging and the Archived section; one reason function (`ReasonWithoutStagingPaths`).
3. Every expectation read from the contract by name or key; every held row and key named in the ledger under a true reason; `Reason873` rewritten.
4. The tests-first commit that compiles is d1c0afca5 (9f6f2d254 did not, see above); its red tests named.
5. Every must-fail `old` is ASCII and occurs exactly once at the head.
6. No run left going; VM A's lock was mine and is released; the VM is parked.
