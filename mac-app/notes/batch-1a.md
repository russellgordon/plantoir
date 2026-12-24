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

## Fix round 1 (started 13:50, hard stop 15:50; review `vm-tools/briefs/2026-12-23-pm-review-1a.md`)

**H1, FIXED.** `hast-util-raw` is overridden to 9.2.2 beside parse5 8.1.1, identically in the Dockerfile
and `fetch-runtime.ps1`. No patched parse5 7 exists. 9.2.1 is the oldest that asks for parse5 8.1; it lost a
trailing `<` on made-up pages, 9.2.2 did not. Test: `scripts/test_raw_html_pages.py`, six pages through
`build_site.py` and the installed Quartz. Seen red on parse5 8.1.1 with 9.0.1 (the build stops; with only the
comment and table pages, "today" is lost), green on the old pair and on the new. New verify.sh row, in the image.
The other route, keeping parse5 7.1.2 and accepting the advisory, changes nothing in a site; it is Russell's.

**Output compared again** (figures and method in documentation/02, "Re-run 2026-12-23 for #1119"): 14,280
pages with the same files and only the packages changed, and 598 pages of the Example Course through
`build_site.py`. Every difference falls in one of these, none left over:
1. random list ids, dates, order of same-date lists: two builds with the same packages differ in them too
   (the dev-test image predates the steady ids);
2. blank lines before a table: not visible (12 pages in Chromium, the page's column the same pixel for pixel;
   the side column's fading contents list differs between two loads of one page as well);
3. VISIBLE: words of neighbouring cells no longer run together in the search text (1,761 pages), the
   description (47 and 8) and so the reading time, up one minute on 126 and 8 pages.
The build used Quartz's stock plugins for the payloads and all of Plantoir's for the Example Course.
npm audit of the new quartz tree, compared with the first round's other four: 0 blocking, the same 3 stale.

**M1, FIXED, Windows run owed.** The manifest records `quartzPackages` and `tikzLockfile`; the fetch refuses
(first) or re-fetches vendor (second); `CheckNativeRuntimeManifest` stops the build for either. Test:
`scripts/test_npm_audit.py` `MovedPackagesTests`, two new, seen red. The lockfile's digest is taken with LF
endings, as Git may check it out with CR LF. Exercised with five hand-made manifests in containers:
PowerShell 7.4 for the fetch's decision, .NET 9 MSBuild for the target.

A Windows run must show, in this order:
1. with the runtime as it is today, `fetch-runtime.ps1` (Windows PowerShell 5.1) refuses, naming `quartzPackages`,
   and the app's build stops with the Quartz packages message;
2. after deleting `runtime\`, a full fetch ends `[OK]`, its four `npm ls` guards for Quartz's packages passing, and
   `manifest.json` holds both new keys; a second run says already in place; the app builds;
3. with `tikzLockfile` removed from the manifest by hand, the build stops with the TikZ message, and the fetch
   re-fetches `runtime\vendor` only and puts the key back;
4. `PythonToolchainTests` for `test_raw_html_pages.py` and `test_npm_audit.py` pass, the first RUN, not skipped;
5. `ToolchainContractTests` and `NativeModuleImportsTests` pass; `audit-runtime.ps1` has nothing blocking.

**L1, FIXED:** 5,306 files in `contracts/toolchain.json`. **L2, FIXED:** the Dockerfile's comment.
Owed: a Mac gate (it builds the image with the new override).
