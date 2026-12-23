# Batch F: gate checks (#932, #933, #935, #819)

Started about 22:45 on 2026-12-22. Hard stop 120 minutes later. Scripts and browser checks only: no app code, no `contracts/`.

- **#932.** `EveryBrowserCheckCanBeStopped` in `scripts/test_verify_lock.py`: every browser check line in `verify.sh` goes through `run_check` (the two `own_processes.mjs leftovers` lines excepted), and only `lib/own_processes.mjs` and its test call `spawn(`. It breaks each `run_check` line in turn and expects to see it.
- **#933.** `lib/test_own_processes.mjs`: the real-Chrome waits are 30 s; a new case ends a copy of the self-test part way and counts the seven processes it started. With the stand-ins started by plain `spawn` and no exit handler, that case says 6 still running. `run_check` has its comment.
- **#935.** `require_host_python` in `verify.sh`, before the lock and step 0; `scripts/test_verify_host_python.py`. The set-up line is in `documentation/working-on-plantoir/02-setting-up.md`, where setting up now lives, not in `CLAUDE.md`.
- **#819.** The refused-file wait is `browser-checks/lib/refused_sketch.mjs`, tested without a browser by `test_refused_sketch.mjs` (run by `verify.sh`).

## Measured for #819 on this Mac, real Chrome, the fixture site built 2026-12-17

Load average 15 to 20 from other work; none added.

| Run | Result |
|---|---|
| the new check | OK, 28 s |
| the OLD check, the refusal held back 25 s | FAIL in both phases, with #819's and #875's own line, message empty |
| the new check, the refusal held back 25 s | OK |
| the new check, its first press skipped | OK, a NOTE line per phase, pressed again |

This shows that a slow refusal gives exactly the reported line, and that both explanations are now covered. It does not show which one happened at the gates.

## Owed: the loaded run (second Mac, director)

#819 asks for 50 runs under load, and #933 for one of the self-test. With the fixture site and its `_headers` made as `verify.sh` makes `GEOGEBRA_SITE`, and one `yes >/dev/null` per core running, loop the `geogebra_applet.mjs` line of `verify.sh` and count `^OK:`, `^NOTE:` and `^FAIL:`. A NOTE is a press that missed; "a press that landed and past the page's own 60 s limit" is a fault in the page, not in the check. The check's own 300 s limit for the whole run is unchanged.

## Must-fail rows

`vm-tools/guest/batch-F-mustfail.json` holds the Python rows. `mac-proof.py` cannot run a `.mjs` test, so the reds for #933 and #819 are the ones above.
