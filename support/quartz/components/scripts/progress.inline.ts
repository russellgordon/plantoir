// My Progress (#545): the page's half, in the student's browser.
// contracts/shared-rules.json -> myProgress.
//
// The build wrote the page (`My Progress.md`, one placeholder element) and the
// manifest (public/progress-manifest.json: every page with counted items,
// grouped by the class that first linked it). This reads the manifest and the
// student's own ticks (#519's keys, through taskRules.readTicks) and draws the
// totals and one closed table per unit. Read-only: no box here can be ticked;
// each row links back to its page, so ticking happens with the page in view.
// Each row also opens (#603), closed on load, to list that page's items -
// their words, whether each is ticked (the same reading as the count), each
// a link to the part of the page it is on.
// Nothing is sent anywhere. The one thing written is which levels the
// student left open (#603, Russell's smoke test), in this browser beside the
// ticks, so a return - by the site's links, Back or a reload - finds every
// level as it was left; a first visit finds everything folded.
//
// * On every page shown (Quartz's `nav`, which also fires on the first load
//   and on Back), and only on the page that holds the placeholder - never in
//   a link's preview. Drawn again from scratch, every level as remembered.
// * A generation counter drops a fetch that comes back after the student has
//   moved on, so a slow answer never draws onto another page.
// * Two menus (#595) show less of the page: one unit, or the classes in a span
//   of dates. They stay in place while what is under them is drawn again, and
//   every visit starts from everything: the choice is not remembered.
// * Drawn with the DOM only (textContent), never as HTML: a page's title is
//   the teacher's words.

import { siteRootFrom } from "../../plugins/transformers/taskRules"
import { DateChoice, dateSpan, dayOf, keepChosen, Manifest, ManifestPage, rollUp, Span } from "../../plugins/emitters/progressRules"

const HOLDER = "[data-plantoir-progress]"
const PREVIEW = ".popover, .preview-container"

const store = {
  getItem(key: string): string | null {
    return window.localStorage.getItem(key)
  },
}

let generation = 0

function element(tag: string, className: string, text?: string): HTMLElement {
  const made = document.createElement(tag)
  if (className !== "") {
    made.className = className
  }
  if (text !== undefined) {
    made.textContent = text
  }
  return made
}

function count(words: Record<string, string>, done: number, total: number): string {
  return (words.count ?? "{done} / {total}").replace("{done}", String(done)).replace("{total}", String(total))
}

// A count in its pill (#603): set apart from the title beside it, in the
// look of Quartz's tag chips.
function pill(words: Record<string, string>, done: number, total: number): HTMLElement {
  return element("span", "plantoir-progress-count plantoir-progress-pill", count(words, done, total))
}

// ---- Which levels are open, remembered (#603) ----------------------------

const OPEN_KEY_PREFIX = "plantoir:progress-open:"

function openKey(root: string): string {
  return OPEN_KEY_PREFIX + root
}

function rememberedOpen(root: string): Set<string> {
  const open = new Set<string>()
  try {
    const kept = window.localStorage.getItem(openKey(root))
    const list = kept === null ? [] : (JSON.parse(kept) as unknown)
    if (Array.isArray(list)) {
      for (const name of list) {
        if (typeof name === "string") {
          open.add(name)
        }
      }
    }
  } catch {
    // Storage refused or unreadable: everything folded, as on a first visit.
  }
  return open
}

// `everything`: whether the menus leave the whole page. When they do not, a
// level that is not drawn keeps the place it had (#595).
function rememberOpen(holder: HTMLElement, root: string, everything: boolean) {
  const drawn = new Set<string>()
  const open: string[] = []
  for (const details of holder.querySelectorAll<HTMLDetailsElement>("details[data-level]")) {
    const level = details.dataset.level ?? ""
    drawn.add(level)
    if (details.open) {
      open.push(level)
    }
  }
  if (!everything) {
    for (const level of rememberedOpen(root)) {
      if (!drawn.has(level)) {
        open.push(level)
      }
    }
  }
  try {
    window.localStorage.setItem(openKey(root), JSON.stringify(open))
  } catch {
    // Storage refused: the levels are simply not remembered.
  }
}

type Row = { page: ManifestPage; done: number; total: number; ticked: boolean[] }

// One page's cell: the page's name, a link back to it, as the summary of a
// CLOSED <details> - the same open-and-close as each unit's table - whose
// body lists the page's items. A click on the name follows the link (an
// interactive element in a summary does not toggle it); a click beside it,
// or on the marker, opens the list.
function pageCell(words: Record<string, string>, root: string, row: Row): HTMLElement {
  const cell = element("td", "")
  const details = element("details", "plantoir-progress-items") as HTMLDetailsElement
  details.dataset.level = "page:" + row.page.slug
  const summary = element("summary", "")
  const link = element("a", "internal", row.page.title) as HTMLAnchorElement
  link.href = root + row.page.slug
  summary.append(link)
  const list = element("ul", "plantoir-progress-item-list")
  let groupShown = ""
  for (let index = 0; index < row.page.items.length; index += 1) {
    const item = row.page.items[index]
    // The section's sub-heading above the items under it (#603), once.
    const group = typeof item.group === "string" ? item.group : ""
    if (group !== "" && group !== groupShown) {
      list.append(element("li", "plantoir-progress-group", group))
    }
    groupShown = group
    const ticked = row.ticked[index] === true
    const line = element("li", "plantoir-progress-item")
    line.dataset.ticked = ticked ? "true" : "false"
    const mark = element("span", "plantoir-progress-mark")
    mark.setAttribute("aria-hidden", "true")
    const state = element("span", "plantoir-progress-state", ticked ? (words.itemTicked ?? "") : (words.itemNotTicked ?? ""))
    const anchor = typeof item.anchor === "string" && item.anchor !== "" ? "#" + item.anchor : ""
    const itemLink = element("a", "internal plantoir-progress-item-link", item.text ?? "") as HTMLAnchorElement
    itemLink.href = root + row.page.slug + anchor
    line.append(mark, state, itemLink)
    list.append(line)
  }
  details.append(summary, list)
  cell.append(details)
  return cell
}

function tableOf(words: Record<string, string>, root: string, rows: Row[]): HTMLElement {
  const table = element("table", "plantoir-progress-table")
  const head = element("thead", "")
  const headRow = element("tr", "")
  const pageHeading = element("th", "", words.pageColumn ?? "")
  pageHeading.setAttribute("scope", "col")
  const doneHeading = element("th", "plantoir-progress-count", words.doneColumn ?? "")
  doneHeading.setAttribute("scope", "col")
  headRow.append(pageHeading, doneHeading)
  head.append(headRow)
  table.append(head)
  const body = element("tbody", "")
  for (const row of rows) {
    const line = element("tr", "plantoir-progress-page")
    const doneCell = element("td", "plantoir-progress-count")
    doneCell.append(pill(words, row.done, row.total))
    line.append(pageCell(words, root, row), doneCell)
    body.append(line)
  }
  table.append(body)
  return table
}

// What a unit opens to (#603): each class its own CLOSED <details> - the
// class's name and its count (the sum of its pages), as the unit's summary
// carries the unit's - holding the table of its pages; Other pages, which
// have no class, the table alone.
function unitContent(words: Record<string, string>, root: string, unitLabel: string, groups: { label: string | null; rows: Row[] }[]): HTMLElement[] {
  const made: HTMLElement[] = []
  for (const group of groups) {
    if (group.label === null) {
      made.push(tableOf(words, root, group.rows))
      continue
    }
    let done = 0
    let total = 0
    for (const row of group.rows) {
      done += row.done
      total += row.total
    }
    const day = element("details", "plantoir-progress-day") as HTMLDetailsElement
    day.dataset.level = "class:" + unitLabel + "\u0000" + group.label
    const summary = element("summary", "")
    summary.append(element("span", "", group.label), pill(words, done, total))
    day.append(summary, tableOf(words, root, group.rows))
    made.push(day)
  }
  return made
}

function rowsOf(root: string, pages: ManifestPage[], totals: { done: number; total: number; touched: number }): Row[] {
  const rows: Row[] = []
  for (const page of pages) {
    const sum = rollUp(root, page, store)
    totals.done += sum.done
    totals.total += sum.total
    totals.touched += sum.touched
    rows.push({ page, done: sum.done, total: sum.total, ticked: sum.ticked })
  }
  return rows
}

// ---- The two menus (#595) -----------------------------------------------------

function choice(value: string, words: string): HTMLOptionElement {
  const made = element("option", "", words) as HTMLOptionElement
  made.value = value
  return made
}

// A word and the menu or date box it names, side by side.
function named(words: string, control: HTMLElement): HTMLElement {
  const label = element("label", "plantoir-progress-choice")
  label.append(element("span", "", words), control)
  return label
}

// Today where the student is, as the class dates are written.
function today(): string {
  const now = new Date()
  const month = String(now.getMonth() + 1).padStart(2, "0")
  const day = String(now.getDate()).padStart(2, "0")
  return `${now.getFullYear()}-${month}-${day}`
}

function dateBox(value: string): HTMLInputElement {
  const box = element("input", "") as HTMLInputElement
  box.type = "date"
  box.value = value
  return box
}

// The browser's own menus. `changed` is told what they now ask for.
function menusOf(words: Record<string, string>, manifest: Manifest, changed: (unit: string, span: Span) => void): HTMLElement {
  const menus = element("div", "plantoir-progress-menus")
  const unitMenu = element("select", "") as HTMLSelectElement
  unitMenu.append(choice("", words.allUnits ?? ""))
  const days: string[] = []
  for (const unit of manifest.units) {
    unitMenu.append(choice(unit.label, unit.label))
    for (const known of unit.classes) {
      days.push(dayOf(known))
    }
  }
  days.sort()
  const datesMenu = element("select", "") as HTMLSelectElement
  datesMenu.append(
    choice("allDates", words.allDates ?? ""),
    choice("last7Days", words.last7Days ?? ""),
    choice("last30Days", words.last30Days ?? ""),
    element("hr", ""),
    choice("customDates", words.customDates ?? ""),
  )
  const from = dateBox(days[0] ?? "")
  const to = dateBox(days[days.length - 1] ?? "")
  const customDates = element("div", "plantoir-progress-custom-dates")
  customDates.append(named(words.customFrom ?? "", from), named(words.customTo ?? "", to))

  const choose = () => {
    if (datesMenu.value !== "customDates") {
      customDates.remove()
    } else if (!customDates.isConnected) {
      menus.append(customDates)
    }
    changed(unitMenu.value, dateSpan(datesMenu.value as DateChoice, today(), from.value, to.value))
  }
  for (const control of [unitMenu, datesMenu, from, to]) {
    control.addEventListener("change", choose)
  }
  // A club has no units, so no word for the menu (myProgress.filter.words).
  if ((words.unitMenu ?? "") !== "") {
    menus.append(named(words.unitMenu, unitMenu))
  }
  menus.append(named(words.datesMenu ?? "", datesMenu))
  return menus
}

function anythingTouched(manifest: Manifest, root: string): boolean {
  const totals = { done: 0, total: 0, touched: 0 }
  for (const unit of manifest.units) {
    for (const known of unit.classes) {
      rowsOf(root, known.pages, totals)
    }
  }
  rowsOf(root, manifest.other.pages, totals)
  return totals.touched > 0
}

function draw(holder: HTMLElement, manifest: Manifest, root: string) {
  const words = manifest.words ?? {}
  const intro = element("p", "plantoir-progress-intro", words.intro ?? "")
  if (manifest.units.length === 0 && manifest.other.pages.length === 0) {
    holder.replaceChildren(intro, element("p", "plantoir-progress-empty", words.nothingYet ?? ""))
    return
  }
  const touched = anythingTouched(manifest, root)
  const results = element("div", "plantoir-progress-results")
  // The totals, or the sentence in their place, in ONE element that stays put
  // while what is in it changes: a screen reader then says what a choice did
  // to the counts, and does not read every table again.
  const counts = element("div", "plantoir-progress-counts")
  counts.setAttribute("role", "status")
  const tables = element("div", "plantoir-progress-tables")
  results.append(counts, tables)
  const show = (unit: string, span: Span) => {
    results.dataset.everything = unit === "" && span === null ? "yes" : "no"
    drawResults(counts, tables, keepChosen(manifest, unit, span), root, touched)
  }
  holder.replaceChildren(intro)
  // With no class on the page there is no unit and no date to choose.
  if (manifest.units.length > 0) {
    holder.append(menusOf(words, manifest, show))
  }
  holder.append(results)
  show("", null)
}

// The totals and the tables, for the part of the page the menus leave.
function drawResults(counts: HTMLElement, tables: HTMLElement, manifest: Manifest, root: string, touched: boolean) {
  const words = manifest.words ?? {}
  const overall = { done: 0, total: 0 }
  const sections: { label: string; done: number; total: number; groups: { label: string | null; rows: Row[] }[] }[] = []
  for (const unit of manifest.units) {
    const totals = { done: 0, total: 0, touched: 0 }
    const groups: { label: string | null; rows: Row[] }[] = []
    for (const known of unit.classes) {
      groups.push({ label: known.label, rows: rowsOf(root, known.pages, totals) })
    }
    overall.done += totals.done
    overall.total += totals.total
    sections.push({ label: unit.label, done: totals.done, total: totals.total, groups })
  }
  const otherPages = manifest.other.pages
  if (otherPages.length > 0) {
    const totals = { done: 0, total: 0, touched: 0 }
    const rows = rowsOf(root, otherPages, totals)
    overall.done += totals.done
    overall.total += totals.total
    sections.push({ label: manifest.other.label, done: totals.done, total: totals.total, groups: [{ label: null, rows }] })
  }

  const drawn: HTMLElement[] = []
  if (sections.length === 0) {
    counts.replaceChildren(element("p", "plantoir-progress-empty", words.noMatches ?? ""))
    tables.replaceChildren()
    return
  }
  const totals = element("ul", "plantoir-progress-totals")
  const overallLine = element("li", "plantoir-progress-overall")
  overallLine.append(element("span", "", words.overall ?? ""), pill(words, overall.done, overall.total))
  totals.append(overallLine)
  for (const section of sections) {
    const line = element("li", "")
    line.append(element("span", "", section.label), pill(words, section.done, section.total))
    totals.append(line)
  }
  counts.replaceChildren(totals)
  if (!touched) {
    drawn.push(element("p", "plantoir-progress-hint", words.noTicksYet ?? ""))
  }
  for (const section of sections) {
    const details = element("details", "plantoir-progress-unit") as HTMLDetailsElement
    const summary = element("summary", "")
    details.dataset.level = "unit:" + section.label
    summary.append(element("span", "", section.label), pill(words, section.done, section.total))
    details.append(summary, ...unitContent(words, root, section.label, section.groups))
    drawn.push(details)
  }
  tables.replaceChildren(...drawn)
  // As the student left them; nothing remembered, everything folded.
  const open = rememberedOpen(root)
  for (const details of tables.querySelectorAll<HTMLDetailsElement>("details[data-level]")) {
    details.open = open.has(details.dataset.level ?? "")
  }
}

// Option-click (Alt) on any marker, as in the Finder (#603): that level and
// every level inside it open, or all close, together. A plain click - and
// Enter or Space on a focused summary - opens or closes that level alone,
// the browser's own behaviour. A click on a page's name follows its link.
function openOrCloseEverythingInside(event: MouseEvent) {
  if (!event.altKey) {
    return
  }
  const target = event.target as Element | null
  const summary = target?.closest("summary")
  if (!summary || target?.closest("a") !== null) {
    return
  }
  const details = summary.parentElement
  if (!(details instanceof HTMLDetailsElement)) {
    return
  }
  event.preventDefault()
  const opening = !details.open
  details.open = opening
  for (const inside of details.querySelectorAll("details")) {
    inside.open = opening
  }
}

function holderOnThePage(): HTMLElement | null {
  for (const found of document.querySelectorAll<HTMLElement>(HOLDER)) {
    if (found.closest(PREVIEW) === null) {
      return found
    }
  }
  return null
}

document.addEventListener("nav", async () => {
  generation += 1
  const mine = generation
  const holder = holderOnThePage()
  if (holder === null) {
    return
  }
  const root = siteRootFrom(document.body.dataset.slug ?? "", location.href)
  const unreadable = holder.dataset.unreadable ?? ""
  let manifest: Manifest | null = null
  try {
    const answer = await fetch(root + "progress-manifest.json", { cache: "no-cache" })
    if (answer.ok) {
      manifest = (await answer.json()) as Manifest
    }
  } catch {
    manifest = null
  }
  if (mine !== generation || !holder.isConnected) {
    return
  }
  if (manifest === null) {
    holder.replaceChildren(element("p", "plantoir-progress-empty", unreadable))
    return
  }
  try {
    draw(holder, manifest, root)
    // A property, not addEventListener: drawn again on every page shown,
    // the holder still has exactly one.
    holder.onclick = openOrCloseEverythingInside
    // `toggle` does not bubble, so it is caught on the way down; once per
    // holder (a drawing again of the same holder keeps the one listener).
    if (holder.dataset.remembering !== "yes") {
      holder.dataset.remembering = "yes"
      holder.addEventListener("toggle", () => {
        const everything = holder.querySelector<HTMLElement>(".plantoir-progress-results")?.dataset.everything !== "no"
        rememberOpen(holder, root, everything)
      }, true)
    }
  } catch {
    holder.replaceChildren(element("p", "plantoir-progress-empty", unreadable))
  }
})
