# A reference copy lets go of this year's shared unit plans (#824 item 5; #848's two lists)

Written 2026-12-24 without a machine: written, not built.

**Invariant.** After a course is made into a reference course, by any door, no file in the copy named `plans-<four digits>.json` is left, and each one is still there under its kept name.

**Premise.** `ReferenceCopier.ReleaseSiteMarkers` moved aside only `section<N>.json`, so a copy kept the live course's `.cloudflare_sites/plans-<year>.json`.

**Now.** `PlanSharing.ReleasePlanMarkers` (`PlanShareMarker.cs`) renames each to `plans-<year>.previous-yyyy-MM-dd_HHmmss.json` (`contracts/file-formats.json`, `unitPlanShared.readOnlyExactly`), as the Mac's `PlanSharing.releasePlanMarkers`. `ReleaseSiteMarkers` calls it after the sections', under one moment. Keep a Copy, its Replace, both imports and New Reference Course all come through it. The moment can be given (`moment`), for the steps replayed under #899.

**Different from the Mac, on purpose.** A marker that cannot be moved stops the course being made, as a section's always did on Windows. The Mac counts it and goes on.

**`plans-<year>.before`** was left as it was here, as on the Mac; since #1181 neither platform has it in a copy (`1181-no-share-waiting-in-a-reference-copy.md`).

**The contract's lists, now run here.**

- `unitPlanning.share.changePasswordCases`: `lineAfter` in `PlanShareWindowContractTests`, `dialog` in `PlanShareRunnerTests` through the real runner, where the stand-in launcher is.
- `unitPlanning.share.modeCases`: `PlanShareLauncherTests`, through `deploy.ps1` itself. No second copy of the rule in C#.

By reading, both rules were right already; no product change for them.

**Must-fail rows:** `vm-tools/guest/824-reference-copy-mustfail.json` (10).
