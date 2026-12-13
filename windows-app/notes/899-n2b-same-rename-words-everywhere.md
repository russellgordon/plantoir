# #899 n2b: the same rename words everywhere (Mac)

Branch `issue/899-n2b-same-rename-words-everywhere`, from `origin/dev` 731944ff4. Round 6 Q4 (Russell, 2026-12-12): during a course rename the hover tip on a section's greyed Preview and Deploy, and the line beside the greyed Save in Course Settings, say "Available once the course rename has finished"; during a Rename folder they keep "Available once the folder rename has finished".

## Invariant

Both places take their reason from the one rule the menus use, `SidebarView.renameMenuReason(renamingTheCourse:)` (pm-5): `SectionDetailView.greyedReason(folderReadinessReason:renamingAFolder:renamingTheCourse:)` (the instance passes `workspace.courseRenameTarget(course.code) != nil`), and `CourseSettingsView.whySaveWaitsForTheRename(folderPath:courseCode:)`, which reads `CourseActivity.courseRenameTarget`. The folder's tools getting ready still wins on Preview and Deploy.

## HIG (read live)

- Offering help: "Explain the action or task the control initiates." and "As much as possible, limit tooltip content to a maximum of 60 to 75 characters". The course line is 45 characters.
- Writing: "When an error message is necessary, display it as close to the problem as possible". The Save line stays beside Save.
No control added; nothing invisible.

## For documentation 12

Windows copies it: wherever its section page greys Preview and Deploy, or its Course Settings greys Save, during a rename, the reason is `undo.wording.renameCourseUnderWayMenuReason` while the COURSE is being renamed and `renameFolderUnderWayMenuReason` during a Rename folder, from the same rule as its menus. No contract key added or changed (both sentences exist since pm-5); no Windows test turns red.

## Runs

- Tests-first c2a61d549, RED (`CourseRenameGreyedReasonsTests`, 2 tests, 6 failures): `testPreviewAndDeploySayTheCoursesLineDuringACourseRename` ("Available once the folder rename has finished" where the course's line was due, in the tip and in Deploy's help; the view does not ask `courseRenameTarget`), `testSaveSaysTheCoursesLineDuringACourseRename` (folder line during a course rename; the view still says `Text(CourseActivity.availableOnceTheFolderIsRenamed)`).
- Head: 9 classes, 113 of 113 (CourseRenameGreyedReasonsTests, UndoRenameFolderStepTests, FolderRenameGreysRowMenuTests, UndoSweepFindingsTests, CourseRenameInterfaceTests, WhileACopyIsSavedTests, FolderRenameGreysMenuBarTests, SaveEnablesTests, SectionDetailStructureTests).
- Gates: no contracts/, no scripts/: Mac gate only.

## Must-fail lines

`windows-app/notes/899-n2b-mustfail.json`.

## Set aside

None.

## Parked

None.

## Self-check

1. One invariant; files: the two views, the new test class, one updated scan assertion, documentation 09, these notes.
2. Tests-first commit compiles and was seen red.
3. Own classes and source-text readers only (`CourseRenameGreyedReasonsTests`, `UndoRenameFolderStepTests`, `FolderRenameGreysRowMenuTests`); no gate, no suite, no UI class.
4. Must-fail rows in the JSON, each `find` once; none run.
5. House style grep empty; MARK sections in the new test class.
6. No interim state, no link code; the teacher-visible change is the ruled words only.
7. No contract rows touched.
8. Set aside: none.
