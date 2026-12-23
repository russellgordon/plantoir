# Batch 1jk: the redactor, leases, the club's word (#942, #943, #944, #962, #1041)

Mac half, 2026-12-23. Reasons and measurements are in documentation 09
("A quote round a label…"), 03 ("Whoever starts it, and whose lease it is")
and 10 ("The model is told once"). Must-fail rows: `batch-1jk-mustfail.json`
in the tools repository. This page is what Windows copies.

## Redactor (#942, #943, #944)
- `LogRedactor.cs`: the three label rules, `basicAuthHeader`, `bearerHeader`
  and `labelledSecret`, character for character from `LogRedactor.swift`
  (a `"` doubled for a C# verbatim string). Every other rule is unchanged.
- Contract: `problemReportRedaction.cases` 50 to 57, `redactedAgainCases` 15
  to 19, `ruleOrder.cases` 2 to 3. The third order case is red on Windows if
  `emailAddress` runs before `labelledSecret`.
- #944: a source scan like `testProductCodeNeverPassesARuleOrderOfItsOwn`:
  nothing in `Plantoir.Core` or the app but `LogRedactor.Redacting(text)`
  passes an order, applies a rule or makes a `RedactionRule`.

## Leases (#962)
- Contract: `workLeases.ownDescendants` (new, 8 cases), `workLeases
  .launcherLeases` (the app-started case now holds both leases,
  `linesOnTheTrail` false), `returningToASectionMidDeploy.heldElsewhere.cases`
  19 to 21 (holders `itsLauncher` and `aLeftBehindLauncher`).
- `deploy.ps1` takes no lease at all today, so Windows owes the whole of it:
  both leases whoever starts it, the two trail lines left out when
  `PLANTOIR_LEASES_HELD_BY` names a running process, the variable set by the
  app, and the reader's walk to the parent WITH the parent's start compared
  (Windows keeps a dead parent's id).
- Tests that need "another program" must use a process the test run did not
  start (`StrangerProcess.swift` here): a child's lease is now the app's own.

## The club's word (#1041)
- `AssistWording.instructionsSayMeeting` (`assist-wording.json`, one new key)
  as the last line, after a line feed, of `AssistAgent.SystemPrompt` in a club,
  and in the warm-up and the fingerprint of the cached start. Nothing added in
  a course whose pages are classes.
- Owed by hand on a Mac: routing with the club phrasings, before the release.
