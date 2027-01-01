using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Wolfmed.Consciousness;

/// <summary>
/// A Downed body can't walk or crawl out of a grab (the marked line in <c>PullingSystem.OnPullableMoveInput</c>).
/// Resist (the Pulled alert, or its key) starts a struggle instead, which breaks the grip at the end only some of
/// the time. A puller with <see cref="WolfmedInescapableGripComponent"/> can't be struggled against at all.
/// </summary>
public sealed partial class WolfmedGrabResistSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedDownedComponent, StopBeingPulledAlertEvent>(OnResist, before: new[] { typeof(PullingSystem) });
        SubscribeLocalEvent<WolfmedDownedComponent, WolfmedGrabResistDoAfterEvent>(OnStruggleDone);
    }

    private void OnResist(Entity<WolfmedDownedComponent> ent, ref StopBeingPulledAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_blocker.CanConsciouslyPerformAction(ent) ||
            !TryComp(ent, out PullableComponent? pullable) || pullable.Puller is not { } puller)
            return;

        if (HasComp<WolfmedInescapableGripComponent>(puller))
        {
            _popup.PopupClient(Loc.GetString("wolfmed-grab-resist-held", ("puller", Identity.Entity(puller, EntityManager))),
                ent, ent, PopupType.SmallCaution);
            return;
        }

        var seconds = _config.GetCVar(WolfmedCVars.GrabResistSeconds);
        seconds *= EntityManager.System<Content.Shared._WG.CharacterSize.SharedCharacterSizeSystem>().LoadRatio(ent, puller);
        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            ent,
            TimeSpan.FromSeconds(seconds),
            new WolfmedGrabResistDoAfterEvent(),
            ent,
            puller)
        {
            BreakOnMove = false,
            BreakOnDamage = true,
            NeedHand = false,
            RequireCanInteract = false,
            DistanceThreshold = null,
        });

        if (!started)
            return;

        _popup.PopupPredicted(Loc.GetString("wolfmed-grab-resist-self", ("puller", Identity.Entity(puller, EntityManager))),
            Loc.GetString("wolfmed-grab-resist-others",
                ("user", Identity.Entity(ent, EntityManager)), ("puller", Identity.Entity(puller, EntityManager))),
            ent, ent, PopupType.SmallCaution);
    }

    private void OnStruggleDone(Entity<WolfmedDownedComponent> ent, ref WolfmedGrabResistDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !_net.IsServer)
            return;

        args.Handled = true;
        // The struggle was against its target; a different grip since then is a new fight.
        if (!TryComp(ent, out PullableComponent? pullable) || pullable.Puller is not { } puller || puller != args.Target)
            return;

        if (!_random.Prob(Math.Clamp(_config.GetCVar(WolfmedCVars.GrabResistChance), 0f, 1f)))
        {
            _popup.PopupEntity(Loc.GetString("wolfmed-grab-resist-fail"), ent, ent, PopupType.SmallCaution);
            return;
        }

        // No user: a Downed body fails the interaction check a self-release makes.
        if (_pulling.TryStopPull(ent, pullable))
        {
            _popup.PopupEntity(Loc.GetString("wolfmed-grab-resist-free",
                ("user", Identity.Entity(ent, EntityManager)), ("puller", Identity.Entity(puller, EntityManager))),
                ent, PopupType.Small);
        }
    }
}

/// <summary>A Downed body struggling against whoever is pulling it.</summary>
[Serializable, NetSerializable]
public sealed partial class WolfmedGrabResistDoAfterEvent : SimpleDoAfterEvent;
