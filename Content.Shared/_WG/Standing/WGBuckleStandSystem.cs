using Content.Shared._White.Standing;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;

namespace Content.Shared._WG.Standing;

/// <summary>
/// Buckling a body that is getting up calls the get-up off. Finishing it would stand the body up, and standing up
/// unbuckles it, so a patient laid in a bed mid get-up climbed straight back out.
/// </summary>
public sealed partial class WGBuckleStandSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private readonly List<ushort> _cancel = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LayingDownComponent, BuckledEvent>(OnBuckled);
    }

    private void OnBuckled(Entity<LayingDownComponent> ent, ref BuckledEvent args)
    {
        if (!TryComp<DoAfterComponent>(ent, out var doAfters))
            return;

        _cancel.Clear();
        foreach (var doAfter in doAfters.DoAfters.Values)
        {
            if (doAfter.Args.Event is StandingUpDoAfterEvent && !doAfter.Cancelled && !doAfter.Completed)
                _cancel.Add(doAfter.Index);
        }

        foreach (var index in _cancel)
        {
            _doAfter.Cancel(ent, index, doAfters);
        }
    }
}
