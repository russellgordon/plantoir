# #899 Win-37 (Windows copy of u7-23; Round 16 ruling 1, Round 17, Round 23 number 4): greyed while the course is restored

Writer: Opus, 2026-12-16, started 21:45, hard stop 23:05 (the prompt's 80 minutes). Base f6b5baae0 (Win-36's head). Branch `issue/899-win-37-greyed-while-the-course-is-restored`.

Commits: tests first 586c7cfad (compile stubs; `NamedGapLedger`'s `Reason899U7_23` hold removed); code 988ad4628; Round 23 number 4 (Unit word) 7ad1cb7db.

## The invariant

While `CourseActivity.CourseIsBeingRestored(folder, code)` holds, everything a Rename Course of that course greys is greyed, in every window, with `undo.wording.restoreCourseUnderWayMenuReason` (`SpecialNames.RestoreCourseUnderWayMenuReason`, pinned by key in `CourseRestoreGreysTests`); when the restore ends, however it ends, all come back; nothing else greys.

One rule: `CourseActivity.LongChangeIsUnderWay` (rename folder, Rename Course, or a whole-course restore) and `LongChangeMenuReason` (rename's reason, then the restore's; `BusyReason` then says a build's). `BusyReason`, `CopyAPageWaits`, `StartOfYearGroupWaits`, `StructuralHoldOn` (backup and archived rows), `FolderRenameUnderWayOn`, `AssistSectionRestore.WaitsForARename`, `CoursePageCopy.WhyCopyWaits` (source and destination), the section's Preview and Deploy, and Course Settings' Save read it. `BeginRestore` raises `FolderRenameChanged` at its start and at its end (once; a second dispose raises nothing), so every window that already re-applies a rename's greying re-applies the restore's.

HIG, Menus (read live 2026-12-16, developer.apple.com data file): "Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn't respond to interactions." The reason is a visible line or tooltip, as Win-27's.

## Old path, kept

A whole-course restore (`CourseRestorer.RestoreWholeCourse`): `BeginRestore`, the build lease, the test seam, the refusals before the archive, the space check, the archive, the refusal after it, the swap, the trail line, the kept and pictures alerts, reload and select; the `using` gives the course back on every path. All kept; only the notice at begin and end is added. No bytes written change. A one-section restore and Restore from Archive record nothing, so grey nothing (Round 16; as the Mac).

## Rider

- During a Rename Course, the section buttons' reason, Save's line (`SettingsSaveState.State.HeldReason`), the whole-course restore's refusal (`RefusalSentence`) and Rename folder's refusal at its click (`RenameHoldingTheCourse`, `FolderRenameRun.Start`) now say the course's approved words, chosen by kind through `FolderRenameRefusal` and `LongChangeMenuReason`. No new words.
- Rename Course greyed while the course is restored: it sits under `StructuralHold`, which reads `BusyReason`, so it greys with the restore's reason. Its fallback refusal (`CourseRenamer.RenameUnderWayAsync`) now says the restore's reason when a restore holds either code (`RestoreHolds`), never "is being renamed right now".
- NOT built: the course's sidebar line showing the typed code, greyed, during Rename Course (needs a shown title apart from the row's key in `SidebarPane`). Owed.

## Round 23 number 4

The Unit word's Rename… (`CourseSettingsView`, `RefreshUnitWordButton`) is greyed while the course is being renamed (`renameCourseUnderWayMenuReason`) or restored (`restoreCourseUnderWayMenuReason`), the reason on a line beneath it (`renameUnitWordWaits`), as its tooltip and help text; refreshed by `FolderRenameChanged`. A Rename folder keeps the sheet's click refusal. A numbered course's Rename… stays disabled as before.

## Tests and runs

New `CourseRestoreGreysTests`; one test added to `CourseRenameUnderWayTests`; `CopyGreysPreviewAndDeployTests`' source scan follows the new calls. `CourseRestorerTests` named in the brief does not exist.

Runs, VM A, commit line checked after each sync: 586c7cfad (tests first) 15 failed of 748, all new tests, red as meant; e75c24470 748 passed of 748 across the 46 classes below; app project (`build-app.ps1`) Build succeeded, 0 errors.

Classes: CourseRestoreGreysTests, FolderRenameGreysTests, CourseRenameUnderWayTests, FolderRenameClaimTests, CopyGreysPreviewAndDeployTests, FolderRenameButtonsTests, FolderRenameRefusalTests, FolderRenameShownTests, FolderRenameWalkTests, OpenMenuFollowsTheCourseTests, WholeCourseRestoreInTheBackgroundTests, UndoWriterScanTests, DialogTitleScanTests, NamedGapLedgerTests, UndoWordingHeldHereTests, SpecialFolderRenamerTests, FolderRenameCloseTests, FolderRenameHaltTests, CourseSettingsHeldFileTests, RestoreWholeCourseContractTests, ScheduledDeployCancellationTests, SectionRestoreTests, SmallBackupSentenceTests, RenameFolderHeldForTestsTests, ClassesDatedLaterAtDeployTests, CourseBeingCopiedTests, ObsidianOpenRouteTests, ObsidianRouteSourceTests, PreviewBrowserPrivacySourceTests, PreviewNavigationSourceTests, PreviewReportFileTests, PreviewStartRecordTests, PreviewWaitWakesOnTheRunTests, PublishingDestinationsContractTests, ReferenceInterfaceTests, ReferenceRefusalTests, ScheduledRunAnnouncementTests, SectionDeployRunSourceTests, SectionDetailTeardownTests, SectionProblemsSourceTests, StopQuestionsContractTests, TodaysClassContractTests, UndoSheetRecordStepTests, MarksFloorContractTests, PlaceholderFieldNamesSourceTests, CourseSettingsSaveTests.

Must-fail rows: `windows-app/notes/899-win-37-mustfail.json`, 14 rows, ASCII, each `old` once at the head (checked by script). Not run by me.

## Set aside

- A restore in another copy of Plantoir: that copy does not grey (the click refusal stands).
- A Rename Course sheet already open when a restore begins: Rename in the sheet is not greyed; Return is refused with the restore's reason.

## Parked

- none
