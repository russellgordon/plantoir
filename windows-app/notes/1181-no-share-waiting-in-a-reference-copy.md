# A reference course never has a share waiting to be put back (#1181)

Written 2026-12-24 without a machine: the Windows half is written, not built. The Mac half is built and tested.

**Before.** A copy taken after a cancelled share carried `.cloudflare_sites/plans-<year>.before`. The later tries ran for it (every three minutes, or once at each opening) and the launcher refused each one, leaving a failed run on the trail.

**Now, the same on both platforms** (`contracts/shared-rules.json`, `unitPlanning.share.stopPutsBack`):

- `laterTries.referenceCourses`: no year of a reference course is due (`PlanShareLaterTries.YearsDue` / `yearsDue`). This covers copies made earlier.
- `beforeFile.inAReferenceCopy`: `PlanSharing.ReleasePlanMarkers` / `releasePlanMarkers` also removes `plans-<year>.before` and `plans-<year>.before-kept`, for every year, in the copy only. Keep a Copy, its Replace, both imports and New Reference Course all come through it.

**Different, as for the marker (#824).** On Windows a record another program holds is asked for again, and one still held stops the copy; the Mac counts it and goes on. No sentence changes.

**Clerk's classes:** `PlanSharePutBackTests`, `PlanShareRunnerTests`, `ReferenceCopierTests`, `ReferenceImportTests`, `ReferenceZipSourceTests`, `UndoWriterScanTests`.

**Must-fail rows:** `vm-tools/guest/1181-win-mustfail.json` (5); the Mac's are `vm-tools/guest/1181-mac-mustfail.json` (2).
