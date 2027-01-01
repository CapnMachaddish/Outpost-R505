# Intimacy

The private interaction system for consenting adult characters: opt-in on both sides, with boundaries each player
sets, and either can stop at any time.

Adults who enable Adult content and Private interactions in Consent can right-click themselves or another
opted-in adult to interact. Both players get the panel directly. Allowed actions, positions, pace changes
and selected outcomes take effect without a partner prompt. Set incoming limits in Personal interactions
> Boundaries before pairing. Either player can stop, close the panel or block the other player for the round.
A solo session also lets the owner clear a pregnancy.

Closing the panel prevents the other player reopening it for two minutes. Wrap up ends the action, keeps the
pose and lets either player start another at once. Stop also releases poses and gives the player who stopped two
minutes to restart first. The other player sees the remaining wait. The interaction verb is disabled while you
are in a session and hidden on someone who is. A round block follows the accounts across
body changes and reconnects. Block for the round asks for a second press. The player who set a block can lift it on the Boundaries page, also from Personal interactions. End session leaves at once. Admin logs under `WGAnatomy` record paired starts, stops, blocks, unblocks and ends
with player names. They omit action, destination and character settings. Active actions return to the
catalogue after three minutes. Pausing stops that clock. A pause ends the action after ten minutes.
An idle panel has no time limit. It closes when either player leaves, moves out of reach or can no longer take part.

The server-wide `wg.intimacy_nsfw_enabled` switch defaults to true for existing anatomy servers. Set it to false
to disable all adult mechanics, including the existing anatomy and adult examine content. The existing
`wg.anatomy_enabled` must also be on. Private interactions require both switches. Climax requires private interactions.
Reproduction, physical fluids and knotting each require climax and work independently of each other.
Oviposition requires reproduction. The interaction switches default to off outside the development
preset. Local development servers load `Resources/ConfigPresets/Build/development.toml`, which
enables the features and leaves individual consent off until the player opts in. Explicit server
settings take precedence. Restart the server and reconnect after changing the preset.

In Game Options, open Wolfgate > Consent and turn on Adult content, then Private interactions.
Save before opening the character creator. On an eligible adult character the NSFW tab shows
physiology, fluid, knotting and pregnancy settings. Aphrodisiacs is a player consent choice.

For servers without the development preset, enable the desired features in the server configuration.

```toml
[wg]
intimacy_nsfw_enabled = true
anatomy_enabled = true
intimacy_enabled = true
intimacy_positions = true
intimacy_reactions = true
intimacy_species = true
intimacy_pairing = true
intimacy_continuity = true
intimacy_physiology = true
intimacy_equipment = true
intimacy_lust_vendor = true
intimacy_urination_enabled = true
intimacy_leaks = true
intimacy_aphrodisiacs_enabled = true
intimacy_climax_enabled = true
intimacy_automatic_climax_seconds = 10
intimacy_reproduction_enabled = true
intimacy_oviposition_enabled = true
intimacy_egg_delay_minutes = 5
intimacy_egg_max = 12
intimacy_egg_interval_seconds = 60
intimacy_fluids = true
intimacy_knotting_enabled = true
intimacy_knotting_seconds = 30
intimacy_pregnancy_stage_minutes = 15
intimacy_pregnancy_visuals = true
intimacy_pregnancy_effects = true
```

`IntimacySystem` validates the participants, range, action prototypes, clothing and session commands.
The panel sends only private snapshots and omits those events from replays. Existing anatomy state,
including arousal, still follows Genitals visibility and replay rules. Keep replays admin-only.
The NSFW tab groups anatomy, adult description, headshot and pregnancy settings. Fertility starts off and
no routes start selected. Both profiles must be fertile. The recipient needs a womb for every route,
a vagina for vaginal conception and an unblocked mouth for oral conception. These are game rules.
The recipient enables routes in character settings and keeps their percentage private. A manual pregnancy
attempt is a separate choice from an ordinary internal destination. The server rolls once per attempt.

The private window shows your own arousal, pleasure, stamina, recovery and the phase countdown. The scene panel
below holds the current action, its rhythm, the position menu and five suggested next actions, chosen on the
client from the pose, held equipment, favorites and mood. Pace and intensity apply as soon as you press them, and
also set the rhythm of the next action. One press on an action starts it.
Repeat, on by default and saved on this device as `wg.interaction_repeat`, decides whether it goes on until stopped or ends
after one beat (`FinishSingle`). While such an action runs (`IntimacyView.Single`) the list stays open, a thin bar fills on its
button, and only its start makes a sound. Either player can change it for the running action. Off, an action still goes on while
someone is at full pleasure, so the climax countdown can run, and pleasure only starts to fade 10 seconds after it ends.
Short gestures and laying eggs end by themselves whatever it says. Hover over it for its description,
gains and effort. More actions opens the full catalogue while the current action continues, and it stays open
when the partner changes the pace, the pose or a sharing choice. Search by action, target area or pose, and
combine words in any order. Enter starts the only match. Reset clears the search and both filters. The star
saves favorites on this device. Recent holds your last six actions this session. Personal holds
cleanup and cancellation controls. The position menu covers posture, partner poses, holds and draw order.
Boundaries saves incoming categories on this device. The client
shares the blocked category mask with the server, which checks discovery and execution.

Open Anatomy in the private panel to change your own reveal mode or visibility per organ. During an
action, open More actions to reach the same tab. Show Through Clothing makes that organ available
through covering layers. Always Hidden keeps it unavailable even when undressed. Gear locks, opt-ins
and boundaries still apply. The rear remains subject to clothing and undergarment coverage.

When an action supports either genital type, select the anatomy for each applicable participant in
the scene panel. Both participants see the selection during the action. Climax destination can be set at any
time during an intimate action and stays set for the session. Automatic is the default, and also applies when the
saved choice isn't possible. It offers
your own face or body, the floor at your feet, your partner's face or body, accessible partner
routes and open refillable items in hand or within 1.5 tiles. A green ring marks the selected container.
Deposits require Physical fluids and available production. The floor option shows the available amount
on tiles that can hold a puddle. Using it creates public, cleanable chemistry even in Discreet mode.
The recipient's Internal boundary applies to internal destinations and pregnancy attempts. Intimate covers
external deposits. A failed floor or container transfer leaves the action running.

Arousal reflects readiness. Intimate contact builds pleasure at half strength when arousal is zero,
rising linearly to full strength at 100% arousal. Affection and other non-intimate actions can raise
arousal alone. Pleasure belongs to the individual participant and only lasts for this session.
What is done to someone decides how far theirs goes (`PleasureLimit` on the action). Their sex, rear, tail maw or ovipositor
takes it to 100%, breasts to 70%, and pleasing someone with a hand or mouth nowhere, which only arouses. An action's `pleasure`
overrides it for the receiver, as spanking does with 70. Only someone it can take to 100% can climax during it.
It holds while paused, fades by two points per second while idle, and resets on release.
Release halves current arousal. Recovery blocks further gains during contact.

Under Personal, Show private screen effects controls a private pink tint that spreads from the
corners past 15% pleasure. Soft focus builds above 75%. Release restores focus and briefly boosts
colour saturation over 2.4 seconds. Reduced Motion disables the effect. The local preference
`wg.interaction_screen_effects` defaults to true. The effect leaves menus and chat clear.

During an eligible action, each player at 100% pleasure has 10 seconds before climax.
The private countdown names the destination and warns of a possible pregnancy roll. Climax now skips the wait.
Hold back spends 10 stamina to add five seconds, and each further use before that climax costs 5 more.
Pause, Stop, changing action or dropping below 100% clears the timer. Set `wg.intimacy_automatic_climax_seconds`
to change the grace period or use zero for manual control only.

A paired action continues after one player's climax, so the partner can go on. It ends if the two climax within
five seconds of each other, which both see as climaxing together, or if a knot forms. A solo action ends.

Without a preset destination, the penetrating participant uses the current permitted route, including in receiver-led
actions. The server rechecks consent, fertility, anatomy and route settings before rolling for pregnancy.
Direct external genital contact can target the partner's body if allowed. Other cases default to
the player's own body. Floor and container destinations are only used when chosen.

Participants see world effects and hear local sound variations. Nearby interaction effects also lets
adult viewers within four tiles and clear sight receive them. Vocal reactions lets a character sigh
occasionally. Discreet silences the session for both participants and suppresses world cues. Either
player can keep it on. Private panels and decisions stay between participants. Only spills, opt-in
leakage and container transfers create public chemistry.

With `wg.intimacy_positions`, use the position menu while idle to lie down, stand up, use a nearby
chair, couch or bed, unbuckle or climb a table. Only your own character moves. The panel
only offers a surface whose center is within one tile of you; normal drag-to-climb keeps its own longer reach.
The server checks reach again when you pick a move. Seats and beds retain their 1.5-tile search range. A posture change is visible to bystanders
and persists after closing the panel. When an action starts, free-standing partners turn toward each other.
Only participants see synchronized character and furniture motion. Either participant can disengage at any
time. Combat mode, incoming hits, incapacitation or separation ends the session even during attachment.

With `wg.intimacy_physiology`, the NSFW tab saves a preferred starting intensity and these settings.
The tooltip shows personal arousal gain and maximum pleasure gain per tick. The server carries fractional gains across ticks.
Decay pauses during actions and attachment. The shortest nonzero attachment
limit among the server and both characters applies. A zero character limit uses the server setting.

| Setting | Range | Default |
| --- | --- | --- |
| Sensitivity | 0–200% | 100% |
| Passive decay | 0–60 points/min | 0 |
| Recovery | 0–120 seconds | 15 |
| Production | 0–60 units/min | 20 |
| Reserve capacity | 0–100 units | 50 |
| Maximum knot duration | 0–300 seconds | 0 |

### Lust vendor

With `wg.intimacy_lust_vendor` enabled, right-click a powered Booze-O-Mat within reach and select Lust vendor.
Buy a boutique vendor flatpack there with equipment enabled, unpack it and power the standalone
machine to open the same catalogue by clicking it. Each Booze-O-Mat stocks one kit.
Hold a stack of credits. Each purchase uses the largest held stack. Prices and remaining quantities are
shown before confirmation. `LustVendorSystem` keeps independent stock per machine, outside the standard
vending, damage and emag paths. Equipment and Meridian accessories require Interaction equipment,
and drinks, tablets and cartridges require Aphrodisiacs. The shop closes when access is lost.

### Bladder simulation

Enable `wg.intimacy_urination_enabled` and the normal physical fluid prerequisites, including climax.
Opt into Physical fluids and Bladder simulation. `BladderSystem` counts voluntary sips up to 60 u.
Right-click a toilet or yourself for the floor option. The verb shows your current volume. No liquid
enters the world. A puddle is a client-side sprite (`BladderPuddle`), sent only to players with Bladder
simulation on who come near it, and it fades by itself after four minutes. The right-click menu doesn't list
it. Over space, water or a pool the floor option uses nothing and says that it needs a dry floor. Only eligible viewers with
the bladder and nearby preferences receive incidental streams and sounds.

Bladder accidents are separately opt-in. Staying full for 30 seconds after the warning leaves a
puddle and a wet spot on the wearer, which the same players see. A shower or wiping rinses it.
Stopping consent clears personal state. Turning off any server prerequisite also
removes WGUrine from existing solutions without removing other reagents.

### Beside the main action

A prehensile tail or a tail maw can do one of its own actions (`side: true`) while another goes on
(`IntimacySystem.Side.cs`). It can't use a part that the main action needs, works at half strength for half the stamina, and
never decides where a climax goes. Either player can end it with Tail off.

Someone who carries eggs can push them out, one every six seconds, alone or with a partner's help (`births`). A partner is
offered that only if they laid the eggs or the carrier shows their pregnancy. A producer gland set to milk or honey can be
drunk from (`nurses`), which empties the gland and fills the drinker's stomach. Actions with `webbed` need a partner stuck
in silk. Foot actions need bare feet, and the species in `Pawed` get paw actions instead.

### Dose action

The aphrodisiac gland also comes with an action, so it needs no interaction session (`DoseActionSystem`). It takes two
seconds next to the target, who is told and can step away, and uses up the same doses. Where the gland is decides whether it
bites, stings or rubs off, and what blocks it. Both need Private interactions, and the target Aphrodisiacs. It doesn't work on
anyone in combat mode or unconscious, and every refusal about the target reads the same.

### Hypnotic eyes

An organ from the character studio (`HypnosisSystem`). Its owner holds the gaze of someone within three tiles for four
seconds. It only works on adults who opted in to Private interactions and Hypnosis, and every refusal reads the same, so it
tells nobody what a player opted in to.

A trance has no time limit. It deepens after one and three minutes in sight: each depth is slower (50%, 30%, 15%), has its
own lines, examine text and arousal limit (20, 35, 50), and sinks further into the `WGTrance` shader, which stays clear
around the hypnotist (`TranceOverlay`, off with the interaction screen effects). `TranceBodySystem` keeps whoever is under
facing the hypnotist. Its popups are of the type `WGTrance`, violet and swaying, as are their chat lines (`TranceText`). The **Suggest** action
sends a written thought to everyone under those eyes, which only they and the hypnotist read. It makes them do nothing.
In a session the hypnotist's panel has orders for a partner under their gaze (`IntimacySystem.Orders.cs`): don't move, which
roots them for 30 seconds, and beg at any depth, don't come from the second depth, and come from the third or after a don't
come. All of them end when the entranced player snaps out.

Clicking the alert ends it at once and keeps the same eyes off them for two minutes. Using the gaze on them again lets them
go. Any damage, combat mode, sleep, dark eyewear, a round block, a withdrawn opt-in or a minute more than ten tiles away
or out of sight ends it too. Admin logs under `WGAnatomy` record each trance and suggestion.

### Aphrodisiac drinks

Enable `wg.intimacy_aphrodisiacs_enabled` alongside anatomy and private interactions. Shake the following
ingredients in a bartender's shaker. Each recipe makes four units. The recipes stop consuming
ingredients when the feature is disabled. Turning off a prerequisite removes servings and extracts.
Tablets are standard pills containing 4 units. Drinks, tablets and injections use the same reagent metabolism
at 0.01 units per second. Effects start at 1 unit, rise at 4 and 8, and end below 1 without a grace period.
At normal clearance a 4-unit dose lasts about five minutes and a full 10-unit glass about fifteen minutes.
Heat four units of a drink with one sugar to 345 K for two units of double-strength extract.
Use a cartridge in hand on a neuroware host or port. It adds 8 levels and follows WolfChem program decay
at 0.012 levels per second, about 9 minutes 43 seconds above threshold without tolerance. The WGPrivateDose
profile supplies the thresholds, program decay and private overlay strength.
Roseglow adds rose midtones and edges. Sunbright warms highlights and adds saturation.
Both fade as the dose changes. Disabling the feature clears the colour immediately. Reduced Motion keeps the static drink colour.
Show private screen effects disables both drink and pleasure visuals independently of normal intoxication.
Roseglow adds 4, 6 or 8 per pulse. Sunbright adds 50%, 75% or 100% within the same cap.

| Drink | Ingredients in parts | Light dose |
| --- | --- | --- |
| Roseglow | 2 berry juice, 1 cherry juice, 1 soda water | 4 arousal after five seconds, then every ten seconds |
| Sunbright | 2 pineapple juice, 1 apple juice, 1 soda water | Multiply pleasure sensitivity by 1.5, capped at 200% |

The Aphrodisiacs toggle in Consent is the only gate, and there is no prompt. With it on, a dose works however it
got there, including from another player. With it off, or on an ineligible character, the reagent does nothing.
Turning it off ends a dose at once. While dosed, the player sees a status icon for each drug and gets private
chat lines when it starts, every 20 to 35 seconds and when it ends. Both drugs can act together. A dose alone
never starts an action or triggers a climax. `InteractionDrinkSystem` owns the doses.

Players without the toggle see ordinary fizz, syrup, tablets and cartridges, in names, descriptions and the guidebook
(module [AdultContent](../AdultContent/README.md)). Text the server writes, such as a log or a popup, has the plain names for
everyone.

Roseglow skips pulses during recovery. Stopping leaves any gains already applied. Sunbright affects
only the drinker's pleasure gain from intimate contact and preserves zero sensitivity. It uses the normal
100% base if character physiology is off. Neither effect edits the saved profile. The server checks
the body, player, consent and adult gates throughout. The chat lines are excluded from replays.

### Organs from the character studio

The studio's Organs mode lists six more organs under Private interactions. They need an adult character, flesh or synthetic, the
server's anatomy and interaction switches, and Adult content and Private interactions turned on. They cost no points, and
a character may have three (`wg.intimacy_max_organs`). They stay saved while a switch is off.

| Organ | Goes in | What it adds | Who has to opt in |
| --- | --- | --- | --- |
| Aphrodisiac gland | Head, torso, tail | One 4-unit dose of Roseglow, Sunbright or Lull per action. Three doses, one more every two minutes. In the head it kisses or bites, in a tail it stings, in the torso it rubs off | The partner, to Aphrodisiacs |
| Prehensile tail | Tail, or a torso with a drawn tail | Tail actions | Private interactions |
| Tail maw | Tail, or a torso with a drawn tail | Actions with and to the maw, a line for examiners who may read about anatomy, and a fourth place to finish (`ConceptionRoute.Maw`). It swallows what goes in and never conceives | Private interactions |
| Long tongue | Head | Tongue actions | Private interactions |
| Pheromone gland | Head, torso | An action that raises arousal within two tiles for 30 seconds, by 3 every 5 seconds up to 50 | Whoever smells it, to Pheromones |
| Ovipositor | Torso, tail. In a torso, a setting puts it at the groin, which has to be bare, or at the tip of a drawn tail, which only a hardsuit covers | Ovipositor actions, laying a clutch in the partner in 20 seconds or with a climax | Both to Pregnancy attempts, the partner also to Eggs from partners |
| Hemophage tumor | Heart (MeridianTraits module) | Biting and drinking from the partner, or the partner offering a neck or wrist, with a free mouth. A sip every ten seconds for as long as it goes on. Both are warned by popup at 85% and 65% of the donor's blood, but nothing stops it | The one who didn't start it to Blood drinking |

`organs.yml` holds the organs and `organ_actions.yml` their actions. An action names its organ in `organ`, or in
`targetOrgan` when it is the partner's, and a further opt-in of the partner in `consent`. `IntimateOrganSystem` decides
what an organ reaches, and the server checks it all for as long as the action runs. A clutch from an ovipositor uses the
eggs of pregnancy but needs no womb, fertility or route. The lay actions put the
eggs in one by one, and stopping early leaves those already in (`LayEggs`, `ReproductionSystem.AddEggs`). While an ovipositor
is inside the partner, **Lay eggs in partner** is also a climax destination, which leaves the whole clutch at once. It is
never automatic, and the partner's panel says so while it is set. To a player with an ovipositor the panel shows lay actions
that aren't possible as locked. It names a reason of their own, but never what the partner opted in to.
Withdrawing consent ends a clutch.
`PheromoneSystem` tells nobody else of a scent, and a round block or a recent stop keeps it from the other player. Who can
smell it is up to [Scents](../Scents/README.md): a mask, a sealed suit, internals, a held breath, a cloak and thin air stop
it, and also stop Breathe in scent. An action's `scent` is left on the partner, stronger with each beat, unless the session
is discreet. Rub scent on partner leaves musk that way.

Lull is a venom only the aphrodisiac gland makes, and an aphrodisiac by every rule above: without the server switch and
the player's Aphrodisiacs toggle it does nothing, and turning the toggle off ends it at once. `LullSystem` takes someone
through four depths in a minute (`WGGlandLulledComponent.Depths`): slower, a blur, a mumble, then limp. Limp, they fall and
can't move, stand, use, throw, pick up or attack, but they stay conscious and in the scene (`HeldStill` in
`IntimacySystem`), so they can still stop it. One dose lasts a little over three minutes. Only the victim sees and hears it:
`LullOverlay` softens and darkens the edges of the screen, `WGDrugAudioSystem` muffles sound, and `LullPopup` draws text that sways and slurs
more with each depth.

The organs can be lost like any other, and have neutral names as items. No surgery transplants them.

### Interaction settings

The 172 actions in `actions.yml` and `organ_actions.yml` include 63 solo options. Each sets a base duration in 200 ms ticks,
a motion and sound family, and separate effort and gain for each role. The panel shows the viewer's
own values. Slow doubles the duration. Quick shortens it to about 80%, rounded to a server tick.
Gentle lowers positive gain by one and halves effort. Strong adds one and raises effort by 50%.
Deepthroat and Fuck mouth also deal Asphyxiation each beat to whoever's mouth is used, set by `airloss` in the
prototype and scaled by intensity like effort. The tooltip shows it. Choking stops at 50 Asphyxiation, recovers with
normal breathing and skips characters that don't breathe.
Exhaustion ends the action before either player spends stamina. Either partner can adjust the rhythm
directly. Changing the rhythm resets the next tick and preserves the original deadline.

Once a change settles, both get one private line naming who made it. "Partner May Change My Pace and Strength" in the
Boundaries section, on by default and saved on this device as `wg.interaction_partner_tune`, decides whether a partner
can tune an action this player started. Off, the server drops their change and their buttons are greyed
(`IntimacyView.TuneLocked`).

Each action has a flavor, such as Kiss, Hug or Impact, derived from its group and style or set in the prototype.
A flavor has one `wg-intimacy-manner-<flavor>-<pace>-<intensity>` line for each of the nine rhythms in
`descriptions.ftl`. It follows the action line in the panel, tooltip and chat. After a change of rhythm the new line
appears alone once the choice has settled for 1.5 seconds. Steady and Normal add no line to a new action.

The 13 Friendly actions, such as a hug, headpat or high five, never raise arousal and never trigger sighs. They
have their own boundary. Greetings and pokes set `duration` and end by themselves after a few seconds.

The server checks posture, exposed anatomy, visible ear, wing and tail markings and any required gear
at discovery, start and throughout the action. Receiver-led variants reverse the required roles.
A fixed internal action limits pregnancy attempts to that direction and route. Manually choosing an
internal destination without a pregnancy attempt never starts a pregnancy.

Enable Can knot on the penetrating character and Can be knotted on the recipient in the NSFW tab.
Both start off. Compatible actions allow skipping attachment before finishing. The server and both
character limits apply. An attempt can attach even if conception fails. While attached, either participant
can start or stop holding hands if both allow Affection. Release now, closing the panel, combat, separation,
consent withdrawal or disabling the feature ends the tether. The knot produces one coloured chat
line and one popup for each participant. Nearby chat follows the same sharing rules as other poses.

### Reactions, positions and aftercare

With `wg.intimacy_reactions`, set expressiveness, voice frequency, movement and reaction style in
the character creator's NSFW tab. Vocal reactions still requires separate consent. The panel shows
your own stage and reactions. Sharing your mood and occasional gestures with a partner is optional and starts off.
Discreet suppresses shared gestures and changes in partner motion based on your stage.
`IntimacySystem.Reactions` considers the action, effort, posture, liquid contact and recent messages.

With `wg.intimacy_species`, 33 actions check the features each participant has, including markings
such as horns, antennae and fins. With reactions enabled, characters can also opt into species
reaction text and sounds. The client moves each character as a single sprite on the shared server clock.
Standing characters can tilt up to one degree. Limbs, clothing and markings stay aligned with the body.
The movement setting adjusts the sway independently of pose placement. Motion has no effect on collision
or physical position.

With `wg.intimacy_pairing` and `wg.intimacy_positions`, the status area also offers persistent
partner poses. A standing character can hop onto a seated partner's lap when their fitted bulk is
no greater than the partner's and both allow affection. Wall slams and neck lifts require two standing
adults who both allow touch and enable Wall slams and neck lifts in Consent. The initiator must have
at least 25% more height or 50% more physical bulk, with neither measurement smaller. A wall slam
requires an anchored wall within one tile of the recipient. With affection allowed, the larger standing
character can cradle the smaller one, or the smaller one can hop onto the larger one's back. Two
resting characters can nestle together regardless of size.

`IntimacySystem.Holds` keeps the roles and wall independent of action changes and timing. Poses move
whole sprites for participants only. They cause no injury, stun, restraint or movement changes.
Climax keeps a valid stance and partner pose, including through a knot and its
timer. Either participant can use Release stance or Release pose independently. A new action with a
required position replaces the previous stance. Me in front and Partner in front set the draw order
for both participants, even while idle. Auto layering, Discreet and closing restore normal depth.
Release pose keeps the action going and gives the releasing player two minutes to start a new pose first.
Stop clears both. Changing size, standing up from a lap pose or losing the wall drops the pose.
Release blends back into the current action over 0.48 seconds. Discreet mode suppresses the motion and sound.

Action tooltips and private chat use the localized lines in `descriptions.ftl`.
Each action needs a `wg-intimacy-describe-<prototype ID>` entry. The client adds one coloured line
to the Emotes channel for a confirmed action, posture change, pose or release. Only participants
receive the session view. Their Private lines remain in local chat history, including in Discreet
mode, with no speech bubble or public chat broadcast.

Share nearby starts off each session. Both participants must check it (just the player for solo).
The chat prefix changes to Sharing nearby while enabled and observers see Nearby.
The panel and chat lines take the colour of their intensity button: pale cyan for Gentle, soft pink for
Normal and purple for Strong. Gentle is also smaller, and Strong is larger and bold. Chat respects each reader's text size setting.
Either can withdraw immediately. Discreet clears both choices. To read Nearby lines, enable
Nearby interaction messages under Wolfgate > Consent. Nearby interaction effects is independent.
The server checks adult eligibility, round blocks, clear sight to both participants and one tile
from either body for each new line. It sends a viewer-specific description without replay recording,
session details or any earlier messages. Disabling sharing stops future messages. Existing lines remain in local chat history.

Enable `wg.intimacy_pairing` with `wg.intimacy_positions` for ten paired positions. Choose one in the
position menu during an action and optionally hold each other.
The action leader takes the lead role even when the partner changes position. For lap positions
the other participant needs a seat. Spooning requires both participants to lie down. Leaning needs
a wall or an elevated surface. The server rechecks the requirements as the action runs.

With `wg.intimacy_continuity`, either participant can pause. Each must clear their own pause.
The NSFW tab also offers an automatic pause when an action crosses a personal pleasure threshold.
Zero disables it. Choose Aftercare for six rest and check-in actions. Recent shows the last 16 notices
and gestures in this window. Closing the window discards the history.

### Personal equipment

Enable `wg.intimacy_equipment` and opt into Interaction equipment in Consent. The Lust vendor is the only
source of the wand, feather brush, beads, collar, belt, key, paddle, flogger, bullet massager, probe and
roller, so enable `wg.intimacy_lust_vendor` too. Hold the
tool to reveal its actions. Partners must also opt in. Wear the collar in the neck slot for the bell
dance and chimes. The existing Meridian bell collar also works. A belt only restricts access once
its wearer chooses to lock it with a held key. The wearer can hand that exact key to a partner to
unlock the belt from Personal. Safety release works without a key. Losing the key entity or consent
releases the lock. Combat and unconsciousness end the session but preserve the lock.
`InteractionGearSystem` manages the equipment separately. The master and equipment switches remove the module's items when disabled.

### Physical fluids

Physical fluids in Consent enables deposits. Partner deposits require both players to opt in and
the recipient's corresponding boundary to allow the destination. The NSFW tab offers Cum and Clear secretion.
Production with testicles ranges from 5 to 9 units by size. A vaginal source without testicles
produces 3 units of clear secretion. With physiology enabled the reserve limits the actual transfer.
A stain lands on exposed skin or the outermost garment covering the chest or mouth. A clean layer
hides skin stains. Removing stained clothing leaves the mark on the item, including when dropped.
Wiping or washing cleans the exposed surfaces. Each mark dries in three minutes and holds no collectible
fluid. The client gives the Liquids renderer short-lived, viewer-only `WGStain` values for the face
and torso. Fresh marks can drip for six seconds. They follow motion and facing, coexist with ordinary
coatings and never enter public coating state. Discreet marks remain private to the original recipient. `IntimacyFluidSystem` retains up
to 50 units internally across all routes. The panel omits quantities and retained routes.
Release under Personal clears internal fluid and leaves a body stain.

The client renders external pours as up to three short bursts. Drops follow gravity relative to the
camera and stay with the grid as it moves. An internal deposit plays its finish sound and then drips
from the chosen site on the recipient. Observers get a generic finish cue. Later leaks use the most
recent route for the recipient and a neutral origin for others. The drips are cosmetic. The server
transfers the reagent once regardless of burst count.

With `wg.intimacy_leaks` and Gradual leakage enabled, one retained unit transfers to the floor
every 12 seconds. Failed spills conserve the stored solution. Discreet or nonconsenting deposits
keep the current mixture private. Viewers need Physical fluids to see residue. The chemical names
are neutral for other clients. Disabling fluids removes both reagents from managed solutions without
discarding unrelated chemicals. No exposure alone can cause pregnancy or egg laying.

The recipient can select Lay eggs instead of regular pregnancy in the NSFW tab. Choose the
pregnancy destination for climax. The same fertility, womb, consent and chance checks apply. A disabled oviposition switch blocks a saved
egg preference until the recipient changes it. The game never silently substitutes regular pregnancy.

Each player sets their eggs in the NSFW tab: a range the number is drawn from (3 by default), a size and a color. A clutch
from an ovipositor goes by the settings of whoever laid it. The first egg appears after five minutes and the others at
one-minute intervals. Admins can set the delay to 1–1440 minutes, the interval to 1–3600 seconds and the most eggs in a
clutch, `wg.intimacy_egg_max`, to 1–24 (12 by default).

Eggs take up room: six medium ones fill an average body, a small one counts half and a large one double, and the room grows
with the body's bulk. From 60%, 100% and 175% of it the carrier is told how full they are and moves at 90%, 80% and 65%
speed, easing as the eggs leave. `wg.intimacy_pregnancy_effects` turns that off.
Each clutch keeps its starting settings. The four stages span incubation and ease as eggs are laid.
`EggColor` picks the shell, each with a `WGInertEgg` prototype. An egg lands just
behind the body, or on another free side, because items draw under characters.
Eggs wait for the owner to be present and alive. Personal interactions shows the countdown and lets
the owner cancel the rest. The last egg clears the effects. Already laid eggs remain ordinary pickup
items with no food, hatch or parent data.

`ReproductionSystem` stores pregnancy on the body for this round. Withdrawing consent, losing the womb
or disabling reproduction clears it. Stages advance every 15 minutes by default and stop at four.
Stage duration accepts 1 to 1440 minutes. There is no automatic delivery.

| Stage | Hunger drain | Thirst drain | Speed | Stamina recovery |
| --- | --- | --- | --- | --- |
| 1 | +0% | +0% | 100% | 100% |
| 2 | +10% | +5% | 100% | 95% |
| 3 | +20% | +10% | 97% | 90% |
| 4 | +30% | +15% | 94% | 85% |

The existing Pregnant-1 through Pregnant-4 markings follow the current stage without changing saved markings.
Show pregnancy opts into sharing the overlay and health analyzer results with eligible adult anatomy viewers.
Pregnancy symptoms opts into occasional private nausea and movement notices. Both are off by default.
The server can disable stage visuals and physical effects independently. Effects also controls symptom notices.

The age check uses the character's age. Deploy only on a server with adult-only player access.

### Interaction audio

The client plays sounds locally after server consent and range checks. Discreet suppresses session cues.
The motion family and sound family are independent. Pace sets the beat interval and intensity changes
the mix. Actions play their contact or equipment sound immediately. Brushes, motors, bells, impacts,
wing beats, gel and mechanical contacts each have distinct cues. Consecutive beats from the same source
are limited to one every 0.3 seconds. Vocal layers require Vocal reactions and use an eligible speaker.
Only participants receive the specific internal finish sound.
The two bed damage clips are reserved for future furniture mechanics.

Audio comes from [Ratwood 2.0 at 44d7cdf360](https://github.com/Rotwood-Vale/Ratwood-2.0/tree/44d7cdf360e23d3144821be5f1c69f8d78f0aefc/sound/misc/mat).
Only sound assets were imported. The client and server implementation is Wolfgate code.
These files use normalized filenames. Some are byte copies and some mono mixes.
The [attributions](../../../Resources/Audio/_WG/Intimacy/attributions.yml) link the source commits and list conversions.

- [Ratwood PR 741](https://github.com/Rotwood-Vale/Ratwood-2.0/pull/741) by tmyqlfpir credits the
  [OpenNSFW Sound Pack](https://opennsfw.carrd.co/) (@OpenNSFWSP) for action and furniture audio.
  The 44 clips in b09f4a8430 and seven squeaks have custom terms. Ratwood does not identify individual
  contributors for those clips. Verify the artist credits and redistribution terms before publication.
- The kisses, licks, sucking, hands, wet strokes, grinding, breasts, skin, spanks, claps of skin, swallowing and fluids come from the
  OpenNSFW Sound Pack directly. `Tools/_WG/Intimacy/sounds.py` lists the folders, picks the takes and cuts them again from the
  pack's zip. All but the CC0 kisses are by [SquishSuccubus](https://x.com/SquishSuccubus), whose readme in the pack says they are
  "all free to use both for commercial or non-commercial proposes", and asks to be tagged. Other creators in the pack, such as
  LehornySFX3D, state no terms, so nothing of theirs is used.
- [Wood Break.wav](https://freesound.org/people/Deathscyp/sounds/443293/) by Deathscyp is CC0.
- The remaining files follow [Ratwood's CC BY-SA 3.0 default](https://github.com/Rotwood-Vale/Ratwood-2.0/blob/44d7cdf360e23d3144821be5f1c69f8d78f0aefc/README.md#license).
  Ratwood contributors include Bob, GuppyLaxx, Azarak, FreeStylaLT, ConstantineII and tmyqlfpir.
  Earlier audio processing includes emoats18 and WeNeedMorePhoron.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Intimacy/BladderSystem.cs`](BladderSystem.cs)
- [`Content.Server/_WG/Intimacy/DoseActionSystem.cs`](DoseActionSystem.cs)
- [`Content.Server/_WG/Intimacy/HealthAnalyzerSystem.Pregnancy.cs`](HealthAnalyzerSystem.Pregnancy.cs)
- [`Content.Server/_WG/Intimacy/HypnosisSystem.cs`](HypnosisSystem.cs)
- [`Content.Server/_WG/Intimacy/InteractionDrinkSystem.cs`](InteractionDrinkSystem.cs)
- [`Content.Server/_WG/Intimacy/InteractionGearSystem.cs`](InteractionGearSystem.cs)
- [`Content.Server/_WG/Intimacy/IntimacyFluidSystem.cs`](IntimacyFluidSystem.cs)
- [`Content.Server/_WG/Intimacy/IntimacyFluidSystem.Stains.cs`](IntimacyFluidSystem.Stains.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Access.cs`](IntimacySystem.Access.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Actions.cs`](IntimacySystem.Actions.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Choking.cs`](IntimacySystem.Choking.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Climax.cs`](IntimacySystem.Climax.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Commands.cs`](IntimacySystem.Commands.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Continuity.cs`](IntimacySystem.Continuity.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.cs`](IntimacySystem.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Holds.cs`](IntimacySystem.Holds.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Knot.cs`](IntimacySystem.Knot.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Orders.cs`](IntimacySystem.Orders.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Organs.cs`](IntimacySystem.Organs.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Positions.cs`](IntimacySystem.Positions.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Reactions.cs`](IntimacySystem.Reactions.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Session.cs`](IntimacySystem.Session.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Side.cs`](IntimacySystem.Side.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.Targets.cs`](IntimacySystem.Targets.cs)
- [`Content.Server/_WG/Intimacy/IntimacySystem.View.cs`](IntimacySystem.View.cs)
- [`Content.Server/_WG/Intimacy/IntimateOrganSystem.cs`](IntimateOrganSystem.cs)
- [`Content.Server/_WG/Intimacy/LullSystem.cs`](LullSystem.cs)
- [`Content.Server/_WG/Intimacy/LustVendorSystem.cs`](LustVendorSystem.cs)
- [`Content.Server/_WG/Intimacy/PheromoneSystem.cs`](PheromoneSystem.cs)
- [`Content.Server/_WG/Intimacy/ReproductionSystem.cs`](ReproductionSystem.cs)
- [`Content.Server/_WG/Intimacy/WGIntimateOrgansComponent.cs`](WGIntimateOrgansComponent.cs)

### Shared

- [`Content.Shared/_WG/Intimacy/Aphrodisiacs.cs`](../../../Content.Shared/_WG/Intimacy/Aphrodisiacs.cs)
- [`Content.Shared/_WG/Intimacy/Hypnosis.cs`](../../../Content.Shared/_WG/Intimacy/Hypnosis.cs)
- [`Content.Shared/_WG/Intimacy/InteractionPhysiology.cs`](../../../Content.Shared/_WG/Intimacy/InteractionPhysiology.cs)
- [`Content.Shared/_WG/Intimacy/InteractionReactions.cs`](../../../Content.Shared/_WG/Intimacy/InteractionReactions.cs)
- [`Content.Shared/_WG/Intimacy/IntimacyMessages.cs`](../../../Content.Shared/_WG/Intimacy/IntimacyMessages.cs)
- [`Content.Shared/_WG/Intimacy/IntimateOrgans.cs`](../../../Content.Shared/_WG/Intimacy/IntimateOrgans.cs)
- [`Content.Shared/_WG/Intimacy/Lull.cs`](../../../Content.Shared/_WG/Intimacy/Lull.cs)
- [`Content.Shared/_WG/Intimacy/LullText.cs`](../../../Content.Shared/_WG/Intimacy/LullText.cs)
- [`Content.Shared/_WG/Intimacy/LustVendor.cs`](../../../Content.Shared/_WG/Intimacy/LustVendor.cs)
- [`Content.Shared/_WG/Intimacy/PregnancyStageComponent.cs`](../../../Content.Shared/_WG/Intimacy/PregnancyStageComponent.cs)
- [`Content.Shared/_WG/Intimacy/TranceText.cs`](../../../Content.Shared/_WG/Intimacy/TranceText.cs)

### Client

- [`Content.Client/_WG/Intimacy/AphrodisiacSystem.cs`](../../../Content.Client/_WG/Intimacy/AphrodisiacSystem.cs)
- [`Content.Client/_WG/Intimacy/HumanoidProfileEditor.Nsfw.cs`](../../../Content.Client/_WG/Intimacy/HumanoidProfileEditor.Nsfw.cs)
- [`Content.Client/_WG/Intimacy/InteractionOverlay.cs`](../../../Content.Client/_WG/Intimacy/InteractionOverlay.cs)
- [`Content.Client/_WG/Intimacy/IntimacySystem.cs`](../../../Content.Client/_WG/Intimacy/IntimacySystem.cs)
- [`Content.Client/_WG/Intimacy/IntimacySystem.Motion.cs`](../../../Content.Client/_WG/Intimacy/IntimacySystem.Motion.cs)
- [`Content.Client/_WG/Intimacy/IntimacySystem.Puddles.cs`](../../../Content.Client/_WG/Intimacy/IntimacySystem.Puddles.cs)
- [`Content.Client/_WG/Intimacy/IntimacySystem.Stains.cs`](../../../Content.Client/_WG/Intimacy/IntimacySystem.Stains.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Anatomy.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Anatomy.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Browser.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Browser.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Controls.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Controls.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Extras.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Extras.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Scene.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Scene.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Session.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Session.cs)
- [`Content.Client/_WG/Intimacy/IntimacyWindow.Targets.cs`](../../../Content.Client/_WG/Intimacy/IntimacyWindow.Targets.cs)
- [`Content.Client/_WG/Intimacy/LullOverlay.cs`](../../../Content.Client/_WG/Intimacy/LullOverlay.cs)
- [`Content.Client/_WG/Intimacy/LullPopup.cs`](../../../Content.Client/_WG/Intimacy/LullPopup.cs)
- [`Content.Client/_WG/Intimacy/LustVendorSystem.cs`](../../../Content.Client/_WG/Intimacy/LustVendorSystem.cs)
- [`Content.Client/_WG/Intimacy/PleasureVision.cs`](../../../Content.Client/_WG/Intimacy/PleasureVision.cs)
- [`Content.Client/_WG/Intimacy/TranceOverlay.cs`](../../../Content.Client/_WG/Intimacy/TranceOverlay.cs)
- [`Content.Client/_WG/Intimacy/TrancePopup.cs`](../../../Content.Client/_WG/Intimacy/TrancePopup.cs)
- [`Content.Client/_WG/Intimacy/WolfgateGenitalEditor.Reactions.cs`](../../../Content.Client/_WG/Intimacy/WolfgateGenitalEditor.Reactions.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Intimacy/AphrodisiacTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/AphrodisiacTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/InteractionFeaturesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/InteractionFeaturesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyClimaxTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyClimaxTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyContactTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyContactTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyHoldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyHoldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyRideTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyRideTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacySceneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacySceneTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacySessionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacySessionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimacyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/IntimateOrganTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/IntimateOrganTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/PregnancyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/PregnancyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/PrivateServicesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/PrivateServicesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Intimacy/WGBladderFloorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Intimacy/WGBladderFloorTest.cs)

### Unit tests

- [`Content.Tests/_WG/Intimacy/InteractionPhysiologyTest.cs`](../../../Content.Tests/_WG/Intimacy/InteractionPhysiologyTest.cs)
- [`Content.Tests/_WG/Intimacy/InteractionSprayTest.cs`](../../../Content.Tests/_WG/Intimacy/InteractionSprayTest.cs)
- [`Content.Tests/_WG/Intimacy/PregnancySettingsTest.cs`](../../../Content.Tests/_WG/Intimacy/PregnancySettingsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Intimacy/actions.yml`](../../../Resources/Prototypes/_WG/Intimacy/actions.yml)
- [`Resources/Prototypes/_WG/Intimacy/aphrodisiacs.yml`](../../../Resources/Prototypes/_WG/Intimacy/aphrodisiacs.yml)
- [`Resources/Prototypes/_WG/Intimacy/consent.yml`](../../../Resources/Prototypes/_WG/Intimacy/consent.yml)
- [`Resources/Prototypes/_WG/Intimacy/eggs.yml`](../../../Resources/Prototypes/_WG/Intimacy/eggs.yml)
- [`Resources/Prototypes/_WG/Intimacy/equipment.yml`](../../../Resources/Prototypes/_WG/Intimacy/equipment.yml)
- [`Resources/Prototypes/_WG/Intimacy/fluids.yml`](../../../Resources/Prototypes/_WG/Intimacy/fluids.yml)
- [`Resources/Prototypes/_WG/Intimacy/organ_actions.yml`](../../../Resources/Prototypes/_WG/Intimacy/organ_actions.yml)
- [`Resources/Prototypes/_WG/Intimacy/organs.yml`](../../../Resources/Prototypes/_WG/Intimacy/organs.yml)
- [`Resources/Prototypes/_WG/Intimacy/shaders.yml`](../../../Resources/Prototypes/_WG/Intimacy/shaders.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Intimacy/descriptions.ftl`](../../../Resources/Locale/en-US/_WG/Intimacy/descriptions.ftl)
- [`Resources/Locale/en-US/_WG/Intimacy/intimacy.ftl`](../../../Resources/Locale/en-US/_WG/Intimacy/intimacy.ftl)
- [`Resources/Locale/en-US/_WG/Intimacy/organs.ftl`](../../../Resources/Locale/en-US/_WG/Intimacy/organs.ftl)

### Textures

- [`Resources/Textures/_WG/Intimacy/gland_actions.rsi/`](../../../Resources/Textures/_WG/Intimacy/gland_actions.rsi/)
- [`Resources/Textures/_WG/Intimacy/hypnosis.rsi/`](../../../Resources/Textures/_WG/Intimacy/hypnosis.rsi/)
- [`Resources/Textures/_WG/Intimacy/Shaders/lull.swsl`](../../../Resources/Textures/_WG/Intimacy/Shaders/lull.swsl)
- [`Resources/Textures/_WG/Intimacy/Shaders/trance.swsl`](../../../Resources/Textures/_WG/Intimacy/Shaders/trance.swsl)

### Audio

- [`Resources/Audio/_WG/Intimacy/attributions.yml`](../../../Resources/Audio/_WG/Intimacy/attributions.yml)
- [`Resources/Audio/_WG/Intimacy/bed_break.ogg`](../../../Resources/Audio/_WG/Intimacy/bed_break.ogg)
- [`Resources/Audio/_WG/Intimacy/bed_damage.ogg`](../../../Resources/Audio/_WG/Intimacy/bed_damage.ogg)
- [`Resources/Audio/_WG/Intimacy/bed_squeak1.ogg`](../../../Resources/Audio/_WG/Intimacy/bed_squeak1.ogg)
- [`Resources/Audio/_WG/Intimacy/bed_squeak2.ogg`](../../../Resources/Audio/_WG/Intimacy/bed_squeak2.ogg)
- [`Resources/Audio/_WG/Intimacy/bed_squeak3.ogg`](../../../Resources/Audio/_WG/Intimacy/bed_squeak3.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts1.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts1.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts2.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts2.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts3.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts3.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts4.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts4.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts5.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts5.ogg)
- [`Resources/Audio/_WG/Intimacy/breasts6.ogg`](../../../Resources/Audio/_WG/Intimacy/breasts6.ogg)
- [`Resources/Audio/_WG/Intimacy/drip1.ogg`](../../../Resources/Audio/_WG/Intimacy/drip1.ogg)
- [`Resources/Audio/_WG/Intimacy/drip2.ogg`](../../../Resources/Audio/_WG/Intimacy/drip2.ogg)
- [`Resources/Audio/_WG/Intimacy/drip3.ogg`](../../../Resources/Audio/_WG/Intimacy/drip3.ogg)
- [`Resources/Audio/_WG/Intimacy/drip4.ogg`](../../../Resources/Audio/_WG/Intimacy/drip4.ogg)
- [`Resources/Audio/_WG/Intimacy/drip5.ogg`](../../../Resources/Audio/_WG/Intimacy/drip5.ogg)
- [`Resources/Audio/_WG/Intimacy/drip6.ogg`](../../../Resources/Audio/_WG/Intimacy/drip6.ogg)
- [`Resources/Audio/_WG/Intimacy/end.ogg`](../../../Resources/Audio/_WG/Intimacy/end.ogg)
- [`Resources/Audio/_WG/Intimacy/fill1.ogg`](../../../Resources/Audio/_WG/Intimacy/fill1.ogg)
- [`Resources/Audio/_WG/Intimacy/fill2.ogg`](../../../Resources/Audio/_WG/Intimacy/fill2.ogg)
- [`Resources/Audio/_WG/Intimacy/fill3.ogg`](../../../Resources/Audio/_WG/Intimacy/fill3.ogg)
- [`Resources/Audio/_WG/Intimacy/fill4.ogg`](../../../Resources/Audio/_WG/Intimacy/fill4.ogg)
- [`Resources/Audio/_WG/Intimacy/fill5.ogg`](../../../Resources/Audio/_WG/Intimacy/fill5.ogg)
- [`Resources/Audio/_WG/Intimacy/finger1.ogg`](../../../Resources/Audio/_WG/Intimacy/finger1.ogg)
- [`Resources/Audio/_WG/Intimacy/finger2.ogg`](../../../Resources/Audio/_WG/Intimacy/finger2.ogg)
- [`Resources/Audio/_WG/Intimacy/finger3.ogg`](../../../Resources/Audio/_WG/Intimacy/finger3.ogg)
- [`Resources/Audio/_WG/Intimacy/finger4.ogg`](../../../Resources/Audio/_WG/Intimacy/finger4.ogg)
- [`Resources/Audio/_WG/Intimacy/finger5.ogg`](../../../Resources/Audio/_WG/Intimacy/finger5.ogg)
- [`Resources/Audio/_WG/Intimacy/finger6.ogg`](../../../Resources/Audio/_WG/Intimacy/finger6.ogg)
- [`Resources/Audio/_WG/Intimacy/girlmouth1.ogg`](../../../Resources/Audio/_WG/Intimacy/girlmouth1.ogg)
- [`Resources/Audio/_WG/Intimacy/girlmouth2.ogg`](../../../Resources/Audio/_WG/Intimacy/girlmouth2.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_firm1.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_firm1.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_firm2.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_firm2.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_firm3.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_firm3.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_firm4.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_firm4.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_firm5.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_firm5.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_gentle1.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_gentle1.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_gentle2.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_gentle2.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_gentle3.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_gentle3.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_rough1.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_rough1.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_rough2.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_rough2.ogg)
- [`Resources/Audio/_WG/Intimacy/grind_rough3.ogg`](../../../Resources/Audio/_WG/Intimacy/grind_rough3.ogg)
- [`Resources/Audio/_WG/Intimacy/guymouth1.ogg`](../../../Resources/Audio/_WG/Intimacy/guymouth1.ogg)
- [`Resources/Audio/_WG/Intimacy/guymouth2.ogg`](../../../Resources/Audio/_WG/Intimacy/guymouth2.ogg)
- [`Resources/Audio/_WG/Intimacy/guymouth3.ogg`](../../../Resources/Audio/_WG/Intimacy/guymouth3.ogg)
- [`Resources/Audio/_WG/Intimacy/guymouth4.ogg`](../../../Resources/Audio/_WG/Intimacy/guymouth4.ogg)
- [`Resources/Audio/_WG/Intimacy/guymouth5.ogg`](../../../Resources/Audio/_WG/Intimacy/guymouth5.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm1.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm1.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm2.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm2.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm3.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm3.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm4.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm4.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm5.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm5.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_firm6.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_firm6.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_gentle1.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_gentle1.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_gentle2.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_gentle2.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_gentle3.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_gentle3.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_gentle4.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_gentle4.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_gentle5.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_gentle5.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough1.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough1.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough2.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough2.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough3.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough3.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough4.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough4.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough5.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough5.ogg)
- [`Resources/Audio/_WG/Intimacy/hand_rough6.ogg`](../../../Resources/Audio/_WG/Intimacy/hand_rough6.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_brutal1.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_brutal1.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_brutal2.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_brutal2.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_brutal3.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_brutal3.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_firm1.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_firm1.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_firm2.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_firm2.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_firm3.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_firm3.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_gentle1.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_gentle1.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_gentle2.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_gentle2.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_gentle3.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_gentle3.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_knotfuck1.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_knotfuck1.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_knotfuck2.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_knotfuck2.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_knotfuck3.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_knotfuck3.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_knotfuck4.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_knotfuck4.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_rough1.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_rough1.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_rough2.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_rough2.ogg)
- [`Resources/Audio/_WG/Intimacy/inner_rough3.ogg`](../../../Resources/Audio/_WG/Intimacy/inner_rough3.ogg)
- [`Resources/Audio/_WG/Intimacy/insert1.ogg`](../../../Resources/Audio/_WG/Intimacy/insert1.ogg)
- [`Resources/Audio/_WG/Intimacy/insert2.ogg`](../../../Resources/Audio/_WG/Intimacy/insert2.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss1.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss1.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss2.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss2.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss3.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss3.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss4.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss4.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss5.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss5.ogg)
- [`Resources/Audio/_WG/Intimacy/kiss6.ogg`](../../../Resources/Audio/_WG/Intimacy/kiss6.ogg)
- [`Resources/Audio/_WG/Intimacy/lick1.ogg`](../../../Resources/Audio/_WG/Intimacy/lick1.ogg)
- [`Resources/Audio/_WG/Intimacy/lick2.ogg`](../../../Resources/Audio/_WG/Intimacy/lick2.ogg)
- [`Resources/Audio/_WG/Intimacy/lick3.ogg`](../../../Resources/Audio/_WG/Intimacy/lick3.ogg)
- [`Resources/Audio/_WG/Intimacy/lick4.ogg`](../../../Resources/Audio/_WG/Intimacy/lick4.ogg)
- [`Resources/Audio/_WG/Intimacy/lick5.ogg`](../../../Resources/Audio/_WG/Intimacy/lick5.ogg)
- [`Resources/Audio/_WG/Intimacy/lick6.ogg`](../../../Resources/Audio/_WG/Intimacy/lick6.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_brutal1.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_brutal1.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_brutal2.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_brutal2.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_firm1.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_firm1.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_firm2.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_firm2.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_firm3.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_firm3.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_gentle1.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_gentle1.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_gentle2.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_gentle2.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_gentle3.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_gentle3.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_rough1.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_rough1.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_rough2.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_rough2.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_rough3.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_rough3.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_wetness1.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_wetness1.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_wetness2.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_wetness2.ogg)
- [`Resources/Audio/_WG/Intimacy/outer_wetness3.ogg`](../../../Resources/Audio/_WG/Intimacy/outer_wetness3.ogg)
- [`Resources/Audio/_WG/Intimacy/plap1.ogg`](../../../Resources/Audio/_WG/Intimacy/plap1.ogg)
- [`Resources/Audio/_WG/Intimacy/plap2.ogg`](../../../Resources/Audio/_WG/Intimacy/plap2.ogg)
- [`Resources/Audio/_WG/Intimacy/plap3.ogg`](../../../Resources/Audio/_WG/Intimacy/plap3.ogg)
- [`Resources/Audio/_WG/Intimacy/plap4.ogg`](../../../Resources/Audio/_WG/Intimacy/plap4.ogg)
- [`Resources/Audio/_WG/Intimacy/plap5.ogg`](../../../Resources/Audio/_WG/Intimacy/plap5.ogg)
- [`Resources/Audio/_WG/Intimacy/plap6.ogg`](../../../Resources/Audio/_WG/Intimacy/plap6.ogg)
- [`Resources/Audio/_WG/Intimacy/plap7.ogg`](../../../Resources/Audio/_WG/Intimacy/plap7.ogg)
- [`Resources/Audio/_WG/Intimacy/plap8.ogg`](../../../Resources/Audio/_WG/Intimacy/plap8.ogg)
- [`Resources/Audio/_WG/Intimacy/pop.ogg`](../../../Resources/Audio/_WG/Intimacy/pop.ogg)
- [`Resources/Audio/_WG/Intimacy/saliva1.ogg`](../../../Resources/Audio/_WG/Intimacy/saliva1.ogg)
- [`Resources/Audio/_WG/Intimacy/saliva2.ogg`](../../../Resources/Audio/_WG/Intimacy/saliva2.ogg)
- [`Resources/Audio/_WG/Intimacy/saliva3.ogg`](../../../Resources/Audio/_WG/Intimacy/saliva3.ogg)
- [`Resources/Audio/_WG/Intimacy/segso.ogg`](../../../Resources/Audio/_WG/Intimacy/segso.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot1.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot1.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot2.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot2.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot3.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot3.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot4.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot4.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot5.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot5.ogg)
- [`Resources/Audio/_WG/Intimacy/shoot6.ogg`](../../../Resources/Audio/_WG/Intimacy/shoot6.ogg)
- [`Resources/Audio/_WG/Intimacy/skin1.ogg`](../../../Resources/Audio/_WG/Intimacy/skin1.ogg)
- [`Resources/Audio/_WG/Intimacy/skin2.ogg`](../../../Resources/Audio/_WG/Intimacy/skin2.ogg)
- [`Resources/Audio/_WG/Intimacy/skin3.ogg`](../../../Resources/Audio/_WG/Intimacy/skin3.ogg)
- [`Resources/Audio/_WG/Intimacy/skin4.ogg`](../../../Resources/Audio/_WG/Intimacy/skin4.ogg)
- [`Resources/Audio/_WG/Intimacy/skin5.ogg`](../../../Resources/Audio/_WG/Intimacy/skin5.ogg)
- [`Resources/Audio/_WG/Intimacy/skin6.ogg`](../../../Resources/Audio/_WG/Intimacy/skin6.ogg)
- [`Resources/Audio/_WG/Intimacy/slick1.ogg`](../../../Resources/Audio/_WG/Intimacy/slick1.ogg)
- [`Resources/Audio/_WG/Intimacy/slick2.ogg`](../../../Resources/Audio/_WG/Intimacy/slick2.ogg)
- [`Resources/Audio/_WG/Intimacy/slick3.ogg`](../../../Resources/Audio/_WG/Intimacy/slick3.ogg)
- [`Resources/Audio/_WG/Intimacy/slick4.ogg`](../../../Resources/Audio/_WG/Intimacy/slick4.ogg)
- [`Resources/Audio/_WG/Intimacy/slick5.ogg`](../../../Resources/Audio/_WG/Intimacy/slick5.ogg)
- [`Resources/Audio/_WG/Intimacy/slick6.ogg`](../../../Resources/Audio/_WG/Intimacy/slick6.ogg)
- [`Resources/Audio/_WG/Intimacy/spank1.ogg`](../../../Resources/Audio/_WG/Intimacy/spank1.ogg)
- [`Resources/Audio/_WG/Intimacy/spank2.ogg`](../../../Resources/Audio/_WG/Intimacy/spank2.ogg)
- [`Resources/Audio/_WG/Intimacy/spank3.ogg`](../../../Resources/Audio/_WG/Intimacy/spank3.ogg)
- [`Resources/Audio/_WG/Intimacy/spank4.ogg`](../../../Resources/Audio/_WG/Intimacy/spank4.ogg)
- [`Resources/Audio/_WG/Intimacy/spank5.ogg`](../../../Resources/Audio/_WG/Intimacy/spank5.ogg)
- [`Resources/Audio/_WG/Intimacy/spank6.ogg`](../../../Resources/Audio/_WG/Intimacy/spank6.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm1.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm1.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm2.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm2.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm3.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm3.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm4.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm4.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm5.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm5.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_firm6.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_firm6.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_gentle1.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_gentle1.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_gentle2.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_gentle2.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_gentle3.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_gentle3.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_gentle4.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_gentle4.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_gentle5.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_gentle5.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_rough1.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_rough1.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_rough2.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_rough2.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_rough3.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_rough3.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_rough4.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_rough4.ogg)
- [`Resources/Audio/_WG/Intimacy/suck_rough5.ogg`](../../../Resources/Audio/_WG/Intimacy/suck_rough5.ogg)
- [`Resources/Audio/_WG/Intimacy/swallow1.ogg`](../../../Resources/Audio/_WG/Intimacy/swallow1.ogg)
- [`Resources/Audio/_WG/Intimacy/swallow2.ogg`](../../../Resources/Audio/_WG/Intimacy/swallow2.ogg)
- [`Resources/Audio/_WG/Intimacy/swallow3.ogg`](../../../Resources/Audio/_WG/Intimacy/swallow3.ogg)
- [`Resources/Audio/_WG/Intimacy/swallow4.ogg`](../../../Resources/Audio/_WG/Intimacy/swallow4.ogg)
- [`Resources/Audio/_WG/Intimacy/swallow5.ogg`](../../../Resources/Audio/_WG/Intimacy/swallow5.ogg)
- [`Resources/Audio/_WG/Intimacy/table1.ogg`](../../../Resources/Audio/_WG/Intimacy/table1.ogg)
- [`Resources/Audio/_WG/Intimacy/table2.ogg`](../../../Resources/Audio/_WG/Intimacy/table2.ogg)
- [`Resources/Audio/_WG/Intimacy/table3.ogg`](../../../Resources/Audio/_WG/Intimacy/table3.ogg)
- [`Resources/Audio/_WG/Intimacy/table4.ogg`](../../../Resources/Audio/_WG/Intimacy/table4.ogg)
- [`Resources/Audio/_WG/Intimacy/thicc1.ogg`](../../../Resources/Audio/_WG/Intimacy/thicc1.ogg)
- [`Resources/Audio/_WG/Intimacy/thicc2.ogg`](../../../Resources/Audio/_WG/Intimacy/thicc2.ogg)
- [`Resources/Audio/_WG/Intimacy/thicc3.ogg`](../../../Resources/Audio/_WG/Intimacy/thicc3.ogg)
- [`Resources/Audio/_WG/Intimacy/thicc4.ogg`](../../../Resources/Audio/_WG/Intimacy/thicc4.ogg)
- [`Resources/Audio/_WG/Intimacy/wet1.ogg`](../../../Resources/Audio/_WG/Intimacy/wet1.ogg)
- [`Resources/Audio/_WG/Intimacy/wet2.ogg`](../../../Resources/Audio/_WG/Intimacy/wet2.ogg)
- [`Resources/Audio/_WG/Intimacy/wet3.ogg`](../../../Resources/Audio/_WG/Intimacy/wet3.ogg)
- [`Resources/Audio/_WG/Intimacy/wet4.ogg`](../../../Resources/Audio/_WG/Intimacy/wet4.ogg)
- [`Resources/Audio/_WG/Intimacy/wet5.ogg`](../../../Resources/Audio/_WG/Intimacy/wet5.ogg)

### Tools

- [`Tools/_WG/Intimacy/sounds.py`](../../../Tools/_WG/Intimacy/sounds.py)

## Non-modular edits

- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - select the stage this viewer can see
  - draw the pregnancy overlay once under clothing
  - keep the runtime overlay in sync when clothing changes chest visibility
  - avoid restoring a hidden or replaced marking on a partial redraw
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): independently coloured NSFW tab
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the NSFW tab includes anatomy and character preferences
  - reflect saved item tab changes
  - leave a disappearing page before updating the tab strip
  - update creator tabs on live server changes
  - release creator tab subscriptions
- [`Content.Client/Popups/PopupSystem.cs`](../../../Content.Client/Popups/PopupSystem.cs)
  - the words of a trance sway in violet
  - the words of a trance linger
- [`Content.Client/Popups/PopupUIController.cs`](../../../Content.Client/Popups/PopupUIController.cs)
  - reduced motion
  - the words of a trance sway in violet
- [`Content.IntegrationTests/Tests/Chemistry/TryAllReactionsTest.cs`](../../../Content.IntegrationTests/Tests/Chemistry/TryAllReactionsTest.cs): these recipes only mix while the server allows them
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): privately report authorized pregnancy scans
- [`Content.Server/Nutrition/EntitySystems/DrinkSystem.cs`](../../Nutrition/EntitySystems/DrinkSystem.cs): distinguish voluntary sips from forced drinking
- [`Content.Shared/Chemistry/Reagent/ReagentPrototype.cs`](../../../Content.Shared/Chemistry/Reagent/ReagentPrototype.cs): use a neutral chemical name outside opted-in clients
- [`Content.Shared/Damage/Systems/StaminaSystem.cs`](../../../Content.Shared/Damage/Systems/StaminaSystem.cs)
  - use the effective decay for both the meter and recovery ticks
  - stage-dependent natural recovery
- [`Content.Shared/Movement/Systems/SharedMoverController.cs`](../../../Content.Shared/Movement/Systems/SharedMoverController.cs): the entranced keep facing the hypnotist
- [`Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs`](../../../Content.Shared/Nutrition/EntitySystems/ThirstSystem.cs): pregnancy affects thirst and hunger at different rates
- [`Content.Shared/Popups/SharedPopupSystem.cs`](../../../Content.Shared/Popups/SharedPopupSystem.cs)
  - violet swaying words of a trance
  - drooping words of someone going limp
- [`Resources/ConfigPresets/Build/development.toml`](../../../Resources/ConfigPresets/Build/development.toml): expose opt-in interaction settings on development servers

<!-- WOLFGATE-GENERATED END -->
