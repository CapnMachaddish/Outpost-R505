using Content.Client._WG.LoreBook;
using Content.Shared._WG.RaceSkrell.Study;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceSkrell.Study;

/// <summary>Opens the lore book where a historian's close look points.</summary>
public sealed partial class WGStudyLoreSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGOpenLoreEvent>(OnOpenLore);
    }

    private void OnOpenLore(WGOpenLoreEvent args)
    {
        if (_prototypes.HasIndex<GuideEntryPrototype>(args.Entry))
            _ui.GetUIController<WGLoreBookUIController>().Open(args.Entry);
    }
}
