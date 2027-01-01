# Releasing Plantoir

**One product, one version series, one GitHub release carrying both platforms'
assets.** The product version lives in ONE place — `<Version>` in
`windows-app/Plantoir/Plantoir.csproj` — and `MARKETING_VERSION` in
`mac-app/project.yml` must say the same number once both platforms have
shipped it. The About panels read them, and every platform whose asset a cut
attaches must match the tag; a platform that ships nothing in a cut ships no
bundle under that tag until it passes that version's contracts ("Two
platforms, one version series", below). On `dev` each file names the release
being BUILT, raised when work on it starts, so a test build says the release
it is heading for ("When the number is raised", below, #861).

> **Which repository?** plantoir.app's download links resolve against
> `github.com/russellgordon/plantoir`, which matches `origin`. Pass
> `-R russellgordon/plantoir` explicitly to every `gh` command — a release
> published to the wrong repository leaves the site's evergreen links serving
> nothing.

## Two platforms, one version series — and when they lag

Decided 2026-08-20, the day Windows 1.1.0 was ready while the mac had no code
changes at all. The rule that resolves every case of "which number goes on
this build":

**The version number names which CONTRACTS the build passes, never "what
changed on this platform."** The two apps are coupled through
[`contracts/`](contracts/README.md): a contract vintage is part of the
version, and a teacher saying "I'm on 1.1.0" must pin down exactly one set of
sentences and rules regardless of their OS. On `dev` the number is the
TARGET, raised when work on a release starts ("When the number is raised",
#861); a bundle EARNS it at the gate, and only a bundle that passed the gate
ships under it. Three consequences:

- **A platform may ship a version the other is not ready for.** The tag goes
  up carrying the ready platform's assets; GitHub releases accept assets
  added later, so the other platform's binary JOINS the same release when it
  qualifies. Until then, plantoir.app's two download buttons simply point at
  different releases — each honestly labelled. (If the catch-up work turns
  out to change behaviour, it becomes the next patch version instead, and
  the ready platform re-attaches unchanged.)

  **That labelling is not optional, it is a broken download otherwise.** Both
  cards normally use GitHub's evergreen `releases/latest/download/<asset>`
  URL, which begins resolving to the new release the instant it publishes —
  so the lagging platform's button 404s until its binary joins. Pin that card
  to the last release that has the asset, note the older version on it, and
  **un-pin it when the platform catches up**: a pinned card keeps serving an
  old version from a button that looks perfectly healthy, which is why the
  un-pinning is the half that gets forgotten. Done first for v1.1.0
  (Windows only), 2026-08-20; the procedure is in the `cut-release` skill.
  Since v1.4.0 the pin is DATA — `website/site.json` → `downloads[].pinned`
  — not an edited link in `index.html`.
- **"No code changes" does not exempt a platform from the gate.** A mac DMG
  gets the 1.1.0 label only when a mac session has made its suite green
  against the 1.1.0 contracts. An unchanged binary re-badged with a new
  number would claim contracts it was never tested against.

  **Worked example, 2026-08-20 — the gate this rule was written for, run.**
  The mac's list was: implement the teacher-made-link explainer case, retire
  the three obsolete WSL-setup cases, run `./verify.sh` against the changed
  shared scripts, and do the two verifications Windows asked for. All
  four came back green and **none of them required a behaviour change**, so
  the DMG joined v1.1.0 rather than becoming 1.1.1. The verifications are
  the part worth copying: both were "prove it against the real app", and
  both found something a code read alone would have got wrong — the
  assistant's warm-up race IS present on the mac (measured: 1.7 s warm
  against 3.1 s racing it) but cannot produce the failure Windows fixed, and
  the run-transcript gap that mirrors the Windows one is unreachable here
  because every task launches through `/bin/bash`. A gate that only asks
  "does it compile" would have passed both without learning either.

  **A behaviour DID change before that cut, and it did not move the number
  — here is the test that decides such cases.** Testing the candidate turned
  up the mac blocking its main thread while setting up a new working folder,
  which Windows 1.1.0 already handles properly. Ask: **does this bring the
  lagging platform UP TO the number, or does it change what the number
  means?** Windows shipped 1.1.0 with the good behaviour, so the mac lacking
  it was the mac being behind 1.1.0 — fixing it makes the two agree on what
  1.1.0 is, and 1.1.0 is still the right label. The answer would be the
  opposite for a change neither platform has shipped: that one earns the
  next number, because a teacher on Windows 1.1.0 would not have it.
- **Release notes say "macOS: no changes" (or the reverse) plainly** when a
  platform ships under a new number without behaviour changes. That sentence
  is the entire cost of keeping one series, and it is cheaper than every
  support conversation under two.

**Build numbers** exist to uniquely name BITS — the trail prints
"Plantoir 1.1.0 (build)" into problem reports, and two artifacts must never
share a name. So: derive, never hand-maintain — `git rev-list --count HEAD`
at bundle-build time — bump on every build that leaves the dev machine
(every DMG and installer, including ones handed to a tester), and never
reset the count, across marketing versions, forever.

**The mac does this in `publish.sh`**, which passes
`CURRENT_PROJECT_VERSION=$(git rev-list --count HEAD)` to `xcodebuild`;
`project.yml` carries `"0"` as a placeholder for local builds, and
`Info.plist` reads `$(MARKETING_VERSION)` / `$(CURRENT_PROJECT_VERSION)`
rather than repeating their values. **This paragraph claimed the mac
"follows this today" from the day it was written until 2026-08-20, and it
was not true**: both plist keys were the literal `1.0.0`, so every 1.0.0
build also reported build 1.0.0 and no two artifacts could be told apart.
Found while qualifying the mac for v1.1.0. The Windows bundle should adopt
the same number as its version's fourth field when convenient (its trail
currently prints the patch digit, which conflates two ideas).

## When the number is raised (#861)

Ruled by Russell on 2026-11-13, after he asked why test builds did not say
2.0.0. **The number in each platform's project file is raised when work on a
release starts, and the cut CHECKS it rather than raising it.**

- **When.** When work on a platform's next release starts: right after the
  merge of `main` back into `dev` that ends that platform's previous cut
  (the bullet "After a cut", below, says which platforms that is). Raise
  `MARKETING_VERSION` in `mac-app/project.yml` (and `<Version>` in
  `windows-app/Plantoir/Plantoir.csproj`, on that side) to the number of
  that release's milestone, in a commit of its own on `dev`, then re-run
  `xcodegen generate`. From then on every build from `dev`, Debug included,
  says the release it is heading for in About, on the trail and in a problem
  report. Before #861 the number moved as a step of the cut, so for the whole
  of a release's development every test build carried the last RELEASED
  number, and a build under test could not be told from the installed copy.
- **At the cut.** Every platform whose asset is attached must ALREADY read
  the tag's number (checklist step 1, the `cut-release` skill's step 5). A
  lower number is a stop and a question: the start-of-work raise was missed.
  Raise it and rebuild only after the platform's gate has run at that number.
- **A platform that ships nothing in a cut** leaves its number where it is:
  usually at or above the tag, because it names the release that platform is
  working toward. Nothing reads that number to decide what shipped. The
  download cards and the feed checks read `website/site.json` and the feeds
  (below), never a project file.
- **After a cut, each platform's number on `dev` is the next release THAT
  platform will ship.** Once `main` is merged back into `dev`, raise the
  number of each platform that SHIPPED in the cut to the next release's
  milestone number, in a commit of its own, then re-run `xcodegen generate`
  for the mac. A platform that shipped nothing keeps its number until its own
  cut: its next release is the catch-up that joins the tag just cut, at that
  tag's number, or, if it will skip that tag, the release its next run works
  toward (Windows sat at 1.9.0 through the mac-only 1.9.1 and 1.9.2 and
  joined v1.9.3 directly; the `direct-release` skill's "Opening a run"
  raises it then). It is raised after that catch-up, the same way. Three cases,
  walked through:
  - *Both platforms ship 2.0.0.* Both files read 2.0.0 at the cut. After the
    merge back, both go to the next milestone's number (say 2.1.0).
  - *The mac ships 2.0.0 alone, then Windows catches up.* Both files read
    2.0.0 at the mac's cut, because both were raised when work on 2.0.0
    started. After the merge back, `MARKETING_VERSION` goes to 2.1.0 and
    `<Version>` stays at 2.0.0. The Windows catch-up joins v2.0.0 with
    `<Version>` 2.0.0, which matches the tag, and only after it does
    `<Version>` go to 2.1.0.
  - *A 1.9.4 hotfix while `dev` says 2.0.0.* See the next bullet.
- **A hotfix is built from what SHIPPED, on a branch of its own, and keeps
  its own number.** A hotfix here means a patch release that must not carry
  `dev`'s unreleased work. None has been cut this way yet: measured on
  2026-11-13, every release from v1.9.0 to v1.9.3, patches included, was a
  merge of `dev` into `main` (`git log --first-parent v1.9.0..main`). Between
  cuts `main` also takes website commits, feed corrections and merges of
  `dev` (8107d8723, the Windows catch-up to v1.9.3; 5ff48304b, a website
  correction). Since #861 each such merge brings `dev`'s raised number and
  `dev`'s unreleased code onto `main`, so `main` is NOT a hotfix base in
  general. The procedure:
  **`<base>`, defined once per platform:** the commit that platform's
  shipped bundle was built from. For the mac after v1.9.3 it is the tag,
  `v1.9.3`. For Windows it is the catch-up merge that joined that tag,
  8107d8723, not the tag: `git diff --stat v1.9.3 main -- windows-app/`
  prints 120 files, all from the catch-up itself, and from 8107d8723 it
  prints nothing. Every command below uses `<base>`. **The shared folders**
  are `scripts/ support/ patches/ contracts/ Dockerfile` and the launchers
  (`setup`, `preview` and `deploy`, each as `.sh`, `.ps1` and `.bat`).
  1. Branch `hotfix/<version>` from `<base>`. Raise that platform's number
     there, and only there (1.9.3 to 1.9.4); `dev` keeps its own (2.0.0).
  2. **The check, on the branch, before the bundle is built and before it
     merges.** Mechanical:
     `git rev-list --first-parent --merges <base>..hotfix/<version>` prints
     nothing, so no merge has come onto the branch since what shipped. Run
     against `main` on 2026-11-13 from `v1.9.3` it printed two (8107d8723
     and 5ff48304b), the right refusal; on a branch made from v1.9.3 with
     one commit it printed nothing. Then read, for the mac,
     `git diff --stat <base> hotfix/<version> -- mac-app/ scripts/ support/ patches/ contracts/ Dockerfile setup.sh preview.sh deploy.sh setup.ps1 preview.ps1 deploy.ps1 setup.bat preview.bat deploy.bat`
     (for Windows, `windows-app/` in place of `mac-app/`): it must list only
     the hotfix's own files and the version line. Which files those are is
     a judgement, so this half is read, not computed.
  3. Merge the branch into `main` with `--no-ff`, and put the TAG on that
     merge commit on `main` (CLAUDE.md rule 6: release tags point at
     `main`), never on the hotfix branch. For the tagged commit to be what
     the bundle was built from, `main` must hold nothing of that platform's
     or of the shared folders beyond `<base>`. Before the merge, for the mac,
     `git diff --stat <base> main -- mac-app/ scripts/ support/ patches/ contracts/ Dockerfile setup.sh preview.sh deploy.sh setup.ps1 preview.ps1 deploy.ps1 setup.bat preview.bat deploy.bat`
     (for Windows, `windows-app/` in place of `mac-app/`) must print
     nothing. If it prints anything, or if `<base>` is older than `main`'s
     last release because a newer one is already out, this procedure does
     not cover it: the director asks Russell. **As written today, every mac
     hotfix goes to Russell for a decision**: measured on 2026-11-13, the
     mac command from `v1.9.3` prints `10 files changed`, shared `scripts/`
     files the Windows catch-up merge brought to `main`, so the tagged merge
     would not be the commit the bundle was built from. The Windows command
     from 8107d8723 prints nothing. Then make the website commit on `main`.
  4. Merge `main` back into `dev`, as after any cut. Both sides have changed
     the mac's version line from the last release (`main` to 1.9.4, `dev` to
     2.0.0), so git stops on `project.yml`: resolve it to `dev`'s side,
     because `dev` keeps the next release's number. The csproj conflicts the
     same way since #862 raised `<Version>` on `dev` to 2.0.0 (2026-11-13),
     and resolves the same way, to `dev`'s side. The next cut's check (checklist step 1)
     confirms the result, since the platform it ships must read that cut's
     tag. Delete the hotfix branch.
  If the hotfix takes the very number `dev` is heading for (`dev` at 1.9.4
  and a 1.9.4 hotfix), `dev`'s release has to move up: that is a question
  for Russell, since its milestone moves with it.
- **`website/site.json`'s `version` does not move early.** It is the
  RELEASED version line plantoir.app prints, and it moves at the cut, when
  the release is public.

**What reads the number, measured on 2026-11-13 with `MARKETING_VERSION` at
2.0.0 on `dev`:** the About panel, `AppUpdates.runningVersion` (the trail's
version text) and the problem report read the built bundle's
`CFBundleShortVersionString`; `publish.sh` reads it for a rehearsal's
version; `update_feed.py` reads it out of the DMG it is given. No Swift test
or contract case pins it. Two website checks read the project files, and
both had to change: `build.py`'s `feed_version_refusal` (and its Windows twin
`windows_feed.version_refusal`) refused any deploy whose feed's newest
version was not the project's number, which with the number raised early
refuses every deploy after a cut that skips a platform; and
`test_build_data.py`'s pin test computed each card's expected pin from the
project's number. Both now read the release a platform last SHIPPED in: the
feed's newest item, held against `site.json`'s version line or that
platform's pin (`build.shipped_version`). A project number BELOW its feed is
still refused, since only a number moved backwards can cause it. A Debug
build still carries no update feed (`SUFeedURL` is empty). macOS's Help cache
files a book by the app's version (#839), so a Debug build at 2.0.0 no longer
shares an entry with an installed 1.9.3; Debug builds still share one with
each other, as before.

**On Windows (#862), measured on 2026-11-13 with `<Version>` at 2.0.0 on
`dev`:** About, the trail's opening line and the problem report read the
assembly's version, so a test build says 2.0.0 (`AppOpenedAndClosedTests`
reads the csproj and follows it). A Debug build checks no feed
(`AppUpdates.FeedFor(developmentBuild)` is null), so it offers, refuses and
records no update. `publish.ps1` names the installer and zip from it.
`windows_feed.version_refusal` returns nothing at 2.0.0 on the committed
files, and `website/test_windows_feed.py` (23) and `test_build_data.py` (79,
3 skipped as the Mac's) pass. One reader had to change: the named-gap
ledger's test compared every entry with `<Version>`, which at 2.0.0 turned all
116 entries owed by v2.0.0 red the day the number moved. It now compares with
the last release Windows SHIPPED, read from `site.json` and the Windows feed
as the deploy reads them, and the cut is checked by `publish.ps1 -Sign`
against `<Version>` instead (short version, step 2). One trail effect to
know: the app writes `updated from … to …, by hand` whenever the version it
last opened as differs, so on a PC with an installed 1.9.3 beside a 2.0.0
test build, each switch between the two writes one such line. **Never install
an unsigned `publish.ps1` bundle over a real copy**: it carries the
release-in-progress number, and the update check offers only a NEWER
version, so that copy would never be offered the real release of the same
number (#862 review, read from `AppUpdater.cs`, not measured by an install).

**Rejected:** raising it at the cut, as before (the test builds lie for the
whole of a release); deriving it from the milestone at build time (a build
would then depend on the network and on GitHub's state); and raising
`site.json` with it (plantoir.app would announce a release that is not out).

## Landed since v1.9.3 — ships in the next release

Features that are **complete, merged to `dev`, and waiting only for a tag**.
This is a reading aid, not a source of truth: the release notes are drafted
from the commits since the last tag, so anything merged is carried whether or
not it is listed here. What the list buys is the thing commits do not say —
whether a teacher will notice, and whether both platforms have it.

**Clear this list when the tag goes up**, in the same commit that moves the
version line. A list that survives its own release is worse than no list.

| Landed | What a teacher sees | Platforms | Issue |
|---|---|---|---|


## Warnings the release notes MUST carry

Separate from the table above, and it has to be: that table is for what a
teacher gains, and this is for what they must DO — the sentences a teacher has
to read before updating, not after. The notes are drafted from the commits, and
a caution buried in a commit body is a caution that gets summarised away.

Same rule as the table: **clear this list when the tag goes up**, in the same
commit that moves the version line.

| Added | The warning | Why it cannot be left out |
|---|---|---|

## Trim the roadmap

[`ROADMAP.md`](ROADMAP.md) is the plain-words view of the open milestones,
written for teachers. **When the tag goes up, delete the released version's
section** — or, on a cut that carries one platform only, delete what shipped
and keep the other platform's lines until its download joins the release —
and update its "Last updated" line and current release number, in the same
commit that moves the version line. Then compare the issue numbers it lists
(`grep -o 'issues/[0-9]*' ROADMAP.md`) with the open milestones on GitHub, and
move or remove any line whose issue has moved or closed. A roadmap that still lists a
shipped release as "next" is the same failure as a "Landed since" table that
survives its own release. Its last section says how it is kept between
releases.

## The short version

For future-you, mid-school-year, who remembers nothing. The whys are below.

1. **Everything merged and green?** Both sides on `main`; `dotnet test` passes
   in `windows-app/`; the mac unit suite passes, and so does a Release build
   with Xcode 27.2 (the checklist's step 2 has the command, #744). **Then open
   `windows-app/Plantoir.Tests/NamedGapLedger.cs`** — green can carry named
   gaps, and step 2 says what to check in it. Then **actually publish a
   section from an app** — see step 2 for why that is not optional. And
   **revisit the npm audit** (#667): read verify.sh's npm-audit line, and on
   Windows run `windows-app\audit-runtime.ps1` (#685) (step 2).
   **2.0.0 is not cut while #966 is open:** a Mac on macOS 15.0 to 15.7.6
   must be told why it gets no update ("The update feed (macOS)", "The oldest
   macOS").
1a. **Minor releases (x.y.0) only: is Cloudflare Pages still safe?** Check
   Cloudflare's changelog for a Pages end-of-life date and whether Workers now
   takes custom domains with outside nameservers. Checklist step 1a says what
   to look for and what to do.
2. **Check the version** in `windows-app/Plantoir/Plantoir.csproj` and
   `mac-app/project.yml`: **every platform whose asset this cut attaches must
   already read the tag's number**, raised on `dev` when work on the release
   started ("When the number is raised", above); a lower number is a stop.
   A platform that ships nothing in this cut leaves its number alone (see
   "Two platforms, one version series" above, and the `cut-release` skill's
   step 5). Until #861 (2026-11-13) this step RAISED the number: for v1.4.0,
   a mac-only cut, `MARKETING_VERSION` went to 1.4.0 before `publish.sh
   -Sign` and the csproj stayed at 1.1.0. **The ledger is checked against
   this cut by `publish.ps1 -Sign` itself** (step 3, #862): the ordinary
   suite compares every ledger entry's milestone with the last release
   Windows SHIPPED (`site.json` and `updates/windows.xml`), because
   `<Version>` already names the release in progress and its entries are
   allowed while its work is open, so the run in step 1 is green with entries
   this cut must not carry. `publish.ps1 -Sign` runs `NamedGapLedgerTests`
   with `PLANTOIR_LEDGER_BASELINE=build` before it signs or builds anything,
   and REFUSES while any entry's milestone is not later than `<Version>`,
   naming each; `publish.ps1 -CheckLedgerOnly` makes the same check and stops,
   so run it here. **Never build the installer another way**: a hand-run
   `dotnet publish` skips this check, the engine check and the installer.
   (Until #862 this step said to run `dotnet test` AGAIN once the csproj's
   version changed, because the suite compared with `<Version>`.)
3. **Build the signed Windows bundle**: first **re-run
   `windows-app\Vendor\fetch-runtime.ps1`** — it returns at once when the
   runtime is current, and fetches only `runtime\vendor` (Paged.js, Latin
   Modern, function-plot, Pyodide, the TikZ engine, GeoGebra's engine; about
   56 MB before GeoGebra joined, under a minute — 49 s measured on the build
   PC on 2026-10-22, 31 s for a vendor-only run on 2026-10-28) when the
   runtime predates any of them. **A BASE pin change is different: the fetch
   REFUSES** when the manifest's Node, Python, Quartz, wrangler or emoji,
   or a package moved inside Quartz's tree (#1119), differs from its pin
   (#675's Node 22.23.4 is one), because that phase
   cannot be redone in place — delete `windows-app\Vendor\runtime` and
   re-run it, a full fetch of about 600 MB (218 s on the build PC, Lenovo
   20QES70500, 2026-10-28). `publish.ps1` never runs it, and the build now
   REFUSES a runtime whose manifest lacks those keys rather than ship one
   without them (#503; `pyodide` joined the keys with #568, so every runtime
   made before 2026-10-22 is refused until the fetch is re-run), and **run
   `windows-app\Vendor\fetch-obsidian-addons.ps1`** — it returns at once when
   the seven add-on files already match the contract's pins, and the build
   REFUSES a missing or stale copy (#581), and **run `windows-app\Vendor\fetch-llama.ps1`** — `publish.ps1` refuses a bundle without the assistant's engine, which the signed 1.9.0 shipped without (#700). Then `az login`, then
   `cd windows-app; powershell -File publish.ps1 -Sign`. It fails fast with the
   remedy if anything is missing, and before the build it refuses Plantoir Help
   while a page is a stub, names something Windows has no words for, or says
   what only a Mac has (#886; `python3 help/build_help.py --release-windows
   <scratch folder>` lists what is left, on either platform). Output lands in `windows-app\dist\PlantoirSetup.exe`
   (and `Plantoir-win-x64.zip`). **After installing it over the previous
   version, check the tools copy read nothing (#559):** the first launch's
   `working folder tools copied` line has no "(K read in full)" bracket and
   `startup.log`'s `tools copy finished` says `0 read in full`; if not,
   compare one file's ticks in `{app}\Toolchain\.hashes` with its
   `LastWriteTimeUtc.Ticks` (`documentation/12-windows-app.md` → "What the
   director must check at the cut"). **Run the installer harness and measure
   one upgrade over the previous Windows release** (#700, checklist step 3a).
   **Then build and sign the Windows update feed
   from that exact installer, and commit it** ("The update feed (Windows)",
   below) — the `cut-release` skill does not do this for you, and a Windows
   release whose feed was not rebuilt is one no installed copy is offered.
4. **Build the signed & notarized macOS bundle**, with **Xcode 27.2**:
   `cd mac-app; ./publish.sh -Sign`. Output lands in `mac-app/dist/Plantoir-macOS.dmg`.
   27.2 is the one Xcode on this Mac (`/Applications/Xcode.app`), and
   `xcode-select` points at it. Check that the `Xcode:` line `publish.sh`
   prints in its step 3 says 27.2 before notarization starts (#745;
   `documentation/09-mac-app.md` → "Which Xcode builds Plantoir (#745)").
   **2.0.0 is not cut until a candidate built with 27.2 has been fully tested
   on macOS 27** (Russell, 2026-11-18, #745; checklist step 4).
   Since #204 it also signs the updater inside the app item by item and REFUSES
   a bundle whose updater is not on the app's own team, before notarization.
   Since #312 it also fetches and signs the website builder's helper programs
   (Vendor/fetch-helpers.sh, release/sign-helpers.sh); since #495 it fetches
   Obsidian's add-ons for diagrams and graphs (Vendor/fetch-obsidian-addons.sh,
   12.9 MB of JavaScript and CSS, nothing to sign, ~8 MB compressed), and the DMG is about
   **410 MB** (ULMO; 410,488,446 bytes at the #312 rehearsal) rather than 59 MB — the notarization upload takes
   correspondingly longer ("The update feed (macOS)" → "Deltas" for why
   updates stay small).
   **After installing the DMG over the previous version, check the tools copy
   read nothing (#663):** open a working folder the previous version had
   already opened, and the first launch's `working folder tools copied` line
   carries no "(K read in full)" bracket. Two exceptions, both expected: the
   FIRST version with #663 (1.9.0) has no index yet, so it reads each copy
   once ("12912 compared (12912 read in full)") and never again; and a folder
   kept up to date only by deltas until now may read the copies its index
   does not know. If any other launch reads, check that
   `Contents/Resources/toolchain.hashes` exists and that one file's ticks in
   it match the bundled file's (`documentation/09-mac-app.md` → "Comparing
   without reading (#663)").
4a. **Take the marketing screenshots, BEFORE anything is published**: the
   `marketing-screenshots` skill (`python3 website/shots/capture.py --scenes`,
   both colour schemes) against the build being released; commit the images;
   `python3 website/build.py --check` clean with no awaiting-capture note
   other than one "waiting on #<n>" (a shot shipped without its picture by
   decision, `waiting_on` in shots.json — read that issue first).
   `build.py --deploy` refuses without them, and it runs AFTER the release is
   public — checklist step 4a says what that would leave behind.
   **Help must be finished too (#840):** `--deploy` also builds Help's release
   form into `site/help/` and refuses while Help has a stub, a placeholder
   picture or a name with no Windows words — on a cut for ONE platform as
   well, since the site carries both computers' Help. Run `python3
   help/build_help.py --release-web <a scratch folder>` here; it must succeed
   before the tag. `build.py --check` prints a "Help is not finished: N
   things stop a deploy" note while it would not.
   **Before step 5, when the release changes what a teacher sees:** build the UI/UX
   review page and take Russell through it (the `ui-review` skill,
   `.claude/skills/ui-review/SKILL.md`). Standing practice since v2.0.0: it found two
   layout faults every test had passed, and it replaces most of the smoke test.

5. **Tell Claude "cut the release."** It drafts teacher-friendly notes, adds the
   SHA-256 table, creates the GitHub Draft Release, uploads the assets, publishes
   the release, **builds and signs the mac's update feed from the exact DMG it
   uploaded** (only after the release is public — "The update feed (macOS)"
   below), updates the site's version line, redraws the brand images, and pushes to `main`.

## The checklist, with the reasons

1. **Version.** `<Version>` in `windows-app/Plantoir/Plantoir.csproj` and
   `MARKETING_VERSION` in `mac-app/project.yml`, CHECKED against the tag for
   every platform this cut ships: they were raised when work on the release
   started ("When the number is raised", #861). `project.yml` is the source on
   the mac side, so re-run `xcodegen generate` after changing it. After the
   cut's merge of `main` back into `dev`, raise the number of each platform
   that SHIPPED in this cut to its next release's number; a platform that
   shipped nothing keeps its number until its own cut ("After a cut", in
   that section, walks the cases through).
1b. **No writer waits for a later piece of Undo (#899, M0).** On the Mac:
   `TEST_RUNNER_PLANTOIR_RELEASE_CHECK=1 xcodebuild ... test -only-testing:QuartzTeachersTests/UndoWriterScanTests/testNoWriterWaitsBeforeARelease`
   must pass, not skip: a teacher's change that is not yet a step would let a
   later Undo pass over it. The suite skips it while v2.0.0 is being built.
1c. **No statistical plot can fail without words (#1093).** On either
   computer, from the repository:
   `PLANTOIR_RELEASE_CHECK=1 python3 -B scripts/test_plots_contract.py`
   must pass with nothing skipped (PowerShell: set
   `$env:PLANTOIR_RELEASE_CHECK = "1"` first). While
   `contracts/shared-rules.json` → `plotFences.errors`, or the word for a plot
   in `figuresCouldNotBeDrawn`, has no words, or a rule of `plotFences` still
   has an `owed` mark (ruled and not built), a plot that is not drawn puts
   nothing on the Problems tab, and the teacher is never told. The suite skips
   it while v2.0.0 is being built.
1a. **Cloudflare Pages vs Workers — every minor release (x.y.0), skip for
   patches.** Plantoir publishes to Cloudflare **Pages** (the default
   destination for new courses since #668). Cloudflare steers new projects
   towards **Workers with Static Assets**, but as of 2026-10-23 its
   [migration guide](https://developers.cloudflare.com/workers/static-assets/migrate-from-pages/)
   does not deprecate Pages, static-asset requests are free on both, and
   Workers has one blocker for teachers: **it does not support custom
   domains whose nameservers are outside Cloudflare.** On Pages a teacher
   keeps their domain at Hover or their school's DNS and adds a CNAME; on
   Workers they would have to move the whole domain to Cloudflare, which most
   school domains cannot do. None of the extra Workers features matter for a
   static class site. So we stay on Pages until one of these changes. Check:

   - Cloudflare's changelog and blog: any Pages deprecation, end-of-life
     date, or new free-plan limits.
   - Whether Workers now supports custom domains with **external**
     nameservers (CNAME setup). If yes, the main blocker is gone.
   - Free-plan terms for static assets on Pages and Workers: still free and
     unlimited?
   - `wrangler pages deploy` still works with the `wrangler` version pinned
     in the image.

   Record the outcome in one line in the release notes' internal checklist
   (or the cut-release session), even when nothing changed. **If a migration
   becomes necessary, open an issue for it** — its rough shape: replace the
   Pages path in `deploy.py` with `wrangler deploy` and a generated
   `wrangler.jsonc` (`assets.directory`, `not_found_handling: "404-page"`,
   `workers_dev: true`); keep `_headers`/`_redirects` (Workers supports
   them), the 25 MB per-file check and the per-section markers; update the
   token permissions in `contracts/app-rules.json`; keep the
   `cloudflare_pages` config spelling working for existing courses on both
   platforms; and plan for `*.pages.dev` addresses becoming `*.workers.dev`,
   which breaks students' bookmarks unless the course has a custom domain
   (a teacher-facing message, and probably a period of publishing to both).
2. **Full test pass**: `dotnet test Plantoir.Tests` and the mac unit suite, plus
   a hand smoke of create → preview → publish on a real course. `./verify.sh`
   runs with `PLANTOIR_APP=<the Plantoir.app built from the release tree>`,
   or its crawl of a deployed folder through the app (#850) is skipped, and
   a skipped line there is not a pass. Never with `PLANTOIR_APP` set while
   Russell is at the keyboard: the crawl starts the app binary headless,
   measured on 2026-11-13 not to become an application or take the front,
   but what took his key window that day is still unknown. **And a
   Release build of the mac app with Xcode 27.2, before anything is merged
   for the cut** — `cd mac-app; xcodebuild -project Plantoir.xcodeproj -scheme Plantoir -configuration Release -derivedDataPath ~/Library/Developer/Xcode/DerivedData/Plantoir-euwbmkpykeyuztbpzedmiptcsqsg build`
   must end `** BUILD SUCCEEDED **` (about 90 s): the suite builds Debug, so
   without this `publish.sh -Sign` is the first Release build of the cut, and
   v1.9.1's failed there (#744; `documentation/09-mac-app.md` → "Which Xcode
   builds Plantoir (#745)").

   > **Check the TOTALS line before calling it green**, or use
   > `.\run-tests.ps1`, which reads it for you. `dotnet test` exits 1 for a
   > failing test, for a dead test host and for a project that did not compile,
   > and a release is exactly the moment that distinction gets waved through.

   > **A green Windows suite can carry NAMED GAPS, so read the ledger too.**
   > Since 2026-09-18, `windows-app/Plantoir.Tests/NamedGapLedger.cs` lets a
   > contract key the Windows app has not built yet be held open by name
   > instead of sitting red — each entry carrying the key, its GitHub issue and
   > its MILESTONE. **Every entry's milestone must be LATER than the release you
   > are cutting, and its issue must still be open.** The first half is a test
   > since 2026-10-15, and since #862 (2026-11-13) it has two baselines:
   > `NamedGapLedgerTests.EveryEntryIsOwedByAMilestoneLaterThanTheLastWindowsRelease`
   > fails in every run for an entry not later than the last release Windows
   > SHIPPED (`website/site.json`'s Windows pin, else its version line, and
   > `updates/windows.xml`'s newest item), and `publish.ps1 -Sign` runs the
   > same fact against `<Version>`, the release being cut, and refuses to build
   > while any entry is not later than it (short version, step 2). The
   > second half is still yours: open the file and check each entry's issue is
   > open. An entry whose milestone IS this release means the work is owed
   > NOW — build it, or move the issue (and the entry) to a later milestone as
   > a deliberate decision. Never cut over one. **The ledger is empty again
   > since #736 and #739 (2026-11-11)**, which wrote the two activity-trail
   > events #734 had held open for v1.9.3 ("asked an assistant to fix problems"
   > and "deploy refused for the Cloudflare Account ID") and deleted their
   > entries; before them it was empty since #720. The boundary and
   > the reasoning are in `contracts/README.md` → "Named gaps".

   > The hand smoke is **not optional, and not a formality**. The bundle carries
   > the whole toolchain recipe (Dockerfile, `scripts/`, `patches/`, `contracts/`,
   > launchers)
   > inside the app, and the xUnit suite deliberately never touches Docker — so
   > a green test run says nothing about the thing teachers actually run.
   > `verify.sh`, the real toolchain gate, is bash and expects `docker` on
   > `PATH`, which does not hold on Windows, where there is no Docker at all
   > since 2026-08-19. **On Windows the hand smoke is the only check of the
   > bundled runtime there is.**
   > (It is no longer the only toolchain verification: since 2026-09-07
   > `PythonToolchainTests` runs EVERY shared `scripts/test_*.py` file inside
   > `dotnet test` — the same files `verify.sh` runs on the mac, which nothing
   > ran here before. They need no Docker, so they cover the shared Python and
   > say nothing about the image. It DISCOVERS them rather than listing them,
   > so no number is kept in step by hand; this said "all fifteen" when there
   > were fifteen, on 2026-09-07, and there are eighteen as of 2026-09-09.
   > Since #764 they run on the bundled runtime's own Python whenever a
   > runtime is fetched, so on the build PC they test the interpreter that
   > ships.)

   **Revisit the npm audit** (#667). Read verify.sh's line about the image's
   npm packages. A SKIP there means nothing was checked, so run verify.sh
   again with the network. Then run `python3 scripts/npm_audit.py findings`
   over that run's audits (verify.sh leaves them in `/tmp/verify_npm_audit/`).
   Decide every new or raised advisory: upgrade it in its own piece, or
   accept it with its exposure and reason in `contracts/toolchain.json` →
   `npmAudit`. If anything changed, commit a new
   `research/npm-audit/<date>.md`. Update `npmAudit.reviewed` either way. The
   gate only fails on a NEW high or critical advisory, so a green line does
   not mean the moderates were read; this step is where they are.
   `documentation/02-docker-image.md` → "Known vulnerabilities in the image's
   npm packages" says what each outcome means.

   **Run the cut's `verify.sh` with both browser engines required** (#597):
   `PLANTOIR_REQUIRE_ENGINES=chromium,webkit script -q /dev/null ./verify.sh`.
   Its rendered check (6h-r) presses every kind of diagram, sketch, graph,
   formula, quiz, task box and runnable program in Chrome for Testing and in
   Safari's engine, then proves each row red on a sabotaged copy. Without the
   variable a missing engine is only a SKIP; with it, a FAILURE, so a cut
   never passes having checked one engine. The director's merge gate runs it
   the same way (the `direct-release` skill's gate line). No row of it
   needs Google's fonts any more: since #566 every font comes from the site
   itself. The summary's last lines count every SKIP; a SKIP is never a pass. The variable covers the engines only, not the network, so run the cut's `verify.sh` with the network and read the summary's SKIP lines. Fetch
   Safari's engine once per Mac with `./browser-checks/fetch-browsers.sh`
   (Node 22, npm and the network once; 296 MB, outside the repository).
   Fetch PhET's simulation for the rendered check once per Mac too, with
   `python3 browser-checks/lib/plant_phet.py fetch` (#674): with the variable
   set, a Mac with no copy and no network FAILS the run, which is the one
   network row the variable does cover. The two sounds the Music page plays
   are the same: `python3 browser-checks/lib/plant_sounds.py fetch` (#679).
   `documentation/06-quartz-customizations.md` → R.

   **On Windows, the same audit over the runtime** (#685): run
   `.\windows-app\audit-runtime.ps1` from the repository root, against the
   runtime the installer will carry (`-Runtime <folder>` for another one).
   It audits the same ten trees with the runtime's own npm and compares
   them through the same `scripts/npm_audit.py` and the same accepted list:
   exit 0 clean, 1 a blocking advisory or a tree not audited, 2 SKIPPED
   (offline — run it again with the network). It is opt-in and in no
   `dotnet test`, for the reason the image keeps it out of its build: the
   advisory database changes daily. It prints where it kept each tree's
   audit, for `npm_audit.py findings`. Only the wrangler tree can carry an
   advisory the image does not (its lockfile is the one npm wrote beside
   the installed copy); one that appears there only is decided like any
   other, added to the shared list under `wrangler` with its reason, and
   told to the mac in a `mac` issue, because the list moved under it.

   **Every release runs the publishing verifier on the mac, because it is
   where the really deployed sites are opened in Chrome and in Safari's
   engine** (#597; the owner, 2026-10-19: "checking … in Chrome and Safari"
   with each cut, against every host). Before #597 the rule was narrower,
   and it still holds on its own: **if the release changes anything under
   `scripts/`, the Dockerfile or a launcher, run the publishing verifier
   rather than smoking it by hand** —
   `verify-deploy.ps1` on Windows, `./verify-deploy.sh` on the mac. It is the
   automation this step used to ask for in prose: it publishes to all four
   destinations (Netlify, Cloudflare Pages, GitHub Pages, a folder — different
   code paths each) and the pairings of the first two and a folder, then FETCHES EACH SITE BACK and reads it, which is
   the only way to catch the two failures that have actually shipped here — a
   preview build reaching a published site, and a publish that reported success
   having copied the wrong thing or nothing.

   > **Require a run with nothing skipped.** A destination with no credentials
   > on the machine is skipped. Until #597 the run then still exited 0; now
   > the rendered check fails that host as not reached, so a run without
   > Netlify's, Cloudflare's or GitHub's credentials exits 1. Read the summary line:
   > `passed, failed, skipped`.
   > A cut is the moment "Cloudflare was skipped on that laptop" stops being
   > acceptable, so get the credentials on the machine and run it again.
   >
   > **GitHub Pages is only ever run on a test account** (#669): set
   > `VERIFY_DEPLOY_GITHUB_ACCOUNT` to that account's name, with a token of
   > that account saved through Plantoir. Without the name, or with another
   > account's token, nothing is sent there and the run exits 1.
   >
   > It needs four credentials, the network and twenty to forty minutes, and it
   > **creates real, globally unique sites that nothing deletes** — so no suite
   > runs it and none should. Delete the sites it made when you are done.
   >
   > **On the mac, run it once with `--first-publish` too** (#712): it moves
   > the section's saved surname and site records aside (crash-safe, put
   > back on every exit; Ctrl-C stops the run there), answers the surname question with `Testing` and six
   > random letters, and so publishes to a NEW Netlify site, a NEW
   > Cloudflare project and a NEW GitHub repository
   > named `plantoir-pages-test-…` (the only names it may delete there), the only way to see a first-ever upload. Unlike the
   > plain run, it **deletes the sites it made** at the end, through the
   > hosts' APIs (only names carrying that run's surname), and the Result
   > block says which were deleted and which, if any, need deleting by hand.
   > A cut needs both: `./verify-deploy.sh --first-publish`, then a plain
   > `./verify-deploy.sh` against the sites the section already has.
   >
   > **Both runs include the unit plans leg** (#709, "Sharing unit plans"):
   > the course's plans shared for school year 2099 open, protected, again
   > with no flag, with a new password and open again, each fetched back
   > (the left-out answer key must answer 404), then Stop Sharing. It makes
   > one Cloudflare project and deletes it. It is skipped when the test
   > folder already keeps a username and password for that course's plans,
   > which it never reads. **A run that skipped it is not a pass**: the last
   > line of the Result block must read `SHARING LEG: RAN`, and a run that
   > ends `SHARING LEG: DID NOT RUN (why)` exits 1, on both platforms.
   >
   > **On Windows, run it from the checkout being released, and once with
   > `-FirstPublish`** (#630, #623). It mirrors that checkout's launchers and
   > recipe into the working folder's `.toolchain\` before anything runs,
   > deleting files the checkout no longer has, and rebuilds the section from
   > scratch when anything changed. It requires `PLANTOIR_RUNTIME`, which
   > defaults to `windows-app\Vendor\runtime`, and refuses a runtime with no
   > `vendor\pyodide`. Until 1.8.7 it ran whatever the folder last received,
   > and against the installed app's runtime. At the 1.8.5 cut that read as
   > 59 passed and 89 failed, for a product that was fine. `-FirstPublish`
   > publishes as a new teacher would: a new surname, new sites and both
   > questions answered. The ordinary run reuses the section's sites and asks
   > nothing, so a cut needs both: the first-publish run, then a plain run
   > against the sites the section already has. The Result block lists the
   > sites the first-publish run made, so they can be deleted. Cloudflare
   > reuses a project of the same name, which is why the surname is random
   > on each run.
   >
   > **Both runs include the rendered check on every host** (#597, "Rendered
   > in Chrome and in Safari's engine, on every host"): the fixture pages from
   > `browser-checks/fixtures/rendered/` are planted into the course (removed
   > on any exit) and `browser-checks/rendered_features.mjs` opens each
   > host's site in Chrome for Testing and in Safari's engine, both REQUIRED.
   > Fetch the engines once per Mac with `./browser-checks/fetch-browsers.sh`
   > (Node 22). The Result block's "Rendered in Chrome and in Safari's engine,
   > per host" lines must read **checked** for ALL THREE hosts, Netlify,
   > Cloudflare Pages and GitHub Pages; anything else on one is a failed run: "FAILED" means the rendered check did not pass or the host's leg
   > failed before it (said even when the browsers then passed), and "NOT
   > REACHED" means the host gave no address (no credentials, or a publish
   > that printed none). Both are failures of the run. A row the check had to
   > run twice is named there as answered on retry (#762); read those. The
   > **expected failures** below them are what a deployed site still asks of
   > other hosts, counted, never a pass. Since #566 there are none: the list in
   > `browser-checks/rendered_rows.json` → `thirdPartyHostsToday` is empty, and
   > any other host a page asks is a failure. If a host is ever listed there
   > again, one that no page asks any more is a failure that says to shorten
   > the list. Each listed
   > host is pinned to its pages and paths there, and the count is compared
   > with a pinned number, so a new page or a new path asking one is a
   > failure too. After the rendered check, each host is deployed once more
   > to settle and then a SECOND time with nothing changed, which must build
   > nothing and upload nothing ("A second deploy with nothing changed, per
   > host", #892; a deploy that exits other than 0 fails it), and each leg's
   > live front page must name its own host in `og:image` (#799), or the
   > custom domain `course_config.json` records for that destination when
   > there is one. A Cloudflare course that also has a Netlify record must
   > build for its own address (#892's shape, fixed by #799); where it does
   > not, Cloudflare is red on both and the line says so by name: that red
   > is real. The cold
   > visits in Safari's engine (#625: typed cold, from the front page, Python
   > to Swift) are in the measured lines on every run. Paste the per-host
   > lines and the expected-failure count into the release's record.
   > `documentation/07-deployment.md` → "Rendered in two browsers, on the
   > deployed sites (#597)".
   >
   > **Run the self-test first: `verify-deploy.ps1 -SelfTest` on Windows,
   > `./verify-deploy.sh --self-test` on the mac** (#680, #665). Offline, no
   > credentials, about 2 minutes on the mac and about 30 s on Windows: it proves
   > the wait for Cloudflare's production address against a stub, so a real
   > run's Cloudflare lines can be trusted, and (since #740 on the mac, #743
   > on Windows) that a first-publish run retries a brand-new site's files
   > for up to 60 s before failing one. Since #869 on the mac (#877 on
   > Windows), the same goes for its pages: the page of runnable code, the page and front-page
   > headers, and the page links. The run's Result block counts the
   > retries. Since #762 a plain run asks a just-uploaded file or page
   > again too (once after 10 s, then until 60 s), counted as answered on
   > retry; a file that stays wrong is still the failure. Since #597 it also
   > judges the rendered check per host against a stub checker: a leg that
   > failed before the browsers, a host not reached, a skipped engine, a row
   > answered on retry, an expected failure that stopped, an old Node, a
   > checker that could not run, a re-run that fails again, expected
   > failures off their pinned count, and the second deploy's and the
   > sharing card's judgements (#892, #799, a custom domain included), a
   > refused frame inside an embed set aside, a host serving an earlier
   > deployment, and the launchers' trail kept in the run's own folder
   > (#829's sweep). It reads 93 passed, 0 failed on
   > the mac (about 2 minutes; counted on `issue/800-deploy-freshness` with
   > stack 12 and `dev` d75c36543 merged, 2026-11-14), and 25 passed, 0 failed on Windows (since #877, which brought #869's cases) until
   > Windows has #762's, #597's and #892's.
3. **Build the signed Windows bundle**, after re-running the runtime fetch
   (it is quick when nothing changed, and the build refuses a runtime made
   before its `vendor` folder — #503; when a BASE pin changed — Node, Python,
   Quartz, wrangler, emoji, as #675's Node 22 did — the fetch refuses: delete
   `Vendor\runtime` first and let it fetch everything, about 600 MB, 218 s
   on the build PC):

       powershell -File Vendor\fetch-runtime.ps1
       powershell -File Vendor\fetch-obsidian-addons.ps1
       powershell -File Vendor\fetch-llama.ps1
       powershell -File publish.ps1 -Sign

   One-time tooling on a new machine (the Azure account/identity setup itself
   lives in the private Artifact Signing runbook):

       winget install --exact --id Microsoft.AzureCLI   # then open a NEW terminal
       dotnet tool install --global sign --prerelease
       winget install --exact --id JRSoftware.InnoSetup   # Inno Setup 6.6 or later (#781); an older one is refused

   Per session: a plain `az login` as azure@russellgordon.ca — that user holds
   the "Artifact Signing Certificate Profile Signer" role on the
   `plantoir-signing` account directly (granted 2026-08-19), so no
   service-principal secret is involved. (The `plantoir-signing` app
   registration still exists and also holds the role, but the release flow no
   longer needs its secret.) The script preflights the tools and login, signs
   the binaries, compiles `installer.iss`, and signs `dist\PlantoirSetup.exe`
   with an RFC 3161 timestamp.

   Output: **`dist/PlantoirSetup.exe`** (and portable `dist/Plantoir-win-x64.zip`) + SHA-256.

   **Run `windows-app\Vendor\fetch-llama.ps1` first** (once per clone; it
   refuses a zip whose size or SHA-256 is not the pinned b10435 one).
   `publish.ps1` REFUSES to build without the assistant's engine — it checks
   `Vendor\llama` before the build and the published `llama\` before the
   installer is compiled — because the signed 1.9.0 shipped with no `llama\`
   at all (#700). `-WithoutAssistantEngine` is for a developer's bundle and is
   refused together with `-Sign`.

   `publish.ps1` restores `Plantoir.Mcp` for `win-x64` before it publishes
   (#700): without that, the first publish in a fresh clone or worktree
   stopped after about 108 s with `NETSDK1004 … Plantoir.Mcp\obj\project.assets.json
   not found`, because the app's project publishes the server through an
   `<MSBuild>` task that does not restore.

   **3a. Prove the installer's running-work check, and measure one real
   upgrade (#700), every Windows cut.**

   - **The harness**, from the repository root, `/VERYSILENT` throughout, no
     sound, about five minutes:

         powershell -NoProfile -ExecutionPolicy Bypass -File windows-app\installer-tests\run-harness.ps1
         powershell -NoProfile -ExecutionPolicy Bypass -File windows-app\installer-tests\run-harness.ps1 -MustFail

     Both must end `… passed, 0 failed` (exit 0) and print "PASS the real
     Plantoir untouched". It compiles `installer-running-work.iss` — the file
     `installer.iss` includes — into a harness installer with its OWN AppId
     and folder, so it never installs, upgrades or uninstalls the real
     Plantoir. No suite runs it (`windows-app/installer-tests/README.md` says
     why); a change to `installer.iss` or the include is not done until it
     has passed.
   - **A measured upgrade over the PREVIOUS Windows release**, with the
     candidate installer and the app's own at-quit arguments
     (`AppUpdates.InstallerArguments(relaunch: false, ReturnTo)`), on a
     quiet machine and again with a preview serving and with a build
     running: exit 0, the emptied runtime folders exactly the candidate's
     (no file of the old version), and the runtime checks the release's
     issues name. `documentation/12-windows-app.md` → "The installer waits
     for work that is still running (#700)" lists the cases and their pass
     lines; the 1.9.3 one is the first, and how it was done (backup, a
     throwaway working folder, restoring the signed release afterwards) is
     in #700's closing comment. The update path is the PREVIOUS version's
     app code running THIS version's installer, so it is the one thing no
     test of the new app can stand in for.

4. **Build the signed macOS bundle**, with **Xcode 27.2** — the release
   Xcode since #745, and the only one installed:

       ./publish.sh -Sign

   `publish.sh` prints `Xcode: …` in its step 3, with the folder it came
   from; check it says 27.2 before notarization starts. If a second Xcode is
   ever installed, name the release one:
   `DEVELOPER_DIR=/Applications/Xcode.app/Contents/Developer ./publish.sh -Sign`.

   **Look at a candidate on macOS 27 before the cut.** A new SDK changes
   behaviour on the newest macOS through linked-on-or-after checks, which
   nobody can see from a macOS 26 Mac. Russell ruled on 2026-11-18 (#745)
   that Plantoir built with 27.2 is fully tested on macOS 27 before v2.0.0
   ships: on the macOS 27 boot volume, since a guest may draw translucent
   surfaces differently (a first pass in the macOS 27.2 guest is fine). Look
   at the sidebar, toolbar, sheets, web view, printing, the assistant window,
   and Check for Updates… from the last release, which 26.6 built
   (`documentation/09-mac-app.md` → "Which Xcode builds Plantoir (#745)").

   One-time tooling on the Mac:
   - Developer ID Application certificate installed in Keychain Access
   - Credentials stored in notarytool: `xcrun notarytool store-credentials "notarytool-profile" --apple-id <email> --team-id <team-id> --password <app-specific-password>`

   The script builds Release, checks the BUILT bundle's update keys
   (`release/check-update-keys.sh`: the feed, the public key, ask-first),
   refuses a bundle that carries compiled Python in its toolchain
   (`release/check-no-bytecode.sh`, #747: a `__pycache__` or `.pyc` would
   rename the website builder's image on every Mac), signs
   the updater's own code item by item (`release/sign-updater.sh`: Autoupdate,
   Updater.app, the framework last — never `--deep`, never the app's
   entitlements), then dylibs and executables bottom-up with Hardened Runtime,
   then the app; refuses unless every updater item and the app are on the
   app's own team with the runtime (`release/check-signatures.sh` —
   `codesign --verify --deep --strict` cannot see a helper left ad-hoc); then
   notarizes the app and staples its ticket to it (#970), creates a
   drag-and-drop DMG from the stapled app, signs the DMG, notarizes and
   staples it too (`release/notarize-and-staple.sh`, both times), opens the
   finished DMG and refuses it unless the app inside carries a valid ticket of
   its own (`release/check-stapled-image.sh`), and verifies Gatekeeper
   acceptance. Two notarizations, so two uploads and two waits. A step that
   fails stops the script and says which; run it again from the start. Only a
   run that finished leaves `dist/Plantoir-macOS.dmg`: the last run's image is
   renamed `…-PREVIOUS.dmg` at the start, and one that failed `…-REFUSED.dmg`.

   **Once per release, prove it with no network (#970):** in a clean macOS
   guest, download the DMG, turn the guest's network off, mount the image with
   `hdiutil attach` (the way the one refused open was mounted), copy Plantoir
   out and open it. `spctl -a -vv` on the copy must say
   `source=Notarized Developer ID`.

   **Before the first `-Sign` of a cut, run the two release test files** —
   `python3 mac-app/release/test_release_signing.py` and
   `python3 website/test_update_feed.py`. Both are macOS-only, sign only
   ad-hoc or with a throwaway key, and are in no suite. The positive half of
   the team check (a Developer ID bundle passing) is not provable ad-hoc; the
   dress rehearsal below measured it once.

   **Do not rebuild, re-sign or re-staple the DMG after this step** — the
   update feed is signed against its exact bytes (publish.sh says so too).

   Output: **`mac-app/dist/Plantoir-macOS.dmg`** + SHA-256.

4a. **Marketing screenshots — before the tag, not after.** `python3
   website/build.py --deploy` (step 6) refuses while any `website/shots.json`
   entry marked `awaiting_capture` lacks `site/img/<id>-light.png` or
   `-dark.png` (`release_readiness_refusal`). Step 6 runs after the release
   is public and the mac's update feed is built, so a refusal there leaves a
   published release, a feed that is not live, and a site still offering the
   old version. Before step 5: run the `marketing-screenshots` skill
   (`python3 website/shots/capture.py --scenes`, which takes every scene in
   BOTH colour schemes) against the build being released; commit the
   promoted images and bring them to `main` with everything else (CLAUDE.md
   rule 6); run `python3 website/build.py --check` and read its output for
   any awaiting-capture note — there must be none, except one ending
   "waiting on #<n>", which marks a shot `waiting_on` an issue and is let
   through by `--deploy` (read the issue: v1.4.0 shipped with #367 open for
   schedule and how-i-teach); run `python3 help/build_help.py --release-web
   <a scratch folder>`, which must succeed before the tag, because step 6's
   `--deploy` builds that same release form of Help into `site/help/` and
   refuses while it has a stub, a placeholder picture or a name with no
   Windows words (#840; a cut for one platform too, since the site carries
   both computers' Help; `build.py --check` shows a "Help is not finished"
   note with the count while it would refuse); and dry-run the refusal
   with the new version, from `website/`: `python3 -c 'import json,build;
   s=json.load(open("site.json")); s["version"]="<version>";
   print(build.release_readiness_refusal(s, json.load(open("shots.json"))))'`
   must print `None`. On 2026-09-27 it named eight shots (schedule,
   reference, start-of-year, two-maps, curriculum-settings, both-curricula,
   how-i-teach, club). `website/README.md` → "Until the release it
   photographs exists" has the rule from the site's side.

5. **Tag and release** — ask Claude to "cut the release". Since the branch
   model arrived (CLAUDE.md rule 6), a release starts by merging `dev` into
   `main`: the tag points at `main`, and the website commit the flow makes
   lands there too, so finish by merging `main` back into `dev`. The
   `cut-release` skill (`.claude/skills/cut-release/`) drafts teacher-friendly notes, computes
   SHA-256 hashes, creates a GitHub Draft Release, uploads the assets, publishes
   the release, updates `website/site.json`, redraws the brand card, rebuilds `site/`,
   and pushes to `main`.

   **The Windows binaries' signatures can be verified from the Mac** — no need
   to take "it's signed" on faith when the files arrive by hand. `brew install
   osslsigncode`, fetch Microsoft's root (`curl -sL "https://www.microsoft.com/
   pkiops/certs/Microsoft%20Identity%20Verification%20Root%20Certificate%20
   Authority%202020.crt"`, convert with `openssl x509 -inform DER`), then
   `osslsigncode verify -CAfile ms-root.pem -TSA-CAfile ms-root.pem
   PlantoirSetup.exe` and expect `Signature verification: ok`. Without the
   `-CAfile` flags it reports "failed" for a perfectly good signature, because
   the Mac has no Windows root store — the failure reason to read for is a
   missing issuer, not a bad digest. Azure Trusted Signing certs live ~3 days,
   so verify the timestamp line too (proven first on v1.0.0, 2026-08-19).

   Relatedly, `brand_images.py` output is deterministic in PIXELS but not in
   BYTES: a Pillow/zlib version shift re-encodes identical images into
   different files. If the release run shows the brand PNGs modified, compare
   pixels (`PIL.ImageChops.difference(...).getbbox()` is `None` when
   identical) before treating it as a real change — pixel-identical churn
   should be checked out, not committed (hit on v1.0.0).

   **Asset names are LOAD-BEARING and must never change**:
   `PlantoirSetup.exe` and `Plantoir-macOS.dmg`. plantoir.app's download cards point at
   `releases/latest/download/<asset-name>` — GitHub's evergreen URL that serves
   the newest release's asset, so teachers click Windows or macOS and get the
   file, no GitHub in sight.

6. **Deploy plantoir.app deliberately**: `python3 website/build.py --deploy`
   builds `site/` and deploys it to Netlify (delta upload; the token comes
   from `NETLIFY_AUTH_TOKEN`, or else the stored credential
   `containerized-quartz-netlify` — the Keychain item on a Mac, the generic
   Windows credential of the same name on Windows (#452) — and the site id
   from `website/site.json`). `site/_headers` needs no hand-cleaning before
   it: the deploy replaces its own block (#462). The Netlify site is NOT connected to GitHub —
   pushing this repository deploys nothing, which is why this step exists.
   It first reads every picture the pages show a Mac visitor and refuses if
   any lacks its window's own corners (#375; `website/SCREENSHOTS.md` → "The
   one rule") — retake that picture, never mask it.

   **It also carries plantoir.app's mirror, and refuses without it (#578).**
   `site/mirror/` holds the files the website builder falls back to when
   their own host does not answer — today GeoGebra's bundle,
   `mirror/geogebra/geogebra-math-apps-bundle-5-4-933-1.zip`, 33,461,640
   bytes, the last address in `contracts/toolchain.json` → `pins` →
   `geogebra` → `urls`. It is git-ignored and never committed: `build.py`
   fills it from `$PLANTOIR_MIRROR_CACHE` (else
   `~/Library/Caches/Plantoir-dev/mirror`), downloading each file from its
   `source` the first time and checking its SHA-256, and `--deploy` refuses
   ("Not deploying: plantoir.app's mirror …") while a file `website/site.json`
   → `mirror` lists is missing or is not its SHA-256 — so deploy from a
   machine that has the network, or the cache. **After the first deploy that
   carries it, run `python3 website/build.py --verify-deploy` and read the
   mirror line: it fetches each file back and must say "SHA-256 matching".**
   That is the only proof Netlify serves a file this size (the next largest
   on the site is about 1.1 MB); until it has said so, the image build's
   last address may 404, leaving only download.geogebra.org and the GitHub
   copy below. **plantoir.app is asked LAST for every hosted copy** (#1273,
   ruling 382): the maker's own server, then the GitHub release, then
   plantoir.app, whose bandwidth is limited. When a pin moves, ADD the new file to
   `site.json` → `mirror` (`website/test_mirror.py` fails until you do) and
   keep the old one while any supported release still names it: a released
   app's Dockerfile names its own mirror address.

   **The circuit simulator's source is held in the same two places (#487)**:
   `mirror/circuitjs/…` in `site.json`, and a release tagged
   `mirror-circuitjs-<commit>`, made the same way. Both hold **Plantoir's own
   copy, never the author's file** (ruling 315.1): his has an icon font with
   four Flaticon icons in it. Make the copy from his file, put it in the mirror
   cache, and make the release from it, with the text that says so as its notes;
   the website puts the same text beside its copy:

   ```
   python3 scripts/circuit_engine.py spare-copy <his file> \
     circuitjs1-<commit>-no-icon-font.tar.gz support/circuits   # refuses unless it is the pin's copy
   gh release create mirror-circuitjs-<commit> circuitjs1-<commit>-no-icon-font.tar.gz \
     -R russellgordon/plantoir --prerelease --latest=false \
     --target "$(git rev-list -n 1 v1.0.0)" \
     --title "CircuitJS1's source, without its icon font (a file for the website builder, not a version of Plantoir)" \
     --notes-file support/circuits/spare-copy.txt
   ```

   The website's copy is downloaded from that release the first time, so make
   the release first.

   **The second source is a file on GitHub (#1231), and a moved pin needs its
   own.** The same zip is attached to a release of this repository whose tag is
   `mirror-geogebra-<version>`, the second address in `urls`. It is NOT a version
   of Plantoir, and three things keep it from being taken for one: it is a
   **pre-release** (`--prerelease --latest=false`), because the home page's
   download cards follow `releases/latest/download/<installer>` and would 404
   if it were the latest; its tag does not start with `v`; and the tag sits on
   v1.0.0's commit, so `git describe` meets every version's tag first. Both
   apps' update checks read only `plantoir.app/updates/`, never GitHub's list.
   When the pin moves, make the new release BEFORE the pin reaches `dev`, from
   the file in the mirror cache, and leave the old release for as long as a
   supported version names it:

   ```
   gh release create mirror-geogebra-<version> <the zip> -R russellgordon/plantoir \
     --prerelease --latest=false --target "$(git rev-list -n 1 v1.0.0)" \
     --title "GeoGebra <version> (a file for the website builder, not a version of Plantoir)" \
     --notes-file <where it came from, its SHA-256, GeoGebra's licence>
   curl -fsSL <the second address in urls> | shasum -a 256   # must be the pin's sha256
   curl -sI https://github.com/russellgordon/plantoir/releases/latest | grep -i ^location   # still the last version
   ```

   **The typesetting files have a GitHub copy (#1254, ruling 379)**: release
   `mirror-typesetting-05b99d187f81`, made the same way, with
   `support/typesetting/spare-copy.txt` beside it. `site.json` → `mirror` lists
   the same file, so the next website deploy uploads it. Once `--verify-deploy`
   says "SHA-256 matching" for it, put
   `https://plantoir.app/mirror/typesetting/tectonic-files-05b99d187f81.tar.gz`
   LAST, after the GitHub address, in both `FILES_COPY_ADDRESSES` (`scripts/typesetting_files.py`) and
   `contracts/toolchain.json` → `tectonic.filesCopyUrls`; not before, because
   until then the address answers 404. When `files.txt` changes, make a new
   archive (`typesetting_files.py pack`) and a new release, and keep the old one
   for as long as a supported version names it.

   **The sounds a tune plays have the same two copies (#679, ruling 305.9),
   and the GitHub one is made (2026-12-30: pre-release
   `mirror-fluid-r3-gm-cbd6b6f6d1af`, 129 files); plantoir.app's is NOT yet.** A build asks `contracts/toolchain.json`
   → `fluidR3Sounds` → `bases` in order: the sound set's own page on GitHub,
   a release of this repository, then plantoir.app. Until the copies are there
   those two answer 404 and are passed over; a teacher loses nothing the first
   address gives. Before the first release with music (129 files, 319,286,148
   bytes; their licence, CC BY 3.0 US, allows the copies with credit):

   - plantoir.app: check that the site's host has room for them, then add
     `"sounds": true` to `site.json` → `mirror`. `build.py` then fills,
     refuses and verifies them as it does GeoGebra's bundle.
   - GitHub: with the files in the mirror cache, make the release
     `mirror-fluid-r3-gm-cbd6b6f6d1af` with the options above and attach every
     `*-mp3.js`; read one back through its address and compare its SHA-256.

## The update feed (macOS)

Since #204 a released Plantoir on a Mac asks
`https://plantoir.app/updates/macos.xml` once a day for a new version. The
rules a teacher is promised are `contracts/shared-rules.json` → `appUpdates`;
the app's side is `documentation/09-mac-app.md` → "Updating itself". This is
the release side.

- **Where it lives:** `website/updates/macos.xml`, committed, copied into
  `site/updates/` byte for byte by `website/build.py`. One file per platform
  (Windows has `updates/windows.xml` with NetSparkleUpdater, and its own
  `.signature` file — "The update feed (Windows)", below), never a GitHub release asset — `releases/latest/download`
  404s whenever a platform lags.
- **Signed with the `plantoir-macos` key**, the feed AND each download. The key
  lives in this Mac's Keychain (backed up in Russell's Passwords app); Sparkle's
  `generate_appcast` and `sign_update` read it, and nothing prints it. **Since
  2026-09-29 the copies of those two tools in the main checkout
  (`mac-app/Vendor/Sparkle/bin/`) are on the key's access list — "Always
  Allow", granted by Russell so a cut can run unattended overnight.** The
  trade-off he accepted: those two programs can now use the key without
  asking, whoever runs them. So run the feed step from the main checkout. From
  another checkout or worktree the Keychain may still ask, once each time a
  tool signs (up to three times with deltas); answer **Allow** there and do not
  add a second copy to the list. A re-fetched Sparkle (`fetch-sparkle.sh`
  replacing the tools) asks again, in the main checkout too. To withdraw the
  grant, remove the two entries under the key's item in Keychain Access →
  Access Control. The public half is `SUPublicEDKey` in
  `mac-app/project.yml`. A re-serialised feed breaks its signature, and the app
  then refuses it: silently on the daily check.
- **Built only at a cut, from the EXACT DMG uploaded, and only AFTER the
  release is published** — `python3 website/update_feed.py macos --version <v>
  --dmg mac-app/dist/Plantoir-macOS.dmg --notes <approved notes>
  [--required-warning]`. It refuses a DMG of another version, prepends this
  release's notes to the cumulative `website/updates/macos-notes.html`, signs,
  verifies, and checks the new item points at `…/releases/download/v<v>/
  Plantoir-macOS.dmg` with the DMG's length. **Order is load-bearing**: a feed
  deployed before its download exists offers every teacher an update that 404s.
- **Deltas, since #312 — which REVERSED #204's decision.** #204 rejected
  deltas (`--maximum-deltas 0`) "to save part of a ~59 MB download once a
  release"; since #312 the DMG carries the website builder's helper programs
  and starting disk and is ~410 MB, so without deltas every update would be a
  410 MB download, which defeats the reason the payload was allowed into the
  app at all (Russell's decision on #312 relies on it). Measured with Sparkle
  2.9.6's `BinaryDelta`: between the two signed #312 rehearsal builds (one
  Swift string apart, every helper re-signed) the delta was **106,054 bytes**,
  and applied, gave build 2 byte for byte; between v1.3.1 and #204's
  rehearsal build it was ~3.7 MB with or without the 467 MB payload inside both apps (3,658,602 B without, 3,658,626
  B with; 3,733,870 B with the four programs' signatures changed). So
  `update_feed.py` now asks for deltas from the **three newest builds in the
  feed** — not the newest three tags: releases before Sparkle and Windows-only
  tags are not in the feed, and no app older than the feed can ask for a
  delta. What that costs at the cut:
  - **Each earlier DMG is downloaded** from the address its own feed item
    gives — the exact bytes teachers installed, so no copy needs keeping — and
    checked for length and build: up to 3 × ~410 MB, plus
    `~/Library/Caches/Sparkle_generate_appcast`, which can grow to a few GB and
    may be emptied afterwards.
  - **Each `.delta` lands beside the DMG** (`mac-app/dist/Plantoir<new>-<old>.delta`)
    and **must be uploaded to the SAME release** as the DMG, BEFORE the feed is
    deployed. `build.py --deploy`'s live check follows every delta the newest
    item offers and prints ❌ for a missing one — AFTER the deploy
    (`update_feeds.verify_live`), so it reports rather than refuses: upload
    first, and read that line. Sparkle would fall back to the full download
    without a word.
  - `generate_appcast` rewrites the item of every archive it is given —
    measured: the earlier item's download moved to the NEW release and lost
    its notes, even with `--versions` — so `update_feed.py` puts every earlier
    item back exactly as it was, signs the feed again with the same key (silently
    from the main checkout; elsewhere the Keychain asks once more), and refuses the cut if any earlier item is
    missing or still differs. `--maximum-versions 0` keeps every release in
    the feed: generate_appcast's default keeps three and dropped the oldest
    from the fourth cut on (measured by the implementation review).
  - **v1.4.0, the first release with Sparkle, has no deltas**: nothing before
    it is in the feed. Its teachers download the whole DMG once, by hand; the
    saving starts with the release after it.
- **A REQUIRED warning makes the release important.** Pass `--required-warning`
  when "Warnings the release notes MUST carry" has a row for this release: the
  update window then has no Skip and no Remind Me Later, and the notes carry
  every release newer than the teacher's own, so skipping a release never
  loses its warning. A later release keeps the earlier one important for
  teachers still below it, by itself.
  - **Exception: a warning for the OTHER platform only** (the Windows-only
    row for #632, 2026-10-22, is the first) is not by itself a reason to pass
    `--required-warning` here: it would take Skip away from every mac
    teacher for a sentence that does not apply to them.
    Nor is it a reason to mark the WINDOWS item critical (`--critical-versions`):
    a critical offer shows Install and Reopen alone, which would funnel every
    1.8.5 teacher into exactly the daily-offer path that is broken on their
    copy. The sentence in the notes is the mitigation; 1.8.6 is not marked.

  **The one exception so far was v1.4.0, which carried three warnings and was
  cut WITHOUT the flag.** All three were for a teacher installing v1.4.0 BY
  HAND, from the release notes and the download page. No installed Plantoir
  had an updater below v1.4.0, so no update window would ever offer that
  release, and the flag would have been inert (`update_feed.critical_version`
  would mark it critical from every version, for no app that can read the
  feed) while leaving v1.4.0 marked important in `macos-notes.html` for good.
  From v1.4.1 on, the rule applies as written.
- **A Windows-only cut leaves `macos.xml` alone**, and so does any cut that
  attaches no mac DMG. `build.py --deploy` refuses when the feed's newest
  version is not the release `site.json` says the mac shipped in (the version
  line, or the mac card's pin), and when `MARKETING_VERSION` is below the
  feed. Until #861 it compared the feed with `MARKETING_VERSION` itself, which
  since that change names the release being built and runs ahead of the feed.
- **After deploying**, `--deploy` (and `--verify-deploy`) fetch the live feed,
  compare its SHA-256 with `site/`, and follow its newest download to a 200 of
  the right length. **Do not report a mac release complete until that line is ✅.**
- **The oldest macOS (#966).** From 2.0.0 Plantoir opens on **macOS 15.7.7 or
  later** (it was 15.0). `mac-app/project.yml` says it once, all three parts:
  Xcode 27.2 takes them, and the built program's own minimum
  (`LC_BUILD_VERSION`, `minos 15.7.7`) and `LSMinimumSystemVersion` both came
  out as 15.7.7 (measured 2026-12-23), so nothing has to be set in `Info.plist`
  by hand. `generate_appcast` copies that number into the new item's
  `sparkle:minimumSystemVersion`; the items before it keep 15.0, because those
  releases do run there (`test_each_release_asks_for_the_macos_it_opens_on`).
  **What a Mac on 15.0 to 15.7.6 is told is NOT BUILT.** Russell ruled that it
  must be told why there is no update (rulings 98 and 103: a notice in the
  update window of the Plantoir already installed there, 1.9.3 or older). The
  way in is a second feed item for those Macs alone, with
  `sparkle:maximumSystemVersion`, an `informationalUpdate` element, no
  download, a link to `https://plantoir.app/support/#what-you-need`, and the
  approved words as its notes. It was read in Sparkle 2.9.6's source and never
  seen working. `mac-app/notes/batch-1f.md` says what proves it. Until then
  such a Mac's daily check finds nothing newer, and says nothing.
- **A release that publishes a DMG without updating the feed ships an update
  nobody is offered.** Teachers on v1.3.1 or earlier — the last release without an updater — have no updater at all and
  install the first release that carries one by hand.

## The update feed (Windows)

Since v1.4.2 a released Plantoir on Windows asks
`https://plantoir.app/updates/windows.xml` once a day (#337). The app's side,
what was measured and what was not is `documentation/11-release-strategy.md`
→ the Windows updater; this is the release side.

- **Signed with the Windows key**, an Ed25519 pair of its own (one key per
  platform). The private half is in `%USERPROFILE%\.plantoir-release\` on the
  Windows PC and in Russell's Keychain on the mac; `.gitignore` refuses
  `*.priv`. The public half is `AppUpdates.PublicKey`. **Losing the private
  half means no installed copy can ever accept another update.** Never print
  it: `netsparkle-generate-appcast --export` does.
- **Built at the cut, from the EXACT `PlantoirSetup.exe` being uploaded**, on
  the Windows PC, after `publish.ps1 -Sign`, ADDING an item to the committed
  feed (since 1.4.3; #428 item 2):

      dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator   # once
      # this release's notes, PLAIN TEXT (the offer shows them as written):
      #   windows-app/release-notes/<version>.md
      netsparkle-generate-appcast --single-file windows-app/dist/PlantoirSetup.exe `
        --reparse-existing --change-log-path windows-app/release-notes `
        --os windows --product-name Plantoir `
        --description-tag "Plantoir for Windows" `
        --base-url "https://github.com/russellgordon/plantoir/releases/download/v<version>/" `
        --appcast-output-directory website/updates --output-file-name windows `
        --key-path "$env:USERPROFILE\.plantoir-release"

  It rewrites `website/updates/windows.xml` and `windows.xml.signature`. What
  it does, rehearsed on 2026-10-04 (generator 2.9.0, on a SCRATCH copy of the
  1.4.2 feed, never the committed one; the 1.4.2 installer standing in under a
  pretend 1.4.3, Intel i5-8365U, Windows 11 Pro 26200):
  - `--reparse-existing` KEEPS the earlier items and writes the NEWEST FIRST.
    It does rewrite them: the kept 1.4.2 enclosure's `type` came back as
    `application/octet-stream` (was `application/x-msdos-program`), harmless
    — the app reads neither — but the old items' bytes are not untouched.
  - `--change-log-path` puts the text of `<version>.md` into the new item's
    `<description>` AS IS, Markdown included (no conversion), and only into
    that item. The app shows it in a plain text box, so write plain
    sentences. The app gathers the notes of every newer item itself
    (`AppUpdates.NotesFor`, `appUpdates.notes.cumulative`), so each file
    carries only its own release's notes.
  - The VERSION is read from the installer's own version resource
    (`ProductVersion`, which `publish.ps1` sets from `<Version>`).
  - **The item's `pubDate` is the installer FILE's creation time on disk, not
    its build time.** Met at the 1.4.3 cut (2026-10-07): `publish.ps1`
    overwrote a `dist\PlantoirSetup.exe` left from the 1.4.2 cut, Windows
    kept the OLD creation time, and the new item was dated four days
    earlier than the build. **Delete `windows-app\dist\PlantoirSetup.exe`
    before `publish.ps1 -Sign`**, or the feed will say the release is older
    than it is. (Setting the creation time by hand afterwards also works
    and does not change the bytes, so the signature stays valid.)
  - **`--reparse-existing` will NOT replace an item of the same version.**
    If the installer is rebuilt after the feed was generated (it was, at
    the 1.4.3 cut, for a fix the UI suite found), the generator says "already
    in the file, not adding it again" and leaves the OLD length and
    signature in place — a feed that then points at bytes nobody uploaded.
    Restore the feed to the previous release's committed bytes first
    (`git checkout <previous release's commit> -- website/updates/windows.xml
    website/updates/windows.xml.signature`) and generate again; check the
    item's `length` against the installer's size before committing. Restore
    it BEFORE re-running `publish.ps1 -Sign`, too: since #862 its ledger check
    runs `TheSiteAndTheFeedAgreeOnWhatWindowsLastShipped`, which fails while
    the feed carries an item `site.json` does not, so `-Sign` refuses (naming
    that test) until the feed is back.
    `--file-version` is NOT used, and was rejected on measurement: given
    `--file-version 1.4.3` with the 1.4.2 installer, it wrote nothing new and
    said "An app cast item with version 1.4.2 is already in the file". (The
    rehearsal put the stand-in in a `1.4.3\` folder and passed `-f` instead,
    which reads the version from the path; a real cut needs neither.)
  - **The Windows app honours an important ("critical") mark from 1.4.4
    (#453).** `--critical-versions <version>` marks the item
    `sparkle:criticalUpdate="true"`. An app at 1.4.4 or later then offers
    Install and Reopen alone, with no Skip This Version and no Not Now
    (closing the offer is "not now", and it is offered again the next day),
    and offers it even to a teacher who skipped that version. The mark binds
    every teacher still below the marked version, whichever release is newest,
    so mark the release whose warning must not be skipped, not the next one.
    A copy older than 1.4.4 ignores the mark, so for a warning that matters to
    teachers on 1.4.3 or earlier, also put it in the notes, which every later
    offer carries. Whether `--reparse-existing` keeps an earlier item's mark
    when the feed is regenerated has not been checked: read the regenerated
    feed's `criticalUpdate` attributes before committing it. Not rehearsed.
    **The first cut that marks a release also proves the Esc key** on a
    released build (a Debug build proves it through the test feed seam since
    #979, `UpdateOfferUiTests`; a released one has not been seen): on a Windows copy one version below the
    marked one, wait for the important offer (or use Check for Updates…),
    press Esc, and check that the offer closes, the trail says
    `<version>: not now`, and Plantoir stays usable. Write what you saw in the
    release's notes for the next cut.

  Check before committing: `python website/build.py --check` runs
  `website/windows_feed.py`'s checker — the feed's signature against
  `AppUpdates.PublicKey`, every item signed and under its own release, the
  newest first — and the generator's own `--verify <the installer>
  --signature <the new item's sparkle:signature>` and `--verify
  website/updates/windows.xml --signature <the .signature file's contents>`
  must each say "Signature valid" (both did in the rehearsal, and the pure-
  Python check agreed: valid on the CR LF bytes, invalid once converted to
  LF). `build.py --deploy` then refuses if the newest item's version is not
  the release `site.json` says Windows shipped in (the Windows card's pin,
  else the version line, `build.shipped_version`), or if `<Version>` in
  `Plantoir.csproj` is below it (#861; `<Version>` may be ahead).

  **Rejected:** `--overwrite-old-items` (rewrites an existing version's item
  from whatever binary is on disk — the way to re-point 1.4.2 at a 1.4.3
  installer by accident); generating a fresh one-item feed as 1.4.2 did (it
  drops the earlier items, and with them their notes); a hand-written
  `<description>` added after generating (the signature covers the bytes, so
  any edit after the generator means re-signing by hand). The generator
  cannot write notes as HTML or gather them across items itself; neither is
  needed, because the app does the gathering.
- **Between committing the new feed and moving `site.json`'s version line
  (in whichever order a cut makes them), the ordinary Windows suite is
  RED**, and that is correct:
  `NamedGapLedgerTests.TheSiteAndTheFeedAgreeOnWhatWindowsLastShipped` fails
  because one of the two already names the release being cut and the other
  still names the previous one, which is the same state `build.py --deploy`
  refuses (#862). It turns green once both have moved. Do not read a mid-cut
  `dotnet test` failure of that one fact as damage; any other failure is.
- **Do not rebuild or re-sign the installer after the feed is made**, and
  never let the feed's line endings change: `.gitattributes` marks
  `website/updates/*.xml` and `*.xml.signature` `-text` for that reason
  (documentation/11 has what happened without it).
- **When the installer JOINS a release that already exists** (as it did for
  v1.4.2), edit that release's notes in the same step: its first line says
  which platforms it carries, and its Downloads table needs the Windows rows.
- **Order is load-bearing**, as on the mac: upload the installer to the
  release first, then deploy the site. `build.py --deploy` follows the Windows
  feed's download and checks `windows.xml.signature` is live as built
  (`netlify_deploy.verify_feeds_live`); do not report a Windows release
  complete until both lines are ✅. Then open the installed app and choose
  File ▸ Check for Updates…: it must say Plantoir is up to date, which is the
  only end-to-end proof that the app accepts the live feed and its signature.
  Since #428 the deploy's check is `website/windows_feed.py`'s own: it
  verifies the live `.signature` against the live feed, takes the newest item
  by real version order, and — on Windows, where the installer is cut, or
  anywhere with `PLANTOIR_VERIFY_WINDOWS_INSTALLER=1` — READS that installer
  (about 240 MB, so allow a minute or two) to verify its Ed25519 signature,
  not only its length. From the mac it compares the length, as before, and
  its line says the signature was not read.
  Before uploading anything, `build.py --deploy` also refuses a working copy
  whose feed files are not byte for byte the committed ones.
- **A mac-only cut leaves `windows.xml` alone**, and pins the Windows card
  — and the deploy is REFUSED if the feed's newest version is not that pin
  (`windows_feed.version_refusal`, given `build.shipped_version`), or if
  `<Version>` in `Plantoir.csproj` is below the feed. `<Version>` itself may
  be ahead: since #861 it is raised when work on a release starts.

## The dress rehearsal (#204 — once, before the first release with an updater)

Two real, signed builds, one updating to the other, in a **throwaway STANDARD
(non-admin) macOS account** that Russell creates for it and deletes after —
so nothing touches his own defaults, window state, working folders or activity
log (the plan review's H2), and so the administrator-password path a school
Mac meets is measured rather than read from source. Tags: **[LOCAL]** nothing
leaves the Mac · **[IDENTITY]** Russell's Developer ID, notarytool or the
`plantoir-macos` key — his word first · **[OUTWARD]** public — his word first,
at that moment.

**Russell's own `/Applications/Plantoir.app` is NEVER touched** (the slice-2
review's H1). The rehearsal builds are installed into their own folder,
`/Applications/Plantoir Rehearsal/`, made with `sudo` so it is root-owned: a
standard account cannot write it, which is exactly what makes the updater ask
for an administrator — the case being measured — while his app stays where it
is. Installing over `/Applications/Plantoir.app` instead would put an
issue-branch build, with the same bundle identifier, in the path everything in
HIS account opens (Launchpad, Spotlight, any scheduled publish set from it)
until the cleanup, and the cleanup would then leave him with no Plantoir at
all. The builds keep the real bundle identifier on purpose: the updater keys
on it, and what is rehearsed must be what ships. The rehearsal version string
and the `…-REHEARSAL.dmg` name already say what they are.

**The standard account's first run is a real first run** (the slice-2
review's M2): it has none of this Mac's tools, its own Colima virtual machine
and its own image, and it downloads and builds all of them the first time a
preview is asked for — plan on several minutes, most of it waiting. What was
measured on this Mac, 2026-09-25: the image built with no layer cache in 60.6
seconds (`./verify.sh --no-cache`, 45 steps, the base image already present —
a new account's VM also has to download that base image, which was NOT
measured); `colima start` on a first run takes about 40 seconds
(`documentation/09-mac-app.md`). The tool download was not measured here,
where the tools come from Homebrew. Start the first preview before anything
else in the account, and time it: that number belongs in this paragraph. Its virtual machine sees only its own
containers, and Russell's containers hold their host ports whether or not a
preview is open (measured 2026-09-25: ten `teaching-quartz-*` containers on
8101–8254). The rehearsal's daemon cannot see them, so it may pick a block he
holds — and then `localhost:<port>` in the rehearsal browser answers from HIS
container, showing his real course. So R0 records his ports and V2 checks the
preview shows EXC2O; quitting Plantoir in his account releases its containers
if he prefers (Colima itself is never stopped — CLAUDE.md rule 7).

**The rehearsal build is reachable from Russell's account until C2**, because
`/Applications` is shared by every account: Spotlight and Launchpad list two
"Plantoir"s, and a launch by bundle identifier — clicking a scheduled
publish's notification while Plantoir is closed, say — can open the rehearsal
copy, whose build number is higher. An accidental launch would run an
issue-branch build against his real folders and, since it has an updater,
write `SU…` keys into his real defaults. So from R6 to C2 **Russell opens
Plantoir only from his Dock**, and R0/C3 record and re-check his defaults and
Spotlight's list.

| Step | Tag | What |
|---|---|---|
| R0 | LOCAL | Record Russell's app: `defaults read /Applications/Plantoir.app/Contents/Info.plist CFBundleShortVersionString` and `CFBundleVersion`, and `codesign -dvvv /Applications/Plantoir.app 2>&1 \| grep CDHash=` — written down, for C3. Also written down: `defaults read ca.russellgordon.Plantoir 2>/dev/null \| grep -c '"\?SU'` (0 on 1.3.1, which has no updater), `mdfind "kMDItemCFBundleIdentifier == 'ca.russellgordon.Plantoir'"` (his copies today), and `DOCKER_HOST=unix://$HOME/.colima/default/docker.sock docker ps --format '{{.Names}} {{.Ports}}'` (the ports his containers hold). Russell creates a standard account of his choosing and writes its short name down here as `<account>` (this run: `plantoir`); C2 and C3 use that name. |
| R1 | IDENTITY | In Russell's account, on the issue branch, with the release Xcode (step 4): `./publish.sh -Sign --rehearsal-feed https://plantoir.app/updates/rehearsal-204/macos.xml` → build **A** (version `<v>-rehearsal.<build>`, `dist/Plantoir-macOS-REHEARSAL.dmg`; keep a copy as A). Record build, size, SHA-256, the two notarization ids (the app's, then the image's, #970), and the `Xcode:` line publish.sh printed in its step 3 (it must say 27.2, #745). **The positive team check, and must-fail (b):** the run passing `check-signatures.sh` is the first. Then, BEFORE R2 (whose `publish.sh` run `rm -rf`s `mac-app/build/`): `ditto mac-app/build/Plantoir.app /tmp/r1b/Plantoir.app`, and with `ID` the identity publish.sh printed: `codesign --force --sign - --options runtime /tmp/r1b/Plantoir.app/Contents/Frameworks/Sparkle.framework/Versions/B/Autoupdate`; `codesign --force --timestamp --options runtime --sign "$ID" /tmp/r1b/Plantoir.app/Contents/Frameworks/Sparkle.framework`; `codesign --force --timestamp --options runtime --entitlements mac-app/QuartzTeachers/QuartzTeachers.entitlements --sign "$ID" /tmp/r1b/Plantoir.app`; then `mac-app/release/check-signatures.sh /tmp/r1b/Plantoir.app` must exit 1 naming `Autoupdate` twice (WRONG TEAM and NO SECURE TIMESTAMP) and nothing else. Delete `/tmp/r1b` after. |
| R2 | IDENTITY | One commit later, build **B** the same way. Then `rm -rf mac-app/build` so no Release build is left registered with Launch Services in his account. |
| R3 | IDENTITY | Twice, A first then B: `python3 website/update_feed.py macos --version <A's or B's own version, the "-rehearsal.<build>" string> --dmg <that DMG> --notes <a short notes file> --rehearsal website/updates/rehearsal-204/macos.xml --download-prefix https://github.com/russellgordon/plantoir/releases/download/v<v>-rehearsal-204/` — B's run with `--required-warning` and a fake warning in its notes, so the feed holds both items and both sections of notes. `--version` must be the rehearsal string or the DMG is refused as "built before the version was raised" (which here only means the wrong string was typed). Both items name the same download address, and only B is uploaded: harmless, since A is the version installed and never offered. From the main checkout the Keychain does not ask (Always Allow since 2026-09-29, above); from a worktree it asks twice each run — answer **Allow**. Never committed (`.gitignore`). |
| R4 | OUTWARD | `gh release create v<v>-rehearsal-204 --prerelease --target <the issue branch's commit> -R russellgordon/plantoir` with B's DMG (`Plantoir-macOS-REHEARSAL.dmg`). `--target` keeps the tag off `main`. Then V9. |
| R5 | OUTWARD | From a worktree at `origin/main`: `python3 website/build.py` (first `python3 help/build_help.py --release-web <a scratch folder>` must succeed: a plain build puts the developer's form of Help, stubs and placeholder pictures included, into `site/help/`, and `netlify_deploy.py` run directly passes no gate, #840), drop the rehearsal feed into `site/updates/rehearsal-204/macos.xml` (not committed), `python3 website/netlify_deploy.py`; `curl` it back, SHA-256 equal. |
| R6 | LOCAL | Russell, in his account: `sudo mkdir "/Applications/Plantoir Rehearsal"` and `sudo ditto <A>/Plantoir.app "/Applications/Plantoir Rehearsal/Plantoir.app"`. From now until C2, Russell opens Plantoir in his own account only from his Dock — never Spotlight, Launchpad or a notification. Then, logged in as the rehearsal account: open it from THAT path (never by name), let the first run finish (above), and make a scratch working folder `~/rehearsal-work` with the example course (the wizard's EXC2O). |
| V1 | LOCAL | Check for Updates…: B offered as important — no Skip, no Remind Me Later — B's notes shown and A's hidden (screenshot). Trail: `update found`. |
| V2 | LOCAL | **The administrator prompt comes at "Install Update"**, while the update is being extracted and before "Ready to Install" (the review's L5; `SPUCoreBasedUpdateDriver.m` :235 → `SPUInstallerDriver.m` :468-484). Press Install Update and **cancel** the prompt → our `needsAdministrator…` notice, trail `update stopped` [4007]. Check again, start a preview BUILD of EXC2O section 1 — confirm the page that appears is EXC2O's, not one of Russell's courses (the port note above) — press Install Update and give the password → Ready to Install → Install and Relaunch while the preview is still building → our held notice naming the preview build; the menu item brings it back; when the preview answers, Plantoir restarts by itself as B. Trail: `update answered`, `update held…`, `update installing … now that it is no longer …`, then `app updated … by its own updater`. |
| V3 | LOCAL | **Reinstall A** — from Russell's account, with Plantoir quit in the rehearsal account: `sudo rm -rf "/Applications/Plantoir Rehearsal/Plantoir.app"`, then R6's `sudo ditto`, then `codesign --verify --deep --strict` on it and read its version (a `ditto` over B would MERGE, leaving B's files in A and breaking its seal). Schedule EXC2O to a FOLDER destination (nothing public) two minutes ahead; once `pgrep -f run-scheduled-deploy` shows it, Install and Relaunch → held "…on its schedule" → the run finishes → B. While the run posts its notification, `NSWorkspace` running applications does not list it (doc 09 → the Quit-event caution). |
| V4 | LOCAL | **Reinstall A** — from Russell's account, with Plantoir quit in the rehearsal account: `sudo rm -rf "/Applications/Plantoir Rehearsal/Plantoir.app"`, then R6's `sudo ditto`, then `codesign --verify --deep --strict` on it and read its version (a `ditto` over B would MERGE, leaving B's files in A and breaking its seal). Install Update, and at "Ready to Install" press ⌘Q with nothing running: A quits, B is installed without relaunching. **V4b:** the same while a scheduled run is going — the quit SETS IT ASIDE: A is still A afterwards, the run completes, the trail says `update set aside`, and the next check offers B again. This is the one thing about the stand-down only a real installer can show. |
| V5 | LOCAL | On installed B: `codesign --verify --deep --strict`; `spctl -a -vv -t exec` (accepted, Notarized Developer ID); no quarantine; `Autoupdate` on the app's team; and, **from Russell's admin account** (`log` refuses some subcommands to a standard one; the unified log is system-wide), `log show --last 15m --predicate 'process == "Autoupdate"'` has no "Skipping atomic rename/swap". |
| V6 | LOCAL | Run A from its mounted DMG; Check → Sparkle's own "…read-only or a temporary location" window; trail `update stopped` [1003]. |
| V7 | LOCAL | `".../Plantoir Rehearsal/Plantoir.app/Contents/MacOS/Plantoir" --write-contracts <tmp>` and `--mcp-stdio ~/rehearsal-work` (initialize, close stdin): no `Autoupdate`/`Updater` process, `SULastCheckTime` unchanged. |
| V8 | LOCAL | The Debug build: `SUFeedURL` empty, no Check for Updates… item. |
| V9 | LOCAL (read) | After R4: `curl -sI https://github.com/russellgordon/plantoir/releases/latest/download/Plantoir-macOS.dmg` still 302s to the last real release. |
| V10 | LOCAL | In the rehearsal account: `defaults write ca.russellgordon.Plantoir SUEnableAutomaticChecks -bool false`, delete `SULastCheckTime`, launch A: no check; the menu item still works — the support page's IT opt-out, confirmed. |
| C1 | OUTWARD | `gh release delete v<v>-rehearsal-204 --cleanup-tag --yes -R russellgordon/plantoir`; on every clone `git tag -d v<v>-rehearsal-204` (a stray tag would make the next cut's `git describe` start from it; `git fetch --prune-tags` alone prunes nothing, and with `--prune` would also delete local-only tags, so it is not used). In R5's worktree: `rm -rf site/updates/rehearsal-204` (`build.py` never clears `site/`), then `python3 website/netlify_deploy.py`, then `git worktree remove` it. |
| C2 | LOCAL | In the rehearsal account: quit Plantoir (which rests its builder) and **log out**, which stops its virtual machine and its launchd jobs; from Russell's account `pgrep -U <account>` (the name R0 wrote down) must then print nothing. Russell deletes the account in System Settings choosing **"Delete the home folder"** (otherwise its `~/.colima` disk and tools stay in `/Users/Deleted Users`). Then `sudo rm -rf "/Applications/Plantoir Rehearsal"`, both DMGs and the kept copy of A, `website/updates/rehearsal-204/`, and `~/Library/Caches/Sparkle_generate_appcast` in his account. iTerm to the front. |
| C3 | LOCAL (read) | **The end state, checked rather than asserted:** `git ls-remote --tags origin \| grep rehearsal` is empty; `gh release view v<v>-rehearsal-204 -R russellgordon/plantoir` fails as not found; `curl -sI https://plantoir.app/updates/rehearsal-204/macos.xml` is 404; `id <account>` fails and `dscl . list /Users` has no `<account>` (the name R0 wrote down); `/Users/Deleted Users` has nothing of it; `/Applications/Plantoir Rehearsal` is gone; `mdfind "kMDItemCFBundleIdentifier == 'ca.russellgordon.Plantoir'"` lists no rehearsal path (only what R0 listed); the `SU…` count in his defaults is what R0 wrote down; and **Russell's `/Applications/Plantoir.app` has the version, build and CDHash R0 wrote down.** If any of those differ, do not report the machine as put back — say what differs. |

**What it cannot cover:** Intel Macs (the app is universal, the assistant's
engine arm64-only — unchanged by #204); a feed signature failure end to end
(the throwaway-key tamper test in `website/test_update_feed.py`, plus
Sparkle's own validation, is the evidence).

## Bundle format

- **macOS**: A styled drag-and-drop disk image (`Plantoir-macOS.dmg`) containing `Plantoir.app` and an `/Applications` shortcut. The app and the DMG are each code-signed, notarized by Apple, and stapled with a ticket of their own for offline Gatekeeper verification (#970).
- **Windows**: An Inno Setup installer (`PlantoirSetup.exe`) configured for `PrivilegesRequired=lowest` (per-user installation to `%LOCALAPPDATA%\Programs\Plantoir`, requiring zero administrator rights). A portable zip (`Plantoir-win-x64.zip`) is also emitted.

## Brand images

Everything that carries the Plantoir mark — the `og:image` served at
plantoir.app, the Bluesky and Instagram profile photos, the Bluesky
banner — is drawn by one script from one source:

    python scripts/brand_images.py --install-card

It reads the artwork straight out of `mac-app/Plantoir.icon` (the same
bundle Icon Composer edits) and the palette out of the constants at the
top of the script, which mirror the CSS custom properties in
`site/index.html`. The four images land in `brand/`; `--install-card`
additionally copies the card to `site/social-card.png`, which Netlify
serves as the `og:image`. Nothing is fetched at run time; the Poppins
weights it needs are committed in `support/fonts/`.

**Cutting a release runs this** (step 6), and that is safe because the
output is **deterministic** — identical inputs give byte-identical PNGs.
A release that changed nothing about the artwork leaves the working tree
clean and there is nothing to commit — on the Pillow the last redraw used.
A newer Pillow can re-encode a pixel-identical PNG differently or move
the wordmark by a pixel (seen on 12.2.0, #446): compare the pictures, not
the bytes, before treating such a diff as a stop. A diff appears only when the icon,
the palette or the tagline actually moved, which is exactly when you want
to notice. So: if `git status` is quiet after this step, that is the
expected result, not a sign it failed.

If it *does* produce a diff, look at the images before committing them —
the push deploys the card to a public URL.

Two things worth knowing about the card in particular:

- The original card was hand-made and has no source. The generated one
  is measured to match it — tile 260&nbsp;px at 108,185; wordmark Poppins
  **Medium 96**&nbsp;px; tagline Regular 33&nbsp;px on a 46&nbsp;px
  leading; domain line Medium 26&nbsp;px; rule 8&nbsp;px — and every text
  element now matches the original's ink coverage exactly. It is still
  **not** byte-identical: glyph advance widths accumulate slightly
  differently, so letters drift a pixel or two toward the end of a line.
  Background and rule are pixel-identical. Look at both before you commit.

  The brand uses Poppins **Regular and Medium only — no SemiBold**. That
  is measured from the original card, not assumed. Do not "correct" it to
  600 because `website/assets/style.css` sets `h1 { font-weight: 600 }`; the card
  is a separate artifact and was not rendered from that stylesheet.
- That file is public and every social platform that has scraped
  plantoir.app has it cached. Replacing it is an outward-facing change,
  not a refactor. Platforms re-scrape on their own schedule, so the old
  card can keep appearing in link previews for a while after deploy.

The two greens are not interchangeable and both appear on the card:
`--green-deep` (#0F4A27) sets the wordmark, `--green` (#1F7A3A) sets the
rule and the link. The mark keeps the app icon's own green, on the icon's
own cream tile, not the site's palette. It reads #3E8D26 rather than
the pure green in `icon.json` because the layer's translucency blends it
into the background — a rendering behaviour that cannot be recovered
from the JSON, so it is pinned as a constant in the script.

## Notes

- The PRI249 "Invalid qualifier: SOCIAL-EMOTIONAL LEARNING SKILLS"
  warning during publish is noise: the resource indexer misreads an
  example-content filename as a language qualifier. Harmless.
- GitHub's asset size limit (2 GB) is nowhere near a concern.
- With a valid Artifact Signing signature + timestamp, SmartScreen
  warnings fade as reputation accrues to the signing identity; the
  "Unblock" instructions on plantoir.app can be softened after the first
  signed release proves out on a fresh machine.
