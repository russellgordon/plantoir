// Keeps, on the canvas itself, a picture of what the VIEWER last drew there
// (#1237). Run inside the page, so it uses nothing from outside itself. A
// browser empties the drawing once it is shown, so it is read in the task that
// drew it: every drawing begins by clearing the canvas, and what is queued at
// that clear runs when the viewer's own work is over and before anything is
// shown. Nothing here asks the viewer to draw: a Reset that draws nothing
// leaves no picture, where the picture for paper would draw it anew.
//
// Giving a canvas a width or a height empties it, without a clear, even when
// the number is the one it had. So the picture is let go then too: a canvas
// emptied after it was drawn is never judged from the picture kept before.
export function keepWhatIsDrawn(canvas) {
  if (canvas.plantoirKept) return
  const gl = canvas.getContext("webgl2")
  const kept = { png: null, times: 0 }
  canvas.plantoirKept = kept
  const clear = gl.clear.bind(gl)
  let queued = false
  gl.clear = (mask) => {
    clear(mask)
    if (queued) return
    queued = true
    queueMicrotask(() => {
      queued = false
      kept.times += 1
      kept.png = canvas.toDataURL("image/png")
    })
  }
  for (const name of ["width", "height"]) {
    const own = Object.getOwnPropertyDescriptor(HTMLCanvasElement.prototype, name)
    Object.defineProperty(canvas, name, {
      configurable: true,
      enumerable: true,
      get() { return own.get.call(canvas) },
      set(value) {
        kept.png = null
        own.set.call(canvas, value)
      },
    })
  }
}
