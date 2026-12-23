# Working on Plantoir

**Start here.** This file is the entry point for anyone — human or AI — working
in this repository. It states every rule that overrides default behaviour in a
sentence or two, the gates in brief, and where things live. The rest — each
rule's reasons and history, setting up, the toolchain's traps, the full gates
table — is in [`documentation/working-on-plantoir/`](documentation/working-on-plantoir/),
and the table at the end says which page to read before which kind of work.
Deep dives on the product are in [`documentation/`](documentation/README.md).

## What this is

A teacher writes course notes as Markdown in Obsidian. This project turns that
into a website per class section, using a patched [Quartz
v4.5.0](https://github.com/jackyzha0/quartz/tree/v4.5.0) inside a container the
teacher never sees. There are three surfaces over the same toolchain:

| Surface | Where | What it is |
|---|---|---|
| Launchers | `setup.sh` / `preview.sh` / `deploy.sh` (+ `.ps1`, `.bat`) | The command line. Everything else drives these. |
| macOS app | `mac-app/` — SwiftUI, product name **Plantoir** | The GUI most teachers use. Carries the toolchain inside its bundle. |
| Windows app | `windows-app/` — .NET 9 / WinUI 3 | The same product, built by somebody who cannot read the Swift. |

Shared logic lives in `scripts/*.py` and runs identically on both platforms.
Neither app contains toolchain logic of its own: they write the same
`course_config.json` and run the same scripts.

## Rules that override default behaviour

Each rule keeps its number, because other files cite "CLAUDE.md rule 1". Every
rule is in full, with its reasons, in
[the rules in full](documentation/working-on-plantoir/01-rules-in-full.md).

1. **The GUI never mentions the machinery.** No "toolchain", "script",
   "Docker" or "container" in user-facing text, and none of the assistant's
   plumbing (model names, parameter counts, tokens, context windows, GPU): it
   is "the small assistant" and "the larger assistant". A test enforces it.
2. **A new behaviour goes into the SHARED test suite, or its intent goes to
   the other side as an ISSUE. Never neither.** A sentence, a rule with inputs
   and outputs, or an ordered sequence is a case in [`contracts/`](contracts/README.md);
   anything visual, platform-mechanical or measured is an issue labelled for the
   OTHER platform, with the intent. Something the other side need only KNOW goes
   in the `documentation/` page that owns its subject, not an issue.
3. **Every macOS improvement is written up for Windows, as you go.** A change is
   finished only when its own issue (opened before the merge, carrying the
   release milestone) has a closing comment saying what landed, what was
   measured and which model did which review; anything architectural has a
   section in the owning `documentation/` page, with reasons and rejected
   options; a `windows` issue is opened the same session; and guidance the
   change made wrong is corrected.
4. **Every Windows improvement is written up for the mac, as you go — the same
   rule, pointing the other way.** A `mac` issue (what, why, what was rejected,
   numbers with their hardware, file and test names, match or merely know); a
   proposed contract case is an issue too; what the mac need only know goes in
   `documentation/`; the piece's own issue carries the milestone and its closing
   comment records what landed. Authored contract halves can be proposed from
   either side; derived halves are regenerated only on the mac.
5. **A feature a teacher can see leaves a line on the trail — new or CHANGED.**
   Name the event in `ActivityTrail.Event` AND in
   `contracts/shared-rules.json` → `activityTrail.mustRecord`; change the line
   when the behaviour changes; write a sentence a teacher would recognise; never
   record what is written on a page or a credential.
6. **Branch model: `main` + `dev` + issue branches.** `main` is what shipped and
   takes only merges from `dev` (merge `main` back into `dev` the same session);
   nothing reaches `dev` without Russell saying so, except a Fable director on
   release work, who may do all Git operations but nothing that discards work.
   One `issue/<number>-<slug>` branch per coherent piece, pushed as you go,
   merged `--no-ff`, then deleted locally and remotely with `-d`, never `-D`.
   End every commit with the `Co-Authored-By` trailer; each clone runs
   `git config core.hooksPath .githooks` once; a clone from before 2026-10-28 is
   re-cloned or hard-reset, never pulled.
7. **Colima is shared with other projects.** Never `colima stop` unless
   `docker ps -q`, asked of Colima's own socket
   (`DOCKER_HOST=unix://$HOME/.colima/default/docker.sock`), exits 0 AND prints
   nothing. The Colima VM mounts only `$HOME`.
8. **Swift follows the project style rules; the C# deliberately does not.** The
   Swift rules (no `map`/`filter`/`reduce`, `@Observable`, `// MARK: -`,
   clarity over concision) are in `~/.claude/CLAUDE.md`, the one copy;
   `windows-app/` is idiomatic C#, LINQ included. Do not bring the C# into line
   or propose it.
9. **Driving the interface leaves the machine as you found it — and gives the
   terminal back.** After each stretch of driving the app on the Mac,
   `osascript -e 'tell application "iTerm" to activate'`; put back anything a
   test borrowed (appearance, another app's state) and say what you touched. A
   Windows session owes the same to the terminal it was launched from.
10. **When you think the work is done, rebuild the app before you say so.**
    `xcodegen generate` if files changed, then the Debug `xcodebuild ... build`
    (after the last `xcodebuild test`, which leaves a test host); check the
    `Plantoir.debug.dylib`, never the stub; then leave it QUIT, never relaunch it.
    The [`mac-app` skill](.claude/skills/mac-app/SKILL.md) carries the rest.
11. **How a piece of work is done here: implement, review each chunk, write up
    for Windows as you go, and finish with the documentation.** Release work has
    a Fable director and Opus agents, the model passed explicitly, never a fork;
    implement on the strongest model; at least three independent Opus reviews per
    piece (plan, implementation, fixes), briefed adversarially, findings verified;
    one final Fable sweep of the whole piece before "ready", and one of the whole
    release before the cut; end with a documentation pass found by grep, before
    asking to merge. `GUI-IMPROVEMENTS.md` rows and completed `TODO.md` entries
    are never updated.

## Other standing rules, in brief

- **Setting up** ([page](documentation/working-on-plantoir/02-setting-up.md)): the
  `.xcodeproj` is generated from `mac-app/project.yml`, and the `Vendor/fetch-*`
  scripts are required before generating. On Windows an agent may close a
  running Plantoir without asking, says that it did, and never closes it under a
  build, preview or deploy he is watching; when a round looks done it rebuilds
  for `x64` (`-p:Platform=x64`) without launching; after a force-kill it deletes
  the lease files it orphaned and leaves no `plantoir-mcp` running. The Swift
  module stays `QuartzTeachers`; do not rename it.
- **The toolchain** ([page](documentation/working-on-plantoir/03-toolchain-and-its-traps.md)):
  an edit to `scripts/`, `support/`, `patches/`, `contracts/` or a launcher
  reaches a folder only through the rebuilt app (Trap 1: `xcodegen generate`
  forces the copy; Trap 2: quit the running app first); ask the bundle with
  `grep -c`. A fix existing folders must pick up goes in `build_site.py`'s
  ALWAYS section and is idempotent.
- **The assistant** ([page](documentation/working-on-plantoir/04-assistant-and-example-content.md)):
  the model never does anything; it names a function. Thinking stays off (two
  flags), steer it with code rather than tool descriptions, and adding a tool is
  a routing change.
- **Example content** ([same page](documentation/working-on-plantoir/04-assistant-and-example-content.md)):
  use the [`example-content` skill](.claude/skills/example-content/SKILL.md) for
  payloads; skeletons are generated, never hand-edited.
- **Tests** ([page](documentation/working-on-plantoir/05-testing-and-gates.md)):
  the mac suite runs test classes one at a time (`parallelizable = "NO"`), and
  Windows classes touching process-wide state go in the `SharedActivityState`
  collection. Launchers are snapshots: a launcher fix reaches folders through the
  app bundle.
- **One home per kind of truth** ([page](documentation/working-on-plantoir/06-where-truth-and-work-live.md)):
  never type one of the assistant's sentences into a document or a test — name
  it (`AssistWording.deployWasCancelled`). Work to do is in GitHub issues and
  nowhere else; do not recreate the handoff documents.
- **Interface questions go to Russell as one prototype page** (his ruling,
  2026-12-23: "I love this method of answering questions about UI. It feels WAY
  more efficient. Always use this."). Before interface work is cut, find the
  facts in the code, read the matching Apple Human Interface Guidelines pages
  live, then make one private page: before and after drawings in a macOS look,
  one Windows drawing, every proposed sentence exactly as it would be shown, and
  a short numbered "For you to decide" list with the recommendation first in
  each. He answers by letter and number; only a follow-up ambiguity is asked
  separately. When in doubt, do what Apple's own apps do. The first such page
  settled #1129 (deploy accounts).
- **How a sprint is run rides with the private companion repository**
  `plantoir-dev-setup` (cloned beside this checkout as `vm-tools`): the standing
  rules for directing work (`standing-rules/`, index `MEMORY.md`), the
  director's checklist, the rulings, briefs, proof and gate scripts, and the two
  machine skills. On a new machine clone it, run `./setup-new-machine.sh`, and
  read `briefs/DIRECTOR-CHECKLIST.md` before directing any work.

## Testing — what gates what, in brief

The full table, with every condition, baseline and exception, is in
[Testing: what gates what](documentation/working-on-plantoir/05-testing-and-gates.md).

| Change | Gate |
|---|---|
| Toolchain (launchers, `scripts/`, Dockerfile, patches, `contracts/`) | `./verify.sh` (needs a TTY: `script -q /dev/null ./verify.sh`; one run per Mac; set `PLANTOIR_APP` to the app built from the same tree, never while Russell is at the keyboard). Not on Windows. |
| macOS app | `xcodebuild ... test -only-testing:QuartzTeachersTests`; 4 skipped is the baseline, more means read the reasons. |
| macOS app, real interface | `-only-testing:QuartzTeachersUITests`, alone on a quiet machine; part of no gate. |
| Windows app | `dotnet test Plantoir.Tests/Plantoir.Tests.csproj` (runs the shared Python too); judge by the TOTALS line, never the exit code; named gaps are in `NamedGapLedger.cs`. |
| Windows app, real interface | `.\run-ui-tests.ps1` from the repository root, `PLANTOIR_UI_TESTS=1`; part of no gate; closes a running Plantoir. |
| Assistant routing | Nothing; measured by hand (`research/ai-assist/`). |
| Update signing and feeds | `mac-app/release/test_release_signing.py`, `website/test_update_feed.py`, `website/test_windows_feed.py`; in no suite. |
| Publishing | `./verify-deploy.sh` (`verify-deploy.ps1` on Windows), at every release and when the publishing path changes; not part of `verify.sh`. |

## Where things live

- **Work to do:** [GitHub issues](https://github.com/russellgordon/plantoir/issues), labelled `mac`, `windows`, `toolchain`, `assistant`, `decision`; milestones are releases.
- **Session briefs:** [`MAC-BOOTSTRAP.md`](MAC-BOOTSTRAP.md) for a macOS session; [`WINDOWS-BOOTSTRAP.md`](WINDOWS-BOOTSTRAP.md) for a Windows session, which outlines its plan before implementing.
- **How it works and why:** [`documentation/`](documentation/README.md), 01–13; measurements in [`research/`](research/README.md).
- **What both apps must agree on:** [`contracts/`](contracts/README.md).
- **Releases:** [`RELEASING.md`](RELEASING.md); plans for teachers in [`ROADMAP.md`](ROADMAP.md); the site in [`website/`](website/README.md).
- **History, closed to new entries:** [`GUI-IMPROVEMENTS.md`](GUI-IMPROVEMENTS.md), [`TODO.md`](TODO.md).
- **Procedures:** `.claude/skills/`. [`AGENTS.md`](AGENTS.md) only points here.
- **The full map:** [Where everything else lives](documentation/working-on-plantoir/06-where-truth-and-work-live.md#where-everything-else-lives).

## Before you do X, read Y

| Before you… | Read |
|---|---|
| merge, branch, push, review, or direct release work | [The rules in full](documentation/working-on-plantoir/01-rules-in-full.md), rules 6 and 11 |
| write up a change for the other platform, or add a contract case | [The rules in full](documentation/working-on-plantoir/01-rules-in-full.md), rules 2 to 5, and [`contracts/README.md`](contracts/README.md) |
| touch Colima, Docker or the quit path | [The rules in full](documentation/working-on-plantoir/01-rules-in-full.md), rule 7 |
| set up a machine, build either app, or close or force-kill Plantoir | [Setting up](documentation/working-on-plantoir/02-setting-up.md) |
| edit `scripts/`, `support/`, `patches/`, `contracts/`, a launcher or `build_site.py` | [The toolchain and its traps](documentation/working-on-plantoir/03-toolchain-and-its-traps.md) |
| change the assistant, or course payloads and skeletons | [The assistant and example content](documentation/working-on-plantoir/04-assistant-and-example-content.md) |
| run a gate, read a test run, or decide which gate a change owes | [Testing and gates](documentation/working-on-plantoir/05-testing-and-gates.md) |
| record a decision, a sentence, a measurement, or start a session | [Where truth and work live](documentation/working-on-plantoir/06-where-truth-and-work-live.md) |
