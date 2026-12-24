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
| 211.21 kept folder | `WorkspaceModel.sayWhatWasKept` | `SidebarPane.SayWhatARestoreKept` |
| 211.22 tidy | `WholeCourseRestore.tidyAnEarlierRestore`, `RestoreNotTidiedSheet` | `RestoreSettle.TidyAnEarlierRestore`, `SidebarPane.AskToTryAgainAfterAnEarlierRestore` |
| 213.1 section | `CourseRestorer.restoreOverTheSectionThere`, `UndoRestoreSectionStep` | `RestoreFromArchived`, `ASectionWithoutItsCourse` |
| 213.2 reference | `ReferenceStaging`, `CourseRestorer.copyNumberComingBack` | the same names |

Pinned on both by `RestoreFromArchivedOverACourseTests`, every row.

## The sidebar's part (after int/73 was merged in)

- Mac `SidebarView.swift`: the row's menu asks about the archive itself, so a
  section with no course has no Restore on right-click.
- Windows `SidebarPane.xaml.cs`, **written, not built**: `RestoreFromTheArchive`
  (the copy made off the window's thread, the course marked as being copied),
  `SayWhatARestoreKept` (Show in File Explorer beside OK, both restores),
  `AskToTryAgainAfterAnEarlierRestore` (Try Again, the default, and Done), and
  the archived row's grey Restore. No selection or key handling changed.

## To know

- The kept-folder sentence names the folder by its real name ("ICS3U as it was
  before restoring again <date>", in ICS3U's backups folder), not the ruled
  example "ICS3U before a restore". Ruling 211.21 itself says "The folder's
  name is a sample", and that very name is already another folder's: what a
  restore that STOPPED part way had set aside. Left as it is.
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
  whose folder is there but is not a listed course, is still refused; the latter
  now in words that are true ("ICS3U was left as it was, because the restore could
  not finish:" and the system's reason), never "already in Courses & Clubs".
- An archived section whose folder is there but whose number is not in the
  settings is swapped, and the settings' list is left as it is.
- Folders a backup leaves out (such as `.git`) in a replaced section are kept
  and said on the trail only. The words `leftOutKeptOne` and `leftOutKeptMany`
  say "Backups leave out ... so it was not put back", which is not true of a
  restore from Archived. For the owner, a proposed sentence: "The folder “.git”
  that was in Section 1 is kept in “ICS3U not in the archive ...” beside your
  backups, because Archived leaves it out."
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
PicturesMissingReportTests, PictureNamesWindowsAllowsTests, SafetyCopyHeldFileTests,
BackgroundFinishFolderTests, ConfirmationFolderGuardTests, QuestionDialogScanTests,
DialogTitleScanTests, BackUpNowHeldFileTests, BackUpNowCouldNotBeSavedTests,
BackupProblemTitleTests, OneDriveOnlineOnlyBackupTests, UndoNothingStartsWhileUndoingTests.
Window: RemoveAndRestoreAskNothingUiTests, WholeCourseRestoreUiTests.

## What was run

- Mac, main Mac, own classes only: 369 tests in 28 classes, 1 failure:
  `OneSectionRestoreTests.testTheListNamesTheSameFilesTheirOwnersDo`. The
  product's list was right and the test was not: #915 (e6c780c89) added
  `.cloudflare_sites/section<N>.address.json` to the list and its owner
  (`RollOverAddressWord.waitingURL`), not to this test. Fixed here.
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
- After int/73 was merged: 428 tests in 32 classes, 1 failure, int/73's own:
  `AccessibilityNamesTests.testTheSheetsControlsAndTablesAreNamed`
  (`sectionVerbSheetRollOverWebsite` in `SectionVerbSheetRollOver.swift`, a file
  this branch does not change). `OneSectionRestoreTests` passes. Debug build
  succeeded. Must-fail rows 17 to 20 (the sidebars) have not been run.

## The review's fixes, 2026-12-24

Mac: must-fail rows 24 to 26 seen red, then 414 tests in 25 classes, 0 failures,
and a Debug build. Rows 21 to 23 are Windows: written, not built, not run.

## The writer scan: each new writing call, and its verdict

None is a change to a teacher's work outside a step, so none is routed anew;
each is named in `UndoWriterScanTests` on its platform with its reason.

Mac, `CourseRestorer.swift` (4, not a step):
1. `isKeptForReference`, `/usr/bin/unzip -p`: reads the archive, writes nothing.
2. `restoreOverTheSectionThere`, `createDirectory`: the restore's own staging folder.
3. The same, `moveItem`: the unzipped section, from staging to staging.
4. `holdItUnderItsNewNumber`, `configuration.write`: the settings of the unpacked
   copy in staging, before the step takes the copy in.

Mac, `UndoArchiveMove.swift` (3, the door): the held place made, the archive moved
into it, the archive moved back when the restore did not happen. This one IS a
write Undo takes back: it is the step's own `move` op, recorded before it is made.

Mac, `UndoHeldByZip.swift` (2, the door), both in the list's prune: the archive
renamed back into Archived, and the archive deleted once its step leaves the list.

Windows, the same: `CourseRestorer.cs` 3 (the staged section moved inside staging;
the zip of a renumbered reference course made in the held place, and deleted when
the step is not made), `UndoRestoreSectionStep.cs` 3 and `UndoRestoreBackupStep.cs`
3 (the archive's `move` op, as the Mac's three), `UndoHeldByZip.cs` 2 (the prune).

## Seven Windows failures of 2026-12-24 (VM C, a951109e2): all in the tests

- `EveryCaseOfWhereAReferenceCourseComesBack` (4): the archive the test made had a
  time no archive has (`10-00-00`, not `100000`), so it was no archive at all.
- `EveryCaseOfWhatRestoreInArchivedDoesWithASection`: compared the settings byte for
  byte, though removing and adding a section each write them; the pages were right.
- `AnArchivedRowReadsWhatItsRestoreWaitsFor`: took the copy's lease in its own
  process, which never stands in its own way. The app asks `IsZipping` for its own.
- `EveryOtherWordingKeyIsHeldByName`: `sectionNeedsItsCourse` is said, and pinned by
  the section test, but was not on this test's list of what is said.

Corrected, not built here.
