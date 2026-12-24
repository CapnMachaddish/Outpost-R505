#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.Armor;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>The server judges each blow, a botched piece costs half the metal, and nothing forged is worth its metal.</summary>
[TestFixture]
[TestOf(typeof(WGForgeWorkSystem))]
public sealed class DwarfForgeWorkTest : WolfmedGameTest
{
    private const string Steel = "Steel";

    private EntityUid _dwarf;
    private EntityUid _human;
    private EntityUid _forge;
    private EntityUid _hammer;

    private WGForgeWorkSystem Work => SEntMan.System<WGForgeWorkSystem>();

    [Test]
    public async Task BlowsInTimeMakeAFinePiece()
    {
        await SetUpForge();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Start("WGForgeTankard"), Is.True);
            Assert.That(Units(SEntMan, Steel), Is.EqualTo(8));
            Assert.That(Start("WGForgeTankard"), Is.False, "two pieces went on one forge.");

            // Too early, and then again: one blow for each glow, and this one was wasted.
            var piece = Piece();
            Use(_dwarf);
            Assert.That(piece.Comp.Struck, Is.True);
            piece.Comp.PeakAt = SGameTiming.CurTime;
            Use(_dwarf);
            Assert.That(piece.Comp.Hits, Is.Zero, "hammering away at it counted.");
        });

        for (var blow = 0; blow < 10; blow++)
        {
            await Server.WaitAssertion(() =>
            {
                var piece = Piece();
                if (blow > 0)
                {
                    piece.Comp.Struck = false;
                    piece.Comp.PeakAt = SGameTiming.CurTime;
                    Use(_human);
                    Assert.That(piece.Comp.Struck, Is.False, "someone else struck the dwarf's piece.");
                    Use(_dwarf);
                    Assert.That(piece.Comp.Hits, Is.EqualTo(blow));
                }

                piece.Comp.PeakAt = SGameTiming.CurTime - TimeSpan.FromSeconds(1);
            });
            await RunTicksSync(2);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGForgePieceComponent>(), Is.Empty);
            var made = SEntMan.EntityQuery<WGForgedGoodComponent>().Single();
            Assert.That(made.Fine, Is.True, "nine blows of ten made no fine piece.");
            Assert.That(Units(SEntMan, Steel), Is.EqualTo(8));
        });
    }

    [Test]
    public async Task WalkingOffRuinsHalfTheMetal()
    {
        var map = await SetUpForge();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Start("WGForgeDoorKnocker"), Is.True);
            Assert.That(Units(SEntMan, Steel), Is.EqualTo(6));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(_dwarf, At(map, -4));
        });
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<WGForgePieceComponent>(), Is.Empty);
            Assert.That(SEntMan.EntityQuery<WGForgedGoodComponent>(), Is.Empty);
            Assert.That(Units(SEntMan, Steel), Is.EqualTo(8));
            Assert.That(Start("WGForgeTankard"), Is.False, "it was started from across the room.");
        });
    }

    [Test]
    public async Task NothingForgedPaysOrFights()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pricing = SEntMan.System<PricingSystem>();
            foreach (var good in SProtoMan.EnumeratePrototypes<WGForgeGoodPrototype>())
            {
                var made = SEntMan.SpawnAtPosition(good.Result, map.GridCoords);
                var sheet = SEntMan.SpawnAtPosition(SProtoMan.Index(good.Metal).Spawn, map.GridCoords);
                Assert.Multiple(() =>
                {
                    Assert.That(good.Amount % 2, Is.Zero, $"{good.ID} can't be halved.");
                    Assert.That(pricing.GetPrice(made), Is.LessThan(pricing.GetPrice(sheet) * good.Amount), $"{good.ID} sells for its metal.");
                    Assert.That(Metal(made), Is.LessThan(Metal(sheet) * good.Amount), $"{good.ID} recycles into its metal.");
                    Assert.That(SEntMan.HasComponent<GunComponent>(made) || SEntMan.HasComponent<AmmoComponent>(made)
                                || SEntMan.HasComponent<ArmorComponent>(made), Is.False, $"{good.ID} is made for fighting.");
                });
            }
        });
    }

    private int Metal(EntityUid uid)
    {
        return SEntMan.GetComponent<PhysicalCompositionComponent>(uid).MaterialComposition.Values.Sum();
    }

    private async Task<TestMapData> SetUpForge()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -5, 3);
            _dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            _human = SEntMan.SpawnAtPosition("MobHuman", At(map, 1, 1));
            _forge = SEntMan.SpawnAtPosition("Forge", At(map, 1));
            _hammer = SEntMan.SpawnAtPosition("MeleeHammer", At(map, 0));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(Start("WGForgeTankard"), Is.False, "it was started with bare hands.");
            Assert.That(hands.TryPickupAnyHand(_dwarf, _hammer), Is.True);
            Assert.That(Start("WGForgeTankard"), Is.False, "it was started without metal.");
            Assert.That(hands.TryPickupAnyHand(_dwarf, SEntMan.SpawnAtPosition("SheetSteel10", At(map, 0))), Is.True);
        });
        return map;
    }

    private bool Start(string good)
    {
        return Work.TryStart((_dwarf, SEntMan.GetComponent<WGSmithComponent>(_dwarf)),
            (_forge, SEntMan.GetComponent<WGForgeComponent>(_forge)),
            SProtoMan.Index<WGForgeGoodPrototype>(good));
    }

    private Entity<WGForgePieceComponent> Piece()
    {
        var uid = SEntMan.GetComponent<WGForgeComponent>(_forge).Piece;
        Assert.That(uid, Is.Not.Null);
        return (uid!.Value, SEntMan.GetComponent<WGForgePieceComponent>(uid.Value));
    }

    private void Use(EntityUid user)
    {
        var at = SEntMan.GetComponent<TransformComponent>(_forge).Coordinates;
        SEntMan.EventBus.RaiseLocalEvent(_forge, new InteractUsingEvent(user, _hammer, _forge, at));
    }
}
