# #899 u7-7b's lows (the rider of `2026-12-13-u7-8-back-up-now.md`)

Review: `vm-tools/briefs/2026-12-15-review-u7-7b.md` (L1 to L6). Branch `issue/899-u7-7b-replace-reference-course-is-one-step`, from a511e2a0e. Started 00:55 on 2026-12-16; hard stop 03:25 for this rider, u7-8 and u7-10 together.

## What was done

- L1 (brief test 2): `testUndoPutsBackTheAddOnsTheBackupLeavesOut`. The old course holds both of Plantoir's figure add-ons, one exactly as carried (put back from `addOns`) and one with a `data.json` added (held in the step's left-out zip). After Undo every byte is back. Rows 1 and 2 drop `leftOut` and `addOns` from `replaceTree`. **No `.git`**: Replace's backup check accepts only `.DS_Store`, `.merged_output` and Plantoir's add-ons missing, so a reference course holding a `.git` (or `build`, `node_modules`) is refused with `backupIsIncomplete` before any step (the first form of the test showed it). Since u7-7b the step itself holds what the backup leaves out, so the check could accept those: parked for Russell, not built.
- L2: `testNotPutBackIsSaidAndTheNextOpeningPutsItBack` (take-in refused and put-back failing: `couldNotPutBackYet`, then the next opening puts the old course back, locked, nothing beside) and `testAnOldFolderNotDeletedYetIsSaidAndTheNextOpeningFinishesIt` (a read-only folder inside the old course stops the `-gone` delete: the trail line is said, then the next opening finishes it). Rows 3 to 5.
- **A real fault, fixed.** The second L2 test was red: nothing finished a `-gone` folder of a step that had closed `applied`. Recovery tidies only steps in flight, and the reading's sweeps match only `.plantoir-replacing-` and `.plantoir-importing-` names. So the trail's "is the next time this working folder is opened" was false and the old course's folder stayed hidden in `courses/` for good. Fix: `ReferenceReplacer.finishDeletingFoldersTakenOut`, run first in `sweepLeftovers` at every reading, finishes any `.<name>.plantoir-undo-…-gone` folder in `courses/` (wholly a leftover once renamed, `UndoSwap.goneURL`'s own rule). This also covers Remove Course's `-gone`. The scan entry is now 3 writes.
- L3: a stop (`stoppedByATest`) now skips Replace's own catch, so the staged course stays, as it does for a dead process. Test 6 asserts that the staged course is left for the two stops before the take-in. Then "the next opening" runs (recovery with the process gone, both sweeps, the upkeep lock), and it leaves one whole locked course and nothing beside it. **The kill test without the catch showed no fault**: the reading's staging sweep removes the leftover staged course. Row 6.
- L4: row 7 puts the take-in target before the take-out. The exclusive rename then refuses the take-in, so Replace never happens and the place is never left empty; the row is aimed at test 1. A row that truly reaches "neither" would need the old course deleted at its own turn, which is more than one `find`.
- L5: the type comment's steps 5 to 7 are rewritten as the one step, with recovery and the `-gone` finish.
- L6: `planTheReplacement` (the held zip, both listings and their hashes) runs in `Task.detached`, and `World.swap`'s default runs `make()` detached, as Remove Course does. The course is counted as being copied for the whole act, so Quit waits.

## Runs

- Tests first 970afe4b5: red in a real build, 00:58. Tests 6 ("before the take-out: the staged course is not as a process that died there leaves it", and the same between the take-out and the take-in) and 9 ("[".ICS3U-2025.plantoir-undo-1-apply-gone", …] is not equal to …") were red. Test 7 in its first form was red too (`backupIsIncomplete`, the `.git` above); in its final form it guards through rows 1 and 2. Test 8 was green at red: the recovery already put the course back.

## Must-fail lines

`windows-app/notes/899-u7-7b-lows-mustfail.json`, 7 rows. Each `find` occurs once in its file at the head. Not run by the writer.

## Parked (for Russell)

2. A reference course that holds a `.git` folder (or `build`, `node_modules`) cannot be replaced today: the backup check refuses it as incomplete. Since u7-7b the Undo step keeps those folders itself. Should Replace accept them? Recommendation: yes, accept what the step holds, so Undo still brings the course back exactly.

## Set aside

- A `-gone` folder whose files still will not let go at the next opening: it stays hidden and is tried again at every reading. A teacher reaches it only with a folder inside the old course whose permissions they changed by hand. Nothing is lost; the course is in its backup.
- Green at the head: 20 of 20 classes (the 20 of u7-7b's notes), 328 tests, 0 failures, through xlock.

## Gates owed

The Mac gate (Mac source only; no contract change). Windows reads none of it.
