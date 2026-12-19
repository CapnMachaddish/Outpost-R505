using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Fire;

/// <summary>The fire update looks only at what is burning, wet or resisting, and treats it as the full sweep does.</summary>
[TestFixture]
[TestOf(typeof(FlammableSystem))]
public sealed class WGFlammableActiveTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGFlammableActiveDummy
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Appearance
  - type: Flammable
    fireSpread: false

- type: entity
  id: WGFlammableActiveLit
  components:
  - type: Physics
    bodyType: Dynamic
  - type: Appearance
  - type: Flammable
    fireSpread: false
    onFire: true
    fireStacks: 5
";

    /// <summary>Something that lay unlit a while burns one update a second, with none of the updates it missed.</summary>
    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public async Task BurnsAtItsUsualPace(bool track)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var system = server.System<FlammableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        FlammableComponent comp = default!;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGFlammableCVars.TrackActive, track);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            uid = entMan.SpawnAttachedTo("WGFlammableActiveDummy", map.GridCoords);
            comp = entMan.GetComponent<FlammableComponent>(uid);
        });
        await pair.RunTicksSync(150);

        await server.WaitPost(() => system.AdjustFireStacks(uid, 5f, comp, ignite: true));
        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            Assert.That(comp.OnFire, "The fire went out by itself.");
            // Four seconds: three to five updates.
            var updates = (5f - comp.FireStacks) / -comp.FirestackFade;
            Assert.That(updates, Is.InRange(2.9f, 5.1f), "The fire didn't burn down by one update a second.");

            system.Extinguish(uid, comp);
            server.CfgMan.SetCVar(WGFlammableCVars.TrackActive, WGFlammableCVars.TrackActive.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ListFollowsFireAndWater()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var system = server.System<FlammableSystem>();
        var map = await pair.CreateTestMap();
        EntityUid idle = default, wet = default, burning = default, lit = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            idle = entMan.SpawnAttachedTo("WGFlammableActiveDummy", map.GridCoords);
            wet = entMan.SpawnAttachedTo("WGFlammableActiveDummy", map.GridCoords);
            burning = entMan.SpawnAttachedTo("WGFlammableActiveDummy", map.GridCoords);
            lit = entMan.SpawnAttachedTo("WGFlammableActiveLit", map.GridCoords);

            Assert.That(system.WgIsActive(wet), Is.False);
            system.AdjustFireStacks(wet, -2f);
            system.AdjustFireStacks(burning, 5f, ignite: true);

            Assert.That(system.WgIsActive(idle), Is.False, "Something idle is updated.");
            Assert.That(system.WgIsActive(wet), "Something wet isn't updated, so it never dries.");
            Assert.That(system.WgIsActive(burning), "Something burning isn't updated.");
            Assert.That(system.WgIsActive(lit), "Something spawned alight isn't updated.");

            // Turned off and on again, the list is found afresh.
            server.CfgMan.SetCVar(WGFlammableCVars.TrackActive, false);
            Assert.That(system.WgIsActive(burning), Is.False);
            server.CfgMan.SetCVar(WGFlammableCVars.TrackActive, true);
            Assert.That(system.WgIsActive(burning));
            Assert.That(system.WgIsActive(wet));
        });
        await pair.RunTicksSync(30);

        await server.WaitPost(() =>
        {
            system.Extinguish(burning);
            entMan.DeleteEntity(lit);
        });
        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<FlammableComponent>(wet).FireStacks, Is.Zero, "It never dried.");
            Assert.That(system.WgIsActive(wet), Is.False, "Something dry is still updated.");
            Assert.That(system.WgIsActive(burning), Is.False, "Something put out is still updated.");
            Assert.That(system.WgIsActive(lit), Is.False, "Something deleted is still updated.");
        });

        await pair.CleanReturnAsync();
    }
}
