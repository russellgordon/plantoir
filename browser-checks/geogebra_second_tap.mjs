// A GeoGebra sketch that did not open the first time opens on the next tap
// (#818), in headless Chrome for Testing.
//
// The page says "Check the connection, then try again", so the next tap must
// really try again. Until #818 it could not: the loader kept what the first
// tap had started, and so did GeoGebra's own loader, so a second tap waited
// for requests that were never coming and the page had to be reloaded.
//
// Each case loads the page afresh, has the SERVER spoil the first request for
// one file a sketch needs, taps the sketch, waits for the contract's
// couldNotLoad with the button back, and taps again with every later request
// answered. The second tap must open it: drawn, its construction there, its
// message gone, its picture for paper made, and every stylesheet of GeoGebra's
// in force. The files are the four a first tap asks for in turn, and the five
// stylesheets and one part of itself the engine asks for as it starts; each is
// spoiled two ways:
//
//   refused   the site answers 503 (the first load FAILS);
//   silent    no answer ever comes (the first load TIMES OUT), as when the
//             network drops for a moment.
//
// The server spoils the request rather than the browser (Fetch.requestPaused)
// so that Chrome's own sharing of a request that is still open, one of the
// ways a second tap can go on waiting for the first, is part of the test.
//
// Further cases:
//   dropped      the connection is broken off, for as long as the first tap
//                lasts (Chrome asks again by itself);
//   late         the silent answer arrives after the second tap, so both the
//                first tap's engine and the second's turn up;
//   between      it arrives after the first tap gave up, before the second;
//   slow         the engine's main file is still arriving, slowly, when the
//                page gives up, and nothing is ever refused: a slow network;
//   still down   the second tap finds the site still refusing everything, so
//                it is the THIRD that must open the sketch;
//   page changed the first tap gives up, and the next is on another page, by
//                the site's own page change;
//   another      the page gives up on a sketch while one opened before it is
//                on the page: that one must go on working.
//
// That a sketch draws does not show that its stylesheets came: Chrome gives a
// stylesheet that was refused an empty sheet, and GeoGebra draws without it
// (#818 review H1). So an unspoiled open is read first: for each stylesheet, a
// rule of its own that changes something only while that stylesheet is in
// force (a computed style, or a font the page has). Every case must show the
// same, with the stylesheets in the same order.
//
// The gate runs 22 of the 62 cases (IN_THE_GATE), about 2 minutes: at least
// one for every way a second tap has been seen to fail (#818 and its review),
// with the five stylesheets spoiled together, since they share one path. The
// rest take the same paths again with another file. RUN THEM ALL, about 5
// minutes, whenever geogebra.inline.ts's loading (loadGeoGebra and what it
// calls, openSketch) or the pinned GeoGebra changes:
//
//   PLANTOIR_SECOND_TAP_ALL=1 node browser-checks/geogebra_second_tap.mjs ...
//
// verify.sh passes that on too. Nearly all the time is each first tap's 4 s
// (SHORT_LIMIT_MS); do not shorten it: on a busy Mac the tap might not reach
// the file it is meant to lose.
//
// The page's own limit (GIVE_UP_MS, 60 s, geogebra.inline.ts) is shortened for
// the FIRST tap only, by a setTimeout in the page that answers that one delay
// sooner: the second tap has the page's whole limit. The limit is read from
// the loader's source, so a loader without it fails here.
//
// Loads nothing but the site it is given, from [::1]: a request to any other
// host once a sketch has been tapped is a failure. The one exception is a font
// file asked for by the theme's own stylesheet, the one the page's HTML links
// to: the page changed to may use a face the first page did not.
//
// The site must be one the image built, or its postscript.js must be loaded as
// that one is, as a module: a module runs in strict mode, where deleting a name
// GeoGebra declared with `var` throws. With a plain script the same loader
// opened every sketch, while on every real site its second tap failed.
//
//   node browser-checks/geogebra_second_tap.mjs <chrome> <site folder> <page> <second page>
//
// <page>'s first and fourth sketches must be from a file, its second from
// commands (verify.sh's GeoGebra Fixture); <second page>'s first from a file
// (GeoGebra Second). One line per case; the last starts
// "OK:" or "FAIL:". No packages: Node 22's own WebSocket.

import { existsSync, mkdtempSync, readFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { realPointer } from "./lib/real_press.mjs"
import { MESSAGE_CEILING_MS } from "./lib/refused_sketch.mjs"
import { startSiteServer } from "./lib/site_server.mjs"
import { endsWith } from "./lib/verdict.mjs"

const [chromePath, siteFolder, page, secondPage, only] = process.argv.slice(2)
if (!chromePath || !siteFolder || !page || !secondPage) {
  console.error("usage: node geogebra_second_tap.mjs <chrome> <site folder> <page> <second page> [<only cases whose name holds this>]")
  process.exit(2)
}

const words = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8")).geogebraFences.words.site
const loader = readFileSync(new URL("../support/quartz/components/scripts/geogebra.inline.ts", import.meta.url), "utf-8")
const LIMIT_MS = Number(/^const GIVE_UP_MS = (\d+)$/m.exec(loader)?.[1])
if (!(LIMIT_MS > 0)) {
  console.log("FAIL: geogebra.inline.ts has no GIVE_UP_MS line, so its limit cannot be shortened for the first tap")
  process.exit(1)
}
// The first tap's limit here. Nothing it waits for ever comes, so its length
// decides nothing but how long the check takes; for the slow case it must end
// before SLOW_MS.
const SHORT_LIMIT_MS = 4000
// How long the engine's main file takes to arrive in the slow case.
const SLOW_MS = 12000
// How long Chrome waits for a request that is still open before it asks for
// the same address again.
const SHARED_WAIT_MS = 19000

const isDeploy = (path) => path.endsWith("/static/geogebra/deployggb.js")
const isStarter = (path) => path.endsWith("/web3d/web3d.nocache.js")
const isEngine = (path) => /\/web3d\/[0-9A-F]{32}\.cache\.js$/.test(path)
// What the engine asks for as it starts, once each.
const STYLES = ["simple-bundle.css", "bundle.css", "keyboard-styles.css", "fonts.css", "greek-font.css"]
const isStyleNamed = (name) => (path) => path.includes("/static/geogebra/HTML5/5.0/css/") && path.endsWith(`/${name}`)
// The engine asks for seven parts of itself at once, and which request comes
// first changes from run to run, so each case names its part. They differ:
//   15        refused, the engine recovers by itself and the first tap opens
//             the sketch; never answered, the next tap asks at an address of
//             its own (askForPartsAnew);
//   5 to 10   refused, the first tap fails; never answered, the next tap opens
//             the sketch too, but only after Chrome's own 20 s wait when the
//             browser has a copy of the part from an earlier visit.
const isPartNumbered = (number) => (path) => /\/web3d\/deferredjs\/[0-9A-F]{32}\/\d+\.cache\.js$/.test(path) && path.endsWith(`/${number}.cache.js`)
const partFor = (how) => isPartNumbered(how === "refused" ? 5 : 15)
const isSketch = (path) => path.endsWith(".ggb")

// The stylesheets of other sites that a page's HTML links to: the theme's
// fonts. Read from the site's files, so nothing added to the page counts.
const themeSheets = new Set()
for (const address of [page, secondPage]) {
  const file = join(siteFolder, decodeURIComponent(address))
  // A page that is not there is reported by the case that opens it.
  const html = existsSync(file) ? readFileSync(file, "utf-8") : ""
  for (const [tag] of html.matchAll(/<link\b[^>]*>/g)) {
    const href = /\bhref="(https:[^"]+)"/.exec(tag)?.[1]
    if (href && /\brel="stylesheet"/.test(tag)) themeSheets.add(new URL(href.replaceAll("&amp;", "&")).href)
  }
}

const CASES = []
const SCRIPTS = [["deployggb.js", isDeploy], ["web3d.nocache.js", isStarter], ["the engine's main file", isEngine], ["a part of the engine", null]]
// What a case's file is: for a part of the engine, the one its fault is for.
const fileFor = (matches, how) => matches ?? partFor(how)
const SHEETS = STYLES.map((name) => [name, isStyleNamed(name)])
const OF_GEOGEBRA = [...SCRIPTS, ...SHEETS]
for (const [file, matches] of [...OF_GEOGEBRA, ["the sketch's own file", isSketch]]) {
  for (const how of ["refused", "silent"]) CASES.push({ name: `${file} ${how}`, matches: fileFor(matches, how), how })
}
for (const [file, matches] of SHEETS) CASES.push({ name: `${file} dropped`, matches, how: "dropped" })
// The first request for EACH of the five, not only the first request.
const isAnyStyle = (path) => SHEETS.some(([, matches]) => matches(path))
for (const how of ["refused", "silent", "dropped"]) CASES.push({ name: `all five stylesheets ${how}`, matches: isAnyStyle, how, files: SHEETS.length })
// One stylesheet stands for the five from here on.
const EACH_KIND = [...SCRIPTS, SHEETS[0]]
for (const [file, matches] of EACH_KIND) {
  CASES.push({ name: `${file} late`, matches: fileFor(matches, "late"), how: "late" })
  CASES.push({ name: `${file} between the taps`, matches: fileFor(matches, "between"), how: "between" })
  for (const how of ["refused", "silent"]) {
    CASES.push({ name: `${file} ${how}, still down at the second tap`, matches: fileFor(matches, how), how, stillDown: true })
    CASES.push({ name: `${file} ${how}, then the page changed`, matches: fileFor(matches, how), how, changePage: true })
  }
}
// One that is not the first, for its place among the others.
CASES.push({ name: `${STYLES[1]} silent, then the page changed`, matches: SHEETS[1][1], how: "silent", changePage: true })
CASES.push({ name: "the engine's main file slow", matches: isEngine, how: "slow" })
CASES.push({ name: "another sketch open, the sketch's own file silent", matches: isSketch, how: "silent", sketch: 3, openFirst: true })

CASES.push({ name: "a part the engine asks for by itself silent", matches: isPartNumbered(5), how: "silent", chromeMayWait: true })

// The cases the gate runs, by name (see the top of this file).
const IN_THE_GATE = [
  ...SCRIPTS.flatMap(([file]) => [`${file} refused`, `${file} silent`]),
  "all five stylesheets refused",
  "all five stylesheets silent",
  "all five stylesheets dropped",
  "bundle.css silent",
  "the sketch's own file silent",
  "web3d.nocache.js late",
  "the engine's main file late",
  "the engine's main file between the taps",
  "web3d.nocache.js refused, still down at the second tap",
  "simple-bundle.css refused, still down at the second tap",
  "web3d.nocache.js silent, then the page changed",
  "bundle.css silent, then the page changed",
  "the engine's main file slow",
  "another sketch open, the sketch's own file silent",
]
const unknown = IN_THE_GATE.filter((name) => !CASES.some((item) => item.name === name))
if (unknown.length > 0) {
  console.log(`FAIL: the gate's list names cases there are not: ${unknown.join("; ")}`)
  process.exit(1)
}
const EVERY_CASE = process.env.PLANTOIR_SECOND_TAP_ALL === "1"

// What the server does with the first request for the case's file, once armed.
let armed = null
let spoiled = 0
const spoiledFiles = new Set()
let letGo = null
// While true, the site refuses everything.
let down = false
const server = await startSiteServer(siteFolder, {
  first: (path, request, response) => {
    const refuse = () => response.writeHead(503, { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "no-store" }).end("not now")
    if (down) {
      refuse()
      return true
    }
    if (armed === null || !armed.matches(path)) return false
    if (armed.how === "slow") {
      // Every request for it is slow: a slow network stays slow.
      spoiled += 1
      const body = readFileSync(join(siteFolder, decodeURIComponent(path)))
      response.writeHead(200, { "Content-Type": "text/javascript; charset=utf-8", "Content-Length": body.length, "Cache-Control": "no-cache" })
      const pieces = 40
      const size = Math.ceil(body.length / pieces)
      let sent = 0
      const step = setInterval(() => {
        response.write(body.subarray(sent * size, (sent + 1) * size))
        sent += 1
        if (sent >= pieces) {
          clearInterval(step)
          response.end()
        }
      }, SLOW_MS / pieces)
      response.on("close", () => clearInterval(step))
      return true
    }
    // Once each, for a case that spoils several files; otherwise once.
    const before = armed.files ? spoiledFiles.has(path) : spoiled > 0
    spoiledFiles.add(path)
    if (armed.how === "dropped") {
      spoiled += 1
      request.socket.destroy()
      return true
    }
    if (before) return false
    spoiled += 1
    if (armed.how === "refused") refuse()
    if (armed.how === "late" || armed.how === "between") {
      letGo = () => {
        response.writeHead(200, { "Content-Type": path.endsWith(".css") ? "text/css; charset=utf-8" : "text/javascript; charset=utf-8", "Cache-Control": "no-cache" })
        response.end(readFileSync(join(siteFolder, decodeURIComponent(path))))
      }
    }
    return true
  },
})

const work = mkdtempSync(join(tmpdir(), "plantoir-geogebra-second-tap-"))
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--window-size=1400,1000",
  "--use-mock-keychain", "--password-store=basic", "--enable-unsafe-swiftshader",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

const finish = endsWith({ browser: chrome, folder: work, ceiling: 1800000, late: "the second taps were not checked", close: () => server.close() })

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

// Put in the page before its own scripts: the loader's limit, sooner while
// `__plantoirFirstTap` is set, and the policy's refusals.
const BEFORE = `(() => {
  window.__plantoirFirstTap = true
  window.__plantoirRefusals = []
  document.addEventListener("securitypolicyviolation", (event) => window.__plantoirRefusals.push(event.violatedDirective + " " + (event.blockedURI || "inline")))
  const real = window.setTimeout
  window.setTimeout = function (handler, delay, ...rest) {
    return real.call(window, handler, delay === ${LIMIT_MS} && window.__plantoirFirstTap ? ${SHORT_LIMIT_MS} : delay, ...rest)
  }
})()`

// In the page: what `proof` reads as, a font's presence or a computed style.
const SHOWS = `const shows = (proof) => {
  if (proof.font) return Array.from(document.fonts).some((font) => font.family.replace(/["']/g, "") === proof.font.replace(/["']/g, "")) ? "present" : "absent"
  const elements = proof.classes.map((name) => Object.assign(document.createElement("div"), { className: name }))
  elements.reduce((outer, inner) => outer.appendChild(inner))
  document.body.appendChild(elements[0])
  const value = getComputedStyle(elements[elements.length - 1]).getPropertyValue(proof.property)
  elements[0].remove()
  return value
};`

async function drive(port) {
  const created = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(created.webSocketDebuggerUrl)
  let id = 0
  const waiting = new Map()
  let offSite = null
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data)
    if (message.id && waiting.has(message.id)) {
      waiting.get(message.id)(message.result ?? message.error)
      waiting.delete(message.id)
      return
    }
    if (message.method === "Network.requestWillBeSent" && offSite !== null) {
      const url = message.params.request.url
      const themeFont = message.params.type === "Font" && themeSheets.has(message.params.initiator?.url)
      if (!themeFont && !url.startsWith(server.origin) && !/^(data|blob|about):/.test(url)) offSite.push(url)
    }
  }
  await new Promise((resolve, reject) => {
    socket.onopen = resolve
    socket.onerror = () => reject(new Error("could not drive the browser"))
  })
  const send = (method, params = {}) => new Promise((resolve) => {
    id += 1
    waiting.set(id, resolve)
    socket.send(JSON.stringify({ id, method, params }))
  })
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    if (answer?.exceptionDetails) return { thrown: answer.exceptionDetails.exception?.description ?? answer.exceptionDetails.text }
    return answer?.result?.value
  }
  const pointer = realPointer({ send, evaluate })
  await send("Network.enable")
  await send("Page.enable")
  await send("Page.addScriptToEvaluateOnNewDocument", { source: BEFORE })

  const figure = (index) => `document.querySelectorAll("figure.pl-geogebra")[${index}]`
  const state = (index) => evaluate(`(() => { const f = ${figure(index)}; const box = f.querySelector(":scope > .pl-geogebra-applet"); const button = f.querySelector(".pl-geogebra-open"); const message = f.querySelector(":scope > .pl-geogebra-message"); const region = f.querySelector(".pl-geogebra-loading"); return { loaded: f.classList.contains("pl-geogebra-loaded") && !!box.querySelector("canvas"), opening: f.classList.contains("pl-geogebra-opening"), button: !button.disabled, boxShown: !box.hidden, words: region ? region.textContent : "", message: message.hidden ? "" : message.textContent } })()`)
  // Waits for the state itself; the ceiling, past the page's whole limit, is
  // only for one that never comes. Answers the last state read.
  const until = async (index, reached) => {
    const started = performance.now()
    for (;;) {
      const now = await state(index)
      if (reached(now)) return { reached: true, now, ms: Math.round(performance.now() - started) }
      if (performance.now() - started >= MESSAGE_CEILING_MS) return { reached: false, now, ms: Math.round(performance.now() - started) }
      await pause(100)
    }
  }
  const press = (index) => pointer.press(`${figure(index)}.querySelector(".pl-geogebra-open")`, `sketch ${index}'s Open button`)
  // The sketch's objects, read through its applet, once a new one is made in
  // it: an applet whose engine was taken away answers nothing.
  const works = (index) => evaluate(`(() => { try { const box = ${figure(index)}.querySelector(".pl-geogebra-applet"); const api = window[box.id.replace(/-box$/, "")]; api.evalCommand("plantoirStillWorks = 7"); return api.getValue("plantoirStillWorks") === 7 && api.getAllObjectNames().length > 1 && api.getPNGBase64(1, false, 96).length > 500 } catch (error) { return String(error) } })()`)

  // Read on an unspoiled open, in the page: for each of GeoGebra's stylesheets,
  // a rule of it that shows only while it is in force, found by turning the
  // stylesheet off and on.
  const findProofs = () => evaluate(`(() => {
    const proofs = {}
    ${SHOWS}
    for (const link of document.head.querySelectorAll("link.ggw_resource")) {
      const name = new URL(link.href).pathname.split("/").pop()
      for (const rule of link.sheet.cssRules) {
        const candidates = []
        if (rule instanceof CSSFontFaceRule) candidates.push({ font: rule.style.getPropertyValue("font-family") })
        else if (rule instanceof CSSStyleRule && /^\\.[A-Za-z][\\w-]*( \\.[A-Za-z][\\w-]*)?$/.test(rule.selectorText)) for (const property of rule.style) candidates.push({ classes: rule.selectorText.replaceAll(".", "").split(" "), property })
        for (const proof of candidates) {
          const on = shows(proof)
          link.sheet.disabled = true
          const off = shows(proof)
          link.sheet.disabled = false
          if (on !== off) { proofs[name] = { ...proof, value: on }; break }
        }
        if (proofs[name]) break
      }
    }
    return proofs
  })()`)
  // The stylesheets whose rule does not show now.
  const missingStyles = (proofs) => evaluate(`(() => { ${SHOWS} return Object.entries(${JSON.stringify(proofs)}).filter(([, proof]) => shows(proof) !== proof.value).map(([name]) => name) })()`)
  // Their order, which decides between two that style the same thing.
  const styleOrder = () => evaluate(`Array.from(document.head.querySelectorAll("link.ggw_resource")).map((link) => new URL(link.href).pathname.split("/").pop()).join(" ")`)
  let proofs = null
  let order = ""

  // One case; answers what went wrong, "" when nothing did.
  const run = async (item) => {
    armed = null
    spoiled = 0
    spoiledFiles.clear()
    letGo = null
    down = false
    offSite = null
    const index = item.sketch ?? 0
    await send("Page.navigate", { url: server.origin + page })
    for (const from = performance.now(); (await evaluate(`document.readyState === "complete" && document.querySelectorAll("figure.pl-geogebra .pl-geogebra-open").length > ${index}`)) !== true;) {
      if (performance.now() - from >= MESSAGE_CEILING_MS) return { why: `${page} has no sketch ${index}` }
      await pause(100)
    }
    // The page's own theme fetches its fonts as it loads, which is Quartz's.
    await evaluate("document.fonts.ready.then(() => true)")
    offSite = []
    if (item.openFirst) {
      await evaluate("window.__plantoirFirstTap = false")
      await press(0)
      const first = await until(0, (now) => now.loaded || now.message !== "")
      if (!first.now.loaded) return { why: `the sketch to stay open did not open: ${JSON.stringify(first.now)}` }
      await evaluate("window.__plantoirFirstTap = true")
    }
    armed = item
    await press(index)
    const gaveUp = await until(index, (now) => now.message !== "" || now.loaded)
    if (spoiled === 0) return { why: "the file was never asked for, so the first tap was not spoiled" }
    if (item.files && spoiledFiles.size !== item.files) return { why: `${spoiledFiles.size} of its ${item.files} files were asked for and spoiled` }
    if (gaveUp.now.message !== words.couldNotLoad || gaveUp.now.loaded) return { why: `the first tap did not end in couldNotLoad: ${JSON.stringify(gaveUp.now)}` }
    if (!gaveUp.now.button || gaveUp.now.opening || gaveUp.now.boxShown || gaveUp.now.words !== "") return { why: `after the first tap the sketch is not back to its button: ${JSON.stringify(gaveUp.now)}` }
    if (item.how === "dropped") armed = null
    if (item.how === "between") {
      letGo()
      // Any length is a fair one: a file still on its way at the second tap
      // is the late case.
      await pause(1000)
    }
    if (item.stillDown) {
      down = true
      await press(index)
      const again = await until(index, (now) => now.message !== "" || now.loaded)
      down = false
      if (again.now.message !== words.couldNotLoad) return { why: `with everything refused, the second tap did not end in couldNotLoad: ${JSON.stringify(again.now)}` }
    }
    if (item.changePage) {
      const changed = await evaluate(`(() => { window.spaNavigate(new URL(${JSON.stringify(server.origin + secondPage)})); return true })()`)
      if (changed !== true) return { why: `the site's own page change did not run: ${JSON.stringify(changed)}` }
      for (const from = performance.now(); (await evaluate(`location.pathname === ${JSON.stringify(new URL(server.origin + secondPage).pathname)} && document.querySelectorAll("figure.pl-geogebra .pl-geogebra-open").length > 1 && ${figure(0)}.querySelector(".pl-geogebra-message").hidden`)) !== true;) {
        if (performance.now() - from >= MESSAGE_CEILING_MS) return { why: `the page change to ${secondPage} did not happen` }
        await pause(100)
      }
    }
    await evaluate("window.__plantoirFirstTap = false")
    await press(index)
    if (item.how === "late") letGo()
    const second = await until(index, (now) => now.loaded || now.message !== "")
    if (!second.now.loaded) return { why: `the next tap did not open it in ${second.ms} ms: ${JSON.stringify(second.now)}` }
    // Not after a wait of the browser's own on a request that is still open
    // (Chrome gives up on sharing one after 20 s, measured).
    if (item.how !== "slow" && !item.chromeMayWait && second.ms > SHARED_WAIT_MS) return { why: `the second tap opened it only after ${second.ms} ms, as long as Chrome waits for the first tap's request` }
    if (second.now.message !== "" || second.now.opening || !second.now.boxShown || second.now.words !== "") return { why: `opened on the second tap, but it does not show as loaded: ${JSON.stringify(second.now)}` }
    // An abandoned first tap that turns up now must leave the sketch alone,
    // so it is given a moment to: the only wait here on the clock, and one
    // that can only miss a fault, never make one.
    if (item.how === "late") await pause(3000)
    for (const each of item.openFirst ? [0, index] : [index]) {
      const answer = await works(each)
      if (answer !== true) return { why: `sketch ${each} is drawn but does not work: ${JSON.stringify(answer)}` }
    }
    const unstyled = await missingStyles(proofs)
    if (!Array.isArray(unstyled) || unstyled.length > 0) return { why: `it opened without GeoGebra's ${JSON.stringify(unstyled)}` }
    const ordered = await styleOrder()
    if (ordered !== order) return { why: `GeoGebra's stylesheets are in the order ${ordered}, not ${order}` }
    await evaluate(`window.dispatchEvent(new Event("beforeprint"))`)
    const pictured = await evaluate(`(${figure(index)}.querySelector(":scope > img.pl-geogebra-print")?.src ?? "").startsWith("data:image/png;base64,")`)
    if (pictured !== true) return { why: "no picture of it was made for paper" }
    // And another sketch on the page opens after it.
    await press(1)
    const next = await until(1, (now) => now.loaded || now.message !== "")
    if (!next.now.loaded) return { why: `the page's next sketch did not open after it: ${JSON.stringify(next.now)}` }
    const refusals = await evaluate("window.__plantoirRefusals")
    if (refusals.length > 0) return { why: `the policy refused ${refusals.join(", ")}` }
    if (offSite.length > 0) return { why: `a request left the site: ${offSite.join(", ")}` }
    return { why: "", ms: second.ms, asked: spoiled }
  }

  const failures = []
  const chosen = CASES.filter((item) => (only === undefined ? EVERY_CASE || IN_THE_GATE.includes(item.name) : item.name.includes(only)))
  if (chosen.length === 0) return finish(1, `FAIL: no case is named ${only}`)
  // The unspoiled open every case is compared with.
  await send("Page.navigate", { url: server.origin + page })
  for (const from = performance.now(); (await evaluate(`document.readyState === "complete" && document.querySelector("figure.pl-geogebra .pl-geogebra-open") !== null`)) !== true;) {
    if (performance.now() - from >= MESSAGE_CEILING_MS) return finish(1, `FAIL: ${page} has no sketch`)
    await pause(100)
  }
  await evaluate("window.__plantoirFirstTap = false")
  await press(0)
  const unspoiled = await until(0, (now) => now.loaded || now.message !== "")
  if (!unspoiled.now.loaded) return finish(1, `FAIL: with nothing spoiled the sketch did not open: ${JSON.stringify(unspoiled.now)}`)
  proofs = await findProofs()
  order = await styleOrder()
  const unread = STYLES.filter((name) => !proofs?.[name])
  if (unread.length > 0) return finish(1, `FAIL: no rule was found that shows ${unread.join(", ")} in force: ${JSON.stringify(proofs)}`)
  console.log(`STYLES: ${JSON.stringify(proofs)}`)
  for (const item of chosen) {
    const answer = await run(item)
    if (answer.why) failures.push(`${item.name}: ${answer.why}`)
    console.log(answer.why ? `NOT OPENED: ${item.name}: ${answer.why}` : `OPENED: ${item.name}: ${answer.ms} ms after the last tap`)
  }
  if (failures.length > 0) return finish(1, `FAIL: ${failures.length} of ${chosen.length} cases: ${failures.join("; ")}`)
  finish(0, `OK: ${chosen.length} of ${CASES.length} cases, each first tap spoiled, each sketch opened by the next tap`)
}
