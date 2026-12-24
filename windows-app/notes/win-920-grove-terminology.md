# #920 on Windows: the Grove switch, Grove Colours once, and the invented sample names

- Started 01:05 on 2026-12-24; hard stop 03:05. Written, not built. Base: `origin/dev` ea4200d6d.
- Before this: the switch said "Use LCS-specific terminology" over a caption; turned while "This is a club" was on, it gave the club its curriculum folders back; both pickers showed Grove Colours twice, and a stored colour id in no entry showed the first scheme as chosen; three sheets carried the older sample names. The key written, the two lists and the skeleton cases were already right.
- Now: the label is `WizardWording.TerminologySwitchLabel`, alone; `ClubFill.SharedFoldersAfterTheTerminologySwitch` is the club rule; both pickers read `ColourSchemeCatalog.SchemesToList`, and Course Settings its rows and choice from `RowsFor`.
- A stored id in no entry shows an empty box, as the Mac's picker does; nothing is written until a scheme is picked.
- Left alone: Windows' own test fixtures that write the older surname in site names (#920 item 5 leaves them to Windows; no teacher reads them).
