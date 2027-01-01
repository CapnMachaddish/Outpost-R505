#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client.Overlays;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceShadekin.DarkHand;
using Content.Shared._WG.RaceShadekin.DarkHand;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Overlays;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>Someone who took a Shadekin's hand sees a little in the dark, and nothing once the hands part.</summary>
[TestFixture]
[TestOf(typeof(WGDarkHandSystem))]
public sealed class DarkHandTest : WolfmedGameTest
{
    private const string Alert = "WGDarkHandOffer";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGDarkHandTestLight
  components:
  - type: PointLight
    radius: 6
    energy: 20
";

    /// <summary>The player is put in the guest's body, which another test shouldn't find.</summary>
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private EntityUid _kin;
    private EntityUid _guest;

    private bool Sees(EntityUid uid) => SEntMan.TryGetComponent<NightVisionComponent>(uid, out var night) && night.Enabled;

    private bool Offer() => SEntMan.System<WGDarkHandSystem>().TryOffer((_kin, SEntMan.GetComponent<WGDarkHandComponent>(_kin)), _guest);

    private async Task<TestMapData> Meet()
    {
        var map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            _kin = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            _guest = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.8f, 0f)));
        });
        await RunSeconds(2);
        return map;
    }

    private async Task TakeHands()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Offer(), Is.True);
            Assert.That(Sees(_guest), Is.False, "led without a yes");
            Assert.That(SEntMan.System<WGPlayerAskSystem>().TryAccept(_guest, Alert), Is.True);
            Assert.That(SEntMan.HasComponent<WGDarkGuestComponent>(_guest), Is.True, "the hand wasn't taken");
        });
        await RunSeconds(1);
    }

    private void AssertParted()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Sees(_guest), Is.False, "the guest still sees");
            Assert.That(SEntMan.HasComponent<NightVisionComponent>(_guest), Is.False);
            Assert.That(SEntMan.HasComponent<WGDarkGuestComponent>(_guest), Is.False);
            Assert.That(SEntMan.HasComponent<WGDarkLeaderComponent>(_kin), Is.False);
            Assert.That(SEntMan.GetComponent<PullableComponent>(_guest).BeingPulled, Is.False, "still pulled along");
            Assert.That(SEntMan.System<SharedHandsSystem>().EnumerateHeld(_guest), Is.Empty, "the guest's hand is still taken");
        });
    }

    [Test]
    public async Task LendsSomeSightUntilTheHandsPart()
    {
        await Meet();
        await TakeHands();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sees(_guest), Is.True, "the guest is still blind");
            Assert.That(SEntMan.GetComponent<NightVisionComponent>(_guest).LightingColor.A,
                Is.LessThan(SEntMan.GetComponent<NightVisionComponent>(_kin).LightingColor.A), "the guest sees as well as the Shadekin");

            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(_kin);
            Assert.That(speed.CurrentSprintSpeed, Is.LessThanOrEqualTo(speed.CurrentWalkSpeed + 0.05f), "the leader runs");

            // What boots that only quicken a run come to.
            var fast = new WolfmedSpeedFloorEvent(speed.BaseWalkSpeed, speed.BaseSprintSpeed, 1f, 1.5f);
            SEntMan.EventBus.RaiseLocalEvent(_kin, ref fast);
            Assert.That(fast.Sprint * fast.BaseSprint, Is.LessThanOrEqualTo(fast.Walk * fast.BaseWalk + 0.01f), "the leader runs in fast boots");

            Assert.That(SEntMan.System<PullingSystem>().TryStopPull(_guest, SEntMan.GetComponent<PullableComponent>(_guest)), Is.True);
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            AssertParted();
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(_kin);
            Assert.That(speed.CurrentSprintSpeed, Is.GreaterThan(speed.CurrentWalkSpeed + 0.05f), "the leader stayed at a walk");
        });
    }

    /// <summary>What the guest's own screen draws, which the component alone doesn't tell.</summary>
    [Test]
    public async Task TheGuestsScreenGoesDarkAgain()
    {
        await Meet();
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(Pair.Player!, _guest));
        await RunSeconds(1);
        var overlays = Client.ResolveDependency<IOverlayManager>();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.False));

        await TakeHands();
        await Client.WaitAssertion(() => Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.True, "the guest's screen stayed dark"));

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<PullingSystem>().TryStopPull(_guest, SEntMan.GetComponent<PullableComponent>(_guest)), Is.True));
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<NightVisionComponent>(Pair.ToClientUid(_guest)), Is.False);
            Assert.That(overlays.HasOverlay<NightVisionOverlay>(), Is.False, "the guest kept the sight after the hands parted");
        });
    }

    [TestCase("light")]
    [TestCase("weapon")]
    [TestCase("hit")]
    [TestCase("drop")]
    public async Task EndsWith(string how)
    {
        var map = await Meet();
        await TakeHands();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sees(_guest), Is.True);
            switch (how)
            {
                case "light":
                    SEntMan.SpawnAttachedTo("WGDarkHandTestLight", map.GridCoords);
                    break;
                case "weapon":
                    SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(_guest, true);
                    break;
                case "hit":
                    var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
                    SEntMan.System<DamageableSystem>().TryChangeDamage(_guest, hit, ignoreResistances: true, origin: _kin);
                    break;
                case "drop":
                    var hands = SEntMan.System<SharedHandsSystem>();
                    foreach (var held in hands.EnumerateHeld(_guest).ToArray())
                        hands.TryDrop(_guest, held);
                    break;
            }
        });
        await RunSeconds(3);
        await Server.WaitAssertion(AssertParted);
    }

    [Test]
    public async Task RefusesInLightAndWithFullHands()
    {
        var map = await Meet();
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.System<SharedHandsSystem>();
            while (hands.TryGetEmptyHand(_guest, out _))
                Assert.That(hands.TryPickupAnyHand(_guest, SEntMan.SpawnAttachedTo("Pen", map.GridCoords)), Is.True);

            Assert.That(Offer(), Is.False, "led someone with no hand to give");
            foreach (var held in hands.EnumerateHeld(_guest).ToArray())
                hands.TryDrop(_guest, held);

            SEntMan.SpawnAttachedTo("WGDarkHandTestLight", map.GridCoords);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Offer(), Is.False, "offered a hand in bright light"));
    }
}
