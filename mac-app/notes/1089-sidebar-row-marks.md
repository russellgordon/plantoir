# #1089: the one mark on a section's row (Mac half)

Started 05:50 on 2026-12-24, hard stop 07:45. Base `origin/int/69-tenth-window` 6466fb53b.

## Premise

- Before this, a row could show the warning and the clock together, and nothing for work under way.
- Leaving a section ends the preview that window was showing (`SectionDetailView`, `onDisappear`). So the glasses are mostly seen on the section in front, or on a section open in another window, or on one another program previews.
- Every deploy that reached every destination already writes `.publish_state/section<N>.json` with its time, whoever ran it. That is the checkmark's fact; nothing new is written by a deploy.
- "Finished building" is the end of `PreviewBuildWait`, which since #1011 ends when the page answers after the landed line. Nothing else was added to know it.

## The rule

`contracts/app-rules.json` -> `sidebarRowMarks`. Ruling 127 gives spinner, checkmark, glasses. Chosen here, not ruled: the places of the warning and the clock. A scheduled deploy that failed is deploy news like the checkmark, and the newer shows; problems and the clock are standing marks and come after the glasses.

## Guidance read live (Apple HIG, 2026-12-24)

- Progress indicators: "Spinners are small and unobtrusive, so they’re useful for asynchronous background tasks, like retrieving messages from a server."
- Sidebars: "A sidebar's row height, text, and glyph size depend on its overall size, which can be small, medium, or large." So the marks are symbols and the system's small spinner, with no fixed point size.
- Accessibility: "Offer visual indicators, like distinct shapes or icons, in addition to color". Each mark is its own shape.

## What Windows must build

1. The pure rule in `Plantoir.Core` (facts in, one mark out), run against every `sidebarRowMarks.cases` row, and `courseRow.cases`.
2. The facts: this app's deploys, preview builds and preview leases; other programs' leases that NAME the section, `publish` before `build` before `preview`; `publishedAt` of `.publish_state/section<N>.json`; the stopped scheduled deploy's time; problems; the scheduled time. Read them; keep no flag. The row must be read again when each changes.
3. The seen times: the last seen deploy's own `publishedAt` for each working folder, course and section, kept in the app's own state folder, with the moment they were first kept; moved on when a section is selected and when it is left (closing the window and changing the working folder included); copied on Rename Course. `seen.sequences`.
4. The words: `words`, `words.deployedCases` (the pointer's tip and the automation name, the same phrase).
5. `SidebarPane.xaml`: ONE mark in place of today's separate badge, warning and ring columns on a section row, in a place of one size that is always kept, 20 by 20 for the ring. Fluent glyphs for glasses and a checkmark, chosen by Microsoft's guidance.
6. A folded course's row: the ring while any of its sections is busy. A section of a course kept for reference shows the ring and the glasses too, since it can be previewed.

**Windows tests red until then:** none known, but see "Changed after review". No existing Windows test reads `sidebarRowMarks`, and the only other contract change is prose (`sectionProblems.sectionMarker.rule`). The Windows writer adds the tests above. `SidebarPane` still shows the warning and the clock together until then.

## Changed after review: Windows must match

- A course kept for reference never wears the checkmark: the stamp in its folder is the original's, copied with it. The rule takes a new fact, `keptForReference`; with it, `deployedAt` is not read. Its previews still show. One new row in `sidebarRowMarks.cases` ("a course kept for reference, copied with the original's deploy stamp"): Windows' case reader must read `keptForReference`, and is red until it does.
- `file-formats.json` `workLease` (lines 4 and 6, three case names) and `shared-rules.json` `declining.sections` (how to run a case, one case name) now say that Windows writes and reads the sixth line and still declines by the whole course until #868. Words only; no expectation changed.
- Mac only: a preview given up on after ten minutes hands its lease back when its run ends. Windows: check that the same path does.

## Set aside (not built)

- An Undo running in another copy of Plantoir holds a `build` lease naming the section for a moment, so its row would say "Building the preview" meanwhile.
- A deploy typed in Terminal shows the spinner (its lease names the section) and no checkmark after, because it writes no stamp.
- A working folder moved in the Finder loses its seen times: deploys since the feature arrived show their checkmarks once more.

## Proof

Mac classes green at 05:59: SectionRowMarkTests, SectionProblemsTests, LeaseWatcherTests, PreviewLeaseTests, SectionRunsTests, ScheduledDeployTests, RowMenusLeaveOutTests, FolderRenameGreysRowMenuTests, SidebarWidthTests, SidebarDeleteKeyTests, CourseActivityTests, AccessibilityTreeTests, ActivityTrailWiringTests. The tests were written with the code and were NOT seen red first: the seven rows of `vm-tools/guest/mac-1089-mustfail.json` are owed. The rows were drawn off screen, in dark, to a picture and looked at; no real preview or deploy was watched in the app, and VoiceOver was not run.
