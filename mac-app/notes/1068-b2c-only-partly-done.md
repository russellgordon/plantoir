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

- **A later change of the same pages is never taken back** (review H1, `UndoLaterChange`). Not Now, then the unit published again: the first step's hold on what the later step wrote ends, as after a restore (`filesReplacedByARestore`, reason `setAsideByALaterChange`). It is looked for by every recovery, so also in the lock that writes the later step's `applied`, and before a button or a try settles the step. When every page then stands where the first step was taking it, or where it began, that step is closed whole. The banner goes at the next try or press.
- **The same when only SOME of the pages are asked for again** (the confirmation's M1). Days 1 and 2 published after Not Now, Day 1 having gone in the first time: Day 1 is in no op of the later step, and the next try hid it. Now a command knows the pages it was asked for and found right (`AssistPublishPlan.pagesFoundRight`, linked pages among them), and they are set aside too. A step names them in its begin (`foundRight`, written only while an earlier step is in flight), so it holds whoever settles the first step. A command with nothing to change makes no step and sets them aside in a lock of its own (`JournaledStep.setAsideWhatIsRightAlready`), the sheet's "It's already been published." included. A page a try put back while the later command saved its copy of the course is written with the others (`planWrites`).
- Finish on a step already put back elsewhere says B2b's "Unit 1 was not published." and "Nothing was changed.", with Try Again (L1). From the banner there is no sheet to say it in: the banner goes.
- A Get Ready left part way whose list cannot be read says only "… is only partly ready for the start of the year.", never "Nothing was changed." (L2).
- L3: only the step the error is about is answered for. L4: rows judged by the lines the step changed. L6: the banner's Finish is the main button, as drawn. L7: the preview the assistant stopped starts again. L8: Finish is pressed through the alert.

Pictures: `vm-tools/runs/b2c-only-partly-done/` (`25b.png`, `26b.png`, `25c.png`), retaken after the review, each alert by its own window with the app in front, from the test host with its windows let onto the display by a scratch change that is not committed. Finish is the blue default in all three, and nothing is cut off.

Every new test was seen red first. NOT measured: macOS 15, VoiceOver, a drive really taken out.

## For the owner (stopped, not built)

1. **The pages ticked or named, left part way.** Old: "Only part of the pages you ticked was changed before this stopped: …" with a hidden file's name. Drawn: only "Only some of Unit 3 was published". Proposed: "Only some of the pages you ticked were published." and "Only some of the pages you ticked were hidden." Until he answers, the old sentence stays.
2. **One page alone.** It cannot be "only some of" a page. Old: the same "Only part of …". Drawn: nothing. Proposed: none; the owner's words are needed.
3. **Duplicate, Make Room, Re-date and Add Class left part way.** Old: today's sentences. Drawn: no 25b title. Proposed: none; the owner's words are needed.
4. **After Put Everything Back or Finish, when another program's version was kept beside its page.** Old: nothing. Drawn: "as in drawing 24", whose title is the front page's. Built: nothing is said; the page "… (kept by Undo)" is beside its page and the activity record has a line. Proposed: leave it so.
5. **The banner after a later change of the same pages.** Drawn: only "until one has worked". Built: it goes, and nothing is said.
6. **Finish on the banner when the change was already put back elsewhere.** Built: the banner goes and nothing is said.

## Set aside (a line each, not built)

- Plantoir quits while the banner stands and recovery at launch fails again: no banner after the relaunch; recovery still tries at each launch.
- A page changed by hand while the banner stands: recovery's own rule for a file changed by hand (ruling 134).
- What the Undo list kept is gone: recovery's `couldNotPutBack`.
- An outside assistant publishes the same unit while the banner stands: its list is another one, so its change is not seen as a later one.
- A try that lands in the moment between a later command reading its pages and its step going in: the page it put back stays back.
- The later change is undone: the pages go back to what it found, some of the first change among them.
- A deploy, or one set for later, while a unit is half published: it goes out so.
- A unit of forty classes makes a tall alert.
- Finish cannot work on a page that holds neither version; Put Everything Back settles it.
- Finish leaves no activity line of its own (L5): it needs a new line in the contract.

## Merging

`int/74-fifteenth-window` is merged in. The Mac's old sentences stay deleted; the contract keeps them for Windows alone (below).

## For the Windows writer

`contracts/shared-rules.json`. Nothing in `windows-app/` was touched.

**Kept for Windows alone, so this half can join by itself:** `startOfYear.windowsUntilItsHalf` names the five old `wording` keys and the old `howToRunAStoppedPartWayCase` and `stoppedPartWayCases` (three); `problemMessages.windowsUntilItsHalf` names the row `restoreHeldBackInGetReady`, and holds the Mac's `changeOnlyPartlyMade` in its place. The Mac says and replays none of it (`testWhatOnlyWindowsStillSaysIsMarkedAndGone`). By reading, not run: `EverySentenceIsTheContracts`, `TheRestoreOfferWordsAreTheContracts`, `StoppedPartWayCasesAsTheContractSays` and `NoMessageOfTheContractsTableHasASymbol` stay green. Your half takes out everything named there and both objects, and moves `changeOnlyPartlyMade` into `messages`.

**To change with the old words:** `SmallBackupSentenceTests`, `StartOfYearTests.NoOfferWhenNoBackupItemCanBeMade`, `NoSentenceSaysDraft` (its exception), the `StartOfYearStoppedPartWayLine` test (the line dropped the count of kept files and "offered"), `StartOfYearRestoreOffer.cs` and `StartOfYearRestoreOfferUiTests.cs`.

**New: `undo.savesOfSeveralPages.whenPuttingBackFails`**

| Key | Mac function | Cases |
|---|---|---|
| `wording` (13 keys) | `ChangeLeftPartWay.Wording` | key by key |
| `saidFor` | `ChangeLeftPartWay.title(of:)`, `WhatWasAsked.isAWholeUnit` | `testOnlyWhatIsDrawnIsSaid` |
| `rows` | `ChangeLeftPartWay.rows(of:standing:)`, `UndoLeftPartWay.standing` | row order per change; a row with no page is left out |
| `pageListCases` | `ChangeLeftPartWay.list(of:)` | four |
| `buttons` | `ChangesLeftPartWay.putEverythingBack`, `finish`, `notNow`; `UndoRecovery.settle(wanting:)`, `makeTheRest` | `startOfYear.leftPartWayCases` |
| `aLaterChange` | `UndoLaterChange`; `UndoRestoreSetAside.setAside`; `AssistPublishPlan.pagesFoundRight`; `planWrites`; `AssistToolRunner.keepWhatIsRightAlready` | seven |
| `banner` | `ChangesLeftPartWay`, `ChangeLeftPartWayNoticeView` | `keepsTryingEverySeconds` |
| `asSentences` | `ChangeLeftPartWay.asSentences` | two |
| `mayPutBackSilently` | `UndoLeftPartWay.mayBePutBackSilently` | three |

**`startOfYear.leftPartWayCases`** (five) takes the old cases' place: new keys `expectInDraftAfter` and the door's `everythingStaysInUse`, which lasts until `then`.

**Build with the banner, not after it:**
- `aLaterChange`, and the four small ones above (Finish on a step put back elsewhere, the unread list, the step the error is about, rows judged by line).
- `file-formats.json` `undoJournal.stepKeys.foundRight`, new and optional: write it, read it leniently, act on it only for `aLaterChange`. The last two cases of `aLaterChange` need it: one makes a step, one makes none. The whole-unit command's "already published" and the plan's are the same.
- Put Everything Back puts the step back even when every file went in (`UndoSettleWish.everythingBack`); recovery alone would not.
- The silent put-back runs for every change that tries again, those without words too. An outside assistant's stop is put back once, at once, or never. The banner's tries skip a deploy.
- The trail event "undo set aside a change a restore replaced" has a second form, "because a later change took its place".
- Button order: the main one first, as your other dialogs; Escape is Not Now.

**Help:** the three `changeLeftPartWay…` entries of `help/controls.json` say `"none"` for Windows. Name your file there: a Windows release is refused until all three are named.
