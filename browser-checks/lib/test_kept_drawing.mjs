// Tests for lib/kept_drawing.mjs (#1237), with a stand-in canvas that empties
// as a browser's does. Run by test_rendered_lib.py.
import { keepWhatIsDrawn } from "./kept_drawing.mjs"

let failures = 0
function expect(name, good, detail) {
  console.log(`${good ? "OK" : "FAIL"}: ${name}${good ? "" : ` (${detail})`}`)
  if (!good) failures += 1
}

globalThis.HTMLCanvasElement = class {
  #width = 300
  #height = 150
  drawing = "empty"
  context = { clear: () => { this.drawing = "empty" } }
  get width() { return this.#width }
  set width(value) { this.#width = value; this.drawing = "empty" }
  get height() { return this.#height }
  set height(value) { this.#height = value; this.drawing = "empty" }
  getContext() { return this.context }
  toDataURL() { return this.drawing }
}

const newCanvas = () => {
  const canvas = new HTMLCanvasElement()
  keepWhatIsDrawn(canvas)
  return canvas
}
const draw = (canvas, model) => {
  canvas.getContext("webgl2").clear(0)
  canvas.drawing = model
}
const taskEnds = () => new Promise((resolve) => setImmediate(resolve))

const canvas = newCanvas()
draw(canvas, "cube")
await taskEnds()
expect("what the viewer drew is kept", canvas.plantoirKept.png === "cube" && canvas.plantoirKept.times === 1, canvas.plantoirKept.png)

for (const name of ["width", "height"]) {
  const emptied = newCanvas()
  draw(emptied, "cube")
  await taskEnds()
  emptied[name] = emptied[name]
  expect(`a canvas emptied by its ${name} after it was drawn has no kept picture`, emptied.plantoirKept.png === null, emptied.plantoirKept.png)
  draw(emptied, "cube again")
  await taskEnds()
  expect(`and drawn again after its ${name}, the new picture is kept`, emptied.plantoirKept.png === "cube again", emptied.plantoirKept.png)
}

const sized = newCanvas()
sized.width = 640
sized.height = 480
expect("the canvas still takes the size it is given", sized.width === 640 && sized.height === 480, `${sized.width} by ${sized.height}`)

const sameTask = newCanvas()
draw(sameTask, "cube")
sameTask.width = 640
await taskEnds()
expect("drawn and emptied in one go, the empty canvas is what is kept", sameTask.plantoirKept.png === "empty", sameTask.plantoirKept.png)

process.exit(failures === 0 ? 0 : 1)
