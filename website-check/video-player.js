// Run by the app INSIDE a YouTube or Vimeo player's own frame, which an app
// may do in its web view and a page may not. Only for the second opinion,
// when the host's public address did not settle whether the video is there
// (contracts/shared-rules.json -> websiteCheck.videos). Nothing is played.
//
// YouTube's status is the player's private business, not a promise of theirs:
// when it is not there `status` is null, and the answer is "unknown", never
// "broken". A Vimeo video that is gone never gets here: its player answers 404.
(() => {
  const facts = { status: null, video: document.querySelector("video") !== null }
  if (/(^|\.)youtube(-nocookie)?\.com$/.test(location.hostname)) {
    try {
      const raw = window.ytcfg?.data_?.PLAYER_VARS?.embedded_player_response
      facts.status = raw ? (JSON.parse(raw).previewPlayabilityStatus?.status ?? null) : null
    } catch {
      facts.status = null
    }
  } else if (typeof window.playerConfig === "object" && window.playerConfig !== null) {
    facts.status = "OK"
  }
  return JSON.stringify(facts)
})()
