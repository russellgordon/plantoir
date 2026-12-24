# Batch 1jk: the redactor, leases, the club's word (#942, #943, #944, #962, #1041)

Mac half, 2026-12-23. Reasons and measurements are in documentation 09
("A quote round a label…"), 03 ("Whoever starts it, and whose lease it is")
and 10 ("The model is told once"). Must-fail rows: `batch-1jk-mustfail.json`
in the tools repository. This page is what Windows copies.

## Redactor (#942, #943, #944)
- `LogRedactor.cs`: the three label rules, `basicAuthHeader`, `bearerHeader`
  and `labelledSecret`, character for character from `LogRedactor.swift`
  (a `"` doubled for a C# verbatim string). Every other rule is unchanged. A value
  still runs to the next space (`\S+`); do not stop it at the next JSON field.
- Contract: `problemReportRedaction.cases` 50 to 58, `redactedAgainCases` 15
  to 19, `ruleOrder.cases` 2 to 3. The third order case is red on Windows if
  `emailAddress` runs before `labelledSecret`.
- #944: a source scan like `testProductCodeNeverPassesARuleOrderOfItsOwn`:
  nothing in `Plantoir.Core`, `Plantoir.Mcp` or the app but
  `LogRedactor.Redacting(text)` passes an order, applies a rule or makes a
  `RedactionRule`. `RedactionRule`, `PatternRules` and
  `Redacting(text, rulesInOrder)` are public there; internal would be better.

## Leases (#962)
- What the Mac does: a run left behind by an ended Plantoir greys Deploy once
  its `deploy.sh` is running. While it is still building before that, Deploy
  can be pressed and the press is refused in words.
- Contract: `workLeases.ownDescendants` (new, 18 cases since #1141's branch, whose notes page has the rule Windows builds), `workLeases
  .launcherLeases` (the app-started case now holds both leases,
  `linesOnTheTrail` false; a new case, `endsDuringTheDeploy`, writes the second
  line only, `linesOnTheTrail` "secondOnly"), `returningToASectionMidDeploy.heldElsewhere.cases`
  19 to 21 (holders `itsLauncher` and `aLeftBehindLauncher`).
- `deploy.ps1` takes no lease at all today, so Windows owes the whole of it:
  both leases whoever starts it, each trail line left out while
  `PLANTOIR_LEASES_HELD_BY` names a running process (asked when the leases are
  taken and again when they are given back), the variable set by the app, and
  the reader's walk to the parent. The parent must exist, have started no later
  than the child, and be this process (Windows keeps a dead parent's id).
- Give the leases back on every way out of `deploy.ps1`. When it is ended
  outright they stay, and must read as gone by process id and start.
- Whole-second starts (a `workLeases.liveness` case) are owed under #956 in
  `NamedGapLedger`. Not needed first if `deploy.ps1` writes its start exactly
  as `WorkLease.StartMoment` does.
- Every new case list is run or entered in `NamedGapLedger`: `ownDescendants`
  (18), `launcherLeases` (10), `heldElsewhere` (21).
- Tests that need "another program" must use a process the test run did not
  start (`StrangerProcess.swift` here): a child's lease is now the app's own.
  The same trick (a shell that ends) works on Windows, because the parent then
  no longer exists.

## The club's word (#1041)
- `AssistWording.instructionsSayMeeting` (`assist-wording.json`: the
  sentence, and its reason in the list of wording that stays "class") as the
  last line, after a line feed, of `AssistAgent.SystemPrompt` in a club.
  Nothing added in a course whose pages are classes.
- The trap: `AssistAgent.CourseNoun` is `required … init`, so C# sets it AFTER
  the constructor has written the prompt into `_messages`. Read there it is
  `Class` in every club, silently. Pass the noun to the constructor, and test
  the messages of a constructed agent, not only the static function.
- The warm-up needs nothing: `PrimingMessages()` copies `_messages`. There is
  no fingerprint of the cached start in the code; only a comment on
  `SystemPrompt` still speaks of one.
- Owed by hand on a Mac: routing with the club phrasings, before the release.
