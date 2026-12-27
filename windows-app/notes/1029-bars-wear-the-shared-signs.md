# The bars wear the shared signs (#1029, ruling 257.4)

Windows only. No word and no colour changes.

- Changed: `GettingReadyNotice` (when its copy failed), `ScheduledPublishNotice` (when a deploy did not go out), `DeployAccountNotice`, `DeployTokenEndNotice`, `CustomAddressNotice`, and the planning bar's caution (`PlanShareNoticeView.Make`).
- Left, because they only inform: `SyncNotice`, `GuidanceNotice`, the band for a deploy that was turned off, `DeployedFolderNotice`, `FolderNotice` in Course Settings. Left, because they have the triangle already: a change left part way, and new problems.
- "Shortened" on page twenty-nine is said of the drawings, of 4a and of 4b alike; the bars' sentences are the contract's and stay.
- An InfoBar still speaks its severity ("Warning", "Error") with its words as it opens, whatever its sign (WinUI's `InfoBar.cpp`, `Severity()`). Its own sign had that word as a name for a screen reader moving through the bar; a custom sign has none, as the triangle in the two lines above has none.

Read live 2026-12-27:

- Apple, Color, Inclusive color: "Avoid relying solely on color to differentiate between objects, indicate interactivity, or communicate essential information."
- Apple, Feedback: "Providing clear, consistent feedback as people interact with your app or game can make it feel intuitive and encourage deeper exploration."
- Microsoft, InfoBar: "A custom icon can be set via the IconSource property." "The InfoBar will retain the assistive technology settings of the severity defined". It recommends 20 px for a custom icon; WinUI's template holds it to 16, the size of its own.
