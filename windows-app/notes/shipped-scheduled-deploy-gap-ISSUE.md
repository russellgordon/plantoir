# Issue text, for the director to file (label: windows)

Hold until the rehearsal in `222-d-schedule-a-deploy-in-rows.md` has run. File it only if the task `without-end` DID NOT RUN; put that result in the last section.

---

**Title:** Windows: a deploy set for later may never happen if the PC was switched off at that time (v1.6.0 to v1.9.3)

**What a teacher meets**

You set a section to deploy at 6:30 tomorrow morning and shut the PC down for the night. At 7:45 you switch it on and sign in. The deploy you set does not happen: not then, and not later in the day. Your class site stays as it was, and Plantoir does not tell you. From reading the code, the section no longer shows a deploy as set, so nothing on screen says that one was missed.

A PC that was only asleep is different: a deploy missed that way ran when the PC next woke (measured on 31 October 2026, #554).

**What to do in these versions**

Leave the PC on and awake until the deploy has gone out. If it was switched off at that time, deploy the section yourself.

**What Plantoir said**

The plan for a scheduled deploy lists "switched on, and awake" among the things that must be true, so it did not promise a deploy after the PC was switched off. It also did not say that a missed one is lost.

**Cause**

Plantoir hands the deploy to Windows Task Scheduler as a task that runs once, with "run as soon as possible after a missed start" turned on (`StartWhenAvailable`) but no end date on its trigger (`EndBoundary`). Microsoft documents that the setting then has no effect after the PC was off:

- https://learn.microsoft.com/en-us/windows/win32/taskschd/tasksettings-startwhenavailable
- https://learn.microsoft.com/en-us/troubleshoot/windows-server/system-management-components/scheduled-task-not-run-upon-reboot-machine-off

The same definition is in v1.6.0, v1.7.0, v1.8.0, v1.9.0 and v1.9.3 (`TaskScheduling.TaskXml`, read at each tag).

**Fix**

In v2.0.0, with #1179: the trigger ends a year after the deploy's time, so Windows starts a missed deploy once the PC is on and the teacher is signed in. Plantoir then deploys it, or cancels it and says so if it is later than the course allows. A deploy set before updating keeps the old task: set it again after the update.

Mac: not affected by this cause; the Mac does not use Task Scheduler.

**Seen**

(The director adds the rehearsal's result here: which VM, the date, and the two VERDICT lines.)
