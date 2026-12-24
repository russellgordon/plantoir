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
- A numbered course has no units, so all of its pages are "The pages you ticked" (or "named"), never "Unit 1".
- Not tried again by itself: a read-only page, a page locked in the Finder, a full disk, and a list held by another change.
- **One copy of the course for a chain of attempts.** Try Again uses the copy the stopped attempt saved, for the menus, the links checklist and Get Ready. A copy that has gone is saved again, and so is the copy of a change begun afresh or shown again with another plan.
- Get Ready's copy is not made one that is pruned: ruling 180 and `backups.pruneCases` keep a copy saved before an action for good. With one copy for a chain, none is left over.
- When the section changed meanwhile, Get Ready's Try Again shows the list as it stands now, on both platforms.
- Add Class, when another change is still being made, says its ruled sentence (`refusedForAnotherChange.addClass`).
- `UndoWholeUnitAndByDateStepTests` pins "Unit 2, Day 5 was not published. Nothing was changed.", which is not another change under way: the page in the way there is a hidden record, which has no row. It stays.

**For the owner: another change is still being made.** These five say only their title and "Nothing was changed." Proposed first paragraphs, each followed by "Wait a moment for it to finish, then try again.":

| Place | Proposed |
|---|---|
| Publish | "Unit 3 could not be published because another change to ICS3U is still being made." Several pages: "The pages you ticked could not be published because another change to ICS3U is still being made." |
| Hide | "Unit 3 could not be hidden because another change to ICS3U is still being made." Several pages: "The pages you ticked could not be hidden because another change to ICS3U is still being made." |
| Links checklist | "The pages you ticked could not be published because another change to ICS3U is still being made." |
| Duplicate | "The page could not be duplicated because another change to ICS3U is still being made." |
| Get Ready | "ICS3U Section 1 could not be made ready for the start of the year because another change to ICS3U is still being made." |

When Plantoir cannot tell which course the other change is in, each ends "because another change is still being made.", as the ruled ones do.

**For the owner: words coined here, not yet ruled.** Unchanged until he rules.

- One page: "Unit 1, Day 1 was not published." and "Unit 1, Day 1 was not hidden."
- Several pages hidden: "The pages you ticked were not hidden."
- Several pages, asked of an assistant: "The pages you named were not published." and "The pages you named were not hidden."
- A club: "Room was not made for meetings.", "The meetings were not re-dated." and "The meeting was not added."
- The section's front page in the row: "Could not be saved: Front page"
- An assistant's form: "Unit 3 was not published. Nothing was changed. Could not be saved: Unit 3, Day 2."
- Several classes added at once by an assistant still read "The class was not added."

**A page that is itself locked or read-only (ruling 216; review M1).** These sheets say ruling 216's sentence in place of the row, on both platforms, and Try Again goes in once it is put right. The cause is told by the check Roll Over and Undo use: `UndoRefusal.problemOfTheFileItself(at:)` on the Mac, `UndoSwap.IsRefusedForBeingReadOnly` on Windows. Contract: `undo.savesOfSeveralPages.aPageLockedOrReadOnly`.

- An assistant's words are unchanged ("Could not be saved: Unit 3, Day 2."): ruling 216's sentence ends "Then choose Try Again.", which an assistant does not have. For the owner, if he wants them to say more.
- A locked front page reads "“Front page” is locked. To unlock it, select it in the Finder…", but its file there is named "index". For the owner, with the coined "Front page" above.
- **A full disk** is unchanged: the title, "Nothing was changed." and the row "Could not be saved: Unit 3, Day 2", with Cancel and Try Again. It does not mention the disk. The owner is being asked on page six.

**Set aside:** the same course changed from another window between a stopped attempt and its Try Again. Try Again then uses a copy from before that other change.

**For the Windows clerk** (written with no machine, never built). Classes: `SaveThatStoppedTests`, `SectionVerbsTests`, `PublishStoppedPartWayTests`, `StartOfYearTests`, `StartOfYearCloseTests`, `UndoStartOfYearStepTests`, `UndoLinksChecklistStepTests`, `LinksChecklistRefusedCopyTests`, `UndoMakeRoomStepTests`, `UndoDuplicateClassStepTests`, `UndoMenuDuplicateStepTests`, `UndoAddClassesStepTests`, `UndoWholeUnitAndByDateStepTests`, `InsertClassesTests`, `DeclinedPagesAreNamedTests`, `RolloverWebsiteTests`, `BackupStoppedTests`, `ARefusedCopyTests`, `FolderRenameRefusalTests`, `DialogTitleScanTests`, `RefusedForAnotherChangeTests`, `RollOverLastStepTests`, `QuestionDialogScanTests`, `BackupOccasionTests`, `SubjectMenuLayoutTests`. Build the app project `windows-app/Plantoir` too. Must-fail rows: `vm-tools/guest/1068-b2b-mustfail.json`.
