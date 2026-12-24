# Windows: the sweep's findings on trees 62 and 63 (2026-12-23 night)

Started 20:42; hard stop 22:42. Branch `fix/sweep-62-63` from `origin/int/63-fourth-window` 281c290e5. Findings: `vm-tools/briefs/2026-12-23-night-sweep-62-63.md`.

## Item 1: a full Cloudflare account (#723), pushed first. WRITTEN, NOT BUILT

- The mac half is whole: `FailureExplainer.cloudflareAccountFullExplanation`, asked after the folder copy and before the rate limit, and played by its contract test. The lines come from the shared `scripts/deploy.py`, which `deploy.ps1` runs too, so nothing else is owed here.
- `FailureExplainer.CloudflareAccountFullExplanation`: the same marker, the same place in the order, three lines lifted as three paragraphs.
- Classes for a clerk: `ContractTests`, `FailureExplainerTests` (in `ParsingTests.cs`).
- Must-fail rows: `vm-tools/guest/fix-sweep-62-63-mustfail.json`, 3 rows, not run.
- Cloudflare's code 8000027 itself stays unproven (documentation/07-deployment.md).

## Item 2: stale statements, and the unread sentence (one commit per piece of the sweep)

- 1g, 1l, 1h and #991's documents and contract notes, as the sweep lists them. `workLease.kinds.publish`: the code comments were right; `ScheduledRun.cs` takes a publish lease beside its build lease.
- Doc 12's list of dialog-slot waits now has six places: the checklist's 300 ms wait and the assistant's 300 ms were gone from the code too.
- `publishingAndDeployingExplained` is out of the contract, both apps and `MenuVoiceTests`; `publishingAndDeployingTitle` stays (the Help item's title). No sentence on screen changes.
- Mac, 2026-12-23: AssistContractTests, MenuVoiceTests, SectionProblemsTests, ObsidianWaitingTests, ObsidianNeverClosedUnaskedTests, WorkLeaseDecliningTests, FailureExplainerTests: 111 passed. Python: `test_contracts.py`, `test_deploy_cloudflare_project.py`, `help/tests`, `build_help.py --check` pass.
- Windows classes for a clerk besides item 1's: `SectionProblemsContractTests`, `ReviewWaitsAsItsMenuItemTests`, `AssistSurfaceContractTests`, `DialogDeferralRuleTests`.
- Left alone: `help/pages/schedule-deploy.md` types "Change Deploy Time…" as plain words; using a menu token would change a sentence teachers read. `shared-rules.json` line 7285 (`alertsWait`) still names a Problems alert that "stays due"; the sweep does not list it and it is a rule, not a note.
