# #1068 piece B2c: only some of it was done (drawings 25b, 25c, 26b)

## Premise check (tree d24a0a095, before this branch)

| Drawing | What the tree showed | What the drawing asks | A later ruling on its form |
|---|---|---|---|
| 26b | `StartOfYearSheet.swift` 196, 203, 488: `stoppedPartWay` and `restoreOffer`, with Leave As It Is and Restore Course, restoring the whole course from the backup made at Go. The assistant: `AssistToolRunner.swift`, `writeFailed`. | "ICS3U Section 1 is only partly ready for the start of the year", Done, Still to do, Likely cause; Not Now, Put Everything Back, Finish. Row 8: the old sentences are replaced. | 219.1 and 221.1: the system alert over the sheet, with the app's icon. 211.F4: the title has a full stop. |
| 25b | `AssistToolRunner.swift` 2477, `saidWhenTheStepStopped`: "Only part of … was changed before this stopped", naming a hidden file. | "Only some of Unit 3 was published" (53: "… was hidden"), Published, Hidden, Likely cause; the same three buttons. | The same three; the words are 131's and 132's. |
| 25c | Nothing on the section. The step waited for the next launch's recovery. | A banner with the title, Put Everything Back and Finish, until one has worked; Plantoir keeps trying meanwhile. | None. It is a neighbour of the banners in `SectionDetailView.sectionLayout`. |

HIG, Alerts (read live): up to three buttons, the default trailing, Cancel leading; one above another, as macOS 26 lays three out, the default is at the top and Cancel at the bottom (Finish, Put Everything Back, Not Now).

## What was built

- Before it says anything, Plantoir puts everything back by itself, for the few seconds of `retry.forSeconds`. When that works the stop is B2b's ordinary one. It does not do so when another program's version of a page is beside it.
- When that fails: 26b for Get Ready, 25b for a whole unit published or hidden, over the sheet. Finish completes the same step. Put Everything Back uses what the Undo list kept, never the backup. Not Now leaves 25c on the section, where Plantoir tries again every 30 seconds.
- A button that cannot work says the same message again, its rows as they are now. The banner's buttons are grey during a deploy.
- The window's assistant says the facts as sentences and the banner is there at once. An outside assistant has no Undo list: one try to put back at once, then the facts without "Plantoir can put everything back…".
- Help's start-of-year page and `help/controls.json` say the new buttons.

Pictures: `vm-tools/runs/b2c-only-partly-done/` (`26b.png`, `25b.png`, `25c.png`), from the test host with its windows put on the display by a scratch change that is not committed. `25b.png` is cut below the first buttons by the picture program, not by Plantoir.

Every new test was seen red first. NOT measured: macOS 15, VoiceOver, a drive really taken out.

## For the owner (stopped, not built)

1. **The pages ticked or named, left part way.** Old: "Only part of the pages you ticked was changed before this stopped: …" with a hidden file's name. Drawn: only "Only some of Unit 3 was published". Proposed: "Only some of the pages you ticked were published." and "Only some of the pages you ticked were hidden." Until he answers, the old sentence stays.
2. **One page alone.** It cannot be "only some of" a page. Old: the same "Only part of …". Drawn: nothing. Proposed: none; the owner's words are needed.
3. **Duplicate, Make Room, Re-date and Add Class left part way.** Old: today's sentences. Drawn: no 25b title. Proposed: none; the owner's words are needed.
4. **After Put Everything Back or Finish, when another program's version was kept beside its page.** Old: nothing. Drawn: "as in drawing 24", whose title is the front page's. Built: nothing is said; the page "… (kept by Undo)" is beside its page and the activity record has a line. Proposed: leave it so.

## Set aside (a line each, not built)

- Plantoir quits while the banner stands and recovery at launch fails again: no banner after the relaunch; recovery still tries at each launch.
- A page changed by hand while the banner stands: recovery's own rule for a file changed by hand (ruling 134).
- What the Undo list kept is gone: recovery's `couldNotPutBack`.
- Another change is made in the section while the banner stands.
- Finish cannot work on a page that holds neither version; Put Everything Back settles it.
- Finish leaves no activity line of its own.

## Merging

`fix/start-of-year-says-hidden` rewords `startOfYear.wording.stoppedPartWay`, `restoreOffer` and `writeFailed`, their Swift, and `StartOfYearRestoreOfferTests`. This branch deletes all of them: keep the deletion.

## For the Windows writer

`contracts/shared-rules.json`. Nothing in `windows-app/` was touched.

**Gone:** `startOfYear.wording`: `stoppedPartWay`, `restoreOffer`, `leaveAsItIsButton`, `restoreCourseButton`, `writeFailed`. The activity record's reason "writeFailed" stays. `StartOfYearTests.StoppedPartWay.cs` and whatever reads those keys (`StartOfYear.cs`, `StartOfYearRestoreOffer.cs`, `StartOfYearRestoreOfferUiTests.cs`) go red until your half.

**New: `undo.savesOfSeveralPages.whenPuttingBackFails`**

| Key | Mac function | Cases |
|---|---|---|
| `wording` (13 keys) | `ChangeLeftPartWay.Wording` | key by key |
| `saidFor` | `ChangeLeftPartWay.title(of:)`, `WhatWasAsked.isAWholeUnit` | `testOnlyWhatIsDrawnIsSaid` |
| `rows` | `ChangeLeftPartWay.rows(of:standing:)`, `UndoLeftPartWay.standing` | row order per change; a row with no page is left out |
| `pageListCases` | `ChangeLeftPartWay.list(of:)` | four |
| `buttons` | `ChangesLeftPartWay.putEverythingBack`, `finish`, `notNow`; `UndoRecovery.settle(wanting:)`, `makeTheRest` | `startOfYear.stoppedPartWayCases` |
| `banner` | `ChangesLeftPartWay`, `ChangeLeftPartWayNoticeView` | `keepsTryingEverySeconds` |
| `asSentences` | `ChangeLeftPartWay.asSentences` | two |
| `mayPutBackSilently` | `UndoLeftPartWay.mayBePutBackSilently` | three |

**Changed:** `startOfYear.howToRunAStoppedPartWayCase` and `stoppedPartWayCases` (five; the door's `everythingStaysInUse` lasts until `then`). `problemMessages`: `restoreHeldBackInGetReady` became `changeOnlyPartlyMade`.

**Help:** the three `changeLeftPartWay…` entries of `help/controls.json` say `"none"` for Windows. Name your file there.
