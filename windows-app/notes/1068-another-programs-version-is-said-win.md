# #1068, packet 224-D: another program's version of a page is said, on Windows (223.7, 223.9, 224.G1 to G3, 225.6)

**Invariant: when another program's change reached a page at the same moment, the teacher is told once, with the page's name and a button that shows it; and when Put Everything Back or Finish kept another program's version of two or more pages, they are said once, in a table, and Show in File Explorer selects them all.** Written, not built: no Windows machine was used, and nothing here has been compiled or run. Started 23:30 on 2026-12-24.

## Premise check

- A button, or Plantoir's own try, already gave another program's version a visible name, and nothing was said of it.
- A recovery and a later change left it under its hidden name.
- One page published or hidden by itself had no title of its own. A race on a step of one FILE was settled; on one PAGE, whose step also writes the section's record, it was not.
- `PageListTable`, `FactsQuestionDialog.Body`, `FolderActions.ShowTogetherInFileExplorer` and `DialogGate.ShowInTurnAsync` were there, and are used.

## What was built

| Contract, `undo.savesOfSeveralPages` | Here |
|---|---|
| `whenAnotherProgramChangedAPage.wording`, `onWindows` | `AnotherProgramChangedAPage` |
| `onePageAlone`, `onePageCases` | `UndoActionStep.SettlesARaceOnItsOnePage`, set by `Apply` and `ApplyWholeUnit`; Publish Class for a Date goes through `Apply` |
| `afterAButton` | `UndoVersionsKept.NameEach` and `Told`; `ChangeLeftPartWay.AnotherProgramsVersion` |
| `severalVersionsKept` (NEW, Windows until 224-C) | `AnotherProgramChangedAPage.TableRows`, `PageListTable` with one column |
| `whenItIsGone` | `AnotherProgramChangedAPage.WhatToShowNow` |
| `asSentences` | `PlantoirTools.Saying` |
| `whenPuttingBackFails.titleCases` (one page), `onWindows` (NEW, 225.6) | `ChangeLeftPartWay.TitleOf`, `RowsOf`, by `UndoLeftPartWay.PagesChanged` |

- **Never left hidden (the review's H1).** Every path that closes the step names the version: a button, a recovery, a later change, a put-back stopped by a page changed by hand. The one exception is the contract's own, for a RECOVERY alone: `couldNotPutBack` (`changeTheKeptOriginal`) keeps the hidden name. A button that closes the change so names the version and tells it. A version another program holds open cannot be named: the change stands, and the next press names it and tells it.
- **Two processes.** The menu's change is made in a server. What is untold is therefore never remembered in one process: the change carries each version's page and SHA (`VersionsSeen`), and a button looks for that content beside the page, whoever named it. What Plantoir itself read or wrote travels too (`PlantoirsOwn`), so its own copy is not said to be another program's.
- **Plantoir's own tries are silent** (`Settle(wish, silently: true)`): while a version is untold they leave the step, or the banner once something else has closed it. A version written during such a try keeps the banner too.
- **The version is asked for first** where a button's answer is read, in `SectionVerbDialog` and `StartOfYearDialog`, with both parts of the review's guard (J1).
- **Where it is said:** a step of the dialog that is open; from the banner and at Deploy a dialog of its own, in its turn. At Deploy the deploy goes on once it is closed.
- **One page raced from a menu:** the message first, then the act's own answer in the same dialog.

## Guidance, read live 2026-12-24

- Microsoft, Dialog controls, General guidelines: "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Show in File Explorer, OK.
- The same: "Clearly identify the issue or the user's objective in the first line of the dialog's text."
- The same, Show the dialog: "There can only be one ContentDialog open per window at a time. Attempting to open two content dialogs will throw an exception."
- The same, DefaultButton: "If the user has placed Keyboard Focus on a control that handles ENTER, the Default Button will not respond to ENTER presses". So Return on the list is passed to OK.

## What the Mac must copy

- `whenAnotherProgramChangedAPage.severalVersionsKept` (224-C): build it and take its `appliesOn` away.
- `whenPuttingBackFails.onWindows` is Windows' alone. Nothing to do.

## Tests to run

`vm-tools/guest/224-d-win-proof.json`; must-fail rows `vm-tools/guest/224-d-win-mustfail.json` (24 and 25, the window rows, not run yet). New: `AnotherProgramChangedAPageTests`, and four window tests in `ChangeLeftPartWayTableUiTests` (for one page alone, a Debug build's server saves another program's content into the page: `<file>.saves` beside the file of `--menu-change-stops-part-way-for-tests`). Changed because the rule changed: `ChangeLeftPartWayTests` (`OnePageByItselfHasNoTitleHere` is gone), `PublishStoppedPartWayTests`, `UndoRecoveryTests`, `UndoRecoveryContractTests` (the changed `recoveryCases` row).

**First build, 2026-12-25 (8ab73d47e on the PC): 705 of 709 passed; must-fail rows 1 to 23 red.** Three tests were wrong, the product was not, and they are corrected (written, not built):

- `QuestionDialogScanTests`: nine messages report a problem, not eight; the ninth is this piece's, rightly without a picture, and it is on the list of steps now.
- `UndoWriterScanTests`: the sixth write in `AssistWorkspace.cs` is `SeamsThatStopPartWay`'s, a Debug build's UI test playing the other program, so it is named with its reason.
- `PlantoirsOwnCopyIsNotAnotherProgramsVersion`: it looked for a hidden copy after the menu's own tries, which take away a copy the list holds. The step is now made without those tries, so the copy is there when the button is pressed.

NOT covered by a window test: the message at Deploy and in Get Ready's dialog; a file gone at the press; Narrator.

## For the owner

- **The banner's title after something else closed the step.** It still says "Only some of…" until its button is pressed, though the pages are all published. The contract has no other words; the Mac does the same.

## Set aside

- Several versions, all gone when Show in File Explorer is pressed: nothing opens and nothing is said.
- One page of two files, one of them gone at the press: the sentence is said and neither file is shown.
- Finish after a second window put everything back, with a version kept: only the version is said, not that nothing was published.
- A RECOVERY that ends `couldNotPutBack` keeps the version hidden until a button of the banner is pressed.
- A version held open as the change closed: the activity record has already said it was kept under its new name.
- A version found by a recovery at launch is named and nobody is told; Plantoir's own copy can be named there too, since that process does not know what the last one read.
- An outside assistant's own put-back that is raced again: named, not told.
- Another program's version of the section's record of dates: named, not told.
- The window closed while a button works: the version is named, not told.
- A restore over the step, or a step dropped from the list unsettled, leaves the version hidden.
- Links to Hidden Pages keeps its own sentence, and a race on its one page is not finished at once.
- Two pages of one name read the same in the table.
- Left from the review: the rows do not give way in a short window from the banner, at Deploy or in Get Ready; a second window's recovery while the first dialog is up may keep an extra copy; an older kept copy of the same content may be the one shown.
