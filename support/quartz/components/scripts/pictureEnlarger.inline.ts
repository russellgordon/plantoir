// A picture shown smaller than it really is opens larger, over the page
// (#1060; ruling 127, prototype page four, section E: "a picture on a page").
//
// A screenshot of a whole window is about 2800 pixels wide and the page shows
// it about 720, so the words inside it cannot be read. A click on such a
// picture, or Return or Space with the keyboard on it, opens the same picture
// at its own size in a real `<dialog>` (`showModal`, so the browser itself
// keeps the keyboard and a screen reader inside, and closes it on Escape).
// Close, Escape or a click puts it away, and the keyboard is back on the
// picture, with the page where it was.
//
// Which pictures: decided in the browser, not by the build, because "shown
// smaller" depends on the window. The page's own pictures only, each looked at
// again whenever its bytes arrive or its size on the page changes (a window
// made wider, a folded callout opened). A picture that has a press of its own
// already (a link, a button, a box's label, a callout's folding title) keeps
// it, and a diagram, graph, GeoGebra sketch or simulation is not a picture.
// Asked each time, because the router can keep a picture for the next page.
// Pictures a popup or a search result shows are not looked at: they are put on
// the page after `nav`.
//
// Nothing is in the HTML the build writes, so with scripts off the page is as
// it always was. A picture that opens is marked `data-pl-enlarges`
// (pictureEnlarger.scss gives it the magnifying-glass pointer).

// @ts-ignore
import read from "../../plantoir_picture_enlarger.json"

const HAS_ITS_OWN_PRESS = "a, button, summary, label, .callout.is-collapsible > .callout-title"
const NOT_A_PICTURE = ".pl-figure"

let watcher: ResizeObserver | null = null
let openView: HTMLDialogElement | null = null
// The picture Space went down on, until it is let go.
let heldBySpace: HTMLImageElement | null = null

// The words, from the contract (shared-rules.json, pictureEnlarger.words). The
// build writes them beside Quartz's own files on every build
// (page_features.write_picture_enlarger_words). Without them no picture is
// offered, rather than a button with no name.
const words = read.words as Record<string, string>
const hasItsWords = Boolean(words.close) && Boolean(words.enlarge) && Boolean(words.noDescription)

// Whether a picture is worth a press. Each one offered is a stop for the Tab
// key, so there must be something to gain: at least a fifth larger, or the eye
// sees no difference; and not an icon, which is how a page of software steps
// shows a toolbar's buttons, twenty to a page. An icon is under 48 px BOTH ways
// (about two lines of text), so a long, thin strip of a window still opens.
const WORTH_ENLARGING = 1.2
const ICON_SIZE = 48

// What a screen reader calls the picture: its own description, always, or a
// plain fixed word when the teacher typed none: one on the page, where it is a
// button, and another for the open view (ruling 209.20). Never the file's
// name, which describes nothing (WCAG failure F30).
function describe(picture: HTMLImageElement, whenNoneWasTyped: string): string {
  return picture.alt.trim() || whenNoneWasTyped
}

function isWorthEnlarging(picture: HTMLImageElement): boolean {
  if (picture.closest(HAS_ITS_OWN_PRESS) !== null || picture.closest(NOT_A_PICTURE) !== null) {
    return false
  }
  // Not shown at all, or not arrived.
  if (picture.width === 0 || picture.height === 0 || picture.naturalWidth === 0) {
    return false
  }
  if (picture.width < ICON_SIZE && picture.height < ICON_SIZE) {
    return false
  }
  return picture.naturalWidth >= picture.width * WORTH_ENLARGING
    || picture.naturalHeight >= picture.height * WORTH_ENLARGING
}

function mark(picture: HTMLImageElement) {
  const opens = isWorthEnlarging(picture)
  if (opens === picture.hasAttribute("data-pl-enlarges")) {
    return
  }
  if (opens) {
    picture.setAttribute("data-pl-enlarges", "")
    picture.setAttribute("role", "button")
    picture.setAttribute("tabindex", "0")
    picture.setAttribute("aria-haspopup", "dialog")
    picture.setAttribute("aria-label", describe(picture, words.enlarge))
  } else {
    for (const name of ["data-pl-enlarges", "role", "tabindex", "aria-haspopup", "aria-label"]) {
      picture.removeAttribute(name)
    }
  }
}

function enlarge(picture: HTMLImageElement) {
  if (openView !== null) {
    return
  }
  const view = document.createElement("dialog")
  view.className = "plantoir-picture-view"
  view.setAttribute("aria-label", describe(picture, words.noDescription))

  const sheet = document.createElement("div")
  sheet.className = "plantoir-picture-view-sheet"
  const close = document.createElement("button")
  close.type = "button"
  close.className = "plantoir-picture-view-close"
  close.textContent = words.close
  const larger = document.createElement("img")
  larger.src = picture.currentSrc || picture.src
  larger.alt = picture.alt
  sheet.append(close, larger)
  view.append(sheet)

  // The view fills the window, so a click anywhere is on Close, on the picture
  // or outside it, and each puts it away. The second click of a double-click
  // is not a new click: it would shut what the first one has just opened.
  view.addEventListener("click", (event) => {
    if (event.detail <= 1) {
      view.close()
    }
  })
  // While the view is open no key is for the page behind: its search and graph
  // take Escape for themselves and stop the browser's own answer to it, which
  // is to close the dialog. Heard on the window, before the page, because
  // printing takes the keyboard off Close. Return held down on the picture goes
  // on repeating, now on Close.
  const keepKeys = (event: KeyboardEvent) => {
    event.stopPropagation()
    if (event.key === "Enter" && event.repeat) {
      event.preventDefault()
    }
  }
  window.addEventListener("keydown", keepKeys, true)
  view.addEventListener("close", () => {
    window.removeEventListener("keydown", keepKeys, true)
    view.remove()
    openView = null
  })

  openView = view
  document.body.append(view)
  // The dialog puts the keyboard on Close, the first thing in it, and back on
  // the picture when it closes, without scrolling the page to it.
  view.showModal()
}

function pictureThatOpens(target: EventTarget | null): HTMLImageElement | null {
  if (target instanceof HTMLImageElement && target.hasAttribute("data-pl-enlarges")) {
    return target
  }
  return null
}

document.addEventListener("click", (event) => {
  const picture = pictureThatOpens(event.target)
  if (picture !== null && event.detail <= 1) {
    enlarge(picture)
  }
})

document.addEventListener("keydown", (event) => {
  const picture = pictureThatOpens(event.target)
  const isPress = event.key === "Enter" || event.key === " "
  if (picture === null || !isPress || event.ctrlKey || event.metaKey || event.altKey) {
    return
  }
  // Space would scroll the page.
  event.preventDefault()
  if (event.repeat) {
    return
  }
  // As a button of the browser's own does: Return presses as it goes down,
  // Space as it is let go. Opened as it went down, Space let go would press
  // Close.
  if (event.key === "Enter") {
    enlarge(picture)
  } else {
    heldBySpace = picture
  }
})

document.addEventListener("keyup", (event) => {
  if (event.key !== " ") {
    return
  }
  const picture = pictureThatOpens(event.target)
  if (picture !== null && picture === heldBySpace) {
    enlarge(picture)
  }
  heldBySpace = null
})

// The browser's Back button while a picture is open: the view goes before the
// new page is put in place.
document.addEventListener("prenav", () => {
  openView?.close()
})

document.addEventListener("nav", () => {
  watcher?.disconnect()
  if (!hasItsWords) {
    return
  }
  const sizes = new ResizeObserver((entries) => {
    for (const entry of entries) {
      mark(entry.target as HTMLImageElement)
    }
  })
  watcher = sizes
  for (const picture of document.querySelectorAll<HTMLImageElement>("article img")) {
    picture.addEventListener("load", () => mark(picture))
    sizes.observe(picture)
  }
})
