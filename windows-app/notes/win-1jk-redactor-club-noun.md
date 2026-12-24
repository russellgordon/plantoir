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
