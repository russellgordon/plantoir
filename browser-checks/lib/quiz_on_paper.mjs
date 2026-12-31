// What a printable page's handout says about its questions (#511,
// contracts/shared-rules.json -> printablePages.quizzes and questionItems,
// rulings 313.7 to 313.9, 325, 342 and 343): a number is one the teacher
// typed, so a quiz, an open question box and a heading that says only
// "Question" have none; a quiz's choices are lettered; each answer is in the
// key, under its question's number or, when it has none, under the question's
// first line; and neither answer nor explanation is anywhere in the questions.
// Read from the handout itself, in its frame, at the moment it prints
// (quiz_check.mjs).

// Run in the page, with `doc` the handout's document: the items of the
// questions and of the key, in order, each as its number (or, in the key, the
// words it is under) and its own words.
export const READ_HANDOUT = `(function (doc) {
  const said = (element) => {
    const copy = element.cloneNode(true)
    for (const hidden of copy.querySelectorAll(".katex-mathml, style")) hidden.remove()
    for (const block of copy.querySelectorAll("p, div, li, h1, h2, h3, h4, h5, h6, pre, .plantoir-number, .plantoir-part-mark")) block.append(" ")
    return copy.textContent.replace(/[\\s\\u00a0\\u200b]+/g, " ").trim()
  }
  const items = (inKey) => {
    const found = []
    for (const item of doc.querySelectorAll(".plantoir-question, .plantoir-titled")) {
      if ((item.closest(".plantoir-answers") !== null) !== inKey) continue
      // An item the print layout carried onto the next page is one item.
      if (item.dataset.splitFrom && found.length > 0) found[found.length - 1] = (found[found.length - 1] + " " + said(item)).trim()
      else found.push(said(item))
    }
    return found
  }
  const pages = Array.from(doc.querySelectorAll(".pagedjs_page_content"))
  const diagramWords = Array.from(doc.querySelectorAll(".plantoir-answers code.mermaid foreignObject"),
    (box) => (box.textContent.trim() === "" ? null : Math.round(box.getBoundingClientRect().width))).filter((width) => width !== null)
  return {
    questions: items(false),
    key: items(true),
    questionPages: pages.filter((page) => !page.querySelector(".plantoir-answers")).map(said).join(" "),
    keyPages: pages.filter((page) => page.querySelector(".plantoir-answers")).map(said).join(" "),
    diagramWords,
  }
})`

const KEY_QUESTIONS = [
  "1. Sketch the line y=2x.",
  "Which line is steepest? ○ a) y=2x ○ b) y=5x ○ c) y=x",
  "Which of these are prime? □ a) 2 □ b) 9 □ c) 5",
  "2. Name the capital of Canada.",
  "Air is mostly , about percent of it. Think of the gas. Then of its share.",
  "The capital of France is .",
  "3. What did you find hardest?",
]
const KEY_ANSWERS = [
  "Which line is steepest? b) y=5x The number in front of x is the slope, and 5 is the largest (key-explain-511).",
  "Which of these are prime? a) 2 c) 5",
  "2. Answer: key-answer-511 (also accepted: Ottawa) Chosen in 1857. A town The capital",
  "Air is mostly , about percent of it. Blank 1: nitrogen Blank 2: 78 (± 1)",
  "The capital of France is . Answer: Paris",
]

// Each page the check prints, each way of printing it, and what must be there.
// `alsoSaid` is what the questions must say outside their items: a heading
// that says only "Question" prints as typed. `noBlanks` is a page with no
// blank to fill in.
export const HANDOUTS = [
  { page: "Quiz-Key", mode: "withAnswersAtTheEnd", questions: KEY_QUESTIONS, key: KEY_ANSWERS },
  { page: "Quiz-Key", mode: "questionsOnly", questions: KEY_QUESTIONS, key: [] },
  { page: "Quiz-Key", mode: "answersOnly", questions: [], key: KEY_ANSWERS },
  {
    page: "Quiz-Printable",
    mode: "withAnswersAtTheEnd",
    questions: [
      /^1\. Simplify/, /^Which is a factor of .*○ a\) x−3 ○ b\) x\+9$/, "Name the capital of Canada.",
      "2. Find the y-intercept.", "3. Expand each. a) 2(x+1) b) 3(x+1)", "Is zero even?", "Is one prime? Say why.",
      "7. Is four square?", "7. Double each. a) 5 b) 6",
    ],
    alsoSaid: [/Question Is nine odd, and how do you know\? One sentence will do\./],
    key: [
      /^Answer 1 x2\+x−6$/,
      /^Which is a factor of .*\? a\) x−3 printable-explain-7f3a: a difference of squares\.$/,
      "Name the capital of Canada. Answer: printable-answer-7f3a (also accepted: Ottawa)",
      // An answer that starts with a heading: its number once ran off the page.
      "2. Method It is 1.",
      "3. a) 2x+2 b) 3x+3",
      "Is zero even? Zero is even.",
      "Is one prime? One is not prime.",
      "7. Four is square.",
      "7. a) Ten. b) Twelve.",
      "Is nine odd, and how do you know? Nine is odd.",
    ],
  },
  {
    page: "Quiz-Solutions",
    mode: "withAnswersAtTheEnd",
    noBlanks: true,
    questions: ["1. Find the slope of y=2x.", "2. Find the y-intercept.", "3. Expand each. a) 2(x+1) b) 3(x+1)"],
    // Question 1 has no parts, so its worked steps are not lettered.
    key: ["1. Read the number in front of x. The slope is 2.", "2. It is 1.", "3. a) 2x+2 b) 3x+3"],
  },
]

// What a quiz holds back, by a word of each: never on a page of questions.
export const HELD_BACK = [
  /key-explain-511/, /key-answer-511/, /Chosen in 1857/, /nitrogen/, /Paris/,
  /printable-answer-7f3a/, /printable-explain-7f3a/, /Correct answer/, /typed-by-a-student/,
]

function tidied(text) {
  // A formula's minus and spacing as KaTeX sets them, on any version.
  return text.replace(/\s*([=+−])\s*/g, "$1")
}

function compared(what, expected, got) {
  const problems = []
  if (expected.length !== got.length) {
    return [`${what}: ${got.length} items, not ${expected.length}: ${JSON.stringify(got)}`]
  }
  expected.forEach((wanted, index) => {
    const text = tidied(got[index])
    const same = wanted instanceof RegExp ? wanted.test(text) : text === tidied(wanted)
    if (!same) {
      problems.push(`${what}: ${JSON.stringify(got[index])}, not ${String(wanted)}`)
    }
  })
  return problems
}

// Everything wrong with one handout; none when it is right.
export function handoutProblems(expected, read) {
  const name = `${expected.page} (${expected.mode})`
  if (read === null) {
    return [`${name} was never printed`]
  }
  const problems = [
    ...compared(`${name}, the questions`, expected.questions, read.questions),
    ...compared(`${name}, the answer key`, expected.key, read.key),
  ]
  for (const words of expected.alsoSaid ?? []) {
    if (!words.test(read.questionPages)) {
      problems.push(`${name}: the questions do not say ${words}`)
    }
  }
  for (const held of HELD_BACK) {
    if (held.test(read.questionPages)) {
      problems.push(`${name}: the questions hold ${held}`)
    }
  }
  for (const text of [read.questionPages, read.keyPages]) {
    if (/Show answer|\bCheck\b|typed-by-a-student/.test(text)) {
      problems.push(`${name}: a quiz's buttons, or what a student typed, are in the handout`)
    }
  }
  if (expected.key.length > 0 && expected.page === "Quiz-Key") {
    if (read.diagramWords.length === 0 || read.diagramWords.includes(0)) {
      problems.push(`${name}: the diagram in an explanation nobody opened printed with no words: ${JSON.stringify(read.diagramWords)}`)
    }
  }
  return problems
}
