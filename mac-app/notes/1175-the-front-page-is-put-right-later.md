**Invariant: a front page left refused, by Done or by an assistant, is changed at the section's next preview or deploy, a scheduled one included, with nothing said, and only while it still shows the class it was refused with.**

# #1175, piece F, Mac: the front page is put right later (rulings 227.5, 230.1 and 230.2)

What it does and where is in `documentation/09-mac-app.md` ("A front page a change could not write is put right later"). No word is new and nothing on screen changed, so no design was made.

## Decisions

- **The record's `version` is the number 1**, as in every other record this app writes; it is never read. Read back whatever the spacing, line ends or type of `version`.
- **Rebuild Preview counts as a preview the teacher asked for**, from the menu and from an assistant. The rebuild that follows a change does not.
- **Preview Again is pressed by the teacher**, after a repair and in Course Settings, so the front page is put right there too, once the old preview has stopped. Make the Map on the Coverage tab changes nothing: the ruling names previews and deploys.
- **A record that names no class is removed**; one that cannot be read just now is kept.
- **Nothing is written for a course kept for reference**, at Done either: such a course is never written, whatever asks.
- **A front page that cannot be read is still remembered**, since it tells nothing.
- **Cancel at Deploy** takes back a hide of which nothing was remembered, so what an earlier change left behind stays remembered (`judged: .takingBack`).
- **A conversation or window forgets with the course.** Once the course no longer remembers it, being asked again does not move a class the teacher has put back since.
- **An outside assistant's undo** is not on the Undo list, so its runner counts the changes made before the refused one, and forgets, or takes the front page back, only for that one.
- `RollOverLastStep` is unchanged: it names the records a rollover sets aside, and the contract does not have this one set aside.

## Set aside

- Undo, then Redo, of the change while the front page is still locked: it is not remembered again.
- Plantoir quit while the message is up: neither Done nor closed, so nothing is remembered from the menu.
- No published class, or no front page file: the Mac forgets, Windows keeps (review ML2, not built).
- The window closes while the change is still being made, and the front page is then refused: no message came up, so nothing is remembered.

## After the review (ML1, ML3): written, not built

- The sheet gone with its message up remembers the front page, from the menus and Get Ready. Not the message that holds a deploy: that is its Cancel. To run: `FrontPageStillShowsTests`, `ChangeLeftPartWayTests`, `DeployOffersTryAgainTests`, `StartOfYearTests`, `StartOfYearLeftPartWayTests`, `StoppedChangeAlertTests`, `SectionVerbsTests`, `SheetConventionScanTests`, `SheetTitleScanTests`.
- Row 23 takes the call out of `deployAndWait`; rows 24 to 26 are for the sheet.

## Tests

- **Red**, the tests with the code left out (stubs): 21 failed, in seven classes. Two of them also failed for a fault of their own (no settings file; `/private/var` against `/var`), put right after.
- **Green**, with piece E's mends merged: sixteen classes, 466 tests, 1 skipped, 1 failure, which was `testItIsPutRightOnlyWhereTheTeacherPreviewsOrDeploys` counting a third `if !afterAChange` that was there already. Then that class and nine others, which read the views this piece touched: 196 tests, 0 failures.
- Rows that must fail: `vm-tools/guest/1175-f-mac-mustfail.json` (22), each found exactly once and NOT run.
- NOT measured: a real scheduled run, macOS 15.
