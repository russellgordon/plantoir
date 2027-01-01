// Tests for website-check/judgements.js on 3D models and tunes (#1233, ruling
// 318.6), with a stand-in page, clock and website: no browser, no network. The
// same judgements run on real pages in both apps' WebsiteCheckPageTests; here
// are the answers of a website that a folder cannot give. Run by
// test_rendered_lib.py.
import { readFileSync } from "node:fs"
import { createContext, runInContext } from "node:vm"

const source = readFileSync(new URL("../../website-check/judgements.js", import.meta.url), "utf8")

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${JSON.stringify(detail)})`}`)
  if (!good) failures += 1
}

const COULD_NOT = "This 3D model could not be opened."
const CANNOT_DRAW = "This browser cannot show 3D models."

// An element that holds only what the judgements ask of one.
const element = (parts = {}, more = {}) => ({
  hidden: false, dataset: {}, textContent: "", closest: () => null,
  querySelector: (selector) => parts[selector] ?? null, querySelectorAll: () => [], ...more,
})

const model = (press) => {
  const parts = {
    ".pl-model-open": element({}, { click: () => press(figure, parts) }),
    ":scope > .pl-model-message": element({}, { hidden: true }),
    ":scope > .pl-model-controls": element({}, { hidden: true }),
  }
  const figure = element(parts, {
    dataset: { model: JSON.stringify({ couldNotOpen: COULD_NOT, cannotDraw: CANNOT_DRAW }), modelFile: "models/die.stl" },
  })
  return figure
}
const opens = (figure, parts) => {
  parts[".pl-model-view canvas"] = element()
  parts[":scope > .pl-model-controls"].hidden = false
}
const says = (words) => (figure, parts) => {
  parts[":scope > .pl-model-message"].hidden = false
  parts[":scope > .pl-model-message"].textContent = words
}

const tune = (press) => {
  const figure = element({ ".pl-music-play": element({}, { click: () => press(figure) }) }, { dataset: { music: "{}" } })
  return figure
}

// A page at https://class.example/u/ with `figures` on it. `website` gives the
// answer for a path, a number, or null for none at all.
const open = (figures, website = () => 200) => {
  const asked = []
  let now = 0
  class OfflineAudioContext {}
  class RealAudioContext {
    constructor() {
      page.speakersOpened += 1
    }
  }
  // `website` is asked each time, so it can answer a sound's own request and
  // the judgements' later question differently.
  class XMLHttpRequest {
    listeners = {}
    addEventListener(kind, listener) {
      this.listeners[kind] = listener
    }
    open(method, address) {
      this.path = new URL(address).pathname.slice(1)
    }
    send() {
      this.status = website(this.path) ?? 0
      this.listeners.loadend?.()
    }
  }
  const page = { speakersOpened: 0, asked }
  const window = {
    AudioContext: RealAudioContext, webkitAudioContext: RealAudioContext, OfflineAudioContext, XMLHttpRequest, URL, Map, Set, JSON,
    location: new URL("https://class.example/u/Page"), performance: { now: () => now },
    fetch: async (address, options) => {
      const path = new URL(address).pathname.slice(1)
      asked.push(path)
      const status = website(path)
      if (status === null) throw new TypeError("no answer")
      return { status, ok: status >= 200 && status < 300 }
    },
  }
  window.window = window
  window.document = {
    readyState: "complete",
    querySelector: (selector) => (selector.startsWith("script") ? { src: "https://class.example/postscript.js" } : null),
    querySelectorAll: (selector) => figures.filter((figure) => (figure.dataset.model !== undefined ? selector.startsWith("figure.pl-model") : selector === "figure.pl-music")),
  }
  runInContext(source, createContext(window))
  page.window = window
  page.judge = () => JSON.parse(window.plantoirWebsiteCheck.judge()).items
  page.wait = (seconds) => { now += seconds * 1000 }
  // Judged as the app does: again and again, a second apart.
  page.settle = async (times = 12) => {
    let items = page.judge()
    for (let turn = 0; turn < times && items.some((item) => item.state === "wait"); turn += 1) {
      page.wait(1)
      await new Promise((resolve) => setImmediate(resolve))
      items = page.judge()
    }
    return items
  }
  return page
}
const states = (items) => items.map((item) => `${item.kind} ${item.number} ${item.state}`).join(", ")

let page = open([model(opens)])
let items = await page.settle()
expect("a model that opens is ok, and nothing more is asked for", states(items) === "model 1 ok" && page.asked.length === 0, [items, page.asked])

items = await open([model(says(COULD_NOT))]).settle()
expect("a model refused with every file there is broken", states(items) === "model 1 broken", items)

items = await open([model(says(COULD_NOT))], (path) => (path === "models/die.stl" ? 404 : 200)).settle()
expect("a model whose file is gone is broken", states(items) === "model 1 broken", items)

items = await open([model(says(COULD_NOT))], (path) => (path === "static/three/GLTFLoader.js" ? 503 : 200)).settle()
expect("a model refused while a busy website answers for a file is not broken", states(items) === "model 1 wait", items)

items = await open([model(says(COULD_NOT))], (path) => (path === "models/die.stl" ? null : 200)).settle()
expect("a model refused by a connection that dropped is not broken", states(items) === "model 1 wait", items)

let presses = 0
items = await open([model((figure, parts) => {
  presses += 1
  if (presses === 1) return says(COULD_NOT)(figure, parts)
  parts[":scope > .pl-model-message"].hidden = true
  opens(figure, parts)
})]).settle()
expect("a model whose connection dropped for a moment is pressed once more, and opens", states(items) === "model 1 ok" && presses === 2, [items, presses])

items = await open([model(says(CANNOT_DRAW))], () => 404).settle()
expect("a computer that cannot draw a model says nothing of the website", states(items) === "model 1 notSaid", items)

page = open([model((figure, parts) => { page.press = () => says(COULD_NOT)(figure, parts) })])
page.judge()
page.wait(55)
page.press()
items = await page.settle()
expect("a model given up on late is a slow line, not broken", states(items) === "model 1 wait", items)

const pressed = []
page = open([model(() => pressed.push(1)), model(() => pressed.push(2))])
await page.settle(3)
expect("a model is opened only once the one before it is settled", pressed.join() === "1", pressed)

// Plays only if what the page plays on sends nothing to a speaker.
const plays = (figure) => {
  const context = new page.window.AudioContext()
  new page.window.webkitAudioContext()
  figure.dataset.musicState = context instanceof page.window.OfflineAudioContext && context.state === "running" ? "playing" : "failed"
}
page = open([tune(plays)])
items = await page.settle()
expect("a tune is played where no speaker can hear it", states(items) === "tune 1 ok" && page.speakersOpened === 0, [items, page.speakersOpened])

page = open([model(opens)])
await page.settle()
expect("a page with no tune keeps its own sound", new page.window.AudioContext() && page.speakersOpened === 1, page.speakersOpened)

// As abcjs does: each sound is asked for once on a page, and its answer, a
// failed one too, is kept for every later Play.
const loads = (...sounds) => {
  const kept = new Map()
  return (figure) => {
    for (const sound of sounds) {
      if (kept.has(sound)) continue
      const request = new page.window.XMLHttpRequest()
      request.open("GET", sound)
      request.send()
      kept.set(sound, request.status === 200)
    }
    if ([...kept.values()].includes(false)) figure.dataset.musicState = "failed"
    else plays(figure)
  }
}
const fails = (...sounds) => {
  const load = loads(...sounds)
  return (figure) => {
    load(figure)
    figure.dataset.musicState = "failed"
  }
}
const tuneAnswered = async (website, ...sounds) => {
  page = open([tune(fails(...sounds))], website)
  return states(await page.settle())
}
const SOUND = "https://class.example/static/abcjs/piano/C4.mp3"
let said = await tuneAnswered((path) => (path.endsWith("C4.mp3") ? 404 : 200), SOUND)
expect("a tune with a sound gone from the website is broken", said === "tune 1 broken", said)
said = await tuneAnswered(() => 200, SOUND)
expect("a tune that fails with its engine and sounds there is broken", said === "tune 1 broken", said)
said = await tuneAnswered((path) => (path.endsWith("C4.mp3") ? null : 200), SOUND)
expect("a tune whose sound had no answer is not broken", said === "tune 1 wait", said)

presses = 0
page = open([tune((figure) => {
  presses += 1
  presses === 1 ? fails()(figure) : plays(figure) // its engine, which is asked for again
})])
said = states(await page.settle())
expect("a tune whose connection dropped for a moment is pressed once more, and plays", said === "tune 1 ok" && presses === 2, [said, presses])

for (const [what, first] of [["dropped", null], ["was refused by a busy website", 503]]) {
  let asked = 0
  page = open([tune(loads(SOUND))], (path) => (path.endsWith("C4.mp3") && (asked += 1) === 1 ? first : 200))
  said = states(await page.settle())
  expect(`a tune whose sound ${what} for a moment is not broken`, said === "tune 1 wait" && asked === 2, [said, asked])
}

page = open([tune(plays), element(), tune(plays)])
items = await page.settle()
expect("a tune with no Play is left out and counted", states(items) === "tune 1 ok, tune 3 ok", items)

process.exit(failures === 0 ? 0 : 1)
