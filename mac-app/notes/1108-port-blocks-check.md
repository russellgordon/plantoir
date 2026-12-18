# #1108 port blocks check, #1109 trail lock count

Started 13:24 (hard stop 15:24). Base: origin/dev with #1106 (4c8d0ff78) merged in.

## Why it was slow

- Two tests, `TheRemake.test_every_contract_sequence` and
  `test_a_publish_set_for_later_is_never_ended`, replay ten-minute waits:
  300 looks of the launcher's real code per run, 3 launchers, 6 such runs.
  Each look called the pretend `ps`, which walked the line of parents with
  one `ps -p` and one `tr` per step all the way up to launchd (about 14
  programs a look), plus `docker inspect`, `docker top` and `sleep`, each a
  new bash. About 60 ms a look on the main Mac.
- One bash per group of sequences would not help: the Python-to-bash start
  is 27 processes; the cost is inside each run, per look.

## Why the second Mac is slower

Measured over SSH, 300 starts each (ms per start, main Mac / second Mac):
`bash -c true` 1.75 / 5.2; a fresh `#!/bin/bash` script in a temp folder
1.75 / 7.0; `awk` 1.4 / 2.5; `cat` 1.4 / 2.3; `ps -Ao` 10.6 / 9.9.
The second Mac runs Sophos's Endpoint Security scan extension
(`com.sophos.endpoint.scanextension`); the main Mac has none. Every program
start is checked, and a new executable file more so; every PretendMac writes
its pretend programs into a new temp folder. Nothing was changed on either
Mac.

## What changed (only the test's pretend programs and how runs are made)

- The pretend `ps` reads the run's own process group once
  (`ps -o pid=,ppid= -g`) plus the parents above the test, read once per
  test process, and walks them in awk. Its output is the same line for line
  (checked against the old script from the same asker, three ways of
  `ps_self`).
- Each pretend program is also defined as a shell function of the same name
  (its own text, in a subshell, `set -euo pipefail` off), so a call starts no
  new bash. The files stay in `bin/` for anything that calls by path.
- `docker inspect`'s id lookup and `docker top`'s count read with builtins.
- The two slow tests make their runs side by side (a thread pool, at most 8)
  and then check each under its own subTest, so a failing case is named and
  the others are still checked. The contract-sequence test asserts it
  replayed cases x launchers runs.
- The launchers' text is still what runs; nothing in it is copied.

## Results

Subtests replayed, whole file: 533 before, 533 after.

| | before | after |
|---|---|---|
| main Mac, whole file | 149 to 170 s | 47 to 50 s |
| second Mac, whole file | 484 s (565 to 590 s in verify.sh) | 113 to 142 s |

Ten runs after, all OK. Main Mac: 50 49 49 48 48 49 49 48 47 48 s.
Second Mac: 117 119 118 142 129 113 116 113 116 118 s. During those runs
Sophos's scan extension, event monitor, CryptoGuard and detection processes
were the top four on that Mac at about 100 to 130 % CPU each, so its floor
is Sophos's checking of the launcher's own programs (awk, cat, ps), which
the test cannot remove without running less of the launcher's real code.

Must-fail (scratch copy, not committed), `test_every_contract_sequence`:
first case (contract waited 0 to 2), middle case 5 of 9 (600 to 598), last
case (said order reversed): each failed with exactly its 3 subtests named;
deploy.sh's block alone (WORKSPACE_WORK_SECONDS 600 to 598): 1 subtest,
that case under deploy.sh.

## #1109

The racing test's launcher wrote a fixed 100 lines while the stand-in
trimmed as fast as it could, so the trims counted depended on relative
speed. Now the launcher (its real `note_on_the_trail`) writes at least 100
lines and goes on until the stand-in, having trimmed 21 times, leaves a file
saying enough (capped at 20,000 lines). No sleeps, no retries. The product
code does not depend on speed. 50 runs of the whole file on the main Mac:
25 plain, 25 with two `yes` processes: all passed. The same on the second
Mac: 25 + 25, all passed.

## Set aside

- None built.
