---
name: wg-ui
description: Rules for windows, buttons, icons, capitalization of player-facing text, sprites and guidebook pages. Use when adding or changing anything a player sees or clicks, or when designing a window, sprite, ship or map.
---

# What players see

Read first, for the part you are doing:

| Doing | Read |
|---|---|
| A window, sprite, ship or map | `Docs/_WG/ArtDirection/README.md` |
| Labels, buttons, icons | "Player-facing text", "Buttons that can't be undone" and "Icons" in `Wolfgate Guidelines.md`, section 5 |
| A guidebook page | `Resources/ServerInfo/_WG/Guidebook/WritingPages.md` and `Docs/_WG/Guidebook/page-format.md` |
| Any art, sound or description | `Docs/_WG/Contributing/AI_POLICY.md` |

## Text

- Title Case for anything a player clicks or reads as a name: verbs and their categories, action and alert names, buttons, tabs, window titles, section headers, and option, trait and dropdown names ("Point at Location").
- Popups, tooltips, examine lines, placeholders and prompts are sentences. Item names stay lower case.
- A string used both as a menu entry and inside a sentence gets a `.menu` attribute for the entry.
- Player text that reaches chat or radio needs `FormattedMessage.RemoveMarkupPermissive`. `SanitizeAnnouncement` doesn't strip markup.

## Windows

- Colors, fonts and textures come from the active `WolfgateSkin`, never from hex values in the window. Check the window in both skins.
- A `DefaultWindow` subclass must not name a control `CloseButton`, `ContentsContainer`, `TitleLabel` or `WindowHeader`.
- A button whose action can't be undone is a `WGWarnButton` with a short label and the consequence in `Warning`. Don't use a `ConfirmButton` with long `ConfirmationText`.

## Icons

- Generic or simple icons come from the shared Font Awesome Free set (module `FontAwesome`), not new sprites. Never add another copy of it.
- For a glyph: `WGFontAwesome.Label(name)`.
- Where a texture is needed: `WGFontAwesome.Sprite` or `WGFontAwesome.Texture`, or `/Textures/_WG/FontAwesome/Solid/<name>.svg.192dpi.png` in YAML. Add a missing one to `TEXTURES` in `Tools/_WG/FontAwesome/font_awesome.py`.
- `Content.Client/_WG/FontAwesome/README.md` has the details.

## Checking

Client code is sandboxed. Start a real client and search its log for `Sandbox violation`. Then look at the change with the client harness (skill `wg-testing`), and attach the pictures to the pull request.
