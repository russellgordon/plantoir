// Is a file the browser was given really in the deploy being checked? (#597)
//
// Cloudflare may answer a site's main address from a copy it saved before the
// deploy, for up to a week: on 2026-12-31 a deploy sent without its diagram
// engine passed every row there, because the browser was given the old file.
// A host saves a copy by its whole address, the question included, so the same
// address with a question never asked before can only be answered by the site
// as it is now.
import { randomUUID } from "node:crypto"

// The same address, asked in a way no saved copy can answer. New every time:
// the answer to one question may itself be saved.
export function pastSavedCopies(address) {
  const url = new URL(address)
  url.hash = ""
  url.search = `${url.search ? `${url.search}&` : "?"}plantoir-check=${randomUUID()}`
  return url.href
}

const isThere = (status) => status >= 200 && status < 300

// The final answer's status, or 0 when none came.
async function askStatus(address) {
  try {
    const answer = await fetch(address, { headers: { "User-Agent": "plantoir-verify-deploy" }, signal: AbortSignal.timeout(30000) })
    await answer.body?.cancel()
    return answer.status
  } catch {
    return 0
  }
}

// Asks each of the site's own `addresses` past any saved copy. `savedOnly`
// holds the ones this deploy does not serve though the plain address answers;
// `nowhere` the ones neither serves, which the rows have judged already.
export async function judgeThisDeploy(addresses, origin, ask = askStatus) {
  const waiting = []
  for (const address of new Set(addresses)) if (new URL(address).origin === origin) waiting.push(address)
  const asked = waiting.length
  const savedOnly = []
  const nowhere = []
  const worker = async () => {
    while (waiting.length > 0) {
      const address = waiting.shift()
      const status = await ask(pastSavedCopies(address))
      if (isThere(status)) continue
      if (isThere(await ask(address))) savedOnly.push({ address, status })
      else nowhere.push(address)
    }
  }
  await Promise.all([worker(), worker(), worker(), worker(), worker(), worker()])
  const byAddress = (one, other) => one.address < other.address ? -1 : 1
  return { asked, savedOnly: savedOnly.sort(byAddress), nowhere: nowhere.sort() }
}

// What the check says of it: { ok } or { fail }.
export function saidOfThisDeploy({ asked, savedOnly, nowhere }) {
  if (asked === 0) return { fail: "the pages asked the site for nothing, so whether this deploy holds its files could not be judged" }
  if (savedOnly.length > 0) {
    const named = []
    for (const one of savedOnly.slice(0, 6)) named.push(`${one.address} (${one.status === 0 ? "no answer" : one.status})`)
    return { fail: `${savedOnly.length} of ${asked} files the pages were given are not served by this deploy, only by a copy the host saved earlier: ${named.join(", ")}${savedOnly.length > named.length ? ", and more" : ""}` }
  }
  return { ok: `all ${asked - nowhere.length} files the pages were given are in this deploy, asked past any copy the host saved${nowhere.length > 0 ? `; ${nowhere.length} answered nowhere, which the rows judge: ${nowhere.slice(0, 3).join(", ")}` : ""}` }
}
