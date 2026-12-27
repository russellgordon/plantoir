// My Progress (#545) in headless Chrome for Testing, the way a student uses
// it, against a server this check starts itself
// (contracts/shared-rules.json -> myProgress).
//
// On the verify fixture's `Progress Fixture` (three items under its success
// criteria, linked from `Unit 1, Day 2`) and the section's My Progress page.
// The section may hold other pages with success criteria - a real course
// has many - so every assertion is on the fixture's OWN row, by its page
// name, and every total is worked out from the manifest the site serves and
// the ticks in the browser, never assumed (the director's ruling, 2026-10-19):
//
//  1. the sidebar's second entry is My Progress, directly under All Classes;
//     Key Links links it once, as its first bullet;
//  2. on a fresh profile the fixture's row reads 1 / 4 under "Unit 1, Day 2"
//     (the teacher's [x] counts as done until unticked - Q5),
//     in the "Unit 1" table, every table closed, the hint line shown, no
//     box anywhere on the page (read-only), and the totals agree with the
//     manifest; no date line under the title (Q6);
//  3. tick two of the fixture's boxes with the mouse, go to My Progress by
//     the site's own navigation: 3 / 4, totals agreeing;
//  4. reload: still 3 / 4;
//  5. untick one on the fixture, go Back: 2 / 4;
//  6. the site's data cleared (a fresh profile for this site): 1 / 4;
//  7. nothing reported to the console.
//
// #595, the two menus (myProgress.filter): everything on arrival; one unit,
// then a span of dates, each leaving exactly the pages the manifest's own
// dates say, tables, totals and counts alike; the date boxes only with Custom
// Dates, holding the first and the last class; nothing matching says so in
// place of the totals; a level left open is still open once everything is back;
// and the choice is not remembered. The totals, or the sentence in their
// place, are one live region that stays put, so a screen reader says the
// counts a choice changed. A club has the dates menu alone, and a page with
// nothing but Other pages neither (the site's manifest, altered).
//
// #595, the page on PAPER (⌘P, background graphics off, as a browser prints
// by default; myProgress.page.printing), in the light and the dark theme: every
// word the page shows is on the paper whole, nothing inside a level the student
// left closed is, and each open item's mark is drawn in ink, its tick inside it
// exactly when the student has it ticked. Needs poppler, as print_plain_page.mjs
// does. PLANTOIR_PROGRESS_CHECK_KEEP=<folder> keeps the PDFs there.
//
// #602 (v1.8.3): the pinned My Progress link has All Classes' computed colour
// and opacity (and weight), in light and in dark (`saved-theme`), and the
// same colour under the mouse; another top-level page keeps Quartz's page
// look (0.75 opacity), so nothing else in the sidebar changed.
// #603 (v1.8.3): every level - unit, class, page row - is closed on a first
// visit and with the site's data cleared, and as the student left it on a
// return by the sidebar's link or a reload; every count sits in a pill;
// an item reads as body text; each class's count is the sum of its pages'; a
// plain click on a unit opens it alone, Option-click opens it and every
// class and page beneath it (and closes them all again); opened with the mouse on its marker, the fixture's row lists its
// four items in page order, the ticked ones marked - exactly as many as its
// count, each the manifest's own reading of this browser's ticks - each a
// link to the fixture at its success-criteria heading; a click on one lands
// there.
//
// Kept OUT of scripts/ for the reason task_boxes.mjs is: it needs a browser
// on the Mac, not the image. No packages: Node 22's own WebSocket.
//
//   node browser-checks/my_progress.mjs <chrome> <site folder>

import { execFileSync } from "node:child_process"
import { createServer } from "node:http"
import { mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { extname, join, normalize } from "node:path"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { boxInkBefore } from "./lib/paper_ink.mjs"
import { realPointer } from "./lib/real_press.mjs"

const [chromePath, siteFolder] = process.argv.slice(2)
if (!chromePath || !siteFolder) {
  console.error("usage: node my_progress.mjs <chrome> <site folder>")
  process.exit(2)
}

const RULES = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8")).myProgress
const WORDS = RULES.words
const FIXTURE = "Progress Fixture"
const FIXTURE_SLUG = "Progress-Fixture"
const FIXTURE_CLASS = "Unit 1, Day 2"
const FIXTURE_UNIT = "Unit 1"
// Four items count; the teacher wrote the third ticked ([x]), which counts as
// done until the student unticks it (ruling Q5).
const TOTAL = 4
const TEACHER_TICKED = 1
const countOf = (done, total) => WORDS.count.replace("{done}", String(done)).replace("{total}", String(total))

const TYPES = {
  ".html": "text/html; charset=utf-8", ".css": "text/css", ".js": "text/javascript", ".mjs": "text/javascript",
  ".json": "application/json", ".wasm": "application/wasm", ".svg": "image/svg+xml", ".png": "image/png",
  ".ico": "image/x-icon", ".woff2": "font/woff2", ".xml": "application/xml", ".txt": "text/plain",
}

// Set for the last part of the run: the site's own manifest made into a
// club's, or into one of a site whose classes link no page that counts.
let manifestServed = null

function serve() {
  const server = createServer((request, response) => {
    let path = decodeURIComponent(new URL(request.url, "http://x").pathname)
    if (path.endsWith("/")) path += "index.html"
    if (path === "/progress-manifest.json" && manifestServed !== null) {
      response.writeHead(200, { "Content-Type": "application/json", "Cache-Control": "no-cache" })
      response.end(JSON.stringify(manifestServed))
      return
    }
    let file = normalize(join(siteFolder, path))
    if (!file.startsWith(normalize(siteFolder))) {
      response.writeHead(403).end()
      return
    }
    try {
      if (statSync(file).isDirectory()) file = join(file, "index.html")
    } catch {
      try {
        statSync(file + ".html")
        file = file + ".html"
      } catch {
        response.writeHead(404).end("not found")
        return
      }
    }
    try {
      const body = readFileSync(file)
      response.writeHead(200, { "Content-Type": TYPES[extname(file)] ?? "application/octet-stream", "Cache-Control": "no-cache" })
      response.end(request.method === "HEAD" ? undefined : body)
    } catch {
      response.writeHead(404).end("not found")
    }
  })
  return new Promise((resolve) => {
    server.listen(0, "127.0.0.1", () => resolve({ server, port: server.address().port }))
  })
}

const work = mkdtempSync(join(tmpdir(), "plantoir-my-progress-"))
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--window-size=1280,900",
  "--use-mock-keychain", "--password-store=basic",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

let siteServer = null
function finish(code, message) {
  console.log(message)
  siteServer?.server.close()
  chrome.kill()
  setTimeout(() => {
    rmSync(work, { recursive: true, force: true })
    process.exit(code)
  }, 300)
}
setTimeout(() => finish(1, "FAIL: My Progress was not checked within 180 s"), 180000)
const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))

// What the page shows, read in the page: the fixture's row and the class and
// table it sits in, every table's summary, the totals, and whether the
// manifest's numbers, with this browser's ticks, give the same totals.
const READ = `(async () => {
  const holder = document.querySelector("[data-plantoir-progress]")
  if (!holder) return { holder: false }
  const tables = []
  for (const details of holder.querySelectorAll("details.plantoir-progress-unit")) {
    const spans = details.querySelectorAll(":scope > summary > span")
    tables.push({ label: spans[0]?.textContent, count: spans[1]?.textContent, open: details.open })
  }
  let row = null
  const lists = []
  for (const details of holder.querySelectorAll("details.plantoir-progress-items")) lists.push(details.open)
  for (const link of holder.querySelectorAll("tr.plantoir-progress-page summary > a")) {
    if (link.textContent !== ${JSON.stringify(FIXTURE)}) continue
    const line = link.closest("tr")
    const items = []
    const groups = []
    for (const label of line.querySelectorAll("li.plantoir-progress-group")) {
      const next = label.nextElementSibling?.querySelector("a")?.textContent ?? null
      const style = getComputedStyle(label)
      groups.push({ text: label.textContent, before: next, weight: style.fontWeight, color: style.color })
    }
    for (const item of line.querySelectorAll("li.plantoir-progress-item")) {
      const itemLink = item.querySelector("a")
      items.push({ text: itemLink?.textContent, ticked: item.dataset.ticked, state: item.querySelector(".plantoir-progress-state")?.textContent,
                   href: itemLink ? new URL(itemLink.href).pathname + new URL(itemLink.href).hash : null,
                   shown: itemLink ? itemLink.checkVisibility() : false,
                   weight: itemLink ? getComputedStyle(itemLink).fontWeight : null, color: itemLink ? getComputedStyle(itemLink).color : null })
    }
    const unit = line.closest("details.plantoir-progress-unit")?.querySelector(":scope > summary > span")?.textContent
    const under = line.closest("details.plantoir-progress-day")?.querySelector(":scope > summary > span")?.textContent ?? null
    row = { count: line.querySelector("td.plantoir-progress-count")?.textContent, under,
            unit, href: new URL(link.href).pathname, open: link.closest("details")?.open, items, groups }
  }
  // #603: every class's level, its count beside its name, and its pages'
  // counts added up; and how many of each level are open.
  const days = []
  for (const day of holder.querySelectorAll("details.plantoir-progress-day")) {
    const spans = day.querySelectorAll(":scope > summary > span")
    let done = 0
    let total = 0
    for (const cell of day.querySelectorAll("td.plantoir-progress-count")) {
      const [a, b] = cell.textContent.split("/")
      done += Number(a)
      total += Number(b)
    }
    days.push({ label: spans[0]?.textContent, count: spans[1]?.textContent, sum: [done, total], open: day.open })
  }
  const openCount = (selector) => { let open = 0; let all = 0; for (const d of holder.querySelectorAll(selector)) { all += 1; if (d.open) open += 1 } return [open, all] }
  const levels = { units: openCount("details.plantoir-progress-unit"), days: openCount("details.plantoir-progress-day"), rows: openCount("details.plantoir-progress-items") }
  const totals = []
  for (const item of holder.querySelectorAll(".plantoir-progress-totals li")) {
    const spans = item.querySelectorAll("span")
    totals.push({ label: spans[0]?.textContent, count: spans[1]?.textContent })
  }
  const manifest = await (await fetch("/progress-manifest.json", { cache: "no-cache" })).json()
  const expected = { overall: [0, 0] }
  let fixtureItems = null
  const add = (label, page) => {
    let done = 0
    const answers = []
    for (const item of page.items) {
      const value = localStorage.getItem("plantoir:task:/:" + page.slug + ":" + item.id)
      const isDone = value === "1" || (value === null && item.checked)
      if (isDone) done += 1
      answers.push({ text: item.text, ticked: isDone ? "true" : "false", anchor: item.anchor, group: item.group ?? "" })
    }
    if (page.slug === ${JSON.stringify(FIXTURE_SLUG)}) fixtureItems = answers
    expected[label] = expected[label] ?? [0, 0]
    expected[label][0] += done
    expected[label][1] += page.items.length
    expected.overall[0] += done
    expected.overall[1] += page.items.length
  }
  for (const unit of manifest.units) for (const known of unit.classes) for (const page of known.pages) add(unit.label, page)
  for (const page of manifest.other.pages) add(manifest.other.label, page)
  // Every count in a pill: a summary's or a total's count span is one, a
  // page's Ticked cell holds one.
  let counts = 0
  let inPills = 0
  for (const found of holder.querySelectorAll(".plantoir-progress-count")) {
    if (found.tagName === "TH") continue
    counts += 1
    const pill = found.tagName === "TD" ? found.querySelector(":scope > .plantoir-progress-pill") : (found.classList.contains("plantoir-progress-pill") ? found : null)
    if (pill && pill.textContent === found.textContent && getComputedStyle(pill).fontWeight === "400") inPills += 1
  }
  const bodyColor = getComputedStyle(holder.querySelector(".plantoir-progress-intro")).color
  return { holder: true, tables, row, days, levels, lists, counts, inPills, bodyColor, fixtureItems, totals, expected, boxes: holder.querySelectorAll("input").length,
           hint: holder.querySelector(".plantoir-progress-hint") !== null }
})()`

let buffered = ""
chrome.stderr.on("data", (chunk) => {
  connect(chunk).catch((error) => finish(1, "FAIL: could not drive the browser: " + (error?.stack ?? error)))
})

async function connect(chunk) {
  if (buffered === null) return
  buffered += chunk.toString()
  const found = /DevTools listening on (ws:\/\/[^\s]+)/.exec(buffered)
  if (!found) return
  buffered = null
  const devtools = new URL(found[1]).port
  const created = await (await fetch(`http://127.0.0.1:${devtools}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(created.webSocketDebuggerUrl)
  let id = 0
  const waiting = new Map()
  const consoleErrors = []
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
      return
    }
    if (message.method === "Runtime.exceptionThrown") {
      consoleErrors.push(message.params.exceptionDetails?.exception?.description ?? message.params.exceptionDetails?.text)
    }
    if (message.method === "Runtime.consoleAPICalled" && message.params.type === "error") {
      consoleErrors.push(message.params.args.map((arg) => arg.value ?? arg.description).join(" "))
    }
  }
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    if (answer?.exceptionDetails) throw new Error(JSON.stringify(answer.exceptionDetails).slice(0, 400))
    return answer?.result?.value
  }
  const waitForTable = async () => {
    for (let tries = 0; tries < 40; tries += 1) {
      if (await evaluate("document.querySelector('[data-plantoir-progress] .plantoir-progress-totals') !== null")) return true
      await pause(150)
    }
    return false
  }
  const open = async (url) => {
    await send("Page.navigate", { url })
    for (let tries = 0; tries < 80; tries += 1) {
      await pause(250)
      if ((await evaluate("document.readyState")) === "complete") {
        await pause(400)
        return true
      }
    }
    return false
  }
  const go = async (url) => {
    await evaluate(`window.spaNavigate(new URL(${JSON.stringify(url)}))`)
    await pause(700)
  }
  // A real press, which a pointer there must be able to make (#761).
  const pointer = realPointer({ send, evaluate })
  const clickBox = async (index) => {
    await pointer.press(`document.querySelectorAll("input.plantoir-task")[${index}]`, `task box ${index}`)
    await pause(150)
  }
  const problems = []
  const expect = (what, ok, detail) => {
    if (!ok) problems.push(`${what}${detail === undefined ? "" : ": " + JSON.stringify(detail).slice(0, 500)}`)
  }
  // The fixture's row, and every total the page shows against the manifest.
  // `folded`: whether this drawing should find every level closed - a first
  // visit, or the site's data cleared. Otherwise the levels are as the
  // student left them (#603), checked where the run opened them.
  const checkPage = async (when, done, folded = true) => {
    if (!(await waitForTable())) {
      expect(`${when}: My Progress drew its totals`, false)
      return null
    }
    const seen = await evaluate(READ)
    expect(`${when}: the fixture's row reads ${countOf(done, TOTAL)} under ${FIXTURE_CLASS} in ${FIXTURE_UNIT}`,
      seen.row !== null && seen.row.count === countOf(done, TOTAL) && seen.row.under === FIXTURE_CLASS && seen.row.unit === FIXTURE_UNIT
        && seen.row.href === "/" + FIXTURE_SLUG, seen.row)
    const overall = seen.totals[0]
    expect(`${when}: the overall total is the manifest's with this browser's ticks`,
      overall?.label === WORDS.overall && overall.count === countOf(...seen.expected.overall), { overall, expected: seen.expected.overall })
    for (const line of seen.totals.slice(1)) {
      const want = seen.expected[line.label]
      expect(`${when}: ${line.label}'s total is the manifest's`, want !== undefined && line.count === countOf(...want), { line, want })
    }
    if (folded) expect(`${when}: every table is closed`, seen.tables.length > 0 && seen.tables.every((table) => table.open === false), seen.tables)
    expect(`${when}: every count is in a pill, in regular weight`, seen.counts > 0 && seen.inPills === seen.counts, { counts: seen.counts, inPills: seen.inPills })
    expect(`${when}: no box can be ticked here`, seen.boxes === 0, seen.boxes)
    if (folded) {
      expect(`${when}: every page's list of items is closed`, seen.lists.length > 0 && seen.lists.every((open) => open === false), seen.lists)
      expect(`${when}: every class is closed`, seen.days.length > 0 && seen.days.every((day) => day.open === false), seen.days)
    }
    for (const day of seen.days) {
      expect(`${when}: ${day.label}'s count is the sum of its pages'`, day.count === countOf(...day.sum), day)
    }
    return seen
  }
  // #603: open the fixture's unit and its row with the mouse - on the row's
  // marker, beside its name, never on the link - and read its list.
  // `modifiers` 1 is Option (Alt), as Chrome's DevTools protocol numbers it.
  const click = async (node, what, options) => {
    await pointer.press(node, what, options)
    await pause(200)
  }
  const clickMarker = (summary, what, modifiers = 0) => click(summary, what, { fromLeft: 4, modifiers })
  const levelOf = (selector) => evaluate(`(() => {
    const summary = ${selector}
    if (!summary) return null
    return { open: summary.parentElement.open }
  })()`)
  const FIXTURE_ROW_SUMMARY = `Array.from(document.querySelectorAll("[data-plantoir-progress] tr.plantoir-progress-page summary")).find((summary) => summary.querySelector("a")?.textContent === ${JSON.stringify(FIXTURE)})`
  const expandFixture = async (when, done) => {
    const unitSummary = `document.querySelector("[data-plantoir-progress] tr.plantoir-progress-page summary")?.closest("details.plantoir-progress-unit") && ${FIXTURE_ROW_SUMMARY}?.closest("details.plantoir-progress-unit")?.querySelector(":scope > summary")`
    const unitPoint = await levelOf(unitSummary)
    if (unitPoint === null) {
      expect(`${when}: the fixture's unit table was found`, false)
      return null
    }
    if (!unitPoint.open) await clickMarker(unitSummary, "the marker of the fixture's unit")
    const classSummary = `${FIXTURE_ROW_SUMMARY}?.closest("details.plantoir-progress-day")?.querySelector(":scope > summary")`
    const dayPoint = await levelOf(classSummary)
    if (dayPoint === null) {
      expect(`${when}: the fixture's class was found`, false)
      return null
    }
    if (!dayPoint.open) await clickMarker(classSummary, "the marker of the fixture's class")
    const rowPoint = await levelOf(FIXTURE_ROW_SUMMARY)
    if (rowPoint === null) {
      expect(`${when}: the fixture's row was found`, false)
      return null
    }
    if (!rowPoint.open) await clickMarker(FIXTURE_ROW_SUMMARY, "the marker of the fixture's row")
    const seen = await evaluate(READ)
    const row = seen.row
    expect(`${when}: the marker opened the fixture's row and did not follow its link`,
      row !== null && row.open === true && (await evaluate("location.pathname")) === "/My-Progress", row)
    const items = row?.items ?? []
    let markedCount = 0
    for (const item of items) if (item.ticked === "true") markedCount += 1
    expect(`${when}: the row lists its ${TOTAL} items, ${done} marked ticked - its count`,
      items.length === TOTAL && markedCount === done && row.count === countOf(markedCount, items.length), { count: row?.count, items })
    const want = seen.fixtureItems ?? []
    let agrees = items.length === want.length
    for (let index = 0; agrees && index < items.length; index += 1) {
      const anchor = want[index].anchor ? "#" + want[index].anchor : ""
      agrees = items[index].text === want[index].text && items[index].ticked === want[index].ticked && items[index].shown
        && items[index].state === (want[index].ticked === "true" ? WORDS.itemTicked : WORDS.itemNotTicked)
        && items[index].href === "/" + FIXTURE_SLUG + anchor && anchor !== ""
    }
    expect(`${when}: each listed item is the manifest's - its words, this browser's tick, a link to its heading`, agrees, { items, want })
    expect(`${when}: an item reads as body text - regular weight, the page's text colour`,
      items.length > 0 && items.every((item) => item.weight === "400" && item.color === seen.bodyColor), { bodyColor: seen.bodyColor, items })
    // #603: the section's two sub-headings, each once, bold in the text
    // colour, directly above the first item under it in the manifest.
    const wantGroups = []
    let lastGroup = ""
    for (const item of want) {
      if (item.group !== "" && item.group !== lastGroup) wantGroups.push({ text: item.group, before: item.text })
      lastGroup = item.group
    }
    const groups = row?.groups ?? []
    let groupsAgree = wantGroups.length === 2 && groups.length === wantGroups.length
    for (let index = 0; groupsAgree && index < groups.length; index += 1) {
      groupsAgree = groups[index].text === wantGroups[index].text && groups[index].before === wantGroups[index].before
        && Number(groups[index].weight) >= 600 && groups[index].color === seen.bodyColor
    }
    expect(`${when}: the two sub-headings label their items, bold in the page's text colour`, groupsAgree, { groups, wantGroups })
    expect(`${when}: the listed words are the fixture's own`, items[0]?.text === "I can name a variable" && items[3]?.text === "I can read an error message",
      items.map((item) => item.text))
    return seen
  }

  // #595: the page as it stands, printed in both themes and read back.
  const SHOWN = `(() => {
    const holder = document.querySelector("[data-plantoir-progress]")
    const tidy = (text) => text.replace(/\\s+/g, " ").trim()
    const shown = []
    const closed = []
    for (const element of holder.querySelectorAll("p, summary > span, summary > a, .plantoir-progress-totals span, th, .plantoir-progress-pill, li.plantoir-progress-group, li.plantoir-progress-item > a, label > span, label > select")) {
      const text = tidy(element.tagName === "SELECT" ? element.selectedOptions[0].textContent : element.textContent)
      if (text === "") continue
      if (element.checkVisibility()) shown.push(text)
      else closed.push(text)
    }
    const items = []
    for (const item of holder.querySelectorAll("li.plantoir-progress-item")) {
      if (item.checkVisibility()) items.push({ text: tidy(item.querySelector("a").textContent), ticked: item.dataset.ticked === "true" })
    }
    return { shown, closed: closed.filter((text) => !shown.includes(text) && !/^[0-9]+ \\/ [0-9]+$/.test(text)), items }
  })()`
  const paperSaid = []
  const checkPaper = async (when, wantItems) => {
    for (const theme of ["light", "dark"]) {
      const features = [{ name: "prefers-color-scheme", value: theme }]
      await send("Emulation.setEmulatedMedia", { media: "", features })
      await evaluate(`document.documentElement.setAttribute("saved-theme", ${JSON.stringify(theme)})`)
      const screen = await evaluate(SHOWN)
      await send("Emulation.setEmulatedMedia", { media: "print", features })
      // With background graphics on, the dark page prints dark: the marks
      // carry their own white, which a browser leaves out with them off.
      const markFill = await evaluate(`(() => { const mark = document.querySelector("[data-plantoir-progress] .plantoir-progress-mark"); return mark ? getComputedStyle(mark).backgroundColor : null })()`)
      if (theme === "dark") expect(`${when}, on paper (dark): the marks can be seen with background graphics on`, markFill === "rgb(255, 255, 255)", markFill)
      const pdf = await send("Page.printToPDF", { printBackground: false, paperWidth: 8.5, paperHeight: 11 })
      await send("Emulation.setEmulatedMedia", { media: "", features })
      const name = `${when.replace(/[^a-z0-9]+/gi, "-")}-${theme}`
      const folder = join(work, name)
      mkdirSync(folder)
      const file = join(folder, "page.pdf")
      writeFileSync(file, Buffer.from(pdf.data, "base64"))
      if (process.env.PLANTOIR_PROGRESS_CHECK_KEEP) writeFileSync(join(process.env.PLANTOIR_PROGRESS_CHECK_KEEP, name + ".pdf"), Buffer.from(pdf.data, "base64"))
      const paper = execFileSync("pdftotext", [file, "-"], { encoding: "utf-8", stdio: ["ignore", "pipe", "ignore"] }).replace(/\s+/g, "")
      // Without its spaces: a count's own are narrow enough for pdftotext to drop.
      const onPaper = (text) => paper.includes(text.replace(/\s+/g, ""))
      const lost = screen.shown.filter((text) => !onPaper(text))
      expect(`${when}, on paper (${theme}): every word the page shows is there whole`, screen.shown.length > 0 && lost.length === 0, { lost })
      const extra = screen.closed.filter(onPaper)
      expect(`${when}, on paper (${theme}): nothing from a level left closed`, extra.length === 0, { extra })
      expect(`${when}, on paper (${theme}): ${wantItems} items open to print`, screen.items.length === wantItems, screen.items)
      for (const item of screen.items) {
        const ink = boxInkBefore(file, folder, item.text.split(" "))
        expect(`${when}, on paper (${theme}): ${JSON.stringify(item.text)} has its mark in ink, ${item.ticked ? "ticked" : "empty"}`,
          ink.found === true && (item.ticked ? ink.inside >= 20 : ink.inside <= 3), ink)
        paperSaid.push(`${theme} ${item.ticked ? "ticked" : "empty"} ${ink.inside}`)
      }
    }
    await send("Emulation.setEmulatedMedia", { media: "", features: [{ name: "prefers-color-scheme", value: "light" }] })
    await evaluate(`document.documentElement.setAttribute("saved-theme", "light")`)
  }

  // #595: the two menus. What they leave is worked out here from the
  // manifest's own dates, never by the page's code.
  const MENUS = `(() => {
    const holder = document.querySelector("[data-plantoir-progress]")
    const read = (label) => ({ word: label.querySelector("span").textContent, value: label.querySelector("select, input").value,
      options: Array.from(label.querySelectorAll("option")).map((option) => option.textContent),
      chosen: label.querySelector("select")?.selectedOptions[0].textContent ?? null, shown: label.checkVisibility() })
    const pages = []
    for (const link of holder.querySelectorAll("tr.plantoir-progress-page summary > a")) pages.push(link.textContent)
    return { menus: Array.from(holder.querySelectorAll("label")).map(read), pages: pages.sort(),
             tables: Array.from(holder.querySelectorAll("details.plantoir-progress-unit > summary > span:first-child")).map((span) => span.textContent),
             totals: Array.from(holder.querySelectorAll(".plantoir-progress-totals li")).map((line) => line.textContent),
             empty: holder.querySelector(".plantoir-progress-empty")?.textContent ?? null, hint: holder.querySelector(".plantoir-progress-hint") !== null,
             said: holder.querySelector("[role=status]")?.textContent ?? null, sameRegion: window.plantoirStatus === holder.querySelector("[role=status]") }
  })()`
  // Chosen as a student does: a press on the control, then its keys.
  const key = async (name, code, text) => {
    await send("Input.dispatchKeyEvent", { type: "keyDown", key: name, code: name, windowsVirtualKeyCode: code, ...(text ? { text } : {}) })
    await send("Input.dispatchKeyEvent", { type: "keyUp", key: name, code: name, windowsVirtualKeyCode: code })
  }
  const control = (index) => `document.querySelectorAll("[data-plantoir-progress] label")[${index}]?.querySelector("select, input")`
  // A menu: pressed, then the item's first letter until the menu is on it (a
  // letter pressed again goes to the next item that begins with it), Return.
  // Not the arrows or the whole words: in headless Chrome on a Mac the arrows
  // do nothing in an open menu and a space ends the typing (measured).
  // A browser joins letters typed within a second into one word, so the last
  // choice's letters are given that second first.
  const choose = async (index, words) => {
    await pause(1100)
    await click(control(index), `menu ${index}`)
    for (let tries = 0; tries < 12; tries += 1) {
      await key(words[0], words.toUpperCase().charCodeAt(0), words[0])
      await pause(100)
      if ((await evaluate(MENUS)).menus[index]?.chosen === words) break
    }
    await key("Enter", 13, "\r")
    await pause(200)
    const seen = await evaluate(MENUS)
    expect(`the menu took ${JSON.stringify(words)}`, seen.menus[index]?.chosen === words, seen.menus[index])
    return seen
  }
  // A date box: each part typed where it is. Which part comes first is the
  // browser's own (its region), so the orders are tried until the box says
  // the day.
  const setDay = async (index, day) => {
    const [year, month, date] = day.split("-")
    for (const order of [[year, month, date], [month, date, year], [date, month, year]]) {
      await click(control(index), `date box ${index}`, { fromLeft: 10 })
      for (let part = 0; part < 3; part += 1) {
        for (let back = 0; back < 3; back += 1) await key("ArrowLeft", 37)
        for (let on = 0; on < part; on += 1) await key("ArrowRight", 39)
        for (const digit of order[part]) await key(digit, digit.charCodeAt(0), digit)
      }
      if ((await evaluate(`${control(index)}.value`)) === day) break
    }
    await pause(200)
    const seen = await evaluate(MENUS)
    expect(`the date box took ${day}`, seen.menus[index]?.value === day, seen.menus[index])
    return seen
  }
  // Every page the manifest has, with its unit, its class's day and its count.
  const everyPage = () => evaluate(`(async () => {
    const manifest = await (await fetch("/progress-manifest.json", { cache: "no-cache" })).json()
    const found = []
    const add = (page, unit, day) => {
      let done = 0
      for (const item of page.items) {
        const value = localStorage.getItem("plantoir:task:/:" + page.slug + ":" + item.id)
        if (value === "1" || (value === null && item.checked)) done += 1
      }
      found.push({ title: page.title, unit, day, done, total: page.items.length })
    }
    for (const unit of manifest.units) for (const known of unit.classes) for (const page of known.pages) add(page, unit.label, known.date.slice(0, 10))
    for (const page of manifest.other.pages) add(page, null, null)
    return found
  })()`)
  const checkMenus = async () => {
    const words = { ...WORDS, unitMenu: "Unit:", allUnits: "All Units", noMatches: "No pages match these choices. To see everything, choose All Units and All Dates." }
    const pages = await everyPage()
    const units = []
    const days = []
    for (const page of pages) {
      if (page.unit !== null && !units.includes(page.unit)) units.push(page.unit)
      if (page.day !== null) days.push(page.day)
    }
    days.sort()
    const agrees = (when, seen, matches) => {
      const want = pages.filter(matches)
      let done = 0
      let total = 0
      for (const page of want) { done += page.done; total += page.total }
      expect(`${when}: exactly the pages the choice leaves, counted`, want.length > 0
        ? JSON.stringify(seen.pages) === JSON.stringify(want.map((page) => page.title).sort()) && seen.totals[0] === words.overall + countOf(done, total) && seen.empty === null
        : seen.pages.length === 0 && seen.tables.length === 0 && seen.totals.length === 0 && seen.empty === words.noMatches, { seen, want })
      expect(`${when}: a screen reader is told the counts, or that nothing matches, and nothing else`,
        seen.sameRegion && seen.said !== null && seen.said === (want.length > 0 ? seen.totals.join("") : words.noMatches), { said: seen.said, sameRegion: seen.sameRegion })
    }
    await evaluate(`window.plantoirStatus = document.querySelector("[data-plantoir-progress] [role=status]"); true`)
    const first = await evaluate(MENUS)
    expect("the two menus: their words, their items in order, everything chosen, no date boxes",
      JSON.stringify(first.menus.map((menu) => [menu.word, menu.chosen, menu.options])) === JSON.stringify([
        [words.unitMenu, words.allUnits, [words.allUnits, ...units]],
        [words.datesMenu, words.allDates, [words.allDates, words.last7Days, words.last30Days, words.customDates]]]), first.menus)
    agrees("every unit, every date", first, () => true)
    // A level the choice leaves out keeps its place in what is remembered,
    // though the student opens and closes others meanwhile.
    const last = `Array.from(document.querySelectorAll("[data-plantoir-progress] details.plantoir-progress-unit")).pop()?.querySelector(":scope > summary")`
    const leftOut = first.tables.length > 1 && first.tables[first.tables.length - 1] !== FIXTURE_UNIT
    expect("the site has a table beside the fixture's unit to leave out", leftOut, first.tables)
    if (leftOut && !(await levelOf(last)).open) await clickMarker(last, "the last table's marker")
    agrees(FIXTURE_UNIT, await choose(0, FIXTURE_UNIT), (page) => page.unit === FIXTURE_UNIT)
    await clickMarker(FIXTURE_ROW_SUMMARY, "the fixture's row, closed")
    await clickMarker(FIXTURE_ROW_SUMMARY, "the fixture's row, opened again")
    agrees("back to every unit", await choose(0, words.allUnits), () => true)
    if (leftOut) expect("a table left open, then left out by the menu, is open when it is back", (await levelOf(last)).open === true)
    expect("a level left open is open again once everything is back", allOpen(await fixtureLevels()), await fixtureLevels())
    const now = new Date()
    const dayBefore = (count) => {
      const day = new Date(now.getFullYear(), now.getMonth(), now.getDate() - count, 12)
      return `${day.getFullYear()}-${String(day.getMonth() + 1).padStart(2, "0")}-${String(day.getDate()).padStart(2, "0")}`
    }
    for (const [value, count] of [["last7Days", 6], ["last30Days", 29]]) {
      agrees(words[value], await choose(1, words[value]), (page) => page.day !== null && page.day >= dayBefore(count) && page.day <= dayBefore(0))
    }
    const custom = await choose(1, words.customDates)
    expect("Custom Dates shows two date boxes, holding the first and the last class",
      JSON.stringify(custom.menus.slice(2).map((box) => [box.word, box.value, box.shown])) === JSON.stringify([[words.customFrom, days[0], true], [words.customTo, days[days.length - 1], true]]), custom.menus)
    agrees("Custom Dates as they come", custom, (page) => page.day !== null)
    const fixtureDay = pages.find((page) => page.title === FIXTURE)?.day
    await setDay(2, fixtureDay)
    agrees("the fixture's own day", await setDay(3, fixtureDay), (page) => page.day === fixtureDay)
    await checkPaper("the fixture's own day", TOTAL)
    await setDay(2, "2001-01-01")
    const none = await setDay(3, "2001-01-02")
    agrees("two days with no class", none, () => false)
    const back = await choose(1, words.allDates)
    expect("the date boxes go with Custom Dates", back.menus.length === 2, back.menus)
    agrees("back to every date", back, () => true)
    expect("the levels are still as they were left", allOpen(await fixtureLevels()), await fixtureLevels())
    await choose(0, FIXTURE_UNIT)
    await open(progress())
    await waitForTable()
    const again = await evaluate(MENUS)
    expect("the choice is not remembered", again.menus[0]?.chosen === words.allUnits && again.menus[1]?.chosen === words.allDates, again.menus)
    return pages.length
  }
  // A club, and a page with nothing but Other pages.
  const checkFewerMenus = async () => {
    const whole = await evaluate(`(async () => await (await fetch("/progress-manifest.json", { cache: "no-cache" })).json())()`)
    const classes = []
    for (const unit of whole.units) classes.push(...unit.classes)
    const words = { ...whole.words, unitMenu: "", allUnits: "", noMatches: WORDS.noMatchesWithoutUnits }
    manifestServed = { ...whole, words, units: [{ label: "All Meetings", classes }] }
    await open(progress())
    await waitForTable()
    const club = await evaluate(MENUS)
    expect("a club has the dates menu alone", club.menus.length === 1 && club.menus[0].word === WORDS.datesMenu && club.menus[0].chosen === WORDS.allDates
      && club.tables[0] === "All Meetings", club)
    await choose(0, WORDS.customDates)
    await setDay(1, "2001-01-01")
    const none = await setDay(2, "2001-01-02")
    expect("a club with no match is not told of units", none.empty === WORDS.noMatchesWithoutUnits && none.said === none.empty, none)
    const pages = []
    for (const known of classes) pages.push(...known.pages)
    manifestServed = { ...whole, units: [], other: { ...whole.other, pages: [...pages, ...whole.other.pages] } }
    await open(progress())
    await waitForTable()
    const others = await evaluate(MENUS)
    expect("a page with nothing but Other pages has no menu, and its pages", others.menus.length === 0 && others.tables.length === 1
      && others.tables[0] === WORDS.otherPages && others.pages.length === pages.length + whole.other.pages.length, others)
    manifestServed = null
  }
  const progress = () => `http://127.0.0.1:${siteServer.port}/My-Progress`

  // #603: whether the fixture's unit, class and row are open.
  const fixtureLevels = () => evaluate(`(() => {
    const row = ${FIXTURE_ROW_SUMMARY}?.parentElement
    return { unit: row?.closest("details.plantoir-progress-unit")?.open ?? null, day: row?.closest("details.plantoir-progress-day")?.open ?? null, row: row?.open ?? null }
  })()`)
  const allOpen = (levels) => levels.unit === true && levels.day === true && levels.row === true

  socket.onopen = async () => {
    try {
      await send("Page.enable")
      await send("Runtime.enable")
      siteServer = await serve()
      const base = `http://127.0.0.1:${siteServer.port}`
      const fixture = `${base}/${FIXTURE_SLUG}`
      const progress = `${base}/My-Progress`

      // 1. The sidebar and Key Links.
      if (!(await open(fixture))) return finish(1, "FAIL: the fixture did not load")
      const sidebar = await evaluate(`Array.from(document.querySelectorAll(".explorer .explorer-ul > li")).slice(0, 3)
        .map((item) => (item.querySelector(".folder-title, a")?.textContent ?? "").trim())`)
      expect("the sidebar's second entry is My Progress, directly under All Classes",
        sidebar[0] === "All Classes" && sidebar[1] === WORDS.title, sidebar)
      expect("the fixture's boxes are tickable", (await evaluate("document.querySelectorAll('input.plantoir-task').length")) === 6)
      await go(`${base}/Key-Links`)
      const keyLinks = await evaluate(`(() => {
        const links = Array.from(document.querySelectorAll("article a.internal")).filter((a) => new URL(a.href).pathname === "/My-Progress")
        const first = document.querySelector("article li a.internal")
        return { links: links.length, first: first ? new URL(first.href).pathname : null }
      })()`)
      expect("Key Links links My Progress once, as its first bullet", keyLinks.links === 1 && keyLinks.first === "/My-Progress", keyLinks)
      // #602: the pinned link looks like All Classes beside it, in both
      // themes and under the mouse; a top-level page keeps the page look.
      // Read on Key Links, where neither it nor the fixture (a top-level
      // page) is the current page, which Quartz marks in its own colour.
      const LOOK = `(() => {
        const read = (link) => { if (!link) return null; const style = getComputedStyle(link); return { color: style.color, opacity: style.opacity, weight: style.fontWeight, family: style.fontFamily } }
        const top = Array.from(document.querySelectorAll(".explorer .explorer-ul > li"))
        const find = (words) => { for (const item of top) { const link = item.querySelector(".folder-title, a"); if (link && link.textContent.trim() === words) return link } return null }
        let page = null
        for (const item of top) { const link = item.querySelector(":scope > a:not(.active)"); if (link && link.textContent.trim() !== ${JSON.stringify(WORDS.title)}) { page = link; break } }
        return { classes: read(find("All Classes")), progress: read(find(${JSON.stringify(WORDS.title)})), otherPage: page ? { name: page.textContent.trim(), ...read(page) } : null }
      })()`
      // Drawn as a folder title, as All Classes is (the pin dresses it; no
      // rule of ours styles it).
      const shape = await evaluate(`(() => {
        const shapeOf = (words) => {
          for (const item of document.querySelectorAll(".explorer .explorer-ul > li")) {
            const link = item.querySelector(".folder-title, :scope > a")
            if (link && link.textContent.trim() === words) {
              return { tag: link.tagName, cls: link.className, inFolderContainer: link.closest(".folder-container") !== null, chevron: item.querySelector(".folder-icon") !== null, attrs: link.getAttributeNames().sort().join(",") }
            }
          }
          return null
        }
        return { classes: shapeOf("All Classes"), progress: shapeOf(${JSON.stringify(WORDS.title)}) }
      })()`)
      expect("My Progress in the sidebar is drawn as All Classes is: an a.folder-title in a folder container, no chevron, the same attributes",
        shape.classes !== null && shape.progress !== null && JSON.stringify(shape.progress) === JSON.stringify(shape.classes) && shape.progress.cls === "folder-title", shape)
      for (const theme of ["light", "dark"]) {
        await evaluate(`document.documentElement.setAttribute("saved-theme", ${JSON.stringify(theme)})`)
        // Quartz eases a link's colour (base.scss `transition`): read after it.
        await pause(800)
        const look = await evaluate(LOOK)
        expect(`${theme}: My Progress in the sidebar has All Classes' colour, opacity, weight and face`,
          look.classes !== null && look.progress !== null && look.progress.color === look.classes.color && look.progress.opacity === look.classes.opacity
            && look.progress.weight === look.classes.weight && look.progress.family === look.classes.family, look)
        expect(`${theme}: another top-level page keeps the page look (0.75)`, look.otherPage !== null && look.otherPage.opacity === "0.75", look.otherPage)
        const hovered = []
        for (const words of ["All Classes", WORDS.title]) {
          const point = await evaluate(`(() => { for (const item of document.querySelectorAll(".explorer .explorer-ul > li")) { const link = item.querySelector(".folder-title, a"); if (link && link.textContent.trim() === ${JSON.stringify(words)}) { link.scrollIntoView({ block: "center", behavior: "instant" }); const area = link.getBoundingClientRect(); return { x: area.left + area.width / 2, y: area.top + area.height / 2 } } } return null })()`)
          if (point === null) { hovered.push(null); continue }
          await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: point.x, y: point.y })
          await pause(800)
          // Colour AND opacity: a page link turns the same colour under the
          // mouse but stays at 0.75 (#603 review 3).
          hovered.push(await evaluate(`(() => { const link = document.elementFromPoint(${point.x}, ${point.y})?.closest("a"); if (!link) return null; const style = getComputedStyle(link); return style.color + " @ " + style.opacity })()`))
        }
        await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: 1270, y: 890 })
        expect(`${theme}: under the mouse, My Progress has All Classes' colour and opacity`, hovered[0] !== null && hovered[0] === hovered[1], hovered)
      }
      await evaluate(`document.documentElement.setAttribute("saved-theme", "light")`)

      // 2. A fresh profile.
      await go(progress)
      const fresh = await checkPage("a fresh profile", TEACHER_TICKED)
      expect("a fresh profile: the hint line is shown", fresh?.hint === true)
      // #603: a plain click opens the unit alone; Option-click opens it and
      // every class and page beneath it, items shown; Option-click again
      // closes them all.
      const UNIT_SUMMARY = `${FIXTURE_ROW_SUMMARY}?.closest("details.plantoir-progress-unit")?.querySelector(":scope > summary")`
      const levelsInside = `(() => {
        const unit = ${FIXTURE_ROW_SUMMARY}?.closest("details.plantoir-progress-unit")
        const count = (selector) => { let open = 0; let all = 0; for (const d of unit.querySelectorAll(selector)) { all += 1; if (d.open) open += 1 } return [open, all] }
        let shown = 0
        for (const link of unit.querySelectorAll("li.plantoir-progress-item a")) if (link.checkVisibility()) shown += 1
        return { unit: unit.open, days: count("details.plantoir-progress-day"), rows: count("details.plantoir-progress-items"),
                 items: unit.querySelectorAll("li.plantoir-progress-item").length, shown }
      })()`
      const unitPoint = await levelOf(UNIT_SUMMARY)
      if (unitPoint !== null) {
        await clickMarker(UNIT_SUMMARY, "the unit's marker")
        const plain = await evaluate(levelsInside)
        expect("a plain click opens the unit alone", plain.unit === true && plain.days[0] === 0 && plain.rows[0] === 0 && plain.days[1] > 0, plain)
        await clickMarker(UNIT_SUMMARY, "the unit's marker")
        await clickMarker(UNIT_SUMMARY, "the unit's marker, with Option", 1)
        const all = await evaluate(levelsInside)
        expect("Option-click opens the unit, every class and every page beneath it, their items shown",
          all.unit === true && all.days[0] === all.days[1] && all.rows[0] === all.rows[1] && all.rows[1] > 0 && all.items > 0 && all.shown === all.items, all)
        await clickMarker(UNIT_SUMMARY, "the unit's marker, with Option", 1)
        const none = await evaluate(levelsInside)
        expect("Option-click again closes them all", none.unit === false && none.days[0] === 0 && none.rows[0] === 0, none)
      } else {
        expect("the fixture's unit was found for the Option-click", false)
      }
      await expandFixture("a fresh profile", TEACHER_TICKED)
      expect("no date line under the title", (await evaluate("document.querySelector('.content-meta') === null")) === true)

      // 3. Two ticks on the fixture (its second and third boxes are the
      // first two counted ones: the first box is before any heading).
      await go(fixture)
      await clickBox(1)
      await clickBox(2)
      const stored = await evaluate(`Object.keys(localStorage).filter((key) => key.startsWith("plantoir:task:/:${FIXTURE_SLUG}:")).length`)
      expect("two ticks were kept", stored === 2, stored)
      await go(progress)
      const ticked = await checkPage("after two ticks", TEACHER_TICKED + 2, false)
      expect("after two ticks: no hint line", ticked?.hint === false)
      const opened = await expandFixture("after two ticks", TEACHER_TICKED + 2)
      // A listed item is a link to the fixture at its heading.
      const target = opened?.row?.items?.[0]?.href ?? ""
      const itemLink = `${FIXTURE_ROW_SUMMARY}?.closest("td")?.querySelector("li.plantoir-progress-item a")`
      if (await evaluate(`!!${itemLink}`)) await click(itemLink, "a listed item's link", { fromLeft: 20 })
      await pause(700)
      const landed = await evaluate(`({ at: location.pathname + location.hash, heading: location.hash !== "" && document.getElementById(decodeURIComponent(location.hash.slice(1)))?.tagName })`)
      expect("a listed item's link lands on the fixture at its success-criteria heading",
        target !== "" && landed.at === target && /^H[1-6]$/.test(landed.heading ?? ""), { target, landed })
      // Back to My Progress by the site's own link (the sidebar's): the
      // unit, class and row the student opened are still open (#603).
      const sidebarLink = (words, links) => `Array.from(document.querySelectorAll(".explorer .explorer-ul > li")).map((item) => item.querySelector(${JSON.stringify(links)})).find((link) => link && link.textContent.trim() === ${JSON.stringify(words)})`
      const progressLink = sidebarLink(WORDS.title, ".folder-title, :scope > a")
      if (await evaluate(`!!${progressLink}`)) await click(progressLink, "My Progress in the sidebar")
      await pause(700)
      await checkPage("back by the sidebar's link", TEACHER_TICKED + 2, false)
      const cameBack = await fixtureLevels()
      expect("back by the sidebar's link: the unit, class and row opened are still open", allOpen(cameBack) && (await evaluate("location.pathname")) === "/My-Progress", cameBack)
      // #602 (Russell, build 2): away from My Progress by the sidebar, the
      // entry is back to All Classes' look - no current-page colour left on
      // it - with the mouse away from the sidebar.
      const fixtureLink = sidebarLink(FIXTURE, ":scope > a")
      if (await evaluate(`!!${fixtureLink}`)) await click(fixtureLink, "the fixture in the sidebar", { fromLeft: 20 })
      await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: 1270, y: 890 })
      await pause(900)
      const away = await evaluate(`(() => {
        const look = {}
        for (const item of document.querySelectorAll(".explorer .explorer-ul > li")) {
          const link = item.querySelector(".folder-title, a")
          const words = link?.textContent.trim()
          if (words === "All Classes" || words === ${JSON.stringify(WORDS.title)}) look[words] = { color: getComputedStyle(link).color, opacity: getComputedStyle(link).opacity, active: link.classList.contains("active") }
        }
        return { at: location.pathname, look }
      })()`)
      const classesLook = away.look["All Classes"]
      const progressLook = away.look[WORDS.title]
      expect("away from My Progress by the sidebar: the entry looks like All Classes again",
        away.at === "/" + FIXTURE_SLUG && classesLook !== undefined && progressLook !== undefined && progressLook.active === false
          && progressLook.color === classesLook.color && progressLook.opacity === classesLook.opacity, away)

      // 4. A reload.
      await open(progress)
      await checkPage("after a reload", TEACHER_TICKED + 2, false)
      const reloaded = await fixtureLevels()
      expect("after a reload: the unit, class and row opened are still open", allOpen(reloaded), reloaded)

      // 5. Untick one, then Back.
      await go(fixture)
      await clickBox(2)
      await evaluate("history.back()")
      await pause(900)
      await checkPage("after an untick and Back", TEACHER_TICKED + 1, false)
      await expandFixture("after an untick and Back", TEACHER_TICKED + 1)
      await checkPaper("open, two ticked", TOTAL)
      const chosenFrom = await checkMenus()
      await checkFewerMenus()

      // 6. The site's data cleared: a fresh profile for this site.
      await send("Storage.clearDataForOrigin", { origin: base, storageTypes: "local_storage" })
      await open(progress)
      await checkPage("after the site's data was cleared", TEACHER_TICKED)
      await checkPaper("every level closed", 0)

      expect("nothing was reported to the console", consoleErrors.length === 0, consoleErrors)
      if (problems.length > 0) {
        return finish(1, "FAIL: " + problems.join("\nFAIL: "))
      }
      finish(0, `OK: My Progress second in the sidebar and first in Key Links; ${FIXTURE}'s row under ${FIXTURE_CLASS} read 1 / 4 fresh (the teacher's [x]), 3 / 4 after two ticks and after a reload, 2 / 4 after an untick and Back, 1 / 4 with the site's data cleared; every total agreed with the manifest (${fresh?.totals?.length ?? 0} totals); read-only, every table closed; #602 the pinned link All Classes' colour, opacity and weight in light and dark and under the mouse, another top-level page still 0.75; #603 every level - unit, class, page - closed on a first visit and with the site's data cleared, and as the student left them back by the sidebar's link and after a reload; every count in a pill; items as body text; each class's count the sum of its pages', a plain click opening the unit alone and Option-click it and everything beneath (Option-click again closing all), the fixture's row opened by its marker listing its 4 items with 1, 3 and 2 marked as its count says, each linking to its heading, one click landing there; #595 printed in light and dark, every word shown on the paper, nothing from a closed level, inked pixels inside each mark: ${paperSaid.join(", ")}; the two menus over ${chosenFrom} pages, one unit, the last 7 and 30 days, custom dates and no match, each page and count as the manifest's dates say, the choice not remembered, the counts in one live region; a club with the dates menu alone; no menu with only Other pages`)
    } catch (error) {
      finish(1, "FAIL: " + (error?.stack ?? error))
    }
  }
}
