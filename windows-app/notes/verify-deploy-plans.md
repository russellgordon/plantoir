# verify-deploy.ps1: the unit plans leg (WC-3, C1a; #824, #848, #801, #893)

**Written, not run**, 2026-12-24. No PowerShell was available to the writer: the file was
read by a PowerShell grammar (no new error), the Mac half's tests ran (24 passed) and so did
`./verify-deploy.sh --self-test` (93 passed).

**Joined to tree fifteen the same day**, on `tool/verify-deploy-plans-win-2`. Read against
`deploy.ps1` as it is there: the flags, the `PLANTOIR_PLAN_STOPPED` line, the marker's keys and
the credential's target are as the leg has them. One thing was not: #921 moved the Credential
Manager class inside `Import-CredentialStore`, indented, so the leg no longer found it and every
real run would have failed with "how deploy.ps1 names a folder or keeps a password was not found
in it". It is found again, and both a `-SelfTest` case and `WindowsLegTests` in
`scripts/test_verify_deploy_stop.py` (no Windows needed) fail if it moves out of reach.

## How a clerk runs it

1. In a VM or on the PC, no network and no credentials needed:
   `powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-deploy.ps1 -SelfTest`
   Expect `0 failed` and 40 `[ok]` lines under "Self-test - sharing unit plans (#824)".
   Do not go on to step 2 if one is red.
2. On the physical PC, from the main Mac, in `/Users/russellgordon/plantoir/vm-tools`:
   `./pc-mute.sh` (see `muted=True`), then, in the background,
   `./pc-verify-deploy.sh <full commit> <label>`
   It runs `verify-deploy.ps1` and then `verify-deploy.ps1 -FirstPublish` from the logged-in
   desktop, not elevated (over SSH the saved accounts cannot be seen and the leg is skipped),
   and refuses unless both site records name a `-testing` site.
   It ends with `PROVEN` (exit 0) only when both runs exited 0 and both say
   `SHARING LEG: RAN`; otherwise `NOT PROVEN` and why (exit 4).
   The result is `runs/<label>.vd.txt`, with every `[skip]` and `[FAIL]` line; the whole logs are `C:\vm-setup\<label>\plain.log`
   and `first.log`. The script waits at most three hours for both runs.

The leg makes ONE new Cloudflare Pages project, `...plans-2099...`, and removes it again
by Stop Sharing. Nothing else is made or deleted.

## What green looks like

Under `== Sharing unit plans - Cloudflare Pages (#709)`: 44 `[ok]` lines when no Try Again
was needed, from "an open share exited 0" to "the address no longer answers 200", no `[skip]`,
no `[FAIL]`, then "removed ..."/"put the course's own planning folder back as it was".
They are the Mac's lines, in its order. Three wordings differ: "Credential Manager" for
"Keychain" (one line), "this PC" for "this Mac" (a failure line), and " - " for the dash in
the heading. In the Result block's measured lines:
- one line an address for each stop ("Stop Sharing, 75 s (#1087): ...");
- "<the check>, look N (#1173): <address> answered <status> with <header> '<value>'" for each
  look at a header that missed (`X-Robots-Tag`, the share's own id). Not a failure while the
  check itself is `[ok]`; copy these lines into #1173, whose cause is not known yet;
- "unit plans, <what>: so at ask N, not the first" when robots.txt, `fail_open` or the count of
  deployments came late. Not a failure either; a high N is worth reporting.

The LAST line of the Result block is `SHARING LEG: RAN`. If it is `SHARING LEG: DID NOT RUN (why),
so this run is not a pass`, nothing was proven about sharing and the run exits 1, whatever else passed.
A Credential Manager that did not answer is a `[FAIL]`, never "nothing kept" (review of 2026-12-24, L1).

A skip saying the folder "already keeps a username and password" means the leg did NOT run:
the `Plantoir unit plan/<folder id>/<course>` entry there is not this script's to remove.

After a run killed outright, the next one says "a run before this one was stopped half way
through sharing unit plans: what it borrowed was put back first".

## What must never be in the log

The two test passwords (random, per run), the Cloudflare or Netlify token, or an
`Authorization` header. The script prints none, and passes none on a command line or in a
file. The user name `colleague709` is not a secret, but it should not appear either. If any of these is seen: stop,
report it without copying the value, and do not commit the log.

## The bound on the retries

Each fact is asked at most 15 times with 2 s between (28 s of waiting, plus the asking, at
most 20 s for one that hangs), and a fact that never comes fails. The same on the Mac
(`plans_expect_header` for a header, `plans_fact` for the rest). Asked once on purpose, both
platforms: whether the old open deployment still answers after the protected share.

## Differences from the Mac's leg, on purpose

- An address that does not answer is recorded by .NET's word (`SecureChannelFailure`,
  `NameResolutionFailure`), not curl's exit code, and not the header checks' `000`.
- What it borrows is written down in `courses\.verify-deploy-plans.json`, so a run killed
  outright is put right by the next; the Mac's is not.
- `plans-2099.before` and `.before-kept` are set aside and put back too.

## Not in this piece

The other items under C1a in `2026-12-24-briefs-C.md` are NOT written: 3 (#917's corrections
1 to 3, #762's plain-run retry, the stale `(y/n)` comment), 4 (the second web deploy judged on
its upload, and after a settling deploy), 5 (a run with no token saved). The Cancel and
putting back of a share (#992, #1153) are in neither platform's leg.
