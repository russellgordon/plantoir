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
without its key) stops the code, so no page is given half a picture.
"""

import hashlib
import json
import math
import unicodedata
from fractions import Fraction

import plots

ENGINE = "statplot"

# Nothing here reads this. plot_pages.py does, until piece P3a of #1093 takes its
# loop out; the two go together. plots.py leaves nothing out once P1a is in.
UNFINISHED = ("bestFitEnds", "stemleafKey")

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


def _lines(text, room: float, size=LETTERING) -> list:
    """`text` on as many lines as it needs, broken between words, and inside a
    word only when the word alone is too wide. None gives no lines."""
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
        if _wide(longer, size) <= room:
            line = longer
            continue
        if line:
            found.append(line)
        line = ""
        for character in word:
            if line and not unicodedata.combining(character) and _wide(line + character, size) > room:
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


def _steps(at_least: Fraction):
    """1, 2, 5, 10, 20, 50 and so on, and their tenths, from `at_least` up."""
    power = Fraction(10) ** (math.floor(math.log10(at_least)) - 1)
    while True:
        for lead in (1, 2, 5):
            if lead * power >= at_least:
                yield lead * power
        power *= 10


def _axis(low, high, fewer_than=5, whole=False, room=None, below=False) -> _Axis:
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
    for step in _steps(span / fewer_than):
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

    def finish(self, layers: list, numbered: bool = True, key=None) -> dict:
        """`key` is a line of words between the plot and the label below it."""
        whole = self.left + self.width + self.right
        above = _lines(self.plot["title"], whole - 4, TITLE * 1.05)
        below = _lines(self.plot["xLabel"], self.width)
        top = 10 + (TITLE_LINE * len(above) + 4 if above else 0)
        under = 24 if numbered else 8
        meaning = _lines(key, self.width)
        words = []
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
