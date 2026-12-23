# Batch I1: five small Windows issues (2026-12-23)

Started 02:28, hard stop 03:43. Base `dev` a7b41b4c2.

- **#890.** `ReferenceCourseUpkeep.TurnOffItsDeploys`: a turn-off Task
  Scheduler refuses writes `scheduled deploy could not be turned off`, a line
  for each section still set. The event is NEW in
  `shared-rules.json` → `activityTrail.mustRecord` with no `appliesOn`: the Mac
  has the same silent case (`ScheduledDeployCleanup.cancel` returns `unstopped`
  and `ReferenceCourseUpkeep.bringUpToDateInBackground` drops it) and owes the event.
  The line is written once per launch for each working folder, course and
  section, and forgotten once that section is no longer set (the contract's
  `oncePerLaunch`, whose cases are played as data): the memory is one for the
  app, forgets and adds in one step under a lock, and is asked after every
  reading. Each section is turned off on its own (`CancelFor` stops at the
  first refusal, and the removals need that).
- **#880.** The short label and the section labels are cleaned where they are
  read, set, saved, and written by the New Course window. A section's label is
  also trimmed after cleaning, so it reads as `labelCases` says the build shows
  it. `emojis.default` is read by neither app.
- **#860.** Measured first, by reading: the wrapper captured each build's and
  deploy's output, looked for its marker lines and deleted it, so nothing was
  kept. `Add-RunLog` now adds it to `Logs\<task name>.log` before the delete.
  Nothing caps or removes the log, as on the Mac. The one path with no capture
  file (the `folder-problems` folder cannot be made) still keeps nothing.
- **#808.** `Exclude` (`__pycache__`, `.pyc`, `.pyo`) on all four recipe folders, and `check-no-bytecode.ps1`,
  run by `publish.ps1` before it signs or packages.
- **#952.** `deploy.ps1`'s step 4 is `deploy.sh`'s, with its plain dash, and so is
  the Cloudflare token's step 6.
