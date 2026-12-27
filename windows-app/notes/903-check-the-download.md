# GitHub Copilot's download is checked before it is opened (#903)

Written, not built. Base `origin/dev` 97d8f1d08. The first commit is the contract alone, additions only: `app-rules.json`, `outsideAgents.setUp.agents[copilot].onWindows.archive.checksums` and `outsideAgents.setUp.onWindows`.

- `SetUpRunner.FromTheArchiveAsync` fetches GitHub's `SHA256SUMS.txt` first, then the archive, then works out the archive's SHA-256 before opening it. The file stays open from the check to the last read of it.
- Two new ends of the same step: no published checksum is `CouldNotFetch` (today's sentence, and the archive is not asked for); a difference is `NotAsPublished`, state `FailedNotAsPublished`, with its own sentence, Try Again and Show Me How.
- No value is kept anywhere, so nothing changes with a release.
- The signature check is as it was, after this one.
- Nothing for the Mac: it runs GitHub's own set-up, which compares the checksum itself. The words sit under `setUp.onWindows` because the Mac's tests hold `wording` and `stateCases` equal both ways.
- Must-fail rows: `vm-tools/guest/d27-903-checksum-win-rows.json`; proof list `d27-903-checksum-win-proof.json`.
