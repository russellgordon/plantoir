# 7. Publishing a built section (`deploy.py`)

> A course chooses **where** it publishes with the `deploy_target` key —
> which the APP reads and turns into a `--target` argument, naming every
> destination (`--target netlify` included, since #668). **`deploy.sh` reads
> the key too, since #668, but only when it is given no destination**
> (Russell, 2026-11-01): `./deploy.sh ICS3U 1` deploys where the course's
> settings say, and every `additional_deploy_targets` entry as a leg of its
> own; `--target` or `--to-folder` still decides when it is typed ("Choosing
> a destination (#668)", below). **`deploy.ps1` does the same since 1.9.3**
> (#739 item 7), with the same rules and sentences
> (`contracts/app-rules.json` → `savedDestinations`). **`deploy.py` still
> reads no key** and defaults to Netlify, so anything driving it directly has
> to pass the flag itself — and since a launcher given no flag now deploys
> EVERY saved destination, anything that means one destination names it.
> Before the launchers read the key, setting it and calling one with no flag
> published to Netlify, silently; that is exactly how a deploy harness came
> to verify a `netlify.app` address three times over and report three green
> Cloudflare publishes (GUI-IMPROVEMENTS row 419)
> (see [the config reference](08-course-config-reference.md)). There are
> four destinations, and most of this page describes the first:
>
> | `deploy_target` | Where it goes | Who does the work |
> |---|---|---|
> | `netlify` (what an ABSENT key means, and the launchers' default) | A Netlify site per section | `deploy.py`, Netlify REST API |
> | `cloudflare_pages` (the new-course default in both apps since #668 — see "Choosing a destination (#668)" below) | A Cloudflare Pages project per section, at `<project>.pages.dev` | `deploy.py`, via wrangler in the image |
> | `github_pages` (#669) | A public GitHub repository per section, at `<account>.github.io/<repository>/` | `deploy.py` with `github_pages.py`, GitHub's REST API and one git push written in Python |
> | `local_folder` | A folder on the teacher's own machine, one `sectionN` subfolder per section | the **launcher**, host-side — the container is never involved |
>
> Whichever is chosen, the thing published is the same built
> `public/` folder; only the transport differs. The three newer
> destinations are described at the end of this page.
>
> **A course can publish to more than one destination now, for
> redundancy** — see `additional_deploy_targets` in
> [the config reference](08-course-config-reference.md). `deploy.py`
> itself is unaware of this: it still does exactly one destination per
> invocation, exactly as below. Redundancy is entirely an APP-layer
> concern — the app (or the scheduled-deploy shell script it writes)
> simply invokes `deploy.py` once per configured destination, in
> sequence, and one destination failing does not stop the others. See
> `mac-app/QuartzTeachers/Scripting/MultiDestinationDeployRunner.swift`.

[◀ Previous: Quartz Customizations](06-quartz-customizations.md) · [Back to index](README.md) · [Next: course_config.json Reference ▶](08-course-config-reference.md)

`scripts/deploy.py` publishes the built `public/` folder for one section to
Netlify. It deliberately does **not** use the Netlify CLI — it speaks the
Netlify REST API directly with Python's standard library (`urllib`), which
keeps the container free of another Node toolchain and gives precise control
over the deploy method.
It trusts the image's Debian certificate store, which since #639 is held at
least at `ca-certificates 20250419+deb13u1` by its own layer and checked by
`verify.sh` ([02 → The certificate store](02-docker-image.md#the-certificate-store-639-v190)).

## Prerequisites and inputs

- The static site must already exist at
  `courses/<CODE>/.merged_output/section<N>/public/`. The deploy launcher
  never builds it: if that folder is missing or empty it stops and tells the
  teacher to run preview with `--build-only` first. On macOS that path is a
  shortcut out of the working folder (see
  [the build pipeline](05-build-pipeline.md)); `deploy.py` follows it for the
  work but names the `courses/…` spelling in everything it says, because that
  is the path the teacher knows.
- `NETLIFY_AUTH_TOKEN` must be in the environment. The deploy **launcher**
  owns the token (macOS Keychain / Windows Credential Manager — see
  [launcher scripts](03-launcher-scripts.md#deploysh)) and injects it; the
  Python script refuses to run without it and never stores it.

## First deploy: site creation and naming

On first deploy of a section, the script creates a Netlify site via
`POST /api/v1/sites` (or under a team with `--team <slug>`). The suggested
site name encodes everything a teacher needs to recognize it later:

```
<course>-s<section>-<year>-<lastname>     e.g.  ics3u-s1-2025-gordon
```

- The teacher's last name is asked once and cached in
  `courses/.internal/profile.json` (a hidden folder that deploy also adds to
  `courses/.gitignore`, along with `_backups/`). It is asked for only at the
  moment a NEW site or project is being named, never on a repeat publish —
  and never at all under `--non-interactive`.
- Names are sanitized to Netlify's subdomain rules, and name collisions
  (Netlify site names are global) trigger a retry prompt with an
  auto-suggested `-02`, `-03`, … suffix.
- In the app both are asked BEFORE the deploy, in one sheet (#1019, below);
  the script still asks, and the app types what the teacher gave.

**None of those questions may be asked of a publish that runs on its own**, and
`--non-interactive` is how that is enforced. A scheduled publish runs at half
six with the app closed, so a question it puts to a teacher is put to nobody,
and both ways that ended have been seen: with a terminal `input()` BLOCKS —
measured at 45 minutes, the site simply not updated in the morning with nothing
to say why — and without one `prompt()` returns its DEFAULT silently, so the
site is created at an address nobody chose, and on a machine with no saved
surname an address with no surname in it.

Under the flag every question refuses instead, saying which one it could not
ask and exiting **3**, a code that means that and nothing else. Naming a site
is the question with no safe default: the address is what students type, it is
global to all of Netlify, and changing it later breaks every existing link. It
is reached in two states and both stop — a section that has never been
published (which the app already refuses to SCHEDULE, for the same reason), and
the one that cannot be foreseen: a site that existed when the alarm was set and
has since been deleted at Netlify, so the lookup comes back 404 and falls
through to creating a fresh one. That second state is what this whole feature
was opened on.

Both launchers take the flag and FORWARD it, since the site-name question lives
in the Python; both also guard their own prompts with it. Nothing changes
without the flag: a teacher at a keyboard gets every prompt they got before.
See [launcher scripts](03-launcher-scripts.md#deploysh),
`contracts/app-rules.json` → `launcherFlags.nonInteractive` for what is
refused, and `launcherFlags.deployExtras` for the flag itself.

The created site's identity is saved as a **marker file** at
`courses/<CODE>/.netlify_sites/section<N>.json` so subsequent deploys go to
the same site. (An older layout stored the marker inside the merged output —
which gets wiped by `--full-rebuild`; markers found there are silently
migrated to the stable location. This is also why marker storage lives under
the *course* folder, not the *output* folder.)

**One thing removes that marker, and only on purpose.** Rolling a section over
to a new year asks the teacher whether this should be a new website or last
year's, and on "a new website" the marker is **renamed aside**, never deleted —
it holds the site id and admin address, and is the only way back. The next
deploy then finds no marker and asks what to call the new site, exactly as a
first deploy does. Every destination type is released, not just the one the
course is configured for now, because a section pinned to a destination it no
longer uses would otherwise keep publishing there. Rolling over also turns off
any publish scheduled to run on its own: a released section has no agreed site
to publish to, and an unattended run has nobody to ask what to call one.

The `*.netlify.app` address need not be the address anyone shares: a
teacher can attach a **custom domain** to the site in Netlify and record
it per section in `course_config.json`
(`custom_domains.sections.section<N>`) — the app's published-site links
then wear that domain (host swapped, path preserved, https). `deploy.py`
itself does not consume the key; the domain is configured on Netlify's
side as usual.

## Every deploy: the delta algorithm

Netlify supports a
[file-digest deploy method](https://docs.netlify.com/api/get-started/#deploy-with-the-api):

1. **Manifest.** The script walks `public/`, SHA-1-hashes every file, and
   posts `{"files": {"/index.html": "<sha1>", …}}` to
   `POST /sites/<id>/deploys`.
2. **Required list.** Netlify replies with the digests it has *not* seen
   before — typically a small fraction of the site.
3. **Uploads.** Each required file is `PUT` to
   `/deploys/<id>/files/<path>` as a raw octet stream. Only one upload is
   needed per unique digest even if several paths share content.

Deploys always go to **production** (no draft deploys), matching the
"publish what I previewed" mental model.

### A deploy builds first exactly when something changed (#768)

Since #768 every way of deploying, typed at a command line or pressed in the
app, reuses the last build only when nothing in the course changed since the
build that made it started, and builds again first otherwise (Russell's ruling,
2026-11-12). `deploy.sh` asks before every destination, folder included, in
the same decision as the toolchain question below; `deploy.py` looks for the
build in `toolchain_paths.WORK_DIR` (the literal `/tmp/quartz-builds` it read
until then never matched on Windows, so every Netlify and Cloudflare deploy
there rebuilt) and asks the same question as a backstop, except where
`deploy.sh` passed `PLANTOIR_PAGES_ALREADY_ASKED=1`. A deletion counts (#741).
A deploy typed for a section never built still refuses with "Built site not
found". The rule and its cases: `contracts/app-rules.json` →
`buildFreshness.reuseTheLastBuild`; why, measured and rejected:
[05 → "A deploy asks for itself whether anything changed (#768)"](05-build-pipeline.md#a-deploy-asks-for-itself-whether-anything-changed-768).
A teacher notices one thing: `./deploy.sh` typed after an edit takes a build
longer than it used to. That is the fix.

### Automatic production rebuilds (a site an earlier version built, #746)

Since v1.9.2 a deploy also builds first when the site was built by an earlier
version of Plantoir: every build stamps `section<N>/.built-with-toolchain`,
`deploy.sh` compares it with its own `$IMAGE` for EVERY destination (folder
included) and runs `preview.sh --build-only` when they differ — which also
remakes a workspace still running an older image, something `deploy.sh` never
did on its own — and `deploy.py` asks the same in `ensure_base_url_and_rebuild`.
Without it 1.9.1's stylesheet changes never reached a redeployed site. What was
measured, the fix and what was rejected:
[05 → "Which toolchain built a site (#746)"](05-build-pipeline.md#which-toolchain-built-a-site-746).
`deploy.ps1`'s folder publish asked the toolchain question from 1.9.3 (#749);
since #799 it asks the WHOLE question before every destination, folder,
Netlify and Cloudflare: one call to the shared Python's
`why_build_before_deploying` (a preview's site, the toolchain, the clock,
the pages), and anything but a plain `reuse` builds first, in the one
rebuild function, `Invoke-BuildFirstWhenAsked`, which also writes the "site
built again before deploying" trail line. The Windows section of 05 says how,
why the toolchain's id is remembered there, and why there are two call sites
(the native run's comes before any token is in the environment).

### Automatic production rebuilds (live-reload detection)

A preview build embeds a live-reload WebSocket client (`ws://localhost:<port>`)
into generated HTML pages. Deploying those directly would cause students'
browsers to prompt for local network permissions. `deploy.py` detects the
client — its script TAG followed by its first statement, not the bare address,
since #291 — in any page under `public/` (every `*.html`, since 2026-09-05 — see
"One rule, six readers" below) and automatically re-executes a clean static
build inside the container-internal workspace (`/tmp/quartz-builds/...`),
mirroring the production assets back to `public/` before uploading.

**`deploy.py` does not cover every destination, and the gap was real.**
Publishing to a folder never enters the container — the built site already sits
on the host, so `deploy.sh` / `deploy.ps1` mirror it across directly and
`deploy.py` is never reached. That destination therefore had no such check at
all until 2026-09-05, and publishing straight after a preview shipped the
live-reload client: measured at 230 of 244 files. The app was never exposed,
because build freshness (`contracts/app-rules.json` → `buildFreshness`) forces a
rebuild when the built site was made by a preview — but from the command line nothing did.
The launchers now make the check themselves before mirroring, and rebuild.

Two details of that guard are worth knowing, because both were got wrong once:

- **It waits on the WHOLE TREE, not the front page.** Serve mode bakes the
  client into every page and the host mirror is replaced file by file, so a
  clean front page can sit in front of hundreds of stale preview pages.
  Publishing that mixture is worse than publishing the preview wholesale,
  because the front page looks right and nobody looks further.
- **The rebuild stops a preview that is still serving that section**, because
  the preview's sync watcher mirrors the serve build to the host every second
  and would otherwise overwrite the rebuild within a second of it finishing.
  See [the build pipeline](05-build-pipeline.md#a-build-for-publishing-stops-that-sections-preview).

Both guards are exercised by `verify-deploy.sh`, which publishes to every
destination and then fetches each site back and reads it. **It is bash, and it
runs on the mac only** — so the PowerShell half of these guards is not covered
by it, which is how the next paragraph's defect survived.

**A third detail, learned the expensive way on Windows.** The PowerShell port
of the tree check was written from the mac, where it could not be run, and it
used `Select-String -Quiet` on a pipeline of files. That returns one result
PER FILE rather than one answer for the tree, and a non-empty array is TRUE in
PowerShell whatever is in it — so the check was true for any site with two or
more pages, which is every real site. Publishing to a folder therefore could not succeed on Windows at
all: it always claimed the site was a preview build, always rebuilt, always
waited the full timeout, and always refused. It is now `Test-CarriesLiveReload`
in `deploy.ps1`, which tests for a match object rather than a Boolean. The
general rule for PowerShell written from the mac: `-Quiet` is not a scalar when
the input is a pipeline.

What the folder leg SAYS when it has to rebuild is deploy.sh's two lines, word
for word since v1.4.3 (#407 on the mac, #438 here): "Rebuilding it before it is
deployed" and "Nothing was deployed, rather than deploying pages students'
browsers would ask about", because publishing marks a page for the website and
this step is the deploy. `deploy.ps1` prints "..." where deploy.sh prints "…"
(every line it prints is ASCII, and the file has no byte-order mark for
Windows PowerShell 5.1 to read one by).
`LauncherRulesContractTests.TheRebuildLinesAreDeploySHsWordForWord` reads both
lines from deploy.sh rather than retyping them. The other three rebuild lines
("Could not rebuild this site before deploying it…", "The rebuilt site has not
appeared. Nothing was deployed.") followed in v1.4.4 (#441) and the same test
pins them, with deploy.sh's leading "❌ " trimmed; every other deploy.ps1 line
that said "published" for a deploy moved with them ("Deploy and publish: the
two words (v1.4.4, #443)", below). Since #799 those lines are printed before
any destination, not only the folder leg, and the pages and clock pairs
("Something in this course has changed since its site was last built…",
"This site's last build is dated later than now…") are pinned by the same test.

#### One rule, six readers (GitHub #136, 2026-09-25)

Whether a built site is a preview's is asked in six places, and until #136
they did not agree:

| Reader | Where | What it reads | What it looks for (#291) |
|---|---|---|---|
| `BuildFreshness.builtForPreview` (mac) | `mac-app/QuartzTeachers/Models/BuildFreshness.swift` | every `*.html` under `public/`, as bytes — the front page ALONE until #136 | `carriesLiveReloadClient`: every occurrence of the client, whitespace stepped back over, then the tag |
| The scheduled publish's own check (mac) | `ScheduledDeploy.oneShotCommand` | `LC_ALL=C grep -rzqs --include='*.html'` over `public/` — `index.html` alone until #136 | `BuildFreshness.liveReloadPattern`, the contract's `asABasicRegex` |
| `deploy.sh`, every destination | one `site_carries_preview_client`, called four times: first in `why_this_deploy_builds_first`, which asks a preview's site before the toolchain for every destination (#768), then three times in the folder leg | the whole tree, since 2026-09-05 | `LIVE_RELOAD_CLIENT_PATTERN`, under `LC_ALL=C grep -rzqs` |
| `toolchain_paths.site_carries_preview_client` (deploy.py's `main` and `why_build_before_deploying`, Netlify and Cloudflare, both platforms) | `public_dir.rglob("*.html")` | the whole tree, since 2026-09-05, as bytes | the contract's `scriptTag` and `client`, read from the contract; one Python copy since #768 |
| `deploy.ps1`, folder leg | `Test-CarriesLiveReload` | the whole tree, line by line | still the bare address — **owed on [#272](https://github.com/russellgordon/plantoir/issues/272)**. *Since #799 deploy.ps1 DECIDES with the shared Python's `site_carries_preview_client` (the row above), before every destination; `Test-CarriesLiveReload` runs only after a rebuild, in its wait and its "still carries" refusal.* |
| `BuildFreshness.BuiltForPreview` (Windows) | `Plantoir.Core/Models/BuildFreshness.cs` | the front page alone — owed on #272 | still the bare address — owed on #272 |

(Windows' scheduled task built unconditionally until #799, so it had no check
to get wrong. Since then it asks the shared Python before it builds, the
`toolchain_paths.site_carries_preview_client` row above, through the same
lines deploy.ps1 asks with; and deploy.ps1's own question runs before EVERY
destination, not only the folder leg.)

**Why the apps being narrower mattered.** The built tree is replaced file by
file, so a clean front page in front of a preview's pages is a real state. The
app called it deploy-fresh and skipped its own build; the launcher then saw the
client and rebuilt under the DESTINATION's leg. On the Deploy button that shows
the deploy-only milestones while a build is in fact running. On the mac's
scheduled publish to a folder it was worse: a question the rebuild stopped for
came back through `deploy.sh`'s exit 3 and was recorded as the folder's
(`neededAnAnswer`, sending the teacher to Publish) rather than the build's
(`buildNeededAnAnswer`, sending them to Preview). Now the app and the overnight
check read the same tree, so whenever `deploy.sh` would rebuild, the build leg
already has. `deploy.sh`'s own rerun is kept: it is what protects
`./preview.sh` followed by `./deploy.sh --to-folder` typed at a command line.

**The rule is data**: `contracts/app-rules.json` → `buildFreshness.previewBuild`
— the `signature`, `where` it is looked for, and fifteen `cases` (nine until
#291), each a tree of pages. The mac suite runs the app's check (`BuildFreshnessTests`) and the
overnight shell (`ScheduledPublishOutcomeTests`) against it;
`scripts/test_preview_build_detection.py` cuts `deploy.sh`'s pattern and
function out of the launcher and runs them under a UTF-8 locale, and runs the real `deploy.py`, against the same list —
in `verify.sh` and in Windows' `PythonToolchainTests`. `deploy.ps1` is Windows'
to run against it. Its `notShared` says what the cases deliberately leave out.

**The details each reader has to get right, and why:**

- **Bytes, not text — and so `LC_ALL=C` in every grep, `deploy.sh`'s
  included (since #291).** A page that is not valid UTF-8 must not change the
  answer. Reading as a Swift `String` would make one such page force a rebuild
  on every publish forever; `deploy.py` reads `read_bytes()`. **Measured**
  (macOS 26.6, `/usr/bin/grep` 2.6.0-FreeBSD): under a UTF-8 locale `grep`
  does NOT find the signature on a line that also holds an invalid byte
  (exit 1); under `LC_ALL=C` it does (exit 0). Until #291 that miss needed the
  byte on the SAME line, and it erred safe (a Terminal's `deploy.sh` called
  such a page clean while the app, reading bytes, rebuilt first), so #136 wrote
  it down rather than touch the launcher. With `-z` (next bullet) a record is
  the whole FILE: `LC_ALL=en_US.UTF-8 grep -zq` on a real preview page with
  `\xff\n` prepended exits **1** and `LC_ALL=C` exits **0**; a stray `E9` just
  before `<body` gives the same 1 and 0. A bad byte AFTER the client does not
  cause the miss (0 in both locales). Quartz writes the client at the end of
  `<body>`, so an invalid byte almost anywhere in a preview's page — anywhere
  before the client — would read it as clean, and a preview's page read as
  clean is a preview PUBLISHED. So `deploy.sh` now carries `LC_ALL=C`
  (`site_carries_preview_client`), and the case is pinned (case 15,
  `invalidUTF8Before`). The Python test and the overnight test both run their
  shell under `en_US.UTF-8`, so neither passes by borrowing a C locale from
  launchd or CI.
- **One record, not lines (#291).** Quartz writes the client's tag at the end
  of one line and its first statement, after eight spaces, at the start of the
  next (measured: lines 131 and 132 of a real preview's `index.html`). A
  line-by-line reader cannot see the pair at all, so every reader reads a page
  whole: `grep -z` in the shells, bytes in Swift and Python, and — owed on
  #272 — `Get-Content -Raw` or `ReadAllBytes` in PowerShell, whose
  `Select-String` is line-based and case-insensitive. The pattern is a BASIC
  regex: under `-E` BSD grep refuses it (`parentheses not balanced`, exit 2),
  because the client holds a literal `(`.
- **Hidden folders included** — `grep -r` and `rglob` both look inside them, so
  the Swift enumerates without `.skipsHiddenFiles`.
- **A page that cannot be opened is passed over; a front page that cannot be
  opened means rebuild.** The launchers skip an unreadable page (`2>/dev/null`,
  `except OSError`). The overnight line says `! [ -r index.html ] || … grep
  -rqs …`: measured, BSD grep with `-s` exits 0 on a match elsewhere and 2
  otherwise, which an `if` reads as "no", so the front page needs its own test.
- **The front page first.** A real preview's build carries the client in every
  page, so it answers from one file.

**Cost — measured on an Apple M4 Pro, macOS 26.6**, a standalone copy of the
Swift scan run 20 times against real sections (read-only): a clean 244-file /
230-page section 6.5–7.8 ms warm, 54 ms on the first run in a fresh process; an
864-file / 353-page section about 12 ms warm, 72–82 ms first. A real preview's
build answers in 0.1 ms. The front-page-only read it replaced took 0.02 ms.
**Re-measured for #291** (2026-09-26, same machine, `swiftc -O`, 20 runs each,
old byte search against the new tag-and-client search on the same copy): the
244-file / 230-page ADA1O section 8.0–9.3 ms median warm for the new rule
against 9.4–12.7 ms for the old, 10–15 ms first; a 976-file / 920-page tree
(that section four times over — every file a page, so heavier than the
353-page section above) 29–36 ms median warm for both, 34–114 ms first. The
new rule costs nothing measurable: the client is rare, so each page is still
one `range(of:)` pass. It
runs once per Publish press, on a path that then builds or uploads for seconds
to minutes, so it stays synchronous on the main actor.

**Rejected:**

- *Giving `deploy.sh`'s rerun its own exit code*, so the wrapper could tell a
  build question from a destination's: a launcher contract change Windows
  shares, for a fault that was the app's check being narrower.
- *Removing `deploy.sh`'s rerun*: it is the only guard on the command line.
- ~~*Adding `LC_ALL=C` and `-s` to `deploy.sh`*: correct, but a publishing-path
  launcher change for a state Quartz cannot produce; written down instead.~~
  **Reversed by #291**: `-z` made the invalid-byte miss whole-file and in the
  UNSAFE direction, so `deploy.sh` now carries both (see "Bytes, not text").
- *Reading pages as `String`*, for the reason above.
- *Sampling the front page and a few others*: cannot promise the answer, and
  the whole walk costs about 12 ms.
- *Moving the scan off the main actor*: unnecessary at these numbers.
- *A home in `shared-rules.json`*: `buildFreshness` already lives in
  `app-rules.json`, and one rule gets one home.
- *A narrower signature*, left for later at #136 — and taken up by
  [issue #291](https://github.com/russellgordon/plantoir/issues/291); see
  "What is looked for" below for what was chosen and which narrower strings
  were measured and rejected.

#### What is looked for: the client's tag and first statement (GitHub #291, 2026-09-26)

**The fault.** Every reader looked for the bare `ws://localhost:`, and any page
whose note MENTIONS the address carries that. Measured in a production build of
stock Quartz v4.5.0: one networking lesson carried it **20 times on 7 lines**
(title, meta tags, breadcrumb, heading, link, prose, code). So a folder publish of that course waited
30 s for a clean tree it could never get and refused, every time; on Netlify
and Cloudflare, and in the app and the overnight check, it rebuilt on every
publish.

**The rule** (`signature` in the contract): the client's script TAG,
`<script type="application/javascript">`, then any run of `between` bytes
(space, tab, LF, VT, FF, CR — POSIX `[[:space:]]` in the C locale, not a
Unicode `\s`), then the client's first statement,
`const socket = new WebSocket('ws://localhost:`. Source: Quartz v4.5.0
`quartz/plugins/index.ts:26-38` (an inline `afterDOMReady` script, a template
literal with a leading newline and eight spaces) rendered by
`quartz/util/resources.tsx:26` (`type={moduleType ?? "application/javascript"}`,
no other attribute). Plantoir passes no `--remoteDevHost`, so the `wss://`
branch is never taken. `asQuartzWritesIt` holds the bytes verbatim, and every
test fixture that needs a preview's page READS it rather than retyping one — a
retyped fixture could pass against a wrong constant.

**Why a page's words cannot produce it.** Quartz writes `<` as `&lt;` in text
AND in attribute values (measured:
`content="&lt;script type=&quot;application/javascript&quot;> const socket = …"`
in a meta description), Shiki splits a `js` or `html` fence into spans, and
smartypants turns `'` into `‘` in prose. A raw `<script` can only come from raw
HTML the teacher typed — and a page that holds the client verbatim as raw HTML
really does open a socket to the reader's machine (`notShared` (3)).

**Narrower strings, measured and rejected** (production pages of the same
build; "match" is a false positive):

| Looked for | The networking lesson | A page with no description |
|---|---|---|
| `ws://localhost:` (until #291) | match | match |
| `new WebSocket('ws://localhost:` | match — the meta description (`'` is not escaped in attributes), inline `<code>`, an un-languaged fence | match |
| `const socket = new WebSocket('ws://localhost:` | match — inline `<code>`, the un-languaged fence | match |
| the tag, whitespace, the client, read as one record | no match | no match |

And *"the tag is present and the client is present"* is wrong too: a
production page already holds `<script type="application/javascript">` once,
for Quartz's own inline script, so the networking lesson has both (case 10).
The Swift therefore tries EVERY occurrence of the client, not the first — a
preview's networking lesson mentions the statement in its words before Quartz
writes the real client at the end of the body (case 12).

**Also rejected:**

- *The tag alone at the end of a line*, which a line-based grep could keep:
  Quartz's own inline script has the same tag, and any future inline resource
  with a leading newline would match. It marks "an inline script", not the
  client.
- *A marker we add* (a Quartz patch writing `data-plantoir-preview`, or a file
  beside `public/`): every preview build already on a teacher's disk predates
  it, so the old text rule would have to stay as a fallback — the fault again —
  and a marker file cannot see the file-by-file mixture #136 exists for.
- *Detecting by `--serve` in a build record*: the same transition hole, and the
  launchers keep no such record.
- *A tag that allows other attributes* (`<script[^>]*>`): Quartz v4.5.0 writes
  exactly one, and a looser tag only widens what raw teacher HTML can match.
- *Editing `deploy.ps1` from the mac*: its last mac-written port was true for
  every site of two or more pages ("A third detail", above), and there is no
  `pwsh` on this Mac, so it would ship unrun PowerShell on the publishing path.
  Windows did it itself on #272 (2026-09-30): `Test-CarriesLiveReload` reads
  each page whole as bytes (ISO-8859-1, one to one) and matches the tag, the
  explicit byte class `[ \t\n\x0B\f\r]*` and the client case-sensitively,
  with `-Force` so hidden folders count and an unreadable page passed over
  rather than thrown on under `$ErrorActionPreference = 'Stop'`.
  `windows-app/test_launcher_rules.ps1` runs all 15 cases against it; measured
  on an i5-8365U (Windows 11 build 26200): 32–35 ms warm for a preview build,
  78–86 ms for a clean 299-page section read whole.
- *A new activity-trail event* ("rebuilt because the site was a preview's"):
  the piece narrows WHEN an existing behaviour fires, and what a teacher sees
  change — the folder publish succeeds, Publish skips a needless build — is
  already recorded by the publish and build events. If it is wanted, it is its
  own issue on both platforms.

**Jobs already scheduled keep the old line.** The overnight check is written
into each job's script when it is scheduled, so a job set before #291 still
greps the bare address, line by line, until it is rescheduled. That errs SAFE —
a page that mentions the address is rebuilt every morning, as it always was —
so nothing migrates it.

**Raising Quartz means re-measuring the client's bytes.** If they move, the
rule matches nothing, every preview reads as production, and a preview is
PUBLISHED. Two canaries fail on that day: `verify.sh` reads the image's
Quartz template for the client as one record in the C locale and requires the
inline script to open with nothing but whitespace before `const socket = new
WebSocket(` — an ADJACENCY check, so a comment or `"use strict"` inserted first
fails it (mutation-checked); three separate fixed-string greps, its first form,
would have passed that change (found by review) — plus the address and the
tag's type as words (seconds, no serve cycle); and `verify-deploy.sh` reads a real serve-mode page against `asABasicRegex`.

**Cancelling a publish ends it quietly (GitHub #259, 2026-09-25).** The
progress view's Cancel types a `^C` (`ScriptRunner.cancelByUser`), which reaches
`deploy.py` as `KeyboardInterrupt` wherever it is waiting — most often inside
this production rebuild. It used to escape and print a Python traceback (26
lines during the rebuild, 10 at the surname question, measured through a pty);
`deploy.py` now enters through `run_until_stopped()` and exits 130 with nothing
printed, and a rebuild or a wrangler run that reports 130 or −2 is read as the
same Cancel rather than as a failure. The app decides a cancelled leg by its own
flags, not by that 130; the code is for every other reader (a terminal,
`deploy.sh`'s `set -e`, `deploy.ps1`). A Cancel during the upload now also drops
the uploads still queued — before the fix round, 25 of 40 went up after it — and
since neither Netlify nor Cloudflare publishes a half-finished upload, the site
stays as it was, except for a Cancel in the last second or two, once the final
files are already on their way. **Only that Cancel sends a `^C`** — the Stop Preview and console Stop
buttons end the process without one (SIGTERM raises no `KeyboardInterrupt`), so
nobody should expect this handler to be what covers them; they never printed the
traceback. The reasoning, the numbers and what was rejected are in
[the build pipeline](05-build-pipeline.md#stopping-a-build-exit-130-and-no-traceback).

### Why determinism matters

The delta algorithm is the reason several build-side customizations exist:

- the [steady OverflowList ids](06-quartz-customizations.md#b2-steady-ids-in-overflowlisttsx)
  (a random id changed every page, every build),
- `TZ=UTC` and a fixed `SOURCE_DATE_EPOCH` in the build environment,
- dropping git/filesystem dates in favour of frontmatter
  ([C1-2/C1-3](06-quartz-customizations.md#c1-applied-on-first-build--full-rebuild)),
- the Curriculum `created` sync being conditional ("only if newer") rather
  than a blind bump on every build.

With those in place, an unchanged page hashes identically build after build,
and a typical daily deploy uploads a handful of files instead of the whole
site.

### Diagnostics

`--diagnose` prints a category breakdown (html / styles / scripts / images /
fonts / …) of what Netlify requested and writes the full ordered list to
`public/_required_last_deploy.txt`. This exists to answer the question "why
did that deploy upload 400 files?" — the usual culprit being some
nondeterminism reintroduced into the build.

### Suppressing Netlify's own ad badge

Netlify can inject a "Powered by Netlify" badge — and a matching pre-launch
toolbar — into any public site on a free-tier project (rollout confirmed
2026-08-21). There is no API field to turn it off: its published OpenAPI
spec has nothing named `badge`, `powered_by`, or `premium` anywhere on the
`Site` object, so the only documented control is a per-project dashboard
toggle — not something that scales to hundreds of teachers' class sites.

Netlify's own docs name the one lever that *is* automatic: the badge only
renders through an inline `<script>` injected at their edge, and a
Content-Security-Policy whose `script-src` omits `'unsafe-inline'` makes the
browser refuse to run it
(<https://docs.netlify.com/manage/projects/powered-by-netlify-badge/>):
"Neither the badge nor the pre-launch toolbar appears, and no other project
functionality is affected."

A fixed CSP would be fragile — Quartz's own build does emit a few inline
`<script>` blocks (a search-index prefetch trigger, a callout-collapse
handler, a Mermaid pan/zoom script), and a hardcoded allow-list would go
stale on a Quartz upgrade or silently break a teacher's own embedded
`<script>`. So `write_netlify_headers_file()` scans the actual built
`public/` folder at deploy time — every `.html` file, every unique inline
`<script>` body, SHA-256-hashed, plus the host of every place the site's
scripts load code from (a `<script src="https://…">`, and since #594 the
`https://` argument of a dynamic `import(…)` — see "Code a page's scripts
LOAD is a script source too" below) — and writes `public/_headers` with a
policy built from what is really there:

```
# Plantoir: keeps Netlify's own ad badge off. Rewritten on every deploy; edit the lines outside this block, not these.
/*
  Content-Security-Policy: script-src 'self' 'unsafe-eval' 'sha256-…' 'sha256-…' …;
```

Only `script-src` is set, never `default-src` — nothing else about a page
(images, fonts, styles, network requests) is restricted. Nor are frames: a
YouTube or Vimeo player (#692, `youtube-nocookie.com` and
`player.vimeo.com`, documentation/06 T) loads untouched by the policy, and a
page holding one is never isolated (`codeRunnerBlocks.isolation`, reason
`frame`). This runs on the
Netlify path only, right after any production rebuild above and right
before the delta-deploy manifest is built, so `_headers` rides along in the
same SHA-1 manifest as every other file. It is deterministic build to build
(same content ⇒ same hashes ⇒ same file), which matters for the same reason
covered under "Why determinism matters" above. Tested in
`scripts/test_deploy_netlify_headers.py` (no Docker needed — `verify.sh`
runs it before the image build).

**Graphs rely on `'unsafe-eval'` (#485 E1).** function-plot, which draws a
page's ` ```functionplot ` graphs, compiles each function with `new
Function`, which is `eval` to a Content-Security-Policy. The policy above has
always allowed it; a change that dropped `'unsafe-eval'` would leave every
graph on a Netlify site showing its text instead (the figure's own fallback)
with nothing failing at deploy time. The script is a file from the site
itself (`static/function-plot/`), loaded by the bundled `postscript.js`, so
no inline script is added and no new hash is needed. Cloudflare Pages sets no
policy. Not yet measured on the live hosts; `verify-deploy.sh` is where that
is done before the release.

**A PhET simulation's inline scripts are hashed too (#674).** A simulation
is a single web page full of inline scripts, carried at
`static/phet/<sim>/index.html`; `_collect_inline_script_policy` reads every
built `.html`, so their hashes join the policy with no change to it. The
cost, measured 2026-11-13: gas-properties adds 22 hashes, projectile-motion
20, none shared, so each simulation adds about 1 KB to a header Netlify
sends with EVERY file of the site; a site with gas-properties alone wrote a
policy line of 1,247 characters. Netlify's limit on one `_headers` value was
not found documented. Measured 2026-11-14 on a credentialed test site: a
site of 20 stand-in simulations carrying 421 script hashes wrote one policy
line of 22,766 characters, and Netlify took the deploy and sent that line
whole, once, with each of three answers checked. Where Netlify's limit lies
is not measured; for a site past it, the fallback is to move each
simulation's inline scripts into files beside it at build. No host is added: a simulation loads no
script from another site (`phetFences.download.checks`), and the analytics
script PhET's servers sometimes add is taken out before it is kept.

**A PhET simulation's greyed controls have a rule of their own (#1230,
ruling 288.4).** PhET marks each control a simulation shows greyed, in the
hidden list a screen reader reads, with `onclick="return false"`. That is an
inline handler, so the site-wide policy refused it, and a click sent to a
greyed round choice chose it. When the built site carries a simulation
(`static/phet/<sim>/index.html`), `write_netlify_headers_file` writes a second
marked block AFTER the site-wide one:

```
# Plantoir: lets a PhET simulation's greyed controls stay off. Rewritten on every deploy; edit the lines outside this block, not these.
/static/phet/*
  Content-Security-Policy: <the site-wide policy> 'unsafe-hashes' 'sha256-GZIcz60Uwd6wT3vaYke/atSr53TehbYAPepOa3d03Vw=';
```

The hash is of exactly `return false`, which does nothing but cancel a click.
`'unsafe-hashes'` lets a hash name an inline handler; it also lets the scripts
the policy already names run as handlers, and nothing else. `'unsafe-inline'`
stays out. The rest of the site keeps the policy it had, a site with no
simulation gets no second block, and Cloudflare Pages still gets no policy.

Measured 2026-12-28 on a Netlify site made for it and deleted, with the real
gas-properties 1.1.12, in Chrome for Testing 155 and WebKit 26.6:

| `_headers` | Policies sent with the simulation's file | Greyed controls that stop a click |
|---|---|---|
| the site-wide rule alone | 1, the site-wide one | 0 of 29 |
| the simulation's rule BEFORE `/*` | 1, the site-wide one | not asked: the same policy |
| the simulation's rule AFTER `/*` | 1, the simulation's own | 29 of 29 |

So Netlify does not join two rules' values, and the narrower rule does not win
for being narrower: the LAST matching rule's value is sent, alone. Rules that
set DIFFERENT headers all apply: the simulation's file was sent its
`Cross-Origin-Embedder-Policy` from the live-input block and its policy from
this one. An ordinary page, and an isolated one, were sent the site-wide
policy as before. The advertisement stayed off in both browsers on all of
them: Netlify's script was refused once in each document that carried its
loader (`lib/refused_by_design.mjs`), and its frame stayed clipped to nothing
(`clip-path: path("M 0 0 Z")`). With no policy at all, on the same site, the
frame opened to a drawn box, so that reading can tell the two apart.
(29 is every greyed control in a simulation with all its screens; the rendered
check's page shows one screen, and has 10.) A real screen reader was not tried.
The rendered check's `phet` row clicks every greyed control and fails if one
click gets through.

(Until #494 the host list ended `https://cdn.jsdelivr.net`, because Quartz
linked KaTeX's copy-tex script from there on every page. Since every site
serves KaTeX itself (06 → C2-26), that script is `'self'` and the host falls
out of the list by itself — `write_netlify_headers_file` builds the list
from the scripts the built pages really name. verify-deploy.sh checks a
published Netlify page's CSP no longer names jsdelivr. From #594 to #566 it
named `https://cdnjs.cloudflare.com`, for Mermaid, below; the site now carries
that too, so a site without scripts of the teacher's own names no host.)

**Code a page's scripts LOAD is a script source too (#594, v1.8.2).**
(Since #566, 2026-12-25, diagrams are drawn by the site's own Mermaid, 06 →
C2-41, so the case this was found on is gone; the rule stays for a teacher's
own scripts.) From
the day this policy was written (2026-08-21) until 2026-10-19, every Mermaid
diagram on every Netlify site showed as its source text (`graph TD …`)
instead of a drawn diagram, and nothing failed at deploy time. Quartz draws
Mermaid from an inline `<script type="module">` that does, minified,
`H||=await import("https://cdnjs.cloudflare.com/ajax/libs/mermaid/11.4.0/mermaid.esm.min.mjs")`.
`script-src` governs a dynamic `import()` exactly as it governs a
`<script src>`, the inline script itself was hash-allowed, and the policy
collected hosts from `<script src="https://…">` tags only — so cdnjs was
never in it, and the browser refused the import (`Failed to fetch
dynamically imported module`, the request `blocked=csp`). Measured on
2026-10-19 with a headless Chrome for Testing CDP probe (Chrome 153 for the
first four rows, 155 for the last two), counting `code.mermaid` against the
`svg`s drawn under it:

| Site | Host | `code.mermaid` | drawn `svg` | What the browser said |
|---|---|---|---|---|
| ics3u-s1-2026-27.russellgordon.ca/Concepts/Making-Decisions | Netlify | 2 | 0 | import of mermaid.esm.min.mjs `blocked=csp` |
| ics3u-s1-2026-testing.netlify.app/Style/What-This-Site-Can-Do (1.8.0 build) | Netlify | 2 | 0 | same |
| ada1o-s1-2026-testing.netlify.app/Style/What-This-Site-Can-Do (1.8.1 build) | Netlify | 4 | 0 | same |
| ada1o-s1-2026-testing.pages.dev/Style/What-This-Site-Can-Do | Cloudflare | 4 | 4 | module 200, chunks 200 (no policy) |
| ics3u-s1-2026-testing.netlify.app/Style/What-This-Site-Can-Do, before the fix | Netlify | 2 | 0 | `blocked=csp`; served policy ends with the five hashes |
| the same page, rebuilt and deployed with the fix | Netlify | 2 | 2 | module 200, every chunk 200; served policy ends `… https://cdnjs.cloudflare.com;` |

No isolation header (#583) was involved: the ICS3U page blocked whether or
not it was isolated, and cdnjs answers `Access-Control-Allow-Origin: *` with
`Cross-Origin-Resource-Policy: cross-origin`.

So the policy now allows every host a page's scripts load code FROM, not
only the hosts it links: in addition to `<script src>` hosts,
`_collect_inline_script_policy` takes the `scheme://host` of every absolute
`https://` URL that is the argument of a dynamic `import(…)` — in single or
double quotes, or in backticks with no `${` in them — and of every quoted
`https://` specifier of a STATIC module import or re-export (`import x from
"https://…"`, `import { a } from "https://…"`, the bare `import "https://…"`
and `export … from "https://…"`, the same fault class, found on review) —
found in every inline
`<script>` body of every built page AND in every `.js` / `.mjs` file under
`public/` (Quartz's `postscript.js` and `prescript.js`, and anything a
teacher put in `static/`). `import(` must not follow a letter, digit, `_`,
`$` or `.`, so a method named `import` (Quartz's search index has one) is not
read as one, and `import.meta` never matches. A same-origin import (`./x.mjs`, `/static/x.mjs`) gives no host,
since `'self'` covers it; `node:` imports in the bundled Pyodide give none
either. Mermaid's own chunks load from the same cdnjs host, so the one host
is all it needs. The hosts go into the same sorted, de-duplicated list the
`<script src>` hosts are in, so `deploy.py` and `website/netlify_deploy.py`
call it unchanged. `'unsafe-inline'` stays out and the hash approach is
untouched — the badge is still kept off.

Only module specifiers are collected. A `fetch("https://…")` is a network
request, not a script source, and `script-src` does not govern it; reading
every `https://` string in a script would widen the policy to every address
a script happens to mention.

Pinned by `ScriptsThatLoadCodeAreAllowedTheirHostsTests` in
`scripts/test_netlify_badge.py` (the exact minified Quartz loader copied
from a real built page, the same import in `postscript.js` and in a
teacher's `.mjs` in `static/`, a static import, a bare import and a
re-export; a `fetch`, same-origin imports, `import.meta`, a template with
`${…}` and a method named `import` allowing nothing) and one case
through `deploy.py`'s re-export in `scripts/test_deploy_netlify_headers.py`;
ten of them fail on the module from before #594. And by a browser:
`browser-checks/mermaid_draws.mjs` serves a built site over a local server
that sends, on every response, the exact `Content-Security-Policy` line
`write_netlify_headers_file` wrote into that site's `_headers` (read from
the file, so it tests what the deploy would send), opens a page with
diagrams, and requires every `code.mermaid` to get a drawn `svg` and no
request to be refused by the policy. `verify.sh` clones the fixture site,
runs the publish's two `_headers` writers on the clone in `deploy.py`'s
order (#583's isolation block, then this one) and checks the Printable
Fixture's diagram. On the old module it reads `0 of 2 diagrams drawn`, the
mermaid import `blocked=csp`; on the new, `2 of 2`. Since #566 the engine
is the site's own file: the check gives the browser no way to any other host,
requires the engine to have come from the site, and is never a skip.

**Quartz's page-view counter: REMOVED, not allowed (#594).** The same
probe found one more `blocked=csp` request on every Netlify page, before
and after the fix: `https://plausible.io/js/script.manual.js`, a `<script>`
that Quartz's analytics component injects from `postscript.js`
(`createElement("script")`, then `.src = "https://plausible.io/…"`), so no
`<script src>` in the HTML names it. Nobody set it up. Plantoir has no
analytics setting; this is Quartz v4.5.0's DEFAULT `analytics: { provider:
"plausible" }` in `quartz.config.ts`, which `build_site.py` edited for
locale and `baseUrl` and never touched for analytics. So every Cloudflare,
folder and Preview site has been sending each student's page view to
plausible.io for a domain nobody registered, and Netlify sites were spared
only by accident — this policy happened to block it. That is a privacy
fault, not a script source to allow, so the policy does NOT collect script
URLs written inside scripts (a first draft of #594 did, for this), and
`build_site.patch_quartz_analytics_off` sets `analytics: null` in every
build, in the section every build runs, beside the locale and `baseUrl`
edits (any other provider block a future Quartz default carries goes the
same way). Preview builds through the same `build_site.py`, so it stopped
too. `scripts/test_quartz_analytics_off.py` pins the edit (red on the old
`build_site.py`), and `verify.sh` requires that no page and no script of
the fixture site's real build names `plausible.io`. A teacher-facing
sentence about it, where one is needed, says "a page-view counter from the
site-building tool that nobody had set up" — never the product's name.

Rejected:

- **`'strict-dynamic'`.** It would trust whatever a hash-allowed script
  imports, Mermaid included, with no host list — but it makes the browser
  IGNORE `'self'` and every host in the policy, so `postscript.js`,
  `prescript.js` and every `<script src>` would then need a hash of its own,
  and hashes for EXTERNAL scripts are not honoured by every browser. Fragile
  where the current policy is not.
- **Allowing the host of every `https://` string found in a script.** It
  widens `script-src` to fetch targets, links and anything else a script
  mentions — every one of them a place code could then be loaded from.
- **Collecting `http://` imports.** A browser refuses an `http://` module
  on an `https://` page as mixed content before the policy is consulted, so
  allowing its host would change nothing a student sees.
- **Collecting `importScripts(…)` URLs.** No Plantoir worker loads
  cross-origin code, and `worker-src` falls back to `script-src`, so a
  same-origin worker and what it loads are already covered by `'self'`; a
  teacher's cross-origin worker script is not a case anybody has.
- **Not collected, known (fixes review, 2026-10-19):** a static specifier
  spelled `HTTPS://` in capitals (the dynamic-import pattern ignores case,
  the static one does not; no real site has one), and an inline
  `<script type="importmap">` that maps a bare name to a cross-origin URL
  (the same kind of fault, in a form no Plantoir page or Quartz component
  writes). Either becomes a case the day a built site carries it.
- **A fixed allow-list naming cdnjs.** It goes stale the day Quartz moves
  Mermaid (or its version path), and it misses a teacher's own import. The
  whole module exists to read what the built site really does instead.

**The trail (rule 5): no new event.** A teacher does nothing new and sees no
new words: the deploy still writes "That rule also checked the N
script(s)…", and the deploy itself is already on the trail (`task
finished`, `deploy used the saved settings`). What changed is what a
published page's browser is allowed to load, and the trail never records a
page's content. The closing comment on #594 says the same.

### Runnable code and KaTeX on each host (#455, #494, v1.8.0)

A page with runnable code (06 → I) makes its site carry Python
(`static/pyodide/`, 13.5 MB) and every site carries KaTeX's own files
(`static/katex/`, 285 KB). Three things every host must get right, or a
student is told "Python couldn't start" (the 45 s watchdog) instead of a
program running:

1. **`.wasm` as `application/wasm`.** Pyodide compiles with
   `WebAssembly.instantiateStreaming`, which refuses any other type, with no
   fallback (#455 review S1).
2. **`.mjs` and the worker as a JavaScript type.** A module worker whose
   script comes back as `application/octet-stream` fails to start.
3. **A CSP, if any, that lets WebAssembly compile**: `'unsafe-eval'` (which
   Netlify's policy above always carried, for graphs) or
   `'wasm-unsafe-eval'` (measured enough on its own in Safari, review S1). The
   worker is a same-origin FILE, so `'self'` covers it with no `worker-src`;
   a Blob worker would have been refused (no `worker-src`, so `blob:` is not
   allowed).

On Windows the same checks are `verify-deploy.ps1`'s `Check-Engine` (each
host and the preview) and `Check-EngineFolder` (a folder publish, against the
contract's hashes) since #568 — `12-windows-app.md` → "Runnable code (#455)…"
has what they measured there.

**Measured 2026-10-17** by `verify-deploy.sh` (ADA1O section 1 in
`~/Desktop/plantoir-overnight`, M4 Pro, home network) — every host passed all
three:

| Host | `.wasm` | `.mjs`, worker | CSP on the worker | KaTeX css / face |
|---|---|---|---|---|
| Plantoir's preview (Quartz serve-handler) | 200 `application/wasm` | `application/javascript` | none | 200 `text/css` / 200 |
| Netlify | 200 `application/wasm` | JavaScript | `script-src 'self' 'unsafe-eval' <hashes>` — no jsdelivr | 200 `text/css` / 200 |
| Cloudflare Pages | 200 `application/wasm` | JavaScript | none | 200 `text/css` / 200 |
| A folder publish | the pinned files byte for byte | — | — | the pinned files |

**What a student downloads on the first Run** (the six files the worker
fetches; later Runs on the page, and other pages of the visit, come from the
browser's cache): Netlify 6,114,806 bytes and Cloudflare 6,339,708 bytes
(brotli for everything but the stdlib zip, which is already compressed),
the preview 13.5 MB (it does not compress). Time to the first program's
output in Safari 26.6 on the M4 Pro: Netlify 1.51 s, Cloudflare 1.37 s; a
second Run 52 ms. A school's iPad on its Wi-Fi is Russell's smoke test.

**What a publish costs** (`verify-deploy.sh` measures each leg: `date +%s`
around the launcher, the upload counts from the logs, the bytes as the
`netstat -ibn` Obytes delta on `en0`):

| Publish | Seconds | Uploaded | Sent |
|---|---:|---|---:|
| Netlify, first with the engine | 14 | Netlify required 238 files | 9.4 MiB |
| Netlify, the next | 13 | 232 files | 9.0 MiB |
| Cloudflare, first with the engine | 14 | 265 files (10 already there) | 30.4 MiB |
| Cloudflare, the next | 9 | 232 files (43 already there) | 9.4 MiB |

Cloudflare de-duplicates per project, so its first publish shows the
engine's real cost: **+21 MiB and +5 s, once**. Netlify de-duplicates by
content across the account, and its store already held these exact files
from earlier test deploys, so its first publish here required only six
more files than the next — a NEW Netlify account would pay roughly what
Cloudflare did, once. Every publish re-uploads about 232 pages either way
(the production rebuild changes every page's HTML — the explorer's random
id — which predates this; see "Why determinism matters").

**Runnable Swift (#493)** adds `static/swift/` (the thread
`plantoir-swift-worker.js` and the shim `plantoir-wasi.mjs`, 10,925 bytes)
and one program per Swift block in `static/swift-wasm/<key>.wasm`. A module
worker and the module it imports must come back as a JavaScript type, as
for Python; the programs are compiled from their BYTES (06 → I10), so a host
that sends `.wasm` with the wrong type still runs them - the type is
reported, not required. **Measured 2026-10-17** by `verify-deploy.sh`
(the borrowed page carries one Swift block; `127 passed, 0 failed, 0
skipped`): the preview, Netlify, Cloudflare Pages and both pairings send the
thread and the shim as `application/javascript` and the page's program
(45,843 bytes) as `application/wasm`; a folder publish carries the thread
byte for byte as `support/gated/swift` holds it, and the program.

**A school's own web server** (a folder publish served by IIS, nginx,
Apache…) must map `.wasm` to `application/wasm` and `.mjs` to
`text/javascript`; older default MIME tables miss both. Without them a
student sees `couldNotLoad` after the watchdog, not a broken page. A site
OPENED AS FILES runs none of its scripts (measured, Safari and Chrome), so
runnable blocks show as plain code there.

**Nothing is third-party any more.** A site's fonts moved onto the site with
#566's second piece (05 → "A site serves its own fonts"), Mermaid and its
`preconnect` with its first (06 → C2-41), and plausible was removed from every build
by #594, above.

**The block is marked and REPLACED, never appended again (#462).** Lines
somebody else put in `_headers` are kept, and until 2026-10-08 the function
kept them by appending its own block below whatever was there — including
the block it wrote last time. A class site's `public/` is normally
regenerated, so it rarely showed there; plantoir.app's `site/` is never
cleaned and its `_headers` is untracked, so it gained one identical block per
deploy (three in the main checkout by October 2026). Harmless while every
block carried the same hashes; the first time an inline script changed, the
OLD block would still be there allowing only the old hash. When two blocks
that match a file set the same header, Netlify sends ONE value, the last
block's (measured 2026-12-28, #1230, below; until then this page said it was
not known), so an old block that ended up last would block the changed script
silently — the site's theme and navigation script, for plantoir.app. Now the block sits under the `#` marker
line shown above (a comment to Netlify), and every call takes out what it
wrote before and writes it again. Blocks from before the marker are
recognised by their exact shape — a `/*` line whose ONLY header is
`Content-Security-Policy: script-src 'self' 'unsafe-eval'…` — so the next
deploy cleans an old file by itself and nobody has to delete it by hand. A
header somebody else put under a `/*` always keeps its `/*`: an UNMARKED
`/*` block with any other header in it is somebody's own and is kept whole,
and a MARKED block with a header added under it — above our policy line or
below it — loses only the marker and our policy line, so the added header
stays site-wide instead of falling under whatever path came before it
(Netlify reads an indented line as belonging to the last path above it), and
the old policy never survives beside the new one. A marker no longer
followed by `/*` loses only the marker line. Not handled, because it is contrived: an old unmarked
block followed by a blank or `#` line and then an indented header — the
check looks one line ahead. The file is
written with LF on every machine: `Path.write_text` wrote CR LF on Windows,
so the same site deployed from the PC and from a Mac gave different bytes.
Rejected: deleting `_headers` before every write (throws away a person's own
lines, and on a class site the build, not this function, decides what
`public/` holds), and rewriting the whole file from scratch (the same loss).
`TheBlockIsReplacedNotAppendedTests` in the same test file pins it; both
apps inherit it, since this is shared Python and the mac deploys
plantoir.app through it too.

**Cloudflare Pages and `local_folder` pay nothing for this.** It is a
problem Netlify created, so only a Netlify deploy should carry the cost —
Cloudflare's `publish_to_cloudflare()` returns from `main()` before this
code is even reachable, and `local_folder` never invokes `deploy.py` at
all. No extra file, no extra console line, no extra time on either path.
This also keeps them a clean control group: deploying identical content to
both Netlify and Cloudflare is a direct way to check whether a suspected
breakage on a site is caused by this feature specifically, rather than by
the build itself. Pinned structurally in
`CloudflareIsNeverTouchedTests` in `scripts/test_deploy_netlify_headers.py`,
so a future refactor that moves the badge-suppression call earlier fails
that test rather than shipping a silent regression.

### Live input: the headers that isolate a runner page (#583, v1.8.1)

A page whose runnable code can ask for input, and that shows nothing from
another website the headers would break, is sent
`Cross-Origin-Opener-Policy: same-origin` and
`Cross-Origin-Embedder-Policy: require-corp`; `static/pyodide/*`,
`static/swift/*` and, since #674, `static/phet/*` (a PhET simulation's own
file, which a frame on an isolated page opens only when it carries COEP
too) get COEP (06 → I11 and S say why each, and what was measured).
`deploy.py` writes them as ONE marked block in `public/_headers`
(`isolation_headers.publish_headers`), replaced on every publish:

- **Netlify** - before the badge rule's block, which keeps lines it did not
  write; Netlify applies every matching rule that sets a different header (of
  two that set the same one it sends the last, #1230), so a page gets the
  `/*` policy and its own headers. Paths as a browser asks, lower-cased (Netlify 301s a PAGE
  asked for with capitals to its lower case; every other file it serves in
  any case with a 200, measured 2026-10-23 - see "Page addresses on
  Netlify" below); no rule cap.
- **Cloudflare Pages** - before wrangler uploads. Paths fully
  percent-encoded, case-sensitive. **At most 100 rules** per `_headers`:
  input pages first; the rest keep the box, and the publish prints one
  `plantoir: note:` line with the count. Rules already in the file (a
  teacher's own `_headers` from the course root, or the badge block left by
  a Netlify publish) count toward it.
- **Folder** - nothing written; a stale `_headers` in `public/` rides along
  in the copy as in 1.8.0, and a school server ignores it.
- **Preview** - the patched Quartz server sends the same headers by the same
  rule (`quartz/cli/plantoirIsolation.mjs`).

A page that keeps the box although its code reads input is named by the
publish (and the preview) on a `plantoir: note:` line with why
(`words.notLiveBecause`). `verify-deploy.sh`'s `check_engine` reads the
headers back on the preview and both hosts. Windows publishes through the
same `deploy.py`, so it writes the same block.

### Page addresses on Netlify: lower case at upload (#628, v1.9.0)

**The problem.** Netlify answers a page asked for with any capital letter
with a 301 to the same path in lower case, and Quartz writes every page link
with the page's own capitals (`./All-Classes/Thread-1,-Day-6/../../Concepts/
Functions`), so every click on a Netlify site paid one redirect before the
page came back. Measured 2026-10-23 from this Mac
against `ics3u-s2-2026-27.russellgordon.ca`, built by 1.8.5, HEAD and GET
only:

| Asked for | Netlify answers |
|---|---|
| `/Concepts/Functions`, `/concepts/Functions`, `/CONCEPTS/FUNCTIONS`, `/Concepts/Functions.html` | **301** to `/concepts/functions` |
| `/concepts/functions`, `/concepts/functions.html` | 200 |
| `/All-Classes/Thread-1,-Day-6`, `/Key-Links` | 301 to the lower-case path, commas unchanged |
| `/Media/Functions---Scope-Highlight.png`, `/MEDIA/...`, `/media/...` | **200 in every case** |
| `/Index.css`, `/index.CSS`, `/static/contentindex.json` | **200 in every case** |
| `/concepts` (folder, no slash) / `/key-links/` (file, slash) | 301 to `/concepts/` / 301 to `/key-links` |
| a query string | survives the 301 |
| timing, five cache-busted pairs | the 301 hop 0.12-0.17 s; the lower-case 200 0.19-0.30 s |

So only links that lead to a PAGE pay, and every one of the home page's 17
same-site links, lower-cased, answered 200 (17/17). Netlify does not let a
site opt out of the redirect for static files. Cloudflare Pages is
case-sensitive (06 → I11: a lower-case request is a 404), so nothing there
may change; nor in a folder publish (its links are written for a plain web
host, #849) or the preview, which serves the files as named.

**What happens, in two halves** (`contracts/shared-rules.json` →
`netlifyPageAddresses`, run by `scripts/test_netlify_paths.py`):

1. **At upload, in memory, Netlify only.** `deploy.py`'s
   `_build_files_manifest` passes each `.html` file, the root `sitemap.xml`
   and the root `index.xml` (RSS) through `netlify_paths.served_file` before
   the SHA-1 is taken; `_upload_required_files` (signature unchanged) sends
   the bytes that digest names, kept by digest in
   `_SERVED_BYTES_BY_DIGEST`. `public/` is NEVER written, so a Cloudflare
   destination in the same publish, the folder's form (#849) and the preview get the
   build's bytes. What moves: the path of `href` on `<a>` and `<area>`, of
   `<link rel=canonical>` and `<meta http-equiv=refresh>` (Quartz's alias
   pages), of every sitemap `<loc>` and every feed `<link>` - ASCII A-Z to
   a-z, in the RAW attribute text, in place. Never a character reference
   (`&Eacute;` lower-cased would be `&eacute;`, a different letter), never
   a %-escape's hex digits, never the query or the fragment (heading ids are
   case-sensitive), never `data-slug` (eight on a typical page; Quartz's
   explorer and graph key on it), never the feed's `<guid>` or
   `<description>`, never a script, a style, `src` or another host. Because
   only letters change and only inside link values, every inline script and
   so the CSP's hash list is byte-identical (pinned), and the alias page's
   `<link rel="canonical" href="...">` is still found by Quartz's
   `fetchCanonical` regex (pinned). Each page's `<html>` tag gains
   `data-plantoir-paths="lowercase"`; a file with no `<html>` tag (a
   teacher's own HTML under `Media/`) has its links rewritten and no marker,
   and a page with a `<base>` keeps its links.
2. **At build, every build, idempotent** (`build_site._wire_served_case`,
   marker `PLANTOIR-SERVED-CASE`, in `wire_quartz_additions` beside the
   isolation edits): the router (`spa.inline.ts`, in `getOpts` so
   `isSamePage` compares like with like, and at the top of `navigate`, which
   the graph and search reach through `spaNavigate`), the link previews
   (`popover.inline.ts`) and search's result previews (`search.inline.ts`,
   whose `fetchContent` fetches the page itself) lower-case a same-origin URL's pathname, keeping its
   query, fragment and %-escapes, ONLY when the page carries the marker. No
   marker - the preview, a folder, Cloudflare - and nothing changes. The
   script lands in `postscript.js`, a file, so the CSP does not move. An
   anchor that moved warns and leaves the file as Quartz wrote it.

**Failure direction: today's behaviour, never a broken link.** Netlify
answers a page in any case (a 301 at worst) and every other file in any case
(a 200), so a link this misses, or lower-cases needlessly (a picture, a
PDF), costs at most the hop that exists now. ASCII only for the same reason:
a fold Netlify does not make (Python's `'İ'.lower()` is two characters) can
never be produced; what Netlify does with a non-ASCII capital it does today.

**One-time cost.** Deterministic and idempotent, so "Why determinism
matters" above still holds: the first Netlify publish after updating
re-uploads every page once (about 206 HTML files on the ICS3U section
above), and every later delta deploy is as small as before.

**Rejected.**

- *Lower-case the slugs at build* (patch Quartz's slugify): changes every
  address on every host. Cloudflare is case-sensitive, so every bookmark and
  pasted link to a Cloudflare section would 404, and the content index,
  aliases, tags, the explorer's saved folders, the preview, the folder
  publish and every page address Plantoir derives (isolation rules, today's
  class for the front page #397, the published-pages record #379) would move
  with it - for a Netlify-only latency.
- *Netlify configuration so mixed case serves 200*: Netlify offers no
  opt-out for static files (its staff on answers.netlify.com: "an intended
  feature of our platform from which you cannot opt out"); a `_redirects`
  `200` rule per page is unmeasured, needs hundreds of rules and leaves the
  address bar mixed case; an Edge Function per request costs more than the
  hop.
- *Writing the lower-cased links into `public/`*: a Netlify + Cloudflare
  pairing uploads the same `public/` to a case-sensitive host.
- *Rebuilding each value from the parser's decoded attribute*: moves bytes
  outside the path and turns `&Eacute;` into another letter (plan review).

**Checked live** by `verify-deploy.sh` → `check_page_links` (below). Not
run at the time of writing: it needs the Netlify and Cloudflare credentials,
so the live proof is owed before the merge. Run against today's site
(before the change) it fails as it should: 14 of 15 same-site links on the
front page answer a case 301.

On Windows, `verify-deploy.ps1` → `Check-PageLinks` runs the same program
(#657). It reads it out of verify-deploy.sh at run time and runs it on the
same six legs. Measured on a Windows-published ICS3U section, 2026-10-23:
23 of 23 links answered 200 on every Netlify leg, and the built
`postscript.js` named `plantoirPaths` 3 times
(`documentation/12-windows-app.md` → "verify-deploy.ps1").

### Rate limiting

Netlify's API rate-limits aggressively enough that a class-worth of teachers
deploying at a workshop can hit HTTP 429. API errors are enriched with a
friendly explanation derived from the `X-RateLimit-Reset` header: the current
local time and when the window resets (converted to the teacher's timezone
via `HOST_TZ_OFFSET`). Vendor-specific values like `Retry-After` counts are
deliberately omitted to avoid confusion.

Both apps turn that into one sentence for the teacher ("Netlify is limiting how
often websites can be deployed right now…") only when the output carries
deploy.py's own phrase, `Netlify API error 429`, or the words `rate limit` —
never a bare `429` (#482, mac commit 057775edb, Windows 2026-10-15). The bare
match fired on the eight-digit image tag every build prints (about one tag in
seven hundred carries the digits), on a "Built in 429ms" timing, and on a
Cloudflare 429, each time telling the teacher Netlify was limiting deploys. A
Cloudflare 429 is deliberately NOT explained yet — the sentence names Netlify —
so it falls back to the raw output until Cloudflare has a sentence of its own;
matching the nameless `API error 429` was rejected for exactly that case.
`app-rules.json` → `failureExplanations.cases` pins all three.

## Choosing a destination (#668)

**Every NEW course deploys to Cloudflare Pages, made in the app or at the
command line** (Russell, 2026-11-01: "Cloudflare everywhere"), unless the
teacher picks something else. Either app's new-course window writes
`cloudflare_pages` and lists it first; `setup_course.py` writes it for a
course it makes with no saved file (`NEW_COURSE_DEPLOY_TARGET`). A course
whose file has NO `deploy_target` — every course made before the other
destinations existed — still deploys to Netlify, and nothing about that
changed: a re-run of setup over such a file writes none.

**A deploy typed at the command line goes where the course's settings
say** (Russell, 2026-11-01). Until then the launchers read no key, so
`./deploy.sh ICS3U 1` deployed a course written for Cloudflare to Netlify.
Now `deploy.sh`, given neither `--target` nor `--to-folder`, reads
`deploy_target` (absent or `netlify` → Netlify, `cloudflare_pages` →
Cloudflare, `github_pages` → GitHub Pages (#669), `local_folder` → its `deploy_folder_path`) and says so ("Deploying
to Cloudflare Pages, as ICS3U's settings say."); a course with
`additional_deploy_targets` is deployed one leg per destination, by running
the launcher again with that leg's flag — the app's own shape, so every leg
meets every check, and a leg that fails does not stop the others. Settings
that cannot be read REFUSE rather than fall back to Netlify, which is the
silent wrong-host deploy this exists to stop. A typed `--target` still wins.
Two things found by review and fixed the same day: the settings are read
with **`plutil`** on a Mac — on every Mac, Command Line Tools or not —
because this launcher keeps the rule that it needs no host `python3` (the
reference-course check's comment; a Python reads them only where there is no
`plutil`); and the list of legs is read on **descriptor 3**, never stdin,
because every leg inherits stdin and READS it (`docker exec -i` forwards it,
a token prompt waits on it), so a list on stdin was eaten by the first leg
and the others never ran, the run ending at that leg's exit code.
`scripts/test_deploy_sh_destination.py` pins all of it (eight cases, listed in
`verify.sh`; two of them plant a stdin-reading line in every leg and hide
every Python from PATH). **The app names every leg now** (`DeployCommand.arguments`,
`--target netlify` included; `deployArguments` cases moved), because the
Netlify leg of a course with a second destination, passed no flag, would
otherwise have run both legs again; `verify-deploy.sh` names its Netlify
legs for the same reason. **`deploy.ps1` closed the same gap in 1.9.3**
(#739 items 7 and 8): `Get-SavedDestinations` reads the file with
`ConvertFrom-Json` (no extra interpreter, the counterpart of `plutil`), the
legs are a variable rather than a stream (so the mac's descriptor-3 trap
cannot arise), each leg is `powershell.exe -File deploy.ps1 <course>
<section> <every flag as typed> <the leg's flag>`, and the app's
`DeployCommand.Arguments` names `--target netlify` too; `verify-deploy.ps1`
names its Netlify calls and runs a no-flag deploy over two saved folders
(both written; then a first leg that fails, and the run still writes the
second and ends with exit 1). The rules, sentences and eighteen cases were
proposed from Windows (four more were added from the mac by #771) as `contracts/app-rules.json` → `savedDestinations`,
run against `deploy.ps1` by `windows-app/test_launcher_rules.ps1`. Since
v2.0.0 (#788) `deploy.ps1` turns a tab, a carriage return or a line break in
a KIND into a space as it already did in a path, so both launchers refuse an
unknown kind on one line; no deploy goes anywhere new. `deploy.py`
is unchanged (it does one destination per call). The new-course default, its
sentences and every case are `contracts/app-rules.json` →
`publishingDestinations`; the Swift is `PublishingDestinations`.

**The mac runs every case too, since #771.** `deploy.sh` carries
`the_saved_destinations` (with its `the_saved_setting`), `destination_words`,
`flags_for_the_saved_destination` and `the_one_saved_destination` between `# BEGIN saved_destinations` and
`# END saved_destinations`, and `test_deploy_sh_destination.py`'s
`TheSavedDestinationsAreTheContracts` cuts them out and runs every case
through the launcher's own reading loop twice on a Mac: once with `plutil`
on PATH, and once with a PATH holding only a `python3` and `tr`, so the
Python reader is the one used. On any other bash (Windows' Git Bash, under
`PythonToolchainTests`) it runs the Python reader only. That reader tries
`python3`, then `python`, and since #1034 passes over a name that is found
but cannot run: in both Windows VMs Git Bash found `python3` as the
Microsoft Store's stand-in (`WindowsApps\python3`, "Python was not found",
exit 49), every case read as unreadable, and the file failed there (22
failures) while it passed on the PC. A third Mac run puts such a stand-in
first as `python3`. The same class pins
every `sentences` template to a printed line of the #668 block (the
placeholders written as the launcher writes them, and the cross or target
taken off the front), checks the block prints no other sentence, and pins
`sentences.where` to `destination_words`, including Netlify's word for a
kind it does not list. A run with ONE saved destination does not run a leg
with the flags; it sets `TARGET` or `TO_FOLDER` through
`the_one_saved_destination`. The review of #771 found that path untested (a
copy whose Cloudflare line set Netlify passed every test while saying
"Cloudflare Pages"), so every leg the contract accepts is also put through
that function and must come out as its flags say. Function-level rather than
one launcher run per case: the eight whole-launcher tests above already cover
the loop that runs the legs, and a launcher run per case would cost minutes.

**The contract found a mac fault, and #771 fixed it.** Measured on macOS
26.6 with the functions cut from `deploy.sh`: the Python reader passed 18 of
18 cases and the `plutil` reader 17 of 18. Settings of `["netlify"]` are a
JSON array, which `plutil -convert json` converts with exit 0; every
`-extract` on it then fails, which reads as a course naming no destination,
so the course DEPLOYED TO NETLIFY. That is the silent wrong-host deploy the
block exists to stop, and the Python reader and `deploy.ps1` already refused
it. The `plutil` reader now converts the file to JSON on stdout and requires
its first character to be `{`, since `plutil` writes the converted JSON with
no leading space (measured: leading whitespace in the file is dropped). It
gave 18 of 18. The other shapes `plutil` was measured on refused already: a
top-level string, number or `null` and an empty file fail to convert, and a
`deploy_target` of `null` converts but its `-extract` fails, which reads as
Netlify, as the contract says.

**The review of #771 found three more, and they are fixed with a contract
case each.** Measured with `plutil -convert json -o -` on macOS 26.6: a file
of one line break, of only white space, or of only a comment converts to `{}`
with exit 0, so it passed the check above and deployed to Netlify, which the
Python reader and `deploy.ps1` refuse. An editor that saves an emptied file
usually adds a final line break, so this is no rarer than `["netlify"]`. The
reader now first checks the FILE's own first character other than white
space (`tr -d` then `head -c 1`) and refuses unless it is `{`. Measured on
the fixed functions: white space, a tab, a comment, a comment before an
object, and a UTF-8 byte-order mark all refuse, and an object after blank
lines still reads. The same check refuses an XML or binary property list,
which the Python reader refused already. Second, a kind holding a tab or a
line break became two legs, and the second could deploy
(`"cloudflare_pages\nnetlify"` refused one leg and deployed to Netlify on
the next); a kind's tabs, carriage returns and line breaks now become
spaces, as a path's do, in both readers, so it is one kind Plantoir does not
know. A line break at the END of a value needed more: a command substitution
drops every trailing line break, the value's own included, so under `plutil`
a kind of only `"\n"` read as empty and deployed to Netlify. The reader
(`the_saved_setting`) writes an `x` after `plutil`'s output and takes it off
again, so the value's own line break survives to become a space. A carriage
return is now a space in both readers too, as `deploy.ps1` has always made
it in a path; before, deploy.sh kept it, so the two launchers would have
refused a kind of `"netlify\r"` in different words. Third, an additional entry whose `type` is a number
or `true` was a refused leg under `plutil` and passed over by the Python
reader and `deploy.ps1`; the `plutil` reader now asks `plutil -type` and
reads only a `string` (`-type` is in macOS 12 and later, and Plantoir needs
15).

**Where the readers still differ, accepted.** Measured on the fixed
functions. `plutil` reads, and the Python reader and `deploy.ps1` refuse, a
file that starts with `{` but is not strict JSON: an old-style property list
(`{ deploy_target = cloudflare_pages; }`), a comment inside the object, and a
trailing comma. Each deploys where the file says, so none is a wrong-host
deploy, and Plantoir writes none of them. The other way round, `deploy.ps1`
reads a file with a UTF-8 byte-order mark (`ReadAllText` strips it) and a
UTF-16 file, and both mac readers refuse them (the Python reader's
`json.load` under `utf-8` always did, and `build_site.py`'s preflight
decodes strictly too). Every Plantoir writer writes UTF-8 without a mark, so
that difference is in the safe direction. Neither is given a second check.

**Why.** Netlify moved new accounts to a credit-based plan, and the free one
is a hard cap. Read on 2026-11-01 from Netlify's "How credits work" page
(the issue's own table, read 2026-10-23, agrees):

| What | Credits |
|---|---|
| Free plan allowance | 300 a month, a hard limit (no way to buy more on Free) |
| A production deploy | 15 each (deploy previews are free) |
| Bandwidth | 20 per GB |
| Web requests | 2 per 10,000 |

"Starting on September 4, 2025, all new Netlify accounts will use the new
credit-based pricing plans"; an account made before then is on a Legacy plan
and is unaffected unless it switches. When the balance is used up, "all of
your web projects (sites/apps) are paused", each showing "Site not available"
until the next cycle. **Each section is its own site, so one deploy of a
three-section course is three production deploys, 45 credits** — twenty
production deploys, fewer than seven deploys of that course, is the whole
allowance before a single student has loaded a page. Traffic is a small part of it: about 90 students reading a few pages a
day is roughly 1.6 GB, some 32 credits plus ~15 for requests.

Cloudflare Pages, read the same day: static asset requests are "free and
unlimited" on every plan; 20,000 files a site, 25 MiB a file (already said in
the app, `cloudflareSizeNote`), and **100 projects an account**, "not
routinely increased". The limits page also lists "500 builds per month" on
Free, but describes builds only as pushes to a Git repository; neither it nor
the Direct Upload page says whether an upload with `wrangler pages deploy`
counts. **So the app makes no claim about Cloudflare's limits on deploys** —
only that its free plan has no limit on visitors, which its pricing page says
in so many words. The 100-project cap, which a teacher who rolls over many
sections a year could reach in about seven years, is #723: some accounts seem
to be held to fewer, so the message names no number (ruling 142).
`cloudflare_api` raises `CloudflareAccountFull` on Cloudflare's code 8000027,
never on its words, and the deploy prints the ruled lines, which
`FailureExplainer` lifts in both apps, one paragraph a line. **Unproven:** the code comes from the titles of
Cloudflare's community forum; no refusal has been seen, and none is to be made
by filling a real account. If the code is another, the teacher sees Cloudflare's
own words, as before.

**Deleting old projects, and why Plantoir does not offer to (#723).** Only the
teacher makes room, at Cloudflare: in the dashboard, **Workers & Pages**, the
project, then **Settings** ▸ **General** ▸ **Delete project** (Cloudflare's own
steps, <https://developers.cloudflare.com/pages/get-started/git-integration/>,
read 2026-12-25, not followed on a real account). A project with a custom
domain has that domain's CNAME record deleted first, or the domain goes on
pointing at nothing. Plantoir names a project for its course, section and year
(`suggest_pages_name`). The year is that of its first deploy, so an earlier year
does not mean that it is no longer used: a class that runs past December, and a
section rolled over onto the same address, keep the name. Plantoir
does not offer to delete one. A deleted website's address stops working for every
student who saved it, and Undo cannot bring it back; and Plantoir cannot tell a
website nobody needs from one last year's students still read. The only projects
it deletes are its own to take back: a new website, when the teacher undoes the
Roll Over that led to it and chooses to delete it, and a unit plan's share. The
start of the year was looked at too: neither Get Ready for the Start of the Year
nor Roll Over says anything of the cap. Neither makes a project (a new address is
made at the next deploy), and since accounts differ Plantoir could not say how much
room is left. The refusal at that deploy says what to do, and the section can
be deployed again once there is room.

**What the teacher is told.** No figures in the app — the hosts change them;
the dated figures are here and on plantoir.app's deploying page. The one
figure kept is Cloudflare's 25 MB per file, in `cloudflareSizeNote`, because
that limit is the fact the sentence exists to state. Every
sentence says DEPLOY for what spends the allowance, because in Plantoir
publishing marks a page and costs nothing. `netlifyNote` sits under Netlify
wherever it is configured (primary or additional, the new-course window and
Course Settings, and an absent key counts as Netlify); `cloudflareCaption`
sits wherever Cloudflare is, and `cloudflareSizeNote` under it in the
Cloudflare fields; `netlifyScheduleNote` is in Schedule a deploy
when the SAVED settings deploy to Netlify; the window's section caption is
`wizardCaption`.

**The account and the tokens (#1129, Russell, 2026-12-23).** An Account ID
and a token are typed in Plantoir ▸ Settings ▸ Deploying and nowhere else in
the app. The new-course window says nothing about them and refuses nothing
over them; Course Settings has one quiet **Account** row under each web
service the course uses, Netlify as well as Cloudflare Pages (an i in a
circle, "Cloudflare, connected" or "Not set up", Open Settings…; ruling 154),
and Save is never held back by it.

*A custom domain that cannot be one* never stops a deploy. Once the section
has been deployed, a banner says the custom domain isn't valid, until it is
corrected or removed. It is worked out from the saved domain and the section's
deploy record, not remembered from a run, so a quit does not lose it.

*One rule greys Deploy*, `DeployAccountNeed.first`
(`contracts/shared-rules.json` → `deployTokens.deployGreyed`): the Deploy
button and Section ▸ Deploy…, Undo's offer to deploy, Schedule Deploy…, the
assistant's deploy in a window and an outside assistant's deploy without one.
The section shows a banner with the reason and Open Settings…; the sheet and
an assistant say the same words as one text. Nothing is an alert. "Cannot
Deploy Yet" stays for what is not an account: a deploy folder that cannot be
used, settings that cannot be read, a course busy elsewhere or being copied.

*What is known of a token* is kept in `DeployTokenStates`: `deploy.sh --token
saved` asks the store alone (`security find-generic-password` without `-w`:
no request, the secret is never read, and only status 44 means "not there").
It is read when a working folder opens and before and after each deploy, and
every answer the Settings pane gets is taken too. Unknown never greys Deploy.

*A token known not to work is remembered across a quit* (ruling 209): refused,
or good but not able to use the account (`cannotUseAccount`, a banner of its
own). One word for each service, Netlify as well as Cloudflare, is kept in the
app's own preferences beside the token's end date
(`cloudflareTokenNotWorking`, `netlifyTokenNotWorking`;
`deployGreyed.remembered`), never the token and never in a file of its own. So
Deploy is grey and the Account row says "Not set up" as soon as Plantoir
opens. It goes when the service accepts the token, or the token is changed or
removed; the second goes too when the stored Account ID changes, by typing or
by an Undo. The token store saying "there is one" takes neither back. "Saved"
and "not saved" are not remembered: the store is asked again at each opening,
and a token removed outside Plantoir would otherwise still read as saved. An
assistant's own process reads the same words before each deploy.

*A deploy never stops part-way to ask.* One the app starts for the teacher to
watch passes `--accounts-from-settings`: where the launcher would ask for a
token or the Account ID it prints "Plantoir needs your Netlify token to
deploy." / "Add it in Settings." and exits 1 (`deployTokens.partWay`,
`FailureExplainer`). An unattended deploy passes `--non-interactive` as
before, and a deploy typed in a terminal still asks. **Sharing unit plans is
not given the flag yet.**

A refusal for the Account ID an assistant meets is still on the trail by kind
(event `deploy refused for the Cloudflare Account ID`), never the ID.

**The 25 MB note** is `publishingDestinations.sentences.cloudflareSizeNote`
since #775: until then each app typed its own copy, which no test compared.

**What was rejected, and why.**
- *Letting the launcher ask for the ID at the first deploy.* The plan's first
  idea. It cannot work: the app refuses before `deploy.sh` runs, and the
  launcher keeps an answer in the Keychain
  (`containerized-quartz-cloudflare-account`), not in the app's settings, so
  every app-side check would go on failing after it.
- *Defaulting to Cloudflare only when Settings already has an ID.* A
  first-time teacher has none, so this gives Netlify to exactly the teachers
  the change is for — and it makes the default depend on the machine the
  tests run on (the suite's settings folder is empty).
- *Changing the absent-key fallback.* It moves a working class site to a
  host the teacher has no account with, at its next deploy, with nothing to
  say so. `setup_course.py` therefore writes the new-course default only
  where there is no saved file, keeps a saved `deploy_target`, and writes
  none over a saved file that names none
  (`scripts/test_setup_course_deploy_target.py`, four cases).
- *A command-line course on Netlify.* What the first version of this piece
  did, by leaving `setup_course.py` alone; Russell ruled it out on
  2026-11-01 ("Cloudflare everywhere").
- *Figures in the app's sentences.* The hosts change them, and a sentence
  in the app cannot carry a date the way this page does.
- *Recording the destination on the "course created" trail line.* That line's
  `carries` says, deliberately, "not where it publishes", and
  `course_config.json` already answers the question.

**Windows matched it in 1.9.3** (#739 items 1 to 6): the same default, order,
sentences, the warning in place of the refusal, Open Settings… on the
refusal, and the trail event. Its rules are `PublishingDestinations` in
`Plantoir.Core` (the Swift's twin), run by
`PublishingDestinationsContractTests`, and since #1129 the account's half is
`DeployAccountNeed`, as on the mac; that the new-course dialog WRITES
`newCourseDefault` is proven through the real window
(`NewCourseWizardUiTests.TheCreateButtonReallyMakesACourse` reads the written
file), since its goldens hold the setup answers rather than the file. Where
Windows differs, and why, is in
[12](12-windows-app.md) → "A new course starts on Cloudflare Pages (#739)".
The command-line half is shared Python and reaches it free, and the launcher
half (items 7 and 8) landed in 1.9.3, above.

## Cloudflare Pages (`--target cloudflare`)

Chosen with `deploy_target: "cloudflare_pages"`. Each section becomes its
own Pages **project**, served at `<project>.pages.dev` — a root address per
section, the same shape as a Netlify site, so nothing in the build has to
carry a URL sub-path.

Unlike the Netlify path, this one does **not** speak the vendor's REST API
for the upload. Cloudflare's direct-upload protocol is multi-stage and
undocumented — BLAKE3 hashes computed over base64-of-contents plus the file
extension, a short-lived upload JWT that can expire mid-upload on a large
site, batched asset uploads — so publishing hands the built folder to
**wrangler**, Cloudflare's own CLI, which lives in the image (see
[the image](02-docker-image.md)) and is pinned. Reimplementing that protocol
from community write-ups would break teachers' publishing silently whenever
Cloudflare changed it.

Two things are needed, and only one comes from the teacher directly:

- **An API token** with the single permission *Account → Cloudflare Pages →
  Edit*. The launcher owns it exactly as it owns the Netlify token (Keychain
  / Credential Manager), under its own entry so a teacher publishing some
  courses to each keeps both.
- **An account ID.** A token scoped to Pages **cannot list its own account**
  — verified against a real token, where `/user/tokens/verify` reports
  `active` while `/accounts` returns success with an empty list. So token
  validity and account discovery are separate questions: validity is checked
  against `/user/tokens/verify`, and the account is resolved by trying
  discovery, then a remembered value, then asking once. The GUI collects it
  up front, because an app publishing in the background has nothing attached
  that could answer a console prompt — and under `--non-interactive` that
  last "asking once" is a refusal instead, naming the Account ID and pointing
  at Plantoir ▸ Settings ▸ Deploying (#490). Both launchers say the same
  sentence — "Add your Cloudflare Account ID in Plantoir ▸ Settings ▸
  Deploying, then deploy again." — because the ID is the teacher's, not a
  course's: it moved to the app's Settings on the mac in #457 and on Windows
  in #491, and a refusal pointing at a course's settings sent the teacher to a
  read-only display. `deploy.ps1` spells the ▸ as `[char]0x25B8`: it has no
  byte-order mark and Windows PowerShell 5.1 would read a literal one
  garbled. (On Windows the app's own sentences say File ▸ Settings ▸
  Deploying, where the item is there; the launchers keep one sentence for
  both platforms, Russell's ruling on #490.)

### A token Cloudflare refuses (#695), and a saved one is cleared only on a refusal (#716)

**What a teacher saw.** Russell, 2026-10-27, deploying ICS3U-S1 to Netlify +
Cloudflare Pages: Netlify deployed, the saved Cloudflare token was refused and
cleared, the "Connect to Cloudflare" steps were shown, the token he pasted was
refused too — and the window said only "Something went wrong". The reason was
two lines at the bottom of the console, behind "Show details":
`validate_cf_token` failed, `deploy.sh` printed "Cloudflare did not accept
that token." and the permission hint, and exited 1. `failureExplanations` had
no case for it, so `FailureExplainer` fell through to the generic failure.

**The fix is a LIFT, not a new sentence.** Four cases in
`contracts/app-rules.json` → `failureExplanations.cases` (23 → 27), and
`FailureExplainer.tokenRefusedExplanation` / `savedTokenUnheardExplanation`
through one `liftedAndJoinedSentence`: find the line carrying the launcher's
words, take everything before its first letter off (the ❌, mojibake or a `?`,
as `liftedSentence` does for #471), and join the next line that has words on
it. The launchers' two lines already are the sentence a teacher acts on, and a
second wording of one refusal is how a rule comes to be said two ways — the
same reasoning as the "cannot tell" refusal in "A course kept for reference".
`scripts/test_deploy_token_refusal.py` pins both launchers' printed lines to
the contract's `expect`, so changing the words in a launcher fails until the
contract moves with them. It is in verify.sh's step 0 and in Windows'
`PythonToolchainTests` by discovery.

The bash case is **the whole transcript**, re-captured 2026-11-01 by driving
the real `deploy.sh` through a terminal in a scratch folder (USER set to an
account with no Keychain entries; one stub entry made for the run and removed
by the launcher's own refusal) — the "saved token no longer works" line, the
full heredoc, the prompt and the refusal — with the Netlify leg's success
lines in front, written from `deploy.py`'s own `print`s since that leg needs a
real site.
That pins that nothing earlier in the transcript answers first, on BOTH
platforms, without writing an order of checks into the contract — the two
apps' explainer chains are hand-ordered and not in the same order. The second
case is `deploy.ps1`'s shape: no cross, no indent, same words.

**An offline Mac is told apart at the paste check since #923.**
`validate_cf_token` and `validate_token` read the one classifier, so a paste
nobody answered about is not saved and says so (`tokenNotChecked`). A paste
Cloudflare accepts but calls expired or disabled is refused, as Settings
refuses it, and `deploy.ps1`'s twins answer the same (3d-4, 3d-5).
Since #696 the paste is tidied first and, for a section that has
deployed before, tried against that section's own website before it is saved,
and Settings ▸ Deploying checks a token more strictly (below, "Deploy tokens
in Settings").

**The hint itself may be the wrong hint, and is shipped anyway.**
`/user/tokens/verify` does not check permissions — it answers `active` for a
Pages-only token (above) — so a refusal more likely means a partial paste, a
revoked or expired token, or (unmeasured) a token made under the account's API
Tokens page rather than My Profile. Measured 2026-11-01 against the live
endpoint with made-up tokens: three characters → **HTTP 400**, code 6003
"Invalid format for Authorization header"; forty characters of nonsense →
**HTTP 401**, code 1000 "Invalid API Token"; no header → 400, code 1001.
Russell's ruling: ship the lift, since it is what the launchers already say.
#696 did not measure real tokens: it added the check that answers the
permission question directly, in Settings, where a Cloudflare token is also
asked for the Account ID's Pages projects (`tokenCannotUseAccount`).
Measuring real tokens of each kind is still owed, by the director with a test
token, and if the deploy-time hint proves wrong both launchers are reworded
then.

**A SAVED token is cleared only when the service says no (#716).** The
saved-token checks used the same yes/no probe, so a Mac on a captive portal,
on school Wi-Fi that dropped for a moment, or running a deploy set for half
six before the laptop had joined the network, heard "no" — and `deploy.sh`
deleted a good token and, for Cloudflare, its account, and asked for another.
Measured on the old launcher with its connection sent to a closed port
(`https_proxy=http://127.0.0.1:9`) and `--non-interactive`: "The saved
Cloudflare token no longer works, so it has been cleared.", the Keychain entry
gone, then the token question refused with exit 3 — a scheduled deploy that
destroys the credential it needed and then says nobody was there to give a new
one. `token_check_answer` now reads the HTTP status (`curl -w '%{http_code}'`,
no `-f`, curl's errors still discarded) and says one of three words:

| Heard | Means | Saved token |
|---|---|---|
| `accepted` | 2xx whose body says yes: Cloudflare's `"success":true`, Netlify's account (`"id":`) | used |
| `refused` | **400, 401 or 403** whose body is the service's own refusal: Cloudflare's `"success":false`, Netlify's `"code":4xx` | cleared (and the Cloudflare account), as before; the question is asked |
| `unheard` | 000 (no answer, a timeout, a name that did not resolve), a redirect, a captive portal's page, 429, any 5xx, a 2xx that does not say yes, a 400/401/403 that is not the service's (a school web filter's block page, a firewall's challenge in front of the API) | **kept**; the deploy stops, exit 1 |

400 is a refusal because Cloudflare answers a malformed token with it, and a
saved token that can never be accepted must not be kept for ever behind a
sentence about the connection. The BODY is read as well as the status
(review of #716): a filter that inspects a school's traffic, or a firewall
challenging a VPN, answers 403 with a page of its own, and a token must not be
cleared on the word of something that never asked the service — the same
reason a 200 portal page is not a yes, which until that review held for
Cloudflare only. Measured 2026-11-01 with made-up tokens: Cloudflare's
refusals carry `"success":false` (400 code 6003, 401 code 1000), Netlify's
`{"code":401,"message":"Access Denied"}`. The cost is the other direction: if
either service ever refused without its JSON, a dead saved token would be
kept behind the could-not-reach sentence until the teacher replaced it, which
is the lesser fault — that sentence does not destroy anything. With the same closed port the new launcher
prints "❌ Plantoir could not reach Cloudflare to check the saved token, so
this section was not deployed there." and "The token is still saved. Check
that this computer is online, then try again in a few minutes.", exits 1, and
the Keychain entry is still there; Netlify's twin says the same with its name.
Those two lines are the other two contract cases, lifted the same way. It
STOPS rather than carrying on because the upload needs the same connection
and would fail later with a less useful message. Since #923 the paste checks
and the old tokens file's move read `token_answer_word` too: `validate_token`
and `validate_cf_token` return 0 for yes, 1 for no and 2 for not heard. A paste
that could not be checked is not saved and says so (`tokenNotChecked`); before,
an offline paste was told it was rejected, and a network's sign-in page
answering 200 was saved as the Netlify token. A store that refuses to keep a
paste says so as well (`couldNotSave`, #926). A deploy that clears a refused
Cloudflare token prints `PLANTOIR_TOKEN_ENDS: cloudflare cleared`, so the app
forgets that token's end date. No trail line was added for a refusal at a
deploy (T6): the deploy's own output, which the trail's report carries, says it.

**Rejected.** A reworded sentence in the app (two wordings of one refusal); a
new exit code for "could not check" (the explainer reads the words, and exit 3
already means "a question went unanswered"); carrying on to the upload when
the check was unheard (it fails anyway, later, less clearly); treating only
401/403 as a refusal (a saved malformed token would never be cleared); a trail
line for the refusal (Russell's ruling for v1.9.1: the trail already shows
"asked for a publishing credential" then the failed run, and the problem
report carries the sentence). This paragraph once said such a line
"belongs with #696's retries"; #696 shipped no retry and no line for it, and
it was drafted as a follow-up issue of its own with #696 (the Fable sweep's
T6 and FU2).

**Tested.** `scripts/test_deploy_token_refusal.py` copies `deploy.sh` into a
scratch folder, stubs every Keychain reader and writer and `curl` (answering
with a chosen status), stops it before the website builder, and runs the real
saved-token checks: 400/401/403 with the service's refusal clear;
000/429/500/503/302, a 2xx without `"success":true`, and a 401/403 block page
keep and stop; 200 is used; Netlify likewise (a 200 portal page and a 401/403
block page kept). The three block-page and portal tests added on review fail
against the launcher before it (five failures counting subtests). Against the pre-#716
launcher (copied in and restored) five of the twelve tests it had then fail, twelve
failures counting subtests: every "kept" case, the could-not-reach sentences,
and the Netlify-refused pair — that last only because the old probe relied on
`curl -f`, which the stub does not imitate, so it is not evidence of a fault.
**Windows (#705 and #725, 1.9.3).** `deploy.ps1` has the same three words.
`Get-TokenCheckAnswer` is pure over the status and the body;
`Invoke-TokenCheck` asks with `System.Net.Http.HttpClient` and returns status
0 for every failure to get an answer. Not `Invoke-WebRequest`, which on
Windows PowerShell 5.1 THROWS on a 4xx, and a refusal is read from the body.
Redirects are not followed (`AllowAutoRedirect = $false`), so a portal's 302
is heard as itself; the timeout is 20 s, as curl's `--max-time`; the token
goes in the Authorization header only. The request carries
`User-Agent: Plantoir`: `HttpClient` sends none unless told to, where curl names
itself, and GitHub answers a request without one 403, "Request forbidden by
administrative rules", whatever its token. That is `unheard`, so until #669's
mend every GitHub Pages deploy from Windows stopped there (measured on the PC,
2027-01-01). The handler uses the system proxy, as
`Invoke-WebRequest` does; a proxy that wants its own sign-in answers 407,
which is `unheard` and keeps the token — reasoned, NOT measured, because
there is no such proxy here. Matching is case-sensitive (`[regex]::IsMatch`,
not `-match`, which ignores case in PowerShell, where grep does not). The
paste checks and the move of the old `tokens.json` ask the same classifier
since 3d-4 (#921, #923), so no answer is told apart from a refusal there too:
the deploy stops, and the file keeps its token.

**Windows' `--token` mode (#921, 3d-4).** `deploy.ps1 --token` is the mode
described above for `deploy.sh`, and stands before the course is parsed. The
old Netlify marker of a section that has none in `.netlify_sites` is read
where `deploy.py` reads it on Windows, the builds folder
(`%LOCALAPPDATA%\Plantoir\builds\<id>\<COURSE>\section<N>\.netlify_site.json`).
`windows-app/test_deploy_tokens.ps1` runs the contract's cases through it, and
`DeployTokenLauncherContractTests` runs that. `--token saved` and
`--accounts-from-settings` came with 3d-5; the app's side is in
[12](12-windows-app.md) → "Deploy accounts: Settings only". The app keeps the end date a
deploy printed in `AppSettings.CloudflareTokenEndsOn`.

**The rule is data since 1.9.3:**
`contracts/app-rules.json` → `savedTokenCheck` — each service's URL, the two
body patterns, and 25 cases — proposed from Windows so the two launchers stop
holding it in two tables. The patterns are written so `grep -E` and .NET read
them IDENTICALLY: `[[:space:]]`, deploy.sh's old spelling, is a POSIX class that
.NET reads as a set of the characters `[ : s p a c e`, matching wrongly with
no error (measured: with it, two cases fail); a bracket of a real space and
a real tab reads the same in both. `windows-app/test_launcher_rules.ps1`
runs every case through `Get-TokenCheckAnswer` with the patterns
`deploy.ps1` carries (and checks they are the contract's), runs
`Invoke-TokenCheck` against a listener on 127.0.0.1 (a 401 body read, a 302
not followed, the Bearer header and the program's name sent, and a stand-in for
GitHub that judges no token without the name) and a closed port, and runs the real
`deploy.ps1` with its credential functions stubbed and its check pointed at a
closed port: the token is kept, the two lines are said, exit 1. The app's
`FailureExplainer` lifts all four cases (`TokenRefusedMarker`,
`SavedTokenUnheardMarker`). deploy.sh's own pattern was already fixed on the
mac (#716), so #705's "check the mac" needed no issue.

**The mac runs the 25 cases too, since #771.** `deploy.sh` names the two
addresses and four patterns once, between `# BEGIN saved_token_check_rules`
and `# END saved_token_check_rules` (`CLOUDFLARE_TOKEN_CHECK_URL`,
`CLOUDFLARE_TOKEN_ACCEPTED` and so on), spelled as the contract spells them:
`$'…'` quoting makes the `\t` a real TAB, because `grep -E` reads a backslash
inside a bracket literally. Both saved-token checks pass those names to
`token_check_answer`, which is also between markers.
`test_deploy_token_refusal.py`'s `TheSavedTokenRuleIsTheContracts` checks
that the six values, as bash expands them, are `savedTokenCheck.services`
byte for byte, that the two call sites pass them, and runs every case
through the cut-out `token_check_answer` with `curl` stubbed (status 0 is
curl's `000`, with the exit code a timeout gives). Measured before the
change: deploy.sh's old `[[:space:]]` patterns gave 25 of 25 in `grep -E`
too, so no answer a teacher sees moved; what changed is that there is one
table. REJECTED: reading the patterns from `.toolchain/contracts` at run
time, because a Mac has no host `python3` to read JSON with, and a `plutil`
read of a nested key costs a process per deploy and fails in a way the rest
of the launcher does not; and keeping `[[:space:]]`, which also takes CR, VT
and FF (`grep -E` reads line by line, so never LF), so the test could compare
only behaviour and never the text. The mac's paste checks read this rule too
since #923.

### Deploy tokens in Settings, and a token checked before it is saved (#696)

**What it is.** Plantoir ▸ Settings ▸ Deploying shows the teacher's Netlify and
Cloudflare tokens: whether one is saved and accepted, the end date where the
service gives one, Change Token… and Remove Token. Russell's two rulings
(2026-11-13, on the issue): the end date shows beside "Connected" where the
service gives one, and a course's Deploy screen warns when it is under 30 days
away; a pasted token that cannot reach the course's existing sites is checked
before it is saved, the teacher is told, and offered to keep the old token.
The rules and every case are `contracts/shared-rules.json` → `deployTokens`.

**The launcher holds the token, not the app.** `deploy.sh --token
status|save|remove --target netlify|cloudflare [--account <ID>]
[--use-anyway]` is a mode of its own with no course and no section. It runs
before every course-shaped step and exits, so it never starts the website
builder. It answers with one line of JSON (`deployTokens.answerShape`):
`saved`, `answer` (accepted, refused, unheard, notSaved, notSent), `endsOn`,
`problem` and `unreachable`. `save` reads the token from standard input, all
of it, so a paste with a line break inside is refused by the paste rule rather
than cut at the break. The token is never printed, logged or put in an
argument by the app, and since the implementation review (W3) it is never on
`curl`'s command line either: `http_answer` writes the `Authorization` header
with the shell's own `printf` into `curl -H @-`, so it reaches the request on
standard input. Measured by the reviewer before the fix: `ps -axo command`
showed `curl … -H Authorization: Bearer <the token> …` for the whole of a
request's 20-second wait, readable by any program on the Mac.
`validate_token` and `validate_cf_token`, the deploy's own paste checks, go
through `http_answer` too, and since the fix review (N2) so does
`discover_cf_account`, the account lookup a Cloudflare deploy makes when no
Account ID was given. Measured with `ps -axo command` sampled while each
request waited on a local listener that never answers: before, that lookup
showed `curl -fsS --max-time 20 -H Authorization: Bearer <the token> …`;
after, no process carried the token, for it or either check.
`scripts/test_deploy_tokens.py` fails any case whose token reaches `curl`'s
arguments.

**The token is saved without a command line too (the fix review's N2).**
`set_token_keychain` and `set_cf_token_keychain` used to run `security
add-generic-password … -w <token>`, which puts the token in the store tool's
arguments for as long as it runs. Both now go through `keychain_save_secret`
(between `# BEGIN keychain_save` markers), which writes the same command on
`security -i`'s standard input, so the tool's arguments are only `-i`. The
service, the account and the token each have their backslashes and double
quotes escaped by `sed` on a pipe (bash's `${…//…/…}` treats a backslash in
its replacement differently from 5.2 on) and are wrapped in double quotes; a
line break in any of them is refused, because one line is one command. A
vertical tab and a form feed are refused with it: `security -i` was measured
to keep both inside a quoted argument (the second fix review read them as
separators, which was its probe's line splitting, not the tool's), so this is
a second guard behind the paste rule, which refuses all whitespace, and the
only guard for a plans password typed at a prompt, which has no paste rule.
Since #922 the unit plans' username and password and the Account ID are saved
through it too, and `verify-deploy.sh` cuts the same function out for its own
invented ones: neither script starts the store tool with a value to save.

**One line is at most 4096 bytes.** `security -i` reads a line of up to 4096
bytes before its line break as one command and splits a longer one, running
its tail as a command of its own (measured 2026-11-13 on macOS 26.6 with
`help` lines of exactly 4080 to 4099 bytes, each naming a throwaway keychain:
4096 is one command, 4097 is two). The first part would save the token cut
short and report success. `keychain_save_secret` therefore refuses, before
the store tool starts, a command line longer than
`KEYCHAIN_COMMAND_LINE_LIMIT`, 2048 bytes, half the measured line, so the
escaping and a keychain named at the end both fit. A host-issued token is
about 40 characters, so no real token meets the limit; one that did would
reach Settings as `couldNotSave` (`DeployTokenWording.problemCouldNotSave`),
and a deploy-time paste stops under `set -e` as for any refused save.
Measured 2026-11-13 on macOS 26.6, only against a keychain made for the
purpose with `security create-keychain` in a temporary folder and deleted by
its path: with `ps` sampled while the tool ran, 0 processes carried an
invented token under `-i` and 1 under `-w <token>`; 12 invented tokens with a
space, a double quote, a backslash, a trailing backslash, a single quote, a
dollar sign, a semicolon, a hash and a TAB came back byte for byte (`security
-w` shows a value holding a TAB in hex); and a refused write comes back as the
tool's exit status (45 for an item it would not write), so `set -e` stops on
it as before. One trap found on the way, and the reason the test's stand-in
checks for the keychain file before every write: `security` given a keychain
path that does not exist does NOT fail; it writes to the login keychain
instead. `TheKeychainSave` in `scripts/test_deploy_tokens.py` runs the real
function through the real `security -i` against such a throwaway keychain.
Its limit and control-character cases hand the line to a stand-in that never
starts the real tool, so a line the real tool would split never reaches it;
a 1,904-character invented token under the limit goes to the throwaway
keychain and comes back whole. No gate saves to the login keychain: the
end-to-end proof is one change of token in Settings
(`DeployTokenWording.changeButton`) with an expendable token,
followed by a deploy that reads it back.
The plans share's password (`PLAN_KEYCHAIN_SERVICE`) and the account entry
still use `-w`; they are not this piece's saves, and the follow-up issue
names them.

To make that possible the token store's functions (`get_token_keychain` and
the rest), the check addresses and `token_check_answer` moved from beside the
deploy's own token handling to above the course code, unchanged except that
`token_check_answer` is now `http_answer` (the request) plus
`token_answer_word` (the classifier), both still between the `# BEGIN
token_check_answer` markers. The Settings checks classify every answer with
`token_answer_word`, so #716's rule stays the one classifier. The plan said
to add the new checks INSIDE `token_check_answer`; they are beside it
instead, because `savedTokenCheck.cases` run that function against a single
stubbed request, and the Settings checks make up to two.

**The Settings check is stricter than the deploy's.** Netlify: `GET /user`,
classified as #716 does, and nothing more. Cloudflare: `GET
/user/tokens/verify`, then an accepted answer whose own `result.status` is
`expired` or `disabled` is refused (`tokenExpired`, `tokenDisabled`), and,
with the Account ID from Settings, `GET /accounts/{id}/pages/projects`: the
service's own refusal (400, 401, 403, or a 404 whose body is Cloudflare's) is
`tokenCannotUseAccount`. That last one is the fault the old paste check
reported as success: verify answers `success: true` for a token without the
Pages permission or naming no account, and every deploy with it failed later.
A status check never clears a token, refused or not (#716 clears only at a
deploy); Settings shows it refused and leaves the change to the teacher.

**What the hosts say about an end date** (read 2026-11-13; nothing measured
with a real token):

| Host | Where | What |
|---|---|---|
| Cloudflare | `GET /user/tokens/verify` → `result` | `status`: `active`, `disabled` or `expired`; `expires_on`: optional date-time ([developers.cloudflare.com/api/resources/user/subresources/tokens/methods/verify](https://developers.cloudflare.com/api/resources/user/subresources/tokens/methods/verify/)) |
| Netlify | `GET /api/v1/user` | the account (id, email, site count…), nothing about the token; no documented endpoint returns a personal access token's expiry ([open-api.netlify.com](https://open-api.netlify.com/)) |
| GitHub | any answer, `GET /user` included | the header `github-authentication-token-expiration: 2027-01-09 00:30:58 UTC` (seen with a real token, 1 January 2027, #669's trial); absent for a token with no end date |

To be measured by the director with a test token: the instant Cloudflare
stores for an end date picked in its dashboard's TTL field (midnight UTC or
the teacher's local midnight), whether verify ever answers `success: true`
with `status: expired`, and what `GET /accounts/{id}/pages/projects` answers
for an account the token does not name (403 or 404; both are read as
`tokenCannotUseAccount` only when the body is Cloudflare's refusal).

**GitHub's account check says nothing of what the token may do (#1275).** A
token made with "Public repositories", or without the link's permissions, signs
in, so Settings said "Connected to GitHub." and the teacher learned of it when
a deploy stopped. A **save** now also sends `POST /user/repos` with `{}`: a
request for a repository with no name, which GitHub cannot make, so nothing
can change. GitHub's own `403 "Resource not accessible by personal access
token"` is `tokenCannotDoThis` and the token is not saved; every other answer,
the 422 for the missing name included, says nothing of the token and the save
goes on. Asked at a save only: a status check sends nothing that could be read
as a change, and a token pasted at a deploy's own question is judged by that
deploy moments later. GitHub documents the words
([docs.github.com, "Resource not accessible"](https://docs.github.com/en/rest/using-the-rest-api/troubleshooting-the-rest-api));
that it judges the permission BEFORE the missing name is not measured with a
real token. Were it the other way round, a weak token would be saved as before.

**The end date is an instant, shown as a local date.** The launcher keeps
`expires_on` exactly as written when it is an ISO 8601 date and time with
seconds and a zone written `Z` or `±hh:mm`, and drops anything else
(`endDate.reading`). The app shows that instant's date in the Mac's time zone,
so a token ending at midnight UTC reads as ending the day before in Ontario,
which is when it stops. `daysLeft` counts calendar days in that time zone;
under 30 is a warning, and exactly 30 is not, because the ruling says "under
30 days" (`endDate.cases`, Toronto, UTC, Tokyo and Vancouver). Measured with a
standalone build of the Swift rule against the contract, in the scratchpad's
`measure/696/swift`: 17 cases pass, and the two mutants fail (`<=` for `<`
fails "exactly 30 days"; the calendar left in UTC fails 11).

**The Deploy screen warns from a remembered date (review MUST 2).** A
deploy to Cloudflare, or to GitHub since #1275 (`github` in the line, its date
from `github_token_check`, kept as `githubTokenEndsOn`; everything below is the
same), prints `PLANTOIR_TOKEN_ENDS: cloudflare <date>` (or
`none`) after its token check is accepted. It costs no request of its own
(review M4): the saved token's check asks `token_check_answer` with
`TOKEN_CHECK_SAYS_THE_END=true`, which answers `accepted <date>` (or
`accepted none`) from the same verify answer, and a pasted token's
`validate_cf_token` leaves the date in `PASTED_TOKEN_ENDS`. A test that stubs
those checks therefore prints no line and reaches no host. The app keeps it in its settings
(`cloudflareTokenEndsOn`, not a secret), as does every Settings check, and a
section whose course deploys to Cloudflare shows the warning and Open
Settings… above its site; Course Settings' Cloudflare part shows the same
sentence. Nothing is asked of Cloudflare when the screen opens. Nothing is
printed when Cloudflare could not be asked, so a dropped connection never
erases a date. Netlify gives no date, so it gets no warning. When the kept
date changes the app writes one trail line, "Cloudflare token end date
learned", carrying the date and what read it (Settings, a deploy or a
scheduled deploy), so "it says my token ended" can be answered (review I4).

**Checked against the class websites before it is saved (second ruling).**
`save` tries the new token against every LIVE marker in the working folder:
`courses/<CODE>/.netlify_sites/section<N>.json`'s top-level `id`, or for a
section with none there the old place `deploy.py` still reads and moves,
`.merged_output/section<N>/.netlify_site.json`; for Cloudflare,
`.cloudflare_sites/section<N>.json`'s `name` in the Account ID's account, and
a course's shared unit plans, `.cloudflare_sites/plans-<year>.json`. Only the
names `section<N>.json` and `plans-<year>.json` count: a section cut loose for
a new year keeps last year's marker as `section<N>.previous-<stamp>.json`
(`DeployCommand.releasedMarkerName`), which no deploy reads. The first
version globbed `section*.json`, and the review measured what that did after
a rollover: last year's deleted site answered 404, and every Change Token… was
stopped with a garbled place, "ICS3U section 1.previous-2026-09-08_071500"
(W1). The service's own 401, 403 or 404 is unreachable; a live marker that
cannot be read is unheard, so the save stops rather than passing it over
(I2); anything else is unheard. The one exception is a marker that names no
site at all (`marker_names_no_site`, the fix review's N1): a JSON object whose
top level has no `id` (Netlify) or `name` (Cloudflare), or an empty one, is
passed over. The app writes exactly that shape for a course's unit plans,
holding only the teacher's choices, before the share's question is answered
(`PlanSharing.writeChoices`), and a share cancelled before `share_plan.py`'s
own clean-up leaves it behind; `share_plan.py` already treats it as naming no
site, and `deploy.py` treats a section marker without one as no site and
makes one. The reviewer measured what the first rule did with it: every
Cloudflare Change Token… answered `sitesNotChecked`, and a plans share's
paste stopped with the `siteNotChecked` refusal, which no retry could
change. It is read with `plutil`, which ships with macOS, because only a
JSON reader can tell "not JSON" (still unheard) from "JSON without the key";
a key holding anything but a string (null, a number) stays unheard. No writer
on either side makes a section or old-place marker without its key (each is
the service's own answer, saved whole), so the plans marker is the one shape
known to need it; the rule is the same for every kind. Any unreachable stops
the save with the list; the app asks its `unreachableTitle` question, naming
them, with Cancel and Use the New
Token (`--use-anyway`). Since #987 neither is the default, so Return does
nothing, Escape and Command-Period are Cancel (Apple's HIG, Alerts: "Note that
you don't want to make a Cancel button the default button"). Use the New Token
is drawn plain since #1129. The question takes the paste box's place in the
one sheet; it is never a sheet over a sheet. Until #987 the back-out button said Keep My Old
Token, or Don't Save It, and was the default. Any unheard stops it with `sitesNotChecked`
and names those websites in `unchecked`; since #925 the teacher then chooses
Try Again, Use the New Token or Cancel, because a marker or an answer in an
unexpected shape is unheard on every try. Without
it a token from another account made the next deploy build a new site at a new
address and report success: `deploy.py` prints "Creating a fresh Netlify site
for this section…" on a 404, and `remake_pages_project_if_gone` makes the
Cloudflare project again. A 404 can also mean the teacher deleted the site on
purpose, which is what Use the New Token is for. Whether Netlify answers
another account's site with 404 or 401 is to be measured with two test
accounts; both are read as unreachable. GitHub Pages differs: a deploy with
another account's token stops and makes nothing, so both questions have words of
their own there (`deployTokens.questionRows`, ruling 321.2), and the first one
names the account to sign in as, which the app reads from the first listed
website's own record. Only this working folder's markers
are tried: a teacher with two working folders is checked against the one
whose window is open.

**The deploy's own paste is checked too (review MUST 1).** The likelier path
to the fault was never Settings: a saved token is refused and cleared (#716),
the next deploy asks, and the teacher pastes another account's token. A pasted
token is now tidied by the paste rule, and for a deploy with a marker it is
tried against that deploy's own sites before it is saved
(`check_the_pasted_token_for_this_deploy`, the same marker list filtered to
the section, or to the course's plans for a share of unit plans); a
Cloudflare paste waits until the account is known to be tried. The
`tokenCannotReachSite` refusal's second line says what to do when the site
was deleted on purpose: save the token with Change Token… in Settings, where
Use the New Token exists (review I1). Before that line the only way forward
was not named anywhere a teacher would see it. Unreachable and unheard each stop the
deploy with two lines ending "saved as your token"
(`deployTokens.deployTimeRefusals`), which `FailureExplainer.tokenNotSavedMarker`
lifts and joins (two new `failureExplanations` cases). A section with no
marker has nothing to try, and the token is saved at once as before.

**The paste rule** (`deployTokens.paste`, 22 cases): trim every kind of
whitespace from both ends (a no-break space, a zero-width space and a
byte-order mark included), take off one leading `Bearer `, then refuse an
empty paste or the word Bearer alone, whitespace inside, or anything that is
not printable ASCII (a curly quote) or is a straight quote mark or backtick.
Refused, never repaired. The review measured that a paste of only "Bearer "
was kept as the token `Bearer`, and a token in straight quotes was sent with
them (M8). Before it, a no-break space copied off a
page was sent with the token and the teacher was told the token was invalid.

**Remove** deletes the token (and for Netlify prunes the old tokens file's
entry, as `--reset-token` does) and leaves the Cloudflare account entry,
because the Account ID belongs to Settings (#457). Its question says a deploy
set for later will not run; such a deploy stops at the token question with
exit 3, as it always has.

**An Account ID that is not whole is refused by a Cloudflare save** (review
I2): `--token save --account <not 32 letters and digits>` answers `notSent`,
`accountNotValid`, and sends nothing. The first version dropped it and saved
the token as Connected with neither the account nor its projects asked about.
A status check still makes the checks it can without it. A Cloudflare save
with NO Account ID still saves without trying the projects (the contract case
"without an Account ID the projects are not tried"): every Cloudflare deploy
from Plantoir refuses without one (#668), and the field saying so sits just
above the token.

**No test reaches a real host (review W4).** Before the fix
`test_deploy_sh_plans.py` made 24 requests to Cloudflare's verify address and
`test_deploy_sh_questions.py` one, because the end-date line made a request
none of their stubs replaced (measured by the reviewer with a `curl` shim).
Both harnesses now put a `curl` first on `PATH` that refuses and writes one
line, never its arguments, and every run fails if it was used
(`the_network_refused`, `no_request_was_made` in `test_deploy_sh_questions.py`).
Measured: against `ee9007303`'s `deploy.sh` copied in and restored, 21 of the
plans file's 30 tests and one of the questions file's fail on that guard;
against this one, none. The fix review (M-a) measured that the `curl` on
`PATH` caught only `curl` called by name: `/usr/bin/curl`, `command -p curl`
and Python's `urllib` all went past it. The guard now shuts two more doors:
the proxy variables (`HTTPS_PROXY`, `HTTP_PROXY`, `ALL_PROXY` and their
lower-case spellings) point at a listener on 127.0.0.1 that writes a line for
each connection, with `NO_PROXY` naming only this computer, and a
`sitecustomize.py` on `PYTHONPATH` refuses and records any Python socket
connecting anywhere but this computer. `TheNetworkGuardShutsEveryDoor` tries
six ways in against 192.0.2.1, an address nobody answers on, so a door left
open times out rather than reaching anybody: on the old guard five of the six
went unseen, on this one all six are caught. `test_deploy_tokens.py`,
`test_deploy_token_refusal.py` and `test_deploy_token_handoff.py` run under
the same guard now.

**Tested.** `scripts/test_deploy_tokens.py` runs every case through the real
`deploy.sh`: the paste, end-date reading and refusal-line functions cut from
between their markers, and the `--token` mode and whole deploys in a scratch
folder with the token store as three files and `curl` answering from the
case's routes, refusing any token but the one pasted, and logging each
address. Must-fail, measured: against `origin/dev`'s `deploy.sh` copied in and
restored, four of the five deploy-paste cases and both end-date-line tests
fail (six failures); the case where the token reaches the site passes on both,
as it should. The `--token` cases fail on the old launcher because the mode
does not exist. The app half is `DeployTokenTests` (the words, end-date and
marker cases, the pane's model through a stand-in launcher, and the real
runner against a stand-in `deploy.sh` that proves the token arrives on
standard input).

**Rejected.** The app reading and writing the token store itself (a system
access prompt on the teacher's Mac, toolchain logic in the app, a second copy
on Windows). Cancelling a save that is under way (review W2): the launcher
cannot be stopped once it may have written to the store, so the sheet's Cancel
waits while the token is checked, and Escape does too
(`interactiveDismissDisabled`); a flag that discarded the answer would have
hidden a save that landed. "Accepted by Cloudflare" instead of "Connected" (the plan's
wording; the ruling names "Connected", and the line only says it after the
check accepted the token). A network check each time the Deploy screen opens.
A line saying the account was not checked when Settings has no Account ID
(every Cloudflare deploy from Plantoir already refuses without one, #668).
A count of scheduled deploys in Remove's question (the question says it in
words, true for one or none). Limiting a plans share's paste check to the year
being shared (the fix review's M-b): `deploy.sh` does not know the year when
`--year` is not given (`share_plan.py` works it out), and teaching the
launcher the school year would be a second copy of that rule; a year whose
project was deleted by hand stops the share, and Change Token…'s Use the New
Token is the way past it. Asking the launcher whether a token is saved before
the unreachable question, so its trail line can say the old token was kept even
when the pane's first check has not answered (M-c): it would add a request
and a wait in front of every question, and "not saved" is true either way.
(Until #987 the same fact chose the button's title, Keep My Old Token or
Don't Save It; the button is Cancel in both cases now.)
GitHub Pages: #669.

**Windows.** `deploy.ps1` was not edited: this Mac has no PowerShell, and the
plan review ruled the Mac piece does not edit it blind. The `windows` issue
asks for the same `--token` mode on Credential Manager, the paste rule, the
deploy-time check and lines, the end-date line, the pane and the five trail
events, all against `deployTokens`. The shared words carry two placeholders
each app fills (`deployTokens.placeholders`, review W5): the contract's
machine word, and `{deployingSettings}`, the Mac's "Plantoir ▸ Settings ▸
Deploying" and Windows' "File ▸ Settings ▸ Deploying". Unmeasured, and said
in the Windows issue so a red result there is read as a platform question:
the three Python classes that cut functions out of `deploy.sh` pass NBSP, a
byte-order mark, a zero-width space, curly quotes and "❌" through Git Bash's
argv (review I6).

### Asking once, and the subshell that ate the question (2026-09-09)

That "asking once" is `prompt_for_cf_account`, and until issue #129 it did
not work from the command line. It is called as

```bash
CF_ACCOUNT="$(prompt_for_cf_account)" || exit 1
```

and a command substitution is a **subshell that captures stdout**, so the
function's stdout is its RETURN VALUE — nothing else may go there. Its
six-step "where to find your Account ID" instructions and its "that doesn't
look like an Account ID" error both went to stdout anyway. Two consequences,
both measured on 2026-09-09 by driving the real `deploy.sh` through a
pseudo-terminal rather than reasoning about it:

- A teacher was asked to paste a code **with no hint where it lives** — the
  instructions were invisible — and when they mistyped it they saw **nothing
  at all** before the script exited 1.
- On the SUCCESS path the captured value was the instructions **and** the id:
  **519 characters — 521 bytes — where 32 were meant** (the instruction block
  is 489 bytes of it; the two-byte gap between the counts is one em dash). That blob went to `set_cf_account_keychain`,
  so it was remembered and every later run skipped the question and reused
  it, and to wrangler as `CLOUDFLARE_ACCOUNT_ID`. First-time Cloudflare
  publishing from the command line did not work, and stayed broken until the
  Keychain entry was cleared by hand.

**Only the command line was exposed.** The GUI passes `--account` (see
`DeployCommand`), and a scheduled publish carries it in the plist, so neither
reaches this question; and the common case never reaches it either, because
discovery usually answers first. `deploy.ps1` never had it, and avoids it a different way than "at top level",
which is worth stating precisely because a Windows reader will go looking:
`Read-CloudflareAccountId` says both of these inside the function too, but
pipes them to `Out-Host` / `Write-Host`, which bypass the success stream that
`$CF_ACCOUNT = Read-CloudflareAccountId` captures. PowerShell's host stream is
doing the job stderr does here — so after this fix the two launchers solve the
problem the same way rather than differently.

Fixed by sending both to **stderr**, which is where `read -rp` already writes
its own prompt, so the instructions now sit with the question they belong to.

**Rejected: making the function set `CF_ACCOUNT` directly** and dropping the
command substitution. It is the more structural fix — it removes the trap
rather than documenting it — but the call site is parsed as TEXT by Windows'
`PublishAndLauncherContractTests.EveryQuestionTheMacDeployLauncherAsksIsGuardedAtTheTopLevel`,
which finds the single caller by searching for `prompt_for_cf_account)`. A
mac with no `dotnet` cannot check that suite, so the change would have turned
it red for a reason it has no way to verify. The invariant that matters — a
question inside a function whose output is captured — is already gated by
that test, which is what makes stderr sufficient here.

**Fixing the printing does nothing for a teacher the bug already reached, and
that is a separate repair.** The blob was written to the Keychain by
`set_cf_account_keychain`, and the line that reads it back —
`CF_ACCOUNT="$(get_cf_account_keychain)"` — trusted it without looking. So a
teacher who answered the question correctly *once*, on a released build, would
have had the question never asked again and wrangler handed nonsense on every
run for ever. **Both released versions can have done this** (v1.0.0,
2026-08-19; v1.1.0, 2026-08-20). The remembered value is therefore CHECKED
before it is used: anything that is not 32 hex characters is discarded, the
Keychain entry removed, and the question asked again — which is the state the
teacher would have been in had the bug never happened.

The repair is deliberately silent. "Your saved Account ID was wrong" invites a
support question about something already put right, and the very next line asks
for the ID anyway. If somebody needs to do it by hand, the entry is
`containerized-quartz-cloudflare-account`:

```bash
security delete-generic-password -s containerized-quartz-cloudflare-account
```

`ATeacherAlreadyBittenGetsOutOfIt` in `scripts/test_deploy_sh_questions.py`
pins both halves, and pins them against the REAL blob — it lifts the pre-fix
function out of `6ca40f6a^`, runs it, and feeds what it actually produced back
in as the remembered value, rather than a tidy short string that would not
have caught this.

**This is the same trap issue #92 fixed**, one function along. That issue
moved the `--non-interactive` REFUSAL out to the call site for exactly this
reason; the instructions and the error were left behind, because nobody had
started the script and watched it. Which is the real lesson: `deploy.sh`
changed on a machine with no bash, was syntax-checked and reviewed carefully,
and reading it found neither of these. `scripts/test_deploy_sh_questions.py`
now RUNS the launcher to every question it can ask — no Docker, no network,
no credentials — and `verify.sh` runs it at step 0.

Naming a NEW project asks the teacher nothing, and that is the one place this
path differs from Netlify's: the project name is derived (course, section,
year, surname) rather than offered for editing. So under `--non-interactive`
there is nothing to refuse here **unless the surname has never been saved on
this computer**, which is the single question on the path — and that one is
refused. See `contracts/app-rules.json` → `launcherFlags.nonInteractive`,
which records the asymmetry so neither app "tidies" it away.

Per-section state lives in `courses/<CODE>/.cloudflare_sites/section<N>.json`,
mirroring the Netlify marker, so re-publishing reuses the same project rather
than creating a second one.

A section with no marker gets a new project named for the course, section,
calendar year and surname, unless Roll Over left a name in
`.cloudflare_sites/section<N>.address.json` (#915): that name is then used
whole and the surname is not asked for. It is there when the ordinary name is
already an old website's, which `ensure_pages_project` would go on with.

The same record keeps `deploys`: for each upload, the version it made and the
one it replaced (next section).

**The one real limit: 25 MB per file.** Cloudflare refuses anything larger,
and the failure otherwise surfaces from deep inside the upload as an
unhelpful error — so `deploy.py` checks sizes *before* uploading anything and
names the offending files, suggesting a shorter or compressed video, or
Netlify for that section. Ordinary course material is nowhere near it;
long-form video is, which is why most teachers embed from YouTube or Vimeo.
Both apps say so under Cloudflare Pages in one sentence,
`publishingDestinations.sentences.cloudflareSizeNote` (#775).

Cloudflare's free plan limits builds to 500 a month, but that does not apply
here: a Direct Upload deployment records `deployment_trigger.type: ad_hoc`
with stages `clone_repo=idle, build=idle, deploy=success` — no Cloudflare
build runs, because nothing is pushed to a git repository. Static requests
and bandwidth are unmetered on the free plan.

### Versions Undo can no longer use are deleted (#1136)

Every upload is a version with an address of its own,
`https://<hash>.<project>.pages.dev`, which goes on serving that day's pages,
those since hidden or removed included. Cloudflare keeps a project's 100 most
recent versions however old they are, so a class website's stayed for years.

After a deploy to Cloudflare has succeeded, and its record and machine line are
written, `delete_old_cloudflare_versions` deletes the project's production
versions that are over 31 days old, except the live one and any that a deploy
of those 31 days replaced. They are gone from Cloudflare's own list too.
Nothing is printed and there is no setting (ruling 303.5). The rule and its
numbers are `contracts/shared-rules.json` → `oldCloudflareVersions`; the 31 is
`undo.rule.kept.days` plus one, and `scripts/test_old_cloudflare_versions.py`
holds both apps' Undo constants to the same key.

- **What a deploy replaced is read, never guessed.** Deploy, undo, and deploy
  again a month later: the last deploy replaced the version before the undone
  one, which the dates do not show. `deploy.py` writes each upload in the
  section's record (`file-formats.json` → `firstDeployMarkers.deploys`),
  Plantoir's one page included. While a version of the last 31 days is missing
  from the record, nothing is deleted, so the first deletions come about a
  month after a section's first deploy with 2.0.0.
- **"Now" is the date Cloudflare gave the version just made**, so a wrong clock
  on this computer deletes nothing early.
- **It cannot fail a deploy or hold it up:** at most 20 deletes and
  about 10 seconds, the list included; an error is passed over, and what is
  left is tried again after the next deploy.
- **A Cancel in those seconds only stops the deleting.** From the words
  "Deploy complete" on, whichever host it is, the website has gone out, so
  `deploy.py` ends 0 and both apps make the deploy's Undo step (each goes by
  the machine line, whatever the ending: 09 and 12). One function says both,
  `say_the_deploy_is_complete`: it first has a Cancel only noted
  (`CancelAfterTheWebsiteIsOut`), then records the pages the website now shows,
  then writes the words and the machine line in ONE write. Until 2026-12-31 the line came a moment after the words, and a
  Cancel between them ended 130 without it: seen on a real deploy, the website
  out and no Undo for it. A Cancel before the words ends 130, as always.
  `deploy.sh` hands its shell over to the Python (`exec`) for this, for every
  host: the shell gets the same Cancel and would end 130 by itself. Its own
  clean-up after a deploy that went out does not hear one either. On Windows a cancelled
  web-host destination that printed the line counts as deployed too
  (`MultiDestinationDeployRunner.cs`; the assistant's deploy in
  `AssistWorkspace.cs`, from the lines `LauncherRunner.cs` hands on).
- **Netlify is not touched:** it deletes older versions itself.
- A section that is no longer deployed keeps its last versions, because the
  deleting is part of a deploy.

### wrangler is never left a question to ask (2026-09-30)

`deploy_to_cloudflare` runs wrangler with **`CI=1`** — wrangler's documented
"no questions" switch — whatever started the publish: the Deploy button (a
pseudo-terminal), a scheduled deploy from launchd (no terminal at all), the
assistant's windowless deploy (`--non-interactive`, #378) and
`verify-deploy.sh`. That has been so since the path was written (2026-08-12),
and it is the right choice: a question wrangler asked would either hang a
publish nobody is watching or be answered by whatever the terminal happened
to hold. What `CI` does NOT do is make the question go away. Under it, a
question wrangler would have asked becomes an error — **"This command cannot
be run in a non-interactive context"**, exit 1 — so every situation that
makes wrangler ask has to be settled by `deploy.py` BEFORE it runs:

- the project name, the production branch and the dirty-tree answer are
  passed as flags (`--project-name`, `--branch=main`, `--commit-dirty=true`),
  and the account as `CLOUDFLARE_ACCOUNT_ID`;
- **the project must exist.** wrangler asks "create it?" about a project it
  cannot find. A section whose saved project was deleted in Cloudflare's
  dashboard kept its marker, so `deploy.py` skipped `ensure_pages_project`
  and every publish of that section failed with the sentence above — on
  every path, the Deploy button included, since `CI` is set on all of them.
  `remake_pages_project_if_gone` now checks the saved name first and, on a
  404, makes the project again under the SAME name and saves the new marker
  (its `subdomain` can differ, so the address printed is the new one). A 409
  on that remake means the name is taken in this account — the project is
  there and the 404 was spurious — so the upload goes ahead as it would
  have; any other refusal to remake it (a token that may not create
  projects) is raised, since it says more than wrangler would. Other
  failures of the first check are left to the upload, which reports them as
  before.

**What the deleted project took with it is not brought back.** Remaking the
project restores the address and the next upload, and nothing else: a
**custom domain** the teacher had attached went with the deleted project and
has to be added to the remade one again in Cloudflare's dashboard, and the
old deployments (Cloudflare's own history of past versions) are gone. The
console says so in one line, and says the project was "not in this
Cloudflare account" rather than "no longer on Cloudflare", because the same
404 is what a teacher sees who moved the section to a DIFFERENT Cloudflare
account — the old project may well still exist in the old one.

**It leaves a line on the activity trail** (rule 5):
`contracts/shared-rules.json` → `activityTrail.mustRecord` → "cloudflare
project made again", carrying the course and section, the project and the
address it answers at now. `deploy.py` runs inside the website builder on
the mac and cannot reach the trail, so it prints a
`PLANTOIR_CLOUDFLARE_REMADE:` marker, which the app reads the way it reads
`PLANTOIR_LEFTOVER_STOPPED:` — `ScriptRunner` for a run it started (the
Deploy button, the assistant), `ScheduledDeploy` from a scheduled publish's
log — and which the console leaves out like every `PLANTOIR_…:` line. The
line is written at the remake, before the upload, so a remade project whose
upload then failed is still on the trail. A publish run at the command line
records nothing, as with every marker-based line. Windows runs the same
`deploy.py`, so its app owes the same reader.

Found 2026-09-30 when `verify-deploy.sh` went red on all six Cloudflare legs
(44 passed, 6 failed) after its test project `ada1o-s1-2026-testing` had
been deleted by hand following the v1.4.0 run. It was first read as a
consequence of #378's terminal changes; it was not — `CI=1`, the flags and
the `docker exec` of the Cloudflare branch were unchanged, and wrangler's own
log stopped at `GET …/pages/projects/ada1o-s1-2026-testing`, which returned
404. **Rejected: recreating the project with a new name**, as the Netlify
path does for a deleted site. Netlify names are global, so a deleted site's
name may be gone and a new one is a real question; a Pages name is only
unique inside the teacher's own account, so the name already chosen is still
theirs, and re-using it asks nothing — which is also what lets a scheduled
or windowless publish repair itself. **Rejected: dropping `CI`** so wrangler
could ask. On a pseudo-terminal nobody is watching it would wait for ever,
which is exactly what #92 and #378 exist to prevent.
`scripts/test_deploy_cloudflare_project.py` pins both halves, and
`CloudflareProjectRemadeReportTests` the app's reader.

**wrangler 4.108 and later can send a NEW project to Workers (#699).** Since
4.108, when wrangler believes an AI agent is driving it — `CLAUDECODE`,
`AI_AGENT`, `CODEX_THREAD_ID`, `GEMINI_CLI` and others in its environment,
or an agent among its ancestors (`maybeDelegatePagesToWorkers` in 4.156.0's
`cli.js`) — a deploy that would create a new static project is delegated to
"the latest version of Cloudflare Pages, now part of Cloudflare Workers": a
Worker at `*.workers.dev`, not the Pages project at the `*.pages.dev`
address `deploy.py` prints and the app records. `deploy.py`'s call cannot be
delegated, for three reasons, any one of which is enough:

- **`--branch=main`** is in wrangler's own list of arguments the delegation
  does not support (`getUnsupportedDeployDelegateArgs`), so it declines
  before looking at anything else (read in 4.156.0's `cli.js` by the review: `--branch`
  alone blocks it). `--commit-dirty` is in the same list. So `--branch` is
  load-bearing twice now: it answers the production-branch question, and it
  keeps the deploy on Pages.
- **The project exists before wrangler runs**: `ensure_pages_project` makes
  it through the API on a first publish, and `remake_pages_project_if_gone`
  on a deleted one, so wrangler never sees a project to create.
  After either, `wait_until_new_project_takes_uploads` asks for the upload
  token, wrangler's own next question, until Cloudflare gives one or 30 s have
  passed (#1072): the project's record can answer while that question still
  says "Project not found" (8000007), and wrangler asks it only once. A
  share of unit plans to a new project waits the same way (`share_plan.py`).
- **On the mac, `docker exec` hands wrangler six named variables only**
  (`deploy.sh`), so a teacher's `CLAUDECODE` never reaches it. On Windows
  `deploy.py` runs natively and the teacher's environment does reach wrangler
  — under Claude Code, `CLAUDECODE=1` — so the first two guards are the ones
  that hold there.

`verify-deploy.sh` fails a Cloudflare leg whose log carries the delegation's
notice ("now part of Cloudflare Workers"), and was run with `CLAUDECODE` and
`AI_AGENT` set in its own environment on 2026-10-31: every leg stayed on
Pages. `verify-deploy.ps1` → `Check-NoDelegation` does the same on Windows
since #719, where it is the stronger test, because the harness's own
environment (under Claude Code, `CLAUDECODE=1`) reaches wrangler; the Result
block names which of `CLAUDECODE`, `AI_AGENT`, `CODEX_THREAD_ID` and
`GEMINI_CLI` the run carried. **Do not drop `--branch`** to "simplify" the call, and do not pass
`--force`: wrangler documents `--force` as the opt-out, but it also prints a
"Notice to agents" line, and the guards above already make it unnecessary.

**A brand-new project's address can be unknown to a resolver for up to 30
minutes (#712).** Measured 2026-10-31 on the mac's first `--first-publish`
run: the moment the first upload returned, this Mac's resolver asked for
the new `<project>.pages.dev`, got NODATA under the project's own zone, and
kept that answer for the zone's negative TTL of **1800 s**, while 1.1.1.1,
8.8.8.8 and the router already answered with Cloudflare's addresses.
`*.netlify.app` answers for any name, so Netlify never shows it. A teacher
who opens a new Cloudflare site the instant it is published can meet the
same wait in a browser; it ends on its own. `verify-deploy.sh
--first-publish` therefore waits for 1.1.1.1 to answer for a new site before
anything on the Mac looks it up, and reports how long that took; on the
first run, which did not, 43 Cloudflare checks failed (HTTP 000, or no answer) against a site that
was serving.

## Sharing a unit plan (#709)

A course's unit plans (`courses/<CODE>/.internal/planning/`, #707) can be
shared as a small website of their own, from the share bar at the foot of the
course page's Planning tab or as `./deploy.sh <CODE> --plans …`. The rules and
every case are `contracts/shared-rules.json` → `unitPlanning.share`; this
section says why they are what they are, what was measured, and what was
rejected. Shipped on the mac first; Windows owes the launcher, the share bar
and the credential item (the `windows` issue for #709).

### The rulings (Russell, 2026-11-12)

1. **Cloudflare Pages only, never Netlify.** Netlify's free plan has no
   password protection, so a protected plan cannot be promised there. A
   teacher whose class websites go to Netlify reads one sentence saying so
   (`words.netlifyTeacher`), and the launcher refuses `--target netlify` with
   `refusals.netlifyNever`. This replaced the 2026-11-01 plan to probe a
   Netlify site and refuse on a free plan (707d, dropped).
2. **One plan site per school year**, the year in its name
   (`schoolYear`: the year it began, rolling over on 1 August, as
   `SchoolYear` and Windows' `Timetable.AcademicYearStarting`). A new school
   year starts a new address; the old one stays up until Stop Sharing, and
   the bar lists each earlier year with its own Stop Sharing.
3. **A random suffix on every plan site**, open or protected, so the address
   never changes when a password is added or removed.
4. **Answer keys.** Since #833 (Russell, 2026-11-13) **the `Answer Keys`
   folder is the rule** (`answerKeysFolder`): everything inside a folder of
   that name in a unit, at any depth and in any letter case, is an answer key,
   and the two skills that make plans and tests write every key, solutions
   file and marking guide there. The name rule from #709 shrank back to a
   HINT (`answerKeys`): the obvious names only (answer key, answers, marking
   guide or scheme, the French corrigé and réponses, "solutions to",
   "solution to" and "solution set", and solution, soln or key as a name's
   last word or beside test, quiz, exam, worksheet, homework, review,
   practice or assignment), so a plan made before the folder keeps its keys
   out of an open share until they are moved. The implementation review (M1)
   measured the first shrink missing `Solutions to Quiz 3.png`, `Lab 2
   Solution Set`, `Test Solns` and `Unit 2 Soln`, which #709 caught, and the
   phrases above were added back; `Solutions to Global Warming.pdf` is the
   accepted false hit, and "ans" stays out (in French it means years). The widened rule the #709 fix
   review ruled (anything holding "answer", "solution" or "key") is
   REJECTED: it held back `Dissolution Lab.pdf`, `Answering Questions.pdf`,
   `Key Terms.pdf` and `Solutions and Mixtures.pdf`, ordinary handouts, and
   Russell ruled it out in favour of the folder. `check` names a hint match
   outside the folder as ADVICE ("move it into its unit's Answer Keys
   folder"), printed before the lists; advice never refuses a share
   (`advice`). Nothing moves a teacher's file for them.
5. **Two tables before EVERY share** (#833; protected shares too, which #709
   did not ask). The launcher lists the plan's DOCUMENTS only (`documents`):
   PDFs, text files, everything in an Answer Keys folder, a picture whose
   name the hint matches, and **a picture no page of the plan loads**, all
   movable. The plan's own pictures are told from a teacher's by the pages:
   a picture a page LOADS (an `<img src>` or srcset, a `<source>`, a
   `<link>` such as an icon, a style's `url()`, resolved from that page) is
   the plan's own and always goes; one a page only links (`<a href>`) or
   never names is one a teacher attached, a handout or a key, and is listed
   like a PDF (review M1: with pictures never listed, an answer-key picture
   the hint missed went out in an open share listed nowhere); a file of a kind no share takes
   (a `.docx`, a `.tex`) listed in Not shared and not movable, with
   `wordsForTheTables.noteCannotShare`; pages, pictures, stylesheets and fonts
   never listed (they always go, counted in `ownFilesLine`); `plan.json` and
   a teacher's own `_headers`, `_worker.js` and the like never listed and
   never sent. Each document starts where `startingPlace` puts it: a
   remembered choice first, then an answer key of either kind in Shared when
   the share is protected or Include Answer Keys is ticked and in Not shared
   otherwise, then Shared. The Answer Keys folder ruling says a hint match
   "starts in Not shared"; it is read for an open share without the tick,
   and a protected or ticked share treats it as any key (Shared), because
   ruling 5 puts every key in Shared there. **The teacher's choices are
   remembered per file** in the year's marker (`documents`, place to
   `shared` or `notShared`, names only; `rememberedChoices`). Only MOVES are
   recorded, with every earlier choice of a file still listed: recording
   every file's place was rejected, because a protected share would then
   fix every key in Shared for the next open share. A renamed or deleted
   file is forgotten, and a new name starts from the rule. A successful Stop
   Sharing removes the marker, the choices with it: a marker kept for the
   choices alone would read to `deploy.sh` as a year still shared, and the
   Keychain item would never go.

   **How the choice reaches the share.** The app writes the settled places
   into the year's marker (a temporary file and a rename, every other key
   kept) while `share_plan.py` waits on its question, and only then answers
   yes; `share_plan.py` re-reads them, refuses (`listNotShareable`) a list
   that marks Shared a file it would never send (a cannot-be-moved one, a
   hidden one, a path outside the plan) or holds another value, and stages
   exactly the documents it LISTED that settle in Shared: a document that
   appeared after the lists were printed is held back. Rejected: a choice
   file under `/tmp` named on the command line (the share runs inside the
   website builder, which shares only `courses/` with the app), and the
   names on the question's answer line (a line break in a name ends the
   answer, and the terminal echoes it). The app reads the rows from one
   JSON marker line per document (`openShareLists.markers.document`, ASCII
   only); the #709 `shared` and `leftOut` lines are no longer printed. The
   by-name sentence is kept: Plantoir reads names and folders, never files,
   so a key written inside a page or a PDF outside the folder is shared with
   it. Under `--non-interactive` the remembered choices and the rule decide
   and the lists are printed, with one exception, the director's ruling on
   the review (M2, `unattendedKeys`): **with nobody to look, a share with no
   password sends no answer key** on the strength of a remembered choice or
   the tick alone. Every key is held back, and
   `openShareLists.keysHeldBackUnattended` says how many and that
   `--send-answer-keys-openly` sends them on purpose. Russell ruled the case
   with a person present (M2): a key the teacher dragged into Shared stays
   there, marked, even after Remove Password, since the tables still open
   for the look; and (M3) a hint match starts in Shared in a protected or
   ticked share, keeping its "may be an answer key" mark. A FIRST share that
   fails leaves no marker (a marker with no project name names no site) and
   no Keychain item: `deploy.sh` saves a newly asked password only once the
   share succeeded or gave the year an address (review L3), and reads a year
   as still shared only from a marker with an address.

   **Sort and filter** (Russell, 2026-11-13): each table sorts on its own
   (by unit in the plan's order, then by name, at first); one search field
   filters both by name, unit and kind, every word matching with case and
   accents folded (`filterCases`); a Unit popup and Answer Keys Only narrow
   further. A filter changes what is SHOWN, never what is shared: a hidden
   document keeps its place, each header counts what is showing against its
   total ("Shared (3 of 12)", `countCases`), the sentence by Share gives the
   full counts, and a move acts only on rows that are both selected and
   showing. The trail's "unit plans shared" line says how many documents
   went and how many were held back, never a name.
6. **The public-address warning** is owed at the first share without a
   password and again when a password is removed; never when protected, and
   there is no tick to silence it (`warningCases`). Since #833 it comes
   AFTER the two tables, when the teacher presses Share there, because only
   then does it know what goes, and since #834 it is a small sheet of
   labelled rows rather than a paragraph (`warningSheet`): one sentence,
   then what search engines and AI crawlers are asked, how many documents
   go and are held back, how many answer keys go (only when one does), and
   how to require a password. Cancel goes back to the tables.
7. **Change Password saves, then asks** (#833, `changePasswordCases`).
   `--change-password --password-only` saves the new password and shares
   nothing; `share_plan.py --new-password-waiting` sets `newPasswordWaiting`
   in the marker of a year with an address, then the launcher saves the
   password in the Keychain (last, so a Cancel before then puts everything
   back: `stopPutsBack.otherPlanWork`, #1153), and the app's dialog offers
   Share Again (the default, through the tables) or Later. The marker keeps
   the flag through every share that does not PROVE the address, so the bar's
   line survives a relaunch, a failed share and a declined one. Until #833
   the fact was a tooltip and Change Password shared at once.
8. **The verb is Share** (Russell, 2026-11-13, `theVerbIsShare`): Share Unit
   Plans, Share Again, Stop Sharing. Deploy is for class websites; a test
   reads every sentence in the share's words for "deploy" and "publish".
9. **Fail closed**, set through the API and read back, with no flood test.
   The weaker sentence (`words.floodOpen`) is shown only when the setting
   could not be made.

### The shape: deploy.sh → share_plan.py → wrangler

`deploy.sh <CODE> --plans` takes `--plans` in the section number's place. It
reuses the reference-course refusal, the Cloudflare token and account code and
the website builder unchanged, and skips everything about a section: the
course's saved destinations (#668), the rebuild checks (#746, #768), the
build-output link, the built-site preflight and the folder deploy. It then
runs `scripts/share_plan.py` inside the website builder, which imports
`deploy.py` for its Cloudflare calls and surname question and
`scripts/unit_plan_site.py` for everything that needs no network (check,
stage, the worker, names). `deploy.py` itself is not changed: its `main()` is
pinned by a test and its `--section` is required, and the plans path shares
none of its section logic.

A share, in order: refuse a reference course; `check()` the planning folder
(`checkKinds`, each a rule the skill already asks an assistant to keep);
read the year's marker and decide the mode (`modeCases`: `--protect`
protects, `--remove-password` opens, neither keeps what the marker last
asked for); make the year's project, or re-make it under the same name when
Cloudflare says 404; set fail closed and read it back; stage; deploy; prove;
delete every older deployment; write the marker. Stop Sharing deletes the
year's project.

### The worker, on every share (and the edge cache that made it so)

A protected share uploads `_worker.js` (Pages' Advanced mode). It keeps a
fresh 16-byte salt and SHA-256 of the salt and the base64 of
`username:password`, never the password, and answers 401 with a Basic
challenge for every path without the right `Authorization`. Salted SHA-256
rather than a slow hash: the worker's source is readable only inside the
teacher's own Cloudflare account, and the password is one made for
colleagues. PBKDF2 at 100,000 iterations measured 16.1 ms against the free
plan's 10 ms CPU limit; at about 10,000, 2.0 ms, which is the upgrade if that
ever changes. Measured from inside a worker: the static file server answers
`/_worker.js` with 404, not its source.

**An open share carries a worker too, and that was measured, not designed.**
The plan had an open share upload `_headers` and no worker. The first full run
on the teacher's account (2026-11-12) failed one check: after Remove Password,
the answer key colleagues had opened with the password answered **200 to
anyone** at its old address. A probe isolated it: an open share with the key
included, the key fetched, then an open share without it and with no worker:
the key went on answering 200 from Cloudflare's edge (`cf-cache-status: HIT`,
`Cache-Control: public, s-maxage=604800`) at every sample for 90 s, while the
same address with a query string answered 404. So a file a later share leaves
out, an answer key or a deleted page, stays readable at its old address for up
to a week. The worker runs before that cache, so every share now uploads one
that answers ONLY the files the share staged (a list written into it), with
404 for anything else. Measured again with it: the left-out key answered 404
at 0.3 s and at every sample to 37 s, and a changed page was served changed at
once. An open share keeps `_headers` as well, which is what the static files
would carry if the worker were ever passed by. The cost: every request to an
open plan site now counts against the Workers Free plan's 100,000 a day, and
at the limit an open site closes rather than opening (`edgeCache`).

### Fail closed, and what it rests on

On every share, open or protected, `share_plan.py` PATCHes
`deployment_configs.production.fail_open` and `preview.fail_open` to false
and GETs the project; `failClosed` is true only when both read back false.
A new project is created with the same values in its POST. Measured with the
teacher's Pages: Edit token: a new project starts at `true` on both; the PATCH
answers 200 and changes nothing else; the value survives later deploys; a
malformed PATCH answers 400 (8000006) and changes nothing.

**What is inferred, not measured:** that the API's `fail_open` is the
dashboard's Settings > Runtime > Fail open / closed. For it: the name, the
per-environment place, the default of true. Against it: the API reference
describes the field as "Whether to fail open when the deployment config
cannot be applied". The flood itself was ruled out (Russell, 2026-11-12). So
`words.floodClosed` says only what Cloudflare's own routing page says fail
closed does (an error page rather than static files) and when the free limit
resets (midnight UTC). A PATCH or read-back that fails records `failClosed:
false`, the share goes on (Russell, 2026-11-01, refined: the suffix is the
fallback), and the teacher reads `words.floodOpen` beside a protected address.

### Prove it before saying it

Nothing is called shared until the address answers as the share promises
(`proof`): without a password, 401 with a Basic challenge (protected) or 200
(open); with it, 200; a random path that is not shared, 404 with the worker's
`Cache-Control: no-store`; and the project's `canonical_deployment.uses_functions`
true. **Only an answer from THIS share's deployment counts** (implementation
review M1): every share writes a fresh random id into its worker, which sends
it as `X-Plantoir-Share` on every answer, 401, 404 and 200 alike, and the
proof requires it. Without it, a re-share whose new deployment answers
exactly as the old one did (the same password; an open share that now leaves
out a key; a broken new deployment) was proved by the old deployment's
answers in the 0.2 to 2.2 s the main address still serves it: the review's
stand-in passed the proof on two fetches, both from the old deployment.
**All of these are retried together**, every 2 s for up to 60 s, and longer
only for a website Cloudflare has just made (below). The
main address answered the new deployment 0.2 to 2.2 s after wrangler returned,
and the second full run met the case that makes retrying all of them
necessary: after Change Password the OLD deployment also answers 401 without a
password, so only the new password's 200 tells the two apart, and a proof that
stopped at the first wrong answer refused a share that was fine. A share that
is not proved in that time is put back exactly as it was before it began (ruling
204, #992): the copy that was live is rolled back to, the older copy never
having been deleted, or a first share's project goes. The share says
`words.addressNotChecked`, why and then what to do, in three short paragraphs
(ruling 274.4, #1212): `put_back_what_was_not_proved` prints a line each, and
an app knows it by the first and shows all three. The Planning tab says
`words.putBackAfterStopping` until the next share, and the trail keeps why.
Rejected: deleting the older copy and asking for a Share Again, which
left nothing that worked. `refusals.notProtectedYet` in words is now only for
a share that was proved and whose older copies were then not all seen closed.

**A website just made is waited for longer** (`proof.aNewWebsite`, #1212). A
first open share was put back once (2026-12-27) because its new address did
not give the share's answers in 60 s, though Cloudflare's own record already
showed the copy as the live one; the next run passed with nothing changed.
Cloudflare sends no word when an address starts to answer, so the address
itself is asked: while it gives no answer of its own (silence, no such name, a
refused handshake, a 5xx, or a 404 without `X-Plantoir-Share`) the proof goes
on, every 2 s, until the project is 150 s old by Cloudflare's `created_on`,
the age `watchedAddresses.aNewProject` already waits for. Any other answer
ends it once the 60 s are up, and a website already that old gets the 60 s
alone. A question to Cloudflare's API that fails is waited out in the same
way. The cause is inferred: the log of that run does not say what the address
answered, and the 150 s is the age measured for a new project's copies, not
for its main address. A proof that fails now prints what its last look met
(`PLANTOIR_PLAN_PROOF: ICS3U page noAnswer 150s`), for the log alone: every
`PLANTOIR_` line is kept out of the teacher's console. Rejected: a longer wait for every share, which would keep a teacher
waiting for nothing whenever something else answers.

**Its name is asked for before its address is opened**
(`proof.aNewWebsite.theNameFirst`, #1245). First shares went on failing now and
then with `nameNotFound` at the end of the whole wait. The Mac's own record of
its name lookups (2027-01-01) shows why: the first look met a name without an
address, that answer came with leave to remember it for 1800 s, and the other 92
looks were answered from that memory. (How soon the address was there is not
known, because nobody was asked again.) The lookup passes from the container through Colima to the Mac, so it is
the Mac that remembers; Windows, where the script runs without a container,
looks names up through its own memory too (not measured). So for a website that
young `prove` first asks Cloudflare's own name servers, directly, every 2 s
(`what_cloudflare_says_of_the_name`), and opens the address once they have the
name. Where they cannot be asked (a network that lets no such question out) the
address is opened all the same: at once where the question is refused, and
after about 8 s, once, where it is silently dropped. "No address" is believed
only from an answer marked authoritative, which Cloudflare's own servers give
and a network answering in their place does not. The last look of the wait is always a
real one, so the name servers can never fail a good share. The log says what
they said: `PLANTOIR_PLAN_NAME: published 4s`. Rejected: a longer wait, because
what is remembered outlasts it; and a fixed pause before the first look.

### Older deployments are deleted

Every deploy is also a deployment with an address of its own,
`https://<hash>.<project>.pages.dev`. Measured (S3): after an open share was
re-shared protected, the old open deployment's own address still served the
list of plans and a PDF with 200 and no password, while the main address
answered 401. So after the proof every deployment but the canonical one is
deleted (`DELETE …/deployments/{id}?force=true`); the old address answered 404
within 10 s (S4), so there is a window of seconds. The active deployment
cannot be deleted (400, 8000034). A delete that fails: the share stands, the
teacher reads `refusals.oldCopyStillThere`, the marker keeps `oldCopies`, and
the next share tries again. A new project's deployment addresses fail the TLS
handshake for their first 120 to 135 s (the project's own certificate is
issued after creation), so a check that an old address is closed must use a
project at least three minutes old, or it passes for the wrong reason.

### A missing path, names and addresses

With no top-level `404.html`, Pages serves `index.html` with 200 for ANY path
(its single-page-app rule), so staging always writes one saying
`words.notSharedHere`, with the noindex meta. Staging is by allowlist
(`.html .css .woff2 .pdf .png .jpg .jpeg .svg .txt`), never a hidden file, a
link, or a folder a backup leaves out, and the plan's own `assets/` is
replaced by the app's (the skill's template), into a temporary folder inside
the website builder that is never backed up and needs no link.

A project is named `<code>-plans-<year label>-<surname>-<suffix>`, at most
58 characters (Cloudflare refused 59, a capital and an underscore with code
8000003). The suffix is eight letters and digits and is never cut: the
surname is shortened first, then dropped, then the code (`names.cases`);
`sanitize_pages_name` alone would cut the end, which is the suffix. A name
taken in the account (409) gets a new suffix, at most three tries. The address
is always read from the project's `subdomain`, never built from the name,
because Cloudflare may add characters to a name taken elsewhere. The
`subdomain` did not change across open, protected, a new password and open
again.

### The username and password

Kept in the macOS Keychain, service `containerized-quartz-unit-plan`, account
`<folder id>/<CODE>`, secret `username:password`: one per course across
school years, so a colleague keeps one password, and a new password applies
to this year's site once it is shared again. Asked by `deploy.sh` in the
console (both with `IFS= read -rsp`, so neither is echoed into the console
the teacher is reading and the password is kept exactly as typed, spaces at
either end included) only when there is none or
`--change-password` is given, and refused under `--non-interactive`; the app
turns the two prompts into its own requests (`credentialPrompts`,
`unitPlanUsername`, `unitPlanPassword`). Handed to the website builder through
a pipe into a fresh file for each share, `cred` inside a folder `mktemp -d
/tmp/plan_cred.XXXXXX` made under `umask 077` (0600 in 0700), whose NAME is
passed as `--credential-file`; `share_plan.py` reads it once, deletes the file
and the folder at once and again on every way out, even when the upload fails.
The first version used one fixed `/tmp/plan_cred`, and one website builder
serves a whole working folder, so two courses shared at once could read each
other's password (review M4); `test_deploy_sh_plans.py` now shares two at
once. The credential is read first in `main()`, and a SIGTERM or SIGHUP that
reaches it leaves through the same clean-up as ^C (one sent to `deploy.sh`
alone does not reach it: measured 2026-12-23, #992, so after every stop the
app runs `deploy.sh <CODE> --plans --put-back`, which ends what is left of the
share and puts the address, the password protection and the marker back as they
were, or finishes a share already past its point of no return:
`unitPlanning.share.stopPutsBack`. On Windows the list of processes is the
whole computer's, so it ends only what runs this working folder's own
`share_plan.py`, what that started, and what names the share's own staged
folder, each checked against its start time as it is ended; when Windows does
not give the list, nothing is ended and nothing is put back until a later
try); a share killed outright
leaves its folder, which the next share removes (only a folder named
`plan_cred.` and six letters or digits, older than ten minutes). The app's
password sheet sends a plan's password exactly as typed, as the command line
does. Never in argv beyond the Keychain store's instant (as the tokens' are),
an environment variable, the trail, the console, the marker or a fixture. Only
`--remove-password` deletes the item, after the share succeeded; Stop Sharing
deletes it when no school year of the course is still shared.

### The marker, and a share that stops part way

`courses/<CODE>/.cloudflare_sites/plans-<year>.json` (`markerFile`), mode
600, written with the name and subdomain as soon as the project exists, so a
crash never leaves a project the next share cannot find. **It never says more
than the site does** (implementation review H1). The first version wrote the
marker only after the proof and the deletes, so a Cancel in that minute left
the previous marker: measured with the stand-in, Remove Password cancelled
during its proof left the bar saying "Shared with a username and password."
over a site answering 200 to anyone, and a first open share cancelled there
left the bar saying not shared, with no Stop Sharing, over a public site. Now
it is written before the upload with `state: sending`, the address, `protected:
false`, and the answer keys counted as in when this share or the last one
carried them, and `answerKeysLeftOut` 0 in that case, so the bar never says
keys were left out while the address may still serve one (fix review M1);
after the proof with the older copies counted, and their own addresses in
`notSeenClosed`, before the deletes (`state: shared` for a share without a
password, still `sending` for one with, #1087); and before a Stop Sharing with
`state: stopping`. A share stopped before its point of no return is then put
back exactly as it was before it began, and one stopped after it is finished
(`stopPutsBack`, #992): beside the marker, `plans-<year>.before` holds what the
putting back needs, and while it says `sending` the bar shows
`words.notPutBackTitle` whatever the marker says. What could not be put back at
once is tried again as the working folder next opens and every three minutes
(`stopPutsBack.laterTries`, the app's `PlanShareLaterTries`). Otherwise the bar reads
`sending` as "may be open" (`words.lastShareUnfinished`, with
Share Again and Stop Sharing) and `stopping` as the `words.stopUnconfirmed…`
banner with Try Again (#1087), and
shows `refusals.oldCopyStillThere` while `oldCopies` is above 0 (M2). Every
point a share can stop at is a case (`interruptionCases`, 11, run by
`test_share_plan.py`; `barCases`, 19, by `PlanSharingTests`); seven of the first eight
failed on the first version, and the eighth (stopped after the project was
made, nothing sent) was already right. No account id and no project id: every call is by name. A reference
copy of the course renames every year's marker aside
(`plans-<year>.previous-<moment>.json`), as `releaseSite` does a section's,
and nothing reads a name of that shape. A `plans-<year>.before` or
`.before-kept` is the live course's alone and is not in the copy
(`stopPutsBack.beforeFile.inAReferenceCopy`), and no later try runs for a
reference course, one copied before that rule included
(`laterTries.referenceCourses`, #1181).

### Stop Sharing

`DELETE …/pages/projects/{name}`, measured on a project holding 2 deployments:
200 with nothing deleted first. The address answered 530 or 522 within 5 s,
stopped resolving after about 100 s, and never answered 200 again in 3
minutes. So Stop Sharing says stopped only on an answer that PROVES the site is gone
(`stopCases`): 522 or 530, or the name no longer resolving while Cloudflare's
API still answers, fetched every 2 s: three such answers in a row from every
copy's own address, and a longer watch of the main one (#1087, below). A 404 from the delete proves nothing on its own, because the
token or `--account` may now reach another account while the site in the
first is still up (review M5); and no answer at all, a school filter's 403, a
5xx or a 404 from the address prove nothing either (fix review M2: the first
fix read all of those as stopped, and deploy.sh then deleted the saved
password). Not proven at 90 s:
`words.stopUnconfirmedTitle` and the two sentences after it (the first of them
`stopNotCheckedMessage` when no address was seen open), the marker kept as
`stopping`, the bar's banner with Try Again (which stops again without asking a
second time), and the saved username and password kept. A deleted project's `*.pages.dev` name could later be taken by
another account, so an old link could one day show somebody else's site; the
suffix makes that a matter of chance, not of guessing (not measured: it needs
a second account).

### An address that is slow to close (#1087)

On 2026-12-17, while Cloudflare reported degraded performance for Workers, the
deploy check saw two things said too soon: a password was on while the open
copy's own address still answered 200 to a visitor with none, and Stop Sharing
had stopped while the main address still answered (it closed within 30 s). One
"gone" answer comes from one of Cloudflare's servers, and a delete it has
accepted takes a while to reach the rest. So a copy's own address needs three
agreeing answers in a row, 2 s apart.

**The main address needs longer, by a measurement** (2026-12-23, real service,
#992): after a roll-back it gave the version before, already deleted, now and
then for up to about 36 s, with up to 24 s of good answers between, in one run
of four. So it is watched for at least 60 s, the last 30 s all closed (an
unknown answer starts them again), and given up on at 90 s
(`watchedAddresses.mainAddress`). A bare minute is not enough: a bad answer at
58 s would be called closed 6 s later. Every Stop Sharing takes at least a
minute for this, and so does a password added to plans that were open; a first
share, and new plans behind a password that was already on, do not. A copy's
own address was measured again on 2026-12-26 (12 runs): open for up to 17 s
after its delete, and open again after up to 7 s of closed answers. The
shorter rule is kept for a copy because it is only ever used beside the main
address's minute, where it gave no wrong answer.

A new project's copies fail the secure handshake for 120 to 135 s, which is
unknown and never closed. While that is all that is missing, the wait runs on
until the project is 150 s old, by the `created_on` Cloudflare gives.

**The rule that decides every case: "could not check" is never "gone".** What
each answer means is `watchedAddresses`: closed, open, or unknown, and unknown
(no answer, a timeout, a 403, a 5xx) starts that address's count again. A name
that does not resolve counts only while Cloudflare's API answers about the
project in the same turn, because some systems say "no such name" when they
are offline; "try again" from the resolver is always unknown.

A protected share looks, as a visitor with no password, at its main address and
at every address in the marker's `notSeenClosed`: each older copy's own address
(`url` in Cloudflare's list), written there BEFORE its delete, because
Cloudflare then lists it no longer. Every share and every Stop Sharing carries
that list on, a share without a password included (it looks for about 4 s, to
take off the closed ones, so the list does not grow), and only three closed
answers take an address off it, so neither a Cancel nor a silent network can
lose a copy. Until all are closed the marker says `sending` and not protected.
At the end of the wait: an address last seen open is named in `stillOpen`,
the refusal key is `stillOpenWithoutPassword`, and the bar shows the
`words.stillOpen…` banner, whose Try Again is Share Again; with none seen open
it is `notProtectedYet`, and the bar's "did not finish". A copy Cloudflare
refuses to delete is looked at like the rest, so a password is called on beside
one only when that copy asks for it too. An earlier school year is never shared
again, so its banner names Stop Sharing and no Try Again.

While Plantoir is open it looks at those addresses again every three minutes, and
once as a folder opens (`lookAgain`, ruling 187): a look only, by the app itself,
which takes the banner away when all are closed. `provedProtected` beside
`stillOpen` says the share itself was proved and every copy was listed, so the
plans may then be called protected; without it the bar goes to "did not finish".

Stop Sharing asks for every copy's own address before it deletes anything; when
Cloudflare will not list them it deletes nothing and says it failed.

**A copy of a deleted project gives no HTTP answer at all** (seen once by
`verify-deploy.sh`, 2026-12-24): its own address went from 200 to nothing about
7 s after Stop Sharing began and stayed so. Read as "unknown", that left the one
200 seen before it standing, so every Stop Sharing could end in "the address
still opens". When stopping, a copy whose server refuses the secure handshake
(the TLS alert `handshake_failure`: the project's certificate is gone) is
therefore closed, but only while Cloudflare's API answers 404 about the project
(its record still there is not enough) and once the project is 150 s old,
because a new project's copies refuse in the same way before they open. Stop
Sharing writes when the project was made in the marker (`createdOn`) before the
delete, for its Try Again and the app's own look; when Cloudflare gives no date
that can be read it writes the moment the stop began, so an unknown age is
never old enough.

Seen in a second run the same day: `share_plan.py`, which accepts only that
alert, accepted the copy. The check's watch files (`plans-stop*-watch.txt`)
record curl's own code: 6 is no such name, and 35 is any secure connection that
failed (a reset and a cut connection too), so 35 alone does not prove a refused
handshake. In that run the main address gave the plans again at 18 s and 33 s,
one look each, so `verify-deploy.sh` goes on watching every address for 60 s
after "stopped" (`plans-stop*-after-watch.txt`) and fails if one answers with
the plans.

**Not measured** (it needs a real account and Russell's leave; ten runs or more
of each, the main address and the copy's own asked twice a second for three
minutes, noting the last 200 without a password and the longest good gap before
it): an open share, then a protected one, then the delete of the open copy; the
delete of a whole project, and what the copy's own address answers then; the
same delete within two minutes of a first share. A made-up name under a project
that never existed does not resolve (2026-12-23).

Not measured: a slow day itself. The rules were tested against a stand-in
Cloudflare (`StillOpenTests`, `VerifiedStopTests`); the real deploy check runs
them on an ordinary day.

### Measured timings (2026-11-12, the teacher's free account, wrangler 4.156.0)

| Step | Seconds |
|---|---|
| A first share (create, fail closed, deploy, proof) | 8.4 to 14.4, plus the website builder's start |
| A re-share | 4.9 to 11.3 |
| The address answering the new deployment after wrangler returned | 0.2 to 2.2 |
| A new project's deployment-address certificate | about 130 to 135 |
| Stop Sharing to 530 | under 5 |

### Rejected

The list is `unitPlanning.share.rejected`. The ones most likely to be
proposed again: an open share with no worker (measured above: the edge cache
serves what it left out); the suffix only on open sites; leaving old
deployments up; a share without `--protect` dropping the password;
`functions/_middleware.js` (wrangler takes `functions/` from the folder it
runs in, not the one it uploads); Cloudflare Access (dashboard set-up, an
email PIN, not makeable with the teacher's token); a share tool for the
assistant (it would move the tool surface, and sharing is the teacher's act).

## GitHub Pages (#669)

`--target github`. The rules, every sentence and the measured limits are in
`contracts/shared-rules.json` → `githubPages`; `scripts/github_pages.py` is
everything Plantoir says to GitHub, `deploy.py` decides when, and
`scripts/test_github_pages.py` runs it all against a GitHub made up in the
test. Rulings: 2026-11-13 and 303 of 2026-12-28 (page thirty-nine).

**One deploy.** The section's repository is the one in
`.github_sites/section<N>.json`, or a new one, recorded the moment it is made.
The site is built for `<account>.github.io/<repository>`, the version GitHub
shows is kept if the app asked, one commit with no parent takes the place of
the branch `site`, Pages is turned on from that branch if it is not, and the
deploy ends when the website itself gives out the new version.

**Why the push is written in Python.** The Windows app carries no git, and the
image's git would have been a second body to prove. It is one kind of push: a
header, each object compressed by itself, a checksum. The line that moves the
branch names the version it replaces, so GitHub refuses it when another
computer has deployed since. A file GitHub's present version already holds is
not sent again. `test_git_itself_reads_the_pack` has the real git check one.
Rejected: GitHub's contents API (one request a file, and a rate limit), its
git-data API (the same), and a workflow (a file in the teacher's repository and
a second permission).

**One fresh copy** means visitors to the repository find no history of taken
down pages. It is not a promise of erasure: GitHub says a replaced commit stays
reachable to somebody who has its number, which is why the teacher is told that
a page hidden later may still be found.

**A file added by hand on GitHub** to the section's own repository goes at the
next deploy, as everything there does. The deploy is an ordinary one: what it
replaces is kept, the added file with it, and Undo sends it back. The
kept version is given a version file of its own: the one on GitHub still names
the deploy before the change, and an Undo waited twelve minutes for a name that
never came (seen live on 2026-12-28, then mended).

**What can fail after the push.** Turning the website on is asked before the
push whenever a version is already there, so a refusal then has changed
nothing. Only a first deploy asks after it, and says `sentButNotUp`: the files
are on GitHub and the website is not up. A token refused during the wait does
not end it, because the website itself is what is asked.

**The token goes to GitHub's own hosts it was meant for and no further.** The
archive of an earlier version is handed on to a download host of GitHub's; the
token is left off a request that leads to another host. The website build a
deploy starts is given no token at all, Netlify's and Cloudflare's included: it
runs Quartz and its packages, and nothing in it reads one.

**Never a repository Plantoir did not make.** Two things are asked before
anything is changed: that the token's account is the record's `owner`, and that
the repository still has the number GitHub gave it when it was made. A name
that is taken is asked about, where a Cloudflare project of the same name is
gone on with: `repositoryNameConflict`, Netlify's question for a taken name, with the
next one (`-2`, `-3`) filled in (ruling 304.7; `githubPages.nameTaken`). The
next name is never taken without an answer, so a deploy with nobody there stops
with exit 3. Rejected by the owner: going on under the next name, as the Finder
does, and stopping with a message. No sentence about a taken name says to
delete or rename that repository, which may hold the teacher's work. Plantoir deletes a
repository in one place only: Delete Website, chosen by the teacher after Edit
▸ Undo of Roll Over, as for the other two services; the question there has one
more paragraph for GitHub (`undoRollOverNewWebsiteAlsoDeleted`, ruling 304.8),
which ends by saying the pages may stay visible for up to 10 minutes (313.15).
When that deletion fails, GitHub's alert has a text of its own that names the
repository to delete (`undoRollOverNewWebsiteNotDeletedMessageOnGitHub`, 313.14);
Netlify and Cloudflare share theirs.

**What a failure says** is three lines: what went wrong, the likely cause, what
to do (ruling 304.5). It says "this computer"; each app puts in "This Mac" or
"This PC" where the owner's drawing has it. The words are
the owner's, letter for letter, curly apostrophes included (rulings 304.5, 313.12
and 313.13). Each app finds a failure by a part of its first line, so a changed
mark there is a changed marker in `FailureExplainer.swift` and
`GitHubPagesFailures.cs`; their contract tests fail until it is.

**The token's end date** is the next 31 July at least 60 days away, or 366 days
if that comes first. One made from 2 June to the end of June therefore ends the
next June, before the last classes, so the first step then says "with an end
date next June" (ruling 304.6). It goes by the end date, not by the month the
token is made in: one made on 1 June ends on 31 July.

**Links typed from the top.** The website is under a folder of its address. The
build handles that by itself when given the address (page links, search,
sitemap, feed, sharing picture and the 404 page were all right when measured),
except a link a teacher typed as `/Curriculum/…`; the example course's footer
has one on every page. Those are moved as the files are sent, and only in what
is sent, so a folder or another service in the same deploy gets the build's own
bytes. Rejected: moving them in the build, which would break the other
destinations of a course that has several.

**What the host does not do.** It obeys no `_headers`, so a page is never
isolated and programs that read input use the box above Run (ruled
2026-11-13); the policy that keeps Netlify's badge off is not needed, as GitHub
adds nothing. `_headers` and `_redirects` are not sent. Without an empty
`.nojekyll`, every name starting with `_` or `.` is a 404.

**Undo Deploy.** A replaced version is not kept on GitHub, so it is kept on the
teacher's computer (`--keep-replaced-in`): the list of its files, and the bytes
of those the new version lacks. `--put-back-version` sends it again. A version
is made of nothing but its files, its moment and fixed words, so sent again it
has the same number, and "the website still shows what this deploy put there"
is asked as for the other services. In `deploy.sh` that folder must be inside
`courses/`, which is all the website builder can see.

**Measured on 2026-12-28**, on a test account and this Mac, from the start of
the push to the new version being served: 30 to 58 seconds for a deploy (nine),
31 to 44 seconds for an Undo or a Redo (five; some counted from the start of the
whole run). A 101 MB file has the whole push
refused; a 33 MB file is served whole. A browser that already had a page open
kept its old version for 601 seconds, which is the 10-minute line. **Only
read, not measured:** the 1 GB limit, 10 builds an hour, 100 GB a month, and
that GitHub ends its own work after 10 minutes, which the 12-minute wait rests
on. **Not yet done by a person:** opening the token link and making a token
from it.

**Before a release** a real deploy there is judged by `verify-deploy.sh` and
`verify-deploy.ps1`, as the other two services' are: see "GitHub Pages (#669,
ruling 318.5)" under the rendered check.

## A folder on this PC (`--to-folder`)

Chosen with `deploy_target: "local_folder"` plus `deploy_folder_path`. This
one never reaches the container: the launcher mirrors the already-built
`folder-site/` folder (below) into `<chosen folder>/section<N>` on the host, copying only
what changed and propagating deletions.

**Never reaching the container is the thing to remember about this
destination.** Everything `deploy.py` does for the other two — most importantly
[refusing to publish a preview build](#automatic-production-rebuilds-live-reload-detection)
— simply does not happen here, and each such guard has to be repeated in
`deploy.sh` and `deploy.ps1` or it does not exist for this path. That is not
hypothetical: the preview-build refusal was missing here for as long as the
destination has existed, and the "an earlier version built this site" check
(#746) had to be written into both launchers for the same reason — on Windows
in 1.9.3 (#749), where `deploy.ps1` asks the shared Python and folds both
rebuild reasons into one rebuild. It exists for teachers whose board or
university already gives them web space — they upload the folder however they
normally do (SFTP, a network share, a sync client), and no third-party
account is involved at all.

Because the copy is host-side, this path prints `PUBLISHED_FOLDER=<path>`
rather than a live URL, and the apps show a "deployed to a folder"
panel with a reveal-in-file-manager button instead of a link, and a note
that pages opened straight from disk won't work, since the site expects
to be served over HTTP. Since #850 (mac) the panel also offers **Open in
Browser**: the app serves the folder itself on `127.0.0.1`, so every link
and feature works, and Section ▸ Open in Browser opens it whenever no
preview is showing. Nothing is written into the folder for it and the
deploy is unchanged; the folder is read at each request, so a later deploy
shows on reload. This shows the site as Plantoir serves it, which is not a
promise about the host the folder is uploaded to (next heading). The design, the measurements and what
was rejected are in `documentation/09-mac-app.md` → "A deployed folder
opened in the browser (#850)"; the rules are `shared-rules.json` →
`deployedFolderInBrowser`.

### A folder deploy's links name real files (#849)

Quartz writes a page as `X.html` and every link to it as `X`. Netlify,
Cloudflare Pages, GitHub Pages and the preview add the `.html`; a plain web
host does not. Measured 2027-01-01 on the example course (300 pages, 7,839
links): 4,193 links answered 404 on nginx as installed, on Apache with
MultiViews off, on a bucket website (a local stand-in) and on Python's
`http.server`. Russell's ruling 355: links that work on any host, and no
`.html` in an address where that can be had.

So every build for deploying also leaves `folder-site/` beside `public/`, and
the launchers copy that. In it `X.html` is `X/index.html` and a link to it is
`X/`. All four hosts serve that with no settings: every link answered, and the
address without its slash is redirected. The rule and its cases are
`shared-rules.json` → `folderPageAddresses`; the one implementation is
`scripts/folder_site.py`.

- **Made by the build, not the launcher**, because the Mac's folder deploy runs
  on the host, which is promised no Python. `build_site._check_mirror_and_mark`
  makes it after `public/` is mirrored and before the build is marked finished.
- **`.folder-site-build-id` is written last** and holds the `.build-id` it was
  made from. A launcher copies the folder only when the two agree
  (`folder_site_is_this_builds`, `Test-FolderSiteIsThisBuilds`); otherwise it
  builds first, with the words for a site an earlier Plantoir built. Those words
  are not always the reason (a preview that never finished, a folder form that
  could not be made); what is done, a build, is right each time.
- **`public/` is never written**, so the other destinations and the preview have
  the bytes they had. A file that does not change is a hard link to its twin in
  `public/`, so the second form costs the pages and the script: 0.9 s and
  11.4 MB for the example course's 15.3 MB site. The gate asks that the links
  hold through the container's shared folder. Made on every build for deploying,
  whatever the destination: a folder added later, or typed after `--to-folder`,
  then needs no build of its own.
- **Only named `data-` attributes and JSON keys are addresses**
  (`addressesInData`). The rest may be a teacher's words: a quiz whose right
  answer is `..` must still mark `..` right. The check over the built site
  fails when any other value moved, and when one not named leads into `static/`.
- **A page's own styles hold addresses too** (#1276, `addressesInStyles`). A page
  that hands out its own PDF (`print_pdf`) declares its paper typefaces in a
  `<style>` of its own, and a teacher may write `style="...url(...)"`. Each
  `url(...)` that names a file of the site is written again. Without it such a
  page printed in another typeface, with no word said.
- **The site's scripts make addresses too** (sidebar, search and its previews,
  My Progress, and the site's root for quizzes, tasks, runnable code, KaTeX,
  diagrams and drawings). The folder's copy of `postscript.js` is edited. An
  edit that finds a root worked out in a shape it does not know raises
  `ScriptsHaveChangedShape` and the build fails, so an update of Quartz cannot
  quietly bring the 404s back.
- **`data-slug` does not change**, so what a student's browser has kept (ticks,
  answers) is found under the same name.
- **Pages that keep `X.html`**: one whose folder is taken (`X/index.html` or a
  file `X` exists) or whose name ends with a dot. Their links say `X.html`.

Rejected: *links that say `.html`* (works on the same hosts, and shows the
ending); *`<base href>`* (breaks links to a heading on the same page); *a
settings file for the host* (`.htaccess`, `web.config`: each host reads its own
or none); *changing `data-slug`* (it is the page's identity); *a second Quartz
build* (time).

Checked by `scripts/test_folder_site.py`, by the same file with `--site` over
the gate's built site, and by `crawl_deployed_folder.py --plain-server` over a
folder deploy.sh made.

### A relative folder, and a copy that did not finish

GitHub issue [#227](https://github.com/russellgordon/plantoir/issues/227),
2026-09-25. Two holes, both of which ended in "Published" over a folder that
was empty, stale, or somewhere else entirely.

**The path rule, on both platforms:** the app refuses any partial path; a
launcher given one on a command line takes a plain relative name from the
working folder. That INCLUDES `..` — `..\..\x` (or `../../x`) publishes
OUTSIDE the working folder, on purpose and the same on both: a teacher may
already publish to any absolute folder they choose, so escaping the working
folder is not a new power, and refusing `..` on one platform alone would be
the drift this rule exists to prevent. Windows' `deploy.ps1`
(`Resolve-PublishFolder`, since bundle 4) additionally REFUSES a
drive-relative (`C:foo`) or root-relative (`\out`) path, which .NET would
otherwise resolve against the process's directory; the mac has no such
shapes.

**A relative `--to-folder` was handed to rsync as it was typed, and rsync reads
a colon before the first `/` as a REMOTE computer.** Measured on macOS 26.6 with
`/usr/bin/rsync` (openrsync, protocol 29), from a copy of `deploy.sh` in a
scratch working folder called `Comm Tech 26:27`:

| `--to-folder` | Before: exit, pages that landed, what it said |
|---|---|
| `out 26:27` | 0, **0** — "hostname contains invalid characters", then `✅ Published: 0 file(s)` and a RELATIVE `PUBLISHED_FOLDER=` |
| `a:b` | 0, **0** — rsync ran `ssh a` |
| `localhost:site` | 0, **0** — rsync **opened an ssh connection to this Mac**, refused only because Remote Login was off |
| `-x` | 1 — `mkdir -p` read it as an option |
| `sub/a:b`, `./a:b`, a full path with a colon | 0, all — a colon after the first `/` is local |

**The ssh finding is the reason this is more than a cosmetic bug.** With Remote
Login on, or with a real computer's name before the colon, the site would have
been copied to ANOTHER MACHINE using the teacher's own ssh keys, while the
launcher named a local folder as the place it went. "Publishes somewhere else,
or nowhere, and says Published" is the shape of it.

**What the launcher does now.** A relative `--to-folder` is taken from the
working folder — which it always was, implicitly, because `deploy.sh` begins
`cd "$(dirname "$0")"` — and is made a full path (`$(pwd)/<path>`) before
anything reads it. A path starting with `/` cannot be read as a host or as an
option, and `PUBLISHED_FOLDER=` is then a path the app can open (a relative one
would be opened against the APP's current folder, which is `/`). A working
folder whose own name has a colon is fine: the result still starts with `/`.

**And it reads rsync's own exit status.** It used to pipe rsync into
`grep -c … || true`, which threw the status away. Now any non-zero status —
including **23 and 24, a copy that finished only in part** — exits 1 with a
cross line and no `PUBLISHED_FOLDER=`, so the app's "deployed to a
folder" panel never appears. A partial copy is a failure on purpose (director's
ruling): measured with a stale folder `--delete` could not remove, the new pages
landed, the page the teacher had taken down stayed, and the launcher said
`Published: 2` (the line has said `Deployed:` since v1.4.4, #443). The cross line is matched by the app and replaced with
`FailureExplainer.folderCopyDidNotFinish` (`app-rules.json` →
`failureExplanations`), because "copy error 23" means nothing to a teacher.

**Not measured, and worth knowing before a report arrives:** a network share
(SMB — a school web server's share is a plausible destination) and a folder in
iCloud Drive. rsync's exit 23 also covers attributes it could not SET, which
is typical on SMB and possible on iCloud's evicted files; if a teacher reports
"it always fails to my network drive", that is the first thing to look at. An
exFAT and an MS-DOS disk image were measured (plan review, 2026-09-25): exit 0
on a first and a second publish, so a USB stick is not a false failure. (On
those every file is counted as "updated" on every publish, because the count
includes permission-only lines — cosmetic, and left alone.)

**The app refuses a partial path outright.** `CourseConfiguration.
deployFolderProblem` now answers `deployFolderIsNotAFullLocation` for anything
not starting with `/`, BEFORE it looks for the folder: the app's own current
folder is `/`, so `Users/Shared` used to pass the check and then be published
into `<working folder>/Users/Shared`. `Choose…` always yields a full path, so
only one typed into an older Plantoir reaches this (#986: no field takes one
now). Every caller goes through the one function —
the settings form and the wizard, every leg of a multi-destination deploy, and a scheduled deploy — so a course that already
SAVED a partial path is refused at Deploy rather than published somewhere
else; no migration. `DeployCommand.arguments` also hands the launcher the
path TRIMMED, the same way the check trims it: the settings form saves what was
typed, and `" /Users/x/Sites"` was a relative path to the launcher.

**Rejected:**

- **Prefixing `./`.** Fixes rsync's reading, but `PUBLISHED_FOLDER=` stays
  relative and the app would reveal the wrong folder.
- **`--` or `--protect-args`.** `--` stops OPTION parsing, not HOST parsing;
  openrsync's `-s` support was not measured.
- **Refusing a relative path in the launcher.** Breaks command-line users who
  rely on the working-folder meaning `deploy.sh` has always had.
- **Counting copied files instead of reading the status.** Exit 23 still
  copies files, so the count is non-zero while the stale page stays.

Pinned by `scripts/test_deploy_folder_target.py` (the real launcher, from a
working folder named with a colon, against `shared-rules.json` →
`folderPublishTarget`), by verify.sh's colon-folder step, which now also
publishes to `out 26:27`, and by the `configurationRules.deployFolder`,
`deployArguments` and `failureExplanations` contract cases. **Windows** has no
colon hole — robocopy has no remote syntax and NTFS forbids `:` in a name —
and already fails on robocopy ≥ 8; it does have the relative half, owed in the
`windows` issue drafted from #227.

## Publishing while a preview is running — the race, and the harness that found it

Two defects on 2026-09-05, both in the publish path, both invisible to every
test that does not publish and then LOOK at what came out.

**The race, which is the one that matters.** Killing the preview LAUNCHER does
not stop the preview. On the mac the Python and the node server both live
inside the container, and `_start_public_sync_watcher` keeps mirroring the
SERVE build to the host every second — so a build for publishing lands and the
preview overwrites it within a second, and what gets published is the preview,
live-reload client and all. `kill_existing_quartz` was only ever called from
the SERVE branch, so `--build-only` never stopped anything.

`build_site.py`'s `--build-only` now stops the preview serving THIS SECTION
before building, matched by the section's own build directory.
**That is shared Python and both platforms inherit it.**

**It was written by PORT first, and that was wrong — do not go back to it.**
`kill_existing_quartz(port)` looked like the obvious tool and is the right one
for the SERVE path, where the port is known and leased. (Leased in ONE
process: since #835 a serving run also claims its address in the builder
before it builds, and stops in words rather than kill another program's
preview on the same address; `documentation/03-launcher-scripts.md` → "Two at
once in one website builder (#835)".) A build-only run is
never given a port: `preview.sh` defaults it to 8081 and the app's deploy
passes no `--port` at all. So the first version killed whatever was serving on
8081 — the first section to have previewed in that working folder, which is
usually a DIFFERENT section from the one being published. Measured 2026-09-05
by doing it: previewing section 1 and publishing section 2 printed "Killed
existing process on port 8081" and section 1 stopped answering. A scheduled
overnight deploy would have done the same to any preview left running.

What works instead is the section's BUILD DIRECTORY, which is on the serve
process's command line because the launcher runs the Quartz CLI by absolute
path. It identifies exactly one preview and cannot collide with another. One
detail that is easy to miss: match on the directory plus a trailing separator,
or `section1` also matches `section10`.

Two things worth checking per platform rather than assuming:

- **A Windows preview is not in a container**, so an orphaned server is a plain
  Windows process. Check that killing the launcher actually stops the node
  server — on the mac it demonstrably does not, and that is exactly the kind of
  difference that is assumed rather than measured.
- **The matching algorithm exists on both sides — do not write a third copy.**
  `preview.ps1`'s `--stop` block finds this section's processes by COMMAND
  LINE (this paragraph said WORKING DIRECTORY until 2026-09-05, and that was
  simply wrong — `Win32_Process` exposes no working directory) and walks their
  descendants; the descendant walk is the half Windows had and the mac did not.

  The mac could not simply call `preview.sh --stop`, because `build_site.py`
  runs INSIDE the container and `--stop` is a host script — which is why a
  third copy of this rule once existed. **Resolved 2026-09-05: the rule lives
  once**, in `contracts/shared-rules.json` → `stopPreview` and
  `scripts/stop_preview.py`, whose `read_snapshot()` dispatches on the platform
  — `/proc` on Linux and in the container, `Get-CimInstance Win32_Process`
  natively on Windows. See
  [`03-launcher-scripts.md`](03-launcher-scripts.md) → "One rule for stopping
  a section's preview" for the full design and what was rejected.

- **What is and is not exposed.** The Windows APP already stops a
  running preview before deploying (`SectionDetailView.xaml.cs`), exactly as
  the mac's does — so the app is safe on both platforms and always was. The
  hole was the COMMAND LINE, on both.

  **On Windows that hole was open until 2026-09-05, and this page described it
  as open for longer.** `read_proc_snapshot()` reads `/proc` and native Windows
  has none, so it returned an empty list and `stop_preview_serving()` stopped
  nothing. The fix went one level DEEPER than "call `preview.ps1`'s matcher
  from the build-only path" — that route was considered and rejected, because
  `deploy.py` reaches `build_site.py --build-only` directly and never passes
  through the launcher, so a fix living in `preview.ps1` would leave the
  Netlify and Cloudflare route still racing. `read_snapshot()` is a dispatcher
  instead. The watcher that causes the race runs everywhere regardless:
  `_start_public_sync_watcher` is started unconditionally in the SERVE branch,
  so a Windows preview mirrors over a Windows publish exactly as a mac one
  does.

- **The wait is bounded at 30 seconds** (150 × 0.2 s), not the 15 that
  `GUI-IMPROVEMENTS.md` row 392 says — that row predates the change and the log
  is append-only, so this is the current number.

**The other one was a partial fix of mine, and is worth knowing as a shape.**
The first version of the preview guard in `deploy.sh` waited for `index.html`
to lose the live-reload client. Serve mode bakes that client into EVERY page
and the mirror is replaced file by file, so a clean front page can sit in front
of two hundred stale preview pages. Publishing that MIXTURE is worse than
publishing the preview wholesale, because the front page looks fine and nobody
looks further. Wait on the whole tree; `deploy.ps1` already does.

## `verify-deploy.sh` — the publishing harness, and why it is not in the gate

New on 2026-09-05, at the repository root. It publishes to a folder, to Netlify
and to Cloudflare, and runs all three primary+secondary pairings, then **fetches
every published site back and reads it** — the launcher's own output only
proves the launcher is happy with itself.

**First run on the mac: 2026-09-09, 44 passed, 0 failed, 0 skipped** — the run
`RELEASING.md` requires with nothing skipped, and the one issue #129 was really
asking for, since `deploy.sh` had gained `--non-interactive` on a machine that
could not execute it. **Run again the same day, after Windows' issue #130
merged, with the same result** — 44 passed, 0 failed, 0 skipped. That merge
brought the fix for `deploy.sh`'s dead exit-3 pass-through, which is in the
publishing path, so the pre-commit hook asked for it and it was owed rather
than optional. All three destinations published for real and fetched
back (folder 244 files, `ada1o-s1-2026-testing.netlify.app`,
`ada1o-s1-2026-testing.pages.dev`), all three pairings, no live-reload client
on any of them, and the no-front-page case refused and shipped nothing stale.
Nothing about a teacher at a keyboard changed. The Windows counterpart
`verify-deploy.ps1` was run before the merge: 36 passed, 0 failed, 0 skipped.
The two counts differ because the suites are not identical, not because
anything was skipped — count the cases in each script rather than comparing
the numbers.

**It is deliberately NOT part of `verify.sh`.** The gate must be runnable at any
moment, on any machine, without credentials and without touching anything
outside the repository. This needs a Netlify token, a Cloudflare token and an
account ID, it needs the network, and it CREATES REAL SITES. Build the Windows
equivalent the same way — opt-in, run when the publishing path changes — rather
than folding it into whatever else gates a commit.

One thing it does NOT cover, stated so nobody assumes otherwise:
`additional_deploy_targets` is not handled by `deploy.sh` at all — the APP loops
and calls the launcher once per destination. The harness exercises the pairings
by running that same sequence, which tests the launcher half; that the app
produces exactly those argument lists is pinned separately by
`app-rules.json` → `deployArguments`, which both suites run. Between the
two the pairing is covered; neither half covers it alone.

**Page links (#628), `check_page_links`.** On each Netlify and Cloudflare
site (alone and in every pairing) it reads every same-site `<a href>` on the
front page and the borrowed page of runnable code - `<a href>` only, since
that is what a student clicks - resolves each against its page and asks for
it WITHOUT following a redirect. Netlify: every one answers 200 and the page
carries `data-plantoir-paths`; a 301 to the same path in lower case is the
rewrite failing. Three other redirects are Quartz's own link shapes rather
than the rewrite, and are COUNTED as their own classes, not failed: `/index`
→ `/`, `%2C` → `,`, and a file link with a trailing slash. Cloudflare: the
links keep the build's capitals, no marker, every link 200 apart from those
classes, and one control - a mixed-case page link asked for in lower case -
must NOT answer 200 (it prints what Cloudflare does answer, so this file can
record it). A folder publish is checked to carry no marker
(`check_no_marker_folder`).

**Cloudflare's production address, waited for (#665).** `wrangler pages
deploy` returns when Cloudflare has ACCEPTED the upload, not when
`<project>.pages.dev` serves it. Every Cloudflare leg used to be judged the
moment the launcher returned, and at Windows' 1.8.5 cut one leg was judged
against the PREVIOUS deployment: eight checks failed, and two minutes later
all of them passed. Each of the three Cloudflare legs (alone, paired with
Netlify, paired with a folder) now keeps a copy of what it uploaded
(`snapshot_cloudflare_upload`, called the moment the leg returns, because in
the folder pairing the next leg can rebuild the section before production is
judged) and polls production every 5 s, for at most 120 s
(`wait_for_cloudflare_production`), until it serves BOTH the front page and
the borrowed page of runnable code byte for byte as uploaded. A 404 is "not
yet" (a brand-new project's first publish). Not switching is ONE failure
that says so, and the run then judges what production does serve: never a
skip, never an exit — the failure is the information. Each wait's seconds go
into the Result block's measured lines on every run.

The second page is the part Windows' version lacked. The built site carries
nothing unique per build (`build_site.py`'s build id goes to the host output
folder, not into `public/`), so a front page equal to the upload cannot tell
this deployment from the last one whenever only static files or headers
moved — `static/pyodide/*`, `_headers`, KaTeX's files: the class of change
this harness exists to catch, and the shape of the 1.8.5 failure list. So
the borrowed page carries a mark made fresh for every run
(`RUN_MARK`, `plantoir-verify-deploy-run-<UTC time>-<pid>`), and the previous
run's deployment cannot carry it. Within one run the later legs publish the
same bytes as the first, so the leg the wait really protects is a run's
FIRST Cloudflare leg. The snapshot refuses (one failure) a leg whose log does
not name this section's build in `Deploying from local build:` — read with
the `\r` stripped, since the log is a terminal transcript and every line
ends in `\r\n` (measured) — or whose page lacks the mark.

Rejected: *the front page only* (Windows' oracle as it was until #680, which
matched this whole design on Windows, `-SelfTest` included; weak for exactly
the static-files-only change above, and kept as half of this test); *fetching
`<hash>.<project>.pages.dev`* (Windows measured it resolving later than
production on a first publish, and it is not the address a teacher hands
out); *Cloudflare's API* (`canonical_deployment`) — it says what the control
plane decided, not what the edge serves, and the gap between the two IS the
race; *a fixed sleep* (a guessed duration, which is the rule against waiting
out a race); *writing a build id into `public/` from `build_site.py`* — it
would change every teacher's site and the shared Python for a harness's need.

**Measured 2026-10-23** (M4 Pro, home network, `ada1o-s1-2026-testing.pages.dev`):
the run's first Cloudflare leg (the one whose predecessor
was the previous run's deployment) was served by production **6 s** after its
upload returned, to within one 5 s poll — the fetch at 0 s still got the old
deployment, so the race is real on the mac too, not only at Windows' cut.
The two later legs upload the SAME bytes as the first, so their matching at
the first fetch (1 s and 2 s after their uploads) measures nothing about
Cloudflare's switch; only a run's first leg does. That run: **171 passed, 0
failed, 0 skipped**. The one protection for a teacher's own folder is the
Class Websites name: any other real working folder passes the recipe guard
(`preview.sh` and `.toolchain/Dockerfile` present) and is given this
checkout's recipe and a full rebuild, as the script already rewrote
destinations before #665. Windows measured 0–1 s typically and under two minutes at
the 1.8.5 cut; a run that waits 0 s on every leg still justifies the wait,
because the cut proved minutes are possible.

**`./verify-deploy.sh --self-test`** proves the wait offline (and, since #740, #869 and #762, the retries below, and since #597 its judgement of the rendered check per host) in about 2 minutes (75 s before #762 and #597),
with no credentials, no Docker and nothing borrowed from any folder: a stub
server on 127.0.0.1 serves the OLD bytes for the first K requests to a path
and the NEW after (`VERIFY_DEPLOY_CF_POLL=1`, `VERIFY_DEPLOY_CF_WAIT=8`, the
only use of those two overrides). Eight cases: the control (fetched at once,
the old page: the race reproduced), switching after 3 requests, never
switching (exactly one failure, at the cap, and the function returns), a
first publish's 404s, the static-files-only change (same front page, the
runnable-code page switches late), a `\r\n` log line, a log naming another
section, and an upload without the run's mark. Proved must-fail on copies of
the script: with the wait returning at once, 4 of the 8 fail (the mac's
figure; Windows' is in 12); comparing the
front page only fails the static-files case; without the `\r` strip the two
transcript cases fail.

**A brand-new site's files, asked again (#740, 2026-11-01).** On a
`--first-publish` run, every per-file fetch-back in `check_engine` (the
Python engine's files, the worker's CSP, Swift's thread and program, the COEP
on the engine folders, KaTeX's stylesheet and face) goes through
`fetch_headers`: an answer that is not what its check wants (HTTP 200, plus
COEP `require-corp` for the COEP checks) is asked again every 5 s for at most
60 s (`VERIFY_DEPLOY_NS_POLL`, `VERIFY_DEPLOY_NS_WAIT`). Each retry prints a
`↻` line naming the file, the count and the seconds, and the Result block
carries one measured line per site ("N file(s) needed asking again, …", or "no
file needed asking again"). An answer that never comes is still that check's
failure, judged on the last answer. A plain run asked once until #762, which
now asks there too (below); the local preview's `check_engine` asks once on
any run, since it is no new site. The 60 s is a deadline fixed when the first answer is judged, not a count
of polls, so how many retries fit depends on how long each answer takes. It is
half the Cloudflare wait's 120 s because the watcher above saw every file served
within the minute. Each `check_engine` call keeps its own retry log, so a
pairing leg that re-checks a site counts only its own retries, never the
earlier leg's (the #740 review found the pairing line repeating them). A
genuinely broken first publish now costs up to about a minute per failing file
before it goes red. That is accepted: the answer is still red.

**Measured at the v1.9.1 gate** (2026-11-01, dev e7a73e082, M4 Pro, home
network): two `--first-publish` runs in a row failed on the NEW Netlify site
only. Run 1 failed 2 checks: a 404 for `static/pyodide/pyodide.mjs`, and no COEP
on `static/swift/plantoir-swift-worker.js`. Run 2 failed 1: a 404 (`text/plain`)
for the swift worker, while both of run 1's checks passed. So it was a
different file each time, never on Cloudflare. A watcher fetching both files
every 5 s from the moment the site answered got 24 of 24 HTTP 200, with the
right type and COEP, in the same minute. The plain run against the long-lived
sites was 174/0/0. That is a site seconds old whose edges do not yet agree,
not the build. (The 2026-10-31 first-publish run's one failure, a 404 on a
page link, was the same thing. Until #869, below, `check_page_links` was not
retried, because its fetches run inside the Python program that Windows reads
out of this script.)

Rejected: *a fixed sleep after the site is made*, which is a guessed duration
for a race. Also, the edges disagree file by file, so "long enough" for one
file says nothing about the next. Rejected too, on that day: *retrying on the
plain run*, which would hide a real 404 from a site that has existed for weeks.
That is what this harness exists to catch. (#762 reversed this on 2026-11-13,
with the count that makes it safe: below.) *Retrying only Netlify* was considered,
because only Netlify was seen doing it. It was rejected, because a
first-publish Cloudflare project is just as new and the rule is about the
site's age, not its host. `--self-test` gained five cases: 404 twice then the
file; no COEP twice then COEP; never served (still a failure, at the cap);
the Result block's count; and a plain run judging a 404 at once (changed by
#762, below). The
never-served case asserts a RANGE of retries (2 to 5), and the count case
asserts the total the log holds, never a fixed number. Pinning "8 retries in
all" failed 3 of 9 review runs (12/1/0), because a second-granular clock let 3
retries fit instead of 4. After the change, 12 runs in a row were 13/0/0. Proved
must-fail by copy-and-restore: with the retry taken out, 4 of the 5 fail, and
the plain-run case passes either way. **Windows has the same since #743**:
`verify-deploy.ps1` → `Get-CheckedResponse` and `Measure-NewSiteRetries`,
called from `Check-Engine` for the same fetches, with the same five
`-SelfTest` cases against a byte-for-byte copy of the mac's stub; with the
retry taken out, 4 of the 5 fail there too (`documentation/12-windows-app.md`
→ "wrangler 4.156.0, a brand-new site's files asked again, and the loopback
guard").

**A brand-new site's pages, asked again too (#869, 2026-11-13).** #740 covered
the per-file fetches only. Measured at #835 part 2's gate (2026-11-13, two
`--first-publish` runs): both runs failed the same two checks, "page of
runnable code answered HTTP … or carries no runnable block" and "… carries
no Swift program". Run 1 got a 404 from the new Netlify site and run 2 a 522
from the new Cloudflare project, seconds after each went live. The same page
passed on the next leg of the same run, and in run 2 a file one line earlier
needed #740's retry and got it. The Swift-program check reads the page that
the first check fetched, so one bad answer failed both.

Every fetch in first-publish mode that judged a brand-new site on one answer
now goes through `fetch_headers`, which gained three wants that follow
redirects: `page` (final answer 200), `runner` (that, with the body carrying
`class="plantoir-runner"`) and `isolated` (that, with COOP `same-origin` and
COEP `require-corp`). They are listed here because each one was found by
reading every fetch in the script:

- the page of runnable code, wanting its runnable block (the two failed checks);
- the same page's COOP and COEP: proved one-answer by the self-test on
  `origin/dev`'s code, where it failed alongside the two above;
- the front page's "no COEP" check and the page's "CSP names no CDN" check.
  Both check that a header is ABSENT, so a 404 or a 522 used to pass them
  without the page ever being read. Now the header is judged on a 200
  whenever one comes within the deadline, and since #869's review an answer
  that is not 200 is a FAILURE that says the header could not be judged, on
  every run, plain ones included: a negative check passes only on a real
  answer;
- in `check_page_links`, the two pages it starts from (retried until they
  load) and every link (retried while it answers 404, a 5xx or nothing; a
  redirect is a settled answer that the check judges by its class, so
  Netlify's expected `/index` and `%2C` redirects are never asked again).
  The Cloudflare control, a lower-case address that is meant to fail, is
  asked once. The Python carries the same rule as `asked_again`, writing the
  same `↻` line and the same four-column log. The Result block gains one
  line per call, "<site>, a brand-new site's page links (#869): N page(s)
  or link(s) needed asking again, …", and `check_engine`'s line now reads
  "files and pages (#740, #869)".

**One deadline per call as well (#869 review).** NS_WAIT is per fetch, so a
genuinely broken new site would cost 60 s for every fetch that never
settles: the test course's 18 same-site links alone would be 18 minutes a
`check_page_links` call, and a first-publish run makes six such calls. Each
`check_engine` and each `check_page_links` call therefore also has one
deadline, `NS_CALL_WAIT` (180 s, `VERIFY_DEPLOY_NS_CALL_WAIT`), after which a
fetch that does not settle is asked once and judged. A broken call so takes
at most about 180 s plus one answer for each fetch left (each `curl` is
capped at 30 s), and a healthy one is unaffected. The page-links program
takes it as its seventh argument, optional like the rest.

Already asked again, and left alone: `check_url` (40 tries 5 s apart, every
run), the Cloudflare production wait and the new-address wait above, and the
unit-plans leg's `plans_expect` (15 tries 2 s apart, every run). That leg's
`plan_header` and `robots.txt` fetches are single answers on a project that
is new on every run, plain runs included. They are outside first-publish
mode, so they were not changed. The local preview is never asked again.

**Windows' two arguments.** `verify-deploy.ps1` reads `check_page_links`' program
out of this file (`Get-PageLinksProgram`) and, until #877, ran it with the base address
and the host kind only. The four new arguments (first publish, poll, wait,
retry log) are therefore optional, and without them the program asks once, as
before. A self-test case extracts the program with the `.ps1`'s own regular
expression and runs it with two arguments, so a change that breaks Windows
fails here first.

`check_engine` and `check_page_links` moved above `run_self_test` (a move, no
change of their own beyond the above), so the self-test runs the real checks
against a whole stub site on 127.0.0.1 (`whole.py`). That stub serves every
engine file at its type with COEP, the page with its block, program and
isolation, and a front page with one more link. Twelve cases: a control that
passes every check at once; the page answering 404, 522 or a placeholder
without its block twice, then passing, with the count in the Result block;
a page that never comes (still both checks' failure, judged on the last
answer, at least 12 s for its three fetches, measured 12 to 28 s); the front
page and a link answering 404 at first; the program as Windows reads it; a front page that never answers failing
the no-COEP check, and a page that never answers failing the CSP check,
rather than passing them; the call deadline in `check_engine` (of the page's
three fetches only the first is asked again) and in `check_page_links` (the
link fetched after the deadline is asked once); and a plain run judging the
page and a link once (since #762, a plain run asking both again, counted).
Measured: 25 passed, 0 failed, in about 75 s, three
runs in a row. The four review cases and the new page-links wording fail on
247be1336's functions (20 passed, 5 failed). Proved must-fail with the new self-test
over `origin/dev`'s `fetch_headers`, `check_engine`, `check_page_links` and
`measure_new_site_retries`: 5 of the 8 fail; the control, the two-argument
case and the plain run pass either way. Rejected: retrying in the caller with a loop of its own (a
second rule to keep in step with #740's), and a single long wait before
`check_engine` (a guessed duration; the two runs show the edges disagree
request by request).

**Windows since #877 (2026-12-23).** `verify-deploy.ps1 -FirstPublish` asks the
same pages and links again: `Get-CheckedResponse` has the three wants,
`Check-Engine` and `Check-PageLinks` have the one deadline per call, and the
page-links program is given all its optional arguments (`plain` first on a
plain run since #917, which asks again as below). The front page's
no-COEP check and the page's CSP check fail on any answer but 200, on every
run. `-SelfTest` runs the real checks against a copy of `whole.py`. Its cases
about `Check-Engine`'s deadlines run on time of their own (`Start-NsClock` and
`Wait-NsPoll` are functions so that the self-test can replace them): only the
wait between two asks passes any, so a slow machine cannot change which fetches
are asked again, and the page that never comes must show all three of its
fetches asked to the end. One case is Windows' alone so far: the front page
answering 522 twice inside `Check-Engine`, then passing.

**A plain run asks again too, counted (#762, 2026-11-13).** Seen at the
v1.9.3 gate (2026-11-10, `dev` 1d32c3ef5, the scratch folder's ADA1O section
1): two runs in a row each failed exactly one check, both on Netlify, on
different files. The `--first-publish` run's page links got one 404
(`./key-links/.././learning-goals`, since covered by #869); the plain run got
a 404 for `static/pyodide/pyodide.asm.wasm`, and the paired Netlify leg later
in the SAME run got 200 for that file. Minutes later both answered 200 by
hand, and both runs repeated at once were clean (174/0/0 and 173/0/0). So a
plain run's site is old, but the files it judges are the ones the deploy has
just uploaded, and Netlify can serve a deploy before every one of them is
reachable at the edge.

`fetch_headers` and `check_page_links`' `asked_again` therefore ask again on a
plain run as well: once after `NS_PLAIN_FIRST` s (10, the override
`VERIFY_DEPLOY_NS_PLAIN_FIRST` exists for the self-test), then every
`NS_POLL` s until `NS_WAIT` (60 s), inside the same per-call deadline. Each
retry prints `↻ just uploaded (#762): …` and is written to the same log; the
Result block gains a line per call only when something was asked again,
"<site>, answered on retry (#762), files and pages: N file(s) needed asking
again, …" (and "… page links (#869)" from `check_page_links`), so a slow edge
is a number and a clean run's block stays short. A file that stays wrong is
still the check's failure, judged on the last answer, so a real 404 on a
site that has existed for weeks is still red; what the earlier rejection
feared was a fault hidden, and a fault that stays is not hidden by asking
again. The page-links program takes its mode as its third argument
("true" on a first publish, "plain" on a plain run, anything else asks once)
and `NS_PLAIN_FIRST` as its ninth, optional like the rest, so Windows' two
arguments still ask once. Rejected: *a second run of the whole script when
one check fails* (twenty minutes to clear one file, and it re-deploys, so it
judges a different upload); *retrying only on Netlify* (the rule is about a
just-uploaded file, and Cloudflare's 522 on a new project is the same shape);
*a fixed sleep after each deploy* (a guessed duration). Self-test: a plain
run's file 404 twice then 200 (passes, 2 retries, at least `NS_PLAIN_FIRST`
s); the Result block's line for it, and no line when nothing was asked
again; a plain run's file that stays 404 (fails at the cap); and the earlier
"plain run judges at once" case turned round (the page 404 twice and a link
once, both asked again, every check passing, each counted). Windows owes the
same in `Get-CheckedResponse` and `Check-PageLinks` (the windows issue).

**This checkout's recipe, mirrored first (#665).** The checks read the
CHECKOUT's `contracts/` (`check_engine_folder`'s `toolchain.json`), but the
launchers run the working folder's own `.sh` files and `.toolchain/`, which
only the app refreshes — and the image tag hashes `.toolchain/`, so a stale
mirror is a stale IMAGE that looks healthy. Measured 2026-10-23 on
`~/Desktop/plantoir-overnight` against origin/dev: 27 differences under
`scripts/`, 20 under `support/`, 6 under `contracts/`, plus
`.toolchain/Dockerfile`, `.toolchain/preview.sh` and the folder's
`preview.sh`; at the 1.8.7 cut the stale folder cost three failures against
a product that was fine. The preflight now mirrors, from the WORKING TREE
(what the checks read), the three `.sh` launchers at the folder's top, the
`.toolchain/` root files (`Dockerfile` and the nine launchers, the app's
`rootFiles`), and every folder `contracts/toolchain.json` → `recipeFolders`
names — read from the contract, never a fifth hand-kept list. Files with
`cp -p`, folders with `rsync -a --delete --exclude=__pycache__
--exclude=.DS_Store`, so dates are kept and the app's size-and-date check
finds nothing to redo. Python's caches are never copied. Until #747
`toolchain_hash` did not prune `__pycache__`, so one copied cache was a new
image tag; it skips them since, and the exclude stays so the folder holds
only what the app would mirror. One already in the folder is left alone
(measured: macOS's openrsync keeps an excluded destination file under
`--delete`, and its `-i` prints nothing, so the count comes from
`diff -rq` before the copy instead). When anything differed, the section is
rebuilt with `preview.sh --build-only --full-rebuild` in the FOREGROUND
before the serve starts its ten-minute announce wait — some of
`build_site.py`'s edits run only when the scaffold is first copied, and an
image rebuild can take most of ten minutes on its own (measured below). It
refuses a folder with no `preview.sh` or no `.toolchain/Dockerfile`, and
`~/Desktop/Class Websites` by name; it warns, without refusing, when
`Plantoir` is running, because an app that touches the folder mirrors its
OWN bundled copy back. So the folder is diffed again at the end, and a
difference then is a failure ("something re-mirrored it during the run").
The mirror stays in the folder afterwards. The Result block prints the
commit, the uncommitted-change count and how many differences were mirrored.

Rejected: *refusing on a mismatch* (it hands the runner the remedy every
time — Windows' reasoning, #630); *`git archive HEAD`* (it recreates the
mismatch whenever the tree has changes); *the screenshot harness's
`mirror_toolchain`* (`website/shots/capture.py`) — a cross-tool import from
bash for twenty lines of copying; its `rsync -a --delete` carries
`__pycache__` across, which would move the image tag; and it leaves the
launchers at the folder's top alone, which are what the harness runs.
The same run mirrored **57** differences (the measurement above, plus one
more file under `contracts/` by the time it ran), rebuilt the section from
scratch in **32 s** (the image's layers were cached), and found the folder
still on this checkout's recipe at the end.


**A first publish, on the mac too (`--first-publish`, #712, 2026-10-31).** The
plain run always answered the surname question "Testing" and so reused
`ada1o-s1-2026-testing` for ever: no upload it made was a first-ever one,
which is the case #699 needed to compare. A random surname alone would change
nothing, because `deploy.py` reuses a recorded site and never asks (the plan
review's finding). So `--first-publish` does what Windows' `-FirstPublish`
does, path for path: the saved surname (`courses/.internal/profile.json` and
the legacy `_secrets/profile.json`), the section's Netlify record (and the
legacy per-section `.netlify_site.json`) and its Cloudflare record are
RENAMED to `<path>.verify-deploy-hidden`, a sentinel
(`courses/.verify-deploy-first-publish.txt`) records after each step whether
each path was hidden or absent, and the restore deletes a record only when
its original is safe beside it or there never was one — so a failed move can
never cost the course its real records, and a run killed outright is put right
by the next run's preflight, whichever course and section that run is for: the
restore also walks the paths the sentinel names. When a record cannot be put
back, that preflight stops the run, plain or first, and hiding refuses while a
hidden original is there: going on moved the killed run's record over a later
path's original (found in the review of Windows' half, 2026-12-27). A put-back
that fails at the end of a run fails the run. Both scripts do all of this (the
mac's tests: `FirstPublishStateTests` in
`scripts/test_verify_deploy_stop.py`). The surname is `Testing` plus six random
letters. **It deletes the two sites it made** at the end, via
Netlify's `DELETE /api/v1/sites/{id}` and Cloudflare's `DELETE
/accounts/{id}/pages/projects/{name}` (the token on curl's stdin, never a
command line), and only a site whose name carries the surname of the run
that made it. That surname is the sentinel's first line (`surname<TAB>…`), so
a run killed half way is cleaned up by the next run's preflight against ITS
surname — never the new run's random one, and never the bare `Testing` of a
plain run — and a sentinel without one (written before this) deletes nothing
and names the site for deleting by hand. The comparison is in lower case,
since Netlify kept the first run's `Testingwqvxbk` as typed and a
case-sensitive test left it behind (deleted by hand, HTTP 204). The Result
block says which were deleted and which need deleting by hand.

**Ctrl-C ends the run; it does not just tidy up.** The trap used to be
`trap restore_what_was_borrowed EXIT INT TERM`, and a trap on INT that does
not exit RETURNS to the script: measured with a stand-in under its own
session, `killpg(SIGINT)` printed the trap's line, then the script's next
line, then the trap again, and exited 0. With `--first-publish` that would
put the records back, delete the two new sites, and then keep publishing —
as repeat publishes to the section's own sites, checked at addresses just
deleted. Now INT exits 130 and TERM 143, and the EXIT trap restores once
(the restore and the deletion are idempotent anyway).

Measured 2026-10-31: 173 passed, 1 failed (a Netlify link that was HTTP 404
on the brand-new site and 200 by hand minutes later) on wrangler 4.80.0;
175 passed, 0 failed on 4.156.0; transcripts in
`research/wrangler/2026-10-31-first-upload.md`.

### Rendered in two browsers, on the deployed sites (#597)

**On Windows (#893, #917; written 2026-12-27, first real run owed).**
`verify-deploy.ps1` does what this section describes, function by function:
`Add-RenderedPages` and `Remove-RenderedPages` (the shared planter),
`Add-RenderTarget`, `Invoke-RenderedSection`, `Check-RenderedHost`,
`Invoke-SecondDeploys`, `Judge-SecondDeploy`, `Judge-OgImage`,
`Get-LiveReloadRule` and `Get-PromptRules`. What differs, and why:

- **Edge is the Chromium, and it is required; WebKit is not.** The owner's
  ruling on #893 (2026-11-14): a Windows release requires Edge; Playwright's
  WebKit also runs and is reported by name, and a missing copy is a skip until
  50 runs show it is reliable there. So the checker is given
  `PLANTOIR_REQUIRE_ENGINES=chromium`, exit 3 passes only when a missing WebKit
  is the one thing skipped, and the pinned counts are multiplied by the engines
  that ran. A WebKit that is there and fails a row fails the host, but for what
  ruling 288 lets it leave out (documentation/06 → R, `allowedByRuling`). Each
  of those is a `[skip]` by name on every run and is listed and counted in the
  Result block. `Get-AllowedProblem` holds them against the list: one more, one
  fewer, or a sabotage left to Edge that Edge did not see, is a failure. On a
  Mac such a skip fails the run.
- **`browser-checks/fetch-browsers.ps1`** fetches the pinned driver and WebKit
  with the runtime's own Node and npm into `%LOCALAPPDATA%\Plantoir-dev\browsers`,
  never into a teacher's runtime. `verify-deploy.ps1` runs it in its preflight.
- **`-RenderedHere`** is `verify.sh`'s step 6h-r: a folder deploy, every row in
  Edge and WebKit, then every sabotage. It touches no publishing host and needs no
  credentials (the driver, a simulation and Google's fonts still come from the
  network), and it leaves what a killed full run borrowed for the next full run.
  A changed recipe is built from scratch first (#630). A WebKit that is here
  must see every sabotage too, but for those ruling 288 leaves to Edge; one that
  is not here is a skip, by name. For a change to what a site renders.
- A fixture page that never answers makes the host read `FAILED`, where the
  mac counts the failure and may still say `checked`.
- The og:image is fetched after the wait for Cloudflare's production address.

`-SelfTest` has the mac's cases for all of it, with byte-for-byte copies of
`pages.py` and `checker.py`; `WindowsRenderedTests` in
`scripts/test_verify_deploy_stop.py` holds the copies, the host list, the order
of the run and the contract's rules together from either platform. `-FirstPublish` deletes the sites it
made as the mac's does (`Remove-SitesMade`): a record written while the
originals were aside, and a name carrying that run's random surname. It stops
while a record an earlier run moved aside cannot be put back, and it refuses
the teaching folder, as the mac does. Not on
Windows, and in neither issue: a section with no front page, a course kept for
reference, and the recipe asked again at the end.

The owner, 2026-10-19, after #594 (Mermaid drawn as source text on every
Netlify site for two months, which every gate missed because no check ran a
page under the policy a Netlify publish sends): "We should be checking that
all the various diagram types and interactive figures work with each release
cut, in Chrome and Safari." Then: the gate MUST run against both hosts,
Netlify and Cloudflare, every cut (2026-10-19); it is host-agnostic, a host
is an entry in a list, because #669 adds GitHub Pages as a third (2026-10-31);
and it asserts that no request leaves the site's own host (2026-11-13).

The checker is the one `verify.sh` runs locally since #597's first half
(`browser-checks/rendered_features.mjs`, its rows in
`browser-checks/rendered_rows.json`, documentation 06 → R). `verify-deploy.sh`
plants the same fixture pages into the course it publishes
(`browser-checks/lib/plant_rendered.py plant`, as the shared folder `Rendered
Check/`; removed on any exit by `restore_what_was_borrowed`, which takes
away only a folder carrying the planter's marker), and after the three
destinations, while each host still serves this run's own deployment, runs a
section "Rendered in Chrome and in Safari's engine, on every host":

- **The hosts are a list, `RENDER_HOSTS=(netlify cloudflare github)`**, and the
  section runs over the list, not over what the legs produced. Each host's
  deploy block ends with `render_target <host> <address> <$FAIL when its leg
  began>`; a block that had no credentials, or whose publish printed no
  address, records why instead. A host on the list with no entry is a
  FAILURE by name, "NOT REACHED" (plan review H2: an entry added only by a
  leg that answered would let a failed Netlify leg drop out of the loop and
  the run read as a pass). GitHub Pages joined it with #669 (below). The pairings
  re-deploy the same two sites, so the check runs once per host, not per
  pairing (the plan's rejected option; the review's L6 confirms each leg
  rebuilds with its own `baseUrl`).
- **Both engines are required** (`PLANTOIR_REQUIRE_ENGINES=chromium,webkit`
  on the checker's command): a missing Chrome for Testing, Safari's engine,
  Playwright's driver or Node 22 is a failure, never a skip. A row the
  checker SKIPPED (for a network it could not reach) fails the host too,
  since a release run skips nothing.
- **A new site is waited for the bounded way the files are.** Every fixture
  page is asked for through `fetch_headers page` first, so a brand-new site
  (#740, #869) and a just-uploaded one (#762) get the same retries and the
  same count in the Result block ("the rendered check's pages"). Then, when
  the check does not pass, it is run **once more, whole**, and judged on that
  run; the rows that failed first and passed then are named in the Result
  block as answered on retry, and the first run's lines are printed under
  `↻`. Rejected: a fixed wait before the browsers (a guessed duration for a
  race); re-running only the failed rows (a row every page carries cannot
  be re-run without its pages, and a partial run cannot judge whether an
  expected failure stopped).
- **A file missing from the deploy fails, whatever a saved copy answers
  (#597).** Cloudflare may answer a site's main address from a copy it saved
  before the deploy, for up to a week (`s-maxage=604800`, #763). Measured
  2026-12-31: a website deployed without `static/mermaid/` passed there (74 OK,
  0 FAIL, `cf-cache-status: HIT`), while the same address with a question added
  answered 404. So every check still opens the main address, which is what a
  student opens, and whatever answers 200 there is asked for once more with a
  question never asked before (`?plantoir-check=<new every time>`). Cloudflare
  saves a copy by its whole address, question included, so the deploy itself
  must answer. Netlify may leave the question out of account, but drops its
  saved copies at every deploy, so there the plain address already shows the
  new one. In the browsers' check that is one row, `this deploy's
  files`, over every file the pages were given in both engines
  (`browser-checks/lib/this_deploy.mjs`): a file a browser was given and the
  deploy lacks fails even when the saved copy has gone since, and a host that
  twice gives no answer, a 429 or a 5xx fails as "could not be judged", never
  as missing; in the legs it is `fetch_headers`,
  `Get-CheckedResponse` and the page-links program. It looks for files that are
  MISSING, not for an older text of a file that is there. Rejected: judging at
  the deployment's own `<hash>.<project>.pages.dev` (on a first publish it
  answers later than the main address, and it is not what a teacher hands out),
  and opening every page with the question added (the browsers would then no
  longer see what a student sees).
- **Per host, the Result block says one of three things**, and only the
  first is a pass: `checked` (its leg had no failure and the rendered check
  passed), `FAILED` (the check did not pass, or the host's leg failed before
  the browser check, which is said even when the browsers then passed), and
  `NOT REACHED`. Below them, the expected failures, counted, and then what
  a host's policy refuses on purpose (`refusedByDesign`, below), counted
  apart.

**No request leaves the site's own host, on a deployed site.** On this Mac
the own-host row allows `thirdPartyHostsToday` (Google's fonts stylesheet
and faces), a subset, because verify.sh judges the build
(plan review M3). On a deployed site (`--base`) the owner's rule holds: each
of those hosts is an **EXPECTED FAILURE**, an `EXPECTED:` line by host and
engine with the pages that asked it, counted in the checker's DONE line and
in the Result block, never a pass and never a failure; any other host is a
failure, as before. **Each listed host is pinned to the pages that may ask
it and the paths it may be asked for** (`thirdPartyHostsToday.pinned`: until
#566 the two Google hosts on every page, `/css2` and `/s/`), on this Mac and on a
deployed site alike, so a listed host asked for another file, or from another
page, is a stranger (597b review finding 2: matching by host alone let both through;
proved by a sabotage, red in both engines, until the list emptied).
On a deployed site a pinned page that ran without asking its host is a
FAILURE too ("an expected failure that moved"; proved with Handout's
diagram taken out of a copy, both engines), and `verify-deploy.sh`
compares each host's EXPECTED count with the pinned number
(`expectedLinesPerEngine`, 0 since #566), failing a total that moved
without the pin. The clean-page row's EXPECTED lines (Netlify's badge,
`refusedByDesign`) are not in that count; they have their own, page by page. A listed host that no page asked for in an engine's
whole run is a FAILURE ("an expected failure that stopped … take it off
`thirdPartyHostsToday`"), so the list had to shrink with #566 (Mermaid on 2026-12-25, the fonts on
2026-12-31). The two judgements are pure functions in
`browser-checks/lib/expected_failures.mjs`, with a node test the self-test
runs. Measured on the fixture site served as a deployed site
(2026-11-13, both engines): cdnjs asked on 2 of 11 pages (Diagrams,
Handout), both Google hosts on 11 of 11, so 6 expected failures a host, 12
a run; with the diagrams taken out of a copy, the run failed both engines
with "no page asked cdnjs.cloudflare.com any more"; with a picture from
example.com on the Quiz page, both engines failed by name. (Those numbers are
from before #566.) **The list is empty since 2026-12-31**: a page that asks
any other host for anything fails the own-host row, on this Mac and on a
deployed site, and the sabotage "own host Google font" (the old link put back
on one page) must turn it red.

**What the first real run showed, and the five corrections (2026-11-13).**
The first credentialed `--first-publish` run of this section went red on 13
rows where four were predicted (the four Cloudflare rows of #892, below).
The investigation (Opus, the same night, from the run's own logs and one
launcher reproduction on `dev`) found the other nine were the harness's,
and each is now corrected, with a self-test case that fails on the old
script:

- **The folder check looked for the bare text `ws://localhost` in every
  file**, and GeoGebra's engine carries a default address of that shape
  (`collabUrl:"ws://localhost:3001"` in its deferred bundle
  `static/geogebra/…/deferredjs/…/11.cache.js`), shipped because the fixture
  has a sketch: four false reds. Measured: the run's build had 313 pages and
  0 carrying the client, and a launcher reproduction (preview, stop, folder
  deploy) published 312 pages, 0 carrying it. `check_folder` and `check_url`
  now ask the product's own question, `contracts/app-rules.json` →
  `buildFreshness.previewBuild.signature.asABasicRegex` (#291), read from the
  contract (`live_reload_rule`), over `.html` pages only, each read as one
  record in the C locale, the way `deploy.sh`'s `site_carries_preview_client`
  reads it. Pages are matched by name without regard to case, `.html` and
  `.htm` alike (597b fix review, (a)); a client in a `.js` file, an
  extensionless page or another shape of the client is missed here and by
  the product's readers alike, which is the follow-up issue drafted as
  597b-followup-live-reload-shapes. Proved both ways: the real serve-mode page the run saved
  (`preview.html`) is seen, alone and behind a clean front page with the
  GeoGebra file beside it; the build with the engine inside, and the engine
  file itself, are not. A rule that cannot be read is a failure that says
  so, never a clean folder. Rejected: excluding `static/geogebra/` from the
  old grep (the next engine with a default address goes red again, and a
  page that only mentions the address, #291's networking lesson, still
  would).
- **`expect`'s `last name.*: ` also matched deploy.py's confirmation line**
  "Saved teacher last name for future deploys: …", so the surname was typed
  as the Netlify site's name: the run's site was created as `Testingqznxlc`.
  Every pattern is now one of deploy.py's questions, read from
  `contracts/app-rules.json` → `credentialPrompts` (`launcher_answers`): the
  prompt up to its colon, then prompt()'s ` [<default>]` if any, then `: `,
  never past the end of a line (Tcl's `.` takes a newline). The `(y/n): `
  pattern answered "y" went too: no deploy question is worded that way, and
  an unanticipated question now stops the run at its timeout. The self-test
  drives the patterns against deploy.py's own two functions (imported, the
  profile and Netlify's answer stood in for): the old patterns sent
  `Testingselftest` as the site name, exactly the run's fault.
- **`judge_og_image` compared host names with case**: Netlify answers its
  later GET in lower case while the build baked the created spelling. Host
  names now compare without case (RFC 4343), custom domains included. The
  build's capital is a product quirk, not a fault of the harness: deploy.py
  did not tidy the FIRST site name a teacher types, so a capital made later
  Netlify deploys rebuild. Since #918 both answers are tidied
  (`tidy_typed_site_name`), and `ensure_base_url_and_rebuild` compares host
  names without case, for a site made with a capital before that.
- **Netlify's own badge script is refused by our policy on purpose**, and
  the clean-page row counted that refusal as a failure of all 11 pages in
  both engines. Both engines word it the same way on every page:
  `Executing inline script violates the following Content Security Policy
  directive 'script-src …` in Chromium and `Refused to execute a script
  because its hash, its nonce, or 'unsafe-inline' does not appear in the
  script-src directive of the Content Security Policy.` in WebKit. The live
  policy listed exactly the site's own five inline scripts. The wording
  alone is not enough, because a policy that lost one of the site's hashes
  (the drift `netlify_badge.py` exists to prevent) is refused in the same
  words.

  **What the badge really is (the second deployed run, 2026-11-14).** The
  first version of the rule looked for a refused inline script that was in
  the page as the browser received it and not in the page as the host
  serves it to anything else. It had been proven only against a stand-in
  that wrote an inline script into the page. On real Netlify it set
  nothing aside: the second run read `39 OK, 2 FAIL, 0 SKIPPED, 6
  EXPECTED`, with the clean page failing on all 11 pages in both engines,
  where 8 EXPECTED had been predicted. The run's full checker log
  (`rendered-netlify.log` in the run's work folder) showed one refusal
  line on every page. The served copy it saved
  (`rendered-netlify-mark.html`) and a live free-tier test site fetched
  with curl showed what Netlify sends. It appends
  `<script async src="/.netlify/scripts/hud?variant=public"
  data-nf-variant="public" …>` after the page's own `</html>`, to curl as
  well as to browsers. That file is served from the site's own origin, so
  `'self'` lets it run. Its source (fetched read-only from the live test
  site) builds `iframe#nl-badge-frame` and writes the badge into the frame's
  `srcdoc`, with one inline script. A srcdoc frame takes its page's
  policy, so that script is refused there. #625 had settled the same thing
  from the other side (`about:srcdoc:85`). The refused script is in
  neither copy of the page, so the first rule could never find it.

  **The rule now** (`rendered_rows.json` → `refusedByDesign`, with `frame`,
  `loader` and `refusalsPerDocument`; `lib/refused_by_design.mjs`). A
  message is set aside only when all of these hold:
  - it is in one of the two wordings;
  - the browser said it in `about:srcdoc`, which is the console message's
    own address, kept beside each line as `consoleWhere`. No page a site
    builds makes a srcdoc frame;
  - every document the page was sent could be read for the loader, which is
    looked for only after the last `</html>`. That tag is found in the HTML
    itself, never in a lowercased copy. The first deployed run with a
    simulation's frame (stack 12, 2026-11-14) failed the Simulation page in
    both engines with "the 1 of 2 document(s) carrying its loader account
    for 1" while the page held two badge frames. The simulation
    (gas-properties 1.1.12) holds eleven `İ` letters (U+0130) in its
    translations, lowercasing makes each one two code units, and so the
    index found in the lowercased copy fell 11 characters into the loader's
    tag in the original. Measured again on a local stand-in edge that
    appends the loader to every HTML document, with the real simulation:
    1 of 2 before the fix and 2 of 2 after, in both engines;
  - there are exactly `refusalsPerDocument` (1) such messages for each
    document that carried the loader.

  A redirect is not counted as a document. The same words said in the page
  itself fail with that address named, whatever the host. A refusal in the
  frame that names one of the page's own hashes (Chromium names the refused
  script's hash) fails. An inline script the host writes into the page
  itself fails, so the old stand-in's model is red now. The page's own
  copies are still read, but only to name a refused script of the site's
  own (`sortRefusedScripts`). A line in these wordings is never set aside
  by `expectedConsole`, whose `netlify` matches the site's own address on
  every Netlify page. That pattern was what had quietly set aside WebKit's
  console copy of the badge's refusal on both runs, leaving only its
  refused-list copy red. Every clean-page line on a host with an entry now
  ends with what was seen: how many documents carried the loader, where
  each refusal was said, the hash Chromium named, and the srcdoc frames the
  page holds with their scripts' hashes. A red run therefore says which
  script was refused and where, which the second run's log could not.

  What is set aside is an `EXPECTED: clean page` line in each engine,
  counted in the DONE line, named in its own Result block line ("Refused
  by the site's own policy by design …"), and allowed on Netlify only, one
  such line an engine. The six-a-host pin of `thirdPartyHostsToday` counts
  the other EXPECTED lines only. WebKit records one refusal twice (in the
  console list with the frame's address, and in the refused list).
  `refusalMessages` counts those as one message, one for one, so two
  refusals in the same words stay two, and each record is set aside only
  as often as its message was.

  **Measured on a stand-in for the real edge** (2026-11-14:
  `M/measure/597c-hud/edge3.mjs`, the run's build with its real `_headers`,
  Netlify's loader appended after `</html>` for every client, and Netlify's
  own `hud.js` served at `/.netlify/scripts/hud`). The 597b checker gave
  the real run's two lines word for word: Chromium's `console:` and
  WebKit's `refused:`. The new checker gave `39 OK, 0 FAIL, 0 SKIPPED, 8
  EXPECTED`, one refusal a document in both engines, so Tasks (loaded,
  reloaded, taken to My Progress) 3, Embeds (reloaded) 2, and every other
  page 1. Chromium named `sha256-BkKP2XO6WOEc3kXOiLr2ZoY83hamalKjPY9xBcbXVuw=`,
  the hash of the frame's one script. These cases were proved still red in
  both engines on the Tasks page:
  - the policy with one of the site's hashes dropped (the row names the
    site's script);
  - a second inline script in the badge's srcdoc ("4 … account for 2");
  - an inline script written into the page itself;
  - the same build checked as `--host cloudflare`, where nothing is set
    aside.

  The load event waits for the async loader, and the loader mounts the
  frame at once, so every document a row waited on is refused once. That
  is why one fewer than the documents also fails. None at all sets nothing
  aside.

  Rejected:
  - ignoring CSP refusals on Netlify, which hides the hash drift;
  - pinning the badge script's hash, which is Netlify's to change and would
    turn the gate red on a Netlify release;
  - requiring the frame to still be in the last document, because Quartz's
    page swap can remove it.

  The next credentialed run must show both clean-page EXPECTED lines with
  those counts and no clean-page FAIL, 8 EXPECTED on Netlify. If a page
  still fails on the badge's wording, its line now names where the
  refusal was said and what the frames held, and that is the first thing
  to read.
- **The tasks row reloaded while the page was still fetching
  `static/contentIndex.json`**, and WebKit throws "TypeError: Load failed"
  into the page when a navigation cancels that fetch (Quartz's `fetchData`,
  which nothing catches). Over a real network it is still in flight, so it
  showed on Cloudflare (cold first paint about 327 ms there, 142 ms on
  Netlify). Every row that takes the page elsewhere (the tasks reload, the
  progress row's next page, the embeds reload) now waits first on the
  page's own `fetchData` promise, with a 30 s ceiling
  (`untilTheIndexHasArrived`), never a fixed sleep; the self-test checks
  that every reload and next page inside a row is preceded by that wait.
  Reaching the ceiling is said, never silent (597b fix review, d2: an index
  that never answered passed the clean-page row with no word): the row's
  line carries the count, the checker prints `NOTE: index wait [engine]:
  <page>, the <row> row: …`, and `verify-deploy.sh` puts that line in the
  Result block's measurements (`lib/index_wait.mjs`, its node test and a
  stub case in the self-test).
  Measured with 0.5 s added to every answer but the page itself, headless
  WebKit: the 597b checker failed the clean-page row on Tasks twice of two;
  the new one passed three runs of three, both engines. Rejected:
  `waitForLoadState("networkidle")` (a timed quiet period, the guess this
  repository's rule forbids) and setting aside a "Load failed" whose request
  the row cancelled (it would hide the same error raised by anything else).

So a run on `dev` without #799 should show exactly the four Cloudflare rows
of #892 and nothing else, with Netlify's rendered line reading `39 OK, 0
FAIL, 0 SKIPPED, 8 EXPECTED` and the badge's two lines under their own
Result heading. The self-test went from 62 cases to 77.

#799 reached `dev` on 2026-11-14 (3180c439b) and the Mac's stack with it,
so a run on that tree should show none of the four: 0 failed, both hosts
`checked`, and both second deploys "built nothing, uploaded nothing", on a
test course that records no custom domain. A red Cloudflare row of #892's
shape on that tree is a regression, not the expected red described above.

**What a teacher's embed says is set aside, and counted.** The first
deployed-mode run (the fixture site served under `--base … --host netlify`,
2026-11-13) failed the clean-page row on the Embeds page in both engines for
lines that were not the site's: YouTube's advert requests refused by this
Mac's resolver, Vimeo's "Permissions policy violation: encrypted-media" from
its own player script, Cloudflare's beacon inside PhET's frame, and page
errors thrown by GeoGebra's, Vimeo's and PhET's own scripts reaching for the
page that holds them or checking fullscreen. The router already records
every request a teacher's embed makes (only on the Embeds page, only from a
frame on the embeds row's `allowedFrames`); a console line that names one of
those requests, or comes from one, a page error whose throwing script (the
first address its stack names) is one of them or on an allowed frame's host,
and a request of an embed's own that failed, are now counted and set aside,
and the row's own line says how many (19 in Chromium, 11 in WebKit on that
run). The embeds row still judges the frames themselves. Rejected: allowing
the provider hosts on every page (the own-host row already refuses that,
review H1), and dropping the clean-page row on the Embeds page (it is the
page most likely to carry a policy refusal of the site's own).

**A frame the provider refuses is a failure, not an embed's own console**
(597b review finding 1). The set-aside above first let a frame the
provider refuses to be shown in pass both rows: its document answers 200
in both engines, then Chromium fails the request (`net::ERR_BLOCKED_BY_RESPONSE`)
and both log "Refused to display '<url>' in a frame", and that line named
an embed's own address, so it was set aside. Students see a blank box.
Now a "Refused to display" line, and a failed document of a frame of the
page itself (not one inside an embed), fail the embeds row and stay in the
clean-page row. Proved by copying the 597b file in against a copy whose
YouTube frame points at the video's watch page (YouTube sends
`X-Frame-Options: SAMEORIGIN` there, the address a teacher copies from the
address bar): embeds passed in both engines with the old file, and fails in
both with the new. It is the sabotage "embeds refused" now, run with
`--site <folder> --host netlify --expect-red "embeds refused"` (the embeds
row runs on deployed hosts only, so verify.sh's local `--expect-red all`
prints a NOTE for it).

**The failed frame document is what catches frame-ancestors, so keep it**
(597b fix review MINOR 3). The two signs are not redundant. Measured on
2026-11-13 with headless Chrome for Testing 155 and WebKit 2359 against
local servers: for a frame refused by `X-Frame-Options`, and for one refused
by `Content-Security-Policy: frame-ancestors 'none'` or `'self'`, the
frame's document answers 200 and then fails in both engines
(`net::ERR_BLOCKED_BY_RESPONSE` in Chromium, `cancelled` in WebKit), and
that failed request is a frame of the page itself. The "Refused to display"
line appears for `X-Frame-Options` only. For frame-ancestors, Chromium says
"Framing '<origin>/' violates the following Content Security Policy
directive" and WebKit says "Refused to load <url> because it does not
appear in the frame-ancestors directive", and the check's pattern matches
neither. GeoGebra's refusal is the frame-ancestors shape. So the failed
document is the half that fails the embeds row on every refusal in both
engines, and removing it as a duplicate of the console line would let a
frame-ancestors refusal pass.

**A refused frame inside an embed is the embed's own, in both halves**
(597b fix review MINOR 2). The request half counts only a frame whose parent
is the page. The console half must skip the same frames, because a refused
frame nested inside an allowed one logs "Refused to display" to the page's
console in both engines (measured as above), with no location that names
the frame: WebKit gives none, Chromium gives `chrome-error://chromewebdata/`.
So the checker records, as each frame is asked for, whether its parent is
the page or a frame inside an embed, and `browser-checks/lib/frame_refusals.mjs`
matches the address the line names against the two lists. WebKit names the
full address; Chromium only the origin. An origin that only an embed's inner
frames used is the embed's, and so is one used both by the page's own frames
and by an embed's inner frames, since the request half judges the page's own
frame either way. A line naming an address the page never asked for stays
the page's, which is the direction that fails. Measured on the same local
servers: the nested refusal read as the embed's and the top-level one as
the page's, in both engines. A provider's own inner frames therefore cannot
turn a run red. Rejected: dropping the console half altogether, since for
`X-Frame-Options` its line is the one that says why the frame was refused in
the row's failure.

**The Embeds fixture's geogebra.org frame had gone.** The same run failed
the embeds row in both engines with "www.geogebra.org answered 410": the
fixture used `https://www.geogebra.org/material/iframe/id/ju3f2kbg`, and
geogebra.org now answers 410 Gone for every `/material/iframe/id/` and
`/material/show/id/` address (measured with curl for two materials), while
`/m/ju3f2kbg` and `/m/ju3f2kbg?embed` answer 200. The fixture then used
`/m/ju3f2kbg?embed`, until GeoGebra put advertising in that frame and the
`embeds` and `clean page` rows went red for it (#1205). Since #1207 the
Embeds page holds neither GeoGebra's frame nor PhET's, and the `embeds` row
allows neither host: no built page carries one, whichever address the teacher
pasted ("Pasted GeoGebra and PhET frames" in documentation/05).

**The cold visit takes #625's two routes too, on a deployed site.** Beside
the typed cold visit of 597a, two routes, each five samples in a new
context and judged the same way (two of five over 3 s, or the median, fail;
one slow sample earns one counted retry): from the section's front page into
the isolated Python page, and from the Python page into the isolated Swift
page. The press is real, on a link the check adds at the window's corner, so
the site's own router takes it. Paint is the new document's paint entry, or,
when the router swaps the page in, the moment the target's title is in the
article; the pressed document is marked, because WebKit answered two
`performance.timeOrigin` values for one document and the old page's paint
was read as the new one's (measured: -70 ms samples, gone with the mark).
Measured on the fixture site served locally, three runs: front page into
Python 252 to 457 ms, always a new document (5 of 5); Python into Swift 178
to 211 ms, always the router (5 of 5), which matches #625's real-Safari
measurement of the same two hand-offs. Proved red: `index.css` held 8 s
failed the typed and the front-page routes (8,177 to 8,311 ms); the Swift
page held 8 s failed the Python-to-Swift route (8,115 and 8,132 ms). The
numbers go into the Result block's measured lines on every run, so a slow
drift shows before it is a failure. #625 stays open (the owner, 2026-10-23):
the row is a regression watch, and it cannot reproduce a fault seen only in
one signed-in Safari profile. Real Safari through `safaridriver` stays a
step by hand (it takes the screen); it is not built into this run.

**How the check knows it reads THIS deploy** (597b review finding 5). The
fixture pages carry no mark of their own; the borrowed page of runnable code
does: `RUN_MARK` (`plantoir-verify-deploy-run-<UTC time>-<pid>`), written
fresh for every run. Before the browsers, the rendered section fetches that
page from each host (through `fetch_headers`, so a new site is waited for)
and requires this run's mark in it. A host still serving an earlier
deployment fails there, and its Result line reads `FAILED - it did not
serve this run's deployment`, whatever the browsers then see. Every page of
a deploy goes up together (one Netlify deploy, one Cloudflare deployment),
so the page carrying the mark stands for the fixture pages beside it. On
Cloudflare the leg's own wait (`wait_for_cloudflare_production`) already
holds for the same mark; until this check, nothing on Netlify proved it.
Rejected: a mark on every fixture page (eleven more fetches for what one
proves).

**A second deploy with nothing changed builds nothing, per host (#892).**
Asked by Windows' director on #892: a course carrying both a Netlify and a
Cloudflare record built every Cloudflare deploy again, for ever, because the
build read the Netlify record whatever the destination was. After the
rendered section, for each host reached: the destination set to it, one
deploy to settle (it may build: each site carries its own address, the
extra build per host the owner accepted on #799), then a second with
nothing changed, judged from the launcher's own lines: no deploy.sh "🔁"
build reason and no deploy.py "Rebuilding site for production…"; Netlify's
"No file uploads needed" (or "Netlify requires 0 file"), Cloudflare's
"Uploaded 0 files". A log with no upload line is a failure that says it
could not be judged. A second deploy that exited other than 0 is a failure
whatever its log said (597b fix review MINOR 1: a log can say "Netlify
requires 0 file(s)" and then fail), and a settling deploy that exited other
than 0 is a failure that leaves the second one unrun. A second deploy that
printed "Updating Quartz baseUrl to …" is named as #892's shape. **Without #799 this is RED for
Cloudflare** on the test course, which carries both records: #799 is what
makes a Cloudflare course that also has a Netlify record build for its own
address. The red is reported by name and not weakened. Cost: two more deploys a host, a minute or two each.
Rejected: judging the settle deploy (its build is the accepted one).

**The sharing card names its own site (#799).** In every leg that fetches
a live front page (`check_url`), the page's `og:image` must be an absolute
address on that site's own host, judged per site (ruled on #799: with two
web hosts each site carries its own address). Missing or relative is a
failure; a Cloudflare site whose `og:image` names a Netlify one is named as
#892's shape, red for the same course without #799.

The host expected is the leg's custom domain when `course_config.json`
records one for that destination (597b fix review INCOMPLETE 1). Since #799,
`deploy.py` builds each leg for `leg_custom_domain(…)` or else the
service's own host, while the Cloudflare leg still prints its `pages.dev`
address, so judging against the fetched host alone was a false red for every
section with a custom domain. The rule is the contract's,
`contracts/file-formats.json` → `custom_domains`:
`custom_domains.sections.section<N>.<leg's type>` (`netlify`,
`cloudflare_pages`), and the older bare string is the primary destination's
(`deploy_target`, Netlify when absent) and no other leg's. The harness
implements it in `leg_custom_domain` rather than importing `deploy.py`, so
it does not judge code with that code. With a custom domain recorded, an
`og:image` on the service's own host fails, named as such. Known limit,
older than this check: `url_from_log` reads only `*.netlify.app` and
`*.pages.dev`, so a Netlify site served only on a custom domain Netlify has
attached is not fetched at all.

**Not on the list, and why.** The folder destination: a deployed folder is
served by Plantoir itself since #850, and verify.sh crawls one through the
app's own server; opening it in two browsers here needs the app binary, so
it is left for a piece that can start it.

**GitHub Pages (#669, ruling 318.5)** is judged as the other two are, in both
scripts: the same files asked for, the same rendered rows in the same browsers,
the same words when something fails. What differs, and why:

- *The ten minutes.* `deploy.py` returns once the website's version file names
  the new version, but a page at its plain address may be a copy up to 10
  minutes old. So the leg polls the front page and the page of runnable code,
  which carries this run's mark, for at most 660 s (`wait_for_github_pages`,
  `Wait-GitHubPages`), setting aside the repository's folder that is put in
  front of a link typed from the top. A website that still shows something
  else fails as "could not be checked", nothing more is asked of it, and the
  rendered check says NOT REACHED with that reason. Rejected: Cloudflare's
  "judging what it does serve", which would call an old page wrong.
- *The input box.* The host obeys no `_headers`, so the page of runnable code
  must NOT be isolated there; a COOP or COEP header is a failure that says the
  premise has moved.
- *The second deploy* must build nothing. Its upload is not judged: GitHub is
  sent one fresh copy each deploy, and the log counts no files.
- *The sharing picture* must be under this website's own folder, since every
  website of one account shares a host.
- *Whose account.* A repository is made in the token's own account, public, and
  a first publish deletes it again. The first publish names it
  `plantoir-pages-test-<surname>` through `section<N>.address.json`, the file
  Roll Over leaves for a section's next new website, and no repository of any
  other name is ever deleted (ruling 302.1). So the run must name the test account in
  `VERIFY_DEPLOY_GITHUB_ACCOUNT`, and the saved token must be that account's;
  otherwise nothing is sent and the host is NOT REACHED, with the reason. A
  teacher's own token is never used, and a course kept for reference is not
  tried there either.
- *No pairing* has a GitHub Pages leg. A run makes three deploys there.

**An answer that says nothing** (none, a 429 or a 5xx) to the asking past a
saved copy is asked for once more at once, on every host, as the browsers'
check does, and a second one fails as "could not be judged". The plain address keeps its
bounded retries, and fails in the same words when its last answer says nothing.

**The self-test** judges the section against a stub in the checker's place
and a stub site on 127.0.0.1, offline: both hosts checked (both engines
required, six expected failures a host counted, the cold visits measured); a
Netlify leg with two failures reads "FAILED before the browser check" though
the browsers passed; a host with no address is NOT REACHED and the checker
runs for the other only; a SKIPPED engine fails each host, asked twice; a
row that fails then passes is passed and named as answered on retry; an
expected failure that stopped is a failure printed under its host; a fixture
page 404 twice is asked again and counted, and one that never answers is a
failure that names it; plus the node test of `expected_failures.mjs` (pins
included). The checker's other judgements have node tests that both scripts
run too, `test_site_path.mjs` among them (a website in a folder of its host,
#669); `scripts/test_verify_deploy_stop.py` fails for a test in
`browser-checks/lib` that a script leaves out with no reason given there.
Since the review: a Node older than 22, or none, fails each host
before the checker runs; a checker that could not run (exit 2) fails after
its re-run; a host whose block never said why is NOT REACHED as "its leg
never ran"; a re-run that fails again is the host's failure with both runs
printed; expected failures off their pinned count fail the host; and the
second deploy's and the sharing card's judgements, six and five cases; and
a host serving an earlier deployment (no run mark) reads FAILED though
the browsers passed. Since the fix review: a second deploy that uploaded
nothing and then exited 1 fails; the sharing card against a recorded custom
domain (on it passes, on the service's own host fails, the bare string the
primary's and no other leg's, a domain for one destination never another's)
and with none recorded (another site's host fails), six cases; and the node
test of `frame_refusals.mjs`, ten cases. 62 passed. Proved
must-fail on copies of the script: with a plain run asking once, with a
leg's failures ignored, with the section running over the legs' entries
instead of the list, and with a skip read as a pass, the matching cases fail
(the counts are in the closing note).

**The Simulation page on a deployed site (#674).** The fixture pages are
`rendered_rows.json` → `pages`, so since #1093 there are thirteen, the
Simulation page (#674) and the Plots page among them, and the `phet` row runs on every host the
section renders (it names no `hosts`). verify-deploy.sh plants no PhET copy:
the section's build downloads the simulation from PhET the way a teacher's
first build does, so a run with PhET unreachable stops at that build
(`phetFences.stop`) rather than skipping the row. The self-test reads the
page count from the file (`rendered_pages | wc -l`) instead of typing it;
typed as 11 it failed two cases the day the twelfth page arrived.

Netlify's policy hashes the simulation's own inline scripts with the rest
(above, "A PhET simulation's inline scripts are hashed too"). Measured
2026-11-14 on a stand-in for Netlify's edge (the policy and isolation
headers as the publish writes them, an inline script added to every
document a browser was sent), Chromium 155 and WebKit 2359: the simulation
started, French, one screen, on an isolated page, and nothing was refused
but the added script, once in the page and once in the simulation's frame.
The clean-page row used to read only the page's own documents, so that
second line was one more than the page's documents could account for, and
the row failed the Simulation page. It now reads every document of the
site's own host that a frame of the page was sent as well (listed before
the page's, so the page's last document still judges the scripts it holds).
Since 597b's second deployed run the badge is judged by where it is refused
(above, "What the badge really is"): each of those documents is read for
Netlify's loader after its `</html>`, and each that carried it accounts for
one refusal in `about:srcdoc`, as a page's own document does. Nothing was
added to `refusedByDesign` for it. A frame document whose own script the
policy does not list still fails, naming it (`test_refused_by_design.mjs`).
Netlify appends its loader to every HTML answer (curl got it), so the
simulation's frame document is expected to carry it and its loader to build
a badge frame of its own. That is measured only on the stand-in, which added
an inline script rather than Netlify's loader. If real Netlify's frame
document carries the loader and no refusal is seen for it, the page fails
"a refusal of the host's script was not seen", and its line names the
documents and where each refusal was said.

What the next credentialed run must show for it, in each engine on both
hosts: `OK: phet` (opened on a real press from the site's own copy, on an
isolated page, the credit line under it); the Simulation page among the
own-host row's EXPECTED pages ("on 12 of 12 pages"); on Netlify the
Simulation page in the clean-page EXPECTED line with a count of 2 (its own
document and the simulation's frame document, each with the loader; say
here if it reads otherwise); on Cloudflare the
clean-page row OK on it. So Netlify's line becomes `41 OK, 0 FAIL, 0
SKIPPED, 8 EXPECTED` where it read 39 OK: one `phet` result an engine.

## The scheduled task never refuses over FOLDER PROBLEMS

Russell's call, and the reasoning travels: *"a slightly inaccurate curriculum map
is a paper cut, an unpublished site update a teacher was counting on is a broken
nose."* Pinned as `siteHealth.scheduledDeployPublishesAnyway` and asserted by a
mac test so it cannot be quietly softened later.

So: publish, then stash what was found for the next time somebody is there. You
already have the shape — `ScheduledDeployCompletion.cs` stashes a completion
sentinel exactly this way. Two properties the mac's version has that any port should
too: the record is CONSUMED when read, so a problem is reported once rather than
every time the app opens; and a CLEAN run clears it, so a problem the teacher has
put right stops being reported.

**That second property is harder than it looks, and this section claimed it
before it was true.** launchd opens the scheduled log with O_APPEND and nothing
rotates or truncates it, so reading the whole file re-finds LAST week's marker
lines every night: the sentinel is rewritten with stale findings forever, and the
"nothing wrong this time" branch becomes unreachable the moment a single problem
has ever been logged. A teacher who fixed the folder would have been told about
it every morning until somebody deleted the log.

The mac now records the log's SIZE before the run and reads only from that offset
afterwards. A task runner that captures output per run may not have this
problem at all — but check rather than assume. And note how it got through: the
test that was supposed to cover it faked the append by rewriting the file, so it
passed against broken code.

One platform difference worth knowing: the mac reads the findings back out of the
scheduled run's LOG FILE rather than from a pipe, because `runScheduled`
deliberately does not capture the child's output — launchd points stdout at that
log and the process inherits it, and an unread pipe is what wedged the
assistant server once. Where a task runner already captures output, use that;
the log-scrape is a workaround for a constraint not every platform shares.

### Links into hidden pages: published as they are, offered afterwards (#379)

The same rule covers the one finding that now has a checklist behind it. A
scheduled deploy whose build finds links into hidden pages publishes AS IS —
nothing the teacher did not choose goes up (Russell's decision 3) — and the
band at the top of the section's page says so the next time the section is
shown or its window becomes key, from the offer file the build left
(`shared-rules.json` → `linksChecklist.offeredWhen`). Only a press of Review…
opens the list (#991). The finding itself is a row on the Problems tab.

### Classes dated after the next class: asked before the deploy, never at half six (#475)

A class page students can see that is dated after the next class day
(`class-planning.json` → `futureDatedClasses`) is asked about BEFORE a deploy
from the section window or the in-app assistant — after the deploy's own
refusals, before anything is stopped or built. Every listed class starts
ticked and a ticked class goes out; the ones the teacher UNTICKS are hidden
(unpublished, through `unpublish_pages`) first, so the preview is left showing
what the deployed site does (#694, Russell's rulings, 2026-10-25). Section ▸
Publish Pages… never asks and records nothing as kept: publishing changes only
the local preview, where a teacher publishes next week's classes precisely to
check them. A scheduled deploy goes out as it is and records the places on the
trail ("deployed with classes dated after the next class") — so a class
published for a preview check goes online at the next scheduled deploy
unasked. Measured for #694 on 2026-11-01: a class published with Publish
Pages…, dated two days after the next class, went out with the scheduled
run's own deploy leg (`deploy.sh EXC2O 1 --to-folder … --non-interactive`,
exit 0, no question), because no launcher reads this rule. An assistant
working from another app is refused before anything runs
(`wording.deployHasClassesDatedLater`) until the question has been answered
once in the window. The whole rule — where it is asked, the order, what each
answer does — is `shared-rules.json` → `classesDatedLater`; the mechanics are
[09 → Classes dated after the next class, at Deploy (#475)](09-mac-app.md).

## The published-pages record (#379)

"A page published before, then hidden again, keeps its date" (Russell's
decision 4 on #379) needs to know what has been on a site students could
reach. Nothing did: a date on the page is on 7,114 of the 7,118 payload pages
that carry a publish flag. So a deploy now RECORDS it
(`file-formats.json` → `publishedPagesRecord`, `visiblePagesList`).

- **The build writes the list.** A build for publishing writes
  `.visible-pages.json` into the section's built output, BESIDE `public/`
  (never inside it, so no destination uploads it) — every page it shows, by
  its place in the course folder, read with the build's own hide rule after
  the How I Teach sweep and the #246 hiding. It is written only after Quartz
  built the site and it was mirrored; a build that fails half way leaves the
  previous list in place, but it has already written a new `.build-id`, so
  nothing is recorded from that list until a build for publishing succeeds. Every build, preview
  or not, first writes `.build-id` beside it; the list carries the id of the
  build that wrote it.
- **Each destination records itself, after its upload succeeded.** `deploy.py`
  adds a fragment `.publish_state/section<N>.published-pages/<UTC stamp>-<netlify|cloudflare>.json`
  after the Netlify delta deploy completed, or after `publish_to_cloudflare`
  returned; `deploy.sh`'s folder branch — which never enters `deploy.py` —
  copies the list itself after rsync succeeded (`record_published_pages`, a
  plain `cp` with a `grep` for the id: no JSON in bash). Each records ONLY
  when the list's id is `.build-id`'s, so a list from an earlier build than the
  site in the folder (a preview has run since) is never recorded.
- **Why fragments, not one file.** `deploy.py` publishes ONE destination per
  run and never sees a folder publish, so "after every destination succeeded"
  cannot be known anywhere (plan review, finding 10). A Netlify success with a
  failed Cloudflare secondary DID put the pages in front of students — recording
  it is the truth — and fragments cannot lose each other when two publishes
  run at once. Readers take the union.
- **Released on every rollover** of the section, whichever website answer the
  teacher gave — its fragments moved into `section<N>.published-pages.previous-<stamp>/`
  — and restored by the rollover's undo — a new year's site has
  published nothing yet (`publishedPagesRecord.releasedWhenASectionRollsOver`).
- **Never fails a publish.** The pages are already out; a record that could
  not be written costs, at worst, one page taking its class's date once.

Tested by `scripts/test_published_pages_record.py` (11: the fragment, an
earlier build's list not recorded, the call after each upload in `main()`, the
folder branch cut out of `deploy.sh` and run under bash, the list beside
`public/` and written only after the site was built, the union read), with
eight mutations run red. `verify-deploy.sh` is owed for this change (the
publishing path moved) and does not yet read the record back.

On Windows, `deploy.ps1` writes the folder half itself (`Record-PublishedPages`;
it copies with PowerShell and never enters `deploy.py`), and the rollover moves
the section's records inside its one Undo step (#949 S7b, `documentation/12`).
`AssistWorkspace.ReleaseSite` was the wrong hook on both platforms: it ran
only for a NEW website (finding 12).

## What a deploy replaced: the machine line (#1071 D1)

Undo Deploy (#1071) puts a website back with the host's own roll-back, so
every deploy leg that succeeds says, on one machine line printed after its
upload and beside `record_published_pages`, which version the destination
showed just before and which one it shows now:

```text wrap
PLANTOIR_DEPLOY_REPLACED: {"destination":"netlify","site":<site id>,"before":<deploy id or null>,"beforeCreated":<ISO 8601 or null>,"after":<new deploy id>}
PLANTOIR_DEPLOY_REPLACED: {"destination":"cloudflare_pages","project":<name>,"before":<deployment id or null>,"after":<new deployment id>}
PLANTOIR_DEPLOY_REPLACED: {"destination":"local_folder","before":null,"after":null,"kept":<dir or null>,"added":[<relative paths, folders after their files>]}
```

- **`before` is read BEFORE the upload** (read after it, it is the new
  one). Netlify: the Site object's `published_deploy` (`id`, `created_at`),
  `GET /sites/{site_id}`, a call of its own just before the manifest.
  Cloudflare: the project's `canonical_deployment.id`,
  `GET /accounts/{account}/pages/projects/{name}`. Both field names were read
  live on the test sites on 2026-12-13 (Netlify also has
  `published_deploy.created_at`; Cloudflare also has `latest_deployment`,
  which is the newest upload, not what is served, so it is not used).
- **`before` is null exactly when nothing was live**: a site or project this
  deploy has just made, or one that shows nothing yet. **`"unknown"`** when
  the host would not answer that one read: the deploy goes ahead as before,
  and the later Undo of that leg is refused, never guessed.
- **`after`**: Netlify's `deploy_id` (the same id printed as " Deploy ID:").
  Cloudflare's is read from wrangler's own machine-readable output:
  `deploy.py` sets `WRANGLER_OUTPUT_FILE_PATH` to a temporary file, and
  `wrangler pages deploy` writes a `pages-deploy-detailed` entry carrying
  `deployment_id` (read in 4.171.1's own source, and seen on 4.158.0 against
  the test project); without that entry, the project's
  `canonical_deployment` after the upload.
- **A failed upload prints no line.**
- **Folder leg (`deploy.sh --to-folder`).** With `--keep-replaced-in <dir>`
  (passed only by the app, D3a, into a hidden place it owns; never a default,
  so a deploy typed in Terminal keeps nothing) every file the copy will
  replace or remove is copied into `<dir>` first, and every folder it will
  remove is made there; `added` lists the files and folders the copy added,
  read from the itemized output already captured. Keeping that fails leaves
  the deploy as it was and says `"kept":null`. Without the flag rsync runs
  exactly as before (`rsync -a --delete --itemize-changes`, once).
  **Rejected: rsync's own `--backup --backup-dir`.** The rsync on this Mac is
  openrsync ("rsync version 2.6.9 compatible", macOS 26), and with `--backup`
  it keeps the replaced files but **does not delete at all**: measured
  2026-12-13, a removed page and a removed folder stayed in the destination,
  so a page a teacher took down would have stayed published. So the files
  are kept from a `--dry-run` read just before the copy. The itemize codes
  differ too (openrsync `>f+++++++` and `cd+++++++`, nine characters; GNU
  rsync 3 `>f+++++++++`, eleven; openrsync `*deleting x`, GNU
  `*deleting   x`), so they are read by shape and both parse.
- **The console never shows it**: `transcriptStripping.machineLines`, one
  rule for every `PLANTOIR_…:` line, with a case for this one. Windows runs
  the same `deploy.py`, and its console drops every such line by the same
  rule; its folder leg is `deploy.ps1`, which prints the same line itself
  (`Copy-SiteToFolder`, with `--keep-replaced-in`).

**The roll-back calls were proved by hand once, on the test sites**
(`ics3u-s1-2026-testing` on both hosts, 2026-12-13): two deploys, then
Netlify `POST /api/v1/sites/{site_id}/deploys/{before}/restore` and
Cloudflare `POST /accounts/{account}/pages/projects/{project}/deployments/{before}/rollback`
made the earlier version live and served it, the same call with `after`
made the later one live again, and each site was put back to the version it
showed when the proof began. The commands and results are in
`windows-app/notes/1071-d1-deploy-says-what-it-replaced.md`.

## Deploys with several destinations

Take the findings from the FIRST leg only. Every destination publishes the same
built site, so a second leg repeats them.

The APP runs a leg per destination itself (`MultiDestinationDeployRunner`),
naming each one (`--target netlify` included, `deployArguments`). A launcher
typed with no destination does the same on its own since #668 (deploy.sh)
and 1.9.3 (deploy.ps1, #739): it runs itself once per saved destination,
keeps going after a leg that fails, and exits with the first failing leg's
code — "Choosing a destination (#668)", and `contracts/app-rules.json` →
`savedDestinations`.

## When a scheduled publish does not get through

Added 2026-09-09. `--non-interactive` stops an overnight publish hanging or
guessing; this is the other half — making sure the teacher finds out.

**The failure it closes.** A scheduled publish runs at half six with the app
closed. Before this, a run that did not get through said so in the section's
own log and nowhere else, so it was indistinguishable from a run that was never
scheduled. That is the shape of *"my site did not update on Tuesday and I do not
know why"*, and it had no answer.

**How the handover works.** The wrapper writes a small record, and the app reads
it — the moment it lands if the teacher is looking at that section, and
otherwise the next time they open it. Since #212 the run also tells the teacher
directly, with a macOS notification, so a teacher who has not opened the app at
all is told too — see "When nobody is looking" below. (Reading it only on opening was all this
did until 2026-09-19; the sub-section "The notice has to arrive while the
teacher is looking" below is what changed, and why it needed a change to the
wrapper as well.) The trail line is a
separate matter and is written by the RUN — see below; this paragraph used to
say the wrapper "runs with nothing of ours loaded", and that was never true on
this side. **The launchd agent runs Plantoir**, which runs the wrapper and then
does its own post-run work.

- The launchd wrapper captures the BUILD's exit code and then each
  destination's. On a non-zero one it writes `~/Library/Application Support/
  Plantoir/scheduled/stopped/<CODE>-section<N>.<folder id>.txt` (the folder
  id since #237 — see "One alarm per working folder") — first line the kind,
  second the destination. It assembles both lines in
  `…/scheduled/<CODE>-section<N>.<folder id>.txt.partial` and **moves** the finished file
  into place; the sub-section below is the whole reason, and it is not a
  tidiness preference.
- **Exit 3 is tested before the general non-zero branch**, because it is also
  non-zero. Three means `NEEDS_AN_ANSWER` and nothing else; anything else is an
  ordinary failure.
- **Which LEG stopped decides the kind, not just the code.** From the BUILD,
  exit 3 is `buildNeededAnAnswer` and any other non-zero code is
  `buildDidNotFinish` (#137); from a DESTINATION, exit 3 is `neededAnAnswer`
  and any other is `didNotFinish`. The table is data —
  `contracts/shared-rules.json` → `scheduledPublishStopped` → `whichKind` —
  and the sections below explain both build kinds.
- The **first** destination that stopped is the one kept. A course can publish
  to several and only one may have gone wrong, so *"it published to the folder
  and not to Netlify"* is the report a teacher makes; overwriting would tell
  them about the last thing rather than the first.
- The record is cleared by a run that got **all** the way through, or by the
  teacher dismissing it.
- **The RUN writes the trail line, not the app, and the record carries no
  "noted" mark at all.** `ScheduledDeploy.runScheduled` calls
  `ScheduledPublishOutcome.noteOnTrail` as soon as the wrapper finishes, so the
  line is written once because the run happens once, and it is dated to when
  the run wrote its record rather than to when anybody read it — otherwise an
  overnight problem is filed under the morning somebody noticed it.

  An earlier draft did have the app note it on opening and mark the record as
  noted, and it was wrong three ways: the mark had to be written back into the
  record, which changed its modification date — the very date the notice shows;
  a teacher who never opened that section, who is exactly the teacher who
  reports that their site did not update, got no line at all; and its premise,
  that nothing of ours is loaded when the wrapper runs, was false. **This page
  described the withdrawn draft as though it were the code until 2026-09-09**,
  which is how the Windows side came to design a `.noted` sidecar against a
  mark this side does not keep.

  **Windows still needs a mark, and that is a real difference rather than a
  copied one.** This paragraph used to say the sidecar existed because writing
  a mark into the record would repeat "the mistake an earlier draft here made
  and undid" — which drew a contrast with a mac behaviour that no longer
  exists. It was written against the stale description above, and #135 is where
  the mac said so.

  The honest version: **this side needs no mark at all**, because the run IS
  Plantoir and writes the line once as it finishes. Windows could not do that
  until parity bundle 3: Task Scheduler then ran plain PowerShell with nothing of
  the app loaded, so the line is written by a sweep when the app next opens.
  Since bundle 3 Task Scheduler starts `Plantoir.exe --run-scheduled-deploy`
  (the task is registered from XML with `DisallowStartIfOnBatteries` false,
  `StopIfGoingOnBatteries` false and `StartWhenAvailable` true), so the run IS
  Plantoir on Windows too; the code still writes the line from the sweep when
  the app next opens (`ScheduledPublishOutcome`), not from the run, and a sweep
  with no memory would write it again every launch. Hence a `.noted` sidecar, kept beside the
  record rather than inside it because the record's modification time is what
  dates the notice. Two platforms, one property — a line per run, dated to the
  run — reached the only way each of them can.

**Where a teacher meets it.** The sentence sits at the top of the section, above
the console — a teacher opening a section after a failed overnight publish is
looking for why their site is out of date, and the console is about what they
are doing now. A warning badge also appears beside that section in the sidebar,
because **a teacher who does not know which section failed cannot open the right
one**, and not knowing is the whole problem. The sentence and the badge appear
at the **same moment**, because since 2026-09-19 both follow one counter — the
section's band is re-read and the sidebar row re-rendered off
`ScheduledPublishWatcher.generation`, in both directions: a run finishing moves
it, and so does the teacher dismissing the notice.

### The notice has to arrive while the teacher is looking

Added 2026-09-19 for [issue
#216](https://github.com/russellgordon/plantoir/issues/216), found in Russell's
hand smoke of the v1.2.0 build. Schedule a deploy a few minutes ahead, stay on
that section, and watch the run finish: **nothing changed on screen** until you
clicked up to the course and back down again. Both places that read the record
read it only when they were built — the section's `.onAppear` and the sidebar
row's own render — and the run is a separate process, so nothing told an open
window that the file had changed. A teacher who stays put was never told.

**The file is the event, so the file is what is watched.**
`ScheduledPublishWatcher` opens one watch on the record folder and moves a
single counter; every observer then re-reads its OWN record. One watcher for the
whole app, not one per window: the folder hangs off the home folder alone, so a
watcher per window would be several watchers and several counters for one global
truth, and a second window's sidebar would go stale. The counter carries no
payload on purpose — two sections finishing in the same millisecond produce one
bump and two correct notices, and a coalesced event is therefore never a lost
one. `workspace.stoppedPublishGeneration`, which until now only Dismiss moved,
was retired into it.

**The measurement that decided the shape of the wrapper.** A watch on a
DIRECTORY fires when an entry is created, removed or renamed. It does *not* fire
when a file that is already there grows. Measured on this Mac (Apple silicon,
APFS, 2026-09-19), with a real vnode source reading the record inside the event
handler exactly as the app does, 40 trials each:

| how the wrapper writes the record | events | first event carried a readable record |
|---|---|---|
| two `echo`s — what it used to do | 1 | **0 of 40** |
| one `printf` of both lines | 1 | **0 of 40** |
| temporary file INSIDE the watched folder, then `mv` | 3 | 2 of the 3 carried nothing |
| temporary file in the PARENT, then `mv` | **1** | **40 of 40** |

The losing shapes lose for one reason: the event is the directory entry being
created, which happens before any bytes are written, and the write that finishes
the file changes no directory entry — so there is no second event to catch it
with. **A watcher shipped against the old wrapper would not have been flaky; it
would have done nothing, every time.** Hence `recordCompletionLines` in
`ScheduledDeploy`, and `ScheduledPublishOutcome.partialRecordURL` beside the
folder rather than in it. `/bin/mv` within one filesystem is `rename(2)`, and
both paths are under Application Support by construction, so the move is atomic.
Nothing about failure changed: the wrapper has no `set -e`, so a failed write
leaves an empty temporary file which `mv` installs, and an empty record reads as
no record — exactly what a failed `echo` produced before.

**A job scheduled by an OLDER build still shows its notice live**, and this is
the part that is easy to skip. The wrapper is written to disk when the section is
scheduled and is not rewritten until it is scheduled again, so a job already
installed keeps writing two `echo`s however this app now generates them. When a
folder event turns up a record that is there but cannot be read yet, the watcher
opens a second watch on **that file** — which does see the completing write —
and closes it as soon as the record reads or goes away. An event, not a timer.
**Rejected:** rewriting every pending job's wrapper at launch. It is more code,
it edits files launchd is about to run — including, unavoidably, one that may be
running at that moment — and it would only ever fix wrappers this app wrote,
where the file watch covers any two-step writer, a record restored from a
backup included.

**Also rejected, and why:**

- **Polling on a timer.** A guessed number either way: fast enough to feel live
  is a filesystem read every second for ever, against an event that happens once
  a day; slow enough to be polite is not "while the teacher is looking". The
  thing being waited for is directly observable.
- **A distributed notification from the run.** `runScheduled` *is* Plantoir and
  could post one. It is a second channel that can disagree with the file, and it
  covers only writers that are Plantoir — not a record removed by hand, not a
  restore, not another window. (Not to be confused with the macOS
  notification the run now sends the TEACHER, #212, below: that one drives
  nothing in the app, and is composed from the record after it is written.)
- **`NSFilePresenter`/`NSFileCoordinator`.** It observes *coordinated* writes,
  and a `mv` from `/bin/bash` is not one. It would never fire at all.
- **FSEvents** needs a dispatch queue too, plus a C callback and an `Unmanaged`
  context, and coalesces with a delay: more Dispatch, three times the code,
  later events. **A raw `kevent()` loop** needs a thread of its own blocked in
  the kernel.
- **Widening the watch** to the findings sentinel beside the record. Genuinely
  worth doing and not here: it raises whether an overnight folder problem should
  throw a dialog at a teacher mid-lesson, which is a product decision.

**A deliberate use of Dispatch**, and it is commented as such where it
lives. (This said "the one use of Dispatch in this app" until #212; it never
was — `AssistMCPServer.serve` parks in `dispatchMain()` — and #212's
`ScheduledDeploy.announceThenLeave` does the same, for the same reason.)
`DispatchSource.makeFileSystemObjectSource` is the kernel's own file-system event source and takes a queue as a required parameter — the queue
is a delivery channel, not somewhere work is thrown. Nothing is deferred,
nothing waits, and the events are consumed with `for await` on the main actor.
Both watches are armed *before* `start()` returns, which is what lets the tests
be deterministic: `ScheduledPublishWatcherTests` has **no sleeps at all** — every
wait is an expectation re-checked when the counter moves, and its seven cases run
in under half a second.

**A preview showing is the state that matters most, and it took a second piece
of work to get right.** The notice first shipped in the base layer of the
section's `ZStack`, underneath the full-bleed web view, and that was recorded
here as deliberate — a band that "waits until the preview closes". It is not
acceptable, and Russell said so the same evening after his smoke test: with a
preview up, all a teacher sees is a green tint bleeding through the toolbar, and
a teacher looking at their preview is exactly who needs telling. That is
[issue #219](https://github.com/russellgordon/plantoir/issues/219).

The band now sits ABOVE the whole stack — one band, in one place, in every
state — and the site takes the room that is left. Two things decided that shape
over the alternatives:

- **The band must not be written twice.** `.safeAreaInset(edge: .top)` on the
  web view, or a second copy of the band inside a cover-layer `VStack`, both put
  it inside the branch that exists only while a preview is up, so the no-preview
  case needs its own copy — two places to keep in step for one sentence.
- **The web view must not move between containers.** It is a live `WKWebView`
  showing a page the teacher has scrolled and navigated; `WebPreviewController`
  owns the instance and `loadIfNeeded` is idempotent, but shifting the view
  between branches as notices come and go is how a page gets thrown away.
  It stays in the one branch it has always been in.

Measured by hand (2026-09-19, dark and light, a real preview showing): with the
band arriving, the page the teacher was on is **100% identical across 5,525
sampled points once shifted down by the band's 57 points** — the same page,
simply moved, not reloaded — and when the record goes, the site's pixels match
what they were before the band arrived, 8,250 of 8,250. (That second half is the
record being REMOVED, which is the watcher's path; pressing Dismiss by hand was
not driven, and the unit test below is what covers it.) What a test can pin is
the same property without a browser: `ProgressViewSizeTests` measures the room
the site is OFFERED, with a stand-in that answers `sizeThatFits` exactly as
`WebPreviewView` does. 720 points with no notice; less with one. On the old
arrangement it was 720 either way, which is the fault stated as a number.

**The toolbar must not take the band's colour, either, and that is a SECOND
mechanism rather than a consequence of the first.** A `.background(_:)` ignores
every safe-area edge by default, so the band's fill reached up into the strip
the window's toolbar sits in — and a toolbar is a translucent material that
samples what is behind it. `.background(bandColour.opacity(0.12),
ignoresSafeAreaEdges: [])` stops the colour at the band's own edges. The band's
LAYOUT was never the problem; the background was.

**Do not delete that `[]` on the strength of a clean screenshot.** Measured by
rendering the content view — which under a full-size content window includes the
strip behind the titlebar — and reading its top rows back: with the default
background the green is painted up there in BOTH the old arrangement and the
new one, and with `ignoresSafeAreaEdges: []` nothing is painted there at all.
Moving the band above the stack did not stop the bleed; this did. Whether the
bleed SHOWS depends on the state of the toolbar's material, which is why it is
hard to catch by eye: two captures of the same shape on the pre-#219 build
disagree, one grey and one green.

Measured after the change, dark and light, with a preview showing and without:
the toolbar above the detail column is identical with a band and without one —
a mean of **(34.7, 34.7, 34.7) in dark and (240.7, 240.7, 240.7) in light**,
over 2,812 points sampled between x = 350 and x = 1090 and y = 6 and y = 44 in
window coordinates.

**And it now sits where it belongs.** In the same smoke Russell found the band
floating in the MIDDLE of an empty window. The cause was that the base layer hugged
its content: measured at 800 × 720, the "No Preview Running" placeholder claimed
189 points and the layer with the notice 246, so the `ZStack` centred it and put
237 points of nothing above the notice. The placeholder (now
`NoPreviewPlaceholderView`) fills the height it is offered, which puts the notice
flush under the toolbar and still centres the placeholder in what is left. **Not
a fixed height** — a rigid height in that column is the failure class issue #211
closed, and `ProgressViewSizeTests` measures both properties side by side. The
console branch had always filled, by way of the `Spacer(minLength: 0)` at the
bottom of `consoleArea`, which is why the notice sat correctly whenever anything
was running and wrongly when nothing was.

### When nobody is looking: a notification from the run (#212)

Added 2026-09-25 for [issue
#212](https://github.com/russellgordon/plantoir/issues/212). Everything above
reaches a teacher who opens the app — and, for a success, opens THAT section.
Russell's case: a publish set for 6:30, the laptop opened at 7:45, and nothing
anywhere said whether it had gone out, *"especially when it did not"*. With the
app closed the band waits unseen; with it open on another section a failure
raises the sidebar's triangle but a success shows nowhere.

**The change: when the run finishes, whatever happened, it sends ONE macOS
notification**, which waits in Notification Center until the teacher reads it.
Its text is the section's own sentence —
`scheduledPublishStopped.sentences.<kind>`, through
`ScheduledPublishOutcome.sentence(for:course:section:)`, the words the band
shows — and nothing else. No title of our own: macOS heads it "Plantoir", and
every sentence already begins with the course and the section, which is also
what survives when a long one (`courseWasBusy` runs to ~300 characters) is cut
short in a banner. No new wording, so nothing for the two apps to keep in step
beyond what the contract already pins; `buildDidNotFinish` and every kind added
later are covered automatically, because the notification reads the record
exactly as the band does. `ScheduledPublishNotice` is the code;
`ScheduledPublishNoticeTests` plays the contract's cases,
`scheduledPublishStopped.notification`.

- **A success is announced too, every time** (Russell's ruling, 2026-09-25).
  `attention` gives a success no sidebar badge — a badge nobody reads by
  Wednesday — and that is unchanged; the notification is how a success now
  reaches a teacher who has not opened the section. A teacher who finds it noisy
  turns Plantoir's notifications off in System Settings, and the band still
  carries it.
- **One per section per working folder, replaced by the next run** — the
  identifier is keyed like the record file (`scheduled-publish.<CODE>.section<N>.<folder id>`
  since #237, so two working folders holding the same section never replace or
  withdraw each other's news; `ScheduledPublishNoticeTests.testTwoWorkingFoldersKeepTheirOwnNotification`),
  so section 1 and section 11 never share one — and **withdrawn when the
  teacher dismisses the band**, so the two never disagree about whether it is still news. A
  successful run that clears an older record does not need to withdraw
  anything: its own notification replaces the old one.
- **The run never asks for permission.** A question at half six is a question
  to nobody, in a process about to exit. It is asked the first time a teacher
  schedules a publish from the scheduling sheet or the app's own assistant —
  never at launch, since most teachers never schedule anything. A run that may
  not post writes why on the trail instead (`scheduled publish notification`,
  in both `ActivityTrail.Event` and `activityTrail.mustRecord`): turned off, not
  allowed yet, or could not be sent. The question writes a line when it goes up
  and another with the answer, because the answer may never come.
- **The post happens BEFORE the job is booted out**, since booting it out ends
  the process — the same ordering rule as the trail line above.
  `ScheduledDeploy.announceThenLeave` does it for both the ordinary finish and a
  stand-down (`tooLateToRun`, `courseWasBusy`). It keeps the process alive with
  `dispatchMain()`, the deliberate exception `AssistMCPServer.serve` already
  makes: the function is synchronous, never returns, runs inside `App.init`
  before any run loop exists, and the notification centre only answers
  asynchronously.
- **The wait is bounded at ten seconds, and the bound is REAL.** The first plan
  raced the post against a sleep in a task group. A task group does not return
  until every child has finished, and cancelling a child only sets a flag that
  `UNUserNotificationCenter.add` never looks at — so a notification service that
  never answered would have held the finished run, and its launchd job, for
  ever, while a test whose stand-in honoured cancellation passed. It is now an
  unstructured race that resumes the caller exactly once and leaves the loser
  behind for `exit` to take. `testAPostThatNeverAnswersIsLeftBehindAtTheCeiling`
  uses a stand-in that ignores cancellation, and fails (times out) on the
  task-group shape — proved by putting that shape back.
- **The suite never reaches the real notification centre.** The test host IS
  Plantoir.app, the bundle whose permission this reads, so a test that reached
  it could put the permission question on the screen of the Mac running the
  suite and make whatever was clicked Plantoir's real setting.
  `ScheduledPublishNotice.poster` is `QuietNotifications` (does nothing) under
  the suite, `SystemNotifications` refuses there as well, and
  `AppDelegate` sets no notification delegate under the suite.

**Measured first, on this Mac** (2026-09-25; Apple silicon, macOS 26; the Debug
bundle built into a scratch DerivedData, never the Dock's copy), because none of
the design is worth anything if a launchd-started Plantoir cannot post. A
throwaway LaunchAgent under its own label ran
`Plantoir.app/Contents/MacOS/Plantoir --run-scheduled-deploy <a no-op script>`
through `launchctl bootstrap` and `kickstart`, with a temporary probe (never
committed) posting from the run's own tail exactly where the announcement now
sits; the last row is the finished code, run the same way:

| what | result |
|---|---|
| permission before anything asked | `notDetermined` |
| a post while `notDetermined` | `add` succeeded and it was listed as delivered, but **no banner appeared** — which is why "not asked yet" is its own trail line rather than a post |
| asking FROM the launchd run | the question appeared as a notification ("“Plantoir” Notifications", with Allow / Don't Allow); the answer came back when it was pressed, 22 s later |
| posting from the launchd run, allowed, 3 trials | a banner headed "Plantoir" each time, **3 of 3**; `add` returned in 3–9 ms; the whole exchange 0.04–0.13 s |
| replace: three runs posting one section's identifier, each its own process | **one** entry left, carrying the third run's text |
| withdraw from ANOTHER process — a launchd run, and a copy opened by LaunchServices the way the Dock opens it | removed, **0** left |
| **the shipped code, end to end**: the real `--run-scheduled-deploy … --scheduled-section` path under a throwaway LaunchAgent, its script writing a `succeeded` record and then a `did not finish` one | the section's sentence as a banner each time, the second replacing the first; each run finished in about a second and exited 0 |

The launchd run is a separate process from any open window and shares only the
bundle identifier, which is what permission, replacement and withdrawal are all
keyed by. Three banners appeared while another copy of Plantoir was running (not
in front), so a running app does not swallow them. **Not measured**: the app IN
FRONT when the run posts (the `willPresent` delegate in `AppDelegate` answers
`[.banner, .list]` for that case, as Apple documents it is asked); the screen
locked, and a Focus on. With the screen locked macOS's default "Show previews:
When Unlocked" hides the text, so nothing here promises the lock screen — what
matters is that the notification is waiting in Notification Center. **The
permission this measurement granted is real**: Plantoir on this Mac is now
allowed to send notifications (System Settings → Notifications → Plantoir turns
it off).

**What a teacher who says no, or never answers, gets.** Nothing new: the band
and the triangle are unchanged, and every run writes "turned off" (or "not
given permission yet") on the trail. Nothing in the app asks again — macOS would
not show the question twice — so the fix is System Settings → Notifications →
Plantoir. A question that is ignored, or arrives under a Focus, sits unanswered
in Notification Center; permission stays not-yet-asked, the next schedule from
the app puts the question again (whether macOS shows it a second time while the
first is unanswered was not measured), and the first trail line says a question
was put.

**Rejected, and recorded so they are not proposed again:**

- **Asking permission from the run.** A prompt at half six to nobody.
- **`.provisional` authorisation** (no question; delivered quietly into
  Notification Center only). It would spare the question and deliver exactly
  where a teacher does not look before class: no banner at 7:45 is the silence
  this closes. A teacher who chooses "Deliver Quietly" themselves gets that, and
  the code reads their provisional answer as allowed.
- **The app posting on its next activation.** Misses the app-closed case — the
  case #212 is about — and needs an "announced" marker, which must not live in
  the record (rewriting it re-dates the notice).
- **Sound, a Dock badge, `.timeSensitive`.** A chime at half six in a quiet
  house for news; a badge is the success badge `attention` decided against; and
  breaking through a Focus for a publish needs an entitlement and is Russell's
  call, not ours. The question asks for alerts only.
- **A title of our own.** It would repeat the sentence's course and section.
- ~~**Click-to-open the section.**~~ Deferred here, and done by #306 — see
  "Clicking the notification opens the section (#306)" below.

**Known limits, stated rather than coded for:**

- **A teacher who only ever schedules through an outside assistant** (Claude
  Code, over `--mcp-stdio`) is never asked, so never notified, and every run's
  line says permission was not given yet. That process has no window, so the
  question would appear with nothing on screen to say why. It ends the first
  time they schedule anything from the app itself.
- **A run whose wrapper could not be started at all** (`runScheduled`'s `catch`)
  writes no record, so nothing is announced — the silence that existed before,
  not a new one.
- **A job scheduled before v1.2.0** names no section, writes no record, and
  announces nothing. A job scheduled by a build from BEFORE this change is
  announced like any other: announcing is in the app binary, not in the
  wrapper, so any record, whoever wrote it, is announced.
- **The Debug copy and an installed copy share one bundle identifier**, so one
  permission covers both; a click on a notification with the app quit opens
  whichever copy Launch Services prefers. Since #306 that matters more: an
  installed copy from before #306 has no click handling, so the click only
  brings it forward. The trail's launch line records the bundle path, which
  says which copy a click started.

**Windows** matches the rule (the contract's `notification` cases), and the
delivery is theirs: their run is `Plantoir.exe --run-scheduled-deploy`,
started by Task Scheduler with no window, which runs the PowerShell wrapper
(since bundle 3; before that it was the wrapper alone, with no app process),
so a toast must be attributed to Plantoir's own application
identity, and toasts need no permission question — only the contract's
`allowed` and `notAllowed` rows apply there. `platformDifferences.owed` carries
it; GitHub #212 carries the ask. Windows' toast shipped with #324 and **posted
nothing until #448** (2026-10-04): its toast step read the job file after the
run, and the run's own one-shot clearing had deleted it. What the toast needs
is now read before the run; `documentation/12-windows-app.md` → "The
scheduled-publish toast (#324)" has the measurement and the fix. The mac's
`announceThenLeave` posts before the job is booted out, so it never had this
shape. Since #464 (v1.4.4) dismissing the section's band in Windows' app
withdraws the toast, as on the mac, and that was measured across the two
processes; same section of doc 12.

### Clicking the notification opens the section (#306)

Until #306 a click on the notification from "When nobody is looking" only
brought Plantoir forward, on whatever it had last shown. A teacher who read
"ICS3U Section 2 was not published" then had to find the section by hand. Now
the click shows **that section**. The rule is data, in
`contracts/shared-rules.json` → `scheduledPublishStopped.notification.onClick`
(its `rule`, seventeen `cases` and ten `rejected`). What follows is the reasoning
and the mechanics.

**What the notification carries.** The working folder's path, the course and
the section, in its `userInfo` (`NotificationClickTarget`, keys `v`,
`workingFolder`, `course`, `section`; plist strings and an integer only,
because a value that is not a property-list type makes macOS refuse the whole
notification). The identifier alone is not enough: its last segment is the
folder's id since #237, and that id is a hash, so it names no path. The run knows
the path because its course directory is `<folder>/courses/<CODE>`
(`ScheduledDeploy.workingFolderURL(forCourseDirectory:)`, the same step
`folderIDForRun` takes, so the id and the path cannot disagree; a test pins
it). The path is never shown and never written on the trail. It lives in the
teacher's own notification database with the notification. A notification
with no target, or of another `v`, names nothing, and its click only brings
Plantoir forward.

**Who answers the click.** Only a GUI copy of Plantoir. The run itself is
Plantoir under `--run-scheduled-deploy`, with no `NSApplication` and no
notification delegate. `AppDelegate` sets the delegate in
`applicationWillFinishLaunching`, which is early enough for a click that
launches the app, and `userNotificationCenter(_:didReceive:)` does one thing:
it asks `NotificationClickTarget.requested` whether this is a plain click
(`UNNotificationDefaultActionIdentifier`) on a `scheduled-publish.` identifier,
and hands the target to `SectionFromNotification.receive`. Both filters live
in the tested type, not in the delegate.

**The rule, in the order `SectionFromNotification.decide` applies it** (pure,
and the contract's cases are played against it, then again through the router
with real folders):

1. The notification names nothing → Plantoir comes forward. One trail line,
   with no course.
2. Its working folder is not there any more → Plantoir comes forward. No
   window is opened and none is pointed anywhere. Nothing is said on screen:
   the notification already said how the publish went, and a folder gone at
   launch is #311's sentence.
3. The app is still opening its first window, or any window is still finding
   its folder → **wait** (below).
4. A window is already on that folder → the one nearest the FRONT (not "the
   key window": when a notification is clicked Plantoir is not the active app,
   so none of its windows is key; `NSApp.orderedWindows`, then any window not on
   screen in the order the windows appeared). It is brought forward
   (deminiaturised if needed) and the section is selected with its course
   unfolded. A window that is **busy** is skipped: a sheet is attached, a course
   is being renamed in place, or the app is running a modal dialog attached to no
   window (`NSApp.modalWindow`: an open panel, the quit question), which makes
   every window busy. If every window on the folder is busy, the
   front one is brought forward with its selection left alone. A selection change
   moves the keyboard, and a rename field commits whatever was typed when it
   loses focus (#293).
5. Else a window with **no folder** (the picker, and not busy) takes the folder,
   through `reopen(_:occasion:)` with the occasion
   `.scheduledPublishNotification`. That is #311's one route for a window taking
   a folder it did not choose, so a folder in the Trash or out of the builder's
   reach is said on the picker the way a remembered one is. Its trail line is
   `working folder reopened`, whose `carries` names the occasion. When `reopen`
   refuses it, the click's own line says the folder "could not be opened here"
   (never "gone": the folder exists, and the reason is on the reopen line).
6. Else **a new window** opens on the folder, but only when #290's check
   (`WorkingFolderReach.refusal`) lets a window open there. A new window takes
   its folder through `adoptRestoredPath`, which does not check. So a folder out
   of the builder's reach is refused HERE, and the click only brings Plantoir
   forward with the "could not be opened here" line (a mac-only case). Such a
   folder is also the likeliest to have a failed run to click on (#221). A window
   on ANOTHER working folder is never pointed elsewhere.
7. The section is not in the folder (course renamed, section archived) → the
   window from 4, 5 or 6 is shown with its selection left as it was. It is not
   guessed at.
8. Clicking changes nothing else. The record, the band and the sidebar's
   triangle stay until Dismiss. macOS removing the clicked notification from
   Notification Center is macOS's own doing.

**Waiting is an event, never a timer.** A click that launches Plantoir can
arrive before its first window exists, and a restored window takes its folder a
moment after it appears. Deciding early would either open a second window
beside the one launch is about to show, or put the section's folder into a
window about to be given its remembered one. So the router PARKS the click
while it has seen no window settle (`hasSeenAWindowSettle`) or while any window
has `hasSettledItsFolder == false`. The one exception: a launch that a
notification started (`NSApplication.launchUserNotificationUserInfoKey`) and
that FINISHED with no window registered. Nothing is about to appear then, so
`applicationDidFinishLaunching` decides the click at once
(`SectionFromNotification.launchFinished`), opening the window through the File
menu's New Window item because no window has installed `openWindow`. Whether a
notification launch shows SwiftUI's window at all is unmeasured, which is why
this exists. Otherwise the router decides again inside
`WindowSettling.windowSettled`, which #311's `WorkspaceModel.settleItsFolder()`
calls exactly once per window, whichever way the window got its folder. That is
the invariant any future way of giving a window its folder must keep: end in
`settleItsFolder()`, or a parked click waits for nothing. A click still parked
when the app resigns active is dropped (`forgetPendingRequest`), together with
the folder it set aside for a new window. A newer click replaces an older one
still waiting.

**The new window never shows the wrong folder first.** Before opening it, the
router sets `WorkspaceModel.folderForNextNewWindow`, the field #311 added for
the assistant. `adoptFolderForNewWindow` takes it FIRST, before the launch-time
claims wait (`WindowStartRule.start` → `.requested`). The window settles on it
before its first frame, and a settled window never claims a remembered entry
(#311's one decision per window). So a click's window at launch, with claims
still open and a remembered window left unclaimed, ends on the section's folder
and leaves the entry alone (`testTheClicksWindowTakesItsFolderWhileClaimsAreOpen`).
The field is cleared whenever the click is finished or dropped, so it cannot
leak into the next ⌘N. The opener is `openWindow(id: "main")`, installed by
every `WindowRootView` in `onAppear`.

**Per app state:**

| At the click | What happens |
|---|---|
| Running, a window on that folder | That window (the front one of several) shows the section. |
| Running, windows only on other folders | A second window opens on the section's folder; the teacher's window is untouched. |
| Running, no windows open | A window opens on the folder. |
| Quit, nothing to reopen (fresh account) | Launch shows one window; it settles on the picker; the click is decided then and the picker takes the folder. |
| Quit, #311 reopens the SAME folder | The reopened window settles, then shows the section. |
| Quit, #311 reopens a DIFFERENT folder | That window is left exactly as #311 put it, and a second window opens on the section's folder, in front. Nothing restored is thrown away, and the next launch remembers both. |
| Folder gone, any state | Only comes forward. With the app quit, launch proceeds as it would from the Dock. |

**The trail.** One line per click on the existing event `scheduled publish
notification`, with the `COURSE/N · ` prefix whenever the notification named a
section. The words are the contract's `trailSays`, one per outcome
(`SectionFromNotification.Outcome`). No new event (rejected: the same
notification, the same story). **No line at all** after a click means the click
never reached a copy of Plantoir that handles clicks. The launch line's bundle
path says which copy was started (see the Debug/installed limit above).

**Measured, and not.** Unit tests play every case through the real settle
hook, with real working folders on disk, real window models and the real
`reopen`. One test covers a window path spelled `/var` against the run's
`/private/var`, compared through `FolderIdentity.isSameFolder`. Another covers
the content handed to macOS round-tripped through a binary property list. What a
real click does in each app state was **not** measured here: it needs a real
notification and a person to click it, and posting one to Russell's account was
ruled out. These are on Russell's list in the piece's hand-over:

- a click with the app running on the same folder, on another folder, and quit;
- a click on section 1's notification while section 2's run is still going
  and the GUI is quit. Launch Services may hand the click to the running run
  process, which has no delegate and would lose it silently. If it does, the
  mitigation is a minimal delegate in the run that opens the GUI copy
  (`NSWorkspace.openApplication`), decided after measuring, not built blind;
- the #311 restore ordering (a click that launches the app with two windows
  remembered), and before it the plainer question: with the default "Close
  windows when quitting", quit, click, and check whether ANY window appears. If
  none does, the File ▸ New Window fallback above is what should open one —
  and since #457 it can: until v1.5.0 ⌘N sat in a nested File ▸ New ▸
  submenu, the fallback's one-level lookup found nothing, and the click parked
  instead (the #457 plan review, measured; `SectionFromNotification.newWindowMenuItem`,
  pinned by `MenuBarTreeTests.testTheNotificationsNewWindowOpenerFindsNewWindow`);
- that `openWindow` captured from a window that has since closed still opens
  one (the "no windows open" row). The fallback, if not, is the App-level
  `@Environment(\.openWindow)`.

**Windows** owes the same rule (every case but the four `appliesOn: ["mac"]`:
three waits, which exist because the mac's windows find their folders a moment
after they appear, while Windows builds its remembered windows synchronously in
`OnLaunched`, and the reach case, because #290's check is mac-only). The toast itself (#212's Windows half) comes first. The toast's
launch arguments carry the path, course and section. A cold start routes in
`OnLaunched` after the remembered windows exist. An unpackaged app's toast
activation can start a SECOND process, which must hand its arguments to the
first. Nothing on that side reads `notification` yet, so `onClick` is unrun
there, not red.

### A build that stopped for a question is its own outcome

Proposed from Windows as [issue
#132](https://github.com/russellgordon/plantoir/issues/132) and adopted here on
2026-09-09. **A scheduled publish builds before it publishes**, and since
`--non-interactive` the build can refuse: `preview.sh` has one question of its
own — the 'Open' course-code guard — and refuses it with the same exit 3
`deploy.py` uses. Nothing has been contacted at that point.

This side already recorded that run, and recorded it as the wrong thing. It was
`neededAnAnswer` with `buildDestinationName` standing in for a destination, so
the teacher read:

> …it stopped because publishing to **your website (it could not be built)**
> needed an answer nobody was there to give. **Publish** this section once
> yourself…

Both halves are wrong. It names a destination nothing had contacted, and it
sends the teacher to the button that does not ask the question. The fourth kind
says neither:

> …it stopped **before it started**, because building the pages needed an
> answer nobody was there to give. **Preview** this section once yourself,
> answer the question, and it can publish on its own after that.

**Rejected, and recorded so it is not proposed again:** filling the destination
in with the section's first configured one. It reads correctly and it is false.

**No fourth trail event.** It files under `scheduled publish needed an answer`,
which is about a question going unasked — which is what happened. A fourth
event would put a distinction on the trail that means nothing to the person
reading it. The line names no destination, and
`activityTrail.mustRecord` → that event's `carries` says so.

**The record's second line is still written and never shown.** Every record has
one shape — the kind, then a name — because it is a shell script writing two
`echo` lines at half six, and `stopped(inHomeFolder:course:section:)` refuses a
record whose second line is empty. Since #137 (below) neither build kind shows
it; until then a build that failed OUTRIGHT still put that name in the
teacher's sentence.

**A section already scheduled keeps the wrapper it was scheduled with.**
`oneShotCommand` is called from `scheduleDeploy` and nowhere else, and nothing
rewrites an existing `<CODE>.section<N>.sh` on launch the way the app refreshes
the launchers. So a teacher with a publish already pending when they update
reads the old sentence once, for that run. Records already on disk stay
readable — the old kind is still a kind — which is why the fix could be made
without a migration.

### …and so is a build that failed outright (#137)

Decided by Russell on 2026-09-23 (GitHub
[#137](https://github.com/russellgordon/plantoir/issues/137)) and landed on the
mac 2026-09-25. A scheduled publish whose BUILD exits non-zero with any code
but 3 — a page Quartz cannot build, a build launcher that could not run — used
to be recorded as `didNotFinish`, the kind a DESTINATION gets. On the mac the
record's destination line was `buildDestinationName`, and `didNotFinish`'s
sentence put that phrase where a destination goes — so the teacher read that
publishing to something that is not a destination had stopped, and was sent to
**Publish**. On Windows the wrapper joins every configured destination instead,
so a teacher read that publishing to Netlify and Cloudflare Pages stopped when
neither had been contacted — the shape #132 had already recorded as REJECTED.

It is now its own kind, `buildDidNotFinish`, and its sentence is
`scheduledPublishStopped.sentences.buildDidNotFinish` — Russell's starting
wording, used verbatim and his to polish. It names **no destination** and sends
the teacher to **Preview**, because previewing is what rebuilds the pages and
shows the build's output; its last clause echoes
`AssistWording.couldNotBuildBeforeDeploying`, the assistant's sentence for the
same failure. The badge is unchanged (it needs attention, like every failure).
The trail line files under the existing `scheduled publish did not finish`
event — the run did not finish, which is what that event is about — and names
no destination; `activityTrail.mustRecord` → that event's `carries` says so.
No new event.

**The wrapper's test is "not 3", never "is 1".** `preview.sh` itself exits
only 0, 1 and 3, but a build that never ran exits with whatever stopped it:
127 from bash for a launcher that could not be run, 143 or 137 for a signal,
125 from Docker. Every one of those means no pages were built and nothing was
contacted, which is the only claim the sentence makes. The contract's
`whichKind.cases` carries a 127 row precisely so a port that tests `-eq 1`
fails there.

**Rejected, and recorded so they are not proposed again:**

- **Merging the two build kinds** into one. It loses what `buildNeededAnAnswer`
  promises — answer the question once and the section publishes on its own
  after that — which is true of a question and false of a broken page.
- **Leaving it.** It pointed at the wrong button and named a place nobody
  contacted.
- **Rewording `didNotFinish` to cover both.** A sentence that fits "Netlify
  refused your token" and "your pages would not build" names neither the place
  nor the fix.
- **Telling the two apart in the app by the record's destination text**
  (`destination == buildDestinationName`). That makes a display string carry
  meaning, and it could then never be reworded.
- **Renaming `buildDestinationName`** now that nobody sees it (the issue
  floated "the pages could not be built"). Only a person opening the record in
  TextEdit would notice, the record format is platform-local, and keeping the
  value means a record from a wrapper scheduled before #137 and one from after
  differ only in the kind line.
- **A read-side shim** mapping an old `(did not finish, buildDestinationName)`
  record to the new kind. It is the display-string inference above, bought for
  one run's wording.

**Known limits, stated rather than coded for:**

- **A section already scheduled keeps its old wrapper**, as it did for #132:
  `oneShotCommand` runs only when a deploy is scheduled, and nothing rewrites a
  pending one. Its one remaining run records a failed build as `didNotFinish`
  and the teacher reads the old sentence once. Records already on disk stay
  readable.
- **A build that fails INSIDE a destination's own rebuild** reaches the
  wrapper as that destination's exit 1 and is still `didNotFinish` naming the
  destination, because the exit code is all the wrapper has. Two such rebuilds
  exist. `deploy.py` rebuilds for production whenever the built site's
  `baseUrl` is not the destination's address (`ensure_base_url_and_rebuild`) —
  on a first publish to an address, or after the address changes — and,
  **unmeasured but very likely, on EVERY run of a course that publishes to two
  destinations with different addresses** (Netlify AND Cloudflare Pages, say):
  the site is built for one address, and the next destination finds the other
  one baked in and rebuilds for its own. So that one stays reachable whatever
  happens to #136, and for such a course it is not a first-publish corner.
  **Measured, and ruled, on #799 (2026-11-13):** each site carries its OWN
  address (Russell), so such a course builds once per host on every deploy,
  even with nothing changed: 1, 3 and 5 builds over three unchanged deploys
  of a Netlify course with a Cloudflare destination too, against 1, 2 and 3
  before #799, when the Cloudflare leg rebuilt for an address its rebuild
  never got and the Cloudflare site carried the Netlify address. Accepted.
  The cost on the Lenovo 20QES70500 (i5-8365U, 16 GB): the one extra
  Cloudflare rebuild measured at the director's gate (`verify-deploy.ps1`'s
  log) took 69 s, and a section's rebuild there takes 12 to 74 s (05 →
  "Known extra builds"). Since #799 a
  destination is also built for its own custom domain when the course records
  one (05 → "On Windows (#799)"). Since #746 the same function also rebuilds a site an earlier version of Plantoir built (and `deploy.sh` runs `preview.sh --build-only` for it before any destination), once per section after an update. And both `deploy.py` and `deploy.sh` rebuild a site they
  find carrying the preview's live-reload client — reachable in a scheduled run
  only while the wrapper's is-the-site-stale check is narrower than the
  launchers' (the gap described under "How it is tested" below,
  [#136](https://github.com/russellgordon/plantoir/issues/136)). Whichever of
  #136 and #137 lands second re-reads this paragraph. Giving a destination's
  rebuild its own exit code was rejected there as a launcher contract change
  Windows shares.
- **A failure that was only passing** — Docker or Colima not answering, the
  build stopped by a signal — is `buildDidNotFinish` too. The teacher previews,
  it simply works, and "the reason will be in that section's window" is then not
  literally true: there is no reason left to see. Accepted: Preview is still the
  right thing to do, and it is strictly better than a destination nobody
  contacted.
- **An older build of the app reading a new record** does not recognise the
  kind and treats the record as half-written (`record(at:)` returns `nil`).
  Only reachable by downgrading, and true of every kind added since #132.

### The two widenings, and what still differs between the platforms

Recorded in `contracts/shared-rules.json` → `scheduledPublishStopped`
→ `platformDifferences`, which is where the two apps are compared.

Russell decided both on 2026-09-09, and both are now on **both** platforms
(Windows landed them the same day, GitHub issue #130):

1. **ANY failed scheduled publish is recorded, not only "needed an answer".**
   A teacher should learn their overnight publish did not happen whatever the
   reason — a revoked token, a network that was down — because **the silence is
   the complaint, not the cause**. Recording only exit 3 leaves an ordinary
   overnight failure just as silent as before, which is the same complaint in a
   different coat.
2. **The teacher can dismiss it.** Clearing only on a successful run leaves the
   message standing after somebody has already fixed the problem by hand, and
   the next scheduled run that would clear it could be a week away.

**The fourth outcome is on both sides too**, as of the same day —
`buildNeededAnAnswer`, proposed to the contract from Windows and adopted here
in issue #132's work, described in full in the section above. That sentence
used to end "this suite is red on `kinds`/`sentences` until the mac adopts it",
which was true when it was written on the Windows branch and stopped being true
the moment these two merged.

**`buildDidNotFinish` was on the mac only from 2026-09-25** (#137, above) until
Windows adopted it on 2026-09-30 (bundle 3, [#297](https://github.com/russellgordon/plantoir/issues/297)):
its wrapper now records a build that exits with any code but 3 as
`buildDidNotFinish` with no destination, and `whichKind.cases` run through the
real generated wrapper. Windows records `tooLateToRun`, `courseWasBusy` and
`couldNotRunAsSetNow` too since the same day — see "On Windows since bundle 3"
below.

**One difference remains, and it is deliberate: who writes the trail line,
which cannot be the same on both.** Here the
launchd agent runs Plantoir, so the RUN writes it, as the `trail` key describes.
On Windows Task Scheduler ran plain PowerShell with no app process alive, so
that side sweeps every record when the app next opens — and, since bundle 3,
the moment a record lands while the app is open (#218) — dating each line from
the record rather than from the reading. (Since bundle 3 the Windows run IS
Plantoir, headless, and writes its own `waited` and `read the course's
settings` lines directly; the outcome lines stay with the sweep so they have
one writer.) Writing it from the wrapper's own shell was
rejected there for the same reason it was rejected here — see below. The
property the contract is actually asking for survives either way: **a teacher
who never opens the failed section still gets the line**, and that teacher is
precisely the one who writes in to say their site did not update.

### What was rejected

**Writing the trail from the wrapper's own shell.** Not because nothing of
ours is loaded — Plantoir runs the wrapper — but because a shell script
appending to the trail would put the line's format in a second home, in
generated bash, where nothing tests it and `LogRedactor` does not reach. That
is the one thing that must not be reimplemented: it is what keeps a teacher's
own words off the trail. The app writes the line itself the moment the wrapper
returns, which has the same property the wrapper would have had — a teacher who
never opens the section still gets it.

**Naming the question on the trail.** The question's text comes from a
launcher's console; a line naming a credential prompt would put a teacher's own
words there. The trail carries the course, the section and the destination that
stopped — or, when the BUILD stopped, that it stopped before any destination
was reached, because none was.

**Clearing the record inside the destination loop.** A course publishing to two
places whose Netlify leg stopped and whose folder leg succeeded would have had
the note cleared by the second leg. It is cleared only after every destination
has run, and only when every one succeeded.

### How it is tested, and the honest limit

**A question carries its name (#1019).** The app sets `PLANTOIR_RUN_BY_APP=1` on
every script it runs (`HelperPrograms.environment`; on Windows
`LauncherEnvironment`). Under it, directly before
each question, a script prints `PLANTOIR_QUESTION: <id> <json>`, which the
console never shows. The ids, their facts and who answers each are
`contracts/app-rules.json` → `scriptQuestions`. A question the app has no answer
for (a course code ending in a zero with no such course here, a run without a backup, the token question
of Settings asked on a terminal) stops there with exit 3; the others are read
as before, from the app's sheet or from New Course's saved settings. When the
app comes to settle one before the run, its row moves to `nobody` and the script
stops there too. A row with `alreadyHeld` is one whose answer the teacher may
have given in a sheet before it is asked: the last name and the website address,
chosen at Deploy (`contracts/shared-rules.json` → `websiteAddress`), and the unit
plans' password. The app then types it, and the script does not know the
difference. In a launcher the line is `name_the_question`, called by
`assert_can_ask`; in Python it is `machine_line.ask`, the only place a script
calls `input()`. By hand in Terminal nothing changes. The variable is passed on
to the website builder by name (`docker exec -e`), or `deploy.py`,
`share_plan.py` and `setup_course.py` would not see it.
`scripts/test_script_questions.py` finds any question without a name.

On the mac `ScriptRunner` reads the line (`NamedQuestion`). `siteName` and
`siteNameConflict` open the website address sheet at once, by name; every other
question is still recognised by its words after three quiet seconds. An answer
given beforehand is typed when the question's WORDS arrive, not on its line:
Python's `getpass` throws away anything typed before its prompt.

**At Deploy on the mac (#1019).** `WebsiteAddressAtDeploy.sheet` says which sheet
a deploy opens first: `atDeploy` when Netlify is among the saved destinations and
`netlifyRecordADeployReads` finds no record; `lastNameOnly` when Cloudflare Pages
or GitHub Pages is about to name a website and `profile.json` holds no last name;
otherwise none. The order is the deploy's own refusals, this sheet, the question
about classes dated later, then the preview is stopped. The Deploy button, the
menu's Deploy and the in-app assistant's deploy ask it; an outside assistant's
and a scheduled deploy never do. The answers (`AnswersAtDeploy`) are passed to
`MultiDestinationDeployRunner.run`, which holds them on each place's own runner
before its first run: the last name everywhere, the address for Netlify. Each
place is a run of the script, so each types an answer once, and a second ask at
the same place goes to the teacher. The app never writes `profile.json`.

On Windows the line is `Write-QuestionName`, called by `Assert-CanAsk` in
`deploy.ps1` and `preview.ps1` and directly in `setup.ps1`. `preview.ps1` has one
question the Mac does not ask, a section missing from the course's settings; it
stops too. The shared Python inherits the variable, since nothing stands between
it and the launcher. `ScriptQuestionsContractTests` holds the three launchers.

`ScheduledPublishOutcomeTests` **runs the generated shell** rather than reading
it — a stub workspace, the real script through `/bin/bash`, and then a look at
the file it left. A test that only asserts the generated TEXT proves the string
is what we meant to write and nothing about what bash does with it.
`testEveryLegAndExitCodeIsFiledAsTheContractSays` plays every
`scheduledPublishStopped.whichKind` case that way — which leg stopped, with
which code — and checks the kind, whether the sentence names the record's
destination, and whether the run counts as published; Windows runs the same
cases against its own wrapper.

The limit worth stating: those runs use **stub launchers** that exit with a
chosen code. That the real `deploy.sh` exits 3 in the states we think it does is
proved separately — by `scripts/test_deploy_non_interactive.py`, which reads the
launcher, and since 2026-09-09 by `scripts/test_deploy_sh_questions.py`, which
RUNS it to each of the four questions it can ask and checks the refusal is
visible as well as the code being 3 — and end to end only by
`verify-deploy.sh`, which publishes to real Netlify. The BUILD leg's exit 3 is
proved the same way from the same date, by
`scripts/test_preview_sh_questions.py`, which runs `preview.sh` to its one
question — including in the flag ORDER the launchd wrapper writes, which is
the shape a parser bug would hide.

**One narrow path could produce the sentence #132 removed**, and it was closed
by [issue #136](https://github.com/russellgordon/plantoir/issues/136) on
2026-09-25. **Publishing to a FOLDER, and only to a folder**, reruns the build
itself: `deploy.sh` greps the section's whole `public/` tree for
the live-reload client (`site_carries_preview_client`, #291) and, finding it, runs `preview.sh --build-only` and passes its
exit 3 straight through (`deploy.sh:472` opens the `TO_FOLDER` branch the rerun
sits in). The wrapper could only see that as the folder's own question, because
the exit code is the only thing it gets. Netlify and Cloudflare do not reach it
at all — they go through `deploy.py`, whose `rebuild_for_production` runs
`build_site.py` directly, asks nothing, and fails with 1, so those land in
`didNotFinish` naming the destination, which is honest.

Reaching the folder case needed the wrapper to have skipped its own build, and
that was possible because the wrapper's staleness check — `BuildFreshness.
needsRebuild` written out in shell — looked at `index.html` **alone**, while
`deploy.sh` greps the tree: a clean front page in front of a stale preview page
got through. Both checks now read the whole tree, from
`contracts/app-rules.json` → `buildFreshness.previewBuild` (see "One rule, six
readers" above), so whenever `deploy.sh` would rerun the build, the wrapper
has already built, and a question there is recorded as the build's.
`ScheduledPublishOutcomeTests.testABuildQuestionBehindACleanFrontPageIsTheBuildsNotTheFolders`
runs that state through the generated shell with a stand-in `deploy.sh` that
does what the real one does. The rerun is now reached only from the command
line. Giving the rebuild its own exit code was rejected as a launcher contract
change Windows shares.

## A course kept for reference is never deployed — fifteen doors, one rule

> **Windows' chokepoints for each door**, and the test that holds each, are tabled in `12-windows-app.md` → "The fifteen doors on Windows". Door 12 (the folder publish) is `deploy.ps1`'s host-side check, and every `markerAgreement` row is run against the REAL `deploy.ps1` by `ReferenceMarkerAgreementTests`.

A REFERENCE COURSE is last year's course, or a course full of example content,
kept in this year's sidebar to be read. It may be previewed; it is never
deployed. The keys are in
[`08-course-config-reference.md`](08-course-config-reference.md), the lock is in
[`09-mac-app.md`](09-mac-app.md), and the whole rule as data — including the
door table below — is
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`referenceCourses.refusal`.

**A missed door is a deploy that REPORTS SUCCESS**, which is the worst
direction this feature can fail in. So the doors were enumerated from the code
twice, independently — by the plan and then by its review, which went looking
for a sixteenth and found none — and each refusal has a test PROVED to fail
with that refusal turned off.

| Door | Caught at |
|---|---|
| The section window's **Deploy** button | `SectionDetailView.refusalForAReferenceCourse`, first thing in `deployAndWait()` (and the button is not drawn at all) |
| The local assistant's `deploy_section`, window branch | `AssistToolRunner.deploySection`, **before the preview is stopped** |
| …its headless branch | the same, plus `AssistToolchainWork.deploy` |
| The deploy approval card's **Go** | the same — and closed by construction: the assistant is never offered on a reference course |
| `deploy_section` over **MCP** | the write gate in `AssistToolRunner.run(call:)`, then the two above |
| `schedule_deploy`, local and over MCP | `AssistToolRunner.scheduleRequest`, then `ScheduledDeploy.problem` |
| The sidebar's **Schedule Deploy…** sheet | `ScheduledDeploy.problem`, **before** "that time has already passed" |
| A scheduled deploy **already on disk**, firing | `deploy.sh`'s own check |
| `plan_scheduled_deploy` (MCP only) | `AssistToolRunner.scheduleRequest` |
| `./deploy.sh <CODE> <N>` by hand, to a web host | `deploy.sh`, then `deploy.py` |
| **`./deploy.sh <CODE> <N> --to-folder <path>`** | **`deploy.sh` and ONLY `deploy.sh`** |
| `deploy.bat` → `deploy.ps1` | `deploy.ps1`'s own check |
| `python3 scripts/deploy.py …` | `deploy.py`, first thing in `main()` |
| `verify-deploy.sh` / `.ps1` | inherits the two launchers' |

### A deploy already set is turned off, so there is nothing to Cancel

A deploy set before the course became one (or arriving with a hand-edited
marker, or from another machine) is turned off when the working folder is
READ — `scheduledDeployCancellation`, "a course kept for reference is met when
the working folder is read" — and the trail gets `scheduled deploy turned off`
for each section. The mac does it in `ReferenceCourseUpkeep` through
`ScheduledDeployCleanup` (`Reason.theCourseIsKeptForReference`); Windows in
`ReferenceCourseUpkeep.BringUpToDate` since #241. The row "already on disk,
firing" above is the backstop for a task the read has not reached.

So **neither platform offers Remove Scheduled Deploy… (Cancel Scheduled Deploy… until #987) on a reference
section**: the menu bar greys it (`subjectMenus`), and since #527 (2026-11-13)
Windows' sidebar row leaves it out too, as the mac's always did. Until then
the Windows row kept it, on the stale belief that Windows did not turn such a
deploy off by itself and the row was the only way to stop one. What was
checked before it went, state by state, is in `12-windows-app.md` → "Menus,
the Section menu's functions and #475 on Windows".

### Why door 12 needs the SHELL and not only `deploy.py`

The folder destination does its work with `rsync` **on the host** and `exit 0`s
before the container is ever started (`deploy.sh`, the `--to-folder` branch).
`deploy.py` is never entered on that path. A refusal written only in the shared
Python therefore leaves the folder destination wide open — and this is measured
rather than argued: with the launcher's check removed, the launcher published a
frozen course and said

```
✅ Published: 1 file(s) updated.
```

exit 0. That is the same shape as the live-reload defect of 2026-09-05, which
is why `verify.sh` greps **both** `deploy.sh` and `deploy.ps1` for this guard
as well as for that one. The structural check costs six lines and makes the
Windows obligation visible from this side rather than only in an issue.

### FOUR readers, one rule — and the table that keeps them honest

The APP, `scripts/reference_course.py`, `deploy.sh` and `deploy.ps1` all answer
"is this course kept for reference?", and two of them have no JSON parser. So
the question is ONE regular expression over the whole settings file as a single
string, in three dialects, with a table of **twenty-six** inputs all four are
asserted to agree on:
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`referenceCourses.markerAgreement`, run by `scripts/test_reference_course.py`
against the real launcher.

**The table exists because the three did NOT agree, in the dangerous
direction.** `grep` works a LINE AT A TIME, so `[[:space:]]` cannot span a
newline: a config whose key and colon sat on different lines was a reference
course to the Python and an ordinary course to the launcher — and the launcher
published it, exit 0, `✅ Published: 1 file(s) updated.` Found by review on
2026-09-20. The cure is `tr '\n' ' '` before the `grep`, which also makes bash
agree with PowerShell, whose `-cmatch` uses .NET regex where `\s` already
matches a newline. (`-cmatch`, not `-match`: PowerShell's default match is
case-INSENSITIVE and that applied to the KEY as well, so
`"KEPT_FOR_REFERENCE": true` refused on Windows while the mac and the Python
allowed it. JSON keys are case-sensitive; the value's case is written out
instead.)

**The app is the fourth reader, and it joined after it disagreed.** Measured:
`JSONSerialization` hands back an `NSNumber` for `1`, and `NSNumber`
conditionally bridges to `Bool` for 0 and 1 — so `"kept_for_reference": 1`
read TRUE in the app, which FROZE AND LOCKED the course, while all three
launchers read the same file as ordinary and deployed it. The app now reads
this one key through `CFBooleanGetTypeID`, and every row of the table states
what the app reads it as, with one invariant asserted on both sides:
**wherever the app says reference, every launcher must refuse.**

Two decisions inside the table are worth carrying:

- **When in doubt, REFUSE.** The directions are not comparable — a live course
  wrongly refused is loud and harmless, a reference course wrongly deployed
  reports success. So a marker nested inside another object is refused, even
  though a JSON parser would not call it the top-level key.
- **"Cannot tell" for anything somebody plainly MEANT.** A marker whose value
  is the string `"true"`, the number `1`, `True`, or whose key is written with
  `\u` escapes, is refused with a sentence of its own — which publishes
  nothing and freezes nothing. The app reads a real JSON boolean and nothing
  else, so it shows an ordinary course, and the launcher's refusal is what the
  teacher meets. Leniency in the APP was considered and rejected: its reading
  locks the course, with no way back, so a false positive there is not loud
  and harmless.

And the exact surface, because "no pattern matches a value" turned out to be
only half true: a config is refused when it carries a **quoted token — key or
value — whose text ends in the key's tail** and is not followed by `true` or
`false`. The marker's own text reaches a VALUE only through escaped quotes,
which never match, so no realistic config is refused; what would be is a
course name, folder name or path that literally ends in `ept_for_reference`.
The one shape refused with the *reference-course* sentence rather than "cannot
tell" is a key like `accept_for_reference`, and it is a row in the table so the
surface is written down rather than discovered.

**A key written with `\u` escapes is refused whatever the key is** — that rule
is about the ESCAPE, not the marker. A key escaped all the way through is
decoded by the app, which freezes and locks the course, while a text reader
sees nothing at all: measured, it deployed. Every key Plantoir and the shared
Python write is plain ASCII. **Values are deliberately left alone**, because
`json.dump` escapes non-ASCII there by default and accents and emoji are
ordinary; the `[{,]` anchor is what tells a key from a value. Proven against
copies of the four real previous-generation configs, all 38 example-content
payloads and hand-made values carrying escaped quotes and colons: no false
refusal.

### Plain shell, failing CLOSED, and no new exit code

The launcher's check reads `course_config.json` with `grep` — **no host
`python3`**. Everything before the flag loop, and the whole folder publish, needs
no interpreter on the host today, and this product's first-run promise is "no
Homebrew, no admin rights"; adding one here would break publishing for a teacher
whose Command Line Tools are missing.

It **fails closed**: a settings file that is there and cannot be read refuses
and says so — and `deploy.py` asks the same question through
`reference_course.cannot_tell()`, so running it directly gives the same answer
rather than a quieter one. A settings file that is ABSENT is not its business — the course
folder check further down answers that in its own words. The shared Python is
the other way round on purpose: a malformed config reads as NOT a reference
course, because a course nobody can open must not become undeployable by
accident, and the marker is not the only defence anyway.

**No fourth exit code.** `deploy.sh` states its own invariant — exit 3 means "a
question nobody was there to answer" and nothing else, every other exit is 0 or
1 — and a new code would have to be read by the scheduled wrapper, by
`ScheduledPublishOutcome` and by the Windows twin before it meant anything.
Exit 1, matched on OUTPUT by an `app-rules.json` → `failureExplanations` case,
which is how every other launcher failure already becomes a sentence. That case
matters most for a deploy set to happen on its own: it runs with the app closed,
and without it the app shows the generic "did not finish" while the real reason
sits in a log nobody opens.

**Which is why every assignment in that shell block ends `|| true`.** `deploy.sh`
runs under `set -euo pipefail`, and `grep -Eo` exits 1 when a config carries the
marker and no `course_code` — so the script died on the line that reads the code,
BEFORE the echo, and exited 1 with no output at all. Fails closed, publishes
nothing, and says nothing: the one shape that defeats matching on output. Found
by review on 2026-09-20; `test_a_marker_with_no_course_code_still_says_the_sentence`
asserts the SENTENCE rather than the exit code.

### The refusal does NOT depend on the lock

Gated on the marker alone, never on whether the files happen to be locked, and
a test pins it. If the two were coupled, a course restored from a backup — or
one whose folder had been on a second Mac, where the locks do not travel —
would silently become deployable.

### And the fail-safe, for a Plantoir that has never heard of any of this

A teacher may keep their working folder in iCloud Drive and open it on a second
Mac still running an older release. That copy does not know the marker. So
whatever makes a course a reference course ALSO writes `deploy_target:
"local_folder"` with an empty `deploy_folder_path`, drops
`additional_deploy_targets` and `custom_domains`, and renames the
`.netlify_sites/` and `.cloudflare_sites/` markers aside to the frozen
`section<N>.previous-<stamp>.json` name. Every shipped version refuses a folder
deploy with no folder, in sentences it already has
(`MultiDestinationDeployRunner.refusalReason`, `ScheduledDeploy.problem`), and a
section that has never deployed cannot be scheduled at all.

**What that leaves, stated rather than hidden.** An older Plantoir refreshes
`.toolchain/` back to its own copies, so an old `./deploy.sh` run by hand on
that Mac could still reach Netlify — and, with the markers renamed aside, it
would create a **brand-new site** rather than overwrite last year's. Litter,
not damage. It cannot be closed by construction and belongs in the release
note. Worth knowing too: the fail-safe's words on an older app are an
invitation — *"Choose the folder this course deploys into."* — so a determined
teacher can undo it. That is the honest cost of a defence written in a file
format an old version can read.

## Scheduling a section that already has a deploy set

Added 2026-09-23, [issue #195](https://github.com/russellgordon/plantoir/issues/195).

**The behaviour is unchanged: scheduling a section again REPLACES the deploy
already set for it.** There is one job per section per WORKING FOLDER (one per
section per Mac until [#237](#one-alarm-per-working-folder-237)), and
`ScheduledDeploy.scheduleDeploy` boots the old one out and overwrites its plist
before writing the new one. What changed is that the teacher is TOLD, before
and after:

- **Before — the approval card, the schedule sheet and the assistant's plan.**
  Each appends `AssistWording.scheduleReplaces`, naming the moment the old one
  was set for (`wording.scheduleReplaces`, placeholder `{moment}`, written with
  `dayAndTimeText` like the card's own moment). The card is built by
  `AssistToolRunner.explain(call:)`; the sheet and the plan twin both read
  `ScheduledDeployPlan.description`, which carries `replacing` from
  `ScheduledDeploy.plan`. One sentence, three places, one function
  (`ScheduledDeploy.momentBeingReplaced`). The card is the only moment before
  anything is written, which is why it is the place to say it — #168 made
  "deploy at <time>" a parsed family, so a teacher changing their mind twice in
  one conversation is ordinary rather than rare.
- **After — the trail.** `scheduled deploy replaced` (both
  `ActivityTrail.Event` and `shared-rules.json → activityTrail.mustRecord`)
  carries the section, the old moment and the new one. It is written inside
  `scheduleDeploy` itself — the one function the sheet, the in-app assistant
  and an outside assistant over MCP all reach — from a reading taken BEFORE
  the old job is booted out, and only once the new one has been accepted.
  Without it, "it went on Saturday, I set it for Friday" has no answer: the old
  job leaves nothing behind.

**Read in THIS working folder since #237 — the reversal of what #195 chose.**
#195 read it Mac-wide on purpose: the job being overwritten could belong to
ANOTHER working folder holding the same code (last year's), because the label
then named one file per code and section for the whole Mac, and a folder-scoped
reading would have stayed silent in exactly the case that mattered most. #237
gave each folder its own alarm, so scheduling here no longer touches another
folder's job — and a Mac-wide reading would now name, on this folder's card, a
deploy this scheduling leaves standing, which is false. `momentBeingReplaced`
and `momentAlreadySet` take the working folder (required), and so does
`ScheduledDeploy.plan`. A job this folder set BEFORE #237, under the old label,
is found by the folder scan and IS replaced — see the #237 section.

**Said nothing, deliberately:** when the old job is set for the SAME minute
(scheduling the same moment again replaces nothing a teacher would notice), and
when its moment has already gone by (a job that fired, or was left by a Mac
that was off, is not a promise being broken — `nextRun` already treats it as
nothing).

**REJECTED:**
- *Writing the trail line from the two callers* (the assistant's
  `scheduleDeploy` tool and `ScheduleDeploySheet`), which the first plan
  proposed. Two writers is one to forget, and the MCP path would have been a
  third; the function they all call already had the old plist in hand.
- *A contract scenario for the card.* It would need a new `given` key on both
  runners (an existing job, in another folder) — bigger than the fix; the
  wording key and the unit tests carry it
  (`AssistToolRunnerTests.testTheScheduledCardSaysWhatItReplaces`, whose old
  job is in a different folder so a folder-scoped version fails it, and
  `ScheduledDeployTests.testSchedulingAgainSaysWhatItReplacesAndRecordsIt`).
- *Stopping the replacement, or asking a second question.* The issue asks to
  SAY it; replacing is still what a teacher who changes their mind wants.

**The result says it too, for a caller with no card.** `schedule_deploy` over
`--mcp-stdio` puts no card in front of anybody, so its RESULT (the "Scheduled:
…" summary the tool returns) appends the same `wording.scheduleReplaces`, read
before the old job goes. Added on the implementation review, which found the
outside-assistant path silent; the tool's description and schema did not move
(surface hashes unchanged).

**A replacement that FAILS: two shapes, and the trail tells them apart.**
`scheduleDeploy` boots the old job out, writes the one-shot script, then
writes the plist (atomically) and only then asks macOS to take it.

- **macOS refuses the new one** (the bootstrap fails): the old plist has
  already been overwritten, so the teacher has NEITHER — and the sentence they
  are shown speaks only of the new one. The trail gets `scheduled deploy could
  not be set` for the new moment AND `scheduled deploy turned off` for the lost
  one, with when it had been set for — that event's FIFTH reason (course
  removed, section removed, the day gone by, kept for reference, and this),
  since it exists for a deploy turned off by something other than the teacher
  asking. Recorded for the SAME minute too: the card rightly says nothing when
  the moment is unchanged, but a same-minute deploy lost is still lost, so the
  record reads `momentAlreadySet` (this folder's, same minute included) rather
  than `momentBeingReplaced`.
- **The new one's files cannot be WRITTEN** (anything that throws before or
  in the plist write): the old plist is still on disk, only booted out — so it
  is handed back to macOS at once (otherwise it would sit unloaded until the
  next login and miss its moment), and the trail gets `scheduled deploy could
  not be set` saying the old one still stands. NOT "turned off", which would
  be false: the old job would still fire. If macOS will not take it back, it
  IS turned off, and says so. Known and left as it was: the one-shot script is
  written before the plist at the same path, so a restored old plist runs
  whatever script the failed attempt managed to write.

Found by the fix review (Opus) of the first version, which recorded "turned
off" on both shapes and nothing for the same minute. Tests:
`ScheduledDeployTests.testAReplacementThatFailsRecordsTheDeployItTurnedOff`,
`…testARefusedReScheduleForTheSameMinuteRecordsWhatWasLost`,
`…testAFailedWriteLeavesTheOldDeployStandingAndSaysSo` (the write is made to
fail by putting the scripts folder under a file).

**Closed by [#237](https://github.com/russellgordon/plantoir/issues/237):**
the two limits this section used to list — a job set from ANOTHER working
folder for the SAME minute said nothing, and a job from another folder was
NAMED on this window's card while its sidebar showed no clock and its Cancel
refused it — were both the one-alarm-per-Mac fault. Another folder's job is now
a different alarm, neither named nor replaced.

**The suite never reads the real LaunchAgents through this reading.**
`momentBeingReplaced` answers nil under the test suite unless
`launchAgentsDirectoryOverride` is set — fixed at the SOURCE after the
implementation review found two tests outside the scenarios
(`ScheduleDeployCardTests.testTheTrailLineNamesTheMomentItSettledOn`,
`AssistWindowBindingTests.testTheSameCourseInAnotherCasingRunsInThisWindowsSpelling`)
reading Russell's real `ICS3U` section-1 plist through the card. Those two now
set the override too, and `AssistScenarioTests` sets it for every scenario
(`testTheScenariosNeverReadThisMacsScheduledDeploys`). Measured with a probe
that logs a stack whenever `launchAgentsDirectoryURL()` is reached under the
suite with no override (and returns an empty scratch folder, so nothing real
was read): full suite, **0 stacks through `momentBeingReplaced`** with the fix
(1,714 tests); with only the source guard and neither test's override, still 0;
with both removed, exactly those 2. The same probe counts **~344 OTHER reaches**
that predate this piece — 313 from `WorkspaceModel.sweepScheduledDeploysThatAreTooLate`,
26 from the sidebar's `scheduledDeployTime`, a handful from agent listing —
which were the suite-wide `~/Library` reaches #240 existed to close. #240 closed
them at the source: under the suite `launchAgentsDirectoryURL()` now answers an
empty throwaway folder unless a test names one, and `LaunchControl.run` refuses
there whether or not the override is set (`documentation/09-mac-app.md`, the
#240 passage). `momentBeingReplaced`'s own guard stays, as the second of two.

## One job with macOS for every scheduled deploy (#1062)

Added 2027-01-01, ruling 357.1. **Nothing here applies on Windows.** Sections
of this page written before it speak of a launchd job per section; read them
with this one.

**Why.** macOS shows an "App Background Activity" banner the first time it
meets a job, and forgets a job whose file is gone at the next restart. Each
deploy used to be a job of its own that deleted its file as it ran, so the
banner came back. Measured in guests on 15.7.7, 26.6.2 and 27.2 (2027-01-01):
one file that stays, rewritten with other dates or with none, gave one banner
through changes and restarts. `AssociatedBundleIdentifiers` makes the banner
and the row in System Settings say "Plantoir" instead of the developer's name.

**The two kinds of file.**

| File | What it is |
|---|---|
| `~/Library/LaunchAgents/ca.russellgordon.Plantoir.scheduled-deploys.plist` | The one job. Made at the first scheduled deploy, never at launch, never deleted. Holds the dates of what waits; an empty list when nothing does. |
| `~/Library/Application Support/Plantoir/scheduled/waiting/<label>.plist` | One waiting deploy, written exactly as its own job was before. macOS never reads this folder. The clock, the card, Cancel, the sweep and Undo do. |

`ScheduledDeployJob` is the whole of it. `LaunchControl` keeps its two calls
(`bootstrap`, `bootOut`), which now mean "this one waits" and "this one no
longer does"; both end in `bringUpToDate`, which rewrites the dates and gives
the job to macOS again. When macOS refuses, the job goes back as it was, so the
other sections keep their deploys.

**When a date comes**, macOS starts `Plantoir --look-after-scheduled-deploys`.
It reads the notes and starts a run for each deploy that is due: the same
`--run-scheduled-deploy` process as before, side by side.

- **It stays until they end.** macOS lets a run read a protected working folder
  through the program it started. And launchd starts nothing for a job that is
  already working, so a deploy whose time comes meanwhile is started from here.
- **A change made while it works only rewrites the file**: taking the job out of
  launchd would end it. As it ends it leaves `--settle-scheduled-deploys`, which
  waits for the job's lock (held until its process ends) and gives macOS the
  dates as they then stand.
- **When macOS will not take the job back**, it is asked again at once. Refused
  twice, each deploy left out gets a "scheduled deploy could not be set" line on
  the trail, and Plantoir asks again when it next opens a folder
  (`one-job.refused`); one whose time came meanwhile is then run late.
- **What is due**: its time has come by the clock on the wall (so a Mac in
  another time zone runs it at that time there, as launchd does), it has not
  been started (`<label>.started`), and Plantoir had given macOS the job by
  then (`PLANTOIR_JOB_LOADED_SINCE`). Turned off in System Settings over the
  time and on again, the job goes out with it when macOS next loads it, at the
  next login at the latest, unless a deploy was set or changed while it was
  off: then it counts as missed.
- **One missed while the Mac was off, or nobody was logged in, goes out at the
  next login** (ruling 367.2, `scheduledDeployCancellation.missedOnTheMac`).
  launchd never runs such a date by itself. The file that stays says
  `RunAtLoad`, so macOS loading it at the login is what starts the job, with
  Plantoir open or not. While Plantoir gives the job to macOS itself the file
  says the opposite, and is put back at once: launchd keeps what it read, so
  setting or changing a deploy starts nothing. REJECTED: `RunAtLoad` in both,
  which starts the job at every change, and again each time the helper settles
  it; and asking macOS's login record, which says when but starts nothing.
- **A login with nothing to send leaves no helper**, or macOS would be given the
  job again at every login.
- **One that is too late by the login** is started too: its run cancels it and
  tells the teacher. Plantoir may be open first, so the sweep at folder open
  tells them as well, with the same record and notification.
- Not tried with a real launchd or a Mac that was off when written: see #1062.
- **Changing the job can swallow a start macOS was about to make** (a Mac waking
  after the time), so after a change the job is kicked when something is due.
- **Setting a section again, or cancelling it, while its run works** still ends
  that run's process (#409): `endTheRun` finds it by its script.

**Jobs set by 1.9 and before** are files of their own in `LaunchAgents`. They
are found, shown, cancelled, swept, replaced and run under their own names, and
not converted.

## A scheduled deploy that outlived its course

Added 2026-09-20, [issue #236](https://github.com/russellgordon/plantoir/issues/236).
The rule and its case lists are `contracts/shared-rules.json` →
`scheduledDeployCancellation`; this is the reasoning behind them, and the
measurements.

**Two faults, and they are independent.**

| | Fault | Reachable how |
|---|---|---|
| **A** | A job survives the removal of its course or section and fires once on its date, against whatever is in the folder by then. | The sidebar's **Remove**. |
| **B** | A job that NEVER RAN — the Mac was off at the moment — stays on disk and, until #1062, came due again a YEAR later, because `StartCalendarInterval` carries a month, a day, an hour and a minute and no year. | Any Mac that is off at half six. Independent of A. |

Fault B is what makes A perennial rather than a one-off, which is why closing B
is the load-bearing half.

### Which direction fault A errs in — measured, and worse than it looked

The issue said the dangerous edge was "a teacher who publishes to a folder".
Measured on 2026-09-20 against `deploy.py`, it is two of the three destinations:

- **Netlify refuses.** `publish_to_netlify` reaches `refuse_to_ask` and exits 3,
  because the site marker lives INSIDE the course folder
  (`.netlify_sites/section<N>.json`) and went with it. Litter and a puzzling
  record; nothing published.
- **Cloudflare Pages does NOT refuse.** `publish_to_cloudflare` contains no
  `refuse_to_ask` at all. The one thing it would have to ask for is the
  teacher's surname, and that is read from `courses/.internal/profile.json` —
  the **working folder**, not the course folder — so it survives the removal;
  `suggest_pages_name` is deterministic from code, section, year and surname,
  and `ensure_pages_project` creates or reuses a project. So an orphan builds
  THIS year's course, publishes it, exits 0 and records success, at a public
  address the teacher never chose.
- **A folder destination does not refuse either**, because a folder destination
  asks nothing ever.

So "the failure that reports success" is not a rare edge for somebody with a
school network share — it is every folder course and every Cloudflare course.
The plan for this piece said Cloudflare refused; that was wrong, and correcting
it is why the severity went up rather than down.

### The lateness check, and why it is not a calendar

`runScheduled` re-checks its own moment before anything else happens.
`ScheduledDeployLateness.mayStillRun` compares `abs(now − intended)` against the
window on **absolute instants** — no `Calendar`, no `TimeZone`, no daylight
saving anywhere. Measured (`swiftc -O`, this Mac, 2026-09-20), against the
"same calendar day" rule first proposed:

| what happened | same calendar day | elapsed time |
|---|---|---|
| a 23:50 job, Mac woken 00:05 — the coalesced wake `man launchd.plist` documents | refuses | **runs** |
| 06:30 job, Mac woken 09:00 the same morning | runs | **runs** |
| 06:30 job, Mac off overnight, opened 17:00 the next day | refuses | **runs** |
| scheduled in Toronto, fires at 06:30 local in Tokyo (13 h EARLY) | runs | **runs** |
| the same date a YEAR later | refuses | **stands down** |

Row one is why the calendar rule was rejected: a fifteen-minute delay turning
into a silent non-deploy is the precise harm this whole piece exists to prevent.
Row four is why the comparison is `abs` rather than one-sided — after a
time-zone move the job fires BEFORE the instant that was recorded.

**It fails open.** A moment that cannot be read means RUN. Fail-closed would
turn one unparseable stamp into every scheduled deploy silently not happening,
which is worse than the fault being fixed.

**It reaches jobs already on disk**, and that is the reason it, rather than any
sweep, is what closes fault B for teachers who already have an orphan: every
released plist's `ProgramArguments[0]` is the app's own binary
(`Bundle.main.executableURL?.path`, true in v1.0.0 through v1.2.1), so an
upgraded app at the same path runs the NEW check for an OLD job the moment it
next tries to fire.

### The window is the teacher's, per course

Russell's decision, 2026-09-20. The default is **a week**, not the twenty-four
hours first proposed: a teacher away sick opens the laptop twenty-six hours late
and still wants the site updated, and a laptop closed over a weekend is
ordinary. The fault being closed is about eleven months late, so the window only
has to sit far below that.

The choice is `scheduled_deploy_may_run_late_days` in `course_config.json` — 1,
3, 7 or 14 — offered in Course Settings under Deploying. **There is deliberately
no "always"**: that is the annual recurrence, handed back to the teacher as a
preference. Anything stored that is not one of the four reads as the default, so
a hand-edited `0` cannot stand every scheduled deploy down.

It is read **at the moment the deploy fires**, out of the course's own settings
file in the working folder the job named, by a process with no app around it —
so changing the setting after scheduling changes what a job already on disk will
do. The folder-open sweep asks the same question through the same function; two
answers to "how late is too late for this course" is one more than anybody can
keep in step.

**The destination is read the same way, since #323.** Until then it was fixed
when the deploy was scheduled — `scheduleDeploy` wrote each destination's
`deploy.sh` arguments into the wrapper — so changing where a course deploys
after scheduling sent the deploy to the OLD place, and it reported success.
Now the run reads the course's settings when it fires and writes the wrapper
afresh; see "Where it deploys is read when it runs (#323)" at the end of this
page. What is read AT SCHEDULING still matters for the refusals the sheet and
the assistants give then: since #322 either assistant reads the SAVED file
(docs 10 → "Settings are read at the call, not when the window opened"), and
since [#335](https://github.com/russellgordon/plantoir/issues/335) the schedule
SHEET does too — at every redraw and again at the press; see "The window's acts read the saved
settings too (#335)" at the end of this page. The run reads the file again
when it fires.

**Finding the course folder is not `fileExists` on a built path, and that is
measured.** A job written before the course code went into the plist carries it
only in its LABEL, uppercased with every non-alphanumeric turned into a hyphen —
so a course called "Chess Club" comes back "CHESS-CLUB". Asking the filesystem
whether `courses/CHESS-CLUB` exists answers **yes** on a teacher's volume, which
is case-insensitive by default, when the folder is really called `Chess-Club`:
a different course entirely, whose window would then be read for this job. The
names in `courses/` are compared directly instead — an exact match first, then a
unique sanitised one — which takes the filesystem's opinion out of it. With no
unique answer the default applies, the same answer a course that has gone gets.
Caught by the suite on 2026-09-20 against a folder pair one hyphen apart.

### What a stand-down does, in order

The order is the wrapper's own, for the wrapper's own reasons:

1. **The plist first**, so a Mac that restarts in the middle comes back with
   nothing pending. The label comes from the wrapper SCRIPT's path — the
   basename is the label — rather than from a course code and section, because
   a plist written before v1.2.0 carries neither, and those are exactly the jobs
   that have been waiting to fire a year late.
2. **The wrapper**, so a job that is off leaves no runnable copy of itself.
3. **The teacher's note and the trail line**, through the machinery that already
   exists for a scheduled publish that did not get through — a
   `ScheduledPublishOutcome` record the section shows, and one trail line.
4. **`launchctl bootout` LAST**, because booting the job out ends this very
   process. Then `exit(0)`: nothing went wrong, and a non-zero exit would land
   in the section's log as an error nobody can act on.

**A new outcome kind, `tooLateToRun`**, rather than filing it under
`didNotFinish`. That was weighed and the existing kinds genuinely cannot carry
it: `didNotFinish`'s own sentence names a DESTINATION that stopped, and here
there was none — filling that slot in is the exact mistake
`buildNeededAnAnswer` was created to stop being made, recorded as REJECTED in
the contract in as many words. It is also not a failure: nothing was attempted
and nothing went wrong, and the sentence has to say so or a teacher goes looking
for a fault there was not.

### Everything is scoped to ONE working folder

Until #237 an agent's label was the course code and the section number and
nothing else, so `~/Library/LaunchAgents/<label>.plist` named **one file per
code and section for the whole Mac**, and a teacher holding last year's working
folder and this year's, both with ICS3U section 1, had one alarm between them.
#237 gave each folder its own ("One alarm per working folder", below) — and this scoping STAYS, because
it is how every reader FINDS a folder's jobs, including the ones set before
#237 under the old label.

So every one of these reads the plist's `WorkingDirectory` and leaves alone
anything belonging to another folder:

| Where | What it does |
|---|---|
| `ScheduledDeployCleanup.removeCourse` / `.removeSection` | the sidebar's Remove |
| `ScheduledDeployCleanup.sweepDeploysThatAreTooLate` | the folder-open sweep |
| `ScheduledDeployCleanup.warningForConfirmation` | the extra sentence in the confirmation |
| `CourseRenamer.planScheduledPublishesOff` | what a rename turns off (one `external` op per job in its one step, #899 U4d-6) |
| `ScheduledDeploy.nextRun(inWorkingFolder:)` | the sidebar's clock, and so the Cancel item beside it |
| `ScheduledDeploy.momentBeingReplaced` / `momentAlreadySet` | the card's "replaces" sentence and the failed-replacement record (Mac-wide until #237) |
| `ScheduledDeploy.scheduleDeploy` | which of this folder's jobs a new one retires (#237) |
| `AssistToolRunner.cancelScheduledDeploy` | the assistant's own cancel, and its tidy-up branch |
| `AssistToolRunner.turnOffAnyScheduledPublish` | the rollover onto a new website |
| `ScheduledDeploy.cancelScheduledDeploy` | the backstop under all of them |

**The last two are the ones to know about.** `turnOffAnyScheduledPublish` was
left folder-blind when the rest of this landed — it asked only whether a file
with that label exists — so for one day a rollover in this year's folder deleted
last year's live deploy and said it had turned it off, while the contract
sentence above asserted it could not. Nothing ran that sentence; the `cases`
list had no rollover entry. It has one now, and the lesson generalises: a claim
of the form "everything does X" needs a case behind it or it is prose that reads
as a gate.

The backstop is why the list cannot grow a hole again. `cancelScheduledDeploy`
takes the working folder as a **required parameter** and cancels only the jobs
the folder scan finds for it — each by its OWN label and plist
(`ScheduledDeploy.cancel(agent:runner:)`), never a rebuilt one — so the
unscoped form cannot be written by accident — a caller that
had not thought about which folder it meant no longer compiles. A job belonging
to another folder is left alone and reported as success, deliberately: there is
nothing of this folder's to turn off, which is the same answer as "there was
never one set".

Paths are compared in **the disk's own spelling — `FolderIdentity.canonicalPath`
since #189 (POSIX `realpath` before it), never Foundation's
`resolvingSymlinksInPath()`** — the same trap the container naming met: the
latter strips `/private`, and two spellings of one folder comparing as
DIFFERENT would scope every job out silently, so nothing would be cancelled or
shown at all.

**Removing one never waits on the Mac's main thread (#1284).** The removal
waits for `launchctl`, and `Process.waitUntilExit` turns the run loop of the
thread it waits on; asked for from the Section menu while the window was being
laid out, that crashed Plantoir once in ten removals in a rehearsal. The
sidebar and the assistant now await
`ScheduledDeploy.cancelScheduledDeployOffTheMainActor`, and the three commands
about that section's schedule are greyed (left out of the row's own menu) until
it is done. SETTING one still waits on the main thread, from the sheet's button
and the assistant's tool.

**A working folder that has MOVED loses its clock and its Cancel item.**
`nextRun` answers nil when the plist's stored path no longer resolves to the
open folder, and the context menu offers "Remove Scheduled Deploy…" ("Cancel Deploy at …" until #987) only when it does
not. So after a teacher moves their working folder, an existing scheduled deploy
becomes invisible and un-cancellable from the app. Bounded rather than fixed:
the job's own wrapper path moved too, so it cannot deploy anything, and the
lateness check clears it away the next time it tries to fire.

That two working folders shared one alarm at all was a separate fault, closed
by #237 without orphaning the plists teachers already hold — see "One alarm
per working folder (#237)" below.

### What was rejected

**A sweep for jobs whose COURSE no longer exists**, at folder-open and at course
creation. It was in the plan and it is not here. It is the only code in this
piece that DELETES something a teacher set on purpose, and every way it can be
wrong is silent:

- `FileManager.contentsOfDirectory` on an existing-but-EMPTY `courses/`
  succeeds and returns `[]` — a volume that is not mounted, a synced folder
  mid-materialisation — and every plist naming that folder then reads as an
  orphan. That is CLAUDE.md rule 7's lesson verbatim: `docker ps -q` exits 1 and
  prints nothing, and so does a daemon that did not answer.
- A course code recovered from a LABEL is `sanitizedCode` and lossy, and the
  failure direction of a mismatch is "this course does not exist" → cancel.
- What it actually buys, once the lateness check exists, is ONE residue: a
  still-future job whose course was removed BEFORE the teacher upgraded and
  whose code is recreated before its date. That is not worth the family of ways
  it can destroy a live deploy.

The **overdue-only** sweep is kept, and it is provably harmless in a way the
course-absence one is not: a job that far past its moment would stand itself
down the next time it tried to fire, so removing it destroys nothing that could
have run. It is one-sided on purpose — it asks only whether the moment has
PASSED, so a deploy set three weeks ahead is never touched — and it leaves alone
any job with no recorded moment, because the run fails open on one of those.

**"The same calendar day" as the lateness rule** — measured above.

**A fixed twenty-four hour window for everybody** — see "The window is the
teacher's".

**Cancelling inside `CourseArchiver`.** `CourseArchiverTests` and
`CourseRestorerTests` build an **ICS3U** fixture — "a course a teacher plausibly
has" — and set no `launchAgentsDirectoryOverride`, so a cancel inside the
archiver with the real `LaunchControl` as its default would boot out and delete
a real ICS3U schedule on the machine running the suite. The orchestration went
into `ScheduledDeployCleanup` instead, which takes the runner explicitly.
Putting it in `SidebarView.performRemoval` was rejected for the opposite reason:
nothing in the suite constructs that view — every reference to it is to a static
member — so the wiring could not be pinned, and a later edit that dropped the
call would leave the suite green. `LaunchControl.run` now also refuses outright
while the agents override is set, so the rule is structural rather than written
down — and since the same day so does the SCRIPTS folder, which is the half that
claim did not cover: `cancelScheduledDeploy` deletes the wrapper whatever runner
it was handed, and `scriptURL` had no override at all, so the suite really was
deleting `~/Library/Application Support/Plantoir/scheduled/<label>.sh` for the
fixture code. See `documentation/09-mac-app.md`.

**Cancelling on a restore.** Restoring a backup replaces a course's CONTENTS in
place: the course and its sections are still there, its site marker comes back
with it, and the schedule still means what it meant. Restoring an ARCHIVE adds,
and a section restored after its deploy was cancelled comes back with nothing
scheduled, which is the safe direction. Both are pinned as cases in the
contract, by a scan of the file that must not have learned to cancel.

### The one claim no unit test can reach, and how it was measured

`launchAgentsDirectoryOverride` moves where the app WRITES; launchd only ever
reads the real folder, so nothing in the suite can prove that launchd hands
`PLANTOIR_SCHEDULED_FOR` to the process it starts — and the whole lateness check
rests on it. It was measured by hand on 2026-09-20: three real launchd jobs, in
a throwaway working folder inside `$HOME`, under course codes no teacher can
have, with a stand-in wrapper in place of a real Quartz build. The numbers and
what each job proved are in `GUI-IMPROVEMENTS.md`'s row for this change.

---

[◀ Previous: Quartz Customizations](06-quartz-customizations.md) · [Back to index](README.md) · [Next: course_config.json Reference ▶](08-course-config-reference.md)

### One alarm per working folder (#237)

Added 2026-09-25, [issue #237](https://github.com/russellgordon/plantoir/issues/237).
The contract's half is `shared-rules.json → scheduledDeployCancellation →
oneAlarmPerWorkingFolder`, and five cases in that key's `cases` list.

**What was wrong.** A job's label was `…deploy.<CODE>.section<N>` and every
per-job file was named after it — the plist, the wrapper, the log, the success
note, the findings file — and the stopped-run record was `stopped/<course>-
section<N>.txt`. So a teacher with two working folders holding ICS3U section 1
(last year's and this year's, or a restored copy) had ONE alarm between them:
scheduling in B booted out and overwrote A's job, A's sidebar lost its clock
(#236 had scoped it), and B's card named A's moment as "replaced" (#195 read it
Mac-wide on purpose, above).

**The label now ends with the folder's id:**
`ca.russellgordon.Plantoir.deploy.<CODE>.section<N>.<folder id>`
(`ScheduledDeploy.agentLabel(courseCode:sectionNumber:workingFolder:)`, folder
REQUIRED). The id is `BuildOutputLocation.folderIdentifier` — the eight hex
characters the folder's container and builds folder already carry, from
`FolderIdentity.canonicalPath` (#189). **Not a new id**, because a second
derivation of "which folder" is the exact failure #189 closed; two spellings of
one folder give one label. Trailing rather than `deploy.<id>.<CODE>…` so the old
label stays a readable prefix of the new one, `codeAndSection(fromLabel:)`
needs one strip, and `launchctl list` still groups a course's jobs.
`folderID(fromLabel:)` reads the tail — exactly eight lowercase hex characters;
a legacy label's last component always begins `section`, and codes are
upper-cased by `sanitizedCode`, so the two spellings cannot be confused. The
parse table was measured before writing it (a scratch probe compiling the
proposed code) and is pinned by `ScheduledDeployTests.testLabelsAreReadBothWays`:

| label ends | folder id | code, section |
|---|---|---|
| `.ICS3U.section1` (before #237) | none | ICS3U, 1 |
| `.ICS3U.section1.0a1b2c3d` | `0a1b2c3d` | ICS3U, 1 |
| `.ICS3U.section12.12345678` (all-digit id) | `12345678` | ICS3U, 12 |
| `.CODING-CLUB.section2.deadbeef` | `deadbeef` | CODING-CLUB, 2 |
| `.section1.0A1B2C3D` / 7 chars / non-hex | none, and not ours | — |

`plutil -lint` passes a plist with the new label; it is 56 characters for ICS3U.

**The id keeps two folders' files apart; it is NOT how a job is found** (the
plan review's M2, accepted). Every reader — the clock, the card, the cancel,
removal, rename, rollover, the sweep — finds a folder's jobs by the plist's
`WorkingDirectory` through `ScheduledDeploy.agents(inWorkingFolder:courseCode:
sectionNumber:)`, which passes over any file whose NAME names another course or
section before opening it (so the sidebar row reads one or two plists, not
all). Consequences: a job set before #237 is shown, cancelled and replaced with
no special branch; a later change to `canonicalPath` cannot hide a job; and if a
folder somehow holds both an old and a new job for one section (an older copy
of the app still running), the clock shows the EARLIER and Cancel takes both.

**Every file follows, and the record had to.** The wrapper, log and success
note are named by the label. The stopped-run record is
`stopped/<course>-section<N>.<folder id>.txt` (and `.txt.partial` beside the
folder) and the findings file `<old label>.<folder id>.findings`. The record is
not optional: once two folders can each hold ICS3U section 1, both wrappers can
run the same morning, and each begins with `rm -f` of LAST time's record — so a
record named for the course and section alone lets B's run erase A's failure,
and whichever finishes last wears the badge in BOTH sidebars
(`ScheduledPublishOutcomeTests.testTwoFoldersRunsKeepTheirOwnRecord` runs the
two generated wrappers and fails with the id taken out of `recordURL`). The
readers — the sidebar badge, the section's notice and its Dismiss, the
section's taking of the run's folder problems (no dialog of their own since
#717 on the mac and #734 on Windows: the section's Problems record holds the
same problems, and its alert is raised from that) — compute the id of the folder that is open with the
same `folderIdentifier`. **#212's notification is keyed the same way**
(`scheduled-publish.<CODE>.section<N>.<folder id>`), and for the same race: a
section-only key let one folder's run replace, and its Dismiss withdraw, the
other folder's news.

**The run takes its name from the script it was started with, never a rebuilt
one.** After an update every pending job is still under the OLD label, with its
log and success note baked into its plist and wrapper. `runScheduled` reads
`label(fromScriptPath:)` once and passes it to `logSize(label:)`,
`recordScheduledPublish(label:…)`, `recordFolderProblems(label:…)` and
`bootOutAgent(label:)`; the `(courseCode:sectionNumber:)` boot-out is gone. A
rebuilt label would read an empty log, miss the success note (the section left
" — Edited" after a good publish) and boot out a job that does not exist,
leaving the real one loaded (`testTheRunReadsTheNotesOfTheLabelItWasStartedWith`
runs both spellings). What the run writes ITSELF is filed under the folder's id
either way (`folderIDForRun`: the id in the label, or — for an old job — the id
of the working folder it names): the findings, the stand-down record, and the
record an old wrapper wrote under the old name, which `ScheduledPublishOutcome.
fileUnderTheFolder` moves to the folder's name straight after the run.

**What a teacher set before the update does: nothing changes for them.** The
job is left exactly as it is on disk. It shows its clock in its own folder,
cancels, is removed with its course, is swept when too late, runs correctly,
and deletes its own plist when it fires, so the old spelling drains away.
Scheduling the section again IN ITS FOLDER retires it — `scheduleDeploy` boots
out every job the scan finds for the section, writes the new one, and deletes
the old plist and wrapper only once macOS has ACCEPTED the new job (review M1:
the first plan deleted before the write and promised to re-bootstrap a file it
had just removed). A refusal hands the old job straight back and the trail says
it still stands — naming the job that STANDS; in the rare folder holding both
an old-name and a new-name job (an older copy of the app still running), the
new-name one was overwritten and gets its own "turned off" line
(`testARefusalInAFolderHoldingBothNamesSaysWhichStands`, review L3) (`testARefusedRescheduleHandsTheOldNamedDeployBack`, which fails
with the delete moved before the bootstrap). An old job in ANOTHER folder is
not in the scan and is left standing — that is the fix.

**Rejected, in order of how tempting:**
1. *Re-register old jobs under the new name when a folder opens, keeping the
   moment.* It rewrites a live alarm the teacher set and never touched, through
   the boot-out-then-write sequence whose failure #195 found loses the job; it
   needs the course's CURRENT destinations and Cloudflare account to regenerate
   the wrapper, so it would change what an already-promised deploy does, not
   only its name (since #323 every run reads the destinations as they are when
   it fires, so THIS reason no longer applies; the first and third still do);
   and a pre-v1.2.0 plist carries no `PLANTOIR_SCHEDULED_FOR`,
   so "the moment kept" would mean inventing a year. All to rename a file that
   expires by itself.
2. *Rename in place* (rewrite `Label`, move plist/script/log, edit the
   wrapper's baked paths). Four files per job must move together under a launchd
   that has the job loaded by its old label; a half-done rename is a job nobody
   can find.
3. *Not recognising old jobs.* An updated teacher's clock vanishes and Cancel
   stops working for a job that WILL still fire — #236's "invisible and
   un-cancellable", reintroduced by an update.
4. *Keep reading an old-style record in every folder* (the plan's first
   answer). In the mixed case — an old job in A, a new one in B — A's failure
   shows in B's badge and B's Dismiss deletes it (review L2; the ruling: never).
   Such a record is read by NO folder; the run of an old job files its own
   record under its folder instead.

**When the folder cannot be opened** (review M2: "deterministic, and the same at
scheduling and reading time"): the id is `folderIdentifier` both times — the
disk's own spelling, falling back to `realpath` and then to the path as written.
At scheduling the folder always opens (its `deploy.sh` is checked first), and
jobs are found by working folder rather than by id, so the fallback can reach
only the record and findings names, the same way both times
(`testAFolderThatCannotBeOpenedGetsTheSameIdEveryTime`).

**The trail is unchanged, on purpose.** No new event: scheduling in B now leaves
A's alarm alone, so silence is correct; retiring THIS folder's old job is a
replacement and writes the existing `scheduled deploy replaced` line (its `why`
in `mustRecord` and the comment on `ActivityTrail.Event.scheduledDeployReplaced`
now say "one per section per working folder"). **Known limits:** trail lines
carry course and section, not the folder, so two folders' ICS3U section 1 lines
read alike — naming a folder on the trail is a `LogRedactor` question larger
than this; and a record or findings file written under the old name BEFORE the
update, never filed by a later run, is shown in no folder (its trail line was
written when it ran).

**The real launchd accepts the shape — measured once, by hand, not by the
suite.** On 2026-09-25 (this Mac, macOS 26, Apple silicon) a throwaway agent
`ca.russellgordon.claude-probe237.ICS3U.section1.0a1b2c3d` — outside our
`labelPrefix`, so no Plantoir ever reads it — running `/usr/bin/true` on 29
February: `plutil -lint` OK, `launchctl bootstrap` exit 0, `launchctl print`
listed it, `bootout` exit 0, plist deleted, `print` afterwards exit 113 (gone).
No teacher's job was touched. Every test uses `FakeLaunchControl` and throwaway
agents folders.

### Where it deploys is read when it runs (#323)

**What was wrong, measured.** Found while planning #322. A throwaway test
scheduled ICS3U section 1 to Netlify through the real `scheduleDeploy`, then
rewrote `course_config.json` to a folder as Course Settings' Save does, then
read back what launchd would run. The PLIST never carried the destination (its
`ProgramArguments` are the app, the run flag, the wrapper path, the section flag,
the working folder, the code and the section — which corrects the issue); the
WRAPPER did. After the Save it still read
`/bin/bash '…/deploy.sh' 'ICS3U' '1' '--non-interactive'`: a publish to the old
place at half six, reported as `succeeded`.

**Reading the destination is not enough on its own, and this is the trap.** A
course switched to a Cloudflare Pages destination never deployed to would, if
the run only re-read the destination, publish successfully to a project named by
guesswork: `publish_to_cloudflare` (`scripts/deploy.py`) contains no
`refuse_to_ask`, discovers a missing account from the token, suggests the name
deterministically and creates the project. So the run re-applies everything the
schedule sheet refuses except a time already passed — one function,
`ScheduledDeploy.destinationRefusal`, asked at scheduling (`problem()`), at the
run and after a Save.

**What the run does now** (`runScheduled`, in this order):

1. The lateness window (unchanged) — a job too late stands down `tooLateToRun`
   whatever its settings say.
2. The wait for the course (#156) — so a Save made while it waited counts.
3. **The settings** (`readAtTheRun`): the course folder is found the way the
   lateness window finds it, `course_config.json` is read, `destinationRefusal`
   asked, and the wrapper built from `deployPlan` — the SAME function scheduling
   uses, so an unchanged course gets a byte-identical wrapper
   (`testAnUnchangedCourseGetsTheSameWrapperItWasScheduledWith`).
4. **Does the job still stand?** (`jobStillStands`, the plan review's M1). Its
   plist must still exist and still carry this run's `PLANTOIR_SCHEDULED_FOR`.
   Before #323 a cancelled job's deleted wrapper was what stopped a run that
   outlived its cancellation; a run that writes its wrapper afresh would bring
   the cancelled deploy back. If the job no longer stands the run releases its
   leases and leaves — no record, no notification, and no boot-out (a job
   scheduled again under the same name must not be booted out).
5. **The write** (`writeTheRunsWrapper`): over the job's OWN wrapper, and only
   if it is still there (a cancel deletes the wrapper before the plist). The
   permissions are not a condition — the run starts `/bin/bash <wrapper>`.
6. **The decision** (`whatTheRunDoes`, pure and tested): the ONLY way to run is
   a wrapper just written from the settings; a failed write stands down with
   its own true reason, never "could not read the settings" (review M2).
7. For a job set before #237, the record under the old folder-less name is
   removed before the run (`clearTheOldNamedRecord`, review H1): that job's own
   wrapper used to clear it first, and without it `fileUnderTheFolder` would
   move LAST week's record over tonight's — a failed run announced as last
   week's success. Must-fail: `testAnOldJobsRunIsNotReportedAsLastWeeksSuccess`.
8. **The folder's own tools, brought up to date** (#748 part 4, 2026-11-13).
   Only when the run will deploy, holding its leases, before the wrapper runs:
   the launchers at the folder's top and `.toolchain/` are copied from the app
   that is running (`ScheduledRunFolderRefresh`), after waiting for another
   program's live copy, and again after. Until then the wrapper was this
   version's but the launchers it ran, and the recipe they hash to choose the
   website builder, were whatever the folder was last opened with, so the
   first scheduled deploy after an overnight update built with the old
   builder. It goes ahead in every case and says which on the trail
   (`scheduled deploy got its folder ready`); the table is
   `shared-rules.json` → `scheduledRunGetsItsFolderReady`, and the
   measurements (the copy's cost, two copies at once, the builder built
   again) are in 09 → "A scheduled deploy brings its folder up to date first
   (#748 part 4)". Windows has done this since #477 and stands down where the
   mac goes ahead ("On Windows since bundle 3", below).

**Standing down.** A refusal releases the leases FIRST (`standDown` never
returns, and until #323 it was only reached holding none), then records the new
kind `couldNotRunAsSetNow` with the REASON as the record's second line — a
clause true at the run (`ScheduledDeployRefusal.reasonClause`), which the
sentence shows as `{reason}`. The sheet's own sentences stay for the sheet: their
remedies ("then schedule this again", "it would wait") are false at the run and
at a Save (review M3). Settings that cannot be read stand down too — the
opposite of the lateness window's default, because a destination has no safe
default. A course kept for reference is never deployed, so its stand-down has a
sentence of its own (`sentences.couldNotRunAsSetNowForAReferenceCourse`) with no
"deploy it yourself" in it (the #323 review's L-a).

**What the job keeps.** The plist is unchanged but for ONE note,
`PLANTOIR_SCHEDULED_TO`: the destinations' descriptions the teacher was told,
as a JSON array. It is never read to decide
(`testWhereItWasScheduledIsNeverUsedToDecide`); it lets the trail say when the
run went somewhere else. (`propertyList`'s unused `deployArguments:` parameter
went.) The wrapper is still written complete at scheduling, so the job on disk
runs on its own under an older copy of the app.

**Jobs already on disk.** Every plist since v1.2.0 runs the app, so they follow
the rule at their next run. One set before #323 recorded nothing to compare
with, so no "went somewhere else" line; one set before #237 keeps its old name
for its plist, log and success note, and files its record under the folder's
id; a plist from before v1.2.0 names no section and runs its wrapper as
written — the one stale path left, effectively extinct. A regenerated wrapper
also carries any fix made to the wrapper since the job was set, which is
intended.

**The trail.** New event `scheduled publish read the course's settings`
(mustRecord), written ONLY when something differs from what the teacher was
told: shape A, "a scheduled publish was set to deploy to Netlify; the course
deploys to /Users/…/Sites now, so it is deploying there"; shape B, "a scheduled
publish could not deploy the way the course is set now (…reason…)", plus where
it was set to go and where the course deploys now when those differ. The
stand-down's generic `scheduled deploy turned off` line follows it, the
`courseWasBusy` precedent. Named "read" rather than "followed" because it also
carries the runs that stood down (review L3). **Known, accepted (review L2):**
the `scheduled publish waited … then went ahead` line is written when the wait
ends, before the settings are read, so a run that waited and then stood down
over its settings shows "went ahead" followed by the stand-down line.

**Said at Save, while somebody is awake** (Chunk B). After a Save in Course
Settings, for each section with a deploy set to happen on its own in THIS working
folder and still to come: `specialNames.settingsSaveScheduledDeployCannotGoAheadAsSetNow`
when it could not go ahead as set now (changed or not), else
`…GoesWhereTheCourseDeploysNow` when the Save changed where the course deploys
(the file before the Save against what it wrote — never against
`PLANTOIR_SCHEDULED_TO`, which would repeat the sentence on every later Save).
Nothing is refused or undone. Appended before the "saved while publishing" early
return; the `settings saved` trail line carries the same facts
(`SettingsSaveNotice.scheduledDeploys`, not parsed back out of the sentences).
Contract: `savingSettings.scheduledDeploys`.

**The one claim no unit test reaches, measured (review M6).** The run reads the
Cloudflare Account ID from the app's own settings. That a launchd-started run
reads the same defaults domain as the app was measured on 2026-09-26, Apple M4
Pro, macOS 26.6: a scratch build of this branch, signed by the same team
(`ca.russellgordon.Plantoir`, C7DL9Y9A7R), with a TEMPORARY flag that printed
presence only — never a value — was run once from Terminal and once as a launchd
job labelled `ca.russellgordon.probe323.<uuid>` (outside the deploy prefix, so no
sweep or badge could see it), bootstrapped from a plist in the session's scratch
folder, then booted out and confirmed gone (`launchctl print` exit 113). Both
printed `bundle=ca.russellgordon.Plantoir accountIDPresent=true domainKeys=75`.
The app is not sandboxed, and `--mcp-stdio` already read the same setting when
launched by another program.

**Known, not covered (review L1).** A changed Cloudflare Account ID is not
refused at the run: "deployed before" is kept per destination TYPE, not per
account, so a swap to another valid ID deploys to a new project in the new
account and reports success. Attended deploys behave the same; before #323 the
baked ID kept the old account.

**Rejected** (with reasons in `scheduledDeployCancellation.theDestination.rejected`):
re-registering the job at Save (reaches only the app's Save, puts #195's
boot-out-then-write behind a settings button); reading the destination without
the refusals (the Cloudflare fail-open); teaching the launchers to read the
destination (a launcher-contract change Windows shares, and a second reader of
the rules); the arguments in the plist (the same staleness elsewhere); parsing
the old wrapper; falling back to the scheduled wrapper when settings cannot be
read (the fault itself); a temporary wrapper file (everything finds the job by
its wrapper's path); warning at Save alone.

**Windows** had the same fault — `TaskScheduling.WriteWrapperScript` baked the
destinations and the Account ID into the `.ps1`, and Task Scheduler ran
PowerShell with no app alive. Since bundle 3 (2026-09-30, [#347](https://github.com/russellgordon/plantoir/issues/347))
the task launches `Plantoir.exe --run-scheduled-deploy "<task name>"` and the
run follows `theDestination` (11 of its 12 cases; the twelfth is mac-only), with
the kind, the event and the two Save sentences — see "On Windows since bundle 3"
below.

### Set again while the run works (#409)

Asked from Windows on 2026-09-30: there is one job per section per working
folder (#237), so setting a section again while its run is still working — a
long deploy, or the ten-minute wait for the course — makes a NEW job under the
SAME name. Windows' run cleared its task by name when it finished and when it
stood down, which would have deleted the deploy just set; it now clears only
while the task still names this run's moment (`ScheduledRun.ClearIfStillMine`).

**On the mac the run cannot do that, checked 2026-10-03, and the reason is
structural rather than a check.** The run removes the job in three places, all
by label: the wrapper's FIRST line (`rm -f` of the plist), `standDown` (plist,
then boot-out), and `bootOutAgent` once its work is done. But
`scheduleDeploy` boots that label out BEFORE it writes the new plist, and does
so whether or not a plist is on disk — and a working run's plist is never on
disk, because the wrapper's first line took it. The launchd job IS the running
app (`--run-scheduled-deploy`), so that boot-out ends the run there and then: a
set made during the wait ends it before `jobStillStands`, a set made during the
deploy ends it before `bootOutAgent`, and an ended run removes nothing. The
wrapper it started is a `Process` child in a process group of its own, so it
SURVIVES and finishes the old deploy as an orphan — a "leftover run". It
cannot remove the new deploy — its only plist line has already run and it
boots nothing out. Until #439 it was NOT harmless (below). `jobStillStands`
and `leaveQuietly` stay as the second line of defence they were written as.

Measured on an Apple M4 Pro, macOS 26.6, with a throwaway agent shaped like the
run (a Swift binary waiting on a `Process` running `sleep`): `launchctl bootout`
returned exit 0 in 0.02 s; the job read as unloaded and the binary was gone at
once; the child was still running six seconds later, in its own process group
(PGID = its own pid). A bash script whose child shares its process group lost
both at once. Measured again for #439 on 2026-10-04, with stand-in launchers
under a path holding a space: after SIGKILL of a pretend run, its script and
both legs kept running, and `deploy.sh`'s own process-table reader saw them.

**What it used to cost: two deploys of one section at once.** The leftover's
leases name a process that is gone, so they read as stale
(`shared-rules.json` → `workLeases.liveness`), `deploy.sh` had no same-section
guard and `preview.sh`'s #381 guard is asked on a serving run only — so the
window's Deploy, an outside assistant's `deploy_section`, or the newly set run
firing could build and upload the section on top of it.

**Fixed by #439 (decided by Russell 2026-10-04, on the mac 2026-10-07), in
three parts:**

- **The launchers refuse.** `deploy.sh`, and `preview.sh` on a `--build-only`
  run, refuse before anything is changed while the section's scheduled script
  is still running in this folder, or another `deploy.sh` of it is — see
  [03](03-launcher-scripts.md) → "A section being deployed cannot be deployed
  again (#439)" and `shared-rules.json` → `deployWhileItsSectionDeploys`.
- **The newly set run waits for its leftover run** before it starts its own
  script (`ScheduledDeploy.waitForTheEarlierDeploy`, contract
  `deployWhileItsSectionDeploys.theNewRunWaits`): after the lateness check and
  before #156's wait for the course, it looks every fifteen seconds for another
  `/bin/bash <its own script>` in the kernel's process list (the same label is
  the same section in the same folder; arguments read whole, so "Application
  Support" is one of them). Up to THIRTY minutes, three times the course wait,
  because what is waited for is the same section's deploy, which normally
  ends, and a large course deploying to two places can take longer than ten;
  standing down after ten would all but promise the deploy just set never
  happens. Still working after thirty, it stands down and records
  `earlierDeployStillWorking`, a ninth kind with its own sentence and the
  attention badge. It writes "scheduled deploy waited for its earlier deploy"
  whenever it waited, whether it then went ahead or stood down. Without the wait the new run's first leg would be refused and it
  would be recorded as `buildDidNotFinish` — the wrong cause — and the two
  runs' legs could refuse each other between legs, sending the old deploy to
  one host and not the other (the #439 plan review, finding 1). Its own loop,
  not a holder in `waitForTheCourse`, because that wait reads leases and the
  leftover's are the stale ones. No deadlock: the leftover waits on nothing.
- **A leftover never replaces a newer record.** Both runs write the SAME
  per-folder outcome record, so the leftover finishing after a stand-down used
  to replace `earlierDeployStillWorking` with its own `succeeded`, and the
  section read as deployed while the new deploy never ran. The wrapper's
  completion lines now move a record into place only when none is there
  (`recordCompletionLines`): a run clears its record first and writes at most
  one, so a record standing at that moment is a newer run's
  (`scheduledPublishStopped.newerRecordWins`, measured under bash with a
  spaced path). A record landing in the microseconds between the look and
  the move is still replaced.

Since #729 the same guard also refuses while the section is being BUILT by
another `preview.sh --build-only` in this folder: a deploy's build leg (which
the apps mark `--for-deploy`, said as "already being deployed") or a rebuild
(said as "already being built"), so a second deploy can no longer clear the
folder a first one's build is filling ([03](03-launcher-scripts.md) → "A
section being deployed cannot be deployed again (#439)").

The same refusal reaches an assistant's rebuild, publish and unpublish
through the build leg, and since #471 those answers say it as the launcher's
line too — [10](10-local-ai-assistant.md) → "A rebuild the launcher refused
is said as the refusal, on the mac too (#471)".

**What is still lost, and was left.** The leftover's own after-work belongs to
the app that was ended: the section is not marked deployed (it stays
" — Edited", the harmless direction), the run writes no trail line of its own,
and no notification is sent. Its script still writes the outcome record. So
`scheduleDeploy` writes "scheduled deploy set again while its deploy worked"
when the label's script outlived its boot-out — the one line that says a
deploy went on after the re-set. It is ASKED right after the boot-out (so the
new run can never be mistaken for the leftover) and WRITTEN only once macOS has
accepted the new job, so a re-set that fails never says it was set again
(#439 review, finding 11). The failed re-set has still ended the working run's
app, so it says instead, under "scheduled deploy could not be set", that the
earlier deploy was still working and will finish on its own — in both failure
branches (the write, and macOS refusing the job). A leftover run that hangs refuses
that section until it ends, and nothing in the app ends it (cancelling or
setting again boots out a job that is already gone); logging out or restarting
the Mac does.

**Three more limits, recorded rather than built** (the #439 implementation
review; all in `deployWhileItsSectionDeploys.knownLimits`):

- **One narrow race turns a deploy off yet lets it go out**: the sidebar's
  Cancel Deploy dialog opened before the deploy's time and confirmed after its
  run has started. The run has removed its own plist, so
  `cancelScheduledDeploy` boots the label out blind, which ends the app
  exactly as a re-set does, and the deploy its script started still goes out
  — the guard keeps it from overlapping anything, but no trail line says so.
  Every other cancel (a rename through `CourseRenamer`, the assistants'
  cancels, the cleanup) acts only on a plist found on disk, so it never
  reaches a working run; the implementation review's claim that renames and
  the assistants did was checked and was wrong. Recorded rather than built:
  it needs the dialog's moment to pass while it is open.
- **`newerRecordWins` holds only for a leftover whose script carries the
  look** — one written by 1.4.4 or later. The look lives in the leftover's own
  script, written at the PREVIOUS set, so a deploy set under 1.4.3 and set
  again after updating leaves a leftover that can still replace
  `earlierDeployStillWorking` with "succeeded". Transitional; it ends with the
  last deploy set before the update.
- **A dismissed stand-down notice lets the old deploy's result arrive as if it
  were the new one.** Dismissing `earlierDeployStillWorking` removes the record,
  so the leftover's "succeeded" then lands and the section reads as deployed
  on its own — true of the OLD deploy's content. Left: the record says what
  last went out, and the notice the teacher dismissed had said the new deploy
  never ran.

The newly set run's wait is asked even for a plist that names no section (a
pre-v1.2.0 job): it needs only the script, and only its trail line needs the
section (#439 review, finding 8). The launchers' reader accepts any of `sh`,
`bash`, `zsh`, `dash` or `ksh` handed the script while the app looks for `bash`
only; the app always starts `/bin/bash`, so the two agree on every real run.

**Rejected:** letting the run survive a re-set and comparing moments at the
end as Windows does, because the boot-out-first order is what keeps "never
briefly two agents" true (#237) and changing it reopens that — not reopened by
#439. Refusing or deferring a re-set while the run works: it blocks a teacher
changing a schedule during a long deploy and leaves the overlap untouched.
Pinned by `ScheduledDeployTests.testSettingASectionAgainWhileItsRunWorksBootsTheRunOutFirst`
(the boot-out order), `testSettingASectionAgainWhileItsDeployWorksSaysSoOnTheTrail`,
and `DeployWhileItsSectionDeploysTests`. The boot-out order itself has no
contract case — it is two `launchctl` calls on the mac and Task Scheduler on
Windows — but the guard and the wait do.

**Windows (#467, 2026-10-08).** These are the facts the mac must KNOW. None of
them needs anything done on the mac.

- **The launchers' guard is there too.** `deploy.ps1` and `preview.ps1`'s
  build leg run all 36 `launcherCases` (see [03](03-launcher-scripts.md) →
  "A section still being deployed is not deployed again"): the 23 of #467,
  and since Windows' #828 (828a, 2026-11-13) the 13 #729 added (a deploy's
  build leg, `--for-deploy`, and any other build of the section) and the one
  it changed. The window's and an assistant's deploy build with
  `preview.ps1 C S --build-only --for-deploy`, through one builder
  (`PreviewCommand.BuildOnlyArguments`), and only where the folder's own
  `preview.ps1` takes the flag; the rebuilds and the scheduled wrapper's
  build never carry it.
- **Windows has the mac's split.** The task runs
  `Plantoir.exe --run-scheduled-deploy "<task name>"`, which waits for the
  course and then runs its wrapper as `powershell.exe -File`. A task set since
  #309 names its folder. So the four cases once marked `appliesOn: ["mac"]`
  hold there as written and lost the mark. That edit was made to the
  contract's authored half; no mac test reads the field.
- **The thirty-minute wait has no Windows counterpart, and none is built.** A
  re-set leaves the running instance alone (`ClearIfStillMine`), so no
  leftover run exists; since #470 the re-set's own start waits in Task
  Scheduler's queue instead (below). Its leases stay live for the whole run, because its
  `Plantoir.exe` holds them across the wrapper.
- **What Task Scheduler does with the new moment was MEASURED, and it is
  worse than "the new run waits".** The test machine was RUSSELL_WINDOWS, an
  Intel i5-8365U running Windows 11 Pro build 26200, on 2026-10-08. A
  throwaway task was registered exactly as `TaskScheduling.TaskXml` registers
  one: `IgnoreNew`, `InteractiveToken`, `LeastPrivilege`, `PT72H`, set from
  XML with `schtasks /Create /F`. Its action was a 120-second sleeper.
  - It fired at 00:29:29. The sleeper's first line landed 16 s later.
  - At 00:29:53, with that instance still running, the task was set again for
    00:30:18.
  - `/Create /F` did NOT end the running instance, which finished its full
    120 s at 00:31:46.
  - The new moment fired: Last Run Time moved to 00:30:18. But Last Result
    was `-2147020576` (`0x800710E0`, the request refused), and the new run
    NEVER STARTED. Once the first instance ended, the task read Ready with no
    next run.
  - So on Windows, a section set again for a moment that arrives while its
    earlier run still works is silently not deployed, and no outcome record
    is written. That is a separate fault and is not fixed under #467; it is
    [#470](https://github.com/russellgordon/plantoir/issues/470).
- **Fixed by #470 (2026-10-15): the task QUEUES a second start.**
  `TaskScheduling.TaskXml` now registers `<MultipleInstancesPolicy>Queue`
  (Russell's ruling). The new start waits in Task Scheduler until the earlier
  instance ends, and then the run's OWN checks decide: the token (a start
  that is not the job's does nothing), the lateness window (#239), the lease
  wait (#289), whether the task still stands, and the settings at the run.
  Measured the same way on the same machine (RUSSELL_WINDOWS, i5-8365U,
  16 GB, Windows 11 Pro 26200, 2026-10-15; task `PlantoirMeasure470`, a
  120-second sleeper that logs its token):
  - **A queued start runs, 2.1 s after the first ends, with the NEWEST
    definition.** A registered 11:06:21.0 for 11:06:45, started 11:06:47.3;
    set again (token B) at 11:06:50.7 for 11:07:15. At 11:07:15 Last Run
    Time moved to 11:07:15 and Next Run read N/A, but Status stayed
    `Running` — it never reads "Queued", and only A is listed as an instance.
    A ended 11:08:47.5; B started 11:08:49.6, logging token B.
  - **Setting it again while a start is queued REPLACES the queued start.**
    With B queued, re-registering token C for ten minutes on (11:10:21.1)
    threw B away: after A ended (11:11:47.5) nothing started under either
    token within 40 s, and Next Run read C's moment. So a queued start can
    never carry a newer token than the setting it was queued for, and the
    guard the plan held in reserve for that case (a run that starts early
    against a newer job) was not built.
  - **Deleting the task while a start is queued throws it away** (`schtasks
    /Delete /F`): A kept running, B never started. So Cancel Scheduled
    Deploy… while a start is queued is clean.
  - The running instance survived `/Create /F` and `/Delete` every time.
  What a queued run sees, then: a start well after its moment (the earlier
  run's length later), its own token, no leases (the earlier run released
  them on its way out), a task that still stands. It deploys if that is
  inside the course's window, and stands down `tooLateToRun` otherwise
  (`ScheduledRunTests.AQueuedRunStartedAfterTheFirstFinishedStillDeploys`,
  `AQueuedRunStartedLaterThanTheCoursesWindowStandsDownTooLate`;
  `TaskDefinitionTests.SchedulingRegistersATaskThatQueuesASecondStart`, and
  `TheRegisteredTaskKeepsTheFourSettingsAndCarriesItsToken` reads the policy
  back from the real Task Scheduler).
  **No Windows line for `scheduled deploy waited for its earlier deploy`.**
  On the mac that line is written by the run that waits; on Windows the
  waiting happens inside Task Scheduler, before any Plantoir code runs, so
  there is nothing for the run to time. The entry keeps its
  `appliesOn: ["mac"]`. A version that read the task's Status column and
  flagged the job "set while its run worked" was planned and CUT on review:
  no issue asked for it, the Status text is localised, and an ordinary start
  is already ~16 s late (above), which would have triggered a "waited" line
  on any threshold short enough to be useful.
  **Rejected:** `Parallel` — two runs of one task at once, the second waiting
  up to ten minutes on the first's leases and standing down `courseWasBusy`
  for a deploy that was merely queued; and leaving `IgnoreNew` and refusing
  the re-set with a sentence ("is deploying now; set it again once it has
  finished") — it hands the teacher a chore the scheduler can do.

### The window's acts read the saved settings too (#335)

**What was wrong, read from the code.** Course Settings then kept its edits in the
course's SHARED in-memory configuration until Save, and a section window's
`course` is that copy. Three acts read it: the Deploy button, the local
assistant's `deploy_section` through an open section window (both are
`SectionDetailView.deployAndWait()`), and the schedule sheet. Everything else
about a publish came from the FILE — the launcher's `deploy.py` reads the site
and any site id or name from it, and the build reads every other setting — so
an unsaved destination edit made a MIXED publish: `--to-folder` from memory,
the rest from disk. Since #322 the approval card reads the file, so the card
could name Netlify while the window deployed to an unsaved folder; since #323
the scheduled run reads the file when it fires, so the sheet could promise a
folder while the run went to Netlify, or refuse over a destination nobody had
saved.

**The rule.** Every act that sends a site somewhere or sets a deploy reads the
settings as SAVED in the file at that moment — `Course.asSavedNow()`, a new
`Course` read from `course_config.json`, never assigned back into a window's
model:

- `deployAndWait` reads it after the busy check and uses it for the
  destinations, the destination refusal (`deployRefusalReason` is now static
  only, so nothing can reach the window's copy through an instance property),
  `BuildFreshness.whyRebuild` (whose reason the runner writes on the trail
  after its own build first, #768) and `MultiDestinationDeployRunner.run`. The decision is the
  static `SectionDetailView.whatADeployUses(windowCourse:cloudflareAccountID:)`,
  so the suite can drive it without a view.
- The sheet reads it on every redraw (`ScheduleDeploySheet.whatTheSheetShows`
  — one ~2 KB file, and nothing cached, because a cache is #322's bug) and
  AGAIN at the press (`scheduleFromTheSavedSettings`), since a Save can land
  between drawing and pressing; the refusal note and `scheduleDeploy` both get
  the copy read at the press.
- The headless path (`AssistToolchainWork.deploy`, an in-app assistant with no
  window) already had #322's fresh copy.

**When the file cannot be read** the act is refused with
`specialNames.settingsCouldNotBeReadToDeploy` and nothing is deployed or set.
The window's copy is never used in its place: a destination has no safe
default, which is #323's rule.

**Nothing is said about unsaved settings** (#986). Until then the window, the
schedule sheet and the assistant each said so when Course Settings held changes
nobody had saved, and the trail had a line for it. A change is now written as
it is finished, so the file is what the form shows, and the sentences, the
band and the trail line are gone. The acts still read the FILE.

**Rejected** (in #335, while Course Settings still had a Save): saving automatically before the act (it writes a half-typed
setting — #265's precedent); refusing while anything is unsaved (deploying the
saved settings may be the point); using the unsaved edits for everything (the
card, both assistants, `deploy.py` and the scheduled run all read the file, and
the publish would still be mixed); fixing only the sheet (it leaves the worse
half); refreshing the window's copy from disk before the act (it throws away the
teacher's unsaved edits). A `SavedCourse` wrapper type that would make passing
a window's copy to an act a compile error was considered and left for a fourth
caller; `scheduleDeploy` and `MultiDestinationDeployRunner.run` carry a comment
saying what to pass.

Contract: `shared-rules.json` → `actsUseTheSavedSettings` (six cases) and
`specialNames.settingsCouldNotBeReadToDeploy`. Mac tests:
`ActsUseTheSavedSettingsTests`.
**Windows** looks like the same shape (`SidebarPane.xaml.cs` and
`SectionDetailView.xaml.cs` read `Configuration.AllDeployDestinations` off the
shared copy) and owes the check, the cases, the keys and the event (#357 —
not part of bundle 3, which took only the scheduled deploy's own re-read).

### What the schedule sheet says, and what it no longer lists (#396)

Two decisions of Russell's, 2026-09-30, both about the Schedule a deploy
sheet and made on v1.4.1 with his own MPM2D in front of him.

**1. The sheet no longer lists the section's unpublished classes.** It used
to end:

> One thing first — 50 classes are not published yet: … (eight names) …
> …and 42 more. Deploying now would put the site up without them. Publish
> first, look the preview over, then schedule this.

His word for it was "completely unnecessary". Classes later in the year are
unpublished ON PURPOSE all year — they are written ahead and published the
day they are taught — so the list fired on every schedule, named pages the
teacher had no intention of publishing, and its last sentence said "deploying
now" on a sheet whose whole point is deploying later. It is removed from
scheduling on both surfaces that showed it, because one builder fed both:
`ScheduledDeployPlan.description`, read by the sheet and by
`plan_scheduled_deploy` (an outside assistant over MCP). The local assistant
never showed it — `plan_scheduled_deploy` is kept off its tool list, and the
`schedule_deploy` card is built by `AssistToolRunner.explain(call:)` from its
own sentence. `ScheduledDeploy.unpublishedClasses` and the plan's field went
with it: the sheet re-plans on every redraw (#335, deliberately uncached), so
keeping the function would have read every class page of the section for
nothing, and a field the plan carries is an invitation to put the list back.

What STAYS is `plan_scheduled_deploy`'s `classes` argument: a caller that
NAMES classes is told, for each, "published, so the deploy would carry it." or
"hidden, so the deploy would ship without it." That answers somebody
who asked, and the parameter's description ("Checked for whether they are
published yet.") is pinned by `assist-cases.json` → `toolDescriptions` and the
tool-surface digest, so changing it would be a routing change. An immediate
deploy never listed unpublished classes on either platform — the mac's Deploy
button has no confirmation and `AssistWording.deployApproval` names no classes
— and it still does not.

`AssistPageVisibility.publishes(in:forSection:)` has no product caller after
this, and it is deliberately LEFT: `FileFormatsContractTests` runs all of
`file-formats.json` → `pageVisibility.readingCases` through it, so it is the
function the file-format contract is checked with. A "dead code" tidy would
remove that.

**2. The first sentence names EVERY destination.** MPM2D deploys to Netlify
AND Cloudflare Pages, and the sheet said "Deploy MPM2D Section 1 to Netlify at
…", as if only Netlify would receive it. The sentence is now
`ScheduledDeployWording.planOpening` — "Deploy {course} Section {section} to
{destinations} at {moment}." — with every destination, primary first then
each additional in the order saved, in the words the sheet has always used for
one ("Netlify", "Cloudflare Pages", a folder's path), joined the way an
immediate multi-destination deploy's result is (`MultiDestinationDeployRunner.joinedWithAnd`:
"A", "A and B", "A, B and C", no comma before "and"). Byte-identical to the
old sentence for a course with one destination. `plan_scheduled_deploy`'s
first line is the same sentence, and `schedule_deploy`'s result now reads
"Scheduled: … deploys to {every destination} at …".

**How the sentence and the run are kept from disagreeing.** The list is not a
second walk of the settings: `ScheduledDeployPlan.destinations` is
`ScheduledDeploy.deployPlan(course:sectionNumber:cloudflareAccountID:).descriptions`,
the SAME function the job's wrapper is written with at the press (and whose
descriptions become `PLANTOIR_SCHEDULED_TO`) and the run re-reads when it
fires (#323). The sheet plans from the course as SAVED on every redraw
(`asSavedNow()`, #335), and the press reads the file again. So they AGREE AT
THE PRESS, and the run then follows the file at fire time (#323, with the
after-Save sentence `settingsSaveScheduledDeployGoesWhereTheCourseDeploysNow`
when a Save changes where an already-scheduled deploy goes). One window is
NOT closed, and is accepted: a write to `course_config.json` between the
sheet's last redraw and the press by a writer the sheet does not observe
(Windows over a synced folder, a hand edit, the MCP server's own process) is
followed by the press, but the sheet still showed the old list, and no
after-Save sentence fires because nothing was scheduled yet when it was
written. The same is true of the assistant's card, computed once when shown.
Rejected: comparing the drawn list with the pressed list and refusing on a
difference — new wording and new state for a race this narrow. A side effect
worth knowing: `PLANTOIR_SCHEDULED_TO` is documented as "the destinations'
descriptions the teacher was told" and always held every destination, while
the sheet named only the primary — so the trail's "was set to deploy to
Netlify, Cloudflare Pages" had been claiming the teacher was told something
the sheet never said. It is now true.

Duplicates: the app never writes the same destination type twice
(`pruningAdditionalTargets` and the setters), but `course_config.json`
promises no uniqueness, and a hand-edited file can list Netlify twice or two
folders. The run deploys to every entry, so the sentence names every entry
once, as the file has it — no silent de-duplication.

**The assistant's card names the same destinations by TYPE.**
`AssistToolRunner.everyDestination(of:)`: "Netlify", "Cloudflare Pages", "a
folder on this computer" — never a path (a path is machinery on a card, and a
folder not chosen yet would be blank; #322's contract case pins "a folder").
Two vocabularies for one list is pre-existing and deliberate; the contract
pins both (`planOpening.cases[].sheet` and `.card`). `destination(of:)`, the
primary-only name, was still used by `list_courses`' "publishes to:" line (it says "deploys to:" since v1.4.4, #443) — not
scheduling, so out of this piece. It went with
[#403](https://github.com/russellgordon/plantoir/issues/403): `list_courses`
now says `everyDestination(of:)` too, and `destination(of:)` is deleted (a
function with a known wrong answer — a folder course with no path chosen yet
read "Netlify" — invites reuse). By type, in the card's words, because the
app's own assistant window shows that line when a teacher asks what courses
they have; `deployPlan(...).descriptions` was rejected for it, since it names
a folder by its path. Pinned by `planOpening.listCoursesLine`, which runs
every `planOpening` case plus one of its own (the folder not chosen yet)
through `list_courses` on both surfaces.

**The trail.** No new event. One CHANGED line: `scheduled deploy could not
be set`, for a refusal at the act, used to name the PRIMARY's kind whatever
caused the refusal — a Netlify + Cloudflare course refused over the
Cloudflare Account ID read "deploying to Netlify: MPM2D also deploys to
Cloudflare Pages, which needs…". It now names the destination that CAUSED it
(`ScheduledDeployPlan.refusedOver`, from `ScheduledDeployRefusal.destinationKind`,
kept only when that refusal's sentence IS the plan's problem; the note
function takes the whole PLAN, `noteRefusedBeforeAnythingWasWritten(plan:course:)`,
so neither caller can pass the refusal without its cause — the
implementation review's S1, since for a one-destination course a dropped
cause reads identically and no test would notice), and for a
refusal that is not about a destination (a time already passed, a course kept
for reference) every destination by kind, "Netlify and Cloudflare Pages". For
a course with one destination the line is what it always was. The
`activityTrail.mustRecord` entry's `carries` says so.

**Other places that say where a deploy goes**, audited for this piece:

| Surface | Every destination? | |
|---|---|---|
| Schedule a deploy sheet, first line | yes, since #396 | `planOpening` |
| `plan_scheduled_deploy` result (MCP) | yes, since #396 | same builder |
| assistant's `schedule_deploy` card | yes, since #396, by type | `everyDestination(of:)` |
| `schedule_deploy` result | yes, since #396 | `destinationsText` |
| immediate deploy's results (`deployWentOutTo`, `deployNeedsAnAnswerAt`) | yes | unchanged |
| assistant's `deploy_section` card | names none, on purpose | unchanged |
| scheduled-publish notification, after-Save sentence | yes, joined with ", " | unchanged; the different join is known and out of scope — do not "fix" one to match the other in passing |
| `list_courses` "deploys to:" ("publishes to:" before v1.4.4; MCP and the app's assistant window) | yes, since #403, by type | `everyDestination(of:)`, `planOpening.listCoursesLine` |
| refusal trail line | the cause, since #396 | above |

**Rejected**, so nobody proposes them again: keeping the unpublished list
only for classes dated on or before the scheduled day, hiding it behind a
disclosure, or dropping only its last sentence (Russell decided removal);
keeping the field and function and only not rendering them (above); also
removing the named-class check (above); deleting or renaming the contract's
`alsoSaid` key (Windows reads it with `!`, and a missing key reads like
damage — the key keeps a NEW rule, so their red is a string difference naming
#396); putting `planOpening` in `AssistWording` (the precedent for this
sheet's sentences is `ScheduledDeployWording`, pinned by the authored
`scheduledDeployRefusals`); a new top-level rule set (a sibling inside the
existing block changes no census count); naming the card's folder by path;
and "Netlify and Cloudflare", Russell's own shorthand — the product's name is
"Cloudflare Pages" everywhere else, and is kept.

Contract: `shared-rules.json` → `scheduledDeployRefusals.planOpening` (3
cases; its `note` says which surface compares WHOLE and which CONTAINS),
`scheduledDeployRefusals.alsoSaid` (rule changed, with `rejected`),
`actsUseTheSavedSettings` case 8 (the sheet names every SAVED destination, not
an unsaved removal). Mac tests: `SharedRulesContractTests.testTheSchedulePlanNamesEveryDestinationAsTheContractSays`,
`ScheduledDeployTests.testTheSchedulePlanSaysNothingAboutUnpublishedClasses`,
`ScheduledDeployAsSetNowTests.testTheDestinationsTheSheetNamesAreTheOnesTheJobIsWrittenWith`
and `.testARefusalAtTheActNamesTheDestinationThatCausedIt`, the two call-site
tests `ActsUseTheSavedSettingsTests.testARefusalAtThePressNamesTheDestinationThatCausedIt`
and `AssistSettingsFreshnessTests.testARefusalOverAnAdditionalDestinationNamesThatDestination`, and the extended
`AssistToolRunnerTests.testPlanningAndSettingADeployForLater`. **Windows**
built the same list twice (`ScheduledDeploy.UnpublishedClassesSentence` in the
sidebar dialog, and `Describe()`'s block) and had the same primary-only
sentence in `Describe()`, the card and `PlantoirTools.cs`' `schedule_deploy`
result. Since 2026-09-30 (bundle 3, #400) both lists are gone —
`UnpublishedClassesIn` and `UnpublishedClassesSentence` deleted with their
pins, no product caller being left — and every surface names every destination:
`ScheduledDeploy.EveryDestination` (the sheet's words) for `Describe()`, the
dialog's opening (its row Goes to since ruling 222.11,
`ScheduledDeploy.DialogRows`) and the MCP result, and
`DeployCommand.EveryDestinationByType` (the card's words) for the assistant's
card and `list_courses` (#404). `planOpening.cases` and
`listCoursesLine.cases` run through all of them
(`SharedRuleContractTests.EveryPlanOpeningNamesEveryDestinationInTheSavedOrder`).
Not done there: `actsUseTheSavedSettings` case 8 (rides with #357) and the
`scheduled deploy could not be set` line naming the cause (#261).

### "Plugged in, if it is a laptop" removed (#521)

Russell's decision, 2026-10-13, carried out 2026-10-16. The plan the sheet
shows (`ScheduledDeployPlan.description`, which `plan_scheduled_deploy` also
returns over MCP) listed three things the Mac must be at the moment: switched
on and awake, **plugged in, if it is a laptop**, and lid open. The middle one
was not true. launchd's `StartCalendarInterval` fires on battery as readily as
on mains, and nothing in the agent's plist gates on the power source; what a
deploy needs is a Mac that is AWAKE. The cable was standing in for "has not
idle-slept", which on battery comes sooner. So:

- the bullet is gone, and after the list, on its own line, Russell's own
  words: "On battery, a Mac goes to sleep sooner, so be sure to keep it awake
  until then." (First placed as the last bullet, as ruled; moved to its own
  line in the fixes round — the implementation review's L1 — because it is a
  sentence and does not read on from "at that moment this Mac must be:". His
  words are unchanged.)
- the assistant's two sentences — the `schedule_deploy` card and the answer
  after setting one (`AssistWording.awakeThenOnThisPlatform`) — say "on and
  awake then, with the lid open." They do not carry the battery line, so the
  dialog and the assistant differ by that one line, which was Russell's call.
  Since rulings 283.2 and 211.19 (2026-12-27) both are contract entries both
  apps read: `scheduleDeployCard`, and `scheduledDeployNeedsTheComputerAwake`,
  which ends "To cancel the deploy, ask me." "Mac" or "PC", and a PC's "and you
  signed in", are put in by each app (`shared-rules.json` →
  `specialNames.platformWording`, `machine` and `awakeThen`).
- Pinned: `ScheduledDeployTests.testThePlanSaysWhatMustBeTrueOfTheMac` (the
  absence of "plugged in", the battery line present) and
  `AssistSettingsFreshnessTests.testTheCardAndTheAnswerNeverAskForACable`.
- plantoir.app: `website/pages/day-to-day.html` said "Schedule the deploy for
  7:00 on Monday and close the laptop", which contradicts "lid open"; it now
  says to leave the computer on and awake. The `schedule-{light,dark}.png`
  shots still show the old bullet and are retaken at the v1.7.2 cut.

**Windows did the same on 2026-10-16 (#547).** Its task was already registered
battery-allowed (`DisallowStartIfOnBatteries=false`,
`StopIfGoingOnBatteries=false`, `TaskScheduling.cs`), so the line was untrue
there too. It was in FIVE places, not the four the issue first named: the
sidebar dialog's opening sentence, the bullet
in `ScheduledDeploy.Describe()` (what `plan_scheduled_deploy` returns), the
in-app assistant's card (`AssistAgent`), the `schedule_deploy` answer
(`PlantoirTools.ScheduleDeploy`) and the outside assistant's instructions
(`McpInstructions.Text`). All five now drop it; the card and the answer said the
mac's "on and awake then, with the lid open." through one constant,
`ScheduledDeploy.AwakeThenWithTheLidOpen`, which since ruling 257.2 (#1179) goes
on "and you signed in."

- **The battery line in Windows' own words.** The mac's sentence says "a Mac",
  so Windows has its own: `ScheduledDeploy.OnBatterySleepsSooner`, "On battery,
  a PC goes to sleep sooner, so be sure to keep it awake until then." (Russell,
  2026-10-16; on battery a PC's power plan, and Modern Standby, sleep it
  sooner, and a sleeping PC does not deploy.) It sits on
  its own line after the list in `Describe()`. It is **not** in the dialog,
  whose paragraphs became six rows with ruling 222.11 (2026-12-24;
  `scheduledDeployRefusals.dialogRowsOnWindows`, `ScheduledDeploy.DialogRows`,
  drawn by `FactsQuestionDialog.TheFacts`): the row Until then says "Stay signed
  in, and leave this PC on and awake, plugged in, with the lid open" (signed in
  since ruling 257.2, #1179), which is advice, and the task still runs on
  battery. Nor is it on the card or in the
  answer, matching the mac, where that was Russell's call.
- **The battery line has no contract entry.** No contract holds it on either
  platform (what asks a PC's teacher to stay signed in is in
  `scheduledDeployRefusals.staySignedInOnWindows` since #1179), so there is no
  `specialNames.platformWording` entry either: that rule covers sentences stored IN `contracts/` that name the computer. If this
  one is ever lifted into a contract, it is written once as "On battery, a
  {machine} goes to sleep sooner…", which "a PC" and "a Mac" fill with no
  rewording.
- **No routing re-measurement.** The issue said the `McpInstructions` edit owed
  one. It does not: `McpInstructions.Text` is the MCP `instructions` field
  (`Program.cs`), the local router never reads it, and nothing digests or pins
  it. `scripts/test_tool_surface_digest.py` hashes the local tools'
  descriptions, and `EveryDescriptionIsTheContractsOwn` compares tool
  descriptions, not instructions.
- **Pinned:** `ScheduledDeployTests.ItSaysWhatMustBeTrueOfTheComputer` (no
  "plugged in"; the battery line present as a whole line),
  `ScheduledDeployTests.TheDialogSaysItsFactsInRowsAndNoParagraph` (the dialog's
  rows, since ruling 222.11), and
  `AssistantReadsSettingsAtTheCallTests.TheCardTheAnswerAndTheInstructionsNeverAskForACable`
  (no cable in the card, the answer or the instructions; no battery line on the
  card or in the answer). It is in that class, not `ScheduledDeployTests`,
  because the answer needs the `FakeScheduler` of the `SharedActivityState`
  collection. The opt-in `MenuBarUiTests` also checks that the dialog
  RENDERS its rows and not the battery line.
- **Still to do:** `site/img/schedule-windows-{light,dark}.png` still show the
  old sentence. A later piece of the v1.7.2 release retakes them. Windows' "If
  it is asleep at that time, nothing happens and the site stays as it is." in
  `Describe()` was left as it is. With `StartWhenAvailable=true` a missed
  start may run when the PC wakes, inside the lateness window, so that sentence
  may be untrue. It has to be MEASURED before it is reworded, and a `windows`
  issue ([#554](https://github.com/russellgordon/plantoir/issues/554)) asks
  for that. *(Measured and reworded since, 2026-10-31: see "A sleep across
  the moment, measured (#554)" under the Windows section below. The sentence
  WAS untrue.)*

**REJECTED, again:** a wake timer (`pmset schedule wake` /
`IOPMSchedulePowerEvent` — needs administrator rights and fails silently; the
doc comment at the top of `ScheduledDeploy.swift`) and a power-assertion
helper holding off idle sleep until the run (battery drain overnight, a
process alive while Plantoir looks quit; Russell, 2026-10-13). **NOT
MEASURED:** a scheduled run on a MacBook on battery, lid open, Plantoir quit —
the issue's "measure before deciding" was overtaken by Russell's decision,
which rests on launchd's documented behaviour, not on a run.

## On Windows since bundle 3: the scheduled run is Plantoir

Since 2026-09-30 (the Windows parity run's bundle 3: #347, #289, #239, #309,
#297, #218). Until then a Windows task ran `powershell.exe -File <wrapper>`,
written when the teacher pressed Schedule, with the destinations and the
Cloudflare Account ID baked in — so nothing of Plantoir's ran at the moment
itself, and every rule that has to be decided THEN (how late is too late,
whether another program is building the course, whether the task still stands,
where the course deploys now) had nowhere to live.

**What a task runs now.** `"<Plantoir.exe>" --run-scheduled-deploy "<task
name>"`. `Program.Main` takes that branch before WebView2's folder, the COM
wrappers and `Application.Start`, so no window appears; the job — working
folder, course, section, the moment it was set for, and where the teacher was
TOLD it would go — is a small JSON file beside the wrappers
(`TaskScheduling.JobPath`), found from the task's own name. `ScheduledRun.Execute`
then, in the contract's order (`theDestination.order`):

1. **The lateness window** (#239): `abs(now − moment)` against the course's
   `scheduled_deploy_may_run_late_days`, read at the run; too late stands down
   `tooLateToRun`. The key is preserved on every save (`CourseConfiguration`
   is a JObject edited key by key), and all ten `howLateIsTooLate` cases and
   seven stored-value cases run.
2. **The wait for the course** (#289): another program's `build` or `publish`
   lease — never a `preview` — is waited for, looking again every 15 s on the
   wall clock for up to ten minutes, take-then-check with the run's own
   `build` + `publish` leases; still busy, it stands down `courseWasBusy`, its
   leases released first, with `scheduled publish waited for the course` on the
   trail. **Since #477 the same look also waits for a live copy of the app's
   tools into the working folder** (another program's
   `toolchain-copying.<pid>` marker, the run's own never counted), taking no
   lease while one is live; a copy still live at ten minutes stands it down
   `couldNotRunAsSetNow` with `wrapperCouldNotBeWritten` — never
   `courseWasBusy`, which would be false about the course.
3. **Whether the task still stands**: registered, and its job still naming
   this run's moment. A task cancelled or re-set while the run waited deploys
   nothing and writes nothing.
4. **The settings as they are now** (#347): `ScheduledDeploy.RefusalOf` — the
   ONE keyed decision the schedule sheet's `Problem` also uses, so there is no
   second copy of the refusals — for every destination, with the Account ID
   read from the app's own settings. A refusal stands down
   `couldNotRunAsSetNow` with the reason clause; a destination that differs
   from what the teacher was told goes ahead and says so
   (`scheduled publish read the course's settings`).
5. **The folder's tools, brought up to date (#477), then the wrapper.**
   Holding both leases, the run copies the recipe beside `Plantoir.exe` into
   the working folder (`ToolchainReadiness.RefreshWorkspace`: the existing
   launchers, then `.toolchain\`, through the same `Ensure` and marker the
   window uses) — so a 06:30 run after an update builds with the tools it
   carries, not the ones from before an update nobody has opened the app
   since. A copy that fails, or that is still waiting its turn behind another
   program's copy when the run's ten minutes (counted from step 2's start)
   are up, stands down `couldNotRunAsSetNow` with `wrapperCouldNotBeWritten`;
   a task cancelled or set again during a long copy deploys nothing. Then the
   wrapper, written from those settings under the task's OWN name (#309's
   trap: never recomputed), and run. The task is then cleared (it is
   one-shot); the wrapper's record stays.

**Why the run copies, and why before the wrapper (#477, Russell's ruling
2026-10-15: fix it inside Windows, no contract change).** The run is
`Plantoir.exe` with no window, and until #477 it never touched `.toolchain\`:
after an update it built from the OLD recipe until somebody opened the app on
that folder, and a run that fired while a window was copying built from a mix
of old and new files. The copy goes after the settings decision (so a deploy
that stands down for its settings copies nothing) and BEFORE the wrapper
because the wrapper's fingerprint step (`TaskScheduling.cs`, the
`section_fingerprint.py` call) and `preview.ps1 --build-only` both read
`.toolchain\`: written first, the wrapper would bake the new program's
`SectionPublishState.CurrentRule` beside the old fingerprint script. It holds
the leases because it is part of the deploy; the WAIT in step 2 holds none,
as `workLeases.declining.whyTheScheduledPublishWaits` says. The contract's
order (`theDestination.order`) is unchanged — lateness, wait, still standing,
settings — and neither `whyTheScheduledPublishWaits` nor the order mentions
the copy, which is Windows-only by the ruling; this paragraph is where that
difference is recorded. The stand-down sentence is the contract's own
`wrapperCouldNotBeWritten` ("Plantoir could not get the deploy ready on this
computer when the time came"), true for a failed copy and for one still
running, so no new key; the trail lines are the run's own
(`scheduled publish waited for the course` — "waited N s for Plantoir to
finish getting the working folder ready (process P), and went ahead / stood
down", and when both stood in the way "waited N s for another program on this
computer to finish with the course and for Plantoir to finish getting the
working folder ready (process P), and went ahead" — and `working folder tools copied`, "got the working folder ready for
a scheduled deploy — …").

**When an update made it longer, the section says so afterwards (#836, ruling
218.5, 2026-12-24).** The wrapper's success record gets a fifth line from the
run, `longer <seconds>`, with the record's own date kept, and the section's
green notice ends "It took 14 seconds longer because Plantoir had been
updated." (`shared-rules.json` → `firstScheduledDeployAfterAnUpdate`). Under
ten seconds nothing is said; the notification never says it; there is no line
beforehand and no Get Ready Now on Windows. Two things decide the number, both
in `ToolchainMirror.MirrorPass`:

- **An update is told file by file, from the manifest against the folder's
  index**, never from the count of changed files. On a VM every ordinary run
  changed 27 files. They are thought to be what a build's Python leaves
  compiled in `.toolchain\scripts`, removed by the next copy: a deduction from
  the code, not a list from the disk, and the test does not rest on it. With no manifest or no index nothing is claimed.
- **Only what a copy with nothing to do never does is timed.** Every copy
  lists both folders and looks once at each file, about 9 seconds there, so
  its whole time would have said "23 seconds" of an update that added 13. A
  file that look does not find identical is timed from its second look on
  (hashed, stamped or copied; an update gives nearly every tool a new time),
  and so are an update's removals and the writing of the index.

The line joins the record a moment after the wrapper wrote it, so a teacher
looking at the section just then sees the sentence arrive.

**Copies take turns.** Two copies into one folder at once were measured
(i5-8365U, 16 GB, Windows 11 Pro 26200, 2026-10-15; 2,004 files, 26.9 MB
including 1, 2, 3 and 5 MB files; two .NET 9 processes started on the same
UTC tick, each `File.Copy(src, dst, overwrite: true)` then
`SetLastWriteTimeUtc`, as `ToolchainMirror` does): in 5 runs, 36 failures
across 9 of the 10 copier processes (3+1, 2+2, 0+1, 1+2, 12+12), every one an
`IOException` 0x80070020 sharing violation, the 5 MB file hit in 4 of the 5.
The destination was byte-identical every time — the other copier had written
the file — but each copier would have reported a FAILED copy, and a failed
copy stands a scheduled run down. Writing to a temporary name and
`File.Move(tmp, dst, overwrite: true)` was WORSE (3 runs): 855 failures, all
`UnauthorizedAccessException` 0x80070005, with 4, 710 and 141 `.tmp` files
left behind. So every copy (window or run) writes its marker FIRST, then
waits while a live marker written BEFORE its own stands — an earlier moment
on line 3, or the same moment and a lower process id
(`ToolchainReadiness.MustWaitFor`; a moment not in the one shape both apps
write counts as NOT earlier, so two copies facing one unreadable marker
cannot both wait on it). A window waits for as long as it takes, with its
banner up; the run gives up on its own ten-minute clock. Caveats on the
numbers: `%TEMP%` with Defender real-time scanning on, and the copies ran
unconditionally — `ToolchainMirror`'s compare-first skip narrows the window
on a warm folder, not on the cold one an update leaves.

**Rejected:** standing down `courseWasBusy` for a copy (a false sentence
about the course); building from whatever `.toolchain\` holds (the mix the
issue describes); a contract case for both platforms (the ruling — the mac
is asked whether it has the gap instead; it had, and #748 part 4 closed it
on the mac with the same marker, going ahead where Windows stands down,
`scheduledRunGetsItsFolderReady.platformDifferences`); copying to a temporary name and
renaming (measured above); and capping the WINDOW's wait and then copying
anyway (it would bring back the two-copies-at-once failure the turn exists
to prevent).

**Measured end to end on this Windows PC** (Intel Core i5-8365U, 4 cores / 8
threads, 15.7 GB, NTFS, Windows 11 Pro 25H2 build 26200, 2026-09-30): a real
task registered through `schtasks`, due two minutes later, against a throwaway
working folder whose course had been moved from Netlify to a folder after
scheduling. It fired at 19:22:00; the trail said *"was set to deploy to
Netlify; the course deploys to <the folder> now, so it went there"* at
19:22:02; the stand-in `deploy.ps1` was handed `--to-folder <the folder>`; the
`succeeded` record was filed under the folder's id at 19:22:04; the task, its
job and its wrapper were gone afterwards; no window appeared and no Plantoir
process was left.

**The command carries the task's NAME, not the job's path — measured.** The
first version passed the job's path; in the deep folder the probe ran from,
`"<exe>" --run-scheduled-deploy "<job path>"` was 548 characters and `schtasks`
refused it outright (*"Value for '/TR' option cannot be more than 261
character(s)"*). A name is a few dozen characters wherever the working folder is.

**The task's settings, and whether a missed start runs late (#239's CHECK; fix round, ruling 1).**
At first the task was made with `schtasks /Create /SC ONCE`, which writes no
`<StartWhenAvailable>` and sets `DisallowStartIfOnBatteries` and
`StopIfGoingOnBatteries` TRUE (read back with `/Query /XML`): a laptop on battery
at the moment never published, and left no record. Since the bundle 3 fix round
the task is registered from XML (`TaskScheduling.TaskXml`, through `/Create
/XML`) with the battery gate off, not stopped by unplugging, and
`StartWhenAvailable` true, its StartBoundary written in one invariant form (no
locale date format is guessed). `TaskDefinitionTests` schedules through
`Schedule()` and reads the registered task back from the real Task Scheduler.

**Measured** (this PC, on mains, flag read back true, 2026-09-30 20:07–20:22):
a task registered with its start two minutes already past did NOT run within
15 minutes (Last Result 267011) — a start already past when the task was
registered is not treated as missed. That task had no repetition; the task has
been tried again every five minutes since #1179, and this was not measured
again (Plantoir registers no moment already past). Two earlier simulations (before the fix)
agreed. A start missed while the PC was ASLEEP is measured since 2026-10-31 —
the next paragraph; one missed while it was switched OFF is still not.

**A PC switched off across the moment (#1179): the trigger has an end.** Until
v2.0.0 the task had `StartWhenAvailable` true and no `<EndBoundary>`. Microsoft
says that setting does nothing for such a task: it "applies only to time-based
tasks with an end boundary or time-based tasks that are set to repeat
infinitely" ([StartWhenAvailable](https://learn.microsoft.com/en-us/windows/win32/taskschd/tasksettings-startwhenavailable)),
and a task set to run once does not run after a reboot unless it has an expiry
date ([KB 2437520](https://learn.microsoft.com/en-us/troubleshoot/windows-server/system-management-components/scheduled-task-not-run-upon-reboot-machine-off)).
So `TaskXml` now writes one, a year after the moment
(`TaskScheduling.EndOfTheTrigger`). REJECTED: an end at the course's lateness
window, or at the longest one offered (two weeks). The run itself is what
cancels a deploy that is too late and tells the teacher; Windows never starts a
trigger that has ended, so nobody would be told. A deploy set by v1.6.0 to
v1.9.3 keeps its old task until it is set again. Pinned by
`TaskDefinitionTests.SchedulingRegistersATaskThatIsStillStartedAfterThePcWasSwitchedOff`
and, read back from the real Task Scheduler,
`TheRegisteredTaskKeepsTheFourSettingsAndCarriesItsToken`.

**Nobody signed in at the moment (#1179, ruling 257.3).** Tried in a Windows 11
VM on 2026-12-26, with the end boundary in place, each case once:

| the PC | the deploy |
|---|---|
| off across the time, signed in as soon as it was on | went out 9 min 15 s after the sign-in |
| off across the time, signed in 20 minutes after it was on | Windows tried once, 8 minutes after it was on, found nobody signed in (Task Scheduler event 332), and not again in the next 62 minutes |
| on but signed out at the time, signed in 15 minutes later | tried once, at the time itself, and not again in 62 minutes; it went out after a restart with an immediate sign-in |

So `StartWhenAvailable` buys ONE try. The dialog promises "the next time the PC
is on and you are signed in", and the change makes that true
(`shared-rules.json` → `scheduledDeployCancellation.missedOnWindows`):

- **The start is tried again every five minutes** from its moment on
  (`<Repetition>` in the same `TimeTrigger`, `TaskScheduling.TryAgainEvery`),
  with no duration, so until the trigger's end a year on. A try with nobody
  signed in does nothing; the first after the sign-in runs the deploy.
- **The job runs once only.** The run removes its task when it ends, and a
  start queued meanwhile goes with it. Two guards, since a task left standing is
  now started again: a task Windows will not remove loses its job file, so later
  starts find nothing to do; and a run writes a mark beside the job
  (`<task>.begun`, holding the job's token) just before it deploys, so a run cut
  short part way is not begun again. The mark is not IN the job: the teacher may
  set the section again at that instant, and writing the job would undo that.
- **When Plantoir opens** it asks Windows to start (`schtasks /Run`) every
  scheduled deploy whose time has passed and that has not begun
  (`TaskScheduling.StartWhatWasMissed`), for a PC where the tries do not start,
  and for a deploy set by an earlier version, whose task has no repetition. One
  that came due while a new version was being installed goes out by the same door
  (#781, `documentation/12-windows-app.md`). The
  trail says so (`missed scheduled deploy started`).
- **The clock never shows a try.** Past the moment, Task Scheduler's Next Run
  Time is the next try, so `TaskScheduling.Describe` gives no next run then.

REJECTED: a second trigger at sign-in (`LogonTrigger`). Whether an ordinary
account may register one was never established, a school may refuse it, and a
refused trigger refuses the whole task; the repetition asks for nothing the
timed start did not already have. NOT YET TRIED on Windows (written with no
machine): that Task Scheduler does try again after event 332, and that it keeps
the repetition as written. The trial is in
`windows-app/notes/1179-missed-deploy-at-sign-in.md`.

**A sleep across the moment, measured (#554).** The machine: Lenovo
20QES70500, Intel i5-8365U, Windows 11 Pro 26200, on mains; `powercfg /a` lists
Modern Standby (S0 Low Power Idle) and Hibernate, no S3. The installed
Plantoir 1.9.0 scheduled ICS3U Section 1 of a test working folder to a FOLDER
destination through `plantoir-mcp.exe` (`plan_scheduled_deploy`, then
`schedule_deploy`), for T = 19:33:00. The registered task read back
`StartWhenAvailable` true, both battery gates false, `MultipleInstancesPolicy`
`Queue`, no `WakeToRun`. A separate task of the probe's own, registered as the
ordinary user (no administrator rights needed) with `<WakeToRun>true</WakeToRun>`,
was set for T + 3 min, and the PC was suspended at T − 1 min through
`SetSuspendState(FALSE, FALSE, FALSE)` (P/Invoke; `rundll32
powrprof.dll,SetSuspendState` was avoided, because it cannot pass the BOOLEANs
and is known to hibernate). The System log (Kernel-Power 42/107/506/507,
Power-Troubleshooter 1), the task's `LastRunTime`, and the trail:

| time | what happened |
|---|---|
| 19:32:00.1 | suspend called; Kernel-Power 42 "entering sleep", reason Application API, target state 5 — this PC HIBERNATED, not Modern Standby |
| 19:33:00 | T — the PC is hibernating; nothing runs |
| 19:35:48.5 | woken by the timer (Power-Troubleshooter: "Wake Source: Timer — … 'Plantoir 554 wake probe' …"), 12 s before that task's own 19:36:00; the PC comes back into Modern Standby, screen off |
| 19:35:48 | **Plantoir's task starts** (`LastRunTime`) — 2 min 48 s after T, the same second the PC woke |
| 19:37:36 | trail: "got the working folder ready for a scheduled deploy — 34 files brought up to date … in 100.4 s"; the build starts 19:37:42 |
| 19:38:09 | Kernel-Power 42 again, reason **System Idle**, target state 5: the PC hibernated by itself, 2 min 20 s after the timer wake, mid-build |
| 20:15:35 | woken again (wake source Unknown — the power button); the same run carries on |
| 20:15:49 | trail: the deploy finished; the folder destination written; run record `succeeded`; the task and the job gone |
| 20:15:50 | trail: "told the teacher how a scheduled deploy went, with a notification" |

So **"If it is asleep at that time, nothing happens" was untrue.** A moment
missed while the PC slept ran when it next woke, inside the window (the
default week), and the run SURVIVED a second hibernation mid-build and finished
on the wake after — 42 min 49 s after T in all. `Describe()` now says so:
"Plantoir does not wake the computer up. If it is off or asleep at that time,
Windows deploys the next time the PC is on and you are signed in. If that is
more than {window} late, the deploy is cancelled, and the site stays as it is."
(ruling 223.16 of 2026-12-24, #1179; before it the sentence said "when the
computer next wakes instead", which is not what happens to a PC that was
switched off). Course Settings' caption, Help and the dialog's rows say the
same thing. The course's own window is
named in the setting's words (`ScheduledDeploy.WindowInWords`, pinned against
`scheduledDeployCancellation.wording.settingChoices` by
`ScheduledDeployTests.TheWindowIsSaidInTheSettingsOwnWords`; Windows offers no
control for the setting yet, so a window chosen on a Mac is the only way it is
not a week). The bullets above it ("switched on, and awake — not asleep…") and
the dialog's "Plantoir does not wake it up." stay: they are about deploying ON
TIME, and both are still true.

What this does and does not show:

- **The wake was the probe's, not Plantoir's.** Plantoir still sets no wake
  timer (the top of `ScheduledDeploy.cs`). The run started at whatever woke the
  PC; with no probe it would have been the power button at 20:15, 42 minutes late.
  That a non-admin user CAN register `WakeToRun` was confirmed on the way
  (it read back true) — it is not a reason to adopt one: a timer wake here gave
  2 min 20 s of screen-off Modern Standby before the PC hibernated again on
  idle, less than one cold run's folder refresh (100 s) plus a build, so the
  deploy finished only on the NEXT wake anyway.
- **It hibernated, both times.** The suspend call and the later idle sleep both
  logged target state 5 and resumed "from Hibernate". A plain Modern Standby
  across the moment (screen off, no hibernation) was not isolated; the run
  did make progress during the 2 min 20 s of Modern Standby after the timer
  wake, so a task can run in it.
- **Switched off** across the moment: not measured. By Microsoft's description
  the task of that day would not have run (see "A PC switched off across the
  moment" above). Here the task started the same second the PC woke, which looks
  like the ordinary timer firing late, not a missed start being caught up.
- **Woken OUTSIDE the window: not measurable here today.** The shortest window
  is a day, so the run's `tooLateToRun` path after a real sleep would need the
  PC asleep for over 24 hours. The decision itself is pure code
  (the `scheduledDeployCancellation` lateness cases, run by
  `ScheduledRunTests`), and the run reads it the same way whatever woke the PC.

**A crash between writing the job and replacing the task** (the fix round's
order, job first): the task's arguments carry the setting's TOKEN as well as its
name, and a run whose task token differs from the job's does nothing and leaves
the task alone — so an old task cannot run on a new job's settings.

**One task per section per working folder** (#309, mac #237):
`Plantoir deploy <CODE> section <N> <folder id>`, the id being
`FolderContainers.FolderIdentifier` — the one this folder's builds folder
already uses. Every reader (the clock, the menu, cancel, removal, rename,
rollover) finds a folder's tasks by the working folder the task's own job
names — or, for a task set before the update, the folder its old wrapper
names (`$toolchainScripts = Join-Path '<folder>' …`) — never by rebuilding a
name, so an old-named task keeps being shown, cancelled and run. Scheduling a
section this folder set before the update retires the old task only AFTER the
new one is accepted. The listing is one `schtasks /Query /FO CSV /NH` for the
whole machine, remembered for two seconds because the sidebar asks per section.
Records and folder-problem findings are filed as
`<CODE>-section<N>.<folder id>.txt`; a record an old task writes under the
folder-less name is filed under its folder by the sweep, from its wrapper, and
one whose wrapper is gone is shown nowhere (the mac's stated limit, for the
mac's reason: folder A's failure must not appear in folder B).

**Removing a course or a section turns its deploys off FIRST** (#239):
`ScheduledDeployRemoval.TurnOffFirst`, asked of the scheduler (a section
removed on an earlier build left its task behind and took its number out of
the settings) and scoped to this folder. A cancel that fails removes nothing
and says `couldNotTurnItOff…`; a removal that fails after the cancel says
`removalFailedAfterTurningItOff…`; the confirmation says
`confirmation…Removed…` first. Until then Windows turned a section's deploy
off AFTER archiving and ignored a failure, and a course's not at all — and on
this side an orphan reports SUCCESS for every folder and Cloudflare course.
Rename and rollover follow the same scoping. Every `provedBy: run` case is
named against the test that plays it
(`ScheduledDeployCancellationTests.EveryRunCaseInTheContractIsPlayedHere`),
so a case added on the mac fails by name here; the three `sourceHasNoCancel`
cases name mac files, and the rule is checked against `CourseRestorer.cs`.

**Tasks set before bundle 3 drain; they are not migrated.** They run the old
`powershell.exe -File <baked .ps1>` once and then have nothing left to do.
Migrating them at app start was rejected: it rewrites an alarm the teacher
set, through the one step that can lose it, for a task that ends itself by
running. For their one remaining run they keep the old behaviour — the
destination baked in, no wait, no lateness check.

**Rejected on the way:** re-implementing the refusals in the wrapper's
PowerShell (#347's option (b), a third copy of them); re-registering tasks at
Save (option (c), misses every other writer of the settings); hosting the run
in `plantoir-mcp.exe` (a console program, with no identity a notification
could carry); creating tasks from XML to escape the 261-character limit (more
surface than a shorter argument, and it would have changed the battery
settings silently); a sweep that deletes tasks whose course is gone (the
mac dropped it: the only code that would delete something a teacher set on
purpose, and wrong in silence whenever `courses\` reads empty).

### The notice arrives while the section is open (#218)

**The CHECK.** Windows re-read the band and the sidebar badge when a window
was ACTIVATED and when a section opened — never while the app simply stayed in
front. Now `ScheduledPublishWatcher` is ONE `FileSystemWatcher` for the app on
`scheduled\unanswered`, each window marshalling to its own UI thread and
refreshing both together; a dismissal in the app raises it too, and a finished
run's trail line is written then rather than at the next launch.

**Measured on this Windows PC** (as above), 40 trials each, a record read at
the FIRST event the watcher raised: written in place 21, 21 and 18 of 40
readable; assembled in `%TEMP%` and moved in 40 of 40, every run. So every
record this app writes is assembled outside the folder and moved in —
`ScheduledPublishOutcome.Record`, and the wrapper's `Write-Outcome`, which
writes beside the folder and `Move-Item`s in. Two differences from the mac,
both deliberate: Windows' watcher also reports a file that GROWS
(`NotifyFilters.Size | LastWrite`), so an old wrapper's in-place write is read
again when its content lands and no per-file watch is needed; and the reader
no longer deletes an EMPTY record less than a minute old — it used to delete an
unusable record on sight, which with a watcher would have destroyed the very
news it was woken for. The badge already had hover text; the mac's
"notice floats in the middle of an empty window" was not reproduced here
(the band is an InfoBar at the top of the section).

**"40 of 40, every run" stopped being true under load, and the cause was the
READ, not the record (#417, 2026-10-01).** The 40-trial test went red 2 runs in
10 when the bundle-8 reviewer measured it on this PC, and 14 in 35 under load (an
eight-process Python fuzz beside it, i5-8365U, 16 GB, Windows 11 26200). Read
inside the event handler, every failing trial's record EXISTED and was whole;
the read threw `IOException … being used by another process` — 21 of 1,400
first-event reads. Something else on the machine (not identified; a scanner or
indexer is the usual suspect) opens a new file with write access for a moment,
and `File.ReadAllText` asks for `FileShare.Read`, which refuses to share with a
writer. A teacher would have seen it as the notice NOT arriving until the
window was next activated — the exact gap #218 closed. `ReadPath` now opens the
record sharing ReadWrite|Delete, which reads the same bytes beside that holder:
30 runs of the class after the change, 30 green, under the same load.
`ARecordHeldOpenForWritingByAnotherHandleIsStillRead` pins the collision
deterministically (another handle holds the record open for writing; the old
reader returned null). **Rejected:** a retry with a pause, as the issue first
suggested — a guessed interval for something the open mode removes — and
skipping trials whose record "is not there yet", which was the first hypothesis
and was disproved by the instrumented runs (the record was always there). The
mac has no share modes; nothing to mirror.

**The notification itself landed in parity bundle 8** (#212's Windows half,
#324): the scheduled run posts a toast in the section's own sentence, and a
click opens that section (`ScheduledPublishToast`; trail `scheduled publish
notification`). It is unproven on a real click (the desktop was locked), and
nothing about it is ledgered — `NamedGapLedger` has been empty since bundle 9,
but for a few hours on 2026-10-16 when mac #524's sixteen plan-table
sentences were held against #548 until #548 landed them.

## Deploy and publish: the two words (v1.4.4, #443)

**The rule (Russell, 2026-10-03; decisions on the inventory 2026-10-04):
DEPLOY is what puts a site online — Netlify, Cloudflare Pages or a folder.
PUBLISH is only marking a page so a deploy includes it; nothing leaves the
computer.** Every sentence a teacher reads uses each word in its own sense.
Until v1.4.4 the two were mixed: Course Settings said "Also publish to, for
redundancy" under a header that said Deploying, the scheduled deploy's
notification said "…published on its own to…", and the launchers said
"Nothing was published." after refusing a deploy.

**What changed on the mac, the launchers and the shared Python** (the
sentences themselves are in the contracts and the code, not repeated here):
Course Settings ("Also deploy to, for redundancy"; the caption now starts
"Deploying sends your website to every destination…" because a plain swap
read "Deploying deploys"); the coverage-map switch is **"Include the
curriculum coverage map"**, the wizard's existing label, so one setting has
one name (both refusals in `SpecialNames` quote it); every scheduled-deploy
sentence and the success notification ("…deployed on its own to <place>.
Your website has the new pages." — "your website" rather than "your
students", because for a FOLDER destination the students see the pages only
once the school's host serves that folder); the quit, update-held, rename,
settings-saved, links-checklist, site-health and rollover sentences; the
credential sheets ("the deploys are coming from you", "stops your deploys
working"); every `deploy.sh`, `deploy.py` and `build_site.py` line that meant
a deploy. Copy a Page keeps "publish" (it IS the right word) and adds the
deploy it was silently claiming: "…until you publish them and deploy."
Obsidian's own add-ons "can put these pages online" — neither of Plantoir's
words, for somebody else's tool.

**What deliberately did NOT change**, because something parses it or a key
is frozen: the `PUBLISHED_FOLDER=` marker, the work-lease kind `publish`,
frontmatter `publish:` / `publishForSectionN`, tool names (`publish_pages`,
`explain_publishing`…), contract KEYS (`scheduledPublishStopped`,
`rolloverTurnedOffTheScheduledPublish`, `settingsSavedWhilePublishing`…),
`ActivityTrail.Event` raw values ("scheduled publish finished" and the rest —
never written into a line), Swift type and file names, and the 13 tools the
local model is shown.

**Three couplings that must move together**, and did, in one commit each:
- `deploy.sh`'s "Not every page could be copied into the deploy folder"
  line, `FailureExplainer.folderCopyDidNotFinishExplanation`'s matcher and
  `app-rules.json` → `failureExplanations.cases` (decision 1). Rewording the
  launcher alone gives the teacher the raw line back;
  `scripts/test_deploy_folder_target.py` fails if the cross line has no case.
- The build's "❌ Nothing to deploy for <course> Section <n>: …" lines and
  their `failureExplanations` output fixtures (the app matches the reason
  half, "no front page, so no website was produced", which did not change).
- `ScheduledDeploy`'s run line keeps the words "set to deploy to": the
  contract's `theDestination` cases read `notesTheChange` by that phrase.

**The trail: lines changed, keys did not.** A trail that spans the upgrade
says "scheduled publish" before v1.4.4 and "scheduled deploy" after, so a
search looks for both (`activityTrail.note` says so). Rejected: leaving the
lines alone so searches stay whole — rule 5 says a changed behaviour changes
its line, and a teacher reads these lines in a problem report. Rejected:
renaming the keys too — they are pinned between both apps' code and the
contract, and no teacher ever reads one.

**What outside assistants read** (decision 5): `list_courses` says
"  deploys to: " and four descriptions only MCP clients see (`list_courses`,
`re_date_classes`, `make_room_for_classes`, `plan_scheduled_deploy`'s
`classes`) say deploy. The local 13-tool digest is unchanged
(`46b96562…2cd96cb6`); the MCP digest moved `85bc3f80…05aa7639f` →
`a7c0823d…ad04e1733`. Measured before shipping, as `toolDescriptions.rule`
asks, as a PROXY because the real readers (Claude Code, Codex) cannot be run
as a controlled suite: the smaller assistant on the whole 37-tool MCP surface,
11 probes × 10 trials, 70/110 before and 70/110 after, identical probe for
probe, 0 inversions (M4 Pro, b10435;
`research/ai-assist/outside-assistant-descriptions-443-results.txt`).

**The guard.** `scripts/test_deploy_words.py` scans the mac app's string
literals, all six launchers (`.sh` and, since #441, `.ps1`), the shared
Python and, since #441, the Windows app's product sources (`Plantoir`,
`Plantoir.Core`, `Plantoir.Mcp`: C# string literals and XAML, `bin/` and
`obj/` pruned) for 46 exact phrases that each meant a deploy and said
publish. Exact on purpose: a guard on the bare word fails on "Publish Unit 2,
Day 3", which is right — and so does "for publishing", which #441's review
found in page-sense text on both apps (`AssistCardCommand.swift`'s "stays
rejected for publishing", `undo_last_change`'s "the fix for publishing the
wrong class"), so the Windows-only additions are whole phrases ("rebuild this
site for publishing", "Next publish will ask"…). It cannot see a NEW wrong
wording, comments (C# `//`, XAML `<!-- -->`, `#` lines) or either app's
tests, and it skips both apps' frozen trail event keys.

**The mac must KNOW: the guard now couples the two apps.** Every clone
carries `mac-app/` and `windows-app/`, so `verify.sh` on the mac fails on a
Windows sentence that says publish for a deploy, and Windows'
`PythonToolchainTests` fails on a mac one. That is deliberate — the words
rule is one product's — and a red line naming a file under `windows-app/` is
a Windows sentence to fix (or a Windows issue to open), not damage to the mac.

**Windows (#441, v1.4.4)** inherited the shared Python and `deploy.sh`'s words
free and matched the rest in one change: `deploy.ps1`'s twins (the scheduled
refusal, both reference refusals, the three rebuild lines, the folder copy,
the credential heredocs) and its own lines with no mac twin (`--help`'s token
line, "Unknown deploy target", the blank deploy folder refusal, "Deployed."
after a folder copy, "Next deploy will ask"); `FailureExplainer.cs`'s matcher
in the same commit as the line it reads; `CredentialRequests.cs`;
`AssistWording.cs`; every `scheduledPublishStopped` sentence, notification
and toast line; the coverage switch and its refusals; the views; the MCP
descriptions and `list_courses`' line; and the Windows-only trail lines and
scheduled wrapper. It also added the caption under "Also deploy to, for
redundancy" that the mac had shown alone, and the sidebar's warning hover
took the mac's whole sentence, dropping its date for the mac's reason. Two
Windows-only cancel sentences were reworded by ruling rather than copied: a
cancelled launcher run in `plantoir-mcp` says "This was stopped before it
finished." (`deploy_section` runs `preview.ps1` as its build leg, so naming
either launcher would be wrong half the time), and `rebuild_preview` says
"The preview build was stopped before it finished."
