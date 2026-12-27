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
- **The sheet gone without a button** is Not Now, once (`theSheetWentAway`), also when its window closed while a button was at work. It is told by AppKit's own events, the sheet ended or its parent window closing (`ToldWhenItsSheetGoes`): in the test host `onDisappear` alone was told of neither within five seconds.
- **Put back elsewhere** (`wasPutBackElsewhere`) stays the ordinary alert with Try Again.
- **The alert** never joins names any more (`paragraphsUnderTheTitle` leaves them out). `Row.value` still does, for an assistant only: follow-up 1 is the owner's.

- **Sixteen rows, then it scrolls** (`PageListTable.mostRowsShown`; review M2).
- **At Deploy** (review M1): the hide of the classes unticked there shows the same table when it is left part way, and the deploy is cancelled. Touched in `SectionDetailVerbs.answerAtDeploy`, which 223-F edits too: `stillShowing` starts as `outcome.leftPartWay != nil`, and three lines before `model.body = outcome.summary` show the table and return. Nothing else there. `showInTheTable` answers the deploy.

The counted changes, the banner, an assistant's words and one page alone are not touched.

## What Windows owes (224-B)

`contracts/shared-rules.json`, `undo.savesOfSeveralPages.whenPuttingBackFails`:

| Key | To do on Windows |
|---|---|
| `wording.pageColumn`, `wording.nowColumn` | Two new words. `TheWordsAreTheContracts` is red until they are there |
| `table.columns`, `table.note` | A step of the same dialog: title, sentence, table, Likely cause, Finish, Put Everything Back, Not Now |
| `table.mostRowsShown.windows` (8; the Mac's is 16, and is not Windows') | Eight rows and part of the next; the headings stay in view |
| `table.cases` (3) | Run them: the Finder's order over the whole table, a finished hide reads Hidden, two pages of one name |
| `table.note`, at Deploy | The hide of the classes unticked at Deploy, left part way, is the table too, and the deploy is cancelled |
| `buttons.notNow` | The dialog gone without a button is Not Now |
| `rows.note` | Names joined only for an assistant; `pageListCases` stay for that |

## For the owner

- **To tell:** on a Mac the table shows 16 rows before it scrolls, not the 20 written under the drawing, so that the buttons stay on the smallest screen (697 points with 20; 601 with 16; the app's limit is 620).
- **At Deploy the title may read wrongly.** The classes hidden there are the ones the teacher UNticked, and the title is "Only some of the pages you ticked were hidden." The words are the ruled ones, and no ruling gives others for Deploy.

## Set aside

- Two pages of one name in different folders are two rows that read the same.
- A page changed by hand while the table is up: its row says what it was when the table came.
- The course is deployed from elsewhere while the table is up: Put Everything Back and Finish do nothing and the table comes again (as the alert did). The banner's two are grey then.
- A change that is counted, whose window closes while its alert is up or a button is at work: no banner, as before this packet. (Since then it has one, Get Ready excepted: `1068-one-class-alone-at-deploy.md`.)
- The question about later classes at Deploy counts on `onDisappear` to be a Cancel when its window closes (`SectionVerbSheet`). In the test host `onDisappear` was not told, so the deploy may be left waiting. Older than this packet, not looked into.
- At Deploy, put back by another window while the table is up: the ordinary alert comes, and its Try Again only closes the sheet. The deploy was cancelled already.
- The section's front page is a row, "Front page" (follow-up 2 is with the owner).

## Tests

`ChangeLeftPartWayTests`: nine new, four changed. Five tests seen red before the change (`w224a-red2`: the words, the message, and three of the sheet), each for its own reason. The rest came with the code and were not seen red: their rows that must fail are in `vm-tools/guest/224-a-mustfail.json` (13).

After the review: three tests seen red, then green (`testAHideAtDeployLeftPartWayIsTheTableAndNothingIsDeployed`, `testTheAnswerAtDeployShowsTheTable`, `testTheTableShowsSixteenRowsAndTheSheetComesBackToItsSize`). The review ran the eleven rows that must fail, all red; row 7 is rewritten for sixteen rows and two are new, and those three are not run. Heights measured: 337 points with 5 rows, 601 with 16, 17 and 40.

Last run, after the review, on the main Mac: 215 tests in ten classes, 0 failures. Before it (`w224a-g5`, second Mac, with the tree b024d5292 merged in): 231 tests in twelve classes, 0 failures.

NOT measured: a drive really taken out, macOS 15, VoiceOver, and the look on the screen: no picture was taken.
