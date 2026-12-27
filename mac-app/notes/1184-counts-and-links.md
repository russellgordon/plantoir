# #1184, piece A: counts for an assistant, and the table in Links to Hidden Pages (rulings 225.8, 225.G2, 227.8)

**Invariant: when only some pages of a publish or a hide are done, an assistant counts them and never names them or the front page, and Links to Hidden Pages shows the teacher the same table with the same three buttons.** Mac only. Started 09:15 on 2026-12-25, hard stop 12:05. Base 3dd9e46eb.

## Premise check

- The contract has every word (`undo.savesOfSeveralPages.whenPuttingBackFails`). No "Front page" row was ever built, so none is taken out.
- `ChangeLeftPartWay.Row` joined the names for an assistant, and Links to Hidden Pages said `publishStoppedPartWay` over Done alone.

## Interface (Apple's HIG, read live 2026-12-25)

- Sheets, Best practices: "Display only one sheet at a time from the main interface." So the table is a step of the sheet itself.
- Alerts, Content: "In all platforms, alerts display a title, optional informative text, and up to three buttons." One page alone is the alert, as in Publish Pages.
- Alerts, Buttons: "Always place the default button on the trailing side of a row or at the top of a stack." Finish; Escape is Not Now.
- Lists and tables, Best practices: "the row-based format is especially well suited to making text easy to scan and read."

## What was built

- **H.** `ChangeLeftPartWay.rows` counts for every change; `pageRows` is worked out from the step, not from the rows. `list(of:)` and `Says.pages` are gone. The counts are not said beside the table (`paragraphsUnderTheTitle`).
- **N.** `LinksChecklistPublisher.Result.leftPartWay`; the sheet's stages `leftPartWay`, `settling`, `versionsKept`; the step, the buttons and `ToldWhenItsSheetGoes` are Publish Pages' own.
- The pages a ticked class brings are rows too. The file that holds the answer is part of the step and is no row.
- While a button works the table stays and its three buttons are greyed, a small wheel beside them, as this sheet does for Publish: it does not shrink and grow. Escape cannot close it meanwhile (`interactiveDismissDisabled`): with Not Now greyed, SwiftUI closed the sheet by itself.
- The section reads its line about hidden pages again when its banner comes or goes (`ChangeLeftPartWayNoticeView`): put back, the line returns; finished, it goes, also when Plantoir's own try did it.
- When the step cannot be found again, the title alone (`saidForNote`).
- **The trail (review, M1).** Finish publishes the pages, so it writes the lines an unstopped Publish writes: "published pages that links led to", "left pages hidden that links lead to" when some were left, and "page settings left as they were". `linesOnceMade` makes them for both. The change carries them (`linesOnceFinished`), and `ChangesLeftPartWay.settle` writes them once Finish has worked, so the table, the one-page alert and the banner are one route. None for Put Everything Back, a button that did not work, or pages put back elsewhere.
- Help: `links-checklist.md`, "If it does not work", says what a publish that stopped part way looks like.

## What Windows must copy (piece B)

- No name and no front page in the sentences; `asSentences.cases` 1 to 4. A hide says Hidden first. One page alone: the cause, no count.
- The table in the same dialog, with the ticked title, the pages a ticked class brings as rows, and Finish, Put Everything Back, Not Now. The dialog gone without a button is Not Now.
- The answer is one of the step's files: the band's line is read again when the banner goes, whoever settled it.
- **The trail:** when Finish has worked (dialog, one-page message or banner), the same lines an unstopped Publish writes, once, with its counts and places; also when another program's version was kept. None after Put Everything Back or when the pages were put back elsewhere.
- `linksChecklist.offeredWhen.whenItIsRead` has the new moment: the band's line is read again when the banner of a change left part way comes and when it goes.
- After both halves, `linksChecklist.wording.pagesYouTicked` is said nowhere: it left the contract with the Windows half.

## Set aside

- One page alone published from Links to Hidden Pages while another program saves it: the message with three buttons comes, where Publish Pages finishes it at once and says "Another change reached …" (`onePageAlone`).

## Guards, not proof

`testOnePageAloneIsNotCounted`, and the paragraphs asserted in `testTheTableIsTheContracts`, would pass without the change: they hold what was right already.
