# plantoir.app

The marketing site. Sources live here; **finished pages are written into
`site/`**, which is what gets deployed. Nothing in this folder is served.

Deploying is explicit: the Netlify site is NOT connected to GitHub, so
pushing this repository deploys nothing. Build, preview `site/` locally,
and deploy when it is right (delta upload — an unchanged site sends nothing;
token from `NETLIFY_AUTH_TOKEN`, or else the stored credential named
`containerized-quartz-netlify`: the Keychain item on a Mac, the generic
Windows Credential Manager credential of the same name on Windows, the one
the course launchers use (#452); site id from `website/site.json`).

```bash
python3 website/build.py                 # write site/
python3 website/build.py --check         # report problems, write nothing
python3 website/build.py --serve         # preview locally; edits rebuild on refresh
python3 website/build.py --deploy        # build, then deploy to plantoir.app
python3 website/build.py --verify-deploy # fetch plantoir.app, confirm it matches site.json
```

`--deploy` automatically runs the same check `--verify-deploy` does once Netlify
reports the upload ready — it fetches `https://plantoir.app` and confirms the
page's version-note line matches `site.json`, retrying a few times since
Netlify reporting "ready" and its CDN actually serving the new content are not
the same instant. This is advisory, not a build failure: a network blip
fetching the check is never treated as evidence the deploy itself failed, only
a genuine, persistent version mismatch is (`website/netlify_deploy.py`,
`verify_live()`). Run `--verify-deploy` on its own to check a past deploy
without deploying anything new.

plantoir.app is itself a free-tier Netlify project, so `--deploy` also writes
`site/_headers` (its own block rewritten, never appended, on every deploy;
#462) — a Content-Security-Policy that keeps Netlify's own
"Powered by Netlify" ad badge off the site, the identical fix
`scripts/deploy.py` applies to every class site (see
`documentation/07-deployment.md`, "Suppressing Netlify's own ad badge"). The
scanning logic lives once, in `scripts/netlify_badge.py`, and
`website/netlify_deploy.py` imports it rather than carrying its own copy;
`website/test_netlify_deploy_headers.py` covers the wiring.
`website/test_netlify_token.py` covers where the token is read from,
including a round trip through the real Credential Manager on Windows with a
throwaway credential; like its neighbours, no suite runs it
(`python -I website/test_netlify_token.py`).

## Plantoir Help, at `/help/` (#840)

Every build also asks `help/build_help.py` for Help's web copy and puts it in
`site/help/`: the Mac's pages at `/help/<id>.html`, which are addresses the
apps open and must never move, and the PC's at `/help/windows/<id>.html`. Each
page links to the same page for the other computer (the Mac and Windows switch,
ruled 2026-11-14; `help/README.md`, "The website's Mac and Windows switch").
Nothing in `website/` reads or rewrites a Help page.

- `build.py` runs `--web`; `--check` runs `--release-web` into a scratch
  folder it throws away, and prints a note with the count while Help is not
  finished; `--deploy` runs `--release-web`, which refuses a stub, a
  placeholder picture and anything Windows' form of a page still owes. A
  Help build that fails is a problem of the site build, shown with its last
  lines, so a deploy is refused with it (`build.py` → `help_problems`).
- `HELP_PAGES_THE_APPS_OPEN` names the Help pages the apps link to; a build
  that does not write one of them is a problem.
- A page of the site may not be named `help`.

## The update feeds (`updates/`, #204)

`website/updates/macos.xml` is the feed a released Plantoir on a Mac asks once a
day for a new version; `updates/windows.xml` is the Windows app's, since its v1.4.2.
Each is **signed**, so the site must serve the exact bytes that were signed:
`build.py` copies `updates/*.xml` (and any `*.xml.signature`, NetSparkle's
detached form) into `site/updates/` byte for byte, never parsing and rewriting
them, and checks each in both modes: the mac's with `update_feeds.problems_with`
(well formed, signed, every download the platform's own asset under its own
version's release, never the other platform's), and since #428 the Windows
one with `windows_feed.problems_with` (newest item by real version order and
written first, every item's download signed and under its own release, and
`windows.xml.signature` VERIFIED against the feed's bytes with
`AppUpdates.PublicKey` — pure-stdlib Ed25519, so it runs with plain `python`
on either machine). `--deploy` refuses when any `updates/*.xml` or
`*.signature` is not byte for byte `git show HEAD:<path>`, and when either
feed's newest version is not the release `site.json` says that platform
shipped in (its card's pin, else the version line, `build.shipped_version`)
or is above `MARKETING_VERSION` / `<Version>` in `Plantoir.csproj`, which
since #861 name the release being built and may be ahead; afterwards — like `--verify-deploy`
— it fetches each live feed, compares it with `site/`, and follows its newest
download to a 200 of the right length: the check for a feed deployed before
its release was published. For the Windows feed it also verifies the live
`windows.xml.signature` against the live feed and, on Windows (or anywhere
with `PLANTOIR_VERIFY_WINDOWS_INSTALLER=1`), reads the newest installer
(about 240 MB) to verify its signature; from the mac it compares the length
and says so. `website/test_windows_feed.py`
covers all of that with a throwaway key.

`updates/macos-notes.html` is the cumulative release notes the feed is built
from, and is NOT served. Both files are written only by
`website/update_feed.py` at a release cut — never by hand
(RELEASING.md → "The update feed (macOS)"). `website/test_update_feed.py`
covers the generator and the checks with a throwaway key; it is macOS-only
(hdiutil, Sparkle's tools), which is why it is here and not in `scripts/`.
`updates/rehearsal-*/` holds a dress-rehearsal feed, is ignored by git and is
never copied by `build.py`.

## What is where

| File | What it is |
|---|---|
| `site.json` | Site-wide facts: the tagline, the repository, the current version and release month, the order of the navigation, and the live example sites. |
| `shots.json` | One entry per screenshot: its id, how it is captured, its alt text and its caption. |
| `layout/base.html` | The page skeleton every page is poured into — head tags, top bar, footer. |
| `assets/style.css` | The whole stylesheet, copied to `site/assets/`. |
| `pages/*.html` | One file per page: a front matter block, then the body. The file name is the URL (`features.html` → `/features`), except `index.html`, which is the front page. |
| `shots/` | The screenshot harness. See below. `shots/scenes.py` lists the v1.4.0 scenes; `shots/marketing_folder.py` sets up the kept marketing folder; `shots/csp-correlation.json` and `shots/csp-correlation-ics4u.json` say which ICS3U and ICS4U activities reach which AP CSP learning objectives; `shots/marketing/` holds the College Board source's address and hash (never its text) and the How I Teach page. |

## Writing a page

```html
---
title: What Plantoir does — Plantoir
description: One sentence, used for search results and link previews.
nav_label: Features
---

<div class="page-head">
  <h1>What it does</h1>
  ...
```

`title`, `description` and `nav_label` are required. `body_class` is optional
(the front page uses `home`).

Inside the body you can use:

- `{{shot:courses}}` — a screenshot, by its id in `shots.json`. Add a modifier
  with a pipe: `{{shot:site-phone|device}}` for a capture that already has a
  device drawn around it, `|narrow` for one that should not be widened.
- `{{version}}`, `{{released}}`, `{{repo_url}}`, `{{support_email}}`,
  `{{tagline}}`, `{{site_name}}`, `{{base_url}}` — from `site.json`.
- `{{demo_links}}` — the list of live example class sites.
- `{{ready_made_ontario}}`, `{{ready_made_other_sentence}}`, `{{skeleton_codes}}`
  — counted from `support/` at every build; `{{availability:<key>}}`,
  `{{download_cards}}` — drawn from `site.json`. See "What the
  pages read from data" below. A count typed into a page is refused.

A page that leaves a `{{placeholder}}` unfilled, or names a screenshot that
does not exist, is reported. `--check` turns that into a non-zero exit, which
is what the release checklist runs.

**Add a page to `site.json`'s `nav` list** or it will be built but never
linked. Measure the header before you do: nine links (since #587) fit one
row from 820 px up, and two rows on a phone only just. At the phone sizes in
`assets/style.css` (14 px, 12 px gap; 13.5 px, 10 px gap at 370 px and
below), 373 px gives two rows and 371 px gives three, and 360 px gives two
and 355 px three. That leaves about 2–5 px to spare at 360–390 px (measured
2026-10-17, Chrome for Testing). Android's Roboto or a larger text setting
can tip 360 or 375 back to three rows, which is harmless, since the page
never scrolls sideways. A tenth link needs a new layout, not a smaller font.

## Screenshots

Every image on the site is captured from the real app and the real class
sites, twice — once in light appearance and once in dark. Screenshots are
also **platform-aware**: Windows visitors see native Windows WinUI 3
screenshots, while macOS/other visitors see native macOS SwiftUI screenshots.
Full architecture and pipeline documentation is in [`SCREENSHOTS.md`](SCREENSHOTS.md).

### Capturing on macOS

There are two working folders, and each picture is taken in one of them:

- **`~/Plantoir Marketing`** — the KEPT marketing folder, for every app scene
  new in v1.4.0: ICS3U (sections 1 and 2) and ICS4U (section 1) from their
  ready-made content, a reference copy of ICS3U, and ICS3U and ICS4U revised to
  answer to AP Computer Science Principles as well. See "Regenerating every image".
  **Every picture shows one path, `~/Desktop/Teaching`** (Russell, 2026-10-04: the
  name "Plantoir Marketing" read as the product's machinery in nine scenes'
  path bar and in the schedule sheet's folder destination): for the scenes,
  `capture.py` MOVES the marketing folder to `~/Desktop/Teaching` with the demo
  folder set aside, rewrites the courses' absolute paths, and puts both back
  (`MarketingFolderShownAsTeaching`; a move, because the app resolves a link to
  its real path). A scene picture that shows "Plantoir Marketing" is refused.
- **`~/Desktop/Teaching`** — the demo folder: ENG2D, MCV4U and SCH3U, whose
  sections are deployed as the live example sites. The hero, the class-site
  shots, search, the phone and the colour figures come from here, because a
  visitor can follow those to a real site. ICS3U and ICS4U are never
  deployed to a public site: an embedded curriculum page puts its text on
  the page, and
  the College Board's words were cleared for Russell's own folder, not for
  the web (ruling Q2).

```bash
python3 website/shots/capture.py --app      # hero and the older window shots, demo folder
python3 website/shots/capture.py --sites    # the class websites and the phone
python3 website/shots/capture.py --provision-demo   # first time only: the three demo courses
```

`--provision-demo` makes ENG2D, MCV4U and SCH3U through the app's own
new-course panel (the `DemoWorkspaceProvisioning` UI test), then gives the
folder the state `shots/marketing/folders.json` describes (`shots/demo_folders.py`,
#445): each section's colour scheme (vintage-sepia, midnight-orchid,
forest-moss — the panel writes quartz-standard), the teacher's last name, the
live sites' markers, and every section's front page on the **latest class dated
on or before January 15** of the school year with every class after it
unpublished. That last part is asked of the app's own door (`Plantoir
--state-dir … --mcp-stdio <folder>`, `unpublish_pages` from the next class's
date on), so the app repoints the front page itself and no third copy of that
rule exists. "On or before", never "on": 2028-01-15 is a Saturday.

What a door call COSTS, said plainly: on the Mac each change zips the course
into `courses/_backups` (once per course, since every section goes through one
server) and rebuilds that section's site headless (`preview.sh --build-only`,
into the real builds folder, starting the website builder if it is not
running) — four builds for the four demo sections on a first run, and the
Mac's tools have no switch to skip it. `capture.py` runs the door with
`--state-dir` on a temporary folder, so nothing reaches the real activity
trail. On Windows the same tools take `preview: false`, which
`capture_windows.py` passes, so nothing is built; `plantoir-mcp.exe` takes no
`--state-dir`, so its calls DO land on the real trail. A second run, with the
front pages already right, makes no call at all.

Before v1.4.0 the same step, then called `--provision`, only wrote launchers and
markers and never ran that test, although its docstring said it did — so the
demo folder could not actually be made from nothing.

### Capturing on Windows

```powershell
python website/shots/capture_windows.py                  # every Windows picture
python website/shots/capture_windows.py --sites          # the class-site shots, in Edge windows
python website/shots/capture_windows.py --figures        # the hero and the two colour figures
python website/shots/capture_windows.py --app [a,b]      # the app's own scenes, How I Teach and schedule
python website/shots/capture_windows.py --print-set      # what printing does: print-page and print-handout
python website/shots/capture_windows.py --provision-demo <folder>   # no pictures: a demo folder's state (#445)
```

Every run, whichever pass, first runs `shots/test_demo_folders.py` (no
`dotnet test` discovers website/shots tests, so this is where Windows gates
them) and stops if it is red. The demo sites it photographs (`DEMO_COURSES`,
which `hero_windows.py` reads too) come from `shots/marketing/folders.json`,
the same file the mac reads.

Every Windows picture is ONE real window photographed whole by
`website/shots/windowshot/` (Windows.Graphics.Capture on the window's handle:
its own corners and alpha, nothing cropped, masked or drawn — #380). It takes
the desktop: it switches Windows between light and dark and puts the colour
mode back, and it ends every process it started.

- **The app's scenes** are staged by the app itself:
  `Plantoir.exe --stage-scene <scene> --theme light|dark --folder <working
  folder> --ready-file <file>` opens the window, drives it to the state the
  caption describes through the app's own code, and writes `staged` (or
  `refused: <why>`) to the ready file; `website/shots/app_scenes_windows.py`
  then photographs it and ends it. Every run uses `--state-dir`, so no
  teacher's setting or trail is touched. The preview, the progress and the
  coverage maps are REAL previews built by the launchers; the assistant's plan
  is the app's own answer to the promise card's "Hide Unit 2, Day 3"
  (matched in code, so no assistant has to be downloaded). Windows' `schedule`
  picture is the Schedule a deploy sheet alone, with Windows words of its own
  (`SCREENSHOTS.md` → "The one rule" says why the notification cannot be
  photographed whole). The hero's middle card is the one staged
  state (a deploy would put a site online). This replaced
  `--capture-marketing-shots`, which rendered window CONTENT with
  `RenderTargetBitmap` — no window, square corners, bubbles typed by hand.
- **Two working folders, both made by the app** (`--stage-scene provision`,
  the New Course panel for each course, the real installer at the real
  clock): `~/Teaching` (ENG2D, MCV4U, SCH3U — the demo, disposable) and
  `~/School Web Space` (ICS3U, ICS4U and last year's ICS3U — the v1.4.0
  scenes' folder, kept). The courses, their sections and the school year the
  reference copy is filed under come from `shots/marketing/folders.json`
  (#459): `demo_folders.provision_courses_argument` and
  `reference_copy_argument`, so a kept copy's own year wins and a new one is
  filed the year before the clock's. A demo folder with other sections than
  the file's is deleted and made again (the scene leaves a course that is
  already there as it is), and on every run that wants it the demo STATE is
  applied right after (`capture_windows.provision_demo`), so no picture is
  taken in the New Course panel's colours and front pages. A marketing course
  with no folder destination yet is given folders.json's `publishTo`; the kept
  folder's (`Websites`, `Websites\ICS4U`) are left as they are, and every
  scene makes each course's OWN destination folder before it runs. The one part a Windows machine cannot make is the
  College Board pages, extracted from the Course and Exam Description by a
  macOS-only helper (`ced_statements.swift`) and never committed
  (`folders.json` → `marketing.collegeBoardPages`): for the three scenes that
  show them (two maps, both-curricula, curriculum-settings) the mac's own
  ICS3U, ICS4U and ICS3U-2025 were copied in by hand, by design. **Every picture shows
  `~/Desktop/Teaching`**, as the mac's do: for each set of scenes the folder's
  `courses` are put in `~/Desktop/Teaching` and that folder's own courses set
  aside beside them, then both put back (`ShownAsTeaching`). The COURSES are
  swapped rather than the folder because renaming the folder itself was
  refused ("Access is denied") while a File Explorer window had it open.
- **The class sites** are Edge `--app` windows, driven over the DevTools
  protocol in the window photographed: an anchor is scrolled to once the page
  stops moving and CHECKED near the top of the page column, the search is
  refused with no result, and the page's own theme is checked against
  Windows'. `site-phone` is a narrow Edge window.
- **No OCR read-back yet** (Windows.Media.Ocr is the candidate): every
  Windows picture is checked by eye, and each scene refuses the states it can
  detect in code instead.

`python website/shots/capture_windows.py --provision-demo <folder>` takes no
picture: it gives a demo folder whose courses the app has made the same state
the mac's `--provision-demo` gives it — colour schemes, the teacher's last
name, stand-in site markers, and every front page on the latest class on or
before January 15 — through `plantoir-mcp.exe` (beside `Plantoir.exe`, or the
Debug build `app_scenes_windows.py` uses) and the same `demo_folders.py`.
The `--app` pass runs this step itself after the `provision` scene (#459);
run it by hand only for a folder made some other way.

### Only macOS's own window capture, kept whole

Every picture is made ONLY with `screencapture -x -l <window id>` —
macOS's built-in window capture, with the window's real corners AND its
natural shadow, taken while its app is the ACTIVE one (macOS draws a
smaller, lighter shadow round an inactive window) — and a figure of several
windows is those captures placed WHOLE with `Image.alpha_composite`, on a
canvas computed to hold every shadow in full: never `-o`, never a crop
through a window or its shadow, never a trim, never a corner re-rounded or a
mask drawn, never a drawn, blurred or scaled shadow, and no scaling of a Mac
capture at all (#434, Russell 2026-10-03/04 — some shadows had been cut off
and the windows did not match). Every Mac picture is served at its own
pixel size and drawn at half that, the window's size in points. A figure
that must not show Safari's toolbar is taken in a window that has none
(`shots/webwindow.swift`), not cut out. The page draws no corner or shadow
either (`.shot img` has no filter; only a Windows capture, which has no
shadow of its own, keeps a `drop-shadow`). `shots/test_native_corners.py`
fails on any picture the pages show whose corner is square or drawn tighter
than a real window's, on any Mac picture with alpha above 1 in its outermost
3 px (a cut-off shadow), and on any single-window picture whose shadow
margin is not the active window's `shadow.NATIVE_MARGINS` (taken inactive,
with `-o`, cropped or scaled); `capture.py` keeps a failing scene picture out
of `site/img`, refuses a hero source whose margin is wrong, and ends every
run by naming any picture there that fails, with exit 1. The rule, what was removed and what Windows owes:
[`SCREENSHOTS.md`](SCREENSHOTS.md), "The one rule".

```bash
python3 website/shots/test_native_corners.py
python3 website/shots/capture.py --colour-figures          # re-take colour-schemes and light-and-dark
python3 website/shots/capture.py --browser-shots site-sch3u-chemistry   # re-take named class-site shots
```

### What it borrows and puts back

The Mac's appearance, the app's remembered window sizes, the frontmost
application, and any Safari window it opened — and, for a `--scenes` run,
the Mac-wide Keyboard navigation setting (`AppleKeyboardUIMode`), switched
off so no sheet photographs with a focus ring and put back exactly after,
including on SIGTERM/SIGHUP. Check it with
`defaults read -g AppleKeyboardUIMode` after a run that died; the run prints
the value to restore when it starts. It holds off sleep while it runs
so a capture started at night survives the displays going dark — but the Mac
itself has to stay awake and unlocked.

### Things that do not work, and what was done instead

Written down because each cost an afternoon:

- **`xcodebuild` does not hand its environment to the test runner.** The demo
  folder arrives as `TEST_RUNNER_MARKETING_WORKSPACE`. Passing it unprefixed
  gives a green run with one skipped test and no screenshots — success, with
  nothing to show for it. Check the count of captured images, never the exit
  code.
- **XCUITest cannot scroll these SwiftUI forms.** Neither
  `scroll(byDeltaX:deltaY:)`, which is accepted and does nothing, nor
  `swipeUp()`. So no capture may depend on anything below the fold. That is
  why there is no shot of the per-section colour and typography controls: the
  class sites make the same point.
- **The assistant's box exists long before it works.** The window opens saying
  it is starting, and the box stays disabled — and a disabled field cannot
  take keyboard focus — until the model has loaded. Waiting for `isEnabled` is
  the only readiness signal that means anything.
- **The prompt shelf cannot be driven.** Its groups are DisclosureTriangles
  that do not open from a synthesized click, so the phrasings inside them are
  unreachable from a test.
- **Quartz serves the previous build immediately.** A section that has been
  previewed before comes back too fast to photograph its progress, so the
  harness deletes that section's built pages first.
- **A UI-tested app cannot see a real scheduled run.** Under
  `UITEST_WORKSPACE` the app reads scheduled records from a temporary folder,
  so the notification scene schedules through `--mcp-stdio` instead, outside
  the isolation. A record written into the temporary folder would photograph a
  deploy that never happened.
- **An embedded curriculum page puts its text on the deployed site.** A class site shows the
  full wording of every expectation a lesson embeds, even with the curriculum
  folder hidden from the sidebar — which is why ICS3U and ICS4U, whose
  College Board pages are the College Board's words, are photographed in the
  in-app preview and never deployed to a public site: each deploys to a
  folder inside the kept folder.
- **The class site inside the app's preview renders dark even in a light
  capture.** Quartz reads `(prefers-color-scheme: light)` and treats anything
  else as dark, and the embedded web view does not report a light preference.
  Nothing in the app's own appearance is wrong; the site simply chooses dark.
  Left as it is rather than clicking the site's own toggle from a test, which
  would then persist and reverse the problem in the other pass.

### Why not a headless browser

The class sites are photographed in Safari on a real screen because that is
what the type rendering, the scrollbars and the window chrome actually look
like on a Mac. A headless renderer approximates all three. The phone shot uses
the Simulator with RocketSim drawing the device around it, for the same
reason.
## Regenerating every image

Every picture on plantoir.app is made by `website/shots/capture.py` from the
real app and real class sites. Nothing is edited by hand, and nothing on a page
is typed that a folder can count.

```bash
python3 website/shots/capture.py --dry-run     # proves every scene can be set up; launches nothing
python3 website/shots/capture.py --provision   # makes ~/Plantoir Marketing if missing, reuses it if not
python3 website/shots/capture.py --scenes      # the eleven v1.4.0 scenes, light and dark
python3 website/shots/capture.py --only reference,two-maps   # re-take some
python3 website/shots/capture.py --publish     # republish the three demo class sites
python3 website/shots/capture.py --app         # hero and the ENG2D window shots, in ~/Desktop/Teaching
python3 website/shots/capture.py --sites       # the class sites, search, phone and the figures
python3 website/shots/capture.py --colour-figures   # only the two colour figures, from the three home pages
python3 website/shots/capture.py --browser-shots <id,id>   # only these class-site shots
python3 website/shots/capture.py --print-set   # what printing does (v1.7.0): see below
python3 website/shots/capture.py --code        # the Code page (v1.8.0, #562): see below
python3 website/shots/capture.py --quizzes     # the Quizzes page (v1.8.1, #587): see below
python3 website/build.py && python3 website/build.py --check
```

**What printing does (v1.7.0, `--print-set`).** `print-page` (light and
dark) and `print-handout` (static, light: it is paper) are taken from a
PREVIEW of MPM2D's example content in a working folder of their own,
`~/Plantoir Print` (`--print-folder` names another): the published demo
sites carry no printable page, and a preview is where a teacher presses
Print. The run makes the folder when it is absent — `setup.sh` answered the
way the New Course panel answers it — then previews the section, photographs
*Similar Triangles Practice* in `webwindow.swift` (no browser toolbar, since
the address is localhost; the window is scrolled to the page's top, because
Quartz scrolls a page about 300 points down to show its place in the sidebar),
prints its Questions only handout in Chrome for Testing the way the Print
button does (`handout_pdf.mjs`), and shows that PDF in the same kind of
window. Both are whole window captures with their own corners and shadow.
A payload page changed since the folder was made is not in it: delete the
folder and run again. Windows takes the same two shots with
`capture_windows.py --print-set` (`print_set_windows.py`; the course is
`print_set.py`'s, shared by both): `SCREENSHOTS.md` → "Windows Capture".

**The Code page (v1.8.0, #562, `--code`).** `code-python`, `code-python-error`,
`code-swift` and `code-quiz` (light and dark; each was Mac only, `windows:
false` and owed by name in `test_build_data.py`'s `WINDOWS_PICTURE_OWED`,
until its Windows twin was taken, #590) are taken from
PREVIEWS of the kept marketing folder (`~/Plantoir Marketing`, not moved: no
path shows in them) — ICS3U for the Python and the quiz, ICS4U for the Swift.
First the run gives the folder what they need (`marketing_folder.apply_code_steps`,
also part of `--provision`): ICS3U's pages that the ready-made course made
runnable after the folder was made (#561) are brought up to date, but only a
page that is still exactly what an earlier payload made of it (its committed
versions read from git; the installer's per-section dates and the College
Board embeds set aside and put back), so a page somebody changed is left and
named; and two pages of our own are planted, `shots/marketing/Reading Input
in Swift.md` in ICS4U's Programs (no payload has Swift) and `Check Your
Loops.md` in ICS3U's Exercises (no payload has a quiz). The previews are built
from THIS tree's recipe as committed (`git archive HEAD`, so nothing uncommitted rides along) rather than an app bundle
(the app plays no part in a class-site picture), so the first run builds the
website builder and, for ICS4U, gets Swift ready. Each page is photographed
in `webwindow.swift` with `--prepare shots/prepare/<id>.js`: after the settle
and the scroll to the top, the script presses Run (typing the input first) or
answers the first quiz and presses Check, waits for the contract's words —
the status line's "Finished." or "Finished with an error.", the quiz's
"Right!" and its explanation shown — checks the output, scrolls only as far
as it takes to bring the block's bottom (its output included) inside the
window, and only then is the window photographed; it fails the
run with its reason, or when `--prepare-timeout` (120 s here) runs out.
Vision must read each shot's `expectText`. The print set (both platforms)
takes only scene `print-set`, so these never reach MPM2D's preview. `--code-shots code-python` retakes some of them.
On Windows, `capture_windows.py --code` takes all six from native previews
of `~/School Web Space` with the same prepare scripts (#590;
`website/SCREENSHOTS.md` → "The Code and Quizzes pages' figures on
Windows"); the Swift two since 2026-10-23 (Swift runs on Windows since
v1.8.6, #570). Two things in
the pictures are the page's own, not the capture's: `code-python-error`'s
traceback names `main.py` while the page's prose says `hours.py` (#561's
known mismatch: that prose is about a program on the student's computer),
and `code-python` keeps the paragraph under Spot the Bug's block, which
describes the bug, out of frame, because the picture shows it fixed.

**The Quizzes page (v1.8.1, #587, `--quizzes`).** One self-check question per
subject, just checked, light and dark (each Mac only, `windows: false` and
owed by name in `WINDOWS_PICTURE_OWED`, until its Windows twin was taken,
#590; the last two on 2026-10-31): `quiz-math` (MCV4U, *Check Your Curve
Sketching*: a root estimated from a graph inside the question, answered 0.35
against `0.35 ± 0.06`), `quiz-chemistry` (SCH3U, *Check Your Stoichiometry*:
a `\ce{}` equation and two blanks, the moles right and the mass wrong — 4.39 g,
the answer that skips the mole ratio — so one blank shows ✓ and one ✗ with the
explanation open), `quiz-english` (ENG2D, *Check Your Reading*: the sight
passage above a select-all question) — all three previews of the DEMO folder,
`~/Desktop/Teaching` (`--workspace`) — and `quiz-code-run` (ICS3U in the
marketing folder: *Check Your Loops*' fifth question, whose stem holds a
` ```python run ` block, run, answered, and the page's score under it). The
page also shows `code-quiz` again, for code highlighted in a stem. The three
demo pages live in `shots/demo/` and are named in `folders.json →
demo.plantedPages`, so `demo_folders.apply_demo_state` plants them on both
platforms (Windows' `capture_windows.py` included) and a clone makes them
from the repository; Check Your Loops is `CODE_PAGES`' own. Both kinds are
planted by `demo_folders.plant_page`: written when absent, brought up to
date when the kept page is still an earlier committed version of its source
(how the kept four-question Check Your Loops gets its fifth question), and
otherwise left as somebody changed it and named — and `--quizzes` then
stops, because the picture would not be of the committed page. The run
REFUSES a demo folder that does not hold exactly ENG2D, MCV4U and SCH3U
(`demo_folders.identify`): while the v1.4.0 scenes run, the marketing folder
sits at `~/Desktop/Teaching`. Then, as `--code` does, it mirrors the
committed recipe into each folder and photographs each page in
`webwindow.swift` with `--prepare shots/prepare/<id>.js`: the script waits for
the quiz to be built (and, for `quiz-math`, its graph drawn and its
mathematics set; for `quiz-chemistry`, typeset with no `.katex-error`),
answers, presses Check, waits for the contract's words (`right`,
`notRight`, `oneBlankRight`, `score`, `finished`), then scrolls only as far as it takes
to bring the quiz's bottom (the score, for `quiz-code-run`) 56 points inside
the window (24 for `quiz-math` and `quiz-code-run`, whose top margin is 16
rather than 40: #590, 2026-10-31, so they fit the window on Windows too) — and FAILS, naming the height, when that pushes the question's
top (the passage's, for `quiz-english`) under the title bar, so a cut-off
quiz is never photographed. Planting puts the three pages into
`~/Desktop/Teaching` for good: later hero and app-window retakes show them
in the sidebar, and the live demo sites carry them from their next deploy.
`--quiz-shots quiz-math` retakes some; `--code --code-shots code-quiz`
retakes the Code page's quiz, whose frame shows the page's opening sentence.
On Windows, `capture_windows.py --quizzes` takes all four the same way, from
native previews of `~/Teaching` and `~/School Web Space` (#590;
`website/SCREENSHOTS.md` → "The Code and Quizzes pages' figures on Windows").

**Before starting:** the screen unlocked and left alone for about an hour,

**Before starting:** the screen unlocked and left alone for about an hour,
Focus off, Plantoir's notifications allowed, the Safari profile `⎚` present,
nothing else using Xcode, and the app built from the tree you are releasing
(the Dock rebuild — `capture.py` tests the project in the checkout it sits in,
and copies launchers from THAT checkout's Debug build, found by the
`WorkspacePath` DerivedData records; until 2026-09-27 it took whichever
`Plantoir-*` folder sorted last, which on a Mac with several clones was
another clone's two-day-old bundle). The run asks for Safari and UI-automation permission in its first
minute; answer both and walk away.

**Both folders from a clone (#445).** Nothing in either kept folder is needed
to make it again: `shots/marketing/folders.json` describes both as rules and
data — the courses and sections, the demo colours, front pages and site names,
the marketing courses' destinations, which section is second-semester and in
the week of which day, and which school year a new reference copy is filed
under — and `shots/test_demo_folders.py` (run by `verify.sh`) lays every course
out from its ready-made content with the real installer, at a September 2026
clock and a September 2027 one, and checks what each scene needs. It checks
NEEDS, not byte-identity: the folders follow today's payloads, so a picture
taken in a folder made today differs from one taken in the kept folder (made
from the 2026-08-17 payloads for the demo folder) wherever the payload has
changed since, and is retaken at the next reshoot. Not in the repository, and
said so in folders.json: the College Board pages' words (hand-copied by
Russell from `~/Plantoir Marketing/.sources/College Board Curriculum`; a fresh
mac makes 56 of the 66 from the public document and drafts the other ten),
the live sites' Netlify ids (the kept demo folder's `.netlify_sites/`; a folder
made from `folders.json` gets stand-in markers, enough for every picture and
NOT enough to deploy to the live sites — deploying from one makes a new site),
and `~/Plantoir Marketing/courses/Archive.zip`, Russell's own snapshot of the
three marketing courses, which carries College Board text. The kept ICS3U-2025
keeps its section 2 in September (it was copied before the second-semester
step existed); no scene shows it. Two dates are never written down: the
second semester is computed from the section's own dates, and the reference
year is READ from the folder's copy (`reference_school_year`) — `capture.py`
passes it to the UI tests as `MARKETING_REFERENCE_YEAR`, and only a folder
without a copy yet takes the year before the clock's. Windows' capturer reads
the same file for its courses, sections, reference year and destinations
(#459). To check that the kept
folders still match every rule (read-only; never in `verify.sh`):
`PLANTOIR_DEMO_FOLDERS_COMPARE=1 python3 website/shots/test_demo_folders.py`,
and add `PLANTOIR_DEMO_FOLDERS_APP=<…/Plantoir.app/Contents/MacOS/Plantoir>` to
run the front pages through the app's door in a temporary copy.

**The marketing folder** (`website/shots/marketing_folder.py`) is made once and
kept. `--provision` makes ICS3U and ICS4U through the app when they are
missing, then, in the folder only — never the shipped payload:

- in BOTH ICS3U and ICS4U (`CSP_COURSES`), a **College Board Curriculum**
  folder with one page per AP CSP *learning objective* (`CRD-1.A` …), the objective's exact text with its essential
  knowledge statements verbatim beneath (`college_board.py`). The words are
  read from the College Board's public Course and Exam Description, fetched
  into the folder's `.sources/` and checked against the SHA-256 in
  `shots/marketing/csp-codes.json`; **none of that text is in this
  repository**. Ten objectives quote exam-reference code drawn as blocks, which
  no reading of the columns can set out faithfully: `--provision` writes a draft
  of each into `.sources/College Board Curriculum drafts/`, and a person sets it
  out from the document into `.sources/College Board Curriculum/`, which is
  then used as it is (checked only for the objective's words and every EK
  code — so READ the document's pages, not the draft: the drafts lose the
  `←` arrows, even in statements not flagged as drawn, and miss a bullet
  that runs onto the next page). The ten set out on 2026-09-27 put each
  Text and Block form in its own fenced code block, the Block form as the
  words drawn with nesting shown by indentation, the drawn boxes around
  arguments left out and a box standing for a list or an index written as
  `[ ]`;
- an embed per objective in each activity the course's correlation names
  (`shots/csp-correlation.json` for ICS3U, `shots/csp-correlation-ics4u.json`
  for ICS4U), inside its existing `## Curriculum connection` block after the
  Ontario ones (the map counts transclusions, never plain links). Each is data:
  a row per page with its codes, a reason in our own words and an evidence
  phrase the tests find on the page; pages read and not tagged are listed
  under `dropped` with the reason. ICS4U's was made on 2026-09-27 by reading
  every page of the payload and checked row by row by two Opus readers; a test fails if an ICS4U activity page with a
  curriculum block is neither tagged nor dropped;
- ICS4U's second curriculum DECLARED (`curriculum_folders` gains
  `College Board Curriculum` after `Curriculum`, what ticking the box writes);
- a folder destination for each of the two courses, so nothing they
  deploy — the scheduled deploy included — reaches a public site, since
  their pages print the College Board's words (ruling Q2): ICS3U deploys to
  `School Web Space`, ICS4U to `School Web Space/ICS4U` (a folder destination
  writes `<folder>/section<N>` with `rsync --delete`, so one shared folder
  would let each course overwrite the other's section 1). The new-course
  panel writes `deploy_target: netlify` for every course, so `netlify` with
  no site recorded (`.netlify_sites/`, or a section's older
  `.netlify_site.json`) is not a choice and is replaced; any other
  destination, or Netlify once a site is recorded, is left alone;
- `How I Teach.md` for ICS3U (our own words, `shots/marketing/`);
- ICS3U section 2 moved to a second semester (its dates shifted by whole
  weeks so its first class is in the week of 1 February of the school year
  the clock is in, worked out by `demo_folders.py`; section 1 keeps the
  payload's dates), so the start-of-year scene is the week before school
  rather than a semester already under way with 13 classes "dated before
  today";
- a reference copy of ICS3U for the previous school year (its year is read
  back from the copy itself, never computed), through the app.

Every step says "made" or "already there", a second run changes nothing, a file
you changed is "left as you changed it", and a folder holding any course but
ICS3U, ICS4U and their reference copies is refused before anything is written.
Declaring ICS3U's second curriculum is not a set-up step: the
`curriculum-settings` scene does it in Course Settings, because that is the
picture. No scene photographs ICS4U's, so for ICS4U the set-up writes it.

**The scenes** are listed in `website/shots/scenes.py` with what each sets up.
Most are `MarketingScenes` UI tests; the notification banner is a REAL
scheduled deploy asked for through `Plantoir --mcp-stdio` (a UI-tested app
reads scheduled records from a temporary folder, so it could never see a real
run's), photographed the moment the banner appears after the run's record says
it succeeded.

**A green run means every image was made and checked.** A scene FAILS, and is
named, when a picture it owes is missing, when the text Vision reads on it
(`ocr.swift`) lacks a word in `shots.json → expectText`, or when the state
behind it was wrong (an empty plan, a refused copy, an empty second map). The
count is the exit code now.

It puts back the Mac's appearance, window sizes, Obsidian's list of vaults,
Keyboard navigation (`defaults read -g AppleKeyboardUIMode` to check) and
the frontmost app, and cancels any schedule it set that has not run. **It
leaves** one notification in Notification Center (a script cannot withdraw
another app's), ordinary lines in the activity trail
(`~/Library/Logs/Plantoir/activity.txt` — "previewed ICS3U 1", and so on; the
UI-tested app has no switch to send them elsewhere, and adding one would be a
product change for a marketing script), and the kept folder.

**Until the release it photographs exists**, a new shot is marked
`awaiting_capture` in `shots.json`: `build.py` renders nothing where it goes
and lists it on every build, so `--check` passes and the pages can be
reviewed. **`--deploy` refuses** while any such shot has no image. Retaken
shots carry their new alt text and caption under `retake`. Pictures are checked in a staging folder and only those that
pass are promoted; a shot taken in both appearances then loses
`awaiting_capture`, and a retake's words are promoted with its picture
(`capture.py → promote_captured_shots`), so the words never describe a
picture that is not there. A shot that cannot be taken for a reason that is
not the release — the Mac's Focus, somebody's open Obsidian — carries
`waiting_on: "#<issue>"` as well: `--deploy` lets it through, the section goes
out on its text alone, and the issue says how to take it (the first two were
`schedule` and `how-i-teach`, #367). Only an issue reference counts. `--check` also reports a link to `page/#section`
whose section does not exist.

**The GeoGebra figure (v1.9.0, #578, `--geogebra`).** `geogebra-sketch`
(light and dark; Mac only until its Windows twin was taken on 2026-10-31 by
`capture_windows.py --geogebra`, #590, once the Windows runtime carried
GeoGebra, #687) is MPM2D's
*The Slope-Angle Conjecture* with its sketch opened. It is taken from a
preview of MPM2D made from its example content, as the print set's is, in
the folder `--print-folder` names — required here, with no default, and a
NEW one when the kept `~/Plantoir Print` predates the page: the run refuses
a folder whose MPM2D lacks it, before mirroring anything into it — and
built by this tree's recipe as committed (`git archive HEAD`), as `--code`
is. `shots/prepare/geogebra-sketch.js` taps *Open the sketch*, waits for the
applet's drawing canvas, scrolls instantly (the site scrolls smoothly, which
a prepare script's two frames do not wait out) to put "The sketch" heading
64 points below the window's top, and refuses a sketch whose bottom would be
cut off. Provisioning answers `setup.sh`'s colour-scheme browser with Enter
since 2026-10-24: it ends on "Enter to select", not a question, and the
first run sat on it for ten minutes.

## What the pages read from data

- **Counts.** `build.py`'s `site_counts()` counts `support/` at every build:
  `{{ready_made_ontario}}` (payloads whose manifest names no other
  `jurisdiction`), `{{ready_made_other_sentence}}` (", and one British Columbia
  course"), and `{{skeleton_codes}}` (Ontario's catalogue less the Ontario
  payloads, to the nearest hundred, because the page says "about"). `--check`
  REFUSES a digit written within four words of "course" or "code" in the same
  sentence: "39 Ontario codes" was typed once, and one of the 39 was British
  Columbia's.
- **Machinery words.** `--check` also refuses `toolchain`, `script`, `docker`,
  `container`, `model`, `feed` and the rest (`build.py → MACHINERY`) in what a
  visitor reads — rule 1 of the repository, which the app enforces for its own
  sentences. "API token" is allowed: Cloudflare's dashboard calls it that.
- **Deploy and publish (#443).** DEPLOY puts a site online; PUBLISH only
  marks a page so the next deploy includes it — the app's two words, which the
  site teaches. `--check` refuses every "publish" (and "publishing",
  "unpublish", …) that is not inside one of the page-marking sentences named in
  `build.py → PUBLISH_MEANS_MARKING_A_PAGE`, read in each page AS BUILT (so the
  layout, the navigation and build.py's own blocks count), in each page's
  description, in every shot's alt, caption and expectText (a pending
  `retake`'s words instead of the ones it replaces), and in site.json's words.
  An ALLOWLIST on purpose, unlike `scripts/test_deploy_words.py`'s list of old
  phrases: the site is small enough to name every sentence allowed, and a list
  of forbidden phrases misses the next new one. A new sentence that marks a
  page goes into that list beside its page; one that puts a site online says
  deploy. Text inside `<code>` (`publishForSection1`) is not read.
- **Pages that moved.** `site.json → redirects → moved` names each page whose
  address changed — `publishing` became `deploying` in v1.4.4 (#443). `build.py`
  writes each as two forced 301s into `site/_redirects` (the address, and
  everything under it; a browser carries the `#fragment` across), removes the
  old page's built copy, and answers the old address the same way under
  `--serve`, to HEAD as well as GET. `--check` refuses a move whose new page is
  missing, whose old page is still in `pages/` or the nav, or whose old address
  a page still links to — relative, root-relative (`/publishing/`) or absolute
  (`https://plantoir.app/publishing/`).
  Never remove a move: links to the old address from outside cannot be counted.
- **Short addresses.** `site.json → shortcuts → to` names an address that
  lands on a section of a page — `/math` on `/visualizations/#diagrams-and-graphs`
  (#486, v1.7.0; the page was `/interactive/` until DECISIONS 41 renamed it,
  and that address is now a move). `build.py` writes each as a small page at `site/<from>/`
  that sends the browser on, rather than a `_redirects` rule, because how
  Netlify treats a redirect whose destination carries a `#section` was never
  measured. `--check` refuses one whose page or section is missing or whose
  address is also a page. No element on a page with a graph may have the id
  `math`: function-plot reads `window.math`, which such an element becomes,
  and every graph on the page then fails.
- **Availability.** `{{availability:<key>}}` prints "On the Mac. The Windows
  version gets this in a later release." under a section while `site.json →
  availability → features → <key> → windows` is false, and nothing once it is
  true. An unknown key is a `--check` problem.
- **Download cards.** `{{download_cards}}` draws both cards from `site.json →
  downloads`. A card with no `pinned` version links GitHub's evergreen
  `releases/latest/download/<asset>`; that URL 404s for a platform whose
  installer is missing from the newest release, so such a card is PINNED to the
  last release that has it and says "version <pinned>". Windows is pinned to
  1.1.0 (v1.2.0 onward carried the DMG only); unpin it in the release that ships
  the Windows installer again. The asset names are frozen (RELEASING.md).

## plantoir.app is generated, and its screenshots are taken by a robot

The marketing site used to be one hand-written `site/index.html`. It is now
five pages — home, features, day to day, deploying, support — generated by
`python3 website/build.py` from sources in `website/`. Netlify still deploys
`site/`, unchanged, so nothing about hosting moved.

**Nothing here needs a Windows implementation for the site itself.** It is one
site for one product; a second one built on Windows would be a second product.
What Windows owed it was *pictures* — and that harness is now built and used:
`website/shots/capture_windows.py` and `website/shots/hero_windows.py` capture
every id in `website/shots.json` from a real Windows machine, and
`site/img/` carries the `<id>-windows-light.png` / `<id>-windows-dark.png`
pair for every one of them (`hero`, `assistant`, `courses`, `coverage`,
`colour-schemes`, `light-and-dark`, `new-course`, `preview`, `progress`,
`search`, and all four `site-*` shots) — confirmed 2026-08-22. This section
used to describe the harness as future work owed once the Windows app shipped;
it has shipped and this is done. What follows below is now history — how the
mac's own capture mechanism works and why it could not simply be copied — kept
because the lessons in it are real, not because the task is still open.
(Reopened in part on 2026-09-27: the `-windows` pictures owe the native-corners
rule, and `hero`, `colour-schemes` and `light-and-dark` show Windows visitors
the Mac picture until they are retaken — `SCREENSHOTS.md` → "The one rule",
#375.)
(Those three were retaken as whole native captures on 2026-10-03, #380, and
Windows visitors see them again; the single-window Windows shots still owe
the rule.)

### What Windows built

Every image on the site exists twice, `<id>-light.png` and `<id>-dark.png`,
because the pages swap them with `<picture>` and
`media="(prefers-color-scheme: dark)"`. The ids are listed in
`website/shots.json` along with their alt text and captions. Windows captures
a third and fourth file per shot — `<id>-windows-light.png`,
`<id>-windows-dark.png` — using the same ids.

### Why the mac's capture mechanism will not port

Three mac-specific things carry this, and each needs its own Windows answer:

- **The window screenshots are native single-window captures, not test-runner
  screenshots.** The tests drive the app with XCUITest, but the pixels come
  from `screencapture -x -l <window-id>` — the programmatic equivalent of
  Command-Shift-4, Space, click, shadow included (#434) — because that is the only capture that
  delivers the window's rounded corners genuinely transparent, with macOS's
  own subpixel anti-aliasing. `window.screenshot()` was used first and bakes
  the desktop into the corner curves; masking the corners off afterwards
  approximates the radius and leaves stray fringe pixels, which is exactly the
  rendering-bug look a marketing page cannot carry (fixed in commit
  `fa4bb6fa`). Whatever Windows uses (WinAppDriver, an accessibility-driven
  harness, `PrintWindow`) has to produce the window alone with its real alpha
  channel, not a screen crop and not a rectangle that gets its corners shaved
  off in post.
- **The window SIZE is forced, not remembered.** Passing
  `-"NSWindow Frame <autosave-name>" "<frame>"` as a launch argument puts the
  frame in AppKit's argument domain, which outranks the saved value — so every
  capture is 1280×800 regardless of where the window was left. The capture
  script saves and restores the remembered frames around the run, because the
  app writes them back on quit. Windows needs an equivalent: force the size,
  and put the teacher's own window size back afterwards.
- **Appearance is switched machine-wide.** There is no per-app override that a
  SwiftUI app reads, so the run sets the Mac to light, captures, sets it to
  dark, captures, and restores whatever it found — in a context manager, so a
  crash mid-run still puts it back. Windows has a per-user app/system theme
  setting; whatever is used there, restoring it is not optional.

### The trap that cost the most time here

`xcodebuild` does **not** hand its own environment to the test runner process.
Setting `MARKETING_WORKSPACE` and running the tests produced a green run with
one skipped test and no screenshots — success, and nothing to show for it. The
variable has to be passed as `TEST_RUNNER_MARKETING_WORKSPACE`, which arrives
in the test as `MARKETING_WORKSPACE`. Expect the same hop in whatever runner
Windows uses, and check the *count of captured images*, never the exit code.

### Three more traps, met on 2026-08-19, that will port themselves

- **The assistant photograph depends on a Settings toggle.** The picture is of
  the "Shall I go ahead?" card — but that card only appears when "ask before
  changing" is on, and the development machine's own copy may have it turned
  off. With it off the assistant does not fail: it CARRIES OUT the request,
  the capture shows "1 page is now hidden." instead of a plan, and the demo
  course really has a page hidden in it afterwards — which then poisons the
  *other* appearance's capture with `AssistWording.alreadyHiddenOne`. The harness must
  stage the setting on for the run and restore the teacher's own value after,
  exactly as it stages window frames (`capture.py` does this now). Windows
  keeps an equivalent setting; its scenes run with `--state-dir`, a fresh
  settings file in which "asks before changing" is on by default, so the
  staged assistant shows the plan and never carries it out.
- **Photograph progress when a step is NAMED, never after a fixed sleep —
  and know which steps can actually appear.** The progress shot used to
  wait for the progress view to exist and then sleep six seconds; on a
  machine with a warm container the whole build finished inside the sleep,
  and the capture showed the finished site — the same picture as `preview`,
  filed as progress. The test now waits for the milestone text to contain
  "Opening the preview" and shoots the moment it does. That sentence and
  not a prettier one, because instrumented 20 Hz polling showed it is the
  ONLY state a capture can reach: the launcher's early lines arrive in one
  buffered chunk, and the pre-build "Launching Quartz preview" line — the
  final milestone's marker — completes every milestone at once, so every
  earlier step is gone before a test can look. A preview then spends the
  whole build, minutes, on a full bar captioned with its last step — a
  product defect recorded in `TODO.md`, and one Windows shares, since the
  milestone tables and the launcher output are the same on both platforms.
  Two smaller traps inside that finding: the milestone sentence is the
  element's accessibility VALUE, and its label is empty — a wait on the
  label alone never fires while the sentence is plainly on screen — and
  the pointer-parking pause inside the save helper once outlived the very
  step being photographed, so park before waiting, not after. The built output is also cleared before EACH
  appearance pass, not once per run — clearing it once left the dark pass
  photographing the light pass's finished build.
- **Launch with window restoration off.** A capture that dies mid-test kills
  the app with two windows open (main plus assistant); every launch after
  that restores both, and every element query in every test then finds two of
  everything and fails with "multiple matching elements". On the mac the fix
  is the `-ApplePersistenceIgnoreState YES` launch argument; whatever Windows
  session-restore mechanism exists, captures must start from exactly one
  window.

### The demo sites were renamed on 2026-08-19

The deployed demo sites now follow a per-SECTION scheme —
`<code>-s<n>-2026-gordon.netlify.app`, e.g. `eng2d-s1-2026-gordon` — and
ENG2D has a section 2 site of its own. `shots/marketing/folders.json` (read
by `capture.py` and `capture_windows.py` since #445) and `website/site.json`
carry the new names. (`MarketingShotCapturer.cs` used to write fixture
configs with the old per-course names; since #380 it writes no fixtures at
all — the app makes its working folders through the New Course panel.) The authoritative record of what is actually
deployed is the demo working folder itself:
`courses/<CODE>/.netlify_sites/section<n>.json`.

### The demo courses, and why those three

The screenshots are taken against a working folder holding ENG2D, MCV4U and
SCH3U, created through the app's own new-course panel rather than by writing
folders directly — so the pictures show what a teacher's folder actually looks
like, not what a script thinks it should. The three codes were chosen so that
between them the class sites show prose, typeset mathematics, and chemistry
notation, which is most of what anyone doubts a Markdown site can do. Since
#445 the three, their sections, colours and sites are written in one place,
`shots/marketing/folders.json`, which the UI tests read as well.

Rejected: hand-made screenshots (they go stale silently, which is how a
marketing site ends up showing an interface that no longer exists), and a
headless browser for the class sites (it approximates macOS type rendering,
scrollbars and window chrome rather than showing them).

