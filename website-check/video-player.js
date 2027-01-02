// Run by the app INSIDE a YouTube or Vimeo player's own frame, which an app
// may do in its web view and a page may not. Only for the second opinion,
// when the host's public address did not settle whether the video is there
// (contracts/shared-rules.json -> websiteCheck.videos). Nothing is played.
//
// YouTube's status is the player's private business, not a promise of theirs:
// when it is not there `status` is null, and the answer is "unknown", never
// "broken". A Vimeo video that is gone never gets here: its player answers 404,
// and 403 for an unlisted one written with only its number.
//
// A Vimeo video that its owner has made private answers 200, with a player that
// holds the video's number and nothing else (tried on 28 December 2026). An
// unlisted one holds its title and its files, like any other. The words on
// Vimeo's page are not read: they change with the reader's language.
(() => {
  const facts = { status: null, video: document.querySelector("video") !== null }
  if (/(^|\.)youtube(-nocookie)?\.com$/.test(location.hostname)) {
    try {
      const raw = window.ytcfg?.data_?.PLAYER_VARS?.embedded_player_response
      const said = raw ? JSON.parse(raw).previewPlayabilityStatus : null
      facts.status = said?.status ?? null
      // LOGIN_REQUIRED is also what YouTube says when it doubts that a person
      // is asking, so the reason has to be a private video's own, word for
      // word (tried in these two languages, 28 December 2026). In any other
      // language nothing is said about the video.
      const privateReasons = ["This video is private", "Cette vidéo est privée"]
      if (facts.status === "LOGIN_REQUIRED" && privateReasons.includes(said.reason)) {
        facts.status = "PRIVATE"
      }
    } catch {
      facts.status = null
    }
  } else if (typeof window.playerConfig === "object" && window.playerConfig !== null) {
    const player = window.playerConfig
    const hasNothingToPlay = player.request?.files === undefined && player.video?.title === undefined
    if (player.view === 2 && hasNothingToPlay) {
      facts.status = "PRIVATE"
    } else if (Number.isInteger(player.view) && player.view !== 1 && hasNothingToPlay) {
      // Something else is asked for first, a password perhaps.
      facts.status = "LOCKED"
    } else {
      facts.status = "OK"
    }
  }
  return JSON.stringify(facts)
})()
