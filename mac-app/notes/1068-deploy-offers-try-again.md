# #1068, packet 225-K: Deploy offers Try Again (rulings 225.10 and 226.1)

Started 00:05, 2026-12-25, hard stop 02:05. Branch from `origin/issue/1068-another-programs-version-is-said` a203f1618 (223-F with 224-A).

**Invariant: when a class unticked at Deploy could not be hidden, the deploy waits: Try Again hides the same classes and goes on with the deploy, and Cancel ends both with nothing hidden and nothing deployed.** And: nothing said at Deploy says "ticked" of a class the teacher unticked.

## What Windows builds (225-L), from this branch's contract commit

`contracts/shared-rules.json`:

| Key | To do on Windows |
|---|---|
| `classesDatedLater.answers` | The stop's own message (backup, page, another change) with Try Again and Cancel in place of the dialog with Done, in a loop round the hide. The same classes each time. The ticked ones are recorded as kept only after the hide has worked, and never after Cancel. One activity line, at the last answer |
| `classesDatedLater.theDayAsked` | Whether the classes are hidden afterwards is judged by the day the question was put |
| `undo.savesOfSeveralPages.wording.classesYouUnticked` | "The {nouns} you unticked", which `severalHidden` makes "The classes you unticked were not hidden." |
| `undo.savesOfSeveralPages.whatCases` (5 new, `from` is `deploy`, `noun` when a club) | What the title names at Deploy. A whole unit and one class are named as before |
| `undo.savesOfSeveralPages.anotherChange.cases` (1 new) | "The classes you unticked could not be hidden because …" |
| `undo.savesOfSeveralPages.whenPuttingBackFails.wording.onlySomeUntickedHidden` | "Only some of the {nouns} you unticked were hidden." |
| `….whenPuttingBackFails.titleCases` (5 new, `untickedAtDeploy`) | The table's title at Deploy; the banner's too |

Red on Windows until 225-L: `SaveThatStoppedTests` (the wording's keys, `whatCases`) and `ChangeLeftPartWayTests` (the wording's keys, `titleCases`). Hide Pages keeps "ticked" on both.

## What the Mac does

Before: a hide that stopped at Deploy cancelled the deploy at once, and the sheet said so with Done. Now the question stays, with its ticks, under the system's alert (Cancel, Try Again), and the deploy (the window's or the in-app assistant's) has no answer yet. `LaterClassesAtDeployAnswer.swift` holds all of it, on the sheet's model; `SectionDetailVerbs.swift` keeps the window's few lines.

- One answer, once: `letTheDeployGoAhead()` or `cancelTheDeploy()`. They alone keep the ticked classes and write the activity line. The window closing under the alert is a Cancel.
- Try Again sends the places unticked in the question, never a list worked out again; `dayAsked` judges what still shows.
- `previewFollowsAChange` and `hidesWhatWasUntickedAtDeploy` go back at every way out of the hide.
- A hide left part way is not tried again here: 224-A's table, the deploy cancelled, with 226.1's title.
- Two small spots in `ChangeLeftPartWay.swift` were needed (the wording's key and the hidden title). `rows`, `list(of:)` and `pageRows`, 225-H's, are untouched.

HIG, read live 2026-12-25. Alerts: "Always use the title "Cancel" for a button that cancels an alert's action."; "Always place the default button on the trailing side of a row or at the top of a stack."; "As much as possible, describe what happened, the context in which it happened, and why." Sheets: "Display only one sheet at a time from the main interface."

## Tests

`DeployOffersTryAgainTests` (new: real sheet, the menu's real runner, real pages). `SaveThatStoppedTests`, `ChangeLeftPartWayTests` (contract cases), `DeployAsksAboutLaterClassesTests` (the window's lines), `ClubNounTests` (the count moved file). `ChangeLeftPartWayTests.testTheAnswerAtDeployShowsTheTable` read the old code's text and is gone; `testOnlySomeHiddenSaysTheClassesUnticked` runs it. Must-fail rows: `vm-tools/guest/225-k-mustfail.json` (15).

Run on 2026-12-25, this Mac, Debug, 01:19 to 01:38: red first with seven of the rows applied at once (9 of 80 failed), then 389 tests in 25 classes with 0 failures, then the 15 rows one at a time, each red on its named test. The whole suite was not run, and no built app was driven by hand.

## For the owner

1. One class unticked, with a page only it links to, left part way: "Plantoir could not finish hiding “Unit 3, Day 1”." over the table of both (settled by 226.1; see the fix round).
2. Another change still being made: "The classes you unticked could not be hidden because another change to ICS3U is still being made." is the ruled words in the existing template.
3. After a deploy, the keeping of the ticked classes is now the newer of the two steps on Edit > Undo, the hide the older. It was the other way round.

## Set aside

- A class unticked, then renamed or changed by hand before Try Again.
- A front page that could not follow the hide, at Deploy.

## Fix round, 2026-12-25 (`2026-12-25-review-225-k.md`)

- M1: one class unticked never reads "Only some of the classes you unticked were hidden." (226.1); it is named with 224.G3's title, over the same table. One title case, `saidForNote` and `saidFor.hidden` changed in the contract.
- M2: `help/pages/later-classes.md` says Try Again and Cancel, and that Undo takes back Keep Later Classes before the hide.
- L1: "put back elsewhere" at Deploy: Try Again hides the same classes again, called unticked, and no deploy follows (`hideAgainWithTheDeployOver`). Windows does the same.
- L2: `testTheKeepingIsAboveTheHideOnTheUndoList`. L3: `showInTheTable` cancels through `cancelTheDeploy()`.
- J1, the join with 223-H, is not here.
