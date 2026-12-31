// Goes in at the start of every document of a page the app checks out of the
// teacher's sight (contracts/shared-rules.json -> websiteCheck.outOfSight).
//
// Out of sight a web view stops a page's drawing clock: requestAnimationFrame
// never fires, and a PhET simulation then never finishes loading. This keeps
// what the page asks for, and the app turns the clock by calling
// window.plantoirFrame() about 60 times a second. Each frame turns the site's
// own frames inside it. A video player is another website's page: it cannot
// be reached, needs no help, and is left with its own clock.
(() => {
  if (/(^|\.)(youtube|youtube-nocookie|vimeo)\.com$/.test(location.hostname)) return
  let waiting = new Map()
  let made = 0
  window.requestAnimationFrame = (callback) => {
    made += 1
    waiting.set(made, callback)
    return made
  }
  window.cancelAnimationFrame = (number) => {
    waiting.delete(number)
  }
  window.plantoirFrame = () => {
    const now = waiting
    waiting = new Map()
    for (const callback of now.values()) {
      try {
        callback(performance.now())
      } catch (error) {
        reportError(error)
      }
    }
    for (const frame of Array.from(document.querySelectorAll("iframe"))) {
      try {
        frame.contentWindow.plantoirFrame?.()
      } catch {
        // Another website's frame: not ours to look into.
      }
    }
  }
})()
