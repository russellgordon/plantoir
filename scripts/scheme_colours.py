#!/usr/bin/env python3
"""
A colour scheme's links and folder names can be read (GitHub #1195).

The owner's ruling (238.1 and 238.2, 2026-12-25). A scheme's `secondary` is
the colour links, the sidebar's folder names, buttons and plots wear, on the
page colour `light`. Where the two are under 4.5 to 1 (WCAG 2.2, 1.4.3), the
colour is made lighter or darker, only as far as it needs. Where it is black
or grey, the scheme's other colour (`tertiary`) takes its place first. A look
that already reads is not touched.

This is applied where the schemes are READ (build_site.load_colour_schemes and
social_card._load_scheme_colors), never written into
support/colour_schemes.json, so a scheme added later is covered and a course
that exists gets it at its next build. Why, and what was rejected:
documentation/06-quartz-customizations.md, section V.

`word_colours` makes the colours a scheme has no name for, the same way: the
page you are on, in the list at the side, against the band behind it, and the
link pointed at against the page (ruling 239.2), and the grey of small words
against the page (ruling 239.3). Words that were faded by opacity, and tags on
their tinted pill, have theirs here too.
"""

import colorsys
import re

LEAST_CONTRAST = 4.5
# Black, white or a grey: the strongest and weakest of red, green and blue are
# closer together than this (of 255).
GREY_SPREAD = 8
# How much lightness (0 to 1) moves at a time.
LIGHTNESS_STEP = 0.002

# The band behind the page you are on: this much of the words' colour (`dark`)
# over the page (`light`), as the owner was shown it (ruling 239.2).
BAND_SHARE = 0.10
# Quartz draws the footer, and the date in a list of pages, at these opacities.
FOOTER_SHARE = 0.7
LIST_DATE_SHARE = 0.6

LOOKS = ("lightMode", "darkMode")


def _is_measurable(colour) -> bool:
    return isinstance(colour, str) and re.fullmatch(r"#[0-9a-fA-F]{6}", colour) is not None


def _channels(colour: str) -> tuple:
    """Red, green and blue, each 0 to 255."""
    return int(colour[1:3], 16), int(colour[3:5], 16), int(colour[5:7], 16)


def _luminance(colour: str) -> float:
    """WCAG 2.2's relative luminance."""
    linear = []
    for value in _channels(colour):
        share = value / 255
        if share <= 0.04045:
            linear.append(share / 12.92)
        else:
            linear.append(((share + 0.055) / 1.055) ** 2.4)
    red, green, blue = linear
    return 0.2126 * red + 0.7152 * green + 0.0722 * blue


def contrast(one: str, two: str) -> float:
    """How strongly two colours stand apart, 1 to 21 (WCAG 2.2)."""
    first = _luminance(one)
    second = _luminance(two)
    return (max(first, second) + 0.05) / (min(first, second) + 0.05)


def is_black_or_grey(colour: str) -> bool:
    channels = _channels(colour)
    return max(channels) - min(channels) < GREY_SPREAD


def moved_until_readable(colour: str, page: str) -> str:
    """The same hue, lighter or darker, at the first step that reads on
    `page`. White or black reads on any page (4.58 at worst), so this ends."""
    red, green, blue = _channels(colour)
    hue, lightness, saturation = colorsys.rgb_to_hls(red / 255, green / 255, blue / 255)
    step = LIGHTNESS_STEP
    if contrast("#000000", page) > contrast("#ffffff", page):
        step = -LIGHTNESS_STEP
    result = colour
    while contrast(result, page) < LEAST_CONTRAST:
        lightness = min(1.0, max(0.0, lightness + step))
        red, green, blue = colorsys.hls_to_rgb(hue, lightness, saturation)
        result = f"#{round(red * 255):02x}{round(green * 255):02x}{round(blue * 255):02x}"
    return result


def readable_look(look: dict) -> dict:
    """One look's colours (`lightMode` or `darkMode`), with a `secondary` that
    reads on `light`. The same dictionary when it already does, or when either
    is not a plain #rrggbb colour."""
    page = look.get("light")
    colour = look.get("secondary")
    if not _is_measurable(page) or not _is_measurable(colour):
        return look
    if contrast(colour, page) >= LEAST_CONTRAST:
        return look
    other = look.get("tertiary")
    if is_black_or_grey(colour) and _is_measurable(other):
        colour = other
    changed = dict(look)
    changed["secondary"] = moved_until_readable(colour, page)
    return changed


def _readable_on(colour, ground):
    """`colour` as it is where it reads on `ground` or cannot be measured,
    otherwise moved until it does."""
    if not _is_measurable(colour) or not _is_measurable(ground):
        return colour
    return moved_until_readable(colour, ground)


def _drawn_over(colour: str, share: float, ground: str) -> str:
    """What is seen where `share` (0 to 1) of `colour` lies over `ground`."""
    mixed = []
    for value, ground_value in zip(_channels(colour), _channels(ground)):
        mixed.append(round(value * share + ground_value * (1 - share)))
    red, green, blue = mixed
    return f"#{red:02x}{green:02x}{blue:02x}"


def _pill_colour(look: dict, under: str):
    """What a tag sits on: `highlight`, an rgba(), over the look's `under`
    colour; that colour itself where `highlight` is in another form."""
    ground = look.get(under)
    tint = re.fullmatch(r"rgba\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*,\s*([\d.]+)\s*\)",
                        str(look.get("highlight")))
    if tint is None or not _is_measurable(ground):
        return ground
    red, green, blue = int(tint.group(1)), int(tint.group(2)), int(tint.group(3))
    return _drawn_over(f"#{red:02x}{green:02x}{blue:02x}", float(tint.group(4)), ground)


def _as_faint_as(look: dict, name: str, share: float):
    """The look's colour `name` as faint as Quartz draws it at the opacity
    `share`, but as a colour and not by opacity, and moved where that does
    not read."""
    page = look.get("light")
    colour = look.get(name)
    if not _is_measurable(page) or not _is_measurable(colour):
        return colour
    return _readable_on(_drawn_over(colour, share, page), page)


def band_colour(look: dict):
    """The band behind the page you are on; the page's own colour where it
    cannot be worked out."""
    page = look.get("light")
    words = look.get("dark")
    if not _is_measurable(page) or not _is_measurable(words):
        return page
    return _drawn_over(words, BAND_SHARE, page)


def word_colours(look: dict, on_dark_page: bool = False) -> dict:
    """The colours for words that a look has no name for, each made from one
    it has. The scheme's own `tertiary` and `gray` are left as
    they are: a plot's third bar wears the one, tables' lines the other.

    On a dark page the footer's words and the dates in a list of pages are as
    strong as Quartz draws them, which reads; the grey for small words would
    make them fainter (ruling 255.2). On a light page they wear that grey."""
    page = look.get("light")
    grey_words = _readable_on(look.get("gray"), page)
    footer_words = grey_words
    list_dates = grey_words
    if on_dark_page:
        footer_words = _as_faint_as(look, "darkgray", FOOTER_SHARE)
        list_dates = _as_faint_as(look, "darkgray", LIST_DATE_SHARE)
    band = band_colour(look)
    pill = _pill_colour(look, "light")
    # The search window's result in hand, always the first, is on `lightgray`.
    pill_in_results = _pill_colour(look, "lightgray")
    return {
        "pointed-at": _readable_on(look.get("tertiary"), page),
        "current-page": _readable_on(look.get("tertiary"), band),
        "current-page-band": band,
        "grey-words": grey_words,
        "footer-words": footer_words,
        "list-dates": list_dates,
        "footer-link": _as_faint_as(look, "secondary", FOOTER_SHARE),
        "tag": _readable_on(look.get("secondary"), pill),
        "tag-pointed-at": _readable_on(look.get("tertiary"), pill),
        "tag-in-results": _readable_on(look.get("secondary"), pill_in_results),
        "tag-matched": _readable_on(look.get("tertiary"), pill_in_results),
    }


def readable_schemes(schemes: list) -> list:
    """support/colour_schemes.json's list with every look readable. What it is
    given is not changed; an entry in another shape is passed through."""
    result = []
    for scheme in schemes:
        colours = scheme.get("colors") if isinstance(scheme, dict) else None
        if not isinstance(colours, dict):
            result.append(scheme)
            continue
        readable = dict(colours)
        for name in LOOKS:
            if isinstance(colours.get(name), dict):
                readable[name] = readable_look(colours[name])
        changed = dict(scheme)
        changed["colors"] = readable
        result.append(changed)
    return result
