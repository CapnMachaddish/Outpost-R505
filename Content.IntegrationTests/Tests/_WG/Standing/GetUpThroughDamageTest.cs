#nullable enable
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._White.Standing;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Standing;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Standing;

/// <summary>A blow past Wolfmed's do-after line doesn't stop a body getting up.</summary>
[TestFixture]
[TestOf(typeof(SharedLayingDownSystem))]
public sealed class GetUpThroughDamageTest : GameTest
{
    [Test]
    public async Task GetUpHoldsThroughDamageTest()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        EntityUid body = default;

        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var laying = SEntMan.System<SharedLayingDownSystem>();
            Assert.That(laying.TryLieDown(body), Is.True);
            Assert.That(laying.TryStandUp(body), Is.True);
            var blow = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Blunt"), 15);
            // A random head hit can cause a concussion and a separate knockdown.
            var dealt = SEntMan.System<DamageableSystem>().TryChangeDamage(body, blow, true, targetPart: TargetBodyPart.LeftArm);
            Assert.That(dealt?.GetTotal().Float(), Is.GreaterThan(Server.CfgMan.GetCVar(WolfmedCVars.DoAfterInterruptDamage)));
        });
        await RunTicksSync(3);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StandingStateComponent>(body).CurrentState, Is.EqualTo(StandingState.GettingUp),
                "The blow doesn't break the get-up.");
        });

        await RunSeconds(2f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(body), Is.False, "The body stood.");
        });
    }
}
