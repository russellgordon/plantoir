# Sharing unit plans on Windows (#824, #992, #1087, #1153)

Written 2026-12-24, not built: no compiler and no Windows machine has seen it. The runner's part began 01:06, hard stop 04:26. The third part, what a teacher sees and the review of the first part, began 01:20, hard stop 05:20. Branch `issue/824-share-puts-back-win`, on `batch/mac-1153-1151`.

**Premise.** Windows had only the question's words and the quit question. No plans flag, credential, marker reader, dialog or bar, so nothing could be stopped or put back.

| The Mac's list | Before | Now |
| --- | --- | --- |
| #1153 item 1: one sentence for all three | two sentences | done |
| #1153 item 2: `deploy.ps1`'s order, `handedOver`, `--new-password-not-saved`, the password deleted when `--put-back` finishes a stop | none | done |
| #1153 item 3: the dialog's rule, phase `stopping`, step `handedOver` | none | done |
| #1153 item 4: the ledger | held | every block read; no 824 entry is left |
| #992: put back after Cancel, at Quit Anyway, at the next opening, every three minutes | none | done |
| #1087: the still-open notice, `lookAgain`, the course row's mark | none | done |
| #824: the bar, the dialog, the tables, the questions, the trail | none | written; **the bar is not in the window until #801 is** |

## Not written

- **The one line that puts the bar in the window.** Every command of a share is on the bar at the foot of the course's Planning tab, as on the Mac, and in no menu. Windows' Planning tab is #801 (`issue/790b-planning-tab`), not on this branch. It keeps the place: `ShareBarSlot.Child = new PlanShareBarView(course, workingFolder);` in `PlanningTabView`. Until then nobody can start a share; the course row's mark, the later tries and the looks work without it.
- `verify-deploy.ps1`'s plans leg (below); the marker a reference copy moves aside.

## What a teacher sees

- `PlanShareBarView` draws the bar from the markers and records, never from memory, and again when a run ends, a later try ends or a look clears a notice.
- `PlanShareDialog` is ONE `ContentDialog` for a whole run, since a window shows one at a time. `PlanShareDialogFacts.Step` (Core, tested) works out the step afresh at every change: working, "Stop this share?", a credential, the two tables, "Share without a password?", not put back, still open, the new password, ended.
- Cancel greys from the moment the run cannot be taken back, and an open "Stop this share?" goes with it.
- The quit question: `MainWindow` calls `PlanShareDialog.GiveWay` before it asks and `ComeBack` when the teacher keeps working. The run goes on meanwhile.
- `PlanShareTablesView`: two lists under sortable headings, dragged between, with a button each way and the same on the right-click menu. WinUI ships no table control. The lists' question is answered nowhere else.
- `PlanAddressLook` and `PlanShareWatcher`: a look after each round of the later tries, GET only. A 404 at the main address is not closed; a name that could not be looked up is not a name that is gone.
- `PlanShareReport` reads the launcher's lines into the four trail events, for the later tries too.
- A plans' year is written with a hyphen (`PlanSharing.YearLabel`), not `SchoolYear.Label`'s en dash.
- Microsoft's pages read 2026-12-24: Dialog controls, List view and grid view, InfoBar. The safe button is on the right and Escape presses it; an InfoBar about something unresolved cannot be closed.

## What `verify-deploy.ps1`'s plans leg should check

In school year 2099: an open share; a protected one; a password kept with no flag given; a new password; open again, with an answer key answering 404; the share id header differing from share to share; a Stop Sharing said to be done only on proof; and a share stopped in the middle leaving everything as it was.

## The runner

`PlanShareRunner` (Core/Scripting) runs a share, a Stop Sharing or a Change Password, holding the course under `build` and `publish` leases from the click until nothing more follows.

- **The tree.** Windows can end PowerShell on Control-C before its children, and a dead parent's children cannot be found through it. `LauncherTree` is a job object the launcher starts inside, so a run with `ScriptRunner.HoldsItsTree` is over only once every program of it has gone. It also goes with Plantoir. Other runs are as before.
- **What follows.** After Cancel, an exit code of 0 counts only when the launcher also printed its last line (#962). A Stop or Change Password not yet handed over runs nothing more. Everything else is put back with `--cancelled`.
- **Killed by something else.** Put back at once, without `--cancelled`. The Mac leaves that to a later try; the outcome is the same, sooner.
- **Quit Anyway.** `MainWindow` puts shares back first, then waits for its other work; only shares, never past their point of no return, never as Windows ends the session.
- **Later tries.** `PlanShareLaterTries`: one round as a folder opens, another three minutes after each ends, never two at once.
- **Quit question.** `CourseActivity.BeginPlanWork` names each run for what it does. Its publish record is section 0, left out of the deploys.

`batch/1jk-redactor-leases-win` splits `ScriptRunner.FinishRun`. When merging, `EachLine` for the unfinished line goes with the last output taken in, before the run ends, and both `EndWhatIsLeft` calls stay before the run is told to end.

## Set aside

- Change Password ended by the app in the instant between the password being saved and the record going: `--put-back` puts the marker back while the new password is saved. The Mac shuts its stop out there; a Windows process cannot. Rare.
- A launcher ended between the share finishing and a newly typed password being saved: shared, with the password not kept. Rare.
- Quit Anyway during a Stop Sharing or a Change Password puts nothing back, as on the Mac and in the contract.
- Closing a window that is not the last while its share waits for an answer: the share waits, and holds the course, until Plantoir quits.

## Questions

- `words.stopMessage` ends "Your plans stay on this Mac." Windows says "this computer"; the contract needs `{machine}` there, with the Mac's half.
- No key moves files between the two tables. The Mac's is not ruled for Windows.
