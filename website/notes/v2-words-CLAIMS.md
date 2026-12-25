# plantoir.app for v2.0.0: the claims and what makes each true

Tree: `origin/int/74-fifteenth-window` at `fd8e269fa`. "Help" means a page under `help/pages/`, each of which lists the product files it covers in its own `covers:` front matter; a claim checked against a Help page was read there, not in Swift or C#. "Carried" means the sentence's fact was on the page before the rewrite and was NOT checked again here: every carried claim is also in the numbered list at the end, for the reviewer.

## Site-wide (`site.json`, `layout/base.html`)

| Claim | Made true by |
|---|---|
| "Class websites from your course notes, for Mac and Windows." | Ruled words, #840 comment 8. Both installers: `site.json` → `downloads`. |
| "Plantoir builds a class website from a folder of Markdown notes." (tagline; not ruled) | `help/pages/quick-start.md`, `help/pages/working-folder.md` |

## Home (`pages/index.html`)

| Claim | Made true by |
|---|---|
| An app for a Mac or a Windows PC; a website for each class | `help/pages/quick-start.md` |
| Notes are Markdown files, written in Obsidian or any text editor | `help/pages/write-in-obsidian.md` |
| Plantoir shows the website on your own computer, and sends it when you choose Deploy | `help/pages/preview.md`, `help/pages/deploy.md` |
| A course code is enough to start | `help/pages/new-course.md`; `shots.json` → `new-course` |
| An address that stays the same all year | `help/pages/site-address.md` (carried) |
| Search; computer or phone; light or dark appearance | `shots.json` → `search`, `site-phone`, `light-and-dark` (carried) |
| Mathematics and chemical formulas are typeset | `help/pages/notation.md` |
| A diagram or graph is drawn from a few lines of text | `help/pages/figures.md`, `help/pages/diagrams-from-text.md` |
| A worksheet prints as a handout, answers as a separate key | `help/pages/printing.md` |
| GeoGebra sketches and PhET simulations | `help/pages/geogebra.md`, `help/pages/phet.md` |
| Questions students check; they see whether they were right and the explanation | `help/pages/quizzes.md` |
| "Growing Success calls this assessment as learning" | Carried; Ontario's policy document, not the tree |
| Answers stay in the student's browser; not sent; not a mark | `help/pages/quizzes.md` |
| The coverage map: one square per expectation, shaded by pages that address it; made at each build | `help/pages/coverage.md`, `scripts/build_site.py` |
| Two curricula get a map each | `help/pages/second-curriculum.md` |
| A plantoir is a dibber | Ruling 7 keeps the paragraph; a dictionary fact |
| Plantoir builds each website with Quartz | `documentation/06-quartz-customizations.md` |

## Features (`pages/features.html`)

| Claim | Made true by |
|---|---|
| Preview builds the section's website and shows it in the window; same website as a deploy | `help/pages/preview.md` |
| Opens at the front page or the page last viewed; Settings; Option on a Mac, Alt on a PC, for the other once | `help/pages/preview.md` lines 77 to 96 (Option); Alt on a PC carried |
| Ready-made courses, counts | `build.py` → `site_counts()` counts `support/` at each build |
| Outline for other Ontario courses; drama and chemistry examples; expectations included either way | Carried |
| A lesson shows its expectations by embedding each expectation's page | `help/pages/coverage.md` ("with the exclamation mark in front, is what counts") |
| Pale square for an expectation no page addresses | `shots.json` → `coverage` alt (carried) |
| The map is a page of the website, linked from Key Links; a course setting turns it on or off | `help/pages/coverage.md` |
| Coverage tab: counts hidden pages too; clicking a code opens its page in Obsidian | `help/pages/coverage.md` lines 86 to 98; `mac-app/QuartzTeachers/Views/Section/CoverageTabView.swift` |
| Two curricula: tick folders in Course Settings; one lesson counted on both | `help/pages/second-curriculum.md`; `shots.json` → `curriculum-settings`, `both-curricula` |
| Plantoir does not include a second curriculum's pages | Carried from Support |
| Reference courses: keep a copy or import; own group by school year; read, preview, open in Obsidian; cannot deploy; pages locked | `help/pages/keep-for-reference.md`, `help/pages/import-for-reference.md` |
| Copy a Page: pictures copied, linked pages optional, copies arrive hidden | `help/pages/copy-a-page.md` |
| Undo and Redo in the Edit menu; the item names the action ("Undo Publish Pages"); a list per working folder | `help/pages/undo.md` |
| A deploy can be taken back; the website goes back to the version before | `help/pages/undo.md`, "Take back a deploy" |
| Backups: whole course; by hand at any time; made by Plantoir before certain changes; restore | `help/pages/backups.md` |
| Search: titles and text of every page; words around the match; nothing to set up | Carried; `shots.json` → `search` |
| Phone: navigation behind a button; one website | Carried; `shots.json` → `site-phone` |
| Mathematics and chemistry between dollar signs | `help/pages/notation.md` |
| Flowchart, pie chart, timeline from text | `help/pages/diagrams-from-text.md` |
| TikZ diagram; function graph students drag and zoom; both print black on white | `help/pages/figures.md` (print claim carried) |
| GeoGebra sketches | `help/pages/geogebra.md` |
| PhET simulations; the website carries its own copy | `help/pages/phet.md` |
| Python `run` can be changed and run; Swift `run` runs with typed input | `help/pages/code.md`, `help/pages/code-blocks.md` |
| Four kinds of question | `help/pages/quizzes.md` |
| Printable page: Print button; questions, answers or both | `help/pages/printing.md` |
| Tick boxes kept in the student's browser; My Progress counts ticks under a success-criteria heading | `help/pages/task-boxes.md`, `help/pages/my-progress.md` |
| Pictures and PDFs in Media; YouTube or Vimeo address shows as a player | `help/pages/media.md`, `help/pages/videos.md` |
| Each section: colour scheme, fonts, header emoji, site title, in the course's settings | `help/pages/section-look.md` |
| Light and dark appearance on every class website | Carried; `shots.json` → `light-and-dark` |
| Clubs: "This is a club"; folders, first meeting page, front-page heading in your words; the word in each page's name, Week 1, Week 2 | `help/pages/club.md` line 38; the rest carried |
| Three places; more than one | `help/pages/destinations.md` ("Deploy to a second place as well") |
| Address does not change between deploys | `help/pages/site-address.md` (carried) |
| Scheduled deploy; computer on and awake | `help/pages/schedule-deploy.md` |
| Plantoir works fully without an assistant | `help/pages/assistants.md`, first sentence |
| Outside assistant: separate program, own account; three: GitHub Copilot, Claude, Codex | `help/pages/assistants.md` |
| GitHub's education programme includes GitHub Copilot for verified teachers; GitHub decides | `help/pages/github-education.md`; `help/facts.json` |
| Revise With in the Course menu opens it in the working folder on that course; guides kept in the working folder are read first | `help/pages/revise-with.md`, `help/pages/assistants.md` line 73 |
| Plan a unit: agreed in conversation, built on go; Planning tab; never on a class website; shared as a small website, with or without a password | `help/pages/plan-a-unit.md`, `help/pages/share-plan.md` |
| Printed handout, worksheet or quiz as a PDF with key, kept outside the course | `help/pages/handouts-with-assistant.md` |
| Fix a problem from the Problems tab | `help/pages/fix-with.md` |
| How I Teach is read at the start of each session and never put on the website | `help/pages/how-i-teach.md` (carried wording) |
| What an outside assistant reads goes to its maker's service; Plantoir sends nothing by itself | `help/pages/assistants.md` |
| Local assistant: runs on the computer; a sentence; says what it would do and waits; nothing sent; one-time download on pressing Download; Apple silicon on a Mac; also in Section and Classes menus | `help/pages/local-assistant.md` |
| Example websites built from ready-made courses and deployed with Plantoir | `site.json` → `demo_sites`; `README.md` "The demo courses" |
| Requirements: Apple silicon and macOS 15.7.7; Windows 10 or 11, 64-bit | `help/pages/quick-start.md`; `site.json` → `downloads` |
| First run downloads what is needed, a few minutes; then works offline; deploy to Cloudflare or Netlify needs a connection | `help/pages/slow-first-build.md` (carried) |

## Visualizations (`pages/visualizations.html`)

Every "What you type" block, every figure and every "What it accepts" list for TikZ, `functionplot` and GeoGebra is the earlier page's, with its sentences reworded and no fact changed (carried; sources `help/pages/figures.md`, `help/pages/geogebra.md`, `support/agent_guidance/skills/plantoir-math-graphs/SKILL.md`). New claims:

| Claim | Made true by |
|---|---|
| The guide by subject (mathematics, coding, science) | Ruling 13's own list; `SKILL.md` table, lines 39 to 42 |
| A circuit diagram is drawn in a TikZ block with `circuitikz` | `support/agent_guidance/skills/plantoir-math-graphs/SKILL.md` lines 40 and 115 |
| PhET: who makes it; the block; `sim:` is the last part of the address | `help/pages/phet.md`, "Write the block" |
| The card, the button with the size, opens in the page, own copy, nothing sent | `help/pages/phet.md`, "What students see" |
| `sim`, `alt`, `locale`, `screens`; in a quiz question or explanation, not a choice; prints as the picture | `help/pages/phet.md` |
| First preview downloads and keeps it; later ones use the kept copy; preview once connected before scheduling | `help/pages/phet.md`, "The first preview downloads the simulation" |
| The credit sentence, word for word, and "any use … that is not commercial" | `contracts/shared-rules.json` line 36198 (`sentence`); `help/pages/phet.md` line 95 |
| GeoGebra's "Made with GeoGebra®" line | Carried |
| An assistant reads the guides Plantoir keeps in the working folder | `help/pages/assistants.md` line 73; `help/pages/revise-with.md` line 115 |
| Claude was asked this and added this block | Carried: a past trial, not checkable in the tree |

## Printing, Quizzes, Code (`pages/printing.html`, `quizzes.html`, `code.html`)

Every typed example, picture and "What it accepts" list is the earlier page's, reworded, no fact changed (carried; sources `help/pages/printing.md`, `help/pages/quizzes.md`, `help/pages/code.md`, `help/pages/code-blocks.md`). Checked again here: the score counts questions right on the first try (`help/pages/quizzes.md` line 88); Swift's download is about 1.3 GB on a Mac and 2.3 GB on a PC (`help/pages/code.md` lines 66 and 70). Removed: "at once", "just as in a terminal", "never breaks the site", "in a second or two", "You don't have to learn any of this", "There is nothing to install or paste".

## Day to day (`pages/day-to-day.html`)

| Claim | Made true by |
|---|---|
| Get Ready for the Start of the Year: what is hidden, what stays, the reasons listed, a backup first, Undo | `help/pages/start-of-year.md`, `help/pages/backups.md`, `help/pages/undo.md` |
| Add Class: next class day, left unpublished | `help/pages/add-next-class.md` |
| Preview shows the pages published for that section | `help/pages/publish-and-deploy.md` |
| Progress is said in words | `shots.json` → `progress` (carried) |
| Publishing marks a page; deploying sends the whole website; both needed | `help/pages/publish-and-deploy.md` |
| Publish Class for a Date; the plan shown first | `help/pages/publish-class-for-date.md` |
| Publish Pages, Hide Pages | `help/pages/publish-pages.md` |
| Deploy lists a published class dated after the next class day; untick | `help/pages/later-classes.md` |
| Published for one section and hidden in another | `help/pages/two-sections.md` |
| Class days by pasting, a file or a Google Sheet | `help/pages/class-dates.md` |
| Re-date Classes moves every numbered class onto the new dates in order; plan first | `help/pages/redate.md` |
| Schedule Deploy; on and awake; one notification; clicking opens the section | `help/pages/schedule-deploy.md` lines 55 to 97 |
| Undo: what can be taken back; a publish taken back does not change a deployed website | `help/pages/undo.md`, `help/pages/publish-and-deploy.md` |
| A backup before each change from the Section or Classes menu | `help/pages/backups.md` |
| Notes stay on the computer; a deploy sends the built website | `help/pages/publish-and-deploy.md`, `help/pages/working-folder.md` |

## Deployment (`pages/deploying.html`)

| Claim | Made true by |
|---|---|
| Chosen once for a course; every section deploys there | `help/pages/destinations.md` |
| Cloudflare Pages is where a new course deploys; free; no limit on visitors | `contracts/app-rules.json` → `cloudflareCaption`; "or on how much students download" carried |
| Token, Account ID in Settings' Deploying pane; first deploy stops and offers Settings | `help/pages/cloudflare.md` (the offer to open Settings carried) |
| Netlify: credits, the four figures, "1 November 2026" | Carried; `help/facts.json` holds 300, 15 and 45 |
| Publishing or hiding uses no credits | `help/pages/netlify.md` line 45 |
| Folder: `sectionN` subfolders; changed files only; removes removed pages; opened from disk it does not look right; Open in Browser shows it | Carried; `help/pages/folder-deploy.md`, `help/pages/open-in-browser.md` |
| A second place as well | `help/pages/destinations.md` line 68, `help/pages/folder-deploy.md` line 69 |
| 25 MB limit; the section is not deployed there; the file is named on the Problems tab | `help/pages/deploy-failed.md` line 98 |
| Netlify's first deploy asks for a last name and connects an account | `help/pages/site-address.md` (carried) |
| Scheduled: once by hand first; Plantoir does not wake the computer; how late it may run, per course; asks no questions; notification; Undo | `help/pages/schedule-deploy.md`, `help/pages/undo.md` |

## Support (`pages/support.html`)

The IT notes (App Store setting, `SUEnableAutomaticChecks`, the team ID, the school-managed PC), the update paragraph and the Windows browser-engine paragraph are the earlier page's, reworded, no fact changed (carried). Checked here: Report a Problem (`help/pages/report.md`); the two curriculum answers (`help/pages/second-curriculum.md`); reference courses (`help/pages/keep-for-reference.md`); the privacy lines on quizzes, tick boxes, GeoGebra, PhET and assistants (the Help pages named above).

Removed from Support because it was not checked and is not needed: "you can clear them and be asked again" (account details), and the problem report's question about including what was typed to the assistant.

## Claims the writer was unsure of

1. **PhET's licence.** Ruling 13 says "its licence (CC BY)". The tree says CC BY-NC 4.0 (`contracts/shared-rules.json`, the credit `sentence`). The page prints the tree's sentence.
2. **Assistants on the site at all.** Written on #804's verdict of 2026-11-13 ("plantoir.app may describe unit planning, the Coverage tab and handouts"). But `help/facts.json` → `assistantOnTheWeb` is still `false` in the tree, so Help's web copy still leaves the assistant pages out. One of the two is behind.
3. **"at no cost"** for GitHub Copilot for verified teachers: Help reports GitHub's pages as saying the programme "includes GitHub Copilot Pro for teachers GitHub has verified"; the words "at no cost" are the writer's, from the verdict's "one a teacher may get free".
4. **The local assistant on a PC.** Help has Windows steps for it; the site says only "On a Mac it needs Apple silicon" and nothing about a PC's needs.
5. **Alt on a PC** for the other preview start page (carried; Help's page gives Option).
6. **"or on how much students download"** (Cloudflare; carried; the contract says only "no limit on visitors").
7. **Netlify's four figures and the date read** (carried; an outside fact that ages).
8. **"The first deploy stops and offers to open Settings"** (Cloudflare, carried).
9. **"Seven such deploys in a month use more than the whole allowance"**: arithmetic on carried figures (7 × 45 = 315).
10. **Folder deploys remove a page you removed; copy only changed files** (carried).
11. **The outline for "about N other Ontario courses", and "You can choose this outline for a ready-made course too"** (carried, reworded from "Turn down the ready-made pages and you get that outline instead").
12. **Clubs: "an empty set of folders, a first meeting page, and a front page with a heading in your own words"** (carried).
13. **The two trials** ("Claude was asked this…", "Claude Code was asked this… found nothing to fix"): past events, carried.
14. **"A reply can take several days"** (Support): the earlier page said "Replies aren't instant"; "several days" is the writer's.
15. **"Can I move a class website to another host later?"**: the answer now says to change where the course deploys; checked only against `help/pages/destinations.md`.
16. **Update behaviour and the menu that holds Check for Updates on Windows** (carried).
17. **The picture alt for `planning-tab`** ("its calendar and lesson cards") is from `help/pages/plan-a-unit.md`'s keywords, not from a picture: confirm at capture.
18. **"Growing Success" sentences** (home, Quizzes): an outside document, carried.
