// Self-check quizzes (#563): the page's half, in the student's browser.
//
// The transformer (plugins/transformers/plantoirQuizzes.ts) left each quiz as
// Quartz's callout with real radio buttons, checkboxes or text boxes, its
// answer and explanation hidden. This adds Check and Show answer, the
// feedback, the shuffle, keyboard folding, and - after the page's last quiz -
// the score for this page in this browser. It does nothing on a page with no
// quiz (no listener, no request), and nothing here ever asks the network for
// anything: the answers are in the page, and this is a self-check.
//
// The rules (accepts, shuffledOrder) are quizRules.ts's, the same file the
// transformer decided what each quiz is with. The words are
// contracts/shared-rules.json -> quizCallouts.words.site, which the build
// writes into quartz/plantoir_quiz.json on every build and esbuild bundles in
// here.

import settings from "../../plantoir_quiz.json"
import { accepts, blanksFeedback, filledWords, parseAnswerLine, shuffledOrder } from "../../plugins/transformers/quizRules"

const WORDS = ((settings as { words?: Record<string, string> }).words ?? {}) as Record<string, string>

// The page's slug and the site's root path, as Quartz's util/path works them
// out (getFullSlug, pathToRoot) - written out here because each of the site's
// scripts is bundled on its own, and importing util/path would put a second
// copy of the whole module into postscript.js (measured: 3,266 bytes).
function pageSlug(): string {
  return document.body.dataset.slug ?? ""
}

function siteRootPath(slug: string): string {
  const ups: string[] = []
  const parts = slug.split("/").filter((part) => part !== "")
  for (let index = 0; index < parts.length - 1; index += 1) {
    ups.push("..")
  }
  return ups.length === 0 ? "." : ups.join("/")
}

function word(key: string, values: Record<string, string | number> = {}): string {
  return filledWords(WORDS[key] ?? "", values)
}

type Saved = { v: 1; quizzes: Record<string, { hash: string; firstTry: boolean }> }

function storageGet(key: string): string | null {
  try {
    return window.localStorage.getItem(key)
  } catch {
    return null
  }
}

function storageSet(key: string, value: string) {
  try {
    window.localStorage.setItem(key, value)
  } catch {
    // A browser that refuses storage simply forgets.
  }
}

function storageRemove(key: string) {
  try {
    window.localStorage.removeItem(key)
  } catch {
    // As above.
  }
}

function readSaved(key: string): Saved {
  const text = storageGet(key)
  if (text !== null) {
    try {
      const parsed = JSON.parse(text) as Saved
      if (parsed && parsed.v === 1 && typeof parsed.quizzes === "object" && parsed.quizzes !== null) {
        return parsed
      }
    } catch {
      // A damaged entry is the same as none.
    }
  }
  return { v: 1, quizzes: {} }
}

function made<K extends keyof HTMLElementTagNameMap>(tag: K, className: string, text = ""): HTMLElementTagNameMap[K] {
  const element = document.createElement(tag)
  element.className = className
  if (text !== "") {
    element.textContent = text
  }
  return element
}

// Growing content inside an open callout: Quartz fixed the callout's height
// when it was drawn or opened (callout.inline.ts), which would clip feedback,
// a revealed answer or an explanation measured while hidden (#563 plan M9).
function freeOpenCallouts(from: HTMLElement) {
  let current: HTMLElement | null = from
  while (current !== null) {
    if (current.classList.contains("callout") && !current.classList.contains("is-collapsed")) {
      current.style.maxHeight = ""
    }
    current = current.parentElement
  }
}

// Folding by keyboard (review S6): Quartz's fold titles listen for clicks
// only, and a folded callout's content stays focusable. Inside a quiz, a
// fold title is a button, and folded content is inert until opened.
function syncFold(callout: HTMLElement) {
  const title = callout.querySelector(":scope > .callout-title") as HTMLElement | null
  const content = callout.querySelector(":scope > .callout-content") as HTMLElement | null
  const collapsed = callout.classList.contains("is-collapsed")
  if (title !== null && callout.classList.contains("is-collapsible")) {
    title.setAttribute("role", "button")
    title.setAttribute("tabindex", "0")
    title.setAttribute("aria-expanded", collapsed ? "false" : "true")
  }
  if (content !== null) {
    content.inert = collapsed
  }
}

// Mermaid sizes each box by measuring its words, and words inside a hidden
// explanation measure nothing: its diagram came out with no words in it (#511,
// measured). So the diagrams of an explanation are drawn again as it is shown,
// from the lines they were typed as, kept here before Mermaid replaces them.
// Only those, never the page's others: a tall one above the quiz goes back to
// its short lines while it is drawn again, and WebKit moved the page (measured).
const diagramLines = new WeakMap<HTMLElement, string>()
// One after another: two explanations shown in the same instant were given the
// same Mermaid id in Chrome, and one drawing landed inside the other.
let drawing: Promise<void> = Promise.resolve()

async function drawAgain(diagrams: HTMLElement[]) {
  const mermaid = (window as any).mermaid
  if (mermaid === undefined) {
    // Not drawn yet: the first drawing will measure them shown.
    return
  }
  for (const diagram of diagrams) {
    const lines = diagramLines.get(diagram)
    if (lines !== undefined) {
      diagram.removeAttribute("data-processed")
      diagram.innerHTML = lines
    }
  }
  await mermaid.run({ nodes: diagrams })
  // A pie chart's box is fitted to what was drawn, as mermaid.inline.ts fits
  // it, or a title wider than the pie is cut off.
  for (const diagram of diagrams) {
    const chart = diagram.querySelector<SVGSVGElement>('svg[aria-roledescription="pie"]')
    if (chart !== null) {
      const drawn = chart.getBBox()
      const pad = 8
      chart.setAttribute("viewBox", `${drawn.x - pad} ${drawn.y - pad} ${drawn.width + pad * 2} ${drawn.height + pad * 2}`)
      chart.style.maxWidth = `${drawn.width + pad * 2}px`
    }
  }
}

// The answer key prints an explanation no student has opened (#511, ruling
// 313.8), so before a handout is made (print.inline.ts awaits this) the
// diagrams of every hidden one are drawn as if it were shown: laid out over
// the page, unseen, and put back at once. An explanation already open has its
// diagrams drawn already. Registered once per page load.
async function drawHiddenExplanations() {
  const putBack: Array<() => void> = []
  const diagrams: HTMLElement[] = []
  for (const wrapper of document.querySelectorAll<HTMLElement>(".plantoir-quiz-explain[hidden]")) {
    const inside = wrapper.querySelectorAll<HTMLElement>("code.mermaid")
    if (inside.length === 0) {
      continue
    }
    diagrams.push(...inside)
    const folded = Array.from(wrapper.querySelectorAll<HTMLElement>(".callout.is-collapsed"))
    const style = wrapper.style.cssText
    putBack.push(() => {
      wrapper.style.cssText = style
      wrapper.hidden = true
      for (const callout of folded) {
        callout.classList.add("is-collapsed")
      }
    })
    for (const callout of folded) {
      callout.classList.remove("is-collapsed")
    }
    wrapper.style.cssText = "position:absolute;left:0;right:0;visibility:hidden;pointer-events:none"
    wrapper.hidden = false
  }
  if (diagrams.length === 0) {
    return
  }
  drawing = drawing.then(() => drawAgain(diagrams)).catch(() => {})
  await drawing
  for (const step of putBack) {
    step()
  }
}

const printHooks = window as unknown as {
  plantoirPrint?: { prepare: Array<() => Promise<void>> }
  plantoirQuizzesHooked?: boolean
}
if (!printHooks.plantoirPrint) {
  printHooks.plantoirPrint = { prepare: [] }
}
if (!printHooks.plantoirQuizzesHooked) {
  printHooks.plantoirQuizzesHooked = true
  printHooks.plantoirPrint.prepare.push(drawHiddenExplanations)
}

let instances = 0

type Quiz = {
  root: HTMLElement
  id: string
  hash: string
  kind: string
  answered: () => boolean
  reset: () => void
  restoreOrder: () => void
  reapplyOrder: () => void
}

function setUp(root: HTMLElement, record: (quiz: Quiz, right: boolean) => void, cleanups: Array<() => void>): Quiz | null {
  root.dataset.built = "true"
  const kind = root.dataset.quizKind ?? ""
  // Every collapsible callout in the quiz, the quiz's own fold included.
  const folds: HTMLElement[] = []
  if (root.classList.contains("is-collapsible")) {
    folds.push(root)
  }
  for (const inner of root.querySelectorAll<HTMLElement>(".callout.is-collapsible")) {
    folds.push(inner)
  }
  for (const fold of folds) {
    syncFold(fold)
  }
  if (kind === "notReady" || kind === "") {
    return null
  }
  instances += 1
  const instance = instances
  const content = root.querySelector(":scope > .callout-content") as HTMLElement | null
  if (content === null) {
    return null
  }
  let data: { correct?: number[]; answers?: string[] } = {}
  try {
    data = JSON.parse(root.dataset.quiz ?? "{}")
  } catch {
    data = {}
  }

  // Ids of this instance's own: a quiz shown twice (a transclusion) must not
  // share its label, its select-all line or a choice's description with the
  // other copy (review S5) - every id in it that the page already holds is
  // renamed, and what points at it inside this quiz follows.
  for (const owner of Array.from(root.querySelectorAll<HTMLElement>("[id]"))) {
    const id = owner.id
    if (document.querySelectorAll(`[id="${CSS.escape(id)}"]`).length < 2) {
      continue
    }
    const renamed = `${id}-${instance}`
    for (const attribute of ["aria-labelledby", "aria-describedby"]) {
      for (const pointer of root.querySelectorAll(`[${attribute}="${CSS.escape(id)}"]`)) {
        pointer.setAttribute(attribute, renamed)
      }
    }
    owner.id = renamed
  }

  const fieldset = root.querySelector(".plantoir-quiz-choices") as HTMLFieldSetElement | null
  const choices = fieldset ? Array.from(fieldset.querySelectorAll<HTMLElement>(":scope > .plantoir-quiz-choice")) : []
  const inputs: HTMLInputElement[] = []
  for (const choice of choices) {
    const input = choice.querySelector("input.plantoir-quiz-input") as HTMLInputElement | null
    if (input !== null) {
      input.name = `plantoir-quiz-${instance}`
      inputs.push(input)
    }
  }
  const blanks = Array.from(root.querySelectorAll<HTMLInputElement>("input.plantoir-quiz-blank"))
  blanks.sort((a, b) => Number(a.dataset.blank ?? 0) - Number(b.dataset.blank ?? 0))
  // A blank in a folding quiz's title: a click into it is typing, not
  // folding (Quartz's listener sits on the title).
  const keepClickInBox = (event: Event) => event.stopPropagation()
  for (const blank of blanks) {
    if (blank.closest(".callout-title") !== null) {
      blank.addEventListener("click", keepClickInBox)
      cleanups.push(() => blank.removeEventListener("click", keepClickInBox))
    }
  }

  // The shuffle: by moving the choices, so reading and Tab order follow
  // what is seen. Markdown order comes back for printing.
  const markdownOrder = choices.slice()
  let shuffled = choices.slice()
  if (root.dataset.quizShuffle === "true" && fieldset !== null && choices.length > 1) {
    const order = shuffledOrder(choices.length, Math.random)
    shuffled = []
    for (const place of order) {
      shuffled.push(choices[place])
    }
    for (const choice of shuffled) {
      fieldset.appendChild(choice)
    }
  }
  const placeInOrder = (order: HTMLElement[]) => {
    if (fieldset === null || root.dataset.quizShuffle !== "true") {
      return
    }
    for (const choice of order) {
      fieldset.appendChild(choice)
    }
  }

  // Check, Show answer, and what they say.
  const actions = made("div", "plantoir-quiz-actions")
  const check = made("button", "plantoir-quiz-check", word("check"))
  check.type = "button"
  const show = made("button", "plantoir-quiz-show", word("showAnswer"))
  show.type = "button"
  actions.append(check, show)
  const feedback = made("p", "plantoir-quiz-feedback")
  feedback.setAttribute("role", "status")
  feedback.setAttribute("aria-live", "polite")
  const answer = root.querySelector(".plantoir-quiz-answer") as HTMLElement | null
  const explains = Array.from(root.querySelectorAll<HTMLElement>(".plantoir-quiz-explain"))
  for (const wrapper of explains) {
    for (const diagram of wrapper.querySelectorAll<HTMLElement>("code.mermaid")) {
      diagramLines.set(diagram, diagram.innerText)
    }
  }
  const before = answer ?? explains[0] ?? null
  if (before !== null && before.parentElement === content) {
    content.insertBefore(actions, before)
  } else {
    content.appendChild(actions)
  }
  actions.after(feedback)

  let firstDone = false
  let rightNow = false

  const relayout = () => freeOpenCallouts(root)

  const revealExplanations = () => {
    const justShown: HTMLElement[] = []
    for (const wrapper of explains) {
      if (wrapper.hidden) {
        justShown.push(...wrapper.querySelectorAll<HTMLElement>("code.mermaid"))
      }
      wrapper.hidden = false
      // Opened as it is shown: the explanation is the point of answering.
      for (const callout of wrapper.querySelectorAll<HTMLElement>(".callout")) {
        callout.classList.remove("is-collapsed")
        callout.style.maxHeight = ""
        syncFold(callout)
      }
    }
    relayout()
    if (justShown.length > 0) {
      drawing = drawing.then(() => drawAgain(justShown)).catch(() => {})
    }
  }

  const say = (text: string) => {
    feedback.textContent = text
    relayout()
  }

  const clearMarks = () => {
    for (const mark of root.querySelectorAll(".plantoir-quiz-mark")) {
      mark.remove()
    }
    for (const blank of blanks) {
      blank.removeAttribute("aria-invalid")
    }
  }

  const onCheck = () => {
    let right = false
    if (kind === "single" || kind === "multiple") {
      const picked: number[] = []
      for (const choice of choices) {
        const input = choice.querySelector("input.plantoir-quiz-input") as HTMLInputElement | null
        if (input?.checked) {
          picked.push(Number(choice.dataset.choice ?? -1))
        }
      }
      if (picked.length === 0) {
        say(word("chooseFirst"))
        return
      }
      const correct = data.correct ?? []
      right = picked.length === correct.length && picked.every((place) => correct.includes(place))
      say(right ? word("right") : word("notRight"))
    } else {
      const lines = data.answers ?? []
      const boxes = kind === "short" ? blanks.slice(0, 1) : blanks
      for (const box of boxes) {
        if (box.value.trim() === "") {
          say(word("typeFirst"))
          box.focus()
          return
        }
      }
      clearMarks()
      let rightCount = 0
      boxes.forEach((box, index) => {
        const parsed = parseAnswerLine(lines[index] ?? "")
        const ok = "alternatives" in parsed && accepts(parsed.alternatives, box.value)
        if (ok) {
          rightCount += 1
        }
        if (kind === "fill") {
          box.setAttribute("aria-invalid", ok ? "false" : "true")
          const mark = made("span", "plantoir-quiz-mark " + (ok ? "is-right" : "is-wrong"), ok ? word("markRight") : word("markWrong"))
          box.after(mark)
        } else {
          box.setAttribute("aria-invalid", ok ? "false" : "true")
        }
      })
      right = rightCount === boxes.length
      if (kind === "fill") {
        const feedback = blanksFeedback(rightCount, boxes.length)
        say(word(feedback.key, feedback.values))
      } else if (right) {
        say(word("right"))
      } else {
        say(word("notRight"))
      }
    }
    rightNow = right
    root.classList.toggle("is-right", right)
    if (!firstDone) {
      firstDone = true
      record(quiz, right)
    }
    revealExplanations()
  }

  const onShow = () => {
    if (kind === "single" || kind === "multiple") {
      const correct = data.correct ?? []
      for (const choice of choices) {
        if (correct.includes(Number(choice.dataset.choice ?? -1)) && !choice.querySelector(".plantoir-quiz-badge")) {
          const label = choice.querySelector(".plantoir-quiz-choice-label")
          label?.appendChild(made("span", "plantoir-quiz-badge", word("correctChoice")))
        }
      }
    } else if (answer !== null) {
      answer.hidden = false
    }
    say(word("answerShown"))
    if (!firstDone) {
      firstDone = true
      record(quiz, rightNow)
    }
    revealExplanations()
  }

  const onClick = (event: Event) => {
    const target = event.target as HTMLElement | null
    if (target === null) {
      return
    }
    if (target.closest(".plantoir-quiz-check") === check) {
      onCheck()
      return
    }
    if (target.closest(".plantoir-quiz-show") === show) {
      onShow()
      return
    }
    // Quartz's own listener on the title has just folded or unfolded it.
    const title = target.closest(".callout-title")
    if (title !== null && root.contains(title)) {
      const callout = title.parentElement as HTMLElement
      syncFold(callout)
    }
  }
  const onKey = (event: KeyboardEvent) => {
    const target = event.target as HTMLElement | null
    if (target === null) {
      return
    }
    if (event.key === "Enter" && target instanceof HTMLInputElement && target.classList.contains("plantoir-quiz-blank")) {
      event.preventDefault()
      onCheck()
      return
    }
    if ((event.key === "Enter" || event.key === " ") && target.classList.contains("callout-title") && target.getAttribute("role") === "button") {
      event.preventDefault()
      target.click()
    }
  }
  const onInput = (event: Event) => {
    const target = event.target as HTMLElement | null
    if (target instanceof HTMLInputElement && target.classList.contains("plantoir-quiz-blank")) {
      target.removeAttribute("aria-invalid")
      const mark = target.nextElementSibling
      if (mark !== null && mark.classList.contains("plantoir-quiz-mark")) {
        mark.remove()
      }
    }
  }
  root.addEventListener("click", onClick)
  root.addEventListener("keydown", onKey)
  root.addEventListener("input", onInput)
  cleanups.push(() => {
    root.removeEventListener("click", onClick)
    root.removeEventListener("keydown", onKey)
    root.removeEventListener("input", onInput)
  })

  const quiz: Quiz = {
    root,
    id: `${root.dataset.quizSource ?? ""}#${root.dataset.quizN ?? ""}`,
    hash: root.dataset.quizHash ?? "",
    kind,
    answered: () => firstDone,
    reset: () => {
      firstDone = false
      rightNow = false
      root.classList.remove("is-right")
      for (const input of inputs) {
        input.checked = false
      }
      for (const blank of blanks) {
        blank.value = ""
      }
      clearMarks()
      for (const badge of root.querySelectorAll(".plantoir-quiz-badge")) {
        badge.remove()
      }
      if (answer !== null) {
        answer.hidden = true
      }
      for (const wrapper of explains) {
        wrapper.hidden = true
      }
      feedback.textContent = ""
      relayout()
    },
    restoreOrder: () => placeInOrder(markdownOrder),
    reapplyOrder: () => placeInOrder(shuffled),
  }
  return quiz
}

document.addEventListener("nav", () => {
  const roots = Array.from(document.querySelectorAll<HTMLElement>(".plantoir-quiz:not([data-built])"))
  if (roots.length === 0) {
    return
  }
  const slug = pageSlug()
  const base = new URL(siteRootPath(slug) + "/", location.href).pathname
  const key = `plantoir:quiz:${base}:${slug}`
  const saved = readSaved(key)
  const cleanups: Array<() => void> = []
  const quizzes: Quiz[] = []
  let scoreBox: HTMLElement | null = null
  let scoreLine: HTMLElement | null = null

  const updateScore = () => {
    if (scoreBox === null || scoreLine === null) {
      return
    }
    // Each quiz once: one transcluded twice is one question (nit 1).
    const seen = new Set<string>()
    let right = 0
    let answered = 0
    for (const quiz of quizzes) {
      if (seen.has(quiz.id)) {
        continue
      }
      seen.add(quiz.id)
      const entry = saved.quizzes[quiz.id]
      if (entry !== undefined && entry.hash === quiz.hash) {
        answered += 1
        if (entry.firstTry) {
          right += 1
        }
      }
    }
    scoreBox.hidden = answered === 0
    scoreLine.textContent = word("score", { right, total: seen.size })
  }

  const record = (quiz: Quiz, right: boolean) => {
    const entry = saved.quizzes[quiz.id]
    if (entry !== undefined && entry.hash === quiz.hash) {
      return
    }
    saved.quizzes[quiz.id] = { hash: quiz.hash, firstTry: right }
    storageSet(key, JSON.stringify(saved))
    updateScore()
  }

  for (const root of roots) {
    const quiz = setUp(root, record, cleanups)
    if (quiz !== null) {
      quizzes.push(quiz)
    }
  }
  if (quizzes.length === 0) {
    return
  }

  // The page's score, after the page's last quiz (or the block holding it).
  const last = quizzes[quizzes.length - 1].root
  const article = last.closest("article")
  let anchor: HTMLElement = last
  while (anchor.parentElement !== null && anchor.parentElement !== article) {
    anchor = anchor.parentElement
  }
  scoreBox = made("div", "plantoir-quiz-score")
  scoreLine = made("p", "plantoir-quiz-score-line")
  scoreLine.setAttribute("role", "status")
  const startAgain = made("button", "plantoir-quiz-start-again", word("startAgain"))
  startAgain.type = "button"
  scoreBox.append(scoreLine, startAgain)
  anchor.after(scoreBox)
  const onStartAgain = () => {
    storageRemove(key)
    saved.quizzes = {}
    for (const quiz of quizzes) {
      quiz.reset()
    }
    updateScore()
    quizzes[0].root.querySelector<HTMLElement>("input, .callout-title[role=button]")?.focus()
  }
  startAgain.addEventListener("click", onStartAgain)
  updateScore()

  // ⌘P prints the choices in Markdown order (the handout makes its own copy
  // and puts them back there itself, print.inline.ts).
  const beforePrint = () => {
    for (const quiz of quizzes) {
      quiz.restoreOrder()
    }
  }
  const afterPrint = () => {
    for (const quiz of quizzes) {
      quiz.reapplyOrder()
    }
  }
  window.addEventListener("beforeprint", beforePrint)
  window.addEventListener("afterprint", afterPrint)

  window.addCleanup(() => {
    for (const cleanup of cleanups) {
      cleanup()
    }
    startAgain.removeEventListener("click", onStartAgain)
    window.removeEventListener("beforeprint", beforePrint)
    window.removeEventListener("afterprint", afterPrint)
  })
})
