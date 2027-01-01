// Is a file the browser was given really in the deploy being checked? (#597)
//
// Cloudflare may answer a site's main address from a copy it saved before the
// deploy, for up to a week: on 2026-12-31 a deploy sent without its diagram
// engine passed every row there, because the browser was given the old file.
// Cloudflare saves a copy by its whole address, the question included, so there
// the same address with a question never asked before is answered by the deploy
// as it is now. Netlify may leave the question out of account, but drops its
// saved copies at every deploy, so there the plain address is enough.
import { randomUUID } from "node:crypto"

// The same address with a question never asked before. New every time: the answer
// to one question may itself be saved.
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

// No answer, too many askings and a fault of the host's own say nothing about
// whether the file is there.
const saysNothing = (status) => status === 0 || status === 429 || status >= 500

// Asks each of the site's own addresses past any saved copy. `asked` maps an
// address to whether a browser was GIVEN it (answered 2xx). `missing` holds the
// ones this deploy does not serve though a browser was given them, or the plain
// address answers; `unjudged` the ones whose answer, past the saved copies or at
// the plain address, said nothing, asked twice;
// `nowhere` the ones no browser was given and neither address serves, which
// the rows have judged already.
export async function judgeThisDeploy(asked, origin, ask = askStatus) {
  const waiting = []
  for (const [address, given] of asked) if (new URL(address).origin === origin) waiting.push({ address, given })
  const found = { asked: waiting.length, missing: [], unjudged: [], nowhere: [] }
  // Asked once more, at once, when the first answer says nothing.
  const answerFrom = async (makeAddress) => {
    const status = await ask(makeAddress())
    return saysNothing(status) ? ask(makeAddress()) : status
  }
  const worker = async () => {
    while (waiting.length > 0) {
      const { address, given } = waiting.shift()
      const status = await answerFrom(() => pastSavedCopies(address))
      if (isThere(status)) continue
      if (saysNothing(status)) {
        found.unjudged.push({ address, status })
        continue
      }
      if (given) {
        found.missing.push({ address, status })
        continue
      }
      const plainStatus = await answerFrom(() => address)
      if (isThere(plainStatus)) found.missing.push({ address, status })
      else if (saysNothing(plainStatus)) found.unjudged.push({ address, status: plainStatus })
      else found.nowhere.push({ address, status })
    }
  }
  await Promise.all([worker(), worker(), worker(), worker(), worker(), worker()])
  for (const list of [found.missing, found.unjudged, found.nowhere]) list.sort((one, other) => one.address < other.address ? -1 : 1)
  return found
}

function firstOf(list) {
  const named = []
  for (const one of list.slice(0, 6)) named.push(`${one.address} (${one.status === 0 ? "no answer" : one.status})`)
  return named.join(", ") + (list.length > named.length ? ", and more" : "")
}

// What the check says of it: { ok } or { fail }.
export function saidOfThisDeploy({ asked, missing, unjudged, nowhere }) {
  if (asked === 0) return { fail: "the pages asked the site for nothing, so whether this deploy holds its files could not be judged" }
  const wrong = []
  if (missing.length > 0) wrong.push(`${missing.length} of ${asked} files the pages asked for are not in this deploy, only in a copy the host saved earlier: ${firstOf(missing)}`)
  if (unjudged.length > 0) wrong.push(`${unjudged.length} of ${asked} files could not be judged, since the host gave no useful answer twice: ${firstOf(unjudged)}`)
  if (wrong.length > 0) return { fail: wrong.join("; ") }
  return { ok: `all ${asked - nowhere.length} files the pages were given are in this deploy, asked past any copy the host saved${nowhere.length > 0 ? `; ${nowhere.length} answered nowhere, which the rows judge: ${firstOf(nowhere)}` : ""}` }
}
