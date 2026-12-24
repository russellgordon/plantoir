# Batch 1b: Undo and restore safety (#1082, #1097), Windows half

## #1082: one settle at a time within one program

On Windows a second settle in the same program already left a claimed record
alone: a claim in this process's own name read as live. Two things were missing.

- **Recovery judged a half-moved course.** `UndoRecovery` now settles the
  courses of every unfinished restore first and judges afterwards, and leaves in
  flight (`cannotTellNow`, never closed by that hold's pruning, the next try not
  put off) any step with a place in a course that `RestoreSettle` is working on
  in this program. Every op's places are asked, not only a restore's.
- **A claim this program could not give back stayed until Plantoir closed.**
  `RestoreSettle` keeps the staging folders it is working on in a list under a
  lock (`Holds`: the courses folder's volume and number, the staging folder's
  name, the process it settles as). Its own claim is live only while held. A
  second settle never waits: the first may need the list's lock.

## #1097: a leg's own rebuild reports, and writes nothing in the course

`deploy.ps1` takes `--report-preflight-changes <file>` and passes it to
`preview.bat` and to `deploy.py`; no value is refused, as `deploy.sh` now does
for the `=` form too. `DeployReports` names a file for the build and for each
leg, for both deploy loops, and lands the newest that reads, with that build's
own trail lines, on that leg's console. A deploy set for later gives every leg
the run's one file; each leg's report line goes to the run after the leg's own
lines, and its dated and repaired lines join the section's record once each. An
outside assistant's deploy and one typed at a prompt name no file and write as
before.

## Leases left behind (found by reading, proven by a test)

A work lease or an import's lease that was given back while its file was open
elsewhere stayed, naming a live process, so other programs saw the course as in
use until that Plantoir closed. `LeaseFiles` reads both with delete shared, and
tries a refused removal again on a thread of its own, never under the caller's
lock; a lease taken again meanwhile calls those tries off.

## deploy.ps1 checks its flags before its runtime

`deploy.ps1` refused a missing runtime before it read its flags, so a mistyped
command on a machine with no installed Plantoir was told to reinstall.
`deploy.sh` reads its flags first; the runtime check now follows the flags here
too. Nothing changes where the runtime is present.
