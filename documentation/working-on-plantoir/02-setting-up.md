# Setting up, and the app's names

How to set up a machine to build and test both apps, cleaning up after a force-kill on Windows, and why the Swift module is still called QuartzTeachers. Moved from [`CLAUDE.md`](../../CLAUDE.md) word for word.

## Setting up on a new machine

The command-line toolchain needs nothing built — the launchers download any
tools they are missing and build the Docker image locally on first run.

**macOS app.** The Xcode project file is generated, not committed, so a fresh
clone has no `.xcodeproj`: `mac-app/project.yml` is the committed source of
truth, and generated project files churn and merge badly.

```bash
brew install xcodegen
cd mac-app
./Vendor/fetch-llama.sh     # REQUIRED before generating — see below
./Vendor/fetch-sparkle.sh   # REQUIRED too, since #204 — see below
./Vendor/fetch-helpers.sh   # REQUIRED too, since #312 — ~470 MB, see below
./Vendor/fetch-obsidian-addons.sh   # REQUIRED too, since #495 — 12.9 MB, see below
xcodegen generate
open Plantoir.xcodeproj
```

Re-run `xcodegen generate` whenever `project.yml` changes, or when files are
added or removed (the file lists are directory-based).

`fetch-llama.sh` fetches the assistant's engine: 25 MB of llama.cpp build
output, macOS arm64, pinned to build `b10435`, deliberately not committed — this
repository ships recipes, not binaries. It is **not optional**: `project.yml`
declares `Vendor/llama` as a resource folder, so `xcodegen generate` fails with
"missing source directory" without it. Model weights are a separate matter
again; nothing in the repo or the bundle carries them, and the app downloads
them to `~/Library/Application Support/Plantoir/models` on a teacher's explicit
yes.

`fetch-sparkle.sh` fetches Sparkle 2.9.6, the framework a released Plantoir
finds and installs its own updates with (#204), pinned by version AND SHA-256
and refusing a mismatch. Also **not optional**: `project.yml` embeds
`Vendor/Sparkle/Sparkle.framework`, so generating without it fails. A Debug
build carries no update feed and never checks for anything —
`documentation/09-mac-app.md` → "Updating itself".

`fetch-helpers.sh` fetches the website builder's helper programs (Colima,
Lima, the Docker CLI, buildx) and the virtual machine's starting disk for
Apple silicon — **about 470 MB** — which the app carries so a teacher's first
run does not download them (#312). Also **not optional**: `project.yml` names
`Vendor/helpers` as a resource folder. It reads every version and checksum
from `setup.sh` and keeps its downloads in a cache OUTSIDE the repository
(`${PLANTOIR_HELPERS_CACHE:-~/Library/Caches/Plantoir-dev/helpers}`), so a
second clone or worktree costs a few seconds and no disk; the first costs the
download. Run `xcodegen generate` again after it replaces the folder (Trap 1).
`documentation/09-mac-app.md` → "What the app carries for the website builder".

`fetch-obsidian-addons.sh` fetches the two Obsidian add-ons the app offers to
add to a course with diagrams and graphs (TikZJax 0.5.2 and Functionplot
1.2.1, 12.9 MB with their licences, #495). Also **not optional**:
`project.yml` names `Vendor/obsidian-addons` as a resource folder. It reads
every version, size and SHA-256 from `contracts/shared-rules.json` →
`obsidianAddOnsForFigures.addOns` (a test fails if a hash is written into
the script), refuses a mismatch, and caches outside the repository
(`${PLANTOIR_ADDONS_CACHE:-~/Library/Caches/Plantoir-dev/obsidian-addons}`).
Run it once per clone or worktree, and `xcodegen generate` again after it
replaces the folder (Trap 1). `documentation/09-mac-app.md` → "Obsidian's
add-ons for diagrams and graphs (#495)".

`./browser-checks/fetch-browsers.sh` is **optional**, and only for
`verify.sh`: it installs Playwright's driver from
`browser-checks/package-lock.json` (playwright-core 1.63.0) and the WebKit
build that pin names (296 MB) into
`${PLANTOIR_BROWSERS_CACHE:-~/Library/Caches/Plantoir-dev/browsers}/playwright/`,
outside the repository, copying the engine from Playwright's own cache when it
is already there. It needs Node 22, npm and the network once. Without it the
rendered check in Safari's engine is a SKIP by name (#597), counted again in
`verify.sh`'s last lines; `documentation/06-quartz-customizations.md` → R.

`verify.sh` needs the Mac's own `python3` to be **3.10 or later** and says so
before it starts (#935): the one macOS ships with the command-line tools is
3.9. `brew install python` puts a newer one first on `PATH`.

`python3 browser-checks/lib/plant_phet.py fetch` is **optional** too, and also
only for `verify.sh`: it downloads the one PhET simulation the rendered check
and the page-authoring skill's example use (#674), refusing any file whose
SHA-256 is not the one `browser-checks/rendered_rows.json` pins, into
`${PLANTOIR_PHET_CACHE:-~/Library/Caches/Plantoir-dev/phet}`, outside the
repository (PhET's licence: the repository carries no PhET file). `verify.sh`
runs it itself when the copy is missing, so it needs the network once.
Without a copy, those rows are SKIPS by name; with `PLANTOIR_REQUIRE_ENGINES`
set, a missing copy is a FAILURE.

`python3 browser-checks/lib/plant_sounds.py fetch` is the same for the three
sounds (piano, flute and wood block, 2.6, 3.0 and 1.7 MB as kept) the rendered check's Music
page and the skill's music example play (#679): pinned by the SHA-256s in
`contracts/toolchain.json` → `fluidR3Sounds`, into
`${PLANTOIR_SOUNDS_CACHE:-~/Library/Caches/Plantoir-dev/sounds}`, and run by
`verify.sh` itself when a copy is missing. Without one, those rows are SKIPS
by name, a FAILURE with `PLANTOIR_REQUIRE_ENGINES` set.

Debug builds are signed with a real "Apple Development" identity
(`DEVELOPMENT_TEAM` in `project.yml`) rather than ad-hoc — an ad-hoc signature
changes every rebuild, so macOS forgets permission grants (like Desktop access)
and re-asks every time. On a machine without that team's certificate, point
`DEVELOPMENT_TEAM` at your own or set `CODE_SIGN_IDENTITY: "-"` and live with
the prompts.

**Windows app.** Nothing is generated, the solution is committed, and the
prerequisites are the **.NET 9 SDK** and a Python: the fetched runtime's own
(`windows-app\Vendor\runtime`, or `PLANTOIR_RUNTIME`'s), which `dotnet test`
uses for the shared `scripts/test_*.py` files since #764, or a **`python` on
PATH** when no runtime is fetched; the suite FAILS rather than skips without an
interpreter, deliberately, because a suite that is green having run nothing is
the failure mode that change was made to close. Two more things a fresh
machine needs before its suite matches the development PC's (#964): the
**`python-frontmatter` package for PATH's `python`** (`CopyAPageFuzzTests`
asks the builder's own code on that Python, and fails naming the package
without it), and **Developer Mode** or another way to hold the symbolic-link
privilege (`scripts/test_site_files.py` fails with WinError 1314 without it);
`WINDOWS-BOOTSTRAP.md` §6. It targets `net9.0-windows10.0.19041.0` /
`win-x64` and ships self-contained, Windows App SDK included, so a teacher
installs no runtime.

```powershell
cd windows-app
.\Vendor\fetch-runtime.ps1            # once per clone (~600 MB, the website builder)
.\Vendor\fetch-obsidian-addons.ps1    # once per clone (12.9 MB) — the build REFUSES without it (#581)
dotnet build Plantoir/Plantoir.csproj -c Debug
dotnet test  Plantoir.Tests/Plantoir.Tests.csproj
```

The solution also holds `PtyDriver` (the ConPTY host the app shells launchers
through) and `Plantoir.Mcp`, a standalone MCP server; `publish.ps1` builds,
bundles and signs `plantoir-mcp.exe` beside the app. **Stop any running copy
before building** — a running app holds `Plantoir.Core.dll` open and the build
fails with `MSB3027 … file is locked by: "Plantoir"`, which reads like a corrupt
build rather than the app simply being open.

**An agent working on Windows may close a running Plantoir without asking, and
should.** Standing instruction from Russell, 2026-08-18: stopping to ask about
it every time has been a hassle, and the alternative — reporting a build failure
that is only an open window — is worse. It is his own development copy, it holds
no unsaved state of its own, and he relaunches it himself when he is ready.

```powershell
Get-Process -Name Plantoir -ErrorAction SilentlyContinue | Stop-Process -Force
```

Two conditions on it, and only two. **Say that you closed it**, in the same
message as the result, so he is not left wondering where his window went. And
**do not close it out from under work he can see happening** — a build, a
preview or a deploy running in the app's own console is work he is watching;
wait for it, or ask. Relaunching afterwards is HIS, the same way it is on the
mac (rule 10): a rebuild that reopens the app steals focus from whatever he has
moved on to.

**Standing order, added 2026-08-22: when a round of changes looks done, rebuild
for `x64` so his "PT - Dev" Desktop shortcut runs it.** The Windows mirror of
mac rule 10 ([the rules in full](01-rules-in-full.md)) — "when you think the work is done, rebuild the app before
you say so." His shortcut points at
`Plantoir\bin\x64\Debug\net9.0-windows10.0.19041.0\win-x64\Plantoir.exe`,
which a plain `dotnet build` does not write to (see `WINDOWS-BOOTSTRAP.md` §6
for why and the exact command). Build with `-p:Platform=x64` before reporting
back, and say the build is ready at "PT - Dev" — still without launching it
yourself; that part stays his.

### Clean up after yourself, because a force-kill skips the app's own tidying

`Stop-Process` is not Quit. The app never runs its shutdown path, so anything
it would have released on the way out is still on disk — and the next agent, or
the next build, meets it as a fault with no obvious cause. Both of these have
already happened here, in one session:

- **Delete the lease files whose owner you killed.** Plantoir and
  `plantoir-mcp` announce what they are doing by writing
  `<COURSE>.<kind>.<pid>.lease` into
  `<working folder>/courses/.internal/activity/` — see `WorkLease`. A clean
  quit deletes them; a kill does not. They are *designed* to survive it (a
  lease whose process is gone is ignored, so nothing locks up), but a stale
  `preview` lease is still litter, and a recycled process id whose name happens
  to match is the one case the staleness check cannot see through. Remove the
  ones you orphaned:

  ```powershell
  Remove-Item "<working folder>\courses\.internal\activity\*.lease"
  ```

- **Leave no `plantoir-mcp` running.** Driving the server over stdio to check
  something — a genuinely good way to verify a tool's output without the GUI —
  leaves the process alive unless you close its stdin and wait for it to exit.
  A stray one holds `Plantoir.Core.dll` open, so the next build fails with the
  SAME `MSB3027 … file is locked by` error the running app produces. It reads
  as "the app is open" when the app is not open at all, and the fix is not the
  one the message suggests:

  ```powershell
  Get-Process -Name plantoir-mcp -ErrorAction SilentlyContinue | Stop-Process -Force
  ```

This is the Windows half of rule 9 — **driving the interface leaves the machine
as you found it**. Say what you cleaned up, the same way you say what you
closed.

## App name vs. module name

The user-facing name is **Plantoir** (bundle, binary, Dock, window title,
identifier `ca.russellgordon.Plantoir`). Internally the Swift module, source
folder and test imports are still **QuartzTeachers** — `PRODUCT_NAME: Plantoir`
plus `PRODUCT_MODULE_NAME: QuartzTeachers` in `project.yml`. Don't "fix" it:
renaming the module breaks every `@testable import QuartzTeachers` and buys
nothing a user can see. On first launch the app migrates preferences from the
old `ca.russellgordon.QuartzTeachers` domain.
