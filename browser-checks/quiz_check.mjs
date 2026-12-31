// Answers a site's self-check quizzes (#563) in headless Chrome for Testing,
// the way a student does, against a server this check starts itself
// (contracts/shared-rules.json -> quizCallouts: markup, checking, shuffle,
// storage, print).
//
// On the verify fixture's `Quiz Playground` (every kind of question), `Quiz
// Host` (a quiz of its own and another page's, transcluded) and `Quiz
// Printable` (a printable page with quizzes):
//
//  1. each kind, answered wrongly and then rightly, says the contract's
//     words (a fill-in-the-blank question its feedback.blanks case, one
//     blank on `Quiz One Blank` among them, #588); a blank is marked in words; an empty answer is never checked;
//     the explanation is revealed - its TEXT visible, not only its title -
//     and a graph inside it drawn; Show answer marks the right choice, or
//     shows the answer with its formula set by KaTeX (review S9);
//  2. nothing is asked of any other website, and answering asks the site
//     itself for nothing either;
//  3. a shuffled quiz comes out in another order on some of twenty loads,
//     and goes back to Markdown order for ⌘P;
//  4. a folded quiz's title is a button that Enter opens, and what is inside
//     a fold is inert until then (review S6); a choice that is only a graph
//     is named by the graph's description (S7); pressing Run on code in a
//     choice never ticks it;
//  5. the score is kept across a reload, Start again clears it, and with
//     storage refused every quiz still checks;
//  6. five changes of page by the site's own navigation leave each quiz with
//     ONE set of listeners and one row of buttons, and one listener for
//     printing;
//  7. a transcluded quiz has ids and a radio group of its own and is scored
//     under its own page's name (review S5);
//  8. on paper (print media) nothing a quiz holds back, and no button,
//     shows, and choices are drawn as empty circles; a printable page's
//     handout numbers each quiz, letters its choices, and holds its answer
//     and explanation in the key and never among the questions, in each way
//     of printing, on `Quiz Printable` and on `Quiz Key`, whose only answers
//     are its quizzes (#511, rulings 313.7 to 313.9; lib/quiz_on_paper.mjs);
//     on `Quiz Wrapped Blank`, and in that handout, a blank's line is drawn, about two lines tall with the room
//     above the blank, and what was typed in it is not printed (#733);
//  9. live input (#583): served with the isolation headers (the preview's
//     own rule), code in a choice and in an explanation asks live, and
//     Return in its answer field ticks nothing, checks nothing and folds
//     nothing.
//
// "No network" (#511) is checked as: answering asks no other website and
// nothing of the site itself (graphs and code to run fetch their engines from
// the site, as they do outside a quiz); what a fixture's settings load on
// every page (a font, analytics) is the site's, not the quiz's.
//
// Kept OUT of scripts/ for the reason print_handout.mjs is: it needs a
// browser on the Mac, not the image. No packages: Node 22's own WebSocket.
//
//   node browser-checks/quiz_check.mjs <chrome> <site folder>

import { createServer } from "node:http"
import { mkdtempSync, readFileSync, rmSync, statSync } from "node:fs"
import { tmpdir } from "node:os"
import { extname, join, normalize } from "node:path"
import { headersFor } from "../support/quartz/cli/plantoirIsolation.mjs"
import { spawnBrowser } from "./lib/own_processes.mjs"
import { HANDOUTS, READ_HANDOUT, handoutProblems } from "./lib/quiz_on_paper.mjs"
import { realPointer } from "./lib/real_press.mjs"

const [chromePath, siteFolder] = process.argv.slice(2)
if (!chromePath || !siteFolder) {
  console.error("usage: node quiz_check.mjs <chrome> <site folder>")
  process.exit(2)
}

const ALL_RULES = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8"))
const RULES = ALL_RULES.quizCallouts
// A runner's status words (codeRunnerBlocks.words), for Swift run in a quiz.
const RUNNER_WORDS = ALL_RULES.codeRunnerBlocks.words
const said = (key, values = {}) =>
  RULES.words.site[key].replace(/\{([A-Za-z]+)\}/g, (whole, name) => (name in values ? String(values[name]) : whole))
// What a fill-in-the-blank question says with `right` of `count` blanks
// right (quizCallouts.feedback.blanks, #588), from the contract's own case.
const blanksSay = (right, count) => {
  const found = RULES.feedback.blanks.cases.find((c) => c.right === right && c.count === count)
  return said(found.say, found.values)
}

const TYPES = {
  ".html": "text/html; charset=utf-8", ".css": "text/css", ".js": "text/javascript", ".mjs": "text/javascript",
  ".json": "application/json", ".wasm": "application/wasm", ".zip": "application/zip", ".svg": "image/svg+xml",
  ".png": "image/png", ".ico": "image/x-icon", ".woff2": "font/woff2", ".xml": "application/xml", ".txt": "text/plain",
}

// isolated: as a host with #583's headers serves it (the preview's rule).
function serve(isolated = false) {
  const requests = []
  const server = createServer((request, response) => {
    let path = decodeURIComponent(new URL(request.url, "http://x").pathname)
    requests.push(path)
    if (path.endsWith("/")) path += "index.html"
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
      const headers = { "Content-Type": TYPES[extname(file)] ?? "application/octet-stream", "Cache-Control": "no-cache" }
      if (isolated) Object.assign(headers, headersFor(siteFolder, new URL(request.url, "http://x").pathname))
      response.writeHead(200, headers)
      response.end(request.method === "HEAD" ? undefined : body)
    } catch {
      response.writeHead(404).end("not found")
    }
  })
  return new Promise((resolve) => {
    server.listen(0, "127.0.0.1", () => resolve({ server, port: server.address().port, requests }))
  })
}

const work = mkdtempSync(join(tmpdir(), "plantoir-quiz-check-"))
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--window-size=1280,900",
  "--use-mock-keychain", "--password-store=basic",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

let siteServer = null
let isolatedServer = null
function finish(code, message) {
  console.log(message)
  siteServer?.server.close()
  isolatedServer?.server.close()
  chrome.kill()
  setTimeout(() => {
    rmSync(work, { recursive: true, force: true })
    process.exit(code)
  }, 300)
}
const timer = setTimeout(() => finish(1, "FAIL: the quizzes were not checked within 420 s"), 420000)
const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))

// Helpers that run in the page.
const PAGE_HELPERS = `
window.__quiz = {
  quiz: (n) => document.querySelector('.plantoir-quiz[data-quiz-n="' + n + '"]'),
  feedback: (n) => window.__quiz.quiz(n).querySelector(".plantoir-quiz-feedback")?.textContent ?? null,
  order: (n) => Array.from(window.__quiz.quiz(n).querySelectorAll(".plantoir-quiz-choice")).map((choice) => Number(choice.dataset.choice)),
  visibleText: (element) => {
    if (!element) return false
    const box = element.getBoundingClientRect()
    if (box.height <= 0 || box.width <= 0) return false
    // Not clipped by a callout above it that kept an old height.
    let parent = element.parentElement
    while (parent) {
      const style = getComputedStyle(parent)
      if (style.display === "none" || style.visibility === "hidden") return false
      if (style.overflowY === "hidden") {
        const outer = parent.getBoundingClientRect()
        if (box.bottom > outer.bottom + 1) return false
      }
      parent = parent.parentElement
    }
    return true
  },
}
true
`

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
  const offSite = []
  let printedHandout = null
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
    if (message.method === "Network.requestWillBeSent") {
      const url = message.params.request.url
      if (!/^(https?:\/\/127\.0\.0\.1[:/]|data:|blob:|about:)/.test(url)) offSite.push(url)
    }
  }
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    if (answer?.exceptionDetails) throw new Error(JSON.stringify(answer.exceptionDetails).slice(0, 400))
    return answer?.result?.value
  }
  // The quiz, answered the way a student answers it (#761): every choice and
  // button is pressed by a real pointer, which must be able to reach it, and
  // every blank is pressed and then typed into.
  const pointer = realPointer({ send, evaluate })
  const quizAt = (n) => `window.__quiz.quiz(${n})`
  const chooseIn = async (quiz, places) => {
    const choices = await evaluate(`Array.from(${quiz}.querySelectorAll(".plantoir-quiz-choice")).map((choice) => { const input = choice.querySelector("input.plantoir-quiz-input"); return { place: Number(choice.dataset.choice), type: input.type, checked: input.checked } })`)
    for (const choice of choices) {
      const wanted = places.includes(choice.place)
      if (choice.checked === wanted || (choice.type === "radio" && !wanted)) continue
      await pointer.press(`${quiz}.querySelector('.plantoir-quiz-choice[data-choice="${choice.place}"] input.plantoir-quiz-input')`, `choice ${choice.place} of ${quiz}`)
    }
  }
  const pressIn = (quiz, name) => pointer.press(`${quiz}.querySelector(".plantoir-quiz-${name}")`, `the ${name} button of ${quiz}`)
  const choose = (n, places) => chooseIn(quizAt(n), places)
  const press = (n, name) => pressIn(quizAt(n), name)
  const type = async (n, values) => {
    for (const [index, value] of values.entries()) {
      const blank = `${quizAt(n)}.querySelectorAll("input.plantoir-quiz-blank")[${index}]`
      await pointer.press(blank, `blank ${index} of question ${n}`)
      await evaluate(`(() => { ${blank}.select(); return true })()`)
      await send("Input.insertText", { text: value })
    }
  }
  const open = async (url) => {
    await send("Page.navigate", { url })
    for (let tries = 0; tries < 80; tries += 1) {
      await pause(250)
      if ((await evaluate("document.readyState")) === "complete") {
        await evaluate(PAGE_HELPERS)
        await pause(400)
        return true
      }
    }
    return false
  }
  const problems = []
  const notes = []
  let swiftRuns = []
  const expect = (what, ok, detail) => {
    if (!ok) problems.push(`${what}${detail === undefined ? "" : ": " + JSON.stringify(detail).slice(0, 300)}`)
  }
  const listenersOn = async (expression) => {
    const handle = await send("Runtime.evaluate", { expression })
    const listed = await send("DOMDebugger.getEventListeners", { objectId: handle.result.objectId })
    const counts = {}
    for (const listener of listed.listeners ?? []) counts[listener.type] = (counts[listener.type] ?? 0) + 1
    return counts
  }

  socket.onopen = async () => {
    try {
      await send("Page.enable")
      await send("Network.enable")
      await send("Emulation.setEmulatedMedia", { media: "", features: [{ name: "prefers-color-scheme", value: "light" }] })
      siteServer = await serve()
      const base = `http://127.0.0.1:${siteServer.port}`
      const playground = base + "/Quiz-Playground.html"

      // 1. Every kind, wrong then right.
      if (!(await open(playground))) return finish(1, "FAIL: the playground did not load")
      const counted = await evaluate("document.querySelectorAll('.plantoir-quiz[data-built]').length")
      expect("every quiz on the page was set up", counted === 9, counted)
      const rows = await evaluate("Array.from(document.querySelectorAll('.plantoir-quiz')).map((quiz) => quiz.querySelectorAll('.plantoir-quiz-actions').length)")
      expect("each interactive quiz has one row of buttons", JSON.stringify(rows) === JSON.stringify([1, 1, 1, 1, 1, 1, 1, 1, 1]), rows)
      const loadedRequests = siteServer.requests.length
      // The fixture's own site settings may ask for an analytics script
      // on load; answering must ask nobody anything.
      const loadedOffSite = offSite.length

      // Short answer with a formula: empty, wrong, right.
      await press(1, "check")
      expect("an empty answer is never checked", (await evaluate("window.__quiz.feedback(1)")) === said("typeFirst"))
      expect("an empty answer reveals nothing", await evaluate("window.__quiz.quiz(1).querySelector('.plantoir-quiz-explain').hidden"))
      await type(1, ['128'])
      await press(1, "check")
      expect("a wrong short answer says notRight", (await evaluate("window.__quiz.feedback(1)")) === said("notRight"))
      await pause(500)
      const explainShown = await evaluate("window.__quiz.visibleText(Array.from(window.__quiz.quiz(1).querySelectorAll('.plantoir-quiz-explain .callout-content p')).find((p) => p.textContent.includes('playground-explain-7f3a')))")
      expect("after a Check the explanation's TEXT is visible, not only its title (M9, S6)", explainShown === true)
      await type(1, ['2 ^ 7'])
      await press(1, "check")
      expect("2 ^ 7 is not 2^7 (answers.math)", (await evaluate("window.__quiz.feedback(1)")) === said("notRight"))
      await type(1, ['$2^7$'])
      await press(1, "check")
      expect("a right short answer says right", (await evaluate("window.__quiz.feedback(1)")) === said("right"))
      await press(1, "show")
      const answerShown = await evaluate("(() => { const answer = window.__quiz.quiz(1).querySelector('.plantoir-quiz-answer'); return { hidden: answer.hidden, katex: !!answer.querySelector('.katex'), visible: window.__quiz.visibleText(answer) } })()")
      expect("Show answer shows the answer, its formula set by KaTeX (S9)", !answerShown.hidden && answerShown.katex && answerShown.visible, answerShown)
      expect("Show answer says answerShown", (await evaluate("window.__quiz.feedback(1)")) === said("answerShown"))

      // Multiple choice with a graph in its explanation.
      await press(2, "check")
      expect("no choice is never checked", (await evaluate("window.__quiz.feedback(2)")) === said("chooseFirst"))
      await choose(2, [0])
      await press(2, "check")
      expect("a wrong choice says notRight", (await evaluate("window.__quiz.feedback(2)")) === said("notRight"))
      await evaluate("window.__quiz.quiz(2).querySelector('.plantoir-quiz-explain').scrollIntoView()")
      let drawn = false
      for (let tries = 0; tries < 40 && !drawn; tries += 1) {
        await pause(250)
        drawn = await evaluate("!!window.__quiz.quiz(2).querySelector('.plantoir-quiz-explain .pl-figure svg')")
      }
      expect("the graph in the explanation is drawn once it is revealed", drawn)
      await choose(2, [1])
      await press(2, "check")
      expect("the right choice says right", (await evaluate("window.__quiz.feedback(2)")) === said("right"))
      await press(2, "show")
      const badges = await evaluate("Array.from(window.__quiz.quiz(2).querySelectorAll('.plantoir-quiz-choice')).filter((choice) => choice.querySelector('.plantoir-quiz-badge')).map((choice) => Number(choice.dataset.choice))")
      expect("Show answer marks the right choice in words", JSON.stringify(badges) === "[1]", badges)
      expect("the badge says correctChoice", (await evaluate("window.__quiz.quiz(2).querySelector('.plantoir-quiz-badge').textContent")) === said("correctChoice"))

      // Select all that apply.
      expect("select all says so", (await evaluate("window.__quiz.quiz(3).querySelector('.plantoir-quiz-hint')?.textContent")) === said("selectAll"))
      const described = await evaluate("(() => { const set = window.__quiz.quiz(3).querySelector('fieldset'); return document.getElementById(set.getAttribute('aria-describedby'))?.textContent })()")
      expect("the choices are described by the select-all line", described === said("selectAll"), described)
      await choose(3, [0])
      await press(3, "check")
      expect("half of select all is not right", (await evaluate("window.__quiz.feedback(3)")) === said("notRight"))
      await choose(3, [0, 2])
      await press(3, "check")
      expect("all of select all is right", (await evaluate("window.__quiz.feedback(3)")) === said("right"))

      // Fill in the blank: marks in words, tolerance and alternatives.
      await type(4, ['50', 'Standard'])
      await press(4, "check")
      expect("one blank of two right says the contract's feedback.blanks case", (await evaluate("window.__quiz.feedback(4)")) === blanksSay(1, 2))
      const marks = await evaluate("Array.from(window.__quiz.quiz(4).querySelectorAll('.plantoir-quiz-mark')).map((mark) => mark.textContent)")
      expect("each blank is marked in words and a sign", JSON.stringify(marks) === JSON.stringify([said("markWrong"), said("markRight")]), marks)
      const invalid = await evaluate("Array.from(window.__quiz.quiz(4).querySelectorAll('input.plantoir-quiz-blank')).map((box) => box.getAttribute('aria-invalid'))")
      expect("each blank carries aria-invalid", JSON.stringify(invalid) === '["true","false"]', invalid)
      const labels = await evaluate("Array.from(window.__quiz.quiz(4).querySelectorAll('input.plantoir-quiz-blank')).map((box) => box.getAttribute('aria-label'))")
      expect("the blanks are labelled Blank n of count", JSON.stringify(labels) === JSON.stringify([said("blankLabel", { n: 1, count: 2 }), said("blankLabel", { n: 2, count: 2 })]), labels)
      await type(4, ['100.7', 'sea level'])
      await press(4, "check")
      expect("100.7 is inside 100 ± 1", (await evaluate("window.__quiz.feedback(4)")) === said("right"))

      // ±3 is an answer, typed as +-3 (S8).
      await type(8, ['+-3'])
      await press(8, "check")
      expect("+-3 matches ±3", (await evaluate("window.__quiz.feedback(8)")) === said("right"))
      // Enter in a box is Check.
      await type(8, ['4'])
      await send("Input.dispatchKeyEvent", { type: "rawKeyDown", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
      await send("Input.dispatchKeyEvent", { type: "char", key: "Enter", text: "\r" })
      await send("Input.dispatchKeyEvent", { type: "keyUp", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
      await pause(200)
      expect("Enter in a box checks it", (await evaluate("window.__quiz.feedback(8)")) === said("notRight"))

      // 4. Folding by keyboard, a figure-only choice's name, Run in a choice.
      const fold = await evaluate("(() => { const quiz = window.__quiz.quiz(6); const title = quiz.querySelector(':scope > .callout-title'); const content = quiz.querySelector(':scope > .callout-content'); return { role: title.getAttribute('role'), tabindex: title.getAttribute('tabindex'), expanded: title.getAttribute('aria-expanded'), inert: content.inert, collapsed: quiz.classList.contains('is-collapsed') } })()")
      expect("a folded quiz's title is a closed button and its content inert (S6)", fold.role === "button" && fold.tabindex === "0" && fold.expanded === "false" && fold.inert === true && fold.collapsed, fold)
      await evaluate("window.__quiz.quiz(6).querySelector(':scope > .callout-title').focus()")
      await send("Input.dispatchKeyEvent", { type: "rawKeyDown", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
      await send("Input.dispatchKeyEvent", { type: "keyUp", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
      await pause(500)
      const opened = await evaluate("(() => { const quiz = window.__quiz.quiz(6); return { expanded: quiz.querySelector(':scope > .callout-title').getAttribute('aria-expanded'), inert: quiz.querySelector(':scope > .callout-content').inert, collapsed: quiz.classList.contains('is-collapsed') } })()")
      expect("Enter on the title opens the quiz and its content is no longer inert", opened.expanded === "true" && opened.inert === false && !opened.collapsed, opened)
      const figureName = await evaluate("(() => { const input = window.__quiz.quiz(6).querySelector('.plantoir-quiz-choice[data-choice=\"0\"] input'); const label = input.closest('label').textContent.trim(); const described = document.getElementById(input.getAttribute('aria-describedby'))?.querySelector('figcaption')?.textContent; return { label, described } })()")
      expect("a choice whose words are 'Graph A' is described by its graph's description (S7)", figureName.label === "Graph A" && figureName.described === "an upward parabola", figureName)
      const imageName = await evaluate("window.__quiz.quiz(7).querySelector('.plantoir-quiz-choice[data-choice=\"2\"] .plantoir-quiz-choice-text').textContent.trim()")
      expect("a choice with words keeps its words", imageName === "A picture", imageName)
      const choiceWithCode = "window.__quiz.quiz(7).querySelector('.plantoir-quiz-choice[data-choice=\"0\"]')"
      await pointer.press(`${choiceWithCode}.querySelector(".plantoir-runner-run")`, "Run on the code in a choice")
      const runInChoice = await evaluate(`${choiceWithCode}.querySelector("input.plantoir-quiz-input").checked`)
      expect("pressing Run on code in a choice does not tick it", runInChoice === false, runInChoice)

      // 4b. Swift to run (#493) in a choice and in an explanation (#563
      // review S2): Run in the choice prints and does not tick it, and the
      // explanation's program runs once the explanation is revealed.
      const runSwift = async (selector) => {
        await pointer.press(`${selector}.querySelector(".plantoir-runner-run")`, `Run in ${selector}`)
        return evaluate(`(async () => {
        const block = ${selector}
        if (!block) return { error: "no block" }
        const ended = ${JSON.stringify(["finished", "finishedWithError", "stopped", "couldNotLoad", "engineMissing", "notReady"].map((key) => (RUNNER_WORDS[key] ?? "").split("{language}").join("Swift")))}
        const until = Date.now() + 90000
        while (Date.now() < until) {
          const status = block.querySelector(".plantoir-runner-status")?.textContent ?? ""
          if (ended.includes(status)) break
          await new Promise((resolve) => setTimeout(resolve, 200))
        }
        return { status: block.querySelector(".plantoir-runner-status")?.textContent, output: block.querySelector(".plantoir-runner-output")?.textContent }
      })()`)
      }
      const swiftChoice = await runSwift("window.__quiz.quiz(9).querySelector('.plantoir-quiz-choice[data-choice=\"0\"] .plantoir-runner')")
      expect("Swift run in a choice prints its output", swiftChoice.output === "6\n", swiftChoice)
      expect("and does not tick the choice", (await evaluate("window.__quiz.quiz(9).querySelector('.plantoir-quiz-choice[data-choice=\"0\"] input').checked")) === false)
      await choose(9, [0])
      await press(9, "check")
      expect("the Swift quiz checks", (await evaluate("window.__quiz.feedback(9)")) === said("right"))
      await evaluate("window.__quiz.quiz(9).querySelector('.plantoir-quiz-explain').scrollIntoView()")
      const swiftExplain = await runSwift("window.__quiz.quiz(9).querySelector('.plantoir-quiz-explain .plantoir-runner')")
      expect("Swift run in the revealed explanation prints its output", swiftExplain.output === "6\n", swiftExplain)
      swiftRuns = [swiftChoice, swiftExplain]

      // 2. Nothing from another website; answering asked the site for
      // nothing but the graph engine (and the code's, for the Run above).
      const asked = siteServer.requests.slice(loadedRequests).filter((path) => !path.includes("/static/function-plot/") && !path.includes("/static/pyodide/") && !path.includes("/static/swift"))
      expect("answering asked the site for nothing", asked.length === 0, asked)
      expect("answering asked no other website for anything", offSite.length === loadedOffSite, offSite.slice(loadedOffSite))

      // 3. The shuffle, and ⌘P's order.
      const orders = new Set()
      for (let load = 0; load < 20; load += 1) {
        await open(playground)
        orders.add(JSON.stringify(await evaluate("window.__quiz.order(5)")))
      }
      expect("a shuffled quiz comes out in more than one order over twenty loads", orders.size > 1, [...orders])
      const unshuffled = await evaluate("window.__quiz.order(2)")
      expect("a quiz without |shuffle keeps Markdown order", JSON.stringify(unshuffled) === "[0,1,2]", unshuffled)
      await evaluate("window.dispatchEvent(new Event('beforeprint'))")
      const printOrder = await evaluate("window.__quiz.order(5)")
      expect("⌘P puts the choices back in Markdown order", JSON.stringify(printOrder) === "[0,1,2,3,4]", printOrder)
      await evaluate("window.dispatchEvent(new Event('afterprint'))")

      // 8a. On paper.
      await send("Emulation.setEmulatedMedia", { media: "print", features: [{ name: "prefers-color-scheme", value: "light" }] })
      const paper = await evaluate(`(() => {
        const quiz = window.__quiz.quiz(2)
        const shown = (selector) => Array.from(quiz.querySelectorAll(selector)).some((element) => getComputedStyle(element).display !== "none")
        const label = quiz.querySelector(".plantoir-quiz-choice-label")
        return {
          actions: shown(".plantoir-quiz-actions"), feedback: shown(".plantoir-quiz-feedback"),
          explain: shown(".plantoir-quiz-explain"), answer: Array.from(document.querySelectorAll(".plantoir-quiz-answer")).some((element) => getComputedStyle(element).display !== "none"),
          input: shown("input.plantoir-quiz-input"), circle: getComputedStyle(label, "::before").content,
          square: getComputedStyle(window.__quiz.quiz(3).querySelector(".plantoir-quiz-choice-label"), "::before").content,
        }
      })()`)
      await send("Emulation.setEmulatedMedia", { media: "", features: [{ name: "prefers-color-scheme", value: "light" }] })
      expect("on paper no button, feedback, answer or explanation shows, and boxes are drawn empty",
        !paper.actions && !paper.feedback && !paper.explain && !paper.answer && !paper.input && paper.circle === '"○"' && paper.square === '"□"', paper)

      // 5. The score.
      await open(playground)
      await evaluate("window.localStorage.clear()")
      await open(playground)
      expect("no score before anything is answered", await evaluate("document.querySelector('.plantoir-quiz-score').hidden"))
      await choose(2, [1])
      await press(2, "check")
      await choose(3, [0])
      await press(3, "check")
      await choose(3, [0, 2])
      await press(3, "check")
      await press(4, "show")
      const scored = await evaluate("document.querySelector('.plantoir-quiz-score-line').textContent")
      expect("the score counts right on the first try only", scored === said("score", { right: 1, total: 9 }), scored)
      await open(playground)
      const kept = await evaluate("({ hidden: document.querySelector('.plantoir-quiz-score').hidden, line: document.querySelector('.plantoir-quiz-score-line').textContent })")
      expect("the score is kept across a reload", !kept.hidden && kept.line === said("score", { right: 1, total: 9 }), kept)
      const stored = await evaluate("Object.keys(localStorage).filter((key) => key.startsWith('plantoir:quiz:'))")
      expect("the score is kept under plantoir:quiz:<root>:<slug>", JSON.stringify(stored) === '["plantoir:quiz:/:Quiz-Playground"]', stored)
      await pointer.press("document.querySelector('.plantoir-quiz-start-again')", "Start again")
      const cleared = await evaluate("({ hidden: document.querySelector('.plantoir-quiz-score').hidden, stored: localStorage.getItem('plantoir:quiz:/:Quiz-Playground'), feedback: window.__quiz.feedback(2), ticked: window.__quiz.quiz(2).querySelectorAll('input:checked').length })")
      expect("Start again clears the score and the answers", cleared.hidden && cleared.stored === null && cleared.feedback === "" && cleared.ticked === 0, cleared)

      // A question with one blank (#588): wrong, then right, as the contract says.
      if (!(await open(base + "/Quiz-One-Blank.html"))) return finish(1, "FAIL: Quiz One Blank did not load")
      await type(1, ['Lyon'])
      await press(1, "check")
      const oneBlankWrong = await evaluate("window.__quiz.feedback(1)")
      expect("one blank, wrong, says the contract's feedback.blanks case", oneBlankWrong === blanksSay(0, 1), oneBlankWrong)
      await type(1, ['Paris'])
      await press(1, "check")
      expect("one blank, right, says right", (await evaluate("window.__quiz.feedback(1)")) === blanksSay(1, 1))

      // 8c. A blank on paper (#733): the line carrying it is about two of the
      // page's lines tall with the room ABOVE the blank, its line is drawn,
      // and nothing typed in it reaches the paper - for a blank on a line
      // after a wrapped question's first, and for a short answer.
      if (!(await open(base + "/Quiz-Wrapped-Blank.html"))) return finish(1, "FAIL: Quiz Wrapped Blank did not load")
      await type(1, ['typed-733'])
      await send("Emulation.setEmulatedMedia", { media: "print", features: [{ name: "prefers-color-scheme", value: "light" }] })
      const blanksOnPaper = await evaluate(BLANKS_ON_PAPER)
      await send("Emulation.setEmulatedMedia", { media: "", features: [{ name: "prefers-color-scheme", value: "light" }] })
      expect("on paper the wrapped question's blank and the short answer's are measured", blanksOnPaper.length === 2, blanksOnPaper)
      for (const blank of blanksOnPaper) {
        expect("on paper a blank's line is drawn", blank.lineDrawn, blank)
        expect("on paper the line carrying a blank is about two lines tall, the room above it", blank.ems >= 2.5 && blank.roomAbove > blank.roomBelow, blank)
        expect("on paper what was typed in a blank is not printed", blank.inkless, blank)
      }
      expect("on paper the wrapped question's blank is on a line after its first, a line and more below the one above it",
        blanksOnPaper[0]?.linesAbove >= 1 && blanksOnPaper[0]?.pitchInLines >= 1.75, blanksOnPaper[0])

      // 6. Five changes of page, then back.
      await open(playground)
      const before = await listenersOn("window")
      for (let step = 0; step < 5; step += 1) {
        await evaluate(`window.spaNavigate(new URL(${JSON.stringify(base + "/Quiz-Host.html")}))`)
        await pause(700)
        await evaluate(`window.spaNavigate(new URL(${JSON.stringify(playground)}))`)
        await pause(700)
      }
      await evaluate(PAGE_HELPERS)
      const after = await listenersOn("window")
      expect("five page changes leave one listener for printing", (after.beforeprint ?? 0) === (before.beforeprint ?? 0) && (after.afterprint ?? 0) === (before.afterprint ?? 0), { before, after })
      const root = await listenersOn("window.__quiz.quiz(2)")
      expect("each quiz has one set of listeners after five page changes", root.click === 1 && root.keydown === 1 && root.input === 1, root)
      const rowsAfter = await evaluate("Array.from(document.querySelectorAll('.plantoir-quiz')).map((quiz) => quiz.querySelectorAll('.plantoir-quiz-actions').length).join(',')")
      expect("and one row of buttons each", rowsAfter === "1,1,1,1,1,1,1,1,1", rowsAfter)
      await choose(2, [1])
      await press(2, "check")
      expect("a quiz still checks after the page changes", (await evaluate("window.__quiz.feedback(2)")) === said("right"))

      // 7. Transclusion.
      await open(base + "/Quiz-Host.html")
      const host = await evaluate(`(() => {
        const quizzes = Array.from(document.querySelectorAll(".plantoir-quiz"))
        const ids = Array.from(document.querySelectorAll("[id]")).map((element) => element.id)
        const names = quizzes.map((quiz) => quiz.querySelector("input.plantoir-quiz-input").name)
        const labelled = quizzes.map((quiz) => document.getElementById(quiz.querySelector("fieldset").getAttribute("aria-labelledby"))?.textContent.trim())
        return { count: quizzes.length, duplicateIds: ids.length - new Set(ids).size, names, labelled, sources: quizzes.map((quiz) => quiz.dataset.quizSource) }
      })()`)
      expect("a transcluded quiz has ids, a label and a radio group of its own (S5)",
        host.count === 2 && host.duplicateIds === 0 && host.names[0] !== host.names[1] && /Host question/.test(host.labelled[0]) && /Source question/.test(host.labelled[1]), host)
      await chooseIn("document.querySelectorAll('.plantoir-quiz')[1]", [0])
      await pressIn("document.querySelectorAll('.plantoir-quiz')[1]", "check")
      const hostSaved = await evaluate("JSON.parse(localStorage.getItem('plantoir:quiz:/:Quiz-Host') || '{}')")
      expect("a transcluded quiz is scored under its own page's name", hostSaved?.quizzes?.["Quiz-Source#1"]?.firstTry === true && !("Quiz-Host#1" in (hostSaved?.quizzes ?? {})), hostSaved)

      // 7b. One quiz shown twice is one question: ids of its own, and counted
      // once in the score (the implementation review's nit 1).
      await open(base + "/Quiz-Twice.html")
      await evaluate("localStorage.removeItem('plantoir:quiz:/:Quiz-Twice')")
      await open(base + "/Quiz-Twice.html")
      await chooseIn("document.querySelectorAll('.plantoir-quiz')[0]", [0])
      await pressIn("document.querySelectorAll('.plantoir-quiz')[0]", "check")
      const twice = await evaluate(`(() => {
        const ids = Array.from(document.querySelectorAll("[id]")).map((element) => element.id)
        return { copies: document.querySelectorAll(".plantoir-quiz").length, duplicateIds: ids.length - new Set(ids).size,
                 score: document.querySelector(".plantoir-quiz-score-line")?.textContent }
      })()`)
      expect("a quiz shown twice has ids of its own and is counted once", twice.copies === 2 && twice.duplicateIds === 0 && twice.score === said("score", { right: 1, total: 1 }), twice)

      // 9. Live input inside a quiz (#583).
      isolatedServer = await serve(true)
      await open(`http://127.0.0.1:${isolatedServer.port}/Quiz-Playground.html`)
      expect("served with the headers, the quiz page is cross-origin isolated", (await evaluate("self.crossOriginIsolated === true")) === true)
      const waitingWords = (RUNNER_WORDS.waitingForInput ?? "")
      const askIn = async (selector) => {
        await evaluate(`(() => {
          const block = ${selector}
          const editor = block.querySelector("textarea.plantoir-runner-editor")
          editor.value = 'print(input("A? "))'
          editor.dispatchEvent(new Event("input", { bubbles: true }))
          return true
        })()`)
        await pointer.press(`${selector}.querySelector(".plantoir-runner-run")`, `Run in ${selector}`)
        const asked = await evaluate(`(async () => {
          const block = ${selector}
          const until = Date.now() + 60000
          while (Date.now() < until && block.querySelector(".plantoir-runner-status").textContent !== ${JSON.stringify(waitingWords)}) {
            await new Promise((resolve) => setTimeout(resolve, 100))
          }
          return { waiting: block.querySelector(".plantoir-runner-status").textContent === ${JSON.stringify(waitingWords)},
            focused: document.activeElement === block.querySelector("input.plantoir-runner-answer") }
        })()`)
        await send("Input.insertText", { text: "x" })
        await send("Input.dispatchKeyEvent", { type: "rawKeyDown", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
        await send("Input.dispatchKeyEvent", { type: "keyUp", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13 })
        await pause(1500)
        return { ...asked, output: await evaluate(`(${selector}).querySelector(".plantoir-runner-output").textContent`) }
      }
      const inChoice = await askIn("window.__quiz.quiz(7).querySelector('.plantoir-quiz-choice[data-choice=\"0\"] .plantoir-runner')")
      const afterChoice = await evaluate("({ ticked: window.__quiz.quiz(7).querySelector('.plantoir-quiz-choice[data-choice=\"0\"] input.plantoir-quiz-input').checked, feedback: window.__quiz.feedback(7) })")
      expect("code in a choice asks live, and Return in its field ticks nothing and checks nothing",
        inChoice.waiting && inChoice.focused && inChoice.output === "A? x\nx\n" && afterChoice.ticked === false && !afterChoice.feedback, { inChoice, afterChoice })
      await choose(7, [0])
      await press(7, "check")
      await evaluate("window.__quiz.quiz(7).querySelector('.plantoir-quiz-explain').scrollIntoView()")
      const feedbackBefore = await evaluate("window.__quiz.feedback(7)")
      const inExplain = await askIn("window.__quiz.quiz(7).querySelector('.plantoir-quiz-explain .plantoir-runner')")
      const afterExplain = await evaluate("(() => { const explain = window.__quiz.quiz(7).querySelector('.plantoir-quiz-explain'); return { hidden: explain.hidden, collapsed: explain.classList.contains('is-collapsed'), feedback: window.__quiz.feedback(7) } })()")
      expect("code in an explanation asks live, and Return in its field folds nothing and checks nothing again",
        inExplain.waiting && inExplain.output === "A? x\nx\n" && !afterExplain.hidden && !afterExplain.collapsed && afterExplain.feedback === feedbackBefore, { inExplain, afterExplain, feedbackBefore })

      // 5b. Storage refused.
      await send("Page.addScriptToEvaluateOnNewDocument", {
        source: "Object.defineProperty(window, 'localStorage', { get() { throw new Error('refused') } })",
      })
      await open(playground)
      await choose(2, [1])
      await press(2, "check")
      expect("with storage refused a quiz still checks", (await evaluate("window.__quiz.feedback(2)")) === said("right"))
      await type(4, ['100', 'standard'])
      await press(4, "check")
      expect("and a blank too", (await evaluate("window.__quiz.feedback(4)")) === said("right"))

      // 8b. The printable pages' handouts (fresh targets so storage works again).
      for (const handout of HANDOUTS) {
        const fresh = await (await fetch(`http://127.0.0.1:${devtools}/json/new?about:blank`, { method: "PUT" })).json()
        notes.push(`handout check in a fresh tab ${fresh.id}`)
        problems.push(...(await checkHandout(fresh.webSocketDebuggerUrl, base, handout)))
      }

      clearTimeout(timer)
      if (problems.length > 0) {
        return finish(1, "FAIL: " + problems.join("; "))
      }
      finish(0, `OK: 9 quizzes, every kind wrong then right, the shuffle in ${orders.size} orders over 20 loads, the score kept and cleared, five page changes clean, a transcluded quiz on its own, Swift in a choice and an explanation (${swiftRuns.map((run) => JSON.stringify(run.output)).join(", ")}), paper questions only, and ${HANDOUTS.length} handouts with only the numbers the teacher typed, every quiz's choices lettered and its answer and explanation in the key alone`)
    } catch (error) {
      finish(1, "FAIL: " + (error?.stack ?? error))
    }
  }
}

// Every quiz blank on the page as print media lays it out (#733): its height
// in ems of its own text, the room above and below its text, whether its line
// is drawn and its text is not, and - for a blank inside a paragraph - how many
// lines of the question come before it and how far its line sits below the
// one above, in the paragraph's lines.
const BLANKS_ON_PAPER = `(() => {
  const found = []
  for (const blank of document.querySelectorAll(".plantoir-quiz input.plantoir-quiz-blank")) {
    const style = getComputedStyle(blank)
    const box = blank.getBoundingClientRect()
    const size = parseFloat(style.fontSize)
    const entry = {
      ems: Math.round((box.height / size) * 100) / 100,
      roomAbove: parseFloat(style.paddingTop), roomBelow: parseFloat(style.paddingBottom),
      lineDrawn: parseFloat(style.borderBottomWidth) >= 0.5 && !/rgba\\(0, 0, 0, 0\\)|transparent/.test(style.borderBottomColor),
      inkless: /rgba\\(0, 0, 0, 0\\)|transparent/.test(style.webkitTextFillColor || style.color),
    }
    const paragraph = blank.closest("p")
    if (paragraph) {
      const bottoms = new Set()
      const walker = document.createTreeWalker(paragraph, NodeFilter.SHOW_TEXT)
      while (walker.nextNode()) {
        const node = walker.currentNode
        for (let at = 0; at < node.length; at += 1) {
          if (/\\s/.test(node.data[at])) continue
          const range = document.createRange()
          range.setStart(node, at)
          range.setEnd(node, at + 1)
          const rect = range.getBoundingClientRect()
          if (rect.height > 0) bottoms.add(Math.round(rect.bottom))
        }
      }
      const above = [...bottoms].filter((bottom) => bottom < box.top + 2).sort((a, b) => a - b)
      const sameLine = [...bottoms].filter((bottom) => bottom >= box.top + 2 && bottom <= box.bottom + 2)
      const lineHeight = parseFloat(getComputedStyle(paragraph).lineHeight)
      entry.linesAbove = above.length
      entry.pitchInLines = above.length > 0 && sameLine.length > 0
        ? Math.round(((Math.max(...sameLine) - above[above.length - 1]) / lineHeight) * 100) / 100 : null
    }
    found.push(entry)
  }
  return found
})()`

// The handout as the page prints it: caught in its frame at the moment it
// prints, the way print_handout.mjs catches it.
async function checkHandout(url, base, handout) {
  const pageUrl = `${base}/${handout.page}.html#plantoir-print=${handout.mode}&paper=portrait`
  const socket = new WebSocket(url)
  let id = 0
  const waiting = new Map()
  const send = (method, params = {}) => new Promise((resolve) => {
    id += 1
    waiting.set(id, resolve)
    socket.send(JSON.stringify({ id, method, params }))
  })
  await new Promise((resolve) => (socket.onopen = resolve))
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
  await send("Page.enable")
  await send("Page.addScriptToEvaluateOnNewDocument", {
    source: `new MutationObserver((changes) => { for (const change of changes) for (const node of change.addedNodes) {
      // A real print sends these (#576): the page puts itself back only once it has seen one.
      if (node.tagName === "IFRAME") node.contentWindow.print = () => {
        node.contentWindow.dispatchEvent(new Event("beforeprint"))
        window.__handout = ${READ_HANDOUT}(node.contentDocument)
        // #733: each blank as the handout prints it, in ems of its own text.
        window.__handoutBlanks = Array.from(node.contentDocument.querySelectorAll(".plantoir-quiz-paper-blank"), (blank) => {
          const style = node.contentWindow.getComputedStyle(blank)
          return { ems: Math.round((blank.getBoundingClientRect().height / parseFloat(style.fontSize)) * 100) / 100,
            roomAbove: parseFloat(style.paddingTop), roomBelow: parseFloat(style.paddingBottom) }
        })
        node.contentWindow.dispatchEvent(new Event("afterprint"))
      } } })
      .observe(document, { childList: true, subtree: true })`,
  })
  await send("Page.navigate", { url: pageUrl })
  let read = null
  for (let tries = 0; tries < 240 && read === null; tries += 1) {
    await pause(250)
    read = (await evaluate("window.__handout ?? null")) ?? null
  }
  const blanks = (await evaluate("window.__handoutBlanks ?? []")) ?? []
  // Ruling 313.9: a page whose only answers are its quizzes offers all three
  // ways of printing, to anyone who can open it.
  const offered = await evaluate(`Array.from(document.querySelectorAll(".plantoir-print button[data-mode]")).filter((button) => !button.hidden).length`)
  socket.close()
  const problems = handoutProblems(handout, read)
  if (offered !== 3) problems.push(`${handout.page}: the Print menu offers ${offered} ways of printing, not 3`)
  if (read === null) return problems
  if (handout.page === "Quiz-Printable" && !/x\s*2\s*\+\s*x\s*−\s*6/.test(read.keyPages)) {
    problems.push("the page's own folded answer is missing from the key")
  }
  if (handout.questions.length > 0 && !handout.noBlanks && blanks.length === 0) problems.push(`${handout.page}: the handout drew no blank`)
  for (const blank of blanks) {
    if (!(blank.ems >= 2.5 && blank.roomAbove > blank.roomBelow)) {
      problems.push("a blank in the handout is not about two lines tall with the room above it (#733): " + JSON.stringify(blank))
    }
  }
  return problems
}
