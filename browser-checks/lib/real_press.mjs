// A press the way a student makes one (#761), for the browser checks that
// drive Chrome over the DevTools protocol.
//
// `element.click()` runs the element's own handler wherever it lies: under
// another element, off the page, or drawn over by the text beside it. Two
// controls no pointer could reach passed that way (#755, #759). So a check
// that stands in for a student's press uses this:
//
//   const pointer = realPointer({ send, evaluate })
//   await pointer.press(`document.querySelector(".the-button")`, "the button")
//
// 1. the control is brought to the middle of the window, and its box is left
//    to stop moving;
// 2. the pointer moves to its centre, and the browser is asked what a
//    pointer there HITS: the control or something inside it, or the press
//    is refused, by an Error that names what lies there; a control that
//    cannot be seen is refused too;
// 3. the pointer presses and releases, as CDP Input events, which the
//    browser hit-tests as it does a mouse's.
//
// `node` is a JavaScript expression for the element, read in the page.
// `onPress` (optional) is JavaScript read in the page just before the button
// goes down, for a check that times what the press starts.
//
// `greyed: true` presses a control that is greyed out, for a check that
// nothing comes of it; without it a greyed control is refused.
//
// `fromLeft: 4` presses that many pixels in from the control's left edge
// instead of at its centre, for a row whose marker is not its link.
// `modifiers` holds keys down, numbered as DevTools does (1 is Option).
//
// "Something inside it" may be a control of its own (a link in a summary):
// a check that must not press that one uses `fromLeft`, or asks afterwards
// that it was not followed.
//
// No packages; Node 22. Tested by test_real_press.mjs.

// How many frames a control's box is given to stop moving (two alike end
// the wait at once, which is the usual case).
const MOST_FRAMES = 120

// Run in the page: brings the control into view and answers its centre, or
// why it has none.
const PLACE = (node, greyed, fromLeft) => `(async () => {
  const element = ${node}
  if (!element) return { problem: "is not on the page" }
  element.scrollIntoView({ block: "center", inline: "nearest", behavior: "instant" })
  const frame = () => new Promise((resolve) => requestAnimationFrame(resolve))
  let last = null
  for (let count = 0; count < ${MOST_FRAMES}; count += 1) {
    await frame()
    const box = element.getBoundingClientRect()
    const now = [box.left, box.top, box.width, box.height].join(" ")
    if (now === last) {
      if (box.width === 0 || box.height === 0) return { problem: "is on the page but not drawn, so nobody can press it" }
      if (element.matches(":disabled") && !${greyed}) return { problem: "is greyed out" }
      return { x: box.left + Math.min(${fromLeft ?? Infinity}, box.width / 2), y: box.top + box.height / 2 }
    }
    last = now
  }
  return { problem: "never stopped moving" }
})()`

// Run in the page, with the pointer already there: what a press would hit.
// A control at opacity 0, its own or an ancestor's, still has a box and is
// still hit, so it is asked for by name. One that fades in under the pointer
// (Quartz's copy button) is given the frames it needs to begin.
const HIT = (node, point) => `(async () => {
  const seen = () => !!${node}?.checkVisibility({ opacityProperty: true, visibilityProperty: true })
  for (let count = 0; count < ${MOST_FRAMES} && !seen(); count += 1) await new Promise((resolve) => requestAnimationFrame(resolve))
  if (!seen()) return { unseen: true }
  const element = ${node}
  const hit = document.elementFromPoint(${point.x}, ${point.y})
  if (!hit) return { inside: false, hit: "nothing (it is outside the window)" }
  const name = hit.tagName.toLowerCase() + Array.from(hit.classList).map((word) => "." + word).join("")
  return { inside: !!element && element.contains(hit), hit: name }
})()`

export function realPointer({ send, evaluate }) {
  // Where the control's centre is, with the pointer on it. Throws when a
  // pointer there would not reach the control.
  const aim = async (node, what = node, { greyed = false, fromLeft = null, modifiers = 0 } = {}) => {
    const point = await evaluate(PLACE(node, greyed, fromLeft))
    // A check whose `evaluate` answers { thrown } rather than throwing
    // lands here too: no centre was read.
    if (typeof point?.x !== "number") throw new Error(`${what} ${point?.problem ?? `could not be found (${point?.thrown ?? "the page did not answer"})`}`)
    await send("Input.dispatchMouseEvent", { type: "mouseMoved", x: point.x, y: point.y, modifiers })
    // Asked after the move: what shows on hover may cover the control.
    const found = await evaluate(HIT(node, point))
    if (found?.unseen) throw new Error(`${what} is on the page but cannot be seen, even with the pointer on it, so a student cannot press it`)
    if (!found?.inside) throw new Error(`a pointer ${fromLeft === null ? "at the centre" : "at the left end"} of ${what} hits ${found?.hit}, not it, so a student cannot press it`)
    return point
  }
  const press = async (node, what = node, { onPress = null, greyed = false, fromLeft = null, modifiers = 0 } = {}) => {
    const point = await aim(node, what, { greyed, fromLeft, modifiers })
    if (onPress !== null) await evaluate(`(() => { ${onPress}; return true })()`)
    await send("Input.dispatchMouseEvent", { type: "mousePressed", x: point.x, y: point.y, button: "left", buttons: 1, clickCount: 1, modifiers })
    await send("Input.dispatchMouseEvent", { type: "mouseReleased", x: point.x, y: point.y, button: "left", buttons: 0, clickCount: 1, modifiers })
    return point
  }
  return { aim, press }
}
