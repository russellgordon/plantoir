#!/usr/bin/env python3
import argparse
import datetime as dt
import io
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import urllib.request
import urllib.error
import urllib.parse
import hashlib
import unicodedata
from zoneinfo import ZoneInfo
from pathlib import Path

# The embeddable Python used by the native Windows runtime replaces
# sys.path wholesale (python311._pth), so the script's own folder must
# be added by hand before sibling imports. Harmless everywhere else.
import sys as _sys
_sys.path.insert(0, str(Path(__file__).resolve().parent))
import toolchain_paths
import custom_domains
import reference_course
import contracts
import github_pages
import https_trust
import isolation_headers
import machine_line
import netlify_paths
import section_problems
from collections import Counter

# ---- Host OS signaling & example command helper -----------------------------
_HOST_OS = "unknown"

# ---- Publishing with nobody there to answer a question ----------------------
#
# A publish a teacher set to happen on its own runs at half six in the morning
# with the app closed. Every question below is therefore a question NOBODY will
# answer, and until --non-interactive existed there were two ways that ended,
# both bad and both measured:
#
#   * stdin IS a terminal -> input() blocks, forever. Two harness runs left a
#     powershell.exe and its python.exe child waiting at the site-name prompt
#     for 45 minutes. The teacher's site is simply not updated in the morning,
#     and nothing says why.
#   * stdin is NOT a terminal -> prompt() returns its DEFAULT silently. The
#     site is created at whatever address the default suggests, and a name
#     conflict auto-suffixes. The teacher's site is published to an address
#     nobody chose, and on a machine with no saved surname the address has no
#     surname in it either.
#
# So under this flag every question REFUSES instead. Exit code 3 means "a
# question went unanswered" and nothing else; the caller reads it and tells the
# teacher which section needs one answer before it can publish on its own.
# Nothing changes when the flag is absent: a teacher at a keyboard gets every
# prompt they got before.
NON_INTERACTIVE = False

#: The exit code that means "I had to ask something and there was nobody there".
#: Distinct from 1 so a caller can tell it from an ordinary failure. Checked
#: against every other exit in this file (all 1) and against both launchers.
NEEDS_AN_ANSWER = 3

def refuse_to_ask(question: str, what_to_do: str) -> None:
    """Say what could not be asked, and stop. Never returns."""
    print()
    print("This deploy was set to happen on its own, so nobody is here to answer:")
    print(f"   {question}")
    print(f" {what_to_do}")
    print(" Nothing was deployed.")
    sys.exit(NEEDS_AN_ANSWER)

def _is_windows(host_os: str) -> bool:
    return (host_os or "").lower() == "windows"

def _cmd_example(script_base: str, course, section, host_os: str) -> str:
    return (f".\\{script_base}.bat {course} {section}") if _is_windows(host_os) else (f"./{script_base}.sh {course} {section}")
# ----------------------------------------------------------------------------

# ---------- Rate-limit helpers (NEW) ----------
def _parse_http_date(s: str) -> dt.datetime | None:
    """Parse an RFC1123 HTTP-date string to a timezone-aware UTC datetime."""
    try:
        # Example: 'Wed, 21 Oct 2015 07:28:00 GMT'
        return dt.datetime.strptime(s, "%a, %d %b %Y %H:%M:%S GMT").replace(tzinfo=dt.timezone.utc)
    except Exception:
        return None

def _format_rate_limit_guidance(headers) -> str:
    """
    Build minimal guidance from rate-limit headers for user-facing output.
    Shows only:
      - the current local time, and
      - "Window resets at ..." (derived from X-RateLimit-Reset)
    Omits Retry-After and limit/remaining to avoid confusing or vendor-specific values.
    """
    try:
        greset = headers.get("X-RateLimit-Reset")

        # Determine local timezone from script context; fallback to UTC.
        try:
            local_tz = TZ  # set by parse_host_tz()
        except NameError:
            try:
                local_tz = parse_host_tz()
            except Exception:
                import datetime as _dt
                local_tz = _dt.timezone.utc

        import datetime as _dt
        now_local = _dt.datetime.now(_dt.timezone.utc).astimezone(local_tz)
        lines = [f"Now: {now_local.strftime('%Y-%m-%d %H:%M:%S %Z')}"]

        # Parse X-RateLimit-Reset: epoch seconds or HTTP-date
        reset_dt = None
        if greset:
            try:
                reset_dt = _dt.datetime.fromtimestamp(int(greset), tz=_dt.timezone.utc)
            except Exception:
                reset_dt = _parse_http_date(greset)

        if reset_dt is not None:
            reset_dt_local = reset_dt.astimezone(local_tz)
            secs = max(0, int((reset_dt - _dt.datetime.now(_dt.timezone.utc)).total_seconds()))
            lines.append(f"Window resets at: {reset_dt_local.strftime('%Y-%m-%d %H:%M:%S %Z')} (in ~{secs}s).")

        return "\n".join(lines)
    except Exception:
        return ""

def sanitize_netlify_name(name: str) -> str:
    """
    Produce a Netlify-safe subdomain from a repo or site name.
    Lowercase, convert spaces/underscores to hyphens, and strip invalid chars.
    """
    name = name.lower().replace(" ", "-").replace("_", "-")
    name = re.sub(r"[^a-z0-9-]", "-", name)
    # collapse repeated dashes and strip from ends
    name = re.sub(r"-{2,}", "-", name).strip("-")
    return name or "site"

def fold_accents(text: str) -> str:
    """Accented letters as their plain form: 'Théâtre' becomes 'Theatre'."""
    decomposed = unicodedata.normalize("NFKD", text)
    return "".join(ch for ch in decomposed if not unicodedata.combining(ch))

def tidy_typed_site_name(typed: str, suggestion: str) -> str:
    """
    The site name to send for what a teacher typed, or the suggestion when
    nothing in it can be used (#918). Asked before sanitize_netlify_name,
    which answers "site" for an empty name and so never lets a caller see one.
    Accents are folded as they are in a surname, so 'Théâtre-10' becomes
    'theatre-10' and not 'th-tre-10'.
    """
    plain = fold_accents(typed)
    if not re.search(r"[a-z0-9]", plain.lower()):
        return suggestion
    return sanitize_netlify_name(plain)

def clean_base_url(val: str | None) -> str:
    """Normalize a domain/baseUrl: strip http(s):// scheme, whitespace, and trailing slashes."""
    if not val:
        return ""
    val = val.strip()
    val = re.sub(r"^https?://", "", val, flags=re.IGNORECASE)
    val = val.rstrip("/")
    return val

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

# Where this deploy's own rebuild writes its report, or None. Set once, by
# main(), from --report-preflight-changes: Plantoir names the file, and makes
# what the build would have changed in the course part of the deploy's one
# step, so Undo Deploy takes it back too (#1097). A deploy typed at a command
# line names none, and its rebuild writes in the course as before.
_REPORT_PREFLIGHT_CHANGES = None


# The tokens a deploy is given, on this process only. The build it starts runs
# Quartz and its packages, needs none of them, and is given none.
TOKENS_THE_BUILD_IS_NEVER_GIVEN = ("GITHUB_PAGES_TOKEN", "NETLIFY_AUTH_TOKEN", "CLOUDFLARE_API_TOKEN")


def rebuild_for_production(course_code: str, section: str, host_os: str, base_url: str = ""):
    """
    Rebuild the section site for production using build_site.py --build-only.
    Stages the build workspace on container-internal ext4 storage (/tmp/quartz-builds),
    syncs public/ to host courses/<COURSE>/.merged_output/section<N>/public,
    and ensures all live site domains and OpenGraph metadata are up to date.

    `base_url`, when given, is the address of the destination this deploy is
    for, and the build bakes it in (build_site.DEPLOY_BASE_URL_VARIABLE, set
    on that one build only). Without it the build resolved the address from
    the course's records again, so a rebuild "for the address" could come out
    with the same wrong one, and every deploy then rebuilt for it (#799).
    """
    print(" Rebuilding site for production…")
    build_script = toolchain_paths.SCRIPTS_DIR / "build_site.py"
    if not build_script.exists():
        build_script = Path(__file__).parent / "build_site.py"

    cmd = [
        sys.executable,
        str(build_script),
        f"--course={course_code}",
        f"--section={section}",
        "--build-only",
        f"--host-os={host_os}",
    ]
    if _REPORT_PREFLIGHT_CHANGES:
        cmd += ["--report-preflight-changes", _REPORT_PREFLIGHT_CHANGES]
    environment = dict(os.environ)
    for token in TOKENS_THE_BUILD_IS_NEVER_GIVEN:
        environment.pop(token, None)
    if base_url:
        environment[DEPLOY_BASE_URL_VARIABLE] = base_url
    try:
        subprocess.run(cmd, check=True, env=environment)
        print("✅ Production build complete.")
    except (subprocess.CalledProcessError, OSError) as e:
        if build_was_stopped_by_the_teacher(e):
            # A Cancel reaches the build and this program together. Usually
            # this program is still waiting on the build and hears it first,
            # as a KeyboardInterrupt that run_until_stopped() turns into 130.
            # When the build finishes leaving first, the same Cancel arrives
            # here instead — and must not read as a failed build (GitHub #259).
            sys.exit(130)
        print(f"❌ Production rebuild failed: {e}")
        sys.exit(1)


# How a program this one started reports that the same Cancel stopped it:
# 130 when it leaves quietly (build_site.py since #223), -2 when the
# interrupt killed it outright (the negative of SIGINT), and 0xC000013A
# (STATUS_CONTROL_C_EXIT) for a program killed by Ctrl-C on Windows.
STATUSES_OF_A_PROGRAM_STOPPED_BY_A_CANCEL = (130, -2, 0xC000013A)


def build_was_stopped_by_the_teacher(error) -> bool:
    """True when the rebuild ended because of an interrupt rather than a fault."""
    if not isinstance(error, subprocess.CalledProcessError):
        return False
    return error.returncode in STATUSES_OF_A_PROGRAM_STOPPED_BY_A_CANCEL

# What a deploy says when it builds a site again because an earlier version
# of Plantoir built it (#746). Plain words, rule 1; deploy.sh says the same.
SAY_BUILT_BY_AN_EARLIER_VERSION = (
    " Plantoir has been updated since this site was built, so it is building it "
    "again before it is deployed…"
)

# What a deploy says when something in the course changed after the build
# that made the site started (#768), or when that build is dated later than
# now. deploy.sh says the same, word for word.
SAY_SOMETHING_CHANGED_SINCE_THE_BUILD = (
    " Something in this course has changed since its site was last built, "
    "so the site is being built again before it is deployed…"
)
SAY_THE_BUILD_IS_DATED_LATER_THAN_NOW = (
    " This site's last build is dated later than now, so this computer's clock "
    "has changed since and the site is being built again before it is deployed…"
)

# Set by deploy.sh on the docker exec that runs this script, once it has asked
# the pages question itself on the host (#768). In the container that answer
# would read the course over the mount with a SECOND clock, the VM's, which can
# fall behind the Mac's after a sleep, so the backstop is skipped rather than
# allowed to disagree. Windows' deploy.ps1 never sets it, so there this script
# is the one that asks.
PAGES_ALREADY_ASKED_VARIABLE = "PLANTOIR_PAGES_ALREADY_ASKED"

# The address this deploy's own rebuild is for, set on that build only: build_site.py's
# DEPLOY_BASE_URL_VARIABLE, the same name (test_build_site_domain_resolution pins the two).
# Without it a rebuild for the address could resolve the same wrong one again (#799).
DEPLOY_BASE_URL_VARIABLE = "PLANTOIR_DEPLOY_BASE_URL"


def leg_custom_domain(course_dir: Path, section, leg_type: str) -> str:
    """The teacher's own domain for THIS destination of the section, or "".

    contracts/file-formats.json -> custom_domains: keyed by destination type
    (`netlify`, `cloudflare_pages`), a domain meant for one destination never
    applied to another; the OLDER bare-string shape is the primary
    destination's (`deploy_target`, Netlify when absent) and no other's.
    Neither service's own record carries it reliably: Cloudflare's project
    `subdomain` is always `<project>.pages.dev`, and Netlify's `ssl_url` is the
    custom domain only once it is attached on Netlify's side, so the address a
    leg is built for is this one when it is set (#799's third review, H1:
    otherwise every rebuild baked the service's own host and the sharing
    cards, sitemap and feed dropped the teacher's domain).

    The rule itself is custom_domains.for_destination, the one Python reader
    of the key (file-formats.json -> customDomainReading, #904), which
    build_site.py asks for the primary. This kept its own copy when #799 and
    #904 were written side by side; at their join the two differed on 4 of 24
    shapes (the Fable sweep of the deploy-freshness batch), so it asks the
    shared reader instead of keeping a second body that agrees by accident."""
    try:
        config = json.loads((Path(course_dir) / "course_config.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return ""
    if not isinstance(config, dict):
        return ""
    return clean_base_url(custom_domains.for_destination(config, section, leg_type))


def is_the_same_address(first: str | None, second: str | None) -> bool:
    """
    Whether two cleaned addresses name one place. A host name ignores case
    and the path after it does not. A Netlify site made before #918 can have
    a capital in its saved record, which a build outside a deploy uses, while
    Netlify answers in lower case: compared letter for letter, the deploy
    after every such build rebuilt the site for nothing.
    """
    if first is None or second is None:
        return first == second
    first_host, _, first_path = first.partition("/")
    second_host, _, second_path = second.partition("/")
    return first_host.lower() == second_host.lower() and first_path == second_path


def ensure_base_url_and_rebuild(section_dir: Path, target_domain: str, course_code: str, section: str, host_os: str):
    """
    If quartz.config.ts in internal build dir has a baseUrl that does not match target_domain,
    rebuild for production using build_site.py so OpenGraph and Twitter meta tags reflect
    the deployed site domain. Otherwise rebuild if an earlier version of Plantoir built
    the site (#746, its `.built-with-toolchain` stamp), or if anything in the course
    changed since the build that made it started (#768) - at most one rebuild either way.
    """
    clean_target = clean_base_url(target_domain)

    # The build's own folder, where build_site.py writes it: WORK_DIR, which is
    # /tmp/quartz-builds in the container and builds\<id>\work on Windows
    # (#768). A literal /tmp path never matched on Windows, so every Netlify
    # and Cloudflare deploy there rebuilt.
    internal_dir = toolchain_paths.WORK_DIR / course_code / f"section{section}"
    config_paths = [p / "quartz.config.ts" for p in [section_dir, internal_dir] if (p / "quartz.config.ts").is_file()]

    needs_rebuild = False
    if not clean_target:
        # No address to compare with: only the toolchain question below.
        pass
    elif not config_paths:
        needs_rebuild = True
    else:
        for config_path in config_paths:
            try:
                src = config_path.read_text(encoding="utf-8")
                m = re.search(r'baseUrl\s*:\s*(["\'])([^"\']*)(\1)', src)
                current_val = m.group(2) if m else None
                if not is_the_same_address(current_val, clean_target):
                    needs_rebuild = True
                    break
            except Exception:
                needs_rebuild = True
                break

    if needs_rebuild:
        print(f" Updating Quartz baseUrl to '{clean_target}' and rebuilding for production…")
        rebuild_for_production(course_code, section, host_os, clean_target)
        return
    reason = why_this_deploy_builds_first(course_code, section_dir)
    if reason == toolchain_paths.REASON_TOOLCHAIN:
        # #746: the pages had not changed, so nothing else asked for a build,
        # and the site was the one an older Plantoir built - 1.9.1's
        # stylesheet never reached a site redeployed under it. Here, at the
        # one place both destinations decide whether to rebuild, so a deploy
        # builds at most once.
        print(SAY_BUILT_BY_AN_EARLIER_VERSION)
        rebuild_for_production(course_code, section, host_os, clean_target)
    elif reason == toolchain_paths.REASON_PREVIEW:
        # main() has rebuilt a preview's site already; this is the backstop.
        print(" Preview build detected (live-reload client) — rebuilding for production…")
        rebuild_for_production(course_code, section, host_os, clean_target)
    elif reason == toolchain_paths.REASON_CLOCK:
        print(SAY_THE_BUILD_IS_DATED_LATER_THAN_NOW)
        rebuild_for_production(course_code, section, host_os, clean_target)
    elif reason == toolchain_paths.REASON_PAGES:
        # #768: a page, a picture, a setting, a deleted or renamed page.
        # Without this a deploy typed at a command line sent the last build.
        print(SAY_SOMETHING_CHANGED_SINCE_THE_BUILD)
        rebuild_for_production(course_code, section, host_os, clean_target)


def why_this_deploy_builds_first(course_code: str, section_dir: Path):
    """toolchain_paths.why_build_before_deploying for this course, with the
    pages half left out when deploy.sh has already asked it on the host."""
    if os.environ.get(PAGES_ALREADY_ASKED_VARIABLE, "").strip() == "1":
        if toolchain_paths.site_was_built_by_this_toolchain(section_dir):
            return None
        return toolchain_paths.REASON_TOOLCHAIN
    course_dir = toolchain_paths.COURSES_DIR / course_code
    reason = toolchain_paths.why_build_before_deploying(course_dir, section_dir)
    if reason == toolchain_paths.REASON_NEVER_BUILT:
        # main() refuses a section with no built site, so this is one whose
        # files have no front page. It is deployed as it stands, as before
        # #768 and as deploy.sh does, unless an earlier version built it.
        if toolchain_paths.site_was_built_by_this_toolchain(section_dir):
            return None
        return toolchain_paths.REASON_TOOLCHAIN
    return reason

# ---------- Teacher profile (unchanged) ----------
COURSES_ROOT = toolchain_paths.COURSES_DIR
# Hidden global store for non-secret preferences (e.g., teacher profile)
GLOBAL_SECRETS_ROOT = COURSES_ROOT / ".internal"
# Legacy path (kept only to migrate profile.json, not tokens)
OLD_GLOBAL_SECRETS_ROOT = COURSES_ROOT / "_secrets"

def _profile_path() -> Path:
    return GLOBAL_SECRETS_ROOT / "profile.json"

def _ensure_courses_gitignore():
    """
    Ensure /teaching/courses/.gitignore exists and ignores:
      - /.internal/ (hidden store for small prefs)
      - /_backups/  (backups should never be committed)
    Idempotent: only adds missing lines, after whatever the file holds. The
    file is never emptied and written again: every deploy did that, so of two
    at once one could read it empty and leave only Plantoir's lines of it
    (#868). A file with every line already there is not written.
    """
    try:
        COURSES_ROOT.mkdir(parents=True, exist_ok=True)
        gi_path = COURSES_ROOT / ".gitignore"
        wanted = [
            b"# Dockerized Quartz for Teachers (auto-ignore)",
            b"/.internal/",
            b"/_backups/",
        ]
        # Bytes, so a file in another encoding keeps every line it has.
        existing = b""
        if gi_path.exists():
            existing = gi_path.read_bytes()
        lines_there = existing.splitlines()
        to_add = b""
        for line in wanted:
            if line not in lines_there:
                to_add += line + b"\n"
        if not to_add:
            return
        if existing and not existing.endswith(b"\n"):
            to_add = b"\n" + to_add
        # In one write at the end of the file. Two deploys that both find a
        # line missing may each add it, which git reads as once.
        with open(gi_path, "ab") as handle:
            handle.write(to_add)
    except Exception:
        # Non-fatal: continue silently if we cannot write .gitignore
        pass

def _ensure_global_secrets_dir():
    _ensure_courses_gitignore()
    GLOBAL_SECRETS_ROOT.mkdir(parents=True, exist_ok=True)
    try:
        os.chmod(GLOBAL_SECRETS_ROOT, 0o700)
    except Exception:
        pass

def sanitize_last_name(name: str) -> str:
    """
    Lowercase and keep letters only; e.g., 'Mc-Donald ' -> 'mcdonald'.

    Accented letters are folded to their plain form rather than dropped, so
    'Côté' becomes 'cote' instead of 'ct'. Ontario staff lists are full of
    names that the dropping version turned into two or three letters, which
    a teacher would not recognise as their own site.
    """
    return re.sub(r"[^a-z]", "", fold_accents(name.strip().lower()))

def load_teacher_last_name() -> str | None:
    path = _profile_path()
    if not path.exists():
        return None
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        ln = (data or {}).get("teacher_last_name")
        if ln:
            return sanitize_last_name(ln)
    except Exception:
        return None
    return None

def save_teacher_last_name(last_name: str):
    _ensure_global_secrets_dir()
    data = {"teacher_last_name": sanitize_last_name(last_name)}
    path = _profile_path()
    path.write_text(json.dumps(data, indent=2), encoding="utf-8")
    try:
        os.chmod(path, 0o600)
    except Exception:
        pass

def get_or_prompt_teacher_last_name() -> str | None:
    ln = load_teacher_last_name()
    if ln:
        return ln
    if NON_INTERACTIVE:
        refuse_to_ask(
            "What is your last name? (it goes in the website's address)",
            "Deploy this section once from Plantoir, where you can answer it. "
            "It is asked once and then remembered.")
    if not sys.stdin.isatty():
        return None
    try:
        # First run under this /teaching/courses folder
        # The words of the app's own sheet: contracts/shared-rules.json ->
        # websiteAddress.words (lastNameOnlyTitle, its explanation and note).
        print("\nEnter Your Last Name")
        print("Plantoir puts it in the addresses of your class websites, such as ics3u-s2-2026-quillfeather.")
        print("Asked once, then remembered.\n")
        raw = machine_line.ask("teacherSurname", "First time setup... what is your last name? (letters only): ").strip()
        ln = sanitize_last_name(raw)
        while not ln:
            raw = machine_line.ask("teacherSurname", "Please enter letters only for your last name (e.g., 'Quillfeather'): ").strip()
            ln = sanitize_last_name(raw)
        save_teacher_last_name(ln)
        print(f" Saved teacher last name for future deploys: {ln}")
        return ln
    except (EOFError, OSError):
        return None

# ---------- Timezone helpers ----------
def parse_host_tz() -> dt.tzinfo:
    """
    Parse HOST_TZ_OFFSET from env in ±HHMM form (e.g., -0400, +0530).
    Fallback: system local timezone (as a last resort UTC if unknown).
    """
    raw = os.getenv("HOST_TZ_OFFSET", "").strip()
    if re.fullmatch(r"[+-]\d{4}", raw):
        sign = 1 if raw[0] == "+" else -1
        hours = int(raw[1:3])
        minutes = int(raw[3:5])
        offset = dt.timedelta(hours=sign * hours, minutes=sign * minutes)
        return dt.timezone(offset)
    try:
        return dt.datetime.now().astimezone().tzinfo or dt.timezone.utc
    except Exception:
        return dt.timezone.utc

TZ = parse_host_tz()
NOW = dt.datetime.now(TZ)

def prompt(text: str, default: str | None = None, *, question: str, **facts) -> str:
    # `question` is its id in contracts/app-rules.json -> scriptQuestions.
    # The backstop. main() refuses earlier and with a better sentence, at the
    # point the situation is actually known; this catches any path nobody has
    # walked, because a question answered by its own default is the failure
    # mode that publishes to an address nobody chose.
    if NON_INTERACTIVE:
        refuse_to_ask(
            text,
            "Deploy this section once from Plantoir, where you can answer it.")
    if not sys.stdin.isatty():
        return default or ""
    if default is not None and default != "":
        try:
            resp = machine_line.ask(question, f"{text} [{default}]: ", **facts).strip()
            return resp or default
        except (EOFError, OSError):
            return default
    try:
        return machine_line.ask(question, f"{text}: ", **facts).strip()
    except (EOFError, OSError):
        return ""

# ---------- Netlify API helpers ----------
def netlify_api(method: str, path: str, token: str, payload: dict | None = None, headers: dict | None = None, data: bytes | None = None, timeout: float = 60) -> dict:
    base = "https://api.netlify.com/api/v1"
    url = f"{base}{path}"
    req = urllib.request.Request(url, method=method)
    req.add_header("Accept", "application/json")
    req.add_header("Authorization", f"Bearer {token}")
    if headers:
        for k, v in headers.items():
            req.add_header(k, v)
    body = None
    if data is not None:
        body = data
    elif payload is not None:
        body = json.dumps(payload).encode("utf-8")
        req.add_header("Content-Type", "application/json")
    try:
        with https_trust.open_address(req, data=body, timeout=timeout) as resp:
            raw = resp.read()
            if not raw:
                return {}
            return json.loads(raw.decode("utf-8"))
    except urllib.error.HTTPError as e:
        msg = e.read().decode("utf-8", errors="ignore")
        # NEW: enrich 429 errors (and others) with rate-limit guidance
        guidance = _format_rate_limit_guidance(getattr(e, "headers", {}))
        suffix = f"\n{guidance}" if guidance else ""
        raise RuntimeError(f"Netlify API error {e.code}: {msg}{suffix}") from e

def _extract_json_from_error(err: Exception) -> dict | None:
    s = str(err).strip()
    idx = s.rfind("{")
    if idx == -1:
        return None
    candidate = s[idx:]
    try:
        return json.loads(candidate)
    except Exception:
        return None

def _is_netlify_name_conflict(err: Exception) -> bool:
    s = str(err).lower()
    if "422" in s and ("unique" in s or "already" in s or "taken" in s or "exists"):
        return True
    data = _extract_json_from_error(err)
    if isinstance(data, dict):
        errs = data.get("errors")
        if isinstance(errs, dict):
            for _, messages in errs.items():
                if isinstance(messages, list):
                    for m in messages:
                        lm = (m or "").lower()
                        if any(x in lm for x in ["unique", "already", "taken", "exists"]):
                            return True
    return False

def suggest_site_base(course_code: str, section: str, teacher_last_name: str) -> str:
    """Example: ICD2O + 1 + quillfeather -> icd2o-s1-2025-quillfeather"""
    course = (course_code or "").lower()
    sec = f"s{section}"
    base = f"{course}-{sec}-{NOW.year}-{teacher_last_name}"
    return sanitize_netlify_name(base)

def maybe_create_netlify_site_simple(token: str, team_slug: str | None, course_code: str | None, section: str | None, teacher_last_name: str | None) -> dict:
    """
    Create a Netlify site WITHOUT linking to a Git provider.
    POST /api/v1/sites (or /api/v1/accounts/{team_slug}/sites)
    If the chosen name is taken, prompt for a different one.
    """
    if teacher_last_name and course_code and section:
        base = suggest_site_base(course_code, section, teacher_last_name)
    else:
        base = sanitize_netlify_name(f"{course_code or 'course'}-s{section or '1'}-{NOW.year}")
    print("\nChoose a Website Address.")
    print("Every website deployed to Netlify (*.netlify.app) needs a unique web address.")
    print("This name is shared globally with all users across the world.\n")
    site_name = tidy_typed_site_name(prompt(
        "Enter Netlify site name", default=base, question="siteName", suggested=base), base)
    path = f"/accounts/{team_slug}/sites" if team_slug else "/sites"
    attempt = 0
    while True:
        payload = {
            "name": site_name,
            "created_via": "Dockerized Quartz for Teachers",
        }
        try:
            site = netlify_api("POST", path, token, payload)
            return site
        except RuntimeError as e:
            if _is_netlify_name_conflict(e):
                attempt += 1
                suggestion = f"{base}-{attempt:02d}"
                if not sys.stdin.isatty():
                    print(f"⚠️ Website Address '{site_name}' is already in use on Netlify. Trying '{suggestion}'…")
                    site_name = suggestion
                    continue
                print("\n⚠️ Choose Another Website Address")
                print(f"The address '{site_name}' is already in use by another site on Netlify.")
                print("Tip: Add your school's initials (e.g. jhc-mcv4u-s1-2026-quillfeather) or a number suffix.\n")
                new_name = prompt(
                    "Choose a different Netlify site name (or 'q' to cancel)",
                    default=suggestion, question="siteNameConflict", taken=site_name, suggested=suggestion).strip()
                if new_name.lower() in {"q", "quit", "exit"}:
                    raise RuntimeError("User cancelled Netlify site creation after name conflict.") from e
                site_name = tidy_typed_site_name(new_name, suggestion)
                continue
            raise

# ---------- Stable site marker (new) + migration from legacy ----------
def _stable_marker_dir(course_dir: Path) -> Path:
    return course_dir / ".netlify_sites"

def _stable_marker_path(course_dir: Path, section: str | int) -> Path:
    return _stable_marker_dir(course_dir) / f"section{section}.json"

def _legacy_marker_path(section_dir: Path) -> Path:
    return section_dir / ".netlify_site.json"

def load_netlify_marker(course_dir: Path, section_dir: Path, section: str | int) -> dict | None:
    """
    Prefer stable marker at /.netlify_sites/section.json.
    If not found, migrate legacy marker from /.netlify_site.json.
    """
    stable = _stable_marker_path(course_dir, section)
    if stable.exists():
        try:
            return json.loads(stable.read_text(encoding="utf-8"))
        except Exception:
            pass
    legacy = _legacy_marker_path(section_dir)
    if legacy.exists():
        try:
            data = json.loads(legacy.read_text(encoding="utf-8"))
            # migrate
            _stable_marker_dir(course_dir).mkdir(parents=True, exist_ok=True)
            stable.write_text(json.dumps(data, indent=2), encoding="utf-8")
            try:
                os.chmod(stable, 0o600)
            except Exception:
                pass
            try:
                legacy.unlink()
            except Exception:
                pass
            print(" Migrated Netlify site marker to stable location.")
            return data
        except Exception:
            return None
    return None

def save_netlify_marker(course_dir: Path, section: str | int, site: dict):
    _stable_marker_dir(course_dir).mkdir(parents=True, exist_ok=True)
    p = _stable_marker_path(course_dir, section)
    p.write_text(json.dumps(site, indent=2), encoding="utf-8")
    try:
        os.chmod(p, 0o600)
    except Exception:
        pass

# ---------- Cloudflare Pages ----------
# Cloudflare refuses any single file larger than this, and the failure comes
# back from deep inside the upload as an unhelpful error — so the size is
# checked here, before anything is sent, and reported by filename.
CF_MAX_FILE_BYTES = 25 * 1024 * 1024
CF_API = "https://api.cloudflare.com/client/v4"
# How long an upload waits for Cloudflare to know a project it has just made,
# and how often it asks (#1072).
CF_NEW_PROJECT_SECONDS = 30
CF_NEW_PROJECT_ASK_EVERY = 1
# How long one of those questions may take to be answered.
CF_NEW_PROJECT_ANSWER_SECONDS = 10

# Cloudflare's code for "this account can hold no more Pages projects"
# (#723). Read in the titles of Cloudflare's community forum, 2026-12-23;
# neither its documentation nor wrangler's source names it, and no refusal
# with it has been seen here.
CF_ACCOUNT_FULL_CODE = 8000027

# Ruling 142 (2026-12-23): no number, because accounts differ.
ACCOUNT_FULL_SENTENCE = "Your Cloudflare account has no room for another website."
ACCOUNT_FULL_ADVICE = (
    "On Cloudflare, delete a website you no longer need, such as one from an earlier year. "
    "Its address will stop working.",
)
# A section's deploy only: its message has a button that deletes one from
# Plantoir (ruling 244.1; shared-rules.json -> fullCloudflareAccount), so it
# does not send the teacher to Cloudflare. Sharing unit plans has no such
# button and keeps the advice above.
ACCOUNT_FULL_ADVICE_FOR_A_DEPLOY = (
    "Delete a website you no longer need, such as one from an earlier year. "
    "Its address will stop working.",
)


class CloudflareAccountFull(RuntimeError):
    """Cloudflare refused another Pages project because the account is full."""


def cloudflare_api(method: str, path: str, token: str, payload: dict | None = None,
                   timeout: float | None = None):
    """
    Cloudflare wraps every response in {success, errors, result} and can
    report failure inside a 200, so both the HTTP status and that envelope
    are checked. Returns the unwrapped `result` (a dict or a list).
    `timeout` is in seconds; without one the call waits as long as it takes.
    """
    req = urllib.request.Request(f"{CF_API}{path}", method=method)
    req.add_header("Accept", "application/json")
    req.add_header("Authorization", f"Bearer {token}")
    body = None
    if payload is not None:
        body = json.dumps(payload).encode("utf-8")
        req.add_header("Content-Type", "application/json")
    try:
        with https_trust.open_address(req, data=body, timeout=timeout) as resp:
            raw = resp.read()
    except urllib.error.HTTPError as e:
        raw = e.read()
        raise _cf_error_kind(raw)(f"Cloudflare API error {e.code}: {_cf_errors(raw)}") from e
    if not raw:
        return {}
    data = json.loads(raw.decode("utf-8"))
    if not data.get("success", True):
        raise _cf_error_kind(raw)(f"Cloudflare API error: {_cf_errors(raw)}")
    result = data.get("result")
    return {} if result is None else result

def _cf_error_kind(raw: bytes) -> type:
    """Which exception a refusal is, by Cloudflare's own error code, never by
    its words, which it can reword."""
    try:
        for error in json.loads(raw.decode("utf-8", errors="ignore")).get("errors") or []:
            if str(error.get("code")) == str(CF_ACCOUNT_FULL_CODE):
                return CloudflareAccountFull
    except Exception:
        pass
    return RuntimeError

def _cf_errors(raw: bytes) -> str:
    try:
        data = json.loads(raw.decode("utf-8", errors="ignore"))
        messages = [str(x.get("message", "")).strip() for x in (data.get("errors") or [])]
        joined = "; ".join(m for m in messages if m)
        if joined:
            return joined
    except Exception:
        pass
    return raw.decode("utf-8", errors="ignore").strip() or "no details given"

def discover_cloudflare_account(token: str) -> str:
    """
    Cloudflare needs an account ID as well as a token, but asking a teacher to
    find a 32-character hex string in a dashboard is exactly the kind of step
    that loses people. The token already knows which account it can reach, so
    look it up instead of asking.
    """
    accounts = cloudflare_api("GET", "/accounts", token)
    if not isinstance(accounts, list) or not accounts:
        raise RuntimeError("This token cannot reach any Cloudflare account.")
    if len(accounts) > 1:
        names = ", ".join(str(a.get("name", "?")) for a in accounts)
        print(f" This token can reach several Cloudflare accounts: {names}")
        print(f" Using the first one ({accounts[0].get('name')}).")
    return accounts[0]["id"]

def sanitize_pages_name(name: str) -> str:
    """
    Cloudflare Pages project names allow lowercase letters, digits and
    hyphens, must begin and end alphanumeric, and stop at 58 characters.
    """
    name = name.lower().replace(" ", "-").replace("_", "-")
    name = re.sub(r"[^a-z0-9-]", "-", name)
    name = re.sub(r"-{2,}", "-", name).strip("-")
    return name[:58].strip("-") or "class-site"

def suggest_pages_name(course_code: str, section: str, teacher_last_name: str | None) -> str:
    base = f"{course_code or 'course'}-s{section or '1'}-{NOW.year}"
    if teacher_last_name:
        base = f"{base}-{teacher_last_name}"
    return sanitize_pages_name(base)

def _cf_marker_dir(course_dir: Path) -> Path:
    return course_dir / ".cloudflare_sites"

def _cf_marker_path(course_dir: Path, section: str | int) -> Path:
    return _cf_marker_dir(course_dir) / f"section{section}.json"

def load_cloudflare_marker(course_dir: Path, section: str | int) -> dict | None:
    p = _cf_marker_path(course_dir, section)
    if p.exists():
        try:
            return json.loads(p.read_text(encoding="utf-8"))
        except Exception:
            pass
    return None

def load_name_for_a_new_website(course_dir: Path, section: str | int,
                                records: str = ".cloudflare_sites") -> tuple[str, str] | None:
    """
    The (name, word) Roll Over left for this section's next new website
    (#915): `.cloudflare_sites/section<N>.address.json`, written when the
    ordinary name is already an old website's. ensure_pages_project goes on
    with a project of the name it is given, so without this a section rolled
    over twice in one year would replace the old class's pages. Kept after the
    deploy: the section's marker comes first from then on, and a first deploy
    that is undone and made again gets the same name. None when there is none.
    `records` is `.github_sites` for GitHub Pages (#669), where a name that is
    taken is asked about instead.
    """
    p = course_dir / records / f"section{section}.address.json"
    try:
        waiting = json.loads(p.read_text(encoding="utf-8"))
        name = str(waiting.get("name") or "").strip()
        word = str(waiting.get("word") or "").strip()
    except (OSError, ValueError, AttributeError):
        return None
    if not name:
        return None
    return sanitize_pages_name(name), word

def save_cloudflare_marker(course_dir: Path, section: str | int, project: dict):
    _cf_marker_dir(course_dir).mkdir(parents=True, exist_ok=True)
    p = _cf_marker_path(course_dir, section)
    p.write_text(json.dumps(project, indent=2), encoding="utf-8")
    try:
        os.chmod(p, 0o600)
    except Exception:
        pass

def ensure_pages_project(token: str, account_id: str, name: str) -> dict:
    """
    Find this section's project or create it. A Pages project name only has to
    be unique inside the teacher's own account — unlike a Netlify site name,
    which is global — so a name that already exists almost always means "this
    section published before" and is reused rather than renamed around.
    """
    try:
        existing = cloudflare_api("GET", f"/accounts/{account_id}/pages/projects/{name}", token)
        if existing:
            return existing
    except RuntimeError:
        pass  # Most often "not found"; a real problem resurfaces on create.
    return cloudflare_api(
        "POST", f"/accounts/{account_id}/pages/projects", token,
        {"name": name, "production_branch": "main"},
    )

def wait_until_new_project_takes_uploads(token: str, account_id: str, name: str) -> bool:
    """
    Wait until Cloudflare would accept an upload to a project just made.

    Making a project and uploading to it are answered by different parts of
    Cloudflare, and the second can go on saying "Project not found" (8000007)
    for some seconds after the first has made it. wrangler asks for its upload
    token once and does not ask again, so a section's first publish failed and
    the next one worked (#1072). The question asked here is wrangler's own,
    because the project's ordinary record already answers while this one does
    not. The token in the answer is not kept or shown.

    Returns False when Cloudflare has not answered in CF_NEW_PROJECT_SECONDS.
    The caller uploads all the same: what is wrong is then wrangler's to say.
    """
    give_up_at = time.monotonic() + CF_NEW_PROJECT_SECONDS
    while True:
        try:
            cloudflare_api("GET", f"/accounts/{account_id}/pages/projects/{name}/upload-token", token,
                           timeout=CF_NEW_PROJECT_ANSWER_SECONDS)
            return True
        except Exception:
            # Not yet, or no usable answer (a dropped connection, one cut off
            # halfway): asked again. A Cancel is not an Exception, so it stops
            # the wait.
            pass
        if time.monotonic() >= give_up_at:
            return False
        time.sleep(CF_NEW_PROJECT_ASK_EVERY)

def oversized_for_cloudflare(public_dir: Path) -> list[tuple[str, int]]:
    """Files Cloudflare Pages will refuse, newest complaint first."""
    too_big = []
    for f in _iter_public_files(public_dir):
        try:
            size = f.stat().st_size
        except OSError:
            continue
        if size > CF_MAX_FILE_BYTES:
            too_big.append((_remote_path_for(public_dir, f), size))
    too_big.sort(key=lambda pair: pair[1], reverse=True)
    return too_big

def deploy_to_cloudflare(public_dir: Path, project_name: str, token: str, account_id: str,
                         commit_message: str = ""):
    """
    Hand the built folder to Cloudflare's own CLI. The upload protocol is a
    multi-stage, undocumented one (BLAKE3 asset hashing, a short-lived upload
    JWT that can expire mid-upload on a large site, batching); wrangler is
    Cloudflare's supported implementation of it and already handles those
    edges, so publishing rides on it rather than on a reimplementation.
    """
    env = os.environ.copy()
    env["CLOUDFLARE_API_TOKEN"] = token
    env["CLOUDFLARE_ACCOUNT_ID"] = account_id
    # wrangler must never ASK anything: CI is its documented switch for "no
    # questions", and it is set whatever the caller is — a teacher's Deploy
    # button (a pseudo-terminal), a scheduled deploy from launchd (none), the
    # assistant's windowless deploy (--non-interactive) or verify-deploy.sh.
    # With it set, a question wrangler would have asked becomes an error
    # ("cannot be run in a non-interactive context"), so every situation that
    # would make it ask has to be settled here first: the project must exist
    # (remake_pages_project_if_gone), the branch and the dirty-tree answer are
    # passed as flags. Pinned by scripts/test_deploy_cloudflare_project.py.
    env["CI"] = "1"
    env.setdefault("WRANGLER_SEND_METRICS", "false")
    cmd = [
        toolchain_paths.WRANGLER, "pages", "deploy", str(public_dir),
        f"--project-name={project_name}",
        # The production branch is what gives the stable <project>.pages.dev
        # address; a different branch would publish to a preview URL instead.
        "--branch=main",
        # There is no git repository here, and without this wrangler stops to
        # ask about the "dirty" working directory.
        "--commit-dirty=true",
    ]
    # #1071 D4e: Plantoir's one page carries a fixed message, so a recovery
    # after Plantoir was stopped mid-upload can tell it is the one page live.
    if commit_message:
        cmd.append(f"--commit-message={commit_message}")
    # wrangler says which deployment it made in its machine-readable output
    # file (#1071 D1); the file is read and removed once wrangler is done.
    output_handle, output_path = tempfile.mkstemp(prefix="wrangler-", suffix=".json")
    os.close(output_handle)
    env["WRANGLER_OUTPUT_FILE_PATH"] = output_path
    try:
        try:
            completed = subprocess.run(cmd, env=env)
        except OSError as e:
            raise RuntimeError(f"Could not run Cloudflare's deploy tool: {e}") from e
        made = deployment_id_wrangler_wrote(output_path)
    finally:
        try:
            os.remove(output_path)
        except OSError:
            pass
    if completed.returncode in STATUSES_OF_A_PROGRAM_STOPPED_BY_A_CANCEL:
        # The Cancel reaches wrangler and this program together; usually this
        # program hears it first, as a KeyboardInterrupt. When wrangler is
        # seen leaving first, the same Cancel must not read as a failed
        # publish with a traceback (GitHub #259). 4.80.0 and 4.156.0 exited
        # 0 on SIGINT (measured for #699), a shape only this program's own
        # interrupt covers; since 4.159.0 (#1066 pins 4.171.1) wrangler's
        # changelog says signal exits give the shell's status, 130 on SIGINT,
        # which this covers (read in the changelog, not measured). The app
        # never decides a Cancel by this status: its own flags decide.
        sys.exit(130)
    if completed.returncode != 0:
        raise RuntimeError(f"Cloudflare's deploy tool exited with code {completed.returncode}")
    return made

# The marker the app turns into the trail's "cloudflare project made again"
# line. Machinery: both apps keep every PLANTOIR_…: line out of the console.
CLOUDFLARE_REMADE_MARKER = "PLANTOIR_CLOUDFLARE_REMADE:"

# What one deploy leg replaced (#1071 D1): printed once per leg that
# succeeded, after its upload, so Undo Deploy can put the website back with
# the host's own roll-back to `before`, and Redo can bring `after` back.
# `before` is read BEFORE the upload (read after it, it would be the new
# one); it is null exactly when nothing was live, and BEFORE_UNKNOWN when the
# host would not answer that one read: the deploy still goes ahead, and the
# later Undo is refused rather than guessed. Machinery: both apps keep every
# PLANTOIR_…: line out of the console (transcriptStripping.machineLines).
DEPLOY_REPLACED_MARKER = "PLANTOIR_DEPLOY_REPLACED:"
BEFORE_UNKNOWN = "unknown"
DEPLOY_COMPLETE = "✅ Deploy complete."

def line_of_what_the_deploy_replaced(details: dict) -> str:
    return f"{DEPLOY_REPLACED_MARKER} {json.dumps(details, separators=(',', ':'))}"

def print_what_the_deploy_replaced(details: dict) -> None:
    print(line_of_what_the_deploy_replaced(details))

class CancelAfterTheWebsiteIsOut:
    """What a Cancel (Control-C, the app's Stop) does from the moment a deploy
    says it is complete (#1136): it is taken down and no longer ends the
    program, which ends 0. Only the deleting of old Cloudflare versions can
    still be cut short, and a Cancel heard before it has it not begin."""

    def __init__(self):
        self.was_heard = False
        self._cuts_short = False
        signal.signal(signal.SIGINT, self._hear)

    def _hear(self, *_):
        self.was_heard = True
        if self._cuts_short:
            # Once: a second Cancel must not get past the handler of the first.
            self._cuts_short = False
            raise KeyboardInterrupt

    def may_cut_short(self, work) -> None:
        try:
            self._cuts_short = True
            if not self.was_heard:
                work()
            self._cuts_short = False
        except KeyboardInterrupt:
            pass

    def nothing_is_left(self) -> None:
        # Python puts a handler of its own back to "end the program" as it
        # shuts down, and leaves "ignore" as it is.
        signal.signal(signal.SIGINT, signal.SIG_IGN)

def say_the_deploy_is_complete(done: str, replaced: dict, record=None) -> CancelAfterTheWebsiteIsOut:
    """The one place a deploy says it is complete. From here a Cancel can no
    longer end the program, and the line Undo needs goes out in the same write
    as the words, so neither is ever seen without the other (#1136).

    `record` notes the pages the website now shows. It runs first, so a run
    ended outright never counts as deployed without it. (GitHub Pages' are
    noted before its wait.)"""
    cancel = CancelAfterTheWebsiteIsOut()
    if record:
        record()
    sys.stdout.write(f"\n{done}\n{line_of_what_the_deploy_replaced(replaced)}\n")
    sys.stdout.flush()
    return cancel

def netlify_live_deploy(site_id: str, token: str) -> tuple:
    """The deploy a Netlify site shows now, as (id, created_at): the Site
    object's `published_deploy` (api.netlify.com/api/v1, GET /sites/{site_id}).
    (None, None) when the site shows nothing yet; (BEFORE_UNKNOWN, None) when
    Netlify would not answer."""
    try:
        site = netlify_api("GET", f"/sites/{site_id}", token)
    except Exception:
        return BEFORE_UNKNOWN, None
    published = site.get("published_deploy")
    if not published or not published.get("id"):
        return None, None
    return published.get("id"), published.get("created_at")

def cloudflare_live_deployment(token: str, account_id: str, project_name: str):
    """The deployment a Pages project shows now: the project's
    `canonical_deployment` (GET /accounts/{account}/pages/projects/{name}).
    None when it shows nothing yet; BEFORE_UNKNOWN when Cloudflare would not
    answer."""
    try:
        project = cloudflare_api("GET", f"/accounts/{account_id}/pages/projects/{project_name}", token)
    except Exception:
        return BEFORE_UNKNOWN
    canonical = None
    if isinstance(project, dict):
        canonical = project.get("canonical_deployment")
    if not canonical or not canonical.get("id"):
        return None
    return canonical.get("id")

# ---------- Cloudflare versions Undo can no longer use (#1136) ----------
# Every upload to Cloudflare Pages keeps an address of its own, with every page
# since hidden or removed still in it, and Cloudflare keeps a project's 100 most
# recent versions however old they are. So after a deploy, the ones Undo Deploy
# can no longer reach are deleted. The rule and its numbers:
# contracts/shared-rules.json -> oldCloudflareVersions, and undo.rule.kept for
# how far back Undo reaches.

def record_cloudflare_deploy(course_dir: Path, section: str | int, version: str | None, replaced: str | None) -> None:
    """Write in the section's Cloudflare record what this upload put up and
    what it replaced (file-formats.json -> firstDeployMarkers.deploys). Never
    stops a deploy: one not written down only puts the deleting off."""
    # Cloudflare still naming the old version as live says nothing of the new.
    if not version or version == replaced:
        return
    try:
        marker = load_cloudflare_marker(course_dir, section)
        if not marker:
            return
        deploys = list(marker.get("deploys") or [])
        deploys.append({"version": version, "replaced": replaced})
        marker["deploys"] = deploys
        _replace_cloudflare_marker(course_dir, section, marker)
    except Exception:
        pass

def _replace_cloudflare_marker(course_dir: Path, section: str | int, marker: dict) -> None:
    """Written whole beside the record and moved into its place, so a Cancel
    part way never leaves a section without its website's name."""
    path = _cf_marker_path(course_dir, section)
    waiting = path.with_name(f".{path.name}.writing")
    try:
        waiting.write_text(json.dumps(marker, indent=2), encoding="utf-8")
        try:
            os.chmod(waiting, 0o600)
        except OSError:
            pass
        os.replace(waiting, path)
    finally:
        waiting.unlink(missing_ok=True)

def _cloudflare_moment(version: dict) -> dt.datetime | None:
    """When Cloudflare says a version was made; None when that cannot be read."""
    made = str(version.get("created_on") or "")
    if not made.endswith("Z"):
        return None
    try:
        return dt.datetime.strptime(made[:19], "%Y-%m-%dT%H:%M:%S").replace(tzinfo=dt.timezone.utc)
    except ValueError:
        return None

def cloudflare_versions_undo_can_reach(versions: list[dict], made_now: str, deploys: list[dict],
                                       days: int) -> tuple[set[str], set[str]] | None:
    """The versions made in the last `days` days, and the ones those replaced.
    Counted back from the version this deploy made, by Cloudflare's own dates.
    None when that cannot be known: this deploy's version is not in the list,
    or a version made in those days is not in the section's record."""
    now = None
    for version in versions:
        if version.get("id") == made_now:
            now = _cloudflare_moment(version)
    if now is None:
        return None
    oldest_kept = now - dt.timedelta(days=days)
    replaced_by = {}
    for deploy_made in deploys:
        replaced_by[deploy_made.get("version")] = deploy_made.get("replaced")
    recent = set()
    replaced = set()
    for version in versions:
        moment = _cloudflare_moment(version)
        # A date that cannot be read is never old enough.
        if moment is not None and moment < oldest_kept:
            continue
        if version.get("id") not in replaced_by:
            return None
        recent.add(version.get("id"))
        replaced.add(replaced_by[version.get("id")])
    return recent, replaced

def cloudflare_versions_to_delete(versions: list[dict], live: str, made_now: str, deploys: list[dict],
                                  days: int) -> list[str]:
    """The ids of the versions Undo can no longer use, oldest first. Empty
    when what Undo can use cannot be known."""
    reachable = cloudflare_versions_undo_can_reach(versions, made_now, deploys, days)
    if reachable is None:
        return []
    recent, replaced = reachable
    unwanted = []
    for version in versions:
        identifier = version.get("id")
        if identifier in recent or identifier in replaced or identifier == live:
            continue
        unwanted.append((_cloudflare_moment(version), identifier))
    unwanted.sort()
    ids = []
    for _, identifier in unwanted:
        ids.append(identifier)
    return ids

def delete_old_cloudflare_versions(course_dir: Path, section: str | int, account_id: str,
                                   project_name: str, made_now: str | None) -> None:
    """After a deploy that succeeded: delete this project's versions Undo can
    no longer use. Says nothing, never fails the deploy, and stops at the
    contract's number of deletes and seconds; what is left, a delete Cloudflare
    refused included, is tried again after the next deploy."""
    if not made_now:
        return
    try:
        rules = contracts.load("shared-rules")
        limits = rules["oldCloudflareVersions"]
        days = rules["undo"]["rule"]["kept"]["days"] + limits["daysMoreThanUndo"]
        token = os.environ["CLOUDFLARE_API_TOKEN"]
        project_path = f"/accounts/{account_id}/pages/projects/{project_name}"
        stop_at = time.monotonic() + limits["seconds"]

        def ask(method: str, path: str):
            left = stop_at - time.monotonic()
            if left <= 0:
                raise TimeoutError("the rest waits for the next deploy")
            return cloudflare_api(method, path, token, timeout=left)

        # Every page of the list before anything is deleted: a delete moves the
        # ones after it up a page. The end is a page with nothing new on it,
        # because Cloudflare may give fewer to a page than it was asked for.
        versions = {}
        page = 1
        while True:
            listed = ask("GET", f"{project_path}/deployments?env=production&page={page}"
                                f"&per_page={limits['versionsInAPage']}")
            known = len(versions)
            for version in listed or []:
                versions[version["id"]] = version
            if len(versions) == known:
                break
            page += 1

        live = (ask("GET", project_path).get("canonical_deployment") or {}).get("id")
        if not live:
            return
        marker = load_cloudflare_marker(course_dir, section) or {}
        deploys = marker.get("deploys") or []
        listed_versions = list(versions.values())
        reachable = cloudflare_versions_undo_can_reach(listed_versions, made_now, deploys, days)
        if reachable is None:
            return
        still_needed = []
        for deploy_made in deploys:
            if deploy_made.get("version") in reachable[0]:
                still_needed.append(deploy_made)
        if len(still_needed) < len(deploys):
            marker["deploys"] = still_needed
            _replace_cloudflare_marker(course_dir, section, marker)

        unwanted = cloudflare_versions_to_delete(listed_versions, live, made_now, deploys, days)
        for identifier in unwanted[:limits["mostDeletes"]]:
            try:
                ask("DELETE", f"{project_path}/deployments/{identifier}?force=true")
            except Exception:
                # Refused, or out of time: tried again after the next deploy.
                continue
    except (Exception, KeyboardInterrupt):
        # A Cancel too: the deploy has gone out, and ending 130 here would
        # have the app count it as not deployed, with no step for Undo.
        return

def deployment_id_wrangler_wrote(output_path: str):
    """The new deployment's id from wrangler's own machine-readable output
    (WRANGLER_OUTPUT_FILE_PATH: one JSON object per line; `pages deploy`
    writes a `pages-deploy-detailed` entry carrying `deployment_id`, read in
    4.171.1's own source). None when there is no such entry."""
    found = None
    try:
        with open(output_path, encoding="utf-8") as written:
            for line in written:
                try:
                    entry = json.loads(line)
                except ValueError:
                    continue
                if not isinstance(entry, dict):
                    continue
                if entry.get("type") in ("pages-deploy-detailed", "pages-deploy") and entry.get("deployment_id"):
                    found = entry.get("deployment_id")
    except OSError:
        return None
    return found

def remake_pages_project_if_gone(token: str, account_id: str, name: str) -> dict | None:
    """
    A section's saved project can outlive the project itself: a teacher (or
    anybody tidying the account) deletes it in Cloudflare's dashboard, and the
    marker in `.cloudflare_sites/` still names it. wrangler then finds no
    project and wants to ASK whether to create one — which it cannot, because
    it always runs with CI set (see deploy_to_cloudflare) — so every publish of
    that section failed with "This command cannot be run in a non-interactive
    context", which a teacher cannot act on. Found 2026-09-30 by
    verify-deploy.sh, after its test project had been deleted by hand.

    So the saved name is checked first, and when Cloudflare says it does not
    exist (404) it is made again under the SAME name. The name was chosen
    already, so nothing needs asking — which is why this is safe under
    --non-interactive too, unlike Netlify, whose names are global and whose
    deleted site needs a new name (a question). Returns the new project, or
    None when the saved one exists or could not be checked: any other failure
    is left to the upload, which reports it as before, rather than a flaky
    check stopping a publish that would have worked.
    """
    try:
        cloudflare_api("GET", f"/accounts/{account_id}/pages/projects/{name}", token)
        return None
    except RuntimeError as e:
        if "error 404" not in str(e):
            return None
    try:
        return cloudflare_api(
            "POST", f"/accounts/{account_id}/pages/projects", token,
            {"name": name, "production_branch": "main"},
        )
    except CloudflareAccountFull:
        # Whatever status it came with (#723).
        raise
    except RuntimeError as e:
        # A 409 means the name is taken in this account — the project EXISTS
        # and the 404 was spurious (eventual consistency), so the upload can
        # go ahead as it would have. Any other refusal (a token that cannot
        # create projects, say) is raised: it says more than wrangler would.
        if "error 409" in str(e):
            return None
        raise

def stop_for_a_full_account(error: Exception, course_code: str, section: str) -> None:
    """Says why no project could be made, and ends the deploy (#723). The app
    lifts these lines (app-rules.json -> failureExplanations)."""
    print(f" Cloudflare said: {error}")
    print(f"❌ {course_code} Section {section} was not deployed. {ACCOUNT_FULL_SENTENCE} "
          "Each section uses one every year.")
    for line in ACCOUNT_FULL_ADVICE_FOR_A_DEPLOY:
        print(f"   {line}")
    print("   Then choose Deploy again.")
    sys.exit(1)

def publish_to_cloudflare(public_dir: Path, course_dir: Path, course_code: str,
                          section: str, teacher_last_name: str | None) -> tuple[dict, str]:
    """Returns what the deploy replaced (its machine line) and the account."""
    token = os.getenv("CLOUDFLARE_API_TOKEN")
    if not token:
        print("❌ Cloudflare token missing.")
        print(" This script expects the token to be passed in by the launcher.")
        print(" If you ran this directly, create an API token with the")
        print(" 'Cloudflare Pages: Edit' permission here:")
        print("   https://dash.cloudflare.com/profile/api-tokens")
        print(" Then set it as CLOUDFLARE_API_TOKEN and re-run via your launcher:")
        print(f"   {_cmd_example('deploy', course_code, section, _HOST_OS)}")
        sys.exit(1)

    oversized = oversized_for_cloudflare(public_dir)
    # The section's Problems record (#717, plan review MED 6): each file
    # refused is a row of the section's own, and a deploy that reached this
    # check with nothing too large takes the rows away. Never stops a deploy.
    note_cloudflare_refusals(public_dir.parent, course_code, section, oversized)
    if oversized:
        print("❌ Some files are too large for Cloudflare Pages.")
        print(" Cloudflare refuses any single file bigger than 25 MB:")
        for rel, size in oversized[:10]:
            print(f"   {rel} — {size / (1024 * 1024):.1f} MB")
        if len(oversized) > 10:
            print(f"   …and {len(oversized) - 10} more.")
        print(" Shorten or compress the file — a shorter or lower-resolution")
        print(" video is usually enough — or deploy this section to Netlify,")
        print(" which allows larger files.")
        sys.exit(1)

    account_id = os.getenv("CLOUDFLARE_ACCOUNT_ID")
    if not account_id:
        account_id = discover_cloudflare_account(token)

    marker = load_cloudflare_marker(course_dir, section)
    remade_now = False
    made_now = False
    if marker and marker.get("name"):
        project_name = marker["name"]
        print(f" Using this section's existing Cloudflare project: {project_name}")
        try:
            remade = remake_pages_project_if_gone(token, account_id, project_name)
        except CloudflareAccountFull as error:
            stop_for_a_full_account(error, course_code, section)
        if remade is not None:
            remade_now = True
            project_name = remade.get("name") or project_name
            remade_marker = {
                "name": project_name,
                "id": remade.get("id"),
                "subdomain": remade.get("subdomain"),
                "account_id": account_id,
            }
            if marker.get("word"):
                remade_marker["word"] = marker["word"]
            save_cloudflare_marker(course_dir, section, remade_marker)
            host_now = remade.get("subdomain") or f"{project_name}.pages.dev"
            print(f"⚠️ The Cloudflare project {project_name} was not in this Cloudflare account, "
                  "so it has been made again. If the website had its own web address, add it "
                  "to the project again in Cloudflare.")
            # For the activity trail (contracts/shared-rules.json ->
            # activityTrail.mustRecord."cloudflare project made again"): the
            # app reads this line, the console leaves it out. The course's one
            # permitted space is written "+", as in every other marker.
            place = f"{str(course_code).replace(' ', '+')}/{section}"
            print(f"{CLOUDFLARE_REMADE_MARKER} {place} {project_name} {host_now}")
    else:
        # Same rule as the Netlify path: the surname is asked for only when
        # a NEW project is being named, never on a repeat deploy.
        # A name Roll Over chose needs no surname: the sheet showed it whole.
        chosen = load_name_for_a_new_website(course_dir, section)
        word = ""
        if chosen:
            project_name, word = chosen
        else:
            if teacher_last_name is None:
                try:
                    teacher_last_name = get_or_prompt_teacher_last_name()
                except Exception:
                    teacher_last_name = None
            project_name = suggest_pages_name(course_code, section, teacher_last_name)
        try:
            project = ensure_pages_project(token, account_id, project_name)
        except CloudflareAccountFull as error:
            stop_for_a_full_account(error, course_code, section)
        project_name = project.get("name") or project_name
        made_marker = {
            "name": project_name,
            "id": project.get("id"),
            "subdomain": project.get("subdomain"),
            "account_id": account_id,
        }
        if word:
            # Roll Over reads it back, to tell the word from the surname.
            made_marker["word"] = word
        save_cloudflare_marker(course_dir, section, made_marker)
        made_now = True
        print(f" Cloudflare project ready: {project_name}")

    marker = load_cloudflare_marker(course_dir, section) or {}
    host = marker.get("subdomain") or f"{project_name}.pages.dev"
    # Built for the teacher's own domain for the section's CLOUDFLARE
    # destination when one is recorded, else the project's pages.dev host,
    # which is all Cloudflare's record ever names (#799's third review, H1).
    ensure_base_url_and_rebuild(public_dir.parent, leg_custom_domain(course_dir, section, "cloudflare_pages") or host,
                                course_code, str(section), _HOST_OS)

    # Live input (#583): the pages whose code may ask for input as it runs
    # get the headers that isolate them - after any rebuild above, which
    # would take the file away, and before the upload, which carries it.
    # Cloudflare's own spelling of each page's path (measured), and its
    # 100-rule limit (codeRunnerBlocks.isolation.hosts).
    isolation_headers.publish_headers(public_dir, "cloudflare")

    if made_now or remade_now:
        # Here and not where the project is made: its record is saved by now,
        # so a Cancel during the wait loses nothing, and any rebuild above has
        # already used up some of the time Cloudflare needs.
        wait_until_new_project_takes_uploads(token, account_id, project_name)

    # What the website shows just before this upload (#1071 D1), asked after
    # the wait above: a new project's record can answer 404 for a moment too,
    # and "unknown" here has Undo of a first deploy refused. A project
    # this deploy has just made again shows nothing.
    if remade_now:
        before = None
    else:
        before = cloudflare_live_deployment(token, account_id, project_name)

    print(" Uploading the built site to Cloudflare…")
    after = deploy_to_cloudflare(public_dir, project_name, token, account_id)
    if not after:
        # No entry in wrangler's output: the project's own record of what it
        # shows now, which is this upload's.
        after = cloudflare_live_deployment(token, account_id, project_name)
        if after == BEFORE_UNKNOWN:
            after = None
    record_cloudflare_deploy(course_dir, section, after, before)

    # The marker's subdomain is authoritative when Cloudflare has given one;
    # otherwise the production address is <project>.pages.dev by construction.
    print(f" Live URL: https://{host}")
    return {"destination": "cloudflare_pages", "project": project_name,
            "before": before, "after": after}, account_id

# ---------- GitHub Pages (#669) ----------
# What Plantoir says to GitHub is github_pages.py; the order, and every line
# printed, are here, as for the other two. The lines are the contract's
# (shared-rules.json -> githubPages.progress and .failures).
PUT_BACK_MARKER = "PLANTOIR_PUT_BACK:"

# --put-back-version's own exits, so an app can tell them from a deploy tool's 1.
WEBSITE_SHOWS_ANOTHER_VERSION = 4
KEPT_COPY_IS_GONE = 5


def say_github(name: str, **facts) -> None:
    line = github_pages.rules()["progress"][name]
    for fact, value in facts.items():
        line = line.replace("{" + fact + "}", str(value))
    print(line, flush=True)


def stop_for_github(problem: github_pages.GitHubProblem, status: int = 1) -> None:
    """Says what went wrong, and ends. Never returns."""
    for line in github_pages.failure_lines(problem):
        print(line)
    if problem.details:
        print(f" Details: {problem.details}")
    sys.exit(status)


def stop_for_what_github_would_refuse(public_dir: Path) -> None:
    """GitHub's limits, before anything is sent: one file over the limit has
    the whole deploy refused."""
    large, total = github_pages.too_large(public_dir, list(_iter_public_files(public_dir)))
    words = github_pages.rules()
    if large:
        for line in words["failures"]["fileTooLarge"]["lines"]:
            print(line)
        for path, size in large[:10]:
            print(f"      {path} — {size / (1024 * 1024):.1f} MB")
        if len(large) > 10:
            print(f"      …and {len(large) - 10} more.")
        for line in words["failures"]["fileTooLarge"]["after"]:
            print(line)
        sys.exit(1)
    if total > words["limits"]["largestWebsite"]["bytes"]:
        stop_for_github(github_pages.GitHubProblem("websiteTooLarge", size=f"{total / 1024 ** 3:.1f} GB"))


def github_token() -> str:
    token = os.getenv("GITHUB_PAGES_TOKEN")
    if not token:
        stop_for_github(github_pages.GitHubProblem("tokenMissing"))
    return token


def another_repository_name(tried: list[str]) -> str:
    """The name to fill in when the last of `tried` is taken on GitHub: that
    name, then -2, -3 and so on (githubPages.nameTaken.cases). Counted from the
    names tried, never read off the name, which can end in the year."""
    suggested = ""
    for name in tried:
        if name != suggested:
            base, number = name, 1
        number += 1
        ending = f"-{number}"
        suggested = base[:58 - len(ending)].rstrip("-") + ending
    return suggested


def ask_for_another_repository_name(tried: list[str]) -> str:
    """The Netlify question for a taken name, for GitHub (ruling 304.7). The
    next name is filled in and never taken by itself: with nobody to answer,
    or at the end of the input, the deploy stops."""
    words = github_pages.rules()["nameTaken"]
    taken, suggested = tried[-1], another_repository_name(tried)
    if NON_INTERACTIVE or not sys.stdin.isatty():
        refuse_to_ask(
            f"{words['sheet']['explanation']} ({taken}) What should this section's website be called?",
            "Deploy this section once from Plantoir, where you can answer it, "
            "and it can deploy on its own after that.")
    print(f"\n⚠️ {words['sheet']['title']}.")
    print(words["sheet"]["explanation"])
    print(f"It is named '{taken}', and it will be left as it is.\n")
    try:
        typed = machine_line.ask("repositoryNameConflict", f"{words['question']} [{suggested}]: ",
                                 taken=taken, suggested=suggested).strip()
    except (EOFError, OSError):
        typed = "q"
    if typed.lower() in {"q", "quit", "exit"}:
        print(words["cancelled"])
        sys.exit(1)
    return sanitize_pages_name(tidy_typed_site_name(typed, suggested))


def make_a_repository_named(github: github_pages.GitHub, name: str) -> dict:
    """A new repository of this name, or of the one the teacher chooses when
    it is taken. What is there already is never touched."""
    tried = [name]
    while True:
        try:
            return github_pages.make_repository(github, tried[-1])
        except github_pages.GitHubProblem as problem:
            if problem.key != "nameTaken":
                raise
        tried.append(ask_for_another_repository_name(tried))


def github_repository_for(github: github_pages.GitHub, course_dir: Path, course_code: str, section: str,
                          teacher_last_name: str | None) -> dict:
    """This section's repository: the recorded one, or a new one, recorded the
    moment it is made so that a Cancel after it loses nothing."""
    record = github_pages.load_record(course_dir, section)
    if record:
        try:
            found = github_pages.recorded_repository(github, record)
        except github_pages.GitHubProblem as problem:
            if problem.key != "nameTaken":
                raise
            found = None  # Another repository has the name now: asked about below.
        if found:
            say_github("existing", repository=found["name"])
        else:
            found = make_a_repository_named(github, record["name"])
            say_github("madeAgain" if found["name"] == record["name"] else "ready", repository=found["name"])
        if record.get("word") and record["word"] in found["name"]:
            found["word"] = record["word"]
        github_pages.save_record(course_dir, section, found)
        return found
    chosen = load_name_for_a_new_website(course_dir, section, ".github_sites")
    word = ""
    if chosen:
        name, word = chosen
    else:
        name = suggest_pages_name(course_code, section, teacher_last_name or get_or_prompt_teacher_last_name())
    say_github("making")
    made = make_a_repository_named(github, name)
    if word and word in made["name"]:
        made["word"] = word
    github_pages.save_record(course_dir, section, made)
    say_github("ready", repository=made["name"])
    return made


def keep_what_github_shows(github: github_pages.GitHub, repository: str, files: dict,
                           keep_in: Path | None) -> tuple[str | None, str | None, set]:
    """(the version there now, what the deploy's own line says of it, the
    files GitHub already has). The second names what was kept, so
    it is another number when the website was changed by hand on GitHub, and
    BEFORE_UNKNOWN when there is no copy an Undo could send again; the deploy
    goes ahead all the same."""
    showing = github_pages.live_version(github, repository)
    if showing is None:
        return None, None, set()
    on_github: set = set()
    try:
        version = github_pages.read_version(github, repository, showing)
        on_github = set(version.files.values()) - set(version.added_here)
        if keep_in is None:
            return showing, BEFORE_UNKNOWN, on_github
        say_github("keeping")
        github_pages.keep_version(github, repository, showing, version, set(files.values()), keep_in)
        return showing, version.identity, on_github
    except (github_pages.GitHubProblem, OSError):
        if keep_in is not None:
            say_github("notKept")
        return showing, BEFORE_UNKNOWN, on_github


def publish_to_github(public_dir: Path, course_dir: Path, course_code: str, section: str,
                      teacher_last_name: str | None, keep_in: Path | None) -> dict:
    github = github_pages.GitHub(github_token())
    stop_for_what_github_would_refuse(public_dir)
    try:
        record = github_repository_for(github, course_dir, course_code, section, teacher_last_name)
        repository = f"{record['owner']}/{record['name']}"
        ensure_base_url_and_rebuild(public_dir.parent, record["address"], course_code, section, _HOST_OS)
        stop_for_what_github_would_refuse(public_dir)  # The build above may have made another site.
        files, sources = github_pages.files_to_send(public_dir, list(_iter_public_files(public_dir)), record["name"])
        version = github_pages.Version(files, int(time.time()))
        showing, before, on_github = keep_what_github_shows(github, repository, files, keep_in)
        say_github("uploading")
        github_pages.put_in_place(github, repository, version, sources, showing, on_github)
        # Now, not after the wait: GitHub has it, so students may see it.
        recorded = record_published_pages(course_dir, public_dir.parent, section, "github_pages")
        say_github("waiting")
        github_pages.wait_until_served(github, repository, record["address"], version)
        note_when_served(recorded)
    except github_pages.GitHubProblem as problem:
        stop_for_github(problem)
    say_github("live", address=record["address"])
    return {"destination": "github_pages", "repository": repository, "before": before, "after": version.identity}


def recorded_github_website(github: github_pages.GitHub, course_dir: Path, section: str) -> tuple[str, dict]:
    """The website this section's record names, for Plantoir's own changes of
    one that is there: never makes a repository."""
    record = github_pages.load_record(course_dir, section)
    found = github_pages.recorded_repository(github, record) if record else None
    if not found:
        print("❌ " + ONE_PAGE_NO_SITE.format(host="GitHub"))
        sys.exit(1)
    return f"{found['owner']}/{found['name']}", found


def put_back_on_github(course_dir: Path, section: str, version: str, replacing: str, keep_in: Path) -> None:
    """Undo Deploy and Redo Deploy (githubPages.undoDeploy)."""
    github = github_pages.GitHub(github_token())
    try:
        repository, record = recorded_github_website(github, course_dir, section)
        sent = github_pages.put_back(github, repository, version, replacing, keep_in)
    except github_pages.GitHubProblem as problem:
        stop_for_github(problem, {"changedMeanwhile": WEBSITE_SHOWS_ANOTHER_VERSION,
                                  "keptCopyGone": KEPT_COPY_IS_GONE}.get(problem.key, 1))
    served = github_pages.is_served_in_time(github, repository, record["address"], sent)
    answer = {"destination": "github_pages", "repository": repository, "version": version, "served": served}
    print(f"{PUT_BACK_MARKER} {json.dumps(answer, separators=(',', ':'))}")


def upload_one_page_to_github(folder: Path, course_dir: Path, section: str, keep_in: Path | None) -> None:
    """upload_one_page's GitHub half: live when it ends, as Cloudflare's is."""
    github = github_pages.GitHub(github_token())
    try:
        repository, record = recorded_github_website(github, course_dir, section)
        files, sources = github_pages.files_to_send(folder, list(_iter_public_files(folder)), record["name"])
        version = github_pages.Version(files, int(time.time()), ONE_PAGE_COMMIT_MESSAGE)
        showing, before, on_github = keep_what_github_shows(github, repository, files, keep_in)
        github_pages.put_in_place(github, repository, version, sources, showing, on_github)
    except github_pages.GitHubProblem as problem:
        stop_for_github(problem)
    github_pages.is_served_in_time(github, repository, record["address"], version)
    print_what_the_deploy_replaced({"destination": "github_pages", "repository": repository,
                                    "before": before, "after": version.identity})


# ---------- Netlify ad-badge suppression ----------
# Netlify can inject its own "Powered by Netlify" badge (and a matching
# pre-launch toolbar) into any public site on a free-tier project — see
# https://docs.netlify.com/manage/projects/powered-by-netlify-badge/. There
# is no API field to turn it off (its own OpenAPI spec has nothing named
# "badge" anywhere on the Site object), and asking every teacher to find the
# toggle in their own Netlify dashboard, per section, forever, is not a real
# fix. Netlify's docs name the one lever that IS automatic: the badge only
# renders through an inline <script> injected at their edge, and a
# Content-Security-Policy whose script-src omits 'unsafe-inline' makes the
# browser refuse to run it — "Neither the badge nor the pre-launch toolbar
# appears, and no other project functionality is affected."
#
# The risk with a blanket policy like that is breaking a site's OWN inline
# scripts. Rather than hand-maintain a fixed allow-list (which would go
# stale the moment Quartz changes its bundling, or miss a teacher who embeds
# a <script> of their own), this scans the actual built HTML at deploy time
# and allows exactly what is really there, by content hash. That is a
# behaviour, not a fixed list — it holds even if Quartz's own scripts change
# on a version bump, and it does not depend on knowing in advance what a
# teacher chose to embed.
#
# The scanning logic itself lives in netlify_badge.py (sibling module) — the
# marketing site's own Netlify deploy (website/netlify_deploy.py) is exposed
# to the identical badge and shares this implementation rather than carrying
# a second copy. Re-exported here so this module's own callers, and
# test_deploy_netlify_headers.py's `deploy._collect_inline_script_policy` /
# `deploy.write_netlify_headers_file`, keep resolving unchanged.
from netlify_badge import _collect_inline_script_policy, write_netlify_headers_file  # noqa: E402


# ---------- Delta deploy helpers ----------
def _sha1_bytes(data: bytes) -> str:
    h = hashlib.sha1()
    h.update(data)
    return h.hexdigest()

def _sha1_file(path: Path, bufsize: int = 1024 * 1024) -> str:
    h = hashlib.sha1()
    with path.open("rb") as f:
        while True:
            b = f.read(bufsize)
            if not b:
                break
            h.update(b)
    return h.hexdigest()

def _iter_public_files(root: Path):
    for p in sorted(root.rglob("*")):
        if p.is_file():
            # skip obvious junk
            name = p.name.lower()
            if name in {".ds_store"}:
                continue
            yield p

def _remote_path_for(root: Path, file_path: Path) -> str:
    rel = file_path.relative_to(root).as_posix()
    return "/" + rel  # Netlify expects leading slash

# Page addresses on Netlify (#628, contracts/shared-rules.json ->
# netlifyPageAddresses): the bytes Netlify is sent for a page, sitemap or feed
# whose links were lower-cased in memory, by the digest the manifest named
# them with. Content-addressed, so an entry can never hand over the wrong
# bytes; _upload_required_files reads it, and a file not in it is sent as it
# is on disk. public/ itself is never written, so a Cloudflare destination in
# the same publish, a folder publish and the preview get the build's bytes.
_SERVED_BYTES_BY_DIGEST: dict[str, bytes] = {}


def _build_files_manifest(root: Path, own_host: str = "") -> tuple[dict, dict]:
    """
    Return:
      - files_map: { "/path/on/site": "sha1digest" }
      - sha_to_pairs: { "sha1": [(remote_path, relative_local_path), ...] }

    Netlify only. A page's digest is of the bytes Netlify is SENT: its
    same-site page links lower-cased (#628, netlify_paths.served_file, with
    `own_host` the section's address for its absolute links).
    """
    files_map: dict[str, str] = {}
    sha_to_pairs: dict[str, list[tuple[str, str]]] = {}
    _SERVED_BYTES_BY_DIGEST.clear()
    host = netlify_paths.own_host_of(own_host)
    for f in _iter_public_files(root):
        remote = _remote_path_for(root, f)
        relative = f.relative_to(root).as_posix()
        if netlify_paths.rewrites(relative):
            on_disk = f.read_bytes()
            served = netlify_paths.served_file(relative, on_disk, host)
            digest = _sha1_bytes(served)
            if served != on_disk:
                _SERVED_BYTES_BY_DIGEST[digest] = served
        else:
            digest = _sha1_file(f)
        files_map[remote] = digest
        sha_to_pairs.setdefault(digest, []).append((remote, f.relative_to(root).as_posix()))
    return files_map, sha_to_pairs

def create_delta_deploy(site_id: str, token: str, root: Path, draft: bool = False, async_req: bool = False, own_host: str = "") -> dict:
    """
    Step 1: POST /sites/{site_id}/deploys with {"files": { "/path": "sha1", ... }}
    Returns a list of "required" digests to upload via PUTs.
    """
    files_map, sha_to_pairs = _build_files_manifest(root, own_host)
    payload = {"files": files_map}
    if draft:
        payload["draft"] = True
    if async_req:
        payload["async"] = True
    deploy = netlify_api("POST", f"/sites/{site_id}/deploys", token, payload=payload)
    deploy["_sha_to_pairs"] = sha_to_pairs  # carry through for upload/diagnostics
    return deploy

def _upload_required_files(deploy_id: str, token: str, root: Path, required_shas: list[str], sha_to_pairs: dict[str, list[tuple[str, str]]]):
    """
    Step 2: PUT each required file to /deploys/{deploy_id}/files/<path>
    Only one path per required digest is necessary.
    """
    if not required_shas:
        print(" No file uploads needed (all content already present on Netlify).", flush=True)
        return

    items_to_upload = []
    for sha in required_shas:
        pairs = sha_to_pairs.get(sha) or []
        if not pairs:
            print(f"⚠️ Netlify requested unknown digest {sha[:8]}…; skipping.", flush=True)
            continue
        remote_path, local_rel = pairs[0]
        local_file = root / local_rel
        if not local_file.exists():
            print(f"⚠️ Missing local file for {remote_path}; skipping.", flush=True)
            continue
        encoded_path = urllib.parse.quote(remote_path.lstrip("/"), safe="/")
        # The bytes the manifest's digest was taken of (#628): a page whose
        # links were lower-cased for Netlify goes up as that, never as the
        # file on disk, or Netlify would hold content its digest does not name.
        items_to_upload.append((encoded_path, local_file, _SERVED_BYTES_BY_DIGEST.get(sha)))

    uploaded = 0
    total = len(items_to_upload)
    import concurrent.futures
    import threading

    # Set by a Cancel, so that an upload waiting to retry gives up instead.
    stop_uploading = threading.Event()

    def _upload_one(item):
        # Netlify rate-limits the upload endpoint, and concurrent PUTs reach
        # that limit far sooner than the old serial loop did — measured live:
        # 318 files at 10 workers died on the first 429 and failed the whole
        # deploy. A 429 (or a transient 5xx/timeout) is therefore an expected
        # event here, not an error: back off — honouring Retry-After when
        # Netlify names a wait — and try that file again.
        enc_path, loc_file, served = item
        if served is not None:
            data = served
        else:
            with loc_file.open("rb") as f:
                data = f.read()
        headers = {"Content-Type": "application/octet-stream"}
        delay = 1.0
        last_error: Exception | None = None
        for attempt in range(6):
            try:
                netlify_api("PUT", f"/deploys/{deploy_id}/files/{enc_path}", token, headers=headers, data=data)
                return
            except RuntimeError as e:
                msg = str(e)
                retryable = any(f"Netlify API error {code}" in msg for code in (429, 500, 502, 503, 504))
                if not retryable:
                    raise
                last_error = e
                wait = delay
                cause = getattr(e, "__cause__", None)
                retry_after = None
                try:
                    if cause is not None and getattr(cause, "headers", None):
                        retry_after = cause.headers.get("Retry-After")
                except Exception:
                    retry_after = None
                if retry_after:
                    try:
                        wait = max(wait, float(retry_after))
                    except ValueError:
                        pass
                # Waits for the back-off, or for a Cancel — whichever
                # comes first. After a Cancel, this file is not tried again.
                if stop_uploading.wait(min(wait, 30.0)):
                    return
                delay *= 2
            except (urllib.error.URLError, TimeoutError) as e:
                # Socket timeout or drop mid-upload; the file is small, retry it.
                last_error = e
                if stop_uploading.wait(min(delay, 30.0)):
                    return
                delay *= 2
        raise RuntimeError(f"Upload of {enc_path} kept failing after retries: {last_error}") from last_error

    # 5 workers, not 10: with retries in place 10 still converges, but it
    # spends most of its time backing off — 5 stays under the limit.
    max_workers = min(5, max(1, len(items_to_upload)))
    executor = concurrent.futures.ThreadPoolExecutor(max_workers=max_workers)
    try:
        futures = {executor.submit(_upload_one, item): item for item in items_to_upload}
        for future in concurrent.futures.as_completed(futures):
            future.result()
            uploaded += 1
            if uploaded % 25 == 0 or uploaded == total:
                print(f" …uploaded {uploaded}/{total} required files", flush=True)
    except KeyboardInterrupt:
        # A Cancel (the app's ^C) lands here, in this thread. Leaving a
        # `with` block would have waited for the executor to RUN every
        # upload still queued — measured: 25 of 40 files went up after the
        # Cancel — and a Netlify deploy whose required files all arrive goes
        # live. So drop the queue and stop retrying: only the uploads already
        # in flight (at most max_workers) finish, the deploy is left waiting
        # for files that never come, and the published site stays as it was
        # (GitHub #259; documentation/05 → "Stopping a build").
        stop_uploading.set()
        executor.shutdown(wait=False, cancel_futures=True)
        raise
    finally:
        executor.shutdown(wait=True)

    print(f"⬆️ Uploaded {uploaded} file(s) required by Netlify.", flush=True)

# ---------- Diagnostics (new) ----------
_IMG_EXT  = {"jpg","jpeg","png","gif","webp","svg","bmp","tiff","ico","avif"}
_FONT_EXT = {"woff","woff2","ttf","otf","eot"}
_SCRIPT_EXT = {"js","mjs"}
_STYLE_EXT = {"css"}
_HTML_EXT = {"html","htm"}
_DATA_EXT = {"json","xml","txt","map","csv"}
_MEDIA_EXT = {"mp4","mp3","wav","ogg","webm","m4a"}

def _category_for(rel: str) -> str:
    ext = rel.rsplit(".", 1)[-1].lower() if "." in rel else ""
    if ext in _IMG_EXT: return "images"
    if ext in _FONT_EXT: return "fonts"
    if ext in _SCRIPT_EXT: return "scripts"
    if ext in _STYLE_EXT: return "styles"
    if ext in _HTML_EXT: return "html"
    if ext in _DATA_EXT: return "data"
    if ext in _MEDIA_EXT: return "media"
    return "other"

def print_required_diagnostics(required_shas: list[str], sha_to_pairs: dict[str, list[tuple[str, str]]], public_dir: Path, public_dir_as_named: Path | None = None):
    """
    Summarize and persist the 'required' list from Netlify.
    Writes full, ordered list to: public/_required_last_deploy.txt
    """
    items: list[tuple[str,str,str]] = []  # (sha, remote_path, local_rel)
    for sha in required_shas:
        pairs = sha_to_pairs.get(sha) or []
        if not pairs:  # shouldn't happen
            items.append((sha, "", ""))
        else:
            items.append((sha, pairs[0][0], pairs[0][1]))

    # Counts by category
    cat = Counter(_category_for(rel) for _, _, rel in items)
    total = len(items)
    print("\n Diagnostics: Breakdown of 'required' files")
    for k in ("html","styles","scripts","data","images","fonts","media","other"):
        if cat.get(k):
            print(f" • {k:7s}: {cat[k]}")
    print(f" • total : {total}")

    # Show a small sample (up to 30)
    print("\n Sample (first up to 30 paths Netlify requested):")
    for sha, _, rel in items[:30]:
        print(f" - {rel} [{sha[:8]}…]")

    # Persist full list
    # Written INTO the built tree, but naming the path the teacher knows:
    # `.merged_output` is a link out of the working folder on the mac, and the
    # resolved form is an Application Support path they have never seen.
    named = public_dir_as_named or public_dir
    out = public_dir / "_required_last_deploy.txt"
    try:
        with out.open("w", encoding="utf-8") as f:
            f.write(f"Required files for last deploy — generated {NOW.isoformat(timespec='seconds')}\n")
            f.write(f"Public root: {named}\n\n")
            f.write("Count by category:\n")
            for k in ("html","styles","scripts","data","images","fonts","media","other"):
                if cat.get(k):
                    f.write(f" - {k:7s}: {cat[k]}\n")
            f.write(f" - total : {total}\n\n")
            f.write("Full list (sha remote_path local_rel):\n")
            for sha, remote, rel in items:
                f.write(f"{sha} {remote} {rel}\n")
        # The path the teacher knows, not the one it resolves to — the same
        # rule as every other message here, and the third place it had to be
        # applied before it was actually true everywhere.
        print(f"\n Wrote full list to: {named / out.name}")
    except Exception as e:
        print(f"⚠️ Could not write diagnostics file: {e}")

# ---------- Main ----------

# ---------------------------------------------------------------------------
# #379: the published-pages record
# ---------------------------------------------------------------------------
VISIBLE_PAGES_FILE = ".visible-pages.json"
BUILD_ID_FILE = ".build-id"


def record_published_pages(course_dir: Path, section_dir: Path, section, destination: str,
                           printer=print) -> Path | None:
    """
    After ONE destination's upload succeeded: add a fragment to the section's
    published-pages record naming every page the uploaded site shows
    (`contracts/file-formats.json` -> `publishedPagesRecord`). A page listed
    there has been on a site students could reach, so when it is hidden and
    later published again it keeps its date (`class-planning.json` ->
    `datingPagesAClassBrings.publishedBeforeIsRecorded`).

    One fragment per destination rather than one file rewritten: a Netlify
    success followed by a failed Cloudflare secondary DID put the pages in
    front of students, and fragments cannot lose each other when two publishes
    run at once. The list is the build's own (`visiblePagesList`), written only
    after that build succeeded; it is recorded only when its build id is the
    id of the build the site folder belongs to, so a list from an earlier build
    is never taken for this site's. Never fails a publish that has already
    happened: a record that could not be written costs, at worst, one page
    taking its class's date once.
    """
    listing = section_dir / VISIBLE_PAGES_FILE
    id_file = section_dir / BUILD_ID_FILE
    try:
        data = json.loads(listing.read_text(encoding="utf-8"))
        current = id_file.read_text(encoding="utf-8").strip()
    except (OSError, ValueError):
        return None
    if not current or data.get("buildId") != current:
        return None
    try:
        # By the type course_config.json has: both apps look for these names.
        name = contracts.section("file-formats", "publishedPagesRecord", "recordNames", destination)
    except contracts.ContractMissing as error:
        printer(f"⚠️  Could not note which pages this website now shows: {error}")
        return None
    folder = course_dir / ".publish_state" / f"section{section}.published-pages"
    target = folder / f"{moment_now()}-{name}.json"
    temporary = folder / f".{target.name}.{os.getpid()}.tmp"
    try:
        folder.mkdir(parents=True, exist_ok=True)
        temporary.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
        os.replace(temporary, target)
    except OSError as error:
        printer(f"⚠️  Could not note which pages this website now shows: {error}")
        return None
    return target


def moment_now() -> str:
    return dt.datetime.now(dt.timezone.utc).strftime("%Y%m%dT%H%M%SZ")


def note_when_served(fragment: Path | None) -> None:
    """Adds `servedAt` to a fragment of this deploy's: the website itself has
    just been seen to give visitors the new version. GitHub may show the old
    one for ten minutes more, which the website check counts from here
    (shared-rules.json -> websiteCheck.newVersion). One that cannot be written
    makes the check compare each page for longer, never the deploy fail."""
    if fragment is None:
        return
    temporary = fragment.with_name(f".{fragment.name}.{os.getpid()}.tmp")
    try:
        data = json.loads(fragment.read_text(encoding="utf-8"))
        data["servedAt"] = moment_now()
        temporary.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
        os.replace(temporary, fragment)
    except (OSError, ValueError):
        return


def _build_id_of(section_dir: Path) -> str:
    try:
        return (section_dir / BUILD_ID_FILE).read_text(encoding="utf-8").strip()
    except OSError:
        return ""


def note_cloudflare_refusals(section_dir: Path, course_code: str, section, oversized: list,
                             printer=print) -> None:
    """The files Cloudflare Pages refuses, as the section's Problems record
    has them (#717: sectionProblems.deployRefusals); none clears them."""
    section_problems.record_deploy_refusals(section_dir, _build_id_of(section_dir), course_code,
                                            section, oversized, printer=printer)


def deploys_to_cloudflare(course_dir: Path) -> bool:
    """Whether the course still sends a site to Cloudflare Pages, first or
    as well (file-formats.json: deploy_target, additional_deploy_targets).
    True when the settings cannot be read, so a refusal is never cleared on
    a guess."""
    try:
        config = json.loads((course_dir / "course_config.json").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return True
    return section_problems.cloudflare_is_a_destination(config)


ONE_PAGE_NO_SITE = ("This section has no website on {host} yet, so there is no class site "
                    "for one page to stand in for. Nothing was uploaded.")

# #1071 D4e: the message Plantoir's one page carries on Cloudflare Pages
# (the app's UndoOnePage.cloudflareMessage says the same, letter for letter).
ONE_PAGE_COMMIT_MESSAGE = "Plantoir one page"

def upload_one_page(folder: Path, course_dir: Path, section_dir: Path, section: str, target: str,
                    keep_in: Path | None = None) -> None:
    """#1071 D4c: upload `folder` (Plantoir's one page, made by the app) to
    the website this section's record names, through the same upload a
    deploy uses, and print its PLANTOIR_DEPLOY_REPLACED: line. For Plantoir's
    own use: an Undo of a section's first deploy stands it in for the class
    site. Never builds, never makes a site (no record: refused, exit 1),
    never records the pages as published, never touches the built site.
    Netlify's is uploaded as a draft, so nothing changes on the website until
    Plantoir makes that version live by Netlify's own restore; Cloudflare
    Pages has no draft that can be made live later, so its upload is live
    when it finishes. The token comes only from the environment."""
    if not folder.is_dir() or not (folder / "index.html").is_file():
        print(f"❌ No page to upload at {folder}. Nothing was uploaded.")
        sys.exit(1)
    if target == "github":
        upload_one_page_to_github(folder, course_dir, section, keep_in)
        return
    if target == "cloudflare":
        token = os.getenv("CLOUDFLARE_API_TOKEN")
        marker = load_cloudflare_marker(course_dir, section)
        if not marker or not marker.get("name"):
            print("❌ " + ONE_PAGE_NO_SITE.format(host="Cloudflare"))
            sys.exit(1)
        if not token:
            print("❌ Cloudflare token missing. Nothing was uploaded.")
            sys.exit(1)
        account_id = os.getenv("CLOUDFLARE_ACCOUNT_ID") or discover_cloudflare_account(token)
        project_name = marker["name"]
        before = cloudflare_live_deployment(token, account_id, project_name)
        try:
            after = deploy_to_cloudflare(folder, project_name, token, account_id,
                                         commit_message=ONE_PAGE_COMMIT_MESSAGE)
        except Exception as e:
            print("❌ The page could not be uploaded to Cloudflare.")
            print(f" Details: {e}")
            sys.exit(1)
        if not after:
            print("❌ Cloudflare did not say which version it made. Nothing more was done.")
            sys.exit(1)
        record_cloudflare_deploy(course_dir, section, after, before)
        print_what_the_deploy_replaced({"destination": "cloudflare_pages", "project": project_name,
                                        "before": before, "after": after})
        return
    token = os.getenv("NETLIFY_AUTH_TOKEN")
    marker = load_netlify_marker(course_dir, section_dir, section)
    site_id = marker.get("id") if marker else None
    if not site_id:
        print("❌ " + ONE_PAGE_NO_SITE.format(host="Netlify"))
        sys.exit(1)
    if not token:
        print("❌ Netlify token missing. Nothing was uploaded.")
        sys.exit(1)
    before, before_created = netlify_live_deploy(site_id, token)
    try:
        made = create_delta_deploy(site_id, token, folder, draft=True, async_req=False)
        deploy_id = made.get("id")
    except Exception as e:
        print("❌ The page could not be uploaded to Netlify.")
        print(f" Details: {e}")
        sys.exit(1)
    if not deploy_id:
        print("❌ Netlify did not say which version it made. Nothing more was done.")
        sys.exit(1)
    try:
        _upload_required_files(deploy_id, token, folder, made.get("required") or [],
                               made.get("_sha_to_pairs") or {})
    except Exception as e:
        print("❌ The page could not be uploaded to Netlify.")
        print(f" Details: {e}")
        sys.exit(1)
    waited = wait_until_netlify_can_publish(deploy_id, token)
    if waited.outcome != "publishable":
        print("❌ " + NETLIFY_WAIT_FAILED[waited.outcome])
        if waited.details:
            print(f" Details: {waited.details}")
        sys.exit(1)
    print_what_the_deploy_replaced({"destination": "netlify", "site": site_id, "before": before,
                                    "beforeCreated": before_created, "after": deploy_id})

# States in which Netlify publishes a draft when asked (#1071, measured on a
# real site 2026-12-17: a draft whose files had all been uploaded read
# "processing" and its restore was refused with 422; about 3 seconds later it
# read "processed" and the restore was taken, as it was at "ready").
NETLIFY_PUBLISHABLE_STATES = ("processed", "ready")

# What upload_one_page prints when the wait does not end publishable: the
# cause as it is, never one sentence for all (review of #899 Mac A, LOW on
# 41cc7a912). The app reads only the exit status.
NETLIFY_WAIT_FAILED = {
    "tokenRefused": "Netlify refused the deploy token while taking in the page. Nothing more was done.",
    "siteGone": "Netlify no longer has this section's website. Nothing more was done.",
    "rejected": "Netlify rejected the page. Nothing more was done.",
    "timedOut": "Netlify did not finish taking in the page. Nothing more was done.",
}


class NetlifyWait:
    """What waiting for a one-page draft ended in: `outcome` is
    "publishable" or a key of NETLIFY_WAIT_FAILED; `details` is the last
    error or state seen (never the token)."""

    def __init__(self, outcome: str, details: str = ""):
        self.outcome = outcome
        self.details = details


def wait_until_netlify_can_publish(deploy_id: str, token: str, seconds: float = 60.0, pause: float = 1.0,
                                   ask=None) -> NetlifyWait:
    """#1071: the one page's version is named only once Netlify will make it
    live, so the Undo's restore is never refused for a draft Netlify is still
    taking in. A refused token (401, 403) or a site that is gone (404) ends
    the wait at once; so do Netlify's final "error" and "rejected" states.

    `seconds` is a ceiling chosen here, not a Netlify limit: about 3 seconds
    was measured on a real site (2026-12-17). Each request is given only the
    time left, so the whole wait never runs past it by more than a moment."""
    if ask is None:
        ask = netlify_api
    deadline = time.monotonic() + seconds
    last_details = ""
    while True:
        left = max(1.0, deadline - time.monotonic())
        state = None
        try:
            state = (ask("GET", f"/deploys/{deploy_id}", token, timeout=left) or {}).get("state")
        except Exception as e:
            text = str(e)
            last_details = text
            if "Netlify API error 401" in text or "Netlify API error 403" in text:
                return NetlifyWait("tokenRefused", text)
            if "Netlify API error 404" in text:
                return NetlifyWait("siteGone", text)
        if state in NETLIFY_PUBLISHABLE_STATES:
            return NetlifyWait("publishable")
        if state is not None:
            last_details = f"the draft's state was {state}"
        if state in ("error", "rejected"):
            return NetlifyWait("rejected", last_details)
        if time.monotonic() >= deadline:
            return NetlifyWait("timedOut", last_details)
        time.sleep(pause)

def main():
    p = argparse.ArgumentParser(
        description="Deploy a built section site — to Netlify by delta (file-digest) upload, to Cloudflare Pages, or to GitHub Pages."
    )
    p.add_argument("--host-os", choices=["windows","mac","linux","unknown"], default="unknown",
                   help="Host OS passed by deploy launchers")
    p.add_argument("--target", choices=["netlify", "cloudflare", "github"], default="netlify",
                   help="Where to deploy. Defaults to netlify.")
    p.add_argument("--course", required=True, help="Course code, e.g., ICS3U")
    p.add_argument("--section", required=True, help="Section number, e.g., 1")
    p.add_argument("--diagnose", action="store_true",
                   help="Print a breakdown of required files and save list to _required_last_deploy.txt")
    p.add_argument("--non-interactive", action="store_true",
                   help="Refuse rather than ask. For a deploy set to happen on its own, where "
                        "nobody is there to answer. Exits 3 if a question comes up.")
    # optional team slug flag (advanced users only)
    p.add_argument("--team", "--team-slug", dest="team", default=None,
                   help="Netlify team slug (advanced). If omitted, your personal team is used.")
    p.add_argument("--one-page", dest="one_page", default=None,
                   help="Plantoir's own use (#1071 D4c): upload this folder to the section's "
                        "website instead of its built site, and nothing else.")
    p.add_argument("--report-preflight-changes", metavar="FILE", default=None,
                   help="Plantoir's own use (#1097): a rebuild this deploy makes writes nothing "
                        "inside the course, and writes what it would have changed to this file.")
    p.add_argument("--keep-replaced-in", metavar="FOLDER", default=None,
                   help="Plantoir's own use (#669), GitHub Pages only: keep there the website this "
                        "deploy replaces, so that Undo Deploy can send it again.")
    p.add_argument("--put-back-version", metavar="VERSION", default=None,
                   help="Plantoir's own use (#669), GitHub Pages only: send this kept version again, "
                        "and nothing else.")
    p.add_argument("--replacing", metavar="VERSION", default=None,
                   help="With --put-back-version: the version the website must still show.")
    args = p.parse_args()
    keep_in = Path(args.keep_replaced_in) if args.keep_replaced_in else None
    if (keep_in or args.put_back_version or args.replacing) and args.target != "github":
        p.error("--keep-replaced-in, --put-back-version and --replacing go with --target github")
    if args.put_back_version and not (args.replacing and keep_in):
        p.error("--put-back-version needs --replacing and --keep-replaced-in")
    if args.replacing and not args.put_back_version:
        p.error("--replacing goes with --put-back-version")

    global _REPORT_PREFLIGHT_CHANGES
    _REPORT_PREFLIGHT_CHANGES = args.report_preflight_changes
    global _HOST_OS
    _HOST_OS = getattr(args, 'host_os', 'unknown')

    global NON_INTERACTIVE
    NON_INTERACTIVE = bool(getattr(args, 'non_interactive', False))

    # A course kept for reference is never deployed. FIRST — before the
    # section directory and the built site are looked for, so a reference
    # course with no build yet is told the real reason rather than "run the
    # preview first", which is advice that leads nowhere.
    #
    # This covers every caller that reaches the container: the launchers on
    # both platforms, a scheduled run, and anyone running this file by hand.
    # It does NOT cover deploy.sh's --to-folder branch, which publishes on the
    # host and exits before this is entered — that door has its own check, in
    # the launcher, and verify.sh greps both launchers for it.
    course_dir = toolchain_paths.COURSES_DIR / args.course
    if reference_course.cannot_tell(course_dir):
        # FAIL CLOSED, the same way the launchers do: a settings file that is
        # there and will not open is not a settings file that says no.
        for line in reference_course.cannot_tell_lines(course_dir, args.course, "Nothing was deployed."):
            print(line)
        sys.exit(1)
    if reference_course.is_reference(course_dir):
        print("❌ " + reference_course.refusal_sentence(
            reference_course.display_code(course_dir)
        ))
        sys.exit(1)

    # Keep .gitignore hygiene and migrate *profile only* from legacy if present.
    _ensure_courses_gitignore()
    # (Do NOT migrate or touch any token stores here; host launcher handles that.)

    # Path: /teaching/courses/<COURSE>/.merged_output/section<SECTION>
    # Named and resolved separately. `.merged_output` is a symlink to a builds
    # folder outside the working folder on the mac, so the resolved path is an
    # Application Support path a teacher has never seen — while the one they
    # know, and the one every message and every other script names, is the one
    # under courses/. Resolve for the work; say the name in the messages.
    section_dir_as_named = toolchain_paths.merged_output_root(
        toolchain_paths.COURSES_DIR / args.course
    ) / f"section{args.section}"
    section_dir = section_dir_as_named.resolve()
    if args.put_back_version:
        # Nothing about the built site is looked at, as for the one page.
        put_back_on_github(course_dir, str(args.section), args.put_back_version, args.replacing, keep_in)
        return
    if args.one_page:
        # Before anything about the built site is looked at: the one page
        # stands in for it and never replaces it on disk (#1071 D4c).
        upload_one_page(Path(args.one_page), course_dir, section_dir, str(args.section), args.target, keep_in)
        return
    if not section_dir.exists():
        print(f"❌ Section directory not found: {section_dir_as_named}")
        print(f" Please run the preview/build first:")
        print(f"{_cmd_example('preview', args.course, args.section, _HOST_OS)}")
        sys.exit(1)

    # Require the built site (public/)
    public_dir = section_dir / "public"
    public_dir_as_named = section_dir_as_named / "public"
    if not public_dir.exists() or not any(public_dir.iterdir()):
        print(f"❌ Built site not found at: {public_dir_as_named}")
        print(" If you have just built, check this section still has its front page.")
        print(" A section without one produces no website, so there is nothing to deploy.")
        print(f" Please build before deploying.\n For example:")
        print(f"{_cmd_example('preview', args.course, args.section, _HOST_OS)}")
        sys.exit(1)

    # A PREVIEW build must never reach the public site. Serve mode bakes a
    # live-reload client — new WebSocket('ws://localhost:<port>') — into every
    # page; on the published site that script makes browsers ask permission to
    # "access other apps and services on this device". Since previewing is the
    # documented way to produce public/, detect the client and quietly re-emit
    # a production build from the same merged sources before uploading.
    # Every page, not just the front one. Serve mode bakes the client into all
    # of them and the built tree is replaced file by file, so a clean
    # `index.html` in front of stale preview pages is a real state — and
    # reading only the front page meant that state was published without a
    # rebuild. Stops at the first match, so a genuine preview build costs one
    # file. Found by review on 2026-09-05.
    #
    # WHAT is looked for is the contract's rule (app-rules.json ->
    # buildFreshness.previewBuild.signature), read from the contract rather
    # than retyped: the client's script TAG followed by its first statement,
    # with only whitespace between (#291). The bare address "ws://localhost:"
    # was the rule until 2026-09-26, and any page whose note MENTIONS it
    # carries that too, so such a course was rebuilt on every publish. A page's
    # own words cannot produce the raw tag, because Quartz writes "<" as "&lt;"
    # in text and in attributes. Pages are read as BYTES and whole: the rule is
    # about bytes, and Quartz puts the tag and the statement on different lines.
    # One Python reading of the rule, shared with the deploy's own question
    # (#768): toolchain_paths.site_carries_preview_client.
    is_preview_build = toolchain_paths.site_carries_preview_client(public_dir)
    if is_preview_build:
        print(" Preview build detected (live-reload client) — rebuilding for production…")
        rebuild_for_production(args.course, str(args.section), _HOST_OS)

    # Determine course dir (for stable marker). NOT derived from section_dir's
    # ancestry (".../<COURSE>/.merged_output/section#", climbing two levels) —
    # that assumption breaks under Windows' native PLANTOIR_BUILD_ROOT layout,
    # where merged_output_root() moves the build tree OUT of the working
    # folder entirely and does not nest a ".merged_output" level, so section_dir
    # is only one level below the build root rather than two. Climbing two
    # levels there landed on the build root's OWN parent, not the course —
    # found because it silently wrote (and looked for) the Netlify/Cloudflare
    # site marker in the wrong place, so every Windows deploy created a brand
    # new site instead of reusing the one from last time, and "has this
    # section ever been deployed" always read false (blocking Schedule a
    # deploy on a section that plainly just deployed). COURSES_ROOT / course
    # code is unambiguous regardless of where the build output lives.
    course_dir = COURSES_ROOT / args.course

    # The surname exists ONLY to name a NEW site, so it is merely LOADED
    # here — never prompted for. A deploy to a section that already has its
    # site must ask no questions at all: prompting eagerly meant every
    # deploy on a machine with no saved surname stopped for input, and in
    # the GUI a missed or cancelled dialog read as "deploys are broken".
    # The prompt happens at the one place a name is actually being chosen.
    try:
        teacher_last_name = load_teacher_last_name()
    except Exception:
        teacher_last_name = None

    # The path the teacher knows, not the one it resolves to. On the mac
    # `.merged_output` is a link out of the working folder, so the resolved
    # form names an Application Support folder they have never seen — and the
    # failure explainer's own contract case pins the courses/ spelling.
    print(f" Deploying from local build: {public_dir_as_named}")
    print(f" Timestamp TZ offset: {NOW.strftime('%z')}")

    # Everything above is target-independent: the same built folder is what
    # gets published wherever it goes.
    if args.target == "cloudflare":
        replaced, account_id = publish_to_cloudflare(
            public_dir=public_dir,
            course_dir=course_dir,
            course_code=args.course,
            section=str(args.section),
            teacher_last_name=teacher_last_name,
        )
        # Only reached when the upload succeeded: every failure above exits.
        cancel = say_the_deploy_is_complete(
            DEPLOY_COMPLETE, replaced,
            lambda: record_published_pages(course_dir, section_dir, args.section, "cloudflare_pages"))
        # Last of all, once everything the deploy has to say is said (#1136).
        sys.stdout.flush()
        cancel.may_cut_short(lambda: delete_old_cloudflare_versions(
            course_dir, args.section, account_id, replaced["project"], replaced["after"]))
        cancel.nothing_is_left()
        return

    if args.target == "github":
        replaced = publish_to_github(
            public_dir=public_dir,
            course_dir=course_dir,
            course_code=args.course,
            section=str(args.section),
            teacher_last_name=teacher_last_name,
            keep_in=keep_in,
        )
        cancel = say_the_deploy_is_complete(github_pages.rules()["progress"]["done"], replaced)
        if not deploys_to_cloudflare(course_dir):
            note_cloudflare_refusals(section_dir, args.course, args.section, [])
        cancel.nothing_is_left()
        return

    # --- Token handling (new, simplified) ---
    # Only read from environment; host launcher (deploy.sh/.ps1) must inject it.
    netlify_token = os.getenv("NETLIFY_AUTH_TOKEN")
    if not netlify_token:
        print("❌ Netlify token missing.")
        print(" This script now expects the token to be passed via environment by the host launcher.")
        print(" If you ran this directly, create a Personal Access Token here:")
        print("   https://app.netlify.com/user/applications#personal-access-tokens")
        print(" Then set it as NETLIFY_AUTH_TOKEN and re-run via your platform launcher:")
        print(f"   {_cmd_example('deploy', args.course, args.section, _HOST_OS)}")
        sys.exit(1)

    # Discover or create the Netlify site (no repo link)
    site_marker = load_netlify_marker(course_dir, section_dir, args.section)
    # Remembered before the 404 branch below can clear it: "never published"
    # and "the site was deleted at the other end" both end with no marker, and
    # they are different things to tell a teacher.
    marker_existed = site_marker is not None
    # A site this deploy makes shows nothing before it (#1071 D1).
    site_just_made = False
    site_id = None
    site_url = None
    if site_marker:
        site_id = site_marker.get("id")
        site_url = site_marker.get("url") or site_marker.get("admin_url")
        # Verify that the site actually exists on Netlify with this token
        if site_id:
            try:
                live_site = netlify_api("GET", f"/sites/{site_id}", netlify_token)
                site_url = live_site.get("ssl_url") or live_site.get("url") or site_url
                print(" Using existing Netlify site for this section.")
                if site_url:
                    print(f" Site: {site_url}")
            except RuntimeError as e:
                if "404" in str(e):
                    print(f"⚠️ Saved Netlify site ({site_id}) was not found on Netlify.")
                    print(" Creating a fresh Netlify site for this section…")
                    site_marker = None
                    site_id = None
                    site_url = None
                else:
                    raise

    if not site_marker:
        # REFUSED HERE, rather than three questions later, because this is the
        # point at which the situation is known and can be described. Two ways
        # to arrive: the section has never been published to Netlify, or the
        # site it was pinned to no longer exists at the other end (deleted on
        # Netlify at some point), and the 404 branch above has just cleared the
        # marker. The second is the one that stopped a real harness run dead,
        # and a teacher who reads "has never been published" about a section
        # they published all last term would go looking in the wrong place.
        #
        # ScheduledDeploy.Problem in both apps already refuses to SCHEDULE a
        # section that has never been deployed, for exactly this reason — so
        # the first case should be unreachable from a scheduled run and is
        # covered anyway, because "should be unreachable" is not a thing to
        # publish somebody's website on.
        if NON_INTERACTIVE:
            refuse_to_ask(
                ("What should this section's website be called?"
                 if not marker_existed else
                 "The website this section used to deploy to no longer exists. "
                 "What should the new one be called?"),
                "Deploy this section once from Plantoir, where you can answer it, "
                "and it can deploy on its own after that.")

        # A site is about to be NAMED — the one moment the surname is
        # useful. On a terminal this asks (once, then it is saved); anywhere
        # non-interactive it stays None and the name simply omits it.
        if teacher_last_name is None:
            try:
                teacher_last_name = get_or_prompt_teacher_last_name()
            except Exception:
                teacher_last_name = None
        team_slug = args.team  # <-- use CLI flag; no interactive prompt
        if team_slug:
            print(f" Using Netlify team: {team_slug}")
        try:
            site = maybe_create_netlify_site_simple(
                token=netlify_token,
                team_slug=team_slug,
                course_code=args.course,
                section=str(args.section),
                teacher_last_name=teacher_last_name
            )
            save_netlify_marker(course_dir, args.section, site)
            site_just_made = True
            site_id = site.get("id")
            site_url = site.get("ssl_url") or site.get("url")
            admin_url = site.get("admin_url")
            print(" Netlify site created.")
            if site_url:
                print(f" Live URL: {site_url}")
            if admin_url:
                print(f" Admin: {admin_url}")
        except Exception as e:
            print("❌ Failed to create Netlify site.")
            print(f" Details: {e}")
            sys.exit(1)

    if not site_id:
        print("❌ Could not determine Netlify site ID.")
        sys.exit(1)

    # The address this site is built for: the teacher's own domain for the
    # section's NETLIFY destination when one is recorded, else Netlify's own
    # (whose ssl_url is the custom domain only once it is attached there) -
    # #799's third review, H1. The same address names the site's own links
    # on the way up (own_host, below).
    target_domain = leg_custom_domain(course_dir, args.section, "netlify") or clean_base_url(site_url)
    # Called with no address too (#746): it is also where a site an earlier
    # version of Plantoir built is built again, and that must not depend on
    # Netlify having said where the site lives.
    ensure_base_url_and_rebuild(section_dir, target_domain, args.course, str(args.section), _HOST_OS)

    # Netlify can add its own "Powered by Netlify" badge to a free-tier
    # site — this rule keeps it off without touching anything students see.
    # Must run after any rebuild above and before the manifest below, so the
    # file it writes is part of what gets uploaded.
    # Live input (#583): BEFORE the badge rule below, which keeps the lines
    # it did not write, so both blocks reach Netlify; after any rebuild
    # above, which would take the file away (codeRunnerBlocks.isolation).
    isolation_headers.publish_headers(public_dir, "netlify")

    print("\n Netlify can add its own advertisement badge to free-plan sites.")
    print(" Writing a website rule that keeps it off your students' pages…")
    protected_scripts = write_netlify_headers_file(public_dir)
    print(f" (That rule also checked the {protected_scripts} script(s) already on this")
    print(" site, so nothing on the page stops working.)")

    # What the website shows just before this upload (#1071 D1): read here,
    # never after the upload, which would read the new deploy.
    if site_just_made:
        before, before_created = None, None
    else:
        before, before_created = netlify_live_deploy(site_id, netlify_token)

    # Always delta deploy to PRODUCTION (as requested)
    print(" Preparing delta deploy manifest…")
    try:
        # Its page links lower-cased on the way up (#628): the section's own
        # address is what an absolute link, the sitemap and the feed name.
        manifest_resp = create_delta_deploy(site_id, netlify_token, public_dir, draft=False, async_req=False, own_host=target_domain)
        deploy_id = manifest_resp.get("id")
        required = manifest_resp.get("required") or []
        sha_to_pairs = manifest_resp.get("_sha_to_pairs") or {}
        print(f" Netlify requires {len(required)} file(s) for this deploy.")
        if args.diagnose:
            print_required_diagnostics(required, sha_to_pairs, public_dir, public_dir_as_named)
        _upload_required_files(deploy_id, netlify_token, public_dir, required, sha_to_pairs)
        print("✅ Delta deploy created (production).")
        if deploy_id:
            print(f" Deploy ID: {deploy_id}")
        if site_url:
            print(f" Site URL: {site_url}")
    except Exception as e:
        print("❌ Delta deploy failed.")
        print(f" Details: {e}")
        print(" Tip: Check for unusual filenames (control chars) and ensure your token has access to this team/site.")
        sys.exit(1)

    cancel = say_the_deploy_is_complete(DEPLOY_COMPLETE, {
        "destination": "netlify", "site": site_id, "before": before,
        "beforeCreated": before_created, "after": deploy_id},
        # After the upload succeeded, never before (#379): the record says what
        # has been on a site students could reach.
        lambda: record_published_pages(course_dir, section_dir, args.section, "netlify"))
    # A Cloudflare refusal kept in the section's Problems record (#717) goes
    # once the section no longer deploys there: nothing else would ever
    # reach the check that clears it.
    if not deploys_to_cloudflare(course_dir):
        note_cloudflare_refusals(section_dir, args.course, args.section, [])
    cancel.nothing_is_left()

def run_until_stopped():
    """Run main(); a Cancel in the app (its ^C) or Ctrl-C at a terminal leaves
    quietly with exit 130 rather than a Python traceback. GitHub #259, the
    sibling of #223 in build_site.py — see documentation/05-build-pipeline.md
    → "Stopping a build: exit 130, and no traceback".

    It wraps main() rather than living inside it because
    test_deploy_netlify_headers.py reads main()'s own source, so main()'s
    body has to stay where it is. One handler here covers every place a
    publish can be waiting when the Cancel arrives: the production rebuild,
    either question at the keyboard, an upload, and wrangler. Once the deploy
    has said it is complete a Cancel no longer arrives here: the website is out
    (#1136, CancelAfterTheWebsiteIsOut)."""
    try:
        main()
    except KeyboardInterrupt:
        # 130: the status a shell gives an interrupted program, and what
        # docker exec passed on before this change, so a terminal, deploy.sh's
        # `set -e` and deploy.ps1 all see what they saw. The app does not
        # decide by it — its Cancel sets its own flags — so this is about
        # every other reader. Print nothing: the app already says the task
        # was cancelled.
        sys.exit(130)


if __name__ == "__main__":
    run_until_stopped()
