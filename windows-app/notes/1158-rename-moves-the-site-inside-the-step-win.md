# #1158 and #1180, the Windows half: a renamed course, its built site and its deploy set for later stay together

**Invariant (agrees with both issues):** on a PC, renaming a course moves its website along inside the same Undo step, so Undo puts the course, its site and a deploy set for later all back together, a stop part way included.

Branch `issue/1158-rename-moves-the-site-inside-the-step-win` from `origin/int/74-fifteenth-window` 11d788380. Started 21:33, 2026-12-24; hard stop 23:03. WRITTEN, NOT BUILT, no test run. No change under `contracts/` (the Mac half changed none), no sentence a teacher reads, no link code (Windows has no link for the built site).

## What Windows already did

- **The site moves inside the step** (#1156): `BuildOutputLocation.FollowRenamedCourse`, called by `UndoDoor` (made: line 1211; undone and redone: line 874) before the closing line, and by `UndoRecovery.Settle` when it closes a step as finished. Pinned by `UndoRenameCourseStepTests` 5, 7, 9, 10.
- **The deploy set for later goes back** (#1180): the door (`UndoDoor.cs` 305), recovery (`UndoRecovery.cs` 419) and the Edit menu's `UndoMovePlaces(null, ...)` all default to `UndoAppExternalPlaces`, which reads both preferences and `scheduledDeploy:`. No caller passes the preferences alone, so the Mac's C1 does not arise. Pinned by `UndoRenameCourseStepTests` 6.
- **Not pinned until now:** all three in one test, and a stop with a deploy set for later.

## What was missing, and is built

1. **Recovery that put the course back left its site under the other code** (the first cause in the review of #1158). No change by hand is needed to meet it: Undo a rename whose deploy's moment has gone by (Undo leaves that deploy off), stop between the site's move and the closing line, and the next opening puts the course back under the new code with its site under the old one. New `BuildOutputLocation.BringTheSiteToItsCourse`: whenever recovery closes the step other than as finished, the site goes to the code the course's folder is under. It moves only when that code has no builds folder and the other has one.
2. **A deploy whose moment had gone by stopped the whole put-back.** Recovery tried to set it again, was refused, and left the step in flight at every opening. It now stays off and the rest goes back, as on the Mac.

A kill point for tests, `afterTheBuiltSiteMoved`, is in the door, under the Mac's name.

## Tests

`UndoRenameCourseStepTests` 12 to 16: all three together there and back; six stops with a deploy set for later; the put-back of 1; the put-back of 2; a course whose own site never left keeps it.

## For the clerk

`vm-tools/guest/1158-win-proof.json`: 13 classes, and 6 must-fail rows (`guest/1158-win-mustfail.json`), each `find` once at the head, none run. `win-1156-1157-mustfail.json` rows on these files: rows 1, 3 and 4 still find their text.

## Set aside

- Windows has no link to say whose site is under a code. A course that was never built, an earlier course's site left under the other code, and a rename stopped and put back: that site would be taken as this course's until its next build. The Mac's reviewer set aside its own form of this.
- A builds folder held open while recovery runs stays under the other code: one build from scratch, as at any rename.
