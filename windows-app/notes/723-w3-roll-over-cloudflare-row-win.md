# Roll Over's Cloudflare row, on Windows (#723, ruling 244.2)

**Invariant.** The row is there only when Cloudflare has answered with 90 websites or more and this Roll Over makes a new Cloudflare website; Roll Over never waits for, or speaks of, the asking.

- `RollOverCloudflareRow` asks once, as the dialog opens, off the interface's thread, and only for a course that deploys to Cloudflare. `RollOverLastStep.CloudflareRow` decides the row and has its words.
- `UndoWebsiteHostOverHttps.HowManyAsync` is the one GET of the account's list, under that host's ten-second limit. Only `result_info.total_count` counts; the websites listed are one page of them.
- `SectionVerbDialog.ShowCloudflaresRow` adds the row under the plan's own, at once when the answer is in, else when it comes. It is not in the plan, so Try Again never compares it.
- A run with `--state-dir` (the window tests') never asks Cloudflare: it reads the answer from `cloudflare-websites.json` in that folder.

**Measured on 2026-12-25** on a test account: the list's answer carries `total_count`, and it is the whole number (34 over 4 pages of 10). One request is enough. `per_page` of 11 or more is refused, so none is sent.
