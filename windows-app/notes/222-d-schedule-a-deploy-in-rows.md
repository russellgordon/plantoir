# Schedule a deploy, in rows (ruling 222.11, packet 222-D), 2026-12-24

Written, not built. Branch `issue/554-schedule-a-deploy-in-rows`, from `int/74-fifteenth-window` 879e1af7b. **Not to be merged until the trial below agrees.**

## Premise check

Every place was found again on this tree. The dialog had four paragraphs (`SidebarPane.AskWhenToDeploy`), already in the part that scrolls, with the day and the time above it. No contract key held the rows. Nothing was already done, and no sentence was missing from the ruling.

## What changed

- Contract: `scheduledDeployRefusals.dialogRowsOnWindows`, the six rows. The notes of `planClosing` and `planOpening` say what the dialog does now.
- `ScheduledDeploy.DialogRows` makes them; `FactsQuestionDialog.TheFacts` draws them, so Narrator reads each value with its label. `DialogOpening` and `WhatYouWriteGoesOutWithIt` are gone: only the dialog used them.
- `OnBatterySleepsSooner` and `WhenAsleepAtThatTime` stay: `Describe()`, which an assistant reads, still says them (question 7 is open).
- The scroller is named by the dialog's title. Its id is `scheduleDeployFacts` (it was `scheduleDeployWords`); the rows are `scheduleDeployRow0` to `Row5`.
- The Netlify note, and the line for what is wrong or what this replaces, are as they were.

## The Mac

The key is Windows only: `appliesOn: ["windows"]` with `appliesOnWhy`, as other such blocks have. By reading, no Mac test goes red: `SharedRulesContractTests` reads `scheduledDeployRefusals` by named key, and its walk over all of `contracts/` looks only for `{machine}`, which the rows do not use ("PC" is written out, as in `needsAdministratorExplanationOnWindows`). No Mac test was run. `planClosing.whatGoesOut` is read by the Mac alone now.

## For the clerk

- Classes: ScheduledDeployTests, SharedRuleContractTests, AssistantReadsSettingsAtTheCallTests, LongerScheduledDeployTests, QuestionDialogScanTests, SameWordsAsTheMacTests, MachineWordContractTests, QuestionRowsContractTests.
- Window classes: DialogsAtTheSmallestWindowUiTests, MenuBarReachUiTests.
- Rows: `vm-tools/guest/222-d-mustfail.json`, 1 to 8.
- Look at the dialog once, at the smallest window and at the usual size: no label or value cut off.

## The trial, on the physical PC

The code sets the task (`TaskScheduling.TaskXml`); this packet does not change it. The rows below are true only if Windows does what Microsoft says it does. A PC's Shut down may be a kind of sleep (Fast Startup), so a VM alone does not answer it; do a rehearsal on a VM first.

Needs the owner twice: to press the power button, and to sign in. By day only. Run `vm-tools/pc-mute.sh` first and see `muted=True`. Never set a wake timer, never change a power or Fast Startup setting, never leave a deploy set overnight.

**Before.** The app built from this branch, run from its own build folder; the installed Plantoir is not opened. The `<Command>` in the task's XML must be that build. A scratch working folder; one course, one section, deploying to an existing scratch FOLDER (no web host), built and deployed once by hand; "How late may a scheduled deploy run" left at 1 week. Plugged in. Record, in PowerShell:

```powershell
(Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power').HiberbootEnabled   # 1: Fast Startup is on
Get-ScheduledTask | Where-Object { $_.Actions.Arguments -like '*--run-scheduled-deploy*' } | Format-List TaskName, TaskPath
```

**1. The settings.** Change one page, then set a deploy in the dialog for 15 minutes ahead. With the task's name and path from the line above:

```powershell
$t = Get-ScheduledTask -TaskPath $path -TaskName $name
$t.Settings | Format-List StartWhenAvailable, WakeToRun, DisallowStartIfOnBatteries, StopIfGoingOnBatteries, ExecutionTimeLimit
$t.Principal | Format-List UserId, LogonType, RunLevel
Export-ScheduledTask -TaskPath $path -TaskName $name      # the same as: schtasks /Query /TN "<path and name>" /XML
```

Must be: StartWhenAvailable True, WakeToRun False, both battery settings False, LogonType Interactive (`InteractiveToken` in the XML). StartWhenAvailable False, or any other LogonType, makes "If it is off or asleep" false: stop.

**2. Switched off.** Start menu, Power, Shut down, at least 5 minutes before the time. Leave it off until at least 10 minutes after the time. The owner presses the power button and leaves it at the sign-in screen for 5 minutes, writes down the time, signs in, and writes down that time. Open nothing. Wait up to 20 minutes, then read:

```powershell
Get-ScheduledTaskInfo -TaskPath $path -TaskName $name | Format-List LastRunTime, LastTaskResult, NumberOfMissedRuns   # the task may be gone once it has run
Get-WinEvent -FilterHashtable @{LogName='System'; Id=1074,6005,6006,27,1; StartTime=(Get-Date).AddHours(-3)} | Format-Table TimeCreated, Id, ProviderName, Message -Wrap
Get-ChildItem -Recurse <the scratch deploy folder> | Sort-Object LastWriteTime -Descending | Select-Object -First 5 FullName, LastWriteTime
```

and the files under Plantoir's app data in `scheduled` (the job and its record). Do not open Plantoir before reading these: opening it could be what ran the deploy.

| Result | What it means |
|---|---|
| The deploy ran after the sign-in, by itself, and the changed page is in the folder | "Windows deploys the next time the PC is on and you are signed in" is TRUE. Write down how many minutes after the sign-in |
| It ran while the PC stood at the sign-in screen | "and you are signed in" is FALSE |
| Nothing ran within 20 minutes of the sign-in | The row is FALSE, or true only after a wait: leave the PC on for one hour more, read again, and give both times to the owner |
| It ran only when Plantoir was opened | The row is FALSE |

**3. A full shut down, only if HiberbootEnabled was 1.** The same as 2, with Shift held while choosing Shut down (Fast Startup is passed over that once; no setting changes). Event 27 of Kernel-Boot tells the two apart: boot type 0x1 is Fast Startup, 0x0 is a full start. The same table. Both must agree: if they differ, the row is not true of every PC.

**4. Asleep.** Measured on 2026-10-31 (#554): the deploy ran when the PC next woke. Not to be done again, unless 2 fails.

**5. "The deploy is cancelled, and the site stays as it is."** Do not wait a week and do not move the PC's clock. The unit classes hold it (`ScheduledRunTests`, `scheduledDeployCancellation`); nothing here rests on Microsoft's description.

**After.** Remove the scheduled deploy if one is left, check with the first `Get-ScheduledTask` line that no task is, and remove the scratch folder by its path. If any row is false, its words go back to the owner; nothing is reworded here.

## Owed elsewhere

- Help, `schedule-deploy.md`: step 4 and "the dialog says three things" in the Windows part, and "when it next wakes" (the Help writer).
- The website's Windows picture of the dialog, when pictures are next taken.
- #554 is closed, measured for sleep only: this needs an issue of its own, or that one opened again.

## For the owner to know

The dialog no longer says which section it is for: the drawing he accepted has the title "Schedule a deploy" and no row for it. Built as drawn.
