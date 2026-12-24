INVARIANT: a page kept by Undo is never listed where a teacher or an assistant chooses pages, and never counts as a class.

# 218-c: kept pages leave every list (#1068, ruling 218.3)

Started 14:05 on 2026-12-24, from `int/74` a435151fc.

- Contract: `shared-rules.json`, `keptByUndoOffTheWebsite.notListedAsAPage` (11 cases); two cases in `copyingAPageBetweenCourses`; three in `class-planning.json`, `todaysClassOnTheFrontPage`.
- One question on each platform, over 218-B's name rule and no second rule: `ClassPages.isKeptByUndo(_:in:)`, `PagePaths.IsKeptByUndo`. It reads the path from the course folder down.
- Asked for by name or by place, a kept page gets the ordinary "No page in … is called …".
- No new words, no control changed.

## The lists

| List | Mac | Windows |
|---|---|---|
| The assistant's list, publish, hide, curriculum mentions, section check | `pagesTheAssistantLists` | `ListsAsAPage`; `Page`, `InTheCourse`, `SectionHasAPageCalled`, `ExampleOfWhichPages`; `LinkGraph.Build` |
| A whole unit | the same, and `ClassPages.list` | `PlanWholeUnit`, `ApplyWholeUnit` |
| Publish Pages, Hide Pages, a unit's count | the same (`SectionVerbSheet`, no code) | `PagesToOffer`, through `ListsAsAPage` (no code) |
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

## For whoever finishes #900 on Windows

**Nothing to add in `SectionVerbDialog.cs`.** `PagesToTick`, as it stood in `wt-900win`, takes both its rows and its every-class list from one loop over `PagePaths.MarkdownPages(…).Where(p => ListsAsAPage(course, p))`, and `ListsAsAPage` now leaves kept pages out. Keep that `Where` on any other walk the dialog gains. Two lines are worth adding to `KeptPagesNotListedTests.PublishPagesAndHidePagesOfferNoKeptPage`, the first in place of its `PagesToOffer` line:

```csharp
var pages = Open().PagesToTick("ICS3U", 1, publishing);
Assert.Equal(2, pages.Classes.Count);   // a unit's box counts no kept page
```

## A Windows clerk must run (written, not built)

- App build; `KeptPagesNotListedTests` (new), `TodaysClassContractTests`, `CopyAPageTests`, `CopyAPageRenameGreysTests`, `HowITeachTests`, `SectionVerbsTests`, `ClassesDatedLaterAtDeployTests`, `AssistTests`, `PageTests`, `TimetableTests`, `CurriculumMentionsTests`, `PageVisibilityReadingTests`, `UndoWholeUnitAndByDateStepTests`, `UndoMakeRoomStepTests`, `UndoLinksChecklistStepTests`, `StartOfYearTests`, `ContractTests`.
- Must-fail rows 6 to 17 of `vm-tools/guest/218-c-mustfail.json`; 1 to 5 are the Mac's.

## Set aside

- Renaming a course's word for a unit still renames, and counts, "Unit 1, Day 3" inside a kept folder.
- A page that links to a kept page by its whole name: the link is said to lead nowhere, which is so on the website.
- Copying a page to another course: a kept shared folder there is still offered as the place to put it, and a page inside a kept folder there still counts as "a page of that name is already here".
