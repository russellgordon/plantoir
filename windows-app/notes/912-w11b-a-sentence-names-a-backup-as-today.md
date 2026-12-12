# #912 W11b (Windows): every sentence that names a backup's file names it as it reads today

## Base

`origin/issue/912-w11a-a-small-backup-is-listed-as-its-whole-twin` at 5af564b84. Branch `issue/912-w11b-a-sentence-names-a-backup-as-today`.

Commits:
- Tests first dab4d2cbe: `Plantoir.Tests/SmallBackupSentenceTests.cs` (four tests) and `AssistWorkspace.BackUpACourse`, the injectable copy (the mac's `AssistToolRunner.backUpACourse`, an init property like `Today`; left alone it is `CourseArchiver.BackUpCourse`, so behaviour is unchanged). `AssistantBackup` calls it.
- Product 48e79949d: `BackupItem.NameAsShown` applied inside each sentence builder (below). No template changed.

## Mac files copied

- `windows-app/notes/785b-5a-2-a-sentence-names-a-backup-as-today.md` at `origin/dev` eb495c1ae, whole, with "Fix 1" (the rule and its site list).
- `mac-app/QuartzTeachers/Models/BackupItem.swift` 267 to 281 (`nameAsShown`; Windows' is W11a's `BackupItem.NameAsShown`).
- `mac-app/Tests/QuartzTeachersTests/SharedMediaContractTests.swift` 463 to 486 and 487 to 506; `StartOfYearTests.swift` `testTheAssistantIsToldASmallBackupsNameAsItsWholeTwin` (translated as tests 1, 2 and 3).

## Every site

Found by how a backup's file name flows: from the path `CourseArchiver.BackUpCourse` returns, from `BackupItem.FilePath`, and from `Session.BackUpOnce` in Copy a Page (`grep -rn "GetFileName(.*[bB]ackup\|[bB]ackupName\|backupFileName\|backupPath"` over `Plantoir.Core`, `Plantoir`, `Plantoir.Mcp`, then each value followed to where it is used).

### Sentences (through `NameAsShown`, inside the builder)

- `Plantoir.Core/Assist/AssistWording.cs` 175, `BackedUpCourse(course, fileName)`; caller `Plantoir.Mcp/PlantoirTools.cs` 2252 (`back_up_course`), the only one.
- `Plantoir.Core/Assist/AssistSectionRestore.cs` 32, `UnreadableBackup(name)`; thrown at 131 (`Path.GetFileName(backupPath)`, unchanged), shown by `AssistWindow.xaml.cs` as `error.Message`.
- `Plantoir.Core/Assist/StartOfYear.cs` 299, `StartOfYearWording.Fill`: the `backup` placeholder is filled through `NameAsShown`, in `Fill` and nowhere else. This covers `UndoAvailable`, `WriteFailed`, `UndoLeftSome`, `BackupHoldsIt` and `RestoreOffer`, filled at `AssistWorkspace.StartOfYear.cs` 273, `StartOfYearRestoreOffer.cs` 67 and `Plantoir/Views/StartOfYearDialog.cs` 209, 239, 302 (callers unchanged; each still passes the real file name).
- `Plantoir.Core/Assist/ClassChangeWording.cs` `OtherClassesMoved` (88), `ThePlaceForTheCopyIsStillTaken…` (126 and its three wrappers) and `TheCopyCouldNotBeMadeHidden…` (145 and its three wrappers), through one private `NamedBackup(backupPath)` (`NameAsShown(Path.GetFileName(backupPath))`); callers `AssistWorkspace.cs` 4217, 4537 to 4558.
- `Plantoir.Core/Models/CopyPageWording.cs` `Say`: the `{named}` placeholder (only `theBackupTaken` has it) is filled through `NameAsShown`; caller `Plantoir/Views/CopyAPageDialog.cs` 415, fed by `CoursePageCopy.cs` 534 / 558 (`BackupName`, unchanged).

### Trail lines (real name kept)

- `AssistWorkspace.cs` `AssistantBackup` ("assistant backed up the course as …") and the Section menu's `MenuBackedUpLine(MenuOfTheChange, …, Path.GetFileName(made), …)`.
- `AssistWorkspace.StartOfYear.cs` 263 to 265 (`StartOfYearStoppedPartWayLine`, the same `backupName` that `Fill` shows) and 300 (`backup …; preview not rebuilt`).
- `AssistWorkspace.HowITeach.cs` 307 (`HowITeachPage.TrailLineForAWrite`).
- `StartOfYearRestoreOffer.cs` 97 to 107 (`WholeCourseRestoreTrail.NoteDidNotGoAhead`).
- `UnitWordRenamer.cs` 216 and 311 (`; backup …`).
- `CoursePageCopy.cs` 786 (`; backup {outcome.BackupName}`).
- `CourseRestorer.cs` 339 to 391 and 411 to 447 (`backupFileName` to `WholeCourseRestoreTrail`).
- `Plantoir/Views/AssistWindow.xaml.cs` 278 (`SectionRestored`, "put the section back … from …").
- `Plantoir/Views/SidebarPane.xaml.cs` 1907 (`NoteDidNotGoAhead` before the archive).
- `ActivityTrail.cs` builders `StartOfYearStoppedPartWayLine`, `BackupMediaNotFoundLine`, `BackupCouldNotBeSavedLine`, `RestoredOneSectionFromTheMenuLine` (given the real name by their callers).

### Identifiers (real name kept)

- `Session.BackupName` / `Outcome.BackupName` in `CoursePageCopy.cs` 514 to 558 (handed to the dialog, which fills `theBackupTaken`).
- `StartOfYearOutcome.BackupPath`, `StartOfYearSessionUndo.BackupPath`, `StartOfYearStoppedPartWay.Backup` (a `BackupItem`, `FilePath` real).
- The restore's `backupFileName` (`CourseRestorer`, `StartOfYearRestoreOffer`), `_conversationBackupPath` in the assistant window.
- Sidebar automation ids `backup-{file}` and `allBackups-{file}` (`SidebarPane.xaml.cs` 554, 628): identifiers, not read aloud.
- `SharedMediaList` `backup` key and `SharedMediaStore` names (the store's own records).

## System words that can name the file

Not changed (the mac left its such sites for the director):
- `Plantoir/Views/SidebarPane.xaml.cs` 837 and 2164: a delete that fails shows `f.Problem` / `outcome.Failed[0].Problem`, the system's text, which can quote the real file name.
- `Plantoir.Core/Models/CourseArchiver.cs` 95, `AlertForAFailedBackUpNow`: any failure that is not the plain one shows `error.Message`.
- `Plantoir/Views/AssistWindow.xaml.cs` 273: "Nothing was put back: " + `error.Message`, which is `UnreadableBackup` (now the shown name) or a `File`/`ZipFile` error's own text.

## Where Windows differs

- Windows' start-of-year result names no backup when it succeeds (`StartOfYearWording.Done` has no `{backup}`); the mac's inline `detail` ("backed up first, as …") has no Windows counterpart. The failure sentence (`WriteFailed`) and the dialog's sentences go through `Fill`, held by test 1.
- `OtherClassesMoved` names the file only on Windows (a Windows extra, its own comment says); it is a sentence, so it goes through `NameAsShown` too.
- `CopyPageWording` has no `theBackupTaken` builder of its own: the fill is in `Say`, by the placeholder `{named}`, which only `theBackupTaken` carries.
- No Import for Reference door on Windows (#823), so the mac's Fix-1 sites (`ReferenceImportWording`) have nothing to copy.
- Test 3 drives `back_up_course` through `PlantoirTools` with `AssistWorkspace.BackUpACourse` handing back a small-named copy (the real zip, renamed), as the mac injects `backUpACourse`.

## Runs

- VM B (`winvm.sh` lock as `912-w11b`, wake, sync). First `guest/912-w8a-full-fetch.ps1` on dab4d2cbe: `FULL-FETCH-EXIT 0`, `[OK] Native runtime ready`, `BUILD-APP-EXIT 0`.
- Tests-first dab4d2cbe built: `guest/912-w11b-classes.ps1 -BuildOnly`, `BUILD-EXIT 0`, 0 errors. Not run there; the clerk sees them red on it: tests 1 and 2 red, test 3 red on the sentence (its trail assertion, checked first, green on the base), test 4 green (a guard).
- Product 48e79949d, one run: `SmallBackupSentenceTests`, `SmallBackupListingTests`, `SharedMediaWordingContractTests`, `StartOfYearTests`, `StartOfYearSheetTests`, `UndoStartOfYearStepTests`, `CopyAPageTests`, `CopyAPageNamesTests`, `UnitWordRenameContractTests`, `AssistSurfaceContractTests`, `AssistCardCommandTests`, `AddClassContractTests`, the section-restore classes (`AssistantRefusesDuringARenameTests`, `FolderRenameButtonsTests`, `FolderRenameShownTests`, `OneSectionRestoreContractTests`, `SectionRestoreTests`, `SectionSwapTests`, `UndoRestoreSetAsideSectionTests`), the classes that pin a touched builder (`CopyAPageRenameGreysTests`, `DeclinedPagesAreNamedTests`, `DuplicateClassTests`, `DuplicationWordingTests`, `UndoAcrossToolsTests`, `UndoDuplicateClassStepTests`, `WholeCourseRestoreSmallBackupTests`), `NamedGapLedgerTests`, `ContractTests`, `UndoWriterScanTests`, `DialogTitleScanTests`: **337 of 337**, 0 skipped (`TEST-EXIT 0`).
- Only these notes were added after the run. VM B parked and unlocked.

## Must-fail rows

`vm-tools/guest/912-w11b-mustfail.json`, ASCII. Not run by the writer; the clerk runs them. Each `old` counted once in its file at 48e79949d: R1 1, R2 1, R3 1, R4 1, R5 1.

- R1: `NameAsShown` returns its argument. Red: tests 1, 2, 3 and W11a's `SmallBackupListingTests` (`From` reads through it).
- R2: `CopyPageWording.Say` fills `{named}` as given. Red: tests 1 (`CopyPageWording.theBackupTaken`) and 2.
- R3: `StartOfYearWording.Fill` fills `{backup}` as given. Red: test 1 (the five `StartOfYearWording.*`).
- R4: `AssistWording.BackedUpCourse` names the file as given. Red: tests 1 (`AssistWording.BackedUpCourse`) and 3.
- R5: the assistant's backup trail line is given `NameAsShown`. Red: test 3 (the trail does not name the real file) and test 4.

## For documentation 12

- Windows' sentences that name a backup's file go through `BackupItem.NameAsShown` inside each builder (`AssistWording.BackedUpCourse`, `AssistSectionRestore.UnreadableBackup`, `StartOfYearWording.Fill`'s `{backup}`, `ClassChangeWording`'s three, `CopyPageWording`'s `{named}`).
- The activity trail and every identifier keep the real file name, so support finds the file on disk; `SmallBackupSentenceTests.TheTrailKeepsTheRealName` guards the trail sites.
- The system's own error text (a failed delete, `AlertForAFailedBackUpNow`'s `error.Message`) can still quote the real name; listed, not changed.

## Set aside

- A backup renamed by hand to an upper-case `.ZIP` small name is not small by the store's rule, so a sentence shows its ending: reached only by renaming in File Explorer; a sentence shows the real name, which is still the file on disk.

## Parked

None.

## Self-check

1. Tests-first dab4d2cbe built in VM B after the full fetch, before the push.
2. Every site classified above; every sentence site goes through `NameAsShown` inside its builder; no trail line or identifier does (test 4 guards thirteen trail sites).
3. `git diff --stat 5af564b84 -- contracts mac-app`: empty; no template changed.
4. Must-fail rows ASCII, each `old` once.
5. No string a teacher reads added.
6. The one edge case is under "Set aside".
