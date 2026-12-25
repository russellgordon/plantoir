# 1151: a new or hidden page is said to be hidden, once (packet 222-I with 224-H)

Rulings 222.5, 222.16 and ruling 224's "only to tell you" line. Both platforms; the contract commit is right for both. Windows is WRITTEN, NOT BUILT.

**Invariant: about a new or hidden page every sentence says hidden, in the ruled words, and an answer says it once.**

## Premise check (tree b024d5292)

Already done, not touched: Help's two sentences (222-M: `add-next-class.md`, `make-room.md`); the plans' "hiding Unit 4" and "would be hidden" (223-B); "1 page is now hidden." (`pageIsNowHidden`); the start-of-year sentence that named the backup's file (`StartOfYearWording.writeFailed`) is gone.

Left to do, and done here:

| Entry | Mac | Windows | Contract (`assist-wording.json`) |
|---|---|---|---|
| 222.5, the note inside a new class page | `ClassPages.swift`, both shapes | `AssistWorkspace.ClassSkeletonLiteral` | `newClassPageNote` |
| 222.5, before classes are added | `PlaceholderClassPlan.describe` | `NewClassesPlan.Describe` | `addClassesPlanNewPageIsHidden`, `…NewPagesAreHidden` |
| 222.5, after they are added | `PlaceholderClassPlanner.apply` | `ApplyAddClasses` ("in the site" is now "on the site") | `addedClassesNewPageIsHidden`, `…NewPagesAreHidden` |
| 222.5, pages only hidden classes use | `AssistWording.linkedOnlyFromHiddenClassesWhatToDo` | the same name | the key and its club form, changed |
| 222.16, a copy that made room | `ClassInsertionPlanner.apply(forACopy:)` | `RoomPlanned.Reply(forACopy:)` | no word changes |
| 224-H, "Worked out what hiding … would do." | `AssistToolRunner`, a unit and pages | `PlanWholeUnit`'s summary (nothing reads it) | none: said in code on both |

The ruling gives the two add-class sentences for several pages; for one page they are the same sentences in the singular, as the packet asks ("one and several"). Before, the plan said "They" of one page.

The five notes in `undo-action-steps.json` were recorded by `UndoActionStepsTests` and `undo-traces.json` was made from them by `scripts/make_undo_traces.py`, so every SHA-256 there is of the new text. Notes in pages already made are left alone.

## Tests

Mac: `ClassPlanningTests.testAddingClassesSaysANewPageIsHidden`, `MakeRoomForClassesTests.testACopyThatMadeRoomSaysItIsHiddenOnce`, `AssistToolRunnerTests.testAPlanSaysPublishedAndHidden` (three short lines added).
Windows: `NewClassesTests.AddingClassesSaysANewPageIsHidden`, `DuplicateClassTests.ACopyThatMadeRoomSaysItIsHiddenOnce`, `ToolAnswerTests.PlanUnpublishingAWholeUnitDescribesAccurately` (one line added).

## Runs (this Mac)

- Red, new tests on the old code: the three tests above failed at every new assertion, and `AssistContractTests` at the new and changed keys.
- `UndoActionStepsTests` recorded the steps from the new code: five lines changed, only the note's words. `make_undo_traces.py --check`: current; its 41 tests pass.
- Green, 13 classes: 341 tests, 2 failures, both an old word looked for in the plan (`ClassPlanningTests`, `NextClassTests`). Those two lines now look for the new sentence. Run again with the contract and undo classes: 5 classes, 79 tests, 0 failures.

## Must-fail rows

Mac: `vm-tools/guest/222-i-mustfail.json`, 10 rows. Windows: `vm-tools/guest/222-i-win-mustfail.json`, 10 rows, run by `222-i-win-proof.json`.

| Broken | Mac row | Windows row |
|---|---|---|
| "unpublished" back in the note, the plan, the answer | 1, 2, 3 | 1, 2, 3 |
| "They" said of one page | 4 | 4, 5 |
| "draft" back in what to do | 5 | 6 |
| a club told "class" | 6 | 7 |
| "hidden" twice when a copy makes room | 7 | 8 |
| Make Room's own answer without its sentence | 8 | 9 |
| "unpublishing" back in the short line | 9 (a unit), 10 (pages) | 10 |

## For the owner (no ruling gives the words; nothing changed)

1. When an assistant adds the next class on a Mac, the answer it reads out also says "The preview was not rebuilt, because an unpublished page does not appear on the site." Proposed: "a hidden page" for "an unpublished page". (`AssistToolRunner.addNextClass`; Windows does not say it.)
2. That same answer repeats the plan, so it says hidden before and after the class is added; and Make Room's plan from a Mac assistant says "New, and hidden until you publish it:" and, at its end, "The new pages start hidden, so nothing changes on the site until you publish them." Proposed: say it once in each, as 222.16 does for a copy.
3. "Unit 4 was unpublished." is follow-up 9 of ruling 224, still open. "undo that" then names the same change "unpublished Unit 4".

## Set aside

- On a PC, when every page to be added appeared after the plan was shown, the answer still says "Created 2 class pages … They are hidden" of pages it did not make. A Mac says nothing was created.
