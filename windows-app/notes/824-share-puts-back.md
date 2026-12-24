# Sharing unit plans on Windows (#824, #992, #1087, #1153)

Written 2026-12-24 without a machine; its first build is below. The runner's part began 01:06, hard stop 04:26. The third part, what a teacher sees and the review of the first part, began 01:20, hard stop 05:20. Branch `issue/824-share-puts-back-win`, on `batch/mac-1153-1151`.

**Premise.** Windows had only the question's words and the quit question. No plans flag, credential, marker reader, dialog or bar, so nothing could be stopped or put back.

| The Mac's list | Before | Now |
| --- | --- | --- |
| #1153 item 1: one sentence for all three | two sentences | done |
| #1153 item 2: `deploy.ps1`'s order, `handedOver`, `--new-password-not-saved`, the password deleted when `--put-back` finishes a stop | none | done |
| #1153 item 3: the dialog's rule, phase `stopping`, step `handedOver` | none | done |
| #1153 item 4: the ledger | held | every block read; no 824 entry is left |
| #992: put back after Cancel, at Quit Anyway, at the next opening, every three minutes | none | done |
| #1087: the still-open notice, `lookAgain`, the course row's mark | none | done |
| #824: the bar, the dialog, the tables, the questions, the trail | none | written; the bar is on #801's Planning tab since `batch/win-planning-and-sharing` |

## Not written

- `verify-deploy.ps1`'s plans leg (below). The marker a reference copy moves aside is written since: `824-reference-copy-lets-go-of-plans.md`.

## What a teacher sees

- `PlanShareBarView` draws the bar from the markers and records, never from memory, and again when a run ends, a later try ends or a look clears a notice; since slice 6 also at each look of the tab, and only when it says something else. Its rows wrap and its height is the tab's to say (`801-planning-tab.md`, slice 6, which also has the clerk's one list for both issues).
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
- **Killed by something else.** Put back at once, without `--cancelled`. The Mac leaves that to a later try; the outcome is the same, sooner. Nobody asked for it, so the dialog stays (below).
- **Quit Anyway.** `MainWindow` puts shares back first, then waits for its other work; only shares, never past their point of no return, never as Windows ends the session.
- **Later tries.** `PlanShareLaterTries`: one round as a folder opens, another three minutes after each ends, never two at once.
- **Quit question.** `CourseActivity.BeginPlanWork` names each run for what it does. Its publish record is section 0, left out of the deploys.

Joined with #962's leases (`int/68`): the run's end asks whether the tree has gone, then takes away the launcher's own lease files, then says it is over. The unfinished last line is read before all three.

## First build, 2026-12-24 (6d6ca4703)

It compiles; 266 passed, 5 failed. Both causes were in the tests, and the fixes are written, not built.

- `AMachineLineIsReadIntoTheTrail` looked for the event's name in the trail. A trail line is the time and the words (`activityTrail`, each event's `line`; the Mac's `ActivityTrail.note`); the name is never written. The test now asks for the whole line, and for the event by its key.
- `UndoWriterScanTests` had no entry for `PlanAddressLook.cs` (1) or `PlanShareMarker.cs` (4). Both write only `.cloudflare_sites/plans-<year>.json`, Plantoir's own record of a share.

## Joined with `int/68-ninth-window` (2026-12-24, from 03:44; written, not built)

- **Leases.** `deploy.ps1` takes none for `--plans`, as `deploy.sh`. The contract's case had `--plans` after a section number, which is refused before any lease, so it could not fail; it now has `section: none` and the flags as the app gives them (`workLeases.launcherLeases.cases`). `LauncherLeaseTests` reads the trail for it, and its copy of `deploy.ps1` no longer reads any saved token.
- **A course in use is still left alone.** A share is refused beside another program's lease and beside another window's run. Since #962 a lease held by a program this Plantoir started is its own; the test's "other program" was such a child, so it is now nobody's child (`StrangerProcess`). As on the Mac, this Plantoir's own deploy of a section does not refuse a share, before the join and after it.
- **Stop Sharing's question** is the contract's one sentence and its rows (`PlanSharing.StopQuestion`, `FactsQuestionDialog`), with "Stay on this PC". No address, no Address row.
- **A refused secure handshake** is in `PlanAddressLook.cs` as in the Mac's: closed only for a copy, after a Stop Sharing, when Cloudflare answers 404 in the same turn and the marker's `createdOn` is 150 seconds past. The date is read in the one shape `share_plan.py` writes.
- **What Windows reports for it is NOT measured.** `SaysHandshakeRefused` wants all of it: `HttpRequestError.SecureConnectionError`, an `AuthenticationException` whose sentence names the alert `HandshakeFailure`, and the code `0x80090326` under it. That is from memory of .NET's `SslStream`, since Windows gives one code for several alerts. If it is different, the answer is "unknown" and a notice stays longer than it need; nothing is wrongly called closed. `OnlyTheServersOwnRefusalIsARefusedHandshake` measures it against a server of its own on 127.0.0.1: six alerts, a connection cut off and an untrusted certificate. When it is red it prints every exception; the classifier is then made to fit what alert 40 alone gives, never wider.
- **Who ends what.** The app ends the launcher's whole tree and waits until it has gone, and starts no putting back beside anything left. `share_plan.py --put-back` then looks in Windows' own list for this folder's own share of this course and ends only that, each program checked by its start as it is ended; after an ordinary Cancel it finds nothing. It never ends itself, the launcher that runs it, or another putting back; a Stop Sharing or a Change Password only after a Cancel (`--cancelled`), which the app passes only then. When Plantoir itself was ended, the job ends the tree with it, and the script finds what a terminal's share left. When the list cannot be read it puts nothing back, and a later try does.

## The review of the runner and the dialog, 2026-12-24 (written, not built)

- **M3, a run nobody cancelled is told.** A put back run closes its dialog only after a Cancel, a quit or Try Again (`HasNothingToTell`). When something else ended the launcher the dialog says "Something went wrong", as the Mac's sheet does, with `words.putBackAfterStopping` under it for a share (`WhyItFailed`). For a Stop Sharing or a Change Password the contract has no sentence, so Show details is open instead. What the ended run said is kept in front of what the putting back says.
- **M4, Quit Anyway.** The share's dialog comes back before the wait and says "Putting the unit plans back as they were…". To be looked at in a VM.
- **L5.** A tree that did not end in ten seconds, or that Windows will not list, is not gone: nothing is put back beside it. A share is then not put back yet, and a later try does it.
- **L6.** What goes wrong in one course's try, or in one look, ends neither the round nor the later ones; it is in the diagnostic log.
- **L7.** What goes wrong in drawing the dialog is logged and never reaches the run.
- **L9.** The three tests of the bar run: the skip went with #801's slice 6, where they have a stub assistant and one unit.
- **Left.** L8: choices that cannot be written still answer "n" in silence, as on the Mac; it is one change for both, and needs words. L10 is the contract's.

## First run of the joined branch, 2026-12-24 (f8257bde9; fixes written, not built)

476 passed, 3 failed, and the test host then stopped, so some classes never ran.

- **The trail** was written all along (`PlanShareRunner.NoteALine`, `PlanShareWatcher`). `PlanShareReport` now picks its event in a switch, the shape the wiring scan reads. Row 43's text moved; row 52 is new.
- **`WindowsDefaultBrowser.cs`** writes only in a `--state-dir` run, to `browser-opened.txt` in the app's state folder. Listed with that reason.
- **`calls.txt` in use** was the test's: `Add-Content` shares its file with no reader. The stand-in now writes shared, and the test reads shared and counts whole lines. The product waits for the first putting back's whole tree to go before it begins the next (`SettleAsync`, `ItsTreeHasGone`).
- **The test host stopped** most likely because that failed test closed its window thread while its run went on, and the run then posted to it. `Dispose` now waits for the run to settle, and `OneThreadContext` drops what comes after its end.
- **`ThePreviewAndThePlansEachHaveTheirOwnBrowser`** counted browsers seen to end within 30 seconds. The probe now waits for the end itself; the test's three minutes still bound it.

## Second run, 2026-12-24 (584a6e4dc; fix written, not built)

`ARunThatLeavesAProgramOnItsConsoleStillFinishes` lost its last line. The log does not show how; reading finds two ways the product could lose it, both now closed in `ScriptRunner`, and one way the test could:

- A last line whose end the console holds back went to a share's reader only, never to `DeployReplacedLines` (row 54).
- With no window thread, the run could end while another thread was still reading the piece that held the line (row 53). A window's runs take turns on one thread and could not meet it.
- The test's ping writes its lines in pieces, and the script's line could land inside one. The program left behind is now silent, and a failure shows what the run had said.

#1142's order and `ItsTreeHasGone` before `IsRunning` are as they were.

## Set aside

- A Change Password or a Stop Sharing whose programs would not end keeps its record at `asking`, which no later try looks at. The dialog says that something went wrong.

- Change Password ended by the app in the instant between the password being saved and the record going: `--put-back` puts the marker back while the new password is saved. The Mac shuts its stop out there; a Windows process cannot. Rare.
- A launcher ended between the share finishing and a newly typed password being saved: shared, with the password not kept. Rare.
- Quit Anyway during a Stop Sharing or a Change Password puts nothing back, as on the Mac and in the contract.
- Closing a window that is not the last while its share waits for an answer: the share waits, and holds the course, until Plantoir quits.

## Questions

- No key moves files between the two tables. The Mac's is not ruled for Windows.
