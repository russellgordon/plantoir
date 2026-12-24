# The course page's Planning tab on Windows (#801, with #790 and #820)

Started 2026-12-24 01:37, hard stop 05:37. Branch `issue/801-planning-tab-win` from `dev` ea4200d6d. Written with no machine: nothing here has been compiled.

## Read this first: most of it was written in November

`origin/issue/790b-planning-tab` (ef02cb9c8, 2026-11-14, about 3,000 lines, reviewed) holds the whole tab. It was never merged, because its window tests never ran. It cannot be merged now: `dev` has moved about 4,700 commits and #986 rewrote the course page (no Save, no Revert). Take its NEW files as they are (`git checkout origin/issue/790b-planning-tab -- <file>`), read each against today's code, and make its small edits to old files by hand. The wave-4 brief `2026-12-23-pm-brief-4a.md` says the same; the slices below are its three pieces, cut smaller.

## What Windows has and lacks

| | Core and tests on `dev` (#790, first half) | Window |
| --- | --- | --- |
| Reader of `plan.json`; which plans are offered, which one the tab starts on | `UnitPlans`, `PlanningTab` | slice 1 |
| The two tabs, Settings and Planning | `PlanningTab.IsShown` | slice 1 |
| The empty tab | `PlanningTabWording` | slice 1, without its buttons |
| Which request or link may load | `LocalSiteGuard`, `LocalPageDecision`, `PlanNavigation` | slice 2: `GuardedSite`, `LocalPagesEnvironment` |
| Showing a page; Back, Forward, Reload; the plan's look | `PlanningTab.ChoiceForPage`, `PlanningAssets`, `PlanningTab.AfterALook` | slice 3 |
| "looked at a course's unit plans" | the event and its lines | slice 3 |
| Open in Browser | `PlanInTheBrowser` | slice 4 |
| Plan a Unit; the Revise greeting naming the plans | `PlanAUnit`, `UnitPlans.ToMention` | slice 5 |
| The share bar | none on `dev` | `PlanShareBarView`, slice 6 |

## The slices, in order

No slice is a release on its own. Slices 1 to 6 go out together: the greeting names the tab, and the empty tab's sentence needs its buttons.

### 1. The tabs and the list (built on this branch)
- **Invariant:** every unit plan the Mac's Planning tab lists for a course, Windows lists, by the same rule, and nothing on the Settings tab changed.
- **Mac:** `CourseDetailView.swift`, `DetailTabs.swift`; from `PlanningTabView.swift` the popup, the empty state, `lookAgain`'s choice.
- **Contract:** `shared-rules.json` > `unitPlanning.tab`: `tabCases`, `choiceCases`, `words` (`tabSettings`, `tabPlanning`, `unitPopup`, `allPlans`, `emptyTitle`, `emptyDescription`), `whenItLooksAgain`.
- **Tests:** `PlanningTabTests`, `CoursePageTabsTests`; window class `PlanningTabUiTests`.
- **Leaves:** an empty `PlanArea` under the popup.

### 2. The guarded view (written, not built; nothing a teacher sees)
- **Invariant:** every request of every frame is answered by Plantoir from inside one folder, or refused; if the guard cannot be put in place, nothing loads.
- **Mac:** `PlanWebView.swift`.
- **Take from the old branch:** `Views/GuardedSite.cs`, `Views/LocalPagesEnvironment.cs` and `.Arguments.cs`, `Plantoir.GuardProbe/`, `GuardedSiteTests.cs`; the small edits to `LocalSiteGuard.cs`, `PlanNavigation.cs`, `Plantoir.Tests.csproj`.
- **Contract:** `whatAPageMayRead`, `navigationCases` (23).
- **Tests:** `GuardedSiteTests`, `LocalSiteGuardTests`. New since November: `PreviewBrowserEnvironment` (#913) also makes an environment, so prove both orders in one process; pin the probe to the WebView2 version the app resolves today. It needs a real WebView2, so a Windows machine.
- **Leaves:** a class nothing calls. Coverage (#811) can take it too.

### 3. The plan on screen (written, not built)
- **Invariant:** the page on screen is the chosen unit's, as it is on the disk now, and the list names the page on screen.
- **Mac:** `PlanningTabView.swift` (`show`, `followThePage`, `lookAgain`, the plan bar, the cannot-show state), `PlanningAssets.swift`.
- **Contract:** `followsThePage` (7), `assetsMirror`, `whenItLooksAgain`, `trail`, `words` (`back`, `forward`, `reload`, `cannotShow…`); `activityTrail.mustRecord` "looked at a course's unit plans".
- **Work:** fill `PlanArea`; choosing an entry loads its page every time, even the one already named; carry the page across `TakeOverFrom`; one trail line for each appearance.
- **Tests:** `PlanningTabTests`, `PlanningAssetsTests`, `ActivityTrail` contract tests with the #801 hold on that event removed; `PlanningTabUiTests` (a link moves the list; a link out of the folder is refused).
- **Leaves:** the bar without Open in Browser.

### 4. Open in Browser (#820) (written, not built)
- **Invariant:** the default browser is handed the page on screen, only when it is a page or a PDF of this course's plans, and a press never does nothing silently.
- **Mac:** `PlanningTabView.openInBrowser`, `PlanBrowserOpener`.
- **Contract:** `openInBrowser` (23), `words.openInBrowser…`, `mustRecord` "opened a unit plan in the browser".
- **Take:** `WindowsDefaultBrowser.cs`, the edit to `PlanInTheBrowser.cs`, `PlanInTheBrowserPressTests.cs`. Remove `Reason820`. The icon is the section page's own Open in Browser icon.

### 5. Plan a Unit and the greeting (closes #790) (written, not built)
- **Invariant:** an assistant opened from Plantoir is told about unit plans exactly when, and in the words, the contract says.
- **Mac:** `PlanningTabView.emptyOffer` and `planAUnit`, `PlanAUnit.swift`.
- **Contract:** `app-rules.json` > `outsideAgents.planAUnit` (`buttons`, `messageCases` 6), `greetingUnitPlans` and its cases; `mustRecord` "asked an assistant to plan a unit".
- **Work:** one button for each assistant installed, Claude's first, under the empty tab's sentence; `UnitPlans.ToMention` handed to the Revise doors in `SidebarPane`. `ShownCourseName`, not `CourseName`. GitHub Copilot's button and its presence come with #884: whoever is second joins them. Remove `Reason801`.
- **Tests:** `PlanAUnitTests`, `UnitPlansGreetingTests`, `DialogTitleScanTests`; `PlanningTabUiTests` with stub assistants.

### 6. The sizes, with the share bar in (#838's part here) (written, not built)
- **Invariant:** the tabs and the plan's own bar stay inside the window whatever is under them.
- **Work:** after #824 is merged, the bar in its place; then positions read from the laid-out window at its smallest size, with a tall page and a tall share bar.
- **Tests:** `PlanningTabUiTests`, `WindowMinimumUiTests`.

## Slice 1 as built (written, not built)

- `CourseSettingsView.xaml`: a `SelectorBar` under the header, and the page's four rows moved whole into `SettingsArea`. `CourseSettingsView.Planning.cs` (new): the tabs. `PlanningTabView.cs` (new): the list, the empty tab, `PlanArea`, `ShareBarSlot`. `PlanningTab.ChoiceAfterALook` (Core, new).
- **The list is the Mac's Unit popup**, not a second kind of list: a drop-down button whose menu holds All Plans, then each unit. Its order, names and starting entry were already Core's.
- **Remembered as on the Mac:** every course's page opens on Settings. The tab and the unit last while that page is open. A page made again after an Undo takes both over.
- **A field left by the switch is written.** The keyboard goes to the tab before the settings are collapsed, so the box loses it the ordinary way (#986). There is no second path that writes.
- The keyboard stays on the tab after a choice, as on a section's page, so the arrow keys go on working; Tab goes into the tab. The old branch moved it into the plan's bar; not kept.
- The mark in the menu is a `RadioMenuFlyoutItem`. Its group name is one for each view, on the understanding that WinUI keeps one ticked item for each group name across windows (from memory; Microsoft's menus page does not say, and it is not measured).
- GitHub Copilot is not asked for: Windows has no presence for it until #884. A teacher with Copilot alone has no tabs until then.
- Microsoft's pages read 2026-12-24. Selector bar: "Use a SelectorBar when you want to let a user navigate between a limited number of views or pages and only one option can be selected at once"; its `SelectionChanged` is raised by "Left and right navigation within the SelectorBar". Buttons: "Use a DropDownButton control when the button has a flyout that contains more options"; "Be sure to specify the Placement property". Keyboard interactions: "navigation order is logical and predictable"; "All interactive controls should have tab stops". No page on empty states was read: the empty tab copies the window's own empty panes.

**Set aside, not built:** a `plan.json` that cannot be read is left out without a word on the tab, as on the Mac (reached when an assistant is stopped half way; the teacher sees one unit fewer).

**A clerk runs:** `PlanningTabTests`, `CoursePageTabsTests`, `SettingsAutosaveTests`, `CourseSettingsShapesTests`, `HarnessSourceRuleTests`, `NamedGapLedgerTests` if there is one, `ActivityTrailWiringTests`; window classes `PlanningTabUiTests`, `CourseSettingsAutosaveUiTests`, `SectionSettingsUiTests`, `ClubSettingsUiTests`, `WindowMinimumUiTests`; rows 1 to 12 of `vm-tools/guest/801-win-mustfail.json` (10 to 12 need the window).

**Pictures:** Settings with the bar; Planning with the list closed, and open; the empty tab; Planning in dark mode; the smallest window.

## Slice 2 as built (written, not built)

- From the old branch, read against today's code: `Views/GuardedSite.cs` (unchanged), `Views/LocalPagesEnvironment.cs` and `.Arguments.cs`, `Plantoir.GuardProbe/`, `GuardedSiteTests.cs`, the page policy in `LocalSiteGuard.cs`.
- **The rule is the Mac's, by another road.** The Mac gives its page process the planning folder alone and blocks every load that is not a file. Here every request of every frame is answered by Plantoir at one made-up host (`https://plans.plantoir.invalid/C:/...`) from inside that folder, or refused; the browser behind it has a proxy that goes nowhere; scripts are off. Nothing is mapped and no server runs, so the section's local preview is not used. A clicked web or email link opens in the teacher's own browser or mail app; every other way out is refused.
- **New here.** The environment also keeps crash reports on the computer, as the section preview's does (#913). Taking `WEBVIEW2_USER_DATA_FOLDER` away for the one call is one function, `WithoutThePreviewsFolder`, and the probe runs that same function. `ThePreviewAndThePlansEachHaveTheirOwnBrowser` makes both browsers in one process in both orders.
- **The probe's version is still right.** `Microsoft.Web.WebView2` 1.0.3179.45 is what the newest `Microsoft.WindowsAppSDK` 1.x (1.8.260921001) asks for, read from nuget.org on 2026-12-24. The clerk checks `Plantoir/obj/project.assets.json`.
- Measured in November on the PC, not again: 35 seconds for the probe's runs, no `msedgewebview2.exe` left. Still owed from a VM: that time, that none is left, and whether the listener on 127.0.0.1 raises a firewall prompt (cancel it, never allow it, and say so).
- Microsoft's page read 2026-12-24, "Develop secure WebView2 apps": "Set `IsScriptEnabled` to `false`, if you don't expect the web content to run scripts (for example, when showing static HTML content)"; "use the `NavigationStarting` and `FrameNavigationStarting` events to check page or frame navigation, and then conditionally block the navigation".
- **#811 (Coverage) takes it as it is:** `GuardedSite.Attach` with its own guard, its own decision, `HandToTheApp`, and `LocalPagesEnvironment.CoverageProfile`.

## Slice 3 as built (written, not built)

- `PlanningTabView.cs`: the web view in `PlanArea`, made the first time a plan is shown; Back, Forward and Reload in the bar, drawn as the section page's, greyed until they can act; the sentence for a view that cannot be made. `PlanningTab.AfterALook` (Core, new) says what a look shows.
- **What a look shows.** A unit just chosen loads its plan, even the one already named. Otherwise the page on screen is read again, a correlation page or a PDF too. If that page has gone from the disk, the unit's plan; if the unit has gone, the entry the tab starts on.
- **Each look first makes the plan's look the app's own** (`PlanningAssets.Refresh`), now one at a time in the app: two windows on one course would each have counted the other's half-replaced files as failures.
- **An Undo that makes the page anew** goes on with the unit and the page of it on screen. Its Back and Forward start empty: a web view's history cannot be handed over.
- **The trail:** one line each time the tab is chosen, written once the view is made or could not be. Looks that follow write none; nor does the page an Undo makes anew. The hold on "looked at a course's unit plans" is gone; "asked an assistant to plan a unit" stays held (slice 5).
- **The web view is closed as the course's page leaves the window** or the window closes. If its browser stops, the next look makes another.
- **Keys.** The Mac puts no key on these three buttons, and its View menu's Back, Forward and Reload Page are for the section's preview only. So there is none here: Tab reaches each button and Space presses it. One difference: on the Mac, WebKit itself answers Command-[ and Command-] while the plan has the keyboard. The browser's own keys are off here (review M2), because Save As, Print and a reload that skips the look come with them.
- Microsoft's pages read 2026-12-24. Tooltips: "Toolbar controls and command buttons showing only icons need tooltips." Back: "Show the back button only when there's something in the back stack"; not followed, because the brief and the section page grey it, as Edge does. `AreBrowserAcceleratorKeysEnabled`: false turns off "Ctrl+P for Print", "Ctrl+R and F5 for Reload" and "Special keys for browser functions, such as Back, Forward, and Search". The WebView2 page under "controls" is gone (404).

**The seams.**
- Slice 6: `ShareBarSlot`. The web view has `MinHeight` 0 and takes the row that is left.

**A clerk runs** (slices 2 and 3): `GuardedSiteTests`, `LocalSiteGuardTests`, `PlanNavigationTests`, `PreviewBrowserPrivacySourceTests`, `PlanningTabTests`, `PlanningAssetsTests`, `CoursePageTabsTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `MachineWordContractTests`, and `ContractTests` for `SharedRules_ActivityTrailEvents_Exist`; window classes `PlanningTabUiTests`, `CourseSettingsAutosaveUiTests`, `WindowMinimumUiTests`, and one that shows a section preview, `PreviewStartPageUiTests`; rows 13 to 27 (27 needs the window). If `planningWebView` cannot be found by its id, say so: the control may give Chromium's own properties.

**Pictures:** All Plans on screen; a unit's plan, light and dark; Back greyed and live; the smallest window.

**Set aside, not built** (what it is; how a teacher reaches it; what could go wrong):
- A link in a plan to a file that is not there, or of a kind the tab does not show (a Word file, a zip): clicked in the plan. The browser's own error page shows; Back returns. The Mac stays on the page.
- A working folder opened by its network name (`\\server\share`): the plans say they cannot be shown.
- The browser behind the plan stops by itself: the tab is blank until the window is come back to, or Reload, Back or Forward is pressed.

## The review of slices 1 to 3, answered (written 2026-12-24, from 02:01, hard stop 06:01)

`vm-tools/briefs/2026-12-23-night-review-801-win.md`.

- **M1, a PDF drawn: a measurement owed.** Reading does not settle it. Microsoft's page for `IsScriptEnabled` says only that it "only affects scripts in the document", and neither it nor WebView2's public issues say whether the PDF viewer counts as one, or whether `WebResourceRequested` sees the viewer's own files. The Mac has no such question: WebKit draws a PDF with PDFKit, not with a page that has scripts. So the product is unchanged, and `GuardedSiteTests.AHandoutIsDrawnAndBackReturns` measures it: a handout of three red pages, opened by its `target=_blank` link, the red in the view's own picture counted, Back pressed. A red web page is counted first, so a machine where no picture can be taken is told apart from a PDF that is not drawn. If it is red for the PDF, its message prints the whole run: a `REQ refused` or `DECIDE Refuse` of an address that is not `plans.plantoir.invalid` is the viewer's own, and only that address is then let through, still answering for no file outside the planning folder; if there is none, scripts being off is the cause.
- **L1:** the new page marks one tab, not two; a bar with none chosen for a moment shows nothing else. Every Undo with nothing unsaved makes the page anew, so this was ordinary use. `AnUndoLeavesOneTabMarked`, and in the window `AnUndoOnPlanningGoesOnWithTheSamePage`. Two Undos close together keep the page too.
- **L2:** the page asked for counts as the page on screen from the moment it is asked for, and a look that ends while one is on its way leaves it alone. Reload pressed always reads again, and during a load it asks for the page coming, not the one being left. The list is redrawn only when it says something else. `ALookLeavesAPageOnItsWayAlone`.
- **L3:** Reload, Back and Forward each make another browser and bring the page back, trying once, on an environment made anew. `AStoppedBrowserIsMadeAgain`.
- **L4:** the probe closes the plans' view, waits for its browser to end, opens another; then stops that one's browser and opens a third. `ThePreviewAndThePlansEachHaveTheirOwnBrowser`.
- **L5:** `AFrameOutOfTheFolderIsRefused`, a frame to the web and one out of the folder with no page policy, and row 34. The other lines the review names (permission, sign-in, Save As, external app) still have no test.

## Slice 4 as built (written, not built)

- From the old branch: `WindowsDefaultBrowser.cs`, `PlanInTheBrowser.Press`, `PlanInTheBrowserPressTests.cs`. The button is the bar's last, with the section page's own Open in Browser icon.
- **Nothing is served.** The brief asks that only this PC can read the page. The contract and the Mac hand the browser a `file:` address, so there is no server and no port to reach.
- **The page is the one on screen**, by the view's own address at the press; the list's page only before any has loaded. The rule is asked again at the press. A refusal, or a browser that did not take the page, is an alert.
- Greyed with the reason as its tooltip, on the frame round the button, as Deploy's is (#1017); Narrator has it as the button's help text.
- The default browser is the class registered for `https`, never the file type's own app; with none, nothing is opened and the contract's sentence says so.
- **Owed by hand** (#820 item 6): Edge, Chrome and Firefox as the default, a plan opened by the button: its fonts, a link between pages, a PDF link.

## Slice 5 as built (written, not built)

- One button for each assistant installed under the empty tab's sentence, Claude's first, hidden for one that is not installed and asked again when that changes. GitHub Copilot's comes with #884, whose hold (`planAUnit.buttons`, `copilot`) stays.
- A press: Revise With's refusal first, in its own alert; then the same door as Revise With ▸ with `planAUnit.message` in place of the greeting; then the trail's line. The refusal is an alert and not a greyed button because the contract's `atTheClick` and the Mac say so.
- **It writes nothing in the teacher's folder**, as on the Mac: the assistant makes the plan. The connection's file goes in Plantoir's own data folder, as for Revise With.
- Both Revise doors now hand the plans to the greeting (`SidebarPane.UnitPlansToMention`), for a course's row, a section's row and the menu bar, so the "assistant opened" line has its clause.
- `ShownCourseName`, as the Mac. The holds under #801 and #820 are gone from `NamedGapLedger`.
- Microsoft's pages read 2026-12-24. Buttons: "Use a concise, specific, self-explanatory text that clearly describes the action"; "Expose only one or two buttons to the user at a time"; the contract's two labels are 24 and 23 characters, inside its 26. Dialogs: "Clearly identify the issue"; "Ensure that your dialog has at least one button corresponding to a safe, nondestructive action".

**A clerk runs** (this round, with the lists above): `GuardedSiteTests`, `CoursePageTabsTests`, `PlanInTheBrowserPressTests`, `PlanInTheBrowserTests`, `PlanAUnitTests`, `UnitPlansGreetingTests`, `PlanningTabTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `ContractTests`, `MachineWordContractTests`, `DialogTitleScanTests`, `HarnessSourceRuleTests`; window classes `PlanningTabUiTests` (three new tests), `FixWithButtonsUiTests` (two helpers opened to the other class), `CourseSettingsAutosaveUiTests`; rows 28 to 44 (39 and 43 need the window).

**Pictures:** a real handout of several pages opened from a plan by its link, drawn, then scrolled; the plan again after Back; the bar with Open in Browser live, and greyed with its tooltip; the empty tab with both buttons, with one, in dark mode, and at the smallest window.

**Set aside, not built:** none new.

## The two branches together (2026-12-24, from 02:23, hard stop 04:53)

Branch `batch/win-planning-and-sharing`: this one, with `issue/824-share-puts-back-win` (b1a941b1d) merged in. Three conflicts:

- `ScriptRunner.FinishRun`: #1142's order here, `ItsTreeHasGone` (#992) there. Both kept: whether the launcher's tree has gone is asked before the process is let go and before `IsRunning` goes false, so nobody told of the end reads an old answer.
- `NamedGapLedger.cs`: #823's newer reason kept; the reasons for #801, #820 and #824 are all gone, since nothing is held under them.
- `UndoWriterScanTests.cs`: `NewCourseCreator` stays at 5 (#823), and `PlanShareRunner` joins the list.

## Slice 6 as built (written, not built)

- **The bar is in its place.** `ShareBarSlot` holds a `PlanShareBarView`, kept as `_shareBar` because the tab has more to tell it than the one line did:
  - *Each look of the tab* (chosen, the window back in front, a unit chosen, Reload, an Undo) has it read the markers again. So a share made from a terminal, another website destination chosen on Settings, and a new school year reach it.
  - *It is drawn again only when it says something else*, because a redraw takes the keyboard from its buttons. The end of a run, a later try and a cleared notice are heard as before.
  - *A page made anew by an Undo* takes over its ticks and its run. Otherwise the tick for a password came off by itself, and the new bar never heard a run end.
  - *It lets go with the tab* (`LetGo`), window closing included. A late Unloaded for a bar that is back on screen, which WinUI raises, no longer leaves it deaf.
- **Its height:** half the tab at most, never over 280; the rest scrolls inside it. The Mac has no limit, and its web view gives way to nothing.
- **Its rows** are `WrapRow`: on one line while they fit, the buttons at the right; otherwise on more lines, the buttons under what the row says. Words in buttons, tick boxes and the address wrap. The empty tab's two buttons are the same row, centred; its words and buttons scroll when a small window cannot hold them.
- **Light and dark:** a change of Windows' colours while the tab is open draws the bar again.
- The icons do not grow with the text. A unit's name too long for the list's button is whole in its tooltip.
- `planShareBar` is the id of the bar's scroller: a `UserControl` has no automation peer, so the id it had was never in the tree.
- **#838, the other lines:** the tab claims no height beyond the window's (the plan is the row that is left); "Stop sharing…?" and "Share without a password?" have no default button (#824). The older-map caution is Coverage's (#811), the two-lists sheet the reference shelf's (#827) and the course-code list the wizard's.
- Microsoft's pages read 2026-12-24. Text scaling: "from 100% (the default size) up to 225%"; "enable text wrapping in any control that contains text"; "If you clip text, use a tooltip to provide the full text"; "When using font-based icons for emphasis or decoration, disable scaling on these characters." Buttons, for text that overflows: "Increase button height, and wrap text", or "stack buttons". Scroll viewer: "Whenever possible, design for vertical scrolling rather than horizontal"; "leave 16px of padding on the edge of the viewport to allow for the scrollbar."

**The largest text in a test (M5):** `AtTheLargestTextNothingOnTheTabIsCutOff` changes Windows' own text size, which is the whole computer's.
- It runs only with a second switch, **`PLANTOIR_UI_TEXT_SIZE_IN_A_VM=1`**, besides `PLANTOIR_UI_TESTS=1`. `win-proof.ps1` sets it in a VM. NEVER SET IT ON THE PHYSICAL PC. `run-ui-tests.ps1` does not set it.
- `WindowsTextSize` saves the earlier value in `%LOCALAPPDATA%\Plantoir-ui-tests\text-size-before.txt` before it writes, and deletes the file after putting it back. A file still there is a killed run's: it is put back as the test project loads and ends, before the test itself, and by `PutTextSizeBack.ps1` at the start and end of `run-ui-tests.ps1` and of `win-proof.ps1`'s window runs.
- That an app started afterwards takes the size from there is from memory, not measured. The test fails first, saying so, if the words did not grow; then set 225% by hand in Settings > Accessibility > Text size and look at the tab.

**Set aside, not built:** none new.

## Joined with `int/68-ninth-window`, and the review of the join (2026-12-24, from 03:44; written, not built)

The merge is told in `824-share-puts-back.md`. **M5** is above. **L11:** the bar forgets what it drew before it draws, so one that threw is drawn again at the next look. **L12:** row 60 of the 801 rows, a run carried over an Undo.

## For the clerk: everything owed for #801 and #824 together

This one list replaces those above. From a clean sync of `batch/win-planning-and-sharing`, in a VM.

**Switches for the window classes: `PLANTOIR_UI_TESTS=1` AND `PLANTOIR_UI_TEXT_SIZE_IN_A_VM=1`. THE SECOND IS FOR A VM ONLY, NEVER THE PHYSICAL PC.** `win-proof.sh` sets both in a VM; a script of your own must set them itself, and run `windows-app\PutTextSizeBack.ps1` before and after.

1. **Build** the app and both test projects. Check `Plantoir/obj/project.assets.json` for `Microsoft.Web.WebView2` 1.0.3179.45.
2. **The measurement, first:** `PlanAddressLookTests.OnlyTheServersOwnRefusalIsARefusedHandshake`. Green means that Windows reports the alert as the code expects. If it is red, copy its WHOLE message into the hand-back (each exception's type, number and sentence for each of the eight servers) and change nothing.
3. **Unit classes the merge touches:** `PlanAddressLookTests`, `LauncherLeaseTests`, `PlanShareLauncherTests`, `PlanShareRunnerTests`, `PlanSharePutBackTests`, `PlanShareWindowContractTests`, `ScriptRunnerLastLineTests`, `NamedGapLedgerTests`, `QuestionRowsContractTests`, `MachineWordContractTests`, `QuestionDialogScanTests`, `DialogTitleScanTests`, `HarnessSourceRuleTests`, `CoursePageTabsTests`, `UndoWriterScanTests`, `ContractTests`, `StopQuestionsContractTests`, `MachineWorkTests`, `LauncherEnvironmentTests`.
4. **The other unit classes:** `WrappedRowTests`, `PlanningTabTests`, `PlanningAssetsTests`, `GuardedSiteTests`, `LocalSiteGuardTests`, `PlanNavigationTests`, `PreviewBrowserPrivacySourceTests`, `PlanInTheBrowserTests`, `PlanInTheBrowserPressTests`, `PlanAUnitTests`, `UnitPlansGreetingTests`, `PlanShareDialogStepTests`, `StoppedSharesOwedTests`, `QuitConfirmationTests`, `SectionProblemsSourceTests`, `StartOfYearCloseTests`, `PreviewWaitWakesOnTheRunTests`, `ActivityTrailWiringTests`, `SettingsAutosaveTests`, `CourseSettingsShapesTests`.
5. **Plain tests in the window project, no desktop needed:** `Plantoir.UiTests`' `WindowsTextSizeTests`, BEFORE any window class.
6. **Window classes:** `PlanningTabUiTests`, `PlanShareUiTests`, `WindowMinimumUiTests`, `CourseSettingsAutosaveUiTests`, `SectionSettingsUiTests`, `ClubSettingsUiTests`, `FixWithButtonsUiTests`, `PreviewStartPageUiTests`. Say if `AtTheLargestTextNothingOnTheTabIsCutOff` was skipped: the second switch was then not set. Afterwards `TextScaleFactor` is as it was and `text-size-before.txt` is gone. If `planningWebView` cannot be found by its id, say so.
7. **Must-fail rows:** `801-win-mustfail.json` 1 to 63 (10 to 12, 27, 39, 43 and 54 to 58 need the window; 61 and 62 are in the window project); `824-win-mustfail.json` 1 to 62.
8. **Pictures,** each in light and in dark: Settings with the tabs; Planning with the list closed, and open; a unit's plan with the bar before a share; the bar after a share with a password, and with the notice that plans may still be open; Stop Sharing's question with its rows, with an address and with none; the empty tab with both buttons, and with one; the bar with Open in Browser greyed and its tooltip. At the smallest window, with text at 100% and at 225%: the plan with the bar, and the empty tab. One of the tab with Windows' colours changed while it was open. A handout of several pages opened from a plan, scrolled, and the plan again after Back. The share's dialog after Quit Anyway.
9. **Look and say:** how long `GuardedSiteTests` takes, that no `msedgewebview2.exe` is left, whether its listener raises a firewall prompt (cancel it). By hand, with Edge, Chrome and Firefox as the default (#820 item 6): Open in Browser on a plan, its fonts, a link and a PDF.

Not the clerk's: `verify-deploy.ps1`'s plans leg, not yet written.

## Not settled by the contract or the Mac

Nothing a teacher reads or sees in these slices is left unsettled: every word is in the contract, and each control's form on Windows follows the section page's. So there is no question for the owner. One thing for the director:

- The trail line ruled on 2026-11-14 for a planning folder that is a link: brief 4a reads it as void since links stopped being supported (2026-11-27). Slice 3 is written without it.
