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
"""

import colorsys
import re

LEAST_CONTRAST = 4.5
# Black, white or a grey: the strongest and weakest of red, green and blue are
# closer together than this (of 255).
GREY_SPREAD = 8
# How much lightness (0 to 1) moves at a time.
LIGHTNESS_STEP = 0.002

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
