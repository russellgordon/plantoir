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

- `verify-deploy.ps1`'s plans leg (below); the marker a reference copy moves aside.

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

`batch/1jk-redactor-leases-win` splits `ScriptRunner.FinishRun`. When merging, `EachLine` for the unfinished line goes with the last output taken in, before the run ends, and both `EndWhatIsLeft` calls stay before the run is told to end.

## First build, 2026-12-24 (6d6ca4703)

It compiles; 266 passed, 5 failed. Both causes were in the tests, and the fixes are written, not built.

- `AMachineLineIsReadIntoTheTrail` looked for the event's name in the trail. A trail line is the time and the words (`activityTrail`, each event's `line`; the Mac's `ActivityTrail.note`); the name is never written. The test now asks for the whole line, and for the event by its key.
- `UndoWriterScanTests` had no entry for `PlanAddressLook.cs` (1) or `PlanShareMarker.cs` (4). Both write only `.cloudflare_sites/plans-<year>.json`, Plantoir's own record of a share.

## When `fix/stop-sharing-unconfirmed` meets this branch

Its contract adds a refused secure handshake to `watchedAddresses.cases` and `lookAgain.cases`. Not written here: `EveryAnswerMeansWhatTheContractSays` and `EveryLookEndsAsTheContractSays` go red at the merge until it is, and what .NET reports has to be measured on Windows first. Until then a refused handshake is `Unknown`, so a notice stays longer than it need and nothing is wrongly called closed. `share_plan.py` arrives whole and writes `createdOn` in the marker of a Stop Sharing. Copy from its `PlanAddressLook.swift` into `PlanAddressLook.cs`:

1. **The answer.** `PlanAddressAnswer` gains `HandshakeRefused = false`.
2. **What Cloudflare says.** `CloudflareAnswers` (a bool) becomes `WhatCloudflareSays`, answering `There` (200 to 299), `Gone` (404) or `Unknown` (any other status, no answer, no token, no account). Still at most once a turn, asked when a name is not found OR a handshake is refused.
3. **The rule.** `MeaningOf` takes that answer and `projectHasSettled` in place of `cloudflareAnswers`. A name not found is closed unless the answer is `Unknown`, as now. Last, after every other line: a refused handshake is `Closed` only when stopping, and not the main address, and the answer is `Gone`, and the project has settled. Anything else is `Unknown`. The main address is never closed by a refusal, nor is a copy after a password.
4. **The age.** `NewProjectSettledSeconds = 150` (`watchedAddresses.aNewProject.settledAt`). `Plans` gains `DateTimeOffset? ProjectMade`, read from the marker's `createdOn` only when it is exactly `yyyy-MM-ddTHH:mm:ssZ` (invariant culture, UTC): `TryParseExact`, since a loose parse takes words and local times. Settled is now minus made, at least 150. Missing, unreadable or in the future is NOT settled. It is worked out again at each address, so a project can settle during a look.
5. **The clock.** `IPlanAddressAsking` gains the date now, beside `Seconds()`, which only measures the look.
6. **The refusal itself.** `Visit` sets `HandshakeRefused` only for the server's own TLS alert `handshake_failure`: never a certificate that is not accepted, a reset, a connection cut off or a timeout. **Measure in a VM** what `SocketsHttpHandler` throws for that alert, for another fatal alert and for an untrusted certificate, against a local server. It is expected to be an `HttpRequestException` over an `AuthenticationException` over a `Win32Exception`, and Windows may give one code for several alerts. If it cannot tell them apart, that is a question for the director, not a wider match.

Tests: `StandIn.Answer` sets `HandshakeRefused` for words that begin `handshakeRefused`; its Cloudflare answer is `Unknown` for a word ending `Offline`, `There` for `StillListed`, otherwise `Gone`; `TooYoung` means not settled. Its date begins at `lookAgain.looksAt` and moves with its clock. `EveryLookEndsAsTheContractSays` expects 26 cases, not 20. New: 150 against `settledAt`; only a 404 is `Gone` (200 is `There`; 301, 400, 401, 403, 429, 500 and 502 are `Unknown`); an age that is missing, "last week", 149 s or in the future is not settled, and 150 s is; the measured exceptions.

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

- `words.stopMessage` ends "Your plans stay on this Mac." Windows says "this computer"; the contract needs `{machine}` there, with the Mac's half.
- No key moves files between the two tables. The Mac's is not ruled for Windows.
