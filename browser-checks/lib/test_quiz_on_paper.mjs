// handoutProblems is a check, so it is shown to fail (#511): a handout as it
// should be has no problem, and each way of being wrong is said.
import { HANDOUTS, handoutProblems } from "./quiz_on_paper.mjs"

const both = HANDOUTS[3]
const right = {
  questions: ["1. Simplify (x + 3)(x − 2).", "Which is a factor of x2−9? ○ a) x − 3 ○ b) x + 9", "Name the capital of Canada.", "2. Find the y-intercept.", "3. Expand each. a) 2(x + 1) b) 3(x + 1)", "Is zero even?", "Is one prime? Say why.", "7. Is four square?", "7. Double each. a) 5 b) 6"],
  key: ["Answer 1 x2 + x − 6", "Which is a factor of x2−9? a) x−3 printable-explain-7f3a: a difference of squares.", "Name the capital of Canada. Answer: printable-answer-7f3a (also accepted: Ottawa)", "2. Method It is 1.", "3. a) 2x+2 b) 3x+3", "Is zero even? Zero is even.", "Is one prime? One is not prime.", "7. Four is square.", "7. a) Ten. b) Twelve.", "Is nine odd, and how do you know? Nine is odd."],
  questionPages: "Name the capital of Canada. Question Is nine odd, and how do you know? One sentence will do.",
  keyPages: "Answers",
  diagramWords: [],
}
// The list with the item at `index` said another way.
const withItem = (list, index, words) => [...list.slice(0, index), words, ...list.slice(index + 1)]
const cases = [
  ["as it should be", {}, 0],
  ["a choice with no letter", { questions: withItem(right.questions, 1, "Which is a factor of x2−9? ○ x − 3 ○ x + 9") }, 1],
  ["a quiz given a number", { questions: withItem(right.questions, 2, "3. Name the capital of Canada.") }, 1],
  ["a question box given a number", { questions: withItem(right.questions, 5, "4. Is zero even?") }, 1],
  ["a question missing", { questions: right.questions.slice(0, 2) }, 1],
  ["the wrong choice in the key", { key: withItem(right.key, 1, right.key[1].replace("a) x−3", "b) x+9")) }, 1],
  ["no explanation in the key", { key: withItem(right.key, 1, "Which is a factor of x2−9? a) x−3") }, 1],
  ["an explanation's title in the key", { key: withItem(right.key, 1, right.key[1].replace("printable-explain", "Why printable-explain")) }, 1],
  ["a number counted, not typed", { questions: withItem(right.questions, 3, "4. Find the y-intercept.") }, 1],
  ["a counted number in the key", { key: withItem(right.key, 3, "4. Method It is 1.") }, 1],
  ["an empty number before a box under its heading", { questions: [...right.questions.slice(0, 7), "7.", ...right.questions.slice(7)] }, 1],
  ["a question box's answer with the heading's number", { key: withItem(right.key, 5, "3. Zero is even.") }, 1],
  ["an answer under the word Question", { key: withItem(right.key, 9, "Question Nine is odd.") }, 1],
  ["more than the question's first line", { key: withItem(right.key, 9, "Is nine odd, and how do you know? One sentence will do. Nine is odd.") }, 1],
  ["a heading that says only Question given a number", { questionPages: "7. Is nine odd, and how do you know? One sentence will do." }, 1],
  ["no key at all", { key: [] }, 1],
  ["an answer among the questions", { questionPages: right.questionPages + " printable-answer-7f3a" }, 1],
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
