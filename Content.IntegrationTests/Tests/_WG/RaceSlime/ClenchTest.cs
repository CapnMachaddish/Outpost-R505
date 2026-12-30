#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceSlime;
using Content.Shared._WG.RaceSlime;
using Content.Shared.Bed.Sleep;
using Content.Shared.Stealth.Components;
using Content.Shared.Stunnable;
using Content.Shared.Examine;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>What a Slime Person carries shows up close, and a firm body opens only to a hand that works for it.</summary>
[TestFixture]
[TestOf(typeof(WGClenchSystem))]
public sealed class ClenchTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    private EntityUid _slime;
    private EntityUid _other;

    private Entity<WGFirmBodyComponent> Body => (_slime, SEntMan.GetComponent<WGFirmBodyComponent>(_slime));

    private bool IsOpen(EntityUid who) =>
        SEntMan.System<UserInterfaceSystem>().IsUiOpen(_slime, StorageComponent.StorageUiKey.Key, who);

    private void Reach(EntityUid who) => SEntMan.System<SharedStorageSystem>().OpenStorageUI(_slime, who, silent: false);

    private string Look() => SEntMan.System<ExamineSystemShared>().GetExamineText(_slime, _other).ToString();

    private async Task Meet()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, map);
            _slime = SlimeTestKit.PlaceBody(SEntMan, map, "MobSlimePerson");
            _other = SlimeTestKit.PlaceBody(SEntMan, map, "MobHuman", 0.8f);
            var wrench = SEntMan.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(_slime, wrench, out _, playSound: false), Is.True);
        });
        await RunSeconds(1);
    }

    [Test]
    public async Task AFirmBodyTakesWorkToOpen()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Look(), Does.Contain("wrench"), "what floats inside can't be seen.");
            Reach(_other);
            Assert.That(IsOpen(_other), Is.True, "a soft body is no longer open to all.");
            SEntMan.System<UserInterfaceSystem>().CloseUi(_slime, StorageComponent.StorageUiKey.Key, _other);

            Assert.That(SEntMan.System<WGClenchSystem>().TrySetFirm(Body, true), Is.True);
            Assert.That(Look(), Does.Contain("wrench"), "a firm body hides what it carries.");
            Reach(_slime);
            Assert.That(IsOpen(_slime), Is.False, "the slime reaches inside its own firm body.");
            Reach(_other);
            Assert.That(IsOpen(_other), Is.False, "a firm body opened at once.");
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(IsOpen(_other), Is.False, "it opened early."));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(IsOpen(_other), Is.True, "four seconds of work didn't open it.");
            SEntMan.System<UserInterfaceSystem>().CloseUi(_slime, StorageComponent.StorageUiKey.Key, _other);
            Reach(_other);
            Assert.That(IsOpen(_other), Is.False, "one reach opened it for good.");
        });
    }

    [Test]
    public async Task AHandThatIsInStaysIn()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            Reach(_other);
            Assert.That(SEntMan.System<WGClenchSystem>().TrySetFirm(Body, true), Is.True);
            Assert.That(IsOpen(_other), Is.True, "firming up threw a search out.");
        });
    }

    [Test]
    public async Task AStunLetsGoForGood()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGClenchSystem>().TrySetFirm(Body, true), Is.True);
            Assert.That(SEntMan.System<SharedStunSystem>().TryStun(_slime, TimeSpan.FromSeconds(1), true), Is.True, "Precondition: no stun.");
            Assert.That(Body.Comp.Firm, Is.False, "a stunned body holds firm.");
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StunnedComponent>(_slime), Is.False, "Precondition: the stun never ends.");
            Assert.That(Body.Comp.Firm, Is.False, "it firmed up by itself.");
        });
    }

    [Test]
    public async Task ACardIsOnlyACard()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            var card = SEntMan.SpawnAttachedTo("PassengerIDCard", SEntMan.GetComponent<TransformComponent>(_other).Coordinates);
            SEntMan.System<MetaDataSystem>().SetEntityName(card, "Zed Zedson's ID card");
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(_slime, card, out _, playSound: false), Is.True);
            Assert.That(Look(), Does.Contain("ID card"));
            Assert.That(Look(), Does.Not.Contain("Zed"), "the card names its owner.");
        });
    }

    [Test]
    public async Task ACloakedBodyShowsNothing()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<StealthComponent>(_slime);
            Assert.That(Look(), Does.Not.Contain("wrench"), "a cloaked slime can be told by what floats in it.");
        });
    }

    [Test]
    public async Task SleepLetsGo()
    {
        await Meet();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGClenchSystem>().TrySetFirm(Body, true), Is.True);
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(_slime), Is.True, "Precondition: the slime stays awake.");
            Assert.That(Body.Comp.Firm, Is.False, "a sleeping body holds firm.");
            Reach(_other);
            Assert.That(IsOpen(_other), Is.True, "a sleeper can't be searched.");
            Assert.That(SEntMan.System<WGClenchSystem>().TrySetFirm(Body, true), Is.False, "it firmed up in its sleep.");
        });
    }
}
