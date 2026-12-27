**Invariant: Plantoir says of the front page exactly what it would change, or what it has just changed, and names the one page published.**

# #1175, piece D: the Windows half of rulings 227.1, 227.3 and 227.4

Written, not built: no Windows machine was used, and no must-fail row has been run.

Contract: `class-planning.json`, `sectionIndexPointer.whenItCannotFollow`: `sentences.onePublished` and `askedAgain`.

## What was built

- **227.1:** `FrontPageStillShows.After` is made only by naming its pages (`PublishedOrHid`), so one page published always has its name. It crosses to the window under `named`; one page published with no name there is nothing.
- **227.3:** a front page tried again answers with a `FrontPageTry`: still behind, or the class it shows now. That is the whole answer of a publish, a hide, a re-date and Get Ready asked again, and of Publish Class for a Date. A rollover says the website first.
- **227.4:** the plan is what the front page would show instead of what it shows, with no table. A rollover's plan says it first, then the website; Get Ready's carries its plan code.
- **Try Again after asking again** (review, M1): the message knows that "already" is the answer under it (`IsAskedAgain`, sent by the server), so Try Again ends on the class shown now. A first publish keeps its own answer.
- **Put right by hand meanwhile:** nothing was left to change, so the ordinary answer and plan are given.

No line on the trail changes: what is done is the same, and only the words differ.

## Left as it was

- Roll Over from the menu with the dates right already, after a refusal in the same window, keeps "already" and the website: `askedAgain` names an assistant and Publish Class for a Date.

## Tests and proof

- `FrontPageStillShowsTests` reads the eight Windows cases and the three of `askedAgain.cases`. `atDeploy.cases` and `afterDone.cases` have no reader yet: they come with pieces E and F.
- `vm-tools/guest/1175-d-win-proof.json` and `1175-d-win-mustfail.json`.
