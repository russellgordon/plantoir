# #991, the Windows half: the band, and Help's item

Started 16:44 on 2026-12-23; hard stop 19:34. Copied from the Mac half at d93dc4169 (`mac-app/notes/mac-991-a-problems-band.md`, 15 points).

**Invariant.** No build, deploy or opened section, and nothing the assistant does, opens a dialog about new problems or the Links to Hidden Pages list; lines at the top of that section's page say so. The list opens only from a press (Review…, or the section menu's item).

## Guidance
- Apple, Alerts and Feedback: the Mac notes quote them, read the same day.
- Microsoft, InfoBar, read live 2026-12-23: "Use an InfoBar control when a user should be informed of, acknowledge, or take action on a changed application state." and "additional action buttons can be added via custom content and will appear below the message."

## Decisions
- The two lines wear the InfoBar's colours, border and icons but are not InfoBars: an InfoBar puts one button beside its message, and WinUI's own peer speaks when a new page's bar opens, so a section opened again would be heard again.
- Counts and what Narrator was told live in `SectionProblems`, not in the page, which is made again at each selection.
- One rule for Review… and the menu bar's item: `SubjectMenuRules.StartOfYearGroupWaits`.
- When a line goes with the keyboard on one of its buttons, focus moves to the other line's Dismiss, else Preview.
- Undo and Redo of Dismiss stay on the section's page with no new code: a step that names a section already selects it on Windows (`UndoResultShown`).
- Help > Publishing and Deploying opens `https://plantoir.app/help/publish-and-deploy.html` in the browser: `help/README.md` fixes the form `/help/<id>.html`, `help/outline.json` the id. #840 puts `/help/` on the site; it must be live before the release.
- `publishingAndDeployingExplained` is now read by neither app. It is still in `contracts/assist-wording.json` and `AssistWording.cs`; this half changes no contract.

## Set aside
- Dismiss answers the offer on disk at the press; a page added by a build this window has not read yet is answered too (as on the Mac).
- If the answers file cannot be written, Dismiss leaves the line and says nothing (as on the Mac).

## Runs (VM A, 2026-12-23)
- Unit, own classes and the contract, Undo and menu classes: 421 passed, 1 skipped.
- Windows driven for real: `ProblemsTabUiTests`, `LinksChecklistUiTests`, `LinksChecklistSavingACopyUiTests`, `MenuBarReachUiTests`: 8 of 9; the ninth clicked a tab before the new page was laid out, now waits for the tab's box, and passed on the next run.
- Red with all six breaks of `vm-tools/guest/win-991-a-problems-band-mustfail.json` in one throwaway build: 7 failures, at least one per break. With the list opened from the reading, `OpeningTheSectionShowsTwoLinesAndOpensNothing` is red too.
- Not checked: Narrator heard, dark theme or a narrow window looked at, the assistant or a scheduled deploy driven on screen.

## Fix round (17:35, after the review of a6e4aac4e)
- **The assistant's deploy (W-M2).** It runs in `plantoir-mcp` and held only a build lease, which its rebuild holds too, so nothing on Windows said "deploy". `AssistWorkspace.Deploy` now also holds the publish lease, as the section page and a deploy set for later do (`file-formats.json` -> `workLease.kinds.publish`; its Windows sentence, "Windows' window ... scheduled publish writes none today", is out of date). `CourseActivity.IsBeingDeployed` reads it, and Review…, the menu bar, the right-click menu and the list's own checks all ask it. Before this, Publish in the list was not refused during the assistant's deploy either.
- What else follows from the lease: the menu bar's Publish Pages, Hide Pages and their neighbours grey during such a deploy (the same `Deploying` fact), and so does the deployed folder's Open in Browser; Copy a Page into the course is refused.
- **Not live in one case.** A lease raises no event. If an outside assistant starts or ends a deploy while the window stays in front, Review… and the menus change only at the next activation, redraw or turn of the assistant's window; Preview and Deploy already behave so. Following it live needs a watcher on `courses/.internal/activity`; none exists, and none was built.
- Each Dismiss is named "Dismiss: " and its line for Narrator; the text on screen is still Dismiss.
- **Difference from the Mac, for the director (W-L7).** An Undo of a sibling section alone greys neither Review… nor the menu item on Windows; the contract says "moving part of it", and the Mac greys them. `UndoNothingStartsWhileUndoingTests.ASiblingSectionStaysFree` pins the Windows rule for the group's other item, Get Ready.
- **Written, not built:** see the commit. Must-fail rows added for each new test.
