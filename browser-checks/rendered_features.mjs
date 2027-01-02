// The rendered check (#597, #807): every kind of diagram, sketch, graph,
// formula, quiz, task box and runnable program on the fixture pages, checked
// in Chrome AND in Safari's engine, the way a student's press reaches them.
//
// The rows, the sabotages and every list the rows judge against are data:
// browser-checks/rendered_rows.json. This file is how each row is checked.
// The pages are browser-checks/fixtures/rendered/, planted as
// `Rendered Check/` by browser-checks/lib/plant_rendered.py (verify.sh into
// EXC2O; verify-deploy.sh into the course it publishes), so the local check
// and the deployed one read the same pages.
//
//   node browser-checks/rendered_features.mjs --site <built site folder> [options]
//   node browser-checks/rendered_features.mjs --base <https://…/ ending in /> --host netlify|cloudflare|github|folder [options]
//
//   --engines chromium,webkit   which engines (default both)
//   --chrome <path>             Chrome for Testing (else PLANTOIR_CHROME, else documentation/06 F7's copy)
//   --only <row>[,<row>…]       run these rows only (and the page rows they share a page with)
//   --expect-red <sabotage>|all with --site only: copy the site, break it one way
//                               (browser-checks/lib/sabotage.py), and pass only when
//                               the row it aims at FAILS for its own reason, in every
//                               engine, and every other row on that page still passes
//                               but the ones rendered_rows.json says it may turn red
//   --json <file>               also write every result as JSON
//
// --site serves the folder with browser-checks/lib/site_server.mjs: each page
// under its address without .html, with the headers the folder's own
// _headers gives it (the Netlify policy and the isolation a page with live
// input gets), on [::1] (GeoGebra's rule). Write the _headers first, the way
// a Netlify publish does (verify.sh does, on a copy).
//
// Every line is `OK: <row> [<engine>]: …`, `FAIL: …`, `SKIPPED: …` or, on a
// deployed site only, `EXPECTED: …`: the own-host row there allows no other
// host at all (the owner, 2026-11-13), so each host the site still asks
// today (rendered_rows.json -> thirdPartyHostsToday, empty since #566) is
// an expected failure, printed and counted, never a pass; a listed host no
// page asked any more is a FAILURE that says to shorten the list
// (lib/expected_failures.mjs, #597's second half). On a deployed site the
// cold visit also takes the two routes of #625's sightings, by a real press.
// Exit 0 when every row asked for passed in every engine asked for (an
// EXPECTED line does not change it, nor an ALLOWED one: what the owner let
// the check leave out, by name, rendered_rows.json -> allowedByRuling); 1 when
// anything FAILED (a missing engine never hides a failure); 3 when nothing
// failed but an engine was not there (a SKIP
// the caller reports by name, never a pass). PLANTOIR_REQUIRE_ENGINES=
// chromium,webkit makes a missing engine a FAILURE (the release gate).
//
// Presses are real: Playwright's click waits for the element to be visible,
// still and the topmost thing at its centre before the engine's own pointer
// events go to it, and pointer drags and keys are the engine's own input,
// never a scripted .click() (#761). Waits are on the state asked about,
// with a ceiling, never a fixed sleep (#819). Nothing plays: media requests
// are refused, Chromium is muted, and no embed is pressed.
//
// Needs Playwright's driver from browser-checks/fetch-browsers.sh's cache
// (playwright-core 1.63.0, pinned by package-lock.json). Node 22 or later.

import { execFileSync } from "node:child_process"
import { cpSync, existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs"
import { createRequire } from "node:module"
import { homedir, tmpdir } from "node:os"
import { basename, dirname, join } from "node:path"
import { fileURLToPath } from "node:url"
import { allowedSkip, setAsideByRuling, setAsideWords, skipWords } from "./lib/allowed_by_ruling.mjs"
import { outsidePins, pinnedButNotAsked, sortAsked, stoppedFailing } from "./lib/expected_failures.mjs"
import { whoseRefusal } from "./lib/frame_refusals.mjs"
import { INDEX_WAIT_CEILING_MS, indexWaitNote, untilFetchDataSettles } from "./lib/index_wait.mjs"
import { byDesignFor, hashOf, inlineScriptsIn, isRefusalLine, judgeRefusals, loaderIn, namedHash, refusalMessages, runsAsScript, sortRefusedScripts } from "./lib/refused_by_design.mjs"
import { COLOURS_TOLD_APART, tooAlike } from "./lib/diagram_colours.mjs"
import { keepWhatIsDrawn } from "./lib/kept_drawing.mjs"
import { hasInk, inkFromBehind, modelIn, readPng, SAME_VIEW_AT_MOST, shareApart } from "./lib/model_picture.mjs"
import { mustRedProblems } from "./lib/must_red.mjs"
import { judgeMistake, judgePlots, MEASURE, PLOTS, THE_MISTAKE } from "./lib/plots_on_the_page.mjs"
import { answersFrom, isThePage, pathAsked } from "./lib/site_path.mjs"
import { startSiteServer } from "./lib/site_server.mjs"
import { LinesJudge, readTheLines, watchTheLines } from "./lib/sketch_lines.mjs"
import { judgeThisDeploy, saidOfThisDeploy } from "./lib/this_deploy.mjs"
import { SABOTAGE_LIMIT_MS, withinLimit } from "./lib/time_limit.mjs"
import { saidByTheRow, whyItFailed } from "./lib/why_it_failed.mjs"

const HERE = dirname(fileURLToPath(import.meta.url))
const ROWS = JSON.parse(readFileSync(join(HERE, "rendered_rows.json"), "utf-8"))
const CONTRACT = JSON.parse(readFileSync(join(HERE, "..", "contracts", "shared-rules.json"), "utf-8"))
const QUIZ_WORDS = CONTRACT.quizCallouts.words.site
const PROGRESS_WORDS = CONTRACT.myProgress.words
const RESET_ICON = CONTRACT.geogebraFences.reset.icon
const PHET = CONTRACT.phetFences
// What counts as drawn or started is judged by the same file the app's own
// website check runs (#1233, websiteCheck.code), so the two cannot differ.
const JUDGEMENTS = readFileSync(join(HERE, "..", CONTRACT.websiteCheck.code.folder, "judgements.js"), "utf-8")
const MUSIC = CONTRACT.musicFences
const MODELS = CONTRACT.modelFences
const CIRCUITS = CONTRACT.circuitFences
// The title of the page about the simulator's licence and source, as Plantoir
// writes it: what tells that page from a host's "not found" page.
const CIRCUIT_LICENCE_TITLE = /<title>[^<]+<\/title>/.exec(readFileSync(join(HERE, "..", "support", "circuits", "licence.html"), "utf-8"))[0]
// The runner's words for a run that ended without its output, as patterns
// (a {placeholder} matches anything).
const RUNNER_ENDS = ["needsWebAddress", "engineMissing", "couldNotLoad", "notReady", "crashed", "finishedWithError", "exitCode"].map((key) =>
  "^" + CONTRACT.codeRunnerBlocks.words[key].replace(/[.*+?^$()|[\]\\]/g, "\\$&").replace(/\\?\{[A-Za-z]+\\?\}/g, ".*") + "$")

// The device's own families: a theme font that is one of these is never
// downloaded, so the fonts row has nothing to judge for it.
const DEVICE_FAMILIES = new Set(["system-ui", "-apple-system", "blinkmacsystemfont", "segoe ui", "roboto", "helvetica",
  "helvetica neue", "arial", "georgia", "times", "times new roman", "verdana", "courier", "courier new", "menlo",
  "monaco", "sf mono", "sfmono-regular", "ui-monospace", "ui-sans-serif", "ui-serif", "sans-serif", "serif",
  "monospace", "cursive", "fantasy"])
const MEDIA = /\.(mp3|mp4|m4a|m4v|webm|ogg|oga|ogv|wav|flac|aac|mov)(\?|$)/i

// -------------------- arguments --------------------

function parseArguments(list) {
  const options = { engines: ["chromium", "webkit"], only: null, expectRed: null, host: null }
  for (let index = 0; index < list.length; index += 1) {
    const name = list[index]
    const value = list[index + 1]
    if (name === "--site") { options.site = value; index += 1 }
    else if (name === "--base") { options.base = value; index += 1 }
    else if (name === "--host") { options.host = value; index += 1 }
    else if (name === "--engines") { options.engines = value.split(",").filter((one) => one !== ""); index += 1 }
    else if (name === "--chrome") { options.chrome = value; index += 1 }
    else if (name === "--only") { options.only = value.split(","); index += 1 }
    else if (name === "--expect-red") { options.expectRed = value; index += 1 }
    else if (name === "--json") { options.json = value; index += 1 }
    else throw new Error(`unknown argument ${name}`)
  }
  if (!options.site === !options.base) throw new Error("give exactly one of --site <folder> or --base <url>")
  if (options.base && !options.base.endsWith("/")) throw new Error("--base must end in /")
  if (options.base && !options.host) throw new Error("--base needs --host")
  if (options.site && !options.host) options.host = "local"
  if (options.expectRed && !options.site) throw new Error("--expect-red needs --site: it breaks a copy of a folder")
  for (const engine of options.engines) {
    if (engine !== "chromium" && engine !== "webkit") throw new Error(`unknown engine ${engine}`)
  }
  return options
}

let options
try {
  options = parseArguments(process.argv.slice(2))
} catch (error) {
  console.log("FAIL: " + error.message)
  console.log("usage: node rendered_features.mjs --site <folder> | --base <url/> --host <name> [--engines chromium,webkit] [--chrome <path>] [--only <rows>] [--expect-red <sabotage>|all] [--json <file>]")
  process.exit(2)
}
const REQUIRED = new Set((process.env.PLANTOIR_REQUIRE_ENGINES ?? "").split(",").map((one) => one.trim()).filter((one) => one !== ""))
// A misspelt engine (`safari`) would otherwise be required by nobody, and an
// engine required but left out of --engines would never run (review LOW).
for (const name of REQUIRED) {
  if (name !== "chromium" && name !== "webkit") {
    console.log(`FAIL: engine [${name}]: PLANTOIR_REQUIRE_ENGINES names an engine the check does not know (chromium, webkit)`)
    process.exit(1)
  }
  if (!options.engines.includes(name)) options.engines.push(name)
}

// -------------------- engines --------------------

const CACHE = join(process.env.PLANTOIR_BROWSERS_CACHE ?? join(homedir(), "Library", "Caches", "Plantoir-dev", "browsers"), "playwright")

function findChrome() {
  if (options.chrome) return options.chrome
  if (process.env.PLANTOIR_CHROME) return process.env.PLANTOIR_CHROME
  const root = join(homedir(), "Library", "Caches", "Plantoir-dev", "browsers", "chrome")
  let found = null
  let versions = []
  try {
    versions = readdirSync(root).sort()
  } catch {
    // No copy: the engine is reported missing below.
  }
  for (const version of versions) {
    // The cache also holds files (a .metadata), which are no version folder
    // (fixes review: one made the whole search give up).
    let platforms = []
    try {
      platforms = readdirSync(join(root, version))
    } catch {
      continue
    }
    for (const platform of platforms) {
      const binary = join(root, version, platform, "Google Chrome for Testing.app", "Contents", "MacOS", "Google Chrome for Testing")
      if (existsSync(binary)) found = binary
    }
  }
  return found
}

// Answers { chromium, webkit } (each a Playwright browser type or null) and
// why one is missing.
function loadEngines() {
  const missing = {}
  let playwright = null
  // The engine lives in Plantoir's own cache, never Playwright's shared one
  // (fetch-browsers.sh; plan review M1). Set before the driver is loaded:
  // it reads the variable once.
  process.env.PLAYWRIGHT_BROWSERS_PATH = join(CACHE, "engines")
  try {
    const require = createRequire(join(CACHE, "package.json"))
    playwright = require("playwright-core")
    const wanted = JSON.parse(readFileSync(join(HERE, "package-lock.json"), "utf-8")).packages["node_modules/playwright-core"].version
    const got = require("playwright-core/package.json").version
    if (got !== wanted) {
      playwright = null
      missing.driver = `the cache holds Playwright ${got}, the lockfile pins ${wanted} (run ./browser-checks/fetch-browsers.sh)`
    }
  } catch {
    missing.driver = `no Playwright driver in ${CACHE} (run ./browser-checks/fetch-browsers.sh)`
  }
  const engines = { chromium: null, webkit: null }
  const chrome = findChrome()
  for (const engine of options.engines) {
    if (playwright === null) {
      missing[engine] = missing.driver
      continue
    }
    if (engine === "chromium") {
      if (chrome && existsSync(chrome)) engines.chromium = { type: playwright.chromium, launch: { executablePath: chrome, args: ["--mute-audio"] } }
      else missing.chromium = "no Chrome for Testing on this Mac (set PLANTOIR_CHROME; documentation/06-quartz-customizations.md F7)"
    }
    if (engine === "webkit") {
      const path = playwright.webkit.executablePath()
      if (existsSync(path)) engines.webkit = { type: playwright.webkit, launch: {} }
      else missing.webkit = `Safari's engine (${basename(dirname(path))}) is not in ${join(CACHE, "engines")} (run ./browser-checks/fetch-browsers.sh)`
    }
  }
  return { engines, missing }
}

// The owner's leave to skip a row or a sabotage in this engine, on the
// platform this runs on, or null (lib/allowed_by_ruling.mjs).
function skipAllowed(kind, name, engine) {
  return allowedSkip(ROWS.allowedByRuling.skips, { kind, name, engine, platform: process.platform, running: enginesRunning })
}

// -------------------- results --------------------

const results = []
function say(state, row, engine, detail, page) {
  results.push({ state, row, engine, detail, page })
  console.log(`${state}: ${row}${engine ? ` [${engine}]` : ""}: ${detail}`)
}

// -------------------- one page, one engine --------------------

const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))

// Polls `test` (a function evaluated in the page) until it answers something
// truthy or `ceiling` ms pass; answers the last value.
async function waitInPage(page, test, ceiling, argument) {
  const until = Date.now() + ceiling
  let last = null
  while (Date.now() < until) {
    try {
      last = await page.evaluate(test, argument)
    } catch (error) {
      last = null
      if (/Target closed|has been closed/.test(String(error))) throw error
    }
    if (last) return last
    await pause(150)
  }
  return last
}

// What the router cannot see, made visible (#597a implementation review M1,
// measured 2026-11-13): a shared worker's requests in both engines,
// and a service worker's in WebKit. The site uses neither, so starting one is
// itself a request the check cannot judge: the page's own constructors
// record it and refuse it.
const PAGE_WATCH = `(() => {
  const asked = (kind, url) => {
    try {
      window.__plantoirRenderedTell(kind, String(new URL(String(url), location.href)))
    } catch {}
  }
  const refusal = () => new DOMException("refused by the rendered check: its requests cannot be seen", "SecurityError")
  if (typeof window.SharedWorker === "function") {
    window.SharedWorker = function (url) { asked("shared worker", url); throw refusal() }
  }
  if (navigator.serviceWorker && typeof navigator.serviceWorker.register === "function") {
    navigator.serviceWorker.register = (url) => { asked("service worker", url); return Promise.reject(refusal()) }
  }
})()`

// Every file the site itself was asked for in this run, whole addresses, by
// every frame and worker: on a deployed site each is asked for again past any
// saved copy, so a file this deploy lacks cannot pass (lib/this_deploy.mjs).
// An address maps to whether a browser was given it (answered 2xx), so one that
// has vanished from the saved copies since is still known to be missing.
const askedOfTheSite = new Map()
// How finely the page Every Diagram is drawn: its smallest words, a timeline's made to
// fit the page, are 7 px high, and at one dot a pixel no dot of them is all ink. Dark
// words on a box they are 5.2 to 1 from then measured 3.9 (#1272). A dot that is part
// ink only ever measures less than the two colours do, never more.
const DOTS_FOR_WORDS = 3
const withoutFragment = (address) => address.split("#")[0]

// A fresh context for one page in one engine, with everything the common rows
// judge recorded from its first request on. `pageName` decides which frames
// are a teacher's embeds: only the Embeds page's, and only on the hosts the
// embeds row lists (implementation review H1: any frame on another host used
// to pass, on any page).
// `root` is the site's own address, which on GitHub Pages is a folder of its
// host's (lib/site_path.mjs, #669).
async function openContext(browser, engine, root, pageName) {
  const origin = new URL(root).origin
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 }, serviceWorkers: "block", deviceScaleFactor: pageName === "Every Diagram" ? DOTS_FOR_WORDS : 1 })
  if (engine === "chromium") {
    await context.grantPermissions(["clipboard-read", "clipboard-write"], { origin }).catch(() => {})
  }
  const record = { offSite: [], aborted: new Set(), console: [], consoleWhere: [], pageErrors: [], refused: [], mixed: [], sitePaths: [], siteRoot: root, engine, embedUrls: new Set(), embedLines: 0, frameRefusals: [], ownFrames: [], nestedFrames: [], documents: [], frameDocuments: [], indexWaitsGaveUp: 0 }
  await context.exposeBinding("__plantoirRenderedTell", (source, kind, told) => {
    let url
    try {
      url = new URL(told)
    } catch {
      url = { host: told, pathname: "" }
    }
    record.offSite.push({ host: url.host, path: url.pathname, kind })
  })
  await context.addInitScript(PAGE_WATCH)
  const siteHost = new URL(origin).host
  record.siteHost = siteHost
  const allowed = new Set(ROWS.thirdPartyHostsToday.hosts)
  const embedHosts = new Set(pageName === "Embeds" ? (ROWS.rows.find((row) => row.name === "embeds")?.allowedFrames ?? []) : [])
  record.embedHosts = embedHosts
  // Every request, from every frame and every dedicated worker,
  // through the context's own router: WebKit hands a worker's requests to no
  // page or context listener (#597 review H1, measured).
  // A request is a teacher's embed's only on the Embeds page, from (or
  // for) a frame whose outermost frame below the page is on a host the
  // embeds row lists.
  const embedOf = (request, url) => {
    try {
      let frame = request.frame()
      let outermost = null
      while (frame && frame.parentFrame()) {
        outermost = frame
        frame = frame.parentFrame()
      }
      const frameHost = outermost ? (/^https?:/.test(outermost.url()) ? new URL(outermost.url()).host : null) : null
      if (outermost && embedHosts.has(frameHost ?? "")) return true
      if (request.isNavigationRequest() && request.frame().parentFrame() !== null && request.frame().parentFrame().parentFrame() === null && embedHosts.has(url.host)) return true
    } catch {
      // A worker's request has no frame: it is the page's own.
    }
    return false
  }
  // WebKit hands a worker's answers to no listener, so what a worker was given
  // stays "asked for" alone there.
  context.on("response", (response) => {
    if (response.ok() && askedOfTheSite.has(withoutFragment(response.url()))) askedOfTheSite.set(withoutFragment(response.url()), true)
  })
  await context.route("**/*", async (route) => {
    const request = route.request()
    let url
    try {
      url = new URL(request.url())
    } catch {
      return route.continue()
    }
    if (url.protocol !== "http:" && url.protocol !== "https:") return route.continue()
    // Which frames the page asked for: its own (a child of the page) and
    // those inside an embed, so a "Refused to display" line can be told
    // apart (lib/frame_refusals.mjs, 597b fix review MINOR 2). Asked before
    // either engine logs the refusal, which follows the frame's response.
    try {
      if (request.isNavigationRequest() && request.frame().parentFrame() !== null) {
        if (request.frame().parentFrame().parentFrame() === null) record.ownFrames.push(request.url())
        else record.nestedFrames.push(request.url())
      }
    } catch {
      // A worker's request has no frame, and is no frame's document.
    }
    // When the page last asked for anything: the quiet period before the
    // judging waits on it (fixes review F3).
    record.lastRequestAt = Date.now()
    // A tune's sounds (#679) are the one exception, and a narrow one: the
    // site's OWN static/abcjs/sounds/ files, asked by abcjs's player as data
    // (XMLHttpRequest), never as media. They are decoded into a suspended
    // audio context (SILENT_AUDIO), so nothing plays, and the music play row
    // must see them arrive or it proves nothing about Play.
    const soundAsData = url.host === siteHost && url.pathname.includes("/static/abcjs/sounds/")
      && ["xhr", "fetch"].includes(request.resourceType())
    if ((request.resourceType() === "media" || MEDIA.test(url.pathname)) && !soundAsData) {
      // Nothing plays, but a sound or a film asked of another host is still
      // the site asking another host (fixes review F4), so it is recorded
      // first, a teacher's embed's included as one.
      if (url.host !== siteHost) {
        const fromEmbed = embedOf(request, url)
        record.offSite.push({ host: url.host, path: url.pathname, fromEmbed, kind: "media" })
        if (fromEmbed) record.embedUrls.add(request.url())
      }
      record.aborted.add(request.url())
      return route.abort()
    }
    if (url.host === siteHost) {
      // What the site itself was asked for, in order (the phet row: nothing
      // of a simulation before a press), each by its place in the site.
      record.sitePaths.push(pathAsked(request.url(), root))
      if (request.method() === "GET" && !askedOfTheSite.has(withoutFragment(request.url()))) askedOfTheSite.set(withoutFragment(request.url()), false)
      return route.continue()
    }
    const fromEmbed = embedOf(request, url)
    record.offSite.push({ host: url.host, path: url.pathname, fromEmbed, kind: request.isNavigationRequest() ? "frame" : "request" })
    // What a teacher's embed asks for is the embed's own business: what it
    // then says to the console is set aside by these addresses (watchPage).
    if (fromEmbed) record.embedUrls.add(request.url())
    if (fromEmbed || allowed.has(url.host)) return route.continue()
    // Recorded and refused: nothing the site should not ask for leaves this Mac.
    record.aborted.add(request.url())
    return route.abort()
  })
  return { context, record }
}

function watchPage(page, record) {
  // Each document the page was sent (its first load, a row's reload or its
  // next page), as the browser received it with its policy, for the refusals
  // the site's policy makes on purpose (rendered_rows.json -> refusedByDesign).
  // A frame's document from the site's own host (a PhET simulation's copy in
  // static/phet/, #674) is one too, kept apart: Netlify's edge may add its
  // badge to it as it does to a page, and the policy refuses it there the
  // same way. Measured 2026-11-14 against a stand-in edge that adds a script
  // to every document (both engines): one more refusal in the badge's
  // wording, from the frame, which the page's own documents could not
  // account for, so the clean-page row failed the Simulation page. Whether
  // real Netlify adds it to a frame's document is not yet measured; with
  // none added, the frame's document counts 0 and changes nothing.
  page.on("response", (response) => {
    const request = response.request()
    if (!request.isNavigationRequest()) return
    // A redirect is not a document: nothing in it runs, and its body cannot
    // be read (597b fix review, d1's MINOR).
    if (response.status() >= 300 && response.status() < 400) return
    let own = false
    try {
      own = request.frame() !== page.mainFrame() && new URL(response.url()).host === record.siteHost
    } catch {
      own = false
    }
    if (request.frame() !== page.mainFrame() && !own) return
    const pending = Promise.all([response.text(), response.headerValue("content-security-policy")])
      .then(([body, policy]) => ({ url: response.url(), body, policy: policy ?? "" }), () => null)
    if (own) record.frameDocuments.push(pending)
    else record.documents.push(pending)
  })
  // Said by, or about, something a teacher's embed asked for (a provider's
  // own script, an advert it could not reach, its own document): the
  // embed's console, not the site's (measured 2026-11-13 on the Embeds
  // page: YouTube's advert requests refused by this Mac's resolver, Vimeo's
  // permissions-policy line, Cloudflare's beacon inside PhET's frame).
  // Counted and said by the clean-page row; the embeds row judges the
  // frames themselves.
  const saidByAnEmbed = (text, at) => record.embedUrls.size > 0
    && (record.embedUrls.has(at) || Array.from(record.embedUrls).some((url) => text.includes(url)))
  page.on("console", (message) => {
    const text = message.text()
    const at = message.location()?.url ?? ""
    // A frame the provider refuses to be shown in (X-Frame-Options): students
    // see a blank box. A frame of the page itself is never the embed's own
    // business: the embeds row fails on it and the clean-page row keeps the
    // line (597b review finding 1, measured: the frame's navigation answers
    // 200 in both engines, then this line in both). A refused frame INSIDE an
    // embed is set aside and counted, as the request half below sets it
    // aside (597b fix review MINOR 2). This line does not carry
    // frame-ancestors in either engine; the failed document below does.
    const refused = /Refused to display '([^']+)' in a frame/.exec(text)
    if (refused && whoseRefusal(refused[1], record.ownFrames, record.nestedFrames) === "embed") {
      record.embedLines += 1
      return
    }
    if (refused) {
      record.frameRefusals.push({ url: refused[1], why: text.slice(0, 200) })
      record.console.push(text)
      record.consoleWhere.push(at)
      return
    }
    if ((message.type() === "error" || /Mixed Content|Refused to /i.test(text)) && saidByAnEmbed(text, at)) {
      record.embedLines += 1
      return
    }
    if (/Mixed Content/i.test(text)) record.mixed.push(text)
    if (/Refused to /.test(text)) record.refused.push(text)
    if (message.type() !== "error") return
    if (record.aborted.has(at)) return
    for (const aborted of record.aborted) {
      if (text.includes(aborted)) return
    }
    // A resource that failed is named by the message's place, not its words.
    record.console.push(at && !text.includes(at) ? `${text} (${at})` : text)
    // Where it was said, kept beside the line (the frame's own address:
    // about:srcdoc for Netlify's badge), for rendered_rows.json ->
    // refusedByDesign.frame.
    record.consoleWhere.push(at)
  })
  page.on("pageerror", (error) => {
    // Thrown inside a teacher's embed (measured 2026-11-13: GeoGebra's,
    // Vimeo's and PhET's own scripts reaching for the page that holds them,
    // and their fullscreen checks): it was thrown by the embed's own
    // script, the first one its stack names. Set aside and counted, as the
    // embed's console lines are.
    const thrower = (String(error?.stack ?? "").match(/https?:\/\/[^\s()]+?(?=:\d+:\d+)/) ?? [])[0]
    let fromEmbed = false
    try {
      fromEmbed = Boolean(thrower) && (record.embedUrls.has(thrower) || record.embedHosts.has(new URL(thrower).host))
    } catch {
      fromEmbed = false
    }
    if (fromEmbed) {
      record.embedLines += 1
      return
    }
    record.pageErrors.push(String(error?.message ?? error))
  })
  page.on("requestfailed", (request) => {
    if (record.aborted.has(request.url())) return
    // A frame's own document that failed after it answered (Chromium:
    // net::ERR_BLOCKED_BY_RESPONSE for a refused frame) is the embeds row's
    // failure, never set aside.
    let frameDocument = false
    try {
      // A frame of the page itself, not one inside an embed (an advert frame
      // a provider opens is the embed's own business).
      frameDocument = request.isNavigationRequest() && request.frame().parentFrame() === page.mainFrame()
    } catch {
      frameDocument = false
    }
    if (frameDocument) {
      const why = request.failure()?.errorText ?? ""
      record.frameRefusals.push({ url: request.url(), why })
      if (/BLOCKED|blocked/.test(why)) record.refused.push(`${request.url()} (${why})`)
      return
    }
    if (record.embedUrls.has(request.url())) {
      record.embedLines += 1
      return
    }
    const why = request.failure()?.errorText ?? ""
    if (/BLOCKED|blocked/.test(why)) record.refused.push(`${request.url()} (${why})`)
  })
}

// -------------------- the rows --------------------

const PAGE_HASH = { Anchor: "#test-of-success" }
// Nothing plays (#674): a PhET simulation makes its sounds through Web
// Audio, which no request router sees and which WebKit is not muted for.
// Every frame's AudioContext is made suspended and kept so, before the
// page's own scripts run (an init script runs in every frame).
const SILENT_AUDIO = `(() => {
  for (const name of ["AudioContext", "webkitAudioContext"]) {
    const Real = window[name]
    if (typeof Real !== "function") continue
    const Silent = function (...given) {
      const context = new Real(...given)
      try { context.suspend() } catch {}
      context.resume = () => Promise.resolve()
      return context
    }
    Silent.prototype = Real.prototype
    window[name] = Silent
  }
})()`
const NO_ANCHORING = `document.addEventListener("DOMContentLoaded", () => { const s = document.createElement("style"); s.textContent = "html, body, * { overflow-anchor: none !important; }"; document.head.append(s) })`

function pageUrl(base, page) {
  return base + ROWS.pages[page] + (PAGE_HASH[page] ?? "")
}

async function openPage(context, record, url) {
  const page = await context.newPage()
  watchPage(page, record)
  await page.goto(url, { waitUntil: "load", timeout: 60000 })
  record.loadedAt = Date.now()
  return page
}

// Before a row takes the page somewhere else (a reload, the next page): until
// the page's own request for the site's search index has answered, with a
// ceiling (lib/index_wait.mjs says why, and what was measured). Reaching the
// ceiling is counted on the record, and the row's line says so (runPage).
async function untilTheIndexHasArrived(page, record) {
  const answer = await page.evaluate(untilFetchDataSettles, INDEX_WAIT_CEILING_MS).catch(() => null)
  if (answer === "gave up") record.indexWaitsGaveUp += 1
}

const ROW_CHECKS = {}

ROW_CHECKS.mermaid = async ({ page }) => {
  // Drawn, with words in any group of the drawing: a healthy pie chart's
  // first group is empty (websiteCheck.judged.diagram).
  await page.evaluate(JUDGEMENTS)
  const drawn = () => window.plantoirWebsiteCheck.diagramsDrawn()
  const first = await waitInPage(page, drawn, 30000)
  if (!first) {
    const count = await page.evaluate(() => document.querySelectorAll("code.mermaid").length)
    return { fail: `${count} diagram(s) on the page and not every one drawn: a diagram stayed as source text` }
  }
  const toggle = page.locator("button.darkmode, .darkmode").first()
  if ((await toggle.count()) === 0) return { fail: "the page has no dark-mode button to press" }
  const before = await page.evaluate(() => document.documentElement.getAttribute("saved-theme"))
  await toggle.click({ timeout: 10000 })
  const switched = await waitInPage(page, (was) => document.documentElement.getAttribute("saved-theme") !== was, 5000, before)
  if (!switched) return { fail: "the dark-mode button, pressed, did not change the page's theme" }
  const again = await waitInPage(page, drawn, 30000)
  if (!again) return { fail: "after the dark-mode button was pressed, a diagram stayed as source text" }
  return { ok: `${first.all} diagram(s) drawn, and drawn again in ${await page.evaluate(() => document.documentElement.getAttribute("saved-theme"))}` }
}

// #1251: the browser's own Print on an ordinary page. No engine here can be
// asked where its paper ends (only Chromium writes a PDF, and it never cut a
// diagram), so the page is laid in columns under its print styles, and the
// diagram is moved down past the end of the first: break-inside holds a piece
// whole between columns as it does between sheets.
ROW_CHECKS["diagram paper"] = async ({ page }) => {
  const rule = CONTRACT.printablePages.everyOtherPage
  if (!(await waitInPage(page, () => document.querySelectorAll("article pre > code.mermaid > svg g.node").length > 0, 30000))) return { fail: "no diagram drawn on the page, so the row would prove nothing" }
  // Enlarged, so that the window it is enlarged in is there to be left off.
  await page.locator("article pre:has(> code.mermaid)").first().hover()
  await page.locator("article pre > .expand-button").first().click({ timeout: 10000 })
  if (!(await waitInPage(page, () => document.querySelector("#mermaid-container.active") !== null, 5000))) return { fail: "the diagram was not enlarged, so the row would prove nothing" }
  let seen
  try {
    await page.emulateMedia({ media: "print" })
    seen = await page.evaluate(({ controls, step }) => {
      const shown = []
      const missing = []
      for (const selector of controls) {
        const all = Array.from(document.querySelectorAll(selector))
        if (all.length === 0) missing.push(selector)
        if (all.some((one) => getComputedStyle(one).display !== "none")) shown.push(selector)
      }
      const pre = document.querySelector("article pre:has(> code.mermaid)")
      const column = document.createElement("div")
      const space = document.createElement("div")
      const high = Math.ceil(pre.getBoundingClientRect().height)
      const wide = Math.ceil(pre.getBoundingClientRect().width)
      pre.before(column)
      column.append(space, pre)
      column.style.cssText = `columns: ${wide}px; column-gap: 0; column-fill: auto; width: ${wide}px; height: ${high + 60}px`
      let cut = 0
      let moved = false
      for (let down = 0; down <= high + 40; down += step) {
        space.style.height = `${down}px`
        const left = column.getBoundingClientRect().left
        // The column each box of the drawing starts and ends in.
        const columns = new Set()
        for (const box of pre.querySelectorAll("code svg g.node")) {
          const place = box.getBoundingClientRect()
          // On a dark page two drawings, one of them on paper (#1261).
          if (place.width === 0) continue
          columns.add(Math.floor((place.left - left) / wide)).add(Math.floor((place.right - left) / wide))
        }
        if (pre.getClientRects().length !== 1 || columns.size !== 1) cut += 1
        else if (columns.has(1)) moved = true
      }
      column.replaceWith(pre)
      return { shown, missing, cut, moved }
    }, { controls: rule.controls, step: 10 })
  } finally {
    await page.emulateMedia({ media: null })
  }
  await page.keyboard.press("Escape")
  const problems = []
  if (seen.missing.length > 0) problems.push(`the page has none of ${seen.missing.join(", ")}, so the row would prove nothing`)
  if (seen.shown.length > 0) problems.push(`a button for the screen is on paper: ${seen.shown.join(", ")}`)
  if (seen.cut > 0) problems.push(`the diagram is cut by the end of a sheet in ${seen.cut} places`)
  else if (!seen.moved) problems.push("the diagram never came to the end of a sheet, so the row would prove nothing")
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: "the diagram goes whole to the next sheet wherever the end of one falls, and its buttons are not on paper" }
}

ROW_CHECKS.katex = async ({ page }) => {
  // The fixture's own count (rendered_rows.json -> expect), so one formula
  // left as its source among several is seen (implementation review M2).
  const wanted = (ROWS.rows.find((one) => one.name === "katex")?.expect ?? {}).formulas
  const set = await page.evaluate(() => ({ formulas: document.querySelectorAll("article .katex").length, errors: document.querySelectorAll(".katex-error").length, source: /\$\$|\$[^$\s][^$]*\$/.test(Array.from(document.querySelectorAll("article p, article li")).map((one) => one.innerText).join("\n")) }))
  if (set.formulas !== wanted) return { fail: `${set.formulas} of the page's ${wanted} formulas set (.katex): a formula left as its source` }
  if (set.source) return { fail: "a formula left as its source: TeX is still in the page's text" }
  if (set.errors > 0) return { fail: `${set.errors} formula(s) shown as a KaTeX error` }
  const faces = await page.evaluate(async () => {
    try {
      await document.fonts.load('1em "KaTeX_Main"', "a+b=c")
    } catch {
      // judged by the faces' own status below
    }
    await document.fonts.ready
    const found = []
    for (const face of document.fonts) {
      if (face.family.replace(/["']/g, "") === "KaTeX_Main") found.push(face.status)
    }
    return found
  })
  if (!faces.includes("loaded")) return { fail: `no KaTeX_Main face loaded (${faces.length} declared: ${faces.join(", ") || "none"})` }
  // A face that loaded can still be the wrong one (another face's file
  // served under its name): then it draws no letters, and the text falls
  // back. Measured against the fallback alone, the real face is narrower or
  // wider; a wrong one is the same width to the pixel.
  const widths = await page.evaluate(() => {
    const canvas = document.createElement("canvas").getContext("2d")
    // Letters only: a delimiter face (KaTeX_Size4) carries a space and
    // digits of its own, and so moved the width by 28 px when served instead.
    const text = "abcdefghxyzABCDEF"
    canvas.font = '40px "KaTeX_Main", monospace'
    const main = canvas.measureText(text).width
    canvas.font = "40px monospace"
    const fallback = canvas.measureText(text).width
    return { main: Math.round(main * 10) / 10, fallback: Math.round(fallback * 10) / 10 }
  })
  if (Math.abs(widths.main - widths.fallback) < 0.5) return { fail: `the KaTeX_Main face loaded but draws none of its letters: a wrong face served (${widths.main} px, the same as the fallback)` }
  return { ok: `${set.formulas} formula(s) set in KaTeX_Main, ${faces.filter((one) => one === "loaded").length} of its faces loaded, its letters its own (${widths.main} px against the fallback's ${widths.fallback})` }
}

ROW_CHECKS.tikz = async ({ page }) => {
  const box = await waitInPage(page, () => { const svg = document.querySelector(".pl-tikz svg"); if (!svg) return null; const r = svg.getBoundingClientRect(); return { width: Math.round(r.width), height: Math.round(r.height) } }, 5000)
  if (!box) return { fail: "the drawing's svg is not on the page" }
  if (box.width < 1 || box.height < 1) return { fail: `the drawing has no size (${box.width} by ${box.height} px)` }
  // Drawn, not only sized: marks inside it that themselves take up room
  // (fixes review F5: an svg emptied of its children kept its 175 by 138 px).
  const marks = await page.evaluate(() => {
    const svg = document.querySelector(".pl-tikz svg")
    let count = 0
    for (const mark of svg.querySelectorAll("path, line, polyline, polygon, rect, circle, ellipse, text, use")) {
      const r = mark.getBoundingClientRect()
      if (r.width > 0 || r.height > 0) count += 1
    }
    return count
  })
  if (marks === 0) return { fail: `the drawing is empty: ${box.width} by ${box.height} px with nothing drawn in it` }
  return { ok: `the drawing is ${box.width} by ${box.height} px, ${marks} marks drawn in it` }
}

ROW_CHECKS.graph = async ({ page }) => {
  // Every curve the fixture has (rendered_rows.json -> expect), so a graph
  // that lost one of its two is seen (implementation review M2).
  const wanted = (ROWS.rows.find((one) => one.name === "graph")?.expect ?? {}).curves
  const drawn = await waitInPage(page, (wanted) => {
    const curves = []
    for (const path of document.querySelectorAll(".pl-plot svg path.line")) {
      const segments = ((path.getAttribute("d") ?? "").match(/[LlCcQqHhVv]/g) ?? []).length
      if (segments > 1) curves.push(segments)
    }
    return curves.length >= wanted ? curves : null
  }, 20000, wanted)
  if (!drawn) {
    const some = await page.evaluate(() => Array.from(document.querySelectorAll(".pl-plot svg path.line")).filter((path) => ((path.getAttribute("d") ?? "").match(/[LlCcQqHhVv]/g) ?? []).length > 1).length)
    return { fail: `no curve drawn for ${wanted - some} of the graph's ${wanted} lines (${some} drawn)` }
  }
  // And visible: a curve stroked with nothing, or wholly transparent, is
  // drawn for nobody (fixes review F5).
  const unseen = await page.evaluate(() => {
    let count = 0
    for (const path of document.querySelectorAll(".pl-plot svg path.line")) {
      const style = getComputedStyle(path)
      if (style.stroke === "none" || style.visibility === "hidden" || Number(style.strokeOpacity) === 0 || Number(style.opacity) === 0 || parseFloat(style.strokeWidth) === 0) count += 1
    }
    return count
  })
  if (unseen > 0) return { fail: `${unseen} of the graph's curves are drawn but cannot be seen (no stroke, or none visible)` }
  return { ok: `all ${wanted} curves drawn and visible (${drawn.join(" and ")} segments)` }
}

ROW_CHECKS.statplot = async ({ page }) => {
  // A statistical plot is drawn while the site is made (#1093), so it is there
  // as soon as the page is.
  const wanted = (ROWS.rows.find((one) => one.name === "statplot")?.expect ?? {})
  const seen = await waitInPage(page, () => {
    const figure = document.querySelector("figure.pl-statplot:not(.pl-figure-failed)")
    const svg = figure?.querySelector(":scope > svg")
    if (!svg) return null
    const brush = document.createElement("canvas").getContext("2d", { willReadFrequently: true })
    const light = (colour) => {
      brush.clearRect(0, 0, 1, 1)
      brush.fillStyle = colour
      brush.fillRect(0, 0, 1, 1)
      const parts = Array.from(brush.getImageData(0, 0, 1, 1).data).slice(0, 3).map((value) => value / 255).map((value) => (value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4))
      return 0.2126 * parts[0] + 0.7152 * parts[1] + 0.0722 * parts[2]
    }
    const paper = light(getComputedStyle(document.body).backgroundColor)
    let bars = 0
    let faintest = null
    for (const bar of svg.querySelectorAll(".bars_marks > path")) {
      const box = bar.getBoundingClientRect()
      if (box.width < 2 || box.height < 2) continue
      bars += 1
      const ink = light(getComputedStyle(bar).fill)
      const contrast = Math.round(((Math.max(ink, paper) + 0.05) / (Math.min(ink, paper) + 0.05)) * 100) / 100
      if (faintest === null || contrast < faintest) faintest = contrast
    }
    const box = svg.getBoundingClientRect()
    return { width: Math.round(box.width), height: Math.round(box.height), bars, faintest, open: figure.querySelector("details.pl-statplot-data")?.open ?? null }
  }, 5000)
  if (!seen) return { fail: "the plot's drawing is not on the page" }
  if (seen.width < 200 || seen.height < 60) return { fail: `the plot has no size to read (${seen.width} by ${seen.height} px)` }
  if (seen.bars !== wanted.bars) return { fail: `${seen.bars} of the plot's ${wanted.bars} bars drawn` }
  if (seen.faintest < CONTRACT.plotFences.look.contrast.drawing) return { fail: `the plot's bars cannot be seen: they stand out from the page by ${seen.faintest} to 1` }
  if (seen.open !== false) return { fail: `the plot's Data line is ${seen.open === null ? "missing" : "open before any press"}` }
  const details = page.locator("figure.pl-statplot details.pl-statplot-data").first()
  await details.locator("summary").click({ timeout: 15000 })
  const rows = await waitInPage(page, (rows) => {
    const table = document.querySelector("figure.pl-statplot details.pl-statplot-data[open] table")
    return table && table.getBoundingClientRect().height > 0 && table.querySelectorAll("tr").length === rows ? rows : null
  }, 5000, wanted.rows)
  if (!rows) return { fail: `the plot's Data line did not open to its ${wanted.rows} rows when it was pressed` }
  return { ok: `the plot is ${seen.width} by ${seen.height} px, its ${seen.bars} bars at least ${seen.faintest} to 1 against the page, and its Data line opened to ${rows} rows` }
}

// A phone's screen, for the plots.
const PHONE = { width: 375, height: 812 }

ROW_CHECKS["statplot kinds"] = async ({ page, record }) => {
  const laptop = page.viewportSize()
  // Loaded again at the new size: a page made narrow while it is open keeps the
  // wide page's folder list open over it.
  const at = async (screen) => {
    await untilTheIndexHasArrived(page, record)
    await page.setViewportSize(screen)
    await page.reload({ waitUntil: "load" })
  }
  const problems = []
  for (const [look, screen] of [["a laptop", laptop], ["a phone", PHONE]]) {
    if (screen !== laptop) await at(screen)
    const seen = await page.evaluate(MEASURE)
    for (const problem of judgePlots(seen, { wide: screen.width })) problems.push(`${look}: ${problem}`)
    seen.plots.forEach((plot, index) => {
      if (plot.open === true) problems.push(`${look}: the Data line of plot ${index + 1} is open before any press`)
    })
  }
  await at(laptop)
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `${PLOTS.length} plots, of every kind and look, whole and readable on a laptop and on a phone` }
}

ROW_CHECKS["statplot paper"] = async ({ page }) => {
  // Opened by a press each, so what is judged is a line a reader left open.
  const lines = page.locator("figure.pl-statplot details.pl-statplot-data > summary")
  const count = await lines.count()
  for (let index = 0; index < count; index += 1) await lines.nth(index).click({ timeout: 15000 })
  let seen
  try {
    await page.emulateMedia({ media: "print" })
    seen = await page.evaluate(MEASURE)
  } finally {
    await page.emulateMedia({ media: null })
  }
  const problems = judgePlots(seen, { paper: true })
  const open = seen.plots.filter((plot) => plot.open).length
  if (open === 0 || open !== count) problems.push(`${open} of ${count} Data lines were open, so the row would prove nothing`)
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `with ${open} Data lines open, ${seen.plots.length} plots are their pictures alone on paper, with no colour` }
}

ROW_CHECKS["statplot mistake"] = async ({ page }) => {
  const problems = judgeMistake(await page.evaluate(THE_MISTAKE))
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: "students see its one sentence alone, and nothing typed in it is on the page or in search" }
}

// Runs block `index` of the page's runnable code and waits for `wanted` in its
// output; the status line's words are reported when it never comes.
async function runBlock(page, index, wanted, ceiling, answer, live) {
  const block = page.locator(".plantoir-runner").nth(index)
  const run = block.locator(".plantoir-runner-run")
  await run.waitFor({ state: "visible", timeout: 30000 })
  if (answer !== undefined && !live) {
    await block.locator(".plantoir-runner-input-lines").fill(answer)
  }
  await run.click({ timeout: 15000 })
  if (answer !== undefined && live) {
    const field = block.locator(".plantoir-runner-answer")
    try {
      await field.waitFor({ state: "visible", timeout: ceiling })
    } catch {
      const status = await block.locator(".plantoir-runner-status").textContent().catch(() => "")
      return { fail: `the program that reads a line never asked for it live (its status: "${(status ?? "").trim()}")` }
    }
    await page.keyboard.type(answer)
    await page.keyboard.press("Enter")
  }
  // The output, or one of the runner's own words for a run that will never
  // print it (codeRunnerBlocks.words), the positive signal that ends the wait
  // early (plan review M2).
  const output = await waitInPage(page, ({ index, wanted, terminal }) => {
    const box = document.querySelectorAll(".plantoir-runner")[index]
    const text = box?.querySelector(".plantoir-runner-output")?.textContent ?? ""
    if (text.includes(wanted)) return text
    const status = (box?.querySelector(".plantoir-runner-status")?.textContent ?? "").trim()
    for (const pattern of terminal) if (new RegExp(pattern).test(status)) return { ended: status }
    return null
  }, ceiling, { index, wanted, terminal: RUNNER_ENDS })
  if (output && typeof output === "object") return { fail: `did not print ${wanted} (its status: "${output.ended}")` }
  if (!output) {
    const said = await page.evaluate((index) => {
      const box = document.querySelectorAll(".plantoir-runner")[index]
      return { status: box?.querySelector(".plantoir-runner-status")?.textContent ?? "", output: box?.querySelector(".plantoir-runner-output")?.textContent ?? "" }
    }, index)
    return { fail: `did not print ${wanted} (its status: "${said.status.trim()}", its output: "${said.output.trim().slice(0, 120)}")` }
  }
  return { ok: true }
}

function expectsIsolation() {
  return ["local", "netlify", "cloudflare"].includes(options.host)
}

ROW_CHECKS.python = async ({ page }) => {
  const isolated = await page.evaluate(() => self.crossOriginIsolated === true)
  if (expectsIsolation() && !isolated) return { fail: `the Python page is not cross-origin isolated on ${options.host}, where its live input needs it (#583)` }
  const started = Date.now()
  const first = await runBlock(page, 0, "42", 60000)
  if (first.fail) return { fail: "Run " + first.fail }
  const firstSeconds = ((Date.now() - started) / 1000).toFixed(1)
  const second = await runBlock(page, 1, "Hello, World", 30000, "World", isolated)
  if (second.fail) return { fail: "the program that reads a line " + second.fail }
  return { ok: `Run printed 42 (${firstSeconds} s, the engine's first load included), and a typed World came back as Hello, World ${isolated ? "live, in its answer field" : "from its box"}` }
}

ROW_CHECKS.swift = async ({ page }) => {
  const first = await runBlock(page, 0, "42", 60000)
  if (first.fail) return { fail: "Run " + first.fail }
  return { ok: "Run printed 42" }
}

ROW_CHECKS.quiz = async ({ page }) => {
  const quiz = page.locator(".plantoir-quiz").first()
  if ((await quiz.count()) === 0) return { fail: "the quiz did not answer: there is no quiz on the page" }
  const feedback = quiz.locator(".plantoir-quiz-feedback")
  const check = quiz.locator(".plantoir-quiz-check")
  try {
    await check.waitFor({ state: "visible", timeout: 10000 })
  } catch {
    return { fail: "the quiz did not answer: it has no Check button" }
  }
  // Before any press: no feedback, nothing ticked, no answer shown, and the
  // right choice looks like the others (implementation review M2).
  const before = await page.evaluate((answerWord) => {
    const quiz = document.querySelector(".plantoir-quiz")
    const shown = (element) => !!element && element.getClientRects().length > 0 && getComputedStyle(element).visibility !== "hidden"
    const choices = Array.from(quiz.querySelectorAll(".plantoir-quiz-choice"))
    const looks = choices.map((choice) => { const style = getComputedStyle(choice); return [style.backgroundColor, style.color, style.fontWeight, style.borderColor, style.outlineStyle].join(" ") })
    const answerText = answerWord.replace("{answer}", "42")
    const article = document.querySelector("article")
    return {
      feedback: (quiz.querySelector(".plantoir-quiz-feedback")?.textContent ?? "").trim(),
      ticked: quiz.querySelectorAll("input:checked").length,
      answerShown: shown(quiz.querySelector(".plantoir-quiz-answer")) || (article?.innerText ?? "").includes(answerText),
      alike: new Set(looks).size <= 1,
    }
  }, QUIZ_WORDS.answerIs)
  const givenAway = []
  if (before.feedback !== "") givenAway.push(`feedback "${before.feedback}"`)
  if (before.ticked > 0) givenAway.push(`${before.ticked} choice(s) ticked`)
  if (before.answerShown) givenAway.push("the answer shown")
  if (!before.alike) givenAway.push("one choice marked out from the others")
  if (givenAway.length > 0) return { fail: `the quiz gave its answer away before any press: ${givenAway.join(", ")}` }
  const choose = async (words) => {
    await quiz.locator(".plantoir-quiz-choice").filter({ hasText: words }).locator("input").first().click({ timeout: 10000 })
    await check.click({ timeout: 10000 })
    return (await waitInPage(page, () => document.querySelector(".plantoir-quiz .plantoir-quiz-feedback")?.textContent || null, 5000)) ?? ""
  }
  const wrong = await choose("32")
  if (wrong.trim() !== QUIZ_WORDS.notRight) return { fail: `the quiz did not answer a wrong choice with quizCallouts.words.site.notRight: it said "${wrong.trim()}"` }
  const right = await choose("42")
  if (right.trim() !== QUIZ_WORDS.right) return { fail: `the quiz did not answer the right choice with quizCallouts.words.site.right: it said "${right.trim()}"` }
  if ((await feedback.count()) !== 1) return { fail: "the quiz did not answer in one place" }
  return { ok: "a wrong choice, then the right one, each answered in the contract's words" }
}

// Every kind of drawing on the Quiz Diagrams page (#511), in the order the page
// has them in each of its places: what draws it, what search reads of it, and
// what search must never read. A Mermaid diagram has no description, and its
// lines are in search on every page, so nothing is asked of its words.
const QUIZ_DRAWINGS = [
  { name: "the diagram", find: ".pl-tikz", at: 0, described: "A right triangle with its longest side named", never: "zebra" },
  { name: "the circuit", find: ".pl-tikz", at: 1, described: "A battery and a resistor in one loop", never: "giraffe" },
  { name: "the graph", find: ".pl-functionplot", at: 0, described: "A line going up", never: "3.25" },
  { name: "the statistical plot", find: ".pl-statplot", at: 0, described: "Dot plot: Pets. Pets at home.", never: "5, 6, 6" },
  { name: "the Mermaid diagram", find: "code.mermaid", at: 0 },
  { name: "the pie chart", find: "code.mermaid", at: 1 },
]

ROW_CHECKS["quiz drawings"] = async ({ page }) => {
  // Each drawing as it is seen in one place: its size, its marks that take up
  // room themselves, and whether anything around it cuts it off.
  const look = ({ place, kinds }) => {
    const article = document.querySelector("article")
    const quizzes = article.querySelectorAll(".plantoir-quiz")
    const holder = { outside: article, question: quizzes[0], choice: quizzes[1], explanation: quizzes[2]?.querySelector(".plantoir-quiz-explain") }[place]
    if (!holder) return null
    const seen = []
    for (const kind of kinds) {
      const all = Array.from(holder.querySelectorAll(kind.find)).filter((one) => place !== "outside" || one.closest(".plantoir-quiz") === null)
      const drawing = all[kind.at]
      const svg = kind.find === ".pl-functionplot" ? drawing?.querySelector(".pl-plot svg") : drawing?.querySelector("svg")
      if (!svg) { seen.push(null); continue }
      const box = svg.getBoundingClientRect()
      let marks = 0
      for (const mark of svg.querySelectorAll("path, line, polyline, polygon, rect, circle, ellipse, text, use, foreignObject")) {
        const r = mark.getBoundingClientRect()
        if ((r.width > 0 || r.height > 0) && getComputedStyle(mark).visibility !== "hidden") marks += 1
      }
      let cut = false
      for (let around = drawing.parentElement; around && around !== article; around = around.parentElement) {
        if (getComputedStyle(around).overflowY !== "hidden") continue
        const outer = around.getBoundingClientRect()
        if (box.bottom > outer.bottom + 1 || box.top < outer.top - 1) cut = true
      }
      const quiz = drawing.closest(".plantoir-quiz")?.getBoundingClientRect()
      const past = quiz !== undefined && (box.right > quiz.right + 1 || box.left < quiz.left - 1)
      seen.push({ width: box.width, height: box.height, marks, cut, past, inChoice: drawing.closest(".plantoir-quiz-choice") !== null })
    }
    return seen
  }
  // A graph is drawn when it comes into view, so each is brought there, at
  // once: the site scrolls smoothly, and the next step would stop it short.
  const seenIn = async (place) => {
    let seen = null
    for (let tries = 0; tries < 60; tries += 1) {
      seen = await page.evaluate(look, { place, kinds: QUIZ_DRAWINGS })
      if (seen !== null && seen.every((one) => one !== null && one.width > 0 && one.marks > 0)) return seen
      await page.evaluate((step) => {
        const graphs = document.querySelectorAll("article .pl-functionplot")
        graphs[step % graphs.length]?.scrollIntoView({ block: "center", behavior: "instant" })
      }, tries)
      await page.waitForTimeout(250)
    }
    return seen
  }
  const outside = await seenIn("outside")
  for (const [index, kind] of QUIZ_DRAWINGS.entries()) {
    if (!outside?.[index]?.marks) return { fail: `${kind.name} outside a quiz is not drawn` }
  }
  const early = await page.evaluate(look, { place: "explanation", kinds: QUIZ_DRAWINGS })
  if (early === null) return { fail: "there is no explanation on the page" }
  if (early.some((one) => one !== null && one.width > 0)) return { fail: "a drawing in an explanation was seen before Check was pressed" }
  const quizzes = page.locator("article .plantoir-quiz")
  const answer = async (index, words) => {
    const quiz = quizzes.nth(index)
    await quiz.locator(".plantoir-quiz-choice").filter({ hasText: words }).locator("input").first().click({ timeout: 10000 })
    await quiz.locator(".plantoir-quiz-check").click({ timeout: 10000 })
    return ((await quiz.locator(".plantoir-quiz-feedback").textContent({ timeout: 5000 })) ?? "").trim()
  }
  for (const [index, words] of [[1, "Drawing 2"], [2, "Three"]]) {
    const said = await answer(index, words)
    if (said !== QUIZ_WORDS.right) return { fail: `the right choice did not answer with quizCallouts.words.site.right: it said "${said}"` }
  }
  const problems = []
  for (const place of ["question", "choice", "explanation"]) {
    const where = place === "explanation" ? "in an explanation" : `in a ${place}`
    const seen = await seenIn(place)
    for (const [index, kind] of QUIZ_DRAWINGS.entries()) {
      const here = seen?.[index]
      const there = outside[index]
      if (!here) { problems.push(`${kind.name} ${where} is not drawn`); continue }
      if (here.marks !== there.marks) { problems.push(`${kind.name} ${where} has ${here.marks} of its ${there.marks} marks`); continue }
      if (here.inChoice !== (place === "choice")) problems.push(`${kind.name} ${where} is not where it was written`)
      if (here.cut) problems.push(`${kind.name} ${where} is cut off`)
      if (here.past) problems.push(`${kind.name} ${where} reaches past its quiz`)
      const shape = (here.width / here.height) / (there.width / there.height)
      if (shape < 0.9 || shape > 1.1) problems.push(`${kind.name} ${where} has lost its shape (${Math.round(here.width)} by ${Math.round(here.height)} px, against ${Math.round(there.width)} by ${Math.round(there.height)} outside a quiz)`)
    }
  }
  const found = await page.evaluate(async () => {
    const script = document.querySelector('script[src$="postscript.js"], script[src$="prescript.js"]')
    const index = await (await fetch(new URL("static/contentIndex.json", script.src))).json()
    return Object.values(index).find((one) => one.title === "Quiz Diagrams")?.content ?? ""
  })
  for (const kind of QUIZ_DRAWINGS) {
    if (kind.described === undefined) continue
    if (!found.includes(kind.described)) problems.push(`${kind.name}'s description is not in search`)
    if (found.includes(kind.never)) problems.push(`${kind.name}'s own words are in search ("${kind.never}")`)
  }
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `${QUIZ_DRAWINGS.length} kinds of drawing, each seen in a question, a choice and an explanation as it is outside a quiz (${outside.map((one) => one.marks).join(", ")} marks), and search has their descriptions alone` }
}

ROW_CHECKS["quiz stays put"] = async ({ page }) => {
  // How many of the page's diagrams have their words, each word with room.
  const worded = () => {
    let count = 0
    for (const code of document.querySelectorAll("article code.mermaid")) {
      const labels = Array.from(code.querySelectorAll("svg foreignObject"))
      const seen = labels.filter((label) => label.getBoundingClientRect().width > 0 && /\S/.test(label.textContent))
      if (seen.length >= 2) count += 1
    }
    return count
  }
  if (!(await waitInPage(page, worded, 30000))) return { fail: "the tall diagram is not drawn" }
  const quiz = page.locator("article .plantoir-quiz").last()
  await quiz.evaluate((one) => one.scrollIntoView({ block: "center", behavior: "instant" }))
  await quiz.locator("input").first().click({ timeout: 10000 })
  const top = () => quiz.evaluate((one) => Math.round(one.getBoundingClientRect().top))
  const before = await top()
  await quiz.locator(".plantoir-quiz-check").click({ timeout: 10000 })
  const drawn = await waitInPage(page, () => {
    const labels = document.querySelectorAll("article .plantoir-quiz-explain:not([hidden]) code.mermaid svg foreignObject")
    return Array.from(labels).filter((label) => label.getBoundingClientRect().width > 0 && /\S/.test(label.textContent)).length >= 2
  }, 15000)
  const after = await top()
  if (!drawn) return { fail: "the diagram in the explanation has no words" }
  if (Math.abs(after - before) > 4) return { fail: `the quiz moved in the window when Check was pressed: from ${before} to ${after} px` }
  return { ok: `Check pressed, the explanation's diagram drawn with its words, and the quiz at ${after} px in the window, from ${before}` }
}

ROW_CHECKS.tasks = async ({ page, context, record, base }) => {
  const box = page.locator("input.plantoir-task").first()
  try {
    await box.waitFor({ state: "visible", timeout: 10000 })
  } catch {
    return { fail: "there is no task box on the page" }
  }
  if (await box.isChecked()) return { fail: "the first box was ticked before anyone pressed it" }
  await box.click({ timeout: 10000 })
  if (!(await box.isChecked())) return { fail: "the box did not tick when pressed" }
  await untilTheIndexHasArrived(page, record)
  await page.reload({ waitUntil: "load" })
  const kept = await waitInPage(page, () => document.querySelector("input.plantoir-task")?.checked === true, 5000)
  if (!kept) return { fail: "a tick did not survive a reload" }
  return { ok: "a box ticked by a real press was still ticked after a reload" }
}

ROW_CHECKS.progress = async ({ page, base, record }) => {
  await untilTheIndexHasArrived(page, record)
  await page.goto(base + "My-Progress", { waitUntil: "load", timeout: 60000 })
  const row = await waitInPage(page, () => {
    const holder = document.querySelector("[data-plantoir-progress]")
    if (!holder) return { why: "no My Progress on the page" }
    for (const link of holder.querySelectorAll("a")) {
      if (/Rendered-Check\/Tasks/.test(link.getAttribute("href") ?? "")) {
        const tableRow = link.closest("tr") ?? link.parentElement
        return { text: (tableRow?.textContent ?? "").replace(/\s+/g, " ").trim() }
      }
    }
    return null
  }, 10000)
  if (!row || row.why) return { fail: `My Progress did not read the Tasks page: ${row?.why ?? "no row for it"}` }
  const wanted = PROGRESS_WORDS.count.replace("{done}", "1").replace("{total}", "2")
  if (!row.text.includes(wanted)) return { fail: `My Progress did not read 1 of 2 on the Tasks page's row: it reads "${row.text}"` }
  return { ok: `My Progress reads ${wanted} on the Tasks page's row` }
}

// Music (#679): every tune is the build's own drawing, there before any
// script runs, in the page's text colour; a tune written on one long line
// drawn broken into lines at its own size (musicFences.drawing.wrap); Play
// only where the contract puts it (not with play: no; in a quiz's question,
// yes), and the sounds' credit under it; nothing of the player fetched
// before a press.
ROW_CHECKS.music = async ({ page, record }) => {
  const absent = process.env.PLANTOIR_RENDERED_NO_SOUNDS
  if (absent) return { skip: `no copy of the sounds on this Mac - ${absent}` }
  const fixture = ROWS.soundsFixture
  const served = await page.evaluate(() => fetch(location.href).then((answer) => answer.text()))
  const servedNotes = (served.match(/class="abcjs-note /g) ?? []).length
  if (servedNotes === 0) return { fail: "not drawn: the page as the site serves it holds no drawn note (the tunes stayed as source text)" }
  const seen = await page.evaluate(() => {
    const figures = Array.from(document.querySelectorAll("figure.pl-music"))
    const probe = document.createElement("span")
    probe.style.color = "var(--dark)"
    document.body.append(probe)
    const dark = getComputedStyle(probe).color
    probe.remove()
    return figures.map((figure) => {
      const svg = figure.querySelector(":scope > .pl-music-drawing svg")
      const credit = figure.querySelector(".pl-music-credit")
      return {
        drawn: svg !== null,
        notes: svg ? svg.querySelectorAll(".abcjs-note").length : 0,
        height: svg ? Math.round(svg.getBoundingClientRect().height) : 0,
        width: svg ? Math.round(svg.getBoundingClientRect().width) : 0,
        inQuiz: figure.closest(".plantoir-quiz") !== null,
        fill: svg ? svg.getAttribute("fill") : null,
        colour: svg ? getComputedStyle(svg).color : null,
        dark,
        play: figure.querySelector(".pl-music-play") !== null,
        inChoice: figure.closest(".plantoir-quiz-choice") !== null,
        credit: credit ? { text: credit.textContent.replace(/\s+/g, " ").trim(), links: Array.from(credit.querySelectorAll("a")).map((a) => ({ href: a.getAttribute("href"), rel: a.getAttribute("rel") ?? "" })) } : null,
      }
    })
  })
  if (seen.length !== 5) return { fail: `not drawn: the Music page has ${seen.length} tunes, not its 5` }
  for (const [index, tune] of seen.entries()) {
    if (!tune.drawn) return { fail: `not drawn: tune ${index + 1} has no drawing` }
    if (tune.fill !== "currentColor" || tune.colour !== tune.dark) return { fail: `tune ${index + 1} is not in the page's text colour (fill ${tune.fill}, ${tune.colour} against ${tune.dark})` }
  }
  if (seen[0].notes !== fixture.notes) return { fail: `the first tune shows ${seen[0].notes} notes, not its ${fixture.notes}` }
  if (!seen[0].play) return { fail: "the tune with Play has no Play button" }
  if (seen[1].play) return { fail: "the tune with play: no has a Play button" }
  // The long line: drawn again with abcjs's own line breaks, so it is at
  // least four staff lines tall, not a sliver (240 bars on a line were 7 px).
  const long = seen[2]
  if (long.play) return { fail: "the long tune, which says play: no, has a Play button" }
  if (long.height < fixture.longLineAtLeast * long.width) return { fail: `too small to read: the tune written on one long line is drawn ${long.height} px tall at ${long.width} px wide, so it was not broken into lines` }
  if (!seen[3].inQuiz || seen[3].inChoice || !seen[3].play) return { fail: "the tune in the quiz's question has no Play button, or the quiz did not take it" }
  if (!seen[4].play) return { fail: "the rhythm on a percussion clef has no Play button" }
  const credit = seen[0].credit
  if (!credit) return { fail: "credit line: the sounds' credit is not under the tune with Play" }
  if (credit.text !== MUSIC.credit.sentence || !credit.links.some((link) => link.href === MUSIC.credit.licenceUrl && /\blicense\b/.test(link.rel))) {
    return { fail: `credit line: not the contract's sentence with its licence linked: "${credit.text}"` }
  }
  const early = record.sitePaths.filter((path) => path.startsWith("/static/abcjs/"))
  if (early.length > 0) return { fail: `the player was fetched before any press: ${early[0]}` }
  return { ok: `${seen.length} tunes drawn by the build (${servedNotes} notes in the page as served), the long line broken into lines (${long.height} px tall at ${long.width} px wide), Play on the three that have it, one of them in a quiz's question and one a rhythm on a percussion clef, the sounds' credit under it, nothing of the player fetched` }
}

// A real press of Play: the player and the sounds from the site's own copy,
// the drawing drawn again in place, a note lit, and Stop. Then the rhythm on
// a percussion clef, which plays on a wood block (musicFences.sounds
// .percussion, ruling 305.8) and asks for no other sound.
ROW_CHECKS["music play"] = async ({ page, record, engine: browserEngine }) => {
  const absent = process.env.PLANTOIR_RENDERED_NO_SOUNDS
  if (absent) return { skip: `no copy of the sounds on this Mac - ${absent}` }
  const fixture = ROWS.soundsFixture
  const isolated = await page.evaluate(() => self.crossOriginIsolated === true)
  if (expectsIsolation() && !isolated) return { fail: `could not play where it must: the Music page is not cross-origin isolated on ${options.host}` }
  // The one browser that has no Web Audio cannot play a tune: the press is
  // left out there, by name (ruling 313.17).
  const allowed = skipAllowed("rows", "music play", browserEngine)
  if (allowed) return { allowed: skipWords(allowed) }
  const { answered, listen } = answersFrom("/static/abcjs/", record.siteRoot)
  page.on("response", listen)
  const shape = () => {
    const svg = document.querySelector("figure.pl-music .pl-music-drawing svg")
    if (!svg) return null
    return JSON.stringify([svg.getAttribute("viewBox"), Array.from(svg.querySelectorAll("path")).map((one) => one.getAttribute("d")), Array.from(svg.querySelectorAll("text")).map((one) => [one.getAttribute("x"), one.getAttribute("y"), one.textContent])])
  }
  const before = await page.evaluate(shape)
  const figure = page.locator("figure.pl-music[data-music]").first()
  await figure.locator(".pl-music-play").click({ timeout: 15000 })
  const started = Date.now()
  const outcome = await waitInPage(page, () => {
    const f = document.querySelector("figure.pl-music[data-music]")
    if (!f) return null
    if (f.dataset.musicState === "failed") return { playing: false, said: f.querySelector(".pl-music-status")?.textContent ?? "" }
    if (f.dataset.musicState === "playing" && f.querySelectorAll(".pl-music-now").length > 0) return { playing: true, button: f.querySelector(".pl-music-play").textContent }
    return null
  }, 60000)
  page.off("response", listen)
  if (!outcome?.playing) return { fail: `could not play on a real press (the page said: ${outcome?.said || "nothing within 60 s"})` }
  const seconds = ((Date.now() - started) / 1000).toFixed(1)
  if (outcome.button !== MUSIC.words.site.stop) return { fail: `while it plays the button reads "${outcome.button}", not "${MUSIC.words.site.stop}"` }
  const after = await page.evaluate(shape)
  if (after !== before) return { fail: "the drawing moved when it was drawn again on the press: the notes lit are not the notes the page showed" }
  const engine = answered.find((one) => one.path.endsWith("/abcjs-basic-min.js"))
  if (!engine || engine.status !== 200) return { fail: "could not play: the player did not come from the site's own static/abcjs/" }
  const sounds = answered.filter((one) => one.path.includes("/static/abcjs/sounds/"))
  const folders = [...new Set(sounds.map((one) => one.path.split("/static/abcjs/sounds/")[1].split("/")[0]))].sort()
  if (JSON.stringify(folders) !== JSON.stringify(fixture.playFolders)) return { fail: `the press fetched the sounds ${folders.join(", ") || "none"}, not ${fixture.playFolders.join(", ")}` }
  const bad = sounds.find((one) => one.status !== 200)
  if (bad) return { fail: `could not play: ${bad.path} answered ${bad.status}` }
  await figure.locator(".pl-music-play").click({ timeout: 15000 })
  const stopped = await waitInPage(page, () => {
    const f = document.querySelector("figure.pl-music[data-music]")
    return f && f.dataset.musicState === "stopped" ? { button: f.querySelector(".pl-music-play").textContent, lit: f.querySelectorAll(".pl-music-now").length } : null
  }, 10000)
  if (!stopped || stopped.button !== MUSIC.words.site.play || stopped.lit !== 0) return { fail: "a second press did not stop the tune" }
  const rhythm = await playTheRhythm(page, record, fixture)
  if (rhythm.fail) return rhythm
  return { ok: `played on a real press in ${seconds} s from the site's own copy (${sounds.length} sound files from ${folders.join(" and ")}, each 200), a note lit, the drawing where it was, ${isolated ? "on an isolated page" : "on a page that is not isolated"}; a second press stopped it; ${rhythm.ok}` }
}

// The rhythm on a percussion clef, pressed after the first tune has stopped.
async function playTheRhythm(page, record, fixture) {
  const which = "figure.pl-music[data-music]:has(figcaption:text('plantoir-rendered-music-rhythm'))"
  const figure = page.locator(which)
  if (await figure.count() !== 1) return { fail: "the rhythm on a percussion clef has no Play button" }
  const { answered, listen } = answersFrom("/static/abcjs/sounds/", record.siteRoot)
  page.on("response", listen)
  await figure.locator(".pl-music-play").click({ timeout: 15000 })
  const outcome = await waitInPage(page, () => {
    const f = Array.from(document.querySelectorAll("figure.pl-music[data-music]"))
      .find((one) => one.querySelector("figcaption")?.textContent.includes("plantoir-rendered-music-rhythm"))
    if (!f) return null
    if (f.dataset.musicState === "failed") return { playing: false, said: f.querySelector(".pl-music-status")?.textContent ?? "" }
    if (f.dataset.musicState === "playing" && f.querySelectorAll(".pl-music-now").length > 0) return { playing: true }
    return null
  }, 60000)
  page.off("response", listen)
  if (!outcome?.playing) return { fail: `the rhythm on a percussion clef could not play on a real press (the page said: ${outcome?.said || "nothing within 60 s"})` }
  const folders = [...new Set(answered.map((one) => one.path.split("/static/abcjs/sounds/")[1].split("/")[0]))].sort()
  if (JSON.stringify(folders) !== JSON.stringify(fixture.rhythmFolders)) return { fail: `the rhythm on a percussion clef could not play as it should: the press fetched the sounds ${folders.join(", ") || "none"}, not ${fixture.rhythmFolders.join(", ")}` }
  const bad = answered.find((one) => one.status !== 200)
  if (bad) return { fail: `the rhythm on a percussion clef could not play: ${bad.path} answered ${bad.status}` }
  await figure.locator(".pl-music-play").click({ timeout: 15000 })
  return { ok: `the rhythm on a percussion clef played from ${folders.join(" and ")}` }
}

// Circuits (#487): the licence under each, nothing fetched before a press, and
// each opened for real from the site's own simulator: one a student can
// change, put back by Start over, and one locked.
ROW_CHECKS.circuit = async ({ page, context, record }) => {
  const figures = page.locator("figure.pl-circuit")
  const count = await figures.count()
  if (count !== 3) return { fail: `did not open: the page has ${count} circuits, not 3` }
  // Judged by where the link leads, never by how its address is spelled:
  // Netlify rewrites the page's `licence.html` to `/static/circuitjs/licence`
  // as it publishes, and answers both. Asked for outside the page, so it is
  // not counted below as the simulator being fetched before a press.
  const licenceLinks = await page.evaluate((words) => {
    const addresses = []
    for (const figure of document.querySelectorAll("figure.pl-circuit")) {
      const link = figure.querySelector("a.pl-circuit-licence")
      if (link !== null && link.getClientRects().length > 0 && link.textContent === words) addresses.push(link.href)
    }
    return addresses
  }, CIRCUITS.words.site.licence)
  if (licenceLinks.length !== 3) return { fail: `the link to the simulator's licence and source is under ${licenceLinks.length} of 3 circuits` }
  for (const address of new Set(licenceLinks)) {
    if (new URL(address).origin !== new URL(page.url()).origin) return { fail: `the link to the simulator's licence and source leaves the site: ${address}` }
    const answer = await context.request.get(address, { failOnStatusCode: false, timeout: 30000 })
    askedOfTheSite.set(withoutFragment(address), answer.ok())
    if (answer.status() !== 200) return { fail: `the link to the simulator's licence and source answered ${answer.status()}: ${address}` }
    if (!(await answer.text()).includes(CIRCUIT_LICENCE_TITLE)) return { fail: `the link to the simulator's licence and source answered 200 with another page: ${address}` }
  }
  const isolated = await page.evaluate(() => self.crossOriginIsolated === true)
  if (expectsIsolation() && !isolated) return { fail: `did not open where it must: the Circuit page is not cross-origin isolated on ${options.host}` }
  const early = record.sitePaths.filter((path) => path.startsWith("/static/circuitjs/") || /^\/static\/circuit-files\/.*\.txt$/.test(path))
  if (early.length > 0) return { fail: `the simulator was fetched before any press: ${early[0]}` }
  // Answers what the circuit's own simulator says, once it is open.
  const opened = async (index, button) => {
    await figures.nth(index).locator(button).click({ timeout: 15000 })
    return await waitInPage(page, (index) => {
      const f = document.querySelectorAll("figure.pl-circuit")[index]
      const said = f.querySelector(".pl-circuit-message")
      if (said && !said.hidden && said.textContent.trim() !== "") return { open: false, said: said.textContent.trim() }
      if (!f.classList.contains("pl-circuit-loaded")) return null
      const inside = f.querySelector(".pl-circuit-stage > iframe").contentWindow
      const simulator = inside.CircuitJS1
      return { open: true, parts: simulator.getElements().length, running: simulator.isRunning(), time: simulator.getTime(),
        // The search of parts stands in the menu bar, and nowhere else.
        menus: Array.from(inside.document.querySelectorAll("input[placeholder]")).some((one) => one.getClientRects().length > 0),
        asked: inside.location.search }
    }, 70000, index)
  }
  const first = await opened(0, ".pl-circuit-open")
  if (!first?.open) return { fail: `did not open on a real press (the page said: ${first?.said ?? "nothing within 70 s"})` }
  if (first.parts !== 5) return { fail: `the open circuit has ${first.parts} parts, not the file's 5` }
  if (!first.running || !first.menus) return { fail: `the open circuit is not running with its menus (running ${first.running}, menus ${first.menus})` }
  const goesOn = await waitInPage(page, (before) => document.querySelector("figure.pl-circuit iframe").contentWindow.CircuitJS1.getTime() > before, 10000, first.time)
  if (!goesOn) return { fail: "the open circuit's time does not go on" }
  await page.evaluate(() => document.querySelector("figure.pl-circuit iframe").contentWindow.CircuitJS1.importCircuit("$ 1 0.000005 10.2 50 5 43 5e-11\nr 304 128 432 128 0 1000\n", false))
  const again = await opened(0, ".pl-circuit-again")
  if (!again?.open || again.parts !== 5) return { fail: `Start over did not bring the teacher's circuit back (${again?.parts ?? "no"} parts)` }
  const second = await opened(1, ".pl-circuit-open")
  if (!second?.open) return { fail: `did not open on a real press: the locked circuit (the page said: ${second?.said ?? "nothing within 70 s"})` }
  if (second.menus || !second.asked.includes("editable=false") || !second.asked.includes("conventionalCurrent=false")) {
    return { fail: `the second circuit is not locked with its current the electrons' way (menus ${second.menus}, ${second.asked})` }
  }
  const printed = await page.evaluate(async () => {
    window.dispatchEvent(new Event("beforeprint"))
    const pictures = Array.from(document.querySelectorAll("img.pl-circuit-print"))
    await Promise.all(pictures.map((picture) => picture.decode().catch(() => {})))
    return pictures.filter((picture) => picture.naturalWidth > 100).length
  })
  if (printed !== 2) return { fail: `on paper ${printed} of the 2 open circuits have a picture of themselves` }
  return { ok: "both circuits opened from the site's own simulator on a real press; one runs and Start over puts it back, one is locked; both have a picture for paper" }
}

// PhET (#674): the simulation opens on a real press from the site's own
// copy, its frame's address is the contract's (phetFences.address), it is
// never cropped, and PhET's credit line is under it. The own-host row on
// the same page judges every request the simulation's frame made.
ROW_CHECKS.phet = async ({ page, record, engine }) => {
  const absent = process.env.PLANTOIR_RENDERED_NO_PHET
  if (absent) return { skip: `no copy of the simulation on this Mac - ${absent}` }
  const fixture = ROWS.phetFixture
  const figure = page.locator("figure.pl-phet").first()
  if ((await figure.count()) === 0) return { fail: "did not open: there is no simulation's card on the page" }
  const credit = await page.evaluate(() => {
    const line = document.querySelector("figure.pl-phet .pl-phet-attribution")
    if (!line || line.getClientRects().length === 0) return null
    return { text: line.textContent.replace(/\s+/g, " ").trim(), links: Array.from(line.querySelectorAll("a")).map((a) => ({ href: a.getAttribute("href"), rel: a.getAttribute("rel") ?? "" })) }
  })
  if (!credit) return { fail: "the credit line PhET's licence asks for is not under the card" }
  if (credit.text !== PHET.attribution.sentence) return { fail: `the credit line is not PhET's sentence (phetFences.attribution): "${credit.text}"` }
  if (!credit.links.some((link) => link.href === PHET.attribution.licenceUrl && /\blicense\b/.test(link.rel)) || !credit.links.some((link) => link.href === PHET.attribution.siteUrl)) {
    return { fail: `the credit line's links are not the licence's and PhET's (${JSON.stringify(credit.links)})` }
  }
  // Where the host isolates a page for live input, this one must be, or the
  // isolation sabotage would prove nothing (phetFences.isolation).
  const isolated = await page.evaluate(() => self.crossOriginIsolated === true)
  if (expectsIsolation() && !isolated) return { fail: `did not open where it must: the Simulation page is not cross-origin isolated on ${options.host}` }
  const early = record.sitePaths.filter((path) => path.startsWith("/static/phet/") && !path.endsWith(".png"))
  if (early.length > 0) return { fail: `the simulation was fetched before any press: ${early[0]}` }
  // Up to here the row is judged everywhere. In the one browser that cannot
  // start a simulation the press is left out, by name (ruling 288.1), so
  // nothing the simulation would then say there has to be excused.
  const allowed = skipAllowed("rows", "phet", engine)
  if (allowed) return { allowed: skipWords(allowed) }
  await figure.locator(".pl-phet-open").click({ timeout: 15000 })
  const started = Date.now()
  const outcome = await waitInPage(page, () => {
    const f = document.querySelector("figure.pl-phet")
    if (!f) return null
    if (f.classList.contains("pl-phet-loaded")) return { open: true }
    const said = f.querySelector(".pl-phet-message")
    if (said && !said.hidden && said.textContent.trim() !== "") return { open: false, said: said.textContent.trim() }
    return null
  }, 90000)
  if (!outcome?.open) return { fail: `did not open on a real press (the page said: ${outcome?.said ?? "nothing within 90 s"})` }
  const seconds = ((Date.now() - started) / 1000).toFixed(1)
  const frame = page.frames().find((one) => one.url().includes(`/static/phet/${fixture.sim}/`))
  if (!frame) return { fail: "did not open: no frame of the site's own copy" }
  const address = new URL(frame.url())
  if (!address.search.startsWith("?" + PHET.address.fixed.join("&") + "&")) return { fail: `the frame's address does not start with ${PHET.address.fixed.join("&")} (yotta): ${address.search}` }
  const inside = await waitInPage(frame, () => {
    const phet = window.phet
    if (!phet || !phet.joist || !phet.joist.sim) return null
    const asked = phet.chipper.queryParameters
    return { yotta: asked.yotta, allowLinks: asked.allowLinks, locale: phet.chipper.locale, screens: phet.joist.sim.screens.length }
  }, 60000)
  if (!inside) return { fail: "did not open: the simulation never started in its frame" }
  // It is there while its loading bar still moves: its screens must be built
  // and it must have begun to step (websiteCheck.judged.simulation).
  await page.evaluate(JUDGEMENTS)
  const running = await waitInPage(page, () => window.plantoirWebsiteCheck.simulationStarted(document.querySelector("figure.pl-phet")), 60000)
  if (!running) return { fail: "did not open: the simulation stayed on its loading bar" }
  if (inside.yotta !== false) return { fail: `the simulation reports to PhET: its yotta setting is ${inside.yotta}` }
  if (inside.allowLinks !== false) return { fail: `the simulation's links to PhET are on: allowLinks is ${inside.allowLinks}` }
  if (inside.locale !== fixture.locale) return { fail: `the simulation is in ${inside.locale}, not the fence's ${fixture.locale}` }
  if (inside.screens !== fixture.screens) return { fail: `the simulation shows ${inside.screens} screens, not the fence's ${fixture.screens}` }
  const box = await page.evaluate(() => {
    const f = document.querySelector("figure.pl-phet")
    const stage = f.querySelector(".pl-phet-stage")
    const shown = stage?.querySelector("iframe")
    if (!stage || !shown) return null
    const rect = (element) => { const r = element.getBoundingClientRect(); return { left: r.left, top: r.top, right: r.right, bottom: r.bottom, width: r.width, height: r.height } }
    const shape = (f.style.getPropertyValue("--pl-phet-ratio") || "1024 / 618").split("/").map((part) => Number(part.trim()))
    return { frame: rect(shown), stage: rect(stage), figure: rect(f), shape: shape[0] / shape[1] }
  })
  if (!box) return { fail: "did not open: the frame is not in the simulation's box" }
  const within = (inner, outer) => inner.left >= outer.left - 1 && inner.top >= outer.top - 1 && inner.right <= outer.right + 1 && inner.bottom <= outer.bottom + 1
  const ratio = box.frame.width / box.frame.height
  const wanted = Number.isFinite(box.shape) && box.shape > 0 ? box.shape : 1024 / 618
  if (!within(box.frame, box.stage) || !within(box.frame, box.figure) || Math.abs(ratio - wanted) / wanted > 0.03) {
    return { fail: `cropped: the frame is ${Math.round(box.frame.width)} x ${Math.round(box.frame.height)}, not the simulation's shape (${wanted.toFixed(3)} wide to 1 high), or reaches outside its box, so PhET's logo may be out of view` }
  }
  // PhET stops a click on a greyed control in its hidden list for screen
  // readers with an inline handler, which a host's policy can refuse (#1230).
  // Each greyed control is sent a click by script, as assistive technology
  // sends one: no pointer can reach that list, so a real press proves nothing
  // here (the one such use, test_browser_checks_press_for_real.py -> ALLOWED).
  const greyed = await waitInPage(frame, () => {
    const greyedForReaders = Array.from(document.querySelectorAll('[onclick="return false"]'))
    if (greyedForReaders.length === 0) return null
    let stopped = 0
    const note = (event) => { if (event.defaultPrevented) stopped += 1 }
    window.addEventListener("click", note)
    for (const greyedForReader of greyedForReaders) greyedForReader.click()
    window.removeEventListener("click", note)
    return { all: greyedForReaders.length, stopped }
  }, 30000)
  if (!greyed) return { fail: "greyed controls: the simulation marked none in its list for screen readers, so nothing shows whether they stay off" }
  if (greyed.stopped !== greyed.all) return { fail: `greyed controls: a click got through to ${greyed.all - greyed.stopped} of the simulation's ${greyed.all} greyed controls (the policy its files are sent refuses PhET's onclick="return false")` }
  return { ok: `opened on a real press from the site's own copy in ${seconds} s (${inside.locale}, ${inside.screens} screen, yotta and links off, ${Math.round(box.frame.width)} x ${Math.round(box.frame.height)}, ${isolated ? "on an isolated page" : "on a page that is not isolated"}, ${greyed.all} greyed controls stayed off when clicked, PhET's credit line under it)` }
}

// Presses the button of model `index` and answers { open: true }, or
// { open: false, said } with the page's own words for why not, or null.
async function openModelNumber(page, index) {
  await page.locator("figure.pl-model[data-model]").nth(index).locator(".pl-model-open").click({ timeout: 15000 })
  return waitInPage(page, (index) => {
    const figure = document.querySelectorAll("figure.pl-model[data-model]")[index]
    const message = figure?.querySelector(".pl-model-message")
    if (message && !message.hidden) return { open: false, said: message.textContent }
    const controls = figure?.querySelector(".pl-model-controls")
    return figure?.querySelector(".pl-model-view canvas") && controls && !controls.hidden ? { open: true } : null
  }, 30000, index)
}

// A picture of a model's canvas, taken once what has been drawn has had a
// frame to be shown in, and where the model stands in it.
async function lookAt(canvas) {
  await canvas.evaluate(() => new Promise((shown) => requestAnimationFrame(() => requestAnimationFrame(() => shown(true)))))
  const bytes = await canvas.screenshot()
  return { bytes, picture: bytes.toString("base64"), model: modelIn(bytes), apart: null }
}

// Looks until a picture is what `wanted` asks, at most 10 s, and answers the
// last one: what was drawn is on the screen when the machine gets to it.
// `look` takes one look; a look whose `apart` is not null is not over yet.
async function lookUntil(canvas, wanted, look = lookAt) {
  const until = Date.now() + 10000
  const done = (seen) => seen.apart === null && wanted(seen)
  let seen = await look(canvas)
  while (!done(seen) && Date.now() < until) seen = await look(canvas)
  return seen
}

// The same view of the model, whichever machine drew the two pictures: never
// asked pixel by pixel (a PC's graphics card failed that, 2026-12-30).
const sameView = (one, other) => one.picture === other.picture || (sameStanding(one, other) && shareApart(one.bytes, other.bytes) <= SAME_VIEW_AT_MOST)

// The model as it opened: in the picture, and the same in two looks running.
async function lookOnceStill(canvas, look = lookAt) {
  let last = null
  return lookUntil(canvas, (seen) => {
    const still = last !== null && seen.model !== null && sameView(seen, last)
    last = seen
    return still
  }, look)
}

// How the first model stood when it opened, by page: what Reset must bring
// back. From the screenshot, before any press, so a Reset that is wrong the
// same way every time cannot be its own measure.
const openedStanding = new WeakMap()

// How far apart, in px, the model may stand in the canvas's own pixels and in
// the screenshot and still be the same: the canvas may stand between two
// pixels of the page, and its edges are blended with the page's own paper.
const SAME_ON_SCREEN = 4
const standsWith = (one, other) => ["wide", "tall", "right", "down"].every((name) => Math.abs(one[name] - other[name]) <= SAME_ON_SCREEN)

// Playwright's WebKit on Windows took an EMPTY screenshot of a model in every
// one of these rows, on both hosts, while the drawing's context was alive and
// the canvas, drawn and read in one go, held the model (measured 2026-12-31;
// why is not known). Only there may a screenshot be empty; one that shows a
// model must still agree with the canvas.
const screenshotMayBeEmpty = (engine) => engine === "webkit" && process.platform === "win32"

// Why the page does not show the model the canvas holds, or null.
function notOnThePage(held, screen, engine) {
  if (held.model === null) return null
  if (screen.model !== null) return standsWith(held.model, screen.model) ? null : `the canvas holds it ${standing(held.model)}, and the screenshot shows it ${standing(screen.model)}`
  if (!screenshotMayBeEmpty(engine)) return `the canvas holds it ${standing(held.model)}, and the screenshot shows nothing of it`
  return held.uncovered ? null : `the canvas holds it ${standing(held.model)}, and the canvas is hidden, or something covers its middle`
}

// One look at a model in hand: judged from the canvas's own pixels, as the
// viewer last drew them, and held against the screenshot (`apart`).
async function lookInHand(canvas, engine) {
  const screen = await lookAt(canvas)
  const held = await canvas.evaluate((canvas) => {
    const box = canvas.getBoundingClientRect()
    return {
      png: canvas.getContext("webgl2").isContextLost() ? null : canvas.plantoirKept?.png ?? null,
      uncovered: canvas.checkVisibility({ opacityProperty: true, visibilityProperty: true }) && document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2) === canvas,
    }
  })
  const bytes = held.png === null ? null : Buffer.from(held.png.split(",")[1], "base64")
  const model = bytes === null ? null : modelIn(bytes)
  return { bytes, picture: held.png, model, apart: notOnThePage({ model, uncovered: held.uncovered }, screen, engine), screenEmpty: model !== null && screen.model === null }
}

// Why a picture of an open model is empty, in facts, for the row's failure
// (the stand-in for Safari on a PC, 2026-12-31, whose log could not say):
// whether the browser has taken the drawing's context away, and whether the
// model is in the viewer's own picture for paper, which is drawn and read in
// one go. There but not in the row's own picture, the viewer CAN draw it and
// did not (a model in hand: with how often it drew since the last press), or
// the drawing does not reach the screenshot (the `model` row).
async function whyEmpty(canvas) {
  const facts = await canvas.evaluate((canvas) => {
    const times = canvas.plantoirKept?.times ?? null
    window.dispatchEvent(new Event("beforeprint"))
    const gl = canvas.getContext("webgl2")
    const box = canvas.getBoundingClientRect()
    return {
      times,
      lost: gl === null ? null : gl.isContextLost(),
      canvas: `${canvas.width} by ${canvas.height}`,
      box: `${Math.round(box.width)} by ${Math.round(box.height)}`,
      paper: canvas.closest("figure").querySelector(":scope > .pl-model-print")?.src ?? "",
    }
  }).catch((error) => ({ error: whyItFailed(error) }))
  if (facts.error) return ` (why could not be asked: ${facts.error})`
  const told = facts.paper.startsWith("data:image/png;base64,") ? standing(modelIn(Buffer.from(facts.paper.split(",")[1], "base64"))) : "no picture"
  const context = facts.lost === null ? "gone" : facts.lost ? "LOST" : "alive"
  const drew = facts.times === null ? "" : `the viewer drew ${facts.times} times since the last press; `
  return ` (${drew}the drawing's context is ${context}; drawn and read in one go, as for paper: ${told}; the canvas is ${facts.canvas}, shown at ${facts.box})`
}

// 3D models (#691): opened by a real press, from the site's own files, turned
// by the buttons under it, and what paper gets.
ROW_CHECKS.model = async ({ page, record }) => {
  const figures = page.locator("figure.pl-model[data-model]")
  const count = await figures.count()
  if (count !== 2) return { fail: `not placed: the Models page has ${count} models, not its 2` }
  const ours = (path) => path.startsWith("/static/three/") || /\.(stl|glb)$/i.test(path)
  const early = record.sitePaths.filter(ours)
  if (early.length > 0) return { fail: `fetched before any press: ${early[0]}` }
  for (let index = 0; index < count; index += 1) {
    const outcome = await openModelNumber(page, index)
    if (!outcome || !outcome.open) return { fail: `did not open: model ${index + 1} said "${outcome?.said ?? "nothing"}"` }
  }
  const first = figures.first()
  const canvas = first.locator(".pl-model-view canvas")
  const opened = await lookOnceStill(canvas)
  if (opened.model === null) return { fail: "did not open: nothing of the model is in its picture" }
  openedStanding.set(page, opened.model)
  // Zoom out undoes Zoom in, so each is judged against the press before it;
  // one more turn, seen, keeps Reset from having nothing to do.
  const turns = MODELS.page.controls.filter((name) => name !== "reset")
  let before = opened
  for (const name of [...turns, "turnLeft"]) {
    await first.getByRole("button", { name: MODELS.words.site[name], exact: true }).click({ timeout: 15000 })
    // An empty picture is no change: it is a model not drawn yet, or lost.
    const after = await lookUntil(canvas, (seen) => seen.model !== null && !sameView(seen, before))
    if (after.model === null) return { fail: `nothing of the model is in the picture after a press of "${MODELS.words.site[name]}"${await whyEmpty(canvas)}` }
    if (sameView(after, before)) return { fail: `the picture did not change on a press of "${MODELS.words.site[name]}"` }
    before = after
  }
  if (sameView(before, opened)) return { fail: "the model stood as it opened before Reset was pressed, so there was nothing to put back" }
  await first.getByRole("button", { name: MODELS.words.site.reset, exact: true }).click({ timeout: 15000 })
  const back = await lookUntil(canvas, (seen) => sameView(seen, opened))
  if (!sameView(back, opened)) return { fail: `Reset did not put back what the model opened with: ${(100 * shareApart(back.bytes, opened.bytes)).toFixed(1)} % of the picture differs, the model ${standing(back.model)}, not ${standing(opened.model)}` }
  const link = await first.locator(".pl-model-download a").evaluate((a) => ({ words: a.textContent, saved: a.getAttribute("download") }))
  if (link.words !== MODELS.words.site.download || link.saved !== "Rendered Check Cube.stl") return { fail: `the download link reads "${link.words}" and saves "${link.saved}"` }
  // Pressed, not only read: a link the site's own router takes goes to the
  // file's address with the router's progress bar left on the page.
  const where = page.url()
  const coming = page.waitForEvent("download", { timeout: 15000 }).catch(() => null)
  await first.locator(".pl-model-download a").click({ timeout: 15000 })
  const download = await coming
  const bars = await page.locator(".navigation-progress").count()
  if (download === null || download.suggestedFilename() !== "Rendered Check Cube.stl" || bars > 0 || page.url() !== where) {
    const now = page.url()
    // The page is opened again for the rows after this one. In Safari's
    // engine a page left for a file that is then downloaded gets no more
    // files: its next font never answers (measured 2026-12-29, the hang of
    // the sabotage `model download`).
    await download?.cancel()
    await untilTheIndexHasArrived(page, record)
    await page.goto(where, { waitUntil: "load", timeout: 30000 })
    return { fail: `the model did not go through as a download: ${download === null ? "nothing was downloaded" : `saved as "${download.suggestedFilename()}"`}, ${bars} progress bars left, the page now at ${now}` }
  }
  await download.cancel()
  await page.emulateMedia({ media: "print" })
  await page.evaluate(() => window.dispatchEvent(new Event("beforeprint")))
  const paper = await page.evaluate(() => {
    const seen = (one) => one !== null && getComputedStyle(one).display !== "none" && one.getClientRects().length > 0
    return Array.from(document.querySelectorAll("figure.pl-model[data-model]")).map((figure) => ({
      picture: seen(figure.querySelector(":scope > .pl-model-print")),
      note: seen(figure.querySelector(".pl-model-print-note")) ? figure.querySelector(".pl-model-print-note").textContent : null,
      buttons: Array.from(figure.querySelectorAll("button")).filter(seen).length,
    }))
  })
  await page.emulateMedia({ media: null })
  for (const [index, one] of paper.entries()) {
    if (!one.picture || one.note !== MODELS.words.site.printNote || one.buttons > 0) return { fail: `on paper model ${index + 1} has ${one.picture ? "its picture" : "no picture"}, the note "${one.note}" and ${one.buttons} buttons` }
  }
  return { ok: "two models opened by a real press, a binary STL that begins with the word solid and a GLB named as a picture is, nothing fetched before; every button changes the picture and Reset puts it back; the download link downloads the file by its own name; both print as they stand" }
}

// The first model turned, zoomed and moved by hand (#1237): real pointer,
// wheel and key input, judged by where the model stands in the canvas's own
// pixels as the viewer last drew them (lookInHand, lib/model_picture.mjs),
// never by asking the viewer, and held against the screenshot of the page.
// Seen from above, a cube's outline is a little below its middle: how far off
// the canvas's middle it may be and still not have been moved, against its size.
const nearTheMiddle = (model) => Math.hypot(model.right, model.down) < 0.1 * Math.max(model.wide, model.tall)

// The first model, open (the `model` row opens it, and a row run without that
// one opens it itself), with what a row does to it.
async function modelInHand(page, engine) {
  const figure = page.locator("figure.pl-model[data-model]").first()
  const canvas = figure.locator(".pl-model-view canvas")
  if (await figure.count() === 0) throw new Error("no model on the page to turn, zoom or move")
  if (await canvas.count() === 0) {
    const outcome = await openModelNumber(page, 0)
    if (!outcome?.open) throw new Error(`there is no open model to turn, zoom or move: it said "${outcome?.said ?? "nothing"}"`)
    openedStanding.set(page, (await lookOnceStill(canvas)).model)
  }
  const asOpened = openedStanding.get(page) ?? null
  if (asOpened === null) throw new Error("there is no picture of the model as it opened, so nothing to judge Reset by")
  await canvas.evaluate(keepWhatIsDrawn)
  // Every input is counted as the page hears it, before anything else does,
  // so a picture taken after the count is a picture of what the input did.
  await page.evaluate(() => {
    if (window.__plantoirRenderedHeard) return
    const heard = {}
    window.__plantoirRenderedHeard = heard
    for (const kind of ["pointerup", "wheel", "touchend"]) {
      heard[kind] = 0
      window.addEventListener(kind, () => { heard[kind] += 1 }, { capture: true, passive: true })
    }
  })
  const heard = (kind) => page.evaluate((kind) => window.__plantoirRenderedHeard[kind], kind)
  const untilHeard = async (kind, count) => {
    if (!await waitInPage(page, ({ kind, count }) => window.__plantoirRenderedHeard[kind] >= count, 10000, { kind, count })) throw new Error(`the page never heard the ${kind} the browser was given`)
  }
  const middle = async () => {
    await canvas.scrollIntoViewIfNeeded()
    const box = await canvas.boundingBox()
    return { x: Math.round(box.x + box.width / 2), y: Math.round(box.y + box.height / 2) }
  }
  // Every button draws, so what was drawn before a press is let go first: a
  // press that draws nothing leaves nothing to judge, never the old picture.
  const press = async (name) => {
    await canvas.evaluate((canvas) => { Object.assign(canvas.plantoirKept, { png: null, times: 0 }) })
    await figure.getByRole("button", { name: MODELS.words.site[name], exact: true }).click({ timeout: 15000 })
  }
  // Never one look: a drawing reaches the screen when the machine gets to it,
  // and until then the picture is empty or the one before it (the stand-in
  // for Safari on a PC, 2026-12-31: the `model` row, which looks again, saw
  // the model there, and every row that looked once saw nothing). lookFor
  // looks until the picture is what the row asks, still until two looks
  // running agree; both give up after 10 s, and the row judges the last look.
  // A model the canvas holds and the page does not show is no pass either.
  let emptyScreenshots = 0
  const look = async (canvas) => {
    const seen = await lookInHand(canvas, engine)
    if (seen.screenEmpty && seen.apart === null) emptyScreenshots += 1
    return seen
  }
  const onThePage = (seen) => {
    if (seen.apart !== null) throw new Error(`the page does not show the model as it was drawn, looked at for 10 s: ${seen.apart}`)
    return seen
  }
  const lookFor = async (wanted) => onThePage(await lookUntil(canvas, wanted, look))
  const still = async () => onThePage(await lookOnceStill(canvas, look))
  return {
    middle, press, lookFor, still, heard, untilHeard,
    // Said on the row's own line, so it is never out of sight.
    told: () => emptyScreenshots === 0 ? "" : ` (${emptyScreenshots} looks judged from the canvas alone: this engine's screenshot was empty)`,
    // As it opened, then two presses farther off, so there is room to move it
    // in; the reason it cannot start from there, or its picture.
    async start() {
      await press("reset")
      const opened = await still()
      if (opened.model === null) return { fail: `nothing of the model is in the picture after Reset, looked at for 10 s${await whyEmpty(canvas)}` }
      if (!standsWith(opened.model, asOpened)) return { fail: `Reset did not leave the model as it opened: ${standing(opened.model)}, not ${standing(asOpened)}` }
      await press("zoomOut")
      await press("zoomOut")
      let last = null
      const seen = await lookFor((seen) => {
        const settled = last !== null && smaller(seen, opened) && sameView(seen, last)
        last = seen
        return settled
      })
      if (seen.model === null) return { fail: `nothing of the model is in the picture before the drag, looked at for 10 s${await whyEmpty(canvas)}` }
      if (!smaller(seen, opened)) return { fail: `two presses of "${MODELS.words.site.zoomOut}" did not make the model smaller: ${standing(seen.model)}, from ${standing(opened.model)}` }
      if (!nearTheMiddle(seen.model)) return { fail: `the model does not start in the middle: ${standing(seen.model)}` }
      return seen
    },
    async drag(right, down, { button = "left", key = null } = {}) {
      const from = await middle()
      const before = await heard("pointerup")
      if (key !== null) await page.keyboard.down(key)
      try {
        await page.mouse.move(from.x, from.y)
        await page.mouse.down({ button })
        await page.mouse.move(from.x + right, from.y + down, { steps: 8 })
        await page.mouse.up({ button })
      } finally {
        if (key !== null) await page.keyboard.up(key)
      }
      await untilHeard("pointerup", before + 1)
    },
    async wheel(down, { times = 1, key = null } = {}) {
      const at = await middle()
      await page.mouse.move(at.x, at.y)
      if (key !== null) await page.keyboard.down(key)
      try {
        for (let turn = 0; turn < times; turn += 1) {
          const before = await heard("wheel")
          await page.mouse.wheel(0, down)
          await untilHeard("wheel", before + 1)
        }
      } finally {
        if (key !== null) await page.keyboard.up(key)
      }
    },
  }
}

const smaller = (one, other) => one.model !== null && one.model.wide < other.model.wide && one.model.tall < other.model.tall
const larger = (one, other) => one.model !== null && one.model.wide > other.model.wide && one.model.tall > other.model.tall

function standing(model) {
  return model === null ? "nothing in the picture" : `${model.wide} by ${model.tall} px, ${Math.round(model.right)} right and ${Math.round(model.down)} down from the middle`
}

// Why `after` is not `before` moved by this much, or null when it is. A model
// off the middle is seen a little from the side, so its size may change a
// little; a turn or a zoom changes it, or leaves it where it was.
function notMoved(before, after, right, down) {
  const now = after.model
  if (now === null) return "nothing of it is in the picture"
  const off = Math.hypot(now.right - before.model.right - right, now.down - before.model.down - down)
  if (off > 0.2 * Math.hypot(right, down)) return `a drag of ${right} right and ${down} down left it ${standing(now)} (it was ${standing(before.model)})`
  if (Math.abs(now.wide / before.model.wide - 1) > 0.12 || Math.abs(now.tall / before.model.tall - 1) > 0.12) return `it changed its size too: ${standing(now)}, from ${standing(before.model)}`
  return null
}

// The same model in the same place, to within 2 px: the page may have been
// scrolled between the two pictures, which can redraw every edge by one.
function sameStanding(one, other) {
  if (one.picture === other.picture) return true
  if (one.model === null || other.model === null) return false
  return ["wide", "tall", "right", "down"].every((name) => Math.abs(one.model[name] - other.model[name]) <= 2)
}

function notTurned(before, after) {
  if (after.model === null) return "nothing of it is in the picture"
  if (after.picture === before.picture) return "the picture did not change"
  if (!nearTheMiddle(after.model)) return `it moved: ${standing(after.model)}`
  if (Math.abs(after.model.wide / before.model.wide - 1) < 0.02 && Math.abs(after.model.tall / before.model.tall - 1) < 0.02) return `its outline is the same: ${standing(after.model)}`
  return null
}

ROW_CHECKS["model turn"] = async ({ page, engine }) => {
  const hand = await modelInHand(page, engine)
  for (const [words, right, down] of [["across", 60, 0], ["down", 0, 40]]) {
    const before = await hand.start()
    if (before.fail) return before
    await hand.drag(right, down)
    const why = notTurned(before, await hand.lookFor((seen) => notTurned(before, seen) === null))
    if (why !== null) return { fail: `a drag ${words} did not turn the model: ${why}` }
  }
  return { ok: "a real drag across, and one down, each turn the model where it stands" + hand.told() }
}

// Control and a wheel zoom the model, no nearer and no farther than the
// buttons go; a wheel alone is the page's.
ROW_CHECKS["model zoom"] = async ({ page, engine }) => {
  const hand = await modelInHand(page, engine)
  const start = await hand.start()
  if (start.fail) return start
  await hand.wheel(-200, { key: "Control" })
  const nearer = await hand.lookFor((seen) => larger(seen, start))
  if (!larger(nearer, start)) return { fail: `Control and a wheel did not zoom in: ${standing(nearer.model)}, from ${standing(start.model)}` }
  await hand.wheel(400, { key: "Control" })
  const farther = await hand.lookFor((seen) => smaller(seen, start))
  if (!smaller(farther, start)) return { fail: `Control and a wheel did not zoom out: ${standing(farther.model)}, from ${standing(start.model)}` }
  // Each end by the wheel, then by the buttons, which stop at the contract's
  // own numbers: the pictures must be one. So close, a model may fill the
  // picture or be out of it, so both are looked at from the same six
  // presses back.
  for (const [end, down, button, back, presses] of [["farthest", 1000, "zoomOut", "zoomIn", 0], ["nearest", -1000, "zoomIn", "zoomOut", 6]]) {
    const ends = []
    for (const by of ["wheel", "buttons"]) {
      await hand.press("reset")
      if (by === "wheel") await hand.wheel(down, { times: 10, key: "Control" })
      else for (let press = 0; press < 12; press += 1) await hand.press(button)
      for (let press = 0; press < presses; press += 1) await hand.press(back)
      ends.push(await hand.still())
    }
    if (ends[1].model === null) return { fail: `nothing of the model is in the picture at its ${end}` }
    if (Math.abs(ends[0].model?.wide - ends[1].model.wide) > 2 || !(Math.abs(ends[0].model?.tall - ends[1].model.tall) <= 2)) return { fail: `Control and a wheel did not stop at the ${end} the buttons go: ${standing(ends[0].model)}, not ${standing(ends[1].model)}` }
  }
  const still = await hand.start()
  if (still.fail) return still
  const scrolled = () => page.evaluate(() => window.scrollY)
  await hand.middle()
  const from = await scrolled()
  await hand.wheel(from > 100 ? -100 : 100)
  if (!await waitInPage(page, (from) => window.scrollY !== from, 5000, from)) return { fail: "a wheel over the model did not scroll the page" }
  if (!sameStanding(await hand.still(), still)) return { fail: "a wheel over the model changed the model as it scrolled the page" }
  return { ok: "Control and a real wheel zoom the model both ways and stop where the buttons stop; a wheel alone scrolls the page and leaves the model as it was" + hand.told() }
}

const MOVES = [
  ["the right button", { button: "right" }],
  ["Shift", { key: "Shift" }],
  ["Control", { key: "Control" }],
  ["Command", { key: "Meta" }],
]

ROW_CHECKS["model move"] = async ({ page, engine }) => {
  const hand = await modelInHand(page, engine)
  for (const [words, how] of MOVES) {
    const before = await hand.start()
    if (before.fail) return before
    await hand.drag(90, 40, how)
    const why = notMoved(before, await hand.lookFor((seen) => notMoved(before, seen, 90, 40) === null), 90, 40)
    if (why !== null) return { fail: `a drag with ${words} did not move the model: ${why}` }
  }
  return { ok: `a real drag with ${MOVES.map(([words]) => words).join(", ")} each move the model with the pointer, without turning it` + hand.told() }
}

ROW_CHECKS["model moved reset"] = async ({ page, engine }) => {
  const hand = await modelInHand(page, engine)
  await hand.press("reset")
  const opened = await hand.still()
  const before = await hand.start()
  if (before.fail) return before
  await hand.drag(90, 40, { key: "Shift" })
  // Moved, not only turned: a turn is what the `model` row already puts back.
  const why = notMoved(before, await hand.lookFor((seen) => notMoved(before, seen, 90, 40) === null), 90, 40)
  if (why !== null) return { fail: `the model was not moved, so there was nothing to put back: ${why}` }
  await hand.press("reset")
  const back = await hand.lookFor((seen) => sameStanding(seen, opened))
  if (!sameStanding(back, opened) || back.model === null || !nearTheMiddle(back.model)) return { fail: `Reset did not put a moved model back in the middle: ${standing(back.model)}, not ${standing(opened.model)}` }
  return { ok: "Reset puts a model that was moved back in the middle, as it opened" + hand.told() }
}

// Chromium only: its own input channel takes fingers; Playwright gives
// Safari's engine nothing but a tap.
ROW_CHECKS["model fingers"] = async ({ page, context, engine }) => {
  const hand = await modelInHand(page, engine)
  const input = await context.newCDPSession(page)
  // Each finger goes from its first place to its last, in steps.
  const fingers = async (paths) => {
    const middle = await hand.middle()
    const before = await hand.heard("touchend")
    const places = (part) => paths.map(([fromX, fromY, toX, toY], id) => ({ id, x: middle.x + fromX + (toX - fromX) * part, y: middle.y + fromY + (toY - fromY) * part }))
    await input.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: places(0) })
    for (let step = 1; step <= 8; step += 1) await input.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: places(step / 8) })
    await input.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] })
    await hand.untilHeard("touchend", before + 1)
  }
  let before = await hand.start()
  if (before.fail) return before
  await fingers([[0, 0, 60, 0]])
  let why = notTurned(before, await hand.lookFor((seen) => notTurned(before, seen) === null))
  if (why !== null) return { fail: `one finger did not turn the model: ${why}` }
  before = await hand.start()
  if (before.fail) return before
  await fingers([[-40, 0, 50, 40], [40, 0, 130, 40]])
  why = notMoved(before, await hand.lookFor((seen) => notMoved(before, seen, 90, 40) === null), 90, 40)
  if (why !== null) return { fail: `two fingers did not move the model: ${why}` }
  before = await hand.start()
  if (before.fail) return before
  await fingers([[-40, 0, -60, 0], [40, 0, 60, 0]])
  const spread = (seen) => seen.model !== null && seen.model.wide >= 1.2 * before.model.wide && nearTheMiddle(seen.model)
  const nearer = await hand.lookFor(spread)
  if (!spread(nearer)) return { fail: `two fingers spreading did not zoom in: ${standing(nearer.model)}, from ${standing(before.model)}` }
  await input.detach()
  return { ok: "one real finger turns the model, two together move it, and two spreading zoom in" }
}

// GeoGebra: the applet behind figure `index`, read through its own API.
function pointA(index) {
  const box = document.querySelectorAll("figure.pl-geogebra")[index]?.querySelector(".pl-geogebra-applet")
  const api = box && window[box.id.replace(/-box$/, "")]
  if (!api || !api.exists || !api.exists("A")) return null
  return [api.getXcoord("A"), api.getYcoord("A")]
}
function objectCount(index) {
  const box = document.querySelectorAll("figure.pl-geogebra")[index]?.querySelector(".pl-geogebra-applet")
  const api = box && window[box.id.replace(/-box$/, "")]
  try {
    return api.getAllObjectNames().length
  } catch {
    return -1
  }
}
// Whether point A of the file sketch is away from `start` (moved) or back at it.
async function pointAMoved(page, start, ceiling) {
  const deadline = Date.now() + ceiling
  while (Date.now() < deadline) {
    const now = await page.evaluate(pointA, 0).catch(() => null)
    if (now && (Math.abs(now[0] - start[0]) > 0.5 || Math.abs(now[1] - start[1]) > 0.5)) return now
    await pause(150)
  }
  return null
}
async function pointABack(page, start, ceiling) {
  const deadline = Date.now() + ceiling
  while (Date.now() < deadline) {
    const now = await page.evaluate(pointA, 0).catch(() => null)
    if (now && Math.abs(now[0] - start[0]) < 0.01 && Math.abs(now[1] - start[1]) < 0.01) return true
    await pause(150)
  }
  return false
}

async function openSketch(page, index) {
  const figure = page.locator("figure.pl-geogebra").nth(index)
  await figure.locator(".pl-geogebra-open").click({ timeout: 15000 })
  // Open, or the loader's own words that it could not (couldNotLoad), the
  // positive signal that ends the wait early (plan review M2).
  const outcome = await waitInPage(page, (index) => {
    const f = document.querySelectorAll("figure.pl-geogebra")[index]
    if (!f) return null
    if (f.classList.contains("pl-geogebra-loaded") && f.querySelector(".pl-geogebra-applet canvas")) return { open: true }
    const message = f.querySelector(":scope > .pl-geogebra-message")
    if (message && !message.hidden && message.textContent.trim() !== "") return { open: false, said: message.textContent.trim() }
    return null
  }, 90000, index)
  return outcome ?? { open: false, said: "nothing within 90 s" }
}

// Where on the page a point of the sketch's graphics view lies, from the
// view's own coordinate system in the applet's XML.
async function pointOnScreen(page, index, name, dx, dy) {
  return await page.evaluate(({ index, name, dx, dy }) => {
    const figure = document.querySelectorAll("figure.pl-geogebra")[index]
    figure.scrollIntoView({ block: "center", behavior: "instant" })
    const box = figure.querySelector(".pl-geogebra-applet")
    const api = window[box.id.replace(/-box$/, "")]
    if (!api || !api.exists(name)) return { why: "no such point" }
    const system = /<coordSystem ([^>]*)\/>/.exec(api.getXML() || "")
    if (!system) return { why: "no coordinate system in the XML" }
    const read = (key) => Number((new RegExp("\\b" + key + '="([^"]*)"').exec(system[1]) || [])[1])
    let canvas = null
    for (const each of Array.from(box.querySelectorAll("canvas"))) {
      if (canvas === null || each.width * each.height > canvas.width * canvas.height) canvas = each
    }
    if (canvas === null) return { why: "no canvas" }
    const r = canvas.getBoundingClientRect()
    const scale = r.width / canvas.offsetWidth
    const at = (x, y) => [r.left + (read("xZero") + x * read("scale")) * scale, r.top + (read("yZero") - y * read("yscale")) * scale]
    const x = api.getXcoord(name), y = api.getYcoord(name)
    const [fromX, fromY] = at(x, y)
    const [toX, toY] = at(x + dx, y + dy)
    return { fromX, fromY, toX, toY }
  }, { index, name, dx, dy })
}

async function dragPoint(page, index) {
  const point = await pointOnScreen(page, index, "A", 2, 2)
  if (!point || point.why) return point?.why ?? "no answer"
  // Paced like a hand (geogebra_applet.mjs's drag): GeoGebra reads a press
  // that is followed at once by its moves as a tap.
  await page.mouse.move(point.fromX, point.fromY)
  await pause(50)
  await page.mouse.down()
  await pause(50)
  for (let step = 1; step <= 10; step += 1) {
    await page.mouse.move(point.fromX + ((point.toX - point.fromX) * step) / 10, point.fromY + ((point.toY - point.fromY) * step) / 10)
    await pause(30)
  }
  await page.mouse.up()
  await pause(100)
  return null
}

async function pressReset(page, index) {
  const icon = await page.evaluate(({ index, fromRight, fromTop }) => {
    const figure = document.querySelectorAll("figure.pl-geogebra")[index]
    figure.scrollIntoView({ block: "center", behavior: "instant" })
    const box = figure.querySelector(".pl-geogebra-applet")
    let canvas = null
    for (const each of Array.from(box.querySelectorAll("canvas"))) {
      if (canvas === null || each.width * each.height > canvas.width * canvas.height) canvas = each
    }
    if (canvas === null) return { why: "no canvas" }
    const r = canvas.getBoundingClientRect()
    const scale = r.width / canvas.offsetWidth
    const x = r.right - fromRight * scale, y = r.top + fromTop * scale
    return { x, y, onCanvas: document.elementFromPoint(x, y) === canvas }
  }, { index, fromRight: RESET_ICON.fromRight, fromTop: RESET_ICON.fromTop })
  if (!icon || icon.why) return icon?.why ?? "no answer"
  if (!icon.onCanvas) return "the sketch's canvas is not what lies under its reset icon"
  await page.mouse.click(icon.x, icon.y)
  return null
}

const SKETCH_STATE = {}

ROW_CHECKS.geogebra = async ({ page, engine }) => {
  SKETCH_STATE[engine] = { open: false }
  if ((await page.locator("figure.pl-geogebra").count()) < 2) return { fail: "the sketch did not open: the page has fewer than two sketches" }
  const opened = await openSketch(page, 0)
  if (!opened.open) return { fail: `the file sketch did not open on a real press (the page said: ${opened.said})` }
  const start = await waitInPage(page, pointA, 10000, 0)
  if (!start) return { fail: "the file sketch did not open: no point A in it" }
  SKETCH_STATE[engine] = { open: true, start }
  return { ok: `the file sketch opened on a real press, A at (${start.join(", ")})` }
}

ROW_CHECKS["geogebra drag"] = async ({ page, engine }) => {
  const state = SKETCH_STATE[engine]
  if (!state?.open) return { fail: "did not move: the file sketch is not open" }
  // The sabotage that removes a dialog the old way (#755) acts once the
  // sketch is open; wait for it to finish when it is there, so the drag
  // meets the state it made. It says it is due on <html> from the page's
  // first moment (lib/sabotage.py): reading the figure's marker instead
  // let a drag slip in before the sabotage had started and pass (#974).
  // A sabotage that never finishes is said as itself, never as a drag
  // that did not move, so it cannot count as the row seeing it.
  const settled = await waitInPage(page, () => { const said = document.documentElement.dataset.renderedSabotage; return !said || said === "dialog removed" }, 30000)
  if (!settled) return { fail: "the drag could not be tried: the page's dialog sabotage never finished removing its dialog within 30 s" }
  const why = await dragPoint(page, 0)
  if (why) return { fail: `did not move: the drag could not run (${why})` }
  const moved = await pointAMoved(page, state.start, 3000)
  if (!moved) return { fail: `point A did not move under a real drag: it is still at (${state.start.join(", ")})` }
  state.dragged = true
  return { ok: `point A dragged from (${state.start.join(", ")}) to (${moved.map((n) => Math.round(n * 10) / 10).join(", ")})` }
}

ROW_CHECKS["geogebra reset"] = async ({ page, engine }) => {
  const state = SKETCH_STATE[engine]
  if (!state?.open) return { fail: "the file sketch is not open" }
  if (!state.dragged) {
    const why = await dragPoint(page, 0)
    const moved = await pointAMoved(page, state.start, 3000)
    if (why || !moved) return { fail: "the drag before the reset did not move A, so the reset would prove nothing" }
  }
  const why = await pressReset(page, 0)
  if (why) return { fail: `the reset icon could not be pressed: ${why}` }
  const back = await pointABack(page, state.start, 10000)
  if (!back) return { fail: `a real press on the reset icon did not put A back at (${state.start.join(", ")})` }
  return { ok: "a real press on the reset icon put A back where the sketch opened it" }
}

ROW_CHECKS["geogebra keys"] = async ({ page }) => {
  const index = 1
  const figure = page.locator("figure.pl-geogebra").nth(index)
  await page.evaluate(watchTheLines, index)
  await figure.locator(".pl-geogebra-open").click({ timeout: 15000 })
  const loaded = await waitInPage(page, (index) => { const f = document.querySelectorAll("figure.pl-geogebra")[index]; return !!f && f.classList.contains("pl-geogebra-loaded") && !!f.querySelector(".pl-geogebra-applet canvas") }, 90000, index)
  if (!loaded) return { fail: "the 150-line sketch did not open, so no points" }
  if (!(await page.evaluate(readTheLines, index)).watching) return { fail: "the 150-line sketch opened but could not be watched, so a reset could not be told from its own loading" }
  const ran = (index) => document.querySelectorAll("figure.pl-geogebra")[index].dataset.geogebraCommands === "ran"
  const judge = new LinesJudge()
  const focusCanvas = (index) => {
    // The sketch's canvas focused before EVERY Shift+Tab, so each press
    // starts from the same place in GeoGebra's keyboard cycle (focusing it
    // only when the focus had left the sketch reached its reset icon in
    // some WebKit runs and not others, measured 2026-11-13).
    const box = document.querySelectorAll("figure.pl-geogebra")[index].querySelector(".pl-geogebra-applet")
    let canvas = null
    for (const each of Array.from(box.querySelectorAll("canvas"))) {
      if (canvas === null || each.width * each.height > canvas.width * canvas.height) canvas = each
    }
    canvas?.focus()
  }
  let presses = 0
  while (presses < 400 && !(await page.evaluate(ran, index))) {
    // First a Space on the canvas itself, pressed while the canvas is the
    // focused element, since Shift+Tab may take the focus out of it (#1200).
    await page.evaluate(focusCanvas, index)
    await page.keyboard.press("Space")
    await page.evaluate(focusCanvas, index)
    await page.keyboard.press("Shift+Tab")
    await page.keyboard.press("Space")
    presses += 1
    // Counted after every press: a reset that gets in while the lines run
    // empties the construction, which the loader's marker then repairs, so
    // the count at the end cannot see it and this can (implementation review
    // M3, measured: the count fell 85 and 86 times with the hold dropped,
    // never by more than one without). The loader's own finishing load also
    // empties it, and is told apart by the loader's call (lib/sketch_lines.mjs).
    judge.take(await page.evaluate(readTheLines, index))
  }
  if (presses === 0) return { fail: "its lines had run before a key could be pressed, so the keys prove nothing about its points" }
  const finished = await waitInPage(page, ran, 60000, index)
  judge.take(await page.evaluate(readTheLines, index))
  const reset = judge.reset()
  const wrong = []
  if (judge.letThrough() !== null) wrong.push(judge.letThrough())
  if (reset !== null) wrong.push(`a reset got in while its lines ran: with Shift+Tab and Space pressed ${presses} times, ${reset}`)
  if (wrong.length > 0) return { fail: wrong.join("; and ") }
  if (judge.aimed === 0) return { fail: "no Space was pressed on the sketch's canvas while its lines ran, so the keys prove nothing about it" }
  if (!finished) return { fail: "the 150-line sketch's lines did not finish running, so not all its points" }
  const wanted = await page.evaluate((index) => JSON.parse(document.querySelectorAll("figure.pl-geogebra")[index].dataset.geogebra).commands.length, index)
  const built = await page.evaluate(objectCount, index)
  if (built !== wanted) return { fail: `with Shift+Tab and Space pressed ${presses} times while its lines ran, the sketch held ${built} of its ${wanted} points` }
  const why = await pressReset(page, index)
  if (why) return { fail: `its reset icon could not be pressed (${why}), so its points after a reset are unknown` }
  let afterReset = -1
  for (let attempt = 0; attempt < 60 && afterReset !== wanted; attempt += 1) {
    afterReset = await page.evaluate(objectCount, index)
    if (afterReset !== wanted) await pause(200)
  }
  if (afterReset !== wanted) return { fail: `after a press on its reset icon the sketch held ${afterReset} of its ${wanted} points` }
  return { ok: `${presses} presses of Shift+Tab and Space while its lines ran left all ${wanted} points, none of the ${judge.aimed} Spaces pressed on its canvas reached it, and its reset brought back all ${wanted}` }
}

ROW_CHECKS.embeds = async ({ page, record }) => {
  const frames = await page.evaluate(() => Array.from(document.querySelectorAll("article iframe")).map((frame) => frame.src))
  if (frames.length < 3) return { fail: `the Embeds page holds ${frames.length} frames, not the three planted` }
  // Each frame's answer is filed under the address the frame was GIVEN: the
  // first request of a redirect chain, without its #fragment, matched in
  // full, query included (#692 review finding 1: matching on the address
  // before its "?" let the pasted Vimeo player's 200 answer for a
  // short-form player of the same video that never asked for its own).
  // The last response in a chain wins, so a redirect's 3xx is replaced by
  // the document it led to.
  const answered = new Map()
  page.on("response", (response) => {
    let request = response.request()
    if (!request.isNavigationRequest() || request.frame() === page.mainFrame()) return
    while (request.redirectedFrom() !== null) request = request.redirectedFrom()
    answered.set(withoutFragment(request.url()), response.status())
  })
  await untilTheIndexHasArrived(page, record)
  await page.reload({ waitUntil: "load", timeout: 60000 })
  // The players made from the picture form load lazily (#692), so each frame
  // is brought into view in turn; a lazy frame far below the window would
  // otherwise never ask for its document and read as "answered nothing".
  await page.evaluate(async () => {
    for (const frame of Array.from(document.querySelectorAll("article iframe"))) {
      frame.scrollIntoView({ block: "center" })
      await new Promise((resolve) => setTimeout(resolve, 150))
    }
  })
  // Until every frame's document has answered, with a ceiling, never a fixed wait.
  const answeredFor = (src) => answered.has(withoutFragment(src))
  for (let tries = 0; tries < 200 && !frames.every(answeredFor); tries += 1) await pause(150)
  const problems = []
  for (const src of frames) {
    const status = answered.has(withoutFragment(src)) ? answered.get(withoutFragment(src)) : null
    if (status === null) problems.push(`${src} answered nothing`)
    else if (status < 200 || status > 299) problems.push(`${src} answered ${status}`)
  }
  if (problems.length > 0) return { fail: "a frame's document did not answer 2xx: " + problems.join("; ") }
  // Answering 200 is not being shown: a provider that refuses to be framed
  // answers 200 and the engine then blanks the frame (597b review finding 1).
  if (record.frameRefusals.length > 0) {
    const named = []
    for (const one of record.frameRefusals) if (!named.includes(one.url)) named.push(one.url)
    return { fail: `a frame was refused, so students see a blank box: ${named.slice(0, 3).join(", ")} (${record.frameRefusals[0].why})` }
  }
  return { ok: `all ${frames.length} frames' documents answered 2xx, and none was refused` }
}

ROW_CHECKS.pdf = async ({ page, context }) => {
  const href = await page.evaluate(() => { const link = Array.from(document.querySelectorAll("article a")).find((a) => /\.pdf(\?|#|$)/i.test(a.getAttribute("href") ?? "")); return link ? link.href : null })
  if (!href) return { fail: "the handout has no link to a PDF" }
  const answer = await context.request.get(href, { failOnStatusCode: false, timeout: 30000 })
  askedOfTheSite.set(withoutFragment(href), answer.ok())
  const type = answer.headers()["content-type"] ?? ""
  if (answer.status() !== 200) return { fail: `the PDF link answered ${answer.status()}` }
  if (!/application\/pdf/.test(type)) return { fail: `the PDF link answered 200 with ${type || "no type"}, not application/pdf` }
  return { ok: `the PDF link answered 200 ${type}` }
}

// How the words of a document's diagrams stand in their boxes: those more than
// OFF_MIDDLE px nearer one side than the other, or the top than the foot (#1252), and the least contrast
// of a word with its box. A box Mermaid made for its words has them in its
// middle, whatever face they are in. Source, for a page to run.
const OFF_MIDDLE = 2
const DIAGRAM_WORDS = `((doc) => {
  const view = doc.defaultView
  const lightness = (colour) => {
    const parts = colour.match(/[\\d.]+/g).slice(0, 3).map((part) => Number(part) / 255).map((part) => (part <= 0.04045 ? part / 12.92 : ((part + 0.055) / 1.055) ** 2.4))
    return 0.2126 * parts[0] + 0.7152 * parts[1] + 0.0722 * parts[2]
  }
  const offMiddle = []
  let words = 0
  let contrast = Infinity
  for (const node of doc.querySelectorAll(":is(code.mermaid, .plantoir-diagram-for-paper) svg g.node")) {
    const shape = node.querySelector("rect, polygon")
    const label = node.querySelector("foreignObject p")
    if (!shape || !label || shape.getBoundingClientRect().width === 0) continue
    words += 1
    const range = doc.createRange()
    range.selectNodeContents(label)
    const box = shape.getBoundingClientRect()
    const set = range.getBoundingClientRect()
    const off = Math.abs(set.left - box.left - (box.right - set.right))
    if (off > ${OFF_MIDDLE}) offMiddle.push(label.textContent + " by " + Math.round(off) + " px")
    // And from top to bottom: several lines set closer than they were measured
    // stand high. One line's share of that is under OFF_MIDDLE, five lines' is not.
    const lines = label.getBoundingClientRect()
    const high = Math.abs(lines.top - box.top - (box.bottom - lines.bottom))
    if (high > ${OFF_MIDDLE}) offMiddle.push(label.textContent + " by " + Math.round(high) + " px from top to bottom")
    const [one, other] = [lightness(view.getComputedStyle(label).color), lightness(view.getComputedStyle(shape).fill)]
    contrast = Math.min(contrast, (Math.max(one, other) + 0.05) / (Math.min(one, other) + 0.05))
  }
  return { words, offMiddle, contrast: Math.round(contrast * 10) / 10 }
})`

// Stubs the print frame's print() (nothing reaches a printer) and records
// what the print layout made, at the moment it would have printed.
const PRINT_PROBE = `(() => {
  new MutationObserver((changes) => {
    for (const change of changes) {
      for (const node of change.addedNodes) {
        if (node.tagName !== "IFRAME") continue
        const stub = () => {
          try {
            node.contentWindow.print = () => {
              node.contentWindow.dispatchEvent(new Event("beforeprint"))
              const frame = node.contentDocument
              const faces = []
              for (const face of frame.fonts) faces.push(face.family.replace(/["']/g, "") + ":" + face.status)
              window.__plantoirRenderedPrint = {
                pages: frame.querySelectorAll(".pagedjs_page").length,
                diagrams: frame.querySelectorAll(".pagedjs_page code.mermaid svg, .pagedjs_page pre svg").length,
                faces,
                offMiddle: ${DIAGRAM_WORDS}(frame).offMiddle,
              }
              node.contentWindow.dispatchEvent(new Event("afterprint"))
            }
          } catch (error) {
            window.__plantoirRenderedPrint = { error: String(error) }
          }
        }
        stub()
        node.addEventListener("load", stub)
      }
    }
  }).observe(document, { childList: true, subtree: true })
})()`

// The browser's own Print on a printable page (#1252), from a light page and
// from a dark one, which prints the light drawing kept beside the dark one (#1261).
ROW_CHECKS["handout diagram"] = async ({ page }) => {
  const problems = []
  for (const theme of ["light", "dark"]) {
    if ((await page.evaluate(() => document.documentElement.getAttribute("saved-theme"))) !== theme) await page.locator("button.darkmode, .darkmode").first().click({ timeout: 10000 })
    const drawn = await waitInPage(page, (wanted) => document.documentElement.getAttribute("saved-theme") === wanted && document.querySelectorAll("article code.mermaid > svg g.node").length > 0, 30000, theme)
    if (!drawn) return { fail: `no diagram drawn on a ${theme} page` }
    let seen
    try {
      await page.emulateMedia({ media: "print" })
      await page.evaluate(() => window.dispatchEvent(new Event("beforeprint")))
      seen = await page.evaluate(`${DIAGRAM_WORDS}(document)`)
      // What the styles say is not yet what is printed: a browser darkens light
      // words for white paper unless told not to, also those on a dark box.
      seen.asDrawn = await page.evaluate(() => Array.from(document.querySelectorAll(":is(code.mermaid, .plantoir-diagram-for-paper) svg g.node p")).every((word) => getComputedStyle(word).getPropertyValue("print-color-adjust") === "exact"))
    } finally {
      await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
      await page.emulateMedia({ media: null })
    }
    if (seen.words === 0) return { fail: "the diagram has no box with words in it, so the row would prove nothing" }
    if (seen.offMiddle.length > 0) problems.push(`printed from a ${theme} page, a diagram's words are not in the middle of their boxes: ${seen.offMiddle.join(", ")}`)
    if (seen.contrast < 4.5) problems.push(`printed from a ${theme} page, a diagram's words are only ${seen.contrast} to 1 from their box`)
    if (!seen.asDrawn) problems.push(`printed from a ${theme} page, a diagram's light words may be darkened, and lost on a dark box`)
  }
  await page.locator("button.darkmode, .darkmode").first().click({ timeout: 10000 })
  await waitInPage(page, () => document.querySelectorAll("article code.mermaid > svg g.node").length > 0, 30000)
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: "under the browser's own Print, from a light page and a dark one, a diagram's words are in the middle of their boxes and can be read" }
}

// A page's look through a print (#1261, #577). On a computer in dark mode a
// browser says the computer is light while it prints, and dark again afterwards:
// Safari before `afterprint`, Chrome and Edge after it (both measured). The row
// says the same things in the same order, since a headless browser told what look
// the computer has says nothing of its own as it prints.
async function theComputerSays(page, look, media) {
  // Until the page has heard it, so that it answers nothing later on.
  await page.evaluate((wanted) => {
    const dark = matchMedia("(prefers-color-scheme: dark)")
    window.__plantoirRenderedLook = dark.matches === (wanted === "dark") ? true : new Promise((resolve) => dark.addEventListener("change", () => resolve(true), { once: true }))
  }, look)
  await page.emulateMedia({ media, colorScheme: look })
  await page.evaluate(() => window.__plantoirRenderedLook)
}
const LOOK = () => ({ shown: document.documentElement.getAttribute("saved-theme"), kept: localStorage.getItem("theme"), turned: window.__plantoirRenderedTurned })
ROW_CHECKS["print theme"] = async ({ page, record, base }) => {
  const problems = []
  const drawn = () => document.querySelectorAll("article code.mermaid:not([data-diagram-drawing]) > svg g.node").length > 0
  // The colour of a diagram's first box where it is to be seen, and how many
  // drawings of that one diagram are; and the colour of a link of the page.
  const seen = () => {
    const shown = Array.from(document.querySelectorAll("article pre:has(> code.mermaid)")[0].querySelectorAll(":scope > code > svg")).filter((svg) => svg.getBoundingClientRect().width > 0)
    return { drawings: shown.length, box: shown.length === 0 ? "" : getComputedStyle(shown[0].querySelector("g.node rect")).fill, link: getComputedStyle(document.querySelector("footer a, .breadcrumb-container a")).color }
  }
  const light = {}
  const open = async (name, chosen) => {
    await untilTheIndexHasArrived(page, record)
    await page.evaluate((theme) => (theme === null ? localStorage.removeItem("theme") : localStorage.setItem("theme", theme)), chosen)
    await page.goto(pageUrl(base, name), { waitUntil: "load", timeout: 60000 })
    if (!(await waitInPage(page, drawn, 30000))) throw new Error(`no diagram drawn on the ${name} page`)
    await page.evaluate(() => {
      window.__plantoirRenderedTurned = 0
      document.addEventListener("themechange", () => { window.__plantoirRenderedTurned += 1 })
    })
  }
  try {
    await theComputerSays(page, "dark", null)
    for (const name of ["Handout", "Diagrams"]) for (const chosen of ["light", "dark", null]) for (const told of ["before", "after"]) {
      const what = `the ${name} page, ${chosen === null ? "no look chosen" : `${chosen} chosen`}, told the computer is dark again ${told} the print's end`
      await open(name, chosen)
      const was = await page.evaluate(LOOK)
      if (was.shown !== (chosen ?? "dark")) return { fail: `${what}: it opened ${was.shown}, so the row would prove nothing` }
      const onScreen = await page.evaluate(seen)
      if (chosen === "light") light[name] = onScreen
      else if (onScreen.box === light[name].box) return { fail: `${what}: its diagram is drawn light, so the row would prove nothing` }
      if (onScreen.drawings !== 1) problems.push(`${what}: ${onScreen.drawings} drawings of one diagram on the screen`)
      const linkAtOnce = await page.evaluate(() => {
        window.dispatchEvent(new Event("beforeprint"))
        return getComputedStyle(document.querySelector("footer a, .breadcrumb-container a")).color
      })
      await theComputerSays(page, "light", "print")
      const paper = await page.evaluate(LOOK)
      if (paper.shown !== "light") problems.push(`${what}: it prints ${paper.shown}`)
      if (paper.turned > 0) problems.push(`${what}: its diagram is drawn again while it prints`)
      else {
        const words = await page.evaluate(`${DIAGRAM_WORDS}(document)`)
        if (words.words === 0 || words.contrast < 4.5) problems.push(`${what}: a diagram's words are only ${words.contrast} to 1 from their box`)
        const onPaper = await page.evaluate(seen)
        if (onPaper.drawings !== 1) problems.push(`${what}: ${onPaper.drawings} drawings of one diagram on paper`)
        if (onPaper.box !== light[name].box) problems.push(`${what}: its diagram's boxes are ${onPaper.box} on paper, not the light page's ${light[name].box}`)
      }
      if (linkAtOnce !== light[name].link) problems.push(`${what}: a link is still ${linkAtOnce} as it prints, not the light page's ${light[name].link}`)
      if (told === "after") await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
      await theComputerSays(page, "dark", null)
      if (told === "before") await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
      const now = await page.evaluate(LOOK)
      if (now.shown !== was.shown) problems.push(`${what}: it is ${now.shown} after the print`)
      if (now.kept !== was.kept) problems.push(`${what}: ${now.kept} is kept as the visitor's choice after the print`)
    }
    // A diagram first drawn in the middle of a print: drawn light, and drawn again
    // for the dark page afterwards.
    await open("Diagrams", "dark")
    const box = () => getComputedStyle(document.querySelector("article code.mermaid > svg g.node rect")).fill
    const dark = await page.evaluate(box)
    await untilTheIndexHasArrived(page, record)
    let release
    const released = new Promise((resolve) => { release = resolve })
    const held = async (route) => { await released; await route.continue() }
    await page.route("**/static/mermaid/mermaid.min.js", held)
    try {
      await page.goto(pageUrl(base, "Diagrams"), { waitUntil: "commit", timeout: 60000 })
      if (!(await waitInPage(page, () => document.querySelector('script[src*="mermaid.min.js"]') !== null && document.querySelector(".center pre > code.mermaid") !== null, 30000))) return { fail: "the Diagrams page never asked for the diagram engine" }
      await page.evaluate(() => window.dispatchEvent(new Event("beforeprint")))
      release()
      if (!(await waitInPage(page, drawn, 30000))) return { fail: "no diagram drawn in the middle of a print, so the row would prove nothing" }
      if ((await page.evaluate(box)) === dark) problems.push("a diagram first drawn in the middle of a print is drawn dark")
      await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
      await theComputerSays(page, "dark", null)
      const again = (wanted) => { const shape = document.querySelector("article code.mermaid > svg g.node rect"); return shape !== null && getComputedStyle(shape).fill === wanted }
      if (!(await waitInPage(page, again, 10000, dark))) problems.push("a diagram first drawn in the middle of a print stays light on the dark page")
    } finally {
      release()
      await page.unroute("**/static/mermaid/mermaid.min.js", held, { behavior: "wait" })
    }
    // A change of the computer's own look is still followed, also after a print.
    for (const look of ["light", "dark"]) {
      await theComputerSays(page, look, null)
      const followed = await page.evaluate(LOOK)
      if (followed.shown !== look || followed.kept !== look) problems.push(`the computer's own change to ${look} is not followed`)
    }
  } finally {
    // The page as the rows after this one expect it.
    await theComputerSays(page, "light", null)
    await open("Handout", null)
  }
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: "on a dark computer a page prints light without drawing its diagram again, and is afterwards as the visitor left it; the computer's own change is still followed" }
}

// Every kind of diagram, in both looks and on paper (#1261, #1272). What is behind
// a word is a shape of its own, drawn anywhere before it, so pictures are read: the
// drawings, and the drawings again without their words.
const EVERY_DRAWN = () => {
  const diagrams = Array.from(document.querySelectorAll("article code.mermaid"))
  return diagrams.length > 0 && diagrams.every((diagram) => diagram.querySelector(":scope > svg") !== null && !diagram.hasAttribute("data-diagram-drawing"))
}
const DIAGRAM_PICTURE = { fullPage: true, scale: "css", animations: "disabled", timeout: 30000 }
async function wordsOfDiagrams(page) {
  const words = await page.evaluate(() => {
    const found = []
    for (const drawing of document.querySelectorAll("article pre:has(> code.mermaid) > code > svg")) {
      const walker = document.createTreeWalker(drawing, NodeFilter.SHOW_TEXT)
      while (walker.nextNode()) {
        const node = walker.currentNode
        if (node.textContent.trim() === "" || node.parentElement.closest("style, title, desc, defs")) continue
        const range = document.createRange()
        range.selectNodeContents(node)
        const box = range.getBoundingClientRect()
        if (box.width < 1 || box.height < 1) continue
        const all = drawing.getBoundingClientRect()
        const clip = { x: Math.floor(all.left + scrollX), y: Math.floor(all.top + scrollY), width: Math.ceil(all.width) + 1, height: Math.ceil(all.height) + 1 }
        found.push({ kind: drawing.getAttribute("aria-roledescription"), text: node.textContent.trim(), clip, left: box.left + scrollX - clip.x, top: box.top + scrollY - clip.y, right: box.right + scrollX - clip.x, bottom: box.bottom + scrollY - clip.y })
      }
    }
    return found
  })
  const picture = readPng(await page.screenshot(DIAGRAM_PICTURE))
  // Each drawing by itself: the whole page this fine is more than Chrome draws at once.
  const clips = new Map(words.map((one) => [JSON.stringify(one.clip), one.clip]))
  const closely = async () => {
    const seen = new Map()
    for (const [name, clip] of clips) seen.set(name, readPng(await page.screenshot({ ...DIAGRAM_PICTURE, scale: "device", clip })))
    return seen
  }
  const inked = await closely()
  await page.evaluate(() => {
    const away = document.createElement("style")
    away.id = "plantoir-rendered-no-words"
    // The ink alone: a word on an arrow has its patch of colour on the same element.
    away.textContent = "html:not(#a):not(#b) article pre > code svg :is(text, tspan) { fill: transparent !important; stroke: transparent !important } html:not(#a):not(#b) article pre > code svg foreignObject * { color: transparent !important }"
    document.head.append(away)
    // A colour written on the word itself outranks any sheet.
    window.__plantoirRenderedInk = Array.from(document.querySelectorAll('article pre > code svg :is(text, tspan, foreignObject *)[style*="important"]')).map((word) => [word, word.getAttribute("style")])
    for (const [word] of window.__plantoirRenderedInk) for (const ink of ["fill", "color"]) word.style.removeProperty(ink)
  })
  const without = await closely()
  await page.evaluate(() => {
    document.getElementById("plantoir-rendered-no-words").remove()
    for (const [word, style] of window.__plantoirRenderedInk) word.setAttribute("style", style)
  })
  const kinds = new Set(words.map((one) => one.kind)).size
  const apart = (one) => {
    const name = JSON.stringify(one.clip)
    const dots = inked.get(name).width / one.clip.width
    const part = { left: one.left * dots, top: one.top * dots, right: one.right * dots, bottom: one.bottom * dots }
    return inkFromBehind(inked.get(name), without.get(name), part)
  }
  const unread = words.map((one) => ({ ...one, apart: apart(one) })).filter((one) => one.apart < 4.5)
  const said = unread.map((one) => `${one.kind} "${one.text}" ${one.apart.toFixed(1)}`).join(", ")
  return { words: words.length, kinds, unread: unread.length, said, picture }
}

// The page's colours differ from one course to another, and so do a diagram's. In
// this scheme's light look a timeline keeps boxes that its words are barely dark
// enough for (5 to 1), so the row reads the page in it too (#1272).
const HARDEST_SCHEME = JSON.parse(readFileSync(join(HERE, "..", "support", "colour_schemes.json"), "utf-8")).find((scheme) => scheme.id === "coastal-breeze")
const WEAR_THE_SCHEME = (colours) => {
  const worn = document.createElement("style")
  worn.id = "plantoir-rendered-scheme"
  worn.textContent = `:root { ${Object.entries(colours).map(([name, colour]) => `--${name}: ${colour};`).join(" ")} }`
  document.head.append(worn)
}

ROW_CHECKS["diagram words"] = async ({ page }) => {
  const problems = []
  let seen
  try {
    // Turned dark, and light again while the diagrams are being drawn.
    await theComputerSays(page, "light", null)
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "not every diagram is drawn on a light page" }
    await page.evaluate(() => {
      const turnTo = (theme) => {
        document.documentElement.setAttribute("saved-theme", theme)
        document.dispatchEvent(new CustomEvent("themechange", { detail: { theme } }))
      }
      const run = window.mermaid.run
      window.mermaid.run = async (options) => {
        window.mermaid.run = run
        await run.call(window.mermaid, options)
        turnTo("light")
      }
      turnTo("dark")
    })
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "not every diagram is drawn after the look changed twice" }
    const left = await page.evaluate(() => document.querySelectorAll(".plantoir-diagram-for-paper").length)
    if (left > 0) problems.push(`a light page has ${left} diagrams twice, one of them for a dark page's paper`)
    for (const [look, pageIs] of [["light", "a light page"], ["dark", "a dark page"], ["light", `a light page in ${HARDEST_SCHEME.name}`]]) {
      // Put on while the page is still dark: turning it light draws in its colours.
      if (pageIs.endsWith(HARDEST_SCHEME.name)) await page.evaluate(WEAR_THE_SCHEME, HARDEST_SCHEME.colors.lightMode)
      await theComputerSays(page, look, null)
      const turned = await waitInPage(page, (wanted) => document.documentElement.getAttribute("saved-theme") === wanted, 10000, look)
      if (!turned || !(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: `not every diagram is drawn on ${pageIs}` }
      seen = await wordsOfDiagrams(page)
      if (seen.kinds < 18) return { fail: `words in only ${seen.kinds} kinds of diagram on ${pageIs}, so the row would prove nothing` }
      if (seen.unread > 0) problems.push(`on ${pageIs} ${seen.unread} of ${seen.words} words of a diagram cannot be read: ${seen.said}`)
      // A name two drawings share: one takes the other's arrowheads.
      const shared = await page.evaluate(() => {
        const first = new Map()
        const twice = new Set()
        for (const drawing of document.querySelectorAll("article pre:has(> code.mermaid) > code > svg")) {
          for (const named of [drawing, ...drawing.querySelectorAll("[id]")]) {
            if (first.has(named.id) && first.get(named.id) !== drawing) twice.add(named.id)
            first.set(named.id, drawing)
          }
        }
        return [...twice]
      })
      const unnamed = await page.evaluate(() => {
        const wanted = Array.from(document.querySelectorAll("article pre > code > svg[aria-labelledby]"))
        const lost = wanted.filter((drawing) => [drawing.getAttribute("aria-labelledby"), drawing.getAttribute("aria-describedby")].some((name) => name === null || !drawing.contains(document.getElementById(name))))
        return { wanted: wanted.length, lost: lost.length }
      })
      if (unnamed.wanted === 0) return { fail: "no diagram on the page has a title and a description for a screen reader, so the row would prove nothing" }
      if (unnamed.lost > 0) problems.push(`on ${pageIs} a diagram's title or description for a screen reader is lost`)
      if (shared.length > 0) problems.push(`on ${pageIs} two drawings share the name ${shared.slice(0, 3).join(", ")}`)
    }
  } finally {
    // Dark between, or the diagrams keep the scheme's colours for the rows after this one.
    await page.evaluate(() => document.getElementById("plantoir-rendered-scheme")?.remove())
    await theComputerSays(page, "dark", null)
    await waitInPage(page, EVERY_DRAWN, 30000)
    await theComputerSays(page, "light", null)
    await waitInPage(page, EVERY_DRAWN, 30000)
  }
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `on a light page, a dark one and a light one in ${HARDEST_SCHEME.name}, all ${seen.words} words of ${seen.kinds} kinds of diagram can be read` }
}

// The colours each drawing was made with, a dark page's drawings for the paper among
// them; not the last diagram's, which has a theme line of its own in the second round.
const COLOURS_BUT_THE_LAST = () => {
  const last = Array.from(document.querySelectorAll("article pre > code.mermaid")).at(-1).parentElement
  return Array.from(document.querySelectorAll("article pre > code > svg"))
    .filter((drawing) => !last.contains(drawing))
    .map((drawing) => ({ kind: drawing.getAttribute("aria-roledescription"), colours: (drawing.querySelector("style")?.textContent ?? "").replaceAll(drawing.id, "") }))
}
// What a diagram tells apart by colour (#1272): lib/diagram_colours.mjs.
const TOLD_APART_ON_THE_PAGE = { gantt: 4, gitGraph: 3, xychart: 3, timeline: 6, mindmap: 3, journey: 2, pie: 4 }
ROW_CHECKS["diagram colours"] = async ({ page }) => {
  const problems = []
  let judged = 0
  const turnTo = async (look) => {
    await theComputerSays(page, look, null)
    return (await waitInPage(page, (wanted) => document.documentElement.getAttribute("saved-theme") === wanted, 10000, look)) && (await waitInPage(page, EVERY_DRAWN, 30000))
  }
  const ordinary = {}
  try {
    for (const look of ["light", "dark"]) {
      if (!(await turnTo(look))) return { fail: `not every diagram is drawn on a ${look} page` }
      const found = await page.evaluate(COLOURS_TOLD_APART)
      for (const [kind, wanted] of Object.entries(TOLD_APART_ON_THE_PAGE)) {
        const most = Math.max(0, ...found.filter((one) => one.kind === kind).map((one) => one.colours.length))
        if (most < wanted) return { fail: `only ${most} of ${wanted} colours found in a ${kind} on a ${look} page, so the row would prove nothing` }
      }
      const { alike, pairs } = tooAlike(found)
      judged = pairs
      if (alike.length > 0) problems.push(`on a ${look} page ${alike.map((one) => one.said).join(", ")}`)
      ordinary[look] = await page.evaluate(COLOURS_BUT_THE_LAST)
      if (ordinary[look].length < 18 || ordinary[look].some((one) => one.colours === "")) return { fail: `the colours of only ${ordinary[look].length} drawings found on a ${look} page, so the row would prove nothing` }
    }
    // A theme line a teacher pasted with the last diagram is that diagram's alone.
    await page.evaluate(() => {
      const run = window.mermaid.run
      window.__plantoirRenderedRun = run
      window.__plantoirRenderedThemed = 0
      window.mermaid.run = (options) => {
        const last = Array.from(document.querySelectorAll("article pre > code.mermaid")).at(-1)
        if (Array.from(options.nodes).includes(last)) {
          last.textContent = `%%{init: {"theme": "forest"}}%%\n${last.textContent}`
          window.__plantoirRenderedThemed += 1
        }
        return run.call(window.mermaid, options)
      }
    })
    for (const look of ["light", "dark", "light"]) {
      if (!(await turnTo(look))) return { fail: `not every diagram is drawn on a ${look} page whose last one has a theme line` }
      const now = await page.evaluate(COLOURS_BUT_THE_LAST)
      const other = ordinary[look].filter((one, index) => one.colours !== now[index]?.colours).map((one) => one.kind)
      if (now.length !== ordinary[look].length || other.length > 0) problems.push(`on a ${look} page the last diagram's theme line changes ${other.length} of ${ordinary[look].length} other drawings: ${[...new Set(other)].join(", ")}`)
    }
    if ((await page.evaluate(() => window.__plantoirRenderedThemed)) < 4) return { fail: "the last diagram was not drawn with its theme line, so the row would prove nothing" }
  } finally {
    await page.evaluate(() => {
      if (window.__plantoirRenderedRun) window.mermaid.run = window.__plantoirRenderedRun
    })
    // Drawn once more without the theme line, for the rows after this one.
    await turnTo("dark")
    await theComputerSays(page, "light", null)
    await waitInPage(page, EVERY_DRAWN, 30000)
  }
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `on a light page and a dark one, all ${judged} pairs of colours that ${Object.keys(TOLD_APART_ON_THE_PAGE).length} kinds of diagram tell things apart by can be told apart, and a theme line in one diagram changes no other` }
}

// Two pages drawing at once (#1261): a visitor follows a link before the diagram
// engine has come, or while a page's diagrams are being drawn. Mermaid has one
// setting of its colours for the whole visit.
ROW_CHECKS["diagrams by link"] = async ({ page, record, base }) => {
  const COLOURS = () => Array.from(document.querySelectorAll("article pre > .plantoir-diagram-for-paper > svg")).map((drawing) => (drawing.querySelector("style")?.textContent ?? "").replaceAll(drawing.id, ""))
  const engine = /static\/mermaid\/mermaid\.min\.js/
  let letGo
  const held = new Promise((resolve) => { letGo = resolve })
  const hold = async (route) => {
    await held
    await route.continue()
  }
  try {
    await untilTheIndexHasArrived(page, record)
    await theComputerSays(page, "dark", null)
    await page.goto(pageUrl(base, "Every Diagram"), { waitUntil: "load", timeout: 60000 })
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "not every diagram is drawn on a dark page" }
    const wanted = await page.evaluate(COLOURS)
    if (wanted.length < 18) return { fail: `only ${wanted.length} light drawings for the paper on a dark page, so the row would prove nothing` }
    await untilTheIndexHasArrived(page, record)
    await page.route(engine, hold)
    await page.goto(pageUrl(base, "Diagrams"), { waitUntil: "domcontentloaded", timeout: 60000 })
    if (!(await waitInPage(page, () => document.querySelector('script[src*="mermaid.min.js"]') !== null, 30000))) return { fail: "the Diagrams page never asked for the diagram engine" }
    await untilTheIndexHasArrived(page, record)
    await page.evaluate(() => { window.__plantoirRenderedByLink = true })
    await pressALinkTo(page, pageUrl(base, "Every Diagram"))
    if (!(await waitInPage(page, () => document.querySelectorAll("article code.mermaid").length > 18, 30000))) return { fail: "the link did not reach the Every Diagram page" }
    if (!(await page.evaluate(() => window.__plantoirRenderedByLink === true && window.mermaid === undefined))) return { fail: "a new document, or the engine is here already, so the row would prove nothing" }
    letGo()
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "not every diagram is drawn on a page reached by a link" }
    const seen = await page.evaluate(COLOURS)
    const other = wanted.filter((colours, index) => colours !== seen[index]).length
    if (other > 0) return { fail: `${other} of ${wanted.length} diagrams on a page reached by a link are not light for the paper` }
    // And while the first page's are being drawn: its first drawing is held until
    // the next page has asked for its own.
    await untilTheIndexHasArrived(page, record)
    await page.goto(pageUrl(base, "Diagrams"), { waitUntil: "load", timeout: 60000 })
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "no diagram drawn on the Diagrams page" }
    await untilTheIndexHasArrived(page, record)
    await page.evaluate(() => {
      const run = window.mermaid.run.bind(window.mermaid)
      let held = new Promise((resolve) => {
        new MutationObserver((_, watching) => {
          if (document.querySelectorAll("article code.mermaid[data-diagram-drawing]").length < 18) return
          watching.disconnect()
          window.__plantoirRenderedBoth = true
          resolve()
        }).observe(document, { subtree: true, childList: true, attributes: true })
      })
      window.mermaid.run = async (options) => {
        const waited = held
        held = null
        await waited
        return run(options)
      }
      void window.plantoirDrawDiagrams(Array.from(document.querySelectorAll("article code.mermaid")))
    })
    await pressALinkTo(page, pageUrl(base, "Every Diagram"))
    const both = await waitInPage(page, () => window.__plantoirRenderedBoth === true, 30000)
    if (!both) return { fail: "the next page never asked for its diagrams while the first page's were being drawn" }
    if (!(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: "not every diagram is drawn on a page reached while another page's were being drawn" }
    const late = await page.evaluate(COLOURS)
    const mixed = wanted.filter((colours, index) => colours !== late[index]).length
    if (mixed > 0) return { fail: `${mixed} of ${wanted.length} diagrams on a page reached while another page's were being drawn are not light for the paper` }
    return { ok: `by a link followed before the diagram engine is here, and while the first page's are being drawn, all ${wanted.length} diagrams of a dark page have their light drawing for the paper` }
  } finally {
    letGo()
    await page.unroute(engine, hold, { behavior: "wait" })
    await theComputerSays(page, "light", null)
    await untilTheIndexHasArrived(page, record)
    await page.goto(pageUrl(base, "Every Diagram"), { waitUntil: "load", timeout: 60000 })
    await waitInPage(page, EVERY_DRAWN, 30000)
  }
}

ROW_CHECKS["diagrams on paper"] = async ({ page }) => {
  const problems = []
  const papers = []
  let seen
  try {
    for (const look of ["light", "dark"]) {
      await theComputerSays(page, look, null)
      const turned = await waitInPage(page, (wanted) => document.documentElement.getAttribute("saved-theme") === wanted, 10000, look)
      if (!turned || !(await waitInPage(page, EVERY_DRAWN, 30000))) return { fail: `not every diagram is drawn on a ${look} page` }
      await page.evaluate(() => window.dispatchEvent(new Event("beforeprint")))
      await theComputerSays(page, "light", "print")
      seen = await wordsOfDiagrams(page)
      papers.push(seen.picture)
      if (seen.kinds < 18) problems.push(`words in only ${seen.kinds} kinds of diagram on paper from a ${look} page`)
      if (seen.unread > 0) problems.push(`on paper from a ${look} page ${seen.unread} of ${seen.words} words of a diagram cannot be read: ${seen.said}`)
      const corner = Array.from(seen.picture.pixels.slice(0, 3)).join(", ")
      if (corner !== "255, 255, 255") problems.push(`the paper from a ${look} page is ${corner}, not white`)
      await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
      await theComputerSays(page, look, null)
    }
  } finally {
    await page.evaluate(() => window.dispatchEvent(new Event("afterprint")))
    await theComputerSays(page, "light", null)
    await waitInPage(page, EVERY_DRAWN, 30000)
  }
  const [light, dark] = papers
  if (light.width !== dark.width || light.height !== dark.height) problems.push(`the paper from a dark page is ${dark.width} by ${dark.height}, from a light one ${light.width} by ${light.height}`)
  else {
    // WebKit sets a hairline a part of a dot aside now and then: 24 dots at most, and
    // one word is more than 200.
    let other = 0
    for (let at = 0; at < light.pixels.length; at += light.channels) if ([0, 1, 2].some((part) => Math.abs(light.pixels[at + part] - dark.pixels[at + part]) > 48)) other += 1
    if (other > 100) problems.push(`the paper from a dark page is not the light page's: ${other} dots are another colour`)
  }
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `from a dark page the same white paper as from a light one, and all ${seen.words} words of ${seen.kinds} kinds of diagram can be read on it` }
}

// What a printable page is set in on paper, by the browser's own Print (#577).
// A headless browser waits for a face before it prints, and a window does not,
// so the row judges what the window met, not the print itself: with nothing
// printed yet, every face is there and stays there as the print styles come on;
// and with the faces' files held back, as on a slow network, every word still
// has ink, and the screen waits for none of them. The print from a window was
// looked at by hand, in Edge.
const PAPER_FACES = ["Plantoir LM Roman normal normal", "Plantoir LM Roman bold normal", "Plantoir LM Roman normal italic", "Plantoir LM Roman bold italic", "Plantoir LM Sans bold normal", "Plantoir LM Mono normal normal"]
const PAPER_FACES_THERE = () => Array.from(document.fonts).filter((face) => face.status === "loaded").map((face) => `${face.family.replaceAll('"', "")} ${{ 400: "normal", 700: "bold" }[face.weight] ?? face.weight} ${face.style}`).filter((name) => name.startsWith("Plantoir LM "))
// On a slow line a face asked for earlier holds the screen's own files back:
// those asked for before the page's `load` had begun, or, by a link inside the
// site, where no page loads again, before the diagram engine was here.
const FACES_ASKED_EARLY = (byLink) => {
  const files = performance.getEntriesByType("resource")
  const engine = files.find((file) => file.name.includes("/static/mermaid/mermaid.min.js"))
  const from = byLink ? engine?.responseEnd : performance.getEntriesByType("navigation")[0].loadEventStart
  if (!from) return null
  return files.filter((file) => file.name.includes("/static/pagedjs/fonts/") && file.startTime < from).map((file) => file.name.split("/").pop())
}
async function theFacesCome(page) {
  for (let tries = 0; tries < 100 && (await page.evaluate(PAPER_FACES_THERE)).length < PAPER_FACES.length; tries += 1) await pause(150)
  const there = await page.evaluate(PAPER_FACES_THERE)
  return PAPER_FACES.filter((face) => !there.includes(face))
}
ROW_CHECKS["handout words"] = async ({ page, record }) => {
  await untilTheIndexHasArrived(page, record)
  return handoutWords(page, record, () => page.reload({ waitUntil: "load", timeout: 60000 }), false)
}

// From `from`, opened by its address, to the Handout page by a link: the site's
// own page change, in one document.
async function handoutByLink(page, record, base, from) {
  await untilTheIndexHasArrived(page, record)
  await page.goto(pageUrl(base, from), { waitUntil: "load", timeout: 60000 })
  if (from === "Diagrams" && !(await waitInPage(page, () => window.mermaid !== undefined, 30000))) throw new Error("the Diagrams page did not load the diagram engine, so the row would prove nothing")
  if (from !== "Diagrams" && (await page.evaluate(() => document.querySelector('script[src*="mermaid.min.js"]') !== null))) throw new Error(`the ${from} page has the diagram engine, so the row would prove nothing`)
  await untilTheIndexHasArrived(page, record)
  await page.evaluate(() => { window.__plantoirRenderedByLink = true })
  await pressALinkTo(page, pageUrl(base, "Handout"))
  if (!(await waitInPage(page, () => document.querySelector(".plantoir-print-menu-box") !== null && document.documentElement.classList.contains("plantoir-printable"), 30000))) throw new Error("the link did not reach the Handout page")
  if (!(await page.evaluate(() => window.__plantoirRenderedByLink === true))) throw new Error("the link opened a new document, so the row would prove nothing")
}

ROW_CHECKS["handout words by link"] = async ({ page, record, base }) => {
  try {
    return await handoutWordsByLink(page, record, base)
  } finally {
    // The page as the rows after this one expect it: opened by its address.
    await untilTheIndexHasArrived(page, record)
    await page.goto(pageUrl(base, "Handout"), { waitUntil: "load", timeout: 60000 })
  }
}

async function handoutWordsByLink(page, record, base) {
  const result = await handoutWords(page, record, () => handoutByLink(page, record, base, "Wrapped Text"), true)
  if (result.fail) return result
  // The engine is here already, or the page has no diagram: nothing to wait for.
  await handoutByLink(page, record, base, "Diagrams")
  let missing = await theFacesCome(page)
  if (missing.length > 0) return { fail: `by a link from a page with a diagram, a face the paper needs never came: ${missing.join(", ")}` }
  const noDiagram = async (route) => {
    const answer = await route.fetch()
    await route.fulfill({ response: answer, body: (await answer.text()).replaceAll(/<code class="[^"]*mermaid[^"]*"/g, "<code") })
  }
  const handout = (url) => isThePage(url, pageUrl(base, "Handout"))
  await page.route(handout, noDiagram)
  try {
    await handoutByLink(page, record, base, "Wrapped Text")
    if (await page.evaluate(() => document.querySelector('code.mermaid, script[src*="mermaid.min.js"]') !== null)) return { fail: "the handout still has its diagram, so the row would prove nothing" }
    missing = await theFacesCome(page)
  } finally {
    await page.unroute(handout, noDiagram, { behavior: "wait" })
  }
  if (missing.length > 0) return { fail: `by a link to a handout with no diagram, a face the paper needs never came: ${missing.join(", ")}` }
  return { ok: `by a link inside the site, ${result.ok}; and they come with the diagram engine here already, and with no diagram` }
}

async function handoutWords(page, record, open, byLink) {
  const drawn = () => document.querySelectorAll("article code.mermaid > svg g.node").length > 0
  await open()
  const problems = []
  if (byLink && !(await waitInPage(page, drawn, 30000))) return { fail: "no diagram drawn on the page" }
  await theFacesCome(page)
  const early = await page.evaluate(FACES_ASKED_EARLY, byLink)
  if (early === null) return { fail: "no time to compare the faces with, so the row would prove nothing" }
  if (early.length > 0) problems.push(`the paper's faces are asked for before ${byLink ? "the diagram engine is here" : "the page has loaded"}: ${early.join(", ")}`)
  try {
    await page.emulateMedia({ media: "print" })
    // Read at once: a window prints what is there as the styles change.
    const there = await page.evaluate(PAPER_FACES_THERE)
    const missing = PAPER_FACES.filter((face) => !there.includes(face))
    if (missing.length > 0) problems.push(`as a print begins, a face the paper needs is not there: ${missing.join(", ")}`)
  } finally {
    await page.emulateMedia({ media: null })
  }

  let release
  const released = new Promise((resolve) => { release = resolve })
  // Each file's first asking, above, went through the context's own router.
  const answers = []
  let asked = 0
  const held = async (route) => {
    asked += 1
    await released
    answers.push(route.request().response().catch(() => null))
    await route.continue()
  }
  const faceFiles = "**/static/pagedjs/fonts/*"
  const fontsReady = process.env.PW_TEST_SCREENSHOT_NO_FONTS_READY
  let words
  let picture
  let faces
  await untilTheIndexHasArrived(page, record)
  const waits = { fail: "the screen waits for the paper's faces: with them held back, no diagram was drawn" }
  await page.route(faceFiles, held)
  try {
    await open()
    if (!(await waitInPage(page, drawn, 30000))) return waits
    // The files are asked for once the page has loaded. Now that they are on
    // their way, the screen must still draw: the dark-mode button, there and back.
    for (let tries = 0; tries < 40 && asked === 0; tries += 1) await pause(100)
    for (let press = 0; press < 2; press += 1) {
      const was = await page.evaluate(() => {
        for (const old of document.querySelectorAll("article code.mermaid > svg")) old.setAttribute("data-drawn-before", "")
        return document.documentElement.getAttribute("saved-theme")
      })
      await page.locator("button.darkmode, .darkmode").first().click({ timeout: 10000 })
      const again = (theme) => document.documentElement.getAttribute("saved-theme") !== theme && document.querySelector("article code.mermaid > svg:not([data-drawn-before]) g.node") !== null
      if (!(await waitInPage(page, again, 15000, was))) return waits
    }
    await page.emulateMedia({ media: "print" })
    words = await page.evaluate(() => {
      const found = []
      const walker = document.createTreeWalker(document.querySelector(".center"), NodeFilter.SHOW_TEXT)
      while (walker.nextNode()) {
        const node = walker.currentNode
        const within = node.parentElement
        const text = node.textContent.trim()
        // Said to a screen reader only: KaTeX's MathML.
        if (text === "" || within.closest("style, script, .katex-mathml")) continue
        const range = document.createRange()
        range.selectNodeContents(node)
        const box = range.getBoundingClientRect()
        if (box.width < 1 || box.height < 1) continue
        found.push({ text, left: box.left + scrollX, top: box.top + scrollY, right: box.right + scrollX, bottom: box.bottom + scrollY })
      }
      return found
    })
    // Playwright itself waits for every face before it takes a picture. A link's
    // colour fades from the screen's to the paper's: `disabled` is its end.
    process.env.PW_TEST_SCREENSHOT_NO_FONTS_READY = "1"
    picture = readPng(await page.screenshot({ fullPage: true, scale: "css", animations: "disabled", timeout: 30000 }))
    faces = await page.evaluate(PAPER_FACES_THERE)
  } finally {
    if (fontsReady === undefined) delete process.env.PW_TEST_SCREENSHOT_NO_FONTS_READY
    else process.env.PW_TEST_SCREENSHOT_NO_FONTS_READY = fontsReady
    await page.emulateMedia({ media: null })
    release()
    await page.waitForLoadState("load", { timeout: 30000 })
    await page.unroute(faceFiles, held, { behavior: "wait" })
    await Promise.all(answers)
  }
  if (faces.length > 0) return { fail: "a face arrived though its file was held back, so the row would prove nothing" }
  if (words.length === 0) return { fail: "no words on the paper, so the row would prove nothing" }
  const blank = words.filter((one) => !hasInk(picture, one)).map((one) => `"${one.text.slice(0, 40)}"`)
  if (blank.length > 0) problems.push(`while the paper's faces are on their way, ${blank.length} of ${words.length} pieces of text print blank: ${blank.slice(0, 5).join(", ")}`)
  if (problems.length > 0) return { fail: problems.join("; ") }
  return { ok: `the paper's ${PAPER_FACES.length} faces are there as a print begins, and all ${words.length} pieces of text have ink before they come` }
}

ROW_CHECKS.print = async ({ page }) => {
  // On screen, before anything is printed, every answer is folded away
  // (fixes review F5: an answer left open passed every row).
  const answers = await page.evaluate(() => {
    const open = []
    let count = 0
    for (const callout of document.querySelectorAll("article blockquote.callout")) {
      if (!/^(success|solution|answer)$/i.test(callout.dataset.callout ?? "")) continue
      count += 1
      const content = callout.querySelector(".callout-content")
      // Quartz folds a callout by capping the callout's own height (its
      // overflow hidden), so the content keeps its size below the cap: what
      // is shown is the part of the content inside the callout's box.
      let shown = false
      if (content !== null && getComputedStyle(content).display !== "none" && getComputedStyle(content).visibility !== "hidden") {
        const box = callout.getBoundingClientRect()
        const inside = content.getBoundingClientRect()
        shown = Math.min(box.bottom, inside.bottom) - Math.max(box.top, inside.top) > 1
      }
      if (!callout.classList.contains("is-collapsed") || shown) open.push((callout.querySelector(".callout-title")?.textContent ?? "").trim())
    }
    return { count, open }
  })
  if (answers.count === 0) return { fail: "the handout has no answer to fold" }
  if (answers.open.length > 0) return { fail: `an answer is not folded on screen: ${answers.open.join(", ")}` }
  const button = page.locator(".plantoir-print-button")
  try {
    await button.waitFor({ state: "visible", timeout: 10000 })
  } catch {
    return { fail: "the handout has no Print button" }
  }
  await button.click({ timeout: 10000 })
  await page.locator('.plantoir-print-menu button[data-mode="questionsOnly"]').click({ timeout: 10000 })
  const printed = await waitInPage(page, () => window.__plantoirRenderedPrint ?? null, 60000)
  if (!printed) {
    const status = await page.locator(".plantoir-print-status").textContent().catch(() => "")
    return { fail: `the print layout never reached print() (the page says "${(status ?? "").trim()}")` }
  }
  if (printed.error) return { fail: `the print layout could not be read: ${printed.error}` }
  if (printed.pages < 1) return { fail: "the print layout laid out no page: Print fell back to the browser's own layout" }
  if (printed.diagrams < 1) return { fail: `the print layout laid out ${printed.pages} page(s) without the diagram drawn on them` }
  if (printed.offMiddle.length > 0) return { fail: `in the handout a diagram's words are not in the middle of their boxes: ${printed.offMiddle.join(", ")}` }
  const latin = printed.faces.filter((face) => /LM Roman|Latin Modern/i.test(face))
  if (!latin.some((face) => face.endsWith(":loaded"))) return { fail: `the print layout's Latin Modern face is not loaded (${latin.join(", ") || "none declared"})` }
  return { ok: `the print layout laid out ${printed.pages} page(s) with the diagram drawn, ${latin.filter((face) => face.endsWith(":loaded")).length} Latin Modern face(s) loaded` }
}

// Records every write to the clipboard and how it ended (#597 review L1:
// WebKit refuses readText, and has no clipboard permission to grant).
const CLIPBOARD_SPY = `(() => {
  window.__plantoirCopies = []
  const install = () => {
    if (!navigator.clipboard || navigator.clipboard.__plantoirSpied) return
    const real = navigator.clipboard.writeText.bind(navigator.clipboard)
    navigator.clipboard.writeText = (text) => {
      const entry = { text, state: "pending" }
      window.__plantoirCopies.push(entry)
      const answer = real(text)
      answer.then(() => { entry.state = "resolved" }, (error) => { entry.state = "rejected: " + error })
      return answer
    }
    navigator.clipboard.__plantoirSpied = true
  }
  install()
  document.addEventListener("DOMContentLoaded", install)
})()`

ROW_CHECKS.copy = async ({ page }) => {
  const pre = page.locator("article pre").filter({ has: page.locator(":scope > .clipboard-button") }).first()
  if ((await pre.count()) === 0) return { fail: "the text block has no copy button" }
  await pre.scrollIntoViewIfNeeded()
  const area = await pre.boundingBox()
  await page.mouse.move(area.x + area.width / 2, area.y + 8)
  const shown = await waitInPage(page, () => { const button = document.querySelector("article pre > .clipboard-button"); return button && getComputedStyle(button).opacity === "1" ? true : null }, 5000)
  if (!shown) return { fail: "the copy button did not show when the pointer came over the block" }
  const aim = await page.evaluate(() => {
    const button = document.querySelector("article pre > .clipboard-button")
    const box = button.getBoundingClientRect()
    const x = box.left + box.width / 2, y = box.top + box.height / 2
    const hit = document.elementFromPoint(x, y)
    const expected = Array.from(button.parentElement.querySelectorAll("code [data-line]")).map((line) => line.textContent).join("\n")
    return { x, y, inside: button === hit || button.contains(hit), hit: hit ? hit.tagName + "." + hit.className : null, expected }
  })
  await page.mouse.click(aim.x, aim.y)
  const copied = await waitInPage(page, () => { const copies = window.__plantoirCopies ?? []; const last = copies[copies.length - 1]; return last && last.state !== "pending" ? last : null }, 5000)
  if (!aim.inside) return { fail: `the copy button is not what a pointer at its centre hits (${aim.hit})${copied ? "" : ", and the press copied nothing"}` }
  if (!copied) return { fail: "the copy button, pressed, wrote nothing to the clipboard" }
  if (copied.state !== "resolved") return { fail: `the copy button's write did not succeed: ${copied.state}` }
  const normalise = (text) => text.replace(/\n+$/, "")
  if (aim.expected && normalise(copied.text) !== normalise(aim.expected)) return { fail: `the copy button wrote something other than the block (${copied.text.length} characters, the block has ${aim.expected.length})` }
  return { ok: `the copy button, pressed at its centre, wrote the block's ${copied.text.length} characters` }
}

// Opened with #test-of-success (PAGE_HASH). In Chromium the scroll anchoring
// Safari has never had is switched off from the first paint (NO_ANCHORING).
ROW_CHECKS["heading anchor"] = async ({ page }) => {
  let last = -1
  let steady = 0
  let settled = false
  for (let tries = 0; tries < 120 && !settled; tries += 1) {
    await pause(250)
    const state = await page.evaluate(async () => { await document.fonts.ready; return { live: document.querySelectorAll(".plantoir-runner-live").length, height: document.documentElement.scrollHeight } }).catch(() => null)
    if (state === null || state.live < 8) continue
    steady = state.height === last ? steady + 1 : 0
    last = state.height
    if (steady >= 4) settled = true
  }
  if (!settled) return { fail: "the page never settled (its eight editors and its height), so the heading was not in the top third" }
  const before = await page.evaluate(() => { const h = document.getElementById("test-of-success"); return h ? Math.round(h.getBoundingClientRect().top) : null })
  if (before === null) return { fail: "the page has no #test-of-success heading" }
  // What a slow network does: something above the heading takes its size
  // after the page was shown. On this Mac every piece arrives first, so the
  // page never moves by itself and the row would pass with the landing gone.
  await page.evaluate(() => {
    // First the window is moved by a script, as the sidebar's own scroll to
    // its current entry moves it (#604's measurement); a script's scroll
    // also ends WebKit's own keeping of a fragment in view, which otherwise
    // hides a missing landing on this Mac (measured 2026-11-13).
    window.scrollBy({ top: 400, behavior: "instant" })
    const first = document.querySelector("article .plantoir-runner")
    let top = first
    while (top && top.parentElement && top.parentElement.tagName !== "ARTICLE") top = top.parentElement
    const late = document.createElement("div")
    late.dataset.renderedCheckLate = ""
    late.style.height = "1500px"
    ;(top ?? document.querySelector("article").firstElementChild).before(late)
  })
  let landed = null
  let still = 0
  for (let tries = 0; tries < 40 && still < 4; tries += 1) {
    await pause(150)
    const now = await page.evaluate(() => ({ top: Math.round(document.getElementById("test-of-success").getBoundingClientRect().top), window: innerHeight }))
    still = landed && landed.top === now.top ? still + 1 : 0
    landed = now
  }
  if (landed.top < 0 || landed.top > landed.window / 3) return { fail: `the heading is not in the top third of the window once the page settled: ${landed.top} px from the top of a ${landed.window} px window` }
  return { ok: `the heading is ${landed.top} px from the window's top once the eight editors were mounted and 1,500 px arrived above it (${before} px before)` }
}

// -------------------- the rows every page carries --------------------

const QUIET_MS = 1000
const AFTER_LOAD_MS = 5000
const QUIET_CEILING_MS = 8000

// Scrolls the page to its end a window at a time, then waits until nothing
// has been asked for QUIET_MS and at least AFTER_LOAD_MS have passed since
// the page loaded, at most QUIET_CEILING_MS after the scroll began. Answers
// how long it held, in ms. What a page asks for later than that is not
// seen, and the row says so.
async function quietPage(page, record, fullQuiet = true) {
  const began = Date.now()
  try {
    await page.evaluate(async () => {
      const step = Math.max(200, innerHeight - 100)
      for (let y = 0; y < document.documentElement.scrollHeight; y += step) {
        window.scrollTo({ top: y, behavior: "instant" })
        await new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 50)))
      }
      window.scrollTo({ top: document.documentElement.scrollHeight, behavior: "instant" })
    })
  } catch {
    // a page that went away: nothing more to ask for on it
  }
  while (Date.now() - began < QUIET_CEILING_MS) {
    const sinceLast = Date.now() - (record.lastRequestAt ?? 0)
    // A sabotage aimed at another row holds only until quiet: the 5 s after
    // load is what the own-host and clean-page rows need (and their own
    // sabotages, and every plain run, keep it), and it cost about a minute
    // over the forty sabotages (measured 2026-11-13).
    const loadedLongEnough = !fullQuiet || Date.now() - (record.loadedAt ?? began) >= AFTER_LOAD_MS
    if (loadedLongEnough && sinceLast >= QUIET_MS) break
    await pause(100)
  }
  return Date.now() - began
}

const FONTS_LIMIT_MS = 30000

async function judgeFonts(page) {
  const { answer: outcome, ranOut } = await withinLimit(page.evaluate(async (deviceFamilies) => {
    const device = new Set(deviceFamilies)
    const style = getComputedStyle(document.documentElement)
    const chosen = []
    for (const variable of ["--headerFont", "--bodyFont", "--codeFont"]) {
      const stack = style.getPropertyValue(variable)
      for (const raw of stack.split(",")) {
        const family = raw.trim().replace(/^["']|["']$/g, "")
        if (family === "") continue
        if (!device.has(family.toLowerCase()) && !chosen.includes(family)) chosen.push(family)
        break
      }
    }
    const judged = []
    for (const family of chosen) {
      try {
        await document.fonts.load(`1em "${family}"`)
      } catch {
        // judged by the faces' own status below
      }
      const states = []
      for (const face of document.fonts) {
        if (face.family.replace(/["']/g, "") === family) states.push(face.status)
      }
      judged.push({ family, loaded: states.filter((one) => one === "loaded").length, declared: states.length })
    }
    return judged
  }, Array.from(DEVICE_FAMILIES)), FONTS_LIMIT_MS)
  if (ranOut) return { fail: `the page's fonts did not answer in ${FONTS_LIMIT_MS / 1000} s` }
  const missing = outcome.filter((one) => one.loaded === 0)
  if (missing.length > 0) return { fail: missing.map((one) => `no face of ${one.family} loaded (${one.declared} declared)`).join("; ") }
  return { ok: outcome.length === 0 ? "the theme uses the device's own fonts only" : outcome.map((one) => `${one.family}: ${one.loaded} of ${one.declared} faces loaded`).join("; ") }
}

function expectedLine(text) {
  for (const entry of ROWS.expectedConsole) {
    if (entry.hosts.includes(options.host) && new RegExp(entry.pattern).test(text)) return true
  }
  return false
}

// The refusals the site's policy makes on purpose, on hosts that have one
// (rendered_rows.json -> refusedByDesign, lib/refused_by_design.mjs): every
// document the page was sent, each fetched again as the host serves it to a
// client that is not a browser, read for the entry's loader; the inline
// scripts the page holds now; and, to be printed, every srcdoc frame the
// page holds with the hashes of its inline scripts (the second deployed run
// could not say which script was refused, or where: 597b's second run).
// Answers null on a host with none, so nothing is looked at there.
async function readRefusals(page, record) {
  const entries = byDesignFor(ROWS.refusedByDesign, options.host)
  if (entries.length === 0) return null
  const entry = entries[0]
  const documents = []
  const read = []
  const ownHashes = new Set()
  // The site's own frames' documents first, so the last is still the page's
  // own last document, whose policy judges the scripts it holds now.
  for (const pending of [...record.frameDocuments, ...record.documents]) {
    const received = await pending
    let served = null
    if (received) {
      try {
        const answer = await fetch(received.url, { headers: { "User-Agent": "plantoir-verify-deploy", Accept: "*/*" }, signal: AbortSignal.timeout(20000) })
        if (answer.ok) served = await answer.text()
      } catch {
        served = null
      }
    }
    if (typeof served === "string") for (const text of inlineScriptsIn(served)) ownHashes.add(hashOf(text))
    documents.push(received ? { policy: received.policy, received: received.body, served } : null)
    const carries = loaderIn(entry, received?.body ?? null) ?? loaderIn(entry, served)
    read.push({ url: received?.url ?? null, carriesLoader: carries })
  }
  let inTheDom = []
  try {
    const scripts = await page.evaluate(() => Array.from(document.querySelectorAll("script:not([src])")).map((script) => ({ type: script.getAttribute("type") ?? "", text: script.text })))
    for (const script of scripts) if (runsAsScript(script.type)) inTheDom.push(script.text)
  } catch {
    inTheDom = []
  }
  const frames = []
  for (const frame of page.frames()) {
    if (frame === page.mainFrame() || frame.url() !== entry.frame) continue
    try {
      const element = await frame.frameElement()
      const id = (await element.getAttribute("id")) ?? ""
      const texts = await frame.evaluate(() => Array.from(document.querySelectorAll("script:not([src])")).map((script) => script.text))
      const scripts = []
      for (const text of texts) scripts.push({ hash: hashOf(text), start: text.trim().replace(/\s+/g, " ").slice(0, 40) })
      frames.push({ id, scripts })
    } catch {
      frames.push({ id: "?", scripts: [] })
    }
  }
  return { entries, evidence: { sorted: sortRefusedScripts({ documents, inTheDom }), documents: read, ownHashes: [...ownHashes] }, frames }
}

// What the page's srcdoc frames held and what Chromium named, said in the
// clean-page row's line on a host with a refusedByDesign entry, so a run
// that is red here says which script was refused and where (the second
// deployed run's log could not).
function framesSaid(refusals, messages) {
  if (!refusals) return ""
  const entry = refusals.entries[0]
  const named = new Set()
  const where = new Set()
  for (const message of messages) {
    if (!isRefusalLine(entry, message.text)) continue
    where.add(message.at ?? "no address")
    const hash = namedHash(message.text)
    if (hash) named.add(hash)
  }
  const carried = refusals.evidence.documents.filter((one) => one.carriesLoader === true).length
  const frames = refusals.frames.map((frame) => `#${frame.id || "(no id)"} ${frame.scripts.map((one) => `${one.hash} "${one.start}"`).join(", ") || "no inline script"}`)
  return `; seen: ${carried} of ${refusals.evidence.documents.length} document(s) carried ${entry.name}'s loader`
    + `, refusals said in ${[...where].join(", ") || "nothing"}`
    + (named.size > 0 ? `, naming ${[...named].join(", ")}` : "")
    + `, ${entry.frame} frames now: ${frames.join("; ") || "none"}`
}

function judgeClean(record, refusals = null) {
  const said = []
  // What the site's policy refuses on purpose: set aside message by
  // message, only what lib/refused_by_design.mjs judged certain to be the
  // host's. Counted as messages, not as records (refusalMessages): WebKit
  // records each "Refused to" line twice, and each record is set aside only
  // as often as a message it is a copy of was.
  const { messages, twins } = refusalMessages(record.console, record.refused, record.consoleWhere)
  const judged = refusals ? judgeRefusals(refusals.entries, refusals.evidence, messages) : { setAside: [], entry: null, failures: [] }
  for (const failure of judged.failures) said.push("refused: " + failure)
  const asideConsole = new Set()
  const asideRefused = new Set()
  for (const message of judged.setAside) {
    if (message.console !== undefined) asideConsole.add(message.console)
    if (message.refused !== undefined) asideRefused.add(message.refused)
  }
  for (let index = 0; index < twins.length; index += 1) if (twins[index] >= 0 && asideConsole.has(twins[index])) asideRefused.add(index)
  const refusedByDesign = judged.setAside.length
  // A line in a refusedByDesign wording is judged by that rule alone, never
  // by expectedConsole's looser pattern (whose "netlify" matches the site's
  // own address on every Netlify page): 597b's second run.
  const byDesignWording = (text) => (refusals?.entries ?? []).some((entry) => isRefusalLine(entry, text))
  // One exact line of a simulation's, allowed by name (ruling 288.3); said
  // on an ALLOWED line of its own whatever becomes of the row.
  const byRuling = setAsideByRuling(ROWS.allowedByRuling.consoleLines, { lines: record.console, where: record.consoleWhere, engine: record.engine, siteRoot: record.siteRoot })
  const setAsideNotes = setAsideWords(byRuling)
  const consider = (label, text) => {
    if (!byDesignWording(text) && expectedLine(text)) return
    if (!said.some((one) => one.includes(text.slice(0, 80)))) said.push(label + text.slice(0, 200))
  }
  for (let index = 0; index < record.console.length; index += 1) if (!asideConsole.has(index) && !byRuling.has(index)) consider("console: ", record.console[index])
  for (const text of record.pageErrors) consider("page error: ", text)
  for (let index = 0; index < record.refused.length; index += 1) if (!asideRefused.has(index)) consider("refused: ", record.refused[index])
  for (const text of record.mixed) said.push("mixed content: " + text.slice(0, 200))
  const aside = (record.embedLines > 0 ? `; ${record.embedLines} line(s) from inside a teacher's embeds set aside (the embeds row judges the frames)` : "")
  const seen = framesSaid(refusals, messages)
  if (said.length > 0) return { fail: `${said.length} thing(s) reported: ${said.slice(0, 4).join(" | ")}${aside}${seen}`, setAsideNotes }
  if (refusedByDesign > 0) return { expected: `${refusedByDesign} refusal(s) of ${judged.entry.name} in ${judged.entry.frame}, of the ${judged.allowed} its documents account for, and nothing else${aside}${seen}`, byDesign: judged.entry.name, byDesignLines: refusedByDesign, byDesignSeen: seen, setAsideNotes }
  return { ok: `nothing reported to the console, no page error, nothing refused${aside}`, setAsideNotes }
}

function judgeOwnHost(record, siteHost, pageName) {
  const asked = new Map()
  const asks = []
  const strangers = []
  for (const one of record.offSite) {
    if (one.fromEmbed) continue
    // A shared or service worker is judged by its being started at all: its
    // own requests are out of the router's sight (implementation review M1).
    if (one.kind === "shared worker" || one.kind === "service worker") {
      strangers.push(`started a ${one.kind} (${one.host}${one.path}), whose requests cannot be seen`)
      continue
    }
    if (one.host === siteHost) continue
    const kind = one.kind && one.kind !== "request" ? ` (${one.kind})` : ""
    if (!asked.has(one.host)) asked.set(one.host, one.path + kind)
    asks.push({ host: one.host, path: one.path })
  }
  // A listed host off its pinned pages or paths is a stranger (597b review
  // finding 2), here and on a deployed site alike.
  for (const line of outsidePins(asks, ROWS.thirdPartyHostsToday.pinned, pageName)) {
    if (!strangers.includes(line)) strangers.push(line)
  }
  // On a deployed site the hosts the site still asks today are expected
  // failures, not allowed (lib/expected_failures.mjs; #597's second half).
  const deployed = Boolean(options.base)
  const sorted = sortAsked(asked, ROWS.thirdPartyHostsToday.hosts, deployed)
  for (const one of sorted.strangers) strangers.push(`asked another host for ${one.host}${one.what}`)
  const watched = `; scrolled to its end and watched ${Math.round((record.quiet ?? 0) / 100) / 10} s more until quiet. Not seen: anything asked for after that`
  const expectedText = sorted.expected.map((one) => one.host).sort().join(", ")
  if (strangers.length > 0) return { fail: strangers.slice(0, 4).join("; ") + (expectedText ? `; and the expected ${expectedText}` : ""), asked: Array.from(asked.keys()) }
  if (sorted.expected.length > 0) return { expected: `asked ${expectedText}, each an expected failure (thirdPartyHostsToday)` + watched, hosts: sorted.expected.map((one) => one.host), asked: Array.from(asked.keys()) }
  return { ok: (asked.size === 0 ? "nothing asked of any other host" : `asked only ${Array.from(asked.keys()).sort().join(", ")} (thirdPartyHostsToday)`) + watched, asked: Array.from(asked.keys()) }
}

// -------------------- the cold visit (#625) --------------------

async function coldSample(browser, base) {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } })
  try {
    await context.route("**/*", (route) => (route.request().resourceType() === "media" ? route.abort() : route.continue()))
    const page = await context.newPage()
    await page.goto(pageUrl(base, "Python"), { waitUntil: "commit", timeout: 30000 })
    const painted = await waitInPage(page, () => {
      const paint = performance.getEntriesByType("paint").find((entry) => entry.name === "first-contentful-paint")
      return paint ? { fcp: Math.round(paint.startTime), responseStart: Math.round(performance.getEntriesByType("navigation")[0]?.responseStart ?? 0) } : null
    }, 15000)
    return painted ?? { fcp: null }
  } finally {
    await context.close()
  }
}

// The two routes of #625's sightings, on a deployed site: into the isolated
// Python page from the section's front page (not isolated, so the site's
// router hands the press to a full document navigation into a new
// browsing-context group), and from it into the isolated Swift page. The
// press is real, on a link the check adds at the window's corner, so the
// site's own router takes it the way it takes any link; paint is read from
// the new document's paint entry, or, when the router swaps the page in
// without one, from the moment the target's title is in the article.
async function addALinkTo(page, target) {
  await page.evaluate((href) => {
    const link = document.createElement("a")
    link.href = href
    link.id = "plantoir-rendered-cold-link"
    link.textContent = "the rendered check's link"
    link.style.cssText = "position:fixed;top:4px;left:4px;z-index:2147483647;background:#fff;color:#000;padding:6px;font:16px sans-serif"
    document.body.append(link)
  }, target)
}

async function pressALinkTo(page, target) {
  await addALinkTo(page, target)
  await page.locator("#plantoir-rendered-cold-link").click({ timeout: 10000 })
}

async function routeSample(browser, base, fromUrl, toPage) {
  const context = await browser.newContext({ viewport: { width: 1280, height: 900 } })
  try {
    await context.route("**/*", (route) => (route.request().resourceType() === "media" ? route.abort() : route.continue()))
    const page = await context.newPage()
    await page.goto(fromUrl, { waitUntil: "load", timeout: 30000 })
    const target = pageUrl(base, toPage)
    await addALinkTo(page, target)
    // The document pressed in is marked; a new one is not. (Its
    // performance.timeOrigin cannot tell them apart: WebKit answered two
    // values for one document, measured 2026-11-13, and the old document's
    // paint was then read as the new one's.)
    await page.evaluate(() => { window.__plantoirRenderedColdPressed = true })
    const pressed = Date.now()
    await page.locator("#plantoir-rendered-cold-link").click({ timeout: 10000 })
    const shown = await waitInPage(page, ({ title }) => {
      if (window.__plantoirRenderedColdPressed !== true) {
        const paint = performance.getEntriesByType("paint").find((entry) => entry.name === "first-contentful-paint")
        return paint ? { at: performance.timeOrigin + paint.startTime, how: "a new document", responseStart: Math.round(performance.getEntriesByType("navigation")[0]?.responseStart ?? 0) } : null
      }
      const heading = document.querySelector("article h1, h1.article-title")
      return heading && heading.textContent.trim() === title && /plantoir-rendered-check-597/.test(document.querySelector("article")?.textContent ?? "") ? { at: Date.now(), how: "the router" } : null
    }, 15000, { title: toPage })
    if (!shown) return { fcp: null }
    return { fcp: Math.round(shown.at - pressed), how: shown.how }
  } finally {
    await context.close()
  }
}

// Five samples of one route: fails when two or more take over 3 s to paint
// or the median does; one slow sample earns one counted retry (#597 plan
// review M4: one slow edge must not fail a cut).
async function sampleRoute(take) {
  const samples = []
  let retries = 0
  const slow = (sample) => sample.fcp === null || sample.fcp > 3000
  for (let index = 0; index < 5; index += 1) {
    const sample = await take()
    samples.push(sample)
    // Two slow ones already fail the route: no need to wait for more.
    if (samples.filter(slow).length >= 2) break
  }
  let slowCount = samples.filter(slow).length
  if (slowCount === 1) {
    retries = 1
    const again = await take()
    if (!slow(again)) {
      const at = samples.findIndex(slow)
      samples[at] = { ...again, retried: true }
      slowCount = 0
    }
  }
  const values = samples.map((sample) => (sample.fcp === null ? Infinity : sample.fcp)).sort((a, b) => a - b)
  const median = values[Math.floor(values.length / 2)]
  const shown = samples.map((sample) => (sample.fcp === null ? "never" : `${sample.fcp} ms`)).join(", ")
  return { samples, retries, slowCount, median, shown, failed: slowCount >= 2 || median > 3000 }
}

async function coldVisit(browser, base) {
  const routes = [{ name: "typed cold", take: () => coldSample(browser, base) }]
  // Deployed sites only: on this Mac the one route is what the sabotage
  // proves, and a gate's minutes are kept for it (597a).
  if (options.base) {
    routes.push({ name: "from the front page", take: () => routeSample(browser, base, base, "Python") })
    routes.push({ name: "Python to Swift", take: () => routeSample(browser, base, pageUrl(base, "Python"), "Swift") })
  }
  const said = []
  const failed = []
  let retries = 0
  let first = null
  for (const route of routes) {
    const result = await sampleRoute(route.take)
    first = first ?? result
    retries += result.retries
    const hows = new Map()
    for (const sample of result.samples) if (sample.how) hows.set(sample.how, (hows.get(sample.how) ?? 0) + 1)
    const how = hows.size > 0 ? `, shown by ${[...hows].map(([name, count]) => `${name} ${count} time${count === 1 ? "" : "s"}`).join(" and ")}` : ""
    const line = `${route.name}: ${result.shown} (median ${result.median === Infinity ? "never" : result.median + " ms"}${how})`
    said.push(line)
    if (result.failed) failed.push(`${route.name}: ${result.slowCount} of ${result.samples.length} cold visits took over 3 s to first contentful paint (${result.shown}; median ${result.median === Infinity ? "never" : result.median + " ms"})`)
  }
  if (failed.length > 0) return { fail: failed.join("; ") + (routes.length > 1 ? `. All routes: ${said.join("; ")}` : "") }
  if (routes.length === 1) {
    return { ok: `first contentful paint ${first.shown} over ${first.samples.length} cold visits (median ${first.median} ms)${retries ? `; answered on retry: ${retries}` : ""}` }
  }
  return { ok: `first contentful paint after a cold visit or a real press, five samples a route: ${said.join("; ")}${retries ? `; answered on retry: ${retries}` : ""}` }
}

// -------------------- running pages --------------------

function rowsWanted() {
  const all = ROWS.rows.filter((row) => !row.hosts || row.hosts.includes(options.host))
  if (!options.only) return all
  const unknown = options.only.filter((name) => !ROWS.rows.some((row) => row.name === name))
  if (unknown.length > 0) throw new Error(`no such row: ${unknown.join(", ")}`)
  return all.filter((row) => options.only.includes(row.name) || row.page === "*")
}

// Runs every row of `pageName` in one engine, then the rows every page
// carries; answers [{ row, state, detail }].
async function runPage(browser, engine, base, pageName, rows, fullQuiet = true) {
  const outcomes = []
  const pageRows = rows.filter((row) => row.page === pageName && (!row.engines || row.engines.includes(engine)))
  // With no PhET copy on this Mac, verify.sh takes the Simulation page out of
  // the build (rendered_phet_copy) and says so in PLANTOIR_RENDERED_NO_PHET.
  // The page is then not opened at all: its own rows AND the rows every page
  // carries are SKIPS by name for it, never a failure for the server's 404
  // (measured 2026-11-13: both engines log "Failed to load resource" for the
  // missing page, which the clean-page row would report).
  // The Music page's sounds (#679) the same way: PLANTOIR_RENDERED_NO_SOUNDS.
  const absentCopy = pageRows.some((row) => row.needsCopy === "phet") ? process.env.PLANTOIR_RENDERED_NO_PHET
    : pageRows.some((row) => row.needsCopy === "sounds") ? process.env.PLANTOIR_RENDERED_NO_SOUNDS : ""
  if (absentCopy) {
    const what = pageRows.some((row) => row.needsCopy === "phet") ? "the simulation" : "the sounds"
    const why = `no copy of ${what} on this Mac, so the ${pageName} page is not in the site - ${absentCopy}`
    for (const row of pageRows) outcomes.push({ row: row.name, state: "SKIPPED", detail: why })
    for (const row of rows) {
      if (row.page === "*" && !(row.except ?? []).includes(pageName)) outcomes.push({ row: row.name, state: "SKIPPED", detail: why })
    }
    return outcomes
  }
  const { context, record } = await openContext(browser, engine, base, pageName)
  try {
    if (pageRows.some((row) => row.name === "print")) await context.addInitScript(PRINT_PROBE)
    if (pageRows.some((row) => row.name === "copy")) await context.addInitScript(CLIPBOARD_SPY)
    if (engine === "chromium" && pageRows.some((row) => row.name === "heading anchor")) await context.addInitScript(NO_ANCHORING)
    if (pageRows.some((row) => row.name === "phet" || row.name === "music play")) await context.addInitScript(SILENT_AUDIO)
    let page
    try {
      page = await openPage(context, record, pageUrl(base, pageName))
    } catch (error) {
      for (const row of pageRows) outcomes.push({ row: row.name, state: "FAIL", detail: `the ${pageName} page did not load: ${whyItFailed(error)}` })
      return outcomes
    }
    for (const row of pageRows) {
      if (row.name === "cold visit") continue
      let outcome
      const waitsBefore = record.indexWaitsGaveUp
      try {
        outcome = await Promise.race([
          ROW_CHECKS[row.name]({ page, context, record, base, engine }),
          pause(180000).then(() => ({ fail: "no answer within 3 minutes" })),
        ])
      } catch (error) {
        outcome = { fail: whyItFailed(error) }
      }
      const one = toOutcome(row.name, outcome)
      // Never silent: a wait for the page's index that reached its ceiling
      // during this row is said in the row's line, and counted.
      const gaveUp = record.indexWaitsGaveUp - waitsBefore
      if (gaveUp > 0) {
        one.detail += indexWaitNote(gaveUp)
        one.indexWaitsGaveUp = gaveUp
      }
      outcomes.push(one)
    }
    // Before the page is judged: scrolled to its end, so what loads only
    // below the fold is asked for, then held until it has asked for nothing
    // for a second (fixes review F3: the context used to close as soon as
    // the rows were done).
    record.quiet = await quietPage(page, record, fullQuiet)
    const common = rows.filter((row) => row.page === "*" && !(row.except ?? []).includes(pageName))
    const refusals = common.some((row) => row.name === "clean page") ? await readRefusals(page, record) : null
    for (const row of common) {
      let outcome
      if (row.name === "fonts") {
        try {
          outcome = await judgeFonts(page)
        } catch (error) {
          outcome = { fail: whyItFailed(error) }
        }
      } else if (row.name === "clean page") outcome = judgeClean(record, refusals)
      else if (row.name === "own host") outcome = judgeOwnHost(record, new URL(base).host, pageName)
      outcomes.push({ ...toOutcome(row.name, outcome), setAsideNotes: outcome?.setAsideNotes ?? [] })
    }
  } finally {
    await context.close().catch(() => {})
  }
  if (pageRows.some((row) => row.name === "cold visit")) {
    let outcome
    try {
      outcome = await coldVisit(browser, base)
    } catch (error) {
      outcome = { fail: whyItFailed(error) }
    }
    outcomes.push(toOutcome("cold visit", outcome))
  }
  return outcomes
}

function toOutcome(row, outcome) {
  if (outcome?.skip) return { row, state: "SKIPPED", detail: outcome.skip }
  if (outcome?.allowed) return { row, state: "ALLOWED", detail: outcome.allowed }
  if (outcome?.expected) return { row, state: "EXPECTED", detail: outcome.expected, hosts: outcome.hosts ?? [], asked: outcome.asked, byDesign: outcome.byDesign, byDesignLines: outcome.byDesignLines, byDesignSeen: outcome.byDesignSeen }
  if (outcome?.fail && outcome.asked) return { row, state: "FAIL", detail: outcome.fail, asked: outcome.asked }
  if (outcome?.ok && outcome.asked) return { row, state: "OK", detail: outcome.ok, asked: outcome.asked }
  if (outcome?.fail) return { row, state: "FAIL", detail: outcome.fail }
  return { row, state: "OK", detail: outcome?.ok ?? "passed" }
}

function pagesFor(rows) {
  const pages = []
  for (const row of rows) if (row.page !== "*" && !pages.includes(row.page)) pages.push(row.page)
  return pages
}

async function runEngine(engineName, engine, base, pages, rows, report) {
  const browser = await engine.type.launch({ headless: true, ...engine.launch })
  try {
    for (const pageName of pages) {
      const outcomes = await runPage(browser, engineName, base, pageName, rows)
      for (const outcome of outcomes) report(engineName, pageName, outcome)
    }
  } finally {
    await browser.close().catch(() => {})
  }
}

// -------------------- main --------------------

async function plainRun(engines) {
  const rows = rowsWanted()
  const pages = pagesFor(rows)
  let server = null
  let base = options.base
  if (options.site) {
    server = await startSiteServer(options.site)
    base = server.origin + "/"
  }
  const started = Date.now()
  const collected = []
  try {
    await Promise.all(Object.entries(engines).filter(([, engine]) => engine !== null).map(([name, engine]) =>
      runEngine(name, engine, base, pages, rows, (engineName, pageName, outcome) => collected.push({ engine: engineName, page: pageName, ...outcome }))))
  } finally {
    await server?.close()
  }
  // One line per row and engine: the page rows as they are, the rows every
  // page carries summed over the pages (and the first page that failed).
  for (const engineName of options.engines) {
    for (const row of rows) {
      const mine = collected.filter((one) => one.engine === engineName && one.row === row.name)
      if (mine.length === 0) continue
      const failed = mine.filter((one) => one.state === "FAIL")
      const skipped = mine.filter((one) => one.state === "SKIPPED")
      const expected = mine.filter((one) => one.state === "EXPECTED")
      if (row.page !== "*") {
        say(mine[0].state, row.name, engineName, mine[0].detail, mine[0].page)
      } else if (failed.length > 0) {
        say("FAIL", row.name, engineName, failed.map((one) => `${one.page}: ${one.detail}`).join(" || "))
      } else if (skipped.length === mine.length) {
        say("SKIPPED", row.name, engineName, skipped[0].detail)
      } else if (expected.length > 0 && row.name === "clean page") {
        // Never a pass and never a failure: a refusal the site's policy makes
        // on purpose, by name, with the pages it was seen on
        // (rendered_rows.json -> refusedByDesign).
        const byName = new Map()
        // Each page with its count of lines set aside, so a page that set
        // aside more than the others is in sight (597b fix review, d1).
        for (const one of expected) byName.set(one.byDesign, [...(byName.get(one.byDesign) ?? []), one])
        for (const [name, ones] of [...byName].sort()) {
          const counted = ones.map((one) => `${one.page} ${one.byDesignLines ?? "?"}`)
          // With the first page's evidence (its documents, where the
          // refusals were said, Chromium's named hash, the frames), so the
          // run that passes here records what it set aside.
          say("EXPECTED", row.name, engineName, `${name} refused by the site's policy on ${ones.length} of ${mine.length} pages (${counted.join(", ")}): by design, set aside only where said in its own frame, on a page whose documents carried its loader, one a document that did (rendered_rows.json -> refusedByDesign); e.g. ${ones[0].page}${ones[0].byDesignSeen ?? ""}`)
        }
        const clean = mine.filter((one) => one.state === "OK")
        if (clean.length > 0) say("OK", `${row.name}, the other pages`, engineName, `${clean.length} pages - ${clean.map((one) => one.page).join(", ")}`)
      } else if (expected.length > 0) {
        // Never a pass: what the site still asks of other hosts, by host, with
        // the pages that asked it (#597's second half; none since #566).
        const byHost = new Map()
        for (const one of expected) {
          for (const host of one.hosts) byHost.set(host, [...(byHost.get(host) ?? []), one.page])
        }
        for (const [host, pages] of [...byHost].sort()) {
          say("EXPECTED", row.name, engineName, `asked ${host} on ${pages.length} of ${mine.length} pages (${pages.join(", ")}): an expected failure (rendered_rows.json -> thirdPartyHostsToday)`)
        }
        const clean = mine.filter((one) => one.state === "OK")
        if (clean.length > 0) say("OK", `${row.name}, the other pages`, engineName, `${clean.length} pages asked no other host at all - ${clean.map((one) => one.page).join(", ")}`)
      } else {
        // The example shown is one that set something aside, when a page did,
        // so the count of what was set aside is never out of sight.
        const example = mine.find((one) => one.state === "OK" && /set aside/.test(one.detail)) ?? mine.find((one) => one.state === "OK")
        say("OK", row.name, engineName, `${mine.length - skipped.length} pages - ${mine.filter((one) => one.state === "OK").map((one) => one.page).join(", ")}; e.g. ${example.page}: ${example.detail}`)
      }
    }
  }
  for (const one of collected) {
    for (const note of one.setAsideNotes ?? []) say("ALLOWED", one.row, one.engine, `${one.page}: ${note}`, one.page)
  }
  // The waits for a page's own index that reached their ceiling, one line
  // each, which verify-deploy.sh carries into its Result block (597b fix
  // review, d2).
  for (const one of collected) {
    if (one.indexWaitsGaveUp > 0) say("NOTE", "index wait", one.engine, `${one.page}, the ${one.row} row: the page's own request for the search index had not answered after ${Math.round(INDEX_WAIT_CEILING_MS / 1000)} s, ${one.indexWaitsGaveUp} time(s), so the row went on without it`)
  }
  // The browsers saw the main address as a student does, saved copies and
  // all. Whether this deploy itself holds what they were given is asked here,
  // once for both engines (#597: a broken deploy passed on Cloudflare).
  if (options.base) {
    const outcome = toOutcome("this deploy's files", saidOfThisDeploy(await judgeThisDeploy(askedOfTheSite, new URL(base).origin)))
    say(outcome.state, outcome.row, null, outcome.detail)
  }
  // A listed host that no page asked in an engine's whole run has stopped
  // failing: said as a failure, so the list is shortened rather than left
  // to excuse a host the site no longer asks (#597's second half). Judged
  // only on a deployed site, and only when every page ran.
  if (options.base && !options.only) {
    for (const engineName of options.engines) {
      const ownHost = collected.filter((one) => one.engine === engineName && one.row === "own host" && one.asked)
      if (ownHost.length === 0) continue
      const seen = []
      for (const one of ownHost) seen.push(...one.asked)
      const stopped = stoppedFailing(ROWS.thirdPartyHostsToday.hosts, seen)
      for (const host of stopped) {
        say("FAIL", "own host, an expected failure that stopped", engineName, `no page asked ${host} any more: take it off rendered_rows.json -> thirdPartyHostsToday, so the list shrinks and the gate tightens (#566)`)
      }
      // A pinned page that ran and did not ask its host: the expected
      // failure moved or shrank, and its pin goes with it.
      const askedBy = new Map()
      for (const one of ownHost) askedBy.set(one.page, one.asked)
      const ran = ownHost.map((one) => one.page)
      for (const one of pinnedButNotAsked(ROWS.thirdPartyHostsToday.pinned, askedBy, ran)) {
        if (stopped.includes(one.host)) continue
        say("FAIL", "own host, an expected failure that moved", engineName, `the ${one.page} page no longer asks ${one.host}: take it off that host's pages in rendered_rows.json -> thirdPartyHostsToday.pinned (#566)`)
      }
    }
  }
  return { seconds: Math.round((Date.now() - started) / 1000) }
}

// A copy of the site per sabotage: an APFS clone on a Mac (`cp -c`, seconds
// for the whole site), Node's own copy anywhere else.
function copySite(from) {
  const to = mkdtempSync(join(tmpdir(), "plantoir-rendered-red-"))
  if (process.platform === "darwin") {
    try {
      execFileSync("cp", ["-Rc", from + "/.", to + "/"], { stdio: "ignore" })
      return to
    } catch {
      // a volume without clones: Node's copy below
    }
  }
  cpSync(from, to, { recursive: true })
  return to
}

// The Python sabotage.py runs on: PLANTOIR_PYTHON (a Windows runtime's own),
// else the platform's usual name.
const PYTHON = process.env.PLANTOIR_PYTHON ?? (process.platform === "win32" ? "python" : "python3")

const KEYBOARD_PAGES = new Set(["Python", "Swift"])
let webKitKeys = Promise.resolve()
function takeWebKitKeys() {
  let release
  const turn = new Promise((resolve) => { release = resolve })
  const before = webKitKeys
  webKitKeys = before.then(() => turn)
  return before.then(() => release)
}

// PLANTOIR_RENDERED_SABOTAGE_LIMIT_MS shortens it, to see it work.
const sabotageLimit = Number(process.env.PLANTOIR_RENDERED_SABOTAGE_LIMIT_MS) || SABOTAGE_LIMIT_MS

async function redRun(engines) {
  const named = options.expectRed === "all" ? ROWS.sabotages.filter((one) => one.gate !== false) : ROWS.sabotages.filter((one) => one.name === options.expectRed)
  if (named.length === 0) throw new Error(`no sabotage called ${options.expectRed}`)
  if (options.expectRed === "all") {
    for (const one of ROWS.sabotages) if (one.gate === false) say("NOTE", `sabotage ${one.name}`, null, one.whyNotEveryGate)
  }
  const started = Date.now()
  const live = Object.entries(engines).filter(([, engine]) => engine !== null)
  try {
    // Three sabotages at a time, each with its own copy, server and
    // contexts (plan review M2: one after another took 344 s on this Mac).
    // What presses keys while a sketch's lines run is timed against the
    // engine: alone, its sabotage went red 10 times in 10 in both engines;
    // three at a time, WebKit passed it in 2 runs of 3 (measured 2026-11-13).
    const alone = named.filter((one) => one.aims === "geogebra keys")
    const queue = named.filter((one) => one.aims !== "geogebra keys")
    const runOne = async (sabotage, onlyEngine = null) => {
      const began = Date.now()
      const aimed = ROWS.rows.find((row) => row.name === sabotage.aims)
      // A row that runs on deployed sites only (embeds) is proven red with
      // --site <folder> --host netlify, never on this Mac's local host.
      if (sabotage.hosts && !sabotage.hosts.includes(options.host)) {
        say("NOTE", `sabotage ${sabotage.name}`, null, `not run with --host ${options.host}: its row runs on ${sabotage.hosts.join(", ")} only (run it with --site <folder> --host netlify --expect-red "${sabotage.name}")`)
        return
      }
      // The keys row runs only on its own sabotage, which runs alone (below):
      // with other browsers busy, WebKit's points fell while the lines ran
      // even with the loader's hold in place (measured 2026-11-13, on the
      // reset sabotage, three at a time), which would turn a sabotage aimed
      // elsewhere red for nothing.
      const rows = ROWS.rows.filter((row) => (row.page === sabotage.page || (row.page === "*" && !(row.except ?? []).includes(sabotage.page))) && (!row.hosts || row.hosts.includes(options.host)) && (row.name !== "geogebra keys" || sabotage.aims === "geogebra keys"))
      const copy = copySite(options.site)
      let server = null
      try {
        const applied = execFileSync(PYTHON, [join(HERE, "lib", "sabotage.py"), "apply", copy, sabotage.name], { encoding: "utf-8" }).trim()
        server = await startSiteServer(copy)
        const base = server.origin + "/"
        await Promise.all(live.map(async ([name]) => {
          if (onlyEngine !== null && name !== onlyEngine) return
          if (aimed.engines && !aimed.engines.includes(name)) return
          if (sabotage.engines && !sabotage.engines.includes(name)) {
            say("NOTE", `sabotage ${sabotage.name}`, name, `not run in ${name}: ${sabotage.whyEngines}`)
            return
          }
          if (options.expectRed === "all" && sabotage.gateEngines && !sabotage.gateEngines.includes(name)) {
            say("NOTE", `sabotage ${sabotage.name}`, name, `not run in ${name} at a gate (run it by name): ${sabotage.whyGateEngines}`)
            return
          }
          const allowed = skipAllowed("sabotages", sabotage.name, name)
          if (allowed) {
            say("ALLOWED", `sabotage ${sabotage.name}`, name, skipWords(allowed))
            return
          }
          if (aimed.needsCopy === "phet" && process.env.PLANTOIR_RENDERED_NO_PHET) {
            say("SKIPPED", `sabotage ${sabotage.name}`, name, `no copy of the simulation on this Mac - ${process.env.PLANTOIR_RENDERED_NO_PHET}`)
            return
          }
          if (aimed.needsCopy === "sounds" && process.env.PLANTOIR_RENDERED_NO_SOUNDS) {
            say("SKIPPED", `sabotage ${sabotage.name}`, name, `no copy of the sounds on this Mac - ${process.env.PLANTOIR_RENDERED_NO_SOUNDS}`)
            return
          }
          // A browser of its own per sabotage and engine: three pages at once in
          // one browser share its keyboard focus, and the keys row's presses
          // then went to another sabotage's page (measured 2026-11-13: its
          // sabotage passed in both engines, three at a time, and failed alone).
          // WebKit's key presses go astray when another WebKit is pressing
          // keys at the same time (measured 2026-11-13: the keys sabotage
          // passed in 2 of 3 runs started together, never alone), so the
          // pages whose rows press keys take WebKit one at a time.
          const lane = name === "webkit" && KEYBOARD_PAGES.has(sabotage.page)
          const release = lane ? await takeWebKitKeys() : () => {}
          let outcomes
          try {
            const browser = await engines[name].type.launch({ headless: true, ...engines[name].launch })
            try {
              const ran = await withinLimit(runPage(browser, name, base, sabotage.page, rows, ["own host", "clean page"].includes(sabotage.aims)), sabotageLimit)
              if (ran.ranOut) {
                say("FAIL", `sabotage ${sabotage.name}`, name, `${applied} - ran out of time: no answer in ${Math.round(sabotageLimit / 1000)} s, so it was ended and the others went on`)
                return
              }
              outcomes = ran.answer
            } finally {
              // Limited too: a browser that has stopped answering may not
              // close; the driver ends it with this process.
              await withinLimit(browser.close().catch(() => {}), 10000)
            }
          } finally {
            release()
          }
          const target = outcomes.find((one) => one.row === sabotage.aims)
          const problems = []
          if (!target) problems.push(`${sabotage.aims} did not run`)
          else if (target.state !== "FAIL") problems.push(`${sabotage.aims} ${target.state === "OK" ? "PASSED" : "was " + target.state} on its sabotage (${target.detail})`)
          else if (!saidByTheRow(target.detail).includes(sabotage.reason)) problems.push(`${sabotage.aims} failed, but not for its own reason (wanted "${sabotage.reason}", it said: ${target.detail})`)
          problems.push(...mustRedProblems(sabotage, outcomes))
          const others = []
          for (const one of outcomes) {
            if (one.row === sabotage.aims) continue
            if (one.state === "FAIL" && !sabotage.alsoRed.includes(one.row)) problems.push(`${one.row} went red too, which this sabotage may not do (${one.detail})`)
            if (one.state === "OK") others.push(one.row)
          }
          for (const one of outcomes) {
            for (const note of one.setAsideNotes ?? []) say("ALLOWED", `sabotage ${sabotage.name}, ${one.row}`, name, note)
          }
          const took = Math.round((Date.now() - began) / 1000)
          if (problems.length > 0) say("FAIL", `sabotage ${sabotage.name}`, name, `${applied} - ` + problems.join("; "))
          else say("OK", `sabotage ${sabotage.name}`, name, `${sabotage.aims} failed for its own reason: ${target.detail}${others.length ? `; ${others.join(", ")} still passed` : ""} (${took} s)`)
        }))
      } catch (error) {
        say("FAIL", `sabotage ${sabotage.name}`, null, `could not be run: ${whyItFailed(error)}`)
      } finally {
        await server?.close()
        rmSync(copy, { recursive: true, force: true })
      }
    }
    const workers = []
    for (let worker = 0; worker < 3; worker += 1) {
      workers.push((async () => {
        while (queue.length > 0) await runOne(queue.shift())
      })())
    }
    await Promise.all(workers)
    // Alone means one engine at a time too: with Chromium pressing keys
    // beside it, WebKit passed the keys sabotage in 2 of 30 runs (fixes
    // review F1).
    for (const one of alone) {
      for (const [name] of live) await runOne(one, name)
    }
  } finally {
    // each sabotage closed its own browsers
  }
  return { seconds: Math.round((Date.now() - started) / 1000) }
}

// Every row the data names must be one this file can check, and every
// row this file checks must be named: a row added to rendered_rows.json
// alone would otherwise never run and never fail.
const COMMON = new Set(["fonts", "clean page", "own host", "cold visit"])
for (const row of ROWS.rows) {
  if (!COMMON.has(row.name) && !(row.name in ROW_CHECKS)) say("FAIL", row.name, null, "rendered_rows.json names this row and rendered_features.mjs has no check for it")
}
for (const name of Object.keys(ROW_CHECKS)) {
  if (!ROWS.rows.some((row) => row.name === name)) say("FAIL", name, null, "rendered_features.mjs checks a row rendered_rows.json does not name")
}

const { engines, missing } = loadEngines()
const enginesRunning = Object.keys(engines).filter((engine) => engines[engine] !== null)
let engineMissing = false
for (const engine of options.engines) {
  if (engines[engine] !== null) continue
  if (REQUIRED.has(engine)) say("FAIL", "engine", engine, `required by PLANTOIR_REQUIRE_ENGINES and not here: ${missing[engine]}`)
  else {
    say("SKIPPED", "engine", engine, missing[engine])
    engineMissing = true
  }
}
let timing = { seconds: 0 }
if (Object.values(engines).some((engine) => engine !== null)) {
  try {
    timing = options.expectRed ? await redRun(engines) : await plainRun(engines)
  } catch (error) {
    say("FAIL", "the check", null, whyItFailed(error))
  }
}
const failed = results.some((one) => one.state === "FAIL")
const skipped = engineMissing || results.some((one) => one.state === "SKIPPED")
const ran = options.engines.filter((engine) => engines[engine] !== null)
const notRun = options.engines.filter((engine) => engines[engine] === null)
console.log(`DONE: ${results.filter((one) => one.state === "OK").length} OK, ${results.filter((one) => one.state === "FAIL").length} FAIL, ${results.filter((one) => one.state === "SKIPPED").length} SKIPPED${results.some((one) => one.state === "EXPECTED") ? `, ${results.filter((one) => one.state === "EXPECTED").length} EXPECTED` : ""}${results.some((one) => one.state === "ALLOWED") ? `, ${results.filter((one) => one.state === "ALLOWED").length} ALLOWED BY RULING` : ""} in ${timing.seconds} s (${options.expectRed ? "sabotage " + options.expectRed : options.host}; ran in ${ran.join(" and ") || "no engine"}${notRun.length ? `; NOT run in ${notRun.join(" and ")}` : ""})`)
console.log(`ENGINES: ${ran.join(",")}`)
if (options.json) writeFileSync(options.json, JSON.stringify({ host: options.host, expectRed: options.expectRed, seconds: timing.seconds, results }, null, 2))
process.exit(failed ? 1 : skipped ? 3 : 0)
