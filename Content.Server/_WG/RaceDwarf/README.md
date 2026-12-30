# RaceDwarf

What a dwarf does with stone, metal and drink. Each part is a component on `BaseMobDwarf`, so any body can be given one.

- **More ore by hand** (`WGHandMiner`, `WGHandMinerSystem`): a vein broken by a blow of the tool in the dwarf's own hand
  gives 25% more ore.
- **Sound the rock** (`WGStoneEar`, `WGStoneEarSystem`): a verb on natural rock. After a 3 second knock, one line about the
  nearest vein past the dwarf's sight and within 14 tiles. The wait is 20 seconds, or 5 from the start of a knock that isn't
  finished, and the knock is heard 10 tiles away.
- **Stone ale** (`WGStoneAle`, `stone_ale.yml`): three keg recipes, one ore and one glass bottle each, 15 minutes. A dwarf's
  stomach gets a buff in the cup slot at a tea's strength for 3 minutes after the last sip, half a tea's time, and is drunk for
  exactly as long. Everyone else gets ethanol and a popup.
- **Maker's mark** (`WGMaker`, `WGMakersMark`, `WGMakersMarkSystem`): a verb with a lit welder on the dwarf's own metalwork, for 5
  minutes after it was made. It writes the maker's name and the date into the thing.
- **Forge work** (`WGSmith`, `WGForge`, `WGForgeWorkSystem`): a verb menu on the forge lists the `wgForgeGood` prototypes in
  `forge.yml`. Ten blows of a hammer in time with the glow, about 45 seconds.
- **Rocks for a forge** (`WGBaseBoulder`, `boulders.yml`): every boulder breaks into 2 to 5 `DesertStone`, and a forge takes three.
  A new boulder prototype takes `WGBaseBoulder` as its parent, which `DwarfBoulderRocksTest` checks. Asteroid boulders hold ore
  instead.
- **Heels In** (`WGHeelsIn`, `WGHeelsInSystem`, `WGHeelsInJobsSystem`): an action. The next job stops breaking on damage and the
  dwarf is rooted (`WGHeelsDugIn`) until it ends. 2 minutes between uses, 20 seconds without a job after giving up.

`WGDwarfOreSystem` says what natural rock is (it breaks to a pickaxe, a scanner reads it and it isn't on a ship with a deed)
and which ore a vein holds. The `wgOreRing` prototypes in `ore_rings.yml` list the ores that count. `WGDwarfReadySystem` is
the check every ability makes: awake, up, uncuffed and not stunned.

## The extra ore

The extra is worked out from the vein's own yield, in single lumps. What is left over is the chance of one more, so a vein of
two pays the same share on average as one of twenty. It hangs on the melee blow and the held tool, so shots, ship drills,
mining lasers, mechs, explosives, machines and NPCs give none. Neither does a vein within 15 tiles of an anomaly, since rock
anomalies grow new ones, or rock on a ship: a grid with a deed, or one that split off such a grid (`WGShipPiece`), since a
split leaves the deed behind. Asteroid boulders give none either. They come only out of `WGAsteroidSystem.Crack`, which a
ship's laser or guns set off, and no map or belt holds any of its own.

## What a knock gives away

The server looks for the vein when the knock is done, so a client has nothing to read before then. Only veins in natural rock
are looked at. An ore scanner the dwarf carries counts as sight, so the vein is always one the player can't see yet. The
direction is one of eight on the player's own screen and the distance one of three words.

## Who made what

The maker's body remembers what it made, at most 60 things and for 30 minutes, so nothing else is tagged. It learns from three
events: `ConstructedEvent` when a build or a craft begins, `WGBuildAdvancedEvent` when a step turns one stage into the next,
and `WGLatheProducedEvent` when a lathe prints, for whoever queued it. A stage counts only if the one before it was this
maker's. Metal means steel, rods, plasteel, plastitanium or a precious metal in the recipe.

A lathe joins a print to the last batch only if the same person queued both. A batch someone else has raised the total of is
`Shared`, and its prints can't be marked.

The mark is the character's real name, taken from their mind. It is refused while those around would read another one, so
striking it never unmasks anyone, and a body the DNA scrambler renamed can't sign. `WGMakersMark` keeps the name and the time in Unix seconds as data fields, which ship saves and deposit boxes store.

## The timing at the forge

The server picks each glow, 3.4 to 5.4 seconds after the last, and judges a blow by its own clock when the hammer is used on
the forge: on time within 0.35 seconds, and only the first blow for each glow. `WGForgePiece` sends the client the moment of
the next glow and nothing about the score, and `WGForgeGlowSystem` draws it. A client's clock already runs ahead by its delay,
so a blow struck at the brightest moment on screen arrives on time.

Each piece takes an even number of sheets, sells for less than they do and holds less metal, which `DwarfForgeWorkTest` checks
for every `wgForgeGood`. The tools are children of the printed ones with a lower price.

## Which jobs count

`WGHeelsInJobsSystem.IsJob` is a list of do-after kinds, so a new kind counts only once it is added there: construction steps that
bring a build closer to done, repairs, the ship repair tool, digging and sounding rock. It looks at the target, and at what a
construction, a machine board or a ship repair will turn into, and leaves out doors, guns and explosives. The first step of a
new structure isn't covered, because its do-after doesn't say what is being built. RCDs aren't either.

Only bodies waiting for a job, doing one or just out of one carry `WGHeelsInActive`, and only those are looked at each tick. Nothing here
makes a job faster.

A shove goes through the usual handlers, so the pull, the guard and the stamina are as for anyone. Only the throw of the held
item is refused, in the tick of the shove. A push from a shove or a hit is held for 0.2 seconds, and a throw is stopped only if
the melee or projectile throw-on-hit system announced it. Any other throw ends the job, and any other push slides the dwarf
until the job breaks by distance.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceDwarf/WGDwarfOreSystem.cs`](WGDwarfOreSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGDwarfReadySystem.cs`](WGDwarfReadySystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGForgeComponents.cs`](WGForgeComponents.cs)
- [`Content.Server/_WG/RaceDwarf/WGForgeWorkSystem.cs`](WGForgeWorkSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGHandMinerComponent.cs`](WGHandMinerComponent.cs)
- [`Content.Server/_WG/RaceDwarf/WGHandMinerSystem.cs`](WGHandMinerSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGHeelsInComponents.cs`](WGHeelsInComponents.cs)
- [`Content.Server/_WG/RaceDwarf/WGHeelsInJobsSystem.cs`](WGHeelsInJobsSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGHeelsInSystem.cs`](WGHeelsInSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGMakerComponents.cs`](WGMakerComponents.cs)
- [`Content.Server/_WG/RaceDwarf/WGMakersMarkSystem.cs`](WGMakersMarkSystem.cs)
- [`Content.Server/_WG/RaceDwarf/WGStoneAle.cs`](WGStoneAle.cs)
- [`Content.Server/_WG/RaceDwarf/WGStoneEarComponent.cs`](WGStoneEarComponent.cs)
- [`Content.Server/_WG/RaceDwarf/WGStoneEarSystem.cs`](WGStoneEarSystem.cs)

### Shared

- [`Content.Shared/_WG/RaceDwarf/WGForgeGoodPrototype.cs`](../../../Content.Shared/_WG/RaceDwarf/WGForgeGoodPrototype.cs)
- [`Content.Shared/_WG/RaceDwarf/WGForgePieceComponent.cs`](../../../Content.Shared/_WG/RaceDwarf/WGForgePieceComponent.cs)
- [`Content.Shared/_WG/RaceDwarf/WGHeelsDugIn.cs`](../../../Content.Shared/_WG/RaceDwarf/WGHeelsDugIn.cs)
- [`Content.Shared/_WG/RaceDwarf/WGHeelsInActionEvent.cs`](../../../Content.Shared/_WG/RaceDwarf/WGHeelsInActionEvent.cs)
- [`Content.Shared/_WG/RaceDwarf/WGKnockDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceDwarf/WGKnockDoAfterEvent.cs)
- [`Content.Shared/_WG/RaceDwarf/WGOreRingPrototype.cs`](../../../Content.Shared/_WG/RaceDwarf/WGOreRingPrototype.cs)
- [`Content.Shared/_WG/RaceDwarf/WGStrikeMarkDoAfterEvent.cs`](../../../Content.Shared/_WG/RaceDwarf/WGStrikeMarkDoAfterEvent.cs)

### Client

- [`Content.Client/_WG/RaceDwarf/WGForgeGlowSystem.cs`](../../../Content.Client/_WG/RaceDwarf/WGForgeGlowSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfBoulderRocksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfBoulderRocksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfForgeWorkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfForgeWorkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfHandMinerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfHandMinerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfHeelsInTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfHeelsInTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfMakersMarkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfMakersMarkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfStoneAleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfStoneAleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfStoneEarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfStoneEarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfTestFloor.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceDwarf/DwarfTestFloor.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceDwarf/actions.yml`](../../../Resources/Prototypes/_WG/RaceDwarf/actions.yml)
- [`Resources/Prototypes/_WG/RaceDwarf/boulders.yml`](../../../Resources/Prototypes/_WG/RaceDwarf/boulders.yml)
- [`Resources/Prototypes/_WG/RaceDwarf/forge.yml`](../../../Resources/Prototypes/_WG/RaceDwarf/forge.yml)
- [`Resources/Prototypes/_WG/RaceDwarf/ore_rings.yml`](../../../Resources/Prototypes/_WG/RaceDwarf/ore_rings.yml)
- [`Resources/Prototypes/_WG/RaceDwarf/stone_ale.yml`](../../../Resources/Prototypes/_WG/RaceDwarf/stone_ale.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceDwarf/forge.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/forge.ftl)
- [`Resources/Locale/en-US/_WG/RaceDwarf/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceDwarf/heels-in.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/heels-in.ftl)
- [`Resources/Locale/en-US/_WG/RaceDwarf/makers-mark.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/makers-mark.ftl)
- [`Resources/Locale/en-US/_WG/RaceDwarf/ore.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/ore.ftl)
- [`Resources/Locale/en-US/_WG/RaceDwarf/stone-ale.ftl`](../../../Resources/Locale/en-US/_WG/RaceDwarf/stone-ale.ftl)

## Non-modular edits

- [`Content.Server/Construction/ConstructionSystem.Graph.cs`](../../Construction/ConstructionSystem.Graph.cs): tells the builder what their step made
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/flora.yml): breaks into rocks for a forge
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/kiln.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Planet/kiln.yml): a dwarf can hammer small goods at it
- [`Resources/Prototypes/_RMC14/Entities/Structures/Flora/boulder.yml`](../../../Resources/Prototypes/_RMC14/Entities/Structures/Flora/boulder.yml): breaks into rocks for a forge
- [`Resources/Prototypes/Entities/Mobs/Species/dwarf.yml`](../../../Resources/Prototypes/Entities/Mobs/Species/dwarf.yml): what a dwarf does with stone, metal and drink
- [`Resources/Prototypes/Entities/Objects/Decoration/flora.yml`](../../../Resources/Prototypes/Entities/Objects/Decoration/flora.yml): breaks into rocks for a forge

<!-- WOLFGATE-GENERATED END -->
