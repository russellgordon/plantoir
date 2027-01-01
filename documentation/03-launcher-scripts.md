# 3. The Launcher Scripts

[◀ Previous: The Docker Image](02-docker-image.md) · [Back to index](README.md) · [Next: Course Setup ▶](04-course-setup.md)

The launchers are the only files that live on the teacher's computer. Each
task ships in three flavours:

| Task | macOS | Windows entry point | Windows implementation |
|---|---|---|---|
| Set up a course | `setup.sh` | `setup.bat` | `setup.ps1` |
| Preview a section | `preview.sh` | `preview.bat` | `preview.ps1` |
| Deploy a section | `deploy.sh` | `deploy.bat` | `deploy.ps1` |

The `.sh` scripts target macOS; the `.bat`/`.ps1` pairs are their Windows
peers. (`deploy.sh` enforces this explicitly — it depends on the macOS
Keychain and exits with a pointer to `deploy.ps1` on any other OS.)

The `.bat` files are thin wrappers: they locate the `.ps1` file sitting next
to them and run it with `powershell -NoProfile -ExecutionPolicy Bypass`
(`setup.bat` prefers PowerShell 7's `pwsh` when available). All real Windows
logic is in the `.ps1` scripts, which mirror the bash versions.

All launchers share the same responsibilities, in order:

## 1. Detect the host OS

A small `_detect_host_os` function (`uname -s` → `mac`/`windows`/`linux`)
determines which command syntax to show in help text and, crucially, is
passed into the container as `--host-os` so the Python scripts can print
copy-pasteable follow-up commands in the right dialect (`./preview.sh …` vs
`.\preview.bat …`).

## 2. Resolve which image to use

Every macOS launcher derives the image from the folder's build recipe: the
tag is `teaching-quartz:src-<hash of the recipe>`, built locally when missing.
The Windows launchers resolve no image at all — they run the same scripts on a
runtime the app carries ([12 → Nothing here runs in a container](12-windows-app.md#nothing-here-runs-in-a-container)).

- `--image REF` — substitute a specific already-built image (this is how
  `verify.sh` drives the launchers against its own `dev-test` build).
- `--port N` (preview only) — serve on container port N (8081–8084), so up
  to four previews per working folder can run at once — the macOS app uses
  this to preview sections side by side in separate windows. Each preview
  only ever stops a server on its own port.

  A build for publishing (`--build-only`) also stops a preview, but matches
  the section's build DIRECTORY rather than a port — it is never given one,
  and guessing the default took down other sections' previews. See
  [the build pipeline](05-build-pipeline.md#a-build-for-publishing-stops-that-sections-preview).
- `--stop` (preview only) — end this section's leftover processes and exit.
  Ending the host-side launcher does not stop the build or server it started
  inside the container: idle for a server, real CPU for a mid-flight build.
  This reclaims them, and **must never start anything** — no engine
  bootstrap, no image build, no container creation, because if nothing is
  running there is nothing to stop. The app runs it behind Stop Preview,
  navigating away, closing a window, and cancelling a publish.

  It ships the rule INTO the container over stdin rather than running a copy
  baked into the image, and that is deliberate: stop mode runs against
  whatever container is already there, which right after an upgrade was built
  from the previous image and has no such file. Naming a baked path fails
  with a message nobody sees — both callers discard this launcher's output
  and neither checks its exit code — while the build it was asked to stop
  carries on.

### One container per working folder

Each working folder gets its own container, named
`teaching-quartz-<hash>` where the hash is the first eight characters of
`/bin/pwd -P | shasum -a 256` — the disk's own spelling of the folder; see
"One folder, one spelling" below — so two folders (this year's courses and last
year's, say) never repoint each other's mounts, and can preview at the same
time. At creation the launcher walks upward for a free block of HOST ports
(bases 8081, 8091, 8101 … 8471 — forty blocks of four site ports each, plus a
matching +1000 websocket block for Quartz's live reload; see "How a folder
finds its ports, and when it cannot" below) and maps it to
the container's fixed ports 8081–8084 and 9081–9084; `preview.sh` prints the
resolved address ("Preview will be available at: …"), which is what the app
and a terminal teacher should open. It asks the container for that mapping
twice, and if both answers are empty it says it could not find out where the
preview will be and stops before building (exit 1) — since #235 it never
announces the container's own port in its place, which is right only for the
first folder on a Mac. Since #234 it then connects to that address before
building, and stops in about ten seconds if this Mac cannot reach it (see
"Before building, preview.sh makes sure this Mac can reach the builder"
below). `--build-only` asks neither question and is never stopped there,
so a publish is unaffected. The old shared `teaching-quartz`
container is retired automatically the first time a per-folder container is
created. The macOS app stops a folder's container (a fast `docker stop`,
not a removal) when the last window using that folder closes, and on quit —
but only once nothing is using it: no launcher for that folder running on the
host, and no process inside the container beyond its idle `tail`. The
container holds no content and restarts in about a second on the next preview.
The conditions, and what happens when they are not met, are in
[`documentation/09-mac-app.md`](09-mac-app.md) → "Quitting: what it frees, what
it refuses to free, and why".
- `--context NAME` (setup only) — select a Docker context.
- `--image REF` — use a specific already-built image instead of resolving
  one from the recipe (how `verify.sh` points the launchers at its
  `dev-test` build). In `preview.sh` the image pre-parser deliberately
  scans the whole argument list, since the flag follows the course and
  section.

The scripts then ensure a container runtime is available (section 3)
and build the image locally if the recipe's tag is missing — nothing is
ever pulled from a registry.

### One folder, one spelling (GitHub #189)

The same folder can reach a launcher spelled several ways: through a link, as
`/tmp` for `/private/tmp`, by the firmlink `/System/Volumes/Data/…`, in the
wrong case (a Mac's disk ignores case), or with an accented letter in the
other Unicode form — é stored as one character by Terminal, a zip or a
Windows PC, and as e + accent by Finder. The disk treats them all as one
folder. Until #189 the launchers hashed bash's BUILT-IN `pwd -P`, which keeps
the case and form it was HANDED, while the app hashed `realpath`, which
returns the disk's. And the app cannot hand a launcher the disk's bytes even
if it wants to: Foundation passes an accented name to a child process as
e + accent whatever the disk stores (measured, `Process.arguments`). So a
working folder with an accented name stored the Terminal way — or reached in
another case — had two workspaces and two builds folders, one the app's and
one the launchers', and each side cleared the other's builds as "a link that
is not mine".

**The fix is one line after each launcher's first `cd`**, identical in all
three and checked by `scripts/test_folder_spelling.py`:

```bash
FOLDER_ID_AS_HANDED="$(pwd -P | shasum -a 256 | cut -c1-8)"
cd "$(/bin/pwd -P)"
```

`/bin/pwd` asks the disk (`getcwd`), so after it `pwd`, `$(pwd)` and the id
are the disk's spelling, and the id, the container's name, the builds folder
and the `courses/` folder the container mounts all come from ONE spelling.
The id line itself became `/bin/pwd -P | shasum` too, and so did the builds
folder's `working-folder.txt` and `verify.sh`'s own derivations. The app asks
the same question with `FolderIdentity.canonicalPath`
([09](09-mac-app.md) → "One folder, however it is spelled").

What was measured on this Mac (macOS 26.6, APFS, case-insensitive), `/bin/bash`
3.2, against C `realpath` and `fcntl(F_GETPATH)`:

| Spelling handed in | bash built-in `pwd -P` | `/bin/pwd -P` |
|---|---|---|
| the disk's own | same | same |
| wrong case (`plantoircase`) | keeps the typed case | disk's case |
| through a link | target | target |
| `/tmp/…` | `/private/tmp/…` | `/private/tmp/…` |
| `/System/Volumes/Data/Users/…` | keeps the prefix | `/Users/…` |
| an NFC-stored name reached as NFD | NFD (typed bytes) | NFC (disk bytes) |
| an NFD-stored (Finder-made) name typed NFC, upper case | typed | disk's |

`/bin/pwd -P` and `F_GETPATH` agreed byte for byte on all 17 spellings tried
(the table's, plus iCloud Drive, `~/Library/CloudStorage/Dropbox` and an
external HFS+ disk, each in the right and the wrong case). `realpath`
agreed on all but the firmlink, where it keeps `/System/Volumes/Data`.

**Rejected:** `realpath(1)` and `python3 -c os.path.realpath` in the launcher
(the second measured in the issue not to fold case, and Python is not there
before setup has run); making the app imitate the built-in instead (the id
would then depend on how the folder was reached, which is the bug, and the
app's "typed" bytes are not even its own); `cd -P` (measured: also keeps the
spelling). A reviewer showed that switching only the id line to `/bin/pwd`
would have been worse than nothing: `HOST_COURSES="$(pwd)/courses"` would
still hold the typed spelling, one container would be told two mount sources
on alternate runs, and it would be stopped and recreated each time — a cold
workspace (about two minutes) instead of a second one. Hence the `cd`.

**The second copy is cleared away.** `clear_away_this_folders_other_spelling`,
in the PREVIEW PORT BLOCK and called by each launcher just before it looks at
its own workspace, handles what an old spelling left behind: if
`FOLDER_ID_AS_HANDED` differs from the folder's id, a STOPPED
`teaching-quartz-<that id>` is removed with a plain `docker rm` (never `-f`),
and `builds/<that id>` is removed when its `working-folder.txt` names THIS
folder (compared through `/bin/pwd -P`, since an old launcher wrote the typed
spelling; an EMPTY note names no folder, because `cd ""` stays put and would
read as this one) and no workspace, running or stopped, still mounts it. A RUNNING
copy is left alone and named on the console — it may be an older launcher's
publish in the middle of its work. Nothing is removed when Docker cannot be
asked, and the teacher's courses are never touched. The console says what was
cleared — the workspace, the built websites, or both, naming only what went —
and the trail gets one line (`contracts/shared-rules.json` →
`buildOutputLocation.aSecondSpellingIsClearedAway`, and
`activityTrail` → "built site moved out of the working folder" →
`launcherLineWhenASecondCopyIsClearedAway`). Rejected: doing it in the app at
launch — a publish launchd started with the OLD `deploy.sh` could be building
into that folder at that moment; moving the old folder's content to the new
id — adoption under another name, for a build nothing vouches for (the two
had been clearing each other), which `aBuildWithNoLinkIsNotAdopted` already
refuses.

**What a teacher pays, once.** Any launcher edit changes the image tag, which
recreates every folder's container on its next run — this one included; an
ordinary folder whose path is already in the disk's spelling keeps its id, its
builds folder and its built websites. A folder that had the split builds from
scratch once more (the builds folder the launchers now use is the app's, whose
link the last launcher run had cleared), and never again. Known limits: a
second copy that is RUNNING when the launcher looks keeps `docker ps` from
being empty, so the app's quit leaves the virtual machine running until it
stops ([09](09-mac-app.md) → "Quitting"); a spelling that is never used again
leaves its stopped copy behind, holding one of the forty preview blocks, which
the walk's second pass will take when nothing else is free; and one narrow
race is open — an OLD launcher (a launchd publish still on the pre-refresh
`deploy.sh`) that has made its builds folder but not yet started its stopped
workspace can lose that folder to a new launcher handed the same old spelling
at the same moment, costing that one publish a build
(`buildOutputLocation.aSecondSpellingIsClearedAway.knownLimits`).

### How a folder finds its ports, and when it cannot

GitHub #280, 2026-09-25. The rule is data in
[`contracts/app-rules.json`](../contracts/app-rules.json) → `previewPorts`
(`hostBlockCount`, `hostBlockProbe`, `hostBlockCases`, `hostBlockClash`,
`whenNoBlockIsFree`); the code is one marked block, `# >>> PREVIEW PORT BLOCK
>>>`, byte-identical in `setup.sh`, `preview.sh` and `deploy.sh`, and
`scripts/test_port_blocks.py` runs it against a pretend Mac (fake `lsof`,
`netstat` and `docker` on PATH) under `/bin/bash` 3.2 with `set -euo
pipefail`, plus one check of the real `netstat` half on the Mac it runs on.

**What went wrong.** The launchers tried six blocks (8081 … 8131) and gave up.
A block is held by a workspace that EXISTS — running `tail -f /dev/null`,
preview or no preview; its forwarders listen on all eight ports — so six
working folders' workspaces alive on one Mac left a seventh folder unable to
preview or publish. On the development Mac six agent worktrees did it, and
`verify.sh` failed five to seven launcher checks. A teacher gets there by
using six working folders on one Mac: a workspace exists until something
removes it, nothing removes another folder's (the app only STOPS them), and
it survives a restart as a stopped workspace — so the count is folders ever
used, moved and deleted ones included (the name is a hash of the path, so a
moved folder's old workspace can never be started again).
The refusal then said "Stop another preview (or another app using ports
8081+)", which is false: stopping a preview frees nothing.

**The walk.** Forty blocks, 8081 … 8471 (websockets 9081 … 9474), the first
whose eight ports are all free. **Forty is a chosen number, not a measured
one.** The arithmetic bounds it: block 100's first port is 9081, the first
block's websocket, so anything up to 99 works; forty keeps the walk under
8888, and the websockets land only on the x1–x4 of each ten, clear of 9090,
9200 and 9229. A ceiling at all keeps the refusal reachable, so it is tested
and its sentence stays true.

A block is taken when any of its eight ports is:

- **listening on this Mac, in ANY account** — read from TWO listings, each
  once: the kernel's own list, `netstat -an -p tcp` (LISTEN rows only; port =
  what follows the LAST dot: `*.8081`, `127.0.0.1.8443`, `::1.8443`), and
  this account's `lsof -nP -iTCP -sTCP:LISTEN -Fn` (port = what follows the
  last colon: `n*:8081`, `n127.0.0.1:8443`, `n[::1]:8443`), joined. Until
  #310 (2026-09-26) it was `lsof` alone — see "Another account on the same
  Mac" below for why that was wrong. This check has to stay: a python server
  on 127.0.0.1:18556 and then `docker run -p 18556:8081` → **exit 0**, both
  listening. Docker cannot see a host program on a port, so this is the only
  guard against another app (Supabase holds 8443 on the development Mac, so
  block 8441 is skipped there);
- **published by another working folder's workspace, stopped ones
  included** — one `docker inspect` of every `teaching-quartz-*` workspace's
  `HostConfig.PortBindings` (0.07 s for nine). A stopped workspace listens on
  nothing, so without this a new folder takes its block and the stopped one
  cannot start again; since #220 quitting Plantoir STOPS workspaces, so that
  is an everyday path, not a corner.

**Two passes** (`previewPorts.hostBlockPasses`). The first counts all of the
above. Only when it finds nothing does a second walk count what is IN USE —
listening on this Mac, or published by a RUNNING workspace — and take a block
a stopped workspace was keeping. Without it (review of the first
implementation, 2026-09-25, measured: nine workspaces on the development Mac,
four stopped, for 20 minutes to two weeks, uptime 56 days) a block would be
kept for as long as its workspace exists — for ever, for a folder that was
moved or deleted — and neither remedy the refusal names would free anything, since both
only stop workspaces. The folder whose block was taken pays one slow preview:
its workspace is remade on free ports by the path below when it next starts.

| Measured on the development Mac, 2026-09-25 | Result |
|---|---|
| The old probe: one `lsof -iTCP:<port>` per port, 80 calls for 40 blocks | **9.84 s** — 0.123 s a call |
| One listing, parsed once | **0.12 s** (0.121–0.153 s over three readings) |
| `docker run -p P` while a HOST program listens on P (Colima) | exit 0 — Docker cannot see it |
| Workspace X on P, stopped; Y made on P; `docker start X` | X: exit 1, "Bind for 0.0.0.0:P failed: port is already allocated" |
| The real walk on this Mac, six workspaces running and three stopped (all nine blocks among 8081 … 8131) | **8141**, in 0.25 s end to end (`lsof` + `docker ps` + `docker inspect`) |
| `verify.sh` with those workspaces alive, after this change | 148 PASS, "All checks passed" (it had failed 5–7 launcher checks) |
| A first preview after a workspace is remade (#225, a teacher's Mac) | **109.3 s** cold, against seconds warm |
| (#310, 2026-09-26) `netstat -an -p tcp` + awk, the whole list | **0.00–0.01 s** (3 runs); 17 listeners against `lsof`'s 13 — root's `kdc` on 88 and screen sharing on 5900 are the difference |
| (#310) `lsof` listing, for comparison | 0.06–0.07 s |

Each listing that cannot be read (missing or failing) counts as EMPTY on its
own, so the other one's answer stands: a `netstat` whose columns change in a
future macOS falls back to exactly the old `lsof` answer, never to "nothing
listening". Only when both fail does the walk count nothing as listening —
the old probe's answer too, pinned by a test so nobody changes it quietly; the
other workspaces are still skipped, and a clash with one is caught below.

**A clash at the moment of making.** The probe and `docker run` are two steps,
so two launchers starting together can both see a block free. A `docker run`
refused in any of `port is already allocated` (Colima), `Ports are not
available` or `address already in use` (Docker Desktop, which the launchers
use as-is when it is what works) removes the half-made workspace with a
plain `docker rm` and walks on from the NEXT block, up to the same ceiling.
Any other refusal prints Docker's words (the app's failure explanations match
on them) and keeps `say_this_folder_cannot_be_reached`.

**A stopped workspace whose block was taken.** `start_the_existing_workspace`
replaces the bare `docker start` in all three launchers. Refused for a port —
only then — it removes the workspace (plain `docker rm`) and makes it again on
free ports, and says in the console that the next preview will be slower,
about two minutes: the warm copy of the website builder lives in the
workspace's own `/tmp/quartz-builds` and goes with it. Any other refusal stops
the run with Docker's words and a sentence. Before this, `setup.sh` and
`deploy.sh` ended at the bare `docker start` under `set -e` with Docker's
words alone, and `preview.sh` (no `set -e`) carried on to fail at `docker
exec` with nothing a teacher could read. With the stopped-workspace skip in
the first pass, this path is reached when the SECOND pass has taken a stopped
workspace's block, or for workspaces made before #280.

**A preview looks before it starts one (#310).** Colima does NOT refuse a
start onto a port something else holds — `docker start` exits 0 and the
forward silently fails (measured with root's 5900) — so the refusal above
never comes. So when `preview.sh` is about to SERVE (`WORKSPACE_WILL_SERVE`,
which only `preview.sh` sets, and only without `--build-only`) and the engine
is Colima (`the_engine_forwards_from_this_account`), `start_the_existing_workspace`
first reads the workspace's own eight host ports from `docker inspect` and
looks for any of them in the listings. A stopped workspace listens on nothing
— its own forward is gone 0.011 s after the stop returns and back 0.011 s
after a start (5 of 5 each way) — so a listener there is somebody else's,
this account's own programs included. It then asks once more whether the
workspace is RUNNING (another launcher for the same folder started it a
moment ago: the listener is its forward, and it is used as it is), and
otherwise takes the same remake as a refusal: the two ♻️ lines, a plain
`docker rm`, `run_container_with_mount`, and — only once that has
succeeded — the marker
`PLANTOIR_PREVIEW_ADDRESS_HELD: before-start <port> <course>/<section>`,
which the app writes onto the trail as the `preview address held by another
account` event. If `docker rm` is refused and the workspace is not running,
the run stops with `saysWhenAStartIsRefused` — there was no start, so there
are no engine's words to print. `setup.sh` and `deploy.sh` never look: they
never serve, so a squatted forward costs them nothing, and a six o'clock
publish keeps its warm builder rather than pay a two-minute remake with a new
way to fail. The block stays byte-identical in all three launchers because
the look is switched on by that variable, not written in one copy only.

**Never `docker rm -f` in either path.** A failed start proves nothing runs in
that workspace, but two launchers on the same folder (a scheduled publish and
a Preview) can both find it stopped; the second one's `-f` would kill the
workspace the first had just remade, mid-publish — the shape GitHub #94 was
about. Plain `rm` refuses a running workspace, and the start path then uses it
as it is. Every OTHER remake, since #94, looks at what is running first and
removes by id: "Before a workspace is remade" below.

**When all forty are taken.** Exit 1, and
`previewPorts.whenNoBlockIsFree.sentence` word for word, its `{machine}` said
as "Mac" (`specialNames.platformWording.machine`, #410). It names the two
remedies that are true: closing Plantoir's windows for the other folders
(the app stops a folder's workspace when its last window closes, and at quit),
and restarting the Mac (workspaces are made with no restart policy, so after a
restart they come back stopped). Both are true because of the second pass,
which takes a stopped workspace's block when nothing else is free; what is
left after both is ports other apps are listening on. A publish that cannot get a
workspace prints it too, which is why it says "a preview". The trail gets the
existing `preview did not appear` event's second launcher line,
`launcherLineWhenEveryAddressIsTaken` in `contracts/shared-rules.json`, with
the course and section (or the word `setup`). A walk that FOUND a high block
writes nothing: the announced address already carries the port.

**Another account on the same Mac (#310, 2026-09-26).** Found in the #204
rehearsal: two macOS accounts signed in, each with Plantoir. `lsof` run as
the teacher lists only the teacher's own programs, so the second account's
walk saw 8081 as free while the first account's preview held it. Its
`docker run -p 8081…` exited 0; under Colima the forward is this account's
own `ssh`, and XNU refuses a port already bound by another uid, so the forward
failed with a warning in Lima's `ha.stderr.log` (`failed to set up forwarding
tcp port …`, ssh exit 255) and nowhere a launcher reads — `docker port` still
names the port. #234's reach check was then answered by the FIRST account's
forwarder, and the teacher's Preview opened somebody else's site. Measured
with root's screen sharing on 5900 standing in for another account (a
different uid, which is all XNU compares): `docker run -p 5900:8081` → exit
0, `docker port` → `0.0.0.0:5900`, curl to it reaches screen sharing.

Three layers now, each closing a hole the others cannot:

1. **The walk** reads the kernel's list too (above), so another account's
   listener, or root's, is stepped past like this account's own.
2. **Before a preview starts a stopped workspace** it looks at its ports
   (above). The walk cannot see another account's STOPPED workspace (its VM
   is not ours to ask), so two accounts can still both hold 8081 on paper;
   whichever starts second is caught here.
3. **Before `preview.sh` announces the address** it asks whose it is:
   "Before building, preview.sh makes sure the address is this account's
   own", in the `preview.sh` section below.

**Known limits, written down rather than fixed:**

- Another account's STOPPED workspace is invisible by construction, so this
  account can be handed its block while that account is logged out or its
  workspace stopped. That account then pays one remake (about two minutes)
  when it next previews. Documented, not a bug.
- The look before a start, and the look before the announcement, run under
  Colima only (`contracts/app-rules.json` → `previewPorts
  .whenAnotherAccountHasTheAddress.gate`). Docker Desktop refuses a start
  onto a held port itself ("Ports are not available"), which the refusal path
  handles; any other engine was never measured and must not pay a remake on
  a guess. A developer whose shell sets `DOCKER_HOST` to anything outside
  `~/.colima/` (or `$COLIMA_HOME`, for a Colima kept elsewhere) switches both off — `docker context show` then says `default`
  whatever the engine — and the preview says so on the trail (the
  `unchecked` outcome) rather than going quiet. The app never sets it.
- The look before a start can remake a workspace stopped a moment ago
  whose own forward has not gone yet: 0.011 s on the development
  Mac, unmeasured on a teacher's (#225's Mac took 0.10–0.24 s for a listener
  to APPEAR). The cost is one cold preview, never a wrong site.
- The likeliest follow-on on a two-account Mac looks like #225, not like
  this: the other account quits Plantoir while this account's broken
  workspace is still running, so nothing listens on the address at all and
  #234 says "restart your Mac". That remedy works (the forward is made again
  on the next start), but the diagnosis is #225's. Left alone deliberately:
  #234 rejected restarting the builder from a launcher.
- A root-owned or other-account server in the range is still found only by
  the kernel's list; if some future macOS changes `netstat`'s columns, the
  walk silently falls back to `lsof` alone, which is #310 again.
  `scripts/test_port_blocks.py` → `TheRealListings` checks the `netstat`
  half ON ITS OWN on whatever Mac runs the suite (non-empty whenever `lsof`'s
  list is, and holding every port `lsof` lists), so that fallback shows up
  as a red test rather than as a teacher's wrong site.

**What was rejected, and why:**

- **A workspace with no ports for a publish** (Russell's comment on #280: "a
  publish-only folder should not need a port block at all"). Rejected by the
  director on 2026-09-25, reversibly: the workspace is made once per folder
  and serves both, so the next Preview in that folder would have to remake it
  — which, when that was decided, stopped the workspace without asking what
  ran in it, so a scheduled publish of another section in progress would have
  been killed. Since #94 a remake waits for the publish instead, so the cost
  became a routine wait (or a refused preview) rather than a killed publish;
  and it still throws away the warm website builder (109 s cold). It also
  only moves the wall: that folder's next preview meets the same ceiling.
- **A throwaway `docker run --rm` workspace per publish.** A second workspace
  cannot see the first's processes, so a publish could no longer stop a
  preview of the same section before building (`shared-rules.json`, the
  `--stop` cases) — the regression that rule exists for.
- **A per-run image tag in `verify.sh`** (the issue's first idea). The tag is
  one of at least six things concurrent runs share (the image, 78 fixed
  `/tmp/verify_*.log` paths, `$HOME/.plantoir-verify-26:27` and its workspace,
  `$HOME/.plantoir-verify-locked`, the prune fixtures); a per-run tag fixes
  one, breaks `--skip-build`, and makes every document naming
  `quartz-teacher:dev-test` wrong. `verify.sh` takes a LOCK instead
  (`/tmp/plantoir-verify-<uid>.lock`, section 0.2): a second run names the
  holder and exits 1 rather than queueing silently; a lock whose holder is gone
  is taken over; a lock with no holder written yet is held; it is let go on
  every exit, Ctrl-C and hang-up included, and only by its own run.
  `scripts/test_verify_lock.py` proves each.
- **One `lsof` per port** (the old probe) — 9.8 s for forty blocks.
- **A bind probe** (#310's first suggestion). It does see other accounts, even
  with `SO_REUSEADDR`, but it needs an interpreter: `/usr/bin/python3` on a
  Mac without the Command Line Tools is a stub that opens the "install
  developer tools" dialog, and one process per port cost 2.23 s for forty
  blocks. It also answers the wrong question both ways: without
  `SO_REUSEADDR` a port in TIME_WAIT (a preview closed a minute ago) reads as
  taken; with it, a same-account listener on another address reads as free
  (127.0.0.1 beside `*:5000`, measured).
- **A connect probe for the walk** — 0.66 s for 320 ports, sees only what
  answers on 127.0.0.1, and knocks on other people's servers.
- **`netstat` alone** — a future column change would fail open to "nothing
  listening", which is worse than before #310. Keeping `lsof` costs 0.06 s.
- **Reading Lima's `ha.stderr.log`** for the failed forward — the direct
  evidence, but an internal log in a Colima-version-specific place and shape,
  and a Docker Desktop teacher has none.
- **The look before a start in `setup.sh` and `deploy.sh` too** — neither
  serves; the look would give a scheduled publish a two-minute remake and a
  new way to fail for a clash that cannot hurt it.
- **A launcher line under `workspace was in use`** for the #310 remakes (the
  plan's first proposal) — that event is written by the app from its own
  marker and says a remake with nothing running writes nothing; the remakes
  got their own mac-only event instead.
- **No ceiling** — the refusal would be unreachable and untestable, and past
  block 99 the site ports sit on the first block's websockets.

### Every preview address is this Mac's own (GitHub #684)

Found by #667's audit, decided by Russell on 2026-10-31: **localhost only**.
Until v1.9.1 the launchers published `-p <base>-<base+3>:8081-8084` with no
host address, which Docker reads as every interface, so a running preview and
its live-reload connection answered anyone on the same network — and two of
the preview-only packages the audit accepted (serve-handler, ws) carry
denial-of-service advisories. Both `-p` values now start `127.0.0.1:`, in
`create_the_workspace_on_free_ports` inside the PREVIEW PORT BLOCK, so the
three launchers make a workspace the same way and cannot remake it away from
each other. The rule is `contracts/app-rules.json` → `previewPorts.bindsTo`.

**Measured** (2026-11-01, Colima's ssh forwarder, two throwaway workspaces
side by side, the Mac at 192.168.1.124 on Wi-Fi):

| | Published `127.0.0.1:8301…` | Published the old way, `8311…` |
|---|---|---|
| `lsof -nP -iTCP -sTCP:LISTEN` | `ssh 127.0.0.1:8301`, `ssh 127.0.0.1:9301` | `ssh *:8311`, `ssh *:9311` |
| `docker inspect`, `[{{.HostIp}}]` per binding | `[127.0.0.1]` × 8 | `[]` × 8 |
| `docker port … 8081/tcp` | `127.0.0.1:8301` | `0.0.0.0:8311`, `[::]:8311` |
| `curl` to 127.0.0.1 and to localhost, site and websocket | 200 | 200 |
| `curl` to the Mac's network address | refused (exit 7) | **200** |
| `curl` to `[::1]` | refused | refused — nothing ever listened there |

A block another workspace holds is refused in both directions as `Bind for
127.0.0.1:<port> failed: port is already allocated`, which
`it_was_a_port_clash` already reads; `preview.sh`'s announcement keeps the
text after the last colon of `docker port`, so it reads the new answer
unchanged. Nothing a teacher uses connects from anywhere else: the preview
pane opens `http://localhost:<port>/`, Safari is handed `127.0.0.1`, #234's
reach check curls `127.0.0.1`, and the live-reload client is `ws://localhost:`.

**An existing workspace is made again once.** A published address cannot be
changed afterwards, so `setup.sh` and `preview.sh` gained one more remake
reason, after the 9084 check: `every_published_address_is_this_macs_only`
reads every binding through `{{range $p, $b := .HostConfig.PortBindings}}
{{range $b}}[{{.HostIp}}]{{end}}{{end}}` and passes only when the answer is
non-empty and nothing is left once every `[127.0.0.1]` is removed. **The
brackets are the point**: an old workspace's host address is EMPTY, so a
check that every listed word is `127.0.0.1` passes it by finding no words.
The console says `whenItNeedsSettingUpAgain.forThisMacOnly`, and the remake
goes through `remake_the_workspace`, so #94's wait and its "preview … is
still open" refusal apply; the check is stateless, so a refused remake is
simply done by the next preview. **In v1.9.1 this fires on its own almost
never**: the image changed in the same release, so the update's remake comes
first in the chain and already makes the workspace the new way. It is the
safety net for a workspace the image check passed. `verify.sh` 6c2 plants a
workspace whose only fault is open addresses and checks the sentence, the
bindings, the marker and `lsof`.

**Every remake now leaves a trail line, with its reason** (the director's
ruling on #684's plan review): until then only a WAIT before a remake reached
the trail, so the commonest remake — after an update, which makes the next
preview about two minutes slower — left nothing. Each caller passes one word
(`update`, `thisMacOnly`, `buildsOutside`, `addressTaken` …); once the new
workspace exists the launcher prints `PLANTOIR_FOLDER_SET_UP_AGAIN: <reason>
<place>`, and the app writes `folder set up again` from it
(`FolderSetUpAgainReport`, in `ScriptRunner` and `ScheduledDeploy`). A
remake #94 refused prints nothing. The words live in the contract's
`whyWords`; a reason the app does not know writes the line without one.

**Two lines for one remake is deliberate, where #310 already writes one.**
When another account, macOS or something else on the Mac holds a preview
address and the workspace is made again for it (`start_the_existing_workspace`
before a start, or `preview.sh`'s look before the announcement), the trail
gets #310's `preview address held by another account` line AND this one.
They are two facts, not one fact twice: #310's says WHY, and names the
address and who held it; this one says WHAT was done to the folder, in the
same words as every other remake, so a reader looking for "when was this
folder set up again, and why was the next preview slow?" finds every remake
under one event. The plain port-clash remake (a start Docker refused) writes
only this line, since nothing else records it. Skipping the marker where
#310's line exists was rejected: it would make the one event that answers
that question incomplete exactly when an address was taken (#684 review L1).

**What was rejected, and why:**

- **Leaving the preview open on purpose, for an iPad or a phone on the same
  Wi-Fi.** Nobody was found relying on it. If it is ever wanted it needs a
  setting a teacher turns on and a trail line, not a default.
- **Binding Colima's forwarder or Lima's `hostIP` instead.** Colima is shared
  with other projects on this Mac (CLAUDE.md rule 7), and it would not cover
  Docker Desktop.
- **Serving Quartz on 127.0.0.1 inside the workspace.** Docker's forward
  connects to the workspace's own address, so the preview would not answer at
  all — the reason Windows' loopback rewrite is native-only.
- **Remaking in `deploy.sh` too.** It serves nothing, so an open address costs
  it nothing, and a publish at six in the morning keeps its warm builder.
  Measured (#684 review L2): a folder that only ever deploys keeps an old workspace's open forwards —
  lsof shows `ssh … *:<port> (LISTEN)` — but with nothing serving, a request
  from the school network gets an empty reply (curl exit 52) and no page. So
  the port is visible to a scan and gives nothing away; the next setup or
  preview of that folder makes it again on 127.0.0.1.
- **The launcher writing the remake line itself, under `workspace was in
  use`** (the plan's first proposal, as for #310 below): that event's lines
  come from its own marker and say a remake with nothing running writes
  nothing, and a new event written only by a launcher would have no app call
  site (`ActivityTrailWiringTests`). The remakes got their own mac-only event,
  read from a marker like every other.

**Windows** already binds its native preview to `127.0.0.1`
(`windows-app/Vendor/fetch-runtime.ps1`, commit 2d32ca9e5, 2026-08-19, which
rewrites both of Quartz's bind sites in `handlers.js`). Since #730 the rewrite
(`Set-QuartzLoopbackBinds`) requires BOTH sites, each exactly once, and the
runtime fetch refuses, naming the site, when either is missing; until then a
guard that passed on any `127.0.0.1` in the file would have let a respelled
websocket line stay open on every interface unnoticed.
`FetchRuntimeLoopbackGuardTests` pins it, and the listening addresses were
measured on a real preview (`documentation/12-windows-app.md` → "wrangler
4.156.0, a brand-new site's files asked again, and the loopback guard").

### Staying up to date

The image tag is a hash of the folder's build recipe, so staleness is
structural rather than checked-for: an updated recipe (delivered by an app
update refreshing `.toolchain/` — the full recipe folder the app mirrors
into every working folder) means a new tag, a local rebuild on the next
run, and a recreated container. The hash covers only recipe files: the
`find` prunes `.git`, `courses`, `mac-app`, `node_modules`,
`.merged_output`, `.verify-export.*` and `__pycache__`, and skips
`.DS_Store`, `*.pyc` and `*.pyo`, so build outputs never steer the tag (from the
repository root they once did, at the cost of minutes of checksumming per
run). The old pull-and-compare update machinery (`--update-image`, digest
checks, the update prompt) is gone.

#### Compiled Python is not part of the recipe (GitHub #747)

**What was wrong.** A test run by hand in the checkout
(`python3 scripts/test_x.py`) writes `__pycache__/*.pyc` beside the module
it imports. The four recipe folders are folder references in `project.yml`,
which Xcode copies whole, so the cache went into the app bundle, into every
working folder's `.toolchain/`, and into `toolchain_hash`. The 1.9.1 bundle
carried `support/swift/__pycache__/*.pyc`. One stray file gives the same
recipe a new image name, and every Mac builds the image again for nothing.

**Measured (2026-11-11, the #747 plan).**

- The shipped 1.9.3 bundle is clean: its launchers and four folders, and
  `git archive v1.9.3` of the same paths, both hash to `d096a1f5` with the
  same 12,942 files.
- Debug builds were not: of 10 bundles under DerivedData, 4 carried
  `scripts/__pycache__` and 1 carried `support/swift/__pycache__`.
- One `.pyc` planted in each of `scripts/__pycache__` and
  `support/swift/__pycache__` of that 1.9.3 copy moved the main tag
  `d096a1f5` → `061efa9e` and the Swift image tag (`toolchain_hash
  support/swift`) `747b0982` → `e664d791`.
- #746's stamp does not ping-pong on a stray file: it compares against
  `$IMAGE` computed from the same `.toolchain/` at build and at deploy, and
  no host Python runs from `.toolchain/`. The cost was one extra image build
  and one site rebuild per folder.

**What it does now.** Three layers, each enough on its own:

1. **The launchers skip it.** `toolchain_hash` (byte-identical in
   `setup.sh`, `preview.sh` and `deploy.sh`) prunes `__pycache__` and skips
   `*.pyc` and `*.pyo` (Python 2's name; Python 3 never writes one). Anything
   else left in the recipe folders, an editor's swap file for one, is part
   of the hash, as it always has been. A context with none hashes exactly as it did before: measured
   `d096a1f5` on the 1.9.3 copy, before and after, and still `d096a1f5`
   (`747b0982` for `support/swift`) with the strays planted. So the prune
   renames no teacher's image by itself; the release that carries it does,
   because the launcher text is in the context. `verify.sh` takes the Swift
   gate's tag from `preview.sh`'s own function (an `eval` of it), so it
   cannot disagree with the launchers.
2. **The build phase removes it from the bundle.** `write_toolchain_hashes.py`
   ([09 → Comparing without reading (#663)](09-mac-app.md#comparing-without-reading-663-2026-10-24))
   deletes every `__pycache__`, `.pyc` and `.pyo` under the bundle's four
   folders before it fingerprints them, and says how many. It never follows
   a link: a recipe folder in the bundle that is a link fails the build
   (measured on a scratch tree before this rule: the delete followed a
   linked `scripts/` and removed the caches at its target, outside the
   bundle), and a linked folder further down is not descended. Xcode copies
   a folder reference as real folders, so the checkout is never touched.
   Measured on this worktree's Debug build with 20 stray `.pyc` in
   `scripts/__pycache__`: "removed 20 compiled Python files", and the bundle
   held none afterwards.
3. **publish.sh refuses a bundle that still has it.**
   `release/check-no-bytecode.sh` reads the staged copy after the build, in
   every mode, and names each file it finds. A recipe folder that is missing
   or a link, or one `find` cannot read, fails it too, with `find`'s own
   error shown. It should never fire after (2);
   it is the release's own proof.

`verify.sh` step 0.5 also fails when the checkout's `patches/`, `scripts/`,
`support/` or `contracts/` holds bytecode (it looked in `scripts/` only
before). Its own image is built from the working tree, and the
Dockerfile's `COPY support/` and `COPY contracts/` would bake a stray cache
in. Pinned by `scripts/test_toolchain_bytecode.py` (which Windows'
`PythonToolchainTests` runs; its launcher half skips without a bash that
has `shasum`) and `mac-app/release/test_release_signing.py` →
`test_bytecode_in_the_bundle_is_refused`.

**Rejected.**

- *Refusing the build when the checkout has bytecode.* Every hand-run test
  would break the next ⌘B. Stripping the bundle's copy costs nothing.
- *Folder-reference excludes in `project.yml`.* XcodeGen's `excludes` do not
  apply inside a `type: folder` reference.
- *A `.dockerignore`.* A new file in the context (a renamed image), not in
  the app's mirrored root-file list, and the tag is unchanged by it.
- *Hashing with `git ls-files`.* A working folder's `.toolchain/` has no git.

`verify.sh` guards the launchers themselves: among its checks, every
helper function a launcher calls must be defined in that same launcher
file — the three scripts share copied helper blocks, and a helper missing
from one of them is exit 127 at runtime on the one path nobody tested.

<a name="container-runtime-bootstrap"></a>

## 3. Container runtime bootstrap (no Docker Desktop)

Docker Desktop is deliberately not required. The macOS launchers carry an
`ensure_container_runtime` step that runs before the first `docker` command
and removes what used to be a manual step ("open Docker Desktop and wait for
the engine to start"); the Windows launchers have no counterpart, because
there is nothing on Windows for them to start (below).

**Fast path (macOS).** If `docker info` already succeeds — any
working engine, including Docker Desktop or Rancher Desktop if a teacher
happens to have one — the launcher uses it as-is and does nothing else.

**macOS: [Colima](https://github.com/abiosoft/colima).** Colima runs a
lightweight Linux VM with a Docker engine inside, driven entirely from the
command line. The bash launchers:

1. Use whatever is already on the machine OUTSIDE Plantoir's own folder —
   Homebrew installs included — found by `command -v`. Nothing is installed
   over such a tool, one program at a time.
2. Install what is missing — and, since GitHub #312, replace Plantoir's own
   copies when they are of other versions or damaged — into
   `~/Library/Application Support/Plantoir/tools/bin` (buildx into
   `~/.docker/cli-plugins`): Colima `v0.10.3`, Lima `2.2.0`, Docker CLI
   `29.7.2`, buildx `v0.36.1`. **Copied out of the Mac app** when it carries
   them (Apple silicon), **downloaded** otherwise, and every download is
   checked against a pinned SHA-256 for its kind of Mac. **No Homebrew and no
   administrator rights** — a teacher cannot be asked for a password they
   may not have. How, and why: "Where the helper programs come from" below.
3. Start Colima (`--vm-type vz` when the VM is first created, from the app's
   copy of its starting disk when there is one) — sized from the Mac it is running on rather than pinned.
   `_colima_cpus` takes half the cores (floor 2, cap 6) and
   `_colima_memory_gb` a third of the RAM (floor 4 GB, cap 12 GB), so an 8 GB
   laptop gets exactly the old 2 CPU / 4 GB default and a 48 GB desktop gets
   6 CPUs and 12 GB. Deliberately not the whole machine: the teacher is using
   it while a site builds.
   What it prints differs by path: a VM being created for the first time
   prints "🚀 First start: setting up your website builder…" (before GitHub
   #263, "building the virtual machine…" with its disk image), an existing one
   "▶️  Starting the website builder…" (before 2026-09-23, "Starting Colima…";
   GitHub #228). The downloads in step 2 print "📦 Downloading what your
   website builder needs (N of 4)…", where N is the TOOL's fixed number —
   Lima 1, Colima 2, the Docker CLI 3, buildx 4 — not a running count, so a
   Mac missing only buildx reads "(4 of 4)"; it said "Getting the container
   runtime…" and the like until #263. The app's `ScriptRunner.friendlyPhase` labels only the SECOND
   "Starting up (first time can take a few minutes)…", so that label shows on
   exactly the start that is not the first. Known and left alone: it is shown
   only when a runner has no milestones, which no launcher run lacks.
4. Poll `docker info` for at least a minute — 30 tries, two seconds apart,
   each try also waiting for `docker info` itself ("⏳ Waiting for the website
   builder to be ready…" — `friendlyPhase`'s "Starting up…" marker, which
   moved with the text in #263). If the VM claims to be running but
   the daemon never answers (a known Colima state after the Mac sleeps or
   shuts down uncleanly, where a plain `colima start` no-ops), force a clean
   `colima stop --force && colima start` cycle ("🔁 The website builder isn't
   answering yet — restarting it…") and wait at least two minutes more (60 tries) before
   giving up with "❌ The website builder did not start." and "Restart this
   Mac, then try again." The by-hand recovery a developer would use —
   `colima stop --force && colima start`, then re-run the launcher — is a
   COMMENT beside that line since #263, not output: a teacher cannot act on a
   `colima` command, and a restart is what cleared the wedged builder in
   GitHub #225.

   **Two endings the app reads word for word (#969).** "The website builder
   did not start." and "This Mac can't run the website builder." are the
   first lines of the two ways this ends badly, and `BuilderTrouble.swift`
   turns them into the panel a teacher sees, for a preview, a deploy, a new
   course and the example course alike. The second is asked BEFORE anything is
   downloaded or started, and after the check for a builder that already
   answers: `sysctl -n kern.hv_support` is 0 inside most virtual machines,
   where no builder can ever start (measured in a macOS 26.6.2 guest; until
   #969 that took two and a half minutes to fail). No answer counts as yes.
   And a refused start of a builder that already exists no longer ends the run:
   under `set -e` it stopped `setup.sh` and `deploy.sh` on the spot, at
   Colima's own `FATA` line, with neither the restart nor the sentence.
   A course being made is never half there afterwards: setup works in a
   staged folder that the app takes away, so the panel says it was not added,
   and to add it again after the restart. The words are
   `contracts/app-rules.json` → `builderTrouble`.

   Every line this step and steps 2–3 print — the whole block from its
   `# >>> FIRST-RUN BLOCK >>>` line to the bare `ensure_container_runtime`
   call, byte-identical in `setup.sh`, `preview.sh` and `deploy.sh` (it began
   at `_download()` until #312 moved the start up to take in the pinned
   versions and checksums) — is pinned by
   `AppRulesContractTests.testTheFirstRunLinesNameNoMachinery`: no Colima,
   Lima, Docker, buildx, container, image, script or toolchain on a printed
   line, and the three copies still identical. The one exemption is an `echo`
   of a `PLANTOIR_` line, which the app reads and keeps out of the console.
   The rest of each launcher still names the machinery in places; that is its
   own follow-up issue.

### Where the helper programs come from (GitHub #312)

**What a first run cost before.** Measured 2026-09-26 on an M4 Pro (~320
Mbit/s): Lima 37.6 MB, Colima 15.7 MB, the Docker CLI 18.9 MB and buildx 62.5
MB (135 MB), then Colima's Ubuntu disk image, 332 MB, then about 390 MB while
the website builder's image was built (88 s and 137 s on two cold runs) —
**about 857 MB**, while the launcher said "About 600 MB is downloaded once".
Estimated for a school connection: about 7 minutes at 25 Mbit/s, 14 at 10.
Russell's own fresh-account run took "nearly five minutes" on gigabit.

**What the app carries.** `Plantoir.app/Contents/Resources/helpers`, Apple
silicon only, put there by `mac-app/Vendor/fetch-helpers.sh`:
`bin/{colima,limactl,lima,docker}`, `cli-plugins/docker-buildx`,
`share/lima/{lima-guestagent.Linux-aarch64.gz,templates}`,
`vm/ubuntu-24.04-minimal-cloudimg-arm64-docker.raw.gz` (the upstream bytes,
never recompressed) and a `MANIFEST` (`arch`, the pins line, `image`, and a
SHA-256 for every file but the disk). The app says where through
`PLANTOIR_BUNDLED_HELPERS`, set by `HelperPrograms.environment` only when the
folder exists — so every run the app starts carries it, the MCP server's and
the publishes launchd starts THROUGH Plantoir included. A launcher typed at
the command line has no such variable and downloads, as before.

**Installed into the tools folder, never run from the app.** Rejected, for
three reasons: `HelperPrograms`, the quit path (#220), the MCP server and
every scheduled-publish script already look in `tools/bin`, and the app can be
moved, translocated or renamed; limactl's host agent runs for the life of the
virtual machine, and a Sparkle update would swap the app out from under it;
and anything written inside the app turns every Sparkle delta into a full
download. Nothing in #312 writes inside the app, and
`scripts/test_helper_bootstrap.py` checks the app's copy is byte-for-byte
unchanged after every case. Copies are made with `cp -c` (APFS clones;
0.04 s here, and a plain copy across volumes), the browser's
`com.apple.quarantine` mark is removed from the COPIES, the copies are checked
against the MANIFEST in a staging folder inside the tools folder, and each
file is then moved into place with one rename, so a program that is running
keeps the copy it started with. The whole install is about two seconds, most
of it two SHA-256 passes over 135 MB.

**The install stamp, `tools/.installed`,** records the pins line (the four
versions and the disk's SHA-512), where EACH program came from (`source
<program> <bundled|downloaded>`, per program, because one install can replace
one program and leave the rest as an earlier install set them up), and the
SHA-256 of each program as installed. It is read as three separate questions, and only
for Plantoir's own copies:

- **different** — the stamp's pins are not this launcher's. Replaced, from the
  app or by downloading. Before #312 presence was the only test, so a pin bump
  never reached a Mac that already had tools; now it does.
- **damaged** — a program no longer hashes to what was installed. Only that
  program is replaced. A program of Plantoir's that the stamp has NO line for
  is unrecorded, below, not damaged: nothing says what it was.
- **unrecorded** — no stamp at all, which is every Mac set up before #312.
  Replaced from the app when the app carries a usable copy (so the installed
  base moves onto the signed copies at its next slow start), and otherwise
  LEFT EXACTLY AS IT IS — today's rule. Rejected: treating a missing stamp as
  "different" everywhere, which would re-download 135 MB on every such Mac
  run from Terminal or on an Intel Mac, and stop one behind a download filter.

**Compared on the pins line, never on the app's hashes.** Every release signs
the programs again, so their bytes change while their versions do not; a stamp
compared with the MANIFEST's per-file hashes would reinstall after every
update and tell the trail the programs were "older" when only their
signatures had changed (plan review H1).

**The app's copy is used only when** `arch` in its MANIFEST is this Mac's, its
pins line is the launcher's own — an app built after a pin bump but before a
re-fetch carries old programs whose MANIFEST agrees with them, and would
otherwise be installed and stamped as current — and the files asked for still
hash to it. Otherwise the reason (`none-in-app`, `other-arch`,
`bundle-check-failed`) goes into the trail line, because a silent fallback to
a 135 MB download is the failure that reports success.

**Downloads are checked** against eight pinned SHA-256s, one per file per kind
of Mac (`LIMA_SHA256_ARM64`, `…_X86_64`, and the same for Colima, the Docker
CLI and buildx). Nothing was checked before #312. A mismatch deletes the file
and is reported as a failed download. With only the Apple-silicon set pinned,
every Intel first run would have been refused (plan review H2). A download
that fails while only REPLACING copies that work is not fatal: "Carrying on
with what is already on this Mac." — the stamp stays as it was, so the next
start tries again.

**buildx sits outside the stamp.** It lives in `~/.docker/cli-plugins`, which
Docker Desktop and Homebrew share: it is installed only when `docker buildx
version` fails, from the app first, and a link there is never replaced,
because it is Docker Desktop's.

**The first start.** With the app's disk, `colima start --cpu … --memory …
--vm-type vz --disk-image <app>/…/vm/<image>`: 22–27 s in four of five fresh
starts measured, nothing downloaded, nothing written to
`~/Library/Caches/{colima,lima}` (a path with a space in it measured fine).
Colima checks the file's SHA-512 against the list compiled into it, so a
damaged copy is refused in about a second ("hash failure: SHA512 checksum
mismatch"), leaving `~/.colima/default` behind; ANY failure is then retried
once with the same size and no disk, which downloads it as before and heals
the refused case (measured: the persisted `diskImage` goes back to ""). The
path Colima remembers is never read again — a restart and a resize with the
file moved away both worked — so the app can move afterwards. Rejected:
seeding `~/Library/Caches/colima/caches/<sha256 of the URL>` (Colima's private
layout; `--disk-image` is the documented flag and brings the check with it),
and copying the disk into Application Support (needed exactly once).

**When both starts fail.** The launcher falls through to its wait and
restart, as a failed start of an existing builder does. If nothing survived
the two failures, that restart creates the virtual machine, so it passes
Plantoir's own size then, never a bare `colima start`, which would create one
at Colima's default (implementation review L2; a first-start case). An archive
that unpacks without a file its program needs is refused before anything is
moved into place ("❌ Could not set up what your website builder needs."), and
`check-signatures.sh` refuses an app whose helpers lack any of the five
program files or carry other versions than `setup.sh` pins (L1, L3).

**One start in five took 255 s instead of about 25**, two ssh waits of exactly
two minutes each, while this was measured. Not reproduced with the same
binaries; the hardened runtime was tested as a cause and not shown to be one
(a re-signed limactl and colima with a new identity started in 21 s). It is
recorded as unexplained. The "website builder created" trail line carries the
seconds from every teacher's Mac, which is how its frequency in the field
will be known.

**Two lines for the app.** `PLANTOIR_HELPERS_INSTALLED: <bundled|downloaded>
<missing|different|damaged|unrecorded> <which> <versions> [<why not the app's
copy>]` and `PLANTOIR_BUILDER_CREATED: <seeded|downloaded|seed-refused-then-downloaded|seed-failed-then-downloaded> <seconds>`
become the trail events "helper programs installed" and "website builder
created" (`contracts/shared-rules.json`; `HelperBootstrapReport`), read by
`ScriptRunner` and by a scheduled publish's log, and kept out of the console.
A third, `PLANTOIR_BUILDER_BUILT: <seconds>` (#836), is printed after the
website builder was built; only a scheduled run reads it, from its own log.

**What a teacher reads.** "📦 Getting what your website builder needs ready…"
when copying; the download lines as before; after the unchanged first-start
line, "This takes about a minute." or "About 350 MB is downloaded once; this
can take several minutes." (the Intel disk is 358 MB); and "🧱 Building your
website builder — the first time downloads about 750 MB and takes a few
minutes…" only when no website builder has been built on this Mac before — a
rebuild after an update keeps the older line, because most of those bytes are
already cached (plan review M6). The words are pinned in
`contracts/app-rules.json` → `helperBootstrap.printed`.

**Rehearsed, 2026-09-26, on the signed and notarized rehearsal build** (M4
Pro; the launchers' own code run with `HOME` pointed at a throwaway folder in
Russell's home, so the tools folder, `~/.colima` and the virtual machine were
new and his own were never touched; the DMG marked by a browser first):

| Stage | Before #312 (v1.3.1's code, same Mac) | With the app's copy |
|---|---|---|
| Helper programs | 4 downloads, ~4 s here | copied, checked, stamped: **2 s** — no quarantine on the copies |
| Virtual machine created | disk downloaded, ~25 s | from the app's disk: **22 s** (`PLANTOIR_BUILDER_CREATED: seeded 22`) |
| Website builder's image | — | **63 s**, 440,803,331 bytes into the VM |
| Colima's and Lima's download caches | filled | never created |

The installed base, rehearsed the same way (R-G): a home set up by v1.3.1's
own launcher code (tools downloaded, unstamped, the virtual machine made by
upstream's ad-hoc limactl), then the #312 app's next start: "bundled
unrecorded colima,limactl,docker" in **1 s**, and the EXISTING virtual machine
started with the Developer ID, hardened-runtime limactl in 15 s. After an
update to a second signed build (every program's bytes different, same pins),
the next start installed nothing and left the stamp untouched.

**What is still downloaded on a first run:** the website builder's image
build, about 390 MB from Docker Hub, the Debian and nodesource mirrors, npm
and GitHub (the Quartz clone). It is now the largest stage by far; trimming it
is its own follow-up.

The rule, its cases and what was rejected are in `contracts/app-rules.json` →
`helperBootstrap` (21 install cases and 7 first-start cases, mac-only), run
for real — every case under `set -euo pipefail` and without it — by
`scripts/test_helper_bootstrap.py`, which skips on anything that is not a Mac.

One consequence worth knowing: Colima's VM mounts the teacher's home
directory by default, so the working folder containing `courses/` must live
somewhere under `$HOME` (Desktop and Documents both qualify) for the bind
mount to work.

**Colima is treated as shared infrastructure.** Other Colima-based
toolchains (for example, a local Supabase development stack) may be using
the same VM on the same machine, so the launchers are deliberately polite
about it: a running engine is always used as-is, the scripts *start* Colima
when needed but never shut it down, and the only disruptive action — the
force-restart in step 4 — happens exclusively when the Docker daemon is
already dead, i.e. when no Colima-based tool is functional anyway
(containers with restart policies come back automatically afterwards).
Until GitHub #263 the launchers PRINTED that last point — "(Colima is shared
by any other Colima-based toolchains on this Mac; their containers restart
automatically afterwards if configured to.)" — beside the restart. It is a
comment now, and that is a trade-off, not a free improvement: the one reader
the printed note served was a DEVELOPER at the command line whose other
Colima containers (a Supabase stack, say) the force-cycle was about to take
down, and a comment is invisible at run time. It went because the console
is read by teachers, who have nothing else using Colima and for whom every
word of it was machinery (`CLAUDE.md` rule 1). Do not restore it as output
without a way to print it only to a developer.

Whichever toolchain creates the VM first determines its CPU/RAM size, so the
launchers may find a VM somebody else built. `_colima_growth_flags` handles
that under two rules: it only ever asks for MORE (a VM another toolchain
sized up keeps its size — we never shrink somebody else's), and it only does
so on a start of a STOPPED VM, because resizing recreates the VM and would
take down containers other tools are using. A VM that is already big enough
is left completely alone. A teacher who wants a different size still sets it
by hand with `colima stop && colima start --cpu N --memory M`, and the
launchers will respect anything at or above their own figure.

**The APP does stop it, and a reader will take the paragraph above for the
whole product if this is not said beside it.** The launchers never shut Colima
down as an ORDINARY act — the force-restart above is the exception, and it
fires only when the daemon is already dead. Plantoir's quit path stops it as an
ordinary act, under four conditions at once — `colima` can
be found, the socket Colima owns is there, asking THAT socket what is running
SUCCEEDED and came back empty, and no launcher for any folder is running on the
host. An empty answer that came from a FAILED question does not count, which is
the part the old check got wrong: `DOCKER_CONTEXT=default docker ps -q` exits 1
and prints nothing, and so does a daemon that did not answer. Until 2026-09-19
none of this ever ran on a teacher's Mac at all — the quit path looked for
`docker` and `colima` without saying where, and they are not on any shell's
PATH there. The whole rule, what it refuses to do and what was rejected is in
[`documentation/09-mac-app.md`](09-mac-app.md) → "Quitting: what it frees, what
it refuses to free, and why"; the standing prohibition it implements is
`CLAUDE.md` rule 7.

**Windows: nothing to bootstrap.** Since 2026-08-19 (`GUI-IMPROVEMENTS.md`
row 290) the `.ps1` launchers run no container: each has a "Native toolchain
(no container)" block that points the `PLANTOIR_*` variables at the runtime
the app ships — Node, Python, Quartz and wrangler, found through
`$env:PLANTOIR_RUNTIME` or else `%LOCALAPPDATA%\Programs\Plantoir\runtime`,
and only if it holds a `manifest.json` — and runs `scripts/*.py` with that
runtime's own `python.exe`. A copy without it prints "This copy of Plantoir is
missing its website builder. Reinstall Plantoir, then try again." and exits 1.
`$WORKDIR_ID` survives only to name the build folder
(`%LOCALAPPDATA%\Plantoir\builds\<id>`).

This section used to describe a WSL2 bootstrap — a `wsl` probe, `apt-get
install docker.io` inside the distribution, a PowerShell `docker` function
forwarding every call through `wsl -e docker`, and `wslpath` translation of
mount paths. All of it went with the container path; if you meet it in
`PRESENTATION.md` or an old log row, it is history. How the native runtime is
built, pinned and shipped:
[12 → Nothing here runs in a container](12-windows-app.md#nothing-here-runs-in-a-container).

### One launcher at a time gets the builder ready (bundle B)

Since the Mac app began getting the website builder ready in the BACKGROUND
at first launch ([09 → Getting the builder ready in the background](09-mac-app.md)),
a teacher who clicks Create or Preview while that is still going is a
launcher arriving mid-build — and two launchers starting one virtual machine,
or building one recipe, at once is never useful: two first starts fight over
the machine, and two builds download the same ~340 MB twice. So the rule is
in the launchers, not the app, and a teacher at the command line gets it too.

**The GETTING-READY TURN BLOCK**, identical in `setup.sh`, `preview.sh` and
`deploy.sh` just before the FIRST-RUN BLOCK, cut out by its markers and run
for real by `scripts/test_getting_ready_turn.py`:

- **The turn is a folder**, `~/Library/Application Support/Plantoir/getting-ready.turn`,
  because `mkdir` makes it or fails atomically. Inside it is the holder's
  process id.
- **Taken before the builder is started** (`take_the_ready_turn`, the block's
  last line) and **handed back as soon as the image is ready** —
  `give_back_the_ready_turn` straight after `build_image_if_missing` in
  `setup.sh` and `preview.sh`. `deploy.sh` hands it back straight after
  starting the builder and takes it again only inside `ensure_image_present`,
  when it must BUILD to make a workspace — asking again once it has the turn,
  since the holder may have just built that very image. It is never held
  through a site build or a publish. An EXIT trap hands it back on any exit.
- **Waiting.** A launcher that finds the turn held waits, and after a couple
  of seconds says so, once: "⏳ Building your website builder — this Mac is
  already getting it ready, so this waits for that to finish…"
  (`builderWarmUp.wording.waitingLine`). It carries the words the app's
  progress bar matches, so a waiting Create or Preview shows "Building your
  website builder…". When the turn is handed back, it takes it, finds the
  image ready ("✅ Website builder is ready."), and builds nothing.
- **Abandoned turns are taken over**: a holder whose process is not running
  (killed, or a Mac restarted mid-build); a holder whose id now belongs to a
  process that STARTED AFTER the turn was taken (`ps -o etime=` against the
  turn's age — the id was reused by something else, which would otherwise be
  waited on for as long as it lives, a scheduled publish included; review N1);
  a turn older than a ceiling (two hours, `READY_TURN_CEILING`); or a turn
  with no id written after a minute. Before removing one it checks the id is still the one it judged
  gone, so two launchers taking over at once cannot remove a turn a third has
  just taken. (A narrower race remains — the cost of losing it is two builds,
  which is what happened before the turn existed.)

**`setup.sh --builder-tag`** prints `BUILDER_TAG=<name>` — the image name the
recipe's hash gives — and starts nothing; the app asks it at launch to know
whether the builder it got ready is still this recipe's.

**`setup.sh --typeset-pdf FOLDER FILE`** and **`--picture-of-page FOLDER FILE
PAGE`** (#1254) are what the app runs for an outside assistant's `typeset_pdf`
and `picture_of_pdf_page`. Each gets the website builder ready as
`--prepare-builder` does, so neither makes a courses folder nor looks at this
folder's workspace, and then does its one thing (the MATERIALS BLOCK). The
folder is outside the working folder, and a workspace's mounts are fixed when
it is made, so the file gets a container of its own from the same image, as the
Swift programs do: with no network, the folder read-only, gone when it ends. A
running preview is never restarted. The PDF comes out on standard output and
the launcher puts it in place whole, so a failure leaves the PDF that was there.
REJECTED: adding the folder to the workspace's mounts (the workspace would be
made again, ending a running preview and its warm copy of the builder). What a
builder can reach is the home folder only, as for a working folder, and the
launcher says so. The container has 2 GB of memory and 256 programs at most, so
a page that runs away takes nothing from a running preview, and a time limit
ends it even when Plantoir has quit. An end with no reason is said as that.
Each line for the assistant begins `PLANTOIR_MATERIALS:`.

**`setup.sh --prepare-builder`** is the mode the app runs in the background:
the tool bootstrap, the builder's start and `build_image_if_missing`, then
`BUILDER_READY=<image>` and exit 0 — no `courses/` folder (the folders
section is skipped), no workspace, no builds folder. The app runs it from its
own folder holding only that launcher and a mirror of the recipe, so the
image tag — a hash of the recipe — is the one every working folder looks for.

Cases: `contracts/app-rules.json` → `builderWarmUp.turn.cases` (7) and
`.sequences.cases` (2). Mac only, permanently (`builderWarmUp.appliesOn`):
Windows carries its runtime and builds natively, with no builder to get ready.

### Which app macOS asks about when it protects the Desktop

**Met on a second Mac running v1.2.0, 2026-09-19** ([issue
#226](https://github.com/russellgordon/plantoir/issues/226)): macOS asked to
let **iTerm** read files on the Desktop, where the working folder was. Nothing
on that Mac was misconfigured. The label is the literal truth about who
started the virtual machine, and the paragraph above about the working folder
living under `$HOME` is why the virtual machine touches those files at all.

**The mechanism.** macOS decides a Desktop / Documents / Downloads prompt by
the code identity of the **responsible process** of whoever makes the syscall,
not by the process itself. Responsibility is fixed at spawn:

| How the process started | Responsible process | Who the prompt names |
|---|---|---|
| LaunchServices (`open`, the Dock, Finder) | itself | that app |
| launchd (a login item, `brew services`) | itself | that binary |
| spawned by anything else | **inherited from the parent** | the parent's responsible app |
| …and that responsible process later exits | **itself** | that binary, by its path |

It lands on the virtual machine's host process because, with `vmType: vz` and
`mountType: virtiofs`, there is no separate file server to blame: the VM runs
*inside* `limactl hostagent` through Virtualization.framework and the host side
of the share is served from that same process. Measured on the development
Mac: `~/.colima/_lima/colima/ha.pid` and `vz.pid` hold the **same** number. So
every file a build reads or writes in the working folder is read by that one
process, and macOS attributes all of it to whoever started it.

**Measured 2026-09-19, macOS 26.6 (Darwin 25.6.0)** — twice, independently,
with `responsibility_get_pid_responsible_for_pid` and throwaway
background-only apps:

- The development Mac's hostagent (`/opt/homebrew/bin/limactl`, **PPID 1**)
  answers *responsible pid 4498* — `/Applications/iTerm.app`. Being
  daemonised and reparented to launchd did **not** break the attribution.
- A test app → `/bin/bash launcher.sh` → `nohup sleep 900 &` — the same
  two-hop, reparented shape as Plantoir → `preview.sh` → hostagent — keeps the
  **app** as the responsible process of the daemonised grandchild.
- When that app exits, the orphan becomes its **own** responsible process.
- **Relaunching does not re-adopt it.** A second instance of the same binary
  with the same bundle identifier owns its own new descendants; the old orphan
  stays itself. Once orphaned, orphaned for that VM's lifetime.

So: a virtual machine Plantoir started carries Plantoir's name — **but only
while that Plantoir is running.** Afterwards the hostagent answers for itself,
and TCC stores a non-bundled client by absolute path rather than by bundle
identifier (measured: `client_type` 1, e.g. `/usr/bin/osascript`), so the name
in play becomes `…/Application Support/Plantoir/tools/bin/limactl` — meaningless
to a teacher, and tied to a path a tool-version bump rewrites.

**How [#220](https://github.com/russellgordon/plantoir/issues/220) changes the
picture.** Until that work, Plantoir's quit path could not stop the virtual
machine on a teacher's Mac at all, which made the orphaned state above every
teacher's normal state from the second launch onward rather than a developer's
edge case. #220 is what fixes it, and it landed as its own piece; its rule, the
conditions it refuses under and what it rejected are in
[`documentation/09-mac-app.md`](09-mac-app.md) → "Quitting: what it frees, what
it refuses to free, and why", and are deliberately not restated here.

**What this piece does about it: the four sentences.** The app declared no
`NS…UsageDescription` at all, so its own prompt — the one a teacher is
genuinely meant to see, raised when Plantoir writes `.toolchain/` and the
launchers into the folder the moment it is chosen — carried macOS's bare
default and not one word from us. `mac-app/project.yml` now carries
`NSDesktopFolderUsageDescription`, `NSDocumentsFolderUsageDescription`,
`NSDownloadsFolderUsageDescription` and `NSFileProviderDomainUsageDescription`,
all four with the same sentence: a teacher only ever sees one of them, and four
near-identical strings drift apart. The file-provider key is not decoration —
it is the TCC service for iCloud Drive, Dropbox, OneDrive and Google Drive
folders, which the app explicitly supports rather than refuses ("Use This
Folder Anyway"). **This does not fix the iTerm label and must not be sold as
doing so**; it fixes the prompt that does carry Plantoir's name.

`PrivacyUsageStringsTests` pins the keys, their emptiness and rule 1 against
the built bundle — which, because the tracked `QuartzTeachers/Info.plist` is
the build's input, also catches a `project.yml` edit made without re-running
`xcodegen generate`. It proves **plist content only**.

**Removable and network volumes were considered and rejected.** Since #290 the
app refuses a working folder outside `$HOME` when it is chosen or reopened,
before writing a byte into it ([09](09-mac-app.md) → "A working folder the
website builder cannot reach"), so `NSRemovableVolumesUsageDescription` and
`NSNetworkVolumesUsageDescription` are reached now only while such a folder is
being CHECKED — a remembered one being looked at on launch, a chosen one being
asked its spelling — and whether either look raises the prompt is unmeasured.
They are still wrong, for two reasons now rather than one: the sentence promises a class
website, and a folder on an external drive is the one place that cannot produce
one — the virtual machine is given only the home folder, so the workspace is
refused outright with the sentence in `contracts/app-rules.json` →
`failureExplanations` (§4 below). A prompt that promises what the next screen
refuses is worse than a bare prompt. Revisit only if such a folder ever becomes
buildable.

**The pin, and why it matters.** This is *Lima's* behaviour, not a macOS
guarantee — a parent may disclaim responsibility for a child at spawn, and some
do: `/usr/bin/osascript` and the `claude` CLI hold their own path-keyed TCC
rows on the development Mac despite normally being spawned by apps. What is
measured above is Lima `2.2.0` with Colima `v0.10.3`, the versions pinned in
`setup.sh`. **Re-measure on a bump**, or this section quietly becomes false.

**What stays UNMEASURED**, and should not be written down as if it were not:

1. **What the sheet actually renders**, with a usage string and without one, on
   macOS 26. Measuring it means making a real prompt appear and leaving a TCC
   row behind for a throwaway bundle identifier.
2. **Whether a self-responsible, non-bundled helper prompts under its own name
   or is silently refused.** This decides how bad the orphaned state is: a
   confusing dialog naming `limactl` is survivable, an unexplained "Operation
   not permitted" from inside the build is the worse product outcome.
3. **Whether `tccd` re-evaluates responsibility** for a long-lived process
   whose responsible process died mid-life, or serves a cached answer for that
   pid. If it caches, the symptom appears only after the VM restarts.
4. **Whether the folder picker alone carries enough user intent** to grant the
   folder without any prompt for a non-sandboxed app.

**Rejected — a Plantoir-owned VM profile (`colima -p plantoir`).** Colima
0.10.3 does support it, so it is possible; it is still wrong on four counts.

1. **It does not buy the name it is bought for.** Per the measurements above, a
   private VM carries Plantoir's name only until the first quit; after that the
   prompt names `limactl` by path. It trades "iTerm" for something no better.
2. **It costs every teacher who already has an engine a second VM** — a second
   disk image, a second RAM reservation, and a full rebuild of
   `teaching-quartz` inside it (132 s of a cold setup, measured on the second
   Mac).
3. **It contradicts rule 7's politeness about a shared VM**, doubling a
   machine's container overhead to avoid a prompt.
4. **It is a three-launcher, two-platform change**: `--profile` on every colima
   call, `--context` on every docker call, `_colima_growth_flags`, the quit
   path's emptiness check, `verify.sh`.

And the argument for it that is only half true, written down so it is not made
again: "riding on somebody else's virtual machine caused this". A per-session
VM helps against a *stale* foreign VM only if quitting stops it — fix the quit
path (#220) and a teacher's own VM is fresh daily; leave it broken and a
Plantoir-owned profile rots exactly the same way, because uptime accumulates
either way. **Revival trigger**: a *teacher*, not a developer, reporting a
prompt that names something other than Plantoir, or a teacher's preview failing
against an engine Plantoir did not start.

**Rejected — telling the teacher in the interface that something else was
already running the builder.** Rule 1 forbids naming the machinery, and the
plain-words version ("something else on this Mac is already running the part
that builds your websites") is frightening and actionable by nobody.

**Rejected — steering new working folders away from the Desktop.**
`WorkspacePickerView` suggests the Desktop today, and that is right: the
Desktop is where a teacher can *see* their folder. `~/Documents` is protected
by the same machinery, and a folder a teacher will never find in Finder without
being taught where it is trades discoverability for one Allow click. The
picker's wording stays exactly as it is.

**One caution for anyone reproducing this.** The confirming experiment — turn a
terminal's Desktop access off in System Settings, start the engine from
Plantoir instead, and watch whose name the next prompt carries — is safe on a
machine where no work lives on the Desktop. **It must not be run on the
development Mac**, where this repository sits at
`~/Desktop/folders-that-must-exist/plantoir`: revoking the terminal's Desktop
access cuts every session's access to the checkout. And never `tccutil reset`
anything — it clears grants for every app at once, with no undo. Toggling one
app's row in System Settings is reversible and is enough.

**Nothing here is owed to Windows.** There is no TCC: Windows does not ask
before a program reads a folder the user owns. The nearest thing, Defender's
Controlled Folder Access, is off by default and *blocks* rather than prompts,
so there is no sentence to mirror and no key to add — know the mechanism,
implement nothing.

## 4. Mount-aware container lifecycle

This is the most subtle part of the launchers. Each working folder has its
own long-lived container (see "One container per working folder" above),
started as:

```bash
docker run -dit --name "teaching-quartz-${WORKDIR_ID}" \
    --mount "$(bind_mount_argument "$HOST_COURSES" /teaching/courses)" \
    --mount "$(bind_mount_argument "$BUILD_ROOT" "$BUILD_ROOT")" \
    -p "127.0.0.1:${base}-$((base + 3)):8081-8084" \
    -p "127.0.0.1:$((base + 1000))-$((base + 1003)):9081-9084" \
    "$IMAGE" tail -f /dev/null
```

Every address is published on `127.0.0.1` only, since GitHub #684 — see
"Every preview address is this Mac's own" above.

where `WORKDIR_ID` is the folder hash and `base` the walked port block. Since
#280 this is made in ONE place, `create_the_workspace_on_free_ports` in the
PREVIEW PORT BLOCK the three launchers share, so the mounts and ports cannot
drift apart; a refusal naming a taken port walks on to the next block (see
"How a folder finds its ports, and when it cannot" above), and any other
prints Docker's words and `say_this_folder_cannot_be_reached`. **Why
`--mount` and not `-v`** has its own section below; the short version is that
`-v` cannot name a folder called "Comm Tech 26:27" at all.

**The launcher's refusal is broader than the app's matcher, knowingly.** The
refusal branch speaks for any failure to create the workspace other than a
taken port (which, since #280, walks on instead), while the app's explanation
(`contracts/app-rules.json` → `failureExplanations`) matches only
`bind source path does not exist`. Measured 2026-09-19: an address already
in use and a name already taken also end in exit 125 with the folder safely
inside the home folder, and a command-line user then reads advice about the
home folder that is not their trouble. (The address-in-use half is no longer
reached: since #280 it walks on to the next block.) Accepted for now because both are
transient — the free-address probe sees the virtual machine's forwarder
0.11 s after `docker run` returns, so the window is about 0.2 s — and "then
try again" is the right next step for them; narrowing the launcher's
sentence to the daemon's text is tracked as its own issue.

Each launcher inspects the existing container before using it, and remakes
it for any of these reasons. **They are not the same in all three**, and this
section said "every launcher" until #94 counted them (2026-09-25):

| Reason to remake | `setup.sh` | `preview.sh` | `deploy.sh` |
|---|---|---|---|
| No `/teaching/courses` mount at all | yes | yes | yes |
| Mounted from a different host folder (a moved folder keeps its old name with a stale mount) | yes | yes | yes |
| No builds mount (`buildOutputLocation` — every container made before built sites moved out) | yes | yes | yes |
| Running a different image than the recipe resolves (a container keeps the version it was made from) | yes | yes | **no** |
| Missing the 9081–9084 live-reload ports (published ports cannot be added later) | yes | yes | **no** |
| Its addresses published on every interface rather than on 127.0.0.1 (#684; made before it) | yes | yes | **no** |
| `courses/` was created by this very run | yes | — | — |
| Mount correct but not writable (a probe file made and deleted inside; macOS permission/ACL oddities after a move or restore) — while running, and again after starting | yes | **no** | yes |
| The connection has gone stale (`getent hosts` of the destination fails; not for a folder publish) — while running, and again after starting | — | — | yes |

That is **twenty-two places** (9 + 6 + 7; #684 added one each to `setup.sh`
and `preview.sh`), plus the three that retired the old shared
`teaching-quartz` workspace, `preview.sh`'s #310 remake of an address another
account held, and `start_the_existing_workspace`'s two remakes onto free
addresses. Every one of them now passes its reason to `remake_the_workspace`
as one word, and the launcher prints `PLANTOIR_FOLDER_SET_UP_AGAIN: <reason>
<place>` once the new workspace exists, which the app writes onto the trail
as `folder set up again` (#684, `contracts/shared-rules.json`). `deploy.sh`
never checks the image or the live-reload ports: a publish runs
in whatever workspace the last preview or build left, and the next preview
remakes it. That is an inconsistency, not
a decision — written down here rather than fixed by #94, which is about what
a remake may END, not about when one is due. **It cost 1.9.1 its stylesheet
changes (#746):** a deploy after the update ran in the 1.9.0 workspace. Since
v1.9.2 `deploy.sh` still has no image check of its own, but before it deploys
it compares the site's `.built-with-toolchain` stamp with its `$IMAGE` and runs
`preview.sh --build-only` when they differ, which remakes the workspace for the
`update` reason above; every workspace is made with `-e
PLANTOIR_TOOLCHAIN_ID=$IMAGE` (the PREVIEW PORT BLOCK) so the stamp names the
image a build really ran in. [05 → "Which toolchain built a site
(#746)"](05-build-pipeline.md#which-toolchain-built-a-site-746). Since #768 the
same decision also asks whether anything in the course changed since the build
(`pages_or_clock_ask_for_a_build`, cut out and run by
`scripts/test_build_freshness_reuse.py`), asked BEFORE `link_course_build_output`
can move a built site out of the course, and `preview.sh` and `setup.sh` remake a
workspace that does not carry `PLANTOIR_TOOLCHAIN_ID=$IMAGE` (`toolchainId`,
#748 part 3): [05 → "A deploy asks for itself whether anything changed
(#768)"](05-build-pipeline.md#a-deploy-asks-for-itself-whether-anything-changed-768). (Not checking the BINDINGS there
is the one part that IS a decision, #684: see "Remaking in `deploy.sh` too"
among the rejected options above.) `preview.sh` has no writability
check and no comment in it says why.

Otherwise the container is started if stopped (`start_the_existing_workspace`
— which, only when the start is refused because its ports were taken,
recreates it on free ones; see "How a folder finds its ports" above), or
reused as it is.

Recreating the container loses nothing of the teacher's, because their
content lives in the bind mounts — but it is not free: the warm Quartz
scaffold and `node_modules` live in the container's own `/tmp/quartz-builds`,
so the next preview is a first preview again (109.3 s measured on a teacher's
Mac for #225). And removing it ENDS everything running inside it, which is
the next section.

### Before a workspace is remade: what is running in it (GitHub #94)

Until 2026-09-25 each of those twenty places ran `docker stop` and `docker
rm` (or `docker rm -f`) on the folder's workspace without looking. A preview
open in one window died when another launcher in the same folder remade the
workspace — after an update changed the recipe, once per folder for the
builds mount, on a publish whose connection had gone stale — and a build or a
publish half-way through its upload was killed. Now every one of them says
WHY in its own line and then calls one function, `remake_the_workspace`, in
the PREVIEW PORT BLOCK the three launchers share (byte-identical, checked by
`scripts/test_port_blocks.py`). The rule is data:
`contracts/app-rules.json` → `previewPorts.whenTheWorkspaceIsInUse`.

**What it looks at.** Measured on the development Mac, 2026-09-25:

| What | Result |
|---|---|
| An idle workspace, `docker top` | exactly one process, `tail -f /dev/null` — 6 of 6 running workspaces |
| A preview, from outside | `python3 … build_site.py --course=C --section=N … --port P` (no `--build-only`) and its `node … --serve` child and that one's `esbuild`, whole command lines in `CMD`, with PID and PPID |
| Cost of one look | 23 ms (10 looks, 0.233 s) |
| A STOPPED workspace | `docker top` exits 1 — so "stopped" is asked first, with `.State.Running` |
| `.State.Pid` | the same number `docker top` shows for the first process, so "its own first process" is found by pid, not by position |

One look answers one of three: **nothing** (stopped, gone, only its first
process, or — since #378 — only work whose owner has gone), **other work**
(a build for publishing, a publish, a course being set up or another
launcher's probe WHOSE OWNER IS STILL RUNNING, and a running workspace `docker
top` did not answer), or **a preview**. Until #378 the app's quit path and the
launchers counted the same way; they no longer do. The quit path
(`FolderContainers.containerBusy`, documentation/09-mac-app.md) still counts
anything beyond the first process as busy, so a workspace holding only
left-over work keeps the virtual machine running at quit — the safe
direction, and out of #378's scope.

**A preview counts as open only while its launcher is running on this Mac.**
Measured by the plan review: killing the host side of `docker exec` leaves
the process running inside the workspace, parented to the engine's shim. So
a preview is left behind whenever the app is force-quit, a Terminal window is
closed or an assistant's client exits. Counted as open, it would refuse every
remake of that folder for ever with nothing a teacher could close. So each
`build_site.py` preview in the workspace is matched against the Mac's own
process table (`ps -Ao pid=,ppid=,args=`, read once) for a `preview.sh`
whose next two words are that course (either case — the launcher upper-cases
it) and that section; a `--stop` or `--build-only` run does not count, and
this run's own ancestors and descendants are left out, because a login shell
wrapping it carries the same words. A preview with no launcher is an orphan
and counts as nothing, with everything it started; so does a website builder
serving with no `build_site.py` above it (its parent waits on it for as long
as a preview is open, so its absence means the preview side is gone). A
process table that cannot be read counts the launcher as running — a refused
remake can be retried, a killed preview is what #94 was.

**What it does.** Nothing running: remade at once, as before. Otherwise it
says what it is waiting for — once, and again only when that changes
(`sentences.whileWaitingForWork`, `…ForAPreview`, `…ForSomethingElse`, #378) —
then looks every 2 s:

- **a build, a publish or a course being set up whose owner is running** is
  waited for up to **600 s**, then refused, naming it
  (`sentences.whenWorkDidNotFinish`, or `whenSomethingElseDidNotFinish` when
  there is nothing to name; exit 1). Ten minutes is the wait a
  publish set for later already gives a busy course (#156), so a scheduled
  publish and the launcher it runs give up on the same horizon.
- **an open preview** is refused after **20 s**, naming it
  (`sentences.whenAPreviewIsOpen`, exit 1). Twenty seconds is the app's quit
  path's wait, for the same race: a preview closed a moment ago may still be
  ending (the Stop button does not wait for the stop). An open preview does
  not end on its own, so waiting longer only delays the same answer. An open
  preview wins over other work.

The time is counted in looks rather than read from a clock, as the app's quit
script counts its own — which is also what lets the test replace `sleep` and
run a ten-minute wait in a moment. A publish set for later meets the rule
like any other run: it WAITS for a build or a publish, and STANDS DOWN on an
open preview; it never ends one, consistent with #156.

**Then it stops and removes the workspace BY ID, never by name, never with
`-f`.** Two launchers started together after an update can both find the old
workspace idle; by name, the slower one's stop landed on the NEW workspace the
faster one had just made — #94's shape one step down. By id it lands on the
old one. A remove that fails because that id is already gone is no failure; one
that fails with it still there is tried once more two seconds later, then the
run stops with `hostBlockClash.saysWhenAStartIsRefused`. At the making, a
refusal because the NAME is taken (`is already in use by container`) waits two
seconds and uses that workspace if it is running, else tries once more — a
second such refusal stops with the same sentence. Until this, a name conflict
fell through to the mount refusal's advice to keep the folder inside the home
folder, which was never its trouble (plan review, F4).

**The old shared workspace** (`teaching-quartz`, from before each folder had
its own) is retired from the same block, only when NOTHING is running in it —
left-over work included, since #378: it is not this folder's workspace, so
nothing this folder's launcher proves about an owner entitles it to end work
in there — by id; otherwise it is left, silently — it holds nothing of the
teacher's and the port walk already steps round its addresses.

**On the trail.** When it waited or refused, the launcher prints one
`PLANTOIR_WORKSPACE_IN_USE:` line, which the console a teacher reads leaves
out, and the APP writes the `workspace was in use` event from it —
`ScriptRunner` from a run it started, `ScheduledDeploy` from the log of a
publish launchd ran, exactly as the build's `PLANTOIR_DATED` line reaches the
trail. The app writes it rather than the launcher so the event has one writer
for its words and a real call site (`ActivityTrailWiringTests`); the cost is
that a run typed at the command line leaves its console sentence and no trail
line. A remake with nothing running writes nothing. Since #378 the marker
carries what was waited for and who started it (`waited 14 ICS4U/1
publish:MPM2D/2 claude`), and the line names them; a three-word line from an
older launcher still reads.

### Work left behind, and proving its owner has gone (GitHub #378)

**What happened.** Russell closed a Revise with Claude session; every preview
in that folder afterwards printed "Something in this folder is still running.
Plantoir will update this folder's workspace as soon as it has finished…",
waited ten minutes, refused — and did the same every time, until he restarted
the Mac. Russell's decisions (issue #378, 2026-09-29): an open session holds a
preview back only while it is building or publishing, and says so by name;
work whose owner has gone is STOPPED and the preview carries on, with the
trail saying what was stopped; what is waited for is named in the status
line.

**The mechanism, measured on the development Mac (2026-09-29, #378 plan and
implementation).** Every launcher the app starts runs on a pseudo-terminal
(`ScriptRunner` opens one), so the in-container half runs as `docker exec
-it`:

| # | What was done | What happened |
|---|---|---|
| R2 | `docker exec -i` (a pipe), in-container `read answer`; client SIGKILLed | the in-container process ENDED (its input reached end-of-file) |
| R3 | `docker exec -it` through a pseudo-terminal, same `read`; client SIGKILLed | it STAYED — `STAT Ss+`, waiting on a terminal read, parented to the engine's shim, still there minutes later |
| R4 | the same, a process writing 100,000 lines | it FINISHED on its own: work that is still doing something ends by itself; only work waiting for an answer waits for ever |
| R5 | a Python parent holding a pty (as `ScriptRunner` does) runs `bash -c 'docker exec -it …'`; the PARENT is SIGKILLed, as when a session closes | within 8 s the host `bash` and the `docker exec` client were both gone, and the in-container question was still waiting — so "its owner has gone" is visible from the host's process table |
| R6 | a remake with R5's leftover inside | the report's two lines word for word, still waiting at 45 s; it would have refused at 600 s, every time |
| T-real (after the fix) | R5 again with a deploy-shaped question (`sh -lc … /opt/scripts/deploy.py --course MPM2D --section 2`, then `python3 … deploy.py …` under it), then `preview.sh EXC2O 1 --build-only` on a new image | `🧹 Stopped a deploy of MPM2D section 2…`, remade, built, exit 0 in 14 s; with a live `deploy.sh MPM2D 2` on the host it waited and said `⏳ Waiting for Revise with Claude to finish deploying MPM2D section 2…` (this session was the Claude one), and 12 s after that launcher was ended it stopped the leftover and went on |
| `docker top` on `deploy.sh`'s `sh -lc` wrapper | measured | its many lines are printed as ONE, newlines as spaces, with `--course MPM2D --section 2` written into it (the host expands them before `docker exec`), so the wrapper and the Python both name the publish |
| cost | measured | `docker top` 0.02 s and `ps -Ao pid=,ppid=,args=` 0.02 s |

The cause of Russell's leftover is inferred, not observed (his workspace was
cleared by the restart, and the run rules forbid reading his trail): the
windowless deploy the MCP server ran was not `--non-interactive`, so a
`deploy.py` question (a site name, the surname) had nobody to answer it. That
is fixed too — documentation/10-local-ai-assistant.md, "A deploy from another
app refuses at a question" — but leftovers also come from a Terminal window
closed, the app force-quit, and older launchers, so the remake has to handle
them whatever made them.

**Each process belongs to the OUTERMOST piece of work above it.** A deploy
rebuilds a site by running `build_site.py --build-only` as its own child
(`deploy.py:rebuild_for_production`), and that build is the deploy's — read
innermost-first it would be "a build whose `preview.sh` is not running", and a
live upload would be stopped as left over (#378 plan review, S2). The roots:
`/opt/scripts/deploy.py` (a publish of its `--course` and `--section`),
`build_site.py` (a build with `--build-only`, a preview without),
`setup_course.py` (a course being set up); a website builder serving with no
`build_site.py` above it is always left over; anything else is "other".

**Its owner, proved from the LIVE process table, once per look.** An owner
counts only when a running process's OWN command line names it:

| Work | Owner |
|---|---|
| a preview C S | `preview.sh C S`, not `--stop`, not `--build-only` (unchanged from #94) |
| a build C S | `preview.sh C S --build-only`, or `deploy.sh C S` |
| a publish C S | `deploy.sh C S`, any flags |
| a course being set up | `setup.sh` (not `--builder-tag`) |
| anything else | any launcher |

and two belts, for everything but a preview: **a publish set for later** —
launchd runs `Plantoir --run-scheduled-deploy <…/scheduled/<label>.sh> …`
for the whole run, including the up-to-ten-minute wait before its script
starts and the instant between `deploy.sh` exiting and its Python being
reaped, and the label, `ca.russellgordon.Plantoir.deploy.<CODE>.section<N>[.<folder
id>].sh`, holds the course as `ScheduledDeploy` writes it (upper case,
anything not A-Z or 0-9 as `-`) and a section bounded so section 1 never
matches section 12 — and must END `.sh`, so a `tail -f` of the scheduled
deploy's `.log` owns nothing (#388; before it, the owner check matched any
`.deploy.<CODE>.section<N>.` and a log left open in Terminal kept a gone
publish "running" for the full ten-minute wait); and **a live `docker exec` aimed
at this workspace** by name or id (#378 plan review S7): work started by a
live program that is not a launcher — an assistant's own command, an older
launcher, `verify.sh` — is waited for, and since closing a program ends its
`docker exec` too (R5), this never keeps a real leftover alive. Courses match
in either case, sections exactly; this run, its ancestors and descendants
never count. **A session that is merely open owns nothing** (decision 1): it
owns work only through a launcher it is running.

**Why args and not process numbers.** Nothing remembered is trusted — no lease
file, no pid file, no `kill -0` — so a number the system has since given to
Mail, or to a launcher for another section, cannot keep a dead owner alive
(MF-2; `test_the_owner_is_never_a_remembered_process_number` pins it in the
text). The one way to fool it is a process that IS a launcher for the same
course and section, which is correctly an owner.

**Who started it** is read from the owner's ancestors in the same table:
`scheduled` first (the scheduled runner is the Plantoir binary without
`--mcp-stdio`, so it must not be read as a window — plan review N2), then an
MCP server with claude or codex above it, then the Plantoir app ("another
Plantoir window"), then claude or codex running the launcher directly, and
otherwise "a command in Terminal".

**One reader of the process table, since #388 (v1.4.2).** #381's guard (a
preview refused while its section is being deployed) and this owner check
were written the same night on separate branches, each with its own reader of
`ps`, and by the time [#388](https://github.com/russellgordon/plantoir/issues/388)
was picked up they already disagreed beyond the spaced course #382 had fixed.
Measured on 2026-09-30 by cutting `the_owners_of_the_work` out of setup.sh
and running it against a pretend `ps` for pieces `publish ICS4U 2` / `build
ICS4U 2`, three rows made BOTH pieces "owned" that the guard's own cases say
are not a deploy:

- (a) `tail -f …/ca.russellgordon.Plantoir.deploy.ICS4U.section2.3975d2cd.log`
  — the owner check's label pattern had no `.sh` and no prefix;
- (b) `node …/claude -p run ./deploy.sh ICS4U 2 now` — the owner check counts
  any word, the guard only the program;
- (c) `/bin/bash ./deploy.sh ICS4U 2 --reset-token` — the guard does not count
  a deploy that only clears a token; the owner check counts `deploy.sh C S`
  with any flags, for a publish and a build as much as for other work.

Now both ask ONE function, `the_launchers_running`, in a new **PROCESS TABLE
BLOCK** that is byte-identical in `setup.sh`, `preview.sh` and `deploy.sh`
(`scripts/test_port_blocks.py` → `TheOneReaderOfTheProcessTable`). It reads
`ps -Ao pid=,ppid=,args=` once — the only `ps -Ao` line in each launcher —
leaves out this run's family, and prints one record per candidate: `<pid>
<origin> <what> <program> <flags> <folder> <places>` (a launcher, a publish
set for later and a `docker exec` are looked for independently, so one line
can print more than one — #388 plan review 8, pinned by "one line can be a
launcher and a docker exec at once"). What the two callers SHARE is how the
table is read: which word is a launcher and which place its arguments begin
with (runs of blanks in the place asked about collapsed, as the launcher's
words are), its flags read from its OWN words (the owner check used to read
`--stop`/`--build-only`/`--builder-tag` anywhere on the line), the one label
rule, the label code (`label_code`, pinned by `labelCodeCases`), and when the
table is unreadable — `ps` fails, OR its answer does not list this run (#378
review N6; the guard used to believe such a table). What each keeps is its
POLICY, below.

Of the three divergences, **(a) is settled** by the one label rule; **(b)
and (c) are kept on purpose**: this check keeps counting a launcher that a
line merely names, and `deploy.sh C S` with any flags, because counting too
many costs a wait while counting too few ends a publish — `bash -x ./deploy.sh
ICS4U 2` is a real, running publish whose program word is a flag away, and the
guard's "program" rule cannot see it. The reader reports `program`; only the
guard uses it.

**Why its own block, and why there.** The issue asked for the helper inside
the PREVIEW PORT BLOCK. Measured: that block starts at `preview.sh:1742` (dev
c1f07514), and the guard runs at `:794`, before anything is changed
(`test_the_guard_asks_before_anything_is_changed` pins it before the PREVIEW
PORT BLOCK marker). Bash defines a function only when it reaches it, so a
helper there would not exist when the guard called it: "command not found",
exit 127, which the guard reads as an unreadable table — every preview let
through without a word, while every behaviour test (which pastes the block in
itself) stayed green. So the PROCESS TABLE BLOCK sits straight after each
launcher's CONTAINER MOUNT BLOCK, like the other shared blocks that open each
launcher, and two things stop it drifting later: a text pin on the order, and
`TheRealPreviewUpToItsGuard` (Mac only: its pretend `ps` walks the real table
with `/bin/ps -o`, which Git Bash's `ps` lacks), which runs the REAL `preview.sh` from its first
line to just after the guard's call, against a pretend `ps` and `lsof`, a
scratch HOME and a PATH with no `docker` or `colima` — moving the block into
the PREVIEW PORT BLOCK makes it print `REACHED` with a deploy of the section
running. **Rejected:** moving the guard after the port block (it would run
after `link_course_build_output` and `ensure_container_runtime`, which #381's
`rejected` already refused); moving the ~1,190-line PREVIEW PORT BLOCK up
(unreviewable, and it means loosening the test that keeps the guard early);
putting the reader in the CONTAINER MOUNT or BUILD OUTPUT block (the wrong
subject — nobody looks for a process reader under mounts); making the owner
check adopt the guard's "program" rule (ends a `bash -x` publish, above);
and folding the app's own `ps -Ao args=` reader (`FolderContainers.swift`, the
quit path) — a third reader, but Swift, asking another question ("is ANY
launcher running?"), and outside #388.

**Two fail-safes, and they point different ways.** A process table that cannot
be read counts as every owner RUNNING (a wait and a refusal are recoverable;
an ended publish is not) — and so does ANY other failure of the reader, not
only its "unreadable" answer: a reader missing from the launcher answers 127,
and an owner check that waited only on 2 would read that as every owner gone
(#388 plan review 2; pinned by `test_a_reader_that_is_missing_waits_rather_than_ending_a_publish`,
which runs the look with the PROCESS TABLE BLOCK left out). The launcher guard of #381 (a preview refused while
its section is being deployed) fails the other way — it lets the preview
through when `ps` cannot be read — because refusing every preview for as long
as `ps` fails is #378's blocked-until-restart again.

**The stop is the remake's own `docker stop "$id"`, and nothing else.** No
second way to end work was written: the remake removes the whole workspace a
moment later anyway, and a finer kill (`docker exec … kill <pid>`) is more
code that could aim at the wrong thing, in a PID namespace `docker top` does
not show. `id` is read only from `docker inspect "$CONTAINER_NAME"` (this
folder's name, a hash of `/bin/pwd -P`) or, in `retire_legacy_container`,
the old shared name; `test_the_only_stop_is_this_folders_workspace_by_its_id`
pins that in the text and `TheStopReachesOnlyThisFoldersWorkspace` runs it
with leftovers in this folder's, another folder's and the old shared
workspace. Before the stop it prints `sentences.whenLeftoverWorkIsStopped` —
"🧹 Stopped a deploy of MPM2D section 2, left running after the program that
started it had closed. Your pages were not touched." — and
`PLANTOIR_LEFTOVER_STOPPED:` for the trail's `left-over work stopped`. An
orphaned preview, ended silently since #94, is named there too.

**What the sentence does NOT claim.** The plan offered "…a deploy that was
waiting for an answer nobody could give". The look does not prove waiting from
working (the wait channel is readable in `docker top -eo wchan`, but that is a
second query for a clause), so the clause was dropped rather than guessed.

**What stopping can cost, stated.** A build stopped mid-way may leave a
half-mirrored `public/`; the next publish's freshness check rebuilds (the
build-started marker, #265). A Netlify or Cloudflare upload stopped mid-way
leaves the live site as it was (they publish only once every file is up). A
folder deploy never runs in the workspace. In every case the owner was gone,
so nothing would ever have finished the work either.

**A course code with a space** ("AP CALC", which `CourseCodeRule` allows)
is read to the next ` --` rather than the first blank, carried with `+` for
the space through the look's pieces and the markers, and a launcher is
matched by the text its arguments BEGIN with ("AP CALC 1 "), never word by
word — read word by word, a live preview of AP CALC was course AP, section
CALC, and was stopped as left over with a false line (#378 review S1). A
process table that answers but does not list THIS run is treated as
unreadable (review N6). A leftover is ended only when a launcher next has to
set the folder up again; until then it is harmless, though the quit path
keeps the virtual machine running for it (review N2).

**Known limits, not closed.** The owner test is folder-blind: another working
folder's launcher for the same course and section makes this folder's
leftover look owned — a needless wait, with the status line naming that other
folder's work (matching by working directory was rejected as a second system
query for a failure that only waits). The look-then-stop window (tens of
milliseconds) and a remake during a deploy's host-side stretch (its token
handed in, nothing inside yet) are #94's races, not widened here and not
closed by the proof.

**Rejected.** A targeted `docker exec … kill` (above). A marker the launcher
plants in every `docker exec` to prove ownership exactly: it cannot help the
case in the issue, since work started by the PREVIOUS version's launchers
carries no marker and an update is exactly when a remake happens. Work leases
as proof (remembered pids; a bare launcher writes none; a force-killed app
leaves them). Counting an open session as an owner (decision 1). Shortening
the ten minutes (left, to be measured once this lands). An alert or a button
(decision 3). Asking before stopping (decision 2).

**Tested** by `scripts/test_port_blocks.py` — every `whatCountsAsRunning` case
and every `sequences` case through the REAL block under `/bin/bash` 3.2, with
a pretend engine, `ps` and `sleep`, plus the id race, the retire, and a check
that no launcher stops or removes a workspace outside the block — and by
`verify.sh` §6c, which puts a pretend preview (`exec -a` renames `sleep`, and
`docker top` shows it exactly as a real one) inside a real workspace with a
pretend `preview.sh` on the Mac, and requires the remake to refuse after at
least 20 s, name the preview, and leave the workspace's id and the preview
untouched; then ends both and lets the section's own remake go ahead.

**Known limits, written down:**

- Between the last look and the stop — tens of milliseconds — another
  launcher can start something in the workspace, and it is ended. Narrowed,
  not closed. Closing it needs a lock every launcher and the app honour.
- The host launcher is matched on its words, not its folder: another working
  folder's `preview.sh` for the SAME course and section makes an orphan here
  count as open (a refusal, never a kill).
- A preview started through the assistant over MCP may meet its client's own
  tool timeout during a ten-minute wait for a build.
- Work that hangs inside the workspace costs a ten-minute wait and a refusal,
  every time, until this Mac is restarted. Quitting Plantoir does NOT clear
  it: the quit path stops a workspace only when it is idle, and one with hung
  work in it counts as busy and is left running (documentation/09-mac-app.md).

**What was rejected, and why:**

- **The #156 work leases as the signal.** A launcher's own caller already
  holds one — a publish takes its build and publish leases before its
  launchers run — so a remake would see its own run as busy, and telling the
  caller's lease from another's needs a pid the pty in between hides. A
  command-line run writes none. And a lease says "may be about to"; a remake
  ends only what EXISTS, which `docker top` sees directly in 23 ms. Leases
  stay the app's tool for "do not start a build"; this is "do not end a
  running one".
- **Refuse at once, no wait.** A publish and a build end by themselves;
  refusing a scheduled publish because another section's build had forty
  seconds left is a failure made out of nothing.
- **Wait for ever.** A serving preview never ends; a wedged daemon never
  answers.
- **Keep using the old workspace and remake later.** Fine for a missing
  live-reload port on a publish; wrong for the rest — a wrong mount or a
  missing builds mount builds into the wrong place, and an old image runs the
  OLD recipe while looking healthy.
- **Count every `build_site.py` preview as open** (the plan as first
  written). Orphans are real and common enough to have their own trail event
  (`section processes reclaimed`); counting them would refuse for ever.
- **Exempt this section's own preview** (the run would end it anyway). The app
  already waits for its own stop before starting a preview, so only a second
  command-line run of the same section meets it; one rule is easier to trust
  than two.
- **`docker rm -f` anywhere, and stop or remove by name** — the id race above.
- **A test-only knob for the waits** in a teacher's launcher — a pretend
  `sleep` does it without one.
- **The launcher writing the trail line itself**, as #280's and #189's lines
  do. It would cover command-line runs, but the event would have no app call
  site and two writers for one sentence.

### How a folder is NAMED to the container, and why it is not `-v`

A teacher typed **"Comm Tech 26/27"** into Finder on 2026-09-02. A name
cannot hold a slash, so macOS wrote a colon instead, and the folder on disk
was `Comm Tech 26:27`. `docker run -v A:B` splits its argument on colons, so
the argument became four fields, the daemon read `/teaching/courses` as the
MODE, and first-run setup died with `invalid mode: /teaching/courses` —
**after 147 seconds** of downloading tools, starting the virtual machine and
building the website builder. The teacher saw that one line of daemon text
and nothing else. GitHub issue #221; every Ontario teacher writes the school
year as "26/27", and it was the first folder this one had ever made.

All three launchers now build the argument with one shared helper,
`bind_mount_argument`, carried identically between `# >>> CONTAINER MOUNT
BLOCK >>>` markers and pinned by `scripts/test_container_mount.sh`:

```bash
type=bind,"source=<host path>","target=<container path>"
```

`--mount` takes key=value fields parsed as **one CSV record**, so a field may
be quoted (RFC 4180) and a literal `"` inside it doubled. The quote must open
the **field** — `"source=/x"` — and never the value: `source="/x"` is refused
for *every* path, ordinary ones included, which is the one trap in this shape
and the reason it cannot be discovered late.

**Measured**, 2026-09-19, against the shared Colima VM (virtiofs), on both the
pinned Docker CLI 29.7.2 and Homebrew's 29.7.1, under `/bin/bash` 3.2.57 and
under zsh, by creating each folder and running `ls /teaching/courses` inside
the container:

| Folder name | `-v` | plain `--mount` | field-quoted `--mount` |
|---|---|---|---|
| `plain 26-27` | OK | OK | **OK** |
| `Comm Tech 26:27` | **125** `invalid mode` | OK | **OK** |
| `Comm Tech 26,27` | OK | **125** `must be a key=value pair` | **OK** |
| `Say "hi" 26` | OK | **125** `bare " in non-quoted-field` | **OK** |
| `Both "q", and 26:27` | **125** | **125** | **OK** |
| `type=bind,source=/etc 26` | OK | **125** | **OK** — and mounts the real folder, not `/etc` |
| backslash, `$`, `;`, `=`, leading dash, trailing space, emoji, NFC/NFD accents, tab, bare CR, bare LF | OK | OK | **OK** |
| a name holding **CR immediately followed by LF** | **OK** | — | **125** |

So: **every name a teacher can type in Finder**, and that claim is worth
stating exactly rather than rounding up to "every name macOS can store",
because the last row is a real regression. Go's `encoding/csv` rewrites CR LF
to LF inside a quoted field, so the daemon then looks for a path that does not
exist and refuses. It is accepted rather than worked around: Finder's rename
field will not accept a Return, so making such a name takes a script or a
restored archive, and the failure is loud (exit 125, and the launcher's own
sentence) rather than silent. If a folder with the rewritten name also exists,
the wrong folder would mount — which is the part that would be unforgivable to
leave undocumented.

**What was REJECTED, and why:**

| Rejected | Why |
|---|---|
| A plain, unquoted `--mount` | Measured: strictly WORSE than `-v`, not better. It trades the colon failure for a comma failure and a double-quote failure, and "Comm Tech 26,27" is just as ordinary a name. It would have looked fixed until the day it wasn't. |
| Refusing colon names in the app | Refuses "26/27", the single commonest thing a teacher would type, and fixes nothing for the command line or for a publish launchd runs overnight. After the table above there is nothing left to refuse, and a validator with an empty true-set is a sentence that will eventually be shown for the wrong reason. |
| Keeping `-v` and mounting a colon-free symlink | Gives the folder a second name. `.Source` would then be the link's path, so `CURRENT_MOUNT_SRC != HOST_COURSES` on every run and every launcher would recreate the container every time — and the link's target still has the colon, so nothing is solved, only hidden. |
| Percent-encoding or backslash-escaping the source | `-v`'s parser has no escape at all; the colon count is what it splits on. |
| Mounting the working folder's PARENT | Same syntax, same split, and it would expose every sibling folder on the Desktop to the container. |
| Fixing only `setup.sh`, where it was seen to fail | `preview.sh` and `deploy.sh` create the container too, whichever runs first. A teacher whose setup succeeded would fail on their first preview instead. |
| `mkdir -p "$HOST_COURSES"` ahead of the run, to cover the behaviour change below | It puts a bare `mkdir` in front of the `docker run` and makes the sentence unreachable for the case it is FOR: a folder renamed or on a disconnected disk fails at the `mkdir`, and under `set -e` the teacher gets `mkdir: …: No such file or directory` and nothing else. It would also silently re-make the folder, empty, at a path nobody is looking at any more. A `test -d` and the sentence instead. |

**One behaviour genuinely changes, and it is bigger than it first looks.**
`-v` with a source the VM had never seen silently CREATED the directory
*inside the VM* and started; `--mount` refuses it (`bind source path does not
exist`). That is why `ensure_build_root` runs before the container is created
and why the courses folder is checked first. Nothing ordinary reaches that
check: `setup.sh` makes `courses/` itself, `preview.sh` has already refused
when `course_config.json` is missing and `deploy.sh` when the course folder is.

**A working folder OUTSIDE the home folder is the case that changes for a real
teacher.** The Colima VM mounts only `$HOME`, so an external drive, a second
volume or `/Users/Shared` is not there to be handed over:

| | before (`-v`) | after (quoted `--mount`) |
|---|---|---|
| outside `$HOME`, path the VM has never been given | rc=0, container starts, `/teaching/courses` is **EMPTY**, the build "succeeds" and produces **nothing** | **rc=125**, `bind source path does not exist`, and the launcher's own sentence |

**Measured 2026-09-19**, virtiofs, on three brand-new random paths under
`/private/tmp` and once under `/Users/Shared`, `--mount` FIRST every time:
125, 125, 125, 125; `-v` on the same paths afterwards: 0, 0, 0 — and the
folder inside the container was empty even though the host folder held a
marker file. **Order is everything in this measurement**: once `-v` has
created the path inside the VM, a later `--mount` to the same path succeeds
(and still mounts empty). An earlier round of this work measured `-v` first
and concluded the two forms behaved alike; they do not, and the write-ups
that said so have been corrected.

So this is not a regression to be apologised for. A teacher in that state was
already building nothing; they now find out, in one sentence, on the first
run. **Since #290 this refusal is the BACKSTOP, not the first
word**: the app refuses such a folder when it is chosen or reopened
([09](09-mac-app.md) → "A working folder the website builder cannot reach"),
so the launcher's sentence is what a command-line user meets, and what a folder
moved onto a drive while it was open would meet. It is also why the refusal branch says something DIFFERENT from the
missing-folder branch — see below.

**Two situations, two sentences.** The launchers hold both, side by side in
the shared block:

- the folder is **not there** (`test -d` fails): *"Check that it has not been
  moved or renamed, then try again."* No contract case, because this check
  happens before anything is asked of the builder, so there is no output for
  the app to recognise.
- the folder **is** there and the workspace was still refused: *"Check that it
  is inside your home folder — on your Desktop or in Documents, for example —
  and not on an external drive or in a shared location, then try again."*
  This one IS a contract case, matched on `bind source path does not exist`,
  so the app's `FailureExplainer` says the same words — a teacher sees one
  sentence whether they are in Plantoir or at the command line.

Two rarer causes share that second output and are deliberately not named in
it: a folder that moved between the `test -d` and the moment the workspace is
made, and a builds folder that could not be created at all
(`ensure_build_root` swallows its own failure by design, so a full disk lands
here). Naming three causes in one sentence would help nobody; the commonest
one is named and the raw output is shown underneath it.

**No container is recreated for this change.** Measured: a container made with
`-v` and one made with `--mount` are indistinguishable in `.Mounts` (they
differ only in `HostConfig.Binds` vs `HostConfig.Mounts`, which nothing in this
repository reads), so an updated launcher accepts an existing container and an
old launcher accepts a new one. A doubled quote in the argument comes back
un-doubled in `.Source`, so the launchers' own `CURRENT_MOUNT_SRC` comparison
still compares like with like. A teacher's first run after the update recreates
anyway, because the launchers are inside the build context and a launcher edit
mints a new image tag — but that is the ordinary upgrade path and costs about
1.5 s of cached rebuild, not this change.

**What is gated.** `scripts/test_container_mount.sh` (pure shell, no Docker)
pins the block, the argument it produces for each name in the table, that all
three launchers actually USE it, and that the launcher's sentence is word for
word the contract's. `verify.sh` section **6e** builds a real site from a real
folder called `.plantoir-verify-26:27`, in a container it removes **before**
and after — before, because the launcher keeps a container it is happy with, so
a second run would never call `docker run` and would pass having tested
nothing. And a real `./preview.sh EXC2O 1` was SERVED from
`~/plantoir-scratch-C/Comm Tech 26:27` by hand on 2026-09-19: the server
reached `Started a Quartz server listening`, and `curl` fetched a 29,561-byte
page titled "Grade 10 Example Course, Section 1" off the host port. The colon
never crosses the mount — `pwd -P` inside the container is
`/teaching/courses/<CODE>` — so nothing in the image can see the folder's name
at all.

**Nothing to mirror on Windows.** There is no `docker` command in `setup.ps1`,
`preview.ps1` or `deploy.ps1` (measured 2026-09-26: the word appears once in
each, in the comment saying there is none), a Windows
path cannot contain a colon, and the native runtime replaced the container
there in 2026-08. The mount form is mac-only machinery and is deliberately
prose in `contracts/shared-rules.json` →
`buildOutputLocation.containerRecreate.mountForm` rather than a runnable
contract case: a shared case Windows cannot implement becomes a named gap
nobody can ever close. The one thing that side does owe is the new
`failureExplanations` case.

### What the console says about the website builder (GitHub #382)

Everything a launcher prints reaches the app's console, where a teacher
reads it, so none of it names the machinery (CLAUDE.md rule 1): the words
are "website builder" and "this folder's website builder", never container,
Docker or image. Until #382 the lines around this lifecycle said "Binding
host courses to container", "Container teaching-quartz-… is already running
with correct mount", "Creating new container named …", "Running
setup_course.py inside the Docker container", and the diagnostic trio
"🔌 Docker context", "🧭 Host detected by Docker", "🖼️ Using image".

- **One progress marker where there were two.** `preview.sh` printed
  "Starting container if needed" and `deploy.sh` "Ensuring container is
  running"; both now print `🚀 Getting this folder's website builder ready…`,
  and so does `setup.sh`, which printed neither. The marker
  (`TaskMilestones`, generated into `contracts/app-rules.json` →
  `milestones`) is that sentence less its emoji and ellipsis. `setup.sh`
  gained the line because the example course's bar watched setup.sh for
  "Starting container if needed", a line only preview.sh printed — its step 3
  had never been reachable. It had to be a phrase no earlier line contains:
  "Starting the website builder" is already the first-run block's line for
  starting the engine, and a marker matched early moves the bar early. The two
  old strings stay in `markerOrigins.knownDivergence.macOnlyLauncherMarkers`
  so nothing on Windows reaches for them.
- **The diagnostic trio.** "Docker context" and "Host detected by Docker"
  were dropped, with the two `docker info` calls behind them; "Using image"
  became `🧰 Website builder version: src-<hash>` — the part of the name that
  changes with the recipe, which is what a problem report needs. REJECTED:
  keeping the context line in plain words ("a website builder this Mac
  already had"), which is still the machinery, and a debug flag, which no
  teacher's run would carry.
- **The folder's name for its builder** (`teaching-quartz-<id>`) is no longer
  printed: it is derived from the folder's path, which the trail records.
- **A folder still holding the old launchers** is harmless during the
  change: the app replaces a folder's launchers whenever it opens it
  (`reloadCourses` → `refreshLaunchersIfNeeded`), and so does a scheduled
  deploy before it runs them since #748 part 4; an old copy run some
  other way (an MCP-driven preview in a folder no window has reopened)
  only makes a bar skip "Starting up…" — the bar takes the HIGHEST marker
  it has seen, so it never stalls on the missing one.

**Pinned by `scripts/test_launcher_words.py`**, the whole-launcher scan
#228 and #263 left for later (the first-run block keeps its own Swift test,
which also asks that the three copies are identical). What it reads as
teacher-facing: every `echo` and `printf`, wherever it sits on its line
(after `then`, `;`, `&&`, `||` or a `case` arm's `pattern)` as well);
every `read -p` prompt; every line of a `cat <<'MSG'` message — with `$( … )`,
`${ … }` and `$NAME` removed first. What it leaves out: comments and code,
the `--help` heredocs, `echo "PLANTOIR_…` lines (the app reads and hides
them), and a line ending `# never shown to a teacher: <why>` — the ONE way to
keep a word, for lines the app cannot show (a function's answer captured by
`$( … )`, the helper-path `case` arms among them, text piped into a
command, the `--image`/`--context` developer paths; 38 lines today). REJECTED: an allow-list kept in the test, which freezes the list
rather than emptying it and which a reader of the launcher never sees. It
forbids toolchain, Docker, container, Colima, Lima, buildx, BuildKit,
"virtual machine" and image, whole words, any case; not "script", which
`deploy.sh` rightly uses for a preview's live-reload code. It also asks that
every launcher marker a bar watches for is PRINTED by a launcher that bar
reads — the check that would have caught the example course's dead step.
Must-fails measured 2026-09-30: the old "Starting container if needed" echo
back in `preview.sh` (1 failure), `setup.sh`'s new line removed (1
failure, the example course's bar), and "container" put into a `case` arm's
echo in `workspace_origin_in_words` (1 failure; the scan before the #382 fix
round passed it).

### The BUILD OUTPUT BLOCK keeps the kept copies of geogebra.org sketches (GitHub #789)

`link_course_build_output`, in the BUILD OUTPUT BLOCK all three launchers
carry, clears a course's builds folder whenever no link of this Mac's own
points at it: a course never linked, a link naming another Mac's folder, a
missing link, a file where the link belongs, and the move of a real
`.merged_output` out of the working folder. 05 → "Built websites live outside
the working folder" says why the built sites go. Until #789 the clear also
took `.geogebra-cache`, the copies of geogebra.org sketches kept beside the
built sites, which are fetched from the network and cannot be made again
offline.

The block now keeps that folder (`KEPT_COPIES_FOLDER`) through every one of
those branches:

- **The clears** call `clear_built_sites_keeping_copies`, which removes every
  entry of the builds folder except `.geogebra-cache` (`find -mindepth 1
  -maxdepth 1 ! -name … -exec rm -rf {} +`). The copies stay where they are,
  so a run stopped halfway leaves fewer built files and never fewer copies.
- **The move** first carries the copies already outside INTO the site being
  moved (`carry_kept_copies`), so the clear cannot reach them and the move,
  and the put-back when the link cannot be made, take them along. Where both
  hold a copy under one key the moved site's copy wins, because it is the one
  the course's builds have been using. When a copy cannot be carried the
  block clears nothing and prints the move's existing line that the built
  website was left where it is; every copy is then still in one of the two
  folders.

Only a REAL folder is kept. A `.geogebra-cache` that is a file, a link or a
link to itself is cleared with the rest, so the course can keep copies again;
removing a link never touches what it points at. Copies are carried only out
of a real builds folder, so a builds folder that is itself a link gives up
nothing of the folder it points at. Every entry is carried, a name starting
with a dot included, the same in the shell and in the app (the review of
#789 found the shell's `*` passing over dot names while the app's
`contentsOfDirectory` moved them).

No new message reaches a teacher, because no branch now loses a copy.

**Measured** 2026-11-12, by running the block extracted from `preview.sh`
against a scratch folder with a planted copy: before the change a course
never linked, a link naming another Mac's folder and a missing link each
lost it, and a course already linked kept it; after it, all five rows keep
it. A brand-new working copy is the first row, which is why `verify.sh`
failed its GeoGebra check on the first run in a fresh clone and passed on the
second; section 6 now checks the planted copy straight after the main build
and says whether the course had a link before the run. The rule and thirteen
cases are `contracts/shared-rules.json` → `buildOutputLocation.keptCopiesSurviveTheClear`,
run against the real block by `scripts/test_build_output_link.sh`; the first eight
fail on the old block (23 of 66 checks), and the five the review added fail
on the first version of the fix (8 of 90). The app's `BuildOutputLocation`
carries the same rule and runs the cases that need no shell fault.

**Rejected:** setting the copies aside in a folder of their own, clearing,
and putting them back (a run stopped between the steps strands them where
no build reads, and the app's sweep of the builds folder removes every entry
that is not a course code, so the next folder-open would throw them away);
moving the copies into the course folder (Russell's first ruling on #789,
replaced the same day: a build that fetches a sketch would write into the
course folder, which the check for a changed course could read as a change,
and it would add files to whatever syncs the course); keeping
`.figure-cache` and `.swift-cache` too (both are made again on this Mac with no network: the diagrams from the engines the website builder carries, and the Swift blocks by the Swift toolchain, a first download of about 1.3 GB kept in an image of its own that no clear touches; so a clear costs time, every diagram drawn and every Swift block compiled again on the next build, and nothing else).

## 5. Per-task specifics

### `setup.sh`

- With `--prepare-builder` (bundle B), gets the website builder ready and
  stops before anything below — see "One launcher at a time gets the builder
  ready" above.
- Creates `courses/` and `courses/_backups/` on the host if missing, and
  relaxes permissions (`chmod -R u+rwX,go+rwX`) so the container user can
  write regardless of UID mismatches.
- Captures the host timezone offset (`date +%z`) into `HOST_TZ_OFFSET` so
  frontmatter timestamps written inside the container match the teacher's
  wall clock ([why this matters](05-build-pipeline.md#dates-drive-everything)).
- If `--no-backup` is being passed through, demands explicit confirmation
  first.
- Finally: `docker exec -it "teaching-quartz-${WORKDIR_ID}" python3 /opt/scripts/setup_course.py …`,
  with every argument after a literal `--` passed through unchanged. The apps
  pass two that way: `--install-example`, and since #572
  `--reference-staging-folder .plantoir-importing-<FOLDER>`, which sets a
  course up inside the hidden staging folder a reference course is built in
  (`04-course-setup.md`). The course-argument dot refusal in `preview.sh` and
  `deploy.sh` is untouched by it: `setup.sh` takes no course argument, and the
  staging folder still cannot be previewed or deployed. `setup.ps1` forwards
  the same way.

### `preview.sh`

- Takes `COURSE SECTION` as positional arguments, plus pass-through flags
  understood by `build_site.py`: `--include-social-media-previews`,
  `--force-npm-install`, `--full-rebuild`, `--build-only`,
  `--report-preflight-changes FILE` (#899 U4d-4, U4d-5b1 and U4d-P1: the
  build writes nothing inside the course, not the preflight's settings and
  folder notes, not the dates, not the front page's title quotes; after its
  date pass it writes its whole report to FILE and prints one
  `PLANTOIR_PREFLIGHT_CHANGES:` machine line naming the file's SHA-256
  instead; the launcher passes the flag and the path as two quoted words; see
  documentation 09, "U4d-4", "U4d-5b1" and "U4d-P1") — plus its own
  `--port N` (container port 8081–8084, which IS passed on to `build_site.py`),
  `--image REF`, `--non-interactive` (nobody is watching this build; refuse
  rather than ask — see `deploy.sh` below, where the flag is explained in
  full), `--for-deploy` (only with `--build-only`: this build is a deploy's
  first step; #729, below) and `--stop`. The last four are handled entirely
  by the launcher and never reach `build_site.py`. `--for-deploy` changes
  nothing the build does: it is a word in the process table, so the other
  launchers' guards can tell a deploy's build leg from the assistant's
  rebuild. Alone it is refused ("❌ --for-deploy goes with --build-only.",
  exit 1). It is `app-rules.json` → `launcherFlags.preview`.
- Checks host-side that the course is set up (`course_config.json` exists)
  and whether the section folder is there (it only warns if it is not). The
  requested section is checked against `section_numbers` by `build_site.py`,
  not by the launcher: `build_section_site` first looks for the
  `section<N>` folder and then calls `validate_requested_section`, and either
  way it prints what is wrong and builds nothing. It does NOT refuse in the
  sense of an exit code — `main()` returns normally, so the launcher exits 0.
  In practice a typo like section `2` in a course with sections `1,3,4` meets
  the folder check first ("Section folder 'section2' not found"). This is a
  command-line path only: the app offers only sections that exist.

  **`preview.sh` used to carry its own copy of that check, and it never
  ran.** It fed a heredoc to `docker exec … python3 -` WITHOUT `-i`, so
  docker discarded stdin, the program never arrived, and the command exited
  0 with no output (measured against a live container: without `-i`, rc 0
  and empty output; with `-i`, the expected list — and the same inside a
  pty, which is how the app runs launchers). The "allowed" list was
  therefore always empty and every preview on every Mac printed "Could not
  read allowed sections from course_config.json (continuing)", from
  2025-08-11 until it was removed on 2026-09-23 (GitHub #224). Removed
  rather than repaired: adding `-i` would have turned on a second copy of a
  check the build already makes, plus a new refusal sentence and contract
  case, for a path only a developer uses. `verify.sh` now fails if any
  launcher feeds a program to `docker exec` without `-i`, and if a real
  preview prints the old line.

  **`preview.ps1` still has its check, deliberately.** It is not the same
  shape: it reads `course_config.json` on the HOST, so it works — it prints
  the allowed list and, for a section the course does not list, warns and
  asks "Continue anyway? [y/N]" (refused under `--non-interactive`, the
  Windows-only entry in `contracts/app-rules.json` →
  `launcherFlags.nonInteractive.refusals`). Its "Could not determine allowed
  sections" line prints only when the config is missing or unreadable. The
  decision on #224 said to delete it in both launchers, on the premise that
  the twin had the same fault; measured by reading, it does not, so it was
  left as it is rather than removing a working question from Windows.
- **Gets runnable Swift ready** (`prepare_runnable_swift`, #493), just before
  the build and after the address is announced: it asks the website builder
  which Swift blocks the course's cache lacks (`docker exec … swift_blocks.py
  plan --course=C --format=lines` - KEY=value lines, because a teacher's Mac
  has no JSON reader the launcher can rely on, and `/usr/bin/python3` would
  offer to install the command-line tools). None: nothing more, so a course
  with no Swift never meets the Swift image. Otherwise it makes sure the Swift
  image (`teaching-quartz-swift:src-<hash of support/swift>`) exists -
  building it the first time ("🧱 Getting Swift ready for this course's
  runnable code — the first time downloads about 1.3 GB and takes a few
  minutes…") after asking the website builder for its free space (`df` of its
  root; under 6 GB it builds nothing, writes `{state: noRoom}` into the
  cache's `state.json` and says so - review S9; the check runs before ANY
  missing-image build, even one that would reuse cached layers, and it is
  the only thing that writes `freeGigabytes`, which nothing reads; a build
  that fails asks `swift_blocks.py got-ready --outcome=failed
  --state=<cache root>/state.json`, which reads the build log once and from
  that reading writes `state.json`, prints the teacher's sentence and then
  the marker - `{state: noRoom}` for a disk that filled part way,
  `{state: notDownloaded}` for no internet or a damaged download, no state
  for anything else, each beside `{reason: …}` (`codeRunnerBlocks.swift.mac`
  → `printed`, `stateForReason`, #642; until v1.9.0 every failure wrote
  notDownloaded and blamed the internet); when the website builder prints
  nothing a teacher can read - it could not be asked, or its copy predates
  `--state` and prints only the marker - preview.sh prints `mac.printed.unpack`
  itself, a literal the launcher test holds equal to the contract, and writes
  no state, so the blocks say "preview the course again"), under a lock in
  `/tmp/plantoir-swift-build-<uid>.lock` so two launchers never download it
  side by side (review S3; a lock whose holder has gone is taken over, and a
  wait longer than 20 minutes gives up with a line) - then compiles with one
  `docker run --rm --network none` mounting the course's `.swift-cache` at
  its own path (the builds-root rule; it is under `$HOME`, so Colima can see
  it). Its own output goes to `logs/swift-build-<pid>.log` and
  `logs/compile-<pid>.log` beside the cache - one per run, so two launchers
  never write into one file (implementation review N3); plan removes them
  after a day - not to the console: the console says "🦅 Making N Swift
  programs ready to run…" and, if anything went wrong, one plain line.
  **Nothing here ever stops the preview**: an image that could not be built
  (offline), too little room, or a compile that failed all leave the build to
  say, block by block, that a program is not ready (05 → Runnable Swift). No
  new progress marker (ruling Q3: it would move generated contract keys and
  Windows' suite); the app shows its usual building state. **It does print
  one trail line** (#635, v1.9.0), which is not a progress marker: after the
  teacher's sentence on every ending but "already there" - built, too little
  room, a wait for another launcher that gave up after its 1,200 s, or a
  failed build - `say_how_swift_got_ready` runs `swift_blocks.py got-ready`
  in the website builder, which reads this run's `swift-build-<pid>.log` and
  prints the `PLANTOIR_SWIFT:` line Windows prints
  (`codeRunnerBlocks.swift.mac`); the app records it as "Swift got ready on
  this computer" or "Swift could not be got ready" (`SwiftGotReadyReport`).
  Nothing is printed when the image was there, when another launcher built
  it during the wait, or when this copy carries no `support/swift`; `busy`
  is never printed on a Mac. If the website builder cannot be asked, the line
  is lost and the preview carries on. Only the build is timed, not the wait.
  A preview stopped while the image is building leaves no line at all: the
  launcher is ended before either ending prints. That is accepted because
  nothing finished and nothing is wrong with the Mac - the next preview builds
  again (Docker keeps the layers that completed) and prints the line then,
  and a trap to print `unpack` on the way out would record a teacher's own
  Stop as a failure.
  `scripts/test_swift_launcher_marker.py` cuts this block out and runs every
  ending with bash 3.2 and a stand-in `docker`. A scheduled
  publish runs the same step (ruling Q4), so its log carries the line too and
  `ScheduledDeploy.recordFolderProblems` records it. The one build that does NOT pass
  through it is `deploy.py`'s own rebuild for a different web address
  (`rebuild_for_production`, review N1), which runs `build_site.py
  --build-only` inside the container: it uses whatever a preview compiled,
  and a block it finds no program for ships not ready, said the same way.
  `preview.ps1` has the same step since v1.8.6 (#570), natively:
  `Invoke-RunnableSwift` plans, gets Swift ready the first time
  (`swift_windows_fetch.py ensure`, in the foreground, with a percent
  line) and compiles (`swift_windows_compile.py`) before `build_site.py`
  (12 → "Runnable Swift on Windows").
- Runs `build_site.py`, which (by default) ends by serving the site on
  the requested container port (8081–8084), with Quartz's live-reload
  websocket on port + 1000 (`--wsPort`) — the reason the container
  publishes both ranges. The reachable HOST address is the folder's
  probed block; `preview.sh` prints it.

#### A section being deployed cannot be previewed (#381)

Russell's decision 4 on #378: "a preview of a section cannot start AT ALL
while that same section is being deployed — from this window or another."
The rule, its cases and its sentences are `contracts/shared-rules.json` →
`previewWhileItsSectionDeploys`. Three layers refuse, and this is the one in
the launcher: the window refuses a deploy by its own copy of the app
([09](09-mac-app.md) → "A preview of the section this app is deploying"), and
other programs are refused by their work leases (#156).

**What it closes.** Read from code on 2026-09-29 (the #378 plan review), a
deploy typed at a command line — in Terminal, or by a Revise with Claude
session's own shell — writes no lease, so a preview pressed in a window while
it ran was not refused; and a `./preview.sh C S` typed at a command line was
refused by nothing at all.

**Where.** `refuse_a_preview_while_its_section_deploys`, between the
`PREVIEW WHILE DEPLOYING GUARD` markers in `preview.sh` only, called on a
SERVING run (not `--build-only`, not `--stop`) straight after the arguments
are checked and before anything changes: no builds link, no website builder
started, no workspace looked at or set up again. The first placement proposed
("just before the address is announced") was rejected by the plan review
(S4): by then a serving run may already have remade the workspace in a
deploy's host-side stretch — a token being read, the moment between its two
legs — pulling it out from under the deploy, which is the harm the rule is
for.

**What counts as a deploy of C/S**, read from the LIVE process table (`ps
-Ao pid=,ppid=,args=`), never from a remembered process id or a lease file.
Since #388 the table is read by `the_launchers_running` in the PROCESS TABLE
BLOCK, the one reader the owner check before a remake asks too (above, "One
reader of the process table"); what counts is decided here:

- `deploy.sh C S …` as the PROGRAM (the first word, or the script a shell was
  handed — a process whose text merely mentions it, such as a `claude -p`
  prompt or a `bash -c` wrapper, does not count; the wrapper's child does) —
  except when its own arguments carry `--reset-token`, `--logout` or `--help`,
  which deploy nothing; `--diagnose` DOES deploy (it prints more while it
  uploads). Only one working in THIS folder counts: its working directory is
  asked of `lsof -a -p <pid> -d cwd`, because this year's and last year's
  folders can hold the same course. One whose folder `lsof` cannot answer for
  still counts: a deploy of this very section is proved, only its folder is
  not. Since #737, though, only if `ps -p` still finds it running. A deploy
  that has ENDED between the table and `lsof` is skipped (see "A deploy that
  has just ended is not a deploy (#737)", below). The course and section are matched as the text the arguments of
  `deploy.sh` BEGIN with, one space between words and a space after the
  section ("AP CALC 2 "), by the one reader both checks share: a
  course code may hold a space, which `ps` shows as two words, and until #382
  the guard compared one word for the course, so no deploy of such a course
  refused its preview (the known gap #388 named). The trailing space is what
  keeps section 1 from matching `AP CALC 12`, and "begins with" is what keeps
  CALC from matching AP CALC; three `launcherCases` pin them. Runs of blanks
  in the course asked about count as one space, as `deploy.sh`'s own words
  are rejoined ("a course typed with two spaces…", #388 plan review 9). **A
  known gap, kept:** `bash -x ./deploy.sh C S` — a shell given a flag before
  the script — is not the program by this rule, so its preview is let through
  (fails open); `knownLimits` names it.
- a deploy set for later of C/S: any process whose arguments name its script,
  `ca.russellgordon.Plantoir.deploy.<CODE>.section<N>[.<folder id>].sh`
  (`<CODE>` as `ScheduledDeploy.sanitizedCode` writes it, the section bounded
  so `section1` is not `section12`, a `.log` being read not counted — now by
  both checks, since they share the one label rule). launchd
  runs `Plantoir --run-scheduled-deploy <that script> …` for the whole run,
  so its build leg counts too. A label naming ANOTHER folder's id is that
  folder's deploy; a label from before #237 names no folder and counts for
  any.

- a deploy's build leg, since #729: `preview.sh C S --build-only
  --for-deploy` as the program, in this folder by the same `lsof` and `ps -p`
  rule as `deploy.sh`. A Plantoir app (the window, the in-app assistant, an
  outside assistant's `deploy_section`) builds before its `deploy.sh` starts,
  and passes `--for-deploy` on that leg only
  (`MultiDestinationDeployRunner.buildArguments(…, forADeploy: true)`).

**Not a deploy: `preview.sh C S --build-only` without `--for-deploy`.** That
is the assistant's "rebuild the preview" (`AssistSiteWork.rebuildPreview`,
which passes `forADeploy: false`), or a build typed in Terminal. Counting it,
the #378 plan's first shape, rejected by its review (S3), would refuse every
preview of the section while the assistant refreshed it, with a sentence that
is false. Until #729 a deploy's build leg was the same line, so a preview
typed in Terminal during ANOTHER program's build leg was let through; the
flag closed that. **The gap left**, in the contract's `knownLimits`: a
preview typed in Terminal while another program REBUILDS the section. A
Plantoir program rebuilding holds a build work lease, which a preview typed
in Terminal does not read.

**N5: the label's course code, settled by pinning (#388).** Swift's
`ScheduledDeploy.sanitizedCode` keeps any letter or digit (`isLetter ||
isNumber`); the launchers keep `A-Z` and `0-9`. They agree on every code
either app can make, because `CourseCodeRule` refuses every non-ASCII
character (course-management.json's "CAFÉ" case, run by both apps), and that
agreement is now pinned twice: `previewWhileItsSectionDeploys.labelCodeCases`
(8 cases, run through the real awk `label_code` and through
`sanitizedCode`), and a mac test that walks the Basic Multilingual Plane and
fails if `CourseCodeRule` ever accepts a character the two rules label
differently — so allowing an accented letter for a French course name fails
the suite instead of quietly hiding that course's scheduled deploys from the
launcher. **Rejected:** changing Swift to ASCII (it would create a mac/Windows
difference — Windows' `TaskScheduling.cs` sanitizer is `IsLetterOrDigit`,
like Swift — and re-match old agents' labels for no teacher who can reach
it), and teaching the launchers Unicode letters (bash 3.2's BSD awk and a
per-user locale; fragile for nothing reachable). **Still reachable, since
#402 only by an OLD course:** until #402 the command-line wizard (`setup.sh` →
`setup_course.py`) checked a typed code only for a leading dot, so it could
make "CAFÉ", "C++" or "A;B". It now asks `CourseCodeRule` whole
(`course-management.json → courseCode.commandLine`, below), so what is left is
a course made at the command line before #402, or a folder given a
`course_config.json` by hand. For THIS guard such a course fails open: a deploy set for later of it is not recognised by
the label look, and `deploy.sh`'s own row is still recognised by its words.
**For the owner check before a remake it fails the DAMAGING way** (#388
implementation review S3, measured with a pretend `ps` on the branch and on
dev alike): the label rule cannot match `É`, so a scheduled publish of
"CAFÉ" in the moment only its runner is left reads as gone and can be ended;
and `+` is read back as a space, so even a live `deploy.sh C++ 1` reads as
gone. Work holding `;` or `\` — either of which would shift the places'
numbers onto OTHER courses' work, measured: a live preview of another course
declared gone — is answered every piece owned instead (a
`whatCountsAsRunning` case for each, and their must-fails). Recorded in both
contracts' `knownLimits`, narrowed rather than removed: #402 made the
command-line setup apply `CourseCodeRule`, and the guards stay, because a
course that already carries such a code keeps working (it is renamed in the
app). #402 rejected the launchers refusing the codes as well: an existing
course would stop previewing and publishing, and its scheduled publishes would
start failing — a certain failure to close a narrow race — for a second copy of
the rule in bash 3.2 and PowerShell.

**An unreadable process table lets the preview THROUGH** — the opposite of
the look before a workspace is remade (above), on purpose. There, failing open
costs somebody's publish, so an unreadable table counts as "owner running".
Here, failing closed would refuse every preview for as long as `ps` fails,
which is the "blocked until a restart" #378 was about; the window's check and
the leases still stand when this one cannot see. "Unreadable" has ONE meaning
for both checks since #388: `ps` fails, or it answers with a table that does
not list this very run — the guard used to believe such a table; now it lets
the preview through ("a process table that does not list this run…").

This run's own ancestors and descendants never count — the one reader's
rule, so the same for the owner check before a remake (#378): a shell that ran `./deploy.sh C S
&& ./preview.sh C S` carries both commands' words after its deploy has ended.

**What it says, and writes.** `sentences.launcher` (the course and section,
"is being deployed right now, so it cannot be previewed until that has
finished", then "Nothing was changed."), exit 1, and the trail line
`launcherLineWhenItsSectionIsBeingDeployed` under `build declined, course
busy elsewhere`, written by the launcher itself so a refusal typed at a
command line is on the trail too. The app lifts the first line into the
panel (`FailureExplainer.sectionIsBeingDeployedExplanation`).

**Tests.** `scripts/test_preview_while_deploying.py` runs every
`launcherCases` case against the real guard, cut out between its markers,
with a pretend `ps` and `lsof`; must-fails measured 2026-09-29: counting
`--build-only` as a deploy, refusing on an unreadable table, matching the
course without the section, skipping the folder check, dropping the call, and
dropping this run's family each turn a named case red; and (#382) comparing
one word for the course, or dropping the space after the section, turns the
spaced-course cases red, and matching the text ANYWHERE in the arguments
(`index(…) >= 1` for `== 1`) turns "a course that ENDS another's code is
another course" red (CALC 2 inside `deploy.sh AP CALC 2`). Checked once against
the real process table too: a `deploy.sh ICS4U 2` sleeping in a scratch
folder refused `preview.sh ICS4U 2` there with no engine call made, while the
same deploy in ANOTHER folder, and a `--build-only` run, went on.

Since #388 the harness pastes the PROCESS TABLE BLOCK in before the guard,
and the must-fails were re-run against the ONE reader on 2026-09-30, each
applied to all three launchers' copies: one word for the course, no space
after the section, matching anywhere, a label rule without `.sh`, a label
code that keeps `.`, and no check that the table lists this run each turn a
case red in BOTH contracts (`launcherCases` and `whatCountsAsRunning`);
dropping the ancestor walk turns the guard's family case red and dropping the
descendant walk the owner check's; dropping the whitespace collapse turns "a
course typed with two spaces…" red; and moving the block into the PREVIEW
PORT BLOCK turns `TheRealPreviewUpToItsGuard` red (the real `preview.sh`
printed `REACHED` with the deploy running).

#### A section being deployed cannot be deployed again (#439)

Decided by Russell on 2026-10-04 (issue
[#439](https://github.com/russellgordon/plantoir/issues/439)): a deploy of a
section refuses, before anything is changed, while that same section is still
being deployed in this working folder. The rule, its 23 `launcherCases`, its
sentences and its limits are `contracts/shared-rules.json` →
`deployWhileItsSectionDeploys`; the run's side is in
[07](07-deployment.md) → "Set again while the run works (#409)".

**What it closes.** Setting a section's deploy again while its run works ends
that run's app (the boot-out #237 relies on), and the script the app started
carries on by itself — a "leftover run". Its leases name the app that was
ended, so they read as stale, and nothing else refused: the window's Deploy,
an assistant's deploy, a deploy typed in Terminal, or the newly set run could
build and upload the section on top of it.

**Where.** `refuse_while_this_section_deploys`, between the `DEPLOY WHILE ITS
SECTION DEPLOYS GUARD` markers, identical in `deploy.sh` and `preview.sh`
(`scripts/test_deploy_while_its_section_deploys.py` holds the copies equal).
`deploy.sh` asks on every run that deploys (not `--reset-token`, `--logout` or
`--help`); `preview.sh` asks on a `--build-only` run only (a deploy's build
leg or a rebuild) and never on a serving run, which is #381's guard above. Both ask after
the arguments are checked and before anything changes, and both exit 1.

**What counts**, read from the live process table through the one reader
(`the_launchers_running`), never from a remembered process id or a lease:

- **a deploy set for later of C/S whose script is the PROGRAM**: the reader
  prints `program=1` for a `scheduled` record when the label's script is the
  first word, or the script a shell was handed, and `0` for the app's own
  `--run-scheduled-deploy` line. The script lives under
  `~/Library/Application Support/Plantoir/scheduled/`, and `ps` splits that
  path at its space, so the label is found in a word after the shell's, not
  only in word 2 — the case "under Application Support (a path with a space)"
  pins the damaging direction. The app's line alone does NOT count: that run
  is still waiting for the course (#156's ten minutes), possibly for the very
  window whose deploy would then be refused half-way. A label naming another
  folder's id is that folder's; a label from before #237 names none and counts.
- **`deploy.sh C S` for this section in this folder** (the "Terminal pair",
  director's ruling 9), counted as #381 counts it for previews: the program,
  its working directory asked of `lsof`, still counted when `lsof` cannot say
  of one that is still running, not counted when it has ended since the table
  was read (#737, below), and not counted when it only clears a token or
  prints its help.
- **another BUILD of the section, since #729** (Russell's ruling on #729,
  2026-11-12, and the director's answer to the plan review's M7 the same
  day): `preview.sh C S --build-only` as the program, in this folder by the
  same `lsof` and `ps -p` rule, and not `--stop`. Two builds of one section
  clear and fill the same folder and the first one fails; that was the
  failure #706's reproduction measured. `--for-deploy` decides only the
  WORDS. With it the record is a deploy's build leg and counts as "another"
  ("already being deployed"); without it, it counts as "building" ("already
  being built", `sentences.launcher.buildingDeploy` and `.buildingBuild`).
  "later" wins over both, and "another" over "building", so a `deploy.sh`
  beside its own rebuild (which carries no `--for-deploy`) is said as a
  deploy. A serving preview's build is NOT counted: the table cannot tell a
  preview still building from one serving, and counting every open preview
  would refuse the window's own Deploy whenever the section's preview was
  open (`knownLimits`). Two builds started by the SAME app are counted: the
  window's deploy and the in-app assistant's rebuild are both children of
  the one app, brothers rather than ancestor and descendant, so the family
  rule does not hide one from the other (the case "two builds started by the
  same app are not one family").
- **Never this run itself or its ancestors.** A scheduled run's own legs are
  its script's children, and a folder deploy reruns `preview.sh --build-only`
  under its own `deploy.sh`; the reader's `mine` walk leaves both out. A
  second script of the SAME label that is not an ancestor — the newly set
  run's leg while the leftover works — does count.

**A deploy that has just ended is not a deploy (#737, v1.9.1).** Both
guards read the table and then ask `lsof` for each `deploy.sh C S`'s working
folder. A `deploy.sh` that EXITS between the two looks leaves `lsof` nothing
to answer. Under the rule "one whose folder cannot be asked counts", that run
counted, in ANY folder, so a short deploy of the same course and section
ending anywhere on the Mac at the wrong moment refused this one with
"already being deployed".

- **Measured** by the #668 second-fixes review, and again for #737, on this
  Mac (M4 Pro, macOS 26.6): `scripts/test_deploy_sh_destination.py` passes
  alone, but with three loops of short-lived `deploy.sh ICS3U 1 --target
  netlify` running in folders of their own it failed **20 of 20** runs
  (all "already being deployed"). With the fix, the same file and three
  other deploy test files pass beside those loops: see the closing comment
  on #737 for the runs.
- **The fix.** When `lsof` says nothing, the guard asks `ps -p <pid> -o pid=`.
  If that finds nothing, the process has ended and is skipped. If it finds
  it, it counts, as #381 decided. The fix is in `what_is_deploying_this_section`
  (identical in `deploy.sh` and `preview.sh`) and in #381's
  `refuse_a_preview_while_its_section_deploys`, which had the same race.
- **Rejected:**
  - `kill -0 <pid>`, which the review suggested. It also FAILS for a process
    of another account that is still running (EPERM), and that is the case
    `lsof` cannot answer for which #381 counts on purpose.
    `test_deploy_while_its_section_deploys.py` pins `ps -p` and still forbids
    `kill -0` in the guard.
  - Dropping the "cannot be asked counts" rule, which would let a live
    deploy of this very section through whenever `lsof` failed.
  - A shared contract case. This is the mac's two-look mechanics. Windows'
    guards read one Win32_Process snapshot and take the folder from the
    script's own path on its command line, so they never ask a second
    question that a process can exit in front of.
    `endedAfterTheTableWasRead` in the Python tests carries it instead.
- **The tests' trail.** The four deploy test files the review named
  (`test_deploy_sh_destination`, `test_deploy_non_interactive`,
  `test_deploy_sh_questions`, `test_deploy_token_refusal`) set
  `PLANTOIR_TRAIL_DIR` to a temporary folder, so a refused run in a test
  never writes the real activity log. Since #738 every test file that runs
  a launcher does it the same way, through `scripts/launcher_test_trail.py`
  ("Python tests and the trail", below).

**The table cannot be read: let it through.** Not for #381's reason (the
leases do NOT cover a leftover run — that is the fault): failing closed would
refuse every deploy, and every scheduled run's own legs, for as long as `ps`
fails.

**What a teacher reads.** `deployWhileItsSectionDeploys.sentences.launcher`
→ `laterDeploy` when a scheduled deploy's run is in the way (`laterBuild`
from the build leg), `anotherDeploy` / `anotherBuild` for the Terminal pair
and a deploy's build leg, and since #729 `buildingDeploy` / `buildingBuild`
when another build is in the way; each is followed by "Nothing was changed."
It names WHAT is deploying because after a re-set the app shows only the new
time. Since #835 (Russell, 2026-11-13) it names it as "a scheduled deploy
that is still running", and the trail line as one that "was still running".
Until then it said "a deploy that was set for later", and Russell read the
same phrase on the greyed Deploy as "having a deploy scheduled stops me
deploying". A schedule that has not fired holds nothing and refuses
nothing: only its run, while it works, is in the way, so every sentence that
names it says that it is running. `scripts/test_deploy_while_its_section_deploys.py`
→ `AScheduledDeployIsNamedAsRunning` checks each of them in the contract and
that neither launcher still prints "set for later". Rejected: keeping "set
for later" (the reading Russell met) and "is being deployed right now"
(false after a re-set). The window lifts that line into its failure explanation
(`FailureExplainer.sectionDeployRefusal`); the in-app and outside assistants
say `deployRefusedWhileALaterDeployWorks`,
`deployRefusedWhileItsSectionDeploys`, or (#729, another build in the way)
`deployRefusedWhileItsSectionIsBeingBuilt` instead of "did not finish" when every
leg that ran was refused this way, and instead of "could not be built" when the
build leg was (a refused `--build-only` run exits 1 like a broken build, so
`MultiDestinationDeployRunner.answerWhenTheBuildDidNotFinish` asks for the
refusal first, for both assistants). An outside assistant's
`rebuild_preview`, and the rebuild after its `publish_pages` /
`unpublish_pages`, run the same `--build-only` leg; there the answer says what
was already done and then the launcher's own build line, lifted as the window
lifts it, and never "the output is in that section's window"
(`deployWhileItsSectionDeploys.refusedBuildAnswers`, #471). Both apps do this
since 2026-10-08 — Windows first, the mac the same day
([10](10-local-ai-assistant.md) → "A rebuild the launcher refused is said as
the refusal, on the mac too"). The launcher writes its own trail line, under
"build declined, course busy elsewhere" (`launcherLineWhenItsSectionIsAlreadyBeingBuilt`
since #729 for another build).

**What #729 measured and rejected.** Measured on this Mac (M4 Pro, macOS
26.6, 2026-11-13) against the real guard cut out of both launchers, with a
pretend `ps` and `lsof`: the old guard let all four new refusing shapes
through (a deploy's build leg refusing a deploy and a build leg, a rebuild
refusing a deploy and a build) and the new one refuses each with the right
words in both copies; a run listed with exactly its own words (`preview.sh
ICS4U 2 --build-only --for-deploy`, parent the app) is never refused by
itself; a build that ends between the table and `lsof` is skipped. Rejected
(`deployWhileItsSectionDeploys.rejected`): counting only a deploy's build leg
and letting a plain rebuild through (the plan's first shape), because a
`deploy.sh` typed in Terminal held no lease (until #829) and its build broke the
rebuild's; an environment variable instead of an argument, because `ps -Ao
args` does not show the environment; passing `--for-deploy` from the
scheduled wrapper, whose own script is already in the table and counts as
"later". On a Mac where two copies of Plantoir of different ages open the
same folder (a developer's Debug build beside an installed copy; working-on-plantoir/03-toolchain-and-its-traps.md,
Trap 2), the newer copy's `--for-deploy` can meet the older copy's
`preview.sh`, which answers "Unknown option"; a teacher has one copy.

**After the #729 implementation review.** Three changes, each with cases
that fail on the code before them.

- **Another account's work never counts (L-a1).** `ps -Ao` lists every
  account's processes, and `lsof` cannot read another account's working
  folder. Until this change the guard read "folder unknown" as "counts", so
  another account's build or deploy of the same course code and section
  refused this teacher's, in every folder. The reviewer measured that with a
  pretend table. Now, when `lsof` says nothing, the guard asks `ps -p <pid>
  -o uid=`. Nobody: the process has ended (#737), skipped. Another uid: its
  folder is another account's, skipped. This account: it still counts, as
  #381 decided, because a deploy or build of this very section is proved and
  only its folder is not (`lsof` can fail for a process in the middle of an
  `exec`, for example). All three guard copies say so; the three PROCESS
  TABLE BLOCKs are unchanged. Tests: `otherAccount` in the pretend table
  (`test_another_accounts_work_never_refuses_this_one`, and the #381 guard's
  twin), and `test_this_accounts_work_whose_folder_cannot_be_read_still_counts`.
- **Two builds at the same instant both refuse (L-a2).** Measured by the
  reviewer with real processes (each run the guard, then a 2 s sleep), M4
  Pro: started together, BOTH refused 20 of 20; started 50, 100, 200, 400 or
  800 ms apart, exactly one refused, 10 of 10 at each. The overlap never gets
  through. What a teacher sees is the refusal ("…is already being built…" or
  "…already being deployed…"), and a second press goes ahead once the other
  is gone. No tie-break was added: a provably right one needs an order both
  runs agree on, and the process table gives none (a start time ties at the
  same second, a process id wraps). Two `deploy.sh` runs had this shape
  before (#439). `deployWhileItsSectionDeploys.knownLimits` says so.
- **A deploy's build leg says "deployed" (L-a3).** `preview.sh` with
  `--for-deploy` asks the guard with the leg `deploy-build`. When another
  BUILD is in the way it prints `buildingDeploy` ("…cannot be deployed until
  that has finished.") rather than "cannot be built again", because the
  teacher pressed Deploy. With a deploy or a deploy set for later in the way
  it keeps the build leg's words (`anotherBuild`, `laterBuild`), and its trail
  line says `build`. Two `launcherCases` pin it.

**Rejected** (`deployWhileItsSectionDeploys.rejected`): leases naming the
script's process id (misses Terminal, leaves a gap, touches a shared format);
refusing or deferring a re-set while the run works; letting the run survive a
re-set as Windows' does, which reopens #237's "never briefly two agents";
counting the app's line. **Known limits**: a leftover run that hangs refuses
that section until it ends, and nothing in the app ends it — logging out or
restarting the Mac does; and a scheduled run does not wait for a deploy typed
in Terminal (its legs are refused and it is recorded as stopped).

**Windows (#467).** The same guard is in `deploy.ps1` and in `preview.ps1`'s
build leg, asked at the same points and printing the same lines, from
`Win32_Process`. All 36 `launcherCases` run there (`test_launcher_rules.ps1`
section 5), the 13 #729 added and the one it changed among them, since
Windows' #828 (828a, 2026-11-13): `preview.ps1` takes `--for-deploy`, the
block counts `building`, and the app passes the flag on a deploy's build leg
only. The four cases once marked `appliesOn: ["mac"]` hold on Windows as
written. Windows' run has the mac's split as well: Task Scheduler starts
`Plantoir.exe --run-scheduled-deploy "<task name>"`, which waits for the
course and THEN runs its wrapper as `powershell.exe -File`. And a task set
since #309 carries its folder's id. Its own limit (a deploy run inside another
process is not seen) and what was rejected are in the Windows section of this
page, under "A section still being deployed is not deployed again".

#### A deploy typed in Terminal takes a work lease (#829)

Since v2.0.0 ([#829](https://github.com/russellgordon/plantoir/issues/829)).
The app greys Deploy for a course another program holds a build, publish or
preview lease on (#729, [09](09-mac-app.md) → "Deploy waits for another
program (#729)"). Until #829 a `deploy.sh` typed in Terminal held
none, so the button stayed pressable and the press was refused only by the
guard above, in words. Measured before the change, with the real `deploy.sh`
deploying to a folder in a scratch working folder and a stand-in build that
listed `courses/.internal/activity` during the deploy's own build: no activity
folder during the deploy or after it.

**What it does.** Between the `WORK LEASE BLOCK` markers in `deploy.sh` only,
called straight after the #439 guard lets the run through and before anything
changes: `take_the_work_leases` writes `<COURSE>.build.<pid>.lease` and
`<COURSE>.publish.<pid>.lease` for the script's own process, each through a
`.writing` file and a rename, in `contracts/file-formats.json` →
`workLease`'s six lines: the pid; `ps -o ucomm`, which is `bash` (the same
`p_comm` the readers compare against); the moment to the second, written
`…T08:05:24.0000000Z`; the start in WHOLE seconds; an empty line 5; and
`sections <N>=<moment>`, so only that section's Deploy greys. It makes
`courses/.internal` and its `activity` folder only if they are missing, and
`give_back_the_work_leases` removes the leases by their own paths and those
folders if they are left empty, so a launcher test's working folder ends as it
began. The rule and its nine cases are `shared-rules.json` → `workLeases
.launcherLeases`.

**The start is read in UTC.** `ps -o lstart` prints local time with no zone,
and `date -j -f` parses it in local time. In the hour the clocks go back that
text names two seconds an hour apart: measured by the #829 implementation
review with `TZ=America/Toronto`, a process started at 01:30 EST (1793514600)
was read as 01:30 EDT (1793511000), so its lease would read as GONE for the
deploy's whole life. Both calls in `work_lease_start_of` carry `TZ=UTC0`.
`scripts/test_deploy_sh_work_leases.py` holds it with a fixed clock: a
stand-in `ps` that prints that one second in whatever zone it is given, the
function run under `TZ=America/Toronto`; on the file before the fix it reads
1793511000.

**No start, no lease.** When `work_lease_start_of` prints nothing (`ps` or
`date` failed), the run takes no lease rather than writing an empty line 4.
A lease with no start is judged on its name alone (`workLeases.liveness`,
the case "a bash lease with an EMPTY start"), so any later `bash` handed the
same id would grey Deploy for its whole life; the review measured exactly that
(a recycled `bash`, line 4 empty: alive). Taking none errs the way `deploy.sh`
did before #829: Deploy stays pressable and the guard refuses in words. The
case "its own start cannot be read" holds it.

**A course it cannot find takes nothing.** The Fable sweep of #829 (F1)
measured the block alone with course `NOSUCH`: it wrote
`NOSUCH.build.<pid>.lease` and both trail lines before "Course folder not
found" refused the run further down. Since then the call refuses a code with no
folder in `courses/` first, with the same refusal
(`refuse_a_course_folder_not_found`, one function for both places), so it
leaves no lease and no line; and `take_the_work_leases` takes none for a code
holding a slash, since a lease is named after it. Only when `courses/` exists:
a run in a folder with no `courses/` takes no lease anyway and is still
refused where it always was, after the recipe check, which
`test_deploy_non_interactive.py` relies on. The case "a course code with no
folder in courses/" holds it; the test is red on f36e40783 (the trail held
the two lines).

**What a window's Preview is told while it runs.** The deploy's build lease
names its section, so a Preview of that section in a window is declined at the
LEASE layer before `preview.sh` is reached
(`previewWhileItsSectionDeploys.layers.lease`). Read from the code and the
pure decision compiled alone (`WorkLeaseFiles` with `ProcessLiveness`, fed
the block's exact lease body): until the sweep's fixes it was told
`wording.sectionIsBeingBuiltElsewhere`, which names an assistant, another
copy of Plantoir and a scheduled deploy, and not a deploy typed in Terminal.
It is now told `wording.sectionIsBeingDeployed`, the sentence this app's own
deploy of the section is told with, whenever another program's publish lease
names the section (`previewWhileItsSectionDeploys.leaseCases`, five cases).

**On the trail.** When it takes the leases, `deploy.sh` writes one line
through `note_on_the_trail`, and one more when it gives them back
(`activityTrail.mustRecord` → "task started" →
`launcherLineWhenADeployRunningOutsidePlantoirHoldsItsSection`, and "task
finished" → `launcherLineWhenItLetsItsSectionGo`; course code and section
only). A forgotten Terminal window sitting at one of `deploy.sh`'s questions
now greys that section until it is closed, and "Deploy was grey all
afternoon" needs a line to start from (CLAUDE.md rule 5, the review's I2). A
deploy the app started writes neither line, so nothing is written twice: the
app sets `PLANTOIR_LEASES_HELD_BY` to its own id on every launcher it starts
(`HelperPrograms.environment`), and each line is left out while that process
is running. When it has ended by the time the leases are given back, the second
line is written alone (#962): that run was greying the section, and the app's
own "started deploy.sh" line will never have a finish. `kill -9` writes no second line, and its lease reads as gone
at once.

**When it takes none.** For `--reset-token` and `--logout` (nothing is
deployed) and for `--plans` (course-wide sharing, left as it was).

**Whoever starts it, and whose lease it is (#962).** Until #962 a `deploy.sh`
the app started took none, because each door of the app that runs it (the
window, the in-app assistant, `--mcp-stdio`, a deploy set for later) already
holds both leases, and a second pair under the child's id would have been a
stranger's to the app. The answer was read once, when `deploy.sh` started. A
leftover run (#439) is one whose app was ended while its script carried on,
usually while `deploy.sh` was already running, so it held no lease for the
rest of its run (measured by the #829 implementation review: the holder killed
during the deploy's build, leases held `[]`), and Deploy stayed pressable.

Now `deploy.sh` always takes them, and the app asks the process table whose
child a holder is, at the moment it reads the leases
(`ProcessLiveness.descends`, `workLeases.ownDescendants`): a lease whose holder
this program started, directly or through a script it started, is its own.
**The walk up stops at the first Plantoir program it meets**, the holder itself
included: if that is not this program the lease is another's, even when this
program started that one. On Windows the window's assistant is a child process,
`plantoir-mcp`, whose build lease is what keeps the window from building the
same course at the same time, so "any descendant" would have let two builds into
one folder. A Plantoir program is known by the name the process table gives
(`ownDescendants.plantoirPrograms`: `Plantoir`, `plantoir-mcp`), and a name that
cannot be read counts as one. No way was found for a second Plantoir to be the
app's child on the Mac, so nothing changes there. When
the app is ended, macOS hands its launcher to launchd at once, so the launcher
is nobody's child, and its leases grey Deploy with nothing for the script or
the next Plantoir to do. That holds once `deploy.sh` is running. A scheduled
run builds first (`preview.sh --build-only`), which takes no lease, so when the
app is ended during that build Deploy can be pressed until `deploy.sh` starts,
and the press is refused in words, as before. A parent that started after its child is not its
parent (the id was handed on); macOS cannot show one, Windows can. The rule
sits in `WorkLeaseFiles.everyLeaseHeldElsewhere`, the one reader, so the Deploy
button, the declines, a scheduled deploy's wait and the update gate all follow
it. Another copy of Plantoir reading the folder counts both pairs as another
program's, which they are.

**Given back on every way out a trap sees.** A later `trap … EXIT` replaces an
earlier one, so the two EXIT traps set after the leases (the getting-ready
turn's, identical in the three launchers, and the token hand-off's) give them
back too, through a `declare -F` guard that does nothing in `setup.sh` and
`preview.sh`. ^C is made an ordinary exit 130, as the token block already did,
because bash 3.2 runs no EXIT trap when a foreground command dies of a ^C sent
to the group; SIGTERM and SIGHUP stay untrapped, so bash still ends at once and
runs the EXIT trap (the app's Stop is SIGTERM to bash). Measured by
`scripts/test_deploy_sh_work_leases.py`: a normal end, a failed deploy, ^C to
the group, SIGTERM and SIGHUP to bash alone all leave nothing.

**kill -9.** No trap runs, so the leases stay, naming a process that is gone.
`workLeases.liveness` gained one rule for them: a start with no point in it is
compared on its whole seconds, because a shell cannot read its own start more
finely (`ps -o lstart` is to the second, and `sysctl -b kern.proc.pid.<pid>`
answers "unknown oid" on macOS 26.6). Measured on this Mac (Apple M4 Pro,
macOS 26.6) with `ProcessLiveness` compiled alone beside a harness: a bash
that took its leases with the block's own functions was read ALIVE 20 of 20
times while it ran and GONE 20 of 20 after `kill -9`; with the rule before
#829 (the start compared as text) it read GONE 5 of 5 while it ran, so the
button would never have greyed. The second `ps -o lstart` gives was the
kernel's `p_starttime.tv_sec` 20 of 20.

**Rejected.** Line 4 left empty (judged on the name alone, an id handed to any
other `bash` would grey Deploy for that process's life); reading the
microseconds with perl or osascript (not a launcher's tools, and no host
Python on a teacher's Mac); deciding from
the variable whether to take the leases (#829's first build; the app it names
can end later);
leases from `preview.sh --build-only` typed in Terminal too (not #829's case;
the guard still refuses it in words). Known limits: the moment is to the
second, so an app lease taken later in the same second reads the Terminal
deploy as earlier and backs off, which is the safe direction; the help
sentence names the programs a lease used to come from and not a deploy typed
in Terminal (a question for Russell on #829).

**Windows (#956, #962).** `deploy.ps1` takes the same two leases, after its
#467 guard and its "Course folder not found" refusal, and gives them back in one
`finally` that covers the rest of the script, so an `exit`, an error and ^C all
pass through it. Its start is written as the app writes one, to the microsecond,
so nothing there needs whole seconds; the reader compares a start with no point
on its whole seconds all the same. `LauncherEnvironment` hands every launcher
`PLANTOIR_LEASES_HELD_BY`. The reader is `WorkLease.HolderIsOwn`, asked for every
lease file read (`WorkLease.Others`), with parents and names from one Windows
snapshot of the process table (`ProcessTable`) and the starts compared at every
step. When it gives its leases back `deploy.ps1` asks again whether the Plantoir
that started it is running, and compares that program's start as well as its id,
because Windows hands ids on sooner. The leases hold the section they name for
another program (#868). As it takes the two leases and as it gives them back it touches
`%LOCALAPPDATA%\Plantoir\lease-notice\changed` (`Send-LeaseNotice`, #1152), which
tells every open Plantoir to read the leases again; it never makes that file, since
Plantoir does, and with none nobody is listening
([12](12-windows-app.md) → "Another program's deploy is followed live"). Pinned by
`LauncherLeaseTests`, which runs the real `deploy.ps1`, and `LeaseNoticeTests`.

**A cancelled deploy on Windows.** The app's Cancel sends ^C through the pseudo-console
and ends the run two seconds later if it is still going (`ScriptRunner.CancelByUser`).
Measured in a Windows 11 VM on 2026-12-23: while `deploy.ps1` was building the site
again through `preview.bat`, ^C ended the build and then `cmd.exe` asked "Terminate
batch job (Y/N)?" and waited, so `deploy.ps1` never reached its `finally`, was ended
two seconds later, and both lease files stayed. So `deploy.ps1` starts `preview.ps1`
itself, and a cancelled one ends in about 0.2 s. Windows PowerShell exits 0 when ^C
ends it, so `MultiDestinationDeployRunner` never counts a cancelled leg as deployed,
whatever it exited with. A run that still has to be ended outright cannot remove its files, so whoever
started it does once it has ended, by its process id and while its handle is open:
`ScriptRunner` for the window, `LauncherRunner` for the assistant's server
(`MachineWork.SweepLeasesOf`, which never throws: it runs while the run's end is still
being told). A run typed in a terminal, a scheduled one, or Undo's upload of one page
(`UndoOnePageLauncher`) that is ended outright still leaves its two files; every reader
takes them as gone.

#### Before building, preview.sh makes sure this Mac can reach the builder (#234)

Between finding the address and announcing it, `preview.sh`
(`announce_the_preview_address` → `this_mac_can_reach_the_builder`) opens a
connection to `127.0.0.1:<the announced HOST port>` —
`curl -q -s -o /dev/null --noproxy '*' --max-time 1`. Nothing is served inside
the builder yet, so a healthy Mac answers with an empty reply (curl exit 52)
and the preview goes on exactly as before. **Only a refused connection (exit
7) on every try stops it**: 20 tries 0.5 s apart, about ten seconds, or 60
tries (about thirty) when THIS run started the builder's virtual machine. It
then prints `previewPorts.whenThisMacCannotReachTheBuilder.sentence`, writes
`launcherLineWhenThisMacCannotReachTheBuilder` on the trail under the existing
"preview did not appear" event, and exits 1 before building. The numbers and
ten cases are in `contracts/app-rules.json` →
`previewPorts.whenThisMacCannotReachTheBuilder`; `scripts/test_preview_reach.py`
runs every case against the launcher's own functions, with docker, curl and
sleep stubbed.

**Why.** The fault is #225's (see `09-mac-app.md` → "A preview that never
appears"): a Mac whose builder has stopped handing NEW addresses through
(`ssh … -O forward` exit 255, fixed only by a restart) built a preview for
about two minutes (109 s on the Mac that met it) and the app then waited 45 s
more before its alert. Asked before the build, the same fault is found in
about ten seconds with nothing built. The app needed no change: an exit 1 with
no address announced is #235's shape, so the run ends with the launcher's
sentence in the window and `PreviewReachability` never starts a wait.

**It fails OPEN, deliberately.** Every answer but 7 goes ahead — a page (0), an
empty reply (52), a timeout (28), no curl at all (127), anything —
because none of them proves the forward is missing, and #225's check after the
build is still there behind it. A listener that is NOT the forwarder (another
program took the port after the workspace was made) answers too, so this
check cannot see it; since #310 the look below asks whose the listener is.
**Do not tighten this to require a real page**: nothing is served before the
build, so that would refuse every healthy Mac.

**Why a connection and not `lsof`.** Measured on the development Mac
(Apple silicon, Colima vz aarch64, 2026-09-25): curl to a forwarded port with
nothing inside answers 52 in 0.01–0.03 s; to a port nothing listens on, 7 in
0.01 s; `lsof -iTCP:<port> -sTCP:LISTEN` takes 0.228 s. Worse, `lsof` run as
the teacher sees only the teacher's own programs: a root-owned listener (:88,
`kdc`) is invisible to it and answers curl. A forwarder owned by anybody else
would read as missing and refuse a healthy Mac. All 48 host ports published by
six running workspaces had a listener. (Since #310 `lsof` is asked below, but
only for which listeners are THIS account's own, under an engine whose
forwarder always is.) `-q` comes first so the teacher's
`~/.curlrc` is never read, and `--noproxy '*'` so a proxy setting cannot
answer for this Mac.

**The retry is a bounded re-asking of the real question, not a settle-delay.**
A healthy Mac answers on the first try; #225 measured the listener appearing
0.10–0.24 s after the builder is created or started (0.15 s under load). The
bound is for the one case **nobody has measured: the first address after the
builder's virtual machine starts cold.** That is not rare — since #220,
quitting Plantoir stops the VM when nothing else uses it, so it is the first
preview of most days — which is why a run that started the VM
(`ensure_container_runtime` sets `THIS_RUN_STARTED_THE_BUILDER` on every
path past its "already running" return) allows 60 tries. The assignment, and
the `""` before the call, are in all THREE launchers' copies, although only
`preview.sh` reads the flag: the first-run code from `_download()` to the
`ensure_container_runtime` call is one text in all three, and #263's test
holds it identical — a line in one copy only would turn that red. Measuring it would have meant a throwaway second Colima
profile on Russell's Mac; the director ruled that out, so the number stays
unmeasured. Instead, **a run that needed more than one try says so in the
console** (`reachedAfterRetrying`, "…took N tries"), so the next transcript a
teacher sends carries the figure the bound rests on.

**No gate exercises the probe against a real forward.** Every `preview.sh`
that `verify.sh` runs is `--build-only` (or `--stop`), and `--build-only`
returns before the question is asked; `scripts/test_preview_reach.py` stubs
curl. A serving preview was checked by hand in the implementation review
(2026-09-25): `./preview.sh EXC2O 1 --image quartz-teacher:dev-test
--non-interactive` against a real Colima forward announced
`http://localhost:8241/` on the first try, with no "took N tries" line. Five
real Colima forwards with nothing inside answered curl 52 in 0.031–0.035 s;
a listener that accepts and closes answers 56, one that never answers 28 —
both go ahead.

**Rejected:**
- *`lsof` as the probe* — above: slower, and blind to listeners the teacher
  does not own.
- *A check in `setup.sh`, at the builder's creation* (the issue title's literal
  reading) — it would not have fired on the night: all three previews met a
  builder that was already running, and `run_container_with_mount()` is reached
  only on create or recreate. Setup is also exactly the unmeasured cold start.
- *One probe* — the cold start is unmeasured, so one refusal is not proof.
- *Skipping the check when this run started the VM* (the fault is an OLD VM
  refusing NEW forwards) — a VM broken from birth would then build for minutes
  first; the longer bound covers both.
- *Asking inside the builder first* — before the build nothing is served
  there, so it proves nothing; that stays #225's question, after the build.
- *Checking the live-reload port (+1000) too* — a Mac that refuses new forwards
  refuses both, and stopping a preview over live-reload alone is a heavier
  answer than the fault.
- *A `failureExplanations` case or an app alert* — as for #280's
  `whenNoBlockIsFree`, the launcher's own sentence is what a teacher reads, and
  a case would turn Windows' suite red for a failure its app cannot produce.
- *Putting it in the shared PREVIEW PORT BLOCK* — only `preview.sh` announces
  an address; the block is left byte-identical across the three launchers.

**Windows** has nothing to mirror: `preview.ps1` serves on the PC itself, so
there is no forward to lose. If a preview there ever sits behind a forward
(WSL2's relay has the same failure class), probe with a CONNECTION, not a
listener list.

#### Before building, preview.sh makes sure the address is this account's own (#310)

Right after the reach check passes, and before anything is announced or
built, `announce_the_preview_address` asks `held_by_someone_else <host port>`
— under Colima only (`the_engine_forwards_from_this_account`, the same gate
the look before a start uses). It reads ONE kernel list (`netstat -an -p
tcp`) and ONE list of this account's listeners (`lsof`), and the address is
somebody else's when **the kernel has more listening sockets on that port
than this account owns**, and this account's list is not empty. On a healthy
Colima Mac the counts are equal: the forward is this account's own `ssh`
(measured). The cases, with harness-readable fields, are
`contracts/app-rules.json` → `previewPorts.whenAnotherAccountHasTheAddress.cases`;
`scripts/test_preview_reach.py` → `WhoseAddressItIs` runs every one with
`netstat`, `lsof`, `docker` and the remake stubbed as shell functions (the
harness's PATH is the real one, so a program stub would let the real
`netstat` in), and `scripts/test_port_blocks.py` →
`TheLookBeforeTheAnnouncement` runs the real remake behind it.

When it is somebody else's: the ♻️ lines, `remake_the_workspace`, and only
after it RETURNS the marker
`PLANTOIR_PREVIEW_ADDRESS_HELD: remade <port> <course>/<section>` (a remake
#94 refuses exits inside it, so the trail gets #94's line and never a claim
of a rebuild that did not happen) — so #94's look applies, and an open preview of
another section from this folder refuses with #94's own sentence rather than
being ended. The remade workspace's walk reads the kernel's list, so its new
block is free when it is picked; the address is asked for, reached and
looked at AGAIN. Still somebody else's: `whenAnotherAccountHasTheAddress
.sentence`, the `refused` marker, exit 1 with nothing announced — #235's
shape, so the app needs no change. **Never a second remake**: rebuilding in a
loop against a listener that follows costs two minutes a turn and fixes
nothing. The remade workspace skips the earlier "Checking where the sidebar
leaves hidden pages out" look (worded "Preflight: checking Quartz sidebar
anchor" until v1.4.1); it only warns, and the new workspace is made from the
image that was just looked at.

**Why counts, not "is one of them ours".** Colima's forward is IPv4 only
(`[::1]` refused, measured). A listener on `::1` alone in another account
sits BESIDE it — different family, no collision — and `localhost`, which the
app opens, tries `::1` first. Measured with a same-account stand-in on
18282: `curl http://localhost:18282/` reached the OTHER server, `curl
http://127.0.0.1:18282/` ours, and `lsof` listed our forward on the port.
Presence would have announced that address; counts catch it (two kernel
rows, one of ours). Only the SITE port is looked at: a shadowed live-reload
port costs only refresh, and #234 declined the same widening.

**It fails OPEN, like the reach check.** Not Colima, no kernel row on the
port, an unreadable kernel list, a missing `lsof`, or an EMPTY `lsof` list
(this account always owns `limactl`'s listeners under Colima, so empty means
`lsof` did not work) — each goes ahead as before #310. `DOCKER_HOST` naming
anything outside `~/.colima/` or `$COLIMA_HOME` switches the look off (a `tcp://` address at the Colima VM itself is still Colima, and is read as not — a developer-only corner) and prints the
`unchecked` marker once, so a developer's trail says the look was not made.

**Where "which account" is not said.** The sentence names both things the
check proves it could be — another account, or macOS itself — because the
kernel shows a listener and this account owns none. Telling them apart would
mean `netstat -v`'s `process:pid` column (it has moved between macOS
releases) and then `ps -o user=`, which puts another person's username a step
from this teacher's trail. Rejected.

**The trail.** All four outcomes (`before-start`, `remade`, `refused`,
`unchecked`) are one mac-only event, `preview address held by another
account`, written by the APP from the marker (`PreviewAddressHeldReport`,
read by `ScriptRunner` and hidden from the console by `TranscriptBuilder`), the
same arrangement as `workspace was in use` and for the same reason: one
writer for its words. A preview typed at the command line leaves the console
sentence and no trail line. A scheduled publish never prints the marker.

**No gate exercises this against a real second account** — nothing here can
sign in as one. `verify.sh` runs only `--build-only` previews, which ask
nothing. The acceptance is Russell's, in the rehearsal account: account 1
previews and holds 8081; account 2 sets up and previews and must announce
8091 and show ITS site. Then, for the look before a start: with account 2's
workspace stopped (quit Plantoir there), account 1 opens a second folder so
it listens on 8091, and account 2 previews again — expect the two ♻️ lines
and a site on a new address, not account 1's. Until that is done, the
other-account half rests on root as the stand-in (a different uid, which is
all XNU compares).

### `deploy.sh`

- **`deploy.sh <CODE> --plans …` shares the course's unit plans (#709)**
  instead of deploying a section: `--plans` takes the section number's place,
  with `--protect` or `--remove-password`, `--change-password`,
  `--include-answer-keys`, `--year <YYYY>` and `--stop-sharing`, each refused
  without `--plans`. Plans mode always goes to Cloudflare Pages: it never
  reads the course's saved destinations (#668), refuses `--to-folder` and
  `--target netlify` with `unitPlanning.share.refusals`, and skips every step
  about a section (the rebuild checks of #746 and #768, the build-output link,
  the built-site preflight, the folder deploy). The reference-course refusal,
  the Cloudflare token and account, and the website builder are the same code.
  A protected share asks for the plans' username and password in the console
  when none is saved (or with `--change-password`), keeps them in the Keychain
  (`containerized-quartz-unit-plan`, account `<folder id>/<CODE>`), and pipes
  them into a fresh 0600 file in a 0700 folder made for each share inside the
  website builder, passing only its name (`--credential-file`), never the
  secret in argv. Both questions are read without echo, exactly as typed.
  `--change-password --password-only` (#833) saves the new username and
  password and shares nothing: no credential file is made, and
  `share_plan.py --new-password-waiting` notes in the year's marker that the
  new password waits for a share; `--password-only` without
  `--change-password`, or with a flag that shares or stops sharing, is
  refused. A password asked for a share is saved in the Keychain only once
  that share succeeded or gave the year an address, so a first share that
  fails keeps none (#833, review L3); `--password-only` saves it last, after
  the year's marker says that it waits, so a cancelled one changes nothing
  (#1153). `--put-back` also takes back a cancelled `--password-only`, and
  finishes a `--stop-sharing` whose delete was already on its way.
  `--send-answer-keys-openly` (#833, review M2) lets a share with no
  password and nobody at the lists (`--non-interactive`) send the answer
  keys the lists settle in Shared, which it otherwise holds back; it is
  refused with `--stop-sharing` or `--password-only`. Protection is sticky: with
  neither `--protect` nor `--remove-password` the launcher reads the year's
  marker (`the_plans_were_protected`). The school year is worked out on the
  Mac's clock and always passed to `share_plan.py` as `--year`. A share
  refuses while `deploy.sh <CODE> --plans` is already running in the folder
  (`refuse_while_these_plans_share`, asked of the one process-table reader
  with the place `<CODE> --PLANS`, so it never refuses for a section's deploy
  nor the other way round). Pinned by `scripts/test_deploy_sh_plans.py`, which
  runs the real launcher with the Keychain, Cloudflare and the website builder
  stubbed. Why, and what was measured: `documentation/07-deployment.md` →
  "Sharing a unit plan (#709)".
- Normalizes the course code to uppercase and includes a friendly guard for a
  classic Ontario data-entry error: a course code ending in the digit `0`
  where the letter `O` (an "Open" course) was intended, e.g. `ICD2O` typed as
  `ICD20`. It offers the `O` code, and says so when that course is on disk. A
  course whose own code ends in a zero is taken as typed: with
  `courses/<CODE>` there, `deploy.sh` and `preview.sh` ask nothing, and
  `preview.sh --stop` stops that course's own section (#1019); so do
  `deploy.ps1` and `preview.ps1`.
- Verifies the built site exists at
  `courses/<CODE>/.merged_output/section<N>/public/` and tells you to run
  preview/`--build-only` first if not.
- **Token handling** — the launcher, not the container, owns the Netlify
  Personal Access Token:
  - macOS: stored in the **macOS Keychain** under the service name
    `containerized-quartz-netlify` via `/usr/bin/security`.
  - Windows: stored in **Windows Credential Manager** under the same target
    name, accessed through P/Invoke (`CredRead`/`CredWrite`) from PowerShell.
  - Both migrate tokens from a legacy obfuscated file store
    (`courses/.internal/tokens.json`, XOR+base64 with a key file) into the
    OS credential store, then delete the legacy entry.
  - On first run the script opens the Netlify token-creation page, validates
    the pasted token against `GET /api/v1/user`, and saves it.
    `--reset-token` (or `--logout`) clears it. A SAVED token (Netlify's or
    Cloudflare's) is cleared on its own only when the service answers 400,
    401 or 403 in its own words (a web filter's block page is not a
    refusal); with no answer the launcher keeps it and stops (#716,
    `token_check_answer`; `deploy.ps1`'s `Get-TokenCheckAnswer` since 1.9.3,
    #705; the cases are `contracts/app-rules.json` → `savedTokenCheck`,
    run against both launchers, against `deploy.sh` since #771 by
    `scripts/test_deploy_token_refusal.py`) —
    `07-deployment.md` → "A token Cloudflare refuses".
    Since #696 `deploy.sh --token status|save|remove --target
    netlify|cloudflare` looks after the saved token with no course or
    section, for Plantoir ▸ Settings ▸ Deploying: it runs before every
    course-shaped step, answers with one line of JSON, and checks a pasted
    token (read from standard input) against the folder's class websites
    before saving it. A deploy's own paste is tidied and checked against its
    section's website the same way. Every request the mode and the paste
    checks make hands the token to `curl` on standard input (`http_answer`,
    `-H @-`), never in an argument `ps` can show. The store's functions and
    `token_check_answer` now sit above the course code for it —
    `07-deployment.md` → "Deploy tokens in Settings". `deploy.ps1` has no
    `--token` mode yet; the `windows` issue for #696 owes it.
  - The token is injected into the container by piping it to a root-only
    temp file (`umask 077`) and reading it inside the `docker exec` shell
    into the `NETLIFY_AUTH_TOKEN` environment variable — it never appears in
    a process argument list on the host.
- **`--non-interactive`** says nobody is at the computer, which is what a
  scheduled publish is. Every question the launcher can ask — the course-code
  correction, the Cloudflare Account ID, and both token prompts — becomes a
  refusal that names the question and exits **3**, a code meaning "a question
  went unanswered" and nothing else, so a caller can tell it from an ordinary
  failure. The flag is FORWARDED to `deploy.py`, which does the same for the
  questions it owns — including the one that matters most, what the website
  should be called. `deploy.sh` looks for the flag TWICE: once in a pre-scan
  before the course-code guard, which runs before the option loop, and once in
  the loop itself. `deploy.ps1` needs no pre-scan, parsing its flags first.
  A saved credential that fails its check is KEPT rather than cleared under
  this flag: the check is a network call, so an offline machine and a revoked
  token look identical from here, and discarding a working credential only a
  person can replace is the more expensive mistake. Only the app's SCHEDULED
  deploy passes it — pressing Deploy runs this same launcher through a
  pseudo-terminal so a question can come back as a dialog.

  **wrangler is kept out of all of this, deliberately.** Whether the launcher
  has a terminal, and whether it was given `--non-interactive`, decides what
  happens to the LAUNCHER's and `deploy.py`'s questions; wrangler, Cloudflare's
  own deploy tool, is always run with `CI=1` and never asks anything on any
  path, so the Cloudflare branch's `docker exec -it` or `-i` makes no
  difference to it. `deploy.py` settles beforehand everything wrangler would
  otherwise ask — including remaking a project deleted in Cloudflare's
  dashboard, which is what turned every Cloudflare leg of `verify-deploy.sh`
  red on 2026-09-30. [`07-deployment.md`](07-deployment.md) → "wrangler is
  never left a question to ask".

  **It is a PREVIEW flag too, as of 2026-09-09 (issue #124).** A scheduled
  publish BUILDS before it publishes, and the build runs `preview.sh` /
  `preview.ps1` — which ask questions of their own, at half six, of nobody.
  Both now take the flag and refuse with the same exit 3. `preview.sh` needs a
  pre-scan for the same reason `deploy.sh` does, its course-code guard running
  before the option loop; `preview.ps1` parses first and needs none.
  `preview.ps1` also asks one thing `preview.sh` does not — *"Continue
  anyway?"*, when a section is not listed in `course_config.json` — which is
  recorded in `app-rules.json` with `appliesOn: ["windows"]` so it reads as a
  deliberate difference rather than drift.

  **And both deploy launchers FORWARD it to that rebuild**, the one they run
  themselves when they find a preview-built site. `deploy.sh`'s pass-through
  of exit 3 was dead code until 2026-09-09, and **the line has now been got
  wrong twice**, which is why the launcher carries both shapes in a comment
  rather than just the right one:

  - `if ! CMD; then _rc=$?` — with `!` in front of a pipeline the status is
    the logical NOT, so `$?` is 0 and the `-eq 3` test could never fire.
  - `CMD` then `_rc=$?` on the next line, which was the FIX for the first and
    is worse: `deploy.sh` runs under `set -euo pipefail`, so the script aborts
    at `CMD` and the guard never runs at all — printing nothing, where the
    broken version at least printed "Could not rebuild this site for
    publishing." It propagated 3 by accident, which reads as working.

  `_rc=0; CMD || _rc=$?` is the shape that survives both: an `||` list is
  exempt from `set -e` and leaves `$?` readable. Measured on bash 5.3.15 and
  pinned by two tests in `scripts/test_deploy_non_interactive.py`, one of
  which RUNS all three behaviours rather than asserting a shape — because the
  test written for the first mistake passed against the second.

  What it refuses is
  listed in `contracts/app-rules.json` → `launcherFlags.nonInteractive`, and
  the flag itself is registered in `launcherFlags.deployExtras`.

  All four refusals are DRIVEN, not just described:
  `scripts/test_deploy_sh_questions.py` runs the real `deploy.sh` to each
  question — with `--image` so no build recipe is resolved and no container is
  needed, and a Keychain user that does not exist so the lookups come back
  empty — and checks the refusal is SAID as well as the exit code being 3. It
  also pins the other half, that a teacher at a keyboard is asked exactly what
  they were asked before and their answer is taken. It exists because this
  flag was written on a machine with no bash and the launcher had never been
  started; doing so found two bugs in `prompt_for_cf_account` that reading it
  had not (issue #129, written up in
  [publishing](07-deployment.md#asking-once-and-the-subshell-that-ate-the-question-2026-09-09)).

  **`preview.sh` takes it too**, and needs to: a scheduled publish BUILDS
  before it publishes, the mac's launchd agent runs `preview.sh --build-only`
  directly, and `deploy.sh` forwards the flag to its own rebuild. `preview.sh`
  has no `set -e`, so without the flag its own course-code guard reads at end
  of input, takes the `[Y/n]` DEFAULT, and rebuilds a DIFFERENT course — which
  is then published successfully against the wrong one. A refusal is the
  better failure. Registered in `launcherFlags.preview`.

  **And it is driven too**, by `scripts/test_preview_sh_questions.py` — added
  2026-09-09, because a launcher that has only ever been READ under a new flag
  is the state `deploy.sh` was in when running it found two bugs. It borrows
  the twin's harness rather than copying it, and it pins four things reading
  cannot: that the refusal exits 3 and says which question it could not ask;
  that the command the launchd wrapper actually writes — flag LAST, after
  `--build-only` — refuses the same way; that "Nothing was built" is TRUE,
  by looking at the folder afterwards; and that the flag's parser arm does not
  eat the argument following it, which it would if a `shift` were ever added
  there (the loop shifts once at the bottom already). The measurement the
  contract's reasoning rests on — that without the flag, at end of input, the
  default is taken and the build retargets — is run rather than remembered,
  because the Windows side found the equivalent claim about PowerShell was
  false the day they measured it.
- Finally runs `deploy.py` inside the container
  (see [Deployment](07-deployment.md)).

### Sharing unit plans from `deploy.ps1` (Windows, #824)

`deploy.ps1 <CODE> --plans …` takes `deploy.sh`'s flags and refusals, and **the
two launchers keep their steps in the same order**. Change one, change the other:

1. The flags, their refusals, and Cloudflare whatever the course's settings say.
2. The reference-course refusal, then the refusal while the same plans are
   already being shared (`Stop-WhileThesePlansShare`).
3. The Cloudflare token and account.
4. The school year from this computer's clock; the username and password, saved
   or asked for, kept in memory. A Stop Sharing and a putting back ask for none.
5. The credential file for `share_plan.py`, then `handedOver` for a Stop
   Sharing or a Change Password.
6. Change Password: the marker, then the saved password, then the record that
   would take the marker back, then `share_plan.py`'s own lines. A password
   that cannot be saved takes the note back (`--new-password-not-saved`).
7. Otherwise `share_plan.py`, then the saved password: deleted after Remove
   Password, and after a Stop Sharing (one `--put-back` finishes included) when
   no year is still shared; a new one kept only when the address may use it.

What differs on Windows: the password is in Credential Manager
(`Plantoir unit plan/<folder id>/<CODE>`); its file is in
`%LOCALAPPDATA%\Plantoir\plan_cred.XXXXXX`, a folder only this user can open,
and the launcher clears one a stopped share left once it is ten minutes old
(`share_plan.py`'s own sweep looks in `/tmp`); there is no signal to catch, so
Cancel ends the whole process tree before `--put-back` runs, and step 6 shuts
out only ^C. The blocks run in `PlanShareLauncherTests`.

## preview.ps1's own port walk, its refusal while the section deploys, and whose listeners it sees (Windows, bundle 4)

What `preview.ps1` does natively, where there is no workspace (#286, #386, #319;
2026-09-30). The rules are the shared ones above; this is the Windows mechanism
and what was measured.

- **Forty blocks.** `Find-FreePreviewPort` walks `hostBlockCount` steps of
  `hostBlockStep` from the port asked for over ONE read of
  `Get-NetTCPConnection -State Listen`; a block is the site port and its
  websocket (+1000), because the native path binds one pair, not a published
  block of four. None free: the two `whenNoBlockIsFree.sentence` lines, their
  `{machine}` said "PC" (`specialNames.platformWording.machine`, #410/#418/#438;
  the Windows-only copy `sentenceOnWindows` that came first was deleted when
  the fill landed, and `test_launcher_rules.ps1` fills the contract's
  `sentence` before comparing with what `preview.ps1` prints), exit 1, and the
  launcher trail line written by `Write-TrailLine` — the same file, stamp and
  named mutex (`Local\PlantoirActivityTrail`) as the app's writer. Exercised:
  40 loopback listeners held, exit 1 in 2.0 s.
- **A section being deployed.** On a serving run, after the arguments are
  checked and before anything changes, `Test-SectionIsBeingDeployed` reads
  `Win32_Process` once (`Get-ProcessTable`, at most 30 s). A deploy is
  `deploy.ps1` as the PROGRAM, its own arguments beginning with the course read
  whole, then exactly this section, not `--reset-token`/`--logout`/`--help`, in
  this folder when its path names one (a relative path names none and still
  counts); or a deploy set for later of C/S in this folder: its WRAPPER running
  as the program, or — for a preview only, as the mac's #381 counts its runner
  line — `Plantoir.exe --run-scheduled-deploy "<task name>"` still waiting for
  the course. A table that cannot be read, or that does not list `$PID`, lets
  the preview through. The cross is `[char]::ConvertFromUtf32(0x274C)`: the
  file has no BOM, so no non-ASCII may appear in its strings. The launcherCases
  are TRANSLATED row by row into the Windows shape of the same evidence by
  `windows-app/test_launcher_rules.ps1`. Since #467 the reader is the shared
  block in the next bullet, and two bugs it had from #386's first day are
  fixed there:
  - **The wrapper's name had no folder id.** #386 built
    `SafeName("Plantoir deploy <CODE> section <N>") + ".ps1"`, the name before
    #309 — which landed the same day on a parallel branch and added the
    folder's id to every task (`TaskScheduling.NameFor`). So no wrapper set
    since then ever matched, and the "deploy set for later" half of this guard
    never refused anything. The runner did not notice because it built its
    expected name with the launcher's own function.
    `Get-ScheduledDeployTaskNames` now gives both names: this folder's
    (`NameFor`), and the folder-less one a task set before #309 still runs
    (`OldNameFor`), which names no folder and so counts in every folder.
    `LauncherRulesContractTests.TheWrapperNamesAndTheFolderIdAreTheAppsOwn`
    compares them, and the launcher's own `$WORKDIR_ID`, with the APP's
    functions, so no third copy of either is kept in a test.
  - **A course with a space was never matched.** The app, `plantoir-mcp` and
    the wrapper all QUOTE "AP CALC" as one argument, and #386 compared words,
    so `"AP CALC" 2` read as one word and never matched. The runner pasted
    the mac's unquoted `ps` text and so passed. Each argument is now split into
    words before comparing, and the runner quotes a course the app's way.
- **A section still being deployed is not deployed again (#467 / mac #439).**
  `Stop-WhileThisSectionDeploys`, between the `DEPLOY WHILE ITS SECTION DEPLOYS
  BLOCK` markers. The block is byte-identical in `deploy.ps1` and
  `preview.ps1`, and #386's reader moved into it rather than being copied.
  `LauncherRulesContractTests.TheDeployGuardBlockIsTheSameInBothLaunchers`
  keeps the copies equal, and `test_launcher_rules.ps1` section 5 runs all 36
  `launcherCases` against EACH copy (23 until #828), and section 11 runs a
  cut-off copy of each launcher against a REAL running stand-in build.
  - **Where it asks.** `deploy.ps1` asks on every run that deploys (not
    `--reset-token`/`--logout`), after the Open-code question and the
    reference-course refusal, which is where deploy.sh asks. `preview.ps1`
    asks on `--build-only` that is not `--stop`, with the leg `build`, or
    `deploy-build` when it also carries `--for-deploy` (#828). Both ask
    before anything changes, and both exit 1. `--for-deploy` without
    `--build-only` is refused at the flags (`launcherFlags.preview`), exit 1.
  - **What counts.** `Get-WhatIsDeployingThisSection` answers `later`,
    `another`, `building` (#828) or nothing. `later` wins at once, then
    `another`, then `building`, whatever order the rows come in.
    - `later` is a wrapper of C/S in this folder (either name above) running
      as the program. The app's `Plantoir.exe --run-scheduled-deploy` line
      alone does NOT count: that run waits up to ten minutes for the course
      before it writes and starts its wrapper, possibly for the very window
      whose deploy would be refused.
    - `another` is `deploy.ps1 C S` as the program, in this folder, or
      (#828) a deploy's build leg, `preview.ps1 C S --build-only
      --for-deploy`, by the same course, section and folder rules.
    - `building` (#828) is any other `preview.ps1 C S --build-only` in this
      folder that is not `--stop`: the assistant's rebuild, or one typed at
      a command line. A preview being served is never counted.
    - #386's preview guard (`Test-SectionIsBeingDeployed`) counts `later`
      and `another` only, so a plain rebuild still does not refuse a preview
      and a deploy's build leg now does.
    - Which sentence: `Get-DeployRefusalSentence` maps who and leg to the
      contract's key (`launcherCasesShape`): `deploy` takes the `*Deploy`
      sentences, `build` the `*Build` ones, and `deploy-build` the `*Build`
      ones except `buildingDeploy`. The trail's `{leg}` is `build` for both
      build legs.
    - This run and its ancestors never count. That covers the wrapper's
      in-process legs (`$PID` is the wrapper), its `Start-Process` build and
      Cloudflare legs (the wrapper is their parent), and a folder deploy's own
      rebuild.
  - **Which processes are "the program".** The word after `-File`, or after
    `-f`/`-fi`/`-fil` (Windows PowerShell takes any of them). For
    `powershell.exe` and `pwsh` themselves, also the first `*.ps1` handed over
    as a plain word. Nothing after `-Command`/`-EncodedCommand` counts. With
    those rules, all four cases once marked `appliesOn: ["mac"]` hold on
    Windows as written, and the marks are gone.
  - **Words.** The sentences and trail lines are written as format strings
    whose slots are the cross, `·` and `—` code points. The runner compares
    them, word for word, with `sentences.launcher` and `launcherLines`.
  - **Known limits.**
    - A deploy run INSIDE another process is invisible: `.\deploy.ps1 ICS4U 2`
      typed at an open PowerShell prompt, or `-Command "& …\deploy.ps1 …"`.
      The table shows only the host's own line, which names no script.
      Measured in the drive (2026-10-08): a deploy of ICS40 2 held under
      `-Command`, and a second `-File deploy.ps1 ICS40 2` went past the guard.
      The same is true of a build (#828): `-Command "& …\preview.ps1 …
      --build-only"` is only mentioned on its line, and a runner row pins
      that it is not counted.
    - Another account's process shows an ordinary one a null `CommandLine`,
      so it is listed and never counted: the contract's #729 known limit
      ("listed but never counted") comes free here, by the same mechanism as
      the elevated case below. Only the elevated case was measured; no
      second account was available, so this is reasoned from that case and
      was never measured with a second account.
    - An older `preview.ps1` refuses `--for-deploy` as an unknown option
      (`Unknown option: --for-deploy`, exit 1), and `plantoir-mcp` never
      refreshes a folder's launchers. So the app's one builder
      (`PreviewCommand.BuildOnlyArguments`) adds the flag only when the
      folder's own `preview.ps1` carries it (`documentation/12-windows-app.md`
      → "The launchers refuse an overlapping build (#828, mac #729)").
    - A process started ELEVATED shows an ordinary process a null
      `CommandLine`, so the guard cannot see it either: the Windows form of
      the contract's "another account's process is not seen". The scheduled
      wrapper runs `LeastPrivilege`, so it is unaffected.
    - The ancestor walk trusts `ParentProcessId` with no creation-time check.
      If a launcher's parent has exited and its pid been reused, the walk
      follows the new owner and leaves that chain out, so a deploy in it
      would be let through (failing open). Every real chain has a live
      parent (the app's console, `plantoir-mcp`, a wrapper waiting on
      `Start-Process`, `deploy.ps1` waiting on `preview.ps1`), so this was
      written down rather than guarded (#467 implementation review, L2).
    - What the app, `plantoir-mcp`, the wrapper and the `.bat` files start is
      always `-File "<absolute path>"`, so every deploy a teacher can start
      from Plantoir is seen.
  - **Rejected.**
    - A per-section named mutex held by `deploy.ps1`. A script typed at a
      prompt that ends without releasing it leaves it owned by that prompt
      until the window closes, which blocks the section until a restart: the
      failure the contract rejects.
    - `deploy.ps1` relaunching itself as a `-File` child when its own line
      does not name it (plan review M4). It doubles every launcher start. It
      risks a relaunch loop if the self-detection misfires. It changes the
      shape of the wrapper's in-process legs and of stdin/`Read-Host`. And
      typing at a prompt is a developer's path, not a teacher's.
    - A dot-sourced module for the shared block: the app mirrors NAMED
      launchers into each working folder, so a module is a mirror-list change,
      a packaging change, and a launcher that breaks when typed in a folder
      missing it.
- **Whose listeners the walk sees (#319), measured on Windows 11 25H2 build
  26200:** `Get-NetTCPConnection` lists every owner's listeners — svchost as
  NETWORK SERVICE on 135 (0.0.0.0 and ::), System on 445 — and a wildcard bind
  beside them fails (10048, 13). But a wildcard bind SUCCEEDED beside a
  `127.0.0.1:8471` listener of this account — which is how the native Quartz
  binds — so `build_site.py`'s re-probe could call a taken port free; it now
  binds both the wildcard and `127.0.0.1` (the loopback bind fails there, 10048).
  NOT measured: a second interactive account's listener (this PC has one account
  and one was not created for the test) and a `wslrelay.exe` one (none running).
  Rejected: trusting either probe alone.

## Where a launcher's own trail lines go (GitHub #664)

Most trail lines are written by the app, but a few are written by the
launcher itself, through `note_on_the_trail` — a refusal (a preview while its
section deploys, a deploy while that section is busy, a folder spelled two
ways), a deploy that built its site first and why (#768: "site built again
before deploying", one line per reason, written by `deploy.sh` after its
`preview.sh --build-only` returned 0, so a deploy typed in Terminal is recorded
too), and the launcher's own lines from a publish it runs (on the Mac a
scheduled publish is started by the app itself, so those lines are the app's;
on Windows, Task Scheduler runs `deploy.ps1` and they are the launcher's).
The function is the same in `setup.sh`, `preview.sh` and `deploy.sh`
(`scripts/test_trail_lock.py` pins that), appends one
`YYYY-MM-DD HH:MM:SS · sentence` line and waits for the folder lock the app
holds while it trims the file (#238, doc 09 → "Two writers at once").

**Which folder.** It used to be `$HOME/Library/Logs/Plantoir`, always. That
was wrong under `--state-dir` (#154): the flag moves the app's trail into the
state folder, but every launcher the app starts still has the real `HOME` —
on purpose, see below — so a refusal from a launcher started by a
`--state-dir` app was written into the teacher's real trail. Since #664 the
app hands its trail folder over in **`PLANTOIR_TRAIL_DIR`**, and the
function takes it when it is an absolute path:

```bash
local trail="${HOME%/}/Library/Logs/Plantoir"
case "${PLANTOIR_TRAIL_DIR:-}" in
  /*) trail="${PLANTOIR_TRAIL_DIR%/}" ;;
esac
```

- **Absolute only.** Unset, empty or relative falls back to the folder under
  `HOME`, so a stray value can never start a trail inside the working folder
  the launcher runs in. A trailing `/` is dropped.
- **The trail only.** `BUILD_ROOT`, `TOOLS_DIR` and everything else still
  read `HOME`. The UI suites build into the REAL builds root and clean it up
  (#641, doc 09), and the helper programs are shared by every copy of the
  app, so moving `HOME` would have moved the wrong things.
- **The lock still works.** The app trims holding `flock` on
  `ActivityTrail.store.folderURL`, which is the folder it hands over, so
  `lockf -k` on the redirected folder takes the same lock
  (`TheTrailFolderCanBeHandedToTheLauncher.test_the_lock_is_taken_on_a_handed_over_folder_too`).
- **The app sets it ALWAYS** (`HelperPrograms.environment`, every launcher
  the app starts, including the publishes launchd runs through Plantoir),
  overriding an inherited value. In the plain app the value is the folder
  the launcher would have computed anyway, so nothing changes there. Under the
  unit suite it is the test host's throwaway trail, so the integration tests'
  real launchers stay out of the teacher's trail too. A launcher typed at the
  command line has no such variable and writes where it always has.

**Rejected:** setting it only under `--state-dir`, which was the issue's own
wording (it leaves the unit suite's real launchers on the real trail, and it
needs a second branch to remove an inherited value); handing the launcher a
redirected `HOME` (it moves the builds root and the helper programs, which
`--state-dir` keeps real on purpose); accepting a relative path (nothing that
sets it on purpose hands over anything but a full path).

The rule and its five cases are `contracts/app-rules.json` →
`launcherTrailFolder`. `scripts/test_trail_lock.py` runs every case through
each launcher's real function with a scratch `HOME`.
`scripts/test_preview_while_deploying.py` runs the real `preview.sh` up to its
deploying refusal with the variable set, and checks the line is in the
handed-over folder and not in the scratch `HOME`'s trail. Neither test reads
the real trail. Python tests that start a launcher with `os.environ` and a
scratch `HOME` remove the variable first, because an inherited one would send
their lines out of the scratch folder.

**Python tests and the trail (#738).** Every `scripts/test_*.py` that runs a
launcher imports `launcher_test_trail`, which sets `PLANTOIR_TRAIL_DIR` for the
whole run to a temporary folder removed at exit, so a launcher started with an
environment built from `os.environ` writes there. The four deploy test files
that carried their own copy of those three lines since #737 import it instead.
A test that hands a launcher a scratch `HOME` still removes the variable, as
above. `scripts/test_launcher_tests_keep_their_trail.py` holds the rule (a
file that names a launcher and starts a process imports the helper: 26 files
on 2026-11-13) and runs deploy.sh's own `note_on_the_trail` under a scratch
`HOME`: the line lands in the helper's folder, and with the variable taken
away it lands in that `HOME` (the must-fail). **Measured** before the change,
on `dev` fcd0a51c5: all 119 `scripts/test_*.py`, each run with `HOME` pointed
at a scratch folder and the variable unset, wrote 0 lines into that `HOME`'s
trail, so the lines #738 found on 2026-11-01 had already stopped with #737;
the helper keeps a new test from starting again. Two of the 26 run in the
image (`test_coverage_tab`, `test_published_pages_record`), and `verify.sh`
mounts the helper beside them, which `test_image_runs_find_their_modules.py`
checks.

The helper reaches only an environment copied from `os.environ`. Eleven of
the 26 files build theirs from scratch, as a dict literal naming `PATH` and
`HOME`, and the variable never reaches those. They are safe because each
replaces `HOME` with a scratch folder, so a second rule in the same file
reads every such literal and fails one whose `HOME` is taken from the real
one (`os.environ`, `os.getenv`, `Path.home`, `expanduser`) unless it names
`PLANTOIR_TRAIL_DIR` itself. On 2026-11-13 it found one:
`test_port_blocks.py`'s run of the port-listing functions passed the real
`HOME` and no variable. Those functions write no trail, so nothing leaked,
and it now passes the helper's folder. The rule is a reading of the source,
so a `HOME` built some other way from the real one would pass it. Off
POSIX the two runs of the real function are skipped, the way
`test_trail_lock` skips its own: under Git Bash a temporary folder is a
drive-letter path, which `note_on_the_trail` rightly does not take, so the
line would fall back to `HOME`. Rejected: running the 26 launcher tests
under a scratch `HOME` as the proof, which took 333 s in that measurement
(`test_port_blocks.py` alone 208 s). That run stays the one proof this
leaves out.

**`verify-deploy.sh` and the trail (#829's Fable sweep, F2).** It drives
`./deploy.sh` and `./preview.sh` with the real `HOME`, and until 2026-11-14
set no `PLANTOIR_TRAIL_DIR`. Since #829 every `deploy.sh` the app did not
start writes two trail lines, so each publish a run made left two lines in
the teacher's own trail. The script now sets the variable to `trail/` inside
its own work folder (`keep_the_launchers_trail_in`, called once, straight
after the work folder is made and before any launcher starts). Its
`--self-test` runs deploy.sh's own `note_on_the_trail` with a scratch `HOME`
after that call, checks the line lands in the run's folder and nothing is
written under `HOME`, and reads the script for the one top-level call. With
that call taken out the self-test reads 87 passed, 1 failed.

**The Windows C# tests and the trail (#931).** Most start a launcher through
the app's own code, which hands over the suite's scratch trail.
`ScheduledPublishOutcomeTests` started the generated deploy-later wrapper with
its own `ProcessStartInfo` and handed it nothing, so every run of the suite left
six "ICS3U/1 · built the website before deploying it" lines in the real
`%LOCALAPPDATA%\Plantoir\Logs\activity.txt` (300 of them on the PC between
2026-12-15 and 12-19). It now hands its own folder and counts its lines there,
and `TestTrailRedirect` sets `PLANTOIR_TRAIL_DIR` for the whole test process
before any test, so a program a test starts its own way inherits the scratch
trail (`AppDataRedirectTests.AProgramATestStartsInheritsTheSuitesTrailFolder`).

**Windows (#682).** `Write-TrailLine` in `preview.ps1` and `deploy.ps1` (one
function, byte-identical in both) takes `PLANTOIR_TRAIL_DIR` when it is
absolute and falls back to `%LOCALAPPDATA%\Plantoir\Logs` otherwise. The
Windows trap is what "absolute" means. `[IO.Path]::IsPathRooted`, which the
issue first proposed, is TRUE on Windows PowerShell 5.1 for `\state\Logs`
(relative to the current DRIVE) and for `C:state` (relative to the current
folder on C:), and `IsPathFullyQualified` does not exist there. So the
launcher accepts only a drive letter followed by a separator, or a UNC
`\\server\share`. A trailing `\` or `/` is dropped, except that `C:\`
stays `C:\` (trimmed to `C:` it would mean the current folder on C:). A bare
`\` therefore means the default, never an empty folder that would lose the
line. The named mutex `Local\PlantoirActivityTrail` is a name, not a path,
so it still serialises against the app. `setup.ps1` writes no trail lines of
its own, so it has nothing to change (the mac changed three launchers).

The app side is one resolver, `LauncherEnvironment` (`Plantoir.Core/Scripting`),
which hands every launcher child `PLANTOIR_RUNTIME` (when the app carries
the runtime) and `PLANTOIR_TRAIL_DIR` (always, `ActivityTrail.CurrentLogDirectory`):
`ScriptRunner.Run`, `plantoir-mcp`'s `LauncherRunner` (its run and its
`--stop` sweep), `PreviewStopper`, and the scheduled publish's wrapper
(`ScheduledRun.WrapperStartInfo`), whose `Start-Process` children inherit it.
Since #702 (Windows 1.9.3) the wrapper gets BOTH variables, like every other
start; until then it was handed only the trail, so it fell back to
`%LOCALAPPDATA%\Programs\Plantoir\runtime` and a task registered from a
Debug build ran that build's code with the INSTALLED copy's Python and
wrangler (on the PC where it was found, 1.9.0's Python 3.11.9 against the
Debug build's 3.14.10). For an installed copy the two folders are one, so a
teacher sees no change. A task registered by an older app keeps its
`<Command>`, the installed `Plantoir.exe`, which rewrites the wrapper at run
time and starts it through `WrapperStartInfo`, so it is covered without
being registered again; the pre-v1.2.0 tasks that run a `.ps1` straight from
Task Scheduler never pass through the app and are deliberately left alone.
`windows-app/test_launcher_rules.ps1` section 6 runs the five
contract cases through each launcher's real function, with `LOCALAPPDATA` and
the current folder (PowerShell's and the process's) inside a scratch folder,
plus two Windows-only rows for `C:state` and `\state\Logs`;
`LauncherEnvironmentTests` pins the override, the contract's variable name,
the wrapper (through a seam that takes the environment, since the test host
carries no runtime), and - by scanning the product, comments removed, for
every process started with `-File` - that no launcher start site is missing
a USE of it (a mention in a comment no longer counts: the wrapper passed the
old scan on its doc comment). `ScheduledWrapperRunTests.TheBuildAndTheDeployRunOnTheRuntimeTheWrapperWasHanded`
runs the generated wrapper against stub launchers and reads the runtime
each `Start-Process` child saw.

## A note on line endings

The repository stores every file with LF endings. At image-build time,
`unix2dos` converts the `.bat`/`.ps1` copies baked into the image's
`export-scripts` bundle to CRLF (Windows batch files can misbehave with
bare LF), and `verify.sh` checks the CRLF survives. Teachers normally
receive launchers via the app's `.toolchain/` mirror rather than
`export-scripts`, but the exported copies remain a supported escape hatch
and differ from the repo versions in line endings only.

## One rule for stopping a section's preview

New on 2026-09-05, and the closing of a `TODO.md` item. Read
`contracts/shared-rules.json` → `stopPreview` first; this explains why it is
shaped the way it is, and what was rejected.

**What was wrong.** One question — *which processes belong to this section's
preview?* — was answered in three places: `preview.sh --stop` (a `/proc` sweep
by working directory, run inside the container), `preview.ps1 --stop`
(`Win32_Process` by command line, plus a descendant walk, run natively), and
`build_site.py` (command line plus `--serve`, inside the container, written
because both of the others are HOST scripts and it is not). The reason for the
third is sound and has not gone away; the problem was never that it existed,
it was that nothing held the three to the same answer.

**The finding that changed the design, and the reason a straight refactor
would have been wrong.** They were not three copies of one rule. They were
three PARTIAL rules, and each saw something the others could not:

- A **working directory** catches a child launched by a RELATIVE path, which
  carries no directory to match on. `npm install` runs exactly that way, and
  so do the esbuild workers under it.
- A **command line** catches the Python driver. `build_site.py` never calls
  `os.chdir` — it passes `cwd=` to its CHILDREN — so the driver sits in the
  container's `/teaching` for the whole build. Through every in-process phase
  (copying the scaffold, copying content, social cards, the rsync mirror) it
  is the only process there is to find, and the mac's sweep found nothing and
  printed "Stopped 0 process(es)".
- Only **`preview.ps1`** walked descendants — Windows', and it was right.

So picking any one of the three as "the" implementation would have shipped
that one's blind spot to both platforms. The rule is a **disjunction of three
evidences, plus a walk down the process tree**, and it stops strictly more
than any of the three did alone.

**Why the cases are process SNAPSHOTS rather than single processes.** The
first design had each case describe one process — name, command line, working
directory — with an expected verdict. That cannot be run on both platforms,
for two independent reasons. `Win32_Process` exposes no working directory at
all, so every cwd case would be unanswerable there. And the descendant
walk is not a property of any single process: it is a rule over parent links
across the whole list. A case is therefore a small process TABLE with `pid`,
`ppid`, `name`, `commandLine` and `cwd`, and the expected answer is the list
of pids to stop. A platform that cannot see one kind of evidence must still
reach the same verdict — through the walk — and that is exactly the property
worth testing rather than assuming.

**Two modes, because there are genuinely two questions.** `everything` is the
launcher's `--stop`: reclaim the server, the build, the driver, and everything
under them. `servingOnly` is `build_site.py --build-only`: remove ONLY the
preview server that would otherwise overwrite the publish build a second later
through its own host mirror. A build must never be stopped in that mode,
because the build being protected is itself a build of this section — and the
process asking is the driver the rule would otherwise recognise.

**The version-independence trap, which is the one to carry if anyone ever adopts
`--match-stdin`.** `preview.sh` pipes the recipe's copy of the rule into the
container over stdin rather than running the copy baked into the image. Stop
mode must never build anything, so it runs against whatever container is
ALREADY there — right after an upgrade, one built from the previous image,
with no such file. Naming a baked path would make `docker exec` fail with a
message nobody sees (both callers send the launcher's output to the null
device and neither checks its exit code) while the build it was asked to stop
carried on burning CPU. This is exactly once per teacher per upgrade, and only
when something was running, which is the only time the mode matters at all.
`verify.sh` section 6d proves it by deleting the file from a running container
and stopping a preview anyway.

**Rejected: making `preview.ps1` call the shared Python.** It would leave one
implementation and two ports, which is better, and the `--match-stdin` entry
point exists so it can be. It was not done from the mac because `--stop` must never
start anything and whether Python is reliably resolvable on that path at that
moment is a question only a Windows machine can answer. Measure it there; say
what you find.

**Rejected: extracting `preview.ps1`'s matcher into a new `.ps1` file beside
the launchers.** A test could then dot-source it without running the script.
But a new file there has to be added to `ToolchainMirror.Launchers` and
`RecipeRootFiles`, the Dockerfile's `COPY … /opt/export/` and its `unix2dos`
line, `project.yml`, and the mac's own refresh lists — five hand-maintained
lists, which is the precise failure `contracts/toolchain.json` →
`recipeFolders` exists to record. The functions are defined inside
`preview.ps1`'s stop block instead. Making them dot-sourceable is a
real cost to weigh, not a free tidy-up.

**A case a platform may skip, and why that is not a loophole.** One case —
"a process is caught by its working directory alone" — can be decided ONLY
with a working directory, which `Win32_Process` does not expose. Rather than
delete it (it pins the evidence that catches `npm install`) or let it fail on
Windows, cases carry `needsEvidence`, and a runner without that evidence skips
it naming what was missing. The loophole this could obviously become is closed
by a test rather than by discipline: the mac's suite BLINDS every case — takes
the working directories away — and asserts that a marked case's verdict
changes and an unmarked case's does not. It caught a case wearing the marker
that did not need it on the first run, which is exactly the drift the marker
would otherwise invite.

**Three holes the second review found, all in the rule itself, all the same
family as the bug being fixed.** A blank or root build directory was evidence
for EVERY process, because an empty string is a prefix of everything — a
caller that lost track of which section it was asking about would have swept
the whole container rather than failed. A target that is a SUFFIX of a longer
absolute path matched as well, so `/x/tmp/quartz-builds/ADA1O/section1` was
evidence for `/tmp/quartz-builds/ADA1O/section1`. Both are the section1 /
section10 mistake pointed in different directions: one about where a path
ends, one about where it begins, one about whether it is a path at all. The
lesson worth keeping is that fixing a boundary bug in one direction is not
finishing it — check every edge of the match, and check that the thing being
matched is a real value.

**One harness lesson, learned twice in one afternoon.** A process that scans
other processes for a marker string finds ITSELF — the marker is on its own
command line. In `verify.sh` 6d this first inflated a count so that every
check in the section failed while the code under test was correct, and then,
in the cleanup, made the script SIGKILL itself part-way through: it printed
nothing, exited quietly, and left behind the very processes it was written to
collect. The second one was found only by checking the container afterwards
rather than trusting a green run. Exclude the harness's own process id, and treat
"scanning for a string I am myself carrying" as a shape worth recognising —
the same trap that `stop_preview.py` already guards against for the real rule.

**What was measured, not decided.** The two `preview.ps1` prefix bugs were
found by reading, and both are real: `$lower.Contains($sectionNeedle)` with a
needle ending `\section1` matches `\section10`, and
`$lower.Contains('--section=1')` matches `--section=10`. Each was reproduced
as a contract case, and each case was checked by putting the fault back into
the shared Python and watching that case — and only that case — fail. The same
was done for the descendant walk. A green suite proves nothing about a case
that cannot fail.


**Leases and this stop (#156).** Since 2026-09-25 the mac reads and writes the
work leases under `courses/.internal/activity/`. Because this stop ends BUILDS
as well as servers, by working directory, the order around it matters:

- **Deploy** takes its claim — its own `build` and `publish` leases, then a look
  at everyone else's — BEFORE it runs this stop. A refusal therefore stops
  nothing, and while the stop runs the window's `build` lease is up, so no other
  program (an outside assistant, another copy of Plantoir, a publish set for
  later) can be told the course is free and start a build that the stop then
  kills.
- **The in-app assistant** looks before it stops a window's preview, and
  declines without stopping anything when another program is in the way.
- **What is NOT covered:** the plain Stop button, the preview's and the
  deploy's Cancel buttons, a window closing, and the assistant's
  stop-then-start release the window's lease (its preview lease, or for a cancelled deploy its
  build lease) the moment the stop begins, while the stop itself runs on (waited up to 20 s). An outside
  build started in those seconds can be ended by it. Nobody builds twice — the
  outside program is told its build failed, and a retry works — and it is a
  known limit in `09-mac-app.md` rather than a guarantee.

The rule and its cases are `contracts/shared-rules.json` →
`workLeases.declining`; `09-mac-app.md` → "Two programs, one course" is the
manual.

### Starting again at the page last viewed (#504) changes nothing here

Since v1.7.1 a teacher's press of Preview can open the page last viewed
instead of the front page (`shared-rules.json` → `previewStartPage`;
`documentation/09-mac-app.md` → "Opening the preview at the page last viewed
(#504)"). **Neither stopping nor starting changed for it, and no launcher
learned a page.** Measured for the plan: `preview.sh` has no page or `--open`
flag and opens nothing itself, so the app starts the preview exactly as before,
waits for the announced root to answer 200, then asks the remembered page's
address on that same server and loads whichever answers. REJECTED: a
`--open <path>` flag on all three launchers — a second way to say what the app
already does, on two platforms. The page is remembered by the app from the
teacher's navigations in its own pane, so a stop needs to capture nothing: a
`--stop` still ends what it always ended.

## Two at once in one website builder (#835)

A working folder has ONE website builder, and #835 lets two programs work on
two sections of one course at the same moment (one copy of Plantoir already
does). Its measurement (63 real paired runs of EXC2O's two sections, 2026-11-13)
found two things the launchers share that could collide. Both were reachable
before #835, between two COURSES of one folder.

**The deploy token (F1).** `deploy.sh` piped the Netlify or Cloudflare token
into one fixed path inside the builder, `/tmp/deploy_pat`, and the next
`docker exec` read and removed it. Two deploys started together read each
other's token or none: in a stand-in of those two steps run in a real builder,
29 of 60 got the other's and 6 none (the measurer); 26 and 4 when re-run
against the old two steps by `scripts/test_deploy_token_handoff.py`'s real
builder class. Now the `TOKEN HAND-OFF BLOCK` in `deploy.sh`:

- pipes the token into a fresh `mktemp -d /tmp/deploy_pat.XXXXXX` folder (0700)
  and a `pat` file in it (0600), the shape the unit-plan credential already had
  (#709 review M4), and keeps only the file's NAME, in `DEPLOY_PAT_FILE`;
- hands the NAME to the reading `docker exec` as `PAT_FILE`; the reading step
  (`TAKE_THE_TOKEN`, the start of both the deploy's and the plan share's
  `sh -lc`) refuses any name the block did not make, reads the token, and
  removes the folder before it does anything else;
- removes the folder from the EXIT trap when the run ends before the reading
  step, and stops in words ("could not hand the sign-in to the website
  builder") if the hand-off itself fails. SIGINT alone is trapped as an
  ordinary exit (130) so that the EXIT trap runs: macOS's `/bin/bash` 3.2
  skips the EXIT trap when a FOREGROUND command dies of SIGINT sent to the
  whole group, and the #835 implementation review measured the folder left
  that way. The first version of this section said SIGINT was measured
  clean; that was measured only with a command in the background
  (`sleep & wait`), a shape `deploy.sh` does not have.

  What the app sends, and where it lands. Cancel (`ScriptRunner.cancelByUser`)
  types ^C into the run's terminal, then, if the run is still going two
  seconds later, `ScriptRunner.terminate` sends SIGTERM to bash ALONE; Stop,
  quit and `PlanShareRunner.cancel` send that SIGTERM straight away. The ^C
  reaches the whole group as SIGINT only while no `docker exec -it` holds the
  terminal. While one does (the deploy's and the plan share's own steps), its
  raw mode passes the ^C into the builder, to the command running there, and
  bash sees no signal at all: that command ends and the exec returns its
  status. In a deploy, `set -e` then ends the run through the EXIT trap; in a
  plan share, `share_plan "${_plan_opts[@]}" || _share_rc=$?` keeps the status
  (the `||` turns `set -e` off for that call), the run writes its result
  marker, and `exit "$_share_rc"` ends it through the same trap.

  SIGTERM and SIGHUP are deliberately NOT trapped. The fix round traps them
  too, and the fix review (N1) measured the cost: a trapped signal waits for
  the foreground command to finish, so SIGTERM to bash alone against a 20 s
  command ended the run in 19.7 s with the trap and 0.0 s without it, and
  the app's Stop waited for the whole deploy. Untrapped, bash 3.2 ends at
  once and still runs the EXIT trap. Measured under `/bin/bash` 3.2 with
  `sleep 20` in the foreground, the old block (cbc50a2ec) and the new one
  alike: SIGTERM and SIGHUP, to the group or to bash alone, end the run in
  0.0 s and leave no folder. SIGINT to the group ends it in 0.0 s (old: the
  folder left; new: none). SIGINT to bash alone waits for the command, in
  both (19.7 s), and leaves no folder; nothing in the app sends that. A
  signal to bash alone leaves the foreground command running after bash has
  gone, as it did before #835. `test_deploy_token_handoff.py` sends each
  signal to the group, and SIGTERM and SIGHUP to bash alone with a 1 s limit
  (the trapped block took the test's 5 s cap for both).

  A known limit, in the old block and the new alike: a stop while the
  WRITING step runs (the `docker exec -i` that makes the folder and fills
  it) leaves the folder, because its name has not come back to
  `DEPLOY_PAT_FILE` yet and the EXIT trap has nothing to remove. It stays in
  the builder's `/tmp` until the builder is recreated (a new toolchain, or a
  container recreated for its mounts), the same as after SIGKILL below.
  The window is the length of one `docker exec`.

  Nothing in the EXIT trap may fail: under `set -e` a failing command there
  becomes the run's exit status (`test_deploy_sh_plans.py` met it).

The secret is never in an argument list, a `docker exec -e`, the console or
the trail; `test_deploy_token_handoff.py` feeds made-up tokens and searches
all four. What this protects against is two deploys crossing, and no more:
every `docker exec` in the builder runs as root, so any process inside it
can list and read `/tmp/deploy_pat.*` while a deploy holds one. Inside the builder the token still reaches `deploy.py` as
`NETLIFY_AUTH_TOKEN` or `CLOUDFLARE_API_TOKEN` in the environment of that one
command, as before: wrangler reads it from there. A run killed with SIGKILL
between the hand-off and the reading step leaves its 0700 folder in the
builder's `/tmp` until the builder is recreated; nothing sweeps `/tmp/deploy_pat.*`,
because a sweep could remove a hand-off another deploy is about to read, the
fault this replaced. Rejected: a lock around the old fixed file (it would have to
be held from the write in one `docker exec` to the read in the next, across two
processes; a file of its own needs no lock), and handing the token over as
`docker exec -e` (it is then in the Mac's process table).
Measured with stand-ins only: no credential of the teacher's was used. Windows
deploys natively with the token in its own process's environment and has no
shared file.

**Two previews on one address.** A serving preview chooses one of the
builder's four addresses (8081-8084), and each program chooses on its own
(mac: `PreviewLeases`, one process), so two programs could hand two previews
the same one, and the second's `kill_existing_quartz` stopped the first (3 of
3). `build_site.py` now CLAIMS the address at the start of a serving run, under
one `flock` for the builder, for as long as its build runs; a run whose address
another live preview claimed exits 75 before it builds anything, with
`shared-rules.json` → `twoPreviewsOneAddress.sentences.launcher`, and
`preview.sh` writes `launcherLineWhenItsAddressIsAnotherPreviews` on the trail.
The same course and section started again takes its claim over. A claim
counts only when it PROVES its holder: the process id is alive AND that
process started when the claim recorded (the kernel's boot id and field 22
of `/proc/<pid>/stat` in the builder). The id alone proved nothing: the
builder's `/tmp` outlives a restart and the builder hands out the same ids
again after one (pid 19 three times of three), so the first version refused
a preview, with exit 75, for one that did not exist (the #835 implementation
review's reproduction; `test_two_previews_one_address.py` →
`AfterARestartInARealBuilder` repeats it in a real builder when
`PLANTOIR_PREVIEW_CLAIM_IMAGE` names an image: the first version failed it
two runs of three, the third skipped because the id did not come back; the
new code passed three of three). A claim that proves nothing is taken over,
and `preview.sh` asks `a_claim_that_proves_nothing` before the build so the
trail says so (`launcherLineWhenALeftClaimIsTakenOver`). The claim is given
back when its build ends, on SIGINT (what Cancel's ^C sends to the group), or
on SIGTERM (what Stop sends, to bash alone) or SIGHUP (a closed terminal),
each made an ordinary exit; SIGKILL leaves it for the next run to take over.
Rejected: moving the second preview to a free address, because `preview.sh`
announces the address before the build and the app opens that one.
`scripts/test_two_previews_one_address.py`.

**The app avoids an address another program serves (#835's third piece).**
Since then a preview lease's sixth line names each section's address
(`file-formats.json` → `workLease.lines`, `1=<moment>@8081`), and the mac's
`PreviewLeases.lease` skips every address another live program's preview
lease in the same working folder names, on any course
(`PreviewLeases.portsServedByOtherPrograms`;
`WorkLeaseDecliningTests.testAPreviewSkipsAnAddressAnotherProgramServes`). That
makes the refusal above rare rather than replacing it, and it is still met in
two shapes: two programs choosing at the same instant (each reads the other's
lease before either is written), and a program that writes no sixth line
(Windows, an older Plantoir). Measured by the test only: two copies of
Plantoir were not run side by side, because the app may not be launched in
this run.

## A course kept for reference is refused in the launcher, early

> **deploy.ps1, measured (bundle 6b):** all 26 `markerAgreement` rows pass against the real launcher (`ReferenceMarkerAgreementTests`, about 100 s). deploy.ps1 ends its "cannot tell" headline with an ASCII hyphen where deploy.sh has an em dash — Windows PowerShell 5.1 reads a script without a byte-order mark in the machine's code page — and the app's `FailureExplainer` reads both shapes into the same sentence.

`deploy.sh` and `deploy.ps1` both read `courses/<CODE>/course_config.json`
before the flag loop and refuse, with a sentence, when it says
`"kept_for_reference": true`. The full reasoning is
[`07-deployment.md`](07-deployment.md) → "A course kept for reference is never
deployed"; three things belong here, beside the launchers themselves:

- **It is in the launcher because the FOLDER destination never reaches the
  container.** That branch copies with `rsync` on the host and exits 0 before
  `deploy.py` is entered — or, since #227, exits 1 when the copy did not
  finish, and makes a relative `--to-folder` a full path from the working
  folder first (see [`07-deployment.md`](07-deployment.md) → "A relative
  folder, and a copy that did not finish") — so a refusal written only in the
  shared Python would not run on it. Measured with the guard removed: the launcher published the
  frozen course and reported `✅ Published: 1 file(s) updated.`
- **Plain shell, not `python3`.** Nothing on that path needs a host
  interpreter today, and the launchers' whole first-run promise is that a
  teacher installs nothing. The check is a `grep` for the key and a second one
  for `course_code`, so the sentence names the code a teacher reads rather than
  the folder.
- **The folder branch records what it published (#379).** Because it never
  enters `deploy.py`, it also does `deploy.py`'s new bookkeeping itself: after
  rsync succeeded, `record_published_pages` copies the build's
  `.visible-pages.json` into `courses/<CODE>/.publish_state/section<N>.published-pages/`
  when its build id is `.build-id`'s — plain `cp` and `grep`, no host
  interpreter, and any failure records nothing and publishes anyway
  ([`07-deployment.md`](07-deployment.md) → "The published-pages record
  (#379)"; `scripts/test_published_pages_record.py` cuts the function out of
  the launcher and runs it). `deploy.ps1`'s folder branch does the same in
  `Record-PublishedPages`.
- **It fails CLOSED.** A settings file that exists and cannot be read refuses.
  A settings file that is absent is left to the course-folder check further
  down, which already says that in its own words.

**There are TWO refusals here, not one.** The second is "cannot tell": the
launchers refuse when the marker is present with a value that is neither
`true` nor `false` — `1`, `"true"`, `True` — and when any object KEY in the
settings carries a `\u` escape. Both are spellings somebody plainly MEANT and
neither is one the app reads as a reference course, so the launcher's refusal
is the only thing between them and a published frozen course; it publishes
nothing and freezes nothing. `app-rules.json` → `failureExplanations` turns
both halves of it back into the sentence a teacher reads when a deploy set to
happen on its own hits one.

The sentence is a constant (`REFERENCE_COURSE_REFUSAL`) rather than read from
the contract, because this runs before `BUILD_CONTEXT` is resolved and under
`--image` it is never resolved at all. `scripts/test_reference_course.py`
compares both launchers' constants with
`contracts/shared-rules.json` → `referenceCourses.refusal.sentence`, and
`verify.sh` greps both files for the guard — the same structural check the
live-reload guard has, for the same reason.

## `--image` is the mac's flag alone

Found 2026-09-06 while wiring the contract's case lists into the Windows suite.
`contracts/app-rules.json` → `launcherFlags.deployExtras` named `--diagnose` and `--image <tag>` as flags
the launchers must both accept. `deploy.sh` parses `--image`; `deploy.ps1`
does not, and cannot — Windows has had no image to name since it dropped
Docker on 2026-08-19. Recorded as `macOnly` rather than closed by adding a
dead flag to `deploy.ps1` so a test would go green, which is the shape of fix
`WINDOWS-BOOTSTRAP.md` §0 exists to forbid.

---

[◀ Previous: The Docker Image](02-docker-image.md) · [Back to index](README.md) · [Next: Course Setup ▶](04-course-setup.md)
