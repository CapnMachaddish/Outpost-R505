using System.Diagnostics.CodeAnalysis;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceHuman.Jobs;

/// <summary>Tells which kind of job a timed action is. One that no kind lists is not a job.</summary>
public sealed partial class WGJobKindSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly Dictionary<string, WGJobKindPrototype> _kinds = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadKinds();
    }

    /// <summary>The kind of job the action is, looking inside a tool's wrapper. Work on a door or a gun is never one.</summary>
    public bool TryGetKind(DoAfterArgs args, [NotNullWhen(true)] out WGJobKindPrototype? kind)
    {
        kind = null;
        if (HasComp<DoorComponent>(args.Target) || HasComp<GunComponent>(args.Target))
            return false;

        var ev = args.Event is SharedToolSystem.ToolDoAfterEvent tool ? tool.WrappedEvent : args.Event;
        return _kinds.TryGetValue(ev.GetType().Name, out kind);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGJobKindPrototype>())
            LoadKinds();
    }

    private void LoadKinds()
    {
        _kinds.Clear();
        foreach (var kind in _prototypes.EnumeratePrototypes<WGJobKindPrototype>())
        {
            foreach (var name in kind.Events)
            {
                _kinds[name] = kind;
            }
        }
    }
}
