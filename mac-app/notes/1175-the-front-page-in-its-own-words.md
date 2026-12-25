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

## Set aside

- **Roll Over from the menu with the dates right already, after a refusal in the same window:** the front page changes, and the answer keeps "already" and the website. `askedAgain` names an assistant and Publish Class for a Date. The same on Windows.
- **Publish Class for a Date again while the front page is still locked, then unlocked, then Try Again in that alert:** the front page changes, and the sheet behind the alert goes on saying "It's already been published." The contract says Try Again that works shows no message, and does not say what the sheet reads.
- **The teacher changes the front page during the backup that comes before it is tried again:** her class could be replaced. As before this piece.
