"""
Breaks a COPY of a built site one way at a time, so the rendered check
(browser-checks/rendered_features.mjs --expect-red) can prove each of its
rows sees what it is for (#597, plan review H4).

    python3 browser-checks/lib/sabotage.py list
    python3 browser-checks/lib/sabotage.py apply <copied site folder> <sabotage name>

The sabotages, what each aims at and which other rows it is allowed to turn
red, are browser-checks/rendered_rows.json -> sabotages; this file is only
HOW each one is done. It refuses a folder that is not a copy (one without
the check's pages, or one inside a course's builds), so it can never be
pointed at a real site. A script it adds is a file of the site's own
(`static/rendered-sabotage/`), never inline: the site's policy refuses an
inline script it has no hash for, and that refusal would be a second fault
on the page.
"""
from __future__ import annotations

import json
import re
import shutil
import sys
from pathlib import Path

ROWS = json.loads((Path(__file__).resolve().parent.parent / "rendered_rows.json").read_text(encoding="utf-8"))
PAGES = ROWS["pages"]


def page_file(site: Path, page: str) -> Path:
    return site / (PAGES[page] + ".html")


def add_to_head(site: Path, page: str, html: str) -> None:
    path = page_file(site, page)
    text = path.read_text(encoding="utf-8")
    if "<head>" not in text:
        raise SystemExit(f"sabotage: {path.name} has no <head>")
    path.write_text(text.replace("<head>", "<head>" + html, 1), encoding="utf-8")


def add_script(site: Path, page: str, name: str, source: str) -> None:
    folder = site / "static" / "rendered-sabotage"
    folder.mkdir(parents=True, exist_ok=True)
    (folder / name).write_text(source, encoding="utf-8")
    depth = PAGES[page].count("/")
    add_to_head(site, page, f'<script src="{"../" * depth}static/rendered-sabotage/{name}"></script>')


def add_style(site: Path, page: str, css: str) -> None:
    add_to_head(site, page, f"<style>{css}</style>")


def write_server_rules(site: Path, rules: dict) -> None:
    (site / ".rendered-sabotage.json").write_text(json.dumps(rules), encoding="utf-8")


def remove_files(paths: list[Path]) -> int:
    removed = 0
    for path in paths:
        if path.is_dir():
            shutil.rmtree(path)
            removed += 1
        elif path.exists():
            path.unlink()
            removed += 1
    return removed


def mermaid_engine(site: Path) -> str:
    if remove_files([site / "static" / "mermaid"]) == 0:
        raise SystemExit("sabotage: the site carries no static/mermaid/")
    return "static/mermaid/ removed"


def katex_faces(site: Path) -> str:
    faces = sorted((site / "static" / "katex" / "fonts").glob("KaTeX_Main-*"))
    if remove_files(faces) == 0:
        raise SystemExit("sabotage: no KaTeX_Main faces to remove")
    return f"{len(faces)} KaTeX_Main files removed"


def tikz_size(site: Path) -> str:
    add_style(site, "Diagrams", ".pl-tikz svg { width: 0 !important; height: 0 !important; }")
    return "the drawing given no size"


def graph_engine(site: Path) -> str:
    if remove_files([site / "static" / "function-plot"]) == 0:
        raise SystemExit("sabotage: the site carries no static/function-plot/")
    return "static/function-plot/ removed"


def python_wasm_type(site: Path) -> str:
    found = sorted(site.glob("static/pyodide/pyodide.asm.wasm"))
    if not found:
        raise SystemExit("sabotage: no static/pyodide/pyodide.asm.wasm")
    write_server_rules(site, {"types": {"/static/pyodide/pyodide.asm.wasm": "application/octet-stream"}})
    return "pyodide.asm.wasm sent as application/octet-stream"


def swift_program(site: Path) -> str:
    # Each block's compiled program, named by its source's SHA-256; the
    # runtime that runs them (static/swift/) is left alone.
    programs = sorted((site / "static" / "swift-wasm").glob("*.wasm"))
    if remove_files(programs) == 0:
        raise SystemExit("sabotage: no compiled Swift programs under static/swift-wasm/")
    return f"{len(programs)} compiled Swift programs removed"


def quiz_answers(site: Path) -> str:
    path = page_file(site, "Quiz")
    text = path.read_text(encoding="utf-8")
    changed = re.sub(r' data-quiz="[^"]*"', "", text)
    if changed == text:
        raise SystemExit("sabotage: the Quiz page has no data-quiz")
    path.write_text(changed, encoding="utf-8")
    return "the quiz's answer marks stripped"


def quiz_drawing_empty(site: Path) -> str:
    add_script(site, "Quiz Diagrams", "quiz-drawing-empty.js",
               "document.addEventListener('DOMContentLoaded', () => { "
               "document.querySelectorAll('.plantoir-quiz-choice .pl-tikz svg')[1].replaceChildren() })\n")
    return "the circuit in a choice emptied, its size kept"


def quiz_drawing_squashed(site: Path) -> str:
    add_script(site, "Quiz Diagrams", "quiz-drawing-squashed.js",
               "document.addEventListener('DOMContentLoaded', () => { "
               "const svg = document.querySelector('.plantoir-quiz-explain .pl-tikz svg'); "
               "svg.style.setProperty('height', '20px', 'important'); "
               "svg.setAttribute('preserveAspectRatio', 'none') })\n")
    return "a diagram in an explanation given a height of 20 px"


def quiz_drawing_in_search(site: Path) -> str:
    path = site / "static" / "contentIndex.json"
    text = path.read_text(encoding="utf-8")
    if text.count("plantoir-quiz-diagrams-511") == 0:
        raise SystemExit("sabotage: the Quiz Diagrams page is not in the search file")
    path.write_text(text.replace("plantoir-quiz-diagrams-511", "plantoir-quiz-diagrams-511 zebra"), encoding="utf-8")
    return "a diagram's lettering put in the search file"


def quiz_drawing_wordless(site: Path) -> str:
    add_script(site, "Quiz Diagrams", "quiz-drawing-wordless.js",
               "document.addEventListener('click', (event) => {\n"
               "  if (!event.target.closest('.plantoir-quiz-check')) return\n"
               "  const hidden = new Map()\n"
               "  for (const code of document.querySelectorAll('.plantoir-quiz-explain[hidden] code.mermaid')) hidden.set(code, code.innerHTML)\n"
               "  window.mermaid.run = async ({ nodes }) => { for (const code of nodes) code.innerHTML = hidden.get(code) }\n"
               "}, true)\n")
    return "an explanation's diagrams put back as they were drawn while hidden"


def quiz_page_redrawn(site: Path) -> str:
    add_script(site, "Quiz Last", "quiz-page-redrawn.js",
               "document.addEventListener('click', (event) => { "
               "if (event.target.closest('.plantoir-quiz-check')) "
               "document.dispatchEvent(new CustomEvent('themechange', { detail: { theme: 'light' } })) })\n")
    return "every diagram on the page drawn again when Check is pressed"


def task_key(site: Path) -> str:
    add_script(site, "Tasks", "task-key.js",
               "document.addEventListener('DOMContentLoaded', () => {\n"
               "  for (const box of document.querySelectorAll('input.plantoir-task')) {\n"
               "    box.dataset.taskItem = (box.dataset.taskItem || '') + '-' + Math.random().toString(36).slice(2)\n"
               "  }\n"
               "})\n")
    return "each box's key made new on every load"


def progress_manifest(site: Path) -> str:
    if remove_files([site / "progress-manifest.json"]) == 0:
        raise SystemExit("sabotage: the site has no progress-manifest.json")
    return "progress-manifest.json removed"


def geogebra_file(site: Path) -> str:
    sketches = sorted((site / "Rendered-Check").glob("*.ggb"))
    if not sketches:
        raise SystemExit("sabotage: no .ggb beside the Sketch page")
    for sketch in sketches:
        data = sketch.read_bytes()
        sketch.write_bytes(data[: len(data) // 2])
    return f"{len(sketches)} sketch file cut to half its length"


def geogebra_dialog(site: Path) -> str:
    # The must-fail geogebra_applet.mjs item 10 has used since #755, done
    # by the page itself once the file sketch is open: one of GeoGebra's
    # dialogs is brought up and REMOVED, with its shade, never closed.
    # The page says a sabotage is due from its first moment, on <html>, so
    # the drag row waits for it however late the sketch's API turns up: the
    # figure's own marker is set only once the sketch is open, and a drag
    # that looked in the gap before it was set met an unbroken sketch and
    # passed (#974, once in a run on the second Mac).
    add_script(site, "Sketch", "geogebra-dialog.js", """
(() => {
  document.documentElement.dataset.renderedSabotage = "dialog pending"
  const removeTheOldWay = (figure) => {
    const box = figure.querySelector(".pl-geogebra-applet")
    const api = box && window[box.id.replace(/-box$/, "")]
    if (!api || typeof api.evalCommand !== "function") return false
    const watcher = new MutationObserver(() => {
      const dialog = box.querySelector(".dialogComponent")
      if (dialog === null) return
      dialog.remove()
      for (const shade of Array.from(document.querySelectorAll(".gwt-PopupPanelGlass"))) shade.remove()
      watcher.disconnect()
      figure.dataset.renderedSabotage = "dialog removed"
      document.documentElement.dataset.renderedSabotage = "dialog removed"
    })
    watcher.observe(box, { childList: true, subtree: true })
    api.setErrorDialogsActive(true)
    api.evalCommand("PlantoirEndOfLine()")
    api.setErrorDialogsActive(false)
    return true
  }
  const timer = setInterval(() => {
    const figure = document.querySelector("figure.pl-geogebra")
    if (figure && figure.classList.contains("pl-geogebra-loaded") && !figure.dataset.renderedSabotage) {
      figure.dataset.renderedSabotage = "started"
      if (removeTheOldWay(figure)) clearInterval(timer)
      else delete figure.dataset.renderedSabotage
    }
  }, 100)
})()
""")
    return "a GeoGebra dialog removed from the open file sketch the way the loader did before #755"


def geogebra_keys(site: Path) -> str:
    # geogebra.inline.ts holds back a person's presses, Space and Enter while a
    # sketch's lines run (holdPresses: capture listeners on the sketch's box).
    # Dropping those listeners as they are added is the state before #792
    # review M1.
    add_script(site, "Sketch", "geogebra-keys.js", """
(() => {
  const held = ["keydown", "keypress", "keyup"]
  const add = EventTarget.prototype.addEventListener
  EventTarget.prototype.addEventListener = function (type, listener, options) {
    if (options === true && held.includes(type) && this instanceof HTMLElement && this.classList.contains("pl-geogebra-applet")) return
    return add.call(this, type, listener, options)
  }
})()
""")
    return "the loader's hold on Space and Enter while lines run dropped"


def geogebra_reset(site: Path) -> str:
    # The loader builds each sketch with `new GGBApplet(params)`, params
    # carrying showResetIcon: true (#792). GGBApplet arrives with the
    # engine's own script, later than this one, so it is caught as it is
    # set and the icon is asked for no more: a press where the icon was
    # then changes nothing.
    add_script(site, "Sketch", "geogebra-reset.js", """
(() => {
  let real
  Object.defineProperty(window, "GGBApplet", {
    configurable: true,
    get() { return real },
    set(given) {
      real = function (params, ...rest) {
        if (params && typeof params === "object") params.showResetIcon = false
        return new given(params, ...rest)
      }
      real.prototype = given.prototype
      Object.assign(real, given)
    },
  })
})()
""")
    return "the sketches asked for without GeoGebra's reset icon"


def pdf_file(site: Path) -> str:
    if remove_files(sorted((site / "Rendered-Check").glob("*.pdf"))) == 0:
        raise SystemExit("sabotage: no PDF beside the Handout page")
    return "the handout's PDF removed"


def print_layout(site: Path) -> str:
    if remove_files([site / "static" / "pagedjs"]) == 0:
        raise SystemExit("sabotage: the site carries no static/pagedjs/")
    return "static/pagedjs/ removed"


def copy_stacking(site: Path) -> str:
    add_style(site, "Wrapped Text",
              "article pre { isolation: auto !important; } article pre > .clipboard-button { z-index: auto !important; }")
    return "the copy button stacked as before #759"


def heading_anchor(site: Path) -> str:
    add_script(site, "Anchor", "heading-anchor.js", "Element.prototype.scrollIntoView = function () {}\n")
    return "scrollIntoView made to do nothing"


def fonts(site: Path) -> str:
    # The Diagrams page's code font, by the folder the site's own stylesheet
    # names it in (#566).
    sheet = (site / "static" / "fonts" / "fonts.css").read_text(encoding="utf-8")
    folders = set(re.findall(r"font-family: 'IBM Plex Mono';[^}]*url\(([a-z0-9-]+)/", sheet))
    if len(folders) != 1:
        raise SystemExit("sabotage: the site carries no IBM Plex Mono")
    faces = sorted((site / "static" / "fonts" / folders.pop()).glob("*.woff2"))
    if remove_files(faces) == 0:
        raise SystemExit("sabotage: no IBM Plex Mono faces to remove")
    return f"{len(faces)} IBM Plex Mono files removed"


def clean_page(site: Path) -> str:
    add_script(site, "Graphs", "throws.js", "throw new Error('plantoir-rendered-sabotage: a script that throws')\n")
    return "a script that throws"


def own_host_picture(site: Path) -> str:
    path = page_file(site, "Quiz")
    text = path.read_text(encoding="utf-8")
    marker = "<article"
    if marker not in text:
        raise SystemExit("sabotage: the Quiz page has no <article>")
    picture = '<img src="https://example.com/plantoir-rendered-sabotage.png" alt="" width="1" height="1">'
    path.write_text(text.replace(marker, picture + marker, 1), encoding="utf-8")
    return "a picture asked of example.com"


def own_host_worker(site: Path) -> str:
    folder = site / "static" / "rendered-sabotage"
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "worker.js").write_text("fetch('https://example.com/plantoir-rendered-from-a-worker').catch(() => {})\n", encoding="utf-8")
    add_script(site, "Tasks", "start-worker.js",
               "new Worker(new URL('worker.js', document.currentScript.src))\n")
    return "a worker asking example.com for a file"


def sabotage_folder(site: Path) -> Path:
    folder = site / "static" / "rendered-sabotage"
    folder.mkdir(parents=True, exist_ok=True)
    return folder


def own_host_frame(site: Path) -> str:
    path = page_file(site, "Quiz")
    text = path.read_text(encoding="utf-8")
    if "<article" not in text:
        raise SystemExit("sabotage: the Quiz page has no <article>")
    frame = '<iframe src="https://example.com/plantoir-rendered-sabotage-frame" width="200" height="100" title="a frame"></iframe>'
    path.write_text(text.replace("<article", frame + "<article", 1), encoding="utf-8")
    return "a frame from example.com on the Quiz page"


def own_host_shared_worker(site: Path) -> str:
    (sabotage_folder(site) / "shared.js").write_text(
        "fetch('https://example.com/plantoir-rendered-from-a-shared-worker', { mode: 'no-cors' }).catch(() => {})\n", encoding="utf-8")
    add_script(site, "Quiz", "start-shared.js", "new SharedWorker(new URL('shared.js', document.currentScript.src))\n")
    return "a shared worker asking example.com for a file"


def own_host_service_worker(site: Path) -> str:
    (sabotage_folder(site) / "service.js").write_text(
        "self.addEventListener('activate', () => { fetch('https://example.com/plantoir-rendered-from-a-service-worker', { mode: 'no-cors' }).catch(() => {}) })\n",
        encoding="utf-8")
    add_script(site, "Quiz", "start-service.js", "navigator.serviceWorker.register(new URL('service.js', document.currentScript.src))\n")
    return "a service worker registered"


def graph_one_curve(site: Path) -> str:
    path = page_file(site, "Graphs")
    text = path.read_text(encoding="utf-8")
    changed = text.replace(",&quot;-x + 4&quot;]", "]", 1).replace(",&quot;y = -x + 4&quot;", "", 1)
    if changed.count("-x + 4") == text.count("-x + 4"):
        raise SystemExit("sabotage: the Graphs page has no second line to take out")
    path.write_text(changed, encoding="utf-8")
    return "the graph's second line taken out"


def katex_source(site: Path) -> str:
    add_script(site, "Diagrams", "katex-source.js",
               "document.addEventListener('DOMContentLoaded', () => {\n"
               "  const all = document.querySelectorAll('article .katex')\n"
               "  const last = all[all.length - 1]\n"
               "  ;(last.closest('.katex-display') || last).replaceWith(document.createTextNode('$$\\\\frac{19 + 23}{2} = 21$$'))\n"
               "})\n")
    return "one formula put back as its TeX"


def katex_wrong_face(site: Path) -> str:
    fonts = site / "static" / "katex" / "fonts"
    replaced = 0
    for face in sorted(fonts.glob("KaTeX_Main-*")):
        donor = fonts / ("KaTeX_Size4-Regular" + face.suffix)
        if donor.is_file():
            shutil.copyfile(donor, face)
            replaced += 1
    if replaced == 0:
        raise SystemExit("sabotage: no KaTeX_Main files with a KaTeX_Size4 file to put in their place")
    return f"{replaced} KaTeX_Main files replaced with KaTeX_Size4's"


def quiz_given_away(site: Path) -> str:
    add_script(site, "Quiz", "given-away.js",
               "document.addEventListener('DOMContentLoaded', () => {\n"
               "  const quiz = document.querySelector('.plantoir-quiz')\n"
               "  for (const choice of quiz.querySelectorAll('.plantoir-quiz-choice')) {\n"
               "    if ((choice.textContent || '').includes('42')) choice.style.background = 'lightgreen'\n"
               "  }\n"
               "  const note = document.createElement('p')\n"
               "  note.textContent = 'Answer: 42'\n"
               "  quiz.after(note)\n"
               "})\n")
    return "the right choice marked out and its answer shown before any press"


def own_host_embeds_page(site: Path) -> str:
    # The three planted embeds pointed at a page of the site's own (so the
    # check needs no network here), then a frame and a request of another
    # host's beside them: the Embeds page is judged like any other, and only
    # frames on the embeds row's allowedFrames may come from elsewhere.
    path = page_file(site, "Embeds")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'(<iframe[^>]*\ssrc=")https?://[^"]*(")', r"\1../Rendered-Check/Quiz\2", text)
    if count == 0:
        raise SystemExit("sabotage: the Embeds page has no frame")
    frame = '<iframe src="https://example.com/plantoir-rendered-embeds-extra" width="200" height="100" title="another host"></iframe>'
    path.write_text(changed.replace("<article", frame + "<article", 1), encoding="utf-8")
    add_script(site, "Embeds", "embeds-fetch.js", "fetch('https://example.com/plantoir-rendered-embeds-fetch', { mode: 'no-cors' }).catch(() => {})\n")
    return f"{count} embeds pointed at the site, a frame and a request of example.com's added"


def embeds_refused(site: Path) -> str:
    # The YouTube frame (since #692 the www.youtube-nocookie.com player,
    # either address is read) pointed at the video's watch page, which YouTube
    # refuses to be framed in (X-Frame-Options: SAMEORIGIN): the frame's
    # document answers 200 and students see a blank box (597b review
    # finding 1). A teacher pasting the address from the address bar makes
    # exactly this. Needs the network: the embeds row runs on deployed sites,
    # or with --site and --host netlify.
    path = page_file(site, "Embeds")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'(<iframe[^>]*\ssrc=")https://www\.youtube(?:-nocookie)?\.com/embed/([A-Za-z0-9_-]+)(")', r"\1https://www.youtube.com/watch?v=\2\3", text)
    if count == 0:
        raise SystemExit("sabotage: the Embeds page has no YouTube frame")
    path.write_text(changed, encoding="utf-8")
    return "the YouTube frame pointed at the video's watch page, which refuses to be framed"


def own_host_google_font(site: Path) -> str:
    # What every page's head held until #566.
    path = page_file(site, "Quiz")
    text = path.read_text(encoding="utf-8")
    link = '<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=IBM Plex Mono:wght@400;600&amp;display=swap"/>'
    changed = text.replace("</head>", link + "</head>", 1)
    if changed == text:
        raise SystemExit("sabotage: the Quiz page has no head to put the link in")
    path.write_text(changed, encoding="utf-8")
    return "Google's font stylesheet linked from the Quiz page again"


def embeds_unknown_video(site: Path) -> str:
    # #692: the short-form Vimeo player pointed at a video that does not
    # exist. player.vimeo.com answers 404 for it (curl, 2026-11-13, id
    # 9999999999 with dnt=1; the real 22439234 answers 200), so the embeds
    # row must name that frame. Before the row matched a frame's answer in
    # full, the pasted player's 200 could answer for a short-form player.
    path = page_file(site, "Embeds")
    text = path.read_text(encoding="utf-8")
    changed = text.replace("https://player.vimeo.com/video/22439234?dnt=1", "https://player.vimeo.com/video/9999999999?dnt=1")
    if changed == text:
        raise SystemExit("sabotage: the Embeds page has no short-form Vimeo player")
    path.write_text(changed, encoding="utf-8")
    return "the short-form Vimeo player pointed at a video that does not exist"


def own_host_late(site: Path) -> str:
    add_script(site, "Quiz", "late.js",
               "addEventListener('load', () => setTimeout(() => fetch('https://example.com/plantoir-rendered-late', { mode: 'no-cors' }).catch(() => {}), 4000))\n")
    return "a request asked of example.com 4 s after the page loaded"


def own_host_lazy(site: Path) -> str:
    path = page_file(site, "Quiz")
    text = path.read_text(encoding="utf-8")
    if "</article>" not in text:
        raise SystemExit("sabotage: the Quiz page has no </article>")
    lazy = ('<div style="height: 6000px"></div>'
            '<img loading="lazy" src="https://example.com/plantoir-rendered-lazy.png" alt="" width="10" height="10">')
    path.write_text(text.replace("</article>", lazy + "</article>", 1), encoding="utf-8")
    return "a lazy picture of example.com's 6,000 px below the fold"


def own_host_media(site: Path) -> str:
    add_script(site, "Quiz", "media.js",
               "document.addEventListener('DOMContentLoaded', () => { const a = document.createElement('audio'); a.preload = 'auto'; a.src = 'https://example.com/plantoir-rendered-sound.mp3'; document.body.append(a) })\n")
    return "a sound asked of example.com (never played)"


def tikz_empty(site: Path) -> str:
    add_script(site, "Diagrams", "tikz-empty.js",
               "document.addEventListener('DOMContentLoaded', () => { for (const svg of document.querySelectorAll('.pl-tikz svg')) svg.replaceChildren() })\n")
    return "the drawing's svg emptied, its size kept"


def handout_answers_open(site: Path) -> str:
    path = page_file(site, "Handout")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'(<blockquote class="callout (?:success|solution|answer)[^"]*?) is-collapsed', r"\1", text)
    if count == 0:
        raise SystemExit("sabotage: the Handout page has no folded answer")
    path.write_text(changed, encoding="utf-8")
    return f"{count} answer(s) left unfolded"


def graph_invisible(site: Path) -> str:
    add_style(site, "Graphs", ".pl-plot svg path.line { stroke: none !important; }")
    return "the graph's curves stroked with nothing"


def diagram_cut_on_paper(site: Path) -> str:
    add_style(site, "Diagrams", "@media print { pre:has(> code.mermaid), pre:has(> code.mermaid) svg { break-inside: auto !important; } }")
    return "a diagram that may be cut on paper"


def diagram_buttons_on_paper(site: Path) -> str:
    add_style(site, "Diagrams", "@media print { html:not(#a):not(#b) pre > .expand-button { display: block !important; } }")
    return "the expand button shown on paper"


def handout_diagram_words(site: Path) -> str:
    add_style(site, "Handout", "@media print { html.plantoir-printable :is(code.mermaid, .plantoir-diagram-for-paper) p { font-size: 11px !important; } }")
    return "a diagram's words printed smaller than they were measured"


def handout_diagram_dark(site: Path) -> str:
    add_style(site, "Handout", "@media print { html:not(#a) .plantoir-diagram-for-paper p { color: #ccc !important; } }")
    return "a dark page's diagram printed in the dark page's pale words"


def handout_words_blank(site: Path) -> str:
    faces = [("Roman", "lmroman10-regular", "normal"), ("Roman", "lmroman10-bold", "bold"), ("Sans", "lmsans10-bold", "bold"), ("Mono", "lmmono10-regular", "normal")]
    add_style(site, "Handout", " ".join(
        f'@font-face {{ font-family: "Plantoir LM {family}"; src: url("../static/pagedjs/fonts/{name}.otf"); font-weight: {weight}; font-display: block; }}'
        for family, name, weight in faces))
    return "the paper's words without ink until their faces come"


def handout_words_early(site: Path) -> str:
    add_script(site, "Handout", "a-face-at-once.js", "fetch('../static/pagedjs/fonts/lmroman10-regular.otf')\n")
    return "a face for paper asked for as the page is read"


def handout_words_by_link_early(site: Path) -> str:
    add_script(site, "Wrapped Text", "a-face-at-the-link.js",
               "document.addEventListener('nav', () => { if (document.querySelector('.plantoir-print-menu-box')) fetch('../static/pagedjs/fonts/lmroman10-regular.otf') })\n")
    return "a face for paper asked for as a link opens the handout"


def print_theme_taken(site: Path) -> str:
    add_script(site, "Handout", "every-look-is-a-choice.js",
               "matchMedia('(prefers-color-scheme: dark)').addEventListener('change', (e) => { const theme = e.matches ? 'dark' : 'light'\n"
               "  document.documentElement.setAttribute('saved-theme', theme); localStorage.setItem('theme', theme)\n"
               "  document.dispatchEvent(new CustomEvent('themechange', { detail: { theme } })) })\n")
    return "a print taken for the visitor's own choice of light or dark"


def diagram_words_pale(site: Path) -> str:
    add_style(site, "Every Diagram", "html:not(#a):not(#b) svg[aria-roledescription=timeline] :is(text, tspan) { fill: #8a8a8a !important; } "
              "html:not(#a):not(#b) svg[aria-roledescription=timeline] :is(rect, path) { fill: #999 !important; }")
    return "a timeline's words in the colour of the shape behind them"


def diagram_colours_alike(site: Path) -> str:
    add_style(site, "Every Diagram", "html:not(#a):not(#b) svg rect.task:is(.active0, .active1, .done0, .done1) { fill: #777 !important; }")
    return "a Gantt chart's task under way in the grey of a finished one"


def diagram_prints_dark(site: Path) -> str:
    add_style(site, "Every Diagram", "@media print { html:not(#a):not(#b) pre > code.mermaid { display: grid !important; } "
              "html:not(#a):not(#b) .plantoir-diagram-for-paper { display: none !important; } }")
    return "a dark page printing its diagrams as they are on the screen"


def diagrams_by_link_dark(site: Path) -> str:
    add_script(site, "Diagrams", "another-colour-for-the-paper.js", "new MutationObserver(() => { if (document.querySelectorAll('article code.mermaid').length < 18) return; "
               "for (const style of document.querySelectorAll('.plantoir-diagram-for-paper svg > style:not([data-dark])')) { style.dataset.dark = ''; style.append('text{fill:#ccc}') } })"
               ".observe(document, { subtree: true, childList: true })")
    return "a page reached by a link whose drawings for the paper are in another colour"


def handout_words_late(site: Path) -> str:
    add_script(site, "Handout", "no-faces-ahead.js",
               "const add = document.fonts.add.bind(document.fonts)\n"
               "document.fonts.add = (face) => (/Plantoir LM/.test(face.family) ? document.fonts : add(face))\n")
    return "the paper's faces not there before a print"


def print_diagram_words(site: Path) -> str:
    add_style(site, "Handout", "html.plantoir-print-frame code.mermaid p { font-size: 11px !important; }")
    return "a diagram's words smaller in the handout than they were measured"


def statplot_colours(site: Path) -> str:
    add_style(site, "Graphs", ".pl-figure.pl-statplot { --secondary: var(--light) !important; }")
    return "the plot's bars painted in the page's own background"


def statplot_data_line(site: Path) -> str:
    add_script(site, "Graphs", "statplot-data-line.js",
               "document.addEventListener('click', (event) => { if (event.target.closest('.pl-statplot-data')) event.preventDefault() }, true)\n")
    return "a press on the plot's Data line does nothing"


def statplot_curve(site: Path) -> str:
    add_style(site, "Plots", ".pl-statplot .curve_marks path { stroke: none !important; }")
    return "the normal curve stroked with nothing"


def statplot_slanted_lines(site: Path) -> str:
    add_style(site, "Plots", ".pl-statplot .barsLines_marks { display: none !important; }")
    return "the slanted lines taken off the second bar of each group"


def statplot_level_lines(site: Path) -> str:
    add_style(site, "Plots", ".pl-statplot .barsLevelLines_marks { display: none !important; }")
    return "the level lines taken off the fifth bar of each group"


def statplot_names_level(site: Path) -> str:
    add_style(site, "Plots", ".pl-statplot .names_marks text { rotate: 90deg; }")
    return "the names under the bars turned a quarter round"


def statplot_pale_bars(site: Path) -> str:
    add_style(site, "Plots", ".pl-statplot :is(.barsPale_marks, .keyPale_marks) path { fill: var(--secondary) !important; }")
    return "the pale bar of each group filled as the solid one is"


def statplot_data_on_paper(site: Path) -> str:
    add_style(site, "Plots", "@media print { .pl-figure.pl-statplot > .pl-statplot-data { display: block !important; } }")
    return "the Data line shown on paper"


def statplot_caption_on_paper(site: Path) -> str:
    add_style(site, "Plots", "@media print { .pl-figure.pl-statplot > .pl-sr-only { display: block !important; } }")
    return "a plot's description shown on paper"


def statplot_colour_on_paper(site: Path) -> str:
    add_style(site, "Plots", "@media print { .pl-figure.pl-statplot { --secondary: #284b63 !important; } }")
    return "a plot printed in a colour"


# What is typed in the Plots page's one block with a mistake (fixtures/rendered/Plots.md).
MISTAKE = "12, plantoirfifteen, 17"


def in_the_failed_plot(site: Path, pattern: str, replacement: str) -> None:
    path = page_file(site, "Plots")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(pattern, replacement, text, flags=re.DOTALL)
    if count != 1:
        raise SystemExit(f"sabotage: {count} plots that could not be drawn on the Plots page, not 1")
    path.write_text(changed, encoding="utf-8")


def statplot_mistake_typed(site: Path) -> str:
    in_the_failed_plot(site, r'(<figure class="[^"]*pl-figure-failed"[^>]*>.*?)(</figure>)',
                       rf"\1<pre><code>{MISTAKE}</code></pre>\2")
    return "the block with a mistake shown as typed under its sentence"


def statplot_mistake_silent(site: Path) -> str:
    in_the_failed_plot(site, r'<figure class="[^"]*pl-figure-failed"[^>]*>.*?</figure>', "")
    return "the sentence in place of the block with a mistake taken out"


def statplot_mistake_in_search(site: Path) -> str:
    path = site / "static" / "contentIndex.json"
    text = path.read_text(encoding="utf-8")
    if text.count("plantoir-after-mistake") == 0:
        raise SystemExit("sabotage: the Plots page is not in the search file")
    path.write_text(text.replace("plantoir-after-mistake", f"{MISTAKE} plantoir-after-mistake"), encoding="utf-8")
    return "the block with a mistake put in the search file"


def phet_tracking(site: Path) -> str:
    # The card's data-phet holds the frame's address as JSON in an
    # attribute (&quot; for its quotes); the fixed settings are taken out of
    # it, leaving PhET's defaults.
    path = page_file(site, "Simulation")
    text = path.read_text(encoding="utf-8")
    # However the page writes the & inside the attribute (raw, &amp; or &#x26;).
    changed, count = re.subn(r"\?yotta=false(?:&amp;|&#x26;|&#38;|&)allowLinks=false(?:&amp;|&#x26;|&#38;|&)", "?", text)
    if count == 0:
        raise SystemExit("sabotage: the Simulation page's card has no yotta=false&allowLinks=false")
    path.write_text(changed, encoding="utf-8")
    return f"yotta=false&allowLinks=false taken out of {count} card(s)"


def phet_isolation(site: Path) -> str:
    headers = site / "_headers"
    text = headers.read_text(encoding="utf-8")
    # The isolation rule only: a simulation's policy (#1230) is a second rule
    # for the same path, and stays.
    changed = re.sub(r"(?m)^/static/phet/\*\n[ \t]+Cross-Origin-Embedder-Policy:[^\n]*\n", "", text)
    if changed == text:
        raise SystemExit("sabotage: the site's _headers has no /static/phet/* isolation rule")
    headers.write_text(changed, encoding="utf-8")
    return "the /static/phet/* isolation rule taken out of _headers"


def phet_cropped(site: Path) -> str:
    add_style(site, "Simulation", ".pl-phet .pl-phet-stage { aspect-ratio: auto !important; height: 120px !important; overflow: hidden !important; }")
    return "the simulation's box held at 120 px high"


def phet_credit(site: Path) -> str:
    path = page_file(site, "Simulation")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'<p class="pl-phet-attribution">.*?</p>', "", text, flags=re.DOTALL)
    if count == 0:
        raise SystemExit("sabotage: the Simulation page has no credit line")
    path.write_text(changed, encoding="utf-8")
    return f"{count} credit line(s) taken out"


def music_drawing_gone(site: Path) -> str:
    path = page_file(site, "Music")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'<div[^>]*class="abcjs-container pl-music-drawing"[^>]*>.*?</svg></div>', "", text,
                             flags=re.DOTALL)
    if count == 0:
        raise SystemExit("sabotage: the Music page has no drawn tune")
    path.write_text(changed, encoding="utf-8")
    return f"{count} tune drawing(s) taken out"


def music_credit(site: Path) -> str:
    path = page_file(site, "Music")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r'<p class="pl-music-credit">.*?</p>', "", text, flags=re.DOTALL)
    if count == 0:
        raise SystemExit("sabotage: the Music page has no credit line")
    path.write_text(changed, encoding="utf-8")
    return f"{count} credit line(s) taken out"


def music_long_line(site: Path) -> str:
    """The long tune drawn as a build leaves it that does not break it into
    lines (musicFences.drawing.wrap): one line ten times as wide for its
    height, in a container a tenth as tall. The drawing takes its shape from
    its own viewBox, so cutting only the container hid most of a drawing that
    was still broken into lines, and the row passed (2026-12-29)."""
    path = page_file(site, "Music")
    text = path.read_text(encoding="utf-8")
    pattern = re.compile(r'(<div(?=[^>]*class="abcjs-container pl-music-drawing")[^>]*?padding-bottom:\s*)([0-9.]+)(%[^>]*>\s*'
                         r'<svg[^>]*?viewBox="0 0 )([0-9.]+)( [0-9.]+")((?:(?!</figure>).)*?plantoir-rendered-music-long)', re.DOTALL)
    changed, count = pattern.subn(
        lambda found: f"{found[1]}{float(found[2]) / 10:.3f}{found[3]}{float(found[4]) * 10:g}{found[5]}{found[6]}", text)
    if count != 1:
        raise SystemExit(f"sabotage: the Music page has {count} long tunes drawn in a sized container, not its 1")
    path.write_text(changed, encoding="utf-8")
    return "the long tune's drawing made one line, ten times as wide for its height"


def circuit_simulator(site: Path) -> str:
    program = site / "static" / "circuitjs" / "circuitjs.js"
    if not program.is_file():
        raise SystemExit("sabotage: the site carries no static/circuitjs/circuitjs.js")
    program.unlink()
    return "static/circuitjs/circuitjs.js taken out"


def circuit_licence(site: Path) -> str:
    path = page_file(site, "Circuit")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r"""<a[^>]*class=(["'])[^"']*pl-circuit-licence[^"']*\1[^>]*>.*?</a>""", "", text, flags=re.DOTALL)
    if count == 0:
        raise SystemExit("sabotage: the Circuit page has no link to the simulator's licence")
    path.write_text(changed, encoding="utf-8")
    return f"{count} licence link(s) taken out"


def circuit_licence_page(site: Path) -> str:
    page = site / "static" / "circuitjs" / "licence.html"
    if not page.is_file():
        raise SystemExit("sabotage: the site carries no static/circuitjs/licence.html")
    page.write_text("<!DOCTYPE html><title>Page not found</title><p>Page not found</p>\n", encoding="utf-8")
    return "static/circuitjs/licence.html made a not-found page answered 200"


def circuit_isolation(site: Path) -> str:
    """The simulator's rule taken out of _headers, so a page isolated for
    live input refuses its frame."""
    headers = site / "_headers"
    kept, taken = [], 0
    skipping = False
    for line in headers.read_text(encoding="utf-8").splitlines(keepends=True):
        if line.strip() and not line[0].isspace():
            skipping = line.strip().startswith("/static/circuitjs/")
            taken += skipping
        if not skipping:
            kept.append(line)
    if taken == 0:
        raise SystemExit("sabotage: _headers has no /static/circuitjs/ rule")
    headers.write_text("".join(kept), encoding="utf-8")
    return "the /static/circuitjs/ rule taken out of _headers"


def circuit_file(site: Path) -> str:
    """Every circuit answered with a web page, as a host with a friendly
    "not found" page does."""
    files = sorted((site / "static" / "circuit-files").glob("*.txt"))
    if not files:
        raise SystemExit("sabotage: the site carries no circuit")
    for path in files:
        path.write_text("<!DOCTYPE html><title>Not found</title>\n", encoding="utf-8")
    return f"{len(files)} circuit file(s) replaced by a web page"


def music_engine(site: Path) -> str:
    engine = site / "static" / "abcjs" / "abcjs-basic-min.js"
    if not engine.is_file():
        raise SystemExit("sabotage: the site carries no static/abcjs/abcjs-basic-min.js")
    engine.unlink()
    return "static/abcjs/abcjs-basic-min.js taken out"


def music_sound_missing(site: Path) -> str:
    folder = site / "static" / "abcjs" / "sounds" / "flute-mp3"
    if not folder.is_dir():
        raise SystemExit("sabotage: the site carries no static/abcjs/sounds/flute-mp3/")
    shutil.rmtree(folder)
    return "static/abcjs/sounds/flute-mp3/ taken out"


def music_percussion_missing(site: Path) -> str:
    folder = site / "static" / "abcjs" / "sounds" / "woodblock-mp3"
    if not folder.is_dir():
        raise SystemExit("sabotage: the site carries no static/abcjs/sounds/woodblock-mp3/")
    shutil.rmtree(folder)
    return "static/abcjs/sounds/woodblock-mp3/ taken out"


def model_viewer(site: Path) -> str:
    folder = site / "static" / "three"
    if not folder.is_dir():
        raise RuntimeError("the site has no static/three to remove")
    shutil.rmtree(folder)
    return "static/three/ removed"


def model_stuck(site: Path) -> str:
    """The buttons under a model do nothing: their presses are stopped
    before the site's own listener hears them."""
    add_script(site, "Models", "model.js", """
document.addEventListener("click", (event) => {
  if (event.target instanceof Element && event.target.closest("[data-model-press]")) event.stopImmediatePropagation()
}, true)
""")
    return "every press of the buttons under a model stopped"


def model_reset(site: Path) -> str:
    return change_three(site, VIEWER, "    reset() {\n      standAt(spec.view)\n", "    reset() {\n", "Reset does nothing")


RESET = "    reset() {\n      standAt(spec.view)\n"


def model_reset_empty(site: Path) -> str:
    """The drawing emptied as Reset ends. The viewer still draws the model for
    paper, so a row that asked for that picture would pass."""
    return change_three(site, VIEWER, RESET, RESET + "      renderer.clear()\n", "Reset leaves the canvas empty")


def model_reset_aside(site: Path) -> str:
    return change_three(site, VIEWER, RESET, RESET + "      model.position.x = radius / 2 - ball.center.x\n      draw()\n",
                        "Reset leaves the model off the middle")


def model_reset_size(site: Path) -> str:
    return change_three(site, VIEWER, RESET, RESET + "      camera.position.multiplyScalar(1.5)\n      controls.update()\n      draw()\n",
                        "Reset leaves the model too far off, so too small")


def model_paper(site: Path) -> str:
    add_style(site, "Models", "@media print { .pl-figure.pl-model .pl-model-print { display: none !important; } }")
    return "the picture of an open model hidden on paper"


def model_download(site: Path) -> str:
    """The download link given back to the site's router, which goes to the
    file's address instead of downloading it."""
    path = page_file(site, "Models")
    text = path.read_text(encoding="utf-8")
    changed, count = re.subn(r' data-router-ignore(="[^"]*")?', "", text)
    if count != 1:
        raise SystemExit(f"sabotage: the Models page has {count} links the router leaves alone, not its 1")
    path.write_text(changed, encoding="utf-8")
    return "the download link's data-router-ignore taken out"


def change_three(site: Path, name: str, old: str, new: str, said: str) -> str:
    """One exact change in a file of the site's own static/three/ (#1237): the
    line must be there exactly once, or three.js or the viewer has changed and
    the sabotage has to be read again."""
    path = site / "static" / "three" / name
    text = path.read_text(encoding="utf-8")
    if text.count(old) != 1:
        raise SystemExit(f"sabotage: {name} has {text.count(old)} of {old!r}, not its 1")
    path.write_text(text.replace(old, new), encoding="utf-8")
    return said


ORBIT = "OrbitControls.js"
VIEWER = "plantoir-viewer.js"
# What a mouse button that turns does: with one of the three keys, it moves.
KEYS_THAT_MOVE = """case MOUSE.ROTATE:

			if ( event.ctrlKey || event.metaKey || event.shiftKey ) {"""


def without_key(site: Path, asked: str, word: str) -> str:
    left = " || ".join(one for one in ("event.ctrlKey", "event.metaKey", "event.shiftKey") if one != asked)
    changed = KEYS_THAT_MOVE.replace("event.ctrlKey || event.metaKey || event.shiftKey", left)
    return change_three(site, ORBIT, KEYS_THAT_MOVE, changed, f"{word} no longer counts in a drag")


def model_turn(site: Path) -> str:
    # The drag's own handler, not the button: with a key held it still moves.
    return change_three(site, ORBIT, "this.enableRotate = true;", "this.enableRotate = false;", "turning by hand switched off")


def model_zoom(site: Path) -> str:
    return change_three(site, ORBIT, "this.zoomSpeed = 1.0;", "this.zoomSpeed = 0;", "zooming by hand does nothing")


def model_zoom_ends(site: Path) -> str:
    change_three(site, VIEWER, "controls.minDistance = fits * NEAREST", "controls.minDistance = 0", "")
    return change_three(site, VIEWER, "controls.maxDistance = fits * FARTHEST", "controls.maxDistance = Infinity",
                        "the nearest and the farthest taken out")


def model_wheel(site: Path) -> str:
    return change_three(site, VIEWER, "if (!event.ctrlKey) event.stopImmediatePropagation()", "", "every wheel given to the model")


def model_move_right(site: Path) -> str:
    return change_three(site, ORBIT, "RIGHT: MOUSE.PAN }", "RIGHT: null }", "the right button does nothing")


def model_move_shift(site: Path) -> str:
    return without_key(site, "event.shiftKey", "Shift")


def model_move_control(site: Path) -> str:
    return without_key(site, "event.ctrlKey", "Control")


def model_move_command(site: Path) -> str:
    return without_key(site, "event.metaKey", "Command")


def model_moved_reset(site: Path) -> str:
    return change_three(site, VIEWER, "    controls.target.set(0, 0, 0)\n", "", "Reset leaves the middle where it was dragged")


def model_one_finger(site: Path) -> str:
    return change_three(site, ORBIT, "ONE: TOUCH.ROTATE", "ONE: null", "one finger does nothing")


def model_two_fingers(site: Path) -> str:
    return change_three(site, ORBIT, "TWO: TOUCH.DOLLY_PAN", "TWO: null", "two fingers do nothing")


def cold_visit(site: Path) -> str:
    if not (site / "index.css").is_file():
        raise SystemExit("sabotage: the site has no index.css")
    write_server_rules(site, {"hold": {"/index.css": 8000}})
    return "index.css held for 8 s"


DOERS = {
    "mermaid engine": mermaid_engine,
    "handout diagram words": handout_diagram_words,
    "handout diagram dark": handout_diagram_dark,
    "handout words blank": handout_words_blank,
    "handout words early": handout_words_early,
    "print theme taken": print_theme_taken,
    "diagram words pale": diagram_words_pale,
    "diagram colours alike": diagram_colours_alike,
    "diagram prints dark": diagram_prints_dark,
    "diagrams by link dark": diagrams_by_link_dark,
    "handout words late": handout_words_late,
    "handout words by link early": handout_words_by_link_early,
    "print diagram words": print_diagram_words,
    "diagram cut on paper": diagram_cut_on_paper,
    "diagram buttons on paper": diagram_buttons_on_paper,
    "katex faces": katex_faces,
    "tikz size": tikz_size,
    "graph engine": graph_engine,
    "python wasm type": python_wasm_type,
    "swift program": swift_program,
    "quiz answers": quiz_answers,
    "quiz drawing empty": quiz_drawing_empty,
    "quiz drawing squashed": quiz_drawing_squashed,
    "quiz drawing in search": quiz_drawing_in_search,
    "quiz drawing wordless": quiz_drawing_wordless,
    "quiz page redrawn": quiz_page_redrawn,
    "task key": task_key,
    "progress manifest": progress_manifest,
    "geogebra file": geogebra_file,
    "model viewer": model_viewer,
    "model stuck": model_stuck,
    "model reset": model_reset,
    "model reset empty": model_reset_empty,
    "model reset aside": model_reset_aside,
    "model reset size": model_reset_size,
    "model paper": model_paper,
    "model download": model_download,
    "model turn": model_turn,
    "model zoom": model_zoom,
    "model zoom ends": model_zoom_ends,
    "model wheel": model_wheel,
    "model move right": model_move_right,
    "model move Shift": model_move_shift,
    "model move Control": model_move_control,
    "model move Command": model_move_command,
    "model moved reset": model_moved_reset,
    "model one finger": model_one_finger,
    "model two fingers": model_two_fingers,
    "geogebra dialog": geogebra_dialog,
    "geogebra keys": geogebra_keys,
    "geogebra reset": geogebra_reset,
    "pdf file": pdf_file,
    "print layout": print_layout,
    "copy stacking": copy_stacking,
    "heading anchor": heading_anchor,
    "fonts": fonts,
    "clean page": clean_page,
    "own host picture": own_host_picture,
    "own host worker": own_host_worker,
    "own host frame": own_host_frame,
    "own host shared worker": own_host_shared_worker,
    "own host service worker": own_host_service_worker,
    "graph one curve": graph_one_curve,
    "katex source": katex_source,
    "katex wrong face": katex_wrong_face,
    "quiz given away": quiz_given_away,
    "own host embeds page": own_host_embeds_page,
    "embeds unknown video": embeds_unknown_video,
    "own host late": own_host_late,
    "own host lazy": own_host_lazy,
    "own host media": own_host_media,
    "tikz empty": tikz_empty,
    "handout answers open": handout_answers_open,
    "graph invisible": graph_invisible,
    "statplot colours": statplot_colours,
    "statplot data line": statplot_data_line,
    "statplot curve": statplot_curve,
    "statplot slanted lines": statplot_slanted_lines,
    "statplot level lines": statplot_level_lines,
    "statplot names level": statplot_names_level,
    "statplot pale bars": statplot_pale_bars,
    "statplot data on paper": statplot_data_on_paper,
    "statplot caption on paper": statplot_caption_on_paper,
    "statplot colour on paper": statplot_colour_on_paper,
    "statplot mistake typed": statplot_mistake_typed,
    "statplot mistake in search": statplot_mistake_in_search,
    "statplot mistake silent": statplot_mistake_silent,
    "phet tracking": phet_tracking,
    "phet isolation": phet_isolation,
    "phet cropped": phet_cropped,
    "phet credit": phet_credit,
    "music drawing gone": music_drawing_gone,
    "music credit": music_credit,
    "music long line": music_long_line,
    "music engine": music_engine,
    "music sound missing": music_sound_missing,
    "music percussion missing": music_percussion_missing,
    "circuit simulator": circuit_simulator,
    "circuit licence": circuit_licence,
    "circuit licence page": circuit_licence_page,
    "circuit isolation": circuit_isolation,
    "circuit file": circuit_file,
    "cold visit": cold_visit,
    "embeds refused": embeds_refused,
    "own host Google font": own_host_google_font,
}


def main(arguments: list[str]) -> int:
    named = [sabotage["name"] for sabotage in ROWS["sabotages"]]
    missing = [name for name in named if name not in DOERS]
    extra = [name for name in DOERS if name not in named]
    if missing or extra:
        print(f"sabotage: rendered_rows.json and sabotage.py disagree: no way to do {missing}, not listed {extra}")
        return 1
    if arguments == ["list"]:
        print(json.dumps(named))
        return 0
    if len(arguments) != 3 or arguments[0] != "apply":
        print("usage: sabotage.py list | apply <copied site folder> <sabotage name>")
        return 2
    site = Path(arguments[1])
    name = arguments[2]
    if name not in DOERS:
        print(f"sabotage: no sabotage called {name!r}")
        return 2
    if not page_file(site, "Diagrams").is_file():
        print(f"sabotage: {site} has none of the rendered check's pages")
        return 1
    if "Application Support/Plantoir/builds" in str(site.resolve()) or "/.merged_output/" in str(site):
        print("sabotage: refuses a course's real site; give it a copy")
        return 1
    print(f"sabotage {name}: {DOERS[name](site)}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
