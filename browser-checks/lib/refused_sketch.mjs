// The waits of the GeoGebra check (#819, #875, browser-checks/
// geogebra_applet.mjs). The first: the refused-file case. Press an unopened sketch whose file is
// refused, then wait for the page to say it could not load it.
//
// That case failed a gate now and then on a busy Mac and passed on the next
// run, saying only that the message below the sketch was empty. It read the
// message for about 20 s after a press it never confirmed, so a press that
// missed and a page that was still on its way looked the same. Now each has
// its own answer:
//
// - the press is confirmed by what it causes (the sketch opening, or its file
//   asked for), and one that did not land is made once more, and said;
// - the message is waited for past the page's OWN limit (GIVE_UP_MS, 60 s,
//   geogebra.inline.ts), after which the page must have said something. So a
//   page that says nothing by then is the page's fault, not the wait's.
//
// Nothing here waits a fixed time for a state it can ask about: both ceilings
// are only for a state that never comes. No packages. Tested by
// test_refused_sketch.mjs, with no browser.

// How long a press may take to show it landed. The browser answers a mouse
// event once the page has handled it, so this is met on the first look.
export const PRESS_CEILING_MS = 10000
// Above the page's own 60 s.
export const MESSAGE_CEILING_MS = 75000

// `press()` presses the button and answers { why } when it could not;
// `read()` answers { opening, loaded, said, message } from the page; `asked()`
// is how many requests for a sketch's file have been refused so far. `clock`
// is { now, pause }, for the test. Answers { gave, notes, why, ms }: `gave`
// when the contract's words are said, otherwise `why`; `notes` are lines for
// the log whichever way it went.
export async function refusedSketchSays({ press, read, asked, clock }) {
  const notes = []
  const askedBefore = asked()
  let started = 0
  // The first look that answers `true`, or null at the ceiling.
  const until = async (ceiling, reached) => {
    for (;;) {
      const state = await read()
      if (reached(state)) return state
      if (clock.now() - started >= ceiling) return null
      await clock.pause(250)
    }
  }
  const landed = (state) => state.opening || state.said || state.loaded || asked() > askedBefore

  let arrived = null
  for (let attempt = 1; attempt <= 2 && arrived === null; attempt += 1) {
    started = clock.now()
    const pressed = await press()
    if (pressed.why) return { gave: false, notes, why: pressed.why, ms: null }
    arrived = await until(PRESS_CEILING_MS, landed)
    if (arrived === null) notes.push(`press ${attempt} on the sketch did not land: ${PRESS_CEILING_MS / 1000} s later it was not opening and its file had not been asked for`)
  }
  if (arrived === null) return { gave: false, notes, why: "two presses on its button did not land, so its file was never asked for", ms: null }

  const end = await until(MESSAGE_CEILING_MS, (state) => state.said || state.loaded)
  const ms = Math.round(clock.now() - started)
  if (end !== null && end.said) return { gave: true, notes, why: "", ms }
  const facts = `${asked() - askedBefore} request(s) for its file refused`
  if (end !== null) return { gave: false, notes, why: `the sketch opened all the same (${facts})`, ms }
  const last = await read()
  return { gave: false, notes, why: `the page never said the contract's couldNotLoad below it, ${Math.round(ms / 1000)} s after a press that landed and past the page's own 60 s limit (${facts}): ${JSON.stringify(last)}`, ms }
}

// How long a drag may take to show in the sketch.
export const DRAG_CEILING_MS = 10000

// A sketch already tapped: waits until it has opened or the page has said it
// could not, whichever comes, past the page's own 60 s. It once waited about
// 30 s, so a sketch the page was still opening on a busy Mac was "did not
// open" with no words. `read()` answers { loaded, message }. Answers
// { opened, why, ms }.
export async function sketchOpens({ read, clock }) {
  const started = clock.now()
  for (;;) {
    const state = await read()
    const ms = Math.round(clock.now() - started)
    if (state?.loaded === true) return { opened: true, why: "", ms }
    // No answer from the page is "not yet", never a message.
    if (typeof state?.message === "string" && state.message !== "") return { opened: false, why: state.message, ms }
    if (ms >= MESSAGE_CEILING_MS) return { opened: false, why: `it neither opened nor said it could not in ${Math.round(ms / 1000)} s, past the page's own 60 s limit`, ms }
    await clock.pause(250)
  }
}

// After a drag that should move something: what `read()` answers once it is
// no longer `before`, or `before` still at the ceiling. The browser answers
// the pointer's release before GeoGebra has drawn, so one look a fixed
// moment later can be too early.
export async function dragMoved({ read, before, clock }) {
  const started = clock.now()
  for (;;) {
    const value = await read()
    if (value !== before || clock.now() - started >= DRAG_CEILING_MS) return value
    await clock.pause(50)
  }
}
