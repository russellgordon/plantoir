// Printable pages (#454, #499): the Print menu, and ⌘P on a printable page.
//
// Bundled into every site's postscript.js, so it must be INERT on a page that
// has not opted in: on each page load it takes the "printable" mark off the
// page first and puts it back only when this page carries the button (review
// B2 - Quartz's single-page navigation keeps <html> between pages, so a mark
// left behind would make the next, ordinary page print as a worksheet).
//
// Pressing Print opens a menu and prints nothing until a way of printing is
// chosen (#499, decision 29). The handout is made IN THE PAGE: the article is
// cloned, its answers lifted to an answer key, its questions numbered as the
// LaTeX handouts number them, its folded hints opened, and the result
// paginated by Paged.js inside an iframe that sits ON SCREEN but invisible
// (measured: off screen, Safari paginated one page every ~8 s; on screen, 11
// pages in 192 ms), checked for anything left out (completeness), then
// printed from there. The plan and every measurement are in
// documentation/06-quartz-customizations.md, section F.

import {
  answerPlace,
  boxedOnPaper,
  codeBoxRules,
  cleanTitle,
  cssPlainString,
  cssString,
  fitFormula,
  FONT_FACES,
  fontFaceRules,
  fontFile,
  footerLeft,
  isCurriculumHeading,
  isGenericTitle,
  isWideTable,
  keyLetters,
  leftOffPaper,
  mayPrint,
  noNumberTyped,
  numberQuestions,
  pageBoxRules,
  pageLabel,
  paperBox,
  partColumns,
  partLetter,
  PRINT_BUDGET_MS,
  PRINT_LAST_WAIT_MS,
  outOfTimeBeforePrint,
  printOutcome,
  questionNumber,
  role,
} from "./printRules"
import type { Block, BudgetStage, Paper, PrintMoment } from "./printRules"

type Mode = "questionsOnly" | "answersOnly" | "withAnswersAtTheEnd"
type Corners = { topLeft: string; topRight: string; bottomLeft: string; bottomRight: string }
type Settings = {
  corners: Corners
  words: Record<string, string>
  answerKinds: string[]
  answerTitleWords: string[]
  curriculumHeadings: string[]
  page?: { title?: string; subtitle?: string }
}
type PrintHooks = { prepare: Array<() => Promise<void>> }
// An answer on its way to the answer key: its label as it is set, the question
// and part it belongs to (printRules.answerPlace; `under` is the question
// itself, because two questions may be typed with one number), and what the
// teacher wrote in it. `inOneBox` marks an answer from a box that holds several.
type Entry = {
  label: Node[]
  question: number | null
  part: string | null
  under: Element | null
  body: Node[]
  inOneBox?: boolean
}
// A question an answer can sit under: its number, or null, and its own first
// line, which names it in the answer key when it has no number (ruling 343).
type Question = { number: number | null; firstLine: Node[] }

const PRINTABLE = "plantoir-printable"
// On every element of the page's Curriculum connection (#498): never printed.
const CURRICULUM = "data-plantoir-curriculum"
// Where the build says a Curriculum connection ends (#1070).
const CURRICULUM_END = "[data-plantoir-curriculum-end]"
const FROM_DARK = "plantoir-printing-from-dark"
const DRAWN_DARK = "plantoir-drawn-dark"
// The contract's order (printablePages.modes.list): the menu's order too.
const MODES: Mode[] = ["questionsOnly", "answersOnly", "withAnswersAtTheEnd"]
const PAPERS: Paper[] = ["portrait", "landscape"]
// The paper last chosen, remembered by this browser (a convenience only:
// nothing breaks when storage is refused).
const PAPER_KEY = "plantoir-print-paper"
// A code block longer than this many lines may break across pages; a shorter
// one moves whole to the next page. About two thirds of a letter page.
const SPLITTABLE_LINES = 25
// How far, in CSS pixels, a laid-out element may sit past its page's edge
// before the handout counts as cut off (rounding, not content).
const OVERFLOW_TOLERANCE = 1.5
// How far, in CSS pixels, a line may hang below the page and lose only the
// space under its letters (its leading), not a letter.
const LEADING_TOLERANCE = 3
// How much wider a formula's character is than a letter of text, near enough.
const MATH_WIDTH = 1.5
// Room kept under a picture that fills a page, for its caption.
const CAPTION_ROOM_IN = 0.45
// What the completeness check counts (printablePages.completeness): every
// element that carries words or a picture. Not anything inside a drawing
// (a diagram's own labels are the drawing's), not an icon inside a link, not
// KaTeX's own strokes.
const COUNTED = [
  "p:not(svg *)",
  "li:not(svg *)",
  "h1",
  "h2",
  "h3",
  "h4",
  "h5",
  "h6",
  "tr",
  "dt",
  "dd",
  "figcaption",
  "pre > code > [data-line]",
  "img",
  "svg:not(svg svg):not(.katex svg):not(a svg):not(.plantoir-print-glyph)",
  ".katex-display",
  ".plantoir-number",
  ".plantoir-part-mark",
].join(", ")
// The colours a Mermaid diagram is drawn from (mermaid.inline.ts's cssVars).
const DIAGRAM_COLOURS = [
  "--secondary",
  "--tertiary",
  "--gray",
  "--light",
  "--lightgray",
  "--highlight",
  "--dark",
  "--darkgray",
]

// Engines that draw only in the browser (#485 E1's functionplot, #455's code
// runner) add a function here that finishes drawing everything on the page;
// each is awaited before the handout is made.
const hooks = window as unknown as { plantoirPrint?: PrintHooks }
if (!hooks.plantoirPrint) {
  hooks.plantoirPrint = { prepare: [] }
}

let busy = false

function readSettings(box: HTMLElement): Settings | null {
  try {
    return JSON.parse(box.dataset.settings ?? "") as Settings
  } catch {
    return null
  }
}

function fill(template: string, values: Record<string, string | number>): string {
  return template.replace(/\{([A-Za-z]+)\}/g, (whole: string, key: string) =>
    key in values ? String(values[key]) : whole,
  )
}

function rememberedPaper(): Paper {
  try {
    const kept = localStorage.getItem(PAPER_KEY)
    if (kept === "landscape") {
      return "landscape"
    }
  } catch {}
  return "portrait"
}

function rememberPaper(paper: Paper) {
  try {
    localStorage.setItem(PAPER_KEY, paper)
  } catch {}
}

function titleOf(callout: Element): string {
  const inner = callout.querySelector(":scope > .callout-title .callout-title-inner")
  return inner ? (inner.textContent ?? "").trim() : ""
}

function setTitle(callout: Element, text: string) {
  const inner = callout.querySelector(":scope > .callout-title .callout-title-inner")
  if (inner) {
    inner.textContent = text
  }
}

// Read when the page LOADS (plan finding C): a student who opened an answer
// on screen toggles the very class this reads.
function stampRoles(settings: Settings) {
  const callouts = document.querySelectorAll(".center article blockquote.callout")
  for (const callout of callouts) {
    const element = callout as HTMLElement
    // A self-check quiz's own [!answer] and [!explain] (#563) have no role of
    // their own: ⌘P hides them (quiz.scss), and the handout's copy takes them
    // to the answer key with their quiz (quizzesOnPaper, #511).
    if (element.parentElement?.closest(".plantoir-quiz")) {
      continue
    }
    element.dataset.plantoirRole = role(
      element.getAttribute("data-callout") ?? "",
      element.classList.contains("is-collapsed"),
      titleOf(element),
      settings.answerKinds,
      settings.answerTitleWords,
    )
  }
}

// The page's Curriculum connection, marked when the page loads so that ⌘P's
// stylesheet and the handout both leave it off paper (#498). The rule - which
// heading, how far its section runs, and which callout is the connection folded
// into a box (#1070) - is printRules.leftOffPaper's, run on the siblings of
// each heading or callout that names it, and of each mark that ends one.
function stampCurriculum(settings: Settings) {
  const words = settings.curriculumHeadings ?? []
  const parents: Set<Element> = new Set()
  for (const heading of document.querySelectorAll(
    ".center article h1, .center article h2, .center article h3, .center article h4, .center article h5, .center article h6",
  )) {
    if (heading.parentElement && isCurriculumHeading(heading.textContent ?? "", words)) {
      parents.add(heading.parentElement)
    }
  }
  for (const callout of document.querySelectorAll(".center article blockquote.callout")) {
    if (callout.parentElement && isCurriculumHeading(titleOf(callout), words)) {
      parents.add(callout.parentElement)
    }
  }
  for (const mark of document.querySelectorAll(`.center article ${CURRICULUM_END}`)) {
    if (mark.parentElement) {
      parents.add(mark.parentElement)
    }
  }
  for (const parent of parents) {
    const children = Array.from(parent.children)
    const blocks: Block[] = []
    for (const child of children) {
      if (child.matches(CURRICULUM_END)) {
        blocks.push({ heading: null, level: 0, endsConnection: true })
        continue
      }
      if (child.matches("section[data-footnotes]")) {
        blocks.push({ heading: null, level: 1 })
        continue
      }
      if (child.matches("blockquote.callout")) {
        blocks.push({ heading: null, level: 0, callout: titleOf(child) })
        continue
      }
      const level = /^H[1-6]$/.test(child.tagName) ? parseInt(child.tagName.slice(1), 10) : 0
      blocks.push({ heading: level > 0 ? (child.textContent ?? "") : null, level })
    }
    const leftOff = leftOffPaper(blocks, words)
    children.forEach((child, index) => {
      if (leftOff[index]) {
        child.setAttribute(CURRICULUM, "")
      }
    })
  }
}

// Every diagram drawn again: Quartz's Mermaid code empties each diagram the
// moment the theme changes and puts a new drawing in when it is done, so the
// drawings are back when every diagram holds one again. Watched rather than
// announced, so nothing in the site's own Mermaid script changes - it is
// inlined into every page, printable or not. Gives up after `milliseconds`.
function diagramsRedrawn(diagrams: Element[], milliseconds: number): Promise<void> {
  return new Promise((resolve) => {
    let finished = false
    // The finished drawing is the diagram's own child; while Mermaid is still
    // drawing, an svg sits inside a temporary box instead (measured: printing
    // on the first svg found printed a blank space where the diagram goes).
    const allDrawn = () =>
      diagrams.every((diagram) => diagram.querySelector(":scope > svg") !== null)
    const finish = () => {
      if (finished) {
        return
      }
      finished = true
      observer.disconnect()
      clearTimeout(timer)
      // One more frame, for the pie charts' re-fit that follows the drawing.
      requestAnimationFrame(() => resolve())
    }
    const observer = new MutationObserver(() => {
      if (allDrawn()) {
        finish()
      }
    })
    for (const diagram of diagrams) {
      observer.observe(diagram, { childList: true, subtree: true })
    }
    const timer = setTimeout(finish, milliseconds)
    if (allDrawn()) {
      finish()
    }
  })
}

function listItemNumber(element: Element, article: Element): number | null {
  const item = element.closest("li")
  if (!item || !article.contains(item)) {
    return null
  }
  const list = item.parentElement
  if (!list || list.tagName !== "OL") {
    return null
  }
  const start = parseInt(list.getAttribute("start") ?? "1", 10)
  let index = 0
  for (const sibling of list.children) {
    if (sibling === item) {
      break
    }
    if (sibling.tagName === "LI") {
      index += 1
    }
  }
  return (isNaN(start) ? 1 : start) + index
}

// What an answer sits under: the nearest heading above it, or the open
// question callout above or around it when that is nearer. `openQuestions`
// holds those callouts as the items they have become.
function nearestAbove(element: Element, article: Element, openQuestions: Map<Element, Question>): Element | null {
  let found: Element | null = null
  for (const above of article.querySelectorAll("h1, h2, h3, h4, h5, h6, .plantoir-question")) {
    if (headingLevel(above) === 0 && !openQuestions.has(above)) {
      continue
    }
    const position = above.compareDocumentPosition(element)
    if (position & Node.DOCUMENT_POSITION_FOLLOWING) {
      found = above
    }
  }
  return found
}

// The first line the teacher typed of these words, formulas and blanks kept:
// everything up to the end of that line in Markdown, which the site writes as
// a line end in the text, or as a break. A copy, for the answer key.
function firstLineOf(nodes: Iterable<Node>): Node[] {
  const line: Node[] = []
  for (const node of nodes) {
    if (node.nodeName === "BR") {
      break
    }
    const copy = node.cloneNode(true)
    if (node.nodeType === Node.TEXT_NODE) {
      const text = line.length === 0 ? (node.textContent ?? "").trimStart() : (node.textContent ?? "")
      const end = text.indexOf("\n")
      if (end >= 0) {
        copy.textContent = text.slice(0, end)
        line.push(copy)
        break
      }
      copy.textContent = text
    }
    line.push(copy)
  }
  return line
}

// The first line below a heading, or in a callout with no title of its own:
// none when what comes first is not a paragraph.
function firstLineIn(element: Element | null): Node[] {
  return element !== null && element.tagName === "P" ? firstLineOf(element.childNodes) : []
}

// The words of a question callout or a quiz as they were typed: its title,
// unless that is only the site's default for the kind.
function firstLineOfCallout(callout: Element): Node[] {
  const title = titleOf(callout)
  const kind = callout.classList.contains("plantoir-quiz") ? "quiz" : (callout.getAttribute("data-callout") ?? "")
  const blankInIt = callout.querySelector(":scope > .callout-title .plantoir-quiz-paper-blank") !== null
  if (!blankInIt && isGenericTitle(title, kind, [])) {
    return firstLineIn(callout.querySelector(":scope > .callout-content")?.firstElementChild ?? null)
  }
  return firstLineOf(questionTitle(callout))
}

function saidBy(nodes: Node[]): string {
  let text = ""
  for (const node of nodes) {
    text += node.textContent ?? ""
  }
  return text.trim()
}

function unfold(callout: HTMLElement) {
  callout.classList.remove("is-collapsed")
  callout.style.maxHeight = ""
}

function headingLevel(element: Element): number {
  return /^H[1-6]$/.test(element.tagName) ? parseInt(element.tagName.slice(1), 10) : 0
}

// What a callout holds, taken out of it: the answer key and the questions
// print the teacher's words, not the callout around them (paperLook).
function contentsOf(callout: Element): Node[] {
  const body = callout.querySelector(":scope > .callout-content")
  return body ? Array.from(body.childNodes) : []
}

// The words a reader sees, for deciding how many columns parts take
// (questionItems.columns): KaTeX's hidden copy of each formula (its MathML)
// is left out, or every formula would count twice, and a formula's
// characters count one and a half - set with the spacing around its signs,
// "5(2x + 3y) - 4(3x - 5y)" is as wide as 26 letters of text, and counted
// plainly it was squeezed into three columns and wrapped (measured against
// Get Ready for Linear Systems, question 4).
function visibleLength(element: Element): number {
  const copy = element.cloneNode(true) as Element
  for (const hidden of copy.querySelectorAll(".katex-mathml, annotation")) {
    hidden.remove()
  }
  let formulas = 0
  for (const formula of copy.querySelectorAll(".katex")) {
    formulas += (formula.textContent ?? "").replace(/\s+/g, "").length
  }
  const all = (copy.textContent ?? "").replace(/\s+/g, " ").trim().length
  return Math.round(all + formulas * (MATH_WIDTH - 1))
}

// More than a line of text: a picture, code, a table, a list, a displayed
// formula, a quotation or a second paragraph.
function holdsABlock(element: Element): boolean {
  if (
    element.querySelector(
      "pre, table, img, figure, ul, ol, blockquote, .katex-display, hr, svg:not(.katex svg)",
    ) !== null
  ) {
    return true
  }
  return element.querySelectorAll(":scope > p").length > 1
}

function numberSpan(text: string): HTMLElement {
  const span = document.createElement("span")
  span.className = "plantoir-number"
  span.textContent = text
  return span
}

// Lettered parts side by side (questionItems.columns): each part a mark and
// what the teacher wrote, in one, two or three columns.
function partsGrid(parts: Array<{ letter: string; body: Node[]; source: Element }>, words: Record<string, string>): HTMLElement {
  const lengths: number[] = []
  let anyBlock = false
  for (const part of parts) {
    lengths.push(visibleLength(part.source))
    anyBlock = anyBlock || holdsABlock(part.source)
  }
  const columns = partColumns(lengths, anyBlock)
  const grid = document.createElement("div")
  grid.className = "plantoir-parts plantoir-columns-" + columns
  grid.style.setProperty("--plantoir-columns", String(columns))
  for (const part of parts) {
    const cell = document.createElement("div")
    cell.className = "plantoir-part"
    const mark = document.createElement("span")
    mark.className = "plantoir-part-mark"
    mark.textContent = fill(words.partMark, { part: part.letter })
    const body = document.createElement("div")
    body.className = "plantoir-part-body"
    for (const node of part.body) {
      body.appendChild(node)
    }
    cell.appendChild(mark)
    cell.appendChild(body)
    grid.appendChild(cell)
  }
  return grid
}

// A numbered item, as the LaTeX handouts' `\q{3}`: the number in the left
// margin, in the first line of what follows it, so the two never part. With no
// number (null) the question's words stand at the margin.
function questionItem(number: string | null, stem: Node[], extraClass: string): HTMLElement {
  const item = document.createElement("div")
  item.className = "plantoir-question " + extraClass
  const body = document.createElement("div")
  body.className = "plantoir-stem"
  for (const node of stem) {
    body.appendChild(node)
  }
  item.appendChild(body)
  if (number === null) {
    item.classList.add("plantoir-unnumbered")
    return item
  }
  let first = body.firstElementChild
  if (first && first.classList.contains("plantoir-quiz")) {
    // A quiz straight under its question's heading: the number goes in the
    // quiz's own first line.
    first = first.firstElementChild
  }
  if (first && /^(P|H[1-6])$/.test(first.tagName)) {
    first.insertBefore(numberSpan(number), first.firstChild)
  } else if (first && first.classList.contains("plantoir-parts") && first.firstElementChild) {
    first.firstElementChild.insertBefore(numberSpan(number), first.firstElementChild.firstChild)
  } else {
    const line = document.createElement("p")
    line.className = "plantoir-number-line"
    line.appendChild(numberSpan(number))
    body.insertBefore(line, body.firstChild)
  }
  return item
}

// An ordered list directly inside a question is its lettered parts.
function letterTheParts(stem: Element, words: Record<string, string>) {
  for (const list of Array.from(stem.querySelectorAll(":scope > ol"))) {
    const start = parseInt(list.getAttribute("start") ?? "1", 10)
    const parts: Array<{ letter: string; body: Node[]; source: Element }> = []
    let index = 0
    for (const item of Array.from(list.children)) {
      if (item.tagName !== "LI") {
        continue
      }
      parts.push({
        letter: partLetter((isNaN(start) ? 1 : start) + index),
        body: Array.from(item.childNodes),
        source: item,
      })
      index += 1
    }
    if (parts.length > 0) {
      // The words before the parts stay on their page with them, as the
      // LaTeX handouts' `\q[n]` keeps a stem with its parts.
      list.previousElementSibling?.classList.add("plantoir-keep-with-next")
      list.replaceWith(partsGrid(parts, words))
    }
  }
}

function paragraphOf(text: string): HTMLElement {
  const paragraph = document.createElement("p")
  paragraph.textContent = text
  return paragraph
}

// What a quiz's choice says, without its box: the words beside the box, then
// whatever follows them (a graph, a picture, code). A copy, for the key.
function choiceSays(choice: Element): Node[] {
  const says: Node[] = []
  const text = choice.querySelector(".plantoir-quiz-choice-text")
  if (text) {
    const line = document.createElement("p")
    for (const node of text.childNodes) {
      line.appendChild(node.cloneNode(true))
    }
    says.push(line)
  }
  for (const node of choice.querySelector(":scope > .plantoir-quiz-choice-more")?.childNodes ?? []) {
    says.push(node.cloneNode(true))
  }
  return says
}

// A quiz's right choices, lettered (ruling 313.8).
function rightChoices(quiz: HTMLElement, choices: HTMLElement[], words: Record<string, string>): HTMLElement | null {
  let correct: number[] = []
  try {
    correct = (JSON.parse(quiz.dataset.quiz ?? "{}") as { correct?: number[] }).correct ?? []
  } catch {
    return null
  }
  const letters = keyLetters(correct)
  const parts: Array<{ letter: string; body: Node[]; source: Element }> = []
  choices.forEach((choice, index) => {
    if (!correct.includes(index)) {
      return
    }
    const body = choiceSays(choice)
    const source = document.createElement("div")
    for (const node of body) {
      source.appendChild(node.cloneNode(true))
    }
    parts.push({ letter: letters[parts.length], body, source })
  })
  return parts.length > 0 ? partsGrid(parts, words) : null
}

// A quiz's explanation, for under its answer: opened, and alone. Its title,
// "Why" say, is never printed (ruling 325, printablePages.quizzes).
function explanationOf(quiz: HTMLElement): Node[] {
  const explanation: Node[] = []
  for (const callout of quiz.querySelectorAll<HTMLElement>(".plantoir-quiz-explain > .callout")) {
    for (const inner of callout.querySelectorAll<HTMLElement>(".callout")) {
      unfold(inner)
    }
    explanation.push(...contentsOf(callout))
  }
  return explanation
}

// A callout's title as it is set, its formulas and blanks included, out of
// the paragraph Quartz puts it in.
function titleNodes(callout: Element): Node[] {
  const inner = callout.querySelector(":scope > .callout-title .callout-title-inner")
  const paragraph = inner?.querySelector(":scope > p")
  const holder = paragraph ?? inner
  return holder ? Array.from(holder.childNodes) : []
}

// A question callout's title as it is set, or as cleanTitle leaves it.
function questionTitle(callout: Element): Node[] {
  const title = titleOf(callout)
  const cleaned = cleanTitle(title)
  if (cleaned !== title) {
    return [document.createTextNode(cleaned)]
  }
  return titleNodes(callout)
}

// The answers in one folded box that holds several, each under a heading of
// its own that is a question label ("### Question 2", ruling 340's 6a): its
// number, and what follows that heading. Whatever comes before the first of
// them keeps the box's title. Null when the box has no such heading: it is one
// answer.
function answersInOneBox(callout: Element, words: Record<string, string>): Entry[] | null {
  const before: Node[] = []
  const found: Entry[] = []
  for (const node of contentsOf(callout)) {
    const element = node.nodeType === Node.ELEMENT_NODE ? (node as Element) : null
    const number =
      element !== null && headingLevel(element) > 0 ? questionNumber(element.textContent ?? "", words.questionLabel) : null
    if (number !== null) {
      const label = [document.createTextNode(fill(words.numberLabel, { n: number }))]
      found.push({ label, question: number, part: null, under: element, body: [], inOneBox: true })
    } else if (found.length > 0) {
      found[found.length - 1].body.push(node)
    } else {
      before.push(node)
    }
  }
  if (found.length === 0) {
    return null
  }
  if (saidBy(before) !== "") {
    const label = [document.createTextNode(cleanTitle(titleOf(callout)))]
    found.unshift({ label, question: null, part: null, under: null, body: before })
  }
  return found
}

// The quizzes in the handout's copy (#511, printablePages.quizzes): each
// one's answer and explanation taken out for the answer key, its buttons,
// feedback and marks removed, its choices back in Markdown order and lettered,
// and every box and blank drawn empty (a copy keeps what a student ticked or
// typed). Returns what the key says for each quiz that can be checked.
function quizzesOnPaper(article: HTMLElement, words: Record<string, string>): Map<Element, Node[]> {
  const keys: Map<Element, Node[]> = new Map()
  for (const quiz of Array.from(article.querySelectorAll<HTMLElement>(".plantoir-quiz"))) {
    const kind = quiz.dataset.quizKind ?? ""
    const choices = Array.from(
      quiz.querySelectorAll<HTMLElement>(".plantoir-quiz-choices > .plantoir-quiz-choice"),
    )
    choices.sort((a, b) => Number(a.dataset.choice ?? 0) - Number(b.dataset.choice ?? 0))
    if (quiz.dataset.quiz !== undefined) {
      const says: Node[] = []
      const right = rightChoices(quiz, choices, words)
      if (right !== null) {
        says.push(right)
      }
      for (const answer of quiz.querySelectorAll(".plantoir-quiz-answer")) {
        says.push(...Array.from(answer.childNodes))
      }
      says.push(...explanationOf(quiz))
      keys.set(quiz, says)
    }
    choices.forEach((choice, index) => {
      choice.parentElement?.appendChild(choice)
      const mark = document.createElement("span")
      mark.className = "plantoir-quiz-paper-letter"
      mark.textContent = fill(words.partMark, { part: partLetter(index + 1) }) + " "
      choice.querySelector(".plantoir-quiz-choice-text")?.before(mark)
    })
    for (const input of Array.from(quiz.querySelectorAll<HTMLInputElement>("input.plantoir-quiz-input, input.plantoir-quiz-blank"))) {
      const drawn = document.createElement("span")
      if (input.classList.contains("plantoir-quiz-blank")) {
        drawn.className = "plantoir-quiz-paper-blank"
        drawn.style.cssText = "display:inline-block;min-width:6em;border-bottom:1px solid currentColor"
        drawn.textContent = "\u00a0"
      } else {
        drawn.className = "plantoir-quiz-paper-box"
        drawn.textContent = kind === "multiple" ? "□ " : "○ "
      }
      input.replaceWith(drawn)
    }
    for (const callout of quiz.querySelectorAll<HTMLElement>(".callout")) {
      unfold(callout)
    }
    unfold(quiz)
  }
  for (const held of article.querySelectorAll(
    ".plantoir-quiz-answer, .plantoir-quiz-explain, .plantoir-quiz-actions, .plantoir-quiz-feedback, " +
      ".plantoir-quiz-mark, .plantoir-quiz-badge, .plantoir-quiz-not-ready, .plantoir-quiz-hint, .plantoir-quiz-score",
  )) {
    held.remove()
  }
  return keys
}

// A quiz's question as it prints: its title, unless that is only the site's
// default for the kind or a question label (the number says it), then the
// rest of the question and its lettered choices.
function quizStem(quiz: Element, words: Record<string, string>): Node[] {
  const stem: Node[] = []
  const title = titleOf(quiz)
  const says = titleNodes(quiz)
  const blankInIt = quiz.querySelector(":scope > .callout-title .plantoir-quiz-paper-blank") !== null
  if (
    blankInIt ||
    (!isGenericTitle(title, "quiz", []) && questionNumber(title, words.questionLabel) === null)
  ) {
    const line = document.createElement("p")
    for (const node of says) {
      line.appendChild(node)
    }
    stem.push(line)
  }
  stem.push(...contentsOf(quiz))
  // The words before the choices stay on their page with them.
  let before: Element | null = null
  for (const node of stem) {
    if (node.nodeType !== Node.ELEMENT_NODE) {
      continue
    }
    const element = node as Element
    if (element.classList.contains("plantoir-quiz-choices")) {
      before?.classList.add("plantoir-keep-with-next")
    }
    before = element
  }
  return stem
}

// The handout, built from a copy of the article. Nothing on the page itself
// is changed.
function buildHandout(mode: Mode, settings: Settings): HTMLElement {
  const words = settings.words
  const page = document.createElement("div")
  page.className = "page"
  const center = document.createElement("div")
  center.className = "center"
  page.appendChild(center)

  const title = document.querySelector(".center h1.article-title")
  const pageTitle = (settings.page?.title ?? "").trim() || (title?.textContent ?? "").trim()
  const original = document.querySelector(".center article")
  const article = (original ? original.cloneNode(true) : document.createElement("article")) as HTMLElement

  for (const control of article.querySelectorAll(
    ".clipboard-button, .expand-button, #mermaid-container, .mermaid-controls",
  )) {
    control.remove()
  }
  // Before anything is lifted or labelled: nothing in it is printed, in any
  // mode, and no heading of it names an answer (#498).
  for (const element of article.querySelectorAll(`[${CURRICULUM}]`)) {
    element.remove()
  }
  // Self-check quizzes (#563, #511): what each one's key says, taken out
  // before anything is numbered, so a heading or a question inside an
  // explanation is never a question of the page's.
  const quizKeys = quizzesOnPaper(article, words)
  const numberText = (number: number | null): string | null =>
    number === null ? null : fill(words.numberLabel, { n: number })

  // The questions, in page order (questionItems): headings that are question
  // labels, self-check quizzes (ruling 313.7), and question callouts that are
  // not inside an answer or a list. A heading in an answer names that answer.
  const questions: Element[] = []
  const questionTitles: string[] = []
  // Each question that is a quiz or a question callout straight under its
  // question's own heading.
  const straightUnder: boolean[] = []
  const isStraightUnder = (element: Element): boolean => {
    const above = element.previousElementSibling
    return above !== null && headingLevel(above) > 0 && questions.includes(above)
  }
  // Headings that say only "Question": they print as typed.
  const unnumberedHeadings: Map<Element, Question> = new Map()
  for (const element of article.querySelectorAll(
    "h1, h2, h3, h4, h5, h6, blockquote.callout[data-callout='question'], blockquote.plantoir-quiz",
  )) {
    if (headingLevel(element) > 0) {
      if (element.closest("[data-plantoir-role='answer'], [data-plantoir-role='question']")) {
        continue
      }
      if (noNumberTyped(element.textContent ?? "", words.questionLabel)) {
        unnumberedHeadings.set(element, { number: null, firstLine: firstLineIn(element.nextElementSibling) })
      }
      if (questionNumber(element.textContent ?? "", words.questionLabel) !== null) {
        questions.push(element)
        questionTitles.push((element.textContent ?? "").trim())
        straightUnder.push(false)
      }
      continue
    }
    if (element.classList.contains("plantoir-quiz")) {
      if (!element.parentElement?.closest("blockquote.callout") && !element.closest("li")) {
        questions.push(element)
        questionTitles.push(cleanTitle(titleOf(element)))
        straightUnder.push(isStraightUnder(element))
      }
      continue
    }
    const kind = (element as HTMLElement).dataset.plantoirRole
    if (
      (kind === "question" || kind === "none") &&
      !element.parentElement?.closest("blockquote.callout") &&
      !element.closest("li")
    ) {
      questions.push(element)
      questionTitles.push(cleanTitle(titleOf(element)))
      straightUnder.push(isStraightUnder(element))
    }
  }
  const numbers = numberQuestions(questionTitles, straightUnder, words.questionLabel)
  const questionOf: Map<Element, Question> = new Map(unnumberedHeadings)
  questions.forEach((element, index) => {
    const firstLine = numbers[index] === null ? firstLineOfCallout(element) : []
    questionOf.set(element, { number: numbers[index], firstLine })
  })
  // What names a question's answer in the key: its number or its first line.
  const labelOf = (question: Question): Node[] => {
    const number = numberText(question.number)
    return number === null ? question.firstLine : [document.createTextNode(number)]
  }

  // The answers, lifted out with where they belong (labels).
  const entries: Entry[] = []
  const openQuestions: Map<Element, Question> = new Map()
  let answerNumber = 0
  for (const node of Array.from(article.querySelectorAll("blockquote.callout"))) {
    const callout = node as HTMLElement
    unfold(callout)
    // A quiz is a question, and what its key says goes with the page's other
    // answers (rulings 313.7 and 313.8). Its title keeps its formulas and
    // blanks, which setTitle would flatten to text (#563).
    const quiz = callout.classList.contains("plantoir-quiz") ? questionOf.get(callout) : undefined
    if (quiz !== undefined) {
      const says = quizKeys.get(callout)
      if (says !== undefined && says.length > 0) {
        entries.push({ label: labelOf(quiz), question: quiz.number, part: null, under: callout, body: says })
      }
      const stem = quizStem(callout, words)
      if (straightUnder[questions.indexOf(callout)]) {
        const inPlace = document.createElement("div")
        inPlace.className = "plantoir-quiz"
        for (const node of stem) {
          inPlace.appendChild(node)
        }
        callout.replaceWith(inPlace)
      } else {
        callout.replaceWith(questionItem(numberText(quiz.number), stem, "plantoir-quiz"))
      }
      continue
    }
    if (callout.closest(".plantoir-quiz")) {
      continue
    }
    const titleText = titleOf(callout)
    if (!article.contains(callout)) {
      // Inside an answer already lifted: it travels with that answer.
      setTitle(callout, cleanTitle(titleText))
      continue
    }
    const calloutRole = callout.dataset.plantoirRole
    const question = questionOf.get(callout)
    if (calloutRole === "answer") {
      const several = answersInOneBox(callout, words)
      if (several !== null) {
        callout.remove()
        entries.push(...several)
        continue
      }
      answerNumber += 1
      const above = nearestAbove(callout, article, openQuestions)
      const under = above !== null ? (openQuestions.get(above) ?? questionOf.get(above) ?? null) : null
      const firstLine = under !== null && under.number === null ? saidBy(under.firstLine) : ""
      const place = answerPlace(
        titleText,
        callout.getAttribute("data-callout") ?? "",
        listItemNumber(callout, article),
        above !== null && !openQuestions.has(above) ? (above.textContent ?? "").trim() : null,
        under !== null ? under.number : null,
        answerNumber,
        words,
        settings.answerTitleWords,
        firstLine !== "" ? firstLine : null,
      )
      let label: Node[] = [document.createTextNode(place.label)]
      if (under !== null && firstLine !== "" && isGenericTitle(titleText, callout.dataset.callout ?? "", settings.answerTitleWords)) {
        // The question's first line as it is set, then what the label adds.
        label = [...firstLineOf(under.firstLine), document.createTextNode(place.label.slice(firstLine.length))]
      }
      callout.remove()
      entries.push({ label, question: place.question, part: place.part, under: above, body: contentsOf(callout) })
    } else if (question !== undefined) {
      // A question callout: folded, its title is the question and its body the
      // answer (decision 1); open, its title and then its body are the
      // question (the director's ruling 499-6).
      const folded = calloutRole === "question"
      const body = contentsOf(callout)
      const stem: Node[] = []
      if (questionNumber(cleanTitle(titleText), words.questionLabel) === null) {
        const line = document.createElement("p")
        line.append(...questionTitle(callout))
        stem.push(line)
      }
      if (folded) {
        entries.push({ label: labelOf(question), question: question.number, part: null, under: callout, body })
      } else {
        stem.push(...body)
      }
      if (straightUnder[questions.indexOf(callout)]) {
        // The heading's own question: its words follow the heading, so they
        // print beside its number and a list in them is its parts.
        callout.replaceWith(...stem)
      } else {
        const item = questionItem(numberText(question.number), stem, "")
        callout.replaceWith(item)
        if (!folded) {
          openQuestions.set(item, question)
        }
      }
    } else if (calloutRole === "question") {
      // In a list or inside another callout: its title stays, as a title.
      const cleaned = cleanTitle(titleText)
      const label = [document.createTextNode(cleaned)]
      entries.push({ label, question: null, part: null, under: null, body: contentsOf(callout) })
      for (const child of Array.from(callout.querySelectorAll(":scope > .callout-content"))) {
        child.remove()
      }
      setTitle(callout, cleaned)
    } else {
      setTitle(callout, cleanTitle(titleText))
      if (boxedOnPaper(callout.getAttribute("data-callout") ?? "")) {
        callout.classList.add("plantoir-boxed")
      }
    }
  }

  const numberedItems: Map<Element, number | null> = new Map()
  for (const [item, question] of openQuestions) {
    numberedItems.set(item, question.number)
  }
  // Question headings become numbered items: the question's number, and what
  // follows it up to the next heading of the same or a higher level.
  for (const heading of questions) {
    const level = headingLevel(heading)
    if (level === 0 || !heading.parentElement) {
      continue
    }
    const stem: Node[] = []
    let next = heading.nextSibling
    while (next) {
      if (next.nodeType === Node.ELEMENT_NODE) {
        const element = next as Element
        const nextLevel = headingLevel(element)
        if (
          (nextLevel > 0 && nextLevel <= level) ||
          element.classList.contains("plantoir-question") ||
          element.matches("section[data-footnotes]")
        ) {
          break
        }
      }
      const following = next.nextSibling
      stem.push(next)
      next = following
    }
    const number = questionOf.get(heading)?.number ?? null
    const item = questionItem(numberText(number), stem, "")
    heading.replaceWith(item)
    numberedItems.set(item, number)
  }
  // Only a quiz's choices are lettered, never a list in its own question.
  for (const stem of article.querySelectorAll(".plantoir-question:not(.plantoir-quiz) > .plantoir-stem")) {
    letterTheParts(stem, words)
  }
  // In a box that holds several answers, a list is lettered only when its
  // question has lettered parts; worked steps typed 1., 2. stay 1., 2.
  const withParts: Set<number | null> = new Set()
  for (const [item, number] of numberedItems) {
    if (item.querySelector(":scope > .plantoir-stem > .plantoir-parts")) {
      withParts.add(number)
    }
  }
  for (const entry of entries) {
    if (entry.inOneBox === true && withParts.has(entry.question)) {
      const holder = document.createElement("div")
      holder.append(...entry.body)
      letterTheParts(holder, words)
      entry.body = Array.from(holder.childNodes)
    }
  }

  if (mode !== "answersOnly") {
    if (title) {
      center.appendChild(title.cloneNode(true))
    }
    const subtitle = (settings.page?.subtitle ?? "").trim()
    if (subtitle !== "") {
      const line = paragraphOf(subtitle)
      line.className = "plantoir-subtitle"
      center.appendChild(line)
    }
    center.appendChild(article)
  }

  if (mode !== "questionsOnly" && entries.length > 0) {
    const answers = document.createElement("div")
    answers.className = "plantoir-answers"
    if (mode === "answersOnly") {
      answers.classList.add("plantoir-answers-only")
    }
    const heading = document.createElement("h1")
    heading.className = "plantoir-answers-title"
    heading.textContent = pageTitle !== "" ? fill(words.answersTitle, { title: pageTitle }) : words.answersHeading
    answers.appendChild(heading)
    let index = 0
    while (index < entries.length) {
      const entry = entries[index]
      let body = entry.body
      if (entry.part === null) {
        index += 1
      } else {
        // One question's parts, gathered under its number, or under its first
        // line when it has none (review N1).
        const parts: Array<{ letter: string; body: Node[]; source: Element }> = []
        while (index < entries.length && entries[index].under === entry.under && entries[index].part !== null) {
          const source = document.createElement("div")
          for (const node of entries[index].body) {
            source.appendChild(node.cloneNode(true))
          }
          parts.push({ letter: entries[index].part as string, body: entries[index].body, source })
          index += 1
        }
        body = [partsGrid(parts, words)]
      }
      if (entry.question !== null) {
        answers.appendChild(questionItem(numberText(entry.question), body, "plantoir-answer"))
        continue
      }
      const titled = document.createElement("div")
      titled.className = "plantoir-answer plantoir-titled"
      if (saidBy(entry.label) !== "") {
        const named = document.createElement("p")
        // On its page with the first of its answer.
        named.className = "plantoir-label plantoir-keep-with-next"
        named.append(...entry.label)
        titled.appendChild(named)
      }
      titled.append(...body)
      answers.appendChild(titled)
    }
    center.appendChild(answers)
  }

  // Line numbers written out: the print layout does not carry the site's
  // line counter across, and every line printed as 1 (measured in Safari).
  // Each block also says how many digits its numbers take, so "100" is never
  // broken into "1 / 0 / 0" by the narrow box the site gives a number (#499,
  // fault 2: Russell's printed listing read 1, 6, 1, 7, ...).
  for (const code of center.querySelectorAll("pre > code")) {
    let number = 0
    for (const line of code.querySelectorAll(":scope > [data-line]")) {
      number += 1
      line.setAttribute("data-plantoir-line", String(number))
      // A blank line holds only a space, which the layout does not break
      // before, so Safari left one straddling the foot of a page with its
      // number cut off (measured, Safari 26.6). A zero-width space in its
      // place breaks like any other line.
      if ((line.textContent ?? "").trim() === "") {
        line.textContent = "\u200b"
      }
    }
    ;(code as HTMLElement).style.setProperty("--plantoir-digits", String(Math.max(2, String(number).length)))
  }
  for (const pre of center.querySelectorAll("pre")) {
    if (pre.querySelector(":scope > code.mermaid")) {
      // A diagram is one picture: scaled to the page, never let out of its
      // box - letting it flow stopped the whole layout (review B2).
      pre.classList.add("plantoir-diagram")
      continue
    }
    // Code flows onto the next page instead of scrolling: the print layout
    // will not split a box that scrolls, and printed a 125-line program on
    // two pages with 6,250 px of each cut off (#499, fault 6).
    pre.classList.add("plantoir-flowing", "plantoir-code")
    const lines = pre.querySelectorAll("[data-line]").length || (pre.textContent ?? "").split("\n").length
    if (lines > SPLITTABLE_LINES) {
      pre.classList.add("plantoir-splittable")
      // Quartz's figure around the code is kept whole too; let it split with
      // its code, or the heading above is stranded alone (review S2).
      const figure = pre.closest("figure")
      if (figure) {
        figure.classList.add("plantoir-splittable")
      }
    }
  }
  markWideTables(center)
  // An SVG with a size and no viewBox cannot be scaled to the page.
  for (const svg of center.querySelectorAll("svg")) {
    if (!svg.getAttribute("viewBox")) {
      const width = parseFloat(svg.getAttribute("width") ?? "")
      const height = parseFloat(svg.getAttribute("height") ?? "")
      if (width > 0 && height > 0) {
        svg.setAttribute("viewBox", `0 0 ${width} ${height}`)
      }
    }
  }
  return page
}

function markWideTables(within: Element) {
  for (const table of within.querySelectorAll("table")) {
    const row = table.querySelector("tr")
    if (row && isWideTable(row.children.length)) {
      table.classList.add("plantoir-wide-table")
    }
  }
}

// Every picture loaded, then given its own size: the print layout measures
// the page before a picture in its frame has loaded, and a picture with no
// size of its own is laid out 0 px tall (#499 fault 6, review B1). Taken from
// the picture's NATURAL size - never from the page on screen, where Quartz
// skipped laying out anything off screen and every picture below the fold
// measured 0 × 0 (since #609 it is laid out, but at the column's size, not
// the paper's). A width the teacher gave (`|300`) is kept.
// False when they had not all arrived by `deadline` (#576: a picture that
// never arrives used to leave "Preparing to print…" up until a reload).
async function imagesReady(within: HTMLElement, deadline: number, timers: Set<number>): Promise<boolean> {
  const waits: Promise<unknown>[] = []
  for (const image of within.querySelectorAll("img")) {
    image.loading = "eager"
    waits.push(image.decode().catch(() => undefined))
  }
  if (!(await finishedBy(Promise.all(waits), deadline, timers))) {
    return false
  }
  for (const image of within.querySelectorAll("img")) {
    const naturalWidth = image.naturalWidth
    const naturalHeight = image.naturalHeight
    if (naturalWidth <= 0 || naturalHeight <= 0) {
      continue
    }
    const given = parseFloat(image.getAttribute("width") ?? "")
    const width = given > 0 ? given : naturalWidth
    image.setAttribute("width", String(Math.round(width)))
    image.setAttribute("height", String(Math.round((width * naturalHeight) / naturalWidth)))
  }
  return true
}

// Whether `work` was done by `deadline` (a Date.now() time, #576). Resolves
// false at the deadline, and its timer is in `timers` until then, so a
// restore can clear it.
function finishedBy(work: Promise<unknown>, deadline: number, timers: Set<number>): Promise<boolean> {
  return new Promise((resolve) => {
    const timer = window.setTimeout(() => {
      timers.delete(timer)
      resolve(false)
    }, Math.max(0, deadline - Date.now()))
    timers.add(timer)
    const done = () => {
      window.clearTimeout(timer)
      timers.delete(timer)
      resolve(true)
    }
    work.then(done, done)
  })
}

// The fallback's frame, finished loading before it is printed (#576). Asked
// to print a frame still fetching a face or a picture, WebKit returns from
// print() at once and prints when the frame has loaded; the page then took
// the frame away, and nothing printed (measured in Safari 26.6, 3 of 3
// forced runs: fonts were still loading at the call every time). Laying the
// handout out first is what asks for its faces, so fonts.ready means
// something. False when the frame had not settled by `deadline`.
async function frameSettled(doc: Document, deadline: number, timers: Set<number>): Promise<boolean> {
  void doc.body.getBoundingClientRect()
  const waits: Promise<unknown>[] = [doc.fonts.ready]
  for (const image of doc.querySelectorAll("img")) {
    const picture = image as HTMLImageElement
    picture.loading = "eager"
    waits.push(picture.decode().catch(() => undefined))
  }
  if (!(await finishedBy(Promise.all(waits), deadline, timers))) {
    return false
  }
  // A face asked for while the others loaded starts a new wait.
  while (doc.fonts.status === "loading") {
    if (!(await finishedBy(doc.fonts.ready, deadline, timers))) {
      return false
    }
  }
  return true
}

function stylesheetsLoaded(doc: Document): Promise<void> {
  const waits: Promise<void>[] = []
  for (const link of doc.querySelectorAll('link[rel="stylesheet"]')) {
    const sheet = link as HTMLLinkElement
    if (sheet.sheet) {
      continue
    }
    waits.push(
      new Promise((resolve) => {
        sheet.addEventListener("load", () => resolve(), { once: true })
        sheet.addEventListener("error", () => resolve(), { once: true })
        setTimeout(resolve, 3000)
      }),
    )
  }
  return Promise.all(waits).then(() => undefined)
}

// ⌘P's faces, put on the page once it has loaded (#577). A browser window prints
// what it has the moment it is asked, so a face first asked for by the print
// styles is too late: its words printed blank. A face is added only once its
// file is here, so until then a word has the next family in its list, and the
// page's own `fonts.ready`, which a diagram waits for before it is drawn, never
// waits for paper. Added by script, they last from page to page, and through the
// change to the print styles. What cannot be had prints in the next family.
// Never asked for before the diagram engine is here: on a slow line they shared
// it, and the screen's diagram came 3 s later. The first page's `load` waits for
// the engine. A page reached by a link inside the site has no `load`, so there the
// engine's own tag is asked: the diagrams' script, which comes before this one in
// every page, has put it there by now if the page needs it.
let paperFacesAskedFor = false
function addPaperFaces(root: string) {
  if (paperFacesAskedFor) {
    return
  }
  paperFacesAskedFor = true
  // The whole address now: by `load` the visitor may be on another page.
  const base = new URL(root, location.href).href
  const ask = () => {
    for (const face of FONT_FACES) {
      void addPaperFace(face, fontFile(base, face.file))
    }
  }
  const engine = document.querySelector('script[src*="mermaid.min.js"]')
  if (document.readyState !== "complete") {
    window.addEventListener("load", ask, { once: true })
  } else if (engine && (window as any).mermaid === undefined) {
    engine.addEventListener("load", ask, { once: true })
    engine.addEventListener("error", ask, { once: true })
  } else {
    ask()
  }
}

async function addPaperFace(face: (typeof FONT_FACES)[number], address: string) {
  try {
    // After what the screen needs.
    const answer = await fetch(address, { priority: "low" } as RequestInit)
    if (!answer.ok) {
      return
    }
    const loaded = new FontFace(face.family, await answer.arrayBuffer(), { weight: face.weight, style: face.style })
    await loaded.load()
    document.fonts.add(loaded)
  } catch {
    // Not to be had: the next family is printed.
  }
}

// The handout's faces, loaded before anything is measured (a line set in a
// fallback face and printed in Latin Modern would not fit where it was put).
// A face that cannot be had in 4 s is printed in the fallback.
async function fontsReady(doc: Document) {
  const loads: Promise<unknown>[] = []
  for (const face of [
    '10.95pt "Plantoir LM Roman"',
    'bold 10.95pt "Plantoir LM Roman"',
    'italic 10.95pt "Plantoir LM Roman"',
    'bold italic 10.95pt "Plantoir LM Roman"',
    'bold 12pt "Plantoir LM Sans"',
    '9pt "Plantoir LM Mono"',
  ]) {
    loads.push(doc.fonts.load(face).catch(() => undefined))
  }
  await Promise.race([Promise.all(loads), new Promise((resolve) => setTimeout(resolve, 4000))])
}

function loadScript(doc: Document, source: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const tag = doc.createElement("script")
    tag.src = source
    tag.onload = () => resolve()
    tag.onerror = () => reject(new Error("the print layout could not be loaded"))
    doc.head.appendChild(tag)
  })
}

// Where a stylesheet link was REALLY fetched from. A link Quartz keeps
// across its page changes (spa-preserve: index.css, and since #494 KaTeX's
// own stylesheet) has a relative href, which after a change of page resolves
// against the NEW page's address - one folder off, a 404 in the print frame
// (#455 review S1, measured). The sheet remembers the address it came from.
function fetchedFrom(link: HTMLLinkElement): string {
  try {
    const sheet = link.sheet as CSSStyleSheet | null
    if (sheet && sheet.href) {
      return sheet.href
    }
  } catch {
    // A sheet from another origin may refuse to be read; its href is absolute.
  }
  return link.href
}

function indexStylesheet(): string | null {
  for (const link of document.head.querySelectorAll('link[rel="stylesheet"]')) {
    const href = fetchedFrom(link as HTMLLinkElement)
    if (/\/index\.css(\?|$)/.test(href)) {
      return href
    }
  }
  return null
}

function makeFrame(paper: Paper): HTMLIFrameElement {
  const box = paperBox(paper)
  const frame = document.createElement("iframe")
  frame.setAttribute("aria-hidden", "true")
  frame.tabIndex = -1
  // ON screen, invisible: off screen, Safari paginates a page every ~8 s.
  frame.style.cssText =
    `position:fixed;left:0;top:0;width:${box.widthIn}in;height:${box.heightIn}in;` +
    "opacity:0;pointer-events:none;border:0;"
  document.body.appendChild(frame)
  const doc = frame.contentDocument!
  doc.open()
  doc.write("<!doctype html><html><head><meta charset=\"utf-8\"></head><body></body></html>")
  doc.close()
  doc.documentElement.className = "plantoir-print-frame"
  doc.documentElement.setAttribute("saved-theme", "light")
  doc.documentElement.lang = document.documentElement.lang
  const base = doc.createElement("base")
  base.href = location.href
  doc.head.appendChild(base)
  return frame
}

// Every stylesheet the page uses, except the site's own (index.css), which
// the print layout reads and rewrites itself. Fonts and maths need theirs,
// or labels lay out in a fallback font. Marked so the layout leaves them be.
// The handout's own faces go in the same way, by full address.
function copyPageStylesheets(doc: Document, indexCss: string | null, root: string) {
  for (const element of document.head.querySelectorAll('link[rel="stylesheet"], style')) {
    let copy: HTMLElement
    if (element instanceof HTMLLinkElement) {
      const href = fetchedFrom(element)
      if (href === indexCss) {
        continue
      }
      // A fresh link to the address the sheet came from, never a copy of a
      // relative href (see fetchedFrom).
      const link = doc.createElement("link")
      link.rel = "stylesheet"
      link.href = href
      copy = link
    } else {
      copy = doc.importNode(element, true) as HTMLElement
    }
    copy.setAttribute("data-pagedjs-ignore", "")
    doc.head.appendChild(copy)
  }
  const faces = doc.createElement("style")
  faces.setAttribute("data-pagedjs-ignore", "")
  faces.textContent = fontFaceRules(new URL(root, location.href).href)
  doc.head.appendChild(faces)
}

// The two corners that change from page to page: the page label, and the
// footer's words, which name the answers on an answer page (footer).
function labelPages(doc: Document, mode: Mode, settings: Settings, pageTitle: string) {
  const words = settings.words
  const pages = Array.from(doc.querySelectorAll(".pagedjs_page")) as HTMLElement[]
  let firstAnswerPage = pages.length
  if (mode === "answersOnly") {
    firstAnswerPage = 0
  } else if (mode === "withAnswersAtTheEnd") {
    const index = pages.findIndex((page) => page.querySelector(".plantoir-answers") !== null)
    if (index >= 0) {
      firstAnswerPage = index
    }
  }
  const answerPages = pages.length - firstAnswerPage
  pages.forEach((page, index) => {
    const answers = index >= firstAnswerPage
    const text = answers
      ? pageLabel("answers", index - firstAnswerPage + 1, answerPages, words)
      : pageLabel("questions", index + 1, firstAnswerPage, words)
    const footer = footerLeft(pageTitle, settings.corners.bottomLeft, answers ? "answers" : "questions", words)
    // No-break spaces: a corner is one line (printRules.cssString).
    page.style.setProperty("--plantoir-page-label", JSON.stringify(text.replace(/ /g, " ")))
    page.style.setProperty("--plantoir-footer-left", JSON.stringify(footer.replace(/ /g, " ")))
  })
}

// A displayed formula wider than the page is set smaller until it fits, as
// LaTeX's \resizebox would - a formula of 59 terms printed to "+ a12" and
// stopped at the paper's edge (#499 review S1). One that would have to
// shrink below printRules.MIN_FORMULA_SCALE is broken between its terms instead, where
// KaTeX breaks a formula in a line of text, so it prints whole and
// readable. Measured in the frame at the paper's width before the layout,
// then the measuring copy is thrown away. A single term wider than the page
// (a huge matrix) still runs off, and the completeness check refuses it.
async function fitWideFormulas(doc: Document, handout: HTMLElement, paper: Paper, indexCss: string | null) {
  if (!handout.querySelector(".katex-display") || !indexCss) {
    return
  }
  const link = doc.createElement("link")
  link.rel = "stylesheet"
  link.href = indexCss
  doc.head.appendChild(link)
  await stylesheetsLoaded(doc)
  const measure = doc.createElement("div")
  measure.style.cssText = `position:absolute;left:0;top:0;width:${paperBox(paper).contentWidthIn}in;visibility:hidden;`
  measure.appendChild(doc.importNode(handout, true))
  doc.body.appendChild(measure)
  // KaTeX's own faces load only once a formula is laid out; measured in a
  // fallback face, a 13-term formula read 799 px for 896 and was not shrunk
  // enough (fix review S1).
  void measure.offsetWidth
  await doc.fonts.ready
  for (const display of measure.querySelectorAll(".katex-display")) {
    const formula = display.querySelector(":scope > .katex") as HTMLElement | null
    const stamp = display.getAttribute("data-plantoir-c")
    if (!formula || stamp === null) {
      continue
    }
    const room = display.getBoundingClientRect().width
    const wide = formula.scrollWidth
    {
      const fit = fitFormula(room, wide)
      const original = handout.querySelector(`.katex-display[data-plantoir-c="${stamp}"]`) as HTMLElement | null
      if (fit.scale !== null) {
        original?.style.setProperty("font-size", fit.scale + "em")
      } else if (fit.wraps) {
        original?.classList.add("plantoir-formula-wraps")
      }
    }
  }
  measure.remove()
  link.remove()
}

// What the print layout must see in the text it is handed, not only in the
// site's stylesheet: it decides where pages break by matching these against
// the handout BEFORE it is placed in the frame, where a rule scoped to the
// frame's <html> matches nothing (measured: the answers did not start on a
// fresh page until this was added). Classes the handout adds, not `:has()`,
// so the layout's own reading of the rules cannot drop them.
function layoutRules(paper: Paper): string {
  const box = paperBox(paper)
  const tallest = Math.max(1, box.contentHeightIn - CAPTION_ROOM_IN)
  return [
    ".plantoir-answers { break-before: page; }",
    ".plantoir-answers-only { break-before: auto; }",
    "h1, h2, h3, h4, h5, h6 { break-after: avoid; }",
    "blockquote.callout, figure:not(.plantoir-splittable), .katex-display, .pl-figure, pre:not(.plantoir-splittable), .plantoir-parts:not(.plantoir-columns-1), .plantoir-number-line { break-inside: avoid; }",
    ".plantoir-number-line, .plantoir-keep-with-next { break-after: avoid; }",
    "figure.plantoir-splittable { break-inside: auto; }",
    "pre.plantoir-flowing, pre.plantoir-flowing > code, .katex-display, .table-container { overflow: visible !important; }",
    "img { content-visibility: visible !important; }",
    // Every picture and drawing kept within one page, scaled down whole
    // (review B2: a 3,134 px diagram printed as three pages of arrows and
    // stopped the layout; a portrait screenshot ran 338 px off its page).
    `img, pre.plantoir-diagram svg, .pl-figure > svg, .pl-figure > img { max-width: 100% !important; max-height: ${tallest}in !important; object-fit: contain; }`,
    `pre.plantoir-diagram svg { width: auto !important; height: auto !important; }`,
    codeBoxRules(""),
  ].join("\n")
}

// The page box for the handout: the paper's size, the corners from the
// course's settings, and the two corners that change from page to page.
function pagedRules(paper: Paper, settings: Settings): string {
  return (
    pageBoxRules(paperBox(paper).size, {
      topLeft: cssPlainString(settings.corners.topLeft),
      topRight: cssString(settings.corners.topRight),
      bottomLeft: "var(--plantoir-footer-left)",
      bottomRight: "var(--plantoir-page-label)",
    }) +
    "\n" +
    layoutRules(paper)
  )
}

// Was everything laid out, and does all of it fit on its page
// (printablePages.completeness)? Counted against the stamps put on the
// handout before it was laid out.
// A piece with no words and no picture in it.
function emptyPiece(element: Element): boolean {
  const words = (element.textContent ?? "").replace(/[\s\u200b]/g, "")
  return words === "" && element.querySelector("img, svg") === null
}

function checkComplete(doc: Document, expected: number): { found: number; overflowing: string[] } {
  const found: Set<string> = new Set()
  const overflowing: string[] = []
  // An UNSPLIT element counts as cut off only when no unsplit copy of it
  // sits whole on a page: Safari leaves copies of table rows in the column
  // the layout throws away while the same rows print whole on the next page
  // (measured, Safari 26.6: the fixture's first two rows at x = 1,920 px
  // beside a 672 px page). Split pieces are judged on their own, above.
  const whole: Set<string> = new Set()
  const cutOff: Map<string, string> = new Map()
  for (const page of doc.querySelectorAll(".pagedjs_page")) {
    const area = page.querySelector(".pagedjs_page_content") ?? page.querySelector(".pagedjs_area")
    if (!area) {
      continue
    }
    const edge = area.getBoundingClientRect()
    for (const element of page.querySelectorAll("[data-plantoir-c]")) {
      const id = element.getAttribute("data-plantoir-c") ?? ""
      found.add(id)
      const view = doc.defaultView
      const shown = view ? view.getComputedStyle(element).display !== "none" : true
      const rect = element.getBoundingClientRect()
      if (!shown) {
        continue
      }
      // A piece of an element the layout split between pages. An EMPTY one
      // is no loss: Safari splits a line of code before its words, leaving an
      // empty 4 px piece whose box reaches into the column the layout throws
      // away while "import SwiftUI" prints on the next page (counted, it
      // refused MVVM Review on both papers; measured, Safari 26.6). Any other
      // piece is measured, and what it loses is lost - never excused by a
      // whole copy elsewhere, because its other pieces hold OTHER words.
      // Skipping every split piece printed a 60-line formula and a 90-line
      // table row half-missing while saying nothing was lost (fix review B1).
      const split = element.hasAttribute("data-split-to") || element.hasAttribute("data-split-from")
      if (split && emptyPiece(element)) {
        continue
      }
      if (element instanceof (view as unknown as typeof window).HTMLImageElement) {
        // A picture that loaded but was laid out with no height is missing
        // from the page as surely as one cut off (review B1).
        if (element.naturalWidth > 0 && rect.height < 1) {
          overflowing.push(id + " (a picture with no height)")
          continue
        }
      }
      if (rect.width <= 0 && rect.height <= 0) {
        if (!split) {
          whole.add(id)
        }
        continue
      }
      // A displayed formula's box is always the column's width; the formula
      // inside it is what runs off the page (review S1).
      // Its own box never grows, so it is the formula's scroll width that
      // says (measured: a 59-term formula's box 724 px, its width 4,342).
      const inner = element.classList.contains("katex-display") ? element.querySelector(":scope > .katex") : null
      if (inner && inner.scrollWidth > inner.clientWidth + OVERFLOW_TOLERANCE) {
        overflowing.push(`${id} a formula ${inner.scrollWidth - inner.clientWidth}px too wide`)
        continue
      }
      // Piece by piece (getClientRects): what lies in the column the layout
      // throws away, or below the page, is lost height; what runs past the
      // page's right or left edge in its own column is lost width. A line's
      // leading may hang below the page by LEADING_TOLERANCE without losing a
      // letter (Safari left 2 px of a 15 px line of code there, measured).
      let lostHeight = 0
      let lostWidth = 0
      for (const piece of Array.from(element.getClientRects())) {
        if (piece.width <= 0 && piece.height <= 0) {
          continue
        }
        if (piece.left >= edge.right - OVERFLOW_TOLERANCE) {
          lostHeight += piece.height
          continue
        }
        lostHeight += Math.max(0, piece.bottom - Math.max(edge.bottom, piece.top))
        lostWidth = Math.max(lostWidth, piece.right - edge.right, edge.left - piece.left)
      }
      if (lostHeight > LEADING_TOLERANCE || lostWidth > OVERFLOW_TOLERANCE) {
        const past = Math.max(lostHeight, lostWidth)
        const what = element.className && typeof element.className === "string" ? "." + element.className.split(" ")[0] : ""
        const reason = `${id} ${element.tagName.toLowerCase()}${what} ${Math.round(past)}px`
        if (split) {
          overflowing.push(reason)
        } else {
          cutOff.set(id, reason)
        }
      } else if (!split) {
        whole.add(id)
      }
    }
  }
  for (const [id, reason] of cutOff) {
    if (!whole.has(id)) {
      overflowing.push(reason)
    }
  }
  return { found: found.size, overflowing: Array.from(new Set(overflowing)) }
}

function say(status: Element | null, text: string) {
  if (status) {
    status.textContent = text
  }
}

async function printHandout(mode: Mode, paper: Paper, box: HTMLElement, settings: Settings) {
  if (busy) {
    return
  }
  const words = settings.words
  const status = box.querySelector(".plantoir-print-status")
  const menu = box.querySelector("details.plantoir-print-menu-box") as HTMLDetailsElement | null
  if (menu) {
    menu.open = false
  }

  // Plantoir's own preview cannot print or open a window, so it asks the app
  // to open this page in the teacher's web browser, which prints it at once
  // (shared-rules.json -> printablePages.previewPane).
  const app = (window as unknown as {
    webkit?: { messageHandlers?: { plantoirPrint?: { postMessage: (message: unknown) => void } } }
  }).webkit?.messageHandlers?.plantoirPrint
  if (app) {
    say(status, words.openingInBrowser)
    app.postMessage({ mode, paper, url: location.href.split("#")[0] })
    setTimeout(() => say(status, ""), 6000)
    return
  }

  busy = true
  say(status, words.preparing)
  // One budget for everything "Preparing to print…" waits on, from the press
  // to the print (#576, printOutcome).
  const deadline = Date.now() + PRINT_BUDGET_MS
  const timers: Set<number> = new Set()
  const undo: Array<() => void> = []
  const html = document.documentElement
  const theme = html.getAttribute("saved-theme")
  let frame: HTMLIFrameElement | null = null
  let restored = false
  const restore = () => {
    if (restored) {
      return
    }
    restored = true
    for (const timer of timers) {
      window.clearTimeout(timer)
    }
    timers.clear()
    for (const step of undo) {
      step()
    }
    undo.length = 0
    if (theme === "dark") {
      html.setAttribute("saved-theme", "dark")
      document.dispatchEvent(new CustomEvent("themechange", { detail: { theme: "dark" } }))
    }
    frame?.remove()
    busy = false
  }

  try {
    // Diagrams are drawn for the theme on screen: draw them light first on a
    // dark page (never written to the reader's saved preference). And wait
    // for them on EVERY page: opened from Plantoir's preview, Print starts at
    // the first page load, before Quartz has drawn anything, and a light page
    // printed every diagram as its source text (implementation review B1,
    // measured: 0 of 5 drawn in Chrome, Mermaid source in Safari's PDF).
    // Returns at once when every diagram is already drawn.
    const diagrams = Array.from(document.querySelectorAll(".center code.mermaid"))
    if (theme === "dark") {
      html.setAttribute("saved-theme", "light")
      document.dispatchEvent(new CustomEvent("themechange", { detail: { theme: "light" } }))
    }
    if (diagrams.length > 0) {
      await diagramsRedrawn(diagrams, 8000)
    }
    for (const prepare of hooks.plantoirPrint?.prepare ?? []) {
      await prepare()
    }

    const root = box.dataset.root ?? "./"
    const pageTitle =
      (settings.page?.title ?? "").trim() ||
      (document.querySelector(".center h1.article-title")?.textContent ?? "").trim()
    // The budget ran out at `stage`: nothing is printed (outOfTimeBeforePrint).
    const gaveUp = (stage: BudgetStage) => {
      console.warn(`Plantoir: this handout was not printed: ${stage} had not finished after ${PRINT_BUDGET_MS / 1000} s.`)
      if (outOfTimeBeforePrint(stage) === "putBackCouldNotPrint") {
        say(status, words.couldNotPrepare)
      }
      restore()
    }
    const handout = buildHandout(mode, settings)
    if (!(await imagesReady(handout, deadline, timers))) {
      gaveUp("pictures")
      return
    }
    // Counted before the layout sees it (completeness).
    let expected = 0
    for (const element of handout.querySelectorAll(COUNTED)) {
      element.setAttribute("data-plantoir-c", String(expected))
      expected += 1
    }
    frame = makeFrame(paper)
    const doc = frame.contentDocument!
    const indexCss = indexStylesheet()
    copyPageStylesheets(doc, indexCss, root)
    await fontsReady(doc)
    await fitWideFormulas(doc, handout, paper, indexCss)

    // The print layout runs inside the same budget (#576 review: a page whose
    // layout never finished left "Preparing to print…" up for good). Running
    // out of time is NOT a reason to try the fallback: nothing is printed.
    let paginated = false
    let outOfTime: BudgetStage | null = null
    try {
      const script = loadScript(doc, root + "static/pagedjs/paged.min.js")
      if (!(await finishedBy(script, deadline, timers))) {
        outOfTime = "printLayoutScript"
        throw new Error("out of time")
      }
      await script
      const engine = (frame.contentWindow as unknown as {
        PagedModule?: { Previewer: new () => { preview: Function } }
      }).PagedModule
      if (!engine || !indexCss) {
        throw new Error("no print layout")
      }
      await stylesheetsLoaded(doc)
      await fontsReady(doc)
      const previewer = new engine.Previewer()
      const content = doc.importNode(handout, true)
      const laidOut: Promise<unknown> = previewer.preview(content, [indexCss, { [location.href]: pagedRules(paper, settings) }], doc.body)
      if (!(await finishedBy(laidOut, deadline, timers))) {
        outOfTime = "printLayout"
        throw new Error("out of time")
      }
      await laidOut
      labelPages(doc, mode, settings, pageTitle)
      paginated = true
    } catch {
      paginated = false
    }
    if (outOfTime !== null) {
      gaveUp(outOfTime)
      return
    }
    if (paginated) {
      const pictures: Promise<unknown>[] = []
      for (const image of doc.querySelectorAll("img")) {
        pictures.push((image as HTMLImageElement).decode().catch(() => undefined))
      }
      if (!(await finishedBy(Promise.all(pictures), deadline, timers))) {
        gaveUp("printLayoutPictures")
        return
      }
      const result = checkComplete(doc, expected)
      doc.documentElement.setAttribute("data-plantoir-print-path", "paged")
      doc.documentElement.setAttribute("data-plantoir-expected", String(expected))
      doc.documentElement.setAttribute("data-plantoir-found", String(result.found))
      doc.documentElement.setAttribute("data-plantoir-overflowing", String(result.overflowing.length))
      if (!mayPrint(expected, result.found, result.overflowing.length)) {
        // Nothing is printed with anything missing (completeness).
        console.warn(
          `Plantoir: this handout was not printed: ${expected - result.found} of ${expected} pieces were not laid out, ` +
            `${result.overflowing.length} ran off their page: ` +
            result.overflowing.slice(0, 20).join(", "),
        )
        say(status, words.incomplete)
        restore()
        return
      }
    } else {
      // Without the print layout the browser lays the handout out itself:
      // everything prints, corners only where the browser prints margin
      // boxes, one count for the document. Said in the console and on the
      // frame, so the browser check fails if the fixture ever takes it.
      console.warn("Plantoir: the print layout could not be used; the browser laid this handout out itself.")
      doc.body.innerHTML = ""
      if (indexCss) {
        const link = doc.createElement("link")
        link.rel = "stylesheet"
        link.href = indexCss
        doc.head.appendChild(link)
      }
      const rules = doc.createElement("style")
      rules.textContent = document.getElementById("plantoir-print-page")?.textContent ?? ""
      doc.head.appendChild(rules)
      doc.body.appendChild(doc.importNode(handout, true))
      doc.documentElement.setAttribute("data-plantoir-print-path", "fallback")
      await stylesheetsLoaded(doc)
      if (!(await frameSettled(doc, deadline, timers))) {
        gaveUp("frameSettled")
        return
      }
    }

    // The page is put back once the print is known to have happened
    // (printOutcome, #576), never left light with a dead button (review N4).
    // Heard on BOTH windows: Safari sends the frame's print events to the
    // page's own window and never to the frame's (measured, 0 of 8 sheets),
    // and headless Chrome to the frame's. The words on the button go when
    // the print begins, not before it is asked for.
    const view = frame.contentWindow!
    let sawBefore = false
    let sawAfter = false
    let returned = false
    const settle = (moment: PrintMoment) => {
      const outcome = printOutcome(moment, sawBefore, sawAfter)
      if (outcome === "keepWaiting") {
        return
      }
      say(status, outcome === "putBackCouldNotPrint" ? words.couldNotPrepare : "")
      restore()
    }
    const onBefore = () => {
      sawBefore = true
      say(status, "")
      if (returned) {
        settle("beforeprint")
      }
    }
    const onAfter = () => {
      sawAfter = true
      if (returned) {
        settle("afterprint")
      }
    }
    for (const target of [window, view]) {
      target.addEventListener("beforeprint", onBefore)
      target.addEventListener("afterprint", onAfter)
      undo.push(() => {
        target.removeEventListener("beforeprint", onBefore)
        target.removeEventListener("afterprint", onAfter)
      })
    }
    view.focus()
    view.print()
    returned = true
    settle("printReturned")
    if (!restored) {
      // Returned with nothing sent: a print put off until the frame has
      // loaded (WebKit), or one that will never come. Wait out the budget,
      // and never less than PRINT_LAST_WAIT_MS, so a print put off just
      // before the budget ran out is not cut off at once.
      const timer = window.setTimeout(() => {
        timers.delete(timer)
        settle("outOfTime")
      }, Math.max(PRINT_LAST_WAIT_MS, deadline - Date.now()))
      timers.add(timer)
    }
  } catch {
    say(status, words.couldNotPrepare)
    restore()
  }
}

// ⌘P on every page, printable or not: a dark page prints in light colours. Its
// diagrams cannot be drawn again in time, and drawn while it prints their words
// are measured wrongly and cut off (#577), so the stylesheet inverts them
// (review S5). Nobody is told of a change of theme: a diagram would answer it.
// A diagram not drawn yet, on a slow line, may be drawn in the print: light, so
// it is not inverted, and it is drawn again for the dark page afterwards.
let notDrawnYet = false
function darkPageForPaper() {
  const html = document.documentElement
  if (busy || html.getAttribute("saved-theme") !== "dark") {
    return
  }
  // A diagram drawn dark keeps the dark colours it was drawn with, so
  // that inverting it as a whole gives dark lines and words on light
  // shapes; flipping only the page's colours left light words on light
  // shapes (measured in Chrome).
  const page = getComputedStyle(html)
  notDrawnYet = false
  for (const diagram of document.querySelectorAll(".center pre:has(> code.mermaid)")) {
    const drawing = diagram.querySelector("code.mermaid > svg")
    if (!drawing) {
      notDrawnYet = true
      continue
    }
    drawing.classList.add(DRAWN_DARK)
    for (const name of DIAGRAM_COLOURS) {
      ;(diagram as HTMLElement).style.setProperty(name, page.getPropertyValue(name))
    }
  }
  html.classList.add(FROM_DARK)
  html.setAttribute("saved-theme", "light")
}

function darkPageBack() {
  const html = document.documentElement
  if (!html.classList.contains(FROM_DARK)) {
    return
  }
  for (const diagram of document.querySelectorAll(".center pre:has(> code.mermaid)")) {
    diagram.querySelector("code.mermaid > svg")?.classList.remove(DRAWN_DARK)
    for (const name of DIAGRAM_COLOURS) {
      ;(diagram as HTMLElement).style.removeProperty(name)
    }
  }
  html.classList.remove(FROM_DARK)
  html.setAttribute("saved-theme", "dark")
  if (notDrawnYet) {
    notDrawnYet = false
    document.dispatchEvent(new CustomEvent("themechange", { detail: { theme: "dark" } }))
  }
}

window.addEventListener("beforeprint", darkPageForPaper)
window.addEventListener("afterprint", darkPageBack)

document.addEventListener("nav", () => {
  const html = document.documentElement
  html.classList.remove(PRINTABLE, FROM_DARK)

  const line = document.querySelector(
    ".plantoir-meta-line[data-plantoir-printable]",
  ) as HTMLElement | null
  if (!line) {
    return
  }
  const box = line.querySelector("div.plantoir-print") as HTMLElement | null
  const settings = readSettings(line)
  if (!settings) {
    return
  }
  stampRoles(settings)
  stampCurriculum(settings)
  const article = document.querySelector(".center article")
  if (article) {
    markWideTables(article)
  }
  // Code keeps its box under ⌘P too (paperLook.code); a diagram is no code.
  // And its numbers a box as wide as its longest: under ⌘P "100" printed as
  // "10" over "0" until the digits went with it (#499 review S2).
  for (const pre of document.querySelectorAll(".center article pre")) {
    if (!pre.querySelector(":scope > code.mermaid")) {
      pre.classList.add("plantoir-code")
      const code = pre.querySelector(":scope > code") as HTMLElement | null
      if (code) {
        const lines = code.querySelectorAll(":scope > [data-line]").length
        code.style.setProperty("--plantoir-digits", String(Math.max(2, String(lines).length)))
      }
    }
  }
  html.classList.add(PRINTABLE)
  // Not on a page that hands out a PDF of its own: the site may carry no faces
  // then (page_features.install_gated_assets), so that page declares them instead
  // (PlantoirMetaLine.pageRules).
  if (box) {
    addPaperFaces(box.dataset.root ?? "./")
  }

  if (box) {
    const menu = box.querySelector("details.plantoir-print-menu-box") as HTMLDetailsElement | null
    // A page with no answers offers questions only: the other two would print
    // a title alone (printablePages.modes.menu, #499 plan review N5). A quiz
    // that can be checked is an answer (ruling 313.9).
    const hasAnswers =
      document.querySelector(
        '.center article blockquote.callout[data-plantoir-role="answer"], .center article blockquote.callout[data-plantoir-role="question"], .center article .plantoir-quiz[data-quiz]',
      ) !== null
    if (!hasAnswers) {
      for (const button of box.querySelectorAll(
        'button[data-mode="answersOnly"], button[data-mode="withAnswersAtTheEnd"]',
      )) {
        ;(button as HTMLElement).hidden = true
      }
    }
    const radios = Array.from(box.querySelectorAll('input[name="plantoir-print-paper"]')) as HTMLInputElement[]
    const kept = rememberedPaper()
    for (const radio of radios) {
      radio.checked = radio.value === kept
      const choose = () => {
        if (radio.checked && PAPERS.includes(radio.value as Paper)) {
          rememberPaper(radio.value as Paper)
        }
      }
      radio.addEventListener("change", choose)
      window.addCleanup(() => radio.removeEventListener("change", choose))
    }
    const chosenPaper = (): Paper => {
      for (const radio of radios) {
        if (radio.checked && PAPERS.includes(radio.value as Paper)) {
          return radio.value as Paper
        }
      }
      return "portrait"
    }
    for (const button of box.querySelectorAll("button[data-mode]")) {
      const press = () => {
        const wanted = (button as HTMLElement).dataset.mode as Mode
        if (MODES.includes(wanted)) {
          printHandout(wanted, chosenPaper(), box, settings)
        }
      }
      button.addEventListener("click", press)
      window.addCleanup(() => button.removeEventListener("click", press))
    }
    if (menu) {
      // Escape, or a click anywhere else, closes the menu. Inside the menu,
      // Escape is kept from the site's own Escape handler, which hides the
      // search and moved focus to the search button (#499 review N2).
      const onMenuKey = (event: KeyboardEvent) => {
        if (event.key === "Escape" && menu.open) {
          event.stopPropagation()
          menu.open = false
          ;(menu.querySelector("summary") as HTMLElement | null)?.focus()
        }
      }
      const onKey = (event: KeyboardEvent) => {
        if (event.key === "Escape" && menu.open) {
          menu.open = false
        }
      }
      menu.addEventListener("keydown", onMenuKey)
      const onClick = (event: MouseEvent) => {
        if (menu.open && !menu.contains(event.target as Node)) {
          menu.open = false
        }
      }
      document.addEventListener("keydown", onKey)
      document.addEventListener("click", onClick)
      window.addCleanup(() => {
        menu.removeEventListener("keydown", onMenuKey)
        document.removeEventListener("keydown", onKey)
        document.removeEventListener("click", onClick)
      })
    }
  }

  // ⌘P: questions only, laid out by the browser (decision 7).
  // Titles lose "(click to expand)" on paper too (decision 5), and get their
  // own words back afterwards.
  const titlesBefore: Map<Element, string> = new Map()
  const beforePrint = () => {
    if (busy) {
      return
    }
    for (const inner of document.querySelectorAll(".center article .callout-title-inner")) {
      const shown = (inner.textContent ?? "").trim()
      const cleaned = cleanTitle(shown)
      if (cleaned !== shown) {
        titlesBefore.set(inner, inner.innerHTML)
        inner.textContent = cleaned
      }
    }
  }
  const afterPrint = () => {
    for (const [inner, markup] of titlesBefore) {
      inner.innerHTML = markup
    }
    titlesBefore.clear()
  }
  window.addEventListener("beforeprint", beforePrint)
  window.addEventListener("afterprint", afterPrint)
  window.addCleanup(() => {
    window.removeEventListener("beforeprint", beforePrint)
    window.removeEventListener("afterprint", afterPrint)
  })

  // Opened by Plantoir's preview to print: start at once, once, with the
  // way of printing and the paper chosen there (previewPane).
  const asked = /^#plantoir-print=([A-Za-z]+)(?:&paper=([A-Za-z]+))?$/.exec(location.hash)
  if (box && asked) {
    history.replaceState(history.state, "", location.pathname + location.search)
    const wanted = asked[1] as Mode
    const paper: Paper = asked[2] === "landscape" ? "landscape" : "portrait"
    if (MODES.includes(wanted)) {
      printHandout(wanted, paper, box, settings)
    }
  }
})
