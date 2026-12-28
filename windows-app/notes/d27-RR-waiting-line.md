# The line that says why a button waits is grey (ruling 281.3)

- `StatusColour.SayWhyItWaits(line, words)`: the quiet grey (`TextFillColorSecondaryBrush`), no sign, drawn again when the PC changes between light and dark. The words are the line's own text, so Narrator reads them.
- Add Section (`AddSectionDialog.RefreshValidation`) and Copy a Page (`CopyAPageDialog.RefreshAsk`, every reason `CoursePageCopy.WhyCopyWaits` gives) use it. An Add that failed is still red, in the same place.
- The Mac was already so; `OneRedMarkTests` now holds it.
- Written, not built.
