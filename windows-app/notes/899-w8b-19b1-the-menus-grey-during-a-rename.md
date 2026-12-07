# W8b-19b1: the menus grey what a rename holds, with the reason (#899, Windows #949)

Branch `issue/899-w8b-19b1-the-menus-grey-during-a-rename`, stacked on 19a4c (3945af6ea, which already holds `origin/dev` 986fa1187; no merge needed). Tests first 4a62ff1f2; code e5efdd13d.

## For PROGRESS

While a Rename folder's claim holds a course, every menu item the mac greys for it is greyed on Windows before the click, in every window, through the existing `structuralHold` fact (no new `subjectMenus` key, item or row):

- `CourseActivity.BusyReason` says `undo.wording.renameFolderUnderWayMenuReason` (`SpecialNames.RenameFolderUnderWayMenuReason`, pinned by key) FIRST, as the mac's `CourseActivity.structuralHoldReason` (rename first, `availableOnceTheFolderIsRenamed`). So Rename and Add Section grey on the course and section rows (menu bar, `SubjectMenuRules` line "isLive && !StructuralHold"), and the sidebar course menu's note under Add Section shows the reason, with no change to either.
- `CourseActivity.StructuralHoldOn(row, folder, code)` is the one function for a row's hold: course or section row `BusyReason(...) is not null`; backup or archived row `CourseIsRenamingAFolder` (the mac's `SidebarView` 2100 to 2106: `restoreOfABackupWaits` less the copy, which `copying` carries, and `restoreFromArchivedWaits`). `SituationFor` and the sidebar's backup and archived context menus call it.
- Items greyed, 6, each copying a mac line:
  1. menu bar Rename (course/section row): `SubjectMenuRules.swift` structuralHold via `structuralHoldReason` (`SidebarView` 2113).
  2. menu bar Add Section (course/section row): same.
  3. menu bar Restore from Backup… (backup row): `SubjectMenuRules.swift` 324 `!copying && !structuralHold`, `SidebarView` 2101.
  4. menu bar Restore from Archive… (archived row): `SubjectMenuRules.swift` 294 `!structuralHold`, `SidebarView` 2106.
  5. sidebar backup row's Restore…: `SidebarView` 215 `.disabled(restoreOfABackupWaits)`.
  6. sidebar archived row's Restore…: `SidebarView` 262 `.disabled(restoreFromArchivedWaits)`.
  The sidebar course row's Rename and Add Section already read `BusyReason` as the menu opens, so they grey with item 1 and 2's change and no edit.
- `CourseActivity.FolderRenameChanged` (static `Action`), raised outside `_gate` when a claim begins, when its swap begins (either `FolderRenameSwapBegins` or `RenameSwapBegins`, once: only on the false-to-true change), and when it ends (only when the claim was still held). Never for a refused claim, a refused swap, or a second end. Each `MainWindow` subscribes beside `SectionMenuActivity.Changed`, re-applies its menus on its own `DispatcherQueue`, and lets go on `Closed`.

## Which fact carries the backup and archived rows, and why

`structuralHold`, with the rule changed to read it, as the mac's rule does. The brief preferred the facts alone, but the archived row's rule (`Row.Archived` alone) reads no fact at all, so no fact could grey it without a rule change; and setting `copying` on a backup row during a rename would make `copying` mean more than "a copy is being zipped" (`situationKeys.copying`, and the mac keeps `situation.copying` a copy only, 2117). Windows' rule now matches the mac's two lines exactly. The contract's cases 12 to 14 set no `structuralHold` on those rows, so they replay unchanged: `SubjectMenusContractTests` and `SubjectMenuLayoutContractTests` green, unchanged.

## HIG and Microsoft lines followed

- Apple HIG, Menus (read 2026-12-06): "Show people when a menu item is unavailable. An unavailable menu item often appears dimmed and doesn't respond to interactions." Followed: every item is disabled (`IsEnabled = false`), never removed.
- Microsoft Learn, "Menus and context menus" and "Menu flyout and menu bar" (read 2026-12-06): neither page says anything about a disabled `MenuFlyoutItem` or about hiding versus disabling; the standard disabled state of `MenuFlyoutItem` is used. Followed the contract's `subjectMenus.rule`: "An item that cannot be used is GREYED, never hidden".
- The reason is shown only where Windows already shows a greyed item's reason: the sidebar course menu's disabled note under Add Section. The menu bar and the backup and archived context menus have no reason surface today, so none is shown there and none is invented.

## For documentation 12

"What W4c and W8 owe from U4b2-6": the reason under each greyed item is now said on Windows where a reason surface exists (the sidebar course menu); the menu bar has none, as before.

## Must-fail lines

`vm-tools/guest/899-w8b-19b1-mustfail.json`, five rows (each `old` occurs once at e5efdd13d): BusyReason asks the rename after preview and deploy; backup row's Restore from Backup… left enabled; archived row's Restore… left enabled; change notice not raised on end; menu reason retyped as a literal.

## Runs

VM A, one session.

- Red, at 4a62ff1f2, `FolderRenameGreysTests`: 7 failed of 9 (the pin and the other-course test pass): `BusyReasonIsTheRenameAloneWhenNothingElseHolds`, `TheChangeNoticeIsRaisedOnceOnBeginOnceOnSwapAndOnceOnEnd`, `BusyReasonSaysTheRenameFirstWhileAClaimHolds`, `RenameAndAddSectionAreGreyedOnTheCourseAndSectionRowsWhileAClaimHolds`, `RestoreFromBackupIsGreyedOnTheCoursesBackupRowWhileAClaimHolds`, `RestoreFromArchiveIsGreyedOnTheCoursesArchivedRowWhileAClaimHolds`, `TheChangeNoticeIsRaisedWhenAClaimEndsBeforeItsSwap`.
- Green, at e5efdd13d: app build succeeded (`774-app-build.ps1`); the 13 named classes 180 passed of 180.

## Left for the next piece

For the next piece (19b2, 19b3): subscribe to `CourseActivity.FolderRenameChanged`. The backup pane's and archived pane's Restore buttons, and All Backups' Restore…, do not read the rename yet (buttons, 19b2's or a later piece's; the mac's `MainWindowView` 193 and 214 and `AllBackupsView` 229 do).

## For the director

Parked: should the backup pane's and archived pane's Restore buttons and All Backups' Restore… (the mac greys all three through `restoreOfABackupWaits` / `restoreFromArchivedWaits`) be added to 19b2's list? A teacher reaches it by selecting a backup or archive of the course while its rename runs. Recommendation: yes, in 19b2, on the same `StructuralHoldOn` and the same event.

## Self-check

1. One invariant; nothing out of scope touched (no button, spinner, contract or UI class).
2. The mac's set copied exactly: six items, listed above with the mac lines.
3. One function decides the reason (`BusyReason`), the rename first; the reason by key (`SpecialNames.RenameFolderUnderWayMenuReason`, pinned by `TheMenuReasonIsTheContractsOwnByKey`). One function decides a row's hold (`StructuralHoldOn`).
4. Greyed, never hidden; no invisible control; no new surface; no confirmation.
5. The greying follows `FolderRenameChanged` (menu bar) or is read as the menu opens (context menus); no poll, no timer.
6. The tests-first commit 4a62ff1f2 compiles; red: 7 of 9, named above.
7. Every must-fail row's `old` occurs exactly once at e5efdd13d (checked by script).
8. No run left going; VM A's lock was mine and is released; VM A parked.
