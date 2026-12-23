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
