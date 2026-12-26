#!/usr/bin/env python3
"""
Statistical plots: from finished numbers to a picture (#1093).

`scripts/plots.py` reads a ```plot block and does ALL the arithmetic. This
module turns its answer into a Vega-Lite description, and the figure helper
(support/figures/plantoir-figures.mjs, engine `statplot`) turns that into SVG
text while the site is made: in the builder's own Node, with no browser and no
network.

* **Vega-Lite is given nothing to work out.** Every bar, box, point and leaf
  is one row of finished numbers. There is no bin, aggregate, box plot,
  regression, stack or transform in a description: Vega-Lite's own quartiles
  are not the ones Plantoir's courses teach (ruling 232.7). The numbers on the
  axes are chosen here too.
* **What a teacher typed goes in as data, and nowhere else.** The title, the
  labels and the names of the groups are values of rows, never a field name, an
  expression or a `signal`: the engine's script context is not a sandbox
  (plot-engine.mjs). Every field name and mark name here is this file's own.
* **The same plot gives the same description, and so the same bytes.** The
  engine carries no fonts, so lettering is measured here, roughly, and a label
  too long for its place goes on to another line. Nothing typed is cut off.
* **Colours are the site's own names** (`var(--dark)` and the rest), so one
  drawing serves a light page, a dark page and paper, as other figures do
  (figures.scss).

A plot handed over without a part its picture needs (a stem-and-leaf plot
without its key), or with more bars in a group than can be told apart, stops
the code, so no page is given half a picture.
"""

import hashlib
import json
import math
import unicodedata
from fractions import Fraction

import plots

ENGINE = "statplot"

# The sizes drawn on page seventeen: about 400 wide, made smaller by the page.
WIDTH = 400
NARROWEST = 240
HEIGHT = 172
BOX_ROW = 62
STEM_ROW = 24
LEAF = 17
LETTERING = 13
TITLE = 14
LINE = 16
TITLE_LINE = 18

INK = "var(--dark)"
SOFT = "var(--darkgray)"
AXIS = "var(--gray)"
GRID = "var(--lightgray)"
PAPER = "var(--light)"
COLOUR = "var(--secondary)"
WASH = "color-mix(in srgb, var(--secondary) 25%, var(--light))"
FONT = "var(--bodyFont)"
DIGITS = "var(--codeFont)"


# ---- Lettering -------------------------------------------------------------------

def _wide(text: str, size=LETTERING) -> float:
    """About how wide `text` is, on the generous side."""
    ems = 0.0
    for character in text:
        if unicodedata.combining(character):
            continue
        if unicodedata.east_asian_width(character) in ("W", "F"):
            ems += 1.0
        elif character.isupper() or character in "mw@%&—":
            ems += 0.8
        elif character in " iljtf.,:;'|!()[]":
            ems += 0.36
        else:
            ems += 0.6
    return ems * size


# How wide a letter is, as a part of its size, in the widest of the body fonts
# Plantoir offers. Anything else counts as 0.7, a capital with an accent as itself.
_WIDTHS = {}
for _letters, _width in ((" !,.:", 0.3), ("\"';l’‘", 0.32), ("ij", 0.34), ("If", 0.38), ("t", 0.4), ("()[]", 0.44),
                         ("r", 0.46), ("s-", 0.55), ("?`z|", 0.56), ("17Jacv", 0.58), ("5exy", 0.6),
                         ("238Fbdgopq", 0.62), ("469Lku", 0.64), ("*0Z", 0.66), ("$+<=>BEPSYhn", 0.68),
                         ("AKX", 0.72), ("CR_", 0.74), ("&DU", 0.76), ("GN", 0.78), ("OQ", 0.8), ("H", 0.82),
                         ("#^", 0.84), ("w", 0.86), ("MWm—", 1.0), ("@%", 1.04)):
    for _letter in _letters:
        _WIDTHS[_letter] = _width


def _snug(text: str, size=LETTERING) -> float:
    """How wide `text` is at most, measured letter by letter: closer than
    `_wide`, for the names that stand side by side under the bars."""
    ems = 0.0
    for character in unicodedata.normalize("NFD", text):
        if unicodedata.combining(character):
            continue
        if unicodedata.east_asian_width(character) in ("W", "F"):
            ems += 1.0
        else:
            ems += _WIDTHS.get(character, 0.7)
    return ems * size


def _lines(text, room: float, size=LETTERING, wide=_wide) -> list:
    """`text` on as many lines as it needs, broken between words, and inside a
    word only when the word alone is too wide, as `wide` measures it. None
    gives no lines."""
    if text is None:
        return []
    clean = ""
    for character in text:
        clean += " " if unicodedata.category(character) == "Cc" else character
    found = []
    line = ""
    for word in clean.split(" "):
        if not word:
            continue
        longer = line + " " + word if line else word
        if wide(longer, size) <= room:
            line = longer
            continue
        if line:
            found.append(line)
        line = ""
        for character in word:
            if line and not unicodedata.combining(character) and wide(line + character, size) > room:
                found.append(line)
                line = ""
            line += character
    if line:
        found.append(line)
    return found


# ---- The numbers on an axis --------------------------------------------------------

def _exact(value) -> Fraction:
    """The decimal number a float is written as: 0.1 is one tenth."""
    return Fraction(repr(value)) if isinstance(value, float) else Fraction(value)


def _plain(value: Fraction):
    return int(value) if value.denominator == 1 else float(value)


def _places(step: Fraction) -> int:
    """How many decimal places a multiple of `step` can have."""
    places = 0
    while (step * 10 ** places).denominator != 1:
        places += 1
    return places


class _Axis:
    """The numbers written along an axis, and where the axis begins and ends."""

    def __init__(self, ticks: list, step: Fraction, low=None, high=None):
        self.ticks = ticks
        self.low = ticks[0] if low is None else low
        self.high = ticks[-1] if high is None else high
        places = _places(step)
        # A comma only from 10,000 on, so a year reads as a year.
        largest = max(abs(ticks[0]), abs(ticks[-1]))
        self.format = ("," if largest >= 10000 else "") + f".{places}f"

    def widest(self) -> float:
        widths = []
        for tick in self.ticks:
            widths.append(_wide(format(float(tick), self.format)))
        return max(widths)

    def channel(self, field: str, grid: bool, line: bool) -> dict:
        """The encoding every layer on this axis shares."""
        values = []
        for tick in self.ticks:
            values.append(_plain(tick))
        return {
            "field": field, "type": "quantitative",
            "scale": {"domain": [_plain(self.low), _plain(self.high)], "nice": False, "zero": False},
            "axis": {
                "values": values, "format": self.format, "title": None,
                "grid": grid, "gridColor": GRID,
                "domain": line, "domainColor": AXIS,
                "ticks": line, "tickSize": 4, "tickColor": AXIS,
                "labelFont": FONT, "labelFontSize": LETTERING, "labelColor": INK,
                "labelPadding": 5 if line else 7,
                "tickRound": False, "labelOverlap": False, "labelBound": False, "labelFlush": False,
                "zindex": 1 if line and not grid else 0,
            },
        }


def _holding(axis: _Axis, *values) -> _Axis:
    """
    `axis`, made to hold `values` too. It runs a little past its last number
    when that is enough: a line that begins at -0.5 needs no -2 written.
    """
    step = axis.ticks[1] - axis.ticks[0]
    ticks = list(axis.ticks)
    low, high = axis.low, axis.high
    for value in values:
        value = _exact(value)
        while value <= ticks[0] - step:
            ticks.insert(0, ticks[0] - step)
        while value >= ticks[-1] + step:
            ticks.append(ticks[-1] + step)
        low, high = min(low, ticks[0], value), max(high, ticks[-1], value)
    return _Axis(ticks, step, low, high)


def _hidden(field: str, high, reverse=False) -> dict:
    """A place from 0 to `high` on an axis that is not drawn."""
    return {"field": field, "type": "quantitative", "axis": None,
            "scale": {"domain": [0, high], "nice": False, "zero": False, "reverse": reverse}}


def _steps(at_least: Fraction, leads=(1, 2, 5)):
    """1, 2, 5, 10, 20, 50 and so on, and their tenths, from `at_least` up."""
    power = Fraction(10) ** (math.floor(math.log10(at_least)) - 1)
    while True:
        for lead in leads:
            if lead * power >= at_least:
                yield lead * power
        power *= 10


def _axis(low, high, fewer_than=5, whole=False, room=None, below=False, leads=(1, 2, 5)) -> _Axis:
    """
    An axis that holds `low` to `high`: the smallest step with fewer than
    `fewer_than` of them between the two. A number nearer than a quarter of a
    step to an end gets one step more, unless that would pass 0. With `room`,
    a larger step is taken until the numbers fit side by side.
    """
    low, high = _exact(low), _exact(high)
    span = high - low
    if span == 0:
        span = max(Fraction(1), Fraction(10) ** (len(str(int(abs(high)))) - 4)) * (fewer_than - 1)
    for step in _steps(span / fewer_than, leads):
        if span / step >= fewer_than or (whole and step < 1):
            continue
        first = math.floor(low / step)
        last = math.ceil(high / step)
        if below:
            if low / step - first < Fraction(1, 4) and not (first == 0 and low >= 0):
                first -= 1
            if last - high / step < Fraction(1, 4) and not (last == 0 and high <= 0):
                last += 1
        if first == last:
            last += 1
        ticks = []
        for index in range(first, last + 1):
            ticks.append(index * step)
        axis = _Axis(ticks, step)
        if room is None or len(ticks) <= 3 or (axis.widest() + 8) * (len(ticks) - 1) <= room:
            return axis


# ---- Putting a picture together ------------------------------------------------------

def _layer(name: str, rows: list, mark: dict, encoding: dict) -> dict:
    return {"name": name, "data": {"values": rows}, "mark": mark, "encoding": encoding}


def _words(name: str, lines: list, x: float, y: float, **look) -> dict:
    """One piece of text at a place counted from the plot's top left corner."""
    mark = {"type": "text", "font": FONT, "fontSize": LETTERING, "lineHeight": LINE,
            "baseline": "alphabetic", "color": INK}
    mark.update(look)
    return _layer(name, [{"words": lines}], mark, {
        "text": {"field": "words", "type": "nominal"}, "x": {"value": x}, "y": {"value": y},
    })


class _Frame:
    """The room round a plot: its title above, its labels below and beside."""

    def __init__(self, plot: dict, height: float, side: float = 0, smallest_left: float = 14):
        self.plot = plot
        self.height = max(height, 110) if plot["yLabel"] is not None else height
        self.beside = _lines(plot["yLabel"], self.height)
        label = 6 + LINE * len(self.beside) if self.beside else 0
        self.left = math.ceil(max(smallest_left, label + side + 14))
        self.right = 14
        self.width = max(NARROWEST, WIDTH - self.left - self.right)

    def room_for(self, axis: _Axis) -> None:
        """The first and last numbers stand half outside the plot."""
        half = math.ceil(axis.widest() / 2) + 2
        self.left = max(self.left, half)
        self.right = max(self.right, half)

    def finish(self, layers: list, numbered: bool = True, key=None, under=None, bars=None) -> dict:
        """`key` is a line of words between the plot and the label below it.
        `under` is the room the names under the plot take, when they are not
        one line of numbers, and `bars` the names of the bars of a group, for
        a key above the plot."""
        whole = self.left + self.width + self.right
        above = _lines(self.plot["title"], whole - 4, TITLE * 1.05)
        below = _lines(self.plot["xLabel"], self.width)
        top = 10 + (TITLE_LINE * len(above) + 4 if above else 0)
        if under is None:
            under = 24 if numbered else 8
        meaning = _lines(key, self.width)
        words = []
        if bars is not None:
            named, tall = _key_of_bars(bars, 2 - self.left, whole - 4)
            words += named
            top += tall
        if meaning:
            words.append(_words("key", meaning, 0, self.height + under + 14, align="left", color=SOFT))
            under += LINE * len(meaning) + 7
        bottom = under + (LINE * len(below) + 7 if below else 0)
        if above:
            words.append(_words("title", above, 2 - self.left, TITLE + 2 - top, align="left",
                                fontSize=TITLE, fontWeight="bold", lineHeight=TITLE_LINE))
        if below:
            words.append(_words("xLabel", below, self.width / 2, self.height + under + 16,
                                align="center", color=SOFT))
        if self.beside:
            words.append(_words("yLabel", self.beside, 14 - self.left, self.height / 2,
                                align="center", angle=270, color=SOFT))
        return {
            "width": self.width, "height": self.height,
            "autosize": {"type": "none"},
            "padding": {"left": self.left, "top": top, "right": self.right, "bottom": bottom},
            "config": {"aria": False, "view": {"stroke": None, "fill": None},
                       "axis": {"aria": False}, "background": None},
            "layer": words + layers,
        }


def _dots(name: str, rows: list, across: dict, up: dict, radius: float = 5) -> list:
    """
    [the outlines, the dots]. A thin outline in the page's own colour sets a
    dot off from the lines of the grid. It is a circle of its own, a little
    larger, in a layer that goes UNDER every line and every dot: drawn with
    its dot, each would rub out the dot before it, and of 365 points in order
    one would be left.
    """
    half = min(1.5, radius / 3) / 2
    places = {"x": across, "y": up}
    return [_layer(name + "Outlines", rows, _circle(radius + half, PAPER), places),
            _layer(name, rows, _circle(radius - half, COLOUR), places)]


def _circle(radius: float, colour: str) -> dict:
    # Vega's size is the square the circle stands in.
    return {"type": "circle", "size": 4 * radius * radius, "opacity": 1, "color": colour}


# ---- One function for each kind ---------------------------------------------------------

def _histogram(plot: dict) -> dict:
    drawn = plot["drawn"]
    highest = 0
    rows = []
    for bar in drawn["bars"]:
        highest = max(highest, bar["count"])
        # An empty interval keeps its place on the axis and has no bar.
        if bar["count"] > 0:
            rows.append({"from": bar["from"], "to": bar["to"], "count": bar["count"], "floor": 0})
    up = _axis(0, highest, whole=True)
    frame = _Frame(plot, HEIGHT, side=up.widest(), smallest_left=46)
    interval = _exact(drawn["interval"])
    edges = [_exact(drawn["bars"][0]["from"])]
    for bar in drawn["bars"]:
        edges.append(_exact(bar["to"]))
    if drawn.get("polygon"):
        # It comes down to 0 in the empty interval at each end.
        edges = [edges[0] - interval] + edges + [edges[-1] + interval]
        return _polygon(drawn["polygon"], frame, _edges(edges, interval, frame.width), up, len(edges) - 1)
    across = _edges(edges, interval, frame.width)
    frame.room_for(across)
    each = frame.width / len(drawn["bars"])
    return frame.finish([_layer("bars", rows, {
        "type": "rect", "color": COLOUR, "stroke": PAPER, "strokeWidth": min(1.5, each / 6),
    }, {
        "x": across.channel("from", grid=False, line=True), "x2": {"field": "to"},
        "y": up.channel("count", grid=True, line=False), "y2": {"field": "floor"},
    })])


def _polygon(points: list, frame, across: _Axis, up: _Axis, intervals: int) -> dict:
    """A frequency polygon, in place of the bars: a dot at each corner."""
    frame.room_for(across)
    rows = []
    for at, count in points:
        rows.append({"at": at, "count": count})
    x = across.channel("at", grid=False, line=True)
    y = up.channel("count", grid=True, line=False)
    radius = max(2.5, min(5, frame.width / intervals / 3))
    outlines, dots = _dots("corners", rows, x, y, radius)
    return frame.finish([outlines, _layer("polygon", rows, _stroke("line"), {"x": x, "y": y}), dots])


def _stroke(kind: str) -> dict:
    """A line drawn from the data: a best fit, a polygon, a curve."""
    look = {"type": kind, "color": COLOUR, "strokeWidth": 2}
    if kind == "line":
        look["strokeJoin"] = "round"
    return look


# How the bars of a group are told apart, with no need of the colour: solid,
# slanted lines, pale, lines that slant the other way, level lines, crossed
# (ruling 239.6). In the order of `bars:`, and [name, fill, outline].
LOOKS = [("Solid", COLOUR, PAPER), ("Lined", PAPER, COLOUR), ("Pale", WASH, COLOUR),
         ("Back", PAPER, COLOUR), ("Level", PAPER, COLOUR), ("Crossed", PAPER, COLOUR)]
SLANT = 6 * math.sqrt(2)
LEVEL = 5
SWATCH = 12


def _pixels(field: str) -> dict:
    """A place counted from the plot's top left corner, one for each row."""
    return {"field": field, "type": "quantitative", "scale": None, "axis": None}


def _slants(left: float, right: float, top: float, bottom: float) -> list:
    """The slanted lines inside one bar, as finished lines. An SVG pattern has
    an id, and two plots on one page would share it."""
    rows = []
    at = left + top + SLANT / 2
    while at < right + bottom:
        # The line on which the place across and the place down add to `at`.
        start, end = max(left, at - bottom), min(right, at - top)
        if end - start > 0.01:
            rows.append({"x": round(start, 3), "y": round(at - start, 3),
                         "toX": round(end, 3), "toY": round(at - end, 3)})
        at += SLANT
    return rows


def _slants_back(left: float, right: float, top: float, bottom: float) -> list:
    """The same lines, slanted the other way."""
    rows = []
    for line in _slants(left, right, top, bottom):
        rows.append(dict(line, x=round(left + right - line["x"], 3), toX=round(left + right - line["toX"], 3)))
    return rows


def _levels(left: float, right: float, top: float, bottom: float) -> list:
    rows = []
    at = bottom - LEVEL
    while at > top + 1:
        rows.append({"x": round(left, 3), "y": round(at, 3), "toX": round(right, 3), "toY": round(at, 3)})
        at -= LEVEL
    return rows


def _crossed(*place) -> list:
    return _slants(*place) + _slants_back(*place)


# The looks with lines: [the name of their layer, what draws them, how thick].
LINES = {"Lined": ("Lines", _slants, 2), "Back": ("BackLines", _slants_back, 2),
         "Level": ("LevelLines", _levels, 2), "Crossed": ("CrossedLines", _crossed, 1.5)}


def _looked(name: str, look: tuple, rows: list, encoding: dict, places: list, edge: float = 1.5) -> list:
    """The bars of one look: `encoding` places them, and `places` are the same
    bars as [left, right, top, bottom] in the drawing's own places."""
    called, fill, outline = look
    layers = [_layer(name + called, rows, {"type": "rect", "color": fill, "stroke": outline, "strokeWidth": edge},
                     encoding)]
    if called in LINES:
        layer_name, drawn_by, thick = LINES[called]
        lines = []
        for place in places:
            lines += drawn_by(*place)
        layers.append(_layer(name + layer_name, lines, {"type": "rule", "color": COLOUR, "strokeWidth": thick}, {
            "x": _pixels("x"), "x2": {"field": "toX"}, "y": _pixels("y"), "y2": {"field": "toY"}}))
    return layers


def _key_of_bars(names: list, left: float, room: float) -> tuple:
    """(layers, how tall): a small bar of each look and its name, side by side,
    and on another line when they do not fit. Its last line stands 27 above the plot."""
    across, down, tallest = 0, 0, 1
    items = []
    for name in names:
        lines = _lines(name, room - SWATCH - 6)
        wide = SWATCH + 6
        for line in lines:
            wide = max(wide, SWATCH + 6 + _wide(line))
        if across and across + wide > room:
            across, down, tallest = 0, down + LINE * tallest + 4, 1
        items.append((across, down, lines))
        across += wide + 16
        tallest = max(tallest, len(lines))
    tall = down + LINE * tallest + 14
    layers, words = [], []
    for look, (across, down, lines) in zip(LOOKS, items):
        x, y = left + across, down - tall + 3
        place = [x, x + SWATCH, y - 10.5, y - 10.5 + SWATCH]
        row = dict(zip(("x", "toX", "y", "toY"), place))
        layers += _looked("key", look, [row], {"x": _pixels("x"), "x2": {"field": "toX"},
                                               "y": _pixels("y"), "y2": {"field": "toY"}}, [place])
        words.append({"words": lines, "x": x + SWATCH + 6, "y": y})
    layers.append(_layer("barNames", words, {
        "type": "text", "font": FONT, "fontSize": LETTERING, "lineHeight": LINE,
        "baseline": "alphabetic", "align": "left", "color": INK,
    }, {"text": {"field": "words", "type": "nominal"}, "x": _pixels("x"), "y": _pixels("y")}))
    return layers, tall


def _names_under(groups: list, slot: float, height: float) -> tuple:
    """(the layer, the room it takes): the name of each group under its place,
    `slot` wide. Level, unless a word of one of them does not fit there; then
    all stand on end, as the label at the side does, and no word is broken
    (plotFences.look.namesUnderTheBars)."""
    look = {"type": "text", "font": FONT, "fontSize": LETTERING, "lineHeight": LINE, "color": INK}
    text = {"field": "words", "type": "nominal"}
    room = slot - 4
    widest, longest_word = 0, 0
    for group in groups:
        for word in group["name"].split():
            widest = max(widest, _snug(word))
            longest_word = max(longest_word, _wide(word))
    rows = []
    if widest <= room:
        most = 1
        for index, group in enumerate(groups):
            lines = _lines(group["name"], room, wide=_snug)
            most = max(most, len(lines))
            rows.append({"words": lines, "at": index + 0.5})
        return _layer("names", rows, dict(look, baseline="alphabetic", align="center"), {
            "text": text, "x": _hidden("at", len(groups)), "y": {"value": height + 19}}), 8 + LINE * most
    # As tall as the plot, as the label at the side is, or taller where the
    # lines of a name would not fit beside one another.
    tall = max(height, longest_word)
    for index, group in enumerate(groups):
        lines = _lines(group["name"], tall)
        while len(lines) > 1 and len(lines) * LINE > slot:
            tall *= 1.25
            lines = _lines(group["name"], tall)
        rows.append({"words": lines, "across": round((index + 0.5) * slot - (len(lines) - 1) * LINE / 2, 3)})
    longest = 0
    for row in rows:
        for line in row["words"]:
            longest = max(longest, _wide(line))
    return _layer("names", rows, dict(look, baseline="middle", align="right", angle=270), {
        "text": text, "x": _pixels("across"), "y": {"value": height + 8}}), 12 + math.ceil(longest)


def _bar(plot: dict) -> dict:
    drawn = plot["drawn"]
    names, groups = drawn["names"], drawn["groups"]
    in_a_group = 1 if names is None else len(names)
    if in_a_group > len(LOOKS):
        raise plots.NotBuilt(f"{in_a_group} bars in a group, and {len(LOOKS)} can be told apart")
    for group in groups:
        if len(group["heights"]) != in_a_group:
            raise plots.NotBuilt(f"{len(group['heights'])} heights for {in_a_group} bars")
    if drawn["stacked"]:
        up = _Axis([Fraction(0), Fraction(25), Fraction(50), Fraction(75), Fraction(100)], Fraction(25))
        wide = 0.5
    else:
        highest, whole = 0, True
        for group in groups:
            for height in group["heights"]:
                highest = max(highest, height)
                whole = whole and _exact(height).denominator == 1
        # By fours too: 0, 4, 8, 12.
        up = _axis(0, highest, whole=whole, leads=(1, 2, 4, 5))
        wide = 0.62 if names is None else 0.72 / in_a_group
    frame = _Frame(plot, HEIGHT, side=up.widest(), smallest_left=46)
    slot = frame.width / len(groups)
    tall = float(up.high)

    rows, places = [], []
    for _ in range(in_a_group):
        rows.append([])
        places.append([])
    middles = []
    for index, group in enumerate(groups):
        reached = Fraction(0)
        first = index + 0.5 - wide / 2 if drawn["stacked"] else index + 0.5 - wide * in_a_group / 2
        for place, height in enumerate(group["heights"]):
            left = first if drawn["stacked"] else first + wide * place
            low, high = reached, reached + _exact(height)
            if drawn["stacked"]:
                reached = high
            if height == 0:
                continue
            rows[place].append({"left": left, "right": left + wide, "from": _plain(low), "to": _plain(high)})
            places[place].append([left * slot, (left + wide) * slot, frame.height * (1 - float(high) / tall),
                                  frame.height * (1 - float(low) / tall)])
        middles.append({"at": index + 0.5})

    encoding = {"x": _hidden("left", len(groups)), "x2": {"field": "right"},
                "y": up.channel("to", grid=True, line=False), "y2": {"field": "from"}}
    edge = min(1.5, wide * slot / 6)
    layers = []
    for look, of_look, their_places in zip(LOOKS, rows, places):
        layers += _looked("bars", look, of_look, encoding, their_places, edge)
    middle = _hidden("at", len(groups))
    line = {"type": "rule", "color": AXIS, "strokeWidth": 1}
    called, under = _names_under(groups, slot, frame.height)
    return frame.finish(layers + [
        _layer("axisLine", [{"at": 0, "to": len(groups)}], line,
               {"x": middle, "x2": {"field": "to"}, "y": {"value": frame.height + 0.5}}),
        _layer("axisMarks", middles, line,
               {"x": middle, "y": {"value": frame.height}, "y2": {"value": frame.height + 4}}),
        called,
    ], under=under, bars=names)


def _probability(plot: dict) -> dict:
    values, rows = set(), []
    highest = 0
    ends = []
    for bar in plot["drawn"]["bars"]:
        values.add(_exact(bar["value"]))
        ends += [_exact(bar["from"]), _exact(bar["to"])]
        highest = max(highest, bar["height"])
        if bar["height"] > 0:
            rows.append({"from": bar["from"], "to": bar["to"], "height": bar["height"], "floor": 0})
    up = _axis(0, highest)
    frame = _Frame(plot, HEIGHT, side=up.widest(), smallest_left=46)
    # 0 and 0.1, never 0.0.
    up.format = up.format.replace("f", "~f")
    interval = _exact(plot["drawn"]["bars"][0]["to"]) - _exact(plot["drawn"]["bars"][0]["from"])
    across = _values(sorted(values), interval, min(ends), max(ends), frame.width)
    frame.room_for(across)
    each = float(interval / (across.high - across.low)) * frame.width
    return frame.finish([_layer("bars", rows, {
        "type": "rect", "color": COLOUR, "stroke": PAPER, "strokeWidth": min(1.5, each / 6),
    }, {
        "x": across.channel("from", grid=False, line=True), "x2": {"field": "to"},
        "y": up.channel("height", grid=True, line=False), "y2": {"field": "floor"},
    })])


def _values(values: list, interval: Fraction, low: Fraction, high: Fraction, room: float) -> _Axis:
    """The axis of a probability histogram, numbered under the middle of its
    bars: every one, or every 2nd, 5th, 10th and so on when they would touch."""
    places = 0
    for value in values:
        places = max(places, _places(value))
    # Counted from 0 when 0 would be one of them, so 10, 20, 30 and not 1, 11, 21.
    start = Fraction(0) if values[0] % interval == 0 else values[0]
    for step in _steps(Fraction(1)):
        ticks = []
        for value in values:
            if (value - start) / interval % step == 0:
                ticks.append(value)
        if len(ticks) < 2:
            ticks = [values[0], values[-1]] if len(values) > 1 else values
            return _Axis(ticks, Fraction(1, 10 ** places), low, high)
        axis = _Axis(ticks, Fraction(1, 10 ** places), low, high)
        nearest = min(after - before for before, after in zip(ticks, ticks[1:]))
        if axis.widest() + 8 <= float(nearest / (high - low)) * room:
            return axis


def _edges(edges: list, interval: Fraction, room: float) -> _Axis:
    """The axis of a histogram, numbered at the edges of its intervals: every
    one, or every 2nd, 5th, 10th and so on when they would touch."""
    each = room / (len(edges) - 1)
    for step in _steps(Fraction(1)):
        ticks = []
        for edge in edges:
            if (edge / interval) % step == 0:
                ticks.append(edge)
        if len(ticks) < 2:
            return _Axis([edges[0], edges[-1]], interval)
        # The step between the numbers written, so 50 and never 50.00.
        axis = _Axis(ticks, interval * step, edges[0], edges[-1])
        if axis.widest() + 8 <= each * step:
            return axis


def _boxplot(plot: dict) -> dict:
    boxes = plot["drawn"]["boxes"]
    reached = []
    names = []
    widest = 0
    most_lines = 1
    for box in boxes:
        reached += box["whiskers"] + box["outliers"]
        lines = _lines(box["name"], 130)
        names.append(lines)
        most_lines = max(most_lines, len(lines))
        for line in lines:
            widest = max(widest, _wide(line))
    row = max(BOX_ROW, LINE * most_lines + 14)
    frame = _Frame(plot, row * len(boxes), side=widest)
    row = frame.height / len(boxes)
    across = _axis(min(reached), max(reached), room=frame.width, below=True)
    frame.room_for(across)

    lines, ends, bodies, medians, outliers, called = [], [], [], [], [], []
    for index, box in enumerate(boxes):
        middle = index + 0.5
        low, high = box["whiskers"]
        lines.append({"from": low, "to": box["q1"], "row": middle})
        lines.append({"from": box["q3"], "to": high, "row": middle})
        half = 14 / row
        for end in (low, high):
            ends.append({"from": end, "top": middle - half / 2, "bottom": middle + half / 2})
        bodies.append({"from": box["q1"], "to": box["q3"], "top": middle - half, "bottom": middle + half})
        medians.append({"from": box["median"], "top": middle - half, "bottom": middle + half})
        for value in box["outliers"]:
            outliers.append({"from": value, "row": middle})
        if names[index]:
            # The middle line of the name, or the gap between the middle two.
            called.append({"words": names[index],
                           "row": middle + (4 - LINE * (len(names[index]) - 1) / 2) / row})

    x = across.channel("from", grid=True, line=True)
    in_row = _hidden("row", len(boxes), reverse=True)
    from_top = _hidden("top", len(boxes), reverse=True)
    stroke = {"type": "rule", "color": INK, "strokeWidth": 1.5}
    layers = [
        _layer("whiskers", lines, stroke, {"x": x, "x2": {"field": "to"}, "y": in_row}),
        _layer("whiskerEnds", ends, stroke, {"x": x, "y": from_top, "y2": {"field": "bottom"}}),
        _layer("boxes", bodies, {"type": "rect", "color": WASH, "stroke": INK, "strokeWidth": 1.5},
               {"x": x, "x2": {"field": "to"}, "y": from_top, "y2": {"field": "bottom"}}),
        _layer("medians", medians, {"type": "rule", "color": INK, "strokeWidth": 3},
               {"x": x, "y": from_top, "y2": {"field": "bottom"}}),
    ]
    if outliers:
        outlines, dots = _dots("outliers", outliers, x, in_row)
        layers = [outlines] + layers + [dots]
    if called:
        layers.append(_layer("names", called, {
            "type": "text", "font": FONT, "fontSize": LETTERING, "lineHeight": LINE,
            "baseline": "alphabetic", "align": "right", "color": INK,
        }, {"text": {"field": "words", "type": "nominal"}, "x": {"value": -9}, "y": in_row}))
    return frame.finish(layers)


def _across_and_up(plot: dict, up: _Axis, ends=()):
    """The frame, the bottom axis and the rows of a plot of points. `ends` are
    more numbers the bottom axis holds."""
    rows, firsts = [], []
    for x, y in plot["drawn"]["points"]:
        rows.append({"x": x, "y": y})
        firsts.append(x)
    frame = _Frame(plot, HEIGHT, side=up.widest(), smallest_left=46)
    across = _holding(_axis(min(firsts), max(firsts), room=frame.width, below=True), *ends)
    frame.room_for(across)
    return frame, across, rows


def _scatter(plot: dict) -> dict:
    line = plot["drawn"]["line"]
    ends = [line["from"], line["to"]] if line is not None else []
    seconds = []
    for _, y in plot["drawn"]["points"]:
        seconds.append(y)
    up = _holding(_axis(min(seconds), max(seconds), below=True), *[y for _, y in ends])
    frame, across, rows = _across_and_up(plot, up, [x for x, _ in ends])
    x = across.channel("x", grid=False, line=True)
    y = up.channel("y", grid=True, line=False)
    outlines, dots = _dots("points", rows, x, y)
    if line is None:
        return frame.finish([outlines, dots])
    row = {"x": ends[0][0], "y": ends[0][1], "toX": ends[1][0], "toY": ends[1][1]}
    fitted = _layer("line", [row], _stroke("rule"),
                    {"x": x, "x2": {"field": "toX"}, "y": y, "y2": {"field": "toY"}})
    return frame.finish([outlines, fitted, dots])


def _residuals(plot: dict) -> dict:
    furthest = 0
    for _, y in plot["drawn"]["points"]:
        furthest = max(furthest, abs(y))
    # As far below 0 as above it.
    up = _axis(-(furthest or 1), furthest or 1, below=True)
    frame, across, rows = _across_and_up(plot, up)
    x = across.channel("x", grid=False, line=True)
    y = up.channel("y", grid=True, line=False)
    zero = {"x": _plain(across.low), "to": _plain(across.high), "y": 0}
    outlines, dots = _dots("points", rows, x, y)
    return frame.finish([
        outlines,
        _layer("zero", [zero], {"type": "rule", "color": INK, "strokeWidth": 1.5},
               {"x": x, "x2": {"field": "to"}, "y": y}),
        dots,
    ])


def _dotplot(plot: dict) -> dict:
    stacks = plot["drawn"]["stacks"]
    tallest = 0
    whole = True
    gaps = []
    for index, (value, count) in enumerate(stacks):
        tallest = max(tallest, count)
        whole = whole and _exact(value).denominator == 1
        if index > 0:
            gaps.append(_exact(value) - _exact(stacks[index - 1][0]))
    each = max(5, min(22, 240 / tallest))
    frame = _Frame(plot, max(66, each * (tallest + 1)))
    numbered = _axis(stacks[0][0], stacks[-1][0], fewer_than=10, whole=whole, room=frame.width)
    # Half a step of room at each end, and one empty place before the first.
    step = numbered.ticks[1] - numbered.ticks[0]
    ticks = list(numbered.ticks)
    if ticks[0] > 0 or stacks[0][0] < 0:
        ticks.insert(0, ticks[0] - step)
    across = _Axis(ticks, step, ticks[0] - step / 2, ticks[-1] + step / 2)
    frame.room_for(across)

    radius = min(7, (each - 2) / 2)
    if gaps:
        beside = float(min(gaps) / (across.high - across.low)) * frame.width
        radius = max(2.5, min(radius, (beside - 1) / 2))
    rows = []
    for value, count in stacks:
        for place in range(count):
            rows.append({"value": value, "place": place + 0.5})
    return frame.finish(_dots("dots", rows, across.channel("value", grid=False, line=True),
                              _hidden("place", frame.height / each), radius))


def _stemleaf(plot: dict) -> dict:
    rows = plot["drawn"]["stems"]
    widest = 0
    most = 0
    for stem, leaves in rows:
        widest = max(widest, _wide(str(stem), 16))
        most = max(most, len(leaves))
    bar = math.ceil(widest) + 10
    frame = _Frame(plot, STEM_ROW * len(rows), smallest_left=20)
    frame.width = max(frame.width, bar + LEAF * most + 6)
    stems, leaves_of = [], []
    for index, (stem, leaves) in enumerate(rows):
        stems.append({"digits": str(stem), "at": bar - 10, "row": index + 0.5})
        for place, leaf in enumerate(leaves):
            leaves_of.append({"digits": str(leaf), "at": bar + 10 + LEAF * place, "row": index + 0.5})
    x = _hidden("at", frame.width)
    y = _hidden("row", len(rows), reverse=True)
    text = {"type": "text", "font": DIGITS, "fontSize": 15, "baseline": "middle", "color": INK}
    digits = {"field": "digits", "type": "nominal"}
    return frame.finish([
        _layer("stemLine", [{"at": bar, "row": 0, "to": len(rows)}],
               {"type": "rule", "color": INK, "strokeWidth": 1.5},
               {"x": x, "y": y, "y2": {"field": "to"}}),
        _layer("stems", stems, dict(text, align="right", fontWeight="bold"), {"text": digits, "x": x, "y": y}),
        _layer("leaves", leaves_of, dict(text, align="left"), {"text": digits, "x": x, "y": y}),
    ], numbered=False, key=plot["drawn"]["key"])


# How far a normal curve is drawn to each side, in standard deviations, how
# many pieces it is drawn in, and the room above its top.
REACH = 3
PIECES = 120
CURVE_TOP = 1.08


def _normal(plot: dict) -> dict:
    drawn = plot["drawn"]
    mean, deviation = _exact(drawn["mean"]), _exact(drawn["standardDeviation"])
    low, high = mean - REACH * deviation, mean + REACH * deviation
    frame = _Frame(plot, HEIGHT)
    across = _around(mean, deviation, frame.width)
    frame.room_for(across)

    def under_the_curve(first: Fraction, last: Fraction) -> list:
        rows = []
        for index in range(PIECES + 1):
            at = first + (last - first) * index / PIECES
            # To 6 places, so that every machine writes the same digits.
            height = round(math.exp(-float((at - mean) / deviation) ** 2 / 2), 6)
            rows.append({"at": _plain(at), "height": height, "floor": 0})
        return rows

    x = across.channel("at", grid=False, line=True)
    y = _hidden("height", CURVE_TOP)
    layers = []
    if drawn["shade"] is not None:
        first, last = drawn["shade"]
        # An end that runs on, or lies past the curve, is the curve's own end.
        first = low if first is None else max(low, _exact(first))
        last = high if last is None else min(high, _exact(last))
        if first < last:
            layers.append(_layer("shade", under_the_curve(first, last), {"type": "area", "color": WASH},
                                 {"x": x, "y": y, "y2": {"field": "floor"}}))
    layers.append(_layer("curve", under_the_curve(low, high), _stroke("line"), {"x": x, "y": y}))
    return frame.finish(layers)


def _around(mean: Fraction, deviation: Fraction, room: float) -> _Axis:
    """The axis under a normal curve: the mean, and two numbers to each side of
    it by the largest round step that keeps them under the curve; one to each
    side, or the mean alone, when they are too wide for that."""
    reach = REACH * deviation
    for each_side in (2, 1, 0):
        step = Fraction(0)
        if each_side:
            for larger in _steps(reach / each_side / 10):
                if larger * each_side > reach:
                    break
                step = larger
        ticks = []
        for index in range(-each_side, each_side + 1):
            ticks.append(mean + index * step)
        # As many decimals as the mean or the step has.
        places = max(_places(mean), _places(step))
        axis = _Axis(ticks, Fraction(1, 10 ** places), mean - reach, mean + reach)
        if not each_side or axis.widest() + 8 <= float(step / (2 * reach)) * room:
            return axis


_DESCRIBE = {
    "histogram": _histogram,
    "boxplot": _boxplot,
    "scatter": _scatter,
    "residuals": _residuals,
    "dotplot": _dotplot,
    "stemleaf": _stemleaf,
    "normal": _normal,
    "bar": _bar,
    "probability": _probability,
}


# ---- What the build uses --------------------------------------------------------------------

def describe(plot: dict) -> dict:
    """The Vega-Lite description of what `plots.work_out` answered, when its
    `state` is `plot`."""
    if plot["type"] not in _DESCRIBE:
        raise plots.NotBuilt(f"no code draws '{plot['type']}' yet")
    return _DESCRIBE[plot["type"]](plot)


def axes(plot: dict) -> dict:
    """{"x": [first, last], "y": [first, last]}: the numbers written along each
    axis of the drawing, or None where it has no such axis. What a screen
    reader may be told when the numbers are hidden (plotFences.description)."""
    found = {"x": None, "y": None}
    for layer in describe(plot)["layer"]:
        for channel in found:
            axis = layer["encoding"][channel].get("axis")
            if axis:
                found[channel] = [axis["values"][0], axis["values"][-1]]
    return found


def job(plot: dict, number: int) -> dict:
    """One job for `figures.run_jobs`."""
    return job_of(describe(plot), number)


def job_of(description: dict, number: int) -> dict:
    """
    The job that draws `description`. `key` is what the drawing is kept by: the
    SHA-256 of the whole description, so a CSV file whose numbers changed gives
    another drawing, and so does a change to this module, with neither of them
    in `figures.engine_files`.
    """
    body = json.dumps(description, ensure_ascii=False, allow_nan=False)
    return {"id": number, "engine": ENGINE, "body": body,
            "key": hashlib.sha256(body.encode("utf-8")).hexdigest()}
