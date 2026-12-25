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
// message gone, and its picture for paper made. The files are the four a
// first tap asks for in turn, and one stylesheet and one part of itself of
// those the engine asks for as it starts; each is spoiled two ways:
//
//   refused   the site answers 503 (the first load FAILS). A connection
//             broken off would not do: Chrome asks again by itself;
//   silent    no answer ever comes (the first load TIMES OUT), as when the
//             network drops for a moment.
//
// The server spoils the request rather than the browser (Fetch.requestPaused)
// so that Chrome's own sharing of a request that is still open, one of the
// ways a second tap can go on waiting for the first, is part of the test.
//
// Three more cases:
//   late       the silent answer arrives after the second tap, so both the
//              first tap's engine and the second's turn up;
//   slow       the engine's main file is still arriving, slowly, when the
//              page gives up, and nothing is ever refused: a slow network;
//   another    the page gives up on a sketch while one opened before it is
//              on the page: that one must go on working.
//
// The page's own limit (GIVE_UP_MS, 60 s, geogebra.inline.ts) is shortened for
// the FIRST tap only, by a setTimeout in the page that answers that one delay
// sooner: the second tap has the page's whole limit. The limit is read from
// the loader's source, so a loader without it fails here.
//
// Loads nothing but the site it is given, from [::1]: a request to any other
// host once a sketch has been tapped is a failure.
//
//   node browser-checks/geogebra_second_tap.mjs <chrome> <site folder> <page>
//
// <page>'s first and fourth sketches must be from a file, its second from
// commands (verify.sh's GeoGebra Fixture). One line per case; the last starts
// "OK:" or "FAIL:". No packages: Node 22's own WebSocket.

import { mkdtempSync, readFileSync, rmSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { realPointer } from "./lib/real_press.mjs"
import { MESSAGE_CEILING_MS } from "./lib/refused_sketch.mjs"
import { startSiteServer } from "./lib/site_server.mjs"

const [chromePath, siteFolder, page, only] = process.argv.slice(2)
if (!chromePath || !siteFolder || !page) {
  console.error("usage: node geogebra_second_tap.mjs <chrome> <site folder> <page> [<only cases whose name holds this>]")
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
const isStyle = (path) => path.endsWith("/css/bundles/simple-bundle.css")
const isPart = (path) => /\/web3d\/deferredjs\/[0-9A-F]{32}\/\d+\.cache\.js$/.test(path)
const isSketch = (path) => path.endsWith(".ggb")

const CASES = []
for (const [file, matches] of [["deployggb.js", isDeploy], ["web3d.nocache.js", isStarter], ["the engine's main file", isEngine], ["a stylesheet of the engine's", isStyle], ["a part of the engine", isPart], ["the sketch's own file", isSketch]]) {
  for (const how of ["refused", "silent"]) CASES.push({ name: `${file} ${how}`, matches, how })
}
for (const [file, matches] of [["deployggb.js", isDeploy], ["web3d.nocache.js", isStarter], ["the engine's main file", isEngine], ["a stylesheet of the engine's", isStyle], ["a part of the engine", isPart]]) {
  CASES.push({ name: `${file} late`, matches, how: "late" })
}
CASES.push({ name: "the engine's main file slow", matches: isEngine, how: "slow" })
CASES.push({ name: "another sketch open, the sketch's own file silent", matches: isSketch, how: "silent", sketch: 3, openFirst: true })

// What the server does with the first request for the case's file, once armed.
let armed = null
let spoiled = 0
let letGo = null
const server = await startSiteServer(siteFolder, {
  first: (path, request, response) => {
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
    if (spoiled > 0) return false
    spoiled += 1
    if (armed.how === "refused") response.writeHead(503, { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "no-store" }).end("not now")
    if (armed.how === "late") {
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

let finished = false
function finish(code, message) {
  if (finished) return
  finished = true
  console.log(message)
  chrome.once("exit", () => {
    rmSync(work, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 })
    process.exit(code)
  })
  chrome.kill()
  void server.close()
}
// Only for a check that never ends.
setTimeout(() => finish(1, "FAIL: the second taps were not checked within 1800 s"), 1800000).unref()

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
      if (!url.startsWith(server.origin) && !/^(data|blob|about):/.test(url)) offSite.push(url)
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

  // One case; answers what went wrong, "" when nothing did.
  const run = async (item) => {
    armed = null
    spoiled = 0
    letGo = null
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
    if (gaveUp.now.message !== words.couldNotLoad || gaveUp.now.loaded) return { why: `the first tap did not end in couldNotLoad: ${JSON.stringify(gaveUp.now)}` }
    if (!gaveUp.now.button || gaveUp.now.opening || gaveUp.now.boxShown || gaveUp.now.words !== "") return { why: `after the first tap the sketch is not back to its button: ${JSON.stringify(gaveUp.now)}` }
    await evaluate("window.__plantoirFirstTap = false")
    await press(index)
    if (letGo !== null) letGo()
    const second = await until(index, (now) => now.loaded || now.message !== "")
    if (!second.now.loaded) return { why: `the second tap did not open it in ${second.ms} ms: ${JSON.stringify(second.now)}` }
    // Not after a wait of the browser's own on a request that is still open
    // (Chrome gives up on sharing one after 20 s, measured).
    if (item.how !== "slow" && second.ms > SHARED_WAIT_MS) return { why: `the second tap opened it only after ${second.ms} ms, as long as Chrome waits for the first tap's request` }
    if (second.now.message !== "" || second.now.opening || !second.now.boxShown || second.now.words !== "") return { why: `opened on the second tap, but it does not show as loaded: ${JSON.stringify(second.now)}` }
    // An abandoned first tap that turns up now must leave the sketch alone,
    // so it is given a moment to: the only wait here on the clock, and one
    // that can only miss a fault, never make one.
    if (item.how === "late") await pause(3000)
    for (const each of item.openFirst ? [0, index] : [index]) {
      const answer = await works(each)
      if (answer !== true) return { why: `sketch ${each} is drawn but does not work: ${JSON.stringify(answer)}` }
    }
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
  const chosen = CASES.filter((item) => only === undefined || item.name.includes(only))
  if (chosen.length === 0) return finish(1, `FAIL: no case is named ${only}`)
  for (const item of chosen) {
    const answer = await run(item)
    if (answer.why) failures.push(`${item.name}: ${answer.why}`)
    console.log(answer.why ? `NOT OPENED: ${item.name}: ${answer.why}` : `OPENED: ${item.name}: ${answer.ms} ms after the second tap`)
  }
  if (failures.length > 0) return finish(1, `FAIL: ${failures.length} of ${chosen.length} cases: ${failures.join("; ")}`)
  finish(0, `OK: ${chosen.length} first taps spoiled, each sketch opened by the next tap`)
}
