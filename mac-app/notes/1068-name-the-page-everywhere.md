# A full disk, and a page of the teacher's own, said everywhere (#1068, rulings 222.1 and 222.15; packet 222-K)

**When Roll Over, Copy a Page, curriculum mentions or How I Teach is stopped by a full disk or by a teacher's own page, the sentence says which and what to do.**

The contract and the Mac are done. Windows is owed: the table below.

## Premise check (tree 4789b377c)

The packet holds. What moved: `shared-rules.json` 23070 is 23103, 32885 is 32913, 57642 is 57779; Mac `AssistToolRunner` 6187, 7513, 7781 were 6317, 7634, 7902; Windows `AssistWorkspace` 3573, 4873 are 3618, 4909, and `UndoActionStep` 1057, 1137, 1235 are 1120, 1200, 1308. 222-H's message for a failed backup in Roll Over is there and is not touched. The five callers of 223-A and `backUpOnceForThisConversation` are not touched.

One thing the packet did not say: on a Mac, curriculum mentions, How I Teach and Copy a Page make their step once, without `makeTryingAgain()`, so a disk that filled at the Undo list was lost there. `JournaledStep.sayingWhenTheListHadNoRoom` keeps it.

## The contract (first commit, `shared-rules.json`)

- `copyingAPageBetweenCourses.whenTheDiskIsFull`: the sentence for each platform, five cases of lines, and `rowsBeforeItScrolls`. It stands beside `wording`, not in it, because each platform has its own sentence.
- `subjectMenus.rollOverSheet.whenItCannotFinish.aFullDisk`: the paragraph is `undo.savesOfSeveralPages.aFullDisk.sentences`; three cases.
- `undo.savesOfSeveralPages.anAssistantsOtherChanges`: the three openings and six cases. Every sentence was there already.
- `aFileWithNoPermission`'s note: only for a file that is not a page of the teacher's.

## The Mac

- **Roll Over from the menu.** `RollOverLastStep.Stop.record` is nil for a full disk (`Stop.aFullDisk`), so nothing can say "Another program may be using it" of it. `whatStopped` asks for a full disk first. The alert is 221-B's, with Done and Try Again.
- **From an assistant.** `SaveThatStopped.whatToDoAndAskAgain` answers for a full disk and for a locked or read-only page, and nil for the rest, which keeps its words. Roll Over opens with `rolloverDidNotHappen`; the other two with "Nothing was changed." and "Nothing was saved."
- **Copy a Page.** `CopySkip.Reason.thePageCouldNotBeWrittenTheDiskIsFull`. The sheet goes back to where Copy was pressed, its ticks kept, with the line in red above Cancel and Copy. Copy tries again and makes no second backup.
- **The sheet stays on the screen** (the review's M1; `CopyPageStoppedView`). With several pages, every line but the last is a row of a table with the column "Page", as `PicturesMissingSheet` has it, at most four rows before it scrolls. The last line, which says the disk is full, stands under the table, always in sight. The checklist's area is at most 200 points while they show, 380 otherwise. A page the checklist already says is left out is not said again. No new words.
- `SaveThatStopped`'s sentences are unchanged.

## Apple's guidelines, read live 2026-12-24

- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why." The title says what happened; the paragraph says why.
- Alerts, Content: "If you need to add an informative message, keep it as short as possible, using complete sentences, sentence-style capitalization, and appropriate punctuation." One paragraph.
- Alerts, Content: "In rare cases where you need to provide guidance on choosing a button, use a term like choose to account for people’s current device and interaction method, and refer to a button using its exact title without quotes." "then choose Try Again" in Roll Over. Copy a Page has no such button, so it says "then try again".
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack." Done, then Try Again.

- Lists and tables, Best practices: "Prefer displaying text in a list or table. A table can include any type of content, but the row-based format is especially well suited to making text easy to scan and read." One row per page.
- Lists and tables, Content: "If you don’t include a column heading in a single-column table view, use a label or a header to help people understand the context." The heading is "Page", which the plan tables already have.
- Lists and tables, Content: "Sometimes, an ellipsis in the middle of text can make an item easier to distinguish because it preserves both the beginning and the end of the content." A long row is cut in the middle, and its help tag has it whole.
- Scroll views, Best practices: "Avoid putting a scroll view inside another scroll view with the same orientation." So the table stands under the checklist's area, not in it.
- Sheets, Anatomy: "In macOS, tvOS, visionOS, and watchOS, a sheet is always modal." and "The Cancel (or Close) button dismisses a sheet without saving any changes." Cancel and Copy off the screen would leave nothing to press, hence the cap. The page gives no greatest height; 620 points is #365's.

## What Windows owes

Lines as of the tree merged at 9a0e486f1. All paths are under `windows-app/`; `Core` is `Plantoir.Core`.

| # | File and line | What |
|---|---|---|
| 1 | `Core/Assist/RollOverLastStep.cs` 213, `WhatStopped` | Ask first: `error is UndoStepRefusedException refused && (refused.TheListHadNoRoom \|\| refused.Refusal.DiskIsFull)`. The answer is a stop with no record. `Stop.At` must be able to say so; do not add a value to `Record`, which `RecordSpelled` and the contract's `sentences` count. |
| 2 | the same, 172 (`ToJson`) and 182 (`StopFromJson`) | Carry it through `_meta` as data. `StopFromJson` answers null without a record today, so the sheet would never show. |
| 3 | the same, `Sentence`, the likely cause and `Paragraphs` (from 138) | For a full disk: `undo.savesOfSeveralPages.aFullDisk.sentences.windows` as the one paragraph. `Plantoir/Views/SectionVerbDialog.cs` 1582 draws `Paragraphs` already. |
| 4 | `Core/Assist/AssistWorkspace.cs` 4124 and 4307 | **Trap.** These two ask `WhatStopped` about the BACKUP saved first, and a stop there hides ruling 223.1's message. A full disk at the backup must stay 223.1's: 222-H's rule. Row 1's test answers only for a step, which keeps it so; a test should hold it. |
| 5 | the same, 3608, `RefusalForARolloverThatStopped` | After the moved-record branch and BEFORE `TheRecordCouldNotBeUpdated`: for a full disk, or a page of the teacher's that is read-only, `RolloverStillMovedWording.DidNotHappen(courseCode, section, sentence)`, for the model and the teacher, with `RollOverStoppedAt` still set. It serves three callers: `AssistWorkspace.cs` 4246, and `Core/Assist/AssistWorkspace.LinksChecklist.cs` 580 and 601, the dates already right. A test should cover one of those two. |
| 6 | the same, 4907 (curriculum mentions) | "Nothing was changed. " and the sentence. |
| 7 | `Core/Assist/AssistWorkspace.HowITeach.cs` 316 and 342 | "Nothing was saved. " and the sentence. |
| 8 | `Core/Assist/SaveThatStopped.cs` 173, `For` | Holds the facts for 5, 6 and 7 (`DiskIsFull`, `PageIsReadOnly`, `PageIsTheFrontPage`) and the sentences that end "ask again". Use it; do not change a sentence. A step left part way answers null. |
| 9 | `Core/Undo/UndoActionStep.cs` 1317 | `NoPermissionToChangeAFile` stays, for any file that is not a page. Its other readers (`UnitWordRenamer.cs` 331, `AssistWorkspace.Menu.cs` 207) stay. |
| 10 | `Core/Models/CoursePageCopy.cs` 757 to 770 | The `catch` takes every `IOException` as one thing. Catch the full disk (row 1's test) and skip each page as `thePageCouldNotBeWrittenTheDiskIsFull`, unless something is at its place now; list no picture. A `somethingThereWhenPlanned` found before the step is never a full disk. |
| 11 | the same, 154, `SkipsInTheOrderSaid` | The pages a full disk stopped come last, and only the last says the rest. |
| 12 | `Core/Models/CopyPageWording.cs` | The sentence, outside `Templates`: `CopyAPageFrontmatterTests.EveryWordingKeyIsTheContracts` counts `Templates` against `wording`. |
| 13 | `Plantoir/Views/CopyAPageDialog.cs` 441 to 456 | Stopped by a full disk, the dialog goes back to where Copy was pressed, ticks kept, with the lines above its buttons, and Copy tries again with no second backup. Today it shows the result, with Copy Another and Done. **The cap:** the dialog must not grow. Every line but the last is a row of a list with the heading "Page", at most `rowsBeforeItScrolls` (4) rows before it scrolls; the last line stands under it, always in sight with the buttons. `ChecklistMaxHeight` (380, line 48) is lowered while they show, as the Mac's 380 becomes 200. A page the checklist says is left out is not said again. A test measures it at 11 pages, at 11 with 70 left out, and at 81. |

Tests that hold the old words: `UndoActionStepsOnWindowsTests` 1463 (curriculum mentions on a read-only page). `RollOverLastStepTests` and `ContractTests` should replay the new cases.

Classes for the clerk: `RollOverLastStepTests`, `RollOverFromTheMenuTests`, `UndoActionStepsOnWindowsTests`, `CurriculumMentionsTests`, `UndoHowITeachStepTests`, `UndoCopyAPageStepTests`, `CopyAPageTests`, `CopyAPageFrontmatterTests`, `SaveThatStoppedTests`, `UndoRolloverLegacyRecordTests`, `ContractTests`.

Must fail: "the list of changes could not be written" back; a full disk told to wait; "choose Try Again" in Copy a Page or from an assistant; a read-only record named as a page; the general sentence for a page; a full disk at the backup given Roll Over's full-disk sheet.

## Tests on the Mac

`StoppedByAFullDiskOrAPageTests` (new). The disk that fills is a real 16 MB one, filled as the Undo list writes its line. `RollOverLastStepTests` changed in three places: a full disk is now a stop, and an assistant names the locked class page.

`CopyPageChecklistSizeTests.testTheSheetStaysOnTheScreenWhenAFullDiskStoppedTheCopy` measures the real `CopyPageSheet`; the limit is 620 points:

| Pages stopped | Left out on the checklist | Before | Now |
|---|---|---|---|
| 1 | 70 | 2,844 | 424 |
| 11 | 0 | 764 | 558 |
| 11 | 70 | 3,004 | 558 |
| 81 | 0 | 1,884 | 558 |

The table has been measured, not looked at.

No test holds that the sheet goes back to where Copy was pressed: `CopyPageSheet.copy()` does it in one `if`, on what `whatAFullDiskStopped` answers, which is tested.

Must-fail rows, 16: `vm-tools/guest/222-k-mustfail.json`. Rows 1 to 14 were seen red: 9, 10 and 12 to 14 on this version, the others before the review. Rows 15 and 16 are the code as it was before the fix of W-M1: at 8ceba7286 `testACopyStoppedByAFullDiskSaysSoAndCanBeTriedAgain` and `testAFolderThatCouldNotBeMadeSaysTheDiskIsFull` were seen red. `testANewFolderOnADiskThatIsReallyFullSaysSo` was red there for a fault of its own (the working folder had no identity file), since mended, so it has not been seen red for the right reason. The fix has not been built or run yet.

| Row | Broken so that |
|---|---|
| 1 | Roll Over from the menu says the system's sentence for a full disk, with OK |
| 2 | a full disk is told to wait for another program |
| 3 | the system's sentence is back in an assistant's Roll Over |
| 4 | the system's sentence is back in curriculum mentions and How I Teach |
| 5 | an assistant is told to choose Try Again |
| 6 | a disk that filled at the Undo list is not said |
| 7 | Copy a Page says "could not be copied." and nothing more |
| 8 | every refusal of a copy is called a full disk |
| 9 | Copy a Page is told to choose Try Again |
| 10 | the disk is said once for every page |
| 11 | a locked record of Plantoir's own is named as a page |
| 12 | a page left out on the checklist is said again |
| 13 | the table of pages has no greatest height |
| 14 | the checklist keeps its full height above the table |
| 15 | a full disk met while a whole new folder is staged is not said (W-M1) |
| 16 | a full disk met making the folder something moves to is said as a file in use |

## Set aside (not built)

- The disk fills while an older website record is being brought in, before Roll Over's step: the sheet still says another program may be using the old website's record. The backup saved first would nearly always fail before it.
