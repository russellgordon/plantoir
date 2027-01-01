# 5. The Build Pipeline (`build_site.py`)

[◀ Previous: Course Setup](04-course-setup.md) · [Back to index](README.md) · [Next: Quartz Customizations ▶](06-quartz-customizations.md)

`scripts/build_site.py` (~4,300 lines) is the engine of the toolchain. Given
a course code and section number, it assembles a complete, customized Quartz
site and either serves it (preview mode, the default) or builds it statically
(`--build-only`, used by deploy).

To achieve maximum performance across all host operating systems (especially
macOS Colima/Lima mounts, and historically Windows WSL2), the pipeline uses a **dual-workspace
architecture**:

```
course_config.json ─┐
shared folders ─────┤                       ┌─▶ preview: quartz build --serve :8081-8084
section<N>/ ────────┼─▶ /tmp/quartz-builds/ ─┤            (fast ext4 AST/esbuild)
patched Quartz ─────┤    (internal ext4)     │                    │
support files ──────┘                        │                    ▼
                                             └─▶ rsync ──▶ .merged_output/section<N>/public/
                                                 (mirror)   (a link, OUTSIDE
                                                                  │  the working folder)
                                                                  └─▶ deploy: deploy.py / deploy.ps1
```

1. **Active build workspace (`/tmp/quartz-builds/<CODE>/section<N>/`)**: Sits
   on container-internal native Linux ext4 storage. The Quartz scaffold,
   pre-baked `node_modules` symlinks, TypeScript transpilation, esbuild bundling,
   and AST walks run here at native disk speeds without crossing virtual host mounts.
2. **Host-mirrored output (`courses/<CODE>/.merged_output/section<N>/public/`)**:
   Receives the final built static assets (`public/`) and `course_config.json` via
   differential `rsync -a --delete` (with `shutil.copytree` fallback). Host-side
   components (`BuildFreshness`, `SectionDetailView`, `ScheduledDeploy`, and `deploy.py`)
   read from this path directly on the host filesystem.

   **Beside `public/`, the build notes when it STARTED** (issue #265, fix
   round): `build_site.py` makes `section<N>/.build-started.pending` before it
   reads the settings or any page, and renames it to `.build-started` once the
   site has been copied out — so `.build-started` always describes the site
   that is there, and a build that fails, is stopped or is a preview leaves it
   alone. The file's modification time IS the start; nothing reads its
   contents. It exists because freshness used to be judged against
   `index.html`'s time, the END of the build, and a Save made while a publish
   was building is older than that page: the next Publish called the site up
   to date and sent the same old build. Measured: a file created from inside
   the Colima container on a bind mount is stamped by the host's clock, the
   same clock as the teacher's Save. Readers: `BuildFreshness.whyRebuild`
   and the scheduled publish's shell (both compare with the EARLIER of the two
   times); Windows' `BuildFreshness.WhyRebuild` makes the same choice since
   #272 (2026-09-30; its scheduled wrapper built unconditionally until #799,
   and since then asks the shared Python below). Since #768 the launchers read it too
   (`toolchain_paths.why_build_before_deploying`, deploy.sh's
   `pages_or_clock_ask_for_a_build`): see "A deploy asks for itself whether
   anything changed (#768)" below. The reasoning and what was
   rejected: [09 → "Two windows, one course"](09-mac-app.md#two-windows-one-course);
   the rule: `contracts/app-rules.json` → `buildFreshness.buildStartedMarker`.

   **Beside it, the build notes WHICH TOOLCHAIN built the site** (#746,
   v1.9.2): `section<N>/.built-with-toolchain`, one line. See "Which toolchain
   built a site (#746)" below; the rule is `contracts/app-rules.json` →
   `buildFreshness.builtWithToolchain`.

**One known extra rebuild, written down so it is not re-found.** Preflight rewrites `course_config.json` after the marker whenever it discovers a new item (a folder or file that arrived in Obsidian since the last build), so the config is then newer than the marker and the next Publish rebuilds once for nothing (measured 2026-09-24: `needsRebuild` true after a build that discovered `Extra Notes.md`). It errs toward rebuilding and settles after one build; not worth a special case.

   **That path is a link, and the built site is not inside the working
   folder.** Since 2026-09-05 `courses/<CODE>/.merged_output` is a symlink to
   `~/Library/Application Support/Plantoir/builds/<folder id>/<CODE>` on
   macOS, and Windows writes to `%LOCALAPPDATA%\Plantoir\builds\<folder id>`
   through `PLANTOIR_BUILD_ROOT` (no link and no `.merged_output` level —
   `toolchain_paths.merged_output_root()` is the one place that knows). The
   built site is derived and can always be made again, but a synced folder
   uploads every build of it, Time Machine backs it up, and a zip or a Finder
   copy of the course carries it. The link means every reader above keeps
   naming the path it already names; the launchers bind-mount the builds
   folder into the container at the SAME absolute path so it resolves
   identically on both sides. The rule, and what was rejected, is in
   [`contracts/shared-rules.json`](../contracts/shared-rules.json) →
   `buildOutputLocation`.

   **"Every reader keeps naming the path it already names" is true on the MAC
   only, and assuming otherwise cost a real bug.** The link is what makes it
   true there. Windows has no link, so a reader that names
   `courses/<CODE>/.merged_output` on that platform is naming a place nothing
   writes to any more — and `BuildFreshness`, the one thing that decides
   whether a publish rebuilds first, was exactly such a reader until
   2026-09-06. It answered from a location Windows had abandoned while the
   publish came from the real one: always "rebuild" on a course made since the
   move, and — on a course still carrying a leftover `.merged_output` — "no
   rebuild needed" about a file that was not what would be published. On
   Windows the build path is now named once in C# by
   `Plantoir.Core/Models/BuildOutputLocation.cs`, which takes the folder id
   from `FolderContainers.FolderIdentifier` rather than deriving it a second
   time. **Anything on that platform that needs to find a built site should
   ask that type, and nothing should spell `.merged_output` by hand.**

## Stage 1: Validation and preflight discovery

After checking that the course, section folder, and `course_config.json`
exist, and that the requested section is one of the course's
`section_numbers`, the script performs **preflight discovery**:

<a name="preflight-discovery"></a>

It scans the course root and section folder for top-level folders/files that
are *not yet listed* in `course_config.json` and appends them. A newly
discovered folder is also added to `expandable`, so it appears with a chevron like any other. The updated config is written atomically
with a `course_config.backup.json` safety copy.

**Preflight never changes `hidden`** (issue #265, 2026-09-24). It used to take
a newly discovered folder OUT of `hidden` and write the list back ("Un-hid newly
discovered folder"). Measured with the real preflight on five folder shapes — a
hidden per-section folder moved to the course root, the same name made at both
levels, a name listed in one scope and made in the other, and a folder ticked
hidden before it was listed, shared or per-section — every one looped: the build
un-hid it and erased the tick from the file, the app went on showing the tick,
the next Save put it back, and the next build took it out again. `hidden` is now
written by the setup wizard and the apps only; a "new" folder already named in it
stays hidden, which errs the safe way (hiding from the sidebar never unpublishes
a page). Nothing depended on the rewrite: the build copies the FILE into the
output, and adds `Media` and the coverage page to the sidebar's list in memory
(`names_the_sidebar_hides`) without writing them back. Rejected: limiting the
un-hide to names the teacher "could not have ticked" — Course Settings offers
only listed names, so every entry was ticked by somebody or is a legacy entry
nobody should lose silently. Cases: `contracts/file-formats.json` →
`sidebarHiding.buildKeepsHidden`, run by `scripts/test_sidebar_hiding.py`.

**The app does not save over what preflight added, either.** Course Settings
used to write its whole in-memory copy, so a Save from a window that had read the
file before a build dropped the folders that build had appended (the next build
rediscovered them). Since #265 a Save writes only the settings that window
changed — see [09 → "Two windows, one course"](09-mac-app.md#two-windows-one-course).

**The one thing discovery does not do is re-add what the teacher took away.**
Names the teacher removed in Course Settings are recorded in `excluded_items`
(keyed `shared` / `per_section`), and preflight skips them: not discovered, not
not expanded, and — since 2026-08-24 — actively **dropped** from
`shared_folders`, `shared_files`, `per_section_folders` and `per_section_files`
if it finds one back in a copy list, with the config written back. So the four
copy lists are *not* add-only: `excluded_items` is authoritative. The exclusion
is by NAME — matched exactly, case included — and does not expire, because
discovery cannot tell "the folder I excluded" from "the new folder I just
made", which is the rule teachers are told about in
`contracts/shared-rules.json` → `specialNames.contentStructureTip`. An excluded
folder that already has an `index.md` gets a sentinel-delimited note explaining
why, removed again on re-inclusion. See
[`08-course-config-reference.md`](08-course-config-reference.md) for the key.

**Rationale:** teachers create folders in Obsidian mid-course. Without
discovery, every new folder would require re-running the setup wizard;
with it, the folder just shows up on the next preview. Reserved names
(`Media`, `.obsidian`, `.merged_output`, `node_modules`, `course_config.json`,
OS junk files) are excluded from discovery.

### A folder that cannot be opened stops the build (#870)

Every build, for a deploy or a preview, looks into every folder its website is
made from, right after it reads the settings and before preflight changes
anything (`folder_that_cannot_be_opened`). At the first one it cannot open it says which,
what to do, prints `PLANTOIR_FOLDER_NOT_OPENED:` for the apps and exits 1. Until
this the shared folders were copied by an `os.walk` with no `onerror`: a folder
without permission (one copied from another computer, say) was passed over
without a word, the next deploy took its pages off the website, and a preview
opened without them.

- **The parent's list decides, not the error.** Measured 2026-12-24 in the
  website builder on Colima, with folders closed on the Mac: a closed folder
  answered "Permission denied" when asked for by name and "No such file or
  directory" when met in a walk. So a folder whose parent still lists it cannot
  be opened, whatever the error; one its parent no longer lists has gone.
- **The course folder is walked, not the settings' lists.** A folder just copied
  in is in no list, and preflight cannot discover one it may not look at.
- **A section's own folder is asked for after this**, because a closed one can
  answer as "not found", which ended the build with exit 0.
- **A serving run says a preview's words, every `--build-only` run a deploy's**,
  not only `--for-deploy`: the scheduled deploy's build, `deploy.sh`'s rebuild
  and `deploy.py`'s carry no mark. An assistant's rebuild of a preview is a
  `--build-only` run too, so the app that started it says the preview's words.
- **A deploy set for later names the folder** in the notification and in the
  section's window: the run reads the marker in its own log and keeps the
  folder as a third line of its record (`folderNotOpened.scheduled`). On
  Windows the wrapper copies the marker's own line into the record as its fifth
  (docs 12, "A course folder that cannot be opened").
- **A site built earlier is not a way round it**: a folder that cannot be listed
  counts as changed (`buildFreshness.reuseTheLastBuild`), so the deploy builds,
  and stops here.

Contract: `shared-rules.json` → `folderNotOpened`. Tests:
`scripts/test_folder_not_opened.py`, and `CourseFolderNotOpenedTests` on each platform.

<a name="how-i-teach"></a>

### A page or a folder kept by Undo never reaches a site (#1068, rulings 211.11 and 218.1)

When another program holds a page's place, Undo keeps the other version beside
it as `index (kept by Undo).md`, then `(kept by Undo) 2` and on. No build puts
such a file on a site (`shared-rules.json` → `keptByUndoOffTheWebsite`), and it
stays in the teacher's folder untouched. Preview, deploy, a deploy set for later
and an assistant's rebuild all run `build_section_site`, so the rule is there
once: `how_i_teach.is_a_copy_kept_by_undo` is asked by discovery, by the
settings' lists (a listed one is dropped and written back), by the walk that
copies the shared folders and by `copy_the_per_section_folders`, at any depth.
It is asked **before** the copy rather than swept afterwards, because `Media`
in the merged content is a link to the teacher's own folder and a recursive
sweep could follow it on Windows; and so no list, link, coverage map or date
pass ever sees the file. Any extension counts: a kept `course_config.json`
would otherwise ship as a file of the course. The build says one sentence, with
no page named, and `PLANTOIR_KEPT_BY_UNDO: {course, section, count}`, which both
apps write on the trail (`pages kept by Undo left off the website`).

A FOLDER kept so, `Unit 1 (kept by Undo)`, stays off with everything in it,
whatever the names inside (ruling 218.1). `how_i_teach.is_a_folder_kept_by_undo`
is asked at the same places: discovery; the settings' lists (`shared_folders`,
`per_section_folders` and `expandable`; never `hidden`, which is the teacher's);
the shared folders' walk, which does not go into it; and the section's copy. It
counts as one. The build also leaves its excluded-folder note alone in there, so
the kept folder stays as it was kept. The merged content is made afresh by every
build, so a kept folder an earlier build copied goes at the next one. What a restore keeps ("ICS3U
before a restore") lies in `courses/_backups/`, outside every course, and is
never read by a build. Gates: `scripts/test_how_i_teach.py` (the real build as
far as the end of its copying) and `verify.sh`'s 6h.

Since a kept page never reaches a site, neither app lists one where a teacher or
an assistant chooses pages, and none counts as a class (ruling 218.3;
`keptByUndoOffTheWebsite.notListedAsAPage`): `ClassPages.isKeptByUndo` on the
mac, `PagePaths.IsKeptByUndo` on Windows, asked at each listing. Asked for by
name or by place it gets the ordinary "no page is called" answer, never the
ordinary page of the same name. The walk that puts links right still reads kept
pages. Tests: `KeptPagesNotListedTests` on each platform.

### The teacher's How I Teach page never reaches a site (#209)

`How I Teach.md` at the top of a course folder is the teacher's own account of
how the course is taught, read by the outside doors
([10 → "Telling an outside assistant how the course is taught"](10-local-ai-assistant.md#telling-an-outside-assistant-how-the-course-is-taught-209)).
Before #209, discovery listed it like any top-level file and the site
published it — measured on a scratch course, at the course's top level and at
`section1/`'s, both. `publish: false` cannot be the guarantee (a later
`publishForSection<N>: true` beats it, and a page typed in Obsidian has no
flag at all), so the build keeps it off by LOCATION, asking
`scripts/how_i_teach.py` at four points, all in the ALWAYS section so no
course needs `--full-rebuild`:

1. **Discovery** — `discover_shared_items` / `discover_section_items` never
   list it.
2. **Preflight** — a name ALREADY listed in `shared_files` /
   `per_section_files` (a course whose page predates the rule) is dropped and
   the configuration written back, the way an excluded name is; the in-memory
   config a build is handed without a write (`_dropping_excluded_items`) drops
   it too.
3. **The copy lists** are filtered where they are READ, not in each loop, so a
   copy loop added later inherits the rule.
4. **A final sweep** (`remove_from_content_root`) deletes any match from the
   top of the merged `content/` before the health checks and Quartz — the
   backstop that makes the guarantee a property of the output. Top level only:
   inside a folder the name is an ordinary page, and the sweep only ever
   touches the build's own copy, never the teacher's folder.

The name is matched whole, after NFC, with only A–Z folded; at the top of a
section folder too, because a section's top-level files land in the same place.
The console says `howITeachPage.keptOffTheWebsiteLine` when a page is found,
and names a LOOK-ALIKE ("How I Teach 1") that WILL be published
(`lookAlikeLine`) — that silent publication is the failure the exact name risks.
When a page the settings had listed is dropped, the build prints
`PLANTOIR_KEPT_OFF: {json}`, which the app writes on the trail
(`How I Teach page kept off the website`) — once, at the transition, not on every
build. A line the build had to shorten (below, "How long a machine line may be")
can carry an EMPTY `pages` list with a `count`: that is a report of `count` pages
kept off, none of them named, and both apps write it ("3 not named"); only an
empty list with no count reports nothing. Gates: `scripts/test_how_i_teach.py` (Windows runs it too), and
`verify.sh`'s real build, which plants pages with sentinel phrases and greps the
whole of `public/` (pages, `contentIndex.json`, sitemap, RSS) — the reserved
two absent, the look-alike present so the check cannot pass by building nothing.

**One residual, needing no code** (plan review): a site built for PUBLISHING
before the update, while such a page existed, and not rebuilt since, still holds
the page, and a publish that uploads that existing build sends it. A new image
tag does not by itself rebuild a site. It applies only to a teacher whose page
was already public before the update; the first build after the update removes
it (`public/` is cleaned and mirrored with `rsync --delete`), and every preview
build is rebuilt before it is published.

## Stage 2: Scaffold management

The container build workspace `/tmp/quartz-builds/<CODE>/section<N>/` is
created on first build (or wiped and recreated with `--full-rebuild`) by staging
from `/opt/quartz` — the pinned v4.5.0 checkout carrying the
[image-level patches](06-quartz-customizations.md#a-components-replaced-at-image-build-time)
and [setup-time patches](06-quartz-customizations.md#b-patches-applied-at-setup-time-to-the-scaffold).

Because staging happens on native ext4 storage within the container, copying the
scaffold takes **< 0.1 seconds**, and `/opt/quartz/node_modules` is symlinked
directly into the build folder. The host output folder
`courses/<CODE>/.merged_output/section<N>/` is created to receive the mirrored
`public/` build outputs — inside the builds folder the link points at, not
inside the working folder.

On a fresh scaffold, the script immediately applies the **first-build
patches** (Graph removal, locales, date-handling config, folder-page
behaviour, date format, styles, transclusion support, fonts — all enumerated
in [customizations §C1](06-quartz-customizations.md#c1-applied-on-first-build--full-rebuild)).
On subsequent builds the scaffold (including its `node_modules` symlink) is reused
for speed, and only the **every-build patches**
([§C2](06-quartz-customizations.md#c2-applied-on-every-build)) run — these
are the ones driven by settings a teacher might change between builds
(colour scheme, footer, title, locale, reading time, Explorer behaviour,
hidden list).

All patches are **idempotent**: each one detects "already applied" and does
nothing, so running the build repeatedly is safe.

> **Why `tee`?** Many patch functions write files via
> `subprocess.run(["tee", path], input=…)` rather than Python file writes.
> This is a defensive choice from debugging bind-mount write issues —
> `tee` reports failures loudly and behaves consistently on the mounted
> filesystem.

## Stage 3: Content assembly

The `content/` folder inside the output is **deleted and rebuilt from
scratch on every build** — content is cheap to copy, and this guarantees
deletions and renames in the vault propagate.

<a name="media-handling"></a>

1. **Media symlink.** `content/Media` is created as a *relative symlink* to
   the course-level `Media/` folder rather than a copy. Media is the largest
   folder in a course (images, video); with, say, three sections, copying
   would quadruple disk usage and slow every build. A symlink means zero
   copies and instant availability. (`Media` is also forced into the hidden
   list so it never appears in the sidebar.)
2. **Section home page.** `section<N>/index.md` is copied to
   `content/index.md` — the site's front page.
3. **Shared folders and files** are copied in, preserving structure.
4. **Per-section folders and files** are copied from `section<N>/`.

During copying, every Markdown file passes through two transformations:

<a name="frontmatter-processing"></a>

### Frontmatter processing (the multi-section trick)

For the section being built (say section 3), each file's frontmatter is
rewritten:

- `publishForSection3` → `publish` (and `createdSection3` → `created`)
- Failing that, the legacy `draftSection3` (or a plain `draft`) is read and
  **inverted** into `publish`, so a course written before the change builds
  exactly as it always did.
- *All* per-section keys — both spellings — are then deleted.

**The rewrite is not a rewrite of those keys alone — it is a full YAML round
trip, and that is the root of an entire class of bug.** `process_frontmatter`
uses `frontmatter.load` / `frontmatter.dumps` (python-frontmatter → PyYAML,
**YAML 1.1**), so what Quartz eventually parses has already been NORMALISED:
`no`/`off` have become `false` and `yes`/`on` have become `true`, `FALSE` has
become lowercase `false`, an inline `# comment` is gone, and anything PyYAML
could not resolve has become a quoted string. A tool that reads the teacher's
raw line and a tool that reads the built site are therefore answering two
different questions, and until 2026-09-18 both apps answered the wrong one —
`publish: true # why` made Plantoir list a live page as held back. The measured
table, and the rule both apps now implement, is
[08 → Whether students see a page](08-course-config-reference.md#whether-students-see-a-page);
`scripts/check_visibility_against_the_site.py` re-measures it on every
`verify.sh` run.

Two consequences worth knowing here. Frontmatter the round trip cannot parse —
tab indentation, an unclosed quote, `yes:` used as a key — is HIDDEN, in the
build's copy only, and named (#246, below); until 2026-09-25 the function
warned and left the copy exactly as it found it, and Quartz then either
stopped the whole build or published the page. And the `pip install` in the Dockerfile pins
python-frontmatter and PyYAML deliberately, because the visibility table rests
on YAML 1.1 and a PyYAML that moved to YAML 1.2 would republish pages teachers
had hidden with nothing failing anywhere.

So a shared file marked `publishForSection1: true, publishForSection3: false`
is published on Section 1's site but excluded from Section 3's — one file,
independent publication state per section. This mechanism is why the workshop
"quest" about a missing *Thread 2, Day 11* page has the answer it does: the
page was not published for that section.

Quartz decides visibility with `PublishFlag` (`patches/publish.ts`), which
drops a page only when it says `publish: false`. That matters more than the
renaming: Quartz's stock `ExplicitPublish` filter would have required
`publish: true` on every page and silently removed every page that forgot it —
including all of the curriculum pages. A missing flag should never make work
vanish, so the patched filter keeps the forgiving default and only the word
changes.

### A page whose settings cannot be read is hidden (#246)

**The rule.** When `frontmatter.load` raises on a page, `process_frontmatter`
rewrites the BUILD'S copy to `---\npublish: false\n---` followed by the
page's own body, byte for byte (split off by python-frontmatter's own
`YAMLHandler().split`, which does no YAML), records the page, and prints one
line: `🙈 Hidden from students until its settings can be read: <page> (near
line N)`. `publish: false` is the one key every section reads as hidden, so
the page is hidden in every section whatever it said. The hiding never
touches the teacher's own file — it runs on the copy in `content/`, which is
deleted and re-copied on every build, so the rule is ALWAYS-section by
construction and existing course folders pick it up without `--full-rebuild`;
and `_write_date_into_the_teachers_page` already refuses a source it cannot
parse. **One shape never reaches it (#584):** a section front page whose title
Plantoir wrote with an unquoted `: ` before 1.8.1 is quoted first, by
`copy_the_section_front_page`, in the copy always and in the teacher's page
when it may be changed — `contracts/shared-rules.json` → `buildRepairs`, and
[04 → "A course made before 1.8.1 is put right by its next
build"](04-course-setup.md) for the rule, what was measured and what was
rejected.

Then, once per section build, ONE `pageSettingsUnreadable` site-health finding
names every such page (at most ten, then "and N more"), each with the line the
reader stopped near where it can tell. Its words are
`contracts/shared-rules.json` → `siteHealth.checks[pageSettingsUnreadable]`,
with a sentence and a detail of their own when the only page is the section's
front page (`…ForTheFrontPage`, ruling 274.5): "the front page" where it says
what is wrong, "section1/index" where it sends the teacher to Obsidian;
the cases are `unreadablePageSettings.cases`, run by
`scripts/test_unreadable_page_settings.py` through the real
`process_frontmatter`, and by `check_visibility_against_the_site.py` on down
through Quartz's own reader to the site. It is never offered a repair
(`siteHealth.repair.neverOffered`): rewriting a teacher's settings means
guessing what they meant. The front-page title above is the one exception,
because Plantoir wrote it and there is nothing to guess — and it is the BUILD
that puts it right, unasked, not a button. It reaches the trail through the
existing `folder problem found` line, which carries the check's NAME and never
a page's.

**Why: Russell, 2026-09-21, option B.** "A page that wrongly DISAPPEARS is
noticed and harmless; one that wrongly APPEARS cannot be undone." A page
whose settings the build cannot read might be one the teacher meant to keep
from students, so it is hidden rather than risked. The finding is what makes
"noticed" true.

**What happened before, measured** (python-frontmatter 1.3.0 / PyYAML 6.0.3 /
gray-matter with js-yaml `JSON_SCHEMA`, the image's own, 2026-09-25). When
PyYAML raised, the function printed `⚠️ Could not read frontmatter from <path>:
<PyYAML's message>` and returned, leaving the copy untouched, so Quartz parsed
the ORIGINAL block itself. Of the shapes in
`copyingAPageBetweenCourses.builderAgreement`, **18** raise when the page is
opened as a file, as the build opens it:

| What Quartz then did | How many | Which |
|---|---|---|
| could not read it either, so `process.exit(1)`: **the whole build stopped** with a developer's error | 14 | a list whose indentation decreases, a combining mark after a colon, a vertical tab, `"a"b"`, `,comma`, a column-0 list item, an indented continuation holding a colon, `key:value`, `a: b: c`, an unclosed quote, `-- -`, `%YAML`, an undefined alias, a tab indent |
| read it, and **published the page** unless it also carried a plain `publish: false` | 4 | a date that cannot be (`2025-09-93`), the 29th of February with a colon in its offset, `yes:` as a key, U+2028 |

The headline is the second row: a page hidden only by `publishForSection1:
false` — which is what the app writes for a course-level page — carrying
`yes: value` was PUBLISHED (measured by `check_visibility_against_the_site.py`
against the old `build_site.py`: "the contract says hidden and the site says
visible").

**The plan's count and the review's count were both off, and a third number
is the true one.** The plan said 18 raising / 13 stopping / 5 read; its review
said 19 / 15 / 4, counting "a LONE carriage return". The lone carriage return
raises only when the block is handed to python-frontmatter as TEXT
(`frontmatter.loads`), which is how `builderAgreement` measured it; the build
calls `frontmatter.load` on the FILE, which opens it with universal newlines,
so the carriage returns become line ends, the block ends at the first `---`,
and it is READ. It is in `unreadablePageSettings.cases` as a readable case for
that reason. Measured in the image, and `builderAgreement`'s own `why` for it
already says the build uses universal newlines.

**Incidence.** 0 of 14,699 real and shipped pages raise today (the planner's
walk: 12,490 under `support/`, 1,620 in a real 2026-27 working folder, 589 in
the 2023-24 iCloud courses), so no existing site changes on the first build
after the update. 25 real pages open with an EMPTY block (`---` then `---`):
PyYAML reads that as no keys and the page is shown, and it stays shown — it is
a case.

**"Near line N", and how it is counted.** The line is counted from the
character INDEX PyYAML reports (`problem_mark.index`, or a `ReaderError`'s
`position`) into the text python-frontmatter handed it, which begins with the
newline that ends the opening fence — so newlines before the index, plus one,
is the file's line with the opening `---` as line 1. **Not** from
`problem_mark.line`: PyYAML counts U+2028, U+2029, U+0085 and a lone `\r` as
line breaks, which an editor does not show, so U+2028 on line 3 reports 5 by
its own count and 4 by the index. Of the 18 shapes, 15 carry a position: 10
point AT the wrong line and 5 one or two past it (a key with no space after
its colon, `-- -`, `%YAML` and U+2028 one past; an unclosed quote two past, at
the closing fence). A date that cannot be, a key that is a number, date or
yes/no, and the offset February 29th give none, and the words then name the
page alone. Hence "near".

**What the console no longer says.** The old line printed PyYAML's message,
which QUOTES the page's own text (`title: A page: with a colon`) into a
console that goes into problem reports, and said "frontmatter". The new line
carries the page's place in the course folder (`section1/index`,
`Concepts/Arrays`) — the name a teacher finds it by in Obsidian — and nothing
of the reader's.

**When hiding itself fails.** A copy that cannot be rewritten is REMOVED
(named just the same); a copy that can be neither rewritten nor removed stops
the build with a plain two-line refusal, in the manner of the hide-filter
hardening: a build that cannot promise the page is hidden must not produce a
site. Both are tested by making the write and the removal refuse rather than
by file modes, because the image runs as root (which writes through any mode)
and NTFS ignores a folder's mode — a mode-based test would have run nowhere.

**An unreadable FRONT PAGE** is hidden like any other page, so Quartz emits no
root `index.html` and there is no website. What that costs is not what any
other hidden page costs, so it gets its own words throughout:

* its own console line (`🙈 The settings at the top of the front page of … could
  not be read, near line N, so the website has no front page until they are
  fixed, and it cannot be published.`) and the finding's `frontPage` sentence
  added to the detail;
* a teacher whose site is already live keeps the OLD published site: the
  refusal comes in the build, before the deploy, so nothing is uploaded and
  what students see does not change until the front page is fixed;
* the last built site is CLEARED, exactly as for a missing front page
  (`_clear_a_site_this_build_cannot_replace` → `_clear_stale_host_site`,
  whose 🗑️ line says the front page is hidden rather than missing), so a
  publish cannot send out last week's pages;
* `section_index_exists` stays TRUE — the page is there, even in the one case
  where its copy had to be removed to hide it — so `sectionIndexMissing` does
  not fire and its repair (which would find the page and say "already put
  right") is not offered;
* a publish build prints its OWN refusal (`_nothing_to_publish`), never the
  missing front page's "no front page, so no website was produced … Put the
  front page back", and the apps turn it into their own card:
  `contracts/app-rules.json` → `failureExplanations`, the three cases whose
  output says the front page's settings could not be read (with a line,
  without, and followed by the deploy's "Built site not found", which must not
  win). `test_unreadable_page_settings.py` checks each of those outputs
  against what `_nothing_to_publish` prints, so the app cannot be matching a
  line nobody prints;
* the "📆 The front page now carries the date …" line is not said of it: only
  the hidden copy was dated.

Measured end to end on 2026-09-25 by building a copy of `courses/EXC2O` in the
image with the new scripts: `Learning Goals` given `publishForSection1: false`
and `yes: value` built with the page absent from `public/` and one finding;
then `section1/index.md` given `title: "Section "1"` built with no root
`index.html`, the previous `public/` removed, the refusal naming line 2, exit
1, and the teacher's file unchanged but for the edit.

**Rejected, so nobody proposes them again:**

* **Deleting the page from the build instead of hiding it.** A missing page is
  a different state: an unreadable `index.md` would fire `sectionIndexMissing`,
  whose repair finds the page and says it was already put right.
* **A rule in Quartz's publish filter (`patches/publish.ts`).** Quartz cannot
  read 14 of the 18 shapes at all, so the hide has to happen before Quartz sees
  the original block.
* **Stopping the build**, which is what used to happen for most shapes. One
  typo withheld every other update, including a scheduled publish the teacher
  was counting on (`siteHealth.scheduledDeployPublishesAnyway`).
* **One finding per page.** Both apps key a finding on name, course and
  section (the mac's `SiteHealthFinding.id`, Windows'
  `SiteHealthFinding.Identity`), so per-page findings would collide in
  SwiftUI's `ForEach` and in Windows' de-duplication.
* **A once-only "newly hidden since the update" list.** It needs state
  carried across builds, and the finding already repeats on every build while
  the page is broken.
* **Also hiding a block whose END cannot be found** (an indented closing
  fence, a block never closed). It cannot be told from a page that begins
  with a horizontal rule, which is a case here. Where such a block ends was
  [#188](https://github.com/russellgordon/plantoir/issues/188)'s question, and
  its answer left the build alone: the apps now agree with python-frontmatter
  that an indented `---` closes nothing, so the page has no block and is
  published, as before.
* **Making the apps' readers call such a page hidden.** They would need a twin
  of PyYAML in Swift and C#, and #207's certifier is deliberately stricter, so
  it would flag readable pages. The dangerous disagreement (the app says
  hidden, the site shows it) is now impossible; the one left (the app says
  shown, the site hides it) is the mild direction, and the finding announces
  it.
* **Printing PyYAML's message**, for the reason above.
* **Filling the finding's words one placeholder after another.** Since #246 a
  value can be a page name a teacher typed, and a page called `{pages}` or
  `{line}` would be expanded by a later replacement. `site_health.filled` does
  one pass, and `test_site_health.py` proves the difference by swapping the
  sequential version back in (1 test goes red).

**Consequences for the copy guard.** `CopiedPageText`'s check that the builder
reads a copy the same way (#207, `copyingAPageBetweenCourses.builderAgreement`)
still refuses these shapes: a copy that arrives hidden by accident, and is
named as a problem on every build, is not a clean copy. Whether it can now be
relaxed is a follow-up and was not done here.

### Wikilink rewriting

In Obsidian, a link into section content looks like
`[[section2/All Classes/Thread 2, Day 8|Thread 2, Day 8]]`. In the built
site there is no `section2/` prefix — the section's content *is* the site
root. The build rewrites any aliased wikilink whose target contains a
`section<digits>/` path down to its alias: `[[Thread 2, Day 8]]`. Quartz
then resolves it by file name, which works because that file was copied into
the content tree. (The same is done for transclusions, `![[…]]`.)

**Where this applies.** `rewrite_section_wikilinks` runs on the section's
`index.md`, on every markdown file inside a per-section folder, and on
per-section loose files — that is, on content that came from
`section<N>/`. Shared content is copied with frontmatter processing only, so
a section-path wikilink written in a SHARED page is not rewritten, and
would reach the site as a broken link. Nothing in the example course or the
payloads writes one — a shared page is read by every section, so it has no
one section to link into — but Obsidian produces that form whenever a
teacher links across folders, so a shared page pointing at a class page
needs the plain `[[Thread 2, Day 8]]` form.

<a name="dates-drive-everything"></a>

### Dates: which page carries which, and who writes them

Pages listing folder contents in Quartz sort by date, and this toolchain
[configures dates to mean *created*](06-quartz-customizations.md#c1-applied-on-first-build--full-rebuild)
(from frontmatter, never from git). Four passes run on EVERY build, in the
ALWAYS part of `build_section_site`, after the content has been copied and read
for this section (`process_frontmatter` has already turned `createdSection<N>`
into `created` in the build's copy):

1. **Pages no class brings** — `_sync_non_class_pages_created`. Sidebar pages,
   Key Links, Curriculum pages and anything no class page links to, directly or
   through other pages, take the first class's date (`class-planning.json` → `datingNonClassPages`), in the
   build's COPY only.
2. **The front page and the pages a class links to directly** — `_date_pages_from_their_classes`
   (GitHub #275, #276, 2026-09-25). This one REWRITES THE TEACHER'S OWN FILES.

A page reached only THROUGH another shared page keeps its own date when it has
one: the first pass leaves it and the second does not date it (no class links it
directly). **One with no date of its own takes the first class's date**, as its
neighbours do (#1085 F2, Russell's Round 32, 2026-12-17). Before, it stayed
undated, and Quartz dated it by the birth of the build's copy, the time of the
build: every build changed it, and every publish sent it again with every list
and tag page that sorts by date (62 pages and the sitemap on EXC2O section 1).
This is not the rejected walk below: it gives the first day of class, never a
class's date found through a page in between.

3. **Curriculum pages no class dates** — `_date_curriculum_pages_no_class_brings`
   (ruling 190, #1118, 2026-12-23), right after the second pass. The exception
   to the paragraph above: a page in a curriculum folder (a folder the course
   declares, or one named for the curriculum) that no visible, dated class links
   to directly takes the first day of class even over a date of its own, however
   it is reached. A re-date and a Roll Over leave curriculum pages alone because
   the build dates them; before this, one reached only through another page went
   on showing last year's date. The build's COPY only
   (`datingNonClassPages.curriculumPages`).
4. **Any page still undated** — `_date_the_pages_still_undated`, last. A section
   with no dated class, or a class page with no date: the build's copy takes the
   day the teacher last changed the page. `process_frontmatter` notes the
   modified time of the teacher's own file (`_vault_sources`);
   the birth time cannot be set back, so the date is written as `created`. Only
   the build's copy is written, never the teacher's page. So no date on a
   teacher's page depends on when the website was built. (Pages the build makes
   itself, My Progress and the coverage maps, still do in a section with no
   dated class.)

**The order of the lists of pages** (#1086, Round 32: "Only Curriculum"). The list
on a curriculum folder's page, and on a folder's inside one, is in order of
name, numbers as numbers (A1, the strand's heading `A1. STEM ...`, A1.1, ...,
A1.9, A1.10, A2), whatever the dates; re-dating curriculum pages used to be how
the order was kept, and it no longer held. The folders are the course's
declared curriculum folders (#128) with the coverage map's fallback, written
on every build to the scaffold's `quartz/components/curriculumListFolders.ts`.
Every other list (other folders, tags) stays newest first, and two pages with
the same date now go by title, then address, where Quartz answered "equal" and
left them in the order they were read. `patch_page_list_order` (Quartz's
`PageList.tsx`) is the one place: every build over the section's copy, the
Dockerfile over `/opt/quartz` with a `verify.sh` check against the image, and
`fetch-runtime.ps1` over the Windows runtime.

#### The rules (`sectionIndexPointer.dateCases`, `datingPagesAClassBrings.atBuildTime`)

- **The front page** (`section<N>/index.md`) takes the date of the class page
  its embed names — the first `![[…]]` line naming one of this section's class
  pages, found exactly as the app's pointer finds it
  (`sectionIndexPointer.found`) — when that class is VISIBLE and dated. No class
  embed, or an embed naming a hidden or undated class: the page keeps its own
  date and is not written. The build never moves the embed; that is the
  pointer's job. **The embed is read OUTSIDE code and `%%` comments** (#397,
  2026-09-30): the front page's body is masked with
  `markdown_code.not_a_link_ranges`, and a line whose `![[` starts inside the
  mask is skipped — Quartz never draws a class line a teacher parked in a
  comment or a fence, so dating the page from it put a date above a class
  students could not see. A `.md` typed after the class's name is read too.
  Measured on a scratch copy: before the mask the two new `dateCases` (a
  comment, a fence) failed (`FAILED (failures=2)`), after it they pass; 0 of
  the 89 shipped front pages change. The app's pointer reads the line the same
  way, and Preview's question about today's class depends on it
  (`documentation/09-mac-app.md` → "Today's class on the front page (#397)").
- **A page a class links to DIRECTLY** takes the date of the EARLIEST visible,
  dated class of this section that links to it (ties by title), EVEN OVER A DATE
  OF ITS OWN — including one the teacher typed on the page. **A date typed on a
  page that a class links to no longer decides its date: its first class's
  date wins, on the site and in the file**, on every build; to date such a page
  by hand, link it from the class whose date it should carry. In the FILE that
  means: on a shared (course-level) page, a typed `createdSection<N>` is
  rewritten, and a typed plain `created:` STAYS, byte for byte — the build adds
  `createdSection<N>` above it, which the site reads in preference, so editing
  that `created:` later changes nothing; on a section's own page, `created`
  (or the `createdSection<N>` it already uses) is rewritten. (Nothing in the app says this
  to a teacher yet: a sentence for them is Russell's wording pass, not this
  piece's.) "Links to directly" means the wikilinks written on the class page
  itself, resolved by relative path and by file name (`_pages_a_page_links_to`,
  shared with the first pass's walk) — never onto another class page, a
  folder's index, Key Links or any curriculum coverage map (#128). A page two links away is
  not dated by the class at all.

  **Which shapes are links** (`_extract_wikilink_targets`, the one reader both
  passes share; contract `shared-rules.json` → `readingALink`, run by
  `scripts/test_dates_follow_the_class.py`): `[[Page]]`, `[[Page|words]]`,
  `[[Page#Heading]]`, and the escaped pipe Obsidian writes for an alias inside
  a table, `[[Page\|words]]` — whose backslash is never part of the name — and,
  **since [#294](https://github.com/russellgordon/plantoir/issues/294),
  `[[Page#Heading|words]]` and `[[Page#Heading\|words]]`**, the form
  Obsidian's own autocomplete writes for a heading link with an alias. Until
  then the pattern put its alias group BEFORE its heading group, so a heading
  followed by an alias was not a link to either pass. **After #294 ships, three
  groups of pages whose only link of that kind is this shape change on the next
  build, in every existing folder** (measured with the real functions against
  the old and new pattern):

  - **Linked directly from a visible, dated class** — the second pass now dates
    it. On the SITE it moves from the first class's date (the first pass's
    stamp) to its class's; in the TEACHER'S FILE it moves from whatever date
    the file held — its install-day stamp, or a date the teacher typed — to its
    class's, as for any page a class links to (the file rules above), and the
    page is named in the "Gave N of your page(s)…" line and on the trail
    (`pagesDatedByTheBuild`).
  - **Linked that way only from a HIDDEN or UNDATED class** — the first pass's
    walk starts from every class page, so the page is now reached and no longer
    reset: on the SITE it moves from the first class's date to its own date
    (for a page copied from a template, the install-day stamp). The file is not
    touched — the first pass writes the build's copy only.
  - **Reached only THROUGH such a link** (a hub page carrying `[[P#h|a]]`, and
    what it leads to) — likewise now reached, so it keeps its own date on the
    site instead of the first class's; the file is not touched. (Since #1118 a
    curriculum page in either of these two places takes the first class's date.)

  The last two are the rule stated above ("a page reached only THROUGH another
  shared page … keeps its own date") applying to links it used to miss. It is
  the right change, and not only because the link is a link: the mac app's
  re-date already read `[[P#h|a]]` as a link to P (its name stops at `#`), so
  until #294 the app and the build disagreed about those pages and the build
  won by overwriting on every build. Measured: 0 such links in `support/`
  (payloads, skeletons and the example course, code stripped — the old and new
  readers give identical targets on all 12,490 files), so no shipped page
  moves; teacher-written ones will. No log line's wording changes and none
  becomes untrue.

  **A stray `[[` followed by a heading cannot swallow the link after it** (since
  [#314](https://github.com/russellgordon/plantoir/issues/314)): the heading
  group stops at `[`, as Quartz's own `wikilinkRegex` does. This reader skips
  inline code (since #313, below), but a `[[` typed in a sentence, followed later by a `#` and a
  real `[[Page|words]]`, otherwise read as one link with a garbage name and
  the real one was lost. Only the heading group stops at `[`; the name still
  crosses it, so a stray `[[` with no `#` before the next link still swallows
  it — left as it is, since no shipped page has that shape and widening the
  name is a change to `readingALink.rule` itself. Measured: 0 change on all
  12,490 files in `support/`.

  **The other readers of the same shapes, since #314.** The installer's three
  (`setup_course.py`: `first_use_dates`, `WIKI_LINK_TARGET` for retargeting a
  template's expectation, `unlink_curriculum_references`) now stop the name
  before a backslash right in front of `]`, `|` or `#`, as `readingALink.rule`
  says — all three had read `[[P\|a]]` as a page called `P\`. The coverage
  map's two (`BLOCK_LINK`, behind "pages the course teaches", and
  `TRANSCLUSION`, what it counts as covered) already read `\|` but had the old
  alias-before-heading order, so `[[P#h|a]]` and `![[A1.1#h\|a]]` matched
  nothing. They were NOT given #294's plain reorder: those two stripped fenced
  code but not inline code (until #313, below), and on `Tutorials/Scavenger Hunt.md` (the example
  course and every skeleton family, 90 files) the reordered pattern ran from
  "type `` `[[` ``" through a `### Custom Display Words` heading and swallowed
  the real `[[Help Sessions|…]]` after it. With the heading stopping at `[`:
  0 differences over all 12,490 files, fences-only or inline-stripped. Every
  `readingALink` case runs through every one of these readers in
  `scripts/test_install_link_readers.py`, which `verify.sh` lists and Windows'
  `PythonToolchainTests` discovers. Rejected: one shared `wiki_links.py` for
  all six readers — each needs different groups, and a new sibling module is a
  Dockerfile change (`test_baked_modules.py` exists because one was once
  missed); and stripping inline code in `_pages_the_course_teaches`, which
  changes what counts as taught by a different rule (#313's question — since
  answered, below, WITH a shared module: the mask is one rule every reader
  needs identically, which the six patterns were not).

  **A link written inside code is not a link, for every one of these readers**
  (since [#313](https://github.com/russellgordon/plantoir/issues/313)). A
  `[[…]]` whose brackets start inside a fenced block or an inline code span is
  an example of the syntax, and Quartz draws none. `scripts/markdown_code.py`
  is the one Python definition of where code is — `readingALink.whatIsCode`,
  implemented identically by the mac's `MarkdownCode` (measured: the two agree
  offset for offset on all 12,490 files in `support/`) — and every reader here
  asks it: `_extract_wikilink_targets` (both date passes), `BLOCK_LINK` behind
  "pages the course teaches", `TRANSCLUSION` in the coverage count, and the
  installer's three. It is baked beside `class_pages.py` (a Dockerfile `COPY`,
  guarded by `test_baked_modules.py` and `verify.sh`'s baked-file check).
  What changed: the dating walk used to strip ```` ``` ```` fences and one-line
  spans with two regexes, so a `~~~` fence, a span across two lines of a
  paragraph, a ```` ``` ```` held inside ```` ```` ```` and an escaped backtick
  were all read wrongly; the coverage map's two readers stripped fences only;
  the installer's three stripped nothing. The coverage count now also reads a
  `%%curriculum-start%%` block only where its markers are OUTSIDE code
  (`_curriculum_blocks_outside_code`) — a fenced example of a curriculum block
  on a page that teaches how to write one used to count as coverage — and a
  marker shown inside a fence neither opens nor closes a block, so a fenced
  example cannot swallow the real block after it. A connection folded into a
  box (#1070, `curriculumRules.connectionForms`) needed no change to these
  readers: a `> ` before an embed is not code, and the markers stay outside the
  box; `scripts/test_folded_curriculum_connection.py` holds whole courses'
  maps to that. A match that starts in code
  is not simply dropped: the search starts again where that code ENDS, or an
  example `` `[[` `` would swallow the real link after it. Measured over
  `support/` with Quartz's own parser: 1,896 of 39,570 links sit in code, 0 in
  indented code (which the rule deliberately does not recognise); the build
  read 7 of them as links before, all on TEJ2O's "Control Something with
  Code", whose fence inside a list had fallen out to column 0 — fixed in the
  same piece, so its coverage is unchanged. `scripts/test_markdown_code.py`
  runs every case through the dating walk and a rename, and checks the
  coverage count; `verify.sh` lists it and Windows' `PythonToolchainTests`
  discovers it. The why, the table built in Quartz, and what was rejected are
  in [10 → Code is never a link](10-local-ai-assistant.md#code-is-never-a-link-313).

  **A `%%` comment is never a link either** (since
  [#331](https://github.com/russellgordon/plantoir/issues/331)). Quartz v4.5.0
  removes every `%%…%%` from the RAW page before it reads anything
  (`ofm.ts:130`, `:160–163`): lazily, left to right, across lines, whether or
  not a `%%` sits in code, and a `%%` with no partner is plain text. So
  `markdown_code.py` does the same, in the same order: `comment_ranges` finds
  the comments on the page as written, `code_ranges` finds code in the page
  WITH EVERY COMMENT REMOVED and maps the ranges back to the page's own
  offsets, and `not_a_link_ranges` is the two merged — the default mask of
  `matches_outside_code`, so every reader above, the installer's three and the
  linters mask comments without being told. **The trap this is built around:
  the curriculum markers `%%curriculum-start%%` and `%%curriculum-end%%` ARE
  comments** (Quartz pairs lazily, so each marker is a whole comment and the
  block between them is not). `_coverage_counts` therefore asks two different
  questions: whether a MARKER is in code (`code_ranges`, which still returns
  code only) and whether a LINK is a link (`not_a_link_ranges`). Folding the
  comments into `code_ranges` would skip every block and empty every coverage
  map while the build stayed green; `readingALink.cases` → "the curriculum
  markers are comments, and what sits between them is not" and
  `test_markdown_code.CommentTests.test_code_ranges_hold_code_only` guard it.
  Measured in Quartz's own order over all of `support/`: 344 of the 39,570
  matches sit inside a comment, all in skeletons (294 naming What This Site
  Can Do, 50 Help Sessions); 100 page-to-page edges existed only inside
  comments, none from a class page, and no class page of 3,944 reaches fewer
  pages; both targets keep plain links, so the site check gains no orphan; 0
  of the 344 sit inside a curriculum block. The rule agrees with Quartz on all
  39,570 and on the 12 new cases; finding code on the page as written (R1)
  also agrees on the corpus but gets two of the cases wrong. Found on the way
  and fixed: AVI1O's and TEJ4M's `Tasks/_DUPLICATE ME.md` wrote "%%" in the
  prose of their note, which closed the comment early and put the rest of the
  teacher's note on the site of every copy (new courses only); the payload
  linter now refuses a page with an odd number of `%%`.
- **A class dated with a plain YAML date** (`created: 2026-09-24`, unquoted —
  what Obsidian's Date property writes) counts, as midnight in Toronto. Until
  the fix round `_parse_created_value` read it as no date at all, so such a
  class dated nothing and a page it linked took a LATER class's date (measured:
  Day 2's 09-24 instead of Day 1's 09-10). That also widens the first pass and
  `_find_first_class_created`, which read dates through the same function.
- **Per section.** The build of section N reads section N's classes and writes
  section N's keys only: a course-level page gets `createdSection<N>` (never a
  plain `created:` shared by every section, and never another section's key); a
  page inside `section<N>/` gets `created`, unless it already uses
  `createdSection<N>`, which the build reads first. A plain `created:` already on
  a shared page is left alone — it still dates the sections with no key of their
  own.
- **The value is the class's own, copied**, not re-formatted: converting a
  timestamp to Toronto time can move its calendar day near midnight UTC, and the
  page must show the day its class shows. It is written plain where that reads
  back as the same value and double-quoted where it would not (a bare
  `2026-09-24` string would read back as a DATE, and be rewritten every build).

#### Measured: why nothing dated Russell's pages (2026-09-24, ICS4U section 1)

The front page said `created: 2026-09-08…` (the day the course was made) above
`![[Thread 1, Day 3]]`, dated 09-24. `Exercises/Using Aggregate Functions`
carried `createdSection1: 2026-09-08T07:00:00.000+0000` and
`publishForSection1: true` — install day, very likely inherited from the
`_DUPLICATE ME` template it was copied from, whose own text promises the dates
"will be set automatically". Three writers existed and none was on his path:

- the app's pointer (`SectionIndexPointer.repointIndex`) and the assistant's
  publish-time rule run only when the ASSISTANT publishes — Day 3 was published
  in Obsidian — and the publish-time rule moves only pages that are still
  HIDDEN, which this one was not;
- the installer's `first_use_dates` runs once, at pre-population;
- the build's first pass explicitly skipped both pages: `index.md` since
  `61ae2ab5` (2026-08-18, "so the landing page retains its newest published
  class's date" — preserving a date the mac pointer writes, not deciding that
  the build must not date it), and every page reachable from a class since
  `6ddc3fd0` (2026-08-17 — the pass set out to date only pages NO class brings,
  leaving linked pages to the installer and the assistant). **Neither skip is a
  decision to leave the page undated; both assumed another writer.** Do not
  "restore the design" by folding the new pass into the first one: they date
  different populations with different dates, and are kept as two named passes.

On `origin/dev` before the change, `scripts/test_dates_follow_the_class.py`
fails 16 cases and errors 9; the ICS4U front page and Using Aggregate Functions
both stay at `2026-09-08T07:00:00.000+0000`.

#### Why the teacher's files, and not only the site — and what was REJECTED

- **Build-output-only was REJECTED by Russell (2026-09-25 07:40)**, overriding
  the plan review's recommendation. The review's reasons were real: a write on
  every preview can meet a page open in Obsidian; a page changed after a build
  has started makes the app build once more (#265's `.build-started` marker —
  see "When the stamp is written" below); iCloud churn. Russell wants the files
  to carry the true dates, so that Obsidian, the app, the assistant and the site
  agree. What keeps the cost down is idempotence: a page is written ONLY when
  the date the build would read for this section differs, so after the first
  build of a course the pass writes nothing, and #265's extra build happens once
  rather than on every publish. The test builds every case twice and requires
  the second build to write no file.
- **(B) "never earlier than the class"** — keep a later date typed by hand — was
  the other option put to Russell on 2026-09-24; he chose (A), the class's date
  even over the page's own, because it has no judgement call inside it and a date
  on a site ordered by date is a statement about the course.
- **Filling only undated pages** (the first plan) — fixes nothing for Russell's
  page, which HAS a date; the review measured this on the real file shape.
- **Hidden classes dating pages** — a class students cannot see has not been
  taught; a page only a hidden class brings keeps its own date until the class
  is published.
- **One `created:` for a shared page** (Russell, 07:45) — the last section
  built would win for every section.
- **Following links THROUGH pages** — REJECTED on 2026-09-25, after it had been
  built that way, by the implementation review's measurement. Courses link hub
  pages from Day 1 ("How Marks Work", "Learning Goals") that link half the
  course, so the earliest class claimed nearly everything it could reach. On
  the EXC2O fixture the first build rewrote 105 pages and **98 of them were
  given Unit 1, Day 1's 2026-09-08** — `Concepts/Cellular Respiration`, which
  its October class links directly, among them, by the chain Day 1 → `Setup/How
  Marks Work` → `Tasks/Lab Reports` → `Investigations/Investigating
  Photosynthesis` → it. Across the 39 payloads (every class treated as visible)
  **2,150 of 5,177 reached pages took an EARLIER class than the first one
  linking them directly** — ICS4U 133 of 136 (59 through `Learning Goals`),
  SNC1W 107 of 150 (88 through `How Marks Work`), MHF4U 142 of 148. The walk had
  been harmless while the plan only FILLED missing dates; once choice (A) let it
  overwrite, it rewrote installer-dated, visible pages and reported success.
  Russell's words were "the first Unit x, Day y page that LINKED to them", and
  the installer (`first_use_dates`) already followed direct links only. The
  contract's hub case (How Marks Work → Lab Reports → Investigating
  Photosynthesis) pins it: the page in between keeps its own date, and the page
  a later class links directly takes THAT class's date. Also rejected: walking
  through pages for UNDATED pages only — it infers a date nobody set from a page
  in between, which the rule does not ask for.

#### How the write is made — a line splice, never a re-serialisation

`_setting_frontmatter_value` changes one key line and nothing else: the apps'
own fence rule (three or more dashes; blank lines before the opening fence
skipped — `PageVisibilityReader.fenceIndices`; since #188 the CLOSING fence must
start at column 0, as python-frontmatter's does, while the opening one may be
indented — so a line of indented dashes is part of the value above it and goes
with it, where it used to end the block early and make a write that read back
wrong and was dropped; `documentation/08-course-config-reference.md` has the
measurement); the LAST line naming the key,
because it is the one YAML keeps; the lines below it that belong to its value go
with it (`continuationLineIndices`' rule from #176, which #199 applies to the
apps' own date and title writers — ported to Python here because #199 had not
landed on `dev` when this was written; if the two ever disagree, the contract's
`writingCases` are the arbiter); a missing key goes at the top of the block,
and only into a block with a column-0 level for it — the apps' rule from #186,
`_place_for_a_new_top_level_key`, so a block whose first line is indented or
is not a key is refused rather than given a key that adopts that line; a
page with no frontmatter gets a block. Not touched at all: a block opened and
never closed (which since #188 includes one whose only closing-looking line is
INDENTED — the apps' visibility writer prepends a block on that shape instead,
and 08 says why the two differ), a tab-indented block.
A `# note` at the end of the key's line stays (a `#` inside quotes, or in the
middle of a word, is part of the value). Every write is read back the way the
build reads it before it is saved, and refused unless this section's date is now
the class's and every other key and the whole body are exactly as they were.

**The write is never made in place.** `_replace_the_page_safely` writes the new
text to a hidden file beside the page (`.<name>.….plantoir-dating`), flushes it
to disk, copies the page's permissions onto it, re-reads the page, and renames
the new file over it in one step ONLY if the page still holds exactly the text
the date was worked out from. A Stop part-way through leaves the old page or the
new one, never a truncated one; an Obsidian save that lands after the read is
kept, and the next build dates it. The cost, accepted: a renamed-in file is a
new file to the file system, so its creation time is the time of the write,
and it does not carry the page's extended attributes across — measured by the
fix-round review on macOS 26 through the container, a `user.` attribute was
lost 4 times of 4 and a Finder tag 1 time of 3 (it came back in the other two,
presumably restored by macOS — not something to rely on). Nothing in Plantoir
or the build reads either (only frontmatter dates count), but Obsidian's file
list sorted by "created time" will move a rewritten page, and a Finder tag on
one can go. Writing in place would keep both, and stays REJECTED: a Stop or an
editor save part-way through leaves a torn page, and a torn page is worse than
a lost tag. The
first version truncated and wrote in place with no re-check — a window of a few milliseconds per page, across the
~100 writes of a course's first build, on the teacher's own file.

**A symbolic link is written through; a hard link is not written.** A page
that is a symbolic link, or sits under a folder that is one (the build's copy
follows a shared folder that is itself a link), is written through the link:
the date goes into the file the link leads to, by the same safe write, and the
link stays a link (Russell's ruling of 2026-11-27, #1055: "Truly write
through"); a page shared that way by two courses is dated by each course's
build in turn. A page that is a second name for the same file (a hard link) is
never written, since the rename would part the two names: its site copy is
still dated; the console names it ("Left the date on N page(s) as it was,
because each one also lives somewhere else…"), and it is not on the trail,
because nothing was written.

**A read-only page is not written either**, and that IS checked before the
write, from the page's mode bits (no write bit for owner, group or anyone):
a rename would replace a file that an ordinary write refuses. It is read from
the mode bits and not from `os.access` because the build runs as ROOT in the
container, where `os.access` says yes to every file — the fix-round review
measured the first version rewriting a 0444 page there, mode kept.
`test_a_read_only_page_is_named_and_left_alone_even_for_root` makes
`os.access` answer as it does for root. Its site copy is still dated, and the
console names it ("Left the date on N page(s) as it was, because each one is
locked or set so it cannot be changed…"). **Finder's Locked flag (`uchg`) is
NOT checked before** — Linux cannot see it (no `st_flags`), so the check finds
nothing in the container. What was measured, as root in the image against a
`uchg` page under `$HOME`: the HOST refuses the rename, the page is unchanged,
and `_replace_the_page_safely` removes its hidden file, so none is left
behind. That page is skipped silently (not named), and the next build tries
again. Python run on the Mac itself (the tests) does see the flag and names
the page as it names a read-only one; Windows has no such flag, and its
read-only attribute shows up in the mode bits, so the native build there
refuses and names a read-only page.

**A course kept for reference is dated on its site only** — its files are
never rewritten (`write_back=False` when `reference_course.is_reference` or
`cannot_tell`). Last year's course is frozen on purpose, often with its files
locked, and a preview of it is a look rather than an edit. This was the
implementer's call, not Russell's ruling, and is flagged as such
(`atBuildTime.aCourseKeptForReference`).

**Where a page came from** is recorded as the build copies it
(`remember_vault_source`, beside each `shutil.copy2`): the section's
`index.md`, each shared folder and file (a course page), each per-section folder
and file (a section page). In a folder that is both shared and per-section, a
page is a section page only when the section's folder has that file; a shared
page copied there keeps its course credit (`copy_the_per_section_folders`,
#678 — until then such a page was credited to a section file that does not
exist, and its date was never written back: "Which file each page came from",
below). A page the build made itself has no source and is never written back.

#### The trail

When anything was rewritten, the build prints a plain sentence and one
`PLANTOIR_DATED: {"course", "section", "pages"}` line naming each page by its
place in the course folder (`shared-rules.json` → `pagesDatedByTheBuild`). The
number on the trail is the line's `count` when it carries one — a line the build
shortened to stay under 4,000 characters names only its first pages ("How long
a machine line may be (#666)", below). The mac records it as "pages dated by the build" (`PagesDatedByTheBuild`,
`ScriptRunner`), shows the teacher only the sentence, and prints nothing when
nothing changed. A SCHEDULED publish records the same line from its own log:
`ScheduledDeploy.recordFolderProblems` already reads that run's part of the log
(from `logSizeBeforeRunning`) for `PLANTOIR_HEALTH:` lines, and now hands it to
`notePagesDatedByTheBuild` too — and, since #153, to `noteFolderProblems`,
which leaves that run's `folder problem found` lines (Stage 3.5 → "The
overnight path's trail line"). The first version left it out, saying the app
was not reading that console — wrong, since the scheduled run IS Plantoir
(`--run-scheduled-deploy`) and reads its log in-process; and a scheduled publish
is often the first build after a class goes visible, so the likeliest to rewrite
files. The sentence the build prints is "Gave N of your page(s) the date of the
first class that links to them".

The front page's title repair (#584) reports the same way under its own
prefix: one `PLANTOIR_REPAIRED: {"course", "section", "repair", "page"}` line
per repair WRITTEN into a teacher's page (`shared-rules.json` →
`buildRepairs.marker`), which the mac records as `folder problem repaired`
(`BuildRepairReport`, read in `ScriptRunner` and in
`ScheduledDeploy.recordFolderProblems` beside `PLANTOIR_DATED:`); Windows
records it the same (`BuildRepairReport.cs`, read in `ScriptRunner`,
`ScheduledHealthFindings` and `plantoir-mcp`'s `LauncherRunner`, #645). A separate
prefix rather than a second use of `PLANTOIR_DATED:` so that a later repair
joins it under its own `repair` key; a reader that meets a key it does not
know records nothing. Nothing is printed when only the build's copy was
quoted.


**"Get Ready for the Start of the Year" (#96) deliberately does NOT read these
dates.** Its rule decides which pages go into draft from LINKS — which classes
link a page directly, by position — because straight after a rollover a page's
stored date comes from a transitive walk and says the first day about pages
first used in Unit 3 (measured: 53 SNC1W and 79 ICS3U concepts left published
by a date-based rule). So a change to how pages are dated here changes nothing
it hides; the only date it reads is a CLASS page's own, for the "already
taught" warning. `documentation/10-local-ai-assistant.md` → "Getting a section
ready for the start of the year".

### Which pages are class pages: the word AND the scheme (#267)

What the build counts as a class page — for the curriculum coverage map's
"pages the course teaches", and for the first-class date non-class pages
inherit — is `class_pages.class_page_pattern(word, scheme)`, set once per build
by `set_unit_word` and `set_class_page_scheme` from `course_config.json`.
`unit_day` (absent, empty or unknown) is `^<word>\s+(\d+),\s*Day\s+(\d+)$`;
`numbered` — a club — is `^<word>\s+(\d+)$`, and its first class is
`<word> 1` (leading zeros allowed). The same rule both apps read through
`class-planning.json` → `pageNaming`. The build prints which scheme it is using.

**No build patch, so no ALWAYS-section rule applies**: the pattern is read
fresh on every build, and nothing is written into a course. REJECTED: a
free-form pattern key (`"{word} {n}"`) — every planner would need a parser for
a regex a teacher wrote. A course whose pages are "Week N" but whose file names
no scheme (Russell's `CODING`) is read as `unit_day` and so finds no class
pages, exactly as before: nothing converts a course by building it.

## Stage 3.5: Checking the folders this course depends on

Once the shared and per-section folders have been merged into `content/`, and
before Quartz builds anything, `scripts/site_health.py` asks whether the
features that depend on particular folders can still work.

**It runs HERE for two reasons.** Every check is defined over the MERGED tree,
which does not exist until the copying above has finished — so there is nothing
for a check to look at earlier, and an app could only ask these questions by
reimplementing the merge in Swift and C#. And a check that guarded only the
GUI's button would be bypassed by the assistant, by `Plantoir --mcp-stdio`, by
the launchers, and by the scheduled deploy, which runs with the app closed.

It is NOT a complete guard on publishing, and it is worth being precise: a
deploy of a build made in an earlier session carries no health output of its
own, because `deploy.py` publishes an existing `public/` unless a live preview
is attached, and `deploy.sh --to-folder` never enters the Python at all. The
findings are recorded when the BUILD happens.

**Every check asks whether the FEATURE produced anything**, never whether a
folder exists. Recreating an empty `Ontario Curriculum` folder does not restore
a teacher's expectation pages — `_find_curriculum_folders` wants a page named for
an expectation code — so an existence check with a "fix it for me" button would
have silenced the warning and left the map missing.

Each finding is printed twice: once as a sentence a teacher reads, and once as
a `PLANTOIR_HEALTH: {json}` line that the apps parse out of the console
transcript they already read. The teacher-facing sentence travels INSIDE that
line rather than being written again in Swift and C#, which is what stops the
same problem being worded differently on the two platforms. The sentences
themselves live in `contracts/shared-rules.json` → `siteHealth.checks`.

**The marker line is hidden from every surface a teacher reads**, and printing
the sentence separately is what makes that free. A JSON payload is machinery
(`CLAUDE.md` rule 1), so each app drops the line on its way into the console —
and on Windows also on its way into the assistant's progress messages and the
tail it reports back, which is a second surface and was leaking until
2026-09-06. Anything that narrates raw launcher output is such a surface; the
question to ask of a new one is not whether it shows the transcript but whether
it shows a LINE.

**The mac's assistant surface was CHECKED on 2026-09-25 (#153), and narrates
no line.** The in-app assistant and `Plantoir --mcp-stdio` build their answers
from `AssistWording` plus `SiteHealthFinding.appending` — each finding's
sentence and detail, read from the runner's findings, never from its
transcript — and `AssistMCPServer` sends no progress notifications. Nothing in
`Models/Assist/` or `Views/Assist/` reads `displayText` or `recentText`.
`SiteHealthFindingTests.testTheAssistantsAnswerCarriesAGluedFindingAndNoMachinery`
pins it. The `--mcp-stdio` process also WRITES the trail line: it runs a real
`ScriptRunner`, and its trail store is the ordinary one. The one hole on this
surface was the glued marker below, which was missing from the answer because
it was never read at all.

One check is about a PAGE rather than a folder: `pageSettingsUnreadable`
names the pages the build hid because it could not read their settings (#246,
"A page whose settings cannot be read is hidden" above). It is the LAST
finding a build emits, so the others keep their places — the marker examples
and #153's console cases are captured in that order.

Two of the checks stay quiet unless the other half of the map exists: a
brand-new course has an empty curriculum folder and an empty class folder on
day one, and warning about both would nag every build of a course nobody has
broken.

**A skeleton course can now have expectations to map, and its map is all
red.** Until
[#251](https://github.com/russellgordon/plantoir/issues/251) (2026-09-22) a
course made from a subject's skeleton had two pages in its Curriculum
folder — a generic index and a placeholder called `A1.1` — so
`_find_curriculum_folders` found a folder and `_collect_expectations`
returned exactly one specific expectation. Switching the map on there would
have drawn a single cell for an expectation that does not exist. A teacher
who declines the ready-made pages for one of the 39 codes that have them
now gets that code's real expectations installed into the skeleton, so the
map is built from the same 47-and-12 (ICS4U) the payload course draws.

**Day one it is entirely red, by design.** Coverage counts the site's own
links from lessons to expectations and a skeleton course has none yet, so
`_coverage_counts` returns `covered: 0, assessed: 0` for every cell. That
is the intended reading rather than a defect to special-case — the page's
caption already says "red in September, greener as the year goes on" — and
`site_health` is quiet about it for the same reason the paragraph above
gives.

### Links into hidden pages (#333)

`linksIntoHiddenPages` is the second check about PAGES rather than folders,
and the last finding a build emits (after `pageSettingsUnreadable`, so the
existing examples keep their order). A class published by its own flag — in
Obsidian, by the assistant, by #96's Get Ready — can link to pages that are
still hidden, and students who follow such a link find nothing. The director's
ruling on [#333](https://github.com/russellgordon/plantoir/issues/333): the
BUILD warns, because it is the one place that sees every publish (a flag
flipped by hand, scheduled deploys, the MCP server). **Since #379 the warning
is also an offer**: the build works out which hidden pages publishing would
bring back to life and the section window shows them as a checklist — see
"The links checklist (#379)" below. What #333 said here ("the app's publish
does not start taking pages with it") was reversed on 2026-09-29, and why is
written there.

- **The rule** (`_links_into_hidden_pages` in `build_site.py`; contract
  `siteHealth.checks` → `linksIntoHiddenPages.rule`, cases
  `siteHealth.linksIntoHiddenPages.cases`): after the merge and after the How
  I Teach sweep, every page students can see has its links read — wikilinks
  and embeds, and Markdown-style links in either shape
  (`followingLinks.markdownStyleLinks`), all through the code and comment
  mask. A link is resolved by its PATH first (`[[Concepts/Evidence]]`), then
  by its name; when a name belongs to several pages it is listed only if
  EVERY one of them is hidden, because which of two same-named pages Quartz
  picks is not this check's to guess. Embeds count; pictures and files do
  not; a link to a page that does not exist does not (check_section does not
  list one either); and How I Teach, removed rather than hidden, resolves to
  nothing. Each (from, to) pair once, named by its place in the course folder.
- **One finding per section build**, naming at most ten pairs and counting the
  rest, never one per link: both apps key a finding on name, course and
  section, so per-link findings would collide (#246).
- **No repair BUTTON — but, since #379, a checklist.** #333 said: the two
  fixes are opposite choices — publish the page the link leads to, or take the
  link off the page it is on — and only the teacher knows which is meant. #379
  keeps the choice with the teacher and offers ONE of the two fixes, page by
  page: ticking is publishing, leaving a box unticked is the other. The check
  stays in `siteHealth.repair.neverOffered.checks` because that list is about
  the alert's Fix button, which is still never offered for it (`fixable`
  stays false); the #333 reason moved to `neverOffered.reversed`. Scheduled
  deploys still publish as they are (`scheduledDeployPublishesAnyway`).
- **The trail line** is the family's existing "found a problem with this
  course's folders (linksIntoHiddenPages)". "Folders" is a stretch for links,
  exactly as it already is for `pageSettingsUnreadable`; rewording the family
  is its own case and was not done here. It never carries a page name.
- **Measured (2026-09-26):** 0 links from a visible page into a hidden one
  across all 39 payloads as installed, so a new course is not nagged. An
  emulation of #96's rule (not its code) flipping SNC1W's second class
  visible lists `Unit 1, Day 2 → What Counts as Evidence`, the dead link #333
  describes. And a real second finding the emulation surfaced: the section
  front page EMBEDS the newest class (`![[Unit 5, Day 17]]`), which only the
  assistant's publish and unpublish repoint, so after classes are hidden by
  hand the front page embeds a hidden class and the check lists it. Correct,
  and wanted.
- **Get Ready (#96) is the common way a course arrives in this state, and the
  warning is TRUE there.** Get Ready keeps Day 1, what Day 1 links to directly
  and Key Links visible, and hides every page first used by a later class — so
  the pages it keeps still link to pages it hid (its sheet lists them under
  "links left pointing at hidden pages"). The front page's embed is NOT the
  cause: Get Ready repoints it after its stray-key pass. So the first build
  after Get Ready lists those links, ten named and the rest counted, and the
  warning clears as the classes they lead to are published. Ruled 2026-09-27
  on the implementation review (S1): the warning stays and #96 does not change
  what it keeps — keeping what Day 1 reaches was measured and rejected in #96's
  own plan (16–25 concepts would stay up). The review's rough emulation put
  the pairs left at 16–44 per payload course (SNC1W 18, ICS3U 44); an estimate,
  not #96's code.
- **The build's reading is the site's.** The assistant's check_section reads
  the teacher's folder by title and the build reads merged content by stem,
  so the two may differ on a page whose title is not its file name; the
  shared cases use title == file name and hold for both
  (`SiteHealthContractTests.testTheLinksIntoHiddenPagesCasesHoldForTheSectionGraph`).
  Two pages sharing a name, one hidden, is deliberately not a shared case: the
  mac's graph holds one page per title.

Rejected (in #333): the app's publish taking a class's pages with it (the
issue's other option — a flag flipped in Obsidian bypasses every app path);
one finding per link; a repair button (still rejected — #379's checklist is a
separate path, not a button on the alert); limiting the check to links FROM
class pages (check_section already lists every visible page's dead links, and
two definitions of "a dead link" is what #313 ended).

### The links checklist (#379)

Russell, 2026-09-29, on v1.4.0: after a build, ICS4U Section 1 said "11 links
on pages students can see … lead to pages hidden from them", then one
paragraph of ten `"from" → "to"` pairs run together, "and 1 more", and OK. "It
is TRYING to be helpful, and it is not." A teacher could neither read the list
nor act on it. The finding stays exactly as it was (its cases, the marker, the
console line, the trail line, `fixable: false`); what is new is an OFFER the
build writes beside it, and a checklist in the app that acts on it. Decisions:
the issue's comment "Decisions — Russell, 2026-09-29" (it wins over the body),
and the director's rulings on the plan and its review.

**The shape, in one sentence.** The build works out the offer and writes it to
`courses/<CODE>/.publish_state/section<N>.links-checklist.json`; the app reads
that file after a build it watched, or when the section window next appears
after one it did not, and shows a checklist; the app's existing publish writer
publishes and dates the ticked pages. The rule is shared Python, so Windows
inherits it; the sheet and the writes are each app's.

**The rule** (`_links_checklist_offer` in `build_site.py`; contract
`class-planning.json` → `datingPagesAClassBrings.fromTheLinksChecklist`, 23
cases run by `scripts/test_links_checklist.py`). After the merge, the How I
Teach sweep and the class and curriculum date passes, from every VISIBLE, DATED class of the
section, links are followed up to TWO steps — by the #333 finding's own
reader (path first, then name; a shared name lands on a hidden page only when
every one is hidden). A link onto a class is not entered; a hidden class is
not walked from; the walk does not go through a folder index or Key Links.

- **Used by a class** (`fromAClass`): hidden pages reached at step 1 or 2,
  claimed by the earliest visible class that reaches them (date, then title).
  A page a class links DIRECTLY in the way the build's date pass reads links
  already carries that class's date — the build gave it on this build, hidden
  or not (`atBuildTime`, which has no visibility check) — so the checklist
  writes no date for it (`why: datedByTheBuild`). This is recorded as an
  exception to Russell's decision 4 (director's ruling N8): for those pages
  the build's rule wins even over "published before". Decision 4 governs
  step-2 and other-group pages. A curriculum page the build did not date from
  a class takes the first class's date (`why: datedAsTheFirstClass`), the day
  its site shows (#1118).
- **Linked from other pages** (`notReachedByAClass`): every other hidden page
  a page students can see links to. Dated as the
  first class of the year (`datingNonClassPages`).
- **Classes not yet published** (`class`): hidden classes such a link lands
  on. Never dated, never ticked by default (decision 1).
  A class ticked by the teacher is published the way the assistant's publish
  of that class would be (Q2): its own pages come with it, dated by that class,
  its date untouched. Where a page is both a row and brought by a ticked class,
  the CLASS's date wins — one merged plan per press, one write per page
  (ruling F2). It does NOT repoint the front page (ruling F1): `apply` gained
  `repointsTheFrontPage`, false from the checklist only, and the sheet says so
  in one sentence when a class row is shown.
- **Only what students can reach** (#991). In every group a page is offered
  only when a page students can SEE links to it. One that only hidden pages
  link is left out and joins the list once a page linking it is published, so
  `dependsOn` is `[]` on every row the build writes.
- **Ticking.** Everything in the two page groups starts ticked (decision 1),
  EXCEPT a page that a hidden class links directly while no visible class
  does: it starts unticked, saying which class uses it first ("first used in
  … — it will come with that class"). Measured by the planner over the 39
  payloads with an emulation (not the product code): straight after Get Ready
  (#96) a default-ticked sheet would offer a median of 56 pages (16–82), e.g.
  SNC1W's Final Examination through "How Marks Work", dated Unit 1, Day 1 — one
  press would have undone Get Ready and misdated the year. The literal form of
  that ruling ("a page a hidden class links directly") would ALSO have
  unticked a visible class's own material when a later class links it too, so
  the rule is "and no visible class does" (plan review, finding 5; cases j, k).
  **This narrowing is Russell's decision now, not only the run's.** His
  original decision (decision 1) was that every page in the two page groups
  stays ticked; the v1.4.1 run narrowed it unattended and listed it as a
  ruling he might reverse. Asked on 2026-10-03, with the measurement above in
  front of him, he chose to KEEP the page unticked. Do not propose ticking it
  by default again without a new measurement.
- **Dates are days.** The offer carries `YYYY-MM-DD` as the class's value
  writes it, never converted to another time zone, because the app writes a
  `CalendarDay` exactly as the assistant's date moves do (ruling N9).
- **Folder indexes and Key Links** can be offered (a hidden one is still a
  dead link) but are never given a date (`structuralNeverDated`).
- **Rows that come under another row (#385), as it was before #991.** The
  build no longer offers such a page, so this is the record of why the key
  and the apps' `followingARow` exist. A page no page students can
  see links, reached only through other offered pages, carries `dependsOn`:
  the offered, NON-class rows that link it, nearest to a visible page first
  (fewest offered pages between, a breadth-first count), then by place, never
  truncated. It is `[]` for a page a visible page links and always `[]` for a
  class row — the walk never goes through a class, and a class publishes what
  it links through the class plan. The apps publish such a row only when one
  of those rows is published, and list it under the first
  (`shared-rules.json` → `linksChecklist.followingARow`; the sheet's half is
  in [09 → The links checklist](09-mac-app.md#the-links-checklist-379)).
  Before this, untick a hidden hub and the worksheets behind it stayed ticked
  and went out with nothing students can see linking to them. Cases l–q; an
  invariant test checks, over every case, that each parent is a non-class row
  of the same offer and never the row itself, and that following the first
  parent always ends (so the sheet's nesting cannot loop). **Measured** over
  the 39 payloads laid out as an APPROXIMATE Get Ready (an emulation, not Get
  Ready itself): 2,463 offered rows; 44 depend on another row, in 9 payloads
  (SNC1W 24, MCR3U 7, SCH4U 3, ADA1O 2, SBI3U 2, SBI4U 2, SCH3U 2, MCV4U 1,
  SNC2D 1); 18 have two or more parents; 21 sit under a row of the OTHER
  group; the deepest chain is 2; ADA1O has two pages that link only each
  other. All 44 sit under a row that starts unticked and start unticked
  themselves (a later class uses each first), so straight after Get Ready
  this changes the sheet's LAYOUT, not what a default press publishes; it
  bites in the ordinary authoring case, a hidden hub with hidden worksheets
  behind it. **Rejected:** only the NEARER parents (a DAG) — a page linked by
  a near row that is left and a far one that goes would stay hidden while a
  published page links it; working `dependsOn` out in the app from
  `linkedFrom`, which is capped at 10 (176 of 2,463 rows at the cap) and does
  not say which linkers are visible; a class as a parent or a dependant;
  giving a dependant its parent's date (#379's dating is not reopened); and
  changing the build's `title` to the name the sheet shows (`title_of` also
  feeds class detection and sort keys — the app names rows itself, #362's
  way). The marker's `ticked` still counts rows whose OWN tick is on: nothing
  reads it, and the app's trail line carries what would really be published.

**Why two steps is not a build-time rule.** At build time it would rewrite
VISIBLE pages through hubs on every build — measured and rejected on
2026-09-25 (EXC2O: Day 1 claimed 98 of the 105 pages rewritten; ICS4U 133 of
136 through Learning Goals). And dating a hidden step-2 page at build time
would write Day 1's date into SNC1W's Final Examination while it is still
hidden. Two steps applies only to hidden pages, only when the teacher
publishes them from the sheet.

**"Published before" is a record, not a key on the page** (Q3, accepted;
`datingPagesAClassBrings.publishedBeforeIsRecorded`, which replaces
`neverPublishedIsInferred`). The obvious sign — a date already on the page —
is meaningless: 7,114 of the 7,118 payload pages that carry a publish flag
also carry `created:`, because `setup_course.py` writes it on every page it
makes. Reading it as "published" would switch the dating off everywhere while
every fixture-built test passed; case f carries the page that must move
anyway. The record and how it is written are in
[07 → The published-pages record](07-deployment.md#the-published-pages-record-379).
Honest limit: pages published and hidden before v1.4.1 have no record and take
the class's date once — the first deploy records only the pages visible at
that deploy.

**The file and the marker.** Written atomically on every build (preview,
deploy, scheduled, terminal, MCP), removed when the offer is empty (a dead
link fixed in Obsidian stops being offered), never written — and removed —
for a course kept for reference. `.publish_state` is hidden, so neither
fingerprint nor `BuildFreshness` sees it. The offer is renamed into place
before the marker below is printed, so reading it when the marker ARRIVES —
mid-build, before the site is built — is safe. The #333 finding is announced
BEFORE the date passes run and the offer is written AFTER them, so the app
does not act on the finding: the build prints `PLANTOIR_LINKS_CHECKLIST:
{course, section, buildId, pages, ticked}` once the file is written, and the
app shows the checklist only for an offer carrying that build's id (plan
review, finding 14). A builder older than the app prints nothing, and the
finding goes in the alert exactly as before — the alert is the floor.

**Nothing publishes unattended.** Neither the build nor `deploy.py` changes a
page's visibility (build case i byte-compares every page). A scheduled, MCP
or terminal publish goes out as it is (decision 3), and the checklist is
offered when the teacher next opens that section.

**Noted, not measured: a build in progress** (plan review, note 16): the sheet refuses
while the course is being published, but not while a preview builds; the
build's date writer only renames over an unchanged page, so nothing is
corrupted, and the next build offers again correctly.

Rejected: publishing unattended as if every box were ticked, and refusing to
publish until the links are dealt with (decision 3); a page key such as
`firstPublishedSection<N>`; making `atBuildTime` two steps; computing the
offer in Swift (Windows would owe the walk in C#, and the mac cannot run the
Python outside the builder); carrying the offer only on a console line (a
terminal or MCP publish leaves no console the app reads); an undo; offering
the checklist after every build; `fixable: true`; changing the assistant's
reach to two steps (`linksChecklist.knownDifference`); locked "comes with"
rows under a ticked class (one summary line instead, a cut the director
allowed — reversed by [#398](https://github.com/russellgordon/plantoir/issues/398)
in v1.4.2: the app now shows each row a ticked class brings as coming with
it, from the planner's own plan; the offer the build writes is unchanged,
`documentation/09-mac-app.md` → "Rows a ticked class brings (#398)"); and, with
[#385](https://github.com/russellgordon/plantoir/issues/385) (v1.4.2), the
rejections in the bullet "Rows that come under another row" above and in
`linksChecklist.rejected`.

### Where they run, and where they honestly do not

They run in the toolchain rather than in the app because the GUI button is one of
five ways a build starts — the assistant, the MCP server, the launchers and the
scheduled task all bypass it, and the scheduled one runs with the app closed.

**Be careful repeating the "before anything is published" claim**, because an
earlier version of this section overstated it and it was corrected: `deploy.py`
publishes an EXISTING `public/` and only rebuilds when a live preview is
attached, and `deploy.sh --to-folder` never enters the Python at all. So a deploy
of a build made in an earlier session carries no health output of its own. The
findings are recorded when the BUILD happens. That is acceptable; claiming
otherwise is not.

### The sentence is not the app's to write

Each finding is printed twice: once as a human sentence, and once as
`PLANTOIR_HEALTH: {json}` carrying `name`, `sentence`, `detail`, `fixable`,
`course`, `section`. **Display the `sentence` and `detail` the line carries.**
Do not compose one from the `name` — the whole reason the wording travels in
the payload is so that the same problem cannot be worded differently on the two
platforms, and the sentences have one home in
`contracts/shared-rules.json` → `siteHealth.checks`.

A progress marker would not have done: those are matched loosely and getting one
wrong is silent (see `app-rules.json` → `markerOrigins`). A prefixed JSON line is
unambiguous and carries structure a sentence cannot.

### How long a machine line may be (#666)

**The rule** (`contracts/shared-rules.json` → `machineLineLength`): every
`PLANTOIR_` JSON line the shared Python prints is at most `maxCharacters`
(4,000) characters long, prefix included. The lines that carry an unbounded
list are printed through `scripts/machine_line.py`:

- `PLANTOIR_DATED:` (`build_site.announce_dated_pages`), `PLANTOIR_KEPT_OFF:`
  (`how_i_teach.announce`) and `PLANTOIR_MAPS:` (`build_site.announce_coverage_maps`)
  go through `machine_line.listed`. A line that fits is printed exactly as
  before. A longer one keeps the FIRST k entries, k as large as fits (found by
  halving), and adds `"count"` (how many there were) and `"more"` (how many it
  left out) after the list. k can be 0: a line whose first entry alone would
  not fit carries an empty list with `count`, and a reader must read it as a
  report ('M not named'), not as none.
- `PLANTOIR_HEALTH:` (`site_health.announce`) goes through
  `machine_line.fitted`. Every finding that names a list is made through
  `site_health.shortenable`, which remembers how to make it again with a
  smaller `most`. A finding whose line would be too long is remade naming
  fewer blocks or pages (at most ten, fewer when they would not fit), its
  `andMore` saying how many it left out.
  Its sentence keeps the true count, so no new key is needed. The console's own
  two lines above it keep all ten. `site_said.py`'s two findings go through
  the same `shortenable`.
- The bounded markers (`PLANTOIR_MY_PROGRESS:`, `PLANTOIR_REPAIRED:`,
  `PLANTOIR_LINKS_CHECKLIST:`, both copies of `PLANTOIR_SWIFT:`, and deploy.py's
  space-separated `PLANTOIR_CLOUDFLARE_REMADE:`) are printed as they always
  were. `test_machine_line_length.py` holds each under the cap at its worst
  plausible size, so a list added to one later is caught.

JSON is never cut mid-text, so a reader parses a shortened line exactly as it
parses a whole one. A reader that WORDS a count (the DATED, KEPT_OFF and MAPS
trail lines) takes `count` when it is there, so its "and N more" also counts
what the line left out. Without that the trail would say "the build gave 206
pages…" for a build that dated 300 (the count-first reasoning of
`pagesDatedByTheBuild.trailLine.why`). Russell's ruling on the plan: the true
count travels as its own field, and both apps' readers use it (Windows in
#666, the mac in #704).

**The mac's readers (#704, mac v1.9.1).** `PagesDatedByTheBuild`,
`HowITeachKeptOffReport` and `CoverageMapsBuilt` each carry the line's `count`
(`nil` for a whole line) and word the trail from `total`, the LARGER of
`count` and the entries the line carries — the rule Windows' readers use
(`PagesDatedByTheBuild.cs`, `HowITeachPage.cs`, `CoverageMapsBuilt.cs`), so a
malformed line reads the same on both. The sentence ends "and M more" when
some are not named and "M not named" when the line named none, with M =
`total` minus the names shown, and the plural follows `total`. DATED and
KEPT_OFF used to drop a line with an empty list; they now drop it only when
it has no `count` either (an empty list with no count is still no report).
MAPS checks `total == 0`, not an empty list, before its "no curriculum map"
sentence, so an empty list with no count stays "none" and one with a count
is maps made. The mac's own 40-name cap on the DATED trail line is
unchanged and applies to what the line carries: 300 dated pages, of which a
shortened line keeps 206, reach the trail as 40 names "and 260 more". Both
of the mac's paths reach the same objects — the console of a run the app
started (`ScriptRunner.rememberHealthFindings`), which the MCP door uses
too, and a scheduled publish's log (`ScheduledDeploy.recordFolderProblems`)
— and `MachineLineLengthReaderTests` runs all six `readerExamples` rows
through each reader and both paths, and pins the count at 6, so a row added
on Windows later turns the mac suite red as a request. Measured on the
readers as they were before #704: 16 failures, every row wrong (the three
shortened rows said 2, 1 and 1 for 300, 200 and 100; the DATED and KEPT_OFF
k = 0 rows recorded nothing; the MAPS k = 0 row said "no curriculum map").
On the mac the cap protects nothing a teacher would otherwise lose: the
kernel pseudo terminal never splits a line, and `ScriptRunner` carries an
unfinished line in `pendingLine` with no length limit
(`collectCompleteLines`), so before the cap a long line arrived whole. What
the cap costs the mac is names, and what the count gives back is the true
number. Rejected: trusting `count` alone — a count smaller than the line's
own list is not believed over the list, on either platform.

**The numbers.** The mac's kernel pseudo terminal never splits a line.
Windows' pseudo console does, when a line longer than the console wraps on the
bottom row while Quartz's spinner redraws (#662, measured on a Lenovo
20QES70500, i5-8365U, Windows 11 Pro 26200): a 611-character finding split at
400 columns. #662 widened the app's console to 8,192 columns, the widest
Windows PowerShell 5.1 can afford (doc 12 → "How wide the console is, and
why"). But nothing bounded the lines. `PLANTOIR_DATED:` runs to about 40
characters a page, so about 200 pages pass 8,192, and a ten-block health
finding is about 2,300. The cap is 4,000, HALF the narrowest limit, because a
"character" is counted three ways: Python counts code points, the app's carry
guard (`ScriptRunner`, 8,000) counts UTF-16 units, and the console counts
cells. A CJK character or an emoji is two of either. The Windows suite pins
`2 × maxCharacters` against both (`MachineLineLengthContractTests`). The
contract's cases, run through the REAL emitters: 51 pages of one long name
are 4,029 characters whole, so the line keeps 50, at 3,975 characters; 300
short pages keep 206; 200 kept-off pages keep 154; 100 maps keep 42; ten
links with ~190-character page names (4,382 whole) name 9.

**Rejected:**
- **(b) a side file per payload**, as `PLANTOIR_LINKS_CHECKLIST:` does. Both
  apps' readers would change, a scheduled record keeps lines rather than
  files, and there would be a fourth kind of file to clean up. Russell chose
  (a) on #666.
- **A 32,767-column console.** PowerShell 5.1 pads progress to the width
  (over 280 s for a 2 MB download), and a wider console only moves the limit.
- **Chopping the text at N.** The JSON no longer parses and the reader
  records nothing, which is today's bug made certain instead of occasional.
- **A cap per reader.** The Python prints the line, so one cap in one place
  reaches every reader, the scheduled record included. A reader cannot mend a
  line that has already split.
- **Shortening without the count.** The trail would under-count, which is
  the one thing the trail lines' count-first shape exists to prevent.

### Three traps, all met here

- **Do not read the findings from a tail.** Most other structured-line readers in
  the mac's `ScriptRunner` work from `recentText(maximumCharacters: 8000)`, and
  the health lines print in the MIDDLE of a build. (The preview's announced
  address is the other exception since #235: it is printed even EARLIER, lost
  the same way, and now read from the same carried-over lines as they arrive —
  `documentation/09-mac-app.md` → "Where the address comes from".) On any real build they are
  long past that window by the end. Collect them as output arrives. The mac test
  floods 400 lines after the finding to prove the point.
- **Hide the marker line from the console a teacher reads — a line CARRYING
  it, whole, and while it is still arriving.** A raw JSON blob is machinery
  (rule 1). The human sentence is printed separately, so nothing is lost. The
  mac drops it in `TranscriptBuilder`, and reads findings from the raw text
  BEFORE handing it there. Until #153 (2026-09-25) the mac tested only the
  START of a line, and two leaks followed, both MEASURED by compiling the real
  `TranscriptBuilder`, `SiteHealthFinding` and `PagesDatedByTheBuild`
  standalone: fed `"Building…"`, then the marker and `\r\n`, then `"done"`,
  the console showed `Building…PLANTOIR_HEALTH: {"name": …}` and
  `findings(in:)` returned **0** — the finding was DROPPED, so no dialog, no
  trail line and nothing in the assistant's answer; and fed `"ok\r\n"` then
  the first 60 characters of a marker, both `displayText` and `recentText`
  ended in the half payload until its newline arrived. Now `isMarkerLine` is
  `contains`, the parse reads from the prefix onward (`range(of:)`), and the
  line under construction is hidden while it carries a marker
  (`visibleCurrentLine`) — which is Windows' own rule, adopted
  (`CarriesTheHealthMarker`, `VisibleCurrentLine`, `IndexOf`). The same
  applies to `PLANTOIR_DATED:`, whose trail read is unaffected because it
  reads the raw text, never the transcript. (On the Mac nothing is taken for
  a question by how it ends, #1019.) The cases are
  `contracts/shared-rules.json` → `siteHealth.marker.consoleCases`.

  How a glue could arise: `site_health.py` prints each line whole, so it takes
  something ELSE writing half a line into the same terminal first (stderr
  chatter with no newline). Not observed on a real build; the leak and the
  drop were measured on the code. Parsing from the prefix also means an escape
  sequence left in front of a marker no longer hides it, since findings are
  parsed from the raw line, where #235's per-line colour stripping does not
  apply.

  **Residuals, named rather than fixed** (all the same on Windows): a chunk
  ending in the middle of the PREFIX (`…PLANTOIR_HE`) shows that fragment
  for one refresh — it is not JSON, and a rule hiding every line ending in a
  prefix of the prefix would hide ordinary text ending in "P"; two markers
  glued on ONE line parse as neither, because the JSON parse from the first
  prefix fails — it needs a missing newline between two `print`s, so it is
  theoretical; and the chatter in front of a glued marker leaves the problem
  report as well as the console (`writeRecordOfRun` reads `displayText`).
  **Rejected:** keeping that chatter by cutting the line at the prefix. It
  would differ from Windows, and half a line is not a sentence anybody needs.
- **Show it once.** The mac holds findings in view state rather than reading them
  off the runner at render time, so a teacher who dismisses the dialog and
  carries on editing does not meet it again on the next redraw. A healthy course
  must see nothing at all — the failure mode for this whole feature is nagging,
  and a warning dismissed by habit is dismissed when it matters. **Since #717 the
  findings no longer have a dialog of their own on the mac, and since #734 not
  on Windows either** (doc 12, "A section's Problems tab, its marker and its
  alert"): each is a row of the section's record (below, "A section's record
  of its problems"), and the one alert is raised only when a build found
  something NEW, once per record — the same rule taken further. The HEALTH
  line, the trail line and the assistant's sentences are unchanged on both.

### The overnight path's trail line (#153)

A scheduled publish runs with the app closed, so its findings reach a teacher
through a record the app reads later (`findingsSentinelURL`, consumed by
`takeFolderProblems`). Until 2026-09-25 that was ALL they did on the mac: no
`folder problem found` line was written anywhere on that path — not by the
run, and not when the record was read — so the case the check exists for left
no trace on the trail.

Now `ScheduledDeploy.recordFolderProblems`, in the `--run-scheduled-deploy`
process at the end of the run, hands the run's part of the log to
`noteFolderProblems`, which writes one line per DISTINCT finding in the same
words the console path writes (`SiteHealthFinding.trailSentence`, one home for
two writers). `takeFolderProblems` notes nothing, so one run's finding is one
trail line whether or not anybody opens the section. The line is stamped when
the run FINISHES rather than when the build printed it — minutes apart, the
same as the dated-pages line. A log found shorter than its offset (rotated
mid-run) is read whole, so an older night's findings are noted again; the
record has always had the same edge.

The sentence's apostrophe changed with it: the mac wrote `course's`, while
`activityTrail.mustRecord` → "folder problem found" → `carries` and Windows'
`TrailSentence` both say `course’s`. The mac is the one that moved;
`testTheTrailSentenceIsTheContractsOwn` reads the example out of `carries`.
Older trail files keep the straight form, which nothing parses.

**Rejected:** (a) writing the line in `takeFolderProblems`, when the section is
opened — Windows' shape (`ScheduledHealthFindings.Take`, dated to the record's
write time). On the mac it would date nothing better and leave NO line for a
teacher who never opens that section: the argument
`scheduledPublishStopped.trail` already won. (b) #84's per-run capture of the
output in place of the byte offset — launchd owns the child's stdout, so a
capture means either a pipe that must be drained (the thing that wedged the
Windows assistant's server) or a change to the generated agent, which reaches
only jobs scheduled after an upgrade; the offset is tested, handles rotation,
and the dated-pages reader shares its text. The log split is on scalars now
(`linesOf`) — hardening only, since launchd hands the child a plain file and
the launchers ask for a terminal only when they have one, so the log has
`\n` endings today.

### Offering to put it right

Two of the five findings are repairable — a missing `Media` folder and a missing
section front page — and three are NOT. The line is the whole design: **a fix
must restore the FEATURE, not merely satisfy the check.** Recreating an empty
curriculum folder would silence "the curriculum map could not be built" and
leave the map missing, because that folder only counts once it holds a page
named for an expectation code. A button that makes a warning go away without
fixing anything is worse than none, since the teacher then believes it is dealt
with.

**Decide from the check's NAME, not from `fixable` alone.** The flag in the
payload means "this kind of thing is repairable"; what has to be true before an app
show a button is that YOUR app has a repair for it.

Three things the mac had to learn the hard way, all worth copying:

- **Never overwrite.** Both repairs check first, so pressing twice — or pressing
  after fixing it in Obsidian — changes nothing. The test that matters writes a
  teacher's own front page first and asserts it survives.
- **Report the outcome, including failure.** Both restores can fail (a read-only
  volume, a file sitting where the folder should be). Reporting only success
  made a failed repair indistinguishable from a successful one — the dialog just
  closed either way, which is silence on the failure path in the feature written
  to end silence.
- **Say what has not changed yet, and offer the RIGHT next step.** The folder is
  back on disk; the preview still shows how things were. A teacher who is told
  "put the Media folder back" will go and look at their site next. Offer the
  preview on BOTH occasions — including after a publish, because that is how a
  teacher checks the repair worked. What changes is the SENTENCE: after a
  publish it must name who is still seeing the old site (students) and what
  changes that (publishing again).

  This reversed an earlier decision, and the reasoning is the useful part. The
  preview was withheld after a publish on the grounds that it does not change
  what students see. True, and beside the point: withholding it removed
  something useful in order to prevent a misunderstanding that the words already
  prevent.

  Three things that fell out of widening the offer, all of which apply to both apps:

  - **The publish sentence must not assert a past publish.** It is shown after a
    FAILED deploy too, and for a section publishing for the first time nothing
    has ever gone out. Say what publishing WILL do, not what it did.
  - **Guard the preview against every publisher, not just the app's own button.** On
    the mac the assistant publishes the same section in the same process,
    invisible to the view's own deploy runner; the guard had to move to
    `CourseActivity`. While publish-origin findings offered no button this was
    unreachable — widening the offer is what made it a hazard.
  - **A preview build is never deploy-fresh** (`app-rules.json` →
    `buildFreshness`), so previewing after a successful publish means the next
    publish rebuilds. Correct, and largely moot: the repair puts content back,
    which forces a rebuild anyway.

  **Call the button "Preview Again", not "Build Again".** Russell asked what
  "Build Again" meant, which was the answer: the label never said WHAT would be
  built, and the thing on offer already has a name the teacher knows. Note this
  is a CLARITY point, not a rule 1 one — "build" is ordinary vocabulary in this
  product ("Click Preview to build this section's website") and does not need
  hunting down elsewhere.

One mac-specific mechanic that may not have a counterpart elsewhere: a view presents one
alert at a time, so the outcome is shown from a state change AFTER the first
dialog has gone rather than raised inside its button action — asking for a second
while the first is dismissing loses one of them, and the one lost is the report
the teacher just asked for.

`FolderProblemRepaired` is a separate trail event from `FolderProblemFound`, on
purpose: one records that something is wrong, the other that somebody acted on
it, and a trail that could not tell them apart leaves "did they ever fix it?"
unanswerable. Both are in `contracts/shared-rules.json` → `activityTrail`, and
the repair rules themselves are in `siteHealth.repair`.


## A section's record of its problems (#717, v1.9.1)

A folder problem used to be said ONCE per build: a `PLANTOIR_HEALTH:` line,
one dialog in the app, gone when dismissed, and nothing for a build nobody
watched (a scheduled deploy, the MCP server, a terminal). It was already a
problem that the build could not draw a figure (#485 E1) — measured on
`origin/dev` bd32fe9f1, two broken figures gave one line naming both pages,
diagrams and reasons — so what failed the MPM2D teacher was not detection but
PROMINENCE, and a reason that was wrong (#718). This keeps every problem the
last build of a section met, one row each, where both apps can show it.

**The file.** `<builds root>/<COURSE>/section<N>/.problems.json`, beside
`.build-id` and `.visible-pages.json`, outside `public/` (plan review, MED 4):
archiving a section (`BuildOutputLocation.discardSectionBuild`) removes it
with the build; it moves with a renamed course and goes with a discarded one;
it survives `--full-rebuild` (which empties WORK_DIR, not the builds folder)
and a recreated workspace. On the mac it is reached through the course's
`.merged_output` link; on Windows it is `PLANTOIR_BUILD_ROOT`'s. Its format is
`contracts/shared-rules.json` → `sectionProblems.file`.

**One row per ITEM, worded by the folder problem itself.** A check names up to
ten items in one finding's detail (one finding per check, #246's lesson, and
the machine line's 4,000-character cap, #666), so a row cannot be cut out of
the HEALTH line. Instead `section_problems.rows` calls each list check's own
maker (`site_health.figures_finding` and its siblings) with ONE item: the
row's `sentence` is the check's singular sentence, its `detail` the detail for
that item, and its `item` the very piece the detail names — got by calling the
maker again with the check's detail replaced by its list placeholder alone
(`sectionProblems.kinds[].item`), so no rule of how a piece is put together is
copied. The reasons inside a piece therefore come through the functions the
console and the HEALTH line use: a figure's through `figureFences.words.reasons`
and, since #718, `site_health.figure_reason_words` with
`words.reasonsWithoutDetail` — there is no second table of reasons to keep in
step. A check with no list (a missing Media folder, a section with no front
page…) is one row with no page; its `scope` says whether the Page column reads
"Whole section" or "Whole course".

**Each row also carries the problem in parts** (#1235, rulings 306 and 313.4):
`name` (a few words, with the line), `place`, `whatWentWrong`, `likelyCause`
(absent when there is none) and `whatToDo`. `section_problems.parts_of` fills
them from `sectionProblems.problemParts`, or from the models' and circuits'
own words (`problemParts.elsewhere`), for all three writers, so an app shows
them as they are and fills nothing. A plot's words depend on facts that only
its reading knows, so its problem carries them (`plot_words.facts_of`). The
website check's rows are written by the apps, and their parts are filled there
(`websiteCheck.rows`).

**A row's id** is its kind and the values of its `identity` fields — never a
line number, which moves when the teacher types above it. A figure, a
GeoGebra sketch, a Swift program and a block of runnable code are identified
by their CONTENT, not their place among the page's blocks: the fence's key
(`figures._located` and `geogebra._located` carry `key`), the program's key
(`swift_blocks.prepare`'s problems carry it) and the code hashed
(`site_said.facts_from_site`). Inserting a block above a broken one therefore
does not read as one new problem and one gone, which would put up the band's line for
nothing (plan review, MED 5; implementation review L7). **A self-check
question keeps its place (`n`)**: its content is not in hand where either the
folder check or the site's safety net reports it, and a nested one has no
number at all, so inserting a question above a broken one still reads as new
plus gone — a named limit (`sectionProblems.knownLimits`). Two items with one id (two quizzes nested on one page
have no number) get `#2`, `#3` (LOW 10). `firstSeen` is carried from the
previous record by id; `lastSeen` is the build that last found it.

**Three writers, one file, each owning a slice** (`from`):

- `build_site.py` writes it afresh in the ALWAYS section, once the pages the
  build shows are known (`visible_places_here`, now read just BEFORE the links
  checklist's offer, which changes no page's visibility) and before Quartz —
  so #153's mid-build timing holds (a missing front page stops a preview
  finishing) and its `PLANTOIR_PROBLEMS:` line comes after the HEALTH lines
  and before `PLANTOIR_LINKS_CHECKLIST:`, which lets the checklist follow the
  alert. It carries the previous record's `site` and `deploy` rows unchanged,
  marked `carried`, because this build cannot have checked them yet.
- `site_said.py`, run by the site's emitter, replaces the `site` rows (blocks
  of code shown as plain code, #567; quizzes the site read differently, #644)
  and sets `siteSaidComplete` — **on every build**, not only when something
  disagrees (plan review, HIGH 1: the emitter used to call Python only then, so
  a block put right would have kept its row for ever). The build names the
  record and its id in `quartz/plantoir_site_said.json`; the merge happens only
  in a record whose `buildId` is its own, so a later build is never overwritten
  by an earlier site. Cost: one Python start per site build, 24–31 ms in the
  image (the emitter's own measurement). A side file without a record (an older
  build, the image's own check) still calls only when something disagrees.
  **A page the side file's `places` does not name** (#717 part two, review L4
  of part one) used to be named by its SITE path less `.md`. That is right for
  the course's own pages, but a section's page sits at the site's top level
  while its file is under `section<N>/`. Its row then called it shared, and
  an outside assistant handed it was sent to a file that does not exist. The
  side file now also carries `everyPlace`: every page the build copied from
  the teacher's folder, site path to place (`_every_place_in_the_course`, from
  `_vault_sources`). `site_said.place_of_a_site_path` reads it first and falls
  back to the site path only for a page the build did not copy.
  `scripts/test_site_disagreements.py` pins both halves, and each test fails
  against the old file.
- `deploy.py` records Cloudflare's refusal of a file over 25 MB as one
  `filesTooLargeForCloudflare` row per file (worded by
  `sectionProblems.deployRefusals`, since that text was console-only), and
  clears them when a Cloudflare deploy finds nothing too large or a Netlify
  deploy succeeds for a course that no longer sends anything to Cloudflare. A
  preview never runs that check, which is why the build carries these rows
  (plan review, MED 6) — **but only while Cloudflare is among the course's
  destinations**: `build_site.py` drops them at the next build of a course
  that no longer goes there (implementation review M1). That is what clears a
  course moved to a FOLDER, whose deploy (`deploy.sh`'s rsync) never enters
  the Python, and the app's deploy builds first (a destination change counts
  as content for the freshness check), so no record code was added to the
  launcher. The one gap, measured by the fixes review (F1): a terminal
  `deploy.sh --to-folder` on an already-built site does not rebuild, so there
  the row stays until the next build. Both writers ask one function,
  `section_problems.cloudflare_is_a_destination` (`deploy_target` or
  `additional_deploy_targets` is `cloudflare_pages`; settings that cannot be
  read count as yes, so nothing is dropped on a guess).

**`changed`** — the ids `new` and `gone` against `before`, the previous build's
rows — is worked out HERE, so the "did the set change?" decision lives in the
shared code and Windows inherits it. **`alertKey`** is the build's id, plus a
hash of the refused files when there are any, so the site's merge of the same
build can never raise a second alert, while a deploy newly refused can.

**The marker.** Every write prints one `PLANTOIR_PROBLEMS:` line with counts
only (`course, section, buildId, alertKey, rows, new, gone`), a bounded marker
under `machineLineLength` (worst case pinned in `test_machine_line_length.py`)
and machinery under `transcriptStripping.machineLines`, so neither app needed a
new filter. A build prints it twice: the build's, then the site's.

**Never fails a build.** Every write is atomic and wrapped; one that cannot be
written prints one `ℹ️` line (`test_a_record_that_cannot_be_written_is_one_plain_line`).
On Windows a replace is refused while another program has the file open, any
sharing — the app reads it when its window comes to the front — so `_write`
tries a refused `os.replace` again, ten times 50 ms apart (#734;
`test_a_record_a_reader_holds_open_is_replaced_once_the_reader_lets_go`).

**What Windows inherits free:** all of the above — the file, the rows, their
words, `firstSeen`, `changed`, `alertKey`, the marker, the site's merge and the
deploy's refusal — because it is the shared Python. **Since #734 (v1.9.3) it
reads them**: the tab, the table, the marker on the row, the band's line (an alert until
#991) and its answers file are doc 12's "A section's Problems tab, its marker and its alert
(#734)". One thing to know when reading a Windows record by hand: the app reads
it where the LAUNCHERS wrote it, `%LOCALAPPDATA%\Plantoir\builds\<folder id>`
(`BuildOutputLocation.WhereTheLaunchersBuild`), which `--state-dir` does not
move (#664). The site's merge (`site_said.py`, one Python start per site
build) costs 228–280 ms per call on the Lenovo i5-8365U, measured 2026-11-11
with another build running; the emitter wraps it in a `try`, so it cannot fail
a build — it can only cost the site's rows, after at most its 20 s timeout.

**Measured.** `scripts/test_section_problems.py` (26 tests, the contract's 10
`rowCases`) in 0.05 s; verify.sh's two-section check plants a real TeX error
(`\foo`, not `\textdegree`, which until #718 was a crash reported as a 20 s
timeout), builds Section 1 twice, Section 2 once, puts the fence right and
builds Section 1 again: its row goes, and Section 2's record is byte for byte
what it was — its site still carries the broken page.

**Rejected.** One `PLANTOIR_HEALTH:` line per item: findings are keyed on name,
course and section in both apps (#246), so they would collide, and the
dialog/trail/assistant readers would all change. Items in the marker: the cap.
`.publish_state/` in the course folder: it is synced, it goes into backups, and
this is a machine's build rather than a teacher's decision. Carrying the site's
rows over "unchanged" with no `siteSaidComplete`: HIGH 1 above. A deploy
refusal kept out of the table (the plan's first answer): the director ruled it
in — a section whose deploy was refused is exactly the one whose site is not
what the teacher thinks. A fallback alert for a build with HEALTH lines and no
`PLANTOIR_PROBLEMS:` line (an older image): DROPPED, because the toolchain is
mirrored with the app, so a build without the marker is a build the app did not
bring; such a build shows its rows on the next build instead.

## The curriculum coverage maps: one per curriculum folder (#128)

Until #128 a course had ONE coverage map, built from ONE folder, and its
expectation pages had to be named like `A1.1`. A course keeping both an
`Ontario Curriculum` and a `College Board Curriculum` folder (every course made with the
"Use Grove-specific terminology" switch has both) got a map from Ontario only, while Course Settings and "Folders
Plantoir uses" named College Board — and College Board's pages, named `1.A`,
were never expectations to the build at all (#90, measured on this Mac
2026-09-06). Now every curriculum folder the course DECLARES that holds an
expectation page has a map of its own.

**Which folders.** `configured_curriculum_folders(config)`: the new list key
`curriculum_folders`, in the course's own order, then the legacy
`curriculum_folder` if it is not already there (non-strings, empties,
path-like names and repeats in any letter case dropped). `_find_curriculum_folders`
keeps every declared folder that holds at least one expectation page — found
in any letter case, the ON-DISK spelling kept — in declared order. Only when no
declared folder holds a page does the old scan run, and it still gives exactly
ONE folder: the alphabetically first top-level folder whose name mentions
"curriculum" and holds a LETTER-FIRST page (`A1.1`, the only shape before this
piece), and only if there is none, the first holding any expectation page.
That preference is the fix for the implementation review's finding 1,
measured: with the widened code rule and a plain alphabetical scan, a scratch
two-curricula course whose `College Board Curriculum` held `1.A` pages had Ontario's map
silently replaced by College Board's under the same title, because `College`
sorts before `Ontario`. A golden (Ontario with pages, College Board with `1.A`
pages, nothing declared) holds it byte for byte to what 92a7099a built. The scan is a FALLBACK, never additive:
Russell's ruling on the plan. A course made from scratch declares nothing, so
the scan is still its real path, and its site is unchanged. The whole rule is
`contracts/shared-rules.json` → `specialNames.curriculumFoldersResolution`,
run against the build by `scripts/test_coverage_maps.py` and against the apps
by their contract suites.

**Titles.** The PRIMARY folder's map — the first declared name, or the one
folder the scan found — is always `Curriculum Coverage`; every other map is
`<Folder> Coverage`, and a title that would repeat another gets ` (2)`
(`curriculumRules.coveragePageTitles`). So a course with one map keeps the page,
its address and every link to it, byte for byte (the goldens in
`test_coverage_maps.py` were captured from origin/dev 92a7099a before any edit:
a `Curriculum/` course and a two-curricula course, Ontario with pages and
College Board empty), and a course that declares a second folder later gets a SECOND
page rather than two renamed ones. Only a non-primary title is written quoted
in the page's frontmatter, because a folder's name can carry a colon.

**The code rule** (`is_expectation_code`, `fullmatch`) admits three shapes:
letter, digits, dot, digits (`A1.1`, `b2.3`); digits, dot, ONE letter (`1.A`,
a College Board skill); and two to four CAPITAL letters, a hyphen, digits, a
dot, one capital letter (`CRD-1.A`, `AAP-2.B`, a College Board learning
objective — added for Russell's marketing course). Still refused: `12.3`,
`B2`, `A1. Heading`, `1.A.1` and `CRD-1.A.1`. Measured before widening: 2,842
curriculum pages ship under `support/` (39 payloads, 50 skeleton families —
2,214 codes, 494 overall headings, 89 indexes and a handful of about-pages),
zero lower-case codes, zero digit-first or hyphenated stems, zero subfolders —
and none of them changes classification. The build had DISAGREED with the
contract about `b2.3` (its regex was upper-case only) since the contract was
written, because nothing ran the contract's cases against the build; the new
test does.

**Order and columns.** `code_sort_key`: letter-first codes, then skills, then
learning objectives by prefix, number and letter; `strand_of` gives the column
— the upper-cased letter (so `b2.3` joins B), the skill number, or the
learning-objective prefix (`CRD`). Only letter-first strands have overall
expectations and chips; a map with none leaves out the chip sentence, the
"Overall expectations with no assessed work" row and the chip part of the
notes, and an empty chips `div` is never written. The old sort key read
`int(code.split(".")[0][1:])`, which is `int("")` for `1.A`: widening the rule
without replacing it would have stopped every such build with a traceback.
The same `overall_of` decides what an overall expectation's page lists under
"When did we do this?": every page that links it or any of its specific
expectations in the same folder (#505, `documentation/06-quartz-customizations.md`
→ D1).

**Nested pages and repeats.** Pages are collected RECURSIVELY, shallowest
first then by path — a plain path sort puts `(old)/A1.1` and `2019 version/A1.1`
ahead of the top-level `A1.1` (measured), and the map would point at the
archive. A code met twice in one folder is one cell, the first page kept, with
one console line naming it (`⚠️  College Board Curriculum has two pages called
1.A — the map uses Unit 1/1.A`). Recursion changes nothing for shipped content
(no subfolders) but does change a single-map course whose teacher keeps
subfolders inside the curriculum folder: their nested pages now count.

**Counting.** A page in ANY mapped folder never counts, and neither does any
map page: a College Board page that transcludes `![[A1.1]]` is curriculum
material, not a lesson that addressed Ontario's A1.1. A link finds its
expectation in any letter case, as Obsidian and Quartz resolve it. The
"taught" crawl is done once per build for every map. The same
`_coverage_counts` also counts the map Plantoir shows on a section's Coverage
tab, with `every_page=True` ("The Coverage tab's map (#793)", below).

**Everywhere else a title was a literal.** Key Links gets each map directly
under the bullet pointing into its folder (the "…curriculum expectations]]"
wording fallback applies only with one map); the Backlinks panel skips every
title and every mapped folder, in both spellings; the sidebar hides every
map's file (and `Curriculum Coverage.md` always); class-page detection and both
date passes ask `_is_coverage_page_name`, fed by `set_coverage_titles` (the
`set_unit_word` pattern: one build is one process). `handWrittenCoveragePage`
names the colliding title through `{page}`.

**The trail.** Every build whose section wants the map prints
`PLANTOIR_MAPS: {"course", "section", "maps": [{title, folder, expectations}]}`
— an empty list included, because "my College Board map is missing" is the
question it answers (`coverageMapsBuilt`). An empty list means none only when
the line carries no `count`: a line the build shortened can keep no map at all
and carry `count`, and that is a report of maps made, none of them named ("5
not named"; "How long a machine line may be (#666)"). The mac reads it from the console
(`ScriptRunner`) and from a scheduled publish's log
(`ScheduledDeploy.recordFolderProblems`) and writes `curriculum maps built`.
Nothing is printed when the map is switched off for the section. And since
this piece, the mac keeps EVERY line carrying `PLANTOIR_` + capitals and a
colon out of the console by one rule (`BuildMarkerLine`,
`transcriptStripping.machineLines`), so the next marker cannot reach a
teacher as raw JSON the way `PLANTOIR_DATED:` still does on Windows (#279).

**Setup.** `setup_course.py` writes `curriculum_folders` (the manifest's one
folder) for a course with nothing recorded, keeps a saved list exactly, and
writes the list's FIRST (primary) folder in the legacy `curriculum_folder` as
well — Russell's ruling on the implementation review: an older Plantoir on a
second Mac reads only that key, and a primary folder renamed to something
without "curriculum" in it would otherwise leave that Mac publishing no map.
Both apps and the renamer do the same whenever they write the list. Setup used
to write `curriculum_folder` from the manifest unconditionally, and because the saved-keys merge only restores keys
the fresh dict lacks, a re-run put `Curriculum` (or null) back over a name a
rename had recorded — `test_setup_curriculum_folders.py` is the must-fail.
Manifests keep their singular key: 89 of 89 declare exactly one folder.

**The apps** protect and name from the same rule, reading the course's
SHARED folders on disk for expectation pages
(`CurriculumFolderRule.foldersWithPages`): while the map is on only the LAST
folder with a map is refused (greyed), the others go at once, and a folder with no pages is
an ordinary folder — on a two-curricula course, Ontario (which holds the map) is the
one refused, where the by-name rule used to protect the empty College Board.
While no folder holds a page they fall back to the single by-name folder, so
an empty new course is protected exactly as before. Both apps OFFER to declare
a folder whose name mentions "curriculum" under "Curriculum folders"
(`curriculumFoldersOffer`); the map folders are shown ticked, then every
declared folder (so a folder ticked before its first page stays ticked), and
the first tick never drops the map the scan found. A rename of any of them materialises
`curriculum_folders`, with the new name in the old one's place.

**Rejected, so nobody re-proposes them.**
- Turning `curriculum_folder` into string-or-list: every reader branches on
  type forever, and an old reader handed a list builds a path out of it. A new
  key is ignored cleanly by old readers, and both apps keep unknown keys.
- An array in manifests: no manifest has two folders.
- A by-name ADDITIVE scan (the plan's first design): a teacher keeping
  `Ontario Curriculum (2008)` beside the revised curriculum would get a second,
  overlapping map — and, before the primary-title ruling, the real map renamed.
  An overlap rule ("skip a folder whose codes repeat another map's") is not
  safe either: a split-grade ICS3U/ICS4U course legitimately has `A1.1` in both.
- `<Folder> Coverage` for every map, and `Curriculum Coverage` for whichever map
  sorts first: both rename existing pages.
- A per-map switch: one switch covers every map; a teacher who wants one map
  fewer unticks the folder.
- Bulk-migrating existing configs, and dropping the legacy key's READ.
- A health finding for "a curriculum folder with no pages": every two-curricula
  course not teaching AP would be nagged on day one.
- `1.A.1`/`CRD-1.A.1` (essential knowledge): not measured on a real course.

**Known limits.** A code in two folders counts on both maps (matching is by
page name). (This used to say the assistant recognised curriculum pages only
by a folder name mentioning "curriculum"; since #614 it reads the declared
folders too, so a declared `AP CSP` folder's pages are offered and protected —
`10-local-ai-assistant.md` → "A curriculum folder is the one the course
declares, or one named for it (#614)".) Russell's own
College Board layout was not measured (the working folders are his); the two
read-only commands for him are in the #128 hand-over.

**Adding a second curriculum.** Nothing ships the College Board's pages — the
framework's text is the teacher's to bring. A teacher makes the folder
(`College Board Curriculum`), ticks it under Course Settings → "Curriculum
folders", and asks Revise With ▸ Claude… to draft one page per code from the
framework they have; the next build draws its map.


## The Coverage tab's map (#793)

Every build of a section, a preview, a deploy's build and a build-only run
alike, also writes that section's curriculum coverage map as it would be **if
every existing page were published**, beside the built website, for the app
to show on the section's Coverage tab. 793a (this section) is the map and the
record, in the shared Python, so Windows has it the moment its runtime carries
this `build_site.py`. 793b is the tab in the app:
`documentation/09-mac-app.md` → "A section's Coverage tab (#793)", whose
rules are `coverageTab.tab`. The map's rules are
`contracts/shared-rules.json` → `coverageTab` and `contracts/file-formats.json`
→ `coverageTabMap`; `scripts/test_coverage_tab.py` runs both.

**One counting function, two answers.** `_coverage_counts(..., every_page=False,
leave_out=())`. The site's call (`build_curriculum_coverage`) passes neither
new argument and is today's call; the tab's (`coverage_as_if_published`)
passes `every_page=True`, which skips the published test (`_is_draft`) and
NOTHING else. The taught rule, the curriculum folders, the maps themselves,
code and `%%` comments and the graded-folder rule are the site's, so a written
but unpublished test draws its ring and greens its overall expectation's chip.
The site's page is byte for byte what it was: the prototype the plan review
made (`_coverage_columns` split out of `_coverage_page`, `href_for` on the cell
and chips) passed the 24 goldens of `test_coverage_maps.py` before anything
else was written, and still does. The legend, the standings' row names and the
stylesheet are shared the same way (`_coverage_panel_html`,
`COVERAGE_STANDING_ROWS`, `coverage_stylesheet()`); the site's `base.scss`
with the coverage block appended hashes the same as on `dev` e7c452711 (a
test pins the hash). The counting cases (`coverageTab.whatCounts.countingCases`,
14) run every rule both ways, and one of them is the anti-drift case: with
every page published the two answers are identical.

**What counts, and what does not.** Every page the build copies into the
section's content: anything the site would show if its publish setting were
true, including a page held back from this section only
(`publishForSection<N>: false` is resolved before counting, so each section's
map is its own). Not counted: excluded folders and files (never copied), the
How I Teach page, another section's pages, the curriculum folders' own pages
and the build's own pages. **A page whose settings could not be read (#246)
is LEFT OUT** (Russell's ruling, 2026-11-12), through `leave_out`: the build
cannot tell which section such a page was meant for, and counting it would
overstate every section's map. The page says how many there were and points
to the Problems tab. A copy counts as unreadable only while the build's record
of where it came from still names the file that could not be read
(`copies_still_unreadable`): the implementation review's M1 measured a
section's readable page copied over a shared unreadable one at the same path
(#678), which `_unreadable_pages` is never told about, so the tab had counted
LESS than the site and named a page students can see as left out (counting
case 14). The Problems list carries the same stale entry, which is older than
this piece and is a #246 follow-up. It also says, always,
how many of the pages it counted students cannot see yet (`hiddenPagesCounted`:
held back by their settings, or in a place the site never publishes, a
top-level `templates/` or `private/` folder, by `geogebra.is_published`),
which is the teacher's one check against a deliberately unpublished answer key
or last year's draft inflating the map. Which cells only unpublished pages
colour is NOT marked in this release (ruled out, 2026-11-12).

**The page.** `coverage_tab_page`: one HTML document, a `<section>` per map in
the site's plan order (a course with two curriculum folders gets both, stacked,
with the site's titles; a chooser would need a script), the site's panel and
stylesheet, a real standings table with `<th scope="row">`, and the sentences
of `coverageTab.pageWords`. Colours are the SECTION'S own scheme (Russell's
ruling, 2026-11-12): its `lightMode` as CSS variables on `:root` and its
`darkMode` under `prefers-color-scheme: dark`; no choice, or an unknown id, is
`quartz-standard`, what a site with no choice wears. The coverage fills are the
site's fixed scale. No script, no event attribute, no external reference, no
font: a system font stack, and a Content-Security-Policy meta of
`default-src 'none'; style-src 'unsafe-inline'`, which 793b's viewer (the
Planning tab's, parameterised) does not rely on alone. Every cell and chip says its state in words (`aria-label` and
the same `title=`), so a colour or a ring is never the only signal; on the site
a chip is still colour and code only. Everything from the course (the course
code a teacher reads, a folder's name and the title made from it) goes through
`html.escape` with quotes; codes are limited to the expectation shapes and
escaped too; an overall page's title after its code and every file name never
reach the page. Course text is isolated in `<bdi>`, so a right-to-left mark in
a folder's name reorders only that name, and headings and paragraphs wrap
anywhere, so a very long course code does not make the page scroll sideways. The sentence about clicking a code is deliberately not on the
page: on a Mac without Obsidian, and on Windows until its tab is wired, it
would be false, so 793b says it above the page (the plan review's L1).

**Links.** Each cell and chip whose page the build can name is
`plantoir-coverage:open/<buildId>/<map>/<code>`; a code whose source
`_vault_relative_source` cannot name is a span. The page names no file: the
app looks the code up in `about.json`'s `maps[map].pages[code]`, a path below
the course folder the build wrote, and refuses one that is no longer a file
inside the course. A link carrying another build id is a click on an older
page than the record, and opens nothing. Rejected: a `file:` link or a list
index alone. A file link lets page content name a path, and an index can
point at the wrong item when page and record come from different builds.

**Where, and why it can never be on a site.** `<section's built
output>/.coverage-tab/`, beside `public/`, `.page-sources.json` and
`.problems.json`: `map-<buildId>.html` and `about.json`. Deploys send `public/`
alone (deploy.py hands `section_dir / "public"` to wrangler and to the Netlify
manifest; deploy.sh's folder publish rsyncs `folder-site/`, #849), Quartz
reads only `content/`, nothing in `content/` links to it, and the dot name
keeps it out of every change walk. `test_coverage_tab.py` builds a Netlify
manifest over a section holding the folder, runs the folder publish's own
rsync, and reads every page of the site's content, and none carries it.
Rejected: `content/` (Quartz would publish it, and the date pass and the links
checklist would meet it), `public/` (every deploy would upload it), and the
course folder (it would sync, Obsidian would show it, and #768's walk would
read every build as a change).

**Order of writing.** The page (a temporary file, then `os.replace`), then
`about.json` (likewise), then every other build's `map-<id>.html` and
half-written temporaries, removed one by one by name, never the page
`about.json` names at that moment. A write that fails removes its own
temporary (the review measured a half page left by a full disk). **Which map
belongs is decided by `.build-id`, never by the clock.** `.build-id` is
written as each build starts, so it names the last build to start, and that
build's map is the one that belongs: only it writes its record and tidies. A
build that no longer owns `.build-id` when it comes to write (another build
of the section started after it) leaves `about.json` and the other build's
files alone and removes only its own page, checked right before the record's
rename. Rejected, after the fix review's M1: ordering the ids, which come
from a clock. A build whose clock was 30 s behind the last one's deleted its
own map, kept the old one, printed nothing and read as out of date for every
build until the clock caught up (measured; now a test). The same check closes
the review's L1, where two overlapping builds left `about.json` naming a page
that was gone. A reader still treats a named page that is missing as no map. A course whose curriculum has gone gets `"maps": []`,
`"page": null`, and its last page removed, so a stale map never outlives the
curriculum.

**When.** In the ALWAYS part, after the date passes and the page-changes report
(#811), and **whatever the section's coverage-map setting says** (Russell's
ruling, 2026-11-12: the setting decides what students see, not the teacher's
planning view; the page's last paragraph changes to say the site's map is off,
and `siteMapSwitchedOn` records it). After the How I Teach sweep, the #246
hiding and `_clear_a_site_this_build_cannot_replace`; BEFORE
`section_problems.write_after_build`, so by the time the `PLANTOIR_PROBLEMS:`
line every build already prints arrives, the map STEP has run, and the app
needs no new machine line. That line does not say the step SUCCEEDED (the
implementation review's M2: on a full disk the step printed its warning and
`about.json` kept the previous build's id). It never fails a build:
`make_the_coverage_tab` turns any error (a full disk, an unwritable folder, a
contract it cannot read) into one ⚠️ line, `coverageTab.consoleWords.couldNotMake`,
which names no tab (no app shows one until 793b) and gives only the system's
words for the error, never a path. **The rule for every reader**
(`coverageTab.mapOfThisBuild`, `coverage_tab_map_state`): the map is THIS
build's only when `about.json`'s `buildId` equals the build's own id, which
`.build-id` holds. Any other id gives `anotherBuild`, one word that claims
nothing about earlier or later (the fix review's L2: with two overlapping
builds, the earlier build's `PLANTOIR_PROBLEMS:` line carries its own id while
the map is the later build's). Asked with `.build-id`, `anotherBuild` means the
build that started last made no map, and the tab shows the map it has with
its own date and says it could not be made again. A
successful map prints NOTHING, which the plan first proposed as a 🗺️ line and
the plan review's M4 rejected: on its own, 793a would have named a tab no app
has yet, under the site's own 🗺️ line with different numbers for the same
expectations. The record carries the numbers instead.

**Its clock, and a reused build.** `startedNs` is the `st_mtime_ns` of the
build's own `.build-started.pending`, read when the map is written (nothing
touches the marker in between), so it is the filesystem's clock the teacher's
Save is stamped with, as BUILD_STARTED_MARKER explains; `null` when the marker
could not be made. A deploy that REUSES the last build (#768) runs no Python,
so the map stays exactly as the last build that ran left it, with that
build's start, and `about.json`'s `buildId` is still the section's
`.build-id` (a reuse writes neither), so the tab reads it as the map of the
build the site came from. Checked against #768 as merged: writing the map does
not make the course look changed (`.coverage-tab` is never walked:
`test_coverage_tab.py` → `AReusedBuild`, in the layout where the built output
sits inside the course folder), and verify.sh reads the record after its last
folder deploy, which reused the build. That is the true answer, because the build was reused for
having nothing newer than its start, and nothing ever re-dates an old map. A
build that wrote the map and then failed in Quartz leaves a map newer than the
site; a deploy that then reuses the site does so only because nothing changed
since the older site began, so both are true of the same pages. The seam for
793b is marked in the code (`# SEAM (#768, for 793b and the merge)` above
`COVERAGE_TAB_FOLDER`): the tab compares `startedNs` with #768's change walk,
clock rule included (the plan review's M1), and never with
`public/index.html` or `.build-started`, which describe the site. 793b does
exactly that through `BuildFreshness.changedSince`, factored out of
`whyRebuild` so the two cannot drift.

**The names at the top of the course** (`topNames`, #811). The walk also asks
the course folder's OWN time, because only that shows a page deleted from the
top of the course or renamed there. The same time moves when a hidden entry
appears, and the build makes one itself: the first links checklist makes
`.publish_state`, seconds after the start the map is measured from. So a map
just made said "Pages in the course have changed since then", and the next
press, finding the folder there already, took it away. The build therefore
notes the names at the top right after its start (`_names_at_the_top`), and a
reader that has them compares them with the names there now and leaves the
folder's times alone. With them it also passes over `course_config.json` and
`course_config.backup.json` at the top: a build that finds a new folder adds it
to the settings after its start, and the line is about pages. A deploy is not
told apart this way: it builds once more than it need, which is the safe
direction.

**The pages the build wrote itself** (`writtenByTheBuild`, #811). A build
writes pages of the course after its start, or the app does from its report:
the note in a folder taken out of the website or put back, the quotes round a
front page's title, and the dates pages take from their classes. Each made a map
just made say that pages had changed. The build therefore names those pages in
the record, with the SHA-256 of what it left in them, and the names in the
folders they are in, because putting a page in place moves its folder's time
(`WhatTheBuildWrote`). A reader passes over a page that still holds those bytes,
so a teacher's own change to it is still told. A page saved while the build ran
is not named. The map is made after the date passes for this reason: by then
every page the build writes is known. `coverageTab.tab.whatTheBuildWrote` is the
rule and the cases. Rejected: allowing a few seconds, and putting a page's old
time back.

**The settings the map is made from** (`madeWith`, #811, ruling 269.6). A few
settings do change the map: the folders ticked under Marks, the curriculum
folders, the folder that holds class pages, and what is taken out of the
website. The build writes those into the record as it used them
(`settings_the_map_is_made_from`), with the folders it went by where a setting
said nothing, so a tick taken back is no change. The tab compares them with
the settings now, and says so in a line of its own when no page has changed.
`coverageTab.tab.settingsTheMapIsMadeFrom` is the list, the comparison and the
cases. The copy lists (`shared_folders` and the like) are left out: a build
adds what it finds to them after its map has started, and beyond that they say
nothing `excluded_items` and the folder itself do not. `test_coverage_tab.py`
reads the build's source and fails when it reads a setting before its map that
the contract does not name, so a new one must be put on one side or the other.
Rejected: the settings file's own time, which every Save moves, and so does a
build.

**What clears it.** Every build replaces it. The launchers' clearing of a
course's built output (`link_course_build_output`: no link, a wrong link,
archived, restored, replaced) removes it with the site, deliberately: #789
keeps only `.geogebra-cache` through that clear, and a restored course's map
could describe pages that are gone. Checked against #789 as merged: each
launcher's `clear_built_sites_keeping_copies` takes `section<N>/.coverage-tab`
with the site and keeps `.geogebra-cache` (`ClearedWithTheSite`, run through
bash on setup.sh, preview.sh and deploy.sh). The colour scheme can change after a
build; the map keeps the old colours until the next build, and its record
says how old it is.

**Measured.** The extra count costs nothing a teacher could notice: the plan
measured 4 to 6 ms per count on merged copies of four payloads (ICS3U, SPH3U,
SCH4U, MPM2D, 233 to 319 pages), and the whole of `write_coverage_tab` (the
count, the page, both files) took 36 to 85 ms on the same four on an M4 Pro
(host Python 3.14 with the image's pinned python-frontmatter, 2026-11-12),
writing pages of 26 to 43 KB. The page was rendered headless in
Chromium in light and dark (a scratch copy, not a teacher's course) and both
read as the site's map does, the ring visible in each. The duplicate-code
warnings `_collect_expectations` prints are silenced for this pass, since the
site's pass already said them (the plan review's L3).

**Rejected, beyond the above.** Counting in Swift or C#, or drawing the map
natively (two more copies of the counting rule and the layout); making the map
when the tab opens (a second build path and a wait, ruled out); the site's
"What counts" and "Reading it honestly" notes, which say only published pages
count. The full list is `coverageTab.rejected`.

**Trail.** None from the build: it already records itself. The tab's lines
(looking at it, asking for the map again, a click on a code) are 793b's,
`coverageTab.tab.trail`.


## Which toolchain built a site (#746)

**A change to the toolchain reaches a site at its next DEPLOY, even when no
page changed.** Until v1.9.2 it did not: 1.9.1's tick-box rule (#693,
`vertical-align: calc(0.5cap - 8px)` in `support/quartz/components/styles/
tasks.scss`) and its quiz print rule (#733) were in the installed app, in the
working folder's `.toolchain` and in a freshly tagged image, and a section
redeployed under 1.9.1 still served 1.9.0's stylesheet.

### What was measured (2026-11-01, before any fix)

On Russell's folder, read only: the deployed `index.css` was 81,885 bytes with
no `cap` — and so was the section's built `public/index.css`, written by a real
build at 19:57:17, a minute after the 1.9.1 app rewrote `.toolchain`. The
folder's workspace was `teaching-quartz:src-91f8833b`, built 2026-10-24,
**Created** 2026-10-24 and **Started** at 19:57:00: started, never recreated.
Its `/opt/support/…/tasks.scss` had no `cap`, and the workspace's copy was
byte-identical to it. The image the new `.toolchain` hashed to existed and
carried the rule. So `install_quartz_additions` worked (it compares bytes) —
against the OLD `/opt/support`.

Reproduced in a scratch folder (ADA1O section 1): built with `git archive
v1.9.0` as `.toolchain` (index.css 81,885 bytes, no `cap`), stopped the
workspace as quitting the app does, put dev in `.toolchain`, then:

| What ran | What happened | index.css |
|---|---|---|
| `deploy.sh … --to-folder` | no build at all; the 1.9.0 site copied | 81,885, no `cap` |
| `docker start` + `build_site.py --build-only` in it (what deploy.sh then deploy.py's own rebuild do) | built, in the 1.9.0 workspace | 81,885, no `cap` |
| `preview.sh --build-only`, no `--full-rebuild` | "Plantoir has been updated, so it is setting this folder up again…", 15 s | 82,253, `vertical-align:calc(.5cap - 8px)` |

### The cause

Two holes with one outcome. **(1)** `preview.sh` and `setup.sh` remake a
workspace whose image is out of date; `deploy.sh` does not — it `docker
start`s whatever exists, and builds no image. **(2)** Nothing recorded which
toolchain built a site. The app runs `preview.sh --build-only` before a deploy
only when `BuildFreshness` says the pages changed, so a deploy after an update
went straight to `deploy.sh`, into the old workspace, and either uploaded the
old site or rebuilt it there (deploy.py rebuilds a preview's build, or when
the workspace's `baseUrl` is not the site's). A preview or an edit closed both
holes by accident, which is why every check of #693 and #733 passed: each
built through `preview.sh`. Quartz itself was never stale — it re-bundles the
SCSS on every build, and no `.quartz-cache` was involved.

### The fix

- **Every build stamps its site.** `build_site.py` reads
  `toolchain_paths.current_toolchain_id()` when the build STARTS (beside
  `.build-started.pending`) and writes it to `.built-with-toolchain` only when
  the site on the host is that build's (in `_mark_build_finished`, beside the
  rename). A preview, a failed or a stopped build leaves the old stamp. A
  stamp that cannot be written is removed rather than left wrong.
- **The name.** `PLANTOIR_TOOLCHAIN_ID` when set: all three launchers make a
  workspace with `-e PLANTOIR_TOOLCHAIN_ID=$IMAGE`, the image's tag
  (`teaching-quartz:src-<hash of the recipe>`), so every build in it — from
  `preview.sh`, or deploy.py's own — stamps the name of the image it really
  ran. Otherwise (Windows, native) a hash of `SCRIPTS_DIR`, `SUPPORT_DIR`,
  `CONTRACTS_DIR` and `QUARTZ_DIR/quartz`, skipping `__pycache__`,
  `node_modules`, `.pyc` and dot-files, plus the runtime's
  `manifest.json` beside `QUARTZ_DIR` when there is one: 12,911 files in 0.3 s
  in the container. On Windows the id is REMEMBERED between runs (#749,
  "Windows" below), because there the hash took seconds.
- **`deploy.sh`** compares the stamp with its own `$IMAGE` (plain string, no
  Python on the host) right after it finds the built site, for every
  destination; a missing, empty or different stamp runs `preview.sh
  --build-only` first — with `--non-interactive` and `--image` forwarded — so
  the image is built if missing and the workspace is remade with the waits
  and refusals #94 gives it. Not for `--reset-token`, which deploys nothing.
- **`deploy.py`** asks the same question in `ensure_base_url_and_rebuild`,
  the one place Netlify and Cloudflare decide to rebuild, so a deploy builds
  at most once; it is now asked with no site address too.

Measured with the fix, same scratch folder and sequence: the folder deploy
said "Plantoir has been updated since this site was built…", remade the
workspace, built, and published 82,253 bytes carrying the rule, in 13 s
(image layers cached); the next deploy built nothing ("0 file(s) updated",
2 s). Every site built before 1.9.2 has no stamp, so it is built once on its
next deploy — which is what puts 1.9.1's rules on Russell's sites.

### The first scheduled deploy after an update (a known limit)

A scheduled deploy's wrapper builds first only when `BuildFreshness`'s shell
twin says so, and that check does not read the stamp — by design. So on the
first scheduled run after an update the rebuild happens inside the
DESTINATION leg, through `deploy.sh`: a build that stops for a question is
recorded as `neededAnAnswer` and a build that fails as `didNotFinish`, naming
the destination, rather than as `buildNeededAnAnswer` / `buildDidNotFinish`.
The advice those outcomes carry (deploy it yourself) still recovers.
#136 already rejected a launcher exit code of its own for the rerun.
(Corrected with #768: this said the wrapper is written when a deploy is
SCHEDULED, so every one set before 1.9.2 kept its old text. Since #323 the
`--run-scheduled-deploy` process writes it afresh at the run.) Until #748
part 4 the folder's own launchers stayed old: the scheduled run did not
refresh them, so a run before a newer Plantoir had opened the folder once
used the `preview.sh` and `deploy.sh` last mirrored there, whose image
matched the old stamp, so this rebuild never happened at all. Since #748
part 4 (2026-11-13) the run brings the launchers and `.toolchain/` up to date
first (09 → "A scheduled deploy brings its folder up to date first (#748
part 4)"), so the first scheduled deploy after an update does rebuild here.

### Rejected

- **`--full-rebuild` on every toolchain change.** It would not have fixed
  this: it re-copies the scaffold from `/opt/quartz` of the workspace it runs
  in, and that was the old image. Measured on ADA1O: a plain build and a
  full rebuild each 4 s, so the cost was never the objection.
- **An image check copied into `deploy.sh`.** It would need
  `build_image_if_missing` and the remake's #94 waits copied too, and it
  would still leave hole (2): a current workspace uploading a site an older
  one built. Delegating to `preview.sh --build-only` reuses both.
- **Teaching `BuildFreshness` about the toolchain.** Two apps and the
  scheduled deploy's shell would each need it; the deploy itself is the one
  place every caller passes through.
- **A cache to clear.** There was none: no `.quartz-cache` in the workspace,
  and a build in the current image picked the change up without
  `--full-rebuild`.

### Windows

The same Python runs natively, so hole (1) does not exist there: `build_site`
reads the app's current `.toolchain` directly and `install_quartz_additions`
refreshes the persistent workspace by content. Hole (2) does: a deploy that
does not build uploads the old site. Closed in 1.9.3 (#749):

- **Every destination asks (#749 for the folder, #799 for all of them).**
  1.9.3's `Test-BuiltByThisToolchain` asked only the toolchain, and only in
  the `--to-folder` branch. Since #799 `deploy.ps1`'s
  `Get-WhyBuildBeforeDeploying` makes ONE call to the runtime's Python on
  `toolchain_paths.why_build_before_deploying(<course folder>, <the
  section's build folder>)`, which asks the preview's site, the toolchain,
  then the clock and the pages, and `Invoke-BuildFirstWhenAsked` acts on the
  answer before every destination. Its reading rule and its two call sites
  are in "On Windows (#799)" in the next section. ANY failure of the
  question still builds, with the toolchain's words. The call still
  redirects nothing: under `$ErrorActionPreference = 'Stop'`, Windows
  PowerShell 5.1 turns a native program's redirected stderr into a
  terminating error, which would have made a check that throws end the
  deploy with exit 1 instead of building. The Python silences its own stderr
  instead, and `test_launcher_rules.ps1` runs a check that throws, one that
  prints nothing and one that prints a word it does not know.
- **One rebuild, four reasons.** deploy.sh has two rebuild blocks (toolchain,
  then preview), and prints each failure line in both. `deploy.ps1` has ONE,
  `Invoke-BuildFirstWhenAsked`: the reason first, then that reason's two
  lines (preview, toolchain, pages or clock), then the ONE `preview.ps1
  --build-only`, the wait and the checks, since a build-only build answers
  every reason. `TheRebuildLinesAreDeploySHsWordForWord` takes deploy.sh's
  copies `Distinct().Single()` for that reason, and pins all four pairs.
- **The runtime is part of the identity.** The four roots do not cover the
  bundled runtime: Quartz's ROOT files (`quartz.layout.ts`, where patches
  land), `node_modules`, the vendored engines and Python itself are not
  hashed, so #764's move to Python 3.14.10, or a re-applied Quartz patch,
  would have left every site "built by this version". `toolchain_paths` now
  also hashes `QUARTZ_DIR.parent/manifest.json` (Windows: `runtime\
  manifest.json`), labelled `runtime`. Two honest limits: a
  `fetch-runtime.ps1` run with nothing to do does not rewrite the manifest
  (so nothing changes, correctly), and the manifest names only what it lists —
  an npm package moved without a pin in it would not show. Rejected: each
  `Enter-NativeRuntime` setting `PLANTOIR_TOOLCHAIN_ID` from the runtime —
  three launchers to keep in step, where one line in the shared Python
  covers them all. **The mac is unchanged by this, read from the code:** the
  container has no `/opt/manifest.json` (the Dockerfile copies none), and
  every mac workspace sets `PLANTOIR_TOOLCHAIN_ID`, so `current_toolchain_id`
  never reaches the hash there; the image TAG changes once because
  `scripts/` changed, as any shared-Python change does.
- **Course SETUP's folders are not the toolchain.** `support/example_content`,
  `support/example_course` and `support/skeletons` (top level of `support/`
  only; `_SUPPORT_NOT_BUILT_FROM`) are left out of the identity. Read by
  grep of every `SUPPORT_DIR` reader: only `setup_course.py` (and the
  image-only `check_runner_rules_against_the_site.py`) reads them; nothing
  `build_site.py`, `deploy.py` or `site_said.py` imports does, and the
  launchers' build path does not either, so a change to them cannot change a
  built site. They are most of `support/` by count, and the review measured
  why that matters (Lenovo 20QES70500, i5-8365U, 16 GB, Windows 11 Pro 26200,
  Defender on, runtime Python 3.14.10, folders untouched since October):
  `.toolchain\support` 12,655 files read in **105.8 s cold**,
  `example_content` alone 9,829 files in 91.9 s, everything else about 4.3 s.
  1.9.0 took no hash on Windows, so including them would have added that wait,
  silently, to the first build in EVERY working folder after the update — and
  again after each later update that changed any toolchain file, since the
  app's mirror skips unchanged files by size and time and they stay cold.
  (The first measurement here, 131 s over 13,029 files, was that cost.) On
  the mac nothing changes: every workspace sets `PLANTOIR_TOOLCHAIN_ID`, so
  the hash never runs; a build there run by hand without it would merely not
  rebuild a site when only those three folders changed — which no built site
  can show.
- **The id is remembered, because even the rest is slow to read cold.** With
  the three folders left out, the same machine: 499 files, 22.8 MB on a
  current `.toolchain` (warm: content hash **0.13 s**, stat walk 0.01 s);
  a folder last written 2026-10-16 and not read by this session (337 files,
  20.1 MB): **1.63 s** the first read, 0.12 s after. "Cold" is the best this
  PC allows without an administrator's tool to empty the file cache: the
  machine had been up since 2026-10-14, so a folder not read in this session
  may still have been cached, and another session may have read it; the
  runtime's `quartz` sources, which every build here reads, were warm. The
  cost is paid at the first build in a working folder after installing, or
  after an update that changed any toolchain file — not per session: a
  reboot alone costs a cache hit, because the fingerprint reads no files. So where
  `PLANTOIR_BUILD_ROOT` is set (Windows only; never in the container) the id
  is kept in `<build root>\.toolchain-id.cache` — one line holding a
  fingerprint, one the id. The fingerprint is a sha256 over every file's
  label, relative path, size and `st_mtime_ns`, plus the roots' ABSOLUTE
  paths (the scripts come from `.toolchain` or the folder itself,
  `deploy.ps1`'s `Enter-NativeRuntime`). Walked with `os.scandir` and
  `DirEntry.stat()`, which on Windows read the size and time from the
  directory listing (over the 13,029 files before the exclusion: 0.28–0.34 s,
  against 0.94 s for `os.walk` + `os.stat`); stat only, so a OneDrive file that
  is only in the cloud is not downloaded by asking. A hit costs **0.01 s**
  (0.40 s before the exclusion). The cache is written through
  `<name>.<pid>.tmp` and `os.replace`; any failure (another process reading
  it) is ignored and the id is worked out next time. **Racy-entry rule
  (git's):** it is not written while any file is younger than 2 s, so an edit
  in the same tick and to the same size cannot leave a stale id. The
  remaining false hit is a file changed to the same size AND the same mtime —
  a copy that keeps the time (`File.Copy` does) of a different file with the
  same length — which needs two builds of the bundle to collide to the
  nanosecond. Not measured: a working folder IN OneDrive (none exists on this
  PC, and copying one there would upload it); the stat walk does not read
  files, so it should not depend on that.
- **Not owed on Windows:** an image or workspace check (it has neither).
  `BuildFreshness` still does not read the stamp (the "Rejected" above);
  since #799 it reads the course folder's own time, the creation time and
  the clock guard and gives its reason (`WhyRebuild`): see the next section.
- **Netlify and Cloudflare** go through `deploy.py`'s
  `ensure_base_url_and_rebuild`, which until #768 looked for the workspace's
  `quartz.config.ts` at the literal `/tmp/quartz-builds/…`. Windows never
  has it, so until then its Netlify and Cloudflare deploys rebuilt on EVERY
  deploy (55 to 66 s), confirmed in 1.9.3's verify-deploy log (" Updating
  Quartz baseUrl to …" on a site whose address had not changed). It was
  deliberately not fixed with #749: the stamp makes a skipped rebuild safe
  for the toolchain and the runtime, but not for an edited page, which
  deploy.py did not ask about, and pointing it at `toolchain_paths.WORK_DIR`
  alone would have made a `deploy.bat` typed after an edit deploy the last
  build. **Done in #768 and #799:** deploy.py looks in `WORK_DIR` and asks
  the pages itself, and `deploy.ps1` asks before it, so a deploy of an
  unchanged site builds nothing on Netlify and Cloudflare too and a changed
  one builds once. (This bullet used to say "the assistant always builds,
  the scheduled wrapper asks its shell twin": both were the mac's shape, not
  Windows'. On Windows the windowless deploy and the scheduled wrapper built
  ALWAYS until #799; both ask now.)

## A deploy asks for itself whether anything changed (#768)

**A deploy reuses the last build of a section only when nothing has changed
since it was built, and builds again otherwise, however it was started.**
Russell's ruling, 2026-11-12, on #768: Deploy pressed in the app, a deploy
set for later, and `deploy.sh`, `deploy.ps1` or `deploy.bat` typed at a
command line, on either platform. The rule and its 30 cases are
`contracts/app-rules.json` → `buildFreshness.reuseTheLastBuild`; this
section is the reasoning.

### What was wrong

- **On the mac, the command line sent the last build.** Only the apps
  asked about the pages (`BuildFreshness`). `deploy.sh` asked about the
  toolchain (#746) and a preview's build, so `./deploy.sh ICS3U 1` after an
  edit deployed the previous build and said it had succeeded.
- **After a DELETED page, it kept the page (#741).** Seen at the v1.9.1
  gate: a page and its `.ggb` removed from a course, `deploy.sh` run, and the
  first Netlify redeploy still served the page.
- **On Windows every Netlify and Cloudflare deploy rebuilt.** `deploy.py`
  looked for the build's `quartz.config.ts` under the literal
  `/tmp/quartz-builds`, and Windows builds into `builds\<id>\work`, so the
  address check never found it: 55 to 66 s per deploy on a Lenovo
  20QES70500. Windows was safe from the mac's fault only because of this
  one, which is why the path fix alone was rejected (#749's review).

### The rule, part by part

Each part is in every reader, and each one errs toward building: a needless
build costs a minute, a reused stale one publishes last week's site.

1. **The reference** is the start of the build that made the site
   (`.build-started`, #265), or its front page when that is earlier or there
   is no marker. Unchanged.
2. **Folders count, and the course folder itself.** A folder's time changes
   when an entry in it is created, removed or renamed, and nothing else shows
   a deletion or a rename. The plan counted files only; its review measured
   (APFS) that a files-only check reuses after a page deleted in a subfolder,
   a page deleted or renamed at the top of the course, a folder renamed, and
   a page moved into `.trash`, which is how Obsidian deletes. The apps
   already counted folders, by accident of `FileManager.enumerator` and
   `Directory.EnumerateFileSystemEntries`; neither counted the course folder,
   so a page deleted at the TOP of a course reached them too.
3. **The later of the modification time and the change time.** A file copied
   in with its old modification time kept is invisible to every reader of
   modification times, folders or not: a restore from a backup moved into
   place, a Finder copy, `cp -p`, `rsync --inplace`, a sync service writing
   another computer's time. The change time cannot be set by any copy. On
   the mac: `-cnewer` in shell, `st_ctime_ns` in Python,
   `.attributeModificationDateKey` in Swift. **On Windows the CREATION time
   is read instead** (`st_birthtime_ns`, Python 3.12 and later), not Windows'
   own change time: a build there hard-links the course's Media into its
   build folder (`_ensure_media_symlink`), and making a hard link changes
   each picture's change time, so every deploy would build again. The cost:
   a file overwritten in place and given back its old time is not seen on
   Windows (`knownLimitOn` in the contract).
4. **Hidden entries are skipped by their NAME**, with everything under them:
   `.merged_output`, `.obsidian`, `.trash`, `.publish_state`, the site
   markers. The scheduled shell used `-not -path '*/.*'`, which matches the
   whole path, so in a working folder kept under a hidden folder of its own
   every entry was skipped and the answer was always "reuse" (measured by
   the review). Both shell readers now use `-mindepth 1 -name '.*' -prune`.
5. **A reference later than now means build** (the clock guard). A clock
   that was ahead when the site was built, set by hand or corrected later,
   would otherwise hide a change made since. **It holds only while the build
   is still dated later than now** (the implementation review's M2, measured:
   a build dated 2 s ahead, then an edit; asked at once every reader said
   `clock`, asked 2.5 s later every reader reused). Anything changed while
   the clock reads earlier than the build's date (a page edited, deleted or
   renamed), and deployed after real time has passed that date, is sent as
   last built by every reader: no time a reader can see is later than the
   build's. A deploy, or Deploy pressed, while the build is still dated ahead
   rebuilds and closes the window. Recorded in `knownLimits` as a decision; a
   fingerprint that needs no clock is a later piece
   ([#800](https://github.com/russellgordon/plantoir/issues/800)).

   **Re-measured for #800 on 2026-11-14** (stack11, Apple M4 Pro, APFS,
   macOS 26.6), before anything was built for it: a build dated 2 s ahead,
   then an edit, a deletion or a rename; asked at once both
   `toolchain_paths.why_build_before_deploying` and deploy.sh's cut-out reader
   say `clock`, asked 2.5 s later both reuse, three of three. What the later
   piece can start from: a file and a folder stat'ed inside the website
   builder (virtiofs bind mount) and on the host give the same size and the
   same modification and change times to the nanosecond, but different
   inodes (748865 inside, 381942590 outside), so a digest of the walk must
   leave the inode out; BSD `stat -f %Fm` prints seconds and nine fractional
   digits for every time, whole seconds included (`1767243600.000000000`),
   which is Python's `st_mtime_ns` with a point in it, so deploy.sh can
   compute the same text with no host Python. **Why #800 was not built in
   the v2.0.0 batch with #829 and #904:** it is a writer (the build, inside
   the builder) and five readers in four languages (toolchain_paths,
   deploy.sh, the scheduled shell, `BuildFreshness` in Swift and in C#), with
   a new case shape (real time passing the build's date) in two harnesses,
   and Windows' #799, unmerged then, was rewriting the same walk
   (`BuildFreshness.ChangedSince`, `test_build_freshness_reuse.py`). #799 has
   no fingerprint of its own: it is this rule on Windows. #799 has landed
   (it is in dev since d75c36543), so #800's digest is to be computed in
   that same walk, by each reader.

   **What a teacher sees while the limit stands:** the deploy reports
   success and students get the last build's pages. It needs a clock that was
   AHEAD while the build was made and later went back (set by hand, or
   corrected by the network after it ran ahead); a synced, restored or
   `cp -p` file is still caught, because its change time is local and
   current. **Parity the digest owes beyond the time format** (the #829/#904
   implementation review): the walk order and the Unicode form of file names
   must match between BSD `find` and Python, since APFS keeps a name as it
   was written. Sized by that review at about 8 to 10 agent-hours on the mac
   and 4 to 5 on Windows.
6. **Changed means strictly later.** A save at the very instant the build
   started reads as built, as before.

`[ -nt ]` is not used for any of it: the mac's `/bin/bash` is 3.2, whose
`-nt` compares whole seconds (measured 2026-11-12, two files 50 ms apart:
not newer), so a marker a fraction of a second after the page read as not
newer. `find -newer` compares to the nanosecond. The scheduled shell's
marker-against-page test moved to `find` too.

### Who asks, and in what order

| Reader | Where | Reads the stamp |
|---|---|---|
| `toolchain_paths.why_build_before_deploying` | deploy.py (both platforms); on Windows also deploy.ps1 before every destination and the scheduled wrapper (`TaskScheduling`), both through the same few lines of Python (`BuildBeforeDeployingQuestion.PythonLines`) | yes |
| `why_this_deploy_builds_first` (`site_carries_preview_client`, `site_was_built_by_this_toolchain`, `pages_or_clock_ask_for_a_build`) | deploy.sh, every destination | yes |
| `BuildFreshness.whyRebuild` / `WhyRebuild` | the Deploy button, the windowless assistant and MCP deploys, on both platforms | no |
| `ScheduledDeploy.oneShotCommand`'s shell | a deploy set for later, on the mac | no |

Every reader asks about a preview's site first: it is not a site to deploy
whatever else is true, and a preview never stamps its site or leaves a start
marker, so until the implementation review (M1) a section only ever
previewed and then typed into `deploy.sh` was said, on the console and on
the trail, to have been built by an earlier version. Then the toolchain: its
rebuild covers a changed page as well, so there is one build at most, and
its words are the more surprising.

**A course folder that is itself a link is read through it** (the review's
M3): the build follows it, so every reader must. BSD `find` given a link
stops at it, and `FileManager`'s enumerator does not descend into one, so
deploy.sh, the scheduled shell and the app all reused after an edit behind
it while deploy.py built. Both shell readers use `find -H`, and the app
walks `resolvingSymlinksInPath()` of the course folder. **The link's own
times are read as well** (the fix review's M1): reading through the link
alone lost the one signal the old readers had, so a linked course pointed
at another folder made before the build reused in deploy.sh, the scheduled
shell and the app, and the build would have sent that folder's pages. Each
shell reader asks `find` twice on the course folder, with `-H` and without;
Python adds `os.lstat`; the app reads the unresolved path too. The same
holds one level down: a section folder that is a link and is POINTED at
another folder changes the link's own times, which the walk reads as an
entry, so it builds; what is not seen is a change BEHIND such a link. **On
Windows a JUNCTION inside the course IS followed**, by both Windows readers:
measured by the #799 plan review with the runtime's Python 3.14.10
(`os.path.isjunction` true, `islink` false, and `os.walk` descends into it),
and the app's walk does the same so the two agree; a symbolic link is not
followed there either. Following one errs toward building. **A junction that
leads back into the course ends only in the APP's walk**, which keeps a set
of the folders it reached through junctions. The shared Python has no such
guard (`os.walk` in `something_in_the_course_is_newer`): measured by #799's
review with Python 3.14.10, one `back -> course` junction walked in 0.37 s,
and two did not end in 90 s (it grows exponentially), so `deploy.ps1`,
`deploy.py` and the scheduled wrapper would hang on such a course rather than
answer. A known limit of the shared reader, left to its own issue: #799
changes no shared Python. A teacher's course is unlikely to hold a junction
loop, but a scheduled run that hangs has nobody watching it. **A symbolic link INSIDE the
course is still not followed by any reader** (`knownLimits`): a section
folder kept elsewhere and linked in reads as built after a change behind
it, while the build follows it. `Media` is not such a link: it is a real
folder of the course, and the link `content/Media` exists only in the
build's own folder, so a changed picture is seen where it is. The app's walk
judges hidden by the name, as the others do; `.skipsHiddenFiles` also skipped
an entry carrying the Finder hidden flag, which a Windows file's hidden
attribute becomes on a shared drive (L1).
`deploy.sh` asks **before** `link_course_build_output` moves a built site
out of a course that still holds one, because the move puts a link in the
course folder and changes its time while nothing students see has changed;
the answer is acted on after the preflight, which refuses a section never
built first, as before. A deploy given no destination runs once per saved
leg (#668): each leg asks, the first builds, the rest reuse.

**deploy.py on the mac is a backstop that is not asked.** `deploy.sh` has
asked on the host, and passes `PLANTOIR_PAGES_ALREADY_ASKED=1` on its
`docker exec`, so deploy.py asks only the toolchain and the address there.
The walk itself is cheap inside the website builder (below); the reason is
the second clock. Colima's VM keeps its own time, which can fall behind the
Mac's after a sleep, and the clock guard and the page times would then be
read against it. On Windows deploy.py runs natively and asks everything.

### The trail

One event, `site built again before deploying`, with one line per reason
(`activityTrail.mustRecord`, `whyWords`). The words say what the reason WAS
(the review's H3: `needsRebuild` was true for a first build, a preview's
build and an unreadable front page as well as a changed page, and the plan
would have written "something in the course had changed" for all four).
The toolchain line is Russell's, approved on #748. Writers, one line per
build: `deploy.sh` through `note_on_the_trail` after `preview.sh
--build-only` returned 0 (toolchain, pages, clock, and preview for a folder
deploy that rebuilt a preview's site), so a deploy typed in Terminal is
recorded; `MultiDestinationDeployRunner` for the app's own build first,
with `BuildFreshness.whyRebuild`'s reason; the scheduled wrapper prints
`PLANTOIR_BUILT_BEFORE_DEPLOYING: <reason> <course>/<section>` and the app
writes the line from the run's log (`BuiltBeforeDeployingReport`). deploy.sh
does not print the marker, or a run the app watched would be written twice.
deploy.py writes nothing: on a Mac it cannot reach the trail, and there it
builds only for an address or a preview's site.

**On Windows (#799)** every writer is the code that ran the build, and writes
after its build went through: `deploy.ps1` (`Invoke-BuildFirstWhenAsked`,
through the guard block's `Write-TrailLine`, for preview, toolchain, pages
and clock, every destination); `MultiDestinationDeployRunner` after the
Deploy button's build first (through the pure `TrailLineAfterBuild`, after
the cancel and failure checks); the windowless deploy (`AssistWorkspace`)
after its own build; and the scheduled wrapper after its build, through a
copy of `deploy.ps1`'s `Write-TrailLine` pinned byte for byte. No marker is
printed on Windows: the wrapper writes the line itself, because the app is
closed while it runs and nothing reads a log afterwards. One line per build
holds because each later asker finds the build current: the app or the
wrapper builds, then `deploy.ps1` asks, reuses, and writes nothing. When the
app reused but `deploy.ps1` finds `toolchain` (the app does not read the
stamp: the two `inTheApps` cases), `deploy.ps1` builds and writes the one
line.

### A workspace that does not name its toolchain (#748 part 3)

A workspace made without `PLANTOIR_TOOLCHAIN_ID=<its image's tag>` (by hand,
or by a `verify.sh` older than #746) stamps every site it builds with the
hash of the toolchain files instead, so `deploy.sh` found the stamp wrong and
built again on every deploy. `preview.sh` and `setup.sh` now remake such a
workspace once (`workspace_names_this_toolchain`, reason `toolchainId` in
"folder set up again"'s `whyWords`), as the LAST of the remake reasons, so
any other remake puts the name right as well and a stand-in made for another
reason (verify.sh's open-addresses workspace) still remakes for that reason. No
teacher's workspace can lack it: the launchers have set it since 1.9.2.
Windows has no workspace and nothing to do.

### What was measured

On an Apple M4 Pro, macOS 26.6, APFS, warm, the worst case (nothing changed,
so every entry is read), SPH3U's example course copied 1, 10 and 60 times
(335, 3,350 and 20,100 files and folders), best of five:

| Entries | Python, host | `find`, host | Python in the website builder, over the courses mount |
|---|---|---|---|
| 335 | 0.9 ms | 4 ms | 3.5 ms |
| 3,350 | 10.0 ms | 12 ms | 35.4 ms |
| 20,100 | 68.4 ms | 59 ms | 304.1 ms |

The website builder was Colima's VM (Ubuntu 24.04, kernel 6.8, aarch64),
the walk run in a throwaway container from `quartz-teacher:dev-test`. A
file's modification and change times read through the mount are the host's,
to the nanosecond (measured on one file), so the change time can be trusted
there. Against a rebuild of a minute the question costs nothing.

**On Windows (#799)**, Lenovo 20QES70500, i5-8365U, 16 GB, Windows 11 Pro
26200, NTFS, Defender real-time protection ON, runtime Python 3.14.10,
2026-11-13. SPH3U's example payload copied 9 times under `%TEMP%`: 2,880
files and 135 folders, 3,015 entries; nothing changed (every entry read):

| Reader | First | Best of 5 |
|---|---|---|
| `something_in_the_course_is_newer` (Python, `os.stat` per entry) | 125 ms | 122 ms |
| `BuildFreshness`'s walk (C#, each entry's own record, `FileSystemInfo.Refresh`) | 170 ms | 150 ms |
| the same walk with the directory listing's copy of the times | 26 ms | 25 ms |
| `deploy.ps1`'s whole question as a teacher pays it (Python start, import, the toolchain id from its cache, the preview scan of a 301-page `public\`, the walk) | 235 ms | 210 ms |

The same question after one page was edited (the walk stops at the first
newer entry): 228 ms, so most of it is the Python start, the id and the
preview scan. "Cold" cannot be had on this PC without an administrator's
tool to empty the file cache; the proxy is the first read of a tree this
session had not read: a test working folder's
`.toolchain\support\example_content`, last written 2026-10-28, 10,413
entries: Python 702 ms the first read, 258 ms after; the C# walk, run after
it, 641 ms then 600 ms (listing times: 89 ms, then 48 ms). About 10 to 15
times the mac's 10 ms for 3,350 entries, and still a quarter of a second
against a build of 12 to 74 s (below).

`verify-deploy.ps1` carries the Windows counterpart of verify.sh's proof
(#799's leg): nothing changed builds nothing and leaves the deployed files
byte for byte; a page added builds once and leaves ONE trail line; deleted,
it builds once and leaves the folder; the next deploy builds nothing; and on
Netlify and Cloudflare a second deploy straight after builds nothing.

`verify.sh` proves end to end that counting the course folder does not make
every deploy build: a folder deploy with nothing changed builds nothing and
leaves the deployed files byte for byte as they were; a page added builds
once and is deployed; the page deleted builds once and leaves the site
(#741); the deploy after that builds nothing. It also proves #748 part 1:
an image is made from the run's own with the tick-box rule taken out of
`/opt/support/…/tasks.scss` (`docker commit`, seconds), `preview.sh` makes
the folder's workspace from it and builds there, and a plain folder deploy
must remake the workspace (`PLANTOIR_FOLDER_SET_UP_AGAIN: update`) and
publish the rule. Until then the check planted an old stamp and stylesheet
in the CURRENT workspace, which a rebuild inside the old workspace (#746's
own bug) would have passed, because `build_site.py` re-copies `tasks.scss`
from the image on every build.

### Known extra builds, each once

- A hidden file or folder created, removed or replaced in ANY folder of the
  course (`.publish_state`, `.netlify_sites` or `.cloudflare_sites` at the
  top the first time, a `.DS_Store` Finder writes in `notes/`, an editor's
  swap file), and the first deploy after a built site is moved out of a
  course that still held one: that folder's own time changes.
- A Finder tag, a quarantine flag, a sync service's own marks, or macOS
  noting when a file was last opened: each changes a change time.
- Preflight's rewrite of `course_config.json` when it discovers a new item
  (the paragraph near the top of this page): unchanged.
- A Netlify or Cloudflare build by `deploy.sh` whose address is not the
  destination's is built again by deploy.py for the address. That happens
  today and is not a stale path; named so a reviewer does not find it again.
  The same on Windows after `deploy.ps1`'s own build.
- **A course that deploys to TWO web hosts builds once per host on EVERY
  deploy, even with nothing changed** (Russell's ruling on #799, 2026-11-13:
  each site carries its OWN address, and the cost is accepted). Each leg is
  built for its own address, Netlify's or Cloudflare's (or that host's own
  custom domain), so the next leg finds the other address baked in and builds
  for its own. Measured by #799's third review (three deploys of a Netlify
  course with a Cloudflare destination too, nothing changed): 1, 3 and 5
  builds in all, against 1, 2 and 3 before #799, when the second leg rebuilt
  every time but for an address it never got, so the Cloudflare site
  carried the Netlify address. So it is one build more than before per
  unchanged deploy, scheduled nights included. What that costs, on the
  Lenovo 20QES70500 (i5-8365U, 16 GB): the one extra Cloudflare rebuild
  measured at the director's gate (`verify-deploy.ps1`'s log) took 69 s, and
  a section's rebuild here takes 12 to 74 s (the measurement below: 74 s the
  first time, 12 s the second). No other figure was measured.
  `verify-deploy.ps1` settles each host with one deploy and then asserts that
  a second builds and uploads nothing, on every run (#917).
- **Measured on Windows (#799):** a real native build (`preview.ps1
  --build-only`, a course of 21 pages and a picture, the Lenovo above, 74 s the
  first time and 12 s the second) writes NOTHING inside the course: asked at
  once and 5 s later, after a first build and after a second one, the answer
  was `reuse` and no entry, the course folder included, was newer than
  `.build-started`. The first FOLDER deploy of a course makes
  `.publish_state` at its top (`Record-PublishedPages`), which changes the
  course folder's own time, so the deploy after it built once (22 s, with
  one trail line) and the next reused. That is the first item of this list,
  measured; it happens once in a course's life, as `.netlify_sites` and
  `.cloudflare_sites` do the first time deploy.py writes them.

### On Windows (#799)

What Windows built of the rule, and the choices a reader of the code cannot
see the reason for.

- **`deploy.ps1` reads a POSITIVE answer.** The Python prints one word, and
  only `reuse` with exit 0 reuses; `preview`, `toolchain`, `pages` or `clock`
  is that reason; anything else (nothing printed, `failed`, a traceback, a
  word it does not know, a Python that would not start) builds with the
  toolchain's words, which is what #749's check said for a failure. The
  issue's "only an empty answer reuses" was REJECTED: an empty stdout is
  also what a Python that died after replacing `sys.stdout` prints, the one
  way a failure could read as reuse. `sys.stdout.flush()` comes before
  `os._exit`, which does not flush. Read only by Windows' own code; nothing
  shared changed.
- **A site with files and no front page** (`neverBuilt`; the preflight has
  already refused an empty one) is asked the preview's client FIRST, then
  deployed as it stands only if this toolchain stamped it, as deploy.py's
  `why_this_deploy_builds_first` maps it. The plan mapped it to the stamp
  alone; its review (M1) found that would have reused a preview's pages on
  the folder path, which 1.9.3 refused. `test_launcher_rules.ps1` has the
  case, and it fails on the plan's snippet.
- **Two call sites, one function.** `Invoke-BuildFirstWhenAsked` is called at
  the top of the folder branch and at the top of the native run, right
  after `Enter-NativeRuntime` and BEFORE any token is put in the
  environment, so a build and its node processes never inherit a deploy
  token (the review's M3; the stand-in build in `test_launcher_rules.ps1`
  prints what it inherited, and it is empty). REJECTED: one call before the
  branch, which would build for a minute and then meet a token refusal;
  asking early and acting late as deploy.sh does, which deploy.sh needs only
  because it moves a built site out of the course in between, and Windows
  has no such move. Nothing between the two places writes inside the course.
  The refusals that follow a rebuild ("still carries the preview's live
  updating", "has not appeared") therefore reach Netlify and Cloudflare
  deploys too, as deploy.sh's always did.
- **The app's reader** is `BuildFreshness.WhyRebuild` (reasons `neverBuilt`,
  `frontPageUnreadable`, `preview`, `clock`, `pages`), with the pages and
  clock half public as `ChangedSince(course, reference, now)`, the one walk
  (the Coverage tab, #811, reads it too). `ReuseTheLastBuildTests` builds
  every contract case on the real clock with 50 ms steps (a port of
  `freshness_cases.py`, JUNCTIONS for the links, since this PC and most
  teachers' have no Developer Mode) and runs 28 of 29, the knownLimit case
  skipped by name and pinned so; the two linked-course cases also run
  through the runtime's Python on junctions, which the Python suite cannot
  make here. Against 1.9.3's reader five cases went red: the top-level
  delete and rename, the folder renamed, the clock, the link re-pointed.
- **Each entry's own times, not the listing's.** The walk reads each entry
  with `FileSystemInfo.Refresh` (one GetFileAttributesEx) rather than the
  copy the directory listing carries. The listing is six times cheaper (25
  ms against 150 ms for 3,015 entries) and agreed in 22 of 22 probes of a
  file written while held open, but a directory entry's copy is NTFS's to
  update when it chooses, and a lag is the stale direction; 150 ms once per
  Deploy is not worth that. A later piece may revisit it with that number.
- **NTFS tunnelling, measured.** A file DELETED and written again under its
  name within 15 s is given its old creation time, so with its modification
  time set back the file itself reads as unchanged and only its folder's
  time shows it (`APictureDeletedAndWrittenAgainIsCaughtByItsFolderAlone`
  pins that, so a "files only" simplification fails loudly). A copy MOVED
  over it (`MoveFileEx` with replace, which is `os.replace` and the
  contract's `replaceKeepingItsOldTime`) keeps its own new creation time: no
  tunnelling on that path. The issue said the opposite; it holds for the
  delete-and-create path only.
- **A folder that cannot be listed counts as changed** in the app's walk
  (#799's review, L2): an access-denied folder inside the course answers
  `pages`, because passing it over would deploy the last build's copy of it
  (`AFolderThatCannotBeListedCountsAsChanged`, which fails on the code before
  it). The shared Python reads it the same way since #870
  (`something_in_the_course_is_newer` gives `os.walk` an `onerror`;
  `AFolderNobodyCanListCountsAsChanged` in
  `scripts/test_build_freshness_reuse.py`), except that a folder which is
  not THERE is passed over: its parent's time shows it went. The Mac's three
  readers do the same since #870: `deploy.sh`
  (`pages_or_clock_ask_for_a_build`) and the scheduled deploy's shell
  (`ScheduledDeploy.oneShotCommand`) build when their `find` FAILS, which is
  the only way `find` says it passed a folder over, and
  `BuildFreshness.newestChangeDate` gives the enumerator an error handler and
  answers `Date.distantFuture`. A hidden folder that cannot be listed is not
  one, and neither is a course folder that is not there
  (`ReuseTheLastBuildTests.testAFolderThatCannotBeListedCountsAsChanged`,
  `DeploySHAsksTheSameQuestion.test_a_folder_that_cannot_be_listed_is_a_change`).
  The shared case is "a folder that cannot be listed" (`denyListing`); a
  runner that is root, or over SSH an administrator on Windows, skips it and
  says so. Reach is low: the teacher's own course and a denied ACL. A junction whose TARGET is gone
  is not such a folder: it is an entry with its own times, read like any
  other, and is not walked (`ADanglingJunctionInsideTheCourseIsNotAFolderThatCannotBeListed`;
  the fixes review measured it making every Deploy build before), as
  `os.walk` passes it over.
- **A question that FAILED is recorded with the toolchain's words.** A Python
  that would not start, a traceback or an answer nobody knows builds, and the
  trail line then says "Plantoir had been updated since it was last built":
  deploy.sh's choice for the same failure, inherited (#799's review, L3). The
  words can say an update where there was only a failure; the build itself
  is the safe direction.
- **A folder destination with `--logout` or `--reset-token` is refused**
  (Russell's ruling, 2026-11-13, after #799's two reviews). The flags clear
  a saved sign-in and deploy nothing. Until #799's first review the folder
  branch ran for them anyway, and once its question was guarded "not for
  --reset-token" it mirrored a preview's pages and said "Deployed." (on 1.9.3
  the same command refused or rebuilt, because the preview check there was
  not guarded; on the mac `deploy.sh` mirrored and cleared nothing, until
  #914). The
  first fix sent them on to the token code instead, which cleared the PC's
  NETLIFY token for a folder course, even one whose web destination is
  Cloudflare, so a scheduled deploy of another course to Netlify would stop
  for its token next morning (the fixes review, M1). Now a typed
  `--to-folder`, or (with no `--target`) a course whose MAIN saved
  destination is a folder, with either flag and with `--non-interactive` or
  not, prints `launcherFlags.deployExtras` "--logout" -> `refusedWithAFolder`
  word for word and exits 1: nothing copied, nothing cleared, and no
  "Deploying to ..." line (the saved destination's line is no longer printed
  before a sign-out at all, the review's L1). A purely web course signs out
  exactly as before, and so does one whose folder is only an ADDITIONAL
  destination, because with either flag the launcher looks only at the main
  one (`savedDestinations.note`). The folder branch keeps `-not $RESET_TOKEN`
  as a belt. **The mac matches since #914**: `deploy.sh` refuses the same
  routes in the same words, and prints no "Deploying to ..." line before a
  sign-out (`scripts/test_deploy_sh_destination.py`). `test_launcher_rules.ps1` has seven refusal rows (each red on
  the code before) and four sign-out rows that still clear a token.
  REJECTED: dropping the condition only (it still mirrors under a flag that
  deploys nothing), and clearing the token `--target` names (it clears one
  the course never uses).
- **A Cloudflare deploy of an unchanged site built every time, for its
  ADDRESS, not its pages.** The director's plain `verify-deploy.ps1` found
  it at #799's gate: "a second Cloudflare deploy with nothing changed built
  again" took 69 s, while Netlify's second deploy built nothing in 5 s.
  - **What happened:** `deploy.ps1`'s question answered `reuse`. Then
    `deploy.py`'s address check found the build's `baseUrl` was the NETLIFY
    address, and rebuilt "for production".
  - **Why:** `build_site.resolve_section_domain` read the Netlify record
    before the Cloudflare one, whatever the course deployed to. This course
    had both records, as any course deployed to both, or moved from
    Netlify to Cloudflare, has. The rebuild resolved the same Netlify
    address again, so every Cloudflare deploy rebuilt, and the live
    Cloudflare site's social cards named the Netlify site.
  - **Reproduced offline,** with a real native build of a scratch course
    carrying both records: the build said `Set Quartz baseUrl ->
    "...netlify.app"`, then `deploy.py for ...pages.dev -> REBUILDS`.
  - **Fixed in the shared Python, in two parts:**
    - The PRIMARY destination's record is read first, so a Cloudflare course
      gets its `pages.dev` address.
    - `deploy.py` hands its own rebuild the destination's address in
      `PLANTOIR_DEPLOY_BASE_URL`, set on that one build only, so a rebuild
      for an address comes out with that address. That includes a Cloudflare
      leg of a Netlify-primary course; such a course still rebuilds once per
      leg for the address ("Known extra builds").
    - **The address a leg is built for is its OWN CUSTOM DOMAIN when the
      course records one** (`deploy.leg_custom_domain`, which asks
      `custom_domains.for_destination`, the one Python reader since #904:
      `custom_domains.sections.section<N>[<leg's type>]`, or the older bare
      string for the primary alone, as `contracts/file-formats.json` →
      `customDomainReading` says), else the
      service's host. #799's third review measured why (H1): Cloudflare's
      record only ever names `<project>.pages.dev` (a custom domain lives in
      the project's own `domains`, which nothing here reads), so the first
      fix rebuilt a Cloudflare course with a custom domain as `pages.dev`
      and its sharing cards, sitemap and feed dropped the teacher's domain.
      Netlify's `ssl_url` IS the custom domain once it is attached on
      Netlify's side (by reading; not measured, no credentials), so a
      Netlify course was mostly spared, but a recorded domain that differs
      from Netlify's primary one (apex against `www`) now wins, because it
      is what Plantoir links to. The same address names the Netlify site's
      own links on the way up (`own_host`). The variable is used as given,
      whatever its shape, because it is already the leg's right address.
      It cannot break `quartz.config.ts`: `patch_quartz_base_url` writes it
      through `typescript_string` (#871), which escapes a quote, a backslash
      and a line break (`test_typescript_strings.py` →
      `test_the_base_url_reads_back_and_is_replaced_whole`). **Rejected: a
      host-name shape check** (letters, digits, dots, hyphens, an optional
      port; the third review's L2), which resolved a value it refused as if
      the variable were unset. The fourth review measured what that did
      (M1): for the SECOND destination of a two-host course, a Cloudflare
      domain of `cours.école.ca` (a Unicode domain, as a French-language
      school types it) or `c.school.ca.` (a trailing dot) fell through to the
      records, which follow the primary, so the Cloudflare site went out
      carrying the NETLIFY address and rebuilt on every deploy. A value with
      a path (`school.ca/cs`) was refused the same way. Punycoding the
      domain was not taken either: Quartz would then write the `xn--` host
      in `og:image`, valid but not the address the app links to.
  - **Measured after the fix,** with the same reproduction: the build sets
    `pages.dev` and `deploy.py` reuses, and a Netlify course still builds
    with, and reuses, its `netlify.app` address.
  - **Tests:** six new shared tests in `test_build_site_domain_resolution.py`
    and `test_build_freshness_reuse.py` fail on the old code. The first file
    imports nothing new: it reads `deploy.py` as text. `verify-deploy.ps1`
    now also reads each live site's `og:image` host and requires it to be
    the site's own. Since the fourth review, `test_build_freshness_reuse.py`
    → `EachLegCarriesItsOwnAddressOverRepeatedDeploys` drives the real
    `publish_to_cloudflare` and `ensure_base_url_and_rebuild` over three
    unchanged deploys, the services stubbed and the rebuild stood in for by
    `build_site.resolve_section_domain` with the variable set: a Cloudflare
    course with its own domain builds nothing and keeps it (red on
    66dec8fc2's `deploy.py`: one rebuild, for `pages.dev`), and a second
    destination with `cours.école.ca`, `c.school.ca.` or a path builds once
    for its own address and reuses it (red with the shape check: three
    builds, each for the primary's address). That file already imported
    `deploy`; it now imports `build_site` too, which the image carries and
    `test_build_site_domain_resolution.py` imports inside it.
  - **The mac, by reading only (not measured on a Mac):** it has the same
    fault, because it runs the same `resolve_section_domain` and the same
    `ensure_base_url_and_rebuild` inside the website builder. So a mac course
    deploying to Cloudflare with a Netlify record rebuilt on every Cloudflare
    deploy too. `verify-deploy.sh` asks no "second deploy builds nothing"
    question, so it could not see it.
- **Hidden is the NAME**, never the attribute: the walk skips no attribute (a
  default `EnumerationOptions` skips Hidden and System, the #272 trap), and
  a folder given the Hidden attribute without a dot is read (a Windows-only
  test, proven to fail with the attributes skipped). Not proposed as a
  contract case: it would oblige the mac to make a Finder-flag fixture for a
  rule its readers already follow.
- **Every way of deploying asks, on Windows as on the mac.** The windowless
  deploy (`AssistWorkspace.Deploy`, the assistant without a window and
  `plantoir-mcp`) built ALWAYS until #799; it asks `WhyRebuild` now, as the
  mac's `AssistSiteWork.deploy` does. The deploy set for later (the Task
  Scheduler wrapper, `TaskScheduling.WriteWrapperScript`) built always too
  ("Build first, always"); since Russell's ruling of 2026-11-13 it follows
  #768: it asks the runtime's Python with the same lines `deploy.ps1` asks
  (pinned byte for byte), builds when the answer is not a plain `reuse` and
  when there is no front page, and writes the trail line itself. A night
  that reuses runs no build, so it captures no folder findings: the record
  the last build left still describes the site being deployed, and stays.
  **Measured for real** (#799's review asked): the generated wrapper run
  three times by hand against a scratch working folder, the real launchers,
  the runtime's Python and NO `PLANTOIR_TOOLCHAIN_ID`, as in production, one
  folder destination, nothing registered with Task Scheduler. Night 1 built
  (`neverBuilt`, 120 s), night 2 built ONCE MORE for the pages (34 s),
  because night 1's folder deploy made `.publish_state` at the course's top,
  and night 3 reused (6 s, no trail line). Each build left one trail line,
  and `deploy.ps1` after the wrapper never built. So the wrapper names the
  same toolchain as `deploy.ps1`, and a course's second night pays the
  `.publish_state` build once, as "Known extra builds, each once" says.
  REJECTED for the wrapper: `BuildFreshness` (the app is closed while it
  runs) and leaving the build to each `deploy.ps1` leg (the wrapper's build
  is where the folder findings and the "needed an answer" outcome are
  captured, and moving them would change what a teacher is told in the
  morning).

### Rejected

- **Files only** (the plan): misses deletions and renames, which is #741.
- **The modification time alone**: misses a file overwritten with its old
  time kept.
- **Windows' change time**: hard links make every deploy build (above).
- **`-not -path '*/.*'`**: the whole path, not the name (above).
- **An environment variable from the app saying the pages were checked**
  (the issue's first idea): a deploy typed by hand has no app to set it.
- **`deploy.sh` asking the website builder (`docker exec … python3`)**: a
  folder deploy need not start it at all, and the question costs
  milliseconds on the host.
- **Asking in deploy.py only**: a folder deploy on the mac never enters it.
- **A fingerprint of every file's bytes**: exact, but it reads every
  picture on every deploy, and the apps and the scheduled shell compare
  times.
- **#748 part 2's console marker read by the app, for every writer**: it
  reaches the trail only when the app ran the launcher, so the deploy typed
  in Terminal, the case #768 is about, would leave nothing. Only the
  scheduled wrapper, which the app reads afterwards, uses a marker.

## Printable pages: what the build does (#454, v1.6.0)

The site side is [06 → F](06-quartz-customizations.md#f-additions-installed-every-build-printable-pages-454-v200);
the build's share is four steps, all in the ALWAYS section so every existing
section picks them up on its next build:

1. **`install_quartz_additions`** (beside `install_patched_backlinks`) copies
   `support/quartz/**` into the section's Quartz copy where the bytes differ.
   Read only from `SUPPORT_DIR`, so verify.sh's `check_baked` proves the image.
2. **`_resolve_print_settings_of_pages`**, after the How I Teach sweep and
   BEFORE the folder checks, reads every processed page's `printable` and
   `printPdf` with python-frontmatter. A `printPdf` that resolves against the
   course's Media folder (`page_features.resolve_print_pdf`, by the folder's
   own listing, without regard to capitals) is rewritten to the folder's
   spelling; one that does not is taken off the build's copy and becomes a
   `printPdfNotFound` fact, so the folder check says it where every folder
   problem is said (review S3 — a console line is where a teacher using the
   app never looks). It never refuses a build: one attachment must not stop a
   site, and refusing would break the preview the teacher is using to fix it.
   It also counts the pages that need the print engine.
3. **`page_features.install_gated_assets`** puts `/opt/vendor/pagedjs` into the
   section's `quartz/static` when that count is above zero, and takes it out
   when it is zero (one plain line: "This site carries the print layout for 2
   pages.").
4. **`print_settings.write`** writes `quartz/plantoir_print.json` (the corners
   from the course's `print_*` settings, the words, the rules; a club's file
   says Meeting # where another course's says Class #, under the same key, and
   the contract's `ForAMeeting` keys are never written into it, #1031), then
   **`wire_quartz_additions`** makes its two marker edits — after every other
   edit to `quartz.layout.ts`, so nothing rewrites the wrapped line. A stale
   contract makes step 4 print a warning, never stop the build.

The PDF itself needs no copying: the site's file emitter copies a non-page
file in `content/` (Media included, through the build's link to it) to the
site at Quartz's slug of its path. Measured on a real course: 179 PDFs under
`Media/`, `&` and spaces included, at exactly that slug. Since #901 it does so
only when a page students can see uses the file, and a page's own PDF counts:
`siteFilesRules.printPdfPath` is the one function the Print button and the
emitter both read ("A site carries only the files its published pages use"
below). So the PDF of a hidden answers page (#859) is not on the site.

**Compatibility:** none of this changes a page that does not opt in — verify.sh
plants one and checks it (06 → F, "Compatibility").

## Diagrams and graphs: what the build does (#485 E1, v1.7.0)

A teacher writes ` ```tikz ` (a LaTeX TikZ picture, as the Obsidian TikZJax
plugin reads it) or ` ```functionplot ` (a graph of y = f(x), in
obsidian-functionplot 1.2.1's syntax). **Python prepares and Quartz
places**: `scripts/figures.py` does everything that can fail, and the site's
transformer (06 → G) only reads what it left. Not inside Quartz, because a
figure that cannot be drawn must reach the teacher as a folder problem and a
preview build never returns; the cache and the clock are Python's; and this
file runs on Windows, where every `scripts/test_*.py` runs. The rules and
cases: `contracts/shared-rules.json` → `figureFences`.

1. **When.** ALWAYS section, straight after the printable pages' scan and
   BEFORE the folder checks (`_prepare_figures` in `build_site.py`), so a
   failure is said where every folder problem is said. It never stops a
   build: if the pass itself fails, the fences stay plain code on the site
   and the build says so in one line.
2. **Which pages.** `figures.pages_students_see`: every processed page the
   gate's own rule (`_is_draft`) shows, outside Media. The fence is the
   opt-in — no page setting, no course switch.
3. **Finding fences.** `markdown_code.fenced_blocks_the_site_shows`: the
   #313 fence rule (any quote depth, list items, backticks or tildes), run
   after every `%%` comment is removed as Quartz removes it. The language is
   the info string's first word, exactly. Simulations, sketches and runnable
   code are found by the same call. Since #937 it leaves out a fence the
   site's parser opens none for: inside an HTML block (a `<!-- -->` comment
   over several lines, a `<div>` up to its first empty line) or a `$$` block,
   or indented four columns or more past the text it sits in. Until then a
   simulation commented out with `<!-- -->` stopped a build made offline. The
   lines are read as CommonMark reads them (`_SiteBlocks`: the quotes, list
   items and footnotes each line is in, then what it starts there), and
   Quartz's own first step is part of it: `ofm.ts` adds an empty quoted line
   after every callout's title, so a list under one may start at any number.
   A first version left that step out and lost a simulation in
   `> [!question]` / `> 2. Graph it.`. Where
   the site's parser is irregular (a lone tag, or text straight after a quote,
   and then a list from 2 or another tag with no empty line between) the page
   is read the old way, which counts more than the site shows and misses
   nothing. Fuzzed on 2026-12-23 against the site's parser with that callout
   step, the quizzes' own, maths and page settings: 200,000 pages as a teacher
   writes them (callouts, quotes, lists from any number, tables, `$$`, tabs or
   spaces) and 800,000 deliberately tangled ones, about a million blocks: none
   missed on a WHOLE page. Every caller must hand over the whole page: the
   runnable code's two handed it without its settings, and a rule at the top
   then read as the start of settings and hid the blocks under it. Fuzzed
   again through those two as the build calls them (28,054 pages, many opening
   with a rule or an indented line): none missed. Read wrongly: 12,072 and 518,457 pages before, 6,822 and
   139,958 after, each now a block counted that the site does not show. No
   block in `support/`'s 723 pages with a fence reads differently. The plain
   `fenced_blocks` is kept as it was, because each app carries a copy of it
   (`FigureFenceScan`, for the figure add-ons) and Windows' suite compares the
   two page by page; the only cost of the difference is an add-on offered for
   a figure that is commented out.
4. **Keys and the cache.** A figure is named by SHA-256 of its *tidied*
   fence (obsidian-tikzjax's own tidying: drop `&nbsp;`, trim each line with
   JavaScript's trim set, drop empty lines). The cache is
   `<course's builds folder>/.figure-cache/<engine id>/<engine>-<key>.json`
   — shared by sections, outside the teacher's folder, kept when the website
   builder is remade. The **engine id** is SHA-256 over the lockfile, the
   helper, `figureRules.js`, function-plot.js, and what draws statistical
   plots (`plot-engine.mjs` and Vega's two files, #1093), so a changed engine empties
   the cache by itself (review S3: a hand-bumped version string missed svgo
   moving under the lockfile). Entries unused for 90 days are pruned;
   `--full-rebuild` clears this engine's. Writes go to a temporary file and
   are moved into place, and a missing or half-written entry is a miss
   (review S7: previewing one section while publishing another is the
   supported way of working). Windows refuses that move onto a file another
   build has open or is replacing at the same moment; the entry is then
   simply not cached (another writer has stored the same key) and the
   writer removes its own temporary file rather than leaving it beside the
   entry (2026-10-15; retrying was rejected, since it adds build time to store
   what is already stored). A build whose figures are all cached never
   starts Node: "📐 Drew 0 diagrams (12 from before)".
5. **The helper.** `support/figures/plantoir-figures.mjs`, one process per
   build, JSON lines each way (protocol at the top of the file). It says
   `ready` once it can take work; TeX's engine is loaded only before the
   first diagram (`{"load": "tikz"}`, 474 ms measured), so a build of graphs
   alone never pays for it (review N1). Python keeps the clock on a reader
   thread (no `select`, so it works on Windows): **120 s to start, then 20 s
   per diagram** — 25 times the slowest measured (pgfplots, 842 ms). A
   diagram past its 20 s is ended by killing the helper, which is started
   again for the rest; it is `tookTooLong` and NOT cached, so the next build
   tries again (review S5 — a slow moment must not become a permanent
   failure). `\def\x{\x}\x` loops for ever and says nothing, measured;
   that is the case the clock exists for. A helper that ENDS rather than
   runs out of time is told apart since #718 — see "A diagram that crashes
   the engine" below. A third job, `statplot` (#1093), is a Vega-Lite
   description written by `scripts/plot_drawing.py` from the finished numbers
   of `scripts/plots.py`: the engine works out nothing, and a teacher's words
   are only ever values of its rows. It is answered with the SVG, or with
   `engineMissing` (Vega's files are missing or not the pinned ones) or
   `drawingStopped`. A plot's key is the SHA-256 of the whole description, so
   a CSV file whose numbers changed is drawn again. `scripts/plot_pages.py`
   goes through the pages for `prepare`, with ONE guard round each plot: a
   mistake, something that is not built, or any fault at all costs
   that plot alone, and the build carries on. A guard cannot stop a sum, so
   the bars and stems a plot asks for are counted before any is made, and more
   than `plotFences.limits.most` is the mistake `tooManyParts`. A CSV file in
   something the teacher left off the website (`excluded_items`) is read from
   the course folder, since the build has no copy. In place of a plot that
   is not drawn stands `errors.whatStudentsSee`, alone, and nothing typed in the
   block is on the site or in its search: its lines hold the numbers. (A graph
   keeps its lines under its sentence; a plot does not, ruling 236.5.) On paper a
   plot is its picture alone, its Data line open or closed. What is said of a plot
   has one home, `scripts/plot_words.py`, which holds no sentence: it takes the
   contract's (`plotFences.errors` and `description`). The finished sentence
   rides on the problem to the `plantoir: error:` line and the Problems tab
   alike, so the two cannot differ. A mistake in a cell of a CSV file names its
   row and column and never the cell, which may be a student's name: the cell
   does not leave `plots.py` (ruling 239.1). The description goes to the site in the
   manifest. A mistake with no sentence yet (`untilThereAreWords`) is said by
   its reason's name on the line and kept off the tab; no release ships before
   every one has its own (RELEASING.md, step 1c).
6. **What is answered.** TikZ: the SVG, or the reason from TeX's console —
   the first `! ` line, and `l.N`, which is the tidied fence's line N − 1
   (node-tikzjax puts a one-line preamble in front; measured), mapped back
   through the tidying to the fence's line and then, by re-finding the same
   fence in the teacher's own file (`remember_vault_source`), to the line in
   their file. Reasons: `undefinedCommand`, `missingPackage`,
   `missingDocument`, `documentClassNotNeeded` (an Overleaf paste — the line
   is NOT removed, so Obsidian and the site still agree; review S6),
   `texSaid`, `tookTooLong`, `engineMissing`, and since #718 `fontMissing`,
   `drawingStopped` and `drawingEnded` (below). functionplot: the 1.2.1 parse,
   then each function tried at three points with function-plot's own
   evaluator (a name it does not know is only found by evaluating) and
   sampled at 51 points across the bounds (`sin x` is NaN everywhere and
   would draw nothing); `log(x, 2)` is refused from the text, because the
   evaluator silently drops the base (review S2).
7. **What the site gets.** `quartz/plantoir-figures/manifest.json` (the
   site's words from the contract, and per figure: drawn or not, its
   description, the SVG's file or the graph's settings) and one `<key>.svg`
   per drawing. No figures: no folder, and the transformer leaves every page
   exactly as it was. `static/tikz/` holds exactly the faces the drawings
   name, `fonts.css` and the BaKoMa `LICENCE` (three faces, 87,840 bytes, on
   the verify fixture); `static/function-plot/` rides the #454 gate
   (`page_features.GATED_ASSETS`), counted by pages with a graph that CAN be
   drawn, with its own words in the build's output (review S9).
8. **What the teacher and an assistant are told.** One folder problem per
   section build, `figuresCouldNotBeDrawn` (page, figure, line, reason; at
   most ten named), surfaced by both apps and recorded on the trail as the
   existing "found a problem with this course's folders" — **no new trail
   event**: the app does nothing new a teacher can see. And one line per
   figure for an assistant (issue #485 §7.5):
   `plantoir: error: Units/Similar Triangles.md: tikz block 2, line 14: …`;
   a drawing with no `% alt:` and a graph setting nobody reads are
   `plantoir: note:` lines only (ruling E1-3).
   (`quizzesNotReady`, #563, is reported the same way: see "Self-check
   quizzes: what the build does".)

**Measured** (M4 Pro, Colima at 6 CPUs, the dev-test image, Node 20.20.2):
the verify fixture's first build drew its 7 distinct diagrams and checked 5
graphs; the scratch EXC2O build took 5.3 s with them drawn and 2.9 s with
all of them cached. Single diagrams: triangles 74 ms, a TeX error 19–43 ms,
circuitikz 664 ms, pgfplots 842 ms.

**Measured on Windows** (#503, 2026-10-15; i5-8365U, 16 GB, Windows 11 Pro
26200, the native runtime, Node 20.18.1, `preview.ps1 --build-only` of a fresh
section whose one page has three diagrams, a graph and `printable: true`):
**19.2 s** for the first build and **5.7 s** for the second, every figure from
the cache; the engine's load 1.4–1.8 s (1.6 s the first time after it was
fetched), the contract's triangle 0.33–0.45 s; a diagram that never ends
stopped at its 20-second clock and the next one drawn, both in 23.5 s. The
first build is mostly the new section's Quartz scaffold, not TeX (18.6 s with
one diagram). The rest, and what was checked in the browser:
[12 → Diagrams and graphs](12-windows-app.md#diagrams-and-graphs-485-e1-v170-the-runtime-carries-the-engines-503).

**A diagram that crashes the engine (GitHub #718).** Found by #715's planner:
some symbols written as TEXT need a font the engine does not carry
(`tcrm1000`), and node-tikzjax's DVI reader THROWS "Could not find font
tcrm1000" rather than letting TeX stop. Measured 2026-11-01 (node-tikzjax
1.0.5, the dev-test image, Colima on an M4 Pro): `\$`, `\textdollar`,
`\textdegree`, `\S`, `\pounds`, `\copyright`, `\textbullet`, `\textmu` and
`\textcent` all do it, in plain TikZ and in a pgfplots label. It has two
shapes, and until #718 the build told the teacher the wrong thing for both:

| Where the symbol is | What the engine did | What the build said before | Since #718 |
|---|---|---|---|
| a pgfplots label | the throw is outside drawTikz's `catch`; Node ended the helper (exit 1) after **0.53–0.57 s** | `tookTooLong` — not cached, tried again every build | `fontMissing`, cached; answered in 0.40–0.57 s |
| plain TikZ `\node{…}` | the `catch` swallowed it; TeX printed no `! ` line (0.02 s) | `texSaid` with nothing said ("LaTeX stopped here: ") | `fontMissing`, cached |

**It never cost 20 seconds**, which is what #715's review and the issue's
title assumed: `read()` returned None at the end of the helper's output as
well as on the clock, so a crash cost one helper restart (old code: 11.7 s for
the 20-job measurement, new code 13.0 s — the new one restarts after a crash
it answered too). The cost was the wrong reason and a retry on every build.

What the helper does now (`plantoir-figures.mjs`): the message the `catch`
used to drop is kept, and a `process.on("uncaughtException")` handler answers
the job being drawn the same way. One classifier for both: "Could not find
font X" is `fontMissing` with X as `name` — never a font NUMBER, which
dvi2html's parser throws as a bare string ("Could not find font 7.") — and
any other throw with no `! ` line from TeX is `drawingStopped` with one line
of the message (at most 160 characters, never a path or a stack: it reaches a
teacher's console and the folder-problem finding). After an uncaught throw
the helper exits, in the answer's write callback rather than straight after
the write, because how much of a pipe write lands before an exit differs by
platform and Windows runs this natively. It also writes "Error: <message>"
to stderr.

What `figures.py` does now: `_Helper.read` says whether the output ENDED
(`helper.ended`) as against the clock running out. A helper that ended without
answering is waited for (5 s), its stderr drained to the end, and read:
"Could not find font X" anywhere in it is `fontMissing` again — so an old
helper, or an answer the pipe lost, still names the font; Node's own print of
a throw quotes the source line (`throw new Error("Could not find font " +
…`), so the name must be letters and digits, not the `"` that follows —
anything else is `drawingEnded` with the first "Error: …" line. After any
crash it answered (`fontMissing`, `drawingStopped`) the next job gets a fresh
helper. **That guard is new to this design, not a bug that shipped**: before
#718 a crash was never answered, and the end of the output already restarted
the helper; a helper that answers and THEN exits would have handed the next
job an ended pipe and blamed it.

What is cached (`NOT_CACHED`, pinned to `figureFences.cache.notCached`):
`fontMissing` and `drawingStopped` are cached — the same fence and engine
crash the same way every time (3 of 3, measured by the planner), and `engineId` covers the
helper, so this change cleared every cache once, the empty-`said` entries
included. `drawingEnded` is NOT: a death with no answer can be a signal, the
memory running out or the builder being stopped, and cached it would stick to
a good figure until the fence changed. It is bounded the way `tookTooLong`
is: each figure is tried once a build, so it costs at most one helper start a
build. The reason strings are stable, for #717's record.

**Nothing said is never "()".** The implementation review measured it on the
real engine: a helper killed mid-diagram with SIGKILL or SIGTERM (6.6 s, the
next diagram drawn) leaves stderr EMPTY, so `drawingEnded` — whose sentence
was "drawing it stopped part-way ({said}) - …" — read "drawing it stopped
part-way () - it will be tried again next time" in the console and in the
folder problem. That is the ordinary shape of `drawingEnded`, not an edge.
So `figureFences.words.reasonsWithoutDetail` gives every reason whose
sentence carries `{said}` (`drawingEnded`, `drawingStopped`, `texSaid`,
`expressionNotUnderstood`) a sentence for when nothing was said (blank after
trimming), and `site_health.figure_reason_words` is the one function both the
build's `plantoir: error:` line and `figuresCouldNotBeDrawn` word a reason
with — they had two copies of the fill until then. `test_figures.py` renders
every reason with an empty `said` in both places and refuses "()", a dangling
colon and a `{said}` left in; its stand-in ends itself by SIGKILL and SIGTERM.
Rejected: stripping the empty brackets out in code (the sentence then
reads "stopped part-way  - …" with a double space and nothing to say what,
where the authored no-detail sentence is written to read whole), and filling the gap with a stock
phrase such as "no reason given" inside the brackets (it still reads as a
fault in the wording rather than a sentence).

`$^\circ$` and `\char36` draw in both shapes (0.04–0.61 s), and rendered
with the site's own faces they are a degree sign and a dollar sign (looked at,
2026-11-01); the `fontMissing` sentence says so, and names the rule (a symbol
written as text needs lettering diagrams don't have) rather than only the
two it was found with. `\textsf`, `\texttt`, `\textsc`, `\mathbb` and bold
italic draw (measured by the plan's review). `figureFences.knownLimits` lists the measured symbols;
`check_figure_rules_against_the_site.py` (verify.sh) runs a dollar sign in
plain TikZ and a degree sign in a pgfplots label on the real engine, placed
before the graph cases so the run also proves the job after a crash is
answered by a fresh helper — red on the old helper (`texSaid`; and
`tookTooLong` with the old `figures.py`).

**Rejected:** caching every ended helper (a signal or a stopped builder would
stick to a good figure); reading stderr ALONE for the reason (the drain thread
can lose the race with the exit, so the answer on stdout comes first and
stderr is the fallback); shipping `tcrm1000` (it is not in the engine's
BaKoMa set and no licensed source was found — a separate issue if wanted);
keeping the helper after a caught crash (the engine's state after a throw
mid-drawing is not known; a restart costs about 0.5 s).

**The live-preview edge.** The preview's live reload re-reads `content/`,
not the teacher's vault, so a fence edited in Obsidian reaches the site on
the next Preview, which runs this pass again. A fence Quartz sees with no
manifest entry says it could not be drawn — never "appears once previewed",
which would stay on the page for ever if the build simply could not see the
fence (review S1 found exactly that for a fence opened on a list marker's
line, which the build now reads). `words.site.graphNeedsPreview` is only for
a site whose graph engine is missing in the reader's browser.

**Known limit, deliberately not reported as a folder problem.** The build
finds fences with the toolchain's own fence rule, not a full Markdown parser,
so a few shapes the site's parser reads differently still slip past it
(measured by the fix review): a nested list marker (`- - ```tikz`), a fence
whose content is less indented than the marker's text (lazy lines), a
numbered fence straight after a paragraph line, a closing fence at column 0
under a bullet. Each shows students "couldn't be drawn" (or turns the next
figure into plain code), and Obsidian shows the same shapes broken too.
(Since #455 the fence reader OPENS the nested-marker block as the site does,
marked `nested`, so the fences after it are read alike; figures still leave
the nested one itself undrawn, as before — runnable code's review S2.) Not
raised as a finding because the only place that knows is Quartz's own
parse, after the folder checks have been said; a post-build scan for a
failed figure with no manifest failure would do it and is the way to add it
if a teacher ever meets one. Fences in a list item opened on the marker's
line and indented with tabs (Obsidian's default) ARE read, since the E1
reviews.

**Rejected:** rendering inside Quartz (no way to stop a build-long wait or
reach the folder checks); raw `<svg>` in the processed Markdown (`ofm.ts`
rewrites raw text, and the drawing's single glyphs flooded the page's
description); SVGs as `<img>` (no page fonts and no theme colours); a cache
in the teacher's vault; a `math_engines.json` switch (the fence is the
opt-in); stopping the build on a figure (`--strict`).

## Runnable code: what the build does (#455, v1.8.0)

A page that says `codeRunner: true` turns its ` ```python run ` blocks into
programs students edit and run in their browser; the site's half is
[06 → I](06-quartz-customizations.md#i-runnable-code-455-v180), the rules
`contracts/shared-rules.json` → `codeRunnerBlocks`. The build's share is the
#454 gate again, plus one file, all in the ALWAYS section:

1. **Counting** (`_count_runner_pages`, straight after `_prepare_figures`):
   the same pages figures read (`figures.pages_students_see` — the gate's own
   visibility rule, outside Media), each read with python-frontmatter after
   `process_frontmatter` has written it back (so `codeRunner: yes` is
   `true`), and `page_features.runner_engines_on_page` asks two things: does
   the page opt in, and does it hold a runnable block of a language in the
   table (`page_features.runner_fences`, over `markdown_code.fenced_blocks`,
   the #313 fence rule)? A page that opts in with no runnable block counts for
   nothing (#455 Q1, 2026-10-17: with two languages the key alone cannot say
   which engine to carry; the price is the known limit below). page_features
   never imports frontmatter, so its test still runs on Windows.
2. **The gate.** The counts join print's and graphs' in
   `page_features.install_gated_assets`, which since #455 takes a LIST of
   sources per engine, later winning file by file: `VENDOR_DIR/<engine>` (the
   five pinned Pyodide files and the README, see 02) and
   `SUPPORT_DIR/gated/<engine>` (`plantoir-worker.js`, the page's thread). One
   sync, not a copy after it: a copy after the sync would be deleted as an
   extra and copied again on every build. The vendor folder IS the engine: an
   overlay alone installs nothing and says so ("…this copy of Plantoir is
   missing what runs it, so students will see the code without a Run
   button.") - except for a `prebuilt` language (Swift, #493), whose overlay
   is all its engine is (`page_features.OVERLAY_IS_THE_ENGINE`; below). The carried line: "▶️ This site carries what runs Python for 3
   pages." No engine with no runnable block: verify.sh 6c checks
   `static/pyodide` leaves with the last one.
3. **The words file** (`page_features.write_runner_words`, straight after the
   gate): `quartz/plantoir_code_runner.json` holds the words and limits from
   the contract and **the engines the gate actually installed**. The page's
   script bundles it (esbuild); the transformer reads it with `fs` at build
   time, and leaves any runnable block whose engine is NOT carried as the
   plain code it was, with one line an assistant reads:
   `plantoir: error: Units/Loops.md: python block 2: ` +
   `codeRunnerBlocks.words.blockNotPrepared` (siteDisagrees, review S2). So a
   block the build did not count can never become a Run button that says
   "isn't on this site yet" to students for ever. No line for a page students
   cannot see: Quartz parses those too and drops them later (the transformer
   applies `patches/publish.ts`'s own test). Since #567 the same blocks are
   also ONE folder problem, said from the site's build — "The safety net
   becomes a folder problem" below.
4. **The KaTeX copy** (#494, `install_katex_assets`, beside the gate, EVERY
   site): Quartz's own `node_modules/katex` — `dist/katex.min.css`,
   `dist/contrib/copy-tex.min.js`, the 20 woff2 faces and `LICENSE` — into
   `quartz/static/katex`, same-bytes skip, extras removed, a missing package
   one line. Its patch to latex.ts (`patch_katex_local`, beside
   `patch_katex_mhchem`) is 06 → C2-26.

**The live-preview edge.** Quartz's own rebuilds of the merged copy, which
a teacher's edit never reaches (see "A running preview does not follow
edits", below), do not run the gate or rewrite the words file. A merged page
that gains `codeRunner: true` or its first runnable block while a preview is
ALREADY running therefore shows its blocks as plain code, with the
`plantoir: error:` line in the preview's output, until the next Preview —
never a Run button that cannot work. A page that already had runnable code keeps working. Such
a block is NOT a folder problem: the site says its folder problem on the
preview's first build only (#567, below).

**Known limit.** The build counts runnable blocks with the toolchain's fence
rule, not Quartz's parser. Every shape the reviews measured is now read alike
(`codeRunnerBlocks.fences.pageShapes`, checked through both readers in the
image by `check_runner_rules_against_the_site.py`); a fence opened after a
second container on a list marker's line (`- - ```python run`) is runnable on
NEITHER side; a lazy line in a list item ends the
block on both sides (since #937; the build kept reading until then). A shape nobody has
measured that the two read differently shows as plain code with the
`plantoir: error:` line above — the safety net — and, since #567, as the
`runnableCodeShownAsPlainCode` folder problem, said from the site's build
because only Quartz's parse knows, after the folder checks have been said.

**Rejected:** a course-level switch (Russell, 2026-10-05: per page only); the
key alone deciding (above); downloading Pyodide when a site is built (a build
would need the network); copying the worker into `/opt/vendor` (it would
need its own line in both runtimes) or into every site's `static/` (a site
without runnable code would carry it).

### The safety net becomes a folder problem (#567, v1.9.0)

A teacher previewing in the app never reads the build's console, so the
safety net's `plantoir: error:` line above told an assistant and nobody
else. Since #567 the same blocks are one folder problem,
`siteHealth.checks` → `runnableCodeShownAsPlainCode`, with the dialog, the
assistant's answer and the trail line every other folder problem gets. It is
one of the TWO checks said from the site's build rather than before it
(`siteHealth.whereItRuns`; the other is the quiz safety net's, #644, in the
next section, said by the same emitter in the same call), and that is the
whole design:

1. **The transformer records.** `codeRunner.ts`, in the branch that prints
   the line (and only for a page students can see), also pushes
   `{page, language, block, reason, code}` onto the page's
   `file.data.plantoirSiteDisagreements` — the page's path in the site with
   `.md`, the fence, the block's number among that language's blocks, the
   reason's KEY (`blockAfterUnclosedFence`, `blockNotCompiled` or
   `blockNotPrepared`, the same choice the line makes) and the code the site
   read. The line itself is byte for byte what it was.
2. **An emitter gathers.** `support/quartz/plugins/emitters/plantoirSiteSaid.ts`
   (exported and put before the assets line, `Plugin.Assets()` or since
   #901 `Plugin.PlantoirAssets()`, by `_wire_emitters_index` and
   `_wire_site_said_emitter`, each with its own idempotency check, so a
   section wired for My Progress before #567 gets it) writes no file. On its
   FIRST emit in the process it gathers every page's blocks, pages in
   path order (NFC), and — only when there are any — runs the build's own
   Python with `execFileSync(python, [site_said.py], {input, timeout: 20 s,
   windowsHide: true})`, the data on stdin, and passes what it prints to
   stdout. A failure of any kind is one `ℹ️` line; the site is never at risk.
   Every emitter finishes before Quartz says it is done, so the marker is in
   the output before a preview's server answers.
3. **Python words it.** `scripts/site_said.py` puts its own folder on
   `sys.path` first (the #358 trap: Windows' embeddable Python replaces
   `sys.path`, and `site_health.py` has no entry point of its own), maps each
   path to the page's place in the course folder, finds `{line}` in the
   teacher's own file by the code the site read (ONE opening ```` ``` ```` of
   that language with `run` whose following lines hold it; none or several →
   `blockLineNoLine`), leaves out every Swift block `swiftCouldNotBePrepared`
   already names (one block, one finding), and builds ONLY this finding —
   `site_health.site_disagreements_finding`, then `site_health.announce([it])`
   in its own `try`. Never `announce_or_stay_quiet`: with no folder facts it
   says "the Media folder is not there" and "no front page" falsely (plan
   review, MUST 1). It reads and writes UTF-8 whatever the console's code
   page, and always exits 0.
4. **The side file.** `site_said.write_side_file`, in the ALWAYS section
   straight after the runner's words, writes `quartz/plantoir_site_said.json`:
   `sys.executable`, the script's path, the course and section, the content
   folder, `places` (every opted-in page students can see: its place and the
   teacher's file it came from) and `swiftNamed`. Same input, same bytes. NOT
   `plantoir_code_runner.json`: the page's script bundles that one, and the
   build machine's paths must never reach students (a test pins it).

**Once per process.** Quartz 4.5.0 calls an emitter again, with every page,
on each live rebuild. The emitter marks `globalThis` on its first emit and
says nothing after, so a preview's later rebuilds keep only their
`plantoir: error:` lines (Russell's ruling 2): re-announcing would bring the
dialog up mid-edit, and the two apps deduplicate a CHANGED finding
differently (the mac appends it, Windows drops it by `Identity`).

**Measured.** The call costs **24-31 ms** in the image (the planner's three
timings of the Python start: 35, 26 and 24 ms; the plan review's 24-31 ms;
28 ms for the whole first emit in verify.sh's run of
`check_runner_rules_against_the_site.py` in the image, 2026-10-23),
**41-43 ms** on the mac host (M-series, Homebrew Python 3.14, the whole emit
through `check_runner_rules_against_the_site.py`), and nothing on a site
where no block disagrees, which is every site that is fine. For Python the
net fires only when the site carries no Python engine at all (a carried
engine wraps a block the build did not count as a WORKING block); for Swift
it fires per block whose key is not in `plantoir-runners/swift.json` — which
is why verify.sh's end-to-end fixture (Plain Code Fixture) is a Swift block
after a list fence left open, on a page where a tag alone on its line makes the
build use its plain walk (without the tag, both sides have ended that fence
with its list item since #937, and the block runs). **On Windows the call took 180-470 ms** over 16
runs under load (i5-8365U), and the first check there found the finding's
611-character machine line split in two by the pseudo console's then
400-column screen, so no dialog and no trail line: the app's launcher runs
have a wider screen since #662 (`documentation/12-windows-app.md` → "How wide
the console is, and why"). A one-block finding is 531-611 characters; ten
blocks or more (the most it names) about 2,300.

**Rejected:** a Python pass after Quartz (a preview is one
`quartz build --serve` process that never returns, so it would never run —
My Progress's #545 rejection again); Python's public-sync watcher thread
reading a file the site writes (it polls once a second, racing the server
start the preview and the assistant wait on; reasoned, not measured);
the emitter wording the finding itself from words Python prepared (#485's
"Python prepares, Quartz places" shape — a second implementation of a
finding's assembly, testable only by verify.sh on the mac); Python
predicting the shapes with a reader of its own (it guesses at the site's
parse and misses the shapes nobody measured, which is why the net exists);
reusing My Progress's emitter (a different feature with its own switch and
its own early returns, which would put this finding behind them); one
marker per page or block (both apps key a finding on name, course and
section, #246); piping node's output through Python to catch the line (it
would change the terminal the app's progress markers come through); and
reusing `words.blockNotPrepared`'s words in the dialog ("if this line comes
back" has no line there — the check has `reasons` of its own).

### …and the quiz safety net (#644, v1.9.0)

The self-check quizzes have a safety net of their own (below, "The safety
net", `quizCallouts.safetyNet`): where the site and the folder check read a
question differently, the site prints `plantoir: error: <page>: <where>:
<readDifferently>`. Like the code runner's line, a teacher previewing in the
app never saw it. Worse, in the direction that matters the teacher was told
NOTHING: the site shows a short note in place of Check, and
`quizzesNotReady`, worked out before the site exists, has nothing to say,
because the folder check found nothing wrong. Since #644 those lines are a
second site-said folder problem, `siteHealth.checks` →
`quizzesReadDifferently`, on #567's path with no new reader:

1. **The transformer records what it prints.** `plantoirQuizzes.ts`'s
   `sayDisagreement` pushes `{page, n, line, reason, problem?, fill?}` onto
   `file.data.plantoirQuizDisagreements` inside the branch that prints, so
   there is exactly one record per line, and a site without its words
   prints nothing and records nothing. The printed line is byte for byte
   what it was. The four places it is called give the four `reasons` keys:
   `shownWithNote` (a quiz the site shows as not ready that the check
   passed, carrying the problem the SITE found and its values, never an
   assumed `choicesInHtml`), `shownWorking` (the other way round),
   `countedDifferently` (the top-level counts differ) and
   `nestedReadDifferently` (only the quizzes inside a list or callout
   differ, or their problems do). `line` is the one the folder check already
   wrote into `plantoir_quiz_pages.json`: `lines[n-1]`, the first of
   `lines`, or the first of `nestedLines`. Python never looks a line up
   again, unlike #567's blocks.
2. **One emitter, one call.** `plantoirSiteSaid.ts` gathers both lists
   (`gathered` and `gatheredQuizzes`, the same rule: NFC, pages in path
   order, hidden pages left out) and makes ONE `execFileSync` when either is
   non-empty, with `{…, blocks, quizzes}` on stdin, the same once-mark and
   the same 20 s timeout. Its `ℹ️` failure line no longer names blocks of
   code ("Could not say what the website found: …").
3. **Python says both.** `site_said.say` builds the code's finding, then the
   quizzes' (`quiz_facts_from_site`, then
   `site_health.quizzes_read_differently_finding`), each in its own `try`,
   so one that fails costs only itself and one `ℹ️` line, and announces them
   together, the code's first. It is still never `announce_or_stay_quiet`.
4. **Places without a second scan.** `quizzes.check_pages` returns `places`,
   each EXAMINED page's place by its path in the site's content (recorded
   before the page's quizzes are read, so a page the site counts quizzes on
   and the check does not still has one). `_check_quizzes` hands them on,
   and `_write_site_said` adds `{"place", "source": None}` for each path not
   already there, so a code page keeps its `source`.

**Measured** (2026-10-23, Quartz's own ObsidianFlavoredMarkdown, GFM and
the transformer, bundled in the scratchpad over a course folder's own Quartz 4.5.0, the plan review's harness; confirmed in the image by verify.sh): `<img
alt="x>y" …>` on the line straight after the quiz's title reads as `single`
and fine to the folder check, and as `notReady` / `choicesInHtml` to the
site. That is direction `shownWithNote`, and verify.sh's end-to-end fixture
(Quiz Read Differently) uses it. With an empty `>` line on either side of
the `<img>` the two agree (`single`), which matches the advice
`words.problems.choicesInHtml` gives. An open `<pre>` straight after the
title fires the same way. The extra call costs one Python start
only when nothing else had already caused one (quizzes alone disagreeing);
when a block disagrees too, both findings ride the same start.

**Rejected:** merging into `quizzesNotReady` (both apps key a finding on
name, course and section, #246, so the two would replace each other, and
that check is said before the site exists); a second emitter or a second
call to `site_said.py` (a second Python start and a second once-mark); a
second `pages_students_see` scan to place the quiz pages (the folder check
already reads each page it examines); Python finding the lines again (the
folder check already found them, and the printed line already uses them);
assuming the site's problem is `choicesInHtml`. `shownWorking` is kept
although it contradicts `quizzesNotReady`'s own words: in that direction the
folder check over-reported, the contradiction is honest, and the finding
stays one piece per console line (director's ruling). The nested `reasons`
are swept for machinery words by `test_site_disagreements.py`, not by the
apps' sweeps, which read top-level strings only.

### Live input: what the build adds (#583, v1.8.1)

The transformer marks each runnable block that can ask for input with
`data-runner-asks="input"` (it reads input as written) or `"edit"` (a
student can edit it), from `codeRunnerRule.asksFor`. Two edits to Quartz
itself, both in the ALWAYS section and idempotent (`wire_quartz_additions`):
the preview server's `cli/handlers.js` (`PLANTOIR-ISOLATION-SERVE`) sends the
isolation headers per request, and the router's `spa.inline.ts`
(`PLANTOIR-ISOLATION-NAV`) loads a page whole across the isolation line.
Three more beside them since #628 (`PLANTOIR-SERVED-CASE`, `_wire_served_case`):
the router, the link previews and search's result previews ask for a page's lower-case address, only on
a page a Netlify publish marked (07 → "Page addresses on Netlify"). The
build itself prints no note: in preview mode Quartz builds inside its server,
after `build_site.py` could read anything, so the `plantoir: note:` line for
a runner page that keeps the box is printed by the preview's server (once per
page) and by each publish (06 → I11, 07).

## Runnable Swift: what the launcher and the build do (#493, v1.8.0)

A ` ```swift run ` block on a page that opts in runs as a small WebAssembly
program compiled AHEAD of time (Swift has no interpreter a browser can
carry), read-only: a student changes the input, not the code. The site's half
is [06 → I10](06-quartz-customizations.md#i10-swift-493); the rules are
`contracts/shared-rules.json` → `codeRunnerBlocks.swift`; the image that
compiles is [02 → The Swift image](02-docker-image.md#the-swift-image-493-v180).
Three steps, in three places, because **the build cannot compile**: it runs
inside the website builder, which has no way to start another container (a
Docker socket inside it was rejected - a container that can start
containers can do anything on the Mac).

1. **Plan** - `preview.sh`'s `prepare_runnable_swift`, just before the
   build (03 → preview.sh), runs `python3 /opt/scripts/swift_blocks.py plan
   --course=C --format=lines` inside the website builder. It reads EVERY page
   of the course as the teacher keeps it (each `.md` outside dot-folders and
   Media - not the build's merged copy, which does not exist yet), keeps the
   pages whose settings look like they opt in (generously: a quoted `"true"`
   is compiled though it does not opt in), finds their Swift blocks with the
   build's own fence reader, and writes each block the cache does not hold
   into `<builds>/<CODE>/.swift-cache/jobs/<run>/<key>.swift` - a folder of
   this run's own (review S3: two builds of one course must never share a
   job folder, or one deletes the other's job and caches a failure for a
   valid block). It prints `root=`, `cache=`, `jobs=`, `count=` lines (a
   teacher's Mac has no JSON reader the launcher can count on). It reads
   hidden pages and other sections too: that costs a compile, never a wrong
   answer.
2. **Compile** - only when there are jobs, in the Swift image (built the first
   time, after a free-space check), one `docker run --rm --network none` with
   the cache folder mounted at its own path: `compile.py` compiles the jobs in
   parallel and writes `<key>.wasm` and `<key>.json` beside the others.
3. **Prepare** - `build_site.py`'s `_prepare_runnable_swift`, ALWAYS, straight
   after the runner count: for every Swift block on a page students can see
   that opts in (the gate's own visibility rule and python-frontmatter, as the
   count), it copies the block's program into `quartz/static/swift-wasm/`
   (synced: a program no page uses any more is removed - the garbage
   collection), writes `quartz/plantoir-runners/swift.json` ({key: ok and
   file, or not ok and the reason}), and names every block without a program
   on a `plantoir: error:` line and as ONE folder problem,
   `siteHealth` → `swiftCouldNotBePrepared` (in the facts as `swift_problems`).
   It says "🦅 8 of 9 Swift programs on this site ready to run."

**The key** is the SHA-256 of the block's normalised code (trailing spaces
off, the shared indentation off, blank lines at either end dropped) - exactly
the text compiled, so a diagnostic's line maps back: the opening fence's line
in the teacher's file, plus the blank lines dropped from the top, plus the
error's line in the program. The site's transformer computes the same key
from what Quartz's parser read (`codeRunnerRule.normaliseProgram`; both
sides run `swift.cacheKey.cases`). The key never depends on the compiled
program (review S4).

**The cache** is `<builds>/<CODE>/.swift-cache/<toolchain id>/`, beside the
figure cache and like it outside the teacher's folder, shared by the course's
sections. The **toolchain id** is 16 hex of SHA-256 over the Swift image's
recipe files (`Dockerfile`, `compile.py`, `ReadLineShim.swift`,
`FlushBeforeRead.c`), which state every pin, flag and the PATH - so a moved
pin or flag compiles every block again (#493 acceptance 12, pinned by
`test_swift_blocks.py`) and nothing else does. A compile error is cached too
(an unchanged broken block is not compiled again); a compile that took longer
than 180 s is not, nor one whose wasm-opt step or readLine flush failed, nor one killed by a
signal or that failed with no diagnostics (review S3, and the implementation
review's S3, measured: under `--memory 50m` a valid block used to be cached as
a compileError with empty diagnostics, for ever; an entry an earlier
compile.py wrote that way is now a miss, so it heals). A failure that is not
the compiler's is never remembered. **Pruning** happens in prepare, and ONLY when this toolchain's
folder holds every block the site needs (review N5): an offline preview
after a recipe change would otherwise throw away the only programs that
work - and until this toolchain compiles a block, prepare SERVES the newest
older toolchain's program for the same code (the key names the code), with
one `plantoir: note:` line (`swift.notes.fromBefore`; implementation review
N2: before, the kept folder only helped a revert, and every block was "not
ready"). Then every other toolchain's folder goes, and this one's entries
unused for 90 days. `--full-rebuild` (the launcher passes it to plan) clears
cached FAILURES, so a block that did not compile is compiled again; it keeps
programs, because a key names its code and its toolchain, so a program is
never stale (`swift.cacheCases`). Building twice compiles nothing
the second time (acceptance 10; verify.sh checks the page comes out the same).

**When a block has no program**, the reason is said on a `plantoir: error:`
line per block, and in the folder problem ONCE per cause: each compile error
by its block and line, every other reason once, count first ("17 blocks on 4
pages: not made ready to run - …"; implementation review S4: a cause every
block shares was said ten times and "and 7 more";
`swiftCouldNotBePrepared.groupingCases`). The reasons
(`swift.reasons`, pinned by `swift.reasonCases`):

| Reason | When |
|---|---|
| `compileError` | Swift found an error; the line is the first error's, in the teacher's file, and the words carry the compiler's own message. The block shows its code with Run off ("This program isn't ready to run yet."). |
| `noRoom` | the launcher found less than 6 GB free for the Swift image, or the disk filled part way through getting Swift ready (`state.json` beside the cache says so; plan removes it at the start of every run). |
| `notDownloaded` | the launcher could not get Swift ready because it had no internet connection or its download was not what was pinned - on a Mac, building the Swift image (about 1.3 GB the first time; since #642 only these two causes, `mac.stateForReason`); on Windows, fetching it (about 2.3 GB) (`state.json`: `{state: notDownloaded}`); the sentence names the download, filled per platform from `swift.downloadGigabytes`, and the internet. |
| `notCompiled` | nothing recorded, and the sentence says only "preview the course again" (implementation review N1: it used to blame the internet for causes that have nothing to do with it): a compile that did not finish (killed, too slow, wasm-opt failed - none is cached, so the next preview tries again), a wait for another launcher's download that gave up, a Mac image build that failed for any other cause (#642: `state.json` then holds only `{reason: unpack}`), or no launcher ran - deploy.py's own rebuild for a different web address (`rebuild_for_production`, review N1) runs `build_site.py --build-only` INSIDE the container and uses whatever a preview compiled. |

Until v1.8.6 a fifth reason, `notOnWindows`, said Windows could not compile
Swift (#493 option (b)); it went when Windows began compiling (#570), and the
`reasonCases` now pin the same three reasons on both platforms.

**Notes, not problems.** A block whose program is over 5 MB is named on a
`plantoir: note:` line (`swift.notes.large`, implementation review S2): a
multi-argument print or `print(array)` costs about 3.4 MB, and `import
Foundation` with formatters and JSON measured 46 MB, which every student
downloads on that block's first Run. So is the count of programs served from
the previous recipe (`notes.fromBefore`). Neither is a folder problem.

The build is never stopped by any of them (#493 ruling Q1, the #485 E1
precedent): a failed build would also stop the preview the teacher needs to
fix the block. The issue's acceptance 11 ("fails the build") was ruled out
for that reason.

**On Windows** (#570, v1.8.6) there is no container, so `preview.ps1` does
the same three steps natively: the shared plan with the bundled Python, then
`scripts/swift_windows_fetch.py ensure` in place of building the image (the
swift.org Windows installer, checked and unpacked without elevation into
`%LOCALAPPDATA%\Plantoir\swift\6.4.0` the first time - about 2.3 GB
downloaded, 0.9 GB kept, with a percent line while it downloads), then
`scripts/swift_windows_compile.py`, which runs this same `compile.py`,
unchanged, with a Windows environment and limits. Prepare is the one above.
The Windows toolchain id hashes the wrapper and the fetched pins too
(`cache.toolchainIdFromOnWindows`). What is fetched, what was measured
(a full-library block takes about 50 s here, almost all wasm-opt) and where
Windows deliberately differs is in
[12 → Runnable Swift on Windows](12-windows-app.md#runnable-swift-on-windows-570-the-macs-493-v186).

**Scheduled publishes** run the same launcher (`preview.sh --build-only`), so
they compile too, and build the Swift image if a preview never did (ruling
Q4). In practice a preview has already filled the cache.

**Recorded on the trail, on both platforms** (#570 on Windows, #635 on the
mac, v1.9.0). Getting Swift ready leaves "Swift got ready on this computer"
(seconds, gigabytes downloaded) or "Swift could not be got ready" (why), from
one `PLANTOIR_SWIFT:` line (`codeRunnerBlocks.swift.windows.marker`) that the
app reads from the console and from a scheduled publish's log. On a Mac,
`preview.sh` asks for it after building the Swift image (03 → preview.sh), and
`swift_blocks.py got-ready` writes it from the build's own log
(`codeRunnerBlocks.swift.mac`, cases in `bytesCases` and `reasonCases`):

| Ending on a Mac | Line |
|---|---|
| the image was already there, or another launcher built it while this one waited, or this copy has no `support/swift` | none |
| built | `ready: true`, the build's seconds, and `downloadedBytes` |
| under 6 GB free (before anything was downloaded) | `noRoom` |
| the build lock was held for longer than 1,200 s (`windows.waitSeconds`) | `waited` |
| the build failed, and its failed step or BuildKit's summary says "no space left" (any case) or `curl: (23)` | `noRoom` |
| ... says `computed checksum did NOT match` or `.tar.gz: FAILED` (sha256sum against the pin) | `damaged` |
| ... names a curl network failure ((6), (7), (16), (18), (28), (35), (52), (55), (56), (92)), a name that could not be resolved, `dial tcp`, or a timeout | `offline` |
| any other failure: a moved pin's HTTP 404 (`curl: (22)`), a certificate curl could not check (`curl: (60)`), a crashed SDK install, a daemon error | `unpack` |

`busy` (another installation running) is Windows' alone. **The reason is read
only from the failed step's lines** (`#N ERROR`, then every `#N ` line) and the
lines of no step (the closing summary): a step that succeeded can print
anything, and apt warnings mention resolving and space. The Swift Dockerfile
carries none of the needles, so its excerpt in the summary decides nothing
(`test_swift_blocks.py` checks it).

**The bytes are the pins of the download steps that RAN.** The build prints
nothing about what it downloaded (`curl -fsSL`), so `downloadedBytes` sums
`toolchain.json` → `swiftImage.pins` `bytes` for each download step with no
`#N CACHED` line: the toolchain and SDK step is found by the SDK's URL in its
header, binaryen's by its URLs, and the architecture is the header's `case
"<arch>" in` - BuildKit prints each RUN header with its ARGs EXPANDED, so a
`$WASM_SDK_URL` needle never matches (found by the plan's review against a
real log, now `scripts/fixtures/swift-image-build/cached.log`), and it numbers
steps in the order it reaches them, so CACHED is matched by number. First
build on Apple silicon: 1,300,864,747 B ("1.3 GB"); Intel: 1,326,607,137 B.
**Measured, why the CACHED case matters:** this Mac's four
`teaching-quartz-swift:src-*` images (2026-10-17) share their first seven
layers and differ only in the `COPY compile.py …` layer, so an update that
changes compile.py rebuilds in seconds downloading nothing, and the line then
says "0.0 GB downloaded" - true, and it tells a helper the update rebuilt from
what was there. apt's packages and the base image are not counted (the scope
of `swiftImage.measured`). `verify.sh` checks the sum against the build log
BuildKit really printed whenever its Swift gate builds the image (the whole
pin sum under `--no-cache`), and requires both download steps' headers to be
found in it, so a parser that found none cannot pass by saying 0.

**Rejected:** making the Dockerfile print curl's byte count - the Dockerfile
is in the toolchain id, so every cached Swift program on every Mac would be
compiled again, and 1.3 GB downloaded again, for a number on the trail;
`docker image inspect`'s size (2.24 GB on disk, 504 MB compressed: neither is
what was downloaded); a fixed 1.3 GB (false after the cached rebuild, and a
second copy of the pins); a new script for it (it would need its own baked
copy check and verify line for nothing `swift_blocks.py` cannot carry, and
that file is not in the toolchain id).

**What the teacher is told when the build fails** (#642, v1.9.0). Until
then `preview.sh` printed the sentence that is now `mac.printed.offline` and
wrote `{state: notDownloaded}` for EVERY failed build, so a full disk or a
damaged download was blamed on the internet in all three places a teacher
reads it, while the trail line alone said why. Now the one reading of the log
decides all of it: `swift_blocks.py got-ready --outcome=failed
--state=<cache root>/state.json` writes the state, prints the sentence before
the marker, and names the same reason in the marker.

| The build's reason | `state.json` | each block, and the folder problem | the console (`mac.printed`) |
|---|---|---|---|
| `noRoom` (the disk filled part way) | `{reason: noRoom, state: noRoom}` | `reasons.noRoom` | `noRoom`: this Mac ran out of space part way, free some and preview again |
| `offline` | `{reason: offline, state: notDownloaded}` | `reasons.notDownloaded` | `offline`: the sentence it always printed, byte for byte |
| `damaged` | `{reason: damaged, state: notDownloaded}` | `reasons.notDownloaded` | `damaged`: Windows' own sentence, true here too |
| `unpack` (anything else) | `{reason: unpack}` | `reasons.notCompiled` | `unpack`: it could not be got ready on this Mac, preview again |

The mapping is Windows' `ensureExit` exactly (10, 11, 12), and
`test_swift_blocks.py` holds the two equal by running `ensure` with a failing
fetch for each reason. `reason` is a record for a helper reading the cache
folder; nothing reads it. When the website builder prints nothing a teacher
can read (it could not be asked, or an older copy printed only the marker),
`preview.sh` prints `mac.printed.unpack` itself, from a literal the launcher
test holds equal to the contract, and writes no state. The page students see
does not change: `codeRunner.ts` shows `words.notReady` whatever the reason.
The trail's event is unchanged (rule 5): its line already names the reason,
and that reason is now what chooses the sentence.

**Measured** with the dev tree's Python, before the change: `curl: (16)`,
`(55)`, `(92)` and `(60)` all read as `unpack`. (16) is an HTTP/2 framing
error, (55) a failure sending, (92) an HTTP/2 stream not closed cleanly -
each a connection that dropped, which `offline`'s trail words already
cover - so they are `offline` now, each with a
`mac.reasonCases` case. **(60), a certificate curl could not check, stays
`unpack` on purpose**, with a case pinning it: neither "go online" nor "try
again" fixes it, and a network that intercepts encrypted connections is a
real case at a school.

**Known limit.** A content filter that answers 403 for download.swift.org is
`curl: (22)`, so `unpack`, and the teacher is told to preview again - when the
real fix is a network the filter does not block. A 404 from a moved pin is the
same code, whose fix is a Plantoir update; neither is told apart from the log.

**Rejected:** bash reading the reason out of the marker and choosing the
sentence (JSON parsed by `case` patterns, and a second copy of four sentences
that only a text test would keep in step); new block reasons `damaged` and
`unpack` (new folder-problem words both platforms render, and Windows would
have to write new states to reach them, when the three existing reasons
already name the right fix for each cause); `damaged` → `notCompiled` (it
would differ from Windows, and at a school the likeliest cause of a download
that is not what was pinned is a portal or filter answering in place of the
real server, for which "while it is connected to the internet" is the right
advice); `(60)` as `offline` or a reason of its own (above); moving the
free-space check's and the wait's sentences into the contract too (correct,
and not needed: they already say the right thing).

**Known limit.** Where the build's fence reader and Quartz's parser still read
a block differently, the build compiles the body IT read and the site looks
for the key of another, finds none, and shows the block as plain code with a
`plantoir: error:` line (`words.blockNotCompiled`) and, since #567, as the
`runnableCodeShownAsPlainCode` folder problem. A lazy line in a list item was
such a shape until #937. A Swift block the build's reader cannot see at all is
never compiled, and is named the same way.

**Rejected:** compiling in the build (it cannot start the Swift image); a
Docker socket in the main container; the toolchain in the main image (every
teacher would download 1.3 GB for a language most never use); failing the
build on a compile error (ruling Q1); clearing the cache on `--full-rebuild`;
a hand-bumped toolchain version in the key; caching a failure that was not
the compiler's; one job folder per course.

## GeoGebra sketches: what the build does (#578, v1.9.0)

A teacher writes a ` ```geogebra ` fence — `file:` naming a `.ggb` saved
from GeoGebra, or GeoGebra commands one per line, as in its Input Bar — and
students get a sketch they can drag, opened with a tap and served by the
class site itself. The same split as the figures above: **Python prepares
and Quartz places.** `scripts/geogebra.py` does everything that can fail;
the site's transformer and loader (06 → Q) only read what it left. The rules
and cases: `contracts/shared-rules.json` → `geogebraFences`. Three kinds of
sketch: a teacher's `.ggb` (`file:`), GeoGebra commands alone, and a sketch
on geogebra.org (`material_id:`, fetched once and kept — item 9).

1. **When.** ALWAYS section, straight after the figures pass and BEFORE the
   folder checks (`_prepare_geogebra`), so a sketch that cannot be shown is
   said where every folder problem is said. It never stops a build.
2. **Which pages.** One scan for the word `geogebra` anywhere in the page's
   text (`geogebra.pages_students_see`), as PhET's pass makes. `must_contain`
   is a plain substring test, and CommonMark lets spaces stand between a
   fence and its language, so the two scans this replaced (one for each
   fence character with the word straight after it) skipped a page whose
   only sketch was ` ``` geogebra `: it deployed as a code block and nothing
   said so (#938). `sketches_on_page` then reads each kept page exactly.
   `test_geogebra.py`
   `test_every_page_with_a_sketch_is_one_the_scan_keeps` holds every
   `fences` case to the scan; the figures' own scan (#548) looks for a fence
   of any kind and never had the gap.
3. **Reading a fence** (`read_fence`, ruling Q1): leading `key: value` lines
   whose key is one of the Obsidian GeoGebra plugin's (`file`,
   `material_id`, `app`, `height`, `width`, `alt`, `caption`, `toolbar`,
   `algebra`) or `version` are settings; the first line that is not starts
   the commands, so GeoGebra's own `a: x + y = 3` is a command. A `---` line
   ends the settings; a block that opens with `---` is read to the next one.
   `version:` does nothing but change the fence — the documented way to make
   a changed geogebra.org sketch be fetched again (stage 4). Every case is in
   `geogebraFences.settings.cases`. Three slips are said at build time
   (stage 2 review item 4), because otherwise a student would be the first
   to see them: a `---` block that is never closed is a problem
   (`settingsNotClosed` — it would have read every command as a setting and
   left it out); `file:` with no name is `fileHasNoName`, not a
   `fileNotFound` naming nothing; and a KNOWN key written among the commands
   — in capitals (`File: x.ggb`), or after the line that started the
   commands — is a `plantoir: note:` (`settingAmongCommands`), since it will
   run as a GeoGebra command that GeoGebra refuses. Only a known key is
   noted, so GeoGebra's own `slope: Slope(a)` passes silently. **A note is
   not a folder problem** (stage 3+4 review item 3): it is a line in the
   build's own output, which the app does not show the teacher, so the one
   who sees the slip is usually the student, under the sketch: "Line {n}
   couldn't run" (`lineCouldNotRun`, Q3 in 06). And not every such line is
   refused: `height: 400` among the commands is a GeoGebra command that
   makes a NUMBER called `height`, so the sketch opens, the box keeps its
   own height, and nothing is said on the page at all.
4. **The key.** A sketch is found by `figures.key_of` — figureFences'
   `cacheKey` rule, REUSED, so the build and the site (which hashes the mdast
   code value with `figureRules.keyOf`) agree by a rule both already run.
   `check_geogebra_rules_against_the_site.py` runs every `keys` case through
   the site's own Markdown reader in the image: a callout, a callout in a
   callout, a list item, tildes, Windows line endings and trailing spaces
   give the same key; `version: 2` gives a new one.
5. **The file, and why it is published ONCE** (plan review finding 4).
   `find_file` looks the name up by LISTING each folder — exact spelling
   first, then one differing only in capitals or Unicode form (Netlify and
   Cloudflare are case-sensitive) — beside the page, then from the top of the
   course folder, then by its file name alone in `Media`. It must be a zip
   holding `geogebra.xml` (read, never unpacked; size from its first
   `<euclidianView><size>`, the app from `<geogebra app=…>`) and at most
   20 MB. **A file Quartz leaves out of the site is not found** (stage 2
   review item 6): one under `private/`, `templates/` or `.obsidian/` at the
   top of the course folder (Quartz's `ignorePatterns`, root only and
   case-sensitive — measured with Quartz's own globby in the image:
   `private/a.ggb` left out, `Private/f.ggb` and `U/private/b.ggb`
   published), or with any part of its path starting with a dot (the file
   walk skips those). Said once as `fileNotFound`, never found here and then
   missing on the site. **Nothing is copied:** the site's file emitter
   publishes a file under `content/` that is not a page at `slugifyFilePath`
   of its path, so the manifest records the path in `content/` and the
   transformer makes the address with that same function. Since #901 the
   emitter carries a file only when a published page uses it, so the
   transformer declares the sketch's file (`file.data.plantoirFiles`); the
   sketch's address in `data-geogebra` is from the JSON's own `root`, never
   from the page. Measured on the
   slope-angle sketch: 1,594,544 bytes on the site once, plus its 32,484-byte
   thumbnail — against 3,221,572 had it been copied into `static/` as well.
   **Rejected:** copying it (twice the bytes); taking the source out of
   `content/` (a page linking the file for download would break, and
   `content/Media` mirrors the teacher's own folder, which the build never
   edits). A file beside a page reaches the site only from a folder the
   course SHARES: a page listed by name in `shared_files` brings no file with
   it, so the guidance says to keep a sketch beside a page in a folder, or in
   `Media`.
6. **What the site gets.** `quartz/plantoir-geogebra/manifest.json` — the
   site's words and the attribution addresses from the contract, and, by
   PAGE and then by fence key (06 → Q2: the same fence on two pages can name
   two files), per sketch its app, size (the fence's `width:`/`height:` win), description,
   caption, commands with their lines, toolbar/algebra, where its file is in
   `content/`, its thumbnail, and the size the button names (the sketch's
   bytes plus the engine's first load, 2,864,256 bytes gzipped: "about
   4.5 MB" for the slope-angle sketch, measured 4,473,431 compressed). The
   `.ggb`'s own `geogebra_thumbnail.png` goes to
   `quartz/static/geogebra-sketches/`, named by its own SHA-256 so one file
   on several fences is one picture. No sketch that can be shown: neither
   folder, and every fence stays the code block it was.
7. **The gate.** `counts["geogebra"]` — pages students can see with a sketch
   that can be shown — goes to `page_features.install_gated_assets`, which
   copies `/opt/vendor/geogebra` (02 → "/opt/vendor/geogebra": 117 files,
   27,093,283 bytes) to `static/geogebra` only then, and takes it out when
   none is left ("📐 This site carries GeoGebra for the sketches on 2
   pages."). A build without the engine says `engineMissing` and shows none.
8. **What the teacher and an assistant are told.** One folder problem per
   section build, `geogebraSketchesNotReady` (page, sketch, line — the
   setting's own line for a setting, the opening fence's otherwise; at most
   ten), never offered a repair; one `plantoir: error:` line per sketch
   (`Investigations/GeoGebra Missing.md: geogebra block 1, line 8: …`); a
   sketch with no `alt:` is a `plantoir: note:` only. **No new trail event**:
   problems reach the trail through the existing folder-problem line, as the
   figures' do.
9. **A sketch from geogebra.org: FETCHED ONCE, kept by the fence** (#578
   stage 4; ruling Q2 and plan review finding 2; `geogebraFences.fetch` and
   `.cache`). The first build that meets a `material_id:` fence asks
   GeoGebra's public materials API
   (`https://api.geogebra.org/v1.0/materials/{id}?scope=extended&embed=creator`)
   what the sketch is, then downloads the `.ggb` of its ONE applet (the
   element of type `G`), checks it as a teacher's file is checked, and only
   then saves it in **`<builds>/<course>/.geogebra-cache/`** — beside the
   course's built sites, outside the teacher's folder, shared by the sections
   (08 names it) — as `<key>.ggb` plus `<key>.json` (id, title, author),
   **keyed by the fence's own key**, not the sketch's id. A build whose fence
   has a saved copy asks geogebra.org NOTHING. Changing the fence — the skill
   says: add or change `version: 2` — gives a new key, so the next build
   fetches again: that is how a teacher gets a sketch they edited on
   geogebra.org, with no new button in either app (none exists, and none was
   invented). `--full-rebuild` leaves the copies alone (`_prepare_geogebra`
   passes `full_rebuild` and `geogebra.prepare` deliberately ignores it); a
   copy unused for 90 days goes (`figures.PRUNE_DAYS`, the same rule). The
   copies survive every clear of the course's builds folder, while the built
   sites do not (#789: "The kept copies of geogebra.org sketches survive the
   clear", below). The
   site's copy is written to `quartz/static/geogebra-sketches/<key[:16]>.ggb`
   — a geogebra.org sketch has no file in `content/` for Quartz to publish —
   and the card names the author and the licence (06 → Q4). Said: "📐
   Sketches from geogebra.org: 1 copied now, 0 kept from before." Problems:
   no copy and no network (or a timeout, a server error, a redirect off
   geogebra.org's hosts) is `materialCouldNotBeFetched`, a folder problem,
   and the fence stays code; 403/404/410 or `deleted` is `materialNotFound`;
   no applet is `materialHasNoSketch`, two or more `materialHasSeveralSketches`;
   a download that is not a GeoGebra file is `materialHasNoSketch` and is
   never kept. **A download cut off on the way** (stage 3+4 review items 1
   and 2) is `materialCouldNotBeFetched` and is never kept: a body shorter
   than its `Content-Length` (`read(n)` returns what came rather than
   raising, so `MaterialFetcher._get` compares the two) and a chunked answer
   that stops (`http.client.IncompleteRead`, an `HTTPException` and NOT an
   `OSError`, which is why both fetch paths name it). Whatever else a fetch
   raises is that ONE sketch's `materialCouldNotBeFetched` (`_material`'s
   catch), so `_prepare_geogebra`'s catch-all — which drops the whole
   manifest — is never reached by a fetch, and the `file:` sketches on the
   same site are prepared as ever. Tests: `test_a_cut_off_download_…`
   (three stub answers: the API cut short, the `.ggb` cut short, the `.ggb`
   chunked and cut) and `test_a_failed_fetch_takes_no_other_sketch_down`;
   must-fails, each red: the `HTTPException` catch removed, the length
   check removed, the per-sketch catch removed. A failed fetch is not
   remembered: 06 → Q3 says what that costs a build.

   **Measured** (2026-10-24, one request for ju3f2kbg by hand): HTTP 200,
   1,598 bytes of JSON — `title`, `visibility` "S", `deleted` false,
   `creator.displayname` "Russell Gordon", and one `elements` entry of type
   `G` whose `url` is the 1,594,544-byte `.ggb`. That `.ggb` holds its own
   `geogebra_thumbnail.png`, so the element's `previewUrl` picture is not
   fetched (one request fewer, and the same thumbnail path as a teacher's
   file). The image's Python trusts 148 certificate authorities by default,
   so https to geogebra.org needs nothing added. **Tests never call the real
   API**: `test_geogebra.py` `MaterialTests` serves both answers from a local
   server of its own, through the same code, and counts the requests where
   they arrive; verify.sh plants a saved copy for an id geogebra.org does not
   have, so a build that asked anyway would fail rather than pass.
   **Must-fails** (copy-and-restore, each red): keyed by the id → four
   tests; a request despite a saved copy → three; `--full-rebuild` clearing
   → the cache case. **Rejected:** asking every build (a class site would
   change under the teacher, and every preview would need the network);
   keying by the id (an edited sketch could never be fetched again); clearing
   on a full rebuild (figures do, because a new engine draws differently — a
   reason that does not apply here); fetching the preview picture as well.

**`file:` is plain text, not a link.** Obsidian's rename does not rewrite
it, and Copy a Page does not carry the file (it copies a page's links and
embeds; below, "`Media` is mirrored WHOLE"). Both arrive as `fileNotFound`
naming the line, and the lookup by file name in `Media` is what makes "put
the .ggb in Media" the fix.

**Measured** (2026-10-24, M4 Pro, macOS 26.6, Chrome for Testing 155, the
verify fixture, a clone served on `[::1]` under the publish's own
`_headers`): the planted sketch opened in 582–612 ms from the tap, 16
requests, 8,917,110 bytes as served (2,835,223 compressed); a sketch from
commands on the same page 40 ms; after Quartz's page change 253–259 ms;
cross-origin isolated the same; 0 refusals, 0 requests off the site. The
slope-angle sketch (1.6 MB, with its picture): 698–769 ms, 18 requests,
10,644,945 bytes (4,473,431 compressed).

## Files downloaded when a page first uses them (#674, v2.0.0)

Some of what a class site carries is too large to put in the website
builder and is not Plantoir's to ship: a PhET simulation (#674, 2.6 to
4.8 MB each, 127 of them) and, with #679, the sounds a tune names (about
2 MB each, 128 of them, 239 MB in all). Russell's rulings of 2026-11-13
(on #674, and on #679 for sounds) are the same for both: downloaded to the
teacher's computer on the first build whose pages use one, kept, copied
into the site from there, and a build with no internet that needs one it
does not have STOPS. `scripts/kept_downloads.py` is that rule, once, for
every kind; the contract is `contracts/shared-rules.json` → `keptDownloads`
and `scripts/test_phet.py` runs every case.

1. **Where: `.downloaded/<kind>/` in the working folder's builds folder.**
   `~/Library/Application Support/Plantoir/builds/<folder id>/.downloaded/`
   on a Mac, `%LOCALAPPDATA%\Plantoir\builds\<folder id>\.downloaded\`
   on Windows, beside the courses' built sites. `root_for(course_dir)` finds
   it from the build's own layout: `PLANTOIR_BUILD_ROOT` when it is set
   (Windows), else the folder the course's `.merged_output` link points into
   (the Mac), else, for a course whose `.merged_output` is still a real
   folder, inside it, so nothing is written among the teacher's notes. One
   copy serves every course and section of the working folder: a simulation
   used by SNC1W and SPH3U is downloaded once (measured in
   `test_one_download_serves_two_pages_and_two_courses`: the second course's
   build asks nothing). The Mac's website builder reads it at the same
   absolute path through the builds folder's mount, so nothing new is
   mounted and the folder is under the home folder, which is all the Colima
   VM can see.
   - **Rejected: per course**, as `.geogebra-cache` is. Each course would
     download the same file, and the clears that keep `.geogebra-cache` name
     one folder in five launchers and two apps (#789); a folder beside the
     courses is cleared by none of them.
   - **Rejected: a folder for the whole computer** under Application
     Support. The Mac's builder sees only its two mounts, and a mount cannot
     be added to a builder that exists without making it again.
   - **Rejected: inside the course or the working folder.** It would sync to
     the teacher's cloud drive, be backed up, show in Obsidian, and travel
     with a copied folder.
   - **Rejected: in the image.** A site uses a handful of 127 simulations
     or 128 sounds, and PhET's files are not Plantoir's to ship (ruling).
2. **An entry** is `<kind>/<name>/<version>/`: the files and `kept.json`
   (each file's SHA-256 and size, where it came from, when, and what the kind
   keeps, such as a simulation's titles by language). It is written into a
   hidden folder beside it and **renamed into place**, so two sections built
   at once (#835b) never read half of one; the second to finish throws its
   copy away and uses the first's. A name or version is lower-case letters,
   digits, dots, dashes and underscores, so a download can never name a path
   outside the folder.
3. **Pinned, and checked every time.** Every file's SHA-256 and size are
   checked against `kept.json` every time an entry is used (a 3 MB
   simulation takes a few milliseconds); an entry that fails is thrown away
   and counts as not downloaded. A kind whose hashes are known in advance
   passes them (#679: `contracts/toolchain.json` → `pins`) and a download
   that does not match is refused before anything is kept. PhET publishes no
   checksum (measured: no header, no file), so a simulation is pinned by the
   version PhET's metadata names and the SHA-256 of what was checked and
   kept; from then on every build uses that copy byte for byte.
4. **Never refreshed on its own; never removed for being unused.** A site must not
   change under a teacher mid-unit, and a build must not need the internet
   once it has what its pages use. An entry is kept however long it goes
   unused (#1232, ruling 295.1). It was removed after 90 days before that,
   which cost a course left from June to late September its copies, to give
   back about 3.4 MB for each simulation. `Store.prune`, at the start of a
   build, removes only a hidden half-written folder older than a day, and
   the versions a newer one took the place of more than a day ago.
   Diagrams, GeoGebra's copies and compiled Swift keep their own 90 days.
   **A new year is the one time a newer version is looked for**
   (`keptDownloads.newYearLook`, rulings 295.2 and 295.3): after a
   section's Roll Over, or after its course is restored from Archived, PhET's
   metadata is asked once about each kept simulation, at the first build
   that shows it and that PhET answers. It is remembered for each
   simulation, not for the section, because Get Ready hides the later
   classes, so a build in September shows only a few of them. A higher
   version is downloaded, checked as a first download is, kept and used. If PhET does not answer within 5 seconds
   (`newYearLook.requestSeconds`; a first download keeps its 30), that build
   asks about no other, and the next build asks again. If it does not
   answer or the file fails its checks, the kept copy serves and nothing is
   said. `kept_downloads.NewYearLook` reads two signs. Roll Over is each
   app's own code, but both write
   `.publish_state/section<N>.published-pages.previous-<date>` in its step,
   so that folder is the sign and neither app does anything more. A restore
   leaves nothing a build could read, so both apps write
   `.downloaded/.looks/restored/<course folder>.json`
   (`BuildOutputLocation.markRestoredFromArchived`), outside the working
   folder so that Undo finds the course as the restore left it. What a
   section has looked at is in `.looks/looked/`.
   Known limits: at any other time a newer PhET version reaches a site only
   after the kept one's folder is removed by hand; a copy serves the whole
   working folder, so one course's newer version is every course's; a
   section never deployed leaves no sign when it is rolled over; and the copies belong to ONE working folder on ONE
   computer, since the builds folder is named by a hash of the working
   folder's path, so a working folder moved or renamed, copied to a new
   computer, or opened on the other platform starts with nothing kept, and
   its next build that shows a simulation needs the internet, or stops.
   Help says to preview once with the internet after moving a working folder
   or changing computers. Rejected: keeping the copies inside the working
   folder so they travel with it (they would sync to the teacher's cloud
   drive and show in Obsidian; `keptDownloads.where.rejected`).
5. **Asking** (`Fetcher`). https only, to the kind's own hosts; a redirect
   anywhere else is refused, so a school's sign-in page is not followed. A
   body larger than 20 MB, or shorter than its `Content-Length`, is refused
   (GeoGebra's lesson: `read(n)` returns short, and a cut-off chunked body
   raises `IncompleteRead`, which is not an `OSError`). Each failure is
   sorted: `notFound` for 404 or 410, `offline` for everything else; whether
   what came is what was asked for (`damaged`) is the kind's own check.
   **`Accept: */*`, never `text/html`**, measured 2026-11-13 against
   phet.colorado.edu: with `Accept: text/html` (curl's and a browser's
   user agent alike), and with Python's urllib, which sends no Accept, the
   simulation came back with a Cloudflare Web Analytics script added before
   `</body>` (`static.cloudflareinsights.com/beacon.min.js`); with `*/*`
   none of six requests did. The file is cleaned anyway (PhET's item 4).
6. **The stop** (`keptDownloads.stop`). A build whose pages students can see
   use something of a kind that is not kept and cannot be downloaded now
   stops before Quartz runs, exit 1, with nothing written to the site, so the
   site built last stays as it was. It prints `❌` and what went wrong (it
   begins with the course code, so both apps' failure explanations lift it),
   then the likely cause, when there is one, and what to do, each on a line
   set in by three spaces; then a table set in by six: its headings
   (`Simulation | Page`, or `Sound | Page`), one row for each thing on
   each page that uses it, however many times the page does
   (`gas-properties | Unit 3/Gas Laws`; the section's own front page is
   `Front page`, as in every other message, never `section1/index`, #1213),
   at most ten and then `and N more`, which counts the rows left out; then
   the marker. The words are Russell's (rulings 318.7 and 325, page
   forty-six), one set for every kind and for both platforms. The apps read
   the lines into short paragraphs and a table (`KeptDownloadsStop` in each
   app), which the failed task's panel draws; a place that shows only text
   gets the same lines (`app-rules.json` → `failureExplanations`). The
   ` | ` between two cells cannot be in a file's name on Windows or in a
   page's name in Obsidian, and the build prints the headings, so neither app
   holds a kind's words for them. Rejected: one sentence with the places
   joined by semicolons, which is what it was until 2026-12-31 (ruling 190:
   a list of data is a table). A preview stops,
   a deploy stops, and a scheduled deploy stops at its hour with nobody
   there (`scheduledPublishStopped`'s line records it), which is why Help
   says to preview once after adding a simulation, before scheduling.

   **A fault in the pass itself stops too** (`notReady`,
   `phetFences.stop.passFails`). An answer of a shape nobody foresaw that
   slips past the checks, a full disk, a folder that cannot be written: when
   any page students can see shows a simulation, the build stops with
   `keptDownloads.stop.first.notReady` (which ends with the Help menu's
   Report a Problem item, `help/menu-paths.json` → `helpReportAProblem`,
   in the form the app's other sentences already give it), naming each
   simulation and page it can still find. When the visibility rule itself is
   what failed, every Markdown file of the course is read as text for its
   fences; when even that cannot be told, it stops naming nothing, with no
   table. With no simulation on any
   such page the build carries on, since nothing is missing. The console
   line before it gives the plain reason only (a full disk's own words),
   never a path and never Python's name for the fault: any other fault
   prints the line with no reason in brackets (the fix review measured
   `AttributeError` and its kind reaching the console). Found by the implementation review: until then the pass
   caught every error, printed one console line and let the build make a
   site with every phet block left as code, exit 0, which is the fault the
   ruling's stop exists to prevent, reached by another road. GeoGebra's
   catch-all, which the code had copied, is right for GeoGebra, whose ruling
   is the opposite one. The answer shape the review measured reaching it
   (`projects` holding a string) is now `damaged` in `PhetSite.metadata`
   itself (`phetFences.stop` case "PhET answers in a shape nobody
   foresaw"). Rejected: a folder problem in place of the stop (the site
   would still build without the simulation), and reusing `damaged` (its
   sentence tells a teacher with a full disk to reconnect).
7. **The marker** `PLANTOIR_DOWNLOADED:` (`keptDownloads.marker`), one line
   per kind per build, only when something was downloaded or the build
   stopped: counts, bytes, seconds and a reason, never a page or a file of
   the teacher's. Both apps read it into the trail as `files for the site
   downloaded` and `files for the site could not be downloaded`
   (`KeptDownloadsReport` on the Mac). It is one of
   `machineLineLength.bounded`.
8. **What #679 calls, unchanged** (`keptDownloads.forTheMusicPiece`; done, as written, in `scripts/music.py`, "Music notation: what the build does" below): a
   kind `sounds` in `keptDownloads.kinds`;
   `kept_downloads.Fetcher(<its hosts>)` to download;
   `kept_downloads.Store(kept_downloads.root_for(course_dir), "sounds")`,
   `.put(name, version, files, expected=<the pinned SHA-256s>)` and
   `.get(name, version, expected=...)`; `.prune(now)` before its pass,
   as `phet.prepare` does; and when a sound is missing and cannot be
   downloaded, `kept_downloads.stop_lines("sounds", ...)` then
   `kept_downloads.marker_line(...)`, printed before `sys.exit(1)` as
   `build_site._stop_for_phet` does. One more table gains the kind: each
   app's words for a kind (`KeptDownloadsReport.kindWords` on the Mac, its
   counterpart on Windows), because
   `KeptDownloadsReportTests.testTheWordsAreTheContracts` holds that table's
   keys to `keptDownloads.kinds`. Not the folder, not the apps' sweep
   exception, not the trail events and not the failure explanation change.
9. **The apps' sweep keeps it.** `BuildOutputLocation.discardBuildsForMissingCourses`
   removes every entry of a working folder's builds folder that is not a
   course or `working-folder.txt`; since #674 it keeps `.downloaded` too
   (`buildOutputLocation.keptDownloadsSurviveTheSweep`, two cases), or the
   next build would need the internet again, or stop. Windows owes the same
   in `BuildOutputLocation.cs` (its `windows` issue). The sweeps that remove
   a WHOLE builds folder (a working folder that is gone, #722; a second
   spelling's copy, #189) take it with them, which is right.

## PhET simulations: what the build does (#674, v2.0.0)

A teacher writes a ` ```phet ` fence naming a simulation (`sim:
gas-properties`, or its address on phet.colorado.edu) and students get a
card with the simulation's picture, its title, the teacher's description
(`alt:`) and a button; a tap opens it in place from the class site's own
copy (06 → S). The split is GeoGebra's: **Python prepares and Quartz
places.** `scripts/phet.py` does everything that can fail; the contract is
`contracts/shared-rules.json` → `phetFences`.

1. **When.** ALWAYS section, straight after GeoGebra's pass and BEFORE the
   folder checks (`build_site._prepare_phet`). It is the one pass that can
   stop a build (item 6), and stops before anything is said or wired.
2. **Which pages.** One scan for the word `phet` anywhere in the page's
   text; `simulations_on_page` then reads each kept page exactly. The
   gate's own visibility rule, as figures and GeoGebra. Rejected: a scan per
   fence opener (` ```phet `, `~~~phet`), as GeoGebra's. CommonMark lets
   spaces stand between a fence and its language, the site reads ` ``` phet `
   as a simulation, and the opener scans skipped that page, so it deployed
   with no simulation and nothing said so (measured by the fix review,
   2026-11-13). `phetFences.fences.cases` carries both spaced shapes, and
   `FenceTests` checks that the scan keeps every case with a simulation.
   GeoGebra has the same gap; it is a follow-up issue, not this piece.
3. **Reading a fence** (`read_fence`, `phetFences.settings`, eleven cases).
   Every line is `key: value`; the keys are `sim`, `alt`, `locale`,
   `screens`; anything else is left out with a note. `sim` takes the name or
   an address (`simNames`, eleven cases). `locale` is any of `fr`, `fr-CA`,
   `fr_CA` and is written as PhET writes it. `screens` is distinct whole
   numbers from 1. Rejected: `height:` (a simulation scales itself to its
   box, and the box has the simulation's own shape), and every other of
   PhET's public settings (the ruling: a page may set only the language and
   the screens).
4. **The language** (`phetFences.locale`, seven cases): the fence's, else
   the course's (`course_config.json` → `locale`), against the simulation's
   own languages: that language and region, else the language, else English
   with a note. ONE all-languages file per simulation (the director's
   direction, 2026-11-13), so a language change never downloads anything.
   Measured 2026-11-13: 127 HTML simulations, 121 with French.
5. **Finding the copy, or downloading it** (`phetFences.download`). A kept
   simulation needs nothing (0 requests, measured in the "kept, and no
   internet" case). Otherwise: the metadata for that one simulation (8,316
   bytes, 0.09 to 0.14 s on this Mac's line), which names its project, its
   current version and its title in each language; the all-languages file AT
   THAT VERSION (`/sims/html/<sim>/<version>/<sim>_all.html`, an address
   that stays downloadable: `natural-selection/1.5.4` answered 200 while
   1.5.17 was current); its 600 px picture (none is not an error). What came
   is **cleaned** of what PhET's servers add on the way
   (`download.removedOnTheWay`: the analytics script of item 5 above;
   measured, gas-properties 1.1.12 came as 3,046,765 bytes with it and
   3,046,404 without, and with it taken out the two are byte for byte the
   same, SHA-256 `11440b2a…fc34f24`), then **checked**: a web page, at most
   20 MB, holding PhET's licence line, the production marker and PhET's own
   brand (a PhET-iO build carries another; the words `phet-io` appear 11 to
   65 times in ordinary builds and are not a test), and no script from
   another site. Then kept (`keptDownloads.entries`). Sizes measured
   2026-11-13: gas-properties 3,046,404 bytes (986,328 gzipped, the size the
   button names), projectile-motion 4,759,792 (1,367,293); a picture
   124,133. Times: 0.14 s for gas-properties on this Mac's line; a school
   line was not measured.
6. **The stop** (`phetFences.stop`, eight cases; `keptDownloads.stop`). Not
   kept, and PhET cannot be reached (no answer, a refusal, a timeout, a
   server error, a redirect elsewhere, a cut-off body): the build stops,
   `offline`. Not kept, and what came is not a simulation (a captive portal's
   sign-in page): stops, `damaged`, nothing kept. **This is the opposite of
   GeoGebra's choice**, where a geogebra.org sketch that cannot be fetched is
   a folder problem and the page shows its lines. The reason is Russell's
   ruling of 2026-11-13: a site that says it built and shows no simulation
   where the page promises one is the fault this prevents; no stand-in card.
7. **A wrong name is a folder problem, not a stop**
   (`phetSimulationsNotReady`, `simulationNotFound`): the internet was
   there, the next build will not fix a misspelling, and the Problems tab
   names the page and line, with up to three close names from PhET's whole
   list (asked only then). The fence stays the code block it was. A wrong
   name is only PhET's own answer for one, an `error` with no projects
   (measured for a misspelt name); an empty answer of any other shape (`{}`,
   `null`, no projects, a project naming no such simulation) is `damaged`
   and stops, since reading it as a misspelling would deploy the page
   without its simulation under a Problems row that blames the teacher
   (the fix review's finding, 2026-11-13). The other
   problems (`simulationNotNamed`, `simulationNotUnderstood`,
   `screensNotUnderstood`, `localeNotUnderstood`) are read from the fence
   alone. None is repairable.
8. **A pasted PhET frame** (an `<iframe>` from phet.colorado.edu) is a phet
   block by the time this pass runs: "Pasted GeoGebra and PhET frames",
   below.
9. **What the site gets** (`phetFences.siteCarries`). For each simulation a
   page shows: `quartz/static/phet/<sim>/index.html` (the kept file byte for
   byte; `index.html` so every host answers `/static/phet/<sim>/` with no
   redirect), `screenshot.png`, and `ABOUT.txt` (title, version, PhET's
   credit line, the licence and terms addresses, where and when it came
   from). The folder is emptied of simulations no page shows and removed
   when none is, so a site with no simulation carries none. The manifest,
   `quartz/plantoir-phet/manifest.json`, is by page then fence key (each
   entry: the simulation, its title in the page's language, the
   description, the address query, the folder, the picture and its size, the
   button's size). **For #901** (a site carries only what pages link to): a
   simulation is linked by its card, a `figure.pl-phet` whose `data-phet`
   names `static/phet/<sim>/` and whose `<img>` names the picture; #901 must
   keep the folder while any built page holds such a card.
10. **The address** (`phetFences.address`): the frame's query always starts
    `yotta=false&allowLinks=false`, then `locale=`, then `screens=`. Measured
    2026-11-13 in headless Chromium 1243 and WebKit 2359 with every request
    off the test host refused: PhET's defaults ask four other addresses as a
    simulation opens (Google Tag Manager, two of PhET's `yotta` reports and
    an `http://` update check); `yotta=false` stops all four. A case that
    drops either fixed setting fails both suites.
11. **Isolation.** `static/phet` is one of
    `codeRunnerBlocks.isolation.engineFolders`, so every file in it carries
    COEP `require-corp` on a publish whose page is isolated for live input,
    and in the preview (`plantoirIsolation.mjs`'s `ENGINE_FOLDERS`, which a
    test compares with the contract). Measured by the planner and again here:
    with no header the frame never opens on an isolated page, in either
    engine; with it, it opens.
12. **Netlify's policy** needs no change: `netlify_badge.py` hashes the
    inline scripts of every built page, the simulation's included. Measured
    on a site with gas-properties: 22 hashes and a policy line of 1,247
    characters, sent with every file of the site. Each simulation adds about
    21 hashes (none shared between gas-properties and projectile-motion,
    measured by the planner). Netlify takes a long header whole, measured
    on 2026-11-14 with a credentialed test site (documentation/07): a site
    of 20 stand-in simulations carrying 421 script hashes wrote one policy
    line of 22,766 characters, and Netlify took the deploy and sent that
    line whole, once, with each of three answers checked. The fallback,
    kept for a site past where Netlify's limit lies (not measured), is to
    move each simulation's inline scripts into files beside it.
13. **Image.** `scripts/` and `support/` change, so every working folder
    makes its builder again once; no layer and no download are added to the
    image.

Windows inherits all of it (the Python runs in its runtime's Python, which
already fetches geogebra.org sketches). It owes the sweep exception, the
trail lines from the marker, the failure explanation cases, the Problems
tab's label, and one real first download measured on the PC (its `windows`
issue).

## Pasted GeoGebra and PhET frames

`scripts/pasted_frames.py` (#1207, #1205; the contract is
`contracts/shared-rules.json` → `pastedFrames`). geogebra.org's frame for
other websites loads advertising in every student's browser (51 outside
hosts measured 2026-12-26), and PhET's reports to PhET and Google. Russell's
rulings of 2026-12-26: Plantoir ships nothing that shows adverts, a built
site depends on nothing outside itself whenever possible, and both frames are
replaced by the site's own copy without being asked.

- **How.** First in the ALWAYS passes, before the figures: in the build's
  copy of each page the frame becomes a ` ```geogebra ` block with
  `material_id:`, or a ` ```phet ` block with `sim:`. The two passes above
  and the site's transformers then do everything else, so a pasted frame has
  one path with a block: the same kept copy, credit line, Problems row and
  stop. The teacher's file is never changed; a problem names the frame's own
  line in it (`lines_in_the_teachers_page`).
- **Where the block goes.** A fence needs lines of its own, so a line with
  words around the frame is split, and the callout or list item it was in is
  kept. Inside HTML (a `<div>` around the frame) the HTML's own indent is
  dropped, since four spaces after an empty line is code. The result is read
  back with the site's own fence rule (`fenced_blocks_the_site_shows`).
- **What is not carried.** The frame's width and height: a sketch and a
  simulation keep their own shape.
- **A frame that cannot be shown is still not published.** It is the block's
  lines, as for any block, and the page is on the Problems tab.
- **Other websites' frames** are published as pasted: the teacher's choice.
- **Rejected:** a `plantoir: note:` line and nothing more, which is what a
  pasted PhET frame had (the adverts would stay); replacing the frame in the
  site's transformer (the copies are fetched by Python before Quartz runs, so
  both would have to read the frame, and could differ).

## Music notation: what the build does (#679, v2.0.0)

A teacher writes a tune in ABC notation in a ` ```abc ` (or ` ```music-abc `)
fence; students see the notation and press Play to hear it, each note lit as
it sounds. Russell's rulings on #679 (2026-11-13): a Play button; every one of
the 128 General MIDI sounds of the sound set abcjs plays, the one named
"gunshot" included (an entry in a standard list; Plantoir's own Help,
guidance and examples never use or feature it); a site carries only the
sounds its tunes need, downloaded at build and kept; and a build that cannot
download one stops, by #674's pattern. The contract is
`contracts/shared-rules.json` → `musicFences` (and `keptDownloads`, kind
`sounds`); `scripts/test_music.py` runs every case, and
`scripts/check_music_rules_against_the_site.py` runs what needs the image.

**Python prepares and Quartz places**, as for figures and PhET:

1. **Finding the tunes.** `music.tunes_on_page` reads the fences with
   `markdown_code.fenced_blocks_the_site_shows` (backticks or tildes, any
   quote depth, list items, a space before the language, never one inside
   HTML the site opens no fence in), after `%%` comments are removed as
   Quartz removes them, so the count agrees with the site's. A page is
   scanned when its text holds `abc` at all (#674's lesson: an opener-shaped
   scan missed ``` abc).
2. **Settings** are `%` lines (one `%`) at the top: `% alt:`, `% play: no`,
   `% sound:`, `% sound V:<voice>:`, `% chords:` (`musicFences.settings`).
   ABC and the Obsidian plugin read them as comments, so a page means the
   same in Obsidian. A known setting after the tune has begun is a note.
3. **Sounds.** abcjs takes a sound only from a `%%MIDI` line (measured:
   `%%MIDI program 73` sets it, `I:MIDI program 73` sets nothing), and Quartz
   removes the text between any two `%%` on a page. So the BUILD writes the
   directive: `%%MIDI program N` after the K: line (the tune's sound) and
   after each body V: line whose voice has a sound of its own, `chordprog` and `bassprog` after K: in the chords' sound
   (`musicFences.sounds.directiveRule`). The emitted text reaches the site in
   the manifest, after Quartz has read the page, so the directive survives.
3a. **A rhythm on a percussion clef** (`musicFences.sounds.percussion`, ruling
   305.8) plays on a wood block unless the teacher names a sound for it. abcjs puts
   such a clef on a drum kit of its own (program 128), where a note on the
   middle line is a short whistle and which no site carries. So once a tune is
   drawn, each voice on that clef with no program of its own is given one, IN
   THE TUNE abcjs HOLDS (`percussionPlaysOn`), by the helper before it answers
   which sounds are needed and by the loader before it plays. The two copies
   of that function are compared by `scripts/test_music.py`: were they to
   differ, a press would ask for a sound the site does not carry. Every line
   of the staff plays the one sound. A drum part beside a melody keeps the
   wood block when only the tune's `% sound:` is named; `% sound V:2:` gives
   it a sound of its own, and a tune that is only a drum part plays in the
   tune's (ruling 318.8). `percussionPlaysOn` tells the two apart by where
   abcjs put the program: the tune's in the tune's own settings, a voice's in
   the voice. That is why the build no longer writes the tune's sound after a
   voice's line, which abcjs never needed. A drum part is a voice that BEGINS
   on the clef: a melody that changes to it keeps the tune's named sound.
   A voice with no sound named that changes to the clef part of the way through
   stays on the drum kit and is drawn with no Play button (`music.can_play`).
   Rejected: writing `%%MIDI program 115` into the text, as `% sound:` does,
   which needs Python to read which voice has which clef and cannot serve
   voices named inside a line (`[V:2]`); abcjs's drum kit; and changing the
   instrument in abcjs's `sequenceCallback`, which knows no clef, so a rhythm
   under a melody whose sound is named (`% sound V:1: flute`) played on piano.
4. **Drawing.** `support/music/plantoir-music.mjs` (abcjs 6.7.2 under
   linkedom 0.18.15, `/opt/vendor/music-engine` from support/music's
   lockfile) draws each tune and answers its SVG, its warnings by line and
   column, its note count and **the set of programs abcjs itself would play**
   (`setUpAudio`), which decides what is downloaded: chord symbols play on
   their own program, so a reading of the settings alone would miss piano
   for a flute tune's chords (plan review M2; measured `[0, 73]` without
   chordprog, `[73]` with it). It also answers the drawing's own width.
4a. **Laying a tune out on the page** (`musicFences.drawing.wrap` and
   `.readable`, `music.layout_of`). abcjs draws each line of the ABC source
   as one staff line and fits it to the staff by closing the notes up; a
   line it cannot fit is drawn wider, and `responsive: resize` then shrinks
   the whole drawing to the page. #679's implementation review measured a
   tune of 240 bars written on one line drawn 7 px tall, with no word from
   the build. So every tune is drawn first with the teacher's own line
   breaks, and one whose drawing is wider than 780 (its staff is 770) is
   drawn again with abcjs's own line breaking (`staffwidth` 740 and `wrap`,
   about four bars a line, broken only at bar lines). The options a tune was
   drawn with go into its manifest entry and the page (`data-music`), so the
   loader draws it again on a press with exactly those. A drawing still
   wider than 1000 after that (a long stretch with no bar line) is a folder
   problem, `tooLongToRead`, and the tune is still drawn.
5. **Kept sounds.** Each sound is one file, `<name>-mp3.js` (every note as
   base64), fetched through `kept_downloads.Fetcher` from the first of three
   places that has it (`musicFences.download.sources`, ruling 305.9: the sound
   set's own page at the pinned commit, a release of this repository, then
   plantoir.app (#1273); how the two copies are made is in RELEASING.md step 6),
   refused unless its SHA-256 is the pin's, kept as it arrived in
   `.downloaded/sounds/<name>/<commit>/`, checked against the pin at every
   use, and decoded into `static/abcjs/sounds/<name>-mp3/<note>.mp3` as the
   site is written. A place that does not answer is not asked again in
   that build, and after a sound that stops as `offline` the rest are not asked
   for, so an address that cannot be reached costs one wait of 30 seconds, not
   one for every sound. The stop is `damaged` only when a wrong file arrived,
   or when every place answered that it has no such file; a place that could not
   be reached beside copies that lack the file is `offline`, because nothing
   arrived. A sound not kept that cannot be downloaded STOPS the
   build before Quartz runs (`keptDownloads.stop`, kind `sounds`, the sound
   in plain words on each page), and a fault in the pass itself stops it
   when a page has a tune with Play (`musicFences.stop.passFails`), so no
   site says it built with a Play button that plays nothing.
6. **Folder problems** (`siteHealth` → `musicTunesNotRight`, the Problems
   tab's Music row): a misspelt sound (the closest names offered; the tune
   plays in piano), what abcjs said (its first problem mapped back through
   the added directive lines to the teacher's line, and how many more), a
   `%%` line (read from the RAW file, so a pair the site removed whole is
   still named; the sentence points at `% sound:`), no K: line, an empty
   tune (left as code), a stretch too long to read (4a), a missing engine.
   A tune abcjs reads with a problem is still drawn, as the Obsidian plugin
   shows it.
7. **A tune in a quiz's choice** is refused as PhET's simulation is
   (`musicFences.quizzes`, `quizCallouts.words.problems.tuneInAChoice`): the
   quiz reader (`quizzes._read_quiz`) and the site (`quizRules.verdict`)
   both find it, and the quiz is a `quizzesNotReady` folder problem. The
   music pass asks the quiz reader which lines open a tune inside a choice
   (`music.tunes_in_quiz_choices`) and reads those tunes as `% play: no`:
   drawn, never with Play, so no sound is downloaded for them and an offline
   build never stops for one. Until the review, a tune there was drawn
   without Play by the site alone, while the build still downloaded its
   sound and could stop for it offline (the review measured a trumpet chord
   in a choice carrying 2.3 MB and stopping an offline build).

**What a site carries.** `static/abcjs/` (abcjs-basic-min.js 511,968 bytes,
147,981 gzipped; LICENSE.md; README.txt) and the sounds its tunes with Play
need, only when a page students can see has one; a site whose tunes all say
`% play: no` carries the drawings alone; a site with no tune carries nothing
and its pages are as before. A sound adds 0.62 to 2.25 MB decoded (median
1.97 MB; piano 1,971,564 bytes in 88 notes). The image gains one layer after
wrangler's: 13 MB, 1,129 files, 18 packages (`npm audit`, 2026-12-28: no advisory.
`support/music/package.json` overrides the domutils that htmlparser2 brings to
4.1.2, past its December 2026 advisories; twelve tunes drawn before and after
are byte for byte the same). The sounds are never in the image.

**Measured (2026-11-14, M4 Pro, Node 22.6.0, headless Chromium 155 and
WebKit 2359; nothing played).**

- The build's drawing and the browser's redraw on a press are identical once
  attribute order and inline-style spelling are set aside (canonical XML),
  for four tunes in both engines, ONLY because getBBox answers no size in
  both: linkedom has none, and the loader sets it for the length of its
  call. Without that the browser measures text, abcjs lays it out
  differently, and the drawing moves on the press.
- All 129 sound files: 319,286,148 bytes, fetched sequentially in 15.7 s on
  this line; decoded in 0.85 s into 11,352 notes, 239,159,247 bytes. Every
  note of piano and flute is byte for byte the sound set's own per-note file.
- abcjs asks for `lead_8_bass_lead`; the sound set spells it
  `lead_8_bass__lead` (the single-underscore address answers 404). The pin
  carries both spellings, so that sound plays from a class site.
- A press on a standalone page, in both engines, on a page isolated for live
  input: 17 requests, all to the site's own host (the page, the loader,
  abcjs, 14 notes from flute-mp3 and acoustic_grand_piano-mp3), a note lit
  within 0.2 s (Chromium) and 0.9 s (WebKit), Stop and Play again. With
  flute-mp3 taken away, or abcjs-basic-min.js, both engines say
  `words.site.couldNotPlay`. The rendered check's own suspended audio
  context (SILENT_AUDIO) is enough: the context stayed suspended throughout.
- abcjs-basic-min.js holds no `eval` or `new Function`, so a Netlify
  publish's script policy (`'self' 'unsafe-eval'` and hashes) needs nothing
  new; it names paulrosen.github.io as its default sound address, which the
  loader never uses (it always names the site's own folder).
- Drawing takes 2 to 17 ms a tune once the helper is up.
- **Long lines** (4a). A line of quarter notes fits its staff up to 9 bars
  (770 wide), is 771 to 772 at 10 to 11 bars, 800 at 12, 1,027 at 16 and
  13,723 at 240; eighth notes overflow from 7 bars. Drawn again with
  `wrap.options`, the 240 bars are 61 staff lines, 770 wide: 5,475 px tall at
  743 px and 4,952 px at a print width of 672 px (7 in) in both engines,
  where the drawing as written was 7 px tall. Two voices of 20 bars go from
  1,303 wide to six staff lines at 770. Eight bars written two to a line
  stay as written (770 wide); `wrap.options` would have joined them four to
  a line. 160 notes with no bar line stay 1,793 wide with or without it
  (55 px tall at 672 px): the `tooLongToRead` problem. The wrapped drawings
  of five tunes are identical in the build and in headless Chromium 155 and
  WebKit 2359 (canonical XML), at 743 px and at 360 px wide. Wrapping 240
  bars took 34 ms. A phone shrinks every drawing to its width (a 770-wide
  drawing is about half size at 360 px), wrapped or not.
- **One audio context a page.** Ten Play and Stop presses made one context
  in both engines, and leaving the page closed it; the first build's loader
  made ten and closed none (the review's count, re-measured on 04d3dda52's
  `music.inline.ts`).

**Rejected.**

- Reading the raw page before Quartz and placing by fence number: two `%%`
  lines can join across a fence boundary, so the counts could differ.
- Asking teachers to write `I:MIDI`: abcjs ignores it.
- Drawing in the browser only (the functionplot pattern): every student
  downloads 512 KB to see a still picture, and nothing is checked.
- A drawing cache like `.figure-cache`: milliseconds saved, a folder and its
  failure modes added.
- jsdom: 4.4 MB to linkedom's 2.8 MB, and jsdom 27 cannot be required from
  Node 22.6 (ERR_REQUIRE_ESM).
- One pin per note (11,352 hashes) instead of one per sound (129).
- Carrying piano in the image so the everyday tune never needs the network
  (plan review item 5, a SHOULD): one path for every sound is what the
  brief named, so the first build that plays any tune needs the internet,
  piano included, and says so. Question 1 in the closing note offers the
  other way, which is a pin and a layer.
- `wrap.options` for every tune: abcjs then reflows every tune its own
  way, so a tune set out a phrase to a line is drawn differently from what
  the teacher wrote (eight bars two to a line came out as two lines of four).
- Only a note when a line holds more than about twelve bars (the review's
  second option): students would still see the sliver until the teacher
  rewrote the tune.
- A staff width from the reader's screen: the build draws once for every
  reader, and the redraw on a press must be the build's drawing.
- Drawing a tune in a quiz's choice without Play and leaving the quiz
  alone (the first build): the build still downloaded its sound, and the
  rule differed from PhET's and GeoGebra's for no reason a teacher sees.
- Inventing `% drums:` now: abcjs reaches the drum kit through `%%MIDI drum`,
  which Quartz removes. A rhythm on a percussion clef is item 3a.
- Carrying the Obsidian plugin as #495 carries TikZJax: it is AGPL-3.0.
- VexFlow, OpenSheetMusicDisplay, Verovio, LilyPond, abc2svg: measured in
  the plan (`contracts/toolchain.json` → pins → abcjs → why).

**Known limits** are `musicFences.knownLimits`; among them, the kept sounds
belong to one working folder on one computer, so a moved folder or a new
computer fetches again (keptDownloads' limit, said in Help).

## 3D models: what the build does (#691, v2.0.0)

A teacher shows a model students can turn, from a ` ```3d ` block or by naming
the file as a picture is (`![[phone-stand.stl]]`); students press a button
that says the size, then drag it or use the seven buttons under it. The
owner's rulings are 305.4 to 305.7 (STL and GLB only; always a press; a
download link only when asked for; what paper gets) and 289 (a built site
loads nothing from other websites). The contract is
`contracts/shared-rules.json` → `modelFences`; `scripts/test_models.py` runs
every case, and `scripts/check_geogebra_rules_against_the_site.py modelFences
3d` runs the keys and fences through the site's own Markdown reader.

**Python prepares and Quartz places**, as for figures, PhET and music:

1. **Finding the models.** `models.py` reads the fences and the embeds with
   the readers the other blocks use, so code, comments and hidden text are
   left alone. An embed of a kind a teacher may think is shown (`.3mf`) is
   read too, so that it can be named as a problem.
2. **Looking into the file**, before a page promises it
   (`modelFences.files`). STL: the binary kind is known by its LENGTH (84
   bytes, then 50 for each triangle), never by its first word, because many
   programs begin a binary file with `solid`, the text kind's own first word.
   GLB: version 2; one whose buffers or images name a file outside itself is
   `pointsOutside`, since nothing may load from elsewhere; one packed with
   Draco, Meshopt or KTX2 is `packed`, because the site carries no
   reader for them, and two of those readers start a `blob:` worker a
   published site's policy refuses.
3. **The manifest**, `quartz/plantoir-models/manifest.json`: for each model
   its file's address on the site, its size in words, its description (the
   file's name without its ending when there is no title either; ruling 349.8), colour,
   height, view, picture and download line. `plantoirModels.ts` puts the
   figure in (06, section X). The site publishes each model once, by its own
   emitter (`siteFiles.declareRule`); one no page shows is not carried.
4. **Folder problems** (`siteHealth` → `modelsNotReady`, the Problems tab's
   "3D model" kind). `modelFences.words.reasons` holds each problem in the
   parts of ruling 306 (`name`, `wentWrong`, `likelyCause`, `whatToDo`), and
   `models.problem_parts` fills one with its place. Today's single cell is
   composed from the same parts (`words.composed`). A block that cannot be
   shown stays a block of text; one with a setting that cannot be read is
   shown without that setting.
5. **A model in a quiz's choice** is refused as a tune is
   (`quizCallouts.words.problems.modelInAChoice`).

**The viewer** is three.js 0.188.0 (MIT; `contracts/toolchain.json` → pins →
`three`), eight of its modules side by side, as `scripts/models_engine.py`
leaves them: each bare `"three"` import becomes a file beside it, by exact
replacements that stop the image build when one no longer matches. Two example
addresses in comments of `GLTFLoader.js` are taken out as well, because the
reader that writes the site's policy (`netlify_badge._imported_origins`) took
them for a host the site imports from. Plantoir's own two files
(`support/gated/three/`) are laid over them. `static/three` (about 2.4 MB, and
about 0.5 MB sent for the first model) is carried only by a site with a model
students can see (`page_features.GATED_ASSETS`), and nothing of it is fetched
before a press.

**The STL reader is given only the triangles** (`modelFences.stl`): three's
own takes a file that begins with `solid` and is longer than its count says
for text, and shows nothing.

**Rejected:** a CDN (ruling 289); `<model-viewer>` (GLB only, and larger);
three.js bundled into every page's script (every site would pay for it); a
model that opens by itself when it is small (ruling 305.5 withdrew it);
allowing `blob:` workers in the site's policy for packed files.

**Known limits** are `modelFences.knownLimits`.

## Circuits students can try (#487, v2.0.0)

A teacher writes a ` ```circuit ` fence naming a circuit file, and students
get a card whose button opens that circuit in a simulator the class website
carries itself. `scripts/circuits.py` does everything that can fail; the
contract is `contracts/shared-rules.json` → `circuitFences`.

1. **Which pages, which fences**: GeoGebra's and PhET's rule, unchanged
   (`figures.pages_students_see`, `markdown_code.fenced_blocks_the_site_shows`).
2. **The file** is looked for beside the page, then from the top of the course
   folder, then in Media (`geogebra.find_in_content`), and is put on the site
   under a name made from what it holds, never the teacher's.
3. **It is checked before it is published** (`circuit_problem`). The simulator
   leaves out a part it does not know and says nothing, so each part is held
   against `parts.json`, the list `scripts/circuit_engine.py` reads from the
   simulator's own source. All of the simulator's own 1,173 example circuits
   pass.
4. **A block that cannot be shown** stays a code block and is a Circuit row on
   the Problems tab, with ruling 306's parts apart (`problem_parts`): a short
   name, a title, a place, a cause when there is one, and what to do. A
   picture that cannot be used is a problem too, and the circuit still shows.
   What an assistant is told (`circuitsNotReady`) says first what students see,
   then each fault as a paragraph of its own
   (`siteHealth.detailUnderItsSentence`; ruling 340). When every fault is about
   a picture (`circuitStillShows`), the first part is left out: students have
   those circuits, so it would be untrue (ruling 349.4).
5. **Nothing here stops a build** and nothing is downloaded.

**The simulator** is made by `scripts/circuit_engine.py` from CircuitJS1's
source at one commit, on both platforms: each change is made exactly once or
the recipe refuses and writes nothing. It takes out the commands that sent a
circuit off the class website, so those cannot come back unseen when the pin
moves: a file still naming one of `NEVER_SERVED` is refused too. **To move the
pin**: change `VERSION`, `TARBALL_SHA256`, `COPY_SHA256` and `CHANGED_ON`, the
pin in `contracts/toolchain.json`, the Dockerfile, `fetch-runtime.ps1`,
`website/site.json` and `support/circuits/spare-copy.txt` (the copy Plantoir
hands on is made again: RELEASING.md), then run `test_circuit_engine.py` with
`PLANTOIR_CIRCUITJS_SOURCE` and `PLANTOIR_CIRCUITJS_MODULES` set.

**A circuit file is somebody else's text.** A circuit can bring parts of its
own, and the simulator wrote their names into a menu as HTML: a file named so
ran a script in the course's page at one right click (tried in Chromium and
WebKit, 2026-12-28). The recipe makes the name text. When the pin moves, look
again at every `innerHTML` in the source that takes a name from a file. The
build cannot be the guard, since a student opens files of their own too.

**Why TypeScript's version and not the older one:** the older is a 4.6 MB
program that writes inline scripts, which a published site's policy refuses.

## Self-check quizzes: what the build does (#563, v1.8.0)

A `> [!quiz]` callout at the left edge of a page becomes a question students
answer and check in their browser; the site's half is
[06 → J](06-quartz-customizations.md#j-self-check-quizzes-563-v180), the rules
`contracts/shared-rules.json` → `quizCallouts`. There is no frontmatter key
and no engine to gate: the callout opts the page in, and the script and
styles ride every site's shared `postscript.js` and `index.css` (ruling Q2).
The build's share is a folder check and two files, ALWAYS, beside the
runnable-code count (`_check_quizzes`):

1. **Reading.** `figures.pages_students_see(..., must_contain="[!")` - the
   gate's own visibility rule, outside Media, only pages that could hold a
   callout - then `quizzes.quizzes_on_page` on each build copy's raw text.
   The reader is line by line, not a Markdown parser (the reason
   `markdown_code` gives): line endings made LF (CR LF and a lone CR, review
   S1), `%%` comments taken out first as ObsidianFlavoredMarkdown takes them
   (S10, keeping a map back to the page's own lines), fenced code skipped
   at any quote depth, then what `quizCallouts.rule` says a top-level quiz
   is. Inside one: the first list holding a task box is the choices (a box
   needs words after it on its line - measured: `- [ ]` alone is plain text
   to the site's parser; a `>` four or more columns past its container's
   content is indented code, and an HTML block - a block-level tag, or a
   line holding only one tag - swallows what follows it to the next empty
   line, as the site reads both: quiz syntax in one at the page's level is
   no quiz, and a list of choices in one makes the quiz `choicesInHtml`, on
   both sides; a ` ```geogebra ` or ` ~~~geogebra ` fence opened inside an
   item of the choices makes it `sketchInAChoice` — #578 stage 5, 06 → Q7 —
   whether or not the sketch itself can be shown, because the site refuses
   it either way); a nested `> [!answer]` or
   `> [!explain]` at the
   quiz's own level is that callout; the rest is the question, whose
   paragraphs (and title) are where blanks are counted. `verdict` - the
   mirror of quizRules.ts's, with the problems in `recognise.order` - says
   what the quiz is. The mirror PARSES answer lines (`parse_answer_line`)
   and never checks what a student typed: that is quizRules.ts's alone.
2. **Lines in the teacher's file.** A build copy can carry lines the
   teacher's page does not (rewritten frontmatter, a removed region), so
   each quiz is matched to the one in the teacher's page with the same
   title, counting equal titles in order (review N8), and a problem keeps
   its distance from the quiz's first line - the answer line for an answer
   problem, otherwise the quiz's first line. One that cannot be matched
   loses its line (`quizLineNoLine`).
3. **What the teacher and an assistant are told.** One line per quiz that
   cannot be checked:
   `plantoir: error: Units/Practice.md: quiz 3, line 41: <quizCallouts.words.problems[reason]>`
   (`line 41` alone for a quiz inside a list or callout, which has no
   place), and ONE folder problem per section build, `quizzesNotReady`
   (at most ten named, after every other finding), surfaced by both apps
   and recorded on the trail as the existing "found a problem with this
   course's folders" - no new trail event. It never stops a build (the
   ruling for #493): one question must not keep a site from being built,
   and refusing would break the preview the teacher is fixing it in. Not
   repairable (`siteHealth.repair.neverOffered`).
4. **The two files** (`quizzes.write_quiz_files`, every build, the same
   bytes for the same input): `quartz/plantoir_quiz.json` carries only the
   words (`words.site`, `words.problems`), because the page's script
   bundles it and must change only when the words do; and
   `quartz/plantoir_quiz_pages.json` carries `examined` (every page read,
   by its path in the site's content) and, for each page with a quiz, how
   many top-level and nested quizzes it found and which it reported. The
   transformer reads both with `fs` (mtime-cached). An unreadable contract
   writes empty words, and the site then renders every quiz as not ready -
   never with its answers on show.

**The safety net** (`quizCallouts.safetyNet`, review S4). The site renders
what IT read; for a page this check examined and that is published, it
compares counts and, quiz by quiz, whether each side found a problem, and
says `plantoir: error: <page>: quiz <n>, line <L>: <readDifferently>`
where they differ (the line from the pages file's `lines`; when the
top-level counts differ, "the quiz at line L" of the first quiz the check
found; when only the quizzes in a list or callout differ, "a quiz inside a
list or another callout at line L" from `nestedLines`) - quiet otherwise. It relies on `build --concurrency 1` (the line
reaches the build's output from the one parsing thread, review N1). Since
#644 each line is also recorded, and the site's emitter says them all as
ONE `quizzesReadDifferently` folder problem, after any
`runnableCodeShownAsPlainCode` and in the same call (above, "…and the quiz
safety net").
Measured: a `- [ ] ` choice with nothing after the box was read as a box
here and as text by the site, and the net said so on its first build; the
rule was then corrected on both sides and pinned (`aBoxNeedsWordsAfterIt`).
A page students cannot see is parsed by Quartz too and never named.

**The live-preview edge.** As for runnable code: Quartz's own rebuilds of
the merged copy, which a teacher's edit never reaches (see "A running
preview does not follow edits", below), do not re-run the check or rewrite
the files, so a quiz added to that copy while a preview serves is rendered
by the site's own reading (its verdict is the
site's, the same rules), and its folder problem and any safety-net line
come with the next Preview.

**Measured** (2026-10-17, M4 Pro, macOS 26.6, the branch's image): the
verify fixture's 35 quizzes (every recognise case on one page) were read
alike by both sides - every kind and every problem, with no safety-net
line; EXC2O built with the pre-branch image and with this branch is 297 of
302 pages and feeds identical once Quartz's random list ids and build
times are set aside, the other five being folder and tag listings ordered
by build time, which differ between two builds of the SAME image too
(measured: six differ there); MPM2D's `Similar Triangles Practice` (eight
top-level `[!answer]-` callouts), a page of look-alikes and its CR LF twin
are identical.

## Two builds of one course writing its shared files (#835, F2 and F3)

Two builds of one course can run at the same moment: one copy of Plantoir
building two sections, and since #835 two programs. Two of the files a build
may write belong to the whole course, and both were made safe for two writers.

**`course_config.json` (F2).** Preflight writes it back when discovery finds a
new shared folder or file (`_atomic_write_json_with_backup`). Every write went
through one fixed temporary, `course_config.json.tmp`, so one writer renamed
the other's half-written file into place: in a stand-in of two writers, 200
writes each, 224 and 301 reads met a file that was not JSON, and one trial
ENDED that way (2026-11-13). Each write now makes its own temporary
(`tempfile.mkstemp`, `.course_config.<random>.tmp`) and renames it, keeping the
config's permissions; the backup is copied to a temporary of its own and
renamed too, so a reader never meets a half-copied backup. A writer killed
mid-write leaves its hidden temporary behind (one per kill, the #835
implementation review); the next write removes temporaries of its own two
name patterns that are older than a minute, and nothing else in the course
folder.
`scripts/test_shared_writes_two_at_once.py`: dev's code 80 to 122 bad reads of
the config and about a thousand of the backup in five trials; the new code 0.
Both apps' own writers already used a unique temporary (`Data.write(options:
.atomic)` on the mac), so only the Python changed. In real paired builds the
write landed once in ten trials and never collided; the fault is rare and real.

**On Windows the rename itself can be refused (#874, step 0 of the Windows
v2.0.0 run, 2026-11-13).** `os.replace` there cannot replace a file another
process has open without `FILE_SHARE_DELETE` — a reader's `open()`, the other
writer's copy of the config into its backup, .NET's `File.ReadAllBytes` — and
raises `PermissionError` (WinError 5) for that moment; the writer printed
"Failed to write" and the build carried on as if it had written. Measured on
Windows 11 Pro 26200 (Lenovo 20QES70500, i5-8365U, 16 GB), Python 3.14.10,
two writers × 200 writes × 5 trials with a reader beside: **1,136 of 2,000
writes lost** with one try. `_replace_retrying_on_windows` asks again on
`PermissionError` on `os.name == "nt"` only, waiting 2 ms longer each time,
up to `_WINDOWS_REPLACE_TRIES` (see the measurement in that comment); on the
mac and in the container `os.replace` is called once, as before. The writer
now also RETURNS whether it wrote (`True`/`False`); the build's own caller
does not read it, so a build behaves as before, and the test counts lost
writes with it. A reader on Windows still meets a few refused opens per run
(the file being swapped in), so the test's reader asks again there. **The
app's own readers (#874, 2026-11-21):** every Windows reader of
`course_config.json` goes through `CourseConfiguration.ReadBytes`, which asks
again (`HeldFiles`, the same bounded pauses as `ObsidianFigureAddOns`), and a
read still refused is "could not read just now", never "no settings": a Save
then refuses rather than writing its whole copy over the build's, and the
course stays in the sidebar with the settings last read. Measured on the
first Windows VM (Windows 11 ARM64) against a second process replacing the
file with `MoveFileExW(…, MOVEFILE_REPLACE_EXISTING)`, `os.replace`'s call: a
C# reader that does not ask again met only sharing violations (86 in 476
rounds), never access denied; Python's `PermissionError` covers both, which
is where "access denied" in the step-0 notes came from.

**The date pass (F3).** Two sections dating one shared page each write their
own `createdSection<N>` (`_replace_the_page_safely`). Its last look at the page
and its rename were two steps, so both could see the page unchanged and the
second rename threw away the first's date while both said "written" (100 of
300 in the measurer's stand-in; 266 to 281 of 300 in the test's, which starts
the two on a barrier). The look and the rename now run under one exclusive
lock for the course: `fcntl.flock`, or `LockFileEx` on Windows, which waits the
same way (`_HoldingTheCourseDatingLock`), on
`.merged_output/.dating.lock`, the course's built-website folder, never among
the teacher's files; with no built-website folder yet, a file in the temporary
folder named for the course's path (both builds of a working folder run in its
one builder, so they share it). Held, the second build sees the first's write
and declines, and its next build dates the page again: a "changed after the
build began" rebuild once, which already happens inside one app. 0 lost with
the lock. Windows had none until #868, and lost 48 to 66 of about 360 dates in
three runs of `--measure-dates` in a VM (2026-12-24). Rejected there:
`msvcrt.locking`, which looks once a second and gives up after ten.
The wait has an end (`_LONGEST_WAIT_FOR_THE_COURSES_LOCK`, 60 s, reached only
when the holder is frozen); past it the build goes on unlocked, as it does when
the lock's file cannot be opened. The 60 s are for the whole build, not for
each page: once a wait has been given up, the rest of that build takes the lock
where it is free and otherwise goes on at once.
One lock for the course rather than one per page: it is held for the length
of one read and one rename, so serialising two different pages costs nothing
a teacher could notice, and there is one file to look for. Rejected: a lock
file in the course folder, which is the teacher's vault.

**The three that were left (#868's review, 2026-12-24).** Each was read,
changed and written with no guard. What `scripts/test_shared_writes_two_at_once.py`
counts, two processes at a time, on a Mac:

| File | Before | Now |
|---|---|---|
| A folder's `index.md`, given the excluded-folder note. It was emptied and filled again, so a second build could write the note over nothing | 88 to 98 of 1,000 pages lost the teacher's words; 50 of 50 dates written in between were erased | 0 of 5,000; 0 of 50. Through `_replace_the_page_safely`, worked out again when the page changed (`_write_the_changed_note`) |
| `course_config.json`, when each section finds a new folder. F2 stopped a half-written file, not a lost write | 79 to 100 of 100 lost one folder | 0 of 500. `_preflight` holds the course's lock around its second read, the compare and the write; the other build then starts again from the new file |
| `courses/.gitignore`, emptied and written again by every deploy | 173 to 229 of 2,000 lost a line of the teacher's | 0 of 5,000. Missing lines are added at the end; a whole file is not written |

The lock is on an open file, so nothing that holds it may take it: the comment
at `_HoldingTheCourseDatingLock` names the two functions that do, and a test
reads the source to see that neither can reach it again. The apps' own writers
of these files do not take the lock; they compare and rename.

## Stage 4: Configuration patching

The remaining per-section settings from `course_config.json` are applied to
the scaffold: the sidebar omit set, folder click behaviour, footer HTML,
page title (emoji + course code or custom label + optional `S<N>` marker),
locale, per-section colour scheme, and the social-media-preview emitter
toggle. Each is detailed in
[customizations §C2](06-quartz-customizations.md#c2-applied-on-every-build).

**Before the omit set is written, the section's copy of the sidebar filter is
brought up to date** (`ensure_sidebar_hide_rule_current`, issue #265). Each
section's `quartz.layout.ts` is a copy made once, when the section is first
built, so a change to the filter (`setup_course.EXPLORER_BLOCK`) reaches only new
sections unless something repairs the old ones. It runs right after the anchor
check, in the ALWAYS part of the build, and is idempotent: a file whose every
`Component.Explorer(` block carries `CQ4T-HIDE-RULE: v2` is left byte for byte;
otherwise every block is replaced with the current one (the omit set and
`folderClickBehavior` are rewritten just after, as on every build) and the result
must carry the marker in every block and a wired anchor — or the build refuses,
the way the anchor check does, rather than guess at a hand-edited file. **On the
mac this seldom runs**: a changed toolchain gets a new container, whose
`/tmp/quartz-builds` is empty, so the section is recopied from the image, which
already has v2. On Windows the build folder (`%TEMP%\quartz-builds`) persists, and
this is where the change actually lands. It was proved the Windows way on the
mac: a v1.3.1 build into a persisted `PLANTOIR_WORK_DIR`, then a rebuild with the
new scripts and no `--full-rebuild` — the console said "Reusing existing" and
"Brought the sidebar's hide rule up to date", and the built sidebar hid exactly
the stored names. What the rule itself is: [06 → B1](06-quartz-customizations.md).

Two more things happen here, fresh on every build:

- **The landing-page title is computed** (`computed_landing_title`, in
  `scripts/course_names.py`) from
  the CURRENT settings — `course_name` (cleaned of control characters first,
  `scripts/course_names.py`, #780; when nothing is left, the short title
  looked up for a known course code, else the code, #986;
  [08 → "Control characters in `course_name`"](08-course-config-reference.md)), the per-section
  `show_grade_in_title` toggle (default on; a legacy course-wide boolean
  is honoured), and the per-section `show_section_marker` setting, which
  governs the `", Section N"` suffix — and written into the MERGED copy of
  `content/index.md` only. The teacher's source file is never rewritten,
  a course rename reaches the site on the next build, and the behaviour is
  deliberately literal: no name is ever edited to avoid a repeated grade
  (the app warns instead, and the teacher decides).
- **The social sharing card is drawn.** `social_card.py` (Pillow) renders
  a 1200×630 card — the section's colour-scheme light background, the
  course name large in the header font (the site's link colour: scheme
  `secondary`, made readable where it is too faint, #1195;
  auto-sized, at most two lines; it is the landing page's
  title, grade included, without its `", Section N"`, from the same
  `computed_landing_title`, Russell 2026-12-23), and the course emoji beside the course
  code (plus the `S<N>` marker when enabled) in the body font — and writes
  it over the scaffold's `quartz/static/og-image.png`, which the site's
  head already links as its share image. No logo and no domain (Apple's
  share sheet overlays the domain itself). A failed draw prints a warning
  and never fails the build. The two fonts are opened only when they are
  ones Plantoir offers ("The social sharing card opens only Plantoir's own
  fonts (#766)", below).

Additionally, `course_config.json` itself is copied to
`<output>/quartz/course_config.json` and the patched Explorer components'
import paths are pointed at it — the Explorer *reads course configuration at
site-build time* to know which folders are expandable. Since #999 that copy,
like the one at the output root, is the build's ONE reading of the settings
(`BuildSettings`), not a fresh copy of the file: [08 → "One build reads the
settings once (#999)"](08-course-config-reference.md#one-build-reads-the-settings-once-999).

### A site serves its own fonts (#566)

No page of a built site asks Google for a font. Until 2026-12-31 every page
linked `fonts.googleapis.com/css2`, whose stylesheet named faces on
`fonts.gstatic.com`. The rule, the words and the cases are
`contracts/shared-rules.json` → `siteFonts`; the owner's rulings are on #566
(2026-11-13: a font not on Plantoir's list is downloaded once at build and
put in the site) and 313.22 (2026-12-30: do it in v2.0.0).

**What the build does.** `build_site.install_site_fonts`, in the ALWAYS
section, reads the three names out of the section's own `quartz.config.ts`
and hands them to `scripts/site_fonts.py`, which writes
`quartz/static/fonts/fonts.css` with each font's faces and licence in a
folder beside it, and removes what an earlier choice left. `patches/Head.tsx`
links that stylesheet on every page, relative to the page and
`spa-preserve`, as KaTeX's is (#494), so it is found under a sub-path, on a
second host, in a folder publish and by the print frame. `Head.tsx` is copied
into the section on every build, so an existing folder stops asking Google at
its next build with no full rebuild. When all three fonts are the device's
own the stylesheet is empty but there: every page links it.

**Where the faces come from.** `support/webfonts/` holds the 18 fonts the
apps and `setup.sh` offer and Quartz's own two defaults (Schibsted Grotesk
and Source Sans Pro, which a course whose settings name no fonts is set in):
270 WOFF2 files, 6,261,320 bytes, each named by its own SHA-256 and pinned,
with the stylesheets and licences, in `webfonts.json`. `support/` is copied
into the image by the Dockerfile and beside the Windows app by
`Plantoir.csproj`, so neither platform downloads anything for them. They are
made on purpose by `support/webfonts/make_webfonts.py`, never by a build. A
site carries only its own fonts' files.

**Why the pages look the same.** Each role's stylesheet is the `@font-face`
blocks Google gives for the exact request Quartz made for that role, with
only the address changed: same family, weights, styles, `display=swap` and
`unicode-range`. Google serves different files to different browsers. The ones
carried are those it serves to Windows, the only set that keeps the hinting
Windows draws small text with; a Mac ignores hinting (measured 2026-12-31:
238 files and 5,541,344 bytes for Safari, 5,900,824 for Windows, over the 18
fonts in all three roles; the stylesheets are the same but for the
addresses). Google also answers some requests, and not others a minute later,
with files cut for that one request (`/l/font?kit=…`); the maker asks again
until it is given the plain ones, and two runs then agree byte for byte.

**A font a teacher typed** is asked of Google by the build, once, and kept in
`.font-cache` beside the course's built sites (as `.figure-cache` is), shared
by its sections. A kept file is checked against its name before it is used,
and a face whose length is not the one in its own header (cut short in
transit) is never kept. **Its licence text comes with it**, from
`raw.githubusercontent.com/google/fonts` (`ofl/<font>/OFL.txt`, then
`apache/…/LICENSE.txt`, then `ufl/…/UFL.txt`), is kept beside the faces and
goes into the site with them: the Open Font License allows a copy only with
the licence, and Google takes the licence out of the font files themselves.
A font whose licence cannot be had counts as not downloaded.

**One limit for all of a build's downloads: 20 seconds**
(`mostSecondsForAllFonts`). Where a network drops the requests without an
answer, each would otherwise run to its own 15 seconds, for every font and
every address of a host, on every build. Three typed fonts came in about 1
second (2026-12-31), so 20 leaves room for a slow connection; what one build
kept, the next does not ask for again.

Offline before it was ever downloaded, or a name Google does not have: the
site uses each device's own font, one build line says so
(`siteFonts.words`), and the next build tries again. No build ever stops over
a font: when the fonts cannot be set up at all, a line gives the computer's
reason and what to do.

**The six sentences** are the owner's (ruling 325, 2026-12-31): five build
lines, and `typedPair`, which `setup_course.py` prints after a typed pair.
Where a teacher can put it right, the sentence says how. `wordCases` holds
each one as it is read, and `test_site_fonts.py` compares it with what the
code prints.

**Rejected.** *Quartz's `cdnCaching: false`*: it asks Google on every build
and writes absolute addresses on one host. *The TrueType files in
`support/fonts/`*: Merriweather alone is 4.6 MB there. *Converting at build
with fontTools*: a new package in both runtimes, and files no browser gets
today. *A fallback to Google's address*: it would bring the other website
back on exactly the copies that lack a font.

**Outside this rule:** Quartz's own `CustomOgImages`, when a build asks for
it, still fetches a font while BUILDING. No page asks for anything.

### The social sharing card opens only Plantoir's own fonts (#766)

**Why.** Pillow 12.3.0's FreeType decodes WOFF2 fonts with Brotli 1.2.0,
which CVE-2026-111497 affects (1.0.3 to 1.2.0, fixed in 1.2.1, as the #766
plan read Debian's tracker on 2026-11-11), and no Pillow release carries a
fixed Brotli yet: [02 → Pillow's Brotli](02-docker-image.md#pillows-brotli-766).
Before #766 `social_card._font_file` joined the course's header and body
font names onto `support/fonts/` with `.ttf` added and no check, and
FreeType picks a font's format from its bytes, not its name. **Measured
in `quartz-teacher:dev-test` (2026-11-12)**: a WOFF2 file copied to
`/tmp/Disguised.ttf` (its first bytes `wOF2`) and named by the absolute
path `/tmp/Disguised` was opened by the old code through the decoder
(`('IBM Plex Serif', 'SemiBold')`); the new code drew Inter. A
`course_config.json` is not always the teacher's own: Import Courses for
Reference copies a colleague's settings, and a restored archive brings its
own.

**What it does now.** `contracts/shared-rules.json` → `socialCardFonts` is
the rule and its cases. A name is used only when it is one of `fonts` (the
18 families Plantoir bundles, each mapped to its file), exactly as the apps
write it once the spaces at either end are taken off (no two of the 18
differ only by case, and a test keeps it so). An empty name and the system pairing `Helvetica, Arial` use Inter
and say nothing, as before. Anything else (a font Plantoir does not offer,
`PlayfairDisplay` without its space, a path) is never joined into a path:
the card is drawn in Inter, and the build prints
`socialCardFonts.wording.unknownFontName` once per name, header first,
after the card is drawn. The sentence ends by saying what to do: choose one
of the fonts listed in Course Settings. The name is shown with control, format and
line-separator characters removed and cut at 60 characters
(`shownName`), so it cannot start a console line of its own. The card
never fails the build over a name. `scripts/test_social_card_fonts.py`
runs the cases through the card's own functions, plants a real font at an
absolute path and beyond `../` (both opened by the old code, measured),
checks every listed file is plain TrueType (`00010000`), and pins the mac's
`FontCatalog` and `BundledFontList`, Windows' `StaticCatalogs` and
`setup_course.py`'s lists to `fonts`. `verify.sh` runs its card half again
inside the image.

**No trail event.** The sentence is a build line in the console, like the
card's other build lines, and nothing new is done in the app.

**Rejected.** *Checking that the joined path stays inside `support/fonts/`*:
it still opens any file that later lands in that folder, and tells the
teacher nothing. *Matching without case or inner spaces*: neither app writes those
forms, and one exact list is what the three catalogs are pinned to.

**Where else a name comes from.** Neither app writes a name off the list,
but `setup.sh` does: its font menu's option 8 takes any custom pair, which
the website carries (#566) and the card has never been able to
draw (before #766 it fell back to Inter silently). Such a course is told on
each build, which is correct: the card does not match its website. The
option stays, because the website does use the font, and since #766 it says
when the pair is chosen that the card will use Inter for it.
`test_setup_course_offers_only_listed_names` pins the numbered menu only.
*Moving Pillow to 13.0.0*: it carries the same Brotli 1.2.0.

## Stage 5: Dependencies and the actual Quartz build

**A build for publishing stops that section's preview.**
<a id="a-build-for-publishing-stops-that-sections-preview"></a>
A preview does not stop when the launcher that started it is killed: on the mac
the Python and the node server both live inside the container, and the Python's
sync watcher keeps mirroring the SERVE build to the host every second. A
`--build-only` run alongside one is therefore overwritten within a second of
finishing, and what gets published is the preview — live-reload client and all.
So `--build-only` stops the preview serving that section first.

It does so **before its first write into the section's workspace**, which the
preview's server watches. Until 2027-01-01 the stop came only just before
Quartz ran, about a minute later: the server spent that minute rebuilding from
files the deploy was half way through writing, and once, on a PC, read half of
`base.scss` and ended by itself, so `verify-deploy.ps1` found nothing stopped.
The later stop stays, for a preview started while the build was under way.
`scripts/test_deploy_stops_preview_first.py` holds the order.

It is matched by the section's own BUILD DIRECTORY, which is on the serve
process's command line, and deliberately **not** by port: a build-only run is
never given one, so an earlier version killed whatever held the default 8081 —
a different section's preview, in the ordinary case of previewing one section
while publishing another. Match on the directory plus a trailing separator, or
`section1` also matches `section10`.

The process list comes from `stop_preview.read_snapshot()`, which asks the
platform: `/proc` on Linux and inside the container, `Get-CimInstance
Win32_Process` natively on Windows. Until 2026-09-05 `/proc` was the only
reader, so on Windows the list came back empty, this stopped nothing, and the
overwrite race above was live on that platform for every publish made while a
preview was running. That is why the reader is a dispatcher rather than a
constant: a rule that silently answers "nothing" on one platform is worse than
one that is missing there, because it looks implemented.

**Which processes belong to a section is one rule, and it lives in
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`stopPreview`,** implemented once in `scripts/stop_preview.py`. Read that
before changing anything here. It answers two different questions:

| | Asked by | What it stops |
|---|---|---|
| `everything` | the launcher's `--stop` | the server, the build, the driver, and every child of them |
| `servingOnly` | `build_site.py --build-only`, above | only the preview SERVER that would overwrite the build |

The distinction is not fussiness: a build for publishing must never stop a
build, because the build it is protecting is itself a build of this section,
and the process asking is the one the rule would otherwise recognise.

A process belongs to the section on any ONE of three kinds of evidence —
its working directory is inside the section's build folder, its command line
NAMES that folder, or it is `build_site.py` carrying this course and this
section — **plus every descendant of a match.** It is a disjunction because
until 2026-09-05 this question was answered in three separate places
(`preview.sh`, `preview.ps1`, and here), and those three turned out not to be
three copies of one rule but three PARTIAL ones: a working directory sees a
child launched by a relative path, which carries no directory to match on
(`npm install` runs exactly that way), while a command line sees the Python
driver, which never calls `os.chdir` — it passes `cwd=` to its CHILDREN — and
therefore sits in the container's `/teaching` for the whole build. Through
every in-process phase of a build the driver is the only process there is to
find, and a sweep by working directory found nothing and said so. Only the
PowerShell copy walked descendants.

Every comparison ends at a BOUNDARY rather than being a substring test. That
is not a detail either: `…/section1` is a prefix of `…/section10` and
`--section=1` is a prefix of `--section=10`, and both had already stopped the
wrong section on one platform.


- **Pre-baked dependencies:** If `node_modules` is not present in the workspace,
  it is symlinked instantly from `/opt/quartz/node_modules` in the image. `npm install`
  is only invoked if explicitly requested with `--force-npm-install`.
- The environment sets `TZ=UTC` and a fixed `SOURCE_DATE_EPOCH`
  (2024-01-01), nudging build tooling toward reproducible output —
  part of the [determinism strategy](07-deployment.md#why-determinism-matters)
  that keeps Netlify uploads small. It is built by
  `toolchain_paths.node_environment`, which also adds
  `--disable-warning=DEP0040` to `NODE_OPTIONS` (#640): on Node 22 Quartz
  v4.5.0 prints a `punycode` deprecation on every build, and only that one
  warning is silenced ([02](02-docker-image.md) → "Node 22 (#640)").
- **Preview mode (default):** kills any process holding the requested
  port (`lsof`, that port only — several previews can run at once). This is
  the one place a port is still the right handle, because here the port is
  known and leased; everywhere else, see the rule above. Starts a
  lightweight background synchronization watcher thread that polls `public/` and
  mirrors changes to the host's `.merged_output/section<N>/public/`, then
  runs `npx quartz build --concurrency 1 --serve --port <8081-8084>
  --wsPort <port+1000>` (the websocket port keeps concurrent previews'
  live reload from colliding). The teacher browses the HOST address the
  launcher printed. Quartz's watcher watches only the MERGED `content/`, not
  the course folder, so an edit a teacher makes reaches the preview on the
  next Preview, on both platforms ([A running preview does not follow
  edits](#a-running-preview-does-not-follow-edits-671)).
- **Build-only mode:** `npx quartz build --concurrency 1`, verifies
  `public/` exists in `/tmp/quartz-builds/...`, and performs a one-shot
  sync to the host `.merged_output/section<N>/public/` and `course_config.json`.
  This is the path `deploy` uses.

> **Why `--concurrency 1`?** Quartz's parallel transpile workers can stall
> or crash silently inside a resource-constrained Docker container. A serial
> build is modestly slower but reliable.

### Stopping a build: exit 130, and no traceback

Pressing Cancel in the progress view while a preview is building goes through the app's
cancel path (`ScriptRunner.cancelByUser`), which types a `^C` into the
console. Through the launcher's `docker exec -it` that arrives inside the
container as SIGINT, and Python raises `KeyboardInterrupt` wherever the build
happens to be — usually inside a `subprocess.run` waiting on node. Until
2026-09-23 nothing caught it, so the last thing in the console, and in any
problem report, was a Python traceback: measured in a real report of
2026-09-19 as 21 lines and 1,230 characters of container paths and
`subprocess` internals, sitting inside the 8,000-character tail the app reads
for failure explanations and the preview address (GitHub #223).

`main()` now catches `KeyboardInterrupt` around `build_section_site` and calls
`sys.exit(130)`, printing nothing. Measured with the real `main()` and the
build replaced by a long `subprocess.run`: before, exit −2 (killed by SIGINT)
and 33 lines of traceback on stderr; after, exit 130 and nothing.
`subprocess.run` has already killed its child by the time the interrupt
reaches `main()`, so no node server is left behind. Pinned by
`scripts/test_stop_quietly.py`, which Windows' `PythonToolchainTests` runs too
(its real-SIGINT case skips there).

- **A deploy that has said "Deploy complete" ends 0, not 130 (#1136).** The
  website is out, so a Cancel from then on does not end the program: 07, "Versions
  Undo can no longer use are deleted". Pinned by
  `scripts/test_cancel_after_deploy_complete.py`.
- **Why 130 and not 0.** 130 is what a shell reports for a program killed by
  SIGINT, and what `docker exec` passed on before, so every reader of the exit
  status sees exactly what it saw. 0 was REJECTED: `deploy.py` runs this build
  with `check=True`, and a Stop during a publish's rebuild would read as a
  finished build and go on to upload a half-built site.
- **Why nothing is printed.** A line here would be a new sentence a teacher
  reads, owed to the wording pass and the contract, for a moment the app
  already describes itself (the task's "stopped" outcome).
- **One handler, not one per `subprocess.run`.** The issue offered both;
  `build_site.py` has no bare `except:` and no `except BaseException`, so
  nothing inside the build can swallow the interrupt and carry on, and the one
  handler covers the npm install, the build-only run and the serve run alike.
- **This is the `^C` path only — do not "extend" it to SIGTERM.** The app's
  other stop (`stopByUser`, which terminates the host shell) and
  `stop_preview.py` (SIGTERM by default) already end Python without a
  traceback, because SIGTERM does not raise `KeyboardInterrupt`.
- **A publish, the same way (GitHub #259, 2026-09-25).** `scripts/deploy.py`
  had no `KeyboardInterrupt` handling either, so Cancel during a publish still
  printed its traceback. It now enters through `run_until_stopped()`, which
  calls `main()` and turns `KeyboardInterrupt` into `sys.exit(130)`, printing
  nothing. Measured with the real `deploy.py` under `pty.fork()` and a `^C`
  written to the pty, the build swapped for a long `subprocess.run` (host
  Python 3.14; the image's 3.11 prints fewer caret lines): during the
  production rebuild, exit −2 and 26 lines with one traceback before, exit 130
  and nothing after; at the surname question (`input()`), exit −2 and 10 lines
  before, exit 130 and nothing after.
  - **Around `main()`, not inside it.** Wrapping `main()`'s ~290-line body was
    REJECTED (a re-indent diff over the whole publish path), and so was moving
    the body into a new function: `test_deploy_netlify_headers.py` reads
    `inspect.getsource(deploy.main)` to prove the Cloudflare branch returns
    before the badge writer, so `main`'s body has to stay in `main`. One
    handler covers every place a publish can be waiting — the rebuild's
    `subprocess.run`, both questions, an upload, wrangler — and the two
    guards below cover a child that is seen leaving first.
  - **The Cancel that arrives through the build first.** The `^C` reaches the
    rebuild child and `deploy.py` together. Usually `deploy.py` is still in
    `waitpid` and hears its own interrupt first; if the child's exit is seen
    first, `subprocess.run` raises `CalledProcessError` with 130 (the build's
    own quiet exit) or −2 (killed outright), and `rebuild_for_production` used
    to print "Production rebuild failed" and exit 1. It now exits 130 for
    those two statuses (`build_was_stopped_by_the_teacher`), and 1 for any
    other. Not reproduced by hand — the race is narrow — so it is pinned by a
    test that raises the error directly.
  - **The Cancel that arrives through wrangler first.** The same race on the
    Cloudflare leg: `deploy_to_cloudflare` exits 130 when wrangler reports 130,
    −2 or 0xC000013A (Ctrl-C on Windows) —
    `STATUSES_OF_A_PROGRAM_STOPPED_BY_A_CANCEL`, which the rebuild's guard
    reads too — instead of raising "Cloudflare's deploy tool exited with
    code …" with a traceback. Measured inside the image with a stand-in API
    that never answers: **wrangler 4.80.0 and 4.156.0 both exit 0 on SIGINT**
    (re-measured for #699, 2026-10-31, under Python's `Popen` with SIG_DFL
    restored, SIGINT at 2 s and at 6 s: 0.01–0.02 s each), so the guard
    cannot see that shape — `deploy.py`'s own interrupt is what covers it, and
    with the whole group signalled, as the app's `^C` does, the real wrangler
    run exits 130 with nothing on stderr and no wrangler left running. (A
    harness that starts Python with SIGINT ignored — any `&` job in a
    non-interactive shell — shows the danger: wrangler leaves with 0 and the
    leg reads as published. Restore `default_int_handler` in such a harness.)
    **Since wrangler 4.159.0** (#1066 pins 4.171.1) its changelog says signal
    exits give the shell's conventional status: 130 on SIGINT, which the
    guard above already reads as a Cancel, and 143 on SIGTERM, which it does
    not (read in the changelog, not measured). Neither app decides a Cancel
    by the status. The Mac's Cancel (`ScriptRunner.cancelByUser`) and
    Windows' (`ScriptRunner.CancelByUser`) set their stop flags before they
    send the `^C`, and every outcome reads those flags first. The Mac's
    two-second fallback, `terminate()`, sends SIGTERM to the host-side
    `deploy.sh`, not to wrangler in the container. Windows' fallback kills
    the process tree with TerminateProcess, which is no signal at all.
  - **A Cancel during the upload stops the upload.** Until the #259 fix round
    it did not: the uploads ran in a `with ThreadPoolExecutor` block, and
    leaving that block on the `KeyboardInterrupt` waits for the executor to
    RUN every upload still queued. Measured with the real `deploy.py` under a
    pty, `netlify_api` stubbed (40 files, 0.4 s per PUT, 5 workers) and the
    `^C` about a second in: **25 of 40 uploads started after the Cancel**, and
    it took 2.3 s to leave. Now `_upload_required_files` drops the queue
    (`shutdown(wait=False, cancel_futures=True)`) and sets `stop_uploading`,
    so an upload waiting out a 429 gives up instead of retrying for up to a
    minute: **0 of 40 after the Cancel**, 0.23 s, three runs of three. The
    uploads already in flight — at most five — still finish.
  - **What reaches the site, and what does not.** Neither host publishes a
    half-finished upload, so a Cancel in the middle leaves the published site
    exactly as it was:
    - Netlify's file-digest deploy is created with `draft: false`, and Netlify
      documents that it goes live when its state reaches `ready` — after every
      required file has arrived. A deploy whose files never all arrive never
      becomes the published one. (Netlify does document a cancel call, `POST /deploys/{id}/cancel`, but it is deliberately not used here: a deploy whose files have all arrived goes live regardless, and one still receiving files stays a draft anyway;
      the unfinished one is simply left waiting, and nothing is sent after the
      Cancel to tidy it up — a network call during a Cancel was REJECTED, since
      the app ends the launcher two seconds after its `^C`.)
    - wrangler uploads every asset first and creates the Pages deployment —
      the step that changes the site — only after (`pages deploy` in
      wrangler 4.80.0's `cli.js`: `upload(…)`, then `POST …/deployments`;
      the same order in 4.156.0's, read for #699: the upload, then the
      upsert of hashes, then the deployment).
      A Cancel before that step publishes nothing; `subprocess.run` kills
      wrangler 0.25 s after the interrupt if it has not left on its own.

    **The one window where a Cancel does not stop it:** a Cancel that lands
    after the last files are already on their way — Netlify's final uploads
    in flight, or wrangler past its deployment step — or after the upload has
    finished. The publish then completes and the site changes, while the app
    reports the task as cancelled (it decides by its own flags, and has no way
    to know which side of that moment the `^C` landed). The window is the
    last second or two of the upload; nothing in the app's wording claims the
    site is unchanged, and whether a sentence should say so is a wording
    decision left open, not taken here.
  - Nothing else to tidy on the way out: the token file is removed by
    `deploy.sh` before Python starts, and the publish registry belongs to the
    app.
  - Pinned by the second class in `scripts/test_stop_quietly.py`: the
    in-process 130, the program's entry going through `run_until_stopped()`
    (the first case alone would pass with the entry put back to `main()`), the
    rebuild that left first, and a real SIGINT sent to the whole process group
    mid-rebuild (POSIX only). On `origin/dev` before the change: 3 failures and
    1 error, three runs out of three. The fix round added three more: wrangler
    that left first; 40 stubbed uploads with a real SIGINT to the main thread
    at the 15th (at most 25 may start in all — the old code started 40); and
    five uploads turned away with 429 that must give up within 5 s of the
    Cancel (the old code retried for 61 s; POSIX only, since nothing wakes a
    main thread whose every upload is waiting without a real signal). On the
    first round's `deploy.py`: 2 failures and 1 error.
- **Which button.** Only the progress view's Cancel types a `^C`; the Stop
  Preview and console Stop buttons end the process without one and never
  showed the traceback (measured by the same review).

## A section with no `index.md` cannot be PUBLISHED

Found while testing the deploy path on the mac; it broke identically on Windows
because it is in `scripts/`. Left open by the special-folders branch as a
separate piece, and closed on 2026-09-01. The reasoning is kept because the
second half of it was never on anybody's list.

**What it was.** `_sync_public_to_host` (`build_site.py`) copies the built site
back to the host only when `public/index.html` exists — and Quartz emits no root
`index.html` without an `index.md`. So the build SUCCEEDED and printed "Static
build complete", the sync was silently skipped, and `deploy.py` then reported
"Built site not found … Build first: ./preview.sh CODE N --build-only",
telling the teacher to do the thing they had just done.

**The guard is still right** — do not publish half a build. What was wrong is
that its answer went nowhere. The sync now RETURNS whether it mirrored a site,
and a `--build-only` run that mirrored nothing prints "Nothing to deploy for
… it has no front page, so no website was produced" ("Nothing to publish …"
before v1.4.4, #443) and **exits non-zero**. That
matters more than the sentence: a publish runs `preview.sh --build-only` and
then `deploy`, so failing the build stops the run at the step that KNOWS the
reason. The mac says so in the band at the top of the section's page on a
failed build too (#991, from the section's record, which the build wrote before
it stopped); **Show** opens the Problems tab, whose row has the repair button. Windows does the same since #734, with the band's line since #991: the line
comes from the record when the build prints `PLANTOIR_PROBLEMS:` (before Quartz,
so before the build can stop), not when the preview ends, and after a deploy
whose build failed it comes from its ending (`TakeWhatTheDeployLeft`). Check that
each app's failed-build path still does this rather than swallowing the
findings.

**The half nobody had named, and the worse one.** The skipped sync left the
PREVIOUS build's `public/` on the host, and `deploy.py` uploads whatever it
finds there. So: delete a front page, build, publish — and the teacher is told
the publish succeeded while students get last week's pages. Nothing anywhere
said so. `_clear_stale_host_site` now removes that mirror whenever the merged
tree has no `index.md`, in BOTH preview and build modes, which turns a silent
wrong answer into an honest refusal. Nothing of the teacher's is lost:
`.merged_output` is derived from their notes and every successful build
rewrites it wholesale with `rsync --delete`.

**What each app owes.** The Python is shared, so (almost) nothing. The exception is
`FailureExplainer.cs`, which gains `MissingFrontPageExplanation` — already
written on this side — and it must be asked **BEFORE** `MissingBuildExplanation`.
A publish puts both lines in one transcript, and "hasn't been built yet" is the
wrong thing to say to somebody who just watched it build. That ordering is a
contract case (`app-rules.json` → `failureExplanations`, the case whose
`output` carries both lines), so chaining it the other way round fails the
suite rather than shipping quietly.

**One thing to check rather than copy.** `_clear_stale_host_site` calls
`shutil.rmtree` on the host's `public/` — which under `PLANTOIR_BUILD_ROOT` is
outside the working folder, so outside OneDrive, which is the point of that
variable. If a scanner or an open handle makes the removal fail, the build says
so and carries on rather than dying; but the stale-publish risk returns for
that run. Worth one real test on a machine with OneDrive running, and tell the
the other side what you find.

**A front page that is THERE but hidden** (#246: its settings could not be
read) produces no website in exactly the same way, and is cleared the same
way — but it is not missing, so it says so in its own words and never offers
to put the page back. See "A page whose settings cannot be read is hidden
(#246)" above.

The `sectionIndexMissing` health check understated the same thing — "the site
will open on whatever page happens to come first" is true of a PREVIEW, and for
publishing there is no site at all. Its detail in `shared-rules.json` →
`siteHealth.checks` now names both outcomes, so a teacher can tell whether they
may carry on for now or must fix it before they publish.

## A running preview does not follow edits (#671)

**The rule, on both platforms: an edit reaches the preview on the NEXT
Preview.** Nothing re-merges the course while a preview is serving.
`build_site.py` copies the course into `<build root>/work/<CODE>/section<N>/content`
once per build (the `rmtree` and copy in the merge), and then runs a plain
`quartz build --serve` (`build_site.py` ~9790). Quartz's watcher
(`build.ts` → `startWatching`) watches that COPY. No launcher
(`preview.sh`, `preview.ps1`) and neither app runs a watcher on `courses/`:
on Windows the one `FileSystemWatcher` in the app is
`ScheduledPublishWatcher`'s, and the mac has no course watcher either.
research/preview-staleness/FINDINGS.md said the same of the mac in its
"Two more gaps" ("the merge runs once, at preview start"). The two fence notes
earlier in this page (each headed "The live-preview edge") are cases of this rule.

**How it was found.** #650's step 3 asked for "edit a page while the
preview runs, and no second dialog appears". On Windows (2026-10-23) no
rebuild ever followed, which was read as a fault. #671 measured it
(2026-10-28, Lenovo 20QES70500, i5-8365U, Windows 11 Pro 26200, runtime on
Node 22.23.4):

- By hand, a course-page edit at 10:42:36 gave no "Detected change" and no
  new page by 10:43:11. In the app (x64 Debug, `--state-dir`,
  `--auto-preview`) an edit at 10:49:50 gave nothing in 111 s. That is the
  rule above working, not a fault: `--state-dir` plays no part, because the
  launchers resolve `%LOCALAPPDATA%\Plantoir\builds\<id>` themselves (#664)
  and both runs built there.
- So #650's step 3 cannot happen on either platform: a second dialog could
  only come from a second Preview, which is a new first build.

**A second, Windows-only fault, in Quartz v4.5.0.** Editing the MERGED copy
in place, written the way Obsidian writes, Quartz printed `Detected change`,
`Parsed 1 Markdown files` and `Emitted 3 files` — `index.xml`,
`sitemap.xml` and `static/contentIndex.json` — while
`Discussions/Edit-Me.html` kept its old modification time and the served
page did not change (by hand at 10:44:47, and in the app at 10:51:41 after
67 s). The cause is in `build.ts` (the `add`/`change`/`unlink` handlers,
~161-175, and `rebuild`, ~203-245): chokidar reports
`Discussions\Edit Me.md` with BACKSLASHES, that becomes the key in
`changesSinceLastBuild`, and `contentMap` is keyed by the POSIX
`relativePath`, so the lookup misses, the change event carries no `file`,
and `contentPage.partialEmit` skips it. Proved by patching a throwaway work
copy's three handlers to

```ts
.on("change", (rawFp) => {
  const fp = toPosixPath(rawFp)   // already imported from ./util/glob
  ...
```

after which the same edit gave `Emitted 6 files` and was served within
3 s (reverted, then deleted). A second shape with the same cause: an `add`
of a file that vanished before Quartz copied it (sed's temp file
`sedVmo4aO`) killed the serve — `ENOENT copyfile` in `assets.ts`, node
exited 1, and build_site exited with a traceback. The mac does not meet
this, for a stronger reason than its POSIX paths: its watcher never sees a
write made on the Mac at all, because file events do not cross the Colima
mount (FINDINGS, "But live reload is dead even where the port matches").

**Patched in v2.0.0 (#703), on Quartz 4.5.0.** `patches/build.ts` carries it
for the image and the Windows runtime, and `patch_quartz_watcher_paths`
(ALWAYS section) gives it to a section made by a released version: the three
handlers read the path through `toPosixPath`, and a rebuild passes over an
added or changed file that is gone again. Not patched in 1.9.0 (decided on
2026-10-28), because it changes every folder's recipe hash for a path no
teacher reaches: by the rule above, the watched folder changes only when a
build rewrites it. That is still so; the patch only makes live re-merging
possible, and live re-merging would be its own issue, for both platforms and
Russell to decide.

Measured in the image on 2026-12-22, a real preview with 60 temporary pages
added and removed inside its work copy: without the patch the first one ended
the server (`Failed to process markdown content/Open/tmp1.md: ENOENT`), with
it the server kept rebuilding, and an edited page was shown both ways (a
Mac's paths have forward slashes). The backslash half was measured on Windows
by #671 with the same three lines, and has not been run there again as built.
`scripts/test_embeds_and_watcher.py` holds the patch to `patches/build.ts`.

## A preview says when its site has landed (#1011)

In a preview `build_site.py` prints one machine line when the site can be
opened, and both apps open the preview on it:

```
PLANTOIR_SITE_LANDED: {"course":"ICS4U","section":1}
```

`_start_public_sync_watcher` prints it once in a run, after four things in
order: the done marker says every emitter has finished, the site's files have
been checked (#901), `_sync_public_to_host` has copied a site to the section's
built folder, and the preview's server accepts a connection where it runs. A
site with no front page is never copied, so it prints none; a copy that failed
prints none. A build for deploying prints none either: it ends when its site is
in place, and a deploy waits for that end. The console leaves the line out, as
it does every `PLANTOIR_` line. The rule and its cases are
`contracts/app-rules.json` → `previewPorts.theSiteHasLanded`; the tests are
`scripts/test_site_landed.py`.

**Measured** 2026-12-24 with the Example Course in a throwaway builder (Colima,
the Mac under a load of 21 to 30), three previews: the line came 1.0 to 1.9 s
after Quartz's "Started a Quartz server" and 0.4 to 1.1 s after the built
`index.html` first changed on the Mac's side; the forwarded address answered
the first ask after it every time, in 0.01 to 0.04 s. With 360 MB of pictures
on the front page (a site of 388 MB, load 18), three previews: the line came
1.4 to 1.9 s after `index.html` changed, 2.1 to 2.6 s after Quartz's line. The
preview reads the builder's own copy, not the one the line waits for, so the
line could come before the copy; at this cost it was left after it. Not
measured on Windows. A copy that fails is made again a second later.

**What Quartz itself does.** In the builder's Quartz (v4.5.0,
`cli/handlers.js`, read 2026-12-24) `build --serve` builds first, then listens,
then prints "Started a Quartz server". This page used to say the opposite, that
it served the previous `public/` while it rebuilt. Quartz's line is still not
the signal: when it comes, the course's files are still being checked and put
back, and nothing has been copied.

What a preview opened too early looks like, from before the line existed:

- editing a page, previewing, and seeing the old page;
- stopping and starting the preview, and still seeing the old page;
- **doing the same thing slowly and having it work**, because the build had
  quietly finished in the meantime;
- pressing Reload by hand and having it come right.

Two rules follow:

1. **Wait for the builder's line, not for the server or the output file.** An
   older launcher prints none. For that run the mac waits out the quiet bound
   below, looks once at whether `<section>/public/index.html` CHANGED from what
   it was before the run (never whether it is newer than a noted time: the
   builder's clock is its own), and then asks the address. Windows reads no
   built file: after the same quiet it asks the address, once.
1b. **Clear the web view's caches before loading, not just its cache policy.**
   A Quartz site is a single-page app: a no-cache policy governs the main HTML
   request while the scripts, styles and the content the page fetches for
   itself still come from the cache — so a fresh index.html can still assemble
   the previous site out of parts. This looked exactly like a build problem
   and was not. Clear disk, memory and fetch caches; leave local storage and
   cookies alone so the preview keeps its light/dark setting.

2. **Reload only when you never saw that line.** We first reloaded
   unconditionally, as cheap insurance, and it was worse than the problem it
   insured against: every preview in the app flickered, for a case that by
   then could not happen. No line and an unchanged page, so reload once when
   either comes; line, so leave the teacher's page alone.

**And bound the SILENCE after the server line, which is a different wait
entirely** — added 2026-09-20 for
[issue #225](https://github.com/russellgordon/plantoir/issues/225). Waiting for
the site to land says nothing about whether the teacher's machine can reach it,
and on a Mac that could not, the app waited ten minutes and then said nothing.
So the wait for the line ends when the run has announced its server and then
gone quiet for 45 seconds. It hands on to asking the address rather than
failing there, since a site that is answering should still be shown. The rule,
the measurements and what was rejected are in
[`09-mac-app.md`](09-mac-app.md) → "A preview that never appears"; the numbers
and sentences are in `contracts/app-rules.json` →
`previewPorts.whenThePreviewNeverAppears`.

## A site carries only the files its published pages use (#901)

Russell's ruling, 2026-11-13: "We should only copy files into the built site
that are linked from published pages." Until then Quartz's own Assets emitter
copied EVERY file in `content/` that is not a page: every picture, PDF and
video in Media, and every non-page file in the shared and per-section
folders, went to every section's website, whether a published page used it
or not. An answer key beside a hidden page, last year's test and a draft
handout were all on the live site at a guessable address. The contract is
`contracts/shared-rules.json` → `siteFiles`; this section is the why.

### Measured

On the 26 built sites on the owner's Mac (2026-11-14, `scripts/site_files.py`'s
reader, counts only; a course file approximated as any file in `public/`
that is not a page, not under `static/`, and not one of Quartz's own root
files): **4,321 course files carried, 1,389 (32%) named by no built page.**
Of those 1,389, 1,378 are mentioned nowhere in the site's text, so the
check's mention-anywhere rule could take them out, and 11 are mentioned
(usually a file name in a page's prose or the search index). The planner's
reader found 1,387 of 4,306; the difference is GeoGebra's sketch address,
which the planner resolved from the page and is from the site's root (plan
review 901-2: all 12 sketch files on those sites are used). On the largest
site, deleting one referenced file from a copy made the check report one
hole, and repairing put it back and left none.

### How a file is chosen: the emitter decides, from what Quartz resolved

`support/quartz/plugins/emitters/plantoirAssets.ts` replaces `Plugin.Assets()`
in every section's `quartz.config.ts`, in its place
(`build_site._wire_site_files_emitter`, ALWAYS section, idempotent, marker
`PLANTOIR-SITE-FILES`). The two emitters wired before the assets line
(`_wire_progress_emitter`, `_wire_site_said_emitter`) accept either line
(`_assets_anchor`), so a section swapped before a later emitter existed still
takes it. The rules are in `siteFilesRules.ts` beside it, with no imports, so
they run on their own. It walks `content/` with Assets' own glob (`**`, so a
file with no extension is offered, which `ctx.allFiles`' `**/*.*` leaves
out: plan review 901-4) and writes each file at Assets' own address
(`slugifyFilePath`), so a carried file is exactly where it always was.

A published page uses a file when:

- **its tree names it in a place that holds an address.** The tree is the
  one Quartz built, after `CrawlLinks`, so a wikilink resolves the way Quartz
  resolved it (shortest path, two files with one name included) and nothing
  is reimplemented. Raw HTML is in the tree too (`ofm.ts` runs `rehype-raw`
  first) and keeps the teacher's own address, so more than the four
  attributes Quartz rewrites are read: `<source src>`, `<track src>`,
  `poster`, `srcset`, `<object data>`, `<embed src>`, SVG's `href`,
  `style="…url(…)"` and a `<style>` element's `url(…)` (plan review 901-5).
  Which attributes, on which elements, and how each is read is ONE list,
  `siteFiles.addresses`, followed by both readers (below, "Only where an
  address is held"). On the 27 sites none of the raw-HTML group names a
  course file today; the cases protect the future.
- **Plantoir draws it outside the tree.** The Print button's PDF
  (`printPdfPath`, the one function `PlantoirMetaLine.tsx` and the emitter
  both use), a GeoGebra sketch (the transformer declares the file on
  `file.data.plantoirFiles`, the declare rule a later feature follows), and
  the footer (`quartz/plantoir_site_files.json`, written by the build on every
  build, lists the footer's addresses; the emitter resolves them from every
  page).
- **it is always carried:** the root `favicon.ico` the build writes into
  `content/`.

A file reached only through a hidden page is not carried: Quartz renders a
hidden page embedded in a published one as nothing. A file a CARRIED file
loads is carried too: a teacher's own HTML page in a frame keeps its script,
its stylesheet and its pictures, and a stylesheet keeps its pictures and its
imports (below, "A file a carried file loads"). A JavaScript file is never
read. A reference matches only letter for letter after decoding; a match by case or Unicode
form is the teacher's own broken link on both sides (901-6: none of 530
unmatched references matched that way).

### The second reading, after the build

`scripts/site_files.py` never trusts the emitter. It reads the BUILT site:
every built page, Head included, at the places `siteFiles.addresses` names,
again in Python, resolved from the page's address, compared with the course's files (Assets' walk:
not a page, no dotted names, not under `private`, `templates` or
`.obsidian`, symlinks followed). It ports `slugifyFilePath`;
`siteFiles.slugCases` are run through the port here and through Quartz's own
function in the image, so the two cannot drift.

- **A hole** (a page names a course file the site lacks) is PUT BACK and the
  teacher is told, one line per file (`words.putBack`, or
  `words.putBackPreview` on a preview, where nothing reaches the website
  until the next deploy). The sentence says a page USES the file, which is
  true because only a place that holds an address counts. Russell's ruling on #901: the build
  goes on, the teacher is told, and a trail line is written. Rejected:
  stopping the build; having no second check.
- **An exposure** (a course file in the site no built page names) is counted
  as `unreferenced`. It is taken out only when every reading agrees that
  nothing which stays names it (`check.exposure`, rewritten after 901a's
  Fable sweep, below): the check's reader does not name it, and no text file
  that stays on the site mentions its name in any spelling the emitter's
  reading could decode to it. Where the readings disagree the file STAYS and
  is counted, which fails the gates. Mention-anywhere alone is too weak for
  a gate (plan review 901-7: `contentIndex.json` holds every page's text),
  so the gates fail on `unreferenced`, not on `takenOut`.
- Every safety count above zero is a FAILURE in `verify.sh` and the tests,
  and so is `assetsEmitter: "quartz"` (the swap could not be made, so Quartz's
  own emitter ran and the check sorted the files after the build: plan
  review 901-8; since the Fable sweep it takes out by the same rule as with
  Plantoir's emitter, so a file whose name a page's text mentions stays and
  is deployed: "What the round 4 review found", below). In the field they
  keep a page whole.

**Where it runs, and why there.** On a build for deploying,
`_check_mirror_and_mark` runs the check on the container's `public/` after
Quartz returns, BEFORE the mirror to the host and before
`_mark_build_finished`; a check that raises prints a `plantoir: error:` line
and leaves the build unmarked, so the next deploy builds again (plan review
901-3). A preview cannot be fixed up mid-serve (901-1): Quartz runs its
emitters at once, and the root `index.html` is written while files are still
being copied, so a check at its first change would read late files as holes.
So the section's `quartz/build.ts` writes `.plantoir-emit-done` beside
`public/` once every emitter of the first build has finished
(`patches/build.ts`, and `patch_quartz_build_done_marker` for a section
copied before it), the build removes it before Quartz starts, and the
preview's watcher mirrors and checks NOTHING until it appears. The check then
runs once on the `public/` the server serves (Quartz's server reads from
disk, so a put-back file is served) and the mirror follows. A `build.ts` that
cannot be given the line skips the preview's check and says so once.

### What a teacher reads, and the trail

`siteFiles.words`, printed in the console: the first build of a section that
leaves anything off says what changed and why, once, in a preview's own words
on a preview (the live site keeps the files until the next deploy, 901-11);
a later build says the count only when it changed; a put-back file is said
on every build it happens. "First" is no `.site-files.json` beside the built
site (`file-formats.json` → `siteFilesRecord`, counts only). Russell has not
ruled on how often this is said (the plan's question 2); it is built as
recommended, every sentence named in `siteFiles.words`.

The build prints one `PLANTOIR_SITE_FILES:` line (counts only) and both apps
write `site leaves off files no published page uses` from it when it is the
first, the count changed, a safety count is above zero (`unreferenced`
included: a file no page names that the check kept because the site's text
mentions it is exactly what a problem report needs), or Quartz's own emitter
ran. The line says how many could not be put back and how many no page names
but were kept because the site's text mentions them (`unreferenced` less
`takenOut`) only when those counts are not zero (`notZero` in the event's
`mustRecord` entry; until 901a's fix review it said `unreferenced` itself as
"found on the website that no page names", which counted the files already
taken out, so "5 taken out, 5 found on the website" read as if five were
still there) (`SiteFilesReport` on the mac, from a run's console and a
scheduled deploy's record, as `KeptDownloadsReport`). A deploy typed in
Terminal writes no such line, as `PLANTOIR_DOWNLOADED:` writes none: the plan
had `deploy.sh` write it, which would double every line for a deploy the app
starts, and is listed under `siteFiles.knownLimits` instead.

### Only where an address is held (901a's implementation review)

The first build of 901a tried EVERY attribute value as an address in both
readers, and its first word as well (for `srcset`). The review measured two
faults on real launchers, both from that rule:

- **A false put-back that published an answer key.** A published page whose
  text began "r901-answerkey-beside.pdf will be posted after the test." had
  the answer key beside it put back and deployed, and the teacher was told
  a page used it. Quartz's Head writes a page's opening text into
  `<meta name="description" content>`, `og:description`,
  `twitter:description` and `og:image:alt`; the check read `content` as an
  address. The emitter never saw it (Head is not in the tree), so the two
  readers disagreed and the check "repaired" the emitter's correct answer.
- **A file carried for its alt text or a link's title.** `![key.pdf is the
  key](pic.png)` and `[a link](https://example.org "key.pdf")` carried
  `key.pdf`; the Python check made the same over-read, so the two agreed
  and no gate saw it.

The fix is one list in the contract, `siteFiles.addresses`: each attribute
that holds an address, the elements it holds one on (a `<div src>` loads
nothing), and how it is read (`address`, `srcset`, `css`, `geogebraSketch`,
`jsonUrl`, `fromSiteRoot`); the `<meta>` names whose content is defined to be
an address (`og:image`, `twitter:image` and the like); and `neverAddresses`.
The data-* attributes in it are the ones the site's own scripts read as
addresses (a grep of `components/scripts` for `dataset` reads):
`data-geogebra`, `data-phet` and `data-runner-wasm`. The emitter is handed
the list in `quartz/plantoir_site_files.json`, so it is written once; without
the side file the emitter reads no attribute and the check puts back every
used file, which the gates fail on.

Two readers written one from the other share their mistakes, so the tests
read a third way. `siteFiles.addressFixture` is a small built site with 41
files its pages use (20 of them added by the fix review's round, below) and
16 they only mention (alt, title, aria-label, a description, `og:image:alt`,
a `<div src>`, a data attribute nobody reads, text, a comment, code, a
script, a `<meta>` whose property is not an address, a carried page's alt
text and text, a file only a script loads, a file beside a carried page).
`scripts/test_site_files.py` derives its needed set with `site_files`'
reader, and again with a reader of its own (an element table written from
the HTML and SVG standards over a small DOM it builds, its own CSS
tokenizer, its own refresh reading and its own depth-first walk of the
carried files), and both must equal `NEEDED_BY_HAND`, the needed addresses
written out in the test itself, which the fixture's `needed` must equal as
well. The fix review found the first version of this third reading agreed
with the other two by construction: its element table had the contract's
elements and attributes and the same `url()`-only CSS rule, so a form all
three missed passed. The expected set is now typed by hand, never derived
from the contract's list. The image's check parses the same pages
with Quartz's own HTML parser and runs `addressesThePagesUse` on them, and
pins every attribute's `property` against Quartz's `property-information`.
The image's check also writes the description meta tags into each case's
built page from the page's text, as Head does, so a case like the review's
can fail there.

Measured on the tip's files (copies under the run's scratch folder,
`901a/round2/old/`): with the tip's `siteFilesRules.ts` the Node check
failed 13 rows (the alt-text, title and raw-HTML cases at both emits, the
check counting each as unreferenced, and the fixture); with the tip's
`site_files.py` the Python test failed 18 (every description and
alt/title/aria/div/data case put back, the fixture, the PhET and
program cases, the gate test). Rejected: keeping the every-attribute reader
and adding a list of attributes to skip (a deny list misses the next
text-bearing attribute; the review's two faults were both of that kind);
stripping `<head>` before the check reads a page (the sharing picture and
the favicon link are in it, and Head could gain an address-bearing tag);
writing the list twice, once in each language, with a test pinning them (a
second copy is a second answer).

`<iframe srcdoc>` (a page inside an attribute), a script's own `fetch`, and a
sharing picture written as an absolute address on the section's domain are
read by neither reader (`siteFiles.knownLimits`).

### A file a carried file loads, and the forms the readers missed (901a's fix review)

The fix review measured, through the real launchers, that both readers read
only built pages, so a course file's own addresses were never followed. A
page with `<iframe src="../../Media/r901-frame.html">` had the frame carried
and served, and the `r901-frame.js` it loads answered 404, with its picture
off as well; a carried stylesheet's `url(p-css-inner.png)` was off too.
Under Quartz's own Assets all of them were on the site, `putBack` stayed 0,
and nothing was said. The likely shape in the field is a teacher's HTML
export in Media shown in a frame. The director ruled that a file loaded by a
carried file is carried, because a file wrongly left out breaks a student's
page silently, which is the worse direction.

`siteFiles.followed`: a carried file whose content path ends in `.html`,
`.htm`, `.svg` or `.css` is read from `content/`, HTML and SVG at the same
places as a built page (by the same reader: Quartz's own HTML parser in the
emitter, `hast-util-from-html`, which `plantoirFigures.ts` already uses; the
check's own parser in Python), CSS by the CSS reading. Each address is
resolved from the carried file's OWN address, which for a course `.html`
file is its name without `.html` in the same folder, so `frame.js` beside it
resolves beside it. Only an address that names a course file is followed: one
on another site, an anchor, or one that names no course file is never read.
The walk is breadth first from every file the pages use, with a visited set,
in both readers (`siteFilesRules.followCarriedFiles`,
`site_files.follow_carried_files`). The limits this round shipped with
(depth 16, 10,000 files, and every course file carried past either) were
replaced after the Fable sweep: see "What the Fable sweep found" below.

JavaScript is not read: a file only a script loads (a p5.js sketch's
`loadImage('cat.png')`) is left off, and `siteFiles.knownLimits` says how a
teacher meets it and how to name the file so it is carried (a Help line
says so too). Reading a script for strings would carry every name it
mentions, an answer key included, which is the exposure #901 exists to stop.

Rejected: carrying a carried HTML file's whole folder (the review's option
b: it carries a teacher's whole export folder, drafts and answer keys beside
it, and still misses a picture in another folder); only a `knownLimits` line
(option c: the page breaks with nothing said); following in the check alone,
which would put the files back on every build and fail the gates for a
correct page.

The same review found four forms all three readings missed, each measured
off through a real build: `<style>@import "x.css"</style>` (the string form),
`image-set("x.png" 1x)`, SVG's `<feImage href>`, and `<meta
http-equiv="refresh" content="N; url=x.pdf">`. Both readers now read every
string after `@import` and every string directly inside an `image-set(` or
`-webkit-image-set(` (a `url(...)` inside it was already read; a
`type("image/avif")` is one level deeper and is not an address), list
`feimage` and `script` (SVG's own script) for `href` and `xlink:href`, and
read a refresh's address (`addresses.metaHttpEquiv`, `addresses.reads.refresh`).
A `<meta>` with both a `property` and a `name` is read by its `property` in
both readers (`addresses.metaRule`): the check had taken whichever came first
in the source.

`<form action="x.html">` names nothing (the review's M5): the site serves a
course `.html` file at its name without `.html`, and only a page's links,
pictures and frames are rewritten to that name. It was broken before #901,
and the same is true of a `.html` address inside a carried HTML file; both
are in `knownLimits`.

Measured on the tip's files (copies under the run's scratch folder,
`901a/round3/old/`): with the tip's `siteFilesRules.ts`, `plantoirAssets.ts`
and `site_files.py`, the Node check (run against a scratch copy of Quartz's
sources with a darwin esbuild 0.19.12, not the image's 0.25.1; the image row
in `verify.sh` is the gate) failed 13 rows: the four new courses at both
emits and in the check, and the fixture. With the tip's `site_files.py` the
Python test failed 14 (four `checkCases`, the fixture twice, the six
following tests, the missing side file's line, and the deploy's build, which
now hands the check whether the side file was written).

### What the Fable sweep found, and what changed (901a's fourth round)

The Fable sweep of the third round measured two faults, both in that round's
own additions.

**The check took out a picture a student's page needed.** A published page
framed `Media/frame.html`, which held `<img src="pics\cat.png">`. The emitter
carried `Media/pics/cat.png` (a browser, and the emitter's WHATWG `URL`, read
a backslash as a slash). The check's `urljoin` did not, so it named nothing,
and its mention search did not read the carried page (it is in `public/`
with no ending, and `.htm` and `.svg` were not in its list), so it took the
picture out: `takenOut 1`, nothing said to the teacher. The argument that
"taking out cannot make a hole" had stopped holding the moment the emitter
began reading files the mention search did not.

Two changes, each with contract cases:

- **One reading of an address, written once** (`siteFiles.resolve`, its
  `steps` and `resolveCases`, 37 cases, 24 of them new). Both readers drop
  the controls and spaces at the edges, drop tabs and line breaks inside,
  read a backslash as a slash, treat `%2e` spellings of `.` and `..` as dot
  segments, drop the query and fragment, decode percent escapes as UTF-8
  (`decodeURIComponent` used to throw on `100%.png`, so the emitter read
  nothing there), read a run of slashes as one (Python's `urljoin` already
  merged them and the browser's `URL` did not, so `pics//cat.png` was a put
  back on every build), and compare letter for letter (`exactMatch`, kept:
  case and Unicode form stay as written). Whitespace is named character by
  character in both, because Python's `strip()` and JavaScript's `trim()`
  disagree on U+001C to U+001F, U+0085 and U+FEFF. Measured over the 24 new
  cases on Python 3.11.13 and 3.14.4 against the TypeScript under Node 22.6:
  0 differences; the tip's Python read 9 of them differently.
- **The mention search reads what stays** (`check.exposure`). Its text is
  every file the site made, every course file the check names (by the
  content path's ending, so a course `.html` file in `public/` without its
  ending is read), and in turn every mentioned course file that is text
  itself. The name is looked for as written and as the emitter's reading
  would decode it (character references, JSON `\u` escapes, dropped tabs and
  line breaks, percent escapes), with case and Unicode form folded, so a
  spelling difference keeps a file. A file is taken out only when the reader
  and the search agree nothing that stays names it; where they disagree it
  stays and is counted in `unreferenced`, which fails the gates. The rule
  that took every unreferenced file out unread when Quartz's own emitter ran
  is retired with it, for the same reason.

The proof is a generated set (`siteFiles.disagreeingShapes`): 28 ways of
writing one picture's address (backslashes, `%2e%2e`, `./`, doubled slashes,
upper- and lower-case escapes, the other Unicode form, another case, a query,
an anchor, a tab, a line break, character references, `%2F`) in 13
containers (a framed page's picture, link, `srcset`, style attribute, style
element, SVG image, object, poster and refresh, an attribute neither reader
reads, a script's text, a linked stylesheet, an SVG shown in an object): 364
runs. Measured with the emitter's rules under Node and Quartz's own parser,
then the check over what the emitter carried:

| | holes | unreferenced | put back |
|---|---:|---:|---:|
| the tip's emitter and check | 70 | 77 | 11 |
| this round's emitter, the tip's check | 70 | 77 | 0 |
| this round's emitter and check (3.11 and 3.14) | 0 | 0 | 0 |

The emitter carried the picture in 278 of the 364. `test_site_files.py`
puts the picture on the site in every run as if it had been carried, and the
check must never take it out while it takes out a decoy no file names; with
the tip's `site_files.py` it failed 172 subtests. The image runs the
emitter's own rules over the same set and fails on any count above zero
(147 failures with the tip's check). The sweep's reproduction is a
`checkCase`, with four more for the mention search.

**A depth limit an ordinary course reaches, and a limit that published
everything.** Seventeen `.htm` slides, each linking the next, passed the old
depth of 16; the emitter then carried every course file, the unlinked answer
key included, the check raised, and `_check_mirror_and_mark` still mirrored
the site, which deployed with exit 0, no marker and no trail line, on every
later deploy too. The depth limit is gone from both readers (the visited set
ends the walk, and the walk reads no more files than the course holds); a
chain of 40 is followed to its end in both. The count limit
(`followed.limits.files`, 50,000) is the emitter's only: past it the emitter
writes `followed.stopFile` beside `public/` and throws, Quartz exits
non-zero, and `build_site._stop_if_the_follow_limit_was_reached` prints
`words.followLimitStopped` (or its preview form), the marker's stopped line
(`marker.stoppedRule`, which the apps write as `lineWhenStopped`) and exits
1, so nothing is mirrored, marked or deployed. The check has no limit of its
own: it runs only on a build the emitter finished.

The figure: the 26 built sites measured on 2026-11-14 carried 4,321 course
files together, so the largest carried fewer, and the HTML, SVG and CSS files
this limit counts fewer still; 50,000 is more than eleven times that total.
The largest site's own count was not recorded and this round could not
re-read the sites, so re-measuring it (counts only) is listed as a deferred
check. Parsing 50,000 pages of 3.7 KB with `hast-util-from-html` is about 7
seconds (0.147 ms a page over 3,000 pages on the owner's Mac at a load
average of 5), so the limit costs nothing in time.

Rejected: carrying every file past the limit (it publishes every answer key,
quietly); a depth limit; a count limit in the check as well (it could only
stop a build the emitter had already read, and in a preview it would have to
stop a server another process runs); folding case and Unicode form when
matching (`exactMatch` was measured at 0 of 530 unmatched references, and a
preview on a Mac now shows the same missing picture the host would).

Parser differences that remain, measured with an `<img>` inside each element
of a carried page on Pythons 3.11.13, 3.12.11, 3.13.7 and 3.14.4 against the
emitter: Python reads an address the emitter does not inside `<template>`,
`<select>` and a repeated attribute on every version, and inside
`<textarea>`, `<title>`, `<xmp>`, `<noembed>`, `<plaintext>` and an
`<iframe>`'s text on 3.11 and 3.12 (a put-back, said, and a failed gate);
the emitter reads one Python does not in `<image>` outside an SVG, in
`<noframes>` on 3.14, and in an SVG `<title>` on 3.13 and 3.14 (kept and
counted). The image runs 3.11 and Windows' runtime 3.14.10, so one course can
count differently on the two platforms; `knownLimits` says so and a
follow-up proposes one reading.

### What the round 4 review found, and what changed (901a's fifth round)

The review found nothing wrong and four small things, all fixed here.

**What the fallback costs (I1).** When Plantoir's emitter is not in play (a
section's `quartz.config.ts` does not hold `Plugin.Assets(),` exactly once,
so `build_site._wire_site_files_emitter` leaves it alone) Quartz's own
Assets copies every course file, and the check takes out only what nothing
on the site mentions (`check.exposure`). So a file a page merely names in
its text IS deployed. Measured on a real Quartz 4.5.0 build: a page whose
opening text read "answerkey.pdf and Media/solutions.pdf will be shared
after the quiz" (Quartz writes that text into `contentIndex.json` and the
page's description) kept both PDFs on the site through Quartz's Assets,
`unreferenced` 15 and `takenOut` 4. Through Plantoir's emitter both were
left off. The fallback's count fails the gates and writes the trail line,
but a deploy in the field still goes ahead. The previous round's rule took
all 19 unreferenced files out, those two PDFs among them, but also
`style.css` and pictures a page loads, so it made holes, and it stays
retired. The move to Quartz 5 (#512) must keep the swap holding before it
merges, or this becomes every section's path. `words.emitterNotSwapped`,
the line the build prints in the fallback, said every unused file was taken
off; it now says a file a page's text names stays.

**The stop's remedy was wrong (I2).** `words.followLimitStopped` and its
preview form told the teacher to move a folder of unused web pages out of
the course. The walk starts only from what published pages use
(`followed.rule`), so unused pages are never counted and moving them changes
nothing. Both sentences now say the pages students can see lead to too many
of the course's own web pages, that hiding the pages that show or link to
them lets the site build, and to choose Report a Problem. The limit is not
reachable by any course measured (the 39 ready-made courses hold 9,841 files
and no HTML, SVG or CSS file among them; the skeletons hold none of 2,389).
The app now lifts the sentence out of the build's output
(`FailureExplainer.followLimitStopExplanation`, an `app-rules.json` →
`failureExplanations` case each for a deploy and a preview), so a teacher
reads it without Quartz's "Failed to emit from plugin" and the deploy's
non-zero exit around it (M2).

**One more address both readers must read alike (M3).** `pics//../x.png`
(and `pics\\..\x.png`, a doubled Windows backslash) is `pics/x.png` to a
browser and to the emitter's WHATWG `URL`, because `..` removes the segment
before it even when that segment is empty. Python's `urljoin` read
`x.png`, so the check put back a file no browser loads and kept the right
one as unreferenced. `site_files.resolved_from_page` now resolves dot
segments by the WHATWG path rules itself
(`_path_resolved_as_a_browser_does`) instead of through `urljoin`. Two
`resolveCases` pin it (39 in all), and both failed with the previous
`site_files.py`. Measured against Node 22.6's `URL` over 63,000 generated
addresses (up to four segments from `a`, empty, `.`, `..`, `%2e`, `%2E%2e`,
`.%2e`, `x.png`, a space and `%41`, relative and rooted, on three pages): no
difference except the empty address, which both readers read as no address.
A NUL in an address remains a parser difference (`knownLimits`).

**A page that is not UTF-8 (M4).** Both readers already read a carried file
as UTF-8 with U+FFFD for each byte that is not, and never skip it; this is
now a rule (`siteFiles.readAsUtf8`) and a case (`cases`, a windows-1252 page
in a frame written with `fileBytes`), run by `test_site_files.py` and, in
the image, through the emitter's own read. An ASCII address in such a page
is carried. An accented name in it, and every address in a UTF-16 page, is
left off by both readers, where a browser could load it; that is a
`knownLimits` line with a follow-up (read the page's own charset and byte
order mark as a browser does). Rejected for now: detecting the encoding in
both readers, because two detectors that disagree would be one more
difference between them, and a teacher's export in UTF-16 has not been met.

**The inline script line (M1).** `knownLimits` said mention-anywhere keeps a
file a page's script fetches; that holds only when the script writes the
name out in full. A name it builds from pieces was taken out in the
fallback, measured.

### When the side file could not be written

Measured by the fix review (the side file made a directory inside a
container): the build exits 0, every file a page uses is put back, and the
site is whole. The emitter reads no attribute without it, so the check puts
back every used file. It is written on every build (ALWAYS section) from the
same toolchain as the emitter, so only a failed write leaves it missing; a
scheduled deploy from an older `.toolchain` runs the older image's Assets
path, which copies everything. The warning used to say only the footer was
affected; it now says every file a page uses will be put back
(`words.sideFileNotWritten`), and after the check the build says ONE line,
`words.sideFileMissingPutBackSeveral` (`…One` for one file, `…Preview…` in a preview), with the count and
that the site is complete, instead of a line per file (the review counted 66;
since the Fable sweep each counted sentence has a form for one file and one
for several, `words.counted`).
A file that could not be put back is said on its own line, and then the site
is not called complete. `verify.sh`'s main-build row fails on
`sideFileNotWritten`, as on every put-back. It clears at the next build that
can write the file: every build writes it, and a build after the toolchain
refreshes runs in a new container with a fresh scaffold.

### Preview and deploy agree

Both run the same emitter in the same Quartz build, and the check runs on
both, so a preview shows exactly the files a deploy sends (ticked means
included, #694). Removal reaches every host: the host mirror and a folder
deploy use `--delete`, and Netlify's and Cloudflare's deploys are full
manifests. Older deploys on both hosts can still hold a file a newer deploy
leaves off; deleting them is piece 901c (Russell: both hosts).

### Rejected

The plan's table, kept in `siteFiles.rejected`: choosing the files in Python
before Quartz (Python would have to resolve wikilinks as Quartz does, and
taking files out of `content/` changes `allSlugs`); deleting from `public/`
in Python after the build (a preview serves while it builds); `ignorePatterns`
listing every unused file; walking only the Markdown tree (drops the Print
button's PDFs and the sketches); refusing the build on a hole (ruled); a
setting to keep the old behaviour. Quartz 5's own `publishAssets:
"referenced"` is deferred to the move (#512); the cases name content paths
and Quartz's addresses rather than this emitter, so they can judge that
option, and its lower-case slugs, when the move comes.

## The “ — Edited” marker: knowing a section has changed since it published

Russell asked for the thing Pages does — `Untitled 3 — Edited` in the title
bar — for a section window: if any page the section uses, or shares with
other sections, has changed since the last publish, say so. And explicitly:
without impacting performance.

**The first finding was that nothing recorded when a section last
published.** Not in `course_config.json`, not in the trail, nowhere on
either platform. The `.netlify_sites` / `.cloudflare_sites` markers record
that a section has EVER published, not when or with what. So the feature is
half "compare two things" and half "start recording one of them".

### The shared file — match this exactly

`courses/<CODE>/.publish_state/section<N>.json`:

```json
{
  "destinations" : [ "netlify" ],
  "fingerprint" : "9f2c…",
  "publishedAt" : "2026-08-22T13:46:32Z"
}
```

Written by whichever app publishes, read by both.

**Be careful about how far to push that.** The fingerprint embeds each
file's size and modification date, so it holds up when both apps look at
the SAME folder — a working folder on a shared drive, or a USB disk moved
between two machines, where the dates are the file system's and do not
change. It does NOT survive a course folder being copied between machines
by a means that rewrites modification dates, and no algorithm that avoids
reading file contents could. So implement it to match, expect a shared
folder to agree, and do not promise a teacher that a course zipped up on
one machine and unzipped on another keeps its marker: it will read as
edited, and one publish puts it right.

Matching matters, then, wherever the two apps can see the same folder, so
treat the algorithm as a wire format rather than an implementation detail:

1. Walk `courses/<CODE>/`, skipping hidden entries.
2. Keep each regular file whose relative path passes the filter below.
3. For each, one line: `relativePath|sizeInBytes|microsecondsSinceEpoch`,
   where the path uses `/` separators and the microseconds are the
   modification date times 1,000,000, TRUNCATED to an integer.
4. Sort the lines as plain strings, join with `\n`, SHA-256, lowercase hex.

`SectionPublishState.fingerprint` is the reference. Note step 3's separator
and step 4's sort — a `List<string>` sorted with a culture-aware comparer
will not agree with Swift's, so sort ordinally.

### What counts, and why it is NOT read from the configuration

The obvious implementation reads `shared_folders`, `shared_files`,
`per_section_folders` and `per_section_files` out of `course_config.json`
and fingerprints those. It is wrong, and the reason is easy to miss:
`build_site.py` DISCOVERS new top-level folders during its preflight and
appends them to those lists AFTERWARDS. A folder the teacher made this
morning is a genuine input to the site and is not in the configuration
yet — so a configuration-driven fingerprint would be blind to it until the
next publish, which is the exact publish the marker exists to prompt.

So the rule is derived from what is on disk: everything non-hidden under
the course folder, minus

- another section's `section<M>/` folder (`section3` yes, `sections` and
  `section3b` no — those are folders a teacher is free to make),
- `node_modules` and the legacy non-hidden `merged_output`,
- `.DS_Store` / `Thumbs.db`,
- `course_config.backup.json` and any `*.tmp`.

**The How I Teach page (#209) is left out — under the fingerprint's RULE 2**
(since [#330](https://github.com/russellgordon/plantoir/issues/330),
2026-09-26). It never reaches a site, so editing it must not mark the section
"— Edited" or make the next Publish rebuild for nothing. But this list is a
wire format held byte for byte by three implementations that cannot change in
the same hour, so the change is VERSIONED rather than made
(`contracts/app-rules.json` → `publishedFreshness.fingerprintRules`):

- **Rule 1** is everything above. **Rule 2** is rule 1 less `How I Teach.md` at
  a reserved place — the top of the course, or the top of `section<N>/`
  (`HowITeachPage.isAtAReservedPlace` / `how_i_teach.is_reserved_place`, the
  same NFC-then-ASCII-only fold as `howITeachPage.matching`). Inside any other
  folder it is an ordinary page and counts; a look-alike counts.
  `filesCountedUnderRule2.cases` pins it.
- **Rule 3** ([#1068](https://github.com/russellgordon/plantoir/issues/1068),
  ruling 218.4, 2026-12-24) is rule 2 less everything kept by Undo: a file by
  its own name, and every file with a kept folder anywhere above it. None of it
  is ever on a site, so deleting a kept page once it has been looked at must not
  send the teacher off to deploy again. Each app asks the two name questions in
  one place, `KeptByUndoName` (Swift and C#), run over
  `keptByUndoOffTheWebsite.nameCases`; Python's is
  `how_i_teach.is_in_what_undo_keeps`. `filesCountedUnderRule3.cases` pins it.
- **The stamp says which rule it was taken under**: `fingerprintRule`, absent in
  every stamp written before #330, which means 1. The reader compares under the
  stamp's own rule, so an update of Plantoir never shows "— Edited" by itself; a
  rule it does not know counts as EDITED, as an unreadable stamp does.
  `stampRuleCases.cases` pins it. A new publish writes rule 3.
- **Who computes what.** The mac: Swift, in-process, interactive and launchd
  alike; it never runs `section_fingerprint.py`. Windows interactive: C#.
  Windows scheduled: `section_fingerprint.py`, run by the wrapper
  (`TaskScheduling.cs`) with `--rule` and the C# app's own `CurrentRule`, whose
  value the C# app records and later compares. So the coupling that must never
  break is C# ↔ Python, both on Windows: a new rule goes into both at once. The
  script's default stays rule 1, what a stamp naming no rule means.
- **The property that keeps it safe:** for a course that holds nothing the newer
  rule leaves out, both rules hash identically. A course that does shows
  "— Edited" by the older rule until its section's next publish.
- **The accepted window.** A course folder used by two computers whose Plantoirs
  are of different ages: the older one meets a rule it does not know and shows
  "— Edited" until it is updated or deploys the section itself.

Rejected: changing all three unversioned (whichever lands second gives every
teacher with the page a false "Edited" until their next publish, and a shared
folder an argument that never settles); leaving the page out by its content,
frontmatter say (the fingerprint deliberately reads no page).

`course_config.json` itself COUNTS — fonts, the sidebar and the coverage map
are inputs to the built site as surely as a page is. `Media/` counts, because
it is symlinked into the build. `hidden_explorer_components*` counts, because
it decides what the sidebar shows.

Two of those exclusions are load-bearing rather than tidy, and both were
found by reading `build_site.py` rather than by testing:

- **`.publish_state` is hidden on purpose.** The stamp is written into the
  course folder at the end of a publish. Counted, every publish would end by
  declaring the section edited — an indicator permanently stuck on.
- **`course_config.backup.json` and `course_config.json.tmp`** are written
  by `_atomic_write_json_with_backup` during the build's own preflight,
  whenever discovery finds something new. Same failure, less often, and
  therefore harder to diagnose. (Since #835 the temporaries are
  `.course_config.<random>.tmp` and `.course_config.backup.<random>.tmp`,
  hidden and ending `.tmp`, so they are skipped twice over; a
  `course_config.json.tmp` can still be met, left by an older build.)

`contracts/app-rules.json` → `publishedFreshness.filesCounted` runs all
sixteen of these as data. Wire that up before anything else here; it is the
half most likely to drift.

### Symlinks — the defect this shipped with, found by adversarial review

`FileManager`'s directory enumerator neither follows a symlink nor reports
it as a regular file. The first cut of this dropped every such entry, so a
`Media` folder symlinked into the teacher's Obsidian vault — exactly the
arrangement `build_site.py`'s own `_ensure_media_symlink` sets up —
contributed nothing at all, and every change inside it read as "up to
date". `.NET`'s `Directory.EnumerateFiles` has the same shape of trap
(`FileSystemInfo.LinkTarget`, and `EnumerationOptions` does not recurse
into a directory link by default), so do not assume you have escaped it.

The rule now: resolve links by hand, ONE hop.

- A link to a FILE contributes its target's size and date, recorded under
  the LINK's own relative path.
- A link to a FOLDER is walked, with each entry's path prefixed by the
  link's path. Links inside that walk are not followed — one hop is what a
  vault arrangement needs, and refusing the second is what stops a link
  pointing at its own parent from walking forever.
- A BROKEN link contributes where it points, so that repointing or
  removing it is visible rather than silent.

### A course that publishes into itself

Nothing stops a teacher choosing `courses/ICS3U/site` as their "publish to
a folder on this computer" destination — `deployFolderProblem` checks only
that the path is a full one (#227), that the folder exists and that it is
writable. `deploy.sh` then writes the entire
built site there, INSIDE the folder being fingerprinted, so each publish
would differ from the last and the window would say " — Edited"
permanently. Exclude the configured local destination, and everything under
it, whenever it resolves to a path inside the course folder. Contract cases
in `publishedFreshness.selfPublishing`.

### When the stamp is written

In `MultiDestinationDeployRunner.run()`, and only when
`outcome.allSucceeded`. A course publishing to two hosts, one of which
failed, has NOT published, and its marker must stay up — that is the whole
point of having redundant destinations mean something.

**The fingerprint is taken when the FIRST upload begins, not when the last
one ends.** A publish takes minutes; a page the teacher edits while it
uploads did not go out, and stamping the finishing state would mark that
edit as published. That is the one direction this feature must never fail
in: an early marker costs a needless publish, a late one costs a class that
never saw the page.

**It is taken before the BUILD, not merely before the first upload** — the
build is the longest part of a publish and the part that actually reads the
content. The first cut took it after the build and was wrong; the review
caught it against this document's own wording.

The cost of taking it that early is real and was accepted: `build_site.py`'s
preflight appends newly discovered folders to `course_config.json`, so a
publish that discovers one ends with the section still marked edited. That
is true rather than spurious — the teacher did add a folder — and it clears
itself at the next publish, when there is nothing left to discover. The
alternative hides a real edit, and this feature must not fail in that
direction.

### A scheduled deploy needs its own path to the same record

The other half the review found. A scheduled deploy does not go through the
deploy runner at all: launchd runs a generated shell script, so the flagship
"publish tomorrow's class overnight" feature published perfectly and left
the title bar saying " — Edited" until somebody published again by hand.

On the mac the fix was cheap because the agent ALREADY launches the app
binary rather than `/bin/bash` (for an unrelated and much sharper reason —
a bare interpreter has no application identity, so macOS grants it no
access to a working folder on the Desktop). So:

1. The plist's arguments carry `--scheduled-section <workspace> <CODE> <N>`.
2. The app fingerprints the section BEFORE running the script.
3. The script tracks each destination's own result — `ALL_OK`, deliberately
   not `&&`-chaining, since one destination failing must not stop the
   others — and on total success writes a sentinel file naming where it
   went.
4. After the script exits, the app records the publish if the sentinel is
   there, and consumes it either way so tonight's failure cannot read as
   tomorrow's success.

The sentinel exists because the script ends by booting its own launchd
agent out, so the script's exit status belongs to `launchctl` and not to
the deploy. Whatever Windows uses for scheduling (Task Scheduler) needs the
equivalent: something the scheduled run can say "every destination
succeeded" with, that is not its exit code.

**Done on Windows, 2026-08-22** (`GUI-IMPROVEMENTS.md` row 323). Windows'
version of the same shape, adjusted for the one real difference: Task
Scheduler runs `powershell.exe` directly rather than the app binary, so
there is no in-process C# alive at the moment the deploy actually happens
to fingerprint the section from.

1. `TaskScheduling.Schedule` always writes a wrapper `.ps1` now (previously
   only for 2+ destinations) — the wrapper is where all of this lives.
2. The wrapper fingerprints the section itself, before running any
   destination's `deploy.ps1`, via the app's own bundled Python
   (`scripts/section_fingerprint.py` — see that file for why this is a
   THIRD copy of the algorithm rather than reusing the C#). Fingerprinting
   happens at RUN time, not at schedule time, on purpose — see the rejected
   alternative below.
3. Each destination's `deploy.ps1` line is run un-chained (same "redundancy"
   rule as the mac), tracking `$allSucceeded` in the wrapper's own
   PowerShell state rather than an `ALL_OK` file convention — there is no
   equivalent of launchd booting its own agent out here, so the wrapper's
   own exit code would actually be trustworthy, but the sentinel is written
   regardless, to keep the two platforms' shapes matching and because the
   app still needs SOMETHING durable to read on next launch.
4. Only if every destination succeeded, the wrapper writes a JSON sentinel
   under `%LOCALAPPDATA%\Plantoir\scheduled\pending\` — course code, section,
   course directory, fingerprint, destination types/names, and a UTC
   timestamp.
5. `ScheduledDeployCompletion.ConsumePending()` — called from `MainWindow`'s
   `Activated` handler, subscribed before any `SectionDetailView` exists so
   it runs before that view's own marker refresh on the SAME activation —
   applies every pending sentinel (`SectionPublishState.RecordPublish` +
   the `SectionContentMarkedPublished` trail event, reusing the existing
   event rather than adding a new one) and deletes it either way, so a
   sentinel that failed to apply cleanly cannot sit there being reread
   forever, or be mistaken later for a deploy that never happened.

**Rejected: fingerprinting at SCHEDULE time instead of RUN time.** Far
cheaper — the app already has everything it needs in C# the moment the
teacher clicks Schedule, so this could have been a small addition to
`TaskScheduling.Schedule` with no Python involved at all. Rejected because
it is wrong in the direction that lies to the teacher: an edit made to the
section between scheduling it and the overnight run still goes out
correctly (the deploy publishes whatever is on disk at run time), but a
schedule-time fingerprint would stamp the STALE, pre-edit fingerprint —
so the marker would say "— Edited" about content that had, in fact, just
published. Fingerprinting at run time, in the wrapper, right before the
deploy — the same moment the mac's launchd path fingerprints — is the only
version that is correct either way, hence the third Python copy of the
algorithm rather than a cheaper C#-only shortcut.

### One false negative, written down so it is not a surprise

Restoring a page from a backup that preserves its modification date, where
the length happens to be unchanged, reads as UP TO DATE. `cp -p`, `rsync
-a`, unzipping and Time Machine all preserve modification dates. This is
the price of never reading file contents, which is what makes the check
cheap enough to run whenever a window comes to the front, and the cure —
hashing every byte of every page — costs more than the marker is worth.
Publishing is never blocked by the marker, so a teacher who suspects it can
simply publish. It is a contract case (`whenShown`) so that nobody
"discovers" it later and treats it as a bug.

### What is shown

`base` is the section as a teacher says it (`ICS3U Section 1`, #996); the
marker appends `" — Edited"` — em dash, spaces either side, capital E, all of
it Pages'. Contract cases in `publishedFreshness.marker`. The title bar only:
sentences go on naming the section `ICS3U-S1`. The section's tab bar takes
the title, without the marker, as its VoiceOver name. A selected course's
title is its code as shown (`ICS3U`, for a reference course too). With no course or section
selected, the title is the working folder's name as the Finder shows it
(`publishedFreshness.windowTitle`; `MainWindowTitle.swift` on the Mac).

**A section that has never published shows NO marker.** Pages does the
opposite (`Untitled 3 — Edited` on a document never saved), and it was
rejected here on purpose: a marker that is on for every new course from the
moment it is created is a marker teachers learn to ignore, which costs the
one it is for. An unreadable or corrupt stamp is treated identically to no
stamp, so a course predating this feature is quiet rather than shouting.

### One accepted imprecision, so nobody "fixes" it

A course-level page shared by every section marks EVERY section edited —
even though editing only `publishForSection3` in fact changes only section
3's site. Being exact means parsing the frontmatter of every shared page on
every check, which is reading files, which is the cost the whole design
avoids. The wording was chosen to stay true either way: a page this section
uses, or shares, has changed. It is early, not wrong.

### The refresh triggers, and the watcher NOT built

The mac recomputes on four events: the window appearing, the app becoming
active, this window becoming key, and a run finishing. Note that
`NSWindow.didBecomeKeyNotification` fires for EVERY window and panel in the
app — the assistant, a settings sheet, an alert — and app activation fires
alongside it, so several walks really can be in flight at once. Each
refresh therefore carries a generation number and a result is applied only
if it is still the current one; without that, a walk begun before a publish
can land after one begun afterwards and re-assert " — Edited" about a
section that has just gone out. Whatever Windows uses for its own
activation events needs the same guard.

Never on a timer, and never from `body` — a view that recomputed it while rendering
would walk the course folder every time a console line arrived during a
publish. The walk runs off the main thread, so a course on a slow network
volume cannot stutter a window coming to the front.

An FSEvents stream over the course folder was considered and deliberately
NOT built, on either platform. Neither app runs one today, the marker only
matters at the instant somebody looks at the title bar, and a watcher is a
cost paid continuously for an answer wanted occasionally. If the
on-activate refresh ever feels stale in practice, that is the moment to add
one — for the frontmost course only, coalesced — and not before.

Windows owes its own equivalents of the two mac-specific pieces: setting
the window title (WinUI does it on the window, not through a
`navigationTitle` modifier) and the activation events.

### The trail

New event `section content marked published`, in `ActivityTrail.Event` and
in `shared-rules.json` → `activityTrail.mustRecord`. It matters more than a
routine line because the marker is DERIVED: its presence and its absence
look identical on disk, so "it still says Edited after I published" has
nothing to look at without it. The line also records that the publish
succeeded at EVERY destination rather than merely at one.

## Built websites live outside the working folder

**Windows did this first, in row 290, and the mac caught up on 2026-09-05.**
This section exists because the mac's answer looks nothing like Windows', and
somebody reading the two side by side will wonder which is right. Both are: the difference is
the machinery, and copying either one onto the other platform would be a
mistake.

### What changed on the mac, and what it did NOT change on Windows

A section's built site used to be written to `courses/<CODE>/.merged_output`,
inside the working folder. It is derived — every file comes from the teacher's
notes and can be produced again — and Plantoir's own backups already skipped it
by name, but nothing OUTSIDE Plantoir did: a synced folder uploads every build
and charges it against the teacher's quota, Time Machine backs it up, a zip or
a Finder copy of the course carries it, Get Info counts it.

Measured on the small `EXC2O` course the mac's verification suite builds:
**331 files and 9.8 MB for one section**, and the cost is paid on EVERY build
rather than once, because Quartz emits its whole output fresh each time and the
mirror copies every file that has a new timestamp. A real course with media is
many times that.

**Windows is unchanged and should stay unchanged.** `PLANTOIR_BUILD_ROOT` →
`%LOCALAPPDATA%\Plantoir\builds\<folder id>`, honoured by
`scripts/toolchain_paths.py` → `merged_output_root()`, which does not nest a
`.merged_output` level when the variable is set. That flat layout is already
pinned by `scripts/test_deploy_course_dir_resolution.py` and is the reason
`deploy.py` derives the course directory from `COURSES_ROOT / <code>` rather
than by climbing from the built section — Windows' fix, and the shape this
piece reused.

### Why the mac could not just set the variable

Three reasons, and each of them is a mac fact:

1. **The build runs in a container that mounts only `courses/`.** A build root
   outside the working folder is invisible in there until a second mount
   exists — and `preview.sh`'s "does this container need recreating" check
   compared only the courses mount, so an added mount needed its own recreate
   rule as well.
2. **Six readers name the path today**, on both sides of the mount:
   `deploy.sh` (`MERGED_DIR_HOST`, `SECTION_DIR_IN_CONTAINER`), `preview.sh`
   (`OUTPUT_PATH`, and stop mode), and in Swift `BuildFreshness`,
   `ScheduledDeploy` and `SectionDetailView` — plus the shell freshness check
   `ScheduledDeploy` WRITES OUT for launchd, `verify.sh`, `verify-deploy.sh`
   and the screenshot harness.
3. **A launchd deploy and a teacher at the command line have no app.** If the
   app set a variable and they did not, the two would build into different
   places and `BuildFreshness` would call every build stale.

So: `courses/<CODE>/.merged_output` is a **symlink** to
`~/Library/Application Support/Plantoir/builds/<folder id>/<CODE>`, and the
launchers bind-mount that builds folder into the container **at the same
absolute path**, unconditionally, so the link resolves identically inside and
out and all six readers keep working untouched. The folder id is the same
`/bin/pwd -P | shasum -a 256 | cut -c1-8` that already names the folder's
container — the disk's own spelling of the folder, so a folder reached in
another case or Unicode form is still one folder (#189; [03](03-launcher-scripts.md)
→ "One folder, one spelling") —
so a folder's container and its builds folder cannot disagree about which
folder they belong to. It has to be under `$HOME` because the Colima VM mounts
only the home folder.

**Done for every working folder, not only the synced ones.** The benefit is not
confined to syncing — a backup, a copy, a zip and a folder size are all smaller
for it — and one code path is one code path: a rule that ran only for folders
Plantoir believes are synced would be a rule tested in one case and running in
another, and the detection is deliberately not certain enough to hang behaviour
on.

### Rejected, so nobody re-proposes them

- **One environment variable, as on Windows.** The three reasons above.
- **Computing the path at every reader.** Ten places name it; each one is a
  chance for two of them to disagree, and the failure mode of disagreeing is a
  publish that ships the wrong bytes.
- **A `.nosync` suffix.** iCloud-only — Dropbox and OneDrive ignore it — and it
  moves the path just as much as this does.

### What was MEASURED rather than read

The open question was whether a sync client would follow the link and upload
the target anyway, which would have defeated the whole thing. Tested on a real
Mac on 2026-09-05, giving a real iCloud Drive folder and a real
`~/Library/CloudStorage/Dropbox` a throwaway course folder holding a real note
and a `.merged_output` symlink to an outside folder with a 3 MB file in it:

- **iCloud** kept it as a link and reported the LINK as uploaded, at **82
  bytes** — the length of the target path — with `isUbiquitousItem` true and
  the 3 MB nowhere.
- **Dropbox** kept it as a link, tagged the LINK with its own extended
  attributes, and left the target folder outside Dropbox with none at all, so
  it had not reached through it.
- `du` of the synced folder counted 4 KB either way.
- **OneDrive is not installed on that Mac and was not tested.** If you can
  test the Windows equivalent cheaply it is worth knowing, even though your
  layout does not depend on it.

The consequence is worth knowing on both platforms: the LINK syncs, so a teacher
with two Macs receives one naming a home folder that does not exist there. A
link pointing anywhere other than this machine's own builds folder is replaced
before anything builds.

### The finding nobody had listed, and the one that belongs to both apps

**Archiving, restoring or replacing a course removes the link, but not the
build standing outside it.** And a course restored from a backup carries the
timestamps it had when it was archived, which can be OLDER than the site that
was built from it. So an adopted build would read as "already up to date" and
publish last month's pages, with every check agreeing. The rule that answers it
is one line: **a build folder with no link pointing at it is CLEARED, never
adopted** — the link is what says a build belongs to this course. Archiving a
course or a section discards its build outright as well, so the clearing is a
safety net rather than the only defence. Renaming a course is the exception:
its build is carried across, because a rename used to cost nothing and should
still cost nothing.

### The kept copies of geogebra.org sketches survive the clear (GitHub #789)

One thing under a course's builds folder is not derived from the notes:
`.geogebra-cache`, the copies of geogebra.org sketches the course's pages
name (item 9 of the GeoGebra section above). A cleared copy comes back only
while the Mac is online, and offline a sketch with no copy is a folder
problem. Each copy is named by the key of the fence that asked for it, so it
is right for any page that still carries that fence, however the course
folder came back. That is why the clear keeps it while the built sites go:
the clear exists because a build may be older than the pages it would
publish, and a copy keyed by its fence cannot be.

What keeps it, on the mac, in both implementations of the rule:

| Where the course is | What happens to the builds folder | The kept copies |
|---|---|---|
| Never linked, a missing link, a link elsewhere, a file where the link belongs | Every entry is removed except `.geogebra-cache` | Stay where they are |
| A real `.merged_output` moved out of the working folder | The old builds folder is removed and the moved site takes its place | Carried into the moved site first; its copy wins a shared key |
| A whole course restored from a backup (the app) | `discardBuiltSites`: the built sites go | Stay where they are |
| A course or a section archived | Discarded outright, as before | Go with the course |

Only a REAL `.geogebra-cache` folder is kept: one that is a file, a link or a
link to itself is cleared with the rest, so the course can keep copies again,
and nothing a link points at is touched. Copies are carried only out of a
real builds folder, never through one that is a link. Dot-named entries are
carried like the rest, by both implementations.

**Measured** (2026-11-12): the launchers' block against a scratch folder
lost a planted copy for a course never linked, a link naming another Mac's
folder and a missing link, and kept it for a course already linked; after
the change every row keeps it. The first eight of the thirteen cases in
`contracts/shared-rules.json` → `buildOutputLocation.keptCopiesSurviveTheClear`
fail on the old block (23 of 66 checks in `scripts/test_build_output_link.sh`),
and the app's six fault-free cases fail on the old `BuildOutputLocation.swift`
(18 checks, measured in a standalone harness). The review's five further
cases (a dot-named copy, a kept-copies entry that is a file, a link outside
or a link to itself, and a builds folder that is a link) fail on the first
version of the fix (8 of 90 checks; 6 of 60 in the app's harness, where
the dot-named case already passed).

**No sweep was added.** A copy whose fence has gone stays until
`geogebraFences.cache`'s own rule takes it: an entry unused for 90 days
(`figures.PRUNE_DAYS`) is removed by the next build that reads the folder.
Moving a copy keeps its modification time, so surviving a clear does not
reset that clock, and the folder stays bounded by the fences a course has
used in the last 90 days.

**Rejected:** setting the copies aside and putting them back (an
interrupted run strands them, and `discardBuildsForMissingCourses` removes
every builds-folder entry that is not a course code); moving them into the
course folder so they travel with it (Russell's first ruling on #789,
replaced the same day: a build that fetches would write into the course
folder, which the check of whether anything changed since the last build
could read as a change, and it would add files to whatever syncs or backs up
the course, so a second Mac fetches again the first time it builds online,
as before); keeping `.figure-cache` and `.swift-cache` as well (both are made again on this Mac with no network: the diagrams from the engines the website builder carries, and the Swift blocks by the Swift toolchain, a first download of about 1.3 GB kept in an image of its own that no clear touches; so a clear costs time, every diagram drawn and every Swift block compiled again on the next build, and nothing else; on Windows the toolchain is about 2.3 GB, kept under `%LOCALAPPDATA%`).

**Windows** has no link and so no clear of this kind; it discards a
course's whole builds folder when a course is restored from a backup, which
takes `.geogebra-cache` with it. That is the `windows` issue for #789.

**The Windows layout has the same hole in a different shape.** There is no link
there, so the "no link means clear it" rule cannot be copied — but
`%LOCALAPPDATA%\Plantoir\builds\<id>\<CODE>` outlives an archived course
exactly the way the mac's did, and a restore into that code will find it. Worth
checking; worth writing down either way if it turns out a platform is already safe,
because "we checked and it cannot happen here" is as useful as a fix.

**And a builds folder for a working folder that no longer exists is litter
nobody can name**, because the id is a hash and cannot be read backwards. The
mac writes `working-folder.txt` beside each builds folder and sweeps the ones
whose folder is gone — **only when that path was under the home folder**, since
"the folder is not there" and "the disk is not plugged in" look identical from
there and only the home volume is always mounted. You have the same problem and
can use the same answer.

### What an adversarial review found afterwards, and what travels

Row 403. Three of the thirteen findings are worth your attention rather than
just ours:

- **An access DENIAL must never read as "the folder is gone".** The launch
  sweep asked `fileExists`, which answers false for a folder Plantoir is not
  ALLOWED to look at exactly as readily as for one that has been deleted — and
  a working folder on the Desktop or in Documents sits behind a permission
  grant that can be absent at launch or reset by a re-signed build. Every
  launch would have deleted that folder's built websites. It asks `lstat` now
  and treats only `ENOENT`/`ENOTDIR` as deletion. Whatever you use before
  deleting a builds folder, ask the same question of it.
- **A test that matches a function's DEFINITION passes on a launcher that never
  calls it.** The contract test here matched the strings
  `container_has_builds_mount` and the mount flag — both satisfied by the
  definition and a comment — and `setup.sh` had no call site at all and passed
  anyway. Assert the CALL, on its own line.
- **If anything other than the app can move build output, it owes the trail
  the same line.** Only the app recorded the move, so a move done at the
  command line, or by a publish launchd ran at six in the morning weeks before
  the app was next opened, left no line ever. The launchers append it
  themselves now.

A fourth finding was made, acted on, and then REVERSED by the next review, and
the reversal is the part worth carrying: it was proposed that a link naming
ANOTHER Mac's builds folder should let this Mac ADOPT its own existing build
rather than clear it, saving a rebuild on every switch between two machines.
That is unsafe. A Mac cannot tell "the folder came back unchanged" from "the
folder was archived and restored while I was shut", and in the second case the
pages it would adopt a build for are OLDER than that build — so the freshness
check says up to date and the teacher publishes what they undid. Clearing costs
one rebuild, which is cheap and visible. **The general rule, which holds as
much as ours: never adopt a build you cannot prove belongs to the content as it
now stands.** A generation stamp — a UUID written beside the link and copied
into the build, adopted only when the two match — would buy both, and is
written down in the contract as the design to build if it is ever worth it.

And one that cannot happen to you at all, noted so nobody goes looking: your
build root is per-machine and never travels, so there is no foreign link to
read.

The second review also found the trap worth remembering about TESTING any
"we put it back" branch: the first version of the test made the course folder
read-only, which fails the MOVE rather than the link, so the branch never ran
and the test passed with the put-back deleted. Fail the step in the MIDDLE, and
re-check by putting the fault back.

### Two mac-specific traps, recorded because they cost time

- **`preview.sh --stop` finds a preview's processes by WORKING DIRECTORY**, and
  `/proc/<pid>/cwd` is the RESOLVED path — never the spelling a process used to
  get there. The sweep had to learn the resolved form as well, or `--stop`
  would report success and leave the build running. Your `--stop` uses
  `Win32_Process` on command lines and paths; if any part of it compares a path
  the teacher's process arrived by rather than the one it is in, it has the
  same bug waiting.
- **`shutil.rmtree` refuses a symlink**, which the research had flagged as a
  blocker for `--full-rebuild`. It turned out not to matter: that path removes
  the CONTAINER's `/tmp/quartz-builds` tree, not the host output. Written down
  because the research said otherwise and somebody will read it.

### The one thing a release note must carry: BOTH Macs have to be updated

A working folder synced between two Macs now needs both of them on this version
or later, and this is not a nicety. The mac's OLD `build_site.py` fails outright
on a link whose target is missing — `mkdir` raises `File exists` — and nothing
that shipped before 2026-09-05 can repair it. It is worse than one stale machine
failing on its own, because the launchers and `.toolchain/` live INSIDE the
synced folder: an older app "refreshes any launcher that differs" back to its
own copies, and a publish scheduled with launchd on the up-to-date Mac then runs
whatever `deploy.sh` is in the folder that morning — an old one recreates the
container without the mount and fails the same way. Before this change a version
mismatch between two Macs was harmless.

The lesson is portable even though the mechanism is not, and it is worth asking
before assuming a platform is clear: **what does an OLD
`plantoir-mcp.exe`, or an old app, do with a working folder a NEW one has
touched?** The answer here was "it cannot recover, and it drags the good machine
back with it".

### The upgrade path, which is the part that ships to real teachers

Everything a teacher already has survives, and nothing is one-way: the built
site is MOVED, never rebuilt from scratch and never deleted; `.netlify_sites/`
and `.cloudflare_sites/` are untouched because they live BESIDE
`.merged_output`, not inside it; the launchd scripts already written out keep
naming the old path and keep working through the link; and a container without
the mount is recreated once, which a toolchain change does anyway.

The rule that makes it safe is worth stating plainly, because either platform will
need the same discipline whenever you change where builds go: **every step is
allowed to fail without stopping the run, and the fallback is the OLD
behaviour.** The mac launchers run under `set -euo pipefail`, so an unguarded
`ln`, `mv` or `mkdir` would have turned "the built website could not be moved"
into "publishing is broken", silently, on a read-only folder or a full disk. If
the move succeeds and the link then fails, the move is put BACK — a course with
its site in the old place still publishes; a course with neither has lost its
website for nothing.

`scripts/test_build_output_link.sh` runs the real launcher block against every
one of those states and is wired into `verify.sh`. It is shell rather than
Python, so it does not run on Windows, but the STATES it lists are the ones
worth checking on any platform that moves build output.

---

[◀ Previous: Course Setup](04-course-setup.md) · [Back to index](README.md) · [Next: Quartz Customizations ▶](06-quartz-customizations.md)

## Which file each page came from (#518)

Every build of a section — a preview AND a publish — writes
`.page-sources.json` into the section's built output, beside `public/` and
`.visible-pages.json`, never inside `public/`, so no deploy uploads it. It
maps each address Quartz serves (the page's slug below the site's root) to the
file in the course folder it was made from, as a POSIX path with its `.md`,
and whether students see it. Open in Obsidian reads it to open the page a
section's preview shows (`09-mac-app.md` → "Open in Obsidian opens the page
the preview shows (#518)"). Format: `contracts/file-formats.json` →
`pageSourcesList`.

**Where and when.** `_write_page_sources` runs immediately before the
`if build_only:` branch that either builds for publishing or serves the
preview — after My Progress, the How I Teach sweep, the #246 hiding and every
other pass that adds or removes a page — so the list matches what Quartz
reads. It has to be before the branch: the serve branch never reaches the
publish-only `_write_visible_places`, and a preview is exactly when the list
is wanted. Atomic (`_write_json_atomically`), and a failure to write it
prints a warning and never fails the build: without it the app opens the
section as before. In the ALWAYS part of the build, so every existing folder
gets it on its next build.

**What it is made from.** `_vault_sources`, which the content copy already
fills for the date pass (#275). Per entry: `page_slug_as_quartz_serves`
(`_quartz_page_slug`, plus Quartz 4.5.0's two departures measured 2026-10-21
on 38 names — only an exact `.md` is a page, and a last segment `_index` is
`index`; `obsidianOpensThePreviewedPage.slugCases`); two files making one
address are written `{collided: true}` with no file; a page the build made
(My Progress, a coverage map), a file no longer there and one outside the
course folder after links are followed are left out; `hidden` is the build's
own `_is_draft`. The front page's entry gains `shows` when the teacher's
`section<N>/index.md` — read from the teacher's file, not the build's copy,
which gains a title and may gain the section marker — is nothing but a single
`![[…]]` line below its settings, naming exactly one page (Russell's ruling
1: open the class the front page shows), and with it `showsHidden`, the
build's `_is_draft` of THAT class page: the front page can be visible while
the class it embeds is hidden, and the trail's "(hidden from students)" is
said of the file that opens, so the front page's own `hidden` cannot stand
in for it (#518 implementation review).

**A shared page keeps its shared credit, in every reader (#678).** A folder
name can be shared AND per-section at once — section overrides are what that
is for, and the preflight adds a per-section name by itself the moment a
teacher makes a section-only page in a folder named like a shared one. The
shared folder is copied first and the section's folder over it, so the build's
folder then holds both. Until #678 the per-section copy credited EVERY file
under it to the section, so each shared page there was credited to a section
file that does not exist. This list corrected it for itself (#518); the
record's other readers did not. Since #678, `copy_the_per_section_folders`
credits a file to the section only when `os.path.lexists` finds it in the
section's folder, and every other file keeps the shared credit the shared copy
recorded; the #518 correction in `_vault_relative_source` is gone.

- **What it cost a teacher, measured.** A driver (kept with #678's closing
  comment, not in the repository) runs the real `build_section_site("EXC2O", 1, …)` (Quartz stubbed, stopped after the
  date pass; `python3.11`, which has `frontmatter`) on fresh copies of
  `courses/EXC2O` with every shared page's `createdSection1` stripped, so the
  write-back has work to do. A: EXC2O as shipped. B: a page
  `section1/Tasks/Section Task.md` added and `Tasks` added to
  `per_section_folders`. C: the same page, settings untouched (the preflight
  adds `Tasks` itself). Run back to back, 2026-11-01:

  | Scenario | Pages | Credited to a missing file | Write-backs | Written | Skipped without a word |
  |---|---:|---:|---:|---:|---:|
  | A, before and after | 270 | 0 | 99 | 98 | 0 |
  | B and C, before | 271 | **12** | 99 | 88 | **10** |
  | B and C, after | 271 | 0 | 99 | 98 | 0 |

  The ten skipped were the linked shared pages in `Tasks` (Lab Reports and
  Unit 2 Test among them): their SITE copy was dated, their file in the vault
  was not, and nothing said so. The written count is compared with A on the
  same day rather than fixed, because it moves with today's date and the
  fixture. It spies on `_write_date_into_the_teachers_page`; the site-only
  pass cannot see this, and neither can `verify.sh`'s `--site` check, whose
  EXC2O has no folder that is both shared and per-section.
- **Who it reached.** Only a folder a teacher made by hand that is both
  shared and per-section, since v1.4.0 (2026-09-27; the write-back came in
  1bf84d415 on 2026-09-25). No payload, skeleton or app feature makes one —
  none of the 39 payloads has a per-section folder other than `All Classes`.
  The first build after the fix writes the missing dates itself, so there is
  no migration.
- **Every reader of the record is mended by the one change**: the date
  write-back, the names in folder problems (`_place_in_the_course`) and in
  links into hidden pages, the name of a page whose settings cannot be read,
  the teacher's file the figure, quiz, GeoGebra and runnable-Swift checks read
  line numbers from (`_vault_source_of`, which fell back to the build's copy
  and so gave a wrong line), the site-said side file, and this list.
  `test_page_sources.py` and `test_dates_follow_the_class.py` drive the
  build's own `copy_the_per_section_folders` rather than a retyped loop, so a
  must-fail against them proves something; with the old credit restored,
  four page-source tests and the new date test fail.
- **`lexists`, not `exists`**: a section page that is a link to a file
  elsewhere is the section's page all the same, and the write-back must see
  it as one (since #1055 S2 it is dated through the link).
- **Left as it was, and known:** two names that differ only by case. In the
  container the content root is on ext4, so a shared `x.md` and a section
  `X.md` both land there; `lexists(section/…/x.md)` asks the host's
  case-insensitive disk through the mount and answers yes, so the shared page
  is still credited to the section and its date goes into `X.md`. #678 does
  not make that worse; an exact-name check (`name in os.listdir(parent)`)
  would close it, and is not in this piece.
- **Rejected:** correcting each reader, as #518 did for this list — eight
  readers, each one a place to forget; walking the section's folder instead of
  the build's — it would stop the frontmatter pass and the wikilink rewrite
  reaching the shared pages in a mixed folder, which they reach today;
  keeping the #518 correction as a safety net — it hid exactly this fault,
  and without it a regression is a page missing from the list, which
  `test_page_sources.py` fails on; a folder problem of its own for a folder
  that is both shared and per-section — it is a legitimate, designed shape.

**Measured against Quartz itself.** `scripts/test_page_sources.py` runs the
slug cases and a course copied the way the build copies it, in the image
under `verify.sh`; then `verify.sh` reads the real EXC2O build's list back
(`--site`) and requires a `public/<slug>.html` for every listed page students
see, and every listed file in the course folder.

**Rejected:** writing it only in a publish (a preview is the case it is for);
comparing its `buildId` with the preview's (the app never learns which build
a preview shows, and `.build-id` moves on Rebuild Preview before the list
does — diagnosis only); keeping it inside `public/` (every deploy route ships
`public/`).

## `Media` is mirrored WHOLE, so a picture is uploaded before its page is

**No longer true of the SITE since #901**, and kept for the record: the build
tree still holds `Media` entire, but the site's file emitter now copies a
file into `public/` only when a published page uses it ("A site carries only
the files its published pages use (#901)" above), so a picture that arrives
in `Media` is NOT on the site until a page that shows it is published. What
follows describes the behaviour before #901.

Every build copies the course's `Media` folder into the build tree entire —
not the subset the published pages happen to name. So a picture that arrives
in `Media` is in the next deploy's `public/Media` whether or not any visible
page shows it.

That has always been true of anything a teacher drops in there by hand.
Since 2026-09-21 it is also true of something Plantoir puts there on their
behalf: "Copy a Page from This Course…" (issue #207) copies a page's pictures
and files into the destination's `Media`, and the page itself arrives HIDDEN.
Measured on a real build of a real course: none of the copied pages appears in
the built site — zero occurrences of any of their titles across 282 rendered
pages — while the two PDFs and the 1.1 MB picture they brought ARE in
`public/Media`.

This is not a regression and it is not a leak of anything a student can find
by reading the site: nothing links to those files until the page is published.
It is written down because "why is last year's PDF on my site already?" is a
question somebody will ask, and the answer is a rule about `Media` rather than
anything the copy did.

A GeoGebra sketch named by `file:` (#578) is the one file Copy a Page leaves
behind: the fence's `file:` line is plain text, not a link or an embed, so
the copy does not see it and the copied page's sketch is `fileNotFound`
until the `.ggb` is put in the destination's `Media` (where the build's
lookup finds it by its name alone) or the line is changed.
