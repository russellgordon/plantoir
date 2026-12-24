# Windows text for `schedule-deploy` (draft, not built)

Read against `windows-app/Plantoir.Core/Assist/ScheduledDeploy.cs` and `windows-app/Plantoir/Views/SidebarPane.xaml.cs`.

- Remove Scheduled Deploy removes the schedule at once on Windows too, as one Undo step. The page's own steps are right on Windows.
- The plan says the same things on Windows, of a PC. The PC must be switched on and awake, not asleep, shut down or hibernating, with the lid open if closing it puts it to sleep. On battery a PC goes to sleep sooner. If the PC is asleep at the time, Windows runs the deploy when the PC next wakes, unless that is later than the limit you set.
- The Windows plan does not mention a PC that was switched off. Do not carry the page's "or switched off" sentence into the Windows text until that is read in the code or ruled.
