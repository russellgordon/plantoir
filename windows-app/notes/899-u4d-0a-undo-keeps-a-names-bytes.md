# #899 U4d-0a: undo-keeps-a-names-bytes (part a, the forward write path)

Branch `issue/899-u4d-0a-undo-keeps-a-names-bytes`, built on `origin/issue/899-u4c-8-undo-of-a-made-folder-greys-when-it-would-remove-content` (96d81bb91). `origin/dev` (c7ca20711) is already inside that base, so no merge of `dev` was needed (0 commits of `dev` missing at hand-back).

## For PROGRESS

Mac, switch off, nothing a teacher sees. Every file and folder Undo's door writes, moves or makes GOING FORWARD, and every path it records, has exactly the name bytes it was given. New `Models/Undo/UndoPlacePath.swift` is the one place a path is joined (String concatenation) and a new entry made (`mkdir`, exclusive `open`, `rename`, `renamex_np` on the String). Contract: `shared-rules.json` → `undo.namesAreBytes` (rule text only).

## For documentation 12

One line for documentation 12 (Windows' Undo section): "Windows keeps names as given; never call `Normalize` outside a comparison." Nothing to build: Windows hands UTF-16 code units straight to NTFS, and `Normalize` appears in `windows-app/Plantoir.Core/Undo/` only inside comparisons (`UndoFormat.cs` 154 and 264, `UndoRecovery.cs` 242, `UndoWebsite.cs` 205). Contract key added: `shared-rules.json` → `undo.namesAreBytes` (`rule`, `why`), text only, no runnable cases, so no Windows test turns red and no `NamedGapLedger` row is held (a held row could never fail: the digest's trap "a ledger row that can never fail"). No `Reason899U4d`.

## What changed

- `UndoPlacePath` (new): `url(forPath:)` (by `URL(fileURLWithFileSystemRepresentation:)`; its comment says no URL derived from it keeps the bytes), `join(root:relative:)`, `parts(of:)` (resolves `.`, `..`, doubled slashes by splitting the String), `path(fromParts:)`, `parent(of:)`, `lastPart(of:)`, `canonical(_:)` (deepest existing part by `realpath`, the rest as given), `relative(of:under:)`, `makeFolders(_:made:)` (`mkdir`, shallowest first), `renameExclusively`, `rename`.
- `JournaledStep.swift`: `UndoFolderPlaces.relativePath`, `placeResolvingOnlyAbove` and `canonicalPath` work on `url.path` as a String through `UndoPlacePath`; `namedPath` names a folder move's `to` from its String's parent and last part.
- `UndoCheck.swift`: `UndoSwapTarget.place` (the String every new entry at the target is made on; `url.path` when not given). Set from the op's recorded path by `UndoPlacePath.join` for file targets of a check (line 466 area) and for `wholeTarget`'s move and tree targets. In `UndoSwap.swap`: `makeTheFolder(for: place)` by `mkdir` (and `foldersMade` as Strings, removed by `rmdir` on them); `stageAFile` no longer calls `createDirectory`; the rename in of a file (`swapAFile`), of a made folder, of a moved folder and of a taken-in folder go onto `target.place`.
- `JournaledWrite.swift` 264: a files step's targets carry `place` from the recorded relative path.
- `UndoOpKinds.swift`: `UndoTreeReading.make` makes the top folder, every folder and every file by `mkdir` and `UndoFiles.writeDurably(_:toPath:)` on Strings joined from `url.path` and the listing's names, so a made folder lists back as recorded.
- `UndoJournal.swift`: `UndoFiles.writeDurably(_:toPath:mode:)`, sharing the write-and-sync with the URL form.
- The way in: the door does not copy each caller URL's `.path` into a separate String at the planning call; it keeps the caller's URL as given (`plannedURL`, `plannedTrees`, `plannedFolderMoves`) and reads its `.path` as a String wherever a place is named or made (`UndoSwapTarget.place` defaults to it in `makeWithoutARecord`; `UndoFolderPlaces` reads it). No URL is derived from the caller's URL on the forward write path any more, so `.path` of a URL made by `url(forPath:)` or read from a listing keeps its bytes there.
- `UndoWriterScanTests`: counts changed for `UndoCheck.swift` (17 to 15), `UndoJournal.swift` (32 to 33), `UndoOpKinds.swift` (4 to 2), and a new `door` entry for `UndoPlacePath.swift` (3). No `waitsFor` flipped: this piece puts no new writer through the door.
- Documentation 09: paragraph "U4d-0a: undo-keeps-a-names-bytes (part a)".

## Left for 0b (the next writer)

Undo, Redo, put-backs and recovery. Note what 0a already did that 0b's list names: line 466 (`UndoCheck`'s file targets) and `wholeTarget`'s move (620 to 623) and tree (630) targets are built once for both directions, so they now carry `place` for Undo and Redo too, and a Redo's tree is made through 0a's `make` and renamed onto `place`. 0b still owns, untouched here: `putBackAKeptOriginal` (still `UndoSwap.rename`/`renameExclusively` on `target.url`), `besideURL` and `freeKeptName` (staged and kept names from `target.url.lastPathComponent`, decomposed), the visible kept name (`visibleName`, about line 1890), `followTheMove`, `placeOnDiskNow` (`JournaledStep.swift`, `URL(fileURLWithPath:)`), the shadow note (`JournaledWrite.swift` about 1522 records `target.url.standardizedFileURL.path`; 1557 rebuilds), every `UndoRecovery.swift` put-back and finish, and the `reverse()` renames in `UndoSwap.swap` (renames back onto `target.url`). 0b's tests 2, 3 and 5 (Redo of writeNew, of makeTree, of a move) may already pass at 0a's head because of the shared lines above; its must-fail rows 1 and 2 still break them (`appendingPathComponent` at 466; `createDirectory` in `make`).

## Runs

- Tests first, c1453af9f: `UndoNameBytesForwardTests` RED, 15 failures in 6 of 8 tests (`.dd/run-red.log`), all in the precomposed run: `testANewFileAndItsNewFolderLandAsGiven` ("wanted 55 6e 69 74 c3 a9 in …/courses/ICS3U"), `testAPageAbsentWhenPlannedLandsAsGiven` ("wanted 63 61 66 c3 a9 2e …"), `testAMadeFolderLandsAsGivenAndListsAsRecorded` (names, op path, and "the listing read back is not the one recorded"), `testAFolderMovedToANewNameLandsAsGiven` ("wanted 4c 65 c3 a7 6f 6e"), `testAStepWithNoRecordLandsNamesAsGiven`, `testAPathInsideTheWorkingFolderKeepsTheGivenBytes`. Green at that commit: test 3 (written over keeps the existing name) and test 6 (take-in members keep their bytes), which pin what already held. After the red run test 4's inner folder became `Médias` (was `Images`) so must-fail row 2 has an accented folder to break.
- Head: the brief's 9 classes plus `UndoWriterScanTests` (reads the changed files as source text) and `SharedRulesContractTests` (the rule set): 271 of 271 passed, 11 classes, 0 failures (`.dd/run-green2.log`).
- `python3 scripts/test_make_undo_traces.py`: OK (no op or trace changed).

## Must-fail lines

`windows-app/notes/899-u4d-0a-mustfail.json`, 4 rows, each `find` checked unique by script at the head; none run by me:
1. `UndoPlacePath.join` through `URL(fileURLWithPath:).appendingPathComponent(...).path` → `testANewFileAndItsNewFolderLandAsGiven`.
2. `UndoTreeReading.make` makes its folders by `FileManager.default.createDirectory(at: url.appendingPathComponent(folder))` → `testAMadeFolderLandsAsGivenAndListsAsRecorded`.
3. `relative(of:under:)` takes its tail from `standardizedFileURL` → `testANewFileAndItsNewFolderLandAsGiven` (the recorded-bytes check).
4. The move's destination renamed onto `target.url.path` → `testAFolderMovedToANewNameLandsAsGiven`.

## Set aside

- A working folder on exFAT or an SMB share: lookups there do not match across spellings, so a String-built URL may not even FIND an accented page; reached by keeping the working folder on a USB stick or a school share; Undo would say it cannot tell, or miss the page.
- A case-sensitive APFS volume holding both spellings of one name side by side: reached only by making them in Terminal; String keys would treat them as one place.
- A working folder whose own path carries an accent (`~/Documents/Cours de français`): `root.path` from `workingFolderURL` (`standardizedFileURL`) is decomposed, but only the parts below it are ever made new, so nothing lands re-spelled; reached by naming the working folder so; if ever wrong, a recorded path is still relative and keeps its bytes.

## Parked

None.

## For the director

- Q-N1 stands as the brief wrote it (a typed name lands decomposed through a caller that builds its URL from a String, as before Undo); not built.

## Self-check

1. One invariant; files changed: the brief's five Swift files plus new `UndoPlacePath.swift`, `shared-rules.json` (one rule text), the new test class, `UndoWriterScanTests` counts, documentation 09, these notes and the must-fail JSON.
2. Tests-first commit c1453af9f compiles and was seen red (lines quoted above).
3. Own classes only, once green at the head; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: `git diff origin/dev -- '*.swift'`, added lines, no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0`; MARK sections in `UndoPlacePath`, `UndoSwapTarget` and the test class.
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change.
7. No new runnable contract row: `undo.namesAreBytes` is text only, held nowhere (Windows keeps names by construction).
8. "Set aside" filled.
9. `git diff 96d81bb91 -- mac-app/QuartzTeachers/Models/Undo`, added code lines: none of `createDirectory`, `createFile`, `moveItem`, `copyItem`, `Data…write(to`, `appendingPathComponent`, `standardizedFileURL` (only doc comments that name them).
10. Every test ran with both spellings and compared bytes (hex of `readdir` names and of op paths' UTF-8), never Strings; test 4's listing check compares SHAs of listings read by `contentsOfDirectory(atPath:)`, which keeps bytes.
