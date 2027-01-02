# 6. Quartz Customizations — the Complete List

[◀ Previous: The Build Pipeline](05-build-pipeline.md) · [Back to index](README.md) · [Next: Deployment ▶](07-deployment.md)

This document enumerates **every deviation from stock Quartz v4.5.0**
([source](https://github.com/jackyzha0/quartz/tree/v4.5.0)) made by the
toolchain, verified by diffing against a clean v4.5.0 checkout. Anything not
listed here is unmodified upstream Quartz.

Customizations are applied at four different moments, which is the key to
understanding the system:

| Layer | When applied | How | Where the change lives |
|---|---|---|---|
| **A** | Docker image build | Whole-file replacement (`COPY` in Dockerfile) | `patches/` → `/opt/quartz/quartz/{components,plugins/filters}/` |
| **B** | Course setup | Idempotent regex patch of `/opt/quartz` | `setup_course.py` |
| **C** | Site build (first build / every build) | Idempotent regex patch of the per-section output copy | `build_site.py` |
| **D** | Site build | Whole-file replacement from `support/` | `build_site.py` + `support/` |

Because every build starts from the layer-A/B scaffold and then applies C
and D, a teacher's output folder always contains the union of all four
layers.

---

## A. Components replaced at image build time

These five files in [`patches/`](../patches/) overwrite their stock
counterparts inside the image. The explorer's STYLES are not among them:
`explorer.scss` is Quartz's own, and the one thing added on top of it — the
page marker — comes from `support/quartz` (H). The first three implement the **two-tier
sidebar**: some folders are *expandable trees*, others are *plain links*.
The last two (A4) replace Quartz's draft filter with a publish filter.

### A1. `Explorer.tsx` (sidebar component, server side)

Stock behaviour: every folder in the Explorer is a collapsible tree node.

Changes:

1. **Imports `course_config.json`** (copied into the Quartz source tree at
   build time) and reads its `expandable` list.
2. Adds an `isExpandable(name)` helper (case-insensitive comparison via
   `localeCompare` with `sensitivity: "base"`).
3. Emits the expandable list into the DOM as a `data-expandable` attribute
   on the Explorer's `<nav>`, for the client-side script (A2) to consume.
4. **Ignores the per-layout `title` option** — the heading always comes from
   the locale file, which layer D rewrites to "Navigate this site". This
   guarantees consistent, teacher-friendly wording regardless of layout
   config.

### A2. `explorer.inline.ts` (sidebar behaviour, client side)

This script builds the sidebar DOM in the browser from a trie of all content
files. Changes:

1. **Imports `course_config.json`** the same way and defines
   `isExpandableName()`.
2. **Non-expandable folders are stripped of tree UI**: their chevron icon
   and nested `<ul>` (the "folder outer" element) are removed, so the folder
   renders as a plain entry — clicking it navigates to the folder's index
   page rather than expanding children. This is the mechanism behind the
   *expandable vs. link* distinction chosen in the setup wizard.
3. **Two-tier top-level sort**: at the sidebar's root level, entries are
   re-ordered into (1) non-expandable folders A→Z, (2) expandable folders
   A→Z, (3) loose files. Rationale: plain-link folders (Tutorials as a
   simple page, say) read like top-level navigation items, while expandable
   trees (Examples, Exercises) form a second visual group; mixing them
   alphabetically felt random to students.
4. Minor type fix: `order: ("sort" | "filter" | "map")[]` (stock v4.5.0 has
   a mis-parenthesized type annotation).

### A3. `FolderContent.tsx` (folder listing page)

Stock behaviour: a folder page always renders "N items under this folder"
plus a listing of the folder's contents.

Changes:

1. **`showFolderCount` defaults to `false`** — the "N items under this
   folder" line is noise for students.
2. **New frontmatter flag `renderFolderPages`** on a folder's `index.md`:
   set it falsy (`false`, `"no"`, `"off"`, `0`) to suppress the automatic
   page listing entirely, leaving only the index page's own prose. This lets
   a teacher write a fully curated folder landing page without an
   auto-generated file dump below it.

### A4. `publish.ts` + `filters-index.ts` (which pages reach the site)

Quartz ships two filters and neither says what a teacher means. `RemoveDrafts`
publishes everything except `draft: true` — but "draft" reads as
"unfinished", not "not visible to students", and teachers say a page IS or
ISN'T published, never that it is or isn't a draft. `ExplicitPublish` uses the
right word but flips the default to publish-nothing: in the example course 60
pages carry no flag at all, including every curriculum page, and every one
would silently vanish.

`patches/publish.ts` defines a `PublishFlag` filter with the teacher's word
and today's default: **a page is published unless it says `publish: false`**.
Strings are accepted as well as booleans, because YAML quoting varies and a
quoted `"false"` plainly means false. `patches/filters-index.ts` exports it
alongside the stock filters.

**The expression is `!(flag === false || flag === "false")`, and every word of
it is load-bearing.** The string comparison is EXACT, so `publish: "False"` is
a page students can see — one capital letter away from one they cannot. That is
not an oversight to tidy up, because of what feeds this filter: Quartz v4.5.0's
`FrontMatter` transformer parses with `gray-matter` using **`js-yaml` on
`JSON_SCHEMA`** (`quartz/plugins/transformers/frontmatter.ts`), a schema that
resolves only lowercase `true`/`false` and leaves everything else a string —
and the page reaching it has already been round-tripped through PyYAML by
`build_site.process_frontmatter`, which turns every real boolean into lowercase
`false`. So a value that is still mixed-case by the time this filter sees it is
one PyYAML declined to resolve, i.e. genuinely a string, i.e. not a flag. A
case-insensitive compare here would hide pages the build publishes, and both
apps' readers are written against this exact expression: see
[08 → Whether students see a page](08-course-config-reference.md#whether-students-see-a-page).
`scripts/check_visibility_against_the_site.py`, run by `verify.sh`, fails if
either this expression or that schema changes.

Forgetting the flag therefore leaves a page visible, which is a far kinder
mistake than a page disappearing without anybody noticing. The switch itself
is C1-13 — the image carries the filter, the build points the config at it.

### A5. `Head.tsx` (open-graph metadata, base URL fallback & the site's icon)

Stock behaviour: `og:image` is constructed unconditionally as
`https://${cfg.baseUrl}/static/og-image.png`. When `baseUrl` defaults to
`quartz.jzhao.xyz`, preview cards point to Jacky Zhao's site; when `baseUrl` is
cleared, it emits an invalid `https:///static/og-image.png` URL.

Changes:

1. Checks `const hasBaseUrl = Boolean(cfg.baseUrl && cfg.baseUrl.trim().length > 0)`.
2. Uses `https://${cfg.baseUrl}/static/og-image.png` when `baseUrl` is
   configured, or falls back to page-relative `joinSegments(baseDir, "static/og-image.png")`
   when `baseUrl` is absent.
3. Guards `twitter:domain`, `og:url`, and `twitter:url` so they are emitted
   only when `hasBaseUrl` is true.
4. Replaces the single stock `<link rel="icon" href="static/icon.png">` with
   three tags, so the tab carries Plantoir's mark instead of Quartz's:

   ```html
   <link rel="icon" href="./static/favicon.ico" sizes="32x32"/>
   <link rel="icon" href="./static/icon.svg" type="image/svg+xml"/>
   <link rel="apple-touch-icon" href="./static/apple-touch-icon.png"/>
   ```

   Order is load-bearing — a browser takes the LAST icon it understands, so
   the `.ico` (older Safari, Windows shortcuts) goes first and the SVG wins
   wherever it is supported. All three paths stay page-relative via
   `baseDir`, the same way the og-image fallback does, so a site served from
   a subfolder still finds them. The files themselves arrive in C2-25.

---

## B. Patches applied at setup time to the scaffold

Applied by `setup_course.py` to `/opt/quartz` (the template each build
copies), so they exist before any site is built. Both are idempotent.

### B1. Explorer "omit anchor" in `quartz.layout.ts`

Stock `quartz.layout.ts` calls `Component.Explorer()`. Setup replaces it with
a configured call whose `filterFn` consults a marked set. This is version 2 of
that filter (issue #265, 2026-09-24), copied from `setup_course.EXPLORER_BLOCK`:

```ts
Component.Explorer({
    folderClickBehavior: "link",
    filterFn: (node) => {
      // CQ4T-OMIT-ANCHOR: do not remove this line; build script overwrites this Set
      const omit = new Set<string>([""]);
      // CQ4T-HIDE-RULE: v2 - stored names, top level only
      const hiddenNames = new Set<string>();
      for (const name of omit) {
        hiddenNames.add(String(name || "").normalize("NFC").toLowerCase());
      }
      const depth = node.slug.split("/").length;
      if (node.isFolder) {
        if (depth !== 2) {
          return true;
        }
        return !hiddenNames.has(String(node.fileSegmentHint || "").normalize("NFC").toLowerCase());
      }
      if (depth !== 1) {
        return true;
      }
      const filePath = node.data ? String(node.data.filePath || "").normalize("NFC").toLowerCase() : "";
      if (hiddenNames.has(filePath)) {
        return false;
      }
      const stem = filePath.endsWith(".md") ? filePath.slice(0, -3) : filePath;
      return !hiddenNames.has(stem);
    },
  })
```

At build time, layer C rewrites the `const omit = new Set([...])` line with
the course's actual hidden items. The `CQ4T-OMIT-ANCHOR` comment
("Containerized Quartz 4 Teachers") gives the rewrite a stable landmark, and
`build_site.py` contains a preflight that re-injects a default set if the
anchor has gone missing (e.g. someone hand-edited the file).

**The rule** (`contracts/file-formats.json` → `sidebarHiding.matchRule`): a
`hidden` entry is the STORED name of a TOP-LEVEL item — a file by its name with
`.md`, a folder by its name, which is exactly what Course Settings offers and
writes — matched ignoring case and Unicode normalisation; nothing below the top
level is hidden by a name; a name without `.md` still hides `<name>.md`, so no
older entry is un-hidden. **Version 1** matched a folder on
`fileSegmentHint` at ANY depth and a file on `node.data.title` — its page TITLE —
with the build stripping `.md` so a file name could stand in for the title. So a
page titled differently from its file name was never hidden, and a nested
`Portfolios/Tasks` was hidden because the top-level `Tasks` was ticked. Titles
were never the input (the list was file names from the first commit, where this
filter was Quartz's own documentation example); the title match worked only
because every shipped page has title == file name. Measured: old vs new over 8 real
courses, 38 payloads and 50 skeletons (13,457 items), 0 differences. The only
direction toward SHOWING is a nested item sharing a ticked name, which the switch
list never offered, and which is still published either way.

Three constraints the text must keep, each tested in `scripts/test_sidebar_hiding.py`:

- **No `}` followed by `)` before the block's end.** The patchers find a block with
  the non-greedy `Component\.Explorer\(\s*\{[\s\S]*?\}\s*\)`, which would stop early
  and leave a truncated filter. Hence `if` statements, not callbacks.
- **No named inner function or arrow.** `filterFn` is serialised with `.toString()`
  and rebuilt in the browser, and Quartz bundles with esbuild's `keepNames`, which
  wraps `const f = (x) => ...` in a `__name(...)` helper that does not exist once
  the text is rebuilt — the filter throws and the sidebar fails to draw. The first
  draft of v2 had exactly this; `scripts/check_sidebar_hiding_against_the_site.py`
  (verify.sh) caught it, because it rebuilds the function from its text the same
  way, through Quartz's own `FileTrieNode`.
- **No backslash.** The patchers pass the block to `re.subn` as a replacement,
  where a backslash is an escape.

`fileSegmentHint` is TypeScript-private but read at runtime, as v1 did; `slug`
is public (a folder's is `<path>/index`, so two segments means top level).
Existing sections are brought to v2 on their next build
([05 → Stage 4](05-build-pipeline.md#stage-4-configuration-patching)).

**Purpose:** implements the "hide from sidebar" feature — hidden pages still
build and remain reachable by link and search; they are only filtered out of
Explorer navigation.

### B2. Steady ids in `OverflowList.tsx`

Stock: `const id = randomIdNonSecure()` — a fresh random DOM id for each
overflow list (Explorer, Table of Contents, Backlinks) on *every build*, which
changes every generated HTML page even when content is untouched.

Patch (#1085 F1, `build_site.patch_overflow_list_ids`, marker
`CQ4T-OVERFLOW-IDS: v1`): a module-level counter, moved in the list's factory,
so each list gets `overflow-1`, `overflow-2`, ... The factory runs once per
component as `quartz.layout.ts` makes the site's components, before any page
is drawn, so the order is the layout's and never depends on which pages are
built or in what order. The one function runs in three places: the Dockerfile
over `/opt/quartz` (checked against the image by `verify.sh`), `fetch-runtime.ps1`
over the Windows runtime, and every build's ALWAYS section over the section's
own copy, so a scaffold copied before the change heals itself.

Rejected: the old fixed `const id = "j8p48f"` (setup_course.py's
`ensure_quartz_overflowlist_static_id`, now gone). Three lists on one page
shared one id, so `getElementById` found only the first and the Table of
Contents' and Backlinks' fade stopped working; and it patched only a RUNNING
container, so a fresh or recreated one drew random ids again.

**Purpose:** build determinism. Netlify's delta deploy uploads only files
whose SHA-1 changed ([details](07-deployment.md#why-determinism-matters)).
Measured 2026-12-17 on EXC2O section 1 (336 files), Mac, own container: a
rebuild with nothing changed went from 300 differing files to 68 (all pages
with no date of their own, #1085 F2); a one-letter change in a dated page
from 301 to the 68 plus 2 (the page and `static/contentIndex.json`).

---

## C. Patches applied at build time to the output copy

All are functions in `build_site.py`, applied with regexes tolerant of
re-application (each detects "already patched" and no-ops).

<a name="c1-applied-on-first-build--full-rebuild"></a>

### C1. Applied on first build / `--full-rebuild`

These target files a teacher's settings never change between builds, so they
only need to run when the scaffold is (re)created.

| # | Patch | File touched | What & why |
|---|---|---|---|
| C1-1 | **Remove the Graph view** | `quartz.layout.ts` | Deletes `Component.Graph(...)` from the right sidebar. The force-directed graph is Quartz's signature feature for personal wikis, but for a linear course site it is visual noise that confuses students more than it helps. |
| C1-2 | **Drop git from date priority** | `quartz.config.ts` | `Plugin.CreatedModifiedDate` priority `["git","frontmatter","filesystem"]` → `["frontmatter","filesystem"]`. The output folder is not a git repo, and even if it were, file copy times would be meaningless. Frontmatter `created` (written by setup, managed per-section) is the source of truth. |
| C1-3 | **`defaultDateType: "created"`** | `quartz.config.ts` | Stock shows *modified* dates. A class website should show when material was posted/covered — the `created` date — not when a typo was last fixed. This pairs with the [date passes](05-build-pipeline.md#dates-drive-everything). Applied on the first build AND re-applied on every build, so a scaffold from an older toolchain picks it up. |
| C1-4 | **Folder page title = folder name** | `quartz/plugins/emitters/folderPage.tsx` | Title template `"Folder: X"` → just `"X"`. Cosmetic: "Exercises", not "Folder: Exercises". |
| C1-5 | **`showFolderCount: false`** | `quartz/components/pages/FolderContent.tsx` | Belt-and-suspenders re-application of A3's default (protects against the file being replaced by an upstream copy). |
| C1-6 | **Long-form dates** | `quartz/components/Date.tsx` | `formatDate` options `{year, month: "short", day}` → `{weekday: "long", year, month: "long", day: "numeric"}`. Lesson pages read "Friday, September 12, 2025" — teachers and students think in weekdays. |
| C1-7 | **Wider list-page meta column** | `quartz/components/styles/listPage.scss` | Adds `width: 240px` to `.meta` so the long-form dates from C1-6 fit on one line in folder listings. |
| C1-8 | **No highlight box on internal links** | `quartz/styles/base.scss` | Comments out `background-color: var(--highlight)` on `a.internal`. Course pages are dense with wikilinks; the tinted background on every one made pages look blotchy. |
| C1-9 | **Transclusion styles** | `quartz/styles/base.scss` (appended block) | Hides the "link to original" anchor (`a.transclude-src`), removes the blockquote border/indent from transcluded content, and sizes the page-header `h1` at 2 rem. Together these make `![[Other Page]]` embeds read as seamless parts of the host page — used to assemble daily lesson pages from reusable pieces. |
| C1-10 | **`transcludeTitleSize` frontmatter flag** | `quartz/components/renderPage.tsx` | Stock renders a transcluded page's title as a hard-coded `<h1>`. Patched to `page.frontmatter?.transcludeTitleSize ?? "h1"`, so a page can declare e.g. `transcludeTitleSize: h2` and nest correctly in the host page's heading hierarchy. |
| C1-11 | **Typography fonts** | `quartz.config.ts` | Writes the section's header/body/code font choices (from the setup wizard) into the `typography` block. |
| C1-12 | **`.netlify` link** | output root | Symlinks (or copies) an existing `.netlify` folder into the output so Netlify CLI tooling can diff, if present. Convenience only — the bundled deployer does not need it. |
| C1-13 | **Publish filter swap** | `quartz.config.ts` | `Plugin.RemoveDrafts()` → `Plugin.PublishFlag()`, activating the filter A4 baked into the image. Patched here rather than shipped as config because `quartz.config.ts` comes from Quartz's own repository at image build time. Idempotent: a config already naming `PublishFlag` is left alone. |

<a name="c2-applied-on-every-build"></a>

### C2. Applied on every build

These reflect settings a teacher may change at any time; running them every
build means a re-run of the setup wizard (or a hand edit of
`course_config.json`) takes effect on the next preview with no
`--full-rebuild` needed.

| # | Patch | File touched | What & why |
|---|---|---|---|
| C2-1 | **Local `course_config.json` + import rewiring** | `quartz/course_config.json`, `Explorer.tsx`, `explorer.inline.ts` | Copies the course config into the Quartz source tree and rewrites the A1/A2 imports to the correct relative path. Required because the patched Explorer *statically imports* the config: it must resolve at Quartz's own build time, including on Netlify-less machines. |
| C2-2 | **Reading time toggle** | `quartz/components/ContentMeta.tsx` | Sets `showReadingTime` (and its trailing comma display) in `defaultOptions` to match `show_reading_time`. |
| C2-3 | **Expand-on-navigate wiring** | `Explorer.tsx`, `explorer.inline.ts` | Injects `expandOnFolderClick` from course config as a `data-expand-on-navigate` attribute and gates the client script's "auto-open folders on the current page's path" logic behind it. Without the gate, navigating to a page inside a folder always sprang that folder open even when the teacher chose chevron-only expansion. |
| C2-4 | **Patched Backlinks component** | `quartz/components/Backlinks.tsx` | Whole-file replacement from `support/Backlinks.tsx` — see D below. |
| C2-5 | **Sidebar omit set** | `quartz.layout.ts` | First brings the section's copy of the B1 filter up to the current version (`ensure_sidebar_hide_rule_current`), then rewrites the anchor's `const omit = new Set([...])` with the course's `hidden` list AS STORED — `.md` kept, each name a JSON string — plus `Media`, `Curriculum Coverage.md` and every other coverage map's file this build wrote (#128: one map per curriculum folder) (`names_the_sidebar_hides`, never written back). This is the moment "hide from sidebar" choices become real. |
| C2-6 | **Folder click behaviour** | `quartz.layout.ts` | Sets `folderClickBehavior` on every `Component.Explorer({...})` to `"collapse"` (name click expands) or `"link"` (name click navigates), per `expandOnFolderClick`. |
| C2-7 | **Custom footer** | `quartz.layout.ts`, `quartz/components/Footer.tsx` | Normalizes the layout to `Component.Footer()` and replaces the footer JSX with the teacher's raw HTML (via `dangerouslySetInnerHTML`, as an escaped string literal since #871: see "Settings written inside a TypeScript string (#871)" below). Typically a licence notice. |
| C2-8 | **Page title** | `quartz.config.ts` | Sets `pageTitle` to `"<emoji> <label> S<N>"` — per-section emoji, the uppercased course code (or the custom short label, for a course recorded as a club whatever its code and for any other whose code has no grade in it), and the optional section marker. The whole title is written as an escaped string literal (#871), so a quote or a backslash in a short label or an emoji reads back as typed. |
| C2-9 | **Locale** | `quartz.config.ts` | Sets `locale:` to the configured code (affects all UI strings via the layer-D locale files, plus date formatting). |
| C2-10 | **Colour scheme** | `quartz.config.ts` | Replaces the entire `colors: { lightMode: {...}, darkMode: {...} }` block with the section's chosen scheme from `colour_schemes.json` (brace-counting replacement, not regex, to handle the nested object safely). A `secondary` too faint against the page is made readable first (section V, #1195). |
| C2-11 | **Social-media previews toggle** | `quartz.config.ts` | Comments/uncomments the `Plugin.CustomOgImages()` emitter line per the `--include-social-media-previews` flag. Generating Open Graph images roughly doubles build time, so it is opt-in and typically used only for deploys. |
| C2-12 | **Computed landing title** | `content/index.md` | The home page's frontmatter title is REPLACED with one computed from the current settings: `course_name`, the per-section grade toggle (`show_grade_in_title`), and the section-marker setting (which governs the ", Section N" suffix). Only the merged copy is written; the teacher's source file is never touched. |
| C2-13 | **Social sharing card** | `quartz/static/og-image.png` | `social_card.py` (Pillow) redraws the 1200×630 share image every build in the section's colour scheme and fonts — course name large, emoji + course code (+ marker) beneath. Replaces the stock Quartz card the site's head already links. |
| C2-14 | **Mermaid label hyphenation off** | `quartz/styles/base.scss` (appended) | Quartz hyphenates body text, and it leaked into diagram labels — WebKit acts on it, Chromium ignores it, so the same flowchart read "Ca-reers" in a preview and correctly in Chrome. `.mermaid, .mermaid *` now set `hyphens: none`. |
| C2-15 | **Mermaid waits for the code font** | `quartz/components/scripts/mermaid.inline.ts` | Mermaid sizes each box by measuring its label in the course's code font. It now calls `document.fonts.load()` for weights 400 and 700 and awaits `document.fonts.ready` before `mermaid.run()`, so boxes are never sized for a fallback face. |
| C2-16 | **Pie chart viewBox re-fit** | `mermaid.inline.ts` | Mermaid centres a pie title on the pie, which the legend pushes leftward, and never widens the chart — the overflow fell outside the viewBox and was clipped. Every pie's viewBox is re-fitted from `getBBox()` after render, so a long title widens the chart instead of losing its first words. |
| C2-17 | **Pie chart palette** | `mermaid.inline.ts` | Mermaid takes `pie1` from `primaryColor`, which Quartz sets to `--light` — the page background, so the first slice vanished, legend swatch and all. The palette is now SOLVED per colour scheme at render time from that scheme's own accents (contrast-filtered, then farthest-point selection), with `pieOpacity: 1`. Fixed fractions failed 74 of 86 scheme-and-mode combinations, which is why it must stay solved rather than tuned. `patch_mermaid_two_looks`, after it, mends the colours of the other kinds of diagram and keeps a light drawing for paper on a dark page (#1261, #1272; F4). |
| C2-18 | **Right sidebar column sharing** | `base.scss` (appended) | On a much-linked page the backlinks crowded out the table of contents. The contents are capped at 50% of the column (only when they have a sibling), the backlinks take the rest, and both lists scroll. |
| C2-19 | **The site's own fonts** (#566) | `quartz/components/Head.tsx`, `quartz/static/fonts/` | Quartz links Google's font stylesheet on every page. `patches/Head.tsx` links the site's own `static/fonts/fonts.css` instead, written on every build by `scripts/site_fonts.py` (05 → "A site serves its own fonts"). This replaced the patch that filtered system stacks out of Google's request (Google refused the whole request over one unknown family, HTTP 400, so NO fonts came, including the code font mermaid measures in); a section whose `theme.ts` still carries that filter is unharmed, since nothing calls it. The font VARIABLES in `theme.ts` are C2-31's. |
| C2-20 | **mhchem enabled** | `quartz/plugins/transformers/latex.ts` | Adds `import "katex/contrib/mhchem"`, so `$\ce{CaCO3(s) <=> CaO(s) + CO2(g)}$` renders. KaTeX runs at build time here, and the `katex` package Quartz already installs ships the extension, so this downloads nothing. |
| C2-21 | **Curriculum coverage map styles** | `quartz/styles/base.scss` (appended) | The grid, chips, and the five-step red → orange → yellow → green → blue scale for the generated `Curriculum Coverage` page. The colours are deliberately NOT taken from the course's colour scheme — the map's whole meaning is that ordered reading, and a scheme that recoloured it would destroy that. The scale was SEARCHED rather than picked by eye: `scripts/choose_coverage_scale.py` scores candidates on CIEDE2000 separation and through deuteranopia and protanopia simulation, which is why the top step is blue rather than a darker green — the closest pair an ordinary-sighted reader now sees is ΔE 31, against ΔE 10 before. Cells carry the expectation's code and nothing else: a digit in every cell turned the map into a table of numbers, so the count now reaches a screen reader through the cell's label and a teacher through the hover preview. The legend is a vertical list below a rule, worded "addressed once", "addressed twice", and so on. The ring marking assessed work is two rings — white inside dark — so that it stays legible on all five cell colours; a single tone disappeared on either the yellow or the darkest step depending on which was chosen. The style block is REPLACED rather than skipped when it is already present, so a stylesheet surviving from an earlier build still picks up changes. |
| C2-22 | **Backlinks "structural pages" set** | `quartz/components/Backlinks.tsx` | Rewrites the `const structural = new Set<string>([…])` block behind the `// CQ4T-STRUCTURAL-ANCHOR` comment in `support/Backlinks.tsx`, inserting every mapped curriculum folder's name and every coverage map's title (#128 — `Curriculum Coverage` always among them) in both title and slug form — the slug being Quartz's own (`_quartz_segment_slug`: `Q&A Curriculum` is `Q-and-A-Curriculum`; until #569 only spaces were replaced, so a folder named with `&` stayed in every panel). Those pages link to everything by nature, so without this every content page's backlinks panel is dominated by the curriculum index and the generated coverage map — noise that buries the pages a teacher actually wants to see listed. |
| C2-22b | **Backlinks overall-expectation map (#505)** | `quartz/components/Backlinks.tsx` | Rewrites the one `const overallChildren = new Map<string, string[]>([…])` line behind the `// CQ4T-OVERALL-ANCHOR` comment, on every build and with or without a coverage map (`set_backlinks_overall_children`, called right after C2-22): each overall expectation page's slug, mapped to its specific expectations' slugs (`overall_backlink_children`). See D1. |
| C2-23 | **Page title text shrinking & navbar vertical centering** | `quartz/styles/base.scss` (appended) | Prevents the navbar course code and section number from wrapping onto a second line on mobile by dynamically scaling the page title font size (`clamp(0.875rem, 4.5vw, 1.75rem)`) down to 50% of its original size and setting `white-space: nowrap`, while vertically centering the course emoji, code, section, and the light/dark mode toggle button with the adjacent search field. |
| C2-24 | **Deploy domain & `baseUrl` sync** | `quartz.config.ts` | Sets `baseUrl` to the section's actual public domain, or clears it when unpublished: the address a deploy's own rebuild was started for (`PLANTOIR_DEPLOY_BASE_URL`, set by `deploy.py` on that build only, #799: that leg's own custom domain when the course records one for its destination type, else the service's host; taken as given whatever its shape, a Unicode domain included, because the writer escapes it, #871 and #799's fourth review), else the primary destination's advanced custom domain, else the PRIMARY destination's site record (`.cloudflare_sites/` first for a course that deploys to Cloudflare Pages, `.netlify_sites/` first otherwise), else the other one. Until #799 the Netlify record was read first whatever the course deployed to, so a Cloudflare course ever deployed to Netlify carried the Netlify address, and `deploy.py` rebuilt it on every Cloudflare deploy for an address the rebuild never gave it (measured on Windows). Ensures OpenGraph (`og:image`, `og:url`) and Twitter card tags point to the teacher's live site rather than the stock `quartz.jzhao.xyz` default. |
| C2-25 | **The site's icon** | `quartz/static/{favicon.ico,icon.svg,apple-touch-icon.png,icon.png}`, `content/favicon.ico` | `install_favicon()` copies the generated set from `/opt/support/favicon` (see `scripts/brand_images.py`, which draws it from `mac-app/Plantoir.icon`). `icon.png` is overwritten rather than merely unlinked, so a built site carries no Quartz logo even where nothing points at one. `favicon.ico` is installed TWICE on purpose: the `static/` copy is what the A5 tags link, while the CONTENT-ROOT copy is the only way to get a file to `public/favicon.ico` — Quartz's Assets emitter copies non-Markdown files out of `content/` unchanged, and the Static emitter cannot write above `public/static/`. That root copy is what answers the implicit `GET /favicon.ico` made by feed readers, link unfurlers and older browsers that never read the page. It runs after the content folder is rebuilt from scratch, because a copy made any earlier is deleted a few lines later — silently, since the page still looks correct. |
| C2-26 | **KaTeX from the site itself (#494)** | `quartz/plugins/transformers/latex.ts`; `quartz/static/katex/` | Quartz v4.5.0's `externalResources` linked `cdn.jsdelivr.net/npm/katex@0.16.11/dist/katex.min.css` and `contrib/copy-tex.min.js` on EVERY page (400 links each on a built ICS3U site), while its own lockfile installs **0.16.21** and rehype-katex renders every formula with that at build time — so sites were rendered with one version and styled with another, and the maths depended on a third party and a network. `patch_katex_local` (marker `PLANTOIR-KATEX-LOCAL`, idempotent, independent of C2-20's import) replaces that block with two `additionalHead` functions: `<link rel=stylesheet href="<pathToRoot>/static/katex/katex.min.css" spa-preserve>` and `<script src=".../static/katex/contrib/copy-tex.min.js" defer spa-preserve>`, relative to each page so a site served under a folder finds them, kept across the site's page changes like `index.css`; the 404 page, served at any depth, links from the `baseUrl`'s path (review N6, Head.tsx's own rule). `install_katex_assets` copies the files from Quartz's own `node_modules/katex` every build (05 → Runnable code, step 4): the stylesheet (23,352 bytes), copy-tex (1,673), the **20 woff2 faces** (259,792) and the MIT licence — 284,817 bytes on EVERY site, woff2 only because every browser that can run a site's code takes woff2 first. Netlify's CSP loses `https://cdn.jsdelivr.net` by itself (07). **Rejected:** gating it per site on maths (Python cannot tell maths the way remark-math does — `$` in prose, currency — and a wrong guess breaks every formula silently; the cost is about 2% of Pyodide, uploaded once by content hash); all three font formats (1.10 MB); inlining the CSS into index.css (a generated SCSS file from node_modules every build); absolute `/static/katex/` (breaks a folder published under a subpath). **The print path had to follow** (#455 review S1): a link kept across page changes keeps its RELATIVE href, which then resolves against the new page — one folder off. print.inline.ts now takes every stylesheet for the print frame from the address the sheet was really fetched from (`link.sheet.href`), which fixed the same latent fault in its `index.css` lookup; measured by `browser-checks/maths_offline.mjs`: with the old code a handout printed after a page change from the top of the site to a page one folder down got a 404 KaTeX stylesheet (0 rules), now 249 rules. **The regression the plan expected did not happen:** a folder publish OPENED AS A FILE was expected to lose KaTeX's faces in Chrome (an opaque origin); measured 2026-10-17, Chrome for Testing 155 and Safari 26.6 both loaded `KaTeX_Main` and `KaTeX_Math` from `static/katex/fonts/` beside a page opened from disk, so the maths keeps its look offline from a file too (it used to need the network for the CDN). |
| C2-27 | **A folder page's table of contents (#520)** | `quartz.layout.ts` | `_wire_list_page_toc`, one of `wire_quartz_additions`' edits, puts `Component.DesktopOnly(Component.TableOfContents())` — the content layout's own — in `defaultListPageLayout`'s right column, which is `[]` in v4.5.0, and touches nothing else. Quartz renders every `folder/index.md` with that layout (and the tag pages), so a curriculum folder's index with `enableToc: true` and five headings of its own showed no table of contents: the data was computed and placed nowhere. Quartz's own rule then decides, as on any page — shown by default, `enableToc: false` hides it, and only with two or more headings of depth 3 or less on the page itself — so tag pages and folder pages with no headings of their own are unchanged. Measured on the #520 plan by editing a built layout and re-running Quartz: the curriculum index showed "Navigate this page" with its strand headings, while `Concepts/index`, `tags/A1` and the front page stayed at 0; expectation pages had shown a table of contents all along. Idempotent, every build; a list layout of another shape warns and is left alone. **Chosen** (ruling Q2 on the plan): on every folder page with the headings, as Quartz does on every other page — 49 of 1,009 folder index pages across `support/` show one, 9 of them without having asked. **Rejected:** only on folder pages that say `enableToc: true` (a wrapper component of our own, and a rule unlike every other page's). `scripts/test_folder_page_toc.py` drives it through `wire_quartz_additions`; verify.sh 6h reads EXC2O's built `Curriculum/index.html`. |
| C2-28 | **Every code block's line numbers, hairline and no ligatures (#585)** | `quartz/components/styles/codeLines.scss` (installed with Plantoir's additions, carried into `index.css` by `codeRunner.scss`) | Quartz numbers every highlighted line in a 1rem box with no separator. One gutter style for static blocks and the runnable editor: Quartz's own dimmed colour, the code font, a box `--plantoir-digits` wide (3 from line 100, 4 from line 1000, by CSS), a 1 px hairline in `var(--lightgray)`, no fill; no programming ligatures in any code element, inline code in prose included. On paper the hairline runs down each line past wrapped rows, printed even with a browser's background graphics off. Every site, every page with code - I12 says why and what was measured. |
| C2-29 | **My Progress under the class folder in the sidebar, and its emitter (#545)** | `quartz/components/scripts/explorer.inline.ts`, `quartz.config.ts`, `quartz/plugins/emitters/index.ts` | `pin_my_progress_in_sidebar` adds, once, an import of `progressRules.pinnedOrder` and one data line rewritten on every build (`{slug, after}`: the page's slug, or `""` when this build made none, and the class folders' slug segments), and loops over `pinnedOrder(orderedTopLevel, …)` — `orderedTopLevel` is a `const` (plan review F1). `_wire_emitters_index` exports `PlantoirProgress` (and, since #567, `PlantoirSiteSaid`, each export with its own check); `_wire_progress_emitter` puts it straight before `Plugin.Assets()`, and `_wire_site_said_emitter` puts `Plugin.PlantoirSiteSaid()` between the two (05 → "The safety net becomes a folder problem"). Every build, idempotent; a script or settings file of another shape warns and is left alone (the page then sorts last, or no manifest is written). Section L. |
| C2-30 | **The sidebar scrolls only itself (#611)** | `quartz/components/scripts/explorer.inline.ts` | `patch_explorer_scroll_in_sidebar_only` (marker `PLANTOIR-SIDEBAR-SCROLL`) replaces Quartz's one `activeElement.scrollIntoView({ behavior: "smooth" })` — which scrolled the PAGE as well as the sidebar, 300-600 px down a long page as it opened — with a scroll of the sidebar's own list: none when the current page's entry is inside a closed folder, none when it is already in view, otherwise `scrollTop` set once, at once, centring it. Every build, idempotent, run straight after C2-3's expand-on-navigate patch; a script of another shape warns and is left alone. `patches/explorer.inline.ts` keeps Quartz's line (A2 unchanged). Section O. |
| C2-31 | **Font stacks quoted one family at a time, and the system-font choice on the system stack (#629)** | `quartz/util/theme.ts` | Quartz's `joinStyles` wrote `--bodyFont: "<choice>", <fallback>`, quoting the WHOLE choice, so the "System fonts" choice — stored as `"Helvetica, Arial"` by both apps and `setup_course.py` — became ONE family of that name, which no machine has. The browser fell through to the fallback's `system-ui`: Chrome's platform-font query (`CSS.getPlatformFontsForNode`, Chrome for Testing 155.0.8059.39, this Mac, 2026-10-22/23) reports `.SF NS` (San Francisco), so Helvetica was never shown. **Russell's ruling (2026-10-22): those sites keep looking as they do** — San Francisco on a Mac, Segoe UI on Windows. So `patch_font_variable_stacks` adds `cssFontStack`: each family is quoted on its own, CSS keywords (`serif`, `system-ui`, `-apple-system`…) are left bare, and the system choice gets Quartz's fallback ALONE (`system-ui, "Segoe UI", Roboto, Helvetica, Arial, sans-serif, …`), which puts system-ui and Segoe UI ahead of Helvetica and Arial. Measured: the same query reports `.SF NS` for the old and the new stack. A single family comes out byte for byte as before, so a Google-font site's stylesheet does not change (`scripts/test_font_variables.py` runs the patched TypeScript under node and compares). Every build, idempotent, anchored on the three v4.5.0 lines (each must match once) and warning without editing anything otherwise; the helper is a RAW Python string, because `/["\\]/g` in an ordinary one loses a backslash and every course's build fails on an unterminated regular expression (caught in review; the test pins the text). **Rejected:** quoting each family with Helvetica first, as the planner first proposed — measured to render Helvetica, a visible change to every system-font site that Russell turned down; changing the STORED value (to `"system-ui, Helvetica, Arial"` or similar) — every existing `course_config.json`, the Windows catalogue, the contract cases in `shared-rules.json`, the mac goldens, `setup_course.py`'s detection, C2-19's filter and `social_card.py` all key on the literal, and old folders would still carry the old one, so the build is the one place that fixes all of them; Python writing the stacks as literals into `theme.ts` — typography lives in `quartz.config.ts` (C1-11, full rebuild only), so two sources could disagree; editing Quartz's `DEFAULT_SANS_SERIF`, which buys nothing. Not affected: the Google request (C2-19 already drops stacks), the printed page (#499's `print.scss` sets its own font variables), the social card. The label for the choice now says "System fonts (each device's own)" in the mac app and in `setup_course.py`, and the mac's font editor previews it in the system font rather than Helvetica. **Windows inherits the CSS free** (shared `build_site.py` against its bundled Quartz v4.5.0; a different `theme.ts` would only warn) and says the same label since #648 (`FontCatalog.PairingLabel`, `WorkspaceTests.SystemPairingLabel`). |
| C2-32 | **```text wrap: a text block's lines wrap (#653)** | `quartz/plugins/transformers/textWrapRule.ts`, `codeRunner.ts`'s second markdown plugin, `quartz/components/styles/codeLines.scss` (installed with Plantoir's additions, every build) | A ```text fence with `wrap` in its info string is wrapped in `div.plantoir-text-wrap` at the markdown stage, on every page; on screen its lines wrap at the window's width with each line's number on its first row and `…` in the gutter on the rest; code fences never wrap and `wrap` after them is ignored silently; print and the handout are untouched. Every other block is byte for byte as before. No new wiring: the plugin rides `CodeRunnerFences`' place straight before `SyntaxHighlighting`. Section P says why and what was measured. |
| C2-33 | **YouTube and Vimeo players from the picture form (#692)** | `quartz.config.ts`, `quartz/plugins/transformers/index.ts`, `quartz/plugins/transformers/plantoirVideo.ts` and `videoRules.js`, `quartz/components/styles/videos.scss` (installed with Plantoir's additions, carried into `index.css` by `PlantoirMetaLine.tsx`) | `_wire_video_transformer` puts `Plugin.PlantoirVideo()` straight BEFORE `Plugin.ObsidianFlavoredMarkdown(`, anchored and idempotent, so a section built before #692 gets it on its next build. Before OFM because OFM's own YouTube step replaces a picture's properties and the words in its brackets (the player's title) are lost. See S below. |
| C2-34 | **The site carries only the files its published pages use (#901)** | `quartz.config.ts`, `quartz/plugins/emitters/index.ts`, `quartz/plugins/emitters/plantoirAssets.ts` and `siteFilesRules.ts` (installed with Plantoir's additions), `quartz/build.ts`, `quartz/plantoir_site_files.json` | `_wire_site_files_emitter` swaps `Plugin.Assets(),` for `Plugin.PlantoirAssets(), // PLANTOIR-SITE-FILES` in place (a config of another shape is left alone and the build reports `assetsEmitter: "quartz"`, which every gate fails on). The emitter walks `content/` as Assets did and copies a file, at Assets' own address, only when a published page's tree names it in a place that holds an address (`siteFiles.addresses`, handed to the emitter in `quartz/plantoir_site_files.json`; never alt text, a title or a description), or its Print button's PDF, a declared GeoGebra sketch, the footer or the always-carried list names it, or a file it carries in turn names it: a carried HTML, SVG or CSS file is read at the same places, transitively (`siteFiles.followed`, parsed by `hast-util-from-html`; JavaScript is never read), both readers reading an address by `siteFiles.resolve`. Past `followed.limits.files` the emitter writes `.plantoir-follow-limit` beside `public/` and stops the build, which `build_site.py` says in words; it never carries every file. `patch_quartz_build_done_marker` (marker `PLANTOIR-EMIT-DONE`) makes `build.ts` write `.plantoir-emit-done` after the first emit, for the preview's check. All ALWAYS and idempotent. Documentation 05, "A site carries only the files its published pages use (#901)". |
| C2-35 | **A list shown from another page keeps its own indent (#1058)** | `quartz/styles/base.scss` | Quartz gives every bulleted list and checklist inside an embed `padding-left: 1rem` instead of the browser's 40 px. In stock Quartz that goes unnoticed, because an embed has a border and padding of its own; C1-9 takes those away, so the list alone sat 24 px too far left, once for each level, and its tick boxes hung outside the text. `patch_embedded_list_indent` turns that one value into `revert`, in place, on every build, so a section made before the change gets it without a full rebuild. Changed in place rather than appended to C1-9's block, which is written once and never read again. Measured on the task-box fixture in Chrome: the host's own box at 342.6 px and the embedded ones at 318.6 px before, all at 342.6 px after (`browser-checks/task_boxes.mjs`; `scripts/test_embeds_and_watcher.py`). |
| C2-36 | **A teacher's own video at the size typed (#1081)** | `quartz/plugins/transformers/ofm.ts` | Quartz reads the size in `![[picture.png\|400]]` and ignores it in `![[clip.mp4\|400]]`, so a recording of a small window filled the page. `patch_video_embed_size` makes the video's branch read a size, on every build: `\|400` sets the width and the height follows from the video's shape; `\|400x300` sets both; no number, or words, leaves the full width, even words that end in a number (`\|Lesson 3`): a size counts only when it is all that follows a bar, where Quartz's expression for a picture takes any number at the end. The width is written as a style as well as an attribute, because Quartz's own `video { width: 100% }` beats the attribute, with `max-width: 100%` so it never passes the column. `![words\|400](Media/clip.mp4)` is read the same way (#1128): Quartz makes that picture a video in a step of its own, patched beside it. Both forms carry an `aria-label` (ruling 209.24L, `plantoirVideoLabel`): the words typed, without the size, or the file's name when there are none. The same namer names a sound file (`![[name.mp3\|words]]`, `aria-label` on its `<audio>`) and a PDF (`![[name.pdf\|words]]`, `title` on its `<iframe>`), changing nothing else about them (#1168, ruling 213.12); a size typed on either changes nothing and is not part of the name. In `![[name.pdf#page=3]]` Quartz copies "page=3" into the words, so words that only repeat what follows the "#" count as none, for a sound file and a video (`#t=30`) too. The PDF's frame carries what follows the "#" in its address, which Quartz left out, so it opens at the page typed (ruling 222.7); `patch_pdf_page_in_capitals` (`quartz/util/path.ts`) does it for `HANDOUT.PDF` as well, in both forms and in a link, because Quartz's `splitAnchor` keeps `#page=3` as typed for a small-letter `.pdf` only and makes it `#page3` for every other file. The picture form reads a video's ending in any capitals (`IMG_1234.MOV`, ruling 222.6), as the double bracket form always has. The double bracket form's list of endings gains `.m4v`, which only the picture form's held (ruling 225.G4): `![[clip.m4v]]` said “Transclude of clip.m4v”. Measured on a built site (2026-12-23, Chrome for Testing 155 and WebKit 2359): both forms 400 px wide in a 1300 px window, and no wider than the column at 390 px. On a Retina display (device pixel ratio 2; Chromium 159 and WebKit 26.0, a real build) both are 400 points wide as well, and so is `![[picture.png\|400]]`; Media files are copied into the site byte for byte, so an 800-pixel picture at `\|400` is drawn with one screen pixel for each of its own. Checked in the image by `scripts/check_video_rules_against_the_site.py` (`OWN_VIDEOS`) over the file as a build leaves it, and by `scripts/test_embeds_and_watcher.py`. |
| C2-37 | **The preview server's watcher reads Windows' paths (#703)** | `quartz/build.ts` | The watcher's three handlers read the path through `toPosixPath`, and a rebuild passes over a file that is gone again, whose reading ended the server. `patches/build.ts` carries it; `patch_quartz_watcher_paths` gives it to a section made before it did. No teacher reaches either today: see [A running preview does not follow edits](05-build-pipeline.md#a-running-preview-does-not-follow-edits-671). |
| C2-38 | **A picture is never taken for a YouTube video (#940)** | `quartz/plugins/transformers/ofm.ts` | Quartz's YouTube step takes any picture whose address holds `v/` and then eleven characters for a video, so `![[Media/Dev/diagram.png]]` became an empty player. `patch_youtube_addresses` holds the step to YouTube's own addresses, on every build, by the test `videoRules.js` makes before it (`scripts/test_embeds_and_watcher.py` pins that the two are one expression). Checked in the image by `scripts/check_video_rules_against_the_site.py`. |
| C2-39 | **A picture's size in the form with a description (#1140)** | `quartz/plugins/transformers/ofm.ts` | Quartz reads a size in `![[picture.png\|400]]` only; in `![words\|400](Media/picture.png)` it kept the bar and the number in the description and drew the picture at its own size. `patch_picture_embed_size`, on every build, reads the size with the video's expression (C2-36: a size counts only when it is all that follows a bar) and hands it on as Quartz hands on the other form's (`width`, `height` or `auto`, `alt` without the size), so #612's picture sizes treat both alike. In a table the bar is typed `\\\|`, as for any bar there. A picture with no size is untouched. A YouTube or Vimeo address keeps its ruled size (`videoEmbeds`). Checked by `scripts/test_embeds_and_watcher.py`, `scripts/check_video_rules_against_the_site.py` (`OWN_PICTURES`, and two `videoEmbeds.cases`) and, on the built site at pixel ratios 1 and 2, `browser-checks/picture_heights.mjs` phase D (Media Widths Fixture, which holds a video in both forms too: #1128). |
| C2-40 | **A PDF or a sound file written the way a picture is (#1174, ruling 220.9)** | `quartz/plugins/transformers/ofm.ts` | Quartz turns `![words](Media/clip.mp4)` into a player and left `![words](Media/handout.pdf)` and `![words](Media/market.mp3)` as broken pictures. `patch_pdf_and_sound_as_pictures`, on every build, gives each the tag the double bracket form gives: a PDF its `<iframe class="pdf">`, a sound file (`.mp3`, `.wav`, `.m4a`, `.flac`) its `<audio controls>`, named by C2-36's namer (`title`, `aria-label`): the words typed, without a size, or the file's name. The ending is read in any capitals, and the ending and the name without what follows a "#"; the address keeps it, so `#page=3` still opens the third page of a PDF (for a sound file Quartz later tidies it, `#t=30` to `#t30`). The lines are put before Quartz's own test for a video's ending, and a picture never enters them. **A build that cannot make this change, or the video's, stops with exit 1** after the line saying why, where C2-35 and C2-37 to C2-39 only say so and go on. Checked by `scripts/test_embeds_and_watcher.py` (the stop included) and, in the image, `scripts/check_video_rules_against_the_site.py`: the `videoEmbeds.cases`, and every page with a picture read with and without this change, the same to the byte. |
| C2-41 | **Mermaid from the site itself (#566)** | `quartz/components/scripts/mermaid.inline.ts`; `quartz/static/mermaid/`; `patches/Head.tsx` | Quartz v4.5.0 imported Mermaid 11.4.0 from `cdnjs.cloudflare.com` on every page with a diagram, and told the browser to connect there (`preconnect`) from every page of every site. `patch_mermaid_local` (marker `PLANTOIR-MERMAID-LOCAL`, idempotent, independent of the font-wait and pie patches) loads the site's own `static/mermaid/mermaid.min.js` instead, by an address made from the page's own place in the site, once, kept across the site's page changes; `patches/Head.tsx` no longer has the `preconnect`. The file is there only while a page students can see has a diagram (`page_features.GATED_ASSETS`, `has_a_mermaid_diagram`; the rule and its cases are `shared-rules.json` → `mermaidDiagrams`). Every build, so a section made before the change is healed by its next one. Measured 2026-12-25 on a site built with Quartz v4.5.0 and served under a folder, every other host refused: a flowchart, a pie chart and a sequence diagram drawn in Chrome for Testing and in WebKit, after the site's own page change and after the theme button, the engine asked for once, and a page without a diagram asking for nothing of it. Quartz's output matched the rule on all 14 contract cases. **When it cannot be done** (ruling 232.1): the file is tried again from the builder's own copy (`/opt/quartz`), and the engine's copy again into a fresh folder, before one of three messages is said in the build's output (`mermaidDiagrams.buildMessages`); the patch prints nothing itself, because only the later count knows whether a page has a diagram. A site left on Quartz's address carries no engine. The computer's reason goes on the hidden `PLANTOIR_DIAGRAMS:` line, which both apps write on the activity trail (`diagrams could not be set up`), so a problem report has it. The fonts still come from Google: #566's next piece. |

#### Settings written inside a TypeScript string (#871)

Six C2 patches write a value from `course_config.json` inside a string in a
TypeScript file: the title (C2-8: the emoji, the course code, a club's
`custom_short_name`), the locale (C2-9), the colours (C2-10), `baseUrl`
(C2-24: a custom domain is free text in both apps), the three font names
(the typography block) and the footer (C2-7). Each goes through
`build_site.typescript_string`, which is `json.dumps(value,
ensure_ascii=False)`: a JSON string is a valid JavaScript string literal that
reads back as exactly the value. A footer's `</` is then written `<\/`, the
same text, so the footer cannot close the `<footer>` that the next build's
pattern looks for. The patterns that find a value written by an earlier
build (`TS_DOUBLE_QUOTED`, `TS_SINGLE_QUOTED`) match a whole literal,
escapes included, and every replacement is a function rather than a `re`
template, so a value's own backslashes stay text. That includes the colours'
fallback in `apply_color_scheme_to_quartz_config`, which inserts a block
after `typography` when the config has none; as a template it halved every
backslash (found in review, measured with `#fff\\u`).

Two limits to know. The fonts are the one writer of these that runs only
when the scaffold is first copied (`if full_rebuild or not
output_dir.exists()`), so a folder whose fonts failed to patch under the old
code keeps Quartz's defaults until `--full-rebuild`; the fonts come from an
18-family list, so only a hand edit reaches that. And `deploy.py`'s
`ensure_base_url_and_rebuild` reads `baseUrl` back raw and compares it with
the domain: for any real domain the JSON literal is the same bytes, and a
domain holding `"` or `\` (which no valid domain does) would only cost one
extra rebuild per deploy. The rule and its cases are
`contracts/shared-rules.json` -> `typescriptStrings`; the test is
`scripts/test_typescript_strings.py`.

**What was measured on `dev` before the fix** (the writers run over Quartz
v4.5.0's config head, the line read back with Node 22.6.0): a short label
`Chess "Club"` wrote `pageTitle: "📚 Chess "Club" S1",`, which Node refuses
with `SyntaxError: Unexpected identifier 'Club'`, so the site did not build;
`C:\Club` read back as `📚 C:Club S1`; a label ending in `\` with the section
marker off left the string unterminated; a `\u` before letters that are not
hex is `SyntaxError: Invalid Unicode escape sequence`. A font name with a
backslash raised `bad escape \s` inside `re.subn` and the fonts were not set;
one ending in `\` wrote `header: "Tail\",`, a syntax error; `G\1x` pasted the
matched prefix into the value. The locale and the base URL wrote a quote as
it stood. The footer's template literal escaped only a backtick, so `${x}`
would run as code, and the footer went through `re.sub` as a template, so
`<p>a\1b</p>` came out as `<p>a` + the previous footer + `b</p>`.

**What was rejected.** Refusing a quote or a backslash at entry: a club may
be called "The Quad", and the short label is free text on both apps.
Escaping only the double quote, as `_escape_font` did: the backslash was
then read as an escape. Keeping the footer's template literal and escaping
`${` as well: a plain string literal has fewer special characters and
multi-line HTML reads back the same.

**Windows owes nothing.** Both apps only write these settings; neither
writes quartz.config.ts or Footer.tsx (`pageTitle` appears in the apps only
as the progress marker "Updated pageTitle", whose print line is unchanged),
and Windows' builds run the same `build_site.py`, so its
PythonToolchainTests runs the new test.

### C3. Content-level transformations (every build)

Not Quartz-code patches, but part of the same customization story — they
adapt *Obsidian conventions* to *Quartz expectations* and are detailed in
[the build pipeline](05-build-pipeline.md#stage-3-content-assembly):

- `publishForSectionN`/`createdSectionN` → `publish`/`created` collapse
  (per-section publishing from shared files), with the legacy `draftSectionN`
  read inverted.
- Aliased wikilinks containing `section<N>/` paths rewritten to alias-only
  form.
- Curriculum folders' `created` timestamps synced to the section's newest
  page.
- `content/Media` created as a symlink to the course-level media folder.
- **One coverage map per curriculum folder generated** (#128; when the
  course has curriculum pages and `include_curriculum_coverage` is not
  false — one switch covers every map). The primary folder's map is
  `Curriculum Coverage.md`, exactly as before; each further DECLARED
  folder holding expectation pages gets `<Folder> Coverage.md` (see
  "Curriculum maps" below and `documentation/05-build-pipeline.md` → "The
  curriculum coverage maps"). Each is a heat map of every
  specific expectation, coloured by how many pages TRANSCLUDE it, with
  assessed work marked and one chip per overall expectation. It is written
  into the assembled content, never into the teacher's vault, so it is
  rebuilt from the site's own links every time and cannot drift. The link to
  each is inserted into the BUILT copy of `Key Links`, directly under the
  entry pointing into its folder. The page is also added to the Explorer's omit set, so
  it never appears in the sidebar: it is a teacher's instrument, reached
  from Key Links, and it sits at the content root where it would otherwise
  be listed above every folder. **Only published pages count** — a page held back with
  `publish: false` is not on the site, so it leaves the map exactly where it
  was until the day it is published. **And only pages the course teaches
  count**: the page carrying the connection must be linked from a class
  page, or from a page a class page links to. A page written over the
  summer and never scheduled has addressed nothing yet. Both readings take
  every shape in `shared-rules.json` → `readingALink` — `![[A1.1#Examples|see]]`
  counts, and `[[Worksheet#Part A\|a]]` on a class page makes Worksheet taught
  ([#314](https://github.com/russellgordon/plantoir/issues/314); until then a
  heading followed by an alias was not read as a link). The map applies Quartz's own draft
  test, and per-section publishing is resolved before it counts, so a
  course whose sections are at different points gets an honest map for
  each one.

---

## D. Locale files replaced at build time

`support/locales/` contains all 27 Quartz locale files, installed over
`quartz/i18n/locales/` on first build. Each differs from stock in exactly
four strings, translated appropriately in every language:

| UI element | Stock (en-US) | Replaced with |
|---|---|---|
| Backlinks panel title | "Backlinks" | **"When did we do this?"** |
| Backlinks empty state | "No backlinks found" | **"Not yet addressed in class."** |
| Explorer (sidebar) title | "Explorer" | **"Navigate this site"** |
| Table of contents title | "Table of Contents" | **"Navigate this page"** |

**Rationale:** this is the toolchain's most pedagogically interesting
customization. In a course site, the pages that link *to* a concept page are
the daily lesson pages — so a concept page's backlinks panel is, in effect,
a record of **which classes covered this concept and when**. Renaming
"Backlinks" to "When did we do this?" turns a wiki feature into a student
catch-up tool, and the empty state "Not yet addressed in class." tells a
student reading ahead exactly what it means. "Explorer" and "Table of
Contents" are likewise renamed to plain-language labels.

### D1. Patched `Backlinks.tsx` (`support/Backlinks.tsx`)

Complements the locale change, and carries three changes. First, an
`excludeBacklinks: true` frontmatter flag that suppresses the backlinks panel
on a specific page — useful where "when did we do this?" makes no sense (a
style guide, a syllabus) or where the link graph would mislead. Second, the
`CQ4T-STRUCTURAL-ANCHOR` set that C2-22 rewrites each build, which keeps the
curriculum indexes and the generated coverage maps out of every other page's
backlinks. Third, the `CQ4T-OVERALL-ANCHOR` map that C2-22b rewrites each
build, which makes an overall expectation's page list the lessons that did
its specific expectations (#505, below).

#### An overall expectation lists its specific expectations' lessons (#505)

**The rule** (`contracts/shared-rules.json` → `curriculumRules.overallBacklinks`,
run by `scripts/test_overall_backlinks.py`): "When did we do this?" on an
overall expectation's page (B1) lists every page that links B1 **or** any of
its specific expectations (B1.1, B1.2, `b1.3`) in the same curriculum folder.
One unlabelled list, each page once, in Quartz's order: the component runs
ONE filter over `allFiles` with `targets = [slug, ...overallChildren.get(slug)]`,
which de-duplicates for free. A specific expectation's page is unchanged
(direct links only), and structural pages stay out exactly as before.

**Why the overall page was empty.** Not the embed form and not Quartz skipping
the page: the data. Classes connect to SPECIFIC expectations. Measured on the
MPM2D example course: the only page linking "B1. Using Linear Systems to Solve
Problems" was the Curriculum index, which is structural; across all example
content, 44 pages outside a curriculum folder link an overall page directly,
almost all of them a Learning Goals page. Built with this change (MPM2D,
section 1 and section 2 alike), every one of the ten overall pages went from 0
listed pages to between 4 and 15 (B1: 13), each list equal to the union of the
direct links to the overall page and its specific expectations, while all
specific expectation pages list exactly their direct links (B1.3: 2, as
before).

**How.** `overall_backlink_children(content_root, plan)` reads each mapped
folder with `_collect_expectations` and groups specific expectations under
`overall_of(code)` — the coverage map's own rule, so the panel and the map's
overall chips count the same work. It is built PER FOLDER (two curriculum
folders can each have a B1, and each gathers only its own), and slugs are
written as Quartz v4.5.0's `sluggify` writes them (white space to `-`, `&` to
`-and-`, `%` to `-percent`, `?` and `#` dropped) by `_quartz_page_slug`,
which applies `_quartz_segment_slug` to each folder and to the page's name.
A digit-first or College
Board code has no overall expectation, so it gathers nothing. The map is a
JavaScript `Map`, not an object literal, so a page whose slug is
`constructor` finds nothing rather than a function.

**The coverage map's links use the same slug (#569).** They used an older
helper, `_quartz_slug`, that replaced only spaces. Measured on the #569 plan
with the ICS3U example course: renaming `Curriculum/A3. Subprograms.md` to
`A3. Subprograms 100% Done.md` stopped the build — Quartz said `URI malformed
at decodeURI … transformInternalLink` on `Curriculum Coverage.md`, then a
traceback and exit 1, with no sentence for the teacher. With the map's cells
and chips on `_quartz_page_slug` the same course built (exit 0) and the chip
linked `./Curriculum/A3.-Subprograms-100-percent-Done`, the page Quartz had
emitted. A `#` ("A3. C# Basics") made the rest of the old href a fragment, and
a folder named `Q&A Curriculum` gave links to `Q&A-Curriculum/…`, which Quartz
does not serve. The same plan measured the backlinks side: with that folder,
the structural set held `Q&A Curriculum` and `Q&A-Curriculum`, so its index
(slug `Q-and-A-Curriculum/index`) was listed on every expectation — the noise
#505 removed; it now holds `Q-and-A-Curriculum`. The slug is taken from the
whole segment, never `Path.stem` (a folder `Gr. 9 Curriculum` would lose
`. 9 Curriculum`). Measured on the #569 review: the new rule and the old one
agree on all 13,998 file and folder names under `support/`, so no existing
link moves. **Escaping was chosen over refusing** such a name with a folder
problem: Quartz already serves the page at its slug and only our href was
wrong, so a refusal would have given the teacher a sentence to act on where
nothing needs doing. **Not de-duplicated:** a name with nothing to slug is
still written twice into the structural set, as before, so the component's
bytes for every existing course are the ones `scripts/test_coverage_maps.py`'s
goldens hold. Cases: `curriculumRules.coverageMapLinks` (run by
`test_coverage_maps.py`) and a fifth `overallBacklinks` case; verify.sh 6h
plants `Curriculum/Z1. Planted 100% Overall.md` in the Example Course and reads
the built map.

**Rejected.** Direct links only (the panel would say "Not yet addressed in
class." for work the coverage map counts). Two lists — direct links first,
then the specific expectations' pages — or a labelled second list ("through
B1.3"): a page linking B1 and B1.3 would appear twice, and the label draws a
distinction the coverage map does not make. A map keyed by code across every
folder: two folders' B1 pages would each collect the other's lessons.

**Checked** by `verify.sh` 6h (continued), on a real EXC2O build: a page
embedding only `![[A2.1]]` must be listed once on the A2 page (it is listed
nowhere there on the old component — measured), and a page embedding both
`![[A2.1]]` and the A2 page must be listed once on A2 and once on A2.1.
Windows builds with the same `build_site.py` and the same component, so it
inherits this unchanged; `PythonToolchainTests` discovers the test.

### Curriculum maps: a second curriculum, and the codes a map reads (#128)

A course has one coverage map per curriculum folder it DECLARES
(`curriculum_folders` in `course_config.json`) that holds expectation pages.
The first folder's map keeps the page every course has always had,
`Curriculum Coverage`; every other is `<Folder> Coverage` — `College Board
Curriculum Coverage`, say — so declaring a second folder never renames the
first map. A course that declares nothing gets the one map it always had,
from the folder whose name mentions the curriculum.

A page is an expectation when its whole name is a code in one of three
shapes: `A1.1` (Ontario, BC; either case), `1.A` (a College Board skill), or
`CRD-1.A` — two to four capital letters, a hyphen, a number, a dot and one
capital letter (a College Board learning objective, such as `AAP-2.B` or
`IOC-1.F`). `12.3`, `B2`, `1.A.1` and `CRD-1.A.1` are not. On the map,
Ontario's strands come first by letter, then the skills by number, then
the learning objectives in a column per prefix (`CRD`), ordered by number
and letter. Only Ontario-style strands carry the chips for overall
expectations; a map with none leaves out every sentence about them.

**Adding a second curriculum** — AP Computer Science Principles, say.
Nothing Plantoir ships contains the College Board's pages: the framework's
text is the teacher's to bring. A teacher makes a folder such as
`College Board Curriculum`, ticks it under Course Settings → "Curriculum
folders", and asks Revise With ▸ Claude… to draft one page per expectation
code from the framework they have — `1.A`, `CRD-1.A` and so on, one page
each, named by the code alone. The next preview or publish draws a second
coverage map for it, linked from Key Links under that folder's entry.

---

## F. Additions installed every build: printable pages (#454, v1.6.0)

A page whose settings say `printable: true` prints as a worksheet that reads
like the teacher's LaTeX handouts (#499, F8); a page that says
`printPdf: <file in Media>` hands out a PDF the teacher already has. The
rules are data in [`contracts/shared-rules.json`](../contracts/shared-rules.json)
→ `printablePages` and [`file-formats.json`](../contracts/file-formats.json) →
`pageOptIns`; this section says how the site does it and why.

**Compatibility, stated first because it is the promise.** A page that does
not opt in renders exactly as it did before #454 (its sidebar aside, since
#515: below): its HTML carries no print
markup at all — no wrapper, no button, no style, no `@page` — and its date
line is the plain `<p class="content-meta">` it always was. Measured on EXC2O
(implementation review, `origin/dev` f7afcb83f against the branch): **all 300
pages that do not opt in are byte-identical** once what Quartz already varies
between ANY two builds is set aside (the explorer's random list id, build-time
dates on curriculum pages, and the order of tag-list entries sharing one of
those dates); the only pages that differ are the 7 that opt in. Every new CSS
selector is scoped to a printable page or the handout frame — or to figure
markup (`.pl-figure`, G, #485) — with TWO exceptions: #501's print block,
below, and since #515 the sidebar's page marker (H), which is NOT print-scoped and changes every page's on-screen
sidebar — and nothing adds an `@page`. So a page that does not opt in still
has byte-identical HTML, but since #515 its sidebar does not RENDER exactly as
it did before #454: page rows inside an open folder carry a dot. **verify.sh gates
it on every run**: section 5 plants "Printable Not Opted", the worksheet with
only `printable: true` taken out, and the 6h printable-pages check fails if
that page carries `plantoir-meta-line`, `plantoir-print`, `data-plantoir` or
`@page`, or if its date line is not the plain one straight after its title.

**Its HTML is unchanged; its PRINT is not, since #501 (v1.7.0, F9).** The
shared `index.css` carries one `@media print` block scoped
`html:not(.plantoir-printable):not(.plantoir-print-frame)` that hides the
sidebars and caps the column under ⌘P (`printablePages.everyOtherPage`). So
every page's stylesheet changed (`index.css` +316 bytes, measured on EXC2O in
the dev-test image) while its HTML stayed byte-identical (237 of 304 pages
once Quartz's random list ids are set aside — the explorer's AND a table of
contents' `<ul class="overflow">`; the other 67 differ only in the build-time
`<time datetime>` on Curriculum and tag pages and the order of list entries
sharing one, the variances named above), and
`postscript.js` identical but for the explorer id. The 6h check also looks
for the block's text in `index.css`, and `browser-checks/print_plain_page.mjs`
prints a page that does not opt in and reads its ink back. **WITHDRAWN:** this
paragraph used to say "⌘P of a page that does not opt in prints the same pages
with the same text" (Chrome for Testing 155, `pdftotext` identical, and Safari
26.6). True, and blind: the words Quartz's folder list covered on paper stayed
in the PDF's text layer, so a text comparison found them all (F9).
What every site DOES change is its two shared bundles, measured on EXC2O
against `origin/dev`: `postscript.js` 74,590 → 85,344 bytes (+10,754) and
`index.css` 35,386 → 41,045 (+5,659) on the final branch (the review measured
+10,525 and +5,659 at 84aead914, before the light-page wait and the corner
change), every rule in them scoped so it cannot touch an ordinary page.
Those are history, as #501's +316 above is: since #515 (v1.7.2) `index.css`
also carries the sidebar's page marker, 454 bytes, which DOES touch every page's
sidebar on screen (H); `postscript.js` is unchanged by it. Since #519 (v1.8.1) every page with a task item outside a quiz changes
its HTML (the boxes become tickable), and both bundles grow again (K7).

### F1. The files and how they reach a section

New files, not patches, live in `support/quartz/` at the path they take in a
section's Quartz copy, and `build_site.install_quartz_additions` copies them in
on EVERY build (ALWAYS section), so a section built before them picks them up
on its next preview:

| File | What it does |
|---|---|
| `components/PlantoirMetaLine.tsx` | Wraps the CONTENT layout's `ContentMeta()` only (folder and tag pages never get a button). Not opted in → renders the inner date line and nothing else. `printPdf` → a plain `<a … target="_blank">` to `Media/<Quartz slug of the file>`, built with Quartz's own `slugifyFilePath` so the address is the one the Assets emitter writes (measured with `&` and a space: `Media/plantoir-print-fixture--and--key.pdf`). `printable` → Print, the summary of a `<details>` menu (#499, decision 29: Portrait / Landscape radios, then Questions only, Answers only, Both — nothing prints until a choice), at the TRAILING edge (`margin-inline-start: auto`, so right-to-left too), present even when the date line shows nothing (decision 6), and an inline `<style id="plantoir-print-page">` with the Latin Modern `@font-face` rules, the `@page` box (margins, NO size — F4) and its four corners for ⌘P, and the code box. The page's `title` and `description` travel in `data-settings` for the footer and the subtitle. Reads `quartz/plantoir_print.json` with `fs` rather than importing it, so a missing file costs the button, never the build. Forwards the inner component's `css`/`afterDOMLoaded` (review S7). Both the Print button and the PDF link open with a printer glyph (#497): an inline `<svg>` stroked in `currentColor`, 1em square, `aria-hidden` so the button is still read as its label alone, drawn the way Quartz draws its search and dark-mode icons — no image file, hidden on paper with the button, and nothing on a page that does not opt in. |
| `components/scripts/printRules.ts` | The rules with no DOM and no imports — answer/question/unfold roles, labels and answer places, question numbering, part letters and columns, title cleaning, page labels, the paper box, the footer, which callouts keep a box, the code box, the completeness decision, and the `@page`/`@font-face` text both ⌘P and the handout write — so `scripts/check_print_rules_against_the_site.py` can bundle it with the scaffold's esbuild and run every contract case in Node (verify.sh). `PlantoirMetaLine.tsx` imports it too, so ⌘P's page box and the handout's cannot drift. |
| `components/scripts/print.inline.ts` | The button, the handout, ⌘P and the preview handoff (F3–F5). Bundled into every site; inert unless the page carries a printable meta line. |
| `components/styles/sidebarPageMarker.scss` | Not print: the sidebar's page dot (#515, H). Rides on `PlantoirMetaLine`'s `concatenateResources` as `figures.scss` does, so no wiring edit; reaches every page's `index.css`. |
| `components/styles/pictures.scss` | Not print: every picture laid out at its real height before it scrolls into view (#609, M) — one rule overriding Quartz's `img { content-visibility: auto }` — and, since #612 (N), `height: auto` for the pictures the build sized (`img[data-pl-sized]`). Rides on `PlantoirMetaLine` the same way; reaches every page's `index.css`. |
| `components/scripts/pictureEnlarger.inline.ts`, `components/styles/pictureEnlarger.scss` | Not print: a picture shown smaller than it is opens larger, over the page (#1060, U). Ride on `PlantoirMetaLine` the same way. |
| `plugins/transformers/plantoirPictureSizes.ts` | Not print: writes each local picture's real `width` and `height` and the marker `data-pl-sized` at the html stage, straight after `PlantoirTasks` (#612, N). Exported by the transformers index and wired into `quartz.config.ts` by `wire_quartz_additions`. |
| `plugins/transformers/pictureSizes.js` | Not print: the dependency-free reader of a picture's own size and the attribute rule (#612, N). Plain JS so `scripts/check_picture_sizes_against_the_site.py` imports the same file in Node and holds it to Pillow. |
| `components/scripts/diagramLooks.ts` | A Mermaid diagram's light and dark colours, its light drawing for paper, and what is put right in each drawing (#1261, #1272; F4). Imported by `mermaid.inline.ts` as the build patches it, and by `print.inline.ts` |
| `components/styles/print.scss` | On-screen button styles, ⌘P rules under `@media print { html.plantoir-printable … }`, and handout rules under `html.plantoir-print-frame`. No bare `@page` anywhere (review B2: it cannot be scoped). |

Two marker edits wire them in (`wire_quartz_additions`, idempotent, ALWAYS):
`components/index.ts` exports `PlantoirMetaLine`, and `quartz.layout.ts`'s
content layout becomes `Component.PlantoirMetaLine(Component.ContentMeta())`.
**REJECTED: a third edit to `mermaid.inline.ts`** (an event saying diagrams are
drawn), in the first implementation: that script is INLINED into every page,
so it changed the HTML of every page on every site. The handout waits by
watching the diagrams instead (F3). Also rejected: `patches/` rows (nothing of
Quartz's is replaced), a meta tag in `Head.tsx`, appending to `base.scss`
(marker appends freeze, see C2), and resolving `support/quartz` from the
working directory as the Backlinks copier does (then `check_baked` would
compare the tree with itself). A file later REMOVED from `support/quartz`
stays in sections that have it; nothing imports it, so it is inert.

Every build also writes `quartz/plantoir_print.json` (`scripts/print_settings.py`):
the four corners composed from the course's `print_*` settings, the words, the
answer kinds and title words, and the Curriculum connection's heading words.
No default mode since #499: nothing prints until the teacher chooses. Corners are Python
because they depend on the COURSE's settings, which the site cannot read.

### F2. The engine, gated per site

Paged.js 0.4.3 (`/opt/vendor/pagedjs`, see 02) — and, since #499, the six
Latin Modern faces beside it in `fonts/` (631,940 bytes, F8) — is copied into
a section's `quartz/static/pagedjs` only when at least one page students can see opts in
and has no PDF of its own (`page_features.install_gated_assets`), and taken out
when none does — verify.sh 6c checks it is gone once the planted pages are.
So a course that never prints carries none of its 502,617 bytes. The gate runs
on the build's processed copies, before Quartz. **The live-preview edge:** a
page that gains `printable: true` while a preview is ALREADY running gets its
button on the next build of that preview but the engine only on the next
build that runs the gate — until then Print uses the fallback (F3).

### F3. The handout (Print)

On each page load the script stamps every callout in the article with its
role, read from what was folded WHEN THE PAGE LOADED (a student who opened an
answer toggles the same class; plan finding C). On Print:

1. Dark page → `saved-theme="light"` and a `themechange` (the reader's saved
   preference is never written). Then, on EVERY page, wait until every
   Mermaid diagram's OWN child is an `svg`, 8 s cap — at once when they are
   already drawn. Measured: Mermaid first draws into a temporary box, and
   taking the first `svg` found printed a blank space; and a LIGHT page opened
   from the preview (F5) starts printing before Quartz has drawn anything, so
   the first version, which waited only on dark pages, printed every diagram
   as its source text (implementation review B1: Safari's PDF read
   "flowchart LR / A[Expand] --> …"; Chrome had 0 of 5 drawn).
   `browser-checks/print_handout.mjs` prints the verify fixture that way in
   headless Chrome for Testing and fails on source text; verify.sh 6h runs it
   when a Chrome for Testing is on the Mac. Proven against the old code.
2. Await every function in `window.plantoirPrint.prepare` (the hook #485 E1
   and #455 register in).
3. Clone the title and article; the page's Curriculum connection is taken
   out of the copy first, in every mode (#498, below in F4). The questions
   keep the numbers typed in them (`printablePages.questionItems`, F8); answers
   are lifted, with their place (`answerPlace`: "7.", "3. a)",
   "Practice · 3.", the first line of a question with no number, the nearest
   heading, else "Answer n"), into an answer key
   headed "Title — Answers" on a fresh page — their bodies only, never the
   callout around them, the parts of one question gathered under its number
   in columns; question headings and question callouts become numbered items,
   and an ordered list inside one becomes lettered parts; every other folded
   callout opened in place; "(click to expand)" dropped; code longer than 25
   lines may split and flows rather than scrolls; an `svg` with a size and no
   `viewBox` gets one; code line numbers written out (Paged.js does not carry
   Quartz's line counter: every line printed "1") with each block's digit
   count, so the number box is as wide as "110".
3a. Every picture decoded and given `width`/`height` from its NATURAL size
   (a `|300` width kept) — never from the screen, where Quartz's
   `content-visibility: auto` measured every picture below the fold 0 × 0
   (#499 review B1; since #609 the screen lays every picture out, M, but at
   the column's size, not the paper's, so natural sizes are still the ones
   to use). Then every element that carries words or a picture is
   stamped for the completeness check (step 6a).
4. An iframe ON SCREEN but invisible (`opacity:0`): off screen, Safari
   paginated about one page per 8 s (11 pages ≈ 90 s); on screen, 192 ms.
5. Paged.js paginates with `index.css` plus a page box written by
   `printRules.pageBoxRules` with the chosen paper's `size` and the corners,
   the bottom two being per-page `--plantoir-footer-left` and
   `--plantoir-page-label`, PLUS the break and overflow rules spelled out
   unscoped, by classes the handout adds rather than `:has()` — Paged.js decides breaks by matching
   selectors against the content BEFORE it sits under the frame's `<html>`,
   so `html.plantoir-print-frame .plantoir-answers { break-before: page }`
   matched nothing (measured: the answers began mid-page). Margin boxes use
   no-break spaces: "Page 1 of 3" wrapped onto three lines in Safari — except
   the top-left corner, which may take two lines: a long school name sharing
   it with the course code printed ON TOP of three blanks (review S3,
   measured with "St. Michael's Catholic Secondary School of the Arts ·
   EXC2O"; two clean lines after, handout and ⌘P). The top corners sit on
   their bottom edge, so the blanks line up with the name's last line.
6. Pages labelled "Page n of m" then "Answers n of m" (decision 3), the
   footer naming the page ("Title · CODE", "Title — Answers · CODE").
6a. **Completeness (#499, review B2):** every stamped element must be on a
   page and none may run more than 1.5 px past its page's content box (or be
   a loaded picture laid out 0 px tall). Otherwise NOTHING prints, the button
   says `printablePages.words.incomplete`, and the console names what ran
   off (`149 span.katex-display 137px`). Measured: it refused the verify
   fixture's 30-line displayed formula on LANDSCAPE paper (taller than the
   6.85 in content box; a formula is one line box and cannot split) and
   passed it on portrait; the fixture now carries 20 lines.
6b. `print()`, and the page put back only once the print is known to have
   happened (#576, v1.9.0; the rule is `printOutcome` in `printRules.ts`, its
   cases `shared-rules.json` → `printablePages.printRequest`). **`print()`
   does not always print before it returns**, and the old step — restore the
   moment it returns, in case a browser never sends `afterprint` (review N4)
   — took the frame away before WebKit's print in the fallback. What each
   browser does, measured:
   - Safari's paged path, Chrome and Edge: `print()` blocks with the dialog up
     (8.6 s until Cancel, Safari) and sends `beforeprint` and `afterprint`
     inside it. **Safari sends both to the PAGE's window, never to the
     frame's** (0 of 8 sheets), so the old `afterprint` listener on
     `frame.contentWindow` never fired there; only the restore after the
     return put Safari back. Cancel fires `afterprint` too.
   - Headless Chrome for Testing 155: `beforeprint` on the FRAME's window,
     synchronously inside `print()`, and never `afterprint` (3 of 3, plan
     review).
   - WebKit asked to print a frame still loading a face or a picture:
     `print()` returns in 0 ms, sends nothing, and prints when the frame has
     loaded — if the frame is still there. Safari 26.6 on the fallback:
     `print()` called ~90 ms after the press with `fonts.status` "loading",
     frame removed 3 ms after it returned, no sheet (3 of 3, any page size);
     with the frame's removal suppressed, the sheet opened **39 ms later**.
   So `beforeprint` and `afterprint` are heard on BOTH windows, and
   `printablePages.words.preparing` goes on `beforeprint` (not before
   `print()` is called). When `print()` returns having sent either event, the
   page is put back at once — waiting for an `afterprint` headless Chrome
   never sends would hold the button. When it returns having sent neither,
   the frame stays and the page waits for the rest of the budget:
   `afterprint` puts it back, `beforeprint` alone keeps it waiting (its sheet
   may be up), and when the wait ends it is put back — saying
   `printablePages.words.couldNotPrepare` only if no `beforeprint` ever came.
   That wait is what is left of the budget but **never less than 3 s**
   (`PRINT_LAST_WAIT_MS`, `printRequest.lastWaitMs`), so a print WebKit put
   off just as the budget ran out is not cut off at 0 ms (implementation
   review); "Preparing to print…" can therefore last up to 33 s.
   **One budget, 30 s from the press** (`PRINT_BUDGET_MS`, `printRequest.budgetMs`),
   bounds every wait that could otherwise never end, on BOTH paths, not a
   chain of limits (`printRequest.budgetStages`): the pictures of step 3a (a
   picture that never arrives used to leave the words up until a reload,
   #576 comment 2), the print layout's script, `previewer.preview` and the
   decode of its pictures (the first version of #576 left these out: a
   layout that never finished still said "Preparing to print…" at 42.6 s,
   implementation review case W), the fallback's settling (below) and the
   wait after `print()`. Out of time at any of them, nothing is printed and
   the button says `couldNotPrepare` (`outOfTimeBeforePrint`); running out
   in the print layout does NOT fall back to the browser's layout, which
   would have no time left either. The diagrams' 8 s, the stylesheets' 3 s
   and the faces' 4 s keep their own caps, inside the same clock. One
   consequence: a page whose faces were held 7 s took 35 s to reach
   `print()` on the Paged.js path in Safari (measured before the change) and
   printed; under the budget it would say `couldNotPrepare` instead (inferred,
   not measured — in Chrome the same page printed at about 22 s on both
   versions) — a hold
   far past anything measured on a real network. `restore()` clears every timer and takes
   the listeners off the page's window. **The Safari event order for a print
   WebKit put off was measured on 2026-10-23** (real Safari 26.6, AppleScript-
   driven, `research/print-safari/FINDINGS.md`): the late print sends
   `beforeprint` to the PAGE's window 32–36 ms after `print()` returns, the
   sheet appears, and `afterprint` comes on Cancel; the frame's own window
   gets neither event in any of 8 sheet runs. So the wait-for-`beforeprint`
   branch hears a postponed print, and with this change the forced fallback
   opened the sheet 3 of 3 times (0 of 3 on the old code) while the Paged.js
   path kept its timing (`print()` at +266/+275 ms against +272/+281 before).
   Firefox remains unmeasured.

**Fallback:** Paged.js missing or failing → the same frame printed by the
browser, corners where it prints margin boxes (Chrome, Edge), one count for
the whole document. Measured in Chrome: 3 pages, answers on a fresh page.
Since #499 the frame's `<html>` says which path ran
(`data-plantoir-print-path="paged"|"fallback"`, with the counts beside it)
and the console warns once, and the browser check FAILS if the fixture takes
the fallback. The fallback still prints everything, so it shows no sentence
to the reader: one telling Safari users their page numbers are missing would
be wrong in Chrome, which prints them (review S6 considered; REJECTED).

**Until #576 (v1.9.0) the fallback printed NOTHING in Safari** — "Preparing
to print…", then nothing, 3 of 3 forced runs in Safari 26.6, a small page as
much as a long one (`research/print-safari/FINDINGS.md`). It called `print()`
on the frame straight after `index.css` loaded, with the frame's faces still
loading and, over a real network, its pictures too (2 of 2 pending); WebKit
put the print off and step 6b's restore took the frame away. Chrome prints
whatever state the frame is in, which is why it went unseen. Since #576 the
fallback lays the frame out (which is what asks for its faces) and waits for
`fonts.ready` and every picture's `decode()` — again while a face is still
loading — inside the budget, and gives up with `couldNotPrepare`, printing
nothing, if they have not come by then. Russell's report (#576) came from
1.7.2, whose fallback was taken after an in-site page change (the relative
`index.css` href, #494, fixed in 1.8.0): the live page printed on the Paged.js
path in real Safari on 2026-10-23, directly and from the home page (2 of 2).
What still reaches the fallback is `paged.min.js` failing to load, or Paged.js
throwing on some content.

`browser-checks/print_fallback.mjs` (verify.sh 6h) drives it in headless
Chrome for Testing on the planted `Discussions/Print Fallback Fixture` (one
folder down, a table of contents, 16 code blocks, two pictures), with
`paged.min.js` answered 404 and the frame's `print()` replaced by a stand-in
that answers as a given browser does: (A) pictures held 1.5 s and faces 1 s —
at `print()` none pending and fonts "loaded"; (B) a print put off — the frame
still there at a late `beforeprint` on the page's window and put back after
`afterprint`; (C) a print that never comes — `couldNotPrepare` by the
budget; (D) pictures that never arrive — `couldNotPrepare`, no `print()`;
(E) a late `beforeprint` and no `afterprint` — put back quietly by the budget,
and the button prints again; (F) headless Chrome's own `print()` — put back
at once; (W) the PRINT LAYOUT never finishing (the stylesheet Paged.js
fetches never answered once Print is pressed) — `couldNotPrepare` by the
budget, no `print()`. W failed on #576's first version (b3c9820f9: still
"Preparing to print…" at 34 s) and passed on the fix, by copy-and-restore
in a scratch build of the ICS3U page (esbuild bundle spliced into a built
`postscript.js`). A to E each FAILED on the code before #576 (copy-and-restore of
`print.inline.ts`, 2026-10-23: at the old `print()` fonts were "loading" with
2 of 2 pictures pending under (A), and "loading" even with nothing held under
(C) — the Safari finding, reproduced in Chrome's state at the call; the frame
was gone at (B)'s and (E)'s `beforeprint`; (C) ended saying nothing and (D)
said "Preparing to print…" at 33 s); (F) is a guard and passed on both. The
five checks that replace the frame's `print()` to read the handout
(`print_handout`, `maths_offline`, `code_runner`, `quiz_check`, `task_boxes`)
send `beforeprint` then `afterprint` from their stand-ins, as a real print
does; without them the page would now wait out the budget after each and
then say `couldNotPrepare`.

REJECTED for #576: **a fixed delay before `print()`** — a guess at a race
(CLAUDE.md), and WebKit's own deferral already waits for exactly the right
moment if the frame is left alone; **polling the frame's `readyState`** — it
read "complete" at the call (the frame is written with `document.write`, so
its load finished long before its faces); **listening on the frame's window
only** — Safari never fires there; **restoring only on `afterprint`** —
headless Chrome never sends it, so every print would hold the button for the
whole budget (plan review); **separate limits per wait** (15 s for pictures,
15 s for the print) — chained limits add up to a minute of "Preparing to
print…", so there is one budget (plan review). **safaridriver as the WebKit
gate** — under automation WebKit skips printing altogether (below), so it
cannot see a print sheet; the sheet stays a manual check
(`research/print-safari/safari_print.sh`, which needs Safari's "Allow
JavaScript from Apple Events" and Accessibility access for the terminal).

### F4. ⌘P on a printable page

Questions only, no pagination (decision 7): answers hidden, question bodies
hidden, everything else open, sidebars hidden, titles cleaned for the print
and restored after. Since #499 in the handout's look (Latin Modern, no
callout boxes but the example's, code in its hairline box), and its page box
writes margins and NO `size`, so the browser's own dialog chooses portrait or
landscape in every browser — measured with Chrome's printer asked for
landscape: 792 × 612 now, 612 × 792 before (the page's `size: letter` won).
Not restructured: no numbered items or lettered parts, which the handout
builds from a copy. A dark page prints light, since #1261 on EVERY page
(`print.inline.ts` → `darkPageForPaper`), on white, also when the browser is told
to print backgrounds. Ruling 380: whatever the screen shows, the paper is the light
look.

**A print is not a change of the computer's look (#1261, #577).** On a computer in
dark mode a browser says `prefers-color-scheme` is light while it prints and dark
again afterwards: Safari before `afterprint`, Chrome and Edge after it. Quartz's
`darkmode.inline.ts` took both for the computer changing, so after a print a page
switched to light was dark, and dark was kept as the visitor's choice; and the first
word drew every diagram again IN the print. There Chrome and Edge measure words at
the screen's zoom and lay them out without it, so at 125% or 200% the words were cut
off ("Read the q"). `build_site._wire_print_theme` makes that script answer nothing between
`beforeprint` and `afterprint`, nor when the computer is as it was all along. So no
diagram is ever drawn again during a print. One first drawn in the middle of it, on a
slow line, is drawn light, and is drawn again for the dark page at `afterprint`. `window.print()` from a script showed none of
this in Edge: try the real keys, or headless Chrome's `Page.printToPDF` with
`--force-dark-mode --force-device-scale-factor=2`. Row `print theme`.

**A dark page has each diagram's light drawing ready (#1261, ruling 380).** A diagram
cannot be drawn again as a print begins: Mermaid works a little at a time, and its
words are measured wrongly then (above). So on a dark page
`build_site.patch_mermaid_two_looks` has each drawn twice as the page opens, by an
in-site link too, and when the look is changed: light first, moved beside the
diagram as `code.plantoir-diagram-for-paper`, then dark (`diagramLooks.ts`). Light first, so that a diagram to
be seen always has its paper ready. The print styles show the one and hide the
other; `display: none` keeps the spare one from the screen, a screen reader, the
Tab key and a search of the page, and the dark one from a PDF's tags. A light page draws once.

| | Light page | Dark page |
|---|---|---|
| 20 diagrams, drawn in | 234 ms | 333 ms |
| The same, processor slowed 6 times | 1785 ms | 2655 ms |
| One flowchart and the like, drawn in | 27 ms | 37 ms |

Headless Chrome on the Mac, the middle of five. Nothing more is downloaded.

- **The light colours** are read from the site's stylesheet (`lookColour`), so the
  page is not turned light for an instant to ask for them.
- **Each drawing has names of its own.** Mermaid names a drawing by the clock, and two
  drawn within a thousandth of a second had one name: one was put inside the other
  (seen on a dark page with 20). It counts now. And names within a drawing, an
  arrowhead's for one, are made its own (`ownNames`): a sequence diagram had taken a
  timeline's smaller ones, on a light page too. Its title and description for a
  screen reader (`aria-labelledby`, `aria-describedby`) are renamed with it.
- **One drawing after another, for the whole visit.** Mermaid has one setting of its
  colours. Followed while a page still drew, a link inside the site put dark drawings
  on the next page's paper: 20 of 20 in the row `diagrams by link`, 19 when the
  engine had not come yet. A page just left is not drawn.
- **Links** change colour over a moment, and Safari printed them in the dark page's:
  nothing changes slowly while `plantoir-printing-from-dark` is on.
- **No hyphens** in the kept drawing's labels, as in the diagram's: one broke at another
  place on paper.
- **Words keep their colour** (`print-color-adjust: exact`): a browser darkens light
  ones for white paper, and lost those on a box the teacher made dark.
- **Rejected:** inverting the dark drawing (colours far from the light page's, and no
  word is easier to read than it was), and words with a white edge: withdrawn by
  ruling 380.

Rows `print theme`, `diagrams on paper` (the paper from a dark page against a light
page's).

**Every kind of diagram can be read, light and dark (#1272).** Quartz gives Mermaid a
few colours and Mermaid works out the rest from the accents: dark words on dark shapes
in a timeline, a mind map, a Git graph, a journey, a Gantt chart. The build starts
Mermaid twice: first with Quartz's colours, to learn what Mermaid makes of them, then
with `everyKindsColours`. A shape keeps the colour Mermaid gave it when the page's words
are 5 to 1 from it, and otherwise becomes lighter or darker in the same hue until they
are 7 to 1. Nothing is changed for its looks alone.
What Mermaid makes of them is read from `getSiteConfig()`: `getConfig()` still holds the
last diagram's own theme line, and its colours went into every other diagram.
- **Two things that mean something different are never alike.** The first mend gave
  every kind a few tints of the accents, and a Gantt chart's task under way and a
  finished one were both grey. To do is an outline, finished is grey, critical is red
  with a red edge, and under way is the accent at full strength with black or white
  words (`finishDrawings`): the first accent, the second when the first is a red or a
  grey, or blue. A Git graph's branch is a line on the page before it is a box with a
  name, so it keeps its colour and the name on it changes. A chart's bars and line keep
  Mermaid's colours when those can be seen (on a dark page), or take the accent and an
  orange. In a course whose page is white Mermaid made most of a timeline's colours one
  grey; neighbours no longer are.
- **The patch behind a word on an arrow is solid**, as strong as Mermaid's two
  see-through layers of the highlight were: words on it were under 4.5 to 1 in some team
  colours, and a line ran through them in a state diagram.
- Two more causes: the site's own colour for `text`, `tspan` and `p` overrode the
  diagram's (`print.scss` gives it back; a C4 box's words in `finishDrawings`), and a box
  the teacher coloured without a colour for its words had the page's (black or white
  now, when the page's cannot be read).
- **Checked** by two rows on one of each kind, in both looks. `diagram words` reads a
  picture, with and without the ink of the words: hiding the words' elements hid the
  patch too, and passed the words on arrows. The picture has three dots a pixel
  (`DOTS_FOR_WORDS`): at one, a timeline's 7 px words have no dot that is all ink, and
  words 5.2 to 1 from their box measured 3.9. It reads a light page in Coastal Breeze too,
  where a timeline's boxes are only just light enough (5 to 1); the release check's
  course wears it, and verify.sh's does not. `diagram colours`
  (`lib/diagram_colours.mjs`) measures what is told apart by colour: the four states of
  a task, branches, bars and line are seen apart at a glance, and neighbours in a
  timeline, a mind map, a journey and a pie are not one colour.

**Safari limit, measured:** Safari lays a printed page out at the WINDOW's
width (`innerWidth` 1512 while printing from a 1512 px window) and shrinks it
onto the paper, so ⌘P in Safari prints the column at roughly half size — on
EVERY Quartz page, before #454 too. Scaling the page up by the window's width
was tried and REJECTED (it clipped both edges). The Print button is the path
that prints at full size in Safari. Also found, unchanged by #454: ⌘P of an
ordinary page in DARK mode in Safari printed eight blank pages (white text,
backgrounds dropped) — before and after. Since #1261 such a page prints light.

**The faces are fetched before a print asks for them (#577).** They were
declared with `font-display: block` in the page's own print sheet and first
fetched when the print styles came on. Under `block` a word has no ink until its
face is here, and a browser WINDOW prints without waiting, where a headless
browser waits: in Edge on Windows the first print was blank but for a formula.
A second print was no better off, because the sheet names paper: Chrome reads it
again as a print begins and drops every face declared in it. Now a page with the
Print menu fetches the six files once the screen has what it needs (next point)
(`print.inline.ts` → `addPaperFaces`) and adds each `FontFace` once its bytes are
here, so the faces outlive the change of styles. A print before they come is set
in the next family of each list (Georgia, Helvetica or Arial, Menlo): every word is
there, but lines are of other lengths, so a page may end at another word.
- **Not before the diagram engine:** asked for as the page was read, they shared a
  slow line with it, low priority or not, and at 1.6 Mbit/s the screen's diagram
  was drawn at 20.5 s where it had been 17.3 s. So a page opened by its address
  waits for its `load`. That event comes for the first page only: after a link
  inside the site (`nav`, in the same document) the faces wait for the `load` or
  `error` of the engine's own script tag, or for nothing when the engine is here
  already or the page has no diagram. The tag is there by then because the
  diagrams' inline module comes before `postscript.js` in every page, so its `nav`
  listener runs first.
- **Not by `document.fonts.load`:** Mermaid waits for `document.fonts.ready` before
  it draws, so it waited for paper's faces.
- **The price:** the six files, 631,940 bytes, once for each full load of a printable
  page, printed or not; the browser's cache answers the next.
- **A page that hands out its own PDF** declares them in its print sheet still, since
  the site may not carry them, now with `swap`. By the reading above the browser
  drops them at each print, so from a window ⌘P on such a page is expected in the
  next family every time, even where the site carries the files (not seen in a
  window). Its words are never blank, and it has a PDF to print.

The rendered rows `handout words` (by its address) and `handout words by link`
check when the files are asked for, hold them back and look for ink; the window's own print was looked at by hand on the PC.
The second also takes the diagram out of the Handout page as it is served, and
knows that page by `isThePage` (`browser-checks/lib/site_path.mjs`), whatever the
case of its address: on Netlify the site asks for it in lower case.

The words in a diagram's boxes are `<p>`s, so until #1252 the handout's
paragraph type reached them: 14.6 px Latin Modern in a box measured for 16 px
of the code font, left of its middle, in Chrome and WebKit, with the image's
fonts or any others. They now keep the type they were measured in. The rendered check's rows `handout diagram` (⌘P) and `print` (the
handout) measure them.

Quartz draws an `<hr>` under every article, above the footer. ⌘P on a printable
page took the footer and the folded answers away and left that line alone on the
sheet, where the answer had been; since #1253 it is hidden with them
(`.center > hr`; a line the teacher types is inside the article, and prints).

**The Curriculum connection is never printed (#498, v1.6.0, Russell
2026-10-09)** — not in the handout in any mode, not under ⌘P on a printable
page. It says which expectations a page addresses, for the teacher and the
coverage map; on a worksheet it is noise. The rule and its cases are
`printablePages.curriculumConnection`: a heading reading "Curriculum
connection(s)" in any capitals (closing colon allowed; one that merely
contains the words is the teacher's and prints), and everything after it to
the next heading of the same or a higher level — or to the page's footnotes,
which Quartz puts after the LAST section as a sibling (`section[data-footnotes]`)
and which must print: the first version left them off the PDF of a page
ending in a Curriculum connection (review finding, measured; the fixture now
carries a footnote and a second, final Curriculum connection). **The build emits no hook,
and none was added:** measured on the verify fixture, the skeleton
templates' `%%curriculum-start%%` markers are comments Quartz strips, and the
section arrives as a bare `<h2 id="curriculum-connection">` followed by its
siblings (an empty `<p>`, the transcluded expectation's `blockquote.transclude`,
a deeper heading) directly in the article. So `print.inline.ts` marks those
siblings `data-plantoir-curriculum` on load — printable pages only, by
`printRules.leftOffPaper` — ⌘P's stylesheet hides them and the handout
removes them before lifting answers, so no heading of it ever labels one.
REJECTED: a wrapper class added by `build_site.py` (it would change the HTML
of every page with the block, opted in or not, against the compatibility
promise above, for a section only printing needs to find); a pure-CSS sibling
selector on `#curriculum-connection` (the id gains a suffix when a page has
two, and CSS cannot stop at "the next heading of the same level" without
enumerating levels). Measured, Chrome for Testing 155: the verify fixture's
section is on screen, in none of the three handouts and not in the ⌘P PDF
(`pdftotext`: 0 lines of it, "Practice" after it still printed); the same
block on the page that did not opt in prints under ⌘P as before; the old code
printed it in both handouts and under ⌘P (`browser-checks/print_handout.mjs`,
verify.sh 6h, proven against the old build). Cost: `postscript.js` +1,068
bytes and `index.css` +59 against the figures above; no page that does not
opt in changes.

**Folded into a box, it is left off the same way (#1070, v2.0.0).** A page may
write the connection as `> [!INFO]- Curriculum connection` instead of the
heading (`curriculumRules.connectionForms`; both forms are read for good).
`leftOffPaper` takes a callout whose title passes the heading's own test,
folded or open and whatever its kind, and leaves off that callout alone: the
box says where the connection ends, so what follows prints. Measured with real
Quartz 4.5.0 and Chrome for Testing 155 on the example course, its 71
connections as they are and then all in boxes: the same 343 files, the
Curriculum Coverage page byte for byte the same, every page's links the same,
and a worksheet's three handouts and its ⌘P the same words. The one difference
is the rule for every folded callout: ⌘P on a page that is NOT printable prints
the box's title and not what is folded inside, where the heading form prints
the expectations.

**Listed in full with words after it, the connection ends at its mark (ruling
234.3).** The build puts an empty element after each `%%curriculum-end%%` on a
page that prints (`build_site.with_the_curriculum_end_shown`), and
`leftOffPaper` ends the connection there. `print_handout.mjs` prints the fixture
Printable Listed both ways and reads the PDFs: a sentence and a smaller heading
after one mark and a list straight under another are on paper, and no
expectation is. `verify.sh` then breaks a copy of that page four ways
(`browser-checks/lib/spoil_listed_connection.py`: either mark gone, the heading
not known, the handout refused), and each must fail for its own reason. Seen
2026-12-25 on a site built outside the image (Quartz 4.5.0, Node 22.6), in
Chrome for Testing 155, and the whole page once in Playwright's WebKit too.

### F5. Plantoir's own preview

A `WKWebView` inside the app shows no print dialog and opens no new windows
(review B1, measured). So when the page finds the app's `plantoirPrint`
message handler it says `printablePages.words.openingInBrowser` and posts
`{mode, paper, url}`; the app opens the page in the default browser with
`#plantoir-print=<mode>&paper=<paper>` (#499), and the page prints at once there. Measured in
Safari 26.6, light, real print sheet then Save as PDF: "All 3 Pages", the
diagram DRAWN (no source text — the first version printed it as text, B1),
the hash removed afterwards.
New-window links, the PDF link among them, open in the browser too. See 09.
**Windows depends on the check's exact shape (#496, #539).** WebView2 has no
`window.webkit`, so Windows' preview INJECTS exactly
`window.webkit.messageHandlers.plantoirPrint` (`PreviewBrowserHandoff.PrintShim`)
and forwards the message to the app. Keep `print.inline.ts`'s check and the
`{mode, paper, url}` message as they are: a renamed handler, a wider
`window.webkit` feature test or a Safari sniff breaks Print in Windows' preview
SILENTLY, and Windows' `PreviewBrowserHandoffTests.TheShimGivesThePageTheShapeItsPrintCodeLooksFor`
goes red — say so in that change's `windows` issue.

### F6. Figures (decision 13, for #485 E1)

An engine's figure is `<figure class="pl-figure pl-<engine>">` with an SVG
that has a `viewBox` (or an `<img>` with its own size) and a `<figcaption>`.
On paper it never splits, is scaled to the width — and since #499 to the
page's height too, `object-fit: contain`, the same cap as every picture and
Mermaid diagram — keeps its own resolution, and any dark-mode filter is removed. A browser-drawn engine registers in
`window.plantoirPrint.prepare`.

E1 conforms (v1.7.0): `pl-tikz` and `pl-functionplot`, with three additions
of its own that hold on EVERY page, not only printable ones — see G4.

### F7. Measured matrix (macOS 26.6, M4 Pro), the verify fixture

| Browser | With answers | Questions only | Answers only | ⌘P | Press → print |
|---|---|---|---|---|---|
| Safari 26.6 | 3 (2 + 1) | 2 | 1 | 2, small (F4) | 760 ms |
| Chrome for Testing 155.0.8059.39 | 3 (2 + 1) | 2 | 1 | 2, corners | 131–214 ms |
| Edge 155.0.4283.45 | 3 (2 + 1) | 2 | 1 | 2, corners | 124–212 ms |

Light and dark gave about the same page counts in every cell. Chrome and Edge were
driven by puppeteer-core 24.10.0 (handout: the frame's document as printed,
re-rendered by `page.pdf`; ⌘P: `page.pdf` with the page's `@page`). **Trap:**
Edge's first launch from a Homebrew cask waits on macOS's "downloaded from
the Internet" prompt, and until it is answered `requestAnimationFrame` never
fires, which made Paged.js hang and looked exactly like an Edge bug.
Not measured here: a site published to Netlify or Cloudflare (the files are
identical to the preview's). Windows, after #499's look (so not comparable
row for row with this table): `print_handout.mjs` OK in headless Edge 155 on
a native build, questions only 12 / answers only 1 / both 13 pages portrait,
14 / 2 / 16 landscape (#496, 2026-10-15; `12-windows-app.md` → "Printable
pages", which since 2026-10-15 also has the headed measurements: the
browser's print window after the hand-over, 1 sheet questions only).
These counts are from before #499's look; F8 has the counts after it.

### F8. On paper: the look of a handout, and nothing lost (#499, v1.6.0)

Russell's print of a real page, MVVM Review, on 2026-10-09 (Safari,
landscape chosen in its dialog): 18 pages of 792 × 612, every page clipped —
no footers or page numbers, 18 lines of code, three questions and two steps
of the instructions lost, every answer in a tinted box under a coloured icon,
code line numbers reading "1, 6, 1, 7". Decisions 26, 28, 29 and 30 and the
director's rulings 499-1 to 499-6 set the target: his LaTeX handouts
(`Get Ready for Linear Systems`, 11pt article, lmodern).

**What prints (contract: `questionItems`, `paper`, `footer`, `paperLook`,
`completeness`, `labels`, `modes.menu`).** Letter paper, 0.75 in margins and
0.9 in at the bottom; Latin Modern Roman 10.95 pt, the title in LM Sans bold
17.28 pt, section headings 12 pt, the page's `description` as a grey
subtitle; the number typed in a `### Question n` heading, "3.", in a 2.2 em
margin (ruling 342: Plantoir adds none, so a self-check quiz or a `question`
callout has one only straight under such a heading), an ordered list inside a question
lettered a), b), c) in 3, 2 or 1 columns by length (a formula's characters
count 1.5 — counted plainly, question 4's parts were squeezed into three
columns and wrapped); answers in a key headed "Title — Answers" with the
same numbers, parts gathered in columns; no box behind any text except an
`[!example]` (the peach tcolorbox) and fenced code (a 0.5 pt #999 hairline
box, no fill, its numbers counting on across a page break, the box drawn on
each piece — DECISIONS 30); header corners as decision 4; footer "Title ·
CODE" left and the page label right, centred in the bottom margin.

**Measured against the LaTeX** (Chrome for Testing 155, `pdftotext -bbox`,
`pdffonts`; the side-by-side is `scratchpad/499-side-by-side-linear.png` of
the session): left ink at 54.0 pt in both, right 556.8 against 558.0; word
widths "Get" 28.48 against 28.38 pt, "Evaluate" 47.09 against 46.91 (the
plan review's warning held: glyph HEIGHTS differ because Chrome embeds Type
3 and LaTeX Type 1C, so widths are what to compare); footer baseline 765.5
against 767.4 pt; faces LMRoman10-Regular/-Bold and LMSans10-Bold in both.
The visible differences left: no strand headings in our key, and the Name /
Date header (decision 4), which the LaTeX warm-up has not.

**MVVM Review, Chrome for Testing 155 (the scratch site: the real page, and
— since the review — its real RocketSim screenshot, 1368 × 2730, which
prints at its full resolution; the first counts below used a placeholder):**

| | Before (dev) | After |
|---|---|---|
| Questions only, portrait | 6 pages, 79 of 113 code lines missing, 2 pages 6,250 px over | 4 pages |
| Answers only, portrait | 7 pages | 3 pages |
| Both, portrait | 13 (6 + 7) | 7 (4 + 3) |
| Questions only / Answers only / Both, landscape | — (not offered; Safari clipped 18 pages) | 7 / 3 / 10 |

After, in all six, every one of the 14 question stems, 113 non-empty code
lines and 23 answer paragraphs of the source page is in `pdftotext`'s text
(a checker that ignores hyphenation, smart quotes and the page corners),
and every page has 0 px of overflow.

**After the implementation review (Opus):** the guard measured a displayed
formula's box, which is always the column's width, so a 59-term formula
(724 px box, 4,342 px of formula) printed to "+ a12" and was called complete.
The guard now reads the formula's scroll width, and before the layout each
over-wide formula is measured in the frame at the paper's width: set smaller
when it keeps at least 70% of its size (`paperLook.formulas`), otherwise
broken between its terms as KaTeX breaks one in a line of text — the
fixture's 59 terms print whole on five lines, its 11 terms at 80%; a single
unbreakable term 2,839 px too wide is refused (measured). Quartz's 75 px
minimum cell width made a nine-column timetable refuse on portrait: cells
now have none and break between words (`anywhere` printed "Scien / ce"),
and tables of eight columns or more print in 9 pt (`paperLook.tables`) — a
12-column timetable prints whole on both papers. Under ⌘P the code number
box was still Quartz's, so "100" printed as "10" over "0": the digit rule is
in the shared mixin now and the page writes the digits on load, and the
browser check reads ⌘P's numbers 1–110. Formulas print black, not the site's
grey-green, and Escape in the menu no longer hands focus to Search.

**How each fault was fixed, measured by turning the fix off alone:**
pictures had no height when Paged.js measured (natural sizes written, and
`content-visibility: visible` — the screen's box was 0 × 0 below the fold,
review B1, until #609 laid every picture out on screen too, M); code scrolled, and Paged.js 0.4.3 will not split a scrolling box
(`overflow: visible` on code, by class); a 3,134 px Mermaid diagram under
the same rule printed three pages of arrows and stopped the layout (review
B2 — diagrams keep their box and are capped with every picture at the
content height less 0.45 in); Quartz's code `<figure>` kept whole stranded
"Source Code" on its own page (exempted when the code splits, review S2);
`<section>` is tinted in Quartz (no backgrounds on paper, S3);
`.katex-display` clipped (S4); the number box `width: 1rem` broke "100" into
three lines (sized by digits, `nowrap`); the corners sat at the paper's edge
(S5: centred in the margins now, 0.37 in up).

**REJECTED, so they are not proposed again:**
- Orientation by `@media print and (orientation: …)` with both layouts made
  — Chrome picked the right set, Safari evaluated the WINDOW's orientation
  and printed the landscape set on portrait paper (measured in the plan).
- Dropping Paged.js so the dialog's orientation is honoured — Safari then
  prints no margin boxes: no page numbers, no blanks, no separate counts.
- Stripping every box, the worked examples included — the LaTeX handouts
  keep the peach example box (499-2); code keeps a box by DECISIONS 30.
- Computer Modern from KaTeX's CDN — no bytes, but the network at the moment
  of printing, and no sans or mono. Latin Modern comes from Debian's
  `fonts-lmodern` (not GUST's site: a font host that is down must never
  fail a teacher's first build), unmodified OTF; woff2 (283,148 against
  631,940 bytes) would change the files, which the GUST Font License asks be
  renamed when changed.
- Numbering an untitled `question` callout after the HIGHEST number so far —
  page order is what the reader sees. Since ruling 342 it has no number.
- Counting every question 1, 2, 3 in page order (ruling 325, never shipped) —
  paper then showed numbers other than the ones in the teacher's page.

**Safari, measured after the review (Safari 26.6, the scratch site, Safari driven
on the Mac with `print()` intercepted, then once with the real
print window):** the completeness check first REFUSED MVVM Review in Safari
on both papers while Chrome printed it — three shapes, each a WebKit
difference in how Paged.js's page-as-a-column measuring leaves things:
(1) a line of code Paged.js split before its words leaves an empty piece
whose box reaches into the column the layout throws away (the rest prints on
the next page) — such an EMPTY split piece (no words, no picture) is not a loss
and is not counted, while every other split piece is measured and what it
loses is lost (the first version of this fix skipped EVERY split piece, and
the fix review measured a 60-line formula and a 90-line table row printing
half-missing while the check said nothing was lost; the verify fixture's
"Printable Too Tall" page now has to be refused on both papers, proven
against that version, which printed it "5/5"); (2) a blank code line holds only a space, which Paged.js does not
break before, so it straddled the page's foot with its number cut off —
blank lines now hold a zero-width space and break like any other; (3)
WebKit honours `table { break-inside: avoid }` itself and moved a 40-row
table's first rows into the thrown-away column, a real loss — in the
handout tables may now split (⌘P keeps them whole). The check also counts an
UNSPLIT element cut off only if no unsplit copy of it sits whole on a page,
measures each piece rather than the union box, and allows a line 3 px of
hanging leading. Over-wide formulas are measured only after KaTeX's own
faces have loaded (`document.fonts.ready`): measured before, a 13-term
formula read 799 px for 896, was not shrunk enough and was refused.
After: all six prints of MVVM Review and of the verify fixture lay out every
piece in Safari (`scratchpad/i499/safari-sweep.txt`). **Safari does NOT take
its orientation from the page:** asked for landscape, its print window opened
on Portrait and showed the 11 in pages shrunk onto portrait sheets; choosing
Landscape there printed them right, footers included. A first version
said `printablePages.words.landscapeInDialog` beside the button while the
print window was open, but that window covers the page and the sentence was
never seen (fix review S2), so it shows in the Print MENU, under the papers,
while Landscape is chosen (review S6's fallback; Chrome and Edge follow the
page, and the sentence is conditional, so it is true there too).

**Not done / open:**
the answer key has no strand headings; a displayed formula taller than the
page, or one unbreakable term wider than it, cannot print (refused, with the
sentence). The Windows app's share (Course Settings → Printing, the
`settings saved` clause, the guidance for assistants, the preview pane's
hand-over to the browser) landed on 2026-10-15 under #496:
`12-windows-app.md` → "Printable pages", with its browser measurements
(headless, and on 2026-10-15 the pane and the hand-over on an unlocked
desktop: the fragment survives ShellExecute and Edge prints at once).

### F9. ⌘P on every other page (#501, v1.7.0)

Found in passing by #485 E1's implementer: ⌘P on a page that is NOT
printable lost words under the folder list. It predates #454 and E1 —
**Quartz ships no print rules**, so ⌘P laid out the screen's page:

- **Chrome and Edge** print letter paper with their default margins at 739 px
  wide, under Quartz's 800 px breakpoint, so the page printed in the PHONE
  layout. On a page loaded at desktop width the explorer is not `collapsed`,
  and its mobile rule makes `.explorer-content` an opaque panel (`absolute`,
  `z-index: 100`, `var(--light)`, `100dvh`) drawn OVER the article. On a long
  test page it covered paragraphs 03–13 across pages 1–2.
- **The covered words stayed in the PDF's text layer.** `pdftotext` found
  every one, which is why #454's "pdftotext identical" check could not see
  this. Two things do: the INK under a word, and the folder list read INTO
  the paragraphs (5 of 68 no longer matched whole).
- **Safari 26** lays out at the window's width (1512 px): the three-column
  desktop grid, so the left sidebar printed on page 1 and the column's RIGHT
  edge ran off the paper, visibly cut ("the class ta"). Not in the issue.

**The fix** is one block in `support/quartz/components/styles/print.scss`,
"⌘P on every other page", data in `contracts/shared-rules.json` →
`printablePages.everyOtherPage`:

```scss
@media print {
  html:not(.plantoir-printable):not(.plantoir-print-frame) {
    .page > #quartz-body > .sidebar { display: none !important; }
    .page > #quartz-body { display: block !important; }
    .page { max-width: 8.5in !important; margin: 0 !important; }
  }
}
```

- `:not(.plantoir-printable)`: a printable page's ⌘P (F4) is untouched by
  construction — 0 pixels differ, measured, though specificity alone gave
  that too.
- **`:not(.plantoir-print-frame)` is LOAD-BEARING.** The handout's frame has
  a `.page` and Paged.js applies `@media print`; without this, both landscape
  handouts were refused as `printablePages.words.incomplete`
  (`print_handout.mjs` FAILED). Proven again by the implementer: drop only
  that `:not()` and the check fails on landscape.
- 8.5 in never narrows Chrome's portrait page, and keeps Safari's column on
  the paper.

**Before → after** (planner's measurement, Chrome for Testing 155 headless at
a 1512 × 900 window, and Safari 26 by script — ⌘P, Save as PDF — macOS 26):

| | Chrome, light and dark | Safari, light and dark |
|---|---|---|
| A 62-paragraph plain page | 6 → 6 pages; words with no ink 346 → 0; sidebar text on paper → none | 4 → 4 pages; words past the edge 98 → 0; 62/62 sentinels |
| What This Site Can Do | 13 → 13; no ink 195 → 0 (dark 224 → 28, all labels of Mermaid drawn dark — out of scope) | 8 → 8; past the edge 29 → 0 |
| Printable Not Opted | 21 → 21; no ink 86 → 0; "Search" gone | 10 → 10; past the edge 14 → 0 |
| The plain page, landscape | 8 → 8; the tablet layout's sidebar gone | — |
| Printable pages, portrait and landscape | **0 pixels differ** at 72 dpi; text identical | **0 pixels differ** |
| Handout, 3 modes × 2 papers | `print_handout.mjs` OK; **0 pixels differ** | — |

The Safari column was re-taken by the implementer from the planner's saved
PDFs (`pdftotext -bbox` against the paper's width less 18 pt; `pdfinfo`; a
72-dpi pixel comparison) and holds, and measured again by script on the
implementer's run (Safari 26, a 1512 × 948 window opened for the purpose,
⌘P → PDF → Save as PDF): the 62-paragraph page, light and dark, 4 → 4 pages,
words past the edge 100 → 0, the sidebar's "Search" and "EXC2O S1" on paper →
gone, sentinels inked 61/62 → 62/62; Printable Fixture 12 → 12 pages, 0
pixels differ.

**Gated on every run** where Chrome for Testing is present (verify.sh 6h,
SKIPPED otherwise, with the handout check): section 5 plants "Plain Long
Page", 40 paragraphs each starting `plantoir-plain-para-NN`, under headings
and with list items, and `browser-checks/print_plain_page.mjs` loads it in a
1512 px window and prints it portrait and landscape with ⌘P's defaults (no
backgrounds). It asserts no line of any element `everyOtherPage.hidden` names
is on paper, every paragraph is whole in the text, the darkest pixel under
every sentinel (`pdftoppm -gray -r 100`, read as PGM by hand) is at most 200,
and no word is within 18 pt of the paper's edge. The 6h static check also
requires the block's minified text in `index.css`, built from
`everyOtherPage.scope` and `.hidden`. **Must-fail, proven by copy-and-restore
of `print.scss` through full verify.sh runs:** with the block taken out, both
6h checks FAILED — portrait, the sidebar's words on paper ("🔬 EXC2O S1",
"Search", "All Classes", …), 6 of 44 paragraphs not whole, 7 paragraphs with
no ink (page 2, 11–17); landscape, the sidebar's words — and with only
`:not(.plantoir-print-frame)` taken out, `print_handout.mjs` FAILED: Questions
only and Both on landscape were refused with `printablePages.words.incomplete`.

**Since #1251** the same block keeps a Mermaid diagram that fits on a sheet
whole (Safari 27.2 cut one through its last box; Chrome does not break a box
that can scroll), and prints none of what shows only under the pointer: a
diagram's and a code block's buttons, a heading's link to itself
(`everyOtherPage.controls` and `.diagrams`). The rendered check's row
`diagram paper` judges both, in Chrome and in Safari's engine, which writes no
PDF: the diagram is moved down past the end of a column instead of a sheet.

**REJECTED, all measured:** sidebars only (Safari kept the grid's tracks and
printed 7 pages in a quarter-width column); the block with no cap (Safari
clipped 50 words); a 7 in cap as on printable pages (Chrome clipped more of
the wide table and formulas); hiding only the folder panel (Safari still
clipped, and printed the folder list).

**Found, not fixed:** in Chrome, ⌘P on a page that is not printable clips
Quartz's horizontal scroll boxes — the wrapped code comment, the wide
formulas and the 12-column timetable of the verify fixture are missing from
the text both before and after the fix; a printable page's ⌘P and the
handout handle them (F8). Mermaid drawn dark prints near-white labels (28
words on What This Site Can Do).

**Windows inherits it free** — the block is in `support/quartz`, installed by
`build_site.py` on every build. It owed one measurement, taken on #496
(2026-10-15, headless Edge 155 by `print_plain_page.mjs` unchanged, Intel
i5-8365U, Windows 11 Pro 26200): Plain Long Page 4 pages portrait, 5
landscape, 40/40 sentinels inked, 0 past the edge, no sidebar on paper,
light and dark — the same result as Chrome here. Ctrl+P in the preview
pane (WebView2, 2026-10-15) printed *Similar Triangles Practice* on 2 sheets
with its corners; a headed Edge run of the checks themselves is not possible
(`Page.printToPDF` is headless only), and Chrome is not installed there. The measurement as asked was: ⌘P → Save as PDF in
Edge and Chrome on a long page that is not printable, portrait and landscape,
light and dark, because Windows' DPI and default margins can put the paper
width on the other side of 800 px.

---

## G. Diagrams and graphs (#485 E1, v1.7.0)

A ` ```tikz ` fence is drawn when the site is built and placed in the page as
an inline SVG; a ` ```functionplot ` fence is drawn in the reader's browser
from function-plot served by the site itself. The build half is
[05 → Diagrams and graphs](05-build-pipeline.md#diagrams-and-graphs-what-the-build-does-485-e1-v170);
the rules are `contracts/shared-rules.json` → `figureFences`.

### G1. The files (all in `support/quartz/`, installed every build)

- `plugins/transformers/figureRules.js` — plain JavaScript shared with the
  build's helper: `tidy`, `keyOf`, `altOf`, `parseFunctionPlot`,
  `texProblem`. An ES module, as Quartz is; esbuild bundles the `.js` import
  from TypeScript without complaint.
- `plugins/transformers/plantoirFigures.ts` — the transformer, wired by
  `build_site.wire_quartz_additions` straight AFTER `Plugin.Description()` in
  `quartz.config.ts` and exported from `plugins/transformers/index.ts`
  (both idempotent).
- `components/scripts/figures.inline.ts` and `components/styles/figures.scss`
  — carried by `PlantoirMetaLine` (the component every content page already
  has), so no layout edit was needed.

### G2. Two stages, and why the second comes after Description

The **markdown stage** turns the fence into
`<figure class="pl-figure pl-<engine>">` holding only a hidden figcaption
(the description a screen reader reads). The **html stage**, which runs after
Quartz's `Description`, then puts the drawing in. In that order the page's
summary — its search card and its social card — is made from the words and
the description, never from the drawing's lettering, which is hundreds of
single glyphs (`A B C 3 4 . 5`; seen in the spike, and checked in verify.sh).
No manifest means the stage does nothing at all, so a site without figures
is untouched. A failed figure is `pl-figure-failed` with the contract's
sentence (ruling E1-7: students see "This diagram couldn't be drawn." rather
than a gap); a graph keeps its own text, shown until it is drawn and kept if
it cannot be. A second copy of the same drawing on a page has its element ids
renamed (`-pl2`): node-tikzjax names ids after the drawing, and a first copy
folded away in a callout would otherwise take the second's clip paths with
it (review N5). The first drawing on a page links `static/tikz/fonts.css`
once; Paged.js keeps that link, and the faces are loaded in the handout's
frame when it prints (measured: cmmi10, cmr10, cmsy10 all `loaded`).

### G3. Colour, on screen (no filter)

Black and white in a drawing follow the theme, as obsidian-tikzjax's own
dark-mode setting does: CSS on the drawing's own attributes,
`[stroke="#000"]`/`black` → `currentColor` with `color: var(--dark)`, and
`#fff`/`white` → `var(--light)`, so a label box behind text takes the page's
background. **Labels need one more step:** Quartz's own `base.scss` gives
EVERY svg `<text>` `fill: var(--darkgray)`, which beats an SVG's `fill`
attribute — found by verify.sh's first run: a label drawn red came out grey,
and black lettering printed #4e4e4e. So the transformer writes each label's
own colour (worked out from its ancestors, as SVG inherits) as an inline
style, leaves black to `figures.scss` (`text { color: inherit; fill:
currentColor }`), and turns white into the page's background. A teacher's
own colours are kept; pure blue is dim on a dark page, exactly as in
Obsidian.
A graph's text, axes and grid take `--darkgray`, `--gray` and `--lightgray`.
**Rejected:** `filter: invert()` (it inverts the teacher's colours too, and
would have to be undone on paper).

### G4. Graphs, zoom, and print

- **Loaded only where needed.** On a page with a graph, the script loads
  `static/function-plot/function-plot.js` at once (`spa-preserve`, so a page
  change does not drop it) — eagerly, because ⌘P's `beforeprint` gives no
  time to wait — and draws each graph when a tenth of it is visible, at the
  figure's width and 0.62 of it in height, again after a resize. function-
  plot gives its drawing a size and no viewBox, so one is added after every
  draw. A page without a graph fetches nothing and adds no listener.
- **A page's own ids (#502, measured in Chrome for Testing).** A browser
  makes every element with an id a property of `window`, and function-plot
  1.25.4 reads two such names once, as its file runs, keeping what it found
  for the whole visit: `math` (its evaluator — a heading "Math", id
  `math`, became the evaluator and every graph said `graphCouldNotBeDrawn`)
  and `exports` (where it puts itself — a heading "Exports" left it nowhere
  and every graph said `graphNeedsPreview`). Because the engine is loaded
  once and kept across page changes, the FIRST page with a graph decided
  every graph for the rest of the visit: measured on a built site, a `# Math`
  page opened first failed there and on the next graph page Quartz's page
  change reached; the reverse order drew both. The script gives `window` an
  own property of each name, `undefined`, for the moment the file runs (only
  where `window` has none of its own) and deletes it on `load`/`error`, so the
  page's ids answer as before. `module` and `define` were measured too and
  break nothing on their own, so they are left alone. Rejected: handing
  function-plot its evaluator (it copies the one it found into a table that
  cannot be reached afterwards), renaming the ids at build (it would break
  every `[[Page#Math]]` link), and leaving the names hidden (the page's ids
  would stop answering for the visit). `figureFences.pageIds`;
  `browser-checks/graphs_draw.mjs` in verify.sh 6h's browser checks. plantoir.app's
  Visualizations page (`/visualizations/`, Interactive until v1.7.0's
  renaming) loads the same file its own way and avoids the trap by
  having no such id (`website/assets/interactive.js` says so).
- **Zoom (review B2, measured in Chrome for Testing).** function-plot
  attaches d3-zoom to the graph's surface even with `disableZoom: true`
  (that option only ignores the result), and while it is attached a scroll
  or a finger drag starting over a graph moves the graph instead of the
  page. Measured on the fixture: a 400 px wheel over a graph scrolled the
  page **0 px** without the fix and **400 px** with it; a 300 px touch drag
  (touch emulation, 820 × 1180) **0 px** without and **286 px** with — both
  proved by putting the old behaviour back in the built script and measuring
  again. So the script detaches the `.zoom` listeners (through d3's own
  `__on` list, so nothing re-adds them) when the teacher wrote
  `disableZoom: true` and on every touch screen (`(pointer: coarse)`); with a
  mouse or trackpad dragging still moves the graph, and the wheel zooms only
  with ⌘ or Ctrl held (Chrome and Edge also send a trackpad pinch that way;
Safari does not, and there a pinch zooms the page) — so a plain scroll
  always scrolls the page. That answers the review's open question about the
  desktop "map trap" by the safe default; Russell may prefer click-to-zoom.
  The Obsidian plugin keeps the trap; that is not Plantoir's to change.
- **Print (decision 13).** The handout awaits a function in
  `window.plantoirPrint.prepare` that draws every graph; ⌘P's
  `beforeprint` draws every graph at the teacher's bounds whatever was
  zoomed. `figures.scss` holds, on EVERY page: a `@media print` block that
  sets the figure's own colours light (`--light #fff … --dark #000`), so ⌘P
  from dark mode prints black on white with white label boxes (review B1 —
  #454's light flip covers printable pages only, and before this a figure
  printed near-white with black boxes); `break-inside: avoid`; and a cap of
  **8 in on portrait paper, 6 in on landscape**, with `width: auto` (review
  B3 — a 1,400 px figure split over four pages with the text after it printed
  twice). The cap sits inside `:where()`, with no specificity, because the
  handout has its own per-paper cap that must win: the first version's 8 in
  beat it and a landscape handout with a tall figure refused to print, and
  ⌘P in landscape split it (E1 implementation review B1). Measured after the
  fix, a 30 cm TikZ ladder in Chrome for Testing: the handout prints on both
  papers (854 px and 614 px tall, whole, 5 of 5 pieces), and ⌘P keeps all 29
  rungs on one page in portrait and landscape. What only a screen reader
  reads (`.pl-sr-only`) has no box on paper in any figure: hidden but still
  laid out, it counted as a piece cut off when the figure's foot came within
  about 14 px of a sheet's end, and the handout was refused (#1196). A GeoGebra
  sketch with no picture prints that description, so `geogebra.scss` shows it
  there and it is measured like any other piece. **Safari not measured**: it
  needs "Allow remote automation", which only `safaridriver --enable` (an
  administrator's password) and a restart of the running Safari turn on. Measured: the handout of a
  printable fixture with 11 figures, from dark mode, in all three modes and
  both papers: every piece laid out (29 of 29), none split, lettering
  rgb(0, 0, 0), the 530 px tree whole. (Even with remote automation on, it
  would not show a PRINT: under safaridriver `print()` returns in 0 ms with no
  event and no sheet, Safari 26.6, measured for #576 —
  `research/print-safari/FINDINGS.md`. Reading what the page holds at the
  moment it calls `print()` still works, which is what the rendered check's
  print row does in WebKit (R); its stand-in sends the print events, as the
  Chrome checks' do.)

**Found in passing, not E1's, and fixed in the same release:** Quartz's own ⌘P on a page that is NOT
printable used to overlay the sidebar's folder list on page 2 of the paper and
lose what was under it — measured on `Style/What This Site Can Do` with no
figure at all, so it predated E1. #501 (v1.7.0) fixes it with one print-only
block in the shared stylesheet; see the #501 section of F for what it does and
what it leaves pixel-identical.

### G5. What every site carries, figures or not

The figures' styles and script are bundled into every site's `index.css`
and `postscript.js`, like #454's print code: every rule is under
`.pl-figure` and the script returns at once on a page without a graph, so
no page that has no figure changes — its HTML is byte-identical, which
verify.sh checks (a page built with figures elsewhere in the site against
the same page once they are gone). The site-wide bundle grows by the
script's and the styles' size; a site without figures carries neither
`static/function-plot` nor `static/tikz`.

### G6. Teacher note: "Graphs and diagrams"

Write ` ```functionplot ` for a graph students can explore and ` ```tikz `
for a precise diagram; preview, and anything that cannot be drawn is named
with its page and line. In Obsidian, a fence shows as a picture only with
its add-on installed and switched on in that course: **TikZJax** for
` ```tikz `, and **Functionplot** 1.2.1 for ` ```functionplot ` — which is no
longer in Obsidian's plugin directory (review S1, checked 2026-10-09 against
`community-plugins.json` and the removed list), so it cannot be installed
from Obsidian itself. Without them the fence shows as its text; the site
draws it either way. **On the Mac, Plantoir carries both and offers to add
them** when a course with figures is opened in Obsidian from Plantoir (#495,
09 → "Obsidian's add-ons for diagrams and graphs (#495)"); Obsidian then asks
once per course whether the teacher trusts its author — "Trust author and
enable plugins". On Windows, until its issue lands, TikZJax comes from
Obsidian's directory and functionplot fences stay text in Obsidian. If
Obsidian updates TikZJax past 0.5.2, a diagram may draw differently there
from the site, whose engine is 0.5.2's (`obsidianAddOnsForFigures.knownLimits`).
The skill `plantoir-math-graphs` (support/agent_guidance) carries the whole
syntax for an assistant.

**What the site's engine cannot draw, measured (#715, 2026-10-31,
node-tikzjax 1.0.5 as the build drives it).** Four pgfplots figures on
Russell's MPM2D pages had silently failed for some time. `groupplots` is not
carried (TeX cannot find `pgflibrarypgfplots.groupplots.code.tex`). A dot
written `\fill (axis cs:1,1) circle (2pt);` - a radius in PARENTHESES inside
an `axis`, with or without `axis cs:` - fails (`Argument of \pgfmathfloatparse@@
has an extra }`, reported at the `\end{axis}` line), while
`circle[radius=2pt]` and `\addplot[only marks]` draw, and `circle (2pt)`
outside an axis draws; the issue's "`\fill … circle`" was broader than the
fault. Those three are `figureFences.texErrors` cases, run against the real
engine by `scripts/check_figure_rules_against_the_site.py` in `verify.sh`.
`\textdegree`, `\$` and `\textdollar` in a pgfplots label END the engine
("Could not find font tcrm1000"), and in plain TikZ the drawing fails on
the same font. Until #718 the build reported the first as `tookTooLong`,
uncached and retried every build, and the second as TeX saying nothing;
since #718 it names the problem in both (`fontMissing`), and #718's `figureFences.knownLimits` entry lists the nine
text symbols measured. `$^{\circ}$` and `\char36` draw, and
`plantoir-math-graphs` sections 3 and 8 tell an assistant to write those.

**Rejected** (with the reasons in 05 and 02): TikZJax in the browser;
`<img>` SVGs; every Computer Modern face on every site (140 faces, 20–33 KB
each — a site carries only the ones its drawings name, ~30 KB a face);
carrying function-plot in every site; a CDN.

## H. The sidebar's page marker (#515, v1.7.2)

**What it does.** Inside an OPEN folder of "Navigate this site", every page
row starts with a small dot, and a title that wraps hangs: its second line
starts under its first letter, not under the dot. Before it, a long title
that wrapped ("Solving Linear Systems Graph-ically", on MPM2D) read as two
pages, because nothing marked where one page ended and the next began.
Folder rows keep their chevron and get no dot, at any depth; pages at the
TOP level of the sidebar get none (they sit among folder rows, next to
chevrons, not among other pages); a folder with no chevron gets none; the
dot does not change colour on the current page or on hover (Russell's
rulings 1-4 and 8, 2026-10-16).

**Where it lives: one stylesheet, no markup.**
`support/quartz/components/styles/sidebarPageMarker.scss`, imported by
`components/PlantoirMetaLine.tsx` and added to its `concatenateResources`
beside `figures.scss`, the same ride figures took (G1), so there is no layout
edit and no third wiring edit. Quartz writes ONE `index.css` for every page,
so the rule reaches content, folder and tag pages alike; it depends on
`wire_quartz_additions` having wired `PlantoirMetaLine` into the layout (F1),
and if that wiring ever failed, print and the dot would go together. The file
is NOT called `explorer.scss`: `install_quartz_additions` copies
`support/quartz` over Quartz by path, so that name would replace Quartz's own
explorer styles in every section (the shared test asserts no such file).

**The selector, and why it is exactly a page row.**
`.explorer .explorer-content .folder-outer > ul > li:has(> a)`. The sidebar's
rows are built in the browser from `<template>`s (A2): a page row is
`<li><a>`, and a folder row is `<li><div class="folder-container">…`, whose
link (when `folderClickBehavior: "link"` gives it one) is two levels down,
never a direct child, chevron or not. A folder's `index.md` becomes the
folder's own data, not a child row. `.folder-outer > ul` keeps it to the
inside of a folder. The rule sets `position: relative` and
`padding-left: .8em` on the row, so every line of the title starts .8em in,
and draws the dot as an absolutely positioned `::before` in that padding:
`left: 0`, .32em round, `top: calc(.5lh - .16em)` — half the row's OWN line
height less half the dot, so it is level with the first line whatever the
scheme's font and line height (`top: .5em` first, for a browser without `lh`;
Safari 16.4+ and Chrome 109+ have it, within macOS 15 and WebView2). Under
`forced-colors: active` the dot is `CanvasText`.

**It wins by specificity, so do not shorten it.** Plantoir's CSS comes BEFORE
the explorer's in `index.css` (component CSS follows the layout's order, and
`beforeBody`, where PlantoirMetaLine sits, precedes `left`; measured: print at
offset 3,180, figures at 3,948, the stock `.explorer-content ul{` at 30,277),
so the rule beats Quartz's only by being more specific. No stock rule sets
`padding-left` or `position` on a sidebar `li` today; a Quartz upgrade that
adds one has to be checked against this.

**What it leaves unchanged.** Nothing styles the link: its colour (`--dark`
at .75) stays Quartz's own rule, the current page's and hover are section V's
(#1195), and because the dot is on the ROW it does not follow
them. Every page's HTML is unchanged by construction — the change is a
stylesheet and no `.tsx` render changed, and Quartz links `index.css` by a
fixed name — and `postscript.js` gains nothing (no script). The sidebar is
`display: none` on paper (print.scss's printable and every-other-page blocks;
the handout frame clones the article only), so print is untouched.
**Measured** in the verify build (EXC2O section 1): the rule's minified text
is **454 bytes** of `index.css` (57,824 bytes in all), ahead of the stock
`.explorer-content ul{` (92 for the row, 215 for its `::before`, 147 for the forced-colours block, from offset 23,010; the stock rule is at 30,731). (The first, inline-dot form measured
473 bytes: dev's 57,370 → 57,843.) **HTML, measured by the implementation
review:** the branch's final verify build (plants removed) against the
scheduled deploy's EXC2O build of the same day (a different image and base
URL, so not a clean dev-vs-branch pair): across 299 pages `<head>` identical
once URLs and og/twitter/rss metas are set aside, `<body>` identical once the
random list id and dates are, but for 5 pages (`Curriculum/index`,
`tags/index`, `tags/A1`, `strand-a`, `strand-b`) that differ only by
same-date list order, Quartz's known variance. verify.sh's 6h check also
holds the row templates to `<li><a>` and `<li><div class="folder-container">`.

**Contrast, measured.** The target is WCAG 2.2 SC 1.4.11, non-text contrast,
**at least 3:1** against the sidebar's `--light`. The dot's effective colour
is `--dark` at .75 blended over `--light` (the title's own tone, ruling 1).
Over all 43 schemes in `support/colour_schemes.json`
(`scripts/test_sidebar_page_marker.py`, which prints these): **light at least
5.45:1** (vintage-sepia; standard 6.09), **dark at least 8.37:1**
(lakefield-college-school; standard 8.90), none of 86 under 3:1. Off the BUILT
verify fixture in Chrome for Testing (EXC2O section 1 is forest-moss): **light
5.63:1, dark 9.45:1**, the sidebar's own computed background, the
dot's computed colour and opacity. The alternatives, same method:

| Dot colour | Light min | Dark min | Under 3:1 |
|---|---|---|---|
| **`--dark` at .75 (chosen)** | **5.45** | **8.37** | **0 / 86** |
| `--darkgray` at .75 | 3.49 (desert-sandstone) | 7.30 | 0 / 86 |
| `--darkgray` at .5 | 2.16 | 3.90 | 43 light: REJECTED |
| `--gray` | 1.72 | 2.52 | 47: REJECTED |
| `--secondary` / `--tertiary` | 1.74 / 1.46 | 1.06 / 2.59 | 6-17 schemes (`--secondary` measured before #1195, section V): REJECTED, and they already mean "link" and "here" |

**Why the dot is out of the line (the first implementation's limit, gone).**
The first implementation drew the dot as an inline-block `::before` with a
`text-indent: -.8em` hang. An inline-block is an atomic inline with a
line-break opportunity after it, so a title whose FIRST WORD is wider than the
sidebar less .8em left the dot alone on line one (implementation review,
measured with "Electroencephalographicallycounterrevolutionarily debate": a
four-line row, the link starting on line two). The absolute dot is not in the
line at all, so nothing can strand it; verify.sh plants that title, and the
check holds every row's dot level with its own title's first line.

**Gated, in two places.**

- `scripts/test_sidebar_page_marker.py` (verify.sh step 0; Windows'
  `PythonToolchainTests` discovers it): reads the `background-color: var(--…)`
  and `opacity` of the `::before` rule from the stylesheet and holds the blend
  to 3:1 in every scheme and mode; asserts no rule's SUBJECT (the selector's
  last compound, `:has()` arguments removed) is a link, `:hover` or `.active`,
  so `li:has(> a)` passes and `li > a` would not; asserts PlantoirMetaLine
  imports the file AND hands it to `concatenateResources`; asserts there is no
  `support/quartz/components/styles/explorer.scss`.
- `browser-checks/sidebar_page_marker.mjs` (verify.sh 6h, beside the print and
  graph checks, Chrome for Testing at 1512 × 900): verify.sh plants
  `Discussions/Marker Fixture Long.md` (a title that wraps to three lines) and
  `Discussions/Tasks/` (its own `index.md` and one page). The folder is
  called Tasks because the sidebar gives a chevron to a folder whose NAME is
  in `expandable`, at any depth, and Tasks already is; the check finds it by
  its path, Discussions then Tasks, never by the name alone. **Adding a new
  name to `expandable` was the first implementation and verify.sh caught it:**
  `Explorer.tsx` writes that list into every page's `data-expandable`, so it
  changed every page's HTML for the build with the plants, and 6c's #485
  check (Help Sessions byte for byte against the build after the plants are
  gone) failed. The check opens both folders with a click on the
  chevron — only if not already open, since Quartz saves the sidebar's state
  in `localStorage` across loads — and waits by polling for the list's height
  to settle. Then, in order: every page row in both folders has a drawn
  `::before` box (from CDP `DOM.describeNode` and `DOM.getBoxModel`, the
  browser's own layout); no folder row at any depth and no top-level page has
  one, and the folders kept their chevrons; the long title has at least two
  lines, line two starts at line one's left (±0.5 px) and at the row's content
  edge, and the dot is left of line one and level with it; on EVERY page row
(the too-wide first word included) the dot's middle is inside the title's
first line and left of it; the current page's
  link is `--pl-current-page` at 1 on its band, a hovered link (CDP mouse move,
  read until two reads agree, since Quartz eases colour over .2 s) is
  `--pl-pointed-at` at 1, each at least 4.5:1 (section V), and the
  dot is the same on the current, hovered and a plain row; contrast as above.
  All again in dark mode (emulated, reloaded, `saved-theme` asserted), on the
  folder's own folder page (`Discussions/index.html`). On those two dark loads
  the footer's words, and on the folder page a date in the list of pages, are
  read as they are seen, opacity counted, and must be no fainter than
  `darkgray` at .7 and .6, as Quartz draws them (section V, ruling 255.2; .1
  is allowed for rounding). Then under emulated
  forced colours, where every dot must be at least 3:1 against its row (a
  drawn box is not enough: Chrome forces a background to Canvas and keeps its
  alpha, so without the `CanvasText` block the dot is still "there", Canvas on
  Canvas, 1:1). The fixture's `Discussions/Tasks` is planted only if the course
  has none, with a marker file, and removed only while the marker is in it.
  A static 6h check also finds the minified selector in `index.css`.
- **Must-fail, each failing for its OWN reason** (copy-and-restore, on a copy
  of a built EXC2O site served over HTTP with the fixture rows added to its
  `contentIndex.json` and the rule placed before the explorer's, as the build
  places it): no rule → `page rows carry no marker` for all seven rows, first;
  the selector widened to `.folder-outer>ul>li` → `folder row carries a
  marker: "Tasks"`; the padding cut to .2em → `the dot (to 62.9 px) is not
  left of the title (from 61.0 px)`; opacity .3 → `the dot is 1.78:1 … under
  3:1`; the forced-colours block deleted → `forced colours: 6 of 6 page rows
  have no dot that can be seen (lowest 1.00:1 …)` (with it: 10.41:1); the
  first implementation's inline dot → `the dot of
  "Electroencephalographicallycounterrevolutionarily debate" (middle 413.3 px)
  is not beside its first line (428.2-446.2 px …)`. The restore guard: an
  unmarked `Discussions/Tasks` with a teacher's `index.md` survives the restore
  block; a marked one is removed. The Python test: opacity .3
  fails the contrast test (every scheme listed), a `> a:hover` rule fails the
  link test, and the import left out of `concatenateResources` fails the
  carrier test.

**Reading a sidebar that is still arriving, and still moving (#616, #601,
2026-10-22).** Two races in the browser check, both the check's and neither
the page's:

- **The wait.** `open()` waited for any `.explorer-ul > li`, and Quartz's
  `OverflowList` writes one static row, `li.overflow-end`, into every page's
  HTML, so the wait was over at DOMContentLoaded, before the explorer had
  drawn anything; with a slow `contentIndex.json` the check failed with
  `the folder "Tasks" is not in the sidebar` (#616). It now waits for a row
  that is not `.overflow-end`. That is enough because `setupExplorer` builds
  the whole tree into one fragment and inserts it in ONE call, so no partial
  sidebar can be seen. An empty sidebar still fails, with the "did not load"
  sentence. Rejected: waiting for the planted folder's row (it would turn a
  real "the folder is not in the sidebar" into a vague "did not load"), and
  any sleep.
- **The pairing.** Until #611 (section O), on a full load with no saved
  `explorerScrollTop`, `explorer.inline.ts` smooth-scrolled the current page's
  row into view, which moved the WINDOW on a long page (`scrollY` 0 to 476 px
  over about 360 ms, the row moving 1 to 41 px a frame, sampled per frame,
  light and dark alike) and slid a CLOSED folder's hidden list (157 px on a
  one-line page). #601's "0.8 px" miss was one frame of that move, not font
  metrics: a still dot's middle sits 9.79 px below its line's top, and #601's
  sat 18.8 px below, 9.0 px off, so the line's bottom edge only happened to be
  0.8 px away. verify.sh's fixture pages are one line long, so the window
  could not move there; O2 says why the folder's list sliding as the check
  opened it is the likelier source. So every geometry reading (the long
  title's lines, content edge and dot; each page row's first line and dot)
  now comes from `readInOneFrame`: the row's lines, the dot's box from CDP,
  the lines again, kept only when the two line readings are identical and
  the dot is drawn; 20 tries, 100 ms apart, then a failure that says why.
  **What it proves:** the line and the dot were read within one frame,
  because the line is read on both sides of the dot and that move only ever
  went one way. It did not prove the sidebar had stopped, and did not need
  to: 537 paired reads taken MID-scroll all gave the same 9.79 px offset as
  a still sidebar (re-run on #616: 102 light and 410 dark mid-scroll pairs,
  every one 9.79 px). Since #611 that scroll is gone; the pairing stays,
  because a folder still opens with a .3 s transition that moves the rows
  below it.
  **A wait-for-the-scroll-to-end gate was REJECTED for that reason**: it
  proves nothing the pairing does not, and it cannot defend against a move
  after the gate. The first fix (76e552476) paired only the every-row loop,
  kept the step-1 box when a re-read came back empty, and left the
  long-title block judging that step-1 box against lines read later; all
  three are gone. Also rejected: the dot from `getComputedStyle(row,
  "::before").top` (a derived box in place of the browser's own layout,
  which #515's review chose), `scroll-behavior: auto` injected into the page
  (changes the page under test), and a wider tolerance (`TOLERANCE` is not in
  the vertical test, and widening it would hide a real one-line drift).
- **Must-fail** (copy-and-restore, on the EXC2O copy above, served with
  `contentIndex.json` delayed): at 600 ms the old check failed 3 of 3 with
  `the folder "Tasks" is not in the sidebar`, the new one passed 3 of 3
  (`OK: light 5.63:1, dark 9.45:1, forced colours 10.41:1`, the same at
  0 ms). A 9 px instant move of the sidebar's list injected at the start of
  the geometry step: the old check failed 3 of 3 at 0 ms with `the dot's
  middle (693.9 px) is not beside the title's first line (675.1-693.1 px)`
  (at 600 ms it fails earlier, on the folder sentence); the new one passed
  3 of 3 at 0 ms and at 600 ms; a dot really moved 14 px still
  fails the new one. The injection is not shipped: a test hook in a gate is a
  second code path.

**On Windows** (#546, 2026-10-16): the same check, unchanged, against a
native build gave the same `OK: light 5.63:1, dark 9.45:1, forced colours
10.41:1`; the dot was looked at in the app's preview pane, light and dark,
and under a REAL High Contrast Black theme in Edge and in the pane
(`forced-colors` true, the dot CanvasText, 9.64:1 against that theme's
Canvas) — `12-windows-app.md` → "The sidebar's page dot on Windows".

**Tuned by eye** in Chrome for Testing, light and dark, at 1512 × 900 and at
phone width (390 × 844, the explorer opened from its button): `.8em` hang and
`.32em` dot kept. The hang is compact on purpose (ruling 4): a hang as wide as
a folder's chevron (17 px) would line page titles up with sibling folder
titles, and make more titles wrap, which is the problem being fixed.

**REJECTED, so they are not proposed again.**

- `list-style: disc` / `::marker`: the hang comes free, but the gap and the
  marker's size are the browser's own and differ between Chrome, Safari and
  Edge; `::marker` takes no opacity and no size short of `font-size`; and it
  lands against the folder's border line, inside `.folder-outer > ul`'s .8rem.
- An inline-block `::before` with a `text-indent` hang (the first
  implementation): it strands on a too-wide first word, above. The planner had
  rejected the absolute dot as drifting with the line height; `top:
  calc(.5lh - .16em)` follows the row's own line height, so it does not.
- The "•" glyph: its size and height change with the scheme's font (43
  schemes, several faces). The drawn dot is the same everywhere.
- A class on page rows from `patches/explorer.inline.ts`, or the styles in
  `patches/Explorer.tsx`: a layer-A change and a change to every site's
  `postscript.js`, for nothing the selector cannot already tell apart.
- Appending to `custom.scss`/`base.scss`: marker appends freeze (C2; F1
  rejected it too).
- A new component or a layout edit: a third regex edit, nothing gained.
- `--gray`, `--darkgray` at .5, `--secondary`, `--tertiary`: the table above.
- A contract key (`shared-rules.json`, as #501 did for ⌘P): the CSS is in
  shared `support/quartz`, so both apps carry the same bytes, and the shared
  test holds the contrast rule; a key would copy the stylesheet's values into
  a second place (ruling 6). No trail line either: nothing the app does
  changes (ruling 7).

**Screenshots.** Every plantoir.app shot that shows a class site's sidebar
(`hero`, `preview`, `site-eng2d`, `print-page`, `site-mcv4u`,
`site-sch3u-chemistry`, `site-sch3u`, `coverage`, `search`, `colour-schemes`,
`light-and-dark`, `both-curricula`, `site-phone`, and their `-windows` pairs)
has every folder CLOSED, and the dot appears only inside an open one, so none
is expected to change by a pixel; the cut spot-checks them rather than
retaking (ruling 5).

## I. Runnable code (#455, v1.8.0)

A page whose settings say `codeRunner: true` turns each ` ```python run `
block into a small program students edit and run in their own browser, with
nothing installed: an editor, an input box when the program reads input,
**Run**, **Stop** and **Reset**, a status line and the output, and their edits
kept in the browser. The rules are data in
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`codeRunnerBlocks` and [`file-formats.json`](../contracts/file-formats.json) →
`pageOptIns`; the build's half is
[05 → Runnable code](05-build-pipeline.md#runnable-code-what-the-build-does-455-v180),
the engine's layer [02](02-docker-image.md#optvendorpyodide-455-v180-and-katexs-pin-494).

**Compatibility.** A page that does not opt in, and every block that is not
runnable, comes out exactly as before: the transformer acts only on a page
whose frontmatter is the boolean `true`, and wraps only runnable blocks.
verify.sh 6j checks a page with every contract fence that does NOT opt in
has no runner markup and its code blocks come out byte for byte as the same
code in plain ` ```python ` fences (the word `run` changes nothing the
highlighter does). The page's script and styles are in every site's shared
`postscript.js` and `index.css` (every rule under `.plantoir-runner`, B2;
the script returns at once without a wrapper), so those two files grow on
every site — I8 has the numbers.

### I1. The files (all installed every build)

| File | What it does |
|---|---|
| `support/quartz/plugins/transformers/codeRunnerRule.ts` | The rules, with nothing of Quartz's: the language table (`LANGUAGES`, the literal mirror of `codeRunnerBlocks.languages`), `runnerFor` (the fence rule), `runnerId`, `findRunners` (document order, per-language numbering, and the nested-container skip below), the `{language}` filler and FNV-1a. `check_runner_rules_against_the_site.py` bundles it with Quartz's own parser and runs every case in Node. |
| `support/quartz/plugins/transformers/codeRunner.ts` | `CodeRunnerFences`, wired straight BEFORE `Plugin.SyntaxHighlighting(` in `quartz.config.ts`: on a `codeRunner: true` page it wraps each runnable block, at the MARKDOWN stage, in `<div class="plantoir-runner" data-runner-id data-runner-flags data-runner-language data-runner-runtime data-runner-engine data-original>`. A wrapper rather than attributes because rehype-pretty-code 0.14 drops every property on `<pre>` and `<code>` (measured 2026-10-09); the wrapper survives at the top level, in lists, in quotes and in folded callouts, and the block inside is highlighted exactly as before (the meta is left alone). `data-original` is mdast's `value`, the teacher's code exactly. Reads `quartz/plantoir_code_runner.json` with `fs` (mtime-cached) for the engines the site carries (I6). Since #653 its `markdownPlugins()` returns a SECOND plugin, on every page: a ```text wrap block wrapped in `div.plantoir-text-wrap` (section P). |
| `support/quartz/components/CodeRunner.tsx` | Renders NOTHING. Placed at the head of `sharedPageComponents.afterBody` (Quartz renders `page-footer` on every page whatever it holds, so no page's HTML changes), it carries the script and styles into the site's one `postscript.js` and `index.css`. |
| `support/quartz/components/scripts/codeRunner.inline.ts` | Everything in the browser (I2–I5). Imports `quartz/plantoir_code_runner.json` (words and limits; bundled by esbuild, as the patched explorer imports `course_config.json`). |
| `support/quartz/components/scripts/codeRunnerColour.ts` | The editor's colours (#585, I12): the Python and Swift tokenizers, each line's start state, and `reusePlan` (which original line a current line may show Shiki's spans for). No DOM, no imports; the check bundles it beside the image's Shiki. |
| `support/quartz/components/styles/codeRunner.scss` | Every rule under `.plantoir-runner`; the editor's font is the site's code font at `max(16px, …)`; touch targets 44 px; the editor's frame, coloured copy, gutter and the colour categories' classes (I12). |
| `support/quartz/components/styles/codeLines.scss` | `@use`d by `codeRunner.scss`, and the one stylesheet here NOT under `.plantoir-runner`: every code block's line-number gutter and hairline, and no ligatures in code, on every page of every site (#585, I12, C2-28); since #653 also the screen-only look of a ```text wrap block (section P, C2-32). |
| `support/gated/pyodide/plantoir-worker.js` | The thread a page's Python runs in, laid over `VENDOR_DIR/pyodide` by the gate, so it reaches a site only beside the engine it starts (I3). |

### I2. The block on the page

Built on Quartz's `nav` event, for every `.plantoir-runner` without
`data-built` (elements, never one looked up by id: an embedded page brings
its blocks with their ids, N1). In this order (Q3): the editor (or, for
`readonly`, the highlighted code as it is); the input box, shown when the
block has the `stdin` flag or its CURRENT code matches the row's
`inputPattern` (`\binput\s*\(`), filled before Run, one line per `input()`,
never stored; Run, Stop, Reset (Reset only when editable); a status line
(`role="status" aria-live="polite"`); the output (`<pre aria-label>`,
stderr in `span.plantoir-runner-err`). The highlighted copy is put away by a
CLASS (`.plantoir-runner-original`), never `hidden` or an inline style, so
the print rules can bring it back (N2). Popovers, a page without script and
a page opened from a feed show the highlighted code alone.

**The editor** is a `<textarea>` in the site's code font, at least 16 px
(iPadOS zooms the page on focus below 16 px), spellcheck, autocapitalise,
autocorrect and autocomplete off, `wrap=off` - since #585 inside a FRAME
(`div.plantoir-runner-frame`): a gutter of line numbers, then a cell in which
a coloured copy of the code sits UNDER the textarea, whose own text is
transparent and whose caret is not, so the student types in a plain textarea
and sees the site's syntax colours (I12 has the shape, the rules and the
measurements). The frame owns the border, the corner and the focus ring
(`:focus-within`). A `readonly` block, and every Swift block, keeps its
highlighted copy, whose lines Quartz numbers like any static block's. It
grows with its code up to 24 lines, then scrolls; growing (and the editor replacing the shorter
highlighted copy) lifts an OPEN ancestor callout's inline `max-height`,
which Quartz's `callout.inline.ts` fixed when the callout opened and would
otherwise clip it (2026-10-09 finding D). Tab inserts four spaces or indents
every selected line, Shift-Tab takes up to four off; Escape then Tab leaves
the editor (the keyboard-trap rule); nothing while an input method is
composing; Enter is never intercepted. Cmd/Ctrl-Enter runs (from the editor
or the input box). Edits go through `execCommand("insertText")` so they can
be undone, with `setRangeText` where a browser refuses.

### I3. The thread, the harness and the language table's seam

`RUNTIMES = { pyodide: … }`; a block's `data-runner-runtime` picks one, and
`PyodideRuntime` is the only class. It starts
`<pathToRoot>/static/<engine>/<worker>` — from the CURRENT page's slug, so an
embedded block works at any depth — as a **module worker** on the first Run
on a page (#455 review B1: Pyodide 314's `pyodide.js` probes
`importScripts("data:…")` and throws "Classic web workers are not
supported" wherever no CSP blocks `data:`: the preview, Cloudflare, a folder
publish, the app's pane). It is kept warm for the rest of the page's visit
and ended by `addCleanup` when the page changes. **One program per page**
(Q2): Run on another block ends the thread (`words.stoppedForAnother`) and
starts a fresh one; an `autorun` block that comes into view while another
program runs waits its turn (N4). **Stop** ends the thread — without
cross-origin isolation (which a folder publish cannot send) there is no
other way to interrupt Python — and the next Run starts a new one. Online
that costs a few `304`s (Netlify's and Cloudflare's default `cache-control`
is `max-age=0, must-revalidate`); OFFLINE it fails with `couldNotLoad`
(measured by the implementation review: a warm Run offline finished; Stop,
then Run, failed in 53 ms). So the page works without a connection only
until a program is stopped, another block runs (that ends the thread too),
the output cap is reached, or the page changes; the skill says so.

The worker imports `./pyodide.mjs` and calls `loadPyodide` with `indexURL`,
`lockFileURL`, `packageBaseUrl` and `cdnUrl` all its own folder; nothing is
ever fetched for an `import`. Its harness (`codeRunnerBlocks.harness`):
`compile(source, "main.py", "exec")` with fresh globals and the source in
`linecache`, the traceback trimmed to start at the first `main.py` frame, so
its line numbers are the editor's and its wording CPython's (measured:
`File "main.py", line 3, in <module>` for a NameError on the editor's third
line); a SyntaxError prints without the Traceback header, as CPython does;
SystemExit is silent. **Before every run** (review S3, measured: one block's
`builtins.print = lambda *a: None` silenced the next run on the page) the
builtins are restored from a copy taken at load, the three streams and the
recursion limit reset, and the program starts in a fresh empty folder that
is removed after. stdout and stderr are `isatty` writers decoded with a
streaming `TextDecoder`, so output arrives line by line as CPython's would in
a terminal (a `time.sleep(0.3)` loop arrived at 0, 300 and 600 ms in Node);
`print("a", end="")` waits for its line, as in a terminal.

**Adding a language** is: a row in `codeRunnerBlocks.languages` and in its
two mirrors (`LANGUAGES` here, `RUNNER_LANGUAGES` in `page_features.py`; the
tests pin both field for field), a runtime class in `RUNTIMES`, a vendor
layer in the Dockerfile (and `fetch-runtime.ps1`), and a pin in
`toolchain.json`. Nothing else: the fence rule, the ids, the gate, the words
and the print rules read the table, never the word "python" (Russell,
2026-10-09). **Swift (#493) tested that sentence.** For a language the
browser runs as written, it holds as stated. A language compiled ahead of
time needed more, and the honest list is: a table row (`prebuilt: true`,
`editable: false`); a runtime class (`SwiftWasmRuntime`), which widened the
`CodeRuntime` interface (`run(…, program)`, an optional `started`, and
`done(error, said)` for its crash and exit-code words); a compile layer in
place of a vendor folder (`support/swift/` and `scripts/swift_blocks.py`:
the launcher's plan-and-compile step in `preview.sh`, and a `build_site`
call that prepares the programs); a folder problem of its own
(`swiftCouldNotBePrepared`); a pin (`toolchain.json` → `swiftImage`); and
two generic `prebuilt` rules - the gate takes the overlay as the whole engine
(`page_features.OVERLAY_IS_THE_ENGINE`), and the transformer looks a
prebuilt block's key up in `quartz/plantoir-runners/<engine>.json` (I10).
The fence rule, the ids, the gate's count and Python's gate were not
touched (implementation review N4 asked for this list instead of "that is
all").

### I4. Input, output and the words

Two paths since #583 (I11): on a page its host isolates, the program ASKS -
each `input()` waits for the student's answer, typed in a field at the end of
the output - and everywhere else the box, as below, with one line saying why
(`words.inputAhead`). The transcript is the same on both, byte for byte.
On the box path, `input()` takes the box's lines in order; each line read is echoed into the
output straight after its prompt (Q4: `Name? Ada`, not `Name? Hello Ada`),
and past the last line `input()` raises `EOFError` (measured: `EOFError: EOF
when reading a line`). Output is gathered once per animation frame; at
100,000 characters the program is stopped and `words.outputTooLong` shown
(Q5), and only what was left of the allowance reaches the page — one
`print("x" * 50_000_000)` used to be painted whole (implementation review
S1, measured: 50 million characters in the `<pre>`); now at most 100,000. The words are `codeRunnerBlocks.words` with `{language}` and
`{inputCall}` filled from the table row; none names the engine, WebAssembly,
a worker or a thread (`test_page_features.py` sweeps them).

### I5. Loading, and the hosts that break it

Nothing is fetched until Run: verify's browser check counts zero requests
under `static/pyodide/` on page load. A site opened as files: Safari 26.6
and Chrome for Testing 155 run NONE of a Quartz page's scripts from
`file://` (its `postscript.js` is a module script, which a file's opaque
origin may not load — measured 2026-10-17: no block built, no SPA), so the
blocks show as their highlighted code with no Run button; a browser that did
run the script would start nothing and say `words.needsWebAddress`. A 45 s watchdog after the thread starts ends in
`words.couldNotLoad` (review S1: a server that sends `.wasm` as
`application/octet-stream`, or a CSP with no wasm permission, otherwise
leaves "Loading Python…" for ever — measured in Chrome for Testing 155 as a
silent hang in BOTH cases, caught at 45 s by the watchdog). A thread that
fails to start is classified by ONE `HEAD` request for the worker file: 404
→ `words.engineMissing`, anything else → `words.couldNotLoad` (a worker
error event carries no reason, and a wrong type looks exactly like a 404).

### I6. When the build and the site disagree (review S2)

The build counts runnable blocks with the toolchain's fence reader; the site
reads them with Quartz's parser. Measured with remark against
`markdown_code.fenced_blocks`: callouts, folded callouts, tab-indented list
items and `%%` in code read alike; a fence opened on a line that opens a
list item holding another container (`- - ```python run`) was a block to the
site and nothing to the build, and a lazy line in a list item ends the block
on the site and not in the build. Russell's ruling (2026-10-17): the site
never shows "isn't on this site yet" for ever because of it. So:

- the build's reader now opens the nested-container block too (`nested`),
  and neither side makes it runnable (`findRunners` skips a block whose
  opening line opens a list item followed by another container on that
  line), so it stays plain highlighted code and the fences after it are read
  alike;
- the lazy line gives one runner on both sides, and since #937 the same body;
- and the SAFETY NET: the transformer leaves any runnable block whose
  engine the site does not carry as plain code and prints
  `plantoir: error: <page>.md: python block <n>: ` +
  `words.blockNotPrepared`, or `words.blockAfterUnclosedFence` when a fenced
  block above it on the page was never closed (the likeliest cause, review
  N3: the site closes such a fence at the end of its list item, the build's
  reader carries on) — never for a page students cannot see (the
  transformer applies `patches/publish.ts`'s test). The transformer runs
  after the folder checks are said, so since #567 it also RECORDS each such
  block on the page's `file.data.plantoirSiteDisagreements`, and the emitter
  `plantoirSiteSaid.ts` says them as ONE folder problem
  (`runnableCodeShownAsPlainCode`) through `scripts/site_said.py`, on the
  first build of the process only — 05 → "The safety net becomes a folder
  problem". Since #644 the same emitter, in the same call, also says the
  quiz safety net's lines (`file.data.plantoirQuizDisagreements`, J2) as
  `quizzesReadDifferently`, after the code's finding.
- both sides split the info string on the SAME separators (`INFO_SPACE`:
  tab, space and Unicode's space separators, NBSP — Option-Space — among
  them; review N2: micromark leaves `python<NBSP>run` all in `lang`, and the
  build used to call it a runner the site did not).

**Fuzzed** (review N2's generator, 2026-10-17): 856 random pages over 28
placements (428 with Unicode separators, 428 ASCII), each read by
`findRunners` over Quartz's parser and by `runner_fences`. 38 disagree, all
in known groups: the build alone counted a fence indented four spaces at the
top of a page or inside an HTML block (until #937, documentation/05 →
"Finding fences"); the site alone decodes a character reference in the info string
(`&#114;un`), keeps a fence inside `$$` as maths, rejects a backtick in a
backtick fence's info string differently, and reads a few deeper
quote-and-list nestings differently — each of those shows as plain code
with the line above; and a lazy line that leaves a list fence open makes the
build's reader carry on and count a block the site shows as code text (the
fixes review's second fuzz, 1,284 pages, met it 3 times; bytes only; until
#937)
(`knownLimits`). `blockAfterUnclosedFence` tells a teacher to close the open
block with a line like the one that opened it, indented the same: a closer at
column 0 under a list item or callout closes nothing on the site (measured
by the review; `pageShapes` pins the indented close).

`check_runner_rules_against_the_site.py` runs every `pageShapes` case
through both readers, and the transformer itself with the engine carried,
not carried, and on an unpublished page.

### I7. Saved edits, and print

**Storage** (`codeRunnerBlocks.storage`): `localStorage` key
`plantoir:runner:<base>:<id>`, `<base>` the site root's path as this page
resolves it (N5: previews reuse ports and folder publishes share a host),
holding `{originalHash, code}` (FNV-1a 32 of the teacher's code — not
`crypto.subtle`, which a preview reached over a school network's plain http
lacks). Written 400 ms after the last keystroke and at once on `pagehide`,
`beforeprint` and `addCleanup` (an edit then a link within 400 ms is kept).
Code equal to the teacher's removes the key. When the teacher's code has
changed since (the hash differs) the saved value moves to `<key>:set-aside`,
the live key is removed, the new code is shown and `words.teacherChangedIt`
said — once, because the live key is gone (S4); set-aside work is NOT
offered back. Ids are positional, so a block inserted ABOVE others sets aside
the edits on every block below it (knownLimits; the skill says to add blocks
after existing ones). `readonly` stores nothing.

**Print** (decision 8, `codeRunnerBlocks.print`): a
`<pre class="plantoir-runner-print" aria-hidden="true">` holds the current
code and the wrapper is `.plantoir-runner-edited` while it differs from the
teacher's (a textarea's typed value is not part of a printed or cloned
page). `@media print` hides the frame, input, buttons, status and output;
an unedited block prints its highlighted code, an edited one the student's
code. Since #585 the copy is built as a static block is - `pre > code >
span[data-line]`, Shiki's own spans for the lines the student did not touch
and the editor's colours for those they did - so an edited block prints
coloured (where the page prints colour) and numbered, by Quartz's counter
(its rows sit tighter than a static block's - 18 px against 25.6 px - which is
left as is, #585 fixes review N2)
under ⌘P and by print.inline.ts's `data-plantoir-line` in the handout,
exactly as an unedited one does (ruling Q3). It is rebuilt only on a flush
(`beforeprint`, `pagehide`, leaving the page, and the Print button's
`window.plantoirPrint.prepare`), not on every keystroke (#585 plan review S2:
29.5 ms against 18.1 ms per key for 500 lines at a sixfold CPU slowdown).
Paged.js promotes the same rules for the Print button.

### I8. Measured (2026-10-17, M4 Pro, macOS 26.6)

Against the verify fixture and a measuring page in EXC2O, served by
Plantoir's own preview unless the row says otherwise. "First Run" is the
press of Run to the first program's last line, Python loading included;
nothing of the engine was fetched on page load in any of them.

| Browser | First Run | Second Run | After Stop | `time.sleep(0.5)` lines arrived | Other |
|---|---:|---:|---:|---|---|
| Safari 26.6 | 954 ms | 25 ms | 887 ms | 15, 501, 1,001 ms | editor 16 px; on Netlify 1,509 ms, on Cloudflare 1,368 ms (6.1 and 6.3 MB brotli) |
| Chrome for Testing 155 (headless, verify.sh) | 1,077 ms | 159 ms | — | — | the whole of `browser-checks/code_runner.mjs` |
| Microsoft Edge 155.0.4283.45 (headless) | 1,069 ms | 255 ms | — | — | the whole of `code_runner.mjs` |
| iPad (A16) simulator, iOS 18.6, Safari by WebDriver | 1,040–1,050 ms | 21 ms | 990–1,056 ms | 4, 500, 1,000 ms | no zoom on focus (`visualViewport.scale` 1 → 1); Tab, Shift-Tab and Escape-then-Tab as I2 says (Escape-then-Tab only after the fix below) |
| WKWebView, the preview pane's configuration (an off-screen window) | 1,718 ms | 999 ms | 999 ms | all at once at the end | works end to end; its times are not comparable — macOS throttles timers and animation frames in a window nobody can see |

In Chrome and Edge the three broken servers end as I5 says: worker missing
→ `engineMissing` in 0.1 s; `.wasm` as octet-stream and a CSP without wasm →
`couldNotLoad` at the 45 s watchdog (both silent hangs otherwise). Five page
changes leave at most one worker (CDP `Target.setAutoAttach`). A simulator
can drive neither the on-screen keyboard nor a real iPad's Wi-Fi: those are
Russell's smoke test (Q6).

**Found by measuring, and fixed:** in the iPad simulator, Escape then Tab did
NOT leave the editor. Quartz's own Escape handler (`search.inline.ts` →
`hideSearch`) moves the focus to the search button on EVERY page, so the next
Tab (which in Safari visits form controls only) came straight back to the
editor. The editor now keeps its Escape (`stopPropagation`), and
`code_runner.mjs` checks that Escape alone leaves the focus in the editor —
red against the earlier script, green now.

**Print** (Chrome for Testing 155, `pdftotext`): ⌘P of an unedited block
prints the teacher's code and no button, input box or output; of an edited
one the student's code and not the teacher's; the Print button's handout,
after the edit, the student's code. ⌘P of pages that do not opt in, built
before and after this branch: Help Sessions 1 page and Building Series and
Parallel Circuits 3 pages each time, identical text.

**What every site's bundles cost** (EXC2O built with `origin/dev` 570ea5359's
image and with this branch's): `postscript.js` 106,596 → 121,277 bytes
(+14,681), `index.css` 57,824 → 60,812 (+2,988). Of 299 pages, 293 are
identical once the two KaTeX lines in the head (C2-26) and Quartz's own build
variance (the explorer's random id) are set aside; the other 6 (Curriculum
and tag listings) differ only in the order of entries that share a
build-time date — the variance F names.


### I9. Teacher note: "Writing a runnable block"

Add `codeRunner: true` to the page's settings and `run` after `python` on the
block's first line; add `readonly`, `stdin` or (sparingly) `autorun` after
it. Write instructions that work whether the page asks as the program runs
or uses the box ("when it asks, type your name"), never "type in the box".
Preview and press Run on each block; a block that shows as plain code is
named on a `plantoir: error:` line and, since #567, as a folder problem in
the app (`runnableCodeShownAsPlainCode`). The skill `plantoir-runnable-code`
(support/agent_guidance) carries the whole of this for an assistant.

**Rejected** (with the reasons above and in 02 and 05): Skulpt; Custom
Frames or JupyterLite; SharedArrayBuffer for input and interrupts (a folder
publish cannot send COOP/COEP) - **overturned for the isolated case,
2026-10-17** (#583, I11: on a page its host isolates, input is live; the box
stays the fallback; the interrupt buffer stays rejected); window.prompt for input; CodeMirror (a large
editor per page for indentation); a Blob worker (Netlify's CSP has no
`worker-src`, so `blob:` is refused there); a classic worker (B1); an html-
stage plugin after pretty-code (the properties are gone by then); the
transformer's `externalResources` (inlined into every page); auto-indent on
Enter (it fights the iPadOS keyboard and IME); a `# plantoir: run` first
line (Obsidian takes only the info string's first word, so ` ```python run `
is an ordinary Python block there — verified from Obsidian 1.12.7's and
1.13.7's own code, 2026-10-08). For the editor's colours (#585, I12):
`contenteditable` (iPadOS input methods and undo), Shiki in the browser,
Prism and the like, the CSS Custom Highlight API, re-rendering the whole
copy per keystroke, and moving the copy by a transform.

### I10. Swift (#493)

A ` ```swift run ` block on a page that opts in runs as a WebAssembly program
compiled ahead of time by the build's launcher ([05 → Runnable
Swift](05-build-pipeline.md#runnable-swift-what-the-launcher-and-the-build-do-493-v180),
[02 → The Swift image](02-docker-image.md#the-swift-image-493-v180)) -
Swift has no interpreter a browser can carry. Path A of the Phase 0 report on
#493: Embedded Swift per block (about 12-110 KB), and the full standard
library (about 3.4 MB, 0.9 MB brotli) for a block Embedded Swift cannot
compile or would print `(cannot print value in embedded Swift)` for.
Rules: `codeRunnerBlocks.swift`.

**Read-only, and why.** The student changes the input box, never the code:
editing would need a compiler somewhere other than the student's browser -
the compile service of #493 §7 (SwiftFiddle's runner), specified and
deliberately not built, so a service outage can never block a lesson. The
row's `editable: false` makes every Swift block keep its highlighted code
with Run and Stop only (no Reset, nothing stored), and `words.cannotEdit`
says so once, quietly, under the code (`.plantoir-runner-note`, hidden in
print). `readonly` is therefore not a Swift flag; `stdin` and `autorun` are.

**On the page.** The transformer wraps a Swift block like any runnable block
and, because the row is `prebuilt`, computes the block's key from the code
Quartz's parser read (`programKey`: SHA-256 of `normaliseProgram`, node's
crypto - not in `codeRunnerRule.ts`, which the page's script bundles too)
and looks it up in `quartz/plantoir-runners/swift.json`, which the build
wrote: `data-runner-wasm="static/swift-wasm/<key>.wasm"` when the program
exists, `data-runner-unready="<reason>"` when the build said why not (then
Run is off and `words.notReady` shows), and when the key is not listed at
all - the build's reader and Quartz's read the block differently, or the
page changed under a running preview - plain code and a `plantoir: error:`
line with `words.blockNotCompiled` (review S2's safety net, extended), and
the `runnableCodeShownAsPlainCode` folder problem since #567.

**The thread** is `static/swift/plantoir-swift-worker.js`, a module worker
like Python's, with the hand-rolled WASI shim beside it
(`plantoir-wasi.mjs`, the same file verify.sh's gate runs in Node). It
starts at once - there is no engine to load - and each Run sends the
program's address and the input lines. The program is fetched once per
visit and compiled from its BYTES (`WebAssembly.compile`, not
`compileStreaming`, which refuses a `.wasm` sent with the wrong type -
review N4: a self-hosted folder often sends `application/octet-stream`), and
every Run is a FRESH instance (a Swift program runs once; its globals cannot
be reset). Fetching is watched like an engine's loading: past 45 s,
`words.couldNotLoad`. Stop ends the thread, as for Python; the next Run
starts another, and the program comes from the browser's cache.

**The shim** answers what the compiled programs import - eight calls for
Embedded Swift, fourteen for the full library (Phase 0 and the spike
measured the same lists; any other import answers ENOSYS, so a toolchain
that adds one never fails to link). Three rules in it were each measured
into place:

- **fds 0-2 are a terminal**: `fd_fdstat_get` says CHARACTER_DEVICE AND
  leaves FD_SEEK and FD_TELL out of the rights. wasi-libc's `isatty()` needs
  both; with only the file type, stdout went fully buffered after its first
  line (the spike counted 2 writes for 01 instead of 5), and Embedded
  Swift's `Fatal error:` line - which goes to stdout - was LOST on a trap
  (spike G5, correcting Phase 0). verify.sh runs the must-fail: with every
  right set, fragment 10's line is lost; with the shim's, it is kept.
- **One stdin line per read, echoed as it is taken** (review S6), so the
  transcript reads `What is your name?` / `Ada` / `Hello, Ada!` as Python's
  does; past the last line, 0 bytes, and `readLine()` is `nil`. A prompt
  printed with `terminator: ""` would still sit in stdout's buffer when the
  program reads, and the echoed line came FIRST (measured 2026-10-17); so
  readLine() flushes stdout before reading - `ReadLineShim.swift` for
  Embedded Swift, `FlushBeforeRead.c` linked with
  `--wrap=swift_stdlib_readLine_stdin` for the full library (swift-gate 13
  and 14 pin both).
- **stdout and stderr decoded per stream**, holding a character split
  across two writes until it is whole (review N4).

**Int is 32 bits** (wasm32): `Int.max` is 2,147,483,647 here and
9,223,372,036,854,775,807 natively, so `13!` overflows and the program
traps with `words.crashed` and NO `Fatal error:` line, in both libraries -
even `-Onone` (7.4 MB) prints none, because an overflow check compiles to a
bare trap (measured 2026-10-17; implementation review S1; swift-gate 15
pins it). The skill and `knownLimits` tell teachers to use `Int64` for
factorials and large totals.

**Traps.** An index out of range, a `nil` unwrapped with `!`, or the 256 MB
memory cap ends in `WebAssembly.RuntimeError`; a recursion past the
browser's own stack ends in `RangeError`, which is NOT a RuntimeError
(review S5, Chrome 155 and Safari 26.6) - both are `words.crashed`. The
`Fatal error: ...` line is already in the output when the program printed
one (stdout under Embedded Swift, stderr under the full library); a stack
overflow prints none. `exit(n)` with n ≠ 0 is `words.exitCode`. The memory
cap is a link flag (`--max-memory=268435456`): without it a list that grows
for ever reached 2 GB in a tab before trapping (review S5); with it, 0.06 s
in Node. Embedded Swift then says `Fatal error: Unexpectedly found nil while
unwrapping an Optional value` - misleading, measured, in `knownLimits`.

**The S4 finding, and why reproducibility does not matter.** A one-call
`swiftc` puts a random temporary path into a 16-byte module-hash segment, so
the same code compiled twice gave different bytes (spike G4); compiling to a
fixed object path per key (`/tmp/plantoir-swift/<key>/main.o`) makes one
image give the same bytes every time (verify.sh checks two fragments), but
the macOS and Linux toolchains still differ in that segment, and parallel
compiles in different folders would too (review S4, measured with three
folder names). None of it matters, because NOTHING keys on the program: the
cache key is the code's hash plus the recipe's (the toolchain id), and a
program is only ever produced from that pair and served by that key. The
reproducible-bytes requirement the spike's correction implied was dropped
(review S4 ruling); the fixed path stays because it costs nothing.

**Measured** (2026-10-17, M4 Pro, macOS 26.6), on verify's planted Swift
Playground (a greeting reading two lines, a loop that never ends, an index
out of range, `exit(3)`, a block that does not compile, and swift-gate 05,
which needs the full library), served from the Mac with no compression.
"First Run" is the press of Run to the status saying it ended, the thread
and the program's fetch included; nothing of Swift was fetched on page load
in any of them.

| Browser | Embedded, first Run | Embedded, again | Full library, first Run | Full, again | Stop | Everything else |
|---|---:|---:|---:|---:|---:|---|
| Chrome for Testing 155 (headless, verify.sh's `swift_runner.mjs`) | 57 ms | — | 54 ms | — | 2 ms | the whole check: read-only with the note, input echoed after each prompt, changed input changes the output, Run after Stop, the trap's `Fatal error: Index out of range` line and `words.crashed`, `words.exitCode` with 3, `words.notReady` with Run off |
| Safari 26.6 (AppleScript, the page's own script) | 25 ms | 11 ms | 21 ms | 15 ms | 0 ms | the same, all as expected |
| iPad (A16) simulator, iPadOS 18.6, Safari | 35 ms | 12 ms | 32 ms | 12 ms | 0 ms | the same, all as expected (driven by a measuring script the page loads and posts back - safaridriver's remote automation was off on this Mac) |

**What a student downloads on the first Run of a block**: its program -
the Embedded greeting 62,347 bytes (28,144 gzip, 23,951 brotli), the
full-library block 3,453,463 bytes (1,238,667 gzip, 927,100 brotli) - plus
the thread and the shim once per visit (10,925 bytes). Later Runs of the
same block come from the thread's own compiled copy; after Stop, from the
browser's cache. A real iPad on school Wi-Fi is Russell's smoke test, and
so is a real iPad's recursion depth (review S5 measured Safari 26.6 on the
Mac at about 2,000 calls).

**What every site's bundles cost** for the Swift runtime (EXC2O, against
#455's numbers in I8): `postscript.js` 121,277 → 125,230 bytes (+3,953),
`index.css` 60,812 → 60,949 (+137).

**Rejected:** Path B (one module per course, every block an entry point:
the full library is 0.9 MB brotli per block, not the 17 MB once feared, and
Path B would rewrite top-level code into functions, changing what
`main.swift` means); editing (the compile service, §7); `@bjorn3/browser_wasi_shim`
(the hand-rolled shim is about 220 lines and does exactly what the programs
import); `compileStreaming` (N4); one long-lived instance (a Swift program
runs once); mapping only RuntimeError to the crash words (S5); a dedicated
"called itself too many times" word (considered; one crash sentence, and the
known limit tells teachers how deep is safe); stopping the build on a compile
error (ruling Q1).

### I11. Live input (#583, v1.8.1)

A runnable block on a page that is **cross-origin isolated** asks for each
line as the program reads it; everywhere else the box (I4) stays. Rules:
`codeRunnerBlocks.liveInput` and `.isolation`; Python and Swift alike
(Russell's ruling R1).

**How it works.** The page checks `crossOriginIsolated`, `SharedArrayBuffer`
and `Atomics.wait` once per page. A live run sends a `SharedArrayBuffer`
(`Int32[0]` state 0 waiting / 1 a line / 2 end of input, `Int32[1]` the byte
length, UTF-8 from byte 8, room for 4,096 characters); at each read past the
box's lines the worker posts `ask` and blocks in `Atomics.wait`; the page
writes the answer and `notify`s. The worker echoes the line through the box's
own `out` path, so the transcript is identical (pinned in `code_runner.mjs`
and `swift_runner.mjs`, which compare the two paths' output for the same
program and answers). Swift's shim gained `ask` (sticky end of input).
ONE `<input>` per run sits at the end of the output for the whole run (review
S7: removing a focused field takes an iPad's keyboard down); Run on code that
reads input makes and focuses it INSIDE the press, because iPadOS raises its
keyboard only for a focus inside a tap. Return sends (not while an IME
composes: `isComposing` or `keyCode` 229); Ctrl-D or the "No more input"
button ends the input (ruling Q2); a multi-line paste is split by the page (a
one-line field strips line breaks, review S2); Escape and Return go no
further (quizzes, folds, Quartz's search). An autorun never takes the focus.

**Gotchas, measured.** (1) Chrome refuses `TextDecoder.decode` of, and
`TextEncoder.encodeInto` into, a view of shared memory - the worker copies
with `slice()` before decoding and the page encodes then copies with `set()`
(Safari accepts both, so the wrong code works in one browser only). (2) The
engine's folder needs COEP too: Chrome checks the worker script, Safari every
module it imports (COEP on the two worker files alone failed in Safari).
(3) The worker's `ask` arrives before the next animation frame's paint, so
the page paints the prompt synchronously before using the field (review S1).

**Measured (2026-10-17, M4 Pro, macOS 26.6).** Plan spikes: Python
`Name? Zoë⏎Hello Zoë⏎Age? 15⏎16⏎` identical to the box path in Chrome for
Testing 155, Safari 26.6, the iPad (A16) simulator on iPadOS 18.6 and a plain
WKWebView; Swift Embedded and full library correct in each; ready 868-1,107
ms; `terminate()` ends a waiting worker and the next Run is ready in 754-1,062
ms. Implementation: the preview served by the patched Quartz server in Safari
26.6 - first prompt 1.07-1.46 s after Run (Python loading), transcript as the
box's, Swift 01-greeting live, a link from a plain page loaded the runner page
whole and isolated. Every browser check above runs headless in Chrome for
Testing 155 under `verify.sh`. **Not measured: the iPad simulator's on-screen
keyboard between two prompts** (review S7) - this session could not send taps
to the Simulator (no Accessibility permission; System Events answered
-25204); the design follows S7 and the closing comment records it as owed.

**Which pages, and the hosts (measured on the test site, 2026-10-17).** A
page gets COOP `same-origin` + COEP `require-corp` only when a block can ask
(`data-runner-asks`, written by the transformer) and the built page carries
nothing COEP would break: any `iframe`/`frame`/`embed`/`object` (YouTube,
GeoGebra, PhET and Media PDF frames - Safari blocks a same-origin PDF frame
unless the PDF has COEP itself), or a cross-origin picture, `srcset`, poster,
script, stylesheet/preload or CSS `url()` outside cdnjs (which sends CORP
`cross-origin`; Google's font hosts were allowed too until #566 put the fonts
on the site). (This said Quartz's own page-view script
from plausible.io is added at run time and loads; since #594, 2026-10-19,
`build_site.py` sets Quartz's `analytics: null`, so no site carries it at
all - nobody had set that counter up, and it sent students' page views
away. Neither copy of the rule ever special-cased it.) Such a page keeps
the box, and the publish and the preview name it on a `plantoir: note:` line
when a block reads input (ruling Q1). The rule exists twice -
`scripts/isolation_headers.py` (publish) and
`support/quartz/cli/plantoirIsolation.mjs` (preview) - and both run
`isolation.cases`.

How each host matches a `_headers` path was measured by deploying the ICS3U
test site with planted pages (`Café Menu`, `Unit 4, Day 22`, `Q&A Time`,
`100% Done`, `It's (fine)!`, `C++ Basics`, `Ünïcödé Straße`, `日本語`,
`Mixed CASE Page`, `Set {1, 2}`, `Ratio a:b`, an NFD `Crème`, a folder
index), one marker header per spelling, then fetching each page as a browser
asks (uppercase-hex percent-encoding, redirects followed and re-encoded):

| | Netlify | Cloudflare Pages |
|---|---|---|
| Raw UTF-8 rule (`/Café-Menu`) | never matches | never matches |
| Fully percent-encoded rule (`/C%2B%2B-Basics`, `/Unit-4%2C-Day-22`) | no match for encoded ASCII punctuation | **matches** (and the raw `+ , ' ( ) ! :` forms do NOT) |
| Browser form (`/c++-basics`, `/set-%7B1,-2%7D`, `/caf%C3%A9-menu`) | **matches**, ASCII case ignored | - |
| Capitals | every page's path is 301'd to its lower case, Ü to ü too, so a rule must be lower-cased (`%C3%9C` never matches `%C3%BC`); a file that is not a page answers 200 in any case (measured 2026-10-23, #628, 07 → "Page addresses on Netlify") | case-sensitive; a lower-case request is a 404 |
| `/x.html`, `/x/` | 301 to the lower-case pretty path | 308 to `/x` |
| folder `/x`, `/x/index.html` | 301 to `/x/` | 308 to `/x/` |

So Cloudflare's rule is Python's `urllib.parse.quote(path, safe="/")`, and
Netlify's the browser form of the lower-cased path, plus the as-is form when
lower-casing changed more than ASCII (so a site Netlify does not redirect
still matches); a second deploy with exactly those spellings matched every
page and every redirected form on both hosts. Pinned as `isolation.pathCases`.
A `*` (a splat on both) gets no rule. Cloudflare reads at most 100 rules:
input pages first, the rest keep the box, and the publish says how many. A
teacher's own `_headers` at the course's root reaches `public/` (Quartz copies
it) and is kept, counting toward that limit.

**Where the headers are written.** `deploy.py`, after any rebuild:
Netlify before the badge rule's block (which keeps it), Cloudflare before
wrangler; a block between two markers, replaced every publish. Nothing for a
folder publish; a `_headers` left in `public/` by an earlier host publish
rides along in the folder copy, as the badge rule already did in 1.8.0
(review S6). The
preview's server sends the same headers (Quartz's `cli/handlers.js`, marker
`PLANTOIR-ISOLATION-SERVE`), failing open. Quartz's router (`spa.inline.ts`,
marker `PLANTOIR-ISOLATION-NAV`) loads a page whole when the fetched page's
COEP disagrees with `crossOriginIsolated` - isolation is fixed when a
document is made, so morphing would leave a runner page reached by a link
un-isolated, or carry COEP into a plain page and block its frames (both
pinned in `code_runner.mjs`; red against the unpatched router).

**The served case (#628).** Two more marker edits (`PLANTOIR-SERVED-CASE`,
`_wire_served_case`, ALWAYS, idempotent) put one function,
`plantoirServedCase`, into the router (`spa.inline.ts`: `getOpts` and the
top of `navigate`), the link previews (`popover.inline.ts`: the URL
`fetchCanonical` is asked for) and search's result previews
(`search.inline.ts`: the URL `fetchContent` fetches). On a page whose `<html>` carries
`data-plantoir-paths="lowercase"` - which only a Netlify publish adds - it
lower-cases a same-origin URL's pathname (ASCII, %-escapes kept, query and
fragment untouched), so the explorer's, search's and the graph's links ask
for the address Netlify serves rather than one it 301s. Unmarked, it returns
the URL as it was. 07 → "Page addresses on Netlify" has the measurements and
what was rejected.

**Known limits (implementation review).** The note line comes from each
publish and from the preview's server when the page is first opened there,
never from the build (N2, accepted: in preview mode Quartz builds inside its
own server; `--build-only` prints nothing). The two readers of the not-live
rule differ only where Quartz emits nothing or nothing was measured to break
(N3): frame words inside a `<textarea>` count as a frame to the preview's
reader only (it errs safe); `@import "https://…"` without `url()` is seen by
neither; a cross-origin `<audio><source>` is named with the frame's words.
Both are in `codeRunnerBlocks.knownLimits`.

**Rejected.** `Cross-Origin-Embedder-Policy: credentialless` (Safari 26.6 does
not isolate under it, and Chrome blocks the frames anyway); COEP site-wide
(every page's frames break for a feature on a few); the interrupt buffer as
Stop (1-2 ms, but a waiting program prints a chained EOFError/KeyboardInterrupt
traceback and a long C call cannot be stopped - a candidate later for saving
the ~0.9 s reload after Stop); COEP on `/Media/*` to keep PDF frames live
(measured to work in Safari; ruling Q4: not in v1.8.1); per-folder splats to
get under Cloudflare's cap (one splat would isolate the folder's plain pages
too); `window.prompt`; `<iframe credentialless>` (Chrome only); removing and
re-adding the field per prompt (the plan's first shape - the iPad keyboard);
`encodeInto` into shared memory (Chrome).

### I12. Colour and line numbers (#585, v1.8.1)

An editable block shows the code in the site's own syntax colours while the
student types, and every runnable block shows its line numbers. Rules:
`codeRunnerBlocks.editor.colour` and `.lineNumbers`; rulings R1-R3 and the
director's Q1-Q5 on the plan (Swift's tokenizer ships; the hairline on every
code block; an edited block prints coloured and numbered; up to 0.3 % of
characters may differ from Shiki on EDITED lines; no ligatures anywhere).

**How a static block is coloured, and why the editor can match it exactly.**
Shiki writes `style="--shiki-light:#D73A49;--shiki-dark:#F97583"` on every
token span, and Quartz's `syntax.scss` turns those into the colour
(`code[data-theme*=" "] span { color: var(--shiki-light) }`, and
`--shiki-dark` under `[saved-theme="dark"]`). The themes are pinned to
github-light and github-dark in `quartz.config.ts`; a teacher cannot change
them. So a coloured copy only needs spans carrying the SAME two custom
properties: light and dark then follow through Quartz's own rule. The editor's
categories (`codeRunner.scss`, `.plantoir-tok-<category>`) set exactly
Shiki's pairs - nine of them, measured from the image's Shiki 1.26.2:

| Category | Light | Dark | What |
|---|---|---|---|
| plain | #24292E | #E1E4E8 | the copy's default |
| k | #D73A49 | #F97583 | keywords, operators, string prefixes, format specs, code tags |
| s | #032F62 | #9ECBFF | strings |
| c | #005CC5 | #79B8FF | numbers, builtins, constants, `self`, ALL_CAPS, `__dunder__`, escapes, placeholders |
| f | #6F42C1 | #B392F0 | names a `def`/`class`/`func`/`struct` defines, base classes, decorators |
| m | #6A737D | #6A737D | comments |
| p | #E36209 | #FFAB70 | a call's keyword-argument names; Python 2's names (`raw_input`) |
| g | #22863A | #85E89D | a regular expression's escapes |
| r | #032F62 | #DBEDFF | a regular expression's own text (a raw string with a lowercase `r`) |

`r` was found by the check, not by the plan: comparing only light colours, a
regular expression's text looked like a string's; in dark it is a paler blue.
The check now compares both themes, and pins the table, the stylesheet and
the image's Shiki to each other.

**The DOM (an editable block).**

```
div.plantoir-runner-frame            grid: gutter | cell; the border, corner, background, focus ring
  pre.plantoir-runner-gutter         aria-hidden; "1\n2\n…" in one span, translateY(-scrollTop)
  div.plantoir-runner-cell           position: relative
    pre.plantoir-runner-colour       aria-hidden, absolute over the cell, overflow hidden, pointer-events none
      code[data-theme]               one span.plantoir-runner-line per line, each ending in its own "\n"
    textarea.plantoir-runner-editor  transparent text, caret var(--dark)
```

ONE rule gives the textarea and the copy every metric (font, size, line
height, padding, tab size, `white-space: pre`, no ligatures). The copy's
`code` overrides each of Quartz's `pre > code` rules (grid, padding,
0.85rem, `overflow-x: auto`, the counter) and is `width: max-content`.
Each line span ends in its own line break, so the copy's text is the
textarea's character for character.

**Untouched lines are Shiki's own.** The page keeps the highlighted copy's
lines (`.plantoir-runner-original pre > code > [data-line]`, each usable only
where its text is the teacher's line; a blank one holds a space) and
`codeRunnerColour.reusePlan` decides, per keystroke, which original line a
current line may show: by POSITION first - the lines shared at the top, then
at the bottom - where text AND the tokenizer's start state (inside which kind
of string with which prefix, inside which brackets) both match; only the
edited middle falls back to a lookup by text and state, and only for a key
every original line colours alike. The plan's key (text plus one
inside-a-triple-quote flag) showed the line `total {x} and \n done` with
the first copy's colours inside `f"""`, `"""` and `r"""` - Shiki colours it
three ways - and a call's keyword argument like a def's default (#585 plan
review F1, measured with the image's Shiki). `reuseCases` pins both, and the
check confirms every line reused is coloured as Shiki colours the current
code. A line the student changed is coloured by the tokenizer; only the
lines whose HTML changed are touched.

**The tokenizer** (`codeRunnerColour.ts`, no DOM, no imports) reads the
whole program on each keystroke - 0.38 ms median, 0.59 ms p95 for 500 lines
in Node 22 - with MagicPython's rules as Shiki applies them: keywords and
soft `match`/`case`; operators red; strings with every prefix, triple quotes
across lines, a backslash-continued string; escapes (`\x41`, `é`,
`\N{BULLET}`, `\012`; not `\u` in bytes; none in raw strings); `%` and `{}`
placeholders (none in bytes' braces or in a docstring - a string that opens
a statement); f-strings with their expressions read as code, `!r` and a
format spec red, a nested spec's fields; raw strings with a lowercase `r` as
regular expressions (classes and groups blue, quantifiers red, escapes
green, the text `r`, `#` comments in a triple-quoted one) while `R` and
`rf` are raw without; numbers with `0x`/`0b`/`0o` prefixes red and `j` red;
builtins, builtin exceptions, `self`, ALL_CAPS (two capitals at least: a lone
`X` is a name), `__dunder__` after a dot or not; a call's name plain unless a
builtin; `list[int]` plain (the builtin TYPES when indexed); def and class
names, base classes, decorators (`@property`'s name blue, `@app.route`
purple throughout); a call's keyword arguments orange, and a def's defaults
not; comments with NOTE/XXX/HACK/FIXME/BUG/TODO red (in docstrings too).
Swift: keywords, attributes, `#available`/`#if`, declared names, known types
and members by Shiki's lists (`count`, `isEmpty`, `first` blue; `width`
plain), calls and trailing closures blue, argument labels blue and a
declaration's external labels purple, generics, inheritance lists, enum
cases, interpolation in the string's colour with its members, raw strings,
nested block comments, `-5` as one number, and the colons Shiki colours red
(a dictionary, the ternary, a case, a `where`, a label).

**Agreement with Shiki, per non-space character** (the check, every build of
verify.sh; Shiki 1.26.2):

| Corpus | Python | Swift |
|---|---:|---:|
| support/example_content, every block (558 Python; no Swift) | 100 % (109,250 characters) | — |
| plus the committed stress fixture (`scripts/fixtures/runner-colour`) | 99.99 % (112,577) | — |
| the Swift gate and the marketing page's block | — | 100 % |
| plus the Swift stress fixture | — | 99.92 % (11,290) |
| held out: 4,603 lines of the repository's own Python (`scripts/*.py`), never tuned on | 99.99 % (153,642) | — |

The floors in the contract are 99.5 % (Python) and 99.0 % (Swift). **Known
differences** (`knownDifferences`, each confirmed by the check to still
differ): `obj.True` (Shiki red after a dot); Swift's bare regular-expression
literal `/[a-z]+/`; a Swift `init(` declared after a `;` on one line (Shiki
leaves it plain). In the held-out Python the only other misses were `{}`
inside a long triple-quoted string holding JavaScript (12 characters).
These can show only on an EDITED line. The Swift tokenizer has no caller yet
- every Swift block is read-only and shows Shiki's copy - and runs only in
the check until an editable Swift block exists (#579); its row's `colour` is
already `"swift"`.

**Alignment, measured with the reviewer's recipe** (#585 plan review F2): the
light theme; state A is the textarea's own text in black with the copy
hidden; state B the copy's text in black with every line's colour spans
taken out (`span.textContent = span.textContent`) and the textarea
transparent; a pixel more than 40/255 apart in any channel is "strong". In
dark mode the same diff is blind (black on #121417 never differs by 40),
which is why the planner's first measurements did not count; with colour
spans left in, antialiasing at span edges gives hundreds of strong pixels
for correct code. A copy moved half a pixel is the positive control.

| Browser | Short block, A/B strong | Long line scrolled 200 px sideways | Copy half a pixel off (control) |
|---|---:|---:|---:|
| Chrome for Testing 155, headless, 2× (verify.sh's check and by hand) | 0 | 0 | 7,089 / 6,555 by hand; the check needs 10,000 on its 24-row block of long lines (measured 125,663) |
| Safari 26.6, macOS 26.6, window capture at 1.7× | 44 | 43 | 26,740 / 9,701 |
| iPad (A16) simulator, Safari (iOS 18.6 runtime), 2× | 0 | 10 | 24,921 / 22,020 |

Safari's and the iPad's residue is one device-pixel row or column on the
cell's clip edge (antialiasing where both layers are cut); none is inside
the text. The planner's dark-mode runs are not counted (see above).

**At a fractional scale it is not exact** (implementation review F3,
Chrome, the same recipe): at device scale 1 and 2 every case is 0 strong
pixels - tabs, trailing spaces, a long line scrolled 250 px or to its end,
and the 500-line block in its middle and at its bottom - but at 1.1, 1.25,
1.5 and 2.5 (browser zoom of 110-150 %, and Chromebooks or Windows laptops
at 125 or 150 %) up to 70,899 strong pixels, and a grid search finds one
UNIFORM shift that zeroes them: 0.2-0.6 CSS px, mostly vertical, sometimes
0.4 px across. In Safari at 85 % zoom, scrolled fully right, the copy stops
1 px short of the textarea (scrollLeft 1,682 against 1,683). The letters are
the same letters a fraction of a pixel apart - cosmetic, and left as it is.

**Found by measuring, and fixed:** the plan moved the copy with
`transform: translate(-scrollLeft, -scrollTop)`. A browser puts a scroll
box's text on whole device pixels; a transformed copy keeps the fraction, so
wherever the block itself starts on a fractional pixel (here x = 416.375) a
few glyphs land in a different sub-pixel bin: 481 strong pixels for correct
code, and worse with a whole-pixel padding (10,573 with 0.75rem). The copy is
now a scroll box of its own, scrolled to the textarea's place, stopping where
the textarea's scroll bars start (so both have the same room to scroll):
0 strong pixels, unscrolled and with a long line scrolled both ways.
`overflow-anchor: none` keeps the browser's scroll anchoring from moving the
copy when a line's colours change. Must-fails: the copy's `code` given
`overflow-x: auto` at the pre's width (the iPadOS clipping the planner
found) gives 25,063 strong pixels on the scrolled long line by hand; in the
browser check, the built page script with the sideways scroll sync taken out
gives 25,656 and fails, and the focus ring put back on the textarea fails
the ring's check.

**Per keystroke** (render plus the layout it forces, one character typed at a
random place in a 500-line program; the second program, the implementation
review's, has a comment and an f-string on every line):

| Browser | 500 lines, 13.6 k characters: median / p95 | 500 lines, ~25 k characters: median / p95 |
|---|---:|---:|
| Chrome for Testing 155 | 2.5 / 6.5 ms | 5.1 / 8.9 ms |
| Chrome for Testing 155, sixfold CPU slowdown | 14.6 / 23.3 ms | 20.0-20.9 / 23-25.6 ms |
| Safari 26.6 (timer resolution 1 ms) | 5 / 6 ms | 9.6 / 11.2 ms |

Dev's plain textarea costs 2.7 ms at the sixfold slowdown. Every keystroke
re-reads the whole program and re-plans its lines; touching only the lines
whose HTML changed (one on average) keeps the DOM work small, but on dense
code at a sixfold slowdown a keystroke takes more than a 16 ms frame. Making
the tokenizer and the plan incremental is the next step if a slow
Chromebook is ever seen to lag; not done now (the director's ruling F4).

**Behaviour, through the real page script** (`browser-checks/code_runner.mjs`
section 6, Chrome for Testing 155): an unedited block's copy is the
highlighted copy's lines byte for byte; typed lines are the tokenizer's and
the line above stays Shiki's; Tab, `execCommand("undo")`, an input method
(`Input.imeSetComposition`: the textarea shows its own text while composing,
the copy catches up on `compositionend`), a saved edit and Reset keep the copy
in step; a scrolled editor's copy and gutter follow it; the focus ring is the
frame's; a static block's numbers and the gutter compute the same colour,
font, alignment and hairline; `font-variant-ligatures` is `none` on a static
block, inline code in prose, the editor, its copy and the output; ⌘P of an
edited block reads back (pdftotext) as `1  print("edited-585-a")`, `2  …`,
and its long line wraps whole, as before #585 (the copy is `pre-wrap`
outside the handout, each wrapped row hung under its code). Selection
paints Quartz's own `::selection` over the transparent text, as it does on
static code. **Find in the page counts an editable block's code twice**
(the copy is text too; Chrome's `window.find` counts 4 where dev counted 3),
and a drag selection across the block can pick up its numbers - a known
limit (`codeRunnerBlocks.knownLimits`).

**Line numbers (R1, R3).** Quartz 4.5 numbers EVERY highlighted line, not only
`showLineNumbers` blocks (`base.scss`, `[data-line]::before { content:
counter(line) }`), in a fixed 1rem box that crowded two digits, with no
separator. `codeLines.scss` (carried by `codeRunner.scss`, so every site has
it) gives that box and the editor's gutter ONE mixin: Quartz's dimmed
rgba(115, 138, 148, 0.6), the code font at the block's own size,
right-aligned, `--plantoir-digits` characters wide (2; 3 from line 100 and 4
from line 1000, by `:has(> [data-line]:nth-child(100))` so a page with no
script has it - the page script returns at once on a page with no runner),
0.75ch of padding, a 1 px hairline in `var(--lightgray)`, no fill. Component
styles come BEFORE Quartz's base styles in `index.css`, so the selector
carries `:root` to outrank Quartz's widest rule. The gutter is
`height: 0; min-height: 100%` - a gutter that sets its own height grew the
frame to 12,020 px for 500 lines (the planner's first try). Line 1 is the
code's first line, so a traceback's line is the number beside it.

**On paper.** A border on the number's box stops at a wrapped line's first
row, and the handout's hanging indent (`(digits + 1.2)ch`) did not count the
gutter's padding and hairline: the wrapped row poked 6.4 px left of the code
(#585 plan review F4). Now the hairline is drawn down the line itself (a 1 px
background at the number box's edge) in print, and the handout hangs by the
whole box, `(digits + 1.75)ch + 1px`; `print_handout.mjs` measures a wrapped
fixture line's rows in both orientations. A background is something Chrome
("Background graphics") and Safari ("Print backgrounds") leave out by
default, so the line asks `print-color-adjust: exact` (no fill is kept):
measured with the hairline printed and backgrounds off in Chrome for
Testing 155 (`printToPDF`, `printBackground: false`) and in WebKit's own
print path (a WKWebView's print operation, `shouldPrintBackgrounds` false -
Safari itself cannot be told to print to a file from a script)
(implementation review F2).

**What every site's bundles cost** (EXC2O, dev 20e19be58's build against this
branch's): `postscript.js` 143,510 → 164,508 bytes (+20,998; gzipped 47,495 → 56,115, +8,620 - both tokenizers and the frame), `index.css` 66,571 → 71,531 (+4,960; gzipped +777, with the review's print and inline-code rules). Every site carries them, as it carries the rest of the runner.

**Rejected:** `contenteditable` (iPadOS input methods and undo); Shiki itself
in the browser (its grammars and the regular-expression engine are hundreds
of KB per site); Prism and the like (a new dependency with its own token
classes, still needing a map to Shiki's colours); the CSS Custom Highlight
API (it cannot colour a textarea's text); a build-time palette harvested
from the transformer (the page script is bundled before it could be
written; the pinned check does the same job); re-rendering the whole copy
per keystroke (50 ms for 500 lines at a sixfold CPU slowdown, against 16 ms
for touched lines only); the gutter inside the textarea's padding
(horizontally scrolled text paints over a scroll box's padding); a transform
for the scroll (above); the plan's reuse key (above); ligatures in static
code (the ruling: one look everywhere).

Every block scrolls sideways on screen, with one exception since #653: a
```text wrap block wraps its lines, keeping this gutter's numbers on each
line's first row and drawing `…` in the same gutter style on the rest
(section P).

## J. Self-check quizzes (#563, v1.8.0)

The first half of #511. A `> [!quiz]` callout at the left edge of a page
becomes a question a student answers and checks in the browser: multiple
choice (one box ticked), select all that apply (two or more), short answer
and fill in the blank (an `[!answer]` inside the quiz, one line per blank),
each with an optional `[!explain]` revealed after the first Check or Show
answer, and `[!quiz|shuffle]` to shuffle the choices. Self-check only: no
accounts, no network, nothing reaches the teacher. The rules are data in
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`quizCallouts`; the build's half is
[05 → Self-check quizzes](05-build-pipeline.md#self-check-quizzes-what-the-build-does-563-v180).
Format and syntax are #511's (decided 2026-10-11, not reopened); the eight
rulings of 2026-10-17 (Q1-Q8) and the plan review's ten should-fixes are in
the closing comment of #563.

**Compatibility.** A page with no `[!quiz]` outside fenced or indented
code comes out exactly as before: the text hook returns it untouched
(checked in Node for every `untouched` case - quiz syntax shown in a fence
(review S2) and in indented code at the page's level, inside a callout and
under a list item (the implementation review's S1: a `>` four or more
columns past its container's content opens nothing, in both readers) - and
by verify 6k on a planted `Quiz Code Shown`, which is also named in no
folder problem), and the two later stages act only on a page whose text
holds `[!quiz`. `[!question]`, and `[!answer]` and `[!explain]`
outside a quiz, are untouched and stay searchable. The script and styles are
in every site's shared `postscript.js` and `index.css` (ruling Q2; every
rule under a `plantoir-quiz` class, the script returns at once with no
quiz). Measured on EXC2O (no quiz): `postscript.js` 122,138 → 136,068 bytes
(+13,930; gzip 40,867 → 45,378, +4,511), `index.css` 60,812 → 65,787
(+4,975; gzip +700), and 297 of 302 pages and feeds identical (05 has the
other five, which differ between two builds of the same image).

### J1. The files (all in `support/quartz/`, installed every build)

| File | What it does |
|---|---|
| `plugins/transformers/quizRules.ts` | The ONE implementation of the rules, pure (no DOM, no imports): `parseAnswerLine`, `splitAlternatives`, `parseNumber`, `normalise`, `accepts`, `shuffledOrder`, `verdict`, `isBlank`, and the text hook `nestedTitlesOwnTheirLine`. The transformer decides what each quiz is with it; the page's script checks answers with it. `scripts/check_quiz_rules_against_the_site.py` bundles it and runs every parse, check and shuffle case in Node (110 on 2026-10-17). The Python mirror, `scripts/quizzes.py`, parses and decides but never checks an answer. |
| `plugins/transformers/plantoirQuizzes.ts` | `PlantoirQuizzes`, wired straight after `Plugin.PlantoirFigures(),` (so after Description; anchored on the figures line so a fresh site and an old one stand in the same order, review N7). Three hooks, below. |
| `components/scripts/quiz.inline.ts` | Check, Show answer, feedback, the shuffle, keyboard folds, the score (J4). Imports `quartz/plantoir_quiz.json` (the words only). Works out the page's slug and root itself: importing `util/path` put a second copy of that module into `postscript.js` (3,266 bytes, measured). |
| `components/styles/quiz.scss` | Every rule under `.plantoir-quiz` (or `.plantoir-quiz-score`); 16 px boxes (no zoom on focus), 44 px targets, the theme's colours with dark-mode marks, `@media print` (J5). |
| `components/PlantoirMetaLine.tsx` | Carries the script and styles, as it carries the figures' (no new component or layout edit). |

### J2. Three stages, and why

* **Text** (before parsing). ObsidianFlavoredMarkdown gives a callout's
  title line a paragraph of its own only at the page's left edge (its
  `calloutLineRegex` is `^> *\[!…`), so in `> > [!answer]-` then `> > $2^7$`
  the answer went INTO the title (measured, plan M2: the title read "Answer
  2^7", the body empty; an explanation's first line likewise). Inside a quiz
  only (ruling Q1 - the general fix would change existing sites and the
  printing skill's empty-`>` advice; a separate issue), after any nested
  callout's first line, the hook adds one line holding just its `>` markers.
  Line endings are made LF first (review S1: Windows writes every build copy
  in text mode, CR LF, and the hook did nothing there), fences are skipped
  at every depth (S2), and a page with no quiz outside fenced code comes
  back as it came - CR LF included.
* **Markdown** (after GitHubFlavoredMarkdown; a task item's `checked` is set
  at parse time, M1). Every quiz that is a CHILD OF THE PAGE becomes the
  markup below; one inside a list or callout (ruling Q3) is rendered not
  ready with `notAtTopLevel`. Answer lines are read from the page's own
  text by the `[!answer]` blockquote's lines (two `>` markers off, trimmed),
  never from the parsed tree, which has already turned "quotes" curly and
  `\|` into `|` (M3). Every task box's tick is taken off the page (M7: a
  task list renders `<input checked disabled>`, the answer key on screen).
  A `$...$` answer is shown through the page's own parser (`this.parse`):
  only a parsed formula node carries what rehype-katex renders (review S9;
  measured, the revealed answer holds `.katex`). Then the safety net
  (`quizCallouts.safetyNet`, 05 → "The safety net"): for a published page
  the folder check examined, it compares the site's reading with
  `quartz/plantoir_quiz_pages.json` and prints a `plantoir: error:` line
  where the two differ. Since #644 each printed line is also RECORDED on the
  page's `file.data.plantoirQuizDisagreements` (`QuizDisagreement`: page,
  place, the folder check's line, a `quizzesReadDifferently.reasons` key and,
  for `shownWithNote`, the problem the site found), inside the same branch,
  so one line is one record. The emitter `plantoirSiteSaid.ts` says them as
  ONE `quizzesReadDifferently` folder problem (05 → "…and the quiz safety
  net").
* **HTML** (after Description, before Latex). The question's id, the
  choices' `aria-labelledby` and `aria-describedby`, blanks
  (`<code>____</code>`, M4) made into boxes, and the page's search text and
  summary made again WITHOUT the quizzes' answers and explanations
  (ruling Q5; review S3: Description had put "Answer 42" into the meta
  description, og:description, the RSS item and contentIndex.json). The
  summary is recomputed only when the page names no description of its
  own, with Description's own rules copied (150 / 300 characters, its link
  rule); a blank reads as `…` in both ("Fill … and …." - pinned by 6k).
  Every drawing Plantoir puts on a page (`figure.pl-figure`: a diagram, a
  graph, a statistical plot, a sketch, a simulation, a tune) reads as its
  figcaption alone, as Description reads it on a page with no quiz (#511:
  one quiz anywhere on a page had put a diagram's lettering and a graph's
  typed lines into its search text and summary). Pinned, with every kind of
  drawing in a question, a choice and an explanation, by
  `scripts/test_quiz_diagrams_on_the_site.py`. A Mermaid diagram has no
  description, and its lines are searched on every page, quiz or not.

### J3. The markup, and what a screen reader hears

Quartz's callout stays (colours, title, fold) and gains `plantoir-quiz`,
`data-quiz-n` (place among the page's top-level quizzes), `data-quiz-source`
(the slug of the page it was written on), `data-quiz-kind`,
`data-quiz-shuffle`, `data-quiz-hash` (FNV-1a 32 of its source) and
`data-quiz` (the correct places, or the answer lines - a self-check, so the
page's source showing answers is accepted, knownLimits). Not ready:
`data-quiz-kind="notReady"` and `data-quiz-problem`, the question and its
choices with every box empty, and `words.site.notReady` (ruling Q6). Those
boxes stay disabled task items: the task boxes students tick (#519, K) skip
everything inside a `.plantoir-quiz`.

* Choices are a `<fieldset>` labelled by the question; each is a real radio
  button or checkbox inside a `<label>` with the choice's first line.
  Anything after it - a graph, an image, code to run - sits OUTSIDE the
  label (pressing Run never ticks it; measured) and describes the box
  (`aria-describedby`, review S7), so "Graph A" is read with the graph's
  description. A box needs words after it on its line to be a box at all
  (measured), so a choice with no words of its own is named
  `choiceNumber` and the figure's description when it happens.
* No `name` is set when the site is built: the script gives each quiz on
  the page its own, and renames an id a transclusion has duplicated.
* Blanks are text boxes labelled "Blank n of count"; a short answer's box
  `answerLabel`. Autocomplete, autocapitalize, autocorrect and spellcheck
  off.
* Feedback is a polite live region; a blank is marked in words and a sign
  (✓ Right / ✗ Not right) and `aria-invalid`, never colour alone.
* Folds (review S6): Quartz's fold titles listen for clicks only, and a
  folded callout's content stays focusable. Inside a quiz, each fold title
  is `role=button tabindex=0 aria-expanded` and opens with Enter or Space;
  folded content is `inert` until opened; a revealed explanation is opened
  (its height recomputed - Quartz measured it while hidden, M9). A Mermaid
  diagram in it is drawn again as it is shown (`drawAgain`): drawn while
  hidden, its boxes had no words in them (#511, measured in both engines).
  Only the diagrams just shown, never the whole page by `themechange`: a tall
  one above the quiz goes back to its lines while it is redrawn, and WebKit
  then moved the page (543 to 1,440 px, measured). The rendered check's
  `quiz drawings` and `quiz stays put` rows hold the two.

### J4. Checking, the shuffle, and the score

`accepts` (contract `answers`): alternatives on ` | ` with a space or tab on
both sides; numbers by value (decimals with or without a leading digit,
integer fractions, `+ - −`; not `1e3`, `0x10`, `Infinity`, a comma, `½`,
ruling Q7); `A ± T` only as a number ± a number not negative, so `±3` and
`x = ±3` are answers and `+-` typed matches `±` (review S8); `$...$`
compared inside; NFKC then `toLowerCase()` with no locale (STRASSE is not
straße - pinned), curly quotes made straight (iOS Smart Punctuation).

**What a fill-in-the-blank question says (#588, v1.8.1):** one rule,
`quizRules.blanksFeedback(right, count)`, pinned by
`quizCallouts.feedback.blanks.cases` and run by the quiz checker. Every
blank right says `right`. Otherwise - wording A, the default pending
Russell - ONE blank says `notRight`, what a short answer says: "0 of 1
blanks are right" read oddly, and the blank's own ✗ Not right already says
which; exactly one right of two or more says `oneBlankRight`, "1 of 2
blanks is right"; any other count keeps `someBlanksRight`. Only `fill` is
affected; the score line ("1 of 1 right on the first try") reads fine and is
unchanged. Rejected: wording B, a sentence of its own for the one wrong
blank ("Your blank isn't right yet") with "1 of 2 blanks are right" left as
it was. "1 of 1 blanks is right" is not a reachable string (one of one is
right). The quiz checker's word audit reads quizRules.ts's `key: "..."`
literals as well as the script's `word("...")` calls, since the script shows
these through `word(feedback.key)` (review F4). Measured: `Quiz One Blank`
(planted by verify.sh) wrong says `notRight`; on the code before this, it
said "0 of 1 blanks are right" and the browser check failed.

The shuffle moves the choices (reading and Tab order follow what is seen;
CSS `order` was rejected, WCAG 1.3.2) with `shuffledOrder(n, Math.random)`
on every load; `beforeprint` puts Markdown order back for ⌘P and
`afterprint` the shuffle; the handout sorts its own copy by `data-choice`.

The score (ruling Q4, right on the FIRST Check): `localStorage`
`plantoir:quiz:<site root path>:<page slug>` = `{v: 1, quizzes:
{"<source slug>#<n>": {hash, firstTry}}}`, keyed by the quiz's SOURCE page
so a transcluded quiz keeps its own entry (review S5); a hash that no
longer matches is ignored; every call in try/catch. Shown after the page's
last quiz once one is answered, with Start again; a quiz shown twice on a
page (two transclusions) counts once, and each copy's ids are its own
(measured on the planted `Quiz Twice`).

**Transclusion (review S5), measured rather than limited:** Quartz copies
the source page's finished HTML into the host, so a transcluded quiz keeps
its own `data-quiz-source`, ids and answers; on `Quiz Host` (its own quiz 1
and `![[Quiz Source]]`'s quiz 1) the two have distinct ids, labels and
radio groups, and the transcluded one is scored as `Quiz-Source#1`. So it is
interactive, not the not-ready fallback the ruling allowed.

### J5. On paper (rulings Q8, 313.7 to 313.9, 325, 342 and 343)

**⌘P, and a page that is not printable:** a quiz prints as its question.
Buttons, feedback, score, answer, explanation, marks and the not-ready line
are hidden; native boxes hidden and an empty ○ (one answer) or □ (select all)
drawn; a blank an empty line.

**A printable page's handout (#511; contract: `printablePages.quizzes`).** A
quiz is a question like the page's others, its choices lettered after the box
(`○ a)`), and the key has its answer and then its explanation, under the
number typed in the heading straight above the quiz, or under the quiz's first
line when it has none. `print.inline.ts`, in `buildHandout`:

- `quizzesOnPaper` runs first, on the copy: it takes each quiz's key out (the
  right choices from `data-quiz`, lettered by `printRules.keyLetters`; the
  answer block the build already wrote for a typed answer; the explanation),
  then removes what a quiz holds back, sorts the choices back to Markdown
  order, letters them and draws the empty boxes. Before the numbering, so a
  heading inside an explanation is never a question of the page's.
- `numberQuestions` gives each question the number typed in its title, or none
  (ruling 342). Plantoir never adds one, so numbers that skip or repeat print
  that way. A quiz or a `question` callout with nothing between it and a
  `### Question 3` heading is that heading's own question and has its number
  (`straightUnder`); one after other words has none, and starts at the margin
  (`.plantoir-unnumbered`). A heading that says only "Question"
  (`noNumberTyped`) prints as typed.
- An answer is named by the question it comes after or sits inside
  (`nearestAbove`): its number, or its first line, a copy that keeps formulas
  and blanks (`firstLineOf`, ruling 343). The first line is what was typed on
  that line in Markdown, so it can wrap on paper.
- One folded box with question labels as headings inside it holds several
  answers (`answersInOneBox`, 340's 6a): each prints under the number typed in
  the box's own heading, a list in it lettered only when that question has
  lettered parts on the page (worked steps keep 1., 2.). Those headings are not questions of the page's. Until
  this the box was one answer that started with a heading, and its number, set
  in that heading's larger type, ran 7 px off the page, so the completeness
  check refused the whole page. `print.scss` now sets a number in a heading at
  the text's size, for any answer that starts with one.
- The quiz's item is lifted with the page's other answers, in page order. An
  explanation's title is never printed, its own ("Why") or the site's default
  (Explain): the answer, then the explanation alone (ruling 325). A folded
  answer's own title still prints (`labels`).
- `stampRoles` still gives callouts INSIDE a quiz no role (M10).
- The Print menu counts `.plantoir-quiz[data-quiz]` as an answer (313.9). A
  quiz that cannot be checked has no `data-quiz`: a number, and no key.
- An explanation nobody has opened is `hidden`, and Mermaid sizes a box by
  measuring its words, so its diagram printed as one large empty box
  (measured, 2026-12-30). `quiz.inline.ts` therefore adds a function to
  `plantoirPrint.prepare` that lays each hidden explanation out unseen, draws
  its diagrams again, and hides it.

**Measured (2026-12-30, headless Chromium, the real transformer, scripts,
styles and print layout, outside the image):** verify's `Quiz Key` (every
kind, no other answers) in all three ways of printing, and `Quiz Printable`;
the same check on the scripts from before #511 fails on every one. What a
student ticked, typed or was shown changes nothing on the paper. **Verified**
by `quiz_check.mjs` step 8b, which reads them, and since rulings 342 and 343 a
page with one Solutions box (`Quiz Solutions`), through
`browser-checks/lib/quiz_on_paper.mjs`.

**Rejected:** naming the right choice by shading or a tick (colour alone, and
the choices printed twice); repeating the whole question in the key (only the
first line of a question with no number is there).

**A blank on paper is about two lines tall, the room above it (#733,
v1.9.1).** The house rule for anything printed (#715, 2026-11-01): a line
carrying a blank students write on is about two lines tall, so a question
that wraps still leaves a full line of writing room above the blank. The
handouts do it with an invisible strut in `\fillin`
(`\rule[-0.2em]{0pt}{2.1em}`); the site does it in `quiz.scss`:

- **⌘P** (print media): the blank's `<input>` gets `padding-top: 1.6em` over
  a `line-height: 1.2` line, `font-size: 1em` (the screen's 16 px floor is
  for iPadOS zoom, which paper does not have), no bottom padding, and a
  1 px BLACK line. Short answers (`.plantoir-quiz-response`) get the same,
  overriding the screen's 44 px target.
- **Print** (the handout): its copy draws each blank as a
  `span.plantoir-quiz-paper-blank` (`print.inline.ts`), which gets the same
  room from a rule OUTSIDE `@media print` — the span exists only on paper,
  and the print layout reads the stylesheet itself whichever way it lays the
  handout out.
- **Why 1.6em.** 2.1em at LaTeX's 1.2em leading is 1.75 lines. This site's
  leading is 1.6, so the same 1.75 lines is 2.8em: 1.6em of room over a
  1.2em line. The room is on the blank, so only the line that carries it
  grows; a question's other lines keep their pitch.
- **Measured** (2026-11-01, Chrome for Testing 155 headless, letter, print
  media, verify's `Quiz Wrapped Blank` — a 16 px question that wraps —
  printed to PDF, rendered with `pdftoppm -r 80` and looked at; "before" is
  the same built page with the previous `index.css`): before, the line
  carrying the blank sat 29 CSS px (24 px at 80 dpi) below the line above,
  against 25.6 (21) for any other line — about one line — and **its line was
  not printed at all**: the print rule drew it in `currentColor` and made the
  colour transparent to hide what was typed, so the line was transparent too,
  from #563 until #733. A short answer printed as an empty 44 px box with no
  line. The handout's span was 1.32em tall: one line. After: 48 CSS px
  (40 px at 80 dpi) from the line above, 1.9 lines; each blank's box is
  45.8 CSS px (2.86em) with a visible black line, the short answer's too.
- **Verified**: `browser-checks/quiz_check.mjs` step 8c, on verify's `Quiz
  Wrapped Blank`. Under print media each blank's line is drawn; the box is
  at least 2.5em tall, with its room above, not below; what was typed is
  not printed. The wrapped question's blank sits on a line after the first,
  at least 1.75 lines below the one above. `checkHandout` asks the same of
  every blank in `Quiz Printable`'s handout, at the moment it prints.
- **Rejected:**
  - a fixed height in px, which would not follow a teacher's font size;
  - room below the blank, since the rule is the room above, where the
    handwriting goes;
  - leaving the screen alone was never in question: `@media print` only, and
    the handout's span is not on any screen;
  - typing empty lines into the page. The printing skill tells assistants
    never to do that, and it now says the site gives the blank its room
    itself.

### J6. Measured (2026-10-17, M4 Pro, macOS 26.6, Chrome for Testing 155)

`browser-checks/quiz_check.mjs` on the verify fixture's `Quiz Playground`
(eight quizzes: every kind, a shuffle, a folded quiz of graphs, code to run
and a picture in choices, graphs and code in explanations), `Quiz Host` and
`Quiz Printable`: every kind wrong then right in the contract's words; an
empty answer never checked; the explanation's TEXT visible after a Check and
its graph drawn; Show answer's badge, and its formula set by KaTeX; Enter in
a box checks it; a folded quiz's title opens with Enter and its content was
inert; Run in a choice does not tick it; Swift (#493) runs in a choice and in a revealed explanation, printing `6` from each (measured after merging #493, the compile through preview.sh's Swift image); answering asks no website and the
site for nothing; the shuffle in 19 orders over 20 loads; print media hides
every held-back part and draws ○ and □; the score kept across a reload and
cleared by Start again, and every quiz still checks with `localStorage`
throwing; five page changes leave one listener set per quiz and one for
printing; the transclusion above; the handout. Light and dark screenshots
read cleanly (marks and badges have dark-mode colours). NOT measured here:
Safari, iPadOS, VoiceOver, the mac preview pane, Netlify (#563's closing
comment lists them as owed).

### J7. Teacher note: "Writing a self-check question"

Start a callout at the left edge with `> [!quiz]` and the question; tick the
right choice with `- [x]` (two or more for select all), or put the answer
inside on its own line under `> > [!answer]-` (one line per `` `____` ``
blank); add `> > [!explain]- Why` for the reason. Separate accepted answers
with ` | `; `3.14 ± 0.01` for a range. Preview and answer each question; one
that cannot be checked is named in the folder problems with its line. The
skill `plantoir-quizzes` (support/agent_guidance) carries the whole of this,
with patterns, for an assistant.

**Rejected** (with the reasons above and in the plan): a ```` ```quiz ````
fence (#511: no maths or graphs inside, and Obsidian shows a code block);
CSS `order` for the shuffle; a frontmatter key (a second switch that can
disagree with the page); a per-page `<script>` (Quartz's SPA head patch, and
a second loading mechanism); patching ObsidianFlavoredMarkdown for every
nested callout (Q1); Python checking answers (one implementation only);
`<label>` around a choice's blocks (Run would tick it); a radio `name` at
build time (a transclusion would join the page's group); one words-and-pages
JSON (the page's script bundles the words, so a file that changes with every
quiz problem would change `postscript.js` too).

**Departures from #563's wording**, recorded so they are not mistaken for
omissions: assets ride every site's shared bundle rather than "only on pages
that use a quiz" (ruling Q2, measured above), and a malformed quiz is a
folder problem with page and line rather than "build fails" (the ruling for
#493: a build is never stopped by one page).

## K. Task boxes students tick (#519, v1.8.1)

A Markdown task list (`- [ ] Bring a pencil`) is drawn by Quartz as disabled
checkboxes. On a class site every such box that is not inside a self-check
quiz can now be ticked by a student, and the tick is kept in that student's
own browser - nothing is sent anywhere, and the teacher's page never
changes. The rules are data in
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`taskBoxes`; Windows inherits all of it with `support/quartz` and the same
build wiring, and owes only a measured look (its `windows` issue).

### K1. The files (all in `support/quartz/`, installed every build)

| File | What it does |
|---|---|
| `plugins/transformers/taskRules.ts` | The rules, pure: `taskItemText`, `taskItemId`, `siteRootFrom`, `taskKey`, `readTicks`. Bundled by `scripts/check_task_rules_against_the_site.py` and run over every contract case. |
| `plugins/transformers/plantoirTasks.ts` | Html stage, wired straight after `PlantoirQuizzes` (`build_site._wire_tasks_transformer`): takes `disabled` off every task box outside a `.plantoir-quiz`, stamps it, and wraps it in a label. The ONLY producer of item ids. |
| `components/scripts/tasks.inline.ts` | Rides `PlantoirMetaLine.afterDOMLoaded` into every page's `postscript.js`: one delegated `change` listener, and the restore on every `nav`. |
| `components/styles/tasks.scss` | Rides `PlantoirMetaLine.css` into `index.css`: Quartz's task-item rules said again for the label shape, the look, where the box sits (K5b, #693), the focus ring, unclickable previews, and the paper ink. |

### K2. The id, the key and the read API

**An item's id is made from its first line AS QUARTZ PARSED IT** (review
F1): Quartz trims the file and runs every text transform before parsing, so
an Obsidian link to a heading (`[[P#Install Steps]]`) is read as
`[[P#install-steps|Install Steps]]`, a link to a website as a Markdown link,
a `%%comment%%` is gone, and a callout's title is given a line of its own -
which also means an item's position in the parsed text is NOT its line in
the teacher's file. The transformer reads the line at the `li`'s position in
`file.value` (the transformed text), takes off the `>` markers, indent, list
markers and box, collapses ASCII white space, normalises to NFC, and hashes
it with `codeRunnerRule.fnv1a` (UTF-16 code units, 8 hex). From the text
alone: adding or moving an item never moves another's tick, `[ ]` → `[x]` in
the file keeps the id, and the same words twice on a page share one tick
(ruling Q5). The ids are stamped on the boxes (`data-task-item`), and that
stamp is the only source: the page's script never derives one, and #545 (My
progress) reads the stamps from the built pages rather than re-deriving ids
from the raw Markdown, which would disagree on every rewritten shape above.
The contract pins each shape against Quartz's own text transform
(`itemText.cases` with `quartzReads`; the checker runs the real transform
and the real parser in the image), and verify.sh 6l reads every case's id
back from the real build.

**The key** is `plantoir:task:<site root path>:<page slug>:<item id>`, value
`"1"` or `"0"`; no entry means the Markdown's own state. `<page slug>` is the
page the item was WRITTEN on (`data-task-page`, stamped at build), so a
transcluded checklist shows and sets its source's ticks, and two copies on
one page stay in step. The shape is a contract case (Russell, #519 comment of
2026-10-16): changing it resets every student's ticks.

**The read API** for #545: `readTicks(siteRoot, pageSlug, itemIds, store)`
→ `{id: true | false | null}`, with `taskKey` and `siteRootFrom` exported
beside it; #545's page imports `taskRules.ts`. A store that throws, or a value
that is neither `"1"` nor `"0"`, reads as `null`.

### K3. The page's script, and Quartz's router

One `change` listener on the document, added when `postscript.js` first
runs - never per page, so changing page never stacks them (the browser check
counts them after five round trips). On every `nav` (first load, a link
followed, Back) every box's `checked` is ASSIGNED, from its tick or from
`defaultChecked`. Never left alone: Quartz's router morphs the new page into
the old one's DOM (micromorph), reusing same-tag elements by position, so a
box can be the previous page's element still holding its tick (#519 plan M5).
The review (F3) found the reuse depends on the page pair - one of nine
measured trips reused inputs - so verify.sh plants `Task Twin A` and `B`,
alike in every element but their items' words, and the browser check first
proves the router reused A's box for B (an expando on the element) before it
trusts that B shows B's state. Must-fail: assigning only when a tick is
stored shows Twin A's tick on Twin B, and the check fails.

Nothing is written when a page loads. Storage refused (a private window, a
blocked site): every box still ticks, and nothing is kept; the task boxes add
nothing to the console (Quartz's own scripts already report the refused
store on every page). A handout printed with storage refused keeps the ticks
made on the page: the print hook (K6) applies only STORED ticks and never
falls back to the Markdown's state - the implementation review (F1) measured
the first version, which did fall back, putting every box back to `_x_` on
the handout and on screen; task_boxes.mjs now prints that case, and it fails
on that version.

Ticking a parent item strikes its nested items through as well, ticked or
not: the strike is on the `li`, as Quartz's own `li:has(> input:checked)`
rule always did. Kept as Quartz's behaviour, and a known limit.

### K4. The label, and what a screen reader hears

The box and the item's inline words, up to the first child that is not
phrasing content (a nested list, a paragraph, a table, a figure, a heading,
a video - review F10), are wrapped in `<label class="plantoir-task-label">`:
an implicit label, so no ids to collide under transclusion. A click on the
words ticks the box; a link inside the words still navigates and ticks
nothing (HTML's activation rule; measured); Tab reaches each box and Space
ticks it, with a 2 px `--darkgray` focus ring. Quartz's own task-item rules
(`li:has(> input[type="checkbox"])`) no longer match a box inside a label, so
tasks.scss says them again for the tight shape and the loose one
(`li > p > label > input`), which Quartz never matched. A box in a link's
preview or a search result shows the page's own state and cannot be ticked
(`pointer-events: none`); it stays Tab-focusable there, and Space toggles it
on screen without saving - harmless.

### K5. The look (ruling Q3, the default pending Russell)

Quartz's box was measured across the 43 colour schemes of
`support/colour_schemes.json`, light and dark: the unticked edge
(`--lightgray`) 1.18-1.52:1 against `--light` everywhere (a control needs
3:1); the ticked fill (`--secondary`) with its tick in `--light` as low as
1.06:1 (before #1195 made a too faint `--secondary` readable, section V); a ticked item's words (`--gray`) 1.76:1 in the default light scheme.
Now the edge and the tick are `--darkgray` with no fill, and a ticked item's
words and the line through them stay `--darkgray`: at least 6.06:1 in light
mode (desert-sandstone) and 12.19:1 in dark. `scripts/test_task_box_contrast.py`
(stdlib, so Windows runs it) holds every colour tasks.scss names to 3:1 (marks)
and 4.5:1 (words) in every scheme; the browser check reads the computed
colours. This drops Quartz's coloured fill.

### K5b. Where the box sits (#693)

**What a teacher saw.** Russell, 2026-10-24, from Safari's inspector: the box
sat high beside its words. His picture's red guides mark the label's 18px
line box and ask for the box centred between them.

**Why.** Quartz's `input[type="checkbox"]` rule (base.scss) sets no
`margin-block`, so the browser's own 3px top and bottom margins lifted the box
3px, and its `translateY(2px)` — written for Quartz's `li > input` shape, not
the `li > label > input` the transformer makes — brought back 2. Measured: the
box's bottom 1.00px above the baseline at every size, and its centre 3.37px
high of the capitals' middle at 16px (0.55-5.03px across the sweep below);
4.02px on a printable page under print media (`print.scss`'s 10.95pt) and in
the handout's frame.

**The rule** (`tasks.scss`, outside `@media print`, so paper gets it too;
quizzes' boxes untouched):

```scss
input[type="checkbox"].plantoir-task {
  font: inherit;
  margin-block: 0;
  transform: none;
  vertical-align: baseline;
  vertical-align: calc(0.5cap - 8px);
}
```

The box's centre lands on the middle of the WORDS' capitals: `cap` is their
cap height, so it holds for every font and size. `font: inherit` is what makes
it the words' cap height and not the control's 13.33px default. 8px is half
the box, which Quartz's base.scss makes 16px square at every font size (the
UA's border-box; `font: inherit` does not change it) — so the 8px follows the
pinned Quartz, and the browser check asserts 16px so a Quartz that changes it
fails with that message rather than as a half-pixel drift.

**Measured** (2026-10-31/11-01, M4 Pro, macOS 26, Chrome for Testing 155 and
WebKit `WKWebView`; tight and loose lists planted in the verify site; 12, 14.4,
16, 17.92, 20 and 24px in system-ui, Georgia, Verdana and Times New Roman;
screen and print media; 49 boxes per run). The two engines agree to 0.02px.
"Off" is the box's centre against the capitals' middle, from a zero-width
probe of height `1cap` set on the baseline after the box — and canvas's
`measureText("H").actualBoundingBoxAscent` equals `1cap` to 0.01px in every
case, so the probe is not measuring the rule against itself.

| CSS on the box | Bottom vs baseline at 16px | Centre vs capitals' middle | Verdict |
|---|---|---|---|
| A: Quartz's (before) | 1.00px above, every size | 0.55-5.03px high (3.37 at 16px) | the fault |
| B: `margin-block:0; transform:none; vertical-align:baseline` | on it (0.00) everywhere | 4.03px high to 0.72px low | what the title asked; still 2.4px high at 16px, the fault in the picture |
| C: `vertical-align: middle` | 3.8px below | 1.05-2.57px low | rejected |
| D: `calc(0.375em - 8px)`, fitted to the system font | 2.0px below | 0.14-1.05px high; Times 1.0px off the label's centre | rejected: a constant fitted to one font |
| **E: B plus `font:inherit; vertical-align:calc(0.5cap - 8px)`** | 2.36px below (0.73px above to 4.02px below across the sweep) | **within 0.02px, every font and size, both engines** | **shipped** (Russell's ruling) |

**Where `cap` is not known** (Safari before 17.2; iPadOS likewise) the second
declaration is dropped and the first stands: B, the box's bottom on the
baseline. Measured with a `calc` naming an unknown unit, in both engines: the
bottom 0.00px from the baseline everywhere, the centre up to 4.03px high of the
capitals. Acceptable as a fallback — it is what the issue's title asked for,
and better than Quartz's in every case. Quartz's own pipeline keeps the pair:
compiled through its pinned sass 1.79.4 and lightningcss 1.29.2 with its
Safari 15.6 target, the output is `vertical-align:baseline;vertical-align:calc(.5cap - 8px)`, in that order.

**A side effect, accepted:** a task row is now as tall as an ordinary list
line — 29.59 → 25.59px at 16px. The browser's 3px margins had been stretching
it. Keeping the old height would mean adding the margin back on purpose.

**Rejected also:** a `translateY` nudge (it drifts with font size, which is
how Quartz's came to be wrong here); an `inline-flex` label with
`align-items: center` (it centres on the whole block, so an item that wraps
puts the box between its lines).

**No build_site.py change.** `install_quartz_additions` runs in the ALWAYS
section and copies any file whose bytes differ, so every existing course folder
picks the new tasks.scss up on its next build — a build in the CURRENT image.
Until #746 (v1.9.2) a deploy whose pages had not changed did not build at all,
or built in the folder's old workspace, so this reached no redeployed site in
1.9.1: [05 → "Which toolchain built a site (#746)"](05-build-pipeline.md#which-toolchain-built-a-site-746).

**Gated** by `browser-checks/task_boxes.mjs` (in verify.sh, Chrome only):
step 1c reads every box on Task Fixture (tight, callouts included), Task Loose
(a loose list, planted by verify.sh for this) and Task Printable, on screen and
under print media, and fails a box that is not 16px tall or is more than 0.5px
off the capitals' middle; step 10 does the same INSIDE Paged.js's handout
frame, which re-parses the stylesheets. Against the old tasks.scss (copied in
and restored) verify.sh failed only this check, on all seven places: −3.37px
on screen and under print media, −4.02px on the printable page under print and
in the handout's frame. With the rule: at most 0.01px on screen (29 boxes on
Task Fixture, 2 on Task Loose, 3 on Task Printable), 0.02px on the printable
page under print and in the handout's frame, every box 16px. These sizes are
gated in Chromium only; their WebKit numbers above were measured once. (A tick
surviving a reload is a row of the rendered check in both engines, R.) The paper step (K6) had to change with it: its box finder scanned each
word's tall pdftotext box from the TOP, and with rows 4px shorter it found the
previous item's box (the unticked box read the ticked one's 62 inked pixels
though the PDF draws it empty, checked by rendering it); it now scans from the
word's middle up.

### K6. On paper: the ink

With the browser's "background graphics" off (its default), Quartz's ticked
box printed as an EMPTY box with a green edge (#519 plan M7; measured again
here in light mode): the fill and the white tick drawn on it are both
backgrounds or light-on-fill. Whatever paper shows, a print style was owed:
under `@media print` the box is an outline and the tick a stroke, both in
`--darkgray`. A page that is not printable keeps the dark theme's colours on
paper, where `--darkgray` is light: measured, no edge darker than 200 of 255
- the box and tick all but vanished while Chrome darkened the words beside
them - so in the dark theme they print in `#4e4e4e` (Quartz's light-theme dark
grey, 8.5:1 on white). The browser check prints `Task Printable` and `Task
Twin A` in both themes with `Page.printToPDF` (backgrounds off), renders the
PDF with poppler's `pdftoppm`, finds each box by its inked sides, and counts
the ink inside: 50-66 dark pixels inside a ticked box, 0 inside an unticked
one (60-66 and 0 again after #693 moved the box; the finder now scans from
each word's middle up - K5b); with the print block taken out, 0 inside the ticked box and the
unticked box not found at all. Safari is not measured (no headless Safari
here; recorded as owed).

**What paper shows (ruling Q1, the default pending Russell):** the boxes as
the student ticked them, on ⌘P and on the handout - Russell's #519 comment
of 2026-10-13, the same rule as a runnable block printing the student's
edits (DECISIONS 8). Both copy the live page, so the ticks travel for free
(plan M6); the script also pushes a `plantoirPrint.prepare` hook that
restores the ticks once more just before the handout is built, because a
handout opened from Plantoir's preview (`#plantoir-print=`) starts inside
the same `nav` as the page and, with no other hook awaited first, would copy
the boxes before tasks.inline's own `nav` listener had run. The hook applies
only stored ticks (a first load already shows the Markdown's state), so with
storage refused it changes nothing (review F1). Measured: tick
the first item and untick the teacher's `[x]` on the second of `Task
Printable`, then Questions only - the handout's boxes read `x__`, as the
page did (the Markdown's state is `_x_`). Rejected for now: the Markdown's
state on paper (the issue body; #545's note of 2026-10-16) - it would need a
beforeprint/afterprint restore from memory (re-reading storage loses the
ticks when storage is refused) and a reset in every copy print.inline.ts
makes; if Russell chooses it, #545's own page is the one exception.

### K7. Byte identity, restated

Every page with a task item outside a quiz changes: `disabled` removed, a
class and two data attributes, the label. Measured on EXC2O against
`origin/dev` 20e19be58, both builds from the same planted course: 190 of 316
pages byte-identical once Quartz's own build-to-build variance is set aside
(the random `<ul class="overflow">` ids, build-time `<time datetime>`, and the
order of tag-list entries sharing a date); the 120 pages that hold a task item
changed (+33,411 bytes in all, +6,255 gzipped); the other 6 differ only in
that variance. Every site's two shared bundles grow, measured again at the branch's head
against `origin/dev` c4cffb977 (after #585): `postscript.js` 163,996 →
165,912 bytes (+1,916, on verify.sh's EXC2O fixture site; gzip 55,947 → 56,528) and `index.css` 71,601 → 73,127
(+1,526; gzip 12,772 → 12,952), #588's few bytes included. (The first
measurement, +1,696, was taken before the print hook.) A page with no
task item outside a quiz is untouched by the transformer, which returns
without changing the tree.

### K8. Measured, and rejected

Measured (2026-10-18, M4 Pro, macOS 26.6, Chrome for Testing 155, the verify
fixture): `browser-checks/task_boxes.mjs` - the Markdown's state and nothing
written on load; the contract's exact key with `"1"`, an untick of `[x]` with
`"0"`, both kept across a reload; the words, a link, Tab and Space; a
transcluded copy setting its source's tick, both copies in step; five round
trips and one change listener; the twins; a tick kept under another text's id
ignored; a not-ready quiz's 18 boxes still disabled and unstamped; storage
refused; the look; the ink above. verify.sh 6l: 266 boxes on 121 pages
tickable and stamped, ids as the contract says (a callout, rewritten links, a
comment, CR LF).

Rejected: Quartz's own `enableCheckbox` (it rewrites every checkbox on a
page, the quizzes' inputs among them, and keys a tick by position - plan M2);
an id from the item's position or a per-page occurrence number (Q5); ids
re-derived from the raw Markdown by Python (F1); a per-page JSON of ids now
(#545 may add one, reading the stamps); a `window.*` read API (scripts are
bundled separately, their order is not a contract); a `storage` event
listener for another open tab (its cost against a rare case - that tab
catches up on its next load).

**The guidance, and its lint.** Every page that said the boxes cannot be
ticked was rewritten (the 90 showcase pages, 37 other paragraphs), and
`.claude/skills/example-content/lint_payload.py` fails a payload that says
so: a phrase list (read-only, printed/not interactive, not clickable, do not
save, does nothing...) within reach of a box, and a rule for paraphrases - a
sentence naming a box, checklist, tick or click that says nothing is
recorded, saved or stored, or that the site records nothing - read with the
lines joined, so a wrapped phrase is found. Still missed: a claim worded with
none of those words ("the boxes are only for show"), or one that says
nothing carries over between visits. It also misses "ticks are not saved
anywhere" and "your browser keeps nothing", and it can flag a true privacy
sentence ("nothing you click is recorded against your name") - a payload
that says so should phrase it another way (#519 fixes review R2).

**Teacher note.** A checklist on a class site is one each student ticks for
themselves; the ticks stay in that student's browser and nobody else sees
them. Change an item's words and every student's tick on it clears; ticking
`[x]` in the file only changes what an untouched box shows.

## L. My Progress (#545, v1.8.2)

One page per section, **My Progress**, for the student alone: how many of the
task boxes under each page's success-criteria heading they have ticked (#519
keeps each tick in their own browser), page by page, grouped by the class that
first linked the page directly. Nothing is sent anywhere. The rules are
`contracts/shared-rules.json` → `myProgress` (and `myProgressBuilt` for the
trail line); this section says how it is built and why. The Course
Settings switch and list of headings are `myProgress.settings` (#595;
[`08`](08-course-config-reference.md)); the page on paper is L8 and
its two menus L9 (#595).

### L1. The files

| File | Runs | Does |
|---|---|---|
| `scripts/my_progress.py` | the build, BEFORE Quartz | the gate, the page, Key Links, the plan, the marker line |
| `support/quartz/plugins/emitters/progressRules.ts` | three bundles | `normalisedHeading`, `countedItems`, `buildManifest`, `rollUp`, `pinnedOrder` — pure, no DOM, no Node |
| `support/quartz/plugins/emitters/plantoirProgress.ts` | Quartz, as an emitter | `public/progress-manifest.json` from the built trees |
| `support/quartz/components/scripts/progress.inline.ts`, `styles/progress.scss` | the student's browser | the totals and the tables, riding `PlantoirMetaLine` as the task boxes do |

`build_site.py` wires the emitter (`_wire_emitters_index`,
`_wire_progress_emitter`: straight before the assets line, `Plugin.Assets()`
or since #901 `Plugin.PlantoirAssets()`), calls
`_prepare_my_progress` right after `_visible_places`, and pins the page in the
sidebar (`pin_my_progress_in_sidebar`) — all in the ALWAYS section, so an
existing section gets it on its next build. `Dockerfile` bakes
`my_progress.py`.

### L2. Gate → plan → emitter → script, and why four steps

- **The gate (Python, before Quartz).** `include_my_progress` (read EXACTLY as
  `include_curriculum_coverage`, through the same `_resolve_section_switch`:
  a boolean or a per-section map — ruling F4), no page of the teacher's own
  called My Progress at the top of the site (in any case — on a file system
  that ignores case ours would replace theirs; F5), and at least one page
  students can see with a task item in a success-criteria section. Read line
  by line from the build's copy, code and `%%` masked; it never makes an item
  id. Otherwise: no page, no Key Links entry, no manifest.
- **The plan** (`quartz/plantoir_progress.json`, every build, sorted keys):
  the normalised headings, the words, the visible dated classes in the date
  pass's order, `firstClassOf` (page → class), and the pages the gate read as
  qualifying. Written even when the page is off, so a page switched off or no
  longer earned is gone on the next build.
- **The emitter.** A preview is ONE `quartz build --serve` process, so a
  Python pass after the build would never run there; Quartz 4.5.0 re-runs an
  emitter with no `partialEmit` with every page on each rebuild, so the
  manifest follows the teacher's edits. It reads the trees after every
  transformer — each box already carries `PlantoirTasks`' stamp, the ONLY
  producer of item ids (#519 review F1) — and before rendering, so a
  transcluded checklist is still a placeholder: a tick counts on the page the
  item is written on. It skips `publish: false` pages itself (a rebuild hands
  it every page — F8). Where its reading and the gate's disagree it prints a
  `plantoir: note:` line (`myProgress.notes`, F3): a page the gate expected
  and the site found nothing on is not listed (`gateSaidYes`); a page the site
  found items on that the gate missed is listed and says so (`gateSaidNo`),
  or — when the gate found nothing anywhere, so there is no page — says the
  section has no page because of it (`gateSaidNoNoPage`), so a dropped tick
  is never silent. **Where the two readings must agree**, the contract has a
  case both run (since the fixes round: a list four spaces in is code, an
  HTML comment counts nothing, `&nbsp;` in a heading is a space, a box whose
  words begin on the next line counts once); the three shapes they still
  read differently — a heading written in HTML, a task line inside `$$`, a
  callout whose title holds `[!quiz]` — are `myProgress.knownLimits`, and
  the note fires on each (#545 implementation review 3, measured). The
  in-image check runs Quartz's Latex too, so "the site's reading" is the
  site's whole pipeline. The plan is
  read afresh on every emit (once per build, not per page): a cache keyed on
  the file's time missed a plan written twice in one millisecond, measured in
  the check.
- **The script.** On every `nav`, on the page holding
  `[data-plantoir-progress]` and never in a preview popover: fetch the
  manifest (`no-cache`), read ticks with `taskRules.readTicks` (imported, not
  a `window` global), draw with `textContent` only. An item is done when
  ticked, or untouched and written `[x]` (Q5). A generation counter drops a
  late fetch. A manifest that cannot be read (a folder site opened from disk)
  shows `words.unreadable`.

**Grouping is the date pass's own claim rule.** `_first_linking_classes` is
now ONE function for the date pass, the links checklist's `datedByTheBuild`
and My Progress (each carried its own copy of the loop until #545): visible
dated classes earliest first, direct links only. A class page's own items go
under itself; everything else under Other pages, last. Tables are
`<unit word> N`; a club (numbered scheme) gets ONE table named after its class
folder (ruling F6 — one table per meeting would be tables of one row each).
The words "Meetings" in the ruling's example would need English plurals of
the teacher's word; the folder's name is the teacher's own and is already in
the sidebar above the page.

**The page is written after every link reader.** `_prepare_my_progress`
runs after `_visible_places`, the date passes, the coverage map and the links
checklist, and the content folder is made afresh on every build, so none of
them ever meets the page and the app never lists it as the teacher's. That is
why there is no `_is_progress_page_name` structural check: the plan's version
of one would have dropped a teacher's own page called My Progress from every
link reader (F5). The page has `publish: true`, `excludeBacklinks: true`, no
link of any kind — and **no text**: its one element is empty, carrying the
placeholder and the unreadable sentence as attributes (the styles show the
placeholder until the script draws, `:empty::before`). Quartz's ContentMeta
draws its date line and reading time only for a page with text, so the page
shows no date (Russell's Q6, #545 implementation review 5; the coverage map,
by contrast, does show one). Removing `created:` would not have done it, by
the site's settings rather than measured: `CreatedModifiedDate` falls back
to the file's own time (its `filesystem` priority). Measured: no `content-meta` in
the built My-Progress.html.

### L3. The sidebar pin

The sidebar is drawn in the browser (`explorer.inline.ts`: folders that do not
expand, then those that do, then files), so My Progress would come last. The pin puts it directly after the class
folder: the SECOND entry on a site whose class folder sorts first (All
Classes does), third in a club whose `Resources` sorts before `All
Meetings` — accepted as measured (#545 implementation review 7).
`pin_my_progress_in_sidebar` adds, once, an import of `pinnedOrder` and one
data line (`const PLANTOIR_MY_PROGRESS_PIN = {"slug": …, "after": […]}`,
rewritten on every build), and loops over
`pinnedOrder(orderedTopLevel, PLANTOIR_MY_PROGRESS_PIN)` — NOT a reassignment:
`orderedTopLevel` is a `const`, and esbuild rejects assigning it (review F1;
the real build of the preview compiles the pinned script). An empty slug
moves nothing. A script of another shape is said and left alone; the page
then sorts last. `patches/explorer.inline.ts` is unchanged: an every-build
edit reaches every existing section without a new image patch.

### L4. Byte identity

Measured 2026-10-19 on EXC2O, `origin/dev` 8e068c210 against this branch, both
builds from the same planted course (Progress Fixture plus one Other page):
every site's `postscript.js` 165,233 → 170,037 bytes (+4,804; gzip 56,312 →
57,872, +1,560) — the page's script, `pinnedOrder` and the pin's data line —
and `index.css` 73,127 → 74,376 (+1,249; gzip 12,962 → 13,195, +233). A
section that qualifies gains `My-Progress.html` (24,436 bytes) and
`progress-manifest.json` (1,089 bytes for two pages), and of 301 other pages
only **`Key-Links.html` and `index.html`** change — the front page transcludes
Key Links — once Quartz's own build-to-build variance is set aside (the
random `<ul>` ids, `<time datetime>`, and tag and folder lists ordered by
file time), plus `contentIndex.json` and `sitemap.xml`. A section that does
not qualify gets neither the entry nor the page, so — by the same diff —
no page's HTML changes at all: the sidebar is drawn in the browser (not
built separately; the two shared bundles above are the whole difference). The coverage-map goldens, `PAYLOAD_CONTENT_HASH`, check_baked's
other files and the section fingerprint do not move.

### L5. Measured, and rejected

Measured (2026-10-19, M4 Pro, macOS 26.6, Chrome for Testing 155, a copy of
the example course built by `preview.sh --build-only`):
`browser-checks/my_progress.mjs` — My Progress second in the sidebar, directly
under All Classes, and Key Links' first bullet; the fixture's row (four
items, one the teacher wrote `[x]`) 1 / 4 on a fresh profile under "Unit 1,
Day 2" in the Unit 1 table, every table closed, the hint shown, no box and
no date line on the page; 3 / 4 after two ticks by mouse and the site's own
navigation; 3 / 4 after a reload; 2 / 4 after an untick and Back; 1 / 4 with
the site's storage cleared; every total equal to the manifest's
with the browser's ticks, with another qualifying page (a teacher's `[x]`
under Other pages) beside it; nothing on the console. Must-fail, by copy and
restore: the pin's slug emptied in the built `postscript.js` (the sidebar
check fails), the script's `nav` listener renamed (My Progress never draws);
in the rules, the section's closing rule, the dedupe, the `[x]` default and
the pin each fail their contract cases in the image's check; in Python, the
Key Links guard, the gate's quiz guard, a case-sensitive own-page check and
the `const` reassignment each fail `test_my_progress.py`; in the fixes round,
the Key Links guard matching `[[My Progress Journal]]`, the gate's
indented-code, HTML-comment, `&nbsp;` and next-line-words rules, a console
line saying "script", and the check run without Latex each fail their test. None of the 39
example payloads qualified when this was built (104 headings matched, all
over tables). Since #878 (2026-11-13) one does: GLC2O's seven task pages
each close with tick boxes under `### Success criteria`, so a course made
from GLC2O builds the page (measured with
`my_progress.page_has_counted_items` over every page of every payload:
GLC2O's seven, its task template, which is held back and so not counted on
a site, and no other). The other 38 build none until their pages say so.

Rejected (`myProgress.rejected`): a Python pass over `public/*.html`; ids
re-derived from the Markdown; a transformer that stamps counted items; a
`window.*` read API; a `storage` listener; editing `patches/explorer.inline.ts`;
hiding the page from the sidebar (Russell put it second); one table per
meeting; a fixed-name structural check.

### L6. The sidebar link's look, and each row's items (#602, #603, v1.8.3)

**#602.** The pin (L3) puts My Progress among the top-level FOLDERS, but
Quartz drew it as a page (`--dark` at 0.75 opacity, grey beside All
Classes). It is now DRAWN as a folder title: `pinnedOrder` hands the moved
entry back dressed as a folder (`isFolder` true, no children, the page's own
slug kept — Quartz's node would otherwise work out a folder's `/index` slug
and the link would go to `/My-Progress/`, not found, measured), so the
sidebar's own `createFolderNode` draws it: the same wrapper and
`a.folder-title` as All Classes, no chevron or fold since its name is not
one that expands. Quartz's own rules then decide its colour at rest, under
the mouse and on its page; nothing of ours styles it. REJECTED (build 3, on
Russell's and the director's ruling): a rule in `progress.scss` imitating
the folder-title look — Russell saw its colour stick on his Mac after
leaving the page. Measured before and after, Playwright's WebKit 2359 and
Chrome for Testing 155, clicking My Progress then All Classes from a fresh
load and from a page reached by the site's own navigation, at 0 s and 2 s:
the old rule did NOT stick (no `:focus`, no `:visited`, no lingering
`.active`; at 0 s Chrome only shows the 0.2 s colour transition); after the
change the entry carries exactly All Classes' class and attributes. No
`patches/explorer.inline.ts` or `build_site.py` edit.

**#603.** Every level folds, and every level is closed on load (Russell: no
exception): a unit's table, then one level per class — its name and the sum
of its pages' counts, as a unit's summary carries the unit's — then each
page's row, whose name is the summary of a list of its items: a box-like
mark (ticked or not, with `words.itemTicked` / `words.itemNotTicked` for a
screen reader; no box to tick), then the item's words as a link to the page
at its success-criteria heading. All are `<details>`, so a plain click on a
marker, or Enter or Space, opens one level; a click on a page's name still
follows its link (an interactive element in a summary does not toggle it).
**Option-click** on any marker, as in the Finder, opens or closes that
level and every level inside it (one `onclick` on the placeholder).
Option-click on a page's NAME is left to the browser, which may download
the page (Safari does): the name is a link, and a link behaves as one
everywhere else on the site — reviewed and left on purpose (#603 review 4).

After Russell's smoke test of the branch: every count — the totals at the
top, each unit's, each class's and each page's — sits in a pill (Quartz's
tag-chip look from search.scss: `--highlight` behind, 8px corners, regular
weight, `--darkgray`), so a bold title and its count no longer run
together; an item's words are body text (regular weight, `--darkgray`, no
chip) while still a link to its heading — readability chosen over
consistency with the page's name, which keeps the link look, knowingly.
**Which levels are open is remembered** per site in this browser, beside
the ticks: `plantoir:progress-open:<site root>`, a JSON list of open levels
(`unit:`, `class:` and `page:` names), written on every `toggle` (caught on
the way down, once per placeholder) and read on every drawing, so a return
by the site's links, Back or a reload finds every level as it was left; a
first visit, or storage refused, finds them all closed. Never sent anywhere.
Measured in the browser check: a unit, class and row opened, then the
sidebar's My Progress link and a reload — all three still open; must-fail by
copy and restore with the restore line, the pill class and the item rule
each broken in the built files.

The words come from the BUILT page, in the emitter, never from the
Markdown: the `<label>` PlantoirTasks wraps around each stamped box,
spaces collapsed, a footnote's mark left out ("a source[^1]" lists as "a
source", #603 review 2) (`myProgress.sections`, `shown`). Maths is the one
exception, measured: Quartz's KaTeX writes HTML only (`output: "html"`),
every glyph `aria-hidden` and in drawing order (x² reads "x2", a fraction
its denominator first), with no copy of the TeX — so each maths element is
listed as the TeX between its `$` signs, taken from the item's own line in
`file.value` (the line PlantoirTasks made the id from, its code spans
taken out first so `` `echo $HOME` `` is never read as maths — #603
review 1, its contract case and must-fail), and only when that
line hashes to the box's own stamp and holds as many maths spans as the
label draws; otherwise the glyphs (a box whose words begin on its next
line has no maths on its first line, so its maths shows as glyphs — a
note, accepted on review). Listing maths as the TeX the teacher wrote,
rather than drawn, was accepted on review. The anchor is the heading's id as the
built page has it (`anchors`). `rollUp` now also answers each item
(`ticked`), so the list and the count are one reading. Rejected: a new
stamp on every box (more bytes on every page with a task item, and an
edit to #519's transformer), reading MathML annotations (none are built),
carrying HTML in the manifest (the page draws with `textContent` only),
a fetch of each page (the manifest already holds what is needed).

Measured 2026-10-19 (M4 Pro, macOS 26.6, Chrome for Testing 155), EXC2O
with the verify fixture planted, `origin/dev` e988f99de against this
branch: `postscript.js` 169,936 → 171,789 bytes (+1,853; gzip +539),
`index.css` 74,461 → 76,525 (+2,064; gzip +278), `progress-manifest.json`
1,094 → 1,385 for two pages (+291); `My-Progress.html` unchanged; no other
page's HTML changes once Quartz's random list ids, `<time>` and its
time-ordered tag and folder lists are set aside. `browser-checks/
my_progress.mjs` adds: the link's computed colour, opacity, weight and face
equal All Classes' in light and dark (`saved-theme`), and colour and
opacity under the mouse (a broken slug fails both — re-proved on review),
another top-level page still at 0.75; every level closed on each drawing;
each class's count the sum of its pages'; a plain click opening a unit
alone, Option-click opening it and everything beneath with the items
shown (`checkVisibility()`: rows opened inside closed classes read 0
shown, proved by copy and restore), and closing them all again; the fixture's row listing its four
items with as many marked as its count (1, 3, 2 across the run), each
the manifest's words and tick and a link to its heading, and one click
landing there. Must-fail by copy and restore: the old `progressRules.ts`
under the new contract cases (32 failures in the image's check); in a
built site, the rule's slug changed (the look fails in both themes), the
selector unscoped (another page's 0.75 fails), the manifest's anchors
emptied (the item links fail), and Option ignored in `postscript.js` (the
Option-click fails); the check against the old build fails every new
assertion.

Russell's later rounds on the branch: an item under a SUB-heading inside
the section carries that sub-heading's words as `group` (the nearest deeper
heading at the page's top level, read off the built tree in `countedItems`;
the count is unchanged), and the row shows each group once, bold in the
page's text colour, above its items — measured on the fixture's two
sub-headings, must-fail with the old rules (contract case) and with the
labels drawn as items (browser check). The totals' rows are spaced so their
pills do not touch. Bold words and code inside an item's text are NOT kept:
that would carry formatting runs beside every such item's words in the
manifest for a small gain — left as plain words, on purpose. The browser
check holds the entry to All Classes' look after leaving My Progress by the
sidebar, and to All Classes' shape (#602 above).

### L7. A link to a heading lands on it (#604, site-wide)

Not a My Progress rule: any link with a `#heading`. The browser scrolls to
the heading as soon as the page is laid out, before the runnable code's
editors, diagrams, maths faces and pictures above it take their size;
Chrome re-anchors later, Safari and Arc do not (ICS3U: 1,706 px short at
+1 s). And, until #611 (section O), the sidebar smooth-scrolled its
current entry into view, which on a long sidebar dragged the window too
(measured in the check: without the fix the heading ended 4,291 px below the
window's top). `headingAnchor.inline.ts`
(riding `PlantoirMetaLine` with the other scripts) scrolls to the heading
again, at once rather than smoothly, whenever the page's column changes size
(a ResizeObserver — the one settle signal every late piece shares), when the
faces are ready, and whenever something other than the reader moves the
window off it; it stops at the reader's first wheel, touch, key or press, at
the next page, or after an 8-second cap, and does nothing with no hash.
Rejected: a fixed delay; waiting on each engine's own signal (the code
runner, diagrams and maths each signal differently, and pictures not at
all). `browser-checks/heading_anchor.mjs`, on verify.sh's Anchor Fixture
(eight runnable blocks above the heading), with Chrome's own re-anchoring
off (`overflow-anchor: none`, which Safari never had): the heading at the
window's top once settled, five runs out of five; a reader who scrolls up
at once is left there. Must-fail: the script's listener disabled in the
built bundle.

### L8. The page on paper (#595)

My Progress prints as it stands, under the browser's own Print command: it is
not a `printable: true` page, so #501's block (F9) takes the sidebars away and
nothing else changes. Measured 2026-12-25 (M4 Pro, Chrome for Testing 155,
EXC2O with Progress Fixture, background graphics off): in the light theme
everything was already right. In the DARK theme the words were darkened by the
browser for white paper, but each item's box was an edge, which it never
darkens: no edge darker than 200 of 255, so a ticked and an unticked item
differed by a faint tick and a strike-through alone. `progress.scss` now gives
the marks, their ticks and the strike-through #4e4e4e there, as `tasks.scss`
does the page's own boxes. REJECTED: opening every level for paper (the
paper would then not be what the student sees, and a course's whole list is
many sheets); a Print button (nothing on the page needs one).
`browser-checks/my_progress.mjs` prints it in both themes, open and closed:
every word shown is on the paper whole, nothing from a closed level is, and
each mark is in ink with its tick inside it only when ticked. The reading of
a box's ink is `browser-checks/lib/paper_ink.mjs`, shared with
`task_boxes.mjs`. Must-fail: the four dark marks, before the rule.

### L9. The two menus (#595; ruling 230.5, 2026-12-25)

"Unit: All Units" and "Dates: All Dates", under the page's first sentence:
the browser's own `<select>`s and date boxes, so each browser opens them its
own way. `myProgress.filter` holds the words, the rule and the cases.

- **One manifest, cut down, drawn by the same code.** `keepChosen` in
  `progressRules.ts` answers a manifest with only what the menus leave, and
  the page draws that one, so the totals, each count and the tables cannot
  disagree. Only `.plantoir-progress-results` is drawn again on a choice; the
  menus stay put, so the keyboard's place in them is kept.
- **A class's day is the first ten characters of its date**, never moved to
  the student's time zone; "last 7 days" ends today where the student is.
  Other pages have no class, so they show only with both menus on All.
- **The course's own word** ("Thread: All Threads") is filled in by the build
  (`my_progress.words_for`), its plural included, and travels in the
  manifest's words. A club's word is empty: no unit menu, and a sentence for no
  matches that does not name one.
- **Custom Dates opens on the first and the last class on the page**, so
  no class disappears before the student has set a day; Other pages, which
  have no day, do.
- **The totals, or the sentence in their place, are one `role="status"`** that
  stays put while its content changes, so a screen reader says the counts a
  choice changed and not the tables under them.
- **The choice is not remembered; which levels are open still is.** A level the
  menus leave out is not drawn, so `rememberOpen` keeps its earlier answer
  instead of reading "not open".

On paper the menus print in the browser's light look (`color-scheme: light`
under `@media print`): in the dark theme they printed as grey words on a dark
block (seen, 2026-12-25).

## M. Pictures laid out before they scroll into view (#609, v1.8.4)

In Safari, a long page with pictures jumped while it was scrolled: the text
below each picture was shoved down by the picture's whole height, once per
picture, with one frame of an unpainted band where the picture had opened.
On a page of screenshots that reads as the page jittering or flashing. It is
long-standing upstream Quartz behaviour, not anything Plantoir added (the
sidebar, the table of contents, the search panel and Safari 26's top-colour
sampling were all measured still: 0 frame-to-frame change).

### M1. The cause

Quartz v4.5.0's own `quartz/styles/base.scss:522` gives every picture
`img { content-visibility: auto }`. That puts each `<img>` under size
containment with no `contain-intrinsic-size` length, so a picture off screen
is laid out at ZERO height. WebKit makes a picture "relevant" — gives it its
real height — only when its zero-height box reaches the window, and in the
next rendering update everything below it moves down by that height
(290–734 px on the pages measured). WebKit 26.6 ships with scroll anchoring
OFF (`CSSScrollAnchoringEnabled = 0`, read from `WKPreferences._features`),
so nothing absorbs the shift. Chromium does the same layout, but further
ahead of the window and with scroll anchoring on, so there it happens out of
sight. Later passes over the same page are calm, because
`contain-intrinsic-size: auto` remembers each size once laid out — which is
why the jump shows on the first scroll through a page.

### M2. The fix

`support/quartz/components/styles/pictures.scss`, one rule:

```scss
html body img { content-visibility: visible; }
```

carried by `PlantoirMetaLine.tsx`'s `concatenateResources` exactly as
`figures.scss` and the sidebar marker are (F1), so it reaches every page's
`index.css`, folder and tag pages included, and changes no page's HTML. It is
**global, not gated**: Quartz writes one `index.css` for every page, so a
style is global by construction, and every page with a picture needs it. The
selector is three types long because this stylesheet lands BEFORE
`base.scss` in `index.css` and must win by specificity (0,0,3 over 0,0,1) —
do not shorten it. Print already forced the same (`print.scss`'s
`html.plantoir-printable img` and `print.inline.ts`'s frame rule); those stay,
so print does not depend on this file.

### M3. Measured (2026-10-21, M4 Pro, macOS 26.6)

A real WKWebView in a window with trackpad-style momentum (composited
frames), Playwright 1.63 WebKit 26.6 (build 2359) and Chromium (1243) at
1440 × 860, on a live 15-picture page (Your First Playground), scrolled fast:

| | WebKit down | WebKit up | Chromium down | Chromium up |
|---|---|---|---|---|
| Quartz as shipped | 5 jumps, 1,543–1,772 px, largest 482 | 11 jumps, 3,716 px, largest 734 | 0 | 0 |
| with the rule | 0 | 0 | 0 | 0 |

On a 2-picture page (Variables and Data Types) the page's height grew
8,530 → 9,060 → 9,590 px during one scroll; with the rule it is 9,590 from the
first paint. Cost, five runs each: first paint and load unchanged within
noise in both engines; WebKit's longest frame fell from 37 ms to 19 ms (the
relayouts WERE the long frames); Chromium flat at 17–19 ms. Chromium's pixels
do not change: the only differences are a page height that is right from the
first paint (its scrollbar thumb stops creeping) and off-screen pictures
painted early.

Re-measured on the fixture verify.sh builds (Picture Fixture, two pictures,
three runs each, the same wheel scroll): WebKit 1 jump of 1,800 px down and 2
up (2,000 px) before, 0 and 0 after; Chromium 0 both ways before and after,
its page height growing 5,441 → 7,241 px mid-scroll before and constant at
7,241 after.

### M4. The check

`browser-checks/picture_heights.mjs`, in Chrome for Testing like its
neighbours, on verify.sh's planted **Picture Fixture** (two of the #499
hazard pictures about thirty paragraphs apart, one sized `|600` — Quartz
writes `width="600" height="auto"` — and one bare). It waits until both
pictures' bytes and the faces have arrived and the page's height has held for
a second, then asks: each picture well below the window (or the check could
not fail), each with a height above 0 BEFORE anything is scrolled, and
neither the page's height nor any picture's changing as each is scrolled to.
Chrome is enough because the zero-height layout is the same in both engines;
only whether the shift can be SEEN is WebKit's, so it stays Chromium only in
the rendered check's table too (R). Must-fail, by copy-and-restore of `pictures.scss` with
its rule taken out: red three runs out of three (`plantoir-hazard-wide.png,
3067 px down the page, had no height before it was scrolled to (0 px)`), green
three out of three with it back.

**Since #612 this is phase B of three** (N4). The two PNGs now carry their
real sizes in the HTML, which gives them a size even under
`content-visibility: auto`, so they can no longer prove this rule: with it
removed the old two-picture check stayed GREEN. Picture Fixture therefore
gained a third picture the build deliberately cannot size — the viewBox-only
`plantoir-hazard-viewbox.svg`, between paragraphs 45 and 46 — and it is now
the one that goes red without the rule: `plantoir-hazard-viewbox.svg, 4714 px
down the page, had no height before it was scrolled to (0 px)`, three runs
out of three (2026-10-22).

### M5. Rejected

- **Gating it per page** (`GATED_ASSETS`, `scripts/page_features.py`) — that
  gates engine FOLDERS, not styles, and Quartz's single `index.css` makes a
  style global anyway.
- **A `contain-intrinsic-size` length** — a picture's real size is unknown to
  a stylesheet, and a guess still jumps by its error.
- **`overflow-anchor`** — WebKit does not ship scroll anchoring at all.
- **A WebKit-only `@supports` hack** — Chromium's pixels do not change, so
  there is nothing to protect it from.
- **`loading="eager"`** — irrelevant: Quartz writes no `loading` attribute, so
  pictures are already eager.
- **The in-page jump meter as a gate** (`jumpmeter.js`, the measurement rig)
  — it measures movement in document coordinates and includes the article's
  containers, so in Chromium it counts scroll anchoring's own correction as
  six false jumps scrolling up. A meter that counts only leaf blocks inside
  the window reads 0 there. Evidence, not a gate.

### M6. The known gap: a slow first visit (#612) — closed by N

The rule fixes pictures that are cached or arrive quickly, which is the case
reported. It did **not** fix a first visit on a slow network, because Quartz
writes `height="auto"` (and `width="auto"` for a bare picture), so a picture
whose bytes have not arrived has no size in any engine, with or without the
rule. That is [#612](https://github.com/russellgordon/plantoir/issues/612),
shipped in v1.8.5: the build now writes each picture's real width and height
— **section N**, which has the cause, the numbers and the check.

## N. Pictures sized in the HTML (#612, v1.8.5)

On a first visit over a slow network the text still jumped, in BOTH engines:
Quartz writes a picture as `width="600" height="auto"` (`|600`) or
`width="auto" height="auto"` (bare), and `auto` is not a valid value for
either attribute, so until a picture's bytes arrive it has no aspect ratio
and no size at all. As each picture landed, everything below it moved down by
its whole height. Netlify serves pictures `max-age=0, must-revalidate`, so
every visit pays at least a round trip per picture. M's rule cannot help:
there is nothing to lay out until the bytes are there.

### N1. The fix

The build writes each picture's real `width` and `height` into the `<img>`,
plus a marker, and one CSS rule lets the shape do the rest:

- **`support/quartz/plugins/transformers/plantoirPictureSizes.ts`**, an
  html-stage transformer wired straight after `PlantoirTasks`
  (`build_site._wire_picture_sizes_transformer`, anchored on
  `Plugin.PlantoirTasks(),`; a missing anchor is said in plain words and the
  pictures are left as Quartz writes them). It is after `CrawlLinks`, so every
  `src` is final. For each `<img>` whose src is not remote and not `data:`, it
  decodes the src, strips `?query` and `#hash`, joins it to the page's folder,
  tidies `.` and `..`, and looks it up among the course's own files by slug —
  `ctx.allSlugs` zipped with `ctx.allFiles`, which is exactly where the
  site's file emitter writes each file (Quartz's Assets until #901, and
  Plantoir's since, at the same address), so the lookup is the inverse of
  the emit. The map is built once per list (a preview's rebuild replaces both
  arrays, so the map follows). The size is cached by path, modification time
  and length.
- **`support/quartz/plugins/transformers/pictureSizes.js`**, plain JS with no
  dependency but Node's `fs`, so the same file is imported by the transformer
  and by the check. It reads a picture's own size from its first 256 KiB
  (the whole file when that is not enough — the answer never depends on
  where the first read stopped; the check proves it from a 16-byte read):
  PNG (IHDR, and an `eXIf` orientation before the first IDAT), GIF (the
  logical screen, only when the first frame fills it), JPEG (the first frame
  header, with the EXIF orientation in either byte order; 5–8 swap width and
  height, as `image-orientation: from-image` does), WebP (VP8, VP8L, VP8X),
  BMP, and SVG (the ROOT element's `width`/`height` in px or unitless, or
  cm/mm/in/pt/pc at 96 px to the inch; comments, prolog and DOCTYPE skipped;
  attribute names case-sensitive, as browsers read them).
- **The attribute rule** (`sizedAttributes`): a style attribute, a height
  that is not `auto` (a teacher's `|600x400`, a raw `<img height>`), or a
  width that is neither `auto` nor a whole number (`50%`, `300px`) → the tag
  is left exactly as written. A whole-number width is kept and the height
  follows the picture's shape (`|520` on a 1400 × 1580 picture → 520 × 587).
  No width → the picture's own width and height. An SVG with only a viewBox
  gets a size only when a width was given. Anything it cannot read → nothing.
- **`pictures.scss`**: `html body img[data-pl-sized] { height: auto; }`, next
  to M's rule and carried the same way. Only the marked pictures: the global
  `img { height: auto }` the issue first proposed CHANGES a teacher's
  `|600x400` (measured: 600 × 400 drawn as 600 × 300 at 1440 wide, 358 × 400
  as 358 × 179 at 390). Without the rule at all, a sized picture in a column
  narrower than its width attribute is squashed: 358 × 200 instead of
  358 × 119 in a phone's window.

**The invariant**: once its bytes have arrived, every picture is drawn exactly
the size it was in 1.8.4 — the only difference measured is an SVG sized in cm,
302.4 × 151.2 before and 302 × 151 now. What changes is only the time before
the bytes arrive.

A size is an improvement, never a requirement: the transformer works on
each picture inside its own `try`, so whatever goes wrong reading one picture
leaves THAT picture exactly as Quartz wrote it and the page, and the build,
carry on (the oracle's fifth part, N3, proves it with a reader that throws;
red without the `try`).

**One known, accepted change:** a picture whose FILE is found and sized but
then fails to load in the browser (a server error, a file truncated after the
build) is drawn differently from 1.8.4 (measured in the fixes review,
Playwright WebKit and Chromium, a 404 and a truncated PNG). With no alt text,
Chromium reserves the box of its stated size where it drew 0 × 0 before, and
WebKit still draws nothing. WITH alt text, Chromium draws the alt-text box as
before, and WebKit draws a SQUARE as wide as the stated width (400 × 1800
becomes 400 × 400) where it drew one line of alt text — exactly what a typed
`|600` already did in 1.8.4. It is accepted because the picture never loads,
so nothing on the page moves later, and the Chromium box is the size the
picture would have had.

Print is unchanged: the handout's `imagesReady` (`print.inline.ts`) already
wrote exactly these attributes at print time, and ⌘P's `print.scss` already
sets `height: auto`.

### N2. Measured (2026-10-22, M4 Pro, macOS 26.6)

Playwright 1.63, WebKit 26.6 and Chromium, 1440 × 860; the reader scrolls in
bursts (10 × 12 wheel ticks of 90 px, a pause after each); pictures answered
600 ms + 350 ms × n late; three runs each; a 15-picture page with the live
"Your First Playground" page's sizes and `|W` widths. Built through the real
image, origin/dev (v1.8.4) against this branch:

| | WebKit down | Chromium down | WebKit up | Chromium up | pictures 0 px tall at load |
|---|---|---|---|---|---|
| v1.8.4 | 14, 14, 14 jumps, largest 587 px | 14, 14, 14, largest 587 | 5, largest 587 | 5, largest 587 | 15 of 15 |
| with #612 | 0, 0, 0 | 0, 0, 0 | 0 | 0 | 0 of 15 |

Page height during the slow scroll: 4,499 → 9,404 px in 16 steps before;
9,406 → 9,404 after (a `|W` picture's height is rounded, 586.8 → 587, and the
natural ratio takes over once the bytes arrive — under the meter's 2 px).

Once every picture has arrived, every article picture's box (left, top,
width, height) and the page height compared between the two builds, both
engines, 1440 and 390 wide, on the 15-picture page, verify.sh's Picture
Fixture and an edge-case page of 24 pictures (px, cm and viewBox-only SVGs,
GIF, animated GIF, EXIF-rotated JPEG bare and `|300`, WebP, BMP, a broken and
a missing file, `|600x400`, `|caption|250`, `|50%`, a Markdown picture, a
remote one, and raw `<img>` tags with `width="50%"`, `width="300px"`,
`style="height:100px"`, `style="max-height:100px"` and `style="width:50%"`):
0 boxes differ except the cm SVG above; page heights identical (within that
one pixel). First contentful paint, five loads: WebKit 130–142 ms before,
126–171 after; Chromium 116–148 before, 120–172 after — noise.

Publishing: #612 alone changes `index.css` and every page that shows a local
picture, nothing else — but every page is already re-uploaded on every
publish today (Quartz's element ids are random per build: the planner measured 304 of
304 pages differing between two builds of identical content, and `deploy.py`
deploys by digest), so it adds no new class of upload. Nothing that decides
"already published" reads built bytes.

### N3. The reader's oracle

`scripts/check_picture_sizes_against_the_site.py`, run by verify.sh in the
image (it needs Node and Pillow, so it is a `check_*`, not a `test_*`):
`pictureSizes.js` reads every file in the COMMITTED corpus
`scripts/fixtures/picture-sizes/` (54 small files; how each was drawn is
`scripts/fixtures/make_picture_sizes_corpus.py`). Each picture Pillow can
decode must be read exactly as `ImageOps.exif_transpose(picture).size`, and
each it cannot decode as null (35 files: every format, palette, grey, CMYK,
progressive, interlaced, animated, lossless and alpha, EXIF orientations 1–8,
PNG `eXIf`, JPEG fill bytes, a PNG cut short and a PNG with no picture data);
19 named cases hold (the SVGs, which Pillow cannot read, and the files where
the engines disagree, below); every answer is the same from a 16-byte first
read; 19 cases of the attribute rule hold; and the transformer itself,
bundled with Quartz's esbuild over a page of three pictures with a reader that
throws for the middle one, leaves that one untouched and sizes the other two
(proven red by copy-and-restore without the per-picture `try`: `FAIL: one
picture's reader failing failed the whole page`). Pillow writes EXIF only
big-endian, so four JPEGs carry an EXIF block built byte by byte, two of
them little-endian — without them the `II` branch, which Windows tools and
many phones write, is never reached. Proven red by copy-and-restore: with
the orientation swap removed, 8 of the 35 disagree (o5–o8, the three
hand-built swaps, the PNG `eXIf`); with little-endian forced off, the two
`II` files.

Deliberately NOT sized, each measured in both engines by the plan or its
review:
- **a WebP with EXIF**: WebKit honours its orientation and Chromium ignores
  it, so no one width and height is right in both;
- **a GIF whose first frame does not fill its logical screen**: drawn
  200 × 100 by one engine and 100 × 50 by the other;
- **a bare SVG with only a viewBox**: today it is drawn at the column's
  width (790 × 1185); sized from its viewBox it became 300 × 450;
- **HEIC and TIFF**: Chromium cannot draw them.

### N4. The checks

- **Built text** (verify.sh, Chrome-free, after the fixture build): the
  built `Picture-Fixture.html`'s two PNGs carry `width="600" height="200"`
  and `width="400" height="1800"` with the marker, and the viewBox-only SVG
  is still `width="auto" height="auto"` with no marker. Read with a parser,
  because Quartz writes the attributes in a different order for an embed
  (`src, width, height, alt`) than for a Markdown or raw picture. Also
  `html body img[data-pl-sized]{height:auto}` in the built `index.css`.
- **`browser-checks/picture_heights.mjs`**, three phases on Picture Fixture
  (a fourth, D, is #1140's, on Media Widths Fixture: C2-39):
  - **A (#612)**, the two PNGs' downloads HELD (CDP `Fetch.enable` with a
    pattern for each, never answered): each picture must already be drawn at
    its own shape from the page alone, and when the bytes are let through
    neither the picture nor the page may change height. **Trap, measured by
    the planner:** `await document.fonts.ready` never resolves while a
    picture is held — Chrome holds that promise until the document finishes
    loading — so this phase waits on `document.fonts.status === "loaded"`
    and four steady reads of the page's height instead.
  - **B (#609)**, M4's check, on all three pictures.
  - **C (#612)**, a 390 × 844 window (`Emulation.setDeviceMetricsOverride`):
    each sized picture within 1 px of its width × its own shape.

Must-fail, each by copy-and-restore of the source and a rebuilt image, three
runs each (2026-10-22): v1.8.4's `pictures.scss` and `build_site.py` with the
two new files removed → red in A (`plantoir-hazard-wide.png was 600 x 0 px
before its bytes arrived; its own shape makes that 600 x 200`, `the page was
9626 px tall before the pictures' bytes arrived and 11626 px after`); M's rule
removed → red in B on the SVG; the `[data-pl-sized]` rule removed → red in C
(`in a 390 px window plantoir-hazard-wide.png was 358 x 200 px; its own shape
makes that 358 x 119`). Green three out of three with everything back.

### N5. Rejected

- **A Pillow pass over the built site.** A preview is Quartz's own
  `build --serve`, and an edit during a preview rebuilds in Node with no
  Python in the loop, so the first edit would lose every size.
- **A Pillow-written list of sizes the transformer reads** (the figures
  pattern). Right for a publish, but a picture added during a preview would
  stay unsized until the preview restarted, at about twice the code.
- **`sharp`**: in Quartz's `node_modules`, but nothing Plantoir runs uses it
  (`CustomOgImages` is off), and its Windows binary has never been exercised.
- **A global `img { height: auto }`**: changes a typed `|600x400` (above).
- **Sizing a viewBox-only SVG from its viewBox**: shrinks it (above).
- **An inline `aspect-ratio` style** instead of attributes: a style would
  outrank a teacher's own CSS and gives the handout's `imagesReady` nothing
  to read; width and height attributes are what browsers already turn into
  an aspect ratio.

### N6. Known gaps

- **Pictures the build cannot size** — remote addresses, missing or broken
  files, the formats above, a raw `<img>` with a `%` width or a style — are
  left exactly as Quartz writes them, so on a slow first visit they still
  move the text when they arrive, as in 1.8.4. M's rule still lays them out
  the moment their bytes are there. Nothing is wrong with the teacher's page,
  so nothing is said to the teacher.
- **A picture REPLACED during a preview** with one of a different size keeps
  its OLD width and height on any page not rebuilt since — a page not edited
  during that preview — until the preview restarts (the plan review measured
  it under `quartz build --serve`: an 800 × 400 picture replaced by a
  1600 × 400 one stayed `width="800" height="400"` on an unedited page). Once
  its bytes arrive the new picture's shape wins (`height: auto`), but at the
  old width. A page edited during the preview, or a picture ADDED during it,
  is sized right. A publish is always a fresh build and is never affected.

## O. The sidebar never moves the page (#611, v1.9.0)

A student opening a long page on a desktop saw it jump down by itself, 300 to
600 px, as the sidebar drew. Quartz v4.5.0's `explorer.inline.ts` (and
upstream's `v4` branch today) brings the current page's entry into view on a
load with no saved sidebar position:

```ts
const activeElement = explorerUl.querySelector(".active")
if (activeElement) activeElement.scrollIntoView({ behavior: "smooth" })
```

`scrollIntoView` with its default `block: "start"` scrolls EVERY scrollable
ancestor — `overflow: hidden` ones and the document included — and the
sidebar is `position: sticky; height: 100vh`, so lining a row up with the
window's top moves the page. On a first visit the entry is usually inside a
CLOSED folder (height 0; `elementFromPoint` misses it), so it scrolled the page
and the folder's hidden list toward a row nobody could see. The intended
scroller is `ul.explorer-ul` (`overflow-y: auto`), the one that scrolls when
the rows are taller than the sidebar (656 px of rows in 479 on EXC2O).

### O1. The fix

C2-30, `patch_explorer_scroll_in_sidebar_only` in `scripts/build_site.py`,
replaces that one line: if any `.folder-outer` around the entry lacks `open`,
nothing scrolls; if the entry is already inside the list's box, nothing
scrolls; otherwise the list's own `scrollTop` is set ONCE, instantly, so the
entry sits in its middle. The saved-position branch above it is untouched.

**It runs on every FULL load until the first in-site page change in a
tab** — a first visit, or a reload with no page change before it, runs it
again. Quartz saves the list's `scrollTop` in
`sessionStorage.explorerScrollTop` on every in-site navigation (`prenav`), and
from then on the restore branch wins, `"0"` included, since a non-empty
string is truthy.

**Where it goes is the trap.** `patches/explorer.inline.ts` reaches a
section's Quartz copy only when the scaffold is staged (`if full_rebuild or
not output_dir.exists()`), and an existing section keeps its copy (checked
on a real MCV4U section: the old line was still there); on Windows
`fetch-runtime.ps1` copies it only into a runtime being fetched. A patch in
the every-build section reaches every existing section on both platforms on
its next preview, with no full rebuild and no new runtime.

### O2. Measured (2026-10-22, M4 Pro, macOS 26.6, Chrome for Testing 155, EXC2O)

Old code, 1512 × 900 unless said; with the fix every figure below is 0, except the `#heading` row, which is where the heading is.

| Case | `window.scrollY` | closed folder's list `scrollTop` |
|---|---|---|
| Long page, its folder closed (a fresh profile: the usual case) | 0 → **476** over ~360 ms, 17 frames | 336 |
| Short (one-line) page, folder closed | 0 (cannot scroll) | **157** |
| Long page, folder saved open | **609** (635 on another page) | — |
| The same, then a page change in the site and back | **787** | — |
| The same, then reloaded in the tab | **787** (the plan review saw 1,218) | — |
| Long page, folder saved open, 1024 × 768 | **477** | — |
| Long page with a `#heading` | the heading's own place (1,187), held there by L7 both ways | — |
| 390 × 844 (phone, sidebar collapsed) | 0 | 0 |

With the fix, a saved-open long page's entry is centred in the list
(1512 × 600: entry at 335 px in a list 246-425 px) or the list stops at its
end (at 900 px: `scrollTop` 177, the most it can be), and a short page whose
entry is already visible moves nothing. The one-line page's 157 px
is the likelier source of #601's 9 px in verify.sh: its fixture pages are one
line long, so the window cannot move there, but the folder's rows slid as the
check opened it (a folder's list clamps back to 0 once it opens, so the
lasting damage was always the page's jump).

### O3. The checks

- `scripts/test_explorer_scroll.py` runs the patch on the real
  `patches/explorer.inline.ts` after C2-3's: replaced once, no
  `scrollIntoView` left in the block, the saved-position branch kept, braces
  still balanced, a second run changes nothing, a reshaped file is said once
  and left alone, and the call sits in the every-build section. verify.sh step
  0; Windows' `PythonToolchainTests` discovers it. Must-fail: 7 errors on the
  old `build_site.py` (copy-and-restore).
- `browser-checks/picture_heights.mjs` phase B: once Picture Fixture has
  settled on a fresh visit, `scrollY` must be 0.
- `browser-checks/sidebar_page_marker.mjs`: on the first load of the fixture
  page, before any folder is opened, 30 animation frames read the most the
  page and any `.folder-outer:not(.open) > ul` were scrolled; both must be 0.
- **Must-fail, both browser checks**, on a copy of verify.sh's own built
  EXC2O site with the fix's compiled block in `postscript.js` put back to
  Quartz's `scrollIntoView` (the only difference): picture_heights failed with
  `scrollY 246 px`, sidebar_page_marker with a closed folder's list at
  `157 px` (Marker Fixture is one line, in a closed folder); the unaltered
  copy passed both. On the plan's EXC2O copy the sidebar check also caught a
  long page in a closed folder: `page 476`, `closedList 105`.

### O4. Rejected

- **`block: "nearest"`**: the window stayed at 0 on this fixture, but it
  still scrolled the closed folder's list (157 / 336 px) and still moves the
  window whenever the row is outside the viewport.
- **`scrollIntoView({ container: "nearest" })`**: Chrome-only and recent;
  students use Safari.
- **Nearest edge instead of centred**: leaves the entry on the list's bottom
  edge (measured: bottom 725 px = the list's bottom), under Quartz's 50 px
  `gradient-active` fade.
- **Keeping it smooth**: there is nothing to animate from on a fresh load,
  and a moving sidebar is exactly what #601 and #616 had to wait out.
- **Editing `patches/explorer.inline.ts` as well**: it reaches only new
  sections and full rebuilds (and a Windows runtime only when re-fetched), and
  two copies of the same block would have to be kept in step. Quartz's line
  stays there, and `test_explorer_scroll.py` fails if it ever changes, so the
  patch cannot quietly stop applying.

### O5. Not changed here

`patch_explorer_inline_expand_on_navigate` (C2-3) never sets
`opts.expandOnNavigate`: its first step adds the field to the interface, so
its second step's guard (`"expandOnNavigate:" not in src`) is then false and
the options line is skipped. The current page's folder therefore never
springs open on a page change. Its own issue; fixing it makes an entry in an
open folder the common case, which this fix already handles.

## P. Text that wraps (#653, v1.9.0)

A teacher pasting an error message, a paragraph of sample output or a long
URL into a ```text block got a block that scrolls sideways, which on a phone
hides most of it. Russell's rulings (the issue, 2026-10-23): `text` fences
ONLY, opted in with the word `wrap` (```text wrap); scrolling stays the
default; `python wrap` and every other code fence is ignored silently and the
runnable-code reader never sees `wrap` as a flag; each line keeps its number
and every continued row shows `…` in the gutter, as BBEdit does; printing
keeps print.scss's wrapping. The rule, every fence case and the limits are
`contracts/shared-rules.json` → `textFenceWrapping`.

### P1. The files (all in `support/quartz/`, installed every build)

| File | What it does |
|---|---|
| `plugins/transformers/textWrapRule.ts` | `wrapsText(lang, meta)`: the info string joined and split on `codeRunnerRule.INFO_SPACE`, first word exactly `text`, `wrap` any later word. Nothing of Quartz's in it, so the check bundles it alone. |
| `plugins/transformers/codeRunner.ts` | `markdownPlugins()`' SECOND plugin: on every page, each flagged `code` node is replaced by `{type: "plantoirTextWrap", data: {hName: "div", hProperties: {className: ["plantoir-text-wrap"]}}, children: [code]}`. `lang` and `meta` are left as written. |
| `components/styles/codeLines.scss` | The look, in `@media screen` only, scoped to `.plantoir-text-wrap pre:not(.plantoir-flowing)`. |

### P2. How, and why this way

- **A wrapper, not an attribute.** rehype-pretty-code 0.14 writes
  `data-language="text"` for ```text wrap and keeps no trace of the meta,
  and drops every property put on `<pre>` or `<code>` (#455 measured it on
  2026-10-09; re-measured for #653). A markdown-stage wrapper is the #455
  pattern; with it removed the page's HTML is byte for byte the build
  without the plugin. `text wrap {2}` still highlights line 2.
- **One more plugin in an existing place.** It is `CodeRunnerFences`'
  second markdown plugin, so it already runs straight before
  `SyntaxHighlighting` (`build_site.wire_quartz_additions`); no config
  anchor edit, and `test_quartz_additions_wiring.py` is unchanged.
- **Both pseudo-elements absolute, and a plain padding hang.** The line is
  `position: relative` with `padding-left: calc(0.25rem + (digits + 1.75)ch
  + 1px)` - exactly the number's box (digits, 0.75ch padding, the 1 px
  hairline) and the 1ch gap codeLines.scss gives it, so text starts at the
  same x as in a scrolling block. `::before` (the number) and `::after` (the
  ellipses) sit at `top: 0; left: 0.25rem`.
- **The ellipses are text.** `::after { content: "\a …" × 80; white-space:
  pre; overflow: hidden; top: 0; bottom: 0 }`: its first row is the empty
  first line, each later row an ellipsis, in the code font at the code's own
  line-height, clipped to the line's height - so they cannot drift from the
  rows. It wears `plantoir-gutter`, so colour, font, right alignment, width,
  padding and hairline are the number's (ruling R3, one gutter style); the
  hairline therefore runs the line's full height.
- **Hidden from screen readers** by the alt-text form `content: … / ""`,
  written after the plain declaration so a browser without it keeps the
  ellipses (P6).
- **Screen only, and never the handout.** On paper `print.scss` already
  wraps every block with its own hang (`[data-plantoir-line]`); the handout
  is a Paged.js iframe in SCREEN media, but `print.inline.ts` marks every
  non-diagram `pre` in its clone `plantoir-flowing`, and the selector's
  `pre:not(.plantoir-flowing)` keeps print.scss in charge there.
- **The copy button copies the block as written, and can be pressed.**
  Quartz's `clipboard.inline.ts` copies `code.innerText`, read at "nav";
  generated content is not in it and a soft wrap is no line break. The
  button is raised over the lines (`z-index: 1`, the `<pre>` isolated),
  because the lines' `position: relative` otherwise puts them on top of it:
  until #759 a real pointer could not press it at all (P7).

### P3. Measured (2026-10-23, M4 Pro, macOS 26.6)

On HTML made by the image's rehype-pretty-code 0.14.0 / shiki 1.26.2 and a
real built `index.css`, Chrome for Testing 155.0.8059.39 and Playwright
WebKit (playwright-core 1.63.0, WebKit 26.6, kept in the scratchpad only):

- **Geometry, 900 px, light**: every row of every wrapped line starts at one
  x - 148.92 px in the 120-line block, the same x as its one-row lines and
  as the old build's text (140.52 px in two-digit blocks); `::after` is rows
  × line-height exactly (4 × 25.6 = 102.4 px); `--plantoir-digits` 3. WebKit
  identical within 0.02 px. A 1,002-line block at 390 px: digits 4, every
  row of lines 1000-1002 at 73.3 px; indented and tab-led lines keep their
  leading white space on row 1. Dark at 390 px: no problems.
- **The unbreakable line**: with the number inline (the issue's sketch) a
  420-character URL at 390 px took 10 rows with row 1 empty; with both
  pseudos absolute, 9 rows, row 1 full, in both engines.
- **Unflagged blocks** (`text`, `python wrap`) still scroll in both engines;
  **print** (`media: print`): every block's line height, padding, text
  indent, white-space, `::after` content and `::before` position identical to
  the build without the change (7 of 7).
- **Screen readers**: Chrome's accessibility tree held 125 `…` text nodes on
  the test page without the alt text, 0 with it. Sass 1.79.4 + lightningcss
  1.29.2 with Quartz's own targets keep both declarations, plain first.
- **Relayout cost, and why 80 rows** (plan review finding 2). Each line lays
  out the whole ellipsis string. One relayout of a page holding a 1,002-line
  wrapped block at 390 px (the article's width changed ten times, the median
  of five loads): WebKit 0.9 ms unwrapped, 17.7 ms with a one-row string,
  **63.5 ms with 80 rows**, 132.3 ms with 200; a 120-line block 0.1 ms
  unwrapped, 7.6 ms with 80, 15.4 ms with 200. Chromium 153 stays at
  3.4-3.6 ms whatever the count. 80 rows halves WebKit's cost against the
  plan's 200 and still covers a line of about 7,800 characters at 1512 px (97 a row on the built page) or 2,800 at 390 px.
- **Size**: the whole screen block is 1,830 bytes of the built `index.css` (78,215), once per site; the 80-row string twice is about 1 KB of it.
- **The real build** (verify.sh, the planted Wrap Fixture, Chrome for
  Testing 155): `text_wrap.mjs` printed "120 lines, 132 rows at 1512 px and
  152 at 390 px, digits 3, every row at x 378.75 px, line 101's 5 rows full
  from the first, about 97 characters a row at 1512 px", the copy button's
  text 120 lines and 2,174 characters, and nothing out of place in light,
  dark or at 390 px. The same built page in Playwright WebKit 26.6 and
  Chromium 153: identical - 132 and 152 rows, every row at 378.8 px (63.8 px
  at 390), line 101 in 5 and 12 rows with its first row full, the text and
  python wrap blocks scrolling, the highlighted line tinted; one relayout of
  the real page 8.2-8.5 ms in WebKit, 0.4-0.5 ms in Chromium.

### P4. The checks

- `scripts/check_runner_rules_against_the_site.py` (in the image, under
  verify.sh): every `textFenceWrapping.fence.cases` case through `wrapsText`,
  and as a page - `"```" + fence + "\nx\n```\n"` parsed by Quartz's own
  remark-parse + remark-gfm, whose code node must carry exactly the case's
  `lang` and `meta` (a case no page can produce fails), then wrapped by the
  plugin exactly when `wraps`; a page with a flagged block at the top level,
  in a list item, a quote, a callout and a quiz's explanation; and a
  `codeRunner: true` page's ```python run wrap, a runner and never wrapped.
  The guard case `codeRunnerBlocks.fences.cases` → "wrap is not a flag
  (#653)" runs there and in `test_page_features.py` (so Windows'
  `PythonToolchainTests` runs it too).
- verify.sh plants **Wrap Fixture** (a ```text wrap {2,101} block of 120
  lines - long lines 2 and 100, line 101 a URL of 420 characters, 102 led by
  four spaces, 103 by a tab - a ```text and a ```python wrap block, and a
  flagged block in a folded callout, a list item and a quiz's explanation)
  and **Wrap Plain Twin** (the first three without the word). **6o** reads
  the build: four wrappers and the right four, the first three blocks byte
  for byte the twin's, the class on no other page but the skill's example,
  and `index.css`'s screen-only rule with 80 rows and alt text, and (#759)
  the rule that raises the copy button inside an isolated block. **6n** builds
  the page-authoring skill's ```text wrap example, and since #758 requires
  exactly two wrappers on it (the error message and the commit message).
- `browser-checks/text_wrap.mjs` (Chrome for Testing, beside the sidebar
  check): at 1512 px light, dark and 390 px - FIRST that the block is
  wrapped and its `code` does not scroll; the two unflagged blocks scroll a
  row a line; rows by height equal rows of text, every row at one x, line
  101's first row full; each line's number box (top, one row) and ellipsis
  box (full height, one right edge) by CDP; highlighted lines tinted; the
  callout's (opened), list item's and quiz explanation's (answered) blocks
  wrap; then print media and a `plantoir-flowing` pre laid out as a plain
  block; and (step 8, since #759) the copy button pressed by a REAL pointer,
  at 1512 and 390 px, with a must-fail (P7).
- **Must-fail, proven by copy-and-restore** (the closing comment has the
  output): `wrapsText` returning false fails every wrapping case of the check script (19 lines when measured, before the twentieth case was added);
  on a copy of the built site, the CSS rule deleted, the wrapper divs
  stripped, `::before` set back to `position: static`, `::after` content
  `none`, and a real `…` put into a line's text each fail text_wrap.mjs at
  the step named for them: the rule deleted and the wrappers stripped at
  step 1 ("is in its wrapper and scrolls sideways", "is in no wrapper and
  scrolls sideways"), `::before` static at step 3 ("line 101 (one unbreakable
  run) has no text on its first row", 13 rows off the one x), `::after`
  `none` at step 4 ("no ellipsis box", and the three nested blocks), a `…`
  in line 2's text at step 8 ("it holds an ellipsis; a long line is not
  whole").

### P5. Rejected

The number inline with a `text-indent` hang (the issue's sketch, and
print.scss's handout approach): an unbreakable line leaves row 1 empty. An
SVG data-URI ellipsis repeated by background: no web font, a colour per
theme, and a repeat period that is a guess at the line-height. JavaScript
counting rows: breaks under live reload, print and isolated pages, and is
not needed. `wrap` for code fences: Russell's ruling - code is read by
column. A folder problem for `python wrap`: noise for a harmless word; the
skill says where the flag belongs. Attributes on `<pre>`: dropped by
rehype-pretty-code 0.14. A separate wired plugin: a fourth config anchor
edit for ten lines. A Python mirror of the rule: nothing in the build reads
it. Continuation rows indented to the line's own leading white space (VS
Code's "same" indent): not possible in CSS alone. 200 rows of ellipses: see
the relayout numbers in P3.

### P6. Known limits

The four in `textFenceWrapping.knownLimits`: a line of more than 81 rows
shows ellipses on its first 80 continuation rows only; Safari before 17.4
does not know `content: … / ""`, keeps the plain declaration, shows the
ellipses and lets a screen reader read each one (accepted: the other order
would lose the ellipses there altogether); Obsidian shows the block
unwrapped (not measured); the copy button sits over the first row's right
end on hover, as over any block (30.8 px tall over 25.6 px rows, it reaches
2 px into the second row's box, above its letters: measured 2026-11-10 at
1512 and 390 px in WebKit and Chromium). Windows inherits all of it with
`support/quartz`; its `windows` issue owes a look in Edge and Narrator.

### P7. The copy button could not be pressed (#759, v1.9.3)

**What happened.** On a class site the copy button of a ```text wrap block
showed on hover and did nothing when pressed; on a block that does not wrap
it worked. Russell met it in Safari.

**Measured (2026-11-10, playwright-core 1.63, WebKit and Chromium headless,
the Wrap Fixture built in the image and served over HTTP).** The pointer
moved onto the block, then moved, pressed and released at the button's
centre. On hover the button's opacity went 0 → 1 on both blocks, visible,
`pointer-events: auto`. On the wrapped block `document.elementFromPoint` at
the button's centre was the first line's `span[data-line]` in both engines;
the click went to the span, the button's handler never ran,
`navigator.clipboard.writeText` was never called, and Chromium's clipboard
read back empty. On the plain block the hit was the button's `svg`, the
write was called once and RESOLVED in both - WebKit included, so the write
is inside the user gesture (Quartz reads the text at "nav" and writes
synchronously in the click handler) and Safari's rule against a write after
an `await` or a timer is not involved.

**Why.** P2's lines are `position: relative`, the containing block of each
line's absolute number and ellipses. Quartz's button is `position:
absolute`, `z-index: auto`, and is PREPENDED to the `<pre>`. Positioned
boxes at `z-index: auto` paint and hit-test in tree order, so every line
after the button lies over it: it is seen through the line's transparent
box, but the pointer lands on the line.

**The fix**, in codeLines.scss's screen-only block, scoped as the rest of
P: `isolation: isolate` on `.plantoir-text-wrap pre:not(.plantoir-flowing)`
and `z-index: 1` on its `> .clipboard-button`. The isolation keeps that 1
inside the block's own stacking context, so it can never rise over a
popover, the search or a sticky header. Measured with it: the button is the
hit on every block in both engines, the wrapped block's write resolves, and
the copy is 2,174 characters, 120 lines, no `…`, line 101's 420-character
URL whole.

**Why the gate passed.** `text_wrap.mjs` pressed the button with
`button.click()` and replaced `writeText` with a stub. A scripted `.click()`
is dispatched ON the element whatever lies over it, so it cannot see a
hit-test fault; and a stub resolves whatever the browser would have done
with the real write. It is the kind of blind spot #755 had (Q: a shade
over the sketch that only a real pointer's drag could find). Step 8 now
writes a sentinel to the clipboard, moves the pointer onto the block with
CDP `Input.dispatchMouseEvent`, waits for the button to show, reads what
`elementFromPoint` finds at the button's centre, and presses and releases
there whatever it found; a hit outside the button is reported afterwards
as the failure. The text is taken from the argument of a PASS-THROUGH
`writeText` (it still calls the real one, and its promise must resolve),
and the clipboard is then read back and must hold that text rather than
the sentinel - so a failure says which half broke, the press, the write or
the clipboard. Nothing in it waits a fixed time. The plain block is
pressed the same way, and both are pressed again at 390 px; and at 1512 px
the must-fail sets the button back to the pre-#759 stacking (`z-index:
auto`, the pre not isolated) and requires the same press to MISS, nothing
written and the sentinel still on the clipboard. verify.sh 6o also
requires the raising rule in the built `index.css`, and fails without it.
Against the site built without the fix, from verify.sh's own Chrome for
Testing 155 over CDP: "FAIL: light, 1512 px: a pointer at the centre of
the long text wrap block's copy button hits span[data-line] in code, not
the button, so pressing it copies nothing" (and the same at 390 px); with
it, OK, 2,174 characters copied at both widths and the must-fail missed on
`span[data-line]`.

**The clipboard the check uses is the headless browser's own.** Measured
2026-11-10, Chrome for Testing 155 `--headless=new` on macOS 26: a
21-character sentinel written there read back, while `pbpaste` gave the
same 50 characters, the same hash, before and after; and the changed check
run against both sites left the Mac's pasteboard as it was. So a verify.sh
run neither overwrites what the person at the Mac copied nor fails because
they copied something meanwhile. Two traps met on the way: the clipboard is
granted with `Browser.grantPermissions` on the BROWSER's endpoint, and that
session must stay open - Chrome drops a session's permission overrides when
it closes, and `readText` was then refused ("Read permission denied");
and the page is given `Emulation.setFocusEmulationEnabled`, since a
headless page is otherwise not focused. The read needs no user gesture
(measured: the same run passed without one).

**Rejected.** A `z-index` on every block's button: only a wrapped block's
lines are positioned, and nothing else is to change. Dropping `position:
relative` from the lines: the number and ellipses need a box per line (P2
measured the inline alternative). `pointer-events: none` on the lines: a
student could no longer select part of a block. Moving the button after
`<code>` in Quartz's clipboard script: a Quartz file and every block
changed, for what two declarations answer. Writing the clipboard another
way: the write was never the fault. In the check, reading the Mac's
pasteboard (`pbpaste`): it would make the gate depend on, and overwrite,
whatever the person at the Mac copied.

### P8. The guidance makes it the rule (#758, v2.0.0)

Russell, 2026-11-10: "make every text block fence wrap", "Not code blocks,
just text blocks", and prompts and commit messages always in a text block,
even beside a screenshot: "Otherwise they'll just try to copy-paste from the
screenshots and the text will get mangled." The site is unchanged. Without
the word a block still scrolls, as #653 ruled; what changed is what an
assistant is told to write and what the ready-made courses hold.

- **The skills.** `plantoir-page-authoring` section 9 says every text block
  on a page is written ```text wrap (inside a callout and a list item too),
  unless its meaning depends on characters lining up, when it is written
  ```text nowrap; never a bare ```text; and that a prompt for an AI
  assistant or a commit message is always given in a wrapped one. Its
  example gains a commit-message block and a nowrap drawing (a queue in
  boxes) inside the SAME ````markdown fence, so 6n's one claim still
  matches one example and 6o still finds the wrapper on one example page;
  6n now requires two wrappers and three text blocks there, so neither new
  block can be deleted unnoticed. Section 23 ("Do not", section 22 until
  #765 added "Lesson pages" before it) repeats it in one bullet.
  `plantoir-printing` says a text block prints wrapped either way and still
  asks for the flag, so it wraps on screen.
- **The pins.** The binding sentences are listed in `contracts/shared-rules.json`
  → `printablePages.agentGuidance.mustSay` (skill name to phrases), which
  `PrintablePagesTests.testEverySkillSaysWhatTheContractSaysItMust` walks in
  both written homes, with white space folded so re-wrapping a paragraph
  never breaks a pin. It is the registry for every skill's pins; later
  pieces add phrases there rather than literal checks in each platform's
  test. Each phrase was measured absent from the skill before the change
  (the 707 branch, `393e8cfbd`) and present after.
- **The example content.** Measured on the 707 branch: **122** bare
  ```text fences in **41** files, all in ICS4U (120 in 39) and MCMPR11 (2 in
  2), of which 62 open inside a callout (`> ```text`) and 2 inside a list
  item. The plan counted 58, with a search anchored at column 0 that missed
  every callout. All were converted on the opening line only; closers are
  bare. Most are terminal sessions and program output (tracebacks with
  `^^^` markers under a line). A line wraps only when it is longer than the
  window. Whether the markers, and the drawings made of characters (CRC
  cards, a stack and a queue, `git log --graph`, aligned tables of output),
  keep their shape was NOT measured: no converted page was previewed. On a
  phone a block holds about 40 characters a row at 390 px (an estimate, not
  measured; a block inside a callout holds fewer), so longer lines wrap and
  a drawing breaks apart. Read by hand on 2026-11-12, the ICS4U blocks that
  depend on their columns are: five drawings made of characters (the CRC
  cards in Concepts/Objects Working Together and Exercises/Classes and
  Objects Practice, the stack and queue in Concepts/Stacks and Queues,
  `git log --graph` in Tutorials/Using Version Control, and the aligned
  conflict markers in Explorations/The Merge Conflict, 51 to 70 characters
  wide); ten tables or aligned columns of program output (in Programs/
  Sorting and Timing It, Searching and Timing It and Using a Dictionary,
  Exercises/Efficiency Practice and Sorting Practice, and Concepts/Choosing
  a Data Structure, Recursion and Version Control, 28 to 71 wide); nine
  tracebacks with `^^^` or `~~~` markers under a line (20 to 49 wide); and
  four blocks of `unittest` output whose 70-character rule lines wrap.
  MCMPR11, the other payloads, the Example Course and the skeletons hold
  none. **Russell ruled on 2026-11-12 (his comment on #758):** a drawing
  made of characters, a table or columns lined up with spaces, and a
  traceback whose markers sit under the code they point at stay UNWRAPPED
  and scroll sideways; anything students copy wraps; an unwrapped block is
  always deliberate. So the 24 drawings, tables and tracebacks are written
  ```text nowrap. The four `unittest` blocks stay `wrap`: their meaning
  does not depend on alignment, and a wrapped rule line of `=====` is ugly
  rather than wrong (one of them, in Concepts/Testing and Regression, also
  holds a traceback and is nowrap for that). The other 98 blocks were read
  again against the rule: diffs and `git status` output depend only on
  their first column, and no other block depends on alignment. The
  unit-planning skill's folder tree, read raw by an assistant and never
  built, is marked nowrap too, as the rule says.

  **The mark is the word `nowrap`.** It is not the word `wrap`, so
  `wrapsText` leaves the block alone and it scrolls as before; and
  rehype-pretty-code ignores a bare word in the meta. Measured 2026-11-12
  outside the container, with the image's locked rehype-pretty-code 0.14.0,
  shiki 1.26.2, unified 11.0.5, remark-parse 11.0.0, remark-gfm 4.0.1 and
  remark-rehype 11.1.1 (Quartz 4.5.0's package-lock): ```text nowrap builds
  byte for byte the HTML of ```text, and the parser gives `lang` "text" and
  `meta` "nowrap". Obsidian reads the first word as the language and
  ignores the rest, as it does `wrap`. `no wrap` as two words holds the
  word `wrap` and so WRAPS; both linters refuse it, and a fence that says
  both. `fence.cases` gains both. What verify.sh must show for the mark:
  `check_runner_rules_against_the_site.py` passes the two new cases
  (`text nowrap` not wrapped, `text no wrap` wrapped) through the image's
  parser and `textWrapRule.ts`; 6n finds two wrappers and three text
  blocks on the skill's example page, the drawing among them; 6o still
  finds the wrapper on that one example page only. REJECTED for the mark:
  a comment line inside the block (it is copied with the block); another
  language word such as `text-art` or `txt` (it changes `data-language`
  and what Obsidian shows); a list of exempt files in the linter (the mark
  would not travel when a page is copied); `aligned` (it does not read as
  the opposite of `wrap`).
  `lint_payload.py` and `lint_skeletons.py` (skeletons and EXC2O) refuse a
  bare text fence, and both run the rule's own accept and refuse cases
  first. verify.sh builds the EXC2O fixture, not ICS4U, so no gate reads
  the converted pages; the linters are run by hand.

**Rejected.** Wrapping every text block by default in the build: that
reverses #653's ruling and is a change to every site, where Russell asked
for a writing rule. A second ````markdown example for the commit message:
it would match 6n's `text wrap` claim twice and put the wrapper on a second
example page, which 6o refuses. Literal `contains` checks in each
platform's test (the older pattern): the sentence would be typed twice, once
per language. Leaving the example content alone: the page-authoring skill
tells an assistant to follow a folder's existing pages, and those would
contradict it. "A command to type" among the things that go
in a text block (the plan's first wording): section 9 says to name the
language (`bash`) for a command, so the two would disagree.

## Q. GeoGebra sketches (#578, v1.9.0)

A ` ```geogebra ` fence becomes a sketch students can drag, opened with a
tap, from the site's own copy of GeoGebra and of the sketch — never from
geogebra.org. The build half is
[05 → GeoGebra sketches](05-build-pipeline.md#geogebra-sketches-what-the-build-does-578-v190);
the engine and its six replacements are 02 → "/opt/vendor/geogebra"; the
rules are `contracts/shared-rules.json` → `geogebraFences`.

### Q1. The files (all in `support/quartz/`, installed every build)

- `plugins/transformers/plantoirGeoGebra.ts` — the transformer, wired by
  `build_site._wire_geogebra_transformer` straight AFTER
  `Plugin.PlantoirFigures()` and so BEFORE `Plugin.PlantoirQuizzes()`
  (plan 3.4; measured in stage 5 not to change a quiz page's HTML either
  way — Q7). The step is anchored on Figures
  and runs AFTER the quizzes' own step, which also inserts straight after
  Figures; whichever runs second lands between, so a fresh site and one
  wired before #578 both read Figures, GeoGebra, Quizzes, Tasks
  (`test_geogebra.py` `WiringTests`). Exported from
  `plugins/transformers/index.ts`.
- `components/scripts/geogebra.inline.ts` and
  `components/styles/geogebra.scss` — carried by `PlantoirMetaLine`, as the
  figures' are. Every style is under `.pl-geogebra`; the script does nothing
  until a tap.
- The key comes from `figureRules.js` (`keyOf`), shared with the figures.

### Q2. Two stages

The **markdown stage** turns a fence the manifest knows into
`<figure class="pl-figure pl-geogebra">` holding only a hidden figcaption
(the description). It is an mdast node with `data.hName`, never a raw html
node: the quiz reader recognises a sketch by that node's type (Q7 —
measured, an html node renders the same page but lets a sketch in a choice
through). Description runs before it, so a page's summary is its words, never
the sketch's commands (verify.sh 6i-g reads the meta description). The
**html stage** puts in the card: the sketch's thumbnail, a button "Open the
sketch (about 4.5 MB)" — the sketch plus the engine's first load, so a
student on a school network knows what a tap costs — a caption when the
fence gives one, the commands in a `<details>` for a reader without scripts,
and the attribution. The sketch's address is `slugifyFilePath` of its path
in `content/`, the function the site's file emitter publishes it with
(the transformer declares the file, so Plantoir's emitter carries it, #901), so
the file is on the site once and the card names exactly that file
(browser-checks/geogebra_applet.mjs counts the files with the sketch's
SHA-256: one; must-fail with a second copy in `static/`: two). A fence the
manifest does not know stays the code block it was.

**The manifest is read by page, then by fence** (stage 2 review item 1): the
transformer looks a sketch up under its page's `file.data.relativePath`,
NFC-normalised as the build normalises it, and only then by the fence's key.
Keyed by the fence alone, the same fence text on two pages (`file:
Lines.ggb` beside each) would show ONE of the two files on both pages, and a
page whose file is missing would show another page's sketch while its folder
problem said it could not be shown. `geogebraFences.manifest.cases` pins it
in Python; verify.sh plants a page whose fence is the first fixture's word
for word, with a different `Lines.ggb` beside it, and reads the address its
card names.

### Q3. Loading, on a tap

`geogebra.inline.ts`: a tap loads `static/geogebra/deployggb.js` once
(marked `spa-preserve`), fetches the sketch from the site and hands it over
as `ggbBase64`, and makes the applet with the web3d codebase, offline, in
English (the language files are left out of the engine), no menu bar, no
input bar, no right-click menu, the reset icon (below, #792), shift-drag zoom, the fence's
`toolbar:`/`algebra:`, at the sketch's own size, scaled down to the page
(`scaleContainerClass`). The box it is scaled into keeps the sketch's own
shape (`aspect-ratio` from `--pl-geogebra-ratio`, `height: auto !important`,
`overflow: hidden`, in `geogebra.scss`): GeoGebra writes a width and height
onto that box for the page width it measured when it opened and never
corrects them, so the 1430 × 759 slope-angle sketch, drawn 334 px tall in a
630 px column, sat in a box left 482 px tall — a white band under it,
found in the stage-7 screenshot (WebKit, 2026-10-24) and invisible to every
check that only asked whether the box was zero-sized. **Known limit,
unmeasured:** `overflow: hidden` would also cut off the keyboard GeoGebra
may open inside its applet on a touchscreen for a fence with
`algebra: true` (`geogebraFences.knownLimits`). No touchscreen was tried —
an iPad and Edge on a touch laptop are to be checked later; a desktop
browser opens no keyboard. A tap that has not opened a sketch in 60 s says
`couldNotLoad` and the button works again. A geogebra.org sketch is fetched
from the site's own copy in `static/geogebra-sketches/` (05 → item 9), never
from geogebra.org.

**The next tap really tries again (#818).** `couldNotLoad` says "try again",
and until #818 a second tap could not work after most first ones that failed.
GeoGebra comes in three files, each asked for by the one before:
`deployggb.js`, then `web3d.nocache.js` (the starter), then the engine itself
in a hidden frame. The site's loader kept its first promise for
`deployggb.js`, and `deployggb.js` asks for the starter once and then only
waits. Measured on dev's loader (headless Chrome for Testing 155, the server
spoiling the first request for one file, then answering every other): of the
19 cases first tried ten never opened on the second tap, each waiting out the whole 60 s
again: `deployggb.js` never answered; the starter refused, never answered, or
answered late; the engine's file, a stylesheet it asks for or a part of itself
it asks for, each refused or never answered. All now open, 0.1 to 0.6 s
after the tap (8 s when the engine's file is slow). In WebKit 2359, by
hand, all of them open too, with every stylesheet's rules there (14 faults: the
three files, the sketch's own, three stylesheets and part 15).

- **How.** A tap that runs out of time (or is refused `deployggb.js`) sets
  `gaveUp`; the next tap takes it over, and hands it on if it ends before a
  sketch has opened, even when what failed was only its own sketch's file. That tap finds the one file that has not arrived and asks for
  it again beside the script already waiting (`askAgain`), at an address of
  its own (`?again=1`), because a browser asked for the same address may share
  the wait that went wrong. The first request is left to go on, whichever
  arrives first is used, and the other is moved to a document that is never
  shown (`retire`), where a browser does not run it.
- **An engine that arrived and opened nothing is started afresh**
  (`startAfresh`). Once running it asks for five stylesheets and several parts
  of itself, each once, and waits for ever for one that does not come. So its
  frame and its names go, and the next engine asks for its parts again. The
  names are set to `undefined`, never deleted: `postscript.js` is a module, so
  strict, and deleting one GeoGebra declared with `var` (`GGBApplet`) throws,
  which ended the tap at once with `couldNotLoad`. Loaded as a plain script the
  deletion fails silently and every sketch opens (measured both ways), so a
  hand-made page must load it as a module too. Never
  with a sketch open on the page: its engine would go too, and one that opened
  shows that everything has come. Only the parts the engine asks its starter
  the place of (15, and 3 for a 3D sketch) get an address of their own
  (`askForPartsAnew`); it asks for 5 to 10 by itself, at the plain address.
  Chrome can hold such a request for 20 s behind one never answered: measured
  with two sketches tapped at once, and with one sketch when the browser has a
  copy of the part from an earlier visit, whose next tap then opened in 20.2 to
  20.5 s; with one sketch and no copy, 0.3 to 0.5 s.
- **A stylesheet has come only when its `load` event says so**
  (`styleCame`). Chrome gives a link that was refused, or whose connection was
  dropped, a `sheet` all the same, and GeoGebra draws without it: the applet
  out of its place without `simple-bundle.css`, the toolbar and the algebra
  list out of order without `bundle.css`. Every retry asks anew for each that
  has not come (`askForStylesAgain`), in its own place among the others, and
  waits for it, since the engine does not wait for one it finds on the page.
  Which have not come is noted when a
  tap gives up and when the page changes, because Quartz then takes the links
  out of `<head>`.
- **A tap that gives up ends its request for the sketch's own file**
  (`waiting.abort`). Left open, it holds up the next tap's request for the same
  file for 20 s when the browser has a copy of it from an earlier visit
  (Chrome's own wait: five runs of five; not without a copy).
- **The starter goes to `<head>`** as soon as `deployggb.js` has put it in the
  sketch's box (`keepStarter`). Clearing the box on a failure took it off the
  page, and a starter that arrives while off the page looks for its engine
  beside the page instead of beside itself.
- **Rejected.** A longer wait (nothing was coming). Dropping the first request
  at the second tap: on a connection that needs more than a minute for the
  2.9 MB, every tap would start from nothing and none would finish. Starting
  afresh every time: while the first engine's file is still on its way, it
  then arrives and runs against the second start's loader, and the sketch did
  not open (measured: the late and the slow cases).
- **The check** is `browser-checks/geogebra_second_tap.mjs`, apart from
  `geogebra_applet.mjs` because it needs a server that spoils requests and a
  first tap whose 60 s is shortened. The last tap has the page's whole limit.
  62 cases, 22 of them in the gate (about 2 minutes); the rest run with
  `PLANTOIR_SECOND_TAP_ALL=1`, for a change to this loader or to the pinned
  GeoGebra (about 5). They are: each file refused and never answered, a stylesheet's connection
  dropped, all five stylesheets spoiled together, answers that come between the taps or after the second, a second
  tap with everything still refused, a page change between the taps. In every
  one it reads that each of the five stylesheets is in force, by a rule of its
  own that an unspoiled open showed, and that they are in the same order. A
  request to another site fails it, except a font file the theme's own
  stylesheet asks for when the page changes.

**While it opens (#756).** The tap's words are said inside the sketch's own
card, where the student tapped: `words.site.loading` ("Opening the sketch…")
with a small turning ring, and under it `words.site.loadingFirstTime`. Until
#756 the card kept its picture and a disabled button, `loading` was said on
the line below it, and the applet's box was laid out UNDER the card while the
engine arrived: an empty white box one sketch tall, pushing everything below
the sketch down until it drew. Measured on the fixture page (headless
Chromium 1243 and WebKit 2359, a real press, the engine's first request held):
the figure went 435.58 → 829.17 → 433.58 px, a 393.6 px jump and back.

- **How.** The transformer puts an empty `div.pl-geogebra-loading`
  (`role=status`, `aria-live=polite`) inside each card. On a tap,
  `showOpening` fills it with the two lines and adds `pl-geogebra-opening` to
  the figure; `endOpening` empties it and removes the class, in the same task
  that adds `pl-geogebra-loaded` (drawn) or in `failed()` (then the line below
  says `couldNotLoad`, as before). The region is in the page from the start
  and filled once, so a screen reader hears the words once; the line below no
  longer says `loading`, so they are not said twice.
- **The box under the card.** While `pl-geogebra-opening` is on, the figure
  is `position: relative`, the card `z-index: 1`, and the applet's box is
  `position: absolute` at the card's place (top 0, left and right 0, the same
  `max-width` and ratio) with `z-index: 0`. GeoGebra still measures the box's
  real width when it is made. The `z-index: 0` matters: GeoGebra's own white
  preview inside the box has `z-index: 90` and drew over the card until the
  box became a stacking context (measured, Chromium).
- **WebKit needs `contain: size` on that box** (#756 implementation review
  H1). Positioned so, WebKit took the box's height from GeoGebra's unscaled
  content, not from the ratio: 358 × 360 under a 358 × 201 card at a 390 px
  window, 358 × 500 under 224 for the 800 × 500 sketch, 750 × 500 under
  469 at 1400 px, so the white box hung below the card over the caption
  and the attribution until the sketch drew. The figure's height never
  changed, which is why the height readings did not see it. With
  `contain: size` the box equals the card in Chromium and WebKit at 1400
  and 390 px, for the sketch from a file and the one from lines. The
  review measured `overflow: hidden` and `right: auto; width: 100%` and
  rejected both (WebKit still 360 and 500). Chromium kept the ratio
  without it.
- **The card is `box-sizing: border-box`.** Its 1 px border was outside the
  sketch's shape, so the card was 362 px tall where the box is 360, and the
  page jumped 2 px when the sketch arrived. Now the figure is 433.58 px
  before the press, through every change while it opens, and once drawn, in
  both engines; the resting picture is 2 px shorter than before #756, by
  design, and the drawn sketch is exactly as before.
- **Theme and motion.** The words sit on a `var(--light)` panel in
  `var(--dark)` and `var(--darkgray)`: contrast 12.13 and 7.24 in light,
  16.27 and 13.28 in dark. The check sets each theme itself (the page's
  `saved-theme` and the browser's `prefers-color-scheme`): Quartz takes the
  theme from the browser, and headless Chrome follows the Mac's
  appearance, so until the review (M1) both of its readings were dark on a
  Mac in Dark Mode. The ring is still under
  `prefers-reduced-motion: reduce`; the words carry it.
- **"Up to a minute"** is `GIVE_UP_MS`; "the first time" because a later
  open is quick once the browser has the engine (the review measured a
  second open after a reload with Netlify's default headers: 15 answers of
  304, 0 engine bytes, about 0.1 s; a private window starts again).
- **What still moves, after the sketch draws.** A sketch whose lines
  GeoGebra refuses gets the list of those lines under it once they have
  run (128 px on the fixture's 13-line sketch, +136 px at 1400 px and
  +187 px at 390). That is the list arriving, not the loading state, and
  it is the same as before #756.
- **The check** (`browser-checks/geogebra_applet.mjs` item 13) presses the
  first sketch with real pointer events, holds the engine's first request
  (`Fetch.requestPaused`) while it reads the card's words against the
  contract, the contrast in light and in dark (each set by the check), that
  the box lies exactly under the card (within 1 px each edge), the ring
  with and without reduced motion, and the figure's height and the page's scroll height on
  every change and every frame until drawn (within 1 px); then presses a
  fourth, unopened sketch with its file refused (`Fetch.failRequest`) and
  reads `couldNotLoad` below it with the button back. That wait
  (`browser-checks/lib/refused_sketch.mjs`, #819) first confirms the press
  landed, presses once more if it did not (a NOTE line in the log), and then
  waits 75 s, past the page's own 60 s `GIVE_UP_MS`; it once waited about 20 s
  after a press it never confirmed, and failed a gate now and then on a busy
  Mac with an empty message. With the refusal held back 25 s in a real Chrome
  the old wait fails with that same line and this one passes. Since
  2026-12-25 every wait for the page has that 75 s ceiling, and a drag one of
  10 s (`DRAG_CEILING_MS`); the half-second pauses before requests are counted
  stay, since they look for nothing. Before, opening a sketch
  was waited for about 30 s, half the page's own limit, and a drag was read
  0.1 s after the pointer let go. A sketch is now waited for until it opens
  or the page says it could not, and a drag until the sketch shows it; the
  must-fail drag, which must move nothing, is given the same 10 s. On dev's loader it
  fails twelve ways per phase, the 393.6 px jump among them. The box-under-card
  reading cannot fail in Chromium, which kept the ratio without the fix;
  the same reading in headless WebKit (outside the gate, Playwright) fails
  without `contain: size` at 390 px and for the 800 × 500 sketch at 1400 px,
  and passes with it. It takes no
  screenshot: `Page.captureScreenshot` made Chrome fetch the theme's font
  again after the tap, which the off-site count reported.
- **Rejected.** A grid on the figure to stack the card and the box (it stops
  the vertical margins of the caption, the lines and the attribution from
  collapsing, so every sketch's resting spacing would move; plan review M5).
  A wrapper element (the loader, the quiz and the print code find the card,
  the box and the message as the figure's own children). Keeping the box
  hidden until the sketch draws (GeoGebra would measure a zero width). A
  progress bar (GeoGebra's loader reports no progress). A timed wait in the
  check to see the in-between state (the held request is the dependency).
- **The words are centred by their margins across the whole card**
  (`left: 0; right: 0; width: max-content`). A first try with `left: 50%`
  left them half the card to wrap in: 178 px wide in a 358 px card at a
  390 px window, four lines tall.
- **Known limit.** The words are 57 px tall (two lines, measured in both
  engines). A sketch four times as wide as it is tall, in a 390 px window,
  has an 89.5 px card, and they fit; a card shorter than 57 px (wider than
  about six to one on a phone) clips them at the card's edge rather than
  push the page. Measured headless only, not on a device.

**The fence's commands** (#578 stage 3, `geogebraFences.commands`) run once
the sketch has opened, one line at a time, and a line GeoGebra refuses is
shown under the sketch — `lineCouldNotRun`, "Line {line} couldn't run:
{said}", with GeoGebra's OWN words. Measured on the adapted engine,
Chromium 1243 and WebKit 2359: **`evalCommand`'s answer cannot be used** —
it is `false` for scripting commands that work (`SetValue`, `SetColor`,
`ZoomIn`) and for real errors alike, and `asyncEvalCommand` resolves `""`
for both, before any dialog. GeoGebra's error dialog tells them apart, but it
is added 1–10 ms AFTER the line returns, a few tasks later — so reading the
page straight after a line finds nothing, and waiting a fixed time would be a
guess. What the loader does instead: after each line it also runs
`endOfLine` (`PlantoirEndOfLine()`), a command GeoGebra does not know. Its
dialog always comes, and always after the line's own (every contract case,
in order, in both engines), so any dialog that arrives before the marker's is
the line's. A MutationObserver on the applet reads each dialog's message
lines (`.dialogContent .gwt-Label`, without the title or buttons) and then
CLOSES it through its own button as it is added, before it is drawn (#755,
below); the wait ends when the marker's
dialog arrives — 1 to 9 ms a line — with a 10-second last resort for all the
lines together. Dialogs are on while the lines run (`errorDialogsActive`) and
turned off after, so nothing a student does opens an error dialog. The refused lines do
not print. `browser-checks/geogebra_applet.mjs` plants every contract case in
the fixture's commands sketch and reads exactly the refused ones, in
GeoGebra's words, and that `SetValue(a, 3)` set `a` to 3; its must-fail (the
loader reading `evalCommand`'s answer) reported every working scripting line.
**Rejected:** `evalCommand`'s answer; `asyncEvalCommand`; a fixed wait after
each line; checking commands at build time (GeoGebra's parser runs only in
the browser). A line that does nothing without being an error (`SetValue` of
a name that does not exist) raises nothing and is not said — a known limit.
Unmeasured, and so said here rather than relied on: a dialog GeoGebra
opened while the SKETCH was loading, still open when the lines start, would
arrive before the first line's marker and be blamed on line 1 (stage 3+4
review item 4).

**Each dialog is closed, never removed (#755, v1.9.3).** Until #755 the
loader took each dialog off the page (`dialog.remove()`). Every one of
GeoGebra's dialogs is modal: it lays a translucent shade
(`.gwt-PopupPanelGlass`) over the sketch, inside the applet's own frame, and
the app ignores pointer input while it is open; only the dialog's own close
takes the shade away and lets go. Removing it did neither. A 14-line sketch
(three `Slider` lines, `SetValue`, `SetColor`, `SetLineStyle`,
`SetLineThickness`, a point, `ZoomIn`) left 14 shades, one per marker,
which together read as a black box, and its slider could not be dragged.
Measured 2026-11-10 over HTTP on `[::1]`, headless Chromium 1243 and WebKit
2359 (Playwright 1.63), slider `a` dragged with real pointer events and read
back with `getValue`:

| Loader | Shades left | On top at the sketch's centre | `a` before → after the drag |
|---|---:|---|---|
| Before #755: dialogs removed | 14 | a shade | 1 → 1 |
| The issue's first proposal: dialogs AND shades removed | 0 | the canvas | 1 → 1 |
| Dialogs closed through their own button (shipped) | 0 | the canvas | 1 → 3 |
| No error dialogs at all (`setErrorDialogsActive(false)`, no marker; a control) | 0 | the canvas | 1 → 3 |

The same in both engines; two such sketches on one page left 30 shades
(14 + 16) before and none after, both sliders moving; the fixture's commands
sketch left 17 (13 markers and 4 refused lines) before and none after, its
four refused lines word for word as before. A `.ggb` file sketch runs no
lines and was never affected. GeoGebra 5.4.933.1's dialogs for a refused
line or the marker have "Close" beside "Show Online Help", or "OK" alone;
the loader presses a lone button, otherwise the plain text button
(`materialTextButton`), never the help button, which opens geogebra.org.
`click()` closes the dialog at once, before it is drawn — it is off the page
when the call returns, in both engines — so no dialog is ever seen. A dialog
a later engine does not close that way is still taken off the page, so it
is never drawn either; `browser-checks/geogebra_applet.mjs` would then fail
on the drag. The loader calls no internal name of the engine's: they are
scrambled and hold for one pin only.

Why #578's own measurements did not show it: its browser check read the
page's DOM — the refused lines, `a` set to 3, no `.dialogComponent` left —
and never looked at what was drawn over the sketch or tried to move
anything, and its fixture's `a` was a plain number rather than a slider.
The deployed-site check at v1.9.1 (#711) opened a `.ggb` FILE sketch, which
runs no lines. The check now counts shades (zero, document-wide), asks
`elementFromPoint` what lies at the sketch's centre (its canvas), and drags
the fixture's slider `a` with `Input.dispatchMouseEvent`, requiring its value
to change; its MUST-FAIL removes one dialog the old way (and its shade) from
the same applet and requires the same drag to leave `a` where it was. Against
the old loader it fails on all three; against the fix it passes, three runs
out of three. `scripts/test_geogebra.py` → `DialogClosingTextPinTests` is a
text pin on the loader's source, nothing more — the one guard the Windows
suite can run.

**The last resort keeps watching until the last marker comes (#755).**
Turning dialogs off does not stop one already queued: a refused line and a
marker run with dialogs on, then dialogs turned off in the same task, still
drew both dialogs a few milliseconds later (measured, both engines). On the
10-second last resort the loader used to disconnect its watcher at once, so a
dialog still on its way would have been drawn, modal, and left over the
sketch. It now counts markers run and markers seen, and lets go only when the
last marker run has arrived — the ordinary end at once, the last resort when
the engine catches up — closing whatever comes meanwhile. No clock. A marker
that never arrives would leave the watcher on the applet for good, closing
every dialog a student opens with a tool (Slider, Text, Rotate…) in a
`toolbar: true` sketch the moment it opens. So on the last resort it also
lets go at the student's first `pointerdown` or `keydown` inside the sketch
(capture phase, once; both listeners are removed when it lets go the
ordinary way), since any dialog a student opens follows their own input.
Measured 2026-11-10, headless Chromium 1243 and WebKit 2359 over HTTP, the
last resort forced by a marker that brings no dialog (it took 10.3–10.4 s):
a dialog queued before any touch was closed (0 left open, 0 shades); after a
pointerdown on the sketch, the next dialog stayed open (1 open, 1 shade); on
the ordinary end the watcher had already gone and a later dialog stayed
open. **Known limit, accepted:** on the last resort, a refused line's dialog
that arrives after the student's first touch is drawn over the sketch, and
the student closes it by hand — GeoGebra's ordinary behaviour.
The forced give-up measurement above (the touch let-go) was a one-off in
headless Chromium and WebKit and is in no gate: `verify.sh`'s browser check
does not force the last resort.

**Rejected for #755:** removing the shades as well as the dialogs (the
issue's first proposal — the picture comes back, the sketch still ignores
every drag, measured above); removing every shade in the document (would
take the shade from a dialog a student has open in ANOTHER sketch, and
still leaves this one modal); opening no error dialogs at all and finding
refused lines another way (the control row above: it moves, but it loses
GeoGebra's own words for a refused line and cannot see a failed `SetValue`
or `SetColor`, which evalCommand's answer already showed it cannot tell from
a working one — a change to `geogebraFences.commands` and to what a teacher
reads, for Russell to decide, not a hotfix); calling the engine's internal
close (scrambled names, one pin only). **Not measured:** why the issue saw
the sketch look fine from `file://`; a class site is always served over HTTP.

**The reset icon puts a sketch back to how it opened (#792, v2.0.0).**
Every sketch is made with `showResetIcon`, GeoGebra's two arrows in a circle
at the top right of the graphics view. Russell found on 2026-11-12, in
Safari on an iPad, that pressing it on a sketch written as lines left an
empty grid with axes. Measured the same day over HTTP on `[::1]`, headless
Chromium 1243 and WebKit 2359 (Playwright 1.63), the icon pressed with a
real pointer (move, press, release at its place, never `.click()` or the
applet's own `reset()`, #761), on the fixture's file sketch and its
commands sketch:

| Loader | Sketch | What `getAllObjectNames` holds after the press | `appletOnLoad` again? |
|---|---|---|---|
| Before #792 | written as lines | nothing (`f,g,a,A,c` before) | no |
| Before #792 | from a file | the applet is gone: an empty white box | yes, and the loader removed it |
| #792 | written as lines | `f,g,a,A,c`, `a` back at 3, `A` at (1, 2) | yes |
| #792 | from a file | `A,B,f,m`, `A` back at (−3, −1) | yes |

The same in both engines. **What the icon is:** no element of the page.
GeoGebra 5.4.933.1 paints it onto the graphics view's canvas; its centre is
24.5 px in from the view's right edge and 22 px down from its top, in the
sketch's own pixels, scaled with the sketch (`geogebraFences.reset.icon`;
the same on the 640 px file sketch, the 800 px commands sketch, and an
800 px one with the toolbar and the algebra view). **What reset does:** it
reloads the file the applet was loaded with, and calls `appletOnLoad` again
when there is one. A sketch from a file therefore came back, and the
loader's guard at the top of `appletOnLoad` (`if (settled || !samePage())`,
written for a load that arrives after the student was told it did not
open, or after the page changed) then removed it at once. That half was
not in the issue, which expected a file sketch to be fine; it shipped in
1.9.0 alongside the other. A sketch written as lines is loaded empty and
built afterwards, so its reset reloaded nothing, and nothing told the page:
no second `appletOnLoad`, and no event from a client, add or clear listener
registered on the applet.

**What the loader does now.** A second `appletOnLoad` on a sketch that has
already opened (`opened`) is its reset: the sketch is kept, its entry in
`open` takes the applet handle the reload passed (printing and the page
change use it), and error dialogs are turned off again. Once a sketch's
lines have run, `keepAsStart` loads what they built back in as the
applet's file (`setBase64` of `getBase64`), and only then is the figure
marked as having run its lines. That load does not call `appletOnLoad`
and took 41 to 65 ms; the whole open took 569 to 668 ms in Chromium and
549 to 622 ms in WebKit, one run each. Reset then reloads that file like
any other: every object, each slider at the value the lines gave it, the
view the lines zoomed to. Pressed five times in a row, it came back as it
opened, in both engines. No line runs again, so a reset opens no dialog
and lays no shade; dragged after a reset, slider `a` and point `A` both
moved.

**What the load changes.** It looks the same, and every object's XML is
the same before and after (styles, fixing, labels, captions, layers,
conditions to show, dynamic colours, scripts; the view and the
perspective too, but for float noise of about 1e-14), measured by the
#792 review. Three things differ. A selection the lines made
(`SelectObjects`) is cleared. Random numbers (`RandomBetween` and the
like) are drawn again by this load, and again by every reset. And the
picture is not identical: WebKit stops drawing a 1 px frame round the
applet (about 2,600 px), and Chromium redrew one patch of 46 px on a sketch
with the toolbar and the algebra view; the fixture's sketch and the
toolbar sketch compared equal in the implementer's screenshots, so "the
same picture" holds for those and not in general. **Redrawn random
numbers are not a fault a teacher would mind**, and they are left as
they are: a reset of a sketch from a file has always drawn them again,
because that is what GeoGebra does when it loads a file, and a teacher
who writes `RandomBetween` into a sketch with a reset icon gets a new
example each press, which is how such sketches are used on geogebra.org.
Avoiding it would mean rewriting the random objects into fixed numbers
before keeping the file, which changes what the teacher wrote and would
make a lines sketch behave differently from a file one.

**Only a whole run is kept** (#792 review M1). `keepAsStart` is called only
from a construction the lines ran on from start to end. Before the lines,
the loader puts a hidden, auxiliary number into the construction
(`plantoirLinesUntouched`) and takes it out after. A reset while they run
empties the construction (or reloads the file) without it, and nothing
else tells the page, so when it is gone the sketch starts again from its
file, or empty (`newConstruction`), and the lines run again, three tries at
most. Lines that gave up (`giveUpSeconds`) are not tried again, and
nothing is kept from them. Nothing is kept either when `getBase64` gives
no file: the review found that `setBase64("")` empties the sketch and
never calls back (the pinned engine always answers with a file, so this is
a guard, not a case met), so the loader leaves the sketch as its lines
left it, lets presses through at once, and a reset empties it as before
#792.

**Presses and keys are held while the lines run.** `holdPresses` stops a
person's presses, touches, Space and Enter on the sketch (capture phase,
only `isTrusted` events, so the loader's own `click()` on a dialog's button
still reaches it; holding those as well left 17 shades in the first try).
Measured on a 163-line sketch with the icon pressed again and again until
its lines were done (14 to 17 presses): without the hold, 5 of its 155
objects were left in Chromium and 8 in WebKit; with it, all 155. The reset
icon is also in GeoGebra's own keyboard cycle (the review: Tab four times
then Space resets a file sketch; Enter does not), so Shift+Tab then Space,
again and again with the focus in the sketch, reset it while its lines ran:
130 of 155 objects left in Chromium and 0 in WebKit, one run each, and
that half kept as its start. With Space and Enter held as well, all 155,
one run of the lines. With the hold taken out and the marker left in, the
lines ran twice in Chromium and three times in WebKit and all 155 were
kept, so each half of the fix works alone. Tab still moves the focus while
the lines run, and Space still scrolls the page when the focus is outside
the sketch (723 to 810 px in Chromium, 725 to 929 in WebKit).

`browser-checks/geogebra_applet.mjs` item 11 checks the reset in each
phase: a real drag on slider `a` and on point `A`, a real press at
`geogebraFences.reset.icon`, then the construction read back until it is
what the sketch opened as (its own state is what is waited on; ten seconds
is only the bound), no shade, the canvas on top, and a drag that moves it
again. A press that misses the icon is reported as that, not as a broken
reset. Item 12 opens a third sketch on page B, 150 lines that each make a
point (planted by `verify.sh`), and presses Shift+Tab then Space with real
key events, with the focus in it, until its lines have run; all 150 points
must be there, and again after a press on its reset icon. Against the
loader before #792 (the old file put back, spliced into a built site, the
new file restored) item 11 fails on both sketches, in both phases; against
the first version of #792, without the keys held, item 12 failed with 82
and 75 of 150 points. This check runs Chromium only (it speaks the DevTools
protocol and carries no packages); since #807 the drag, the reset and the
keys while lines run are also rows of the rendered check, which runs them in
WebKit as well on every `verify.sh` (R). `scripts/test_geogebra.py` → `ResetKeepsTheSketchTextPinTests`
is a text pin, for the Windows suite.

**Rejected for #792:** running the lines again after every reset (on a
sketch loaded empty nothing tells the page that a reset happened, and each
run would open the lines' dialogs again, which #755 had to tame); hiding
the icon on sketches written as lines, the issue's fallback (not needed: it
works on both kinds, in both engines, and a student loses the quickest way
back); turning the icon off and drawing one of our own; holding every key
while the lines run (Tab must still move the focus); calling the engine's
internal reset or its scrambled names; any fixed wait after the press.
**Touch:** the review measured an emulated touch tap on the icon at phone
width (390 px wide, the sketches scaled to 0.45 and 0.56; Chromium with
`isMobile`, WebKit with `hasTouch`): both sketches came back in both
engines with the fix, and were emptied and removed without it. An iPad
itself is not measured. A press during the lines does nothing rather than
being remembered for later. **No trail event:** a student's press on a
published site is not something the teacher did in Plantoir.

**A failed fetch is not remembered** (stage 3+4 review item 4). With no
saved copy, every build asks geogebra.org again, and a build while it does
not answer waits up to `fetch.requestSeconds` (15 s) for each request — the
materials API and then the `.ggb` — before saying
`materialCouldNotBeFetched` for that sketch. A download cut off on the way
(fewer bytes than its `Content-Length`, or a chunked answer that stops) is
the same problem, and nothing is kept from it; whatever else a fetch raises
is that one sketch's problem too, so the teacher's own `file:` sketches on
the same site are never taken down with it (05 → item 9). A saved copy, once made, survives every clear of the course's builds folder, so a link synced from another Mac, or a course restored from a backup, costs this Mac its built sites and not its copies (#789; 05 → "The kept copies of geogebra.org sketches survive the clear").

**The policy.** A published Netlify site is sent `script-src 'self'
'unsafe-eval' <hashes>` (netlify_badge.py). The stock engine never loads
under it; the six replacements make it load unchanged (02). Every browser
check serves on `[::1]`: GeoGebra's loader runs its 7.9 MB main file as
INLINE text on `127.0.0.1`, `localhost` and `apps-builds.`, a path no class
site takes. Measured with the stock `web3d.nocache.js` and `cache.js` put
back in the clone: no sketch opened, and Chrome said "Executing inline script
violates the following Content Security Policy directive".

**Quartz's page change.** It replaces `<body>` and drops every `<head>` child
without `spa-preserve`. Each applet is removed (`api.remove`) when the page
changes, which also takes GeoGebra's own styles and libraries out of
`<head>` (measured: 8, then 0); the next tap puts them back, and a second
sketch opens in about 255 ms rather than 0.6 s. What keeps it working is
GeoGebra's hidden loader frame going under `<html>`, which Quartz keeps
(replacement 3): measured with it reverted in the clone, Chromium 155 opened
no sketch after a page change, plainly served and cross-origin isolated.
**Rejected:** the plan's MutationObserver marking what GeoGebra adds to
`<head>` `spa-preserve` — measured in stage 2, it changed nothing while
`api.remove` runs (0 kept either way) and every sketch opened without it;
and leaving applets in place so their libraries stay (each keeps its memory
and listeners for the rest of the visit).

**What `api.remove()` leaves behind** (stage 2 review, measured in Chromium
over 45 applets opened and removed one page change at a time): about 9
listeners, 18 detached nodes and 0.1 MB per applet — the heap went from 27.6
to 32.0 MB — while `<head>` stays clean (46 children before, 35 after: what
GeoGebra added is gone). A student would have to open hundreds of sketches in
one visit for it to matter; a reload clears it. An iPad could not be measured
here.

**A tap that finishes after the page changed marks nothing** (stage 2 review
item 3). The loader counts Quartz's page changes (`pageChanges`, raised in
the page's cleanup); a sketch whose `appletOnLoad` or 60-second give-up
arrives after the count moved is removed at once and touches no figure —
`figure.isConnected` alone is not enough, because Quartz's page change can
keep an element that looks the same on the new page.

### Q4. On paper, and the attribution

A loaded applet prints its canvas cropped (measured in the plan), so the
handout's prepare step and ⌘P's `beforeprint` put a picture of each open
sketch beside it (`api.getPNGBase64`, which answers at once — `beforeprint`
gives no time to wait), and the print styles show that picture in place of
the applet. Nothing is moved or replaced, so nothing has to be put back after
the print (#576's rule holds without a restore). A sketch that was never
opened prints its thumbnail; one with neither prints its description. The
button never prints. Headless Chrome's `printToPDF` fires `beforeprint`
(measured), so ⌘P is covered by the browser check; Safari is checked by hand
as for #576 (headless WebKit cannot print; the rendered check's print row reads
the handout's layout in WebKit, R).

GeoGebra's licence asks for "Made with GeoGebra®" and a link to
https://www.geogebra.org on every applet: the link is under every sketch on
screen, and on paper, where a link cannot be followed, one short line
("Made with GeoGebra · geogebra.org") with the address printed under it as
plain text. A sketch from geogebra.org (stage 4) is CC BY-NC-SA 4.0, which
asks for the author, the source and the licence: under it, "Made with
GeoGebra® · by {author} · CC BY-NC-SA 4.0", the author linked to the sketch on
geogebra.org (`https://www.geogebra.org/m/{id}`) and the licence to
`https://creativecommons.org/licenses/by-nc-sa/4.0/` (`rel="license"`); on
paper "Made with GeoGebra · by {author} · CC BY-NC-SA 4.0" with the three
addresses printed under it as text. The author is the API's
`creator.displayname`, else the user name, else the sketch's own address, so
the card never says "by" and nothing. A sketch from the teacher's own file
names no author or licence: the file is theirs, and nothing in it says
either. The addresses are contract values (`geogebraFences.attribution`).

### Q5. Dark theme

The card follows the theme; the applet stays white, because GeoGebra has no
dark applet, inside it.

### Q6. Measured (2026-10-24, M4 Pro, macOS 26.6, Chrome for Testing 155)

On the verify fixture's clone, served on `[::1]` under the publish's own
`_headers`, plain and then cross-origin isolated (COOP + COEP): nothing
fetched before a tap; the planted sketch open in 582–612 ms, 16 requests,
8,917,110 bytes as served and 2,835,223 compressed; a sketch from commands
40 ms after; after a page change 253–259 ms and back again 253–263 ms; 0
refusals by the policy, 0 requests off the site (the theme's own font
requests before the first tap are Quartz's, not GeoGebra's). The slope-angle
sketch (1,594,544 bytes): 698–769 ms, 18 requests, 10,644,945 bytes
(4,473,431 compressed — the button said "about 4.5 MB").

### Q7. In a self-check question (#578 stage 5, `geogebraFences.quizzes`)

A sketch works in a quiz's **question** (the lines after its title, before
the choices) and in its **explanation**, and is **refused in a choice**:
`quizCallouts.words.problems.sketchInAChoice`, in `recognise.order` after
`choicesAndAnswer`. A choice is a click target — its label wraps the box,
so dragging a point would pick it — and the shuffle moves the choices
(`fieldset.appendChild`, on load and after every print). **Rejected:**
allowing it and putting the applet back after each move. Both sides find it
the same way, so the safety net stays silent: `quizzes.py` notes a
geogebra fence opened inside an item of the boxed list (`_fence_language`);
the site (`modelOf` → `QuizModel.sketchInAChoice`) looks for a
`plantoirGeoGebra` node — or a geogebra code block the build could not show,
since the folder check refuses it either way — inside an item of the first
boxed list. A sketch in a plain list in the question is fine. Four
`recognise` cases (a sketch in a choice; in the question with commands that
read like choices, `- [x] 2` and `[1, 2]`; in an explanation; in a plain
list) are run by `test_quizzes.py` and planted on verify.sh's Quiz Fixture
(6k). Three `keys` cases put a fence in a question and in an explanation,
and `check_geogebra_rules_against_the_site.py` now runs every page through
the quizzes' own text hook (`nestedTitlesOwnTheirLine`, which adds a line
after a nested callout's title) before the site's Markdown reader, as a
build does.

**Measured** (2026-10-24, the dev-test image, one page with a sketch in a
question, one in an explanation and one in a choice):
- **The transformer order changes no HTML.** GeoGebra wired after Quizzes
  built the page byte for byte the same (one random explorer id apart);
  the one difference was the page's search text. Quartz's Description runs
  before the sketch's card exists, but the quizzes' html stage makes the
  search text and summary AGAIN from the finished tree — so with GeoGebra
  first, a quiz page's search text carried "Open the sketch (about 2.9 MB)"
  and "Made with GeoGebra®". `withoutAnswers` now reads a
  `figure.pl-geogebra` as its figcaption alone, what Description reads on
  every other page. The order stays Figures, GeoGebra, Quizzes, Tasks,
  pinned by `WiringTests`.
- **An html node renders the same page** (Quartz parses raw HTML into
  elements), so `data.hName` is not about the look: the quiz reader finds a
  sketch by the node's TYPE, and with an html node a sketch in a choice was
  read as a working question while the folder check refused it.
- **In an explanation**, nothing of the engine is fetched when the page
  loads, nor once the question is answered and the explanation shown —
  only when its button is tapped (`geogebra_applet.mjs` step 9, both
  phases: 0 and 0 requests, then the sketch open in about 255 ms).
- **After a print** (`beforeprint` then `afterprint`, which put a shuffled
  quiz's choices in Markdown order and back), a sketch open in the question
  is the same applet in the same place, outside the choices, and still runs
  a command (`plantoirAfterPrint = 7` reads back 7). Print moves choices
  only.

**Must-fails** (each red, then restored; the site's by a mounted copy of
the one file in a scratch build, the repository untouched): GeoGebra wired
after Quizzes → both `WiringTests`; an `html` node → the choice case read as
`single` on the site and the safety net's `readDifferently` line; the
`sketchInAChoice` check removed → `test_quizzes.py`'s recognise case, and on
the site the same `single` and safety-net line; one quote marker taken off a
quoted fence's lines (`markdown_code._QUOTE_MARKERS`) → `test_geogebra.py`
`test_every_key_case`, and in the build the explanation's sketch left as
code; the search-text branch removed → 6i-g's quiz-page check.

## R. The rendered check, in Chrome and in Safari's engine (#597, #807, v2.0.0)

Nothing here changes a site. It is the check that every kind of diagram,
sketch, graph, formula, quiz, task box and runnable program on a built site
works when a student's press reaches it, in **Chrome for Testing and in
Playwright's WebKit build** (Safari's engine), and that the page reported
nothing and asked nothing of a host it should not. This piece (597a) runs it
locally in `verify.sh`; the second half of #597 runs the same file against
the deployed test sites on every host in a list, where the hosts the site
still asks today are counted expected failures and the cold visit takes
#625's two routes as well (documentation/07-deployment.md → "Rendered in two
browsers, on the deployed sites (#597)").

**The pieces.**

| File | What it is |
|---|---|
| `browser-checks/rendered_features.mjs` | the checker: `--site <folder>` serves a built site itself, `--base <url/> --host <name>` reads a deployed one; `--expect-red <sabotage>\|all` proves the rows see |
| `browser-checks/rendered_rows.json` | the rows, what each passes on, the sabotages and what each may turn red, `thirdPartyHostsToday`, the expected console lines per host, `refusedByDesign`. Data both platforms run |
| `browser-checks/fixtures/rendered/` | nineteen Markdown pages (Diagrams, Every Diagram, Graphs, Plots, Python, Swift, Quiz, Quiz Diagrams, Quiz Last, Tasks, Sketch, Embeds, Handout, Wrapped Text, Anchor, Simulation, Music, Models, Circuit) |
| `browser-checks/lib/plant_rendered.py` | plants them as `Rendered Check/` in a course, makes the sketch, PDF and picture they show (recipes, not binaries), shares the folder; `remove` takes it all out again |
| `browser-checks/lib/site_server.mjs` | serves a folder as the hosts do: addresses without `.html`, every response with the headers the site's own `_headers` gives its path (read as Netlify reads it, the path lower-cased), on `[::1]` (GeoGebra's rule, Q) |
| `browser-checks/lib/refused_by_design.mjs` | tells a refusal the policy makes on purpose (Netlify's badge, refused in the srcdoc frame its appended loader builds) from the site's own script refused; `test_refused_by_design.mjs` beside it |
| `browser-checks/lib/allowed_by_ruling.mjs` | what the owner let the check leave out (`rendered_rows.json` → `allowedByRuling`), by name and by ruling, never in silence; `test_allowed_by_ruling.mjs` beside it |
| `browser-checks/lib/sabotage.py` | breaks a COPY of the site one way at a time; refuses a real site |
| `browser-checks/package.json`, `package-lock.json` | `playwright-core` pinned exactly at 1.63.0; the pin names the WebKit build |
| `browser-checks/fetch-browsers.sh` | installs the driver from the lockfile and the engine into `~/Library/Caches/Plantoir-dev/browsers/playwright/`, copying WebKit from Playwright's shared cache when it is there |
| `browser-checks/lib/plant_phet.py` | `fetch` downloads the Simulation page's PhET simulation once into the dev cache (`PLANTOIR_PHET_CACHE`, else `~/Library/Caches/Plantoir-dev/phet`), refusing a file whose SHA-256 is not the one `rendered_rows.json` pins; `plant` puts it where a build keeps its downloads, so the fixture build asks PhET nothing (#674). Run `fetch` once per Mac: with no copy the Simulation page is left out and its rows are SKIPS by name, and with `PLANTOIR_REQUIRE_ENGINES` set a missing copy is a FAILURE |

**The rows** are `rendered_rows.json` → `rows`, each with the words it passes
on: mermaid (drawn, and drawn again after the site's own dark-mode button),
diagram paper (#1251: an ordinary page printed by the browser keeps a diagram
whole and leaves its buttons off), handout diagram (#1252: on a printable page a
diagram's words stand in the middle of their boxes and can be read, from a light
page and a dark one), print theme (#1261: a print leaves a
page's light or dark look as it was), diagram words (#1272: one diagram of each kind, every word readable in both looks), diagram colours (#1272: what a diagram tells apart by colour can be told apart), diagrams on paper (#1261: the same from a dark page as from a light one), handout words (#577: the faces of a printable page are there
as a print begins, and every word has ink before they come), handout words by link
(the same, reached by a link inside the site),
katex, tikz, graph, the four statplot rows (#1093, below), python (Run, then a
line typed live where the host isolates the page), swift, quiz (the contract's words),
quiz drawings (#511: every kind of drawing in a question, a choice and an
explanation, seen as the same drawing is outside a quiz), quiz stays put (#511),
tasks, progress,
geogebra, geogebra drag, geogebra reset, geogebra keys (#807's three: the
drag, the reset and keys while lines run), embeds (deployed sites only),
phet (#674), pdf, print, copy (#759), heading anchor (#604, ported from
`heading_anchor.mjs`), and on every page fonts, clean page and own host;
cold visit (#625) in WebKit only. Presses are Playwright's own, which wait
for the element to be visible, still and topmost at its centre and then
send the engine's own pointer events; drags and keys are the engine's input.
Waits are on the state asked about, with a ceiling.

**The statistical plots (#1093)** have a row on the Graphs page and three on a
page of their own, Plots: every kind and every look a group's bars have, on a
laptop and a phone (`statplot kinds`); the same with every Data line opened by a
press and the page's print styles on (`statplot paper`); and the one sentence in
place of a block with a mistake (`statplot mistake`). What each plot must show,
and how it is measured and judged, is `browser-checks/lib/plots_on_the_page.mjs`,
which `plots_draw.mjs` uses too, on the same page planted by verify.sh as its
Plots Fixture: a new kind of plot is added to that page and that list, once.
WebKit prints to no file here, so its paper is the print styles, and Chrome's
is also read back from a PDF. Everything drawn is judged
by its fill or its outline, but the shading under a normal curve is measured and
not judged, since the curve carries the meaning.

**How each judgement is made, and why.**

- **Every request through the context's router** (`context.route("**/*")`),
  never `page.on("request")` or `context.on("request")`: WebKit hands a
  worker's requests to neither (#597 plan review H1, measured with a
  dedicated worker that fetched from another host). The Pyodide and Swift
  runners both run in workers. A request to a host outside
  `thirdPartyHostsToday` is recorded and then REFUSED by the router, so a
  sabotage's picture never leaves the Mac. A frame on another host counts as
  leaving the site on every page; only the Embeds page's frames on the embeds
  row's `allowedFrames` (YouTube and Vimeo; geogebra.org and PhET until #1207), and what loads
  inside them, are a teacher's embeds (the first version let any frame on
  any page through, implementation review H1; measured: a frame from
  example.com on the Quiz page was green in both engines). The Embeds page is
  judged like every other: until the fixes review (F2) the own-host row
  skipped it, so that rule decided nothing. On a deployed site (`--base`)
  the `thirdPartyHostsToday` hosts still go through the router, but each is
  an EXPECTED line rather than allowed, and a listed host no page asked is
  a failure (`browser-checks/lib/expected_failures.mjs`, #597's second half).
- **A teacher's embed's own console is set aside** (#597's second half,
  measured 2026-11-13 on the Embeds page under `--base`): a console line
  that names, or comes from, a request an embed made, a page error thrown
  by an embed's own script (the first address its stack names), and an
  embed's own failed request are counted in the clean-page row's line and
  not judged; the embeds row judges the frames themselves. Without it the
  row failed both engines on YouTube's advert requests, Vimeo's and PhET's
  fullscreen checks and GeoGebra reaching for the page.
- **A refusal the site's policy makes on purpose is set aside, by what it
  is, never by its words alone** (#597's second half). Netlify appends a
  loader after every page's own `</html>`
  (`<script async src="/.netlify/scripts/hud?variant=public" …>`). The
  loader builds `iframe#nl-badge-frame` and writes the badge into its
  `srcdoc` with one inline script, which the policy `netlify_badge.py`
  writes refuses by design in both engines. `rendered_rows.json` →
  `refusedByDesign` names the host, the two engines' wordings, the `frame`
  the refusal is said in (`about:srcdoc`), the `loader`, and
  `refusalsPerDocument` (1). `browser-checks/lib/refused_by_design.mjs`
  sets a message aside only when all of these hold:
  - it is in those wordings;
  - the browser said it in that frame (the console message's own address);
  - every document the page was sent was read for the loader;
  - there is exactly one for each document that carried the loader.

  The same words said in the page itself fail, whatever the host, so a
  policy that lost one of the site's hashes is still red. A second refusal
  in the frame, or one fewer, fails the page and names the count. The
  first version looked for the refused script in the page's own HTML. It
  set nothing aside on real Netlify (the second deployed run, 2026-11-14:
  2 FAIL, 6 EXPECTED where 8 were predicted), because the script is built
  in the frame at run time. Measured on a stand-in serving Netlify's own
  loader and `hud.js`: Tasks 3, Embeds 2, every other page 1, in both
  engines. What is set aside is an EXPECTED line of the clean-page row,
  with each page's count and what was seen (documents with the loader,
  where each refusal was said, Chromium's named hash, the srcdoc frames'
  scripts), never a pass. Its node test runs in
  `verify-deploy.sh --self-test`; documentation/07-deployment.md has the
  measurements.
- **A row that takes the page elsewhere waits for the page's own index
  request first.** Quartz fetches `static/contentIndex.json` as a page loads
  and nothing catches it, so a reload that cancels it makes WebKit throw
  "TypeError: Load failed" into the page (measured with 0.5 s of latency;
  the first deployed run's Cloudflare red). The tasks reload, the progress
  row's next page and the embeds reload each wait on the page's `fetchData`
  promise first (`untilTheIndexHasArrived`, 30 s ceiling,
  `browser-checks/lib/index_wait.mjs`), the real dependency rather than a
  fixed sleep or a network-idle guess. Reaching the ceiling is never silent
  (597b fix review, d2): the row's line says so with a count, the checker
  prints a `NOTE: index wait` line for it, and `verify-deploy.sh` carries
  that line into its Result block.
- **Until the page is quiet.** Before a page is judged it is scrolled to its
  end a window at a time, so what loads only below the fold is asked for,
  then held until it has asked for nothing for a second and at least 5 s
  have passed since it loaded (ceiling 8 s). The first version closed each
  page as soon as its rows were done, and a request 1, 2, 4 or 12 s after
  load, a frame added at 4 s and a lazy picture or frame 6,000 px down were
  all unseen (fixes review F3). What a page asks for later than that is
  still unseen, and the row's own line says so. A sabotage aimed at a row
  other than own host or clean page holds only until quiet (no 5 s), which
  saved about a minute over the forty sabotages; every plain run, and those
  two rows' sabotages, keep the full hold.
- **The engines never take the front.** Measured 2026-11-13 with
  `lsappinfo front` every 0.2 s through a rows run and the keys sabotage, per
  engine: 287 samples (WebKit) and 276 (Chromium), every one the application
  that was in front before (Finder). Chrome for Testing headless registers
  as a BackgroundOnly application; Playwright's WebKit as a UIElement (no
  Dock icon). Neither became the front application in any sample, and no
  launch option is needed. (A once-a-second run across all four showed
  another program's window test in front twice, during a WebKit run; that
  was the other program, not either engine.)
- **What the router does not see, and how each is caught** (implementation
  review M1, measured with a script of the site's own asking example.com):

  | Request | Chromium | WebKit | How the row sees it |
  |---|---|---|---|
  | dedicated worker, nested worker, `sendBeacon` | routed | routed | the router |
  | shared worker's requests | not seen | not seen | none can be: starting a shared worker fails the row, and the check refuses to start it |
  | service worker's requests | routed | not seen | the context blocks service workers, and registering one fails the row |
  | a sound or film of another host's | refused unrecorded | refused unrecorded | recorded before it is refused (media is never played), which fails the row |

  Still out of sight, and said in the own-host row's line: anything asked for
  after the quiet period. An open connection (a WebSocket, WebRTC) is not
  judged at all, on purpose: it is not a file loaded from another website
  (rulings 289 and 291). A
  `preconnect` opens a connection and asks nothing, so there is nothing to
  judge. The site uses none of these today.
- **Rendered, but wrongly.** Four faults the first version passed in both
  engines (implementation review M2) are rows' assertions now: the graph must
  draw each of its two lines, not only one; both formulas must be set, with no
  TeX left in the page's text; the quiz must give nothing away before a press
  (no feedback, nothing ticked, no answer shown, every choice alike); and the
  KaTeX_Main face, once loaded, must draw its own letters. That last one is
  measured as a width: 17 letters at 40 px in `"KaTeX_Main", monospace`
  against `monospace` alone, 385.6 px against 408.1. Another face's file
  served under KaTeX_Main's name still loads (its status is `loaded`), but
  draws no letters, so the text falls back and the widths match to the
  pixel. Three more from the fixes review (F5): the TikZ drawing must have
  marks inside it that take up room (an emptied svg kept its 175 by 138 px),
  the graph's curves must be stroked visibly, and the handout's answers must
  be folded on screen before anything is printed. Digits and the space are
  left out of the KaTeX string because
  KaTeX_Size4 carries them and moved the width by 28 px.
- **Fonts by what loaded.** `document.fonts.check()` answers true for a
  family that does not exist, in both engines, and in WebKit for a face whose
  file failed to load (review H4, measured). The katex and fonts rows call
  `document.fonts.load()` and then require a `FontFace` of the family whose
  status is `loaded`; for the theme's fonts, at least one face of each family
  that is not one of the device's own, since `display=swap` loads only the
  weights the text uses.
- **Copy through a spy.** WebKit refuses `navigator.clipboard.readText()` and
  throws "Unknown permission" for `grantPermissions(["clipboard-write"])`
  (review L1), so the row wraps `writeText` (passing through to the real one,
  whose promise must resolve) and compares its argument with the block.
- **Print without a printer.** The print frame's `print()` is replaced as the
  frame appears (the Chrome checks' stand-in, which sends `beforeprint` and
  `afterprint`); what the print layout made is read at that moment: pages,
  the diagram drawn on them, and the Latin Modern face's status. This runs in
  WebKit too, which `print_handout.mjs`'s PDF read-back cannot.
- **The heading anchor needs a nudge on this Mac.** Measured 2026-11-13:
  served locally every piece above the heading has its size before the page
  is shown, and WebKit keeps a fragment in view by itself through later
  layout until a script scrolls the window, so with the site's landing
  removed (`scrollIntoView` made to do nothing) the heading still sat at
  0 px in both engines and the row could not fail. The row therefore moves
  the window 400 px by script (what the sidebar's scroll to its entry does,
  #604) and adds 1,500 px above the heading once the page has settled; the
  landing brings the heading back (0 px), and without it the heading is
  left at 1,116 px (Chromium) and -400 px (WebKit).
- **A GeoGebra drag must be paced like a hand.** Playwright's moves sent back
  to back after the press read as a tap in WebKit (point A unmoved) while
  Chromium dragged; with 50 ms after the press and 30 ms between moves, the
  pacing `geogebra_applet.mjs` uses, both drag.

**Proven red, every gate.** `--expect-red all` copies the site (an APFS
clone), applies one sabotage, serves the copy and runs that page's rows in
both engines; it passes only when the aimed row FAILS with its own reason's
words and every other row on the page passes, except those the sabotage's
`alsoRed` names (a missing file is also a console error, so the clean-page
row is named there, with its reason). Every sabotage in `rendered_rows.json`
runs on every gate except one, three at
a time, each in a browser of its own: forty-six sabotages since #597's second
half and #674 (counted with `len(sabotages)` on the merged tree, 2026-11-14:
forty on `dev`, 597b's two and PhET's four), of which `embeds refused` runs on
deployed sites only, so verify.sh's `--expect-red all` runs forty-five and
says the forty-sixth in a NOTE line.

Two things made that reliable, both measured 2026-11-13:

- **The keys row counts points after every press.** With the loader's hold on
  Space and Enter dropped, the presses do reset the construction while its
  lines run, but the other half of #792 (the hidden marker that tells the
  loader a reset got in) then rebuilds all 150. A row that judged only the
  end saw nothing: WebKit was left with 114 of 150 once in four runs,
  Chromium never. Counted after each press, the points fall hundreds of times
  with the hold dropped and never by more than one without it, while the
  lines run. Once every line has made its point, the loader loads what they
  built as the sketch's start, and WebKit's count dips to 0 and back then,
  unbroken; falls are counted only before that. The canvas is focused before
  EVERY press, so each Shift+Tab starts from the same place in GeoGebra's
  keyboard cycle; focusing it only when the focus had left the sketch reached
  the reset icon in some WebKit runs and not others.
- **What presses keys is not run beside other browsers.** With other
  browsers busy, WebKit's key presses went astray: the keys sabotage passed
  in 2 of 3 runs started together and never alone, and on the reset sabotage
  (three at a time) WebKit's points fell while the lines ran with the
  loader's hold in place. So the keys sabotage runs alone, after the others,
  and one engine at a time (with Chromium beside it, WebKit still passed it
  in 2 of 30 runs, fixes review F1); the keys row is judged on that sabotage
  only; and the pages whose rows type (Python, Swift) take WebKit one at a
  time. Everything else runs three at a time.
- **The keys row judges the loader's hold itself (#1200).** While a sketch's
  lines run the loader holds back Space and Enter, and the row fails when one
  Space it presses reaches the sketch's canvas
  (`browser-checks/lib/sketch_lines.mjs`). Until 2027-01-01 it looked only for
  the reset a press causes, which is luck: with the hold gone, presses slowed
  to about 14 for the 150 lines missed the reset icon and the row passed, as
  did 4 of 50 in WebKit at full speed, so its sabotage was gated in Chromium
  only. It is now gated in both engines. The loader's own finishing load also
  empties the sketch for a moment and is no reset: the row tells them apart by
  the loader's calls on the applet. Everything else runs three at a time.

**Measured on this Mac (M4 Pro, 2026-11-13), the EXC2O fixture site, both
engines at once, three runs of the step after the second fixes review:**
the rows in 57 s (the hold until quiet adds about 40 s: they took 14 to 15 s
before it); the 40 sabotages (78 engine runs) in about 150 s, three at a
time with the keys sabotage alone at the end, one engine at a time (344 s
one at a time when there were 21); the whole step in `verify.sh`, its own
build of the fixture site included (about 10 s), 224 to 230 s, so under four
minutes on a run that takes about 25. Before this round it took 137 to 139 s.
With WebKit missing it took 116 s (before this round) and said SKIP twice;
with no engine, 9 s. Cold visits to the isolated Python page: first contentful paint 275 to
283 ms. A census of every fixture page in both engines found no console line
at all and only `fonts.googleapis.com`, `fonts.gstatic.com` and (on a page
with a diagram) `cdnjs.cloudflare.com` asked of other hosts, which is
`thirdPartyHostsToday` as it was then (#566 took cdnjs off it on 2026-12-25 and Google's two on 2026-12-31, so it is empty). Neither engine found a fault in the site the other
did not; what differed was in the check itself (the drag's pacing, WebKit's
keeping of a fragment, the keys sabotage).

**Where it runs in `verify.sh` (6h-r).** In a working folder of its own
(`~/.plantoir-verify-rendered`), from the pristine
`support/example_course/EXC2O` with only `Rendered Check/` planted, with its
own container and builds folder, removed before and after (6e's pattern).
Planting into the course the other checks build would change what that site
carries (its Python pages, its quizzes, its sketches), and a dozen checks
count those. The publish's own two `_headers` writers run on a copy with
`PLANTOIR_CONTRACTS_DIR=../contracts`. (Found in passing: the Mermaid and
GeoGebra steps run `isolation_headers.publish_headers` without it, so it
raises before writing the isolation block and only the badge block reaches
their copies; the GeoGebra check sends the isolation headers itself.) A
build that fails is a FAIL, never a skip.

- **A missing engine is a SKIP by name.** Every pass line names the engines
  that ran ("in Chrome for Testing ONLY (WebKit did not run)"). The summary's
  last lines count every SKIP in the run and repeat them under "All checks
  that ran passed, but N SKIPPED check(s) checked nothing", with the engines the rendered check
  did not run in. With `PLANTOIR_REQUIRE_ENGINES=chromium,webkit` a missing
  engine is a FAILURE, and so is Node older than 22. An engine name the check
  does not know is a FAILURE too, and an engine the variable requires is run
  even if `--engines` leaves it out. The release gate and the director's
  merge gate set the variable (RELEASING.md step 2, the `direct-release`
  skill).
- **What the owner let the check leave out** (ruling 288, 2026-12-28; #893,
  #917; and 313.17) is `rendered_rows.json` → `allowedByRuling`. Each use prints an
  `ALLOWED:` line naming its ruling, and the `DONE:` line counts them; the exit
  code does not change. A `SKIPPED:` line is still something that was not there,
  and still fails a release run. A skip holds in one browser on one platform,
  and only while the browser it is left to runs in the same run.
  - *288.1, on a PC, in WebKit only:* the `phet` row stops before the press.
    Playwright's WebKit for Windows has no Web Audio (measured 2026-12-28, on a
    blank page too), so no simulation starts there. The card, PhET's credit
    line, the page's isolation and nothing being fetched early are still judged
    there, and so are the rows every page carries. The sabotages that need the
    press (`phet tracking`, `phet isolation`, `phet cropped`) are left to Edge.
    Rejected: opening it and excusing what it then says, which would have
    needed two more lines set aside.
  - *313.17 (2026-12-30), which extends 288.1 to music, on a PC, in WebKit
    only:* the `music play` row stops before the press, for the
    same missing Web Audio: with no `AudioContext` the page says the tune could
    not be played before it asks for the player or a sound (seen 2026-12-29 on
    both hosts, while Edge played it). The page's isolation, the `music` row and
    the rows every page carries are still judged there. The sabotages that need
    the press (`music engine`, `music sound missing`, `music percussion missing`) are left
    to Edge.
  - *288.2, on a PC, in WebKit only:* the sabotage `own host media`. That
    WebKit fetches a sound past Playwright's router, so the own-host row cannot
    see one asked of another website there. Edge proves it on a PC, and Safari's
    engine on a Mac.
  - *288.3, in Chromium on either platform:* the exact line "Permissions
    policy violation: unload is not allowed in this document.", only when said
    by a document under the site's own `/static/phet/`. Edge 159 says it of
    PhET's bundled libraries; Chrome for Testing 155 does not yet.
- **Without the network.** Nothing on the site needs it since #566, so no row
  is skipped and `--pretend-offline` is gone; what follows is how it was. (Until then the mermaid row and the diagram
  part of the print row were skipped as well, and the numbers below are from
  then.) The clean-page row sets aside only
  what the absent hosts make a page say, and says how many lines it set
  aside: an unresolved name for Google's fonts. Measured with `--pretend-offline` (Chromium's resolver told the
  three hosts do not exist, WebKit's requests to them failed as an
  unresolved name): 37 OK, 0 FAIL, 6 SKIPPED, exit 3. The first version was
  red on all ten pages there. Fetching the driver or the engine without the
  network is its own line from `fetch-browsers.sh`, and the check then says
  SKIPPED.
- **Exit codes.** Exit 1 always wins over 3, so a missing engine never hides
  a failure.

**Why the 17 older browser checks stay Chromium only.** They drive Chrome
over the DevTools protocol with Node's own `WebSocket` and no packages
(8,330 lines that pass); WebKit speaks no DevTools protocol. Each one, and
whether the rendered check covers it in WebKit:

| Check | Chromium only, because | In WebKit through |
|---|---|---|
| `code_runner.mjs` | its 40-odd cases need `Network.*` holds and `Runtime.evaluate` at exact moments | the python row |
| `swift_runner.mjs` | the same protocol holds | the swift row |
| `wasi_run.mjs` | runs the WASI shim in Node, no browser at all | not a browser check |
| `geogebra_applet.mjs` | `Fetch.requestPaused` holds the engine's request mid-open (#756) | the four geogebra rows |
| `mermaid_draws.mjs` | the #594 policy check, kept as it was | the mermaid row, under the same policy |
| `graphs_draw.mjs` | the page-id cases (#502) need three pages in one session | the graph row |
| `plots_draw.mjs` | light, dark and a phone, contrast measured, the Data line by press and by key, every request (#1093); on paper, `print_plain_page.mjs` and `print_handout.mjs` with `lib/plot_on_paper.mjs` | the four statplot rows |
| `maths_offline.mjs` | refuses every other host through `Fetch` | the katex row |
| `quiz_check.mjs` | every quiz kind, storage refused, print order | the quiz row |
| `task_boxes.mjs` | storage refused, transclusions, the router's reuse | the tasks row |
| `my_progress.mjs` | the manifest's totals across classes | the progress row |
| `print_handout.mjs` | `Page.printToPDF` and poppler read the paper back; WebKit has no print-to-PDF | the print row (the layout, not the paper) |
| `print_plain_page.mjs` | the same | none: ⌘P's paper is Chromium's own |
| `print_fallback.mjs` | it stands in for "WebKit's way" of printing (#576); headless WebKit cannot print, and under `safaridriver` `print()` returns in 0 ms with no event | stays an imitation, by design |
| `text_wrap.mjs` | the wrap layout cases at two widths and on paper | the copy row (#759, found in WebKit) |
| `heading_anchor.mjs` | it switches off Chrome's scroll anchoring, "which Safari has never had" (#604) | the heading anchor row, in the real engine |
| `picture_heights.mjs` | the zero-height layout it proves is the same in both engines (M); only whether the shift is SEEN is WebKit's | none: stays Chromium only |
| `sidebar_page_marker.mjs` | forced colours and per-pixel contrast through the protocol | none |

**Rejected.** Porting the 17 to Playwright, or a shim under them (three to
four times this piece, and `printToPDF` has no WebKit counterpart, so print
would split anyway). Playwright's bundled Chromium (153) beside the gate's
Chrome for Testing 155: the same binary everywhere makes a red in one check
reproducible in another. The engine in Playwright's shared
`~/Library/Caches/ms-playwright`: `playwright install` from any other
project removes builds it no longer pins from there, and the gate would turn
into a quiet SKIP (review M1). Planting the pages into verify.sh's own test
course (above). A per-host or per-engine checker (the 2026-10-31 ruling asks
for a host as an entry in a list). Firefox (not asked for; `firefox-1543` is
cached and the checker could add it by name). Screenshots to judge paint
(blank in headless WebKit until `load`, #625).

### A check ended from outside ends what it started (#906)

The sixteen checks that drive Chrome over its debugging port start it
through `browser-checks/lib/own_processes.mjs` (`spawnBrowser`), not a plain
`spawn`. Before #906 a check ended its Chrome only in its own `finish()`, so
a check stopped from outside left the browser running with no parent.
**Measured** (M4 Pro, Chrome for Testing 155, 2026-11-13): `maths_offline.mjs`
from `dev`, given SIGTERM while it ran, left 11 Chrome processes running
3 s later; the same check through the helper left 0 after SIGTERM, SIGINT
and SIGHUP alike (exits 143, 130, 129). `rendered_features.mjs` is left as it
is: Playwright's `launch` ends its browsers on those three signals by its own
defaults (`handleSIGINT`, `handleSIGTERM`, `handleSIGHUP`). **Measured**
(#934; M4 MacBook Air, 16 GB, macOS 26.6, Chrome for Testing 155.0.8059.39,
Playwright WebKit 2359, 2027-01-01): a TERM, and in another run a HUP, to
`verify.sh` alone while `rendered_features.mjs` ran with both engines up (9
Chrome and 5 WebKit processes before each signal) left no process of either
3 s later, nor 30 s later, and `verify.sh` ended with 143 and 129.

The helper answers a normal exit, `process.exit()`, an uncaught error and
the three signals by ending the children Node has not yet seen end, and only
those: a process the check did not start is never sent anything
(`test_own_processes.mjs` keeps a bystander running beside a killed check).
SIGKILL cannot be answered; measured, a check killed that way leaves its
Chrome. So every browser a check starts carries
`--plantoir-check-of=<checkout>` (Chrome keeps a switch it does not know on
its command line and ignores it), and `node browser-checks/lib/own_processes.mjs
leftovers` names a process carrying this checkout's mark whose parent is gone.
The checkout is written with `encodeURI`, so the mark holds no space: written
plainly, the mark of a checkout `/x/plantoir` was the start of the mark of a
checkout `/x/plantoir two`, and one would have named the other's leftovers.
`verify.sh` prints that line before its browser checks, with the `kill` that
ends them, and ends them only with `PLANTOIR_END_LEFTOVER_BROWSERS=1`, since
the run did not start them. It prints the line again under the summary,
whether the run passed or failed, because the last lines are the ones read.
Ended that way, a real Chrome's twelve processes took about 9 s to go under
load (3 s unloaded), so the self-test waits up to 30 s for it (#933). A signal
to the self-test itself ends every stand-in and sleeper it started, which one
of its own cases holds by ending a copy of it part way. Without `node` the self-test is a SKIP line by name, and
without Chrome for Testing its real-Chrome case is a SKIP line of its own, so
the summary's count of SKIPs includes it.

A signal to `verify.sh` alone reaches the browser check it is running. Only
the browser checks go through `run_check`: during any other step (the image
build, the Docker runs of the Python tests) a signal still waits for that step
to end, as it did before. Bash runs a
trap only after its foreground child ends, so before this a TERM to
`verify.sh` waited for the check to finish by itself (measured with a 6 s
child: the trap ran 6 s later), and with no trap at all bash exited at once
and left the check running with no parent. Every browser check in
`verify.sh` now runs through `run_check`, which starts it in the background and waits on it, so
the signal interrupts the wait at once; `stop_for_signal` passes the signal
on to that one pid and to nothing else, waits for the check to end (it then
ends its own Chrome, above), and exits 129, 130 or 143. One instant is not
covered: a signal between the check starting and its pid being recorded is
not passed on (#933). An INT is passed on
as TERM, because a command bash starts in the background with no job
control ignores INT. `scripts/test_verify_lock.py` holds it: the check gone,
a process the run started some other way still running, for each of the
three signals; a foreground `run_check`, a trap that passes nothing on, and
one that signals every child of the run each turn it red. The same file reads
`verify.sh` for a browser check run without `run_check`, and `browser-checks/`
for a file other than `lib/own_processes.mjs` and its test that calls `spawn(`
(#932); either turns it red. `verify.sh`'s own
page server (`python3 -m http.server`) is ended by its EXIT trap as well, so
a run stopped part way leaves neither behind.

**The containers go too (#934).** In the two runs measured above the
browsers went and the containers did not: the rendered check's own
(`teaching-quartz-<id>`, 48 s old) and the one the run had made for its
checkout in step 5 (about 14 minutes old) were both still up 30 s after the
signal, because each was removed only by a later line of the script, which a
signal never reaches. Now `verify.sh` keeps the name of each container it is
about to start (`claim_container`, which first removes what an earlier run
left under that name), and every EXIT trap calls `remove_own_containers`,
which removes exactly the names kept, before the lock is let go; the exit
status is still 129, 130 or 143. The name and not the id, because most are
made by a launcher, which may remake its container under the same name. A
container the run has not claimed, this folder's own from before step 5
included, is never touched, and there is no search of `docker ps`. Once it
has answered a signal, and while it removes them, the run ignores any other,
so the HUP of a terminal closing after a TERM cannot leave half. A run that reaches its summary,
passed or failed, still leaves the checkout's container running
(`keep_container`), as its notes say. A signal during a launcher's build
still waits for that step, and the container is removed then.
`scripts/test_verify_lock.py` holds it with a stand-in `docker`. Rejected:
removing every `teaching-quartz-*` container, which would take a teacher's
open preview with it.

A SIGKILL to `verify.sh` cannot be answered: the check, the page server and
the containers run on, and a check that is then killed the same way leaves
its browser for the next run's leftover line to name.

**An empty answer is not the end of a run (#972).** `verify.sh` runs under
`set -euo pipefail`, and `lsof`, `grep`, `find` and `docker port` each exit 1
when they have nothing to report. Where such a command opens a pipeline
inside `$( )` and finding nothing is an answer the next check can read, the
substitution ends in `|| true`; without it the run ended on the spot, with
no FAIL line and no Result block. That is how the #684 port check's retry
loop died on its first look on a Mac whose port forward comes up a moment
late, and never looked a second time. `scripts/test_verify_empty_looks.py`
holds it: it cuts those lines and the loop out of `verify.sh` itself and
runs them against stand-ins that find nothing, and checks that the loop
looks ten times when nothing listens and stops as soon as a late forward
answers. A new lookup of this shape needs the same ending and a line in
that test's list.

**Rejected.** Starting each browser in a process group of its own and ending
the group, as the issue first proposed: a browser in the check's own group
already receives a signal sent to the whole group, SIGKILL included, so
detaching it would make the one case nothing can answer worse, and ending
Chrome's main process already ends its helpers (all of them gone within 3 s,
measured). Ending leftovers by name (`pkill -f Chrome`): it would end a
browser some other checkout or person started.

## S. PhET simulations (#674, v2.0.0)

A ` ```phet ` fence becomes a card students tap to open a PhET simulation
from the class site's own copy. The build's half (downloading, keeping, the
stop) is documentation/05 → "PhET simulations: what the build does" and
"Files downloaded when a page first uses them"; the contract is
`contracts/shared-rules.json` → `phetFences`.

### S1. The files (all in `support/quartz/`, installed every build)

- `plugins/transformers/plantoirPhet.ts`: the transformer, wired straight
  after GeoGebra's (`_wire_phet_transformer`, anchored on
  `Plugin.PlantoirGeoGebra()`, idempotent), so the order is Figures,
  GeoGebra, PhET, Quizzes on a new site and an old one alike
  (`test_quartz_additions_wiring.py`).
- `components/scripts/phet.inline.ts` and `components/styles/phet.scss`,
  carried by `PlantoirMetaLine` as GeoGebra's are. Every style is under
  `.pl-phet`; the script does nothing until a tap.
- `cli/plantoirIsolation.mjs`: `ENGINE_FOLDERS` gains `static/phet`.

### S2. Two stages, as GeoGebra's

The markdown stage turns a fence the manifest knows into `<figure
class="pl-figure pl-phet">` holding only a hidden figcaption (the
description), an mdast node so the quiz reader sees a figure; a quiz reads
it by that description alone, never its button or credit line
(`plantoirQuizzes.ts`, as for a sketch). The html stage puts in the card:
a box of the simulation's own shape holding its picture, the title in the
page's language, the description, the button `words.site.open` with the
gzipped size ("about 1 MB" for gas-properties), the print note and PhET's
credit line. A fence the manifest does not know stays the code block it
was. The manifest is keyed by `figures.key_of` in the build and
`figureRules.keyOf` on the site's mdast code value, GeoGebra's rule reused;
`phetFences.keys` holds the same fence at the top of a page, in a callout,
in a list item, with tildes, with Windows line endings and in a quiz's
explanation, run by `test_phet.py` and, through the site's own Markdown
reader in Node, by `scripts/check_phet_rules_against_the_site.py`
(verify.sh, beside GeoGebra's check). The plan named that check and the
first implementation left it out; the implementation review found the gap
(a callout fence the two read differently would build as "ready" and show
as code, with no folder problem), and it was put back.

**In a self-check question** (`phetFences.quizzes`), as for a sketch: a
simulation works in the question and in the explanation, and one inside a
choice makes the quiz `simulationInAChoice` (a folder problem and a
not-ready quiz), found by `quizzes.py` and by the site's `modelOf`
(`holdsSimulation`: a `plantoirPhet` node, or a ` ```phet ` code block the
build could not show) alike. A choice is a click target, so a tap on the
simulation would pick it, and the shuffle moves the choices, which would
reload a simulation a student had open. The cases are
`quizCallouts.recognise`'s `aSimulationInAChoice`,
`aSimulationInACalloutInAChoice` and `aSimulationInTheQuestion`, which
verify.sh 6k plants with the others. Must-fail: `quizzes.py` from before the
check gives the two refusals as working questions.

### S3. A tap

The loader makes ONE frame in the picture's box, at `<root>/static/phet/
<sim>/?yotta=false&allowLinks=false&locale=…&screens=…`, the box's shape
being the picture's own (PhET's 600 px pictures are the whole simulation
window, 600 by 394 for gas-properties) or else PhET's layout bounds,
1024 by 618. A simulation scales itself to fit its box, so its logo stays
in view (the licence's brand rule), and the frame takes the picture's place
without moving anything below it (#756's lesson). The box says the
simulation is opening, once, in a polite live region. The simulation shows
when the frame's document has loaded AND is the simulation (its `phet`
object is there); an error page, a school network's sign-in page or a
minute with neither says `couldNotLoad` below it and the button works
again. Quartz's page change replaces the body and the frame with it,
which frees the simulation's memory; a frame that loads after its page has
gone marks nothing. Nothing is fetched before a tap but the picture.

### S4. Paper, dark theme

A frame prints blank or cropped, so the print styles hide it and print the
picture, opened or not, with the print note and the credit line as plain
text. The card follows the theme; the simulation keeps its own colours
(`colorProfile` is not a teacher's setting).

### S5. Measured (2026-11-13, this Mac, headless Chromium 1243 and WebKit 2359, muted)

On a site made with the real `phet.py` (from a copy planted as a build
keeps it), the real transformer and the real loader, served by
`browser-checks/lib/site_server.mjs` under the publish's own `_headers`
(isolation, then Netlify's policy): the rendered check's `phet` row passed
in both engines. A real press opened gas-properties 1.1.12 in 0.4 s
(WebKit) and 0.6 s (Chromium) on a page isolated for live input; inside the
frame the simulation read `yotta` and `allowLinks` false, `fr` and one
screen; the frame was 758 by 497 inside its box; the own-host row saw
nothing asked of any other host. Its four sabotages each turned it red for
its own reason in both engines: the address without `yotta=false`
(own-host red too: the simulation asked other hosts), the `/static/phet/*`
header taken out (never opened; "This simulation couldn't be opened"), the
box held at 120 px ("cropped: 758 x 118"), the credit line taken out. The
full fixture build is verify.sh 6h-r's (Deferred to the gate on the day it
was written).

### S6. Rejected

- Loading the simulation from phet.colorado.edu in the frame (what a pasted
  frame does): four requests to PhET and Google from every student's
  browser, and no simulation on a network that blocks PhET.
- A frame on the page before a tap: a 3 MB file for every visitor of the
  page, most of whom never open it.
- `sandbox` on the frame: the simulation is the site's own file on the site's
  own host, and with `allowLinks=false` nothing in it leaves the site.
- Printing the frame: blank or cropped in both engines.
- A height setting: the box takes the simulation's own shape.

### S7. Known limits

- The credit line is in English on every page, French courses included.
- A simulation's sounds play after a student touches it (part of the
  simulation; not ruled on). The rendered check holds every frame's audio
  suspended.
- Each simulation adds about 21 hashes (about 1 KB) to the policy a Netlify
  publish sends with every file of the site (documentation/07). Netlify
  serves a long one whole: measured 2026-11-14, a site of 20 stand-in
  simulations carrying 421 script hashes wrote one policy line of 22,766
  characters, and Netlify took the deploy and sent that line whole, once,
  with each of three answers checked. Where its limit lies is not
  measured.
- On a deployed site the rendered check meets the Simulation page like any
  other fixture page (`rendered_rows.json` → `pages`), and verify-deploy.sh's
  build downloads the simulation from PhET as a teacher's first build does:
  nothing plants the dev cache's copy there. Measured 2026-11-14 on a stand-in
  for Netlify's edge (the simulation's own copy and a page holding its frame,
  served by `site_server.mjs` under the publish's `_headers`, an inline script
  added to every document a browser was sent), headless Chromium 155 and
  WebKit 2359: the simulation started under the policy (French, one screen,
  `yotta` false, on an isolated page), and the only refusal was the added
  script, once in the page and once in the frame. Before the checker counted
  a site's own frame's document, that second line failed the clean-page row
  ("2 refusal lines ... account for 1"); `refusedByDesign` is unchanged. Whether
  real Netlify adds its badge to a frame's document is not measured yet.

## T. YouTube and Vimeo players from the picture form (#692, v2.0.0)

A teacher writes the address the video site's Share button gives in the
picture form, on its own line, and the class site shows the player:

```markdown
![Mitosis in three minutes](https://vimeo.com/76979871)
![](https://vimeo.com/123456789/abcdef1234)
![Slope in two minutes](https://www.youtube.com/watch?v=WUvTyaaNkzM&t=30)
```

Before #692 only YouTube had this form (Quartz's own `enableYouTubeEmbed`);
Vimeo needed its `<iframe>` code pasted, and `![](https://vimeo.com/...)`
was a broken picture. Every case is in `contracts/shared-rules.json` →
`videoEmbeds`.

### T1. The files (all in `support/quartz/`, installed every build)

- `plugins/transformers/videoRules.js`: the rules, plain JavaScript with no
  imports, shared by the transformer and the check. Which addresses, the
  player address, the title, the fallback titles, the attributes and the
  note.
- `plugins/transformers/plantoirVideo.ts`: the html-stage transformer. An
  `img` whose `src` the rules recognise becomes `<iframe class="external-embed
  plantoir-video youtube|vimeo">` with `src`, `title`, `loading="lazy"`,
  `allow`, `allowfullscreen`, `referrerpolicy` and `frameborder`.
- `components/styles/videos.scss`: one rule, carried by
  `PlantoirMetaLine.tsx` into the one `index.css` (as `pictures.scss` is).

### T2. The order, and why

Quartz runs every transformer's html plugins in the order the transformers
are listed (`processors/parse.ts`, `createHtmlProcessor`). OFM's YouTube
step sets `node.properties` to a new object, so after it the picture's
`alt` is gone and there is nothing to make a title from. So the videos'
transformer is wired straight BEFORE OFM (C2-33) and makes both hosts'
players itself; OFM's step then finds no picture left to change. OFM's
`rehype-raw` also runs after it, so pasted `<iframe>` code is still a raw
node when the videos' transformer looks, and is never touched. A raw
`<img src="https://www.youtube.com/...">` typed as HTML is the one shape the
videos' transformer cannot see: OFM still makes its old `youtube.com`
player from it, as before #692.

### T3. Addresses and players

- **YouTube**: every address at YouTube that OFM's `ytLinkRegex` and
  `ytPlaylistLinkRegex` read (copied into `videoRules.js` unchanged, so an
  address that played before still plays), plus `youtube.com/shorts/<id>` and
  `youtube.com/live/<id>`. The expressions alone are not limited to YouTube:
  they took `Media/Dev/diagram.png` (a `v/`, then eleven characters) for a
  video, and the picture became an empty player. Since #940 the address must
  be one of YouTube's own first (`YOUTUBE_ADDRESS`), with or without
  `https://`, here and in OFM's own step (C2-38). The player is
  `https://www.youtube-nocookie.com/embed/<id>`, with `list=` and with
  `start=<seconds>` from `t=90`, `t=1m30s` or `start=90`, and `end=`.
- **Vimeo**: `vimeo.com/<id>`, `vimeo.com/<id>/<hash>` (unlisted),
  `vimeo.com/channels/<name>/<id>`, `vimeo.com/groups/<name>/videos/<id>`,
  `vimeo.com/showcase/<sid>/video/<id>`, `vimeo.com/manage/videos/<id>` with
  or without `/<hash>` (the owner's own browser after an upload; both #940),
  and `player.vimeo.com/video/<id>?h=<hash>`. The player is
  `https://player.vimeo.com/video/<id>?h=<hash>&dnt=1`: the hash FIRST,
  because Vimeo's help says every other parameter goes after it
  (help.vimeo.com, article 12426285089681, read 2026-11-13). A `#t=` start
  time is kept as Vimeo's own `#t=<seconds>s`. Any other vimeo.com address
  (a showcase, a profile), and any other YouTube address (a channel, a mistyped
  one; ruling 209.22), stays the picture, and the transformer prints
  `plantoir: note:` with that site's sentence of `videoEmbeds.notes.notAVideo`.
  A picture file kept at YouTube (`img.youtube.com/vi/<id>/hqdefault.jpg`) shows,
  so nothing is said of it. The line reaches the build's console only, not the Problems tab: no Python reads video
  addresses, and the page itself shows the broken picture in a preview (plan
  review S4, accepted).
- **The title** is the words in the brackets, with an Obsidian width
  (`|400`, `|400x300`) taken off, or `videoEmbeds.titles` when they are
  empty. Every video in a ready-made course has words there (#940,
  `ReadyMadeCourseVideoTests` in `scripts/test_embeds_and_watcher.py`, which
  also holds Help's subject pages to the line the course has).
- **The referrer policy** is `strict-origin-when-cross-origin`, the one
  Vimeo's own embed code carries (its oEmbed answer, 2026-11-13). A video its
  owner limited to specific domains plays only when the player is told the
  class site's address, and YouTube players are reported to refuse to play
  when sent no referrer. It is a contract value with that reason so nobody
  tightens it to `no-referrer`.
- **Privacy**: Russell's ruling on #692 (2026-11-13): the privacy-enhanced
  YouTube address and Vimeo's `dnt=1`; no tap before a player loads.

### T4. The size

Measured before the change (2026-11-13, the verify fixture's YouTube
player, Chromium 1243 and WebKit 2359, every off-site request refused):
650 x 366 at a 1300 px window and 358 x 201 at 390 px. Quartz's
`.external-embed.youtube { width: 100%; aspect-ratio: 16 / 9 }` won over the
player's `width="600px"`, so the player filled the column. Russell's size
(2026-10-24) is 600 px wide at most, 16:9: `html body
iframe.external-embed.plantoir-video { width: 600px; max-width: 100%;
height: auto; aspect-ratio: 16 / 9 }`. The long selector is needed because
Plantoir's styles come BEFORE `base.scss` in `index.css`, so the rule must
win on specificity. Measured after (2026-11-13, a page built in
`quartz-teacher:dev-test` from the skill's video example, Chrome for
Testing 155 headless): 600 x 337.5 at 1300 px, 358 x 201.4 at 390 px. So a
YouTube player that was 650 px wide on a laptop is now 600 px.

### T5. The checks

- `scripts/check_video_rules_against_the_site.py` (verify.sh, in the image):
  every `videoEmbeds.cases` page through remark-parse, OFM's Markdown
  plugins, remark-gfm, remark-rehype, then PlantoirVideo's and OFM's html
  plugins, each bundled from its real source with the image's esbuild; and
  the titles, attributes and note as `videoRules.js` has them. Must-fails
  measured by copy-aside: `dnt=1` before `h=` (3 cases red), the Shorts
  rule removed (1), the old `youtube.com` player address (7), OFM's plugins
  before PlantoirVideo's (48 problems), and `origin/dev`'s transformers
  (does not bundle).
- `scripts/test_quartz_additions_wiring.py`: the transformer straight before
  OFM, on a fresh section and on one wired before #692, and said and left
  out when OFM's line has moved; the style rule exactly. Red on
  `origin/dev`'s `build_site.py` (3 tests) and with the transformer wired
  after OFM (2).
- `browser-checks/video_players.mjs` (verify.sh 6h-v, in Chrome for Testing
  and Playwright's WebKit). Playwright's driver and WebKit come from
  Plantoir's browsers cache (`PLANTOIR_BROWSERS_CACHE`, else
  `~/Library/Caches/Plantoir-dev/browsers`), the driver held to
  `package-lock.json`'s version as the rendered check holds it. Chrome for
  Testing is the path verify.sh passes (`PRINT_CHROME`: `PLANTOIR_CHROME`,
  else the cached copy); the check does not search for it itself. An
  engine that is not there is a SKIP by name, and a FAIL under
  `PLANTOIR_REQUIRE_ENGINES`, as is no Node 22. Every exit of the check is
  caught, since verify.sh runs under `set -euo pipefail`, and the
  sabotages run only after a clean pass, as 6h-r's do; a sabotage run whose
  log does not name the same engines is a failure. What it checks:
  the skill's video example as 6n built it, every request to another host
  refused so nothing loads or plays. 600 px and 16:9 at 1300 px, the
  column's width and 16:9 at 390 px, a title, `loading="lazy"`, the referrer
  policy and a private address on each player; the pasted Vimeo player keeps
  its own width. Measured 2026-11-13: 600 x 337.5 at 1300 px and 358 x
  201.38 at 390 px in both engines. verify.sh breaks a copy of the site
  three ways and each must fail for its own reason in every engine that
  ran: the
  size rule out of `index.css` (650 px, measured), the title and `loading`
  off (Quartz's own player's shape), the old `youtube.com` address.
- verify.sh 6n: the skill's example builds as the three players, the pasted
  Vimeo code unchanged, no `www.youtube.com/embed/`, and no PhET `<iframe>`
  (since #674 the skill's PhET example is a ` ```phet ` fence, with its own
  claim).
- The rendered check's `embeds` row (deployed sites only) has a short-form
  Vimeo line on the Embeds page, for a different video (22439234) from the
  pasted player (76979871). The row brings each frame into view before it
  waits, since a lazy player far below the window would never ask for its
  document. It files each frame's answer under the address the frame was
  given (the first request of a redirect chain, without its `#` part) and
  matches it in FULL, query included; the last response of a chain wins.
  It passes when every frame's own document answered 2xx. Until the
  implementation review (finding 1) it matched on the address before its
  `?`, so the pasted player's 200 answered for a short-form player of the
  same video that never asked for its own. Its sabotage `embeds unknown
  video` points the short-form player at id 9999999999, which
  player.vimeo.com answers 404 (curl, 2026-11-13; 22439234 and 76979871
  answer 200). It carries the row's `hosts`, as 597b's `embeds refused`
  does, so verify.sh's local `--expect-red all` prints a NOTE for it and a
  run by name with a deployed host's rows (`--site <public> --host netlify
  --expect-red 'embeds unknown video'`) proves it; verify-deploy.sh runs
  neither sabotage by name yet. Since #692 the Embeds page's YouTube frame
  is the `www.youtube-nocookie.com` player, and `embeds refused` reads
  either address when it points the frame at the watch page. Measured 2026-11-13 with every embed
  frame's document fulfilled by a stub in the router (200, or 404 for
  9999999999) and `--pretend-offline`: the plain row green in Chrome for
  Testing and WebKit ("all 5 frames' documents answered 2xx"), and the
  sabotage red for its own reason in BOTH engines in 2 s ("…9999999999?dnt=1
  answered 404"; first by the fix review, then reproduced). An earlier probe
  of the implementer's, outside the rendered check, stalled in WebKit; that
  was the probe, not the row, whose every wait has a ceiling. On the old
  same-video fixture with the short-form player's request never answered,
  the OLD row passed and the new one said "answered nothing". Only the run
  against the real player.vimeo.com is left to a networked run.
- `codeRunnerBlocks.isolation.cases`: a page with a short-form player is a
  `frame` page, never isolated.

### T6. Rejected

- A tap before a player loads (a card with the title and a Play button,
  about one agent-hour more): offered on #692 and not chosen.
- Running after OFM and patching its player: the title is already gone.
- Turning OFM's `enableYouTubeEmbed` off: an `<img>` typed as HTML with a
  YouTube address gets its player from that step. It is held to YouTube's
  own addresses instead (C2-38).
- A per-video width: the size is ruled; `|400` is dropped from the title.
- Vimeo's `title=0&byline=0&portrait=0`: the video's owner sets them.
- A player for a whole Vimeo showcase: its embed address could not be verified.
- Google Drive, Loom and Stream: each has its own sharing pitfalls; later,
  if asked.
- A Python scan for `notAVideo` feeding the Problems tab: no Python reads
  video addresses today, and the broken picture is visible in the preview.

### T7. Known limits

- A school network that allows youtube.com and blocks
  youtube-nocookie.com stops every YouTube video at school on the first
  build after this ships, while the teacher's preview at home still plays.
  Nothing tells the teacher. The page-authoring skill says to ask the
  school's network team to allow youtube-nocookie.com; Help's page on videos
  (#839) and the release notes owe the same sentence.
- Obsidian shows the Vimeo picture form as a player only with the community
  add-on Simple Vimeo.
- A video its owner limited to specific domains plays only on the domains
  listed.
- A playlist's `index=` is dropped.
- Not measured here: whether nocookie playlists play, and whether YouTube
  refuses a player sent no referrer. Vimeo answers 404 for a video that
  does not exist (above). The deployed `embeds` row reads each frame's own
  status; it cannot tell a Vimeo error page that answers 200 from a video.

## U. A picture opened larger, over the page (#1060, v2.0.0)

A screenshot of a whole window is about 2800 px wide and a page shows it at
the column's width, so its words cannot be read. Ruling 127 (page four): a
picture shown smaller than it is gets the magnifying-glass pointer; a click or
Return opens it over the page at its own size, scrolled for the rest; Close,
Escape or a click puts it away.

- **The browser decides which pictures**, not the build: "shown smaller"
  depends on the window. `pictureEnlarger.inline.ts` looks at each `article
  img` on `nav`, and again whenever its bytes arrive or its size on the page
  changes. No page's HTML changes, so with scripts off nothing does.
- **Worth a press:** at least a fifth larger than shown, and not an icon (under
  48 px both ways), because each picture offered is a stop for the Tab key. Both
  numbers and their reasons are constants in the script.
- **Left alone:** a picture inside a link, a button, a label or a folding
  callout's title (it has a press already), and everything under `.pl-figure`
  (diagrams, graphs, GeoGebra, PhET). So a picture in a task box's line or used
  as a quiz's choice never opens: pressing it ticks the box or picks the
  answer. One in a folded box is not a Tab stop until the box is unfolded.
- **The view is a real `<dialog>` opened with `showModal`**, made at the press
  and taken away on closing. The browser keeps the keyboard inside it, puts it
  on Close, and puts it back on the picture without scrolling the page. Its
  name is the picture's description, or a fixed word when there is none: "Enlarge
  picture" on the page, where the picture is a button, and "Picture" for the open
  view (ruling 209.20), never the file's name (WCAG failure F30). The words are the contract's
  (`shared-rules.json` → `pictureEnlarger.words`), written by
  `page_features.write_picture_enlarger_words` on every build.
- **While it is open no key reaches the page behind.** Quartz's search and
  graph take Escape on the document and `preventDefault` it, which stops the
  browser closing the dialog (measured in both engines). The listener is on the
  window, not the dialog: printing hides the view, which takes the keyboard off
  Close, and Escape must still work after that.
- **The page behind is held** by `overflow: hidden` on `html` while a view is
  open. Nothing shifts when a scroll bar goes, because Quartz lays `html` out
  at `100vw`; the check runs Chrome with its scroll bars showing.
- **A double-click opens it and leaves it open.** Return opens it as it goes
  down and Space as it is let go, as a button's do, so neither held down closes
  what it opened.
- **Paper:** every rule is under `@media screen`, and an open view is not
  printed.

`browser-checks/picture_enlarger.mjs` presses all of it for real, in Chrome
and WebKit, on the page `browser-checks/lib/plant_enlarger.py` plants. Both
are plain Node and Python, so they run on Windows too, with Edge's path in
place of Chrome's and `PLANTOIR_BROWSERS_CACHE` naming the folder that holds
Playwright.

Rejected: a link round each picture to its own file (the visitor leaves the
page); a hand-made overlay (the dialog already has the keyboard, the screen
reader and Escape right).

## V. A scheme's links can be read (#1195, v2.0.0)

**The rule** (rulings 238.1 and 238.2, 2026-12-25). A scheme's `secondary` is
what links, the sidebar's folder names, buttons and plots wear, on the page
colour `light`. Where the two are under **4.5 to 1** (WCAG 2.2, 1.4.3, the
level for words), the colour is made lighter or darker, only as far as it
needs. Where it is black or grey (its red, green and blue within 8 of each
other), the scheme's other colour, `tertiary`, takes its place, moved the same
way if it needs it. A look that already reads is unchanged, byte for byte.

**Why.** Of the 86 looks (43 schemes, light and dark) 24 were under 4.5, and
seven dark ones under 1.2: black links on a black page.

| Look | Before | After |
|---|---|---|
| New York Yankees, dark | 1.07 | 5.45 (its other colour) |
| Pittsburgh Pirates, dark | 1.06 | 10.60 (its other colour, gold) |
| Arizona Diamondbacks, dark | 1.17 | 4.52 |
| Toronto Blue Jays, light | 2.35 | 4.51 |
| Solar Dawn, light | 2.07 | 4.53 |

**Where it lives.** `scripts/scheme_colours.py`, applied where the schemes are
read: `build_site.load_colour_schemes` (the site and the Coverage tab's map)
and `social_card._load_scheme_colors` (the sharing card's title). The VALUE of
`--secondary` changes and no variable is added, so everything that reads it
follows, plots and pie charts included. A scheme added later is covered, and a
course that exists gets it at its next build. Hue and saturation are kept;
lightness moves 0.002 at a time until the ratio is met, so a moved colour
ends between 4.50 and 4.56. `scripts/test_scheme_colours.py` measures every
look with arithmetic of its own.

**The apps show the same colour.** The first swatch under the colour-scheme
picker in New Course and the links in a section's picture in Course Settings
(both light only) show the colour the site wears; read as written, 11 light
looks would differ. The apps work nothing out:
`scripts/make_scheme_colours.py` runs the rule above over every listed scheme
and writes `contracts/scheme-colours.json` (86 looks), which travels in both
apps, and each app puts its `link` in place of the scheme's `secondary` where
it loads the schemes (`ColourSchemeCatalog` on both). An unlisted scheme has
the looks of the one its `sameAs` names. After a scheme or the rule changes,
run the script and commit what it writes: `scripts/test_make_scheme_colours.py`
fails until the file matches what the build gives a site. The apps' tests are
`SectionPreviewTests` and `SectionPreviewLookTests`. If the file cannot be
read, a scheme's own colour is shown.

**Rejected.** Black becomes grey, with no other colour brought in (1b): grey
links look much like the words around them. Mending the plots only (1c): links
and folder names stay unreadable. 3 to 1, the level for buttons and charts:
links and folder names are words, and 24 looks would still miss it. Editing
`support/colour_schemes.json`: a scheme added later would not be covered, and
the scheme's own colours would be lost. The same arithmetic written again in
Swift and in C#: three copies of a search whose answer turns on rounding, to
be kept alike by hand.

**The page you are on, and the link pointed at** (ruling 239.2). Quartz gives
both `--tertiary`, which was under 4.5 to 1 in 30 of the 86 looks, 1.46 at
worst. The link pointed at, by the mouse or the keyboard, is now
`--pl-pointed-at`: `tertiary`, moved as above until it reads on `light` (30
looks change). Quartz draws a page's name in the sidebar at .75 and a heading
in the page's contents at .35; pointed at, both are drawn at full strength, or
the colour would not reach 4.5. The page you are on has a band behind its name,
as wide as the list, `--pl-current-page-band` (a tenth of `dark` over `light`,
1.19 to 1.29 to 1 from the page), and its name is `--pl-current-page`:
`tertiary` moved until it reads on the BAND (36 looks change). The band is
there because a mended name is about as dark as its neighbours; it shows the
place by shape. `tertiary` itself is left alone: a plot's third bar, the
keyboard's outlines and the marker over selected words wear it.

**The small grey words** (ruling 239.3). The date line under a page's title,
the notices and the line of credit under a GeoGebra sketch or a PhET
simulation, the sentence shown where a figure could not be drawn, and the
Print menu's notes wore `--gray`, 1.72 to 3.39 to 1. They wear
`--pl-grey-words`: `gray` moved until it reads on `light`, 4.50 to 4.56, so
still quieter than the page's own words (`--darkgray`, never under 6.06). All
86 looks change. Lines, and the small pictures on the copy and enlarge
buttons, keep `--gray`. On paper a figure's words have a grey made for white.

**Words that were faded.** Quartz fades some words by opacity, and no colour
makes up for that: the date in a list of pages (.6, as low as 2.59 to 1), a
heading of the page's contents that is not in view (.35, 1.96) and the footer
(.7, its links 2.65). All are at full strength in a real colour. For the
contents it is `--pl-grey-words`. The date in a list is `--pl-list-dates` and
the footer's words `--pl-footer-words`: on a light page the same grey, and on a
dark page `darkgray` as faint as .6 and .7 made it, which reads in every look
(5.10 and 6.51 at worst) where the grey, at 4.5, would be fainter than Quartz's
own (ruling 255.2). The footer's links are `--pl-footer-link`, which is
`secondary` as faint as .7 made it, moved only where that does not read (53
looks). Pictures in the footer stay at .7. The heading in view is `--dark`
at full strength, not Quartz's .75: the others are stronger than they were, and
at .75 it was only 1.21 to 1 from them in Vintage Sepia. It is now at least 2
to 1 from them in every look, which the test holds.

**Tags** sit on a tinted pill, `highlight` over what is under it, and are
measured there: `--pl-tag` (27 looks change), `--pl-tag-pointed-at` (36), and
in the search window `--pl-tag-matched` and `--pl-tag-in-results`, measured on
`lightgray`, which is behind the result in hand and is the harder of the two.

`scheme_colours.word_colours` makes the colours, and
`build_site.append_word_colour_styles` writes them, with the rules that wear
them, into `base.scss` on EVERY build in place of the last build's. They are
made from the section's scheme, or from `quartz-standard` (Quartz's own
colours) when none is chosen. Neither app shows these colours, so
`contracts/scheme-colours.json` does not carry them.

**Rejected.** The name mended with no band (2b): in 26 of the 30 looks it is
then under 1.6 to 1 against the other names. The small words in the colour of
the words around them (3b): nothing would then show that a date matters less.
Mending `gray` itself: every table's lines would darken.

## W. Tunes in ABC notation (#679, v2.0.0)

What the build does is in `documentation/05-build-pipeline.md` → "Music
notation: what the build does". The site's half is three files, wired as
PhET's are:

- **`plugins/transformers/plantoirMusic.ts`**, straight after PhET's and
  before the quizzes' (`_wire_music_transformer`, anchored on
  `Plugin.PlantoirPhet(),`). Markdown stage: a fence the manifest
  (`quartz/plantoir-music/manifest.json`) knows by `keyOf(code.value)`
  becomes `<figure class="pl-figure pl-music">` holding only its hidden
  caption, so Description and the quiz reader see the description alone.
  Html stage: the build's drawing goes in (abcjs's own container, classed
  `pl-music-drawing`), then, for a tune with Play, the controls and the
  sounds' credit line (`musicFences.credit`). A tune in a quiz's choice is
  refused, as a PhET simulation is: `plantoirQuizzes.ts`' `holdsTune` finds a
  `plantoirMusic` node or an undrawn music code block in a choice, and
  `quizRules.verdict` says `tuneInAChoice` (`musicFences.quizzes`). The
  build has already read that tune as `% play: no`, so it is drawn without
  controls; a tune inside a `.plantoir-quiz-choice` would get none either.
  The figure's `data-music` carries the options the build drew the tune
  with (the manifest entry's own, `drawing.wrap.options`, for a tune too
  long for its staff; the manifest's otherwise). A fence the manifest does
  not know stays the code block it was.
- **`components/scripts/music.inline.ts`**, riding `PlantoirMetaLine` as
  PhET's does: nothing until a press. The press makes the page's one audio
  context, or wakes it, first (Safari's rule); every later press reuses it,
  and leaving the page closes it. It loads `static/abcjs/abcjs-basic-min.js` once
  (`spa-preserve`), draws the tune again in place with the manifest's
  options the build drew it with and getBBox answering no size for the length of the call (so the
  picture is the build's, `musicFences.drawing`), primes abcjs's synth with
  `soundFontUrl` the site's own `static/abcjs/sounds/` and the sound set's
  usual level (3.0, which abcjs gives its own address), and lights each note
  through `TimingCallbacks`. A percussion clef is given its sound first
  (`percussionPlaysOn`, `musicFences.sounds.percussion`). A second press stops; a page change stops and
  frees it. Any failure says `words.site.couldNotPlay`.
- **`components/styles/music.scss`**, every rule under `.pl-music`: the
  drawing in `var(--dark)`, the lit note in `var(--secondary)`; on paper the
  controls and the credit are hidden and the drawing is laid out as a plain
  block at the page's width.
- `plantoirQuizzes.ts`' search text reads a tune as its caption, as it
  reads a sketch or a simulation.

**The rendered check** (section R) has two rows on the Music page
(`browser-checks/fixtures/rendered/Music.md`: a flute tune with piano
chords, of four bars written for the fixture; a `% play: no` tune; 24 bars
written on one line; a quiz whose question holds a tune; a program that
isolates the page; a rhythm on a percussion clef): `music` (the drawing is in the page as served, in the
page's colour, the long line broken into lines at least 0.6 times as tall as
it is wide, Play only where it belongs, the credit, nothing of the player
fetched before a press) and `music play` (a real press, the player and both
sounds from the site's own host, each 200, the drawing unmoved, a note lit,
Stop; then the rhythm, played from the wood block's files alone). Its sounds are planted from the dev cache
(`browser-checks/lib/plant_sounds.py`). The check aborts every media request
so nothing plays; a tune's notes are the one exception, and only as data
(XMLHttpRequest) from the site's own `static/abcjs/sounds/`, decoded into
the suspended audio context `SILENT_AUDIO` makes. Six sabotages: `music drawing gone`, `music credit`, `music engine` and
`music sound missing`, each measured red for its own reason in both engines
on 2026-11-14 against a standalone copy of the page, and `music long line`
(the long tune's container cut to a tenth of its height, the sliver the
first build drew), added after the implementation review, and `music
percussion missing` (the wood block's files taken out, #679's ruling 305.8).
All six were red for their own reasons in both engines on 2026-12-30 against a
standalone copy of the page.

## X. 3D models a student can turn (#691, v2.0.0)

What the build does is in `documentation/05-build-pipeline.md` → "3D models:
what the build does". On the site's side:

- **`plugins/transformers/plantoirModels.ts`**, straight after music's
  (`_wire_models_transformer`, every build, idempotent). A ` ```3d ` block or
  an embed the manifest knows becomes `<figure class="pl-figure pl-model">`:
  the title, the picture if one is named, the button with the size, the
  description, and the download link if asked for. One the manifest does not
  know stays as it was. A model in a quiz's choice is `modelInAChoice`, by
  `quizRules.verdict`.
- **`components/scripts/models.inline.ts`**, riding `PlantoirMetaLine` as the
  music script does. The first press imports `static/three/plantoir-viewer.js`
  and reads the model's file; the seven buttons
  (`modelFences.page.controls`) appear when it is drawn, and the keyboard's
  focus goes to the first. It draws only when something changes, never on a
  timer. The page's own scroll is never taken: the wheel scrolls the page
  over a model, and zooming is by the buttons, by Control and the wheel, or
  by two fingers. A drag turns the model; a drag with the right button, with
  Shift, Control or Command held, or with two fingers moves it (three.js's
  own `OrbitControls`, nothing of it switched off; #1237). Leaving the page
  frees the model.
- **`components/styles/models.scss`**, every rule under `.pl-model`.
- **On paper** (`modelFences.print`): the title, the description and the
  teacher's picture; a model that was opened prints as it stands, from a
  picture made as the page prints. `words.site.printNote` stands under both.

**The rendered check** (section R) has the row `model` on the Models page
(`browser-checks/fixtures/rendered/Models.md`), with five sabotages: no
viewer, buttons that do nothing, a Reset that does nothing, no picture on
paper, and a download link the site's router takes. It judges a view by how
much of the canvas's picture differs (`shareApart`: at most 1.5 % for the same
view, while a press changes 4.8 % or more) and waits, at most 10 s, for the
picture to show it. Asked for the same picture to the pixel, it failed on a
PC on 2026-12-30, and does on a Mac when the page scrolls between the two at
a scale of 1.5. No row judges one look: a drawing reaches the screen when the
machine gets to it, and on a PC on 2026-12-31 the rows below, which then
looked once, saw an empty picture in WebKit while `model`, which looks again,
saw the model. Looking again did not cure those rows on the PC (the same
day): the drawing's context was alive and the viewer could draw the model,
but the screenshot stayed empty. An empty picture is
never taken for a change, and a row that finds nothing says why: how often the
viewer drew since the last press, whether the browser has taken the drawing's
context away, and whether the model is in the viewer's picture for paper. Five more rows turn, zoom and move the first model by
real pointer, wheel, key and touch input (#1237: `model turn`, `model zoom`,
`model move`, `model moved reset`, `model fingers`, with fourteen sabotages).
`browser-checks/lib/model_picture.mjs` reads where the model stands from the
picture of its canvas, so a moved model is told from a turned one without
asking the viewer.

Those five judge the canvas's OWN pixels, in every engine: `keepWhatIsDrawn`
reads them in the task in which the viewer drew them, before the browser
empties the drawing. It never asks for a drawing: the picture for paper is
drawn anew when asked for, so it would hide a Reset that draws nothing. Each
button press first lets go of the picture before it, and so does anything
that sets the canvas's width or height, which empties it
(`browser-checks/lib/kept_drawing.mjs`): a canvas emptied after it was drawn is
never judged from the kept picture. Reset must leave the model the same size
and in the same place as the screenshot showed it when it opened, to within
4 px. Only its outline is compared, so a Reset that brought it back turned is
the `model` row's to see, which compares whole pictures. The
screenshot is still taken at every look and must show the model where the
canvas holds it, to within 4 px, which sees a canvas that is covered, hidden
or not shown. One exception: in Playwright's WebKit on Windows the screenshot
may be EMPTY (never different). There the canvas must be visible and the
topmost thing at its middle instead, and the row's line counts those looks;
not seen there: a canvas the browser never puts on the screen; a cover that
leaves its middle free; a cover that lets presses through (`pointer-events:
none`), even over all of it; a canvas all but see-through, since only an
opacity of exactly 0 counts as hidden; one blanked by a `filter` or partly cut
away by a `clip-path`; wrong colours. Three sabotages break Reset (the canvas left
empty, the model off the middle, the model too small); they and `model reset`
name in `mustRed` the rows that MUST go red with the one they aim at, in each
engine, and for the sabotage's own reason (`browser-checks/lib/must_red.mjs`):
a row that ran out of time proves nothing. `model reset` aims at a row with
other words, so it gives theirs in `mustRedReason`.

Fingers are proven in Chromium only: Playwright gives Safari's engine no
finger but a tap. The two cubes the check
opens are made in code (`scripts/model_samples.py`); one begins with `solid`
and has bytes after its last triangle.

## X. Circuits students can try (#487, v2.0.0)

What the build does is in `documentation/05-build-pipeline.md` → "Circuits
students can try". The site's half, all in `support/quartz/`:

- **`plugins/transformers/plantoirCircuits.ts`**, straight after the tunes'
  and before the quizzes' (`_wire_circuits_transformer`). A `circuit` fence
  the build's manifest knows by `keyOf(code.value)` becomes `<figure
  class="pl-figure pl-circuit">`: the teacher's picture, the description, the
  button, and the link to the simulator's licence and source. Any other stays
  a code block.
- **`components/scripts/circuits.inline.ts`** does nothing until a tap. The
  PAGE fetches the circuit and checks that it is one, then hands its text to
  the frame it makes. Reason: the simulator reads whatever it is given, so a
  host's "not found" page, answered 200, opened as an empty circuit. The
  simulator's `start.js` calls back when it is ready; a script that did not
  arrive, a page that is not the simulator, or a minute with neither, says
  `couldNotLoad`, and the button works again. Start over makes a new frame:
  the simulator's own import would keep the student's speed and options.
- **`components/styles/circuits.scss`**, every rule under `.pl-circuit`. The
  simulator is white in a light theme and a dark one.
- **`cli/plantoirDrawing.mjs`**, the page a teacher draws on
  (`/plantoir/draw-a-circuit/`). Quartz's preview server asks it before it
  looks for a file of the site (`_wire_drawing_serve`), and it answers from
  the simulator Plantoir carries. NOTHING of the page is written into the
  site, so no deploy can hold it. The copy a site does carry goes to its
  licence page when it is opened by itself.

**On paper** a frame prints blank or cropped, so each open circuit draws
itself as an SVG on white (`getCircuitAsSVG`), at once, because `beforeprint`
gives no time to wait.

**Measured 2026-12-28** (this Mac, headless Chrome for Testing and WebKit,
pages served with the isolation headers): opens in about 0.1 s, nothing asked
of any other host, no console error. The rendered check's `circuit` row and
its four sabotages (`circuit simulator`, `circuit file`, `circuit isolation`,
`circuit licence`) each failed for its own reason in both engines.

**The licence link is judged by where it leads (2026-12-31).** Netlify rewrites
`../static/circuitjs/licence.html` to `/static/circuitjs/licence` as it
publishes, and answers both. The row compared the address's spelling, so it
failed on Netlify with the link there and working. It now follows the link and
looks for the licence page's own title; a fifth sabotage, `circuit licence
page`, answers that address with a not-found page.

**Rejected:** the author's own site in a frame (ruling 289); handing the
simulator an address to fetch (a missing file opened as an empty circuit);
writing the drawing page into the preview's site and leaving it out of a
deploy (a rule somebody can forget, where not writing it is not one).

## E. Summary: what is *not* customized

Everything else is stock Quartz v4.5.0 — the explorer's STYLES included,
except the page marker H adds on top of them from `support/quartz`, and
Quartz's `img { content-visibility: auto }`, which M overrides so pictures
are laid out before they scroll into view, and the pictures' `width` and
`height`, which N writes from each picture's own file — with six asset exceptions, all in
`quartz/static/` and all written every build: `og-image.png` is redrawn as the
section's social sharing card (C2-13), and `favicon.ico`, `icon.svg`,
`apple-touch-icon.png` and `icon.png` are the site's own icon (C2-25); since
#494 every site also carries `static/katex/`, KaTeX's own stylesheet, copy-tex
and faces, which its maths was linked to on a CDN before (C2-26). Two of
those OVERWRITE files Quartz itself ships — `og-image.png` and `icon.png` —
which is deliberate: a built site should carry no Quartz artwork, including
where nothing links to it. (`quartz/util/og.tsx` reaches for `static/icon.png`
when it draws generated OG images, so it now picks up Plantoir's mark too.)
Beyond those (and the gated engines F, G and I carry only where a page asks):
the Markdown/OFM transformer
pipeline, full-text search (FlexSearch), syntax highlighting, LaTeX
rendering, callouts, popovers, RSS/sitemap emitters, mobile layout, and
light/dark mode. The customizations are deliberately thin wrappers around
configuration and presentation; the content pipeline is untouched, which is
what makes tracking upstream Quartz plausible (the cost of an upgrade is
re-validating each patch's regex against the new source text — and replacing
the three layer-A components).

**One stock behaviour Plantoir's readers must match, not change: `%%`
comments.** Quartz's `ofm.ts` removes every `%%…%%` from the raw page
(`commentRegex = /%%[\s\S]*?%%/g`, line 130) in `textTransform` (lines
160–163), before callouts, wikilinks or remark see anything. So a link written
inside a comment is never drawn, and since
[#331](https://github.com/russellgordon/plantoir/issues/331) no reader in the
build, the installer, the linters or the mac app treats one as a link either —
comments are masked FIRST, and code is found in what is left, Quartz's order.
The rule, its cases and the trap it is built around (the curriculum markers
are comments) are in [10 → A comment is never a link](10-local-ai-assistant.md#a-comment-is-never-a-link-331)
and [05 → Which shapes are links](05-build-pipeline.md).

## Spelling a folder's new name inside a link

Renaming a course folder repoints the qualified links that name it, and the
question this section answers is a narrow one: how is the new name SPELLED
once it is inside a link? Getting it wrong does not fail — it writes a broken
link into a teacher's own page and says nothing.

**The defect, which was on both platforms.** `FolderPathRewriter` decided
whether to percent-encode the new name from whether the OLD path segment was
encoded. That is the obvious rule and it is wrong, because a Markdown link's
destination ends at the first SPACE. Renaming `Tasks` to `All Tasks` turned

    [q](Tasks/Quiz%201.md)   into   [q](All Tasks/Quiz%201.md)

which neither Obsidian nor Quartz can follow. The `%20` there belongs to the
FILE name; the folder segment `Tasks` carries no `%` at all, which is what made
it easy to miss by eye. Windows found this by adversarial review on 2026-09-06,
fixed it, and reported it to the mac as a shared defect rather than a port
error — which was the right call, and is why the mac took the rule unchanged:

> In a MARKDOWN link, escape when the NEW name needs it, whatever the old
> segment looked like. In a WIKILINK, keep the plain spelling.

The wikilink half is not an oversight. `[[All Tasks/Quiz 1]]` is exactly how
Obsidian writes a wikilink whose folder has a space in it, so escaping there
would be the mirror-image mistake. Both sides also kept the OLD rule as a
second reason to escape rather than replacing it: a segment that ARRIVED
percent-encoded goes back percent-encoded, in either style, so a link a teacher
already had keeps the shape it had.

### The escaping SET is measured, and `Uri.EscapeDataString` is the wrong tool

This is the part that is new to Windows, and the mac's first plan was to copy
`Uri.EscapeDataString` precisely so the two apps could not drift. An
adversarial review checked that against the real Quartz instead of reasoning
about it, and it would have REGRESSED the mac. The chain, read out of
`quartz/util/path.ts` in the running image on 2026-09-06:

1. `transformInternalLink` calls JavaScript's `decodeURI` on the link.
2. `decodeURI` **deliberately leaves the reserved set `; / ? : @ & = + $ , #`
   still encoded** — that is what distinguishes it from `decodeURIComponent`.
3. `sluggify`, in the same file, then maps `&` to `-and-` and `%` to
   `-percent` when it builds the address.

So a folder called “Tasks & Quizzes”:

| written as | after `decodeURI` | slug | matches the folder? |
|---|---|---|---|
| `Tasks%20&%20Quizzes` | `Tasks & Quizzes` | `Tasks--and--Quizzes` | ✅ |
| `Tasks%20%26%20Quizzes` | `Tasks %26 Quizzes` | `Tasks--percent26-Quizzes` | ❌ 404 |

`Uri.EscapeDataString` keeps only `A-Za-z0-9-._~`, so it produces the second
row. And the failure is the worst kind: Obsidian decodes `%26` perfectly well,
so the teacher's vault looks healthy and only students see the break. “Tests &
Quizzes” and “Q&A” are ordinary folder names, so this is not a corner case.

Measured in the container, not inferred:

    decodeURI("Tasks%20%26%20Quizzes/Quiz.md")  ->  "Tasks %26 Quizzes/Quiz.md"
    decodeURI("Tasks%20&%20Quizzes/Quiz.md")    ->  "Tasks & Quizzes/Quiz.md"
    decodeURI("Work%28new%29/Quiz.md")          ->  "Work(new)/Quiz.md"
    decodeURI("Top%2010%25/Quiz.md")            ->  "Top 10%/Quiz.md"
    decodeURI("Caf%C3%A9%20Notes/Quiz.md")      ->  "Café Notes/Quiz.md"
    decodeURI("C%2B%2B/Quiz.md")                ->  unchanged

The set that survives untouched is therefore what JavaScript's `encodeURI`
leaves alone, minus three — `(` and `)` close a destination, `#` starts a
heading — and minus `/` and `:`, which the rename sheet refuses anyway. It is written into the contract as a literal string rather than
described, so either side can test a character against it:

    contracts/shared-rules.json
      -> specialNames.renameFolder.linkRewriting.escapingSet.leaveUnescaped
      =  ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789;,@&=+$-_.!~*'?

(This line lost its trailing `?` when the correction two paragraphs down
was written, and said the wrong thing for a day. Copy the string from the
contract, never from here — or better, assert against it: Windows'
`TheEscapingSetIsTheContractsCharacterForCharacter` pins the code's copy
against the contract's, which is the only check that catches a character
quietly added to or dropped from either.)

Everything else — the space, `%`, the quotes and brackets, and every non-ASCII
letter — is percent-encoded as UTF-8 **once escaping runs at all**, and
`decodeURI` gives all of it back. That last clause matters more than it looks:
nothing is encoded unless the name needs it, so `Café` goes into a link as
`Café` and only `Café Notes` becomes `Caf%C3%A9%20Notes`. Reading
`leaveUnescaped` as "always encode everything else" is the way the two apps
would write different text for the same rename, so there is a case pinning it.

### Two things this section said first and got wrong

Both were caught by an adversarial review that measured the pipeline instead
of reasoning about `decodeURI` in isolation, and both are kept here because
the correction is the useful part.

- **A lone `%` does NOT need escaping, and `%` is not in the trigger set.**
  The argument for it was `decodeURI("10%/Quiz.md")` throwing. Quartz never
  sees a bare `%`: it parses with `remarkRehype`, and the Markdown parser
  normalises `%` to `%25` on the way to HTML long before the link transformer
  runs. Measured in the container — `[b](Top10%/Quiz.md)` arrives as
  `Top10%25/Quiz.md`, `[a](Top%2010%/Quiz.md)` as `Top%2010%25/Quiz.md`.
  `WouldBreakAMarkdownTarget` on Windows is already right; do not add `%`.
- **`?` belongs in `leaveUnescaped`, and this section twice said otherwise.**
  It first claimed a folder named with `#` or `?` loses whichever spelling is
  used — true for `#`, false for `?`, because `sluggify` STRIPS a `?` from the
  real folder's name. It then claimed both apps "escape `?` anyway", which the
  mac's code did not do: `?` is not a trigger, so `Why?` always went in
  unescaped. What that left was a rule where the folder resolved when it was
  called `Why?` and not when it was called `Why Not?` — the escaped
  `Why%20Not%3F` slugs to `Why-Not-percent3F` and 404s, while the real folder
  and the unescaped link both slug to `Why-Not`. `?` is now in the set. It
  cannot arise on Windows, where a folder name may not contain one, but the
  encoder is a pure string transform so the case still runs there.

### What Windows owed — ✅ done 2026-09-07

Kept as it was written, because the reasoning is the point of the section and a
deleted obligation takes its reason with it. Landed on branch
`issue/31-rename-link-escaping`, commit `7deff069`: `Spelled` calls a
`PercentEncoded` driven by `leaveUnescaped` in BOTH branches, and
`FolderPathRewriterTests` deserialises every case. 1125 passed, 2 skipped, 0
failed (1031 before).

**A TWELFTH case went in with the fix**, and it is the part worth reading even
now the work is done. `Spelled` has two reasons to escape — the new name would
break a Markdown destination, or the OLD segment arrived percent-encoded — and
NONE of the original eleven reaches the second. Eight take the first (a space or
a bracket in the new name); the other three reach no encoder at all, because
`Assignments` and `Café` need no escaping and the wikilink case is not a
Markdown link. A `Uri.EscapeDataString` left behind in the second branch alone
would have passed all eleven. The new case
(`[q](All%20Tasks/Quiz.md)`, "All Tasks" → `Q&A`, expecting
`[q](Q&A/Quiz.md)`) is the only one that reaches it. It is named in
Windows proposed it, and it should be green on the mac already.

**What was originally owed, and why:**

**Three** of the eleven cases failed on Windows, and they were a request
rather than damage:

- **“an ampersand is left as it stands”** — `Tasks` → `Tasks & Quizzes`,
  expecting `[q](Tasks%20&%20Quizzes/Quiz.md)`.
- **“a comma is left as it stands”** — `Tasks` → `Unit 1, Day 2`, expecting
  `[q](Unit%201,%20Day%202/Quiz.md)`. **This is the one that will actually
  happen.** `Unit%201%2C%20Day%202` slugs to `Unit-1-percent2C-Day-2` while
  the folder slugs to `Unit-1,-Day-2`, and “Unit 1, Day 2” is this project's
  own naming pattern.
- **“a question mark is left as it stands”** — unreachable on Windows, where a
  folder name may not contain `?`, but the encoder is a pure string transform
  so the case still runs.

All three were ONE change in
`windows-app/Plantoir.Core/Models/FolderPathRewriter.cs`: replace
`Uri.EscapeDataString` in `Spelled` with an encoder driven by `leaveUnescaped`
above — in BOTH of its branches, which is the half that reads as optional and
is not. It keeps only `A-Za-z0-9-._~`, so it over-encodes `&`, `,`, `+`, `'`,
`!` and `*` alike. **Not all eleven break, and this line said they did.** The
ones that 404 are the eight characters `decodeURI` leaves encoded and
`sluggify` then turns into `-percent…`: `; , @ & = + $ ?`. `?` is an ordinary
member of that set and not a special case — `Why%20Not%3F` slugs to
`Why-Not-percent3F` by the same mechanism as the rest. (What IS peculiar to `?`
is why the UNESCAPED spelling works: `sluggify` strips it from the real
folder's name too, so both sides land on `Why-Not`.) `%27`, `%21` and `%2A` decode back to `'`, `!` and
`*` and resolve fine, so over-encoding those three is noise rather than damage.
Corrected 2026-09-07 by an adversarial review of the fix; the encoder is
unchanged by the correction, because the eight that DO break include both of
the ones a teacher will actually type. Nothing else in the rule changes, and the
mac's version of it is `spelled(_:likeThe:in:)` in
`mac-app/QuartzTeachers/Models/FolderPathRewriter.swift`.

**And a second obligation that is easy to miss** — done in the same commit;
the file deserialises `linkRewriting.cases` now, keeps its five as named
anchors, and pins the code's copy of `leaveUnescaped` against the contract's
string directly. That last check is the one worth copying to the mac: a
behavioural walk over the set can only test the characters the CODE has, so a
character quietly ADDED to either app's constant is invisible to it.
`windows-app/Plantoir.Tests/FolderPathRewriterTests.cs` used to retype five
cases of its own rather than deserialising `linkRewriting.cases`, so **nothing
on the Windows side went red on its own** — the three failures above are invisible
there until the cases are wired in. `contracts/README.md`'s own rule is to
deserialise and never retype, and this file was one of the places that did not
— until 2026-09-07.

The per-cent case, “a per-cent sign is escaped” (`Top 10%` →
`[q](Top%2010%25/Quiz.md)`), **passes on Windows already** and is not work:
`Top 10%` triggers escaping on its SPACE, and `EscapeDataString` encodes the
`%` with everything else. It is in the contract to pin what encoding COVERS,
not what triggers it.

### What was rejected, so it is not proposed again

- **Copying `Uri.EscapeDataString` for parity's sake.** Parity with a rule
  that produces a 404 is not worth having; the measurement above is what
  settled it.
- **Escaping wikilinks the same way.** The mirror-image mistake — Obsidian
  writes `[[All Tasks/Quiz 1]]`, plain.
- **Widening the rename sheet's refusals to cover `#` and `?`.** Refusing
  more names is a product decision nobody has made. For `#` neither spelling
  resolves in Quartz anyway (`%23` survives `decodeURI` and slugs through
  `-percent`); for `?` see the correction above.
- **Angle-bracket destinations, `[q](<Tasks/Quiz 1.md>)`**, were left out of
  that piece as pre-existing on both sides. They are handled on the mac since
  #97 (2026-09-26) — see "Inside angle brackets: the third spelling (#97)"
  below — and Windows matched them on 2026-09-30 (#338, parity bundle 2:
  `FolderPathRewriter`'s `(?!<)` plain pattern, its own `AngleLink` pass with
  a lookahead `>`, the name spelled plain inside the brackets; the live
  web-address defect — `[h](<https://…/Tasks/…>)` repointed — went with it).

### Inside angle brackets: the third spelling (#97)

CommonMark lets a Markdown destination sit inside angle brackets,
`[q](<Tasks/Quiz 1.md>)`, which is how a space goes into a link without `%20`.
Obsidian's own links never use this form, so it appears only where a teacher
typed it — but where it does, a folder rename missed it. The plain pattern
`(\]\()([^)\s]+)` reads up to the first space, so (measured with
`NSRegularExpression` against the pre-fix pattern; Windows had the identical
one in `FolderPathRewriter.cs` until 2026-09-30):

| Link | Target read before #97 | What a rename of `Tasks` did |
|---|---|---|
| `[q](<Tasks/Quiz 1.md>)` | `<Tasks/Quiz` | nothing: the first segment is `<Tasks` — **the defect** |
| `[q](<Tasks/Quiz1.md>)` | `<Tasks/Quiz1.md>` | nothing, for the same reason |
| `[q](<Units/Tasks/Quiz1.md>)` | `<Units/Tasks/Quiz1.md>` | rewritten **by luck**, percent-encoded |
| `[q](<Units/Tasks/Quiz1.md)` (no `>`: not a link) | `<Units/Tasks/Quiz1.md` | **rewritten**, although it is plain text |

**What the site does with the form (measured).** Quartz v4.5.0 has no
angle-link code of its own: `remark-parse` reads the destination (CommonMark),
`remark-rehype` makes the `href`, and from there it is the path every Markdown
link takes (`links.ts`). Measured on 2026-09-26 with `remark-parse@11`,
`remark-rehype@11` and `rehype-stringify@10` from npm — the majors in Quartz's
`package.json`, not the image's exact lockfile — under node 22:

| Written | `href` produced |
|---|---|
| `[q](<All Tasks/Quiz 1.md>)` | `All%20Tasks/Quiz%201.md` |
| `[q](<Tasks & Quizzes/Quiz.md>)` | `Tasks%20&%20Quizzes/Quiz.md` — the same as the escaped form |
| `[q](<Unit 1, Day 2/Quiz.md>)` | `Unit%201,%20Day%202/Quiz.md` — the same |
| `[q](<Top 10%/Quiz.md>)` | `Top%2010%25/Quiz.md` — the same |
| `[q](<Work(new)/Quiz.md>)` | `Work(new)/Quiz.md` |
| `[q](<All%20Tasks/Quiz 1.md>)` | `All%20Tasks/Quiz%201.md` |
| `[q](<Tasks/Quiz 1.md> "t")` | `Tasks/Quiz%201.md`, with `title="t"` |
| `[q](<Unit 1 > Review/Quiz 1.md>)` | **not a link** — literal text |
| `[q](<Unit%201%20%3E%20Review/Quiz 1.md>)` | `Unit%201%20%3E%20Review/…`; `decodeURI` gives back `Unit 1 > Review` |
| `[q](<Units/Tasks/Quiz1.md)` | **not a link** — literal text |

So the third rule is: **inside angle brackets, write the new name PLAIN**,
unless it contains `<`, `>` or a line break — the only characters that end the
form — in which case it is percent-encoded with the existing encoder (`%3C` and
`%3E` are outside the reserved set `decodeURI` keeps, so they come back as the
real characters). The parser normalises the plain spelling to exactly the
`href` the Markdown rule's escaping would have produced, and plain keeps the
shape the teacher chose — the only reason to write the brackets is to avoid
`%20`. The older second reason to escape still holds: a segment that ARRIVED
percent-encoded goes back percent-encoded.

**How the mac does it** (`FolderPathRewriter.swift`): a third `LinkStyle`,
`angleBracketedMarkdown`, with the pattern `(\]\(<)([^<>\r\n]+)(?=>)`. Two
details in it are load-bearing:

- **The closing `>` is a lookahead.** The rewriter writes the opening group
  and the rewritten target, then copies on from the END of the match; a
  consumed `>` would be deleted from every rewritten link, leaving
  `[q](<All Tasks/Quiz 1.md)` — which looks right in a diff line and is not a
  link. (Must-fail M6 below.)
- **The plain pattern gained `(?!<)`**, `(\]\()(?!<)([^)\s]+)`, so a
  destination that opens with `<` is read by exactly ONE pattern. Without it
  the plain reader still rewrites a deeper segment (percent-encoded, which
  resolves and so passes by eye), counts the link twice, and rewrites the
  unterminated `](<…` that is not a link.

The passes run wikilink, then angle-bracketed, then plain.

**Known limits, deliberately not handled.** A CommonMark backslash escape
inside the brackets (`<a\>b.md>`) is not decoded: the match stops at the `\>`,
so a folder segment before it is still rewritten correctly, but a folder whose
OLD name contains `<` or `>` written that way is not recognised — rare of rare,
since Windows refuses those characters in names outright. And the pattern does
not check what FOLLOWS the `>`, so two shapes that are not links (measured:
literal text to remark) are read as one — a `>` inside the target,
`[q](<Tasks/a>b.md>)`, and an unterminated `](<…` followed later on the same
line by a stray `>`. The harm is a rewrite of text that already names the
folder; a tighter lookahead was considered and not taken. A `#` in a NEW name
is not handled here any more than in the rest of this rule: `<Unit #2/…>`
goes in plain and becomes a heading fragment on the site, where the escaped
`%23` would 404 anyway (see the `#` bullet under "What was rejected"), while
Obsidian — unmeasured — would read the two differently. Obsidian's reading of the
form was **not measured**; its help documents `[text](<Note with spaces.md>)`
as supported, and the site half above is the one that was.

**Contract.** Twelve cases in `shared-rules.json` →
`specialNames.renameFolder.linkRewriting.cases` (13 → 25), with the
measurements in `insideAngleBrackets`. Both suites already deserialise that
list, so nothing had to be wired. **Windows fails eleven of the twelve on
arrival** (all but the page-name guard), and that is the request.
**The web-address guard is red there because it is a LIVE Windows defect
today, not only a missing feature**: `FolderPathRewriter.cs`'s `Scheme`
test is anchored at the start of the target, and the plain pattern reads
`<https://example.com/Tasks/handout.pdf>` with its `<`, so the scheme is not
seen and a rename of `Tasks` repoints the link at a page on somebody else's
site — the 2026-09-01 bug again. The mac never had it: its test is "a colon
before the first slash", which `<https:` still passes. (The plan's "identical
pattern, so identical results" missed that the two apps' out-of-course tests
differ; found by the implementation review, via a line-for-line Python port of
the .cs, not under `dotnet`.) The mirrored fix clears it for free — the angle
target is then `https://…` and the anchored scheme matches — but a PARTIAL
port that adds `(?!<)` and forgets the angle pass turns that case green only by
accident, because the link is then read by nobody. `FolderPathRewriter.cs` owes `(?!<)` on `MarkdownLink`, the angle
pattern with its `>` as a lookahead, and a third branch in `Spelled`. The trap
that passes review is keeping the Markdown rule inside brackets: it writes
`<All%20Tasks/…>`, which resolves, and it fails five of the cases.

**Must-fails run on the mac** (each applied, seen red, reverted; counts are
contract cases): dropping the angle pass — 9 red; dropping `(?!<)` — the
unterminated case red and the link counted twice; spelling the angle style by
the Markdown rule — 6 red; never escaping inside brackets — the `>` case red;
dropping the arrived-encoded branch for this style — the `%20` case red;
consuming the `>` — 9 red, every rewritten link losing its `>`.

**Rejected:** applying the Markdown escaping inside the brackets (resolves, but
rewrites the teacher's spelling, and passes every guard); dropping the brackets
and converting the link (edits text beyond the folder segment); escaping `>` as
`\>` (remark accepts it, but it is a second escaping mechanism with Obsidian's
reading unmeasured); one pattern with an optional `<` (the `>` would have to be
consumed or re-appended, and the spelling has to know the style anyway).

**`PageReferences`, the copy's reader, reads the third spelling too** (since
[#325](https://github.com/russellgordon/plantoir/issues/325), 2026-09-26). Its
Markdown pattern used to be `\]\(([^)\s]+)`, which read `](<one pic.png>)` as
`<one` — a name that names nothing, so copying a page between courses silently
left such a picture behind. Each Markdown shape is now read by ONE pattern, and
both are REFERENCES to this section's constants (`markdownLinkPattern` with
its `(?!<)`, `angleBracketedLinkPattern` with its lookahead `>`), never copies.
A new `.angleBracketed` kind is read like `.encoded` — percent-decoded, the raw
text when it does not decode, because remark resolves `<a%20b.png>` and
`<a b.png>` to the same address — and written back through
`FolderPathRewriter.spelledInsideAngleBrackets`, this section's own rule:
PLAIN inside the brackets unless the name holds `<`, `>` or a line break, or
the old segment arrived encoded. All four of its shapes go through the code
and comment mask. Measured at 0 angle-bracket destinations in `support/`; it
is here because a teacher can type it. `copyingAPageBetweenCourses.cases`
carries two cases, and `PageReferencesTests` pins the rewritten text (which a
case's `expect` does not carry).

**The walks read Markdown-style page links too** (folded into #325 by the
director's ruling). Publishing, the unpublish referrer test, the links
question and check_section read wikilinks only until then, and never a
Markdown-style link in any spelling: a teacher with Obsidian's "Use
[[Wikilinks]]" turned off published classes without a page they use.
`AssistSectionGraph.everyLinkAsWritten` now reads both Markdown shapes,
through the same mask, resolving a destination by its last component the way
a wikilink resolves (`shared-rules.json` → `followingLinks.markdownStyleLinks`).
Measured: ONE local Markdown link in all of `support/` —
`ENL1W/shared/Concepts/Indigenous Storywork.md`, `["I Lost My Talk"](I%20Lost%20My%20Talk)`,
itself dead on the site (it resolved relative to `Concepts/` while the page is
in `Reading/`) — now a wikilink. **Not done:** a page RENAME does not rewrite a
Markdown-style link to the renamed page (a folder rename does, above).

---

[◀ Previous: The Build Pipeline](05-build-pipeline.md) · [Back to index](README.md) · [Next: Deployment ▶](07-deployment.md)
