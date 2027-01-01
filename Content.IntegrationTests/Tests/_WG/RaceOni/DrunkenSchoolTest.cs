#nullable enable
using Content.Server._WG.RaceOni.DrunkenSchool;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.DrunkenSchool;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>The hidden school comes and goes with the drink, lands in one of two wedges, and falls flat with a plan.</summary>
[TestFixture]
[TestOf(typeof(WGHandSchoolsSystem))]
public sealed class DrunkenSchoolTest : OniClientTest
{
    private const string Drunk = "WGMeleeModeDrunk";

    private WGMeleeCombatSystem Combat => SEntMan.System<WGMeleeCombatSystem>();
    private WGMeleeCombatantComponent Fighter(EntityUid uid) => SEntMan.GetComponent<WGMeleeCombatantComponent>(uid);

    private async Task GetDrunk()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Combat.SetFistMode(SPlayer, Drunk), Is.False, "open to the sober");
            SEntMan.System<WGHandSchoolsSystem>().SetDrunk(SPlayer, true);
            Assert.That(Combat.SetFistMode(SPlayer, Drunk), Is.True);
        });
        await RunTicks(10);
    }

    [Test]
    public async Task ItClosesWithTheDrink()
    {
        await GetDrunk();
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<WGHandSchoolsSystem>().SetDrunk(SPlayer, false);
            Assert.That(Combat.CurrentMode(SPlayer, SPlayer).ID, Is.EqualTo("WGMeleeModePlainHands"));
            Assert.That(Combat.SetFistMode(SPlayer, Drunk), Is.False);
        });
    }

    [Test]
    public async Task OnlyOneWedgeIsReal()
    {
        await GetDrunk();
        // One on either side of the way they face, each in the middle of a wedge.
        var left = await Person(1f);
        var right = await Person(1f);
        await Server.WaitPost(() =>
        {
            Transform.SetCoordinates(left, Beside(MathF.Cos((float) WGMeleeCombatSystem.SplitAngle.Theta), MathF.Sin((float) WGMeleeCombatSystem.SplitAngle.Theta)));
            Transform.SetCoordinates(right, Beside(MathF.Cos((float) WGMeleeCombatSystem.SplitAngle.Theta), -MathF.Sin((float) WGMeleeCombatSystem.SplitAngle.Theta)));
            OniTestFloor.Face(SEntMan, SPlayer, true);
        });
        await RunTicks(5);
        await Tap(EngineKeyFunctions.UseSecondary);
        var toTheLeft = false;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Fighter(SPlayer).WindupWeapon, Is.EqualTo(SPlayer));
            toTheLeft = Combat.SplitOffset(SPlayer, Fighter(SPlayer), SPlayer) > Angle.Zero;
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            float Hurt(EntityUid uid)
            {
                var total = SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage;
                return total.Float();
            }

            Assert.That(Hurt(toTheLeft ? left : right), Is.GreaterThan(0f), "the real one missed");
            Assert.That(Hurt(toTheLeft ? right : left), Is.Zero, "the false one hit");
        });
    }

    [Test]
    public async Task FallsFlatAndTrips()
    {
        await GetDrunk();
        var target = await Person(1f);
        await Tap(WGMeleeKeys.WGMeleeDodge);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.True, "still up");
            Assert.That(Fighter(SPlayer).EvadeUntil, Is.GreaterThan(STiming.CurTime), "blows still land");
            Assert.That(SEntMan.HasComponent<WGFellFlatComponent>(SPlayer), Is.True);
        });
        await Tap(EngineKeyFunctions.Use);
        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.True, "the click did nothing");
            Assert.That(SEntMan.HasComponent<WGFellFlatComponent>(SPlayer), Is.False, "a second one for free");
        });
    }

    [Test]
    public async Task ThePacifiedTripNobody()
    {
        await GetDrunk();
        var target = await Person(1f);
        await Tap(WGMeleeKeys.WGMeleeDodge);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGFellFlatComponent>(SPlayer), Is.True);
            SEntMan.EnsureComponent<PacifiedComponent>(SPlayer);
            var trip = SEntMan.System<WGDrunkenSchoolSystem>();
            Assert.That(trip.TryTrip((SPlayer, SEntMan.GetComponent<WGFellFlatComponent>(SPlayer))), Is.False);
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(target), Is.False, "tripped them all the same");
        });
    }
}
