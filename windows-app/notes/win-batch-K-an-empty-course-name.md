# Batch K on Windows: an empty course name stays empty (rulings 48, 52, 84)

Started 06:52 on 2026-12-23; hard stop 08:22. Branch `batch/K-win-rulings-48-52-84` on the Mac half, 5bb705548. VM B.

- The rule is in `documentation/12-windows-app.md`, "A course may have no name".
- 48: `SavedSettings.CouldNotBeReadToDeploy` drops "and save".
- Removed: `PanelWords.DefaultSiteName`, `WizardDefaults.FallbackCourseName` (nothing read it), `AutoFillCourseName`.
- Read the name itself still, on purpose: the two boxes, the grade warning beside them ("The course name already includes ...", about what is typed), and what a new course is written with.
- A course to import whose settings cannot be read is listed by its folder alone, with no dash after it, as on the Mac.
- `contracts/README.md` names no Windows test for `whenEmptied` yet; that row is the director's.

## Proof (VM B, 2026-12-23)
- Red at `bc4cb9168`: 20 of 86 unit, 4 of 4 window tests. `AnAssistantIsToldTheNameShown...` was red there for its fixture; its real red is `65571997d` (never merged).
- Green: 652 of 653 over the settings, New Course and wording classes at `4cc4bd4d1`, the one being that fixture, then 16 of 16 of its class once fixed.
- Window tests at `4cc4bd4d1`: 18 of 19. `AnEmptiedNameStaysEmptyWhenPlantoirLeavesTheFrontAndGreysNothing` failed once (after 10 s the file still held the old name), then passed 3 of 3 alone and 2 of 2 in its class. The cause is NOT known: that run kept no logs. The test now prints the trail and any open dialog when it fails.
- The must-fail rows (`vm-tools/guest/win-batch-K-mustfail.json`, 12) have not been run.
- No window test changes a course's code while its Course Settings page is open; the form is drawn again then, and New Course's box is tested with the code changing.
