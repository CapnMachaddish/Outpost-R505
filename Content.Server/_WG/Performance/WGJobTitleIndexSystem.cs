using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Performance;

/// <summary>
/// Finds a job by its localised name in a map built once, instead of localising every job prototype on each lookup.
/// </summary>
public sealed partial class WGJobTitleIndexSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    private Dictionary<string, ProtoId<JobPrototype>>? _byName;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<JobPrototype>())
            _byName = null;
    }

    /// <summary>The first job, in prototype order, whose localised name is <paramref name="title"/>.</summary>
    public ProtoId<JobPrototype>? FindByLocalizedName(string? title)
    {
        if (title == null)
            return null;

        if (_byName == null)
        {
            _byName = new Dictionary<string, ProtoId<JobPrototype>>();
            foreach (var job in _proto.EnumeratePrototypes<JobPrototype>())
            {
                _byName.TryAdd(job.LocalizedName, job.ID);
            }
        }

        return _byName.TryGetValue(title, out var id) ? id : (ProtoId<JobPrototype>?) null;
    }
}
