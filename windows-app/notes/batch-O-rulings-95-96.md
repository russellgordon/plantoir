# Batch O, rulings 95 and 96 (2026-12-23)

Base 625016f09.

## 96 (#1069): the sentence for a restore asked for in chat goes

- Contract: `course-management.json` -> `backups.restoreWholeCourse.wording` loses `safetyCopyBlockedByAnOpenFileAssistant`, and `joins` its clause about it. `contracts/README.md` names neither, and no counted list changes.
- Windows never said it: only the ledger's hold (`NamedGapLedger`, its reason with it) goes. `RestoreWholeCourseContractTests.EveryOtherWordingKeyIsHeldByName` is red on the contract commit alone (the ledger names a key the contract no longer has).
- The Mac half: `RestoreWholeCourseWording.safetyCopyBlockedByAnOpenFileAssistant` and its line in `RestoreWholeCourseContractTests.swift` are gone too.

## 95 (#526): not built, the question goes back

The ruling was asked on "the Mac allows it today". It does not. With the offline assistant open on Section 2 of ICS3U, the Mac greys Revise With Claude on the whole course, Section 1 included:

- `CourseActivity.reviseUnavailableReason` compares the course and the folder, never the section, for the outside doors; `SidebarView` and the click's refusal pass `sectionNumber: nil`.
- `DoorCourseHoldTests.testAClickIsRefusedWithTheMenuBypassed` pins the refusal, and `shared-rules.json` -> `doorCourseHold.reviseCases` states it ("the in-app assistant is open on this course: the Claude door names that window", with `onWindows` saying Windows greys too).
- What reads the other way is one `subjectMenus` case, whose situation lists only `localAssistant` in `reviseBlocked` while its `why` says the local assistant is open on another section. That situation is not one the Mac gathers.

Ruling 102 (2026-12-23) withdraws 95: Revise With Claude stays greyed for the whole course on both. That case now blocks all four Revise items; no app code changes.
