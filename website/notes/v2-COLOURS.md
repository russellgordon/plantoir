# plantoir.app for v2.0.0: the colours (#840)

Written by W-COLOURS, 2026-12-24, on `website/v2-colours`. Colour values only:
no page, no layout, no words. Rulings are quoted from the comments on #840, all
dated 2026-11-13.

## 1. The rulings, the values, where each lands

### 1.1 A lighter light mode

> "It's a lot of beige and brown now. Let's go with a light mode background much closer to white with dark green text for titles (higher contrast) and an appropriate matching dark mode scheme."

The proposal that comment refers to is the private page "Plantoir Site Colours".
In its words: "The site's stylesheet names eight colours. The proposal keeps the
names and changes the values, so nothing else in the stylesheet has to move."
and "Near white, not pure white. The page is `#FCFDFB`, white with a trace of
green, so cards in pure white still lift off it and the screenshots' own white
windows keep an edge." and "Neutrals lean green, not brown. Body text, quiet
text, rules and bands are greys with a slight green bias, so nothing on the page
is beige." and "Screenshots are unaffected. They are pictures of the app; only
the page around them changes. Their drop shadows move from brown to neutral."

### 1.2 Light adopted, dark kept

> "Keep the prior dark mode colors for Plantoir's website, and adopt the proposed changes for the light mode."

The ruling comment gives the light values, copied here letter for letter, and
adds: "The light-mode screenshot shadows move from brown to a neutral dark (the
`--shadow` and `--shot-shadow-*` values, same strengths)."

Lands in `website/assets/style.css`, the `:root` block:

| Token | Was | Now |
|---|---|---|
| `--paper` | `#F7EEDA` | `#FCFDFB` |
| `--paper-deep` | `#F0E3C9` | `#F1F5EF` |
| `--card` | `#FCF8EE` | `#FFFFFF` |
| `--rule` | `#DFD4B8` | `#D9E2D6` |
| `--ink` | `#2B2A24` | `#1E2721` |
| `--ink-soft` | `#6E6858` | `#566259` |
| `--green` | `#3E8C26` | `#1F7A3A` |
| `--green-deep` | `#2D6620` | `#0F4A27` |
| `--shadow` | `rgba(43, 42, 36, .06)` and `.08` | `rgba(0, 0, 0, .06)` and `.08` |
| `--shot-shadow-near` | `rgba(43, 42, 36, .10)` | `rgba(0, 0, 0, .10)` |
| `--shot-shadow-far` | `rgba(43, 42, 36, .12)` | `rgba(0, 0, 0, .12)` |

### 1.3 Final on dark mode: Fern

> "Today's dark-mode green read as "too neon". Of three calmer shades in the same yellow-green hue he chose **Fern**" … "Every other dark value stays as the site has it today."

Lands in `website/assets/style.css`, the dark `:root` block. Only these two
lines change; the other six tokens and the three dark shadows are untouched.

| Token | Was | Now |
|---|---|---|
| `--green-deep` (titles and links) | `#86CC66` | `#7FB069` |
| `--green` (accent, hover, focus) | `#A3DD87` | `#9CC788` |

### 1.4 The share card matches

> "We'll also need to update the color scheme for the social media share cards for a site to match the new color scheme."

The comment goes on: "plantoir.app's share card (the `og:image` and its twins)
is redrawn in the new light colours and Helvetica, and every page's card tags
are checked." The cards Plantoir makes for class websites are "its own issue"
and are not touched here.

Lands in `scripts/brand_images.py`, the palette at the top (it draws the card,
and the Bluesky banner from the same constants):

| Constant | Was | Now |
|---|---|---|
| `PAPER` | `#F7EEDA` | `#FCFDFB` |
| `INK_SOFT` | `#6E6858` | `#566259` |
| `GREEN` | `#3E8C26` | `#1F7A3A` |
| `GREEN_DEEP` | `#2D6620` | `#0F4A27` |

No picture is committed. The card was drawn into a scratch folder and looked
at; `brand/social-card.png` and `site/social-card.png` are redrawn at the
release cut (`python scripts/brand_images.py --install-card`, the cut-release
skill's step), where a changed card is shown to the owner first.

## 2. Contrast (WCAG 2, AA: 4.5 to 1 for text, 3 to 1 for a focus ring)

Computed with the standard relative-luminance formula. Every pair the
stylesheet uses passes.

| Text | Light: page / band / card | Dark: page / band / card |
|---|---|---|
| Body text (`--ink`) | 15.05 / 13.93 / 15.36 | 14.08 / 12.98 / 13.00 |
| Muted text (`--ink-soft`) | 6.26 / 5.79 / 6.39 | 6.68 / 6.16 / 6.17 |
| Titles and links (`--green-deep`) | 10.14 / 9.39 / 10.35 | 6.88 / 6.35 / 6.36 |
| Link under the pointer, focus ring (`--green`) | 5.27 / 4.88 / 5.38 | 9.06 / 8.35 / 8.37 |

Buttons: the site has no filled button. Its controls are the download boxes
(`.dl`: the platform name in `--green-deep` on `--card`, 10.35 light and 6.36
dark; the line under it in `--ink-soft` on `--card`, 6.39 and 6.17), the Copy
button on a code block (`--green-deep` on `--paper`, 10.14 and 6.88) and the
skip link (`--green-deep` on `--card`, 10.35 and 6.36).

The numbers agree with the ones the ruling gives ("Title contrast on the page
goes from 6.0 to 10.1 to 1"; "contrast on the page 6.9 to 1").

## 3. Open values (chosen here; say if another is wanted)

1. **The neutral dark of the light-mode shadows.** The ruling says "a neutral
   dark … same strengths" and the proposal gives no number. Black at the old
   strengths is used. In-app Help's light `--shadow` (`help/assets/tokens.css`)
   is black too, at .05 and .07; the site keeps .06 and .08 because the ruling
   says "same strengths".
2. **The icon tile on the share card** stays the app icon's own cream ramp
   (`TILE_TOP`, `TILE_BOTTOM`, `ICON_TOP`, `ICON_BOTTOM`, `GLYPH`): it is the
   app's icon, not the site's palette. On the near-white card it is the one
   beige thing left.

## 4. Left for others (not colour values in the two files)

- `website/layout/base.html`, the light `theme-color` line still says `#F7EEDA`
  (the browser's bar on a phone); it should become `#FCFDFB`. The dark line
  (`#1C1A15`) is right. Same file: the card's alt text says "on a cream
  background".
- Type, ruled in the same comment (`"Helvetica Neue", Helvetica, Arial,
  sans-serif` for the site; the card "in the new light colours and Helvetica"):
  the stylesheet's `font-family` and the card's Poppins are unchanged here.
- The words on the card and the banner (`TAGLINE_CARD`, and `TAGLINE_BANNER`,
  which still carries the replaced headline).
- `RELEASING.md`, "Brand images", still names the old two greens by value.
- `help/assets/tokens.css` says the site "moves onto it with #840's P6": the
  site's stylesheet now holds the same values but is still its own copy.
- `.dl-pending` (opacity .72) is not used by any page now. If it comes back,
  its muted text is 3.4 to 1 in light mode, under 4.5.
- `site/` (the built copy) is not rebuilt in this branch: on the tree it
  already differs from a fresh build for other reasons.

## 5. Checked

- `python3 website/build.py --check`: 9 pages check out.
- `website/test_build_data.py`, `test_mirror.py`, `test_netlify_deploy_headers.py`,
  `test_shot_shadows.py`, `test_windows_feed.py`, `test_netlify_token.py`: pass.
- `website/test_update_feed.py`: its feed class does not start in a fresh
  worktree (`mac-app/Vendor/Sparkle/bin/generate_appcast` is fetched, not
  committed); nothing to do with colour.

## 6. Done by the reviewer, 2026-12-24

- `website/layout/base.html`: the light `theme-color` is `#FCFDFB`; the card's
  alt text says "on a near-white background".
- `RELEASING.md` ("Brand images") and the palette comment in
  `scripts/brand_images.py` name the new two greens, and say the mark and its
  tile keep the app icon's own colours.
