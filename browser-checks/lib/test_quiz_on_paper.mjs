// handoutProblems is a check, so it is shown to fail (#511): a handout as it
// should be has no problem, and each way of being wrong is said.
import { HANDOUTS, handoutProblems } from "./quiz_on_paper.mjs"

const both = HANDOUTS[3]
const right = {
  questions: ["1. Simplify (x + 3)(x − 2).", "2. Which is a factor of x2−9? ○ a) x − 3 ○ b) x + 9", "3. Name the capital of Canada.", "4. Find the y-intercept.", "5. Expand each. a) 2(x + 1) b) 3(x + 1)", "6. Is zero even?", "7. Is one prime? Say why."],
  key: ["2. a) x−3 printable-explain-7f3a: a difference of squares.", "3. Answer: printable-answer-7f3a (also accepted: Ottawa)", "4. It is 1.", "5. a) 2x+2 b) 3x+3", "6. Zero is even.", "7. One is not prime."],
  questionPages: "Name the capital of Canada.",
  keyPages: "Answers",
  diagramWords: [],
}
const cases = [
  ["as it should be", {}, 0],
  ["a choice with no letter", { questions: [right.questions[0], "2. Which is a factor of x2−9? ○ x − 3 ○ x + 9", ...right.questions.slice(2)] }, 1],
  ["a quiz with no number", { questions: right.questions.slice(0, 2) }, 1],
  ["the wrong choice in the key", { key: [right.key[0].replace("a) x−3", "b) x+9"), ...right.key.slice(1)] }, 1],
  ["no explanation in the key", { key: ["2. a) x−3", ...right.key.slice(1)] }, 1],
  ["an explanation's title in the key", { key: [right.key[0].replace("printable-explain", "Why printable-explain"), ...right.key.slice(1)] }, 1],
  ["a typed number printed", { questions: [...right.questions.slice(0, 3), "2. Find the y-intercept.", ...right.questions.slice(4)] }, 1],
  ["a typed number in the key", { key: [...right.key.slice(0, 2), "2. It is 1.", ...right.key.slice(3)] }, 1],
  ["a question box's answer with the heading's number", { key: [...right.key.slice(0, 4), "5. Zero is even.", right.key[5]] }, 1],
  ["no key at all", { key: [] }, 1],
  ["an answer among the questions", { questionPages: "printable-answer-7f3a" }, 1],
  ["a button on paper", { keyPages: "Show answer" }, 1],
]
let failed = 0
for (const [name, change, count] of cases) {
  const problems = handoutProblems(both, { ...right, ...change })
  if (problems.length !== count) {
    failed += 1
    console.log(`FAIL ${name}: ${problems.length} problems, not ${count}: ${problems.join("; ")}`)
  }
}
if (handoutProblems(both, null).length !== 1) {
  failed += 1
  console.log("FAIL a handout that never printed is not said")
}
const wordless = handoutProblems(HANDOUTS[2], { questions: [], key: [], questionPages: "", keyPages: "", diagramWords: [0] })
if (!wordless.some((problem) => /no words/.test(problem))) {
  failed += 1
  console.log("FAIL a diagram with no words is not said")
}
console.log(failed === 0 ? `OK: ${cases.length + 2} handouts read` : `${failed} FAILED`)
process.exit(failed === 0 ? 0 : 1)
