# The marks made consistent (ruling 278, #1029), Mac half: written, not built

One kind of problem wears one mark on both computers: `contracts/shared-rules.json` → `problemMarks`.

- 278.1, the red mark: `DeployNoticeView` is told its mark (the account red, the custom domain keeps the triangle); `ToolchainReadinessNoticeContentView`; the assistant's two failures in `AssistWindowView`; `DeployTokenRows.statusMark` (refused red, ending soon or ended the triangle).
- 278.2: `ScheduledPublishOutcome.Kind.isAFailure` decides, for `ScheduledPublishNoticeView.mark` and for `SectionRowMark.deployStopped(failed:)`. The badge is `SectionRowProblemBadge(mark:)`, and on a selected row it takes the row's own colour as before.
- 278.3: `DeployedFolderNoticeView` wears `info.circle`, secondary.
- 278.4: `EndedBadlyLine` in `TaskPanelParts.swift`, for "Something went wrong" and "Failed (exit n)".
- 278.5: `ChangeLeftPartWayNoticeView` wears the triangle.
- VoiceOver: a mark beside words is hidden, so the words alone are heard. New: the folder notice's mark, which was read before its words. In the list the mark is named by its words: two sentences, one for a deploy that failed and one for a deploy that was not started (ruling 279).

Read live 2026-12-27, Apple's Human Interface Guidelines:

- Accessibility, Vision: "Convey information with more than color alone." "Offer visual indicators, like distinct shapes or icons, in addition to color to help people perceive differences in function and changes in state."
- Color, Best practices: "Use color consistently throughout your interface, especially when you use it to help communicate information like status or interactivity." "Avoid using the same color to mean different things."

Must-fail rows: `d27-II-mustfail.json` (18).
