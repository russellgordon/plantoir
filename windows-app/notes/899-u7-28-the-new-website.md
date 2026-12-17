# #899 u7-28 (#1071, Mac line): the new website after Undo of Roll Over

A deploy made in Plantoir after the Roll Over is a step of its own (#1071 D3a; a scheduled one, D6), newer on the list, so it is undone first; the teacher still meets this message, because Undo Deploy of the section's first deploy keeps the new website online with the one page (D4c, D4d) and leaves the section's record naming it, so the next Undo (the Roll Over) leaves the record apart and asks.

Started 04:21 on 2026-12-17, hard stop 05:51 (90 minutes). Branch `issue/899-u7-28-the-new-website` from `origin/day16/mac-line` 8f6d49c90. Tests first: a5aca5c9c (RED by compile: `UndoNewWebsiteAfterRollOver` did not exist).

## When a teacher meets it

- Roll Over (Start a new website), Deploy from Plantoir, then Edit > Undo twice: the first Undo takes back the deploy (one page on the new website, the record untouched), the second takes back the Roll Over and asks.
- Roll Over, then a deploy that made no step (an outside assistant, Terminal, another computer), then Edit > Undo once: asks.
- Not asked: no deploy since (the record goes back with the Undo), a deploy to a folder only (no record), a record that names last year's website or no site.

## Built

- `UndoNewWebsiteAfterRollOver` (new, `Models/Undo`): the website is the one the record in the place of the step's own `moveApart` op names (`from`), last year's is the kept record (`to`); nil when missing, naming no site, or naming last year's. `afterTheUndo` asks once, Keep changes nothing, Delete asks the host to delete it, then renames last year's record over the new one (one rename, the place never empty). Trail: "Undo Roll Over to a New Year: the new website offered, kept / offered, deleted / offered, not deleted", never a site id or a token (existing event `undoMovedAStep`).
- `UndoWebsiteHost.deleteSite` (default false); `UndoWebsiteHostOverHTTPS`: Netlify `DELETE /sites/{id}`, Cloudflare `DELETE …/pages/projects/{name}`; 404 counts as deleted. `UndoNoWebsiteHost`: the model's default, so a test never reaches a host.
- `EditUndoCommandsModel.askAboutTheNewWebsiteAfter`: after the move returned (the list let go), after the course is shown, before the offer to deploy; only for a `rollOver` Undo that left records apart.
- The alert (`showTheNewWebsiteQuestion`): NSAlert, Delete Website destructive with no key equivalent, Keep Website on the leading side answering Escape; no default button.
- Contract: `shared-rules.json -> undo.wording` four keys (title, message with `{section}` and `{course}`, two buttons), pinned in `UndoSweepFindingsTests`; Windows held by name in `NamedGapLedger.cs` (comment, u7-28). Both gates owed.

## HIG, read live 2026-12-17 (Alerts)

- "If you want to encourage people to read an alert and not just automatically press Return to dismiss it, avoid making any button the default button."
- "Use the destructive style to identify a button that performs a destructive action people didn't deliberately choose."
- "Cancel buttons are typically on the leading side of a row" and "Provide alternative ways to cancel an alert when it makes sense." (Keep Website, which changes nothing, takes Escape.)

## Parked for Russell

- The deletion fails (host does not answer or refuses): no ruled words fit (PARKED 8 not answered). Nothing is said; the record stays; the trail says "offered, not deleted".

## Set aside (Round 30: the log line that would show each)

- Two new websites at once (a section deploying to Netlify and Cloudflare, both deployed since): nothing asked. Trail: the Undo's "2 files left as they were" line.
- Last year's record cannot be renamed back after the website was deleted: the section's next deploy starts another new website. Trail: "action met an error putting last year's website record back".
- A Netlify 404 for a token on another account is taken as already deleted. No line shows it.
- A Redo chosen while the question is open: the question then acts on the records as they stand. No line shows it.

## Owed

- The real publish check (`verify-deploy.sh`, test sites only) of the two DELETE calls: never run here (no real host).
- No test drives the menu model's wiring (`askAboutTheNewWebsiteAfter`); the function it calls is tested whole.

## Runs

- u7-28-2: UndoNewWebsiteAfterRollOverTests, UndoNothingStartsWhileUndoingTests, UndoRealTrashProofSeamTests, UndoScheduledDeployRunStepTests, EditUndoCommandsTests, UndoDeployWebHostTests, UndoRolloverStepTests passed; UndoWriterScanTests failed (the new writer not named).
- u7-28-3: UndoNewWebsiteAfterRollOverTests (9), UndoWriterScanTests, UndoSweepFindingsTests, SharedRulesContractTests: 4 of 4.

## Must-fail rows

`windows-app/notes/899-u7-28-mustfail.json`, 8 rows, each `find` exactly once at head; not run here. Row 1 is "Keep Website deletes nothing", row 2 "last year's website is never deleted". None can wait for ever (the lock test waits at most the list's own two seconds).
