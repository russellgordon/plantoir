// A picture shown smaller than it really is opens larger, over the page
// (#1060), pressed for real with a pointer and with the keyboard, in headless
// Chrome (Edge on Windows) AND Playwright's WebKit (Safari's engine), against
// a server this check starts itself.
//
// The page is the one browser-checks/lib/plant_enlarger.py plants. What is
// held, in each engine:
//
//  * a picture shown smaller than it is has the magnifying-glass pointer and
//    a name; the width typed for it is still its width on the page; a small
//    picture, an icon in a sentence, one shown nearly at its own size, and a
//    picture that is a link, are left as they were (the link is followed);
//  * a click opens it at its own size in a modal dialog named by its
//    description (a plain fixed word when it has none, another than the one
//    the picture has on the page), the keyboard on Close;
//    a double-click opens it too, and leaves it open;
//  * the page behind does not move: not as it opens (with a scroll bar that
//    takes room, too), not under the wheel, not as it closes;
//  * Escape, Close, a click on the picture and a click outside it each put it
//    away, and the keyboard is on the page's picture again;
//  * by keyboard alone: Tab reaches it, Return and Space open it, once
//    however long they are held, the arrow keys scroll it, Return on Close
//    closes it; a picture in a folded box is not a stop until it is unfolded;
//  * going to another page while it is open leaves nothing behind;
//  * a picture with a clear background keeps the page's own colour behind it,
//    light and dark; on paper nothing of it shows, and the page's pictures are
//    the size they are with scripts off, where no picture is a button.
//
// Engines come from the same places as video_players.mjs's: Playwright's
// driver and WebKit from Plantoir's browsers cache
// (./browser-checks/fetch-browsers.sh, or PLANTOIR_BROWSERS_CACHE), Chrome or
// Edge from the path given. An engine that is not there is a `SKIPPED:
// <engine>:` line, never a pass; with no engine at all the check exits 3.
//
//   node browser-checks/picture_enlarger.mjs <chrome or edge> <site folder>
//
// Prints `OK: ...` first on a pass, then `ENGINES: <the engines that ran>`.

import { existsSync, readFileSync } from "node:fs"
import { createRequire } from "node:module"
import { homedir } from "node:os"
import { join } from "node:path"
import { startSiteServer } from "./lib/site_server.mjs"

const [chromePath, siteFolder] = process.argv.slice(2)
if (!siteFolder) {
  console.error("usage: node picture_enlarger.mjs <chrome or edge> <site folder>")
  process.exit(2)
}
const CACHE = join(process.env.PLANTOIR_BROWSERS_CACHE ?? join(homedir(), "Library", "Caches", "Plantoir-dev", "browsers"), "playwright")
const PAGE = "/Picture-Enlarger-Fixture"
const TARGET = "/Picture-Enlarger-Target"
const LARGE = "The whole window"
const MIDDLING = "plantoir-enlarger-middling.png"
// The words, from where the site takes them.
const WORDS = JSON.parse(readFileSync(new URL("../contracts/shared-rules.json", import.meta.url), "utf-8")).pictureEnlarger?.words
  ?? { close: "Close", enlarge: "Enlarge picture", noDescription: "Picture" }
const QUICKLY = { timeout: 5000 }

// { chromium, webkit }: each { type, launch } or null, with why one is missing.
function loadEngines() {
  const missing = {}
  const engines = { chromium: null, webkit: null }
  process.env.PLAYWRIGHT_BROWSERS_PATH = join(CACHE, "engines")
  let playwright = null
  try {
    const require = createRequire(join(CACHE, "package.json"))
    playwright = require("playwright-core")
    const wanted = JSON.parse(readFileSync(new URL("./package-lock.json", import.meta.url), "utf-8")).packages["node_modules/playwright-core"].version
    const got = require("playwright-core/package.json").version
    if (got !== wanted) {
      const why = `the cache holds Playwright ${got}, the lockfile pins ${wanted} (run ./browser-checks/fetch-browsers.sh)`
      return { engines, missing: { chromium: why, webkit: why } }
    }
  } catch {
    const why = `no Playwright driver in ${CACHE} (run ./browser-checks/fetch-browsers.sh)`
    return { engines, missing: { chromium: why, webkit: why } }
  }
  if (chromePath && existsSync(chromePath)) {
    // Scroll bars shown, taking room as they do on Windows: a page that
    // shifts when its scroll bar goes is one of the faults looked for.
    engines.chromium = { type: playwright.chromium, launch: { executablePath: chromePath, args: ["--mute-audio"], ignoreDefaultArgs: ["--hide-scrollbars"] } }
  } else {
    missing.chromium = "no Chrome for Testing or Edge at the path given (set PLANTOIR_CHROME; documentation/06-quartz-customizations.md F7)"
  }
  const webkitPath = playwright.webkit.executablePath()
  if (existsSync(webkitPath)) engines.webkit = { type: playwright.webkit, launch: {} }
  else missing.webkit = `Safari's engine is not in ${join(CACHE, "engines")} (run ./browser-checks/fetch-browsers.sh)`
  return { engines, missing }
}

const pictureNamed = (page, file, nth = 0) => page.locator(`article img[src$="${file}"]`).nth(nth)

// Where the page is and what is on it, as numbers that must not change.
const pageAt = (page) => page.evaluate(() => {
  const boxes = []
  for (const element of document.querySelectorAll("article p, article img, .left.sidebar, .right.sidebar")) {
    const box = element.getBoundingClientRect()
    boxes.push([box.left, box.top, box.width, box.height].map((value) => Math.round(value * 10) / 10).join(","))
  }
  return JSON.stringify({ x: scrollX, y: scrollY, boxes })
})

// The site and the arrow keys scroll smoothly, so the next step waits until
// the page and an open view have stood still for ten frames.
const atRest = (page) => page.evaluate(() => new Promise((done) => {
  let last = ""
  let still = 0
  const look = () => {
    const view = document.querySelector("dialog[open]")
    const now = [scrollY, view?.scrollLeft, view?.scrollTop].join()
    still = now === last ? still + 1 : 0
    last = now
    if (still >= 10) done()
    else requestAnimationFrame(look)
  }
  look()
}))

const viewState = (page) => page.evaluate(() => {
  const views = [...document.querySelectorAll("dialog")].filter((dialog) => dialog.open)
  if (views.length !== 1) return { open: views.length }
  const view = views[0]
  const picture = view.querySelector("img")
  const box = picture.getBoundingClientRect()
  return {
    open: 1,
    modal: view.matches(":modal"),
    label: view.getAttribute("aria-label"),
    focus: document.activeElement?.textContent?.trim(),
    width: Math.round(box.width),
    natural: picture.naturalWidth,
    left: view.scrollLeft,
    top: view.scrollTop,
    behind: getComputedStyle(picture).backgroundColor,
    pageColour: getComputedStyle(document.body).backgroundColor,
  }
})

async function runEngine(name, engine, base) {
  const problems = []
  const check = (holds, words) => { if (!holds) problems.push(words) }
  const browser = await engine.type.launch({ headless: true, ...engine.launch })
  try {
    const context = await browser.newContext({ viewport: { width: 1300, height: 900 }, colorScheme: "light" })
    await context.route("**/*", (route) =>
      new URL(route.request().url()).origin === base ? route.continue() : route.abort("blockedbyclient"))
    const page = await context.newPage()
    page.setDefaultTimeout(15000)
    await page.goto(base + PAGE, { waitUntil: "load", timeout: 60000 })
    const large = pictureNamed(page, "plantoir-enlarger-large.png")
    const middling = pictureNamed(page, MIDDLING)
    const small = pictureNamed(page, "plantoir-enlarger-small.png")
    const linked = page.locator("article a img")

    // The page as a visitor finds it.
    await large.scrollIntoViewIfNeeded()
    const cursor = await page.waitForFunction(() => {
      const picture = document.querySelector('article img[src$="plantoir-enlarger-large.png"]')
      return picture.naturalWidth > 0 && getComputedStyle(picture).cursor === "zoom-in"
    }, null, QUICKLY).then(() => true, () => false)
    if (!cursor) return { name, problems: ["a picture shown smaller than it is has no magnifying-glass pointer: nothing opens it"] }
    const button = page.getByRole("button", { name: LARGE, exact: true })
    check(await button.count() === 1, "a screen reader is not told that the picture opens, by its own description")
    await middling.scrollIntoViewIfNeeded()
    check(await page.getByRole("button", { name: WORDS.enlarge, exact: true }).waitFor(QUICKLY).then(() => true, () => false),
      `a picture with no description is not named "${WORDS.enlarge}" on the page`)
    await large.scrollIntoViewIfNeeded()
    check((await large.boundingBox()).width === 600, `the picture typed 600 wide is ${(await large.boundingBox()).width} on the page`)
    check((await middling.boundingBox()).width === 400, `the picture typed 400 wide is ${(await middling.boundingBox()).width} on the page`)
    for (const [which, picture] of [["a small picture shown whole", small], ["a picture that is a link", linked],
      ["an icon in a sentence", pictureNamed(page, "plantoir-enlarger-icon.png")], ["a picture shown at nearly its own size", pictureNamed(page, "plantoir-enlarger-nearly.png")]]) {
      const marks = await picture.evaluate((image) => [image.getAttribute("role"), image.getAttribute("tabindex"), getComputedStyle(image).cursor])
      check(marks[0] === null && marks[1] === null && marks[2] !== "zoom-in", `${which} is offered to be enlarged`)
    }

    const isOpen = async (how, label, width) => {
      const state = await viewState(page)
      if (state.open !== 1) { problems.push(`${how} did not open the picture`); return null }
      check(state.modal, `${how}: the view is not modal`)
      check(state.label === label, `${how}: the view is named "${state.label}", not "${label}"`)
      check(state.focus === WORDS.close, `${how}: the keyboard is on "${state.focus}", not on Close`)
      check(state.natural === width && state.width === width, `${how}: the picture is ${state.width} wide in the view, not its own ${width}`)
      return state
    }
    // Put away, the page exactly where it was, the keyboard on the picture.
    const isPutAway = async (how, picture, before) => {
      const gone = await page.waitForFunction(() => document.querySelector("dialog.plantoir-picture-view") === null, null, QUICKLY).then(() => true, () => false)
      if (!gone) { problems.push(`${how} did not put the picture away`); await page.reload({ waitUntil: "load" }); return }
      check(await picture.evaluate((image) => document.activeElement === image), `${how}: the keyboard is not back on the picture`)
      check(await pageAt(page) === before, `${how}: the page is not where it was`)
    }
    const press = (picture, options = {}) => picture.click({ ...QUICKLY, ...options })

    // With the pointer. The wheel, on a view that scrolls and on one that
    // cannot, moves nothing behind.
    await atRest(page)
    let before = await pageAt(page)
    await press(large)
    if (await isOpen("a click", LARGE, 2800) !== null) {
      check(await pageAt(page) === before, "the page moved as the picture opened")
      await page.mouse.move(600, 500)
      await page.mouse.wheel(0, 400)
      await page.waitForFunction(() => document.querySelector("dialog[open]").scrollTop > 0, null, QUICKLY)
        .catch(() => problems.push("the wheel does not scroll a picture larger than the window"))
      await page.mouse.wheel(0, 4000)
      await page.mouse.wheel(0, 4000)
      const closeBox = await page.getByRole("button", { name: WORDS.close, exact: true }).boundingBox()
      check(closeBox.x >= 0 && closeBox.y >= 0 && closeBox.x + closeBox.width <= 1300 && closeBox.y + closeBox.height <= 900,
        "Close is not in the window once the picture is scrolled")
      check(await pageAt(page) === before, "the page behind moved under the wheel")
      await page.getByRole("button", { name: WORDS.close, exact: true }).click(QUICKLY)
      await isPutAway("Close", large, before)
    }
    await press(large)
    await isOpen("a second click", LARGE, 2800)
    await page.keyboard.press("Escape")
    await isPutAway("Escape", large, before)

    await middling.scrollIntoViewIfNeeded()
    await atRest(page)
    before = await pageAt(page)
    await press(middling)
    if (await isOpen("a click on a picture with no description", WORDS.noDescription, 900) !== null) {
      await page.mouse.move(600, 500)
      await page.mouse.wheel(0, 600)
      await page.mouse.wheel(0, -1200)
      // Two frames, so a scroll the wheel started has shown itself.
      await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))))
      check(await pageAt(page) === before, "the page behind moved under the wheel, with a picture smaller than the window")
      await page.mouse.click(40, 860)
      await isPutAway("a click outside the picture", middling, before)
    }
    await press(middling)
    await page.mouse.click(650, 450)
    await isPutAway("a click on the larger picture", middling, before)
    await middling.dblclick(QUICKLY)
    await isOpen("a double-click", WORDS.noDescription, 900)
    await page.keyboard.press("Escape")
    await isPutAway("Escape after a double-click", middling, before)

    // With the keyboard alone, from the top of the page.
    await page.goto(base + PAGE, { waitUntil: "load", timeout: 60000 })
    await button.waitFor(QUICKLY)
    let reached = false
    // Once round everything the keyboard can stop at, and no fixed number: in
    // Chrome each link in the sidebar comes before the picture, and a whole
    // course has over 200 of them.
    const stops = await page.locator("a[href], button, input, select, textarea, summary, iframe, [tabindex]").count()
    for (let tabs = 0; tabs < stops + 5 && !reached; tabs += 1) {
      await page.keyboard.press("Tab")
      reached = await large.evaluate((image) => document.activeElement === image)
    }
    check(reached, `Tab never reaches the picture, in ${stops + 5} presses`)
    if (reached) {
      await large.scrollIntoViewIfNeeded()
      await atRest(page)
      before = await pageAt(page)
      await page.keyboard.press("Enter")
      if (await isOpen("Return", LARGE, 2800) !== null) {
        for (const [key, side] of [["ArrowDown", "scrollTop"], ["ArrowRight", "scrollLeft"]]) {
          // Held as a hand holds it: Safari scrolls while the key is down.
          await page.keyboard.press(key, { delay: 120 })
          await page.waitForFunction((which) => document.querySelector("dialog[open]")[which] > 0, side, QUICKLY)
            .catch(() => problems.push(`${key} does not scroll the picture`))
          await atRest(page)
        }
        await page.keyboard.press("Enter")
        await isPutAway("Return on Close", large, before)
      }
      // Return held down: Playwright sends the second and third as repeats.
      for (let times = 0; times < 3; times += 1) await page.keyboard.down("Enter")
      await page.keyboard.up("Enter")
      await isOpen("Return held down", LARGE, 2800)
      await page.keyboard.press("Escape")
      await isPutAway("Escape after Return held down", large, before)
      // Space held down opens it on release, once, as a button does.
      for (let times = 0; times < 3; times += 1) await page.keyboard.down("Space")
      check((await viewState(page)).open === 0, "Space opens the picture before it is let go")
      await page.keyboard.up("Space")
      await isOpen("Space held down", LARGE, 2800)
      await page.keyboard.press("Space")
      await isPutAway("Space on Close", large, before)
    }

    // A picture in a folded box, once it is unfolded.
    const folded = pictureNamed(page, "plantoir-enlarger-large.png", 2)
    const takesTheKeyboard = () => folded.evaluate((image) => {
      image.focus({ preventScroll: true })
      const takes = document.activeElement === image
      image.blur()
      return takes
    })
    // The picture is hidden at the end of the 0.3 s a box takes to fold, which
    // starts as the page marks the picture; so that is waited for, by name.
    await page.waitForFunction((image) => image.hasAttribute("data-pl-enlarges"), await folded.elementHandle(), QUICKLY)
      .catch(() => problems.push("a picture in a folded box is never offered to be enlarged"))
    await folded.evaluate((image) => Promise.allSettled(image.getAnimations().map((animation) => animation.finished)))
    check(!(await takesTheKeyboard()), "a picture in a folded box is a Tab stop though nobody can see it")
    await page.locator("article .callout.is-collapsible .callout-title").click(QUICKLY)
    await page.getByRole("button", { name: "A picture in a folded box", exact: true }).click(QUICKLY)
      .then(() => isOpen("a click in an unfolded box", "A picture in a folded box", 2800), () => problems.push("a picture in an unfolded box does not open"))
    await page.keyboard.press("Escape")

    // On paper, and in the dark: the site's own switch is this attribute.
    const wear = (theme) => page.evaluate((name) => document.documentElement.setAttribute("saved-theme", name), theme)
    await wear("light")
    await middling.click(QUICKLY)
    let state = await viewState(page)
    check(state.behind === state.pageColour, `the colour behind the picture is ${state.behind}, the page's is ${state.pageColour}`)
    await page.emulateMedia({ media: "print" })
    check(!(await page.locator("dialog").isVisible()), "the open picture is printed over the page")
    const printed = await page.evaluate(() => [...document.querySelectorAll("article img")].map((image) => image.getBoundingClientRect().width).join())
    // Printing hides the view, which takes the keyboard off Close.
    await page.waitForFunction(() => document.activeElement === document.body, null, QUICKLY).catch(() => {})
    await page.emulateMedia({ media: null })
    await wear("dark")
    const lightColour = state.pageColour
    state = await viewState(page)
    check(state.open === 1 && state.behind === state.pageColour && state.pageColour !== lightColour,
      `in the dark the colour behind the picture is ${state.behind}, the page's is ${state.pageColour}`)
    await page.keyboard.press("Escape")
    check((await viewState(page)).open === 0, "Escape does not put the picture away once the page has been printed")

    // A link's picture is followed; another page while one is open.
    await linked.click(QUICKLY)
    check(await page.waitForURL("**" + TARGET, QUICKLY).then(() => true, () => false), "a picture that is a link does not follow its link")
    check((await viewState(page)).open === 0, "a picture that is a link opened over the page")
    await page.goBack()
    await page.waitForURL("**" + PAGE, QUICKLY)
    await press(middling)
    await isOpen("a click after coming back", WORDS.noDescription, 900)
    await page.goForward()
    await page.waitForURL("**" + TARGET, QUICKLY)
    check(await page.waitForFunction(() => document.querySelector("dialog") === null
      && getComputedStyle(document.documentElement).overflowY !== "hidden", null, QUICKLY).then(() => true, () => false),
    "another page came with the picture still open over it")
    await page.goBack()
    await page.waitForURL("**" + PAGE, QUICKLY)
    await press(middling)
    await isOpen("a click after leaving with a picture open", WORDS.noDescription, 900)
    await page.keyboard.press("Escape")

    // The router may keep a picture and put it somewhere that has a press of
    // its own; the picture is looked at again as it loads there.
    await large.evaluate((image) => new Promise((done) => {
      const label = document.createElement("label")
      image.replaceWith(label)
      label.append(image)
      image.addEventListener("load", () => done(), { once: true })
      image.src = image.src + "?again"
    }))
    check(await page.locator("article label img[data-pl-enlarges]").count() === 0, "a picture moved into a label is still offered to be enlarged")

    // With scripts off: no picture is a button, and paper is as it was.
    const plain = await browser.newContext({ viewport: { width: 1300, height: 900 }, javaScriptEnabled: false })
    const plainPage = await plain.newPage()
    await plainPage.goto(base + PAGE, { waitUntil: "load", timeout: 60000 })
    check(await plainPage.locator("article img[role], article img[tabindex]").count() === 0, "with scripts off a picture is still a button")
    await plainPage.emulateMedia({ media: "print" })
    const plainWidths = []
    for (const image of await plainPage.locator("article img").all()) plainWidths.push((await image.boundingBox())?.width ?? 0)
    // The folded box was unfolded above, so its picture (the last) is left out.
    check(printed.split(",").slice(0, -1).join() === plainWidths.slice(0, -1).join(),
      `on paper the pictures are ${printed} wide, ${plainWidths.join()} with scripts off`)
    return { name, problems }
  } catch (error) {
    // What was found before the press that could not be made is said too.
    problems.push("could not go on: " + (error?.message ?? error).split("\n")[0])
    return { name, problems }
  } finally {
    await browser.close().catch(() => {})
  }
}

const { engines, missing } = loadEngines()
const ready = Object.entries(engines).filter(([, engine]) => engine !== null)
if (ready.length === 0) {
  for (const [name, why] of Object.entries(missing)) console.log(`SKIPPED: ${name}: ${why}`)
  console.log("ENGINES: none")
  process.exit(3)
}
if (!existsSync(join(siteFolder, PAGE.slice(1) + ".html"))) {
  console.log(`FAIL: the site has no ${PAGE.slice(1)} page (browser-checks/lib/plant_enlarger.py plants it before the build)`)
  process.exit(1)
}
const server = await startSiteServer(siteFolder)
const timer = setTimeout(() => { console.log("FAIL: the pictures were not all pressed within 180 s"); process.exit(1) }, 180000)
let outcomes = []
try {
  outcomes = await Promise.all(ready.map(([name, engine]) =>
    runEngine(name, engine, server.origin).catch((error) => ({ name, problems: ["could not drive the browser: " + (error?.message ?? error)] }))))
} finally {
  clearTimeout(timer)
  await server.close()
}
const failed = outcomes.filter((outcome) => outcome.problems.length > 0)
if (failed.length > 0) {
  console.log("FAIL: " + failed.map((outcome) => `[${outcome.name}] ` + outcome.problems.join("; ")).join(" | "))
} else {
  console.log("OK: opened by a click, a double-click, Return and Space, put away by Close, Escape, a click on it and a click outside, "
    + "the page behind never moved and the keyboard back on the picture; links followed, small pictures, paper and the page without scripts as they were")
}
for (const [name, why] of Object.entries(missing)) console.log(`SKIPPED: ${name}: ${why}`)
console.log("ENGINES: " + outcomes.map((outcome) => outcome.name).join(","))
process.exit(failed.length > 0 ? 1 : 0)
