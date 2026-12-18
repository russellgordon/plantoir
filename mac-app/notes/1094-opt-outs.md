# #1094: no opt-outs of Swift 6 data-race checking (Mac writer, 2026-12-17)

Started 22:58; hard stop 01:30.

## The check

`Tests/QuartzTeachersTests/DataRaceOptOutTripwireTests.swift`, shaped like
`RealHomeTripwireTests` (and borrowing its `codePart`, so comments are not
counted). It counts `nonisolated(unsafe)` and `@unchecked Sendable` per file
and spelling, in `QuartzTeachers/` and in `Tests/`, against an exact table:
more is red (with what to do instead), fewer is red as stale. A file not in
the table allows none. Starting table: product 111, tests 60 (occurrences, not
lines). Must-fail row 1 in `1094-mustfail.json` (proved red at 23:2x).

## The Undo folder
