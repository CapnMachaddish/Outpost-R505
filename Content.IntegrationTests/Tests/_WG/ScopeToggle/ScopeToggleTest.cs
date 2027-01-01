using System.Linq;
using Content.Shared._ES.Weapons.Ranged.Attachments;
using Content.Shared._ES.Weapons.Ranged.Attachments.Components;
using Content.Shared._WG.ScopeToggle;
using Content.Shared.Actions;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.ScopeToggle;

/// <summary>A held gun's Toggle Scope button and the wider view that comes with it.</summary>
[TestFixture]
[TestOf(typeof(WGScopeToggleSystem))]
public sealed class ScopeToggleTest
{
    private const string Wielder = "MobHuman";
    private const string Button = "WGActionToggleScope";

    public enum Ending
    {
        Press,
        Unwield,
        SwitchHands,
        Stun,
        Pull,
    }

    /// <summary>The scope starts off, the button switches it on, and each ending switches it off.</summary>
    [Test]
    public async Task ScopeGoesOnAndOff([Values("WeaponRifleLeeEnfield", "WeaponLMGRatel")] string gunId, [Values] Ending ending)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var actions = entMan.System<SharedActionsSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var pulling = entMan.System<PullingSystem>();
        var stun = entMan.System<SharedStunSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var wield = entMan.System<SharedWieldableSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo(Wielder, map.GridCoords);
            var gun = entMan.SpawnAttachedTo(gunId, map.GridCoords);
            var eye = entMan.GetComponent<EyeComponent>(user);
            var wieldable = entMan.GetComponent<WieldableComponent>(gun);

            void PressButton()
            {
                var (id, action) = actions.GetActions(user).Single(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == Button);
                actions.PerformAction(user, null, id, action, action.BaseEvent, timing.CurTime, false);
            }

            bool IsOn() => entMan.GetComponent<WGScopeToggleComponent>(gun).On;

            Assert.That(hands.TryPickupAnyHand(user, gun), Is.True);
            var plain = eye.PvsScale;
            PressButton();
            Assert.That(IsOn(), Is.False, "switched on without wielding");

            Assert.That(wield.TryWield(gun, wieldable, user), Is.True);
            Assert.That(eye.PvsScale, Is.EqualTo(plain), "wielding alone widened the view");
            PressButton();
            Assert.That(eye.PvsScale, Is.GreaterThan(plain), "switched on: the view is no wider");

            switch (ending)
            {
                case Ending.Press:
                    PressButton();
                    break;
                case Ending.Unwield:
                    Assert.That(wield.TryUnwield(gun, wieldable, user), Is.True);
                    break;
                case Ending.SwitchHands:
                    var other = hands.EnumerateHands(user).First(h => h != hands.GetActiveHand(user));
                    Assert.That(hands.TrySetActiveHand(user, other.Name), Is.True);
                    break;
                case Ending.Stun:
                    Assert.That(stun.TryStun(user, TimeSpan.FromSeconds(5), true), Is.True);
                    break;
                case Ending.Pull:
                    var puller = entMan.SpawnAttachedTo(Wielder, map.GridCoords);
                    Assert.That(pulling.TryStartPull(puller, user), Is.True);
                    Assert.That(IsOn(), Is.False, "being pulled left the scope on");
                    PressButton();
                    break;
            }

            Assert.That(IsOn(), Is.False, "the scope is still on");
            Assert.That(eye.PvsScale, Is.EqualTo(plain), "switched off: still wider");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Four hands can wield two scoped guns, but only one scope is on.</summary>
    [Test]
    public async Task OneScopeAtATime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var actions = entMan.System<SharedActionsSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var stun = entMan.System<SharedStunSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var wield = entMan.System<SharedWieldableSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo(Wielder, map.GridCoords);
            hands.AddHand(user, "third", HandLocation.Middle);
            hands.AddHand(user, "fourth", HandLocation.Middle);

            EntityUid WieldInEmptyHand(string gunId)
            {
                var gun = entMan.SpawnAttachedTo(gunId, map.GridCoords);
                hands.TrySetActiveHand(user, hands.EnumerateHands(user).First(h => h.IsEmpty).Name);
                Assert.That(hands.TryPickup(user, gun), Is.True);
                Assert.That(wield.TryWield(gun, entMan.GetComponent<WieldableComponent>(gun), user), Is.True);
                return gun;
            }

            void PressButton(EntityUid gun)
            {
                var (id, action) = actions.GetActions(user).Single(a => a.Comp.Container == gun
                    && entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == Button);
                actions.PerformAction(user, null, id, action, action.BaseEvent, timing.CurTime, false);
            }

            bool IsOn(EntityUid gun) => entMan.GetComponent<WGScopeToggleComponent>(gun).On;

            var first = WieldInEmptyHand("WeaponRifleLeeEnfield");
            var second = WieldInEmptyHand("WeaponLMGRatel");
            Assert.That(entMan.GetComponent<WieldableComponent>(first).Wielded, Is.True, "Precondition: both guns are wielded.");

            PressButton(first);
            Assert.That(IsOn(first), Is.True, "the first scope did not switch on");
            PressButton(second);
            Assert.That(IsOn(second), Is.True, "the second scope did not switch on");
            Assert.That(IsOn(first), Is.False, "both scopes are on");

            Assert.That(wield.TryUnwield(first, entMan.GetComponent<WieldableComponent>(first), user), Is.True);
            Assert.That(IsOn(second), Is.True, "unwielding the first gun switched off the second's scope");

            Assert.That(stun.TryStun(user, TimeSpan.FromSeconds(5), true), Is.True);
            Assert.That(IsOn(second), Is.False, "the stun left the scope on");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The button follows the optic on a gun already in hand.</summary>
    [Test]
    public async Task ButtonFollowsTheOptic()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var actions = entMan.System<SharedActionsSystem>();
        var attachments = entMan.System<ESSharedGunAttachmentsSystem>();
        var containers = entMan.System<SharedContainerSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo(Wielder, map.GridCoords);
            var gun = entMan.SpawnAttachedTo("WeaponLMGRatel", map.GridCoords);
            var optic = attachments.EnumerateAttachments((gun, entMan.GetComponent<ESAttachableGunComponent>(gun)))
                .Single(a => entMan.HasComponent<ESGunComponentAttachmentComponent>(a)).Owner;

            int Buttons() => actions.GetActions(user).Count(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == Button);

            Assert.That(hands.TryPickupAnyHand(user, gun), Is.True);
            Assert.That(Buttons(), Is.EqualTo(1), "picked up with an optic");

            Assert.That(containers.TryGetContainingContainer((optic, null, null), out var slot), Is.True);
            Assert.That(containers.Remove(optic, slot!), Is.True);
            Assert.That(Buttons(), Is.Zero, "the optic came off");

            Assert.That(containers.Insert(optic, slot!), Is.True);
            Assert.That(Buttons(), Is.EqualTo(1), "the optic went back on");

            Assert.That(hands.TryDrop(user, gun), Is.True);
            Assert.That(Buttons(), Is.Zero, "dropped");
        });

        await pair.CleanReturnAsync();
    }
}
