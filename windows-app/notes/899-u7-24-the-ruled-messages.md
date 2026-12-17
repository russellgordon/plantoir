# #899 u7-24 (Mac): the messages Russell ruled in Rounds 23 and 27

Writer started 22:05 on 2026-12-16; hard stop 23:35. Base e1f2e4f73 (`day16/mac-line`). Branch `issue/899-u7-24-the-ruled-messages`.

## First commit (tests only): review m0b MEDIUM 1 and LOW 1, the three link refusals

- `UndoRenameFolderStepTests`: `plantAFolderV193LeftHalfRenamed()` writes v1.9.3's real record (`from`, `to`, `scope`; no `moved`). One part-way finish test is kept (`testAFinishStoppedPartWaySaysTheFolderIsAtItsNewName`), now pinning what that teacher reads: `renameFolderMayBeRenamedInPart` naming "Ideas", and its trail line with "Ideas" as could-not-tell-whose. The per-section finish, the start-after-a-killed-run test and their plant are gone.
- LOW 1: the row for `testAFolderV193LeftHalfRenamedIsFinishedFromItsRecord` (break: no `renameIsWhole`) is row 10 of `899-u7-24-mustfail.json`.
- `UndoSweepFindingsTests`: the linked folder, unreadable link and removed link tests assert only that the step is refused and every file is as it was.

## The sentences (contract `undo.wording.refusedForAnotherChange`)

- The four Round 27 keys and the note are Win-36's (f6b5baae0), copied byte for byte; `replaceReferenceCourse` (Round 23 number 3) is new, put after `removeCourse`, away from Win-36's lines, so the two branches merge cleanly.
- Told by type (`RefusedForAnotherChange.isAnotherChangeUnderWay`, `listIsBusy`), never by text:
  - Rename folder (`CourseSettingsView.renameFolder`, through `refusedForAnotherChange(_:renaming:)` at the plan, the settings plan and the make).
  - Course Settings' Save (`save()`, beside Save).
  - Re-date Classes (not Roll Over, which keeps its words) and Make Room for Classes (`AssistToolRunner`): the model reads "classes", the teacher the course's own word.
  - Replace Reference Course (`ReferenceReplacer.Problem.anotherChangeIsUnderWay`, naming the reference course; its trail line still says "the Undo list was held").
- Copy a Page, several refused (Round 23 number 1): `CopyPageResultView.skipLines` lists each page's first paragraph, then "Wait a moment…" once at the end of the skipped lines.
- Unit word's "Rename…" (Round 23 number 4, not done by u7-19): greyed while the course or a folder in it is being renamed (the rename's own line) or the course is being restored ("Available once the course restore has finished"), with the line under it (`CourseSettingsView.whyTheUnitWordRenameWaits`). HIG Buttons page read live (JSON) on 2026-12-16: it has no line on a disabled button's reason; this follows the ruling and the Save button's existing pattern, a visible secondary line beneath the greyed control.
- Held, not here: what Edit > Undo itself says (Round 21 numbers 1 to 3), the piece after M2.

## What Windows must do

Win-36 says the four Round 27 sentences already. Windows owes `replaceReferenceCourse` once it has a Replace (#826); the member stays held in `NamedGapLedger.cs` (`Reason899U7_22`). After the merge, Win-36's `RefusedForAnotherChangeTests.TheContractsKeysAreTheSentencesSaidHere` compares the whole key set, so it must also list `replaceReferenceCourse` (and `addClass`, on `day16/mac-line` from u7-19b, not yet on dev) or skip them.

## For the director

- Wording: a teacher whose folder v1.9.3 left half renamed, if the finish stops part way, now reads "“Concepts” may have been renamed only in part … Plantoir could not tell whether this rename left these called “Ideas”: …", because v1.9.3's record does not say what it moved. Review m0b said this is a wording question for the director.
- Review m0b LOW 2 ("Could not save: The file couldn’t be saved." for a list that cannot be written) is not changed here: no ruled words.

## Set aside

- Two windows refusing each other at the same moment: each says its own sentence (as u7-22). Support log: the could-not-record line "the list was busy".
