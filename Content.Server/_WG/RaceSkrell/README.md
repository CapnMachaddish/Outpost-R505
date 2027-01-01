# RaceSkrell

What Skrell can do that other races can't. The abilities are components on `WGSkrellBody`, a parent of `RMCMobSkrell`. The field of
study comes from a trait.

## The long breath

The `HeldBreath` module with its own numbers: 90 seconds, used up twice as fast at a run, and 60 seconds of good air to fill empty
lungs, which have to be full to begin. `WGLongBreathSystem` adds the rest.

- Speech is refused meanwhile, and vocal emotes make no sound. A language that needs no voice still works.
- However it ends, the body moves at half speed for 5 seconds.
- Under water it takes the place of the breath a swimmer holds with stamina. What that breath has cost comes off when the long one
  begins, and letting go under water leaves no breath to hold.

In the same change `RMCMobSkrell` suffocates at the human rate, where it was double.

## Skrellian and the head-tails

`WGSkrellian` is on the mob itself, so every saved Skrell has it. Its translator is made and handed out where the others are.
The five gestures are emotes in the mob's `allowedEmotes`. Three have the Skrell's own sounds
(`_RMC14/Voice/Skrell/skrell_emote_sounds.yml`) and two are silent. All words and syllables were written for Wolfgate.

## A life of study

Five free traits under Quirks, for Skrell only, each closing the other four. The trait is saved with the character like any other
and adds `WGStudiedComponent` with one `WGStudyField`. `WGStudySystem` adds the Look Closely verb: 3 seconds, within 2 tiles.

- A `wgStudyNote` names a field, a text and the entities it is about. Everything that inherits from a listed entity has the note
  too, unless a closer one is listed. A history note can also name a lore book page, which opens on the client.
- Notes give names and history. Leave out numbers, who someone is, what a thing holds and anything a faction hides. Don't
  write one for something in disguise: `StudyTest` checks the digits, and the rest is up to the writer.
- A doctor looking at a body gets the wounds' names from `WolfmedVisualInspectionSystem.GetVisibleWounds`, which follows the health
  examine: nothing under the skin or under clothes.

## The tutor

`WGLanguageTutorComponent` in the `LanguageLessons` module, with the Skrell's limits in `body.yml`. See that module's README.

## The chronicle

A book that shows one saved character's pages. The pages are rows of `wolfgate_chronicle_entry` (migration `WolfgateChronicle`). The
existing per-character stores don't fit: a profile's persistent components can only be changed while their owner is online, travel to the
client and rewrite the whole character, and a photo album is one saved entity.

- `WGChronicleSystem` loads the pages when the character arrives and gives the book. `WGChronicle` holds them for the round, so the
  limit of one page a round goes with the character and not with the book. A unique index backs it up.
- Every read and write runs off the game thread. A page counts as written once it is stored. If that fails, the keeper is told and
  the text stays in the open window.
- Text passes `WGWrittenTextEvent` and `PaperWriteAttemptEvent`, as on paper, and goes to the admin log. The limits are in
  `WGChronicleRules`.
- If the database turns out to hold another page for the round, the book shows that one and the window keeps the typed text.
- A signature is a yes to `PlayerAsk` and holds the identity others saw. The account behind it is only in the admin log. Someone who
  signs twice is told so after their yes, and the keeper isn't: it could be a second face of the same player. The keeper asks one
  person at a time and waits 45 seconds unless they sign, so a yes that can't count looks like a no.
- The pages go as messages to those who have the book open. An interface state would go to everyone near it. Nothing sent says
  whose book it is.
- A body keeps the profile it arrived as (`WGChronicleKeeperComponent.ProfileId`), and a clone takes it along. Only that
  character of that player can write.
- A guest, or a character that was never saved, gets no book. A book that outlives its round is blank.
- Moderators use `chronicle <player>` to list the pages of all of a player's characters and `chronicleremove <page>` to delete one.

## The deep well and the price of a power

`RMCMobSkrell` holds 900 water where others hold 600 and loses it at 0.1 a second, half of what it was. Its first thirst warning comes
at 300, which is also the reserve below which no power works, so the alert tells a player both. Overheating, sweating and
shivering are a human's.

`WGSkrellMindSystem` is the one place that decides whether a power may be used and takes the water for it. The rules: enough water,
no cuffs, awake, not drugged or drunk, not down, and the wait is over. `GetCut` is the part of that which holds for anyone whose mind is
touched, whatever their race.

Every power asks `CannotTouch` (free hand, 1.5 tiles) before it looks at the other person, and someone dead or without a player is asked like
anyone else and doesn't answer. So a button tells nothing from across a room.

- What each power costs, how far it goes, how many people it takes and how long it rests is in `WGSkrellMind` in `body.yml`, under
  `powers`. Every body has its own copy, so a later change to one Skrell can write to `WGSkrellPowerNumbers`.
- A power held open pays with `PayToHold` and ends when that says false.
- The button of a power is given here too. `StartWait` sets the wait on the body and the button.

## The Quiet Circle

`WGSkrellCircleSystem` keeps the Skrell and up to three others, each with a `WGSkrellLinkedComponent`. One person is in one circle. The
words are typed in the collective mind channel `WGQuietCircle`, but `ChatSystem.QuietCircle.cs` takes them before that channel's own
code: it sends to every member on the server, and a circle goes to its own few players only.

- `GetListeners` picks who hears it: the player who agreed, in their own body, awake, and on the Skrell's grid within reach. A ghost, an
  AI or someone else in that body gets nothing.
- No speech event is raised, so recorders, parrots, radios and microphones have nothing to pick up. The admin log has the line, the
  speaker and the players it went to.
- It is taken out of `ChatSystem` before emote shorthands are, so "lol" stays a word and nobody laughs aloud. The typing indicator shows as
  it does for every other channel, private ones included.
- What stops speech stops this (`SpeakAttemptEvent`), such as a mute. A held long breath doesn't. Length and rate limits are the ones
  of in-character chat.
- Names are those others see, so a mask keeps working.
- Why someone can't join is checked after their yes, and only they are told.
- `OnLinkedShutdown` cleans up both ends however a link goes.

## Second Skin

`WGSkrellSecondSkinComponent` is the coat, with its own numbers, so it doesn't matter who made it. A new coat replaces an old one.

- Damage goes through `DamageModifyEvent`: blunt and slash lose a quarter until 60 has been taken off, unless a projectile did it, and
  shock grows by half. Pressure and explosions never ask, so they pass as they are.
- Flames: the coat takes one more `FirestackFade` each second.
- The grip: `SlipsAway` is false for anyone down, stunned, asleep or cuffed, so the wounded can be dragged and an arrest works with a
  baton or cuffs. A player's attempt fails with a line, and NPCs are told beforehand.
- A garment rubs it off if it protects from pressure or takes 10% or more off blunt, slash or piercing damage.
- `WGScentWashedEvent` is raised by soap and showers. `ForensicsSystem` lets soap start on a coated person without traces.
- The shine is the `Liquids` module's water finish, which has no effect of its own.

## Hold the Mind

`WolfmedLifeSystem.DrainRate` asks `WolfmedBrainHoldEvent` whether anything slows a brain that is running out of air, and the patient's
`WGSkrellHeldMindComponent` answers with a fifth. Nothing is written to the clock, so it goes on at its own speed when that component
goes, for whatever reason.

- The rate is a fifth of the drain without CPR, a cold brain or a stimulant. If those do better without the hold, they count. The hold is
  never multiplied with them.
- The slowest answer counts, so two powers that use the event don't add up either. `WolfmedLifeSystem` doesn't tick a body whose clocks are
  stopped, and then nobody is asked.
- `WGSkrellHoldingMindComponent` is the Skrell's side and keeps it to a walk. Each side's shutdown ends the other.
- A shove ends it at the attempt (`DisarmAttemptEvent`), whether or not the Skrell falls.
- The two hear each other through the quiet circle's channel without being in a circle. The patient can answer while out cold, but not
  through a mute.
- It works on anyone who lies down or sits, dying or not. A hand on the dead or on a machine begins the same way and ends after 3 seconds,
  without the rest. So a click doesn't tell who only plays dead.

## Last Thoughts

`WGSkrellLastThoughtsSystem` holds one list for the whole server: what was said aloud in the last minute, at most 400 lines, each with the
players near enough to hear it. It takes lines only while someone with `WGSkrellThoughtReaderComponent` is on the server, and they are only in memory.

- When someone goes down out cold, the last five lines they said or heard go on the body as `WGSkrellLastThoughtsComponent`. They die with
  those, or with the last minute if death comes at once, and what killed them is added. It is removed when they come round or 15 minutes
  after the death, and emptied once read. Someone who goes down while no Skrell is about leaves nothing.
- It listens to `EntitySpokeEvent` from living mouths, ahead of the headsets, which clear the channel of a line they send. Radio lines, devices, sign language and every out-of-character channel are left
  out. A whisper counts within the 2 tiles where it is clear. The deaf and the sleeping hear nothing but themselves.
- A voice is told as low, high, metallic or just a voice. A disguised one is just a voice. What was said is given as it was said, so a
  name that someone spoke is in it.
- What killed them is read from their wounds first, and from Wolfmed's cause if no wound was bad enough.
- Whether someone is dead shows only after the 15 seconds, so playing dead can't be seen through with a click.

## The Still Point

It works through two components of the `Lattice` module, which change nothing for a crew without a Skrell. `WGDriftSteadierComponent` makes
a crewmate's company count for more, up to the same limit of 30%. `WGDriftCalmedComponent` keeps a share of what a person feels off them for a
moment, and `WGSkrellStillPointSystem` renews it each second for everyone in reach.

- The share applies to what they feel and to the hallucinations that come from their own head. The ship's Drift, hull rot and animals taken
  read the ship. The Choir reads the person without the calm.
- The Skrell gains Drift only while somebody else near it has some.
- Two Skrell don't add up.

## Hear the Relic

`WGSkrellRelicSystem` adds both choices to an artifact's right-click menu, with the numbers of the parts that `CanUnlockNode` allows.

- A `wgRelicNature` prototype is one feeling and the effects that feel like it. Every effect stands in one of the six lists, and
  `HearRelicTest` fails for a new one that doesn't.
- Answering a lock calls `TriggerXenoArtifact` under the rules a trigger by hand goes by: the rest between attempts, protected grids, a
  suppressed artifact and sealed parts before it.
- The answered locks are noted on the artifact for that one attempt. If the part that opens needed one of them, it keeps
  `WGSkrellOpenedNodeComponent` and three quarters of its research.

## The Shared Dream

`WGSkrellDreamSystem` makes a map with one round island when a dream opens and deletes it when the Skrell wakes. What guests left is a list
on the Skrell, and grows again the next time.

- The player's mind only visits `WGSkrellDreamSelf`, a figure with the dreamer's looks and name, plain clothes, no hands and nothing that can
  be hurt or filled. The body keeps the mind the whole time.
- `WGSkrellDreamerComponent` is on the sleeping body. Its shutdown brings the player back, deletes the figure and the light, and closes the
  dream if it was the Skrell's. Every way out goes through it: waking, damage, a stun, cuffs, a drag, a container such as a cryopod, death,
  gibbing, being out of reach, a paused or stored body, a lost connection, ghosting and the end of the round.
- A body that is deleted is handled ahead of the mind system, which would otherwise leave the player in the figure.
- A player's own `/ghost` inside a dream wakes them and nothing more, and from their own body the usual rules apply. Anything else that
  makes a ghost of them, such as an admin's takeover, ends the dream first and goes on. `AGhostCommand` calls `EndFor` for the same reason.
- Nobody who is cuffed, dragged, carried, shut in or drugged asleep can open or join one. A body that is picked up, laid down elsewhere or
  wheeled off takes its player back, and so does a hand on it, drugged or not.
- The Lattice counts the sleeping body as aboard (`WGLatticeSystem.Dreamers.cs`): it feels Drift, its head clears as a sleeper's, and the
  Choir's offer or a shockwave wakes it. In the Coda no dream opens, and an open one ends within a second, so rot and mutation find the
  player in the body.
- The body isn't marked as a player who left, and it carries a light and an examine line.

## Centuries Deep

`WGSkrellDepthSystem.Gain` counts an insight the first time in a round, and each power calls it where the thing happens. Planets, the
Coda and patients who stand again are looked at every 5 seconds. An insight and a deepening each show a light and a line to everyone near,
without saying what it was.

- `deepens` in a power's numbers in `body.yml` says what can be bettered. `WGSkrellMindSystem.Deepen` writes it to this body's own numbers.
- A clone keeps insights and choices, and the choices are written to its new numbers.
- Time as a Skrell is the play time tracker `WGSkrellLife`, kept in the same table as the hours of the jobs.
- The window sends back the id of an offer, which the server looks up again.

To see something while others wait: the Still Point lays a ring on the floor, and an artifact lights up while a Skrell listens to it.

Tests: `CenturiesDeepTest`, `SharedDreamTest`, `HearRelicTest`, `StillPointTest`, `DeepWellTest`, `QuietCircleTest`, `SecondSkinTest`, `HoldMindTest`, `LastThoughtsTest`, `LongBreathTest`, `SkrellianTongueTest`, `StudyTest`, `TutorTest`, `ChronicleTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceSkrell/Chronicle/ServerDbBase.Chronicle.cs`](Chronicle/ServerDbBase.Chronicle.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/ServerDbManager.Chronicle.cs`](Chronicle/ServerDbManager.Chronicle.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/WGChronicleCommands.cs`](Chronicle/WGChronicleCommands.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/WGChronicleComponent.cs`](Chronicle/WGChronicleComponent.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/WGChronicleSystem.cs`](Chronicle/WGChronicleSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/WGChronicleSystem.Signing.cs`](Chronicle/WGChronicleSystem.Signing.cs)
- [`Content.Server/_WG/RaceSkrell/Chronicle/WGChronicleSystem.Writing.cs`](Chronicle/WGChronicleSystem.Writing.cs)
- [`Content.Server/_WG/RaceSkrell/Circle/ChatSystem.QuietCircle.cs`](Circle/ChatSystem.QuietCircle.cs)
- [`Content.Server/_WG/RaceSkrell/Circle/WGSkrellCircleComponents.cs`](Circle/WGSkrellCircleComponents.cs)
- [`Content.Server/_WG/RaceSkrell/Circle/WGSkrellCircleSystem.cs`](Circle/WGSkrellCircleSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Circle/WGSkrellStaggerSystem.cs`](Circle/WGSkrellStaggerSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Depth/WGSkrellDepthComponent.cs`](Depth/WGSkrellDepthComponent.cs)
- [`Content.Server/_WG/RaceSkrell/Depth/WGSkrellDepthEui.cs`](Depth/WGSkrellDepthEui.cs)
- [`Content.Server/_WG/RaceSkrell/Depth/WGSkrellDepthSystem.cs`](Depth/WGSkrellDepthSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Dream/WGSkrellDreamComponents.cs`](Dream/WGSkrellDreamComponents.cs)
- [`Content.Server/_WG/RaceSkrell/Dream/WGSkrellDreamSystem.cs`](Dream/WGSkrellDreamSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Dream/WGSkrellDreamSystem.Garden.cs`](Dream/WGSkrellDreamSystem.Garden.cs)
- [`Content.Server/_WG/RaceSkrell/HoldMind/WGSkrellHoldMindComponents.cs`](HoldMind/WGSkrellHoldMindComponents.cs)
- [`Content.Server/_WG/RaceSkrell/HoldMind/WGSkrellHoldMindSystem.cs`](HoldMind/WGSkrellHoldMindSystem.cs)
- [`Content.Server/_WG/RaceSkrell/LastThoughts/WGSkrellLastThoughtsComponents.cs`](LastThoughts/WGSkrellLastThoughtsComponents.cs)
- [`Content.Server/_WG/RaceSkrell/LastThoughts/WGSkrellLastThoughtsSystem.cs`](LastThoughts/WGSkrellLastThoughtsSystem.cs)
- [`Content.Server/_WG/RaceSkrell/LongBreath/ChatSystem.LongBreath.cs`](LongBreath/ChatSystem.LongBreath.cs)
- [`Content.Server/_WG/RaceSkrell/LongBreath/WGLongBreathComponent.cs`](LongBreath/WGLongBreathComponent.cs)
- [`Content.Server/_WG/RaceSkrell/LongBreath/WGLongBreathSystem.cs`](LongBreath/WGLongBreathSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Mind/WGSkrellMindComponent.cs`](Mind/WGSkrellMindComponent.cs)
- [`Content.Server/_WG/RaceSkrell/Mind/WGSkrellMindSystem.cs`](Mind/WGSkrellMindSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Relic/WGSkrellRelicComponents.cs`](Relic/WGSkrellRelicComponents.cs)
- [`Content.Server/_WG/RaceSkrell/Relic/WGSkrellRelicSystem.cs`](Relic/WGSkrellRelicSystem.cs)
- [`Content.Server/_WG/RaceSkrell/SecondSkin/WGCoatingSystem.SecondSkin.cs`](SecondSkin/WGCoatingSystem.SecondSkin.cs)
- [`Content.Server/_WG/RaceSkrell/SecondSkin/WGSkrellMucusComponent.cs`](SecondSkin/WGSkrellMucusComponent.cs)
- [`Content.Server/_WG/RaceSkrell/SecondSkin/WGSkrellSecondSkinSystem.cs`](SecondSkin/WGSkrellSecondSkinSystem.cs)
- [`Content.Server/_WG/RaceSkrell/StillPoint/WGSkrellStillPointComponent.cs`](StillPoint/WGSkrellStillPointComponent.cs)
- [`Content.Server/_WG/RaceSkrell/StillPoint/WGSkrellStillPointSystem.cs`](StillPoint/WGSkrellStillPointSystem.cs)
- [`Content.Server/_WG/RaceSkrell/Study/WGStudySystem.cs`](Study/WGStudySystem.cs)

### Shared

- [`Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleKeeperComponent.cs`](../../../Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleKeeperComponent.cs)
- [`Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleMessages.cs`](../../../Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleMessages.cs)
- [`Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleRules.cs`](../../../Content.Shared/_WG/RaceSkrell/Chronicle/WGChronicleRules.cs)
- [`Content.Shared/_WG/RaceSkrell/Circle/SharedWGSkrellStaggerSystem.cs`](../../../Content.Shared/_WG/RaceSkrell/Circle/SharedWGSkrellStaggerSystem.cs)
- [`Content.Shared/_WG/RaceSkrell/Circle/WGSkrellCircle.cs`](../../../Content.Shared/_WG/RaceSkrell/Circle/WGSkrellCircle.cs)
- [`Content.Shared/_WG/RaceSkrell/Depth/WGSkrellDepth.cs`](../../../Content.Shared/_WG/RaceSkrell/Depth/WGSkrellDepth.cs)
- [`Content.Shared/_WG/RaceSkrell/Dream/WGSkrellDreamEvents.cs`](../../../Content.Shared/_WG/RaceSkrell/Dream/WGSkrellDreamEvents.cs)
- [`Content.Shared/_WG/RaceSkrell/HoldMind/WGSkrellHoldMind.cs`](../../../Content.Shared/_WG/RaceSkrell/HoldMind/WGSkrellHoldMind.cs)
- [`Content.Shared/_WG/RaceSkrell/LastThoughts/WGSkrellLastThoughts.cs`](../../../Content.Shared/_WG/RaceSkrell/LastThoughts/WGSkrellLastThoughts.cs)
- [`Content.Shared/_WG/RaceSkrell/Relic/WGRelic.cs`](../../../Content.Shared/_WG/RaceSkrell/Relic/WGRelic.cs)
- [`Content.Shared/_WG/RaceSkrell/SecondSkin/SharedWGSkrellSecondSkinSystem.cs`](../../../Content.Shared/_WG/RaceSkrell/SecondSkin/SharedWGSkrellSecondSkinSystem.cs)
- [`Content.Shared/_WG/RaceSkrell/SecondSkin/WGSkrellSecondSkin.cs`](../../../Content.Shared/_WG/RaceSkrell/SecondSkin/WGSkrellSecondSkin.cs)
- [`Content.Shared/_WG/RaceSkrell/StillPoint/WGSkrellStillPoint.cs`](../../../Content.Shared/_WG/RaceSkrell/StillPoint/WGSkrellStillPoint.cs)
- [`Content.Shared/_WG/RaceSkrell/Study/WGStudy.cs`](../../../Content.Shared/_WG/RaceSkrell/Study/WGStudy.cs)
- [`Content.Shared/_WG/RaceSkrell/Study/WolfmedVisualInspectionSystem.Study.cs`](../../../Content.Shared/_WG/RaceSkrell/Study/WolfmedVisualInspectionSystem.Study.cs)

### Client

- [`Content.Client/_WG/RaceSkrell/Chronicle/WGChronicleBoundUserInterface.cs`](../../../Content.Client/_WG/RaceSkrell/Chronicle/WGChronicleBoundUserInterface.cs)
- [`Content.Client/_WG/RaceSkrell/Chronicle/WGChronicleWindow.cs`](../../../Content.Client/_WG/RaceSkrell/Chronicle/WGChronicleWindow.cs)
- [`Content.Client/_WG/RaceSkrell/Circle/WGSkrellStaggerSystem.cs`](../../../Content.Client/_WG/RaceSkrell/Circle/WGSkrellStaggerSystem.cs)
- [`Content.Client/_WG/RaceSkrell/Depth/WGSkrellDepthEui.cs`](../../../Content.Client/_WG/RaceSkrell/Depth/WGSkrellDepthEui.cs)
- [`Content.Client/_WG/RaceSkrell/SecondSkin/WGSkrellSecondSkinSystem.cs`](../../../Content.Client/_WG/RaceSkrell/SecondSkin/WGSkrellSecondSkinSystem.cs)
- [`Content.Client/_WG/RaceSkrell/Study/WGStudyLoreSystem.cs`](../../../Content.Client/_WG/RaceSkrell/Study/WGStudyLoreSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/CenturiesDeepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/CenturiesDeepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/ChronicleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/ChronicleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/DeepWellTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/DeepWellTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/HearRelicTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/HearRelicTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/HoldMindTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/HoldMindTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/LastThoughtsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/LastThoughtsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/LongBreathTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/LongBreathTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/QuietCircleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/QuietCircleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/SecondSkinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/SecondSkinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/SharedDreamTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/SharedDreamTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/SkrellianTongueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/SkrellianTongueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/SkrellTestKit.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/SkrellTestKit.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/StillPointTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/StillPointTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/StudyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/StudyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceSkrell/TutorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceSkrell/TutorTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceSkrell/body.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/body.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/centuries.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/centuries.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/chronicle.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/chronicle.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/circle.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/circle.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/dream.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/dream.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/gestures.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/gestures.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/hold_mind.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/hold_mind.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/last_thoughts.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/last_thoughts.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/long_breath.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/long_breath.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/relic.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/relic.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/second_skin.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/second_skin.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/skrellian.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/skrellian.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/still_point.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/still_point.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/history.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/history.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/life.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/life.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/machines.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/machines.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/medicine.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/medicine.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/stars.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/stars.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/Study/traits.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/Study/traits.yml)
- [`Resources/Prototypes/_WG/RaceSkrell/tutor.yml`](../../../Resources/Prototypes/_WG/RaceSkrell/tutor.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceSkrell/centuries.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/centuries.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/chronicle.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/chronicle.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/circle.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/circle.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/hold-mind.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/hold-mind.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/last-thoughts.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/last-thoughts.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/long-breath.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/long-breath.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/mind.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/mind.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/relic.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/relic.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/second-skin.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/second-skin.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/shared-dream.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/shared-dream.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/still-point.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/still-point.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/history.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/history.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/life.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/life.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/machines.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/machines.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/medicine.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/medicine.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/stars.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/stars.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/Study/study.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/Study/study.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/tongue.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/tongue.ftl)
- [`Resources/Locale/en-US/_WG/RaceSkrell/tutor.ftl`](../../../Resources/Locale/en-US/_WG/RaceSkrell/tutor.ftl)

## Non-modular edits

- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs): a mind joined or left in play opens or closes its chat channel
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - the pages of a Skrell's chronicle
  - a character's chronicle goes with the character, one page a round
  - the book a Skrell keeps from round to round
- [`Content.Server/Administration/Commands/AGhostCommand.cs`](../../Administration/Commands/AGhostCommand.cs): out of a shared dream first, as a mind visits one thing at a time
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - goes only to the few in a Skrell's circle, before "lol" becomes a laugh everyone sees
  - the check knows the language of the line, which was _actionBlocker.CanSpeak(source)
- [`Content.Server/Forensics/Systems/ForensicsSystem.cs`](../../Forensics/Systems/ForensicsSystem.cs): and a Skrell's mucus, which everyone can see
- [`Content.Shared/Xenoarchaeology/Artifact/SharedXenoArtifactSystem.Node.cs`](../../../Content.Shared/Xenoarchaeology/Artifact/SharedXenoArtifactSystem.Node.cs): a part a Skrell's mind helped to open teaches less
- [`Resources/Prototypes/_DV/Entities/Mobs/Species/skrell.yml`](../../../Resources/Prototypes/_DV/Entities/Mobs/Species/skrell.yml)
  - what only a Skrell can do
  - their own language
  - was 1.5; overheating hurts them no more than a human
  - were 250, 500 and 500; they sweat and shiver like a human
  - was 0.2, with a human's 600 and 450; half as much water again, lost at half the speed
  - was 2.0; an amphibian suffocates no faster than a human
  - the last five are their head-tail gestures
- [`Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml`](../../../Resources/Prototypes/_EinsteinEngines/Recipes/Lathes/Packs/language.yml): the Skrell's own language
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Science/TechDisks/tech_disks_language.yml): the Skrell's own language
- [`Resources/Prototypes/_RMC14/Voice/Skrell/skrell_emote_sounds.yml`](../../../Resources/Prototypes/_RMC14/Voice/Skrell/skrell_emote_sounds.yml): head-tail gestures with a voice to them

<!-- WOLFGATE-GENERATED END -->
