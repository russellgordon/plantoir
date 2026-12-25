# plantoir.app for v2.0.0: the overhaul plan (words and structure)

Writer W-WORDS, branch `website/v2-words`, started 2026-12-24 18:43. Colour values are W-COLOURS' (`website/notes/v2-COLOURS.md`); this file covers the words, the structure, the hero carousel and the Help switch. Every ruling below is one of the thirteen comments on issue #840, quoted as written there, with what is done about it and in which file.

Two later instructions shape all of it:

- The owner, 2026-12-24: "the website gets expanded to show more things once more features are written. Only write it now if that makes sense before all features actually exist." So each page is built to take a later feature as a NEW section, card or list item, and no sentence counts features or says "everything". Places and dependent sentences are listed in `v2-TO-ADD-AT-THE-CUT.md`.
- Issue #804's verdict (Russell, 2026-11-13 evening): "GitHub Copilot is GOOD ENOUGH … plantoir.app may describe unit planning, the Coverage tab and handouts, saying plainly that they need an outside assistant and that Copilot is one a teacher may get free." So the site describes them, in one optional section, with the free route named first.

## 1. Tone

> "I actually kind of dislike the current tone of the marketing website. Let's state what's possible without the marketing bravado / cutesy tone. Just the facts. Teachers can see through the marketing-speak anyway."
> No bravado, no cuteness, no slogans, no exclamation marks, no "effortless", "powerful", "seamless", "simply", "in seconds", no promises about how it will feel. … Every existing page is in scope.

Done: all nine pages in `website/pages/` rewritten from nothing, not edited; the captions in `website/shots.json` that were cute ("Set it on Sunday. Hear how it went on Monday.") reworded; `site.json`'s tagline reworded. The scene-setting pages lose their scenes: "Why it exists", "Sunday evening", "Friday", "at 7:40 in the morning" are gone. Each claim is listed with its source in `v2-words-CLAIMS.md`.

## 2. Addresses

> "Current URLs on the marketing website should redirect if necessary or continue to work."

Done: no page moves. All nine files keep their names; `site.json`'s `redirects` and `shortcuts` are untouched (`/publishing/`, `/interactive/`, `/math`). Every `id` another page, the app or Help links to is kept on the page that had it: see "Anchors kept" below. Nothing under `updates/`, `mirror` or the download names is touched (not this piece's).

## 3, 4, 6. Colours (the proposal, the light-mode ruling, the final dark-mode green)

> "It's a lot of beige and brown now. Let's go with a light mode background much closer to white with dark green text for titles (higher contrast) and an appropriate matching dark mode scheme."
> "Keep the prior dark mode colors for Plantoir's website, and adopt the proposed changes for the light mode."
> Final on dark mode … he chose **Fern**: `--green-deep: #7FB069`, `--green: #9CC788`.

Not this piece's: W-COLOURS changes the values. Here: no colour value is added or changed. The carousel's CSS (one marked block at the end of `assets/style.css`) uses only the existing tokens.

Type, from comment 4: "Helvetica or the closest thing to it, `"Helvetica Neue", Helvetica, Arial, sans-serif`". Left to W-COLOURS with the palette, since it is a value in the same rules; named in the hand-back so it is not lost between the two pieces.

## 5. Share cards

> "We'll also need to update the color scheme for the social media share cards for a site to match the new color scheme."

Not this piece's (W-COLOURS). One word change that belongs to it is noted for it: `layout/base.html`'s `og:image:alt` says "on a cream background", which stops being true when the card is redrawn.

## 7. The outline: four rulings

> **Nine pages:** keep all nine at their present addresses, each rewritten in place. No merges, no redirects needed.

Done: nine pages, same files, same order in the menu.

> **Headline:** replace "Plan the plot. Plant your notes. Grow a class website." with a plain line.

Done, with ruling 8's words: `site.json` → `headline`.

> **The shape of a course** … "This doesn't belong on the marketing website."

Done: no page describes shared pages, section pages or how a unit and a day are named. Where two sections matter (Day to day), the page says only that a page can be published for one section and hidden in another.

> **"A plantoir is a dibber":** keep the paragraph, reworded plainly.

Done: `pages/index.html`, "The name".

> #804 (unit planning and Coverage on the site) lands in this rewrite once Copilot is verified, so those pages are written once.

Done, on the verdict quoted above: `pages/features.html`, sections `#coverage-tab` and `#outside-assistants` (which keeps the old id `#bring-your-own` as well).

## 8. Headline

> "Class websites from your course notes, for Mac and Windows."

Done, letter for letter: `site.json` → `headline`; it is the `<p class="headline">` of `pages/index.html`.

## 9, 10, 11. The hero carousel

> "It should be a carousel, allowing the user to flip through the current combined three image hero image, but with a hero image trio for each subject area: starting with music, then technological education, then science, then math, then English, finally computer science. Those hero images should show off the interactive features. Music notation for music, circuits for technological education (computer technology) chemistry notation for science, geography for math, quizzes for English, and runnable Python code blocks for computer science."
> "Yes, I meant GeoGebra for math"
> the hero carousel gains a **Physics** trio whose example is a **PhET simulation** … The list of trios is now: the present trio, Music, Tech ed (circuits), Science (chemistry notation), **Physics (a PhET simulation)**, Math (GeoGebra), English (quizzes), Computer Science (runnable Python).
> The carousel works without scripts turned on (the first trio shows), by keyboard and for a screen reader, does not move by itself unless he asks for that, and keeps the page's weight reasonable (later trios load when asked for).

Done in `pages/index.html` (markup), `assets/carousel.js` (behaviour), `assets/style.css` (one marked block at the end), `shots.json` (five new shots, `awaiting_capture`).

- Order in the page: the present trio, Science, Physics, Mathematics, English, Computer science. **Music and Technological education are left out for now**, because music notation (#679, #852) and circuits (#487) are not in the tree; their two places, first and second after the present trio, are in `v2-TO-ADD-AT-THE-CUT.md`. Adding one is one `<div class="carousel-slide">` and one entry in `shots.json`; nothing else changes.
- Without scripts: the first trio shows and the others are not shown; no control is shown that could not work.
- Keyboard: Previous and Next are real buttons; Left and Right arrow keys work while the keyboard is inside the carousel. Nothing is hidden from a keyboard that a mouse can reach.
- Screen reader: the carousel is a labelled group; each trio is a labelled group ("Science: chemistry notation"); the trio's name and position ("Science, 2 of 6") are announced politely when it changes.
- It never moves by itself. There is no timer in it, so there is nothing for a visitor to stop.
- Reduced motion: the change from one trio to the next is not animated at all, for anybody.
- Weight: every later trio's pictures are `loading="lazy"` inside a trio that is not displayed, so a browser fetches them only when the trio is shown.
- A trio whose pictures are not taken yet is not built into the page, and the script drops the empty trio. Until the pictures are taken the carousel therefore has ONE trio and shows no controls: the page looks as it does today.

## 12. The Mac and Windows switch for Help on the site

> plantoir.app/help gets a **Mac/Windows switch in v2.0.0**, so Windows teachers see their own steps on the website too.

See "The Help switch" at the end of this file for what was built and what is left.

## 13. #485 folded in

> **A short guide by subject** on the interactive page: which feature to reach for in maths (graphs, GeoGebra, diagrams), coding (runnable Python) and science (PhET simulations, chemistry notation, circuit diagrams). It replaces the three maths-only cards.
> **Science examples beyond the hero**, taken from real built sites like the other pictures.
> **PhET's credit line**: its licence (CC BY) requires attribution, so the page's privacy and credits section names PhET, beside the credits already there.
> The page stays in the plain voice this issue sets: it states what the features are and does not "show off".

Done in `pages/visualizations.html` (the interactive page): `#by-subject` (the guide), `#phet` (a new section, with three picture places for the science examples), `#credits` (GeoGebra and PhET).

## Also read

- #486 (Russell, 2026-10-08): "For every feature the page shows the exact text a teacher types in Obsidian, the fence as written, next to what the student gets", "Say, and show, that Claude and Codex already know how", "Real instructions and worked examples, not a gallery of screenshots." Kept: every "What you type / What students get / What it accepts" block stays on Visualizations, Printing, Quizzes and Code, and each page's `#ask` section stays, reworded plainly and naming GitHub Copilot with the other two.
- Left out because it is not in the tree: music (#679, #852), #487, #669, #511, #691, #1093. Nothing about symbolic links. No release notes, update feed, signed file or deploy.

## Anchors kept

`features/`: `#ready-made`, `#two-curricula`, `#last-year`, `#bring-your-own`, `#what-a-page-carries`, `#clubs`. `visualizations/`: `#printing`, `#code`, `#diagrams-and-graphs` (the `/math` shortcut), `#tikz`, `#graphs`, `#geogebra`, `#geogebra-file`, `#geogebra-commands`, `#geogebra-material`, `#ask`. `printing/`: `#handouts`, `#settings`, `#ask`. `quizzes/`: `#as-learning`, `#two-ways`, `#mathematics`, `#chemistry`, `#english`, `#computer-science`, `#what-it-accepts`, `#ask`. `code/`: `#python`, `#swift`, `#quizzes`, `#ask`. `day-to-day/`: `#before-school`, `#sunday-evening`. `deploying/`: `#on-a-schedule`. `support/`: `#last-year`, `#page-could-not-be-read`, `#second-curriculum`, `#what-you-need`, `#updates`, `#school-managed-mac`.

## The Help switch (ruling 12): what was built

**Two sets of pages, and a link between them.** `help/build_help.py --web` now writes the Mac's pages where they were (`/help/<id>.html`, addresses the apps open) and the PC's pages in `/help/windows/<id>.html`. A PC page is rendered by the renderer the Windows app's Help uses, so it has Windows' menus, control names, keys, "PC" and Windows' own pictures on the whole page, not only inside a `{{windows}}` run. Each page's top bar has the two words Mac and Windows (the ruling's words; the pages' own text says PC, Help's word for the computer): the one being read is marked, the other is a link to the same page for the other computer. Files: `help/helpbook/webswitch.py` (new), `help/helpbook/render.py`, `help/helpbook/web.py`, `help/build_help.py`, `help/assets/help.css`, `help/interface-words.json`, tests `help/tests/test_web_switch.py`; documented in `help/README.md`.

**Why not one page that swaps its runs** (the first answer on #886): a page's words outside its runs differ by platform too (a menu path, a control's label, a shortcut), and so can its step numbers. One set with swapped runs would show a PC reader the Mac's menus around the PC's steps.

**Help is now part of the site.** `website/build.py` asks for the web copy at every build and puts it in `site/help/` (`help_problems`); `--deploy` asks for the release form, which refuses a stub, a placeholder picture and whatever Windows' form of a page still owes. Home and Support link to `/help/`.

**Changed on purpose, for the reviewer:** `--release-web` used to pass with names that had no Windows words ("a gap here is no reason to stop the website"). It now refuses them, because the website shows the PC pages and such a name would go live empty. `--web` still counts them and goes on. Two tests were changed to say so (`help/tests/test_windows_form.py`, `help/tests/test_web_search.py`).

**Not built, because each is the owner's to rule:**

1. Whether a visitor on a PC who opens a Mac page (the Windows app's own Help links go to `/help/<id>.html`) is taken to the PC page without asking. Today the page shows the Mac's steps with the Windows link in its top bar.
2. Whether the site remembers the choice.
3. (Settled after review: the switch reads "Mac" and "Windows", the ruling's words, and is named "Mac or Windows" for a screen reader.)

**Set aside:** a page that only Windows has, and that the outline keeps off the web, is in neither set (none exists today).

**Left for the release cut:** `site/` was not rebuilt or committed here; the first build at the cut adds `site/help/` (about 190 pages, 2.4 MB today) to the committed site.
