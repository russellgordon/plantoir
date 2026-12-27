# #1068, packet 224-C: every kept page is shown (ruling 224.G1)

**Invariant: when Put Everything Back or Finish kept another program's version of two or more pages, they are said once, in a table, and Show in Finder selects them all.** Contract and Mac. Branch from `origin/int/76-seventeenth-window` 81b943829, 2026-12-25.

## Premise check

It holds. The contract had the title, the sentence, the column and one case (`undo.savesOfSeveralPages.whenAnotherProgramChangedAPage.severalVersionsKept`), marked Windows only and "the Mac's half is owed". Windows builds it (`AnotherProgramChangedAPage.TableRows`). On the Mac `AnotherProgramChangedAPage(keptAfterAButton:)` was nil unless exactly one version was kept, so nothing was said. `PageListTable` was there with its second column optional, for this.

## Interface (Apple's HIG, read live 2026-12-25)

- Lists and tables, Best practices: "the row-based format is especially well suited to making text easy to scan and read." The ruling's own ground.
- Lists and tables, Content: "If you don’t include a column heading in a single-column table view, use a label or a header to help people understand the context." It has the ruled heading, Also kept.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." So it is the next step of the sheet the button was in; from the banner, where no sheet is open, it is one of its own.
- Sheets, macOS: "Present a sheet in a reasonable default size." The sheet is fitted to the table.

## What was built

| Where the button is | What is shown |
|---|---|
| Publish Pages, Hide Pages and the Section menu's other sheets, the question at Deploy too | `SectionVerbSheetModel.Stage.versionsKept` |
| Get Ready for the Start of the Year | `StartOfYearSheetModel.Stage.versionsKept` |
| The section's banner | `VersionsKeptSheet`, over the window |

- All three draw one step and one pair of buttons (`Views/Section/VersionsKeptSheet.swift`): Show in Finder, then OK, the default. Either closes the sheet.
- The count is of pages. The rows are the kept files' own names, " 2" included, without ".md", in the Finder's order.
- Show in Finder selects the versions still there. One that has gone is left out with nothing said, as the contract has it.
- Plantoir's own try behind the banner still says nothing.

## What Windows owes

Nothing to build. The contract case lost its `appliesOn`, and its `note` changed; the words and the case did not. By reading, no test in `windows-app/` reads that mark, so no Windows line changes and none was edited.

## Readings taken

- The table shows sixteen rows, then scrolls, not the 20 under the drawing: it is 224-A's table, whose limit keeps the buttons on the smallest screen.
- Two versions of ONE page are 223.9's message with two Also kept rows, as on Windows. Before, the Mac said nothing.

## Help owed

The sweep of tree sixteen (L4) asks for an entry under "If it does not work" in `help/pages/publish-pages.md` for another program's change, once this is in. Not written here.

## Set aside

- Every version gone when Show in Finder is pressed: nothing opens, and there are no words (follow-up 7 of the 224 work file).
- Two pages of one name in different folders are two rows that read the same.
- The window closed while a button is at work: the versions have their names, and nobody is told (as for one page).
- Another sheet opened while the banner's button is at work: not tried.

## Tests

- **Red first:** with the old rule put back (nil for more than one version), the new tests in `AnotherProgramChangedAPageTests` and `StartOfYearLeftPartWayTests` failed: 31 tests, 7 failures.
- **Green:** `AnotherProgramChangedAPageTests`, `ChangeLeftPartWayTests`, `StartOfYearLeftPartWayTests`, `SheetTitleScanTests`, `UndoKeptCopiesTests`, `UndoKeptPageUnderAVisibleNameTests`: 109 tests, 0 failures, on the main Mac.
- **Must-fail rows:** `vm-tools/guest/224-c-mustfail.json`, 11 run, 11 red.
- That the banner picks the sheet for several pages and the alert for one is held by reading the view's source (row 5), not by pressing the banner; the sheet itself is shown for real.
- Heights measured: 246 points with 2 rows, 582 with 24 (limit 620).
- NOT measured: the whole suite, macOS 15, VoiceOver, and the look on the screen. **No picture:** the unit test host keeps every window off the displays, so `plantoir-shot.sh` had nothing to take, and the app itself was not run to this state.
