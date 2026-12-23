# Mac #986 d: an emptied name and an impossible web address put themselves right

Started 02:02 on 2026-12-23; hard stop 04:02. Base `issue/986-b-save-and-revert-go` e9b1562ca. Contract commit baefd9986, pushed first.

## HIG, read live 2026-12-23
- Text fields: "Validate fields when it makes sense. [...] The appropriate time to check the data depends on the context: when entering an email address, it's best to validate when people switch to another field".
- Entering data: "You can also prefill fields with reasonable default values, which can minimize decision making and speed data entry."

## How it works
- `SettingsAutosave.putRight` runs as an edit ends (Return, leaving the field, the field leaving the window, Try Again in a field with the keyboard), BEFORE it looks at what changed. So the file never holds the wrong value and the edit is one step or none.
- `CourseConfiguration.putRightAtTheEndOfAnEdit` holds the rules. The last good value is the autosave's own `lastSeen`: the settings as the last finished edit left them, even when that write failed.
- A domain that goes back gives `custom_domains` back exactly as it was stored (absent, or the older bare string), so nothing is written.
- The orange sentence under the domain is gone; the caption stays. `help/pages/destinations.md` says what happens instead.

## Tests
`TypedValuesResolveTests` (7): all seen red by an assertion first (`runs/986d-red.mac-classes.log`), with the rules as empty functions. Two use the real form in a window: the name with Return, an Undo that reads the course again, then leaving the field; the domain with Return and by leaving. Must-fail rows: `vm-tools/guest/mac-986-d-typed-values-resolve-mustfail.json` (10), not run.

## Left as they are today
- H4, a club's short label (no stop at 12 characters). H5, the sentence for a Cloudflare account ID that cannot be one. The deploy folder's field (986-e).

## Set aside
- A course whose file already holds a domain that cannot be an address, saved by an earlier version, which only warned: it stays until the teacher types a good one or empties the field, and nothing says so any more.
