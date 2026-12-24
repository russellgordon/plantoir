INVARIANT: a page kept by Undo is never listed where a teacher or an assistant chooses pages, and never counts as a class.

# 218-c: kept pages leave every list (#1068, ruling 218.3)

Started 14:05 on 2026-12-24, from `int/74` a435151fc; merged with 37cd42fbc.

- Contract: `shared-rules.json`, `keptByUndoOffTheWebsite.notListedAsAPage` (11 cases); two cases in `copyingAPageBetweenCourses`; three in `class-planning.json`, `todaysClassOnTheFrontPage`.
- One question on each platform, over 218-B's name rule and no second rule: `ClassPages.isKeptByUndo(_:in:)`, `PagePaths.IsKeptByUndo`. It reads the path from the course folder down.
- Asked for by name or by place, a kept page gets the ordinary "No page in … is called …".
- No new words, no control changed.

## The lists

| List | Mac | Windows |
|---|---|---|
| The assistant's list, publish, hide, curriculum mentions, section check | `pagesTheAssistantLists` | `ListsAsAPage`; `Page`, `InTheCourse`, `SectionHasAPageCalled`, `ExampleOfWhichPages`; `LinkGraph.Build` |
| A whole unit | the same, and `ClassPages.list` | `PlanWholeUnit`, `ApplyWholeUnit` |
| Publish Pages, Hide Pages, a unit's count | the same (`SectionVerbSheet`, no code) | `PagesToTick`, through `ListsAsAPage` (no code) |
| Classes: Add Class, Make Room, class dates, start of the year | `ClassPages.list`, `SectionVerbs.hasAClassPage` | `AssistWorkspace.ClassPages`, `SectionVerbs.HasAClassPage` |
| Today's class, the front page's class | `AssistSectionGraph.classPages` (no code) | `ClassPages` |
| Classes dated later | the same (no code) | `ClassesDatedLater.ClassPages` |
| Copy a page to another course, and the pages it brings | `CoursePageCopy`, two places | `CoursePageCopy`, two places |
| Links in a plan, the links checklist's names | the graph (no code) | `WikiLinks.IndexPages`, `ResolveAsPath`; `TitlesInTheSection` |

## Premises that had moved, or were not so

- "The Mac has one place": it had five. `ClassPages.list` makes its own walk, so Add Class, Make Room and class dates still had kept pages; so did `hasAClassPage` and copying a page.
- "At least three" on Windows: the whole-unit pair, the link index and copying a page asked nothing either.
- Windows put links right through `Pages`, the narrowed list. With kept pages out of it, their links would have stopped following a renamed class, and a How I Teach page's already did not, against its own rule's `notNarrowed`. `CountLinksTo` and `RewriteLinks` now use the whole walk, as the Mac does.
- #900 on the Mac reads the graph for its rows and for the classes a unit is judged by, so it needed nothing. 220-E's folder list is not touched.

## Publish Pages and Hide Pages on Windows

#900's Windows half came into `int/74` (37cd42fbc) while this was written, and is merged in. `PagesToTick` takes the rows and the classes a unit is judged by from one walk that asks `ListsAsAPage`, so the dialog itself needed no code: the tree, its counts and what is sent are all made from those two lists. `PublishPagesAndHidePagesOfferNoKeptPage` pins the rows, the classes, the unit's count and what its box sends; row 18 takes the question out of that one walk.

## A Windows clerk must run (written, not built)

- App build; `KeptPagesNotListedTests` (new), `PageTickTreeTests`, `ClassPlanningContractTests`, `TodaysClassContractTests`, `CopyAPageTests`, `CopyAPageRenameGreysTests`, `HowITeachTests`, `SectionVerbsTests`, `ClassesDatedLaterAtDeployTests`, `AssistTests`, `PageTests`, `TimetableTests`, `CurriculumMentionsTests`, `PageVisibilityReadingTests`, `UndoWholeUnitAndByDateStepTests`, `UndoMakeRoomStepTests`, `UndoLinksChecklistStepTests`, `StartOfYearTests`, `ContractTests`.
- `LinksChecklistNamingContractTests`, `DeclinedPagesAreNamedTests` and `InsertClassesTests` too, since the review.
- Must-fail rows 6 to 18 and 20 to 25 of `vm-tools/guest/218-c-mustfail.json`; 1 to 5 and 19 are the Mac's.

## Set aside

- Renaming a course's word for a unit still renames, and counts, "Unit 1, Day 3" inside a kept folder.
- A page that links to a kept page by its whole name: the link is said to lead nowhere, which is so on the website.
- Copying a page to another course: a kept shared folder there is still offered as the place to put it, and a page inside a kept folder there still counts as "a page of that name is already here".

## Checked on the Mac

- Red first, contract and tests only: all 8 `KeptPagesNotListedTests`, the today's class cases, and the copy cases.
- With `int/74` 37cd42fbc merged in: 520 tests green (1 skipped) over the classes that read these lists, `UndoWriterScanTests` among them.
- Must-fail rows 1 to 5 run here, each red; 6 to 18 (Windows) only matched.

## After the review (`vm-tools/briefs/2026-12-24-review-218-c.md`)

- M1, Windows: `PlanPublish` answers "no page is called" for a place inside a kept folder (`NamesAPlaceKeptByUndo`), and never falls back to the ordinary page of that name. Contract: `askedForByNameCases`, run by `KeptPagesNotListedTests` on both platforms. The Mac already did this (`pagesWhoseFileIsCalled`).
- L2, Windows: `RewriteLinks` passes over a page it cannot read. A CLASS to be renamed or re-dated that cannot be read still stops Make Room there, where the Mac names it and makes the rest: an older, written-down difference (doc 12, W7b2-1), left.
- L3: four Windows filters pinned (`SectionHasAPageCalled`, `ExampleOfWhichPages`, `TitlesInTheSection`, `ResolveAsPath`).
- L4: doc 05, "A page or a folder kept by Undo never reaches a site"; doc 12, W7b2-1.
- **For the director, left as it is (L1):** on the Mac, reading a page, adding curriculum mentions and duplicating a class ignore the folder in a place they are given, so a place inside a kept folder means the ordinary page of that name. Older than this branch, and true of every folder; Windows refuses.
