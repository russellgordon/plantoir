# #1145: keep-five passes over a backup something still needs (Mac half and contract)

- Started 17:31 on 2026-12-23, hard stop 19:21. Branch from `origin/issue/1063-backup-cap` (cc61d925a): merges after it.
- Reproduced first, through the real code, red before the fix (`KeepFiveHoldsTests`): five real copies saved while a conversation held an older one deleted it; the same during the assistant's Restore Section after its window closed; the same during a whole-course restore. Also red: the copy just saved, when five others carry later stamps; and an Undo list that cannot be read.
- Fix: `CourseArchiver.pruneBackups` asks `BackupSpaceKeeper.heldPaths`, the space limit's own question, about the backups past the five, and deletes in the same turn. No second question was written. `UndoHeldByZip.zipsNamedOnTheList` (the lenient reading) had no other use and is gone.
- `backUpCourse` now ends its own copy's record before it prunes. With the record still in force the course counts as being copied, every backup of it is held, and nothing would ever be pruned.
- A held backup still counts among the five; one the Undo list names is left out of the count, as before.
- The process an outside assistant talks to now deletes nothing, as the space limit already has it: it cannot see an open Restore question or a zip being read in the app. Cost: a course only ever changed from Claude, Codex or GitHub Copilot keeps more than five until the app next saves a backup of it (Back Up Now counts).
- No words changed, nothing goes to the Trash, no trail line. No interface work, so no HIG page was needed.
- Must-fail rows: `vm-tools/guest/mac-1145-mustfail.json`, not run.

## What Windows must copy

Contract: `course-management.json` > `backups.pruneHolds` (11 cases) and the last sentence of `spaceLimit.why`. Nothing in `windows-app` reads `pruneHolds` yet, so it is unrun there, not red.

1. `CourseArchiver.PruneBackups`: work out both groups past the five as now, then, under the one lock the space limit's pass uses, ask that pass's "who holds a backup" and delete only what nothing holds. Cannot be told: delete nothing. The sweep still follows every pruning, this one included.
2. That question comes with Windows' half of #1063, which does not exist yet: this waits for it. Today `HeldBackups` knows only assistant windows and outside sessions' records.
3. `CourseArchiver.BackUpCourse` calls `PruneBackups` itself: end that copy's own "being copied" record first, and register the backup just made as waiting for its space pass before pruning.
4. `plantoir-mcp` prunes nothing.
5. A held backup counts among the five; one on the Undo list does not (`ZipsNamedOnTheList` is already strict there).
6. A test that replays `pruneHolds.cases`, each hold made by its real means (`heldByValues`), then let go and pruned again (`expectDeletedOnceFree`; absent means the hold is not let go).

## Set aside

- An outside assistant's session that ended without letting go (its process number now another program's), or a line on the Undo list that does not read, stops keep-five in that folder until it clears (up to 61 days for the list). Nothing is lost; more than five are kept. Nothing is written on the trail about it, as for the space limit (its R2, waiting for words).
- One working folder synced between two computers: a conversation open on the other computer is not seen (already set aside under #1063).
