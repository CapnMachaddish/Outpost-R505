#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.RaceSlime;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Synthetics;
using Content.Server.Atmos.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceSynth;

/// <summary>What the Synth fittings tests share: a Synth on an aired map with a full cell.</summary>
public abstract class SynthGameTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    protected TestMapData Map = default!;
    protected EntityUid Synth;

    /// <summary>The mob the tests are run on.</summary>
    protected virtual string Species => "MobSynth";

    protected SharedBodySystem Bodies => SEntMan.System<SharedBodySystem>();
    protected BatterySystem Batteries => SEntMan.System<BatterySystem>();
    protected int HandCount => SEntMan.GetComponent<HandsComponent>(Synth).Count;

    /// <summary>Spawns the Synth and waits for its starting cell to be seated.</summary>
    protected async Task Arrive()
    {
        Map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            SlimeTestKit.LayFloor(SEntMan, Map);
            Synth = Here(Species);
            // A grid this size has no air of its own.
            SEntMan.RemoveComponent<BarotraumaComponent>(Synth);
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() => SetCell(1f));
    }

    /// <summary>Spawns something where the Synth stands.</summary>
    protected EntityUid Here(string prototype) => Beside(prototype, 0f);

    /// <summary>Spawns something on another tile, for what is solid and would push the Synth away.</summary>
    protected EntityUid Beside(string prototype, float x = 1f) =>
        SEntMan.SpawnAttachedTo(prototype, Map.GridCoords.Offset(new Vector2(0.5f + x, 0.5f)));

    protected EntityUid Torso(EntityUid body) => Bodies.GetBodyChildrenOfType(body, BodyPartType.Torso).First().Id;

    protected EntityUid Organ(EntityUid body, string slot) =>
        Bodies.GetBodyOrgans(body).First(organ => organ.Component.SlotId == slot).Id;

    protected Entity<BatteryComponent> Cell()
    {
        Assert.That(SEntMan.System<WGChassisPanelSystem>().TryGetCell(Synth, out var cell), Is.True, "the body has no cell.");
        return cell!.Value;
    }

    protected void SetCell(float share) => Batteries.SetCharge(Cell().Owner, Cell().Comp.MaxCharge * share);

    protected float Charge(EntityUid battery) => SEntMan.GetComponent<BatteryComponent>(battery).CurrentCharge;

    protected void SetBay(bool open) => SEntMan.System<WGChassisBaySystem>()
        .SetBay((Synth, SEntMan.GetComponent<WGChassisComponent>(Synth)), open);
}
