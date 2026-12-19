#nullable enable
using System.Numerics;
using Content.Server.Holopad;
using Content.Server.Power.Components;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Holopad;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A client reports its typing only when it changes, so a hologram made while someone types has to start with it.</summary>
[TestFixture]
[TestOf(typeof(HolopadSystem))]
public sealed class WGHologramTypingTest
{
    [Test]
    public async Task ANewHologramTypesLikeItsUser()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 4; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            EntityUid Spawn(string proto, int x) =>
                entMan.SpawnAttachedTo(proto, new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, 0.5f)));
            EntityUid Pad(int x)
            {
                var pad = Spawn("Holopad", x);
                entMan.GetComponent<ApcPowerReceiverComponent>(pad).Powered = true;
                return pad;
            }

            var appearance = entMan.System<SharedAppearanceSystem>();
            EntityUid User(int x, TypingIndicatorState typing)
            {
                var user = Spawn("MobHuman", x);
                entMan.EnsureComponent<AppearanceComponent>(user);
                appearance.SetData(user, TypingIndicatorVisuals.State, typing);
                return user;
            }

            var calling = Pad(0);
            var answering = Pad(3);
            var caller = User(1, TypingIndicatorState.Typing);
            var answerer = User(2, TypingIndicatorState.Idle);

            entMan.EventBus.RaiseLocalEvent(calling, new HolopadStartNewCallMessage(entMan.GetNetEntity(answering)) { Actor = caller });
            Assert.That(entMan.GetComponent<HolopadComponent>(answering).Hologram, Is.Null, "Precondition: it only rings.");
            entMan.EventBus.RaiseLocalEvent(answering, new HolopadAnswerCallMessage { Actor = answerer });

            TypingIndicatorState Shown(EntityUid pad)
            {
                var hologram = entMan.GetComponent<HolopadComponent>(pad).Hologram;
                Assert.That(hologram, Is.Not.Null, "The call made no hologram.");
                appearance.TryGetData<TypingIndicatorState>(hologram!.Value.Owner, TypingIndicatorVisuals.State, out var shown);
                return shown;
            }

            Assert.That(Shown(answering), Is.EqualTo(TypingIndicatorState.Typing), "The caller's hologram doesn't show them typing.");
            Assert.That(Shown(calling), Is.EqualTo(TypingIndicatorState.Idle), "The answerer's hologram doesn't show their open chat.");
        });

        await pair.CleanReturnAsync();
    }
}
