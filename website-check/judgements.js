// What counts as working on a page of a class website: ONE source for both
// apps' website check (#1233) and for the developers' rendered check
// (browser-checks/rendered_features.mjs). The rules in words, and why each is
// as it is, are contracts/shared-rules.json -> websiteCheck.judged.
//
// Goes in at the start of the page itself, in no frame. The app calls
// judge() again and again until no item says "wait", or its limit passes.
// Everything here answers from what the page STATES. Time running out is
// never "broken": that is for the caller, who calls it "unknown".
(() => {
  if (window.plantoirWebsiteCheck) return

  // websiteCheck.limits, handed over by configure(); these are the same.
  const limits = { secondsBeforeAskingForFiles: 5, secondsAPageGivesUpAfter: 50 }

  const started = performance.now()
  const seconds = () => (performance.now() - started) / 1000
  const pressedAt = new Map()
  const saidAt = new Map()
  const pressedAgain = new Set()
  // What the website answered for each file asked about: the answer's number,
  // 0 until there is one.
  const files = new Map()
  const pictures = new Map()
  const engines = new Map()

  const all = (selector, inside = document) => Array.from(inside.querySelectorAll(selector))
  const shownText = (element) => (element && !element.hidden ? element.textContent.trim() : "")
  const loaded = () => document.readyState === "complete"
  const siteScript = () => document.querySelector('script[src$="postscript.js"]')
  const root = () => new URL("./", siteScript()?.src ?? location.href).href

  // Only 404 and 410 say that a file is not there: any other answer, and
  // none, settles nothing.
  const isGone = (status) => status === 404 || status === 410
  const isThere = (status) => status >= 200 && status < 300

  // What the website answers for a file. Asked once for each file.
  const answerFor = (address) => {
    if (!files.has(address)) {
      files.set(address, 0)
      fetch(address, { method: "HEAD" })
        .then((answer) => files.set(address, answer.status))
        .catch(() => {})
    }
    return files.get(address)
  }
  const missing = (address) => isGone(answerFor(address))

  // What to say of an item that has not come up: that a file it needs is not
  // on the website, or only that it is still awaited. Asked after a few
  // seconds, so a healthy page is never asked for anything more.
  const awaited = (reason, needs = []) => {
    if (seconds() < limits.secondsBeforeAskingForFiles) return { state: "wait", reason }
    const script = siteScript()
    const addresses = needs.map((path) => root() + path)
    if (script) addresses.push(script.src)
    // Every one is asked before any answer is used.
    const gone = addresses.map((address) => missing(address))
    return gone.includes(true) ? { state: "broken", reason: "a file is not on the website" } : { state: "wait", reason }
  }

  const pressOnce = (key, button) => {
    if (pressedAt.has(key)) return
    pressedAt.set(key, performance.now())
    button.click()
  }

  // The page's own "could not be opened". Said late it only means a slow line.
  const saidSo = (key, words) => {
    if (words === "") return null
    // When it was FIRST said: something slower on the page may still be awaited.
    if (!saidAt.has(key)) saidAt.set(key, performance.now())
    const waited = (saidAt.get(key) - pressedAt.get(key)) / 1000
    return waited < limits.secondsAPageGivesUpAfter
      ? { state: "broken", reason: "the page says it could not be opened" }
      : { state: "wait", reason: "the page stopped waiting" }
  }

  // The same for a model or a tune, whose page says it of a connection that
  // dropped as well. So it is not believed while a file the thing needs has no
  // answer; and when every one is there, which a connection that dropped and
  // came back looks like too, the button is pressed once more. Not for a sound
  // that did not come: the player keeps that answer and never asks again, so
  // the tune is not judged on this page.
  const refused = (key, button, words, addresses) => {
    const said = saidSo(key, words)
    if (said?.state !== "broken") return said
    // Every one is asked before any answer is used.
    const answers = addresses.map((address) => answerFor(address))
    if (answers.some(isGone)) return { state: "broken", reason: "a file is not on the website" }
    if (!answers.every(isThere)) return { state: "wait", reason: "the website has not answered for its files" }
    if (addresses.some((address) => soundsThatDidNotCome.has(address))) return { state: "wait", reason: "a sound did not come" }
    if (pressedAgain.has(key)) return said
    pressedAgain.add(key)
    pressedAt.delete(key)
    saidAt.delete(key)
    pressOnce(key, button)
    return { state: "wait", reason: "pressed once more" }
  }

  // The heaviest things a page can hold are opened one at a time.
  const oneAtATime = (figures, judgeOne) => {
    const answers = []
    let held = false
    for (const figure of figures) {
      const answer = held ? { state: "wait", reason: "after the one before it" } : judgeOne(figure)
      held = held || answer.state === "wait"
      answers.push(answer)
    }
    return answers
  }

  const settingsOf = (text) => {
    try {
      return JSON.parse(text ?? "{}")
    } catch {
      return {}
    }
  }

  // ---- Into view ----------------------------------------------------------

  // The site draws a graph, and loads a player, only once it is in view: each
  // is brought there in turn, half a second each, until none is left. In
  // turn, so one that never comes up does not keep the rest out of view.
  const bringIntoView = (waiting) => {
    if (waiting.length === 0) return
    const one = waiting[Math.floor(seconds() * 2) % waiting.length]
    // What sits in a closed callout has no room to be seen: opened as a
    // student opens it, the outermost first.
    // Each time while it is still closed: the page's own script may not have
    // been listening yet.
    const closed = []
    for (let at = one.closest(".callout.is-collapsed"); at; at = at.parentElement?.closest(".callout.is-collapsed")) closed.unshift(at)
    for (const callout of closed) {
      callout.querySelector(":scope > .callout-title")?.click()
    }
    one.scrollIntoView({ block: "center" })
  }

  // ---- Diagrams -----------------------------------------------------------

  // Words in ANY group: the first group is empty in a healthy pie chart or
  // timeline.
  const diagram = (code) => {
    const drawing = code.querySelector("svg")
    if (drawing === null) return awaited("not drawn", ["static/mermaid/mermaid.min.js"])
    if (drawing.getAttribute("aria-roledescription") === "error") {
      return { state: "broken", reason: "Mermaid drew its Syntax error picture" }
    }
    const hasWords = all("g", drawing).some((group) => /\S/.test(group.textContent))
    return hasWords ? { state: "ok", reason: "drawn" } : awaited("drawn without words")
  }
  const diagrams = () => all("code.mermaid")

  const isDrawn = (box) => {
    const curves = all("svg path.line", box)
    return curves.some((path) => ((path.getAttribute("d") ?? "").match(/[LlCcQqHhVv]/g) ?? []).length > 1)
  }
  const graph = (box) => {
    return isDrawn(box) ? { state: "ok", reason: "drawn" } : awaited("no curve drawn", ["static/function-plot/function-plot.js"])
  }

  // ---- GeoGebra -------------------------------------------------------------

  // A canvas is there before anything is drawn on it, so its picture must
  // hold more than one colour.
  const isDrawnOn = (canvas) => {
    try {
      const small = document.createElement("canvas")
      small.width = 200
      small.height = 120
      const pen = small.getContext("2d", { willReadFrequently: true })
      pen.drawImage(canvas, 0, 0, 200, 120)
      const dots = pen.getImageData(0, 0, 200, 120).data
      const first = `${dots[0]},${dots[1]},${dots[2]},${dots[3]}`
      for (let at = 4; at < dots.length; at += 4) {
        if (`${dots[at]},${dots[at + 1]},${dots[at + 2]},${dots[at + 3]}` !== first) return true
      }
    } catch {
      // Not to be read: not known to be drawn on.
    }
    return false
  }

  // The lines the page lists under the sketch as refused, each with what the
  // teacher typed there (the figure carries its own commands).
  const refusedLines = (figure) => {
    let commands = []
    try {
      commands = JSON.parse(figure.dataset.geogebra ?? "{}").commands ?? []
    } catch {
      commands = []
    }
    const refused = []
    for (const entry of all(":scope > .pl-geogebra-lines li", figure)) {
      const line = Number(/\d+/.exec(entry.textContent)?.[0] ?? 0)
      const typed = commands.find((command) => command.line === line)
      refused.push({ line, text: typed?.text ?? "" })
    }
    return refused
  }

  const sketch = (figure) => {
    const button = figure.querySelector(".pl-geogebra-open")
    if (button === null) return awaited("no button")
    pressOnce(figure, button)
    const said = saidSo(figure, shownText(figure.querySelector(":scope > .pl-geogebra-message")))
    if (said !== null) return said
    const canvas = figure.querySelector(".pl-geogebra-applet canvas")
    if (!figure.classList.contains("pl-geogebra-loaded") || canvas === null) return awaited("not open")
    if (figure.dataset.geogebraCommands !== "ran") return { state: "wait", reason: "its lines are being tried" }
    if (refusedLines(figure).length > 0) return { state: "ok", reason: "open, with lines refused" }
    return isDrawnOn(canvas) ? { state: "ok", reason: "open and drawn on" } : { state: "wait", reason: "open, nothing drawn yet" }
  }

  // ---- Simulations ------------------------------------------------------------

  // `sim` is there while its loading bar is still moving: its screens must be
  // built, and it must have begun to step.
  const hasStarted = (inside) => {
    try {
      const sim = inside?.phet?.joist?.sim
      return Boolean(sim) && sim.isConstructionCompleteProperty?.value === true && (sim.frameCounter ?? 0) > 2
    } catch {
      return false
    }
  }

  const simulation = (figure) => {
    const button = figure.querySelector(".pl-phet-open")
    if (button === null) return awaited("no button")
    pressOnce(figure, button)
    const said = saidSo(figure, shownText(figure.querySelector(".pl-phet-message")))
    if (said !== null) return said
    if (!figure.classList.contains("pl-phet-loaded")) return awaited("not open")
    const inside = figure.querySelector("iframe")?.contentWindow
    return hasStarted(inside) ? { state: "ok", reason: "started" } : { state: "wait", reason: "loading" }
  }

  const simulations = () => oneAtATime(all("figure.pl-phet"), simulation)

  // ---- 3D models ----------------------------------------------------------------

  // What the viewer is made of: the page opens no model without every one.
  const VIEWER_FILES = [
    "plantoir-viewer.js", "plantoir-view-rules.js", "three.module.js", "three.core.js", "STLLoader.js", "GLTFLoader.js",
    "OrbitControls.js", "RoomEnvironment.js", "BufferGeometryUtils.js", "SkeletonUtils.js",
  ].map((name) => `static/three/${name}`)

  const model = (figure) => {
    const button = figure.querySelector(".pl-model-open")
    if (button === null) return awaited("no button")
    pressOnce(figure, button)
    const needs = [...VIEWER_FILES, figure.dataset.modelFile ?? ""]
    const words = shownText(figure.querySelector(":scope > .pl-model-message"))
    if (words !== "" && words === settingsOf(figure.dataset.model).cannotDraw) {
      // The viewer and the model have both arrived and been read by then. That
      // THIS computer draws no 3D says nothing about the website.
      return { state: "notSaid", reason: "this computer cannot draw a 3D model" }
    }
    const said = refused(figure, button, words, needs.map((path) => new URL(path, root()).href))
    if (said !== null) return said
    // The page shows the buttons that turn the model once it has been drawn.
    const controls = figure.querySelector(":scope > .pl-model-controls")
    const isOpen = controls !== null && !controls.hidden && figure.querySelector(".pl-model-view canvas") !== null
    return isOpen ? { state: "ok", reason: "open" } : awaited("not open", needs)
  }
  const models = () => oneAtATime(all("figure.pl-model[data-model]"), model)

  // ---- Tunes --------------------------------------------------------------------

  // What the page plays on from here: made to work out sound and never to send
  // it to a speaker, so a tune is prepared and played in full and nothing is
  // heard, on a computer with no speaker too. Put in place before the first
  // Play is pressed, and only on a page that has one.
  const takeTheSoundAway = () => {
    if (window.AudioContext?.isPlantoirsOwn) return
    class ContextWithNoSpeaker extends OfflineAudioContext {
      static isPlantoirsOwn = true
      constructor() {
        super(2, 1, 44100)
      }
      get state() {
        return "running"
      }
      async resume() {}
      async suspend() {}
      async close() {}
    }
    window.AudioContext = ContextWithNoSpeaker
    window.webkitAudioContext = ContextWithNoSpeaker
    noteTheSoundsAskedFor()
  }

  // Every sound the page asks the website for, kept as it asks: a browser's own
  // list leaves out the ones that never came.
  const soundsAskedFor = new Set()
  const soundsThatDidNotCome = new Set()
  const noteTheSoundsAskedFor = () => {
    const open = XMLHttpRequest.prototype.open
    XMLHttpRequest.prototype.open = function (method, address, ...others) {
      const asked = new URL(address, location.href).href
      if (asked.endsWith(".mp3")) soundsAskedFor.add(asked)
      this.addEventListener("loadend", () => {
        if (soundsAskedFor.has(asked) && !isThere(this.status)) soundsThatDidNotCome.add(asked)
      })
      return open.call(this, method, address, ...others)
    }
  }

  const MUSIC_ENGINE = "static/abcjs/abcjs-basic-min.js"
  const tune = (figure) => {
    const button = figure.querySelector(".pl-music-play")
    if (button === null) return awaited("no button")
    takeTheSoundAway()
    pressOnce(figure, button)
    // "stopped" is said only of a tune that has been playing: a short one may
    // have come to its end, and the next one's Play stops the one before it.
    const state = figure.dataset.musicState
    if (state === "playing" || state === "stopped") return { state: "ok", reason: "played" }
    const needs = state === "failed" ? [root() + MUSIC_ENGINE, ...soundsAskedFor] : []
    return refused(figure, button, state === "failed" ? state : "", needs) ?? awaited("not playing", [MUSIC_ENGINE])
  }
  // A tune the teacher gave no Play button is a drawing: left out, and counted.
  const hasPlay = (figure) => figure.dataset.music !== undefined

  // ---- Self-check questions ---------------------------------------------------

  // One the build could not make ready never gets a Check button, and the
  // build has already told the teacher: left out, and counted.
  const isNotReady = (quiz) => quiz.dataset.quizKind === "notReady"

  const question = (quiz) => {
    const button = quiz.querySelector(".plantoir-quiz-check")
    if (button === null) return awaited("no Check button")
    let answer = {}
    try {
      answer = JSON.parse(quiz.dataset.quiz ?? "{}")
    } catch {
      answer = {}
    }
    if (Object.keys(answer).length === 0) return { state: "broken", reason: "it does not know its answer" }
    if (shownText(quiz.querySelector(".plantoir-quiz-feedback")) !== "") return { state: "ok", reason: "answered" }
    if (!pressedAt.has(quiz)) {
      quiz.querySelector("input.plantoir-quiz-input")?.click()
      for (const blank of all("input.plantoir-quiz-blank", quiz)) {
        blank.value = "0"
        blank.dispatchEvent(new Event("input", { bubbles: true }))
      }
      pressOnce(quiz, button)
    }
    return { state: "wait", reason: "it has not answered" }
  }

  // ---- Python and Swift -------------------------------------------------------

  // Run is never pressed (ruling 296.5): the site's own worker is started as
  // the page's script starts it, and must say it is ready.
  const PYTHON_FILES = ["pyodide.mjs", "pyodide.asm.mjs", "pyodide.asm.wasm", "python_stdlib.zip", "pyodide-lock.json"]
  const WORKERS = { python: "static/pyodide/plantoir-worker.js", swift: "static/swift/plantoir-swift-worker.js" }

  const start = (language, blocks) => {
    const engine = { ready: false, stopped: false, programs: 0 }
    engines.set(language, engine)
    try {
      const worker = new Worker(root() + WORKERS[language], { type: "module" })
      worker.onmessage = (event) => {
        if (event.data?.type === "ready") engine.ready = true
        if (event.data?.type === "fail") engine.stopped = true
        if (engine.ready || engine.stopped) worker.terminate()
      }
      worker.onerror = () => {
        engine.stopped = true
      }
    } catch {
      engine.stopped = true
    }
    if (language === "swift") {
      // The worker says ready before it has a program, so each compiled
      // program is fetched and prepared as well: prepared, never run.
      for (const block of blocks) {
        const address = root() + block.dataset.runnerWasm
        fetch(address)
          .then(async (answer) => {
            files.set(address, answer.status)
            if (!answer.ok) return
            await WebAssembly.compile(await answer.arrayBuffer())
            engine.programs += 1
          })
          .catch(() => {})
      }
    }
    return engine
  }

  // A Swift program the build could not prepare names no program. It is the
  // build's to tell, not the website's: left out, and counted.
  const programs = (language) => all(`.plantoir-runner[data-runner-language="${language}"]`)
  const isPrepared = (block) => block.dataset.runnerLanguage !== "swift" || Boolean(block.dataset.runnerWasm)

  const code = (language) => {
    const blocks = programs(language).filter(isPrepared)
    const unready = blocks.filter((block) => !block.classList.contains("plantoir-runner-live"))
    if (unready.length > 0) return awaited("no Run button")
    // Each file is asked about first, so a missing one is known at once and
    // never waits for the limit. They are not downloaded here: a web view
    // that keeps nothing would fetch all 13 MB twice.
    const needs = language === "python"
      ? PYTHON_FILES.map((name) => `${root()}static/pyodide/${name}`)
      : blocks.map((block) => root() + block.dataset.runnerWasm)
    const engine = engines.get(language) ?? start(language, blocks)
    const gone = language === "python" ? needs.map((address) => missing(address)) : needs.map((address) => isGone(files.get(address)))
    if (gone.includes(true)) return { state: "broken", reason: "a file is not on the website" }
    if (engine.stopped) return { state: "broken", reason: "it stopped" }
    const prepared = language === "python" || engine.programs === blocks.length
    return engine.ready && prepared ? { state: "ok", reason: "ready" } : { state: "wait", reason: "starting" }
  }
  const languages = () => ["python", "swift"].filter((language) => programs(language).some(isPrepared))

  // ---- Mathematics and pictures -------------------------------------------------

  const mathematics = () => (document.querySelector("article .katex-error") === null
    ? { state: "ok", reason: "shown" }
    : { state: "broken", reason: "KaTeX shows an error" })

  // Not the picture on a sketch's, a simulation's, a circuit's or a 3D model's
  // card: the number must count the teacher's own.
  const ownPictures = () => all("article img[src]").filter((picture) => {
    if (picture.closest("figure.pl-geogebra, figure.pl-phet, figure.pl-circuit, figure.pl-model") !== null) return false
    const address = new URL(picture.getAttribute("src"), location.href)
    return address.origin === location.origin
  })
  const picture = (image) => {
    if (image.complete && image.naturalWidth > 0) return { state: "ok", reason: "shown" }
    const address = new URL(image.getAttribute("src"), location.href).href
    if (!pictures.has(address)) {
      pictures.set(address, { state: "wait", reason: "asked for" })
      fetch(address, { method: "HEAD" })
        .then((answer) => {
          if (answer.ok) pictures.set(address, { state: "ok", reason: "there" })
          if (isGone(answer.status)) pictures.set(address, { state: "broken", reason: "not on the website" })
        })
        .catch(() => {})
    }
    return pictures.get(address)
  }

  // ---- Videos -------------------------------------------------------------------

  // The app asks the video's host: this page may not look into another
  // website's frame. The player is brought into view (judge), since it loads lazily.
  const video = (frame) => {
    const host = frame.classList.contains("vimeo") ? "vimeo" : "youtube"
    return { state: "ask", reason: "for its host to say", host, address: frame.src }
  }

  // ---- The whole page --------------------------------------------------------------

  const numbered = (kind, answers) => answers.map((answer, index) => ({ kind, number: index + 1, ...answer }))

  const judge = () => {
    if (!loaded()) return { ready: false, leftOut: 0, items: [] }
    const graphs = all(".pl-plot")
    const videos = all("iframe.plantoir-video")
    const quizzes = all(".plantoir-quiz")
    const tunes = all("figure.pl-music")
    const played = oneAtATime(tunes.filter(hasPlay), tune)
    bringIntoView([...graphs.filter((box) => !isDrawn(box)), ...videos])
    const leftOut = quizzes.filter(isNotReady).length + programs("swift").filter((block) => !isPrepared(block)).length
    const items = [
      ...numbered("diagram", diagrams().map(diagram)),
      ...numbered("graph", graphs.map(graph)),
      ...numbered("simulation", simulations()),
      ...numbered("model", models()),
      // Numbered as they stand on the page, then the ones left out taken away.
      ...numbered("question", quizzes.map((quiz) => (isNotReady(quiz) ? null : question(quiz)))).filter((item) => item.state !== undefined),
      ...numbered("tune", tunes.map((figure) => (hasPlay(figure) ? played.shift() : null))).filter((item) => item.state !== undefined),
      ...numbered("picture", ownPictures().map(picture)),
      ...numbered("video", videos.map(video)),
    ]
    for (const [index, figure] of all("figure.pl-geogebra").entries()) {
      items.push({ kind: "sketch", number: index + 1, ...sketch(figure) })
      if (figure.dataset.geogebraCommands === "ran") {
        for (const refused of refusedLines(figure)) {
          items.push({ kind: "sketchLine", number: index + 1, state: "broken", reason: "GeoGebra refused it", ...refused })
        }
      }
    }
    for (const [index, language] of languages().entries()) {
      items.push({ kind: "code", number: index + 1, language, ...code(language) })
    }
    if (document.querySelector("article .katex, article .katex-error") !== null) {
      items.push({ kind: "mathematics", number: 1, ...mathematics() })
    }
    return { ready: true, leftOut, items }
  }

  window.plantoirWebsiteCheck = {
    judge: () => JSON.stringify(judge()),
    configure: (given) => Object.assign(limits, given),
    // For browser-checks/rendered_features.mjs, which waits on these.
    diagramsDrawn: () => {
      const found = diagrams()
      const drawn = found.filter((one) => diagram(one).state === "ok").length
      return found.length > 0 && drawn === found.length ? { done: drawn, all: found.length } : null
    },
    simulationStarted: (figure) => hasStarted(figure?.querySelector("iframe")?.contentWindow),
  }
})()
