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
// Pictures a popup or a search result shows are not looked at: they are put on
// the page after `nav`.
//
// Nothing is in the HTML the build writes, so with scripts off the page is as
// it always was. A picture that opens is marked `data-pl-enlarges`
// (pictureEnlarger.scss gives it the magnifying-glass pointer).

const HAS_ITS_OWN_PRESS = "a, button, summary, label, .callout.is-collapsible > .callout-title"
const NOT_A_PICTURE = ".pl-figure"

let watcher: ResizeObserver | null = null
let openView: HTMLDialogElement | null = null

// What a screen reader calls the picture: its own description, or the file's
// name when the teacher gave it none.
function describe(picture: HTMLImageElement): string {
  const description = picture.alt.trim()
  if (description !== "") {
    return description
  }
  const file = picture.src.split(/[?#]/)[0].split("/").pop() ?? ""
  try {
    return decodeURIComponent(file)
  } catch {
    return file
  }
}

function isShownSmaller(picture: HTMLImageElement): boolean {
  const isShown = picture.width > 0 && picture.height > 0
  // A pixel's grace: the shown size is a rounded number.
  return isShown && (picture.naturalWidth > picture.width + 1 || picture.naturalHeight > picture.height + 1)
}

function mark(picture: HTMLImageElement) {
  const opens = isShownSmaller(picture)
  if (opens === picture.hasAttribute("data-pl-enlarges")) {
    return
  }
  if (opens) {
    picture.setAttribute("data-pl-enlarges", "")
    picture.setAttribute("role", "button")
    picture.setAttribute("tabindex", "0")
    picture.setAttribute("aria-haspopup", "dialog")
    picture.setAttribute("aria-label", describe(picture))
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
  view.setAttribute("aria-label", describe(picture))

  const sheet = document.createElement("div")
  sheet.className = "plantoir-picture-view-sheet"
  const close = document.createElement("button")
  close.type = "button"
  close.className = "plantoir-picture-view-close"
  close.textContent = "Close"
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
  if (!event.repeat) {
    enlarge(picture)
  }
})

// The browser's Back button while a picture is open: the view goes before the
// new page is put in place.
document.addEventListener("prenav", () => {
  openView?.close()
})

document.addEventListener("nav", () => {
  watcher?.disconnect()
  const sizes = new ResizeObserver((entries) => {
    for (const entry of entries) {
      mark(entry.target as HTMLImageElement)
    }
  })
  watcher = sizes
  for (const picture of document.querySelectorAll<HTMLImageElement>("article img")) {
    if (picture.closest(HAS_ITS_OWN_PRESS) !== null || picture.closest(NOT_A_PICTURE) !== null) {
      continue
    }
    picture.addEventListener("load", () => mark(picture))
    sizes.observe(picture)
  }
})
