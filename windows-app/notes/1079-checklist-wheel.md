# #1079 (Windows): the links checklist's wheel beside Publish, and two riders from the int-9 sweep

Branch `issue/1079-checklist-wheel-windows`, base `origin/day12/integration-11` (731944ff4). Brief `vm-tools/briefs/2026-12-12-1079-checklist-wheel-windows.md`.

## The invariant

While the links checklist saves its safety copy before Publish changes any page, a small spinning wheel beside Publish speaks `linksChecklist.wording.wheel` ("Saving a copy", Russell's round 1) to a screen reader, and Publish and Not Now are greyed, as the Mac's pm-8. The ledger row `Reason912LinksChecklistWheel` is gone.

- `LinksChecklistWording.Wheel` (const, pinned key by key by `LinksChecklistWordingContractTests`).
- `LinksChecklistDialog`: Publish's click is cancelled and runs in the press with the sheet up (`PressPublish`, off the UI thread as before); `ShowSavingACopy(true)` turns the wheel (a real indeterminate `ProgressRing`, AutomationId `linksChecklistSavingACopy`, name from the contract), greys Publish (`DialogButtons.EnablePrimary`) and Not Now (the template's CloseButton) and the rows; `Closing` is cancelled while saving (Escape). The press's finally gives everything back (`Refresh`), then `Hide`s the sheet and the sentence is told after, as before. No button-click deferral is held (the Rename folder sheet's reason, #899 W8b-19a4a). An exception other than a refusal is rethrown after the sheet closes, as it reached the caller before.
- The wheel sits at the foot of the content on the right, just above Publish: a ContentDialog's button row takes no other control (the Rename folder sheet's placement).
- Debug-only `--links-checklist-copy-holds-for-tests <file>` holds the press before anything is saved, for the UI class.

### HIG (read live, progress-indicators.json, 2026-12-12)

- "... within a text field or next to a specific control, such as a button.": the wheel beside Publish.
- "Keep progress indicators moving so people know something is continuing to happen.": an indeterminate ring, active only while saving.
- "Avoid labeling a spinning progress indicator. Because a spinner typically appears when people initiate a process, a label is usually unnecessary.": no visible text; the name is spoken only.
- No invisible control: Publish and Not Now stay the visible buttons; Enter and Escape go to them as before, and both are greyed while saving.

## Rider 1: the Section menu's kind of copy

`PublishAndRemember` called `BackUpOnceForThisConversation`, which on the window's `AssistSurface.LocalWindow` workspace made the ASSISTANT's copy ("before an assistant chat about Section N", "assistant backed up the course as ..."). It now calls `MenuBackup(course, section, SubjectMenuLayout.Menu.Section)` (the existing menu copy, given its menu as a parameter): a fresh copy at every Publish, named `_menu-section<N>` and recorded as "the Section menu backed up the course as ...", as the Mac's pm-8 (`BackupOccasion.menu(sectionNumber:inMenu: .section)`). The refusal ("Nothing was changed: " + the store's sentence or `couldNotSave`) is unchanged.

## Rider 2: Rename Course under way (premise check)

Windows' Rename Course runs `CourseRenamer.Rename` synchronously on the UI thread (`SidebarPane.xaml.cs`, about 2938), so no course rename can be seen under way and none of pm-5's three sentences can be met. Held by name: new ledger area `UndoWordingHeldHere` ("shared-rules.json → undo.wording"), rows `renameCourseUnderWay`, `renameCourseUnderWayMenuReason`, `renameCourseUnderWaySidebarRow` under #899 / v2.0.0, reason `Reason899RenameCourseUnderWay`. Read by `UndoWordingHeldHereTests` (a held key gone from the contract, or spelled as a literal in Windows code, fails naming the row). Nothing else built.

## Tests (tests-first commit 0c865453a)

- `LinksChecklistWordingContractTests.EveryKeyIsAMemberWithTheContractsWords`: red with the ledger row gone and no member.
- `LinksChecklistWheelTests` (3, source reads): the wheel named from the contract; the words in `LinksChecklistWording.cs` and in no view (the same words are also `CourseActivity.SavingACopySidebarRow`, another key's member); greying and the held close. Red on the base.
- `UndoLinksChecklistStepTests.APageThePlanCannotReadIsSaidThroughThePressAsTheMacSaysIt`: the page is now held once the press's own fresh copy is whole (store hook at `ListCopied`), since the press no longer reuses an earlier copy.
- `FolderRenameRefusalTests`: `PressPublish` is an entry point (rename asked before the deploy check and the publish).
- `LinksChecklistRefusedCopyTests.APublishSavesTheSectionMenusKindOfCopy`: red on the base (an assistant copy).
- `UndoWordingHeldHereTests`: green on the base (it reads the new rows).
- `ARefusedCopyTests.WhileGoRunsTheSheetsCancelIsGreyedAndTheSheetStaysOpen`: its links-checklist guard half rewritten (Publish now runs with the sheet up, between `ShowSavingACopy(true)` and its finally).
- UI: `LinksChecklistSavingACopyUiTests` (the wheel's Name, Publish and Not Now disabled while held; the class published once released). Passed in VM B at 732107098 under SCREEN.lock; WinUI's peer reads "Busy Saving a copy", accepted as for the Rename wheel (19b3). `LinksChecklistUiTests` passed beside it.

Runs (VM B): 1223 of 1226 in my classes plus every source-scan class at a6a0fd5ea (3 failures, all fixed in 71602f711), then the five touched classes 56 of 56 at 71602f711.

Must-fail rows: `vm-tools/guest/1079-mustfail.json` (7).

## For documentation 12

The checklist's copy on Windows is the Section menu's (`MenuBackup`), matching the Mac's pm-8; the wheel and greying match pm-8's `.savingACopy` stage, held for the whole press.

## Set aside

- Publish pressed while another window shows a dialog: WinUI allows one ContentDialog per window, so nothing new; the press keeps no deferral, so the Rename sheet's crash cannot happen here.
- The window closed (title bar) while the copy is saved: the sheet is hidden with the window; the press still finishes and publishes, and its sentence has nowhere to show. A teacher reaches it by closing Plantoir's window in the second or so the copy takes; nothing is lost, only the sentence is not seen.

## Fix round (2026-12-12 night, the PC suite on integration-13)

- `SmallBackupSentenceTests.TheTrailKeepsTheRealName`: the pin followed the code. The trail still keeps the real name: the Section menu's copy line is now `MenuBackedUpLine(menu, course.Configuration.ClassNoun, Path.GetFileName(made), …)` (the menu is a parameter since the checklist's Publish names the Section menu), so the site's marker is that call; it occurs once, and its line and the two after give no `NameAsShown(`.
- `SectionRestoreTests.OneConversationSavesOneCopyHoweverManyChangesItMakes`: not this branch. The refusal is `UndoRestoreSetAside.TheListIsBusy` (the Undo list held by another change), on a path (`PlanPublish`/`Apply`, then `AssistSectionRestore.Restore`) this branch does not touch; the class passed on the branch (VM A, 6bc7610f8, 82 of 82 with the branch's own classes) and on `origin/dev` (VM B, 731944ff4, 21 of 21). Read as the PC's known Undo-list flake (#1077's family); nothing changed.
