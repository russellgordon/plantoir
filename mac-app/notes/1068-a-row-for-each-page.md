# #1068, packet 224-A: a row for each page (ruling 224.1)

**Invariant: when only some of the pages of Publish Pages or Hide Pages were changed, each page is a row of a table that says what it is now, and no sentence runs their names together.** Contract and Mac. Started 20:35 on 2026-12-24, hard stop 100 minutes.

## Premise check (tree 5e93382ab)

As the packet says. 223-E is in: the names stayed a list until `ChangeLeftPartWay.Row.value`, and the system's alert, which holds only text, joined them. `ListTableMetrics.mostRowsShown` is 20 already.

## Interface (Apple's HIG, read live 2026-12-24)

- Lists and tables, Best practices: "the row-based format is especially well suited to making text easy to scan and read." The ruling's own ground.
- Lists and tables, Content: "Use descriptive column headings in a multicolumn table." Page and Now, as drawn.
- Lists and tables, macOS: "Consider using alternating row colors in a multicolumn table." and "Let people resize columns." Both, from the system's table.
- Sheets, Best practices: "Display only one sheet at a time from the main interface." So it is a step of the sheet the command was asked from, not a sheet over it.
- Sheets, macOS: "Present a sheet in a reasonable default size." The sheet is fitted to the table, and to the plan when that is shown again.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack. Cancel buttons are typically on the leading side of a row or at the bottom of a stack." Not Now, Put Everything Back, Finish, in that order, at the trailing side as drawn. Return is Finish, Escape is Not Now.

"When it provides value, let people click a column heading to sort" (Lists and tables, macOS): not drawn, and the missing pictures' table does not, so not built.

## What was built

- **The table, one view for 224-C too:** `Views/Helpers/PageListTable.swift`, `PageListTable(rows:pageHeading:saysHeading:identifier:)`. Leave `saysHeading` out for a table of names alone. A row (`PageListRow`) is known by its place, never its name.
- **The rows:** `ChangeLeftPartWay.pageRows`, the Finder's order over the whole table. `isSaidInATable` tells a publish or a hide from a change that is counted.
- **The step:** `SectionVerbSheetModel.Stage.leftPartWay`, drawn by `Views/Section/ChangeLeftPartWayStep.swift`: the change's title as the sheet's, the sentence, the table, "Likely cause", the three buttons.
- **The sheet gone without a button** is Not Now, once (`theSheetWentAway`), also when its window closed while a button was at work.
- **Put back elsewhere** (`wasPutBackElsewhere`) stays the ordinary alert with Try Again.
- **The alert** never joins names any more (`paragraphsUnderTheTitle` leaves them out). `Row.value` still does, for an assistant only: follow-up 1 is the owner's.

The counted changes, the banner, an assistant's words and one page alone are not touched.

## What Windows owes (224-B)

`contracts/shared-rules.json`, `undo.savesOfSeveralPages.whenPuttingBackFails`:

| Key | To do on Windows |
|---|---|
| `wording.pageColumn`, `wording.nowColumn` | Two new words. `TheWordsAreTheContracts` is red until they are there (it is red already for 223-E's) |
| `table.columns`, `table.note` | A step of the same dialog: title, sentence, table, Likely cause, Finish, Put Everything Back, Not Now |
| `table.mostRowsShown.windows` (8) | Eight rows and part of the next; the headings stay in view |
| `table.cases` (3) | Run them: the Finder's order over the whole table, a finished hide reads Hidden, two pages of one name |
| `buttons.notNow` | The dialog gone without a button is Not Now |
| `rows.note` | Names joined only for an assistant; `pageListCases` stay for that |

## For the owner

- **On the smallest screen, a long unit's sheet is tall.** See "Tests" for its height with 20 rows, which is what was drawn. The app's other lists are kept to 620 points, for a 13-inch MacBook Air set to Larger Text.

## Set aside

- Two pages of one name in different folders are two rows that read the same.
- A page changed by hand while the table is up: its row says what it was when the table came.
- The course is deployed from elsewhere while the table is up: Put Everything Back and Finish do nothing and the table comes again (as the alert did). The banner's two are grey then.
- A change that is counted, whose window closes while its alert is up or a button is at work: no banner, as before this packet.
- The section's front page is a row, "Front page" (follow-up 2 is with the owner).

## Tests

