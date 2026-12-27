# #1179: a missed scheduled deploy goes out at the next sign-in (rulings 257.2 and 257.3)

Written on a Mac with no Windows machine: NOT BUILT and not run when pushed.
The design, what was rejected and the measurements behind it are in
`documentation/07-deployment.md`, "Nobody signed in at the moment".

## Where

- The words: `ScheduledDeploy.cs` (`DialogRows`, `WhatTheClockSaysItNeeds`, `AwakeThenWithTheLidOpen`, `WhatThePlanSaysItNeeds`), `SidebarPane.xaml.cs`, `McpInstructions.cs`, `help/pages/schedule-deploy.md`. Contract: `scheduledDeployRefusals.dialogRowsOnWindows`, `.staySignedInOnWindows`.
- The time as wide as the day: `SidebarPane.xaml.cs`, at the picker's `Loaded`, on its template's `FlyoutButton` (WinUI's template, read 2026-12-27, gives that button 456 as a StaticResource). In the picture of 2026-12-26 the box was 683 pixels at 150 percent, which is WinUI's 456.
- The task: `TaskScheduling.TaskXml` (`<Repetition>`), `StartWhatWasMissed`, `SayItHasBegun`, `HasBegun`, `TakeTheJobAway`; `ScheduledRun.Execute`; `App.xaml.cs`. Contract: `scheduledDeployCancellation.missedOnWindows`, `activityTrail.mustRecord` "missed scheduled deploy started".
- Tests: `MissedScheduledDeployTests`, `TaskDefinitionTests`, `ScheduledDeployTests`; `MenuBarReachUiTests.TheTimeToDeployLinesUpWithTheDay` measures the two boxes.

## To try on Windows

1. `TaskDefinitionTests.TheRegisteredTaskKeepsTheFourSettingsAndCarriesItsToken`: the real Task Scheduler takes the definition and gives the repetition back.
2. PC on, signed out over the time, signed in fifteen minutes later: the deploy goes out within about five minutes, Plantoir not opened, and the task is gone.
3. PC off over the time, started, signed in twenty minutes later: the same.
4. After 2 and 3, ten more minutes signed in: one "scheduled publish finished" line and one notification, no second deploy.
5. `MenuBarReachUiTests`: the time as wide as the day.
