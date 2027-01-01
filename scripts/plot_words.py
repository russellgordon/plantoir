#!/usr/bin/env python3
"""
What is said of a statistical plot (#1093): to a teacher, why one was not
drawn, and to a student who cannot see one, what it shows.

* `sentence` is the end of a row on the Problems tab and of the build's own
  `plantoir: error:` line: what is wrong, a dash, what to do.
* `description` is what a screen reader reads in place of the picture: the
  teacher's `alt:` line, or the kind, the labels, how many values, and the
  lowest and the highest. Never the median, an outlier or the height of a bar:
  those may be the question the teacher is asking.

No sentence is written here. They are in contracts/shared-rules.json ->
plotFences, `errors` and `description`, and scripts/test_plots_contract.py runs
every one of them through `words_for` and `description`. Values go in with
`site_health.filled`, in one pass, so braces a teacher typed stay as typed.
"""

from decimal import Decimal

import contracts
import plots
from site_health import filled


# ---- Why a plot was not drawn ------------------------------------------------------

def words_for(reason: str, facts: dict):
    """
    The sentence for `reason`, or None when the owner has not given one
    (`awaits`). `facts` are the ones named in plotFences.errors.saying; the
    first of the reason's sentences whose `if` holds is said.
    """
    for entry in plots.rules("errors", "reasons"):
        if entry["reason"] != reason:
            continue
        one = first_that_holds(entry["words"], facts)
        if one is None or one["words"] is None:
            return None
        return filled(one["words"], as_shown(reason, facts))
    return None


def first_that_holds(rows, facts: dict):
    """The first of `rows` whose `if` holds, or None: a reason's sentences,
    or its parts for the Problems tab (sectionProblems.problemParts.plotRows,
    where a reason with one row has it without a list)."""
    for one in rows if isinstance(rows, list) else [rows]:
        if _holds(one.get("if", {}), facts):
            return one
    return None


def as_shown(reason: str, facts: dict) -> dict:
    """`facts` as they are filled in: {value} of tooManyParts has commas."""
    shown = dict(facts)
    if reason == "tooManyParts":
        shown["value"] = f"{int(facts['value']):,}"
    return shown


def _holds(conditions: dict, facts: dict) -> bool:
    for name, wanted in conditions.items():
        fact = facts.get(name)
        if wanted is True:
            if fact is None:
                return False
        elif isinstance(wanted, list):
            if fact not in wanted:
                return False
        elif fact != wanted:
            return False
    return True


def facts_of(worked: dict, body: str) -> dict:
    """The facts of plotFences.errors.saying, for the mistake `plots.work_out`
    answered for the block `body`."""
    settings = worked["settings"]
    problem = worked["problem"]
    facts = {}
    for name in ("name", "value", "fileRow"):
        if problem.get(name) is not None:
            facts[name] = problem[name]
    for name in ("file", "bars", "interval"):
        if name in settings:
            facts[name] = settings[name]
    if "bars" in settings:
        facts["barCount"] = len(settings["bars"].split(","))
    if worked["type"] is not None:
        facts["kind"] = plots.rules("errors", "kindNames")[worked["type"]]
    named_by = _setting_with_the_mistake(settings, problem, body)
    if named_by is not None:
        facts["column"] = settings[named_by]
        if plots._holds_words(named_by, worked["type"]):
            facts["holds"] = "words"
    return facts


def sentence(worked: dict, body: str):
    """The sentence for the mistake `plots.work_out` answered for the block
    `body`, or None when there is none yet."""
    return words_for(worked["problem"]["reason"], facts_of(worked, body))


def _setting_with_the_mistake(settings: dict, problem: dict, body: str):
    """The setting on the block's line with the mistake, when it names a
    column, or None."""
    lines_of = plots._settings_and_rows(body)[1]
    for name in ("column", "xColumn", "yColumn", "groupColumn"):
        if name in settings and lines_of[name] == problem["line"]:
            return name
    return None


def engine_facts() -> dict:
    """The facts when nothing is wrong with the block and the plot could not
    be drawn all the same."""
    return {"seconds": contracts.section("shared-rules", "figureFences", "timing", "perDiagramSeconds")}


# ---- What a screen reader says -------------------------------------------------------

def needs_the_axes(worked: dict) -> bool:
    """Whether `description` reads its `axes`: the numbers are hidden, and the
    teacher wrote no description."""
    return "alt" not in worked["settings"] and plots._word(worked["settings"], "data") == "hide"


def description(worked: dict, axes) -> str:
    """
    What a screen reader says of a plot `plots.work_out` answered. `axes` is
    plot_drawing.axes(worked), or None when `needs_the_axes` says no.
    """
    settings = worked["settings"]
    if "alt" in settings:
        return settings["alt"]
    kind = worked["type"]
    if kind == "histogram" and plots._word(settings, "polygon") == "yes":
        kind = "polygon"
    beginning = plots.rules("description", "kinds")[kind]
    if worked["title"] is not None:
        beginning += ": " + worked["title"]
    said = [beginning]
    if needs_the_axes(worked):
        said.extend(_written_along_the_axes(worked, axes))
    else:
        words = _parts(kind)
        for part, facts in _FACTS[kind](worked):
            # A part goes when its label, or what it counts, was not given.
            if None not in facts.values():
                said.append(_counted(words[part], facts))
    # A title that is a question has its own mark at the end.
    return " ".join(words if words.endswith((".", "?", "!")) else words + "." for words in said)


def _counted(words: str, facts: dict) -> str:
    """`words` with its facts filled in, and of one thing: 1 value, 1 bar."""
    if facts.get("count") == 1:
        for of_many, of_one in plots.rules("description", "whenThereIsOne", "words"):
            words = words.replace(of_many, of_one)
    return filled(words, facts)


def _parts(kind: str) -> list:
    for kinds, words in plots.rules("description", "parts").items():
        if kind in kinds.split(", "):
            return words
    raise plots.NotBuilt(f"plotFences.description.parts has no '{kind}'")


def _written_along_the_axes(worked: dict, axes: dict) -> list:
    """With `data: hide`: each label, from the first number written on its axis
    to the last, or the label alone where no numbers are written; then the
    names that are written along an axis."""
    words = plots.rules("description", "whenHidden", "parts")
    said = []
    for channel, label in (("x", "xLabel"), ("y", "yLabel")):
        if worked[label] is None:
            continue
        if axes[channel] is None:
            said.append(filled(words["withNoNumbers"], {"label": worked[label]}))
        else:
            first, last = axes[channel]
            said.append(filled(words["withNumbers"], {"label": worked[label], "first": _written(first),
                                                      "last": _written(last)}))
    names = []
    if worked["type"] in ("bar", "boxplot"):
        for one in worked["drawn"]["groups" if worked["type"] == "bar" else "boxes"]:
            names.append(one["name"])
    if names and None not in names:
        called = "boxes"
        if worked["type"] == "bar":
            called = "groups" if _is_side_by_side(worked) else "bars"
        said.append(_counted(words[called], {"count": len(names), "names": ", ".join(names)}))
    return said


def _is_side_by_side(worked: dict) -> bool:
    return worked["drawn"]["names"] is not None and not worked["drawn"]["stacked"]


def _written(value) -> str:
    """A number in ordinary digits: 0.00001 and never 1e-05."""
    return format(Decimal(repr(value)), "f")


def _count_and_ends(numbers: list) -> dict:
    """How many numbers, the lowest and the highest, as typed."""
    return {"count": len(numbers), "lowest": min(numbers, key=plots.number),
            "highest": max(numbers, key=plots.number)}


# Each function below answers [(which of the kind's `parts`, what fills it)].

def _of_numbers(worked: dict) -> list:
    return [(0, {"xLabel": worked["xLabel"]}), (1, _count_and_ends(worked["data"]["numbers"]))]


def _of_boxes(worked: dict) -> list:
    found = [(0, {"xLabel": worked["xLabel"]})]
    for group in worked["data"]["groups"]:
        facts = _count_and_ends(group["numbers"])
        if group["name"] is None:
            found.append((2, facts))
        else:
            found.append((1, dict(facts, name=group["name"])))
    return found


def _across_and_up(worked: dict):
    across = []
    up = []
    for x, y in worked["data"]["pairs"]:
        across.append(x)
        up.append(y)
    return across, up


def _of_points(worked: dict) -> list:
    across, up = _across_and_up(worked)
    how_many = 3 if worked["drawn"]["line"] is None else 2
    return [(0, dict(_count_and_ends(across), xLabel=worked["xLabel"])),
            (1, dict(_count_and_ends(up), yLabel=worked["yLabel"])),
            (how_many, {"count": len(across)})]


def _of_residuals(worked: dict) -> list:
    # The numbers typed are not the residuals, so they never follow yLabel.
    across, _ = _across_and_up(worked)
    return [(0, dict(_count_and_ends(across), xLabel=worked["xLabel"])),
            (1, {"yLabel": worked["yLabel"]}), (2, {"count": len(across)})]


def _of_a_curve(worked: dict) -> list:
    found = [(0, {"xLabel": worked["xLabel"]})]
    if "shade" in worked["settings"]:
        typed = worked["settings"]["shade"].split()
        if len(typed) == 3:
            first, last = sorted([typed[0], typed[2]], key=plots.number)
            found.append((1, {"from": first, "to": last}))
        else:
            found.append((2 if typed[0].lower() == "below" else 3, {"number": typed[1]}))
    return found


def _of_bars(worked: dict) -> list:
    """The names under the plot, and of two groups the names in the key too."""
    names = []
    for bar in worked["drawn"]["groups"]:
        names.append(bar["name"])
    found = [(0, {"yLabel": worked["yLabel"]}),
             (2 if _is_side_by_side(worked) else 1, {"count": len(names), "names": ", ".join(names)})]
    in_each = worked["drawn"]["names"]
    if in_each is not None:
        found.append((4 if worked["drawn"]["stacked"] else 3, {"count": len(in_each), "bars": ", ".join(in_each)}))
    return found


def _of_chances(worked: dict) -> list:
    values = []
    for value, _ in worked["data"]["chances"]:
        values.append(value)
    return [(0, dict(_count_and_ends(values), xLabel=worked["xLabel"])), (1, {"yLabel": worked["yLabel"]})]


_FACTS = {
    "histogram": _of_numbers,
    "polygon": _of_numbers,
    "dotplot": _of_numbers,
    "stemleaf": _of_numbers,
    "boxplot": _of_boxes,
    "scatter": _of_points,
    "residuals": _of_residuals,
    "normal": _of_a_curve,
    "bar": _of_bars,
    "probability": _of_chances,
}
