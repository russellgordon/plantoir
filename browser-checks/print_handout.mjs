// Prints the verify fixture's printable page the way a teacher does (#454,
// #498, #499) in headless Chrome for Testing, and reads the PAPER back.
//
// For each of the three ways of printing, on portrait and on landscape paper,
// it opens `<page>#plantoir-print=<mode>&paper=<paper>` (the address
// Plantoir's preview hands to a browser), catches the handout at the moment
// it is printed, prints that handout to a PDF with Chrome's own printer, and
// checks with poppler's pdftotext, pdfinfo and pdffonts that:
//
// - the print layout ran (never the browser-flow fallback), counted every
//   piece of the handout and found all of it on a page, none cut off;
// - every question's words, every answer, every one of the 110 lines of code
//   with ITS OWN line number (1 to 110, none broken into digits) - and a long
//   line that wraps starting under its first row's code with the gutter's
//   hairline running down beside it (#585) - every table
//   row, and the words before and after every picture, drawing, diagram and
//   formula are in the PDF's text - questions only in the modes that print
//   questions, answers only in the modes that print answers (#499: Russell's
//   print lost three questions, 18 lines of code and its page numbers);
// - the paper is letter in the orientation chosen, every page carries its
//   label ("Page 2 of 9", "Answers 1 of 2") about 0.4 in above the paper's
//   edge, and the text is set in Latin Modern;
// - no callout prints a box except the worked example's peach one, code
//   keeps a hairline box with no fill on every piece (DECISIONS 30), no page
//   holds a heading alone, the Mermaid diagram is DRAWN (#454 review B1), and
//   the Curriculum connection is printed nowhere (#498);
// - the statistical plot (#1093) is whole on one sheet, its picture alone, black
//   on white (lib/plot_on_paper.mjs);
//
// then that the Print menu prints nothing until a way of printing is chosen,
// in the contract's order, with the paper remembered, and that ⌘P on the page
// leaves orientation to the browser's own dialog and still leaves the
// Curriculum connection off - while the page that did NOT opt in prints its
// own under ⌘P, as every page did before.
//
// Kept OUT of scripts/ on purpose: it needs a browser on the Mac, not the
// image, and anything in scripts/ is hashed into the image and shipped.
// verify.sh runs it when a Chrome for Testing is found and says SKIPPED when
// not. No packages: Node 22's own WebSocket speaks to Chrome directly.
//
//   node browser-checks/print_handout.mjs <chrome binary> <page url> [<not-opted page url>] [<too-tall page url>] [<folded page url>] [<plot page url>] [<open plot page url>] [<listed page url>] [<page of a figure url> ...]
//   node browser-checks/print_handout.mjs --only-listed <chrome binary> <listed page url>
//   node browser-checks/print_handout.mjs --only-figures <chrome binary> <page of a figure url> ...
//
// The too-tall page holds a 60-line formula and a 90-line table row, which
// cannot print whole: every way of printing it, on both papers, must be
// REFUSED with printablePages.words.incomplete (#499 fix review B1).
//
// The folded page's only Curriculum connection is folded into a box (#1070):
// neither a handout nor ⌘P may print it, and the words before and after it,
// with no heading between, must both print.
//
// The plot page (#1093) opens with a statistical plot, and the check puts a
// space before it, a little more each time, so that the end of the first sheet
// falls on the drawing's last words and then further up it: the plot must go
// whole to the next sheet, and the page must never be refused. On the worksheet
// it falls in the middle of a sheet, where nothing could split it.
//
// The open plot page (#1093) holds 60 points, and its Data line, longer than a
// sheet, is opened by a press before a way of printing is pressed in the Print
// menu: on both papers the plot's picture alone must print, and the page must
// never be refused. NOT through the #plantoir-print= address: that prints as the
// page is read, before any press, with the line closed, and would prove nothing.
//
// It also ends with a folded answer: under ⌘P nothing may be on paper below its
// last words but the page's corners (#1253).
//
// The listed page has two connections listed in full, each ended by the mark
// Plantoir writes (#1070, ruling 234.3): a sentence and a smaller heading of the
// teacher's after the first, a list straight under the second. All of it must be
// on paper, in the handout and under ⌘P, and no expectation. --only-listed asks
// that alone: verify.sh runs it on broken copies of the page
// (lib/spoil_listed_connection.py).
//
// A page of a figure (#1196) opens with one: a TikZ diagram, a graph, a sketch
// with its picture, a sketch with none. It is moved down until its foot is a few
// pixels above the end of the first sheet, then just past it. It must print each
// time, whole, on the first sheet and then on the second: what only a screen
// reader reads is not on paper, and once counted as a piece cut off there. Then
// the figure's caption is made taller than a sheet. Hidden on paper, it changes
// nothing; the sketch with no picture prints its caption, so there it is measured
// like any other piece, and the page must be REFUSED. --only-figures asks this
// alone.
//
// PLANTOIR_PRINT_CHECK_KEEP=<folder> keeps the PDFs there.

import { execFileSync } from "node:child_process"
import { mkdtempSync, writeFileSync, mkdirSync, readFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { OPEN_POINTS, plotOnPaper } from "./lib/plot_on_paper.mjs"
import { inkBelow } from "./lib/ink_below.mjs"
import { realPointer } from "./lib/real_press.mjs"
import { endsWith } from "./lib/verdict.mjs"

const onlyListed = process.argv[2] === "--only-listed"
const onlyFigures = process.argv[2] === "--only-figures"
const [chromePath, pageUrl, plainUrl, tooTallUrl, foldedUrl, plotUrl, openPlotUrl, listedPage, ...figurePages] = process.argv.slice(onlyListed || onlyFigures ? 3 : 2)
const listedUrl = onlyListed ? pageUrl : listedPage
const figureUrls = onlyFigures ? process.argv.slice(4) : figurePages
if (!chromePath || !pageUrl) {
  console.error("usage: node print_handout.mjs <chrome> <url> [<not-opted url>]")
  process.exit(2)
}

// The fixture's Curriculum connection: its own words, and the start of the
// expectation it transcludes (EXC2O's B1.1).
const CURRICULUM = /plantoir-curriculum-sentinel-7f3a|assess impacts of climate change/
// The listed page's connections: their headings, and the starts of the
// expectations they show (EXC2O's B1.3 and B1.2).
const LISTED_CONNECTION = /Curriculum connection|sustainable practices used by various communities|assess impacts of climate change/i
const LISTED_AFTER_THE_FIRST = ["plantoir-listed-sentence", "Where this leads", "plantoir-listed-smaller-heading"]
const LISTED_UNDER_THE_SECOND = ["plantoir-listed-goggles", "plantoir-listed-tap-water"]
const FOOTNOTE = /plantoir-footnote-sentinel-7f3a/
// What the worksheet must carry (verify.sh's fixture): every question's
// words, and the words on both sides of every hazard the reviews named.
const QUESTIONS = [
  "plantoir-print-sentinel-7f3a", "Simplify", "Factor", "Self-check: which expansions",
  "plantoir-qstem-3", "plantoir-qstem-4", "plantoir-qstem-5",
  "The first term", "The last term", "The middle term",
  "plantoir-example-sentinel-7f3a", "plantoir-wrap-sentinel",
  "plantoir-before-tall", "plantoir-after-tall", "plantoir-before-viewbox", "plantoir-after-viewbox",
  "plantoir-before-figures", "plantoir-after-figures",
  "plantoir-before-mermaid", "plantoir-after-mermaid", "MM-01", "MM-30",
  "plantoir-before-katex", "plantoir-after-katex", "plantoir-before-table", "plantoir-after-table",
  // A 59-term formula broken between its terms, an 11-term one set smaller
  // to fit, and a 12-column timetable
  // (#499 review S1, S3): their last terms and cells on paper.
  "plantoir-before-wide", "plantoirwideend", "plantoir-after-wide",
  "plantoir-before-scaled", "plantoirscaledend", "plantoir-after-scaled",
  "plantoir-before-timetable", "CELLEND1", "CELLEND2", "plantoir-after-timetable",
  "plantoir-footnote-sentinel-7f3a", "Need a hint?",
]
const ANSWERS = [
  "a difference of squares", "Questions 1 and 2 of the practice list", "crosses the axis",
  "plantoir-ans-3a", "plantoir-ans-3b", "plantoir-ans-5",
  "plantoir-before-answer-picture", "plantoir-after-answer-picture",
]
// Words only the questions carry, and only the answers: neither may leak.
const ONLY_QUESTIONS = ["plantoir-qstem-3", "plantoir-qstem-5", "plantoir-example-sentinel-7f3a", "CODE-001"]
const ONLY_ANSWERS = ["plantoir-ans-3a", "plantoir-ans-5", "Questions 1 and 2 of the practice list"]
const RULES = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8"))
const INCOMPLETE = RULES.printablePages.words.incomplete
const CODE_LINES = 110
const TABLE_ROWS = 40
const RUNS = [
  ["questionsOnly", "portrait"], ["answersOnly", "portrait"], ["withAnswersAtTheEnd", "portrait"],
  ["questionsOnly", "landscape"], ["answersOnly", "landscape"], ["withAnswersAtTheEnd", "landscape"],
]

// How far past the last words of its sheet the plot's foot is pushed: from just
// over, by steps smaller than a line is high.
const PAST = [2, 10, 18, 26, 34, 42]
// How far above the end of its sheet a figure's foot is put, in px (#1196): a
// caption hidden on paper was counted as cut off from about 14 px down. The last
// is past the end, where the figure goes to the next sheet.
const ABOVE = [24, 18, 12, 6, 1, -6]
// Taller than either paper.
const TALL_CAPTION = 1500
// The open plot page's last words, above its folded answer.
const AFTER_OPEN = "plantoir-after-open-plot"
// The rows an open Data line of 60 points shows, its headings' among them.
const OPEN_ROWS = 61

const PROBE = `
(() => {
  // The space a page is given before its figure, and the height its figure's
  // caption is given, from the address, put in as the page is read: the page
  // prints before DOMContentLoaded.
  const asked = new URLSearchParams(location.search)
  const space = Number(asked.get("plantoir-check-space"))
  const captionHeight = Number(asked.get("plantoir-check-caption"))
  if (space > 0 || captionHeight > 0) new MutationObserver((changes, reading) => {
    const figure = document.querySelector("figure.pl-figure")
    const caption = document.querySelector("figure.pl-figure > figcaption")
    if (!figure || !caption) return
    reading.disconnect()
    if (captionHeight > 0) caption.style.minHeight = captionHeight + "px"
    // Short lines, as a teacher's page has, not one tall box.
    for (let left = space; left > 0; left -= 20) {
      const line = document.createElement("p")
      line.textContent = "plantoir-check-space"
      line.style.cssText = "margin: 0; line-height: 16px; height: " + Math.min(20, left) + "px"
      figure.before(line)
    }
  }).observe(document, { childList: true, subtree: true })
  const watch = new MutationObserver((changes) => {
    for (const change of changes) {
      for (const node of change.addedNodes) {
        if (node.tagName !== "IFRAME") continue
        node.contentWindow.print = () => {
          // A real print sends these (#576): the page puts itself back only once it has seen one.
          node.contentWindow.dispatchEvent(new Event("beforeprint"))
          const frame = node.contentDocument
          const view = node.contentWindow
          const at = (name) => frame.documentElement.getAttribute(name)
          const boxes = []
          for (const callout of frame.querySelectorAll("blockquote.callout")) {
            const style = view.getComputedStyle(callout)
            const tinted = !/^(transparent|rgba\\(0, 0, 0, 0\\))$/.test(style.backgroundColor)
            const framed = parseFloat(style.borderTopWidth) > 0 || parseFloat(style.borderLeftWidth) > 0
            if (tinted || framed) boxes.push(callout.getAttribute("data-callout") + " " + style.backgroundColor)
          }
          const icons = Array.from(frame.querySelectorAll(".callout-icon")).filter((icon) => view.getComputedStyle(icon).display !== "none").length
          const headingOnly = []
          Array.from(frame.querySelectorAll(".pagedjs_page")).forEach((page, index) => {
            const area = page.querySelector(".pagedjs_page_content")
            if (!area) return
            const copy = area.cloneNode(true)
            const headings = copy.querySelectorAll("h1, h2, h3, h4, h5, h6")
            for (const heading of headings) heading.remove()
            const rest = copy.querySelectorAll("img, svg, [data-line]").length + (copy.textContent || "").trim().length
            if (headings.length > 0 && rest === 0) headingOnly.push(index + 1)
          })
          const numbers = []
          for (const number of frame.querySelectorAll(".plantoir-answers .plantoir-number, .plantoir-answers .plantoir-part-mark")) {
            numbers.push((number.textContent || "").trim())
          }
          // Code keeps a hairline box and no fill (DECISIONS 30), on every
          // piece of a block that splits across pages.
          const code = []
          for (const pre of frame.querySelectorAll(".pagedjs_page pre:not(:has(> code.mermaid))")) {
            const style = view.getComputedStyle(pre)
            const sides = [style.borderTopWidth, style.borderRightWidth, style.borderBottomWidth, style.borderLeftWidth].map(parseFloat)
            const filled = !/^(transparent|rgba\\(0, 0, 0, 0\\))$/.test(style.backgroundColor)
            code.push({ boxed: sides.every((width) => width > 0 && width < 1.5), filled, sides: sides.join("/"), fill: style.backgroundColor })
          }
          // #585: a long line of code wraps under the first row's CODE, not
          // under its number, whatever the gutter's padding and hairline add
          // (plan review F4: the continuation poked 6.4 px to the left).
          const hang = (() => {
            const line = Array.from(frame.querySelectorAll("pre > code > [data-plantoir-line]")).find((one) => (one.textContent || "").includes("WRAP-7f3a"))
            if (!line) return null
            const range = frame.createRange()
            range.selectNodeContents(line)
            const rows = new Map()
            for (const box of range.getClientRects()) {
              if (box.width <= 0) continue
              const top = Math.round(box.top)
              rows.set(top, Math.min(rows.get(top) ?? Infinity, box.left))
            }
            const lefts = Array.from(rows.entries()).sort((a, b) => a[0] - b[0]).map((row) => Math.round(row[1] * 10) / 10)
            const before = view.getComputedStyle(line, "::before")
            return { lefts, line: before.borderRightWidth + " " + view.getComputedStyle(line).backgroundImage.slice(0, 40) }
          })()
          // Where the page's first figure is (#1196): its sheet, how far its foot
          // is above the end of that sheet, and whether its caption is shown.
          const figure = (() => {
            const sheets = Array.from(frame.querySelectorAll(".pagedjs_page"))
            for (const [index, sheet] of sheets.entries()) {
              const one = sheet.querySelector("figure.pl-figure")
              if (!one) continue
              const caption = one.querySelector(":scope > figcaption")
              // What prints of it: a caption for a screen reader alone is out
              // of the flow, or has no box.
              const printing = Array.from(one.children).filter((part) => part.getBoundingClientRect().height > 1 && view.getComputedStyle(part).position !== "absolute")
              return {
                sheet: index + 1,
                pieces: frame.querySelectorAll(".pagedjs_page figure.pl-figure").length,
                drawn: Array.from(one.querySelectorAll("svg, img")).some((each) => each.getBoundingClientRect().height > 1),
                above: sheet.querySelector(".pagedjs_page_content").getBoundingClientRect().bottom - Math.max(...printing.map((part) => part.getBoundingClientRect().bottom)),
                captionShown: printing.includes(caption),
              }
            }
            return null
          })()
          const firstPage = frame.querySelector(".pagedjs_page")
          window.__plantoirPrinted = {
            html: frame.documentElement.outerHTML,
            path: at("data-plantoir-print-path"),
            expected: Number(at("data-plantoir-expected")),
            found: Number(at("data-plantoir-found")),
            overflowing: Number(at("data-plantoir-overflowing")),
            pages: frame.querySelectorAll(".pagedjs_page").length,
            pageWidth: firstPage ? Math.round(firstPage.getBoundingClientRect().width) : 0,
            // #485 E1: a TikZ drawing and a graph DRAWN in the handout, in
            // black on white whichever theme the page was in.
            tikz: frame.querySelectorAll(".pagedjs_page .pl-tikz svg").length,
            graphs: frame.querySelectorAll(".pagedjs_page .pl-functionplot svg.function-plot").length,
            figureInk: Array.from(frame.querySelectorAll(".pagedjs_page .pl-tikz svg text")).map((t) => view.getComputedStyle(t).fill),
            diagrams: frame.querySelectorAll("code.mermaid").length,
            drawn: frame.querySelectorAll("code.mermaid > svg").length,
            sourceText: /-->/.test(frame.body.textContent || ""),
            theme: document.documentElement.getAttribute("saved-theme"),
            curriculum: ${CURRICULUM}.test(frame.body.textContent || ""),
            boxes, icons, headingOnly, numbers, code, hang, figure,
            example: !!frame.querySelector('blockquote.callout[data-callout="example"]'),
          }
          node.contentWindow.dispatchEvent(new Event("afterprint"))
        }
      }
    }
  })
  watch.observe(document, { childList: true, subtree: true })
})()
`

const work = mkdtempSync(join(tmpdir(), "plantoir-print-check-"))
const profile = join(work, "profile")
const keep = process.env.PLANTOIR_PRINT_CHECK_KEEP || ""
if (keep) mkdirSync(keep, { recursive: true })
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`,
  "--no-first-run", "--no-default-browser-check",
  // Without these a fresh profile waits on the Mac's keychain, and every
  // navigation hangs with no error (measured, Chrome for Testing 155).
  "--use-mock-keychain", "--password-store=basic",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

const finish = endsWith({ browser: chrome, folder: work, ceiling: 600000, late: "the handouts and ⌘P were not all printed" })

const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))
const poppler = (tool, args) => execFileSync(tool, args, { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] })
// Words a line break split at a hyphen are joined again, and runs of space
// are one space: the sentinels are looked for in the words, not the layout.
const plainText = (text) => text.replace(/-\s*\n\s*/g, "-").replace(/\s+/g, " ")

// What the PDF says, checked against what the fixture holds.
function readPdf(file, mode, paper, printed) {
  const problems = []
  const info = poppler("pdfinfo", [file])
  const pages = Number((/Pages:\s+(\d+)/.exec(info) || [])[1])
  const size = (/Page size:\s+([\d.]+) x ([\d.]+)/.exec(info) || []).slice(1).map(Number)
  const wanted = paper === "landscape" ? [792, 612] : [612, 792]
  if (Math.round(size[0]) !== wanted[0] || Math.round(size[1]) !== wanted[1]) problems.push(`paper ${size.join("x")}, not ${wanted.join("x")}`)
  if (pages !== printed.pages) problems.push(`${pages} PDF pages for ${printed.pages} laid out`)
  const layout = poppler("pdftotext", ["-layout", file, "-"])
  const words = plainText(poppler("pdftotext", [file, "-"]))
  const questions = mode !== "answersOnly"
  const answers = mode !== "questionsOnly"
  for (const sentinel of questions ? QUESTIONS : []) if (!words.includes(sentinel)) problems.push(`missing ${sentinel}`)
  for (const sentinel of answers ? ANSWERS : []) if (!words.includes(sentinel)) problems.push(`missing answer ${sentinel}`)
  for (const sentinel of questions ? [] : ONLY_QUESTIONS) if (words.includes(sentinel)) problems.push(`the answers carry ${sentinel}`)
  for (const sentinel of answers ? [] : ONLY_ANSWERS) if (words.includes(sentinel)) problems.push(`the worksheet carries ${sentinel}`)
  if (questions) {
    // Each line of code with its own number beside it, 1 to 110.
    const numbered = new Map()
    for (const match of layout.matchAll(/(\d+)\s+n = (\d+)\s+# CODE-(\d{3})/g)) {
      numbered.set(Number(match[3]), Number(match[1]))
    }
    const wrong = []
    for (let line = 1; line <= CODE_LINES; line += 1) {
      if (numbered.get(line) !== line) wrong.push(`${line}:${numbered.get(line) ?? "missing"}`)
    }
    if (wrong.length > 0) problems.push(`code lines without their own number: ${wrong.slice(0, 8).join(" ")}${wrong.length > 8 ? " …" : ""}`)
    for (let row = 1; row <= TABLE_ROWS; row += 1) {
      const name = "TROW-" + String(row).padStart(2, "0")
      if (!words.includes(name)) problems.push(`missing ${name}`)
    }
  }
  if (CURRICULUM.test(words)) problems.push("the Curriculum connection is printed")
  if (/\[!/.test(words)) problems.push("a callout's [! marker is printed")
  // Every page its own label, low on the page but where a printer reaches.
  const sheets = layout.split("\f").slice(0, pages)
  sheets.forEach((sheet, index) => {
    if (!/(Page|Answers)\s+\d+\s+of\s+\d+/.test(sheet)) problems.push(`page ${index + 1} has no page label`)
  })
  const boxes = poppler("pdftotext", ["-bbox", file, "-"])
  const height = paper === "landscape" ? 612 : 792
  let labelled = 0
  for (const match of boxes.matchAll(/<word xMin="[\d.]+" yMin="([\d.]+)" xMax="[\d.]+" yMax="([\d.]+)">(Page|Answers)<\/word>/g)) {
    const bottom = Number(match[2])
    if (bottom < height - 72) continue
    labelled += 1
    if (bottom > height - 20) problems.push(`a page label ${(height - bottom).toFixed(1)} pt from the paper's edge`)
  }
  if (labelled < pages) problems.push(`${labelled} page labels in the footer for ${pages} pages`)
  const fonts = poppler("pdffonts", [file])
  for (const face of ["LMRoman10-Regular", "LMSans10-Bold"].concat(questions ? ["LMMono10-Regular"] : [])) {
    if (!fonts.includes(face)) problems.push(`not set in ${face}`)
  }
  return { pages, problems }
}

let buffered = ""
chrome.stderr.on("data", (chunk) => {
  connect(chunk).catch((error) => finish(1, "FAIL: could not drive the browser: " + error))
})

async function connect(chunk) {
  if (buffered === null) return
  buffered += chunk.toString()
  const found = /DevTools listening on (ws:\/\/[^\s]+)/.exec(buffered)
  if (!found) return
  buffered = null
  const port = new URL(found[1]).port
  // A NEW page, as puppeteer makes one: the blank page Chrome starts with
  // never answered a navigation (measured, headless Chrome 155).
  const created = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(created.webSocketDebuggerUrl)
  let id = 0
  const waiting = new Map()
  const send = (method, params = {}) => new Promise((resolve) => {
    id += 1
    waiting.set(id, resolve)
    socket.send(JSON.stringify({ id, method, params }))
  })
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data)
    if (message.id && waiting.has(message.id)) {
      waiting.get(message.id)(message.result ?? message.error)
      waiting.delete(message.id)
    }
  }
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    return answer?.result?.value
  }
  const light = { features: [{ name: "prefers-color-scheme", value: "light" }] }
  const open = async (url) => {
    await send("Page.navigate", { url: "about:blank" })
    await send("Page.navigate", { url })
  }
  const waitForPrint = async () => {
    let printed = null
    for (let tries = 0; tries < 240 && printed === null; tries += 1) {
      await pause(500)
      printed = JSON.parse((await evaluate("JSON.stringify(window.__plantoirPrinted || null)")) ?? "null")
      // A refusal (printablePages.completeness) is said at once: stop waiting.
      const said = (await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")) ?? ""
      if (printed === null && said !== "" && !/…$/.test(said)) break
    }
    return printed
  }
  // The handout as the browser printed it, printed again by Chrome's own
  // printer into a PDF: the frame's document, laid out pages and all.
  const toPdf = async (html, file, address = pageUrl) => {
    await open(address)
    await pause(500)
    const tree = await send("Page.getFrameTree")
    const page = html.replace("<head>", `<head><base href="${address}">`).replace(/<script[^>]*paged[^>]*><\/script>/g, "")
    await send("Page.setDocumentContent", { frameId: tree.frameTree.frame.id, html: page })
    await evaluate("document.fonts.ready.then(() => true)")
    await evaluate("Promise.all(Array.from(document.images).map((image) => image.decode().catch(() => null))).then(() => true)")
    const pdf = await send("Page.printToPDF", { preferCSSPageSize: true, printBackground: true, marginTop: 0, marginBottom: 0, marginLeft: 0, marginRight: 0 })
    writeFileSync(file, Buffer.from(pdf.data, "base64"))
  }

  // ⌘P: the browser lays the page out itself, by the print stylesheet.
  const printedText = async (url) => {
    await send("Emulation.setEmulatedMedia", { media: "", ...light })
    await open(url)
    let onScreen = ""
    for (let tries = 0; tries < 60; tries += 1) {
      await pause(250)
      onScreen = (await evaluate(
        "document.readyState === 'complete' && document.querySelector('.center article') ? document.querySelector('.center article').innerText : ''",
      )) ?? ""
      if (onScreen !== "") break
    }
    // One more beat, for the page's own scripts to have run on load.
    await pause(500)
    await send("Emulation.setEmulatedMedia", { media: "print", ...light })
    const onPaper = (await evaluate("document.querySelector('.center article').innerText")) ?? ""
    return { onScreen, onPaper }
  }

  // Connections listed in full and ended by their marks, read off the PDFs.
  const checkListed = async (report, problems) => {
    const read = (words) => ({
      connection: LISTED_CONNECTION.test(words),
      before: words.includes("plantoir-listed-before"),
      afterTheFirst: LISTED_AFTER_THE_FIRST.every((one) => words.includes(one)),
      underTheSecond: LISTED_UNDER_THE_SECOND.every((one) => words.includes(one)),
    })
    const wordsOf = (file) => plainText(poppler("pdftotext", [file, "-"]))
    const { onScreen } = await printedText(listedUrl)
    const commandPFile = join(keep || work, "listed-commandP.pdf")
    const pdf = await send("Page.printToPDF", { preferCSSPageSize: true, printBackground: false })
    writeFileSync(commandPFile, Buffer.from(pdf.data, "base64"))
    await send("Emulation.setEmulatedMedia", { media: "", ...light })
    report.listed = { onScreen: read(onScreen), commandP: read(wordsOf(commandPFile)) }
    const shown = report.listed.onScreen
    if (!(shown.connection && shown.before && shown.afterTheFirst && shown.underTheSecond)) {
      problems.push("the listed page does not show its connections and the words after them on screen (#1070)")
    }
    await open(`${listedUrl}#plantoir-print=questionsOnly&paper=portrait`)
    const printed = await waitForPrint()
    if (printed === null) {
      const said = await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")
      problems.push(`the listed page's handout: nothing was printed${said ? " - the page said: " + said : ""} (#1070)`)
    } else {
      const handoutFile = join(keep || work, "listed-handout.pdf")
      await toPdf(printed.html, handoutFile, listedUrl)
      report.listed.handout = { ...read(wordsOf(handoutFile)), laidOut: `${printed.found}/${printed.expected}` }
      if (printed.path !== "paged" || printed.found !== printed.expected || printed.overflowing !== 0) {
        problems.push(`the listed page's handout: ${printed.found} of ${printed.expected} pieces laid out by ${printed.path} (#1070)`)
      }
    }
    for (const way of ["commandP", "handout"]) {
      const paper = report.listed[way]
      if (!paper) continue
      if (paper.connection) problems.push(`${way}: a Curriculum connection listed in full is printed (#1070)`)
      if (!paper.before) problems.push(`${way}: his words before a connection listed in full are not printed (#1070)`)
      if (!paper.afterTheFirst) problems.push(`${way}: his sentence and smaller heading after a connection's end mark are not printed (#1070)`)
      if (!paper.underTheSecond) problems.push(`${way}: his list straight under a connection's end mark is not printed (#1070)`)
    }
  }

  // A figure at the end of a sheet, and a caption taller than one (#1196).
  const checkFigures = async (report, problems) => {
    report.figuresAtTheEndOfASheet = {}
    const printedWith = async (url, asked, paper) => {
      await open(`${url}?${asked}#plantoir-print=questionsOnly&paper=${paper}`)
      const printed = await waitForPrint()
      const said = printed ? "" : (await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")) ?? ""
      return { printed, said }
    }
    for (const url of figureUrls) {
      const name = decodeURIComponent(new URL(url).pathname.split("/").pop()).replace(/\.html$/, "")
      for (const paper of ["portrait", "landscape"]) {
        const page = `${name}, ${paper}`
        // Where it stands with one short line before it.
        const first = await printedWith(url, "plantoir-check-space=20", paper)
        const figure = first.printed?.figure
        if (!figure || figure.sheet !== 1) {
          problems.push(`${page}: the figure is not on the first sheet to begin with, so the check would prove nothing${first.said ? " - the page said: " + first.said : ""}`)
          continue
        }
        const seen = []
        for (const above of ABOVE) {
          const { printed, said } = await printedWith(url, `plantoir-check-space=${Math.round(20 + figure.above - above)}`, paper)
          const run = `${page}, its foot ${above < 0 ? `${-above} px past` : `${above} px above`} the end of the sheet`
          if (printed === null) {
            problems.push(`${run}: nothing was printed${said ? " - the page said: " + said : ""}`)
            continue
          }
          const there = printed.figure
          if (there?.sheet !== (above < 0 ? 2 : 1) || there.pieces !== 1) problems.push(`${run}: the figure is on sheet ${there?.sheet}, in ${there?.pieces} pieces`)
          seen.push(Math.round(there?.above))
        }
        const tall = await printedWith(url, `plantoir-check-caption=${TALL_CAPTION}`, paper)
        const refused = tall.printed === null && tall.said === INCOMPLETE
        if (figure.captionShown === figure.drawn) problems.push(`${page}: the caption is ${figure.captionShown ? "" : "not "}on paper, and the drawing is ${figure.drawn ? "" : "not "}`)
        if (figure.captionShown && !refused) problems.push(`${page}: the caption prints, runs off its sheet and was not measured`)
        if (!figure.captionShown && tall.printed === null) problems.push(`${page}: a caption hidden on paper was measured, and nothing was printed - the page said: ${tall.said}`)
        report.figuresAtTheEndOfASheet[page] = { above: seen, captionShown: figure.captionShown, tallCaption: refused ? "refused" : "printed" }
      }
    }
  }

  const sayAndFinish = (report, problems) => {
    const good = problems.length === 0
    finish(good ? 0 : 1, (good ? "OK: " : "FAIL: " + problems.slice(0, 40).join("\n  ") + "\n") + JSON.stringify(report))
  }

  const everyStep = async () => {
    await send("Emulation.setEmulatedMedia", light)
    await send("Page.enable")
    await send("Page.addScriptToEvaluateOnNewDocument", { source: PROBE })
    // The page's server may still be starting: ask until it answers (15 s),
    // rather than guessing how long to wait.
    for (let tries = 0; tries < 60; tries += 1) {
      try {
        if ((await fetch(pageUrl)).ok) break
      } catch {}
      await pause(250)
    }
    const report = {}
    const problems = []
    if (onlyListed) {
      await checkListed(report, problems)
      sayAndFinish(report, problems)
      return
    }
    if (onlyFigures) {
      await checkFigures(report, problems)
      sayAndFinish(report, problems)
      return
    }
    for (const [mode, paper] of RUNS) {
      const run = `${mode}/${paper}`
      // A fresh document for each: a change of hash alone is not a page load,
      // and Print starts on a page load.
      await open(`${pageUrl}#plantoir-print=${mode}&paper=${paper}`)
      const printed = await waitForPrint()
      if (printed === null) {
        const said = await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")
        problems.push(`${run}: nothing was printed${said ? " - the page said: " + said : ""}`)
        continue
      }
      const here = []
      if (printed.path !== "paged") here.push(`laid out by ${printed.path ?? "nothing"}, not the print layout`)
      if (!(printed.expected > 0 && printed.found === printed.expected)) here.push(`${printed.found} of ${printed.expected} pieces laid out`)
      if (printed.overflowing !== 0) here.push(`${printed.overflowing} pieces run off their page`)
      if (printed.theme !== "light") here.push("printed from a dark page")
      if (printed.curriculum) here.push("the Curriculum connection is in the handout")
      const boxes = printed.boxes.filter((box) => !box.startsWith("example "))
      if (boxes.length > 0) here.push(`callouts printed in boxes: ${boxes.join(", ")}`)
      if (printed.icons > 0) here.push(`${printed.icons} callout icons printed`)
      if (printed.headingOnly.length > 0) here.push(`pages holding a heading alone: ${printed.headingOnly.join(", ")}`)
      const wantedWidth = paper === "landscape" ? 1056 : 816
      if (Math.abs(printed.pageWidth - wantedWidth) > 2) here.push(`pages ${printed.pageWidth} px wide, not ${wantedWidth}`)
      if (mode !== "answersOnly") {
        if (!(printed.diagrams > 0 && printed.drawn === printed.diagrams && !printed.sourceText)) here.push("a diagram printed undrawn")
        if (printed.tikz < 1 || printed.graphs < 1) here.push(`figures missing from the handout: ${printed.tikz} drawing(s), ${printed.graphs} graph(s) (#485)`)
        if (printed.figureInk.some((ink) => ink !== "rgb(0, 0, 0)")) here.push(`a drawing's lettering printed in ${printed.figureInk.join(", ")}, not black (#485)`)
        if (!printed.example || !printed.boxes.some((box) => box.startsWith("example "))) here.push("the worked example lost its box")
        // The 110-line program splits across pages: at least two pieces, each boxed.
        if (printed.code.length < 3) here.push(`${printed.code.length} pieces of code laid out`)
        if (printed.code.some((piece) => !piece.boxed || piece.filled)) here.push("a piece of code printed without its hairline box, or with a fill: " + JSON.stringify(printed.code))
        const lefts = printed.hang ? printed.hang.lefts : []
        if (lefts.length < 2 || lefts.some((left) => Math.abs(left - lefts[0]) > 0.5) || !/gradient/.test(printed.hang.line)) {
          here.push("a wrapped line of code does not start under its first row's code, or has no hairline down it (#585): " + JSON.stringify(printed.hang))
        }
      }
      if (mode !== "questionsOnly") {
        // As typed (ruling 342): the self-check after Question 2 has no number,
        // and Question 5 is 5.
        for (const number of ["2.", "3.", "5.", "a)", "b)"]) {
          if (!printed.numbers.includes(number)) here.push(`the answers have no ${number}`)
        }
        if (printed.numbers.includes("6.")) here.push("the answers have a 6., which nobody typed")
      }
      const file = join(keep || work, `${mode}-${paper}.pdf`)
      await toPdf(printed.html, file)
      const paperRead = readPdf(file, mode, paper, printed)
      here.push(...paperRead.problems)
      let plot = null
      if (mode !== "answersOnly") {
        plot = plotOnPaper(file, work)
        here.push(...plot.problems)
      }
      report[run] = { pages: paperRead.pages, laidOut: `${printed.found}/${printed.expected}`, ...(plot ? { plot: { sheet: plot.sheet, black: plot.black, white: plot.white } } : {}) }
      for (const problem of here) problems.push(`${run}: ${problem}`)
    }

    // The menu: nothing prints until a choice, in the contract's order, and
    // the paper is remembered (#499, decision 29).
    await open(pageUrl)
    for (let tries = 0; tries < 60; tries += 1) {
      await pause(250)
      if (await evaluate("document.readyState === 'complete' && !!document.querySelector('.plantoir-print-button')")) break
    }
    await pause(500)
    // Print, a paper and a way of printing, each by a real pointer (#761).
    const pointer = realPointer({ send, evaluate })
    const menu = JSON.parse(await evaluate(`(() => {
      const box = document.querySelector(".plantoir-print")
      const order = Array.from(box.querySelectorAll(".plantoir-print-menu input, .plantoir-print-menu button")).map((element) => element.value || element.dataset.mode)
      return JSON.stringify({ order, shownBefore: box.querySelector("details").open })
    })()`))
    await pointer.press("document.querySelector('.plantoir-print summary')", "Print")
    menu.shownAfter = await evaluate("document.querySelector('.plantoir-print details').open")
    await pause(1500)
    const printedOnOpen = await evaluate("!!window.__plantoirPrinted")
    // The sentence for Safari's print window shows under the papers only
    // while Landscape is chosen, before that window opens (fix review S2).
    const noteShown = async () => evaluate("(() => { const n = document.querySelector('.plantoir-print-paper-note'); return !!n && n.getBoundingClientRect().height > 0 })()")
    const noteWithPortrait = await noteShown()
    await pointer.press("document.querySelector('.plantoir-print input[value=\"landscape\"]')", "Landscape")
    const noteWithLandscape = await noteShown()
    await pointer.press("document.querySelector('.plantoir-print button[data-mode=\"questionsOnly\"]')", "Questions only")
    const chosen = await waitForPrint()
    await open(pageUrl)
    await pause(2500)
    const remembered = await evaluate("document.querySelector('.plantoir-print input[value=\"landscape\"]')?.checked === true")
    await evaluate("localStorage.removeItem('plantoir-print-paper'); true")
    report.menu = { order: menu.order, printedOnOpen, chosenPageWidth: chosen?.pageWidth ?? null, remembered, noteWithPortrait, noteWithLandscape }
    if (noteWithPortrait || !noteWithLandscape) problems.push("the sentence about Safari's print window does not show under Landscape alone")
    if (menu.order.join(",") !== "portrait,landscape,questionsOnly,answersOnly,withAnswersAtTheEnd") problems.push(`menu order ${menu.order.join(",")}`)
    if (menu.shownBefore || !menu.shownAfter) problems.push("Print did not open the menu")
    if (printedOnOpen) problems.push("opening the menu printed")
    if (!chosen || Math.abs(chosen.pageWidth - 1056) > 2) problems.push("choosing Landscape then Questions only did not print landscape")
    if (!remembered) problems.push("the paper chosen was not remembered")

    // A page that cannot print whole must be refused, never printed short.
    if (tooTallUrl) {
      report.tooTall = {}
      for (const paper of ["portrait", "landscape"]) {
        for (const mode of ["questionsOnly", "withAnswersAtTheEnd"]) {
          await open(`${tooTallUrl}#plantoir-print=${mode}&paper=${paper}`)
          const printed = await waitForPrint()
          const said = (await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")) ?? ""
          const refused = printed === null && said === INCOMPLETE
          report.tooTall[`${mode}/${paper}`] = refused ? "refused" : printed ? `PRINTED ${printed.found}/${printed.expected}` : `said: ${said}`
          if (!refused) problems.push(`the too-tall page was not refused (${mode}/${paper}): ${report.tooTall[`${mode}/${paper}`]}`)
        }
      }
    }

    const worksheet = await printedText(pageUrl)
    // Orientation is the dialog's under ⌘P (printablePages.paper): asked for
    // landscape, Chrome's printer must give landscape, which it does only
    // when the page's own box names no size.
    const sizes = {}
    let commandPNumbers = []
    for (const landscape of [false, true]) {
      const pdf = await send("Page.printToPDF", { landscape, preferCSSPageSize: true, printBackground: false })
      const file = join(work, `commandP-${landscape ? "landscape" : "portrait"}.pdf`)
      writeFileSync(file, Buffer.from(pdf.data, "base64"))
      sizes[landscape ? "landscape" : "portrait"] = (/Page size:\s+([\d.]+ x [\d.]+)/.exec(poppler("pdfinfo", [file])) || [])[1]
      if (!landscape) {
        // ⌘P's code numbers come from the site's own counter; past 99 they
        // broke onto two lines until the digits rule reached ⌘P (review S2).
        const layout = poppler("pdftotext", ["-layout", file, "-"])
        for (let line = 1; line <= CODE_LINES; line += 1) {
          const found = new RegExp(`(\\d+)\\s+n = ${line}\\s+# CODE-`).exec(layout)
          if (!found || Number(found[1]) !== line) commandPNumbers.push(`${line}:${found ? found[1] : "missing"}`)
        }
      }
    }
    await send("Emulation.setEmulatedMedia", { media: "", ...light })
    report.commandP = {
      curriculumOnScreen: CURRICULUM.test(worksheet.onScreen),
      curriculumOnPaper: CURRICULUM.test(worksheet.onPaper),
      practiceOnPaper: /(^|\n)Practice(\n|$)/.test(worksheet.onPaper),
      footnoteOnPaper: FOOTNOTE.test(worksheet.onPaper),
      sizes,
    }
    if (!(report.commandP.curriculumOnScreen && !report.commandP.curriculumOnPaper &&
      report.commandP.practiceOnPaper && report.commandP.footnoteOnPaper)) problems.push("⌘P printed the Curriculum connection or left out what should print")
    if (commandPNumbers.length > 0) problems.push(`⌘P code lines without their own number: ${commandPNumbers.slice(0, 8).join(" ")}`)
    report.commandP.codeNumbersWrong = commandPNumbers.length
    if (sizes.portrait !== "612 x 792" || sizes.landscape !== "792 x 612") problems.push(`⌘P paper ${JSON.stringify(sizes)}: the page decided the orientation, not the dialog`)
    if (plainUrl) {
      const plain = await printedText(plainUrl)
      report.notOptedCommandP = { curriculumOnPaper: CURRICULUM.test(plain.onPaper) }
      if (!report.notOptedCommandP.curriculumOnPaper) problems.push("the page that did not opt in no longer prints its Curriculum connection under ⌘P")
    }
    if (foldedUrl) {
      const readFolded = (words) => ({
        connection: CURRICULUM.test(words) || /Curriculum connection/i.test(words),
        around: words.includes("plantoir-before-box") && words.includes("plantoir-after-box"),
      })
      const commandP = await printedText(foldedUrl)
      await send("Emulation.setEmulatedMedia", { media: "", ...light })
      await open(`${foldedUrl}#plantoir-print=questionsOnly&paper=portrait`)
      const printed = await waitForPrint()
      const handoutWords = (printed ? printed.html : "").replace(/<(style|script)[\s\S]*?<\/\1>/g, "").replace(/<[^>]*>/g, " ")
      report.folded = {
        onScreen: readFolded(commandP.onScreen), commandP: readFolded(commandP.onPaper), handout: readFolded(handoutWords),
      }
      if (!report.folded.onScreen.connection) problems.push("the folded page does not show its Curriculum connection on screen (#1070)")
      for (const way of ["commandP", "handout"]) {
        if (report.folded[way].connection) problems.push(`${way}: a Curriculum connection folded into a box is printed (#1070)`)
        if (!report.folded[way].around) problems.push(`${way}: words beside the folded Curriculum connection are not printed (#1070)`)
      }
    }
    if (plotUrl) {
      report.plotAtTheEndOfASheet = {}
      for (const paper of ["portrait", "landscape"]) {
        let from = null
        let below = 0
        const went = []
        // First where it stands, then down so that its foot ends PAST px
        // beyond the last words of the sheet.
        for (const past of [null, ...PAST]) {
          const space = past === null ? 0 : Math.round(below + past)
          await open(`${plotUrl}?plantoir-check-space=${space}#plantoir-print=questionsOnly&paper=${paper}`)
          const printed = await waitForPrint()
          const run = `the plot page, ${paper}, ${space} px further down`
          if (printed === null) {
            const said = await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")
            problems.push(`${run}: nothing was printed${said ? " - the page said: " + said : ""}`)
            break
          }
          const file = join(keep || work, `plot-page-${paper}-${space}.pdf`)
          await toPdf(printed.html, file, plotUrl)
          const plot = plotOnPaper(file, work)
          for (const problem of plot.problems) problems.push(`${run}: ${problem}`)
          if (plot.problems.length > 0) break
          if (past === null) {
            from = plot.sheet
            below = ((plot.lastWords - plot.end) * 96) / 72
          } else if (plot.sheet > from) went.push(space)
        }
        report.plotAtTheEndOfASheet[paper] = went
        if (went.length === 0 && !problems.some((one) => one.startsWith(`the plot page, ${paper}`))) problems.push(`the plot page, ${paper}: the plot never came to the end of a sheet, so the check would prove nothing`)
      }
    }
    // The page ends with a folded answer: under ⌘P nothing of it is on paper, nor
    // the line the site draws under every page, which stood where it was (#1253).
    // With the browser's backgrounds on, when more would show.
    if (openPlotUrl) {
      const { onScreen } = await printedText(openPlotUrl)
      if (!onScreen.includes(AFTER_OPEN)) problems.push("the page that ends with a folded answer does not show the words before it, so the check would prove nothing (#1253)")
      const pdf = await send("Page.printToPDF", { preferCSSPageSize: true, printBackground: true })
      const file = join(keep || work, "commandP-folded-answer.pdf")
      writeFileSync(file, Buffer.from(pdf.data, "base64"))
      await send("Emulation.setEmulatedMedia", { media: "", ...light })
      const below = inkBelow(file, work, AFTER_OPEN)
      report.commandPFoldedAnswer = below
      if (below.sheet === null) problems.push("⌘P: the words before a folded answer are not on paper (#1253)")
      else if (below.rows > 0 || below.sheetsAfter > 0) problems.push(`⌘P: something is printed where a folded answer was: ${below.rows} rows of dots under the last words, ${below.sheetsAfter} sheets after them (#1253)`)
    }
    if (openPlotUrl) {
      report.openData = {}
      for (const paper of ["portrait", "landscape"]) {
        for (const mode of ["questionsOnly", "withAnswersAtTheEnd"]) {
          const run = `the open plot page, ${mode}/${paper}`
          await open(openPlotUrl)
          for (let tries = 0; tries < 60; tries += 1) {
            await pause(250)
            if (await evaluate("document.readyState === 'complete' && !!document.querySelector('.plantoir-print-button')")) break
          }
          await pointer.press(`document.querySelector("details.pl-statplot-data > summary")`, "the Data line of 60 points")
          const rows = await evaluate(`document.querySelector("details.pl-statplot-data")?.open ? document.querySelectorAll("details.pl-statplot-data tr").length : 0`)
          if (rows !== OPEN_ROWS) problems.push(`${run}: its Data line shows ${rows} rows, not ${OPEN_ROWS}, so the check would prove nothing`)
          await pointer.press("document.querySelector('.plantoir-print summary')", "Print")
          await pointer.press(`document.querySelector('.plantoir-print input[value="${paper}"]')`, paper)
          await pointer.press(`document.querySelector('.plantoir-print button[data-mode="${mode}"]')`, mode)
          const printed = await waitForPrint()
          if (printed === null) {
            const said = await evaluate("document.querySelector('.plantoir-print-status')?.textContent || ''")
            problems.push(`${run}: nothing was printed${said ? " - the page said: " + said : ""}`)
            continue
          }
          const file = join(keep || work, `open-plot-${mode}-${paper}.pdf`)
          await toPdf(printed.html, file, openPlotUrl)
          const plot = plotOnPaper(file, work, OPEN_POINTS)
          for (const problem of plot.problems) problems.push(`${run}: ${problem}`)
          if (!poppler("pdftotext", [file, "-"]).includes(AFTER_OPEN)) problems.push(`${run}: the words after the plot are not on paper`)
          report.openData[`${mode}/${paper}`] = { sheet: plot.sheet, black: plot.black, white: plot.white }
        }
      }
    }
    if (listedUrl) await checkListed(report, problems)
    if (figureUrls.length > 0) await checkFigures(report, problems)
    sayAndFinish(report, problems)
  }
  // A press no pointer could make, or any other error, ends in a FAIL line.
  socket.onopen = () => everyStep().catch((error) => finish(1, "FAIL: " + (error?.stack ?? error)))
}
