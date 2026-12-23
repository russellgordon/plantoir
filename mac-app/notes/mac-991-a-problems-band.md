# #991, the Mac half: the band, and Help's item

**Invariant.** No build, deploy or opened section raises the new-problems alert or the Links to Hidden Pages list by itself; a band at the top of that section's page says so.

## Apple's Human Interface Guidelines, read live on 2026-12-23
- Alerts: "Use alerts sparingly." and "Avoid using an alert merely to provide information." The new-problems alert and the Help item's alert both only informed.
- Feedback: "Consider integrating status feedback into your interface. When status feedback is available near the items it describes, people get important information without having to take action or leave their current context."
- VoiceOver: "Inform VoiceOver when visible content or layout changes occur." Each line is announced once, when it appears or its words change.
- The menu bar: an item without dots, since the Help item asks for nothing more.

## How it works
- `SectionFindingsBand` draws two lines from two sentences. `SectionDetailFindings.swift` says where they come from and what the buttons do.
- Problems line: `SectionProblems.unansweredCount`, memory only, worked out when a record is read. A row is new until an answer covered it, so the line stays when the next build finds the same problems (R43-60). What an answer covered is `seen` in the answers file (`sectionProblems.band`, with `sequences` for both platforms).
- Hidden pages line: the offer on disk less an answer that covers it (`linksChecklist.offeredWhen.bandCases`). Not Now answers nothing (R43-61). Dismiss writes the answered file, one Undo step as Not Now's was.
- The count and the list are the same rows because the shared builder now offers only hidden pages that a page students can see links to (R43-62, R43-66). `dependsOn` is always empty; the apps' code for rows under rows (#385) is no longer reached by a new build.
- The links checklist's marker comes after the problems marker in a build, so it moves `markersArrived` too: the band follows any run in the app.
- The one alert left on that view for this is a repair's outcome, after a press on the Problems tab.

## Rejected
- Keeping "new" as the last build's `changed.new`: the line would vanish at the deploy after an ignored preview.
- Comparing `firstSeen` with the time of the last answer: a deploy's refusal lands in the same record, with the same time, and would never show.
- Dropping indirect pages in each app: two copies of one rule, and the marker's count would disagree with the list.
