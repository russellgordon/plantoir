// Where a file stands in the site (browser-checks/lib/site_path.mjs), with no
// browser: run by test_rendered_lib.py (#669).
//   node browser-checks/lib/test_site_path.mjs
// Prints one line per case and exits 0 only when every case passed.

import { readFileSync } from "node:fs"
import { answersFrom, isThePage, pathAsked, pathInSite } from "./site_path.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

// What a row hears when the page is answered with this address.
function heard(root, address) {
  const { answered, listen } = answersFrom("/static/abcjs/", root)
  listen({ url: () => address, status: () => 200 })
  return JSON.stringify(answered)
}

const IN_A_FOLDER = "https://account.github.io/abc1o-s1-2027/"
const WHOLE_ADDRESS = "https://abc1o-s1-2027.netlify.app/"
const PLAYER = "static/abcjs/abcjs-basic-min.js"
const OWN = JSON.stringify([{ path: `/${PLAYER}`, status: 200 }])

expect("a site that is the whole of its address: its own player is heard",
  heard(WHOLE_ADDRESS, WHOLE_ADDRESS + PLAYER) === OWN, heard(WHOLE_ADDRESS, WHOLE_ADDRESS + PLAYER))
expect("a site in a folder of its address: its own player is heard",
  heard(IN_A_FOLDER, IN_A_FOLDER + PLAYER) === OWN, heard(IN_A_FOLDER, IN_A_FOLDER + PLAYER))
expect("a player from another host is not the site's own",
  heard(IN_A_FOLDER, "https://cdn.example/abc1o-s1-2027/" + PLAYER) === "[]", "heard")
expect("a player from the same host outside the site's folder is not the site's own",
  heard(IN_A_FOLDER, "https://account.github.io/" + PLAYER) === "[]"
    && heard(IN_A_FOLDER, "https://account.github.io/another-site/" + PLAYER) === "[]", "heard")

expect("a player deeper in the site than its static/abcjs/ is not the site's own",
  heard(IN_A_FOLDER, IN_A_FOLDER + "another/" + PLAYER) === "[]", "heard")
expect("a file fetched before a press is seen in a folder as at the top",
  pathAsked(IN_A_FOLDER + "static/three/three.js", IN_A_FOLDER) === "/static/three/three.js"
    && pathAsked(WHOLE_ADDRESS + "static/three/three.js", WHOLE_ADDRESS) === "/static/three/three.js",
  pathAsked(IN_A_FOLDER + "static/three/three.js", IN_A_FOLDER))
expect("a file outside the site's folder keeps its whole path",
  pathInSite("https://account.github.io/other/a.js", IN_A_FOLDER) === null
    && pathAsked("https://account.github.io/other/a.js", IN_A_FOLDER) === "/other/a.js", "")

// Netlify serves every page at a lower-case address, and a website published
// there asks for its pages so; the others keep the capitals.
const ON_CLOUDFLARE = "https://abc1o-s1-2027.pages.dev/"
expect("a page asked for at Netlify's lower-case address is that page",
  isThePage(WHOLE_ADDRESS + "handout", WHOLE_ADDRESS + "Handout"), "it is not known")
expect("a page asked for with its capitals, or by its file's name, is that page",
  isThePage(ON_CLOUDFLARE + "Handout", ON_CLOUDFLARE + "Handout")
    && isThePage(IN_A_FOLDER + "Handout.html", IN_A_FOLDER + "Handout")
    && isThePage(ON_CLOUDFLARE + "Handout?a=1#top", ON_CLOUDFLARE + "Handout.html"), "it is not known")
expect("another page, another folder's page and another host's page are not that page",
  !isThePage(WHOLE_ADDRESS + "handout-two", WHOLE_ADDRESS + "Handout")
    && !isThePage(WHOLE_ADDRESS + "units/handout", WHOLE_ADDRESS + "Handout")
    && !isThePage("https://cdn.example/handout", WHOLE_ADDRESS + "Handout"), "it is taken for it")

// The rows themselves need a browser, so that they ask the functions above,
// and never compare an address's whole path, is read from their source.
const rows = readFileSync(new URL("../rendered_features.mjs", import.meta.url), "utf-8")
expect("the rows keep what the site was asked for by its place in the site",
  rows.includes("record.sitePaths.push(pathAsked(request.url(), root))"), "sitePaths holds something else")
expect("each page's check is given the site's own address, its folder included",
  rows.includes("await openContext(browser, engine, base, pageName)"), "it is given something else")
expect("the lines set aside by ruling are judged by the site's own address",
  rows.includes("engine: record.engine, siteRoot: record.siteRoot })"), "they are judged by something else")
expect("no row reads an answer's whole path",
  !rows.includes("new URL(response.url()).pathname"), "a row still does")

expect("the handout with no diagram is known by its page, whatever the case of its address",
  rows.includes('const handout = (url) => isThePage(url, pageUrl(base, "Handout"))'), "the row compares the address itself")

if (failures > 0) {
  console.log(`${failures} case(s) failed`)
  process.exit(1)
}
