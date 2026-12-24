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
- The button is drawn greyed: 3g-3 gives the view no `makeAgain`. `help/controls.json` still has `"windows": null` for the tab's controls, as for Planning's: Help's to fill.

## What 3g-4 needs

Pass `makeAgain` where `SectionDetailView.Coverage.cs` makes the view (`DrawTheCoverageTab`), with a catch: `MakeAgainAsync` rethrows. Ask `mayLaunch` straight before `_previewRunner` is launched, with no wait between. `ReloadAsync(afterAMarker: true)` is already called for this page's own marker, and ONLY for that one. A test that the button reaches `MakeAgainAsync` (LOW-6). `MakeAgainAsync`, with a start that RETURNS its refusal (`CoverageStart`): `StartPreviewIfIdle` and `PressPreviewAsync` show it themselves today. `NoteOwnRunEnded` and `AbandonRefresh` as the page leaves, `AbandonEveryRefresh` at quit, `SectionTabBar.AlertsWait`: holding the late "preview did not appear" is not built; `preview.ps1`'s two questions do not wait.

## For the clerk

Build Core, the app and the tests. Unit classes: `CoverageTabTests`, `SectionCoverageTests`, `SectionPageTabsTests`, `SectionProblemsStoreTests`, `SectionProblemsSourceTests`, `SubjectMenusContractTests`, `ObsidianRouteSourceTests`, `MachineWordContractTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `ContractTests`, `DateTextTests`, `PlanNavigationTests`, `LocalSiteGuardTests`. Window classes: `CoverageTabUiTests`, then `ProblemsTabUiTests` (the bar changed under it). Must-fail rows: `vm-tools/guest/811-win-mustfail.json` (30).

Pictures (one window): the map with a caution line, light and dark; the empty tab; the map at 200% text size.

The page that is a file link (`itemCases`, "a page swapped for a link…") runs against the link map only.
