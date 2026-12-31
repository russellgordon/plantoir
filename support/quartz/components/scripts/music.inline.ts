// Tunes played in the reader's browser (#679): every `<figure class=
// "pl-figure pl-music" data-music=...>` the site's transformer placed
// (plugins/transformers/plantoirMusic.ts) plays its tune when a student
// presses Play, from the class site's OWN copy of abcjs and of the sounds
// (static/abcjs/, which the build puts in a site only when a page has a tune
// with Play), never from another site.
//
// On every page of every site, so it does nothing at all until a press: no
// file is fetched and nothing watches the page.
//
// * The first press loads abcjs (about 150 KB as a browser downloads it),
//   draws the tune again in the same place with the build's own options so
//   the notes it lights are the ones on the page, and then plays it, each
//   note lit as it sounds. While the sounds load, the status line says so,
//   once, in a polite live region. The button then reads Stop.
// * The drawing is made with getBBox answering no size, as the build's
//   document has none (musicFences.drawing): abcjs then estimates text
//   widths exactly as it did when the site was built, and the picture does
//   not move on the press (measured identical in Chromium and WebKit).
// * One audio context for the page, made on the first press and used by
//   every press after it, and closed when the student leaves the page, so
//   ten presses hold one context, not ten (iPad Safari limits how many a
//   page may have open; #679's implementation review counted 10 made and
//   none closed).
// * A rhythm on a percussion clef plays on a wood block unless the teacher
//   named a sound for it (musicFences.sounds.percussion).
// * Quartz's page change stops whatever is playing, and frees it.
// * Printing: the controls never print (music.scss); the drawing does.

type MusicSpec = {
  abc: string
  options: Record<string, unknown>
  engine: string
  sounds: string
  percussion: number
  play: string
  stop: string
  playLabel: string
  stopLabel: string
  gettingReady: string
  couldNotPlay: string
}

type Playing = {
  synth: { stop: () => void }
  timing: { stop: () => void }
  figure: HTMLElement
}

let musicEngine: Promise<boolean> | null = null
let musicPlaying: Playing | null = null
let musicPageChanges = 0
let musicContext: AudioContext | null = null
// The sound set's files are quiet; abcjs plays them at three times their
// level from its own address for that reason, and does the same here.
const MUSIC_VOLUME = 3.0

function musicAbcjs(): any {
  return (window as unknown as { ABCJS?: unknown }).ABCJS ?? null
}

function loadMusicEngine(url: string): Promise<boolean> {
  if (musicAbcjs() !== null) {
    return Promise.resolve(true)
  }
  if (musicEngine !== null) {
    return musicEngine
  }
  musicEngine = new Promise((resolve) => {
    const script = document.createElement("script")
    script.src = new URL(url, window.location.href).href
    script.setAttribute("spa-preserve", "")
    script.addEventListener("load", () => resolve(musicAbcjs() !== null), { once: true })
    script.addEventListener(
      "error",
      () => {
        musicEngine = null
        script.remove()
        resolve(false)
      },
      { once: true },
    )
    document.head.appendChild(script)
  })
  return musicEngine
}

function musicSay(figure: HTMLElement, words: string) {
  const status = figure.querySelector<HTMLElement>(".pl-music-status")
  if (status !== null) {
    status.textContent = words
  }
}

function musicButton(figure: HTMLElement, spec: MusicSpec, playing: boolean) {
  const button = figure.querySelector<HTMLButtonElement>(".pl-music-play")
  if (button === null) {
    return
  }
  button.textContent = playing ? spec.stop : spec.play
  button.setAttribute("aria-label", playing ? spec.stopLabel : spec.playLabel)
  button.disabled = false
}

function musicUnlight(figure: HTMLElement) {
  for (const lit of Array.from(figure.querySelectorAll(".pl-music-now"))) {
    lit.classList.remove("pl-music-now")
  }
}

function stopMusic() {
  const playing = musicPlaying
  musicPlaying = null
  if (playing === null) {
    return
  }
  try {
    playing.timing.stop()
  } catch {}
  try {
    playing.synth.stop()
  } catch {}
  musicUnlight(playing.figure)
  playing.figure.dataset.musicState = "stopped"
  try {
    const spec = JSON.parse(playing.figure.dataset.music ?? "") as MusicSpec
    musicButton(playing.figure, spec, false)
  } catch {}
}

// The page's one audio context: made on the first press, reused by every
// press after it, and woken from the press itself (Safari's rule).
function musicAudioContext(): AudioContext | null {
  if (musicContext !== null && musicContext.state === "closed") {
    musicContext = null
  }
  if (musicContext === null) {
    const Context = (window.AudioContext ??
      (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext) as
      | typeof AudioContext
      | undefined
    try {
      musicContext = Context ? new Context() : null
    } catch {
      musicContext = null
    }
  }
  try {
    void musicContext?.resume()
  } catch {}
  return musicContext
}

// Closes the page's audio context when the student leaves the page.
function closeMusicContext() {
  const context = musicContext
  musicContext = null
  if (context === null) {
    return
  }
  try {
    void context.close().catch(() => {})
  } catch {}
}

// Draws the tune again where the build drew it, with getBBox answering no
// size for the length of the call (musicFences.drawing).
function redraw(ABCJS: any, holder: HTMLElement, spec: MusicSpec): any {
  const proto = SVGGraphicsElement.prototype as unknown as { getBBox: () => unknown }
  const measured = proto.getBBox
  proto.getBBox = function () {
    return { x: 0, y: 0, width: NaN, height: NaN }
  }
  try {
    return ABCJS.renderAbc(holder, spec.abc, spec.options)[0]
  } finally {
    proto.getBBox = measured
  }
}

// Each voice on a percussion clef that names no sound is given one, in the
// tune abcjs has just drawn: left alone, abcjs plays such a clef on a drum
// kit no site carries (musicFences.sounds.percussion, ruling 305.8). The
// sound named for the whole tune is the melody's, not the drum part's; a tune
// that is only a drum part plays in it (ruling 318.8). The SAME lines as support/music/plantoir-music.mjs, which tells the build which
// sounds the site needs; scripts/test_music.py compares the two.
function percussionPlaysOn(tune: any, program: number) {
  // Where each voice begins: a drum part on a percussion clef, a melody on
  // any other.
  const begun = new Set()
  const melodies = new Set()
  for (const line of tune.lines ?? []) {
    for (const [staffNumber, staff] of (line.staff ?? []).entries()) {
      for (const voiceNumber of (staff.voices ?? []).keys()) {
        const place = `${staffNumber}:${voiceNumber}`
        if (!begun.has(place) && staff.clef?.type !== "perc") {
          melodies.add(place)
        }
        begun.add(place)
      }
    }
  }
  const tuneSoundNamed = Array.isArray(tune.formatting?.midi?.program)
  if (tuneSoundNamed && melodies.size === 0) {
    return
  }
  // The voices that have their sound. A melody in a tune whose sound is
  // named keeps it if its clef changes.
  const settled = new Set(tuneSoundNamed ? melodies : [])
  for (const line of tune.lines ?? []) {
    for (const [staffNumber, staff] of (line.staff ?? []).entries()) {
      for (const [voiceNumber, voice] of (staff.voices ?? []).entries()) {
        const place = `${staffNumber}:${voiceNumber}`
        for (const element of voice) {
          if (element.el_type === "midi" && element.cmd === "program") {
            settled.add(place)
          }
        }
        if (staff.clef?.type === "perc" && !settled.has(place)) {
          voice.unshift({ el_type: "midi", cmd: "program", params: [program] })
          settled.add(place)
        }
      }
    }
  }
}

async function playTune(figure: HTMLElement) {
  if (figure.dataset.musicState === "playing") {
    stopMusic()
    return
  }
  if (figure.dataset.musicState === "loading") {
    return
  }
  let spec: MusicSpec
  try {
    spec = JSON.parse(figure.dataset.music ?? "") as MusicSpec
  } catch {
    return
  }
  stopMusic()
  const page = musicPageChanges
  const button = figure.querySelector<HTMLButtonElement>(".pl-music-play")
  const holder = figure.querySelector<HTMLElement>(":scope > .pl-music-drawing")
  if (button === null || holder === null) {
    return
  }
  figure.dataset.musicState = "loading"
  button.disabled = true
  musicSay(figure, spec.gettingReady)
  // The sound must be started from the press itself on Safari: the audio
  // context is made (or woken) here, before anything is awaited.
  const context = musicAudioContext()
  const failed = () => {
    if (page !== musicPageChanges || !figure.isConnected) {
      return
    }
    figure.dataset.musicState = "failed"
    musicButton(figure, spec, false)
    musicSay(figure, spec.couldNotPlay)
  }
  if (context === null || !(await loadMusicEngine(spec.engine))) {
    failed()
    return
  }
  if (page !== musicPageChanges || !figure.isConnected) {
    return
  }
  const ABCJS = musicAbcjs()
  try {
    ABCJS.synth.registerAudioContext(context)
    const tune = redraw(ABCJS, holder, spec)
    percussionPlaysOn(tune, spec.percussion)
    const synth = new ABCJS.synth.CreateSynth()
    await synth.init({
      audioContext: context,
      visualObj: tune,
      options: { soundFontUrl: new URL(spec.sounds, window.location.href).href, soundFontVolumeMultiplier: MUSIC_VOLUME },
    })
    await synth.prime()
    if (page !== musicPageChanges || !figure.isConnected) {
      synth.stop()
      return
    }
    const timing = new ABCJS.TimingCallbacks(tune, {
      eventCallback: (event: { elements?: Element[][] } | null) => {
        musicUnlight(figure)
        if (event === null || event === undefined) {
          if (musicPlaying !== null && musicPlaying.figure === figure) {
            stopMusic()
          }
          return "continue"
        }
        for (const group of event.elements ?? []) {
          for (const lit of group) {
            lit.classList.add("pl-music-now")
          }
        }
        return "continue"
      },
    })
    musicPlaying = { synth, timing, figure }
    figure.dataset.musicState = "playing"
    musicButton(figure, spec, true)
    musicSay(figure, "")
    synth.start()
    timing.start()
  } catch {
    failed()
  }
}

document.addEventListener("nav", () => {
  const figures = Array.from(document.querySelectorAll<HTMLElement>("figure.pl-music[data-music]"))
  if (figures.length === 0) {
    return
  }
  for (const figure of figures) {
    const button = figure.querySelector<HTMLButtonElement>(".pl-music-play")
    if (button === null) {
      continue
    }
    const pressed = () => {
      void playTune(figure)
    }
    button.addEventListener("click", pressed)
    window.addCleanup(() => button.removeEventListener("click", pressed))
  }
  window.addCleanup(() => {
    musicPageChanges += 1
    stopMusic()
    closeMusicContext()
  })
})
