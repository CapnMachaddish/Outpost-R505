#nullable enable
using Content.Server.Cargo.Systems;
using Content.Server.RequiresGrid;
using Content.Shared.Construction.Components;
using Content.Shared._Mono.ShipGuns;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Prototypes;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>
/// Flatpacked ship guns unwrench again, while the raiders' ion disruptor built on the Rubicon stays bolted and grid-bound.
/// </summary>
[TestFixture]
public sealed class WGShipGunAnchoringTest
{
    private static readonly EntProtoId Disruptor = "WGIonDisruptor";

    private static readonly EntProtoId Rubicon = "WeaponTurretM220";
    private static readonly EntProtoId Charon = "WeaponTurretCharonReload";

    private static readonly EntProtoId[] FlatpackGuns = { Rubicon, Charon };

    [Test]
    public async Task FlatpackGunsAnchorAndUnanchor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            foreach (var id in FlatpackGuns)
            {
                var proto = protoMan.Index(id);
                Assert.That(proto.TryGetComponent<AnchorableComponent>(out var anchorable, factory), $"{id} has no Anchorable.");
                // Copied out first: calling a method on the Access-restricted field counts as more than a read.
                var flags = anchorable!.Flags;
                Assert.That(flags.HasFlag(AnchorableFlags.Anchorable), $"{id} can't be wrenched down.");
                Assert.That(flags.HasFlag(AnchorableFlags.Unanchorable), $"{id} can't be unwrenched.");
            }

            // The reparent must keep each gun's own stats ahead of the shared artillery base.
            Assert.That(protoMan.Index(Rubicon).TryGetComponent<ShipGunTypeComponent>(out var rubiconType, factory));
            Assert.That(rubiconType!.Type, Is.EqualTo(ShipGunType.Energy), "The Rubicon lost its energy gun type.");
            Assert.That(protoMan.Index(Charon).TryGetComponent<AnchorableComponent>(out var charonAnchor, factory));
            Assert.That(charonAnchor!.Delay, Is.EqualTo(30f), "The Charon lost its 30 s wrench delay.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RaiderDisruptorStaysBolted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan.Index(Disruptor);
            if (proto.TryGetComponent<AnchorableComponent>(out var anchorable, factory))
            {
                var flags = anchorable.Flags;
                Assert.That(flags.HasFlag(AnchorableFlags.Unanchorable), Is.False,
                    $"{Disruptor} can be unwrenched off the raider ship.");
            }

            Assert.That(proto.HasComponent<PullableComponent>(factory), Is.False, $"{Disruptor} can be pulled away.");
            Assert.That(proto.HasComponent<RequiresGridComponent>(factory), $"{Disruptor} survives off a grid.");
            Assert.That(proto.HasComponent<PirateBountyItemComponent>(factory), Is.False,
                $"{Disruptor} counts for a pirate ship-weapon bounty.");

            // Its own stats still beat the Rubicon base and the artillery base.
            Assert.That(proto.TryGetComponent<GunComponent>(out var gun, factory));
            Assert.That(gun!.FireRate, Is.EqualTo(0.125f), $"{Disruptor} lost its own fire rate.");
            Assert.That(proto.TryGetComponent<ShipGunClassComponent>(out var gunClass, factory));
            Assert.That(gunClass!.Class, Is.EqualTo(ShipGunClass.Light), $"{Disruptor} lost its light gun class.");
        });

        await pair.CleanReturnAsync();
    }
}
