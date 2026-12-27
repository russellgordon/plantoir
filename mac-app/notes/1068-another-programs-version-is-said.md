# #1068, packet 223-F: another program's version is said (rulings 223.7, 223.9, 224.G2, 224.G3)

Started 20:23, 2026-12-24, hard stop 22:13. Branch from `origin/int/74-fifteenth-window` 5e93382ab (223-E is in); the tree merged in again at b024d5292 (223-A and 223-G).

**Invariant: when another program's change reached a page at the same moment, the teacher is told once, with the page's name and a button that shows it.**

## Premise check

- 223-E is in: `ChangeLeftPartWay.title(of:)` was nil for one page, which said "Only part of …" with a hidden file's name, and Done.
- **The front page is never a file of the step**, as the packet feared: it is a `recompute` op, and the command repoints it afterwards. What does make a step of one page two files is the section's own record of dates, which Publish Class for a Date writes with it. So pages are counted, not files.
- **Plantoir's own try behind the banner did not look at `mayPutBackSilently`**, as the packet says it does. It put everything back, and gave the other program's version its visible name with nothing said. Now it leaves such a change to the buttons, looking again at each try.
- 224-A (the table) is joined in here (d86aed9ef). In `SectionVerbSheetModel.settle` another program's version is asked for FIRST: a change that a button has settled still has its page rows, and would be the table again.

## Interface (Apple's HIG, read live 2026-12-24)

- Alerts, Best practices: "Avoid using an alert merely to provide information. People don’t appreciate an interruption from an alert that’s informative, but not actionable." Each has a button that shows the page.
- Alerts, Content: "As much as possible, describe what happened, the context in which it happened, and why." The titles, with the page's name; the likely cause.
- Alerts, Content: "Include informative text only if it adds value." No sentence after a button (223.9), and no Also kept with nothing kept.
- Alerts, Buttons: "In informational alerts only, you can use “OK” for acceptance". "Always place the default button on the trailing side of a row or at the top of a stack." OK is the default, as in the front page's own alert.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." The message is an alert over the sheet, never a second sheet.

## What was built

| Ruling | When | What |
|---|---|---|
| 223.7, 224.G2 | A publish or a hide changes one page and another program saved it as it went in | The step is finished at once and is one step of Undo. The command answers as made; the message is over its sheet, which keeps its answer |
| 224.G3 | One page, not finished and not put back, no other program there | "Plantoir could not finish publishing “…”.", with 25b's sentence and three buttons, and the banner |
| 223.9 | Put Everything Back or Finish worked, in the alert (every change, Get Ready included) or on the banner | "Another program changed “…” at the same moment." with Also kept; OK closes the sheet |

- An assistant reads the same facts after its answer, in the window and from another app. The answer behind the menu's alert does not repeat them.
- At Deploy, a class hidden by itself: the message is over the question, before the front page's (since `1175-three-ruled-mends.md`; it was on the window once the sheet had gone). If it was left part way, the section's banner now has the buttons; that sheet has none.
- LOW 5 of 223-E's review is taken (a hidden file beside one of two pages of one file name is still there).

`UndoLeftPartWay` (`settle`, `settleARaceOnItsOnePage`, `pagesChanged`), `JournaledStep.makeOffTheMainActorSettlingARaceOnOnePage`, `AnotherProgramChangedAPage`, `ChangeLeftPartWay`, `StoppedChangeAlert`.

## After the review (the fix round, 2026-12-24)

**Invariant: another program's version of a page is never left in a hidden file with nothing said: on every path that closes the step it gets its visible name, and the teacher is told once.**

| What closes the step | The version | Who tells the teacher |
|---|---|---|
| Put Everything Back or Finish | Named | That button |
| A second window opens the folder | Named | The banner stays; its button |
| The same pages published or hidden again, all of them or only that page | Named | The banner stays; its button |
| A page changed by hand meanwhile, so the put-back stops | Named | The banner stays; its button |
| Another program writes again during Plantoir's own try | Named | The banner stays; its button |
| The next launch | Named | Nobody (see "For the owner") |

- `UndoVersionsKept` (`Models/Undo/UndoLeftPartWay.swift`): `nameEach`, called by `UndoRecovery.settle` and, for a later change, by `UndoRestoreSetAside.setAside`. What is named and not yet told is held by its step in memory, and `settle` hands it to the next button. Plantoir's own try answers nil while something is held, so the packet's trap stands: it shows no message.
- What Plantoir itself read or wrote (`isPlantoirsOwn`) is not such a version.
- After the sheet at Deploy, the message is alone on the window: what else waits is shown once it has gone (review L3; no test covers it).
- Review L1 (one class hidden at Deploy, its drive gone) is settled by 224-A: the deploy is cancelled and the banner has the buttons.

## What Windows owes (224-D)

224-D must also:

1. **Take the fix above.** `banner.note`, `buttons.anotherProgramsVersion`, `afterAButton` and `undo.rule.recovery` say it. The `recoveryCases` row "a step whose first page was edited in place by another program…" has changed for both computers: `keptVisibleAs` and `keptPageLines` in place of `keptOriginalsBeside`; it is red on Windows (`UndoRecoveryContractTests`) until then.
2. **Remove `ChangeLeftPartWayTests.OnePageByItselfHasNoTitleHere`**: 224.G3 gives that page a title, and it would go on passing.
3. **Ask for another program's version first** where 224-B's table is shown again after a button.


`contracts/shared-rules.json`, `undo.savesOfSeveralPages`:

| Key | Mac | To do on Windows |
|---|---|---|
| `whenAnotherProgramChangedAPage.wording`, `onWindows` | `AnotherProgramChangedAPage.Wording` | The words, with Show in File Explorer first and OK last and the default; OneDrive's cause from `class-planning.json` `keptOnWindows.likelyCauseValue` |
| `onePageAlone`, `onePageCases` (4) | `UndoLeftPartWay.anotherProgramWrote`, `settleARaceOnItsOnePage` | Count pages, not files. Finish the step at once, before the act answers. Run the cases |
| `afterAButton` | `ChangesLeftPartWay.settle` | Said by both buttons, in the dialog and on the banner; one version only (two or more is 224.G1) |
| `asSentences` there | `AssistToolOutcome.telling` | After the assistant's answer |
| `whenPuttingBackFails.wording`: `couldNotFinishPublishing`, `couldNotFinishHiding`, `driveDisconnected` | `ChangeLeftPartWay.Wording` | Key by key |
| `titleCases`, nine new (`pagesChanged`, `fromASheet`) | `ChangeLeftPartWay.title(of:noun:pagesChanged:)` | The pages changed decide. Run the cases |
| `rows.note`, last sentence | `rows(of:standing:isOnePageAlone:anotherProgramWrote:)` | One page alone has its likely cause and no other row |
| `banner.note` | `settle(_:silently:)` | The app's own try leaves the change alone while another program's version is beside a page |
| `problemMessages.messages`, two new rows | `ProblemMessage` | `QuestionDialogScanTests` lists them |

`undo.rule.aRaceOnOneFileActs` is unchanged: a publish does not settle its race there, since that rule counts files.

**Red on Windows until 224-D, by reading:** `ChangeLeftPartWayTests` (its words and its title cases: 223-G knows the sixteen before these nine), `QuestionDialogScanTests` (two messages with no dialog).

## Readings taken

- Show in Finder, when a page was published and a version kept, selects both, side by side. After a button it selects the version kept.
- When another program wrote into the page and the step cannot be finished either, the title is 224.G3's and the cause is the unit's, "The drive was disconnected, or another program changed a page": the drive alone would be untrue.
- One class asked for, with a page it links to, left part way: 223.6's title, "Only some of the pages you ticked were published."
- A unit of which one page was left to publish: that page's message.

## For the owner

- After Not Now, if Plantoir is quit and opened again, the page is put back and the other program's version is beside it under its visible name, "Unit 3, Day 1 (kept by Undo)", with nothing said. Should the teacher also be told at that launch? Not decided here; behaviour at launch is as the rulings have it.
- When something else has closed the step, the banner stays so that its button can tell of the version, and still reads "Only some of Unit 1 was published.", though that is over. No ruled words say anything else.

## Set aside

- Finish pressed after a second window put everything back, with a version kept: the version is told, and not that nothing was published.
- The window is closed while a button is at work: the version has its name, and nobody is there to be told.
- An outside assistant's change, whose own list goes with it, put back at once while another program writes again: named, not told.
- A restore of the course from a backup while the banner stands: what is hidden beside the pages is left as a restore leaves it.

- More than one version kept after a button: nothing is said until 224-C (ruling 224.G1).
- Another program's version of a file that is no page (the section's record of dates): it gets its visible name, and nothing is said; the ruled title names a page.
- Both programs write the page again while a button is at work.

## Tests

`AnotherProgramChangedAPageTests` is new (15 tests, at every `onePageCases`, words key by key, the act through the menu, an assistant in the window and in another app, both buttons in the alert and on the banner, and Plantoir's own try); `ChangeLeftPartWayTests` (26) runs the 25 title cases.

- First run of those two: 41 tests, 7 assertion failures, all in the new class. One was a real fault: the version kept was matched to its page by file address, which differed, so the Also kept row was missing and Show in Finder selected the page alone. It is now matched by its place in the working folder. The other was the test's own page, which was no linked page.
- After that: those two and the 14 classes nearest to what was touched, 294 tests, 0 failures. Then the assistant's own (`AssistToolRunnerTests`, `AssistScenarioTests`): 154 tests, 0 failures.
- With the tree merged in again: all of those, 223-A's two classes, `RollOverFromTheMenuSafetyTests` and `DataRaceOptOutTripwireTests`, 463 tests, 0 failures.
- **After the review**, with 224-A and the tree (11d788380) joined in, on the main Mac: 598 tests in 28 classes, 0 failures. The new tests were not seen red here before the fix (the lock was not to be had); the reviewer saw the two they come from red.
- **Must-fail rows**, `vm-tools/guest/223-f-mustfail.json`: 11, 10, 5, 1, 2 and 6 run, all red for their own reason. **Row 7 stayed green:** `testAClassWithALinkedPageIsTwoPages` races only one of the two pages, probably the one the step names second. A test that races each in turn is written and not run: `vm-tools/guest/223-f-fix-row7-test.patch`.
- **Owed:** row 7 with that patch, rows 13, 3, 4, 8, 9, 12 and 14 to 17, and the seven new ones for this round, 18 to 24, in `vm-tools/guest/223-f-fix-mustfail.json` (18 to 20 are H1, 22 is the join with 224-A). None of those has been run.
- `testPlantoirsOwnTryKeepsNothingUnsaid` waits 300 ms on purpose, as `ChangeLeftPartWayTests` does: some fifteen tries are made in it, and none may act.
- Not measured: the whole suite, and the alerts and banner by eye (no picture was taken).
