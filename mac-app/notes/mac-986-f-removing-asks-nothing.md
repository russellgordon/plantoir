# Mac #986 f: a list's Remove asks nothing, and is greyed for what the course needs

Started 02:14 on 2026-12-23; hard stop 04:14. Base `issue/986-b-save-and-revert-go` e9b1562ca. Contract commits 9f6f6dbbc and ebbc6e6a4, pushed first.

## Built
- `ItemProtection.consequential`, the alert, `PendingRemoval` and the three confirmation texts are gone, in Course Settings and the wizard. `MarksFloor.Outcome.confirmed` went with them; the contract's four `confirmed` cases are `ordinary`.
- −, the row's Remove and the tick are greyed from the protection as drawn; Delete does nothing while − is greyed. The ⓘ keeps its sentences and leaves the `removal blocked` trail line, now for a tick too.
- An act asks again. A row that became needed stays, nothing is said, and `neededSinceDrawn` has the page walk the folder and draw its lists again.
- HIG, Alerts, read live: "Avoid displaying alerts for common, undoable actions, even when they're destructive." Lists and tables, and Buttons, read live too: neither has a rule on greying a remove button.

## After the review
- A curriculum folder that is not blocked as one is asked the marks floor too, in Course Settings and the wizard (contract commit ca0304fed). Before, the last folder that counts for marks could go when it was one of two curriculum folders.
- The wizard cannot reach that state today: nothing is on disk, so it never has more than one curriculum folder with a map, and that one is blocked while the map is on. Its half of the fix therefore has no test of its own.

## Not built
- Several rows selected: these tables select one row, as before. The contract says what greys where a list allows several.
