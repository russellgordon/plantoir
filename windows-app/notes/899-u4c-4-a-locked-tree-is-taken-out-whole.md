# #899 U4c-4: a locked tree is taken out whole (Mac)

Branch `issue/899-u4c-4-a-locked-tree-is-taken-out-whole`, base row 1's head `origin/issue/899-u4c-1-a-staged-folder-is-taken-in-whole` ed28e447f. Tests-first commit f26085bf0. Merge of `origin/dev` (6b50bb2fd): already up to date, no merge commit (row 1's base is that same commit).

## For PROGRESS

Mac: when the Undo door takes out a folder whose files are locked (every reference course), the locks are lifted inside the folder only after it has been renamed to its `-gone` name, then it is deleted whole; the same where an earlier leftover is deleted and where recovery finishes a cut-short delete. Switch off; nothing a teacher sees changes.

## For documentation 12

What Windows must do (the Windows copy of U4c-4). Windows locks a reference course's files with the read-only attribute (its own `ReferenceLock`); check what blocks a delete there and lift that.

- **Where.** Exactly three places that delete a folder taken out: (1) after a take-out swap has gone in, the folder is renamed from its `-orig` name to its `-gone` name and deleted; (2) before that rename, an earlier `-gone` folder under the same label is deleted; (3) recovery's tidy of leftovers deletes a staged name ending `-gone`. At each, lift the lock from every file (and folder) inside the `-gone` folder, then delete.
- **Never elsewhere.** Never on the folder at its place or under its `-orig` name: a step refused or set back renames the `-orig` folder back, and it must come back with every lock as it was.
- **Kill point.** The lift in (1) comes after the `whileDeletingAFolder` stop, so a cut-short delete leaves locked files under `-gone` and recovery (3) must lift them itself.
- **A lock that will not lift:** the delete stops, the `-gone` folder stays for a later tidy; no new sentence, no retry loop.
- **Redo** of a reference course's `createTree` builds it unlocked; the next reference-course upkeep pass locks it.

Windows tests to write: the five in `mac-app/Tests/QuartzTeachersTests/UndoLockedTreeTests.swift`. No contract key added or changed, so no Windows test turns red and no ledger row is held (`Reason899U4c` not used here).

## Runs

- Tests first (f26085bf0), `UndoLockedTreeTests`: 4 of 5 RED (test 2 is a guard, green until must-fail row 2 breaks it):
  - `UndoLockedTreeTests.swift:159: testUndoTakesOutALockedTreeWhole : XCTAssertFalse failed - Undo left a staged folder of locked files`
  - `UndoLockedTreeTests.swift:206: testRecoveryFinishesTheDeleteOfALockedTree : XCTAssertTrue failed` (and :209 "recovery left a folder of locked files")
  - `UndoLockedTreeTests.swift:228: testAnEarlierLockedLeftoverIsDeletedFirst : XCTAssertFalse failed - a locked leftover or the new folder was left`
  - `UndoLockedTreeTests.swift:244: testRedoMakesTheFolderAgainUnlocked : XCTAssertFalse failed - Redo left a staged name`
- Head: `UndoLockedTreeTests`, `UndoTakeInTreeTests`, `UndoDoorGuardTests`, `ReferenceCourseTests`, `UndoWriterScanTests` (reads `UndoCheck.swift` as source text): 57 of 57 passed, once.

## Must-fail lines

`windows-app/notes/899-u4c-4-mustfail.json`, 3 rows, every `find` exactly once at the head (checked by script). Row 2 sabotages the swap's take-out (lifts the locks on the `-orig` folder right after the rename aside), since a refused step never reaches the `-gone` code.

## Set aside

- A file a teacher locked by hand in Finder inside a live course's folder that Undo takes out: how reached: Finder's Locked box; the same code deletes it, no special case; if never handled differently, nothing goes wrong.
- A synced folder whose file provider clears and re-sets the flag during upload: how reached: a reference course in iCloud Drive; a delete that meets a re-set flag stops and leaves the `-gone` folder for a later tidy.
- A file inside the `-gone` folder that is a hard link to a page elsewhere (a reference course's page): how reached: only by hand with `ln`; lifting its flag also unlocks the other name until `ReferenceCourseUpkeep` locks it again.
- A symbolic link inside the `-gone` folder: `clearLock` sets the flag through the path given, which may follow a link to its target; links get no code (#1055), so nothing was built; reached only by hand.

## Parked

None.

## For U7

- Whether a live Redo of a reference course's `createTree` should lock the course at once rather than waiting for the next `ReferenceCourseUpkeep` pass (`bringUpToDateInBackground`).

## For the director

- `ReferenceLock.clearLock(at:)` was already `nonisolated` (the enum is) and walks the folder; used unchanged. It does not report a flag that would not lift; the following delete fails instead, which is the brief's rule.
- `UndoWriterScanTests`: no count changed (`clearLock` is not a counted writing call); no writer flipped (this piece puts no action through the door).

## Self-check

1. One invariant; files changed: `UndoCheck.swift` (two delete sites in `removeAFolderTakenOut`, one in `tidyLeftovers`), the new test class, documentation 09, these notes and the must-fail JSON. Nothing in row 1's changed code. Yes.
2. Tests-first commit f26085bf0 compiles and was seen red (lines above). Yes.
3. Own classes only; no gate, no whole suite, no UI class. Yes.
4. Must-fail rows in the JSON, every `find` unique; none run by me. Yes.
5. House style grep empty for my lines; MARK sections in the new class. Yes.
6. Switch off, nothing offered, no interim state, no link code, no teacher-visible change. Yes.
7. No contract row new or changed. Yes.
8. Set aside filled. Yes.
9. Every added `clearLock` call acts on a `-gone` folder only (`goneURL` twice, a staged name ending `-gone` once). Yes.
10. `tearDown` clears every flag under the test's root first, on every path, before removing it. Yes.
