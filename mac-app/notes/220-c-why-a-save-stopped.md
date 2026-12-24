# A change that could not be saved says why (#1068; rulings 220.1, 220.2, 220.3)

Started 12:58 on 2026-12-24. **When a change could not be saved, the message says why whenever Plantoir knows, in the ruled words, the same on both platforms, read from the contract.**

| Ruling | Said | Contract, `undo` in `shared-rules.json` |
|---|---|---|
| 220.1, a full disk | "This Mac’s disk is full. Make some room, then choose Try Again." ("Your PC’s disk is full. …"), in place of the row | `savesOfSeveralPages.aFullDisk` |
| 220.2, another change still being made: publish, hide, duplicate, get ready, and the links checklist (which publishes) | "Unit 1 could not be published because another change to ICS3U is still being made." and "Wait a moment for it to finish, then try again.", with Cancel and Try Again; a busy list names no course | `wording.refusedForAnotherChange`, `savesOfSeveralPages.anotherChange` |
| 220.3, several classes | "The classes were not added." | `savesOfSeveralPages.wording.severalAdded`, `addedCases` |

- **The disk usually fills at the Undo list, before any page.** That reason was carried only for steps made as ops (a course taken in); a step made of pages lost it on both platforms. Now carried: the Mac's `JournaledStep.noteWhetherTheListHadRoom` and `NoRoomToRecordTheStep`, Windows' `UndoOutcome.NoRoomInTheList` and `UndoStepRefusedException.TheListHadNoRoom`. There is then no page and no row.
- Another change under way is told by the error's type, never its text.
- **For 219-B (the look).** `SaveThatStoppedView.swift` is untouched. It always draws "Nothing was changed.", so for another change the three Mac sheets (`SectionVerbSheet`, `LinksChecklistSheet`, `StartOfYearSheet`) draw `SaveThatStopped.asSentences` as plain text while `isForAnotherChange`. 219-B should take that case in and remove the branch. Windows' dialogs read `AsQuestion` and needed no change.
- Windows' `_meta` cause now travels without a row (`diskIsFull`, `anotherChange`).

**For the owner, left as they were:** a locked front page is "Front page" in Plantoir and "index" in the Finder; an assistant's words for a locked page or a full disk; several classes added while another change is still being made say "The class could not be added…".

**Set aside:** the disk so full that a working folder's very first step cannot make its Undo list says no reason; on the Mac, content a page step stored before its first line failed waits for the next clean-up.

**For the Windows clerk** (written with no machine, never built). Classes: `SaveThatStoppedTests`, `RefusedForAnotherChangeTests`, `UndoAddClassesStepTests`, `UndoStartOfYearStepTests`, `UndoLinksChecklistStepTests`, `UndoWholeUnitAndByDateStepTests`, `UndoMenuDuplicateStepTests`, `UndoDuplicateClassStepTests`, `UndoMakeRoomStepTests`, `UndoTodaysClassStepTests`, `UndoActionStepTests`, `ReferenceImportDiskFullTests`, `LinksChecklistRefusedCopyTests`, `PublishStoppedPartWayTests`, `SectionVerbsTests`, `StartOfYearTests`, `DeclinedPagesAreNamedTests`, `RolloverWebsiteTests`, `RollOverLastStepTests`, `AddClassContractTests`. Build the app project `windows-app/Plantoir` too. Must-fail rows: `vm-tools/guest/220-c-mustfail.json`, 1 to 9 the Mac's, 10 to 18 Windows'.
