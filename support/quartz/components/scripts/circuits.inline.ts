// Circuits opened in the reader's browser (#487): every `<figure
// class="pl-figure pl-circuit" data-circuit=...>` the site's transformer
// placed (plugins/transformers/plantoirCircuits.ts) opens its circuit when a
// student taps its button, in the class site's OWN copy of the simulator
// (static/circuitjs/), never one on another website.
//
// On every page of every site, so it does nothing at all until a tap.
//
// * A tap fetches the circuit, checks that it IS one, and hands its text to
//   the frame it makes (`plantoirCircuit` on the frame, read by the
//   simulator's start.js). Checked here because the simulator reads whatever
//   it is given: a "not found" page would open as an empty circuit.
// * The simulator says when it is ready (`plantoir-circuit-ready` on the
//   frame). Anything else, or a minute with no circuit, says couldNotLoad
//   and the button works again.
// * Start over makes the frame again with the teacher's circuit. A new frame,
//   not the simulator's own import, so its speed and its options go back too,
//   and a frame taken out of a page asks the student nothing.
// * Printing: a frame prints blank or cropped, so each open circuit draws
//   itself as it stands, on white, for paper (circuitFences.print).
// * Quartz's page change replaces the page's body, and the frame with it.

type CircuitSpec = {
  circuit: string
  url: string
  title: string
  loading: string
  couldNotLoad: string
}
type CircuitFrame = HTMLIFrameElement & { plantoirCircuit?: string }
type Simulator = {
  onsvgrendered?: (api: unknown, svg: string) => void
  getCircuitAsSVG?: () => void
}
type CircuitPrintHooks = { prepare: Array<() => Promise<void>> }

// A tap is told it did not open after a minute: the simulator is about 0.4 MB
// as a browser downloads it, and a slow school network gets the time.
const CIRCUIT_GIVE_UP_MS = 60000

// Counts Quartz's page changes: a circuit that opens after its page has gone
// must mark nothing on the page now showing.
let circuitPageChanges = 0

function isACircuit(text: string): boolean {
  const start = text.trimStart()
  return start.startsWith("<cir") || start.startsWith("$")
}

async function openCircuit(figure: HTMLElement) {
  if (figure.dataset.circuitState === "opening") {
    return
  }
  let spec: CircuitSpec
  try {
    spec = JSON.parse(figure.dataset.circuit ?? "") as CircuitSpec
  } catch {
    return
  }
  const stage = figure.querySelector<HTMLElement>(":scope > .pl-circuit-stage")
  const open = figure.querySelector<HTMLButtonElement>(":scope > .pl-circuit-controls > .pl-circuit-open")
  const again = figure.querySelector<HTMLButtonElement>(":scope > .pl-circuit-controls > .pl-circuit-again")
  const message = figure.querySelector<HTMLElement>(":scope > .pl-circuit-message")
  if (stage === null || open === null || again === null || message === null) {
    return
  }
  const region = stage.querySelector<HTMLElement>(":scope > .pl-circuit-loading")
  const say = (words: string) => {
    if (region !== null) {
      region.textContent = words
    }
  }
  const page = circuitPageChanges
  const startedOver = document.activeElement === again
  figure.dataset.circuitState = "opening"
  figure.classList.remove("pl-circuit-loaded")
  open.disabled = true
  again.disabled = true
  message.hidden = true
  message.textContent = ""
  stage.hidden = false
  say(spec.loading)
  for (const old of Array.from(stage.querySelectorAll(":scope > iframe"))) {
    old.remove()
  }
  const frame = document.createElement("iframe") as CircuitFrame
  frame.className = "pl-circuit-simulator"
  frame.title = spec.title
  frame.setAttribute("allow", "fullscreen; clipboard-write")

  let settled = false
  const gone = () => settled || page !== circuitPageChanges || !figure.isConnected
  const failed = () => {
    if (gone()) {
      return
    }
    settled = true
    window.clearTimeout(timer)
    frame.remove()
    say("")
    stage.hidden = true
    figure.dataset.circuitState = "failed"
    open.disabled = false
    open.hidden = false
    again.hidden = true
    message.textContent = spec.couldNotLoad
    message.hidden = false
    if (startedOver) {
      open.focus()
    }
  }
  const timer = window.setTimeout(failed, CIRCUIT_GIVE_UP_MS)
  frame.addEventListener("error", failed)
  // A page that is not the simulator (a "not found" page) never calls.
  frame.addEventListener("load", () => {
    try {
      if ((frame.contentWindow as unknown as { startCircuitText?: string }).startCircuitText === undefined) {
        failed()
      }
    } catch {
      failed()
    }
  })
  frame.addEventListener("plantoir-circuit-ready", () => {
    if (gone()) {
      return
    }
    settled = true
    window.clearTimeout(timer)
    say("")
    figure.dataset.circuitState = "open"
    figure.classList.add("pl-circuit-loaded")
    const moveFocus = document.activeElement === open || document.activeElement === document.body
    open.disabled = false
    open.hidden = true
    again.disabled = false
    again.hidden = false
    if (moveFocus || startedOver) {
      // The button that was tapped has gone: a keyboard goes on from the
      // one that took its place.
      again.focus({ preventScroll: true })
    }
  })
  try {
    const answer = await fetch(spec.circuit)
    const text = answer.ok ? await answer.text() : ""
    if (gone()) {
      return
    }
    if (!isACircuit(text)) {
      failed()
      return
    }
    frame.plantoirCircuit = text
    frame.src = spec.url
    stage.appendChild(frame)
  } catch {
    failed()
  }
}

// A picture of every open circuit as it stands, for paper. The simulator
// answers at once, which beforeprint needs: it gives no time to wait.
function pictureEveryOpenCircuit() {
  for (const figure of Array.from(document.querySelectorAll<HTMLElement>("figure.pl-circuit.pl-circuit-loaded"))) {
    const frame = figure.querySelector<HTMLIFrameElement>(":scope > .pl-circuit-stage > iframe")
    let drawn = ""
    try {
      const simulator = (frame?.contentWindow as unknown as { CircuitJS1?: Simulator } | null)?.CircuitJS1
      if (simulator?.getCircuitAsSVG !== undefined) {
        const before = simulator.onsvgrendered
        simulator.onsvgrendered = (_api, svg) => {
          drawn = svg
        }
        simulator.getCircuitAsSVG()
        simulator.onsvgrendered = before
      }
    } catch {
      drawn = ""
    }
    let picture = figure.querySelector<HTMLImageElement>(":scope > img.pl-circuit-print")
    if (drawn === "") {
      picture?.remove()
      continue
    }
    if (picture === null) {
      picture = document.createElement("img")
      picture.className = "pl-circuit-print"
      picture.alt = ""
      figure.prepend(picture)
    }
    picture.src = `data:image/svg+xml;charset=utf-8,${encodeURIComponent(drawn)}`
  }
}

const circuitHooks = window as unknown as { plantoirPrint?: CircuitPrintHooks; plantoirCircuitsHooked?: boolean }
if (!circuitHooks.plantoirPrint) {
  circuitHooks.plantoirPrint = { prepare: [] }
}
if (!circuitHooks.plantoirCircuitsHooked) {
  circuitHooks.plantoirCircuitsHooked = true
  circuitHooks.plantoirPrint.prepare.push(async () => {
    pictureEveryOpenCircuit()
  })
  window.addEventListener("beforeprint", pictureEveryOpenCircuit)
}

document.addEventListener("nav", () => {
  const figures = Array.from(document.querySelectorAll<HTMLElement>("figure.pl-circuit[data-circuit]"))
  if (figures.length === 0) {
    return
  }
  for (const figure of figures) {
    const tapped = () => {
      void openCircuit(figure)
    }
    for (const button of Array.from(figure.querySelectorAll<HTMLButtonElement>(".pl-circuit-open, .pl-circuit-again"))) {
      button.addEventListener("click", tapped)
      window.addCleanup(() => button.removeEventListener("click", tapped))
    }
  }
  window.addCleanup(() => {
    circuitPageChanges += 1
  })
})
