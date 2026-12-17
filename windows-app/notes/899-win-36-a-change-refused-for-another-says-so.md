# #899 Win-36 (Windows): a change refused because another change is still being made says so

Started 21:03, hard stop 22:53 (110 minutes). Base fb101e696 (Win-35's head). Branch `issue/899-win-36-a-change-refused-for-another-says-so`.

## Part 1: the Win-38b and Win-35 review findings

- **Win-38b MEDIUM 1.** `OneDriveFile.Roots(environmentVariable, syncedFolders)` adds every `MountPoint` under `HKCU\Software\SyncEngines\Providers\OneDrive\<subkey>` to the three variables (`SyncedFoldersFromTheRegistry`, read behind the seam; a missing key or value is no folder; a read that fails leaves the variables). Measured on the PC on 2026-12-16 with a personal account: each subkey has string values MountPoint, LibraryType ("personal"), UrlNamespace, CID and others. **A school (SharePoint or Teams) library's subkey could not be measured**: no school account on any machine here; the review and Microsoft's sync engine say each synced library has its own subkey with a MountPoint.
- **Win-35 LOW 1.** `UndoObsidianHold.ClosingObsidianAsync`: an act that throws reopens every vault where it was (`VaultsToReopen(request, false)`), then rethrows.

## Part 2: the sentences (Round 15 rulings 2 and 3, Round 18, Round 23, Round 27 item 2)

- Contract: four keys join `undo.wording.refusedForAnotherChange`, endings as the others: `renameFolder` ("“{folder}” could not be renamed because another change to {CODE} is still being made."), `saveCourseSettings`, `redateClasses`, `makeRoomForClasses` (`{nouns}` the course's own class word, plural, lower case: the start-of-year contract's placeholder). The note names the two new placeholders.
- `RefusedForAnotherChange` (Plantoir.Core/Undo) says every key; `RefusedForAnotherChangeTests.TheContractsKeysAreTheSentencesSaidHere` compares the whole key set.
- Told by type: `UndoStepAnotherChangeException` (an `UndoStepRefusedException`, so every existing catch still holds it), with `ListIsBusy`. The door now answers a held list lock (`LockBusy`, live) as `AnotherChangeIsUnderWay { ListIsBusy = true }`, not as could-not-record (u7-22's notes: "make a held list lock read as another change"); a dead step of the same course is `ListIsBusy = false` and names the course.
- Said on Windows: Add Section, the unit word, Rename Course, Rename Folder, Course Settings' Save (`SaveFailureLine(error, code)`), the timetable sheet, New Course, Copy a Page (each page as a list, then the wait once, Round 23 number 1; pictures keep "could not be copied"), Re-date Classes and Make Room for Classes (the assistant and menu path: the model gets the class form, the teacher the course's own class word), the one-section restore (with Round 18's trail line) and the whole-course restore (ruling 3's trail line in place of the old "it could not finish" line).
- **Old path, kept.** Every refusal still changes nothing, takes the same catch, leaves the same record and trail lines as before; only the sentence and the restores' trail lines changed. Roll Over refused for another change keeps "Nothing was changed: …" (no ruled sentence). The preview report's landing (`PreviewReportStep`) shows nothing for this case: kept.
- **Not said yet (no Undo step on Windows for these actions today):** Remove Course, Remove Section, Deploy Later set and cancelled. The ledger's hold on `refusedForAnotherChange` stays and names them.
- Left out (not among the sentences): Install Example Course's landing says the old clause if refused; the assistant's timetable tool says "not saved" as before.

## The three suite failures at 7e96592a1 (director's request)

- `DialogTitleScanTests.EveryDialogIsCounted`: Win-38's OneDrive question is a new dialog (no title, its message the content): census 16 to 17.
- `MenuSectionRestoreClickTests.TheCourseIsBusyWhileTheSectionRestoreZipsAndTheResultWaitsForTheSlot` and `WholeCourseRestoreInTheBackgroundTests.TheDoorReturnsAtRestoreWaitsThenMarksTheCopyAndUnmarksItHoweverItEnds`: Win-38's folder guards renamed `folder` to `askedIn` in both doors; the order (RestoreWaits, then the mark inside the try, released in the finally) still holds, so only the scans' names changed. Commit 5cd696477.

## Mac

The Mac says the four new keys in a later piece. `mac-app/Tests/QuartzTeachersTests/RefusedForAnotherChangeTests.swift` → `testTheContractsKeysAreTheSwiftSentences` compares every key of `refusedForAnotherChange` and **will fail** until the Mac says `renameFolder`, `saveCourseSettings`, `redateClasses` and `makeRoomForClasses`.

## Proof

Tests first: 026aca76e (part 1, seen RED: 2 of 31), 6d2951f54, f559b52c0, f6b20180f, 7fe794eb5 (part 2; 6d2951f54 seen RED 4 of 37, 7fe794eb5 seen RED 2 of 169). 6d2951f54's three held-list tests were red for a missing list folder (fixed in eff1a4d9e), not for the behaviour; the must-fail rows prove them. App project builds (x64, VM B). Must-fail rows: `windows-app/notes/899-win-36-mustfail.json` (20).

## Parked

- Rename Course refused by a held list now says "ICS3U could not be renamed because another change is still being made." where it said "The course's folder could not be renamed: another change to this folder is under way": as ruled.
- Question: Round 23 number 3 (Replace Reference Course, "ICS3U-2025 could not be replaced because …") has no contract key; it was not added (the prompt named four). Add it as a fifth key?

## Set aside

- Two windows refusing each other at the same instant (the brief's).
- A school library whose MountPoint is a junction or short name (as Win-38's writer set aside).
