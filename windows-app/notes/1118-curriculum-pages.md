# Curriculum pages and dates (#1118, ruling 190)

- Shared build: `_date_curriculum_pages_no_class_brings` gives the first day of class to every curriculum page no visible, dated class links to directly, in the build's copy only. Cases: `class-planning.json` -> `datingNonClassPages.curriculumPages`.
- Windows: a re-date and a Roll Over (one plan, `AssistWorkspace.PlanReDate`) no longer plan, write or count a curriculum page: not as a year-round page, not when Key Links points at one, not when a class or a page it uses links to one. `ReDatePlan.CurriculumCount` had no reader left and is gone.
- The plan's list of date problems takes no notice of a curriculum page's own date. Without that, leaving them on last year's date would have made `roll_over_section` report every one as "still dated outside the course".
- `roll_over_section`'s description told an outside assistant the curriculum moves to the first day of class; it now says what `re_date_classes` says.
- The section's front page had already left the plan and the count (batch 1d).
- Mac: already left them alone (`SectionReDatePlanner.plan`); the contract's new `reportedCounts` case runs there too.

The Windows part was written on a Mac and not built there.

After the review: a hidden curriculum page the links checklist offers through another page is offered the first class's date, the day its site shows (`fromTheLinksChecklist`).

Merged on top of #991 (night of 2026-12-23): only a page that a page students can see links is offered, and this rule says only which day an offered curriculum page takes. A joint case pins both. No Windows product code changed in the merge; the Windows classes have not run on the merged tree.

Set aside, not built:
- No class in the section has a date: "the first day of class" is then the earliest date on any page, so an old handout's date can land on the curriculum pages.
- A first class whose time is near midnight in another time zone: the first day is worked out in Toronto time, so curriculum pages can show the day before or after the class's own.
- The assistant's publish plan can still write a class's day into a hidden curriculum page it publishes with the class; the site shows the first day unless the class links to it directly.
- `sync_page_dates` (outside assistants only) writes a class's day into a curriculum page the class links to, hidden classes included.
