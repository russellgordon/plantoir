# 225-J: a course or a club that cannot be renamed is called by its own name (#1031; ruling 225.9)

Started 2026-12-24, 22:01. Branch `issue/1031-could-not-be-renamed`, from `int/74-fifteenth-window` 11d788380. Both computers.

**A course or a club that cannot be renamed is called by its own name in the title, and by no word for what it is.**

## Premise check

- True at the base. The Mac had two titles, chosen by the code (`CourseRenamer.swift` 193, 194); Windows had the same two (`CourseRenamer.cs` 18, 21) and "Course is busy." at the click in FOUR places (`SidebarPane.xaml.cs` 3165, 3171, 3177, 3184), the fourth for an assistant's session.
- This replaces 222.13's title for a club (`1031-club-rename-and-class-folder.md`). The class folder's half of that note (222.14) stands.

Apple, Alerts, Content, read live 2026-12-24: "Write a title that clearly and succinctly describes the situation." and "As much as possible, describe what happened, the context in which it happened, and why." Microsoft, Dialog controls, read live the same day: "Present the message, error, or blocking question as simply as possible."

## What changed

- **Contract** (fd7a3bcea). `couldNotRename` says "{course} could not be renamed."; `saysForAClub` and `titlesOnWindowsAlone.courseBusy` go; the example of a title that is no sentence is "Could not restore". `courseBusyNow` is not touched.
- **Mac.** `CourseRenamer.couldNotRenameTitle(course:)`, given `displayCode`, the name the sidebar shows, of the course as it was before the rename.
- **Windows (written, not built).** `CourseRenamer.CouldNotRenameTitle(course)` at all five refusals; `AlertTitles.CourseBusy` is gone, since nothing else read it.
- **Help.** `rename-remove.md` no longer quotes a fixed title: "An alert says the course could not be renamed." Its entry in `controls.json` goes. The entry `renameCourseCouldNotRenameClub` once owed for a club's title is not needed: there is no such title now.

No picture was taken: only the words of a system alert changed.

## Run

2026-12-24, 23:24 to 23:30, through `xlock.sh`. Red first over six classes, with "Could not rename course" back: 4 tests failed, all new or changed. Then the same six classes green: 64 tests, 0 failures, none skipped. The four Mac rows below: all red. Help: `build_help.py --check`, 0 failures, and its twelve test files pass.

## Must fail

Mac, `vm-tools/guest/225-j-mustfail.json`: a course's old title; a club's old title; the new code in the title; a report offered beside OK. Windows, `vm-tools/guest/225-j-win-mustfail.json`, eight rows, run by `225-j-win-proof.json`: the same four, with "Course is busy." back at each of its four places.

## For the owner

- When another change to the course is still being made, the title and the text now open with the same words: "ICS3U could not be renamed." over "ICS3U could not be renamed because another change to ICS3U is still being made." The text is as it was.

## Set aside

None.
