using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// The aggro ledger: hostility lasts while any owner claims it, hostility from before the first claim is never taken
/// away, claims run out, and hostility something untracked dropped is put back while claims last.
/// </summary>
[TestFixture]
[TestOf(typeof(MobAggroSystem))]
public sealed class MobAggroTest
{
    private const string Mob = "MobCow";

    [Test]
    public async Task ClaimsHoldHostilityTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, dropped = default, expiring = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var aggro = entMan.System<MobAggroSystem>();
            var factions = entMan.System<NpcFactionSystem>();
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            mob = entMan.SpawnAttachedTo(Mob, map.GridCoords);
            var shared = entMan.SpawnAttachedTo(Mob, map.GridCoords.Offset(new Vector2(2f, 0f)));
            var earlier = entMan.SpawnAttachedTo(Mob, map.GridCoords.Offset(new Vector2(-2f, 0f)));
            dropped = entMan.SpawnAttachedTo(Mob, map.GridCoords.Offset(new Vector2(0f, 2f)));
            expiring = entMan.SpawnAttachedTo(Mob, map.GridCoords.Offset(new Vector2(0f, -2f)));

            aggro.Claim(mob, shared, "first");
            aggro.Claim(mob, shared, "second");
            aggro.Release(mob, shared, "first");
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Contain(shared), "one owner's release dropped another's claim");
            aggro.Release(mob, shared, "second");
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Not.Contain(shared), "the hostility outlived every claim");

            factions.AggroEntity(mob, earlier);
            aggro.Claim(mob, earlier, "first");
            aggro.Release(mob, earlier, "first");
            Assert.That(factions.GetHostiles(mob).ToList(), Does.Contain(earlier), "the ledger took away hostility it never gave");

            aggro.Claim(mob, dropped, "first");
            factions.DeAggroEntity(mob, dropped);
            aggro.Claim(mob, expiring, "first", now + TimeSpan.FromSeconds(0.2));
            Assert.That(aggro.HasAny(mob, "first"));
        });

        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var aggro = entMan.System<MobAggroSystem>();
            var hostiles = entMan.System<NpcFactionSystem>().GetHostiles(mob).ToList();
            Assert.That(hostiles, Does.Contain(dropped), "hostility a claim holds was not put back");
            Assert.That(hostiles, Does.Not.Contain(expiring), "an expired claim kept its hostility");
            Assert.That(aggro.Has(mob, expiring, "first"), Is.False, "an expired claim was kept");
            Assert.That(aggro.Has(mob, dropped, "first"));
        });

        await pair.CleanReturnAsync();
    }
}
