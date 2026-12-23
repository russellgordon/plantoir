// The refused-file wait of the GeoGebra check (browser-checks/lib/
// refused_sketch.mjs, #819), with no browser: a page that behaves as each
// case says, on a clock that moves only when the wait pauses.
//   node browser-checks/lib/test_refused_sketch.mjs
// Prints one line per case and exits 0 only when every case passed.

import { readFileSync } from "node:fs"
import { MESSAGE_CEILING_MS, refusedSketchSays } from "./refused_sketch.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${JSON.stringify(detail)})`}`)
  if (!good) failures += 1
}

// A page whose sketch, from the press that lands (`landsOn`, counted from
// 1), is opening until it says the words `saysAfter` ms later, or until it
// opens `opensAfter` ms later. Its file is asked for as the press lands.
async function run({ landsOn = 1, saysAfter = Infinity, opensAfter = Infinity, why = "" }) {
  let time = 0
  let presses = 0
  let landedAt = null
  const answer = await refusedSketchSays({
    press: async () => {
      presses += 1
      if (why) return { why }
      if (presses === landsOn) landedAt = time
      return {}
    },
    read: async () => {
      const since = landedAt === null ? -1 : time - landedAt
      const said = since >= saysAfter
      const loaded = since >= opensAfter
      return { opening: since >= 0 && !said && !loaded, loaded, said, message: said ? "the words" : "" }
    },
    asked: () => (landedAt === null ? 0 : 1),
    clock: { now: () => time, pause: async (milliseconds) => { time += milliseconds } },
  })
  return { ...answer, presses }
}

let answer = await run({ saysAfter: 0 })
expect("words said at once: one press, and nothing to note", answer.gave && answer.presses === 1 && answer.notes.length === 0, answer)

answer = await run({ saysAfter: 25000 })
expect("words said 25 s after the press, later than the 20 s this check once waited: still heard", answer.gave && answer.presses === 1 && answer.ms === 25000, answer)

answer = await run({ saysAfter: 60000 })
expect("words said at the page's own 60 s limit: still heard", answer.gave, answer)

answer = await run({ landsOn: 2, saysAfter: 500 })
expect("a press that missed is said and made once more", answer.gave && answer.presses === 2 && answer.notes.length === 1 && answer.notes[0].startsWith("press 1 "), answer)

answer = await run({ landsOn: 3, saysAfter: 0 })
expect("two presses that missed: a failure that says so, not that the page was silent", !answer.gave && answer.presses === 2 && answer.notes.length === 2 && /did not land/.test(answer.why), answer)

answer = await run({})
expect("a page that stays silent past its own limit: a failure that says the press landed", !answer.gave && answer.presses === 1 && /a press that landed/.test(answer.why) && answer.ms >= MESSAGE_CEILING_MS, answer)

answer = await run({ opensAfter: 2000 })
expect("a sketch that opened although its file was refused: said at once, not waited out", !answer.gave && /opened all the same/.test(answer.why) && answer.ms < 5000, answer)

answer = await run({ why: "its button could not be found" })
expect("a button that could not be pressed is answered as the press said it", !answer.gave && answer.why === "its button could not be found", answer)

const page = readFileSync(new URL("../../support/quartz/components/scripts/geogebra.inline.ts", import.meta.url), "utf-8")
const limit = Number(/^const GIVE_UP_MS = (\d+)$/m.exec(page)?.[1])
expect("the wait is longer than the page's own limit, read from geogebra.inline.ts", limit > 0 && MESSAGE_CEILING_MS > limit, { limit, MESSAGE_CEILING_MS })

if (failures > 0) {
  console.log(`${failures} case(s) failed`)
  process.exit(1)
}
