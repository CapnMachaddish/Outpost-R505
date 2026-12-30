using System.Linq;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared.Holopad;
using Content.Shared.Silicons.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cyborgs;

/// <summary>Lets an AI pick the figure a holopad shows for it. The pick lasts while it stays in its core.</summary>
public sealed partial class WGAiHologramSystem : EntitySystem
{
    /// <summary>The figures on offer. Each is an entity whose <see cref="HolographicAvatarComponent"/> is copied.</summary>
    public static readonly EntProtoId[] Figures =
    {
        "WGAiHologramStandard",
        "WGAiHologramClassic",
        "WGAiHologramScanline",
        "WGAiHologramFace",
        "WGAiHologramQueen",
        "WGAiHologramHorror",
        "WGAiHologramCarp",
    };

    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiHeldComponent, WGAiHologramActionEvent>(OnAction);
        SubscribeLocalEvent<StationAiHeldComponent, RadialSelectorSelectedMessage>(OnSelected);
    }

    private void OnAction(Entity<StationAiHeldComponent> ent, ref WGAiHologramActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var entries = new List<RadialSelectorEntry>();
        foreach (var figure in Figures)
        {
            entries.Add(new RadialSelectorEntry { Prototype = figure });
        }

        _ui.SetUiState(ent.Owner, RadialSelectorUiKey.Key, new RadialSelectorState(entries, true));
        _ui.OpenUi(ent.Owner, RadialSelectorUiKey.Key, args.Performer);
    }

    private void OnSelected(Entity<StationAiHeldComponent> ent, ref RadialSelectorSelectedMessage args)
    {
        _ui.CloseUi(ent.Owner, RadialSelectorUiKey.Key, args.Actor);

        if (args.Actor == ent.Owner)
            SetFigure(ent, args.SelectedItem);
    }

    /// <summary>Gives an AI one of the <see cref="Figures"/>. False for anything else.</summary>
    public bool SetFigure(EntityUid ai, string figure)
    {
        if (Figures.All(choice => choice.Id != figure)
            || !_proto.TryIndex<EntityPrototype>(figure, out var proto)
            || !proto.TryComp<HolographicAvatarComponent>(out var look, _factory)
            || !TryComp<HolographicAvatarComponent>(ai, out var avatar))
            return false;

        avatar.LayerData = look.LayerData;
        Dirty(ai, avatar);
        return true;
    }
}
