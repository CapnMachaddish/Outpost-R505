using Content.Client.Overlays;
using Content.Shared._WG.Companies;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.PDA;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Utility;

namespace Content.Client._WG.Companies;

/// <summary>Draws the company rank icon of the ID a body carries beside its HUD job icon.</summary>
public sealed partial class WGCompanyRankHudSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private WGCompanyClientSystem _companies = default!;

    /// <summary>A job icon's width and a gap, in pixels: how far right of it the rank icon goes.</summary>
    private const int BesideJob = 9;

    private readonly Dictionary<(ResPath, JobIconPrototype), StatusIconData> _icons = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCompanyRankHudComponent, GetStatusIconsEvent>(OnGetStatusIcons, after: new[] { typeof(ShowJobIconsSystem) });
    }

    private void OnGetStatusIcons(Entity<WGCompanyRankHudComponent> body, ref GetStatusIconsEvent args)
    {
        var index = args.StatusIcons.FindIndex(icon => icon is JobIconPrototype);
        if (index < 0 || RankIcon(body) is not { } rank || _companies.GetRankIconPath(rank) is not { } path)
            return;
        var job = (JobIconPrototype) args.StatusIcons[index];
        if (!_icons.TryGetValue((path, job), out var icon))
        {
            // The same row as the job icon and shown when it is. On the Mod layer it takes no slot in the icon column.
            icon = new StatusIconData
            {
                Icon = new SpriteSpecifier.Rsi(path, WGCompanyClientSystem.IconState), Priority = job.Priority, VisibleToGhosts = job.VisibleToGhosts,
                HideInContainer = job.HideInContainer, HideOnStealth = job.HideOnStealth, ShowTo = job.ShowTo,
                LocationPreference = job.LocationPreference, Layer = StatusIconLayer.Mod, Offset = job.Offset, IsShaded = job.IsShaded,
                WgOffsetX = BesideJob,
            };
            _icons[(path, job)] = icon;
        }
        // Right after the job icon with the same priority, so it is drawn while that row is the last one filled.
        args.StatusIcons.Insert(index + 1, icon);
    }

    /// <summary>The rank of the company ID the body wears, directly or in a PDA.</summary>
    private int? RankIcon(EntityUid body)
    {
        if (!_accessReader.FindAccessItemsInventory(body, out var items))
            return null;
        foreach (var item in items)
        {
            var card = HasComp<IdCardComponent>(item) ? item
                : TryComp<PdaComponent>(item, out var pda) && pda.ContainedId is { } contained ? contained : (EntityUid?) null;
            if (card == null)
                continue;
            return TryComp<WGCompanyRankIconComponent>(card, out var rank) ? rank.RankId : null;
        }
        return null;
    }
}
