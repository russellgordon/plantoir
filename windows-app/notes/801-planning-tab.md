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
| Which request or link may load | `LocalSiteGuard`, `LocalPageDecision`, `PlanNavigation` | none: slice 2 |
| Showing a page; Back, Forward, Reload; the plan's look | `PlanningTab.ChoiceForPage`, `PlanningAssets` | none: slice 3 |
| "looked at a course's unit plans" | text only; event held under #801 | none: slice 3 |
| Open in Browser | `PlanInTheBrowser`; event held under #820 | none: slice 4 |
| Plan a Unit; the Revise greeting naming the plans | `PlanAUnit`, `UnitPlans.ToMention`; event held under #801 | none: slice 5 |
| The share bar | none on `dev` | `PlanShareBarView` on `issue/824-share-puts-back-win`; slice 1 keeps its place |

## The slices, in order

No slice is a release on its own. Slices 1 to 5 go out together: the greeting names the tab, and the empty tab's sentence needs its buttons.

### 1. The tabs and the list (built on this branch)
- **Invariant:** every unit plan the Mac's Planning tab lists for a course, Windows lists, by the same rule, and nothing on the Settings tab changed.
- **Mac:** `CourseDetailView.swift`, `DetailTabs.swift`; from `PlanningTabView.swift` the popup, the empty state, `lookAgain`'s choice.
- **Contract:** `shared-rules.json` > `unitPlanning.tab`: `tabCases`, `choiceCases`, `words` (`tabSettings`, `tabPlanning`, `unitPopup`, `allPlans`, `emptyTitle`, `emptyDescription`), `whenItLooksAgain`.
- **Tests:** `PlanningTabTests`, `CoursePageTabsTests`; window class `PlanningTabUiTests`.
- **Leaves:** an empty `PlanArea` under the popup.

### 2. The guarded view (nothing a teacher sees)
- **Invariant:** every request of every frame is answered by Plantoir from inside one folder, or refused; if the guard cannot be put in place, nothing loads.
- **Mac:** `PlanWebView.swift`.
- **Take from the old branch:** `Views/GuardedSite.cs`, `Views/LocalPagesEnvironment.cs` and `.Arguments.cs`, `Plantoir.GuardProbe/`, `GuardedSiteTests.cs`; the small edits to `LocalSiteGuard.cs`, `PlanNavigation.cs`, `Plantoir.Tests.csproj`.
- **Contract:** `whatAPageMayRead`, `navigationCases` (23).
- **Tests:** `GuardedSiteTests`, `LocalSiteGuardTests`. New since November: `PreviewBrowserEnvironment` (#913) also makes an environment, so prove both orders in one process; pin the probe to the WebView2 version the app resolves today. It needs a real WebView2, so a Windows machine.
- **Leaves:** a class nothing calls. Coverage (#811) can take it too.

### 3. The plan on screen
- **Invariant:** the page on screen is the chosen unit's, as it is on the disk now, and the list names the page on screen.
- **Mac:** `PlanningTabView.swift` (`show`, `followThePage`, `lookAgain`, the plan bar, the cannot-show state), `PlanningAssets.swift`.
- **Contract:** `followsThePage` (7), `assetsMirror`, `whenItLooksAgain`, `trail`, `words` (`back`, `forward`, `reload`, `cannotShow…`); `activityTrail.mustRecord` "looked at a course's unit plans".
- **Work:** fill `PlanArea`; choosing an entry loads its page every time, even the one already named; carry the page across `TakeOverFrom`; one trail line for each appearance.
- **Tests:** `PlanningTabTests`, `PlanningAssetsTests`, `ActivityTrail` contract tests with the #801 hold on that event removed; `PlanningTabUiTests` (a link moves the list; a link out of the folder is refused).
- **Leaves:** the bar without Open in Browser.

### 4. Open in Browser (#820)
- **Invariant:** the default browser is handed the page on screen, only when it is a page or a PDF of this course's plans, and a press never does nothing silently.
- **Mac:** `PlanningTabView.openInBrowser`, `PlanBrowserOpener`.
- **Contract:** `openInBrowser` (23), `words.openInBrowser…`, `mustRecord` "opened a unit plan in the browser".
- **Take:** `WindowsDefaultBrowser.cs`, the edit to `PlanInTheBrowser.cs`, `PlanInTheBrowserPressTests.cs`. Remove `Reason820`. The icon is the section page's own Open in Browser icon.

### 5. Plan a Unit and the greeting (closes #790)
- **Invariant:** an assistant opened from Plantoir is told about unit plans exactly when, and in the words, the contract says.
- **Mac:** `PlanningTabView.emptyOffer` and `planAUnit`, `PlanAUnit.swift`.
- **Contract:** `app-rules.json` > `outsideAgents.planAUnit` (`buttons`, `messageCases` 6), `greetingUnitPlans` and its cases; `mustRecord` "asked an assistant to plan a unit".
- **Work:** one button for each assistant installed, Claude's first, under the empty tab's sentence; `UnitPlans.ToMention` handed to the Revise doors in `SidebarPane`. `ShownCourseName`, not `CourseName`. GitHub Copilot's button and its presence come with #884: whoever is second joins them. Remove `Reason801`.
- **Tests:** `PlanAUnitTests`, `UnitPlansGreetingTests`, `DialogTitleScanTests`; `PlanningTabUiTests` with stub assistants.

### 6. The sizes, with the share bar in (#838's part here)
- **Invariant:** the tabs and the plan's own bar stay inside the window whatever is under them.
- **Work:** after #824 is merged, the one line below; then positions read from the laid-out window at its smallest size, with a tall page and a tall share bar.
- **Tests:** `PlanningTabUiTests`, `WindowMinimumUiTests`.

## Slice 1 as built (written, not built)

- `CourseSettingsView.xaml`: a `SelectorBar` under the header, and the page's four rows moved whole into `SettingsArea`. `CourseSettingsView.Planning.cs` (new): the tabs. `PlanningTabView.cs` (new): the list, the empty tab, `PlanArea`, `ShareBarSlot`. `PlanningTab.ChoiceAfterALook` (Core, new).
- **The list is the Mac's Unit popup**, not a second kind of list: a drop-down button whose menu holds All Plans, then each unit. Its order, names and starting entry were already Core's.
- **Remembered as on the Mac:** every course's page opens on Settings. The tab and the unit last while that page is open. A page made again after an Undo takes both over.
- **A field left by the switch is written.** The keyboard goes to the tab before the settings are collapsed, so the box loses it the ordinary way (#986). There is no second path that writes.
- The keyboard stays on the tab after a choice, as on a section's page, so the arrow keys go on working; Tab goes into the tab. The old branch moved it into the plan's bar; not kept.
- The mark in the menu is a `RadioMenuFlyoutItem`. Its group name is one for each view, on the understanding that WinUI keeps one ticked item for each group name across windows (from memory; Microsoft's menus page does not say, and it is not measured).
- GitHub Copilot is not asked for: Windows has no presence for it until #884. A teacher with Copilot alone has no tabs until then.
- **Not written:** the empty tab's buttons (slice 5), so its sentence alone names the next step; the trail line (slice 3), still held under #801. Choosing a unit changes the list and shows nothing under it until slice 3.
- Microsoft's pages read 2026-12-24. Selector bar: "Use a SelectorBar when you want to let a user navigate between a limited number of views or pages and only one option can be selected at once"; its `SelectionChanged` is raised by "Left and right navigation within the SelectorBar". Buttons: "Use a DropDownButton control when the button has a flyout that contains more options"; "Be sure to specify the Placement property". Keyboard interactions: "navigation order is logical and predictable"; "All interactive controls should have tab stops". No page on empty states was read: the empty tab copies the window's own empty panes.

**Set aside, not built:** a `plan.json` that cannot be read is left out without a word on the tab, as on the Mac (reached when an assistant is stopped half way; the teacher sees one unit fewer).

**A clerk runs:** `PlanningTabTests`, `CoursePageTabsTests`, `SettingsAutosaveTests`, `CourseSettingsShapesTests`, `HarnessSourceRuleTests`, `NamedGapLedgerTests` if there is one, `ActivityTrailWiringTests`; window classes `PlanningTabUiTests`, `CourseSettingsAutosaveUiTests`, `SectionSettingsUiTests`, `ClubSettingsUiTests`, `WindowMinimumUiTests`; the 12 rows of `vm-tools/guest/801-win-mustfail.json` (10 to 12 need the window).

**Pictures:** Settings with the bar; Planning with the list closed, and open; the empty tab; Planning in dark mode; the smallest window.

## The share bar's place

`PlanningTabView` has `ShareBarSlot`, its last row. The branch for #824 fills it with one line in that view's constructor, where `course` and `workingFolder` are both in scope:

    ShareBarSlot.Child = new PlanShareBarView(course, workingFolder);

It takes no height while it is empty, and it is not there on the empty tab, as on the Mac.

## Not settled by the contract or the Mac

Nothing a teacher reads or sees in these slices is left unsettled: every word is in the contract, and each control's form on Windows follows the section page's. So there is no question for the owner. Two things for the director:

- `words.stopMessage` (sharing) still ends "Your plans stay on this Mac." It needs `{machine}`, as the owner allowed for the three Planning sentences on 2026-11-13. That is #824's, not this branch's.
- The trail line ruled on 2026-11-14 for a planning folder that is a link: brief 4a reads it as void since links stopped being supported (2026-11-27). Slice 3 is planned without it.
