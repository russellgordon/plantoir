# Batch 1g: what the web hosts say (2026-12-23)

Started 13:47; hard stop 16:47. Branch `batch/1g-web-hosts` from `dev` 7eb114a4c. Built and tested on the second Mac.

- **#1087.** Shared half in `scripts/share_plan.py`: three agreeing answers in a row, up to 60 s, for Stop Sharing and for a password (main address, every deleted copy's own address). New marker key `stillOpen`, new refusal key `stillOpenWithoutPassword`. Mac half: `PlanSharing.notice`, `PlanShareNoticeView` on the share bar. Words are drawing 14's (ruling 103).
- The HIG was read live that day: Feedback ("Consider integrating status feedback into your interface"), so a banner on the bar rather than an alert; Text fields ("Validate fields when it makes sense").
- **#922.** The plans' password and the Account ID are saved by `keychain_save_secret`; `verify-deploy.sh` cuts the same function out of `deploy.sh`. The password box is marked as it is typed (drawing 8). A SwiftUI secure field keeps a pasted line break: probed 2026-12-23 with an `NSHostingView` and a private pasteboard; an AppKit field in single-line mode turns it into a space instead.
- **Must-fail rows:** `vm-tools/guest/batch-1g-mustfail.json`, not run.
- **#723, not built.** The refusal's words are in neither Cloudflare's documentation nor wrangler 4.177.0 (read 2026-12-23), nor in Cloudflare's published API schema. Titles of its community forum give the code as 8000027; the forum refuses automated reading, so no text was seen. The same titles say some accounts are held to 20 projects, and the limits page says a new account is also held back in its first 48 hours: "can hold 100 websites" would be untrue there.

## Fix round 1 (2026-12-23, started 14:13, hard stop 16:43)

- Review `2026-12-23-pm-review-1g.md`: H1 to H3, M1 to M5, L1 to L3, L5, L6 fixed; L4 left (no change owed, by the review).
- New marker key `notSeenClosed`, kept apart from `stillOpen`: the first is "not yet seen closed", the second "last answered as open". The review's H3 fix put the watched addresses in `stillOpen`, which would have had the bar say they still open after a Cancel, before anything was looked at.
- `scripts/test_share_plan.py`'s new tests were run against db1aacaa0's `share_plan.py`: red there, green here.
- **#723 built**: `deploy.CloudflareAccountFull` on code 8000027, the deploy's lines, `FailureExplainer.cloudflareAccountFullExplanation`. The code is unproven. Drawing 15's own title and its Open Cloudflare button are not here: the failure sheet's titles are being changed on `batch/1f-macos-floor-grove`.
- **Words ruled that afternoon**: `stopNotCheckedMessage` (156), `stillOpenAdviceEarlierYear` (169); the trail's reason for `stillOpenWithoutPassword` is kept as written (167). None is left proposed.
- **For the next real deploy check**: what a copy's own address answers after its whole project is deleted (documentation/07-deployment.md, "Not measured").

## Fix round 2 (2026-12-23, started 16:00)

- R1: the main address is watched for at least 60 s, the last 30 all closed, given up on at 90 s. R2: a new project is waited out to 150 s of age while its copies give no readable answer. R3 to R5 fixed.
- Shared Python and the contract only; no Swift changed. Each fix was reverted alone and its test seen red. The tests run on a clock of their own.
