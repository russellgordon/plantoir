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
  const files = new Map()
  const pictures = new Map()
  const engines = new Map()

  const all = (selector, inside = document) => Array.from(inside.querySelectorAll(selector))
  const shownText = (element) => (element && !element.hidden ? element.textContent.trim() : "")
  const loaded = () => document.readyState === "complete"
  const siteScript = () => document.querySelector('script[src$="postscript.js"]')
  const root = () => new URL("./", siteScript()?.src ?? location.href).href

  // Whether the website says a file is not there. Asked once for each file.
  // Only 404 and 410 say so: any other answer, and none, settles nothing.
  const missing = (address) => {
    if (!files.has(address)) {
      files.set(address, false)
      fetch(address, { method: "HEAD" })
        .then((answer) => files.set(address, answer.status === 404 || answer.status === 410))
        .catch(() => {})
    }
    return files.get(address)
  }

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
    const waited = (performance.now() - pressedAt.get(key)) / 1000
    return waited < limits.secondsAPageGivesUpAfter
      ? { state: "broken", reason: "the page says it could not be opened" }
      : { state: "wait", reason: "the page stopped waiting" }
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

  // One at a time: a simulation is the heaviest thing a page can hold.
  const simulations = () => {
    const answers = []
    let held = false
    for (const figure of all("figure.pl-phet")) {
      const answer = held ? { state: "wait", reason: "after the one before it" } : simulation(figure)
      held = held || answer.state === "wait"
      answers.push(answer)
    }
    return answers
  }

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
            if (answer.status === 404 || answer.status === 410) files.set(address, true)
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
    const gone = language === "python" ? needs.map((address) => missing(address)) : needs.map((address) => files.get(address) === true)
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

  // Not the small picture on a sketch's, a simulation's or a circuit's card: the number
  // must count the teacher's own.
  const ownPictures = () => all("article img[src]").filter((picture) => {
    if (picture.closest("figure.pl-geogebra, figure.pl-phet, figure.pl-circuit") !== null) return false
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
          if (answer.status === 404 || answer.status === 410) pictures.set(address, { state: "broken", reason: "not on the website" })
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
    bringIntoView([...graphs.filter((box) => !isDrawn(box)), ...videos])
    const leftOut = quizzes.filter(isNotReady).length + programs("swift").filter((block) => !isPrepared(block)).length
    const items = [
      ...numbered("diagram", diagrams().map(diagram)),
      ...numbered("graph", graphs.map(graph)),
      ...numbered("simulation", simulations()),
      // Numbered as they stand on the page, then the ones left out taken away.
      ...numbered("question", quizzes.map((quiz) => (isNotReady(quiz) ? null : question(quiz)))).filter((item) => item.state !== undefined),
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
