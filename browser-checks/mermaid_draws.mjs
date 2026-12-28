// Draws a page's Mermaid diagrams in headless Chrome for Testing under the
// Content-Security-Policy a Netlify publish would send (#594).
//
// The policy that keeps Netlify's ad badge off (scripts/netlify_badge.py)
// once refused the engine, which Quartz imported from cdnjs, so on every
// Netlify site every diagram stayed as its source text while the same page on
// Cloudflare (no policy) drew it. Since #566 the engine is the site's own
// file (static/mermaid/), and this proves that too. It serves the built site
// over a local server that sends, on every response, the exact policy line
// write_netlify_headers_file wrote into the site's own _headers - read from
// that file, so it tests the policy the deploy would send, not a copy - and
// checks:
//
// 1. every code.mermaid on the page ends up with a drawn svg (Quartz's
//    loader puts it inside the diagram's container);
// 2. no request was blocked by the policy (Network.loadingFailed with
//    blockedReason "csp");
// 3. the engine came from the site itself, and no script came from any other
//    host. The browser is given no way to another host, so this needs no
//    network and is never a skip.
//
// Kept OUT of scripts/ for the reason print_handout.mjs is: it needs a
// browser on the Mac, not the image. No packages: Node 22's own WebSocket.
//
//   node browser-checks/mermaid_draws.mjs <chrome> <site folder> <page path>

import { createServer } from "node:http"
import { mkdtempSync, readFileSync, rmSync, statSync } from "node:fs"
import { tmpdir } from "node:os"
import { extname, join, normalize } from "node:path"
import { spawnBrowser } from "./lib/own_processes.mjs"

const [chromePath, siteFolder, pagePath] = process.argv.slice(2)
if (!chromePath || !siteFolder || !pagePath) {
  console.error("usage: node mermaid_draws.mjs <chrome> <site folder> <page path>")
  process.exit(2)
}

// The policy line from the block write_netlify_headers_file writes: `/*`,
// then `  Content-Security-Policy: script-src 'self' 'unsafe-eval' ...`.
function policyFromHeadersFile() {
  let text
  try {
    text = readFileSync(join(siteFolder, "_headers"), "utf-8")
  } catch {
    return null
  }
  const lines = text.split("\n")
  const found = []
  // The site-wide rule's only: a site with a simulation has a second one, for
  // static/phet/ alone (#1230).
  let path = ""
  for (let index = 1; index < lines.length; index += 1) {
    const line = lines[index]
    if (line.startsWith("/")) path = line.trim()
    const match = /^\s+Content-Security-Policy:\s*(script-src 'self' 'unsafe-eval'.*)$/.exec(line)
    if (match && path === "/*") found.push(match[1].trim())
  }
  return found.length === 1 ? found[0] : null
}

const POLICY = policyFromHeadersFile()
if (POLICY === null) {
  console.log(`FAIL: ${join(siteFolder, "_headers")} has no single ad-badge policy line - run write_netlify_headers_file on the site first`)
  process.exit(1)
}

const ENGINE = "/static/mermaid/mermaid.min.js"
try {
  statSync(join(siteFolder, ENGINE))
} catch {
  console.log(`FAIL: the site carries no ${ENGINE}: a page with a diagram would show its text`)
  process.exit(1)
}

const TYPES = {
  ".html": "text/html; charset=utf-8", ".css": "text/css", ".js": "text/javascript", ".mjs": "text/javascript",
  ".json": "application/json", ".wasm": "application/wasm", ".svg": "image/svg+xml",
  ".png": "image/png", ".ico": "image/x-icon", ".woff2": "font/woff2", ".xml": "application/xml", ".txt": "text/plain",
}

const server = createServer((request, response) => {
  let path = decodeURIComponent(new URL(request.url, "http://x").pathname)
  if (path.endsWith("/")) path += "index.html"
  let file = normalize(join(siteFolder, path))
  if (!file.startsWith(normalize(siteFolder))) {
    response.writeHead(403).end()
    return
  }
  try {
    if (statSync(file).isDirectory()) file = join(file, "index.html")
  } catch {
    file = file + ".html"
  }
  const headers = {
    "Content-Type": TYPES[extname(file)] ?? "application/octet-stream",
    "Cache-Control": "no-cache",
    "Content-Security-Policy": POLICY,
  }
  try {
    const body = readFileSync(file)
    response.writeHead(200, headers)
    response.end(request.method === "HEAD" ? undefined : body)
  } catch {
    response.writeHead(404, headers).end("not found")
  }
})
await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve))
const pageUrl = `http://127.0.0.1:${server.address().port}${pagePath.startsWith("/") ? "" : "/"}${pagePath}`

const work = mkdtempSync(join(tmpdir(), "plantoir-mermaid-check-"))
const chrome = spawnBrowser(chromePath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--window-size=1512,900",
  "--use-mock-keychain", "--password-store=basic",
  "--disable-background-timer-throttling", "--disable-renderer-backgrounding",
  "--disable-backgrounding-occluded-windows", "--hide-scrollbars", "--mute-audio",
  "--host-resolver-rules=MAP * ~NOTFOUND , EXCLUDE 127.0.0.1",
  "about:blank",
], { stdio: ["ignore", "ignore", "pipe"] })

function finish(code, message) {
  console.log(message)
  chrome.kill()
  server.close()
  setTimeout(() => {
    rmSync(work, { recursive: true, force: true })
    process.exit(code)
  }, 300)
}

const timer = setTimeout(() => finish(1, "FAIL: the diagrams were not checked within 90 s"), 90000)
const pause = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds))

const COUNT = `({
  diagrams: document.querySelectorAll("code.mermaid").length,
  drawn: document.querySelectorAll("code.mermaid svg, #mermaid-container svg, .mermaid svg").length,
})`

let buffered = ""
chrome.stderr.on("data", (chunk) => {
  connect(chunk).catch((error) => finish(1, "FAIL: could not drive the browser: " + error))
})

async function connect(chunk) {
  if (buffered === null) return
  buffered += chunk.toString()
  const found = /DevTools listening on (ws:\/\/[^\s]+)/.exec(buffered)
  if (!found) return
  buffered = null
  const port = new URL(found[1]).port
  const created = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(created.webSocketDebuggerUrl)
  let id = 0
  const waiting = new Map()
  const send = (method, params = {}) => new Promise((resolve) => {
    id += 1
    waiting.set(id, resolve)
    socket.send(JSON.stringify({ id, method, params }))
  })
  const blocked = []
  const scripts = []
  const requested = new Map()
  let documentPolicy = null
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data)
    if (message.id && waiting.has(message.id)) {
      waiting.get(message.id)(message.result ?? message.error)
      waiting.delete(message.id)
      return
    }
    if (message.method === "Network.requestWillBeSent") {
      requested.set(message.params.requestId, message.params.request.url)
      if (message.params.type === "Script") scripts.push(message.params.request.url)
    }
    if (message.method === "Network.responseReceived" && message.params.type === "Document") {
      const headers = message.params.response.headers ?? {}
      for (const name of Object.keys(headers)) {
        if (name.toLowerCase() === "content-security-policy") documentPolicy = headers[name]
      }
    }
    if (message.method === "Network.loadingFailed" && message.params.blockedReason === "csp") {
      blocked.push(requested.get(message.params.requestId) ?? message.params.requestId)
    }
  }
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    return answer?.result?.value
  }

  socket.onopen = async () => {
    await send("Network.enable")
    await send("Page.enable")
    await send("Network.setCacheDisabled", { cacheDisabled: true })
    await send("Page.navigate", { url: pageUrl })
    let seen = { diagrams: 0, drawn: 0 }
    for (let tries = 0; tries < 120; tries += 1) {
      await pause(250)
      if ((await evaluate("document.readyState")) !== "complete") continue
      seen = (await evaluate(COUNT)) ?? seen
      if (seen.diagrams > 0 && seen.drawn >= seen.diagrams) break
      if (blocked.length > 0 && tries > 20) break
    }
    clearTimeout(timer)
    const problems = []
    if (documentPolicy !== POLICY) problems.push(`the page was not served under the policy from _headers (it carried ${JSON.stringify(documentPolicy)}) - the check would prove nothing`)
    if (seen.diagrams === 0) problems.push("no code.mermaid on the page - the check would prove nothing")
    else if (seen.drawn < seen.diagrams) problems.push(`${seen.drawn} of ${seen.diagrams} diagrams drawn`)
    for (const url of blocked) problems.push(`the policy blocked ${url} (blocked=csp)`)
    const ownAddress = new URL(pageUrl).origin
    if (!scripts.includes(ownAddress + ENGINE)) problems.push(`the page did not ask the site for ${ENGINE}`)
    for (const url of scripts) if (!url.startsWith(ownAddress + "/")) problems.push(`a script was asked of another website: ${url}`)
    const summary = `${seen.drawn} of ${seen.diagrams} diagrams drawn, ${blocked.length} requests blocked by the policy`
    if (problems.length > 0) return finish(1, "FAIL: " + summary + "\n" + problems.join("\n"))
    finish(0, `OK: ${summary}, with the site's own engine and no other website to ask, under the policy _headers carries`)
  }
}
