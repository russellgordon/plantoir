**The invariant.** Wherever Make Room speaks of a new page, it says the page is hidden until you publish it, once.

# Make Room: hidden until you publish it (#1151; rulings 221.8 and 217.8)

Started 2026-12-24, 13:52; hard stop 15:02. Branch `issue/1151-hidden-until-you-publish-it`, from `int/74-fifteenth-window` 2699c9caf.

HIG, Writing: "Create a list of common terms, and reference that list to keep your language consistent." The table already said it (217.8); the plan and the answer now do.

## What changed

- **Contract.** `assist-wording.json`: `makeRoomPlanNewPage`, `makeRoomPlanNewPages`, `madeRoomNewPageIsHidden`, `madeRoomNewPagesAreHidden`. None says class, so none has a club's twin. The answer ends with `lookTheSectionOverBeforePublishing`, as Windows' already did; the Mac's "— look the section over before you deploy it." is gone.
- **Mac.** `ClassInsertionPlanner.swift`: the words, the plan's line, the answer. `AssistToolRunner.swift` no longer adds "The new page is hidden, so nothing changed on the site yet." or a second "Look the section over…" after it; where the copy made before is, and that the course was backed up, stay.
- **Windows.** `AssistWording.cs`, `InsertPlan.cs`, `AssistWorkspace.cs`.
- The plan's own last line on the Mac ("The new pages start hidden, so nothing changes on the site until you publish them.") stays, as ruled.
- No Help page quoted the old words.

## Run

2026-12-24, through `xlock.sh`, each red first: `ClassPlanningTests.testMakingRoomSaysANewPageIsHiddenUntilYouPublishIt` (6 failures), `MakeRoomForClassesTests.testTheReplySaysEachThingAboutTheNewPagesOnce` (4). Then green, 135 tests in ten classes: those two, `MakeRoomTableTests`, `ClubWordsTests`, `ClubNounTests`, `AssistContractTests`, `AssistScenarioTests`, `SaveThatStoppedTests`, `DuplicateAsNextClassTests`, `ContractTextShapeTests`. Help's check has 0 failures and its 210 tests pass. The must-fail rows were not run.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `InsertClassesTests`, `UndoMakeRoomStepTests`, `ContractTests`, `ClubNounTests`, `DuplicationWordingTests`, `MakeRoomTableTests`. Must-fail rows: `vm-tools/guest/221-g-mustfail.json`, 1 to 6, 13 and 14 Mac, 7 to 12 Windows.

## Set aside

- Make Room that moves classes but adds no page: the answer still speaks of new pages (already on the work file's list).
- The two Make Room tools' descriptions, which only an assistant reads, still say the new pages "arrive unpublished".
