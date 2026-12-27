**Invariant:** an answer about class dates is in the contract's words and uses the course's own noun (class or meeting).

# A day with no class is answered in the contract's words (#1214), and what stopped of #1031

Written by reading on 2026-12-27, with no machine: not built, no test run.

## #1214

- `AssistWorkspace.ClassesOn` refuses with `noClassOnThatDay`: the model's copy in the class form in every course (#267), the teacher's in the course's noun. The menu's own sentence (`noClassOnFromTheMenu`) is unchanged.
- Windows' old sentence, with the first and last class dates in it, is gone, and so is what recognised it (`ClassDatesDialogWords.HasNoClassOn`): nothing else produced it. The dates card now knows the answer in the course's own noun only.
- An outside assistant no longer reads the range of dates in this answer; the contract's sentence says how to see them, as on the Mac.

Tests: `ClassDatesSayWhyTests.ADayWithNoClassIsAnsweredInTheContractsWords` reads the contract's own example. Four older tests held the old sentence and now hold the contract's. `ClassFolderMembershipTests` used the range as a second proof that a handout is no class; the line above it, which lists the class pages, proves the same.

## #1031: four sentences stopped, one already gone

None of these four is in `contracts/`, so each still says "class" to a club:

| Sentence | Where |
|---|---|
| "No class can be on or after {day} and also before {day}." | `AssistWorkspace.PlanPublish` |
| "another program, such as a syncing service, is using this section’s class dates. Try again in a moment." | `TimetableMemory.WhyTheClassDatesCouldNotBeRead` |
| "this section’s class dates could not be read. Windows said: …" | the same |
| "this section’s class dates could not be read." | the same |

The Mac has no twin to follow: it does not refuse the first (its plan says nothing would change), and has none of the other three. `classDatesOnFileUnreadable` is about contents that are not dates, not a refused read.

The fifth, "{course} Section {section} has {N} classes on {day}", went when every class of a day came to be published (ruling 222.4). What stands at that place now counts pages.

Documentation 09 and 12 already describe the stopped rename ("A rename that was stopped says why, with Try Again").
