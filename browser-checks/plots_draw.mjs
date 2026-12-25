// Reads a site's statistical plots (#1093) in headless Chrome for Testing the
// way a student does: on a light page, a dark page and a phone, with the Data
// line pressed and reached by key. On paper they are read by
// print_plain_page.mjs and print_handout.mjs.
//
// The plots are drawn while the site is made, so nothing here waits for an
// engine. What only a browser can say is checked, on verify.sh's Plots Fixture:
//
// 1. every plot is on the page with its size and every bar, box, point or dot
//    it should have, each of which can be seen and is what a pointer at its
//    middle meets, so nothing lies over it (but something that lets the
//    pointer through would not be noticed);
// 2. COLOURS as the browser works them out, on a light page and on a dark one:
//    every letter and number stands out from the page by at least 4.5 to 1,
//    and every bar, box, median, whisker, point and dot, by its fill or its
//    outline, by at least 3 to 1 (plotFences.look.contrast, from WCAG 2.2). The grid and the axis lines
//    are measured and reported, not judged: the numbers carry the meaning;
// 3. no lettering outside its drawing, where the browser would cut it off,
//    and no two pieces of lettering on top of each other, at a laptop's
//    width and at a phone's; on the phone nothing runs off the screen, the
//    Data tables open, and the lettering is still at least SMALLEST px;
// 4. the Data line of every plot is closed when the page opens, a real press
//    opens and closes it, and so do Tab, Enter and Space;
// 5. a block with a mistake in it stays as the teacher typed it, with the
//    contract's sentence for students once there is one and nothing till then;
// 6. every request the page made: none to another site but the ones every
//    page of a site still makes (rendered_rows.json -> thirdPartyHostsToday,
//    which #566 empties), and none for the plot engine's files. NOT seen: a
//    request a worker makes, a WebSocket, and a beacon sent as the page is left.
//    A plot has no script to make one, and the rendered check's "own host" row
//    watches the page that holds its plot for the first two.
//
// The page is served by site_server.mjs, as a host serves it. Kept OUT of
// scripts/ for the reason print_handout.mjs is: it needs a browser on the
// Mac, not the image. No packages: Node 22's own WebSocket.
//
//   node browser-checks/plots_draw.mjs <chrome> <built site folder> [<page address>]
//
// PLANTOIR_PLOTS_CHECK_KEEP=<folder> keeps a picture of the page in each look.

import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { outsidePins } from "./lib/expected_failures.mjs"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { realPointer } from "./lib/real_press.mjs"
import { startSiteServer } from "./lib/site_server.mjs"
import { endsWith } from "./lib/verdict.mjs"

const [chromePath, siteFolder, pageAddress = "/Plots-Fixture"] = process.argv.slice(2)
if (!chromePath || !siteFolder) {
  console.error("usage: node plots_draw.mjs <chrome> <built site folder> [<page address>]")
  process.exit(2)
}

// The Plots Fixture's plots, in order: what each draws and how many of each
// (the names plot_drawing.py gives its marks), and the rows its Data line
// opens to.
const PLOTS = [
  { title: "Getting to school", marks: { bars: 4 }, rows: 2 },
  { title: "Ways to school", marks: { boxes: 2, medians: 2, whiskers: 4, whiskerEnds: 4, outliers: 1 }, rows: 3 },
  { title: "Study and marks", marks: { points: 6 }, rows: 7 },
  { title: "What the line missed", marks: { points: 6, zero: 1 }, rows: 7 },
  { title: "Friday’s quiz", marks: { dots: 6 }, rows: 2 },
]
const MISTAKE = "type: histogram\ntitle: A plot with a mistake\ninterval: 10\n---\n12, fifteen, 17"
// The writer's own floor, not a rule: Apple's least on an iPhone is 11 pt, and
// a plot's smallest lettering there measures 10.3 px (mac-app/notes/1093-e).
const SMALLEST = 10
// A laptop's window and a phone's.
const LAPTOP = { width: 1400, height: 1000, deviceScaleFactor: 1, mobile: false }
const PHONE = { width: 375, height: 812, deviceScaleFactor: 2, mobile: true }
const MOST_TABS = 300

const plotRules = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8")).plotFences
const failedPlotWords = plotRules.errors.whatStudentsSee.words
const { lettering: LETTERING, drawing: DRAWING } = plotRules.look.contrast
const pins = JSON.parse(readFileSync(new URL("rendered_rows.json", import.meta.url), "utf-8")).thirdPartyHostsToday.pinned

const keep = process.env.PLANTOIR_PLOTS_CHECK_KEEP || ""
if (keep) mkdirSync(keep, { recursive: true })
const server = await startSiteServer(siteFolder)
const work = mkdtempSync(join(tmpdir(), "plantoir-plots-check-"))
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--window-size=1400,1000",
  "--use-mock-keychain", "--password-store=basic",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

const finish = endsWith({ browser: chrome, folder: work, ceiling: 180000, late: "the plots were not checked", close: () => server.close() })

const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))

// Everything measured of every plot, in the page as it stands.
const MEASURE = `
(async () => {
  await document.fonts.ready
  const wanted = ${JSON.stringify(PLOTS)}
  const canvas = document.createElement("canvas")
  canvas.width = canvas.height = 1
  const brush = canvas.getContext("2d", { willReadFrequently: true })
  // The colour as the screen has it: \`over\` first, then this one on it.
  const painted = (colour, opacity, over) => {
    brush.globalAlpha = 1
    brush.fillStyle = "rgb(" + over.join(",") + ")"
    brush.fillRect(0, 0, 1, 1)
    brush.globalAlpha = opacity
    brush.fillStyle = colour
    brush.fillRect(0, 0, 1, 1)
    return Array.from(brush.getImageData(0, 0, 1, 1).data).slice(0, 3)
  }
  const light = (colour) => {
    const parts = colour.map((value) => value / 255).map((value) => value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4)
    return 0.2126 * parts[0] + 0.7152 * parts[1] + 0.0722 * parts[2]
  }
  const contrast = (one, other) => {
    const [low, high] = [light(one), light(other)].sort((a, b) => a - b)
    return (high + 0.05) / (low + 0.05)
  }
  const background = (element) => {
    for (let at = element; at; at = at.parentElement) {
      const colour = getComputedStyle(at).backgroundColor
      if (colour !== "rgba(0, 0, 0, 0)" && colour !== "transparent") return painted(colour, 1, [255, 255, 255])
    }
    return [255, 255, 255]
  }
  // How far \`element\`'s fill or outline, whichever is more, stands out.
  const standsOut = (element, over) => {
    const style = getComputedStyle(element)
    let opacity = 1
    for (let at = element; at && at.tagName !== "FIGURE"; at = at.parentElement) opacity *= Number(getComputedStyle(at).opacity)
    if (!element.checkVisibility({ visibilityProperty: true })) return 1
    let most = 1
    if (style.fill !== "none") most = Math.max(most, contrast(painted(style.fill, opacity * Number(style.fillOpacity), over), over))
    if (style.stroke !== "none" && parseFloat(style.strokeWidth) >= 1) most = Math.max(most, contrast(painted(style.stroke, opacity * Number(style.strokeOpacity), over), over))
    return Math.round(most * 100) / 100
  }
  const least = (elements, over) => {
    let lowest = null
    for (const element of elements) {
      const measured = standsOut(element, over)
      if (lowest === null || measured < lowest) lowest = measured
    }
    return lowest
  }
  const plots = []
  Array.from(document.querySelectorAll(".center article figure.pl-statplot:not(.pl-figure-failed)")).forEach((figure, index) => {
    const svg = figure.querySelector(":scope > svg")
    svg.scrollIntoView({ block: "center", behavior: "instant" })
    const details = figure.querySelector("details.pl-statplot-data")
    const table = details ? details.querySelector("table") : null
    const over = background(figure)
    const box = svg.getBoundingClientRect()
    const view = svg.viewBox.baseVal
    const marks = {}
    for (const kind of Object.keys(wanted[index]?.marks ?? {})) {
      const every = Array.from(svg.querySelectorAll("." + kind + "_marks > :is(path, line)"))
      let drawn = 0
      let covered = null
      for (const mark of every) {
        const size = mark.getBoundingClientRect()
        if (Math.max(size.width, size.height) >= 2) drawn += 1
        const met = document.elementFromPoint((size.left + size.right) / 2, (size.top + size.bottom) / 2)
        if (!svg.contains(met)) covered = met ? met.tagName.toLowerCase() + (met.id ? "#" + met.id : "") : "nothing"
      }
      // A box's median lies on the box, not on the page.
      const under = kind === "medians" ? painted(getComputedStyle(svg.querySelector(".boxes_marks > path")).fill, 1, over) : over
      marks[kind] = { drawn, covered, contrast: least(every, under) }
    }
    const letters = Array.from(svg.querySelectorAll("text")).filter((text) => text.textContent.trim() !== "")
    const outside = []
    const together = []
    const boxes = letters.map((text) => text.getBoundingClientRect())
    letters.forEach((text, at) => {
      const own = boxes[at]
      const past = Math.max(box.left - own.left, own.right - box.right, box.top - own.top, own.bottom - box.bottom)
      if (past > 0.5) outside.push(text.textContent + " (" + past.toFixed(1) + " px)")
      for (let other = at + 1; other < boxes.length; other += 1) {
        const across = Math.min(own.right, boxes[other].right) - Math.max(own.left, boxes[other].left)
        const down = Math.min(own.bottom, boxes[other].bottom) - Math.max(own.top, boxes[other].top)
        if (across > 1 && down > 3) together.push(text.textContent + " / " + letters[other].textContent)
      }
    })
    const scale = view.width > 0 ? box.width / view.width : 0
    const sizes = letters.map((text) => parseFloat(getComputedStyle(text).fontSize) * scale)
    plots.push({
      title: figure.querySelector("figcaption")?.textContent.trim() ?? "",
      width: Math.round(box.width * 10) / 10,
      height: Math.round(box.height * 10) / 10,
      shape: view.width > 0 && Math.abs(box.height / box.width - view.height / view.width) < 0.01,
      left: Math.round(box.left * 10) / 10,
      right: Math.round(box.right * 10) / 10,
      letters: letters.length,
      smallest: sizes.length > 0 ? Math.round(Math.min(...sizes) * 10) / 10 : 0,
      lettering: least(letters, over),
      marks,
      grid: least(svg.querySelectorAll(".role-axis-grid line"), over),
      axis: least(svg.querySelectorAll(".role-axis-tick line, .role-axis-domain line"), over),
      outside, together,
      open: details ? details.open : null,
      rows: table && table.checkVisibility() && table.getBoundingClientRect().height > 0 ? table.querySelectorAll("tr").length : 0,
      tableRight: table ? Math.round(table.getBoundingClientRect().right * 10) / 10 : 0,
      dataWord: details ? standsOutText(details.querySelector("summary"), over) : null,
    })
  })
  function standsOutText(element, over) {
    return Math.round(contrast(painted(getComputedStyle(element).color, 1, over), over) * 100) / 100
  }
  return {
    theme: document.documentElement.getAttribute("saved-theme"),
    pageWide: document.documentElement.scrollWidth,
    plots,
  }
})()
`

const AS_TYPED = `
(() => {
  for (const block of document.querySelectorAll(".center article pre")) {
    const lines = Array.from(block.querySelectorAll("[data-line]")).map((line) => line.textContent.replace(/\\n$/, ""))
    if (!lines.join("\\n").includes("fifteen")) continue
    const messages = Array.from(document.querySelectorAll(".center article .pl-figure-message")).map((message) => message.textContent.trim())
    return { typed: lines.join("\\n"), seen: block.checkVisibility() && block.getBoundingClientRect().height > 20, messages }
  }
  return null
})()
`

let buffered = ""
chrome.stderr.on("data", (chunk) => {
  if (buffered === null) return
  buffered += chunk.toString()
  const found = /DevTools listening on (ws:\/\/[^\s]+)/.exec(buffered)
  if (!found) return
  buffered = null
  drive(new URL(found[1]).port).catch((error) => finish(1, "FAIL: " + (error?.stack ?? error)))
})

async function drive(port) {
  const created = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(created.webSocketDebuggerUrl)
  let id = 0
  const waiting = new Map()
  const asked = []
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data)
    if (message.method === "Network.requestWillBeSent") asked.push(message.params.request.url)
    if (message.id && waiting.has(message.id)) {
      waiting.get(message.id)(message)
      waiting.delete(message.id)
    }
  }
  await new Promise((resolve) => (socket.onopen = resolve))
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    id += 1
    waiting.set(id, (message) => (message.error ? reject(new Error(`${method}: ${message.error.message}`)) : resolve(message.result)))
    socket.send(JSON.stringify({ id, method, params }))
  })
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    if (answer.exceptionDetails) throw new Error("in the page: " + (answer.exceptionDetails.exception?.description ?? answer.exceptionDetails.text))
    return answer.result.value
  }
  const until = async (expression, what) => {
    for (const from = performance.now(); performance.now() - from < 20000;) {
      if (await evaluate(expression)) return
      await pause(100)
    }
    throw new Error(what)
  }
  const open = async (theme, screen) => {
    // Off the page first, and what it remembers of its theme forgotten: a
    // page open while the theme changes writes the new one down.
    await send("Page.navigate", { url: "about:blank" })
    await until(`location.href === "about:blank"`, "the browser did not leave the page")
    await send("Storage.clearDataForOrigin", { origin: server.origin, storageTypes: "local_storage" })
    await send("Emulation.setDeviceMetricsOverride", screen)
    await send("Emulation.setEmulatedMedia", { media: "", features: [{ name: "prefers-color-scheme", value: theme }] })
    await send("Page.navigate", { url: server.origin + pageAddress })
    await until(`document.readyState === "complete" && location.pathname === ${JSON.stringify(pageAddress)} && document.documentElement.hasAttribute("saved-theme")`, `${pageAddress} did not load`)
  }
  const picture = async (name) => {
    if (!keep) return
    const { cssContentSize } = await send("Page.getLayoutMetrics")
    const shot = await send("Page.captureScreenshot", { format: "png", captureBeyondViewport: true, clip: { x: 0, y: 0, width: cssContentSize.width, height: cssContentSize.height, scale: 1 } })
    writeFileSync(join(keep, `${name}.png`), Buffer.from(shot.data, "base64"))
  }

  await send("Page.enable")
  await send("Network.enable")
  const pointer = realPointer({ send, evaluate })
  const problems = []
  const report = {}

  // What one look at the page showed, against what it must. `wide` is the
  // screen's own width: a phone's browser widens its window.innerWidth to fit
  // a page that runs off the screen, so the page is not asked.
  const judge = (look, seen, theme, wide) => {
    const say = (what) => problems.push(`${look}: ${what}`)
    report[look] = []
    if (seen.theme !== theme) say(`the page is ${seen.theme}, not ${theme}`)
    if (seen.plots.length !== PLOTS.length) say(`${seen.plots.length} plots on the page, not ${PLOTS.length}`)
    if (seen.pageWide > wide + 1) say(`the page is ${seen.pageWide} px wide on a screen ${wide} px wide`)
    seen.plots.forEach((plot, index) => {
      const wanted = PLOTS[index]
      if (!wanted) return
      const name = `“${wanted.title}”`
      if (plot.title !== wanted.title) say(`plot ${index + 1} is “${plot.title}”, not ${name}`)
      if (plot.width < 200 || plot.height < 60 || !plot.shape) say(`${name} is ${plot.width} by ${plot.height} px${plot.shape ? "" : ", out of its shape"}`)
      if (plot.left < -0.5 || plot.right > wide + 0.5) say(`${name} runs from ${plot.left} to ${plot.right} px on a screen ${wide} px wide`)
      for (const [kind, count] of Object.entries(wanted.marks)) {
        if (plot.marks[kind].drawn !== count) say(`${name} has ${plot.marks[kind].drawn} of its ${count} ${kind} drawn`)
        else if (plot.marks[kind].covered !== null) say(`${name}: one of its ${kind} is covered by ${plot.marks[kind].covered}`)
        else if (plot.marks[kind].contrast < DRAWING) say(`${name}: one of its ${kind} stands out by only ${plot.marks[kind].contrast} to 1`)
      }
      if (plot.letters === 0) say(`${name} has no lettering`)
      if (plot.lettering < LETTERING) say(`${name}: lettering stands out from the page by only ${plot.lettering} to 1`)
      if (plot.dataWord < LETTERING) say(`${name}: the Data line's word stands out by only ${plot.dataWord} to 1`)
      if (plot.outside.length > 0) say(`${name}: lettering cut off at the drawing's edge: ${plot.outside.join(", ")}`)
      if (plot.together.length > 0) say(`${name}: lettering on top of lettering: ${plot.together.join(", ")}`)
      report[look].push({ title: wanted.title, size: `${plot.width}x${plot.height}`, smallest: plot.smallest, lettering: plot.lettering, marks: Object.fromEntries(Object.entries(plot.marks).map(([kind, one]) => [kind, one.contrast])), grid: plot.grid, axis: plot.axis, data: plot.dataWord })
    })
  }
  const closed = (look, seen) => {
    seen.plots.forEach((plot, index) => {
      if (plot.open !== false || plot.rows !== 0) problems.push(`${look}: the Data line of plot ${index + 1} is ${plot.open === null ? "missing" : "open when the page opens"}`)
    })
  }

  // Light and dark, at a laptop's width.
  for (const theme of ["light", "dark"]) {
    await open(theme, LAPTOP)
    const seen = await evaluate(MEASURE)
    judge(theme, seen, theme, LAPTOP.width)
    closed(theme, seen)
    await picture(theme)
  }
  if (report.light.length === 0) return finish(1, "FAIL: " + problems.join("\n  "))

  // The Data line, by a real press.
  const summary = (index) => `document.querySelectorAll(".center article figure.pl-statplot:not(.pl-figure-failed)")[${index}]?.querySelector("details.pl-statplot-data > summary")`
  const plotNow = async (index) => (await evaluate(MEASURE)).plots[index]
  for (let index = 0; index < PLOTS.length; index += 1) {
    const name = `“${PLOTS[index].title}”`
    await pointer.press(summary(index), `the Data line of ${name}`)
    const opened = await plotNow(index)
    if (!opened.open || opened.rows !== PLOTS[index].rows) problems.push(`a press on the Data line of ${name} shows ${opened.rows} rows, not ${PLOTS[index].rows}`)
    await pointer.press(summary(index), `the Data line of ${name}`)
    const shut = await plotNow(index)
    if (shut.open || shut.rows !== 0) problems.push(`a second press on the Data line of ${name} does not close it`)
  }

  // And by key alone, from the top of the page.
  await open("light", LAPTOP)
  const key = async (name, code, text) => {
    await send("Input.dispatchKeyEvent", { type: text ? "keyDown" : "rawKeyDown", key: name, code: name === " " ? "Space" : name, windowsVirtualKeyCode: code, ...(text ? { text } : {}) })
    await send("Input.dispatchKeyEvent", { type: "keyUp", key: name, code: name === " " ? "Space" : name, windowsVirtualKeyCode: code })
  }
  for (let index = 0; index < PLOTS.length; index += 1) {
    const name = `“${PLOTS[index].title}”`
    let reached = false
    for (let tabs = 0; tabs < MOST_TABS && !reached; tabs += 1) {
      await key("Tab", 9)
      reached = await evaluate(`document.activeElement === ${summary(index)}`)
    }
    if (!reached) {
      problems.push(`Tab never reaches the Data line of ${name}`)
      break
    }
    await key("Enter", 13, "\r")
    const opened = await plotNow(index)
    if (!opened.open || opened.rows !== PLOTS[index].rows) problems.push(`Enter on the Data line of ${name} shows ${opened.rows} rows, not ${PLOTS[index].rows}`)
    await key(" ", 32, " ")
    const shut = await plotNow(index)
    if (shut.open || shut.rows !== 0) problems.push(`Space on the open Data line of ${name} does not close it`)
  }

  // A phone, light and dark, then with every Data line opened by a press.
  for (const theme of ["dark", "light"]) {
    await open(theme, PHONE)
    const look = `phone, ${theme}`
    const seen = await evaluate(MEASURE)
    judge(look, seen, theme, PHONE.width)
    closed(look, seen)
    seen.plots.forEach((plot, index) => {
      if (plot.smallest < SMALLEST) problems.push(`${look}: “${PLOTS[index]?.title}” has lettering ${plot.smallest} px high, under ${SMALLEST}`)
    })
    await picture(`phone-${theme}`)
  }
  for (let index = 0; index < PLOTS.length; index += 1) await pointer.press(summary(index), `the Data line of “${PLOTS[index].title}” on a phone`)
  const allOpen = await evaluate(MEASURE)
  if (allOpen.pageWide > PHONE.width + 1) problems.push(`phone, every Data line open: the page is ${allOpen.pageWide} px wide on a screen ${PHONE.width} px wide`)
  allOpen.plots.forEach((plot, index) => {
    if (plot.rows !== PLOTS[index]?.rows) problems.push(`phone: the Data line of plot ${index + 1} shows ${plot.rows} rows`)
    if (plot.tableRight > PHONE.width + 0.5) problems.push(`phone: the Data table of plot ${index + 1} runs to ${plot.tableRight} px`)
  })
  await picture("phone-data-open")

  // The block with a mistake.
  const mistake = await evaluate(AS_TYPED)
  const messages = failedPlotWords === null ? [] : [failedPlotWords]
  if (mistake === null || mistake.typed !== MISTAKE || !mistake.seen) problems.push(`the block with a mistake is not on the page as it was typed: ${JSON.stringify(mistake)}`)
  else if (JSON.stringify(mistake.messages) !== JSON.stringify(messages)) problems.push(`the block with a mistake says ${JSON.stringify(mistake.messages)}, not ${JSON.stringify(messages)}`)

  // Every request, in every look.
  const elsewhere = []
  const engine = new Set()
  let ownRequests = 0
  for (const address of asked) {
    if (/^(data|blob|about):/.test(address)) continue
    const url = new URL(address)
    if (/vega|plot-engine/i.test(url.pathname)) engine.add(address)
    if (url.origin === server.origin) ownRequests += 1
    else elsewhere.push({ host: url.host, path: url.pathname })
  }
  const notAllowed = new Set(outsidePins(elsewhere, pins, "Plots Fixture"))
  for (const one of elsewhere) if (!pins[one.host]) notAllowed.add(`asked ${one.host}${one.path}`)
  if (ownRequests === 0) problems.push("no request was seen at all: the check would prove nothing")
  for (const one of notAllowed) problems.push(`the page ${one}, another site`)
  for (const one of engine) problems.push(`the page asked for the plot engine: ${one}`)
  report.requests = { own: ownRequests, everyPagesOwnToday: elsewhere.length }

  const good = problems.length === 0
  finish(good ? 0 : 1, (good ? "OK: " : `FAIL: ${problems.length}\n  ` + problems.join("\n  ") + "\n") + JSON.stringify(report))
}
