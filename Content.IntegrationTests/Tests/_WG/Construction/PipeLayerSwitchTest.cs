#nullable enable
using System.Collections.Generic;
using Content.Shared._WG.Construction;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.RCD;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Construction;

/// <summary>A rapid piping device builds on the pipe layer it is switched to, over pipes on the tile's other layers.</summary>
[TestFixture]
[TestOf(typeof(WGPipeLayerSwitchSystem))]
public sealed class PipeLayerSwitchTest
{
    private static readonly ProtoId<RCDPrototype> Straight = "PipeStraight";
    private static readonly ProtoId<RCDPrototype> Vent = "VentGas";

    [Test]
    public async Task BuildsOnTheChosenLayer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        async Task Build(ProtoId<RCDPrototype> build, AtmosPipeLayer layer)
        {
            await server.WaitPost(() =>
            {
                var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                entMan.System<SharedGodmodeSystem>().EnableGodmode(user);
                var rpd = entMan.SpawnAttachedTo("RPD", map.GridCoords);
                var comp = entMan.GetComponent<RCDComponent>(rpd);
                // Write-protected outside RCDSystem; a player sets it from the menu.
                typeof(RCDComponent).GetProperty(nameof(RCDComponent.ProtoId))!.SetValue(comp, build);
                entMan.System<RCDSystem>().UpdateCachedPrototype(rpd, comp);
                entMan.System<WGPipeLayerSwitchSystem>()
                    .SetLayer((rpd, entMan.GetComponent<WGPipeLayerSwitchComponent>(rpd)), layer);
                entMan.EventBus.RaiseLocalEvent(rpd, new AfterInteractEvent(user, rpd, null, map.GridCoords, true));
            });
            await server.WaitRunTicks(30);
        }

        await Build(Straight, AtmosPipeLayer.Primary);
        await Build(Straight, AtmosPipeLayer.Secondary);
        // A vent has no prototype of its own for the other layers.
        await Build(Vent, AtmosPipeLayer.Tertiary);

        await server.WaitAssertion(() =>
        {
            var built = new List<AtmosPipeLayer>();
            var anchored = entMan.System<SharedMapSystem>()
                .GetAnchoredEntities(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero);
            while (anchored.MoveNext(out var uid))
            {
                if (entMan.TryGetComponent<AtmosPipeLayersComponent>(uid.Value, out var pipe))
                    built.Add(pipe.CurrentPipeLayer);
            }

            Assert.That(built, Is.EquivalentTo(new[]
            {
                AtmosPipeLayer.Primary, AtmosPipeLayer.Secondary, AtmosPipeLayer.Tertiary,
            }));
        });

        await pair.CleanReturnAsync();
    }
}
