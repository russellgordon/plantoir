# #912 night-6: a Media folder that cannot be read gets its own ending (Mac)

Brief: `vm-tools/briefs/2026-12-12-night-6-folders-own-ending.md`. Ruling: `2026-12-12-RULINGS-pm.md` round 5, "A folder inside Media that cannot be read", "Folder's own ending (Recommended)", letter for letter. Base `origin/dev` 3b31a91e7.

## For PROGRESS

When a safety copy stops because a folder inside the course's Media folder cannot be listed, the teacher now reads the reason as before, a blank line, then "Wait for the working folder to finish syncing, then try again. If it happens again, open the folder "Media/unit 2" in the Finder to check that it can be opened." A file that cannot be read still says pm-1's sentence, unchanged.

## For documentation 12 (For the Windows twin, night-6w)

- Contract, `course-management.json` -> `backups.sharedMedia.wording`: two new keys after `mediaUnreadable`: `mediaFolderUnreadable` (the Mac's, "in the Finder") and `mediaFolderUnreadableOnWindows` (same sentence, "in File Explorer"). `wordingWhy` gained one sentence naming both and the ruling.
- Windows shows `mediaFolderUnreadableOnWindows`, filled with `{PATH}` as the walk gives it (`Media/unit 2`), the path in both places.
- Windows throw site to change: `windows-app/Plantoir.Core/SharedMedia/SharedMediaWalk.cs` 120 (`throw SharedMediaProblem.MediaUnreadable(relativePath)` when a folder cannot be listed) becomes a new case `MediaFolderUnreadable`; add it to `SharedMediaProblemCase` (`SharedMediaProblem.cs` 11), its sentence (73 to 74), a factory beside 123, and the key in `SharedMediaWording.cs` 104. The file sites stay `MediaUnreadable`: `SharedMediaStore.cs` 214 (a walked file's checksum) and 370 (a copy whose source no longer reads).
- Windows' 19-key wording pin turns red on this branch until night-6w lands (expected; same merge window).

## Interface

Text only. HIG Alerts, read live 2026-12-12: "If you need to add an informative message, keep it as short as possible, using complete sentences, sentence-style capitalization". HIG Writing, read live 2026-12-12: "When an error message is necessary, display it as close to the problem as possible, avoid blame, and be clear about what someone can do to fix it." The folder's ending names the one thing to do with the folder, in complete sentences. Quotes straight, as the reason's are (pm-1's rule). No control added; nothing else changed.

## Surfaces that show the sentence (each now shows both paragraphs for a folder, no rewording)

- `AssistToolRunner.swift` 1533: "Nothing was changed: " + the sentence.
- `LinksChecklistPublisher.swift` 567 and 585: "Nothing was changed: " + the sentence; 564 `publishStoppedPartWay(problem:)`.
- Trail lines `assistantCouldNotBackUpLine` / `sectionMenuCouldNotBackUpLine` through `ActivityTrail.note`, one line by construction (pm-1's guard).
- `CourseArchiver.sentenceForAFailedBackUp` returns `localizedDescription`; `isAPlainBackUpFailure` is not a switch and says false for every store case but `couldNotSave`, so the folder case is not plain (no change needed).
- Restore's walk (`SharedMediaStore.swift` restore path) is `try?`: no sentence reaches a teacher from it.
- Barred-word scans: "Finder" and "File Explorer" are not in either list; both green with no exception added.

## Runs

- Tests first `d80e30d89` (the case and an empty constant exist only so it compiles), red, 8 failures as expected:
  - `SharedMediaContractTests.swift:393: testAFolderThatCannotBeReadGetsItsOwnEnding : XCTAssertEqual failed: ("nil") is not equal to (... in the Finder to check that it can be opened.")` (and 394, 395, 402, 404, 410 in the same test)
  - `SharedMediaContractTests.swift:317: testEveryStoreSentenceIsTheContractsWording : XCTUnwrap failed ... No backups.sharedMedia.wording.mediaFolderUnreadable`
  - `SharedMediaStoreTests.swift:833: testAFolderThatCannotBeListedRefusesWithTheFoldersOwnEnding : XCTAssertEqual failed: ("Optional(...mediaUnreadable("Media/unit 2"))") is not equal to ("Optional(...mediaFolderUnreadable("Media/unit 2"))")`
  - Guard `testAFileThatCannotBeReadStillSaysTheFilesSentence` green before and after.
- At the code: `SharedMediaContractTests`, `SharedMediaStoreTests`, `BackUpNowCouldNotBeSavedTests`, `CourseArchiverTests`, `UndoWriterScanTests` (reads `SharedMediaStore.swift` as source): 76 of 76 passed.

## Must-fail lines

`windows-app/notes/912-n6-mustfail.json`, 3 rows, every `find` exactly once in its file (checked by script): (1) the walk throws `mediaUnreadable` again; (2) the constant says "the file is not damaged"; (3) "in File Explorer" in the Mac constant.

## Set aside

- The ruling's example says "unit 2"; the code says "Media/unit 2" in both places. Should "Media/" be dropped from the folder's name (it would then differ from pm-1's file sentence, which keeps it)? Recommended: keep the path as given. Kept as given.

## Parked

None.

## For the director

Contract touched: both gates, merge window with night-6w.

## Self-check

1. One invariant; files: the two Swift files, the contract, two test classes, notes. 2. Tests first compiles and was red (quoted). 3. Own classes only, once green; no gate, no suite, no UI class. 4. Must-fail rows written, finds unique, none run. 5. House style: no GCD, map, filter, reduce or `$0` in new lines; MARK sections present. 6. No interim state, no link code; only the folder case's sentence changed for a teacher. 7. Contract keys pinned by `testEveryStoreSentenceIsTheContractsWording` and the new test; the Windows key read on Windows by night-6w. 8. Set aside filled.
