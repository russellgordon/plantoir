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

## What 3g-3 needs

`SectionProblems.TabsShown`; `SectionCoverage.Shared` (`ReloadAsync` at the moments its remarks list, `EntryOf`, `Changed`, `NoteClickLine`); `CoverageTabDisplay.For` and `CoverageTabWording.Sentence`; `CoverageNavigation.GuardFor`/`Decide` with `GuardedSite`, `LocalPagesEnvironment.CoverageProfile` and a policy of its own (the page has only inline styles); `CoverageItem.Resolve`, then `CoverageTabTrail.ClickText`; the "looked at" event with `CoverageTabTrail.LookedText`, deleting the last ledger row. In `SectionDetailView.xaml.cs` the lines that know two tabs only: 984, 1227 to 1255, 1325.

## What 3g-4 needs

`MakeAgainAsync`, with a start that RETURNS its refusal (`CoverageStart`): `StartPreviewIfIdle` and `PressPreviewAsync` show it themselves today. `NoteOwnRunEnded` and `AbandonRefresh` as the page leaves, `AbandonEveryRefresh` at quit, `ReloadAsync(afterAMarker: true)` at the problems line. `SectionTabBar.AlertsWait`: holding the late "preview did not appear" is not built; `preview.ps1`'s two questions do not wait.

## For the clerk

Build Core, the app and the tests. Classes: `CoverageTabTests`, `SectionCoverageTests`, `SectionProblemsStoreTests`, `SectionProblemsSourceTests`, `MachineWordContractTests`, `NamedGapLedgerTests`, `ActivityTrailWiringTests`, `ContractTests`, `DateTextTests`, `PlanNavigationTests`, `LocalSiteGuardTests`. Must-fail rows: `vm-tools/guest/811-win-mustfail.json` (20). No window class and no pictures: nothing new is shown.

The page that is a file link (`itemCases`, "a page swapped for a link…") runs against the link map only.
