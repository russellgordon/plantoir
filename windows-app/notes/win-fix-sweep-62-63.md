# Windows: the sweep's findings on trees 62 and 63 (2026-12-23 night)

Started 20:42; hard stop 22:42. Branch `fix/sweep-62-63` from `origin/int/63-fourth-window` 281c290e5. Findings: `vm-tools/briefs/2026-12-23-night-sweep-62-63.md`.

## Item 1: a full Cloudflare account (#723), pushed first. WRITTEN, NOT BUILT

- The mac half is whole: `FailureExplainer.cloudflareAccountFullExplanation`, asked after the folder copy and before the rate limit, and played by its contract test. The lines come from the shared `scripts/deploy.py`, which `deploy.ps1` runs too, so nothing else is owed here.
- `FailureExplainer.CloudflareAccountFullExplanation`: the same marker, the same place in the order, three lines lifted as three paragraphs.
- Classes for a clerk: `ContractTests`, `FailureExplainerTests` (in `ParsingTests.cs`).
- Must-fail rows: `vm-tools/guest/fix-sweep-62-63-mustfail.json`, 3 rows, not run.
- Cloudflare's code 8000027 itself stays unproven (documentation/07-deployment.md).
