using Content.Shared._WG.Augments;
using Content.Shared.Actions;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.Augments;

/// <summary>Switches the HUD of <see cref="WGHudEyesComponent"/> eyes on and off.</summary>
public sealed partial class WGHudEyesSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHudEyesComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHudEyesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHudEyesComponent, WGToggleHudEyesEvent>(OnToggle);
    }

    private void OnMapInit(Entity<WGHudEyesComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        SetEnabled(ent, true);
    }

    private void OnShutdown(Entity<WGHudEyesComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetEnabled(ent, false);

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    private void OnToggle(Entity<WGHudEyesComponent> ent, ref WGToggleHudEyesEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SetEnabled(ent, !ent.Comp.Enabled);
        _audio.PlayEntity(ent.Comp.Enabled ? ent.Comp.OnSound : ent.Comp.OffSound, ent, ent);
    }

    private void SetEnabled(Entity<WGHudEyesComponent> ent, bool enabled)
    {
        if (ent.Comp.Enabled == enabled)
            return;

        ent.Comp.Enabled = enabled;
        if (enabled)
        {
            foreach (var (name, entry) in ent.Comp.Components)
            {
                if (!HasComp(ent, entry.Component.GetType()))
                    ent.Comp.Added[name] = entry;
            }

            EntityManager.AddComponents(ent, ent.Comp.Added);
        }
        else
        {
            EntityManager.RemoveComponents(ent, ent.Comp.Added);
            ent.Comp.Added.Clear();
        }

        _actions.SetToggled(ent.Comp.ActionEntity, enabled);
    }
}
