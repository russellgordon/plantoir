// Tests for lib/this_deploy.mjs (#597), against a stand-in host on 127.0.0.1
// that answers plain addresses from saved copies. Run by test_rendered_lib.py.
import { createServer } from "node:http"
import { judgeThisDeploy, pastSavedCopies, saidOfThisDeploy } from "./this_deploy.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${JSON.stringify(detail)})`}`)
  if (!good) failures += 1
}

const inDeploy = new Set(["/", "/index.css"])
const savedCopies = new Set(["/", "/index.css", "/static/mermaid/mermaid.mjs"])
// A copy is saved by its whole address, question included, as Cloudflare does.
const host = createServer((request, response) => {
  const path = request.url.split("?")[0]
  const saved = savedCopies.has(request.url)
  if (!saved && inDeploy.has(path)) savedCopies.add(request.url)
  response.statusCode = saved || inDeploy.has(path) ? 200 : 404
  response.end("x")
})
await new Promise((resolve) => host.listen(0, "127.0.0.1", resolve))
const origin = `http://127.0.0.1:${host.address().port}`

const first = pastSavedCopies(origin + "/a?b=1#c")
expect("a question already in the address is kept, and a fragment is not sent", first.startsWith(origin + "/a?b=1&plantoir-check=") && !first.includes("#"), first)
expect("no two askings are the same address", first !== pastSavedCopies(origin + "/a?b=1#c"), first)

const whole = await judgeThisDeploy([origin + "/", origin + "/index.css", origin + "/index.css#x", "https://elsewhere.example/x.js"], origin)
expect("a whole deploy passes, and another host is never asked", saidOfThisDeploy(whole).ok !== undefined && whole.savedOnly.length === 0 && whole.nowhere.length === 0, whole)

const broken = await judgeThisDeploy([origin + "/", origin + "/static/mermaid/mermaid.mjs"], origin)
const said = saidOfThisDeploy(broken)
expect("a file missing from the deploy fails though a saved copy answers", said.fail?.includes(`${origin}/static/mermaid/mermaid.mjs (404)`) === true, said)

inDeploy.delete("/index.css")
const later = await judgeThisDeploy([origin + "/index.css"], origin)
expect("a file taken away by a later deploy fails, though the same check asked for it before", later.savedOnly.length === 1, later)

const gone = await judgeThisDeploy([origin + "/", origin + "/nowhere.js"], origin)
expect("a file neither serves is left to the rows, and said", gone.savedOnly.length === 0 && saidOfThisDeploy(gone).ok?.includes("/nowhere.js") === true, gone)

expect("nothing asked is a failure, never a pass", saidOfThisDeploy(await judgeThisDeploy([], origin)).fail !== undefined, "")

const silent = await judgeThisDeploy(["https://a.example/x"], "https://a.example", async (address) => address.includes("plantoir-check") ? 0 : 200)
expect("no answer past the saved copy is a failure", saidOfThisDeploy(silent).fail?.includes("no answer") === true, silent)

host.close()
host.closeAllConnections()
process.exit(failures === 0 ? 0 : 1)
