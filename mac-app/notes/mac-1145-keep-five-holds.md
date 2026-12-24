# #1145: keep-five passes over a backup something still needs (Mac half and contract)

- Started 17:31 on 2026-12-23, hard stop 19:21. Branch from `origin/issue/1063-backup-cap` (cc61d925a): merges after it.
- Reproduced first, through the real code, red before the fix (`KeepFiveHoldsTests`): five real copies saved while a conversation held an older one deleted it; the same during the assistant's Restore Section after its window closed; the same during a whole-course restore. Also red: the copy just saved, when five others carry later stamps; and an Undo list that cannot be read.
- Fix: `CourseArchiver.pruneBackups` asks `BackupSpaceKeeper.heldPaths`, the space limit's own question, about the backups past the five, and deletes in the same turn. No second question was written. `UndoHeldByZip.zipsNamedOnTheList` (the lenient reading) had no other use and is gone.
- `backUpCourse` now ends its own copy's record before it prunes. With the record still in force the course counts as being copied, every backup of it is held, and nothing would ever be pruned.
- A held backup still counts among the five; one the Undo list names is left out of the count, as before.
- The process an outside assistant talks to deletes nothing, as the space limit already has it: it cannot see an open Restore question or a zip being read in the app. The app deletes in its place (fix round 1).
- No words changed, nothing goes to the Trash, no trail line. No interface work, so no HIG page was needed.
- Must-fail rows: `vm-tools/guest/mac-1145-mustfail.json`, not run.

## Fix round 1 (started 17:59, hard stop 19:14)

- Review: `vm-tools/briefs/2026-12-23-pm-review-1145.md`.
- M1: `CourseArchiver.pruneEveryCourse`, from `WorkspaceModel.pointAtFolder` (beside the sweep that already runs after opening, not awaited) and at the start of each space pass. Same question, same turn, same rule when it cannot be told. The listing is off the main actor; only courses past five come back to it.
- L1: an outside session's lease now holds only the assistant's copies stamped since it began. No session makes a menu's copy. Changed in the shared question, so the space limit follows it too.
- L2: five more contract cases (the four named holds, and L1's).
- L3: no words; it waits with #1063's R2.
- The new tests were written before the fix but NOT seen red: the run was cancelled in the queue when the teacher took this Mac. The must-fail rows cover each.

## What Windows must copy

Contract: `course-management.json` > `backups.pruneHolds` (16 cases), the last sentence of `spaceLimit.why`, the assist-lease line of `spaceLimit.neverRemoved` and `sharedMedia.sweepRunsWhen`. Nothing in `windows-app` reads `pruneHolds` yet, so it is unrun there, not red.

1. `CourseArchiver.PruneBackups`: work out both groups past the five as now, then, under the one lock the space limit's pass uses, ask that pass's "who holds a backup" and delete only what nothing holds. Cannot be told: delete nothing. The sweep still follows every pruning, this one included: today `PruneBackups` returns BEFORE the sweep when the Undo list cannot be read; move it so every way out sweeps once the backups folder is known to be there.
2. That question comes with Windows' half of #1063, which does not exist yet: this waits for it. Today `HeldBackups` knows only assistant windows and outside sessions' records.
3. `CourseArchiver.BackUpCourse` calls `PruneBackups` itself: end that copy's own "being copied" record first, and register the backup just made as waiting for its space pass before pruning.
4. `plantoir-mcp` prunes nothing. The app prunes every course of the folder in its place, when a window opens the folder and at the start of each space pass, alert answered or not (`appPrunes`): list off the UI thread, ask and delete under the lock, one more sweep and the windows' lists read again when something went.
5. A held backup counts among the five; one on the Undo list does not (`ZipsNamedOnTheList` is already strict there).
6. A test that replays `pruneHolds.cases`, each hold made by its real means (`heldByValues`), then let go and pruned again (`expectDeletedOnceFree`; absent means the hold is not let go).

## Set aside

- An outside assistant's session that ended without letting go (its process number now another program's), or a line on the Undo list that does not read, stops keep-five in that folder until it clears (up to 61 days for the list). Nothing is lost; more than five are kept. Nothing is written on the trail about it, as for the space limit (its R2, waiting for words).
- One working folder synced between two computers: a conversation open on the other computer is not seen (already set aside under #1063).
