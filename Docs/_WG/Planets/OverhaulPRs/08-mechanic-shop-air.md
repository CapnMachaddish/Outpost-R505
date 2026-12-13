# 08: Mechanic shop air

**Module:** PlanetPois (map). **Depends on:** none. Read `README.md` in this folder first. Use the `ss14-mapping` skill
for the map edit.

## Report #1974 (Minor): "Mechanic NPC suffocating in own shop"

On Verda (Asclepiu), the Mechanic NPC suffocates from CO2 buildup after about 2.5 hours in their closed shop.

## Where to look

- The map is `Resources/Maps/_WG/PlanetPois/mechanic_shop.yml`. The POI is listed in
  `Resources/Prototypes/_WG/PlanetPois/tables.yml` and the trader in `Resources/Prototypes/_WG/PlanetPois/traders.yml`.
- Verda's outdoor air is breathable. Find out how a planet's atmosphere reaches an enclosed POI room: whether
  sealed rooms on a planet ground keep their own gas mix, and how other enclosed planet POIs with resident NPCs (other
  traders, city buildings) stay breathable.

## Investigate first

Confirm the cause in a test or a headless run: the room is sealed, and the NPC's breathing builds CO2 with nothing
removing it. Check whether other enclosed trader POIs have the same problem. If they do, list them in the PR, and fix
them all only if one shared cause and fix covers them.

## Fix

The smallest change that keeps the room breathable for a whole round, matching what working POIs do. For example: a
powered scrubber and vent on the POI's own power, a passive vent to the outside, or an opening. Don't make the NPC
stop breathing.

Patch the map text as minimally as you can. A mapkit re-save rewrites quotes and chunk order across the whole file.
Render the room before and after.

## Tests

Run the POI's room through enough simulated time (an integration test, or a headless server with time sped up) to
show CO2 stays at a safe level. State the result in the PR.
