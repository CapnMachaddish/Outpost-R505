using System.Linq;
using Content.Server.Popups;
using Content.Server.Research.Disk;
using Content.Server.Research.Systems;
using Content.Shared._WG.ResearchDisks;
using Content.Shared.Research.Components;
using Content.Shared.Storage;

namespace Content.Server._WG.ResearchDisks;

/// <inheritdoc/>
public sealed partial class WGResearchDiskCaseSystem : SharedWGResearchDiskCaseSystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ResearchSystem _research = default!;

    protected override void HandIn(Entity<ResearchServerComponent> server, Entity<StorageComponent> diskCase, EntityUid user)
    {
        var count = 0;
        var points = 0;
        foreach (var item in diskCase.Comp.Container.ContainedEntities.ToArray())
        {
            if (!TryComp<ResearchDiskComponent>(item, out var disk))
                continue;

            count++;
            points += disk.Points;
            // Deleted at once, so a second click in the same tick can't count it again.
            Del(item);
        }

        if (count == 0)
            return;

        _research.ModifyServerPoints(server, points, server.Comp);
        _popup.PopupEntity(Loc.GetString("wg-research-disk-case-inserted", ("count", count), ("points", points)), server, user);
    }
}
