# Batch N: small ruled changes in Course Settings (Round 43 rulings 72, 74, 76)

Started 07:29 on 2026-12-23, hard stop 09:10. Base `ab01cac04` (the Mac half). The contract is unchanged here.

- **72.** The strip's sentence about a preview, with its button, shows only while a preview made with the earlier settings is up. `PreviewLeases.Lease.Start` is new for each start; the strip keeps those up at the write (`OlderPreviews`), read before the wait for the deploys set for later, and `WhileOlderPreviewsAreUp` drops the sentence when none is left. The button builds only those again.
- **74.** `ClubShortLabel` counts code points (`MaxLength` counts UTF-16 units). `FormBuilders.ClubShortLabelBox` refuses the change in `BeforeTextChanging`, where the box still has its old text and selection, so the caret stays; a longer paste is cut in `TextChanging`, before it is drawn. Text Plantoir puts there itself, a longer label from the file, is not cut.
- **76.** `SectionPreviewLook.UnitWord`, so a likeness is drawn again when the word changes.
