# Batch 1a: release and gate tools (#1119, #914, #841)

Started 13:28 on 2026-12-23, hard stop 16:28. Base `origin/dev` 7eb114a4c.

## #1119: DONE and pushed (commit "Move parse5 and domutils past the December advisories (#1119)")

Upgraded, nothing accepted. A second domutils high (GHSA-67qx-9g9r-35qr) appeared after the issue was
written, and parse5 is in the figures tree too: four blocking pairs, all cleared. Measured natively on
this Mac (Node 22.23.4, npm 10.9.9), not in the image: the gate's Colima was stopped and was left so.
Details in documentation/02, "Re-run 2026-12-23 for #1119". Tests: `scripts/test_npm_audit.py`
`MovedPackagesTests` (seen red, 3 failures, before the change).
Owed: a Mac gate (it builds the image with the new override), and on Windows a full
`fetch-runtime.ps1` fetch, since a runtime fetched before keeps the old packages.

## #914: DONE

`deploy.sh` refuses `--logout`/`--reset-token` with a folder destination, typed or the course's main
saved one, in the contract's words with the launcher's cross in front, exit 1, before the builder, any
copy and any token code. The "Deploying to ..." line is no longer printed before a sign-out (Windows'
#799 L1). Tests: `scripts/test_deploy_sh_destination.py`, two new (seen red, 14 sub-cases): 8 refused
routes, 10 sign-out routes that go on. The token code itself was not run: it clears this Mac's Keychain.
Contract: only the `why` of `deployExtras` "--logout" changed. Windows copies nothing.
Known before and unchanged on both platforms: a folder course with NO folder chosen says that first.

## #841: the owed Mac piece DONE; the issue stays open for the Windows feed (#857)

`website/update_feed.py` drops "(Mac)" as well as "(macOS)" from the Mac's update window. The cut-release
skill labels with "(Mac)" and names the route for rewording more than the newest release.
Test: `website/test_update_feed.py` `MacUpdateWindowNotesTests` (seen red). The published notes of 1.9.3
and 1.9.0, read from GitHub and rendered, match `macos-notes.html`. `UpdateFeedTests` in the same file was
not run: it needs Sparkle's tools fetched into this worktree and makes disk images.
Still owed on the issue: Check for Updates… looked at on an installed copy older than 1.9.3.
Nothing public was changed.
