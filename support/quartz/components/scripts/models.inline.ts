// 3D models opened in the reader's browser (#691): every `<figure
// class="pl-figure pl-model" data-model=...>` the site's transformer placed
// (plugins/transformers/plantoirModels.ts) becomes a model a student can turn
// when they press its button - with the viewer in the site's OWN
// static/three/, which the build puts in a site only when a page has a model.
//
// On every page of every site, so it does nothing until a press: no file is
// fetched and nothing watches the page. What draws is
// static/three/plantoir-viewer.js; this half finds the figures, says what is
// happening, and lets a model go when Quartz changes the page.

type Spec = {
  root: string
  loading: string
  couldNotOpen: string
  cannotDraw: string
  [setting: string]: unknown
}
type OpenModel = {
  press: (button: string) => void
  reset: () => void
  picture: () => string
  close: () => void
}
type Viewer = { openModel: (box: HTMLElement, data: ArrayBuffer, spec: Spec) => Promise<OpenModel> }
type PrintHooks = { prepare: Array<() => Promise<void>> }

// The models open on this page, by their figure.
const open = new Map<HTMLElement, OpenModel>()
// Counts Quartz's page changes: a model that finishes opening after the page
// it was pressed on has gone is let go at once.
let pageChanges = 0

function address(root: string, path: string): string {
  return new URL(`${root.replace(/\/$/, "")}/${path}`, window.location.href).href
}

function part(figure: HTMLElement, name: string): HTMLElement | null {
  return figure.querySelector<HTMLElement>(`.pl-model-${name}`)
}

function say(figure: HTMLElement, words: string) {
  const message = part(figure, "message")
  if (message !== null) {
    message.textContent = words
    message.hidden = words === ""
  }
}

async function fetched(url: string): Promise<ArrayBuffer> {
  const answer = await fetch(url)
  if (!answer.ok) {
    throw new Error(`the model answered ${answer.status}`)
  }
  return answer.arrayBuffer()
}

async function openInPlace(figure: HTMLElement, button: HTMLButtonElement) {
  const view = part(figure, "view")
  const controls = part(figure, "controls")
  const loading = part(figure, "loading")
  if (view === null || controls === null || loading === null || open.has(figure) || button.disabled) {
    return
  }
  const page = pageChanges
  const hadTheKeyboard = document.activeElement === button
  const spec = JSON.parse(figure.dataset.model ?? "{}") as Spec
  say(figure, "")
  button.disabled = true
  figure.classList.add("pl-model-opening")
  loading.textContent = spec.loading
  try {
    const [viewer, data] = await Promise.all([
      import(address(spec.root, "static/three/plantoir-viewer.js")) as Promise<Viewer>,
      fetched(address(spec.root, figure.dataset.modelFile ?? "")),
    ])
    if (page !== pageChanges) {
      return
    }
    // Shown before it is drawn, so the drawing has a size to take.
    view.hidden = false
    figure.classList.add("pl-model-open-now")
    const model = await viewer.openModel(view, data, spec)
    if (page !== pageChanges) {
      model.close()
      return
    }
    open.set(figure, model)
    controls.hidden = false
    if (hadTheKeyboard) {
      // The button pressed has gone: the keyboard goes on from the buttons
      // that turn the model, not from the top of the page.
      controls.querySelector<HTMLButtonElement>("button")?.focus({ preventScroll: true })
    }
  } catch (error) {
    if (page !== pageChanges) {
      return
    }
    view.hidden = true
    figure.classList.remove("pl-model-open-now")
    say(figure, error instanceof Error && error.name === "CannotDraw" ? spec.cannotDraw : spec.couldNotOpen)
  } finally {
    button.disabled = false
    figure.classList.remove("pl-model-opening")
    loading.textContent = ""
    if (hadTheKeyboard && page === pageChanges && !open.has(figure) && document.activeElement === document.body) {
      // Out of use, the button lost the keyboard; back, it has it again, so
      // the reader can press once more and does not start from the page's top.
      button.focus({ preventScroll: true })
    }
  }
}

// A picture of every open model as it stands, for paper (modelFences.print).
// It answers at once, which beforeprint needs: it gives no time to wait.
function pictureEveryOpenModel() {
  for (const [figure, model] of open) {
    if (!figure.isConnected) {
      continue
    }
    let png = ""
    try {
      png = model.picture()
    } catch {
      png = ""
    }
    if (!png.startsWith("data:image/png")) {
      continue
    }
    let picture = figure.querySelector<HTMLImageElement>(":scope > img.pl-model-print")
    if (picture === null) {
      picture = document.createElement("img")
      picture.className = "pl-model-print"
      picture.alt = ""
      part(figure, "view")?.after(picture)
    }
    picture.src = png
  }
}

const hooks = window as unknown as { plantoirPrint?: PrintHooks; plantoirModelsHooked?: boolean }
if (!hooks.plantoirPrint) {
  hooks.plantoirPrint = { prepare: [] }
}
if (!hooks.plantoirModelsHooked) {
  hooks.plantoirModelsHooked = true
  hooks.plantoirPrint.prepare.push(async () => {
    pictureEveryOpenModel()
  })
  window.addEventListener("beforeprint", pictureEveryOpenModel)
}

document.addEventListener("nav", () => {
  const figures = Array.from(document.querySelectorAll<HTMLElement>("figure.pl-model[data-model]"))
  if (figures.length === 0) {
    return
  }
  for (const figure of figures) {
    const button = figure.querySelector<HTMLButtonElement>(".pl-model-open")
    if (button === null) {
      continue
    }
    const pressed = () => {
      void openInPlace(figure, button)
    }
    const turned = (event: Event) => {
      const control = (event.target as HTMLElement).closest<HTMLElement>("[data-model-press]")
      const model = open.get(figure)
      if (control === null || model === undefined) {
        return
      }
      const name = control.dataset.modelPress ?? ""
      if (name === "reset") {
        model.reset()
      } else {
        model.press(name)
      }
    }
    const controls = part(figure, "controls")
    button.addEventListener("click", pressed)
    controls?.addEventListener("click", turned)
    window.addCleanup(() => {
      button.removeEventListener("click", pressed)
      controls?.removeEventListener("click", turned)
    })
  }
  window.addCleanup(() => {
    pageChanges += 1
    for (const [figure, model] of open) {
      try {
        model.close()
      } catch {}
      open.delete(figure)
    }
  })
})
