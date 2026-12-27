using Content.Shared.Atmos.Components;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Verbs;

namespace Content.Shared._WG.Construction;

/// <summary>Switches the pipe layer of <see cref="WGPipeLayerSwitchComponent"/>.</summary>
public sealed partial class WGPipeLayerSwitchSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPipeLayerSwitchComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGPipeLayerSwitchComponent, ExaminedEvent>(OnExamined);
    }

    private void OnGetVerbs(Entity<WGPipeLayerSwitchComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        var next = Next(ent.Comp.Layer);
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-pipe-layer-switch-verb", ("layer", Name(next))),
            Act = () => SetLayer(ent, next, user),
            Priority = 1,
        });
    }

    private void OnExamined(Entity<WGPipeLayerSwitchComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("wg-pipe-layer-switch-examine", ("layer", Name(ent.Comp.Layer))));
    }

    /// <summary>Sets the layer the device builds pipes on.</summary>
    public void SetLayer(Entity<WGPipeLayerSwitchComponent> ent, AtmosPipeLayer layer, EntityUid? user = null)
    {
        ent.Comp.Layer = layer;
        Dirty(ent);
        if (user != null)
            _popup.PopupClient(Loc.GetString("wg-pipe-layer-switch-popup", ("layer", Name(layer))), ent, user);
    }

    private static AtmosPipeLayer Next(AtmosPipeLayer layer)
    {
        return layer switch
        {
            AtmosPipeLayer.Primary => AtmosPipeLayer.Secondary,
            AtmosPipeLayer.Secondary => AtmosPipeLayer.Tertiary,
            _ => AtmosPipeLayer.Primary,
        };
    }

    private string Name(AtmosPipeLayer layer)
    {
        return Loc.GetString("atmos-pipe-layers-component-layer-" + layer.ToString().ToLowerInvariant());
    }
}
