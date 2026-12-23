# #986 h (Mac): a small likeness of every section's website

Started 02:05 on 2026-12-23, hard stop 04:05. Base `issue/986-g-section-settings` 8ed9f8395.

## The invariant
Each section has one small preview, drawn from that section's settings as they are now, and the chosen one is marked.

## What was built
- `SectionPreviewLook`: the value. `SectionPreviewThumbnail`: the likeness, 283 by 150, from that value only. `SectionPreviewRow`: the buttons, side by side in a sideways scroll view, in the place 986-g left (`sectionPreviews`).
- 1 section: one preview, at the left. 2 sections: both fit in the form. 8: two show whole with part of a third, and the row scrolls. It is brought to the chosen one, and to the one the keyboard is on, without animation and only as far as needed.
- The likeness has fixed sizes, as a picture does; "Section 2" under it is the body text style.
- The chosen one: a 3-point frame and a filled, semibold name, in the system's chosen-item colours.
- The linked words, "Search" and the three list names are the drawing's; they are contract keys too, so both platforms draw the same.

## HIG, read live on 2026-12-23
- Scroll views: "displaying partial content at the edge of a view indicates that there's more content in that direction"; "automatically scroll the content only as much as necessary to help people retain context"; a horizontal scroll view inside a vertical one is "alright".
- Image views: "Use an image button instead of an image view to make a clickable image."
- Buttons: "If you need to include a label, position it below the image button."; "Always include a press state for a custom button."
- Accessibility: "Convey information with more than color alone." Hence the frame, the heavier name and the selected trait.

## Tests
`SectionPreviewTests`, 8, on the real page in a real window. Red first, with an empty value and no row: all but the words test failed on their own assertions (`[]` is not `[1, 2]`, no preview for Section 1, every contract case).
A scroll wheel cannot be tried in the off-screen test window (it does not move the form either), so it was tried in a build with real wheel events over the row: up and down moves the form, sideways moves the row.

## Tried by hand, no unit test
- Bringing the preview the keyboard is on into view: in a build of this branch, with eight sections, the focus put on Section 8 (through accessibility, not by Tab) moved the row until it showed whole. Tab and Space themselves are still to be tried in the merged build.

## Must-fail rows
`vm-tools/guest/mac-986-h-section-previews-mustfail.json`, 12 rows, not run.

## For the merge with 986-b
- `help/pages/section-look.md`, "You changed the wrong section": take "The settings belong to the section that {{control:sectionSettingsFor}} names. Choose {{menu:editUndo}} to take the change back."
- The Save step in `section-look.md` is step 7 here; 986-b removes it.
- `SectionPreviewTests` already keeps its own Undo list and trail. Its one change that would be written is in `testAChangeRedrawsThatSectionsPreviewOnly`: wait for the autosave before the folder goes, as `ChosenSectionSettingsTests` will.
- With 986-d in the tree, `SectionPreviewLook.nameShown` was the same rule as its `courseNameAtTheEndOfAnEdit`: on tree 56 only the latter is left.
- Tests owed there, from the review (L5): a domain being typed for Section 1 when Section 2 is chosen is written once, as one `custom_domains` step, for Section 1, once with the pop-up button and once by clicking a preview (must-fail row: remove `.writtenWhenTheEditEnds("custom_domains")`). Run again: `SettingsAutosaveTests`, `SaveEnablesTests`, `SharedRulesContractTests`, `TypedValuesResolveTests`.

## An empty course name (review, L1)
The preview shows the short title looked up for a known code, else the code, as Round 42 item 38 rules and 986-d writes when the edit ends. `computed_landing_title` in `build_site.py`, and `ComputedSiteTitle` on Windows, fall back to the code alone, without the looked-up title.
