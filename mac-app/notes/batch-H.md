# Batch H: first deploy (#1072, #918)

`scripts/deploy.py` and, for the last item, `scripts/share_plan.py`, so both platforms get it. No contract, no wording and no interface changed. No test contacts a host.

## #1072: the first Cloudflare upload waits for its new project

- `wait_until_new_project_takes_uploads` asks for the upload token (wrangler's own question) once a second for at most 30 s, then the upload goes ahead whatever the answer. Only when this deploy made the project, or made it again.
- **Placed in `publish_to_cloudflare` just before the upload**, not inside `ensure_pages_project` and `remake_pages_project_if_gone` as the diagnosis sketched: a Cancel during a wait there would come before the project's record is saved, and a remade project can have a different address.
- It is silent: no sentence was ruled for it.
- Not proved against Cloudflare: that its upload-token address answers a deploy token's GET this way is read from wrangler's source (the diagnosis). `verify-deploy.sh --first-publish` is the check.

## #918: the typed Netlify name is tidied

- Both answers go through `tidy_typed_site_name`. The retry's `sanitize_netlify_name(...) or suggestion` never reached the suggestion, because the function answers "site" for an empty name; it does now.
- Measured offline, after #799: a site made with a capital no longer rebuilds on every deploy by itself, but any build made outside a deploy bakes the record's capital, and the next deploy then rebuilt. So `ensure_base_url_and_rebuild` compares the host without case (the path still with it).
- Not built: showing the tidied name in the new-site dialog, which belongs with the address sheet ruled on #1019.

## After the review (its lows L1 to L4, and unit plans)

- L1: the wait is above the `before` read, so a new project's late record no longer makes `before` "unknown" and Undo of a first deploy refused.
- L2: accents are folded in a typed Netlify name (`fold_accents`, shared with `sanitize_last_name`).
- L3: each question has 10 s of its own (`cloudflare_api(timeout=)`; every other call is as before), so the wait ends within about 40 s.
- L4: any failed answer is asked again; a Cancel still stops the wait.
- `share_plan.py` waits with the same function before uploading to a project it has just made or made again.
