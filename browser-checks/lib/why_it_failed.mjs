// What a row of the rendered check says when a browser call fails (#1259).
//
// Playwright's message is its first line ("locator.click: Timeout 15000ms
// exceeded.") and then a call log: every step the call took, the last one
// being what it was still waiting for (the button to stop moving, something
// lying over it, the page to finish going somewhere). Only the first line used
// to be kept, so a click that ran out of time never said on what.
//
// No packages. Tested by test_why_it_failed.mjs.

// The last steps are the ones that matter, and a log can repeat itself for
// the whole of the time limit.
const MOST_STEPS = 12
const LONGEST_STEP = 200

// What stands between the row's own words and the call log.
const THE_STEPS = " Its last steps: "

const COLOURS = /\u001b\[[0-9;]*m/g

// One line: the error's first line, and the steps of its call log when it has one.
export function whyItFailed(error) {
  const lines = String(error?.message ?? error).replace(COLOURS, "").split("\n")
  const log = lines.findIndex((line) => line.trim() === "Call log:")
  if (log === -1) return lines[0]
  const steps = []
  for (const line of lines.slice(log + 1)) {
    const step = line.replace(/^[\s-]+/, "").trim()
    if (step !== "") steps.push(step.length > LONGEST_STEP ? `${step.slice(0, LONGEST_STEP)}…` : step)
  }
  if (steps.length === 0) return lines[0]
  const last = steps.slice(-MOST_STEPS)
  return `${lines[0]}${THE_STEPS}${last.join(" > ")}`
}

// A row's own words, its call log left out: a log holds pieces of the page, so
// a sabotage's reason found there is no proof that the row failed for it.
export function saidByTheRow(detail) {
  return detail.split(THE_STEPS)[0]
}
