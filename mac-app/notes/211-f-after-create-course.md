Invariant: after New Course the sidebar shows the course just made, opened at its Section 1; and Rename Course asks to close Obsidian only when that very course is open in it.

# After Create Course, and Rename Course with Obsidian open (#1165, #1166; rulings 211.13, 211.16)

- Contract: `course-management.json` → `afterCreateCourse` (5 cases) and `renamingWhileOpenInObsidian` (words, 8 cases).
- #1165, Mac: `WorkspaceModel.showNewCourse`, called once by the wizard as the finished sheet goes away, by Close or by Escape (`NewCourseCreator.takeWhatWasMade`). Escape used to leave even the example course unselected and the list unread. A course lands under the code it was given ("ICS3U 2"), so the creator keeps `landedCourseCode`.
- #1165, Windows: `AfterCreateCourse.Selects`, then the restore's `RevealTheSelection`. A course kept for reference is selected as before; its groups now open too, as on the Mac.
- With no Section 1, the lowest-numbered section.
- #1166, Mac: already asked only then. One apostrophe changed to the ruled one.
- #1166, Windows: `RenameCourseObsidianQuestion`, Remove Course's shape, through `UndoObsidianHold.ClosingObsidianAsync`. The ruled words promise to open Obsidian again, which Windows never did; now every vault opens again, the course's own last at its new place, and where they were after a failure or a changed working folder.
- #1166, Windows: with Obsidian running and nothing asked, its list is not written, because it writes its own back when it quits. The course's next Open in Obsidian adds it.
- The Windows sentence for an Obsidian that did not close is unchanged and is in no contract.
- Help already says all of this (`new-course.md`, `quick-start.md`, `rename-remove.md`): no sentence changed.

## Windows: WRITTEN, NOT BUILT. For a clerk
- Build the app, `Plantoir.Tests` and `Plantoir.UiTests`.
- Unit: AfterCreateCourseTests, RenameCourseAsksAboutObsidianTests, CourseRenameUnderWayTests, ConfirmationFolderGuardTests, ObsidianNeverClosedUnaskedTests, UndoObsidianHoldTests, RemoveCourseAsksAboutObsidianTests, RemoveAndRestoreAskNothingTests, ReferenceGroupRowTests, FolderRenameRefusalTests, ReferenceInterfaceTests, ReferenceCreationTests.
- Window: NewCourseWizardUiTests (its last check is new: Section 1 is selected).
- Must-fail: rows 5 to 8 of `vm-tools/guest/211-f-mustfail.json`; rows 1 to 4 are the Mac's.

## Set aside
- The sidebar's filter hides the new course when its text does not match: the course is selected, and its row is not on screen until the filter is cleared.

## Run on this Mac
- With rows 1 to 4 applied: `AfterCreateCourseTests` and `RenameCourseAsksAboutObsidianTests` red, as each row says. With the change: those two and nine neighbouring classes, 120 tests, green.
