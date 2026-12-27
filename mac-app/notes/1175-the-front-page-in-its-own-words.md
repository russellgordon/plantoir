# #1175, piece D: the front page in its own words (rulings 227.1, 227.3 and 227.4)

**Invariant: Plantoir says of the front page exactly what it would change, or what it has just changed, and names the one page published.**

Contract: `class-planning.json`, `sectionIndexPointer.whenItCannotFollow` (`sentences.onePublished`, `askedAgain`). The words are in `FrontPageStillShows.Wording`, pinned to their keys by `FrontPageStillShowsTests`. Nothing a teacher sees goes beyond them, so no design was made.

## What was built

- **One page published is named** (227.1). `FrontPageStillShows.Change.onePublished(page:)` carries it, by its file's name without `.md`, as Windows does. It is the page whose place on the site changed: a unit with one class left to publish names that class. Two or more, and every hide, are as they were.
- **Asked again, once the front page has gone in** (227.3), `askedAgain.nowShows` is the whole answer, to the model and to the teacher, from an assistant and from Publish Class for a Date. `SectionIndexPointer.Following.changed` carries the class; `FrontPageStillShows.TriedAgain` says which of three things happened.
- **The plan** (227.4) says `askedAgain.wouldShow`: `SectionIndexPointer.anotherClassShown` gives the class shown and the one the rule would put there, and writes nothing. Publish Class for a Date's own sheet says it in place of its table.
- **Re-date Classes and Get Ready** the same, from an assistant. Get Ready's plan keeps its plan code.
- **Roll Over's** plan says the front page, then the website. Its answer says the website, then the front page, with no "already".

The menu's other sheets keep their own answer before anything is agreed to: Publish Pages, Hide Pages, Re-date Classes, and Roll Over's last step.

The trail has no new line: which class the front page shows is not recorded, and the command's own line says "carried out" already.

**Try Again that works, after Publish Class for a Date was asked for again and refused again:** the sheet's answer becomes `askedAgain.nowShows`, not "already published". `FrontPageStillShows.isAllThatWasLeft` carries the fact. A first publish keeps its own answer; a front page put right by hand meanwhile keeps "already".

## For the owner

- Roll Over from the menu, when only the front page was left behind earlier in that window: Plantoir changes the front page too, and neither the last step nor the answer mentions it (as at the next preview or deploy, ruling 227.5). The same on Windows.

## Set aside

- The teacher changes the front page during the backup that comes before it is tried again: her class could be replaced. As before this piece.

## Tests

`FrontPageStillShowsTests` (38), reading every Mac case and the three of `askedAgain.cases`. Seen red before the code was in; `testTryAgainThatWorksEndsOnTheRightAnswer` with row 13 applied. Then `FrontPageStillShowsTests`, `AssistToolRunnerTests`, `StoppedChangeAlertTests` and `DeployOffersTryAgainTests`: 228 tests, 0 failures. Rows that must fail: `vm-tools/guest/1175-d-mac-mustfail.json` (15); only row 13 has been run.
