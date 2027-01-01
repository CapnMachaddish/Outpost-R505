# B4: Liftoff stuck on "needs more kW"

**Module:** Planets (flight, `Content.Server/_WG/Planets/Flight`). **Depends on:** none. Ships alone. Read `README.md`
in this folder first.

## Report #1843 (Minor): "Ship needs 2kw more": can't lift off from Aerumna

On Aerumna (3.0 g), after turning engines off and on and moving an engine, liftoff stayed stuck on "Ship needs 2kw
more". Disconnecting devices didn't help.

## Where to look

- The power check and its message: `wg-flight-check-power-short` and `wg-flight-fix-power`
  (`Resources/Locale/en-US/_WG/Planets/flight.ftl:24-41`); find where they're built.
- Liftoff and lift advice: `CEZLevelsSystem.WGLiftoff.cs`, `CEZLevelsSystem.WGLiftAdvice.cs`, and the gravity cache
  `CEZLevelsSystem.WGGravityCache.cs`, in `Content.Server/_WG/Planets/Flight`.
- Thruster power: `ThrusterSystem.WGPowerPulses.cs`, `ThrusterSystem.WGAtmosphere.cs`, `WGThrusterIndexSystem.cs`.
- The ship's lift load: `WGGridLiftLoadEvent.cs`.

## Investigate first

Reproduce it in a test on a world with Aerumna's gravity: land a ship that can just lift, toggle a thruster off and on,
unanchor and re-anchor it elsewhere, and check whether the power the check counts matches the power actually on the
grid. Find the stale value (a cached thruster index, a cached power demand or supply, a thruster left counted twice
or not at all after re-anchoring) and state it in the PR.

## Fix

Recompute or invalidate the stale value on the events that change it: thruster anchor and unanchor, toggle, power
change. Don't add a periodic full recount if an event-driven fix works.

## Tests

Integration test: after toggling and moving a thruster, the liftoff power check reports the same numbers as a fresh
check on an identical ship.
