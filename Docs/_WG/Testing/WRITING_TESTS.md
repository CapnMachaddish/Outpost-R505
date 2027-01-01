# Writing tests

How to write a test that passes every time it should and fails only when the code is wrong. The rules under
[Tests that fail by chance](#tests-that-fail-by-chance) each come from tests that did; the pull requests that fixed
them are named.

## Which kind

- **`Content.Tests/_WG/<Module>`** for logic that needs no server: maths, parsers, layout, rules. A fixture runs in
  milliseconds and the whole project in 15 seconds. Use a seeded `Random` and plain NUnit. When it needs prototypes,
  load them from a string in `[OneTimeSetUp]`, as `Content.Tests/_WG/Roles/CustomJobTitleRulesTest.cs` does.
- **`Content.IntegrationTests/Tests/_WG/<Module>`** for anything that needs entities, systems or a client. These
  borrow a server and client pair from a pool.

Move logic into a class a unit test can reach when that is cheap. An integration test costs a shard's time and
memory on every pull request.

## The pooled pair

A pair takes about 45 seconds to start and holds 2 to 3 GB, so tests share them. A test borrows one, uses it and
hands it back clean:

```csharp
[TestFixture]
public sealed class RiderTest
{
    [Test]
    public async Task ARiderCanBeBuckled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;

        EntityUid rider = default;
        await pair.Server.WaitAssertion(() =>
        {
            rider = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(em.HasComponent<BuckleComponent>(rider), "A human can be buckled.");
        });

        // Deletions are queued, so look a tick later.
        await pair.RunTicksSync(1);
        await pair.Server.WaitAssertion(() => Assert.That(em.EntityExists(rider), "The rider is still there."));

        await pair.CleanReturnAsync();
    }
}
```

`Content.IntegrationTests/Tests/_WG/Vehicles/FoldedVehicleBuckleTest.cs` is a complete test of this shape and a
good model: one map, a message on every assertion, one tick with a comment that says why.

| `PoolSettings` | Use it when | Cost |
|---|---|---|
| none | The test only needs a server and a map | The cheapest: the next test takes the pair as it is |
| `Connected = true` | The client has to see or do something | The client joins |
| `Dirty = true` | The test leaves something behind that it can't undo | A round restart before the next test |
| `InLobby = true` | The test starts in the lobby; end there or set `Dirty` | A pair of its own kind |
| `DummyTicker = false` | The test needs a real round | A round start |
| `ServerSeed = 1977` | The test depends on random rolls it can't pin | None |
| `Fresh = true` | Nothing may be left from any earlier test | A new pair, 45 seconds |
| `Destructive = true` | Never. The pair is thrown away, and each one costs CI about 1.9 GB for the rest of the run | |

What the next test inherits from a pair that wasn't `Dirty`: every entity outside the test map, the game preset,
prototypes changed in place, static fields and the client's caches. Returning the pair puts back every cvar the
test changed, resets the first character slot's preferences and closes the client's windows. `CleanReturnAsync`
deletes the last map `CreateTestMap` made, and no other.

A base class sets most of this up. `GameTest` borrows and returns the pair in `SetUp` and `TearDown`.
`InteractionTest` adds a player, a target and a map. `WolfmedGameTest` gives a map with air. Use the module's own
base or kit (`PlanetFixture`, `NumobTestKit`, `VehicleRigs`, ...) before writing a new one.

Prototypes a test needs go in a `[TestPrototypes]` string in the fixture, with ids that carry the fixture's name.

## Errors fail the test

- An error in the server log, or a warning in the client log, fails the test when the pair is returned.
- A test that ends without `CleanReturnAsync` kills its pair and logs "Test was dirty-disposed". CI counts that
  warning as a failure.

## Tests that fail by chance

Half of these fixes found a bug in game code, not in the test. Treat a test that fails now and then as a report,
and look for the cause before changing the test.

### Wait for the condition, not for a number of ticks

A system that works on a period, a phase or a cooldown is not done after 60 ticks on every run. A body's first core
reading comes up to two seconds after spawn; an encounter poll is five seconds; a missile lives sixteen
(#1388, #243, #986).

```csharp
// Not: await pair.RunTicksSync(60); Assert.That(GunsMeasured(ship));
for (var tick = 0; tick < 900 && !GunsMeasured(ship); tick++)
    await pair.RunTicksSync(1);
Assert.That(GunsMeasured(ship), $"The ship never measured its guns: {Describe(ship)}");
```

`PoolManager.WaitUntil(instance, condition, maxTicks)` waits the same way for one side of the pair and fails with
a fixed message of its own. Use it where that message is enough and no client is connected: it ticks only the side
it is given.

- Give the wait a cap, and an assertion after it whose message prints the state, so a failure says what it saw.
- Sample every tick when a moment can be missed between samples (#1430).
- Measure the direct effect of what the test did, not an end state other cycles also move (#1423).
- When a bound has to be widened, write the arithmetic in a comment.

### Own the scene

Everything on a map keeps running. An idle NPC wanders; a patrol opens the door under test; a sweep once a minute
removes what the test added by hand; a site places itself every ten seconds (#1343, #1233, #1437, #972).

```csharp
await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.NPCEnabled, false));
await Playtest(pair, map);
```

- Switch off what the test isn't about, by cvar. The pair puts the cvar back when it is returned.
- Give an NPC its target at spawn, or take its AI away, when the test is about one thing it does.
- Set a scene up through the helper the game uses, so every system sees it the same way.
- A system with no off switch gets one: a cvar in the module, as `wg.coda_sites.auto_place`.

### Pin random rolls

A 5% roll each second, a 25% bleed, a random body part, a spawner that picks one of four (#1193, #965, #1093, #805).

- Set the outcome: the component's list, the body part hit, a budget that buys one known mob. Then assert the pin
  still holds.
- Or size the input so the worst roll still passes.
- `ServerSeed` fixes the server's random numbers for a whole test when neither works.
- Never assert on a roll and call it rare. One failure in 450 runs is more than one a week here.

### Give living things air

`pair.CreateTestMap()` is hard vacuum at 2.7 K with no gravity. A mob on it suffocates, freezes and takes pressure
damage on a timer whose phase depends on how long the pair has run, so the test fails when another test is added
somewhere else (#986, #1405, #1460).

```csharp
var map = await WolfmedGameTest.CreateTestMap(pair);
```

- Use the map with air for any test with a living mob that isn't about vacuum.
- A stand-in that only has to exist gets godmode, or is made static.

### Assert on what the test made

A count of every chat line on a channel, every sound played or every entity of a kind in the world includes what
other systems and earlier tests made (#972, #1123, #865).

- Filter by the test's own entity, map or a text nothing else writes.
- Count events delivered to a probe, not what happens to be playing.

### Leave the pair as you found it

- Restore the game preset and any prototype changed in place in `finally`, a null preset included: a preset left on
  the pair gave the next lobby test an extra rule (#1043). Cvars need no restoring.
- Set `Dirty = true` when it can't be restored.
- Start from a known state. Don't assume the pair is new: an earlier test's alerts, or a track the client has
  already decoded, are still there (#1388, #1460).
- Static fields are shared by every client in the test process. A fixture that touches them is
  `[NonParallelizable]` (#871).

### Keep the client in step

A loop that ticks only the server leaves a connected client behind. Past the 20 ticks PVS keeps, the client gets
full states and logs an error, which fails the test (#1043).

```csharp
await pair.RunTicksSync(1);   // not server.WaitRunTicks(1) on a connected pair
```

### No wall clock

- No `Thread.Sleep`, and no `Task.Delay` to wait for the game: run ticks.
- No assertion on a `Stopwatch`. A runner under load, or one GC pause, fails it (#776).
- Game time moves with ticks. Code that reads real time needs a way for the test to drive it.
- Tests run beside each other and in any order. Nothing may depend on the test before it.

## When a test fails by chance

1. Find out whether it is one. `python Tools/_WG/DevCycle/ci_failures.py --flakes` lists the failed tests of recent
   runs by the number of branches they failed on. A test that fails on branches that don't touch it, or on `main`,
   and passes on a rerun of the same commit, fails by chance.
2. Check the failure's numbers against the game's constants. 17.22 damage a hit was the vault turret's bullet
   (#865).
3. Repeat it: `[Repeat(10)]` on the test for the length of the investigation, run with
   `Tools/_WG/Testing/test.ps1 -Test <Fixture>`. Take the attribute out again.
4. When the cause doesn't show, make the failure say more and wait for the next one: a state line in the assertion
   message, a warning that names the entity.
5. Fix the cause. When it is in game code, add a small test that fails every time without the fix. A green rerun
   proves little for a test that fails one run in fifty.

`[Retry]` is not used here: it hides the report.

## Before the pull request

- The test fails without the change and passes with it.
- Every assertion has a message that says what was expected.
- No fixed wait stands in for a condition, and nothing else acts on the scene.
- Living mobs have air, random rolls are pinned, counts are of the test's own things.
- Presets and prototypes changed in place are put back in `finally`.
- `Tools/_WG/Testing/test.ps1 -Changed` passes.
