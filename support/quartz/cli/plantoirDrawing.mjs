// The page a teacher draws a circuit on (#487, ruling 305.2): answered by the
// PREVIEW's own server and by nothing else. Quartz's preview server
// (cli/handlers.js, patched by build_site.py with the marker
// PLANTOIR-DRAWING-SERVE) asks answerDrawing() before it looks for a file of
// the site, and this hands it the simulator straight from the engine Plantoir
// carries. Nothing is ever written into the site, so no deploy, to any host
// or to a folder, can hold the page: not a rule to keep, but a thing that
// cannot happen (contracts/shared-rules.json -> circuitFences.drawingPage).
//
// Always answered while a preview runs, whether or not a page has a circuit
// yet: the first circuit is drawn before any page has one.
//
// Plain JavaScript with no packages: it runs in Quartz's CLI, not in the site.

import fs from "fs"
import path from "path"

export const DRAWING_ADDRESS = "/plantoir/draw-a-circuit/"
// An empty sheet, on white as every circuit on a page is. The simulator
// otherwise opens on an example of its own.
export const DRAWING_OPENS = "?startCircuit=blank.txt&whiteBackground=true"
export const MISSING =
  "The circuit simulator is missing from this copy of Plantoir. Choose Report a Problem… from the Help menu."

const TYPES = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".txt": "text/plain; charset=utf-8",
  ".png": "image/png",
  ".zip": "application/zip",
}

// toolchain_paths.VENDOR_DIR's rule.
function engineFolder() {
  const set = (process.env.PLANTOIR_VENDOR_DIR ?? "").trim()
  if (set) return path.join(set, "circuitjs")
  const quartz = (process.env.PLANTOIR_QUARTZ_DIR ?? "").trim() || "/opt/quartz"
  return path.join(path.dirname(quartz), "vendor", "circuitjs")
}

// The engine's file an address names, or null for an address that is not the
// drawing page's (or that climbs out of it).
export function drawingFile(address) {
  let asked
  try {
    asked = decodeURIComponent(String(address).split("?")[0].split("#")[0])
  } catch {
    return null
  }
  if (!asked.startsWith(DRAWING_ADDRESS)) return null
  const inside = asked.slice(DRAWING_ADDRESS.length) || "index.html"
  if (inside.includes("\\") || inside.includes("\0") || inside.startsWith("/")) return null
  if (inside.split("/").includes("..")) return null
  return inside
}

// Answers the drawing page and its files. False when the address is any
// other, and then nothing has been sent and the site's own server goes on.
export function answerDrawing(address, res, folder = engineFolder()) {
  if (address === DRAWING_ADDRESS || address + "/" === DRAWING_ADDRESS) {
    res.writeHead(302, { Location: DRAWING_ADDRESS + DRAWING_OPENS, "Cache-Control": "no-store" })
    res.end()
    return true
  }
  const inside = drawingFile(address)
  if (inside === null) return false
  const headers = { "Cache-Control": "no-store" }
  // start.js is what keeps a website's own copy inside a course page; here
  // the simulator stands by itself.
  if (inside === "start.js") {
    res.writeHead(200, { ...headers, "Content-Type": TYPES[".js"] })
    res.end("")
    return true
  }
  let data = null
  try {
    data = fs.readFileSync(path.join(folder, ...inside.split("/")))
  } catch {
    data = null
  }
  if (data === null) {
    res.writeHead(404, { ...headers, "Content-Type": "text/plain; charset=utf-8" })
    res.end(inside === "index.html" ? MISSING : "")
    return true
  }
  res.writeHead(200, { ...headers, "Content-Type": TYPES[path.extname(inside)] ?? "application/octet-stream" })
  res.end(data)
  return true
}
