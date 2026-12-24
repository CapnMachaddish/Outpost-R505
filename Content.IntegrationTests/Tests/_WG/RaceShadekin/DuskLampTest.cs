#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceShadekin.DuskLamp;
using Content.Server.Body.Systems;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._Starlight.Shadekin;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Light.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>A dusk lamp is a dim corner to a Shadekin, however many burn, and only its black blood fills one.</summary>
[TestFixture]
[TestOf(typeof(WGDuskLampSystem))]
public sealed class DuskLampTest : WolfmedGameTest
{
    private const string Tube = "WGDuskTube";

    private ShadekinState State(EntityUid body) => SEntMan.GetComponent<ShadekinComponent>(body).CurrentState;

    /// <summary>A powered wall fixture with this tube in it.</summary>
    private EntityUid Lamp(string tube, EntityCoordinates at)
    {
        var lamp = SEntMan.SpawnAttachedTo("PoweredlightEmpty", at);
        SEntMan.GetComponent<ApcPowerReceiverComponent>(lamp).NeedsPower = false;
        Assert.That(SEntMan.System<PoweredLightSystem>().InsertBulb(lamp, SEntMan.SpawnAttachedTo(tube, at)), Is.True, $"{tube} doesn't fit");
        return lamp;
    }

    [Test]
    public async Task IsLowAndNeverBrighter()
    {
        var map = await CreateTestMap();
        EntityUid body = default, lamp = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            lamp = Lamp(Tube, map.GridCoords.Offset(new Vector2(4.5f, 0f)));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PoweredLightComponent>(lamp).CurrentLit, Is.True);
            Assert.That(State(body), Is.EqualTo(ShadekinState.Low), "a dusk lamp at the edge of its reach is darkness");
            for (var i = 0; i < 10; i++)
                Lamp(Tube, map.GridCoords);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Low), "ten dusk lamps are more than a dim corner");
            for (var i = 0; i < 10; i++)
                Lamp("LightTube", map.GridCoords);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(State(body), Is.GreaterThan(ShadekinState.Low), "ten ordinary lamps are a dim corner"));
    }

    [TestCase("MobShadekin", true)]
    [TestCase("MobHuman", false)]
    public async Task TakesBlackBlood(string race, bool fills)
    {
        var map = await CreateTestMap();
        var hands = SEntMan.System<SharedHandsSystem>();
        var bloodstream = SEntMan.System<BloodstreamSystem>();
        EntityUid body = default;
        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo(race, map.GridCoords);
            var blank = SEntMan.SpawnAttachedTo("WGDuskTubeBlank", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(body, blank), Is.True);
            before = bloodstream.GetBloodLevelPercentage(body);
            Assert.That(SEntMan.System<WGDuskLampSystem>().TryFill((blank, SEntMan.GetComponent<WGDuskBlankComponent>(blank)), body), Is.EqualTo(fills));
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            var held = hands.EnumerateHeld(body).Select(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID).ToList();
            Assert.That(held, Is.EqualTo(new[] { fills ? Tube : "WGDuskTubeBlank" }));
            if (fills)
                Assert.That(bloodstream.GetBloodLevelPercentage(body), Is.LessThan(before - 0.01f), "it cost no blood");
        });
    }
}
