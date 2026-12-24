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

2026-12-24, through `xlock.sh`, each red first: `ClassPlanningTests.testMakingRoomSaysANewPageIsHiddenUntilYouPublishIt` (6 failures), `MakeRoomForClassesTests.testTheReplySaysEachThingAboutTheNewPagesOnce` (4). Then green, 135 tests in ten classes: those two, `MakeRoomTableTests`, `ClubWordsTests`, `ClubNounTests`, `AssistContractTests`, `AssistScenarioTests`, `SaveThatStoppedTests`, `DuplicateAsNextClassTests`, `ContractTextShapeTests`. Help's check has 0 failures and its 210 tests pass. After the review, 138 tests in eleven classes, `AssistToolDescriptionContractTests` with them; red first. The must-fail rows were not run.

## Windows: written, not built

A clerk builds the app and runs, in `Plantoir.Tests`: `InsertClassesTests`, `UndoMakeRoomStepTests`, `ContractTests`, `ClubNounTests`, `DuplicateClassTests`, `DuplicationWordingTests`, `MakeRoomTableTests`. Must-fail rows: `vm-tools/guest/221-g-mustfail.json`, 1 to 6, 13 and 14 Mac, 7 to 12 Windows.

## After the review

- When every new page's place was taken after the plan was shown, the answer no longer speaks of new pages, nor (on the Mac) of "room for 0 classes". Pinned by `testMakingRoomNamesThePagesItCouldNotFinish` and `ARenameOntoATakenNameIsCarriedPastNamedAndTheRestMade`.
- The descriptions of `make_room_for_classes` and `add_classes` say "hidden" (ruling 131): `assist-cases.json`, `AssistToolSurface.swift`, `PlantoirTools.cs`. `AssistToolDescriptionContractTests` pins the Mac's. A clerk also runs `AssistSurfaceContractTests`.
- Must-fail rows 15 (Mac) and 16 (Windows).

## Set aside

- When no new page was made, the Mac's assistant window still shows its short line, "Made room for 1 class at …": it counts the pages asked for.
- `add_next_class`'s description still says "unpublished": the model inside Plantoir may be shown it, so its routing is measured first.
- Duplicate Class carries this answer after its own "It is hidden…": for the owner.
