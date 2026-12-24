# #1087: Plantoir looks again by itself (ruling 187, page six section A), 2026-12-23

Branch `issue/1087-still-open-notice` from `batch/1g-web-hosts` 920e89880. All three decisions are here: the look (`PlanAddressLook`, `PlanShareWatcher`), the sheet (`PlanStillOpenSummary`), the warning beside the course (`CourseRowLabel.plansStillOpen`).

- **Every 3 minutes** (`lookAgain.everyMinutes`, ruling 197). **Chosen by the writer:** a look keeps to the main address's minute as well as three agreeing answers, because that is what the watch after a Stop Sharing asks (review R1); one answer that is not closed ends the look until the next round.
- **New marker key `provedProtected`** (shared Python). Without it the app could not tell plans whose share was never proved, or whose copies Cloudflare did not list, from plans waiting only for a copy to close.
- **Trail:** no new words. A stopped year seen closed writes the stop's line with "already gone"; a protected one writes the shared line from the marker.
- URLSession for a name that does not exist gives -1003 with stream error domain 12, code 8 (EAI_NONAME); seen on macOS 26 with a `.invalid` name. Any other shape is unknown.
- HIG read live that day: Sidebars, Sheets, Alerts ("Avoid showing an alert when your app starts"), Feedback ("Consider integrating status feedback into your interface").
- **Must-fail rows:** `vm-tools/guest/1087-notice-mustfail.json`, not run.

## For the Windows writer

Windows cannot share unit plans yet, so this lands with that work.

1. `contracts/shared-rules.json` → `unitPlanning.share`: `lookAgain` (20 cases), `courseRowMark` (7), `stillOpenSheet`, the changed `barCases` and `markerFile` rules; `watchedAddresses.cases` for the native look.
2. Words, exactly: `stopUnconfirmedAdvice` and `stillOpenAdvice` (changed), `keepsChecking`, `courseRowMark`, `stoppingSheetTitle`, `sharingSheetTitle` (new); `stillOpenAdviceEarlierYear` is gone.
3. `scripts/share_plan.py` and its tests come across unchanged; a C# marker reader must know `provedProtected`.
4. The look: GET only, no redirects followed, no saved credentials; the marker compared byte for byte before it is written; one round at a time; it stops with its window's folder; never in the test suite. "No such name" is the resolver's WSAHOST_NOT_FOUND, not WSATRY_AGAIN.
5. The sidebar: the section row's warning on the course row, with `courseRowMark` as tooltip and Narrator name. The dialog: title, text, Show Details, Done, Try Again.
6. An open dialog closes by itself once a look clears its notice, and its Try Again is grey while a later try has the course: item 10 of `992-a-stop-puts-back.md`.
7. Tests to mirror: `PlanAddressLookTests`, and in `PlanSharingTests` `testEveryCourseRowMarkCase`, `testTheSheetSaysTheNoticeAndNotThatSomethingWentWrong`, `testTheSheetIsNamedForTheRunOnlyWhenAnAddressIsStillOpen`.
