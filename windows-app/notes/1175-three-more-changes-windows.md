**Invariant: when Re-date Classes, Roll Over or Get Ready moved the pages and the front page could not follow, the teacher is told which class it still shows and why, and Try Again changes the front page only: on Windows, as the Mac now does.**

# #1175, packet 223-D: the Windows half of rulings 223.4 and 223.5

Written, not built. No Windows machine was used: nothing here has been compiled or run, and no must-fail row has been run.

Contract: `class-planning.json`, `sectionIndexPointer.whenItCannotFollow`. No word was added to it.

## Premise check (dc5646092)

| Where | What it did |
|---|---|
| `UndoActionStep`, after the step | Re-derives the front page and swallows a failure |
| `AssistWorkspace.cs`, `ApplyReDate` | Silent, for Re-date Classes and Roll Over alike |
| `AssistWorkspace.StartOfYear.cs`, `PrepareForStartOfYear` | Silent |
| 222-G's way out, `TheFrontPageAfterTheStep` | There, for a publish and a hide only |

## Microsoft's guidance, read live 2026-12-25

learn.microsoft.com, Windows apps, "Dialog controls":

- "Clearly identify the issue or the user's objective in the first line of the dialog's text." The title names the class.
- "The "do it" action button(s) should appear as the leftmost buttons. The safe, nondestructive action should appear as the rightmost button." Try Again, then Done, as `buttonOrder.windows` has it.
- "CloseButton - Required - Represents the safe, nondestructive action that enables the user to exit the dialog." Done is the close button, so Escape presses it.

## What was built

- **Words:** `FrontPageStillShows.After` also says which of the three it was. It crosses from the server by name, and a name not known is nothing, never a publish.
- **Re-date Classes and Roll Over:** said over the answer from the menu, and under it from an assistant, `roll_over_section` included. What became of the website stays in the answer.
- **Get Ready:** said in the sheet that is open already, as its other stops are. Done closes it, and what Get Ready did is then said.
- **Asked again by an assistant:** the front page is tried before "already". A rollover says the website first. Plans say the title; Get Ready's carries its plan code.
- **An outside assistant's own undo** takes a late front page back with the change it followed.

## The Mac review's findings, built here from the start

| Finding | On Windows |
|---|---|
| M1 | Roll Over from the menu with the dates right already tries a front page that this window left behind, and says it over the website's answer |
| L1 | It is tried after the rollover's step, never before: a refused step leaves the front page as it was |
| L2 | Get Ready's Try Again always writes the front page. A running preview is left running during a folder's rename, a deploy, or while the course is copied, since it could not start again |
| L3 | The window's server hears of a front page that Get Ready was refused, also when it starts later, and of its being put right, by Try Again or by Get Ready itself |

## Where Windows differs from the Mac

- Where every page was declined, so that none moved, nothing is said of the front page: Windows' rule for a publish, kept. The Mac may say it.
- Get Ready's message takes the place of the sheet's list, since Windows shows one dialog at a time. On the Mac it is an alert over the sheet.

## With the owner already (page thirteen, question 5)

Re-date Classes or Get Ready chosen again from the menu after Done says only "already" or "nothing to do", and the front page keeps the older class. His answer for publishing is to be built for these too.

## Set aside, not built

- An outside assistant re-dates onto a new website, and the front page follows only later: its own undo takes the front page back with the website, one undo before the dates.
- Get Ready with the first class hidden: no class to show, so nothing is said (settled).
- After a late front page, an outside re-date or Get Ready builds no preview. Those commands never do.
- What is shown when a read-only front page and another program's version meet, and a "Front page" row in the table of pages: not this piece.

## Help owed

`redate.md`, `roll-over.md` and `start-of-year.md`, as the Mac's note says. None is written: no ruling gives the words.

## Merged

`origin/int/76-seventeenth-window` at 81b943829. One conflict, `AssistWorkspace.cs`, a whole unit published or hidden: the tree's `WhatYouDid` line, then this branch's `recording.IsAbout`. All 26 texts to find of `222-g-win-mustfail.json` are still there once each.

## Tests and proof

- `FrontPageStillShowsTests`: the contract's words and its eight cases for Windows, and the three changes from the menu, from an assistant, after Undo, and for M1 and L1 to L3.
- `StartOfYearLeftPartWayUiTests`: Get Ready with a read-only front page, through Try Again and through Done. Roll Over's and Re-date's message has no window test of its own: it is the dialog that `SectionVerbsUiTests` drives for a publish.
- `vm-tools/guest/223-d-win-proof.json`, with 26 rows in `223-d-win-mustfail.json`; rows 22 and 23 need a window. Rows 11 and 24 to 26 are the review's two lows (W1, W2).
