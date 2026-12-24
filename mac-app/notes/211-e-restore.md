**Invariant: when Restore can be pressed it finishes what it says: the copy comes back, whatever it takes the place of can be found again in the sidebar or in a folder that is named, and anything Plantoir can put right by itself it puts right without a word.**

# 211-e: Restore in Archived, and the restore sheets (#1162, #1163)

Started 2026-12-24 07:33 EST. Branch `issue/211-e-restore`, from `origin/int/71-twelfth-window` (671f101f0).

Rulings 211.14 b, 15, 21, 22 and 213 numbers 1 and 2. Contract first, then
Windows (**written, not built**, on no machine), then the Mac.

## Issues

#1162 (Restore for an archived course that is there) and #1163 (the restore
sheets). The packet held two drafts, so two were made, not one.

## What landed

| Ruling | Mac | Windows (written, not built) |
|---|---|---|
| 211.14 course | `WorkspaceModel.restoreOverWhatIsThere`, `CourseRestorer.restoreOverTheCourseThere`, `UndoRestoreBackupStep` | `CourseRestorer.RestoreFromArchived` |
| 211.15 question | `RestoreWholeCourseWording.confirmMessage(course:courseNow:)` | the same name |
| 211.21 kept folder | `WorkspaceModel.sayWhatWasKept` | `SidebarPane` half owed, below |
| 211.22 tidy | `WholeCourseRestore.tidyAnEarlierRestore`, `RestoreNotTidiedSheet` | `RestoreSettle.TidyAnEarlierRestore`; the sheet owed, below |
| 213.1 section | `CourseRestorer.restoreOverTheSectionThere`, `UndoRestoreSectionStep` | `RestoreFromArchived`, `ASectionWithoutItsCourse` |
| 213.2 reference | `ReferenceStaging`, `CourseRestorer.copyNumberComingBack` | the same names |

Pinned on both by `RestoreFromArchivedOverACourseTests`, every row.

## Owed: files other writers are in

**Mac, `SidebarView.swift`.** Both calls pass the item, not its course's code,
so a section with no course has no Restore on right-click:

- `if !workspace.restoreFromArchivedWaits(item.courseCode)` becomes
  `if !workspace.restoreFromArchivedWaits(item)`
- `situation.structuralHold = workspace.restoreFromArchivedWaits(item.courseCode)`
  becomes `situation.structuralHold = workspace.restoreFromArchivedWaits(item)`

Until then that right-click's Restore says the "Restore the course first"
sentence in an alert.

**Windows, `SidebarPane.xaml.cs`.** `RestoreArchived` still calls
`CourseRestorer.Restore`, which already does all three restores, but on the
window's own thread. Until this is in: the window waits while the course is
archived, a reference course that came back as another folder is not the one
selected, what was kept is not said, and the trail line does not name the
archive made first.

1. `ArchivedMenu`: the enabling line becomes
   `restoreItem.IsEnabled = !RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode) && !RestoreWaits(item.CourseCode) && !CourseActivity.ASectionWithoutItsCourse(item, Workspace.Courses)`
2. `RestoreArchived`: after the rename refusal,

```csharp
string? askedIn = Workspace.WorkspacePath;
if (askedIn is null || RestoreWaits(item.CourseCode)) return;
string zipKey = ZipKey(askedIn, item.CourseCode);
CourseRestorer.FromArchived back;
try
{
    try
    {
        lock (_zipping) _zipping.Add(zipKey);
        CopyMarkChanged?.Invoke();
        _window.ApplyMenuEnablement();
        RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
        back = await CourseRestorer.RestoreFromArchived(item, Workspace.CoursesDirectory(), Workspace.Courses);
    }
    finally
    {
        lock (_zipping) _zipping.Remove(zipKey);
        CopyMarkChanged?.Invoke();
        _window.ApplyMenuEnablement();
        RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }
}
```

   then the same three catches as `RestoreWholeCourse` (Try Again there calls
   `RestoreArchived(item)`). Its own trail note GOES: `RestoreFromArchived`
   writes it. When the folder has not moved, reload and select
   `back.CourseCode` (`SectionItem(back.CourseCode, number)` for a section),
   then `RevealTheSelection()`. When `back.Restored` is not null, say what was
   kept and the missing pictures exactly as `RestoreWholeCourse` does.
3. 211.21: both `ShowError(RestoredTitle(...), kept, ...)` calls also pass
   `setAsideFolders:` with the non-null ones of
   `Restored.KeptWhatWasReplacedAt` and `KeptWhatTheArchiveMayNotHoldAt`, which
   puts Show in File Explorer beside OK.
4. 211.22: a `catch (CourseRestorer.EarlierRestoreNotTidiedException)` before
   the general one, in both, shows a dialog with `EarlierRestoreNotTidiedTitle`
   and `EarlierRestoreNotTidied`, `CloseButtonText` Done, `PrimaryButtonText`
   Try Again and `DefaultButton` Primary; Try Again runs the same restore again.

## To know

- The ruled sentence names the folder "ICS3U before a restore". The contract's
  `{KEPT}` has always been the folder's real path
  (`courses/_backups/ICS3U/ICS3U as it was before restoring again <stamp>`) and
  still is, on both platforms, so that the sentence names a folder that exists.
  **For the director: the words shown therefore differ from the ruled example.**
- HIG read live: Alerts, Sheets, Buttons, Undo and redo.

- **A fault found on the way, older than this piece, fixed here.** The Mac never
  recognised a restore record this program itself had left: it compared whole
  lease bodies, and a lease body carries the moment it was made. So the sentence
  that said to quit Plantoir and open it again was never shown; the teacher was
  told the course was "being restored somewhere else". It now compares the
  process id, as Windows does (`RestoreSettle.isTheSameProcess`).
- The branch carries a cherry-pick of f7ff90dc0 (from `int/72`): a window test
  in the base did not compile, so nothing could be built without it.

## Set aside, one line each, not built

- An archive of a course you teach whose folder name a reference course has, or
  whose folder is there but is not a listed course, is still refused in today's words.
- An archived section whose folder is there but whose number is not in the
  settings is swapped, and the settings' list is left as it is.
- Folders a backup leaves out (such as `.git`) in a replaced section are kept
  and named on the trail only, not in a sheet.
- An archived section of a course kept for reference is refused as today.
- An archived section's Restore is grey too while its course is previewed or deployed.
- A backup's Restore on the Mac refuses, rather than greys, during a preview or deploy.
- A one-section restore this program left before it reached `stopped` waits for
  the next opening.
- Restoring a whole archived group (ruling 79) is not built; its rule is in the contract.

## For the clerk

Unit: RestoreFromArchivedOverACourseTests, RestoreRefusalContractTests,
RestoreWholeCourseContractTests, QuestionRowsContractTests, RestoreSettleTests,
UndoRestoreFromBackupStepTests, UndoRestoreFromArchivedStepTests,
UndoReplaceContentsTests, UndoSectionContentsTests, SubjectMenusContractTests,
MenuSectionRestoreClickTests, OpenMenuFollowsTheCourseTests,
CourseRestoreGreysTests, FolderRenameGreysTests, FolderRenameButtonsTests,
FolderRenameRefusalTests, UnitWordRenameGreysTests,
UnitWordRenameRefusesAtTheClickTests, RestoreTrailTests, ModelTests,
RemoveAndRestoreAskNothingTests, WholeCourseRestoreInTheBackgroundTests,
PicturesMissingReportTests, PictureNamesWindowsAllowsTests, SafetyCopyHeldFileTests.
Window: RemoveAndRestoreAskNothingUiTests, WholeCourseRestoreUiTests.

## What was run

- Mac, main Mac, own classes only: 369 tests in 28 classes, 1 failure, not this
  piece's: `OneSectionRestoreTests.testTheListNamesTheSameFilesTheirOwnersDo`
  (the product's list has `.cloudflare_sites/section2.address.json`, the test's
  does not; neither file is changed here). Debug build succeeded.
- Seen red: the first ten rows of `211-e-mustfail.json` applied together, 11
  tests failed, but row 5 as it was then did not bite. It was replaced and row 11
  added; those two were then seen red. Row 12 (a folder name taken) and the four
  Windows rows have not been run.
- Three passes under the lock, not two: the first stopped at the base's
  window test that did not compile.
- `help/build_help.py --check`: 0 failures.
- Not run: the whole Mac suite, any window test, `verify.sh`, anything on
  Windows. Nothing was looked at on screen, so the new sheet and the question
  without its sentence are unseen.
