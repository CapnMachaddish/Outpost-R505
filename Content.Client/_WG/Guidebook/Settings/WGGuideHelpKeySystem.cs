using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Components;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Client.Player;
using Robust.Shared.Input.Binding;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.Settings;

/// <summary>
/// The guide help key: opens the guide for the entity under the cursor, or for the item in the active hand when
/// nothing under the cursor has one, and says so when neither does.
/// </summary>
public sealed partial class WGGuideHelpKeySystem : EntitySystem
{
    [Dependency] private GuidebookSystem _guidebook = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .Bind(WGGuidebookKeys.WGGuideHelp, new PointerInputCmdHandler(OnHelpKey, outsidePrediction: true))
            .Register<WGGuideHelpKeySystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGGuideHelpKeySystem>();
    }

    private bool OnHelpKey(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (TryGetGuides(args.EntityUid, out var guides) ||
            _player.LocalEntity is { } user && TryGetGuides(_hands.GetActiveItem(user), out guides))
        {
            _guidebook.OpenHelp(guides);
            return true;
        }

        _popup.PopupCursor(Loc.GetString("wg-guidebook-help-key-none"));
        return true;
    }

    private bool TryGetGuides(EntityUid? uid, [NotNullWhen(true)] out List<ProtoId<GuideEntryPrototype>>? guides)
    {
        guides = null;
        if (uid is not { } target || !target.IsValid() || !TryComp<GuideHelpComponent>(target, out var help) ||
            help.Guides.Count == 0)
        {
            return false;
        }

        guides = help.Guides;
        return true;
    }
}
