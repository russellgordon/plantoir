# Windows half of batch 1jk and #1141: the redactor and the club's word

Branch `batch/1jk-redactor-leases-win`, 2026-12-23, on `issue/1141-redactor-long-value`.
Must-fail rows: `win-1jk-mustfail.json` in the tools repository (written, not run).

## The redactor (#942, #943, #944, #1141)
- `basicAuthHeader`, `bearerHeader` and `labelledSecret` are the Mac's, copied by
  script. The other nine patterns were already the same, character for character.
- Before, on Windows (VM A, a process of its own): 52 of 58 `cases` right (the six
  quoted ones wrong), 18 of 19 `redactedAgainCases`, 3 of 3 `ruleOrder.cases`.
- `longValueCases`: measured on the OLD rules, one process per case, 150 s limit.
  All eleven finished and were right, the slowest 0.15 s at full length and at most
  about four times its quarter length. A made-up report of 3 million characters took
  1.06 s. .NET keeps its matcher's place on the heap, so it does not give up.
  So there is no recovery to copy and no time limit is set: a rule reads to the end
  or throws, and never hands back a text it did not finish.
- `RedactionRule`, `PatternRules` and `Redacting(text, rulesInOrder)` are internal, so
  the app and Plantoir.Mcp cannot name them; a source scan covers Plantoir.Core.

## The club's word (#1041)
- `AssistAgent.CourseNoun` stays a required init property. Setting it writes the
  opening message again, because C# sets it after the constructor has written it.
  The Mac's reviewer suggested a constructor argument; this holds as surely (the
  compiler refuses an agent without the noun) and changes none of the sites that
  build one. The warm-up copies the same message.

## The leases (#962, with #956)
- Built by the corrected rule: a lease is own when its holder is this program, or a
  launcher for which this program is the first Plantoir program met going up. The
  window's `plantoir-mcp` is a child of Plantoir and takes its own build lease, so
  "any descendant" would have let two builds into one folder.
- What each part does and why: documentation 03, "Windows (#956, #962)".
- The two `heldElsewhere` cases where another program holds a SIBLING section are held
  in `NamedGapLedger` for #868 (Windows does not read a lease's sixth line yet).
- `launcherLeases`' `--plans` case passes because `deploy.ps1` has no `--plans` (#824):
  it is refused before anything is taken.
- The tests' copy of `deploy.ps1` has the calls that clear a saved token taken out, so
  `--reset-token` never touches this computer's Credential Manager.
- Cancel (WL3, WL4): documentation 03, "A cancelled deploy on Windows". The test had a
  fault of its own beside the launcher's: its stand-in build waited in one unbounded
  `WaitOne`, which PowerShell cannot end on ^C (measured), and its own two-minute bound
  met the suite's two-minute hang guard, so it could never report a result.
- Owed before a release: `verify-deploy.ps1` (a real deploy; not run here).

## The second redactor round
- Four patterns changed on the Mac, copied by script. The two cases with
  `secondsAtMost` took 2.8 and 5.3 s on the old patterns in VM A.
- `RegexOptions.CultureInvariant`: a Turkish Windows would otherwise miss labels in
  capitals.

## After the second review, with `fix/int64-windows` merged in (written, not built)
- N1: the cut-out of `deploy.ps1` in `UndoDeployPreflightTests` sets `$ScriptDir`. No
  other test runs a cut-out that uses it.
- N2: `MachineWork.SweepLeasesOf` never throws. In `ScriptRunner` the sweep comes before
  `IsRunning = false` (N6), inside #1142's `try`.
- `FinishRun` ends the run even when showing its last output throws: before, `IsRunning`
  stayed true and an unbounded wait never ended.
- N4 not built: a Cancel in the moment between the launcher's own end and the run's end
  still reads as a stopped deploy. It needs the runner to record whether the process had
  ended when Cancel was pressed. It fails safely (the section stays "Edited").
- Must-fail rows 19 to 21 are new (not run).

### To measure in a VM (N3; nothing built for it)
Does a cancelled Cloudflare upload stop at `cmd.exe`'s "Terminate batch job (Y/N)?"
as `preview.bat` did? `deploy.py` starts `wrangler.cmd`; use a stand-in, no account.
1. A working folder with a section already built and current, so that no build runs first,
   and a stand-in `wrangler.cmd` first on the PATH that `deploy.py` really finds (print
   the path it resolved: `deploy.ps1` puts the bundled one in front). The stand-in runs
   `node -e "console.log('STAND-IN UPLOADS'); setInterval(()=>{},1000)"` and then
   `echo AFTER`. A made-up token and account in the environment, never a saved one.
2. Start `deploy.ps1` for the Cloudflare destination through `ScriptRunner` (the pseudo-console),
   wait for "STAND-IN UPLOADS", then `CancelByUser`. Five times.
3. Write down for each: whether "Terminate batch job" is in the output; the milliseconds
   from Cancel to the run's end; `FallbackTerminations` (1 = ended outright after two
   seconds); the exit code; whether `deploy.py` printed its own line for a cancel; which
   lease files were there when the process ended, before the app's sweep; and which of
   powershell, python, cmd and node are still running five seconds later.
4. The same five with the stand-in's `node` line started directly in place of
   `wrangler.cmd`, for comparison.
5. The same for `npm.cmd install` (`build_site.py`, when packages are missing), with a
   stand-in `npm.cmd` that waits in the same way.
