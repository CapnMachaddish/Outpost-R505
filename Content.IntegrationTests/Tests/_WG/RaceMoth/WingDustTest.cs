#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceMoth;
using Content.Shared._CE.ZLevels.Flight;
using Content.Shared._WG.RaceMoth;
using Content.Shared._WG.RMCCore.Vents;
using Content.Shared._WG.Xenonids.Burrow;
using Content.Shared.Actions;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>
/// Dust settles on what is within reach, cloaked or not, and on the moth. It grounds the moth, comes once in five
/// minutes, washes off at a touch of water or soap, and wears off by itself.
/// </summary>
[TestFixture]
[TestOf(typeof(WGWingDustSystem))]
public sealed class WingDustTest
{
    private const string Moth = "WGTestDustMoth";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestDustMoth
  parent: MobMoth
  components:
  - type: WGWingDust
    glitter: 2
";

    [Test]
    public async Task SettlesInReachAndWashesOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var dust = entMan.System<WGWingDustSystem>();
        var (moth, floor) = await SetUp(pair, "MobMoth");

        await server.WaitAssertion(() =>
        {
            var friend = entMan.SpawnAttachedTo("MobHuman", floor.Offset(new Vector2(-1f, 0f)));
            var thief = entMan.SpawnAttachedTo("MobHuman", floor.Offset(new Vector2(1f, 0f)));
            var passer = entMan.SpawnAttachedTo("MobHuman", floor.Offset(new Vector2(3f, 0f)));
            var crowbar = entMan.SpawnAttachedTo("Crowbar", floor.Offset(new Vector2(0f, 1f)));
            Cloak(entMan, thief);
            Assert.That(CanFly(entMan, moth), Is.True, "Precondition: the moth can't fly at all.");

            Assert.That(dust.TryShake(moth), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(Dusted(entMan, moth), Is.True, "the moth stayed clean");
                Assert.That(Dusted(entMan, friend), Is.True, "the friend stayed clean");
                Assert.That(Dusted(entMan, thief), Is.True, "a cloak kept the dust off");
                Assert.That(Dusted(entMan, crowbar), Is.True, "an item stayed clean");
                Assert.That(Dusted(entMan, passer), Is.False, "the dust reached three tiles");
                Assert.That(OnFloor(entMan), Is.InRange(5, 9), "the floor stayed clean, or too much of it was dusted");
                Assert.That(CanFly(entMan, moth), Is.False, "bare wings fly");
                Assert.That(dust.TryShake(moth), Is.False, "it shook twice in five minutes");
            });

            // Water that touches them takes it off, and so does soap.
            entMan.System<ReactiveSystem>().DoEntityReaction(thief, new Solution("Water", 5), ReactionMethod.Touch);
            Assert.That(Dusted(entMan, thief), Is.False, "water left the dust on");
            var soap = entMan.SpawnAttachedTo("Soap", floor);
            entMan.EventBus.RaiseLocalEvent(friend, new InteractUsingEvent(moth, crowbar, friend, floor));
            Assert.That(Dusted(entMan, friend), Is.True, "a crowbar wiped the dust off");
            entMan.EventBus.RaiseLocalEvent(friend, new InteractUsingEvent(moth, soap, friend, floor));
            Assert.That(Dusted(entMan, friend), Is.False, "soap left the dust on");

            // Going under the ground or into a pipe takes it off. A cloak put on later doesn't.
            var until = TimeSpan.FromHours(10);
            dust.Dust(friend, Color.White, until);
            var burrowed = new BurrowedEvent(true);
            entMan.EventBus.RaiseLocalEvent(friend, ref burrowed);
            Assert.That(Dusted(entMan, friend), Is.False, "dust glittered from under the ground");
            dust.Dust(thief, Color.White, until);
            entMan.EnsureComponent<VentCrawlingComponent>(thief);
            Assert.That(Dusted(entMan, thief), Is.False, "dust glittered from inside a pipe");
            dust.Dust(passer, Color.White, until);
            Cloak(entMan, passer);
            Assert.That(Dusted(entMan, passer), Is.True, "a cloak took the dust off");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WearsOffAndNeedsBareWings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (moth, floor) = await SetUp(pair, Moth);
        var actions = entMan.System<SharedActionsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        // Presses the button as a player does, and returns the seconds the action then shows.
        double Press(EntityUid uid)
        {
            var action = entMan.GetComponent<WGWingDustComponent>(uid).ActionEntity!.Value;
            var comp = entMan.GetComponent<InstantActionComponent>(action);
            actions.PerformAction(uid, null, action, comp, comp.BaseEvent, timing.CurTime, false);
            return comp.Cooldown is { } wait ? (wait.End - timing.CurTime).TotalSeconds : 0d;
        }

        await server.WaitAssertion(() =>
        {
            var sealedIn = entMan.SpawnAttachedTo(Moth, floor.Offset(new Vector2(4f, 0f)));
            MothTestKit.Protect(entMan, sealedIn);
            var suit = entMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", entMan.GetComponent<TransformComponent>(sealedIn).Coordinates);
            Assert.That(entMan.System<InventorySystem>().TryEquip(sealedIn, suit, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(Press(sealedIn), Is.Zero, "a refused shake started the wait");
            Assert.That(Dusted(entMan, sealedIn), Is.False, "wings shook inside a hardsuit");
            Assert.That(OnFloor(entMan), Is.Zero);
            Assert.That(Press(moth), Is.EqualTo(300d).Within(1d), "the button doesn't show the five minutes");
            Assert.That(OnFloor(entMan), Is.GreaterThan(0));
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(Dusted(entMan, moth), Is.False, "the dust never wore off");
            Assert.That(OnFloor(entMan), Is.Zero, "the floor kept its dust");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Cloaks someone until they can't be seen at all.</summary>
    private static void Cloak(IEntityManager entMan, EntityUid uid)
    {
        var stealth = entMan.System<SharedStealthSystem>();
        var cloak = entMan.EnsureComponent<StealthComponent>(uid);
        stealth.SetVisibility(uid, -1f, cloak);
        Assert.That(stealth.GetVisibility(uid, cloak), Is.LessThan(0f), "Precondition: the cloak doesn't hide its wearer.");
    }

    private static bool Dusted(IEntityManager entMan, EntityUid uid) => entMan.HasComponent<WGWingDustedComponent>(uid);

    private static int OnFloor(IEntityManager entMan)
    {
        return entMan.EntityQuery<WGWingDustedComponent, MetaDataComponent>()
            .Count(found => found.Item2.EntityPrototype?.ID == "WGWingDustOnFloor");
    }

    private static bool CanFly(IEntityManager entMan, EntityUid uid)
    {
        var attempt = new CEStartFlightAttemptEvent();
        entMan.EventBus.RaiseLocalEvent(uid, attempt);
        return !attempt.Cancelled;
    }

    /// <summary>A moth in the middle of a deck of its own.</summary>
    private static async Task<(Entity<WGWingDustComponent> Moth, EntityCoordinates Floor)> SetUp(TestPair pair, string id)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var floor = new EntityCoordinates(map.Grid, new Vector2(2.5f, 2.5f));
        EntityUid moth = default;
        await server.WaitPost(() =>
        {
            MothTestKit.LayDeck(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, 8);
            moth = entMan.SpawnAttachedTo(id, floor);
            MothTestKit.Protect(entMan, moth);
        });
        await pair.RunTicksSync(5);
        return ((moth, entMan.GetComponent<WGWingDustComponent>(moth)), floor);
    }
}
