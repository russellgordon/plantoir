#!/usr/bin/env python3
"""
A scheme's links and folder names can be read (GitHub #1195, ruling 238.1
and 238.2), and so can the page you are on, the link you point at and the
small grey words (rulings 239.2 and 239.3). On a dark page the footer's words
and the dates in a list of pages are as strong as Quartz draws them (255.2).

In every look (a scheme in light or in dark), the colour that links, folder
names, buttons and plots wear stands out from the page by at least 4.5 to 1
(WCAG 2.2, 1.4.3), and a look that already did is unchanged. Measured on what
the build READS (build_site.load_colour_schemes), so a site, not only the
arithmetic, is what is held to the rule. The sharing card's half is in
test_grove_colours.py, which runs where Pillow is.

The arithmetic here is written out again on purpose: a test that borrowed
scheme_colours.contrast would agree with any mistake in it.

    python3 scripts/test_scheme_colours.py
"""
import contextlib
import copy
import io
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import build_site  # noqa: E402

SCHEMES_FILE = HERE.parent / "support" / "colour_schemes.json"
LEAST = 4.5
# A colour that was moved stops at the first step that reads: 4.55 at most in
# the shipped schemes.
NOT_FAR_PAST = 4.6
MODES = ("lightMode", "darkMode")

# The five looks the owner was shown: the ratio before, and after.
SHOWN_TO_THE_OWNER = [
    ("mlb-new-york-yankees", "darkMode", 1.1, 5.5),
    ("mlb-pittsburgh-pirates", "darkMode", 1.1, 10.6),
    ("mlb-arizona-diamondbacks", "darkMode", 1.2, 4.5),
    ("mlb-toronto-blue-jays", "lightMode", 2.4, 4.5),
    ("solar-dawn", "lightMode", 2.1, 4.5),
]


def channels(colour):
    return [int(colour[1:3], 16), int(colour[3:5], 16), int(colour[5:7], 16)]


def luminance(colour):
    """WCAG 2.2's relative luminance."""
    linear = []
    for value in channels(colour):
        share = value / 255
        linear.append(share / 12.92 if share <= 0.04045 else ((share + 0.055) / 1.055) ** 2.4)
    return 0.2126 * linear[0] + 0.7152 * linear[1] + 0.0722 * linear[2]


def ratio(one, two):
    lighter, darker = sorted((luminance(one), luminance(two)), reverse=True)
    return (lighter + 0.05) / (darker + 0.05)


def is_grey(colour):
    return max(channels(colour)) - min(channels(colour)) < 8


def as_written():
    return json.loads(SCHEMES_FILE.read_text(encoding="utf-8"))


def looks():
    """(id, listed, mode, colours in the file, colours the build uses)."""
    result = []
    built = build_site.load_colour_schemes()
    for scheme in as_written():
        used = build_site.find_scheme_by_id(built, scheme["id"])
        for mode in MODES:
            result.append((scheme["id"], scheme.get("listed", True), mode,
                           scheme["colors"][mode], used["colors"][mode]))
    return result


class EveryLook(unittest.TestCase):

    def test_the_arithmetic_is_wcags(self):
        self.assertAlmostEqual(ratio("#000000", "#ffffff"), 21.0, places=6)
        self.assertAlmostEqual(ratio("#777777", "#ffffff"), 4.478, places=3)
        self.assertAlmostEqual(ratio("#767676", "#ffffff"), 4.542, places=3)

    def test_the_colour_can_be_read_on_the_page(self):
        too_faint = []
        for scheme_id, listed, mode, _, used in looks():
            strength = ratio(used["secondary"], used["light"])
            if strength < LEAST:
                too_faint.append(f"{scheme_id} {mode} {strength:.2f}{'' if listed else ' (unlisted)'}")
        self.assertEqual(too_faint, [], f"{len(too_faint)} looks are too faint")

    def test_24_of_the_86_looks_change(self):
        """A count, so that a changed rule or threshold is noticed; a new
        scheme that needs mending changes it, and that is all it means."""
        changed = 0
        total = 0
        for _, listed, _, written, used in looks():
            if listed:
                total += 1
                changed += written != used
        self.assertEqual((changed, total), (24, 86))

    def test_a_look_that_could_be_read_is_unchanged(self):
        for scheme_id, _, mode, written, used in looks():
            if ratio(written["secondary"], written["light"]) >= LEAST:
                self.assertEqual(json.dumps(used), json.dumps(written), f"{scheme_id} {mode}")

    def test_nothing_but_that_colour_changes(self):
        for scheme_id, _, mode, written, used in looks():
            self.assertEqual(list(used), list(written), f"{scheme_id} {mode}")
            for key in written:
                if key != "secondary":
                    self.assertEqual(used[key], written[key], f"{scheme_id} {mode} {key}")

    def test_the_five_looks_the_owner_was_shown(self):
        for scheme_id, mode, before, after in SHOWN_TO_THE_OWNER:
            for look_id, _, look_mode, written, used in looks():
                if (look_id, look_mode) == (scheme_id, mode):
                    self.assertEqual(round(ratio(written["secondary"], written["light"]), 1), before, scheme_id)
                    self.assertEqual(round(ratio(used["secondary"], used["light"]), 1), after, scheme_id)

    def test_only_as_far_as_it_needs(self):
        for scheme_id, _, mode, written, used in looks():
            if used["secondary"] in (written["secondary"], written["tertiary"]):
                continue
            strength = ratio(used["secondary"], used["light"])
            self.assertLess(strength, NOT_FAR_PAST, f"{scheme_id} {mode}")

    def test_only_black_or_grey_takes_the_other_colour(self):
        took_the_other = 0
        for scheme_id, listed, mode, written, used in looks():
            if used["secondary"] == written["secondary"]:
                continue
            if not is_grey(written["secondary"]):
                self.assertNotEqual(used["secondary"], written["tertiary"], f"{scheme_id} {mode}")
                continue
            took_the_other += listed
            self.assertFalse(is_grey(used["secondary"]), f"{scheme_id} {mode} is still grey")
            if ratio(written["tertiary"], written["light"]) >= LEAST:
                self.assertEqual(used["secondary"], written["tertiary"], f"{scheme_id} {mode}")
        self.assertEqual(took_the_other, 9)


class WhatTheSiteIsGiven(unittest.TestCase):

    CONFIG = "theme: {\n  typography: {},\n      colors: {\n        lightMode: {},\n        darkMode: {},\n      },\n}\n"

    def applied(self, path, scheme_id):
        scheme = build_site.find_scheme_by_id(build_site.load_colour_schemes(), scheme_id)
        with contextlib.redirect_stdout(io.StringIO()):
            build_site.apply_color_scheme_to_quartz_config(path, scheme["colors"])
        return path.read_text(encoding="utf-8")

    def test_the_sites_settings_hold_the_readable_colour_and_a_second_build_the_same(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "quartz.config.ts"
            path.write_text(self.CONFIG, encoding="utf-8")
            first = self.applied(path, "mlb-pittsburgh-pirates")
            light, dark = re.findall(r'secondary: "([^"]+)"', first)
            self.assertGreaterEqual(ratio(light, "#FFFFFF"), LEAST)
            self.assertEqual(dark, "#FDB827")
            # Words, not spaces: every build indents the block a little more.
            self.assertEqual(self.applied(path, "mlb-pittsburgh-pirates").split(), first.split())

    def test_the_coverage_tab_wears_the_same_colours(self):
        for scheme_id in ("mlb-new-york-yankees", "solar-dawn", "quartz-standard"):
            expected = build_site.find_scheme_by_id(build_site.load_colour_schemes(), scheme_id)["colors"]
            config = {"color_schemes": {"section1": scheme_id}}
            self.assertEqual(build_site.coverage_tab_scheme_colours(config, 1), expected)


def site_colours(scheme_id, mode):
    """The colours a site's stylesheet gives one look, read out of what the
    build writes: the scheme's own by name, and the four made from them."""
    colours = build_site.find_scheme_by_id(build_site.load_colour_schemes(), scheme_id)["colors"]
    sheet = build_site.word_colour_stylesheet(colours)
    root = ":root {" if mode == "lightMode" else ':root[saved-theme="dark"] {'
    block = sheet.split(root, 1)[1].split("}", 1)[0]
    found = dict(re.findall(r"(--pl-[a-z-]+): ([^;]+);", block))
    return colours[mode], found


def rule_of(sheet, selector):
    """The declarations of the one rule whose selector list holds `selector`."""
    found = []
    for selectors, body in re.findall(r"([^{}]+)\{([^{}]*)\}", re.sub(r"/\*.*?\*/", "", sheet, flags=re.DOTALL)):
        names = []
        for name in selectors.split(","):
            names.append(" ".join(name.split()))
        if selector in names:
            found.append(" ".join(body.split()))
    return found


def a_stylesheet():
    return build_site.word_colour_stylesheet(
        build_site.find_scheme_by_id(build_site.load_colour_schemes(), "quartz-standard")["colors"])


class ThePageYouAreOn(unittest.TestCase):
    """Ruling 239.2 (#1195): a band behind the current page's name in the list
    at the side, the name readable on the band, and the link pointed at
    readable on the page."""

    BAND = 0.10

    def test_in_every_look_the_name_reads_on_its_band_and_the_link_on_the_page(self):
        too_faint = []
        for scheme_id, _, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            here = ratio(made["--pl-current-page"], made["--pl-current-page-band"])
            pointed = ratio(made["--pl-pointed-at"], scheme["light"])
            if here < LEAST or pointed < LEAST:
                too_faint.append(f"{scheme_id} {mode} {here:.2f} {pointed:.2f}")
        self.assertEqual(too_faint, [])

    def test_the_band_is_a_tenth_of_the_words_colour_and_can_be_seen(self):
        for scheme_id, _, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            band = channels(made["--pl-current-page-band"])
            for value, dark, light in zip(band, channels(scheme["dark"]), channels(scheme["light"])):
                self.assertLessEqual(abs(value - (dark * self.BAND + light * (1 - self.BAND))), 0.51)
            strength = ratio(made["--pl-current-page-band"], scheme["light"])
            self.assertTrue(1.18 < strength < 1.30, f"{scheme_id} {mode} {strength:.2f}")

    def test_only_as_far_as_it_needs_and_how_many_change(self):
        names = links = 0
        for scheme_id, listed, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            for role, ground in (("--pl-current-page", made["--pl-current-page-band"]),
                                 ("--pl-pointed-at", scheme["light"])):
                if ratio(scheme["tertiary"], ground) >= LEAST:
                    self.assertEqual(made[role], scheme["tertiary"], f"{scheme_id} {mode} {role}")
                else:
                    self.assertLess(ratio(made[role], ground), NOT_FAR_PAST, f"{scheme_id} {mode} {role}")
            if listed:
                names += made["--pl-current-page"] != scheme["tertiary"]
                links += made["--pl-pointed-at"] != scheme["tertiary"]
        # The page the owner answered: 30 looks, and six more on the band.
        self.assertEqual((names, links), (36, 30))

    def test_the_rules_wear_them(self):
        sheet = a_stylesheet()
        pointed = "color: var(--pl-pointed-at) !important;"
        self.assertEqual(rule_of(sheet, "a:hover"), [pointed])
        self.assertEqual(rule_of(sheet, "a:focus-visible"), [pointed])
        # A page's name is drawn at 0.75 in the list at the side, and a heading
        # at 0.35 in the page's contents: pointed at, at full strength, or the
        # colour would not read.
        for place in (".explorer .explorer-content ul li > a", ".toc .toc-content ul > li > a"):
            for state in (":hover", ":focus-visible"):
                self.assertEqual(rule_of(sheet, place + state), ["opacity: 1;"])
        here = ".explorer .explorer-content ul li > a.active"
        body = rule_of(sheet, here)[-1]
        self.assertIn("background-color: var(--pl-current-page-band);", body)
        for state in ("", ":hover", ":focus-visible"):
            self.assertIn("color: var(--pl-current-page) !important;", " ".join(rule_of(sheet, here + state)))


class TheSmallGreyWords(unittest.TestCase):
    """Ruling 239.3 (#1195): a grey of its own for words; lines keep `gray`."""

    def test_in_every_look_they_read_and_are_quieter_than_the_page(self):
        changed = 0
        for scheme_id, listed, mode, _, used in looks():
            scheme, made = site_colours(scheme_id, mode)
            strength = ratio(made["--pl-grey-words"], scheme["light"])
            self.assertGreaterEqual(strength, LEAST, f"{scheme_id} {mode}")
            self.assertLess(strength, NOT_FAR_PAST, f"{scheme_id} {mode}")
            self.assertGreater(ratio(scheme["darkgray"], scheme["light"]), strength + 1, f"{scheme_id} {mode}")
            # `gray` itself, which lines wear, is as the scheme has it.
            changed += listed and made["--pl-grey-words"] != used["gray"]
        self.assertEqual(changed, 86)

    def test_the_date_line_and_every_small_grey_word_of_ours_wear_it(self):
        self.assertEqual(rule_of(a_stylesheet(), ".content-meta"), ["color: var(--pl-grey-words);"])
        styles = HERE.parent / "support" / "quartz" / "components" / "styles"
        worn = {}
        for path in sorted(styles.glob("*.scss")):
            text = path.read_text(encoding="utf-8")
            self.assertEqual(re.findall(r"(?m)^\s*color: var\(--gray\)", text), [], path.name)
            count = len(re.findall(r"(?m)^\s*color: var\(--pl-grey-words\);", text))
            if count:
                worn[path.name] = count
        self.assertEqual(worn, {"circuits.scss": 2, "figures.scss": 1, "geogebra.scss": 3, "music.scss": 1, "phet.scss": 2,
                                "print.scss": 2})

    def test_on_paper_a_figures_words_read_on_white(self):
        text = (HERE.parent / "support/quartz/components/styles/figures.scss").read_text(encoding="utf-8")
        paper = text.split("@media print", 1)[1]
        self.assertGreaterEqual(ratio(re.search(r"--pl-grey-words: (#[0-9a-f]{6});", paper).group(1), "#ffffff"), LEAST)


def over(colour, share, ground):
    """`share` of `colour` drawn over `ground`: what is seen."""
    seen = []
    for top, under in zip(channels(colour), channels(ground)):
        seen.append(round(top * share + under * (1 - share)))
    return "#%02x%02x%02x" % tuple(seen)


def pill(scheme, under):
    """What a tag sits on: the scheme's `highlight`, an rgba(), over `under`."""
    red, green, blue, share = re.findall(r"[\d.]+", scheme["highlight"])
    return over("#%02x%02x%02x" % (int(red), int(green), int(blue)), float(share), scheme[under])


class WordsThatWereFaded(unittest.TestCase):
    """Dates in lists of pages, the page's contents and the footer were drawn
    faded, by opacity: under 4.5 however good the colour (#1195)."""

    def test_the_footers_link_in_every_look(self):
        changed = 0
        for scheme_id, listed, mode, _, used in looks():
            scheme, made = site_colours(scheme_id, mode)
            name = f"{scheme_id} {mode}"
            strength = ratio(made["--pl-footer-link"], scheme["light"])
            self.assertGreaterEqual(strength, LEAST, name)
            # As faint as Quartz drew it where that reads; no stronger than it
            # needs to be where it did not.
            faded = over(used["secondary"], 0.7, scheme["light"])
            if ratio(faded, scheme["light"]) >= LEAST:
                self.assertEqual(made["--pl-footer-link"], faded, name)
            else:
                changed += listed
                self.assertLess(strength, NOT_FAR_PAST, name)
        self.assertEqual(changed, 53)

    def test_on_a_dark_page_the_footer_and_the_list_dates_are_as_strong_as_quartz_draws_them(self):
        """Ruling 255.2: the grey for small words made them fainter there."""
        weakest = {}
        for scheme_id, _, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            for role, opacity, least in (("--pl-footer-words", 0.7, 6.4), ("--pl-list-dates", 0.6, 5.0)):
                name = f"{scheme_id} {mode} {role}"
                if mode == "lightMode":
                    self.assertEqual(made[role], made["--pl-grey-words"], name)
                    continue
                strength = ratio(made[role], scheme["light"])
                self.assertGreaterEqual(strength, least, name)
                self.assertEqual(made[role], over(scheme["darkgray"], opacity, scheme["light"]), name)
                weakest[role] = min(weakest.get(role, (99, "")), (round(strength, 2), scheme_id))
        print("on a dark page, the weakest look:", weakest)

    def test_the_rules_wear_them_and_nothing_fades_them(self):
        # The grey itself is walked, look by look, in TheSmallGreyWords.
        sheet = a_stylesheet()
        for words, role in (("li.section-li > .section > .meta", "--pl-list-dates"),
                            (".toc .toc-content ul > li > a:not(.in-view)", "--pl-grey-words"),
                            ("footer", "--pl-footer-words")):
            self.assertEqual(rule_of(sheet, words), [f"opacity: 1; color: var({role});"])
        for words in ("footer p", "footer ul", "footer ol", "footer li"):
            self.assertEqual(rule_of(sheet, words), ["color: var(--pl-footer-words);"])
        self.assertEqual(rule_of(sheet, "footer a"), ["color: var(--pl-footer-link);"])
        # A picture in the footer looks as it did.
        self.assertEqual(rule_of(sheet, "footer img"), ["opacity: 0.7;"])


class TheHeadingInView(unittest.TestCase):
    """Every heading of the page's contents has the same weight, so only
    strength tells the one in view from the others (#1195)."""

    LEAST_APART = 2.0

    def test_in_every_look_it_stands_apart_from_a_heading_at_rest(self):
        found = rule_of(a_stylesheet(), ".toc .toc-content ul > li > a.in-view")
        # Quartz draws it in `dark` at .75 unless a rule here says otherwise.
        opacity = float(re.search(r"opacity: ([\d.]+);", found[0]).group(1)) if found else 0.75
        apart = []
        for scheme_id, _, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            in_view = over(scheme["dark"], opacity, scheme["light"])
            apart.append((round(ratio(in_view, made["--pl-grey-words"]), 2), f"{scheme_id} {mode}"))
        close = [look for look in apart if look[0] < self.LEAST_APART]
        self.assertEqual(close, [], f"{len(close)} looks; the closest is {min(apart)}")
        print("the heading in view, the closest look:", min(apart))


class TagsOnTheirPill(unittest.TestCase):
    """A tag sits on a tinted pill, so its words are measured there (#1195)."""

    ROLES = (("--pl-tag", "secondary", "light"), ("--pl-tag-pointed-at", "tertiary", "light"),
             # The search window's first result is always on `lightgray`.
             ("--pl-tag-matched", "tertiary", "lightgray"),
             ("--pl-tag-in-results", "secondary", "lightgray"))

    def test_in_every_look_a_tag_reads_on_its_pill(self):
        too_faint = []
        changed = {}
        for scheme_id, listed, mode, _, _ in looks():
            scheme, made = site_colours(scheme_id, mode)
            for role, source, under in self.ROLES:
                ground = pill(scheme, under)
                strength = ratio(made[role], ground)
                if strength < LEAST:
                    too_faint.append(f"{scheme_id} {mode} {role} {strength:.2f}")
                if ratio(scheme[source], ground) >= LEAST:
                    self.assertEqual(made[role], scheme[source], f"{scheme_id} {mode} {role}")
                else:
                    self.assertLess(strength, NOT_FAR_PAST, f"{scheme_id} {mode} {role}")
                    changed[role] = changed.get(role, 0) + listed
            # The other results are on the page's own colour.
            for role in ("--pl-tag-matched", "--pl-tag-in-results"):
                if ratio(made[role], pill(scheme, "light")) < LEAST:
                    too_faint.append(f"{scheme_id} {mode} {role} on the page")
        self.assertEqual(too_faint, [])
        self.assertEqual(changed, {"--pl-tag": 27, "--pl-tag-pointed-at": 36,
                                   "--pl-tag-matched": 46, "--pl-tag-in-results": 50})

    def test_the_rules_wear_them(self):
        sheet = a_stylesheet()
        self.assertEqual(rule_of(sheet, "a.internal.tag-link"), ["color: var(--pl-tag);"])
        for state in (":hover", ":focus-visible"):
            self.assertEqual(rule_of(sheet, "a.internal.tag-link" + state),
                             ["color: var(--pl-tag-pointed-at) !important;"])
        self.assertEqual(rule_of(sheet, ".search .result-card .match-tag"),
                         ["color: var(--pl-tag-matched) !important;"])
        self.assertEqual(rule_of(sheet, ".search .result-card .tags p:not(.match-tag)"),
                         ["color: var(--pl-tag-in-results) !important;"])


class TheSitesStylesheet(unittest.TestCase):

    def test_a_second_build_in_another_scheme_replaces_it_and_keeps_the_rest(self):
        schemes = build_site.load_colour_schemes()
        first = build_site.find_scheme_by_id(schemes, "quartz-standard")["colors"]
        second = build_site.find_scheme_by_id(schemes, "solar-dawn")["colors"]
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "base.scss"
            path.write_text("a { color: red; }\n", encoding="utf-8")
            with contextlib.redirect_stdout(io.StringIO()):
                for colours in (first, second, second):
                    build_site.append_word_colour_styles(path, colours)
                    build_site.append_coverage_styles(path)
            text = path.read_text(encoding="utf-8")
        self.assertTrue(text.startswith("a { color: red; }\n"))
        self.assertEqual(text.count(build_site.word_colour_stylesheet(second)), 1)
        self.assertEqual(text.count("--pl-grey-words:"), 2)
        self.assertEqual(text.count(build_site.COVERAGE_STYLES_MARKER), 1)

    def test_a_section_with_no_scheme_wears_the_standard_ones(self):
        """Quartz's own colours are quartz-standard's, so its words are too."""
        standard = build_site.find_scheme_by_id(build_site.load_colour_schemes(), "quartz-standard")["colors"]
        self.assertEqual(build_site.coverage_tab_scheme_colours({}, 1), standard)
        source = (HERE / "build_site.py").read_text(encoding="utf-8")
        self.assertIn("append_word_colour_styles(base_scss, coverage_tab_scheme_colours(config, section_number))", source)


class TheRuleItself(unittest.TestCase):
    """scheme_colours on its own: a scheme added later, or an odd one."""

    def setUp(self):
        import scheme_colours
        self.rule = scheme_colours

    def test_twice_is_the_same_as_once(self):
        once = self.rule.readable_schemes(as_written())
        self.assertEqual(self.rule.readable_schemes(once), once)

    def test_what_it_is_given_is_not_changed(self):
        given = as_written()
        kept = copy.deepcopy(given)
        self.rule.readable_schemes(given)
        self.assertEqual(given, kept)

    def test_any_colour_on_any_page_can_be_made_readable(self):
        shades = ("00", "55", "80", "aa", "ff")
        colours = []
        for red in shades:
            for green in shades:
                for blue in shades:
                    colours.append(f"#{red}{green}{blue}")
        for page in colours:
            for colour in colours[::7]:
                look = self.rule.readable_look({"light": page, "secondary": colour, "tertiary": colours[31]})
                self.assertGreaterEqual(ratio(look["secondary"], page), LEAST, f"{colour} on {page}")

    def test_black_with_no_other_colour_is_lightened(self):
        for other in ({}, {"tertiary": "gold"}, {"tertiary": "#222222"}):
            look = self.rule.readable_look({"light": "#121417", "secondary": "#1b1b1b", **other})
            self.assertGreaterEqual(ratio(look["secondary"], "#121417"), LEAST)

    def test_a_colour_it_cannot_measure_is_left_alone(self):
        for look in ({}, {"light": "#ffffff"}, {"light": "white", "secondary": "#fefefe"},
                     {"light": "#ffffff", "secondary": "rgba(1, 2, 3, 0.5)"},
                     {"light": "#ffffff", "secondary": None}):
            self.assertEqual(self.rule.readable_look(look), look)
            made = self.rule.word_colours(look)
            self.assertEqual(made["pointed-at"], look.get("tertiary"))
            self.assertEqual(made["grey-words"], look.get("gray"))
            self.assertEqual(self.rule.word_colours(look, on_dark_page=True)["footer-words"], look.get("darkgray"))
        odd = [{"id": "no-colours"}, {"id": "odd", "colors": None}, {"id": "half", "colors": {"lightMode": None}}, "x"]
        self.assertEqual(self.rule.readable_schemes(odd), odd)


if __name__ == "__main__":
    unittest.main()
