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

const given = (...addresses) => new Map(addresses.map((address) => [address, true]))
const onlyAskedFor = (...addresses) => new Map(addresses.map((address) => [address, false]))

const first = pastSavedCopies(origin + "/a?b=1#c")
expect("a question already in the address is kept, and a fragment is not sent", first.startsWith(origin + "/a?b=1&plantoir-check=") && !first.includes("#"), first)
expect("no two askings are the same address", first !== pastSavedCopies(origin + "/a?b=1#c"), first)

const whole = await judgeThisDeploy(given(origin + "/", origin + "/index.css", "https://elsewhere.example/x.js"), origin)
expect("a whole deploy passes, and another host is never asked", saidOfThisDeploy(whole).ok !== undefined && whole.missing.length === 0 && whole.nowhere.length === 0, whole)

const broken = await judgeThisDeploy(onlyAskedFor(origin + "/", origin + "/static/mermaid/mermaid.mjs"), origin)
const said = saidOfThisDeploy(broken)
expect("a file missing from the deploy fails though a saved copy answers", said.fail?.includes(`${origin}/static/mermaid/mermaid.mjs (404)`) === true, said)

inDeploy.delete("/index.css")
const later = await judgeThisDeploy(onlyAskedFor(origin + "/index.css"), origin)
expect("a file taken away by a later deploy fails, though the same check asked for it before", later.missing.length === 1, later)

const gone = await judgeThisDeploy(onlyAskedFor(origin + "/", origin + "/nowhere.js"), origin)
expect("a file neither serves is left to the rows, and said", gone.missing.length === 0 && saidOfThisDeploy(gone).ok?.includes("/nowhere.js") === true, gone)

expect("nothing asked is a failure, never a pass", saidOfThisDeploy(await judgeThisDeploy(new Map(), origin)).fail !== undefined, "")

const vanished = await judgeThisDeploy(given(origin + "/vanished.js"), origin)
expect("a file a browser was given, whose saved copy is gone since, still fails", vanished.missing.length === 1 && saidOfThisDeploy(vanished).fail?.includes("/vanished.js (404)") === true, vanished)

// A host whose first answers past the saved copy are these, then 200 for ever.
const oneFile = async (...answers) => saidOfThisDeploy(await judgeThisDeploy(given("https://a.example/x"), "https://a.example", async (address) => address.includes("plantoir-check") ? answers.shift() ?? 200 : 200))
for (const [status, words] of [[0, "no answer"], [429, "429"], [503, "503"]]) {
  const twice = await oneFile(status, status)
  expect(`${words} twice could not be judged: a failure, never called missing`, twice.fail?.includes(`could not be judged`) === true && twice.fail.includes(`(${words})`) && !twice.fail.includes("not in this deploy"), twice)
  const once = await oneFile(status)
  expect(`${words} once is asked again, and the file passes`, once.ok !== undefined, once)
}

// A file the deploy lacks, which a page asked for and no browser was seen to be
// given, at a plain address whose first answers are these, then 200 for ever.
const plainSays = async (...answers) => saidOfThisDeploy(await judgeThisDeploy(onlyAskedFor("https://a.example/x"), "https://a.example", async (address) => address.includes("plantoir-check") ? 404 : answers.shift() ?? 200))
for (const [status, words] of [[0, "no answer"], [429, "429"], [503, "503"]]) {
  const twice = await plainSays(status, status)
  expect(`${words} twice at the plain address could not be judged: a failure`, twice.fail?.includes("could not be judged") === true && twice.fail.includes(`(${words})`), twice)
  const once = await plainSays(status)
  expect(`${words} once at the plain address is asked again, and the file is missing`, once.fail?.includes("not in this deploy") === true, once)
}

host.close()
host.closeAllConnections()
process.exit(failures === 0 ? 0 : 1)
