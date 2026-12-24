# A change of several pages that could not be saved (#1068, piece B2b)

**In Publish Pages and Hide Pages (place 4), the links checklist (place 5), Duplicate, Make Room, Re-date and Add Class (place 6) and Get Ready for the Start of the Year (place 8), a save that stops leaves the teacher's files exactly as they were or exactly as intended, never between, and says which change was not made and which page stood in the way, with Try Again, in the same words on the Mac and on Windows.**

| Place | Mac | Windows |
|---|---|---|
| 4, publish and hide | `AssistToolRunner.refusedWhenTheSaveStopped`, `AssistPublishPlan` | `AssistWorkspace.Apply`, `ApplyWholeUnit` → `RefusalForASaveThatStopped` |
| 5, links checklist | `LinksChecklistPublisher.refusal(for:of:graph:offer:in:)`, `LinksChecklistSheet` | `RefusalForAPressThatStopped`, `LinksChecklistDialog.ShowThatTheSaveStopped` |
| 6, Duplicate, Make Room, Re-date, Add Class | `AssistToolRunner`, `ClassInsertionPlanner`, `SectionReDatePlanner`, `PlaceholderClassPlanner`; shown by `SectionVerbSheet` | `ApplyDuplicateClass`, `ApplyMenuDuplicate`, `ApplyInsertClasses`, `ApplyReDate`, `ApplyAddClasses`; shown by `SectionVerbDialog.ShowThatTheSaveStopped` |
| 8, Get Ready | `StartOfYearPreparation.Outcome.saveStopped`, `StartOfYearSheet` | `StartOfYearOutcome.SaveStopped`, `StartOfYearDialog.ShowThatTheSaveStopped` |

The words, the titles, the row and what is tried again are `contracts/shared-rules.json` → `undo.savesOfSeveralPages`, replayed by `SaveThatStoppedTests` on both platforms.

How it goes: the step is one step, all of it or none. A step the door refused has put every page back, so it is made again by itself, every quarter of a second for three seconds, when the page may be let go of. Then the sheet that ran the change says so (drawings 25 and 26), and Try Again plans again and makes the change. An assistant says the same facts as sentences.

Kept as they were: a step left part way, Get Ready's offer to restore the course (B2c), Roll Over's own sheet (#958), and "another change is under way" for Re-date and Make Room.

- On a Mac nothing holds a page against a save, so the row there is always "Could not be saved". Windows names the program when it can.
- A single page is named by its own name ("Unit 1, Day 1 was not published."), and a club reads "meetings". Both are readings of the ruled words.

**For the Windows clerk** (written with no machine, never built). Classes: `SaveThatStoppedTests`, `SectionVerbsTests`, `PublishStoppedPartWayTests`, `StartOfYearTests`, `StartOfYearCloseTests`, `UndoStartOfYearStepTests`, `UndoLinksChecklistStepTests`, `LinksChecklistRefusedCopyTests`, `UndoMakeRoomStepTests`, `UndoDuplicateClassStepTests`, `UndoMenuDuplicateStepTests`, `UndoAddClassesStepTests`, `UndoWholeUnitAndByDateStepTests`, `InsertClassesTests`, `DeclinedPagesAreNamedTests`, `RolloverWebsiteTests`, `BackupStoppedTests`, `ARefusedCopyTests`, `FolderRenameRefusalTests`, `DialogTitleScanTests`. Build the app project `windows-app/Plantoir` too. Must-fail rows: `vm-tools/guest/1068-b2b-mustfail.json`.
