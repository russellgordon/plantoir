# 785b-7: must-fail rows

For the clerk: each row in place, built, run, the failing line named, then the file restored byte for byte (`git checkout -- <file>`). Run only the named class through `vm-tools/xlock.sh`, as the brief's run line does.

## M1: the delete question names a size

- File: `mac-app/QuartzTeachers/Models/WorkspaceModel.swift`
- Exact text (once in the file): `        message += "\n\nThe courses themselves are not touched."`
- Change to: `        message += " It takes 1 KB."` on a line of its own directly above that line.
- Red: `NoBackupShowsASizeTests.testTheDeleteQuestionNamesNoSize` (the `contains("take")` assert).

## M2: the trail line names a size

- File: `mac-app/QuartzTeachers/Models/WorkspaceModel.swift`
- Exact text (once in the file): `            + " of " + courseCodes.joined(separator: ", ")`
- Change to: `            + " of " + courseCodes.joined(separator: ", ") + ", 1 KB"`
- Red: `NoBackupShowsASizeTests.testTheDeletesTrailLineNamesNoSize`.

## M3: a row's tooltip names a size

- File: `mac-app/QuartzTeachers/Views/SidebarView.swift`
- Exact text (once in the file): `        return item.subtitle(noun: workspace.classNoun(ofCourse: item.courseCode))`
- Change to:
  `        return item.subtitle(noun: workspace.classNoun(ofCourse: item.courseCode)) + " · " + ByteCountFormatter.string(fromByteCount: 1, countStyle: .file)`
- Red: `NoBackupShowsASizeTests.testNoScreenNamesABackupsSize` ("SidebarView.swift:<line> holds ByteCountFormatter").

## M4: the Help page names a size

- File: `help/pages/backups.md`
- Exact text (once in the file): `- {{control:allBackupsColumnMadeBy}}: {{control:allBackupsMadeByYou}}, or the Section or Classes menu, whichever made it, with the number of the section.`
- Change: add the line `- Size: how much room it takes.` directly below it.
- Red: `python3 help/tests/test_backups_page_names_no_size.py` from the repository root, `test_the_page_names_no_size`. No build needed.

## M5: the contract carries the kept folders' sentence

- File: `contracts/course-management.json`
- Exact text (once in the file): `        "confirmNoCourseFolder": "There is no {CODE} folder now, so nothing is replaced.",`
- Change: add the line `        "keptFoldersTake": "Folders that restores kept beside them take a further {SIZE}.",` directly below it.
- Red: `NoBackupShowsASizeTests.testTheContractCarriesNoBackupSizeSentence` ("restoreWholeCourse.wording.keptFoldersTake is still there").
