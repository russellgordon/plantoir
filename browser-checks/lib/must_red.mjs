import { saidByTheRow } from "./why_it_failed.mjs"

// The rows a sabotage must turn red beside the one it aims at (rendered_rows.json
// -> mustRed, #1237). Each must fail for the sabotage's own reason, as the aimed
// row must: a row that ran out of time or threw proves nothing. `mustRedReason`
// is for a sabotage whose aimed row says it in other words.
export function mustRedProblems(sabotage, outcomes) {
  const problems = []
  const wanted = sabotage.mustRedReason ?? sabotage.reason
  for (const name of sabotage.mustRed ?? []) {
    const one = outcomes.find((outcome) => outcome.row === name)
    if (one?.state !== "FAIL") problems.push(`${name} ${one ? "was " + one.state : "did not run"}, and this sabotage must turn it red (${one?.detail ?? "no answer"})`)
    else if (!saidByTheRow(one.detail).includes(wanted)) problems.push(`${name} failed, but not for this sabotage's reason (wanted "${wanted}", it said: ${one.detail})`)
  }
  return problems
}
