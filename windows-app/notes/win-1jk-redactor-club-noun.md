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

## Not built: the leases (#962, with #956)
`deploy.ps1` still takes no lease, and the reader still knows its own by process id
alone. `workLeases.ownDescendants`, as written, is unsafe on Windows:
- The window's assistant works in `plantoir-mcp`, a CHILD of Plantoir
  (`McpClient`), and that child takes its own build and copy leases
  (`AssistWorkspace.ClaimTheBuild`). Those leases are what stops the window from
  building the same section at the same time. On the Mac that work is in the app's
  own process. Read as Plantoir's own, two builds could run into one folder.
- An outside assistant is started by Plantoir too (`OutsideDoor`), so its server may
  be a descendant and its `assist` lease would stop protecting its backups
  (`BackupDeleter`) and holding back an update (`MachineWork`). By reading; which
  parent Windows records for it was not measured.
