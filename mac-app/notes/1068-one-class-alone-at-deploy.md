**Invariant: one class alone left part way at Deploy is told on the Mac in the question's own sheet, with the same three buttons doing the same three things, as several classes are and as Windows does.**

# #1068: one class alone, unticked at Deploy, left part way (ruling 224.G3)

Mac only; Windows has it already (`SectionVerbDialog.ShowTheHideLeftPartWay`). Branch from `origin/join/int76-front-page-and-try-again` 71db6202b, 2026-12-25.

## Premise

The Help reviewer was right (`2026-12-25-review-help-deploy.md`). The sheet showed plain text and Done, and only the section's banner had buttons. No ruling gives the Mac that. 224.G3 gives one page alone three buttons on both platforms, 226.1 names the class at Deploy, and the contract says a hide left part way at Deploy is `undo.savesOfSeveralPages.whenPuttingBackFails` (`classesDatedLater.answers`).

**The form.** The contract puts one page alone in the system's alert over the sheet on a Mac (`whenPuttingBackFails.note`); only two or more pages are a table in the sheet itself. So this is the alert Hide Pages… has, over the question. No contract word changed.

## What a teacher sees

"Plantoir could not finish hiding “Unit 3, Day 1”.", "Plantoir can put everything back as it was, or finish the job.", "Likely cause: The drive was disconnected", and Finish (Return), Put Everything Back, Not Now (Escape). The deploy is cancelled, as before (since ruling 228.2 it waits, and Finish goes on with it: `1068-the-deploy-waits.md`).

- Finish hides the class: one change on Edit > Undo. Nothing is deployed.
- Put Everything Back leaves it published, with nothing to undo.
- Not Now closes the sheet and the section's banner stands. The banner is no longer up behind the message.

## Code

`showThatItIsLeftPartWay` (`ChangeLeftPartWayStep.swift`) chooses the table or the alert, for the Section menu's sheets and for Deploy. `hideTheUntickedClasses` hands every hide left part way to `show(finished:)`.

The sheet's window closing under the alert, or while the change was at work, is now Not Now, as it was for the table (`buttons.notNow`). Deploy had that already, by putting up the banner at once, and would have lost it. The other alerts of this sheet (Hide Pages… for one page, Make Room…) gain it: before, nothing said the change any more. That was set aside in `1068-a-row-for-each-page.md`; by reading, a teacher does not reach it. Get Ready has its own model and does not have it.

HIG, read live 2026-12-25. Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack." Alerts, Content: "In all platforms, alerts display a title, optional informative text, and up to three buttons." Sheets: "Display only one sheet at a time from the main interface." Finish is the default (224.G3), and the alert is the system's own, over the sheet (rulings 219.1 and 221.1).

## Help: `later-classes.md`

True on both platforms now, so it may say: when one class alone was to be hidden there is no table; Plantoir gives the likely cause, with the same three buttons as the table, Finish, Put Everything Back and Not Now. The line on `help/deploy-front-page-and-try-again` that names only two of them stays true, and can gain Not Now. "While the table is open", of another window putting the classes back, holds for one class too.

## Tests

Five new tests in `DeployOffersTryAgainTests` (the real sheet and alert, the menu's real runner, real pages). `StartOfYearLeftPartWayTests.Door.theDriveGoes` is `AnotherProgramChangedAPageTests`' own door, moved so both use it. Must-fail rows: `vm-tools/guest/one-class-alone-mustfail.json` (6).

Run on 2026-12-25, this Mac, Debug, 04:13 to 04:25. Red first, with the product code of 71db6202b: 4 of the 5 failed. The fifth, the window closed while the class was being hidden, passed there: it guards what Deploy had already, and row 4 turns it red. Then 127 tests in 7 classes with 0 failures, then the 6 rows one at a time, each red on its named test. The whole suite was not run, and no built app was driven by hand.

## Set aside

- Finish pressed when the page itself is written but what it held before still cannot be read: the class is hidden, and the teacher is told that another program's version was kept, which is not so. Met while writing the tests; the code is older than this branch and the same for Hide Pages….
