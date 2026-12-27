# Two small Windows faults and one window test (#1197, #1198, #1201)

Written by reading on 2026-12-26, with no machine: not built, no test run.

## #1197: a page that is not UTF-8 is never copied damaged

The four reads now go through `PageToRewrite`, as #1187's do. A page it cannot read is treated as each path already treated a page the system would not give:

| Path | Windows | The Mac |
|---|---|---|
| The assistant's Duplicate | `AssistWorkspace.PlanDuplicateClass`: refused | `duplicateAsked` |
| Classes > Add Class… as a copy | `PlanMenuDuplicate`: refused with `noPageCalledFromTheMenu` | `menuDuplicateAsked` |
| Copy a Page, the plan | `CoursePageCopy.MakePlan`: left out, `thePageCouldNotBeRead` | `CoursePageCopyPlanner` |
| Copy a Page, the press | `CoursePageCopy.Copy`: left out, `thePageCouldNotBeRead` | `CoursePageCopier` |

- The assistant's sentence is not a contract key. Windows says "couldn’t be read, so nothing was changed." and the Mac "could not be read, so nothing was changed."; today's words are left.
- A linked page that cannot be read is left out at the plan on Windows (as any unreadable page was) and at the press on the Mac. The result is the same.
- A UTF-16 page with its mark is still read whole, as #1187 decided for Windows.

## #1198: the dates card for Duplicate and for a day's class

`ClassDatesDialogWords.OffersTheDates` now decides whether the assistant's window shows the card, and `ReasonFor` gives the two sentences, both told from the answer's own text as in #1192.

- Duplicate: the refusal for want of dates. Make Room gives the same refusal, so it gets the same card and sentence, as on the Mac.
- A day's class: "no class on that day", only when no dates are on file.
- **One difference from the Mac.** With "asks before changing" on, the Mac's plan (`planPublishClassOn`) refuses without offering the card; only `publishClassOn` offers it. Windows offers it in both, because the answer is the same line and #1198 asks for the button in it.
- Windows' sentence for an empty day was not the contract's `noClassOnThatDay` in a course with classes; it is since #1214 (`batch3-class-date-answers-win.md`).

## #1201: the window test waits until Plantoir has read the deployed files

What holds the files, by reading: as a deploy ends, `CourseActivity.PublishChanged` has the Edit menu judged again (`EditUndoMenu.Refresh`), and `UndoFolderDeploy.HoldingAt` reads every deployed file to see whether Undo can take the deploy back. That starts at the moment Done shows. The deploy's own hold greys Undo until then, so Undo Deploy lit in the Edit menu says the reading is over. The test waits for that, then deletes.

Not proven: that this was the holder in the failed runs (a virus scanner would not be covered). Two narrow openings remain: a judgement that began before the deploy let go and landed just after it, and a new one begun if the window comes to the front again during the wait.
