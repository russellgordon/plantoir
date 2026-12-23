# Batch 1g: what the web hosts say (2026-12-23)

Started 13:47; hard stop 16:47. Branch `batch/1g-web-hosts` from `dev` 7eb114a4c. Built and tested on the second Mac.

- **#1087.** Shared half in `scripts/share_plan.py`: three agreeing answers in a row, up to 60 s, for Stop Sharing and for a password (main address, every deleted copy's own address). New marker key `stillOpen`, new refusal key `stillOpenWithoutPassword`. Mac half: `PlanSharing.notice`, `PlanShareNoticeView` on the share bar. Words are drawing 14's (ruling 103).
- The HIG was read live that day: Feedback ("Consider integrating status feedback into your interface"), so a banner on the bar rather than an alert; Text fields ("Validate fields when it makes sense").
- **#922.** The plans' password and the Account ID are saved by `keychain_save_secret`; `verify-deploy.sh` cuts the same function out of `deploy.sh`. The password box is marked as it is typed (drawing 8). A SwiftUI secure field keeps a pasted line break: probed 2026-12-23 with an `NSHostingView` and a private pasteboard; an AppKit field in single-line mode turns it into a space instead.
- **Must-fail rows:** `vm-tools/guest/batch-1g-mustfail.json`, not run.
