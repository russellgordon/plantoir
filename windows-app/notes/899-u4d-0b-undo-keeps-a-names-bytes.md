# #899 U4d-0b: undo-keeps-a-names-bytes (part b: Undo, Redo, put-backs and recovery)

Branch `issue/899-u4d-0b-undo-keeps-a-names-bytes`, built on 0a's head `origin/issue/899-u4d-0a-undo-keeps-a-names-bytes` (5a8241538). `origin/dev` is already inside it (0 commits of `dev` missing at hand-back), so no merge commit was needed.

## For PROGRESS

Mac, switch off, nothing a teacher sees. Undo, Redo, put-backs and recovery make and put back every name with exactly the recorded bytes, and a tree made again lists as recorded. No contract change.

## For documentation 12

Written into documentation 12 (end of the Undo section, "Undo keeps a name's bytes"): "Windows keeps names as given; never call `Normalize` outside a comparison." (0a's line.) Nothing to build on Windows; no contract key added or changed; no `NamedGapLedger` row; no `Reason899U4d`.

## What changed

- `UndoPlacePath`: `url(root:relative:)` (join, then `url(forPath:)`) and `url(beside:named:)` (a name in the folder holding a path).
- `UndoCheck.swift`: every `root.appendingPathComponent` (file, move and tree targets in both directions, the move's `from`, kept-file lookups) is `UndoPlacePath.url(root:relative:)`. `UndoSwapTarget.placeURL` (from `place`) is what every rename onto a target and every name beside it is made from: `besideURL`/`freeKeptName` calls, `reverse()`'s renames back (move, made tree, taken-in tree, folder set aside), `putBackAKeptOriginal`, the take-in's send-back, the take-out's renames. `besideURL`, `goneURL` and `renameToAVisibleName` build names from Strings (`lastPart`, `url(beside:named:)`); `followTheMove` and the folders a move left out by `url(root:relative:)`; `tidyLeftovers`' staged, original and place URLs by `url(root: folder, relative: name)`; the kept names a move records read by `lastPart(of: keptURL.path)`.
- `UndoRecovery.swift`: every `root.appendingPathComponent` is `url(root:relative:)`; `keptOriginalFiles` and `foldersKeptAside` list and name from the place's String; `insideTheFolder` by `UndoPlacePath.relative`; a carried side's member by `url(root:relative:)`; kept names by `lastPart`.
- `JournaledWrite.swift`: the shadow note records each target's `place`; its tidy rebuilds by `url(forPath:)`.
- `JournaledStep.swift`: `placeOnDiskNow` works on `url.path` parts and returns `url(root: move.from, relative: inside)`.
- Documentation 09: "U4d-0b: undo-keeps-a-names-bytes (part b)". Documentation 12: the line above.
- `UndoWriterScanTests`: no count changed (green at the head); no `waitsFor` flipped (no new writer through the door).

## Runs

- Tests first, 1ebbf5f52: `UndoNameBytesBackwardTests` RED, 3 failures in 2 of 7 tests (`.dd/run-red.log`), precomposed runs:
  - `testRecoveryPutsAPageBackAsItWasNamed` (line 213): "wanted 63 61 66 c3 a9 20 …" (the visible "(kept by Undo)" name re-spelled).
  - `testTheShadowNoteNamesThePlaceAsGiven` (line 245): the note's target was `/var/fo…` decomposed; (line 253) "the staged file beside the page carries its bytes".
  - Green already at 0a's head, as 0a's notes foresaw: tests 1 to 5 (Undo's file targets at 466 and the move and tree targets are shared with 0a's forward lines) and test 6's put-back of the page itself. Must-fail rows 1 and 2 are their proof.
- Head: 9 classes (the brief's 8 plus `UndoWriterScanTests`, the only class that reads a changed file as source text): 94 of 94 passed (`.dd/run-green.log`).
- No `contracts/` touched, so no traces test.

## Must-fail lines

`windows-app/notes/899-u4d-0b-mustfail.json`, 4 rows, every `find` checked unique by script at the head; none run by me.
1. Undo's file target `place` rebuilt by `root.appendingPathComponent(path).path` → `testARemovedPageIsPutBackAsItWasNamed`.
2. `UndoTreeReading.make`'s folders by `createDirectory` (0a's row 2 find) → `testAMadeFolderIsMadeAgainAsRecorded`.
3. Recovery's place for a kept page (`keepPagesWhosePlaceIsTaken`) by `root.appendingPathComponent` → `testRecoveryPutsAPageBackAsItWasNamed`. The brief named `UndoRecovery` 474 (`removeSupersededKeptCopies`), which only looks up and makes no entry, so no test could turn red there; the decision test 6 judges is the visible name, made from this place.
4. The shadow note recording `target.url.standardizedFileURL.path` → `testTheShadowNoteNamesThePlaceAsGiven`.

## Set aside

- A working folder on exFAT or an SMB share: lookups there do not match across spellings, so a String-built URL may not even FIND an accented page; reached by keeping the working folder on a USB stick or a school share; Undo would say it cannot tell, or miss the page.
- A case-sensitive APFS volume holding both spellings of one name side by side: reached only by making them in Terminal; String keys would treat them as one place.
- A shadow note written by a build before this one names a decomposed place: its tidy still finds the staged files (APFS lookups match either spelling); reached only by a crash mid-step in a dev build; nothing lands from a note, so nothing is re-spelled.

## Parked

None.

## For the director

- Q-N1 stands as the brief wrote it (a typed name lands decomposed through a caller that builds its URL from a String); not built.
- Lines left on `standardizedFileURL` in `UndoRecovery` (288 to 316, 748) are String comparisons and dictionary keys (canonical equivalence), which the brief says to keep; the global replace only changed their `appendingPathComponent`.

## Self-check

1. One invariant; files changed: `UndoCheck.swift`, `UndoRecovery.swift`, `JournaledWrite.swift`, `JournaledStep.swift` (the brief's four) plus two functions in 0a's `UndoPlacePath.swift`, the new test class, documentation 09 and 12, these notes and the must-fail JSON.
2. Tests-first commit 1ebbf5f52 compiles and was seen red (lines above).
3. Own classes only, once green at the head; no gate, no whole suite, no UI class.
4. Must-fail rows in the JSON, every `find` unique; none run by me.
5. House style: added Swift lines have no `DispatchQueue`, `.map {`, `.filter {`, `.reduce(`, `$0`; MARK sections in the test class and `UndoSwapTarget` (new "Computed properties").
6. Switch off, nothing offered; no interim state; no link code; no teacher-visible change.
7. No contract row new or changed.
8. "Set aside" filled.
9. Added lines in `Models/Undo` naming `standardizedFileURL`: one comment, and three comparison/key lines whose only change was `appendingPathComponent` → `url(root:relative:)`; none on a place Undo writes. No `createDirectory`, `createFile`, `moveItem`, `copyItem`, `Data…write(to`, `appendingPathComponent` added.
10. Every test ran with both spellings and compared bytes (`readdir` hex, the note's target UTF-8), never Strings.
