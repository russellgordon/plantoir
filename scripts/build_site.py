#!/usr/bin/env python3
import errno
import os
import shutil
import sys
import argparse
try:
    import frontmatter
except ImportError:
    frontmatter = None
import subprocess
import signal
import html
import hashlib
import json
import re
import unicodedata
import urllib.parse
from pathlib import Path

# The embeddable Python used by the native Windows runtime replaces
# sys.path wholesale (python311._pth), so the script's own folder must
# be added by hand before sibling imports. Harmless everywhere else.
import sys as _sys
_sys.path.insert(0, str(Path(__file__).resolve().parent))
import site_health
import contracts
import machine_line
import class_pages
import course_names
# The site's own title: worked out in course_names.py, where the sharing card
# (social_card.py) calls the same function.
from course_names import computed_landing_title, get_grade_label
import custom_domains
import markdown_code
import how_i_teach
import page_visibility
import page_features
import figures
import geogebra
import folder_site
import github_pages
import models
import kept_downloads
import pasted_frames
import phet
import circuits
import music
import swift_blocks
import section_problems
import site_fonts
import site_said
import site_files
import print_settings
import quizzes
import my_progress
import reference_course
import scheme_colours
import stop_preview
import toolchain_paths
from datetime import date, datetime, timezone
import stat as stat_module
import tempfile
import threading
import time


# ---- Host OS signaling (for example command rendering) ----------------------
_HOST_OS = "unknown"
def _is_windows(host_os: str) -> bool:
    return (host_os or "").lower() == "windows"

def _cmd_example(script_base: str, course, section, host_os: str) -> str:
    return (f".\\{script_base}.bat {course} {section}") if _is_windows(host_os) else (f"./{script_base}.sh {course} {section}")
# ----------------------------------------------------------------------------

# --- ADD: PATCH LOCALE helper (placed near the bottom of file in the live code) ---
# --- #871: teacher-typed values written into TypeScript ----------------------
#
# A short label, an emoji, a footer, a custom domain, a font or a locale from
# `course_config.json` lands INSIDE a quoted string in quartz.config.ts or
# Footer.tsx. Written as it stands, a `"` ended the string early and the site
# did not build (esbuild: "Unexpected identifier"), a `\` was read as the start
# of an escape (`C:\Club` showed as "C:Club", a `\u` before a letter that is
# not hex stopped the build), and in the footer's template literal a `${`
# was run as code. Every such value goes through `typescript_string`, which is
# JSON's own quoting: a JSON string is a valid JavaScript string literal that
# reads back as exactly the text it holds. The rule and its cases are
# `contracts/shared-rules.json` -> `typescriptStrings`.

# A whole double-quoted or single-quoted string literal as written in a
# TypeScript file, escapes included, so a value that was written escaped is
# matched to its closing quote rather than to the first `\"` inside it.
TS_DOUBLE_QUOTED = r'"(?:[^"\\\n]|\\.)*"'
TS_SINGLE_QUOTED = r"'(?:[^'\\\n]|\\.)*'"


def typescript_string(value: str) -> str:
    """`value` as a double-quoted TypeScript string literal (#871).

    Reads back as exactly `value`: a quote, a backslash and every control
    character are escaped; every other character, an emoji or an accented
    letter included, is written as itself.
    """
    return json.dumps(str(value), ensure_ascii=False)


def patch_quartz_locale(quartz_config_path: Path, locale_code: str):
    """
    Ensure `locale: "<code>",` in quartz.config.ts matches `locale_code`.
    Tries a targeted replacement first; if not present, injects a locale key
    at the start of the exported config object.
    """
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return
    try:
        src = quartz_config_path.read_text(encoding="utf-8")

        # 1) Targeted replacement: locale: "..." or locale: '...'
        pattern = re.compile(r'(locale\s*:\s*)(' + TS_DOUBLE_QUOTED + '|' + TS_SINGLE_QUOTED + ')')
        def _repl(m: re.Match) -> str:
            return f'{m.group(1)}{typescript_string(locale_code)}'
        new_src, n = pattern.subn(_repl, src, count=1)

        # 2) Fallback: inject after the opening of defineConfig({ ... })
        if n == 0:
            m = re.search(r'defineConfig\(\s*\{', src)
            if m:
                insert_at = m.end()
                new_src = src[:insert_at] + f'\n  locale: {typescript_string(locale_code)},' + src[insert_at:]
                n = 1
            else:
                new_src = src

        if n > 0 and new_src != src:
            result = toolchain_paths.write_file(str(quartz_config_path), new_src.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to set locale in quartz.config.ts:", result.stderr.decode())
            else:
                print(f'✅ Set Quartz locale → "{locale_code}"')
        else:
            print("ℹ️ Quartz locale already set as desired (no change).")
    except Exception as e:
        print(f"⚠️ Error patching Quartz locale: {e}")

# --- Base URL helper & resolution -------------------------------------------
def clean_base_url(val: str | None) -> str:
    """Normalize a domain/baseUrl: strip http(s):// scheme, whitespace, and trailing slashes."""
    if not val:
        return ""
    val = val.strip()
    val = re.sub(r"^https?://", "", val, flags=re.IGNORECASE)
    val = val.rstrip("/")
    return val

# The address a deploy's own rebuild is for (#799). deploy.py sets it on the
# build it starts when the build's baseUrl is not the destination's, so that
# rebuild bakes THAT address in; without it the rebuild resolved the same
# address again from the records, and a Cloudflare deploy of a course that
# also had a Netlify record rebuilt on every deploy for an address it never
# got (measured on Windows, #799). Read only here, and only from the
# environment of the one build deploy.py runs.
DEPLOY_BASE_URL_VARIABLE = "PLANTOIR_DEPLOY_BASE_URL"


def resolve_section_domain(course_dir: Path, config: dict, section_number: int) -> str:
    """
    Find the public hostname/domain for this course section.
    Checks:
      0. The address deploy.py's own rebuild is for (DEPLOY_BASE_URL_VARIABLE)
      1. Advanced custom domain in course_config.json
      2. The PRIMARY destination's site marker: .cloudflare_sites/sectionN.json
         for a course that deploys to Cloudflare Pages, .github_sites/sectionN.json
         for GitHub Pages, else .netlify_sites/sectionN.json (or legacy
         .netlify_site.json)
      3. Another service's marker: Netlify's or Cloudflare's, never GitHub's,
         whose address has a folder in it that a site elsewhere does not
    Returns empty string if not yet published / no domain assigned.
    """
    section_key = f"section{section_number}"

    # 0. A deploy's own rebuild, for the destination it is deploying to. It is
    # the address deploy.py chose for THIS leg: the leg's own custom domain
    # when the course records one (custom_domains, by destination type), else
    # the service's host - so it is used as given, whatever its shape: a
    # Unicode domain, a trailing dot and a path all stay what deploy.py asked
    # for. It cannot break quartz.config.ts, because patch_quartz_base_url
    # writes it through typescript_string (#871), which escapes a quote, a
    # backslash and a line break (test_typescript_strings.py ->
    # test_the_base_url_reads_back_and_is_replaced_whole).
    # REJECTED: a host-name shape check (#799's third review, L2), which
    # resolved a value it refused as if the variable were unset. Measured
    # (#799's fourth review, M1): for the second destination of a two-host
    # course, a Cloudflare domain of `cours.école.ca` or `c.school.ca.` then
    # fell through to the records, which follow the PRIMARY, so the Cloudflare
    # site went out carrying the Netlify address and rebuilt on every deploy.
    asked_for = clean_base_url(os.environ.get(DEPLOY_BASE_URL_VARIABLE, ""))
    if asked_for:
        return asked_for

    # 1. Custom domain from course_config.json — keyed by destination type
    # since a course may publish to more than one place at once, but the
    # baseUrl baked into THIS build (sitemap, RSS, social-card absolute
    # URLs) can only ever be one value. Reads the PRIMARY destination's own
    # domain, matching what the "Live URL" link on a finished deploy has
    # always pointed at — the mac/Windows apps' "Advanced" custom-domain
    # fields are per-destination for exactly this reason (a Netlify-only
    # domain must never leak into a Cloudflare Pages leg's own link), and
    # the primary is the one destination this single build is canonically
    # published as. An older, single-string shape is read as the primary's:
    # it was written back when a course could only ever have one destination,
    # so there was only ever one destination it could have meant.
    #
    # Read by custom_domains.for_destination, the one Python reader of the
    # format (contracts/file-formats.json -> customDomainReading, #904). Until
    # #904 this read it itself: a bare string reached a course whose primary
    # is a FOLDER, which has no address, and a list or a number in the setting
    # raised AttributeError and stopped the build (measured, Python 3.14).
    section_custom_domain = custom_domains.for_destination(
        config, section_number, custom_domains.primary_destination_type(config))
    cleaned = clean_base_url(section_custom_domain)
    if cleaned:
        return cleaned

    # 2 and 3. The site markers, the PRIMARY destination's first (#799). The
    # Netlify marker used to be read first whatever the course deployed to,
    # so a course that deploys to Cloudflare Pages and had ever been deployed
    # to Netlify was built with its Netlify address: on the live Cloudflare
    # site that is the wrong address in every social card, sitemap and feed,
    # and deploy.py, which compares the build's baseUrl with the destination's,
    # rebuilt on every Cloudflare deploy. The primary is the one destination
    # this single build is canonically published as, as for the custom domain.
    def netlify_marker_domain() -> str:
        stable_netlify = course_dir / ".netlify_sites" / f"{section_key}.json"
        if stable_netlify.is_file():
            try:
                data = json.loads(stable_netlify.read_text(encoding="utf-8"))
                if data.get("custom_domain"):
                    return clean_base_url(data["custom_domain"])
                if data.get("ssl_url"):
                    return clean_base_url(data["ssl_url"])
                if data.get("url"):
                    return clean_base_url(data["url"])
                if data.get("name"):
                    return f"{data['name']}.netlify.app"
            except Exception:
                pass

        legacy_netlify = course_dir / section_key / ".netlify_site.json"
        if legacy_netlify.is_file():
            try:
                data = json.loads(legacy_netlify.read_text(encoding="utf-8"))
                if data.get("custom_domain"):
                    return clean_base_url(data["custom_domain"])
                if data.get("ssl_url"):
                    return clean_base_url(data["ssl_url"])
                if data.get("url"):
                    return clean_base_url(data["url"])
                if data.get("name"):
                    return f"{data['name']}.netlify.app"
            except Exception:
                pass
        return ""

    def cloudflare_marker_domain() -> str:
        stable_cf = course_dir / ".cloudflare_sites" / f"{section_key}.json"
        if stable_cf.is_file():
            try:
                data = json.loads(stable_cf.read_text(encoding="utf-8"))
                if data.get("subdomain"):
                    return clean_base_url(data["subdomain"])
                if data.get("name"):
                    return f"{data['name']}.pages.dev"
                if data.get("production_branch_url"):
                    return clean_base_url(data["production_branch_url"])
            except Exception:
                pass
        return ""

    def github_marker_domain() -> str:
        record = github_pages.load_record(course_dir, section_number)
        return clean_base_url(record.get("address")) if record else ""

    primary = custom_domains.primary_destination_type(config)
    if primary == "cloudflare_pages":
        order = (cloudflare_marker_domain, netlify_marker_domain)
    elif primary == "github_pages":
        order = (github_marker_domain, netlify_marker_domain, cloudflare_marker_domain)
    else:
        order = (netlify_marker_domain, cloudflare_marker_domain)
    for marker_domain in order:
        found = marker_domain()
        if found:
            return found

    return ""

def patch_quartz_base_url(quartz_config_path: Path, base_url: str):
    """
    Ensure `baseUrl: "<domain>",` in quartz.config.ts matches `base_url` (or empty string if not deployed).
    """
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return
    try:
        src = quartz_config_path.read_text(encoding="utf-8")
        clean_val = clean_base_url(base_url)
        replacement = typescript_string(clean_val) if clean_val else 'undefined'

        # Match baseUrl: "...", baseUrl: '...', baseUrl: undefined, baseUrl: null
        pattern = re.compile(r'(baseUrl\s*:\s*)(' + TS_DOUBLE_QUOTED + '|' + TS_SINGLE_QUOTED + r'|undefined|null)')
        def _repl(m: re.Match) -> str:
            return f'{m.group(1)}{replacement}'
        new_src, n = pattern.subn(_repl, src, count=1)

        if n > 0 and new_src != src:
            result = toolchain_paths.write_file(str(quartz_config_path), new_src.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to set baseUrl in quartz.config.ts:", result.stderr.decode())
            else:
                if clean_val:
                    print(f'✅ Set Quartz baseUrl → "{clean_val}"')
                else:
                    print('✅ Cleared Quartz baseUrl')
        elif n > 0:
            pass
        else:
            print("⚠️ Could not find baseUrl in quartz.config.ts to update")
    except Exception as e:
        print(f"⚠️ Error updating baseUrl in quartz.config.ts: {e}")

def patch_quartz_analytics_off(quartz_config_path: Path):
    """
    Ensure quartz.config.ts says `analytics: null`, idempotently (#594).

    Quartz v4.5.0's own default is `analytics: { provider: "plausible" }`,
    and Plantoir has no analytics setting and never set one up — so until
    2026-10-19 every site it built (Cloudflare, a folder, Preview) loaded
    https://plausible.io/js/script.manual.js on every page and sent each
    student's page view to plausible.io for a domain nobody had registered.
    Netlify sites were spared only by accident: the ad-badge policy
    (netlify_badge.py) happened to block the injected script. A page-view
    counter nobody set up is a privacy fault, not a feature, so it is
    switched off here rather than allowed through the policy. Any other
    provider block a future Quartz default carries is switched off the same
    way.
    """
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return
    try:
        src = quartz_config_path.read_text(encoding="utf-8")
        # `analytics: { ... },` — Quartz's provider objects hold no nested braces.
        pattern = re.compile(r'(analytics\s*:\s*)\{[^{}]*\}')
        new_src, n = pattern.subn(r'\1null', src, count=1)
        if n > 0 and new_src != src:
            result = toolchain_paths.write_file(str(quartz_config_path), new_src.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to turn Quartz's page-view counter off:", result.stderr.decode())
    except Exception as e:
        print(f"⚠️ Error turning Quartz's page-view counter off: {e}")

# --- ADD: Patch typography fonts in quartz.config.ts -------------------------
def _escape_font(val: str) -> str:
    # The family name as a whole TypeScript string literal, quotes included
    # (#871): this used to escape a `"` and leave a `\`, which then reached
    # re.subn as a template escape ("bad escape \s") or ended the string.
    return typescript_string(val)

def typography_in(quartz_config_path: Path) -> dict:
    """The header, body and code fonts quartz.config.ts names."""
    content = quartz_config_path.read_text(encoding="utf-8")
    fonts = {}
    for field in ("header", "body", "code"):
        found = re.search(rf'typography\s*:\s*\{{[^}}]*?\b{field}\s*:\s*(' + TS_DOUBLE_QUOTED + ')', content)
        if found:
            fonts[field] = json.loads(found.group(1))
    return fonts


def patch_typography_fonts(quartz_config_path: Path, header_font: str, body_font: str, code_font: str):
    """
    Updates the typography block in quartz.config.ts to use the selected fonts.
      typography: {
        header: "<header_font>",
        body: "<body_font>",
        code: "<code_font>",
      },
    Tries targeted replacements first; if not found, replaces the whole block.
    """
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return

    try:
        with open(quartz_config_path, "r", encoding="utf-8") as f:
            content = f.read()

        hf = _escape_font(header_font)
        bf = _escape_font(body_font)
        cf = _escape_font(code_font)

        changed = False

        # Targeted replacements within existing typography block
        def replace_field(src: str, field: str, value: str) -> tuple[str, bool]:
            # Replace the value of e.g. header: "Old"
            pattern = re.compile(
                rf'(typography\s*:\s*\{{[\s\S]*?{field}\s*:\s*)' + TS_DOUBLE_QUOTED,
                flags=re.DOTALL
            )
            # A function, not a template: the value's own backslashes are text.
            new_src, n = pattern.subn(lambda match: match.group(1) + value, src, count=1)
            return new_src, (n > 0)

        new_content, hit_h = replace_field(content, "header", hf)
        new_content, hit_b = replace_field(new_content, "body", bf)
        new_content, hit_c = replace_field(new_content, "code", cf)

        changed = hit_h or hit_b or hit_c

        if not changed:
            # Replace the entire typography block if targeted replacements failed
            block_re = re.compile(r'typography\s*:\s*\{[\s\S]*?\}\s*,?', flags=re.DOTALL)
            new_block = (
                'typography: {\n'
                f'        header: {hf},\n'
                f'        body: {bf},\n'
                f'        code: {cf},\n'
                '      },'
            )
            new_content2, n2 = block_re.subn(lambda match: new_block, new_content, count=1)
            if n2 == 0:
                # As a last resort, try to inject a typography block next to colors/theme
                # Insert after "theme: {" opening if present
                theme_open = re.search(r'(theme\s*:\s*\{)', new_content)
                if theme_open:
                    insert_at = theme_open.end()
                    new_content2 = new_content[:insert_at] + "\n      " + new_block + new_content[insert_at:]
                    changed = True
                else:
                    new_content2 = new_content
            else:
                changed = True
            new_content = new_content2

        if changed:
            result = toolchain_paths.write_file(str(quartz_config_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to update typography fonts in quartz.config.ts:", result.stderr.decode())
            else:
                print(f"✅ Set fonts → header: '{header_font}', body: '{body_font}', code: '{code_font}'")
        else:
            print("ℹ️ Typography fonts already match desired values (no change).")

    except Exception as e:
        print(f"⚠️ Error patching typography fonts: {e}")
# --- END ADD -----------------------------------------------------------------


# --- ADD: Patch base.scss internal link highlight ---
def patch_internal_link_highlight(base_scss_path: Path):
    """Comment out background-color for .internal links in base.scss."""
    if not base_scss_path.exists():
        print(f"⚠️ base.scss not found at {base_scss_path}")
        return
    try:
        with open(base_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        pattern = re.compile(
            r'(&\.internal\s*\{[^}]*?)background-color:\s*var\(--highlight\);\s*',
            flags=re.DOTALL
        )

        replacement = r'\1/*    background-color: var(--highlight); */\n'

        new_content = pattern.sub(replacement, content)

        if new_content != content:
            result = toolchain_paths.write_file(str(base_scss_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch base.scss internal link highlight:", result.stderr.decode())
            else:
                print("✅ Patched base.scss to comment out internal link background-color")
        else:
            print("ℹ️ base.scss internal link background-color already commented out (no change).")
    except Exception as e:
        print(f"⚠️ Error patching base.scss: {e}")
# --- END ADD ---

# --- ADD: Append transclusion styles to base.scss ---
def append_transclusion_styles(base_scss_path: Path):
    """
    Appends styles for transcluded content to the bottom of base.scss, idempotently.
    """
    if not base_scss_path.exists():
        print(f"⚠️ base.scss not found at {base_scss_path}")
        return
    try:
        marker = "/* Additions for containerized Quartz for teachers styles */"
        block = (
            "\n\n"
            "/* Additions for containerized Quartz for teachers styles */\n"
            "a.transclude-src {\n"
            "  display: none;\n"
            "}\n\n"
            "blockquote.transclude {\n"
            "  padding-left: 0;\n"
            "  border-left: none;\n"
            "}\n\n"
            "#quartz-body > div.center > div.page-header > div > h1 {\n"
            "  font-size: 2rem;\n"
            "}\n"
        )

        with open(base_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            print("ℹ️ Transclusion styles already present in base.scss (no change).")
            return

        new_content = content + block
        result = toolchain_paths.write_file(str(base_scss_path), new_content.encode("utf-8"))
        if result.returncode != 0:
            print("❌ Failed to append transclusion styles to base.scss:", result.stderr.decode())
        else:
            print("✅ Appended transclusion styles to base.scss")
    except Exception as e:
        print(f"⚠️ Error appending transclusion styles: {e}")
# --- END ADD ---


# --- ADD: Stop diagram labels being hyphenated ---
def append_mermaid_styles(base_scss_path: Path):
    """
    Turns hyphenation off inside mermaid diagrams, idempotently.

    Quartz hyphenates body text, which reads well in a paragraph. Inside
    a mermaid diagram it is a bug: the label of a box is not prose, and
    breaking it mid-word puts "Ca-" and "reers" on separate lines of a
    flowchart node. WebKit does this and Chromium does not, which is why
    a site can look right in Chrome and wrong in the Plantoir preview.

    Carries its own marker rather than joining the transclusion block, so
    course folders built before this existed pick it up on their next
    build instead of being skipped.
    """
    if not base_scss_path.exists():
        print(f"⚠️ base.scss not found at {base_scss_path}")
        return
    try:
        marker = "/* Diagram labels are not prose: never hyphenate them */"
        block = (
            "\n\n"
            f"{marker}\n"
            ".mermaid,\n"
            ".mermaid * {\n"
            "  -webkit-hyphens: none;\n"
            "  hyphens: none;\n"
            "}\n"
        )

        with open(base_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            print("ℹ️ Mermaid label styles already present in base.scss (no change).")
            return

        with open(base_scss_path, "w", encoding="utf-8") as f:
            f.write(content + block)
        print("✅ Appended mermaid label styles to base.scss")
    except Exception as e:
        print(f"⚠️ Error appending mermaid label styles: {e}")
# --- END ADD ---


# --- ADD: Let the right sidebar's two panels share the column ---
def append_sidebar_sharing_styles(base_scss_path: Path):
    """
    Stop a long backlinks list from crowding out the table of contents.

    The right sidebar holds "Navigate this page" above "When did we do
    this?". A page linked from many others gave the backlinks list its
    full natural height first, squeezing the table of contents down to a
    line or two with a scrollbar — on the very pages where the contents
    are most useful.

    The rules below give each panel its own scrollbar and make them share
    the column: the table of contents takes only the height it needs, up
    to half, and the backlinks take whatever is left. So a short contents
    list keeps the backlinks tucked directly beneath it, and when both are
    long they land at roughly half each.

    The cap is skipped when the contents are the only panel, so a page
    nothing links to still uses the whole column. Specificity is kept
    below Quartz's own `.toc:has(button.toc-header.collapsed)` rule, so
    collapsing the contents still works.

    Carries its own marker so existing course folders pick it up.
    """
    if not base_scss_path.exists():
        print(f"⚠️ base.scss not found at {base_scss_path}")
        return
    try:
        marker = "/* The right sidebar's two panels share the column */"
        block = (
            "\n\n"
            f"{marker}\n"
            "/* Not shrinkable: the contents keep the height they need,\n"
            "   and the cap below is what stops them taking over. */\n"
            ".right.sidebar > .toc {\n"
            "  flex: 0 0 auto;\n"
            "  min-height: 0;\n"
            "  max-height: 100%;\n"
            "}\n\n"
            ".right.sidebar > .toc:not(:only-child) {\n"
            "  max-height: 50%;\n"
            "}\n\n"
            ".right.sidebar > *:not(.toc) {\n"
            "  flex: 1 1 auto;\n"
            "  min-height: 0;\n"
            "}\n\n"
            ".right.sidebar .toc-content,\n"
            ".right.sidebar .backlinks {\n"
            "  flex: 1 1 auto;\n"
            "  min-height: 0;\n"
            "  max-height: 100%;\n"
            "  overflow-y: auto;\n"
            "}\n\n"
            "/* The lists are the real scrollers: their parents are row\n"
            "   flex containers, so the overflow happens one level in. */\n"
            ".right.sidebar .toc-content > ul,\n"
            ".right.sidebar .backlinks > ul {\n"
            "  min-height: 0;\n"
            "  max-height: 100%;\n"
            "  overflow-y: auto;\n"
            "}\n"
        )

        with open(base_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            print("ℹ️ Sidebar sharing styles already present in base.scss (no change).")
            return

        with open(base_scss_path, "w", encoding="utf-8") as f:
            f.write(content + block)
        print("✅ Appended sidebar sharing styles to base.scss")
    except Exception as e:
        print(f"⚠️ Error appending sidebar sharing styles: {e}")
# --- END ADD ---

# --- ADD: Prevent page title wrapping and vertically center navbar elements ---
def append_page_title_styles(base_scss_path: Path):
    """
    Prevents the navbar course code and section number from wrapping onto
    a second line on mobile by dynamically scaling the page title font size
    down (up to 50% of its original 1.75rem size) and setting white-space: nowrap.
    Also vertically centers the course emoji, code, and section as well as the
    light/dark mode toggle button with the adjacent search field.

    Using clamp(0.875rem, 4.5vw, 1.75rem) keeps the title at full 1.75rem size
    on desktop and tablet (where viewport >= 800px), smoothly shrinks it on
    mobile screens, and ensures it never drops below 0.875rem (50% of original).
    """
    if not base_scss_path.exists():
        print(f"⚠️ base.scss not found at {base_scss_path}")
        return
    try:
        marker = "/* Page title dynamic sizing and no-wrap on mobile */"
        block = (
            "\n\n"
            f"{marker}\n"
            ".page-title {\n"
            "  font-size: clamp(0.875rem, 4.5vw, 1.75rem);\n"
            "  white-space: nowrap;\n"
            "  margin: 0;\n"
            "  align-self: flex-start;\n"
            "  display: inline-flex;\n"
            "  align-items: center;\n"
            "  line-height: 1;\n\n"
            "  @media all and ($mobile) {\n"
            "    align-self: center;\n"
            "  }\n"
            "}\n\n"
            ".page-title a {\n"
            "  display: inline-flex;\n"
            "  align-items: center;\n"
            "  max-width: 100%;\n"
            "  overflow: hidden;\n"
            "  text-overflow: ellipsis;\n"
            "  white-space: nowrap;\n"
            "  line-height: 1;\n"
            "}\n\n"
            ".darkmode {\n"
            "  height: 2rem;\n"
            "  display: inline-flex;\n"
            "  align-items: center;\n"
            "  justify-content: center;\n"
            "  vertical-align: middle;\n\n"
            "  & svg {\n"
            "    position: relative;\n"
            "    top: 0;\n"
            "  }\n"
            "}\n"
        )

        with open(base_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            pattern = re.compile(re.escape(marker) + r".*?(?:\.darkmode\s*\{.*?\n\}|\.page-title a\s*\{[^}]*\})", re.DOTALL)
            if pattern.search(content):
                new_block_body = block.split(f"{marker}\n")[1].rstrip()
                content = pattern.sub(f"{marker}\n{new_block_body}", content)
                with open(base_scss_path, "w", encoding="utf-8") as f:
                    f.write(content)
                print("✅ Updated navbar header styles in base.scss")
                return

        with open(base_scss_path, "w", encoding="utf-8") as f:
            f.write(content + block)
        print("✅ Appended navbar header styles to base.scss")
    except Exception as e:
        print(f"⚠️ Error appending navbar header styles: {e}")
# --- END ADD ---

# --- ADD: Patch ContentMeta.tsx date format ---
def patch_date_format(date_tsx_file_path: Path):
    """Update formatDate in Date.tsx to show full weekday, month, and day."""
    if not date_tsx_file_path.exists():
        print(f"⚠️ Date.tsx not found at {date_tsx_file_path}")
        return
    try:
        with open(date_tsx_file_path, "r", encoding="utf-8") as f:
            content = f.read()

        pattern = re.compile(
            r'export function formatDate\(d: Date, locale: ValidLocale = "en-US"\): string \{\s*return d\.toLocaleDateString\(locale, \{\s*year: "numeric",\s*month: "short",\s*day: "2-digit",\s*\}\s*\)\s*\}',
            flags=re.DOTALL
        )

        replacement = (
            'export function formatDate(d: Date, locale: ValidLocale = "en-US"): string {\n'
            '  return d.toLocaleDateString(locale, {\n'
            '    weekday: "long",\n'
            '    year: "numeric",\n'
            '    month: "long",\n'
            '    day: "numeric",\n'
            '  })\n'
            '}\n'
        )

        new_content = pattern.sub(replacement, content)

        if new_content != content:
            result = toolchain_paths.write_file(str(date_tsx_file_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch Date.tsx date format:", result.stderr.decode())
            else:
                print("✅ Patched Date.tsx to show full weekday/month/day date format")
        else:
            print("ℹ️ Date.tsx date format already matches desired settings.")
    except Exception as e:
        print(f"⚠️ Error patching Date.tsx: {e}")
# --- END ADD ---

# --- ADD: Patch listPage.scss meta width ---
def patch_list_page_meta_width(list_page_scss_path: Path):
    """Add width: 240px; to .meta in listPage.scss."""
    if not list_page_scss_path.exists():
        print(f"⚠️ listPage.scss not found at {list_page_scss_path}")
        return
    try:
        with open(list_page_scss_path, "r", encoding="utf-8") as f:
            content = f.read()

        pattern = re.compile(
            r'(&\s*\.meta\s*\{\s*margin:\s*0\s*1em\s*0\s*0;\s*opacity:\s*0\.6;\s*\})',
            flags=re.DOTALL
        )

        replacement = (
            "& .meta {\n"
            "      margin: 0 1em 0 0;\n"
            "      opacity: 0.6;\n"
            "      width: 240px;\n"
            "    }"
        )

        new_content = pattern.sub(replacement, content)

        if new_content != content:
            result = toolchain_paths.write_file(str(list_page_scss_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch listPage.scss .meta width:", result.stderr.decode())
            else:
                print("✅ Patched listPage.scss to set .meta width to 240px")
        else:
            print("ℹ️ listPage.scss .meta already has desired width.")
    except Exception as e:
        print(f"⚠️ Error patching listPage.scss: {e}")
# --- END ADD ---

def adjust_created_modified_priority(config_path: Path):
    """Remove 'git' from Plugin.CreatedModifiedDate priority array."""
    if not config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {config_path}")
        return

    try:
        with open(config_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Replace only inside Plugin.CreatedModifiedDate block
        new_content = re.sub(
            r'Plugin\.CreatedModifiedDate\(\{\s*priority:\s*\["git",\s*"frontmatter",\s*"filesystem"\]\s*,?\s*\}\)',
            'Plugin.CreatedModifiedDate({\n        priority: ["frontmatter", "filesystem"],\n      })',
            content
        )

        if new_content != content:
            result = toolchain_paths.write_file(str(config_path), new_content.encode())
            if result.returncode != 0:
                print("❌ Failed to update CreatedModifiedDate priority:", result.stderr.decode())
            else:
                print("✅ Updated CreatedModifiedDate priority to exclude 'git'")
        else:
            print("ℹ️ No matching CreatedModifiedDate priority array found — no changes made.")

    except Exception as e:
        print(f"❌ Error adjusting CreatedModifiedDate priority: {e}")

# --- ADD: Ensure configuration.defaultDateType === "created" -----------------
def patch_default_date_type(quartz_config_path: Path):
    """
    Ensure quartz.config.ts has configuration.defaultDateType set to "created".
    Tries to update if present; otherwise injects into the configuration block.
    Idempotent.
    """
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return

    try:
        txt = quartz_config_path.read_text(encoding="utf-8")

        # Find 'configuration: {' and match its balanced braces
        m = re.search(r'(configuration\s*:\s*\{)', txt)
        if not m:
            # No configuration block — inject one after 'theme' block or near top-level
            inject_block = 'configuration: {\n      defaultDateType: "created",\n    },'
            # Try to insert after theme: { ... }
            theme_m = re.search(r'(theme\s*:\s*\{)', txt)
            if not theme_m:
                # Insert at the start of the exported object (after first '{')
                first_brace = txt.find('{')
                if first_brace != -1:
                    new_txt = txt[:first_brace+1] + "\n  " + inject_block + "\n" + txt[first_brace+1:]
                else:
                    new_txt = txt + "\n" + inject_block + "\n"
            else:
                # Find end of theme block by counting braces
                brace_open = txt.find('{', theme_m.end()-1)
                if brace_open == -1:
                    new_txt = txt
                else:
                    depth = 1
                    i = brace_open + 1
                    n = len(txt)
                    while i < n and depth > 0:
                        ch = txt[i]
                        if ch == '{':
                            depth += 1
                        elif ch == '}':
                            depth -= 1
                        i += 1
                    end = i  # position after closing brace
                    new_txt = txt[:end] + ",\n    " + inject_block + "\n" + txt[end:]
            if new_txt != txt:
                result = toolchain_paths.write_file(str(quartz_config_path), new_txt.encode("utf-8"))
                if result.returncode != 0:
                    print("❌ Failed to inject configuration.defaultDateType:", result.stderr.decode())
                else:
                    print('✅ Inserted configuration.defaultDateType = "created"')
            else:
                print("ℹ️ Could not locate an insertion point for configuration block (no change).")
            return

        # We have a configuration block — find its closing brace
        brace_open = txt.find('{', m.end()-1)
        if brace_open == -1:
            print("ℹ️ Malformed configuration block (no change).")
            return
        depth = 1
        i = brace_open + 1
        n = len(txt)
        while i < n and depth > 0:
            ch = txt[i]
            if ch == '{':
                depth += 1
            elif ch == '}':
                depth -= 1
            i += 1
        brace_close = i - 1  # index of matching '}'

        inner = txt[brace_open+1:brace_close]

        # If defaultDateType exists, replace its value; else insert it at the top
        if re.search(r'\bdefaultDateType\s*:', inner):
            inner2 = re.sub(r'(defaultDateType\s*:\s*)"(.*?)"', r'\1"created"', inner, count=1)
        else:
            # Determine indentation
            line_start = txt.rfind('\n', 0, m.start()) + 1
            base_indent = re.match(r'[ \t]*', txt[line_start:m.start()]).group(0)
            inner_indent = base_indent + "  "
            if inner.strip():
                inner2 = "\n" + inner_indent + 'defaultDateType: "created",' + "\n" + inner.lstrip()
            else:
                inner2 = "\n" + inner_indent + 'defaultDateType: "created"' + "\n" + base_indent

        new_txt = txt[:brace_open+1] + inner2 + txt[brace_close:]
        if new_txt != txt:
            result = toolchain_paths.write_file(str(quartz_config_path), new_txt.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch configuration.defaultDateType:", result.stderr.decode())
            else:
                print('✅ Ensured configuration.defaultDateType = "created"')
        else:
            print("ℹ️ configuration.defaultDateType already set (no change).")

    except Exception as e:
        print(f"⚠️ Error ensuring configuration.defaultDateType: {e}")
# --- END ADD -----------------------------------------------------------------

# --- ADD: Resolve per-section emoji from course_config.json ------------------
def resolve_section_emoji(config: dict, section_number: int) -> str:
    """
    Returns the emoji to use for the page title, preferring the per-section choice.
    Falls back to a legacy course-level default only if present; otherwise '📚'.
    """
    try:
        emojis = config.get("emojis", {})
        if isinstance(emojis, dict):
            sec_map = emojis.get("sections") or {}
            # Each label is cleaned by the course name's rule before it is
            # used (#822, shared-rules.json -> courseNameCharacters): it goes
            # into quartz.config.ts's pageTitle line, where a line feed
            # breaks the line.
            sec_emo = sec_map.get(f"section{section_number}")
            if isinstance(sec_emo, str) and course_names.cleaned(sec_emo).strip():
                return course_names.cleaned(sec_emo).strip()
            # Back-compat: if older configs stored a course-level "default", use it as a fallback
            legacy_default = emojis.get("default")
            if isinstance(legacy_default, str) and course_names.cleaned(legacy_default).strip():
                return course_names.cleaned(legacy_default).strip()
    except Exception:
        pass
    return "📚"
# --- END ADD -----------------------------------------------------------------

# --- ADD: Resolve per-section 'show section marker' flag ---------------------

# --- ADD: Resolve header label (course code vs custom short name for clubs) ---
def displayed_course_code(config: dict, folder_name: str) -> str:
    """
    The code a TEACHER reads, for anything the built site shows them.

    The folder name for every ordinary course — the two agree, and the app's
    renamer moves them together — and the settings' own `course_code` for a
    course kept for reference, whose folder carries a school-year suffix on
    purpose so two ICS4Us can sit side by side.

    **Never for a PATH.** Every folder, every build id and every output
    directory stays on the launcher's argument; this is for titles and labels
    only. Falls back to the folder when the settings say nothing, because a
    title naming nothing at all is worse than one naming a folder.
    """
    recorded = str(config.get("course_code") or "").strip()
    if not recorded:
        return folder_name
    if not bool(config.get("kept_for_reference") is True):
        # An ordinary course: the two agree, and if they ever did not, the
        # folder is what everything else in this build is using.
        return folder_name
    return recorded


def resolve_header_label(config: dict, course_code: str) -> str:
    """Return the label that appears beside the emoji in the page title.

    A course code is ALWAYS shown in uppercase, whatever shape it has.

    This used to title-case a code with no digit in its fourth character —
    "CODING" became "Coding" — on the theory that a club's name reads better
    that way. It does not: a code is a code, the teacher typed it in capitals,
    and seeing it changed on their own site reads as a bug. It got worse once
    codes could carry a space, where the same rule turned "AP CALC" into
    "Ap Calc". A teacher who wants prose in that spot has "custom_short_name",
    which is their own text and is used as typed.
    """
    # A code with a grade in it is always shown, unless the course is recorded
    # as a club: a club shows its label whatever its code (ruling 237.4,
    # contracts/shared-rules.json -> clubShortLabel.onTheWebsite). The record
    # alone is asked, since MFR--10, in no list here, is shaped as ROBOT12 is.
    recorded_as_a_club = class_pages.scheme_from_config(config) == class_pages.NUMBERED_SCHEME
    if get_grade_label(course_code) and not recorded_as_a_club:
        return course_code.upper()
    # The teacher's own short name if
    # they set one, and otherwise the code itself — in capitals. Cleaned by
    # the course name's rule first (#822): it is written into the pageTitle
    # line of quartz.config.ts, where a line feed breaks the line.
    custom = course_names.cleaned(str(config.get("custom_short_name") or "")).strip()
    if custom:
        return custom
    return course_code.upper()
def resolve_show_section_marker(config: dict, section_number: int) -> bool:
    """
    Return whether 'S{section}' should appear in the page title.
    Supports several shapes in course_config.json:

      {
        "show_section_marker": {
          "sections": { "section3": false, "section4": true },
          "default": true
        }
      }

    Also accepts:
      - {"show_section_marker": {"section3": false}}
      - {"show_section_marker": true/false}
      - Legacy/alt keys: show_section_in_title, showSectionMarkerInTitle, showSectionMarker

    Default when absent: True.
    """
    sec_key = f"section{section_number}"
    candidates = [
        "show_section_marker",
        "show_section_in_title",
        "showSectionMarkerInTitle",
        "showSectionMarker",
    ]

    for key in candidates:
        val = config.get(key)
        if isinstance(val, dict):
            # Prefer nested "sections" map
            sec_map = val.get("sections")
            if isinstance(sec_map, dict) and sec_key in sec_map:
                return bool(sec_map[sec_key])
            # Or direct section key at top-level
            if sec_key in val:
                return bool(val[sec_key])
            # Or a course-level default
            if "default" in val:
                return bool(val["default"])
        elif isinstance(val, bool):
            return val

    return True
# --- END ADD -----------------------------------------------------------------

# --- ADD: Remove section marker from a full course title ---------------------

def set_landing_title(index_md_path: Path, cfg, section_number, show_marker):
    """Writes the computed title into the MERGED copy of the section's
    landing page. The teacher's source index.md is never touched."""
    if not index_md_path.exists():
        return
    try:
        post = frontmatter.load(index_md_path)
        post["title"] = computed_landing_title(cfg, section_number, show_marker)
        with open(index_md_path, "w", encoding="utf-8") as f:
            f.write(frontmatter.dumps(post))
        print(f"📝 Landing page title: '{post['title']}'")
    except Exception as e:
        print(f"⚠️ Could not set the landing page title: {e}")
# --- END ADD -----------------------------------------------------------------


# --- NEW: Read/validate timetable section numbers ---------------------------
def get_allowed_section_numbers(config: dict) -> list[int]:
    """
    Returns the list of timetable section numbers for this course.
    Falls back to [1..num_sections] if 'section_numbers' is not present.
    """
    try:
        seq = config.get("section_numbers")
        if isinstance(seq, list) and seq:
            # Ensure ints and sorted
            return sorted([int(x) for x in seq])
        n = int(config.get("num_sections", 1))
        return list(range(1, n + 1))
    except Exception:
        return [1]

def validate_requested_section(allowed: list[int], requested: int) -> bool:
    if requested in allowed:
        return True
    print("❌ The requested section is not part of this course's timetable sections.")
    print(f"   Allowed sections for this course: {allowed}")
    print("   Tip: Re-run with e.g. '--section 3' to build Section 3 if that's assigned to you.")
    return False
# ---------------------------------------------------------------------------

def update_page_title(config_path: Path, header_label: str, section_number: int, emoji: str, show_section_marker: bool = True):
    if not config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {config_path}")
        return

    with open(config_path, "r", encoding="utf-8") as f:
        lines = f.readlines()

    new_lines = []
    updated = False
    # --- MODIFIED: use resolved emoji & optional section marker ---
    safe_emoji = (emoji or "📚").strip()
    if show_section_marker:
        new_title = f'{safe_emoji} {header_label} S{section_number}'
    else:
        new_title = f'{safe_emoji} {header_label}'

    for line in lines:
        if "pageTitle:" in line:
            new_lines.append(f'  pageTitle: {typescript_string(new_title)},\n')
            updated = True
        else:
            new_lines.append(line)

    if updated:
        content = ''.join(new_lines)
        result = toolchain_paths.write_file(str(config_path), content.encode())
        if result.returncode != 0:
            print("⚠️ Error updating pageTitle in quartz.config.ts:", result.stderr.decode())
        else:
            print(f"✅ Updated pageTitle to '{new_title}' in quartz.config.ts")
    else:
        print("⚠️ Could not find pageTitle in quartz.config.ts to update")

def toggle_custom_og_images(config_path: str, enable: bool):
    with open(config_path, 'r') as file:
        lines = file.readlines()

    modified_lines = []
    changed = False

    for line in lines:
        stripped = line.strip()
        if re.search(r'Plugin\.CustomOgImages\(\)', stripped):
            if enable and stripped.startswith("//"):
                line = line.replace("//", "", 1)
                changed = True
            elif not enable and not stripped.startswith("//"):
                line = "//" + line
                changed = True
        modified_lines.append(line)

    if changed:
        content = ''.join(modified_lines)
        result = toolchain_paths.write_file(config_path, content.encode())
        if result.returncode != 0:
            print("⚠️ Error updating quartz.config.ts:", result.stderr.decode())
        else:
            print("✅ Updated quartz.config.ts to", "enable" if enable else "disable", "social media previews")
    else:
        print("No changes needed to quartz.config.ts")


def stop_preview_serving(output_dir: Path) -> int:
    """
    Stop the preview serving THIS section, and nothing else.

    Killing by port is wrong for a build that was given no port — see the
    caller. Killing by the section's own build directory is exact: the
    launcher runs the Quartz CLI by absolute path, so the directory is on the
    serve process's command line.

    Stopping the node server is enough. Its Python parent waits on it with
    `check=True`, so the parent exits when it dies, and the parent's sync
    watcher — a daemon thread, and the actual cause of the race this closes —
    goes with it.

    **The rule itself is not here.** It lives once, in `stop_preview.py`,
    because this used to be the third of three implementations of one
    question and they had already drifted — see `contracts/shared-rules.json`
    -> `stopPreview` for what each of the three could and could not see. What
    stays here is the CALLER's half: which question to ask (`servingOnly`,
    never `everything` — a build for publishing must not stop a build), what
    to say about it, and the fact that a build never stops itself.

    This works natively on Windows too, as of 2026-09-05. It did not before:
    the snapshot came only from `/proc`, so on that platform the list was
    empty and this returned without stopping anything, while the preview's
    own sync watcher — which DOES run natively there — went on mirroring the
    serve build over the top of this one about once a second. The publish
    completed, reported success, and put the PREVIEW online, live-reload
    client and all. `stop_preview.read_snapshot()` now asks the platform for
    its own process list, so the rule reaches every caller on both platforms;
    see documentation/03-launcher-scripts.md.
    """
    snapshot = stop_preview.read_snapshot()
    if not snapshot:
        return 0
    pids = stop_preview.pids_to_stop(
        snapshot,
        stop_preview.expand_directories([str(output_dir)]),
        mode=stop_preview.MODE_SERVING_ONLY,
        # Belt and braces. `servingOnly` already refuses to recognise a build
        # driver, and this process IS a build driver for this very section.
        exclude=(os.getpid(),),
    )
    # `stop_preview.stop_one` rather than `os.kill` directly: `signal.SIGKILL`
    # does not exist on Windows at all, and a pid that has already gone raises
    # a plain `OSError` there rather than `ProcessLookupError` — so the POSIX
    # spelling would have crashed a publish with a traceback the first time a
    # preview exited between the snapshot and the kill.
    #
    # SIGKILL where there IS one, though, and that is not a detail: the
    # contract says `servingOnly` insists at once rather than asking first,
    # because a second spent waiting politely is a second in which the
    # preview's mirror can overwrite this build — which is the entire failure
    # being prevented. Windows ignores the signal (there is nothing to ask
    # with) and ends it outright either way.
    insist = getattr(signal, "SIGKILL", signal.SIGTERM)
    stopped = 0
    for pid in pids:
        if stop_preview.stop_one(pid, insist):
            stopped += 1
            print(f"🛑 Stopped the preview that was still serving this section "
                  f"(PID {pid}), so it cannot overwrite this build.")
        else:
            print(f"⚠️ Could not stop the preview process {pid}; it may have "
                  f"already finished.")
    return stopped


# --- Two previews, one address (#835) ---------------------------------------
# A working folder's previews share its website builder's four addresses
# (8081-8084 inside it), and the program that starts a preview chooses which
# one. Each copy of Plantoir, and each assistant's server, chooses on its own,
# so two of them could hand two previews the same address, and the second's
# kill_existing_quartz then stopped the first: 3 of 3 measured, 2026-11-13.
# So a serving run CLAIMS its address for its whole life, under one lock for
# the builder, and a run whose address another live preview has claimed
# stops in words before it builds, rather than stopping that preview. A
# claim is a small file in the builder's temporary folder naming the
# claiming build's process, WHEN that process started, and its course and
# section. It is released when that build ends (normally, on Cancel's SIGINT,
# or on Stop's SIGTERM or a SIGHUP, which are turned into an ordinary exit).
#
# A claim counts only when it PROVES its holder is still that run: the
# process id is alive AND started at the moment the claim recorded. The id
# alone proves nothing: the builder's /tmp outlives a restart, and after one
# the builder hands out the same ids again (pid 19 three times of three, the
# #835 implementation review), so a claim left by a killed preview named a
# process that was now some other program's, and a preview was refused for
# one that did not exist. A claim that proves nothing is taken over, and
# preview.sh writes that on the trail before the build.
# contracts/shared-rules.json -> twoPreviewsOneAddress; tested by
# scripts/test_two_previews_one_address.py.
PREVIEW_ADDRESS_TAKEN_EXIT = 75


def _the_preview_claims_folder() -> Path:
    return Path(os.environ.get("PLANTOIR_PREVIEW_CLAIMS_DIR") or tempfile.gettempdir())


def _when_a_process_started(pid: int) -> str:
    """Something that is the same for one process for its whole life and
    different for any later process given the same id: the kernel's boot id
    and the process's start time (field 22 of /proc/<pid>/stat) inside the
    builder; `ps -o lstart=` where there is no /proc (a Mac, under the tests).
    "" when it cannot be read, which proves nothing."""
    if pid <= 0:
        return ""
    stat = Path(f"/proc/{pid}/stat")
    if Path("/proc/self/stat").exists():
        try:
            fields = stat.read_text(encoding="utf-8", errors="replace").rsplit(")", 1)[1].split()
            started = fields[19]
        except (OSError, IndexError):
            return ""
        try:
            boot = Path("/proc/sys/kernel/random/boot_id").read_text(encoding="utf-8").strip()
        except OSError:
            boot = ""
        return f"proc:{boot}:{started}"
    try:
        said = subprocess.run(["ps", "-o", "lstart=", "-p", str(pid)], capture_output=True,
                              text=True, timeout=10).stdout.strip()
    except (OSError, subprocess.SubprocessError):
        return ""
    return f"ps:{said}" if said else ""


def _the_claim_proves_its_holder(held: dict) -> bool:
    """True only when the claim's process is alive AND is the one that wrote
    the claim (it started when the claim says it did)."""
    pid = held.get("pid") if isinstance(held.get("pid"), int) else 0
    started = held.get("started") if isinstance(held.get("started"), str) else ""
    if pid <= 0 or started == "":
        return False
    return _when_a_process_started(pid) == started


def _the_claim_on(port: int) -> Path:
    return _the_preview_claims_folder() / f"plantoir-preview-address-{int(port)}.claim"


def _read_the_claim(claim: Path):
    try:
        held = json.loads(claim.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    return held if isinstance(held, dict) else None


def a_claim_that_proves_nothing(port: int, course_code: str, section_number: int) -> str | None:
    """'<course> section <n>' when `port` carries another preview's claim
    that does not prove its holder (so this run will take it over), else
    None. preview.sh asks this before the build, for its trail line; the
    take-over itself is claim_the_preview_address's."""
    held = _read_the_claim(_the_claim_on(port))
    if held is None:
        return None
    if held.get("course") == course_code and held.get("section") == int(section_number):
        return None
    if _the_claim_proves_its_holder(held):
        return None
    return f"{held.get('course')} section {held.get('section')}"


def _end_normally_when_stopped():
    """SIGTERM (what a stop sends first) and SIGHUP (a closed terminal)
    become an ordinary exit, so the claim is given back by atexit. SIGINT
    already is one (KeyboardInterrupt)."""
    def _stopped(number, frame):
        raise SystemExit(128 + number)
    for name in ("SIGTERM", "SIGHUP"):
        number = getattr(signal, name, None)
        if number is None:
            continue
        try:
            if signal.getsignal(number) in (signal.SIG_DFL, None):
                signal.signal(number, _stopped)
        except (OSError, ValueError):
            pass


def claim_the_preview_address(port: int, course_code: str, section_number: int) -> str | None:
    """Claims `port` for this serving run. Returns None when it is ours now,
    or "<course> section <n>" naming the live preview that holds it."""
    try:
        import fcntl
    except ImportError:
        return None
    import atexit
    folder = _the_preview_claims_folder()
    mine = {"pid": os.getpid(), "started": _when_a_process_started(os.getpid()),
            "course": course_code, "section": int(section_number)}
    claim = _the_claim_on(port)
    with open(folder / "plantoir-preview-addresses.lock", "a") as lock:
        fcntl.flock(lock.fileno(), fcntl.LOCK_EX)
        held = _read_the_claim(claim)
        if held is not None:
            same = held.get("course") == course_code and held.get("section") == int(section_number)
            if not same and held.get("pid") != os.getpid() and _the_claim_proves_its_holder(held):
                return f"{held.get('course')} section {held.get('section')}"
        writing = _a_private_temporary_beside(claim, ".plantoir-preview-address.")
        writing.write_text(json.dumps(mine), encoding="utf-8")
        os.replace(writing, claim)

    def _give_the_address_back():
        try:
            with open(folder / "plantoir-preview-addresses.lock", "a") as lock:
                fcntl.flock(lock.fileno(), fcntl.LOCK_EX)
                now = _read_the_claim(claim)
                if now is not None and now.get("pid") == os.getpid() and now.get("started") == mine["started"]:
                    claim.unlink()
        except OSError:
            pass

    atexit.register(_give_the_address_back)
    _end_normally_when_stopped()
    return None


def refuse_when_the_preview_address_is_another_previews(port: int, course_code: str, section_number: int):
    holder = claim_the_preview_address(port, course_code, section_number)
    if holder is None:
        return
    print(f"❌ {course_code} section {section_number} cannot be previewed right now: a preview of "
          f"{holder} started somewhere else on this computer is using the same address, and starting "
          f"this one would stop it.")
    print("   Stop that preview, then try again. Nothing was changed.")
    sys.exit(PREVIEW_ADDRESS_TAKEN_EXIT)


def kill_existing_quartz(port: int = 8081):
    # Only OUR port: several previews can run at once, one per port, and
    # starting one must never take down another window's preview.
    #
    # Signal the process directly rather than shelling out to `kill`:
    # `kill` is a shell builtin, and the /bin/kill binary (procps) is not
    # installed in this image, so subprocess could not find it.
    try:
        output = subprocess.check_output(["lsof", "-ti", f":{port}"])
    except (subprocess.CalledProcessError, FileNotFoundError):
        return
    pids = output.decode().strip().split("\n")
    for pid in pids:
        if not pid:
            continue
        try:
            os.kill(int(pid), signal.SIGKILL)
            print(f"🛑 Killed existing process on port {port} (PID: {pid})")
        except (ValueError, ProcessLookupError, PermissionError) as e:
            print(f"⚠️ Could not stop process {pid} on port {port}: {e}")


# --- HARDENING TWEAK #1: Future-proof omit replacement (update all matches) --
def update_quartz_layout(quartz_layout_path: Path, hidden_components: list):
    if not quartz_layout_path.exists():
        print(f"⚠️ quartz.layout.ts not found at {quartz_layout_path}")
        return

    # The STORED names, `.md` kept (issue #265). Version 1 of the filter
    # matched a file on its page title, so this used to strip `.md` to let the
    # file name stand in for the title — which failed for every page whose
    # title was not its file name. Version 2 (`setup_course.EXPLORER_BLOCK`)
    # matches the file's own path, `.md` included. Each name is written as a
    # JSON string, which is also a valid TypeScript string: a name holding a
    # quote or a backslash used to break the layout file.
    content = Path(quartz_layout_path).read_text(encoding="utf-8")
    formatted = ", ".join(json.dumps(str(n), ensure_ascii=False) for n in hidden_components)
    replacement_line = f"const omit = new Set([{formatted}])"

    # Match both:
    #   const omit = new Set([...])
    #   const omit = new Set<string>([ ... ])
    # and keep the CQ4T-OMIT-ANCHOR line if it's directly above.
    pattern_omit = re.compile(
        r'(?P<anchor>^[ \t]*//[ \t]*CQ4T-OMIT-ANCHOR:.*?\n)?'  # optional anchor line
        r'[ \t]*const[ \t]+omit[ \t]*=[ \t]*new[ \t]+Set'     # const omit = new Set
        r'(?:<[^>]*>)?'                                       # optional generic, e.g., <string>
        r'[ \t]*\([ \t]*\[[\s\S]*?\][ \t]*\)[ \t]*;?',        # ([ ... ])
        flags=re.DOTALL | re.MULTILINE,
    )

    def _repl(m: re.Match) -> str:
        anchor = m.group('anchor') or ''
        return f"{anchor}{replacement_line}"

    new_content, replaced_count = pattern_omit.subn(_repl, content, count=0)  # replace ALL

    if replaced_count == 0:
        # If not found, insert right after the imports block (or at top)
        m = re.search(r'^(?:import .*?;\s*)+', content, flags=re.MULTILINE | re.DOTALL)
        insert_at = m.end() if m else 0
        new_content = (
            content[:insert_at]
            + ("" if insert_at == 0 else "\n")
            + replacement_line
            + "\n"
            + content[insert_at:]
        )

    result = toolchain_paths.write_file(str(quartz_layout_path), new_content.encode("utf-8"))
    if result.returncode != 0:
        print("❌ Failed to write omit list to quartz.layout.ts:", result.stderr.decode())
    else:
        plural = "entries" if replaced_count != 1 else "entry"
        print(f"✅ Updated quartz.layout.ts omit set ({replaced_count} {plural} replaced or inserted).")
# -----------------------------------------------------------------------------

def inject_custom_footer_components(quartz_layout_path: Path, footer_component_path: Path, footer_html: str):
    if quartz_layout_path.exists():
        with open(quartz_layout_path, "r", encoding="utf-8") as f:
            layout_content = f.read()

        modified_layout = re.sub(
            r'footer:\s*Component\.Footer\(\{[\s\S]*?\}\)',
            'footer: Component.Footer()',
            layout_content
        )

        result = toolchain_paths.write_file(str(quartz_layout_path), modified_layout.encode())
        if result.returncode != 0:
            print("❌ Failed to update quartz.layout.ts:", result.stderr.decode())
        else:
            print("✅ Updated quartz.layout.ts to use Component.Footer()")
    else:
        print(f"⚠️ quartz.layout.ts not found at: {quartz_layout_path}")

    if footer_component_path.exists():
        with open(footer_component_path, "r", encoding="utf-8") as f:
            footer_code = f.read()

        # A plain string literal (#871). This used to be a template literal
        # that escaped only a backtick, so a `${` in the footer ran as code
        # and a backslash was read as an escape; and the text went through
        # re.sub as a TEMPLATE, which turned `\1` into the old footer. A
        # `</` is written `<\/` (the same text in a JavaScript string), so
        # the footer never closes the `<footer>` this pattern looks for on
        # the next build.
        html_literal = typescript_string(footer_html).replace("</", "<\\/")

        replacement = f"""<footer class={{displayClass ?? ""}}>
                <div dangerouslySetInnerHTML={{{{ __html: {html_literal} }}}} />
              </footer>"""

        modified_code = re.sub(
            r'<footer class=\{.*?\}>(.*?)</footer>',
            lambda match: replacement,
            footer_code,
            flags=re.DOTALL
        )

        result = toolchain_paths.write_file(str(footer_component_path), modified_code.encode())
        if result.returncode != 0:
            print("❌ Failed to update Footer.tsx:", result.stderr.decode())
        else:
            print("✅ Injected custom HTML into Footer.tsx")
    else:
        print(f"⚠️ Footer.tsx not found at {footer_component_path}")


COLOUR_JSON_CANDIDATES = [
    Path("support/colour_schemes.json"),
    toolchain_paths.SUPPORT_DIR / "colour_schemes.json",
    Path(__file__).resolve().parent.parent / "support" / "colour_schemes.json",
    Path(__file__).resolve().parent / "support" / "colour_schemes.json",
]

def load_colour_schemes():
    """The schemes as a site wears them: a colour too faint for links and
    folder names is made readable here (#1195, scheme_colours.py), so every
    reader in the build gets the same one."""
    for p in COLOUR_JSON_CANDIDATES:
        if p.exists():
            try:
                with open(p, "r", encoding="utf-8") as f:
                    data = json.load(f)
                if isinstance(data, dict) and "schemes" in data:
                    data = data["schemes"]
                return scheme_colours.readable_schemes(data)
            except Exception as e:
                print(f"⚠️ Failed to load colour_schemes.json from {p}: {e}")
    print("⚠️ colour_schemes.json not found — using existing Quartz colors.")
    return []

def find_scheme_by_id(schemes, scheme_id):
    for s in schemes:
        if s.get("id") == scheme_id:
            return s
    return None

def format_colors_block(colors: dict) -> str:
    def dict_to_ts(d, indent="          "):
        order = ["light", "lightgray", "gray", "darkgray", "dark", "secondary", "tertiary", "highlight", "textHighlight"]
        lines = []
        for k in order:
            if k in d:
                v = d[k]
                if isinstance(v, str):
                    lines.append(f'{indent}{k}: {typescript_string(v)},')
        return "\n".join(lines)

    lm = colors.get("lightMode", {})
    dm = colors.get("darkMode", {})

    return (
        "      colors: {\n"
        "        lightMode: {\n"
        f"{dict_to_ts(lm)}\n"
        "        },\n"
        "        darkMode: {\n"
        f"{dict_to_ts(dm)}\n"
        "        },\n"
        "      },"
    )

def _replace_colors_block_ts(content: str, new_colors_block: str) -> str:
    m = re.search(r'colors\s*:\s*\{', content)
    if not m:
        return content

    start = m.start()
    brace_open = content.find('{', m.end() - 1)
    if brace_open == -1:
        return content

    depth = 1
    i = brace_open + 1
    n = len(content)
    while i < n and depth > 0:
        ch = content[i]
        if ch == '{':
            depth += 1
        elif ch == '}':
            depth -= 1
        i += 1

    if depth != 0:
        return content

    brace_close = i - 1
    end = brace_close + 1
    if end < n and content[end] == ',':
        end += 1

    return content[:start] + new_colors_block + content[end:]

def apply_color_scheme_to_quartz_config(quartz_config_path: Path, scheme_colors: dict):
    if not quartz_config_path.exists():
        print(f"⚠️ quartz.config.ts not found at {quartz_config_path}")
        return

    with open(quartz_config_path, "r", encoding="utf-8") as f:
        content = f.read()

    new_colors_block = format_colors_block(scheme_colors)

    updated = _replace_colors_block_ts(content, new_colors_block)
    if updated == content:
        updated = re.sub(
            r'(theme:\s*\{\s*[\s\S]*?typography:\s*\{[\s\S]*?\},\s*)',
            # A function, not a template (#871): the block's backslashes are text.
            lambda match: match.group(1) + "\n" + new_colors_block + "\n",
            content,
            count=1
        )

    result = toolchain_paths.write_file(str(quartz_config_path), updated.encode())
    if result.returncode != 0:
        print("⚠️ Error writing colors to quartz.config.ts:", result.stderr.decode())
    else:
        print("✅ Applied selected colour scheme to quartz.config.ts")


BACKLINKS_TS_CANDIDATES = [
    Path("support/Backlinks.tsx"),
    toolchain_paths.SUPPORT_DIR / "Backlinks.tsx",
    Path(__file__).resolve().parent.parent / "support" / "Backlinks.tsx",
    Path(__file__).resolve().parent / "support" / "Backlinks.tsx",
]

def install_patched_backlinks(output_dir: Path):
    """
    Copy a patched Backlinks.tsx into the build, but avoid touching the
    filesystem if it's already identical (reduces churn).
    """
    target = output_dir / "quartz" / "components" / "Backlinks.tsx"
    src = None
    for p in BACKLINKS_TS_CANDIDATES:
        if p.exists():
            src = p
            break

    if src is None:
        print("ℹ️ Patched Backlinks.tsx not found — leaving Quartz default.")
        return

    try:
        target.parent.mkdir(parents=True, exist_ok=True)

        # Only copy if different or missing
        try:
            src_bytes = Path(src).read_bytes()
        except Exception:
            src_bytes = b""
        try:
            dst_bytes = Path(target).read_bytes() if target.exists() else b""
        except Exception:
            dst_bytes = b""

        if target.exists() and src_bytes == dst_bytes:
            try:
                rel = target.relative_to(output_dir)
            except Exception:
                rel = target
            print(f"✔️  Backlinks.tsx already up to date → {rel}")
            return

        shutil.copy2(src, target)
        try:
            rel = target.relative_to(output_dir)
        except Exception:
            rel = target
        print(f"✅ Installed patched Backlinks.tsx → {rel}")
    except Exception as e:
        print(f"❌ Failed to install patched Backlinks.tsx: {e}")


# ---- Plantoir's own additions to Quartz (#454; #455 adds to the same tree) ---
#
# NEW files, as opposed to patched ones, live in support/quartz/ at the path
# they take inside a section's Quartz copy, and are copied in on EVERY build
# (the ALWAYS section), so a section built before they existed picks them up on
# its next build - a file added to the scaffold would reach new sections only.
# support/ already reaches the image (COPY support/) and the Windows runtime
# (PLANTOIR_SUPPORT_DIR), so neither needs a line per file, and no row is added
# to toolchain.json's patches: nothing of Quartz's is replaced.
#
# Read ONLY from SUPPORT_DIR, never from the working directory the way the
# Backlinks copier tries first, so verify.sh's check_baked lines prove what the
# IMAGE carries rather than comparing the working tree with itself.
#
# A file later REMOVED from support/quartz stays in every section that has it
# (this only adds and overwrites). Nothing imports a file nobody wires in, so it
# is inert; a removal that matters must also be taken out here by name.
QUARTZ_ADDITIONS_MARKER = "PLANTOIR-ADDITIONS"


def install_quartz_additions(output_dir: Path) -> int:
    """Copy support/quartz/** into the section's quartz/, where the bytes differ."""
    source = toolchain_paths.SUPPORT_DIR / "quartz"
    if not source.is_dir():
        print("ℹ️ Plantoir's additions to the site were not found — printing is unavailable.")
        return 0
    copied = 0
    for item in sorted(source.rglob("*")):
        if not item.is_file() or item.name.startswith("."):
            continue
        target = output_dir / "quartz" / item.relative_to(source)
        try:
            if target.is_file() and target.read_bytes() == item.read_bytes():
                continue
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(item, target)
            copied += 1
        except OSError as error:
            print(f"⚠️ Could not install {item.name}: {error}")
    if copied:
        print(f"✅ Installed {copied} of Plantoir's additions to the site.")
    return copied


# Plantoir's components, each added to the components list once, in the
# same block: the Print button's date line (#454), then the runnable code's
# script carrier (#455). A list that already has the first gets the second.
_PLANTOIR_COMPONENTS = (
    ("PlantoirMetaLine", "./PlantoirMetaLine", "the Print button"),
    ("CodeRunner", "./CodeRunner", "the code students run"),
)


def _wire_components_index(index_ts: Path) -> None:
    text = index_ts.read_text(encoding="utf-8")
    changed = False
    for name, module, what in _PLANTOIR_COMPONENTS:
        if f"import {name} from" in text:
            continue
        if "\nexport {\n" not in text:
            print(f"⚠️ Could not add {what}: the components list has changed shape.")
            continue
        text = text.replace(
            "\nexport {\n",
            f'\nimport {name} from "{module}" // {QUARTZ_ADDITIONS_MARKER}\n'
            f"\nexport {{\n  {name},\n",
            1,
        )
        changed = True
    if changed:
        index_ts.write_text(text, encoding="utf-8")


def _wire_content_layout(layout_ts: Path) -> None:
    """Wrap the content layout's date line - and ONLY the content layout's, so
    folder and tag pages never get a Print button."""
    text = layout_ts.read_text(encoding="utf-8")
    start = text.find("export const defaultContentPageLayout")
    if start < 0:
        print("⚠️ Could not add the Print button: the page layout has changed shape.")
        return
    end = text.find("export const", start + 1)
    if end < 0:
        end = len(text)
    block = text[start:end]
    if "Component.PlantoirMetaLine(" in block:
        return
    if "Component.ContentMeta()" not in block:
        print("⚠️ Could not add the Print button: the page layout has no date line.")
        return
    block = block.replace("Component.ContentMeta()",
                          "Component.PlantoirMetaLine(Component.ContentMeta())", 1)
    layout_ts.write_text(text[:start] + block + text[end:], encoding="utf-8")


def _wire_list_page_toc(layout_ts: Path) -> None:
    """Give folder pages the table of contents every other page has (#520).

    Quartz renders every `folder/index.md` — a curriculum folder's index
    among them — with `defaultListPageLayout`, whose right column is `[]` in
    v4.5.0: the table of contents is computed for the page and then placed
    nowhere, so `enableToc: true` and five headings showed nothing. This puts
    the content layout's own `Component.DesktopOnly(Component.TableOfContents())`
    there, in the list layout ONLY. Quartz's own rule then decides, as on any
    page: shown by default, hidden by `enableToc: false`, and only with two or
    more headings of depth 3 or less on the page itself — so a tag page or a
    folder page with no headings of its own is unchanged. Idempotent; a
    layout that has changed shape warns and is left alone."""
    text = layout_ts.read_text(encoding="utf-8")
    start = text.find("export const defaultListPageLayout")
    if start < 0:
        print("⚠️ Could not add the table of contents to folder pages: the page layout has changed shape.")
        return
    end = text.find("export const", start + 1)
    if end < 0:
        end = len(text)
    block = text[start:end]
    if "Component.TableOfContents(" in block:
        return
    if block.count("right: []") != 1:
        print("⚠️ Could not add the table of contents to folder pages: the page layout has changed shape.")
        return
    block = block.replace("right: []", "right: [Component.DesktopOnly(Component.TableOfContents())]", 1)
    layout_ts.write_text(text[:start] + block + text[end:], encoding="utf-8")


def _wire_transformers_index(index_ts: Path) -> None:
    """Export the figures transformer (#485 E1), the runnable code's (#455),
    the self-check quizzes' (#563), the task boxes' (#519), the picture
    sizes' (#612), the GeoGebra sketches' (#578), the PhET simulations'
    (#674), the circuits' (#487) and the videos' (#692) beside Quartz's own."""
    text = index_ts.read_text(encoding="utf-8")
    changed = False
    for name, module in (("PlantoirFigures", "./plantoirFigures"), ("CodeRunnerFences", "./codeRunner"),
                         ("PlantoirQuizzes", "./plantoirQuizzes"), ("PlantoirTasks", "./plantoirTasks"),
                         ("PlantoirPictureSizes", "./plantoirPictureSizes"),
                         ("PlantoirGeoGebra", "./plantoirGeoGebra"),
                         ("PlantoirPhet", "./plantoirPhet"),
                         ("PlantoirMusic", "./plantoirMusic"),
                         ("PlantoirModels", "./plantoirModels"),
                         ("PlantoirCircuits", "./plantoirCircuits"),
                         ("PlantoirVideo", "./plantoirVideo")):
        if f"export {{ {name} }}" in text:
            continue
        if not text.endswith("\n"):
            text += "\n"
        text += f'export {{ {name} }} from "{module}" // {QUARTZ_ADDITIONS_MARKER}\n'
        changed = True
    if changed:
        index_ts.write_text(text, encoding="utf-8")


def _wire_code_runner_transformer(config_ts: Path) -> None:
    """Put the runnable code's transformer (#455) straight BEFORE
    SyntaxHighlighting: it wraps a block at the markdown stage, and the
    highlighter must then see the block exactly as it always did."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.CodeRunnerFences(" in text:
        return
    anchor = "Plugin.SyntaxHighlighting("
    if text.count(anchor) != 1:
        print("⚠️ Could not add the code students run: the site's settings have changed shape.")
        return
    at = text.index(anchor)
    line_start = text.rfind("\n", 0, at) + 1
    indent = text[line_start:at]
    if indent.strip():
        print("⚠️ Could not add the code students run: the site's settings have changed shape.")
        return
    text = text[:line_start] + indent + "Plugin.CodeRunnerFences(),\n" + text[line_start:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_code_runner_component(layout_ts: Path) -> None:
    """Put the runnable code's component (#455) at the head of the shared
    afterBody list. It renders nothing; it carries the page's script and
    styles into every page."""
    text = layout_ts.read_text(encoding="utf-8")
    if "Component.CodeRunner()" in text:
        return
    anchor = "afterBody: ["
    if text.count(anchor) != 1:
        print("⚠️ Could not add the code students run: the page layout has changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    if text.startswith("]", at):
        text = text[:at] + "Component.CodeRunner()" + text[at:]
    else:
        text = text[:at] + "Component.CodeRunner(), " + text[at:]
    layout_ts.write_text(text, encoding="utf-8")


def _wire_figures_transformer(config_ts: Path) -> None:
    """Put the figures transformer straight AFTER Description (#485 E1), so a
    page's description is made before any drawing is in the page and never
    fills with a diagram's single-letter labels."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirFigures(" in text:
        return
    anchor = "Plugin.Description(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add diagrams and graphs: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    text = text[:at] + "\n" + indent + "Plugin.PlantoirFigures()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_quizzes_transformer(config_ts: Path) -> None:
    """Put the self-check quizzes' transformer (#563) straight AFTER the
    figures transformer, and so after Description: its html stage makes the
    page's search text and summary again without the quizzes' answers, which
    Description has just read (#563 plan M5, review S3). Anchored on
    PlantoirFigures rather than Description so the two always stand in the
    same order, on a fresh site and an old one alike (review N7)."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirQuizzes(" in text:
        return
    anchor = "Plugin.PlantoirFigures(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the self-check questions: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the self-check questions: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirQuizzes()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_geogebra_transformer(config_ts: Path) -> None:
    """Put the GeoGebra sketches' transformer (#578) straight AFTER the
    figures transformer and so BEFORE the self-check quizzes': a sketch in a
    question is then a finished figure when the quiz transformer packages the
    question (plan section 3.6). Anchored on PlantoirFigures, and wired AFTER
    the quizzes' own step, so on a fresh site and on one wired before #578
    alike the order is Figures, GeoGebra, Quizzes: the quizzes' step also
    inserts straight after Figures, and whichever runs second lands
    between."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirGeoGebra(" in text:
        return
    anchor = "Plugin.PlantoirFigures(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the GeoGebra sketches: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the GeoGebra sketches: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirGeoGebra()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_phet_transformer(config_ts: Path) -> None:
    """Put the PhET simulations' transformer (#674) straight AFTER the
    GeoGebra sketches' and so before the self-check quizzes', as GeoGebra's
    is placed and for its reason (a simulation in a question is a finished
    figure when the quiz transformer packages the question). Anchored on
    PlantoirGeoGebra, which every site wired since #578 has, and wired after
    it in wire_quartz_additions, so the order is Figures, GeoGebra, PhET,
    Quizzes on a fresh site and an old one alike. Idempotent."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirPhet(" in text:
        return
    anchor = "Plugin.PlantoirGeoGebra(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the science simulations: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the science simulations: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirPhet()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_models_transformer(config_ts: Path) -> None:
    """Put the 3D models' transformer (#691) straight AFTER the tunes' and so
    before the self-check quizzes', for GeoGebra's reason: a model in a
    question is a finished figure when the quiz transformer packages it.
    Anchored on PlantoirMusic, wired before it in wire_quartz_additions.
    Idempotent."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirModels(" in text:
        return
    anchor = "Plugin.PlantoirMusic(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the 3D models: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the 3D models: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirModels()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_music_transformer(config_ts: Path) -> None:
    """Put the tunes' transformer (#679) straight AFTER the PhET
    simulations' and so before the self-check quizzes', for GeoGebra's
    reason: a tune in a question is a finished figure when the quiz
    transformer packages the question (and the quizzes' reader finds a
    tune inside a choice as a plantoirMusic node, and refuses the quiz,
    musicFences.quizzes), and its html stage runs before the quizzes', where
    a tune inside a choice is still found by the choice's class, which the
    quizzes' markdown stage has already given it. Anchored on PlantoirPhet,
    wired before it in wire_quartz_additions. Idempotent."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirMusic(" in text:
        return
    anchor = "Plugin.PlantoirPhet(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the tunes: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the tunes: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirMusic()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_circuits_transformer(config_ts: Path) -> None:
    """Put the circuits' transformer (#487) straight AFTER the tunes' and so
    before the self-check quizzes', for GeoGebra's reason: a circuit in a
    question is a finished figure when the quiz transformer packages the
    question. Anchored on PlantoirMusic, wired before it in
    wire_quartz_additions. Idempotent."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirCircuits(" in text:
        return
    anchor = "Plugin.PlantoirMusic(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not add the circuits: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not add the circuits: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirCircuits()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_tasks_transformer(config_ts: Path) -> None:
    """Put the task boxes' transformer (#519) straight AFTER the self-check
    quizzes': it works at the html stage, and must find every quiz already
    decided and carrying its class, so the boxes inside a quiz stay as the
    quiz left them. Anchored on PlantoirQuizzes, so a section wired before
    #519 gets it in the same place as a fresh one."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirTasks(" in text:
        return
    anchor = "Plugin.PlantoirQuizzes(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not make the site's task boxes tickable: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not make the site's task boxes tickable: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirTasks()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_picture_sizes_transformer(config_ts: Path) -> None:
    """Put the picture sizes' transformer (#612) straight AFTER the task
    boxes': it works at the html stage, after CrawlLinks has made every
    picture's address final, and writes each picture's own width and height
    so a slow first visit does not shift the text. Anchored on
    PlantoirTasks, so a section wired before #612 gets it in the same place
    as a fresh one; without that anchor the pictures are simply left as
    Quartz writes them."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirPictureSizes(" in text:
        return
    anchor = "Plugin.PlantoirTasks(),"
    if text.count(anchor) != 1:
        print("⚠️ Could not reserve the pictures' space on the site's pages: the site's settings have changed shape.")
        return
    at = text.index(anchor) + len(anchor)
    line_start = text.rfind("\n", 0, text.index(anchor)) + 1
    indent = text[line_start:text.index(anchor)]
    if indent.strip():
        print("⚠️ Could not reserve the pictures' space on the site's pages: the site's settings have changed shape.")
        return
    text = text[:at] + "\n" + indent + "Plugin.PlantoirPictureSizes()," + text[at:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_video_transformer(config_ts: Path) -> None:
    """Put the videos' transformer (#692) straight BEFORE
    ObsidianFlavoredMarkdown. Quartz runs every transformer's html plugins in
    the order they are listed, and OFM's own YouTube step replaces a
    picture's properties, losing the words in its brackets (the player's
    title). Running first, the videos' transformer turns YouTube and Vimeo
    pictures into players itself, and OFM's YouTube step finds none left.
    Anchored on OFM, so a section wired before #692 gets it in the same
    place as a fresh one. Without that anchor the videos are left to
    Quartz's own YouTube step, as before #692."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirVideo(" in text:
        return
    anchor = "Plugin.ObsidianFlavoredMarkdown("
    if text.count(anchor) != 1:
        print("⚠️ Could not add the YouTube and Vimeo players: the site's settings have changed shape.")
        return
    at = text.index(anchor)
    line_start = text.rfind("\n", 0, at) + 1
    indent = text[line_start:at]
    if indent.strip():
        print("⚠️ Could not add the YouTube and Vimeo players: the site's settings have changed shape.")
        return
    text = text[:line_start] + indent + "Plugin.PlantoirVideo(),\n" + text[line_start:]
    config_ts.write_text(text, encoding="utf-8")


# Live input (#583): the two edits to Quartz itself that cross-origin
# isolation needs (contracts/shared-rules.json -> codeRunnerBlocks.isolation).
ISOLATION_SERVE_MARKER = "PLANTOIR-ISOLATION-SERVE"
ISOLATION_NAV_MARKER = "PLANTOIR-ISOLATION-NAV"

_ISOLATION_SERVE_ANCHOR = "        const release = await buildMutex.acquire()\n"
_ISOLATION_SERVE_LINE = (
    "        /* " + ISOLATION_SERVE_MARKER + " (#583): the headers that isolate a page whose code asks for input "
    "(quartz/cli/plantoirIsolation.mjs, fails open) */ try { const isolation = await import(\"./plantoirIsolation.mjs\"); "
    "for (const [name, value] of Object.entries(isolation.headersFor(argv.output, req.url ?? \"/\"))) res.setHeader(name, value) } "
    "catch (_plantoirIsolationError) {}\n"
)


def _wire_isolation_serve(handlers_js: Path) -> None:
    """The preview's server sends the isolation headers (#583,
    isolation.hosts.preview): one line in Quartz's serve(), after it takes
    the build's lock, asks quartz/cli/plantoirIsolation.mjs which headers the
    file gets - so a teacher previews what students get on a host. Fails
    open: the import or the rule throwing serves the file as before."""
    text = handlers_js.read_text(encoding="utf-8")
    if ISOLATION_SERVE_MARKER in text:
        return
    if text.count(_ISOLATION_SERVE_ANCHOR) != 1:
        print("⚠️ Could not let the preview ask for input as code runs: the preview's server has changed shape.")
        return
    at = text.index(_ISOLATION_SERVE_ANCHOR) + len(_ISOLATION_SERVE_ANCHOR)
    handlers_js.write_text(text[:at] + _ISOLATION_SERVE_LINE + text[at:], encoding="utf-8")


# Where a teacher draws a circuit (#487, circuitFences.drawingPage): the
# preview's own server answers it, before it looks for a file of the site.
DRAWING_SERVE_MARKER = "PLANTOIR-DRAWING-SERVE"

_DRAWING_SERVE_ANCHOR = "      // strip baseDir prefix\n      req.url = req.url?.slice(argv.baseDir.length)\n"
_DRAWING_SERVE_LINE = (
    "      /* " + DRAWING_SERVE_MARKER + " (#487): the page a teacher draws a circuit on, in the preview and never in "
    "the site (quartz/cli/plantoirDrawing.mjs) */ try { const drawing = await import(\"./plantoirDrawing.mjs\"); "
    "if (drawing.answerDrawing(req.url ?? \"/\", res)) return } catch (_plantoirDrawingError) {}\n"
)


def _wire_drawing_serve(handlers_js: Path) -> None:
    """The preview's server answers the page a teacher draws a circuit on
    (#487): one line in Quartz's server, after it takes its own prefix off
    the address, asks quartz/cli/plantoirDrawing.mjs whether the address is
    that page's. `--build-only` starts no server, and nothing of the page is
    written to the site, so a deploy cannot hold it. Fails open."""
    text = handlers_js.read_text(encoding="utf-8")
    if DRAWING_SERVE_MARKER in text:
        return
    if text.count(_DRAWING_SERVE_ANCHOR) != 1:
        print("⚠️ Could not add the page for drawing a circuit: the preview's server has changed shape.")
        return
    at = text.index(_DRAWING_SERVE_ANCHOR) + len(_DRAWING_SERVE_ANCHOR)
    handlers_js.write_text(text[:at] + _DRAWING_SERVE_LINE + text[at:], encoding="utf-8")


_ISOLATION_NAV_ANCHOR = "  const contents = await fetchCanonical(url)\n    .then((res) => {\n"
_ISOLATION_NAV_LINES = (
    "      // " + ISOLATION_NAV_MARKER + " (#583, codeRunnerBlocks.isolation.spa): a document's isolation is\n"
    "      // fixed when it is made, so a page whose headers would isolate it, reached from one\n"
    "      // that is not (or the other way round), is loaded whole rather than morphed in.\n"
    "      const wantsIsolation = (res.headers.get(\"cross-origin-embedder-policy\") ?? \"\").toLowerCase().includes(\"require-corp\")\n"
    "      if (wantsIsolation !== (self.crossOriginIsolated === true)) {\n"
    "        window.location.assign(url)\n"
    "        return\n"
    "      }\n"
)


def _wire_isolation_nav(spa_ts: Path) -> None:
    """Quartz's router loads a page whole when it crosses the isolation line
    (#583, isolation.spa): checked on the page it fetched, before it morphs
    the page in. Never fires where no host sends the headers."""
    text = spa_ts.read_text(encoding="utf-8")
    if ISOLATION_NAV_MARKER in text:
        return
    if text.count(_ISOLATION_NAV_ANCHOR) != 1:
        print("⚠️ Could not let pages whose code asks for input open from the site's links: the page router has changed shape.")
        return
    at = text.index(_ISOLATION_NAV_ANCHOR) + len(_ISOLATION_NAV_ANCHOR)
    spa_ts.write_text(text[:at] + _ISOLATION_NAV_LINES + text[at:], encoding="utf-8")


# Page addresses on Netlify (#628, contracts/shared-rules.json ->
# netlifyPageAddresses): a Netlify publish lower-cases a page's links in memory
# and marks the page `data-plantoir-paths="lowercase"` (netlify_paths.py), so
# a link written into the page asks for the address Netlify serves rather than
# one it answers with a 301. These edits make the site's router and its link
# previews do the same for the addresses they make themselves - the explorer,
# search and the graph - and ONLY when the marker is on the page: the preview,
# a folder publish and Cloudflare Pages carry no marker and behave exactly as
# before. Same origin only; the query and the fragment are kept.
SERVED_CASE_MARKER = "PLANTOIR-SERVED-CASE"

# Each file's own import of ./util: the function is written straight after it.
_SERVED_CASE_IMPORTS = {
    "spa.inline.ts": 'import { fetchCanonical } from "./util"\n',
    "popover.inline.ts": 'import { fetchCanonical } from "./util"\n',
    "search.inline.ts": 'import { registerEscapeHandler, removeAllChildren } from "./util"\n',
}
_SERVED_CASE_FUNCTION = (
    "// " + SERVED_CASE_MARKER + " (#628, netlifyPageAddresses): on a page a Netlify publish marked,\n"
    "// ask for a page at the lower-case address Netlify serves it from. Unmarked: unchanged.\n"
    "function plantoirServedCase(url: URL): URL {\n"
    "  if (document.documentElement.dataset.plantoirPaths !== \"lowercase\") return url\n"
    "  if (url.origin !== window.location.origin) return url\n"
    "  const served = new URL(url.toString())\n"
    "  served.pathname = url.pathname.replace(/%[0-9A-Fa-f]{2}|[A-Z]+/g, (piece) =>\n"
    "    piece.startsWith(\"%\") ? piece : piece.toLowerCase(),\n"
    "  )\n"
    "  return served\n"
    "}\n"
)
_SERVED_CASE_EDITS = {
    "spa.inline.ts": (
        (
            '  return { url: new URL(href), scroll: "routerNoscroll" in a.dataset ? false : undefined }\n',
            '  return { url: plantoirServedCase(new URL(href)), scroll: "routerNoscroll" in a.dataset ? false : undefined }\n',
        ),
        (
            "async function navigate(url: URL, isBack: boolean = false) {\n  if (isNavigating) return\n",
            "async function navigate(url: URL, isBack: boolean = false) {\n  url = plantoirServedCase(url)\n  if (isNavigating) return\n",
        ),
    ),
    "popover.inline.ts": (
        (
            "  const targetUrl = new URL(link.href)\n",
            "  const targetUrl = plantoirServedCase(new URL(link.href))\n",
        ),
    ),
    # A search result's preview fetches the page itself (fetchContent), not
    # through the router, so it is asked for the served address too.
    "search.inline.ts": (
        (
            "    const targetUrl = resolveUrl(slug).toString()\n",
            "    const targetUrl = plantoirServedCase(resolveUrl(slug)).toString()\n",
        ),
    ),
}


def _wire_served_case(script_ts: Path) -> None:
    """The router (spa.inline.ts: the link a click follows, and every
    navigation, which the graph and search reach through spaNavigate), the
    link previews (popover.inline.ts) and search's result previews
    (search.inline.ts, fetchContent) ask for a page at the lower-case address
    on a page a Netlify publish marked (#628). Idempotent: the marker is
    written once. All of a file's anchors or none: one that has moved warns
    and leaves the file as Quartz wrote it, which costs a redirect, never a
    link."""
    edits = _SERVED_CASE_EDITS.get(script_ts.name)
    if edits is None:
        return
    text = script_ts.read_text(encoding="utf-8")
    if SERVED_CASE_MARKER in text:
        return
    import_anchor = _SERVED_CASE_IMPORTS[script_ts.name]
    anchors = [import_anchor] + [old for old, _ in edits]
    for anchor in anchors:
        if text.count(anchor) != 1:
            print("⚠️ Could not let the site's links ask Netlify for each page's own address: the page router has changed shape.")
            return
    for old, new in edits:
        text = text.replace(old, new)
    at = text.index(import_anchor) + len(import_anchor)
    text = text[:at] + "\n" + _SERVED_CASE_FUNCTION + text[at:]
    script_ts.write_text(text, encoding="utf-8")


# A print is not a change of the computer's own look (#1261). On a computer in
# dark mode a browser tells the page the computer is light while it prints, and
# dark again when it is done. Quartz took both for the computer changing: the
# second was kept as the visitor's own choice, so a page they had switched to
# light went dark after a print; and the first drew the diagrams again in the
# middle of the print, where Chrome and Edge measure words wrongly (#577: cut
# off) and a dark page's came out black under the rule that turns them to light.
# What a dark page looks like on paper is print.inline.ts's (darkPageForPaper).
PRINT_THEME_MARKER = "PLANTOIR-PRINT-THEME"
_PRINT_THEME_EDITS = (
    (
        'document.addEventListener("nav", () => {\n  const switchTheme = () => {\n',
        "// " + PRINT_THEME_MARKER + " (#1261): while it prints, a browser says a dark computer is light, and\n"
        "// dark again afterwards: Safari before `afterprint`, Chrome and Edge after it.\n"
        "const computerDark = window.matchMedia(\"(prefers-color-scheme: dark)\")\n"
        "let computerIsDark = computerDark.matches\n"
        "let printing = false\n"
        "window.addEventListener(\"beforeprint\", () => {\n"
        "  printing = true\n"
        "})\n"
        "window.addEventListener(\"afterprint\", () => {\n"
        "  printing = false\n"
        "})\n"
        "\n"
        'document.addEventListener("nav", () => {\n  const switchTheme = () => {\n',
    ),
    (
        "  const themeChange = (e: MediaQueryListEvent) => {\n",
        "  const themeChange = (e: MediaQueryListEvent) => {\n"
        "    if (printing || computerDark.matches === computerIsDark) return\n"
        "    computerIsDark = computerDark.matches\n",
    ),
)


def _wire_print_theme(script_ts: Path) -> None:
    """The site's dark-mode script (darkmode.inline.ts) tells a print from a
    change of the computer's own look (#1261). Idempotent; both edits or
    none: an anchor that has moved warns and leaves the file as it was."""
    text = script_ts.read_text(encoding="utf-8")
    if PRINT_THEME_MARKER in text:
        return
    for old, _ in _PRINT_THEME_EDITS:
        if text.count(old) != 1:
            print("⚠️ Could not keep a page's light or dark look through a print: the part of the site that switches light and dark has changed shape.")
            return
    for old, new in _PRINT_THEME_EDITS:
        text = text.replace(old, new)
    script_ts.write_text(text, encoding="utf-8")


# Plantoir's emitters, each exported beside Quartz's own once: My Progress's
# (#545), then the one that says what the site found (#567). Each has its own
# check, so a section wired before #567 - which already exports the first -
# gets the second on its next build.
_PLANTOIR_EMITTERS = (
    ("PlantoirProgress", "./plantoirProgress"),
    ("PlantoirSiteSaid", "./plantoirSiteSaid"),
    ("PlantoirAssets", "./plantoirAssets"),
)


def _wire_emitters_index(index_ts: Path) -> None:
    """Export Plantoir's emitters (#545, #567) beside Quartz's own."""
    text = index_ts.read_text(encoding="utf-8")
    changed = False
    for name, module in _PLANTOIR_EMITTERS:
        if f"export {{ {name} }}" in text:
            continue
        if not text.endswith("\n"):
            text += "\n"
        text += f'export {{ {name} }} from "{module}" // {QUARTZ_ADDITIONS_MARKER}\n'
        changed = True
    if changed:
        index_ts.write_text(text, encoding="utf-8")


# The line Plantoir's emitters are put before: Quartz's own Assets, or since
# #901 Plantoir's, which replaces it. Either, so a config already swapped
# still takes an emitter added later.
_ASSETS_ANCHORS = ("Plugin.Assets(),", "Plugin.PlantoirAssets(),")


def _assets_anchor(text: str) -> str | None:
    """The one assets line in a section's quartz.config.ts, or None when there
    is not exactly one."""
    found = []
    for anchor in _ASSETS_ANCHORS:
        count = text.count(anchor)
        if count > 1:
            return None
        if count == 1:
            found.append(anchor)
    if len(found) != 1:
        return None
    return found[0]


def _wire_progress_emitter(config_ts: Path) -> None:
    """Put My Progress's emitter (#545) straight BEFORE Assets: an emitter
    runs after every transformer, so the trees it reads already carry the
    task boxes' stamps; its place among the emitters changes nothing else."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirProgress(" in text:
        return
    anchor = _assets_anchor(text)
    if anchor is None:
        print("⚠️ Could not add the My Progress page: the site's settings have changed shape.")
        return
    at = text.index(anchor)
    line_start = text.rfind("\n", 0, at) + 1
    indent = text[line_start:at]
    if indent.strip():
        print("⚠️ Could not add the My Progress page: the site's settings have changed shape.")
        return
    text = text[:line_start] + indent + "Plugin.PlantoirProgress(),\n" + text[line_start:]
    config_ts.write_text(text, encoding="utf-8")


def _wire_site_said_emitter(config_ts: Path) -> None:
    """Put the emitter that says what the site found (#567, siteHealth ->
    runnableCodeShownAsPlainCode) straight BEFORE Assets, like My
    Progress's: an emitter runs after every transformer, so each page's
    file.data already holds what the runnable-code transformer recorded, and
    every emitter finishes before Quartz says it is done - so before a
    preview's server answers. It writes no file, so its place changes nothing
    else."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirSiteSaid(" in text:
        return
    anchor = _assets_anchor(text)
    if anchor is None:
        print("⚠️ Could not let the website say what it read differently (code shown as plain code, quizzes it could not check): the site's settings have changed shape.")
        return
    at = text.index(anchor)
    line_start = text.rfind("\n", 0, at) + 1
    indent = text[line_start:at]
    if indent.strip():
        print("⚠️ Could not let the website say what it read differently (code shown as plain code, quizzes it could not check): the site's settings have changed shape.")
        return
    text = text[:line_start] + indent + "Plugin.PlantoirSiteSaid(),\n" + text[line_start:]
    config_ts.write_text(text, encoding="utf-8")


# The course's files a site carries (#901, contracts/shared-rules.json ->
# siteFiles): Quartz's Assets emitter copied every file in content/ that is
# not a page; Plantoir's copies only those a published page uses. Swapped in
# place, so it keeps Assets' place among the emitters. ALWAYS, idempotent.
SITE_FILES_MARKER = "PLANTOIR-SITE-FILES"


def _wire_site_files_emitter(config_ts: Path) -> None:
    """Replace `Plugin.Assets(),` with `Plugin.PlantoirAssets(),`. When the
    line is not there exactly once the config is left alone and the build
    goes on with Quartz's own emitter, which copies every course file: the
    check after the build then takes off what no page uses and nothing on
    the site mentions, so a file a page's text names stays on the site and
    is deployed, counted in unreferenced (siteFiles.check.exposure;
    assets_emitter_in reports which ran)."""
    text = config_ts.read_text(encoding="utf-8")
    if "Plugin.PlantoirAssets()" in text:
        return
    anchor = "Plugin.Assets(),"
    if text.count(anchor) != 1:
        return
    text = text.replace(anchor, f"Plugin.PlantoirAssets(), // {SITE_FILES_MARKER}", 1)
    config_ts.write_text(text, encoding="utf-8")


def assets_emitter_in(config_ts: Path) -> str:
    """Which emitter copies the course's files on this build: "plantoir"
    when the swap is in place and exported, "quartz" otherwise
    (siteFiles.marker.assetsEmitter)."""
    try:
        text = config_ts.read_text(encoding="utf-8")
        index = (config_ts.parent / "quartz" / "plugins" / "emitters" / "index.ts").read_text(encoding="utf-8")
    except OSError:
        return "quartz"
    if text.count("Plugin.PlantoirAssets()") == 1 and "Plugin.Assets()" not in text \
            and "export { PlantoirAssets }" in index:
        return "plantoir"
    return "quartz"


# My Progress (#545) in the sidebar: directly under the class folder. The
# sidebar is drawn in the BROWSER (explorer.inline.ts), files after every
# folder, so the page would otherwise come last. One import and one line of
# data, added once; the data line is rewritten on every build, so a section
# whose page comes or goes is right on its next build, and a section with no
# page carries an empty slug and nothing moves (progressRules.pinnedOrder).
MY_PROGRESS_PIN_MARKER = "PLANTOIR-MY-PROGRESS-PIN"
_PIN_IMPORT_ANCHOR = 'import { FileTrieNode } from "../../util/fileTrie"\n'
_PIN_IMPORT = ('import { pinnedOrder } from "../../plugins/emitters/progressRules" // '
               + MY_PROGRESS_PIN_MARKER + "\n")
_PIN_LOOP_ANCHOR = "for (const child of orderedTopLevel) {"
_PIN_LOOP = "for (const child of pinnedOrder(orderedTopLevel, PLANTOIR_MY_PROGRESS_PIN)) {"
_PIN_DATA = re.compile(r"^const PLANTOIR_MY_PROGRESS_PIN = .*$", re.MULTILINE)


def _pin_data_line(slug: str, class_folder_slugs: list) -> str:
    data = json.dumps({"slug": slug, "after": list(class_folder_slugs)}, ensure_ascii=False)
    return f"const PLANTOIR_MY_PROGRESS_PIN = {data} // {MY_PROGRESS_PIN_MARKER}"


def pin_my_progress_in_sidebar(inline_path: Path, slug: str, class_folder_slugs: list) -> bool:
    """
    The sidebar's script puts My Progress directly after the class folder
    (#545, `myProgress.sidebar`): ALWAYS section, idempotent. `slug` is the
    page's ("" when this build made none); `class_folder_slugs` are the class
    folders' names as Quartz spells them in a slug. A script whose shape has
    changed is said and left alone - the page then sorts last, as any page
    does. Answers whether the file changed.
    """
    try:
        text = inline_path.read_text(encoding="utf-8")
    except OSError:
        print("⚠️ Could not put My Progress under the classes in the sidebar: the site's sidebar was not found.")
        return False
    data_line = _pin_data_line(slug, class_folder_slugs)
    updated = text
    if MY_PROGRESS_PIN_MARKER not in updated:
        if updated.count(_PIN_IMPORT_ANCHOR) != 1 or updated.count(_PIN_LOOP_ANCHOR) != 1:
            print("⚠️ Could not put My Progress under the classes in the sidebar: the site's sidebar has changed shape.")
            return False
        at = updated.index(_PIN_IMPORT_ANCHOR) + len(_PIN_IMPORT_ANCHOR)
        updated = updated[:at] + _PIN_IMPORT + data_line + "\n" + updated[at:]
        updated = updated.replace(_PIN_LOOP_ANCHOR, _PIN_LOOP, 1)
    elif _PIN_LOOP not in updated or len(_PIN_DATA.findall(updated)) != 1:
        print("⚠️ Could not put My Progress under the classes in the sidebar: the site's sidebar has changed shape.")
        return False
    else:
        updated = _PIN_DATA.sub(lambda match: data_line, updated, count=1)
    if updated == text:
        return False
    inline_path.write_text(updated, encoding="utf-8")
    return True


def _prepare_my_progress(content_root: Path, output_dir: Path, config: dict, section_number: int,
                         course_code: str, dating: dict, created) -> str:
    """
    My Progress (#545; scripts/my_progress.py), ALWAYS: whether this section
    gets the page, the plan the site's emitter reads (written on every build,
    so a page switched off or no longer earned is gone on the next), the page
    itself and its Key Links entry, and the lines for the teacher and the
    trail. Answers the page's slug, or "" when this build made none. Never
    stops a build.
    """
    try:
        headings = my_progress.headings_from(config)
        reason = my_progress.BUILT
        gate = []
        if not resolve_include_my_progress(config, section_number):
            reason = my_progress.SWITCHED_OFF
        elif my_progress.teachers_own_page(content_root) is not None:
            reason = my_progress.TEACHERS_OWN_PAGE
        else:
            pages = figures.pages_students_see(
                content_root, _is_draft,
                lambda page: _place_in_the_course(page, content_root),
                lambda page: None, skip=_is_media_name, must_contain="[")
            gate = my_progress.pages_with_counted_items(pages, headings)
            if not gate:
                reason = my_progress.NO_SUCCESS_CRITERIA

        def path_of(page: Path) -> str:
            return unicodedata.normalize("NFC", page.relative_to(content_root).as_posix())

        numbered = _class_page_scheme == class_pages.NUMBERED_SCHEME
        pattern = class_page_pattern()
        club_table = class_folder_name(config)
        classes = []
        for known in (dating or {}).get("classes", []):
            page = known["page"]
            title = known["title"]
            label, order = my_progress.unit_label(title, pattern, _unit_word, numbered, club_table)
            if order == 0 and not numbered:
                label, order = my_progress.unit_label(page.stem, pattern, _unit_word, numbered, club_table)
            classes.append({"path": path_of(page), "title": title, "date": str(known["created"]),
                            "unit": label, "unitOrder": order})
        first_class_of = {}
        for linked, class_page in (dating or {}).get("first_class_of", {}).items():
            first_class_of[path_of(linked)] = path_of(class_page)

        title = my_progress.words()["title"]
        slug = _quartz_segment_slug(title) if reason == my_progress.BUILT else ""
        my_progress.write_plan(output_dir, my_progress.plan(
            reason == my_progress.BUILT, reason, _quartz_segment_slug(title), headings,
            classes, first_class_of, gate, my_progress.words_for(_unit_word, numbered)))
        if reason == my_progress.BUILT:
            (content_root / my_progress.PAGE_FILE).write_text(my_progress.page_text(created), encoding="utf-8")
            my_progress.link_from_key_links(content_root)
        my_progress.announce(course_code, section_number, reason, len(gate))
        return slug
    except Exception as error:
        print(f"⚠️ Could not set up the My Progress page: {error}")
        try:
            (Path(output_dir) / "quartz" / my_progress.PLAN_FILE).unlink()
        except OSError:
            pass
        return ""


def wire_quartz_additions(output_dir: Path) -> None:
    """The edits that connect support/quartz to Quartz: the Print button's two
    (#454), the figures transformer's two (#485 E1), the runnable code's
    two more (#455: its transformer before SyntaxHighlighting, its component
    in afterBody; its exports ride the two index edits), the self-check
    quizzes' one (#563: its transformer after the figures'; its export rides
    the transformers index, and its script and styles ride the Print
    button's component), the GeoGebra sketches' one (#578: its transformer
    straight after the figures' and so before the quizzes'; export, script
    and styles ride as the quizzes' do), the PhET simulations' one (#674:
    its transformer straight after GeoGebra's; export, script and styles
    ride the same way), the tunes' one (#679: its transformer straight
    after PhET's; the same way again), the task boxes' one (#519: its transformer after
    the quizzes'; export, script and styles ride as the quizzes' do), the
    picture sizes' one (#612: its transformer after the task boxes'; its
    export rides the transformers index, and its one style rule rides the
    Print button's component in pictures.scss), the videos' one (#692: its
    transformer straight before ObsidianFlavoredMarkdown, so the player keeps
    the picture's words as its title; its export rides the transformers
    index and its one style rule rides the Print button's component in
    videos.scss), My
    Progress's two (#545: its emitter exported beside Quartz's and put
    before Assets; its script and styles ride as the quizzes' do), the
    emitter that says which runnable blocks the site showed as plain code
    (#567: exported beside My Progress's, and put before Assets after it), the
    folder pages' table of contents (#520), and
    live input's two (#583: the preview's server sends the isolation
    headers, and Quartz's router loads a page whole across the isolation
    line), and the served case's three (#628: the router, the link
    previews and search's result previews ask Netlify for a page's lower-case address, only on a page a
    Netlify publish marked), and darkmode.inline.ts (#1261: a print is no change of the computer's look).
    Idempotent; an anchor that has moved warns and leaves the file alone.

    Deliberately NOT a third edit to mermaid.inline.ts (an event saying the
    diagrams are drawn), which an earlier draft made: that script is inlined
    into EVERY page, so it changed the HTML of pages that never asked to
    print. The print code watches the diagrams instead (print.inline.ts)."""
    for path, wire in (
        (output_dir / "quartz" / "components" / "index.ts", _wire_components_index),
        (output_dir / "quartz.layout.ts", _wire_content_layout),
        (output_dir / "quartz" / "plugins" / "transformers" / "index.ts", _wire_transformers_index),
        (output_dir / "quartz.config.ts", _wire_figures_transformer),
        (output_dir / "quartz.config.ts", _wire_quizzes_transformer),
        (output_dir / "quartz.config.ts", _wire_geogebra_transformer),
        (output_dir / "quartz.config.ts", _wire_phet_transformer),
        (output_dir / "quartz.config.ts", _wire_music_transformer),
        (output_dir / "quartz.config.ts", _wire_models_transformer),
        (output_dir / "quartz.config.ts", _wire_circuits_transformer),
        (output_dir / "quartz.config.ts", _wire_tasks_transformer),
        (output_dir / "quartz.config.ts", _wire_picture_sizes_transformer),
        (output_dir / "quartz.config.ts", _wire_video_transformer),
        (output_dir / "quartz.config.ts", _wire_code_runner_transformer),
        (output_dir / "quartz" / "plugins" / "emitters" / "index.ts", _wire_emitters_index),
        (output_dir / "quartz.config.ts", _wire_progress_emitter),
        (output_dir / "quartz.config.ts", _wire_site_said_emitter),
        (output_dir / "quartz.config.ts", _wire_site_files_emitter),
        (output_dir / "quartz.layout.ts", _wire_code_runner_component),
        (output_dir / "quartz.layout.ts", _wire_list_page_toc),
        (output_dir / "quartz" / "cli" / "handlers.js", _wire_isolation_serve),
        (output_dir / "quartz" / "cli" / "handlers.js", _wire_drawing_serve),
        (output_dir / "quartz" / "components" / "scripts" / "spa.inline.ts", _wire_isolation_nav),
        (output_dir / "quartz" / "components" / "scripts" / "spa.inline.ts", _wire_served_case),
        (output_dir / "quartz" / "components" / "scripts" / "popover.inline.ts", _wire_served_case),
        (output_dir / "quartz" / "components" / "scripts" / "search.inline.ts", _wire_served_case),
        (output_dir / "quartz" / "components" / "scripts" / "darkmode.inline.ts", _wire_print_theme),
    ):
        try:
            wire(path)
        except OSError as error:
            print(f"⚠️ Could not update {path.name}: {error}")


def _resolve_print_settings_of_pages(content_root: Path, course_dir: Path) -> dict:
    """
    Every page's `printable:` and `printPdf:` (#454, file-formats.json ->
    pageOptIns), read from the BUILD's copies after they have been processed.

    A `printPdf:` that resolves is rewritten to the Media folder's spelling of
    the name; one that does not is taken off the build's copy, so the page
    falls back to the generated handout (or to no button), and is reported as
    a folder problem. The teacher's own files are never touched.

    Answers {"problems": [...], "counts": {engine: pages}}.
    """
    problems = []
    counts = {engine: 0 for engine in page_features.GATED_ASSETS}
    if frontmatter is None:
        return {"problems": problems, "counts": counts}
    media_dir = course_dir / "Media"
    for page in sorted(content_root.rglob("*.md")):
        try:
            relative_parts = page.relative_to(content_root).parts
        except ValueError:
            continue
        if relative_parts and _is_media_name(relative_parts[0]):
            continue
        try:
            text = page.read_text(encoding="utf-8")
            if "printable" not in text and "printPdf" not in text:
                continue
            post = frontmatter.loads(text)
        except Exception:
            continue
        if "printable" not in post and "printPdf" not in post:
            continue
        visible = not _is_draft(text)
        printable = page_features.opts_in(post.get("printable"))
        resolution = page_features.resolve_print_pdf(post.get("printPdf"), printable, visible, media_dir)
        if page_features.carries_the_print_layout(post.get("printable"), visible, resolution["button"]):
            counts["pagedjs"] += 1
        if "printPdf" not in post:
            continue
        changed = False
        if resolution["button"] == "pdf":
            if post.get("printPdf") != resolution["file"]:
                post["printPdf"] = resolution["file"]
                changed = True
        else:
            del post["printPdf"]
            changed = True
        if resolution["problem"] is not None:
            problems.append({
                "page": _place_in_the_course(page, content_root),
                "file": resolution["typed"] or "",
                "problem": resolution["problem"],
            })
        if changed:
            _writable(page)
            try:
                page.write_text(frontmatter.dumps(post), encoding="utf-8")
            except OSError as error:
                print(f"⚠️ Could not update the print settings of {page.name}: {error}")
    return {"problems": problems, "counts": counts}


def _vault_source_of(page):
    """The teacher's own file a page in the build's copy came from, or None
    (a page the build wrote itself)."""
    source = _vault_sources.get(page)
    return source[0] if source is not None else None


def _check_quizzes(content_root: Path, output_dir: Path) -> tuple:
    """
    Self-check quizzes (#563; scripts/quizzes.py), ALWAYS: every `> [!quiz]`
    on the pages students can see, by the gate's own visibility rule, read
    by the rules the site uses. A quiz that cannot be checked is said on a
    `plantoir: error:` line with its page, place and line in the teacher's
    file, and becomes the `quiz_problems` fact for the quizzesNotReady
    finding. Then quartz/plantoir_quiz.json (the words) and
    quartz/plantoir_quiz_pages.json (what was found where, for the site's
    safety net) are written, on every build. Answers the problems and (#644)
    each examined page's place by its path in the site's content, which
    _write_site_said hands the site's emitter. Never stops a build: if this
    cannot run, the site still renders every quiz by its own reading.
    """
    checked = None
    try:
        pages = figures.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name, must_contain="[!")
        checked = quizzes.check_pages(pages)
    except Exception as error:
        print(f"⚠️ Could not check the self-check questions: {error}")
    try:
        quizzes.write_quiz_files(output_dir, checked)
    except OSError as error:
        print(f"⚠️ Could not set up the self-check questions: {error}")
    if checked is None:
        return [], {}
    return checked["problems"], checked.get("places") or {}


def _prepare_figures(content_root: Path, output_dir: Path, course_dir: Path, full_rebuild: bool,
                     section_dir: Path, excluded_items: dict) -> dict:
    """
    Diagrams and graphs (#485 E1; scripts/figures.py): every ```tikz drawn and
    every ```functionplot checked on the pages students can see, and every
    ```plot (#1093) worked out and drawn, by the gate's own visibility rule,
    with the cache kept beside the course's built sites (outside the
    teacher's folder, and kept when the website builder is remade). A plot's
    CSV file may be in a folder left off the website (`excluded_items`). Never stops a build: if this cannot run, the fences stay plain
    code on the site and the build says so in one line.
    """
    try:
        pages = figures.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)
        cache_root = toolchain_paths.merged_output_root(course_dir) / figures.CACHE_FOLDER
        return figures.prepare(pages, output_dir, cache_root, full_rebuild=full_rebuild,
                               content_root=content_root,
                               off_the_website=[(section_dir, excluded_items.get("per_section") or []),
                                                (course_dir, excluded_items.get("shared") or [])])
    except Exception as error:
        print(f"⚠️ Could not prepare the diagrams and graphs: {error}")
        shutil.rmtree(output_dir / "quartz" / figures.WORKSPACE, ignore_errors=True)
        return {"counts": {figures.GRAPH_ENGINE: 0}, "fonts": [], "problems": [], "notes": [],
                "drawn": 0, "fromBefore": 0, "figures": 0}


def _prepare_geogebra(content_root: Path, output_dir: Path, course_dir: Path, full_rebuild: bool) -> dict:
    """
    GeoGebra sketches (#578; scripts/geogebra.py), ALWAYS: every
    ```geogebra and ~~~geogebra fence on the pages students can see, by the
    gate's own visibility rule, read, its file found and checked (or its
    geogebra.org sketch fetched ONCE and kept beside the course's built
    sites, in .geogebra-cache, under the fence's key), and handed to the
    site's transformer. `full_rebuild` is passed so the choice is visible:
    geogebra.prepare keeps the saved copies through a full rebuild
    (geogebraFences.cache). Never stops a build: if this cannot run, every
    fence stays a plain code block and the build says so in one line.
    """
    try:
        pages = geogebra.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)
        cache_root = toolchain_paths.merged_output_root(course_dir) / geogebra.CACHE_FOLDER
        return geogebra.prepare(pages, output_dir, content_root, cache_root=cache_root,
                                full_rebuild=full_rebuild)
    except Exception as error:
        print(f"⚠️ Could not prepare the GeoGebra sketches: {error}")
        shutil.rmtree(output_dir / "quartz" / geogebra.WORKSPACE, ignore_errors=True)
        shutil.rmtree(output_dir / "quartz" / "static" / geogebra.THUMBNAILS, ignore_errors=True)
        return {"counts": {geogebra.ENGINE: 0}, "problems": [], "notes": [], "sketches": 0, "shown": 0}


def _prepare_phet(content_root: Path, output_dir: Path, course_dir: Path, config: dict,
                  course_code: str, section_number) -> dict:
    """
    PhET simulations (#674; scripts/phet.py), ALWAYS: every phet fence
    (```phet and ~~~phet, with or without spaces before the language, so the
    pages are found by the word `phet` alone) on the pages students can see, by the gate's own
    visibility rule, read, its simulation found among the copies this
    computer keeps (keptDownloads: the working folder's builds folder,
    .downloaded/phet) or downloaded from PhET now and kept, and handed to the
    site's transformer. Answers phet.prepare's outcome; when that says
    `stop`, the caller STOPS the build before Quartz runs (phetFences.stop,
    Russell's ruling of 2026-11-13).

    A fault in this pass ITSELF (an answer of a shape nobody foresaw, a full
    disk) also stops the build when any page students can see shows a
    simulation (phetFences.stop.passFails, reason notReady): carrying on
    would make a site that says it built and shows a code block where the
    page promises a simulation, the fault the ruling's stop exists to
    prevent. With no simulation on any such page the build carries on, as
    nothing is missing.
    """
    def list_pages():
        return phet.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)

    try:
        pages = list_pages()
        kept_root = kept_downloads.root_for(course_dir)
        return phet.prepare(pages, output_dir, kept_root,
                            course_locale=(config.get("locale") or "en-US"),
                            course=course_code, section=section_number,
                            look=kept_downloads.NewYearLook(course_dir, section_number, kept_root))
    except Exception as error:
        # The plain reason only (a full disk says so in the system's own
        # words), never a path and never Python's name for the fault: the
        # console is the teacher's, and goes into problem reports.
        if isinstance(error, OSError) and error.strerror:
            print(f"⚠️ Could not prepare the science simulations ({error.strerror}).")
        else:
            print("⚠️ Could not prepare the science simulations.")
        shutil.rmtree(output_dir / "quartz" / phet.WORKSPACE, ignore_errors=True)
        shutil.rmtree(output_dir / "quartz" / "static" / phet.SITE_FOLDER, ignore_errors=True)
        places = phet.places_after_a_failed_pass(list_pages, content_root)
        stop = None
        if places is None or places:
            stop = {"reason": "notReady", "missing": places or []}
        return {"counts": {phet.KIND: 0}, "problems": [], "notes": [], "simulations": 0, "shown": 0,
                "downloaded": [], "fromBefore": [], "bytes": 0, "seconds": 0.0, "stop": stop}


def _prepare_models(content_root: Path, output_dir: Path) -> dict:
    """
    3D models (#691; scripts/models.py), ALWAYS: every ```3d block on the
    pages students can see (an embed of a model is one by now), by the gate's
    own visibility rule, its file found and looked into, and handed to the
    site. Never stops a build: if this cannot run, every block stays the text
    it always was.
    """
    try:
        pages = models.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)
        return models.prepare(pages, output_dir, content_root)
    except Exception as error:
        print(f"⚠️ Could not prepare the 3D models: {error}")
        shutil.rmtree(output_dir / "quartz" / models.WORKSPACE, ignore_errors=True)
        return {"counts": {models.ENGINE: 0}, "problems": [], "notes": [], "models": 0, "shown": 0}


def _prepare_music(content_root: Path, output_dir: Path, course_dir: Path,
                   course_code: str, section_number) -> dict:
    """
    Tunes in ABC notation (#679; scripts/music.py), ALWAYS: every ```abc and
    ```music-abc fence on the pages students can see, by the gate's own
    visibility rule, drawn by abcjs, and each sound a tune with Play needs
    found among the copies this computer keeps (keptDownloads, kind
    `sounds`) or downloaded now and kept. Answers music.prepare's outcome;
    when that says `stop`, the caller STOPS the build before Quartz runs
    (musicFences.stop), as for PhET.

    A fault in this pass ITSELF stops the build too when a page students can
    see has a tune with Play (musicFences.stop.passFails, reason notReady),
    for _prepare_phet's reason: a site that says it built with a Play button
    that plays nothing is the fault the stop exists to prevent.
    """
    def list_pages():
        return music.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)

    try:
        pages = list_pages()
        kept_root = kept_downloads.root_for(course_dir)
        return music.prepare(pages, output_dir, kept_root, course=course_code, section=section_number)
    except Exception as error:
        # The plain reason only, never a path and never Python's name for
        # the fault (_prepare_phet's rule).
        if isinstance(error, OSError) and error.strerror:
            print(f"⚠️ Could not prepare the tunes ({error.strerror}).")
        else:
            print("⚠️ Could not prepare the tunes.")
        shutil.rmtree(output_dir / "quartz" / music.WORKSPACE, ignore_errors=True)
        shutil.rmtree(output_dir / "quartz" / "static" / music.SITE_FOLDER, ignore_errors=True)
        places = music.places_after_a_failed_pass(list_pages, content_root)
        stop = None
        if places is None or places:
            stop = {"reason": "notReady", "missing": places or []}
        return {"counts": {music.ENGINE: 0}, "problems": [], "notes": [], "tunes": 0, "shown": 0,
                "playable": 0, "sounds": [], "downloaded": [], "fromBefore": [], "bytes": 0,
                "seconds": 0.0, "stop": stop}


def _prepare_circuits(content_root: Path, output_dir: Path) -> dict:
    """
    Circuits students can try (#487; scripts/circuits.py), ALWAYS: every
    circuit fence on the pages students can see, by the gate's own visibility
    rule, read, the file it names found and checked, and handed to the site's
    transformer. Never stops a build: nothing is downloaded, and if this
    cannot run, every fence stays a plain code block and the build says so in
    one line.
    """
    try:
        pages = circuits.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            _vault_source_of, skip=_is_media_name)
        return circuits.prepare(pages, output_dir, content_root)
    except Exception as error:
        # The plain reason only, never a path and never Python's name for
        # the fault (_prepare_phet's rule).
        if isinstance(error, OSError) and error.strerror:
            print(f"⚠️ Could not prepare the circuits ({error.strerror}).")
        else:
            print("⚠️ Could not prepare the circuits.")
        shutil.rmtree(output_dir / "quartz" / circuits.WORKSPACE, ignore_errors=True)
        shutil.rmtree(output_dir / "quartz" / "static" / circuits.SITE_FOLDER, ignore_errors=True)
        return {"counts": {circuits.ENGINE: 0}, "problems": [], "notes": [], "circuits": 0, "shown": 0}


def _stop_for_music(outcome: dict, course_code: str, section_number) -> None:
    """The stop musicFences.stop rules (#679): _stop_for_phet's, for sounds."""
    print()
    for line in music.stop_lines(outcome, course_code, section_number):
        print(line)
    sys.exit(1)


def _stop_for_phet(outcome: dict, course_code: str, section_number) -> None:
    """
    The stop phetFences.stop rules (#674): a simulation a page shows is not
    on this computer and could not be downloaded. Says which, on which page,
    in the words the apps lift (keptDownloads.stop), prints the marker the
    trail reads, and exits 1 before Quartz runs, so the site built last
    stays as it was and no site is made without the simulation.
    """
    print()
    for line in phet.stop_lines(outcome, course_code, section_number):
        print(line)
    sys.exit(1)


def _count_runner_pages(content_root: Path) -> dict:
    """
    Runnable code (#455; page_features.RUNNER_LANGUAGES): how many pages
    students can see make the site carry each language's engine - the page
    says `codeRunner: true` (read from the build's own copy, after
    process_frontmatter has written it back) AND holds a runnable block of
    that language. The same pages figures.py reads, by the gate's own
    visibility rule. Never stops a build: a page that cannot be read counts
    for nothing, and if this cannot run at all the blocks stay plain code.
    """
    counts = {}
    for row in page_features.RUNNER_LANGUAGES.values():
        counts[row["engine"]] = 0
    if frontmatter is None:
        return counts
    try:
        pages = figures.pages_students_see(
            content_root, _is_draft,
            lambda page: _place_in_the_course(page, content_root),
            lambda page: None, skip=_is_media_name)
    except Exception as error:
        print(f"⚠️ Could not look for code students run: {error}")
        return counts
    for page in pages:
        if "codeRunner" not in page["text"]:
            continue
        try:
            post = frontmatter.loads(page["text"])
        except Exception:
            continue
        for engine in page_features.runner_engines_on_page(post.get("codeRunner"), page["text"]):
            counts[engine] = counts.get(engine, 0) + 1
    return counts


DIAGRAMS_MARKER = "PLANTOIR_DIAGRAMS:"
# The reason is the system's own words, a few of them; the cut only keeps the
# marker line bounded (machineLineLength).
LONGEST_DIAGRAMS_REASON = 300


def announce_diagrams(course: str, section_number: int, what: str, reason: str, printer=print) -> None:
    """
    Why this build could not set up the diagrams, for a problem report only
    (shared-rules.json -> mermaidDiagrams.marker; `what` is a key of its
    `what`). A machine line, so no teacher reads it in the console.
    """
    printer(machine_line.text(DIAGRAMS_MARKER, {
        "course": course, "section": section_number, "what": what, "reason": reason[:LONGEST_DIAGRAMS_REASON]}))


def _count_mermaid_pages(content_root: Path) -> int:
    """
    How many pages students can see hold a Mermaid diagram (#566;
    page_features.has_a_mermaid_diagram): the same pages figures.py reads, by
    the build's own visibility rule. Raises what stopped it looking.
    """
    pages = figures.pages_students_see(
        content_root, _is_draft,
        lambda page: _place_in_the_course(page, content_root),
        lambda page: None, skip=_is_media_name, must_contain="")
    count = 0
    for page in pages:
        if page_features.has_a_mermaid_diagram(page["text"]):
            count += 1
    return count


def _mermaid_for_the_gate(content_root: Path, not_served, printer=print, report=lambda what, reason: None) -> dict:
    """
    The gate's count for Mermaid. None when the pages cannot be looked
    through: the site then carries the engine, because a missing one shows
    every diagram as its text, and only `report` hears of it.

    `not_served` is patch_mermaid_local's reason, or None. With a reason the
    pages still take Mermaid from Quartz's own address, so the site carries no
    engine it would never use, and the teacher is told - when a page students
    can see has a diagram.
    """
    try:
        pages = _count_mermaid_pages(content_root)
    except Exception as error:
        report("notChecked", page_features.the_computers_reason(error))
        pages = None
    if not_served is None:
        return {MERMAID_ENGINE: pages}
    if pages:
        printer(page_features.MERMAID_FROM_ANOTHER_WEBSITE.format(pages=pages, noun=page_features.pages_noun(pages)))
    if pages is None or pages > 0:
        report("notServed", not_served)
    return {MERMAID_ENGINE: 0}


def _prepare_runnable_swift(content_root: Path, output_dir: Path, course_dir: Path) -> dict:
    """
    Runnable Swift (#493; scripts/swift_blocks.py): the programs the launcher
    compiled before this build, copied into the site for every ```swift run
    block on a page students can see that opts in, and every block without
    one named - on a `plantoir: error:` line and as one folder problem. Never
    compiles (the main container cannot start the Swift image) and never
    stops a build: if this cannot run, the blocks stay plain code.
    """
    try:
        def source_of(page):
            source = _vault_sources.get(page)
            return source[0] if source is not None else None

        pages = []
        for page in figures.pages_students_see(
                content_root, _is_draft,
                lambda page: _place_in_the_course(page, content_root),
                source_of, skip=_is_media_name):
            if "codeRunner" not in page["text"] or frontmatter is None:
                continue
            try:
                post = frontmatter.loads(page["text"])
            except Exception:
                continue
            pages.append({"place": page["place"], "codeRunner": post.get("codeRunner"),
                          "text": page["text"], "source": page["source"]})
        cache_root = toolchain_paths.merged_output_root(course_dir) / swift_blocks.CACHE_FOLDER
        return swift_blocks.prepare(pages, output_dir, cache_root)
    except Exception as error:
        print(f"⚠️ Could not prepare the Swift programs students run: {error}")
        return {"problems": [], "blocks": 0, "ready": 0}


def _every_place_in_the_course(content_root: Path) -> dict:
    """Every copied page's site path (under `content_root`, forward slashes)
    to its place in the course folder without .md (`_vault_sources`): what
    site_said falls back to for a page `places` does not name, so a
    section's page is named `section<N>/…`, where its file is (#717 part
    two)."""
    every = {}
    root = Path(content_root)
    for copied, (source, _is_section_page) in _vault_sources.items():
        if not str(copied).lower().endswith(".md"):
            continue
        try:
            site_path = Path(copied).relative_to(root).as_posix()
        except ValueError:
            continue
        every[site_path] = _name_in_the_course(source)
    return every


def _write_site_said(output_dir: Path, content_root: Path, course_code, section_number,
                     swift_here: dict, quiz_places: dict = None, problems: dict = None) -> None:
    """
    quartz/plantoir_site_said.json (#567; scripts/site_said.py): which Python
    the site's emitter runs to say the runnable blocks it showed as plain code
    as ONE folder problem (siteHealth -> runnableCodeShownAsPlainCode), where
    each page that opts in came from in the course folder, and which Swift
    blocks swiftCouldNotBePrepared already names. The pages are the ones
    students can see, by the gate's own rule, read from the build's copies;
    each page the quiz check examined is added by its place too (#644,
    quizzesReadDifferently, said in the same call), unless it is already
    there, so a code page keeps its `source`. `problems` names this build's
    Problems record and id (#717), so the site's emitter replaces the rows
    only the site can say - on every build, something to say or not.
    Never stops a build: if this cannot run, the site keeps its
    `plantoir: error:` lines and says no finding.
    """
    try:
        places = {}
        for page in figures.pages_students_see(
                content_root, _is_draft,
                lambda page: _place_in_the_course(page, content_root),
                lambda page: None, skip=_is_media_name, must_contain="codeRunner"):
            source = _vault_source_of(content_root / page["path"])
            places[page["path"]] = {"place": page["place"],
                                    "source": str(source) if source is not None else None}
        for path, place in (quiz_places or {}).items():
            if path not in places:
                places[path] = {"place": place, "source": None}
        swift_named = []
        for problem in swift_here.get("problems") or []:
            swift_named.append([problem.get("page", ""), problem.get("block", 1)])
        site_said.write_side_file(output_dir, course_code, section_number, places, swift_named,
                                  content_root, problems=problems,
                                  every_place=_every_place_in_the_course(content_root))
    except Exception as error:
        print(f"⚠️ Could not let the website say what it read differently (code shown as plain code, quizzes it could not check): {error}")


LOCALES_SRC_CANDIDATES = [
    Path("support/locales"),
    toolchain_paths.SUPPORT_DIR / "locales",
    Path(__file__).resolve().parent.parent / "support" / "locales",
    Path(__file__).resolve().parent / "support" / "locales",
]

FAVICON_SRC_CANDIDATES = [
    Path("support/favicon"),
    # Not a hard-coded /opt: Windows now runs these scripts NATIVELY, with no
    # container at all, and points this at the app's bundled runtime through
    # PLANTOIR_SUPPORT_DIR. Inside the container the default is still /opt/support.
    toolchain_paths.SUPPORT_DIR / "favicon",
    Path(__file__).resolve().parent.parent / "support" / "favicon",
    Path(__file__).resolve().parent / "support" / "favicon",
]

# What goes into quartz/static, and what Head.tsx links from every page.
# Overwriting Quartz's own icon.png is deliberate even though nothing links it
# any more: leaving it behind would ship somebody else's logo inside a
# teacher's site, findable by anything that goes looking.
FAVICON_FILES = ["favicon.ico", "icon.svg", "apple-touch-icon.png", "icon.png"]


def _find_favicon_source() -> Path | None:
    for candidate in FAVICON_SRC_CANDIDATES:
        if candidate.is_dir() and (candidate / "favicon.ico").is_file():
            return candidate
    return None


def install_favicon(output_dir: Path, content_root: Path | None = None):
    """
    Give the built site Plantoir's icon instead of Quartz's.

    Quartz ships `quartz/static/icon.png` — its own logo — and its Head links
    that as the favicon, so every site a teacher published wore the Quartz mark
    in the browser tab. The replacement set is drawn from the app icon by
    scripts/brand_images.py and baked into the image at /opt/support/favicon.

    Two destinations, and the second one is not redundant:

      * `quartz/static/` is what the Static emitter copies to `public/static/`,
        and what the <link> tags in Head.tsx point at. That covers every
        browser that reads the page.
      * `content/favicon.ico` is how the site gets a favicon at its ROOT.
        Quartz's Assets emitter copies non-Markdown files out of content/
        into public/ unchanged, and it is the only route there — the Static
        emitter can write nothing above public/static/. The root copy is what
        answers the implicit GET /favicon.ico that feed readers, link
        unfurlers and older browsers make without reading the page at all.

    Runs on every build rather than only on a full rebuild, so a course folder
    built before this existed picks the icon up next time it is previewed.
    """
    src = _find_favicon_source()
    if src is None:
        print("ℹ️ Favicon set not found — leaving Quartz's own icon in place.")
        return

    static_dir = output_dir / "quartz" / "static"
    copied = 0
    try:
        static_dir.mkdir(parents=True, exist_ok=True)
        for name in FAVICON_FILES:
            source_file = src / name
            if not source_file.is_file():
                continue
            shutil.copy2(source_file, static_dir / name)
            copied += 1
    except Exception as e:
        print(f"⚠️ Could not install the site icon: {e}")
        return

    if content_root is not None:
        try:
            shutil.copy2(src / "favicon.ico", content_root / "favicon.ico")
        except Exception as e:
            print(f"⚠️ Could not place favicon.ico at the site root: {e}")

    print(f"🌱 Installed the Plantoir site icon ({copied} file(s) → quartz/static).")


def install_locales(output_dir: Path):
    target = output_dir / "quartz" / "i18n" / "locales"
    src = None
    for p in LOCALES_SRC_CANDIDATES:
        if p.exists() and p.is_dir():
            src = p
            break
    if src is None:
        print("ℹ️ Locales folder not found — leaving Quartz default locales.")
        return
    try:
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copytree(src, target, dirs_exist_ok=True)
        try:
            rel = target.relative_to(output_dir)
        except Exception:
            rel = target
        print(f"✅ Installed custom locales → {rel}")
    except Exception as e:
        print(f"❌ Failed to install custom locales: {e}")


# --- NEW: helper to generate timestamp string in desired format --------------
def _current_created_timestamp() -> str:
    """
    Returns current timestamp like: 2025-08-10T12:30:24.000-0400
    Uses America/Toronto when available, otherwise system local time.
    """
    ts = None
    try:
        # Prefer explicit TZ when tzdata is available
        from zoneinfo import ZoneInfo  # Python 3.11+
        ts = datetime.now(ZoneInfo("America/Toronto"))
    except Exception:
        ts = datetime.now().astimezone()
    # Build string with fixed millisecond precision ".000" (as requested)
    return ts.strftime("%Y-%m-%dT%H:%M:%S") + ".000" + ts.strftime("%z")
# ---------------------------------------------------------------------------


# === Non-class pages 'created' synchronization helpers ====================
def _is_in_curriculum_folder(relative_path: Path, declared_folders: list) -> bool:
    """
    True for a curriculum page, by the apps' own rule
    (`contracts/shared-rules.json` -> `curriculumRules.isCurriculumPage`): its
    first folder is one the course declares, in any letter case, or any of its
    folders is named for the curriculum. The file's own name never counts.

    `relative_path` is the page's place in the build's copy, where a section's
    own folders sit beside the shared ones, so no section folder comes first.
    """
    folders = []
    for name in relative_path.parts[:-1]:
        folders.append(unicodedata.normalize("NFC", name).lower())
    if not folders:
        return False
    for declared in declared_folders:
        if folders[0] == unicodedata.normalize("NFC", declared).lower():
            return True
    for folder in folders:
        if "curriculum" in folder:
            return True
    return False

def _fix_tz_colon(s: str) -> str:
    # Turn trailing +HHMM/-HHMM into +HH:MM/-HH:MM for fromisoformat
    return re.sub(r'([+-]\d{2})(\d{2})$', r'\1:\2', s)

def _parse_created_value(val) -> datetime | None:
    """
    Parse a frontmatter 'created' value into an aware datetime (best-effort).
    Supports:
      - 2025-08-10
      - 2025-08-10T12:34
      - 2025-08-10T12:34:56
      - 2025-08-10 12:34:56
      - 2025-08-10T12:34:56.000-0400 (no colon offset)
      - 2025-08-10T12:34:56.000-04:00
      - 2025-08-10T12:34:56Z
      - a plain `2025-08-10` that YAML has already read as a DATE — what
        Obsidian's Date property writes. It counts as midnight in Toronto.
        Until 2026-09-25 it was read as no date at all, so a class dated
        this way dated nothing, and a page it linked took a LATER class's
        date (measured: Day 2's 09-24 instead of Day 1's 09-10).
    Naive datetimes are assumed in America/Toronto.
    """
    if isinstance(val, datetime):
        dt = val
    elif isinstance(val, date):
        dt = datetime(val.year, val.month, val.day)
    elif isinstance(val, str):
        s = val.strip()
        if not s:
            return None
        # Handle Zulu
        if s.endswith("Z") or s.endswith("z"):
            s = s[:-1] + "+00:00"
        # Fix timezone offset without colon
        s = _fix_tz_colon(s)
        # Try fromisoformat
        try:
            dt = datetime.fromisoformat(s)
        except Exception:
            # Try a few common patterns
            fmts = [
                "%Y-%m-%d",
                "%Y-%m-%d %H:%M",
                "%Y-%m-%d %H:%M:%S",
                "%Y-%m-%dT%H:%M",
                "%Y-%m-%dT%H:%M:%S",
                "%Y-%m-%dT%H:%M:%S.%f",
            ]
            dt = None
            for fmt in fmts:
                try:
                    dt = datetime.strptime(s, fmt)
                    break
                except Exception:
                    continue
            if dt is None:
                return None
    else:
        return None

    # Ensure timezone-aware
    try:
        from zoneinfo import ZoneInfo
        if dt.tzinfo is None:
            dt = dt.replace(tzinfo=ZoneInfo("America/Toronto"))
    except Exception:
        if dt.tzinfo is None:
            dt = dt.astimezone()
    return dt

def _format_created_timestamp_from_dt(dt: datetime) -> str:
    """
    Format a datetime using the same canonical style as _current_created_timestamp(),
    always emitting no-colon offset and fixed '.000' milliseconds, in America/Toronto.
    """
    try:
        from zoneinfo import ZoneInfo
        dt = dt.astimezone(ZoneInfo("America/Toronto"))
    except Exception:
        if dt.tzinfo is None:
            dt = dt.astimezone()
    return dt.strftime("%Y-%m-%dT%H:%M:%S") + ".000" + dt.strftime("%z")

# ---------------------------------------------------------------------------
# What THIS build's course calls a unit
# ---------------------------------------------------------------------------
#
# The rule itself — the default, the regexes, and the rewrite used when a new
# course is poured — lives in `class_pages.py`, because `setup_course.py` needs
# it too and long before any build. What lives here is this build's ANSWER.
#
# Held at module level rather than threaded through six functions because this
# script builds exactly one section of one course per process, so there is only
# ever one answer. `set_unit_word` is called once, from `build_section_site`,
# as soon as the configuration has been read.

DEFAULT_UNIT_WORD = class_pages.DEFAULT_UNIT_WORD

_unit_word = DEFAULT_UNIT_WORD

# The SHAPE of this build's class-page names — "<word> 2, Day 3" or, for a
# club, "<word> 3" (#267). Set beside the word, for the same reason.
_class_page_scheme = class_pages.UNIT_DAY_SCHEME


def set_unit_word(word) -> str:
    """Records what this build's course calls a unit, and returns it."""
    global _unit_word
    _unit_word = class_pages._cleaned(word)
    return _unit_word


def set_class_page_scheme(scheme) -> str:
    """Records the shape this build's class pages take, and returns it."""
    global _class_page_scheme
    _class_page_scheme = class_pages._cleaned_scheme(scheme)
    return _class_page_scheme


def unit_word() -> str:
    """What this build's course calls a unit."""
    return _unit_word


def unit_word_from_config(config: dict) -> str:
    """The course's word, defaulting the way an absent key must."""
    return class_pages.word_from_config(config)


def class_page_pattern(word: str | None = None) -> str:
    """This build's class-page pattern, or one for a word given outright."""
    return class_pages.class_page_pattern(word if word is not None else _unit_word, _class_page_scheme)


def first_class_pattern(word: str | None = None) -> str:
    """This build's first-class-of-the-year pattern."""
    return class_pages.first_class_pattern(word if word is not None else _unit_word, _class_page_scheme)


def _is_class_page(path: Path, title: str | None = None, word: str | None = None) -> bool:
    """
    True if the file represents a class page (e.g., 'Unit 1, Day 1.md' or titled 'Unit 1, Day 1').
    Folder index files ('index.md'), Key Links, Curriculum Coverage, and other non-class files are never class pages.

    `word` defaults to whatever this build's course calls it — see
    `set_unit_word`. A course that says "Module" names its pages
    "Module 2, Day 3", and a check still looking for "Unit" would decide the
    course teaches nothing at all: the coverage map would fall back to counting
    every published page, which is a wrong map that reports success.
    """
    if path.name.lower() in ("index.md", "key links.md") or _is_coverage_page_name(path.name):
        return False
    pattern = class_page_pattern(word)
    stem = path.stem.strip()
    if re.match(pattern, stem, re.IGNORECASE):
        return True
    if title:
        trimmed_title = title.strip()
        if re.match(pattern, trimmed_title, re.IGNORECASE):
            return True
    return False

def _find_first_class_created(content_root: Path) -> datetime | None:
    """
    Find the frontmatter 'created' datetime of the first class of the year (Unit 1, Day 1).
    If Unit 1, Day 1 is not found or has no valid created date, falls back to the earliest
    dated class page, or the earliest dated markdown page in content_root.
    """
    first_class_unit1_day1_dt = None
    earliest_class_dt = None
    earliest_any_dt = None

    for root, dirs, files in os.walk(content_root):
        for name in files:
            if not name.lower().endswith(".md"):
                continue
            fp = Path(root) / name
            try:
                post = frontmatter.load(fp)
            except Exception:
                continue

            raw = post.get("created")
            dt = _parse_created_value(raw)
            if dt is None:
                continue

            if (earliest_any_dt is None) or (dt < earliest_any_dt):
                earliest_any_dt = dt

            title = str(post.get("title") or "")
            is_class = _is_class_page(fp, title)
            if is_class:
                if (earliest_class_dt is None) or (dt < earliest_class_dt):
                    earliest_class_dt = dt

                stem = fp.stem.strip()
                first_class = first_class_pattern()
                if re.match(first_class, stem, re.IGNORECASE) or \
                   re.match(first_class, title.strip(), re.IGNORECASE):
                    first_class_unit1_day1_dt = dt

    if first_class_unit1_day1_dt is not None:
        return first_class_unit1_day1_dt
    if earliest_class_dt is not None:
        return earliest_class_dt
    return earliest_any_dt

def _extract_wikilink_targets(text: str) -> set[str]:
    """Extract all normalized wikilink target names from markdown text, excluding links inside code and index/meta links."""
    # A link whose [[ starts inside code - a fence of either character, a
    # fence inside a callout, an inline span of any length, across the lines
    # of a paragraph - is an example, not a link (#313). The mask comes from
    # markdown_code, the one definition every reader here shares:
    # contracts/shared-rules.json -> readingALink.whatIsCode. Until #313 this
    # stripped ``` fences and one-line spans with two regexes, which missed
    # ~~~ fences, multi-line spans and a ``` held inside ````.
    # Heading BEFORE alias, the order Quartz and Obsidian write them in:
    # [[Page#Heading|words]] and [[Page#Heading\|words]] (the backslash is how
    # an alias pipe is escaped inside a table) are links to Page. Until #294
    # the alias group came first, so neither shape matched at all. Now such a
    # link is followed by both date passes: a page a visible, dated class
    # links to that way takes its class's date (site and the teacher's file,
    # _date_pages_from_their_classes), and a page reached that way only from
    # a hidden or undated class, or only through another page, is no longer
    # reset to the first class's date on the site (_sync_non_class_pages_created
    # writes the build's copy only) and keeps its own. The mac app's re-date,
    # whose target stops at '#', already read it as a link; now the two agree.
    # documentation/05-build-pipeline.md -> "Which shapes are links".
    # The lazy target plus '\\?\|' keeps the '\|' backslash off the name,
    # and the rstrip below stays as a second guard. Shared contract:
    # contracts/shared-rules.json -> readingALink.
    # The heading stops at '[' (#314), as Quartz's own wikilinkRegex does: a
    # stray "[[" followed by a heading would otherwise run on through the
    # next real link's name and swallow it. (The name still crosses '[', so
    # a stray "[[" with no '#' before the next link still can; not widened.)
    # Measured 0 change over all of support/.
    link_pattern = re.compile(r"!?\[\[([^\]|#]+?)(?:#[^\[\]|]*)?(?:\\?\|[^\]]*)?\]\]")
    targets = set()
    for match in markdown_code.matches_outside_code(link_pattern, text):
        target = match.group(1).strip().rstrip("\\")
        if not target:
            continue
        stem = target.split("/")[-1].strip()
        if stem.lower().endswith(".md"):
            stem = stem[:-3].strip()
        stem_lower = stem.lower()
        if stem_lower in ("index", "key links") or _is_coverage_page_name(stem_lower):
            continue
        if stem:
            targets.add(stem_lower)
        norm_path = target.lower()
        if norm_path.endswith(".md"):
            norm_path = norm_path[:-3].strip()
        if norm_path:
            targets.add(norm_path)
    return targets

# Pages a link can never land on: a folder's own index, Key Links, and every
# curriculum coverage map this build writes (#128: one per curriculum folder,
# so the names are the build's own titles rather than one literal). A class
# does not "bring" them, whatever it links to.
_STRUCTURAL_PAGE_NAMES = ("index.md", "key links.md")


def _is_structural_page_name(file_name: str) -> bool:
    """A folder's index, Key Links, or one of this build's coverage maps."""
    return file_name.lower() in _STRUCTURAL_PAGE_NAMES or _is_coverage_page_name(file_name)


def _read_pages_for_linking(content_root: Path):
    """
    Every page in content_root, with the two lookups a wikilink is resolved
    through: by its path relative to content_root, and by its bare stem.

    Shared by `_find_class_reachable_pages` and `_date_pages_from_their_classes`
    so that "which page does this link land on?" has ONE answer in the build.
    The two passes ask different questions of it: the first leaves alone every
    page a class reaches, directly or through other pages; the second dates
    only the pages a class links to DIRECTLY — so a page reached only through
    another keeps its own date, in both.
    """
    pages_by_stem: dict[str, list[Path]] = {}
    pages_by_rel: dict[str, Path] = {}
    all_pages: dict[Path, "frontmatter.Post"] = {}

    for root, dirs, files in os.walk(content_root):
        for name in files:
            if not name.lower().endswith(".md"):
                continue
            fp = Path(root) / name
            try:
                post = frontmatter.load(fp)
                all_pages[fp] = post
            except Exception:
                continue

            stem_lower = fp.stem.lower()
            if not _is_structural_page_name(name):
                pages_by_stem.setdefault(stem_lower, []).append(fp)
            try:
                rel = fp.relative_to(content_root).as_posix().lower()
                if rel.endswith(".md"):
                    rel = rel[:-3]
                pages_by_rel[rel] = fp
            except Exception:
                pass

    return all_pages, pages_by_stem, pages_by_rel


def _pages_a_page_links_to(post, pages_by_stem, pages_by_rel) -> list[Path]:
    """
    The pages one page's wikilinks resolve to, by relative path and by stem —
    never a structural page and never a class page, so a walk built on this
    stops AT a class rather than continuing through it (#173).
    """
    linked: list[Path] = []
    for target in _extract_wikilink_targets(post.content):
        matched_paths = []
        if target in pages_by_rel:
            matched_paths.append(pages_by_rel[target])
        if target in pages_by_stem:
            matched_paths.extend(pages_by_stem[target])

        for target_fp in matched_paths:
            if _is_structural_page_name(target_fp.name) or _is_class_page(target_fp):
                continue
            if target_fp not in linked:
                linked.append(target_fp)
    return linked


# The two Markdown-style link shapes, each read by ONE pattern: the plain
# destination refuses one opening with "<", which is the angle-bracket shape's
# (#97). The same two patterns the mac's FolderPathRewriter uses.
_MARKDOWN_PAGE_LINK = re.compile(r"\]\((?!<)([^)\s]+)")
_ANGLE_BRACKETED_PAGE_LINK = re.compile(r"\]\(<([^<>\r\n]+)(?=>)")
_WIKILINK_AS_WRITTEN = re.compile(r"!?\[\[([^\]|#]+?)(?:#[^\[\]|]*)?(?:\\?\|[^\]]*)?\]\]")
_HAS_A_SCHEME = re.compile(r"^[A-Za-z][A-Za-z0-9+.\-]*:")
_AN_INVALID_ESCAPE = re.compile(r"%(?![0-9A-Fa-f]{2})")


def _page_named_by_destination(destination: str):
    """What a Markdown destination names as a page, decoded, or None when it
    names nothing in the course: a scheme, `//`, or only a `#heading`."""
    text = destination.strip()
    if not text or text.startswith("#") or text.startswith("//") or _HAS_A_SCHEME.match(text):
        return None
    for separator in ("#", "?"):
        text = text.split(separator, 1)[0]
    # The raw text when it does not decode, as a whole: a `%` not followed by
    # two hex digits, or escapes that are not UTF-8, keep the destination as
    # written. The same answer Swift's `removingPercentEncoding` gives (nil,
    # and the mac keeps the raw text), which `unquote` alone does not — it
    # decodes the valid escapes around an invalid one (review N7).
    if not _AN_INVALID_ESCAPE.search(text):
        try:
            text = urllib.parse.unquote(text, errors="strict")
        except UnicodeDecodeError:
            pass
    text = text.strip()
    return text or None


def _links_as_written_in_order(text: str) -> list:
    """
    Every link on a page, in page order, as written: each wikilink's name
    (links and embeds alike) and each Markdown-style link's destination in
    either shape, decoded. All three go through the one mask, code and %%
    comments (`markdown_code.not_a_link_ranges`, #313 and #331). The mac's
    `AssistSectionGraph.everyLinkAsWritten` is the same reading
    (`followingLinks.markdownStyleLinks`).
    """
    mask = markdown_code.not_a_link_ranges(text)
    located = []
    for match in markdown_code.matches_outside_code(_WIKILINK_AS_WRITTEN, text, mask):
        located.append((match.start(), match.group(1).strip().rstrip("\\")))
    for pattern in (_MARKDOWN_PAGE_LINK, _ANGLE_BRACKETED_PAGE_LINK):
        for match in markdown_code.matches_outside_code(pattern, text, mask):
            name = _page_named_by_destination(match.group(1))
            if name:
                located.append((match.start(), name))
    located.sort(key=lambda entry: entry[0])
    names = []
    for _, name in located:
        names.append(name)
    return names


def _links_into_hidden_pages(content_root: Path) -> list:
    """
    Every link on a page students can see that leads to a page they cannot
    (#333; `siteHealth.linksIntoHiddenPages` in contracts/shared-rules.json),
    as [{"from": ..., "to": ...}], each pair once, in page order. Names are
    places in the course folder without .md: never anything written on a page.

    A target is resolved by its path first, then by its name. When a name
    belongs to several pages it is listed only if EVERY one of them is hidden:
    which of two same-named pages Quartz picks is not this check's to guess,
    so it warns only when it is certain. Embeds count (a hidden page shown
    inside a visible one is the same dead end); pictures and files do not,
    since only `.md` pages are looked up; a page that does not exist is not
    listed (check_section does not list one either); and the How I Teach page
    has already been REMOVED from the content by the time this runs, so a
    link to it resolves to nothing.

    Deliberately NOT `_extract_wikilink_targets`: that drops links to index,
    Key Links and the coverage maps, returns a set with no source page, and
    reads no Markdown-style link.
    """
    all_pages, pages_by_stem, pages_by_rel = _read_pages_for_linking(content_root)
    hidden_by_page = {}
    text_by_page = {}
    for page in all_pages:
        try:
            text = page.read_text(encoding="utf-8")
        except Exception:
            continue
        text_by_page[page] = text
        hidden_by_page[page] = _is_draft(text)

    def name_of(page: Path) -> str:
        source = _vault_sources.get(page)
        if source is not None:
            return _name_in_the_course(source[0])
        relative = page.relative_to(content_root).as_posix()
        return relative[:-3] if relative.lower().endswith(".md") else relative

    listed = []
    seen_pairs = set()
    for page in sorted(text_by_page, key=lambda each: each.relative_to(content_root).as_posix()):
        if hidden_by_page[page]:
            continue
        for target in _links_as_written_in_order(text_by_page[page]):
            path_form = target.lower()
            if path_form.endswith(".md"):
                path_form = path_form[:-3].strip()
            candidates = []
            if path_form in pages_by_rel:
                candidates = [pages_by_rel[path_form]]
            else:
                stem = path_form.split("/")[-1].strip()
                candidates = list(pages_by_stem.get(stem, []))
                if not candidates and stem in pages_by_rel:
                    # A folder's own index or Key Links, named from the top.
                    candidates = [pages_by_rel[stem]]
            known = []
            for candidate in candidates:
                if candidate in hidden_by_page:
                    known.append(candidate)
            if not known:
                continue
            every_one_hidden = True
            for candidate in known:
                if not hidden_by_page[candidate]:
                    every_one_hidden = False
            if not every_one_hidden:
                continue
            pair = (name_of(page), name_of(known[0]))
            if pair in seen_pairs:
                continue
            seen_pairs.add(pair)
            listed.append({"from": pair[0], "to": pair[1]})
    return listed


# ---------------------------------------------------------------------------
# #379: the links checklist — what the section window offers to publish.
# ---------------------------------------------------------------------------
# #333's finding said "N links lead to hidden pages" in an alert nobody could
# act on. The build now also works out WHICH hidden pages publishing would
# bring back to life, and what date each would take, and writes that OFFER to
# `courses/<CODE>/.publish_state/section<N>.links-checklist.json`
# (`contracts/file-formats.json` -> `linksChecklistOffer`). The app shows it as
# a checklist and writes the pages the teacher ticks. The build itself changes
# no page's visibility: a scheduled, MCP or terminal publish goes out as it is
# (`shared-rules.json` -> `linksChecklist.unattendedPublishesAsIs`).
#
# The rule is `class-planning.json` -> `datingPagesAClassBrings.
# fromTheLinksChecklist`; its cases run in scripts/test_links_checklist.py.
# Why the build and not the app: the build is the one place every publish
# passes through (#333's own reasoning), the mac cannot run this Python
# outside the container on demand, and Windows inherits it by sharing it.

LINKS_CHECKLIST_VERSION = 1
LINKS_CHECKLIST_MARKER = "PLANTOIR_LINKS_CHECKLIST:"
VISIBLE_PAGES_FILE = ".visible-pages.json"
BUILD_ID_FILE = ".build-id"

# One id per run of build_section_site, printed on the marker line and carried
# by the offer and the visible-pages list, so a reader can tell THIS build's
# files from an earlier one's (plan review of #379, findings 11 and 14).
_this_build_id: str | None = None

# Whether this build wrote quartz/plantoir_site_files.json (#901). False
# only when the write failed: the emitter then reads no page's addresses,
# the check after the build puts back every file the pages use, and the
# teacher is told so in one line that says the site is complete
# (siteFiles.sideFile.whenMissing; 901a fix review, M1).
_side_file_written: bool = True


def _new_build_id() -> str:
    import uuid
    return datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ") + "-" + uuid.uuid4().hex[:8]


def _place_in_the_course(page: Path, content_root: Path) -> str:
    """A page's place in the course folder without .md — the same name the
    #333 finding reports. Never anything written on the page."""
    source = _vault_sources.get(page)
    if source is not None:
        return _name_in_the_course(source[0])
    relative = page.relative_to(content_root).as_posix()
    return relative[:-3] if relative.lower().endswith(".md") else relative


def _day_as_written(raw) -> str | None:
    """A `created` value as the calendar day it names, `YYYY-MM-DD`. The day as
    WRITTEN, not converted: a timestamp near midnight UTC would otherwise move
    a day in Toronto, which is the trap `_date_pages_from_their_classes`
    records. The app writes a day (`CalendarDay`), so the offer carries one."""
    if isinstance(raw, datetime):
        return raw.date().isoformat()
    if isinstance(raw, date):
        return raw.isoformat()
    if isinstance(raw, str):
        text = raw.strip()
        if re.match(r"^\d{4}-\d{2}-\d{2}", text) and _parse_created_value(text) is not None:
            return text[:10]
    return None


def _published_places(course_dir: Path, section_number: int) -> set:
    """Every place the section's published-pages record holds: the union of
    its fragments, one per destination a deploy reached
    (`file-formats.json` -> `publishedPagesRecord`). An unreadable fragment is
    skipped rather than trusted."""
    folder = course_dir / ".publish_state" / f"section{section_number}.published-pages"
    places: set = set()
    if not folder.is_dir():
        return places
    for fragment in sorted(folder.glob("*.json")):
        try:
            data = json.loads(fragment.read_text(encoding="utf-8"))
        except Exception:
            continue
        for place in data.get("places", []) or []:
            if isinstance(place, str):
                places.add(place)
    return places


def _links_checklist_offer(content_root: Path, section_number: int,
                           published_before=frozenset(), declared_folders=()) -> dict:
    """
    The offer for one section, worked out from the merged content AFTER the
    class and curriculum date passes (so a page a class links directly already
    carries its class's date). Returns {"firstClass": …, "pages": [row, …]}; the caller
    adds the course, section and build id and writes it.

    The rule, in six parts (`datingPagesAClassBrings.fromTheLinksChecklist`):
    1. From every VISIBLE, DATED class, follow links up to TWO steps. A link
       onto a class page is not entered; a hidden class is not walked from;
       the walk does not go THROUGH a folder index or Key Links.
    2. `fromAClass`: every hidden non-class page the walk reaches, claimed by
       the earliest visible class reaching it (date, then title) — except a
       page a class links DIRECTLY in the way the build's own date pass reads
       links, which the build has already dated (`datedByTheBuild`). A
       curriculum page the build has not dated from a class takes the first
       class's date, the day its site shows (#1118).
    3. `notReachedByAClass`: every other hidden non-class page — dated as the
       first class of the year.
    4. `class`: every hidden class page. Never dated, never ticked by default.
    5. A page in the published-pages record keeps its date; a folder index or
       Key Links is never dated.
    6. Only a page that a page students can SEE links is offered, in any group
       (#991): one that only hidden pages link is left out, so `dependsOn`
       is always empty.
    Ticked by default: every non-class row, except one that a HIDDEN class
    links directly while no visible class does (director's ruling on Q1 and
    plan-review finding 5): that page is the later class's material and
    comes with it.
    """
    all_pages, pages_by_stem, pages_by_rel = _read_pages_for_linking(content_root)
    text_by_page = {}
    hidden = {}
    for page in all_pages:
        try:
            text = page.read_text(encoding="utf-8")
        except Exception:
            continue
        text_by_page[page] = text
        hidden[page] = _is_draft(text)

    def title_of(page: Path) -> str:
        post = all_pages.get(page)
        value = str(post.get("title") or "").strip() if post is not None else ""
        return value or page.stem.strip()

    is_class = {}
    for page in text_by_page:
        is_class[page] = _is_class_page(page, title_of(page))

    def is_structural(page: Path) -> bool:
        return _is_structural_page_name(page.name)

    def resolve(target: str):
        """The page a link lands on, the finding's way: path first, then
        name; a name several pages share lands on a hidden one only when
        EVERY one of them is hidden."""
        path_form = target.lower()
        if path_form.endswith(".md"):
            path_form = path_form[:-3].strip()
        if path_form in pages_by_rel:
            candidates = [pages_by_rel[path_form]]
        else:
            stem = path_form.split("/")[-1].strip()
            candidates = list(pages_by_stem.get(stem, []))
            if not candidates and stem in pages_by_rel:
                candidates = [pages_by_rel[stem]]
        known = []
        for candidate in candidates:
            if candidate in hidden:
                known.append(candidate)
        if not known:
            return None
        for candidate in known:
            if not hidden[candidate]:
                return candidate
        return known[0]

    links_cache = {}

    def links_of(page: Path) -> list:
        if page in links_cache:
            return links_cache[page]
        found = []
        for target in _links_as_written_in_order(text_by_page.get(page, "")):
            landed = resolve(target)
            if landed is None or landed == page or landed in found:
                continue
            found.append(landed)
        links_cache[page] = found
        return found

    def date_of(page: Path):
        post = all_pages.get(page)
        raw = post.get("created") if post is not None else None
        return raw, _parse_created_value(raw)

    # The classes, visible and dated first (earliest, then title), the way the
    # build's own date pass orders them.
    dated_classes = []
    visible_classes = []
    hidden_classes = []
    for page in text_by_page:
        if not is_class[page]:
            continue
        raw, parsed = date_of(page)
        if hidden[page]:
            hidden_classes.append((parsed, title_of(page).lower(), page))
            continue
        visible_classes.append(page)
        if parsed is not None:
            dated_classes.append((parsed, title_of(page).lower(), page, raw))
    dated_classes.sort(key=lambda entry: (entry[0], entry[1]))
    far_future = datetime.max.replace(tzinfo=timezone.utc)
    hidden_classes.sort(key=lambda entry: (entry[0] or far_future, entry[1]))

    # What the BUILD's date pass dates: its own link reader, its own claim.
    dated_by_the_build = _first_linking_classes(
        all_pages, pages_by_stem, pages_by_rel, [entry[2] for entry in dated_classes])

    # 1–2: the two-step walk.
    direct_claim = {}
    step_two_claim = {}
    for _, _, class_page, _ in dated_classes:
        for first in links_of(class_page):
            if is_class[first]:
                continue
            direct_claim.setdefault(first, class_page)
            if is_structural(first):
                continue
            for second in links_of(first):
                if is_class[second]:
                    continue
                step_two_claim.setdefault(second, class_page)

    # Every hidden page a page students can see links (#991): these and no
    # others are offered. A page only another hidden page links is no dead
    # link for a student; it joins the list once the page linking it shows.
    linked_from_a_visible_page = set()
    for page in text_by_page:
        if hidden[page]:
            continue
        for landed in links_of(page):
            if hidden[landed]:
                linked_from_a_visible_page.add(landed)

    # 2: used by a class; 3: every other one; 4: the hidden classes.
    from_a_class = []
    not_reached = []
    class_rows = []
    for page in text_by_page:
        if page not in linked_from_a_visible_page:
            continue
        if is_class[page]:
            class_rows.append(page)
        elif page in direct_claim or page in step_two_claim:
            from_a_class.append(page)
        else:
            not_reached.append(page)

    # Which classes link each page directly — for "first used in" and the
    # ticking rule.
    visible_class_links = set()
    for class_page in visible_classes:
        for landed in links_of(class_page):
            visible_class_links.add(landed)
    first_hidden_class_linking = {}
    for _, _, class_page in hidden_classes:
        for landed in links_of(class_page):
            first_hidden_class_linking.setdefault(landed, class_page)

    # Who links each offered page, visible pages first.
    offered = linked_from_a_visible_page
    linked_from = {}
    for page in sorted(text_by_page, key=lambda each: (hidden[each], _place_in_the_course(each, content_root))):
        if hidden[page] and page not in offered:
            continue
        for landed in links_of(page):
            if landed in offered:
                linked_from.setdefault(landed, []).append(_place_in_the_course(page, content_root))

    # The first class of the year, the way `_find_first_class_created` finds
    # it: the first-class pattern if it is dated, else the earliest class.
    first_class_page = None
    first_class_raw = None
    earliest = None
    for page in text_by_page:
        if not is_class[page]:
            continue
        raw, parsed = date_of(page)
        if parsed is None:
            continue
        if re.match(first_class_pattern(), page.stem.strip(), re.IGNORECASE) or \
                re.match(first_class_pattern(), title_of(page), re.IGNORECASE):
            first_class_page, first_class_raw = page, raw
            break
        if earliest is None or (parsed, title_of(page).lower()) < earliest[0]:
            earliest = ((parsed, title_of(page).lower()), page, raw)
    if first_class_page is None and earliest is not None:
        first_class_page, first_class_raw = earliest[1], earliest[2]
    first_class_day = _day_as_written(first_class_raw) if first_class_page is not None else None

    def row(page: Path, group: str) -> dict:
        place = _place_in_the_course(page, content_root)
        entry = {"place": place, "title": title_of(page), "group": group, "ticked": True,
                 "step": None, "claimedBy": None, "date": None, "why": None,
                 "firstUsedIn": None, "linkedFrom": (linked_from.get(page) or [])[:10],
                 "dependsOn": []}
        if group == "class":
            entry["ticked"] = False
            entry["why"] = "classNeverDated"
            return entry
        if page not in visible_class_links and page in first_hidden_class_linking:
            entry["ticked"] = False
            entry["firstUsedIn"] = _place_in_the_course(first_hidden_class_linking[page], content_root)
        if group == "fromAClass":
            if page in direct_claim:
                entry["step"] = 1
                claimant = dated_by_the_build.get(page, direct_claim[page])
            else:
                entry["step"] = 2
                claimant = step_two_claim[page]
            entry["claimedBy"] = _place_in_the_course(claimant, content_root)
        if is_structural(page):
            entry["why"] = "structuralNeverDated"
        elif group == "fromAClass" and page in dated_by_the_build:
            entry["why"] = "datedByTheBuild"
        elif place in published_before:
            entry["why"] = "keepsItsDate"
        elif group == "fromAClass" and not _is_in_curriculum_folder(
                page.relative_to(content_root), declared_folders):
            entry["why"] = "dated"
            entry["date"] = _day_as_written(date_of(claimant)[0])
        elif first_class_day is not None:
            entry["why"] = "datedAsTheFirstClass"
            entry["date"] = first_class_day
        else:
            entry["why"] = "noClassToDateFrom"
        return entry

    def claim_order(page: Path):
        claimant = direct_claim.get(page) or step_two_claim.get(page)
        parsed = date_of(claimant)[1] if claimant is not None else None
        return (parsed or far_future, title_of(claimant).lower() if claimant else "",
                _place_in_the_course(page, content_root))

    rows = []
    for page in sorted(from_a_class, key=claim_order):
        rows.append(row(page, "fromAClass"))
    for page in sorted(not_reached, key=lambda each: _place_in_the_course(each, content_root)):
        rows.append(row(page, "notReachedByAClass"))
    class_order = {}
    for position, (_, _, class_page) in enumerate(hidden_classes):
        class_order[class_page] = position
    for page in sorted(class_rows, key=lambda each: class_order.get(each, 0)):
        rows.append(row(page, "class"))

    first_class = None
    if first_class_page is not None:
        first_class = {"place": _place_in_the_course(first_class_page, content_root),
                       "date": first_class_day}
    return {"firstClass": first_class, "pages": rows}


def _links_checklist_path(course_dir: Path, section_number: int) -> Path:
    return course_dir / ".publish_state" / f"section{section_number}.links-checklist.json"


def _write_json_atomically(path: Path, data: dict) -> None:
    """A hidden temporary beside the file, then a rename, so a reader never
    meets half a file."""
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.parent / f".{path.name}.{os.getpid()}.tmp"
    with open(temporary, "w", encoding="utf-8") as handle:
        json.dump(data, handle, ensure_ascii=False, indent=1)
        handle.write("\n")
    os.replace(temporary, path)


def _offer_the_links_checklist(content_root: Path, course_dir: Path, course_code: str,
                               section_number: int, frozen: bool, build_id: str | None,
                               printer=print, declared_folders=()) -> dict | None:
    """
    Writes this section's offer, or removes it when there is nothing to offer
    — so a dead link fixed in Obsidian stops being offered — and prints one
    marker line the app matches to the build it watched. A course kept for
    reference (or one whose settings cannot say) gets no offer: last year's
    course is frozen, and the finding is a row on the Problems tab alone.
    Never fails a build: the offer is a convenience on top of a finding that
    has already been announced.
    """
    path = _links_checklist_path(course_dir, section_number)
    try:
        if frozen:
            if path.exists():
                path.unlink()
            return None
        offer = _links_checklist_offer(content_root, section_number,
                                       _published_places(course_dir, section_number),
                                       declared_folders)
        if not offer["pages"]:
            if path.exists():
                path.unlink()
            document = None
        else:
            document = {"version": LINKS_CHECKLIST_VERSION, "course": course_code,
                        "section": section_number, "buildId": build_id,
                        "builtAt": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
                        "firstClass": offer["firstClass"], "pages": offer["pages"]}
            _write_json_atomically(path, document)
    except Exception as error:
        printer(f"⚠️  Could not work out which hidden pages to offer to publish: {error}")
        return None
    ticked = 0
    count = 0
    if document is not None:
        count = len(document["pages"])
        for entry in document["pages"]:
            if entry["ticked"]:
                ticked += 1
    printer(LINKS_CHECKLIST_MARKER + " " + json.dumps(
        {"course": course_code, "section": section_number, "buildId": build_id,
         "pages": count, "ticked": ticked}))
    return document


def _visible_places(content_root: Path) -> list:
    """Every page this build shows students, by its place in the course
    folder: the build's own hide rule, over the content after the How I Teach
    sweep and the #246 hiding, so a page the build removed is never listed."""
    places = []
    for page in sorted(content_root.rglob("*.md")):
        try:
            text = page.read_text(encoding="utf-8")
        except Exception:
            continue
        if _is_draft(text):
            continue
        places.append(_place_in_the_course(page, content_root))
    return places


def _note_the_build_id(host_output_dir: Path, build_id: str) -> None:
    """Written as a build STARTS, preview or not: the id of the build the
    site in this folder belongs to, or is about to. `deploy.py` records the
    visible-pages list only when its id matches this one."""
    try:
        host_output_dir.mkdir(parents=True, exist_ok=True)
        (host_output_dir / BUILD_ID_FILE).write_text(build_id + "\n", encoding="utf-8")
    except OSError as error:
        print(f"⚠️  Could not note which build this is: {error}")


def _write_visible_places(host_output_dir: Path, places: list, build_id: str,
                          course_code: str, section_number: int) -> None:
    """The pages a published copy of THIS build shows, written only after the
    site was built and mirrored — never before, or a build that failed half
    way would leave a list the site does not match (plan review, finding 11).
    Outside `public/`, so no deploy uploads it."""
    try:
        _write_json_atomically(host_output_dir / VISIBLE_PAGES_FILE, {
            "version": 1, "course": course_code, "section": section_number,
            "buildId": build_id, "places": places})
    except OSError as error:
        print(f"⚠️  Could not note which pages this site shows: {error}")


# === #518: which file in the course folder each page of the site came from ===
# Open in Obsidian, pressed while a section's preview is showing, opens the
# file behind the page on screen. The app knows the page's ADDRESS; only the
# build knows which file it was made from (a per-section page that replaced a
# shared one, a folder's `_index`, a name Quartz slugged), so the build writes
# the answer down, in both modes - a preview never reaches the publish branch
# that writes the visible-pages list - and both apps read the same file.
# `contracts/file-formats.json` -> `pageSourcesList` is the format;
# `contracts/shared-rules.json` -> `obsidianOpensThePreviewedPage` is how the
# app reads it. Outside `public/`, so no deploy uploads it.

PAGE_SOURCES_FILE = ".page-sources.json"
PAGE_SOURCES_VERSION = 1


def page_slug_as_quartz_serves(relative: Path) -> str | None:
    """
    The address below the site's root that Quartz serves this content file
    at, or None when Quartz does not make a page of it.

    Quartz 4.5.0 makes pages of `.md` files only, matched exactly (a `.MD`
    file is not a page: build.ts globs `**/*.md`), and its `slugifyFilePath`
    treats a last segment `_index` as `index` - the two places measured
    (2026-10-21, 38 names) where `_quartz_page_slug` alone disagreed with it.
    """
    if not relative.name.endswith(".md"):
        return None
    slug = _quartz_page_slug(relative)
    if slug == "_index":
        return "index"
    if slug.endswith("/_index"):
        return slug[:-len("_index")] + "index"
    return slug


def _body_without_settings(text: str) -> str:
    """A page's text below its settings block, or all of it when it has none."""
    lines = text.replace("\r\n", "\n").split("\n")
    if not lines or lines[0].strip() != "---":
        return text
    for index in range(1, len(lines)):
        if _is_frontmatter_fence(lines[index]):
            return "\n".join(lines[index + 1:])
    return text


def _front_page_embed_source(section_index: Path, content_root: Path,
                             course_dir: Path) -> tuple[str, bool] | None:
    """
    Russell's ruling on #518 (2026-10-23): when the section's front page is
    ONLY a single `![[...]]` line below its settings, Open in Obsidian opens
    the class page it shows rather than the one-line front page. The page is
    named the way the build's own date pass reads the line
    (`_class_embed_target`); a name that matches no page, or more than one,
    leaves the front page itself, because guessing would open the wrong file.
    Read from the TEACHER's file, not the build's copy, which the build gives
    a title and may give the section marker.

    Answers the class page's file and whether students are kept from IT -
    the front page can be visible while the class it embeds is hidden, and
    the trail says "(hidden from students)" of the file that opens (ruling
    4), so `showsHidden` is that class's own flag, never the front page's.
    """
    try:
        text = section_index.read_text(encoding=page_visibility.PAGE_ENCODING)
    except Exception:
        return None
    lines = []
    for line in _body_without_settings(text).split("\n"):
        if line.strip():
            lines.append(line)
    if len(lines) != 1:
        return None
    target = _class_embed_target(lines[0])
    if target is None:
        return None
    matches = []
    for page in content_root.rglob("*.md"):
        if page.name.endswith(".md") and page.stem.lower() == target:
            matches.append(page)
    if len(matches) != 1:
        return None
    source = _vault_relative_source(matches[0], course_dir, content_root)
    if source is None:
        return None
    try:
        hidden = _is_draft(matches[0].read_text(encoding="utf-8"))
    except Exception:
        hidden = False
    return source, hidden


def _vault_relative_source(copied: Path, course_dir: Path,
                           content_root: Path | None = None) -> str | None:
    """The file `copied` came from, as a POSIX path below the course folder -
    or None when the build made it, the file is gone, or it is not in the
    course folder.

    Read straight from the build's record. Until #678 the per-section folder
    copy credited every file under a folder that is both shared and
    per-section to the section, and this function corrected it for its own
    list; the record is right at the source now
    (`copy_the_per_section_folders`), so every reader of it gets the shared
    file. A regression now shows as a page missing from the list, which
    test_page_sources.py fails on, rather than being quietly put right here.
    `content_root` is no longer read; it is kept so the callers stay as
    they are."""
    found = _vault_sources.get(copied)
    if found is None:
        return None
    source, _is_section_page = found
    if not source.is_file():
        return None
    try:
        return source.resolve().relative_to(course_dir.resolve()).as_posix()
    except (ValueError, OSError):
        return None


def page_sources(content_root: Path, course_dir: Path, course_code: str,
                 section_number: int, build_id: str | None) -> dict:
    """
    This build's address -> file list (`pageSourcesList`): for every page
    Quartz will serve, the file in the course folder it came from, and
    whether students see it. An address two files both slug to is listed as
    `collided` with no file, so the app can say why it opened the section
    instead; a page the build made itself (My Progress, a coverage map) is
    not listed at all.
    """
    candidates = {}
    for page in sorted(content_root.rglob("*.md")):
        slug = page_slug_as_quartz_serves(page.relative_to(content_root))
        if slug is None:
            continue
        candidates.setdefault(slug, []).append(page)
    pages = {}
    for slug in sorted(candidates):
        found = candidates[slug]
        if len(found) > 1:
            pages[slug] = {"collided": True}
            continue
        source = _vault_relative_source(found[0], course_dir, content_root)
        if source is None:
            continue
        try:
            hidden = _is_draft(found[0].read_text(encoding="utf-8"))
        except Exception:
            hidden = False
        entry = {"source": source, "hidden": hidden}
        if slug == "index":
            section_index = course_dir / source
            shown = _front_page_embed_source(section_index, content_root, course_dir)
            if shown is not None:
                entry["shows"] = shown[0]
                entry["showsHidden"] = shown[1]
        pages[slug] = entry
    return {"version": PAGE_SOURCES_VERSION, "course": course_code,
            "section": section_number, "buildId": build_id, "pages": pages}


def _write_page_sources(host_output_dir: Path, content_root: Path, course_dir: Path,
                        course_code: str, section_number: int,
                        build_id: str | None) -> None:
    """Written immediately before Quartz runs, after every pass that adds,
    removes or renames a page, in a preview and a publish alike. Never fails
    a build: without the list the app opens the section, as it always did."""
    try:
        _write_json_atomically(host_output_dir / PAGE_SOURCES_FILE, page_sources(
            content_root, course_dir, course_code, section_number, build_id))
    except Exception as error:
        print(f"⚠️  Could not note which file each page came from: {error}")


def _find_class_reachable_pages(content_root: Path) -> set[Path]:
    """
    Find all pages in content_root that are reachable (directly or transitively)
    from any Unit x, Day y class page via wikilinks.
    """
    all_pages, pages_by_stem, pages_by_rel = _read_pages_for_linking(content_root)

    class_page_paths: list[Path] = []
    for fp, post in all_pages.items():
        title = str(post.get("title") or "")
        if _is_class_page(fp, title):
            class_page_paths.append(fp)

    visited: set[Path] = set(class_page_paths)
    queue: list[Path] = list(class_page_paths)

    while queue:
        current_fp = queue.pop(0)
        post = all_pages.get(current_fp)
        if post is None:
            continue

        for target_fp in _pages_a_page_links_to(post, pages_by_stem, pages_by_rel):
            if target_fp not in visited:
                visited.add(target_fp)
                queue.append(target_fp)

    return visited

def _sync_non_class_pages_created(content_root: Path, first_class_dt: datetime) -> tuple[int, int]:
    """
    For all non-class pages (pages not linked from a Unit x, Day y page and not themselves
    a Unit x, Day y page), update their frontmatter 'created' timestamp to first_class_dt.
    Returns (updated_count, total_non_class_count).
    """
    if first_class_dt is None:
        return (0, 0)

    reachable_from_classes = _find_class_reachable_pages(content_root)
    stamp = _format_created_timestamp_from_dt(first_class_dt)
    updated = 0
    total_non_class = 0

    for root, dirs, files in os.walk(content_root):
        for name in files:
            if not name.lower().endswith(".md"):
                continue
            fp = Path(root) / name
            try:
                post = frontmatter.load(fp)
            except Exception:
                continue

            # The root section landing page (content/index.md) is never reset to
            # the first day: it carries the date of the class its embed names,
            # which `_date_pages_from_their_classes` gives it on every build.
            if fp == content_root / "index.md":
                continue
            title = str(post.get("title") or "")
            if _is_class_page(fp, title):
                continue
            # A page a class links to directly is dated from that class
            # instead, by `_date_pages_from_their_classes`, which runs straight
            # after this. One reached only through another page keeps a date
            # of its own; without one it takes the first day of class, as its
            # neighbours do, never the day of the build (#1085 F2). A
            # curriculum page is the exception, settled last, once the pages a
            # class dates are known: `_date_curriculum_pages_no_class_brings`.
            if fp in reachable_from_classes:
                if _parse_created_value(post.get("created")) is not None:
                    continue

            total_non_class += 1
            curr_created = post.get("created")
            curr_dt = _parse_created_value(curr_created)
            if curr_dt is None or _format_created_timestamp_from_dt(curr_dt) != stamp:
                post["created"] = stamp
                try:
                    with open(fp, "w", encoding="utf-8") as f:
                        f.write(frontmatter.dumps(post))
                    updated += 1
                except Exception:
                    pass

    return (updated, total_non_class)


def _date_curriculum_pages_no_class_brings(content_root: Path, first_class_dt: datetime | None,
                                           first_class_of: dict, declared_folders: list) -> int:
    """
    Give the first day of class to every curriculum page that no visible,
    dated class links to directly, even over a date of its own (Russell's
    ruling 190, #1118; `contracts/class-planning.json` ->
    `datingNonClassPages.curriculumPages`). Returns how many changed.

    A re-date leaves curriculum pages alone and says the build dates them. The
    first pass leaves a page reached through another page on its own date
    (2026-09-24), so most of them went on showing last year's. That rule still
    holds for every page outside a curriculum folder.

    Only the build's copy is written. `first_class_of` is what
    `_date_pages_from_their_classes`, which runs before this, says each class
    dated: those pages keep their class's day.
    """
    if first_class_dt is None:
        return 0
    stamp = _format_created_timestamp_from_dt(first_class_dt)
    all_pages, _pages_by_stem, _pages_by_rel = _read_pages_for_linking(content_root)
    dated = 0
    for fp, post in all_pages.items():
        if fp in first_class_of:
            continue
        if not _is_in_curriculum_folder(fp.relative_to(content_root), declared_folders):
            continue
        if _is_class_page(fp, str(post.get("title") or "")):
            continue
        current = _parse_created_value(post.get("created"))
        if current is not None and _format_created_timestamp_from_dt(current) == stamp:
            continue
        post["created"] = stamp
        try:
            # The copy keeps the page's permissions, so a read-only page
            # arrives read-only (as in `_date_pages_from_their_classes`).
            _writable(fp)
            with open(fp, "w", encoding="utf-8") as f:
                f.write(frontmatter.dumps(post))
            dated += 1
        except Exception as e:
            print(f"⚠️ Could not date {fp}: {e}")
    return dated


def _date_the_pages_still_undated(content_root: Path) -> int:
    """
    The last word on a page's date (#1085 F2): a build copy that still has
    no `created` after the first-day and class dating takes the day the
    teacher last changed the page (`process_frontmatter` noted it), never the
    time of the build. Only the build's copy is written. Returns how many.
    """
    dated = 0
    root = content_root.resolve()
    for fp in sorted(_when_undated_pages_last_changed):
        if root not in fp.parents or not fp.is_file():
            continue
        try:
            post = frontmatter.load(fp)
        except Exception:
            continue
        if _parse_created_value(post.get("created")) is not None:
            continue
        changed = datetime.fromtimestamp(_when_undated_pages_last_changed[fp], tz=timezone.utc)
        post["created"] = _format_created_timestamp_from_dt(changed)
        try:
            _writable(fp)
            with open(fp, "w", encoding="utf-8") as f:
                f.write(frontmatter.dumps(post))
            dated += 1
        except Exception as e:
            print(f"⚠️ Could not date {fp}: {e}")
    return dated


def _class_embed_target(line: str) -> str | None:
    """
    The page a front-page line transcludes, lowercased, or None when the line
    is not a transclusion. The same rule as the app's pointer
    (`contracts/class-planning.json` → `sectionIndexPointer.found`): the
    line's trimmed text is `![[…]]`, the target is what comes before any `|`
    display name or `#` heading, after any folder path, without a `.md` the
    teacher may have typed (Obsidian accepts one, #397).

    The CALLER masks code and `%%` comments: a line is read one at a time
    here, and whether it sits inside a fence or a comment is a question about
    the page around it (`_date_pages_from_their_classes`, #397).
    """
    trimmed = line.strip()
    if not (trimmed.startswith("![[") and trimmed.endswith("]]")):
        return None
    inside = trimmed[3:-2]
    target = inside.split("|")[0].split("#")[0].strip()
    bare = target.split("/")[-1].strip()
    if bare.lower().endswith(".md"):
        bare = bare[:-3].strip()
    return bare.lower() if bare else None


# Where each page of this build's copy came from in the teacher's own folder,
# and whether it is a SECTION's page (inside section<N>/) or the course's,
# shared by every section. Filled in by the content copy in
# `build_section_site`, one build of one section per process, and read by
# `_date_pages_from_their_classes`, which writes a page's date back into the
# file it came from (#275, #276). A page the build made itself has no entry and
# is never written back. Every source recorded here is a file the course folder
# really has: in a folder that is both shared and per-section, a page is
# credited to the section only when the section's folder has it, and keeps its
# shared credit otherwise (`copy_the_per_section_folders`, #678). Every reader
# depends on that - the date write-back, the names in folder problems and in
# links into hidden pages, the name of a page whose settings cannot be read,
# figure/quiz/GeoGebra line numbers, the runnable-Swift check, the site-said
# side file and the visible-pages list - so it is put right once, here, rather
# than in each of them.
_vault_sources: dict[Path, tuple[Path, bool]] = {}
_vault_course_folder: list[Path] = []


def remember_vault_source(copied: Path, source: Path, is_section_page: bool) -> None:
    """Records that `copied`, in this build's copy, came from `source`."""
    _vault_sources[Path(copied)] = (Path(source), is_section_page)


def forget_vault_sources(course_folder: Path | None = None) -> None:
    """Starts a new build's record, for the course kept in `course_folder`."""
    _vault_sources.clear()
    _vault_course_folder.clear()
    if course_folder is not None:
        _vault_course_folder.append(Path(course_folder))


def _is_frontmatter_fence(line: str) -> bool:
    """
    The CLOSING fence: three or more dashes at COLUMN 0, with nothing after
    them but spaces and tabs (and a Windows line ending's carriage return).

    python-frontmatter's own boundary, `^-{3,}\\s*$` with `re.MULTILINE`, so
    a line of INDENTED dashes is part of the value above it, not the end of
    the block — `publish: false` over `  ---` is the string "false ---" and
    the page is published. The apps' rule since #188
    (`PageVisibilityReader.isFence`); until then this trimmed both ends, as
    the apps did, and ended the block at the indented dashes — so a write
    that read back wrong was dropped by `_write_date_into_the_teachers_page`
    and the page was quietly left undated.
    """
    bare = line.rstrip("\r").rstrip(" \t")
    return len(bare) >= 3 and set(bare) == {"-"}


def _is_opening_frontmatter_fence(line: str) -> bool:
    """
    The OPENING fence may be indented: `frontmatter.parse` strips the whole
    document before it matches, so the indent in front of the first line is
    gone by then (#188). A symmetric "never indented" rule was rejected — it
    sees no block behind an indented opener, and a writer would then give the
    page a second one, leaving the teacher's own behind it as body text.
    """
    return _is_frontmatter_fence(page_visibility.trim(line))


def _frontmatter_fences(lines: list[str]):
    """(open, close) line numbers of a page's frontmatter, or None. Leading
    blank lines are skipped, as python-frontmatter and the apps skip them.
    The opener may be indented and the close may not (#188)."""
    open_index = 0
    while open_index < len(lines) and page_visibility.trim(lines[open_index]) == "":
        open_index += 1
    if open_index >= len(lines) or not _is_opening_frontmatter_fence(lines[open_index]):
        return None
    for index in range(open_index + 1, len(lines)):
        if _is_frontmatter_fence(lines[index]):
            return (open_index, index)
    return None


def _names_a_top_level_key(line: str) -> bool:
    """
    Does this column-0 line name a key of the page's own mapping? The apps'
    rule (`PageVisibilityReader.namesATopLevelKey`, #186): `? key` does; a flow
    collection (`{a: 1}`, `[a, b]`), a sequence entry (`- a`), a bare scalar and
    `a:1` do not; a quoted key does.
    """
    if line.startswith("? "):
        return True
    if line.startswith("{") or line.startswith("["):
        return False
    if line.startswith("-") and (len(line) == 1 or line[1] in " \t"):
        return False
    rest = line
    quoted = False
    if rest[:1] in ("'", '"'):
        quote = rest[0]
        closing = rest[1:].find(quote)
        if closing < 0:
            return False
        rest = rest[1 + closing + 1:]
        quoted = True
    colon = rest.find(":")
    if colon < 0:
        return False
    if colon == 0 and not quoted:
        return False
    return rest[colon + 1:colon + 2] in ("", " ", "\t")


def _place_for_a_new_top_level_key(lines: list[str], open_index: int, close_index: int):
    """
    Where a brand-new key may go — the first line inside the block — or None
    when the block has no column-0 level for one (#186): its first line, blank
    lines and `# note`s aside, is indented or names no key. A key written
    there anyway adopts the indented line as its value, or makes settings
    YAML cannot read. The apps' `placeForANewTopLevelKey`.
    """
    position = open_index + 1
    while position < close_index and position < len(lines):
        bare = lines[position].rstrip("\r")
        content = page_visibility.trim(bare)
        if content == "" or content.startswith("#"):
            position += 1
            continue
        if bare[:1] in (" ", "\t"):
            return None
        return open_index + 1 if _names_a_top_level_key(bare) else None
    return open_index + 1


def _continuation_line_indices(lines: list[str], key_index: int, close_index: int,
                               key_value_was_empty: bool) -> list[int]:
    """
    The lines below a key that belong to its value, and so must go when the
    key is rewritten — or they are left behind, orphaned under whatever key
    comes next, which YAML folds into THAT key's value or refuses outright.

    The rule of `PageVisibilityReader.continuationLineIndices` (#176), which
    #199 applies to the apps' own date and title writers: step over blank
    lines and `# note`s at any indent, stop at the first line that is not
    indented, and take everything up to the last indented line that was not a
    comment. A block sequence at column 0 continues a key with no value of its
    own. Ask it BEFORE the key's line is rewritten.
    """
    last_value_line = key_index
    position = key_index + 1
    while position < close_index and position < len(lines):
        bare = lines[position].rstrip("\r")
        content = page_visibility.trim(bare)
        if content == "" or content.startswith("#"):
            position += 1
            continue
        if bare[:1] not in (" ", "\t"):
            if not key_value_was_empty:
                break
            if content != "-" and not content.startswith("- "):
                break
        last_value_line = position
        position += 1
    return list(range(key_index + 1, last_value_line + 1))


def _trailing_comment(raw_value: str) -> str:
    """
    The `# note` at the end of a key's line, with the space before it, or ""
    when there is none — so a rewrite of the value keeps the teacher's note.
    YAML starts a comment at a `#` that follows a space or a tab and is not
    inside quotes; a `#` in the middle of a word is part of the value.
    """
    quote = None
    escaped = False
    for index, character in enumerate(raw_value):
        if quote is not None:
            if escaped:
                escaped = False
            elif quote == '"' and character == "\\":
                escaped = True
            elif character == quote:
                quote = None
            continue
        if character in ("'", '"') and raw_value[:index].strip() == "":
            quote = character
            continue
        if character == "#" and (index == 0 or raw_value[index - 1] in (" ", "\t")):
            start = index
            while start > 0 and raw_value[start - 1] in (" ", "\t"):
                start -= 1
            comment = raw_value[start:]
            return comment if comment.startswith((" ", "\t")) else " " + comment
    return ""


def _setting_frontmatter_value(text: str, key: str, value_text: str) -> str | None:
    """
    The page with `key: value_text` in its frontmatter, every other byte left
    alone — or None when the page cannot be written safely.

    The LAST line naming the key is the one rewritten, because it is the one
    PyYAML keeps when a page carries the same key twice. Its continuation lines
    go with it. A missing key is inserted at the top of the block, where the
    apps and the installer put `created` — and only into a block with a
    column-0 level for it (#186). A page with no frontmatter block gets one. A
    `# note` at the end of the key's line stays there. A block opened and never
    closed (since #188 that includes one closed only by INDENTED dashes), or
    indented with a tab (which YAML refuses), is not touched.
    """
    newline = "\r\n" if "\r\n" in text else "\n"
    lines = text.split("\n")
    fences = _frontmatter_fences(lines)
    if fences is None:
        for line in lines:
            if page_visibility.trim(line) == "":
                continue
            if _is_opening_frontmatter_fence(line):
                return None
            break
        return f"---{newline}{key}: {value_text}{newline}---{newline}" + text
    open_index, close_index = fences
    key_line = re.compile(r"^[\"']?" + re.escape(key) + r"[\"']?[ \t]*:(?=[ \t]|$)(.*)$")
    found = None
    for index in range(open_index + 1, close_index):
        bare = lines[index].rstrip("\r")
        if bare.startswith("\t"):
            return None
        if key_line.match(bare):
            found = index
    if found is None:
        place = _place_for_a_new_top_level_key(lines, open_index, close_index)
        if place is None:
            return None
        carriage = "\r" if lines[open_index].endswith("\r") else ""
        lines.insert(place, f"{key}: {value_text}{carriage}")
        return "\n".join(lines)
    raw_value = key_line.match(lines[found].rstrip("\r")).group(1)
    trimmed_value = page_visibility.trim(raw_value)
    was_empty = trimmed_value == "" or trimmed_value.startswith("#")
    taken = _continuation_line_indices(lines, found, close_index, was_empty)
    carriage = "\r" if lines[found].endswith("\r") else ""
    comment = _trailing_comment(raw_value)
    lines[found] = f"{key}: {value_text}{comment}{carriage}"
    for index in reversed(taken):
        del lines[index]
    return "\n".join(lines)


def _date_for_this_section(metadata: dict, section_number: int):
    """The `created` the build reads for this section: `createdSection<N>`
    when the page has one, else `created` (see `process_frontmatter`)."""
    per_section_key = f"createdSection{section_number}"
    if per_section_key in metadata:
        return metadata[per_section_key]
    return metadata.get("created")


def _yaml_text_for_date(value) -> str | None:
    """
    How to write `value` on a frontmatter line so that the build reads back
    exactly `value` — plain where that round-trips, double-quoted where a
    plain string would be read as a date instead. None when neither does.
    """
    if isinstance(value, (datetime, date)):
        candidates = [value.isoformat()]
    else:
        text = str(value)
        candidates = [text, json.dumps(text, ensure_ascii=False)]
    for candidate in candidates:
        if "\n" in candidate:
            continue
        try:
            read_back = frontmatter.loads(f"---\ncreated: {candidate}\n---\n").get("created")
        except Exception:
            continue
        if read_back == value and type(read_back) is type(value):
            return candidate
    return None


def _has_a_second_name(source: Path) -> bool:
    """
    Whether the teacher's page is one of two names for the same file (a hard
    link). Such a page is never written, since the safe write's rename would
    part the two names (released, #275; question 3 of #1055 is open). A page
    that is a symbolic link, or sits under a folder that is one, is not this:
    it is written through the link (Russell's ruling of 2026-11-27, #1055).
    """
    try:
        if source.stat().st_nlink > 1:
            return True
    except OSError:
        return True
    return False


def _is_locked(source: Path) -> bool:
    """Whether the page is locked — Finder's Locked (`uchg`) or the system's
    immutable flag, where the platform has them, or read-only. A rename would
    replace a locked file that an ordinary write refuses.

    Read-only is read from the MODE BITS — no write bit for owner, group or
    anyone — and not from `os.access`: the build runs as root in the
    container, root passes `os.access` for every file, and a 0444 page was
    rewritten there (measured, review of 2026-09-25). The Locked flag is not
    visible from Linux at all (no `st_flags`); there the host refuses the
    rename instead, and `_replace_the_page_safely` removes its temporary file
    — measured, not checked here."""
    try:
        status = os.stat(source)
    except OSError:
        return True
    flags = getattr(status, "st_flags", 0)
    for name in ("UF_IMMUTABLE", "SF_IMMUTABLE", "UF_APPEND", "SF_APPEND"):
        flag = getattr(stat_module, name, 0)
        if flag and flags & flag:
            return True
    write_bits = stat_module.S_IWUSR | stat_module.S_IWGRP | stat_module.S_IWOTH
    if stat_module.S_IMODE(status.st_mode) & write_bits == 0:
        return True
    return not os.access(source, os.W_OK)


def _the_course_folder_of(page: Path) -> Path | None:
    """The folder holding course_config.json that `page` is inside, or None."""
    folder = page.parent
    for _ in range(64):
        if (folder / "course_config.json").is_file():
            return folder
        if folder.parent == folder:
            return None
        folder = folder.parent
    return None


def _the_course_dating_lock(page: Path) -> Path | None:
    """Where the course's one dating lock lives (#835 F3).

    In the course's built-website folder (`.merged_output`, the builds
    folder both builds of a working folder see), never among the teacher's
    files. With no built-website folder yet, a file in the temporary folder
    named for the course's path: both builds of a working folder run in its
    one website builder, so they share that folder too."""
    course = _the_course_folder_of(page)
    if course is None:
        return None
    built = course / ".merged_output"
    if built.is_dir():
        return built / ".dating.lock"
    import hashlib
    named = hashlib.sha1(str(course.resolve()).encode("utf-8")).hexdigest()[:16]
    return Path(tempfile.gettempdir()) / f"plantoir-dating-{named}.lock"


# The longest a build waits for the other build to give the course's lock back,
# in seconds, and it waits that long ONCE: when a wait has been given up, the
# rest of this build takes the lock where it is free and otherwise goes on at
# once, so forty pages behind a frozen holder are one wait, not forty. The lock is held for one read and one or two renames, and the
# system frees it when its holder ends or is killed, so a wait this long means
# a holder that is frozen (or a page a cloud drive is still fetching).
_LONGEST_WAIT_FOR_THE_COURSES_LOCK = 60
_a_wait_for_the_courses_lock_was_given_up = [False]


class _HoldingTheCourseDatingLock:
    """An exclusive lock around the last look at a file a course's sections
    share and the write that follows it: a page (the date pass, the front
    page's title repair, the excluded-folder note) and course_config.json.

    NEVER take it while holding it: it is a lock on an open file, so a second
    one in the same build waits for the first. Two functions take it:
      * `_replace_the_page_safely`, around one read and one rename;
      * `_preflight`, around its second read of course_config.json and
        `_atomic_write_json_with_backup`, which writes that file and its
        backup and touches no page. Its notes are written before that, and
        its retry begins after the lock is given back.
    `test_shared_writes_two_at_once.py` reads this file and is red if either
    could reach the lock again from inside it.

    Without it the look and the rename are two steps, so two sections dating
    one shared page at once could each see the page unchanged, and the
    second rename threw away the first's date while both said "written":
    100 of 300 trials in a stand-in (2026-11-13). Held, the second sees the
    first's write and declines, and its next build dates the page again. A
    lock file that cannot be opened goes ahead unlocked, which is how it
    behaved before #835, and so does a build whose one wait of
    `_LONGEST_WAIT_FOR_THE_COURSES_LOCK` has been given up.

    Windows has no fcntl; there the same file is locked with LockFileEx,
    which waits until the other build lets go, as flock does (#868: 48 to 66
    of about 360 dates were lost there without it, 2026-12-24). Not
    msvcrt.locking, which looks once a second and gives up after ten."""

    def __init__(self, page: Path):
        self.page = page
        self.handle = None

    def __enter__(self):
        where = _the_course_dating_lock(self.page)
        if where is None:
            return self
        try:
            opened = open(where, "a")
        except OSError:
            return self
        if _lock_this_file_in_time(opened, _LONGEST_WAIT_FOR_THE_COURSES_LOCK):
            self.handle = opened
        return self

    def __exit__(self, *exc):
        if self.handle is not None:
            try:
                _unlock_this_file(self.handle.fileno())
            except OSError:
                pass  # closing the file gives the lock back too
            self.handle.close()
            self.handle = None
        return False


if os.name == "nt":
    def _call_windows_on_the_first_byte(name: str, file_number: int, *arguments) -> None:
        """LockFileEx or UnlockFileEx on the file's first byte (a byte past
        the end may be locked, so the file stays empty). OSError when refused."""
        import ctypes
        import msvcrt
        from ctypes import wintypes

        class Overlapped(ctypes.Structure):
            # All zero: the place locked is the start of the file.
            _fields_ = [("Internal", ctypes.c_size_t), ("InternalHigh", ctypes.c_size_t),
                        ("Offset", wintypes.DWORD), ("OffsetHigh", wintypes.DWORD),
                        ("hEvent", wintypes.HANDLE)]

        call = getattr(ctypes.WinDLL("kernel32", use_last_error=True), name)
        call.argtypes = ([wintypes.HANDLE] + [wintypes.DWORD] * (len(arguments) + 3)
                         + [ctypes.POINTER(Overlapped)])
        call.restype = wintypes.BOOL
        handle = msvcrt.get_osfhandle(file_number)
        if not call(handle, *arguments, 0, 1, 0, ctypes.byref(Overlapped())):
            raise ctypes.WinError(ctypes.get_last_error())

    def _lock_this_file(file_number: int, waiting: bool = True) -> None:
        """Holds the file, once no other process does. Not `waiting`, a file
        held elsewhere is an OSError at once."""
        flags = 0x2  # LOCKFILE_EXCLUSIVE_LOCK
        if not waiting:
            flags |= 0x1  # LOCKFILE_FAIL_IMMEDIATELY
        _call_windows_on_the_first_byte("LockFileEx", file_number, flags)

    def _unlock_this_file(file_number: int) -> None:
        # Asked for by name: Windows lets a closed file's lock go only when it
        # gets round to it, and the other build is waiting.
        _call_windows_on_the_first_byte("UnlockFileEx", file_number)
else:
    def _lock_this_file(file_number: int, waiting: bool = True) -> None:
        """Holds the file, once no other process does. Not `waiting`, a file
        held elsewhere is an OSError at once."""
        import fcntl
        flags = fcntl.LOCK_EX
        if not waiting:
            flags |= fcntl.LOCK_NB
        fcntl.flock(file_number, flags)

    def _unlock_this_file(file_number: int) -> None:
        import fcntl
        fcntl.flock(file_number, fcntl.LOCK_UN)


def _lock_this_file_in_time(opened, longest: float) -> bool:
    """Whether `opened` is locked by this build, waiting at most `longest`
    seconds, or not at all once this build has given up a wait. When it is
    not, the file is closed, now or later.

    Neither system's wait takes a limit, so the waiting is done on a thread
    of its own and this one waits for that thread's word. A thread given up on
    closes the file as soon as the lock comes, which gives it straight back;
    it never keeps the build from ending."""
    if _a_wait_for_the_courses_lock_was_given_up[0]:
        try:
            _lock_this_file(opened.fileno(), waiting=False)
        except OSError:
            opened.close()
            return False
        return True

    answered = threading.Event()
    one_at_a_time = threading.Lock()
    outcome = {"locked": False, "given_up": False}

    def wait_for_the_lock():
        locked = True
        try:
            _lock_this_file(opened.fileno())
        except OSError:
            locked = False
        with one_at_a_time:
            if locked and not outcome["given_up"]:
                outcome["locked"] = True
            else:
                if locked:
                    try:
                        _unlock_this_file(opened.fileno())
                    except OSError:
                        pass  # closing the file gives the lock back too
                opened.close()
        answered.set()

    threading.Thread(target=wait_for_the_lock, daemon=True).start()
    in_time = answered.wait(longest)
    with one_at_a_time:
        if not outcome["locked"]:
            outcome["given_up"] = True
            if not in_time:
                _a_wait_for_the_courses_lock_was_given_up[0] = True
        return outcome["locked"]


def _replace_the_page_safely(source: Path, original: str, rewritten: str,
                             suffix: str = ".plantoir-dating") -> bool:
    """
    Puts `rewritten` in place of the teacher's page without ever leaving a
    half-written file: the new text goes to a hidden file beside the page, is
    flushed to disk, and is renamed over the page in one step — but only if
    the page still holds exactly the text the change was worked out from. A
    Stop partway through leaves the old page or the new one, never an empty
    one; an Obsidian save that lands after the page was read is kept, and the
    next build tries again. Used by the date pass (#275, #276), by the
    front page's title repair (#584) and by the excluded-folder note (#868),
    whose hidden files end `suffix`.

    A page that is a symbolic link, or sits under a folder that is one, is
    written through the link (Russell's ruling of 2026-11-27, #1055: "Truly
    write through"): the hidden file is made beside the file the link leads
    to and renamed over THAT file, so the link stays a link with the same
    target. The course dating lock is still found from the page's own place.
    """
    # Before the hidden file below, which moves the folder's own time (#811).
    if _what_this_build_wrote is not None:
        _what_this_build_wrote.before_writing(source)
    page_itself = Path(os.path.realpath(source))
    folder = page_itself.parent
    try:
        handle_number, temporary_name = tempfile.mkstemp(
            dir=folder, prefix=f".{page_itself.name}.", suffix=suffix)
    except OSError:
        return False
    temporary = Path(temporary_name)
    try:
        with os.fdopen(handle_number, "w", encoding="utf-8", newline="") as handle:
            handle.write(rewritten)
            handle.flush()
            os.fsync(handle.fileno())
        shutil.copymode(page_itself, temporary)
        # The last look and the rename are one step for the whole course
        # (#835 F3): another section's build dating the same page waits here.
        with _HoldingTheCourseDatingLock(source):
            with open(page_itself, "r", encoding=page_visibility.PAGE_ENCODING, newline="") as handle:
                still_there = handle.read()
            if still_there != original:
                temporary.unlink()
                return False
            os.replace(temporary, page_itself)
        if _what_this_build_wrote is not None:
            _what_this_build_wrote.after_writing(source, original, rewritten)
        return True
    except Exception:
        try:
            temporary.unlink()
        except OSError:
            pass
        return False


def _write_date_into_the_teachers_page(source: Path, is_section_page: bool,
                                       section_number: int, value,
                                       page_changes: dict | None = None) -> str | None:
    """
    Writes a class's date into the teacher's own page — only when the build
    would otherwise read a different one, so a build whose dates are already
    right changes no file at all (a changed file after the build began makes
    the app build again once, #265).

    A course-level page is shared by every section, and the sections do not
    teach it on the same day, so its date is written to `createdSection<N>` —
    THIS section's key only; another section's is never touched. A section's
    own page carries `created`, unless it already uses `createdSection<N>`,
    which is the one the build reads.

    Every write is checked by reading the page back the way the build does:
    this section's date must now be `value`, and every other key and the whole
    body must be exactly what they were. Anything else is not written. The
    write itself goes to a file beside the page and is renamed over it, after
    checking the page has not changed since it was read.

    Returns "written", "linked" when the date is wrong but the page is one of
    two names for the same file, a hard link (never written — the build names
    it; a symbolic link is written through, #1055),
    "locked" when the date is wrong but the page is locked or read-only (not
    written — the build names it), or None when nothing was written for any
    other reason.

    `page_changes` (a preview the app starts, #899 U4d-5b1): the build's
    report. The page is read as the build leaves it so far (an earlier
    pass's text, else the disk), every check is made as below, and the
    rewrite is recorded in the report instead of written; "written" still
    means the build gives the page this date.
    """
    try:
        if page_changes is None:
            with open(source, "r", encoding=page_visibility.PAGE_ENCODING, newline="") as handle:
                text = handle.read()
        else:
            leaves = _text_this_build_leaves(page_changes, _vault_course_folder[0], source)
            if leaves is None:
                return None
            first_read, text = leaves
    except Exception:
        return None
    try:
        before = frontmatter.loads(text)
    except Exception:
        return None
    if _date_for_this_section(before.metadata, section_number) == value:
        return None
    if _has_a_second_name(source):
        return "linked"
    if _is_locked(source):
        return "locked"

    per_section_key = f"createdSection{section_number}"
    if not is_section_page or per_section_key in before.metadata:
        key = per_section_key
    else:
        key = "created"
    value_text = _yaml_text_for_date(value)
    if value_text is None:
        return None
    rewritten = _setting_frontmatter_value(text, key, value_text)
    if rewritten is None or rewritten == text:
        return None

    try:
        after = frontmatter.loads(rewritten)
    except Exception:
        return None
    if _date_for_this_section(after.metadata, section_number) != value:
        return None
    if after.content != before.content:
        return None
    for name in set(before.metadata) | set(after.metadata):
        if name == key:
            continue
        if before.metadata.get(name) != after.metadata.get(name) or \
                (name in before.metadata) != (name in after.metadata):
            return None

    if page_changes is not None:
        if not _record_page_change(page_changes, _vault_course_folder[0], source, first_read, rewritten):
            return None
        return "written"
    if not _replace_the_page_safely(source, text, rewritten):
        return None
    return "written"


# === #584: a front page whose title Plantoir wrote unquoted ==================
# Until 1.8.1 setup, the mac's SectionAdder and SiteHealthRepair wrote a
# section's front page as `title: Grade 12 Physics: Mechanics, Section 1`, and
# a course name holding ": " made it a page the build cannot read (#575), so the
# section had no website. The build puts that ONE shape right, on every build:
# `shared-rules.json` -> `buildRepairs.frontPageTitleQuoted`, whose cases
# `scripts/test_front_page_title_repair.py` runs through the functions below.

# The fallbacks are only for a contract that cannot be read at all; a test
# pins each one to the contract's own value, so they cannot drift quietly.
_FALLBACK_REPAIRED_PREFIX = "PLANTOIR_REPAIRED:"
_FALLBACK_TITLE_QUOTED_SENTENCE = (
    "🔧 Put quotes around the title of the front page of {course} Section {section}, "
    "so the colon in it no longer stops the page's settings being read and the "
    "website has its front page."
)
_FALLBACK_TITLE_LEFT_SENTENCE = (
    "🔧 The title of the front page of {course} Section {section} has a colon that "
    "stops the page's settings being read. The website reads it in quotes, so it has "
    "its front page, but the page itself was left as it was, because {reason}."
)
_FALLBACK_TITLE_LEFT_REASONS = {
    "reference": "the course is kept for reference",
    "linked": "it also lives somewhere else",
    "locked": "it is locked or set so it cannot be changed",
}


def _settings_can_be_read(text: str) -> bool:
    """Whether the build's reader reads this page's settings."""
    try:
        frontmatter.loads(text)
    except Exception:
        return False
    return True


def _as_the_build_reads_it(text: str) -> str:
    """The page as `frontmatter.load(path)` sees it: the file is opened with
    universal newlines, so a Windows line ending and a lone carriage return
    both arrive as "\n". Testing the raw text instead would disagree with the
    build about a page saved on Windows."""
    return text.replace("\r\n", "\n").replace("\r", "\n")


def _front_page_title_quoted(raw: str) -> str | None:
    """
    The front page with its title in double quotes — or None, when this is not
    the one shape Plantoir itself wrote wrong (#584).

    `raw` is the file as read with `newline=""`, so its line endings are kept,
    and without a byte-order mark (`page_visibility.PAGE_ENCODING`, #1247).
    Every condition must hold, in this order
    (`buildRepairs.frontPageTitleQuoted.rule`):

    1. the build's reader REFUSES its settings, read as the build reads them;
    2. line 1 is exactly `---`, and a later line exactly `---` closes the
       settings;
    3. exactly one line between them starts `title:` at the left edge;
    4. that line is `title:`, one or more spaces, and a value that is not
       empty and does not start with a quote;
    5. the value holds ": " and neither " #" nor a tab and "#" (a comment);
    6. the next line in the settings does not start with a space or a tab (else
       the value would go on below);
    7. the rewrite changes only that line, to `title: ` and the value as
       `setup_course.frontmatter_title` quotes it, keeping its line ending;
    8. the rewritten settings READ, and their title is exactly the value.

    Anything else is left to the finding that already names it
    (`pageSettingsUnreadable`): a page that is wrong in some other way, or
    whose meaning would have to be guessed, is never rewritten.
    """
    if frontmatter is None:
        return None
    if _settings_can_be_read(_as_the_build_reads_it(raw)):
        return None
    lines = raw.splitlines(keepends=True)
    if not lines or lines[0].rstrip("\r\n") != "---":
        return None
    closing_line = None
    for index in range(1, len(lines)):
        if lines[index].rstrip("\r\n") == "---":
            closing_line = index
            break
    if closing_line is None:
        return None
    title_lines = []
    for index in range(1, closing_line):
        if lines[index].startswith("title:"):
            title_lines.append(index)
    if len(title_lines) != 1:
        return None
    title_line = title_lines[0]
    line = lines[title_line]
    without_ending = line.rstrip("\r\n")
    ending = line[len(without_ending):]
    after_the_key = without_ending[len("title:"):]
    if not after_the_key.startswith(" "):
        return None
    value = after_the_key.strip(" \t")
    if value == "" or value[0] in "\"'":
        return None
    if ": " not in value:
        return None
    if " #" in value or "\t#" in value:
        return None
    if title_line + 1 < closing_line and lines[title_line + 1][:1] in (" ", "\t"):
        return None
    quoted_line = "title: " + json.dumps(value, ensure_ascii=False) + ending
    rewritten = "".join(lines[:title_line]) + quoted_line + "".join(lines[title_line + 1:])
    try:
        read_back = frontmatter.loads(_as_the_build_reads_it(rewritten))
    except Exception:
        return None
    if read_back.metadata.get("title") != value:
        return None
    return rewritten


def _quote_the_front_page_title(section_index: Path, copy: Path, frozen_course: bool,
                                page_changes: dict | None = None,
                                course_dir: Path | None = None) -> str | None:
    """
    Quotes the front page's title (#584) in the BUILD'S copy, always, so the
    site has its front page, and in the teacher's own page when it may be
    changed. Runs just after the copy is made and before its settings are
    read, so a page put right is never hidden.

    Returns "written" when the teacher's page was rewritten too; "reference",
    "linked" or "locked" when only the copy was, because the course is kept
    for reference, the page also lives somewhere else, or it is locked or
    read-only (the date pass leaves the same three alone); "not written" when
    the rewrite was refused at the last step — the page changed after it was
    read, or the host would not let it be replaced (Finder's Locked, which the
    container cannot see; a file held open on Windows) — and the next build
    tries again; or None when there was nothing to put right.

    `page_changes` (a preview the app starts, #899 U4d-5b1): the build's
    report, with `course_dir`. The copy is quoted as below and every check
    is made the same way, but the teacher's page is recorded in the report
    as quoted instead of rewritten, starting from the text the build leaves
    there so far; "written" still means the build quotes the page. A page
    that changed since the copy was made is "not written", as below.
    """
    try:
        with open(copy, "r", encoding=page_visibility.PAGE_ENCODING, newline="") as handle:
            raw = handle.read()
    except Exception:
        return None
    quoted = _front_page_title_quoted(raw)
    if quoted is None:
        return None
    # `shutil.copy2` carries a read-only page's mode into the copy.
    _writable(copy)
    try:
        with open(copy, "w", encoding="utf-8", newline="") as handle:
            handle.write(quoted)
    except Exception:
        return None
    if frozen_course:
        return "reference"
    if _has_a_second_name(section_index):
        return "linked"
    if _is_locked(section_index):
        return "locked"
    # The copy holds what `shutil.copy2` read from the teacher's page, so
    # `raw` is that page's text: a save that landed since is kept.
    if page_changes is not None:
        try:
            leaves = _text_this_build_leaves(page_changes, course_dir, section_index)
        except Exception:
            return "not written"
        if leaves is None:
            return "not written"
        first_read, text = leaves
        if text != raw:
            # An earlier pass's text (or a save since the copy): quote what
            # the build leaves, by the same rule, or leave it.
            if _changed_page_place(course_dir, section_index) not in page_changes.get("pending", {}):
                return "not written"
            quoted = _front_page_title_quoted(text)
            if quoted is None:
                return "not written"
        if not _record_page_change(page_changes, course_dir, section_index, first_read, quoted):
            return "not written"
        return "written"
    if not _replace_the_page_safely(section_index, raw, quoted, suffix=".plantoir-quoting"):
        return "not written"
    return "written"


def _build_repair_rule(*keys, fallback):
    """One value out of `shared-rules.json` -> `buildRepairs`."""
    try:
        value = contracts.section("shared-rules", "buildRepairs", *keys)
    except Exception:
        return fallback
    if isinstance(fallback, str) and not isinstance(value, str):
        return fallback
    if isinstance(fallback, dict) and not isinstance(value, dict):
        return fallback
    return value


def _filled_in(template: str, values: dict) -> str:
    """Every {name} in ONE pass, so a value that itself holds braces is kept
    as it is."""
    return re.sub(r"\{(\w+)\}",
                  lambda match: str(values.get(match.group(1), match.group(0))),
                  template)


def announce_front_page_title_quoted(outcome: str | None, course: str, section_number: int,
                                     page: str, printer=print, console: list | None = None) -> None:
    """
    Says what the title repair did (#584): a sentence for the teacher and, only
    when the teacher's own page was rewritten, one machine-readable line the
    app puts on its activity trail (`buildRepairs.marker`) — the page's NAME,
    never anything written on it. When only the build's copy was put right the
    console says why and nothing goes on the trail, as the date pass's linked
    and locked pages; when the rewrite was refused at the last step nothing is
    said at all, since the next build tries again.

    `console` (a preview the app starts, #899 U4d-P1): the report's console
    list. The "written" sentence goes there instead of to `printer`, since
    the page lands only with the app's step; the machine line is printed.
    """
    values = {"course": course, "section": section_number}
    if outcome == "written":
        sentence = _build_repair_rule("frontPageTitleQuoted", "sentence",
                                      fallback=_FALLBACK_TITLE_QUOTED_SENTENCE)
        sentence_printer = printer if console is None else console.append
        sentence_printer(_filled_in(sentence, values))
        prefix = _build_repair_rule("marker", "prefix", fallback=_FALLBACK_REPAIRED_PREFIX)
        payload = {"course": course, "section": section_number,
                   "repair": "frontPageTitleQuoted", "page": page}
        printer(f"{prefix} {json.dumps(payload, ensure_ascii=False)}")
        return
    reasons = _build_repair_rule("frontPageTitleQuoted", "reasons",
                                 fallback=_FALLBACK_TITLE_LEFT_REASONS)
    reason = reasons.get(outcome) if outcome else None
    if not isinstance(reason, str):
        return
    sentence = _build_repair_rule("frontPageTitleQuoted", "sentenceLeftAsItWas",
                                  fallback=_FALLBACK_TITLE_LEFT_SENTENCE)
    values["reason"] = reason
    printer(_filled_in(sentence, values))


def copy_the_section_front_page(course_dir: Path, section_dir: Path, content_root: Path, config,
                                section_number: int, show_marker, course_code: str,
                                frozen_course: bool, page_changes: dict | None = None) -> bool:
    """
    Copies the section's front page into the build and prepares it: the title
    repair above (#584), its settings read (#246), the landing title, and its
    links to section pages. Returns whether there was a front page to copy.
    Factored out of `build_section_site` so the test drives exactly what the
    build runs; `forget_vault_sources(course_dir)` must already have been
    called, since the repair asks where the page lives. `page_changes`: the
    build's report under `--report-preflight-changes` (#899 U4d-5b1), into
    which the title repair records the teacher's page instead of writing it.
    """
    section_index = section_dir / "index.md"
    if not section_index.exists():
        print("⚠️ Section index.md not found — site may not render correctly.")
        return False
    dest = content_root / "index.md"
    shutil.copy2(section_index, dest)
    remember_vault_source(dest, section_index, is_section_page=True)
    outcome = _quote_the_front_page_title(section_index, dest, frozen_course,
                                          page_changes=page_changes, course_dir=course_dir)
    announce_front_page_title_quoted(outcome, course_code, section_number,
                                     _name_in_the_course(section_index),
                                     console=report_console(page_changes))
    process_frontmatter(dest, section_number)

    # The landing title comes from the current settings, not from
    # whatever was baked in at scaffold time.
    set_landing_title(dest, config, section_number, show_marker)

    # rewrite section-path wikilinks in the section index
    print("🔍 Checking for wikilinks to rewrite in content/index.md...")
    rewrite_section_wikilinks(dest)
    print(f"  🏠 Copied section index.md to content/index.md")
    return True


def copy_the_per_section_folders(section_dir: Path, content_root: Path, per_section_folders,
                                 section_number: int) -> int:
    """
    Copies each of the section's own folders over the build's copy, and
    records which file in the course folder each page came from (#678).

    A folder name can be shared AND per-section at once: section overrides
    are what that is for, and the preflight adds a per-section name by itself
    as soon as a teacher makes a section-only page in a folder named like a
    shared one. The shared folder was copied first, so after `copytree` the
    folder in the build holds both the shared pages and the section's. Only a
    file the section's folder really has is credited to the section; every
    other file keeps the shared credit the shared copy recorded. Crediting
    every file under the folder to the section, as this loop did until #678,
    named section files that do not exist - so the date write-back skipped
    every linked shared page in that folder without a word, and a folder
    problem named `section1/<folder>/<page>`.

    `lexists`, not `exists`: a section page that is a link to a file elsewhere
    is the section's page all the same, and the write-back must see it as one
    to say it was left alone. The frontmatter pass and the wikilink rewrite
    still run on every file in the folder, shared pages included, as before.

    A page or a folder kept by Undo is never copied (#1068, rulings 211.11
    and 218.1); returns how many were left out, a folder as one.

    Called at the same point in the build as the loop it replaced: after the
    shared folders and files, before the section's loose files, so a section's
    page still wins over a shared one of the same name. Factored out of
    `build_section_site` so the tests drive exactly what the build runs.
    """
    print(f"\n📥 Copying per-section folders...")
    copies_kept_by_undo = 0

    def leaving_out(folder_of_names, names):
        nonlocal copies_kept_by_undo
        left_out = how_i_teach.leaving_out_copies_kept_by_undo(folder_of_names, names)
        copies_kept_by_undo += len(left_out)
        return left_out

    for folder in per_section_folders:
        src = section_dir / folder
        dest = content_root / folder
        if src.exists():
            shutil.copytree(src, dest, ignore=leaving_out, dirs_exist_ok=True)
            for root, dirs, files in os.walk(dest):
                for file in files:
                    fp = Path(root) / file
                    section_file = src / fp.relative_to(dest)
                    if os.path.lexists(section_file):
                        remember_vault_source(fp, section_file, is_section_page=True)
                    process_frontmatter(fp, section_number)
                    if fp.suffix.lower() == ".md":
                        rewrite_section_wikilinks(fp)
            print(f"  📁 Copied per-section folder: {folder}")
    return copies_kept_by_undo
# ===========================================================================


def _date_pages_from_their_classes(content_root: Path, section_number: int = 1,
                                   write_back: bool = True,
                                   page_changes: dict | None = None) -> dict:
    """
    Give the section's front page, and every page a visible class brings, the
    date of their class (GitHub #275 and #276). Runs on EVERY build and
    REWRITES the teacher's own files, not only the build's copy — Russell,
    2026-09-25: the vault must carry the true dates, so that Obsidian, the
    app and the site agree.

    1. The front page (`content_root/index.md`, from `section<N>/index.md`)
       takes the date of the class page its embed names — the first `![[…]]`
       line naming one of this build's class pages, found the way the app's
       pointer finds it — when that class is VISIBLE and dated. A front page
       with no class embed, or whose embed names a hidden or undated class,
       keeps its own date.
    2. A page a visible, dated class links to DIRECTLY — never another class
       page — takes the date of the EARLIEST such class (ties by title), even
       over a date of its own. A page reached only through another shared page
       keeps its own date (a curriculum page takes the first day of class
       instead, `_date_curriculum_pages_no_class_brings`). Russell's choice (A), 2026-09-24: a page duplicated from a
       template carries the template's install-day stamp, which no other
       writer ever moves once the page is visible.

    The date is PER SECTION: this build reads this section's classes, and a
    course-level page is written to `createdSection<N>` for this section
    only. The value is the class's own, copied rather than re-formatted —
    converting to Toronto time can move the calendar day of a timestamp near
    midnight UTC.

    Returns {"front_page": the front page's new date or None,
             "site_pages": pages whose date changed in the build's copy,
             "rewritten": the teacher's pages rewritten, by their place in the
                          course folder,
             "left_linked": pages whose date is wrong but which are one of
                          two names for the same file (a hard link), and so
                          are never written; a symbolic link is written
                          through, #1055}.

    `page_changes` (a preview the app starts, #899 U4d-5b1): the build's
    report. Each teacher's page is dated in the report instead of on disk,
    starting from the text the build leaves there so far, and is listed in
    "rewritten" exactly as a written one, so what is said stays as today.
    """
    all_pages, pages_by_stem, pages_by_rel = _read_pages_for_linking(content_root)

    # This build's class pages, by title and by file name.
    class_pages_by_name: dict[str, Path] = {}
    for fp, post in all_pages.items():
        title = str(post.get("title") or "")
        if _is_class_page(fp, title):
            class_pages_by_name[fp.stem.strip().lower()] = fp
            if title.strip():
                class_pages_by_name[title.strip().lower()] = fp

    def visible_date_of(class_fp: Path):
        """The class's `created`, when students can see it and it has one."""
        post = all_pages[class_fp]
        if _is_draft(frontmatter.dumps(post)):
            return None
        raw = post.get("created")
        if _parse_created_value(raw) is None:
            return None
        return raw

    result = {"front_page": None, "site_pages": 0, "rewritten": [], "left_linked": [],
              "left_locked": []}

    def give_date(fp: Path, value) -> bool:
        """Dates the build's copy, then the teacher's page it came from."""
        post = all_pages[fp]
        changed_here = False
        if post.get("created") != value:
            post["created"] = value
            try:
                # The build's copy keeps the page's permissions (copy2), so a
                # read-only page arrives read-only; it is the build's own file,
                # and a build not running as root (the Windows app's native
                # build, the tests) could not date it otherwise.
                _writable(fp)
                with open(fp, "w", encoding="utf-8") as f:
                    f.write(frontmatter.dumps(post))
                changed_here = True
            except Exception:
                pass
        source = _vault_sources.get(fp)
        if write_back and source is not None:
            source_path, is_section_page = source
            outcome = _write_date_into_the_teachers_page(source_path, is_section_page, section_number, value,
                                                         page_changes=page_changes)
            if outcome == "written":
                result["rewritten"].append(_name_in_the_course(source_path))
            elif outcome == "linked":
                result["left_linked"].append(_name_in_the_course(source_path))
            elif outcome == "locked":
                result["left_locked"].append(_name_in_the_course(source_path))
        return changed_here

    # 1. The front page.
    front_page = content_root / "index.md"
    front_post = all_pages.get(front_page)
    if front_post is not None:
        # The embed is read OUTSIDE code and `%%` comments (#397): Quartz never
        # draws a class line a teacher parked in a comment or a fence, so it is
        # not what the front page shows, and dating the page from it put a
        # date above a class students cannot see. The same mask every link
        # reader uses (`markdown_code.not_a_link_ranges`, #313, #331), and the
        # app's pointer reads the page the same way
        # (`class-planning.json` → `sectionIndexPointer.found`).
        body = front_post.content
        not_a_link = markdown_code.not_a_link_ranges(body)
        line_start = 0
        for line in body.split("\n"):
            where = line_start + line.find("![[")
            line_start += len(line) + 1
            target = _class_embed_target(line)
            if target is None or target not in class_pages_by_name:
                continue
            if any(start <= where < end for start, end in not_a_link):
                continue
            named_created = visible_date_of(class_pages_by_name[target])
            if named_created is not None:
                if give_date(front_page, named_created):
                    result["front_page"] = named_created
            break

    # 2. The pages each visible class brings, earliest class first.
    dated_classes = []
    for class_fp in set(class_pages_by_name.values()):
        created = visible_date_of(class_fp)
        if created is None:
            continue
        title = str(all_pages[class_fp].get("title") or class_fp.stem).strip().lower()
        dated_classes.append((_parse_created_value(created), title, class_fp, created))
    dated_classes.sort(key=lambda entry: (entry[0], entry[1]))

    # DIRECT links only. A page reached only THROUGH another shared page — a
    # hub like "How Marks Work" that Unit 1, Day 1 links, and that links half
    # the course — keeps its own date; an undated one is dated elsewhere (#1085). When
    # the walk followed links through pages, Day 1 claimed 98 of the 105 pages
    # EXC2O's first build rewrote, and 2,150 of 5,177 reached pages across the
    # 39 payloads took an EARLIER class than the first one linking them
    # directly (reviews of 2026-09-25). Russell's words were "the first
    # Unit x, Day y page that linked to them".
    created_of = {}
    in_order = []
    for class_dt, class_title, class_fp, class_created in dated_classes:
        created_of[class_fp] = class_created
        in_order.append(class_fp)
    first_class_of = _first_linking_classes(all_pages, pages_by_stem, pages_by_rel, in_order)
    for linked_fp, class_fp in first_class_of.items():
        if give_date(linked_fp, created_of[class_fp]):
            result["site_pages"] += 1

    # For My Progress (#545), which groups pages the same way: the visible,
    # dated classes in this order, and the class that claimed each page.
    result["first_class_of"] = first_class_of
    result["classes"] = []
    for class_fp in in_order:
        title = str(all_pages[class_fp].get("title") or "").strip() or class_fp.stem.strip()
        result["classes"].append({"page": class_fp, "title": title, "created": created_of[class_fp]})
    return result


def _first_linking_classes(all_pages, pages_by_stem, pages_by_rel, classes_in_order) -> dict:
    """
    The class that first links each page DIRECTLY: {page: class page}, in the
    order the claims are made. `classes_in_order` is the visible, dated
    classes, earliest first (ties by title); a page goes to the first of them
    whose own links reach it, by the build's one link reader
    (`_pages_a_page_links_to` - never a class page, never a structural page).

    ONE claim rule for three readers, which until #545 each carried a copy:
    the date pass (`_date_pages_from_their_classes`), the links checklist's
    `datedByTheBuild` (`_links_checklist_offer`), and My Progress's grouping
    (#545, `myProgress.grouping`).
    """
    claimed: dict = {}
    for class_fp in classes_in_order:
        for linked_fp in _pages_a_page_links_to(all_pages[class_fp], pages_by_stem, pages_by_rel):
            if linked_fp in claimed:
                continue
            claimed[linked_fp] = class_fp
    return claimed


def _name_in_the_course(source: Path) -> str:
    """A page's place in the course folder, without `.md` — a NAME for the
    activity trail, never anything written on the page."""
    name = source.name
    if _vault_course_folder:
        try:
            name = source.relative_to(_vault_course_folder[0]).as_posix()
        except ValueError:
            pass
    return name[:-3] if name.lower().endswith(".md") else name


def announce_dated_pages(result: dict, course: str, section_number: int, printer=print,
                         console: list | None = None, class_noun=None) -> None:
    """
    Says what the date pass rewrote: one line for the teacher, and one
    machine-readable line the app records on its activity trail
    (`contracts/shared-rules.json` → `pagesDatedByTheBuild`) — the NAMES of
    the pages, never anything written on them.

    `console` (a preview the app starts, #899 U4d-P1): the report's console
    list. The "Gave" sentence goes there instead of to `printer`, since the
    pages land only with the app's step; the machine line and the two "Left
    the date" sentences are printed as without it.

    `class_noun` (the course's own, #1031): a club's machine line carries it,
    so the app's activity line says "meeting". Any other course's line is byte
    for byte what it was.
    """
    left_linked = result.get("left_linked") or []
    if left_linked:
        shown = ", ".join(left_linked[:10])
        more = f" and {len(left_linked) - 10} more" if len(left_linked) > 10 else ""
        printer(f"📆 Left the date on {len(left_linked)} page(s) as it was, because each one also "
                f"lives somewhere else and changing it here would change it there too: {shown}{more}.")
    left_locked = result.get("left_locked") or []
    if left_locked:
        shown = ", ".join(left_locked[:10])
        more = f" and {len(left_locked) - 10} more" if len(left_locked) > 10 else ""
        printer(f"📆 Left the date on {len(left_locked)} page(s) as it was, because each one is "
                f"locked or set so it cannot be changed: {shown}{more}.")
    rewritten = result.get("rewritten") or []
    if not rewritten:
        return
    sentence_printer = printer if console is None else console.append
    sentence_printer(f"📆 Gave {len(rewritten)} of your page(s) the date of the first class that links to them.")
    try:
        prefix = contracts.section("shared-rules", "pagesDatedByTheBuild", "marker", "prefix")
    except Exception:
        return
    # At most machineLineLength.maxCharacters (#666): a long list keeps its
    # first pages and says how many there were ("count") and were left out.
    head = {"course": course, "section": section_number}
    if site_health.is_a_club(class_noun):
        head["noun"] = site_health.CLUB_NOUN
    printer(machine_line.listed(prefix, head, "pages", rewritten))
# ===========================================================================


# Track curriculum folders we've already logged this build (legacy; no longer used directly)
_logged_curriculum_folders = set()

# UPDATED: process frontmatter for publish/created fields (no unconditional curriculum bump)
def use_publish_filter(quartz_config_path: Path):
    """
    Point Quartz at the `publish:` filter instead of the stock draft one.

    Quartz's own RemoveDrafts reads `draft: true`; PublishFlag (patches/publish.ts)
    reads `publish: false` and keeps the same default, so a page with no flag
    stays visible. Patched here rather than in a config file because the
    config comes from Quartz's own repo at image build time.
    """
    try:
        text = quartz_config_path.read_text(encoding="utf-8")
    except Exception as e:
        print(f"⚠️ Could not read quartz.config.ts to set the publish filter: {e}")
        return

    if "Plugin.PublishFlag()" in text:
        print("ℹ️ Quartz already filters on 'publish' (no change).")
        return

    updated = text.replace("Plugin.RemoveDrafts()", "Plugin.PublishFlag()")
    if updated == text:
        print("⚠️ Could not find the draft filter in quartz.config.ts — pages may not be filtered as expected.")
        return

    try:
        quartz_config_path.write_text(updated, encoding="utf-8")
        print("✅ Quartz now decides visibility from 'publish:' rather than 'draft:'.")
    except Exception as e:
        print(f"⚠️ Could not set the publish filter: {e}")


def _as_bool(value) -> bool:
    """YAML quoting varies, so a quoted "true" counts as true."""
    if isinstance(value, bool):
        return value
    return str(value).strip().lower() == "true"


def _get_excluded_note_config() -> tuple[str, str, str]:
    """Return (sentinel_start, sentinel_end, note_body) from shared-rules contract."""
    try:
        cfg = contracts.section("shared-rules", "specialNames", "excludedFolderIndexNote")
        start = cfg.get("sentinelStart", "<!-- plantoir:excluded-folder-note:start -->")
        end = cfg.get("sentinelEnd", "<!-- plantoir:excluded-folder-note:end -->")
        body = cfg.get("noteBody", "")
        return start, end, body
    except Exception:
        start = "<!-- plantoir:excluded-folder-note:start -->"
        end = "<!-- plantoir:excluded-folder-note:end -->"
        body = "> [!NOTE]\n> This folder was removed in Course Settings and is excluded from your website. Its pages will not appear in previews or on your class website. To include it again, add it back in Course Settings."
        return start, end, body


def _read_index_page(file_path: Path):
    """The bytes of an index.md and its text, decoded as UTF-8 with its line
    ends as they are. The bytes are what a preview that reports rather than
    writes hashes (#899 U4d-4); the text is what both note rules start from.
    The line ends are kept, so a page written with CR LF keeps CR LF around
    the note: adding or taking out the note changes only the note's own
    bytes (#899 U4d-fixW). Raises as `read_text` did."""
    data = file_path.read_bytes()
    text = data.decode(page_visibility.PAGE_ENCODING)
    return data, text


def _text_with_sentinel_note(text: str, start: str, end: str, body: str):
    """The text an index.md would have with the sentinel note in place, or
    None when it already has exactly that note (nothing to write). The one
    rule `_apply_sentinel_note` writes from and a reporting preflight reports
    from (#899 U4d-4)."""
    block = f"{start}\n{body}\n{end}"

    if start in text and end in text:
        pattern = re.compile(re.escape(start) + r".*?" + re.escape(end), re.DOTALL)
        new_text = pattern.sub(block, text)
        if new_text == text:
            return None
        return new_text
    fm_match = re.match(r"^---\s*\n.*?\n---\s*\n?", text, re.DOTALL)
    if fm_match:
        fm_end = fm_match.end()
        rest = text[fm_end:]
        return text[:fm_end] + block + "\n\n" + rest.lstrip("\r\n")
    return block + "\n\n" + text


def _text_without_sentinel_note(text: str, start: str, end: str):
    """The text an index.md would have with the sentinel note taken out, or
    None when it has none (nothing to write). The one rule
    `_remove_sentinel_note` writes from and a reporting preflight reports
    from (#899 U4d-4)."""
    if start not in text or end not in text:
        return None
    pattern = re.compile(re.escape(start) + r".*?" + re.escape(end) + r"\s*\n?", re.DOTALL)
    new_text = pattern.sub("", text)
    if new_text == text:
        return None
    return new_text


# How many times a note is worked out again from a page that changed between
# its reading and its writing. Each time means another writer has finished, so
# two builds need two; there is no pause between them.
_NOTE_TRIES = 5


def _write_the_changed_note(file_path: Path, text: str, changed_text) -> bool:
    """Puts `changed_text(text)` in place of the page that held `text`, as one
    step with a last look at it (#868). Until then the page was emptied and
    filled again in place, so a second build reading in between wrote the note
    over nothing and the teacher's page was gone, or this one wrote over a
    date the other had just written. A page that changed is read and worked
    out again. Returns whether this build wrote; raises OSError when the page
    cannot be written.

    A locked page and a page with a second name are left alone, as the date
    pass leaves them: a rename would replace the one and part the other."""
    for _ in range(_NOTE_TRIES):
        new_text = changed_text(text)
        if new_text is None:
            return False  # the other build has already done it
        if _is_locked(file_path):
            raise PermissionError(errno.EACCES, os.strerror(errno.EACCES))
        if _has_a_second_name(file_path):
            raise OSError(errno.EMLINK, os.strerror(errno.EMLINK))
        # The text keeps the page's own line ends, and is written with them:
        # never a text-mode write, which turns every LF of the page into CR LF
        # on Windows (#899 U4d-fixW). The reported splice gives these bytes.
        if _replace_the_page_safely(file_path, text, new_text, suffix=".plantoir-noting"):
            return True
        _, text = _read_index_page(file_path)
    raise OSError(errno.EBUSY, os.strerror(errno.EBUSY))


def _apply_sentinel_note(file_path: Path, start: str, end: str, body: str):
    """
    Write or update the sentinel-delimited note in an existing index.md in the vault.
    Idempotent: preserves mtime if the note is already up to date.
    Never creates a file.
    """
    if not file_path.exists():
        return
    try:
        _, text = _read_index_page(file_path)
    except Exception as e:
        print(f"⚠️ Could not read {file_path} to apply exclusion note: {e}")
        return

    def with_the_note(page_text: str):
        return _text_with_sentinel_note(page_text, start, end, body)

    try:
        if _write_the_changed_note(file_path, text, with_the_note):
            print(f"📝 Added exclusion note to {file_path}")
    except Exception as e:
        print(f"⚠️ Could not write exclusion note to {file_path}: {e}")


def _remove_sentinel_note(file_path: Path, start: str, end: str):
    """
    Remove sentinel note from an index.md in the vault when re-included.
    Idempotent: does nothing if note is absent.
    """
    if not file_path.exists():
        return
    try:
        _, text = _read_index_page(file_path)
    except Exception as e:
        print(f"⚠️ Could not read {file_path} to remove exclusion note: {e}")
        return

    def without_the_note(page_text: str):
        return _text_without_sentinel_note(page_text, start, end)

    try:
        if _write_the_changed_note(file_path, text, without_the_note):
            print(f"📝 Removed exclusion note from {file_path}")
    except Exception as e:
        print(f"⚠️ Could not update {file_path} after removing exclusion note: {e}")


def _report_sentinel_note(file_path: Path, course_dir: Path, start: str, end: str,
                          body, report: dict):
    """What `_apply_sentinel_note` (a body given) or `_remove_sentinel_note`
    (body None) would write to `file_path`, recorded into
    `report["pending"]` through `_record_page_change` instead of written
    (#899 U4d-4, U4d-5b1). The splice is made at print time by
    `_pages_the_build_changes`: the page's path inside the course, the
    SHA-256 of the bytes first read, and one splice of those bytes (#899
    U4d-5f): `from` (a UTF-8 byte offset), `remove` (a byte count) and
    `insert` (the text put there), which the app applies to the very bytes
    it compared. The splice is the one change between the bytes read and
    the bytes the build leaves, so it carries the note, not the page, and
    the report stays small. Nothing to change, nothing added. A
    page that cannot be read is skipped with the same line the writing
    version prints."""
    if not file_path.exists():
        return
    try:
        data, text = _read_index_page(file_path)
    except Exception as e:
        doing = "apply" if body is not None else "remove"
        print(f"⚠️ Could not read {file_path} to {doing} exclusion note: {e}")
        return
    if body is not None:
        new_text = _text_with_sentinel_note(text, start, end, body)
    else:
        new_text = _text_without_sentinel_note(text, start, end)
    if new_text is None:
        return
    _record_page_change(report, course_dir, file_path, data, new_text)


# === #899 U4d-5b1: one report of every page a flagged build would change =====
# The preflight's notes, the front page's title quotes and the date pass all
# record into `report["pending"]`: by the page's path inside the course, the
# bytes FIRST read and the text the build leaves there so far. A later pass
# starts from that text, so a page two passes change is one entry, and its
# splice is worked out once, at print time, from the bytes first read to the
# text all of them leave (`print_the_build_changes`).

def _changed_page_place(course_dir: Path, page: Path) -> str | None:
    """The page's path inside the course with `/`, or None when it is not a
    plain path inside it (never one starting `/` or holding `..`)."""
    try:
        relative = Path(page).relative_to(course_dir).as_posix()
    except ValueError:
        return None
    if relative.startswith("/") or ".." in relative.split("/") or relative in ("", "."):
        return None
    return relative


def _text_this_build_leaves(report: dict, course_dir: Path, page: Path):
    """(bytes first read, text the build leaves at `page` so far): an earlier
    pass's pending text when there is one, else the page read from disk
    exactly (UTF-8, line endings kept). None when the page is not a plain
    path inside the course. Raises as reading the page does."""
    place = _changed_page_place(course_dir, page)
    if place is None:
        return None
    pending = report.get("pending", {})
    if place in pending:
        return pending[place]["read"], pending[place]["text"]
    data = Path(page).read_bytes()
    return data, data.decode(page_visibility.PAGE_ENCODING)


def _record_page_change(report: dict, course_dir: Path, page: Path, data: bytes, text: str) -> bool:
    """Records that the build leaves `text` at `page`, first read as `data`.
    The bytes first read are kept from the first record; the page keeps its
    first-seen place in the list. False when the page is not a plain path
    inside the course (nothing recorded)."""
    place = _changed_page_place(course_dir, page)
    if place is None:
        return False
    pending = report.setdefault("pending", {})
    # The app writes it later, from this report; it is the build's all the
    # same, and the map's record says so (#811).
    if _what_this_build_wrote is not None:
        if place in pending:
            before = pending[place]["text"]
        else:
            before = data.decode(page_visibility.PAGE_ENCODING)
        _what_this_build_wrote.before_writing(page)
        _what_this_build_wrote.after_writing(page, before, text)
    if place in pending:
        pending[place]["text"] = text
    else:
        pending[place] = {"read": data, "text": text}
    return True


def _pages_the_build_changes(report: dict) -> list:
    """Each pending page whose text differs from the bytes first read, in
    first-seen order, in the preflight's page form: `path`, `readSha` and the
    one splice from the bytes read to the text the build leaves."""
    pages = []
    for place, change in report.get("pending", {}).items():
        written = change["text"].encode("utf-8")
        if written == change["read"]:
            continue
        entry = {"path": place, "readSha": hashlib.sha256(change["read"]).hexdigest()}
        entry.update(_splice_between(change["read"], written))
        pages.append(entry)
    return pages


def report_console(report: dict | None) -> list | None:
    """The report's `console` list (#899 U4d-P1): the sentences a flagged
    build says about pages in its report, in the order it would have printed
    them, kept for the app to show once the step has landed. None without
    the flag, so every sentence is printed as before."""
    if report is None:
        return None
    return report.setdefault("console", [])


def print_the_build_changes(report: dict, report_file, printer=print) -> None:
    """Writes the whole report of a section build that reports instead of
    writing (#899 U4d-4, U4d-5b1, U4d-P1) to `report_file`, and prints the one
    short line naming it: the settings it would have written, every page it
    would have changed (the preflight's notes, the front page's title quotes
    and the dates together, however many), and its console sentences.
    Nothing to change, no file and no line."""
    finished = {}
    if "config" in report:
        finished["config"] = report["config"]
    pages = _pages_the_build_changes(report)
    if pages:
        finished["pages"] = pages
    if not finished:
        return
    console = report.get("console")
    if console:
        finished["console"] = list(console)
    write_the_build_changes(finished, report_file, printer)


def write_the_build_changes(finished: dict, report_file, printer=print) -> None:
    """Writes `finished` whole as JSON, UTF-8 bytes, at exactly `report_file`
    (the app names it in the builds folder, outside the course), under a
    temporary name beside it renamed onto it, then prints
    `PLANTOIR_PREFLIGHT_CHANGES: {"sha256": <the file's SHA-256>}`, whose
    length does not depend on the report (#899 U4d-P1). Binary mode, never
    text mode, which translates line ends on Windows (#899 U4d-fixW). A file
    that cannot be written gives no line, and the build goes on."""
    target = Path(report_file)
    temporary = target.with_name(f"{target.name}.tmp-{os.getpid()}")
    data = json.dumps(finished, ensure_ascii=False).encode("utf-8")
    try:
        with open(temporary, "wb") as handle:
            handle.write(data)
        os.replace(temporary, target)
    except OSError:
        try:
            temporary.unlink()
        except OSError:
            pass
        return
    digest = hashlib.sha256(data).hexdigest()
    printer(machine_line.text(PREFLIGHT_CHANGES_MARKER, {"sha256": digest}))


def _splice_between(read: bytes, written: bytes) -> dict:
    """The one splice that turns `read` into `written` (#899 U4d-5f): the
    bytes they share at the start and at the end are kept, and what lies
    between is replaced. Offsets are in bytes, moved back to a character's
    first byte, so `insert` is whole UTF-8 text."""
    shortest = min(len(read), len(written))
    start = 0
    while start < shortest and read[start] == written[start]:
        start += 1
    # Back to the first byte of a character (UTF-8 continuation bytes are 10xxxxxx).
    while start > 0 and start < len(read) and (read[start] & 0xC0) == 0x80:
        start -= 1
    while start > 0 and start < len(written) and (written[start] & 0xC0) == 0x80:
        start -= 1
    end = 0
    while (end < len(read) - start and end < len(written) - start
           and read[len(read) - 1 - end] == written[len(written) - 1 - end]):
        end += 1
    # Forward to a character's first byte, so the kept end starts on one.
    while end > 0 and (read[len(read) - end] & 0xC0) == 0x80:
        end -= 1
    return {
        "from": start,
        "remove": len(read) - start - end,
        "insert": written[start:len(written) - end].decode("utf-8"),
    }


def _strip_sentinels(text: str, start: str, end: str) -> str:
    """Strip sentinel blocks from content before building / deploying."""
    if start not in text or end not in text:
        return text
    pattern = re.compile(re.escape(start) + r".*?" + re.escape(end) + r"\s*\n?", re.DOTALL)
    return pattern.sub("", text)


# Pages of THIS build whose settings could not be read (#246), each as
# (the build's copy, its name in the course folder, the line the reader
# stopped near or None). Filled by `process_frontmatter`, read by the health
# facts in `build_section_site`, and cleared beside `forget_vault_sources`, one
# build of one section per process — the module's existing pattern, rather
# than threading a return value through the five places a page is copied.
_unreadable_pages: list[tuple[Path, str, int | None]] = []

# The whole of a hidden page's settings. `publish: false` is the one key every
# section reads as hidden (publishForSection<N>, then publish, then the old
# draft keys — `contracts/file-formats.json` -> `pageVisibility.note`), and
# the patched PublishFlag filter drops it.
#
# No newline after the closing fence: the body python-frontmatter splits off
# begins with the newline that ended the page's own fence, so the page reads
# exactly as it did below its settings, with no blank line added.
_HIDDEN_SETTINGS = "---\npublish: false\n---"


def copies_still_unreadable() -> list:
    """
    The build's copies that are STILL pages whose settings could not be read
    (#793, the implementation review's M1). A copy is listed when the file it
    came from could not be read, but a section's own page copied over a
    shared one at the same path afterwards (#678) replaces it with a page
    that reads fine, and `_unreadable_pages` is never told. So a copy counts
    as unreadable only while the build's source record still names the file
    that could not be read. A copy with no source record keeps its entry.
    """
    copies = []
    for copy, name, _ in _unreadable_pages:
        source = _vault_sources.get(Path(copy))
        if source is not None and _name_in_the_course(source[0]) != name:
            continue
        copies.append(copy)
    return copies


def forget_unreadable_pages() -> None:
    """Starts a new build's list of pages whose settings could not be read."""
    _unreadable_pages.clear()


def _line_the_reader_stopped_near(error: Exception, text: str | None) -> int | None:
    """
    The line of the PAGE the settings reader stopped near, counted the way a
    teacher counts it in Obsidian (the opening `---` is line 1), or None when
    the reader does not say.

    Worked out from the character INDEX PyYAML reports, never from its own
    line number. PyYAML counts U+2028, U+2029, U+0085 and a lone carriage
    return as line breaks, which an editor does not show as one, so its
    `mark.line` points one or two lines past the line the teacher sees
    (measured: U+2028 on line 3 reported as 5). A ReaderError carries no mark
    but a `position`, which is the same kind of index.

    The index is into the text python-frontmatter handed PyYAML: the file read
    with universal newlines, then split at the fences. That text begins with
    the newline that ends the opening fence, so counting newlines before the
    index and adding one gives the file's line.

    "near" is honest for every shape measured: of the 18 in
    `builderAgreement` the reader refuses, 15 carry a position — 10 point AT
    the wrong line, 4 one line past it (a key with no space after its colon,
    `-- -`, `%YAML`, U+2028) and an unclosed quote two past, at the closing
    fence. A date that cannot be, and a key that is a number, a date or a
    yes/no, give no line at all.
    """
    if text is None:
        return None
    mark = getattr(error, "problem_mark", None)
    index = getattr(mark, "index", None) if mark is not None else getattr(error, "position", None)
    if not isinstance(index, int):
        return None
    try:
        settings, _ = frontmatter.YAMLHandler().split(text)
    except Exception:
        return None
    return settings[:index].count("\n") + 1


def _body_after_the_settings(file_path: Path) -> str:
    """
    The page below its settings, byte for byte as the teacher wrote it, or ""
    when even that cannot be found. The split is python-frontmatter's own and
    does no YAML, so it cannot fail the way the settings did.

    Read with `newline=""` so a page written with Windows line endings keeps
    them; if the split cannot find the fences in that text (a page whose lines
    end in a lone carriage return), it is tried again on the text as the
    settings reader saw it.
    """
    for newline in ("", None):
        try:
            with open(file_path, "r", encoding=page_visibility.PAGE_ENCODING, newline=newline) as handle:
                text = handle.read()
            _, body = frontmatter.YAMLHandler().split(text)
            return body
        except Exception:
            continue
    return ""


def _hide_a_page_whose_settings_cannot_be_read(file_path: Path, error: Exception) -> None:
    """
    Hide, in THIS BUILD'S COPY only, a page whose settings could not be read,
    and remember it so the build can say so (#246, Russell's option B).

    A page whose settings cannot be read might be one the teacher meant to
    keep from students — and one hidden only by `publishForSection1: false`,
    which is what the app writes, was PUBLISHED whenever Quartz could read
    what PyYAML could not. "A page that wrongly DISAPPEARS is noticed and
    harmless; one that wrongly APPEARS cannot be undone." So the copy's
    settings are replaced by `publish: false` and its body is kept, and the 14
    measured shapes that used to STOP the whole build now build with the page
    hidden and named.

    The teacher's own file is never touched: this runs on the copy in
    `content/`, and `_write_date_into_the_teachers_page` refuses a source that cannot be
    parsed.

    Hiding must not depend on anything that can fail for another reason — the
    contract, a name — so it comes first, and a copy that cannot be rewritten
    is REMOVED. A build that can do neither stops: it cannot promise the page
    is hidden, and a site that might show it is worse than no site.

    The console line names the page and nothing else. The line this replaced
    printed PyYAML's message, which quotes the page's own words into a
    console that goes into problem reports, and said "frontmatter".
    """
    try:
        with open(file_path, "r", encoding=page_visibility.PAGE_ENCODING) as handle:
            seen_text = handle.read()
    except Exception:
        seen_text = None
    body = _body_after_the_settings(file_path)
    try:
        _writable(file_path)
        with open(file_path, "w", encoding="utf-8", newline="") as handle:
            if body and not body.startswith(("\n", "\r")):
                body = "\n" + body
            handle.write(_HIDDEN_SETTINGS + (body if body else "\n"))
    except Exception:
        try:
            os.unlink(file_path)
        except Exception:
            print()
            print("❌ Refusing to build: a page whose settings could not be read")
            print("   could not be hidden, so it might appear on your site.")
            sys.exit(1)

    source = _vault_sources.get(Path(file_path))
    if source is not None:
        name = _name_in_the_course(source[0])
    else:
        name = file_path.name[:-3] if file_path.name.lower().endswith(".md") else file_path.name
    line = _line_the_reader_stopped_near(error, seen_text)
    _unreadable_pages.append((Path(file_path), name, line))
    near = f" (near line {line})" if line is not None else ""
    print(f"🙈 Hidden from students until its settings can be read: {name}{near}")


def _front_page_cannot_be_published(content_root: Path) -> bool:
    """Is this section's front page among the pages hidden above?"""
    front_page = Path(content_root) / "index.md"
    for copy, _, _ in _unreadable_pages:
        if copy == front_page:
            return True
    return False


def _unreadable_page_facts() -> list:
    """The health facts' `unreadable_pages`: each page's name in the course
    folder and its line, sorted by name. Names only — never page text."""
    listed = []
    for copy, name, line in _unreadable_pages:
        listed.append({"page": name, "line": line})
    listed.sort(key=lambda entry: entry["page"])
    return listed


def _clear_a_site_this_build_cannot_replace(health_facts: dict, host_output_dir: Path,
                                             course_code: str, section_number) -> None:
    """
    A section with no front page produces no root index.html, so this build
    cannot replace the one already sitting on the host. Clear it here rather
    than in the sync, because BOTH modes need it: a preview never reaches the
    sync at all (its watcher waits on an index.html that never appears), and
    a publish from the command line after a preview would otherwise upload
    the older pages.

    A front page whose settings could not be read is HIDDEN (#246), so it
    produces no root index.html either and the same stale site would go out.
    It is cleared the same way and said differently: the page is there.
    """
    if not health_facts["section_index_exists"]:
        _clear_stale_host_site(host_output_dir, course_code, section_number)
    elif health_facts.get("front_page_unreadable"):
        _clear_stale_host_site(host_output_dir, course_code, section_number,
                               front_page_is_unreadable=True)


def _nothing_to_publish(course_code: str, section_number, health_facts: dict,
                        front_line: int | None) -> list:
    """
    What a deploy's build says when it produced no website, as printed lines.

    Two reasons, said differently. A front page whose settings could not be
    read is THERE and hidden (#246), so "Put the front page back" — and the
    app's explanation of it, which offers the same — would send a teacher to
    restore a page they can see. Its line is matched by the app's explanation
    (`contracts/app-rules.json` -> `failureExplanations`) by "the settings at
    the top of its front page could not be read", with the line read from
    "near line N", and it never carries "no front page, so no website was
    produced", which the app reads as the missing front page.
    `scripts/test_unreadable_page_settings.py` checks each contract case's
    output against what this returns.
    """
    if health_facts.get("front_page_unreadable") and health_facts.get("section_index_exists"):
        near = f" (near line {front_line})" if front_line is not None else ""
        return [
            f"❌ Nothing to deploy for {course_code} Section {section_number}: "
            f"the settings at the top of its front page could not be read{near}, "
            f"so the website was left without one.",
            "   Open the front page in Obsidian, fix those lines, then build again.",
        ]
    return [
        f"❌ Nothing to deploy for {course_code} Section {section_number}: "
        f"it has no front page, so no website was produced.",
        "   Put the front page back — Plantoir offers to do that for "
        "you — then build again.",
    ]


def _front_page_line(content_root: Path) -> int | None:
    """The line the front page's settings reader stopped near, if it is one
    of the hidden pages and the reader said."""
    front_page = Path(content_root) / "index.md"
    for copy, _, line in _unreadable_pages:
        if copy == front_page:
            return line
    return None


def _writable(path) -> None:
    """Makes the BUILD's own copy of a page writable before the build writes it.

    `shutil.copy2` carries a page's read-only bit into the build tree (on
    Windows the attribute, on the mac the mode). The build then cannot rewrite
    the copy's frontmatter - where `draft: true` becomes `publish: false` - so
    the copy keeps `draft: true` with no `publish` key and the site PUBLISHES
    a page the teacher hid. Reachable on Windows, where the native build runs
    as the teacher in a host folder rather than as root in a container (#241;
    test_build_keeps_a_readonly_hidden_page_hidden.py). Only ever called on
    the build's copy: the teacher's page is never touched by this. A no-op
    where the copy is already writable, and it never raises.
    """
    try:
        mode = stat_module.S_IMODE(os.stat(path).st_mode)
        if not mode & stat_module.S_IWUSR:
            os.chmod(path, mode | stat_module.S_IWUSR)
    except OSError:
        pass


# The build copies that had no date of their own when `process_frontmatter`
# read them, with the teacher's file's modified time (#1085 F2): one build of
# one section per process.
_when_undated_pages_last_changed: dict = {}


# What the page's print code reads as the end of its Curriculum connection
# (contracts: printablePages.curriculumConnection.theMark; print.inline.ts).
CURRICULUM_END_ELEMENT = "<div data-plantoir-curriculum-end hidden></div>"


def with_the_curriculum_end_shown(text: str, printable) -> str:
    """
    A page's text with `CURRICULUM_END_ELEMENT` after each end marker, on a page
    that opts in to printing (#1070, ruling 234.3).

    The marker is a comment, so Quartz takes it off, and the words under it
    would then be part of the connection, which is never printed. The marker
    stays: the coverage map reads it. The empty line on each side is needed:
    without one, Markdown reads the next words as part of the element. A page
    that has the element already is not given a second one.
    """
    end_marker = "%%curriculum-end%%"
    if not page_features.opts_in(printable) or end_marker not in text:
        return text
    code = markdown_code.code_ranges(text)
    lines = text.split("\n")
    result = []
    start = 0
    for index, line in enumerate(lines):
        result.append(line)
        is_mark = line.rstrip() == end_marker and not markdown_code.is_in_code(code, start)
        if is_mark and lines[index + 1:index + 3] != ["", CURRICULUM_END_ELEMENT]:
            result += ["", CURRICULUM_END_ELEMENT, ""]
        start += len(line) + 1
    return "\n".join(result)


def process_frontmatter(file_path: Path, section_number: int):
    if file_path.suffix.lower() != ".md":
        return
    try:
        # Without a byte-order mark, which would hide the settings (#1247). The
        # copy is written back without one, so every later reader of the copy,
        # Quartz included, meets a page that never had it.
        post = frontmatter.load(file_path, encoding=page_visibility.PAGE_ENCODING)
    except Exception as e:
        # The ONE door: every non-string key and every construct error raises
        # inside `frontmatter.load` (measured), so nothing below can meet a
        # page whose settings cannot be read.
        _hide_a_page_whose_settings_cannot_be_read(file_path, e)
        return

    # Whether students see a page is `publish:`, and per-section it is
    # `publishForSection<N>:`. A teacher says a page is or is not published;
    # they never say it is or is not a draft, and "draft" reads as
    # "unfinished" rather than "not visible", which is a different thing.
    publish_key = f"publishForSection{section_number}"
    created_key = f"createdSection{section_number}"

    if publish_key in post:
        post["publish"] = post[publish_key]
    if created_key in post:
        post["created"] = post[created_key]

    # Courses written before the change still carry the old keys. Read them,
    # inverted, but never let them override an explicit publish flag — a page
    # carrying both has already been migrated and the old key is a leftover.
    legacy_key = f"draftSection{section_number}"
    if "publish" not in post:
        if legacy_key in post:
            post["publish"] = not _as_bool(post[legacy_key])
        elif "draft" in post:
            post["publish"] = not _as_bool(post["draft"])

    # A page with no date of its own (#1085 F2): note the day the teacher
    # last changed it, from the teacher's own file. The copy's time serves only
    # when no source is recorded: a shared page in a folder that is also
    # per-section comes through here twice, and the second time the copy
    # carries the time of the build. Quartz would
    # otherwise date it by the copy's birth, the time of the build, so every
    # build changed it. `_date_the_pages_still_undated` uses it last.
    if post.get("created") in (None, ""):
        try:
            source = _vault_sources.get(file_path)
            changed_file = source[0] if source is not None else file_path
            _when_undated_pages_last_changed[file_path.resolve()] = changed_file.stat().st_mtime
        except OSError:
            pass

    for key in list(post.keys()):
        if (re.match(r"publishForSection\d+", key) or re.match(r"draftSection\d+", key)
                or re.match(r"createdSection\d+", key) or key == "draft"):
            del post[key]

    # Strip any sentinel notes that may be present in copied files
    start_sentinel, end_sentinel, _ = _get_excluded_note_config()
    if post.content and start_sentinel in post.content and end_sentinel in post.content:
        post.content = _strip_sentinels(post.content, start_sentinel, end_sentinel)

    post.content = with_the_curriculum_end_shown(post.content, post.get("printable"))

    # NOTE: Removed unconditional Curriculum timestamp bump here.
    # The new logic runs after all files are copied, syncing curriculum files
    # to the section's latest 'created' value only when newer.

    _writable(file_path)
    try:
        with open(file_path, "w", encoding="utf-8") as f:
            f.write(frontmatter.dumps(post))
    except Exception as e:
        print(f"⚠️ Could not write updated frontmatter to {file_path}: {e}")

# --- ADD: NEW HELPER — Rewrite wikilinks with section path to alias-only -----
def rewrite_section_wikilinks(md_path: Path):
    """
    Rewrites Obsidian wikilinks that include a section path to alias-only form.
    Examples:
      [[section2/All Classes/Thread 2, Day 8|Thread 2, Day 8]] -> [[Thread 2, Day 8]]
      ![[section1/Bananas/Benefits of Banana Consumption|Benefits of Banana Consumption]] -> ![[Benefits of Banana Consumption]]
    Only rewrites when:
      - a '|' alias exists, and
      - the target contains 'section<digits>/' somewhere in its path.
    """
    if md_path.suffix.lower() != ".md" or not md_path.exists():
        return
    try:
        text = md_path.read_text(encoding="utf-8")
    except Exception as e:
        print(f"⚠️ Could not read {md_path} to rewrite wikilinks: {e}")
        return

    pattern = re.compile(r'(!?)\[\[([^\[\]]+?)\]\]')
    count = 0

    def _repl(m: re.Match) -> str:
        nonlocal count
        bang = m.group(1)  # '!' or ''
        inner = m.group(2) # e.g., 'section2/All Classes/Thread 2, Day 8|Thread 2, Day 8'
        if '|' not in inner:
            return m.group(0)
        target, alias = inner.split('|', 1)
        # Rewrite only if a section path is present
        if re.search(r'(?:^|/)section\d+/', target):
            count += 1
            return f"{bang}[[{alias.strip()}]]"
        return m.group(0)

    new_text = pattern.sub(_repl, text)
    if count > 0 and new_text != text:
        _writable(md_path)
        try:
            md_path.write_text(new_text, encoding="utf-8")
            print(f"🔗 Rewrote {count} section-path wikilink(s) in: {md_path}")
        except Exception as e:
            print(f"⚠️ Could not write rewritten wikilinks to {md_path}: {e}")
# --- END ADD -----------------------------------------------------------------

# --- ADD: Remove Graph from the right column in quartz.layout.ts (prints once) ---
_GRAPH_REMOVAL_LOGGED = False

def remove_graph_from_right(layout_path: Path):
    """Remove Component.Graph(...) from the 'right' layout array in quartz.layout.ts."""
    global _GRAPH_REMOVAL_LOGGED

    if not layout_path.exists():
        return

    try:
        with open(layout_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Target only the right: [ ... ] block and remove any Component.Graph(...) entry inside it
        def _strip_graph_block(match: re.Match) -> str:
            before, inside, after = match.group(1), match.group(2), match.group(3)
            # Remove lines containing Component.Graph(...) with optional config and trailing comma/newlines
            cleaned = re.sub(
                r'^\s*Component\.Graph\(\s*(?:\{[\s\S]*?\}\s*)?\)\s*,?\s*\n?',
                '',
                inside,
                flags=re.MULTILINE
            )
            # Tidy extraneous blank lines
            cleaned = re.sub(r'\n{3,}', '\n\n', cleaned)
            return before + cleaned + after

        new_content = re.sub(
            r'(right:\s*\[\s*)(.*?)(\s*\],)',
            _strip_graph_block,
            content,
            flags=re.DOTALL
        )

        if new_content != content:
            # Use tee to avoid silent write failures in this environment
            toolchain_paths.write_file(str(layout_path), new_content.encode("utf-8"))
            if not _GRAPH_REMOVAL_LOGGED:
                print(f"🗑️  Removed Graph component from {layout_path}")
                _GRAPH_REMOVAL_LOGGED = True
    except Exception as e:
        print(f"⚠️ Could not modify {layout_path} to remove Graph: {e}")
# --- END ADD ---

# --- ADD: Patch folder page title and defaults on first build/full rebuild ---
def patch_folder_page_title(folder_page_path: Path):
    """Set folder page frontmatter title to `${folder}`."""
    if not folder_page_path.exists():
        print(f"⚠️ folderPage.tsx not found at {folder_page_path}")
        return
    try:
        with open(folder_page_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Replace: title: `${i18n(locale).pages.folderContent.folder}: ${folder}`,
        pattern = re.compile(
            r'(frontmatter:\s*\{\s*[^}]*?title:\s*)`?\$\{i18n\(locale\)\.pages\.folderContent\.folder\}\s*:\s*\$\{folder\}`?(\s*,)',
            flags=re.DOTALL
        )
        new_content = pattern.sub(r'\1`${folder}`\2', content)

        if new_content != content:
            result = toolchain_paths.write_file(str(folder_page_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch folderPage.tsx:", result.stderr.decode())
            else:
                print("✅ Patched folderPage.tsx to use folder name as title")
        else:
            print("ℹ️ folderPage.tsx already uses folder name as title (no change).")
    except Exception as e:
        print(f"⚠️ Error patching folderPage.tsx: {e}")

def patch_folder_content_defaults(folder_content_path: Path):
    """Set FolderContent defaultOptions.showFolderCount to false."""
    if not folder_content_path.exists():
        print(f"⚠️ FolderContent.tsx not found at {folder_content_path}")
        return
    try:
        with open(folder_content_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Only change inside the defaultOptions object
        pattern = re.compile(
            r'(const\s+defaultOptions\s*:\s*FolderContentOptions\s*=\s*\{\s*[^}]*?showFolderCount:\s*)true',
            flags=re.DOTALL
        )
        new_content = pattern.sub(r'\1false', content)

        if new_content != content:
            result = toolchain_paths.write_file(str(folder_content_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch FolderContent.tsx:", result.stderr.decode())
            else:
                print("✅ Set FolderContent default showFolderCount to false")
        else:
            print("ℹ️ FolderContent defaultOptions already set as desired (no change).")
    except Exception as e:
        print(f"⚠️ Error patching FolderContent.tsx: {e}")
# --- END ADD ---

# --- ADD: Patch ContentMeta defaultOptions based on course_config.show_reading_time ---
def patch_content_meta_options(date_tsx_file_path: Path, show_reading_time: bool):
    """
    Ensure ContentMeta defaultOptions reflects teacher preference:
      showReadingTime := show_reading_time
      showComma       := show_reading_time
    Runs EVERY build so a changed preference takes effect without a full rebuild.
    """
    if not date_tsx_file_path.exists():
        print(f"⚠️ ContentMeta.tsx not found at {date_tsx_file_path}")
        return
    try:
        with open(date_tsx_file_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Capture the defaultOptions block and rewrite only showReadingTime/showComma within it
        def repl(match: re.Match) -> str:
            head, body, tail = match.group(1), match.group(2), match.group(3)
            desired = "true" if show_reading_time else "false"
            body2 = re.sub(r'(showReadingTime\s*:\s*)(true|false)', r'\1' + desired, body)
            body3 = re.sub(r'(showComma\s*:\s*)(true|false)', r'\1' + desired, body2)
            return head + body3 + tail

        new_content = re.sub(
            r'(const\s+defaultOptions\s*:\s*ContentMetaOptions\s*=\s*\{)([\s\S]*?)(\})',
            repl,
            content,
            count=1
        )

        if new_content != content:
            result = toolchain_paths.write_file(str(date_tsx_file_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch ContentMeta.tsx to adjust reading time estimates:", result.stderr.decode())
            else:
                label = "show" if show_reading_time else "hide"
                print(f"✅ Patched ContentMeta defaultOptions to {label} reading-time")
        else:
            print("ℹ️ ContentMeta defaultOptions already match desired settings for showing reading time (no change).")
    except Exception as e:
        print(f"⚠️ Error patching ContentMeta.tsx: {e}")
# --- END ADD ---

# --- ADD: Patch renderPage.tsx to allow transcludeTitleSize frontmatter ---
def patch_katex_mhchem(latex_ts_path: Path):
    """
    Turn on mhchem, the chemistry notation for KaTeX.

    Quartz renders maths at build time with rehype-katex, and KaTeX ships
    mhchem in the same package — it is simply not loaded. Without it
    `\\ce{...}` fails SILENTLY: no error, no red text, just garbage on the
    page that a proofreader skims past. With it, one import, chemistry
    gets the notation it deserves:

        $\\ce{CaCO3(s) <=> CaO(s) + CO2(g)}$

    renders with a real equilibrium arrow and upright element symbols,
    which is tedious and error-prone to hand-build out of \\text{} and
    \\rightleftharpoons.

    The import is a side effect on the shared KaTeX instance, and it runs
    in Node during the build — nothing extra is sent to a browser.
    Idempotent.
    """
    if not latex_ts_path.exists():
        print(f"⚠️ latex.ts not found at {latex_ts_path}")
        return
    try:
        with open(latex_ts_path, "r", encoding="utf-8") as f:
            content = f.read()

        if "katex/contrib/mhchem" in content:
            print("ℹ️ mhchem already enabled (no change).")
            return

        anchor = 'import rehypeKatex from "rehype-katex"'
        if anchor not in content:
            print("⚠️ Could not find the rehype-katex import; mhchem left off.")
            return

        content = content.replace(
            anchor,
            anchor + '\n// Chemistry notation for KaTeX. It ships inside the katex\n'
                     '// package and only needs loading; without it \\ce{} fails silently.\n'
                     'import "katex/contrib/mhchem"',
            1,
        )
        with open(latex_ts_path, "w", encoding="utf-8") as f:
            f.write(content)
        print("✅ Patched latex.ts to enable mhchem chemistry notation")
    except Exception as e:
        print(f"⚠️ Error enabling mhchem: {e}")


# ---- KaTeX served by the site itself (#494) ----------------------------------
#
# Quartz v4.5.0's latex.ts links KaTeX's stylesheet and copy-tex from
# cdn.jsdelivr.net on EVERY page, at version 0.16.11, while its own lockfile
# installs 0.16.21 and renders every formula with that at build time: sites
# rendered with one version and were styled with another, and maths depended
# on a third party and a network. Every build now copies the installed
# package's stylesheet, copy-tex, woff2 faces and licence into
# quartz/static/katex (284,817 bytes plus the licence), and latex.ts links
# them relative to each page. Both ALWAYS and idempotent, so a section built
# before #494 is healed by its next build. documentation/06 -> "C2".
KATEX_LOCAL_MARKER = "PLANTOIR-KATEX-LOCAL"
KATEX_STATIC_FOLDER = "katex"

# Quartz v4.5.0's externalResources block, exactly. Anything else is a
# latex.ts this patch was not written for: it says so and leaves it alone.
_KATEX_CDN_BLOCK = """    externalResources() {
      switch (engine) {
        case "katex":
          return {
            css: [{ content: "https://cdn.jsdelivr.net/npm/katex@0.16.11/dist/katex.min.css" }],
            js: [
              {
                // fix copy behaviour: https://github.com/KaTeX/KaTeX/blob/main/contrib/copy-tex/README.md
                src: "https://cdn.jsdelivr.net/npm/katex@0.16.11/dist/contrib/copy-tex.min.js",
                loadTime: "afterDOMReady",
                contentType: "external",
              },
            ],
          }
      }
    },"""

_KATEX_LOCAL_BLOCK = """    externalResources(ctx) {
      switch (engine) {
        case "katex": {
          // PLANTOIR-KATEX-LOCAL (#494): the site's own copy of the KaTeX
          // that rendered the page (build_site.install_katex_assets), linked
          // relative to each page so a site served under a folder finds it,
          // and kept across the site's page changes like index.css. The 404
          // page is served at any depth, so it links from the site's root
          // path, the rule Head.tsx uses.
          const root = new URL(`https://${ctx.cfg.configuration.baseUrl || "example.com"}`).pathname as FullSlug
          const base = (slug: FullSlug) => (slug === "404" ? root : pathToRoot(slug))
          return {
            additionalHead: [
              (fileData: QuartzPluginData) =>
                h("link", {
                  rel: "stylesheet",
                  href: joinSegments(base(fileData.slug!), "static/katex/katex.min.css"),
                  "spa-preserve": true,
                }),
              (fileData: QuartzPluginData) =>
                h("script", {
                  src: joinSegments(base(fileData.slug!), "static/katex/contrib/copy-tex.min.js"),
                  defer: true,
                  "spa-preserve": true,
                }),
            ],
          }
        }
      }
    },"""

_KATEX_LOCAL_IMPORTS = """import { QuartzTransformerPlugin } from "../types"
// PLANTOIR-KATEX-LOCAL (#494): what the site's own links are made with.
import { h } from "preact"
import { QuartzPluginData } from "../vfile"
import { FullSlug, joinSegments, pathToRoot } from "../../util/path\""""


def install_katex_assets(output_dir, katex_dir=None, printer=print) -> int:
    """
    Copy KaTeX's stylesheet, copy-tex, woff2 faces and LICENSE from Quartz's
    own node_modules/katex into the section's quartz/static/katex, where the
    bytes differ, removing anything else there. Answers how many files were
    copied. A missing package is one plain line, and the build carries on:
    the formulas are still rendered, only unstyled.
    """
    source = Path(katex_dir) if katex_dir is not None else toolchain_paths.QUARTZ_DIR / "node_modules" / "katex"
    target = Path(output_dir) / "quartz" / "static" / KATEX_STATIC_FOLDER
    wanted = {}
    try:
        stylesheet = source / "dist" / "katex.min.css"
        copy_tex = source / "dist" / "contrib" / "copy-tex.min.js"
        licence = source / "LICENSE"
        if not (stylesheet.is_file() and copy_tex.is_file() and licence.is_file()):
            printer("⚠️ The maths on this site will show without its fonts: this copy of Plantoir is missing them.")
            return 0
        wanted[Path("katex.min.css")] = stylesheet
        wanted[Path("contrib") / "copy-tex.min.js"] = copy_tex
        wanted[Path("LICENSE")] = licence
        for face in sorted((source / "dist" / "fonts").glob("*.woff2")):
            wanted[Path("fonts") / face.name] = face
        copied = 0
        for relative in sorted(wanted):
            item = wanted[relative]
            destination = target / relative
            if destination.is_file() and destination.read_bytes() == item.read_bytes():
                continue
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(item, destination)
            copied += 1
        for existing in sorted(target.rglob("*"), reverse=True):
            if existing.is_file() and existing.relative_to(target) not in wanted:
                existing.unlink()
        return copied
    except OSError as error:
        printer(f"⚠️ Could not set up the fonts for the maths on this site: {error}")
        return 0


def patch_katex_local(latex_ts_path, printer=print) -> bool:
    """
    Point latex.ts's KaTeX links at the site's own copy instead of
    cdn.jsdelivr.net (#494). Idempotent (its own marker), and independent of
    patch_katex_mhchem, which edits the imports above. Answers whether the
    file changed; a file of another shape is said once and left alone.
    """
    path = Path(latex_ts_path)
    try:
        text = path.read_text(encoding="utf-8")
    except OSError as error:
        printer(f"⚠️ Could not serve the maths fonts from the site: latex.ts could not be read ({error})")
        return False
    if KATEX_LOCAL_MARKER in text:
        return False
    imports_anchor = 'import { QuartzTransformerPlugin } from "../types"'
    if text.count(_KATEX_CDN_BLOCK) != 1 or text.count(imports_anchor) != 1:
        printer("⚠️ Could not serve the maths fonts from the site: latex.ts has changed shape, "
                "so the maths still loads them from another website.")
        return False
    text = text.replace(imports_anchor, _KATEX_LOCAL_IMPORTS, 1)
    text = text.replace(_KATEX_CDN_BLOCK, _KATEX_LOCAL_BLOCK, 1)
    try:
        path.write_text(text, encoding="utf-8")
    except OSError as error:
        printer(f"⚠️ Could not serve the maths fonts from the site: {error}")
        return False
    printer("✅ Patched latex.ts to serve KaTeX from the site itself")
    return True


def install_site_fonts(output_dir: Path, config_path: Path, course_dir: Path) -> None:
    """
    Put this section's own fonts in the site (#566, scripts/site_fonts.py):
    static/fonts/fonts.css, which every page links (Head.tsx), and the faces
    it names. ALWAYS and idempotent, so a section built before #566 stops
    asking Google at its next build. Never stops a build: without its fonts a
    page is set in the device's own.

    The names are read back from quartz.config.ts, not from the settings: that
    file is what the page's font variables are made from, and a section whose
    settings name no fonts keeps the ones Quartz came with.
    """
    try:
        site_fonts.install(output_dir, typography_in(config_path),
                           toolchain_paths.merged_output_root(course_dir) / site_fonts.CACHE_FOLDER)
    except Exception as error:
        print(site_fonts.could_not_set_up(error))


# The three lines Quartz v4.5.0's joinStyles writes the font variables with.
# Each quotes the WHOLE typography name as one family.
_FONT_VARIABLE_LINES_V450 = (
    '  --headerFont: "${getFontSpecificationName(theme.typography.header)}", ${DEFAULT_SANS_SERIF};',
    '  --bodyFont: "${getFontSpecificationName(theme.typography.body)}", ${DEFAULT_SANS_SERIF};',
    '  --codeFont: "${getFontSpecificationName(theme.typography.code)}", ${DEFAULT_MONO};',
)

_FONT_VARIABLE_LINES_PATCHED = (
    '  --headerFont: ${cssFontStack(theme.typography.header, DEFAULT_SANS_SERIF)};',
    '  --bodyFont: ${cssFontStack(theme.typography.body, DEFAULT_SANS_SERIF)};',
    '  --codeFont: ${cssFontStack(theme.typography.code, DEFAULT_MONO)};',
)

# A RAW string on purpose: the TypeScript carries the regular expression
# /["\\]/g, and in an ordinary Python string "\\" becomes one backslash,
# which leaves TypeScript an unterminated regular expression and fails every
# course's build (#629's review). The test checks the patched file carries
# the expression exactly as written here.
_FONT_STACK_HELPER = r'''// Plantoir (#629): a typography choice can be a stack of families
// ("Helvetica, Arial"), not just one. Quartz quoted the whole choice, so CSS
// read ONE family called "Helvetica, Arial", which exists nowhere. Each family
// is now quoted on its own, and a CSS keyword (serif, system-ui...) is left
// bare, since a quoted keyword is read as a family name.
const CSS_FONT_KEYWORDS = new Set([
  "serif",
  "sans-serif",
  "monospace",
  "cursive",
  "fantasy",
  "system-ui",
  "ui-serif",
  "ui-sans-serif",
  "ui-monospace",
  "ui-rounded",
  "math",
  "emoji",
  "fangsong",
  "-apple-system",
  "blinkmacsystemfont",
])

// The "System fonts" choice is stored as "Helvetica, Arial", but what a
// reader has always seen is their own system font: San Francisco on a Mac,
// Segoe UI on Windows. Quartz's fallback already names system-ui and Segoe UI
// ahead of Helvetica and Arial, so that choice is given the fallback alone,
// and the site keeps looking exactly as it did.
function isSystemFontChoice(families: string[]): boolean {
  if (families.length !== 2) {
    return false
  }
  return families[0].toLowerCase() === "helvetica" && families[1].toLowerCase() === "arial"
}

function cssFontStack(spec: FontSpecification, fallback: string): string {
  const families: string[] = []
  for (const part of getFontSpecificationName(spec).split(",")) {
    const family = part.trim().replace(/^["']|["']$/g, "").replace(/["\\]/g, "").trim()
    if (family.length > 0) {
      families.push(family)
    }
  }
  if (isSystemFontChoice(families)) {
    return fallback
  }
  const entries: string[] = []
  for (const family of families) {
    if (CSS_FONT_KEYWORDS.has(family.toLowerCase())) {
      entries.push(family)
    } else {
      entries.push(`"${family}"`)
    }
  }
  entries.push(fallback)
  return entries.join(", ")
}

'''


def patch_font_variable_stacks(theme_ts_path: Path):
    """
    Quote each family in a font stack on its own (#629).

    Quartz's joinStyles writes `--bodyFont: "<choice>", <fallback>`, quoting
    the whole choice. For the "System fonts" choice, stored as
    "Helvetica, Arial", that is ONE family named "Helvetica, Arial", which
    no machine has, so the browser always fell through to the fallback's
    system-ui: San Francisco on a Mac (measured with Chrome's platform-font
    query, 2026-10-22), Segoe UI on Windows. Russell's ruling: those sites
    keep looking exactly as they do, so that choice now gets the fallback
    alone (system-ui first, Helvetica and Arial after it), and every other
    stack is quoted one family at a time. A single family comes out byte
    for byte as before, so a Google-font course's stylesheet is unchanged.

    Runs on every build (existing folders heal on their next preview) and
    is idempotent. Leaves the file alone, with a warning, if joinStyles is
    not in the shape Quartz v4.5.0 writes it.
    """
    if not theme_ts_path.exists():
        print(f"⚠️ theme.ts not found at {theme_ts_path}")
        return
    try:
        content = theme_ts_path.read_text(encoding="utf-8")
    except OSError as error:
        print(f"⚠️ Could not read theme.ts: {error}")
        return

    if "function cssFontStack" in content:
        print("ℹ️ Font variables already quote one family at a time (no change).")
        return

    anchor = "export function joinStyles"
    shape_is_known = content.count(anchor) == 1
    for line in _FONT_VARIABLE_LINES_V450:
        if content.count(line) != 1:
            shape_is_known = False
    if not shape_is_known:
        print("⚠️ joinStyles not in the expected shape; font variables left unchanged.")
        return

    for old_line, new_line in zip(_FONT_VARIABLE_LINES_V450, _FONT_VARIABLE_LINES_PATCHED):
        content = content.replace(old_line, new_line, 1)
    content = content.replace(anchor, _FONT_STACK_HELPER + anchor, 1)
    try:
        theme_ts_path.write_text(content, encoding="utf-8")
    except OSError as error:
        print(f"⚠️ Could not write theme.ts: {error}")
        return
    print("✅ Patched theme.ts so font stacks quote one family at a time")


# ---- Mermaid served by the site itself (#566) --------------------------------
#
# Quartz v4.5.0's mermaid.inline.ts imports Mermaid 11.4.0 from
# cdnjs.cloudflare.com on every page with a diagram, so a class site's diagrams
# depended on another website. The same version now sits beside the other
# engines (/opt/vendor/mermaid, one file and its licence) and rides their gate:
# page_features.install_gated_assets copies it into quartz/static/mermaid only
# while a page students can see has a diagram. ONE classic script rather than
# the package's 64 modules: a module sent as anything but JavaScript is refused,
# and a school's own web server may not know the .mjs ending.
# documentation/06 -> "C2".
MERMAID_LOCAL_MARKER = "PLANTOIR-MERMAID-LOCAL"
MERMAID_ENGINE = "mermaid"

# Quartz v4.5.0's own lines, exactly; a file of another shape is left alone.
_MERMAID_CDN_STATE = "let mermaidImport = undefined\n"
_MERMAID_CDN_IMPORT = """  mermaidImport ||= await import(
    // @ts-ignore
    "https://cdnjs.cloudflare.com/ajax/libs/mermaid/11.4.0/mermaid.esm.min.mjs"
  )
  const mermaid = mermaidImport.default
"""
_MERMAID_ESCAPE_IMPORT = 'import { registerEscapeHandler, removeAllChildren } from "./util"\n'

_MERMAID_LOCAL_IMPORTS = _MERMAID_ESCAPE_IMPORT + (
    'import { getFullSlug, joinSegments, pathToRoot } from "../../util/path"\n')
_MERMAID_LOCAL_STATE = """// PLANTOIR-MERMAID-LOCAL (#566): the site's own copy of the engine
// (page_features.GATED_ASSETS), found from the page's own place in the site so
// a site served under a folder finds it. Loaded once and kept across the
// site's page changes; a load that failed is tried again on the next page.
let mermaidLoading: Promise<any> | null = null
function loadMermaid(): Promise<any> {
  if (mermaidLoading !== null) return mermaidLoading
  mermaidLoading = new Promise((resolve, reject) => {
    const script = document.createElement("script")
    script.src = joinSegments(pathToRoot(getFullSlug(window)), "static/mermaid/mermaid.min.js")
    script.setAttribute("spa-preserve", "")
    script.addEventListener("load", () => resolve((window as any).mermaid), { once: true })
    script.addEventListener(
      "error",
      () => {
        script.remove()
        mermaidLoading = null
        reject(new Error("The site's own copy of Mermaid did not load: " + script.src))
      },
      { once: true },
    )
    document.head.appendChild(script)
  })
  return mermaidLoading
}
"""
_MERMAID_LOCAL_IMPORT = "  const mermaid = await loadMermaid()\n"


def _point_mermaid_at_the_site(source: Path, target: Path) -> bool:
    """
    Write `source`'s text, loading Mermaid from the site itself, to `target`.
    False when the text is not Quartz v4.5.0's. The new text takes the file's
    place whole, so a write that fails leaves it as it was.
    """
    text = source.read_text(encoding="utf-8")
    if MERMAID_LOCAL_MARKER in text and source == target:
        return True
    replacements = [
        (_MERMAID_ESCAPE_IMPORT, _MERMAID_LOCAL_IMPORTS),
        (_MERMAID_CDN_STATE, _MERMAID_LOCAL_STATE),
        (_MERMAID_CDN_IMPORT, _MERMAID_LOCAL_IMPORT),
    ]
    for old, _ in replacements:
        if text.count(old) != 1:
            return False
    for old, new in replacements:
        text = text.replace(old, new, 1)
    beside = target.with_name(target.name + ".new")
    try:
        beside.write_text(text, encoding="utf-8")
        os.replace(beside, target)
    finally:
        beside.unlink(missing_ok=True)
    return True


def patch_mermaid_local(mermaid_ts_path, builders_own):
    """
    Load Mermaid from the site's own copy instead of cdnjs.cloudflare.com
    (#566). Idempotent (its own marker), and independent of the three patches
    below, which edit other lines of the file. When it does not work it is
    tried once more from `builders_own`, the website builder's own copy of the
    file; the three patches below run after this on every build, so what they
    add comes back.

    Prints nothing. Answers None when the pages load the site's own copy, or
    the reason they do not (_mermaid_for_the_gate says it, once it is known
    whether a page has a diagram).
    """
    path = Path(mermaid_ts_path)
    reason = None
    for source in (path, Path(builders_own)):
        try:
            if _point_mermaid_at_the_site(source, path):
                return None
            reason = "changed shape"
        except (OSError, UnicodeError) as error:
            reason = page_features.the_computers_reason(error)
    return reason


def patch_mermaid_font_wait(mermaid_ts_path: Path):
    """
    Make mermaid wait for the code font before it measures anything.

    Mermaid sizes every box by measuring its label, and Quartz tells it to
    measure in the course's code font (`--codeFont`). That font comes with
    `display=swap` (from the site itself since #566), which means the browser paints with
    a fallback first and swaps the real font in when it arrives. If the
    swap lands after mermaid has measured, every box was sized for the
    narrower fallback and the real text overflows it — labels come out
    clipped mid-word.

    Waiting for `document.fonts.ready` costs nothing when the font is
    already cached, and removes the race when it is not. Idempotent.
    """
    if not mermaid_ts_path.exists():
        print(f"⚠️ mermaid.inline.ts not found at {mermaid_ts_path}")
        return
    try:
        marker = "document.fonts.load"
        with open(mermaid_ts_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            print("ℹ️ Mermaid already waits for fonts (no change).")
            return

        target = "    await mermaid.run({ nodes })"
        if target not in content:
            print("⚠️ Could not find mermaid.run call to patch; left unchanged.")
            return

        replacement = (
            "    // Mermaid measures label text to size each box, and it is\n"
            "    // told to measure in the code font. That font is served with\n"
            "    // display=swap, so without this wait it can measure the\n"
            "    // narrower fallback and size every box too small for the\n"
            "    // text that finally renders in it.\n"
            "    if (document.fonts) {\n"
            "      // document.fonts.ready only settles the loads already PENDING.\n"
            "      // If nothing on the page has demanded the code font yet, it\n"
            "      // resolves at once and mermaid measures the fallback anyway —\n"
            "      // so ask for the font first, in the weights a diagram uses.\n"
            "      const codeFamily = (computedStyleMap[\"--codeFont\"] || \"\").split(\",\")[0].trim()\n"
            "      if (codeFamily) {\n"
            "        try {\n"
            "          await Promise.all([\n"
            "            document.fonts.load(`400 16px ${codeFamily}`),\n"
            "            document.fonts.load(`700 16px ${codeFamily}`),\n"
            "          ])\n"
            "        } catch (error) {\n"
            "          // A font that will not load is not worth failing over.\n"
            "        }\n"
            "      }\n"
            "      await document.fonts.ready\n"
            "    }\n"
            "\n"
            + target
        )
        content = content.replace(target, replacement, 1)

        with open(mermaid_ts_path, "w", encoding="utf-8") as f:
            f.write(content)
        print("✅ Patched mermaid.inline.ts to wait for fonts before measuring")
    except Exception as e:
        print(f"⚠️ Error patching mermaid font wait: {e}")


def patch_mermaid_pie_colours(mermaid_ts_path: Path):
    """
    Give pie charts a palette in which every slice is visible and legible,
    whichever colour scheme the teacher picked.

    Mermaid's base theme takes a pie chart's first slice colour from
    `primaryColor`, and Quartz sets `primaryColor` to `--light` — the page
    background. That is right for a flowchart node and wrong for a pie
    slice: slice one was drawn in the background colour, so it vanished,
    and its legend swatch with it.

    The palette is SOLVED at render time rather than hardcoded, because
    Plantoir ships 43 colour schemes (44 entries since #891: Grove Colours
    is kept under its old id too) and each has a light and a dark mode.
    Fixed blend fractions tuned against one scheme failed 74 of those 86
    combinations — some slices came out barely distinguishable from the
    label text. Instead: build a pool of tints of the scheme's own colours,
    keep only those with at least 4.5:1 contrast against the label text and
    1.45:1 against the page, then walk the pool taking the farthest colour
    from everything chosen so far. That anchors on the course's main accent
    and keeps every later slice as distinct as the scheme allows.

    A monochrome scheme can only give tints of one hue, so its slices
    differ by lightness alone — inherent, not a defect.

    Idempotent, and it replaces the earlier fixed-fraction version in a
    scaffold that already carries it.
    """
    if not mermaid_ts_path.exists():
        print(f"⚠️ mermaid.inline.ts not found at {mermaid_ts_path}")
        return
    try:
        with open(mermaid_ts_path, "r", encoding="utf-8") as f:
            content = f.read()

        block_start = "    // Mermaid's base theme takes a pie chart's first slice from"
        block_end = '    pieSliceColours.pieOpacity = "1"'
        version = "pie palette: solved per scheme"

        if version in content:
            print("ℹ️ Mermaid pie palette already set (no change).")
            return

        # An earlier version of this patch is in the file: take it out
        # first, or its consts would be declared twice and the build fails.
        if block_start in content and block_end in content:
            head, rest = content.split(block_start, 1)
            _, tail = rest.split(block_end, 1)
            content = head + tail.lstrip("\n")
            print("ℹ️ Replacing the earlier fixed-fraction pie palette.")

        anchor = '    const darkMode = document.documentElement.getAttribute("saved-theme") === "dark"'
        if anchor not in content:
            print("⚠️ Could not find the mermaid theme setup to patch; left unchanged.")
            return

        palette = anchor + "\n" + '''
    // Mermaid's base theme takes a pie chart's first slice from
    // primaryColor, which Quartz sets to the page background — so slice one
    // was drawn in the background colour and disappeared, legend swatch and
    // all. Build the palette from this scheme's own colours instead.
    // pie palette: solved per scheme, because Plantoir ships 43 schemes and
    // fractions tuned against one of them fail most of the others.
    const toChannels = (value: string): number[] => {
      const text = value.trim()
      if (text.startsWith("#")) {
        const hex =
          text.length === 4
            ? text[1] + text[1] + text[2] + text[2] + text[3] + text[3]
            : text.slice(1, 7)
        return [0, 2, 4].map((i) => parseInt(hex.slice(i, i + 2), 16))
      }
      const parts = text.match(/\\d+(\\.\\d+)?/g) ?? ["0", "0", "0"]
      return [Number(parts[0]), Number(parts[1]), Number(parts[2])]
    }
    const blend = (from: string, to: string, amount: number): string => {
      const a = toChannels(from)
      const b = toChannels(to)
      return (
        "#" +
        [0, 1, 2]
          .map((i) =>
            Math.max(0, Math.min(255, Math.round(a[i] + (b[i] - a[i]) * amount)))
              .toString(16)
              .padStart(2, "0"),
          )
          .join("")
      )
    }
    const relativeLuminance = (colour: string): number => {
      const channels = toChannels(colour).map((value) => {
        const scaled = value / 255
        return scaled <= 0.03928
          ? scaled / 12.92
          : Math.pow((scaled + 0.055) / 1.055, 2.4)
      })
      return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2]
    }
    const contrastRatio = (one: string, two: string): number => {
      const a = relativeLuminance(one)
      const b = relativeLuminance(two)
      return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)
    }
    const separation = (one: string, two: string): number => {
      const a = toChannels(one)
      const b = toChannels(two)
      return Math.sqrt(
        [0, 1, 2].reduce((total, i) => total + (a[i] - b[i]) ** 2, 0),
      )
    }

    const pageColour = computedStyleMap["--light"]
    const labelColour = computedStyleMap["--dark"]
    // Readable against the label text, and clearly not the page itself.
    const readable = (colour: string) =>
      contrastRatio(colour, labelColour) >= 4.5 &&
      contrastRatio(colour, pageColour) >= 1.45

    const sliceSources = [
      computedStyleMap["--secondary"],
      computedStyleMap["--tertiary"],
      computedStyleMap["--darkgray"],
      computedStyleMap["--gray"],
      labelColour,
    ]
    const slicePool: string[] = []
    for (const source of sliceSources) {
      for (let step = 0; step <= 40; step++) {
        const candidate = blend(source, pageColour, step / 40)
        if (readable(candidate) && !slicePool.includes(candidate)) {
          slicePool.push(candidate)
        }
      }
    }

    // Start on the strongest readable tint of the course's main accent, so
    // the chart still looks like this course, then keep taking the colour
    // farthest from everything already chosen.
    let anchorColour = slicePool[0]
    for (let step = 0; step <= 40; step++) {
      const candidate = blend(computedStyleMap["--secondary"], pageColour, step / 40)
      if (readable(candidate)) {
        anchorColour = candidate
        break
      }
    }
    const sliceColours: string[] = anchorColour ? [anchorColour] : []
    while (sliceColours.length < 12 && slicePool.length > 0) {
      let best = slicePool[0]
      let bestGap = -1
      for (const candidate of slicePool) {
        const gap = Math.min(...sliceColours.map((c) => separation(candidate, c)))
        if (gap > bestGap) {
          bestGap = gap
          best = candidate
        }
      }
      if (bestGap <= 0) {
        break
      }
      sliceColours.push(best)
    }

    const pieSliceColours: Record<string, string> = {}
    sliceColours.forEach((colour, index) => {
      pieSliceColours["pie" + (index + 1)] = colour
    })
    pieSliceColours.pieSectionTextColor = labelColour
    pieSliceColours.pieLegendTextColor = labelColour
    pieSliceColours.pieStrokeColor = pageColour
    pieSliceColours.pieOuterStrokeColor = computedStyleMap["--darkgray"]
    // Mermaid softens its own garish defaults by drawing slices at 0.7
    // opacity, blending them 30% into the page. These are already the
    // scheme's own colours, and the dilution broke the contrast the
    // palette was solved for.
    pieSliceColours.pieOpacity = "1"
'''
        content = content.replace(anchor, palette, 1)

        theme_anchor = '        edgeLabelBackground: computedStyleMap["--highlight"],'
        if theme_anchor not in content:
            print("⚠️ Could not find themeVariables to extend; left unchanged.")
            return
        if "...pieSliceColours," not in content:
            content = content.replace(
                theme_anchor, theme_anchor + "\n        ...pieSliceColours,", 1
            )

        with open(mermaid_ts_path, "w", encoding="utf-8") as f:
            f.write(content)
        print("✅ Patched mermaid.inline.ts with a per-scheme pie chart palette")
    except Exception as e:
        print(f"⚠️ Error patching mermaid pie palette: {e}")


def patch_mermaid_pie_title_fit(mermaid_ts_path: Path):
    """
    Stop mermaid clipping the title off a pie chart.

    Mermaid sizes a pie chart's viewBox from the pie and its legend, then
    centres the title on the PIE — which the legend has pushed leftward.
    A title wider than the pie therefore spills past the left edge of the
    viewBox and is silently cut off, while empty space sits on the right.
    It is mermaid's own bug: both WebKit and Chromium show it.

    Nothing in CSS can fix it, because the viewBox is an attribute. So
    after mermaid has drawn, re-fit each pie chart's viewBox to what was
    actually drawn (`getBBox()` covers the title even when it lies outside
    the viewBox). Long titles then widen the chart instead of losing their
    first few words, and short ones lose the wasted margin.

    Only pie charts are touched — they are the ones mermaid mis-measures,
    and re-fitting every diagram would change layouts that are correct.
    Idempotent.
    """
    if not mermaid_ts_path.exists():
        print(f"⚠️ mermaid.inline.ts not found at {mermaid_ts_path}")
        return
    try:
        marker = 'aria-roledescription="pie"'
        with open(mermaid_ts_path, "r", encoding="utf-8") as f:
            content = f.read()

        if marker in content:
            print("ℹ️ Mermaid pie titles already re-fitted (no change).")
            return

        target = "    await mermaid.run({ nodes })"
        if target not in content:
            print("⚠️ Could not find mermaid.run call to patch; left unchanged.")
            return

        replacement = target + "\n" + (
            "\n"
            "    // Mermaid sizes a pie chart from its pie and legend, then\n"
            "    // centres the title on the pie — so a title wider than the pie\n"
            "    // spills outside the viewBox and is silently clipped, with room\n"
            "    // to spare on the right. Re-fit the box to what was drawn.\n"
            "    for (const node of nodes) {\n"
            "      const chart = node.querySelector('svg[aria-roledescription=\"pie\"]')\n"
            "      if (!chart) {\n"
            "        continue\n"
            "      }\n"
            "      const drawn = (chart as SVGGraphicsElement).getBBox()\n"
            "      const pad = 8\n"
            "      chart.setAttribute(\n"
            "        \"viewBox\",\n"
            "        `${drawn.x - pad} ${drawn.y - pad} ${drawn.width + pad * 2} ${drawn.height + pad * 2}`,\n"
            "      )\n"
            "      ;(chart as SVGElement).style.maxWidth = `${drawn.width + pad * 2}px`\n"
            "    }\n"
        )
        content = content.replace(target, replacement, 1)

        with open(mermaid_ts_path, "w", encoding="utf-8") as f:
            f.write(content)
        print("✅ Patched mermaid.inline.ts to re-fit pie chart titles")
    except Exception as e:
        print(f"⚠️ Error patching mermaid pie title fit: {e}")


# Each place in mermaid.inline.ts patch_mermaid_two_looks edits, as the three
# patches above leave it, and what it becomes.
MERMAID_TWO_LOOKS_MARKER = "PLANTOIR-MERMAID-TWO-LOOKS"
_MERMAID_TWO_LOOKS_EDITS = (
    (_MERMAID_ESCAPE_IMPORT, _MERMAID_ESCAPE_IMPORT + """// PLANTOIR-MERMAID-TWO-LOOKS (#1261, #1272)
import {
  DRAWING,
  everyKindsColours,
  finishDrawings,
  keepForPaper,
  lookColour,
  takeFromPaper,
} from "./diagramLooks"
import type { Look } from "./diagramLooks"
"""),
    ("  async function renderMermaid() {\n", "  async function drawIn(look: Look, nodes: HTMLElement[]) {\n"),
    ("window.getComputedStyle(document.documentElement).getPropertyValue(key)", "lookColour(key, look)"),
    ('const darkMode = document.documentElement.getAttribute("saved-theme") === "dark"', 'const darkMode = look === "dark"'),
    # Started twice: what Mermaid makes of Quartz's colours is known only then.
    # getSiteConfig, not getConfig: that still holds the last diagram's own theme line.
    ("    mermaid.initialize({\n", "    const settings: any = {\n"),
    ("        ...pieSliceColours,\n      },\n    })\n", """        ...pieSliceColours,
      },
    }
    mermaid.initialize(settings)
    Object.assign(settings.themeVariables, everyKindsColours(computedStyleMap, mermaid.mermaidAPI.getSiteConfig().themeVariables))
    mermaid.initialize(settings)
"""),
    # Mermaid names a drawing by the clock, a thousandth of a second apart at
    # best: two drawn sooner had one name, and one was put inside the other.
    ("      startOnLoad: false,\n", """      startOnLoad: false,
      deterministicIds: true,
      deterministicIDSeed: " ".repeat(drawings),
"""),
    ("    await mermaid.run({ nodes })\n", "    drawings += nodes.length\n    await mermaid.run({ nodes })\n"),
    ('document.addEventListener("nav", async () => {\n', """// How many have been drawn since the site was opened. Mermaid counts on from the
// length of its seed.
let drawings = 1
// One drawing after another, for the whole visit: Mermaid has one setting of its
// colours, and a link inside the site may be followed while a page still draws. A
// diagram asked for again meanwhile is left to the later one: the site's links may
// put the next page's diagram into the same element.
const asked: WeakMap<HTMLElement, number> = new WeakMap()
let times = 0
let turn: Promise<void> = Promise.resolve()
document.addEventListener("nav", async () => {
  // Set as a link inside the site is followed from this page.
  let left = false
  window.addCleanup(() => {
    left = true
  })
"""),
    ("""  await renderMermaid()
  document.addEventListener("themechange", renderMermaid)
  window.addCleanup(() => document.removeEventListener("themechange", renderMermaid))
""", """  // Each in the look the page had when it was asked for.
  function drawDiagrams(wanted: HTMLElement[]): Promise<void> {
    if (left) return Promise.resolve()
    const look: Look = document.documentElement.getAttribute("saved-theme") === "dark" ? "dark" : "light"
    times += 1
    const mine = times
    for (const node of wanted) {
      asked.set(node, mine)
      node.setAttribute(DRAWING, "")
      takeFromPaper(node)
    }
    const drawn = turn.then(async () => {
      const still = left ? [] : wanted.filter((node) => asked.get(node) === mine)
      if (still.length === 0) return
      // The drawing before this one may have left some.
      still.forEach(takeFromPaper)
      try {
        if (look === "dark") {
          // A diagram that cannot be drawn says so again below.
          await drawIn("light", still).catch(() => {})
          finishDrawings(still)
          keepForPaper(still)
        }
        await drawIn(look, still)
      } catch (error) {
        // What a drawing stood in goes with the page that is left.
        if (!left) throw error
      } finally {
        finishDrawings(still)
        for (const node of still) {
          if (asked.get(node) === mine) node.removeAttribute(DRAWING)
        }
      }
    })
    turn = drawn.catch(() => {})
    return drawn
  }
  const renderMermaid = () => drawDiagrams(Array.from(nodes))
  // For a quiz's explanation, drawn again as it is shown (quiz.inline.ts).
  ;(window as any).plantoirDrawDiagrams = drawDiagrams
  window.addCleanup(() => delete (window as any).plantoirDrawDiagrams)

  await renderMermaid()
  // What follows is for the page's own diagrams, and may find none of them.
  if (left) return
  document.addEventListener("themechange", renderMermaid)
  window.addCleanup(() => document.removeEventListener("themechange", renderMermaid))
"""),
)


def patch_mermaid_two_looks(mermaid_ts_path: Path):
    """
    Draw each diagram so that its words can be read in the light look and in
    the dark (#1272), and on a dark page keep a light drawing of it ready for
    paper (#1261, ruling 380). What it calls is in diagramLooks.ts.

    After the three patches above, whose lines it edits. Idempotent; all of
    its edits or none.
    """
    if not mermaid_ts_path.exists():
        print(f"⚠️ mermaid.inline.ts not found at {mermaid_ts_path}")
        return
    try:
        text = mermaid_ts_path.read_text(encoding="utf-8")
        if MERMAID_TWO_LOOKS_MARKER in text:
            return
        for old, _ in _MERMAID_TWO_LOOKS_EDITS:
            if text.count(old) != 1:
                print("⚠️ Could not give diagrams their light and dark looks: the part of the site that draws diagrams has changed shape.")
                return
        for old, new in _MERMAID_TWO_LOOKS_EDITS:
            text = text.replace(old, new)
        mermaid_ts_path.write_text(text, encoding="utf-8")
    except (OSError, UnicodeError) as error:
        print(f"⚠️ Could not give diagrams their light and dark looks: {error}")


# The five steps of the map, each as (fill, label). CHOSEN BY MEASUREMENT,
# not by eye: two shades that look obviously different in a list of
# swatches can be nearly the same colour in fact, which is how a deep red
# and a deep orange came to sit side by side on the map looking alike. The
# scale was searched — every combination of candidate shades in these five
# families, scored on the perceptual distance (CIEDE2000) between EVERY
# pair, and rejected outright unless each label cleared 4.5:1 against its
# own fill. Colour is the only visual carrier of the count here, so the
# same distances were measured again through simulations of the two common
# forms of red-green colour blindness; a scale that separates for most
# readers and collapses for the rest has not solved the problem.
#
# What that search settled, and why it is not the obvious answer: a
# mid-tone red fails BOTH labels — too dark for ink, too light for white —
# so red and orange cannot both be mid-tone, and the only way to hold them
# apart is to separate them by lightness as well as hue. Hence a deep red
# carrying white and a bright orange carrying dark ink. The closest pair
# any ordinary-sighted reader now sees is ΔE 31, against ΔE 10 before.
COVERAGE_LEVELS = [
    ("#7f1d1d", "#ffffff"),   # not yet addressed
    ("#f97316", "#1f2937"),   # addressed once
    ("#facc15", "#1f2937"),   # addressed twice
    ("#15803d", "#ffffff"),   # addressed three times
    ("#1e3a8a", "#ffffff"),   # addressed four or more times
]


def append_coverage_styles(base_scss_path: Path):
    """
    Styles for the curriculum coverage map, appended to the site's base.scss.
    The block itself is `coverage_stylesheet()`, which the map Plantoir shows
    for a section (#793, `coverage_tab_page`) uses too, so the two maps cannot
    drift apart in colour, ring or spacing.

    Colours are fixed rather than taken from the theme: the map's whole job
    is a graded reading from red through green to navy, and a colour scheme
    that recoloured it would destroy the meaning. The cells print no counts
    — the count reaches a screen reader through each cell's label, and a
    teacher reads it off the hover preview.

    The block always goes at the end of the file, so an earlier one is
    REPLACED rather than skipped: a stylesheet that survives from a previous
    build must still pick up a change made since.
    """
    if not base_scss_path.exists():
        return
    text = base_scss_path.read_text(encoding="utf-8")
    if COVERAGE_STYLES_MARKER in text:
        text = text[:text.index(COVERAGE_STYLES_MARKER)].rstrip() + "\n"
    text += "\n\n" + coverage_stylesheet()
    base_scss_path.write_text(text, encoding="utf-8")
    print("✅ Appended curriculum coverage map styles to base.scss")


COVERAGE_STYLES_MARKER = "/* === curriculum coverage map === */"


WORD_COLOURS_START = "/* === the colours of words (#1195) === */"
WORD_COLOURS_END = "/* === end of the colours of words === */"

# The band is as wide as the list, as the drawing the owner chose is; the name
# stays where it was, level with its neighbours, because the band's own room at
# the left is taken back by the margin. Not at the top level of the list, where
# the list's edge would cut the band off. `!important` answers `a:hover`'s.
WORD_COLOUR_RULES = """/* The link pointed at, by the mouse or by the keyboard. */
a:hover,
a:focus-visible {
  color: var(--pl-pointed-at) !important;
}
/* These are drawn faded at rest; faded, the colour would not read. */
.explorer .explorer-content ul li > a:hover,
.explorer .explorer-content ul li > a:focus-visible,
.toc .toc-content ul > li > a:hover,
.toc .toc-content ul > li > a:focus-visible {
  opacity: 1;
}
/* The date line under a page's title. The other small grey words are in
   support/quartz/components/styles; lines keep --gray. */
.content-meta {
  color: var(--pl-grey-words);
}
/* Words Quartz fades by opacity, which no colour can make up for: the date in
   a list of pages, a heading of the page's contents that is not in view, and
   the footer. A real colour, at full strength. */
.toc .toc-content ul > li > a:not(.in-view) {
  opacity: 1;
  color: var(--pl-grey-words);
}
li.section-li > .section > .meta {
  opacity: 1;
  color: var(--pl-list-dates);
}
footer {
  opacity: 1;
  color: var(--pl-footer-words);
}
/* The heading in view, told from the others by its strength alone. */
.toc .toc-content ul > li > a.in-view {
  opacity: 1;
}
footer p,
footer ul,
footer ol,
footer li {
  color: var(--pl-footer-words);
}
footer a {
  color: var(--pl-footer-link);
}
/* A picture there is as it was. */
footer img {
  opacity: 0.7;
}
/* Tags, on their tinted pill. */
a.internal.tag-link {
  color: var(--pl-tag);
}
a.internal.tag-link:hover,
a.internal.tag-link:focus-visible {
  color: var(--pl-tag-pointed-at) !important;
}
.search .result-card .match-tag {
  color: var(--pl-tag-matched) !important;
}
.search .result-card .tags p:not(.match-tag) {
  color: var(--pl-tag-in-results) !important;
}
/* The page you are on, in the list at the side. */
.explorer .explorer-content ul li > a.active,
.explorer .explorer-content ul li > a.active:hover,
.explorer .explorer-content ul li > a.active:focus-visible {
  color: var(--pl-current-page) !important;
}
.explorer .explorer-content ul li > a.active {
  display: block;
  padding: 1px 6px;
  border-radius: 5px;
  background-color: var(--pl-current-page-band);
}
.explorer .explorer-content .folder-outer > ul > li > a.active {
  margin-left: -6px;
}
"""


def word_colour_stylesheet(colours: dict) -> str:
    """The rules above and the colours they wear, for one scheme's
    {lightMode, darkMode} (#1195, rulings 239.2, 239.3 and 255.2;
    scheme_colours.word_colours)."""
    lines = [WORD_COLOURS_START]
    for selector, look in ((":root", "lightMode"), (':root[saved-theme="dark"]', "darkMode")):
        lines.append(selector + " {")
        made = scheme_colours.word_colours(colours.get(look) or {}, on_dark_page=look == "darkMode")
        for name, value in made.items():
            if isinstance(value, str) and re.fullmatch(r"[#(),.%\w\s-]+", value):
                lines.append(f"  --pl-{name}: {value};")
        lines.append("}")
    return "\n".join(lines) + "\n" + WORD_COLOUR_RULES + WORD_COLOURS_END + "\n"


def append_word_colour_styles(base_scss_path: Path, colours: dict):
    """Writes `word_colour_stylesheet` into the site's base.scss, in place of
    the one an earlier build wrote, so a scheme changed since is followed.
    Called before `append_coverage_styles`, whose block stays last."""
    if not base_scss_path.exists():
        return
    text = base_scss_path.read_text(encoding="utf-8")
    if WORD_COLOURS_START in text and WORD_COLOURS_END in text:
        before, rest = text.split(WORD_COLOURS_START, 1)
        after = rest.split(WORD_COLOURS_END, 1)[1]
        text = before.rstrip() + "\n" + after
    if COVERAGE_STYLES_MARKER in text:
        text = text[:text.index(COVERAGE_STYLES_MARKER)]
    text = text.rstrip() + "\n\n" + word_colour_stylesheet(colours)
    base_scss_path.write_text(text, encoding="utf-8")
    print("✅ Wrote the colours of words into base.scss")


def coverage_stylesheet() -> str:
    """
    The coverage map's CSS, from its marker line to the end: plain CSS (no
    SCSS syntax), reading three theme variables, `--lightgray`, `--gray` and
    `--dark`, which Quartz defines on a site and `coverage_tab_page` defines
    from the section's colour scheme.
    """
    marker = COVERAGE_STYLES_MARKER

    # Both rules for a step come from the one definition above, so a fill
    # can never end up wearing a label that was chosen for a different
    # fill. The hover rule needs its own `!important` for the reason
    # explained beside it: Quartz recolours hovered links with one.
    level_rules = []
    level_hover_rules = []
    for level, (fill, label) in enumerate(COVERAGE_LEVELS):
        level_rules.append(f".coverage-{level} {{ background: {fill}; color: {label}; }}")
        level_hover_rules.append(
            f".coverage-{level}:hover,\n"
            f".coverage-{level}:focus-visible {{ color: {label} !important; }}")
    level_rules = "\n".join(level_rules)
    level_hover_rules = ("/* Each step keeps the label it wears at rest. */\n"
                         + "\n".join(level_hover_rules))

    return f"""{marker}
.coverage-panel {{
  /* The cell colours are fixed on purpose — the graded reading is the
     whole point (see COVERAGE_LEVELS) — but the page behind them is not. Plantoir's colour
     schemes run from near-white to near-black, so the darkest step had
     nothing to sit against in one scheme and the pale yellow one had
     nothing in another. The panel gives every scheme the same neutral
     ground, taken from the theme's OWN light grey: a light grey in light
     schemes, a dark grey in dark ones, by construction rather than by a
     second palette we would have to keep in step. */
  background: var(--lightgray);
  border-radius: 0.6rem;
  padding: 1.2rem 1.3rem 1.1rem;
  margin: 1.4rem 0;
  /* Hug the map instead of taking the whole column. A div is block-level,
     so a four-strand course drew a panel as wide as the article with two
     thirds of it empty. `fit-content` is min(max-content, available), so
     a map too wide for the column still gets the full width and still
     wraps — the panel only shrinks when there is something to shrink to. */
  width: fit-content;
  max-width: 100%;
}}
.coverage-map {{
  display: flex;
  flex-wrap: wrap;
  /* Wide enough that two ringed cells in neighbouring columns keep clear
     air between their outlines — the ring is 3px with a 2px offset, so
     each side needs at least 5px and the eye wants more. */
  gap: 1.4rem;
  align-items: flex-start;
  margin: 0;
}}
.coverage-strand {{
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  min-width: 4.6rem;
}}
.coverage-letter {{
  font-weight: 700;
  font-size: 1.1rem;
  text-align: center;
  padding-bottom: 0.1rem;
}}
.coverage-chips {{
  display: flex;
  gap: 0.15rem;
  justify-content: center;
  margin-bottom: 0.35rem;
  flex-wrap: wrap;
}}
.coverage-chip {{
  font-size: 0.62rem;
  line-height: 1;
  padding: 0.18rem 0.24rem;
  border-radius: 0.2rem;
  color: #fff;
  text-decoration: none;
  background: #6b7280;
}}
/* The chips answer a different question — is this overall expectation
   assessed at all — but they answer it in the map's own red and green, so
   the page does not use two reds. Taken from the scale above rather than
   written out again, so they cannot fall out of step with it. */
.coverage-chip-yes {{ background: {COVERAGE_LEVELS[3][0]}; }}
.coverage-chip-no {{ background: {COVERAGE_LEVELS[0][0]}; }}
.coverage-cell {{
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 0.5rem 0.65rem;
  border-radius: 0.22rem;
  font-size: 0.72rem;
  line-height: 1.1;
  text-decoration: none;
  color: #fff;
  background: #9ca3af;
  /* A hairline so every cell keeps its shape whatever it is sitting on.
     The ramp spans near-white yellow to near-black green, so no single
     neutral ground can hold all five away from the page: on a dark
     scheme the darkest step all but vanished into the panel. Drawn in
     the theme's mid grey, which is mid in BOTH light and dark schemes,
     so it separates the pale end and the dark end at once. Inset, so it
     costs no layout and cannot be confused with the assessed ring. */
  box-shadow: inset 0 0 0 1px var(--gray);
}}
.coverage-code {{ font-weight: 600; }}
{level_rules}
/* Hovering. Quartz recolours any hovered link to the theme's accent —
   `color: var(--tertiary) !important` — which on a cell whose meaning IS
   its background reads as a contrast failure at exactly the moment the
   teacher is trying to read it: on the yellow level the label went from
   near-black to a pale sage, about 1.4:1. So the label's colour is pinned
   to what it already was (the `!important` is theirs, and only an
   `!important` can answer it), and the hover shows itself by lightening
   the BACKGROUND instead — a translucent white wash that composites over
   whatever level colour the cell carries.

   The lift to z-index 1000 is not decoration. Quartz appends its hover
   preview INSIDE the link being hovered, so the preview can only rank
   against that link's own children; the sidebar carries z-index 1 and
   painted over it. Lifting the hovered cell takes its preview along. */
.coverage-cell,
a.coverage-chip {{ position: relative; }}
.coverage-cell:hover,
.coverage-cell:focus-visible,
a.coverage-chip:hover,
a.coverage-chip:focus-visible {{
  z-index: 1000;
  color: #fff !important;
  /* Gentle on purpose, and the strength was measured rather than
     guessed. Lightening the field a white label sits on COSTS that label
     contrast, so a wash heavy enough to be obvious took the two
     mid-ramp colours from marginal to unreadable. This much is plainly
     visible on the dark cells — where most of a healthy course's map
     lives — and costs the worst-off label about half a point. */
  background-image: linear-gradient(rgba(255, 255, 255, 0.12),
                                    rgba(255, 255, 255, 0.12));
}}
{level_hover_rules}
/* Assessed work is marked by a ring OUTSIDE the cell, with a gap.
   Inset rings were tried twice and failed both times: drawn on top of the
   cell's own colour they read as a hairline, and no single tone works
   against five fixed colours. Moving the ring outside solves both — the
   gap separates it from the cell colour entirely, and `var(--dark)` is
   the theme's own text colour, so it contrasts with the page background
   in every Plantoir colour scheme, light or dark, by construction. */
.coverage-cell[data-assessed="true"],
.coverage-key[data-assessed="true"] {{
  outline: 3px solid var(--dark);
  outline-offset: 2px;
}}
.coverage-rule {{
  border: none;
  /* Mid grey, not the theme's light grey: the panel IS that light grey
     now, and a rule drawn in it would be invisible. */
  border-top: 1px solid var(--gray);
  margin: 1.3rem 0 1rem;
  width: 100%;
}}
.coverage-legend {{
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.4rem;
  margin: 0;
  font-size: 0.85rem;
  /* Containment prevents the long legend text from expanding the panel's
     intrinsic width: the panel width is set by the expectation columns
     above, and the legend wraps to fit that width. */
  contain: inline-size;
  min-width: 100%;
}}
.coverage-legend-row {{
  display: flex;
  align-items: flex-start;
  /* 0.75rem provides comfortable breathing room between the swatch and
     the label text, particularly for the assessed swatch whose 3px outline
     + 2px offset extends 5px outward. */
  gap: 0.75rem;
  width: 100%;
}}
.coverage-key {{
  display: inline-block;
  width: 1.7rem;
  height: 1.35rem;
  border-radius: 0.22rem;
  flex: none;
  margin-top: 0.05rem;
  /* The key swatches are the same five colours, so they need the same
     hairline for the same reason. */
  box-shadow: inset 0 0 0 1px var(--gray);
}}
.coverage-legend-label {{
  flex: 1 1 auto;
  min-width: 0;
  line-height: 1.35;
}}
"""


def patch_render_page_transclude_title(render_page_tsx_path: Path):
    """
    Change tagName: "h1" to tagName: page.frontmatter?.transcludeTitleSize ?? "h1"
    in the node.children = [ { type: "element", tagName: "h1", ... } ] block.
    """
    if not render_page_tsx_path.exists():
        print(f"⚠️ renderPage.tsx not found at {render_page_tsx_path}")
        return
    try:
        with open(render_page_tsx_path, "r", encoding="utf-8") as f:
            content = f.read()

        # Target the first occurrence within node.children creation
        pattern_specific = re.compile(
            r'(node\.children\s*=\s*\[\s*\{\s*type:\s*"element",\s*tagName:\s*)"h1"(\s*,\s*properties:\s*\{\s*\}\s*,\s*children\s*:\s*\[)',
            flags=re.DOTALL
        )
        replaced = pattern_specific.sub(
            r'\1page.frontmatter?.transcludeTitleSize ?? "h1"\2',
            content,
            count=1
        )

        if replaced == content:
            # Fallback: replace the first tagName: "h1" occurrence only
            pattern_fallback = re.compile(r'(tagName:\s*)"h1"')
            replaced, n = pattern_fallback.subn(
                r'\1page.frontmatter?.transcludeTitleSize ?? "h1"',
                content,
                count=1
            )
            if n == 0:
                print('ℹ️ Could not locate target \'tagName: "h1"\' to replace in renderPage.tsx (no change).')
                return

        result = toolchain_paths.write_file(str(render_page_tsx_path), replaced.encode("utf-8"))
        if result.returncode != 0:
            print("❌ Failed to patch renderPage.tsx for transcludeTitleSize:", result.stderr.decode())
        else:
            print("✅ Patched renderPage.tsx to use frontmatter transcludeTitleSize for tagName")
    except Exception as e:
        print(f"⚠️ Error patching renderPage.tsx: {e}")
# --- END ADD ---

# The anchor comment is only proof of anything if it sits directly above the
# `const omit = new Set(...)` it is documenting — i.e. the string a plain
# `grep` (and, until this hardening, `ensure_quartz_layout_anchor` itself)
# accepts on its own can exist while the Set has drifted away from it (a
# hand-edit, a future Quartz upstream reshuffle) with nothing left to wire the
# hidden list into `filterFn`. Deliberately loose about what follows "Set" —
# it only needs to prove the marker and the Set are adjacent, the same pairing
# `update_quartz_layout`'s own `pattern_omit` requires to ever touch this Set.
#
# Two things this deliberately does NOT tolerate, because nothing in this
# codebase ever writes either shape and both are cheap to add back if that
# ever changes: a blank line between the anchor and the `const` (every writer
# — `_patch_explorer_with_anchor`, `EXPLORER_BLOCK`, `update_quartz_layout`'s
# own rewrite — puts them on consecutive lines), and a type-annotation form
# (`const omit: Set<string> = new Set(...)`) rather than a generic on `Set`
# itself. A hand-edit into either shape would make a healthy file fail this
# check and refuse to build — noted here rather than silently, so whoever
# hits it knows this is why, not a new bug.
#
# verify.sh's Explorer-anchor check (§4b) must accept exactly the same shapes
# this does — mirror any change here into that grep pattern too, and vice
# versa, or the Docker image and the Windows-native build start disagreeing
# about what "wired" means.
_ANCHOR_STRUCTURE_RE = re.compile(
    r'//[ \t]*CQ4T-OMIT-ANCHOR:[^\n]*\n'   # the whole marker line, same line only —
    r'[ \t]*const[ \t]+omit[ \t]*=[ \t]*new[ \t]+Set',  # — not `.` in DOTALL mode, which
)                                            # would let the anchor "match" a Set
                                             # pages of unrelated code away.


def _anchor_is_structurally_wired(txt: str) -> bool:
    return "CQ4T-OMIT-ANCHOR" in txt and bool(_ANCHOR_STRUCTURE_RE.search(txt))


# --- HARDENING TWEAK #2: Preflight to ensure omit anchor exists --------------
def ensure_quartz_layout_anchor(quartz_layout_path: Path) -> bool:
    """
    Make sure quartz.layout.ts carries the Explorer filter that hides pages.

    This is the one preflight that must never be allowed to "pass anyway".
    What it guards is the teacher's hide list: the Explorer's `filterFn` and
    the `CQ4T-OMIT-ANCHOR` marker inside it. Later on, `update_quartz_layout`
    only rewrites the CONTENTS of that Set — it cannot create the filter that
    reads it.

    It used to warn and inject a bare `const omit = new Set([])` "to unblock
    the build". That is worse than failing, and it shipped: the Set was then
    populated, NOTHING consumed it, the build succeeded, and everything the
    teacher had hidden from the sidebar — Curriculum, Learning Goals — was
    listed in it on the class site. The build printed two lines about it and carried on.

    The block belongs to `setup_course.py`, which is also where the identical
    patch runs at course-creation time; it is imported rather than copied so
    the two cannot drift. Baked into the image as well (see the Dockerfile),
    so a freshly created container has it from birth — that is the real fix,
    and this is the belt to its braces for containers that predate it.

    The check is STRUCTURAL, not a bare substring match (`_anchor_is_
    structurally_wired`, added after an adversarial review of this fix on
    2026-08-23 flagged the gap): a file can contain the literal string
    "CQ4T-OMIT-ANCHOR" while the comment has drifted away from the `omit` Set
    it was documenting — e.g. a hand-edit, or a future Quartz upstream
    reshuffle inside `Component.Explorer({...})` that none of
    `_patch_explorer_with_anchor`'s three regex strategies produce cleanly.
    A bare substring check would report success while `update_quartz_layout`
    silently inserts a brand-new, disconnected `omit` Set at the top of the
    file on its next write (its own fallback for "pattern not found") — the
    hidden-page list would be written and never consulted, which is exactly
    the failure this whole preflight exists to catch.
    """
    if not quartz_layout_path.exists():
        print(f"❌ quartz.layout.ts not found at {quartz_layout_path}")
        return False

    txt = quartz_layout_path.read_text(encoding="utf-8")
    if _anchor_is_structurally_wired(txt):
        return True

    if "CQ4T-OMIT-ANCHOR" in txt:
        print("⚠️ The Explorer's hide filter marker is present in quartz.layout.ts")
        print("   but is no longer attached to a live omit Set — repairing it")
        print("   before building, since without it pages you have hidden would")
        print("   appear in your site's sidebar.")
    else:
        print("⚠️ The Explorer's hide filter is missing from quartz.layout.ts.")
        print("   Repairing it before building — without it, pages you have")
        print("   hidden would appear in your site's sidebar.")

    try:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from setup_course import _patch_explorer_with_anchor
        repaired, changed = _patch_explorer_with_anchor(txt)
    except Exception as exc:
        print(f"❌ Could not load the Explorer patch: {exc}")
        return False

    if not changed or not _anchor_is_structurally_wired(repaired):
        print("❌ Could not restore the Explorer's hide filter.")
        return False

    quartz_layout_path.write_text(repaired, encoding="utf-8")
    print("✅ Restored the Explorer's hide filter.")
    return True


def _same_stored_name(first: str, second: str) -> bool:
    """Whether two `hidden` entries name the same item, the way the sidebar's
    filter compares them: ignoring case and Unicode normalisation."""
    import unicodedata
    return (unicodedata.normalize("NFC", str(first)).lower()
            == unicodedata.normalize("NFC", str(second)).lower())


def names_the_sidebar_hides(hidden_list: list, coverage_titles: list = None) -> list:
    """The teacher's `hidden` list plus what the build always hides from the
    sidebar, as STORED names (issue #265). Nothing here is written back to
    course_config.json.

    `coverage_titles` are the maps this build wrote (#128: one per curriculum
    folder). `Curriculum Coverage` is hidden whatever they are, so a map
    switched off — or a teacher's leftover page by that name — never shows."""
    names = list(hidden_list)
    # 'Media' is always hidden — checked in any spelling, or a config that
    # already says "media" would gain a SECOND entry for the same directory
    # every build.
    if not any(_is_media_name(name) for name in names):
        names.append("Media")
    # The Curriculum Coverage page is reached from Key Links, deliberately.
    # It is a teacher's instrument rather than a place students navigate to,
    # and it sits at the content root, so without this it would appear in
    # the sidebar above the folders — the most prominent position on the
    # site, for the page that needs it least. By its FILE name: the filter
    # matches a top-level file on its path, `.md` included, and the page's
    # file is named after its title.
    titles = [COVERAGE_PAGE_TITLE]
    for title in coverage_titles or []:
        if title not in titles:
            titles.append(title)
    for title in titles:
        coverage_file_name = title + ".md"
        if not any(_same_stored_name(name, coverage_file_name) for name in names):
            names.append(coverage_file_name)
    return names


def ensure_sidebar_hide_rule_current(quartz_layout_path: Path) -> bool:
    """
    Bring a section's quartz.layout.ts up to the current sidebar hide rule
    (issue #265), or say it cannot. Idempotent: a file that already carries
    `setup_course.HIDE_RULE_MARKER` is left byte for byte as it is.

    Each section's layout is a COPY made once, when the section is first
    built, so a change to `EXPLORER_BLOCK` reaches new sections only. On the
    mac the copy usually dies with the container (a changed toolchain gets a
    new container and a fresh copy from the image, which already has the new
    rule); on Windows the build folder persists, and this is where the
    change actually lands.

    Every `Component.Explorer({...})` block is replaced with the current one
    — the Set's contents and `folderClickBehavior` are rewritten on every
    build anyway, after this. The result must carry the marker in every
    block and a wired anchor, or the build refuses rather than guessing at a
    hand-edited file.
    """
    if not quartz_layout_path.exists():
        print(f"❌ quartz.layout.ts not found at {quartz_layout_path}")
        return False
    try:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from setup_course import EXPLORER_BLOCK, HIDE_RULE_MARKER
    except Exception as exc:
        print(f"❌ Could not load the sidebar's hide rule: {exc}")
        return False

    txt = quartz_layout_path.read_text(encoding="utf-8")
    explorer_count = txt.count("Component.Explorer(")
    if explorer_count > 0 and txt.count(HIDE_RULE_MARKER) == explorer_count:
        return True

    block_pattern = re.compile(r'Component\.Explorer\(\s*\{[\s\S]*?\}\s*\)')

    def _current_block(_match: re.Match) -> str:
        return EXPLORER_BLOCK

    repaired, replaced = block_pattern.subn(_current_block, txt)
    wired = _anchor_is_structurally_wired(repaired)
    marked = repaired.count(HIDE_RULE_MARKER)
    if replaced == 0 or not wired or marked != repaired.count("Component.Explorer("):
        print("❌ Could not bring the sidebar's hide rule up to date in quartz.layout.ts.")
        return False

    quartz_layout_path.write_text(repaired, encoding="utf-8")
    print("✅ Brought the sidebar's hide rule up to date (hidden items are now matched by file name, top level only).")
    return True


def stop_unless_the_sidebar_hides(quartz_layout_path: Path) -> None:
    """End the build when the site's sidebar would show what the teacher hid."""
    # HARDENING: the hide filter must exist. A build that cannot guarantee it
    # is a build that would publish pages the teacher hid, so it stops here
    # rather than producing a site that looks finished and is not.
    if not ensure_quartz_layout_anchor(quartz_layout_path):
        print()
        print("❌ Refusing to build: the Explorer's hide filter could not be")
        print("   established, so anything you have hidden would appear in")
        print("   your site's sidebar. Run setup.sh for this course to restore it.")
        sys.exit(1)
    # And it must be the CURRENT rule. This file is a copy made when the
    # section was first built, so a changed rule reaches an existing section
    # only through this repair (ALWAYS section, idempotent).
    if not ensure_sidebar_hide_rule_current(quartz_layout_path):
        print()
        print("❌ Refusing to build: the sidebar's hide rule could not be")
        print("   brought up to date, so what you have hidden would appear")
        print("   in your site's sidebar. Run setup.sh for this course to restore it.")
        sys.exit(1)


# -----------------------------------------------------------------------------

# --- NEW ADD: Patch Explorer.tsx to wire expand-on-navigate flag -------------
def patch_explorer_tsx_expand_behavior(explorer_tsx_path: Path):
    """
    Ensures Explorer.tsx reads expandOnFolderClick from course_config.json and exposes it via
    data-expand-on-navigate, so explorer.inline.ts can decide whether to auto-open on navigation.
    Idempotent.
    """
    if not explorer_tsx_path.exists():
        print(f"⚠️ Explorer.tsx not found at {explorer_tsx_path}")
        return
    try:
        src = explorer_tsx_path.read_text(encoding="utf-8")
        changed = False

        # Inject const expandOnFolderClick = courseConfig.expandOnFolderClick ?? true
        if "expandOnFolderClick" not in src:
            # Prefer inserting after expandableList definition
            src2, n = re.subn(
                r'(const\s+expandableList\s*=\s*courseConfig\.expandable\s*\?\?\s*\[\]\s*)',
                r'\1\n\nconst expandOnFolderClick = courseConfig.expandOnFolderClick ?? true\n',
                src, count=1
            )
            if n == 0:
                # Fallback: insert after courseConfig import
                src2, n = re.subn(
                    r'(import\s+courseConfig\s+from\s+["\'][^"\']*course_config\.json["\']\s*)',
                    r'\1\nconst expandOnFolderClick = courseConfig.expandOnFolderClick ?? true\n',
                    src, count=1
                )
            if src2 != src:
                src = src2
                changed = True

        # Add data-expand-on-navigate to wrapper div
        if "data-expand-on-navigate" not in src:
            src2, n = re.subn(
                r'(<div\s+class=\{classNames\(displayClass,\s*"explorer"\)\}[^>]*?)>',
                r'\1 data-expand-on-navigate={expandOnFolderClick}>',
                src, flags=re.DOTALL, count=1
            )
            if n > 0:
                src = src2
                changed = True

        if changed:
            result = toolchain_paths.write_file(str(explorer_tsx_path), src.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch Explorer.tsx:", result.stderr.decode())
            else:
                print("✅ Patched Explorer.tsx to wire expand-on-navigate flag")
        else:
            print("ℹ️ Explorer.tsx already has expand-on-navigate wiring (no change).")

    except Exception as e:
        print(f"⚠️ Error patching Explorer.tsx: {e}")
# -----------------------------------------------------------------------------

# --- NEW ADD: Patch explorer.inline.ts to honor expand-on-navigate -----------
def patch_explorer_inline_expand_on_navigate(inline_path: Path):
    """
    Ensures explorer.inline.ts:
      - adds 'expandOnNavigate: boolean' to ParsedOptions
      - reads dataset.expandOnNavigate into opts
      - gates auto-open on navigate with opts.expandOnNavigate
    Idempotent.
    """
    if not inline_path.exists():
        print(f"⚠️ explorer.inline.ts not found at {inline_path}")
        return
    try:
        src = inline_path.read_text(encoding="utf-8")
        changed = False

        # 1) Interface: add field if missing
        if "expandOnNavigate" not in src:
            src = re.sub(
                r'(interface\s+ParsedOptions\s*\{)([\s\S]*?)(\})',
                lambda m: m.group(1) + m.group(2) + "\n  expandOnNavigate: boolean\n" + m.group(3),
                src, count=1
            )
            changed = True

        # 2) opts object: add property if missing
        if "expandOnNavigate:" not in src:
            src = re.sub(
                r'(const\s+opts\s*:\s*ParsedOptions\s*=\s*\{[\s\S]*?)(\n\s*\})',
                r'\1\n      expandOnNavigate: (explorer.dataset.expandOnNavigate ?? "true") == "true",\2',
                src, count=1
            )
            changed = True

        # 3) Gate auto-open on navigate
        if re.search(r'if\s*\(\s*!isCollapsed\s*\|\|\s*folderIsPrefixOfCurrentSlug\s*\)\s*\{', src):
            src = re.sub(
                r'if\s*\(\s*!isCollapsed\s*\|\|\s*folderIsPrefixOfCurrentSlug\s*\)\s*\{',
                r'if (!isCollapsed || (opts.expandOnNavigate and folderIsPrefixOfCurrentSlug)) {',
                src, count=1
            )
            # Fix accidental 'and' if TS; replace with '&&'
            src = src.replace(' and folderIsPrefixOfCurrentSlug', ' && folderIsPrefixOfCurrentSlug')
            changed = True
        elif "opts.expandOnNavigate" not in src:
            # If condition already changed differently, we won't force it
            pass

        if changed:
            result = toolchain_paths.write_file(str(inline_path), src.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch explorer.inline.ts:", result.stderr.decode())
            else:
                print("✅ Patched explorer.inline.ts to honor expand-on-navigate")
        else:
            print("ℹ️ explorer.inline.ts already supports expand-on-navigate (no change).")

    except Exception as e:
        print(f"⚠️ Error patching explorer.inline.ts: {e}")

SIDEBAR_SCROLL_MARKER = "PLANTOIR-SIDEBAR-SCROLL"

# Quartz v4.5.0's own line in explorer.inline.ts, exactly (patches/ keeps it).
_SIDEBAR_SCROLL_OLD = 'activeElement.scrollIntoView({ behavior: "smooth" })'

# What replaces it. scrollIntoView scrolls EVERY scrollable ancestor, and the
# sidebar is sticky and as tall as the window, so on a long page it moved the
# page itself 300-600 px as it opened, and on any page it slid a CLOSED
# folder's hidden list toward a row nobody could see (#611). This moves only
# the sidebar's own list, at once, centring the entry, and only when the
# entry is in an open folder and out of view.
_SIDEBAR_SCROLL_NEW = """// PLANTOIR-SIDEBAR-SCROLL (#611): bring the current page's entry into view
        // in the sidebar's own list only, at once, and only when it can be seen.
        let insideClosedFolder = false
        let folder = activeElement.closest(".folder-outer")
        while (folder) {
          if (!folder.classList.contains("open")) insideClosedFolder = true
          folder = folder.parentElement ? folder.parentElement.closest(".folder-outer") : null
        }
        if (!insideClosedFolder) {
          const listBox = explorerUl.getBoundingClientRect()
          const entryBox = activeElement.getBoundingClientRect()
          const alreadyInView = entryBox.top >= listBox.top && entryBox.bottom <= listBox.bottom
          if (!alreadyInView) {
            explorerUl.scrollTop +=
              entryBox.top - listBox.top - (explorerUl.clientHeight - entryBox.height) / 2
          }
        }"""


def patch_explorer_scroll_in_sidebar_only(inline_path, printer=print) -> bool:
    """
    Stop the sidebar moving the page when a page opens (#611): replace
    Quartz's scrollIntoView of the current page's entry with a scroll of the
    sidebar's own list. Every build, so a section staged before the fix heals
    on its next preview. Idempotent (its own marker). Answers whether the
    file changed; a file of another shape is said once and left alone.
    """
    path = Path(inline_path)
    try:
        text = path.read_text(encoding="utf-8")
    except OSError as error:
        printer(f"⚠️ Could not stop the sidebar moving the page: explorer.inline.ts could not be read ({error})")
        return False
    if SIDEBAR_SCROLL_MARKER in text:
        return False
    if text.count(_SIDEBAR_SCROLL_OLD) != 1:
        printer("⚠️ Could not stop the sidebar moving the page: explorer.inline.ts has changed shape, "
                "so a page may still jump as it opens.")
        return False
    text = text.replace(_SIDEBAR_SCROLL_OLD, _SIDEBAR_SCROLL_NEW, 1)
    try:
        path.write_text(text, encoding="utf-8")
    except OSError as error:
        printer(f"⚠️ Could not stop the sidebar moving the page: {error}")
        return False
    printer("✅ Patched explorer.inline.ts so the sidebar scrolls only itself")
    return True


# The side lists' labels (#1085 F1). The ONE place that makes this change:
# every build runs it over the section's own copy (so a scaffold copied
# before it, under /tmp/quartz-builds or a Windows build folder, heals
# itself), the Dockerfile over /opt/quartz, fetch-runtime.ps1 over the
# Windows runtime.
OVERFLOW_LIST_IDS_MARKER = "CQ4T-OVERFLOW-IDS: v1"

# Stock Quartz v4.5.0 draws a random label; a scaffold patched by a released
# version carries the single fixed label "j8p48f", shared by every list.
_OVERFLOW_LIST_ID_LINE = re.compile(
    r'^([ \t]*)const\s+id\s*=\s*(?:(?:\w+\.)?randomIdNonSecure\s*\(\s*\)|["\']j8p48f["\'])[ \t]*;?[ \t]*(?=\r?$)',
    re.MULTILINE,
)


def patch_overflow_list_ids(tsx_path: Path) -> bool:
    """
    Give each overflow list (Explorer, Table of Contents, Backlinks) a label
    from a counter, `overflow-1`, `overflow-2`, ..., instead of Quartz's
    random one. The counter moves in the list's factory, which runs once per
    component as quartz.layout.ts makes the site's components, before any
    page is drawn: the order is the layout's, the same on every build, and
    does not depend on which pages are built or in what order. Each list on
    a page gets its own label, so `getElementById` finds each list's own fade.

    Idempotent. True when the file carries the counter; False (and said) when
    it is missing or of a shape this does not know, which is left untouched.
    """
    if not tsx_path.exists():
        print(f"⚠️ OverflowList.tsx not found at {tsx_path}: the side lists keep a random label")
        return False
    src = tsx_path.read_text(encoding="utf-8")
    if OVERFLOW_LIST_IDS_MARKER in src:
        return True
    match = _OVERFLOW_LIST_ID_LINE.search(src)
    if match is None or "export default () => {" not in src:
        print(f"⚠️ Could not give the side lists steady labels in {tsx_path}: "
              "OverflowList.tsx is not the shape this build knows")
        return False
    indent = match.group(1)
    new_src = (src[:match.start()]
               + f"{indent}overflowListCount += 1\n"
               + f"{indent}const id = `overflow-${{overflowListCount}}`"
               + src[match.end():])
    new_src = new_src.replace(
        'import { randomIdNonSecure } from "../util/random"\n', "", 1)
    new_src = new_src.replace(
        "export default () => {",
        f"// {OVERFLOW_LIST_IDS_MARKER}: each list's label comes from this counter,\n"
        "// moved as the site's components are made, never from chance.\n"
        "let overflowListCount = 0\n\n"
        "export default () => {",
        1,
    )
    result = toolchain_paths.write_file(tsx_path, new_src.encode("utf-8"))
    if result.returncode != 0:
        print(f"❌ Could not write {tsx_path}: {result.stderr.decode()}")
        return False
    print(f"✅ Gave the side lists steady labels in {tsx_path}")
    return True


# The order of the lists of pages (#1085 F2, #1086). The ONE place that makes
# this change, as `patch_overflow_list_ids` is for the side lists' labels:
# every build over the section's copy, the Dockerfile over /opt/quartz,
# fetch-runtime.ps1 over the Windows runtime.
PAGE_LIST_ORDER_MARKER = "CQ4T-PAGE-LIST-ORDER: v1"
CURRICULUM_LIST_FOLDERS_MODULE = "curriculumListFolders.ts"

_STOCK_DATE_ORDER = (
    "      // sort descending\n"
    "      return getDate(cfg, f2)!.getTime() - getDate(cfg, f1)!.getTime()\n"
)
_STOCK_TITLE_ORDER = "    return f1Title.localeCompare(f2Title)\n"
_STOCK_SORTER = "  const sorter = sort ?? byDateAndAlphabetical(cfg)\n"
_STOCK_LAST_IMPORT = 'import { GlobalConfiguration } from "../cfg"\n'

_PAGE_LIST_BY_NAME = r'''
// CQ4T-PAGE-LIST-ORDER: v1: a curriculum folder's list, and a folder's
// inside one, is in order of name, numbers as numbers (A1, A1.1, A1.2, ...,
// A1.9, A1.10, A2), whatever the dates. Every other list is newest first,
// and two pages with the same date are in order of name, so the order never
// depends on the order the pages were read.
function nameOfPage(page: QuartzPluginData): string {
  let slug = page.slug ?? ""
  if (slug.endsWith("/index")) {
    slug = slug.slice(0, slug.length - "/index".length)
  }
  if (slug.endsWith("/")) {
    slug = slug.slice(0, slug.length - 1)
  }
  const segments = slug.split("/")
  return segments[segments.length - 1].toLowerCase()
}

// A name's words and numbers, in order, without the dots, dashes and spaces
// between them: "A1.10" is a, 1, 10; "A1. STEM Skills" is a, 1, stem, skills.
function wordsAndNumbersOf(name: string): string[] {
  const tokens: string[] = []
  for (const piece of name.split(/[\s.\-_,;:!?()'"&]+/)) {
    for (const part of piece.split(/(\d+)/)) {
      if (part !== "") {
        tokens.push(part)
      }
    }
  }
  return tokens
}

// Numbers as numbers (A1.9 before A1.10); at the same place a word comes
// before a number, so a strand's heading "A1. STEM Skills" comes before
// "A1.1"; a name that runs out first comes first (A1 before A1.1).
function compareNamesNumbersAsNumbers(name1: string, name2: string): number {
  const tokens1 = wordsAndNumbersOf(name1)
  const tokens2 = wordsAndNumbersOf(name2)
  const count = Math.min(tokens1.length, tokens2.length)
  for (let index = 0; index < count; index++) {
    const token1 = tokens1[index]
    const token2 = tokens2[index]
    if (token1 === token2) {
      continue
    }
    const isNumber1 = /^\d+$/.test(token1)
    const isNumber2 = /^\d+$/.test(token2)
    if (isNumber1 && isNumber2) {
      const number1 = parseInt(token1, 10)
      const number2 = parseInt(token2, 10)
      if (number1 !== number2) {
        return number1 - number2
      }
      continue
    }
    if (isNumber1 !== isNumber2) {
      return isNumber1 ? 1 : -1
    }
    return token1 < token2 ? -1 : 1
  }
  return tokens1.length - tokens2.length
}

function bySlug(f1: QuartzPluginData, f2: QuartzPluginData): number {
  const slug1 = f1.slug ?? ""
  const slug2 = f2.slug ?? ""
  if (slug1 === slug2) {
    return 0
  }
  return slug1 < slug2 ? -1 : 1
}

export const byNameNumbersAsNumbers: SortFn = (f1, f2) => {
  const f1IsFolder = isFolderPath(f1.slug ?? "")
  const f2IsFolder = isFolderPath(f2.slug ?? "")
  if (f1IsFolder && !f2IsFolder) return -1
  if (!f1IsFolder && f2IsFolder) return 1
  const byName = compareNamesNumbersAsNumbers(nameOfPage(f1), nameOfPage(f2))
  if (byName !== 0) {
    return byName
  }
  return bySlug(f1, f2)
}

function isInsideACurriculumFolder(slug: string | undefined): boolean {
  const topFolder = (slug ?? "").split("/")[0]
  for (const folder of curriculumListFolders) {
    if (folder === topFolder) {
      return true
    }
  }
  return false
}
'''


def patch_page_list_order(tsx_path: Path) -> bool:
    """
    Order Quartz's lists of pages (#1085 F2, #1086): the list on a
    curriculum folder's page, and on a folder's inside one, by name with
    numbers as numbers; every other list newest first as before, two pages
    with the same date by name, then by address, so the order never depends
    on the order the pages were read. Which folders are curriculum folders
    is the build's `curriculumListFolders.ts` beside it
    (`write_curriculum_list_folders`).

    Idempotent. True when the file carries the order; False (and said) when
    it is missing or of a shape this does not know, which is left untouched.
    """
    if not tsx_path.exists():
        print(f"⚠️ PageList.tsx not found at {tsx_path}: the lists of pages keep Quartz's order")
        return False
    src = tsx_path.read_text(encoding="utf-8")
    if PAGE_LIST_ORDER_MARKER in src:
        return True
    for piece in (_STOCK_DATE_ORDER, _STOCK_TITLE_ORDER, _STOCK_SORTER, _STOCK_LAST_IMPORT):
        if src.count(piece) != 1:
            print(f"⚠️ Could not order the lists of pages in {tsx_path}: "
                  "PageList.tsx is not the shape this build knows")
            return False
    new_src = src.replace(_STOCK_LAST_IMPORT, _STOCK_LAST_IMPORT
                          + 'import { curriculumListFolders } from "./curriculumListFolders"\n'
                          + _PAGE_LIST_BY_NAME, 1)
    new_src = new_src.replace(_STOCK_DATE_ORDER,
        "      // sort descending; the same date goes on to the name\n"
        "      const byDate = getDate(cfg, f2)!.getTime() - getDate(cfg, f1)!.getTime()\n"
        "      if (byDate !== 0) {\n"
        "        return byDate\n"
        "      }\n", 1)
    new_src = new_src.replace(_STOCK_TITLE_ORDER,
        "    if (f1Title !== f2Title) {\n"
        "      return f1Title.localeCompare(f2Title)\n"
        "    }\n"
        "    return bySlug(f1, f2)\n", 1)
    new_src = new_src.replace(_STOCK_SORTER,
        "  const sorter =\n"
        "    sort ??\n"
        "    (isInsideACurriculumFolder(fileData.slug)\n"
        "      ? byNameNumbersAsNumbers\n"
        "      : byDateAndAlphabetical(cfg))\n", 1)
    result = toolchain_paths.write_file(tsx_path, new_src.encode("utf-8"))
    if result.returncode != 0:
        print(f"❌ Could not write {tsx_path}: {result.stderr.decode()}")
        return False
    print(f"✅ Ordered the lists of pages in {tsx_path}")
    return True


def quartz_folder_slug(folder_name: str) -> str:
    """A top-level folder's name as Quartz writes it in a page's address
    (`sluggify` in quartz/util/path.ts)."""
    slug = re.sub(r"\s", "-", folder_name)
    slug = slug.replace("&", "-and-").replace("%", "-percent")
    return slug.replace("?", "").replace("#", "")


def write_curriculum_list_folders(components_dir: Path, folder_names: list) -> bool:
    """
    Write `curriculumListFolders.ts`: the curriculum folders whose lists go
    by name (#1086), as the addresses Quartz gives them. With no names it
    lists none, which is what the image and the Windows runtime carry.
    Written only when it differs, so an unchanged course writes nothing.
    """
    lines = ["// " + PAGE_LIST_ORDER_MARKER + ": the curriculum folders whose lists go by name.",
             "// Written by build_site.write_curriculum_list_folders on every build.",
             "export const curriculumListFolders: string[] = ["]
    for name in folder_names:
        lines.append("  " + json.dumps(quartz_folder_slug(name)) + ",")
    lines.append("]")
    text = "\n".join(lines) + "\n"
    target = components_dir / CURRICULUM_LIST_FOLDERS_MODULE
    if target.exists() and target.read_text(encoding="utf-8") == text:
        return True
    result = toolchain_paths.write_file(target, text.encode("utf-8"))
    if result.returncode != 0:
        print(f"❌ Could not write {target}: {result.stderr.decode()}")
        return False
    return True


def bake_page_list_order(components_dir: Path) -> bool:
    """The image's and the Windows runtime's bake, and every build's: the
    order, and a list of no curriculum folders until a build writes the
    course's own."""
    if not patch_page_list_order(components_dir / "PageList.tsx"):
        return False
    if (components_dir / CURRICULUM_LIST_FOLDERS_MODULE).exists():
        return True
    return write_curriculum_list_folders(components_dir, [])


def patch_quartz_build_clean(build_ts_path: Path):
    """
    Patches quartz/build.ts so that directory cleaning handles virtiofs / Docker
    bind-mount latency gracefully (with retries and error catch) rather than crashing
    on ENOTEMPTY when removing existing public/ subdirectories.
    Idempotent.
    """
    if not build_ts_path.exists():
        return
    try:
        src = build_ts_path.read_text(encoding="utf-8")
        if "CQ4T-CLEAN-PATCH" in src:
            return

        old_pattern = r'await\s+rimraf\s*\(\s*path\.join\s*\(\s*output\s*,\s*["\']\*["\']\s*\)\s*,\s*\{\s*glob\s*:\s*true\s*\}\s*\)'
        new_code = (
            '/* CQ4T-CLEAN-PATCH */\n'
            '  try {\n'
            '    await rimraf(path.join(output, "*"), { glob: true, maxRetries: 5, retryDelay: 50 })\n'
            '  } catch (_rimrafErr) {\n'
            '    try {\n'
            '      const fs = await import("fs/promises")\n'
            '      const entries = await fs.readdir(output, { withFileTypes: true }).catch(() => [])\n'
            '      for (const entry of entries) {\n'
            '        const fp = path.join(output, entry.name)\n'
            '        await fs.rm(fp, { recursive: true, force: true, maxRetries: 5, retryDelay: 50 }).catch(() => {})\n'
            '      }\n'
            '    } catch (_ignore) {}\n'
            '  }'
        )
        new_src, count = re.subn(old_pattern, new_code, src, count=1)
        if count > 0:
            build_ts_path.write_text(new_src, encoding="utf-8")
            print("✅ Patched quartz/build.ts output directory cleaner")
    except Exception as e:
        print(f"⚠️ Could not patch quartz/build.ts: {e}")


# Changes to a section's own copy of Quartz, each made on EVERY build so
# a section made by a released version gets it too (scripts/test_embeds_and_watcher.py).

def _replace_in_quartz_file(path: Path, marker: str, replacements, what: str) -> bool:
    """
    Make every (before, after) of `replacements` in one of Quartz's files,
    all or none. True when the file carries them (`marker` says so on a later
    build); False, with a line saying `what` is unchanged, when the file is
    missing or is not the shape this build knows: it is then left untouched.
    `before` is written with "\\n" and matches either line ending: on Windows an
    earlier step of the same build has often rewritten the file with CR LF,
    which it then keeps.
    """
    try:
        text = path.read_bytes().decode("utf-8")
    except (OSError, UnicodeDecodeError):
        print(f"⚠️ Could not read {path}: {what}")
        return False
    if marker in text:
        return True
    line_ending = "\r\n" if "\r\n" in text else "\n"
    text = text.replace("\r\n", "\n")
    for before, after in replacements:
        if text.count(before) != 1:
            print(f"⚠️ {path.name} is not the shape this build knows: {what}")
            return False
        text = text.replace(before, after)
    result = toolchain_paths.write_file(str(path), text.replace("\n", line_ending).encode("utf-8"))
    if result.returncode != 0:
        print(f"❌ Could not write {path}: {result.stderr.decode()}")
        return False
    return True


EMBEDDED_LIST_INDENT_MARKER = "PLANTOIR-EMBEDDED-LIST-INDENT"


def patch_embedded_list_indent(base_scss_path: Path) -> bool:
    """
    #1058: a bulleted list or checklist shown from another page keeps the
    indent it has on its own page. Quartz gives every such list 1rem instead
    of the browser's 40 px, unnoticed there because its embeds have a border
    and padding of their own; append_transclusion_styles takes those away, so
    the list alone sat 24 px too far left, once for each level.
    """
    return _replace_in_quartz_file(
        base_scss_path, EMBEDDED_LIST_INDENT_MARKER,
        ((".transclude {\n  ul {\n    padding-left: 1rem;\n  }\n}\n",
          ".transclude {\n  ul {\n"
          f"    /* {EMBEDDED_LIST_INDENT_MARKER} (#1058): as on the list's own page */\n"
          "    padding-left: revert;\n  }\n}\n"),),
        "a list shown from another page keeps a smaller indent")


VIDEO_EMBED_SIZE_MARKER = "PLANTOIR-VIDEO-SIZE"


def patch_video_embed_size(ofm_ts_path: Path) -> bool:
    """
    #1081: `![[clip.mp4|400]]` draws the video 400 px wide, its height from
    its own shape, and `|400x300` sets both. A size counts only when it
    is all that follows a bar: Quartz's own expression for a picture takes any
    number at the end, and would draw `|Lesson 3` 3 px wide. The width is a
    style as well as an attribute because Quartz's `video { width: 100% }`
    beats the attribute, and it never passes the column's own width. A video with no size after
    the bar keeps the full width, exactly as before.

    #1128: `![words|400](Media/clip.mp4)` the same way. Quartz turns that
    picture into a video in a step of its own, with the words in its `alt`.

    #940 (ruling 209.24L): a screen reader hears the words typed, without the
    size, or the file's name when none were typed. Quartz named neither.

    #1168 (ruling 213.12): the same namer names a sound file's player
    (`aria-label`) and a PDF's frame (`title`, the name an iframe has). A size
    typed on either changes nothing and is not part of the name. Quartz copies
    what follows a "#" (`![[b.pdf#page=3]]`) into the words when none are
    typed, so words that are only that are none. Quartz has slugged it by
    then for every file but a ".pdf" ("t=30" is "t30"), so the words are put
    through its own splitAnchor before they are compared.

    Ruling 222.6: the picture form reads a video's ending in any capitals
    (`![words](Media/IMG_1234.MOV)`), as the double bracket form always has.

    Ruling 225.G4: `![[clip.m4v]]` is the player `![words](Media/clip.m4v)`
    always was. Quartz's list for the double bracket form had no ".m4v", so
    the page said "Transclude of clip.m4v".

    Ruling 222.7: `![[b.pdf#page=3]]` opens at page 3. Quartz left what follows
    the "#" out of the frame's address. It is added to the address alone:
    `anchor` itself is what the name is compared with.
    """
    return _replace_in_quartz_file(
        ofm_ts_path, VIDEO_EMBED_SIZE_MARKER,
        (('''const videoExtensionRegex = new RegExp(/\\.(mp4|webm|ogg|avi|mov|flv|wmv|mkv|mpg|mpeg|3gp|m4v)$/)
''',
          r'''const videoExtensionRegex = new RegExp(/\.(mp4|webm|ogg|avi|mov|flv|wmv|mkv|mpg|mpeg|3gp|m4v)$/i)

// Plantoir (#940, #1168): what a screen reader calls a video, a sound file or
// a PDF of the teacher's own, safe inside a double-quoted attribute. The words
// typed, without a size, or the file's name when there are none. Quartz copies
// what follows a "#" into the words when none are typed: that is none.
const plantoirVideoLabel = (typed: string | null | undefined, file: string, anchor = ""): string => {
  const words = splitAnchor(`${file}#${typed ?? ""}`)[1] === anchor ? "" : (typed ?? "")
  let label = words.replace(/(?:^|\|)\s*\d+(?:x\d+)?\s*$/, "").trim()
  if (label === "") {
    label = file.slice(file.lastIndexOf("/") + 1)
    try {
      label = decodeURIComponent(label)
    } catch {
      // A "%" that is only a "%" in the file's name.
    }
  }
  return label.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
}

// Plantoir (ruling 222.7): what follows the "#" of a PDF ("#page=3"), for its
// frame's address. A "%" is escaped because Quartz decodes the address later.
const plantoirPdfPage = (anchor: string): string =>
  anchor.replace(/%/g, "%25").replace(/&/g, "&amp;").replace(/"/g, "&quot;")
'''),
         ('''                  } else if ([".mp4", ".webm", ".ogv", ".mov", ".mkv"].includes(ext)) {
                    return {
                      type: "html",
                      value: `<video src="${url}" controls></video>`,
                    }
''',
          f'''                  }} else if ([".mp4", ".webm", ".ogv", ".mov", ".mkv", ".m4v"].includes(ext)) {{
                    // {VIDEO_EMBED_SIZE_MARKER} (#1081): |400 or |400x300, as for a picture.
'''
          r'''                    const size = /(?:^|\|)\s*(?<width>\d+)(?:x(?<height>\d+))?\s*$/.exec(alias ?? "")?.groups
                    const height = size?.height ? ` height="${size.height}"` : ""
                    const sized = size?.width
                      ? ` width="${size.width}"${height} style="width: ${size.width}px; max-width: 100%"`
                      : ""
                    return {
                      type: "html",
                      value: `<video src="${url}" aria-label="${plantoirVideoLabel(alias, fp, anchor)}"${sized} controls></video>`,
                    }
'''),
         ('''                const newNode: Html = {
                  type: "html",
                  value: `<video controls src="${node.url}"></video>`,
                }
''',
          r'''                // #1128: ![words|400](clip.mp4), read the same way.
                const size = /(?:^|\|)\s*(?<width>\d+)(?:x(?<height>\d+))?\s*$/.exec(node.alt ?? "")?.groups
                const height = size?.height ? ` height="${size.height}"` : ""
                const sized = size?.width
                  ? ` width="${size.width}"${height} style="width: ${size.width}px; max-width: 100%"`
                  : ""
                const newNode: Html = {
                  type: "html",
                  value: `<video controls src="${node.url}" aria-label="${plantoirVideoLabel(node.alt, node.url)}"${sized}></video>`,
                }
'''),
         ('value: `<audio src="${url}" controls></audio>`',
          'value: `<audio src="${url}" aria-label="${plantoirVideoLabel(alias, fp, anchor)}" controls></audio>`'),
         ('value: `<iframe src="${url}" class="pdf"></iframe>`',
          'value: `<iframe src="${url}${plantoirPdfPage(anchor)}" class="pdf" title="${plantoirVideoLabel(alias, fp, anchor)}"></iframe>`')),
        "a video of the teacher's own keeps the full width whatever size is typed, and videos, sound files and PDFs have no name for a screen reader")


PDF_PAGE_IN_CAPITALS_MARKER = "PLANTOIR-PDF-PAGE-IN-CAPITALS"


def patch_pdf_page_in_capitals(path_ts_path: Path) -> bool:
    """
    Ruling 222.7: Quartz's splitAnchor keeps what follows the "#" of a ".pdf"
    as typed, and tidies it for every other file ("#page=3" is "#page3"),
    "HANDOUT.PDF" among them. A PDF is a PDF in any capitals.
    """
    return _replace_in_quartz_file(
        path_ts_path, PDF_PAGE_IN_CAPITALS_MARKER,
        (('  if (fp.endsWith(".pdf")) {\n',
          f'  // {PDF_PAGE_IN_CAPITALS_MARKER} (ruling 222.7): "HANDOUT.PDF" too.\n'
          '  if (fp.toLowerCase().endsWith(".pdf")) {\n'),),
        "a PDF whose name ends in capitals opens at its first page whatever page is typed")


PDF_AND_SOUND_AS_PICTURES_MARKER = "PLANTOIR-PDF-AND-SOUND-AS-PICTURES"


def patch_pdf_and_sound_as_pictures(ofm_ts_path: Path) -> bool:
    """
    #1174 (ruling 220.9): `![The handout](Media/handout.pdf)` is the frame, and
    `![Dialogue](Media/market.mp3)` the player, that the double bracket form
    gives, named by the words typed or else the file's name
    (`plantoirVideoLabel`, which `patch_video_embed_size` writes). Quartz turns
    only a video written this way into a player: these two were broken
    pictures. The ending and the name are read without what follows a "#", and
    the ending in any capitals; the address keeps both. The sound endings are
    the double bracket form's own, less those Quartz takes for a video here.
    A picture never reaches the new lines' inside, so it is as it was.
    """
    return _replace_in_quartz_file(
        ofm_ts_path, PDF_AND_SOUND_AS_PICTURES_MARKER,
        (('              if (parent && index != undefined && videoExtensionRegex.test(node.url)) {\n',
          f"              // {PDF_AND_SOUND_AS_PICTURES_MARKER} (#1174): ![words](name.pdf), as ![[name.pdf|words]].\n"
          r"""              const plantoirFile = node.url.split("#")[0]
              const plantoirIsPdf = /\.pdf$/i.test(plantoirFile)
              if (parent && index != undefined && (plantoirIsPdf || /\.(?:mp3|wav|m4a|flac)$/i.test(plantoirFile))) {
                const address = node.url.replace(/&/g, "&amp;").replace(/"/g, "&quot;")
                const label = plantoirVideoLabel(node.alt, plantoirFile)
                const shown: Html = {
                  type: "html",
                  value: plantoirIsPdf
                    ? `<iframe src="${address}" class="pdf" title="${label}"></iframe>`
                    : `<audio src="${address}" aria-label="${label}" controls></audio>`,
                }
                parent.children.splice(index, 1, shown)
                return SKIP
              }
              if (parent && index != undefined && videoExtensionRegex.test(node.url)) {
"""),),
        "a PDF or a sound file written ![words](Media/name.pdf) is a broken picture")


PICTURE_EMBED_SIZE_MARKER = "PLANTOIR-PICTURE-SIZE"


def patch_picture_embed_size(ofm_ts_path: Path) -> bool:
    """
    #1140: `![words|400](Media/picture.png)` draws the picture 400 px wide,
    and `|400x300` sets both, as `![[picture.png|400]]` does. Quartz reads a
    size in its own form only: here it kept the bar and the number as part of
    the picture's description. The size is read by the video's expression
    (`patch_video_embed_size`) and handed on exactly as Quartz hands on the
    other form's, "auto" for a height nobody typed, so everything after this
    step treats the two alike. A picture with no size is left untouched, and
    so is one from Quartz's own form, which has no `alt` of its own here.
    """
    return _replace_in_quartz_file(
        ofm_ts_path, PICTURE_EMBED_SIZE_MARKER,
        (('            visit(tree, "image", (node, index, parent) => {\n',
          f'''            visit(tree, "image", (node, index, parent) => {{
              // {PICTURE_EMBED_SIZE_MARKER} (#1140): ![words|400](picture.png), as ![[picture.png|400]].
'''
          r'''              if (!videoExtensionRegex.test(node.url)) {
                const words = node.alt ?? ""
                const typed = /(?:^|\|)\s*(?<width>\d+)(?:x(?<height>\d+))?\s*$/.exec(words)
                if (typed?.groups) {
                  const { width, height = "auto" } = typed.groups
                  node.alt = words.slice(0, typed.index).trim()
                  node.data = { ...node.data, hProperties: { width, height, alt: node.alt } }
                }
              }
'''),),
        "a picture written ![words|400](Media/picture.png) keeps its own width whatever size is typed")


YOUTUBE_ADDRESSES_MARKER = "PLANTOIR-YOUTUBE-ADDRESSES"


def patch_youtube_addresses(ofm_ts_path: Path) -> bool:
    """
    #940: Quartz's own YouTube step takes any picture's address holding "v/"
    and then eleven characters for a video, so `![[Media/Dev/diagram.png]]`
    became an empty player. It now looks only at an address of YouTube's own,
    by the test videoRules.js makes before it. Turning the step off instead
    would lose the player an `<img>` typed as HTML gets from it.
    """
    return _replace_in_quartz_file(
        ofm_ts_path, YOUTUBE_ADDRESSES_MARKER,
        (('''              if (node.tagName === "img" && typeof node.properties.src === "string") {
                const match = node.properties.src.match(ytLinkRegex)
''',
          f"              // {YOUTUBE_ADDRESSES_MARKER} (#940): an address of YouTube's own, never a picture's.\n"
          r'''              if (node.tagName === "img" && typeof node.properties.src === "string"
                && /^(?:(?:https?:)?\/\/)?(?:[a-z0-9-]+\.)*(?:youtube(?:-nocookie|kids|education)?\.com|youtube\.googleapis\.com|youtu\.be)\//i.test(node.properties.src)) {
                const match = node.properties.src.match(ytLinkRegex)
'''),),
        "a picture in a folder whose name ends in v may be shown as an empty video player")


WATCHER_PATHS_MARKER = "PLANTOIR-WATCHER-PATHS"
# What patches/build.ts carries, for a section whose quartz/build.ts was
# copied before it did: (Quartz v4.5.0's own lines, the lines now).
WATCHER_PATHS_REPLACEMENTS = (
    ('import path from "path"\nimport { PerfTimer } from "./util/perf"\n',
     'import path from "path"\nimport { existsSync } from "fs"\nimport { PerfTimer } from "./util/perf"\n'),
    ('    .on("add", (fp) => {\n',
     f"    // {WATCHER_PATHS_MARKER} (#703): on Windows the watcher names a file with\n"
     "    // backslashes and contentMap with forward slashes, so an edited page was\n"
     "    // never found and never written again.\n"
     '    .on("add", (rawFp) => {\n      const fp = toPosixPath(rawFp)\n'),
    ('    .on("change", (fp) => {\n',
     '    .on("change", (rawFp) => {\n      const fp = toPosixPath(rawFp)\n'),
    ('    .on("unlink", (fp) => {\n',
     '    .on("unlink", (rawFp) => {\n      const fp = toPosixPath(rawFp)\n'),
    ("    changesSinceLastBuild[change.path] = change.type\n  }\n",
     "    changesSinceLastBuild[change.path] = change.type\n  }\n\n"
     "  // A file that is gone again (an editor's temporary one) is passed over:\n"
     "  // reading or copying it would end the server (#703).\n"
     "  for (const [fp, type] of Object.entries(changesSinceLastBuild)) {\n"
     '    if (type !== "delete" && !existsSync(joinSegments(argv.directory, fp))) {\n'
     "      delete changesSinceLastBuild[fp as FilePath]\n"
     "    }\n"
     "  }\n"),
)


def patch_quartz_watcher_paths(build_ts_path: Path) -> bool:
    """
    #703: Quartz's serve watcher reads Windows' paths, and passes over a file
    that is gone before it is read. No teacher reaches either today: nothing
    changes the section's work copy while a preview runs
    (documentation/05-build-pipeline.md, "A running preview does not follow
    edits"). On a Mac toPosixPath changes nothing.
    """
    return _replace_in_quartz_file(
        build_ts_path, WATCHER_PATHS_MARKER, WATCHER_PATHS_REPLACEMENTS,
        "a page edited inside a running preview's own copy may not be shown")

# The line that tells a preview its site is whole (#901, siteFiles.doneMarker):
# patches/build.ts carries it, and a section's quartz/build.ts copied before
# it existed gets it here (ALWAYS section, idempotent).
EMIT_DONE_PATCH_MARKER = "PLANTOIR-EMIT-DONE"
_EMIT_DONE_ANCHOR = "  await emitContent(ctx, filteredContent)\n"
_EMIT_DONE_LINES = (
    "  // PLANTOIR-EMIT-DONE (#901): every emitter has finished, so the site is whole.\n"
    "  // A preview's check (scripts/site_files.py) waits for this file before it reads\n"
    "  // the site, because index.html is written while files are still being copied.\n"
    "  await (await import(\"fs/promises\")).writeFile(path.join(output, \"..\", \".plantoir-emit-done\"), ctx.buildId).catch(() => {})\n"
)


def patch_quartz_build_done_marker(build_ts_path: Path) -> bool:
    """Whether the section's quartz/build.ts writes the done marker after its
    first emit, adding the line when it does not. False when it cannot: the
    preview then skips the check, since it could not tell a file still being
    copied from one left out (siteFiles.doneMarker)."""
    try:
        src = build_ts_path.read_text(encoding="utf-8")
    except OSError:
        return False
    if EMIT_DONE_PATCH_MARKER in src:
        return True
    if src.count(_EMIT_DONE_ANCHOR) != 1:
        return False
    try:
        build_ts_path.write_text(src.replace(_EMIT_DONE_ANCHOR, _EMIT_DONE_ANCHOR + _EMIT_DONE_LINES, 1),
                                 encoding="utf-8")
    except OSError:
        return False
    return True


def safe_clean_public_dir(public_dir: Path):
    """
    Safely clean the public output directory before running Quartz build,
    avoiding ENOTEMPTY / rimraf collisions on Docker bind-mounted filesystems.
    """
    if not public_dir.exists():
        return
    import time
    for attempt in range(5):
        try:
            for item in public_dir.iterdir():
                if item.is_dir() and not item.is_symlink():
                    shutil.rmtree(item, ignore_errors=False)
                else:
                    item.unlink(missing_ok=True)
            return
        except Exception:
            time.sleep(0.05 * (attempt + 1))
    try:
        shutil.rmtree(public_dir, ignore_errors=True)
        public_dir.mkdir(parents=True, exist_ok=True)
    except Exception:
        pass
        
def patch_folder_click_behavior(quartz_layout_path: Path, expand_on_name: bool):
    """
    Ensure Component.Explorer(...) uses the desired folderClickBehavior:
      - 'collapse'  → clicking the folder name toggles expansion
      - 'link'      → clicking the folder name navigates
    Patches ALL Explorer option objects it finds, idempotently.
    """
    if not quartz_layout_path.exists():
        print(f"⚠️ quartz.layout.ts not found at {quartz_layout_path}")
        return
    try:
        content = quartz_layout_path.read_text(encoding="utf-8")
        desired = "collapse" if expand_on_name else "link"

        # 1) Replace existing field values
        pattern = re.compile(
            r'(Component\.Explorer\(\s*\{[\s\S]*?folderClickBehavior\s*:\s*")(?:(?:link)|(?:collapse))(")',
            flags=re.DOTALL
        )
        new_content, n1 = pattern.subn(rf'\1{desired}\2', content, count=0)

        # 2) If the field is missing, insert it after the title field
        if n1 == 0:
            def insert_field(m: re.Match) -> str:
                block = m.group(0)
                inserted, n2 = re.subn(
                    r'(title\s*:\s*"[^"]*"\s*,?)',
                    r'\1\n    folderClickBehavior: "' + desired + '",',
                    block,
                    count=1
                )
                return inserted if n2 > 0 else block

            new_content, n2 = re.subn(
                r'Component\.Explorer\(\s*\{\s*[\s\S]*?\}\s*\)',
                insert_field,
                new_content,
                count=0
            )
            changed = (n2 > 0)
        else:
            changed = True

        if changed and new_content != content:
            result = toolchain_paths.write_file(str(quartz_layout_path), new_content.encode("utf-8"))
            if result.returncode != 0:
                print("❌ Failed to patch folderClickBehavior:", result.stderr.decode())
            else:
                print(f"✅ Set folderClickBehavior → '{desired}' in quartz.layout.ts")
        else:
            print("ℹ️ folderClickBehavior already set as desired (no change).")
    except Exception as e:
        print(f"⚠️ Error patching folderClickBehavior: {e}")

# -----------------------------------------------------------------------------

# --- NEW ADD: Media handling helpers -----------------------------------------
def _ensure_media_symlink(content_root: Path, course_dir: Path):
    """
    Ensure `content/Media` is a symlink to the course-level `Media` folder.
    Replaces any existing real folder with a symlink (to avoid duplication).
    """
    link_path = content_root / "Media"
    target_abs = (course_dir / "Media").resolve()

    if os.name == "nt":
        # No junction here: it is an NTFS mount point, and current Windows
        # refuses to TRAVERSE user-made mount points while enumerating
        # directories (WinError 448) - the coverage builder's walk over
        # content/ died on exactly this in the first real end-user test.
        # Hardlinks carry the same no-copy economics with nothing for the
        # OS to distrust. An old-style link left by a previous build is
        # replaced first (rmtree on a junction removes only the link).
        if link_path.is_symlink() or toolchain_paths.is_reparse_point(link_path):
            try:
                if link_path.is_dir():
                    os.rmdir(link_path)
                else:
                    link_path.unlink()
            except OSError as e:
                print(f"⚠️ Could not replace the old 'Media' link at {link_path}: {e}")
        try:
            toolchain_paths.hardlink_mirror(Path(str(target_abs)), link_path)
            print(f"🔗 Mirrored Media into the build (hardlinks): {link_path} -> {target_abs}")
        except Exception as e:
            print(f"❌ Failed to mirror Media at {link_path}: {e}")
        return

    # If a file/dir already exists at link_path, remove it first (carefully)
    if link_path.exists() or link_path.is_symlink():
        try:
            if link_path.is_symlink() or link_path.is_file():
                link_path.unlink()
            else:
                # It's a real directory; remove it to avoid duplication
                shutil.rmtree(link_path)
            print(f"♻️ Replaced existing 'Media' at {link_path} with a symlink.")
        except Exception as e:
            print(f"⚠️ Could not remove existing 'Media' at {link_path}: {e}")

    try:
        how = toolchain_paths.link_directory(Path(str(target_abs)), link_path)
        print(f"🔗 Created Media link ({how}): {link_path} -> {target_abs}")
    except Exception as e:
        print(f"❌ Failed to create Media symlink at {link_path}: {e}")

# When the build that made the site on the host STARTED (issue #265).
#
# The apps and the scheduled publish decide whether a Publish must build first
# by comparing the course's files with the built site. They used to compare with
# the time the built `index.html` was WRITTEN — the END of the build — so a Save
# made while a publish was building (the settings are read at the start, the
# page is written minutes later) was older than the page and looked already
# built: the next Publish sent the same old site and said it had succeeded.
# Anything changed after the build STARTED is what that build could not have
# seen, so that is the time to compare with.
#
# Two files, because the start of a build is not yet the start of the site on
# the host. `.build-started.pending` is made the moment a build begins; it
# becomes `.build-started` only once that build's site has been copied out.
# Until then `.build-started` still describes the site that IS there — a
# build that fails, is stopped, or is a preview (whose pages are never
# published as they are) leaves it alone.
#
# The time comes from the file itself, never from `time.time()`: measured on
# Colima 2026-09-24, a file made from inside the container is stamped by the
# MAC's clock (5 of 5 creations stamped 55-67 ms before the container's own
# clock read just ahead of them), which is the clock the teacher's Save is
# stamped with. Writing a time into the file would have compared two clocks.
# Hidden names on purpose: the freshness checks skip hidden entries, and
# nothing outside `public/` is published. `contracts/app-rules.json` ->
# `buildFreshness.buildStartedMarker` names both files.
BUILD_STARTED_MARKER = ".build-started"
BUILD_STARTED_PENDING = ".build-started.pending"


def _mark_build_starting(host_output_dir: Path) -> None:
    """Make `.build-started.pending` afresh — removed first, so its time is the
    moment it is created rather than the time an old one was last touched."""
    pending = host_output_dir / BUILD_STARTED_PENDING
    try:
        host_output_dir.mkdir(parents=True, exist_ok=True)
        if pending.exists() or pending.is_symlink():
            pending.unlink()
        with open(pending, "w", encoding="utf-8") as marker:
            marker.write("This build started when this file was made.\n")
    except OSError as error:
        # Not fatal: with no marker the apps compare with the built page's own
        # time, which is what they did before this existed.
        print(f"⚠️  Could not note when this build started: {error}")


# Which toolchain this build is running (#746), read when the build STARTS -
# the same moment `.build-started.pending` is made - and written beside the
# site only once the site is this build's, in `_mark_build_finished`. A
# deploy compares it with the toolchain it runs (deploy.sh in the shell,
# deploy.py in Python) and builds again when they differ, so a change to the
# toolchain reaches a site whose pages have not changed.
# toolchain_paths.BUILT_WITH_TOOLCHAIN_MARKER says why.
_this_build_toolchain = None


# The names at the top of the course as this build started (#811), for the
# record of the Coverage tab's map (`topNames`). The course folder's own time
# also moves when a HIDDEN entry appears in it, and this build makes one
# itself: `.publish_state`, for the links checklist, after its map is made.
# The names tell a page gone from the top, or renamed there, from that. A
# reader passes over the settings files, whether or not they are listed here.
_this_build_top_names = None


def _names_at_the_top(course_dir: Path) -> list | None:
    """Every entry at the top of the course that is not hidden, sorted, or
    None when they cannot be read or written down as UTF-8."""
    names = []
    try:
        for name in os.listdir(course_dir):
            if name.startswith("."):
                continue
            name.encode("utf-8")
            names.append(name)
    except (OSError, UnicodeEncodeError):
        return None
    return sorted(names)


class WhatTheBuildWrote:
    """
    The pages of the course this build writes itself, or reports for the app
    to write, after its start (#811), for the Coverage tab's record
    (`writtenByTheBuild`): the excluded-folder notes, the front page's title
    quotes and the dates. Without it a map just made said that pages had
    changed since. shared-rules.json -> coverageTab.tab.whatTheBuildWrote.

    A page is named with the SHA-256 of what the build leaves in it, so a
    later change by anybody else is still told. Its folder is named with the
    names in it at the start, because putting a page in place moves the
    folder's own time. Both only when their own times say they were as the
    build's start found them: a page saved since is not the build's.
    """

    def __init__(self, course_dir: Path, started_ns: int):
        self.course_dir = Path(course_dir)
        self.started_ns = started_ns
        self.pages = {}  # path below the course -> SHA-256 of what is left there
        self.folders = {}  # path below the course -> the names, or None: not known
        self.changed_by_others = set()

    def _is_as_the_start_found_it(self, entry: Path) -> bool:
        """The later of its two times, as every reader of the course asks."""
        try:
            status = os.stat(entry)
        except OSError:
            return False
        return max(status.st_mtime_ns, status.st_ctime_ns) <= self.started_ns

    def before_writing(self, page: Path) -> None:
        """Asked BEFORE the page, or a temporary file beside it, is written."""
        place = _changed_page_place(self.course_dir, page)
        if place is None:
            return
        if place not in self.pages and not self._is_as_the_start_found_it(Path(page)):
            self.changed_by_others.add(place)
        if "/" not in place:
            return  # the top of the course: topNames
        folder = place.rsplit("/", 1)[0]
        if folder not in self.folders:
            # The names first, then the time: a time not moved says the names
            # are the start's.
            names = _names_at_the_top(Path(page).parent)
            if not self._is_as_the_start_found_it(Path(page).parent):
                names = None
            self.folders[folder] = names

    def after_writing(self, page: Path, before: str, left: str) -> None:
        """The page held `before` and holds `left`, or will once the app has
        written the report."""
        place = _changed_page_place(self.course_dir, page)
        if place is None or place in self.changed_by_others:
            return
        if place in self.pages and self.pages[place] != self._digest(before):
            # Somebody wrote between two of this build's own writes.
            self.changed_by_others.add(place)
            del self.pages[place]
            return
        self.pages[place] = self._digest(left)

    @staticmethod
    def _digest(text: str) -> str:
        return hashlib.sha256(text.encode("utf-8")).hexdigest()

    def for_the_record(self) -> dict:
        folders = {}
        for folder, names in self.folders.items():
            if names is not None:
                folders[folder] = names
        return {"pages": dict(self.pages), "folders": folders}


# This build's own, made as it starts; None when nothing is kept (a caller
# that is not a build, or a build that could not note its start).
_what_this_build_wrote = None


def _start_noting_what_this_build_writes(host_output_dir: Path, course_dir: Path) -> None:
    """Right after `_mark_build_starting`, whose marker is the start."""
    global _what_this_build_wrote
    _what_this_build_wrote = None
    try:
        started_ns = os.stat(Path(host_output_dir) / BUILD_STARTED_PENDING).st_mtime_ns
    except OSError:
        return
    _what_this_build_wrote = WhatTheBuildWrote(course_dir, started_ns)


def _mark_build_finished(host_output_dir: Path) -> None:
    """The site on the host is now this build's: its start time becomes the
    site's, and so does the toolchain that built it (#746). A rename keeps the
    pending file's time."""
    pending = host_output_dir / BUILD_STARTED_PENDING
    if not pending.exists():
        return
    if _this_build_toolchain:
        toolchain_paths.note_the_toolchain_that_built(host_output_dir, _this_build_toolchain)
    else:
        # Never an older build's stamp on this build's site.
        try:
            toolchain_paths.built_with_toolchain_marker(host_output_dir).unlink()
        except OSError:
            pass
    try:
        os.replace(pending, host_output_dir / BUILD_STARTED_MARKER)
    except OSError as error:
        # Leaving the old marker is safe: an older start time only ever makes
        # the next Publish rebuild when it need not have.
        print(f"⚠️  Could not note when this build started: {error}")


def _sync_public_to_host(output_dir: Path, host_output_dir: Path) -> bool:
    """
    Sync built static assets (public/) and course_config.json from internal
    container ext4 storage to the host-mounted output directory.

    Returns whether a built SITE was mirrored. The root `index.html` is the
    test, and the guard on it is right: Quartz emits one only when the merged
    tree has an `index.md`, and a pile of pages with no front page is not
    something anybody can publish. What was wrong is that the answer went
    nowhere — the build printed "Static build complete" either way. The caller
    now decides what to say based on what actually happened.
    """
    src_public = output_dir / "public"
    dst_public = host_output_dir / "public"
    mirrored_a_site = False
    if src_public.exists() and (src_public / "index.html").exists():
        dst_public.parent.mkdir(parents=True, exist_ok=True)
        try:
            res = subprocess.run(
                ["rsync", "-a", "--no-owner", "--no-group", "--delete", f"{src_public}/", f"{dst_public}/"],
                check=False,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            if res.returncode != 0:
                toolchain_paths.mirror_tree(src_public, dst_public)
        except Exception:
            # No rsync on this host (Windows native): incremental mirror,
            # because this runs on every tick of the preview sync watcher.
            toolchain_paths.mirror_tree(src_public, dst_public)
        mirrored_a_site = True

    if (output_dir / "course_config.json").exists():
        try:
            shutil.copy2(output_dir / "course_config.json", host_output_dir / "course_config.json")
        except Exception:
            pass

    # Flush ONLY the host mount's filesystem, never os.sync(): a global sync
    # waits on every superblock in the kernel, and under WSL2 all distros share
    # one kernel — a leaked FUSE superblock anywhere (WSLg has produced one)
    # blocks it forever, presenting as a deploy that hangs after the Quartz
    # build with no error. syncfs() touches just the filesystem the site was
    # copied to, which is the only one this step has any business flushing.
    try:
        import ctypes
        libc = ctypes.CDLL(None, use_errno=True)
        fd = os.open(str(host_output_dir), os.O_RDONLY | os.O_DIRECTORY)
        try:
            libc.syncfs(fd)
        finally:
            os.close(fd)
    except Exception:
        pass

    return mirrored_a_site

def _clear_stale_host_site(host_output_dir: Path, course_code: str, section_number,
                           front_page_is_unreadable: bool = False) -> None:
    """
    Throw away the last built site when this build cannot replace it.

    `_sync_public_to_host` mirrors nothing when the merged tree has no
    `index.md`, and that guard is right — half a build must never be
    published. What was wrong is what it left BEHIND. The previous build's
    `public/` stayed on the host, and `deploy.py` publishes whatever it finds
    there, so a teacher who deleted a front page, built, and published was
    told the publish had succeeded and shipped LAST week's pages. Nothing
    anywhere said so. That is the silent wrong answer this whole family of
    checks exists to end, and it was being produced by the check's own guard.

    Removing it turns a silent wrong answer into an honest refusal: `deploy`
    says the built site is not there, and the build has already said why.
    Nothing of the teacher's is lost — `.merged_output` is derived from their
    notes, and every successful build rewrites this tree wholesale
    (`rsync --delete`).
    """
    folder_site.remove(host_output_dir)
    stale_public = host_output_dir / "public"
    if not stale_public.exists():
        return
    # The front page is THERE when its settings could not be read (#246), so
    # "without a front page" would send a teacher looking for a missing file.
    if front_page_is_unreadable:
        why = "its front page is hidden until its settings can be read, so"
    else:
        why = "without a front page"
    try:
        shutil.rmtree(stale_public)
        print(f"🗑️  Removed the last built website for {course_code} Section {section_number}: "
              f"{why} this build cannot replace it, and deploying "
              f"it again would have sent out the older pages.")
    except Exception as error:
        print(f"⚠️  Could not remove the last built website at {stale_public}: {error}")

def _say_now(line: str) -> None:
    """Print and flush: a preview's check speaks from the watcher thread while
    the server holds the console."""
    print(line, flush=True)


# #1011: a preview's word that its built site is in place and being served.
# Both apps open the preview on it (contracts/app-rules.json ->
# previewPorts.theSiteHasLanded), and the console leaves it out, as it does
# every PLANTOIR_ line.
SITE_LANDED_MARKER = "PLANTOIR_SITE_LANDED:"


def _say_the_site_has_landed(course_code: str, section_number) -> None:
    payload = json.dumps({"course": course_code, "section": section_number},
                         ensure_ascii=False, separators=(",", ":"))
    _say_now(f"{SITE_LANDED_MARKER} {payload}")


def _the_preview_answers(port: int) -> bool:
    """Whether the preview's server accepts a connection where it runs.
    Quartz builds first and listens after, so an accepted connection is
    this run's: the port was freed before Quartz started."""
    import socket
    try:
        with socket.create_connection(("127.0.0.1", port), timeout=1):
            return True
    except OSError:
        return False


def _forget_the_done_marker(output_dir: Path) -> None:
    """Remove an earlier build's done marker, so only this build's is read."""
    try:
        (output_dir / site_files.DONE_MARKER).unlink()
    except OSError:
        pass


def _stop_if_the_follow_limit_was_reached(output_dir: Path, course_code: str, section_number,
                                          mode: str) -> None:
    """After Quartz exited non-zero: when the site's emitter stopped it at the
    follow limit (it writes site_files.FOLLOW_LIMIT_FILE first,
    siteFiles.followed.limitsRule), say why in a teacher's words, print the
    marker's stopped line (siteFiles.marker.stoppedRule) and exit 1, so
    nothing is mirrored, marked or deployed. Otherwise return, and the
    caller lets Quartz's own failure go on as before. The emitter used to
    carry every course file here instead, which deployed every answer key
    with exit 0 (901a's Fable sweep, MUST 2)."""
    if not site_files.stopped_at_the_follow_limit(output_dir):
        return
    for line in site_files.stopped_lines(course=course_code, section=section_number, mode=mode):
        _say_now(line)
    sys.exit(1)


def _check_the_site_files(output_dir: Path, host_output_dir: Path, course_code: str,
                          section_number, mode: str) -> bool:
    """The second reading of which course files the built site carries (#901,
    scripts/site_files.py): a file a published page needs that is missing is
    put back and said, one no page names and the site never mentions is
    taken out, and the marker and the record are written. Runs on the
    FINISHED build, before the site is mirrored to the host and before it is
    marked current (plan review 901-3). False when the check itself failed,
    so the caller leaves the build unmarked and the next deploy builds again."""
    emitter = assets_emitter_in(output_dir / "quartz.config.ts")
    try:
        site_files.after_the_build(output_dir / "public", output_dir / "content", host_output_dir,
                                   course=course_code, section=section_number, mode=mode,
                                   emitter=emitter, build_id=_this_build_id or "",
                                   printer=_say_now, side_file_written=_side_file_written)
    except Exception as error:
        _say_now(f"plantoir: error: the built website's files could not be checked ({error}); "
                 f"it will be built again before it is next deployed.")
        return False
    return True


def _make_the_folder_form(output_dir: Path, host_output_dir: Path) -> None:
    """The form of the site a folder deploy copies (#849, folder_site.py):
    made here, beside `public/`, because the Mac's folder deploy runs on the
    host and has no Python to make it with. `public/` is never touched, so
    every other destination sends what the build made. One that could not be
    made is not there, and a folder deploy then builds again or stops; the
    other destinations do not need it."""
    try:
        folder_site.make_for_section(output_dir / "public", host_output_dir, _this_build_id or "")
    except Exception as error:
        folder_site.remove(host_output_dir)
        try:
            config = json.loads((output_dir / "course_config.json").read_text(encoding="utf-8-sig"))
        except (OSError, ValueError):
            config = None
        # A course that deploys only elsewhere loses nothing by it.
        if folder_site.is_a_destination(config):
            _say_now(f"plantoir: error: the website could not be made ready for a folder ({error}).")


def _check_mirror_and_mark(output_dir: Path, host_output_dir: Path, course_code: str,
                           section_number) -> bool:
    """A build for deploying, finished: the second reading of which course
    files the site carries (#901), then the mirror to the host, then the mark
    that makes the site current (buildFreshness). The check comes first so
    nothing unchecked reaches the host, and a check that failed leaves the
    build UNMARKED, so the next deploy builds again rather than sending this
    site as it is (plan review 901-3). Returns whether a site was mirrored."""
    checked = True
    if (output_dir / "public" / "index.html").exists():
        checked = _check_the_site_files(output_dir, host_output_dir, course_code, section_number, "deploy")
    if not _sync_public_to_host(output_dir, host_output_dir):
        return False
    _make_the_folder_form(output_dir, host_output_dir)
    if checked:
        _mark_build_finished(host_output_dir)
    return True


def _start_public_sync_watcher(output_dir: Path, host_output_dir: Path,
                               before_first_mirror=None, is_serving=None,
                               when_landed=None) -> threading.Thread:
    """
    Start a background daemon thread that periodically syncs public/ to host_output_dir
    when files in public/ are updated.

    With `before_first_mirror` (#901) nothing is mirrored until the build
    says every emitter has finished (site_files.DONE_MARKER, written by the
    section's quartz/build.ts): the root index.html is written while the
    course's files are still being copied, so a check started at its first
    change would find holes that are only files not copied yet. The check
    then runs once, on the site the preview's server serves, and the mirror
    follows it.

    `when_landed` (#1011) is called once, after the first mirror that worked
    and once `is_serving` says the preview's server answers. The server is
    asked again after a quarter of a second: it listens a moment after the
    build ends, and tells this process nothing.
    """
    done_marker = output_dir / site_files.DONE_MARKER

    def _watcher():
        last_mtime = None
        checked = before_first_mirror is None
        mirrored = False
        landing_said = when_landed is None
        while True:
            try:
                if not checked:
                    if not done_marker.exists():
                        time.sleep(0.25)
                        continue
                    checked = True
                    try:
                        before_first_mirror()
                    except Exception:
                        pass
                index_path = output_dir / "public" / "index.html"
                if index_path.exists():
                    mtime = index_path.stat().st_mtime
                    if mtime != last_mtime:
                        if _sync_public_to_host(output_dir, host_output_dir):
                            mirrored = True
                        # After the copy: one that raised is made again on
                        # the next turn, not at the next change of a page.
                        last_mtime = mtime
                if mirrored and not landing_said:
                    if not is_serving():
                        time.sleep(0.25)
                        continue
                    landing_said = True
                    when_landed()
            except Exception:
                pass
            time.sleep(1)

    t = threading.Thread(target=_watcher, daemon=True)
    t.start()
    return t

def _is_media_name(name) -> bool:
    """
    Whether a configured name refers to the Media folder, in ANY spelling.

    Case-insensitively, because the filesystem is. Both apps used to accept
    "media" typed into Settings, so configs in the field already carry it — and
    closing the input gate does nothing for a course that already has one.
    Left as "media" in the config on purpose: rewriting a teacher's file behind
    their back to change its capitalisation would be a surprise for no gain,
    and every reader now recognises it either way.
    """
    return str(name).strip().lower() == "media"


def _filter_out_media(items: list[str]) -> list[str]:
    """Return a copy of items with the Media folder removed, in any spelling."""
    return [x for x in (items or []) if not _is_media_name(x)]
# -----------------------------------------------------------------------------

# === NEW: Discovery + preflight config update ================================
_IGNORED_SHARED_FOLDERS = {
    "merged_output", ".merged_output", ".obsidian", "node_modules", "Media"
}
_IGNORED_SHARED_FILES = {
    "course_config.json",
    # Preflight's own write-back leaves these beside the config
    # (_atomic_write_json_with_backup). Without this, the build after any
    # write-back discovered the backup as a shared file and SHIPPED the
    # teacher's config to students at public/course_config.backup.json.
    # Found 2026-08-24; present since discovery was added (8f709000).
    "course_config.backup.json",
    "course_config.json.tmp",
    ".DS_Store",
    "Thumbs.db",
}

def _is_hidden(name: str) -> bool:
    return name.startswith(".")

def _is_section_folder(name: str) -> bool:
    return re.fullmatch(r"section\d+", name or "") is not None

def _safe_unique_append(dst: list[str], items: list[str]) -> int:
    """Append items to dst if not present; return how many were added."""
    added = 0
    for x in items:
        if x not in dst:
            dst.append(x)
            added += 1
    return added

def discover_shared_items(course_dir: Path) -> tuple[list[str], list[str]]:
    """Scan the course root and discover shared folders & files (top-level only)."""
    found_folders = []
    found_files = []
    try:
        for item in course_dir.iterdir():
            name = item.name
            if _is_hidden(name):
                continue
            if item.is_dir():
                if (name in _IGNORED_SHARED_FOLDERS or _is_media_name(name)
                        or _is_section_folder(name)):
                    continue
                # A folder kept by Undo, with everything in it (#1068, ruling
                # 218.1, keptByUndoOffTheWebsite): never listed.
                if how_i_teach.is_a_folder_kept_by_undo(name):
                    continue
                found_folders.append(name)
            elif item.is_file():
                if name in _IGNORED_SHARED_FILES or name.startswith("hidden_explorer_components") or name.startswith("expandable_explorer_components"):
                    continue
                # The teacher's How I Teach page is never on the website
                # (#209, shared-rules.json -> howITeachPage), nor a copy kept
                # by Undo (#1068, keptByUndoOffTheWebsite): never listed.
                if how_i_teach.is_kept_off_the_website(name):
                    continue
                found_files.append(name)
    except Exception as e:
        print(f"⚠️ Could not scan course root for discovery: {e}")
    return found_folders, found_files

def discover_section_items(section_dir: Path) -> tuple[list[str], list[str]]:
    """Scan section root and discover per-section folders & files (top-level only)."""
    found_folders = []
    found_files = []
    try:
        for item in section_dir.iterdir():
            name = item.name
            if _is_hidden(name):
                continue
            if item.is_dir():
                if _is_media_name(name) or how_i_teach.is_a_folder_kept_by_undo(name):
                    continue
                found_folders.append(name)
            elif item.is_file():
                if name in {".DS_Store", "Thumbs.db", "index.md"}:
                    continue
                # A section's top-level files land at the top of the site
                # exactly as the course's do, so the same name is kept off
                # here too (#209).
                if how_i_teach.is_kept_off_the_website(name):
                    continue
                found_files.append(name)
    except Exception as e:
        print(f"⚠️ Could not scan section root for discovery: {e}")
    return found_folders, found_files

def _a_private_temporary_beside(path: Path, prefix: str) -> Path:
    """A new, empty file beside `path` whose name nobody else is using.

    Hidden (a leading dot) and ending .tmp, so discovery, the reference lock
    and a section's fingerprint all leave it alone (#835 F2)."""
    handle, name = tempfile.mkstemp(dir=str(path.parent), prefix=prefix, suffix=".tmp")
    os.close(handle)
    return Path(name)


def _replace_with_the_mode_of(temporary: Path, path: Path):
    """os.replace, keeping the replaced file's permissions (mkstemp makes 0600)."""
    try:
        os.chmod(temporary, path.stat().st_mode & 0o7777)
    except OSError:
        pass
    _replace_retrying_on_windows(temporary, path)


# Windows only (#874): os.replace there cannot replace a file another process
# has open without FILE_SHARE_DELETE (a reader's open(), the other writer's
# copy of the config into its backup) and raises PermissionError (WinError 5)
# for that moment. With two writers and a reader, 1141 to 1159 of 2,000 writes
# were lost that way, each one printed and carried on from (measured
# 2026-11-13, Windows 11 Pro 26200, Python 3.14.10). The replace is asked
# again, up to _WINDOWS_REPLACE_TRIES times, waiting 2 ms longer each time
# (at most about 1.6 s of waiting in all). Measured in the same stand-in,
# writes lost of 2,000: 1 try 1,136; 5 tries 772; 10, 20, 30 and 40 tries 0
# in every run (1, 2, 3 and 3 runs) — but the slowest write took 1,135 ms
# at 30 and 973 ms at 40, close to 30's 0.87 s of waiting, so 40 is kept for
# the margin. A write that still fails is printed and returned as False, as
# before. On the mac and in the container os.replace is called once, exactly
# as before.
_WINDOWS_REPLACE_TRIES = 40


def _replace_retrying_on_windows(source: Path, target: Path):
    if os.name != "nt":
        os.replace(source, target)
        return
    import time
    for attempt in range(1, _WINDOWS_REPLACE_TRIES + 1):
        try:
            os.replace(source, target)
            return
        except PermissionError:
            if attempt == _WINDOWS_REPLACE_TRIES:
                raise
            time.sleep(0.002 * attempt)


# The two prefixes only _atomic_write_json_with_backup uses for its own
# temporaries, and how old one must be before a later write may remove it.
_CONFIG_TEMPORARY_PREFIXES = (".course_config.backup.", ".course_config.")
_A_STALE_CONFIG_TEMPORARY_SECONDS = 60


def _remove_stale_config_temporaries(path: Path):
    """A writer killed mid-write leaves its hidden temporary beside the
    config, one per kill (#835 review L2). The next write removes those: only
    names this writer alone makes (`.course_config.<random>.tmp` and
    `.course_config.backup.<random>.tmp`), and only when older than a minute,
    so another build's write in progress is never touched. Nothing else in
    the course folder is looked at twice."""
    import time
    now = time.time()
    try:
        entries = list(path.parent.iterdir())
    except OSError:
        return
    for entry in entries:
        name = entry.name
        if not name.endswith(".tmp"):
            continue
        ours = False
        for prefix in _CONFIG_TEMPORARY_PREFIXES:
            if name.startswith(prefix):
                ours = True
        if not ours:
            continue
        try:
            if now - entry.lstat().st_mtime > _A_STALE_CONFIG_TEMPORARY_SECONDS and entry.is_file():
                entry.unlink()
        except OSError:
            pass


def _atomic_write_json_with_backup(path: Path, data: dict):
    """Write JSON atomically and back up original.

    Each write goes through a temporary file of its OWN (#835 F2). Until #835
    the temporary was one fixed name, course_config.json.tmp, so two builds
    of a course writing at once (one copy of Plantoir building two sections
    already can) renamed each other's half-written file into place: in a
    stand-in of two writers, 224 and 301 reads of the config met a file that
    was not JSON, and one trial ENDED that way (2026-11-13). The backup is
    made the same way, copied to a temporary and renamed, so a reader never
    meets a half-copied backup either.

    Returns True when the config was written and False when it was not (the
    failure is printed, as before). The build's own caller does not read it,
    so nothing changes for a build; it is what lets a test count a lost
    write (#874)."""
    _remove_stale_config_temporaries(path)
    try:
        if path.exists():
            backup = path.with_suffix(".backup.json")
            copying = _a_private_temporary_beside(path, ".course_config.backup.")
            try:
                shutil.copy2(path, copying)
                _replace_retrying_on_windows(copying, backup)
            finally:
                if copying.exists():
                    copying.unlink()
            print(f"🧾 Backed up course_config.json → {backup.name}")
    except Exception as e:
        print(f"⚠️ Could not create backup: {e}")
    tmp = None
    try:
        tmp = _a_private_temporary_beside(path, ".course_config.")
        with open(tmp, "wb") as f:
            f.write(_settings_file_bytes(data))
        _replace_with_the_mode_of(tmp, path)
        print("✅ Updated course_config.json with discovered items.")
        return True
    except Exception as e:
        print(f"❌ Failed to write updated course_config.json: {e}")
        try:
            if tmp is not None and tmp.exists():
                tmp.unlink()
        except Exception:
            pass
        return False

# The members preflight may write (#899 U4d-4), in the order it sets them.
_PREFLIGHT_MEMBERS = ("shared_folders", "shared_files", "per_section_folders",
                      "per_section_files", "expandable")


def _settings_changes(config_bytes_when_read: bytes, before: dict, after: dict) -> dict:
    """What preflight's write of `after` over the file read as `before` would
    change (#899 U4d-4): the SHA-256 of the bytes read and, for each member
    it writes whose value differs, `before` and `after`. A member the file
    did not have is `"absentBefore": true` with no `before`, never null:
    a hand-edited file may hold a real null."""
    members = {}
    for key in _PREFLIGHT_MEMBERS:
        if key not in after:
            continue
        if key not in before:
            members[key] = {"absentBefore": True, "after": after[key]}
        elif before[key] != after[key]:
            members[key] = {"before": before[key], "after": after[key]}
    return {"readSha": hashlib.sha256(config_bytes_when_read).hexdigest(), "members": members}


def _sync_sentinel_note(idx_file: Path, excluded: bool, course_dir: Path,
                        start: str, end: str, body: str, report):
    """Puts in (an excluded folder) or takes out (any other) the excluded-
    folder note of one index.md, or, with a report (#899 U4d-4), adds what
    it would write to the report and writes nothing."""
    if report is not None:
        _report_sentinel_note(idx_file, course_dir, start, end, body if excluded else None, report)
        return
    if excluded:
        _apply_sentinel_note(idx_file, start, end, body)
    else:
        _remove_sentinel_note(idx_file, start, end)


def _dropping_excluded_items(cfg: dict) -> dict:
    """
    A configuration with every excluded name taken out of the copy lists.

    The same reconciliation preflight does when it writes, applied to a config
    it is NOT going to write. Exists for the give-up path of preflight's
    compare-and-swap: nothing downstream reads `excluded_items`, so a build
    handed an unreconciled config publishes folders the teacher excluded.

    Matched EXACTLY, case included — the same way the drop pass and the
    discovery filters in `preflight_update_course_config` match, and the way
    both apps' `isExcluded` does (contracts/shared-rules.json ->
    excludedItems.matching, GitHub issue #152). Until #152 this path
    lower-cased both sides, so one file gave two answers: with `Old Tests`
    excluded and `old tests` listed, preflight kept `old tests` and this
    dropped it. Exact is the rule, not the defect (GUI-IMPROVEMENTS row 412:
    an app must never believe a folder is excluded while the build publishes
    it). Names are compared as text (`str`), so an entry that is not a string
    — a hand edit neither app writes — cannot make this path throw the way a
    set of unhashable entries would.
    """
    excluded = cfg.get("excluded_items") or {}
    shared_excluded = {str(n) for n in (excluded.get("shared") or [])}
    section_excluded = {str(n) for n in (excluded.get("per_section") or [])}
    corrected = dict(cfg)
    for key, names in (("shared_folders", shared_excluded), ("shared_files", shared_excluded),
                       ("per_section_folders", section_excluded),
                       ("per_section_files", section_excluded)):
        current = cfg.get(key)
        if isinstance(current, list) and names:
            kept = []
            for entry in current:
                if str(entry) not in names:
                    kept.append(entry)
            corrected[key] = kept
    # The How I Teach page and a copy kept by Undo (#1068) are never copied,
    # whatever the lists say (#209) — the same reconciliation preflight makes when it writes.
    for key in ("shared_files", "per_section_files"):
        current = corrected.get(key)
        if isinstance(current, list):
            corrected[key], _ = how_i_teach.keep_off_the_site(current)
    for key in ("shared_folders", "per_section_folders", "expandable"):
        current = corrected.get(key)
        if isinstance(current, list):
            corrected[key] = how_i_teach.without_folders_kept_by_undo(current)
    return corrected


def _settings_file_bytes(data: dict) -> bytes:
    """The settings as preflight's write-back writes them: two-space indent,
    non-ASCII kept, one closing newline. The build's reading takes these bytes
    when preflight changed the settings, so the copies inside the site are
    exactly what was written (#999).

    Line ends are the platform's, as the text-mode write this replaced gave
    (CRLF on Windows), so a file preflight writes is byte for byte what it
    was before #999. JSON's own escaping means no line end occurs inside a
    value, so only the breaks between lines change."""
    text = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
    return text.replace("\n", os.linesep).encode("utf-8")


class BuildSettings:
    """
    The one reading of `course_config.json` a build makes (#999).

    A build used to open the file five or more times: to load it, in
    preflight (again on a retry), to ask whether the course is kept for
    reference, to copy it into the Quartz folder the site's components
    import, and to copy it to the output root. A Save landing between two of
    those gave one build a site of mixed settings: a sidebar from the new
    file and pages from the old, say. Now the file is read once, at the start,
    and every later step asks this object.

    `file_bytes` and `config` always describe the same settings: `config` is
    `file_bytes` parsed, except after preflight's write-back or its
    reconciled fallback, where `file_bytes` is `config` serialized the way
    the write-back writes it.

    Preflight's compare-and-swap is the one place the file can be read again:
    when the file changed while preflight scanned (a rename, which writes at
    once) and preflight has something to write, it reads the newer file and
    redoes its discovery rather than erase the rename. That newer reading then
    becomes this build's one reading for every step after preflight; before
    preflight only the section check and the How I Teach note had looked.
    """

    def __init__(self, config: dict, file_bytes: bytes):
        self.config = config
        self.file_bytes = file_bytes

    @classmethod
    def read_from(cls, config_path: Path) -> "BuildSettings":
        """Read the file once. A file that is not JSON raises, as the build's
        load always has."""
        with open(config_path, "rb") as handle:
            file_bytes = handle.read()
        config = json.loads(file_bytes.decode("utf-8"))
        return cls(config, file_bytes)

    @classmethod
    def from_config(cls, config: dict) -> "BuildSettings":
        return cls(config, _settings_file_bytes(config))

    def text(self) -> str:
        """The reading as text, a byte-order mark swallowed the way
        `reference_course` reads the file."""
        return self.file_bytes.decode("utf-8-sig")

    def is_frozen(self) -> bool:
        """Kept for reference, or cannot tell: the build never rewrites a
        frozen course's files. Asked of this reading, not the file."""
        settings_text = self.text()
        if reference_course.is_reference_in(settings_text):
            return True
        return reference_course.cannot_tell_from(settings_text)


def preflight_update_course_config(course_dir: Path, section_dir: Path, config_path: Path,
                                   _attempt: int = 0) -> dict:
    """Preflight, for a caller that wants only the settings it ends with.
    See `preflight_the_build_settings`, which the build itself calls."""
    settings = _preflight(course_dir, section_dir, config_path, None, _attempt)
    if settings is None:
        return {}
    return settings.config


PREFLIGHT_CHANGES_MARKER = "PLANTOIR_PREFLIGHT_CHANGES:"


def preflight_the_build_settings(course_dir: Path, section_dir: Path, config_path: Path,
                                 settings: BuildSettings,
                                 report_changes=None) -> BuildSettings:
    """Preflight that starts from the build's own reading rather than opening
    the file again, and returns the reading every later step uses (#999).
    A preflight that cannot run hands back the reading it was given.

    With `report_changes` a file (`--report-preflight-changes <file>`, #899
    U4d-4, U4d-P1) it writes NOTHING inside the course: not
    course_config.json, not its backup, not an excluded-folder note. It
    builds with exactly the settings its write would have produced, writes
    every change it would have made, whole, to that file, and prints one
    short machine line naming the file's SHA-256, for the app to make the
    changes as one step of its own (`print_the_build_changes`). Each page is
    a splice of the bytes read (U4d-5f), so the file stays small. No change,
    no file, no line. Without it every run is as before (Windows and a
    deploy's build never pass it).

    `report_changes` may instead be the build's own report (a dict, #899
    U4d-5b1): the preflight then fills it and writes nothing, and the build
    writes the report once, after its date pass, with the dates and the
    front page's title quotes in it (`print_the_build_changes`)."""
    handed_a_report = isinstance(report_changes, dict)
    if handed_a_report:
        report = report_changes
    elif report_changes is not None:
        report = {}
    else:
        report = None
    after = _preflight(course_dir, section_dir, config_path, settings.file_bytes, 0, report)
    if report is not None and not handed_a_report:
        print_the_build_changes(report, report_changes)
    if after is None:
        return settings
    return after


def _preflight(course_dir: Path, section_dir: Path, config_path: Path,
               config_bytes_given, _attempt: int, report=None):
    """Discover new items and append them to course_config.json. Return the
    BuildSettings it ends with, or None when the settings could not be read.
    Also: any newly discovered folders are added to the expandable list.
    Also: any newly discovered folders are added to the expandable list.

    `report`: None writes as below. A dict (#899 U4d-4) writes nothing and
    instead fills it with every change the writes would have made: "config"
    (the read bytes' SHA-256 and each top-level member changed, before and
    after) and "pending" (each index.md note change, by path inside the
    course, with the bytes read and the text the write would leave, made a
    splice by `_pages_the_build_changes`). Nothing is written, so there is
    no compare-and-swap and no retry: it reads once.

    It NEVER changes `hidden` (issue #265, 2026-09-24). It used to take a
    newly discovered folder OUT of `hidden` and write the list back — so a
    folder the teacher had ticked hidden and then moved (or made again at
    the other level, or listed in the wrong scope) was un-hidden on every
    build, the tick erased from the file while the app went on showing it,
    and the next Save put it back for the next build to take out again.
    Measured on five folder shapes, all five looping. `hidden` is the
    apps' alone now: a "new" folder already named there stays hidden, which
    errs the safe way — hiding from the sidebar never unpublishes a page.
    Excludes any items listed in excluded_items (skips discovery, does not un-hide, and manages index.md note).

    NOT add-only, and this docstring said it was until 2026-09-07. Since
    2026-08-24 (GUI-IMPROVEMENTS row 377) excluded_items is AUTHORITATIVE:
    a name listed there is also DROPPED from shared_folders / shared_files /
    per_section_folders / per_section_files if it is found back in one, with a
    console line saying so and the config written back. Without that, a hand
    edit or an app that wrote the key without removing the name produced a site
    that published a folder while the console and the index.md note both said
    it was excluded.
    """
    # Read the BYTES, not just the parsed object: the write at the end of this
    # function is a compare-and-swap against exactly what was read here.
    #
    # This reads the configuration, spends a while scanning the course's
    # folders, and then writes what it computed. The app can write the SAME
    # file in that window — renaming a folder does, and it writes at once
    # rather than at Save because the folder has really moved. The loser of
    # that race used to be silent: preflight wrote its own older read back and
    # the rename's keys simply vanished, leaving the folders moved and the
    # configuration naming the old name. Redoing the discovery against the new
    # contents is safe, because it is a pure function of (what is on disk,
    # what the config says). It is not add-only — an excluded name is dropped
    # from the copy lists — but that is a function of the same two inputs, so
    # redoing it against newer contents still cannot lose anything.
    #
    # The build hands over the bytes it read at its start (#999), so the
    # first attempt does not open the file again; a retry reads it afresh.
    try:
        if config_bytes_given is not None and _attempt == 0:
            config_bytes_when_read = config_bytes_given
        else:
            with open(config_path, "rb") as f:
                config_bytes_when_read = f.read()
        cfg = json.loads(config_bytes_when_read.decode("utf-8"))
    except Exception as e:
        print(f"❌ Could not read course_config.json for preflight: {e}")
        return None

    # Read current lists (copy so we can mutate safely)
    shared_folders = list(cfg.get("shared_folders", []))
    shared_files = list(cfg.get("shared_files", []))
    per_section_folders = list(cfg.get("per_section_folders", []))
    per_section_files = list(cfg.get("per_section_files", []))
    expandable_list = list(cfg.get("expandable", []))
    excluded_items = cfg.get("excluded_items") or {}
    excluded_shared = set(excluded_items.get("shared") or [])
    excluded_per_section = set(excluded_items.get("per_section") or [])

    # The key is authoritative. Absence from a copy list is what actually
    # keeps a folder out of the site, and excluded_items is what stops
    # preflight putting it back - so a name in BOTH would publish while the
    # console and the index.md note say it is excluded. That state is never
    # written by a correct app, but a hand edit, a stale copy of the config
    # saved over a newer one, or an app that records the key without dropping
    # the name can all produce it. Reconcile here so the two can never
    # disagree, and say so (decided 2026-08-24, Piece 2 review).
    reconciled_changed = False
    for scope_label, names, list_pairs in (
        ("shared", excluded_shared, (("folder", shared_folders), ("file", shared_files))),
        ("per-section", excluded_per_section, (("folder", per_section_folders), ("file", per_section_files))),
    ):
        for kind, copy_list in list_pairs:
            for name in list(copy_list):
                if name in names:
                    copy_list.remove(name)
                    reconciled_changed = True
                    print(f"🚫 Dropped excluded {scope_label} {kind} from the copy list: {name} (listed in excluded_items)")

    # The teacher's How I Teach page is never on the website (#209). A course
    # whose page predates the rule has it LISTED — discovery used to add every
    # top-level file — so it is dropped here and the configuration written
    # back without it, the way an excluded name is dropped above.
    for scope_label, copy_list in (("shared", shared_files), ("per-section", per_section_files)):
        for name in list(copy_list):
            if how_i_teach.is_kept_off_the_website(str(name)):
                copy_list.remove(name)
                reconciled_changed = True
                # A copy kept by Undo (#1068) is said once, by
                # announce_copies_kept_by_undo, and never by its name.
                if how_i_teach.is_how_i_teach_or_its_version(str(name)):
                    print(f"🔒 Took {scope_label} file {name} off the copy list: it is your How I Teach page, "
                          f"which is never on the website.")

    # Nor is a folder kept by Undo (#1068, ruling 218.1): taken off the lists,
    # and said once, by announce_copies_kept_by_undo, never by its name.
    # `hidden` is the teacher's own (#265) and is left as it is.
    expandable_changed = False
    for folder_list in (shared_folders, per_section_folders, expandable_list):
        without_kept = how_i_teach.without_folders_kept_by_undo(folder_list)
        if len(without_kept) == len(folder_list):
            continue
        folder_list[:] = without_kept
        reconciled_changed = True
        if folder_list is expandable_list:
            expandable_changed = True

    # Discover
    disc_shared_folders, disc_shared_files = discover_shared_items(course_dir)
    disc_sec_folders, disc_sec_files = discover_section_items(section_dir)

    # Filter out excluded items from discovery and print skip notices
    allowed_disc_shared_folders = []
    for f in disc_shared_folders:
        if f in excluded_shared:
            print(f"🚫 Skipping excluded shared folder: {f} (listed in excluded_items)")
        else:
            allowed_disc_shared_folders.append(f)

    allowed_disc_shared_files = []
    for f in disc_shared_files:
        if f in excluded_shared:
            print(f"🚫 Skipping excluded shared file: {f} (listed in excluded_items)")
        else:
            allowed_disc_shared_files.append(f)

    allowed_disc_sec_folders = []
    for f in disc_sec_folders:
        if f in excluded_per_section:
            print(f"🚫 Skipping excluded per-section folder: {f} (listed in excluded_items)")
        else:
            allowed_disc_sec_folders.append(f)

    allowed_disc_sec_files = []
    for f in disc_sec_files:
        if f in excluded_per_section:
            print(f"🚫 Skipping excluded per-section file: {f} (listed in excluded_items)")
        else:
            allowed_disc_sec_files.append(f)

    # Determine which folders are *new* (before mutating lists)
    new_shared_folders = [x for x in allowed_disc_shared_folders if x not in shared_folders]
    new_sec_folders = [x for x in allowed_disc_sec_folders if x not in per_section_folders]

    # Appends only — the excluded names were already dropped, above
    added_sf = _safe_unique_append(shared_folders, allowed_disc_shared_folders)
    added_sfi = _safe_unique_append(shared_files, allowed_disc_shared_files)
    added_psf = _safe_unique_append(per_section_folders, allowed_disc_sec_folders)
    added_psfi = _safe_unique_append(per_section_files, allowed_disc_sec_files)

    # For newly discovered folders: ensure in expandable. NOT un-hidden:
    # `hidden` is what the teacher ticked, and only the apps write it — see
    # this function's docstring (issue #265).
    for name in new_shared_folders + new_sec_folders:
        if name not in expandable_list:
            expandable_list.append(name)
            expandable_changed = True
            print(f"➕ Marked newly discovered folder as expandable: {name}")

    # Synchronize index.md sentinel notes for excluded and non-excluded folders.
    # Never in a folder kept by Undo: what is in it stays as it was kept (#1068).
    start_sentinel, end_sentinel, note_body = _get_excluded_note_config()
    try:
        if course_dir.exists():
            for item in course_dir.iterdir():
                if item.is_dir() and not _is_hidden(item.name) and not _is_section_folder(item.name) and not _is_media_name(item.name) and item.name not in _IGNORED_SHARED_FOLDERS and not how_i_teach.is_a_folder_kept_by_undo(item.name):
                    idx_file = item / "index.md"
                    if idx_file.exists():
                        _sync_sentinel_note(idx_file, item.name in excluded_shared, course_dir,
                                            start_sentinel, end_sentinel, note_body, report)

            for sec_item in course_dir.iterdir():
                if sec_item.is_dir() and _is_section_folder(sec_item.name):
                    for item in sec_item.iterdir():
                        if item.is_dir() and not _is_hidden(item.name) and not _is_media_name(item.name) and not how_i_teach.is_a_folder_kept_by_undo(item.name):
                            idx_file = item / "index.md"
                            if idx_file.exists():
                                _sync_sentinel_note(idx_file, item.name in excluded_per_section, course_dir,
                                                    start_sentinel, end_sentinel, note_body, report)
    except Exception as e:
        print(f"⚠️ Could not synchronize excluded folder notes: {e}")

    print(f"\n📌 Auto-discovered shared folders: {allowed_disc_shared_folders or '—'}")
    print(f"📌 Auto-discovered shared files: {allowed_disc_shared_files or '—'}")
    print(f"📌 Auto-discovered per-section folders: {allowed_disc_sec_folders or '—'}")
    print(f"📌 Auto-discovered per-section files: {allowed_disc_sec_files or '—'}")

    if any([added_sf, added_sfi, added_psf, added_psfi, expandable_changed, reconciled_changed]):
        cfg_as_read = dict(cfg)
        cfg["shared_folders"] = shared_folders
        cfg["shared_files"] = shared_files
        cfg["per_section_folders"] = per_section_folders
        cfg["per_section_files"] = per_section_files
        if expandable_changed:
            cfg["expandable"] = expandable_list
        if report is not None:
            # Writes nothing (#899 U4d-4): the settings this build goes on
            # with are exactly what the write below would have left.
            report["config"] = _settings_changes(config_bytes_when_read, cfg_as_read, cfg)
            return BuildSettings.from_config(cfg)
        # Compare-and-swap: only write if nothing else has written since the
        # read at the top. See this function's docstring for what used to be
        # lost. The look and the write are one step for the whole course
        # (#868): two builds that each found a new folder both saw the file
        # unchanged, and the second rename threw the first's folder away, 95
        # to 98 times of 100 when started together. Now the second waits
        # here, sees the first's write and starts again from it, below, once
        # the lock is given back.
        with _HoldingTheCourseDatingLock(config_path):
            try:
                with open(config_path, "rb") as f:
                    config_bytes_now = f.read()
            except Exception:
                config_bytes_now = config_bytes_when_read
            if config_bytes_now == config_bytes_when_read:
                _atomic_write_json_with_backup(config_path, cfg)
        if config_bytes_now != config_bytes_when_read:
            if _attempt >= 2:
                print("⚠️ course_config.json kept changing while preflight ran; "
                      "leaving the file alone and building with what is there now.")
                try:
                    latest = json.loads(config_bytes_now.decode("utf-8"))
                except Exception:
                    return BuildSettings.from_config(cfg)
                # Returning the raw file would hand the build a configuration
                # whose EXCLUSIONS have not been reconciled — and nothing
                # downstream of preflight consults `excluded_items`, so a folder
                # the teacher excluded would be published on this build. The
                # file is still left alone; only what this build is given is
                # corrected.
                return BuildSettings.from_config(_dropping_excluded_items(latest))
            print("ℹ️ course_config.json changed while preflight was looking "
                  "(a rename, most likely) — reading it again.")
            return _preflight(
                course_dir, section_dir, config_path, None, _attempt + 1
            )
        # What was written, so the build's copies match the file it left
        # (and, if the write failed, still match the settings it builds with).
        return BuildSettings.from_config(cfg)

    print("ℹ️ No new items discovered; course_config.json unchanged.")
    return BuildSettings(cfg, config_bytes_when_read)
# =============================================================================

# === NEW: Fix Netlify static import for course_config.json ====================
def _write_the_build_settings(destination: Path, settings: BuildSettings):
    """Put the build's one reading at `destination` (#999), never a fresh copy
    of the file: a Save since the build started must not reach this site.
    Left alone when it already holds those bytes."""
    try:
        if destination.read_bytes() == settings.file_bytes:
            return
    except OSError:
        pass
    destination.write_bytes(settings.file_bytes)


def _copy_course_config_into_quartz(course_dir: Path, output_dir: Path,
                                    settings: BuildSettings | None = None):
    """
    Put the build's settings at <output_dir>/quartz/course_config.json, where
    the site's components import them. With `settings`, the build's one
    reading (#999); without, a copy of <course_dir>/course_config.json.
    If missing at the course root, write a minimal default to prevent build errors.
    """
    src = course_dir / "course_config.json"
    quartz_dir = output_dir / "quartz"
    quartz_dir.mkdir(parents=True, exist_ok=True)
    dst = quartz_dir / "course_config.json"

    if settings is not None:
        _write_the_build_settings(dst, settings)
        print(f"✅ Copied course_config.json → {dst.relative_to(output_dir)}")
    elif src.exists():
        shutil.copy2(src, dst)
        print(f"✅ Copied course_config.json → {dst.relative_to(output_dir)}")
    else:
        fallback = {"courseCode": course_dir.name, "notes": "auto-generated fallback"}
        dst.write_text(json.dumps(fallback, indent=2), encoding="utf-8")
        print(f"ℹ️ No course_config.json found at {src}; wrote a minimal default to {dst}")

def _patch_quartz_imports_to_local_config(quartz_dir: Path):
    """
    Ensure Quartz components import course_config.json from the local quartz/ folder.
    Rewrites any existing import that targets course_config.json to the correct relative path.
    """
    targets = [
        quartz_dir / "components" / "Explorer.tsx",
        quartz_dir / "components" / "scripts" / "explorer.inline.ts",
    ]
    cfg_path = quartz_dir / "course_config.json"

    for fp in targets:
        if not fp.exists():
            continue
        rel_to_cfg = os.path.relpath(cfg_path, start=fp.parent).replace(os.sep, "/")
        try:
            src = fp.read_text(encoding="utf-8")
        except Exception as e:
            print(f"⚠️ Could not read {fp} to patch imports: {e}")
            continue

        # Replace any import ... from "....course_config.json"
        new_src, n = re.subn(
            r'(import\s+courseConfig\s+from\s+["\'])(.*?course_config\.json)(["\'])',
            rf'\1{rel_to_cfg}\3',
            src,
            flags=re.IGNORECASE,
        )

        if n == 0 and "course_config.json" not in src:
            # As a fallback, inject an import at the top
            new_src = f'import courseConfig from "{rel_to_cfg}"\n' + src

        if new_src != src:
            try:
                fp.write_text(new_src, encoding="utf-8")
                print(f"🔧 Patched import in {fp.relative_to(quartz_dir)} → {rel_to_cfg}")
            except Exception as e:
                print(f"⚠️ Could not write patched imports to {fp}: {e}")
        else:
            print(f"✔️  Import in {fp.relative_to(quartz_dir)} already points to {rel_to_cfg}")
# =============================================================================

# === NEW: Netlify link helper (no deploy here) ===============================
def _ensure_netlify_link(output_dir: Path, course_dir: Path):
    """
    Ensure output_dir contains a .netlify folder so 'netlify deploy' can diff.
    Prefer a symlink to an existing root .netlify; if that fails, copy.
    (This script does not deploy; it just makes the eventual deploy faster.)
    """
    dst = output_dir / ".netlify"
    if dst.exists():
        print("✔️  .netlify already present in output (will enable CLI diff).")
        return

    candidates = [course_dir / ".netlify", course_dir.parent / ".netlify"]
    for src in candidates:
        if src.exists() and src.is_dir():
            try:
                toolchain_paths.link_directory(src.resolve(), Path(dst))
                print(f"🔗 Linked .netlify → {src}")
                return
            except Exception as e:
                print(f"ℹ️ Symlink failed ({e}); attempting a copy...")
                try:
                    shutil.copytree(src, dst)
                    print("📦 Copied .netlify into output directory.")
                    return
                except Exception as e2:
                    print(f"⚠️ Could not copy .netlify folder: {e2}")
    # No message when there is nothing to link: that is the NORMAL state for
    # a fresh folder, and printing "Netlify" mid-preview made a teacher read
    # a routine build as a publishing failure (real smoke test, 2026-08-20).
# =============================================================================

# ---------------------------------------------------------------------------
# Curriculum coverage heat map
# ---------------------------------------------------------------------------
# Ontario asks two different things of a course: every SPECIFIC (minor)
# expectation should be addressed at least once, and every OVERALL (major)
# expectation must be evaluated for marks at least once. Both are easy to
# lose track of in November. This builds a page that answers them at a
# glance, from the site's own links — so it cannot drift from the course.
#
# What counts as coverage is deliberately narrow: a transclusion or link
# inside a `%%curriculum-start%%` / `%%curriculum-end%%` block. That is the
# form the course uses to say "this page addresses this expectation" on
# purpose, as opposed to a passing mention in prose.

# The generated page's title. Used by the generator, by the Key Links
# insertion, and by the Explorer omit list, so the three cannot drift.
COVERAGE_PAGE_TITLE = "Curriculum Coverage"

# The two explanatory sections at the foot of the coverage page. They are
# written for a teacher meeting the map for the first time, and a course
# can switch them off once that conversation has happened.
COVERAGE_NOTES = """## What counts

A page addresses an expectation when it **transcludes** it — when the
expectation's own wording appears in the page's *Curriculum
connection*. That is the deliberate form.

A passing mention in prose does not count. A concept page can discuss an
idea, and even link to the expectation behind it in a sentence, without
claiming to have addressed it — which is why the number here is usually
lower than the backlinks count on the expectation's own page, and why it
means more. If a page genuinely covers an expectation, put it in that
page's *Curriculum connection* rather than leaving it as a mention.

**Only pages this course teaches count.** The page carrying the
connection has to be reachable from a class page — linked from one
directly, or from a page a class page links to. A page written in August
and never put into a class has addressed nothing yet, and a page reached
only from Key Links is a reference, not a lesson.

**Only published pages count.** A page marked `publish: false` is not on
the site yet, so it cannot have addressed anything — next week's lesson,
written early, leaves the map exactly where it was until the day it is
published.

An expectation counts as **assessed** when one of those pages is in a
folder that counts for marks — {graded_folders} for this course, which you
can change in Settings. Ontario asks that every overall expectation be
evaluated for marks at least once; the chips under each strand letter
answer that, and the ring on a cell shows which specific expectations carry
assessed work.

## Reading it honestly

Red is not failure — in September everything is red, and that is what the
first months of a course look like. What matters is the direction of
travel, and whether anything is still red in May.

A strand of red in the skills strand usually means something different:
those expectations are being met in every investigation without being
cited by code. If that is the case here, it is worth citing a few of them
where they genuinely apply rather than leaving the record silent.
"""

# The part of the notes about the chips, and what a map with no overall
# expectations (the College Board's skills, #128) says in its place.
COVERAGE_NOTES_CHIPS = """Ontario asks that every overall expectation be
evaluated for marks at least once; the chips under each strand letter
answer that, and the ring on a cell shows which specific expectations carry
assessed work."""
COVERAGE_NOTES_NO_CHIPS = """The ring on a cell shows which expectations
carry assessed work."""

# What names a specific expectation's page: its code, the WHOLE name (#128).
# Three shapes. Ontario's (and BC's) letter-first `A1.1`, `b2.3` — a letter,
# digits, a dot, digits; the College Board's skills, `1.A` — digits, a dot, ONE
# letter; and its learning objectives, `CRD-1.A`, `AAP-2.B` — two to four
# CAPITAL letters, a hyphen, digits, a dot, one capital letter. Measured before
# widening: none of the 2,842 curriculum pages shipped under support/ changes
# classification. Still refused: `12.3` (a numbered or versioned page), `B2`
# and `A1. Heading` (strand and overall pages), `1.A.1` and `CRD-1.A.1` (AP
# essential-knowledge codes, not measured on a real course).
# `contracts/shared-rules.json` -> `curriculumRules.isExpectationCode` is the
# list both apps run too; `fullmatch`, not `^...$`, because `$` also matches
# before a trailing newline.
EXPECTATION_CODE = re.compile(r"[A-Za-z]\d+\.\d+|\d+\.[A-Za-z]|[A-Z]{2,4}-\d+\.[A-Z]")
OVERALL_FILE = re.compile(r"^([A-Za-z]\d+)\.\s")
# A curriculum block is found by _curriculum_blocks_outside_code (#313), not
# by a regex over the raw text: a marker shown inside code is not one.
# What a link names, for "pages the course teaches" and the coverage count.
# Heading BEFORE alias, the order Quartz and Obsidian write them in, so
# [[Page#Heading|words]] and ![[A1.1#Examples\|see]] are links to Page and
# A1.1 (until #314 the alias came first and neither matched at all). The
# heading stops at '[', as Quartz's own wikilinkRegex does: the reorder
# alone let `type [[` in inline code on Tutorials/Scavenger Hunt.md (the
# example course and every skeleton family, 90 files) run on through a
# "### Heading" and swallow the real [[Help Sessions|...]] after it. With
# '[' excluded, 0 differences over all 12,490 pages in support/. Shared
# contract: contracts/shared-rules.json -> readingALink.
BLOCK_LINK = re.compile(r"!?\[\[([^\]|#]+?)(?:#[^\[\]|]*)?(?:\\?\|[^\]]*)?\]\]")
TRANSCLUSION = re.compile(r"!\[\[([^\]|#]+?)(?:#[^\[\]|]*)?(?:\\?\|[^\]]*)?\]\]")


def is_expectation_code(stem: str) -> bool:
    """Whether a page name is an expectation's code, the whole name."""
    return EXPECTATION_CODE.fullmatch(str(stem)) is not None


def _is_learning_objective(code: str) -> bool:
    """`CRD-1.A`: a College Board learning objective, grouped by its prefix."""
    return "-" in code


def _is_letter_first(code: str) -> bool:
    return code[:1].isalpha() and not _is_learning_objective(code)


def strand_of(code: str) -> str:
    """
    The column a code sits in. Letter-first codes group by their letter,
    UPPER-CASED so a lower-case `b2.3` joins strand B rather than opening a
    column of its own; digit-first codes (`1.A`) by their number — a College
    Board skill category; learning objectives (`CRD-1.A`) by their prefix, the
    big idea (`CRD`).
    """
    if _is_learning_objective(code):
        return code.split("-", 1)[0]
    if _is_letter_first(code):
        return code[0].upper()
    return code.split(".")[0]


def overall_of(code: str):
    """The overall expectation a letter-first code belongs to (`B2` for
    `b2.3`, upper-cased like its strand), or None for a digit-first code,
    which has no overall expectation to be evaluated."""
    if not _is_letter_first(code):
        return None
    return code.split(".")[0].upper()


def code_sort_key(code: str):
    """
    Order within and across strands. Letter-first before digit-first, then by
    number — so `A2.1` before `A10.1`, `2.A` before `12.A`, and learning
    objectives last, by prefix, then number, then letter (`AAP-2.B` before
    `CRD-1.A` before `CRD-2.A`). The old key read `int(code.split(".")[0][1:])`,
    which is `int("")` for `1.A`: widening the rule without this would have
    stopped the build.
    """
    if _is_learning_objective(code):
        prefix, rest = code.split("-", 1)
        number, letter = rest.split(".", 1)
        return (2, prefix, int(number), 0, letter.upper())
    head, tail = code.split(".", 1)
    if _is_letter_first(code):
        return (0, head[0].upper(), int(head[1:]), int(tail), "")
    return (1, "", int(head), 0, tail.upper())


def _strand_sort_key(strand: str):
    """Letter strands, then skill numbers, then learning-objective prefixes."""
    if strand.isdigit():
        return (1, int(strand), "")
    if len(strand) > 1:
        return (2, 0, strand)
    return (0, 0, strand)


def _is_single_folder_name(name: str) -> bool:
    """
    Whether a configured folder name is just that — a name, not a path.

    `curriculum_folders` (and the legacy `curriculum_folder`) come from
    `course_config.json`, and each value is used to build a path. "../Other
    Course/Curriculum" or an absolute path would quietly build somebody else's
    expectations into this site, and a value like "shared/Curriculum" would
    work here while disagreeing with every other reader. A name with a
    separator in it is a mistake either way, so it is refused.
    """
    text = str(name)
    if not text or text in (".", ".."):
        return False
    if "/" in text or "\\" in text:
        return False
    return True


def configured_curriculum_folders(config: dict) -> list:
    """
    The curriculum folders a course DECLARES, in its own order (#128).

    `curriculum_folders` (a list) first, then the legacy `curriculum_folder`
    (one name) if it is not already there — read and unioned forever, because
    that is what makes a folder written down by an older Plantoir still count.
    The FIRST name is the course's primary curriculum folder: its map keeps the
    title `Curriculum Coverage` whatever else is declared, so no site that has
    one map today ever has it renamed. Non-strings, empty names, path-like
    names and repeats (in any letter case) are dropped.
    `contracts/shared-rules.json` -> `specialNames.curriculumFoldersResolution`.
    """
    candidates = []
    plural = config.get("curriculum_folders") if isinstance(config, dict) else None
    if isinstance(plural, list):
        candidates.extend(plural)
    legacy = config.get("curriculum_folder") if isinstance(config, dict) else None
    if legacy is not None:
        candidates.append(legacy)
    names, seen = [], set()
    for name in candidates:
        if not isinstance(name, str) or not name or not _is_single_folder_name(name):
            continue
        if name.lower() in seen:
            continue
        seen.add(name.lower())
        names.append(name)
    return names


def _curriculum_pages_in_order(curriculum_dir: Path) -> list:
    """
    Every page in a curriculum folder, SHALLOWEST first, then by path.

    Recursive (#128): a College Board folder can keep its skills in unit
    subfolders. Depth first because a plain path sort puts `(old)/A1.1` and
    `2019 version/A1.1` ahead of the top-level `A1.1` — digits and brackets
    sort before letters — and the map would point at the archive (measured).
    """
    pages = [page for page in curriculum_dir.rglob("*.md") if page.is_file()]
    return sorted(pages, key=lambda page: (len(page.relative_to(curriculum_dir).parts),
                                           page.relative_to(curriculum_dir).as_posix()))


def _holds_expectation_pages(folder: Path, letter_first_only: bool = False) -> bool:
    for page in folder.rglob("*.md"):
        if not is_expectation_code(page.stem):
            continue
        if letter_first_only and not _is_letter_first(page.stem):
            continue
        return True
    return False


def _find_curriculum_folders(content_root: Path, configured: list) -> list:
    """
    The folders this build draws a coverage map from, primary first (#128).

    Every DECLARED folder (`configured_curriculum_folders`) that holds at least
    one expectation page, in the course's own order. A declared name finds its
    folder in any letter case, and the ON-DISK spelling is what the map is
    titled by.

    Only when no declared folder holds a page does the old scan run — the
    alphabetically first top-level folder whose name mentions "curriculum"
    and holds a page — and it gives ONE folder, exactly as before. A course
    made from scratch declares nothing, so this is still the real path for
    many courses; it is deliberately NOT additive (Russell's ruling on #128): a
    second "…Curriculum…" folder, an archived copy of a revised curriculum
    say, gets a map only when the teacher declares it, which both apps offer.
    """
    if not content_root.is_dir():
        return []
    on_disk = sorted(entry for entry in content_root.iterdir() if entry.is_dir())
    found = []
    for name in configured:
        match = None
        for candidate in on_disk:
            if candidate.name == name:
                match = candidate
                break
        if match is None:
            for candidate in on_disk:
                if candidate.name.lower() == name.lower():
                    match = candidate
                    break
        if match is None or match in found:
            continue
        if _holds_expectation_pages(match):
            found.append(match)
    if found:
        return found
    # The fallback keeps its pre-#128 answer: a folder holding a LETTER-FIRST
    # code (`A1.1`, the only shape there was) is preferred, and only when none
    # does is a folder of other codes taken. Without this a scratch two-curricula course
    # whose College Board folder has `1.A` pages silently swapped its Ontario
    # map for College Board's under the same title, because `College Board…`
    # sorts before `Ontario…` (measured on the #128 implementation review).
    for letter_first_only in (True, False):
        for candidate in on_disk:
            if "curriculum" not in candidate.name.lower():
                continue
            if _holds_expectation_pages(candidate, letter_first_only=letter_first_only):
                return [candidate]
    return []


def coverage_page_titles(folder_names: list, primary: str = None) -> list:
    """
    The title of each map, in the order given (#128).

    The PRIMARY folder's map is `Curriculum Coverage` — so a course with one
    map keeps the page, the URL and every link to it exactly as they were, and
    a course that later declares a second folder does not have its first map
    renamed under it. Every other map is `<Folder> Coverage`. Two titles that
    would read the same (a second folder literally called "Curriculum") get
    " (2)", " (3)"… rather than one page overwriting the other.
    `contracts/shared-rules.json` -> `curriculumRules.coveragePageTitles`.
    """
    titles, taken = [], set()
    for name in folder_names:
        if primary is not None and name.lower() == str(primary).lower():
            title = COVERAGE_PAGE_TITLE
        else:
            title = f"{name} Coverage"
        base, number = title, 2
        while title.lower() in taken:
            title = f"{base} ({number})"
            number += 1
        taken.add(title.lower())
        titles.append(title)
    return titles


def _first_existing_page(content_root: Path, titles: list):
    """The first of these titles already a page at the top of content_root,
    or None."""
    for title in titles:
        if (content_root / f"{title}.md").exists():
            return title
    return None


def hand_written_coverage_page(content_root: Path, plan: list):
    """The health fact `hand_written_coverage_page`: the title of the first map
    (primary first) whose page is ALREADY in the content — the teacher's own,
    about to be overwritten — or None. `Curriculum Coverage` when there is no
    map at all, as before #128."""
    titles = [title for _, title in plan] or [COVERAGE_PAGE_TITLE]
    return _first_existing_page(content_root, titles)


def plan_coverage_maps(content_root: Path, configured: list) -> list:
    """
    [(folder, title)] for every map this build would write, primary first —
    worked out whether or not the map is switched on, because the sidebar,
    the Backlinks panel and the health check all need the names either way.
    The fallback folder, found by the scan, is the primary one.
    """
    folders = _find_curriculum_folders(content_root, configured)
    if not folders:
        return []
    names = [folder.name for folder in folders]
    declared_with_pages = [name for name in configured
                           if any(name.lower() == found.lower() for found in names)]
    primary = configured[0] if declared_with_pages else names[0]
    return list(zip(folders, coverage_page_titles(names, primary)))


# The titles of this build's coverage maps, lower-cased: every place that
# must never treat a map as a lesson (class-page detection, the date passes)
# asks `_is_coverage_page_name` rather than comparing against one literal.
# Before a build sets them, the one title every course has always had.
_coverage_titles_lower = {COVERAGE_PAGE_TITLE.lower()}


def set_coverage_titles(titles: list) -> None:
    """This build's map titles (the `set_unit_word` pattern: one build is one
    process, so module state is per build). `Curriculum Coverage` is always
    included — a teacher's leftover page by that name is not a lesson either."""
    global _coverage_titles_lower
    _coverage_titles_lower = {COVERAGE_PAGE_TITLE.lower()} | {str(title).lower() for title in titles}


def _is_coverage_page_name(name: str) -> bool:
    """A page name or file name (with or without .md) that is one of this
    build's coverage maps."""
    text = str(name).lower()
    if text.endswith(".md"):
        text = text[:-3]
    return text in _coverage_titles_lower


def _collect_expectations(curriculum_dir: Path, printer=print):
    """
    Specific expectations by code, and overall expectations by code.

    Recursive, shallowest page first (`_curriculum_pages_in_order`). A code met
    twice in one folder — `Unit 1/1.A` and `Unit 2/1.A`, or `b2.3` beside
    `B2.3` — is ONE cell, the first page kept, and one console line says which,
    so a run record can answer "why does my map point there?".
    """
    specific, overall, seen = {}, {}, {}
    for page in _curriculum_pages_in_order(curriculum_dir):
        stem = page.stem
        if is_expectation_code(stem):
            key = stem.upper()
            if key in seen:
                kept = seen[key].relative_to(curriculum_dir).with_suffix("").as_posix()
                printer(f"⚠️  {curriculum_dir.name} has two pages called {stem} — "
                        f"the map uses {kept}")
                continue
            seen[key] = page
            specific[stem] = page
            continue
        heading = OVERALL_FILE.match(stem)
        if heading:
            overall.setdefault(heading.group(1).upper(), page)
    return specific, overall


def _is_draft(text: str) -> bool:
    """
    Is this page held back from the built site?

    Visibility is `publish: false`. `draft: true` is the older spelling
    with the opposite polarity and is still read, because a teacher's
    existing course may carry it — but an explicit `publish` always wins.

    The text this runs over has ALREADY been through `process_frontmatter`:
    its callers are the curriculum-coverage map and the date pass for the
    pages a class brings (`_date_pages_from_their_classes`), which walk the merged
    `content/` tree. So the per-section keys are gone, `draft:` has been
    deleted, and PyYAML has rewritten any real boolean as lowercase `false`.
    The `draft` branch below is therefore unreachable for anything the build
    copied, and is kept only so that handing this raw source text still
    answers the way the site would.

    It asks `page_visibility` rather than deciding for itself, because this
    used to lowercase the value and so called `publish: "False"` and
    `publish: fAlSe` hidden — both of which are pages students can see.
    A page wrongly left out of the coverage map is an expectation the map
    says nobody teaches.
    """
    # Line endings first. The native Windows build writes its processed
    # copies in text mode, so every page it reads back here ends its lines
    # in CR LF, and a teacher's own page saved on Windows may too. Without
    # this, `---\r\n` was not a fence and a page with `publish: false` read
    # as VISIBLE (measured 2026-09-30, test_unreadable_page_settings on
    # Windows 11). python-frontmatter, which the site's own reading goes
    # through, accepts either ending.
    text = text.replace("\r\n", "\n")
    if not text.startswith("---\n"):
        return False
    end = text.find("\n---", 4)
    if end < 0:
        return False
    lines = text[4:end].split("\n")
    publish_value = None
    draft_value = None
    for index, line in enumerate(lines):
        # `publish : x` and `"publish": x` are the same key to YAML, and
        # `publish:x` is NOT a key at all — it is one plain scalar, which is
        # why the colon has to be followed by a space, a tab or the end of the
        # line. None of those can survive `process_frontmatter`, which
        # rewrites every key, so this only matters if raw source text is ever
        # handed here — but a reader that agrees with the site on every line
        # costs one character class more than one that agrees on most of them.
        match = re.match(r"^[\"']?(publish|draft)[\"']?[ \t]*:(?=[ \t]|$)(.*)$", line)
        if match:
            # The LAST line wins, because that is the one PyYAML keeps when a
            # page carries the same key twice.
            pair = (match.group(2), _first_non_blank(lines, index))
            if match.group(1) == "publish":
                publish_value = pair
            else:
                draft_value = pair
    if publish_value is not None:
        return page_visibility.publish_family_answer(*publish_value) == page_visibility.HIDDEN
    if draft_value is not None:
        return page_visibility.draft_family_answer(*draft_value) == page_visibility.HIDDEN
    return False


def _first_non_blank(lines: list, index: int):
    """The first line after `index` that is not blank, or None."""
    for line in lines[index + 1:]:
        if page_visibility.trim(line) != "":
            return line
    return None


def class_folder_name(config: dict) -> str:
    """
    WHERE A NEW CLASS PAGE IS WRITTEN — see `class_pages.folder_name`.

    Kept as a name here because `test_class_folder.py` imports it and it is the
    name every write-up refers to, but the RULE lives in `class_pages.py`,
    which `setup_course.py` also reads. One rule, one home: four disagreeing
    implementations of this question is what the whole `classFolder` contract
    was written to end, and a fifth living here would be the same mistake.
    """
    return class_pages.folder_name(config)


def class_folder_names(config: dict) -> list:
    """
    WHICH FOLDERS COUNT as holding class pages — see `class_pages.folder_names`.
    """
    return class_pages.folder_names(config)


GRADED_FOLDERS_KEY = "graded_folders"


def graded_folder_names(config: dict):
    """
    Which folders hold work that COUNTS FOR MARKS, and whether the teacher has
    said so explicitly.

    Returns `(names, was_configured)`. An expectation is "assessed" — the ring
    on a cell in the Curriculum Coverage map, and Ontario's requirement that
    every overall expectation be evaluated at least once — when a page that
    addresses it lives in one of these.

    **An ABSENT key is not an empty list, and the difference is the whole
    migration.** Absent means the teacher has never been asked, so the historical
    rule applies: any folder whose name CONTAINS "task". Every course made
    before this key existed keeps exactly the marks it had. An empty list means
    the teacher was asked and cleared it, which is a real answer and is left
    alone.

    Why that matters concretely: the exact-name rule is NARROWER than the
    substring one. `support/skeletons` ships a family whose folder is called
    "Thinking Tasks", which the old rule counted and a pool of ["Tasks"] would
    not — so seeding every course with ["Tasks"] would have silently taken the
    assessed marks off that course's map.

    Nothing is written back to the config here either. Both apps DO preserve
    keys they do not know about, so the general claim that a build's write would
    be dropped is too strong; the real risk is narrower and quite enough — an
    app holding a copy of the file it loaded BEFORE the build wrote the key will
    overwrite it on the next save, and a teacher with Settings open during a
    preview is an ordinary thing rather than a corner case.

    Pinned by contracts/shared-rules.json -> gradedFolders.
    """
    if GRADED_FOLDERS_KEY not in config:
        return [], False
    names = []
    for folder in config.get(GRADED_FOLDERS_KEY) or []:
        if folder:
            names.append(str(folder))
    return names, True


def _has_graded_folders(content_root: Path, graded_folders: list, was_configured: bool) -> bool:
    """
    Whether any folder in the merged content tree counts for marks.

    Configured: at least one directory matches a name in `graded_folders` (case-insensitively).
    Not configured (historical): at least one directory contains "task" (case-insensitively).
    """
    if was_configured:
        wanted = {str(name).lower() for name in (graded_folders or []) if name}
        if not wanted:
            return False
        for p in content_root.rglob("*"):
            if p.is_dir() and p.name.lower() in wanted:
                return True
        return False
    else:
        for p in content_root.rglob("*"):
            if p.is_dir() and "task" in p.name.lower():
                return True
        return False


def _escaped_for_markdown(text: str) -> str:
    """
    A folder's name, safe to drop into the page's prose.

    These names are the teacher's own, and a folder called `Tasks*` or one
    containing `[[` would otherwise close the bold early or inject a wikilink
    into a page Plantoir wrote.
    """
    escaped = text
    for character in ("\\", "*", "_", "[", "]", "<", ">", "`"):
        escaped = escaped.replace(character, "\\" + character)
    return escaped


def _graded_folders_in_words(graded_folders, was_configured: bool) -> str:
    """
    How to name this course's graded folders on the page itself.

    A course that has never been asked is described by what it actually does
    rather than by a list it does not have — saying "Tasks" there would be a
    guess, and the historical rule is a substring.
    """
    if not was_configured:
        # "mentions tasks" would be a near-miss: the rule is the substring
        # "task", so a folder called "Task 1" counts and a teacher reading
        # "tasks" would conclude it did not.
        return "any folder with \u201ctask\u201d in its name"
    # A folder kept by Undo is never on the website, so it counts nothing.
    published = how_i_teach.without_folders_kept_by_undo(graded_folders)
    names = [_escaped_for_markdown(str(name)) for name in published if name]
    if not names:
        return "no folder at present"
    if len(names) == 1:
        return f"**{names[0]}**"
    quoted = [f"**{name}**" for name in names]
    return ", ".join(quoted[:-1]) + " and " + quoted[-1]


def _is_graded_path(relative_path, graded_folders, was_configured: bool) -> bool:
    """
    Whether a page — given RELATIVE to the content root — is work that counts
    for marks.

    Configured: one of its FOLDER segments equals a pooled name, case
    insensitively, at any depth, so `Tasks/Unit 1/Quiz.md` counts.
    Not configured: the historical rule, any folder segment CONTAINING "task".

    Folder segments only, never the file name — a page is not assessed work
    because of what it is called.
    """
    segments = [piece for piece in re.split(r"[\\/]", str(relative_path)) if piece]
    folders = segments[:-1]
    if not was_configured:
        for segment in folders:
            if "task" in segment.lower():
                return True
        return False
    wanted = {str(name).lower() for name in (graded_folders or []) if name}
    for segment in folders:
        if segment.lower() in wanted:
            return True
    return False


def _is_class_page_path(relative_path, class_folders) -> bool:
    """
    Whether a page — given by its path RELATIVE to the content root — is one of
    the section's class pages.

    Not an `index.md`, and one of its FOLDER segments equals any of
    `class_folders`, case-insensitively. Either path separator is understood,
    because the same relative path arrives spelled either way depending on the
    platform that produced it.

    **Relative, never absolute.** This walked `page.parts` of an ABSOLUTE path
    — `content_root.rglob` yields absolute paths — so a teacher whose working
    folder was `~/Documents/All Classes` made every page in every course a
    class page. Where a teacher keeps their files is not a fact about their
    lessons.

    The file name is excluded as defence in depth rather than to fix an
    observed bug: under segment EQUALITY a file name cannot collide with a
    folder name, but a future change to prefix or substring matching must not
    silently start counting a page because of what it is CALLED.

    Pinned by contracts/class-planning.json -> classFolder.isClassPage.
    """
    if isinstance(class_folders, str):
        class_folders = [class_folders]
    text = str(relative_path)
    segments = [piece for piece in re.split(r"[\\/]", text) if piece]
    if not segments:
        return False
    if segments[-1].lower() == "index.md":
        return False
    wanted = {str(name).lower() for name in class_folders}
    for segment in segments[:-1]:
        if segment.lower() in wanted:
            return True
    return False


def resolve_include_curriculum_coverage(config: dict, section_number: int) -> bool:
    """
    Whether this SECTION wants the Curriculum Coverage map.

    `include_curriculum_coverage` is a per-section map of booleans
    (contracts/file-formats.json), and Windows writes it that way —
    `NewCourseDialog.cs` calls `PerSection(...)`, which produces an object. A
    plain `bool(config.get(...))` therefore reads EVERY Windows-made course as
    "coverage on", including one where the teacher said no, because a non-empty
    dict is truthy; and `{"sections": {}}` gets it wrong the other way.

    Follows resolve_show_section_marker's shape, which has been reading this
    kind of key correctly for a long time.
    """
    return _resolve_section_switch(config, "include_curriculum_coverage", section_number)


def resolve_include_my_progress(config: dict, section_number: int) -> bool:
    """
    Whether this SECTION gets the My Progress page (#545):
    `include_my_progress`, read EXACTLY as `include_curriculum_coverage` is
    (#545 plan review F4, the director's ruling) - a boolean, or a
    per-section map (`{"sections": {"section2": false}}`, `{"section2":
    false}`, `{"default": false}`), the section's own entry first. Absent, or
    a map that says nothing about this section, is ON. Both apps' switch
    (#595) can then write it the way Windows already writes its sibling.
    """
    return _resolve_section_switch(config, "include_my_progress", section_number)


def _resolve_section_switch(config: dict, key: str, section_number: int) -> bool:
    """A course setting that is on unless it says otherwise, for one section."""
    value = config.get(key, True)
    if isinstance(value, dict):
        sec_key = f"section{section_number}"
        sections = value.get("sections")
        if isinstance(sections, dict) and sec_key in sections:
            return bool(sections[sec_key])
        if sec_key in value:
            return bool(value[sec_key])
        if "default" in value:
            return bool(value["default"])
        # A map that says nothing about this section: the feature is on by
        # default, the same answer a course with no key at all gets.
        return True
    return bool(value)


def _pages_the_course_teaches(content_root: Path, class_folders: list) -> set | None:
    """
    The pages a student actually reaches by following the schedule.

    A curriculum connection only counts when the page carrying it is
    taught: linked from a class page, or from a page a class page links
    to. That second hop is not a loophole — it is how courses are built.
    A class page's agenda links to the task; the task links to the
    reference page that carries the expectation, and the expectation was
    genuinely met by doing the task.

    Returns None when the course has no class pages at all, in which case
    the caller counts every published page — a map that hid everything
    would be worse than one that is slightly generous.
    """
    class_pages = {}
    for page in content_root.rglob("*.md"):
        if _is_class_page_path(page.relative_to(content_root), class_folders):
            class_pages[page.stem] = page
    if not class_pages:
        return None

    by_stem = {page.stem: page for page in content_root.rglob("*.md")}

    def links_from(page: Path) -> set:
        try:
            text = page.read_text(encoding="utf-8")
        except Exception:
            return set()
        # Nothing inside code is a link (#313, readingALink.whatIsCode).
        return {match.group(1).strip().rstrip("\\").split("/")[-1]
                for match in markdown_code.matches_outside_code(BLOCK_LINK, text)}

    first_hop = set()
    for page in class_pages.values():
        first_hop |= links_from(page)
    second_hop = set()
    for stem in first_hop:
        if stem in by_stem:
            second_hop |= links_from(by_stem[stem])
    return set(class_pages) | first_hop | second_hop


def _curriculum_blocks_outside_code(text: str, code: list) -> list:
    """
    The (start, end) of what each `%%curriculum-start%%` ... `%%curriculum-end%%`
    block holds, for the blocks whose markers are both outside code (#313). A
    marker shown inside a fence is an example of the syntax: it neither opens
    a block nor closes one, so a fenced example cannot swallow the real block
    after it.
    """
    start_marker = "%%curriculum-start%%"
    end_marker = "%%curriculum-end%%"
    blocks = []
    position = 0
    while True:
        start = text.find(start_marker, position)
        if start < 0:
            return blocks
        position = start + len(start_marker)
        if markdown_code.is_in_code(code, start):
            continue
        end = text.find(end_marker, position)
        while end >= 0 and markdown_code.is_in_code(code, end):
            end = text.find(end_marker, end + len(end_marker))
        if end < 0:
            return blocks
        blocks.append((position, end))
        position = end + len(end_marker)


# "Not passed" for `taught`, whose own None means "the course has no class
# pages, count every published page".
_NOT_GIVEN = object()


def _coverage_counts(content_root: Path, curriculum_dirs, specific: dict,
                     class_folders: list, graded_folders: list,
                     graded_was_configured: bool, taught=_NOT_GIVEN,
                     every_page: bool = False, leave_out=()):
    """
    How many pages address each expectation, and which of those are assessed.

    Coverage is counted from TRANSCLUSIONS — `![[A1.1]]` — because that is
    the form a curriculum connection takes: the expectation's own wording
    quoted on the page that addresses it. A piped inline mention
    (`[[A1.1|safe practice]]`) is prose referring to an expectation, not a
    claim to have covered it, and does not count.

    The `%%curriculum-start%%` markers that wrap those transclusions in a
    PAYLOAD are removed when the course is installed, so they cannot be
    what the map keys on — but where a teacher's own vault still has them,
    links inside them count too.

    Only PUBLISHED pages count. A page marked `publish: false` is not on
    the site a student can read, so it cannot have addressed anything yet —
    and a teacher who writes next week's lesson early should not see the map
    turn green before the class has happened. By the time this runs, the
    per-section keys have already been resolved (see `process_frontmatter`),
    so a page held back from one section is uncounted in that section's map
    and counted in the other's, which is the honest answer for each.

    A page counts once per expectation however many times it names it.

    A page in ANY mapped curriculum folder never counts (#128): with two maps,
    a College Board page that cross-references `![[A1.1]]` is curriculum
    material, not a lesson that addressed Ontario's A1.1. `curriculum_dirs` is
    that list (one folder is accepted too). A link finds its expectation in
    any letter case, as Obsidian and Quartz resolve it.

    And the page must be one the course actually TEACHES — reachable from
    a class page, directly or through one page a class page links to. A
    concept page written in August and never put in a class has not
    addressed anything yet, and the map should say so.

    `every_page` (#793) answers the other question, the one the map Plantoir
    shows for a section asks: what would this map say if every page in it
    were published? It drops the published test above and NOTHING else, so
    the taught rule, the curriculum folders, the maps themselves, code and
    comments and the graded-folder rule are the site's own. One function,
    two answers, so the two maps cannot drift; the site's call passes neither
    new argument and its page is byte for byte what it was (the goldens in
    test_coverage_maps.py). `leave_out` is the build's copies, RESOLVED, that
    must not count whatever they say: the map for the app passes the pages whose
    settings could not be read (#246), which the build cannot place in a
    section (shared-rules.json -> coverageTab.whatCounts).
    """
    if isinstance(curriculum_dirs, Path):
        curriculum_dirs = [curriculum_dirs]
    covered_by = {code: set() for code in specific}
    assessed_by = {code: set() for code in specific}
    code_by_lower = {code.lower(): code for code in specific}
    if taught is _NOT_GIVEN:
        taught = _pages_the_course_teaches(content_root, class_folders)
    for page in sorted(content_root.rglob("*.md")):
        if taught is not None and page.stem not in taught:
            continue
        if any(page.parent == folder or folder in page.parents for folder in curriculum_dirs):
            continue
        if _is_coverage_page_name(page.name):
            continue
        if leave_out and page.resolve() in leave_out:
            continue
        try:
            text = page.read_text(encoding="utf-8")
        except Exception:
            continue
        if not every_page and _is_draft(text):
            continue
        relative = page.relative_to(content_root)
        # A page in a Tasks folder is assessed work — that is what makes an
        # overall expectation "evaluated" rather than merely "addressed".
        is_assessed = _is_graded_path(relative, graded_folders, graded_was_configured)

        # Nothing inside code counts (#313, readingALink.whatIsCode): a
        # fenced example of `![[A1.1]]`, or of a whole curriculum block, on a
        # page that teaches how to write one is not a claim to have covered
        # anything. A block counts only where its opening marker is outside
        # code, and a link inside it only where the link is.
        # Two masks, deliberately (#331): the MARKERS are asked about code
        # only, because a marker is itself a `%%` comment and would otherwise
        # hide every block; the LINKS are asked about code and comments, so
        # `%% ![[A1.1]] %%` claims nothing, as Quartz draws nothing for it.
        code = markdown_code.code_ranges(text)
        not_a_link = markdown_code.not_a_link_ranges(text)
        targets = set()
        for link in markdown_code.matches_outside_code(TRANSCLUSION, text, not_a_link):
            targets.add(link.group(1).strip().rstrip("\\").split("/")[-1])
        for block_start, block_end in _curriculum_blocks_outside_code(text, code):
            inside = text[block_start:block_end]
            for link in markdown_code.matches_outside_code(BLOCK_LINK, inside, not_a_link, block_start):
                targets.add(link.group(1).strip().rstrip("\\").split("/")[-1])

        for target in targets:
            expectation = code_by_lower.get(target.lower())
            if expectation is not None:
                covered_by[expectation].add(relative.as_posix())
                if is_assessed:
                    assessed_by[expectation].add(relative.as_posix())
    return covered_by, assessed_by


# How a count reads in words — the legend's labels, and the wording a
# screen reader hears on a cell. Four or more is where the scale stops.
COVERAGE_WORDS = {
    0: "not yet addressed",
    1: "addressed once",
    2: "addressed twice",
    3: "addressed three times",
    4: "addressed four or more times",
}


def _coverage_cell(code: str, page: Path, content_root: Path, count: int, assessed: bool,
                   href_for=None, labels=None) -> str:
    """One cell: the expectation's code, coloured by how often it is addressed.

    The count is NOT printed. Fifty-odd cells each carrying a digit turns
    the map into a table of numbers, which is the one thing it is not for —
    the reading is the colour, and the exact count is a hover away. It
    still reaches a screen reader through the label, where it costs
    nothing.

    The site passes neither `href_for` nor `labels`, and gets exactly the
    cell it always had. The map for the app (#793) passes both: `href_for`
    names its link (None draws the cell as a plain span, for a code whose
    page the build cannot name), and `labels` asks for a `title=` carrying
    the same words as the label, since that map has no hover preview, and
    for everything written into the cell to be escaped.
    """
    level = min(count, 4)
    href = (href_for(code, page) if href_for is not None
            else _quartz_page_slug(page.relative_to(content_root)))
    marker = ' data-assessed="true"' if assessed else ""
    label = f"{code}, {COVERAGE_WORDS[level]}"
    if assessed:
        label += ", included in assessed work"
    if labels is None:
        return (f'<a class="internal coverage-cell coverage-{level}" href="{href}"{marker} '
                f'aria-label="{label}">'
                f'<span class="coverage-code">{code}</span></a>')
    label = html.escape(label, quote=True)
    shown = html.escape(code, quote=True)
    if href is None:
        return (f'<span class="coverage-cell coverage-{level}"{marker} role="img" '
                f'aria-label="{label}" title="{label}">'
                f'<span class="coverage-code">{shown}</span></span>')
    return (f'<a class="internal coverage-cell coverage-{level}" '
            f'href="{html.escape(href, quote=True)}"{marker} '
            f'aria-label="{label}" title="{label}">'
            f'<span class="coverage-code">{shown}</span></a>')


def build_curriculum_coverage(content_root: Path, course_code: str,
                             include_notes: bool = True,
                             class_folders: list = None,
                             graded_folders: list = None,
                             curriculum_folder_name: str = None,
                             graded_was_configured: bool = False,
                             first_class_stamp: str | None = None,
                             configured_folders: list = None,
                             taught=_NOT_GIVEN,
                             printer=print) -> list:
    """
    Write one coverage map per curriculum folder (#128). Returns what was
    written — [{"title", "folder", "expectations"}], primary first — which is
    empty (and so false) when nothing was.

    `configured_folders` is `configured_curriculum_folders(config)`;
    `curriculum_folder_name`, the one name this took before #128, is still
    accepted and means the same as a list of one.

    `include_notes` controls the two explanatory sections at the foot of
    each page — "What counts" and "Reading it honestly". They exist for a
    teacher meeting the map for the first time; a department that has
    already had that conversation can switch them off and keep the map,
    the legend, and the standings table. One switch covers every map.
    """
    if configured_folders is None:
        configured_folders = [curriculum_folder_name] if curriculum_folder_name else []
    plan = plan_coverage_maps(content_root, configured_folders)
    if not plan:
        return []

    if not class_folders:
        # Not a defaultable argument. An empty list matches no page, so
        # `_pages_the_course_teaches` returns None and the caller counts EVERY
        # published page — the "wrong map that reports success" this work
        # exists to close, reintroduced by a forgotten argument. The previous
        # hardcoded "All Classes" default was wrong-but-harmless for the 38
        # shipped payloads; this would be silently wrong for all of them.
        raise ValueError(
            "build_curriculum_coverage needs the course's class folders — "
            "pass class_folder_names(config). There is no safe default: the "
            "name is the teacher's to choose."
        )
    set_coverage_titles([title for _, title in plan])
    if taught is _NOT_GIVEN:
        taught = _pages_the_course_teaches(content_root, class_folders)
    mapped_dirs = [folder for folder, _ in plan]
    several = len(plan) > 1
    written = []
    for curriculum_dir, title in plan:
        specific, overall = _collect_expectations(curriculum_dir, printer=printer)
        if not specific:
            continue
        covered_by, assessed_by = _coverage_counts(content_root, mapped_dirs, specific,
                                                   class_folders, graded_folders or [],
                                                   graded_was_configured, taught=taught)
        body, counts = _coverage_page(content_root, course_code, title, curriculum_dir.name,
                                      specific, overall, covered_by, assessed_by,
                                      include_notes=include_notes,
                                      graded_folders=graded_folders,
                                      graded_was_configured=graded_was_configured,
                                      first_class_stamp=first_class_stamp,
                                      names_the_folder=several or title != COVERAGE_PAGE_TITLE)
        (content_root / f"{title}.md").write_text(body, encoding="utf-8")
        # The folder is named only where it tells two maps apart; a course with
        # its one `Curriculum Coverage` map reads exactly as it always did.
        named = several or title != COVERAGE_PAGE_TITLE
        where = f" ({curriculum_dir.name})" if named else ""
        printer(f"🗺️  {title}{where}: {counts['total']} expectations, "
                f"{counts['uncovered']} not yet addressed, "
                f"{counts['unevaluated']} overall expectation(s) without assessed work.")
        written.append({"title": title, "folder": curriculum_dir.name,
                        "expectations": counts["total"]})
    return written


def _coverage_columns(content_root: Path, specific: dict, overall: dict,
                      covered_by: dict, assessed_by: dict, href_for=None, labels=None):
    """The strand columns of one map, and whether it has chips.

    Shared by the site's map and the map for the app (#793). The site passes
    neither `href_for` nor `labels`. `labels`, from
    shared-rules.json -> coverageTab.pageWords, gives each chip words of its
    own (on the site a chip is a colour and a code, and nothing else says
    which colour it is) and escapes what is written into it."""
    strands = {}
    for code in specific:
        strands.setdefault(strand_of(code), []).append(code)
    for strand in strands:
        strands[strand].sort(key=code_sort_key)

    columns = []
    has_chips = False
    for strand in sorted(strands, key=_strand_sort_key):
        cells = []
        # The overall expectations of this strand, and whether an assessed
        # page addresses each one — through its own specifics or directly.
        chips = []
        overall_codes = {overall_of(code) for code in strands[strand]} - {None}
        for overall_code in sorted(overall_codes, key=lambda code: int(code[1:])):
            evaluated = any(assessed_by.get(code) for code in strands[strand]
                            if overall_of(code) == overall_code)
            page = overall.get(overall_code)
            state = "yes" if evaluated else "no"
            if labels is not None:
                chips.append(_coverage_chip_for_the_app(
                    overall_code, state, page, href_for, labels))
            elif page:
                href = (href_for(overall_code, page) if href_for is not None
                        else _quartz_page_slug(page.relative_to(content_root)))
                chips.append(f'<a class="internal coverage-chip coverage-chip-{state}" '
                             f'href="{href}">{overall_code}</a>')
            else:
                chips.append(f'<span class="coverage-chip coverage-chip-{state}">{overall_code}</span>')
        for code in strands[strand]:
            count = len(covered_by[code])
            cells.append(_coverage_cell(code, specific[code], content_root, count,
                                        bool(assessed_by[code]), href_for=href_for,
                                        labels=labels))
        chips_html = f'<div class="coverage-chips">{"".join(chips)}</div>' if chips else ""
        has_chips = has_chips or bool(chips)
        letter = strand if labels is None else html.escape(strand, quote=True)
        columns.append(
            '<div class="coverage-strand">'
            f'<div class="coverage-letter">{letter}</div>'
            f'{chips_html}'
            f'{"".join(cells)}'
            "</div>")

    return columns, has_chips


def _coverage_chip_for_the_app(overall_code: str, state: str, page, href_for, labels: dict) -> str:
    """One overall expectation's chip on the map for the app (#793): its
    state in words as well as in colour, and a link only where `href_for`
    names one."""
    words_key = "chipAssessed" if state == "yes" else "chipNotAssessed"
    label = html.escape(labels[words_key].replace("{code}", overall_code), quote=True)
    shown = html.escape(overall_code, quote=True)
    href = href_for(overall_code, page) if (page and href_for is not None) else None
    if href is None:
        return (f'<span class="coverage-chip coverage-chip-{state}" role="img" '
                f'aria-label="{label}" title="{label}">{shown}</span>')
    return (f'<a class="internal coverage-chip coverage-chip-{state}" '
            f'href="{html.escape(href, quote=True)}" aria-label="{label}" '
            f'title="{label}">{shown}</a>')


def _coverage_standing_counts(specific: dict, overall: dict, covered_by: dict,
                              assessed_by: dict) -> dict:
    """The numbers in a map's standings: how many specific expectations,
    how many no page addresses, how many exactly one does, and which overall
    expectations have no assessed work. Both maps' tables come from here."""
    total = len(specific)
    uncovered = [code for code in specific if not covered_by[code]]
    once = [code for code in specific if len(covered_by[code]) == 1]
    unevaluated = []
    for overall_code in sorted(overall, key=lambda code: (code[0], int(code[1:]))):
        related = [code for code in specific if overall_of(code) == overall_code]
        if related and not any(assessed_by[code] for code in related):
            unevaluated.append(overall_code)
    return {"total": total, "uncovered": uncovered, "once": once, "unevaluated": unevaluated}


# The words under the map, the same on the site and in the map for the app.
COVERAGE_ASSESSED_LEGEND = "Included in assessed work — the cell carries a ring"

# The names of the standings' rows, the same on the site and in the map for
# the app, in the order both tables show them.
COVERAGE_STANDING_ROWS = {
    "total": "Specific expectations",
    "uncovered": "Not yet addressed",
    "once": "Addressed by exactly one page",
    "unevaluated": "Overall expectations with no assessed work",
}


def _coverage_panel_html(columns: list) -> str:
    """The panel both maps draw: the strand columns, the rule and the legend.
    The site's page carries it between blank lines, so a change here is a
    change to the site's page, which the goldens see."""
    return f"""<div class="coverage-panel">
<div class="coverage-map">{"".join(columns)}</div>
<hr class="coverage-rule">
<div class="coverage-legend">
<div class="coverage-legend-row"><span class="coverage-key coverage-0"></span><span class="coverage-legend-label">{COVERAGE_WORDS[0].capitalize()}</span></div>
<div class="coverage-legend-row"><span class="coverage-key coverage-1"></span><span class="coverage-legend-label">{COVERAGE_WORDS[1].capitalize()}</span></div>
<div class="coverage-legend-row"><span class="coverage-key coverage-2"></span><span class="coverage-legend-label">{COVERAGE_WORDS[2].capitalize()}</span></div>
<div class="coverage-legend-row"><span class="coverage-key coverage-3"></span><span class="coverage-legend-label">{COVERAGE_WORDS[3].capitalize()}</span></div>
<div class="coverage-legend-row"><span class="coverage-key coverage-4"></span><span class="coverage-legend-label">{COVERAGE_WORDS[4].capitalize()}</span></div>
<div class="coverage-legend-row"><span class="coverage-key coverage-2" data-assessed="true"></span><span class="coverage-legend-label">{COVERAGE_ASSESSED_LEGEND}</span></div>
</div>
</div>"""


def _coverage_page(content_root: Path, course_code: str, title: str, folder: str,
                   specific: dict, overall: dict, covered_by: dict, assessed_by: dict,
                   include_notes: bool, graded_folders, graded_was_configured: bool,
                   first_class_stamp, names_the_folder: bool):
    """
    One map page's text, and its counts.

    A course with ONE map named `Curriculum Coverage` gets exactly the page it
    always had — byte for byte, pinned by `test_coverage_maps.py`'s goldens.
    Otherwise the intro names the folder, so two maps side by side say which
    is which. A map with no overall expectations (the College Board's skills
    have none to be evaluated) leaves out everything about the chips: the
    sentence under the legend, the standings row, and the chips' part of the
    notes — a page that explains chips it does not show reads as broken.
    """
    columns, has_chips = _coverage_columns(content_root, specific, overall,
                                           covered_by, assessed_by)
    standing = _coverage_standing_counts(specific, overall, covered_by, assessed_by)
    total = standing["total"]
    uncovered = standing["uncovered"]
    once = standing["once"]
    unevaluated = standing["unevaluated"]

    # The explanatory sections, which the teacher can switch off.
    # The page must describe THIS course's rule. It used to say "the Tasks
    # folder" whatever the teacher had chosen, so a course graded on "Tests"
    # got a page whose own explanation was wrong — and a teacher reading it
    # would reasonably conclude the map was broken.
    notes = COVERAGE_NOTES.replace(
        "{graded_folders}", _graded_folders_in_words(graded_folders, graded_was_configured)
    ) if include_notes else ""
    if notes and not has_chips:
        notes = notes.replace(COVERAGE_NOTES_CHIPS, COVERAGE_NOTES_NO_CHIPS)
    created_line = f"created: {first_class_stamp}\n" if first_class_stamp else ""
    # Quoted only when it is not the one title every course has always had,
    # so a single-map page is byte for byte what it was; a folder's name can
    # carry a colon, which unquoted YAML would misread.
    title_line = title if title == COVERAGE_PAGE_TITLE else json.dumps(title, ensure_ascii=False)
    if names_the_folder:
        intro = f"Every expectation in {folder} for {course_code}, coloured by how many pages address it."
    else:
        intro = f"Every expectation in {course_code}, coloured by how many pages address it."
    chip_sentence = ("""Hover any cell to preview the expectation. The row of small chips under
each strand letter is that strand's overall expectations: green when
assessed work addresses them, red when nothing marked does.""" if has_chips
                     else "Hover any cell to preview the expectation.")
    unevaluated_row = (f"| {COVERAGE_STANDING_ROWS['unevaluated']} | {len(unevaluated)} |\n"
                       if has_chips else "")

    body = f"""---
title: {title_line}
publish: true
{created_line}enableToc: true
---
{intro}
The map is built from this site's own links each time the site is built, so
it cannot drift from the course.

{_coverage_panel_html(columns)}

{chip_sentence}

## Where this course stands

| | |
| --- | --- |
| {COVERAGE_STANDING_ROWS['total']} | {total} |
| {COVERAGE_STANDING_ROWS['uncovered']} | {len(uncovered)} |
| {COVERAGE_STANDING_ROWS['once']} | {len(once)} |
{unevaluated_row}
{notes}"""
    return body, {"total": total, "uncovered": len(uncovered), "unevaluated": len(unevaluated)}


def announce_coverage_maps(maps: list, course: str, section_number: int, printer=print) -> None:
    """
    One machine-readable line naming the maps this build wrote, for the app's
    activity trail (`contracts/shared-rules.json` -> `coverageMapsBuilt`) —
    printed on every build that wants a map, INCLUDING when there are none,
    because "my College Board map is missing" is the question the line exists
    to answer. Titles, folder names and counts only: course structure, never
    anything written on a page. The plain sentences are the 🗺️ lines above it.
    """
    try:
        prefix = contracts.section("shared-rules", "coverageMapsBuilt", "marker", "prefix")
    except Exception:
        return
    named = [{"title": item["title"], "folder": item["folder"],
              "expectations": item["expectations"]} for item in maps]
    # At most machineLineLength.maxCharacters (#666), as PLANTOIR_DATED: is.
    printer(machine_line.listed(prefix, {"course": course, "section": section_number}, "maps", named))


# === The map Plantoir shows on a section's Coverage tab (#793) ==============
#
# Every build of a section also writes, BESIDE its built website, that
# section's curriculum coverage map as it would be if every existing page were
# published: one stand-alone page in the section's own colours, and a small
# record the app reads without parsing HTML. contracts/shared-rules.json ->
# coverageTab says what counts and what the page says; contracts/
# file-formats.json -> coverageTabMap says what is written where and in what
# order. documentation/05-build-pipeline.md -> "The Coverage tab's map (#793)"
# says why, and what was rejected.
#
# SEAM (#768, for 793b and the merge). A deploy that REUSES the last build
# (#768) runs no Python, so this map is left exactly as the last build that
# ran wrote it, carrying that build's own start (`startedNs`). That is the
# true answer: the build was reused because nothing in the course changed
# since it started. Nothing here re-dates an old map, and nothing in #768
# needs to call into this code. What 793b must connect is the READER: the
# tab's "pages have changed since" line compares the record's `startedNs`
# with #768's change walk (BuildFreshness's, factored as the plan review's
# M1 `changedSince(reference:course:now:)`, clock rule included), never with
# `public/index.html` or `.build-started`, which describe the site rather
# than the map.

COVERAGE_TAB_FOLDER = ".coverage-tab"
COVERAGE_TAB_RECORD = "about.json"
COVERAGE_TAB_RECORD_VERSION = 1
COVERAGE_TAB_LINK_SCHEME = "plantoir-coverage"
# The scheme a section gets when it has chosen none, or chosen one that is
# not in support/colour_schemes.json: the colours its site wears then.
COVERAGE_TAB_DEFAULT_SCHEME = "quartz-standard"
# The nine colours a scheme carries, in the order Quartz writes them.
COVERAGE_TAB_COLOUR_KEYS = ["light", "lightgray", "gray", "darkgray", "dark",
                            "secondary", "tertiary", "highlight", "textHighlight"]


def coverage_tab_folder(host_output_dir: Path) -> Path:
    """Where the map for the app is written: beside `public/`, never in it."""
    return Path(host_output_dir) / COVERAGE_TAB_FOLDER


def coverage_tab_page_words() -> dict:
    """shared-rules.json -> coverageTab.pageWords. Raises when the contract
    cannot be read; the caller turns that into its one warning line."""
    return contracts.section("shared-rules", "coverageTab", "pageWords")


def coverage_tab_link(build_id: str, map_index: int, code: str) -> str:
    """`plantoir-coverage:open/<buildId>/<map>/<code>` (coverageTab.link)."""
    return (f"{COVERAGE_TAB_LINK_SCHEME}:open/"
            f"{urllib.parse.quote(str(build_id), safe='')}/{int(map_index)}/"
            f"{urllib.parse.quote(str(code), safe='')}")


def coverage_as_if_published(content_root: Path, course_dir: Path, coverage_plan: list,
                             class_folders: list, graded_folders: list,
                             graded_was_configured: bool, taught,
                             unreadable_copies) -> dict:
    """
    Every map of the section as it would be if every page were published.

    `coverage_plan` is the build's own `plan_coverage_maps` answer, so this
    map covers exactly the folders the site's would. `unreadable_copies` are
    the build's copies of pages whose settings could not be read (#246),
    which are left out (coverageTab.unreadablePages). Returns {"maps": [...],
    "hiddenCounted": n}: each map carries its title, folder, whether the
    intro names the folder, the expectations, the counts and, for each code
    whose page the build can name, that page as a path below the course
    folder. `hiddenCounted` is the number of different pages, across every
    map, that address something and that students cannot see yet.
    """
    leave_out = set()
    for copy in unreadable_copies:
        leave_out.add(Path(copy).resolve())
    mapped_dirs = []
    for folder, _ in coverage_plan:
        mapped_dirs.append(folder)
    several = len(coverage_plan) > 1
    maps = []
    counted_pages = set()
    for curriculum_dir, title in coverage_plan:
        # Silent: the site's map already said which page a repeated code
        # uses (the plan review's L3), and saying it twice reads as two faults.
        specific, overall = _collect_expectations(curriculum_dir, printer=lambda line: None)
        if not specific:
            continue
        covered_by, assessed_by = _coverage_counts(content_root, mapped_dirs, specific,
                                                   class_folders, graded_folders or [],
                                                   graded_was_configured, taught=taught,
                                                   every_page=True, leave_out=leave_out)
        for code in covered_by:
            for place in covered_by[code]:
                counted_pages.add(place)
        pages = {}
        for code in specific:
            source = _vault_relative_source(specific[code], course_dir)
            if source is not None:
                pages[code] = source
        for code in overall:
            source = _vault_relative_source(overall[code], course_dir)
            if source is not None:
                pages[code] = source
        maps.append({
            "title": title,
            "folder": curriculum_dir.name,
            "namesTheFolder": several or title != COVERAGE_PAGE_TITLE,
            "specific": specific,
            "overall": overall,
            "covered_by": covered_by,
            "assessed_by": assessed_by,
            "standing": _coverage_standing_counts(specific, overall, covered_by, assessed_by),
            "pages": pages,
        })
    # Hidden: held back by its settings, or in a place Quartz never publishes
    # (a top-level templates/ or private/ folder, or a dot-named part of the
    # path: geogebra.is_published, geogebraFences.files.notPublished), which
    # the count itself does not ask about (the implementation review's L5).
    hidden = 0
    for place in sorted(counted_pages):
        if not geogebra.is_published(place):
            hidden += 1
            continue
        try:
            text = (content_root / place).read_text(encoding="utf-8")
        except Exception:
            continue
        if _is_draft(text):
            hidden += 1
    return {"maps": maps, "hiddenCounted": hidden}


def _coverage_tab_count_lines(words: dict, hidden: int, unreadable: int) -> list:
    """coverageTab.countLines: the hidden-pages line always, the
    unreadable-pages line only when a page was left out."""
    lines = []
    if hidden == 0:
        lines.append(words["hiddenNone"])
    elif hidden == 1:
        lines.append(words["hiddenOne"])
    else:
        lines.append(words["hiddenMany"].replace("{n}", str(hidden)))
    if unreadable == 1:
        lines.append(words["unreadableOne"])
    elif unreadable > 1:
        lines.append(words["unreadableMany"].replace("{n}", str(unreadable)))
    return lines


def coverage_tab_scheme_colours(config: dict, section_number: int, schemes=None) -> dict:
    """The section's own colour scheme's {lightMode, darkMode} (Russell's
    ruling, 2026-11-12), or quartz-standard's when it has none or an unknown
    one. `schemes` is support/colour_schemes.json's list, read when not given."""
    if schemes is None:
        schemes = load_colour_schemes()
    chosen = None
    colour_map = config.get("color_schemes") or {}
    if isinstance(colour_map, dict):
        chosen = colour_map.get(f"section{section_number}")
    for scheme_id in (chosen, COVERAGE_TAB_DEFAULT_SCHEME):
        if not scheme_id:
            continue
        scheme = find_scheme_by_id(schemes, scheme_id)
        if scheme and isinstance(scheme.get("colors"), dict):
            colours = scheme["colors"]
            if isinstance(colours.get("lightMode"), dict) and isinstance(colours.get("darkMode"), dict):
                return colours
    return {"lightMode": {}, "darkMode": {}}


def _coverage_tab_colour_rules(palette: dict) -> str:
    """One `--name: value;` per colour the scheme carries. A value is used
    only when it is plainly a colour, so nothing in a scheme file can close
    the rule early."""
    rules = []
    for key in COVERAGE_TAB_COLOUR_KEYS:
        value = palette.get(key)
        if isinstance(value, str) and re.fullmatch(r"[#(),.%\w\s-]+", value):
            rules.append(f"  --{key}: {value};")
    return "\n".join(rules)


# The page's own few rules around the site's coverage stylesheet: the body in
# the scheme's colours, a system font (nothing may load from the network),
# the headings, the count lines and the standings table.
COVERAGE_TAB_SHELL_CSS = """* { box-sizing: border-box; }
body {
  margin: 0;
  padding: 1.5rem 1.75rem 2.5rem;
  background: var(--light);
  color: var(--darkgray);
  font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", system-ui, sans-serif;
  font-size: 15px;
  line-height: 1.5;
}
main { max-width: 60rem; }
h1, h2 { color: var(--dark); line-height: 1.25; overflow-wrap: anywhere; }
h1 { font-size: 1.45rem; margin: 0 0 0.2rem; }
h2 { font-size: 1.2rem; margin: 2rem 0 0.4rem; }
.coverage-tab-subheading { margin: 0 0 1rem; color: var(--darkgray); overflow-wrap: anywhere; }
p { overflow-wrap: anywhere; }
.coverage-tab-count { margin: 0.25rem 0; }
.coverage-tab-hint { margin: 0.6rem 0 1rem; }
.coverage-standings { border-collapse: collapse; margin: 0.6rem 0 0; }
.coverage-standings caption { text-align: left; font-weight: 700; color: var(--dark); padding-bottom: 0.4rem; }
.coverage-standings th, .coverage-standings td { border: 1px solid var(--gray); padding: 0.3rem 0.7rem; }
.coverage-standings th { text-align: left; font-weight: 400; }
.coverage-standings td { text-align: right; font-variant-numeric: tabular-nums; }
.coverage-tab-foot { margin-top: 2rem; max-width: 42rem; }
.coverage-code { color: inherit; }
"""

COVERAGE_TAB_CSP = "default-src 'none'; style-src 'unsafe-inline'"


def coverage_tab_page(maps: list, course_display: str, section_number, build_id: str,
                      colours: dict, words: dict, hidden: int, unreadable: int,
                      site_map_on: bool) -> str:
    """
    The whole HTML document for the app's Coverage tab: `maps` is
    `coverage_as_if_published`'s list, `colours` the section's scheme
    (`coverage_tab_scheme_colours`), `words` coverageTab.pageWords.

    No script, no event attribute, nothing from outside: the CSP meta says
    so a fourth time after the app's own guards (793b), and the only links
    are `plantoir-coverage:` ones. Everything that came from the course is
    escaped (coverageTab.escaping).
    """
    def escaped(text) -> str:
        return html.escape(str(text), quote=True)

    def isolated(text) -> str:
        # <bdi>: a right-to-left mark in a course code or a folder's name
        # reorders only its own text, not the sentence around it (the
        # implementation review's L8).
        return f"<bdi>{escaped(text)}</bdi>"

    def filled(template: str, values: dict) -> str:
        # The sentence escaped, each {name} replaced by its value, isolated.
        pieces = re.split(r"(\{[a-z]+\})", template)
        out = []
        for piece in pieces:
            if piece[1:-1] in values and piece.startswith("{") and piece.endswith("}"):
                out.append(isolated(values[piece[1:-1]]))
            else:
                out.append(escaped(piece))
        return "".join(out)

    course = escaped(course_display)
    heading = escaped(words["heading"])
    subheading = filled(words["subheading"], {"course": course_display,
                                              "section": section_number})
    count_lines = []
    for line in _coverage_tab_count_lines(words, hidden, unreadable):
        count_lines.append(f'<p class="coverage-tab-count">{escaped(line)}</p>')

    sections = []
    for index, one_map in enumerate(maps):
        pages = one_map["pages"]

        def href_for(code, page, index=index, pages=pages):
            if code not in pages:
                return None
            return coverage_tab_link(build_id, index, code)

        # No content folder: with href_for given, nothing asks for a site slug.
        columns, has_chips = _coverage_columns(None, one_map["specific"], one_map["overall"],
                                               one_map["covered_by"], one_map["assessed_by"],
                                               href_for=href_for, labels=words)
        if one_map["namesTheFolder"]:
            intro = filled(words["introNamingTheFolder"], {"folder": one_map["folder"],
                                                           "course": course_display})
        else:
            intro = filled(words["intro"], {"course": course_display})
        hint = (f'\n<p class="coverage-tab-hint">{escaped(words["chipsHint"])}</p>'
                if has_chips else "")
        standing = one_map["standing"]
        rows = [("total", standing["total"]), ("uncovered", len(standing["uncovered"])),
                ("once", len(standing["once"]))]
        if has_chips:
            rows.append(("unevaluated", len(standing["unevaluated"])))
        table_rows = []
        for key, number in rows:
            table_rows.append(f'<tr><th scope="row">{escaped(COVERAGE_STANDING_ROWS[key])}</th>'
                              f'<td>{number}</td></tr>')
        sections.append(
            f'<section aria-labelledby="coverage-map-{index}">\n'
            f'<h2 id="coverage-map-{index}">{isolated(one_map["title"])}</h2>\n'
            f'<p>{intro}</p>\n'
            f'{_coverage_panel_html(columns)}{hint}\n'
            f'<table class="coverage-standings">\n'
            f'<caption>{escaped(words["standingsCaption"])}</caption>\n'
            f'{chr(10).join(table_rows)}\n'
            f'</table>\n'
            f'</section>')

    foot = words["whatCountsHere"] if site_map_on else words["whatCountsHereSiteMapOff"]
    light = _coverage_tab_colour_rules(colours.get("lightMode") or {})
    dark = _coverage_tab_colour_rules(colours.get("darkMode") or {})
    newline = "\n"
    return f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="{COVERAGE_TAB_CSP}">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="color-scheme" content="light dark">
<title>{heading} · {course}</title>
<style>
:root {{
{light}
}}
@media (prefers-color-scheme: dark) {{
:root {{
{dark}
}}
}}
{COVERAGE_TAB_SHELL_CSS}{coverage_stylesheet()}</style>
</head>
<body>
<main>
<h1>{heading}</h1>
<p class="coverage-tab-subheading">{subheading}</p>
{newline.join(count_lines)}
{(newline + newline).join(sections)}
<p class="coverage-tab-foot">{escaped(foot)}</p>
</main>
</body>
</html>
"""


def _the_build_that_started_last(host_output_dir: Path) -> str | None:
    """The id in the section's `.build-id`, which every build writes as it
    STARTS (`_note_the_build_id`), so it names the build that started last;
    None when it cannot be read. Ids are compared for equality only, never
    ordered: they come from a clock, and a clock can be set back (the fix
    review's M1)."""
    try:
        text = (Path(host_output_dir) / BUILD_ID_FILE).read_text(encoding="utf-8").strip()
    except OSError:
        return None
    return text or None


def _read_coverage_tab_record(folder: Path) -> dict | None:
    """`about.json` as written, or None when it is missing or unreadable."""
    try:
        with open(folder / COVERAGE_TAB_RECORD, encoding="utf-8") as handle:
            record = json.load(handle)
    except (OSError, ValueError):
        return None
    return record if isinstance(record, dict) else None


def _tidy_the_coverage_tab_folder(folder: Path, build_id: str) -> None:
    """
    Run only by the build that owns `.build-id` (the last to start), after
    its record: removes, one by one by name, every other build's
    `map-<id>.html` and half-written temporary (`.map-<id>.html.<pid>.tmp`,
    `.about.json.<id>.tmp`), whatever its id, except the page `about.json`
    names as it stands now (the implementation review's L1 and L2, and the
    fix review's M1: no order by the clock).
    """
    record = _read_coverage_tab_record(folder)
    named = record.get("page") if record else None
    try:
        names = os.listdir(folder)
    except OSError:
        return
    for name in names:
        if name == named:
            continue
        other_id = None
        if name.startswith("map-") and name.endswith(".html"):
            other_id = name[len("map-"):-len(".html")]
        elif name.startswith(".map-") and name.endswith(".tmp"):
            other_id = name[len(".map-"):].split(".html", 1)[0]
        elif name.startswith(f".{COVERAGE_TAB_RECORD}.") and name.endswith(".tmp"):
            other_id = name[len(f".{COVERAGE_TAB_RECORD}."):-len(".tmp")]
        if other_id is None or other_id == str(build_id):
            continue
        try:
            os.remove(folder / name)
        except OSError:
            pass


def _write_text_by_rename(folder: Path, final_name: str, temporary_name: str, text: str) -> None:
    """`text` into a temporary beside the file, then a rename, so a reader
    never meets half a file; the temporary is removed if anything fails."""
    temporary = folder / temporary_name
    try:
        with open(temporary, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)
        os.replace(temporary, folder / final_name)
    except BaseException:
        try:
            os.remove(temporary)
        except OSError:
            pass
        raise


def coverage_tab_map_state(host_output_dir: Path, build_id: str | None) -> str:
    """
    What the section's `.coverage-tab` holds, measured against the build the
    caller knows of (shared-rules.json -> coverageTab.mapOfThisBuild):
    `none` when there is no usable map (no record, one that cannot be read,
    another version, no page named, or the named page not there),
    `thisBuild` when the record's buildId is `build_id`, and `anotherBuild`
    when it is any other build's: the map was made by a different build,
    with its own date, and nothing says whether that build is earlier or
    later (ids are compared for equality only). Asked with the section's
    `.build-id`, `anotherBuild` means the build that started last made no
    map: it failed, or it is still running.
    """
    folder = coverage_tab_folder(host_output_dir)
    record = _read_coverage_tab_record(folder)
    if record is None or record.get("version") != COVERAGE_TAB_RECORD_VERSION:
        return "none"
    page = record.get("page")
    if not isinstance(page, str) or not page or "/" in page or "\\" in page:
        return "none"
    if not (folder / page).is_file():
        return "none"
    if build_id is not None and record.get("buildId") == build_id:
        return "thisBuild"
    return "anotherBuild"


def _folders_that_counted_for_marks(content_root: Path, graded_folders, was_configured: bool) -> list:
    """The names of the folders, at any depth, that made a page in them count
    for marks (`_is_graded_path`), sorted."""
    counted = set()
    for page in content_root.rglob("*.md"):
        for folder in page.relative_to(content_root).parts[:-1]:
            if _is_graded_path(Path(folder) / page.name, graded_folders, was_configured):
                counted.add(folder)
    return sorted(counted)


def _names_in(value) -> list:
    """The names in a settings list, in its order; anything else is none."""
    names = []
    if isinstance(value, list):
        for name in value:
            if isinstance(name, str) and name:
                names.append(name)
    return names


def settings_the_map_is_made_from(config: dict, content_root: Path, coverage_plan: list,
                                  class_folders: list) -> dict:
    """
    What the map's record says it was made with (`madeWith`, #811), so the
    tab can tell when one of these settings has changed since.

    shared-rules.json -> coverageTab.tab.settingsTheMapIsMadeFrom lists the
    settings and says how each is compared. The copy lists (`shared_folders`
    and the like) are not here on purpose: a build adds to them itself after
    its map has started. A setting the map comes to depend on goes in that
    list and here; `test_coverage_tab.py` fails when the build reads one,
    before its map, that the contract does not name.
    """
    graded_folders, graded_was_configured = graded_folder_names(config)
    curriculum_folders = configured_curriculum_folders(config)
    class_folder = str(config.get("class_folder") or "").strip()
    mapped = []
    for folder, _ in coverage_plan:
        mapped.append(folder.name)
    excluded = config.get("excluded_items")
    if not isinstance(excluded, dict):
        excluded = {}
    return {
        "marks": {
            "chosen": graded_folders if graded_was_configured else None,
            "used": _folders_that_counted_for_marks(content_root, graded_folders, graded_was_configured),
        },
        "curriculum": {"chosen": curriculum_folders or None, "used": mapped},
        "classPages": {"chosen": class_folder or None, "used": list(class_folders)},
        "takenOut": {
            "shared": _names_in(excluded.get("shared")),
            "perSection": _names_in(excluded.get("per_section")),
        },
    }


def write_coverage_tab(host_output_dir: Path, content_root: Path, course_dir: Path,
                       course_code: str, course_display: str, section_number: int,
                       build_id: str, occasion: str, coverage_plan: list,
                       class_folders: list, graded_folders: list,
                       graded_was_configured: bool, taught, config: dict,
                       site_map_on: bool, unreadable_copies=None, words=None,
                       schemes=None) -> dict:
    """
    Writes `<host_output_dir>/.coverage-tab/`: the page first (a temporary
    file renamed into place), `about.json` LAST (likewise), then what earlier
    builds left removed, so a reader of `about.json` always finds the page it
    names (file-formats.json -> coverageTabMap.orderOfWriting). A course with
    no curriculum folder holding an expectation page gets `"maps": []`, no
    page, and every other page removed. A build that no longer owns the
    section's `.build-id` when it comes to write (another build of the
    section started after it) leaves `about.json` and that build's map alone
    and removes only its own page: the map that belongs is the one the last
    build to start makes. Returns the record on disk.
    Raises on failure; the build's call is `make_the_coverage_tab`, which
    never lets it stop a build.
    """
    if unreadable_copies is None:
        unreadable_copies = copies_still_unreadable()
    if words is None:
        words = coverage_tab_page_words()
    folder = coverage_tab_folder(host_output_dir)
    folder.mkdir(parents=True, exist_ok=True)

    answer = coverage_as_if_published(content_root, course_dir, coverage_plan, class_folders,
                                      graded_folders, graded_was_configured, taught,
                                      unreadable_copies)
    maps = answer["maps"]
    # Pages, not entries: a copy met twice (a section's page over a shared
    # one of the same name) is one page.
    unreadable_pages = set()
    for copy in unreadable_copies:
        unreadable_pages.add(Path(copy).resolve())
    unreadable = len(unreadable_pages)

    # The build's own start, by the filesystem's clock (BUILD_STARTED_MARKER
    # says why that clock and not this process's): the moment the build
    # began reading, which is what "pages have changed since" is measured
    # against. None when the marker could not be made.
    started_ns = None
    started_at = None
    try:
        started_ns = os.stat(Path(host_output_dir) / BUILD_STARTED_PENDING).st_mtime_ns
        started_at = (datetime.fromtimestamp(started_ns / 1_000_000_000, tz=timezone.utc)
                      .strftime("%Y-%m-%dT%H:%M:%SZ"))
    except OSError:
        started_ns = None

    page_name = None
    if maps:
        page_name = f"map-{build_id}.html"
        text = coverage_tab_page(maps, course_display, section_number, build_id,
                                 coverage_tab_scheme_colours(config, section_number, schemes),
                                 words, answer["hiddenCounted"], unreadable, site_map_on)
        _write_text_by_rename(folder, page_name, f".{page_name}.{os.getpid()}.tmp", text)

    record_maps = []
    for one_map in maps:
        standing = one_map["standing"]
        record_maps.append({
            "title": one_map["title"],
            "folder": one_map["folder"],
            "expectations": standing["total"],
            "notYetAddressed": len(standing["uncovered"]),
            "addressedOnce": len(standing["once"]),
            "overallWithoutAssessedWork": len(standing["unevaluated"]),
            "pages": one_map["pages"],
        })
    written_by_the_build = None
    if _what_this_build_wrote is not None:
        written_by_the_build = _what_this_build_wrote.for_the_record()
    record = {
        "version": COVERAGE_TAB_RECORD_VERSION,
        "course": course_code,
        "section": section_number,
        "buildId": build_id,
        "startedNs": started_ns,
        "startedAt": started_at,
        "topNames": _this_build_top_names,
        "madeWith": settings_the_map_is_made_from(config, content_root, coverage_plan, class_folders),
        "writtenByTheBuild": written_by_the_build,
        "occasion": occasion,
        "siteMapSwitchedOn": bool(site_map_on),
        "page": page_name,
        "hiddenPagesCounted": answer["hiddenCounted"],
        "unreadablePagesLeftOut": unreadable,
        "maps": record_maps,
    }

    # Another build of this section started after this one (its id is in
    # .build-id now): the map that belongs is that build's, so this build
    # leaves the record and that build's files alone and takes its own page
    # away, unless the record names it. Checked as late as possible, right
    # before the record is renamed into place. With no readable .build-id,
    # this build writes: nothing is ordered by the clock.
    owner = _the_build_that_started_last(host_output_dir)
    if owner is not None and owner != str(build_id):
        standing_record = _read_coverage_tab_record(folder)
        named = standing_record.get("page") if standing_record else None
        if page_name is not None and page_name != named:
            try:
                os.remove(folder / page_name)
            except OSError:
                pass
        return standing_record

    text = json.dumps(record, ensure_ascii=False, indent=1) + "\n"
    _write_text_by_rename(folder, COVERAGE_TAB_RECORD, f".{COVERAGE_TAB_RECORD}.{build_id}.tmp", text)
    _tidy_the_coverage_tab_folder(folder, build_id)
    return record


# The console line when the map cannot be made, as coverageTab.consoleWords
# says it; held here as well because the contract may be the thing that
# could not be read. TheWords in test_coverage_tab.py pins the two together.
COVERAGE_TAB_COULD_NOT_MAKE = ("The map of this section's coverage as if every page were "
                               "published could not be made this time ({reason}).")


def _a_reason_without_a_path(error: BaseException) -> str:
    """What went wrong, in the system's own words and never with a path: the
    console goes into problem reports, and a path carries the home folder."""
    if isinstance(error, OSError) and error.strerror:
        return str(error.strerror)
    return type(error).__name__


def make_the_coverage_tab(*arguments, printer=print, **keywords) -> dict | None:
    """`write_coverage_tab`, never failing the build: anything that goes wrong
    is one warning line, and the build goes on. Prints nothing on success
    (shared-rules.json -> coverageTab.whenItIsWritten)."""
    try:
        return write_coverage_tab(*arguments, **keywords)
    except Exception as error:
        sentence = COVERAGE_TAB_COULD_NOT_MAKE
        try:
            sentence = contracts.section("shared-rules", "coverageTab", "consoleWords", "couldNotMake")
        except Exception:
            pass
        printer("⚠️  " + sentence.replace("{reason}", _a_reason_without_a_path(error)))
        return None


def set_backlinks_structural_pages(backlinks_tsx_path: Path, content_root: Path,
                                   plan: list = None):
    """
    Tell the backlinks panel which pages reference everything by design.

    "When did we do this?" is meant to answer which lessons touched a
    page. A curriculum folder's index transcludes every expectation and
    a generated coverage map links every expectation, so both appear as
    a backlink on every single expectation page — noise that hides the
    lessons underneath. This writes their names into Backlinks.tsx, the
    same way the Explorer's omit set is written, so the component filters
    them out without hard-coding a folder name that teachers rename.

    `plan` is `plan_coverage_maps(...)`: every map's title and every mapped
    folder (#128). `Curriculum Coverage` is always there, map or no map.
    """
    if not backlinks_tsx_path.exists():
        return
    plan = plan or []
    # Both forms: the folder is matched by name, but a page is matched by
    # its SLUG. Writing only the title left the coverage map in the panel it
    # was meant to leave; writing a slug with only its spaces replaced left a
    # folder named "Q&A Curriculum" in it, because Quartz's slug for that is
    # `Q-and-A-Curriculum` (#569). A name with nothing to slug is written
    # twice, as it always was: de-duplicating would change the component's
    # bytes for every course, which test_coverage_maps.py's goldens (taken
    # before #128) hold still.
    titles = [title for _, title in plan] or [COVERAGE_PAGE_TITLE]
    if COVERAGE_PAGE_TITLE not in titles:
        titles.append(COVERAGE_PAGE_TITLE)
    names = []
    for title in titles:
        names.append(title)
        names.append(_quartz_segment_slug(title))
    for folder, _ in plan:
        names.append(folder.name)
        names.append(_quartz_segment_slug(folder.name))
    formatted = ", ".join(json.dumps(name, ensure_ascii=False) for name in names)
    text = backlinks_tsx_path.read_text(encoding="utf-8")
    pattern = re.compile(
        r'(?P<anchor>^[ \t]*//[ \t]*CQ4T-STRUCTURAL-ANCHOR:.*?\n)?'
        r'[ \t]*const[ \t]+structural[ \t]*=[ \t]*new[ \t]+Set'
        r'(?:<[^>]*>)?[ \t]*\([ \t]*\[[\s\S]*?\][ \t]*\)[ \t]*;?',
        re.MULTILINE)

    def replace(match):
        anchor = match.group("anchor") or ""
        indent = "    "
        return f'{anchor}{indent}const structural = new Set<string>([{formatted}])'

    updated, count = pattern.subn(replace, text)
    if count:
        backlinks_tsx_path.write_text(updated, encoding="utf-8")
        print(f"✅ Backlinks panel will skip: {', '.join(names)}")



def _quartz_segment_slug(segment: str) -> str:
    """
    Quartz v4.5.0's `sluggify` on ONE path segment — a folder's name, a page's
    name without its extension, or a coverage map's title: white space becomes
    a hyphen, `&` becomes `-and-`, `%` becomes `-percent`, and `?` and `#` are
    dropped. Whole segment, never `Path.stem`: a folder "Gr. 9 Curriculum"
    would lose ". 9 Curriculum" as a stem.
    """
    slug = re.sub(r"\s", "-", segment)
    slug = slug.replace("&", "-and-").replace("%", "-percent")
    slug = slug.replace("?", "").replace("#", "")
    return slug


def _quartz_page_slug(relative: Path) -> str:
    """
    The slug Quartz gives a page — the address it serves the page at, and how
    its backlinks index spells it.

    `_quartz_segment_slug` on each folder and on the page's name. The coverage
    map's cells and chips link with it too (#569): they used an older helper
    that replaced only spaces, so a page named "A3. Subprograms 100% Done"
    put a raw `%` in an href and Quartz's `decodeURI` stopped the build with
    "URI malformed", and a `#` ("A3. C# Basics") made the rest of the href a
    fragment. Quartz already serves such a page at `…-100-percent-Done`; only
    our href was wrong, so the build escapes the name rather than refusing it.
    The backlinks panel compares slugs exactly, so a name with `&` in it would
    otherwise match nothing (#505 review, N8).
    """
    parts = list(relative.parts)
    parts[-1] = relative.stem
    slugged = []
    for part in parts:
        slugged.append(_quartz_segment_slug(part))
    return "/".join(slugged)


def overall_backlink_children(content_root: Path, plan: list = None) -> dict:
    """
    {overall expectation page's slug: [its specific expectations' slugs]}.

    "When did we do this?" on an overall expectation (B1) lists the pages
    that link it AND the pages that link any of its specific expectations
    (B1.1, B1.2, …), because classes connect to specific expectations and the
    overall page was otherwise empty (#505). Read from the same pages the
    coverage map reads (`_collect_expectations`, `overall_of`), folder by
    folder: two curriculum folders can each have a B1, and each B1 gathers
    only its own folder's B1.x. A digit-first or College Board code has no
    overall expectation (`overall_of` is None), so it gathers nothing, and
    an overall page with no specific expectations is left out.

    `plan` is `plan_coverage_maps(...)`.
    """
    def say_nothing(_line):
        # The coverage map already says when a code is met twice.
        return None

    children = {}
    for folder, _title in plan or []:
        specific, overall = _collect_expectations(folder, printer=say_nothing)
        for overall_code, overall_page in overall.items():
            specific_slugs = []
            for code, page in specific.items():
                if overall_of(code) == overall_code:
                    specific_slugs.append(_quartz_page_slug(page.relative_to(content_root)))
            if specific_slugs:
                overall_slug = _quartz_page_slug(overall_page.relative_to(content_root))
                children[overall_slug] = specific_slugs
    return children


def set_backlinks_overall_children(backlinks_tsx_path: Path, content_root: Path,
                                   plan: list = None):
    """
    Write `overall_backlink_children` into Backlinks.tsx (CQ4T-OVERALL-ANCHOR),
    the way `set_backlinks_structural_pages` writes its set — on every build,
    map or no map, because the panel is on every page either way (#505).

    One line, always: the pattern replaces the whole `const overallChildren`
    line, so the nested brackets of the map never have to be matched.
    """
    if not backlinks_tsx_path.exists():
        return
    children = overall_backlink_children(content_root, plan)
    entries = []
    for overall_slug, specific_slugs in children.items():
        entries.append(json.dumps([overall_slug, specific_slugs], ensure_ascii=False))
    formatted = ", ".join(entries)
    text = backlinks_tsx_path.read_text(encoding="utf-8")
    pattern = re.compile(
        r'(?P<anchor>^[ \t]*//[ \t]*CQ4T-OVERALL-ANCHOR:[^\n]*\n)'
        r'[ \t]*const[ \t]+overallChildren[ \t]*=[^\n]*',
        re.MULTILINE)

    def replace(match):
        indent = "    "
        return (f'{match.group("anchor")}{indent}'
                f'const overallChildren = new Map<string, string[]>([{formatted}])')

    updated, count = pattern.subn(replace, text)
    if count:
        backlinks_tsx_path.write_text(updated, encoding="utf-8")
        total = 0
        for specific_slugs in children.values():
            total += len(specific_slugs)
        print(f"✅ Backlinks panel: {len(children)} overall expectation page(s) also list "
              f"the pages of their {total} specific expectation(s).")


def link_coverage_from_key_links(content_root: Path, maps: list):
    """
    Put each coverage map in Key Links, directly under its folder's entry.

    Written into the BUILT copy only: the teacher's own Key Links page is
    theirs, and a line that reappears every build would be infuriating.

    `maps` is what `build_curriculum_coverage` returned, primary first. Each
    entry is found by where it POINTS — a link into that map's folder —
    rather than by its wording. Teachers rename these links ("Curriculum
    expectations", "Ontario Curriculum", "The expectations"), and matching on
    text meant the example course, whose link differed by one lower-case
    letter, silently never got the map in its Key Links. With ONE map the old
    wording fallback ("…curriculum expectations]]") still applies; with
    several it would put every map under one entry. Otherwise a map goes after
    the last bullet. Idempotent per title.
    """
    key_links = content_root / "Key Links.md"
    if not key_links.exists():
        return
    text = key_links.read_text(encoding="utf-8")
    lines = text.split("\n")
    changed = False
    for item in maps:
        title, folder = item["title"], item["folder"]
        if f"[[{title}]]" in "\n".join(lines):
            continue
        target_index = None
        for index, line in enumerate(lines):
            if not line.lstrip().startswith("- "):
                continue
            points_at_curriculum = folder and f"[[{folder}/" in line
            by_wording = len(maps) == 1 and "curriculum expectations]]" in line.lower()
            if points_at_curriculum or by_wording:
                target_index = index
        if target_index is None:
            # No entry for this folder to sit under: put it after the last bullet.
            bullets = [i for i, line in enumerate(lines) if line.lstrip().startswith("- ")]
            if not bullets:
                continue
            target_index = bullets[-1]
        lines.insert(target_index + 1, f"- [[{title}]]")
        changed = True
    if changed:
        key_links.write_text("\n".join(lines), encoding="utf-8")


def ensure_node_dependencies(output_dir: Path, force_npm_install: bool) -> None:
    """
    Make the section's work folder carry the scaffold's node_modules: the
    pre-baked one linked (a hardlink mirror on Windows) when the folder has
    none, `npm install` when asked or when there is nothing to link, and
    otherwise the existing one kept. An existing Windows mirror is not
    remade, but gains the library copies the runtime carries beside its
    native modules that a mirror made by an older Plantoir lacks (#1006).
    ALWAYS, on every build: never inside the first-build branch.
    """
    node_modules_dir = output_dir / "node_modules"
    # A junction left by an older build dies on the very next stat (WinError
    # 448) - repair BEFORE the exists() below ever touches it.
    if toolchain_paths.remove_stale_reparse_point(node_modules_dir):
        print("♻️ Replaced an older-style dependency link.")

    needs_install = (
        force_npm_install or
        not node_modules_dir.exists()
    )

    if needs_install:
        if (toolchain_paths.QUARTZ_DIR / "node_modules").exists() and not force_npm_install:
            print("📦 Linking pre-baked dependencies from image...")
            if node_modules_dir.exists() or node_modules_dir.is_symlink():
                try:
                    node_modules_dir.unlink()
                except Exception:
                    shutil.rmtree(node_modules_dir, ignore_errors=True)
            how = toolchain_paths.link_directory(toolchain_paths.QUARTZ_DIR / "node_modules", node_modules_dir)
            if how == "copy":
                print("   (copied rather than linked - links need privileges this account lacks)")
        else:
            print("\n📦 Installing dependencies...")
            subprocess.run([toolchain_paths.NPM, "install", "--no-audit", "--silent"], cwd=output_dir, check=True)
    else:
        print("✅ Skipping npm install (dependencies already present)")
        # #1006: a mirror made under 1.9.3 has no vcruntime140.dll beside the
        # two native modules, so they found only the copy beside node.exe,
        # through PATH and behind any older copy in System32. Windows only;
        # never stops a build (the copy beside node.exe is still there).
        try:
            added = toolchain_paths.bring_module_libraries_into_mirror(node_modules_dir)
        except Exception as error:
            added = []
            print(f"⚠️ Could not bring the native modules' libraries into the dependencies: {error}")
        if added:
            print(f"🔗 Added {len(added)} library file(s) beside the native modules in the dependencies.")


FOLDER_NOT_OPENED_MARKER = "PLANTOIR_FOLDER_NOT_OPENED:"


def folder_that_cannot_be_opened(course_dir: Path, section_number: int, excluded_items: dict) -> str | None:
    """
    The place in the course, with "/" between names, of the first folder this
    section's website is made from that cannot be opened, or None
    (contracts/shared-rules.json -> folderNotOpened.whichFolders, #870).

    Asked of the course folder rather than of the settings' lists: a folder
    just copied in, which is how one arrives with somebody else's permissions,
    is in no list yet, and the preflight cannot discover it either.
    """
    section_name = f"section{section_number}"
    left_out = {"": set(excluded_items.get("shared") or []) | {"node_modules", "merged_output"},
                section_name: set(excluded_items.get("per_section") or [])}
    waiting = [""]
    while waiting:
        place = waiting.pop()
        folders = []
        try:
            with os.scandir(course_dir / place) as entries:
                for entry in entries:
                    if entry.is_dir(follow_symlinks=False):
                        folders.append(entry.name)
        except OSError:
            if _its_parent_still_lists(course_dir / place):
                return place
            continue
        inside = []
        for name in sorted(folders):
            if _is_hidden(name) or name in left_out.get(place, ()):
                continue
            # Never on the website (#1068, ruling 218.1), except in Media,
            # which the site shares whole.
            if how_i_teach.is_a_folder_kept_by_undo(name) and not _is_media_name(place.split("/")[0]):
                continue
            if place == "" and _is_section_folder(name) and name != section_name:
                continue
            inside.append(f"{place}/{name}" if place else name)
        # The next one taken is the last one added.
        waiting.extend(reversed(inside))
    return None


def _its_parent_still_lists(folder: Path) -> bool:
    """Whether a folder that could not be opened is there. The error does not
    say: inside the mac's website builder a closed folder answers "No such
    file or directory" as often as "Permission denied" (measured, #870)."""
    try:
        return folder.name in os.listdir(folder.parent)
    except OSError:
        return True


def _stop_when_a_folder_cannot_be_opened(course_dir: Path, course_code: str, section_number: int,
                                         excluded_items: dict, host_os: str, for_a_preview: bool) -> None:
    """No build goes further with a folder it cannot open: copying passes over
    one without a word, so a deploy would take its pages off the website and a
    preview would open without them (#870, rulings 209.23 and 211.4)."""
    place = folder_that_cannot_be_opened(course_dir, section_number, excluded_items)
    if place is None:
        return
    words = contracts.section("shared-rules", "folderNotOpened", "words")
    if for_a_preview:
        words = words["preview"]
    print("\n❌ " + words["reason"].replace("{folder}", place.split("/")[-1]))
    advice = words["advice"].get(host_os)
    if advice:
        print("   " + advice)
    print(machine_line.text(FOLDER_NOT_OPENED_MARKER,
                            {"for": "preview" if for_a_preview else "deploy",
                             "course": course_code, "section": section_number, "folder": place}), flush=True)
    sys.exit(1)


def build_section_site(
    course_code: str,
    section_number: int,
    include_social_media_previews: bool,
    force_npm_install: bool,
    full_rebuild: bool,
    build_only: bool,       # NEW: if True, do a single static build; if False (default), preview (serve) without extra build

    port: int = 8081,
    report_preflight_changes: str | None = None,
    host_os: str = "unknown",
):
    # A serving run claims its address before it builds anything, and stops
    # in words if another live preview holds it (#835). In the builder only:
    # natively (Windows) the port is host-global and is probed again just
    # before the bind, below.
    if not build_only and os.name != "nt":
        # The live-reload address is always port + 1000, so claiming the
        # site's address claims both.
        refuse_when_the_preview_address_is_another_previews(port, course_code, section_number)

    base_dir = toolchain_paths.COURSES_DIR
    course_dir = base_dir / course_code
    section_name = f"section{section_number}"

    visible_output_root = course_dir / "merged_output"
    hidden_output_root = toolchain_paths.merged_output_root(course_dir)

    if visible_output_root.exists() and not hidden_output_root.exists():
        try:
            print(f"📦 Migrating existing output '{visible_output_root.name}' → '{hidden_output_root.name}'...")
            visible_output_root.rename(hidden_output_root)
            print("✅ Migration complete.")
        except Exception as e:
            print(f"⚠️ Migration failed (will continue using hidden target): {e}")

    # On the mac `.merged_output` is a SYMLINK to a builds folder outside the
    # working folder (contracts/shared-rules.json -> buildOutputLocation). A
    # link whose target is not there makes the mkdir below fail with "File
    # exists", which reads as nonsense — so the link is replaced with a real
    # folder and the build goes in the OLD place.
    #
    # Replaced rather than repaired, and that is the safe way round. The
    # reasons a target can be missing here are (a) a course folder synced
    # from a second Mac, where the path names somebody else's home folder,
    # and (b) a container created before the builds folder was mounted into
    # it. Making the target would answer (a) and silently ruin (b): the
    # folder would be created INSIDE the container, the build would write
    # there, and the host would see an empty site with no error anywhere.
    # A real folder always works, is visible on the host either way, and the
    # launchers move it back out on the next run.
    if hidden_output_root.is_symlink() and not hidden_output_root.exists():
        print("ℹ️  Building into this course's own folder: the usual place for "
              "built websites is not reachable from here.")
        try:
            hidden_output_root.unlink()
        except OSError as error:
            print(f"⚠️  Could not clear {hidden_output_root}: {error}")

    host_output_dir = hidden_output_root / section_name
    host_output_dir.mkdir(parents=True, exist_ok=True)

    # Before anything is read — the settings and every page are read after
    # this line, so a change made from here on is one this build cannot have
    # seen. See BUILD_STARTED_MARKER.
    _mark_build_starting(host_output_dir)
    # Straight after the start, so a page deleted from here on is one the
    # map's record still names (#811).
    global _this_build_top_names
    _this_build_top_names = _names_at_the_top(course_dir)
    # Before the preflight, the first to write a page of the course (#811).
    _start_noting_what_this_build_writes(host_output_dir, course_dir)
    global _this_build_toolchain
    _this_build_toolchain = toolchain_paths.current_toolchain_id()
    # This build's id (#379): printed with the links-checklist offer and
    # carried by the visible-pages list, so the app and deploy.py can tell
    # this build's files from an earlier one's.
    global _this_build_id
    _this_build_id = _new_build_id()
    _note_the_build_id(host_output_dir, _this_build_id)

    # Use fast container-local ext4 storage (/tmp/quartz-builds/<COURSE>/section<N>)
    # for the build workspace so that node_modules, AST walks, and esbuild run at native
    # speed without crossing the slow 9P/virtiofs host bind mount.
    output_dir = toolchain_paths.WORK_DIR / course_code / section_name
    config_file = course_dir / "course_config.json"

    if not course_dir.exists():
        print(f"❌ Course folder '{course_code}' not found in {base_dir}")
        return
    if not config_file.exists():
        print(f"❌ course_config.json not found in {course_dir}")
        return

    section_dir = course_dir / section_name

    # The build's ONE reading of the settings (#999). Every later step asks
    # `build_settings` (or `config`, which is its parsed form), never the
    # file: a Save landing mid-build must not give one site two settings.
    build_settings = BuildSettings.read_from(config_file)
    config = build_settings.config

    # Before the section's folder is asked for, which a closed one may answer
    # as not there, and before the preflight changes anything in the course.
    # Every --build-only run is said as a deploy, not only one marked
    # --for-deploy: a deploy set for later and the deploys' own rebuilds carry
    # no mark. An app that rebuilds a preview this way has words of its own.
    _stop_when_a_folder_cannot_be_opened(course_dir, course_code, section_number,
                                         config.get("excluded_items") or {}, host_os, not build_only)
    if not (course_dir / section_name).exists():
        print(f"❌ Section folder '{section_name}' not found in {course_dir}")
        print("   Tip: run setup.sh again and include this section number in your timetable sections.")
        return

    # Validate the requested section number against timetable sections
    allowed_sections = get_allowed_section_numbers(config)
    print(f"📋 Timetable sections for this course: {allowed_sections}")
    if not validate_requested_section(allowed_sections, section_number):
        return

    # === Preflight discovery → append into course_config.json =================
    # Which How I Teach pages the course's settings LISTED before preflight
    # reconciles them — the ones earlier builds published, and so the ones
    # the trail is told about when they are kept off (#209,
    # howITeachPage.keptOffMarker).
    _, listed_shared_pages = how_i_teach.keep_off_the_site(config.get("shared_files", []))
    _, listed_section_pages = how_i_teach.keep_off_the_site(config.get("per_section_files", []))
    how_i_teach_dropped_places = []
    for name in listed_shared_pages:
        if not how_i_teach.is_how_i_teach_or_its_version(str(name)):
            continue
        if (course_dir / str(name)).is_file():
            how_i_teach_dropped_places.append(how_i_teach.place_in_the_course(str(name)))
    for name in listed_section_pages:
        if not how_i_teach.is_how_i_teach_or_its_version(str(name)):
            continue
        if (section_dir / str(name)).is_file():
            how_i_teach_dropped_places.append(how_i_teach.place_in_the_course(str(name), section_name))

    print("\n🔎 Preflight: discovering new shared and per-section items...")
    # One report for the whole section build (#899 U4d-5b1): the preflight's
    # settings and notes, the front page's title quotes and the dates, written
    # whole to the file the app names, once after the date pass (U4d-P1).
    page_changes = {} if report_preflight_changes is not None else None
    build_settings = preflight_the_build_settings(course_dir, section_dir, config_file, build_settings, report_changes=page_changes)
    config = build_settings.config
    # ========================================================================

    # What this course calls a unit, before anything asks what a class page is.
    # Set once here rather than passed through every caller — one process
    # builds one section of one course, so there is only ever one answer.
    chosen_unit_word = set_unit_word(unit_word_from_config(config))
    chosen_scheme = set_class_page_scheme(class_pages.scheme_from_config(config))
    if chosen_scheme == class_pages.NUMBERED_SCHEME:
        print(f"📘 This course numbers its pages one after another, so a class page is "
              f"“{chosen_unit_word} 3”.")
    elif chosen_unit_word != DEFAULT_UNIT_WORD:
        print(f"📘 This course calls its units “{chosen_unit_word}”, so a class page is "
              f"“{chosen_unit_word} 2, Day 3”.")

    # Neither list copies a folder kept by Undo (#1068, ruling 218.1).
    shared_folders = how_i_teach.without_folders_kept_by_undo(config.get("shared_folders", []))
    per_section_folders = how_i_teach.without_folders_kept_by_undo(config.get("per_section_folders", []))
    # Filtered where they are READ rather than in each loop, so a copy loop
    # added later inherits the rule (#209): the How I Teach page is never
    # copied, even when a hand edit or an older app lists it.
    shared_files, _ = how_i_teach.keep_off_the_site(config.get("shared_files", []))
    per_section_files, _ = how_i_teach.keep_off_the_site(config.get("per_section_files", []))
    hidden_list = config.get("hidden", [])
    # teacher preference for reading-time
    show_reading_time = bool(config.get("show_reading_time", False))
    # NEW: per-section section-marker preference (used for header and index title)
    show_marker = resolve_show_section_marker(config, section_number)

    # Exclude 'Media' from shared folder processing (we symlink it)
    if any(_is_media_name(name) for name in shared_folders):
        print("ℹ️ Skipping 'Media' in shared folders (handled via symlink).")
    shared_paths = [course_dir / folder for folder in _filter_out_media(shared_folders)]

    print(f"\n📁 Shared folders to include for '{section_name}':")
    for folder in shared_paths:
        print(f" - {folder.name}")

    quartz_src = toolchain_paths.QUARTZ_DIR

    # A build for deploying stops this section's preview HERE, before the
    # first write into the workspace they share. The preview's server watches
    # these files and rebuilds on every change, so left serving it built over
    # and over from half-written ones, and could end by itself part way (half
    # of base.scss, on a PC, 2027-01-01). After the checks above, so a build
    # that refuses to start leaves the preview alone.
    if build_only:
        stop_preview_serving(output_dir)

    # Fresh/full rebuild path
    if full_rebuild or not output_dir.exists():
        if output_dir.exists():
            print(f"\n🧹 Full rebuild: clearing output directory at: {output_dir}")
            shutil.rmtree(output_dir)
        output_dir.mkdir(parents=True, exist_ok=True)
        print(f"📂 Created fresh (internal) output directory: {output_dir}")

        print(f"📦 Staging the website builder's files from {quartz_src}...")
        for item in quartz_src.iterdir():
            dest = output_dir / item.name
            if item.name == "node_modules":
                # link_directory, not os.symlink: symlinks need privileges a
                # school-managed Windows account lacks, and the old fallback
                # silently copied ~430 MB of dependencies per section.
                how = toolchain_paths.link_directory(item, dest)
                if how == "copy":
                    print("  (node_modules copied rather than linked - links need privileges this account lacks)")
            elif item.is_dir():
                shutil.copytree(item, dest, symlinks=False)
                print(f"  📁 Copied directory: {item.name}")
            else:
                shutil.copy2(item, dest)
                print(f"  📄 Copied file: {item.name}")

        # Remove Graph once on first build / full rebuild
        remove_graph_from_right(output_dir / "quartz.layout.ts")

        install_locales(output_dir)

        # Adjust CreatedModifiedDate priority on first build/full rebuild
        config_path = output_dir / "quartz.config.ts"
        adjust_created_modified_priority(config_path)
        patch_default_date_type(config_path)

        # Patch folder page & defaults on first build/full rebuild
        folder_page_tsx = output_dir / "quartz" / "plugins" / "emitters" / "folderPage.tsx"
        patch_folder_page_title(folder_page_tsx)

        folder_content_tsx = output_dir / "quartz" / "components" / "pages" / "FolderContent.tsx"
        patch_folder_content_defaults(folder_content_tsx)
        
        # Patch Date.tsx date format & listPage.scss meta width
        date_tsx = output_dir / "quartz" / "components" / "Date.tsx"
        patch_date_format(date_tsx)

        list_page_scss = output_dir / "quartz" / "components" / "styles" / "listPage.scss"
        patch_list_page_meta_width(list_page_scss)
        
        # Patch base.scss + append styles
        base_scss = output_dir / "quartz" / "styles" / "base.scss"
        patch_internal_link_highlight(base_scss)
        append_transclusion_styles(base_scss)

        # Patch renderPage.tsx for transcludeTitleSize
        render_page_tsx = output_dir / "quartz" / "components" / "renderPage.tsx"
        patch_render_page_transclude_title(render_page_tsx)

        # Apply selected fonts (if configured)
        fonts_cfg = config.get("fonts", {})
        section_key = f"section{section_number}"
        section_fonts = (fonts_cfg.get("sections") or {}).get(section_key) or fonts_cfg.get("default")

        if section_fonts:
            patch_typography_fonts(
                quartz_config_path=config_path,
                header_font=section_fonts.get("header", "Schibsted Grotesk"),
                body_font=section_fonts.get("body", "Source Sans Pro"),
                code_font=section_fonts.get("code", "IBM Plex Mono"),
            )
        else:
            print("ℹ️ No font selections found in course_config.json — leaving Quartz defaults.")

        use_publish_filter(config_path)

        # NEW: copy/symlink .netlify into output so deploy CLI can diff (later step)
        _ensure_netlify_link(output_dir, course_dir)

    else:
        print(f"♻️ Reusing existing (hidden) output directory: {output_dir}")
        base_scss = output_dir / "quartz" / "styles" / "base.scss"

    # ALWAYS: Fix Netlify static import target
    _copy_course_config_into_quartz(course_dir, output_dir, build_settings)
    _patch_quartz_imports_to_local_config(output_dir / "quartz")

    # Apply teacher preference to ContentMeta on each build
    content_meta_tsx = output_dir / "quartz" / "components" / "ContentMeta.tsx"
    patch_content_meta_options(content_meta_tsx, show_reading_time)

    # Mermaid diagram fixes, applied on EVERY build rather than only on a
    # full rebuild, so a course folder created before these existed heals
    # itself the next time it is previewed. Both are idempotent and cheap.
    append_mermaid_styles(base_scss)
    append_sidebar_sharing_styles(base_scss)
    append_page_title_styles(base_scss)
    mermaid_ts = output_dir / "quartz" / "components" / "scripts" / "mermaid.inline.ts"
    theme_ts = output_dir / "quartz" / "util" / "theme.ts"
    patch_font_variable_stacks(theme_ts)
    append_word_colour_styles(base_scss, coverage_tab_scheme_colours(config, section_number))
    append_coverage_styles(output_dir / "quartz" / "styles" / "base.scss")
    latex_ts = output_dir / "quartz" / "plugins" / "transformers" / "latex.ts"
    patch_katex_mhchem(latex_ts)
    patch_katex_local(latex_ts)
    mermaid_not_served = patch_mermaid_local(
        mermaid_ts, toolchain_paths.QUARTZ_DIR / "quartz" / "components" / "scripts" / "mermaid.inline.ts")
    patch_mermaid_font_wait(mermaid_ts)
    patch_mermaid_pie_title_fit(mermaid_ts)
    patch_mermaid_pie_colours(mermaid_ts)
    patch_mermaid_two_looks(mermaid_ts)

    # Patch Explorer expansion behaviour (idempotent)
    explorer_tsx = output_dir / "quartz" / "components" / "Explorer.tsx"
    explorer_inline = output_dir / "quartz" / "components" / "scripts" / "explorer.inline.ts"
    patch_explorer_tsx_expand_behavior(explorer_tsx)
    patch_explorer_inline_expand_on_navigate(explorer_inline)
    patch_explorer_scroll_in_sidebar_only(explorer_inline)

    # #1085 F1, ALWAYS: each side list's label from a counter, so a page
    # whose content did not change builds to the same bytes.
    patch_overflow_list_ids(output_dir / "quartz" / "components" / "OverflowList.tsx")
    # #1085 F2 and #1086, ALWAYS: the lists of pages in a steady order, a
    # curriculum folder's by name; the folders are written once the content
    # is copied (`write_curriculum_list_folders`).
    bake_page_list_order(output_dir / "quartz" / "components")

    install_patched_backlinks(output_dir)
    install_quartz_additions(output_dir)
    patch_quartz_build_clean(output_dir / "quartz" / "build.ts")
    # #901, ALWAYS: the line that tells a preview its site is whole.
    emit_done_wired = patch_quartz_build_done_marker(output_dir / "quartz" / "build.ts")
    # #1058, ALWAYS: a list shown from another page keeps its own indent.
    patch_embedded_list_indent(output_dir / "quartz" / "styles" / "base.scss")
    # #1081 and #1128, ALWAYS: a video's size after the bar, as a picture's.
    videos_changed = patch_video_embed_size(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")
    # #1174, ALWAYS: a PDF or a sound file written the way a picture is. It
    # uses the namer the video's change writes. A build that cannot make both
    # stops here (the change has printed why), and never publishes a broken picture.
    pdf_and_sound_changed = patch_pdf_and_sound_as_pictures(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")
    if not videos_changed or not pdf_and_sound_changed:
        sys.exit(1)
    # Ruling 222.7, ALWAYS: the page typed after a PDF's "#", in any capitals.
    patch_pdf_page_in_capitals(output_dir / "quartz" / "util" / "path.ts")
    # #1140, ALWAYS: a picture's size too, in the form that carries a description.
    patch_picture_embed_size(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")
    # #940, ALWAYS: only an address of YouTube's own is a YouTube video.
    patch_youtube_addresses(output_dir / "quartz" / "plugins" / "transformers" / "ofm.ts")
    # #703, ALWAYS: the preview server's watcher reads Windows' paths.
    patch_quartz_watcher_paths(output_dir / "quartz" / "build.ts")

    content_root = output_dir / "content"
    if content_root.exists():
        print(f"\n🧹 Clearing previous content folder at: {content_root}")
        shutil.rmtree(content_root)
    content_root.mkdir(exist_ok=True)
    print(f"📂 Created fresh content folder: {content_root}")

    # Ensure Media symlink is present inside content/
    _ensure_media_symlink(content_root, course_dir)

    # The site's own icon, into quartz/static AND the content root. Placed
    # here because the content root is rebuilt from scratch just above, so a
    # copy made any earlier would have been thrown away.
    install_favicon(output_dir, content_root)

    forget_vault_sources(course_dir)
    forget_unreadable_pages()
    # A course kept for reference is last year's, frozen on purpose: the build
    # puts right its site copy (the date pass, #275/#276; the front page's
    # title, #584) but never rewrites its files.
    frozen_course = build_settings.is_frozen()
    copy_the_section_front_page(course_dir, section_dir, content_root, config, section_number,
                                show_marker, course_code, frozen_course, page_changes=page_changes)

    # Copy shared folders
    print(f"\n📥 Copying shared folders into {content_root}...")
    # How many files and folders kept by Undo this build leaves out (#1068,
    # rulings 211.11 and 218.1); a folder is one, whatever is in it.
    copies_kept_by_undo = (how_i_teach.copies_kept_by_undo_at_the_top(course_dir)
                           + how_i_teach.copies_kept_by_undo_at_the_top(section_dir))
    for src_folder in shared_paths:
        print(f"🔍 Processing: {src_folder}")
        for root, dirs, files in os.walk(src_folder):
            rel_path = Path(root).relative_to(course_dir)
            dest_path = content_root / rel_path
            dest_path.mkdir(parents=True, exist_ok=True)
            # A folder kept by Undo is not gone into: `os.walk` follows
            # `dirs` as it is left here.
            folders_to_copy = how_i_teach.without_folders_kept_by_undo(dirs)
            copies_kept_by_undo += len(dirs) - len(folders_to_copy)
            dirs[:] = folders_to_copy
            for file in files:
                # A copy kept by Undo never reaches the site (#1068).
                if how_i_teach.is_a_copy_kept_by_undo(file):
                    copies_kept_by_undo += 1
                    continue
                src_file = Path(root) / file
                dest_file = dest_path / file
                shutil.copy2(src_file, dest_file)
                remember_vault_source(dest_file, src_file, is_section_page=False)
                process_frontmatter(dest_file, section_number)

    # Copy shared files
    print(f"\n📥 Copying shared files into {content_root}...")
    for file_name in shared_files:
        src = course_dir / file_name
        dest = content_root / file_name
        if src.exists():
            shutil.copy2(src, dest)
            remember_vault_source(dest, src, is_section_page=False)
            process_frontmatter(dest, section_number)
            print(f"  📄 Copied shared file: {file_name}")

    # Copy per-section folders, over the shared ones (#678: only the section's
    # own files are credited to the section)
    copies_kept_by_undo += copy_the_per_section_folders(section_dir, content_root,
                                                        per_section_folders, section_number)

    # Copy per-section files
    print(f"\n📥 Copying per-section files...")
    for file_name in per_section_files:
        src = section_dir / file_name
        dest = content_root / file_name
        if src.exists():
            shutil.copy2(src, dest)
            remember_vault_source(dest, src, is_section_page=True)
            process_frontmatter(dest, section_number)
            print("🔍 Checking for wikilinks to rewrite in per-section loose files...")
            rewrite_section_wikilinks(dest)
            print(f"  📄 Copied per-section file: {file_name}")

    # === The teacher's How I Teach page never reaches the site (#209) ========
    # The final sweep: whatever put it into the merged content, it comes out
    # here, before any check reads the tree and before Quartz builds it. Top
    # level only — inside a folder it is an ordinary page.
    swept = how_i_teach.remove_from_content_root(content_root)
    for name in swept:
        if how_i_teach.is_how_i_teach_or_its_version(name):
            print(f"🔒 Removed {name} from the website's pages before building.")
    how_i_teach.announce(
        course_code, section_number,
        found_here=(how_i_teach.how_i_teach_at_the_top(course_dir)
                    or how_i_teach.how_i_teach_at_the_top(section_dir)),
        look_alikes=(how_i_teach.look_alikes_at_the_top(course_dir)
                     + how_i_teach.look_alikes_at_the_top(section_dir)),
        dropped_places=how_i_teach_dropped_places,
    )
    how_i_teach.announce_copies_kept_by_undo(course_code, section_number, copies_kept_by_undo)

    # === Health of the folders this course depends on =========================
    # Here, and not earlier, because every check is defined over the MERGED
    # tree, which only exists once the copying above has finished — and before
    # Quartz builds, so a teacher is told before a site is produced from it.
    #
    # NOT a complete guard on publishing: `deploy.py` uploads an EXISTING
    # `public/` and only rebuilds when a live preview is attached, and
    # `deploy.sh --to-folder` rsyncs on the host without entering the Python at
    # all. So a deploy of a build made in an earlier session carries no health
    # output of its own. What makes that acceptable is that the findings are
    # recorded when the build happens; what would NOT be acceptable is claiming
    # otherwise, which an earlier version of this comment did.
    class_folders_here = class_folder_names(config)
    graded_folders_here, graded_was_configured_here = graded_folder_names(config)
    coverage_wanted = resolve_include_curriculum_coverage(config, section_number)
    # Every curriculum folder this build maps, primary first, and each map's
    # title (#128) — known before anything else asks whether a page is a map.
    curriculum_folders_here = configured_curriculum_folders(config)
    coverage_plan = plan_coverage_maps(content_root, curriculum_folders_here)
    # #1086: the list on each curriculum folder's page goes by name: the
    # declared folders (#128), with the fallback the coverage map uses.
    write_curriculum_list_folders(
        output_dir / "quartz" / "components",
        [folder.name for folder in _find_curriculum_folders(content_root, curriculum_folders_here)])
    coverage_titles_here = [title for _, title in coverage_plan]
    set_coverage_titles(coverage_titles_here)

    # Worked out once and reused by the coverage builder below: this crawl
    # rglobs every page and reads every class page and every first-hop page,
    # and running it twice per build was pure waste.
    taught_here = _pages_the_course_teaches(content_root, class_folders_here)

    # Pages that print (#454): a page's own PDF resolved against Media, and
    # how many pages ask for the print layout. Before the checks, so a PDF
    # that could not be used is said where every folder problem is said.
    print_pages_here = _resolve_print_settings_of_pages(content_root, course_dir)
    # A frame pasted from geogebra.org or phet.colorado.edu (#1207), ALWAYS:
    # replaced in the build's copy by the block that shows the site's own
    # copy, before any pass below reads the page's blocks. Not caught: a page
    # that could not be written would publish GeoGebra's adverts.
    pasted_frames.replace_in_the_builds_copy(content_root, skip=_is_media_name)
    # A 3D model named as a picture is, ![[phone-stand.stl]] (#691), ALWAYS:
    # its block, in the build's copy, for the pass below. Not caught, for the
    # same reason: a page it could not write would hold a broken embed.
    models.embeds_become_blocks_in_the_builds_copy(content_root, skip=_is_media_name)
    # Diagrams and graphs (#485 E1), ALWAYS: drawn and checked here, before
    # the checks, so a figure that cannot be drawn is said where every folder
    # problem is said.
    figures_here = _prepare_figures(content_root, output_dir, course_dir, full_rebuild,
                                    section_dir, config.get("excluded_items") or {})
    # GeoGebra sketches (#578), ALWAYS, for the same reason.
    geogebra_here = _prepare_geogebra(content_root, output_dir, course_dir, full_rebuild)
    # PhET simulations (#674), ALWAYS. The one pass here that can STOP a
    # build: a simulation a page shows that is neither kept nor downloadable
    # now (phetFences.stop). Before any check is said and before Quartz, so a
    # stopped build changes nothing.
    phet_here = _prepare_phet(content_root, output_dir, course_dir, config, course_code, section_number)
    if phet_here.get("stop"):
        _stop_for_phet(phet_here, course_code, section_number)
    downloaded_marker = phet.downloaded_line(phet_here, course_code, section_number)
    if downloaded_marker is not None:
        print(downloaded_marker)
    # Tunes (#679), ALWAYS, and the second pass that can STOP a build: a
    # sound a tune with Play needs that is neither kept nor downloadable now
    # (musicFences.stop). Before any check is said and before Quartz.
    music_here = _prepare_music(content_root, output_dir, course_dir, course_code, section_number)
    if music_here.get("stop"):
        _stop_for_music(music_here, course_code, section_number)
    downloaded_marker = music.downloaded_line(music_here, course_code, section_number)
    if downloaded_marker is not None:
        print(downloaded_marker)
    # 3D models (#691), ALWAYS. Never stops a build: nothing is downloaded.
    models_here = _prepare_models(content_root, output_dir)
    # Circuits (#487), ALWAYS.
    circuits_here = _prepare_circuits(content_root, output_dir)
    # Runnable code (#455), ALWAYS: which language engines this site carries.
    runner_pages_here = _count_runner_pages(content_root)
    # Runnable Swift (#493), ALWAYS: the programs the launcher compiled, into
    # the site, and each block without one said where every folder problem is.
    swift_here = _prepare_runnable_swift(content_root, output_dir, course_dir)
    # Self-check quizzes (#563), ALWAYS: the folder check, and the two files
    # the site reads.
    quiz_problems_here, quiz_places_here = _check_quizzes(content_root, output_dir)

    health_facts = {
        "coverage_wanted": coverage_wanted,
        "curriculum_found": bool(coverage_plan),
        "class_pages_found": taught_here is not None,
        "graded_folders_found": _has_graded_folders(
            content_root, graded_folders_here, graded_was_configured_here
        ),
        # The COURSE-level folder, not content/Media: that one is recreated on
        # every build a few hundred lines above, so checking it always passes.
        # What actually breaks is the folder it points AT.
        "media_target_exists": (course_dir / "Media").is_dir(),
        # What the course calls its class pages: a club reads "meeting" (#1031).
        "class_noun": config.get("class_noun"),
        # A front page whose settings could not be read is THERE — hidden,
        # not missing — so "has no front page" and its repair (which would
        # find the page and say "already put right") must not be offered for
        # it, even in the one case where its copy had to be removed to hide it.
        "section_index_exists": ((content_root / "index.md").exists()
                                 or _front_page_cannot_be_published(content_root)),
        # Anything by a map's name at this moment came from the teacher's own
        # notes: the build writes its own copy further down, so a page here now
        # is one that is about to be overwritten. The FIRST such title (primary
        # map first), or None — one finding names one page, which is enough
        # to send a teacher looking (#128).
        "hand_written_coverage_page": hand_written_coverage_page(content_root, coverage_plan),
        # Pages hidden because their settings could not be read (#246), by
        # their names in the course folder, and whether the front page is one.
        "unreadable_pages": _unreadable_page_facts(),
        "front_page_unreadable": _front_page_cannot_be_published(content_root),
        # Links on pages students can see that lead to pages they cannot
        # (#333). After the How I Teach sweep above, so a link to that page
        # resolves to nothing rather than to a hidden page.
        "links_into_hidden_pages": _links_into_hidden_pages(content_root),
        # Pages whose own PDF could not be used (#454, review S3).
        "print_pdf_problems": print_pages_here["problems"],
        # Diagrams and graphs that could not be drawn (#485 E1).
        "figure_problems": figures.health_finding_facts(figures_here),
        # Runnable Swift blocks with no program (#493).
        "swift_problems": swift_blocks.health_finding_facts(swift_here),
        "quiz_problems": quiz_problems_here,
        # GeoGebra sketches that cannot be shown (#578).
        "geogebra_problems": geogebra.health_finding_facts(geogebra_here),
        # PhET simulations that cannot be shown (#674).
        "phet_problems": phet.health_finding_facts(phet_here),
        # Problems with tunes (#679).
        "music_problems": music.health_finding_facts(music_here),
        # Problems with 3D models (#691).
        "model_problems": models.health_finding_facts(models_here),
        # Circuits that cannot be shown (#487).
        "circuit_problems": circuits.health_finding_facts(circuits_here),
    }
    if health_facts["front_page_unreadable"]:
        front_line = _front_page_line(content_root)
        near = f", near line {front_line}" if front_line is not None else ""
        # Its own line, because what it costs is not what any other hidden
        # page costs: the whole section's website, until it is fixed.
        print(f"🙈 The settings at the top of the front page of {course_code} Section "
              f"{section_number} could not be read{near}, so the website has no front "
              f"page until they are fixed, and it cannot be deployed.")
    site_health.announce_or_stay_quiet(health_facts, course_code, section_number)

    # Clear a last built site this build cannot replace — no front page, or
    # one hidden because its settings could not be read (#246).
    _clear_a_site_this_build_cannot_replace(health_facts, host_output_dir, course_code, section_number)

    # === Curriculum coverage heat map =========================================
    first_class_dt = _find_first_class_created(content_root)
    first_class_stamp = _format_created_timestamp_from_dt(first_class_dt) if first_class_dt else None

    maps_written = []
    if coverage_wanted:
        # The explanatory sections are a separate choice, and one that only
        # exists while the map does. One switch covers every map (#128).
        maps_written = build_curriculum_coverage(
                content_root, displayed_course_code(config, course_code),
                class_folders=class_folders_here,
                graded_folders=graded_folders_here,
                graded_was_configured=graded_was_configured_here,
                configured_folders=curriculum_folders_here,
                include_notes=bool(config.get("include_coverage_notes", True)),
                first_class_stamp=first_class_stamp,
                taught=taught_here)
        if maps_written:
            link_coverage_from_key_links(content_root, maps_written)
        announce_coverage_maps(maps_written, course_code, section_number)
    else:
        print("ℹ️ Curriculum Coverage page is switched off for this course.")
    set_backlinks_structural_pages(
        output_dir / "quartz" / "components" / "Backlinks.tsx", content_root,
        coverage_plan)
    set_backlinks_overall_children(
        output_dir / "quartz" / "components" / "Backlinks.tsx", content_root,
        coverage_plan)

    # === Post-pass — sync 'created' timestamps for non-class pages =============
    print("\n📆 Post-processing: syncing 'created' for non-class pages (sidebar, Key Links, Curriculum)...")
    if first_class_dt is None:
        print("ℹ️ No parseable class dates found in this section — leaving non-class pages unchanged.")
    else:
        updated, total = _sync_non_class_pages_created(content_root, first_class_dt)
        print(f"📆 Synced non-class pages 'created' → {first_class_stamp} for {updated} file(s) ({total} non-class file(s) in total).")
    # The front page and the pages a class brings take their CLASS's date
    # (#275, #276) — on every build, whichever way the class was published,
    # in the build's copy AND in the teacher's own files.
    # A course kept for reference is last year's, frozen on purpose: its site
    # copy is dated the same way, but its files are never rewritten
    # (`frozen_course`, worked out once before the front page was copied).
    dating = _date_pages_from_their_classes(content_root, section_number, write_back=not frozen_course,
                                            page_changes=page_changes)
    # A curriculum page none of those classes links to takes the first day of
    # class (ruling 190, #1118): after the classes, so a class's day is never
    # replaced, and before the links checklist reads the pages' dates.
    curriculum_dated = _date_curriculum_pages_no_class_brings(
        content_root, first_class_dt, dating["first_class_of"], curriculum_folders_here)
    print(f"📆 Dated {curriculum_dated} more curriculum page(s) to the first day of class.")
    # Not said of a front page hidden because its settings could not be read
    # (#246): only the build's hidden copy was dated, and the teacher's page
    # cannot be, so the sentence would describe a page nobody will see.
    if dating["front_page"] is not None and not health_facts["front_page_unreadable"]:
        print(f"📆 The front page now carries the date of the class it shows ({dating['front_page']}).")
    print(f"📆 Dated {dating['site_pages']} page(s) from the first class that links to them.")
    announce_dated_pages(dating, course_code, section_number, console=report_console(page_changes),
                         class_noun=config.get("class_noun"))
    # A preview the app starts wrote none of it: the whole report in its file
    # and one line naming it, for the app to make as one step (#899 U4d-5b1,
    # U4d-P1).
    if page_changes is not None:
        print_the_build_changes(page_changes, report_preflight_changes)
    # ===========================================================================

    # === The map Plantoir shows on the section's Coverage tab (#793) ==========
    # ALWAYS, and whatever coverage_wanted says (Russell's ruling, 2026-11-12):
    # the setting decides what students see, not the teacher's planning view.
    # After the How I Teach sweep, the #246 hiding and the clearing of a site
    # this build cannot replace; BEFORE the problems record below, so by the
    # PLANTOIR_PROBLEMS: line the map step has run. Not that it succeeded:
    # the map is this build's only when about.json's buildId is this build's
    # (coverageTab.mapOfThisBuild). After the date passes and the report, the
    # last to write a page of the course, so the record names every page this
    # build wrote (#811); a date changes nothing the map counts. Beside the site, never in content/ or
    # public/. Never fails the build.
    make_the_coverage_tab(
        host_output_dir, content_root, course_dir, course_code,
        displayed_course_code(config, course_code), section_number,
        _this_build_id, "deploy" if build_only else "preview", coverage_plan,
        class_folders_here, graded_folders_here, graded_was_configured_here,
        taught_here, config, coverage_wanted)
    # ==========================================================================

    # === #379: the links checklist ==============================================
    # AFTER the class and curriculum date passes, so a page a class links directly already carries
    # its class's date, and after the How I Teach sweep and the #246 hiding.
    # BEFORE the last one, `_date_the_pages_still_undated` (#1085 F2): that
    # pass gives an undated class page's copy a made-up day, which the offer
    # would read as the class's date and Publish would write into the
    # teacher's own page (fromTheLinksChecklist, noClassToDateFrom).
    # ALWAYS section: every existing folder picks it up on its next build.
    # Writes only the offer file; no page's visibility changes here.
    # The pages this build shows, read BEFORE the checklist's offer - which
    # writes only the offer file and changes no page's visibility, so the
    # list is the same either side of it - so the section's Problems record
    # (#717) can be written with it and its marker printed first: the alert
    # it raises then has the links checklist follow it (#379), as before.
    visible_places_here = _visible_places(content_root)
    # === #717: the section's record of its problems ============================
    # ALWAYS section, after every check and before Quartz (plan review, HIGH
    # 3): one row per problem, the previous record's site-said and deploy
    # rows carried, and ONE bounded PLANTOIR_PROBLEMS: line. Never fails the
    # build (section_problems.write_after_build).
    section_problems.write_after_build(
        host_output_dir, course_code, section_number, _this_build_id,
        "deploy" if build_only else "preview", health_facts, visible_places_here,
        config=config)
    _offer_the_links_checklist(content_root, course_dir, course_code, section_number,
                               frozen_course, _this_build_id,
                               declared_folders=curriculum_folders_here)
    # #1085 F2, last of the date passes: a page still undated takes the day
    # the teacher last changed it, in the build's copy only. After every
    # reader of the teacher's dates (the coverage maps, the dates written
    # back, the page-changes report, the page list and the links checklist);
    # My Progress below reads only the classes the class-date pass chose.
    still_undated = _date_the_pages_still_undated(content_root)
    if still_undated:
        print(f"📆 Dated {still_undated} page(s) with no date of their own from when they were last changed.")
    # ===========================================================================

    # === #545: My Progress =======================================================
    # AFTER the page list the app reads (visible_places_here), so the page is
    # never listed as one of the teacher's, and after every pass that reads
    # links - both date passes, the coverage map, the links checklist - so
    # none of them ever meets it (the content folder is made afresh on every
    # build). The groups come from the date pass just above: one claim rule.
    my_progress_slug = _prepare_my_progress(content_root, output_dir, config, section_number,
                                            course_code, dating, first_class_stamp)
    # ===========================================================================

    # Copy course config into output root (back-compat)
    _write_the_build_settings(output_dir / "course_config.json", build_settings)
    print("✅ Copied course_config.json to output directory (root copy)")

    # Update Quartz layout & footer
    quartz_layout_ts = output_dir / "quartz.layout.ts"
    quartz_footer_tsx = output_dir / "quartz/components/Footer.tsx"
    stop_unless_the_sidebar_hides(quartz_layout_ts)

    update_quartz_layout(quartz_layout_ts, names_the_sidebar_hides(
        hidden_list, [item["title"] for item in maps_written]))  # ensure omit is present and updated
    
    # honor expandOnFolderClick from course_config.json
    expand_on_name = bool(config.get("expandOnFolderClick", False))
    patch_folder_click_behavior(quartz_layout_ts, expand_on_name)
    
    footer_html = config.get("footer_html", "")
    inject_custom_footer_components(quartz_layout_ts, quartz_footer_tsx, footer_html)
    # #901, ALWAYS: what the site's emitter reads besides the pages - the files
    # always carried, the footer's addresses, the places that hold an address
    # and how a carried file is followed (siteFiles.sideFile).
    global _side_file_written
    try:
        site_files.write_side_file(output_dir / "quartz", footer_html)
        _side_file_written = True
    except OSError as error:
        _side_file_written = False
        print(f"⚠️  {site_files.rules('words', 'sideFileNotWritten')} ({error})")

    # Update page title (now with per-section emoji and optional section marker)
    config_path = output_dir / "quartz.config.ts"
    page_emoji = resolve_section_emoji(config, section_number)
    # The code a TEACHER reads, which is not always the folder name.
    #
    # `course_code` here is the LAUNCHER's argument — the folder — and every
    # path in this build is rightly built from it. The title is not a path. A
    # course kept for reference lives in `ICS4U-2025` and its settings say
    # `ICS4U`, deliberately (contracts/shared-rules.json -> referenceCourses.
    # identity), and the teacher reads the second one everywhere. Measured on
    # a real imported course: the preview header said "ICS4U-2025 S1".
    #
    # It matters for the GRADE LABEL too, and more quietly: `get_grade_label`
    # reads the fourth character, so a suffix that shifts that position gives
    # a wrong grade. `ICS4U-2025` happens to survive it; `MADW-09-2025` does
    # not.
    header_label = resolve_header_label(config, displayed_course_code(config, course_code))
    update_page_title(config_path, header_label, section_number, page_emoji, show_marker)
    patch_default_date_type(config_path)

    # --- ADD: PATCH LOCALE in quartz.config.ts based on course_config.json ----
    locale_code = (config.get("locale") or "en-US").strip() or "en-US"
    patch_quartz_locale(config_path, locale_code)
    # --------------------------------------------------------------------------

    # --- ADD: PATCH baseUrl in quartz.config.ts based on section deploy domain ---
    section_domain = resolve_section_domain(course_dir, config, section_number)
    patch_quartz_base_url(config_path, section_domain)
    # --------------------------------------------------------------------------

    # #594, ALWAYS: no page-view counter on any site (Quartz's default
    # plausible one was never set up by anybody). In the ALWAYS section so a
    # folder whose workspace was copied before the fix stops sending too.
    patch_quartz_analytics_off(config_path)

    # Printing (#454), ALWAYS: the print engine only when a page students can
    # see asks for it, the corners and words from this course's settings, and
    # the three edits that put the Print button on the page. After every other
    # edit to quartz.layout.ts above, so nothing rewrites the wrapped line.
    # A graph's engine rides the same gate (#485 E1): its count comes from the
    # figures pass, not from a page setting.
    # Runnable code's engines ride it too (#455), each with its overlay from
    # support/gated, and the site is told which engines it carries, so a block
    # the build did not count stays plain code with a `plantoir: error:` line
    # rather than a Run button that can never work (codeRunnerBlocks.siteDisagrees).
    gated_counts = dict(print_pages_here["counts"])
    gated_counts.update(figures_here["counts"])
    gated_counts.update(geogebra_here["counts"])
    gated_counts.update(models_here["counts"])
    gated_counts.update(circuits_here["counts"])
    gated_counts.update(runner_pages_here)
    # Mermaid (#566): only a site with a diagram students can see carries it.
    def say_diagrams(what, reason):
        announce_diagrams(course_code, section_number, what, reason)

    gated_counts.update(_mermaid_for_the_gate(content_root, mermaid_not_served, report=say_diagrams))
    gated_outcome = page_features.install_gated_assets(
        output_dir, gated_counts, report=lambda engine, reason: say_diagrams("notCopied", reason))
    carried_runner_engines = set()
    for engine in runner_pages_here:
        if gated_outcome.get(engine, {}).get("installed"):
            carried_runner_engines.add(engine)
    try:
        page_features.write_runner_words(output_dir, carried_runner_engines)
    except OSError as error:
        print(f"⚠️ Could not set up the code students run: {error}")
    # The words of a picture opened larger over the page (#1060), ALWAYS: the
    # page's script bundles them.
    try:
        page_features.write_picture_enlarger_words(output_dir)
    except OSError as error:
        print(f"⚠️ Could not set up enlarging a picture: {error}")
    # What the site's emitter needs to say a block it shows as plain code as a
    # folder problem (#567), ALWAYS, beside the runner's words.
    _write_site_said(output_dir, content_root, course_code, section_number, swift_here,
                     quiz_places_here,
                     problems={"file": str(section_problems.record_path(host_output_dir)),
                               "buildId": _this_build_id})
    # KaTeX from the site itself (#494), ALWAYS and on every site: the
    # stylesheet, copy-tex and the woff2 faces the maths is set in.
    install_katex_assets(output_dir)
    # The site's own fonts (#566), ALWAYS: no page asks Google for one.
    install_site_fonts(output_dir, config_path, course_dir)
    try:
        print_settings.write(output_dir, config, displayed_course_code(config, course_code))
    except Exception as error:
        # A stale contract (an older image, a native run pointed at an old
        # copy) must not stop a build over the corners of a handout.
        print(f"⚠️ Could not set up the printed page's corners: {error}")
    wire_quartz_additions(output_dir)
    # My Progress (#545) directly under the class folder in the sidebar.
    pin_my_progress_in_sidebar(explorer_inline, my_progress_slug,
                               [_quartz_segment_slug(name) for name in class_folders_here])

    # Ensure patched Head.tsx is present in output_dir so social cards never point to quartz.jzhao.xyz
    head_src = toolchain_paths.QUARTZ_DIR / "quartz" / "components" / "Head.tsx"
    head_dst = output_dir / "quartz" / "components" / "Head.tsx"
    if head_src.is_file() and head_dst.parent.is_dir():
        try:
            shutil.copy2(head_src, head_dst)
        except Exception as e:
            print(f"⚠️ Could not copy patched Head.tsx: {e}")

    # Apply per-section colour scheme, if configured
    color_map = config.get("color_schemes", {})
    section_key = f"section{section_number}"
    chosen_scheme_id = color_map.get(section_key)
    if chosen_scheme_id:
        schemes = load_colour_schemes()
        scheme = find_scheme_by_id(schemes, chosen_scheme_id)
        if scheme and "colors" in scheme:
            apply_color_scheme_to_quartz_config(config_path, scheme["colors"])
            print(f"🎨 Applied colour scheme for {section_key}: {scheme.get('name', chosen_scheme_id)}")
        else:
            print(f"⚠️ Scheme '{chosen_scheme_id}' not found or missing 'colors' — leaving default Quartz colors.")
    else:
        print(f"ℹ️ No colour scheme selected for {section_key} — leaving default Quartz colors.")

    # Toggle CustomOgImages emitter
    if config_path.exists():
        toggle_custom_og_images(str(config_path), include_social_media_previews)
    else:
        print("Warning: quartz.config.ts not found to toggle CustomOgImages")

    # ---- Social sharing card -------------------------------------------
    # Drawn fresh on every build, so changes to the course name, scheme,
    # fonts, emoji, or marker setting always reach the card. Written over
    # Quartz's default og-image, which the site's head already links —
    # and never allowed to fail a build: a site without a custom card
    # still has the stock one.
    try:
        import social_card
        card_path = output_dir / "quartz" / "static" / "og-image.png"
        social_card.generate_card(
            course_config=config,
            section_number=section_number,
            output_path=card_path,
        )
        print(f"🖼️  Social sharing card drawn for {section_key}.")
    except Exception as e:
        print(f"⚠️ Could not draw the social sharing card: {e}")

    ensure_node_dependencies(output_dir, force_npm_install)

    # ===========================
    # Build or Preview (server?)
    # ===========================
    # The scaffold's own CLI by ABSOLUTE path: `npx quartz` resolves the
    # CLI from the npm registry (a project's own bin is never linked into
    # its node_modules/.bin), which needs network and floats the version.
    # The absolute path also puts the section's work dir on the serve
    # process's command line - what the native stop matches on.
    # node_environment adds `--disable-warning=DEP0040` to NODE_OPTIONS, so
    # Quartz on Node 22 does not print its punycode deprecation into the
    # teacher's console (#640; toolchain_paths says why only that one).
    env = toolchain_paths.node_environment(os.environ)
    env.setdefault("TZ", "UTC")
    env.setdefault("SOURCE_DATE_EPOCH", "1704067200")  # 2024-01-01T00:00:00Z

    # #518: which file each page came from, for Open in Obsidian. Here, the
    # last moment before Quartz reads the content, so no later pass can add
    # or remove a page the list does not know about - and before the branch,
    # because a preview needs it as much as a publish.
    _write_page_sources(host_output_dir, content_root, course_dir, course_code,
                        section_number, _this_build_id)

    if build_only:
        # A preview for THIS section may still be serving, and it does not stop
        # when the launcher that started it is killed: the Python and the node
        # server both live inside the container, and `_start_public_sync_watcher`
        # keeps mirroring the SERVE build to the host every second. A build for
        # publishing that runs alongside one is therefore overwritten within a
        # second of finishing — the production pages land on the host and the
        # preview's pages replace them, so what gets published is the preview,
        # live-reload client and all.
        #
        # The APP never meets this, because publishing stops an active preview
        # first. From the command line nothing did, and `deploy.sh`'s own
        # rebuild-before-publishing lost this race every time. Stopping the
        # preview here fixes it for every caller at once, and matches what the
        # app already does rather than inventing a second rule.
        #
        # Matched by this section's OWN BUILD DIRECTORY, never by port.
        #
        # The first version of this killed `port`, and `port` is 8081 for every
        # build-only run: `preview.sh` defaults it and the app's deploy passes
        # no `--port` at all. So it killed whatever was serving on 8081 — the
        # first section to have started previewing in this working folder,
        # which is usually a DIFFERENT section from the one being published.
        # Previewing section 1 while publishing section 2 took section 1's
        # preview down, in the exact multi-section workflow the app is built
        # around. Measured 2026-09-05 by doing it: "Killed existing process on
        # port 8081", and section 1 stopped answering.
        #
        # The section's build directory is on the serve process's command line
        # (the launcher runs the scaffold's CLI by absolute path, which is why
        # it is there), so it identifies exactly one preview and cannot collide
        # with another. The trailing separator matters: without it `section1`
        # would also match `section10`.
        #
        # The preview that was serving when this build began was stopped
        # before the first write, above. This is for one started since.
        stop_preview_serving(output_dir)

        # Static build ONLY (single build)
        print("\n🏗️  Building static site with Quartz → public/")
        safe_clean_public_dir(output_dir / "public")
        _forget_the_done_marker(output_dir)
        site_files.forget_the_follow_limit(output_dir)
        try:
            subprocess.run(["node", str(output_dir / "quartz" / "bootstrap-cli.mjs"), "build", "--concurrency", "1"], cwd=output_dir, env=env, check=True)
        except subprocess.CalledProcessError:
            _stop_if_the_follow_limit_was_reached(output_dir, course_code, section_number, "deploy")
            raise

        public_dir = output_dir / "public"
        if not public_dir.exists():
            print("❌ Quartz build did not emit a 'public' directory — cannot deploy.")
            sys.exit(1)
        # "Static build complete" used to be printed either way. It is the
        # sentence that sent teachers round in a circle: the build said it had
        # finished, `deploy` then said "Built site not found — build first",
        # and they had just built. A build that produced nothing publishable
        # now says so and FAILS, so a publish stops at the build with the
        # reason in front of it instead of at the step that cannot know why.
        if _check_mirror_and_mark(output_dir, host_output_dir, course_code, section_number):
            # Only now, with the site built and mirrored (#379, finding 11).
            _write_visible_places(host_output_dir, visible_places_here, _this_build_id,
                                  course_code, section_number)
            print("✅ Static build complete.")
        else:
            for line in _nothing_to_publish(course_code, section_number, health_facts,
                                            _front_page_line(content_root)):
                print(line)
            sys.exit(1)
    else:
        # Preview mode (default): do NOT pre-build. Build+serve once.
        # Quartz's dev server opens TWO ports: the site, and a live-reload
        # websocket (default 3001). Both must be per-preview or two serves
        # collide on the websocket even with distinct site ports.
        ws_port = port + 1000
        kill_existing_quartz(port)
        kill_existing_quartz(ws_port)
        if os.name == "nt":
            # Natively, ports are HOST-GLOBAL and the launcher's probe ran
            # minutes ago, before the build - two folders building at once
            # both get told 8081 and the loser dies on EADDRINUSE. Probe
            # again here, moments before the bind, walking the same
            # 10-apart blocks; the app follows the LAST announced address,
            # so the re-announcement below is the one that counts. (In the
            # container the port is a fixed mapping - never walk it there.)
            import socket

            def _port_is_free(candidate: int) -> bool:
                # BOTH the wildcard and loopback, because the native Quartz
                # binds 127.0.0.1 (fetch-runtime.ps1's patch) and Windows lets
                # a wildcard bind sit beside another socket's specific
                # 127.0.0.1 listener: measured 2026-09-30 (GitHub #319,
                # Windows 11 25H2 build 26200), a bind to ("", 8471)
                # SUCCEEDED while a 127.0.0.1:8471 listener was up, so this
                # probe alone called a taken port free. The loopback bind
                # fails there (WSAEADDRINUSE); the wildcard one still catches
                # a 0.0.0.0 listener (135, measured) and a SYSTEM one (445).
                for address in ("", "127.0.0.1"):
                    try:
                        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as probe:
                            probe.bind((address, candidate))
                    except OSError:
                        return False
                return True

            candidate = first_free_preview_port(port, _port_is_free)
            if candidate != port:
                print(f"Port {port} is busy with another preview; using {candidate} instead.")
                port = candidate
                ws_port = port + 1000
            print(f"Preview will be available at: http://localhost:{port}/")
        print(f"\n🚀 Launching Quartz preview on http://localhost:{port}\n")
        safe_clean_public_dir(output_dir / "public")
        _forget_the_done_marker(output_dir)
        site_files.forget_the_follow_limit(output_dir)
        # #901: the check runs once the build says it has finished, on the
        # site the server serves, before the first mirror. A build.ts that
        # could not be given the done marker skips it (said once).
        def is_serving():
            return _the_preview_answers(port)

        def say_it_landed():
            _say_the_site_has_landed(course_code, section_number)

        if emit_done_wired:
            def _check_this_preview():
                _check_the_site_files(output_dir, host_output_dir, course_code, section_number, "preview")
            _start_public_sync_watcher(output_dir, host_output_dir, _check_this_preview,
                                       is_serving=is_serving, when_landed=say_it_landed)
        else:
            print("plantoir: error: " + str(site_files.rules("words", "previewNotChecked", optional=True)
                                            or "this preview's files were not checked."))
            _start_public_sync_watcher(output_dir, host_output_dir,
                                       is_serving=is_serving, when_landed=say_it_landed)
        try:
            subprocess.run(["node", str(output_dir / "quartz" / "bootstrap-cli.mjs"), "build", "--concurrency", "1", "--serve", "--port", str(port), "--wsPort", str(ws_port)], cwd=output_dir, env=env, check=True)
        except subprocess.CalledProcessError:
            _stop_if_the_follow_limit_was_reached(output_dir, course_code, section_number, "preview")
            raise

# How many 10-apart blocks a preview's port is walked through before giving
# up — the same forty the launchers walk (contracts/app-rules.json ->
# previewPorts.hostBlockCount, pinned against this by
# scripts/test_port_blocks.py). Counted from the REQUESTED port, not from
# 8081, because the requested port can be any of 8081-8084. It was six
# (`range(port, port + 60, 10)`) until GitHub #280, the same fixed ceiling
# the launchers had.
PREVIEW_HOST_BLOCK_COUNT = 40
PREVIEW_HOST_BLOCK_STEP = 10


def first_free_preview_port(port: int, is_free) -> int:
    """The first port at or above `port`, stepping by ten through forty
    blocks, whose site port and websocket port (+1000) `is_free` says are
    both free — or `port` itself when none is, which is what the old walk
    fell back to as well (the bind then fails loudly rather than a preview
    being announced somewhere nobody asked for).

    Only Windows runs this: natively, ports are host-global and the
    launcher's probe ran minutes before the bind. In the container the port
    is a fixed mapping and is never walked."""
    last = port + (PREVIEW_HOST_BLOCK_COUNT - 1) * PREVIEW_HOST_BLOCK_STEP
    candidate = port
    while candidate <= last:
        if is_free(candidate) and is_free(candidate + 1000):
            return candidate
        candidate += PREVIEW_HOST_BLOCK_STEP
    return port


def main():
    parser = argparse.ArgumentParser(description="Build Quartz site for a course section (preview by default; use --build-only for a static build without preview).")
    parser.add_argument("--course", required=True, help="Course code (e.g., ICS3U)")
    parser.add_argument("--section", required=True, type=int, help="Timetable section number (e.g., 1, 3, 4)")
    parser.add_argument("--include-social-media-previews", action="store_true", help="Enable social media preview images via CustomOgImages emitter")
    parser.add_argument("--force-npm-install", action="store_true", help="Force npm install even if dependencies are present")
    parser.add_argument("--full-rebuild", action="store_true", help="Clear the full output folder and re-copy Quartz scaffold")
    # NEW: default is preview; this flag switches to a plain static build
    parser.add_argument("--build-only", action="store_true", help="Build the static site only (no preview server)")
    parser.add_argument("--port", type=int, default=8081, help="Port for the preview server (default 8081)")
    # #899 U4d-4, U4d-P1: the build writes nothing inside the course; it
    # writes its whole report to FILE and prints one PLANTOIR_PREFLIGHT_CHANGES:
    # line naming the file's SHA-256; the app makes the changes as a step.
    # Passed only by preview.sh when the Mac app asks for it.
    parser.add_argument("--report-preflight-changes", metavar="FILE", default=None,
                        help="Write no settings change, folder note or date; write what would change to FILE instead")
    parser.add_argument("--host-os", choices=["windows","mac","linux","unknown"], default="unknown", help="Host OS passed by preview.sh/preview.ps1")
    args = parser.parse_args()
    _HOST_OS = getattr(args, 'host_os', 'unknown')

    try:
        build_section_site(
            course_code=args.course,
            section_number=args.section,
            include_social_media_previews=args.include_social_media_previews,
            force_npm_install=args.force_npm_install,
            full_rebuild=args.full_rebuild,
            build_only=args.build_only,
            port=args.port,
            report_preflight_changes=args.report_preflight_changes,
            host_os=args.host_os,
        )
    except KeyboardInterrupt:
        # Stop in the app (the ^C it types into the console) and Ctrl-C at a
        # terminal arrive here. Stopping is an ordinary thing to do, not a
        # crash, so leave WITHOUT a traceback — it used to print twenty-odd
        # lines of Python internals into the console and the problem report
        # (GitHub #223). Exit 130, the status a shell gives a program
        # interrupted this way, so every reader of the exit status sees what it
        # saw before. NOT 0: deploy.py runs this build with check=True, and a
        # Stop during a publish's rebuild must not read as a finished build
        # that is then uploaded. Print nothing: the app already says the task
        # was stopped. subprocess.run has already killed its child (node) by
        # the time the interrupt reaches here.
        sys.exit(130)

if __name__ == "__main__":
    main()
