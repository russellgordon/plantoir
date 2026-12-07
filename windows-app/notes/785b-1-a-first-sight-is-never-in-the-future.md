# 785b-1 (#785, F1): a list's first sight in this computer's future is counted from now

Branch `issue/785b-1-a-first-sight-is-never-in-the-future`, off `origin/dev` 986fa1187. Mac only. Touches `contracts/`: both gates, batch gate A.

## For PROGRESS

- `SharedMediaSweepRule.firstSight(of:_:)` (private static) is the one reader of `inputs.listsFirstSeen` for a moment: a recorded first sight later than `inputs.now` becomes `inputs.now` (and is recorded as now). `moment` and `honouredFrom` both call it. Every other sweep case decides as before.
- Contract: two new `sweepCases` rows (38 in all; the base had 36, so the brief's "37" is 38 here), the new expectation key `expectFirstSeenHoursAgo` described in `howToRunASweepCase`, and one sentence added to `sweepRule` clause (2).
- Documentation 09: the "Known limits" sub-bullet for F1 is gone, "Three more" reads "Two more", and the sweep bullet says a first sight in this computer's future counts from now.

## For documentation 12

- Windows' sweep (owed item 6 of #912) gets the same one function (a recorded first sight later than now is now, in both the far-future list path and the other-computer path) and the two rows as data; its contract runner must read `expectFirstSeenHoursAgo` (list index name to hours before now, 0 meaning now, compared exactly).
- No `NamedGapLedger.cs` row: `grep -rn "sweepCases\|expectFirstSeen" windows-app/` (notes aside) finds nothing, so no Windows test reads `sweepCases` today, and a held row that cannot fail is a known trap.

## Must-fail lines

Log: `windows-app/notes/785b-1-mustfail.log` (classes SharedMediaContractTests and CourseManagementContractTests; each sabotage restored with `git checkout --`, tree clean after each).

- Tests first, on the base rule (commit 5c5ae37d8, compiled and run): 4 failures. `SharedMediaContractTests.swift:156` and `:158` (second-sweep unit test: `[]` vs `["pending0"]`; `nil` vs the later moment), and `:109` twice (`pending0 first seen at` and `undo0 first seen at`: 2028-02-19 recorded, 2027-01-15 expected).
- M1 (`moment` reads `listsFirstSeen` directly): RED, 1 failure, `:109` the Undo row.
- M2 (`honouredFrom` reads it directly): RED, 3 failures, `:156`, `:158` (unit test) and `:109` the pending row.
- M3 (`if recorded > inputs.now` inverted to `<=`, so a past first sight becomes now): RED, 15 failures, among them `:85` and `:96` on "the same list, first seen here 25 hours ago, keeps nothing and is removed".
- M4 (the `expectFirstSeenHoursAgo` read removed): with the fix in place nothing fails (expected: all is right). With the read removed AND the rule's future guard removed (the base behaviour): RED, 2 failures, `:156` and `:158` in the unit test, which is what still guards the rule without the key.

## Runs

- Red (tests first on the base rule): SharedMediaContractTests 6 (4 failures), SharedMediaStoreTests 18, SharedRulesContractTests 67, RestoreRecoveryTests 20, CourseManagementContractTests 19: 130 tests, 4 failures.
- Green (591a3f645): the same five classes, 130 tests, 0 failures, `** TEST SUCCEEDED **`.
- `origin/dev` had not moved since 986fa1187 when fetched before the push, so there was no merge commit; the green run is on the pushed head's code.

## Left for the next piece

- Nothing from this piece. F2, F3, F5 (pieces 2 and 3) and F4 (U5) are untouched.

## Parked

- None.

## For the director

- The brief's unit test asked for `a` to be deleted on the second sweep. It cannot be: `a` is needed in the first sweep, so the decision's `unneededSince` (what the store writes back) does not hold it, and the second sweep records `a` as unneeded from that sweep instead. The test asserts that (pending list removed; `a` recorded as unneeded at the second sweep's now), which on the base is red (list still honoured, `a` not recorded). The deletion then follows fourteen days later, as for any file.
- Self-check: (1) tests-first commit compiled and was seen red, lines above; (2) `grep -n "listsFirstSeen\[" SharedMediaSweepRule.swift` shows only `firstSight` (line 334); (3) every existing row passes, count 38 (guard raised to 38); (4) contract sentence and doc 09 agree, the known-limits bullet is gone, "Two more" reads right, and no line in doc 09 or `contracts/` says a first sight is kept as recorded; (5) house-style grep over the added Swift lines empty, the new function sits in the existing `// MARK: - Functions` section and the new test under its own MARK; (6) no Windows file changed except these notes, grep above; (7) nothing a teacher sees changed, no edge case built.
