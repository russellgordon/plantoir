# Roll Over's Cloudflare row, on Windows (#723, ruling 244.2)

**Invariant.** The row is there only when Cloudflare has answered with 90 websites or more and this Roll Over makes a new Cloudflare website; Roll Over never waits for, or speaks of, the asking.

- `RollOverCloudflareRow` asks once, as the dialog opens, off the interface's thread, and only for a course that deploys to Cloudflare. `RollOverLastStep.CloudflareRow` decides the row and has its words.
- `UndoWebsiteHostOverHttps.HowManyAsync` is the one GET of the account's list, under that host's ten-second limit. Only `result_info.total_count` counts; the websites listed are one page of them.
- `SectionVerbDialog.ShowCloudflaresRow` adds the row under the plan's own, at once when the answer is in, else when it comes. It is not in the plan, so Try Again never compares it.
- A run with `--state-dir` (the window tests') never asks Cloudflare: it reads the answer from `cloudflare-websites.json` in that folder.

**Not measured:** that Cloudflare's real answer carries `total_count`. If it does not, the row never shows.
