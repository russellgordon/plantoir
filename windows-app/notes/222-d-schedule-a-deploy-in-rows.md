# Schedule a deploy, in rows (ruling 222.11, packet 222-D), 2026-12-24

Written, not built. Branch `issue/554-schedule-a-deploy-in-rows`, from `int/74-fifteenth-window` 879e1af7b. **Not to be merged until the rehearsal and the trial below agree.**

## Premise check

Every place was found again on this tree. The dialog had four paragraphs (`SidebarPane.AskWhenToDeploy`), already in the part that scrolls, with the day and the time above it. No contract key held the rows. Nothing was already done, and no sentence was missing from the ruling.

## What changed

- Contract: `scheduledDeployRefusals.dialogRowsOnWindows`, the six rows. The notes of `planClosing` and `planOpening` say what the dialog does now.
- `ScheduledDeploy.DialogRows` makes them; `FactsQuestionDialog.TheFacts` draws them, so Narrator reads each value with its label. `DialogOpening` and `WhatYouWriteGoesOutWithIt` are gone: only the dialog used them.
- `OnBatterySleepsSooner` and `WhenAsleepAtThatTime` stay: `Describe()`, which an assistant reads, says them (question 7 is ruling 223.16: see `223-j-the-section-and-a-missed-deploy.md`).
- The scroller is named by the dialog's title. Its id is `scheduleDeployFacts` (it was `scheduleDeployWords`); the rows are `scheduleDeployRow0` to `Row5`.
- The Netlify note, and the line for what is wrong or what this replaces, are as they were.

## The Mac

The key is Windows only: `appliesOn: ["windows"]` with `appliesOnWhy`, as other such blocks have. By reading, no Mac test goes red: `SharedRulesContractTests` reads `scheduledDeployRefusals` by named key, and its walk over all of `contracts/` looks only for `{machine}`, which the rows do not use ("PC" is written out, as in `needsAdministratorExplanationOnWindows`). No Mac test was run. `planClosing.whatGoesOut` is read by the Mac alone now.

## For the clerk

- Classes: ScheduledDeployTests, SharedRuleContractTests, AssistantReadsSettingsAtTheCallTests, LongerScheduledDeployTests, QuestionDialogScanTests, SameWordsAsTheMacTests, MachineWordContractTests, QuestionRowsContractTests; and for the fix round TaskDefinitionTests (one test registers a real task and removes it), UndoScheduledDeployPlaceTests, UndoDeployLaterStepTests, UndoStepContractTests, UndoActionStepsOnWindowsTests.
- Window classes: DialogsAtTheSmallestWindowUiTests, MenuBarReachUiTests.
- Rows: `vm-tools/guest/222-d-mustfail.json`, 1 to 11 (9 to 11 are the fix round's).
- Look at the dialog once, at the smallest window and at the usual size: no label or value cut off.

## The task now makes the sentence true (fix round, 2026-12-24)

The review's H1: the task had no end on its trigger, and Microsoft says a run-once task without one is not started after the PC was switched off. No word changes. `TaskScheduling.TaskXml` now writes `<EndBoundary>`, a year after the moment (`EndOfTheTrigger`). It is far past the longest lateness (2 weeks) on purpose: Plantoir's own run is what cancels a late deploy and tells the teacher, and a trigger that has ended never starts that run. Why, and what was rejected: `documentation/07-deployment.md`, "A PC switched off across the moment (#1179)".

Read and unaffected: `UndoScheduledDeployPlaces.MomentHasGoneBy` reads `StartBoundary` by name; Undo still refuses to put back a deploy whose moment has gone by. A deploy set by v1.6.0 to v1.9.3 keeps its old task until it is set again.

Everything below is documented by Microsoft and **not yet seen**. First the rehearsal in a VM (a clerk), then the trial on the real PC (the owner). The branch does not merge until both agree.

## The rehearsal, in a VM (a clerk; no hands needed)

`vm-tools/222-d-rehearsal.sh`, with `vm-tools/guest/222-d-rehearsal.ps1` inside the VM. Written, never run. In one shutdown it tries two tasks that are the same but for the end: `with-end` is the definition read from this branch's `TaskScheduling.cs`, `without-end` is what v1.6.0 to v1.9.3 register. Each only writes a line to a file. So it answers what WINDOWS does; the deploy itself is the PC trial's.

1. Read the machines skill's page on Windows VMs. Use a VM nobody else has: the script takes the lock itself and stops if it is refused.
2. In the background, once, and do not poll (about 45 minutes):
   `vm-tools/222-d-rehearsal.sh C origin/issue/554-schedule-a-deploy-in-rows atonce 222d-atonce`
3. Then the second (about 65 minutes; 20 of them at the sign-in screen):
   `vm-tools/222-d-rehearsal.sh C origin/issue/554-schedule-a-deploy-in-rows late 222d-late`
4. Read `vm-tools/runs/222d-atonce.txt` and `222d-late.txt`. Report the two `VERDICT` lines of each, the minutes after the sign-in, and the `LOG` lines.

The script returns the VM to its dev snapshot and gives back the lock, also after a failure; check both with `winvm.sh --vm C which`. A run that says `STOPPED` or `RUN NOT VALID` proves nothing: say why, and run it again once under a new label. If it stops at "nobody was signed in", the VM did not sign in by itself: report it, type no password.

| `with-end`, atonce | `with-end`, late | What it means |
|---|---|---|
| ran | ran | The row holds in a VM. Go on to the PC |
| ran | did not run | "and you are signed in" is not enough: a start that comes due at the sign-in screen is lost. To the owner; no PC trial yet |
| did not run | either | The end does not do what Microsoft says. To the owner; no PC trial yet |

`without-end` is the control. If it did NOT run, Windows 11 behaves as Microsoft's page says and the released versions have the gap (`shipped-scheduled-deploy-gap-ISSUE.md`). If it ran, that issue's text is wrong and must not be filed as it stands.

## The trial, on the physical PC (waits for the owner)

Only after the rehearsal agrees. A PC's Shut down may be a kind of sleep (Fast Startup), which a VM does not show; and here the real deploy runs.

**The owner's hands: four times**, by day, once for each run below: he presses the power button and signs in. Everything else is done over the network. Run `vm-tools/pc-mute.sh` before the first run and after every sign-in, and see `muted=True`. Before the first run, run `vm-tools/pc-awake.sh status` and see `awake=True`: otherwise the PC goes to sleep while it waits, and a run fails for that reason alone. No wake timer, no change to a power or Fast Startup setting, nothing left set overnight.

**Before.**
- The app built from this branch, run from its own build folder. The installed Plantoir is not opened.
- A scratch working folder with ONE course, one section, whose code is on no other course on that PC (look first; for example `TRY4U`). It deploys to a scratch FOLDER, no web host. Built and deployed once by hand. "How late may a scheduled deploy run" left at 1 week. Plugged in.
- Write the answers to these down on the Mac, not only in the PowerShell window, which a shutdown closes:

```powershell
(Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power').HiberbootEnabled   # 1: Fast Startup is on
(Get-WinEvent -ListLog 'Microsoft-Windows-TaskScheduler/Operational').IsEnabled                      # only read; the director decides about turning it on
Get-ScheduledTask | Where-Object { $_.Actions.Arguments -like '*--run-scheduled-deploy*' } | Sort-Object TaskName | Format-Table TaskPath, TaskName   # THE LIST BEFORE
```

Any task in that list is a real deploy of the owner's. It is never run, changed or removed.

**Each run.** Change one page (a new word each time), and set a deploy of the scratch section in the dialog for 15 minutes ahead. Find its task by the scratch code, and write down its name, its path and the set time:

```powershell
$task = @(Get-ScheduledTask | Where-Object { $_.TaskName -like 'Plantoir deploy TRY4U section 1*' })
$task.Count          # must be 1; anything else: stop
$task | Format-List TaskName, TaskPath
Export-ScheduledTask -TaskName $task[0].TaskName -TaskPath $task[0].TaskPath
```

The definition must have `<EndBoundary>` a year after `<StartBoundary>`, `StartWhenAvailable` true, both battery settings false, `InteractiveToken`, no `WakeToRun`, and a `<Command>` that is this branch's build. Otherwise stop. Close Plantoir. Then shut down at least 5 minutes before the time, with the command in the table, and leave the PC off until 10 minutes after the time.

| Run | Shut down with | The owner, after pressing the power button |
|---|---|---|
| 1 | `shutdown /s /hybrid /t 0` (as the Start menu does with Fast Startup) | signs in at once |
| 2 | the same | leaves it at the sign-in screen for 20 minutes, then signs in |
| 3 | `shutdown /s /t 0` (a full shut down) | signs in at once |
| 4 | the same | leaves it at the sign-in screen for 20 minutes, then signs in |

If `HiberbootEnabled` was not 1, runs 1 and 2 are the same as 3 and 4: do 3 and 4 only, and he is needed twice. He writes down when he pressed the button and when he signed in, and opens nothing.

**Read, 30 minutes after the sign-in.** Do not open Plantoir first: opening it could be what ran the deploy. Set the names again from what was written down:

```powershell
$name = '<the task name>'; $path = '<the task path>'; $site = '<the scratch deploy folder>'; $since = [datetime]'<the set time>'
Get-ScheduledTask -TaskName $name -TaskPath $path -ErrorAction SilentlyContinue | Get-ScheduledTaskInfo | Format-List LastRunTime, LastTaskResult, NumberOfMissedRuns   # nothing: the task is gone, as it is once it has run
Get-WinEvent -FilterHashtable @{LogName='System'; Id=1074,6005,6006,27,1; StartTime=$since.AddMinutes(-15)} | Format-Table TimeCreated, Id, ProviderName, Message -Wrap
Get-ChildItem -Recurse -File $site | Sort-Object LastWriteTime -Descending | Select-Object -First 5 FullName, LastWriteTime
```

Also the job and its record under Plantoir's app data, and, if Task Scheduler's log was on, its lines that name the task. Event 27 of Kernel-Boot must agree with the run: boot type 0x1 is Fast Startup, 0x0 a full start.

| Result | What it means |
|---|---|
| Every run deployed the changed page by itself, after the sign-in | The row is TRUE. Write down the minutes after each sign-in |
| Runs 1 and 3 deployed, 2 or 4 did not | "the next time the PC is on and you are signed in" is FALSE for a teacher who signs in later |
| 1 and 2 differ from 3 and 4 | The row is not true of every PC |
| It ran while the PC stood at the sign-in screen | "and you are signed in" is FALSE |
| Nothing 30 minutes after the sign-in | Leave the PC on one hour more, read again, and give both times to the owner |
| It ran only when Plantoir was opened | The row is FALSE |

**Asleep.** Measured on 2026-10-31 (#554): the deploy ran when the PC next woke. That task had no end on its trigger. Not to be done again unless a run above fails.

**"The deploy is cancelled, and the site stays as it is."** Do not wait a week and do not move the PC's clock. The unit classes hold it (`ScheduledRunTests`, `scheduledDeployCancellation`), once the run starts.

**After.** Cancel the scratch section's deploy if one is left, by its own name and no other. Take the list again: it must equal the list before. Remove the scratch working folder and deploy folder by their paths. If a row is false, its words go back to the owner; nothing is reworded here.

## Owed elsewhere

- The website's Windows picture of the dialog, when pictures are next taken.
- #554 is closed, measured for sleep only: this needs an issue of its own, or that one opened again.

## For the owner to know

Settled by ruling 223.15: the title names the section (packet 223-J, on this branch).
