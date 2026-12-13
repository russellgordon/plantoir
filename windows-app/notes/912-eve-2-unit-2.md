# #912 eve-2: the folder message names the folder as ruled, "unit 2" (Mac and Windows)

Brief: `vm-tools/briefs/2026-12-12-eve-2-unit-2.md`. Ruling: `2026-12-12-RULINGS-pm.md` round 5, "A folder inside Media that cannot be read": open the folder “unit 2” in the Finder (File Explorer on Windows). Base `origin/day12/integration-11` 731944ff4.

## For PROGRESS

When a backup stops because a folder inside the course's Media folder cannot be listed, the message now names the folder by its path inside Media, "unit 2" or "unit 2/week 1", never "Media/unit 2", on the Mac and on Windows. The words of the sentence are unchanged.

## How the path is formed

Both throw sites put the walk's path (from the course folder, `Media/unit 2`) through the helper the missing-pictures dialog already uses for its rows: the Mac's `RestoreWholeCourseWording.pathInsideMedia` and Windows' `RestoreWholeCourseWording.PathInsideMedia`, which take off a leading "Media/" and nothing else.

- Mac: `SharedMediaStore.swift`, `walk(...)`, `throw Problem.mediaFolderUnreadable(RestoreWholeCourseWording.pathInsideMedia(relativePath))`.
- Windows: `SharedMediaWalk.cs` about 120, `throw SharedMediaProblem.MediaFolderUnreadable(RestoreWholeCourseWording.PathInsideMedia(relativePath))`.

## Premise found false (for the director)

The brief says the morning's file message names “unit 2/graph.png”. In code it does not: `mediaUnreadable` is filled with the walk's own path, "Media/unit 2/graph.png", on both platforms (Mac `SharedMediaStore.swift` the checksum throw `Problem.mediaUnreadable(file.path)` and `keep(...)`'s `pathForWords`; Windows `SharedMediaWalk.cs` 140, `SharedMediaStore.cs` 214 and 370), and the pm-1 tests pin "Media/unit 2/graph.png" (Mac `SharedMediaStoreTests.testAFileThatCannotBeReadStillSaysTheFilesSentence`, `SharedMediaContractTests.testCouldNotBeReadGivesTheReasonThenTheNextStep`). The morning ruling's approved words say “unit 2/graph.png”. This piece changed only the folder message (its one invariant), so the file and folder messages now name their paths differently. Recommended: a small piece puts the file message's sites (the same `mediaUnreadable`, `mediaChangedWhileBeingSaved` and `copyDidNotMatch` sites) through the same helper, both platforms; not a question for Russell, since the morning ruling already settles the words.

## Contract

`course-management.json` → `backups.sharedMedia.wordingWhy`: one sentence added saying the folder message's {PATH} is the folder's path inside the Media folder ("unit 2"), without "Media/". No key, no template changed. The `Media/unit 2` entries in `file-formats.json` (the small backup's list example) are paths in a file, not words a teacher reads: unchanged. Contract touched: both gates.

## For documentation 12

Windows done in this branch (see above). Tests changed to the ruled path: `SharedMediaWalkTests.AFolderThatCannotBeListedIsNamed` ("locked"), new `AFolderDeeperInsideMediaIsNamedByItsPathInsideMedia` ("unit 2/week 1"), `BackupDoorTests.ARefusedCopyThrowsTheStoresSentenceAndPublishesNothing` ("locked"), and the example paths in `SharedMediaWordingContractTests` and `BackUpNowCouldNotBeSavedTests`.

## Interface

Text only: the path inside a sentence already approved. HIG Writing (read for night-6, same sentence): "be clear about what someone can do to fix it." No control added.

## Runs

- Tests first `151d8b7b3`, Mac red, 4 failures as expected (64 run): `SharedMediaStoreTests.swift:834 testAFolderThatCannotBeListedRefusesWithTheFoldersOwnEnding: XCTAssertEqual failed: ("Optional(...mediaFolderUnreadable("Media/unit 2"))") is not equal to ("Optional(...mediaFolderUnreadable("unit 2"))")` (and 835, 839 in the same test); `SharedMediaStoreTests.swift:863 testAFolderDeeperInsideMediaIsNamedByItsPathInsideMedia: ... ("Media/unit 2/week 1") is not equal to ("unit 2/week 1")`.
- Mac at the code (`SharedMediaStoreTests`, `SharedMediaContractTests`, `UndoWriterScanTests`, the last reads `SharedMediaStore.swift` as source): 64 of 64 passed.
- Windows: `win-proof.sh vmb eve2-unit2 0be3b2612 SharedMediaWordingContractTests,SharedMediaWalkTests,BackupDoorTests --red 151d8b7b3` (`vm-tools/runs/eve2-unit2.proof.txt`): red at the tests first, 3 failed (`SharedMediaWalkTests.AFolderDeeperInsideMediaIsNamedByItsPathInsideMedia`, `SharedMediaWalkTests.AFolderThatCannotBeListedIsNamed`, `BackupDoorTests.ARefusedCopyThrowsTheStoresSentenceAndPublishesNothing`); at the code 24 of 24 passed. FETCH-RUNTIME-EXIT 1 / BUILD-APP-EXIT 1 are VM B's known ones; the test build 0.
- `origin/dev` was already in the base; nothing to merge.

## Must-fail lines

Mac: `windows-app/notes/912-eve-2-mustfail.json`, 2 rows. Windows: `vm-tools/guest/912-eve-2-mustfail.json`, 2 rows. Every `find`/`old` exactly once at the head (checked by script). Not run by the writer.

## Set aside

- The Media folder itself cannot be listed: the walk's path is "Media", which the helper leaves as it is, so the message says open the folder "Media" in the Finder (File Explorer). A teacher reaches it only when the course's whole Media folder loses its read permission or is mid-sync as a placeholder; nothing goes wrong beyond the message naming "Media", which is where the teacher looks. On the Mac a Media folder whose own facts cannot be read is skipped (no small backup list) before the walk is reached.

## Parked

None.

## For the director

Contract touched: both gates. The file message's "Media/" (above) is owed to a small follow-up piece.

## Self-check

1. One invariant; files: two throw sites, the contract's wordingWhy, the tests, notes. 2. Tests first compiles and was red (quoted). 3. Own classes only, once green; no gate, no suite, no UI class. 4. Must-fail rows written (2 Mac, 2 Windows), every find exactly once, none run. 5. House style: no GCD, map, filter, reduce or `$0` in new lines; no new type. 6. No interim state, no link code; only the folder's path in an approved sentence changed for a teacher. 7. No contract key added or changed; the template keys stay pinned by the existing tests. 8. Set aside filled.
