// Tests for lib/must_red.mjs (#1237). Run by test_rendered_lib.py.
import { mustRedProblems } from "./must_red.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

const broken = { reason: "in the picture after Reset", mustRed: ["model zoom"] }
const judge = (sabotage, state, detail) => mustRedProblems(sabotage, [{ row: "model zoom", state, detail }]).join("; ")

let said = judge(broken, "FAIL", "nothing of the model is in the picture after Reset, looked at for 10 s")
expect("red for the sabotage's own reason is no problem", said === "", said)
said = judge(broken, "FAIL", "no answer within 3 minutes")
expect("red for another reason is a problem", said.includes("not for this sabotage's reason"), said)
said = judge(broken, "FAIL", `locator.click: Timeout 15000ms exceeded. Its last steps: locator resolved to <p>in the picture after Reset</p> > element is not stable`)
expect("the reason found only in a call log is a problem", said.includes("not for this sabotage's reason"), said)
said = judge(broken, "OK", "zoomed")
expect("a row that passed is a problem", said.includes("was OK"), said)
said = mustRedProblems(broken, []).join("; ")
expect("a row that did not run is a problem", said.includes("did not run"), said)
said = judge({ ...broken, reason: "Reset did not put back", mustRedReason: broken.reason }, "FAIL", "nothing of the model is in the picture after Reset")
expect("a sabotage whose aimed row says it otherwise names the other rows' words", said === "", said)
said = mustRedProblems({ reason: "x" }, []).join("; ")
expect("a sabotage that names no such row has none to judge", said === "", said)

process.exit(failures === 0 ? 0 : 1)
