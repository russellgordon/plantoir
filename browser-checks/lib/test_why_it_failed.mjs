// What a failed browser call says (browser-checks/lib/why_it_failed.mjs), with
// no browser (#1259): the messages are in the shape Playwright 1.63 writes.
//   node browser-checks/lib/test_why_it_failed.mjs
// Prints one line per case and exits 0 only when every case passed.

import { readFileSync } from "node:fs"
import { whyItFailed } from "./why_it_failed.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

const timedOut = (steps) => new Error(`locator.click: Timeout 15000ms exceeded.\nCall log:\n\u001b[2m${steps.join("\n")}\u001b[22m\n`)

let said = whyItFailed(timedOut([
  "  - waiting for locator('figure.pl-model').first()",
  "  - attempting click action",
  "    - waiting for element to be visible, enabled and stable",
]))
expect("a click that ran out of time names what it was waiting for, last",
  said.startsWith("locator.click: Timeout 15000ms exceeded. ") && said.endsWith("> waiting for element to be visible, enabled and stable"), said)
expect("one line, with no colour codes", !said.includes("\n") && !said.includes("\u001b"), JSON.stringify(said))

said = whyItFailed(timedOut([...Array.from({ length: 40 }, (_, step) => `    - step ${step + 1}`), `    - ${"x".repeat(900)}`]))
expect("a long log keeps its end, and no step runs on", said.includes("step 40") && !said.includes("step 29 ") && said.length < 600, said)

said = whyItFailed(new Error("there is no open model to turn\nat one place"))
expect("an error with no call log: its first line, as before", said === "there is no open model to turn", said)
expect("something thrown that is no error", whyItFailed("stopped") === "stopped", whyItFailed("stopped"))

const checks = readFileSync(new URL("../rendered_features.mjs", import.meta.url), "utf-8")
const rows = checks.slice(checks.indexOf("async function runPage("), checks.indexOf("function toOutcome("))
expect("every row of a page says it", rows.split("whyItFailed(error)").length - 1 === 4 && !rows.includes('split("\\n")[0]'), "runPage keeps only a first line somewhere")

process.exit(failures === 0 ? 0 : 1)
