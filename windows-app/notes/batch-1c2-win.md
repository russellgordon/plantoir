# Batch 1c2 on Windows: Roll Over (#960, #958)

- Started 18:33 on 2026-12-23; hard stop 20:18. VM B. Base: `origin/batch/1c2-roll-over-960-958` 8e63534a6 (the Mac half and the contract; both halves merge as one tree).
- Already as on the Mac before this: one step for dates and records; a refused step puts an older record brought in back first; a held website record refuses the whole rollover; an outside assistant's undo in two changes.
- #958: `RefusalForARolloverThatStopped` says ruling 176's sentence when the step was refused at the record's file, its folder, or the folder it is set aside in. With the dates already right the plan was made outside the refusal's catch, so a record that could not be read escaped as a raw error; it is inside now.
- #960: `SectionIsPinned`, `PlanSiteRelease(onlyHostsNotInUse:)`, `WebsiteRelease.KeepsTheWebsite` and `Rule`, `TheWebsiteAnswer`. The website rule is read before the step, once.
- A refused step left the empty folder a record's file was to move into (`section1.published-pages.previous-<stamp>`): a move did not note the folder it made, as every other swap does. It notes it now (`UndoSwap.SwapAWholeOp`), so a refused rollover leaves nothing.
- One difference from the Mac, on purpose: a file of the record of published pages that cannot be READ stops the rollover (the Mac skips it). Here that is a file another program holds, and "Try again in a moment" is right for it; it is also what Windows did before, with other words.
- Not built: #957 (the custom domain question), another branch.
