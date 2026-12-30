"""Reads and writes prototype files one top-level prototype at a time.

A file is split into segments, one per prototype: the comment lines directly above it, its body and the blank lines
after it. Saving only re-emits the bodies of prototypes that changed, so every other line keeps its exact text.
"""

import json
import re
from pathlib import Path

import yaml


class _Loader(yaml.SafeLoader):
    """SafeLoader that reads `!type:X` tags and only treats true/false as booleans, as SS14 does."""


_Loader.yaml_implicit_resolvers = {
    key: [(tag, regex) for tag, regex in resolvers if tag not in (
        "tag:yaml.org,2002:bool", "tag:yaml.org,2002:timestamp")]
    for key, resolvers in yaml.SafeLoader.yaml_implicit_resolvers.items()
}
_Loader.add_implicit_resolver("tag:yaml.org,2002:bool", re.compile(r"^(?:true|false)$"), list("tf"))


def _typed(loader, suffix, node):
    if isinstance(node, yaml.MappingNode):
        data = loader.construct_mapping(node, deep=True)
        return {"!type": suffix, **data}
    if isinstance(node, yaml.ScalarNode) and node.value == "":
        return {"!type": suffix}
    raise yaml.constructor.ConstructorError(None, None, f"unexpected !type:{suffix} value", node.start_mark)


_Loader.add_multi_constructor("!type:", _typed)


def parse(text):
    return yaml.load(text, Loader=_Loader)


_DOC_START = re.compile(r"^- ")
_KIND = re.compile(r"^(?:- | {2})type:[ \t]*(\w+)[ \t]*$", re.MULTILINE)
_PLAIN = re.compile(r"^[A-Za-z_][A-Za-z0-9_.\-/]*$")
_RESERVED = {"true", "false", "null", "yes", "no", "on", "off", "y", "n", "~"}
_SPACED = {"branches", "tasks"}


class Segment:
    def __init__(self, comments, body, trailing, kinds=None):
        self.comments = comments
        self.body = body
        self.trailing = trailing
        self.data = self._read(body, kinds)

    @staticmethod
    def _read(body, kinds):
        """The prototype's data, or None for one of a kind that isn't wanted and so stays as text."""
        if not body:
            return None
        if kinds is not None:
            kind = _KIND.search(body)
            if kind is None or kind.group(1) not in kinds:
                return None
        return parse(body)[0]

    @property
    def text(self):
        return "".join(self.comments) + self.body + "".join(self.trailing)


class PrototypeFile:
    """
    One prototype file, kept as its preamble and a segment per top-level prototype. With kinds, only prototypes of
    those types are read; the rest are kept as text and never change.
    """

    def __init__(self, path, kinds=None):
        self.path = Path(path)
        raw = self.path.read_bytes().decode("utf-8")
        self.crlf = "\r\n" in raw
        lines = raw.replace("\r\n", "\n").splitlines(keepends=True)
        starts = [i for i, line in enumerate(lines) if _DOC_START.match(line)]
        heads = []
        for start in starts:
            head = start
            while head > 0 and lines[head - 1].startswith("#"):
                head -= 1
            heads.append(head)

        self.preamble = "".join(lines[:heads[0]]) if heads else "".join(lines)
        self.segments = []
        for index, start in enumerate(starts):
            end = heads[index + 1] if index + 1 < len(starts) else len(lines)
            body_end = end
            while body_end > start and lines[body_end - 1].strip() == "":
                body_end -= 1
            self.segments.append(
                Segment(lines[heads[index]:start], "".join(lines[start:body_end]), lines[body_end:end], kinds))

    def find(self, kind, prototype_id):
        for segment in self.segments:
            if segment.data and segment.data.get("type") == kind and segment.data.get("id") == prototype_id:
                return segment
        return None

    def replace(self, kind, prototype_id, data):
        segment = self.find(kind, prototype_id)
        if segment is None:
            raise KeyError(f"{kind} {prototype_id} is not in {self.path.name}")
        segment.body = emit(data)
        segment.data = data

    def add(self, data, comment=None):
        if self.segments and not self.segments[-1].trailing:
            self.segments[-1].trailing = ["\n"]
        comments = [f"# {line}\n" for line in comment.splitlines()] if comment else []
        self.segments.append(Segment(comments, emit(data), []))

    def remove(self, kind, prototype_id):
        segment = self.find(kind, prototype_id)
        if segment is None:
            raise KeyError(f"{kind} {prototype_id} is not in {self.path.name}")
        index = self.segments.index(segment)
        del self.segments[index]
        if index == len(self.segments) and self.segments:
            self.segments[-1].trailing = []

    def text(self):
        text = self.preamble + "".join(s.text for s in self.segments)
        if not text.endswith("\n"):
            text += "\n"
        return text.replace("\n", "\r\n") if self.crlf else text

    def save(self):
        self.path.write_bytes(self.text().encode("utf-8"))


def scalar(value):
    if value is None:
        return "null"
    if value is True:
        return "true"
    if value is False:
        return "false"
    if isinstance(value, int):
        return str(value)
    if isinstance(value, float):
        text = repr(value)
        return text[:-2] if text.endswith(".0") else text
    text = str(value)
    if _PLAIN.match(text) and text.lower() not in _RESERVED and not _numeric(text):
        return text
    return json.dumps(text, ensure_ascii=False)


def _numeric(text):
    try:
        float(text)
        return True
    except ValueError:
        return False


def _is_scalar(value):
    return not isinstance(value, (dict, list))


def emit(data):
    """A top-level prototype as YAML in the house style, ending with a newline."""
    lines = []
    _item(data, 0, lines, spaced=False)
    return "\n".join(lines) + "\n"


def _ordered(data):
    """A branch's conditions come before its tasks, as the prototype files write them."""
    if "tasks" in data and "preconditions" in data and "!type" not in data:
        return [("preconditions", data["preconditions"])] + [(k, v) for k, v in data.items() if k != "preconditions"]
    return list(data.items())


def _mapping(data, indent, lines, first_prefix=None):
    pad = " " * indent
    first = True
    for key, value in _ordered(data):
        if key == "!type":
            continue
        lead = first_prefix if first and first_prefix is not None else pad
        first = False
        if isinstance(value, dict) and "!type" in value:
            lines.append(f"{lead}{key}: !type:{value['!type']}")
            _mapping(value, indent + 2, lines)
        elif isinstance(value, dict):
            if not value:
                lines.append(f"{lead}{key}: {{}}")
                continue
            lines.append(f"{lead}{key}:")
            _mapping(value, indent + 2, lines)
        elif isinstance(value, list) and not value:
            lines.append(f"{lead}{key}: []")
        elif isinstance(value, list) and all(isinstance(v, (int, float)) and not isinstance(v, bool) for v in value):
            lines.append(f"{lead}{key}: [ {', '.join(scalar(v) for v in value)} ]")
        elif isinstance(value, list) and all(_is_scalar(v) for v in value):
            # Names go one per line, level with their key, as the prototype files write them.
            lines.append(f"{lead}{key}:")
            lines.extend(f"{pad}- {scalar(v)}" for v in value)
        elif isinstance(value, list):
            lines.append(f"{lead}{key}:")
            for index, item in enumerate(value):
                if index and key in _SPACED:
                    lines.append("")
                _item(item, indent + 2, lines, spaced=key in _SPACED)
        else:
            lines.append(f"{lead}{key}: {scalar(value)}")


def _item(value, indent, lines, spaced):
    pad = " " * indent
    if isinstance(value, dict) and "!type" in value:
        lines.append(f"{pad}- !type:{value['!type']}")
        _mapping(value, indent + 2, lines)
    elif isinstance(value, dict):
        if not value:
            lines.append(f"{pad}- {{}}")
            return
        _mapping(value, indent + 2, lines, first_prefix=f"{pad}- ")
    elif isinstance(value, list):
        inner = ", ".join(scalar(v) for v in value) if all(_is_scalar(v) for v in value) else None
        if inner is None:
            raise ValueError("nested block lists are not supported")
        lines.append(f"{pad}- [ {inner} ]")
    else:
        lines.append(f"{pad}- {scalar(value)}")


def check(paths, kinds=None):
    """Re-emits every prototype in the files, or only those of the kinds, and returns the ones that don't read back the same."""
    problems = []
    for path in paths:
        for segment in PrototypeFile(path, kinds).segments:
            if segment.data is None:
                continue
            again = parse(emit(segment.data))[0]
            if again != segment.data:
                problems.append(f"{path.name}: {segment.data.get('type')} {segment.data.get('id')}")
    return problems
