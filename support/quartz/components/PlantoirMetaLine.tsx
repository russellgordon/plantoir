// Printable pages (#454): the page's date line, with a Print button at its
// trailing edge when the page asks for one.
//
// Wraps the date line (ContentMeta) in the CONTENT layout only - build_site.py
// makes that edit - so folder and tag pages never get a button. A page that
// asks for nothing renders exactly the date line it always did, byte for
// byte: decision 7 says pages that have not opted in print as before, and the
// first half of that is that their HTML has not changed.
//
// Two kinds of button:
// * `printPdf:` (resolved by the build against the course's Media folder) -> a
//   plain link to the PDF. No menu, no script, no print engine. It wins over
//   `printable` (decision 14).
// * `printable: true` -> a Print button that opens a menu (#499, decision 29):
//   portrait or landscape, then Questions only, Answers only, Both. Nothing
//   prints until one is chosen; the handout is made in the page itself
//   (print.inline.ts).
//
// The words and the corners come from quartz/plantoir_print.json, which the
// build writes from the contract and the course's settings on every build. It
// is READ here rather than imported, so a missing file costs the button and
// never the site: the page then renders exactly as an unprinted page does.

import { readFileSync } from "fs"
import { join } from "path"
import { QuartzComponent, QuartzComponentConstructor, QuartzComponentProps } from "./types"
import { concatenateResources } from "../util/resources"
import { FilePath, FullSlug, joinSegments, pathToRoot, slugifyFilePath } from "../util/path"
// The PDF's content path, one function with the emitter that carries it (#901).
import { printPdfPath } from "../plugins/emitters/siteFilesRules"
import style from "./styles/print.scss"
import { codeBoxRules, countedLabel, cssPlainString, cssString, fontFaceRules, footerLeft, pageBoxRules } from "./scripts/printRules"
// @ts-ignore
import script from "./scripts/print.inline"
// Diagrams and graphs (#485 E1) ride along: their styles and the script that
// draws graphs are needed on every content page that might hold one, and this
// is the component every content page already carries - so no layout edit is
// needed for them. Both do nothing on a page without a figure (every rule is
// under .pl-figure; the script returns at once).
import figuresStyle from "./styles/figures.scss"
// @ts-ignore
import figuresScript from "./scripts/figures.inline"
// GeoGebra sketches (#578) ride along for the same reason: any content page
// might hold one. Every style is under .pl-geogebra and the script does
// nothing until a student taps a sketch's button.
import geogebraStyle from "./styles/geogebra.scss"
// @ts-ignore
import geogebraScript from "./scripts/geogebra.inline"
// PhET simulations (#674) ride along for the same reason: every style is
// under .pl-phet, and the script does nothing until a student taps a
// simulation's button.
import phetStyle from "./styles/phet.scss"
// @ts-ignore
import phetScript from "./scripts/phet.inline"
// Tunes (#679) ride along for the same reason: every style is under
// .pl-music, and the script does nothing until a student presses Play.
import musicStyle from "./styles/music.scss"
// @ts-ignore
import musicScript from "./scripts/music.inline"
// 3D models (#691) ride along for the same reason: every style is under
// .pl-model, and the script does nothing until a student opens a model.
import modelsStyle from "./styles/models.scss"
// @ts-ignore
import modelsScript from "./scripts/models.inline"
// Circuits (#487) ride along for the same reason: every style is under
// .pl-circuit, and the script does nothing until a student taps a circuit's
// button.
import circuitsStyle from "./styles/circuits.scss"
// @ts-ignore
import circuitsScript from "./scripts/circuits.inline"
// The sidebar's page marker (#515) rides along for the same reason: Quartz
// writes ONE index.css for every page, so a style any component carries
// reaches the sidebar of every page, folder and tag pages included. It changes
// no page's HTML; the rows it marks are drawn in the browser.
import sidebarPageMarkerStyle from "./styles/sidebarPageMarker.scss"
// Pictures laid out at their real height before they scroll into view (#609)
// ride along for the same reason: one rule, for every picture on every page
// (Quartz's own base.scss lays an off-screen picture out at zero height, and
// Safari then pushes the text down mid-scroll). Changes no page's HTML.
import picturesStyle from "./styles/pictures.scss"
// A picture shown smaller than it is opens larger, over the page (#1060),
// site-wide: rides along for the same reason. The browser decides which
// pictures, so the build changes no page's HTML.
import pictureEnlargerStyle from "./styles/pictureEnlarger.scss"
// @ts-ignore
import pictureEnlargerScript from "./scripts/pictureEnlarger.inline"
// YouTube and Vimeo players (#692) ride along for the same reason: one rule
// sizes every player the video transformer writes (600 px wide at most,
// 16:9). Every style is under the transformer's own class.
import videosStyle from "./styles/videos.scss"
// Self-check quizzes (#563) ride along for the same reason as the figures:
// every content page might hold one. Every style is under a .plantoir-quiz
// class and the script returns at once on a page with no quiz (ruling Q2:
// the shared index.css and postscript.js, not a second per-page loader).
import quizStyle from "./styles/quiz.scss"
// @ts-ignore
import quizScript from "./scripts/quiz.inline"
// Task boxes students tick (#519) ride along for the same reason: any
// content page might hold a task list. Every style is under the
// transformer's own classes and the script does nothing on a page with no
// task box (one change listener on the document, added once).
import tasksStyle from "./styles/tasks.scss"
// @ts-ignore
import tasksScript from "./scripts/tasks.inline"
// My Progress (#545) rides along for the same reason, so no layout edit is
// needed: every style is under .plantoir-progress and the script returns at
// once on any page without the My Progress placeholder.
import progressStyle from "./styles/progress.scss"
// @ts-ignore
import progressScript from "./scripts/progress.inline"
// A link to a heading lands on it once the page's late content has taken
// its size (#604, site-wide): rides along for the same reason.
// @ts-ignore
import headingAnchorScript from "./scripts/headingAnchor.inline"

type Corners = { topLeft: string; topRight: string; bottomLeft: string; bottomRight: string }
type PrintSettings = {
  corners: Corners
  words: Record<string, string>
  answerKinds: string[]
  answerTitleWords: string[]
  curriculumHeadings: string[]
}

function readPrintSettings(): PrintSettings | null {
  try {
    const text = readFileSync(join(process.cwd(), "quartz", "plantoir_print.json"), "utf-8")
    return JSON.parse(text) as PrintSettings
  } catch {
    return null
  }
}

// The page box and its four corners for ⌘P (#499). The browser's own Print
// reads this from the page (Chrome and Edge print margin boxes; Safari and
// Firefox do not); the handout writes its own
// from the same rules (printRules.pageBoxRules) with the paper's size and
// each page's labels. No size here: ⌘P's own dialog decides portrait or
// landscape (printablePages.paper).
// The faces a page with the Print menu prints in (#499) are not declared here:
// this sheet names paper, so the browser reads it again as a print begins, and
// drops and fetches anew any face declared in it. The page's script adds them
// (#577). A page that hands out its own PDF (`ownPdf`) has them declared, since
// the site may not carry their files.
export function pageRules(corners: Corners, words: Record<string, string>, title: string, root: string, ownPdf: boolean): string {
  return (
    (ownPdf ? fontFaceRules(root) + "\n" : "") +
    pageBoxRules(null, {
      topLeft: cssPlainString(corners.topLeft),
      topRight: cssString(corners.topRight),
      bottomLeft: cssString(footerLeft(title, corners.bottomLeft, "questions", words)),
      bottomRight: countedLabel(words.pageLabel),
    }) +
    "\n@media print { " +
    codeBoxRules("html.plantoir-printable") +
    " }"
  )
}

// A printer, drawn inline the way Quartz draws its search and dark-mode icons
// (#497): no image file to fetch, the button's own colour through
// currentColor, and hidden from screen readers so the button is still read
// as its label alone. Hidden on paper with the button itself.
function PrinterGlyph() {
  return (
    <svg
      class="plantoir-print-glyph"
      xmlns="http://www.w3.org/2000/svg"
      viewBox="0 0 24 24"
      width="16"
      height="16"
      fill="none"
      stroke="currentColor"
      stroke-width="2"
      stroke-linecap="round"
      stroke-linejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      <path d="M7 8V3h10v5" />
      <path d="M7 17H5a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" />
      <path d="M7 13h10v8H7z" />
    </svg>
  )
}

export default ((inner: QuartzComponent) => {
  const Inner = inner

  const PlantoirMetaLine: QuartzComponent = (props: QuartzComponentProps) => {
    const frontmatter = (props.fileData.frontmatter ?? {}) as Record<string, unknown>
    const pdf = printPdfPath(frontmatter)
    const printable = frontmatter.printable === true
    if (pdf === null && !printable) {
      return <Inner {...props} />
    }
    const settings = readPrintSettings()
    if (settings === null) {
      return <Inner {...props} />
    }
    const words = settings.words
    const root = pathToRoot(props.fileData.slug as FullSlug)

    let button
    if (pdf !== null) {
      const href = joinSegments(root, slugifyFilePath(pdf as FilePath))
      button = (
        <a class="plantoir-print plantoir-print-pdf" href={href} target="_blank" rel="noopener">
          <PrinterGlyph />
          {words.print}
        </a>
      )
    } else {
      // The menu (#499, decision 29): paper first, so a teacher sees it before
      // choosing (plan review N2), then the three ways of printing in the
      // contract's order. Each choice prints; the summary only opens it.
      button = (
        <div class="plantoir-print" data-root={root + "/"}>
          <details class="plantoir-print-menu-box">
            <summary class="plantoir-print-button">
              <PrinterGlyph />
              {words.print}
            </summary>
            <div class="plantoir-print-menu">
              <div class="plantoir-print-paper" role="radiogroup" aria-label={words.paper}>
                <label>
                  <input type="radio" name="plantoir-print-paper" value="portrait" checked />
                  {words.portrait}
                </label>
                <label>
                  <input type="radio" name="plantoir-print-paper" value="landscape" />
                  {words.landscape}
                </label>
              </div>
              {/* Safari's print window opens on Portrait whatever the page asks,
                  and covers the page while it is open, so this is said in the
                  menu, before it opens (#499 fix review S2). */}
              <p class="plantoir-print-paper-note">{words.landscapeInDialog}</p>
              <button type="button" data-mode="questionsOnly">
                {words.questionsOnly}
              </button>
              <button type="button" data-mode="answersOnly">
                {words.answersOnly}
              </button>
              <button type="button" data-mode="withAnswersAtTheEnd">
                {words.both}
              </button>
            </div>
          </details>
          <span class="plantoir-print-status" role="status" aria-live="polite"></span>
        </div>
      )
    }

    // The page's own title and description travel with the settings: the
    // footer names the page (printablePages.footer), and a description prints
    // under the title in grey, as the LaTeX handouts' instructions do.
    const title = typeof frontmatter.title === "string" ? frontmatter.title.trim() : ""
    const subtitle = typeof frontmatter.description === "string" ? frontmatter.description.trim() : ""
    const pageSettings = printable ? JSON.stringify({ ...settings, page: { title, subtitle } }) : undefined

    return (
      <div
        class="plantoir-meta-line"
        data-plantoir-printable={printable ? "true" : undefined}
        data-settings={pageSettings}
      >
        <Inner {...props} />
        {button}
        {printable && (
          <style
            id="plantoir-print-page"
            dangerouslySetInnerHTML={{ __html: pageRules(settings.corners, words, title, root + "/", pdf !== null) }}
          />
        )}
      </div>
    )
  }

  PlantoirMetaLine.displayName = inner.displayName
  // The inner component's own resources travel with it (review S7), the way
  // DesktopOnly and Flex carry theirs, so the date line keeps its styles even
  // if a layout one day wraps every ContentMeta.
  PlantoirMetaLine.css = concatenateResources(inner.css, style, videosStyle, figuresStyle, geogebraStyle, phetStyle, musicStyle, modelsStyle, circuitsStyle, sidebarPageMarkerStyle, picturesStyle, pictureEnlargerStyle, quizStyle, tasksStyle, progressStyle)
  PlantoirMetaLine.beforeDOMLoaded = inner.beforeDOMLoaded
  PlantoirMetaLine.afterDOMLoaded = concatenateResources(inner.afterDOMLoaded, script, figuresScript, geogebraScript, phetScript, musicScript, modelsScript, circuitsScript, quizScript, tasksScript, progressScript, headingAnchorScript, pictureEnlargerScript)
  return PlantoirMetaLine
}) satisfies QuartzComponentConstructor<QuartzComponent>
