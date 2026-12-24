# Batch 1b: Undo and restore safety (#1082, #1097), Mac half

## #1082: one settle at a time within one program

The claim on disk (`restore.settling.<pid>.json`) names a process, so it kept
two programs apart but not two threads of one. `RestoreSettle` now also keeps
the staging folders this process is settling in a `Mutex` (`holds`, by the
courses folder's volume and number and the staging folder's name). A second
settle leaves the record alone, and never waits: the first may need the list's
lock, which the second may hold.

The list's recovery then leaves in flight, for the next recovery, any step
whose course is being settled at that moment (`cannotTellNow`). Without that it
judged a half-moved course: the red run closed the step and cleared the list.

A claim left on disk by this process with nothing holding it is still taken
over, as before.

## #1097: a leg's own rebuild reports, and writes nothing in the course

`deploy.sh` and `deploy.py` take `--report-preflight-changes <file>` and pass
it to every rebuild they make. The app gives each leg a report file of its own;
a deploy set for later gives every leg the run's one file. The newest report
that reads takes the place of the one before (the course is unchanged between
them, so each is whole), and lands in the deploy's step. The activity lines and
console sentences shown are that build's alone. An outside assistant's deploy
and one typed in Terminal pass no file and write as before.
