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

## No section would open (2026-12-27, the first window run)

The red circle was first a `PathIconSource`. `InfoBar.cpp` makes an icon in `OnIconSourcePropertyChanged` and another in `OnApplyTemplate`, both with the source's one `Geometry`; `PathIcon.Data` is marked `RequiresMultipleAssociationCheck`, and `CDependencyObject::VerifyCanAssociate` gives E_INVALIDARG for the second. The section page has a red bar from the start, so every section failed as its page was first drawn. Known to Microsoft as issue 827. A `BitmapIconSource` holds an address, not an object, so any number of icons can be made from it; a `FontIconSource` (the triangle) the same.

`BarRedCircle.png` is 32 by 32 pixels, black, 256 samples a pixel, in a 16-unit box: circle radius 8; stroke x 7.4 to 8.6, y 4.8 to 8.65; dot centre (8, 10.95), radius 0.82.

A `BitmapIcon` holds an `Image`, which WinUI does not hide from a screen reader as it hides a glyph (`icon.cpp`). `StatusColour` hides it in each icon the bar makes, once it has a size.

The picture is 32 pixels, shown at 16: exact at 100% and 200% scaling, a little soft at 250% and more. One of 64 would be sharp there but shrunk to a quarter at 100%, so it stays.
