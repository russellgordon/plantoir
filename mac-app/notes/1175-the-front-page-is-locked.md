# #1175, packet 222-F: the front page is locked (rulings 222.3, 221.6 and 223.5)

**Invariant: when pages were published or hidden and the front page could not follow because it is locked, the teacher is told which class it still shows and how to put it right, and Try Again changes the front page only.**

## Premise check (tree b024d5292)

- Still silent: `SectionIndexPointer.repointIndex` ended in `try?` and answered nil for "nothing to change" and for "could not be written" alike. Five callers, as the packet says, and Undo's own maintainer.
- 222-H, 223-A and 223-E changed the alert and the runner, not this. The alert (`StoppedChangeAlert`) took a fourth kind of message without a change to the other three.
- `nothingToDoSentence` and the whole unit's "already published" answered before the front page was looked at: the packet's trap, still so, in the plan as well as in the change.

## Interface (Apple's HIG, read live 2026-12-24)

- Alerts, Content: "Write a title that clearly and succinctly describes the situation." The title says which class the front page still shows.
- Alerts, Best practices: "each one offers only essential information and useful actions." What was done, how to unlock the page, Try Again.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack." Try Again is the default; Done is Escape, as drawn.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The alert is over the command's own sheet; no new sheet.

No new control, no confirmation, no explaining line.

## What was built

- **Contract:** `class-planning.json`, `sectionIndexPointer.whenItCannotFollow` (13 cases), with the words 223-C and 223-D need; a row `frontPageStillShows` in `problemMessages`, not critical.
- **`SectionIndexPointer.Following`:** changed, nothing to change, or refused with the cause and the class the page's own line names.
- **`FrontPageStillShows`:** the title, the paragraphs and an assistant's sentences.
- **From the menu:** the alert is over the publish's own answer ("Published 3 pages."). Done puts the alert away and leaves that answer, which can also name pages left as they were. Every other alert's way out still closes its sheet.
- **Try Again** (`AssistToolRunner.tryTheFrontPageAgain`) writes the front page and nothing else, makes no Undo step, and brings the preview up to date once the page was written. Undo of the publish still puts the front page back: its step names the page already.
- **From an assistant:** the answer, a blank line, then the front page. Asked again with every page already as asked, the front page is tried first; while it is still refused only its own sentences are said, never "already published". An outside assistant keeps an undo of its own, so the late front page joins that change there.
- **A plan changes nothing**, so an assistant's plan asked for again says the title alone and is agreed to like any other; the change then tries the front page.

Re-date, Roll Over and Get Ready are as silent as before (223-C): each reads `repointIndex(…).savedFile` where it read the file. `FrontPageStillShows.Change` takes three more cases, and the contract test's `change(_:)` with them.

## What Windows owes (222-G)

| Contract | Mac | To do on Windows |
|---|---|---|
| `whenItCannotFollow.title`, `sentences` (one and several, published and hidden), `steps`, `itIs`, the buttons in `buttonOrder.windows` | `FrontPageStillShows` | "Read-only", never "locked"; run the cases that are Windows' or both |
| `note`: when it is said | `SectionIndexPointer.Following` | `ApplyIndexChange` and `RederiveTheFrontPage` must tell "nothing to do" from "refused", with the cause and the class the line names |
| `note`: Try Again | `tryTheFrontPageAgain` | The front page only, no second step; the facts cross as data in `_meta` |
| `note`: an assistant asked again; a plan | `everythingIsAsAsked`, `planWithNothingToDo` | The same two places before "already published" and "already hidden" |
| `problemMessages`, `frontPageStillShows` | `AlertLook` | The dialog has no icon there |

## For the owner

- **"The page was published, but the front page is locked."** The page drew "The pages were published…". For one page the sentence says "The page was"; and hidden in place of published. The words are otherwise the ruled ones.
- **Asked again from an assistant, once the page is unlocked,** the answer is "It's already been published.", which does not say that the front page has now changed. Proposed: "The front page now shows “Unit 3, Day 3”." Not built.
- **At Deploy, when classes dated later are hidden first,** the front page can be left showing a class that was just hidden, and nothing says so. `outcome.frontPageStillShows` is there to be read in `answerAtDeploy`, which 223-F is changing, so it was not touched.

## Set aside

- The disk is full at the front page alone: it says another program was likely using the page.
- The last visible class is hidden: there is no class for the front page to follow, so it is left as it is and nothing is said, as before.
- Only the front page's date could not follow, and it shows the right class already: nothing is said.
- From the menu, publishing a page that is already published, with the front page left behind earlier: the sheet says it is already published, as before. (Preview's question about today's class still offers today’s class.)
- A teacher who chose an older class for the front page by hand, then asks an assistant to publish a page already published: the front page is moved, as any publish moves it.

## Tests

`FrontPageStillShowsTests` (11), `StoppedChangeAlertTests.testAFrontPageLeftBehindIsSaidOverTheAnswer`. Rows that must fail: `vm-tools/guest/222-f-mustfail.json` (13).

On the second Mac: 12 tests before the behaviour was in, 41 failures; then, at bffa8eaec, 423 tests in fourteen classes, 0 failures, 1 skipped. `testAnOutsideAssistantsUndoTakesTheFrontPageBackToo`, the words and `testNothingIsSaid…` were green before too; the rows cover them. The 13 rows are written and NOT run: the hard stop came first.

NOT measured: macOS 15, VoiceOver, a page really held by another program (the folder locked stands in for it).

## After the review (2026-12-24, H1, M1 and the lows)

**Invariant: the front page changes only because of what the teacher just asked for; a front page that could not follow is said once, and mended only by Try Again or by the same conversation that was refused.**

- **H1.** "Already published" and "already hidden" no longer touch a front page that merely shows an older class than the newest (a term published ahead, today's class put there by Show on Front Page). `AssistToolRunner.frontPagesLeftBehind` keeps, by section, a front page this conversation was refused and the class it still showed; `classLeftOnTheFrontPage` answers only for that one, and only while that class is still on it. The menu's runner is its window's, so Publish Class for a Date follows the same rule. This replaces "Asked again" above and the last line of Set aside.
- **M1.** At Deploy, when the unticked classes were hidden and the front page could not follow, the same alert, with its ruled words and buttons, is over the section's window once the deploy is over, however it ended, or once the question has gone when nothing was deployed. The section's run keeps it (`SectionDeployRun.keepTheFrontPage`), because the teacher may go to another section while it deploys. It is not said during the deploy: Try Again would write a page the build may be reading. **The deploy does not wait**, as before.
- **L2.** An assistant's plan for a class by its date says the front page this conversation left behind, as the other plans do.
- **L3, not built.** No ruled trail line says that the front page was refused after a publish or a hide. "left the front page as it was — could not be saved" (#397) names the class Preview offered, so it is not that line.
- **L4.** Rows 14 to 21 of `222-f-mustfail.json`; row 6 has new text.

**For the owner, still open and left exactly as they were:**

| What | Where |
|---|---|
| The sentences for one page are the first writer's own words | `Models/FrontPageStillShows.swift` 19 to 27; `class-planning.json`, `whenItCannotFollow.sentences` |
| Asked again after unlocking, the answer is only "It's already been published." and its like | `Models/Assist/AssistToolRunner.swift` 2461, `everythingIsAsAsked`; `Models/Assist/AssistWording.swift` 1470 to 1479, 1503, 1508 |
| The title alone is an assistant's plan card | `Models/Assist/AssistToolRunner.swift` 2439, `planForTheFrontPageOnly` |
| Publish Pages again from the menu after Done says "already published", and the front page stays behind | `Models/Assist/AssistToolRunner.swift` 2439, `planForTheFrontPageOnly` (nil from the menu) |
| Whether a deploy waits until the front page is put right | `Views/Section/SectionDetailVerbs.swift` 801, `answerAtDeploy` |

**Windows owes the same:** the refused front page kept per conversation (an outside assistant's server is one, a window's commands are one), and the message after the deploy.

Runs after the review, on the second Mac: at e2afa3606 (tests first) five of the new tests red, 39 failures; `testARunKeepsTheFrontPageUntilItsDeployIsOver` was green there, its rows cover it. At 4b6a44352, ten classes: Executed 292 tests, with 0 failures. The 21 rows are NOT run.

## After the confirmation (2026-12-25, L1): looked at again before it is said

The message kept until a deploy is over is checked just before it is shown, as on Windows (80e93996c). `SectionIndexPointer.lookAgain` asks two things: does the front page still show the class the message names, and is that not the newest visible one.

- **No longer so** (the hide undone, or another class put there): dropped, with nothing said.
- **The page cannot be read just then:** kept, and looked at again when this window comes to the front (`NSWindow.didBecomeKeyNotification`) or the section is next shown. No timer.

Tests: two in `FrontPageStillShowsTests`, three in `StoppedChangeAlertTests`. Rows 22 to 27.

On the second Mac: at 2d0f4c3eb (tests first) the three alert tests red, 7 failures; at 07ca7dfe0, six classes: 95 tests, 0 failures. Rows 22 to 27: `vm-tools/runs/222f-look-rows.mac-proof.txt`. Rows 1 to 21 were not run here.
