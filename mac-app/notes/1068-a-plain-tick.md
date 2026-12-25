# A plain tick beside the plain cross (ruling 225.G3, #1068)

**Invariant: in the list of places a deploy goes to, the tick and the cross are both plain and of one weight.**

- Premise: `DeployDestinationChecklist.swift` had the cross already (223.14); the tick was `checkmark.circle.fill` and the cross was thin beside it.
- Now `checkmark` and `xmark`, both bold (`weight(for:)`), as page eleven draws them. The circle (waiting) and the arrows (being deployed to) are unchanged, and so is what VoiceOver says.
- The tick keeps the green of finished (packet 225-P). **For the owner:** the page's drawing has the tick in the colour of ordinary words, as the cross; its words say nothing of colour. If he wants that, `tint(for:)` returns `Color.primary` for both.
- Apple, Icons, read live 2026-12-24: "all interface icons in your app need to use a consistent size, level of detail, stroke thickness (or weight), and perspective." It also says "In general, match the weights of interface icons and adjacent text", "Unless you want to emphasize either the icons or the text": the marks are emphasized here, as the ruling draws them.
- Windows is already so (`TaskProgressView.xaml.cs`, `RenderDestinationChecklist`). No words and no contract change.
- Tests: `OneRedMarkTests` (`testAPlaceThatFailedWearsACrossAndNotTheRedMark`, `testTheTickAndTheCrossAreDrawnInOneWeight`, which compares the drawn rows). Must-fail rows: `vm-tools/guest/225-p-mustfail.json`.
- Looked at in Light and Dark: the view file itself, compiled into a small program with sample places (no deploy to two places was staged, so it is not a picture of Plantoir's window).
