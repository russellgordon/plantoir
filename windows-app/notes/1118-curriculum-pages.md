# Curriculum pages and dates (#1118, ruling 190)

- Shared build: `_date_curriculum_pages_no_class_brings` gives the first day of class to every curriculum page no visible, dated class links to directly, in the build's copy only. Cases: `class-planning.json` -> `datingNonClassPages.curriculumPages`.
- Windows: a re-date and a Roll Over (one plan, `AssistWorkspace.PlanReDate`) no longer plan, write or count a curriculum page: not as a year-round page, not when Key Links points at one, not when a class or a page it uses links to one. `ReDatePlan.CurriculumCount` had no reader left and is gone.
- The plan's list of date problems takes no notice of a curriculum page's own date. Without that, leaving them on last year's date would have made `roll_over_section` report every one as "still dated outside the course".
- `roll_over_section`'s description told an outside assistant the curriculum moves to the first day of class; it now says what `re_date_classes` says.
- The section's front page had already left the plan and the count (batch 1d).
- Mac: already left them alone (`SectionReDatePlanner.plan`); the contract's new `reportedCounts` case runs there too.

The Windows part was written on a Mac and not built there.
