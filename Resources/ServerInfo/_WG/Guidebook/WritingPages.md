<!--
The writing guide. Each section shows the Markdown, then the result, so this page also proves every construct still
parses. Anything that breaks shows a red error box here.
-->

# Writing Guide Pages

Guide pages are Markdown files under `Resources/ServerInfo`, one per guide entry. A blank line starts a new paragraph. The full rules are in `Docs/_WG/Guidebook/page-format.md`.

## Headings

Start a line with `#`, `##` or `###` for a heading. The outline and the anchors for links come from headings, so keep one idea per heading. A heading shows exactly what you type, so keep markup out of it.

## Text

`**bold**` gives **bold**, `*italic*` gives *italic* and `***both***` gives ***both***. Backticks show text in a fixed-width font, exactly as typed: \`Ctrl\` gives `Ctrl`. A span starts and ends on the same line.

A star or backtick with no partner on its line shows as it is. If one would pair up by mistake, put a backslash before it. Do the same for a `\<` or a `\[` that is meant as text.

Bracket tags from the old format still work anywhere in a page. Use them where Markdown has no word for it: `\[color=#5FBF73]green\[/color]` gives [color=#5FBF73]green[/color], and `\[keybind="OpenGuidebook"/]` shows the player's own key for an action: [keybind="OpenGuidebook"/].

## Lists

A line starting with a dash is a list item, and two dashes make a sub-item:
- The first item.
- The second item.
-- A sub-item under it.

## Links

`\[the glossary](WGGlossary)` opens another page by its entry ID: [the glossary](WGGlossary). Add `#heading-slug` to the ID to open the page at a heading. A link's hover shows the start of the page it opens.

`\[Kyphrus](lore:Kyphrus)` opens a page of the lore book instead: [Kyphrus](lore:Kyphrus).

Every page lists its related pages and the pages that link to it at the bottom. To suggest pages yourself, give the entry a `related:` list in its `guideEntry` prototype.

## Glossary Terms

The first time a page uses a term from the glossary, it is drawn in a softer colour with its definition on hover. Nothing is needed in the page for this. To add a term, add a line to the glossary page in the form it describes at its top.

## Callouts

Lines starting with `>` make a callout when the first one is `> \[!TIP]`, `> \[!WARNING]` or `> \[!NOTE]`:

> [!TIP]
> Keep a callout to a sentence or two.

> [!WARNING]
> Use a warning only when a mistake costs the player something.

> [!NOTE]
> A note, for anything else worth setting apart.

## Pictures

`!\[A caption](/Textures/Logo/logo.png)` shows a picture with a caption under it:

![A picture with its caption](/Textures/Logo/logo.png)

For a sprite, use the tag and give the RSI as the path with a state. `Scale="2"` draws it twice as large:
<GuideImage Path="/Textures/Objects/Tools/emag.rsi" State="icon" Scale="2" Caption="An RSI state at twice its size"/>

## Layout

Component tags lay things out. `\<Box\>` puts its children in a row, centred:
<Box>
  <GuideEntityEmbed Entity="ClothingHandsGlovesColorYellow" Caption="Insulated gloves"/>
</Box>

`\<GuideEntityEmbed Entity="..." Caption="..."/\>` shows an item card. Players can examine it, and when the item has its own guide page, a link under the card opens it.

`\<ColorBox Color="#1E2128" OutlineColor="#6FA3E0"\>` draws a filled box with an outline around one child:
<ColorBox Color="#1E2128" OutlineColor="#6FA3E0">
  <Box Margin="6">
    A box with a blue outline.
  </Box>
</ColorBox>

`\<Table Columns="2"\>` fills its children into columns, left to right:
<Table Columns="2">
  <Box HorizontalAlignment="Left">**Tag**</Box>
  <Box HorizontalAlignment="Left">**Use**</Box>
  <Box HorizontalAlignment="Left">Box</Box>
  <Box HorizontalAlignment="Left">A row of things.</Box>
</Table>

`\<Collapsible Title="..."\>` hides its children under a header button. Add `Open="true"` to start it open:
<Collapsible Title="Show the details">
  Long tables, full recipe lists and rarely needed detail can live here.
</Collapsible>
<Collapsible Title="This one starts open" Open="true">
  It closes when you press its header.
</Collapsible>

`\<Steps\>` numbers each child down the left. Put each step in its own `\<Box\>`:
<Steps>
  <Box HorizontalAlignment="Left">Open the shipyard console.</Box>
  <Box HorizontalAlignment="Left">Insert your ID card.</Box>
  <Box HorizontalAlignment="Left">Pick a ship and buy it.</Box>
</Steps>

## Comments

`\<!-- ... --\>` is a comment that never shows. Comment lines at the very top of a page are kept out of its contents. Elsewhere, start a line with the comment, and never put one first inside a tag such as a box.
