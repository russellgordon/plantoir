# Make Room names a class it could not move (ruling 223.11, packet 223-I)

**A class Make Room could not move to its new day is named**, with the sentence Plantoir already used for a class that did not get its new name: "“Unit 2, Day 1” could not be finished, so look it over in Obsidian before it goes on your website." An assistant's form of it is the contract's too. No new words.

## Premise check (tree b024d5292)

It held. `ClassInsertionPlanner.apply` and Windows' `PlanTheRoom` passed over in silence a class that was there and could not be read, when it was only to be given another day. 223-A and 223-E changed neither place.

## What changed

| | Mac | Windows (written, not built) |
|---|---|---|
| Named, and counted on the trail as not re-dated | `ClassInsertionPlanner.apply`, step 3 | `AssistWorkspace.PlanTheRoom` |
| A class deleted since the plan is not named | the page is asked for again once it gives no text | the same |
| Named once when it was neither renamed nor moved | `NotFinished.pages`, as it was | `RoomPlanned.Reply`, as it was |
| By the name the teacher sees now | the file's own name | the same |
| Duplicate's answer, as the model reads it | the same planner's message | the same reply |
| The line the assistant window shows, for Make Room and Duplicate | `AssistToolRunner`, `ClassChangeOutcome.leftUndoneToFollow` | Make Room's had it; Duplicate's is `AssistResult.ForTheTeacher`, `RoomPlanned.LeftUndone` |
| Duplicate refused once the room is made (the place still taken; the copy not certainly hidden) | the sentence follows the refusal, for the teacher and the model | the same |

- The refusal "“Unit 1, Day 3” is still there" has named the copy's place already, so the sentence after it names the others only.
- The same lines now also name a class whose new date had nowhere to go, in its own existing sentence, as the menu's line did.
- The trail counts by kind, so a class neither renamed nor moved is one page, "1 not renamed, 1 not re-dated".
- `shared-rules.json`, "making room did not finish every page": `carries` now says so. No key, case or line changed.
- A page read only for its links is still passed over.
- Several classes are named as the contract's sentence for several names them. No list was added: ruling 223.11 keeps the words.

## Tests

Four new, in `ClassPlanningTests` (3) and `MakeRoomForClassesTests` (1). Three were red on the old planner; `testMakingRoomDoesNotNameAClassDeletedSinceThePlan` passes there and was red with the look at the disk taken out. The first five rows were seen red. Then 168 tests in eight classes, 0 failures: those two, `ClubWordsTests`, `ClubNounTests`, `DuplicateAsNextClassTests`, `NumberedCourseTests`, `SharedRulesContractTests`, `UndoMakeRoomLinkedPageTests`.

After the review: one test more, two changed, all three red on the code before it (the window's line and both refusals), and the copy's place named twice seen red. Then 424 tests in fifteen classes, 0 failures, `ClassPlanningContractTests` and `AssistToolRunnerTests` among them.

Rows that must fail: `vm-tools/guest/223-i-mustfail.json` (10) and `223-i-win-mustfail.json` (12, not run).

| Broken | Red |
|---|---|
| The class passed over in silence; the trail's count unchanged | `testMakingRoomNamesAClassItCouldNotMoveToItsNewDay`, `testAClassThatKeptItsOldDayIsNamedToWhoeverAsked` |
| A deleted class named | `testMakingRoomDoesNotNameAClassDeletedSinceThePlan` |
| Named twice, or by the name it was to have | `testAClassNeitherRenamedNorMovedIsNamedOnce` |
| The window's line by itself | `testAClassThatKeptItsOldDayIsNamedToWhoeverAsked` (its `.local` rows) |
| A refusal by itself, or the copy's place named again | `testARefusedCopyStillNamesAClassThatKeptItsOldDay`, `testALessonStillSittingWhereTheCopyWouldGoIsNeverWrittenOver` |

On Windows: `DeclinedPagesAreNamedTests` (two new), `InsertClassesTests` and `DuplicateClassTests` (one and four new), and `UndoMakeRoomStepTests`, whose test of this class said "not named" and is turned round.

## Set aside

- In a club, a page that could not be read when the plan was made has no date Plantoir knows, so the plan gives it no new day and nothing names it.

## To file

On Windows, a page that is not UTF-8 is read with a replacement character for each bad byte, and Make Room (like every page writer there) saves it so. The Mac leaves such a page alone and names it. Older than this piece.
