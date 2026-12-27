# Guide Markdown

The page format of the Wolfgate guidebook. A guide page is a `.md` file under `Resources/ServerInfo`, named by the
`text:` path of a `guideEntry` prototype. At load the page is turned into the old document markup (the `.xml` format:
`<Document>`, component tags, rich text) and parsed by the stock guidebook parser, so every component tag and bracket
tag of the old format still works inside a Markdown page.

This file is normative. Three implementations follow it and must agree byte for byte:

- `Tools/_WG/Guidebook/pages_md.py`: `to_document`, the reference, and `to_markdown`, the converter.
- `Content.Shared/_WG/Guidebook/Markdown/WGGuideMarkdown.cs`: `ToDocument`, used by the client and the server.
- The panel's TypeScript port.

`Tools/_WG/Guidebook/vectors.json` holds pairs of Markdown and the document text the reference makes of it. An
implementation is correct when it gives the `document` of every pair from its `markdown`.

This is not CommonMark. The rules below are the whole format; anything they don't turn into markup is copied as it is.

## Which format a page is in

The extension of the page's path decides it, at every place a page file is read: `.md` (any case) is guide Markdown,
anything else is old document markup and is used as stored. Content is never sniffed. An uploaded override under
`/Uploaded/guidebook/` is named `<EntryId>.md` or `<EntryId>.xml` after the entry's own page, so it is in the same
format.

## Terms

- **Whitespace** means a space (U+0020) or a tab (U+0009). Nothing else counts, not even other Unicode spaces.
- **Letter** means `A` to `Z` or `a` to `z`; **digit** means `0` to `9`. Only ASCII counts.
- A **line** is the text between two line feeds (or the start or end of the page). Lines never include their line
  feed.
- Indexes and lengths count UTF-16 code units in C# and TypeScript and code points in Python. The format only ever
  tests ASCII characters, so the results agree.

## 1. Input

1. If the text starts with U+FEFF (a byte order mark), drop that one character.
2. Replace every CR LF pair with LF. A lone CR is kept as an ordinary character.

The output always uses LF line endings and has no byte order mark.

## 2. Page structure

### 2.1 Pages that keep their wrapper

Scan the page line by line with the line scanner (section 4). If any component tag region (section 4.1) starts with
`<Document` and is either exactly those nine characters long or has `>`, a space or a tab as its tenth character, the
page **keeps its wrapper**: the output is the body conversion (section 3) of the whole page, and nothing is added.

The converter writes this form only for pages whose wrapper can't be left out without changing a byte: text or odd
whitespace around `<Document>` or `</Document>`.

### 2.2 Hoisted comment lines

Otherwise, find the **hoisted lines**: the longest run of lines at the top of the page in which each line is a
comment line. A comment line is, from the current position: optional whitespace, then one or more comments
(`<!--` up to the next `-->`, which may be on a later line; the lines it crosses belong to the run), each followed by
optional whitespace, then a line feed. A comment that never closes ends the run before its line. A line at the very
end of the page with no line feed after it is not a comment line.

Let `p` be the index just past the line feed of the last hoisted line, or 0 if there are none.

- `p` is 0: the **head** is empty and the **body** is the whole page.
- The character at `p` is a line feed (an empty line follows the hoisted lines): the head is the text before `p`
  (ending in its line feed) and the body starts after that empty line, at `p + 1`.
- Otherwise: the head is the text before `p` without its last line feed, and the body starts at `p`. The last
  comment then sits directly before `<Document>` on the same line, which is where a `WOLFGATE` marker for the first
  body line goes in the old format.

### 2.3 Output

The output is: the head, then `<Document>` and a line feed, then the body conversion (section 3) of the body, then
the closing:

- `</Document>` and a line feed if the body is empty or ends with a line feed;
- otherwise a line feed and `</Document>`, with nothing after it.

## 3. Body conversion

Split the text at line feeds (a text ending in a line feed gives a last, empty line). Convert each line in order and
join the results with line feeds. The **state** carried from line to line is one of: normal, inside a comment, inside
a component tag, inside a quoted value of a component tag. It starts as normal.

### 3.1 Callouts

When the state is normal and a line is exactly: optional whitespace (the **indent**), then `> [!TIP]`,
`> [!WARNING]` or `> [!NOTE]`, with nothing after, it opens a callout. It is case-sensitive. The line becomes the
indent followed by `<Callout Kind="tip">`, `<Callout Kind="warning">` or `<Callout Kind="note">`.

Each following line that starts with the indent and then `>` belongs to the callout, whatever the state. Take the text
after that `>`:

- If it is empty, the output line is empty.
- Otherwise drop one leading space if there is one; the output line is the indent, two spaces, then the line
  conversion (section 4) of what is left, with the state carried as usual.

The first line that doesn't start with the indent and `>`, or the end of the text, ends the callout: the line
`indent</Callout>` is written before it (or last, at the end of the text), and that line is then converted as usual.
Callouts don't nest: inside one, a line opening another is ordinary content.

### 3.2 Other lines

Any other line is replaced by its line conversion.

## 4. Line conversion

### 4.1 Regions

A line is split into regions, from left to right, starting in the carried state:

- **Inside a comment**: up to and including the next `-->` is a comment region, and the state becomes normal. With no
  `-->` on the line, the rest of the line is a comment region and the state stays.
- **Inside a component tag** (quoted or not): scan from the start of the line with the tag scan below. The scanned
  part is a tag region.
- **Normal**: a **text run** reaches up to the next `<` that isn't escaped. Scanning it, a `\` always takes the next
  character with it, so `\<` never ends a run. Then, at that `<`:
  - `<!--` starts a comment region, up to and including the next `-->` on the line; if there is none, the rest of the
    line, and the state becomes inside a comment.
  - Any other `<` starts a component tag region, scanned with the tag scan from the character after it.

**Tag scan.** Outside a quoted value, `"` opens one and `>` ends the tag (the region includes it; the state becomes
normal). Inside a quoted value, `\` takes the next character with it and `"` closes the value. If the line ends first,
the region runs to the end of the line and the state becomes inside a component tag, quoted or not.

Comment and tag regions are copied as they are. Text runs are converted (section 5).

## 5. Text runs

### 5.1 Headings

If the first character of the run that isn't whitespace is `#`, the run is copied as it is. Headings are shown as
typed by the old parser, so nothing in them is read as markup.

### 5.2 Tokens

Otherwise read the run from left to right. At each position the first rule that matches, in this order, makes a
token:

1. **Escape.** `\` followed by a character `c`. If `c` is one of `` * ` ( ! `` the token's output is `c` alone.
   Otherwise the output is both characters as typed, so the old escapes (`\[`, `\]`, `\<`, `\>`, `\\`, `\/`, `\-`,
   `\"`, `\n`, ...) reach the old parser unchanged. A `\` at the end of the run outputs itself.
2. **Code span.** `` ` `` with another `` ` `` later in the run and at least one character between. The content is
   everything between the two backticks, copied as it is: no escapes, sugar or links are read inside. Output:
   `[mono]content[/mono]`. A backtick with no later backtick in the run, or directly followed by one, outputs itself.
   Because the content reaches the old parser as rich text, `[` and `<` in it still take a backslash.
3. **Image.** `!` then `[`, a caption of zero or more characters none of which is `[`, `]`, `"` or `\`, then `](`,
   then a path that starts with `/` and runs over characters other than space, tab, `(`, `)`, `"`, `\`, `[`, `]`, `<`
   and `>`, then `)`. Output: `<GuideImage Path="path" Caption="caption"/>`, or `<GuideImage Path="path"/>` when the
   caption is empty. A `!` that doesn't start an image outputs itself.
4. **Link.** `[`, a label of one or more characters none of which is `[`, `]`, `"`, `\` or `=` and whose first
   character isn't `/`, then `](`, then a target of one or more characters from `A-Z a-z 0-9 _ . - # :`, then `)`.
   The label is copied as it is. The `/` and `=` rules keep `[/color](text)` and `[color=red](x)` as tags followed by
   text; a lone tag name such as `[bold](L)` is still a link, so write `[bold]\(L)` there.
   - A target `lore:` followed by at least one character is a lore link: `[lorelink="label" link="rest"]`, where
     `rest` is the target after `lore:`. A target of exactly `lore:` is not a link.
   - Any other target: `[textlink="label" link="target"]`. A target may carry a heading slug: `PageId#slug`.
5. **Bracket tag.** `[` starting a tag of the old rich text, by this grammar (whitespace is spaces and tabs):
   - closing: `[` `/` ws* name ws* `]`
   - opening: `[` then one or more attributes, each ws* name ws* (`=` ws* value)?, then ws*, then `]` or `/` ws* `]`
   - name: a letter, then letters and digits
   - value: `"` ... `"` (inside, `\` takes the next character with it), or `#` or a letter followed by `#`, letters
     and digits, or an optional `+` or `-` followed by one or more digits

   The whole tag is copied as it is and nothing inside it is read as sugar. A `[` that starts neither a link nor a tag
   outputs itself.
6. **Star run.** One or more `*` in a row (escaped stars are escape tokens, never part of a run). A run of four or more
   is plain text. A run of one, two or three is a delimiter candidate: it **can open** if a character follows it in
   the run and that character isn't whitespace, and it **can close** if a character precedes it in the run and that
   character isn't whitespace. Its output is its stars unless pairing (5.3) replaces it.
7. **Plain text.** Anything else outputs itself.

Tokens never overlap: after a token, reading goes on right after it.

### 5.3 Emphasis

Pair the delimiter candidates of the run in order, with a stack of openers, empty at the start of each run:

1. If the candidate can close, look down the stack from the top for an opener of the same length. If there is one,
   the two are a pair; that opener and every opener above it leave the stack (the ones above stay plain stars). Go on
   with the next candidate.
2. Otherwise, if the candidate can open, push it.
3. Otherwise it stays plain stars.

Openers left on the stack at the end of the run stay plain stars. A pair of length 1 becomes `[italic]` and
`[/italic]`, length 2 `[bold]` and `[/bold]`, length 3 `[bolditalic]` and `[/bolditalic]`.

Since pairing happens within one run, emphasis never crosses a line end, a comment, a component tag or a code span.
It may enclose bracket tags, code spans and links of the same run: `**[color=red]x[/color]**` is bold red text.

## 6. What stays as it was

- Lists: a line whose text starts with `-` (or `--` for a sub-item) is a list item, as before.
- Paragraphs: a blank line separates them, as before; a single line feed inside a paragraph is a space.
- Component tags (`<Box>`, `<GuideEntityEmbed Entity="..."/>`, `<Table>`, ...), comments, and every bracket tag with
  no Markdown form (`[color=...]`, `[keybind="..."/]`, `[head=2]`, ...). They are legal everywhere, so a span the
  sugar can't express exactly is written with bracket tags.
- The old parser's rules: a comment may not be the first thing inside a container tag, `<` and `[` meant as text take
  a backslash, a heading line shows its text as typed.

There is no `_` emphasis (IDs are full of underscores), no pipe tables, no numbered lists, no raw HTML and no
reference links.

## 7. Writing a page

```markdown
<!-- A comment line at the top stays out of the page. -->
# Ships and flight

Flying a ship starts at the **shuttle console**. See [Piloting](Piloting) and [the Lattice](WGLatticeGuide#drift).

> [!TIP]
> Buy fuel *before* you leave.

- Press `Z` to open the radar.
- [color=#a4885c]Old bracket tags[/color] still work.

![The helm](/Textures/_WG/Guidebook/helm.png)
```

## 8. Converting old pages

`python Tools/_WG/Guidebook/pages_md.py` converts `.xml` pages (`--convert <path>...` or `--all`), proves the
round trip first (`--verify`) and reports leftovers (`--check`). Its rule is that converting a page and transpiling
it back gives the original text, byte for byte apart from line endings and a byte order mark. The converter works
line by line: it tries every sugar form a line allows, one span at a time, and keeps a form only if the line still
transpiles back to the same text. Escapes are added only where a character would otherwise be read as Markdown.
When a page can't drop its wrapper without a change, it keeps `<Document>` (section 2.1). The result is never lossy:
a span that can't be written as Markdown keeps its bracket markup.

`--vectors` regenerates `vectors.json` and the C# copy of it, `Content.Tests/_WG/Guidebook/WGGuideMarkdownVectors.cs`.
