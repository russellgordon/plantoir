# Sharing unit plans on Windows: the launcher, the rules and the runner (#824, #992, #1153)

Written 2026-12-24, not built: no compiler and no Windows machine has seen it. The runner's part began 01:06, hard stop 04:26. Branch `issue/824-share-puts-back-win`, on `batch/mac-1153-1151`.

**Premise.** Windows had only the question's words and the quit question. No plans flag, credential, marker reader, dialog or bar, so nothing could be stopped or put back.

| The Mac's list | Before | Now |
| --- | --- | --- |
| #1153 item 1: one sentence for all three | two sentences | done |
| #1153 item 2: `deploy.ps1`'s order, `handedOver`, `--new-password-not-saved`, the password deleted when `--put-back` finishes a stop | none | done |
| #1153 item 3: the dialog's rule, phase `stopping`, step `handedOver` | none | the rule (`PlanShareProgress`); no dialog |
| #1153 item 4: the ledger | held | `stopPutsBack`, `barCases`, `planPutBackCases` now read |
| #992: put back after Cancel, at Quit Anyway, at the next opening, every three minutes | none | done, but for what a teacher sees (below) |
| #1087: the watch, the still-open notice, `lookAgain` | none | none |

## Not written

- The share bar, its dialogs and tables, the earlier years, `openShareLists`, the warning.
- `PLANTOIR_PLAN_*` lines kept out of the console, and the four trail events.
- `interruptionCases`, `watchedAddresses`, `lookAgain`, `courseRowMark`, `stillOpenSheet` (held in `NamedGapLedger`).
- `verify-deploy.ps1`'s plans leg; the marker moved aside by a reference copy; the app's own check of a typed password (`passwordCheck`).

## The runner

`PlanShareRunner` (Core/Scripting) runs a share, a Stop Sharing or a Change Password, holding the course under `build` and `publish` leases from the click until nothing more follows.

- **The tree.** Windows can end PowerShell on Control-C before its children, and a dead parent's children cannot be found through it. `LauncherTree` is a job object the launcher starts inside, so a run with `ScriptRunner.HoldsItsTree` is over only once every program of it has gone. It also goes with Plantoir. Other runs are as before.
- **What follows.** After Cancel, an exit code of 0 counts only when the launcher also printed its last line (#962). A Stop or Change Password not yet handed over runs nothing more. Everything else is put back with `--cancelled`.
- **Killed by something else.** Put back at once, without `--cancelled`. The Mac leaves that to a later try; the outcome is the same, sooner.
- **Quit Anyway.** `MainWindow` puts shares back first, then waits for its other work; only shares, never past their point of no return, never as Windows ends the session.
- **Later tries.** `PlanShareLaterTries`: one round as a folder opens, another three minutes after each ends, never two at once.
- **Quit question.** `CourseActivity.BeginPlanWork` names each run for what it does. Its publish record is section 0, left out of the deploys.

`batch/1jk-redactor-leases-win` splits `ScriptRunner.FinishRun`. When merging, `EachLine` for the unfinished line goes with the last output taken in, before the run ends, and both `EndWhatIsLeft` calls stay before the run is told to end.

## Seams for the interface

- `Start` false: `CourseWasBusy` (the contract's `courseBusy`), else `Runner.LaunchProblem`. `Ending` and `Stopping` say how it went; `PutBack` is Try Again; `CancelIsGrey` greys Cancel.
- The console draws `Runner`; its `WasCancelled` stays set when a Cancel came too late, so read `Ending` first.
- `Runner.EachLine` belongs to `PlanShareRunner`: hiding `PLANTOIR_PLAN_*` lines and the trail events go in its `NoteALine`.
- `PlanShareLaterTries.Shared.CourseFolder` greys the bar during a try, and `Changed` says to read the files again. `lookAgain` goes in `Watch`, after each round.
- The quit question is a `ContentDialog`, and a window shows one at a time: a share shown in a dialog must give way to it.
- Closing a window that is not the last does not end its share. Whoever owns the runner decides that with the dialog.

## For whoever writes the dialog

- `PlanShareProgress` answers `CancelIsGrey` and `AfterCancel`. `PlanShareRunner` starts `PutBackArguments` only once the old launcher has gone: the launcher refuses while it is still in the process table.
- `NothingRuns`: close without a failure. A putting back that printed `tooLateToCancel` leaves the dialog open to say how it ended.

## Set aside

- Change Password ended by the app in the instant between the password being saved and the record going: `--put-back` puts the marker back while the new password is saved. The Mac shuts its stop out there; a Windows process cannot. Rare.
- A launcher ended between the share finishing and a newly typed password being saved: shared, with the password not kept. Rare.
- Quit Anyway during a Stop Sharing or a Change Password puts nothing back, as on the Mac and in the contract.
