#!/usr/bin/env python3
"""
A site deployed to a folder works on any plain web host (#849, ruling 355):
every link in it names a file that is in the folder, and no page's address
shows `.html`. Reads contracts/shared-rules.json -> folderPageAddresses.

    python3 scripts/test_folder_site.py                  the rule
    python3 scripts/test_folder_site.py --site <public>  over a REAL built site
        (verify.sh step 6): its folder form is made in a temporary folder and
        every address in it is looked up on the disk the way a host with no
        settings looks: that file, or a folder's index.html when the address
        ends with a slash. Nothing else is tried.
"""
import hashlib
import json
import launcher_test_trail  # noqa: F401  a launcher is only read here, never run
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urljoin, urlparse

REPOSITORY_ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(REPOSITORY_ROOT / "scripts"))
os.environ.setdefault("PLANTOIR_CONTRACTS_DIR", str(REPOSITORY_ROOT / "contracts"))

import contracts  # noqa: E402
import folder_site  # noqa: E402

ADDRESSES = {"href", "src", "poster"}
INLINE = re.compile(r"(?is)<script(?![^>]*\ssrc)[^>]*>(.*?)</script>")
STYLES = re.compile(r"(?is)<style\b[^>]*>(.*?)</style>")
STYLE_URL = re.compile(r"""(?i)\burl\(\s*["']?([^"')]+?)["']?\s*\)""")


def the_rule() -> dict:
    return contracts.section("shared-rules", "folderPageAddresses")


class _Tags(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.tags = []

    def handle_starttag(self, tag, attrs):
        self.tags.append((tag, attrs))


def tags_of(text: str) -> list:
    parser = _Tags()
    parser.feed(text)
    parser.close()
    return parser.tags


def address_of(name: str) -> str:
    """Where a plain host serves a file of the folder form."""
    return "/" + (name[:-len("index.html")] if name.rsplit("/", 1)[-1] == "index.html" else name)


def file_at(root: Path, address: str):
    """The file a host with no settings answers with, or None."""
    path = unquote(urlparse(address).path).lstrip("/")
    if path == "" or path.endswith("/"):
        path += "index.html"
    # The listing decides, so a disk that ignores case does not hide a wrong one.
    return path if path in _listing(root) else None


_LISTINGS: dict = {}


def _listing(root: Path) -> set:
    if root not in _LISTINGS:
        _LISTINGS[root] = {p.relative_to(root).as_posix() for p in root.rglob("*") if p.is_file()}
    return _LISTINGS[root]


def own(link: str) -> bool:
    lowered = link.strip().lower()
    return lowered != "" and not lowered.startswith(
        ("http:", "https:", "mailto:", "javascript:", "data:", "tel:", "#", "//"))


def style_addresses(text: str) -> list:
    """Every url(...) of the site's own in a page's <style> and style="" (#1276)."""
    sheets = STYLES.findall(text)
    for _, attributes in tags_of(text):
        for attribute, value in attributes:
            if attribute == "style" and value is not None:
                sheets.append(value)
    found = []
    for sheet in sheets:
        for address in STYLE_URL.findall(sheet):
            if own(address):
                found.append(address)
    return found


def links_that_name_no_file(root: Path) -> tuple:
    """(how many links were looked up, the ones that name no file)."""
    looked_up, missing = 0, []
    for name in sorted(_listing(root)):
        if not name.endswith(".html"):
            continue
        base = "http://site" + "/".join(address_of(name).split("/"))
        text = (root / name).read_text(encoding="utf-8", errors="replace")
        wanted = []
        for tag, attributes in tags_of(text):
            for attribute, value in attributes:
                if attribute in ADDRESSES and value is not None and own(value):
                    wanted.append(value)
        for body in INLINE.findall(text):
            wanted.extend(re.findall(r'fetch\("([^"]+)"\)', body))
        # Only in a page of the site: a tool it carries keeps its own pages.
        if 'data-slug="' in text:
            wanted.extend(style_addresses(text))
        for link in wanted:
            looked_up += 1
            if file_at(root, urljoin(base, link)) is None:
                missing.append(f"{name}: {link}")
    return looked_up, missing


def digest_of_the_tree(root: Path) -> str:
    digest = hashlib.sha256()
    for path in sorted(root.rglob("*")):
        if path.is_file():
            digest.update(path.relative_to(root).as_posix().encode("utf-8") + b"\0")
            digest.update(path.read_bytes())
            digest.update(str(path.stat().st_mtime_ns).encode("ascii"))
    return digest.hexdigest()


def script_addresses(postscript: str, pairs: list):
    """What the site's own scripts make of (page's name, other page's name):
    the sidebar's and search's link, and the site's root. Run by node, from
    the very text of the file; None when this machine has no node."""
    node = shutil.which("node")
    if node is None:
        return None
    way_up = re.search(
        r'plantoirPagePlace\((\w|\$)+\)\.split\("/"\)\.filter\(([\w$]+)=>\2!==""\)\.slice\(0,-1\)\.map\([\w$]+=>"\.\."\)\.join\("/"\)',
        postscript)
    head = postscript[:postscript.index("}\n", postscript.index("function plantoirPageAddress")) + 2]
    slug = re.match(r"plantoirPagePlace\(([^)]+)\)", way_up.group(0)).group(1)
    program = head + (
        "const wayUp = (" + slug + ") => (" + way_up.group(0) + ") || '.'\n"
        "const simple = (s) => { const t = s.replace(/(^|\\/)index$/, '$1'); return t === '' ? '/' : t }\n"
        "const pairs = JSON.parse(require('fs').readFileSync(0, 'utf8'))\n"
        "const made = []\n"
        "for (const [from, to] of pairs) {\n"
        "  const page = plantoirPageAddress(simple(to))\n"
        "  made.push([wayUp(from) + '/' + (page === '/' ? '' : page), wayUp(from) + '/'])\n"
        "}\n"
        "console.log(JSON.stringify(made))\n")
    ran = subprocess.run([node, "-e", program], input=json.dumps(pairs), capture_output=True, text=True, encoding="utf-8", check=True)
    return json.loads(ran.stdout)


def check_site(public: Path) -> tuple:
    """(problems, a summary) for the folder form of a real built site."""
    problems = []
    before = digest_of_the_tree(public)
    with tempfile.TemporaryDirectory() as temporary:
        made = Path(temporary).resolve() / "folder-site"
        started = time.monotonic()
        site = folder_site.make(public, made)
        seconds = time.monotonic() - started
        if digest_of_the_tree(public) != before:
            problems.append("making the folder form changed the built site itself")
        _, today = links_that_name_no_file(public)
        if not today:
            problems.append("the built site's own links all name files, so this check could not fail")
        looked_up, missing = links_that_name_no_file(made)
        # A link that leads nowhere on the built site leads nowhere here too.
        known = set()
        for name in sorted(site.pages):
            text = (public / name).read_text(encoding="utf-8")
            for address in style_addresses(text):
                place = unquote(urlparse(urljoin("http://site/" + name, address)).path).strip("/")
                if place not in site.files:
                    known.add((site.new_name(name), address))
            for tag, attributes in tags_of(text):
                for attribute, value in attributes:
                    if attribute in ADDRESSES and value is not None and own(value):
                        path = urljoin("http://site/" + name, value)
                        decoded = unquote(urlparse(path).path).strip("/")
                        if site.file_for(decoded, False) is None:
                            known.add((site.new_name(name), folder_site.served_address(value, name, site)))
        for line in missing:
            name, link = line.split(": ", 1)
            if (name, link) not in known:
                problems.append(f"names no file: {line}")
        compared = 0
        for name in sorted(site.pages):
            old = (public / name).read_text(encoding="utf-8")
            new = (made / site.new_name(name)).read_text(encoding="utf-8")
            for (attribute, was), (_, now) in zip(data_values(old), data_values(new)):
                compared += 1
                if without_addresses(attribute, was) != without_addresses(attribute, now):
                    problems.append(f"{name}: {attribute} holds no address, and was changed: {was[:80]}")
                left = json.dumps(without_addresses(attribute, was))
                if attribute.startswith("meta ") and without_addresses(attribute, was) is None and attribute != "meta refresh" and own(was):
                    here = "http://site" + address_of(site.new_name(name))
                    if urljoin("http://site/" + name, was) != urljoin(here, now):
                        problems.append(f"{name}: {attribute} led to {was} and leads to {now}")
                if re.search(r'"(\.\.?/)+static/', left.replace('\\"', '"')):
                    problems.append(f"{name}: {attribute} holds an address addressesInData does not name: {was[:80]}")
            if re.findall(r'data-slug="([^"]*)"', old) != re.findall(r'data-slug="([^"]*)"', new):
                problems.append(f"{name}: a data-slug moved")
            old_tags, new_tags = tags_of(old), tags_of(new)
            if len(old_tags) != len(new_tags):
                problems.append(f"{name}: its tags changed")
                continue
            for (tag, was), (_, now) in zip(old_tags, new_tags):
                for (attribute, old_value), (_, new_value) in zip(was, now):
                    shown = (new_value or "").split("#")[0].split("?")[0]
                    if tag == "a" and attribute == "href" and own(new_value or "") and shown.endswith(".html") \
                            and not (old_value or "").split("#")[0].split("?")[0].endswith(".html"):
                        slug = unquote(shown).rsplit("/", 1)[-1][:-5]
                        if not any(kept.rsplit("/", 1)[-1] == slug for kept in site.kept):
                            problems.append(f"{name}: a page's address shows .html: {new_value}")
                    if attribute.startswith("data-") and old_value and re.match(r"\.\.?(/|$)", old_value):
                        old_place = unquote(urlparse(urljoin("http://site/" + name, old_value)).path).strip("/")
                        new_place = unquote(urlparse(urljoin("http://site" + address_of(site.new_name(name)), new_value)).path).strip("/")
                        if (old_place in site.folders or old_place in site.files) and old_place != new_place:
                            problems.append(f"{name}: {attribute} led to /{old_place} and leads to /{new_place}")
        slugs = [name[:-len(".html")] for name in sorted(site.pages) if name != "404.html"]
        pairs = [(a, b) for a in slugs[::7] + ["index"] for b in slugs]
        scripts = {(made / "postscript.js").read_text(encoding="utf-8")}
        for name in sorted(site.pages):
            page_text = (made / site.new_name(name)).read_text(encoding="utf-8")
            for body in INLINE.findall(page_text):
                if "dataset.slug" in body:
                    scripts.add(body)
        addresses = "no node here, so the scripts' addresses were NOT run"
        for script in sorted(scripts):
            if script.count('".."') != script.count("plantoirPagePlace(") - 1:
                problems.append("a script finds the site's root without the folder form's help: " + script[:120])
                continue
            said = script_addresses(script, pairs)
            if said is None:
                break
            addresses = f"{len(pairs)} addresses in each of {len(scripts)} scripts"
            for (a, b), (link, root) in zip(pairs, said):
                base = "http://site" + address_of(site.new_name(a + ".html"))
                if file_at(made, urljoin(base, link)) != site.new_name(b + ".html"):
                    problems.append(f"the scripts on {a} link to {b} as {link}, which is not its file")
                if urlparse(urljoin(base, root)).path != "/":
                    problems.append(f"the scripts on {a} take {root} for the site's root")
        if len(site.moved) == 0 or looked_up == 0:
            problems.append("nothing was checked")
        summary = (f"{len(site.pages)} pages made in {seconds:.1f} s, {looked_up} links looked up on the disk, {addresses}, "
                   f"{compared} data- and meta values compared; "
                   f"on the site as built {len(today)} links name no file")
    return problems, summary


# -------------------------------------------------------------------- tests

def a_page(slug: str, body: str = "") -> str:
    return (f'<!DOCTYPE html><html lang="en"><head><link rel="stylesheet" href="{up(slug)}/index.css"/>'
            f'<script>const fetchData = fetch("{up(slug)}/static/contentIndex.json").then(data => data.json())</script>'
            f'</head><body data-slug="{slug}">{body}<script src="{up(slug)}/postscript.js" type="module"></script></body></html>')


def up(slug: str) -> str:
    return "/".join([".."] * slug.count("/")) or "."


ALIAS = ('<!DOCTYPE html><html lang="en-us"><head><title>Old</title><link rel="canonical" href="../Concepts/Loops">'
         '<meta name="robots" content="noindex"><meta charset="utf-8">'
         '<meta http-equiv="refresh" content="0; url=../Concepts/Loops"></head></html>')

# The three ways the site's scripts find its root, and the links they make,
# as esbuild writes them.
SCRIPT = (
    '(function(){function j(q){let h=q.split("/").filter(w=>w!=="").slice(0,-1).map(w=>"..").join("/");'
    'return h.length===0&&(h="."),h}function B(q,h){return A(j(q),ke(h))}var explorer=1;})();'
    '(function(){function R(V){let q=[],h=V.split("/").filter(w=>w!=="");for(let w=0;w<h.length-1;w+=1)q.push("..");'
    'return q.length===0?".":q.join("/")}})();'
    '(function(){Q.href=w+S.page.slug,$.append(Q);O.href=w+S.page.slug+L})();'
)


def data_values(text: str) -> list:
    """Every (attribute, value) of a page that starts with data-, and every
    <meta>'s content, in the order written."""
    found = []
    for tag, attributes in tags_of(text):
        given = dict(attributes)
        for attribute, value in attributes:
            if attribute.startswith("data-"):
                found.append((attribute, value or ""))
            elif tag == "meta" and attribute == "content":
                called = given.get("property") or given.get("name") or given.get("http-equiv") or ""
                found.append(("meta " + called.lower(), value or ""))
    return found


def without_addresses(attribute: str, value: str) -> object:
    """A data- value with the addresses the contract names taken out of it."""
    named = the_rule()["addressesInData"]
    if attribute in named["whole"] or attribute == "meta refresh":
        return None
    if attribute.startswith("meta ") and attribute[len("meta "):] in named["metas"]:
        return None
    if attribute in named["keys"]:
        held = json.loads(value)
        for key in named["keys"][attribute]:
            held.pop(key, None)
        return held
    return value


class TheContract(unittest.TestCase):

    def site(self) -> folder_site.Site:
        given = the_rule()["siteForCases"]
        return folder_site.Site(given["pages"] + given["otherFiles"], given["pages"])

    def test_every_case(self):
        cases = the_rule()["cases"]
        self.assertGreaterEqual(len(cases), 20)
        site = self.site()
        for case in cases:
            with self.subTest(case["name"]):
                self.assertEqual(folder_site.served_address(case["href"], case["page"], site), case["expected"])

    def test_every_style_case(self):
        cases = the_rule()["addressesInStyles"]["cases"]
        self.assertGreaterEqual(len(cases), 6)
        site = self.site()
        for case in cases:
            with self.subTest(case["name"]):
                self.assertEqual(folder_site.served_styles(case["css"], case["page"], site), case["expected"])

    def test_which_pages_keep_their_file(self):
        self.assertEqual(self.site().kept, ["Tasks", "Vocab-etc."])

    def test_the_names_the_launchers_use(self):
        made = the_rule()["made"]
        self.assertEqual(folder_site.FOLDER_SITE_NAME, made["folder"])
        self.assertEqual(folder_site.FOLDER_SITE_ID_FILE, made["idFile"])
        self.assertEqual(folder_site.SCRIPT_MARKER, the_rule()["scriptMarker"])
        for launcher in ("deploy.sh", "deploy.ps1"):
            text = (REPOSITORY_ROOT / launcher).read_text(encoding="utf-8")
            self.assertIn(made["folder"], text, launcher)
            self.assertIn(made["idFile"], text, launcher)


    def test_deploy_sh_copies_the_folder_form_and_nothing_else(self):
        text = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        copies = [line.strip() for line in text.splitlines() if "rsync -a" in line and "TARGET_DIR" in line]
        self.assertEqual(len(copies), 2)
        for line in copies:
            self.assertIn('"${FOLDER_SITE_HOST}/" "${TARGET_DIR}/"', line)


    def test_the_attributes_that_hold_addresses(self):
        named = the_rule()["addressesInData"]
        self.assertEqual(sorted(folder_site.ADDRESS_DATA), named["whole"])
        self.assertEqual(sorted(folder_site.ADDRESS_METAS), named["metas"])
        self.assertEqual({name: sorted(keys) for name, keys in folder_site.ADDRESS_KEYS.items()}, named["keys"])

    def test_deploy_sh_knows_this_builds_folder_form(self):
        """Its own function, run on its own: no launcher is started."""
        if sys.platform == "win32" or shutil.which("bash") is None:
            self.skipTest("deploy.sh runs on a Mac; deploy.ps1's twin is in test_launcher_rules.ps1")
        text = (REPOSITORY_ROOT / "deploy.sh").read_text(encoding="utf-8")
        function = text[text.index("# BEGIN folder_site_is_this_builds"):text.index("# END folder_site_is_this_builds")]
        self.assertEqual(text.count("! folder_site_is_this_builds \"$SECTION_DIR_HOST\""), 2)
        for name, built, made, folder, expected in (
            ("this build's", "a-build", "a-build", True, True), ("another build's", "a-build", "older", True, False),
            ("none was made", "a-build", None, False, False), ("no id", "a-build", None, True, False),
            ("an id and no folder", "a-build", "a-build", False, False), ("empty ids", "", "", True, False),
        ):
            with self.subTest(name), tempfile.TemporaryDirectory() as section:
                for file, value in ((".build-id", built), (".folder-site-build-id", made)):
                    if value is not None:
                        (Path(section) / file).write_text(value + "\n", encoding="utf-8")
                if folder:
                    (Path(section) / "folder-site").mkdir()
                ran = subprocess.run(["bash", "-c", function + '\nfolder_site_is_this_builds "$1"', "_", section], capture_output=True)
                self.assertEqual(ran.returncode == 0, expected)


class AWholeSite(unittest.TestCase):

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.section = Path(self.temporary.name).resolve() / "section1"
        self.public = self.section / "public"
        self.write({
            "index.html": a_page("index", '<a href="./Concepts/Functions">F</a> <a href="./Tasks">T</a>'),
            "404.html": a_page("404").replace('"./', '"/'),
            "Tasks.html": a_page("Tasks"),
            "Tasks/index.html": a_page("Tasks/index"),
            "Old.html": ALIAS.replace("../Concepts", "./Concepts"),
            "Concepts/index.html": a_page("Concepts/index", '<a href="../Concepts/Functions">F</a>'),
            "Concepts/Functions.html": a_page(
                "Concepts/Functions",
                '<a href="..">Home</a><a href="../Concepts/Loops#Going">L</a><a href="/Concepts/">C</a>'
                '<img src="../Media/p.png" srcset="../Media/p.png 1x, ../Media/q.png 2x" alt="../Media/p.png">'
                '<div data-root="../" data-geogebra="{&quot;root&quot;:&quot;..&quot;,&quot;name&quot;:&quot;a &amp; b&quot;}"></div>'
                '<div data-circuit="{&quot;url&quot;:&quot;../static/c/index.html?x=1&quot;}"></div>'
                "<button data-clipboard='\"../Media/p.png\"'>Copy</button><pre>href=\"../Concepts/Loops\"</pre>"),
            "Concepts/Loops.html": a_page("Concepts/Loops"),
            "Media/p.png": "p", "Media/q.png": "q", "Media/own.html": "<p><a href='p.png'>mine</a></p>",
            "static/c/index.html": "<html></html>", "static/contentIndex.json": "{}",
            "index.css": "a{}", "prescript.js": "1;", "postscript.js": SCRIPT,
            "sitemap.xml": "<urlset><url><loc>https://x.org/Concepts/Loops</loc></url><url><loc>https://x.org/</loc></url></urlset>",
            "index.xml": "<item><link>https://x.org/Concepts/Loops</link><guid>https://x.org/Concepts/Loops</guid></item>",
        })

    def write(self, files: dict):
        for name, text in files.items():
            path = self.public / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")

    def made(self) -> Path:
        _LISTINGS.clear()
        folder_site.make_for_section(self.public, self.section, "build-1")
        return self.section / folder_site.FOLDER_SITE_NAME

    def test_every_link_names_a_file_and_the_site_as_built_does_not(self):
        made = self.made()
        looked_up, missing = links_that_name_no_file(made)
        self.assertEqual(missing, [])
        self.assertGreater(looked_up, 25)
        self.assertNotEqual(links_that_name_no_file(self.public)[1], [])

    def test_the_built_site_is_not_touched(self):
        before = digest_of_the_tree(self.public)
        self.made()
        self.made()
        self.assertEqual(digest_of_the_tree(self.public), before)

    def test_only_addresses_move_in_a_page(self):
        text = (self.made() / "Concepts/Functions/index.html").read_text(encoding="utf-8")
        self.assertIn('data-slug="Concepts/Functions"', text)
        self.assertIn('fetch("../../static/contentIndex.json")', text)
        self.assertIn('srcset="../../Media/p.png 1x, ../../Media/q.png 2x" alt="../Media/p.png"', text)
        self.assertIn('data-root="../../"', text)
        self.assertIn('data-geogebra="{&quot;root&quot;:&quot;../..&quot;,&quot;name&quot;:&quot;a &amp; b&quot;}"', text)
        self.assertIn('{&quot;url&quot;:&quot;../../static/c/index.html?x=1&quot;}', text)
        self.assertIn("data-clipboard='\"../Media/p.png\"'", text)
        self.assertIn('<pre>href="../Concepts/Loops"</pre>', text)

    def test_quartzs_own_script_inside_a_page_finds_the_root_too(self):
        """Its script for a diagram is in every page; a teacher's own script,
        which never reads the slug, keeps every byte."""
        own_script = '<script>const up = ".."</script>'
        diagram = ('<script type="module">function j(e){return e.document.body.dataset.slug}function H(e){let u=e.split("/")'
                   '.filter(n=>n!=="").slice(0,-1).map(n=>"..").join("/");return u.length===0&&(u="."),u}</script>')
        self.write({"Concepts/Loops.html": a_page("Concepts/Loops", own_script + diagram)})
        text = (self.made() / "Concepts/Loops/index.html").read_text(encoding="utf-8")
        self.assertIn(own_script, text)
        self.assertIn('plantoirPagePlace(e).split("/")', text)
        self.write({"Concepts/Loops.html": a_page("Concepts/Loops", diagram.replace('.filter(n=>n!=="")', ""))})
        with self.assertRaises(folder_site.ScriptsHaveChangedShape):
            folder_site.make_for_section(self.public, self.section, "build-2")

    def written(self, body: str) -> tuple:
        """One page one folder down, as built and as the folder has it."""
        page = a_page("Concepts/Loops", body)
        self.write({"Concepts/Loops.html": page})
        return page, (self.made() / "Concepts/Loops/index.html").read_text(encoding="utf-8")

    def test_a_quizs_answers_are_the_teachers_words(self):
        """`..` is the right answer to "what goes up one folder?"."""
        quiz = ('<blockquote data-quiz="{&quot;answers&quot;:[&quot;..&quot;,&quot;../&quot;,&quot;.&quot;,'
                '&quot;../Media/p.png&quot;]}"></blockquote>')
        self.assertIn(quiz, self.written(quiz)[1])

    def test_a_runnable_program_is_the_teachers_words(self):
        for program in ('{&quot;up&quot;: &quot;../&quot;}', '../Media/p.png', '..'):
            block = '<div class="plantoir-runner" data-original="' + program + '"></div>'
            self.assertIn(block, self.written(block)[1])

    def test_only_the_named_keys_of_a_figure_are_addresses(self):
        figure = ('<figure data-geogebra="{&quot;root&quot;:&quot;..&quot;,&quot;commands&quot;:[&quot;..&quot;,'
                  '&quot;{\\&quot;root\\&quot;:\\&quot;..\\&quot;}&quot;]}" data-music="{&quot;abc&quot;:&quot;../&quot;,&quot;engine&quot;:&quot;../index.css&quot;}"></figure>')
        text = self.written(figure)[1]
        self.assertIn(figure.replace('root&quot;:&quot;..&quot;,', 'root&quot;:&quot;../..&quot;,')
                      .replace("../index.css", "../../index.css"), text)

    def test_a_page_that_hands_out_its_own_pdf_finds_its_typefaces(self):
        """#1276: the faces PlantoirMetaLine declares in the page's own
        <style>, one folder deeper in the folder's copy."""
        self.write({"static/pagedjs/fonts/lora-400.woff2": "face"})
        sheet = ('<style id="plantoir-print-page">@font-face { font-family: "Lora"; '
                 'src: url("../static/pagedjs/fonts/lora-400.woff2") format("woff2"); }\n@page { margin: 2cm }</style>')
        text = self.written(sheet)[1]
        self.assertIn(sheet.replace('url("../static', 'url("../../static'), text)
        self.assertEqual(links_that_name_no_file(self.section / folder_site.FOLDER_SITE_NAME)[1], [])

    def test_a_teachers_own_style_attribute_finds_its_picture(self):
        given = '<div style="color: red; background: url(&quot;../Media/p.png&quot;)">x</div>'
        self.assertIn(given.replace("../Media", "../../Media"), self.written(given)[1])

    def test_a_style_written_in_a_program_is_the_teachers_words(self):
        for block in ('<div data-original="<style>a { background: url(../Media/p.png) }</style>"></div>',
                      '<pre>&lt;style&gt;a { background: url(../Media/p.png) }&lt;/style&gt;</pre>'):
            self.assertIn(block, self.written(block)[1])

    def test_a_pages_description_is_the_teachers_words(self):
        meta = '<meta name="description" content="../">'
        self.assertIn(meta, self.written(meta)[1])

    def test_a_list_of_pictures_keeps_an_address_with_a_comma(self):
        for given, expected in (
            ("data:image/png;base64,AAA 1x", "data:image/png;base64,AAA 1x"),
            ("../Media/a,b.png 1x, ../Media/q.png 2x", "../../Media/a,b.png 1x, ../../Media/q.png 2x"),
            ("../Media/p.png 1x,../Media/q.png 2x", "../../Media/p.png 1x,../../Media/q.png 2x"),
            ("../Media/p.png, ../Media/q.png 2x", "../../Media/p.png, ../../Media/q.png 2x"),
        ):
            with self.subTest(given):
                self.write({"Media/a,b.png": "ab"})
                self.assertIn('srcset="' + expected + '"', self.written('<img srcset="' + given + '">')[1])

    def test_an_alias_page_leads_to_the_page(self):
        text = (self.made() / "Old/index.html").read_text(encoding="utf-8")
        self.assertIn('<link rel="canonical" href="../Concepts/Loops/">', text)
        self.assertIn('content="0; url=../Concepts/Loops/"', text)

    def test_the_feeds(self):
        made = self.made()
        self.assertIn("<loc>https://x.org/Concepts/Loops/</loc>", (made / "sitemap.xml").read_text(encoding="utf-8"))
        self.assertIn("<loc>https://x.org/</loc>", (made / "sitemap.xml").read_text(encoding="utf-8"))
        self.assertIn("<link>https://x.org/Concepts/Loops/</link><guid>https://x.org/Concepts/Loops</guid>",
                      (made / "index.xml").read_text(encoding="utf-8"))

    def test_the_scripts_make_the_same_addresses(self):
        scripts = (self.made() / "postscript.js").read_text(encoding="utf-8")
        self.assertTrue(scripts.startswith("/* " + folder_site.SCRIPT_MARKER))
        self.assertEqual(scripts.count("plantoirPagePlace("), 1 + 2)
        self.assertIn("return A(j(q),plantoirPageAddress(ke(h)))}", scripts)
        self.assertIn("Q.href=w+plantoirPageAddress(S.page.slug),", scripts)
        self.assertIn("O.href=w+plantoirPageAddress(S.page.slug)+L", scripts)
        made = script_addresses(scripts, [
            ("Concepts/Functions", "Concepts/Loops"), ("index", "Concepts/index"),
            ("Concepts/index", "index"), ("Tasks", "Key"), ("index", "Tasks")])
        if made is None:
            self.skipTest("no node on this machine")
        self.assertEqual([link for link, _ in made],
                         ["../../Concepts/Loops/", "./Concepts/", "../", "./Key/", "./Tasks.html"])

    def test_a_script_that_finds_the_root_another_way_stops_it(self):
        for changed in (SCRIPT + 'x.push("..")', SCRIPT + "a.href=r+page.slug"):
            self.write({"postscript.js": changed})
            with self.assertRaises(folder_site.ScriptsHaveChangedShape):
                folder_site.make_for_section(self.public, self.section, "build-2")
            self.assertFalse((self.section / folder_site.FOLDER_SITE_ID_FILE).exists())

    def test_made_again_it_holds_this_build_and_no_other(self):
        self.made()
        (self.public / "Concepts/Loops.html").unlink()
        self.write({"Concepts/Functions.html": a_page("Concepts/Functions", "new words"), "Media/p.png": "p2"})
        made = self.made()
        self.assertFalse((made / "Concepts/Loops").exists())
        self.assertIn("new words", (made / "Concepts/Functions/index.html").read_text(encoding="utf-8"))
        self.assertEqual((made / "Media/p.png").read_text(encoding="utf-8"), "p2")
        self.assertEqual((self.section / folder_site.FOLDER_SITE_ID_FILE).read_text(encoding="utf-8"), "build-1\n")

    def test_a_file_that_does_not_change_takes_no_second_place_on_the_disk(self):
        made = self.made()
        self.assertTrue(os.path.samefile(made / "Media/p.png", self.public / "Media/p.png"))
        self.assertFalse(os.path.samefile(made / "index.html", self.public / "index.html"))


class TheBuildMakesIt(unittest.TestCase):

    def test_every_build_for_deploying_and_before_it_is_marked_finished(self):
        source = (REPOSITORY_ROOT / "scripts" / "build_site.py").read_text(encoding="utf-8")
        finish = source[source.index("def _check_mirror_and_mark("):]
        finish = finish[:finish.index("\ndef ")]
        self.assertIn("_make_the_folder_form(output_dir, host_output_dir)", finish)
        mirrored = finish.index("_sync_public_to_host(output_dir, host_output_dir)")
        made = finish.index("_make_the_folder_form(output_dir, host_output_dir)")
        self.assertLess(mirrored, made)
        self.assertLess(made, finish.index("_mark_build_finished(host_output_dir)"))

    def test_the_failure_is_said_only_to_a_course_that_deploys_to_a_folder(self):
        for config, expected in (
            ({"deploy_target": "local_folder"}, True), ({"deploy_target": "netlify"}, False), ({}, False),
            ({"deploy_target": "netlify", "additional_deploy_targets": [{"type": "local_folder"}]}, True),
            (None, True),
        ):
            self.assertEqual(folder_site.is_a_destination(config), expected, config)
        source = (REPOSITORY_ROOT / "scripts" / "build_site.py").read_text(encoding="utf-8")
        said = source.index("the website could not be made ready for a folder")
        self.assertIn("if folder_site.is_a_destination(", source[said - 400:said])

    def test_deploy_py_never_sends_it(self):
        source = (REPOSITORY_ROOT / "scripts" / "deploy.py").read_text(encoding="utf-8")
        self.assertNotIn("folder_site", source)
        self.assertNotIn("folder-site", source)


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "--site":
        found, said = check_site(Path(sys.argv[2]).resolve())
        for problem in found[:40]:
            print("   " + problem)
        print(said)
        sys.exit(1 if found else 0)
    unittest.main()
