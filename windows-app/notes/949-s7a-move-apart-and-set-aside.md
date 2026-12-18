# #949 S7a: the op kinds moveApart and setAside, with the group rule

Started 09:06 (2026-12-18); hard stop 10:56 (110 minutes). Writer: Fable 5.2.
Base `dev` a6a6d9bac. Tests first: d39405195. Product: 552a4186b.

## What landed

- `UndoFormat`: `moveApart` and `setAside` are kinds this version knows,
  read with move's shape and rules (`ShapeIsKnown`), written under their own
  names; `IsWhole`, `StandsApart` (both kinds, beside a scheduled deploy's
  `external`), and a new `IsAMove`. `HandsOverAsAMove`, `MoveCarries`,
  `IsCaseOnlyMove` and `PlaceAsFound` stay `move` only, as on the Mac.
- `UndoCheck`: both kinds judged (`WholeStateOf`) and moved (`WholeTarget`)
  as a move. `Plan` gains the Mac's `groupStaysApart`
  (`AWebsiteRecordIsChangedSince`): an Undo or a Redo that finds any one
  `moveApart` changed since leaves every `moveApart` apart, each named in
  `LeftApart` (Win-28's list, reused; no second list). A `setAside` changed
  since is left apart on its own through `StandsApart`, never with the group.
- Recovery: nothing new. It settles whole ops through `IsWhole` and
  `WholeStateOf`, so both kinds settle as a move does.
- Trace replay (`UndoActionTraceContractTests`): the W7c guard no longer
  singles out the rename; a recorded move (a `standsApart` one included) is
  laid and compared as `moveApart`, and stops by name only while no Windows
  action makes its step. The rollover's traces stay held until S7b.
- Ledger: U3b's six `UndoCheckCases`, eleven of its twelve `UndoStackCases`,
  and `Reason899W4cWithW7`'s three `UndoStackCases` let go (the replay makes
  the rollover by hand: `RolloverOps`). The next-login row and
  `undoScheduleStartsAtTheNextLogin` are held under
  `Reason899NoNextLoginOnWindows`: confirmed by reading
  `TaskScheduling.RegisterExactly`, which registers or refuses, so there is no
  next-login state. Kept for S7b: `UndoActionStepsOnWindows` rollOver rows,
  action-121 to 132, `Reason899W28Rollover`.

No interface change, no words (INTERIM-OK: none needed; no HIG section applies).
No symbolic-link code. Thread safety: no new shared state.

## Tests

`UndoMoveApartTests` (new): round trip of each kind; nothing changed; one of a
group of two changed since (both apart, rest back, Redo); a setAside changed
since alone while the group goes back (Redo); a record never keeps the
leftover apart; a plain move still refused; the kill tests (an Undo stopped
before each swap of the group, and the step's making stopped part way,
settled all or none after recovery).

Classes run (`win-proof.sh vma`), run `s7a-1` at 552a4186b: UndoMoveApartTests,
UndoCheckContractTests, UndoStackContractTests (the two replays of checkCases
and stackCases, every row, no filter), UndoLeftApartTests, UndoRecoveryTests,
UndoRecoveryContractTests, UndoActionTraceContractTests,
UndoActionStepsOnWindowsTests, NamedGapLedgerTests, ContractTests,
UndoOpKindsContractTests, UndoFormatTests, UndoWriterScanTests:
1142 passed of 1143, 0 failed, 1 skipped. The tests-first commit was not run
RED by me; the clerk's `--red d39405195 --red-classes UndoMoveApartTests` does it.

## Must-fail rows

`vm-tools/guest/949-s7a-mustfail.json`, 6 rows (brief's 1 to 5; row 6 is a
setAside not judged as a move). The brief's row 6 (recovery leaves a group
split) has no simple break in this piece's code, because recovery is not
changed here; it is covered by the kill tests, not by a row.

## Questions for Russell

- A contract row that is not real on Windows (the next-login row and its
  sentence): there is no ledger shape for "never on Windows", so both stay
  held under a Windows reason, which a signed cut would refuse. How should
  such a row be let go for good?

## Set aside

None.
