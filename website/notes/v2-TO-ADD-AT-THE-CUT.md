# plantoir.app for v2.0.0: what one pass at the release cut finishes

**FIRST, before the cut's build: `help/facts.json` → `assistantOnTheWeb` is still `false`.** The site describes assistants (on #804's verdict of 2026-11-13) and names GitHub Copilot as the route that costs a verified teacher nothing, but plantoir.app/help carries no assistant page while the switch is off, so a visitor is sent to Help for steps that are not there. It is the director's to flip, on Russell's ruling, not a writer's. Flipping it to `true` publishes, in both the Mac and the PC pages of the web copy: the whole assistant section of Help (About the assistants, Set up an assistant, GitHub's education benefits, GitHub Copilot, Revise With, Fix With, Plan a unit, Share plans, Handouts, Test authoring, the local assistant, How I Teach where it is an assistant page), every `{{assistant}}` run on an ordinary page, those pages in the contents and in both search indexes; and it turns off the withheld-words check (`help/withheld-on-the-web.json`). Those pages must then pass `python3 help/build_help.py --release-web`.

The owner, 2026-12-24: "the website gets expanded to show more things once more features are written." Each page is a run of sections, each with an `id`; a later feature is a NEW section, list item or carousel slide, and nothing already written counts features or says "everything". Nothing on a page mentions a feature that is not in the tree.

## Where each later feature goes

| Feature | Issue | Page | Place |
|---|---|---|---|
| Music notation | #679, #852 | `pages/index.html` | A carousel slide "Music", FIRST after the present trio (ruling 9): one `<div class="carousel-slide">` and a `hero-music` shot. |
| | | `pages/visualizations.html` | A new section after `#phet`; a "Music" item in `#by-subject`. |
| | | `pages/features.html` | One item in `#what-a-page-carries`. |
| Circuits | #487 | `pages/index.html` | A carousel slide "Technological education", after Music and before Science: a `hero-technological-education` shot. |
| | | `pages/visualizations.html` | A new section after `#phet`; the Science item of `#by-subject` now names only a circuit diagram drawn with `circuitikz`, which is in the tree: add the new feature beside it, and a "Technological education" item. |
| | | `pages/features.html` | One item in `#what-a-page-carries`. |
| #669, #511, #691, #1093 | as numbered | `pages/features.html` | A new `<section>` each, or one item in `#what-a-page-carries`, by what the issue turns out to be. Nothing on the site refers to them now. |
| Tips | #851 | `pages/support.html` | A new section before `#report`, or a link from `#contact`. |
| Help on the site | #840 ruling 12 | `site/help/` | Built by every `build.py` run now; the release cut's build is the first to commit it under `site/`. `--deploy` refuses until Help's stubs, placeholder pictures and Windows words are finished. |
| The carousel's order when all are in | #840 rulings 9 to 11 | `pages/index.html` | The present trio, Music, Technological education, Science, Physics, Mathematics, English, Computer science. |

## Pictures (taken last, #804 and #797)

Every existing picture keeps its place and its alt text. Captions were reworded; a caption says what the picture shows, so read each against its retaken picture. New places, each `awaiting_capture` in `shots.json` and owed on Windows by name in `test_build_data.py` → `WINDOWS_PICTURE_OWED`; `--deploy` refuses while one has no image:

| Shot | Page and place | What it needs |
|---|---|---|
| `hero-science` | Home, carousel slide 2 | A trio in the present hero's form from SCH3U's ready-made course: the note, Plantoir, the class website showing chemistry notation. Both appearances. |
| `hero-physics` | Home, carousel slide 3 | The same form, a physics course (SPH3U or SPH4U): a page with a `phet` block, the simulation open on the website. |
| `hero-mathematics` | Home, carousel slide 4 | The same form, MPM2D or MCV4U: a `geogebra` block, the sketch open. |
| `hero-english` | Home, carousel slide 5 | The same form, ENG2D: a quiz callout, the question checked. |
| `hero-computer-science` | Home, carousel slide 6 | The same form, ICS3U: a Python block marked `run`, run on the website. (ICS3U is never deployed to a public site: README, ruling Q2; use a preview.) |
| `coverage-tab` | Features, `#coverage-tab` | A section's Coverage tab in the app, with its map and the line about pages students cannot see yet. |
| `planning-tab` | Features, `#outside-assistants` | A course's Planning tab with a built unit plan. |
| `phet-projectile` | Visualizations, `#phet` | A projectile-motion simulation open on an SPH3U or SPH4U page (#485). |
| `phet-gas-laws` | Visualizations, `#phet` | A balanced reaction in chemistry notation with a gas-laws simulation, SCH3U (#485). |
| `phet-biology` | Visualizations, `#phet` | One biology simulation, SNC1W or SBI3U (#485). |

Existing pictures whose alt or content will be wrong after the retake and must be read then: `hero` (its middle window is the v1 app); `schedule` (alt says "Schedule Deploy sheet", Windows alt says "Schedule a deploy sheet"); `assistant`; `courses`; `start-of-year`; `reference`. `layout/base.html`'s `og:image:alt` says "on a cream background" (the share card is W-COLOURS').

## Sentences that depend on interface words still being ruled

Read each against the app's final words at the cut. Each is written with the words the tree's Help uses today.

**Published and hidden** (rulings 223.3, 223.12, 223.13 changed these this week):

- Features `#last-year`: "Each copy arrives hidden, and students do not see it until you publish it and deploy."
- Features `#coverage-tab`: "Its map counts hidden pages as well as published ones, so it shows what the course would cover with every page published."
- Day to day `#before-school`: "A course you taught last year still has every page published." and "Get Ready for the Start of the Year hides every class after the first…"
- Day to day `#sunday-evening`: "…left unpublished until you have written it." and "…with the pages that are published for that section."
- Day to day `#publishing`: the whole section, and the command names Publish Class for a Date, Publish Pages, Hide Pages.
- Deployment `#on-a-schedule`: "so every published class goes out."
- Support: "a page you haven't published to a section", "If the page is published and still missing from a preview".
- `build.py` → `PUBLISH_MEANS_MARKING_A_PAGE` names each of these: a reworded sentence is changed there too.

**Undo's wording:**

- Features `#undo`: "The menu item names the action: after you publish pages, it reads Undo Publish Pages." and "Each working folder keeps its own list of actions."
- Features `#undo` and Day to day `#undo`: "Taking a deploy back sets the section's website back to the version before it."
- Day to day `#undo`: "Publishing, hiding, adding a class, a change in Course Settings and a deploy can each be taken back."
- Deployment `#on-a-schedule`: "Undo takes back a scheduled deploy, as it does a deploy made by hand."

**Schedule a Deploy on a PC:**

- Day to day `#scheduled` and Deployment `#on-a-schedule` name the command "Schedule Deploy" and say "a notification says how the deploy went, and clicking it opens that section in Plantoir". Help's Windows steps differ from the Mac's here (`help/pages/schedule-deploy.md`, the `{{windows}}` runs), and the sheet is titled "Schedule a deploy" in the Windows picture's alt. Confirm the command's name and the notification sentence for a PC.
- Deployment `#on-a-schedule`: "If the computer was asleep or switched off, the deploy runs when it is next awake." Ruling 223.16 gives a PC its own words ("the deploy runs the next time the PC is on and you are signed in"), not to be used until a deploy on a switched-off PC has been tried. Read the sentence against the trial's result. Rulings 222.11 and 223.15 title the PC's sheet "Schedule a deploy of ICS3U Section 1".
- Day to day `#before-school`: the paragraph "Nothing changes until you agree, and a backup is made first. Undo, in the Edit menu, takes it all back in one step. The backup is another way back. Nothing reaches students until you deploy." is ruling 223.20's, word for word: do not reword it.
- Deployment `#on-a-schedule`, one sentence owed (ruling 224, page ten, 2026-12-24: "the website's sentence about a computer that “wakes” goes to the website's own writer and reviewer"; Help's sentence is 224.G6). The site now says "the deploy runs when it is next awake" and "Later than that, the deploy does not run", and never "wakes". Write the Deploying page's sentence for a PC only after the trial of a deploy on a switched-off PC (223.16: "None of these words is used until we have tried a deploy on a PC that was switched off and seen it run"), in the words that trial settles.
- `shots.json` → `schedule`: caption "The Schedule Deploy sheet, and the notification after the deploy has run."

**Other words to read at the cut:**

- The version line and both download cards (`site.json`; the cut-release skill's).
- "macOS 15.7.7 or later" (Features, Support; `site.json` → `downloads`).
- `site.json` → `availability`: every key is `windows: true`; the pages still carry their `{{availability:…}}` places, which print nothing.
- Support and Features on assistants, if `help/facts.json` → `assistantOnTheWeb` stays `false` (claim 2 in `v2-words-CLAIMS.md`).

**Carried claims to confirm or drop (words review, 2026-12-24):**

- Support, last year's course: "If your working folder is in iCloud Drive and you use it on two Macs, update Plantoir on both Macs before you keep a course for reference." Nothing in `help/pages/keep-for-reference.md` or `synced-folder.md` says it. Confirm or drop.
- Support "What you need", Windows: "A few gigabytes of free disk space for what Plantoir needs to build websites". Check against the Windows installer's size.
- PhET's licence. The page prints the tree's credit sentence (CC BY-NC 4.0, `contracts/shared-rules.json`); ruling 13 said CC BY; PhET's `/en/licensing/html` says simulations published before 29 March 2026 are CC BY 4.0. Read `phet.colorado.edu/en/licensing` in a browser before the cut; the sentence is the product's, so a change is made in the contract first.
- The captions for `new-course` and `club` now say "sheet", as Help does: read them against the retaken pictures.

**The Help switch's words.** The switch reads "Mac" and "Windows", the words of ruling 12 ("a Mac/Windows switch"), and its name for a screen reader is "Mac or Windows". "PC" still stands in two places, because it is Help's own word for the computer (`{{machine}}` on a Windows page): in the text of every page under `/help/windows/`, and in the link to Help on Home and Support ("for a Mac and for a PC"), beside the site's "a Windows PC".

