# #912 W13a (Windows): every copy but Back Up Now keeps its pictures once, through the one door

## Base

`origin/issue/912-w12-every-copy-names-why-it-was-made` at 2e9d5f017. Branch `issue/912-w13a-every-copy-but-back-up-now-keeps-its-pictures-once`. Tests first a1d97390d; product dd0d448fb; test fixes 01e105f44 (test 5 looks for a size as a word, not inside a stamp) and 03fac330c (below).

The tests-first commit compiles on the base through three stubs that change no behaviour: `BackupOccasion.KeepsPicturesOnce` false for every occasion, `CourseArchiver.BackupName` returning today's whole name (no ending, no counter), and the `StoreForTesting` seam, which the door did not read yet. The product commit replaces all three.

## Mac files copied

At `origin/dev` eb495c1ae:
- `windows-app/notes/785b-5b-plantoirs-own-copies-keep-pictures-once.md` (whole).
- `mac-app/QuartzTeachers/Models/BackupItem.swift` 148 to 165 (`keepsPicturesOnce`).
- `mac-app/QuartzTeachers/Models/CourseArchiver.swift` 336 to 433 (`backingUp`, `keepingPicturesOnce`, `writeKeepingPicturesOnce`, `backupName`), 490 to 507 (`unusedBackupName`).
- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift` 420 to 447 (`writeSmallBackup`: which failures write `backup could not be saved`), 576 to 586 (the `backup kept its Media files once` line after step 7).
- `mac-app/QuartzTeachers/Models/SharedMedia/SharedMediaTrail.swift` 11 to 32 (both lines).
- Tests: `CourseArchiverTests.swift` 163 to 263 (tests 1 to 4 of `Plantoir.Tests/BackupDoorTests.cs`); `BackupTests.swift` 480 to 512 (the 785b-5b form of W12's `ACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp`: its name pattern now carries `(-\d+)?_shared-media`).

## What changed

- `BackupOccasion.KeepsPicturesOnce` (abstract; false for `TeacherPressedBackUp`, true for the other three). `StartOfYearTests.StoppedPartWay`'s test-only `UnreadableOccasion` says false, so its unreadable-named copy stays the whole zip it was.
- `CourseArchiver.BackupName` / `UnusedBackupName` (the mac's, `-2`, `-3` after the time, before the maker's piece and the ending). Small names only.
- The door: `KeepsPicturesOnce` → `SharedMediaStore.WriteSmallBackup` on the store of `coursesDirectory` (or `StoreForTesting`'s, an `AsyncLocal` so a test beside it never meets its store); otherwise `Archive` byte for byte as before. `PruneBackups` after both. No catch: a refused copy throws the store's `SharedMediaProblem` and publishes nothing.
- The trail inside `WriteSmallBackup`: `ActivityTrail.Event.BackupKeptItsMediaOnce` with `BackupKeptItsMediaOnceLine` after step 7; `backup could not be saved` (W9's line) with the real zip name for the store's `CouldNotSave` (its `ProgramWords`) and for any system error (its message, thrown as `CouldNotSave`); no line for any other refusal. Doc comments at `WriteSmallBackup` and `Written` corrected.
- `NamedGapLedger`: the `ActivityTrailEvents` row owes only "shared backup Media swept" (W14).

## Where Windows differs

- The whole zip keeps `Archive`'s own naming and its one-second wait for a taken name (#187, director item 3); only a small name takes the mac's counter.
- The trail is written inside `WriteSmallBackup`, as on the mac; W5's comment had said the door (W13) would write it.
- The test seam is an `AsyncLocal` factory on `CourseArchiver`, where the mac's tests reach the store through their own seams.

## Runs

- VM B (`winvm.sh` lock as `912-w13a`, wake, sync). The first sync failed (`PrlJob_GetResult`), so the first full fetch and build ran on the VM's old commit ce8e7bc1a; synced again to a1d97390d and ran `guest/912-w8a-full-fetch.ps1` again: `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first a1d97390d built: `guest/912-w13a-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run there; on it the clerk should see tests 2, 3, 5, 6 and 7 red (test 4 too, on an account a ListDirectory deny stops: the stub's whole zip is published, no `SharedMediaProblem`), test 1 green (a guard).
- 01e105f44 (product plus the test-5 fix), one run of the classes below: 1610 of 1616. Six red, all the change working: test 2's own pattern lacked the date (my slip), and five older tests counted a menu's or the assistant's copy by its whole name (`CourseBackupTests.BackUpCourse_WithAssistantMaker_AppendsSuffixAndPrunes`, `RollOverFromTheMenuTests.WithTheDatesAlreadyRightTheMenuSavesACopyFirst`, `SectionMenuServerTests.EveryChangeSavesItsOwnMenuCopy_AndSaysSoOnTheTrail` and `.ACopyBeforeAClassesItemIsNamedForTheClassesMenu`, `SmallBackupSentenceTests.TheAssistantIsToldASmallBackupsNameAsItsWholeTwin`, which renamed the door's zip to a small name and now takes the door's own). Moved in 03fac330c (test code only).
- 03fac330c, the pushed head's product, one run: **1616 of 1616**, 0 skipped (`TEST-EXIT 0`; test 4's deny bites in VM B). Classes: the brief's list, every class that calls the door or a caller of it, builds an `AssistWorkspace`, uses `SectionSwapFixture`, or opens a backup zip, and the classes that read `CourseArchiver.cs`, `SharedMediaStore.cs`, `ActivityTrail.cs` or `BackupItem.cs` as text: ActivityTrailWiringTests, AddClassContractTests, ArchivedItemTests, ArchiveRoundTripTests, AssistantReadsSettingsAtTheCallTests, AssistCardCommandTests, AssistPlanParityTests, AssistScenarioTests, AssistSurfaceContractTests, AssistWorkspaceTests, BackupDoorTests, BackUpNowCouldNotBeSavedTests, BackupOccasionTests, BackupProblemTitleTests, BackupsContractTests, ClassesDatedLaterAtDeployTests, ClassPlanningContractTests, ClubNounTests, ContractTests, CopyAPageClearsTheLockTests, CopyAPageNamesTests, CopyAPageRenameGreysTests, CopyAPageTests, CourseArchiverWalkTests, CourseBackupTests, CourseBeingCopiedTests, CurriculumMentionsTests, CurriculumPredicateTests, DeclinedPagesAreNamedTests, DeployWhileItsSectionDeploysTests, DialogTitleScanTests, DoorCourseHoldTests, FileFormatContractTests, FolderRenameRefusalTests, FollowingLinksContractTests, HeadlessCloudflareDeployTests, HowITeachTests, InsertClassesTests, KeptCopiesTests, LaunchProblemWordingTests, LinksChecklistNamingContractTests, LinksChecklistPublishContractTests, LinksIntoHiddenPagesContractTests, LinksIntoHiddenPagesWordingTests, LinksQuestionContractTests, MenuSectionRestoreClickTests, MenuSectionRestoreTests, NamedGapLedgerTests, NextClassUnitsTests, NoBackupShowsASizeTests, ObsidianFigureAddOnsTests, OneSectionRestoreContractTests, OutsideAssistantWhilePreviewingTests, PagesNamingNoPageContractTests, ProblemReportTests, PublishFollowsLinksTests, PublishPlanNamingContractTests, PublishStoppedPartWayTests, PublishTomorrowsClassTests, ReferenceRefusalTests, RelativeDayFreshnessTests, RestoreKillTests, RestoreRefusalContractTests, RestoreWholeCourseContractTests, RollOverFromTheMenuTests, RolloverLegacyMarkerInTheBuildRootTests, RolloverWebsiteTests, SafetyCopyHeldFileTests, SameNamedClassPageTests, SectionAdderTests, SectionMenuServerTests, SectionRestoreTests, SectionSwapTests, SectionVerbsTests, SharedMediaFilesTests, SharedMediaLockTests, SharedMediaSweepTests, SharedMediaWalkTests, SharedMediaWordingContractTests, SharedMediaWriterTests, SharedRuleContractTests, SmallBackupListingTests, SmallBackupSentenceTests, StartOfYearSheetTests, StartOfYearTests, StateDirHandOnTests, TimeAskedInCodeTests, TimetableTests, TodaysClassContractTests, ToolAnswerTests, TrailLinesContractTests, UndoActionStepsOnWindowsTests, UndoActionStepTests, UndoActionTraceContractTests, UndoClassDatesStepTests, UndoFilesContractTests, UndoRestoreSetAsideSectionTests, UndoStartOfYearStepTests, UndoUnchangedFileSkipTests, UndoWriterScanTests, UnitWordRenameContractTests, WholeCourseRestoreSmallBackupTests, WindowlessDeployReusesTheLastBuildTests.
- Only these notes were added after the run. VM B parked and unlocked.

## Must-fail rows

`vm-tools/guest/912-w13a-mustfail.json`, ASCII, each `old` counted once in its file on the product commit (R1 1, R2 1, R3 1, R4 1, R5 1, R6 1). Not run by the writer.

- R1: `TeacherPressedBackUp.KeepsPicturesOnce` true: tests 1 and 7 red.
- R2: `BeforeAnAction.KeepsPicturesOnce` false: tests 2 and 7 red.
- R3: the ending placed before the maker's piece: tests 2 and 3 red (`From` reads nothing).
- R4: the door catches the store's problem and falls through to `Archive`: test 4 red (a whole zip published). Test 4 is a `[ListDenyBitesFact]`; on an account a ListDirectory deny does not stop it is skipped, saying so, and R4 then shows nothing.
- R5: the `backup kept its Media files once` line replaced by discards: test 5 red.
- R6: `CouldNotSave`'s `Message` gets the program's words appended (`SharedMediaProblem.cs`): test 6 red (and W5's `ASystemErrorIsNeverTheSentence`).

## For documentation 12

- Every copy Plantoir saves on its own is a small backup (#912 W13a): `BackupOccasion.KeepsPicturesOnce` is false only for `TeacherPressedBackUp`; the door names it through `CourseArchiver.BackupName` (maker's piece, then `_shared-media`, a same-second `-2` after the time) and writes it through `SharedMediaStore.WriteSmallBackup`; Back Up Now's whole zip and its one-second wait are unchanged.
- A refused small copy throws the store's `SharedMediaProblem` and publishes nothing; there is no whole-zip fall-back (each action's handling of it is W13b).
- The writer itself leaves `backup kept its Media files once` (counts only) or `backup could not be saved` (real name and the system's words); owed items 3 and 11 of documentation 12 are this row's (`BackupDoorTests`).

## Set aside

None.

## Parked

None.

## Self-check

1. Tests-first a1d97390d built in VM B after the full fetch; it was pushed before that build (a slip in order), and built green after.
2. `WriteSmallBackup(` is called by exactly one product line, `CourseArchiver.cs` (the door); `Archive(` for a backup only on the whole branch.
3. The trail lines carry counts and the real file name only (test 5).
4. `git diff --stat` on `contracts/` and `mac-app/`: empty.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added; no edge cases met.
