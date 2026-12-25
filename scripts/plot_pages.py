#!/usr/bin/env python3
"""
Statistical plots in a course page (#1093): between the plots a page types and
the pages students see.

`plots.py` reads a block and does its arithmetic, `plot_drawing.py` describes
the picture, and the figure helper draws it. This module, called by
`figures.prepare`, goes through the pages students can see, keeps ONE GUARD
round each plot, and hands the site's transformer (plantoirFigures.ts) what to
place: the drawing, the title, and the table the Data line opens to.

**One guard.** Whatever goes wrong while one plot is read, worked out or drawn
- a mistake in the block, a kind or a setting the owner has not settled, an
engine that fails, a fault nobody foresaw - that plot alone is not drawn. The
build carries on, the page keeps the block as the teacher typed it, and the
plot is listed with its reason and its line. A mistake keeps its own reason
(plotFences.errors.reasons); everything else is `drawingStopped`, or
`engineMissing` or `tookTooLong` when the engine said so.

**No sentence is here.** They are read from plotFences.errors, which has none
until the owner has seen them (`awaits`). Until then a plot's problem is given
by its reason's name on the build's own line, and is not handed to the
Problems tab (figures.health_finding_facts).
"""

import unicodedata

import figures
import plot_drawing
import plots

ENGINE = plot_drawing.ENGINE


def find(pages: list) -> list:
    """
    Every plot on `pages` (figures.prepare's), in order, each with its page
    and its opening line in the teacher's own file. Inside the guard too: a
    fault while one page is looked through is that page's one problem.
    """
    found = []
    for page in pages:
        place = {"place": page["place"], "path": page.get("path") or page["place"] + ".md"}
        try:
            on_page = _on_page(page["text"])
            in_the_notes = _on_page(page["source"]) if on_page and page.get("source") else []
            for plot in on_page:
                plot.update(place, fileLine=figures._file_line_of(plot, in_the_notes))
        except Exception as fault:
            on_page = [dict(place, engine=ENGINE, block=1, body="", key="", fileLine=None, fault=fault)]
        found.extend(on_page)
    return found


def _on_page(text: str) -> list:
    found = plots.plots_on_page(text)
    for plot in found:
        plot["engine"] = ENGINE
        # What the site's transformer looks a block up by, on its page.
        plot["key"] = figures.key_of(plot["body"])
    return found


def work_out(plot: dict, content_root, off_the_website=()) -> None:
    """
    Gives `plot` its `job` for the engine and the `title` and `table` the page
    shows, or its `problem`. Never raises: this is the guard. `content_root` is
    the build's copy of the course, where a `private` folder still is, so a
    survey kept there is found; `off_the_website` is plots.find_file's.
    """
    plot["job"] = None
    plot["problem"] = None
    try:
        if "fault" in plot:
            raise plot["fault"]
        worked = plots.work_out(plot["body"], plot["path"], content_root, off_the_website)
        if worked["state"] == "mistake":
            plot["problem"] = dict(worked["problem"])
        elif worked["state"] == "waits":
            plot["problem"] = {"reason": "drawingStopped", "waitsFor": worked["awaits"]}
        else:
            for waiting in plot_drawing.UNFINISHED:
                if waiting in worked["leftOut"]:
                    plot["problem"] = {"reason": "drawingStopped", "waitsFor": waiting}
                    return
            plot["job"] = plot_drawing.job(worked, 0)
            plot["title"] = worked["title"]
            plot["table"] = worked["table"]
            # Only in a table of box plots does the first cell of a row name it.
            plot["rowsAreNamed"] = (worked["type"] == "boxplot" and worked["table"] is not None
                                    and len(worked["table"]["header"]) == 2)
    except Exception as error:
        plot["job"] = None
        plot["problem"] = {"reason": "drawingStopped", "said": figures.one_line(error)}


def is_a_drawing(answer) -> bool:
    return (isinstance(answer, dict) and answer.get("ok") is True
            and isinstance(answer.get("svg"), str) and answer["svg"].startswith("<svg"))


def kept_answer(answer: dict) -> dict:
    """What is kept and used of an engine's answer: the drawing, or why not."""
    if is_a_drawing(answer):
        return {"ok": True, "svg": answer["svg"]}
    return {"ok": False, "reason": answer.get("reason") or "drawingStopped", "said": answer.get("said") or ""}


def problem_of(answer: dict) -> dict:
    """An engine's failure by a reason the contract has for a plot: one that
    ended without a word (figures.NOT_CACHED) stopped part-way."""
    reason = answer["reason"]
    if reason not in ("engineMissing", "tookTooLong"):
        reason = "drawingStopped"
    return {"reason": reason, "said": answer.get("said")}


def hand_over(found: list, answers: dict):
    """
    (what the manifest holds of the plots, {key: svg}, [(plot, problem)]).
    By page and then by block, as GeoGebra's sketches are: the same block on
    two pages can name two CSV files.
    """
    by_page = {}
    svgs = {}
    problems = []
    for plot in found:
        entry = {"ok": False}
        if plot["job"] is not None:
            key = plot["job"]["key"]
            answer = answers[(ENGINE, key)]
            if answer["ok"]:
                svgs[key] = answer["svg"]
                entry = {"ok": True, "svg": f"{key}.svg", "title": plot["title"], "table": plot["table"],
                         "rowsAreNamed": plot["rowsAreNamed"]}
            else:
                plot["problem"] = problem_of(answer)
        if plot["problem"] is not None:
            problems.append((plot, plot["problem"]))
        by_page.setdefault(unicodedata.normalize("NFC", plot["path"]), {})[plot["key"]] = entry
    students = plots.rules("errors", "whatStudentsSee")
    words = {"data": plots.rules("dataLine", "word"),
             # Not until the sentence can stand alone, as ruled.
             "failed": None if "owed" in students else students["words"]}
    return {"plots": by_page, "plotWords": words}, svgs, problems
