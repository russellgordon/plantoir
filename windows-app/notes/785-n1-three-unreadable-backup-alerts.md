# #785 night-1 (Mac): three unreadable backups each say why

Base `origin/day12/integration-8` 3b31a91e7. Branch `issue/785-n1-three-unreadable-backup-alerts`.

## The invariant

When Restore from Backup... or Restore Section N refuses a backup because (a) it holds no copy of the course, (b) the course settings inside it cannot be read, or (c) its list of pictures cannot be read, the backup alert is titled `backupCouldNotBeOpenedTitle` ("This backup could not be opened.") with that case's own three paragraphs (Russell's pm round 2 of 2026-12-12, letter for letter), OK alone. Nothing else changes; `backupCouldNotBeOpened` is untouched.

## Contract (`contracts/course-management.json`, `backups.restoreWholeCourse.wording`)

- New keys beside `backupCouldNotBeOpened`: `backupHoldsNoCopy`, `backupSettingsUnreadable`, `backupPictureListUnreadable`; each three paragraphs joined by `\n\n`, `{CODE}` the course being restored.
- `joins`: a sentence after ruling 9's says which refusal shows which, under `backupCouldNotBeOpenedTitle`, from both doors; Import for Reference keeps `sharedMedia.wording.listUnreadable`.
- Rider (pm round 3): "Escape closes the alert as OK does" is now "On Windows, Escape closes the alert as OK does; on the Mac OK is the default button and answers Return". No Swift change; no Mac test asserted the old clause.

## Code

- `CourseRestorer.Problem.archiveUnreadable(String)` is gone; it is replaced by `backupHoldsNoCopy(code)` and `backupSettingsUnreadable(code)`, whose descriptions are Russell's messages. No other reason reached it (its four throw sites and one map were all (a) or (b)): `CourseRestorer.unpack` (a), the section restore's settings check (b), `WholeCourseRestore`'s `checkPayload` (b), `WholeCourseRestore.problem(for:)` mapping `RestoreSwap.Failure.unreadable`, which only says "it does not contain {CODE}" (a), and `WorkspaceModel.oneSectionRestoreRefusal` (b).
- `WorkspaceModel.saysTheBackupWillNotUnpack` became `backupCouldNotBeOpenedMessage(_:courseCode:)`: by case, never by words, it returns the message for `backupWillNotUnpack`, the two new cases and `SharedMediaStore.Problem.listUnreadable`, else nil ("Could not restore {CODE}" as before). Both restore catch blocks use it. The click-time refusal of Restore Section N with (b) takes the same title.
- (c) is told apart at the restore doors only; `ReferenceZipSource.putPicturesBack` is untouched and keeps `listUnreadable`.
- Activity record: (a) and (b) keep the `.unreadable` "did not go ahead" kind; (c) keeps `.otherProblem` as before. No new trail words.

## For the Windows twin (night-1w)

- Copy the three keys as `RestoreWholeCourseWording` constants with `{CODE}`, pinned by the contract test.
- Restore from Backup... and Restore Section N: a backup with no copy of the course, unreadable `course_config.json` inside it (at the click or at the restore), or an unreadable `.plantoir-backup.json` list in a small backup shows the backup alert titled `backupCouldNotBeOpenedTitle` with the matching message, OK alone. Tell it by the failure's kind, never by its words.
- Import for Reference from a small backup with an unreadable list keeps `sharedMedia.wording.listUnreadable`.
- Escape on these alerts: unchanged on Windows (closes as OK); the joins now say the clause is Windows only.

## HIG (Alerts, read live 2026-12-12)

"If the title is a complete sentence, use sentence-style capitalization and appropriate ending punctuation." "If you need to add an informative message, keep it as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation." The title is Russell's complete sentence with its full stop; the messages are his, unchanged. No layout change: the existing backup alert, OK alone, no invisible control.

## Runs

- Tests first 5a4e7ae83, RED (quoted): `OneSectionRestoreOrderTests.testABackupWhoseSettingsCannotBeReadSaysSo` ("Could not restore I..." vs the title; "The archi..." vs the message); `RestoreWholeCourseContractTests.testThreeUnreadableBackupsAreRussellsWords` (XCTUnwrap failed: the contract has no backupHoldsNoCopy); `WholeCourseRestoreDoorTests.testABackupHoldingNoCopyOfTheCourseSaysSo`, `testABackupWhoseSettingsCannotBeReadSaysSo`, `testASmallBackupWhosePictureListCannotBeReadSaysSo` (title "Could not restore ..." and message "The archive could not be opened: ..." / the list sentence). Guards green: `testTheReferenceDoorKeepsItsOwnListSentence`, `testAnUnreadableBackupIsNotNamedByTheUnpackersWords`, `testABackupThatWillNotUnpackSaysItCouldNotBeOpened`.
- Head: 25 classes (own four plus every class reading a changed file or `course-management.json`), 358 tests, 357 green on the first run; the one red, `BackupProblemTitleTests.testEveryProblemIsTitledWhereItIsSet` (title not set beside the message), fixed and that class plus `OneSectionRestoreOrderTests` rerun green: 358 of 358.
- The contract case "the backup's settings do not read" now `says` `backupSettingsUnreadable` (was `archiveUnreadable`); the Mac replay pins Russell's message. **Windows lines red until night-1w lands** (the review's list): `RestoreWholeCourseContractTests.EveryFaultCase("the backup's settings do not read")` (`ReplayAndCheck` refuses the new `says`; its `case "archiveUnreadable"` near 2026 becomes `backupSettingsUnreadable` with the new message) and `RestoreWholeCourseContractTests.EveryOtherWordingKeyIsHeldByName` (the three new keys). No Windows test reads the joins text. The `act` "archiveUnreadable" of `keptFolders.notInTheArchiveCases` is unchanged.
- Fix round (review M1, L1 to L3): Restore from Archived keeps the archive's own words for the two cases (`CourseRestorer.Problem.wordsForRestoreFromArchived`: "The archive could not be opened: it does not contain {NAME}" / "...: its course settings could not be read", exactly as before night-1), for an archived section and an archived course; tests first 919684705, RED seen: `testAnArchivedSectionWithNoFolderKeepsTheArchivesWords`, `testAnArchivedCourseWithNoCopyKeepsTheArchivesWords`, `testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords` (each got "Your course has not been changed. ..."). Windows: its Archived door must likewise keep its old words. The click-time refusal of Restore Section N is now thrown as `backupSettingsUnreadable` and told by its case; `restoredTitle`'s doc comment is back on it. Must-fail rows 5 and 6 added.

## Must-fail lines

`windows-app/notes/785-n1-mustfail.json`, 4 rows, every `find` unique at head (checked by script): (1) (a) mapped to a refusal sentence; (2) (b)'s middle paragraph dropped; (3) the reference door shows (c); (4) (a)'s title back to "Could not restore".

## Parked

- A backup holding exactly one folder of another course (only `HIST2O/`, restored as ICS3U) is not (a) today: the unpacker's fallback takes the single folder, so its settings decide. Should that be refused as (a) "does not hold a copy of ICS3U"?

## Set aside

none

## Self-check

1 one invariant (plus ruled rider, and the contract case rename it forces); 2 tests-first 5a4e7ae83 compiled, red quoted; 3 own and reader classes only, no gate, no UI class; 4 four must-fail rows, finds unique, none run; 5 no GCD/map/filter/reduce/$0 in added lines, MARK sections kept; 6 no interim state, no link code; 7 contract keys pinned by `RestoreWholeCourseContractTests`; 8 Set aside: none.
