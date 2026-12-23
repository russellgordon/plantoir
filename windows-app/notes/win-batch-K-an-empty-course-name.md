# Batch K on Windows: an empty course name stays empty (rulings 48, 52, 84)

Started 06:52 on 2026-12-23; hard stop 08:22. Branch `batch/K-win-rulings-48-52-84` on the Mac half, 5bb705548. VM B.

- The rule is in `documentation/12-windows-app.md`, "A course may have no name".
- 48: `SavedSettings.CouldNotBeReadToDeploy` drops "and save".
- Removed: `PanelWords.DefaultSiteName`, `WizardDefaults.FallbackCourseName` (nothing read it), `AutoFillCourseName`.
- Read the name itself still, on purpose: the two boxes, the grade warning beside them ("The course name already includes ...", about what is typed), and what a new course is written with.
- A course to import whose settings cannot be read is listed by its folder alone, with no dash after it, as on the Mac.
- `contracts/README.md` names no Windows test for `whenEmptied` yet; that row is the director's.
