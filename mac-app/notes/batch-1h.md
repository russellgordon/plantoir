# Batch 1h: Mac menus and alerts (#1008, #525, #1025)

Started 13:30 on 2026-12-23, hard stop 16:50. Branch `batch/1h-mac-menus-alerts`
from `origin/dev` 7eb114a4c. The how and why are in
`documentation/09-mac-app.md` ("Waiting for Obsidian to close (#1008)",
"Left where they are", and D48's paragraph for #1025).

HIG pages read live before the work: Alerts, Sheets, Progress indicators,
Menus, Context menus, Lists and tables.

## What Windows copies

Contract (`contracts/shared-rules.json`; Windows' suite is red until it does):

- `obsidianNeverClosedUnasked`: `waiting` (new), `couldNotOpen` (its keys are now
  title, message, likelyCauseLabel, likelyCauseValue, cancel, tryAgain;
  `didNotClose`, `notAdded` and `ok` are gone), `afterClosing` (tries, pauses,
  nine cases), `trail.openedAgainAfterCancel`, `rule` part (2).
  Classes that go red: `ObsidianNeverClosedUnaskedTests`.
  Owed in the app: wait on the end of every Obsidian process, with no limit;
  the sheet after five seconds; Cancel, and opening again if Obsidian then
  closes; five tries; the alert with Try Again; and never writing a new list
  over one that is there but cannot be read (check whether it does today).
- `subjectMenus`: the item `changeDeployTime` in `items`, in
  `layout.menus` between scheduleDeploy and cancelScheduledDeploy, in the one
  case with a schedule; `layout.reservedPlaces` is empty;
  `layout.changeDeployTime.title`. Classes that go red:
  `SubjectMenuLayoutContractTests` and the `subjectMenus.cases` test.
  Owed in the app: the item in the Section menu; the row's command loses its
  "(6:30 AM)".
- #1025 is the Mac's table alone; no contract.
