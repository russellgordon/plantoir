**Invariant:** an answer about class dates is in the contract's words and uses the course's own noun (class or meeting).

# A day with no class is answered in the contract's words (#1214), and in the course's noun (#1031)

Written by reading on 2026-12-27, with no machine: not built, no test run.

## #1214

- `AssistWorkspace.ClassesOn` refuses with `noClassOnThatDay`: the model's copy in the class form in every course (#267), the teacher's in the course's noun. The menu's own sentence (`noClassOnFromTheMenu`) is unchanged.
- Windows' old sentence, with the first and last class dates in it, is gone, and so is what recognised it (`ClassDatesDialogWords.HasNoClassOn`): nothing else produced it. The dates card now knows the answer in the course's own noun only.
- An outside assistant no longer reads the range of dates in this answer; the contract's sentence says how to see them, as on the Mac.

Tests: `ClassDatesSayWhyTests.ADayWithNoClassIsAnsweredInTheContractsWords` reads the contract's own example. Four older tests held the old sentence and now hold the contract's. `ClassFolderMembershipTests` used the range as a second proof that a handout is no class; the line above it, which lists the class pages, proves the same.

## #1031: the last four sentences

They are said only on Windows, so they are in `shared-rules.json` → `clubWords.onWindows`, each with its `ForAMeeting` twin. Not in `assist-wording.json`: the Mac writes that file from its own sentences, and its `AssistContractTests` turns red on a key it does not say.

| Key | Said by |
|---|---|
| `noClassBetweenTheseDays` | `AssistWorkspace.PlanPublish` |
| `classDatesInUseElsewhere`, `classDatesNotRead`, `classDatesNotReadWindowsSaid` | `TimetableMemory.WhyTheClassDatesCouldNotBeRead` |

- `ClassDatesNotReadException` carries both copies: its message is the model's (class), `ForTheTeacher` the course's noun. `RefusalWithNothingChanged` keeps them apart for a re-date and a rollover, and so does the refusal of a rollover whose older website record could not go back.
- `roll_over_section` answers an outside assistant only, with the class form, as before.
- The fifth sentence of the audit, "{course} Section {section} has {N} classes on {day}", went with ruling 222.4. What stands at that place counts pages.
- Documentation 09 and 12 already described the stopped rename.

Tests: `ClubWordsTests.TheWordsSaidOnlyOnWindowsAreTheCoursesOwn`, `ClassDatesSayWhyTests.ARangeThatEndsBeforeItBeginsIsRefusedInTheCoursesNoun`, `TimetableTests.AClubsTeacherReadsMeetingWhenItsDatesCouldNotBeRead` and `ARolloverStoppedByItsDatesKeepsTheTeachersWordApart`.
