# #1068: a save that stops part way (Mac, 2026-12-24)

Started 06:00, hard stop 08:30. Branch `issue/1068-a-save-stops-part-way` from `origin/int/69-tenth-window` (6466fb53b). Rests on `vm-tools/briefs/2026-12-07-kept-copies-findings.md` and rulings 122, 126, 127, 129, 132 (page four, accepted whole).

## Premise check on this tree

The door is the same for all: new contents are written beside the files first, then swapped in one by one.

- **Full disk, refused permission, locked file, file held open:** refused before or at a swap; every page already swapped is put back at once. The folder holds everything as before; nothing of Plantoir's is left. Told "Nothing was changed: …", true.
- **Quit in the middle:** the step is on the Undo list as begun; recovery finishes it or puts it back at the next change, at launch, or when the folder opens.
- **A write by another program in the instant of the swap, or a put-back that fails:** the only case that leaves something. `UndoSwap.swapAFile` answers `notPutBack`, `JournaledWrite.perform` answers `leftPartWay`, a hidden `.<name>.plantoir-undo-<n>-apply-orig` stays, and the step stays in flight. #1071's batches did not change this.

| # | Place | Still there? | Left on the disk when it stops for good | Told today |
|---|---|---|---|---|
| 1 | Class Dates sheet | yes, `SectionTimetable.swift`, `SectionScheduleSheet.swift` | the new dates; the other program's dates in a hidden file | alert naming the hidden file, Show in Finder |
| 2 | Class dates by an assistant | yes, same store, `AssistToolRunner` | same | "Only part of the class dates was changed…", hidden file named |
| 3 | Show on Front Page | yes, `TodaysClassOnTheFrontPage.show` | the new front page; the other version in a hidden file | alert naming the hidden file |
| 4 | Publish Pages, Hide Pages | yes, `AssistToolRunner.saidWhenTheStepStopped` | some pages new, some old; hidden originals | "Only part of…", hidden file named |
| 5 | Links checklist | yes, `LinksChecklistPublisher` 585 | as 4 | as 4 |
| 6 | Duplicate, Make Room, Re-date, Add Class | yes, `AssistToolRunner` (eight calls) | as 4 | as 4 |
| 7 | How I Teach, by an assistant | yes, `AssistToolRunner.writeHowITeach` | the new page; the other version in a hidden file | "Only part of the How I Teach page…", hidden file named |
| 8 | Get Ready for the Start of the Year | yes, `StartOfYearPreparation` 227 | as 4 | some in draft, some not; Restore Course offered |
| 9 | Rename Folder | yes, `SpecialFolderRenamer`, `CourseSettingsView` | places still called the old name | renamed only in part; Put It Back |
| 10 | Plantoir's own notes (classes kept at Deploy; Not Now) | no `leftPartWay` handling on the Mac | a hidden copy at worst | nothing, as ruled |

## What is built here, and why these

Places 4, 5, 6 and 8 share ONE feature (drawings 25, 25b, 25c, 26, 26b): silent tries for a few seconds, the "was not published" sheet with Try Again, the sheet with Not Now / Put Everything Back / Finish, a banner that stays and a put-back that keeps trying. It is a piece of its own, and any part of it alone would be half a place. By the findings a put-back failure there is close to impossible on a Mac. The front page is the place a Mac teacher can really meet: they may be typing in Obsidian on that very page. So: place 3, then place 7, which has the same shape.

## Built

**The shared rule** (`undo.rule.aRaceOnOneFile`): `Models/Undo/UndoRaceOnOneFile.swift`, reached by `JournaledStep.make(settlingARace: true)` or `makeOffTheMainActor(settlingARace: true)`. A caller opts in, because it must say what happened; every other caller's `leftPartWay` is as it was. When the file holds exactly the new content: kept originals equal to the page, or to what Plantoir read, are removed; any other is renamed to `<name> (kept by Undo).md` with the kept-page trail line first; then the step is closed `applied`. One step on Edit > Undo. When the file holds something else (a further save by the other program) it stays `leftPartWay` and recovery settles it.

- **3, Show on Front Page.** One alert, words from `class-planning.json`. Show in Finder only when a page was kept. The facts are lines of `Label: value`, as #1008's alert has them. A stop before the swap leaves the folder as it was.
- **7, How I Teach.** The write succeeds and answers `howITeachAnotherChange`, plus `howITeachOtherVersionKept` when the versions differ. If the page holds neither version afterwards the answer is `howITeachChangedSincePlanned`, which is true.
- **The kept How I Teach page is private too.** A visible page beside it would have gone on the class website, because the build kept off only the exact name. `howITeachPage.keptByUndo`; `scripts/how_i_teach.py`, `build_site.py`, `test_how_i_teach.py`.

## Left, with what each needs

- **1 and 2, class dates (one piece).** Drawing f1: "These class dates were changed in two places at once", Use the Others / Use Mine (default). Place 2 tells the teacher to open Class Dates to use the others, so the other dates must be kept by Plantoir until that sheet opens and asks; the same record serves a quit while place 1's question is up. `UndoRaceOnOneFile` needs a second way that hands the other version's bytes back instead of naming a page. `FactsQuestionSheet` runs its leading button when closed without an answer: here that must be Use Mine.
- **4, 5, 6, 8 (one piece).** Drawings 25, 25b, 25c, 26, 26b, as above.
- **9, Rename Folder.** Page four row 9: title and two rows; Put It Back stays.
- **10.** Says nothing, as ruled; the hidden copy of Plantoir's own note is not yet removed.

## What Windows must build

- **Shared rule:** the same settling where `UndoActionStep` throws `UndoStepLeftPartWayException`, for the two acts in `undo.rule.aRaceOnOneFileActs`. The kept page loses its Hidden attribute when it is given its visible name.
- **3:** `TodaysClassOnTheFrontPage.cs` (the `LeftPartWay` catch, `KeptAlert`, `HiddenItems` goes) says `wording.anotherChange…` as `whenAnotherChangeArrives` puts it together; Open Folder only when a page was kept.
- **7:** `AssistWorkspace.HowITeach.cs` (the `UndoStepLeftPartWayException` catch) answers with the two new sentences.
- The Python is shared: nothing to copy.

Red on Windows until then, by reading, none run: `TodaysClassContractTests` (`TheSentencesAreTheContracts`, `TheKeptAlertNamesTheFileThenSaysHowToSeeHiddenItems`, `TheKeptAlertIsTitledWithTheClassNowShownWithOkTheDefaultAndTheClose`, `NoKeptAlertSentenceSaysATechnicalWord`); `ContractTests`' list of `assist-wording.json` keys and `HowITeachTests`' sentences (two new keys). `UndoTodaysClassStepTests` stays green now and changes with the build (`APartWayStopIsShownWithWhatItHeldKeptNeverCouldNotSave`, `ThePartWayTrailLineNamesTheHiddenFileWhatThePageHeldIsKeptIn`).

## After the review (int/71, 2026-12-24; written, not run)

- LOW 1: a kept page that is gone is named without `.md`, as the contract says (`FolderActions.whatIsStillThere`); other files keep their whole name. `testShowInFinderNamesAKeptPageThatIsGoneWithoutItsExtension`, row 7.
- LOW 2: the guard "only when the page holds exactly the new content" has its tests, as on Windows: `testAPageSavedAgainSinceIsAnsweredByWhatItShows`, `testAPageSavedAgainThatNamesTheClassIsShown`, `testAWriteOverAPageSavedAgainSaysItChangedSince`, row 6.
- `TodaysClassOnTheFrontPageUITests` (real window) still expected the alert before #1068: it now expects the accepted words and the visible kept page.

## Set aside (not built)

- A quit in the instant between the race and its settling: recovery closes the step as made, and the other version stays hidden.
- The folder refuses the rename to the visible name: the other version stays hidden and the alert does not mention it.
- A disk without hard links keeps a copy, so a race there is not seen (as before).

## Run

`TodaysClassOnTheFrontPageTests`, `UndoActionStepsTests`, `HowITeachTests`, `UndoStoppedStepTests`, `UndoLaunchRecoveryTests`, `AssistContractTests`, `ClassPlanningContractTests`, `ContractTextShapeTests` green on the final tree; `JournaledStepTests`, `PublishStoppedPartWayTests`, `UndoKeptCopiesTests`, `UndoWriterScanTests` green one contract key order earlier; `scripts/test_how_i_teach.py` green. Not run: the whole suite, `verify-deploy.sh`, the five must-fail rows (`vm-tools/guest/mac-1068-mustfail.json`). The tests were written with the code, not seen red first.
