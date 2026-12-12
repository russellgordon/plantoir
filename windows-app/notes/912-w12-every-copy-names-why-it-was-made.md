# #912 W12 (Windows): every copy names why it was made

## Base

`origin/issue/912-w11b-a-sentence-names-a-backup-as-today` at 29a178ce3. Branch `issue/912-w12-every-copy-names-why-it-was-made`. Tests first 9705317ec; product bd3001200, 94759b597 (two more test files' callers), 8edbbed8a (a stale source read, below).

The tests-first commit compiles on the base through a seam: `BackupOccasion` declared with today's makers, and a second door `BackUpCourse(course, dir, BackupOccasion)` that read the occasion's maker and called the old door. The product commit removes the old door (and its `BackupMaker? maker = null` default) and the seam, leaving one door that takes the occasion.

## Mac files copied

- `mac-app/QuartzTeachers/Models/BackupItem.swift` 100 to 146 (`BackupOccasion`, `maker`; `keepsPicturesOnce` left for #912 W13a), at `origin/dev` eb495c1ae.
- `CourseArchiver.swift` 41 to 60 (the door, no default).
- Tests translated into the new class `Plantoir.Tests/BackupOccasionTests.cs` (not `BackupsContractTests`, which replays contract case lists): `BackupTests.swift` 406 to 444, 445 to 479 (the fix-1 form, code only), 480 to 538 (785b-4 form: a teacher's name with no ending); `SharedMediaContractTests.swift` 428 to 436.
- The assistant's start of the year: `AssistToolRunner.swift` 1990 to 2040 and 3183 to 3190, `StartOfYearPreparation.swift` 160 to 190.

## Every caller and its occasion

| File | Line | Occasion |
|---|---|---|
| `Plantoir/Views/SidebarPane.xaml.cs` (Back Up Now: context menu, menu bar `SidebarPane.Menus.cs` 285, reference row `SidebarPane.Reference.cs` 120) | 1751 | `TeacherPressedBackUp` |
| `Plantoir/Views/StartOfYearDialog.cs` (the app's Go, into `PrepareForStartOfYear`) | 185 | `BeforeAnAction` |
| `Plantoir.Core/Assist/AssistWorkspace.StartOfYear.cs` (`PrepareForStartOfYear`, `BackupOccasion? backupOccasion = null`; null is the assistant's copy through `AssistantBackup`) | 155, 187 | the caller's, or `Assistant` |
| `Plantoir.Core/Models/UnitWordRenamer.cs` | 205 | `BeforeAnAction` |
| `Plantoir/Views/CopyAPageDialog.cs` (the session's copy) | 90 | `BeforeAnAction` |
| `Plantoir.Core/Assist/AssistWorkspace.cs` `MenuBackup` | 3449 | `Menu(sectionNumber, MenuOfTheChange)` |
| `Plantoir.Core/Assist/AssistWorkspace.cs` `AssistantBackup` (window, `back_up_course` through `BackUp`, MCP start of the year) | 3535, via `BackUpACourse` 2559 (now `Func<Course, string, BackupOccasion, string>`) | `Assistant(sectionNumber)` |

Test callers moved too (no product meaning): the plain ones to `TeacherPressedBackUp`, the assistant's and menu's to their occasions, the start-of-year Go to `BeforeAnAction`; `StartOfYearTests.StoppedPartWay` gains an `UnreadableOccasion` around its `UnreadableMaker`. `Plantoir.UiTests` callers moved the same way so the solution compiles (not run: UI).

## Where Windows differs

- No reference replace on Windows (#826), so no fourth "before an action" caller.
- The assistant's start of the year: the Mac's MCP `prepare_for_start_of_year` copies through `savingACopy` as `.assistant(sectionNumber:)` (`.menu` only when the surface is the menu); Windows' goes through `AssistantBackup` as `Assistant(section)`. Same name and words, so nothing parked.
- `BackupOccasion` is an abstract record with four sealed cases (as `BackupMaker` is), not an enum: a test can derive an occasion (the `UnreadableOccasion` above); product code has only the four.

## Runs

- VM B (`winvm.sh` lock as `912-w12`, wake, sync). First `guest/912-w8a-full-fetch.ps1` on 9705317ec: `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first 9705317ec built: `guest/912-w12-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run there; on it the clerk should see `OnlyThePressedBackUpIsTheTeachersOwnCopy` and `EveryActionsCopyIsPlantoirsOwn` red; `ACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp` green (the seam's `BeforeAnAction` already has the teacher's maker: it is red only in that it named `BackupOccasion`, which did not exist on 29a178ce3); `NoCopyBeforeAddingAClassIsSmall` green (new, not red: the contract already holds both lists).
- bd3001200: the tests did not compile (12 errors: `MenuSectionRestoreClickTests` and `SafetyCopyHeldFileTests` passed a `BackupMaker` field to the fixture). Fixed in 94759b597.
- 94759b597: 399 of 400; `CourseBeingCopiedTests.TheZipHoldsTheLeaseAndTheRefusalSaysACopyIsBeingSaved` red with a negative length. Red since W11b (29a178ce3 too): W11b moved `AssistantBackup` onto the injected `BackUpACourse`, and the test read from the door to the next `CourseArchiver.BackUpCourse`, which is no longer there. 8edbbed8a reads to `BackUpACourse(course` instead (it still checks the lease is taken before the copy).
- Product 8edbbed8a, one run: `BackupOccasionTests`, `BackupsContractTests`, `BackUpNowCouldNotBeSavedTests`, `BackupProblemTitleTests`, `KeptCopiesTests`, `ModelTests`, `CopyAPageTests`, `CopyAPageNamesTests`, `CourseBeingCopiedTests`, `UnitWordRenameContractTests`, `StartOfYearTests`, `StartOfYearSheetTests`, the other classes that call `UnitWordRenamer.` or `PrepareForStartOfYear` (`AddClassContractTests`, `ClubNounTests`, `DeclinedPagesAreNamedTests`, `FolderRenameRefusalTests`, `UndoActionStepsOnWindowsTests`), `UndoStartOfYearStepTests`, `AssistCardCommandTests`, `AssistSurfaceContractTests`, `SectionSwapTests`, the classes whose backups moved (`SectionRestoreTests`, `UndoRestoreSetAsideSectionTests`, `OneSectionRestoreContractTests`, `MenuSectionRestoreTests`, `MenuSectionRestoreClickTests`, `SafetyCopyHeldFileTests`, `ObsidianFigureAddOnsTests`), `SmallBackupListingTests`, `SmallBackupSentenceTests`, `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **400 of 400**, 0 skipped (`TEST-EXIT 0`).
- `Plantoir.UiTests` compiled on 8edbbed8a (`-UiBuildOnly`, `UI-BUILD-EXIT 0`, 0 errors); none run.
- Only these notes were added after the run. VM B parked and unlocked.

## Must-fail rows

`vm-tools/guest/912-w12-mustfail.json`, ASCII, each `old` found once in its file (counted on 8edbbed8a: R1 1, R2 1, R3 1, R4 1 and 1). Not run by the writer.

- R1: the start-of-year dialog passes `TeacherPressedBackUp`: `OnlyThePressedBackUpIsTheTeachersOwnCopy` red (and `EveryActionsCopyIsPlantoirsOwn`).
- R2: `UnitWordRenamer` passes `TeacherPressedBackUp` with `// BeforeAnAction` on the same line: `OnlyThePressedBackUpIsTheTeachersOwnCopy` and `EveryActionsCopyIsPlantoirsOwn` red (the comment is not read).
- R3: `BeforeAnAction.Maker` returns `new BackupMaker.Assistant(1)` (its old body moves to an unused case so it compiles): `ACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp` red on the name.
- R4: `= null` put back on the door's occasion, read as the teacher's: compiles; `EveryActionsCopyIsPlantoirsOwn` red on the door's declaration. Differs from the brief: a row edits one file (`win-proof.ps1`), so Copy a Page's argument cannot be dropped in the same row; test 2 therefore also reads the door's declaration (exactly `Course course, string coursesDirectory, BackupOccasion occasion`, and one door), which a default alone turns red.

## For documentation 12

- Every caller of `CourseArchiver.BackUpCourse` names a `BackupOccasion` (`TeacherPressedBackUp`, `BeforeAnAction`, `Assistant(n)`, `Menu(n, inMenu)`), with no default; the occasion alone chooses the maker (#912 W12, the Mac's 785b-4).
- Only Back Up Now says `TeacherPressedBackUp`; the start of the year from the app, the unit word rename and Copy a Page say `BeforeAnAction`, whose copy is named, listed, described and kept exactly as a pressed Back Up.
- `BackupOccasionTests` pins it by a comment-stripped source read and a seven-copy scratch run, and reads `backups.sharedMedia.smallWhenMadeBy` and `wholeWhenMadeBy`.

## Set aside

None.

## Parked

None.

## Self-check

1. Tests-first commit 9705317ec built in VM B after the full fetch, before push.
2. `git grep -n "BackUpCourse(" -- windows-app/Plantoir windows-app/Plantoir.Core windows-app/Plantoir.Mcp`: every door call names a `BackupOccasion`; `TeacherPressedBackUp` only in `SidebarPane.xaml.cs` (and its declaration in `BackupItem.cs`).
3. Names, words and pruning unchanged: each occasion's maker is the maker its caller passed (or defaulted to) before; test 3 and the prune tests in `ModelTests` run green (Runs).
4. `git diff --stat` on `contracts/` and `mac-app/`: empty.
5. Must-fail rows ASCII, each `old` once.
6. No string a teacher reads added or changed; no edge cases met.
