# Windows #986 g and h: one group of section settings, and a preview of every section

Started 02:50 on 2026-12-23; hard stop 04:40. Branch `issue/986-gh-section-settings-and-previews-win`, from `issue/986-b-save-and-revert-go-win` at f571e3183, with only the Mac's three contract commits picked onto it. The Mac decided every case (`2026-12-23-review-986-g.md` and `-h.md`, "For the Windows half").

## Built
- Core: `SectionPreviewLook` (what a preview shows, from the settings the form holds), `ChosenSection` (which section is shown), the words in `CourseSettingsWording`.
- `SectionPreviewRow`: a button for each section. Its automation peer adds the selection pattern, which a plain button lacks, so Narrator can say which one is selected. The words in the likeness are out of Narrator's way.
- Course Settings: one "Section Settings" group. When the section changes, the fields shown are taken first, for their own section, and then new controls are made.
- Gone from Course Settings: the swatches and the headline and body samples. New Course keeps them; the code font's sample stays in both.
- The page made anew after an Undo that read the course again whole keeps the section and Advanced (`TakeOverFrom`, was `TakeTheStripFrom`).

## Guidance read (2026-12-23)
- Apple, Pop-up buttons: "Use a pop-up button to present a flat list of mutually exclusive options"; "you can use an introductory label". Scroll views: "It's alright to place a horizontal scroll view inside a vertical scroll view"; "automatically scroll the content only as much as necessary".
- Windows, Combo box: "let users select a single value from a set of items that can be adequately represented with single lines of text".

## For the merge with the Mac's h
- `help/controls.json`: the two new controls (`courseSettingsSectionSettingsPart`, `sectionSettingsFor`) come with the Mac's branch, with `"windows": null`. Both are the contract's own words on Windows too.
- `contracts/README.md` says "the Windows half is to come": the reader is `SectionPreviewLookTests`.

## Proof (VM A, 2026-12-23)
- Red at `f249d2e7d`: all 5 model tests and all 4 window tests failed, each by an assertion.
- Pictures (fixture course, light and dark): `vm-tools/runs/986-gh-win/`, taken before the row was moved 5 to the left to line up with the heading.
- Must-fail rows: `vm-tools/guest/win-986-gh-mustfail.json` (8; 5 to 8 need window tests). Not run.
- That Narrator speaks "selected" was not listened to; what is proven is that each preview is a button and tells UI Automation whether it is the selected one.
