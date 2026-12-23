# Windows #986 d and f joined with g and h

Branch `issue/986-dfgh-win`: `22ea77a27` with `4b0b08000` merged in, then the fixes the three reviews asked for.

- **The wheel over the previews** (g and h, M1) was measured first: the row moved and the page stood still. The row now hands a plain turn to the page. A turn moves a page by 15% of what is in view, measured beside the row at two window heights; the page goes as far with the pointer over the previews. A sideways wheel, Shift with the wheel, the scroll bar and the keyboard still move the row.
- **New Course** (f, M1): the curriculum pages, coverage map and two starting-content switches draw the Marks list again. Seen red in the wizard with the map's switch.
- **After Return** the box shows an address as it was kept (`HTTPS://cs.school.ca/` becomes `cs.school.ca`).
- **The info button beside a greyed tick** says "unticked", the Mac's word; a folder list's still says "removed".
- `ADomainThatCannotBeAnAddressIsNeverWrittenHoweverTheEditEnds` also holds that the box goes back when Plantoir leaves the front. Whether it should is parked; if the answer is no, that one line changes.
- Not here: `contracts/README.md` still says of the previews "the Windows half is to come"; name `SectionPreviewLookTests` there at the merge.
- Must-fail rows: `win-986-df-mustfail.json` 16 to 20, `win-986-gh-mustfail.json` 9. Not run.
