# Subject tips on Windows: the logic (#1194)

Rulings 235.1 to 235.5. `contracts/shared-rules.json` → `tips.subjectTips`. No view yet.

- `Plantoir.Core/Models/SubjectTips.cs`: the eleven tips (four with `WaitsFor`), the two tables, `IdFor(code)` and `PlaceReady(place)`. Plain functions.
- `CourseCatalog.OntarioCodes` and `.BritishColumbiaCodes`: each province's codes from the lists built into Plantoir.Core. `CourseNameCatalog` joins the two and cannot say which province a code is of.
- `TipRules.ToShow`: a general tip first; a subject tip only when none could show. It asks no release, so it comes at 2.1 too, where no general tip can. A new teacher's waits until the quick start tip was seen or the quick start opened.
- `TipRules.All` stays the eight general tips; `SubjectTips.All` is a list of its own.
- What follows a subject tip is `TipRules.ToFollow`, unchanged.

## For the view piece

- `PlaceReady` answers the id to put among the places ready. `Scheme` is `ClassPageSchemes.Reading` of the course's `class_page_scheme`.
- It says when Show dates in French may COME. Once that tip is showing, its place stands as long as the Language and region row does: choosing French is `Used`, not the place going.
- A tip that waits comes when the piece that finishes its feature removes `waitsFor` from the contract and `WaitsFor` here. No test changes.

## Tests

`SubjectTipsContractTests` (codes, tables, places, the loop over the tips that wait) and `TipsContractTests` (words, when one comes, what follows). Must-fail rows: `vm-tools/guest/1194-lw-win-mustfail.json`. Written on a Mac, not built there.
