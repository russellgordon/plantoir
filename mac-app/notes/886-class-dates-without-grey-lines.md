# 225-D: Class Dates without its grey lines (#886; ruling 225.4)

Started 2026-12-24, 22:01. Branch `issue/886-class-dates-without-grey-lines`, from `int/74-fifteenth-window` 11d788380.

**Class Dates opens with its title and no sentence that explains; only the line that says which command asked for the dates stays.**

## Premise check

Holds. Both sentences were one maker on each computer (`AssistWording.classDatesPurpose`; `ClassDatesPurpose`), drawn at the top of the sheet and of the dialog. The second one was also written out by hand in `RememberTimetablePlan.description` (`SectionTimetable.swift` 667), which an assistant's plan and its card read. On Windows no assistant's answer has it.

## Read live, 2026-12-24

- Apple, Writing: "Check each word to be sure it needs to be there. If you can use fewer words, do so."
- Microsoft, Writing style: "Users scan text, and will often skip over larger blocks of words entirely."

## What changed

- **Contract.** `assist-wording.json`: `classDatesPurpose` and `classDatesPurposeForAMeeting` go.
- **Mac.** The sheet's title stands alone in the 52-point band every other sheet has. With a reason it keeps the two-line shape, so `SheetTitle` takes `showsExplanation`. An assistant's plan ends at where the dates came from, or at what they replace.
- **Windows (written, not built).** The form begins with the route picker, or with the reason, which now has an automation id (`sectionScheduleReason`) for the window tests.

Other grey lines in the sheet (how to write the dates, what a Google Sheet sends, what the source box is for) were not on the page and stay.

## Help

`class-dates.md` says itself that the dates travel with the course. Its two pictures, `class-dates-1` and `class-dates-2`, have never been taken (`awaiting_capture` in `help/scenes.json`), so none is to be retaken; they are to be taken from a build with this branch in it.

## Run

2026-12-24, through `xlock.sh`. Red first: the four new or changed tests, with the old code back. Then eleven classes, 149 tests, 2 skipped (they take the front to press real keys), 2 failures, both faults of the new tests themselves: a sheet's title is read as a heading's name, not its value, and the club in the test already has dates on file. Corrected, and those two classes run again: 42 tests, 0 failures. The eight rows of `vm-tools/guest/225-d-mustfail.json` are all red, rows 1 to 5 and 8 after the correction.

No picture was taken: the title's height and the space under it are measured by `testClassDatesLeavesNoGapWhereTheSentenceWas`.

## Owed

- Windows: the classes and rows of `vm-tools/guest/225-d-win-proof.json`.
