# 223-M: Undo is in the Edit menu, on the website (#840, ruling 223.20)

Premise check at d01b11612: `website/pages/day-to-day.html` line 19 still had the old sentence, and `website/build.py` still allowed its "publish" phrase. Both were as the packet said.

- The page has the ruled sentences, letter for letter. No other sentence changed.
- The allowed phrase and its comment are gone from `PUBLISH_MEANS_MARKING_A_PAGE`.
- Must-fail, seen red: with the phrase gone and the old sentence still on the page, `python3 website/build.py --check` reports one problem and one test in `website/test_build_data.py` fails. The row is in `vm-tools/guest/223-m-mustfail.json`.
- `site/` is not rebuilt and nothing is deployed: the page goes up with version 2.0.0.
