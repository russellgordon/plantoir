"""Tokens: the names a page uses instead of typing what the app shows.

Each token is resolved at build time against the thing it names, so a menu
item that is renamed, a label that changes or a contract sentence that moves
fails the build instead of leaving Help wrong:

- `{{menu:<id>}}`    help/menu-paths.json; the Mac path must be a path in
                     mac-app/Tests/Goldens/menu-bar.txt, or, for an entry
                     marked "system", a path in help/system-menus.json;
- `{{control:<id>}}` help/controls.json; the label must be a Swift string
                     literal in the named file, the literal of a named
                     `static let`/`var`, or a contract sentence;
- `{{say:<file>#<key path>}}` a sentence from contracts/<file>.json; a
                     path with a list position, `[n]`, carries a pin,
                     `{{say:<file>#<key path> ~ <opening words>}}` (#952);
                     a sentence with a placeholder carries what fills it,
                     `{{say:<file>#<key path> ; section = Section 2}}` (#1007);
- `{{fact:<id>}}`    help/facts.json;
- `{{key:<id>}}`     a shortcut: a menu id's key from the golden, or
                     help/controls.json -> keys;
- `{{count:<name>}}` a number counted from support/ (counts.py);
- `{{machine}}`      the reader's computer: "Mac" or "PC" (#898);
- `{{sheet}}`        what opens over the window: "sheet" or "dialog"; and
                     `{{sheets}}`, "sheets" or "dialogs" (ruling 222.17).
"""

from __future__ import annotations

import datetime
import html
import json
import re
from pathlib import Path
from typing import Any, Dict, List, Optional, Set, Tuple

from . import FACT_AGE_LIMIT_DAYS
from .counts import site_counts
from .problems import HelpError, Problems

MENU_SEPARATOR = " ▸ "
GOLDEN_PATH = Path("mac-app") / "Tests" / "Goldens" / "menu-bar.txt"
SWIFT_SOURCES = Path("mac-app") / "QuartzTeachers"


# The word for the reader's computer, by the platform a passage is rendered
# for (#898): "Mac" in the Mac book and the web copy, "PC" in the Windows form
# (#886) and inside a {{windows}} run of the web copy.
MACHINE_TOKEN = "{{machine}}"
MACHINE_WORDS: Dict[str, str] = {"mac": "Mac", "web": "Mac", "windows": "PC"}


def machine_word(platform: str) -> str:
    return MACHINE_WORDS.get(platform, MACHINE_WORDS["mac"])


# The word for what opens over the window and asks or shows something, by
# the platform a passage is rendered for (ruling 222.17): a Mac's Help says
# "sheet" and a PC's says "dialog", from one text. The web copy reads as the
# Mac book does, as it does for {{machine}}. One entry for each form of the
# word a page writes; a page never types either word itself
# (checks.check_sheet_word).
SHEET_WORDS: Dict[str, Dict[str, str]] = {
    "sheet": {"mac": "sheet", "web": "sheet", "windows": "dialog"},
    "sheets": {"mac": "sheets", "web": "sheets", "windows": "dialogs"},
}

# The tokens that take no argument: {{machine}}, {{sheet}} and {{sheets}}.
PLAIN_TOKENS: Tuple[str, ...] = ("machine",) + tuple(sorted(SHEET_WORDS))


def sheet_word(name: str, platform: str) -> str:
    words: Dict[str, str] = SHEET_WORDS[name]
    return words.get(platform, words["mac"])


def plain_token_word(name: str, platform: str) -> str:
    """The word a token with no argument stands for on one platform."""
    if name == "machine":
        return machine_word(platform)
    return sheet_word(name, platform)


def fill_machine(text: str, platform: str) -> str:
    """Fills the tokens that take no argument ({{machine}}, {{sheet}},
    {{sheets}}) in text that takes no other token: a page's description and a
    picture's alt line."""
    for name in PLAIN_TOKENS:
        text = text.replace("{{" + name + "}}", plain_token_word(name, platform))
    return text


def blank_plain_tokens(text: str) -> str:
    """Text that takes only the tokens with no argument, as the word checks
    read it: each token becomes an ordinary word, so that a sentence still
    reads as one and a typed "Mac", "sheet" or "dialog" is the only one
    left to find."""
    for name in PLAIN_TOKENS:
        text = text.replace("{{" + name + "}}", PLAIN_TOKEN_READ_AS[name])
    return text


PLAIN_TOKEN_READ_AS: Dict[str, str] = {"machine": "computer", "sheet": "window", "sheets": "windows"}


def read_json(path: Path) -> Any:
    try:
        with path.open(encoding="utf-8") as handle:
            return json.load(handle)
    except OSError as error:
        raise HelpError("cannot read " + str(path) + ": " + str(error))
    except ValueError as error:
        raise HelpError(str(path) + " is not valid JSON: " + str(error))


# MARK: the menu golden

def parse_menu_golden(text: str) -> Dict[Tuple[str, ...], Optional[str]]:
    """Every path in the golden, mapped to its key equivalent (or None).

    `== <Menu>` opens a menu; two spaces of indent per level; tags after two
    or more spaces: `[⇧⌘N]` a key, `[if …]` a condition, `(alternate)`;
    `----` is a divider; `#` lines and the `menus:` line are comments.
    """
    paths: Dict[Tuple[str, ...], Optional[str]] = {}
    menu: str = ""
    stack: List[str] = []
    for raw in text.split("\n"):
        line: str = raw.rstrip()
        if line.strip() == "" or line.startswith("#") or line.startswith("menus:"):
            continue
        if line.startswith("== "):
            menu = line[3:].strip()
            stack = []
            paths[(menu,)] = None
            continue
        if menu == "":
            continue
        indent: int = len(line) - len(line.lstrip(" "))
        depth: int = indent // 2
        parts: List[str] = re.split(r"\s{2,}", line.strip())
        title: str = parts[0]
        if title == "----":
            continue
        key: Optional[str] = None
        for part in parts[1:]:
            if part.startswith("[if ") or part == "(alternate)":
                continue
            if part.startswith("[") and part.endswith("]"):
                key = part[1:-1]
        while len(stack) >= depth:
            stack.pop()
        stack.append(title)
        paths[tuple([menu] + stack)] = key
    return paths


# MARK: Swift and contract lookups

def swift_literal(label: str) -> str:
    return '"' + label.replace("\\", "\\\\").replace('"', '\\"') + '"'


def unescape_swift(literal: str) -> str:
    return literal.replace('\\"', '"').replace("\\\\", "\\")


# The Windows app's own source, where a Windows label is read (#886).
WINDOWS_SOURCES = "windows-app/"

# A comment, a raw, a verbatim or an ordinary string, or a character, whichever
# comes first: so a label named only in a comment is never taken for one drawn.
CSHARP_PIECES = re.compile(
    r"//[^\n]*|/\*.*?\*/"
    r"|\"\"\"(?P<raw>.*?)\"\"\""
    r"|@\"(?P<verbatim>(?:[^\"]|\"\")*)\""
    r"|\"(?P<plain>(?:[^\"\\\n]|\\.)*)\""
    r"|'(?:[^'\\\n]|\\.[^'\n]*)'",
    re.DOTALL,
)
XAML_COMMENT = re.compile(r"<!--.*?-->", re.DOTALL)
XAML_VALUE = re.compile(r"=\s*\"([^\"]*)\"|>([^<>]+)<")


def unescape_csharp(literal: str) -> str:
    def written(found: Any) -> str:
        if found.group(1) is not None:
            return chr(int(found.group(1), 16))
        return {"n": "\n", "t": "\t", "r": "\r", "0": "\0"}.get(found.group(2), found.group(2))

    return re.sub(r"\\(?:u([0-9A-Fa-f]{4})|(.))", written, literal)


def windows_strings(path: Path) -> Set[str]:
    """Every whole string a .cs or .xaml file holds outside its comments."""
    text: str = path.read_text(encoding="utf-8-sig")
    strings: Set[str] = set()
    if path.suffix == ".xaml":
        for found in XAML_VALUE.finditer(XAML_COMMENT.sub(" ", text)):
            value: str = found.group(1) if found.group(1) is not None else found.group(2).strip()
            strings.add(html.unescape(value))
        return strings
    for found in CSHARP_PIECES.finditer(text):
        if found.group("raw") is not None:
            strings.add(found.group("raw"))
        elif found.group("verbatim") is not None:
            strings.add(found.group("verbatim").replace('""', '"'))
        elif found.group("plain") is not None:
            strings.add(unescape_csharp(found.group("plain")))
    return strings


def resolve_key_path(document: Any, key_path: str) -> Any:
    """`a.b[2].c` into a JSON document; raises KeyError when it does not resolve."""
    value: Any = document
    for part in re.findall(r"[^.\[\]]+|\[\d+\]", key_path):
        if part.startswith("["):
            index: int = int(part[1:-1])
            if not isinstance(value, list) or index >= len(value):
                raise KeyError(part)
            value = value[index]
        else:
            if not isinstance(value, dict) or part not in value:
                raise KeyError(part)
            value = value[part]
    return value


# A say token's pin (#952): `{{say:<file>#<key path> ~ <opening words>}}`.
# Not `|`, which would split a table cell the token sits in.
PIN_SEPARATOR = "~"
INDEX_IN_KEY_PATH = re.compile(r"\[\d+\]")
# The fewest words a pin may have, unless it is the whole sentence (#952
# review): every pin on the pages on 2026-11-14 met it.
PIN_FLOOR_WORDS = 3


# What fills a sentence's placeholders (#1007):
# `{{say:<file>#<key path> ; section = Section 2 ; moment = Monday, November 2, 7:00 AM}}`,
# after the pin when there is one. A `;` with no `name =` after it is an
# ordinary semicolon. {machine} is never written: each form fills its own word.
# A placeholder's name may hold an underscore, as {NOT_DONE} does.
FILL_START = re.compile(r"\s*;\s*([A-Za-z][A-Za-z0-9_ ]*?)\s*=")
SAY_PLACEHOLDER = re.compile(r"\{([^{}]*)\}")
MACHINE_PLACEHOLDER = "machine"
# Unfilled sentences already on a page when the rule arrived: a warning, not a
# failure, until the page's writer adds the fill. --release-web refuses it, and
# an entry its page no longer needs fails test_tokens.py. Never add to this list.
FILLS_OWED: List[Tuple[str, str]] = []


def split_fills(argument: str) -> Tuple[str, List[Tuple[str, str]]]:
    """A say token without its fills, and the fills as (placeholder, words)."""
    starts: List[Any] = list(FILL_START.finditer(argument))
    if len(starts) == 0:
        return argument, []
    fills: List[Tuple[str, str]] = []
    index: int = 0
    while index < len(starts):
        end: int = starts[index + 1].start() if index + 1 < len(starts) else len(argument)
        fills.append((starts[index].group(1), argument[starts[index].end():end].strip()))
        index += 1
    return argument[:starts[0].start()], fills


def fill_sentence(sentence: str, fills: Dict[str, str], platform: str) -> str:
    """The sentence as a page shows it: {machine} and every named fill put in.
    A placeholder nothing fills is left as it is, for the check to refuse."""
    def words_for(found: Any) -> str:
        name: str = found.group(1)
        if name == MACHINE_PLACEHOLDER:
            return machine_word(platform)
        return fills.get(name, found.group(0))

    return SAY_PLACEHOLDER.sub(words_for, sentence)


def split_pin(argument: str) -> Tuple[str, Optional[str]]:
    """A say token's reference and its pin (None when it carries none)."""
    if PIN_SEPARATOR not in argument:
        return argument.strip(), None
    reference, pin = argument.split(PIN_SEPARATOR, 1)
    return reference.strip(), pin.strip()


class Registries:
    """help/'s registries and the repository files the tokens are checked against."""

    def __init__(self, repo: Path, help_dir: Path, today: datetime.date) -> None:
        self.repo = repo
        self.help_dir = help_dir
        self.today = today
        self.menus: Dict[str, Any] = read_json(help_dir / "menu-paths.json").get("entries", {})
        self.system_menus: List[Dict[str, Any]] = read_json(help_dir / "system-menus.json").get("paths", [])
        controls_file = read_json(help_dir / "controls.json")
        self.controls: Dict[str, Any] = controls_file.get("entries", {})
        self.keys: Dict[str, Any] = controls_file.get("keys", {})
        facts_file = read_json(help_dir / "facts.json")
        self.facts: Dict[str, Any] = facts_file.get("facts", {})
        self.assistant_on_the_web: bool = facts_file.get("assistantOnTheWeb", False) is True
        self.scenes: Dict[str, Any] = read_json(help_dir / "scenes.json").get("scenes", {})
        golden_file: Path = repo / GOLDEN_PATH
        try:
            self.golden: Dict[Tuple[str, ...], Optional[str]] = parse_menu_golden(golden_file.read_text(encoding="utf-8"))
        except OSError as error:
            raise HelpError("cannot read the menu golden " + str(golden_file) + ": " + str(error))
        self.counts: Dict[str, str] = site_counts(repo / "support")
        self._contracts: Dict[str, Any] = {}
        self._swift_texts: Optional[List[Tuple[Path, str]]] = None
        # Tokens in Windows passages whose Windows column is still empty
        # (#1007): (file, line, message). build_help.py says what each stops.
        self.windows_gaps: List[Tuple[str, int, str]] = []
        self._windows_strings: Dict[str, Set[str]] = {}
        # The unfilled sentences FILLS_OWED let through: (file, line, reference).
        self.fills_owed_used: List[Tuple[str, int, str]] = []
        self.used: Dict[str, Set[str]] = {"menu": set(), "control": set(), "fact": set(), "key": set(), "scene": set()}

    # MARK: checking the registries themselves

    def menu_path_problem(self, entry: Dict[str, Any]) -> Optional[str]:
        """Why an entry's Mac path is not a real menu path, or None."""
        path_text: Any = entry.get("mac")
        if not isinstance(path_text, str) or path_text.strip() == "":
            return "has no Mac path"
        if entry.get("system") is True:
            for item in self.system_menus:
                if item.get("path") == path_text:
                    return None
            return "is marked system but " + repr(path_text) + " is not in help/system-menus.json"
        parts: Tuple[str, ...] = tuple(path_text.split(MENU_SEPARATOR))
        if parts not in self.golden:
            return repr(path_text) + " is not a path in " + str(GOLDEN_PATH)
        return None

    def menu_key(self, entry: Dict[str, Any]) -> Optional[str]:
        path_text: str = entry.get("mac", "")
        if entry.get("system") is True:
            for item in self.system_menus:
                if item.get("path") == path_text:
                    return item.get("key")
            return None
        return self.golden.get(tuple(path_text.split(MENU_SEPARATOR)))

    def contract_value(self, reference: str) -> Any:
        if "#" not in reference:
            raise KeyError("a say token is <contract file>#<key path>")
        file_name, key_path = reference.split("#", 1)
        if not file_name.endswith(".json"):
            file_name = file_name + ".json"
        if "/" in file_name or "\\" in file_name:
            raise KeyError("names a contract file by its name only")
        if file_name not in self._contracts:
            path: Path = self.repo / "contracts" / file_name
            if not path.exists():
                raise KeyError("there is no contracts/" + file_name)
            self._contracts[file_name] = read_json(path)
        return resolve_key_path(self._contracts[file_name], key_path)

    def pin_problem(
        self, reference: str, pin: Optional[str], value: str,
        fills: Optional[Dict[str, str]] = None, platform: str = "mac",
    ) -> Optional[str]:
        """Why a say token's pin does not hold, or None (#952).

        A token that names a sentence by its position in a list (`cases[9]`)
        keeps resolving when a case is inserted before it, and then shows the
        wrong sentence. So such a token carries a pin, the opening words of the
        sentence it expects, and the pin must open that sentence and no other
        sentence at the same place in the list. A token with no position may
        carry a pin too; it is checked the same way.

        A pin is at least PIN_FLOOR_WORDS words long, or the whole sentence
        when that is shorter. A one-letter pin still catches an insertion, but
        not a case replaced in place by one that opens with the same letter.

        `value` is the sentence as the page shows it, and the neighbours are
        filled the same way: a pin cannot hold a brace, so it is written with
        the words that stand in the placeholders' places (#1007)."""
        positions: List[Any] = list(INDEX_IN_KEY_PATH.finditer(reference))
        if pin is None:
            if len(positions) == 0:
                return None
            return ("names a sentence by its position in a list: write the opening words it expects after it, "
                    "as {{say:" + reference + " ~ <opening words>}}, so a case inserted before it fails the build")
        if pin == "":
            return "has an empty pin: write the opening words of the sentence it expects after the ~"
        neighbours: List[Tuple[str, str]] = []
        for neighbour_reference, neighbour in self.pin_neighbours(reference, positions):
            neighbours.append((neighbour_reference, fill_sentence(neighbour, fills or {}, platform)))
        if not value.startswith(pin):
            problem: str = "expects a sentence opening " + repr(pin) + " but now reads " + repr(value)
            for other_reference, other in neighbours:
                if other.startswith(pin):
                    return (problem + ": the list has changed, and the sentence the pin opens is now at "
                            + other_reference.split("#", 1)[1] + ", so point the token there")
            return (problem + ": no sentence at that place in the list opens with the pin, so either the pin "
                    "is mistyped or the sentence was reworded; correct the pin to the opening words the page means")
        if len(pin.split()) < PIN_FLOOR_WORDS and pin != value:
            return ("has a pin, " + repr(pin) + ", that is too short: a pin is the sentence's first "
                    + str(PIN_FLOOR_WORDS) + " words or more, or the whole sentence when it is shorter")
        for other_reference, other in neighbours:
            # Two items that read the same sentence are the same sentence.
            if other != value and other.startswith(pin):
                return ("has a pin, " + repr(pin) + ", that also opens " + other_reference.split("#", 1)[1]
                        + ": give more of the sentence's opening words")
        return None

    def pin_neighbours(self, reference: str, positions: List[Any]) -> List[Tuple[str, str]]:
        """The sentence at the same place in every OTHER item of the innermost
        list the reference names, as (reference, sentence). Empty for a
        reference with no position."""
        neighbours: List[Tuple[str, str]] = []
        if len(positions) == 0:
            return neighbours
        last = positions[-1]
        list_path: str = reference[:last.start()]
        rest: str = reference[last.end():]
        own_index: int = int(last.group(0)[1:-1])
        try:
            items: Any = self.contract_value(list_path)
        except KeyError:
            return neighbours
        if not isinstance(items, list):
            return neighbours
        index: int = 0
        while index < len(items):
            if index != own_index:
                other_reference: str = list_path + "[" + str(index) + "]" + rest
                try:
                    other: Any = self.contract_value(other_reference)
                except KeyError:
                    other = None
                if isinstance(other, str):
                    neighbours.append((other_reference, other))
            index += 1
        return neighbours

    def swift_texts(self) -> List[Tuple[Path, str]]:
        if self._swift_texts is None:
            texts: List[Tuple[Path, str]] = []
            root: Path = self.repo / SWIFT_SOURCES
            for path in sorted(root.rglob("*.swift")):
                texts.append((path, path.read_text(encoding="utf-8")))
            self._swift_texts = texts
        return self._swift_texts

    def control_problem(self, entry: Dict[str, Any]) -> Optional[str]:
        label: Any = entry.get("label")
        if not isinstance(label, str) or label == "":
            return "has no label"
        mac: Any = entry.get("mac")
        if not isinstance(mac, dict) or len(mac) != 1:
            return "names one Mac source: {\"file\": …}, {\"wording\": \"Type.member\"} or {\"say\": \"file#key\"}"
        if "file" in mac:
            path = self.repo / str(mac["file"])
            if not path.exists():
                return "names " + str(mac["file"]) + ", which does not exist"
            if swift_literal(label) not in path.read_text(encoding="utf-8"):
                return "label " + repr(label) + " is not a string literal in " + str(mac["file"])
            return None
        if "wording" in mac:
            name: str = str(mac["wording"])
            if name.count(".") != 1:
                return "wording is written Type.member"
            type_name, member = name.split(".")
            declares_type = re.compile(r"\b(?:enum|struct|class|extension)\s+" + re.escape(type_name) + r"\b")
            member_literal = re.compile(
                r"\bstatic\s+(?:let|var)\s+" + re.escape(member) + r"\b(?:\s*:\s*[A-Za-z.]+)?\s*=\s*\"((?:[^\"\\]|\\.)*)\""
            )
            for path, text in self.swift_texts():
                if declares_type.search(text) is None:
                    continue
                for found in member_literal.finditer(text):
                    if unescape_swift(found.group(1)) == label:
                        return None
            return "no `static let " + member + "` in " + type_name + " under " + str(SWIFT_SOURCES) + " reads " + repr(label)
        if "say" in mac:
            try:
                value = self.contract_value(str(mac["say"]))
            except KeyError as error:
                return "say " + repr(mac["say"]) + " does not resolve (" + str(error) + ")"
            if value != label:
                return "say " + repr(mac["say"]) + " reads " + repr(value) + ", not " + repr(label)
            return None
        return "names an unknown kind of Mac source"

    def windows_control_label(self, entry: Dict[str, Any]) -> Optional[str]:
        """A control's Windows label: written out, or read from the contract
        when the entry names only a `say`. None while it is not filled."""
        windows_entry: Any = entry.get("windows")
        if not isinstance(windows_entry, dict):
            return None
        value: Any = windows_entry.get("label")
        if value is None and "say" in windows_entry:
            try:
                value = self.contract_value(str(windows_entry["say"]))
            except KeyError:
                return None
        if not isinstance(value, str) or value == "":
            return None
        return value

    def windows_control_problem(self, entry: Dict[str, Any]) -> Optional[str]:
        """Why a filled Windows column is not true, or None: its words are the
        contract's at `say`, a whole string of the Windows app's `file`, or both."""
        windows_entry: Any = entry.get("windows")
        if windows_entry is None:
            return None
        if isinstance(windows_entry, dict) and "none" in windows_entry:
            if len(windows_entry) > 1:
                return "windows says `none` and names a label too"
            if not isinstance(windows_entry["none"], str) or windows_entry["none"].strip() == "":
                return "windows says why Windows has no words for it, in `none`, or leaves it null"
            return None
        if not isinstance(windows_entry, dict) or ("label" not in windows_entry and "say" not in windows_entry):
            return "windows is null, or holds a label, a say, or both, or `none` and why"
        if "say" in windows_entry:
            try:
                value: Any = self.contract_value(str(windows_entry["say"]))
            except KeyError as error:
                return "windows say " + repr(windows_entry["say"]) + " does not resolve (" + str(error) + ")"
            if "label" in windows_entry and value != windows_entry["label"]:
                return "windows say " + repr(windows_entry["say"]) + " reads " + repr(value) + ", not " + repr(windows_entry["label"])
        label: Optional[str] = self.windows_control_label(entry)
        if label is None:
            return "windows names no label"
        if "file" in windows_entry:
            file: str = str(windows_entry["file"])
            path: Path = self.repo / file
            if not file.startswith(WINDOWS_SOURCES) or path.suffix not in (".cs", ".xaml"):
                return "windows names " + file + ", which is not a .cs or .xaml file of the Windows app"
            if not path.exists():
                return "windows names " + file + ", which does not exist"
            if file not in self._windows_strings:
                self._windows_strings[file] = windows_strings(path)
            if label not in self._windows_strings[file]:
                return "windows label " + repr(label) + " is not a string " + file + " holds outside its comments"
        elif "say" not in windows_entry:
            return "windows label " + repr(label) + " names no source: the `file` of the Windows app that holds it, or the contract's `say`"
        return None

    def check_registries(self, problems: Problems) -> None:
        for menu_id in sorted(self.menus):
            problem = self.menu_path_problem(self.menus[menu_id])
            if problem is not None:
                problems.fail("help/menu-paths.json", None, menu_id + " " + problem)
        for item in self.system_menus:
            source: str = str(item.get("source", ""))
            if source == "" or not (self.repo / source).exists():
                problems.fail("help/system-menus.json", None, repr(item.get("path")) + " needs a source file that exists")
        for control_id in sorted(self.controls):
            problem = self.control_problem(self.controls[control_id])
            if problem is not None:
                problems.fail("help/controls.json", None, control_id + " " + problem)
            windows_problem = self.windows_control_problem(self.controls[control_id])
            if windows_problem is not None:
                problems.fail("help/controls.json", None, control_id + " " + windows_problem)
        for key_id in sorted(self.keys):
            if not isinstance(self.keys[key_id].get("mac"), str):
                problems.fail("help/controls.json", None, "keys -> " + key_id + " has no Mac shortcut")
        for fact_id in sorted(self.facts):
            fact = self.facts[fact_id]
            if "value" not in fact or "read" not in fact or "source" not in fact:
                problems.fail("help/facts.json", None, fact_id + " carries value, read and source")
                continue
            try:
                read_on = datetime.date.fromisoformat(str(fact["read"]))
            except ValueError:
                problems.fail("help/facts.json", None, fact_id + " read is a date written YYYY-MM-DD")
                continue
            if (self.today - read_on).days > FACT_AGE_LIMIT_DAYS:
                problems.warn(
                    "help/facts.json", None,
                    fact_id + " was read on " + str(read_on) + ", more than " + str(FACT_AGE_LIMIT_DAYS) + " days ago",
                )

    def report_unused(self, problems: Problems) -> None:
        """Unused ids are WARNINGS (plan review H2): an integrator commits the
        registry entries before the pages that use them. F's --release refuses them."""
        families: List[Tuple[str, str, List[str]]] = [
            ("menu", "help/menu-paths.json", sorted(self.menus)),
            ("control", "help/controls.json", sorted(self.controls)),
            ("key", "help/controls.json -> keys", sorted(self.keys)),
            ("fact", "help/facts.json", sorted(self.facts)),
            ("scene", "help/scenes.json", sorted(self.scenes)),
        ]
        for family, file, ids in families:
            for registry_id in ids:
                if registry_id not in self.used[family]:
                    problems.warn(file, None, registry_id + " is used by no page")

    # MARK: rendering inline tokens

    def windows_gap(self, token: str, what: str, file: str, line: int) -> str:
        """A token in a Windows passage whose Windows column is empty: noted,
        and rendered as nothing (never as the Mac's words)."""
        return self.note_windows_gap("{{" + token + "}} has no Windows " + what + " yet", file, line)

    def note_windows_gap(self, message: str, file: str, line: int) -> str:
        gap: Tuple[str, int, str] = (file, line, message)
        # The Mac and web renderings both meet it: note it once.
        if gap not in self.windows_gaps:
            self.windows_gaps.append(gap)
        return ""

    def render_say(self, argument: str, platform: str, file: str, line: int, problems: Problems) -> str:
        """A sentence from the contract, its placeholders filled (#1007)."""
        unfilled_argument, written_fills = split_fills(argument)
        reference, pin = split_pin(unfilled_argument)
        named: str = "{{say:" + reference + "}} "
        try:
            value = self.contract_value(reference)
        except KeyError as error:
            problems.fail(file, line, named + "does not resolve (" + str(error) + ")")
            return ""
        if not isinstance(value, str):
            problems.fail(file, line, named + "names a " + type(value).__name__ + ", not a sentence")
            return ""
        placeholders: List[str] = []
        for found in SAY_PLACEHOLDER.finditer(value):
            if found.group(1) not in placeholders:
                placeholders.append(found.group(1))
        fills: Dict[str, str] = {}
        for name, words in written_fills:
            if name == MACHINE_PLACEHOLDER:
                problems.fail(file, line, named + "fills {machine}, which Help fills itself: take that fill away")
            elif name not in placeholders:
                problems.fail(file, line, named + "fills {" + name + "}, which its sentence does not hold: " + repr(value))
            elif name in fills:
                problems.fail(file, line, named + "fills {" + name + "} twice")
            elif words == "":
                problems.fail(file, line, named + "fills {" + name + "} with nothing: write the words a teacher would see there")
            elif PIN_SEPARATOR in words:
                problems.fail(file, line, named + "fills {" + name + "} with words that hold a ~: a pin comes before the fills, never after one")
            fills[name] = words
        missing: List[str] = []
        for name in placeholders:
            if name != MACHINE_PLACEHOLDER and name not in fills:
                missing.append(name)
        if len(missing) > 0:
            shown_missing: str = "{" + "}, {".join(missing) + "}"
            message: str = (
                named + "would show a teacher " + shown_missing + ": write what stands there, as in {{say:" + reference
                + " ; " + missing[0] + " = <words>}}, or describe the sentence instead"
            )
            if (file, reference) in FILLS_OWED:
                problems.warn(file, line, message)
                owed: Tuple[str, int, str] = (file, line, reference)
                if owed not in self.fills_owed_used:
                    self.fills_owed_used.append(owed)
            else:
                problems.fail(file, line, message)
        sentence: str = fill_sentence(value, fills, platform)
        pin_problem: Optional[str] = self.pin_problem(reference, pin, sentence, fills, platform)
        if pin_problem is not None:
            problems.fail(file, line, named + pin_problem)
        return '<span class="say">' + html.escape(sentence) + "</span>"

    def render_inline(self, token: str, platform: str, file: str, line: int, problems: Problems) -> str:
        """The HTML for one inline token; a failure renders as nothing."""
        if token.strip() in PLAIN_TOKENS:
            return html.escape(plain_token_word(token.strip(), platform))
        if ":" not in token:
            problems.fail(file, line, "unknown token `{{" + token + "}}`")
            return ""
        kind, argument = token.split(":", 1)
        argument = argument.strip()
        if kind == "menu":
            entry = self.menus.get(argument)
            if entry is None:
                problems.fail(file, line, "{{menu:" + argument + "}}: no such id in help/menu-paths.json")
                return ""
            self.used["menu"].add(argument)
            path_text: Any = entry.get(platform)
            if platform == "windows" and (not isinstance(path_text, str) or path_text.strip() == ""):
                return self.windows_gap(token, "path", file, line)
            if not isinstance(path_text, str):
                problems.fail(file, line, "{{menu:" + argument + "}} has no " + platform + " path yet")
                return ""
            return '<b class="menu">' + html.escape(path_text) + "</b>"
        if kind == "control":
            entry = self.controls.get(argument)
            if entry is None:
                problems.fail(file, line, "{{control:" + argument + "}}: no such id in help/controls.json")
                return ""
            self.used["control"].add(argument)
            label: str = str(entry.get("label", ""))
            if platform == "windows":
                windows_label: Optional[str] = self.windows_control_label(entry)
                windows_entry: Any = entry.get("windows")
                if isinstance(windows_entry, dict) and "none" in windows_entry:
                    return self.note_windows_gap(
                        "{{" + token + "}} is not on Windows (" + str(windows_entry["none"]) + "): the page needs a passage of its own there",
                        file, line,
                    )
                if windows_label is None:
                    return self.windows_gap(token, "label", file, line)
                label = windows_label
            return '<b class="control">' + html.escape(label) + "</b>"
        if kind == "say":
            return self.render_say(argument, platform, file, line, problems)
        if kind == "fact":
            fact = self.facts.get(argument)
            if fact is None:
                problems.fail(file, line, "{{fact:" + argument + "}}: no such id in help/facts.json")
                return ""
            self.used["fact"].add(argument)
            return html.escape(str(fact.get("value", "")))
        if kind == "key":
            shortcut: Optional[str] = None
            if argument in self.menus:
                self.used["menu"].add(argument)
                if platform == "mac":
                    shortcut = self.menu_key(self.menus[argument])
                else:
                    shortcut = self.menus[argument].get("windowsKey")
            elif argument in self.keys:
                self.used["key"].add(argument)
                shortcut = self.keys[argument].get(platform)
            else:
                problems.fail(file, line, "{{key:" + argument + "}}: no menu id or keys entry by that name")
                return ""
            if platform == "windows" and (not isinstance(shortcut, str) or shortcut == ""):
                return self.windows_gap(token, "shortcut", file, line)
            if not isinstance(shortcut, str) or shortcut == "":
                problems.fail(file, line, "{{key:" + argument + "}} has no " + platform + " shortcut")
                return ""
            return "<kbd>" + html.escape(shortcut) + "</kbd>"
        if kind == "count":
            if argument not in self.counts:
                problems.fail(file, line, "{{count:" + argument + "}}: the counts are " + ", ".join(sorted(self.counts)))
                return ""
            return html.escape(self.counts[argument])
        problems.fail(file, line, "unknown token `{{" + token + "}}`")
        return ""
