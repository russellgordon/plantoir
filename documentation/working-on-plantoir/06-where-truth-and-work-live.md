# Where the truth lives, where the work is tracked, where everything else lives

One home per kind of truth, where work is tracked and a session begins, and the map of the repository's other documents. Moved from [`CLAUDE.md`](../../CLAUDE.md) word for word.

## Where the truth lives, per kind of truth

The same rule used to be written in four places at once, and three of them
would drift — a sentence in the Swift that says it, in the test that pins it,
in the log row that specified it (while `GUI-IMPROVEMENTS.md` was open), and
in the issue telling Windows to copy it. So each kind of truth now has **one**
home, and everywhere else points at it rather than restating it:

| The question | The one place that answers it |
|---|---|
| What does the assistant SAY to a teacher? | `AssistWording` in the mac app → generated into [`contracts/assist-wording.json`](../../contracts/assist-wording.json). |
| What must HAPPEN, and in what order? | [`contracts/assist-cases.json`](../../contracts/assist-cases.json) — run by both test suites. |
| What is the launcher asked to do, what is a teacher told about what they typed, which progress markers are shared? | [`contracts/app-rules.json`](../../contracts/app-rules.json). |
| How is a teacher's list of class dates read? | [`contracts/schedule-rules.json`](../../contracts/schedule-rules.json). |
| Which page titles carry numbers, what is the next class called, what happens when room is made for one, does Preview offer today's class for the front page (#397), and which published classes are dated too far ahead to deploy unasked (#475)? | [`contracts/class-planning.json`](../../contracts/class-planning.json). |
| What are the backup and archive files called, what section number is offered next, and what may a course code be, at the app and at the command line (#402)? | [`contracts/course-management.json`](../../contracts/course-management.json). |
| What does a scheduled deploy refuse, what does the sidebar filter show, what is stripped from console output, what counts as a curriculum expectation, what is taken out of (and kept in) a problem report, **which events every feature must record on the trail**, when the report asks about the local AI assistant, **which local assistant a teacher may choose (and when one may be removed)**, **where a section's built website is kept — and what happens to a folder that already has one in the old place**, **when quitting asks the teacher first (and when it must never ask)**, **when the app may install a new version of itself, and what a quit does to one that is ready (#204)**, and **when the links checklist is offered, what it says, and what Publish writes from it (#379)**, and **where a teacher is asked about classes dated after the next class, in what order, and where nobody is (#475)**? | [`contracts/shared-rules.json`](../../contracts/shared-rules.json). |
| What keys does `course_config.json` carry, and what decides whether students see a page? | [`contracts/file-formats.json`](../../contracts/file-formats.json) — a FORMAT rather than a behaviour, and the one both apps write and the Python reads. |
| WHY is it that way, and what was rejected? | The [`documentation/`](../README.md) page that owns the subject, for anything an implementer needs; a code comment for anything a reader of the code needs. |
| WHAT changed, WHEN, and what it cost | The closed [GitHub issues](https://github.com/russellgordon/plantoir/issues?q=is%3Aissue+is%3Aclosed), filtered by milestone — the milestone is the release, and the closing comment says what landed, what was measured and which model did which review. Before 2026-10-08, [`GUI-IMPROVEMENTS.md`](../../GUI-IMPROVEMENTS.md), a dated log now **closed to new entries** (#480) and kept as append-only history: a row records what was true that day, is not edited when the behaviour changes again, and is never quoted as the current wording. |
| How does the whole feature work? | [`documentation/10-local-ai-assistant.md`](../10-local-ai-assistant.md). |
| What did we MEASURE? | [`research/`](../../research/README.md) — routing accuracy, model tiers, preview staleness. Never asserted in a test; each file states its own conditions. |
| Which rules override default behaviour? | [`CLAUDE.md`](../../CLAUDE.md), in brief; [the rules in full](01-rules-in-full.md) for their reasons. |

The practical rule that falls out of it: **if you are about to type one of the
assistant's sentences into a document or a test, don't — name it instead.**
`AssistWording.deployWasCancelled`, or `wording.deployWasCancelled` in the
contract. A quoted copy is the one that keeps passing after the product's
words change.

## Where the work is tracked, and where a session begins

**Work still to do is in [GitHub
issues](https://github.com/russellgordon/plantoir/issues), and nowhere else.**
Since 2026-09-08: a `mac` / `windows` / `toolchain` / `assistant` label says
which side it lands on, `decision` says it needs Russell to choose, and a
milestone pins it to a release. Start a session by reading the open issues for
your platform. Nothing is tracked in a Markdown list any more, and adding one
back is the thing this replaced.

**The two handoff documents are gone**, and this is deliberate rather than
lost. `WINDOWS-HANDOFF.md` and `MAC-HANDOFF.md` were deleted on 2026-09-08 and
their reference material moved into
[`documentation/`](../README.md), each section landing in the page
that owns its subject: the assistant's design in 10, folder problems and the
build in 05, publishing races in 07, stopping a preview in 03, the config
writers in 08, the WinUI and ConPTY mechanics in 12, and so on. Write-ups for
work already shipped on the Windows port are archived in
[`13-windows-port-archive.md`](../13-windows-port-archive.md).

The reason they went: each had become three things at once — a to-do list, a
changelog, and a manual — and only the third was worth keeping. The to-do list
is now GitHub issues, the changelog is the closed issues by milestone (it was
`GUI-IMPROVEMENTS.md` until that log closed on 2026-10-08, #480), and the
manual is `documentation/`, where somebody looking up how a thing works will
actually find it. **Do not recreate them.** A change written for the other
platform goes in the documentation page that owns its subject, and the issue
points at it.

(The old `AI-ASSIST-HANDOFF.md` went the same way earlier: it was a record of
how the assistant was built, and it now lives in
[`research/ai-assist/HISTORY.md`](../../research/ai-assist/HISTORY.md).)

**Starting work on the macOS app? Open
[`MAC-BOOTSTRAP.md`](../../MAC-BOOTSTRAP.md)** — how to add a feature here so it
reaches Windows as data rather than as a surprise, and how to take work that
came from Windows.

**Starting work on the Windows app? Open
[`WINDOWS-BOOTSTRAP.md`](../../WINDOWS-BOOTSTRAP.md) first** — it is the brief for
that session: what to read, what to do in what order, and the obligations back
to this side. It also carries the one rule that is not optional there: **outline
the plan before implementing anything**, then work autonomously once it is
agreed. What follows is the same reading order, in short:

1. **[`CLAUDE.md`](../../CLAUDE.md)**, for the rules that override default behaviour.
2. **The open `windows` issues** — everything outstanding on that side.
3. **[`documentation/`](../README.md)** — architecture, the config
   contract, and the reasoning behind the decisions, numbered 01–13. Read the
   page an issue points at rather than all of them.
4. **[`contracts/README.md`](../../contracts/README.md)**, then the JSON files — its coverage table says what is shared and what deliberately is not.
   These are the acceptance list: wire them into `Plantoir.Tests` and the
   assistant's behaviour is tested rather than eyeballed. **Do not retype the
   sentences or the scenarios into your test files** — deserialise them.
5. **[`GUI-IMPROVEMENTS.md`](../../GUI-IMPROVEMENTS.md)**, newest rows first, for
   what changed up to 2026-10-08 and why; it is closed to new entries since
   then (#480), and the closed issues by milestone carry what changed after.
   Read it as history; where a row and the contract disagree, the contract is
   what is true now.
6. **[`windows-app/PROGRESS.md`](../../windows-app/PROGRESS.md)** for where that app
   actually stands.

(The two contract cases once flagged here as known-failing — "deploy with a
preview running" and "deploy while that section is already busy" — are now
implemented and passing on both platforms; see `GUI-IMPROVEMENTS.md` rows
263, 282, 283, 317 and 318. Confirmed by adversarial review 2026-08-24.)

## Where everything else lives

| Read this | When |
|---|---|
| [`documentation/`](../README.md) | How the toolchain works AND why, numbered 01–13: overview, image, launchers, course setup, build pipeline, Quartz customizations, deployment, config reference, mac app, local AI assistant, release strategy, Windows app, and the Windows-port archive. Since 2026-09-08 this is also where the reasoning behind a decision lives — what was chosen, what was rejected, what was measured. |
| [`GUI-IMPROVEMENTS.md`](../../GUI-IMPROVEMENTS.md) | The dated log of every GUI change up to 2026-10-08, rows 1 to 748 — **closed to new entries** since then (#480; the closing comment on the issue and the `documentation/` section carry what a row did). Read it as HISTORY: it used to be described as "the spec", and `contracts/` is what a test should be written against now. |
| [`MAC-BOOTSTRAP.md`](../../MAC-BOOTSTRAP.md) | **The brief for a macOS session**: adding a feature responsibly here, and taking work that arrived from Windows. |
| [`WINDOWS-BOOTSTRAP.md`](../../WINDOWS-BOOTSTRAP.md) | **The brief for a Windows session**: what to read, the order of work, the rules while working, and the plan-first rule. Point a Windows agent at this file. |
| [GitHub issues](https://github.com/russellgordon/plantoir/issues) | **Everything still to do**, on either platform. Labelled `mac`, `windows`, `toolchain`, `assistant`, `decision`; milestones pin an issue to a release. |
| [`documentation/13-windows-port-archive.md`](../13-windows-port-archive.md) | Write-ups for Windows-port work verified shipped as of 2026-08-22, kept for the reasoning. **History, not a specification** — where it and a contract disagree, the contract is true. Closed to new entries. |
| [`contracts/`](../../contracts/README.md) | **The Plantoir contract**: what the two apps must agree on, as data both test suites run — the assistant's sentences and behaviour, launcher arguments, validation wording, failure explanations, date reading, class naming, file names, progress markers, preview ports. Three of the fourteen files are generated from the macOS app by `Plantoir --write-contracts` and must never be hand-edited, one more, `undo-traces.json`, is generated by `scripts/make_undo_traces.py` and is changed only by changing that script, one more, `scheme-colours.json`, is generated by `scripts/make_scheme_colours.py` from the colour schemes (#1195), and one, `undo-action-steps.json`, is written by the mac's `UndoActionStepsTests` from the real action code (#899, U3); the other eight — `shared-rules.json` and `undo-json-cases.json` among them — are AUTHORED, and can be proposed or corrected from either platform. `contracts/README.md` says which is which, and this line used to say "never hand-edited" of all ten, which sent a Windows session on 2026-09-08 to ask the mac for an edit it could make itself. Its coverage table says what is deliberately NOT shared, and why. |
| [`ROADMAP.md`](../../ROADMAP.md) | **What is planned, for teachers**, release by release in plain words — a view of the open issues' milestones, not a second tracker. Trimmed, never appended to: a released version's section is deleted at the cut (`RELEASING.md` → "Trim the roadmap"), and the issues stay the source of truth. |
| [`RELEASING.md`](../../RELEASING.md) | Cutting a release: signing, bundling, the frozen asset names both platforms depend on, and — since #204 — the mac's update feed, built and signed at the cut, the one-time dress rehearsal of the updater, and — since Windows 1.4.2 — the Windows update feed. |
| [`website/`](../../website/README.md) | **plantoir.app.** The marketing site's SOURCES — a layout, a stylesheet, one file per page, and the screenshot harness. `python3 website/build.py` writes `site/`, and `--deploy` deploys it to Netlify — the site is not Git-connected, so nothing deploys on push. `site/` is a build output and hand-edits to it are overwritten. The release version line lives in `website/site.json`. Screenshots are captured from the real app and the real class sites by `website/shots/capture.py`, in both colour schemes. |
| [`TODO.md`](../../TODO.md) | **Closed to new entries** since 2026-09-08 — deferred work is a GitHub issue now. What is left is append-only history like a `GUI-IMPROVEMENTS.md` row: an entry records what was true on its day and what the entry itself got wrong, and is not rewritten when the behaviour changes again. |
| [`AGENTS.md`](../../AGENTS.md) | How `CLAUDE.md` reaches an agent that looks for `AGENTS.md` rather than `CLAUDE.md`. It is a POINTER, four sentences long, and deliberately carries no rules of its own — a second copy of the rules is a second copy to keep in step, and the one that used to live beside it went stale exactly that way. |
| [`research/`](../../research/README.md) | Measurement records the code cites as evidence — the assistant's model choices, the preview-staleness findings. Not an automated gate; each file states its own conditions. |
| [`mac-app/README.md`](../../mac-app/README.md) · [`windows-app/PROGRESS.md`](../../windows-app/PROGRESS.md) | Per-app build, test and layout notes. |
| [`README.md`](../../README.md) | The repository's front page: sends teachers to plantoir.app and orients developers who want to fork. [`PRESENTATION.md`](../../PRESENTATION.md) is the 2025 workshop document it replaced, preserved as a historical artifact — leave it as it stands. |
| `.claude/skills/` | Task-specific procedures: `example-content` and `bc-example-content` (payloads and skeletons), `marketing-screenshots` (re-shooting plantoir.app's pictures), `mac-app` (building so it can actually be run), `cut-release`, `ui-review` (the review page before a cut that changes the interface), `direct-release` (how a release run is directed, on either platform). Invoke the skill rather than reconstructing its steps. |
