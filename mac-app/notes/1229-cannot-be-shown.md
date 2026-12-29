# The messages that say a whole part cannot be shown wear the red mark (#1229, ruling 288.5)

"Unit Plans Can’t Be Shown" and "The Map Can’t Be Shown" had a grey triangle. Both are now `CannotBeShownView` (`Views/Helpers/`): the shared red mark (`StatusColour.blocking`) above the title, hidden from VoiceOver, which hears the title and the sentence. The words are as they were. A Mac has no Help window of its own, so "Help Can’t Be Shown" is Windows' alone. An empty tab where nothing is wrong keeps its picture: the calendar, the map.

Read live 2026-12-28, Apple's Human Interface Guidelines: Accessibility, Vision, "Convey information with more than color alone."; VoiceOver, Descriptions, "Exclude purely decorative images from VoiceOver."

Must-fail rows: `vm-tools/guest/e28-1229-mac-mustfail.json`.
