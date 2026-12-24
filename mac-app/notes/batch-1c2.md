# Batch 1c2: Roll Over (#960, #958)

Started 14:32 on 2026-12-23; hard stop 17:02. Taken from `batch/1c-roll-over` without its #957 half, which waits for its drawing (ruling 146).

## #960: a record of a host no longer used

- `DeployCommand.sectionIsPinned` counts only hosts in `allDeployDestinations`. Cases: `rollOverSheet.recordsThatCount`.
- **"Same" sets the old host's record aside too** (the review's M2). A teacher is always asked before a deploy replaces a website students use: left in place, last year's Netlify record would send a deploy to last year's website, unasked, once Netlify is added back. It is a `moveApart` in the rollover's one step, so Undo puts it back. The record of a host in use is never touched by "same".
- **The assistant** (the review's M3): the menu's ruled sentences were already true there, so no new words. With no website to keep, the window and an outside assistant do not ask, and any answer but "new" goes as "same". The question itself was untrue there ("deploying it will still go to last year's website").
- A record of a host not in use that cannot be read or brought in no longer stops a rollover (the first review's LOW 2). One that can be read and is LOCKED does stop it, with nothing changed: the safe direction, since leaving it unsaid would let a later deploy replace the old website. Its reply is still "Nothing was changed: The file “section1.previous-….json” couldn’t be saved."; ruling 176's sentence is about another record (published pages), so new words are asked for.
- **For #915** (nothing built): a section is deployed to Cloudflare in February, the course moves to a folder, the section is rolled over in September, and Cloudflare is added back in October. The new website's name is February's, so the deploy goes onto the old website and nothing asks. The Roll Over sheet's guard does not cover it, because Cloudflare is not in use when the section rolls over. By reading, not run.

## #958: the ruled sentence

`PublishedPagesRecord.couldNotBeUpdated` recognises the step refused at the record (a file of it, its folder, or the folder it is set aside in); `saidWhenTheRolloverStopped` then says ruling 176's sentence whole ("the old website's record", which replaced ruling 147's "last year's record"). A record file that cannot be READ is still skipped: nothing counts it either.

## For Windows

Also the list "For the Windows writer" in `vm-tools/briefs/2026-12-23-pm-review-1c2.md`, and `releasedWhenASectionRollsOver.rule` in `file-formats.json`. On Windows a move also fails while another program holds the file.

- Sentence `rolloverCouldNotUpdateThePublishedPagesRecord` (`assist-wording.json`): add to `AssistWording.cs` and `ContractTests.cs`.
- `subjectMenus.rollOverSheet` in `shared-rules.json`: run `recordsThatCount`, `theAssistantsWindow`, `whenTheRecordCannotBeUpdated`, and the changed folder-only row of `cases`.
- `AssistWorkspace.SectionIsPinned`: count only hosts in `AllDeployDestinations`; the older record is Netlify's.
- `PlanTheRecords` and `BringInTheLegacyRecords`: a host not in use never adds to `couldNotRead` or `stillPinned`, and never refuses the rollover. Windows looks for the older record in more than one place: every one of them.
- "Same", on both rollover paths (dates changing, dates already right) and all three surfaces: plan the records of hosts NOT in use aside in the same step, before the reply is worked out; decide the reply BEFORE planning, since planning changes what is on disk (the older record). The window's and MCP's second change holds them, as "set aside old website records no deploy reads".
- The assistant and MCP: `theAssistantsWindow`, in the plan twin too.
- A step refused at the record's path, a file or a folder: the #958 sentence whole, from the menu, the window and MCP.
