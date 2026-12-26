// Reads a site's statistical plots (#1093) in headless Chrome for Testing the
// way a student does: on a light page, a dark page and a phone, with the Data
// line pressed and reached by key. On paper they are read by
// print_plain_page.mjs and print_handout.mjs.
//
// The plots are drawn while the site is made, so nothing here waits for an
// engine. What only a browser can say is checked, on verify.sh's Plots Fixture:
//
// 1. a plot of every kind is on the page with its size and every bar, box,
//    point, dot, curve and line it should have, each of which can be seen and
//    is what a pointer at its middle meets, so nothing lies over it (but
//    something that lets the pointer through would not be noticed);
// 2. COLOURS as the browser works them out, on a light page and on a dark one:
//    every letter and number stands out from the page by at least 4.5 to 1,
//    and every bar, box, median, whisker, point, dot, curve and line, by its
//    fill or its outline, by at least 3 to 1 (plotFences.look.contrast, from
//    WCAG 2.2); and the bars of a group can be told apart with the colours
//    taken away. The shading under a curve, the grid and the axis lines are
//    measured and reported, not judged: the curve and the numbers carry the
//    meaning;
// 3. no lettering outside its drawing, where the browser would cut it off,
//    and no two pieces of lettering on top of each other, at a laptop's
//    width and at a phone's; on the phone nothing runs off the screen, the
//    Data tables open, and the lettering is still at least SMALLEST px;
// 4. the Data line of every plot that has data is closed when the page opens,
//    a real press opens and closes it, and so do Tab, Enter and Space;
// 5. in place of a block with a mistake in it stands the contract's sentence
//    alone, and nothing typed in it is on the page or in what search reads;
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
import { judgeMistake, judgePlots, MEASURE, PLOTS, THE_MISTAKE } from "./lib/plots_on_the_page.mjs"
import { realPointer } from "./lib/real_press.mjs"
import { startSiteServer } from "./lib/site_server.mjs"
import { endsWith } from "./lib/verdict.mjs"

const [chromePath, siteFolder, pageAddress = "/Plots-Fixture"] = process.argv.slice(2)
if (!chromePath || !siteFolder) {
  console.error("usage: node plots_draw.mjs <chrome> <built site folder> [<page address>]")
  process.exit(2)
}

// Apple's least on an iPhone, 11 pt: plotFences.look.lettering is 11.1 there.
const SMALLEST = 11
// A laptop's window and a phone's.
const LAPTOP = { width: 1400, height: 1000, deviceScaleFactor: 1, mobile: false }
const PHONE = { width: 375, height: 812, deviceScaleFactor: 2, mobile: true }
const MOST_TABS = 300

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

  const judge = (look, seen, theme, wide) => {
    if (seen.theme !== theme) problems.push(`${look}: the page is ${seen.theme}, not ${theme}`)
    for (const problem of judgePlots(seen, { wide })) problems.push(`${look}: ${problem}`)
    report[look] = seen.plots.map((plot) => ({ title: plot.title, size: `${plot.width}x${plot.height}`, smallest: plot.smallest, lettering: plot.lettering, marks: Object.fromEntries(Object.entries(plot.marks).map(([kind, one]) => [kind, one.contrast])), looks: plot.looks, grid: plot.grid, axis: plot.axis, data: plot.dataWord }))
  }
  // With a plot missing, or one too many, nothing after it is where PLOTS says:
  // the check ends there, with what it has found.
  const wrongCount = (seen) => {
    if (seen.plots.length === PLOTS.length) return false
    finish(1, `FAIL: ${problems.length}\n  ` + problems.join("\n  "))
    return true
  }
  const closed = (look, seen) => {
    seen.plots.forEach((plot, index) => {
      if (plot.open === true || plot.rows !== 0) problems.push(`${look}: the Data line of plot ${index + 1} is open when the page opens`)
    })
  }

  // Light and dark, at a laptop's width.
  for (const theme of ["light", "dark"]) {
    await open(theme, LAPTOP)
    const seen = await evaluate(MEASURE)
    judge(theme, seen, theme, LAPTOP.width)
    if (wrongCount(seen)) return
    closed(theme, seen)
    await picture(theme)
  }

  // The Data line, by a real press.
  // One that no pointer could make is a problem like another, and hides none.
  const press = async (control, what) => {
    try {
      await pointer.press(control, what)
    } catch (error) {
      problems.push(error.message)
    }
  }
  const withData = []
  PLOTS.forEach((plot, index) => { if (plot.rows !== null) withData.push(index) })
  const summary = (index) => `document.querySelectorAll(".center article figure.pl-statplot:not(.pl-figure-failed)")[${index}]?.querySelector("details.pl-statplot-data > summary")`
  const plotNow = async (index) => (await evaluate(MEASURE)).plots[index]
  for (const index of withData) {
    const name = `“${PLOTS[index].title}”`
    await press(summary(index), `the Data line of ${name}`)
    const opened = await plotNow(index)
    if (!opened.open || opened.rows !== PLOTS[index].rows) problems.push(`a press on the Data line of ${name} shows ${opened.rows} rows, not ${PLOTS[index].rows}`)
    await press(summary(index), `the Data line of ${name}`)
    const shut = await plotNow(index)
    if (shut.open || shut.rows !== 0) problems.push(`a second press on the Data line of ${name} does not close it`)
  }

  // And by key alone, from the top of the page.
  await open("light", LAPTOP)
  const key = async (name, code, text) => {
    await send("Input.dispatchKeyEvent", { type: text ? "keyDown" : "rawKeyDown", key: name, code: name === " " ? "Space" : name, windowsVirtualKeyCode: code, ...(text ? { text } : {}) })
    await send("Input.dispatchKeyEvent", { type: "keyUp", key: name, code: name === " " ? "Space" : name, windowsVirtualKeyCode: code })
  }
  for (const index of withData) {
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
    if (wrongCount(seen)) return
    closed(look, seen)
    seen.plots.forEach((plot, index) => {
      if (plot.smallest < SMALLEST) problems.push(`${look}: “${PLOTS[index]?.title}” has lettering ${plot.smallest} px high, under ${SMALLEST}`)
    })
    await picture(`phone-${theme}`)
  }
  for (const index of withData) await press(summary(index), `the Data line of “${PLOTS[index].title}” on a phone`)
  const allOpen = await evaluate(MEASURE)
  if (allOpen.pageWide > PHONE.width + 1) problems.push(`phone, every Data line open: the page is ${allOpen.pageWide} px wide on a screen ${PHONE.width} px wide`)
  allOpen.plots.forEach((plot, index) => {
    if (plot.rows !== (PLOTS[index]?.rows ?? 0)) problems.push(`phone: the Data line of plot ${index + 1} shows ${plot.rows} rows`)
    if (plot.tableRight > PHONE.width + 0.5) problems.push(`phone: the Data table of plot ${index + 1} runs to ${plot.tableRight} px`)
  })
  await picture("phone-data-open")

  // The block with a mistake.
  problems.push(...judgeMistake(await evaluate(THE_MISTAKE)))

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
