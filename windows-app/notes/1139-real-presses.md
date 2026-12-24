**A press a teacher makes with the mouse is made with the mouse, at a point where a pointer would really hit that control, or the test fails and names what is in the way.**

# #1139, piece 1139-0: the press (written, not built, not run)

Base: `int/74-fifteenth-window` b123540ea. No product file and no contract is changed.

## What is here
- `Plantoir.UiTests/RealPress.cs`: the rule (`RealPress`) and the real control behind it (`ControlOnScreen`). `DrivenApp.ClickMiddleOf`, `RightClickMiddleOf` (now also `inWindow`), `PressMenuItem` and `WaitAnsweringDialogs` press through it.
- Order of the looks: enabled; into view (only when it cannot be seen: its ScrollItem, else the nearest parent that scrolls); window in front (not for an open menu's item); box on screen and inside the window; pointer moved there; what is under the pointer; the box has not moved. Asked again for 5 s, then `ClickWouldMissException` with what the last look saw; sooner only when the control itself is gone. Never pressed twice.
- Counts as hitting it: the control; something inside it; the row, button or tab whose label it is; for something in a web page, the web view it is in. A button is NOT hit by hitting the row it stands in. **Wider than the brief:** a label counts even when its row has a second label, since a press there is still a press on that row.
- The faults of `win-window-reds-2.md` and `-3.md` now name themselves: "UI Automation did not answer about …", "… is gone", "… is still moving", "… is covered by …". For a key typed before the click landed there is `ClickAndWaitForTheKeyboard`: it fails with what has the keyboard instead. No older test uses it yet.
- `EndToEnd.PressMenuBarItem` and `MenuBar.Open` bring Plantoir in front before they open a menu, because its item is now pressed with the mouse.
- Pictures: `PageTablesUiTests` has the window draw itself (`WindowPicture.Save`). `FixWithButtonsUiTests` takes the window's own rectangle of the screen, because its subject is a tooltip, which the window does not draw.
- Rule tests: `RealPressRuleTests` (no window), `HarnessSourceRuleTests.TheHarnessPressesOnlyWhereAPointerWouldHit` and `.NoTestPhotographsTheScreen`. In the window: `RealPressUiTests`.

## After its first run (VM B, 1328c74a1, 2026-12-24): two reds, fixed by reading; written, not built
- **`AGreyedControlIsNotPressedAndTheRestIsNotAsked`: the test was wrong.** Every look stops at "greyed". The dialog's title is asked once, after the press is given up, for the message (LOW 3). The test now says so.
- **`ALinkInThePreviewedPage…`: the rule was wrong.** Over a link in a page the pointer finds only the pane `previewWebView`. The web view a control is IN no longer covers it, nor does a whole page (Document or Pane) between the two. A dialog, the window, another web view, or another element of the page still does; and a web view still covers what is not in it. Narrower than the brief, which let any element of the page pass: another one found under the pointer is a real cover. Elements are compared by UI Automation's `CompareElements` (runtime ids).
- The same window test now also opens About over the page, and the link must be refused.
- **In view, in a page:** after a scroll the browser tells the new places later, and the pointer's answer cannot catch an old one. The press waits until the link is told to be in sight.
- **Open menus and combo box lists:** what scrolls is looked for no further out than the menu, list or dialog, so the form behind is not moved. An item of an open combo box list is to be pressed with `PressMenuItem` (no window brought forward, no window's box); no test does so yet.
- **The message:** Plantoir's dialog over a page is no longer said to belong to another program.
- In front, enabled, gone: nothing to change for a page.

Only a run can settle:
- whether a dialog's shade over a web view is found as the dialog or window, and not as the web view (the new end of the window test);
- whether two readings of a page's box catch a smooth scroll;
- whether the pointer ever finds a deeper element of a page. If only the web view, a menu or shade drawn BY THE PAGE over a link is not seen, nor is a link broken over two lines whose middle is beside its words; the test's own check of what the click did must catch those;
- whether an open combo box list's parents lead to the box, a `Popup` or neither, and whether a menu's items say they are off screen when outside the window.

## After VM C's run (bc839077b, 2026-12-24): each red sorted; written, not built

R = a true fault of the app; H = the helper; T = the test; O = older than this branch. "By reading" is not proven: only the next run settles it.

| Red | Verdict | Evidence | Done |
|---|---|---|---|
| `ALink...`, twice; `PreviewStartPage.ATeachersClick...` | **H**, not a cover | The refusal itself says the pointer found `previewWebView`, "behind both": the link is INSIDE that view and nothing is over it. The rule compared only the NEAREST view above the link; a view standing twice above it, one inside the other, fits the message (by reading; the tree was not printed). | What was hit is asked whether it is the web view, not what is above the link |
| `AButtonUnderADialog...`, once in two | **H** | Any look in which the cover vanished could be the last word when the time ran out, and one slow look can use up the 5 s | Such a look is not an answer; and a menu press is over only when its menu has closed, so Help is not still closing |
| `MenuBarReach` (Copy a Page); `OpenRecent` (gone folder); `ReferenceGroups.AGroupIsMade...` (second Undo); row 3's About | **H**, by reading | All four: a menu's item pressed with the mouse, no refusal, nothing happened. New with this branch (`Invoke` before). `ReferenceGroups` was 5/5 on 9d2041618 without it. A click landing while a submenu opens was already seen in `ACourseIsMoved...`. Two of the four press where the pointer already rested | Two looks alike, 100 ms apart; the pointer always arrives by a movement; the menu is waited for until it closes, else "the menu did not take the press" |
| `MenuGreysUnderADialog` | **T and O** | Red with the same words on 81fe7db3d, without this branch. Its course has no Cloudflare Account ID, which greys Deploy since 4d9681912 (#1129), as meant | A folder that is there and a later class: Deploy is live and asks its question |
| `PageTables` | **T** | `Invoke` itself timed out; not a press of the helper | That button is pressed with the mouse |
| `CoverageTab.TheMapShows...` | **T**, by reading | No mouse press near it: an arrow key typed with no wait for the tab to have the keyboard | Waited for; a failure says where the keyboard is |
| `ReferenceGroups.AGroupsRow...` (folded) | **UNDECIDED** | Green on 9d2041618. The triangle is clicked by the test, not the helper. Possible product cause: `SidebarPane.Tree_Collapsed` opens a fold again when it is handled over 1 s after the click | The failure says whether the heading is open again. "Expanded" = the app's fault |
| `MyProgress.AClickOnAnotherRow...` | **UNDECIDED** | Green on 9d2041618. The file changed while the button was still down; that press is the test's own, not the helper's. Possible product cause: `MyProgressSettingsView.FollowThePress` | The failure prints the rows, keyboard and pointer |
| `MyProgress.ANewRow...` | **UNDECIDED** | Green on 9d2041618. The box had the keyboard and the typing never showed | As above |

No red shows a control a teacher could not reach, so no fault of the app is proven here.

**Rows.** The run's "3 doubtful" is row 3: it broke the menu's press too, and now breaks only the button's. 17 to 20 follow the new line; 20 proves something only once its test is green. 21 to 24 are new.

**The clerk's next run** (replaced by the list in the next section):
1. `HarnessSourceRuleTests`, `RealPressRuleTests`, `ClickRefusalRuleTests`.
2. `RealPressUiTests` FIVE times. Any red is reported, never run again to green. `ALink...` red: stop.
3. `MenuBarReach`, `OpenRecent`, `ReferenceGroups`, `MenuGreysUnderADialog`, `CoverageTab`, `PageTables`, `PreviewStartPage`, `MyProgressSettings`: three times each. `ReferenceGroups` and `MyProgressSettings` three times on the tree WITHOUT this branch too, in the same VM.
4. The other six of the fourteen, once: a press now waits longer.
5. Rows 1 to 24.

## After VM B's second run (ca6102946, 2026-12-24): the UI tests did not build; repaired by reading, not built
- **The fault.** `SectionVerbsUiTests` 532 called `CaptureTheWindowIfAsked`, which piece 0 had taken out for `WindowPicture`. #1160 (f7be513a8) added that one call on the tree in the meantime, and the merge put it in with no conflict. It asks `WindowPicture.IfAsked` now. It was the only error of that build; the app and `Plantoir.Tests` built.
- **Tree fifteen (124bfef09) is merged**, with no conflict in the text. Read again for meaning: `MenuBarUiTests`, `PageTablesUiTests`, and the tree's new or changed tests that press or take pictures. None names a helper this branch took out. `NoTestPhotographsTheScreen` and `EveryKeyATestNamesIsWatched` hold by a search; the find text of all 24 rows is still in its file once.
- **`PageTablesUiTests.OpenThePicker`:** it tried again on FlaUI's "not enabled", which `Invoke` threw. A greyed item is refused with `ClickWouldMissException` now, so it catches that.
- **`BringToFront`** (`Settings.TheAccountId…`): tried for the five seconds every press has, not five times in about one second; a refusal also names the program in front.
- **`MenuBarTitles`** (`SectionAndClasses.TheClassesMenu…`): a look not answered in time is asked again (`DrivenApp.Once`).

**The clerk, one VM at 100%, nothing else running:**
1. Build the app (x64), `Plantoir.Tests` and `Plantoir.UiTests`. Any error: stop, and copy every line.
2. `HarnessSourceRuleTests`; in `Plantoir.UiTests`, `RealPressRuleTests`, `ClickRefusalRuleTests`.
3. `RealPressUiTests` five times. `ALink…` red: stop.
4. Three times each: `MenuBarReachUiTests`, `OpenRecentUiTests`, `ReferenceGroupsUiTests`, `MenuGreysUnderADialogUiTests`, `CoverageTabUiTests`, `PageTablesUiTests`, `PreviewStartPageUiTests`, `MyProgressSettingsUiTests`, `SettingsUiTests`, `SectionAndClassesUiTests`, `CourseSettingsAutosaveUiTests` (`AChangeIsInTheFile…` alone, for its grey Undo).
5. Once each: `SectionVerbsUiTests` with `PLANTOIR_UI_CAPTURE_DIR` set (its pictures), and the tree's tests that first meet this harness: `PublishAUnitUiTests`, `DialogsAtTheSmallestWindowUiTests`, `ClassDatesPressesUiTests`, `ClubSettingsUiTests`, `MarksPoolRemovalUiTests`, `AllBackupsUiTests`, `PlanTableUiTests`, `NewCourseWizardUiTests`, `WholeCourseRestoreUiTests`, `AcceleratorUnderDialogUiTests`.
6. `ReferenceGroupsUiTests` and `MyProgressSettingsUiTests` three times on the tree WITHOUT this branch, in the same VM.
7. The other classes of step 5 of "For the clerk" below, once. Rows 1 to 24.

For 1139-1, new on the tree: `PublishAUnit` 115, 117 (`Invoke`), 65 (the square of a box: needs a press at a place of its own); `MarksPoolRemoval` 215 (a double-click).

## The brief's premises on this tree
- 160 `Invoke()`/`Click()` presses in 52 files are now 198 in 62 (without `HeldKeys`, which is no press); 45 ticks and rows in 20 files are 61 in 27.
- Course Settings already had a scroll to a button (`ShowInCourseSettings`); its loop is now `ScrollUntilSeen`, used by both.
- A tool that draws one window already existed (`WindowPicture`).
- `PressMenuItem` did use `Invoke` first, and `ClickMiddleOf` had no hit test, as the brief says.
- `CopyAPageEndToEnd` 126 is gone. The "reason for Invoke" in `NewCourseWizard` is in `OpenWizard`, above line 538.

## For the clerk (a VM, never the PC; never `PlanningTabUiTests`)
Nothing else running in the VM.
1. Build the app (x64), `Plantoir.Tests`, `Plantoir.UiTests`. This was read, never compiled.
2. Unit: `HarnessSourceRuleTests`. No window needed, in `Plantoir.UiTests`: `RealPressRuleTests`, `ClickRefusalRuleTests`, `AssertAbsentRuleTests`, `HeldKeysMessageTests`.
3. **`RealPressUiTests` first, alone, at 100%.** If it is red, stop: every other window result depends on it. Copy the refusal's words exactly.
4. `RealPressUiTests` and `PreviewStartPageUiTests.ATeachersClickIsRememberedAndTheAppsOwnReloadIsNot` at 150% and 200% (sign out and in after changing the scale; put it back). Report the printed link, window and pointer places. This answers the 150% question of `PrintablePagesUiTests` 136 to 143. By reading: `ATeachersClick…` was changed after the same day's run to click a link in the page at 150%, so a general fault in the arithmetic is doubtful; the link that failed opens a new window. Not proven.
5. Once each, the classes that press through the helper: AboutDialogLinks, AcceleratorUnderDialog, AllBackups, AssistantRemoveQuestion, ClubSettings, CopyAPageDialog, CopyAPageEndToEnd, CopyAPageEscape, CourseFolderNotOpened, CourseSettingsAutosave, CourseSettingsCaption, CourseSettingsPrinting, CoverageTab, DeployFolder, DeployedFolderInBrowser, FixWithButtons, FolderTrail, GettingReady, GuidanceAsk, GuidanceQuestionAndTheQuitQuestion, ImportForReference, LaterClassesAtDeploy, LicenceAgreement, LinksChecklist, LinksChecklistSavingACopy, ListTables, MainWindowTitle, MarksPoolRemoval, MenuBarReach, MenuGreysUnderADialog, MyProgressSettings, NewCourseClubBox, NewCourseWizard, NewReferenceCourse, OpenMenuGreysForAPreview, OpenRecent, OutsideDeployGreys, PageTables, PanelHeightUnderSqueeze, PicturesMissingDialog, PlaceholderFieldNames, PlanShare, PlanTable, PlantoirHelp, PreviewHandsLinksToTheBrowser, PreviewStartPage, PreviewThatCannotStart, ProblemsTab, PublishToFolder, PublishingDestinations, QuestionDialogKeys, RealTrailUntouched, RebuildPreviewThatStartsNothing, ReferenceCourse, ReferenceGroups, ReferenceNameTaken, RefusedEntry, RemoveAndRestoreAskNothing, RenameFolderBusy, RenameFolderGreysTheMenuBar, RenameFolderUnderWay, RenameFolderWindowClose, RestoreSectionDialog, ReturningToASectionMidDeploy (hang limit 25 minutes), ScheduledToastWithdrawal, SectionAndClasses, SectionSettings, SectionVerbs, Settings, SidebarDeleteKey, SidebarNames, SpecialFoldersHelp, StartOfYearRestoreOffer, StopByKeyboard, UpdateInstallQuit, UpdateOffer, WholeCourseRestore, WindowMinimum, WizardToPreview (each name ends in `UiTests`).
6. The rows in `vm-tools/guest/1139-win-mustfail.json` (3, 5, 20 are window tests and cost an app build each).

Any `ClickWouldMissException` is reported with its whole message. It is a finding, about the app or about a test; it is not to be retried away.

## Likeliest to go red honestly (a guess, by reading)
- **`CoverageTabUiTests` (a click on the map), `RealPressUiTests.ALinkInThePreviewedPage…`, and `PlanningTabUiTests` when someone may run it:** a web view's page may not be reached from the view's own children. The message would then name a Document "covering" it. That is the helper's fault: tell the writer.
- **`WaitAnsweringDialogs` callers:** a dialog's Close used to be pressed with another window in front. Now Plantoir comes to the front first, which could close a browser's or a second window's own state: `CourseFolderNotOpened`, `DeployedFolderInBrowser`, `ReturningToASectionMidDeploy`.
- **`OpenRecent`, `ReferenceGroups.ACourseIsMoved…`:** an item of a submenu is pressed with the mouse for the first time; the pointer passing over the first menu could close the submenu.
- **`AcceleratorUnderDialog` (Back Up Now), `RemoveAndRestoreAskNothing`, `CourseSettingsAutosave` (Edit > Undo):** a menu's item is pressed with the mouse for the first time, so the pointer rests over the window afterwards.
- **`SelectCourse` / `SelectSection` straight after a dialog's button:** a dialog that does not go within 5 s now fails there, naming itself. Before, three clicks went to it.

## 1139-1: mouse presses to convert, on this tree (line numbers after this piece; each file name ends in `UiTests.cs` but `EndToEnd.cs`)
`AcceleratorUnderDialog` 118, 156 · `AllBackups` 79, 95, 134, 152, 178 · `AssistantRemoveQuestion` 30, 69 · `ClassDatesPresses` 95 · `ClubSettings` 64, 68 · `CopyAPageDialog` 100, 120, 205, 214, 228, 265, 281 · `CopyAPageEndToEnd` 58, 60 · `CourseFolderNotOpened` 63, 65, 72 · `CourseSettingsAutosave` 345, 521 · `CoverageTab` 194 · `DeployedFolderInBrowser` 67, 108 · `EndToEnd` 143, 241 · `FixWithButtons` 134, 141, 147 · `GuidanceQuit` 47, 65 · `ImportForReference` 59, 72, 132, 161, 165, 176 · `LaterClassesAtDeploy` 79, 97, 118, 218, 279 · `LicenceAgreement` 81, 121 · `LinksChecklist` 85, 103 · `LinksChecklistSavingACopy` 64, 69 · `ListTables` 25 · `MarksPoolRemoval` 115 · `MenuBar` 95 · `NewCourseWizard` 170, 215, 444, 461, 481, 538, 640 · `NewReferenceCourse` 44, 53, 61 · `OpenMenuGreysForAPreview` 108 · `PageTables` 280, 303, 312, 368, 378, 426 · `PicturesMissingDialog` 73, 122, 127, 163, 183 · `PlaceholderFieldNames` 72 · `PlanShare` 63, 71 · `PlanTable` 95, 325, 332 · `PreviewStartPage` 174, 202, 205 · `PreviewThatCannotStart` 40, 64 · `PrintablePages` 128 · `ProblemsTab` 73, 177, 198, 201, 257, 261, 403, 513, 604, 606, 612 · `PublishingDestinations` 92 · `QuestionDialogKeys` 98, 179, 218, 225 · `RealTrailUntouched` 69 · `RebuildPreviewThatStartsNothing` 30 · `ReferenceCourse` 112, 184, 225 · `ReferenceGroups` 62, 74 · `ReferenceNameTaken` 79, 102, 116, 175, 315, 324 · `RefusedEntry` 75, 141 · `RemoveAndRestoreAskNothing` 204 · `RenameCourseUnderWay` 148 · `RenameFolderBusy` 135, 166, 175, 224 · `RenameFolderCancel` 100, 109, 116 · `RenameFolderClose` 86, 95 · `RenameFolderGreysTheMenuBar` 139, 148 · `RenameFolderUnderWay` 255, 264 · `RenameFolderWindowClose` 147, 157 · `RestoreSectionDialog` 128, 136, 145 · `ReturningToASectionMidDeploy` 98 · `SectionVerbs` 39, 253, 297, 509 · `Settings` 32, 135 · `SpecialFoldersHelp` 57, 301, 326, 359 · `StartOfYearClose` 110, 153 · `StartOfYearRestoreOffer` 81 · `StopByKeyboard` 102, 243, 271, 347, 360, 385, 387, 391, 395, 396, 467, 543, 573, 577, 584 · `UpdateInstallQuit` 84 · `WholeCourseRestore` 72, 179, 317, 403, 464, 561, 583, 688, 701, 777, 785, 810, 827, 849, 865, 875 · `WizardToPreview` 46, 48, 63, 145.

Also there, found by this piece: clicks of the mouse that skip the hit test, `CopyAPageDialog` 187, `RenameCourseUnderWay` 102 and `RenameFolderUnderWay` 150, 178 (use `RightClickMiddleOf(row, window)`), `MyProgressSettings` 79 (a double-click: needs a twin). Deliberate points beside a middle, to keep: `ReferenceGroups` 111, `RefusedEntry` 107.

Keep, each with its line of why: `DeployFolder` 58, 72, 98, `EndToEnd` 183, `AcceleratorUnderDialog` 181 (Windows' own window); `StopByKeyboard` 358 (for a screen reader); `PrintablePages` 144 until step 4 is answered. The scan that refuses a new unexplained `Invoke` belongs at the end of 1139-1: it would be red until then.

## 1139-2: ticks, switches and rows, on this tree
`ClassDatesPresses` 84 · `CourseSettingsAutosave` 84, 93, 513 · `FixWithButtons` 113, 117, 127, 128 · `LaterClassesAtDeploy` 138, 179, 204, 244 · `LicenceAgreement` 33 · `LinksChecklist` 93 · `LinksChecklistSavingACopy` 68 · `ListTables` 31 · `MarksPoolRemoval` 114, 170, 183, 187 · `MyProgressSettings` 195, 197, 220 · `NewCourseWizard` 284, 286, 360, 370 · `NewReferenceCourse` 127 · `PageTables` 125, 244, 279, 367, 425 · `PlaceholderFieldNames` 92 · `PlanShare` 41, 94 · `PlanTable` 108, 405 · `PlanningTab` 123, 306, 316 · `PreviewStartPage` 97, 107 · `PrintablePages` 44 · `PublishingDestinations` 140, 142 · `RealTrailUntouched` 101 · `ReferenceGroups` 271 · `SectionSettings` 130 · `SectionVerbs` 72, 191, 196, 246, 333, 340, 397, 456 · `Settings` 31 · `SpecialFoldersHelp` 293 · `StopByKeyboard` 219, 241.

## The review (`2026-12-24-review-1139-0.md`), answered
- **M1, fixed.** A cover that closes while it is looked at is looked at again until the 5 s are up; the control is said to be gone only when the control itself no longer answers. The two have different words.
- **LOW 1, 2, fixed.** `SelectCourse` and `SelectSection` find the row again and count a refusal as one of their three tries. `PressRowMenuItem` and `PressMenuBarItem` close a menu that still shows (Escape, only while its item is there), wait for it to go and open it again, three times at most. A GREYED item is refused once and not tried again: that is the answer.
- **LOW 3, fixed.** The dialog's title is looked for only when the press is given up.
- **LOW 4, fixed.** Paging through a form is done once in a press, for 30 s at most, and its time is not taken from the 5 s.
- **LOW 5, fixed.** The five whole-screen pictures are of the window (its own rectangle where a menu is open over it). The rule test catches `Capture.Screen`, `MainScreen` and `Rectangle` too. `SectionVerbsUiTests` had its own copy of the window picture, which left the test's thread counting pixels otherwise than the pointer's rule expects; it uses `WindowPicture` now.
- **LOW 6, 7, fixed.** `AnsweredSoFar` forgets a refusal once a dialog is answered; the comments about pixels and about a greyed press are true.
- **Not changed:** the two readings of "not moving" stay close together (no event says a slide has stopped), and the thread is not made DPI-aware before a run at 150% shows it is needed.
- Rows: 4 and 5 follow the changed line, 11 is now about the control itself, 14 to 16 are new.

## Set aside
None.
