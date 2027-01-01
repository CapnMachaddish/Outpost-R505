#!/usr/bin/env python3
"""Guide Markdown: the reference transpiler and the tool that converts guidebook pages to it.

The format is described in Docs/_WG/Guidebook/page-format.md. to_document() turns a Markdown page into the old
document markup the stock parser reads; to_markdown() turns an old page into Markdown that to_document() turns back
into the same text.

    python Tools/_WG/Guidebook/pages_md.py --verify            prove every .xml page round-trips, with diffs
    python Tools/_WG/Guidebook/pages_md.py --convert <path>... convert pages (files, folders or globs) to .md
    python Tools/_WG/Guidebook/pages_md.py --all               convert every .xml page under Resources/ServerInfo
    python Tools/_WG/Guidebook/pages_md.py --check             fail if any page under Resources/ServerInfo is .xml
    python Tools/_WG/Guidebook/pages_md.py --vectors           write vectors.json and the C# vector class
    python Tools/_WG/Guidebook/pages_md.py --self-test         check to_document against vectors.json

Standard library only.
"""
from __future__ import annotations

import argparse
import difflib
import glob
import json
import re
import subprocess
import sys
from collections import Counter
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
PAGES = "Resources/ServerInfo"
PROTOTYPES = "Resources/Prototypes"
VECTORS = "Tools/_WG/Guidebook/vectors.json"
VECTORS_CS = "Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs"
CONVERT_ALL = "python Tools/_WG/Guidebook/pages_md.py --all"
PROTO_MARKER = "# WOLFGATE(Guidebook): Markdown page"

# Characters a backslash turns into plain text in Markdown. Every other "\x" pair is copied as it is, so the old
# escapes (\[ \] \< \> \\ \/ ...) keep working.
MD_ESCAPES = "*`(!"
WS = " \t"
CALLOUT_KINDS = {"TIP": "tip", "WARNING": "warning", "NOTE": "note"}
CALLOUT_OPEN = re.compile(r"([ \t]*)> \[!(TIP|WARNING|NOTE)\]")
DOC_CALLOUT_OPEN = re.compile(r'([ \t]*)<Callout Kind="(tip|warning|note)">')
TARGET_CHARS = frozenset("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_.-#:")
LABEL_STOP = '[]"\\'
PATH_STOP = ' \t()"\\[]<>'
EMPHASIS = {1: "italic", 2: "bold", 3: "bolditalic"}
EMPHASIS_STARS = {"italic": "*", "bold": "**", "bolditalic": "***"}
DOC_LINK = re.compile(r'\[(textlink|lorelink)="((?!/)[^"\[\]\\=]+)" link="([A-Za-z0-9_.#:-]+)"\]')
DOC_IMAGE = re.compile(r'<GuideImage Path="(/[^ \t()"\\\[\]<>]*)"(?: Caption="([^"\[\]\\]+)")?/>')

NORMAL, COMMENT, TAG, TAG_QUOTE = 0, 1, 2, 3


def normalize(text):
    """Drops a leading BOM and turns CRLF into LF."""
    if text.startswith("\ufeff"):
        text = text[1:]
    return text.replace("\r\n", "\n")


# Markdown to document


def _is_alpha(c):
    return "A" <= c <= "Z" or "a" <= c <= "z"


def _is_digit(c):
    return "0" <= c <= "9"


def _skip_ws(s, i):
    while i < len(s) and s[i] in WS:
        i += 1
    return i


def _ident_end(s, i):
    if i >= len(s) or not _is_alpha(s[i]):
        return i
    i += 1
    while i < len(s) and (_is_alpha(s[i]) or _is_digit(s[i])):
        i += 1
    return i


def _param_end(s, i):
    """The end of a tag parameter value at i: a quoted string, a colour name or hex, or a whole number; -1 if none."""
    n = len(s)
    if i < n and s[i] == '"':
        i += 1
        while i < n:
            if s[i] == "\\" and i + 1 < n:
                i += 2
                continue
            if s[i] == '"':
                return i + 1
            i += 1
        return -1
    if i < n and (s[i] == "#" or _is_alpha(s[i])):
        i += 1
        while i < n and (s[i] == "#" or _is_alpha(s[i]) or _is_digit(s[i])):
            i += 1
        return i
    j = i + 1 if i < n and s[i] in "+-" else i
    k = j
    while k < n and _is_digit(s[k]):
        k += 1
    return k if k > j else -1


def match_tag(s, i):
    """The end of the bracket tag starting at s[i] == "[", or -1. ASCII names only."""
    n = len(s)
    j = i + 1
    if j < n and s[j] == "/":
        j = _skip_ws(s, j + 1)
        k = _ident_end(s, j)
        if k == j:
            return -1
        j = _skip_ws(s, k)
        return j + 1 if j < n and s[j] == "]" else -1
    first = True
    while True:
        j = _skip_ws(s, j)
        k = _ident_end(s, j)
        if k == j:
            if first:
                return -1
            break
        first = False
        j = _skip_ws(s, k)
        if j < n and s[j] == "=":
            j = _param_end(s, _skip_ws(s, j + 1))
            if j < 0:
                return -1
    if j < n and s[j] == "/":
        j = _skip_ws(s, j + 1)
    return j + 1 if j < n and s[j] == "]" else -1


def match_link(s, i):
    """A [label](target) link at s[i] == "[" as (document text, end), or None."""
    n = len(s)
    j = i + 1
    while j < n and s[j] not in LABEL_STOP:
        j += 1
    if j == i + 1 or j + 1 >= n or s[j] != "]" or s[j + 1] != "(":
        return None
    # A label that reads like a closing tag or a tag parameter is not a link: [/color](...) and [color=red](...).
    if s[i + 1] == "/" or "=" in s[i + 1:j]:
        return None
    k = start = j + 2
    while k < n and s[k] in TARGET_CHARS:
        k += 1
    if k == start or k >= n or s[k] != ")":
        return None
    label, target = s[i + 1:j], s[start:k]
    if target.startswith("lore:"):
        if len(target) == 5:
            return None
        return f'[lorelink="{label}" link="{target[5:]}"]', k + 1
    return f'[textlink="{label}" link="{target}"]', k + 1


def match_image(s, i):
    """A ![caption](/path) image at s[i] == "!" as (document text, end), or None."""
    n = len(s)
    if i + 1 >= n or s[i + 1] != "[":
        return None
    j = i + 2
    while j < n and s[j] not in LABEL_STOP:
        j += 1
    if j + 2 >= n or s[j] != "]" or s[j + 1] != "(" or s[j + 2] != "/":
        return None
    k = start = j + 2
    while k < n and s[k] not in PATH_STOP:
        k += 1
    if k >= n or s[k] != ")":
        return None
    caption, path = s[i + 2:j], s[start:k]
    if caption:
        return f'<GuideImage Path="{path}" Caption="{caption}"/>', k + 1
    return f'<GuideImage Path="{path}"/>', k + 1


def convert_run(s):
    """One text run (part of a line between comments and component tags) from Markdown to document markup."""
    if s.lstrip(WS).startswith("#"):
        return s
    pieces = []
    stars = []  # [piece index, count, can open, can close]
    i, n = 0, len(s)
    while i < n:
        c = s[i]
        if c == "\\":
            if i + 1 < n:
                d = s[i + 1]
                pieces.append(d if d in MD_ESCAPES else s[i:i + 2])
                i += 2
            else:
                pieces.append(c)
                i += 1
        elif c == "`":
            j = s.find("`", i + 1)
            if j > i + 1:
                pieces.append("[mono]" + s[i + 1:j] + "[/mono]")
                i = j + 1
            else:
                pieces.append(c)
                i += 1
        elif c == "!":
            image = match_image(s, i)
            if image:
                pieces.append(image[0])
                i = image[1]
            else:
                pieces.append(c)
                i += 1
        elif c == "[":
            link = match_link(s, i)
            if link:
                pieces.append(link[0])
                i = link[1]
                continue
            end = match_tag(s, i)
            if end > 0:
                pieces.append(s[i:end])
                i = end
            else:
                pieces.append(c)
                i += 1
        elif c == "*":
            j = i
            while j < n and s[j] == "*":
                j += 1
            if j - i <= 3:
                can_open = j < n and s[j] not in WS
                can_close = i > 0 and s[i - 1] not in WS
                stars.append([len(pieces), j - i, can_open, can_close])
            pieces.append(s[i:j])
            i = j
        else:
            j = i + 1
            while j < n and s[j] not in "\\`![*":
                j += 1
            pieces.append(s[i:j])
            i = j
    stack = []
    for k, (index, count, can_open, can_close) in enumerate(stars):
        if can_close:
            found = next((t for t in range(len(stack) - 1, -1, -1) if stars[stack[t]][1] == count), None)
            if found is not None:
                name = EMPHASIS[count]
                pieces[stars[stack[found]][0]] = f"[{name}]"
                pieces[index] = f"[/{name}]"
                del stack[found:]
                continue
        if can_open:
            stack.append(k)
    return "".join(pieces)


def _tag_end(s, i, quoted):
    """Scans a component tag from i; returns (index after its ">" or -1, whether a quoted value is still open)."""
    n = len(s)
    while i < n:
        c = s[i]
        if quoted:
            if c == "\\" and i + 1 < n:
                i += 2
                continue
            if c == '"':
                quoted = False
        elif c == '"':
            quoted = True
        elif c == ">":
            return i + 1, False
        i += 1
    return -1, quoted


def segments(line, state):
    """Splits a line into ("comment" | "tag" | "text", text) regions and the state at its end."""
    regions = []
    i, n = 0, len(line)
    while i < n:
        if state == COMMENT:
            e = line.find("-->", i)
            if e < 0:
                regions.append(("comment", line[i:]))
                return regions, COMMENT
            regions.append(("comment", line[i:e + 3]))
            i, state = e + 3, NORMAL
            continue
        if state in (TAG, TAG_QUOTE):
            e, quoted = _tag_end(line, i, state == TAG_QUOTE)
            if e < 0:
                regions.append(("tag", line[i:]))
                return regions, TAG_QUOTE if quoted else TAG
            regions.append(("tag", line[i:e]))
            i, state = e, NORMAL
            continue
        j = i
        while j < n and line[j] != "<":
            j += 2 if line[j] == "\\" else 1
        j = min(j, n)
        if j > i:
            regions.append(("text", line[i:j]))
        if j >= n:
            break
        if line.startswith("<!--", j):
            e = line.find("-->", j + 4)
            if e < 0:
                regions.append(("comment", line[j:]))
                return regions, COMMENT
            regions.append(("comment", line[j:e + 3]))
            i = e + 3
        else:
            e, quoted = _tag_end(line, j + 1, False)
            if e < 0:
                regions.append(("tag", line[j:]))
                return regions, TAG_QUOTE if quoted else TAG
            regions.append(("tag", line[j:e]))
            i = e
    return regions, state


def convert_line(line, state):
    """One line from Markdown to document markup, given the state at its start; returns (text, end state)."""
    regions, state = segments(line, state)
    return "".join(convert_run(t) if kind == "text" else t for kind, t in regions), state


def convert_body(text):
    """Markdown body text to document markup, line by line, with callout blocks."""
    out = []
    state = NORMAL
    callout = None
    for line in text.split("\n"):
        if callout is not None:
            if line.startswith(callout + ">"):
                content = line[len(callout) + 1:]
                if content == "":
                    out.append("")
                    continue
                if content.startswith(" "):
                    content = content[1:]
                converted, state = convert_line(content, state)
                out.append(callout + "  " + converted)
                continue
            out.append(callout + "</Callout>")
            callout = None
        if state == NORMAL:
            match = CALLOUT_OPEN.fullmatch(line)
            if match:
                callout = match[1]
                out.append(f'{callout}<Callout Kind="{CALLOUT_KINDS[match[2]]}">')
                continue
        converted, state = convert_line(line, state)
        out.append(converted)
    if callout is not None:
        out.append(callout + "</Callout>")
    return "\n".join(out)


def _skip_ws_and_comments(text):
    """The index of the first character after leading whitespace and comments, or -1 if a comment never closes."""
    i = 0
    while True:
        while i < len(text) and text[i] in " \t\n":
            i += 1
        if not text.startswith("<!--", i):
            return i
        e = text.find("-->", i + 4)
        if e < 0:
            return -1
        i = e + 3


def is_wrapped(text):
    """Whether the page carries its own <Document> tag: one outside comments, anywhere in the page."""
    state = NORMAL
    for line in text.split("\n"):
        regions, state = segments(line, state)
        for kind, t in regions:
            if kind == "tag" and t.startswith("<Document") and (len(t) == 9 or t[9] in "> \t"):
                return True
    return False


def hoist_end(text):
    """The index just past the last of the comment-only lines at the top of the page, or 0 if there are none."""
    end = pos = 0
    n = len(text)
    while pos < n:
        k = _skip_ws(text, pos)
        if not text.startswith("<!--", k):
            break
        while text.startswith("<!--", k):
            e = text.find("-->", k + 4)
            if e < 0:
                return end
            k = _skip_ws(text, e + 3)
        if k >= n or text[k] != "\n":
            break
        end = pos = k + 1
    return end


def to_document(md):
    """A guide Markdown page as document markup, LF line endings, no BOM."""
    text = normalize(md)
    if is_wrapped(text):
        return convert_body(text)
    p = hoist_end(text)
    if p == 0:
        head, body = "", text
    elif text.startswith("\n", p):
        head, body = text[:p], text[p + 1:]
    else:
        head, body = text[:p - 1], text[p:]
    end = "</Document>\n" if body == "" or body.endswith("\n") else "\n</Document>"
    return head + "<Document>\n" + convert_body(body) + end


# Document to Markdown


class ConversionError(Exception):
    pass


def _doc_tokens(s):
    """A document text region as tokens: ["raw", text] for escapes, ["tag", text], ["ch", c] for plain text."""
    tokens = []
    i, n = 0, len(s)
    while i < n:
        c = s[i]
        if c == "\\":
            tokens.append(["raw", s[i:i + 2]])
            i += 2
        elif c == "[":
            end = match_tag(s, i)
            if end > 0:
                tokens.append(["tag", s[i:end]])
                i = end
            else:
                tokens.append(["ch", c])
                i += 1
        else:
            tokens.append(["ch", c])
            i += 1
    return tokens


class _Line:
    """One document line taken apart for conversion: its regions, tokens and sugar candidates."""

    def __init__(self, line, state):
        self.regions, self.end_state = segments(line, state)
        self.tokens = {}
        self.heading = set()
        self.candidates = []  # (kind, region, a, b, extra)
        for r, (kind, text) in enumerate(self.regions):
            if kind == "tag":
                m = DOC_IMAGE.fullmatch(text)
                if m:
                    caption = f"![{m[2] or ''}]({m[1]})"
                    self.candidates.append(("image", r, 0, 0, caption))
                continue
            if kind != "text":
                continue
            if text.lstrip(WS).startswith("#"):
                self.heading.add(r)
                continue
            tokens = _doc_tokens(text)
            self.tokens[r] = tokens
            stacks = {}
            for t, (tk, tt) in enumerate(tokens):
                if tk != "tag":
                    continue
                link = DOC_LINK.fullmatch(tt)
                if link:
                    name, label, target = link[1], link[2], link[3]
                    if name == "textlink" and target.startswith("lore:"):
                        continue
                    md_target = "lore:" + target if name == "lorelink" else target
                    self.candidates.append(("link", r, t, t, f"[{label}]({md_target})"))
                    continue
                for name in ("bold", "italic", "bolditalic", "mono"):
                    if tt == f"[{name}]":
                        stacks.setdefault(name, []).append(t)
                    elif tt == f"[/{name}]" and stacks.get(name):
                        self.candidates.append((name, r, stacks[name].pop(), t, None))
        self.candidates.sort(key=lambda c: (c[1], c[2], -c[3]))

    def render(self, accepted, escape_all):
        """The Markdown for this line with the accepted candidates as sugar."""
        opens, closes, links, images, mono = {}, {}, {}, {}, []
        for kind, r, a, b, extra in accepted:
            if kind == "image":
                images[r] = extra
            elif kind == "link":
                links[(r, a)] = extra
            else:
                stars = "`" if kind == "mono" else EMPHASIS_STARS[kind]
                opens[(r, a)] = stars
                closes[(r, b)] = stars
                if kind == "mono":
                    mono.append((r, a, b))
        pieces = []  # (text, escapable)
        for r, (kind, text) in enumerate(self.regions):
            if kind != "text" or r in self.heading:
                pieces.append((images.get(r, text), False))
                continue
            for t, (tk, tt) in enumerate(self.tokens[r]):
                key = (r, t)
                if key in opens:
                    pieces.append((opens[key], False))
                elif key in closes:
                    pieces.append((closes[key], False))
                elif key in links:
                    pieces.append((links[key], False))
                else:
                    raw = any(mr == r and ma < t < mb for mr, ma, mb in mono)
                    pieces.append((tt, tk == "ch" and not raw))
        plain = "".join(p for p, _ in pieces)
        out = []
        pos = 0
        for text, escapable in pieces:
            if escapable and _needs_escape(plain, pos, escape_all):
                out.append("\\" + text)
            else:
                out.append(text)
            pos += len(text)
        return "".join(out)

    def valid(self, accepted, candidate):
        kind, r, a, b, _ = candidate
        for k2, r2, a2, b2, _ in accepted:
            if k2 == "mono" and r2 == r and a2 < a < b2:
                return False
        return True


def _needs_escape(plain, pos, escape_all):
    c = plain[pos]
    before = plain[pos - 1] if pos > 0 else ""
    after = plain[pos + 1] if pos + 1 < len(plain) else ""
    if c == "`":
        return True
    if c == "*":
        return escape_all or not ((before == "" or before in WS) and (after == "" or after in WS))
    if c == "(":
        return escape_all and before == "]"
    if c == "!":
        return escape_all and after == "["
    return False


class Stats:
    """What the converter had to fall back on."""

    def __init__(self):
        self.pages = Counter()
        self.rejected = Counter()
        self.examples = {}
        self.escaped_lines = 0

    def reject(self, kind, page, line):
        self.rejected[kind] += 1
        self.examples.setdefault(kind, []).append(f"{page}: {line.strip()[:140]}")


def line_to_md(line, state, sugar, stats=None, page=""):
    """One document line to Markdown, given the state at its start; returns (Markdown, end state)."""
    parsed = _Line(line, state)
    target = (line, parsed.end_state)

    def ok(md):
        return convert_line(md, state) == target

    if not sugar:
        return parsed.render([], True), parsed.end_state
    escape_all = False
    if not ok(parsed.render([], False)):
        escape_all = True
        if stats is not None:
            stats.escaped_lines += 1
        if not ok(parsed.render([], True)):
            return parsed.render([], True), parsed.end_state
    accepted = []
    for candidate in parsed.candidates:
        if not parsed.valid(accepted, candidate):
            continue
        trial = accepted + [candidate]
        if ok(parsed.render(trial, escape_all)):
            accepted = trial
        elif stats is not None:
            stats.reject(candidate[0], page, line)
    return parsed.render(accepted, escape_all), parsed.end_state


def body_to_md(text, callouts, sugar, stats=None, page=""):
    """Document body text to Markdown, line by line."""
    lines = text.split("\n")
    out = []
    state = NORMAL
    i = 0
    while i < len(lines):
        line = lines[i]
        if callouts and state == NORMAL:
            block = _callout_to_md(lines, i, sugar, stats, page)
            if block:
                out.extend(block[0])
                i = block[1]
                continue
        md, state = line_to_md(line, state, sugar, stats, page)
        out.append(md)
        i += 1
    return "\n".join(out)


def _callout_to_md(lines, i, sugar, stats, page):
    """A <Callout Kind="..."> block starting at line i as (Markdown lines, next index), or None."""
    match = DOC_CALLOUT_OPEN.fullmatch(lines[i])
    if not match:
        return None
    indent = match[1]
    kind = next(k for k, v in CALLOUT_KINDS.items() if v == match[2])
    out = [f"{indent}> [!{kind}]"]
    state = NORMAL
    j = i + 1
    while j < len(lines):
        line = lines[j]
        if line == indent + "</Callout>" and state == NORMAL:
            break
        if line == "":
            out.append(indent + ">")
        elif line.startswith(indent + "  "):
            md, state = line_to_md(line[len(indent) + 2:], state, sugar, stats, page)
            out.append(f"{indent}> {md}")
        else:
            return None
        j += 1
    else:
        return None
    if j + 1 < len(lines) and lines[j + 1].startswith(indent + ">"):
        return None
    return out, j + 1


def _wrapper(text):
    """(head, body, tail) of a page whose <Document> follows only comments and whitespace, or None."""
    k = _skip_ws_and_comments(text)
    if k < 0 or not text.startswith("<Document>\n", k):
        return None
    j = text.rfind("</Document>")
    if j < k + 11:
        return None
    return text[:k], text[k + 11:j], text[j + 11:]


def _canonical(text, callouts, sugar, stats, page):
    parts = _wrapper(text)
    if parts is None:
        return None
    head, body, tail = parts
    if tail == "\n":
        pass
    elif tail == "" and body.endswith("\n"):
        body = body[:-1]
    else:
        return None
    md_body = body_to_md(body, callouts, sugar, stats, page)
    return head + "\n" + md_body if head else md_body


# Conversion attempts in order: wrapper left out, callouts, sugar.
ATTEMPTS = (
    ("canonical", True, True),
    ("canonical", False, True),
    ("canonical", False, False),
    ("explicit", True, True),
    ("explicit", False, True),
    ("explicit", False, False),
)


def to_markdown(document, stats=None, page=""):
    """An old-format page as guide Markdown that to_document turns back into the same text (LF, no BOM)."""
    text = normalize(document)
    last = None
    for wrapper, callouts, sugar in ATTEMPTS:
        if wrapper == "canonical":
            md = _canonical(text, callouts, sugar, None, page)
        else:
            md = body_to_md(text, callouts, sugar, None, page) if is_wrapped(text) else None
        if md is None:
            continue
        last = md
        if to_document(md) == text:
            if stats is not None:
                # Run again to collect the per-span fallbacks of the attempt that won.
                if wrapper == "canonical":
                    _canonical(text, callouts, sugar, stats, page)
                else:
                    body_to_md(text, callouts, sugar, stats, page)
                stats.pages[(wrapper, callouts, sugar)] += 1
            return md
    error = ConversionError(f"{page or 'page'} doesn't round-trip")
    error.markdown = last
    raise error


# Repository commands


def run_git(*args):
    result = subprocess.run(["git", *args], cwd=REPO, capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f"pages_md.py: git {' '.join(args)} failed:\n{result.stderr.strip()}")
    return result.stdout


def read_file(path):
    """(text with LF and no BOM, had BOM, used CRLF)."""
    data = path.read_bytes()
    bom = data.startswith(b"\xef\xbb\xbf")
    text = data.decode("utf-8-sig")
    return normalize(text), bom, "\r\n" in text


def write_file(path, text, bom, crlf):
    if crlf:
        text = text.replace("\n", "\r\n")
    data = text.encode("utf-8")
    path.write_bytes((b"\xef\xbb\xbf" if bom else b"") + data)


def xml_pages():
    return sorted(p for p in (REPO / PAGES).rglob("*.xml") if p.is_file())


def rel(path):
    return path.relative_to(REPO).as_posix()


def diff(a, b, name):
    return "".join(difflib.unified_diff(a.splitlines(True), b.splitlines(True), f"{name} (page)",
                                        f"{name} (round trip)", n=1))


def cmd_verify(show):
    stats = Stats()
    failures = 0
    pages = xml_pages()
    for path in pages:
        text, _, _ = read_file(path)
        name = rel(path)
        try:
            to_markdown(text, stats, name)
        except ConversionError as e:
            failures += 1
            print(f"FAIL {name}")
            if e.markdown is not None:
                print(diff(text, to_document(e.markdown), name))
    passed = len(pages) - failures
    print(f"\n{passed} of {len(pages)} pages round-trip; {failures} fail.")
    labels = {
        ("canonical", True, True): "wrapper left out, full sugar",
        ("canonical", False, True): "wrapper left out, callouts kept as tags",
        ("canonical", False, False): "wrapper left out, no sugar",
        ("explicit", True, True): "keeps its <Document> wrapper",
        ("explicit", False, True): "keeps its <Document> wrapper, callouts kept as tags",
        ("explicit", False, False): "keeps its <Document> wrapper, no sugar",
    }
    for key, label in labels.items():
        if stats.pages[key]:
            print(f"  {stats.pages[key]:4} {label}")
    print(f"Lines that needed every escape: {stats.escaped_lines}")
    if stats.rejected:
        print("Spans left as bracket markup (the sugar would not give the same text):")
        for kind, count in stats.rejected.most_common():
            print(f"  {count:4} {kind}")
            for example in stats.examples[kind][:show]:
                print(f"         {example}")
    return 1 if failures else 0


def expand(args):
    found = []
    for arg in args:
        path = (REPO / arg) if not Path(arg).is_absolute() else Path(arg)
        if any(c in arg for c in "*?["):
            matches = [Path(m) for m in glob.glob(str(path), recursive=True)]
        elif path.is_dir():
            matches = list(path.rglob("*.xml"))
        else:
            matches = [path]
        for match in matches:
            if match.is_dir():
                found.extend(match.rglob("*.xml"))
            else:
                found.append(match)
    pages = []
    for path in sorted(set(p.resolve() for p in found)):
        name = rel(path)
        if not name.startswith(PAGES + "/") or path.suffix != ".xml":
            print(f"skipped {name}: not an .xml page under {PAGES}")
            continue
        if not path.exists():
            print(f"skipped {name}: no such file")
            continue
        pages.append(path)
    return pages


def cmd_convert(pages):
    if not pages:
        print("Nothing to convert.")
        return 1
    converted = {}
    for path in pages:
        text, bom, crlf = read_file(path)
        try:
            md = to_markdown(text, page=rel(path))
        except ConversionError:
            print(f"left {rel(path)}: it doesn't round-trip (see --verify)")
            continue
        target = path.with_suffix(".md")
        if target.exists():
            print(f"left {rel(path)}: {rel(target)} already exists")
            continue
        run_git("mv", rel(path), rel(target))
        write_file(target, md, bom, crlf)
        converted["/" + rel(path)[len("Resources/"):]] = "/" + rel(target)[len("Resources/"):]
        print(f"converted {rel(path)} -> {target.name}")
    if converted:
        rewrite_prototypes(converted)
    print(f"{len(converted)} of {len(pages)} pages converted.")
    return 0 if len(converted) == len(pages) else 1


def rewrite_prototypes(converted):
    """Points every prototype that names a converted page at its .md file."""
    pattern = re.compile("|".join(re.escape(old) for old in sorted(converted, key=len, reverse=True))
                         + r"(?![\w.])")
    for path in sorted((REPO / PROTOTYPES).rglob("*.yml")):
        data = path.read_bytes()
        if b"/ServerInfo/" not in data:
            continue
        text, bom, crlf = read_file(path)
        if not pattern.search(text):
            continue
        name = rel(path)
        marked = "/_WG/" not in f"/{name}"
        lines = text.split("\n")
        changed = 0
        for n, line in enumerate(lines):
            new = pattern.sub(lambda m: converted[m[0]], line)
            if new == line:
                continue
            if marked and "WOLFGATE" not in new:
                new = f"{new.rstrip()} {PROTO_MARKER}"
            lines[n] = new
            changed += 1
        write_file(path, "\n".join(lines), bom, crlf)
        print(f"updated {name}: {changed} line{'s' if changed != 1 else ''}")


def cmd_check():
    pages = xml_pages()
    if not pages:
        print("pages_md.py: every guide page is Markdown.")
        return 0
    print(f"{len(pages)} guide page{'s are' if len(pages) != 1 else ' is'} still .xml, such as {rel(pages[0])}.")
    print(f"Convert them with: {CONVERT_ALL}")
    return 1


# Test vectors

# (name, markdown) pairs; the document side is what to_document makes of them.
CASES = [
    ("plain_text", "Just a line of text.\n"),
    ("empty_page", ""),
    ("heading_levels", "# One\n## Two\n### Three\n"),
    ("heading_keeps_sugar_chars", "# A *starred* `title` [x](Y)\n"),
    ("indented_heading", "  ## Indented **heading**\n"),
    ("bold", "Some **bold** text.\n"),
    ("italic", "Some *italic* text.\n"),
    ("bold_italic", "Some ***loud*** text.\n"),
    ("mono", "Press `Ctrl` now.\n"),
    ("mono_is_verbatim", "Write `**x**` or `\\[bold]` to show them.\n"),
    ("mono_empty_is_literal", "Two `` backticks.\n"),
    ("mono_unclosed", "A lone ` backtick.\n"),
    ("nested_bold_in_italic", "*one **two** three*\n"),
    ("nested_italic_in_bold", "**one *two* three**\n"),
    ("bold_around_mono", "**see `this`**\n"),
    ("bold_around_tags", "**[color=red]red[/color] text**\n"),
    ("emphasis_inside_tag_content", "[color=#a4885c]*note*[/color]\n"),
    ("emphasis_intraword", "un*believ*able\n"),
    ("star_between_spaces", "2 * 3 = 6\n"),
    ("star_run_of_four", "a ****b**** c\n"),
    ("unclosed_italic", "An *unclosed span.\n"),
    ("unclosed_bold", "An **unclosed span.\n"),
    ("closer_needs_opener_length", "**a* b\n"),
    ("crossed_delimiters", "**a *b** c*\n"),
    ("opener_before_space", "a ** b** c\n"),
    ("closer_after_space", "**a ** b\n"),
    ("sugar_does_not_cross_lines", "*one\ntwo*\n"),
    ("sugar_does_not_cross_paragraphs", "**one\n\ntwo**\n"),
    ("sugar_does_not_cross_component_tag", "*a <GuideEntityEmbed Entity=\"X\"/> b*\n"),
    ("sugar_does_not_cross_comment", "*a <!-- note --> b*\n"),
    ("escape_star", "\\*not italic\\*\n"),
    ("escape_backtick", "a \\`b\\` c\n"),
    ("escape_paren", "[bold]\\(L)[/bold] after a tag\n"),
    ("escape_bang", "\\![x](/Textures/a.png)\n"),
    ("old_escapes_kept", "\\[bold] \\< \\> \\\\ \\/ \\- \\\" \\n\n"),
    ("escaped_backslash_then_star", "\\\\*a*\n"),
    ("trailing_backslash", "ends with \\\n"),
    ("link", "See [the glossary](WGGlossary).\n"),
    ("link_with_anchor", "See [rules](CoreRules#core-rule-1).\n"),
    ("lore_link", "Read about [Kyphrus](lore:Kyphrus).\n"),
    ("lore_link_without_id", "[x](lore:) stays text\n"),
    ("link_label_with_star_is_verbatim", "[a *b*](Page)\n"),
    ("link_target_with_space_is_not_a_link", "[x](not a link)\n"),
    ("link_inside_bold", "**[Piloting](Piloting)**\n"),
    ("closing_tag_then_paren", "[color=red]x[/color](text)\n"),
    ("tag_with_parameter_then_paren", "[color=red](x)[/color]\n"),
    ("tag_then_word_in_parens", "[bold](L)[/bold] is a link\n"),
    ("image", "![A caption](/Textures/x.png)\n"),
    ("image_without_caption", "![](/Textures/x.png)\n"),
    ("image_path_must_be_absolute", "![a](Textures/x.png)\n"),
    ("bang_before_closing_tag", "[bold]Defeat![/bold]\n"),
    ("bang_before_link", "Look![x](Page)\n"),
    ("attribute_with_sugar_chars", "[textlink=\"*a* `b`\" link=\"Page\"] and [keybind=\"Use*\"/]\n"),
    ("component_tag_attribute", "<GuideEntityEmbed Entity=\"A*B*\" Caption=\"**x**\"/>\n"),
    ("component_tag_across_lines", "<Box\n  Margin=\"*a*\">\n**in box**\n</Box>\n"),
    ("quoted_gt_in_attribute", "<Box Note=\"a > b *c*\">*d*</Box>\n"),
    ("multiline_comment", "<!--\n*not* **sugar**\n-->\n**after**\n"),
    ("list_items", "- **First** item\n- Second\n-- *Sub* item\n"),
    ("indented_body", "  # Title\n\n  Some **bold**.\n  - item\n"),
    ("quote_line_not_callout", "> **Quoted** line\n"),
    ("callout_tip", "> [!TIP]\n> Keep it *short*.\n"),
    ("callout_warning_two_paragraphs", "> [!WARNING]\n> First.\n>\n> Second.\n\nAfter.\n"),
    ("callout_note_indented", "  > [!NOTE]\n  > Indented.\n  text\n"),
    ("callout_at_end_without_newline", "> [!TIP]\n> Last"),
    ("callout_needs_exact_marker", "> [!tip]\n> stays a quote\n"),
    ("callout_followed_by_text", "> [!NOTE]\n> One.\nNot in it.\n"),
    ("hoisted_comment_attached", "<!-- WOLFGATE(Guidebook): a marker -->\n# Title\n"),
    ("hoisted_comment_own_line", "<!-- note -->\n\n# Title\n"),
    ("hoisted_multiline_comment", "<!--\nAbout this page.\n-->\n\n# Title\n"),
    ("hoisted_two_comments", "<!-- one -->\n<!-- two -->\n# Title\n"),
    ("hoisted_comment_then_blank_body", "<!-- one -->\n\n\n# Title\n"),
    ("comment_with_text_is_not_hoisted", "<!-- one --> text\n"),
    ("no_final_newline", "# Title\nLast line"),
    ("explicit_wrapper", "<Document>\n  # Title *x*\n</Document>\n"),
    ("explicit_wrapper_after_comment", "<!-- c --><Document>\n# T\n</Document>"),
    ("bom_and_crlf", "\ufeff# Title\r\nSome **bold**.\r\n"),
    ("crlf_callout", "> [!TIP]\r\n> Tip.\r\n"),
    ("unicode_text", "Caf\u00e9 **na\u00efve** \u2014 \u65e5\u672c\n"),
    ("tabs", "\t**tab**\tsep\n"),
]

# Real pages for the vectors, chosen for variety; the .md file is read if the page is converted already.
REAL_PAGES = [
    "_WG/Guidebook/Sections/Ships",
    "_WG/Guidebook/WritingPages",
    "_Mono/Guidebook/Shipyard/Takeaway",
    "_Mono/Guidebook/Factions/caelestinus",
    "_Mono/Guidebook/Misc/ArmorExplanation",
    "_Mono/Guidebook/Specifications/ballistics",
    "_HL/Guidebook/Mobs/Synth",
    "_NF/Guidebook/MobsHostileExpedition/carps",
    "_NF/Guidebook/CargoHauling",
    "_WG/Newbie/Guidebook/Rules/Conflict/Six_NewPlayers",
    "Guidebook/Science/Cyborgs",
    "Guidebook/Survival",
    "Guidebook/Mobs/Skrell",
    "Guidebook/Antagonist/SpaceNinja",
    "_Mono/Guidebook/Robotics/mechs",
    "Guidebook/NewPlayer/NewPlayer",
]


def build_vectors():
    vectors = [{"name": name, "markdown": md, "document": to_document(md)} for name, md in CASES]
    for page in REAL_PAGES:
        md_path = REPO / PAGES / (page + ".md")
        xml_path = REPO / PAGES / (page + ".xml")
        if md_path.exists():
            md = normalize(md_path.read_bytes().decode("utf-8-sig"))
        elif xml_path.exists():
            md = to_markdown(normalize(xml_path.read_bytes().decode("utf-8-sig")), page=page)
        else:
            sys.exit(f"pages_md.py: vector page {page} is missing")
        name = "page_" + re.sub(r"[^A-Za-z0-9]+", "_", page).strip("_").lower()
        vectors.append({"name": name, "markdown": md, "document": to_document(md)})
    return vectors


def cs_string(text):
    out = ['"']
    for c in text:
        if c == "\\":
            out.append("\\\\")
        elif c == '"':
            out.append('\\"')
        elif c == "\n":
            out.append("\\n")
        elif c == "\r":
            out.append("\\r")
        elif c == "\t":
            out.append("\\t")
        elif " " <= c <= "~":
            out.append(c)
        else:
            out.append(f"\\u{ord(c):04X}")
    out.append('"')
    return "".join(out)


def cs_literal(text, indent):
    """A C# expression for text: one literal per source line, joined with + (folded at compile time)."""
    parts = re.findall(r"[^\n]*\n|[^\n]+", text) or [""]
    return f"\n{indent}+ ".join(cs_string(p) for p in parts)


def render_vectors_cs(vectors):
    lines = [
        "// <auto-generated>",
        f"// Generated by python Tools/_WG/Guidebook/pages_md.py --vectors from {VECTORS}. Don't edit by hand.",
        "// </auto-generated>",
        "",
        "namespace Content.Tests._WG.Guidebook;",
        "",
        "/// <summary>Guide Markdown test vectors made by the Python reference: name, Markdown and the document it gives.</summary>",
        "public static class WGGuideMarkdownVectors",
        "{",
        "    public static readonly (string Name, string Markdown, string Document)[] All =",
        "    {",
    ]
    for v in vectors:
        lines.append("        (")
        lines.append(f"            {cs_string(v['name'])},")
        lines.append(f"            {cs_literal(v['markdown'], '            ')},")
        lines.append(f"            {cs_literal(v['document'], '            ')}),")
    lines += ["    };", "}", ""]
    return "\n".join(lines)


def cmd_vectors():
    vectors = build_vectors()
    (REPO / VECTORS).write_bytes((json.dumps(vectors, ensure_ascii=True, indent=2) + "\n")
                                 .replace("\n", "\r\n").encode("utf-8"))
    cs = REPO / VECTORS_CS
    cs.parent.mkdir(parents=True, exist_ok=True)
    cs.write_bytes(render_vectors_cs(vectors).replace("\n", "\r\n").encode("utf-8"))
    print(f"Wrote {len(vectors)} vectors to {VECTORS} and {VECTORS_CS}.")
    return cmd_self_test()


def cmd_self_test():
    vectors = json.loads((REPO / VECTORS).read_bytes().decode("utf-8"))
    failures = 0
    for v in vectors:
        got = to_document(v["markdown"])
        if got != v["document"]:
            failures += 1
            print(f"FAIL {v['name']}")
            print(diff(v["document"], got, v["name"]))
    for name, md in CASES:
        doc = to_document(md)
        again = to_document(to_markdown(doc, page=name))
        if again != doc:
            failures += 1
            print(f"FAIL round trip of {name}")
    print(f"{len(vectors)} vectors and {len(CASES)} case round trips checked; "
          f"{failures} failure{'s' if failures != 1 else ''}.")
    return 1 if failures else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--verify", action="store_true", help="check every .xml page round-trips")
    mode.add_argument("--convert", nargs="+", metavar="PATH", help="convert pages: files, folders or globs")
    mode.add_argument("--all", action="store_true", help="convert every .xml page under Resources/ServerInfo")
    mode.add_argument("--check", action="store_true", help="fail if any page under Resources/ServerInfo is .xml")
    mode.add_argument("--vectors", action="store_true", help="write the test vectors")
    mode.add_argument("--self-test", action="store_true", help="check to_document against the vectors")
    parser.add_argument("--examples", type=int, default=3, help="examples per fallback kind in --verify")
    args = parser.parse_args()
    if args.verify:
        return cmd_verify(args.examples)
    if args.convert:
        return cmd_convert(expand(args.convert))
    if args.all:
        return cmd_convert(xml_pages())
    if args.check:
        return cmd_check()
    if args.vectors:
        return cmd_vectors()
    return cmd_self_test()


if __name__ == "__main__":
    sys.exit(main())
