# #890, the Mac half (2026-12-23)

- Both callers in `ReferenceCourseUpkeep` go through one helper,
  `turnOffItsScheduledDeploys`, which writes `scheduled deploy could not be
  turned off` for each section still set. Not in `ScheduledDeployCleanup.cancel`:
  a refused removal says so on screen and writes no such line.
- Once per launch for each working folder, course and section, forgotten once
  the section is no longer set (`oncePerLaunch`, nine cases, run through both
  callers). The memory is `refusedTurnOffsSaid`, main-actor state, one for the app.
- The tests refuse a turn-off for real, by making the job's plist immutable.
