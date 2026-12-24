# The sentence names what the teacher can find, and an assistant says what to do (#1068; rulings 221.6, 221.7, 221.12)

Started 13:52 on 2026-12-24. **When a file stops a change, the sentence names what the teacher can find, and an assistant says what to do as well as why.**

| Ruling | Said | Contract, `undo.savesOfSeveralPages` in `shared-rules.json` |
|---|---|---|
| 221.6, the section's front page | "The section’s front page is locked. To unlock it, select “index” in the section’s folder in the Finder, …" and its read-only forms | `aPageLockedOrReadOnly.theFrontPage`, `.cases` |
| 221.7, an assistant, for a locked or read-only page and a full disk | The title, "Nothing was changed.", then the reason ending "ask again" | `aPageLockedOrReadOnly.asAnAssistant`, `aFullDisk.asAnAssistant` |
| 221.12, Windows only | "Plantoir doesn’t have permission to change one of this course’s files." | `aFileWithNoPermission` |

- The front page is told from its place (`isTheFrontPage`; Windows `PageIsTheFrontPage`, sent in `_meta` as `isTheFrontPage`), never from the words "Front page": a teacher's page of that name is named as itself.
- The sheet's sentences and an assistant's are written out separately; neither is made from the other. The model's copy and the teacher's change together.
- Any other cause keeps the row on the sheet and "Could not be saved: …" from an assistant.
- How a sheet draws them is untouched (221-B's). Both platforms' `asSentences` is still what a Mac sheet draws for another change being made.
- Windows' ruled sentence of 221.12 is one constant, `UndoActionStep.NoPermissionToChangeAFile`, read by `UndoActionStep.Reason` and `AssistWorkspace.ReasonItStopped`. Roll Over from an assistant stopped by the teacher's own read-only page says it too, for now: the page's own name is a question with the owner.

- A front page that only has to show another class never stops a change: it catches up after the step, on both. It stops one that writes into it, such as Make Room, which follows the class it shows to its new name. That is how the two real-page tests meet it.

**Who reaches `UndoActionStep.Reason`.** Every step with a course: the assistants' tools (add, re-date, make room, publish, curriculum mentions, How I Teach, timetable, Roll Over), Course Settings, renames (course, folder, unit word), sections added, removed or restored, courses made, removed or renamed, deploys set for later, the links checklist, the front page, Copy a Page, figure add-ons and the problems band's repair. Their files are the course's, so the sentence is true.

Steps that belong to no course (`WithNoCourse`, `WithNoWorkingFolder`), where "this course’s" would be untrue:
- A change in Settings (`AppSettings.ChangeAsAStep`): the reason is never shown.
- New Group, Rename Group, Move to Group, Start the Groups Again (`ReferenceShelfStore`): they say their own sentence, never this one.
- **Remove Group** (`CourseArchiver.TakeTheGroupOut`): the reason IS shown, in the alert that the group could not be removed, when the file that keeps the groups is read-only.
- The same file, inside a course's own step (`ReferenceShelfStore.LandAsOneStep`: Keep a Copy for Reference, a new reference course, Import Courses for Reference), when it is read-only.

No sentence was coined for the last two.

**For the Windows clerk** (written with no machine, never built). Build `windows-app/Plantoir` and the tests. Classes: `SaveThatStoppedTests`, `UndoActionStepsOnWindowsTests`, `UndoActionStepTests`, `StartOfYearTests`, `UndoStartOfYearStepTests`, `SectionVerbsTests`, `ContractTests`, `DeclinedPagesAreNamedTests`, `PublishStoppedPartWayTests`, `TimetableTests`, `UndoAddClassesStepTests`, `UndoMakeRoomStepTests`, `UndoDuplicateClassStepTests`, `UndoMenuDuplicateStepTests`, `UndoWholeUnitAndByDateStepTests`, `UndoLinksChecklistStepTests`, `UndoHowITeachStepTests`, `RolloverWebsiteTests`, `RollOverLastStepTests`, `RefusedForAnotherChangeTests`. Must-fail rows: `vm-tools/guest/221-c-mustfail.json`, 1 to 6 the Mac's, 7 to 14 Windows'.
