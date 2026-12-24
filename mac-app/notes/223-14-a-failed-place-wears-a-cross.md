# A place a deploy could not reach wears a cross (ruling 223.14)

- `DeployDestinationChecklist`: a failed place is `xmark` in the primary label colour, at the size of the tick beside it, as Windows writes it (`TaskProgressView.xaml.cs`, `RenderDestinationChecklist`). It was the red circle. The tick is unchanged. "Something went wrong" keeps the red circle (222.8).
- `xmark`, not `xmark.circle.fill`: that one already means "Cancelled" in the panel under the list.
- VoiceOver still says "Failed" (`stateName`).
- No other list draws these rows.
- Not changed, now untrue of the Mac: `contracts/shared-rules.json` `savingSettings.refusedEntry.notMarked`, "On the Mac, beside a row of a list and on a status line ... and the Mac draws no sign with a cross for one anywhere". No ruling gives its new words. `OneRedMarkTests.testTheContractSaysASheetsSentenceHasNoSign` pins it.
- Test: `OneRedMarkTests.testAPlaceThatFailedWearsACrossAndNotTheRedMark`, seen red first. Must-fail rows: `vm-tools/guest/223-14-mustfail.json` (3, not run).
- Apple, Color, read live 2026-12-24: "you can use text labels or glyph shapes to identify objects or states."
- Owed: the picture, light and dark. `plantoir-shot.sh` took nothing ("could not create image from window").
