# #1095: verify.sh runs its standard-library checks four at a time

Started 11:50, 2026-12-18 (hard stop 14:20). Branch `issue/1095-verify-in-parallel`, cut from `dev` at 164792a1d.

## What changed (verify.sh only)

- **Step 0.6.** The 40 `scripts/test_*.py` files in `pooled_tests_named` run `VERIFY_JOBS` at a time (default 4) before anything else in step 0.5, each one's output and exit status kept in a `mktemp -d` folder. Each check's own line, in its old place, now reads `replay_or_run python3 "$(ran_by_name X)"`: it writes the kept output into the same `/tmp/verify_*.log` and returns the kept status, so the PASS / FAIL lines, their words, their order and any failure output are as before. `python3` and `ran_by_name` stay on the line, so the #1052 bare-line check and the tests that read verify.sh's run lines (`test_image_only_tests_say_so.py`'s `HOST_RUN`) see what they saw.
- **The discovery** pools the files in `pooled_tests_discovered` it is about to run, the same way, then walks its loop as before. The pool folder is removed after the discovery.
- **Nothing runs beside the pool**: the run waits for every pooled check to end before the first in-sequence check starts, so the checks kept in sequence never share the machine with it. Pooled checks therefore run before the in-sequence checks that used to come before them in step 0.5; none of those makes anything a pooled file reads (they are grep checks of the tree, the Help builds, the website shot tests and the launcher drives, each in its own scratch folder).
- **The pool** is bash 3.2 (the gate's `/usr/bin/env bash` is `/bin/bash` 3.2.57 on both Macs; no `wait -n`): slots are characters in a pipe, a check takes one to start and gives it back when it ends. It is started through `run_check`, so a signal to the run reaches it; it passes TERM on to each running check and exits 143. Proven locally under `/bin/bash`: a TERM mid-pool left no python running.
- `VERIFY_JOBS=1` runs nothing early: `_pool_dir` stays empty and `replay_or_run` runs the command itself, exactly the old one-at-a-time run. Anything that is not a whole number of 1 or more stops the run with a line saying so.
- **Swift gate step**: `perl -e 'alarm shift; exec @ARGV' 300 node … </dev/null`, as the timing report proposed; exit 142 fails with "the Swift gate stopped answering for 5 minutes (#1095)" and prints both logs; other outcomes keep their lines. A limit that turns a hang into a failure, not a wait.
- No new PASS / FAIL / SKIP line; the one new printed line is indented ("   scripts/test_*.py: 40 checks run 4 at a time first …"), like the discovery's count line.

## Pooled (46)

Read for: ports or sockets, `ps` / `pgrep` / `lsof` or a fake process table, `docker` / `colima`, a launcher run (`deploy.sh`, `preview.sh`, `setup.sh`), fixed `/tmp` paths, `courses/` / `EXC2O` / `.merged_output`, `HOME` / `Path.home`, signals, `time.sleep`, `node`. A file with any hit stays in sequence unless read and cleared.

Step 0.5 (40), every one in its own temporary folder with none of the above: test_helper_bootstrap (cleared by reading: its `colima` and `docker` are stubs in its own world, with its own `HOME`, `TMPDIR` and a `PATH` of stubs, `/usr/bin` and `/bin`), test_phet (cleared: its `.merged_output` and `PLANTOIR_BUILD_ROOT` are inside its own `mkdtemp`), test_starting_content_prompts, test_graded_folders_new_course, test_fetch_obsidian_addons, test_assessment_kit, test_install_link_readers, test_quartz_analytics_off, test_quartz_additions_wiring, test_preflight_exclusions, test_overall_backlinks, test_course_names, test_club_start, test_build_reads_settings_once, test_unit_plan_template, test_tool_surface_digest, test_task_box_contrast, test_social_card_fonts, test_sidebar_page_marker, test_setup_curriculum_folders, test_section_fingerprint, test_publishable_site, test_print_settings, test_netlify_paths, test_netlify_badge, test_markdown_code, test_machine_line_length, test_how_i_teach, test_graded_folders_rerun, test_folder_titles, test_folder_page_toc, test_explorer_scroll, test_deploy_netlify_headers, test_custom_domains, test_coverage_maps, test_contracts, test_config_write_race (a temporary folder, no threads or processes), test_code_lines_style, test_class_pages, test_backup_leaves_plantoir_addons.

Discovery (6): test_handout_starters (tectonic and poppler on its own temporary folder), test_share_plan (its clock is a fake; the one real child it starts and signals is its own), test_site_files ("node" there is an HTML node), test_setup_school_terms, test_build_keeps_a_readonly_hidden_page_hidden, test_netlify_record_a_deploy_reads.

## Kept in sequence, with the reason

Named in step 0.5, plain shape (59):

- Bind or probe a port, or a socket: test_port_blocks (also lsof, the process table, colima, docker, launchers; named in the brief), test_deploy_sh_questions, test_swift_windows, test_geogebra (port 0, but a bind all the same).
- Read or fake the process table (`ps`, `pgrep`, `lsof`, a process table): test_deploy_while_its_section_deploys (#1106, named in the brief), test_preview_while_deploying, test_deploy_sh_work_leases, test_getting_ready_turn, test_deploy_tokens, test_folder_spelling, test_preview_reach, test_verify_empty_looks, test_stop_quietly, test_stop_preview.
- Run a launcher (`deploy.sh`, `preview.sh`, `setup.sh`, which read the process table, may start containers and write the trail): test_toolchain_bytecode, test_deploy_sh_destination, test_setup_course_deploy_target, test_deploy_non_interactive, test_deploy_cloudflare_project, test_reference_course, test_deploy_words, test_preview_sh_questions, test_launcher_words, test_swift_blocks, test_swift_launcher_marker, test_image_only_tests_say_so, test_trail_lock, test_deploy_folder_target, test_deploy_toolchain_stamp, test_build_freshness_reuse, test_deploy_token_refusal, test_preview_address, test_preview_build_detection, test_page_visibility.
- A fixed `/tmp` path or `courses/`: test_course_code_rule, test_deploy_course_dir_resolution.
- Signals or a real clock: test_verify_lock (signals to a verify.sh it starts), test_figures, test_build_started_marker.
- Name or run docker or node (most only name it in a string; not read one by one, so kept): test_site_health, test_site_disagreements, test_recipe_folders, test_colour_scheme_names, test_overflow_list_ids, test_page_list_order, test_page_features, test_isolation_headers, test_launcher_tests_keep_their_trail (also `HOME`), test_katex_assets, test_font_variables, test_node_warnings, test_quizzes, test_my_progress, test_geogebra_engine, test_typescript_strings, test_sidebar_hiding, test_baked_modules, test_image_runs_find_their_modules.
- Reads the whole working tree while other checks could write in it: test_no_stored_credentials (31 s, the largest saving left on the table; kept because a pooled file making and removing a file under the tree while it walks could fail it).

Not of the plain shape, so untouched: the marking loop (`python3 -B`, about 95 s on the bench), test_held_skills (`-B`), the two-at-once loop (#835), the Help tests, the website shot tests, the `.sh` tests, and every run in the image. Discovery files not listed (test_deploy_sh_plans, test_setup_course_staging, test_setup_course_reference_staging, test_unit_plan_site, test_deploy_says_what_it_replaced, test_npm_audit, test_make_undo_traces, test_build_site_preflight_report, test_section_problems, test_mirror_module_libraries, test_deploy_one_page) run one at a time for the same reasons (launchers, `courses/`, fixed `/tmp`, node, the network).

## Windows twin and text-pinning tests

No `verify.ps1` exists; Windows' `PythonToolchainTests` discovers the files itself and is unchanged. Five tests read verify.sh's text (test_verify_lock, test_verify_empty_looks, test_image_only_tests_say_so, test_image_runs_find_their_modules, test_toolchain_bytecode): all pass on the branch.

## Proof

(filled in below as the runs end)

## Set aside (very unlikely; nothing built)

- A run ended by a signal leaves its pool folder in `$TMPDIR` (a few kilobytes); the EXIT trap is the verify lock's, extracted by test_verify_lock, so it was not touched. A finished run removes it.
- A pooled check that hangs holds the run at step 0.6 instead of at its own line, so the timed log's last line before the stall is the pool's line, not the check's predecessor.
