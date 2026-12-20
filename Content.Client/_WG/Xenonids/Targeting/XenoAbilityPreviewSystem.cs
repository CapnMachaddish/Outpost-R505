using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._WG.Xenonids.AcidMine;
using Content.Shared._WG.Xenonids.DeployTraps;
using Content.Shared.Actions;
using Content.Shared.Interaction.Events;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<XenoDeployTrapsComponent, AttackAttemptEvent>(OnSapperAttack);
        _overlay.AddOverlay(new XenoAbilityPreviewOverlay(EntityManager));
    }

    /// <summary>Melee polls the use key even when the action controller has consumed the click.</summary>
    private void OnSapperAttack(Entity<XenoDeployTrapsComponent> xeno, ref AttackAttemptEvent args)
    {
        if (args.Weapon != null && xeno.Owner == _player.LocalEntity &&
            _ui.GetUIController<ActionUIController>().SelectingTargetFor is { } action &&
            TryComp<WorldTargetActionComponent>(action, out var target) &&
            target.Event is XenoDeployTrapsActionEvent or XenoAcidMineActionEvent)
            args.Cancel();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<XenoAbilityPreviewOverlay>();
    }
}
