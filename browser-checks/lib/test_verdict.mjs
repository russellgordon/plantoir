// The four checks that end through verdict.mjs, each given a browser that is
// no use to it: every one must say FAIL and exit 1, and soon (#1093).
//
//   node browser-checks/lib/test_verdict.mjs
//
// The stand-ins are small shell scripts, so no Chrome is needed: one that is
// not there, one that ends at once badly and one that ends at once well, one
// killed after a second, one that names a door nobody answers (a promise
// refused), and one that says nothing until the ceiling and ignores being asked
// to end.

import { spawnSync } from "node:child_process"
import { chmodSync, mkdtempSync, rmSync, writeFileSync } from "node:fs"
import { tmpdir } from "node:os"
import { dirname, join } from "node:path"
import { fileURLToPath } from "node:url"

const CHECKS = join(dirname(fileURLToPath(import.meta.url)), "..")
const folder = mkdtempSync(join(tmpdir(), "plantoir-verdict-test-"))
const NOBODY = "http://127.0.0.1:9/Page.html"
const checks = { "plots_draw.mjs": [folder], "print_plain_page.mjs": [NOBODY], "print_handout.mjs": [NOBODY],
  "geogebra_second_tap.mjs": [folder, "/a.html", "/b.html"] }
const standIns = {
  "is not there": null,
  "ends at once with 1": "exit 1",
  "ends at once with 0": "exit 0",
  "is killed after a second": "sleep 1; kill -9 $$",
  "names a door nobody answers": "echo 'DevTools listening on ws://127.0.0.1:9/devtools/browser/x' >&2; exec sleep 60",
  "says nothing and will not end": "trap '' TERM; while :; do sleep 1; done",
}

let failed = 0
let number = 0
for (const [what, script] of Object.entries(standIns)) {
  number += 1
  const browser = join(folder, `stand-in-${number}`)
  if (script !== null) {
    writeFileSync(browser, `#!/bin/sh\n${script}\n`)
    chmodSync(browser, 0o755)
  }
  for (const [check, given] of Object.entries(checks)) {
    const from = performance.now()
    const ran = spawnSync(process.execPath, [join(CHECKS, check), browser, ...given], {
      encoding: "utf-8", timeout: 30000, env: { ...process.env, PLANTOIR_CHECK_CEILING_MS: "4000" },
    })
    const took = ((performance.now() - from) / 1000).toFixed(1)
    const verdicts = ran.stdout.split("\n").filter((line) => /^(OK|FAIL)/.test(line))
    if (ran.status === 1 && verdicts.length === 1 && verdicts[0].startsWith("FAIL: ")) console.log(`OK: ${check}, a browser that ${what}: exit 1 in ${took} s, ${verdicts[0].slice(0, 90)}`)
    else {
      failed += 1
      console.log(`FAIL: ${check}, a browser that ${what}: exit ${ran.status} after ${took} s, having said ${JSON.stringify(ran.stdout.slice(0, 200))}`)
    }
  }
}
rmSync(folder, { recursive: true, force: true })
console.log(failed === 0 ? "ALL OK" : `${failed} FAILED`)
process.exit(failed === 0 ? 0 : 1)
