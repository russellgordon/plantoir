// Tests for browser-checks/lib/real_press.mjs (#761), in a real Chrome: the
// press reaches a control a pointer can reach, and is refused, with nothing
// pressed, for one it cannot - each of which a scripted .click() presses all
// the same, which is what the last column shows.
//
//   node browser-checks/lib/test_real_press.mjs <chrome>
//
// Without a Chrome for Testing it says SKIP and exits 0.

import { existsSync, mkdtempSync, rmSync } from "node:fs"
import { tmpdir } from "node:os"
import { join } from "node:path"
import { spawnBrowser } from "./own_processes.mjs"
import { realPointer } from "./real_press.mjs"

const chromePath = process.argv[2] ?? process.env.PLANTOIR_CHROME
if (!chromePath || !existsSync(chromePath)) {
  console.log("SKIP a real press in a real Chrome: no Chrome for Testing given")
  process.exit(0)
}

const PAGE = `<!doctype html><style>
  body { margin: 0; height: 5000px }
  button { position: absolute; left: 100px; width: 120px; height: 40px }
  .cover { position: absolute; left: 90px; width: 200px; height: 60px }
  #far { top: 4000px } #under { top: 200px } #over { top: 190px }
  #hovered { top: 400px } #hovered-cover { top: 390px; display: none }
  body:has(#hovered:hover) #hovered-cover, #hovered-cover:hover { display: block }
  #half { top: 500px } #half-cover { top: 490px; left: 130px }
  #clear { top: 1000px; opacity: 0 } #faded { opacity: 0 } #in-faded { top: 1100px } #unseen { top: 1200px; visibility: hidden }
  #appears { top: 1300px; opacity: 0; transition: opacity .3s linear .2s } #appears:hover { opacity: 1 }
  #in-grey { top: 1400px }
  #grey { top: 600px } #flat { top: 700px; display: none }
  #off { left: -500px; top: 800px }
  #slides { top: 900px; transition: left .4s linear } #slides.gone { left: 600px }
</style>
<button id="far"><span>far down</span></button>
<button id="under">under</button><div id="over" class="cover"></div>
<button id="hovered">hovered</button><div id="hovered-cover" class="cover"></div>
<button id="half">half</button><div id="half-cover" class="cover"></div>
<button id="clear">clear</button><div id="faded"><p><button id="in-faded">in-faded</button></p></div><button id="unseen">unseen</button>
<button id="appears">appears</button><fieldset disabled><button id="in-grey">in-grey</button></fieldset>
<button id="grey" disabled>grey</button><button id="flat">flat</button>
<button id="off">off</button><button id="slides">slides</button>
<script>
  window.pressed = []
  for (const button of document.querySelectorAll("button")) button.addEventListener("click", (event) => window.pressed.push(button.id + (event.isTrusted ? ", by a pointer" : ", by a script")))
</script>`

const work = mkdtempSync(join(tmpdir(), "plantoir-real-press-"))
const chrome = spawnBrowser(chromePath, ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${join(work, "profile")}`,
  "--no-first-run", "--no-default-browser-check", "--use-mock-keychain", "--password-store=basic", "--window-size=1000,800", "about:blank"],
  { stdio: ["ignore", "ignore", "pipe"] })
const finish = (code) => {
  chrome.once("exit", () => { rmSync(work, { recursive: true, force: true }); process.exit(code) })
  chrome.kill()
}
const timer = setTimeout(() => { console.log("FAIL: not finished within 60 s"); finish(1) }, 60000)

try {
  const port = await new Promise((resolve) => {
    let said = ""
    chrome.stderr.on("data", (chunk) => {
      said += chunk
      const found = /DevTools listening on ws:\/\/[^:]+:(\d+)/.exec(said)
      if (found) resolve(found[1])
    })
  })
  const target = await (await fetch(`http://127.0.0.1:${port}/json/new?about:blank`, { method: "PUT" })).json()
  const socket = new WebSocket(target.webSocketDebuggerUrl)
  await new Promise((resolve) => { socket.onopen = resolve })
  let id = 0
  const waiting = new Map()
  socket.onmessage = (event) => {
    const message = JSON.parse(event.data)
    waiting.get(message.id)?.(message.result ?? { error: message.error })
    waiting.delete(message.id)
  }
  const send = (method, params = {}) => new Promise((resolve) => { id += 1; waiting.set(id, resolve); socket.send(JSON.stringify({ id, method, params })) })
  const evaluate = async (expression) => {
    const answer = await send("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true })
    if (answer.exceptionDetails) throw new Error("in the page: " + JSON.stringify(answer.exceptionDetails).slice(0, 400))
    return answer.result?.value
  }
  await evaluate(`document.open(); document.write(${JSON.stringify(PAGE)}); document.close()`)
  const pointer = realPointer({ send, evaluate })
  const problems = []

  // What each press comes to: null when it reached the control, or a piece
  // of what the refusal must say.
  const CASES = [
    ["far", null], ["slides", null], ["appears", null],
    ["clear", "cannot be seen"], ["in-faded", "cannot be seen"], ["unseen", "cannot be seen"], ["in-grey", "is greyed out"],
    ["under", "hits div.cover"], ["hovered", "hits div.cover"],
    ["grey", "is greyed out"], ["flat", "is on the page but not drawn"],
    ["off", "hits nothing"], ["not-there", "is not on the page"],
  ]
  for (const [name, refusal] of CASES) {
    const node = `document.getElementById(${JSON.stringify(name)})`
    await evaluate("window.pressed = []; true")
    if (name === "slides") await evaluate(`${node}.classList.add("gone"); true`)
    let said = null
    try { await pointer.press(node, `the ${name} button`) } catch (error) { said = error.message }
    const pressed = await evaluate("window.pressed")
    if (refusal === null) {
      if (said !== null || JSON.stringify(pressed) !== JSON.stringify([`${name}, by a pointer`])) problems.push(`${name}: ${said ?? "no refusal"}, pressed ${JSON.stringify(pressed)}; it should be pressed once by the pointer`)
    } else {
      if (said === null || !said.includes(refusal) || !said.includes(`the ${name} button`)) problems.push(`${name}: said ${JSON.stringify(said)}, expected it to say ${JSON.stringify(refusal)}`)
      if (pressed.length > 0) problems.push(`${name}: refused, and yet pressed ${JSON.stringify(pressed)}`)
    }
  }

  // The must-fail: the shortcut this replaces presses a covered button.
  await evaluate(`window.pressed = []; document.getElementById("under").click(); true`)
  if (JSON.stringify(await evaluate("window.pressed")) !== '["under, by a script"]') problems.push("a scripted .click() did not press the covered button, so these cases prove nothing")

  // onPress is read after the aim and before the press.
  await evaluate("window.pressed = []; true")
  await pointer.press(`document.getElementById("far")`, "the far button", { onPress: `window.pressed.push("stamped")` })
  if (JSON.stringify(await evaluate("window.pressed")) !== '["stamped","far, by a pointer"]') problems.push("onPress did not run once, just before the press")

  // Near its left edge, with Option held: a button covered from its middle
  // on is reached there, and refused at its centre.
  await evaluate(`window.pressed = []; document.getElementById("half").addEventListener("click", (event) => window.pressed.push([event.altKey, event.offsetX < 10])); true`)
  let halfSaid = null
  try { await pointer.press(`document.getElementById("half")`, "the half button") } catch (error) { halfSaid = error.message }
  if (!halfSaid?.includes("hits div.cover")) problems.push(`half: at its centre, said ${JSON.stringify(halfSaid)}`)
  await pointer.press(`document.getElementById("half")`, "the half button", { fromLeft: 4, modifiers: 1 })
  if (JSON.stringify(await evaluate("window.pressed")) !== '["half, by a pointer",[true,true]]') problems.push(`half: pressed ${JSON.stringify(await evaluate("window.pressed"))}, not once at its left end with Option`)

  // A greyed control, pressed on purpose: no refusal, and nothing comes of it.
  await evaluate("window.pressed = []; true")
  await pointer.press(`document.getElementById("grey")`, "the grey button", { greyed: true })
  if ((await evaluate("window.pressed")).length > 0) problems.push("a greyed button, pressed on purpose, answered")

  clearTimeout(timer)
  console.log(problems.length === 0 ? `OK: ${CASES.length} controls, pressed or refused as a pointer would find them` : "FAIL: " + problems.join("\n  "))
  finish(problems.length === 0 ? 0 : 1)
} catch (error) {
  console.log("FAIL: " + (error?.stack ?? error))
  finish(1)
}
