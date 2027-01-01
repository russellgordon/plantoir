// What the owner allowed the rendered check (browser-checks/rendered_features.mjs)
// to leave out, by name: rendered_rows.json -> allowedByRuling (ruling 288,
// 2026-12-28, and 313.17 for music; #893, #917). Two kinds, each as narrow as its ruling:
//
// - A SKIP: a row, or a sabotage, that one browser on one platform cannot
//   run, left to another browser that runs beside it. When that other
//   browser is not running, nothing is skipped: there is nobody to leave it to.
// - A CONSOLE LINE set aside: one exact line, from one browser, said by a
//   document of the site's own under one path (a PhET simulation's copy).
//
// Every use is printed as an ALLOWED line that names the ruling, and counted
// in the DONE line; nothing here is ever silent. A SKIPPED line is another
// thing (something was not there) and still fails a release run.
//
// No packages; Node 22. Tested by test_allowed_by_ruling.mjs.

import { pathInSite } from "./site_path.mjs"

// The entry that lets `name` (one of the `kind`: "rows" or "sabotages") be
// skipped in this engine on this platform, or null.
export function allowedSkip(skips, { kind, name, engine, platform, running }) {
  for (const entry of skips ?? []) {
    if (entry.engine !== engine || entry.platform !== platform) continue
    if (!running.includes(entry.leftTo)) continue
    if (entry[kind].includes(name)) return entry
  }
  return null
}

// verify-deploy.ps1 and verify-deploy.sh read "skipped, allowed by ruling".
export function skipWords(entry) {
  return `skipped, allowed by ruling ${entry.ruling}: ${entry.says}`
}

// The console lines to set aside: a Map of each one's place in `lines` to its
// entry. `where` is the address each was said at, in step with `lines`; a
// line may carry that address after it, in brackets, as the check records it.
// `siteRoot` is the site's own address, a folder of its host's on GitHub Pages.
export function setAsideByRuling(entries, { lines, where, engine, siteRoot }) {
  const aside = new Map()
  for (let index = 0; index < lines.length; index += 1) {
    const at = where[index]
    let path
    try {
      path = pathInSite(at, siteRoot)
    } catch {
      continue
    }
    if (path === null) continue
    for (const entry of entries ?? []) {
      if (entry.engine !== engine) continue
      if (!path.startsWith(entry.saidUnder)) continue
      if (lines[index] === entry.line || lines[index] === `${entry.line} (${at})`) aside.set(index, entry)
    }
  }
  return aside
}

// One sentence for each entry that set something aside.
export function setAsideWords(aside) {
  const counts = new Map()
  for (const entry of aside.values()) counts.set(entry, (counts.get(entry) ?? 0) + 1)
  const words = []
  for (const [entry, count] of counts) words.push(`${count} line(s) "${entry.line}" from a simulation set aside, allowed by ruling ${entry.ruling}`)
  return words
}
