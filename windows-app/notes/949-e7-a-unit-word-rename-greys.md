# #949 E7 (Windows): a Unit word rename is known everywhere and greys what a long change greys

Started 13:25, hard stop 15:05 (100 minutes). Base 5f54b4533 (E5 head). Tests first d5aeb14f5 (12 of 14 red in VM B).

## What landed
- `CourseActivity.CourseIsRenamingItsUnitWord`; `LongChangeIsUnderWay` reads it; `LongChangeMenuReason` says
  `SpecialNames.UnitWordRenameUnderWayMenuReason` (`undo.wording.unitWordRenameUnderWayMenuReason`) third, after a
  Rename folder and a restore (the mac's `longChangeHoldReason` order).
- `BeginUnitWordRename` raises `FolderRenameChanged` as well as `UndoHoldsChanged`, begin and end, so every window
  (the assistant window's Put Back and Copy a Page listen to `FolderRenameChanged` alone) redraws.
- Readers that now know it, all through `LongChangeIsUnderWay` / `LongChangeMenuReason` (git grep): `BusyReason`
  (Rename Course, Add Section, the course and section rows' structural hold), `StructuralHoldOn` (backup and archived
  rows: Restore Whole Course, Restore from Archive), `FolderRenameUnderWayOn`, `StartOfYearGroupWaits`, `CopyAPageWaits`,
  `AssistSectionRestore.WaitsForARename` (Put Back), `SectionDetailView` (Preview, Deploy via `SectionButtons`),
  `CourseSettingsView` (`SettingsSaveState`), `MainWindow.Menus`, `SidebarPane`.
- Add Class: `AssistToolRunner` refuses `add_next_class` and `plan_add_next_class` on the menu and in the window while the
  claim is held, before the server is called: `RefusedForAnotherChange.Said(AddClass(CourseNoun, code))`. Every class
  added, as the mac's `addClassWaitsForARename` does since u7-19d (not only a new unit and a copy).
- Another program: on Windows the menu, the window and the outside doors all reach the tools through a `plantoir-mcp`
  process, so the app's claim is seen in the app's runner (above) and, by other programs, through a BUILD lease the claim
  now writes (`WorkLease.Take(..., Building)`), as the mac's `WorkLeaseRegistry` does for u7-19b. An outside assistant's
  change is held back by `OutsideChangeGate` with `AssistWording.CourseIsBeingBuilt`, not Round 21's sentence (the mac's
  outside server is held the same way). Another copy of Plantoir greys as for a build elsewhere, not with the Unit word's
  reason: a lease kind of its own would be a `file-formats.json` change. Tested: `AnotherProgramSeesTheRenamesBuildLease`.
- Claim and lease let go on every path (`using` in `UnitWordRenamer.Rename`); tested with a refused step.
- Riders: 4 `Reason899U7_22` names addClass and replaceReferenceCourse; 5 `CoursePageCopy.SkipsInTheOrderSaid`
  (refused pages, the wait, the rest) used by `CopyAPageDialog`; 6 one count for a refused delete; 7 trail line
  "deleted N backups of CODE for good, stored online only: ..." when none went to the Recycle Bin.
- Ledger let go: `Reason899U7_19c` and its row; the `addClass` skip.

## Interface
No new control and no new words: items already greyed by a Rename folder are greyed with the ruled reason. Microsoft's
guidance as read live for Win-37 and the ORDER (2026-12-17): "If a control is disabled, the associated accelerator is
also disabled."

## Proof
VM B: own six classes 67 of 67 at 6a2b37b37; the WinUI app builds (x64, exit 0). Must-fail: `vm-tools/guest/949-e7-mustfail.json`, 9 rows (not run).

## Set aside
- A whole-course restore or Rename Course confirmed in a dialog opened before the rename began, then the rename starts
  before the click: the click-time refusals ask only a Rename folder (`FolderRenameRefusal`). Trail: "word for a unit
  renamed" beside "course restored" or "course renamed" for the same course within seconds.
- A preview build in another program at the same moment as a rename here: the outside door then says the course is
  being built, which is true. No line needed.
