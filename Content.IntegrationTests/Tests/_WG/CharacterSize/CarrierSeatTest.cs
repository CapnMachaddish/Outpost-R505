#nullable enable
using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.CharacterSize;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Alert;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>
/// Report 2972: someone with a rider on their shoulders can't take a seat. Their own client has to know that, and an
/// alert it showed too early has to go away again.
/// </summary>
public sealed class CarrierSeatTest : InteractionTest
{
    private static readonly ProtoId<AlertPrototype> Buckled = "Buckled";

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task CarrierIsRefusedOnTheirOwnClient()
    {
        var chair = await SpawnTarget("WGReinforcedChair");
        EntityUid rider = default;
        await Server.WaitAssertion(() =>
        {
            Server.CfgMan.SetCVar(CharacterSizeCVars.Handling, true);
            Settle(SPlayer);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(2f).WithHeight(2f)));
            rider = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
            Settle(rider);
            Assert.That(SEntMan.System<CharacterSizeSystem>().TryStartRide(SPlayer, rider), Is.True, "Precondition: the ride starts.");
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var seat = CEntMan.GetComponent<BuckleComponent>(CPlayer);
            Assert.That(CEntMan.System<SharedBuckleSystem>().TryBuckle(CPlayer, CPlayer, CEntMan.GetEntity(chair), seat), Is.False,
                "the client sat its player down with a rider on their shoulders");
            var said = CEntMan.System<PopupSystem>().CursorLabels.Select(label => label.Text);
            Assert.That(said, Does.Contain(Loc.GetString("wg-size-ride-sit")), "nothing said why");
        });

        await Server.WaitAssertion(() =>
        {
            var buckle = SEntMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(SPlayer, SPlayer, SEntMan.GetEntity(chair)), Is.False);
            Assert.That(SEntMan.GetComponent<BuckleComponent>(rider).BuckledTo, Is.EqualTo(SPlayer), "the rider was set down");
            SEntMan.System<CharacterSizeSystem>().SetRiderDown(SPlayer);
        });
        await RunTicks(30);

        await Client.WaitAssertion(() =>
        {
            var seat = CEntMan.GetComponent<BuckleComponent>(CPlayer);
            Assert.That(CEntMan.System<SharedBuckleSystem>().TryBuckle(CPlayer, CPlayer, CEntMan.GetEntity(chair), seat), Is.True,
                "nobody rides any more, and the seat is still refused");
        });
    }

    [Test]
    public async Task EarlyAlertIsRolledBack()
    {
        // Air pressure and breath alerts would send a new list and hide a leftover.
        await Server.WaitPost(() => Settle(SPlayer));
        await RunTicks(30);

        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.Timing.InPrediction, Is.True, "Precondition: the client is predicting ahead of the server.");
            var alerts = CEntMan.System<AlertsSystem>();
            Assert.That(alerts.IsShowingAlert(CPlayer, Buckled), Is.False);
            alerts.ShowAlert(CPlayer, Buckled);
            Assert.That(alerts.IsShowingAlert(CPlayer, Buckled), Is.True);
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<AlertsSystem>().IsShowingAlert(CPlayer, Buckled), Is.False,
                "the client kept an alert the server never showed");
        });
    }

    /// <summary>Takes away what a body minds about the airless test map.</summary>
    private void Settle(EntityUid body)
    {
        SEntMan.RemoveComponent<BarotraumaComponent>(body);
        SEntMan.RemoveComponent<RespiratorComponent>(body);
    }
}
