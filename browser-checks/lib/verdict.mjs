// How a browser check ends (#1093): its last line and its exit code always say
// the same thing, whatever becomes of its browser.
//
// plots_draw.mjs used to exit from its browser's own "exit" event. When the
// browser had already gone, that event never came, Node ran out of things to
// wait for and ended with 0, under a line that began FAIL: verify.sh, which
// reads the code, would have called it a pass.
//
//   const finish = endsWith({ browser, folder, ceiling: 180000, late: "the plots were not checked", close })
//   finish(0, "OK: ...")   or   finish(1, "FAIL: ...")
//
// The first verdict stands. These give one by themselves, always a FAIL and 1:
// a browser that ends before the verdict, or never starts; a promise nobody
// caught; an error thrown where nothing catches it; and the ceiling. The code is
// set before anything else is done, so nothing after it - the browser's ending,
// the folder's removal, Node running dry - can change it.
//
// PLANTOIR_CHECK_CEILING_MS shortens the ceiling, for test_verdict.mjs.
// No packages; Node 22.

import { rmSync } from "node:fs"

// How long a browser is given to end once it is asked to.
const ENDING_MS = 5000

export function endsWith({ browser, folder, ceiling, late, close = () => {} }) {
  let finished = false
  const gone = () => browser.pid === undefined || browser.exitCode !== null || browser.signalCode !== null
  const finish = (code, message) => {
    if (finished) return
    finished = true
    process.exitCode = code
    console.log(message)
    const leave = () => {
      // The browser may still be letting go of its profile folder: a folder
      // left behind must never change the verdict.
      try {
        rmSync(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 })
      } catch (error) {
        console.log(`(the check's own folder could not be removed: ${error.code ?? error})`)
      }
      process.exit(code)
    }
    if (gone()) return leave()
    browser.once("exit", leave)
    setTimeout(() => {
      browser.kill("SIGKILL")
      leave()
    }, ENDING_MS)
    browser.kill()
    void close()
  }
  const most = Number(process.env.PLANTOIR_CHECK_CEILING_MS) || ceiling
  setTimeout(() => finish(1, `FAIL: ${late} within ${most / 1000} s`), most)
  browser.once("error", (error) => finish(1, `FAIL: the browser could not be started: ${error.message}`))
  browser.once("exit", (code, signal) => finish(1, `FAIL: the browser ended before the check did (${signal ?? `exit ${code}`})`))
  process.on("unhandledRejection", (error) => finish(1, "FAIL: " + (error?.stack ?? error)))
  process.on("uncaughtException", (error) => finish(1, "FAIL: " + (error?.stack ?? error)))
  return finish
}
