using Content.Client.Labels.UI;
using Content.Shared._WG.SavedLabels;
using Content.Shared.Labels;
using Robust.Client.GameObjects;

namespace Content.Client._WG.SavedLabels;

/// <summary>Refreshes an open hand labeler when its saved labels change.</summary>
public sealed partial class WGSavedLabelsUiSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSavedLabelsComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGSavedLabelsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_ui.TryGetOpenUi(ent.Owner, HandLabelerUiKey.Key, out var bui) && bui is HandLabelerBoundUserInterface labeler)
            labeler.WgReloadSaved();
    }
}
