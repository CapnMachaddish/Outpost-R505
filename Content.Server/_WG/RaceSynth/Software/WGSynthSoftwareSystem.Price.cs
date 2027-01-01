using System.Linq;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared._HL.Silicons.Synths.Battery;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Synthetics;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>What programs cost: charge in a chassis, food in a body of flesh, and nothing at all while none runs.</summary>
public sealed partial class WGSynthSoftwareSystem
{
    /// <summary>How often a body of flesh pays. The first is due at once, so closing in time saves nothing.</summary>
    private static readonly TimeSpan MealTime = TimeSpan.FromSeconds(10);

    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private readonly List<EntityUid> _starved = new();

    /// <summary>Why a body can't run a program, in a sentence and as a word or two for its row. Null when it can.</summary>
    private (LocId Reason, LocId Label)? Refusal(EntityUid body, WGSynthProgramPrototype program)
    {
        if (HasComp<WGChassisComponent>(body))
            return null;

        if (program.Chassis)
            return ("wg-software-needs-chassis", "wg-software-ui-needs-chassis");

        if (!program.Draws)
            return null;

        if (!TryComp<HungerComponent>(body, out var hunger))
            return ("wg-software-needs-food", "wg-software-ui-needs-food");

        return Starves(body, hunger) ? ("wg-software-starving", "wg-software-ui-starving") : null;
    }

    private bool Starves(EntityUid body, HungerComponent hunger)
    {
        return _hunger.IsHungerBelowState(body, HungerThreshold.Peckish, comp: hunger);
    }

    /// <summary>Each running program adds to the draw; Brownout then takes most of the whole off while the body is still.</summary>
    private void RefreshDraw(EntityUid body, Entity<WGSynthCoreComponent> core)
    {
        var running = core.Comp.Active.Count(program => _prototypes.Index(program).Draws);
        var share = 1f + core.Comp.ProgramDraw * running;
        if (TryComp<WGBrownoutComponent>(body, out var brownout) && brownout.Still)
            share *= brownout.Share;

        SetPrice(body, share, HasComp<WGChassisComponent>(body) ? 0f : core.Comp.ProgramAppetite * running);
    }

    /// <summary>The same for a body whose core isn't at hand.</summary>
    public void RefreshDraw(EntityUid body)
    {
        if (TryComp(body, out WGSynthMemoryComponent? memory) && TryGetCore((body, memory), out var core))
            RefreshDraw(body, core);
    }

    /// <summary>A Synth and an IPC each have a component of their own for the draw. Flesh pays by the meal.</summary>
    private void SetPrice(EntityUid body, float draw, float appetite)
    {
        if (TryComp<SynthBatteryComponent>(body, out var battery))
            battery.WgDrawShare = draw;

        if (TryComp<SiliconComponent>(body, out var silicon))
            silicon.WgDrawShare = draw;

        if (appetite <= 0f)
        {
            RemComp<WGProgramAppetiteComponent>(body);
            return;
        }

        EnsureComp<WGProgramAppetiteComponent>(body).Share = appetite;
    }

    /// <summary>Takes what the programs of each body of flesh cost, and closes them on one that starves.</summary>
    private void UpdateAppetites()
    {
        _starved.Clear();
        var query = EntityQueryEnumerator<WGProgramAppetiteComponent>();
        while (query.MoveNext(out var uid, out var appetite))
        {
            if (_timing.CurTime < appetite.NextMeal)
                continue;

            appetite.NextMeal = _timing.CurTime + MealTime;
            if (_mobState.IsDead(uid))
                continue;

            if (TryComp<HungerComponent>(uid, out var hunger))
                _hunger.ModifyHunger(uid, -hunger.ActualDecayRate * appetite.Share * (float) MealTime.TotalSeconds, hunger);

            if (hunger == null || Starves(uid, hunger))
                _starved.Add(uid);
        }

        foreach (var uid in _starved)
        {
            if (!TryComp(uid, out WGSynthMemoryComponent? memory) || !TryGetCore((uid, memory), out var core))
                continue;

            CloseAll((uid, memory), core);
            _ready.Tell(uid, "wg-software-starved");
        }
    }
}
