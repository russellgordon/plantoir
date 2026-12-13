# #912 eve-2b: the could-not-be-read FILE message names the file by its path inside Media (Mac and Windows)

Branch `issue/912-eve-2b-file-path-inside-media`, base eve-2's head `origin/issue/912-eve-2-unit-2` 749ddb8a8. Tests-first commit 69660058c.

## The invariant

Every message that names a picture file Plantoir could not read, that changed while it was being saved, or whose copy did not match names it by its path inside the Media folder ("unit 2/graph.png", never "Media/unit 2/graph.png"), on the Mac and on Windows, through the one helper the folder message uses (`RestoreWholeCourseWording.pathInsideMedia` / `PathInsideMedia`), at the throw sites, so every action that shows the message (Back Up Now's small copies, the safety copies, the assistant's copies, Undo's hold) gets it once.

## For PROGRESS

Mac `SharedMediaStore.swift`: the four file throw sites (`mediaUnreadable` at the checksum read and at `keep`, `mediaChangedWhileBeingSaved`, `storeCopyDidNotMatch`). Windows `SharedMediaWalk.cs` (`MediaUnreadable` in the walk) and `SharedMediaStore.cs` (the same four). The restore's missing-pictures table already reads the same helper (`PicturesMissingReport`): unchanged. Paths inside the small backup's list (`file-formats.json`, `restoreCases`) are file content, not words: unchanged.

## For documentation 12

Windows is done in this piece (same helper at the same sites). Contract: `course-management.json` -> `backups.sharedMedia.wordingWhy` gains one sentence: the {PATH} of `mediaUnreadable`, `mediaChangedWhileBeingSaved` and `copyDidNotMatch` is the file's path inside Media, without "Media/". No key added or renamed; no ledger row.

## HIG (read live 2026-12-13, Writing)

- "Write clear error messages."
- "Give clear guidance and use consistent language throughout processes with multiple steps." The file and the folder message now name a place the same way.
No control added or changed.

## Runs

- Mac red at 69660058c (`SharedMediaStoreTests`, `SharedMediaContractTests`: 61 tests, 9 failures), e.g. `testAFileThatCannotBeReadStillSaysTheFilesSentence`: `mediaUnreadable("Media/unit 2/graph.png")) is not equal to (... mediaUnreadable("unit 2/graph.png"))`; `testAFileThatStopsReadingBeforeItsCopyIsNamedByItsPathInsideMedia` the same; `testAPictureThatChangesWhileBeingSavedIsNamed`: `mediaChangedWhileBeingSaved("Media/unit 2/graph.png")`; `testACopyThatDoesNotMatchNamesThePictureByItsPathInsideMedia`: `The copy of "Media/unit 2/graph.png" did not match`; `testTheFilesPathIsItsPathInsideMedia` (the wordingWhy).
- Mac green: SharedMediaStoreTests, SharedMediaContractTests, NoBackupShowsASizeTests, UndoWriterScanTests, CourseManagementContractTests (5 classes, 94 tests, 0 failures).
- Windows: `win-proof.sh` with `--red 69660058c`, classes SharedMediaWordingContractTests, SharedMediaWalkTests, SharedMediaWriterTests, BackupDoorTests, BackUpNowCouldNotBeSavedTests and every source-scan class; proof file `vm-tools/runs/912-eve-2b.proof.txt`: RED-CHECK 4 failed of 33 at 69660058c (the four eve-2b tests of SharedMediaWriterTests and BackupDoorTests); CLASSES 1201 passed of 1202 at cfe20aaa8, the one failure `LinksChecklistRefusedCopyTests.AnUnreadablePictureSaysTheSharedSentenceWithItsBlankLine` pinning "Media/graph.png" (the Links checklist's safety copy, another action that shows this message): its expectation changed to "graph.png" in the next commit, NOT re-run by the writer (VM lock waits ran past the hard stop); the clerk's proof owes it. Known: FETCH-RUNTIME-EXIT 1, BUILD-APP-EXIT 1, test build 0.

## Must-fail lines

Mac `windows-app/notes/912-eve-2b-mustfail.json` (2: helper dropped at the checksum read, line about 499; at `keep`'s unreadable throw, about 657). Windows `vm-tools/guest/912-eve-2b-mustfail.json` (2: `SharedMediaStore.cs` checksum read, about 214; `Keep`'s unreadable throw, about 370). Each `find`/`old` once at the head (checked by script). Not run by the writer.

Departure from the brief: the brief's Windows row 1 is at `SharedMediaWalk.cs` 140 (`MediaUnreadable` when `FileInfo` fails on a file the folder listing returned). No test reaches that line deterministically (it needs the file to vanish or be refused between the listing and `FileInfo`, and `FileInfo` falls back to the listing's own attributes when refused), so a row there could only stay green. The helper is there all the same; the row is put at the store's checksum read, which `BackupDoorTests.AHeldPictureStillSaysTheFilesSentence` reaches.

## Set aside

- A file that vanishes between the Windows walk's folder listing and its size read: named by its path inside Media like the rest, but no test can stage it.

## Parked

1. The backslash message (`mediaNameCannotBeKept`, "“Media/unit 2/a\b.png” has a backslash in its name, so no backup was saved. Rename it, then try again.") still names the file with "Media/". Should it say "unit 2/a\b.png" too, like the other file messages? Recommended: yes. Not built: outside the brief's sites.

## For the director

- `contracts/` touched: both gates. Merges after eve-2 in one window (N3). If eve-2's review changes the helper, merge its new head in first.

## Self-check

1. One invariant; files: the two stores, the Windows walk, the contract's wordingWhy, tests, notes, rows. Yes.
2. Tests-first commit compiles and was red on the Mac (quoted above); Windows red is the proof's `--red`.
3. Own classes and source readers only, through `xlock.sh` and `win-proof.sh`; no gate, no suite. Yes.
4. Must-fail rows written, each `find` once, none run by me. Yes.
5. House style: no GCD, no map/filter/reduce/`$0` in my lines. Yes.
6. No interim state; no new control; nothing deploys. Yes.
7. No contract row added; wordingWhy only. Yes.
8. "Set aside" filled. Yes.
