**Invariant: once a class is unticked at Deploy, nothing is deployed until every unticked class is hidden and the front page has followed; Finish and Try Again go on with the deploy, and every other way out deploys nothing.**

# #1068, piece E, Mac: the deploy waits (rulings 227.2 and 228.2)

What it does and where is in `documentation/09-mac-app.md`, after "the deploy waits". The words are `class-planning.json` → `sectionIndexPointer.whenItCannotFollow.atDeploy` and `shared-rules.json` → `classesDatedLater.leftPartWay`; no word is new.

## The HIG, read live 2026-12-25

- Alerts, Buttons: "Always use the title “Cancel” for a button that cancels an alert’s action." So Cancel, not Done.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack." Try Again is the default.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The message is the system's alert over the question, never a second sheet.

## Decisions

- **Whoever asked for the deploy is told once the pages are as they were.** Cancel closes the sheet at once and publishes the classes again behind it; the answer comes after. So the in-app assistant is never told "cancelled" while a class is still hidden, and Deploy stays grey until then.
- **The step is taken back by its number, not as "the newest".** Another section's deploy that ends meanwhile adds a step. `UndoTakenBack.answer` is the one rule for both places the move asks.
- **The front page is tried once more after a hide or a Finish that made a step**, since the hide's own answer says nothing of a page it could not read. A hide that moved nothing writes nothing there.
- **No preview is built beside the deploy** by Finish or by either look at the front page. A preview the hide stopped is started again after a Cancel.

## Replaced

The message after the deploy (`SectionDeployRun.keepTheFrontPage` and all it needed) is gone, with its six tests.

## After the review (2026-12-25, clean at 2518958b3)

- **L-M2.** The window closed with only the question up is a Cancel, told as the window closes. `ToldWhenItsSheetGoes` asks the sheet for its parent when a window closes; before, it learned the parent only once the sheet moved to another step.
- **L-M4.** A window closed while the hide, or the look after it, is at work is answered at the end of that work (`answeringOnceItIsOver`), so Deploy stays grey in the section's other windows until the pages have settled. Closed while Finish itself works it is still answered at once: a deploy waits for Finish by itself (`CourseActivity.untilNoUndoMoveMeets`).
- **L-M3.** A page another program saved during the hide is told once the sheet has gone, however the deploy ended. Not when the window closed.
- **L-M1, not built.** A class seen again after Finish or Try Again still ends the deploy in silence. The contract has no sentence that is true there: what the hide said is that the class is hidden, and "The classes you unticked were not hidden. Nothing was changed." says that nothing was changed. The words are the owner's.

## Proof (2026-12-25, this Mac, Debug, four classes)

Run 1: 114 tests, 2 failed, both faults of the new tests. Run 2: 115 tests with 0 failures. Run 3: rows 5, 6, 8, 9 and 11 to 16 of `vm-tools/guest/1068-e-mac-mustfail.json` broken together, each red on its named test. The tests were not run before the product code was in. Rows 1 to 4, 7 and 10, `StoppedChangeAlertTests` and the whole suite are not run, and no built app was driven by hand.

After the review's lows, one locked run: rows 17 and 18 red on their named tests, then `DeployOffersTryAgainTests`, `DeployAsksAboutLaterClassesTests`, `ChangeLeftPartWayTests`, `FrontPageStillShowsTests` and `StoppedChangeAlertTests`, 133 tests with 0 failures. **Two new source tests have never run**: `testTheAssistantsDeployWaitsForTheSameAnswer` and `testAnotherProgramsVersionIsToldHoweverTheDeployEnds` are in `LaterClassesQuestionComesForwardTests`, a second class of the same file, which was not named to any run. What they look for was checked in the source by a script only. Row 19 is not run either.
