# #1089: the one mark on a section's row (Windows half)

Written 06:00 to 06:10 on 2026-12-24, on `origin/issue/1089-a-sidebar-row-marks` 5c112bb53. **Written, not built:** no machine compiled or ran any of it.

## What was there

A section's row had a clock column, a warning column and a course's ring column; the clock and the warning could show together, sitting just after the name, and Narrator was never told the clock.

## What is built

- `SectionRowMark.cs`: `SectionRowMarks.For`, the one function. The order is the order of its lines: moving the warning or the clock is moving one line (with the contract's `order` and cases).
- `SectionRowFactsReader.cs`: the facts, read each time from the work's own records.
- `SectionVisits.cs`: the deploys seen, in `section-visits.json` in the app's state folder.
- `WorkLease.cs`: **a Windows lease named no section, so no other program's work could be put on a row.** A build, preview or publish lease now writes the sixth line of `file-formats.json` → `workLease.lines` when the work is one section's (the window, a deploy set for later, `plantoir-mcp`), and `Other.Sections` reads it. Only the marks use it: what a lease declines is still the whole course, which is #868's to change. `deploy.ps1` already wrote the line. A lease's text is replaced in one step when a second section joins or one ends.
  The file is the one agreed with #828 (`notes/828.md` on `batch/win-join-a`): id, name, first moment, start or empty, the assistant's key or empty, `sections 1=<moment>[@port] ...`. A course-wide lease ends after its fourth line.
- `SidebarPane.xaml`, `SidebarPane.xaml.cs`, `SidebarPane.RowMarks.cs`: one 20 by 20 place at the row's trailing edge, always kept. Narrator hears the phrase as the row's help text.
- "Finished building" is the end of the preview's build record, which `PreviewWait` (with `PreviewLanding`) ends when the page answers after the landed line.

## Guidance read live (Microsoft, 2026-12-24)

- Info badge: "The parent element of the info badge should be focusable and accessible by tab." So the row says the mark. An InfoBadge itself was not used: the accepted drawings show plain marks.
- Progress controls: a ring is for work whose "completion time is unknown". The page also says a ring blocks interaction and a bar does not; a bar does not fit a row, and the course's row already has a ring (#899).
- The glasses are a `PathIcon` drawn for Plantoir in a 12 by 12 box, the size of its neighbours' font. Segoe Fluent Icons has a pair (`Glasses2`, U+EB25); Microsoft's list for Segoe MDL2 Assets, Windows 10's icon font, has none.
- `TreeViewItem.xaml` and the default `ListViewItem` style on GitHub: the content is stretched, so a stretched row reaches the trailing edge.
- Nothing in `ProgressRing.cpp` or `AnimatedVisualPlayer.cpp` was found to read the Animation effects setting, so the ring is told: with it off it is a still quarter ring, at once (`UISettings.AnimationsEnabledChanged`, Windows 10 2004 and later; before that, 1809 being the oldest Plantoir runs on, when the window is next activated).

## The clerk's list

1. Build the solution.
2. Unit classes: SectionRowMarkTests, WorkLeaseContractTests, LauncherLeaseTests, LeaseWatcherTests, LeaseNoticeTests, SectionProblemsSourceTests, FolderRenameShownTests, PreviewWhileDeployingTests, WholeCourseRestoreInTheBackgroundTests, SectionDeployRunSourceTests, CourseRenameUnderWayTests.
3. Window classes: ProblemsTabUiTests (changed: while a preview is open its section shows the glasses, not the warning), SidebarNamesUiTests, SidebarDeleteKeyUiTests, OutsideDeployGreysUiTests.
4. Must-fail: the 19 rows of `vm-tools/guest/win-1089-mustfail.json`.
5. Pictures of the window, light and dark: a section's row with no mark, ring, checkmark, glasses, warning and clock, the row selected and not; a folded course's row with the ring; a long course code beside it. Look for: the glasses as heavy as the clock and the checkmark; the same row height in every state; the mark at the trailing edge; the ring still with Settings ▸ Accessibility ▸ Visual effects ▸ Animation effects off.

## After the review (2026-12-24, 06:49 to 07:00; hard stop 07:59)

- A course kept for reference reads no deploy stamp: `SectionRowFacts.KeptForReference`.
- `WorkLeaseContractTests.UntilAHoldIsNarrowedHere_...` is given each case's sections, so it goes red the day #868 narrows a hold.
- **Merging with `batch/win-join-a`:** `WorkLease.cs`, in `Take`: keep this branch's block (it writes `file.Body()`, which begins with `FirstFourLines`). `contracts/file-formats.json`: line 4 and line 5 of `workLease.lines` as that branch has them (every Windows lease has four lines), line 6 as this one has it, and in `bodyCases` either name; "three lines" is an older Windows Plantoir's.

## Set aside (not built)

- Two copies of Plantoir open at once each write `section-visits.json`: the last to write wins, and a checkmark one of them cleared can come back at the next opening.
- A "Deployed at" phrase turns into "Deployed on" when the window next comes to the front, not at midnight.
- A program that holds a lease from an older Plantoir names no section: no mark.
