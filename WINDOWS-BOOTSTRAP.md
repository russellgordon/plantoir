# Start here for Windows work

**This file is the brief.** Its mirror is
[`MAC-BOOTSTRAP.md`](MAC-BOOTSTRAP.md), which briefs a session on the macOS
side — read it if you want to know what they are obliged to send you, and what
they do with what you send back. It exists so a Windows session begins the same way
every time: the same reading, the same order of work, and the same obligations
back to the mac side. Read it top to bottom before touching anything, and
follow the plan rule below — it is the only step that is not optional.

The macOS app is further ahead. Your job is to bring Windows into sync **using
the shared contracts**, not by reading Swift.

---

> `WINDOWS-PARITY.md`, the ordered strategy for the milestone "Windows:
> parity with mac v1.4.0", was deleted on 2026-10-04 when that milestone had
> nothing open on the Windows side, as its header said it would be. The open
> `windows` issues are the whole of what is owed.


## 0. Outline the plan before implementing

**Read everything in section 1, then stop and write the plan out for Russell.**
Do not start changing code until he has seen it. The plan should say, briefly:

- what you found already true on this side, and what is genuinely missing;
- what you intend to do, in order, and roughly how long each part looks;
- anything in the contracts that disagrees with what this app actually does —
  **say so rather than "fixing" the app to match**, because the mac side has
  twice found the contract to be the thing that was wrong;
- anything you think should be done differently on Windows, with the reason.

Once he has agreed, **work autonomously**: implement, test, and write up as you
go, without stopping to ask permission for each step.

**For release work, direct it the way the Mac session does** (Russell,
2026-11-13: "I want the Windows agent to work like you do"). Invoke the
[`direct-release` skill](.claude/skills/direct-release/SKILL.md): the main
session runs on Fable and directs, Opus agents implement and review, the
merged tree is gated before it reaches `dev`, and decisions go to Russell
through the question dialog. `CLAUDE.md` rule 6's 2026-11-10 widening covers
a director on this platform too, so a director here merges its own gated
pieces into `dev`; a cut still starts with him asking.

---

## 1. Read these, in this order

1. **`CLAUDE.md`** — the rules that override default behaviour. Rules 2, 4
   and 11 bind you as much as the mac side (11's model names are Claude
   Code's; its last two clauses — handoff as you go, documentation before
   "ready" — are unconditional).
2. **The open `windows` issues — read these FIRST, before any of the prose.**
   They are the whole of what is outstanding on this side; nothing is tracked
   in a Markdown list any more. A milestone says which release an issue is
   pinned to, and `decision` means it needs Russell to choose rather than you
   to implement.

   ```powershell
   gh issue list --repo russellgordon/plantoir --label windows --limit 100
   gh issue view <number> --repo russellgordon/plantoir
   ```

   Pass `--limit`: `gh` shows 30 by default and silently hides the rest, which
   is the failure this whole arrangement was made to stop.
3. **[`documentation/`](documentation/README.md)** — reference, not a work
   list. Architecture, the config contract, the WSL2 background and the
   reasoning behind past decisions, numbered 01–13; each issue points at the
   page that explains it. Read the page an issue names rather than all of them.
   Write-ups for work that already shipped on this port are in
   `documentation/13-windows-port-archive.md` — history, not a specification.
4. **`contracts/README.md`**, then the fourteen JSON files. The coverage table
   there says what is shared and what deliberately is not. Three of the fourteen
   are GENERATED from the mac, one (`undo-action-steps.json`) by the mac's
   `UndoActionStepsTests`, one (`undo-traces.json`) by
   `scripts/make_undo_traces.py`, and one (`scheme-colours.json`) by
   `scripts/make_scheme_colours.py`, and none of those six is hand-edited; the other eight are
   authored and can be corrected from either side — `contracts/README.md` says
   which is which.
5. **`GUI-IMPROVEMENTS.md`**, newest rows first, for what changed up to
   2026-10-08 and why — closed to new entries since then (#480); the closed
   issues by milestone carry what changed after. Read it as HISTORY: where a
   row and a contract disagree, the contract is what is true now.
6. **`windows-app/PROGRESS.md`** for where this app actually stands.

---

## 2. Wire the contracts into `Plantoir.Tests` FIRST

Before changing any behaviour. `contracts/*.json` are the cases the macOS suite
already runs; running the same ones here is what makes "in sync" a fact rather
than an opinion.

Deserialise them with `[Theory]` + `MemberData`. **Never retype a sentence or a
case into a test file** — a literal in a test is the copy that keeps passing
after the product's words change, which is the whole problem these files exist
to solve. Start with `assist-wording.json` and `file-formats.json`: both are
pure data and will show you the shape.

---

## 3. Then work the issues

**There is no ordered work list here any more, and putting one back is the
thing this replaced.** The five items that used to stand in this section had
all shipped, and one of them carried its own correction — *"Built: this was
true when it was written and has not been since"* — for weeks before anybody
noticed the other four were in the same state. Ordering lives on the issue now,
in its milestone and in what it says, where closing it removes it from the
list.

Two things from that old list are worth carrying forward, because they are
reasons rather than tasks:

- **When you stop a preview before deploying, AWAIT the stop.** A stop still
  running when the build starts kills the build, and what deploys is the site
  as it was before.
- **The activity trail came first for a reason.** Every feature after it owes
  a line (`CLAUDE.md` rule 5), and retro-fitting a trail onto a dozen finished
  features costs several times what having it from the start does.

---

## 4. Two things to MEASURE rather than copy

- Whether **Edge** needs the `127.0.0.1` rewrite that Safari forces. Test it by
  hand; a measured "not needed here" is a finding worth writing down.
- Which **progress markers** are yours to write. `app-rules.json` →
  `markerOrigins`: 17 come from shared Python and must match to the character;
  7 come from the launchers and deliberately differ ("Setting up this Mac"
  against "Setting up this PC"). Read your own `.ps1` files rather than copying
  the mac's list — this fails silently, with the progress bar simply stopping
  part-way.

---

## 5. Rules while you work

- **Never hand-edit the generated keys** in `contracts/`. The mac overwrites
  them and the diff looks like vandalism. **Read which they are from each
  file's own `generated.keys`**, never from a list somebody typed into prose:
  this line named three of them until 2026-09-10 and had `toolSchemas` — where
  every tool's ARGUMENTS live — missing, which is why `back_up_course`'s
  arguments changing on the mac arrived here looking like it came from nowhere.
  Only `assist-cases.json` and `app-rules.json` carry that key, because they
  are the two MIXED files and it marks the boundary; `assist-wording.json` is
  generated in full and says so in its `note`, and the eight authored files
  have no generated half to mark.
- **A red contract test is usually a HANDOVER arriving, and the issue naming it
  is often already open.** The mac opens a `windows` issue in the session it
  changes a contract (`CLAUDE.md` rule 3), so a failure in
  `AssistCardCommandTests`, `AssistSurfaceContractTests` or `ContractTests`
  usually means the mac moved and this side has not followed yet. **Read the
  open `windows` issues before filing a new one** — issue #146 was written
  because two tests failed with a bare `Assert.NotNull() Failure: Value is
  null` and were read as nobody having said anything, when #70 had named all
  five phrasings the evening before. Those assertions say where to look now.
  **But check rather than assume**, because #146 was also half RIGHT: a third
  failure in the same run, `back_up_course` gaining a `section`, had no issue
  anywhere. When you find none, say so and open one labelled `mac` — that is
  the same courtesy in reverse, not a complaint.
- **When the handover's issue is milestoned for a LATER release, name the gap
  rather than softening the contract.** `windows-app/Plantoir.Tests/NamedGapLedger.cs`
  carries one entry per key — the key, the issue, the milestone, the reason.
  It began (2026-09-18) with two, the unit-word rename's trail event and
  sentence owed under [#158](https://github.com/russellgordon/plantoir/issues/158);
  from the parity run's bundle 1 (2026-09-30) to the v1.4.0 cut it was the
  parity milestone's burn-down list. Since 2026-10-15 (the catch-up to mac
  1.7.1, #481) every entry carries its OWN milestone, and
  `NamedGapLedgerTests.EveryEntryIsOwedByAMilestoneLaterThanTheLastWindowsRelease`
  fails for any entry whose milestone is not later than the last release
  Windows SHIPPED (read from `website/site.json` and `updates/windows.xml`,
  never the csproj, since #862: `<Version>` names the release being built and
  is raised when its work starts), and `publish.ps1 -Sign` runs the same
  fact against `<Version>` and refuses to build — so an entry left at the cut
  it names is a refused installer, not a memory —
  `documentation/12-windows-app.md` → "Named gaps". Everything not in it is asserted as before, and the ledger fails
  the moment a ledgered thing starts existing here or stops being in the
  contract, so an entry cannot outlive either. **It is allowed only while an
  open issue milestoned LATER than the release being cut owns the work, and
  never for a difference a teacher can see at the current milestone** — that
  one is a defect to fix or a release to hold. Editing the contract to quiet
  your suite (an `appliesOn: ["mac"]` on something this side owes, say) is the
  thing this exists to replace: `contracts/README.md` → "Named gaps" says
  why, and a green run can therefore mean "green, with the debts the ledger names".
- **You MAY propose an authored case** (`scenarios`, `nearMisses`,
  `promptHistory`, and the case lists in the other files). Doing so will make
  the **mac** suite fail until they implement it — that is the mechanism
  working. Name the case so it reads as a proposal and open a GitHub issue
  labelled `mac` saying which case you added and what the mac has to implement
  to make it pass — otherwise the red suite over there reads as damage.
- **Do not run `--write-contracts`.** That is macOS-only.
- **Anything the MAC must now do is a GitHub issue labelled `mac`, opened in
  the same session.** Standing instruction, `CLAUDE.md` rule 4. Those issues
  are the mac's to-do list from you, exactly as the `windows` ones are yours
  from them — an obligation that lives only in prose inside a long file is one
  nobody picks up. Something the mac need only KNOW is not an issue; that goes
  in the `documentation/` page that owns its subject.

  ```powershell
  gh issue create --repo russellgordon/plantoir --label mac --milestone v1.2.0 `
    --title "..." --body-file issue-body.md
  ```

  Labels: `mac`, `windows`, `toolchain`, `assistant` for where it lands (more
  than one is fine), and `decision` when it needs Russell to choose rather than
  somebody to implement. **Plain `gh` is right here** as long as `gh auth
  status` shows one account. `MAC-BOOTSTRAP.md` prefixes every call with
  `GH_TOKEN=$(gh auth token --user russellgordon)` because THAT machine has
  several accounts and `gh auth switch` is global — it would change every other
  session running on it. Copy that form only if this machine grows a second
  account; with one account, `--user russellgordon` naming nothing configured
  fails confusingly.
- **Write every change up before moving on**, to the template in
  `CLAUDE.md` rule 4: what changed, why,
  what you rejected, and — for anything measured — the numbers **with the
  hardware they came from**. "The Vulkan
  build was faster" cannot be acted on; "43 tok/s against 11 on CPU, Intel Iris
  Xe" can. That write-up is the closing comment on the piece's own issue
  (every piece has one, opened before the merge if need be, and it carries
  the release milestone before it closes — the closed issues by milestone are
  the changelog) and the `mac` issue it opens; `GUI-IMPROVEMENTS.md` is
  closed to new entries since 2026-10-08 (#480), so no row.
- **An affordance that lives only in a context menu is invisible to everyone
  else.** If you add a right-click menu, a double-click, a hover or a keyboard
  shortcut, it needs a handoff line **even though nothing on screen changed** —
  that is exactly how the path-bar menu went unnoticed for months.
- **Get each logical chunk looked at by something that is not the thing that
  wrote it** — the plan (after Russell has agreed it, per §0), then the
  implementation, then the fixes, and one sweep of the whole finished piece
  at the very end. `CLAUDE.md` rule 11 names Claude Code's models (Opus for
  the chunk reviews, Fable only for that final sweep — since 2026-09-10)
  because that is what the mac side runs; on your harness it means a
  genuinely independent review of each chunk, with the most capable model
  you have kept for the last look. A
  review of the finished thing arrives too late to change its shape, and the
  shape is usually what is wrong. Verify what a review claims rather than
  acting on it; reviewers are wrong often enough to matter.
- **Finish with a documentation pass, before you say it is ready.** Rule 11's
  last clause, and it is unconditional on both platforms. Grep for what you
  changed rather than trusting your memory of where it is described, and fix
  every place the change made WRONG — starting with `documentation/`, which
  is the folder nothing in the daily rhythm points at. `GUI-IMPROVEMENTS.md`
  rows and completed `TODO.md` entries are the exception: append-only records
  of what was true on their day, never edited.
- **Opening this repository in Plantoir asks about its own `CLAUDE.md` and
  `AGENTS.md`** (it is a working folder; #496). The answer here is always
  **Not Now** — and Enter means Add, so press Escape or click Not Now
  (`documentation/12-windows-app.md` → "Printable pages").

---

## 6. Build and test

```powershell
cd windows-app
.\Vendor\fetch-runtime.ps1            # once per clone or worktree
.\Vendor\fetch-obsidian-addons.ps1    # once per clone or worktree — the build refuses without it (#581)
dotnet build Plantoir/Plantoir.csproj -c Debug
dotnet test  Plantoir.Tests/Plantoir.Tests.csproj
```

**Two prerequisites a fresh machine lacks (#964).** Found setting up a new
Windows 11 machine in 2026-11 (ARM64, Python 3.14.10 from python.org with no
extra packages); without them the suite does not match the development PC:

- **`python-frontmatter` for the `python` on PATH** (`python -m pip install
  python-frontmatter`). `CopyAPageFuzzTests` asks the website builder's own
  code about each page on PATH's Python, and without the package that test
  fails in seconds, saying "No module named 'frontmatter'" and naming
  `python-frontmatter` (until #964 it hung the suite for half an hour).
- **The symbolic-link privilege: turn on Developer Mode** (Settings ▸ System ▸
  For developers), or hold `SeCreateSymbolicLinkPrivilege` another way.
  Without it `scripts/test_site_files.py`'s
  `test_media_reached_through_a_link_is_read` fails with WinError 1314.

**A runtime fetched before #1228 must be fetched again in full.** The build
refuses it ("does not carry Python's packages as pinned, truststore 0.10.5"),
and so does `fetch-runtime.ps1`: delete `windows-app\Vendor\runtime` and
re-run it (about 600 MB). With no runtime fetched at all, the shared tests that
open an address need `truststore` for the `python` on PATH
(`python -m pip install truststore==0.10.5`).

**A runtime fetched before #1010 needs `fetch-runtime.ps1` once more.** The
build refuses it ("does not carry the Visual C++ runtime 14.52.37029.0 ...
beside node.exe", or, for a runtime that has the `node.exe` copy only, "not
beside the native modules that import it"); the re-run places one file,
`vcruntime140.dll`, beside `node.exe` and beside the lightningcss and Typst
compiler modules in `runtime\quartz\node_modules`. The file comes from
Microsoft's own Visual C++ Redistributable (about 18 MB, downloaded and taken
apart, never run, no administrator rights; #1010) and is kept in
`windows-app\Vendor\vc-runtime`, so later repairs download nothing. Without it the website builder's native modules do not
load on a PC that lacks the Visual C++ redistributable, and the development
PC, which has it, would never show it (`documentation/12-windows-app.md` →
"The Visual C++ runtime beside node.exe (#965)").

**Read the TOTALS line, not the exit code.** `dotnet test` exits 1 for a failing
test, for a test host that DIED underneath the run, and for a project that did
not compile; only the output tells them apart, and a dead host prints no totals
line at all. `.\run-tests.ps1` (repo root) runs the same command and says which
happened — a convenience, not a gate, so the raw command stays correct.
`documentation/12-windows-app.md` → "Reading a test run" has the measured
output of each, and why getting this wrong cost the mac a fortnight.

**There is a second suite, and it is opt-in.** `run-ui-tests.ps1` (repo root)
drives the REAL app through UI Automation, for the things `dotnet test` cannot
see: whether a control can be REACHED, whether clicking it opens anything,
whether what is RENDERED matches what the model said, whether a scrolling
panel is cut off at the bottom, and whether a view follows the course a
teacher selected rather than going stale. Run it when you change any of those
things about a view. It needs a desktop session and the foreground, takes a
few minutes, and CLOSES a running Plantoir (saying so, and not reopening it).
It touches nothing of the teacher's: `--state-dir` moves the whole state
folder for the run. See the testing table in `documentation/working-on-plantoir/05-testing-and-gates.md` and "Driving the real
interface" in `documentation/12-windows-app.md`.

**Quit any running copy of Plantoir first**, or the build fails with
`MSB3027 … locked by "Plantoir"`, which reads like a corrupt build rather than
an open app. **You may do that without asking** — standing instruction, see
`documentation/working-on-plantoir/02-setting-up.md` § "Setting up on a new machine":

```powershell
Get-Process -Name Plantoir -ErrorAction SilentlyContinue | Stop-Process -Force
```

Say that you closed it, do not close it out from under a build or deploy he can
watch happening, and leave relaunching to him.

**Standing order, added 2026-08-22: build for `x64`, not AnyCPU, so the
Desktop shortcut picks it up.** The plain `dotnet build` above lands in
`Plantoir\bin\Debug\net9.0-windows10.0.19041.0\win-x64\` — but the **"PT -
Dev" shortcut on Russell's Desktop** points at
`Plantoir\bin\x64\Debug\net9.0-windows10.0.19041.0\win-x64\Plantoir.exe`, a
sibling folder MSBuild only writes to when the `x64` platform is explicit.
Building the plain way leaves that shortcut pointing at a stale binary — he
launches "PT - Dev" expecting today's fix and gets yesterday's. Build:

```powershell
dotnet build Plantoir/Plantoir.csproj -c Debug -p:Platform=x64
```

**When you believe a round of changes is done and are about to report back —
not after every edit — rebuild this way**, the same moment macOS rule 10 in
`CLAUDE.md` names for that side. This makes the fresh build available at the
shortcut; it does **not** mean launching it — relaunching is still his call
(see above, and mac rule 10). Say plainly that the build is ready at "PT -
Dev" when you report back; a "done" that leaves that shortcut stale is not
done, the same way a stale Dock icon is not done on the mac.

**And clean up after the kill.** `Stop-Process` is not Quit, so the app's own
tidying never runs. Two things it would have done:

```powershell
# Lease files whose owner you killed — WorkLease writes them, a clean quit removes them.
Remove-Item "<working folder>\courses\.internal\activity\*.lease"

# Any plantoir-mcp you started to probe a tool over stdio. A stray one holds
# Plantoir.Core.dll open, so the NEXT build fails with the same MSB3027 the
# running app produces — and the message sends you looking for an app that is
# not there.
Get-Process -Name plantoir-mcp -ErrorAction SilentlyContinue | Stop-Process -Force
```

Say what you cleaned up. `documentation/working-on-plantoir/02-setting-up.md` has the reasoning.

Tests touching **preview leases or the publish registry** belong in the
`SharedActivityState` serialized collection: they are process-wide statics and
xUnit parallelises test classes. Skipping that produces an intermittent failure
that looks exactly like a production bug and is not one.

`verify.sh` does **not** run here (bash, and it expects `docker` on PATH), but
"no automated gate" — what this said until 2026-09-07 — is no longer true.
Split it in two:

- **The shared Python IS gated here.** `dotnet test` runs every
  `scripts/test_*.py` through `PythonToolchainTests` — DISCOVERED rather than
  listed, so no count is kept in step by hand (fifteen when this was written on
  2026-09-07, eighteen later the same week) — the same files `verify.sh` runs on the
  mac, in about eight seconds with no Docker, network or credentials. Until then this side ran none of them, so a shared
  file could be broken from this machine with every gate on it green.
  **Since #764 (2026-11-11) they run on the RUNTIME's Python** —
  `windows-app\Vendor\runtime\python\python.exe`, or `PLANTOIR_RUNTIME`'s,
  3.14.10 — whenever a runtime is fetched, and on PATH's `python` only when
  none is; `TheSharedTestsRunOnTheRuntimesPythonWhenOneIsFetched` prints which,
  with its version and OpenSSL. (Before, they ran on PATH's interpreter while
  teachers ran 3.11.9, so the gate had never run them on what ships.) With 93
  files the run takes about five minutes, not eight seconds; with 119, on
  2026-11-14, about eleven minutes alone (10 min 41 s), and each file may run 600 s before it is
  stopped as hung (#916, `documentation/12-windows-app.md` → "A red that is a
  busy PC"). The image's 3.11
  is held only by `RuntimePythonTests.TheSharedScriptsParseAsPython311` (a
  grammar check with known limits — `documentation/02-docker-image.md`).
  **Since #886 it also runs Plantoir Help's `help/tests/test_*.py`**
  (`SharedHelpTestFilePasses`), discovered the same way, from the
  repository root as `verify.sh` runs them, with the runtime's `node` on
  PATH so the search tests run; only the Mac Help book's `hiutil` tests
  skip. Seven files, about two and a half minutes
  (`documentation/12-windows-app.md` → "Plantoir Help on Windows").
- **The IMAGE is not, because Windows has no image at all.** It carries its
  own runtime and builds natively, so a publish driven through the app here
  exercises the bundled runtime, not the image. A change to the Dockerfile or
  the baked files made from Windows is gated only when `verify.sh` runs on the
  mac after the next sync, so say so in a `mac` issue. (This said "Verify those
  by driving a real publish through the app" until 2026-10-23. That was the
  reading CLAUDE.md corrected on 2026-09-27.)
  Publishing itself is gated by `verify-deploy.ps1`, which
  `RELEASING.md` requires — with nothing skipped — for a release that changes
  the publishing path.
