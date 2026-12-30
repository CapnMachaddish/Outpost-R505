# AI policy

Wolfgate welcomes AI-assisted development. Use a coding agent, a chat window, autocomplete, or none of them. Nobody gets a medal or a side-eye either way.

We also want people to get good at it. If you've never used an agent, or never opened an SS14 codebase, you can learn both here: start with [Getting Started With AI](GETTING_STARTED_WITH_AI.md).

One rule holds the rest up: **your name is on the PR, so the work is yours.** "The AI did it" is not a bug report. It's a confession.

## Code

Use AI as much as you like, including for whole features. Before you mark a PR ready:

- **Understand it.** You can explain what the change does, why it's built that way and what it might break. If a reviewer asks, the answer comes from you.
- **Run it.** Build it, test it and try it in the game. Tests an agent wrote count once you've checked that they fail when the feature is broken.
- **Look before you build.** Agents love writing a second copy of something we already have. Search first.
- **Keep it reviewable.** Stay under 100 changed files, or CodeRabbit won't review the PR. If you couldn't review it in one sitting, split it anyway. Agents write faster than maintainers read.

Don't understand part of it yet? Open a draft PR and say which part. That's a good question, not a failed PR.

## Do I have to say I used AI?

No. We review the work, not the tools behind it. Everything else on this page still applies, whether or not you mention it.

## Agents

- An agent works for a person. That person answers for the change and the review.
- Agents can open PRs. A person has to read the change before it's merged.
- Maintainers can use another agent to help review a PR, on top of CodeRabbit. The decision to merge is still theirs.
- Agents don't approve PRs. An agent merges one only when a maintainer asks it to.
- Start your agent in the repo so it reads `AGENTS.md`. It will save you both an argument with CI.
- Never paste secrets, player data, staff logs or private messages into an AI tool.

## Writing in the game

**People write the descriptions. AI can write the labels.**

For example, AI can name a window "Cargo Orders" or an item "steel pipe". A person writes what you read when you examine that pipe.

**Written by a person:**

- Descriptions of items, ships, creatures and places
- Lore, books and guidebook pages
- Dialogue, radio chatter and announcements
- Names of characters, places and factions

**Fine to leave to AI:**

- Titles, buttons, menus and settings
- Plain item names
- Short working messages, like "Not enough power"
- Admin and debug text

AI can draft any of these for you to rewrite. What goes in the game is your rewrite, and swapping a few words doesn't count. Players can smell a chatbot through a hardsuit.

Not written yet? Put in an obvious placeholder or a draft marked as one, and list it in the PR, so a person writes or rewrites it before the merge.

## PR descriptions, commits and docs

AI can draft these. You check that every line is true and cut what nobody needs.

## Sprites, audio and voice

**AI and scripts can handle the simple stuff. People make the art.**

**Fine to leave to AI or a script:**

- Extremely simple icons that Font Awesome doesn't have. If it has one, use that.
- Recolors of art a person made
- Basic effects, like a puff of smoke or a beep

**Made by a person:**

- Creatures, characters, clothing, items and ships
- Music and voice lines
- Anything else more than extremely simple

For that second list, use AI to work out what you want, then make the thing yourself. References, concepts, mood boards and palette ideas are all fine. AI output only goes in the game once a person has reworked it so much that the result is really theirs. Fixing it up isn't enough.

**Counts as rework:**

- **Sprites:** redrawing it pixel by pixel in our style, with your own shapes, shading and animation frames
- **Sounds and music:** recording or composing your own version, with the AI clip only as a guide
- **Voice lines:** a person performing the line

**Only a touch-up, so not enough:**

- **Sprites:** scaling AI output down, recoloring it, removing the background, cleaning stray pixels or adding an outline
- **Sounds and music:** trimming, looping, adding reverb, or changing the volume, pitch or speed
- **Voice lines:** filters, radio effects, pitch changes or splicing takes together

Not sure which side you're on? **Take away the AI output. If what's left is still a finished piece, it's yours.** If a reviewer asks, show your layers, project file or raw recording.

## Ports and licenses

- You're responsible for the license and credit of everything you submit.
- **Rebuilding a feature with new code is fine.** Ideas and mechanics are free to use. Work from what the feature does in the game, and write your own code for it.
- **Copying code or assets you don't have the rights to isn't.** That includes giving the original to an AI and asking for a reworded version.
- Wolfgate as a whole is under the AGPL-3.0. Parts of it are under other licenses, often with nothing in the file to say so; [LEGAL.md](../../../LEGAL.md) and the [README](../../../README.md#license) list them. Don't submit generated code that you know reproduces code under an incompatible license.

## When a PR misses the mark

You'll hear what's missing and get a chance to fix it. Reviewers judge the work, not the tool. Maintainers may close PRs that keep arriving untested or unexplained, whether a person or a robot typed them.

## Other communities

Plenty of SS14 projects limit or ban AI contributions. That's their call. Follow their rules in their repos, and don't pick fights about it on our behalf.

Porting from us? We don't track which changes used AI, so assume any of them might have, and check your own project's rules first.
