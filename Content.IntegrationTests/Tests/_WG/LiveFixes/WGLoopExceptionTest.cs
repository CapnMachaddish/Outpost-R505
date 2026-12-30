#nullable enable
using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Cases that threw in the live server's game loop on 20 to 22 December.</summary>
[TestFixture]
public sealed class WGLoopExceptionTest
{
    /// <summary>A jump whose destination grid is deleted on the way still comes out of hyperspace.</summary>
    [Test]
    public async Task JumpToADeletedGridStillArrives()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var elsewhere = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var ship = map.Grid.Owner;
        var target = elsewhere.Grid.Owner;

        await server.WaitPost(() => entMan.System<ShuttleSystem>().FTLToCoordinates(ship, entMan.EnsureComponent<ShuttleComponent>(ship),
            new EntityCoordinates(target, Vector2.Zero), Angle.Zero, startupTime: 0.5f, hyperspaceTime: 2f));

        Assert.That(await Reaches(FTLState.Travelling), Is.True, "The ship never entered hyperspace.");
        await server.WaitPost(() => entMan.DeleteEntity(target));
        Assert.That(await Reaches(FTLState.Arriving), Is.True, "The ship never started to arrive.");

        await server.WaitPost(() => entMan.DeleteEntity(ship));
        await pair.CleanReturnAsync();
        return;

        async Task<bool> Reaches(FTLState state)
        {
            for (var i = 0; i < 900; i++)
            {
                await server.WaitRunTicks(1);
                if (entMan.TryGetComponent(ship, out FTLComponent? ftl) && ftl.State == state)
                    return true;
            }

            return false;
        }
    }

    /// <summary>The rocket and the locust deal only damage types that exist; examining an unknown one threw.</summary>
    [Test]
    public async Task ReportedDamageTypesExist()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protos = server.ProtoMan;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            Assert.That(protos.Index<EntityPrototype>("RocketMk248").TryComp(out ProjectileComponent? rocket, factory));
            Assert.That(protos.Index<EntityPrototype>("MobMonolithicHellLocust").TryComp(out MeleeWeaponComponent? claws, factory));

            Assert.Multiple(() =>
            {
                foreach (DamageSpecifier damage in new[] { rocket!.Damage, claws!.Damage })
                {
                    foreach (var type in damage.DamageDict.Keys)
                    {
                        Assert.That(protos.HasIndex<DamageTypePrototype>(type), $"There is no damage type {type}.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
