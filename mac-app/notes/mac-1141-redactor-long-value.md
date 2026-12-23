# #1141: a very long value no longer switches a redaction rule off

Mac half and contract, 2026-12-23, on top of `batch/1jk-redactor-leases`.
Reasons and measurements: documentation 09, "One very long value no longer
switches a rule off". Must-fail rows: `mac-1141-mustfail.json` in the tools
repository. No pattern changed; no words a teacher reads changed.

## What Windows must copy
- Contract: `problemReportRedaction.longValueCases` (11 cases, new). Fill
  `{long}` with `repeated.text` written `repeated.times` times and `{blanks}`
  with `blanks` spaces, redact, then
  check `gone`, `stays`, `longValueGoes` (the text written 20 times in a row is
  not there) and that redacting again changes nothing. Do not compare whole
  texts: the two matchers may lose different amounts. Print the case's `why`
  on a failure, never the text.
- No pattern to copy for this issue.

## What Windows must measure first (nothing was measured there)
1. Run the eleven cases on today's `LogRedactor.cs`, in a process of their
   own: running out of stack or memory ends the process and cannot be caught. .NET's matcher is another
   engine: `Regex.Replace` is called with no time limit, and nothing here says
   whether it finishes, throws or takes minutes. Record which, per case.
2. If all eleven pass in reasonable time, Windows needs the test and no product change.
3. If any call throws (a match time limit, say), catch it per rule and do as
   the Mac does: take out each line some rule cannot finish, with the value a
   label at its end names on the line below (blanks shortened before the last
   1,000 characters are read), run every rule again, and write
   only `[removed: token]` if that still fails. Never return the text as it was.
4. Time the 400,000-character cases, and an ordinary report of a few million
   characters before and after any change.
