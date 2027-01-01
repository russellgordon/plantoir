// Whether a reset got into a sketch while its lines ran (#1200), for the
// `geogebra keys` row (browser-checks/rendered_features.mjs).
//
// When the last line has run, the site's loader loads what they built as the
// sketch's start (geogebra.inline.ts keepAsStart, api.setBase64), and that load
// empties the sketch for 0.1 to 0.2 s. It is no reset. The row used to excuse
// the dip only once it had COUNTED every point, and it counts once a press, so a
// machine slow enough to go from 149 to the dip called it a reset. The calls
// the loader makes on the applet say which it is, however seldom the row counts.
//
// A reset is also a matter of luck: with the loader's hold on Space gone, slow
// presses miss the reset icon and no reset comes of them (measured 2027-01-01).
// So the hold is judged itself: no Space may reach the sketch while lines run.

// In the page, before the sketch is opened: notes the loader's calls on the
// applet in figure `index` from the moment it opens.
export function watchTheLines(index) {
  const figure = document.querySelectorAll("figure.pl-geogebra")[index]
  const lines = JSON.parse(figure.dataset.geogebra).commands.length
  const watch = { watching: false, finishing: false, startedAgain: 0, aimed: 0, arrived: 0 }
  window.plantoirSketchWatch = watch
  const personsSpace = (event) => event.isTrusted && event.key === " " && figure.dataset.geogebraCommands !== "ran"
  const arrives = (event) => {
    if (personsSpace(event)) watch.arrived += 1
  }
  // The window hears a key first. The loader holds it back at the sketch's box,
  // so a listener on the canvas it was pressed on hears it only if let through.
  window.addEventListener("keydown", (event) => {
    const box = figure.querySelector(".pl-geogebra-applet")
    if (!personsSpace(event) || event.target.tagName !== "CANVAS" || !box?.contains(event.target)) return
    watch.aimed += 1
    event.target.addEventListener("keydown", arrives, true)
  }, true)
  const begin = () => {
    const box = figure.querySelector(".pl-geogebra-applet")
    const api = box && window[box.id.replace(/-box$/, "")]
    if (watch.watching || !figure.classList.contains("pl-geogebra-loaded") || !api) return
    watch.watching = true
    const load = api.setBase64
    api.setBase64 = function (...given) {
      // Holding every point, this is the load that ends the lines. Holding
      // fewer, the loader found a reset had got in and starts from its file.
      if (api.getAllObjectNames().length >= lines) watch.finishing = true
      else watch.startedAgain += 1
      return load.apply(api, given)
    }
    // The loader's other way to start again, for a sketch with no file.
    const empty = api.newConstruction
    api.newConstruction = function (...given) {
      watch.startedAgain += 1
      return empty.apply(api, given)
    }
  }
  new MutationObserver(begin).observe(figure, { attributes: true, attributeFilter: ["class"] })
}

// In the page: the sketch's points and the loader's calls, read at one moment.
export function readTheLines(index) {
  const box = document.querySelectorAll("figure.pl-geogebra")[index]?.querySelector(".pl-geogebra-applet")
  const api = box && window[box.id.replace(/-box$/, "")]
  const { watching, finishing, startedAgain, aimed, arrived } = window.plantoirSketchWatch
  let points = -1
  try {
    points = api.getAllObjectNames().length
  } catch {}
  return { points, watching, finishing, startedAgain, aimed, arrived }
}

// What the readings say together.
export class LinesJudge {
  highest = 0
  lowest = null
  falls = 0
  startedAgain = 0
  aimed = 0
  arrived = 0

  take({ points, finishing, startedAgain, aimed, arrived }) {
    this.startedAgain = startedAgain
    this.aimed = aimed
    this.arrived = arrived
    if (finishing) return
    if (points > this.highest) this.highest = points
    // By more than one: the loader takes its own marker out at the end.
    if (points >= 0 && points < this.highest - 1) {
      this.falls += 1
      if (this.lowest === null || points < this.lowest) this.lowest = points
    }
  }

  // The Spaces that reached the sketch, in words, or null when none did.
  letThrough() {
    if (this.arrived === 0) return null
    return `the loader let Space reach the sketch while its lines ran: ${this.arrived} of ${this.aimed} presses`
  }

  // The reset that got in, in words, or null when none did.
  reset() {
    const seen = []
    if (this.falls > 0) seen.push(`the sketch's points fell ${this.falls} times, to ${this.lowest} from ${this.highest}`)
    if (this.startedAgain > 0) seen.push(`the page had to start its lines again ${this.startedAgain} times`)
    return seen.length > 0 ? seen.join(", and ") : null
  }
}
