# The Coverage tab's rules, words and press (#811, piece 3g-2: written, not built)

**Invariant: what the Coverage tab shows, opens and starts is decided in Core, from facts alone, exactly as `coverageTab.tab` says; a view only draws it.**

Started 2026-12-24 09:10, hard stop 11:00. Written on the Mac: nothing here was compiled or run.

- `Models/CoverageTab.cs`: the bar, the record, the link, the navigation rule, what a click opens, the tab's face, the words, the trail lines.
- `Models/SectionCoverage.cs`: each section's reading and its press of Make the Map (Again).
- `SectionProblems.TabsShown`/`TabFor`: one list of a section's tabs, now with Coverage. No view changed, and nothing calls `ReloadAsync` in the app yet, so no teacher sees a difference.
- Ledger: "asked to make a section's coverage map again" and the two `machine.usedIn` sentences are no longer owed. "Looked at a section's curriculum coverage" stays owed until the tab appears (3g-3).

## Premises that had changed

- Planning is a tab of the COURSE's page. A section's bar is Website, Coverage, Problems.
- The guarded local view, its `HandToTheApp` answer and the freshness walk from a given moment were already here (#801, #799) and are reused.

## Where Windows follows the contract and the Mac does not (by reading; for the Mac's side)

- `hasCurriculum`: the contract says a folder HOLDING an expectation page. The Mac asks for the resolved folders, which include a folder only named like a curriculum.
- After a press is abandoned while the old preview stops, the Mac's next reading of the OLD map clears "could not be made again". The contract clears it only with a later build's map.

## Piece 3g-3: the tab itself (2026-12-24, written, not built)

- `Views/CoverageTabView.cs` (the lines, the button, the guarded map), `Views/SectionDetailView.Coverage.cs` (the bar, the readings, a click on a code), and the fewest lines in `SectionDetailView.xaml(.cs)`.
- Back, Forward and Reload are off under Coverage AND Problems, on the page and in the menu bar (`SubjectMenuRules.Situation.PreviewTakesCommands`).
- A click on a code goes through `SidebarPane.OpenInObsidian`, whose new optional `chosen` page carries the click's own trail words (`PreviewedPageSource.Page.ChosenTrailWords`).
- The last ledger row of #811 is gone: the "looked at" event is written.
- Review of 3g-2: `MakeAgainAsync`'s start is given `mayLaunch`, asked once just before the launch, so a page that leaves in the middle of the start launches nothing; an old map's walk never lands on a new map; a walk that fails says "cannot tell"; the walk has a seam, and the latest-walk rule a test. `AnotherProgramIsBuilding` asks about the whole COURSE until #868, which must widen it.
- `help/controls.json`: the tab's five entries have their Windows words, from the contract.

## Piece 3g-4: Make the Map (Again) (2026-12-24, 09:36, hard stop 11:26; written, not built)

**Invariant: one press is one build of the section and no more; a press that cannot work is greyed beforehand, a start that fails is said in the tab and never over it, and a press whose page has left, or whose app is quitting, launches nothing and leaves nothing running.**

- `SectionDetailView.Coverage.cs`: `MakeTheMapAgain`, `StartForTheMap`, `NoteTheMapsBuildEnded`, `RaiseWhatWaitedForCoverage`. `SectionDetailView.xaml.cs`: `RunTheAutomatedStart` takes the tab's start; the five ends of the wait settle the press. `QuitGoingAhead` abandons the store's presses.
- A preview that was up starts again at the page last viewed (`sequenceRule`, and the mac). The end of `refresh` in the contract still says the front page: stale text, not changed here.
- Greyed also by another program's preview or copy, with the refusal's own sentence, and by this page's start before its launcher runs. The mac refuses the first in the tab.
- A folder that could not be opened (#870) waits as well, as `alertsWait` says; the mac's sheet does not wait on Coverage (`folderNotOpened`, by reading).
- The reading for another program's build is taken as its lease comes or goes, not only at the next activation.
- `AnotherProgramIsBuilding` and the grey ask about the whole COURSE until #868, which must widen both.
- Nothing is owed in a file another writer holds.

After the review of 3g-3 and 3g-4 (its lows; written, not built):

- Why a repair's Preview Again could not start waits while Coverage shows (`_repairRefusalHeldOnCoverage`), as the mac's `pendingRepairOutcome`. The contract's `alertsWait` does not name it.
- #838: `CoverageTabUiTests.TheBarAndTheMapsLinesStayInTheWindowAtEverySize` measures the bar, the lines, the button and the map in a small window.
- `CoverageTabView`'s remark no longer says drawing reads no disk: it asks for the leases.

## The navigation test's red (2026-12-24, written, not built)

`EveryNavigationIsDecidedAsTheContractSays` was red on "the map's own page" written as `file:///C:/…`. A fault in the product, not the test: .NET's `Uri.AbsolutePath` gives `C:/…` for such an address, with no slash before the drive, and `LocalSiteGuard.PathOfFileAddress` refused every path that did not begin with one. Only the `localhost` form worked, and only that form had a test. The tab was never blank for it: `GuardedSite.Show` loads the map at its served `https:` address, and WebView2 raises no navigation for a served page's link to a `file:` address (`PlanNavigation`'s remarks). `LocalSiteGuardTests.AFileAddressNamesThisPCsFile` pins the mapping; must-fail row 46.

## For the clerk

Build Core, the app and the tests. Unit classes: `CoverageTabTests`, `SectionCoverageTests`, `SectionPageTabsTests`, `SectionProblemsStoreTests`, `SectionProblemsSourceTests`, `SubjectMenusContractTests`, `ObsidianRouteSourceTests`, `MachineWordContractTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `ContractTests`, `DateTextTests`, `PlanNavigationTests`, `LocalSiteGuardTests`; for 3g-4 also `PreviewStartRecordTests`, `PreviewNavigationSourceTests`, `QuitGoingAheadTests`, `FolderRenameCloseTests`, `FolderRenameRefusalTests`, `CopyGreysPreviewAndDeployTests`, `CourseFolderNotOpenedTests`, `SectionDetailTeardownSourceTests`, `ServedPreviewEndTests`, `PreviewWaitWakesOnTheRunTests`, `PreviewWhileDeployingTests`, `DialogTitleScanTests`, `LeaseWatcherTests`. Window classes: `CoverageTabUiTests` (its new test runs a stand-in `preview.ps1`), `PreviewThatCannotStartUiTests`, then `ProblemsTabUiTests` (the bar changed under it). Must-fail rows: `vm-tools/guest/811-win-mustfail.json` (46).

Pictures (one window): the map with a caution line, light and dark; the empty tab; the map at 200% text size; the map with the refusal line under it; the greyed button with the keyboard on it.

The page that is a file link (`itemCases`, "a page swapped for a link…") runs against the link map only.
