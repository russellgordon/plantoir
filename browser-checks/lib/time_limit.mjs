// A limit on work that may never answer (the gate of 2026-12-29: one sabotage
// waited on a page that had stopped answering, and the whole pass with it).
// It is a ceiling, never a wait to let something settle: work that answers is
// taken the moment it does.

// The longest one sabotage may take in one engine. The slowest measured took
// 62 s with two others beside it; a single row may take three minutes before
// it is called unanswered, so this is a little over that.
export const SABOTAGE_LIMIT_MS = 240000

// { answer } of `work`, or { ranOut: true } when `limit` ms pass first. Work
// that fails, fails here; once the limit has passed, nothing it does later
// is heard.
export async function withinLimit(work, limit) {
  let timer
  const ranOut = new Promise((resolve) => { timer = setTimeout(() => resolve({ ranOut: true }), limit) })
  try {
    return await Promise.race([Promise.resolve(work).then((answer) => ({ answer })), ranOut])
  } finally {
    clearTimeout(timer)
  }
}
