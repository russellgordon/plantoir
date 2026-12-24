# #1141: a very long value no longer switches a redaction rule off

Mac half and contract, 2026-12-23, on top of `batch/1jk-redactor-leases`.
Reasons and measurements: documentation 09, "One very long value no longer
switches a rule off". Must-fail rows: `mac-1141-mustfail.json` in the tools
repository. No words a teacher reads changed. This branch also corrects the
lease rule of #962 (last section).

## What Windows must copy
- Contract: `problemReportRedaction.longValueCases` (13 cases, new). Fill
  `{long}` with `repeated.text` written `repeated.times` times and `{blanks}`
  with `blanks` spaces, redact, then
  check `gone`, `stays`, `longValueGoes` (the text written 20 times in a row is
  not there) and that redacting again changes nothing. Do not compare whole
  texts: the two matchers may lose different amounts. Print the case's `why`
  on a failure, never the text.
- `secondsAtMost`, where a case has it: redacting once takes no longer.
- Patterns: four changed, `basicAuthHeader`, `bearerHeader`, `labelledSecret`
  and `accountIdentifier`. Copy them character for character. The change is only
  `\s*[:=]?\s*` to `\s*(?:[:=]\s*)?` after `account\s*id`, and
  `["']?\s*Basic` to `(?:["']\s*)?Basic` in `basicAuthHeader`.

## What Windows must measure first (nothing was measured there)
1. Run the thirteen cases on today's `LogRedactor.cs`, in a process of their
   own: running out of stack or memory ends the process and cannot be caught. .NET's matcher is another
   engine: `Regex.Replace` is called with no time limit, and nothing here says
   whether it finishes, throws or takes minutes. Record which, per case.
2. If all thirteen pass in reasonable time, Windows needs the test and no product change.
3. If any call throws (a match time limit, say), catch it per rule and do as
   the Mac does: take out each line some rule cannot finish, with the value a
   label at its end names on the line below (blanks shortened before the last
   1,000 characters are read), run every rule again, and write
   only `[removed: token]` if that still fails. Never return the text as it was.
4. Time the 400,000-character cases, and an ordinary report of a few million
   characters before and after any change.

## Leases: what #962 and #956 on Windows must build
The rule changed on this branch, so build this one, not "any descendant":
- **Own** is a lease whose holder is this program, or a launcher for which this
  program is the first Plantoir program met going up its parents.
  `workLeases.ownDescendants`, 18 cases; `plantoir` in a process is true, false
  or null (its name could not be read).
- First the id: a holder that is this program is own, before its name is asked.
- The walk, in this order for each process from the holder up: not in the table,
  another holder; its name is a Plantoir program's or cannot be read, another
  holder; no parent, or the parent is not in the table, another holder; the
  parent started after it, another holder (asked at every step); the parent is this program, own;
  otherwise go on from the parent. Bounded (32 steps on the Mac).
- The name is `Process.ProcessName` against `ownDescendants.plantoirPrograms`
  (`Plantoir`, `plantoir-mcp`), without regard to case and without `.exe`. Pin
  the list to the contract. Check the names against the real programs once: a
  `plantoir-mcp` started as `dotnet Plantoir.Mcp.dll` is called `dotnet`, which
  no released copy is.
- So the window reads its own `plantoir-mcp`'s build and copy leases, and those
  of any launcher that server starts, as another program's, as `InTheWay` does
  today. The server reads its own launcher's as its own. The outside assistant's
  server is another program wherever it was started from.
- Windows needs the parent's id and start for each step (`Process` gives no
  parent: a toolhelp snapshot or `NtQueryInformationProcess`), and it keeps a
  dead parent's id, so the start is always compared. #956's whole-second starts
  are for the `liveness` case, not for this walk, which compares the table's own.
- `deploy.ps1` takes both leases whoever starts it, and the window must not then
  be held back by the ones of the `deploy.ps1` it started itself.
- A test with real processes: a launcher started by the test is own; the same
  one left behind by a script that ended is not. A real `plantoir-mcp` child
  holding a build lease is not own.
