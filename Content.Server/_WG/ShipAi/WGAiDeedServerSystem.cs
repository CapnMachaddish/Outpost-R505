using Content.Server._WG.Cyborgs;
using Content.Server.Administration.Logs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Access.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShipAi;

/// <summary>
/// Makes the deed card of a ship its own AI bought and keeps it in the AI's core. It is made once, isn't saved with a ship,
/// can't be copied in there and leaves the core only when the core is lost. From then on it is a deed card like any other.
/// </summary>
public sealed partial class WGAiDeedServerSystem : EntitySystem
{
    private static readonly EntProtoId Card = "WGAiDeedCard";
    private static readonly ProtoId<JobPrototype> RecordJob = WGShipAiRules.Job;

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;
    [Dependency] private WGBorgIdCardServerSystem _records = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAiDeedCoreComponent, EntityTerminatingEvent>(OnCoreTerminating);
        SubscribeLocalEvent<WGAiDeedCoreComponent, UnanchorAttemptEvent>(OnUnanchorAttempt);
        SubscribeLocalEvent<AiRemoteControllerComponent, GetAdditionalAccessEvent>(OnGetAdditionalAccess);
    }

    /// <summary>A core with a deed in it can't be carried off: destroying it is the only way to the card.</summary>
    private void OnUnanchorAttempt(Entity<WGAiDeedCoreComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (args.Cancelled || !_deeds.TryGetStored(ent, out _))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-ship-ai-core-fixed"), ent, args.User);
    }

    /// <summary>Whether a ship's deed is on a card kept in an AI's core. A records console copies no deed while it is.</summary>
    public bool IsKept(EntityUid ship)
    {
        var cards = AllEntityQuery<WGAiDeedCardComponent, ShuttleDeedComponent>();
        while (cards.MoveNext(out var card, out _, out var deed))
        {
            if (deed.ShuttleUid == ship && _container.TryGetContainingContainer(card, out var container) && container.ID == WGAiDeedSystem.ContainerId)
                return true;
        }

        return false;
    }

    /// <summary>A cyborg opens the doors of the ship its AI owns, before it has a card of its own out.</summary>
    private void OnGetAdditionalAccess(Entity<AiRemoteControllerComponent> ent, ref GetAdditionalAccessEvent args)
    {
        if (ent.Comp.AiHolder is { } ai && _deeds.TryGetCard(ai, out var card))
            args.Entities.Add(card);
    }

    /// <summary>
    /// A core that is destroyed or deleted leaves the card where it stood. A core that goes with its ship
    /// takes the card along: there is nothing left for it to own.
    /// </summary>
    private void OnCoreTerminating(Entity<WGAiDeedCoreComponent> ent, ref EntityTerminatingEvent args)
    {
        var xform = Transform(ent);
        if (xform.MapUid is not { } map || TerminatingOrDeleted(map) || TerminatingOrDeleted(xform.ParentUid) ||
            !_deeds.TryGetStored(ent, out var stored) || CompOrNull<ShuttleDeedComponent>(stored)?.ShuttleUid is not { } ship ||
            TerminatingOrDeleted(ship))
            return;

        if (_container.TryGetContainer(ent, WGAiDeedSystem.ContainerId, out var container) &&
            _container.Remove(stored, container, force: true, destination: xform.Coordinates))
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):core} was lost and dropped {ToPrettyString(stored):card}, the deed of {ToPrettyString(ship):grid}");
    }

    /// <summary>The cyborg being driven by the AI whose core this card is kept in, if it is out in one.</summary>
    public EntityUid? DrivenCyborg(EntityUid card)
    {
        return _container.TryGetContainingContainer(card, out var container) && container.ID == WGAiDeedSystem.ContainerId &&
               _stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(container.Owner, null), out var ai) &&
               _stationAi.WGBodyOf(ai) is var body && body != ai
            ? body
            : null;
    }

    /// <summary>
    /// The card for an AI's core, made the first time. It has a crew record of its own, the key the ship's lock knows it by.
    /// False for anyone who isn't an AI in a core.
    /// </summary>
    public bool TryIssue(EntityUid ai, out EntityUid card)
    {
        card = default;
        if (!_deeds.TryGetCore(ai, out var core))
            return false;

        if (_deeds.TryGetStored(core, out card))
            return true;

        _container.EnsureContainer<Container>(core, WGAiDeedSystem.ContainerId);
        if (!TrySpawnInContainer(Card, core, WGAiDeedSystem.ContainerId, out var made))
            return false;

        card = made.Value;
        EnsureComp<WGAiDeedCoreComponent>(core);
        _records.EnsureRecord(ai, card, RecordJob);
        return true;
    }
}
