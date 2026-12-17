# Win-39 (#899): what is stored online only is asked about first (Round 28)

Started 22:03, hard stop 23:18. Base 837f58b43. VM A only (lock win-39).

- Tests first 1b2b8bbfd (stubs). Fix 84923a8a4 (Round 28 numbers 1, 2, 2b, 3); Obsidian's words 98aca55ef (Round 28 number 4, Core only, `UndoObsidianHold.DidNotCloseTitle` and `DidNotCloseText`; the menu item is a later piece).
- Several backups, some in OneDrive: `BackupDeleter.Delete` returns `AsksBeforeDeletingSeveral` with the ruled sentence and does nothing; after Delete the caller calls again with `onlineOnlyAnswered: true`: those online only go for good (`DeletedOnlineOnly`, a trail clause "deleted for good, stored online only: <names>"), the rest are one Undo step.
- One backup or one archive kept online only by another service: asked in Round 28 number 3's words (`OneDriveFile.IsKeptOnlineOnlyByAnotherService`: online only and under no OneDrive folder). OneDrive's archive: number 1's words.
- Every question goes through `TheTeacherChoseDeleteForGood(..., outcome.OnlineOnlyMessage)`.
- Words: `course-management.json` deleteBackup.oneDriveOnlineOnlySeveralQuestion, deleteBackup.anotherServiceOnlineOnlyQuestion, deleteArchive.oneDriveOnlineOnlyQuestion and anotherServiceOnlineOnlyQuestion; `shared-rules.json` undo.wording renameCourseObsidianDidNotCloseTitle, undoRenameCourseObsidianDidNotClose, redoRenameCourseObsidianDidNotClose. Both gates owed.
- Must-fail rows: `windows-app/notes/899-win-39-mustfail.json`, 15 rows, not run by me.

## Runs (VM A)
- Tests first 1b2b8bbfd: red by a build failure (a folded-step read in the new test, fixed in f2e1eb689) and by the stubs.
- c776bf8ea: app builds, 0 errors; 394 of 394 passed in 33 classes: AcceleratorDialogGateTests,BackgroundFinishFolderTests,BackUpNowCouldNotBeSavedTests,BackUpNowHeldFileTests,BackupOccasionTests,BackupProblemTitleTests,ConfirmationFolderGuardTests,CourseRenameUnderWayTests,DialogTitleScanTests,FolderRenameButtonsTests,FolderRenameGreysTests,FolderRenameRefusalTests,FolderRenameShownTests,MenuSectionRestoreClickTests,NoBackupShowsASizeTests,ObsidianNeverClosedUnaskedTests,OneDriveOnlineOnlyBackupTests,OnlineOnlyAskedFirstTests,OpenMenuFollowsTheCourseTests,PlaceholderFieldNamesSourceTests,QuestionDialogScanTests,ReferenceInterfaceTests,RemovalQuestionsContractTests,RestoreSettleTests,ReviseWithPresenceTests,SectionProblemsSourceTests,SmallBackupSentenceTests,UndoDeleteArchiveStepTests,UndoDeleteBackupStepTests,UndoObsidianHoldTests,UndoWordingHeldHereTests,UndoWriterScanTests,WholeCourseRestoreInTheBackgroundTests.
- Guest scripts `vm-tools/guest/899-win-39-classes.ps1` (the filter inside; a `|` filter passed through `winvm.sh suite` or `run` is cut by the shell, which is why the first runs printed nothing) and `899-win-39-detail.ps1`.

## Parked
- Several backups kept online only by another service (Dropbox, iCloud): Round 28 number 3 says "in the pattern of number 2" but gives no words; they go through the Recycle Bin as before.
- Obsidian didn't close for Undo New Course, Install Example Course, Import for Reference, Keep a Copy for Reference: no ruled words (`DidNotCloseText` answers null).

## Set aside
- A mix of OneDrive and another service in one choice of several: the OneDrive ones are asked about and counted, the other service's go through the Recycle Bin as before; reached by choosing backups from two cloud folders at once; the other service may not keep them for Undo. Log: the `backups deleted` trail line names each file moved; no line says another service kept it online only.

## For the director
- The mac's `UndoSweepFindingsTests.testTheUndoLinesSentencesAreTheContracts` compares a fixed map with every `undo.wording` key; it already lacks the course-rename keys, so it looks red before this piece too; check at the mac gate.

## Review fixes (2026-12-16-review-win-39.md), on db467f9f3
- MEDIUM 1, settled by the director: several backups another service keeps online only are asked once, in the review's three sentences (`deleteBackup.anotherServiceOnlineOnlySeveralQuestion` some/one/all), before anything is deleted; Delete removes all. A mix with OneDrive stays set aside. Row 16.
- LOW 1: the Recycle Bin clause counts and names only what went there. Row 17.
- LOW 2: the ones kept online only are deleted only when the step was not refused for a moment; otherwise they are named with the for-a-moment sentence and left. Row 18.
- Parked line for several from another service: void.
