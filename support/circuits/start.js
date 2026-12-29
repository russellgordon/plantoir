// Written for Plantoir, 2026-12-28 (#487). Runs before the simulator does.
//
// A page of the class website shows the simulator in a frame, and puts the
// circuit's text on the frame itself (`plantoirCircuit`). The simulator reads
// a circuit it is to start with from `window.startCircuitText`. Handing the
// text over this way, rather than an address for the simulator to fetch,
// means a missing file is noticed by the page and is never read as a circuit.
//
// Opened by itself, outside a course page, this copy shows no simulator: it
// goes to the page about its licence and source. (A teacher's drawing page is
// answered by the preview itself, without this file, and is never on the
// website: contracts/shared-rules.json -> circuitFences.drawingPage.)
;(function () {
  var frame = null
  try {
    frame = window.frameElement
  } catch (_anotherWebsitesFrame) {
    frame = null
  }
  if (!frame || typeof frame.plantoirCircuit !== "string") {
    window.location.replace("licence.html")
    return
  }
  window.startCircuitText = frame.plantoirCircuit
  // The program that did not arrive is said on the page at once, not after
  // the page has waited its minute. (A script's error does not bubble.)
  window.addEventListener("error", function (event) {
    if (event.target && event.target.tagName === "SCRIPT") frame.dispatchEvent(new Event("error"))
  }, true)
  window.oncircuitjsloaded = function () {
    frame.dispatchEvent(new CustomEvent("plantoir-circuit-ready"))
  }
})()
