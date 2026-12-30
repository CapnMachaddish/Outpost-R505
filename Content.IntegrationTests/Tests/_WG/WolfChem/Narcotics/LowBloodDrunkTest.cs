using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.Atmos;
using Content.Shared.Drunk;
using Content.Shared.StatusEffect;
using Content.Shared.Traits.Assorted;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.WolfChem.Narcotics;

/// <summary>#2964: low blood gives a mild drunkenness that stays mild and wears off about half a minute after.</summary>
[TestFixture]
public sealed class LowBloodDrunkTest
{
    [Test]
    public async Task LowBloodStaysMildAndWearsOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var blood = server.System<BloodstreamSystem>();
        var status = server.System<StatusEffectsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid mob = default;

        double DrunkLeft()
        {
            return status.TryGetTime(mob, SharedDrunkSystem.DrunkKey, out var time)
                ? (time.Value.Item2 - timing.CurTime).TotalSeconds
                : 0;
        }

        await server.WaitPost(() =>
        {
            // A body nobody is near would otherwise rest, and stop breathing altogether.
            server.CfgMan.SetCVar(WolfmedCVars.WellBodyRestSeconds, 0f);

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.EnsureComponent<LightweightDrunkComponent>(mob); // the trait must not lengthen it
            var bloodstream = em.GetComponent<BloodstreamComponent>(mob);
            blood.TryModifyBloodLevel(mob, -bloodstream.BloodMaxVolume / 2, bloodstream);
        });

        // Several bloodstream ticks: it must not build up.
        await pair.RunSeconds(15);
        await server.WaitAssertion(() =>
        {
            Assert.That(DrunkLeft(), Is.InRange(20, 30), "Low blood didn't hold a mild drunkenness.");
            var bloodstream = em.GetComponent<BloodstreamComponent>(mob);
            blood.TryModifyBloodLevel(mob, bloodstream.BloodMaxVolume, bloodstream);
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
            Assert.That(DrunkLeft(), Is.InRange(15, 26), "It should wear off by itself, not at once."));

        await pair.RunSeconds(30);
        await server.WaitAssertion(() => Assert.That(DrunkLeft(), Is.Zero, "It never wore off."));

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}
