// The own-host row's expected failures (browser-checks/lib/expected_failures.mjs),
// with no browser: run by verify-deploy.sh --self-test (#597's second half).
//   node browser-checks/lib/test_expected_failures.mjs
// Prints one line per case and exits 0 only when every case passed.

import { readFileSync } from "node:fs"
import { dirname, join } from "node:path"
import { fileURLToPath } from "node:url"
import { outsidePins, pinnedButNotAsked, sortAsked, stoppedFailing } from "./expected_failures.mjs"

const HERE = dirname(fileURLToPath(import.meta.url))
const TODAY = JSON.parse(readFileSync(join(HERE, "..", "rendered_rows.json"), "utf-8")).thirdPartyHostsToday
const LISTED = TODAY.hosts
const PINS = TODAY.pinned
let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

// The list is empty since #566, so the sorting is tested on a list of the
// test's own.
const TWO = ["library.example", "faces.example"]
const today = new Map([["library.example", "/css2"], ["faces.example", "/s/plex.woff2"]])

let sorted = sortAsked(today, TWO, false)
expect("on this Mac a listed host is allowed: no stranger, nothing expected", sorted.strangers.length === 0 && sorted.expected.length === 0, JSON.stringify(sorted))

sorted = sortAsked(today, TWO, true)
expect("on a deployed site a listed host is an expected failure, never allowed", sorted.strangers.length === 0 && sorted.expected.length === 2, JSON.stringify(sorted))

sorted = sortAsked(new Map([...today, ["example.com", "/pixel.png"]]), TWO, true)
expect("a host the list does not name is a stranger on a deployed site", sorted.strangers.length === 1 && sorted.strangers[0].host === "example.com" && sorted.expected.length === 2, JSON.stringify(sorted))

sorted = sortAsked(new Map([["example.com", "/pixel.png"]]), TWO, false)
expect("and on this Mac", sorted.strangers.length === 1, JSON.stringify(sorted))

expect("every listed host asked: nothing stopped failing", stoppedFailing(TWO, [...TWO, "example.com"]).length === 0, "")

// #566: Mermaid and the fonts come from the site, so nobody is on the list,
// and a page that asks one of the old hosts again fails on this Mac and on a
// deployed site alike.
expect("no other host is on the list since #566", LISTED.length === 0, JSON.stringify(LISTED))
for (const deployed of [false, true]) {
  sorted = sortAsked(new Map([["fonts.googleapis.com", "/css2"], ["fonts.gstatic.com", "/s/plex.woff2"]]), LISTED, deployed)
  expect(`a page that asks Google for a font again is a stranger (deployed: ${deployed})`, sorted.strangers.length === 2 && sorted.expected.length === 0, JSON.stringify(sorted))
}
sorted = sortAsked(new Map([["cdnjs.cloudflare.com", "/ajax/libs/mermaid/11.4.0/mermaid.esm.min.mjs"]]), LISTED, false)
expect("a page that asks cdnjs for Mermaid again is a stranger, on this Mac too", sorted.strangers.length === 1, JSON.stringify(sorted))
const stopped = stoppedFailing(TWO, ["library.example"])
expect("a listed host no page asked any more is reported, so the list shrinks", stopped.length === 1 && stopped[0] === "faces.example", JSON.stringify(stopped))

expect("an empty list has nothing to stop", stoppedFailing([], ["example.com"]).length === 0, "")

// Pins (597b review finding 2): pages and paths, on a list of the test's own,
// so they are judged whatever the real one still holds.
const SAMPLE = {
  "fonts.googleapis.com": { pages: "*", paths: ["/css2"] },
  "library.example": { pages: ["Diagrams", "Handout"], paths: ["/drawing/1.0/"] },
}
const drawing = { host: "library.example", path: "/drawing/1.0/drawing.js" }
expect("a pinned file from a pinned page is inside its pins", outsidePins([drawing, { host: "fonts.googleapis.com", path: "/css2" }], SAMPLE, "Diagrams").length === 0, "")
let outside = outsidePins([drawing], SAMPLE, "Quiz")
expect("a listed host asked from a page it is not pinned to is a stranger", outside.length === 1 && /Quiz page/.test(outside[0]), JSON.stringify(outside))
outside = outsidePins([{ host: "library.example", path: "/other/2.0/other.js" }], SAMPLE, "Diagrams")
expect("a listed host asked for another file is a stranger", outside.length === 1 && /outside the paths/.test(outside[0]), JSON.stringify(outside))
expect("a host the list does not name is left to sortAsked", outsidePins([{ host: "example.com", path: "/x" }], SAMPLE, "Quiz").length === 0, "")
const askedBy = new Map([["Diagrams", ["library.example", "fonts.googleapis.com"]], ["Handout", ["fonts.googleapis.com"]], ["Quiz", ["fonts.googleapis.com"]]])
const missed = pinnedButNotAsked(SAMPLE, askedBy, ["Diagrams", "Handout", "Quiz"])
expect("a pinned page that ran and did not ask its host is reported", missed.length === 1 && missed[0].host === "library.example" && missed[0].page === "Handout", JSON.stringify(missed))
expect("a pinned page that did not run is not judged", pinnedButNotAsked(SAMPLE, new Map([["Quiz", ["fonts.googleapis.com"]]]), ["Quiz"]).length === 0, "")
expect("every listed host has pins", LISTED.every((host) => PINS[host] !== undefined) && Object.keys(PINS).length === LISTED.length, JSON.stringify(PINS))
expect("one expected line per listed host and engine is the pinned count", TODAY.expectedLinesPerEngine === LISTED.length, `${TODAY.expectedLinesPerEngine} against ${LISTED.length}`)

console.log(failures === 0 ? "DONE: every case passed" : `DONE: ${failures} case(s) failed`)
process.exit(failures === 0 ? 0 : 1)
