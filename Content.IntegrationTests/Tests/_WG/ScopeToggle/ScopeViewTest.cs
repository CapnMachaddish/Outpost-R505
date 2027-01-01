using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.ScopeToggle;
using Content.Client.Movement.Components;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.ScopeToggle;

/// <summary>How the holder's view moves when a scope goes on and off.</summary>
[TestFixture]
[TestOf(typeof(WGScopeViewSystem))]
public sealed class ScopeViewTest
{
    private const string Button = "WGActionToggleScope";
    private const int Ticks = 30;

    /// <summary>The view moves to the cursor and back without a jump, slowing as it arrives.</summary>
    [Test]
    public async Task ViewSlowsAsItArrives()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var actions = entMan.System<SharedActionsSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var wield = entMan.System<SharedWieldableSystem>();

        EntityUid user = default;
        EntityUid gun = default;

        void PressButton()
        {
            var (id, action) = actions.GetActions(user).Single(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == Button);
            actions.PerformAction(user, null, id, action, action.BaseEvent, timing.CurTime, false);
        }

        await server.WaitAssertion(() =>
        {
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            gun = entMan.SpawnAttachedTo("WeaponRifleLeeEnfield", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            Assert.That(hands.TryPickupAnyHand(user, gun), Is.True);
            Assert.That(wield.TryWield(gun, entMan.GetComponent<WieldableComponent>(gun), user), Is.True);
        });
        await pair.RunTicksSync(10);

        var cursor = new Vector2(3f, 0f);
        EyeComponent eye = default!;
        await client.WaitPost(() =>
        {
            eye = client.EntMan.GetComponent<EyeComponent>(client.EntMan.GetEntity(entMan.GetNetEntity(user)));
            var clientGun = client.EntMan.GetEntity(entMan.GetNetEntity(gun));
            client.EntMan.EnsureComponent<EyeCursorOffsetComponent>(clientGun).CurrentPosition = cursor;
        });

        async Task AssertSmoothMove(Vector2 from, Vector2 to)
        {
            Assert.That(eye.Offset, Is.EqualTo(from), $"to {to}: started from the wrong place");
            await server.WaitPost(PressButton);

            var left = new List<float> { Vector2.Distance(from, to) };
            for (var i = 0; i < Ticks; i++)
            {
                await pair.RunTicksSync(1);
                left.Add(Vector2.Distance(eye.Offset, to));
            }

            var steps = left.Zip(left.Skip(1), (before, after) => before - after).SkipWhile(step => step == 0f).ToArray();
            Assert.That(left[^1], Is.Zero, $"to {to}: did not arrive");
            Assert.That(steps[0], Is.LessThan(left[0] / 2f), $"to {to}: jumped");
            Assert.That(steps, Is.Ordered.Descending, $"to {to}: did not slow down");
        }

        await AssertSmoothMove(Vector2.Zero, cursor);
        await AssertSmoothMove(cursor, Vector2.Zero);

        await pair.CleanReturnAsync();
    }
}
