#!/usr/bin/env python3
"""
Statistical plots from a page's own ```plot blocks (#1093): the reader and the
arithmetic.

A teacher writes, on a page:

    ```plot
    type: histogram
    xLabel: Minutes
    interval: 10
    ---
    12, 15, 15, 17, 18, 20, 22, 25, 28, 31, 52
    ```

This module turns that into finished numbers: how high each bar is, where a
box begins and ends. It draws nothing and says nothing. The step that draws
gives Vega-Lite these numbers and lets it count nothing of its own, because
its quartiles are not the ones Plantoir's courses teach (ruling 232.7).

`work_out` answers one of three dictionaries, all plain data:

    {"state": "plot", "type", "title", "xLabel", "yLabel", "file", "settings",
     "data", "drawn", "table"}
    {"state": "mistake", "type", "problem", "settings"}
    {"state": "waits", "awaits", "body"}

**plot**: `drawn` depends on the kind (each `_draw_...` function below shows
its own), `table` is what the Data line opens to, or None when it is hidden,
and `file` is where the CSV file was found, or None for typed data.

`settings`, of a plot and of a mistake, are the lines above the dashes: the
names as the contract spells them, the values as typed. `data` is what the
plot was made from, as typed or as it stands in the file: the shapes of
plotFences.dataShapes, and for a bar chart from a file {"words": [...]}, or
{"groups": [{"name", "words"}]} with a column of groups.

**mistake**: `problem` is {"reason", "line"} and, where they apply, "name",
"value" and "fileRow". The reasons are plotFences.errors.reasons. A mistake in
a cell of a file has its row and never the cell. `line`
counts from the first line inside the block, and is None where the mistake
has no line there. There is no sentence here: the words are the contract's.

**waits**: the block uses something that no piece has built. It is handed on
as it was typed, and `awaits` names the line of plotFences.ruledNotBuilt (or
of `owed`, were the owner's word still wanted). Nothing is guessed.

Every rule is in contracts/shared-rules.json -> plotFences, and
scripts/test_plots_contract.py runs its cases through this module.

All arithmetic is in fractions: in binary decimals 0.3 / 0.1 is a little less
than 3, and 0.3 would land in the wrong bar.
"""

import codecs
import csv
import io
import math
import re
from fractions import Fraction
from pathlib import Path

import contracts
import figures
import geogebra
import markdown_code

LANGUAGE = "plot"
TRUE_MINUS = "\u2212"
_NUMBER = re.compile(r"[-\u2212]?([0-9]+(\.[0-9]+)?|\.[0-9]+)")
_FRACTION = re.compile(r"([0-9]+) */ *([0-9]+)")

# The settings that name a column of a file. Each kind of plot must have those
# of the first three that are for it (plotFences.settings).
NEEDED_COLUMNS = ("column", "xColumn", "yColumn")
GROUP_COLUMN = "groupColumn"

# How a file that is not text begins: a zip file (.xlsx, .numbers), and an old
# Excel file (plotFences.errors.reasons.notCsvFile).
_SPREADSHEETS = (b"PK\x03\x04", b"\xd0\xcf\x11\xe0\xa1\xb1\x1a\xe1")


class NotBuilt(Exception):
    """The contract asks for something this module has no code for: a mark
    that said it waits was taken away before the code was written. Never a
    teacher's mistake."""


def rules(*keys):
    return contracts.section("shared-rules", "plotFences", *keys)


def _mark(rule: dict):
    """What a rule not built yet is marked with, or None: a line the owner has
    not answered (`awaits`), or one he has and no piece has built (`owed`)."""
    return rule.get("awaits") or rule.get("owed")


def plots_on_page(text: str) -> list:
    """The plots on one page, in order: [{"block" (from 1), "line" (the
    opening fence's), "body"}] (plotFences.fences)."""
    found = []
    for block in markdown_code.fenced_blocks_the_site_shows(text):
        if block["lang"] == LANGUAGE and not block["nested"]:
            found.append({"block": len(found) + 1, "line": block["line"], "body": block["body"]})
    return found


# ---- Numbers -------------------------------------------------------------------

def number(text: str):
    """The number `text` is, or None (plotFences.numbers)."""
    if len(text) > rules("numbers", "longest") or _NUMBER.fullmatch(text) is None:
        return None
    return Fraction(text.replace(TRUE_MINUS, "-"))


def probability(text: str):
    """The number `text` is as a probability, where a fraction such as 4/16 is
    one too, or None (plotFences.numbers.probability)."""
    parts = _FRACTION.fullmatch(text)
    if len(text) <= rules("numbers", "longest") and parts is not None:
        return Fraction(int(parts[1]), int(parts[2]))
    return number(text)


def _numbers(texts: list) -> list:
    found = []
    for text in texts:
        found.append(number(text))
    return found


def _wrong_with(text: str, kind: str):
    """The reason `text` cannot be used by this kind of plot, or None."""
    value = number(text)
    if value is None:
        return "notANumber"
    if kind == "stemleaf" and value < 0:
        return "negativeInStemAndLeaf"
    return None


# ---- Reading a block -------------------------------------------------------------

def read_block(body: str) -> dict:
    """
    One block as typed: {"type", "settings", "data", "problem", "awaits"}.
    Every number stays the text the teacher typed. `data` is None for a plot
    from a file, and whenever there is a problem. When `awaits` is not None
    the block is not to be drawn, and no problem is given.
    """
    settings, lines_of, problems, rows = _settings_and_rows(body)
    kinds = {}
    for item in rules("kinds"):
        kinds[item["type"]] = item
    kind = None
    if "type" not in settings:
        problems.append({"reason": "settingMissing", "line": None, "name": "type"})
    elif settings["type"].lower() in kinds:
        kind = settings["type"].lower()
    else:
        problems.append({"reason": "unknownKind", "line": lines_of["type"], "value": settings["type"]})

    block = {"type": kind, "settings": settings, "data": None, "problem": None, "awaits": None}
    block["awaits"] = _what_waits(kinds.get(kind), lines_of)
    if block["awaits"] is not None:
        return block
    if kind is not None and kind not in _DRAW:
        raise NotBuilt(f"plots.py has no code for a plot of the kind '{kind}'")

    problems.extend(_problems_with_settings(kind, settings, lines_of))
    data = None
    if kind is not None:
        for name in kinds[kind].get("needs", []):
            if name not in settings:
                problems.append({"reason": "settingMissing", "line": None, "name": name})
        if kinds[kind]["data"] == "none":
            if rows:
                problems.append({"reason": "dataNotUsed", "line": rows[0][0]})
        elif "file" in settings and _is_for("file", kind):
            if rows:
                problems.append({"reason": "dataAndFile", "line": rows[0][0]})
            if _stacked(settings) and GROUP_COLUMN not in settings:
                problems.append({"reason": "stackedNeedsGroups", "line": lines_of["stacked"]})
            for name in NEEDED_COLUMNS:
                if name not in settings and _is_for(name, kind):
                    problems.append({"reason": "settingMissing", "line": lines_of["file"], "name": name})
        elif _columns(kind, settings):
            for name in _columns(kind, settings):
                problems.append({"reason": "settingMissing", "line": lines_of[name], "name": "file"})
        elif not rows:
            problems.append({"reason": "noData", "line": None})
        else:
            data, wrong = _typed_data(kind, kinds[kind]["data"], rows, _names_of_bars(settings))
            problems.extend(wrong)
    if not problems and data is not None:
        problems.extend(_problems_with_all_of_it(kind, settings, data))

    block["problem"] = _first(problems)
    if block["problem"] is None:
        block["data"] = data
    return block


def _settings_and_rows(body: str):
    """
    (settings, lines_of, problems, rows): `lines_of` has the line of every
    setting written, one left empty too, which `settings` leaves out; `rows`
    is [(line, text)] of what is under the dashes. Capitals do not matter in a
    setting's name, and both dictionaries have it as the contract spells it
    (plotFences.onlyOneMeaning).
    """
    spelt = {}
    for setting in rules("settings"):
        spelt[setting["name"].lower()] = setting["name"]
    settings = {}
    lines_of = {}
    problems = []
    rows = []
    in_data = False
    for line, raw in enumerate(body.split("\n"), start=1):
        text = figures.js_trim(raw)
        if not text:
            continue
        if in_data:
            rows.append((line, text))
        elif text == "---":
            in_data = True
        elif ":" not in text:
            problems.append({"reason": "notASetting", "line": line})
        else:
            name, value = text.split(":", 1)
            name = figures.js_trim(name)
            value = figures.js_trim(value)
            if name.lower() not in spelt:
                problems.append({"reason": "unknownSetting", "line": line, "name": name})
                continue
            name = spelt[name.lower()]
            if name in lines_of:
                problems.append({"reason": "settingTwice", "line": line, "name": name})
            else:
                lines_of[name] = line
                if value:
                    settings[name] = value
    return settings, lines_of, problems, rows


def _what_waits(kind, lines_of: dict):
    """The line of plotFences.ruledNotBuilt this block waits for, or None. `kind` is
    the contract's entry, None when the block names no kind there is."""
    if kind is not None and _mark(kind) is not None:
        return _mark(kind)
    for setting in rules("settings"):
        if setting["name"] in lines_of and _mark(setting) is not None:
            return _mark(setting)
    return None


def _is_for(name: str, kind: str) -> bool:
    """Whether the setting `name` is one for this kind of plot."""
    for setting in rules("settings"):
        if setting["name"] == name:
            return setting["for"] == "all" or kind in setting["for"]
    raise NotBuilt(f"plotFences.settings has no '{name}'")


def _stacked(settings: dict) -> bool:
    return settings.get("stacked", "").lower() == "yes"


def _columns(kind: str, settings: dict) -> list:
    """The settings that name a column of the file, in the order of their
    lines, leaving out any this kind of plot does not take."""
    found = []
    for name in settings:
        if name in (*NEEDED_COLUMNS, GROUP_COLUMN) and _is_for(name, kind):
            found.append(name)
    return found


def _problems_with_settings(kind, settings: dict, lines_of: dict) -> list:
    problems = []
    for setting in rules("settings"):
        name = setting["name"]
        if name not in settings:
            continue
        if kind is not None and not _is_for(name, kind):
            problems.append({"reason": "settingNotForThisKind", "line": lines_of[name], "name": name})
        elif name == "bars" and len(_names_of_bars(settings)) > _most_bars():
            problems.append({"reason": "tooManyBars", "line": lines_of[name], "name": name,
                             "value": str(len(_names_of_bars(settings)))})
        elif not _is_a_value(setting["value"], settings[name]):
            problems.append({"reason": "badValue", "line": lines_of[name], "name": name, "value": settings[name]})
    return problems


def _is_a_value(allowed, text: str) -> bool:
    """`allowed` is the contract's: a list of words, or what it must be."""
    if isinstance(allowed, list):
        return text.lower() in allowed
    if allowed in ("text", "names with commas between them"):
        return True
    if allowed == "number":
        return number(text) is not None
    if allowed == "number to number, below number, or above number":
        return _shaded(text) is not None
    if allowed == "number above 0":
        value = number(text)
        return value is not None and value > 0
    raise NotBuilt(f"plots.py cannot check a value that is a '{allowed}'")


def _shaded(text: str):
    """[from, to] of what `shade:` says, None at an end that runs on: "24 to
    38", either way round, "below 24" or "above 38". None when it says none of
    these."""
    words = text.lower().split()
    if len(words) == 3 and words[1] == "to":
        ends = _numbers([words[0], words[2]])
        return None if None in ends else sorted(ends)
    if len(words) == 2 and words[0] in ("below", "above"):
        end = number(words[1])
        if end is not None:
            return [None, end] if words[0] == "below" else [end, None]
    return None


def _first(problems: list):
    """The one mistake that is said (plotFences.errors): the first by line, one
    with no line after them all, and then in the order of `reasons`."""
    order = []
    for error in rules("errors", "reasons"):
        order.append(error["reason"])

    def place(problem):
        has_no_line = problem["line"] is None
        return has_no_line, problem["line"] or 0, order.index(problem["reason"])

    if not problems:
        return None
    return min(problems, key=place)


def _problems_with_all_of_it(kind: str, settings: dict, data: dict) -> list:
    """What can be wrong with the data only when all of it is seen, typed or
    from a file."""
    if _needs_a_line(kind, settings) and best_fit(_points(data["pairs"])) is None:
        return [{"reason": "sameAcross", "line": None}]
    return _too_many_parts(kind, settings, data)


def _too_many_parts(kind: str, settings: dict, data: dict) -> list:
    """
    The mistake `tooManyParts`, or nothing (plotFences.limits). The bars or
    the stems are counted here, BEFORE any is made: one lost comma can ask for
    millions, and no clock is kept on the arithmetic.
    """
    if kind == "histogram":
        values = _numbers(data["numbers"])
        first, last = _ends_of_bars(values, _interval(settings, values))
    elif kind == "stemleaf":
        first, last = _ends_of_stems(data["numbers"])
    else:
        return []
    how_many = last - first + 1
    if how_many <= rules("limits", "most"):
        return []
    return [{"reason": "tooManyParts", "line": None, "value": str(how_many)}]


def _most_bars() -> int:
    """How many bars a group may have: as many as can be told apart."""
    return rules("twoGroups", "mostBars", "most")


def _too_many_answers(data: dict, line: int) -> list:
    """The mistake `tooManyBars` in a file with a column of groups, or nothing.
    `line` is the line that names the column of answers."""
    if "groups" not in data or "words" not in data["groups"][0]:
        return []
    names, _ = _counted_in_groups(data["groups"])
    if len(names) <= _most_bars():
        return []
    return [{"reason": "tooManyBars", "line": line, "value": str(len(names))}]


def _names_of_bars(settings: dict):
    """What `bars:` names, or None for one set of bars (plotFences.twoGroups)."""
    return _cells(settings["bars"]) if "bars" in settings else None


def _typed_data(kind: str, shape: str, rows: list, names_of_bars=None):
    """(data, problems) of what is under the dashes (plotFences.dataShapes)."""
    problems = []
    if shape == "numbers":
        found = []
        for line, text in rows:
            found.extend(_list_of_numbers(text, line, kind, problems))
        return {"numbers": found}, problems
    if shape == "groups":
        groups = []
        for line, text in rows:
            name = None
            if ":" in text:
                name, text = text.rsplit(":", 1)
                name = figures.js_trim(name) or None
            groups.append({"name": name, "numbers": _list_of_numbers(text, line, kind, problems)})
        return {"groups": groups}, problems
    if shape == "pairs":
        pairs = []
        for line, text in rows:
            pair = _cells(text)
            if len(pair) != 2 or pair[1] == "":
                problems.append({"reason": "notAPair", "line": line})
                continue
            _check(pair, line, kind, problems)
            pairs.append(pair)
        return {"pairs": pairs}, problems
    if shape == "heights":
        heights = []
        for line, text in rows:
            named = _name_and_rest(text, line, problems)
            if named is None:
                continue
            name, rest = named
            numbers = _list_of_numbers(rest, line, kind, problems)
            mistake = {"line": line, "name": name, "value": str(len(numbers))}
            if names_of_bars is None and len(numbers) > 1:
                problems.append(dict(mistake, reason="barsNotNamed"))
            elif names_of_bars is not None and len(numbers) != len(names_of_bars):
                problems.append(dict(mistake, reason="barsDoNotMatch"))
            heights.append({"name": name, "numbers": numbers})
        return {"heights": heights}, problems
    if shape == "chances":
        chances = []
        for line, text in rows:
            named = _name_and_rest(text, line, problems)
            if named is None:
                continue
            for part, value in zip(named, (number(named[0]), probability(named[1]))):
                if value is None:
                    problems.append({"reason": "notANumber", "line": line, "value": part})
                    break
            chances.append(named)
        return {"chances": chances}, problems
    raise NotBuilt(f"plots.py cannot read data of the shape '{shape}'")


def _name_and_rest(text: str, line: int, problems: list):
    """[what comes before the last colon, what comes after it] of a line that
    is a bar, or None and the mistake noted when either is missing."""
    name, _, rest = text.rpartition(":")
    parts = [figures.js_trim(name), figures.js_trim(rest)]
    if "" in parts:
        problems.append({"reason": "notABar", "line": line})
        return None
    return parts


def _cells(text: str) -> list:
    cells = []
    for cell in text.split(","):
        cells.append(figures.js_trim(cell))
    return cells


def _list_of_numbers(text: str, line: int, kind: str, problems: list) -> list:
    cells = _cells(text)
    if len(cells) > 1 and cells[-1] == "":
        # A comma at the end of a line is allowed.
        cells.pop()
    _check(cells, line, kind, problems)
    return cells


def _check(cells: list, line: int, kind: str, problems: list):
    """Notes the first of `cells` that cannot be used."""
    for cell in cells:
        reason = _wrong_with(cell, kind)
        if reason is not None:
            problems.append({"reason": reason, "line": line, "value": cell})
            return


# ---- Reading a file ----------------------------------------------------------------

def find_file(value: str, page_path: str, content_root, off_the_website=()):
    """
    Where `file:` leads (plotFences.file.where): (the folder it was found
    under, its path there), or None. A file the site never publishes is found
    too: only its numbers are used. The build has no copy of what the teacher
    left off the website, so that is looked for in the teacher's own folders:
    `off_the_website` is [(folder, the names at its top that were left off)].
    """
    found = geogebra.find_in_content(value, page_path, content_root, in_media=False)
    if found is not None:
        return content_root, found
    for folder, names in off_the_website:
        found = geogebra.find_in_content(value, page_path, folder, in_media=False)
        if found is not None and found.split("/")[0] in names:
            return folder, found
    found = geogebra.find_in_content(value, page_path, content_root)
    return None if found is None else (content_root, found)


def _text_of(raw: bytes) -> str:
    """The words of a CSV file, whatever its encoding (plotFences.file.olderText)."""
    if raw.startswith((codecs.BOM_UTF16_LE, codecs.BOM_UTF16_BE)):
        return raw.decode("utf-16", errors="replace")
    try:
        # "utf-8-sig" leaves out the mark Excel puts first.
        return raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        # Five bytes have no letter in Windows-1252, and Python would stop there.
        return raw.decode("windows-1252", errors="replace")


def read_columns(raw: bytes, columns: dict, kind: str):
    """
    The columns of a CSV file that a plot uses (plotFences.file): (rows,
    problem, about). `columns` is {setting: the word at the top}, in the order
    of the block's lines, so that the first mistake found is the first by line.

    `rows` is [{setting: cell}], each cell the file's own text. A row with
    nothing in one of the columns is left out WHOLE, so what stands together
    in the file stays together. With a `problem`, `rows` is None and `about`
    is the setting whose line the mistake is on. Rows are counted from 1, the
    names of the columns being row 1.
    """
    rows = []
    names = []
    seen = set()
    # Strict: otherwise a quotation mark that is never closed takes every row
    # after it into one cell, and the plot is drawn without them.
    reader = csv.reader(io.StringIO(_text_of(raw), newline=""), strict=True)
    row_number = 0
    while True:
        row_number += 1
        try:
            row = next(reader)
        except StopIteration:
            break
        except csv.Error:
            return None, {"reason": "quotationMarkInFile", "fileRow": row_number}, "file"
        cells = []
        for cell in row:
            cells.append(figures.js_trim(cell))
        if row_number == 1:
            names = cells
            if not set(columns.values()) <= set(names):
                break
            continue
        used = {}
        for setting, column in columns.items():
            place = names.index(column)
            cell = cells[place] if place < len(cells) else ""
            if cell:
                used[setting] = cell
        seen.update(used)
        if len(used) < len(columns):
            continue
        for setting, cell in used.items():
            reason = None if _holds_words(setting, kind) else _wrong_with(cell, kind)
            if reason is not None:
                # Never the cell: it may be a student's name (ruling 239.1).
                return None, {"reason": reason, "fileRow": row_number}, setting
        rows.append(used)
    for setting, column in columns.items():
        if column not in names:
            return None, {"reason": "columnNotFound", "value": column}, setting
    if not rows:
        for setting in columns:
            if setting not in seen:
                return None, {"reason": "noData"}, setting
        return None, {"reason": "noData"}, next(iter(columns))
    return rows, None, None


def _holds_words(setting: str, kind: str) -> bool:
    """Whether the column this setting names is one of words, not numbers."""
    return setting == GROUP_COLUMN or kind == "bar"


def _data_of(kind: str, rows: list) -> dict:
    """What read_columns found, in the shape typed data has. A bar chart has
    "words" in place of "numbers", as they stand in the column, for they are
    what is shown; with a column of groups, each group has its own."""
    if kind in ("scatter", "residuals"):
        pairs = []
        for row in rows:
            pairs.append([row["xColumn"], row["yColumn"]])
        return {"pairs": pairs}
    held = "words" if kind == "bar" else "numbers"
    if kind == "boxplot" or (rows and GROUP_COLUMN in rows[0]):
        cells_of = {}
        for row in rows:
            cells_of.setdefault(row.get(GROUP_COLUMN), []).append(row["column"])
        groups = []
        for name, cells in cells_of.items():
            groups.append({"name": name, held: cells})
        return {"groups": groups}
    found = []
    for row in rows:
        found.append(row["column"])
    return {held: found}


# ---- The arithmetic ------------------------------------------------------------------
# Each function takes numbers as fractions and answers fractions.

def _ends_of_bars(values: list, interval: Fraction):
    """Which intervals the first and the last bar are, counted from 0."""
    return math.floor(min(values) / interval), math.floor(max(values) / interval)


def round_interval(values: list) -> Fraction:
    """The interval Plantoir picks: the smallest of 1, 2 or 5 times a power of
    ten that needs ten bars or fewer, and 1 when all the numbers are equal
    (plotFences.histogram.noInterval)."""
    spread = max(values) - min(values)
    if spread == 0:
        return Fraction(1)
    # Well under what is needed, so a rounded logarithm does no harm.
    power = math.floor(math.log10(spread)) - 2
    while True:
        for step in (1, 2, 5):
            interval = step * Fraction(10) ** power
            first, last = _ends_of_bars(values, interval)
            if last - first + 1 <= 10:
                return interval
        power += 1


def bars(values: list, interval: Fraction):
    """(where the first bar starts, how many numbers each bar holds). A number
    on an edge is in the bar that starts there (plotFences.histogram)."""
    first, last = _ends_of_bars(values, interval)
    counts = [0] * (last - first + 1)
    for value in values:
        counts[math.floor(value / interval) - first] += 1
    return first * interval, counts


def polygon(values: list, interval: Fraction) -> list:
    """[[x, how many]] of a frequency polygon: the middle of the top of each
    bar, and 0 in the middle of the empty interval at each end
    (plotFences.histogram.polygon)."""
    start, counts = bars(values, interval)
    points = []
    middle = start - interval / 2
    for count in [0, *counts, 0]:
        points.append([middle, count])
        middle += interval
    return points


def median(ordered: list) -> Fraction:
    middle = len(ordered) // 2
    if len(ordered) % 2 == 1:
        return ordered[middle]
    return (ordered[middle - 1] + ordered[middle]) / 2


def box(values: list, outliers: str) -> dict:
    """The numbers of one box plot (plotFences.boxPlot). `outliers` is the
    setting: "no" runs the lines to the lowest and highest numbers."""
    ordered = sorted(values)
    half = len(ordered) // 2
    if half == 0:
        q1 = ordered[0]
        q3 = ordered[0]
    else:
        # With an odd count the middle number is in neither half (232.7).
        q1 = median(ordered[:half])
        q3 = median(ordered[-half:])
    reach = Fraction(3, 2) * (q3 - q1)
    lowest_allowed = q1 - reach
    highest_allowed = q3 + reach
    reached = []
    apart = []
    for value in ordered:
        # One exactly on the limit is not an outlier (232.8).
        if outliers == "no" or lowest_allowed <= value <= highest_allowed:
            reached.append(value)
        else:
            apart.append(value)
    return {
        "q1": q1, "median": median(ordered), "q3": q3,
        "fences": [lowest_allowed, highest_allowed],
        "whiskers": [reached[0], reached[-1]],
        "outliers": apart,
    }


def best_fit(points: list):
    """(slope, intercept) of the line of best fit, or None when every point has
    the same first number (plotFences.bestFit)."""
    mean_x = Fraction(sum(x for x, _ in points), len(points))
    mean_y = Fraction(sum(y for _, y in points), len(points))
    across = Fraction(0)
    together = Fraction(0)
    for x, y in points:
        across += (x - mean_x) ** 2
        together += (x - mean_x) * (y - mean_y)
    if across == 0:
        return None
    slope = together / across
    return slope, mean_y - slope * mean_x


def ends_of_the_line(points: list, slope: Fraction, intercept: Fraction) -> list:
    """The two ends [x, y] of the line of best fit: past the lowest and the
    highest first number by a twentieth of the distance between them
    (plotFences.bestFit.ends)."""
    across = [x for x, _ in points]
    past = (max(across) - min(across)) / 20
    ends = []
    for x in (min(across) - past, max(across) + past):
        ends.append([x, slope * x + intercept])
    return ends


def residuals(points: list) -> list:
    """[(x, how far the point is above the line of best fit)]."""
    slope, intercept = best_fit(points)
    found = []
    for x, y in points:
        found.append((x, y - (slope * x + intercept)))
    return found


def stacks(values: list) -> list:
    """[[number, how many]], from the lowest (plotFences.dotPlot)."""
    counts = {}
    for value in values:
        counts[value] = counts.get(value, 0) + 1
    found = []
    for value in sorted(counts):
        found.append([value, counts[value]])
    return found


def _decimal_places(texts: list) -> int:
    places = 0
    for text in texts:
        if "." in text:
            places = max(places, len(text.split(".")[1]))
    return places


def _ends_of_stems(texts: list):
    """The first stem and the last."""
    values = _numbers(texts)
    scale = 10 ** _decimal_places(texts)
    return int(min(values) * scale) // 10, int(max(values) * scale) // 10


def stems(texts: list) -> list:
    """[[stem, [leaves]]], an empty stem too (plotFences.stemAndLeaf). Takes
    the numbers as typed, because their decimal places decide the leaf."""
    places = _decimal_places(texts)
    leaves_of = {}
    for text in texts:
        whole = int(number(text) * 10 ** places)
        leaves_of.setdefault(whole // 10, []).append(whole % 10)
    found = []
    first, last = _ends_of_stems(texts)
    for stem in range(first, last + 1):
        found.append([stem, sorted(leaves_of.get(stem, []))])
    return found


def first_leaf(texts: list) -> list:
    """[stem, leaf, the number they mean] of the first leaf there is, for the
    key (plotFences.stemAndLeaf.key). The number is text, with the decimal
    places every number was taken to."""
    places = _decimal_places(texts)
    # The first stem always has a leaf: it is the lowest number's.
    stem, leaves = stems(texts)[0]
    digits = str(stem * 10 + leaves[0])
    if places:
        digits = digits.rjust(places + 1, "0")
        digits = digits[:-places] + "." + digits[-places:]
    return [stem, leaves[0], digits]


# ---- What is handed to the drawing step ----------------------------------------------

def _points(pairs: list) -> list:
    points = []
    for across, up in pairs:
        points.append((number(across), number(up)))
    return points


def _needs_a_line(kind: str, settings: dict) -> bool:
    return kind == "residuals" or (kind == "scatter" and "line" in settings)


def _interval(settings: dict, values: list) -> Fraction:
    return number(settings["interval"]) if "interval" in settings else round_interval(values)


def _draw_histogram(settings: dict, data: dict) -> dict:
    """{"interval", "bars": [{"from", "to", "count"}], "polygon"}, an empty bar
    too. `polygon` is the points to join in place of the bars, or None."""
    values = _numbers(data["numbers"])
    interval = _interval(settings, values)
    start, counts = bars(values, interval)
    found = []
    for index, count in enumerate(counts):
        left = start + index * interval
        found.append({"from": left, "to": left + interval, "count": count})
    joined = polygon(values, interval) if _word(settings, "polygon") == "yes" else None
    return {"interval": interval, "bars": found, "polygon": joined}


def _draw_boxplot(settings: dict, data: dict) -> dict:
    """{"boxes": [{"name" (or None), "q1", "median", "q3", "fences",
    "whiskers", "outliers"}]}, the first at the top. `fences` are the limits
    an outlier is past, and are not drawn."""
    outliers = _word(settings, "outliers")
    boxes = []
    for group in data["groups"]:
        found = {"name": group["name"]}
        found.update(box(_numbers(group["numbers"]), outliers))
        boxes.append(found)
    return {"boxes": boxes}


def _draw_scatter(settings: dict, data: dict) -> dict:
    """{"points": [[x, y]], "line": {"slope", "intercept", "from", "to"} or
    None}. `from` and `to` are the line's two ends, each [x, y]."""
    points = _points(data["pairs"])
    line = None
    if _needs_a_line("scatter", settings):
        slope, intercept = best_fit(points)
        start, end = ends_of_the_line(points, slope, intercept)
        line = {"slope": slope, "intercept": intercept, "from": start, "to": end}
    return {"points": points, "line": line}


def _draw_residuals(settings: dict, data: dict) -> dict:
    """{"points": [[x, residual]]}."""
    return {"points": residuals(_points(data["pairs"]))}


def _draw_dotplot(settings: dict, data: dict) -> dict:
    """{"stacks": [[number, how many]]}."""
    return {"stacks": stacks(_numbers(data["numbers"]))}


def _draw_stemleaf(settings: dict, data: dict) -> dict:
    """{"stems": [[stem, [leaves]]], "key"}, the key in its finished words."""
    stem, leaf, means = first_leaf(data["numbers"])
    words = rules("stemAndLeaf", "key", "words" if "unit" in settings else "wordsWithNoUnit")
    return {"stems": stems(data["numbers"]),
            "key": words.format(stem=stem, leaf=leaf, number=means, unit=settings.get("unit"))}


def _counted(words: list) -> list:
    """A bar for each different word, as high as the times it stands in the
    file, in the shape of bars that were typed."""
    counts = {}
    for word in words:
        counts[word] = counts.get(word, 0) + 1
    found = []
    for word, count in counts.items():
        found.append({"name": word, "numbers": [str(count)]})
    return found


def _counted_in_groups(groups: list):
    """(the different words of all the groups, in the order given; for each
    group a count for every one of them), in the shape of groups that were
    typed (plotFences.twoGroups.fromAFile)."""
    names = []
    for group in groups:
        for word in group["words"]:
            if word not in names:
                names.append(word)
    found = []
    for group in groups:
        counts = [str(group["words"].count(name)) for name in names]
        found.append({"name": group["name"], "numbers": counts})
    return names, found


def _draw_bar(settings: dict, data: dict) -> dict:
    """{"names", "stacked", "groups": [{"name", "heights"}]}, in the order
    typed, or in which the words of a file first come. `names` is None for one
    set of bars, where each group is a bar.
    Stacked, the heights are percents of the group's own total."""
    stacked = _word(settings, "stacked") == "yes"
    names = _names_of_bars(settings)
    if "groups" in data:
        if names is not None:
            # The file names the bars, and no sentence says so yet.
            raise NotBuilt("bars: with two groups from a file")
        names, typed = _counted_in_groups(data["groups"])
    else:
        typed = _counted(data["words"]) if "words" in data else data["heights"]
    groups = []
    for group in typed:
        heights = _numbers(group["numbers"])
        if stacked:
            total = sum(heights)
            heights = [100 * height / total for height in heights]
        groups.append({"name": group["name"], "heights": heights})
    return {"names": names, "stacked": stacked, "groups": groups}


def _draw_probability(settings: dict, data: dict) -> dict:
    """{"bars": [{"value", "from", "to", "height"}]}, in the order typed. Each
    is as wide as the two nearest values are apart, and 1 for a single value."""
    values = sorted(set(_numbers([value for value, _ in data["chances"]])))
    width = min((after - before for before, after in zip(values, values[1:])), default=Fraction(1))
    found = []
    for typed_value, chance in data["chances"]:
        value = number(typed_value)
        found.append({"value": value, "from": value - width / 2, "to": value + width / 2,
                      "height": probability(chance)})
    return {"bars": found}


def _draw_normal(settings: dict, data) -> dict:
    """{"mean", "standardDeviation", "shade"}: `shade` is [from, to], None at
    an end that runs on, or None when nothing is shaded."""
    return {"mean": number(settings["mean"]), "standardDeviation": number(settings["standard deviation"]),
            "shade": _shaded(settings["shade"]) if "shade" in settings else None}


_DRAW = {
    "histogram": _draw_histogram,
    "boxplot": _draw_boxplot,
    "scatter": _draw_scatter,
    "residuals": _draw_residuals,
    "dotplot": _draw_dotplot,
    "stemleaf": _draw_stemleaf,
    "normal": _draw_normal,
    "bar": _draw_bar,
    "probability": _draw_probability,
}


def _word(settings: dict, name: str):
    """What a setting that takes a word from a list says, or the contract's
    default when it is not given."""
    if name in settings:
        return settings[name].lower()
    for setting in rules("settings"):
        if setting["name"] == name:
            return setting["default"]
    raise NotBuilt(f"plotFences.settings has no '{name}'")


def _table(kind: str, settings: dict, data):
    """What the Data line opens to, as typed, or None when it is hidden or
    there is no data (plotFences.dataLine): {"header", "rows"}. A heading with no label is
    None, and a list of numbers is one cell."""
    if data is None or _word(settings, "data") == "hide":
        return None
    across = settings.get("xLabel")
    if "numbers" in data:
        return {"header": [across], "rows": [[", ".join(data["numbers"])]]}
    if "words" in data:
        # Never the counts: they may be the question.
        return {"header": [across], "rows": [[", ".join(data["words"])]]}
    if "pairs" in data:
        # A residual plot's yLabel must never stand over the numbers typed:
        # they are not residuals.
        up = None if kind == "residuals" else settings.get("yLabel")
        return {"header": [across, up], "rows": data["pairs"]}
    if "chances" in data:
        return {"header": [across, settings.get("yLabel")], "rows": data["chances"]}
    if "heights" in data:
        rows = []
        for bar in data["heights"]:
            rows.append([bar["name"], *bar["numbers"]])
        return {"header": [across, *(_names_of_bars(settings) or [settings.get("yLabel")])], "rows": rows}
    has_names = False
    for group in data["groups"]:
        if group["name"] is not None:
            has_names = True
    rows = []
    for group in data["groups"]:
        numbers = ", ".join(group["words"] if "words" in group else group["numbers"])
        rows.append([group["name"], numbers] if has_names else [numbers])
    return {"header": [None, across] if has_names else [across], "rows": rows}


def _plain(value):
    """`value` with every fraction made an ordinary number."""
    if isinstance(value, Fraction):
        return int(value) if value.denominator == 1 else float(value)
    if isinstance(value, dict):
        plain = {}
        for key, item in value.items():
            plain[key] = _plain(item)
        return plain
    if isinstance(value, (list, tuple)):
        plain = []
        for item in value:
            plain.append(_plain(item))
        return plain
    return value


def work_out(body: str, page_path: str, content_root, off_the_website=()) -> dict:
    """
    One block's finished numbers, its mistake, or what it waits for: the three
    answers at the top of this file. `page_path` is the page's place under
    `content_root`, the folder a `file:` is looked for in; `off_the_website`
    is find_file's.
    """
    block = read_block(body)
    kind = block["type"]
    settings = block["settings"]
    data = block["data"]
    if block["awaits"] is not None:
        return {"state": "waits", "awaits": block["awaits"], "body": body}
    if block["problem"] is not None:
        return {"state": "mistake", "type": kind, "problem": block["problem"], "settings": settings}

    file = None
    if "file" in settings:
        file, rows, problem = _from_the_file(block, body, page_path, content_root, off_the_website)
        if problem is None:
            data = _data_of(kind, rows)
            answers_line = _settings_and_rows(body)[1].get("column")
            problem = _first(_problems_with_all_of_it(kind, settings, data) + _too_many_answers(data, answers_line))
        if problem is not None:
            return {"state": "mistake", "type": kind, "problem": problem, "settings": settings}

    return {
        "state": "plot",
        "type": kind,
        "title": settings.get("title"),
        "xLabel": settings.get("xLabel"),
        "yLabel": settings.get("yLabel"),
        "file": file,
        "settings": settings,
        "data": data,
        "drawn": _plain(_DRAW[kind](settings, data)),
        "table": _table(kind, settings, data),
    }


def _from_the_file(block: dict, body: str, page_path: str, content_root, off_the_website):
    """(where the file was found, read_columns' rows, the mistake with its
    line in the block)."""
    settings = block["settings"]
    lines_of = _settings_and_rows(body)[1]
    not_found = {"reason": "fileNotFound", "line": lines_of["file"], "value": settings["file"]}
    place = find_file(settings["file"], page_path, content_root, off_the_website)
    if place is None:
        return None, None, not_found
    folder, found = place
    try:
        raw = Path(folder, found).read_bytes()
    except OSError:
        return None, None, not_found
    # Before it is read as text: in Windows-1252 every file is text.
    if raw.startswith(_SPREADSHEETS):
        return found, None, {"reason": "notCsvFile", "line": lines_of["file"], "value": settings["file"]}
    columns = {}
    for name in _columns(block["type"], settings):
        columns[name] = settings[name]
    rows, problem, about = read_columns(raw, columns, block["type"])
    if problem is not None:
        problem["line"] = lines_of[about]
    return found, rows, problem
