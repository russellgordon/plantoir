# 785b-4 (#785): every copy names why it was made

Branch `issue/785b-4-every-copy-names-why-it-was-made`, stacked on 785b-3 (a6f5b6ec1). Tests-first commit 152003935; code commit 8b4bade55. `origin/dev` (986fa1187) was already in the base, so `git merge origin/dev` said "Already up to date" and there is no merge commit.

## For PROGRESS

- New `BackupOccasion` (`Models/BackupItem.swift`, beside `BackupMaker`): `teacherPressedBackUp`, `beforeAnAction`, `assistant(sectionNumber:)`, `menu(sectionNumber:inMenu:)`; `maker` is `.teacher` for the first two, the matching maker otherwise. `nonisolated`, `Hashable`, `Sendable`.
- The backup door names why each copy is made, with no default: `CourseArchiver.backUpCourse(_:coursesDirectoryURL:for:)` and `backingUp(courseDirectoryPath:code:coursesDirectoryPath:for:)` (which reads `occasion.maker.nameSuffix` itself). Ten product callers: `WorkspaceModel.backUp(_:)` (the only `teacherPressedBackUp`), `StartOfYearPreparation.carryOut` and `StartOfYearSheet` (closure receives the occasion; carryOut passes `.beforeAnAction`), `UnitWordRenamer`, `UnitWordRenameSheet`, `ReferenceReplacer` (`World.backUp` receives the occasion; replace passes `.beforeAnAction`), `CoursePageCopier.backingUp` (`.beforeAnAction`; `CopyPageSheet` unchanged), `AssistToolRunner.backUpACourse`/`savingACopy` (`.assistant` or `.menu`).
- `BackupMaker.nameSuffix` is now `nonisolated` (its value unchanged) so the off-main door reads it from the occasion. Nothing else in `BackupMaker` or `BackupItem` changed.
- Name, maker, Backups words, symbol and pruning are unchanged for every caller: a copy saved before an action is `.teacher`, "made by you", never pruned.

## For documentation 12

Windows' backup door names why each copy is made (the pressed Back Up, before an action, the assistant, a menu), and only the pressed Back Up stays whole; the copies before an action keep the teacher's name form and words ("made by you", never pruned). The setup wizard's own `<time>.zip` stays whole. `keepForUndo` throws one case, `couldNotKeepForUndo`, with Undo's own sentence; `codeNotRead`/`whenNotRead` fill `{CODE}`/`{WHEN}` for a name that does not read.

Windows grep: `grep -rn "smallWhenMadeBy\|nameCases\|badUndoStepID\|codeNotRead" windows-app/` finds no reader of `backups.sharedMedia` (the `nameCases` hits are `heldBackupRecord` in `DoorCourseHoldTests.cs` and HowITeach's rule in `HowITeachTests.cs`); `NamedGapLedger.cs` 600 lists `backups.sharedMedia` as having no reader. No Windows code changed; only the 785b-3 notes (LOW 3) and these notes.

## Must-fail lines

Full lines in `785b-4-mustfail.log`. All five went red:

- M1 (StartOfYearPreparation's default closure passes `.teacherPressedBackUp`): `BackupTests.swift:416 testOnlyThePressedBackUpIsTheTeachersOwnCopy: ("["StartOfYearPreparation.swift", "WorkspaceModel.swift"]") is not equal to ("["WorkspaceModel.swift"]")`.
- M2 (default `= .teacherPressedBackUp` on the door, UnitWordRenamer's argument removed): `BackupTests.swift:453 testEveryActionsCopyIsPlantoirsOwn: UnitWordRenamer.swift does not say its copy is saved before an action`, and `:416` names `CourseArchiver.swift`. The default compiled; the scans catch it.
- M3 (`beforeAnAction.maker` returns `.assistant(sectionNumber: 1)`): `BackupTests.swift:479..490 testACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp` (not a teacher's name form, maker `assistant`, "before an assistant chat about Section 1" not "made by you", one pruned, 6 listed not 7).
- M4 (`createStoreFolders()` outside the wrapper): `SharedMediaStoreTests.swift:743/745 testKeepForUndoInAFolderThatCannotBeWrittenSaysUndosSentence: a raw error: NSCocoaErrorDomain Code=513`.
- M5 ("Plantoir, before adding a class" back): `SharedMediaContractTests.swift:365 testNoCopyBeforeAddingAClassIsSmall`.

M1, M3, M4 and M5 were built and run together in one run (each touches a different test); M2 alone. Each restored with `git checkout`; `git status` clean after.

## Runs

- Red on the base (tests-first commit 152003935, classes BackupTests, SharedMediaContractTests, SharedMediaStoreTests): 6 tests red, 18 failing lines, e.g. `BackupTests.swift:416 ("[]") is not equal to ("["WorkspaceModel.swift"]")`; `BackupTests.swift:436 AssistToolRunner.swift:174 names a maker at the backup door`; `BackupTests.swift:453 StartOfYearPreparation.swift does not say its copy is saved before an action` (and the five others); `SharedMediaContractTests.swift:365 smallWhenMadeBy holds "Plantoir, before adding a class"`; `SharedMediaContractTests.swift:375 XCTUnwrap failed ... No backups.sharedMedia.wording.codeNotRead`; `SharedMediaStoreTests.swift:719/731 XCTUnwrap failed ... No backups.sharedMedia.wording.couldNotKeepForUndo`. How they compile on the base: the scans read Swift source as text, the contract test reads JSON, and the LOW 1 tests compare `localizedDescription` with the contract's `couldNotKeepForUndo` read as JSON (`SharedMediaContractTests.storeWording()`), never naming the new case.
- Green (code commit 8b4bade55): 25 classes, **458 tests, 0 failures**: BackupTests, CourseArchiverTests, SharedMediaContractTests, SharedMediaStoreTests, UndoWriterScanTests, SharedRulesContractTests, RestoreRecoveryTests, AssistSectionRestoreTests, WhileACopyIsSavedTests, ReferenceReplacerTests, OneSectionRestoreTests, RollOverFromTheMenuSafetyTests, ReferenceShelfTests, CoursePageCopyTests, OneSectionRestoreOrderTests, SectionTimetableTests, RollOverFromTheMenuTests, AssistBackupOffTheMainActorTests, BuildOutputLocationTests, ReferenceLockTests, UnitWordRenamerTests, BackupProblemTitleTests, ObsidianFigureAddOnsTests, StartOfYearTests, StartOfYearPlanTableTests. No other class reads doc 09's "Small backups" paragraph, `smallWhenMadeBy` or `badUndoStepID` (the doc-09 readers in the grep read other sections).

## Left for the next piece

- 5b makes every copy but `teacherPressedBackUp` small at the door, rewrites `mediaIsAlwaysIncluded` and the `note`'s "NOTHING writes a small backup until 785b", and the doc 09 sentence "nothing calls it yet".

## Parked

None.

## For the director

Self-check:

1. Tests-first commit 152003935 compiles and was seen red (above); how it compiles without the type is said. Yes.
2. `grep -rn "madeBy: \.\|nameSuffix:" mac-app/QuartzTeachers` shows only `BackupMaker`'s own `nonisolated var nameSuffix: String` declaration, no door call; `teacherPressedBackUp` is in `BackupItem.swift` and `WorkspaceModel.swift` (inside `backUp(_:)`) only. Yes.
3. No diff in `BackupItem`'s reading, `description`, `keptDescription`, `symbolName`, `pruneBackups` or `zipNames`; `nameSuffix` gained `nonisolated` only. Yes.
4. Lows: LOW 1 `SharedMediaStore.keepForUndo` (every failure is `couldNotKeepForUndo`, case, `SharedMediaWording` constant and contract key renamed, `wordingWhy` updated); LOW 2 `SharedMediaWording.shownInBackups` (contract `codeNotRead` "this course", `whenNotRead` "at a time that could not be read"; test `testAnUnreadableNamesSentenceShowsNoFileName`; the key-equality test leaves those two out); LOW 3 `785b-3-...md` lines 7, self-check 2 and 7 "(corrected by 785b-4)": fifteen cases and keys, the trail event added; LOW 4 `everyProblemSample` throws and unwraps with `XCTUnwrap`. Yes.
5. No `DispatchQueue`, `.map {`, `.filter {`, `.reduce(` or `$0` in added lines; MARK sections in `BackupOccasion`, `CopiesSaved`, `OccasionsAsked`. Yes.
6. Contract (`smallWhenMadeBy`, `note`, `whichWhy`, the `_183800_shared-media.zip` name case's `why`; its `small` and `readByOlderVersions` unchanged), doc 09 and these notes say the same; Windows grep above; no Windows code changed. Yes.
7. Nothing on screen changed (no sentence a teacher sees changed: `couldNotKeepForUndo` keeps "This change could not be kept for Undo."; the two new fillers are reached only by a programmer's mistake); no edge case built. Yes.
