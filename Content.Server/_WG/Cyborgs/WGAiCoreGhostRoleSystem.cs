using Content.Server._WG.CoreUpload;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.ShipAi;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Preferences.Managers;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Clothing;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.NameIdentifier;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Reopens the ghost role of an AI core whose player ghosted, unless its owner closed the core, and names a player who
/// takes one after the cyborg name in their character's loadout, since the Station AI job and its loadout are hidden
/// from the editor.
/// </summary>
public sealed partial class WGAiCoreGhostRoleSystem : EntitySystem
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);
    private static readonly string AiLoadout = LoadoutSystem.GetJobPrototype("Borg");

    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private WGBorgRadioKeysServerSystem _radioKeys = default!;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationAiHeldComponent, MindAddedMessage>(OnMindAdded);
    }

    private void OnMindAdded(EntityUid uid, StationAiHeldComponent component, MindAddedMessage args)
    {
        // A machine person visiting the core keeps their own character name (WGAiNameSystem).
        if (TryComp<WGCoreMindComponent>(uid, out var visit) && visit.Mind == args.Mind.Owner)
            return;

        // A ship's own AI was named as it woke, before its player's mind came to it.
        if (HasComp<WGShipAiBrainComponent>(uid))
        {
            args.Mind.Comp.CharacterName = Name(uid);
            Dirty(args.Mind);
            return;
        }

        // Only a player taking the ghost role; an AI coming back from a borg finds the role already gone.
        if (!HasComp<GhostRoleComponent>(uid) || args.Mind.Comp.UserId is not { } userId)
            return;

        if (!NameAfterPlayer(uid, _prefs.GetPreferencesOrNull(userId)?.SelectedCharacter as HumanoidCharacterProfile))
            return;

        args.Mind.Comp.CharacterName = Name(uid);
        Dirty(args.Mind);

        // The core copies the brain's name only when the brain goes in.
        if (_stationAi.TryGetCore(uid, out var core))
            _metaData.SetEntityName(core.Owner, Name(uid));
    }

    /// <summary>
    /// Gives an AI the cyborg name from a character's loadout, with the AI's own number after it as cyborgs have. False,
    /// and the AI keeps its name, if the character has none.
    /// </summary>
    public bool NameAfterPlayer(EntityUid ai, HumanoidCharacterProfile? profile)
    {
        if (profile == null
            || !profile.Loadouts.TryGetValue(AiLoadout, out var loadout)
            || string.IsNullOrWhiteSpace(loadout.EntityName)
            || !_proto.TryIndex<RoleLoadoutPrototype>(AiLoadout, out var role)
            || !role.CanCustomizeName)
            return false;

        var name = loadout.EntityName.Trim();
        if (TryComp<NameIdentifierComponent>(ai, out var identifier) && !string.IsNullOrEmpty(identifier.FullIdentifier))
            name = $"{name} {identifier.FullIdentifier}";

        _metaData.SetEntityName(ai, name);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;

        var abandoned = new List<EntityUid>();
        var suppressed = new List<EntityUid>();
        var departed = new List<EntityUid>();
        var query = EntityQueryEnumerator<StationAiHeldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            // An NPC hull's core offers no role: an empty one stays shut, and one rebuilt by a repair loses its role again.
            // Nor does a core its ship's owner closed.
            if (xform.GridUid is { } grid && HasComp<WGNoGhostRolesComponent>(grid)
                || HasComp<WGAiCoreClosedComponent>(xform.ParentUid))
            {
                if (HasComp<GhostRoleComponent>(uid) && !_mind.TryGetMind(uid, out _, out _))
                    suppressed.Add(uid);
                if (!_mind.TryGetMind(uid, out _, out _) && !IsInBorg(uid))
                    departed.Add(uid);
                continue;
            }

            if (!HasComp<GhostRoleComponent>(uid)
                && !_mind.TryGetMind(uid, out _, out _)
                && _stationAi.TryGetCore(uid, out _)
                && !HasComp<WGAiCoreReservedComponent>(uid)
                && !IsInBorg(uid))
                abandoned.Add(uid);
        }

        foreach (var uid in abandoned)
            Reopen(uid);

        foreach (var uid in departed)
            ReleaseBorgs(uid);

        foreach (var uid in suppressed)
        {
            RemComp<GhostTakeoverAvailableComponent>(uid);
            RemComp<GhostRoleComponent>(uid);
        }
    }

    /// <summary>Runs one check now, as the timer does.</summary>
    public void Check()
    {
        _nextCheck = TimeSpan.Zero;
        Update(0f);
    }

    /// <summary>
    /// Keeps these waiting brains, and no others, out of the ghost roles for the crews that want an AI. One that is let go
    /// is offered to ghosts again at once.
    /// </summary>
    public void Reserve(HashSet<EntityUid> brains)
    {
        var released = new List<EntityUid>();
        var query = AllEntityQuery<WGAiCoreReservedComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!brains.Contains(uid))
                released.Add(uid);
        }

        foreach (var uid in released)
            RemComp<WGAiCoreReservedComponent>(uid);

        foreach (var uid in brains)
        {
            if (HasComp<WGAiCoreReservedComponent>(uid))
                continue;

            AddComp<WGAiCoreReservedComponent>(uid);
            RemComp<GhostTakeoverAvailableComponent>(uid);
            RemComp<GhostRoleComponent>(uid);
        }

        if (released.Count > 0)
            Check();
    }

    /// <summary>Whether ghosts can take an AI once its player has left.</summary>
    public WGAiRoleAfter RoleAfter(EntityUid ai)
    {
        var xform = Transform(ai);
        if (Prototype(ai) is not { } proto
            || !proto.HasComp<GhostRoleComponent>(_factory)
            || !proto.HasComp<GhostTakeoverAvailableComponent>(_factory)
            || HasComp<WGAiCoreReservedComponent>(ai)
            || xform.GridUid is { } grid && HasComp<WGNoGhostRolesComponent>(grid))
            return WGAiRoleAfter.None;

        if (HasComp<WGAiCoreClosedComponent>(xform.ParentUid))
            return WGAiRoleAfter.Closed;

        return _stationAi.TryGetCore(ai, out _) ? WGAiRoleAfter.Opens : WGAiRoleAfter.OpensLater;
    }

    /// <summary>Whether this AI's mind is out controlling a borg.</summary>
    public bool IsInBorg(EntityUid ai)
    {
        var query = EntityQueryEnumerator<AiRemoteControllerComponent>();
        while (query.MoveNext(out var borg, out var remote))
        {
            if (remote.AiHolder == ai
                && remote.LinkedMind is { } linked
                && _mind.TryGetMind(borg, out var mind, out _)
                && mind == linked)
                return true;
        }

        return false;
    }

    /// <summary>Puts the brain's ghost role back from its prototype. A brain spawned without one is left alone.</summary>
    private void Reopen(EntityUid uid)
    {
        if (Prototype(uid) is not { } proto)
            return;

        var roleName = _factory.GetComponentName<GhostRoleComponent>();
        var takeoverName = _factory.GetComponentName<GhostTakeoverAvailableComponent>();
        if (!proto.Components.TryGetValue(roleName, out var role)
            || !proto.Components.TryGetValue(takeoverName, out var takeover))
            return;

        ReleaseBorgs(uid);
        EntityManager.AddComponents(uid, new ComponentRegistry
        {
            [takeoverName] = takeover,
            [roleName] = role,
        });

        Log.Info($"Reopened the ghost role of abandoned AI {ToPrettyString(uid)}");
    }

    /// <summary>
    /// Lets go of any borg an AI ghosted out of, which would otherwise hand that player's mind back to the core on
    /// shutdown.
    /// </summary>
    public void ReleaseBorgs(EntityUid uid)
    {
        var remotes = EntityQueryEnumerator<AiRemoteControllerComponent>();
        while (remotes.MoveNext(out var borg, out var remote))
        {
            if (remote.AiHolder != uid)
                continue;

            remote.AiHolder = null;
            remote.LinkedMind = null;
            _radioKeys.RestoreAfterAi(borg);
        }
    }
}

/// <summary>What becomes of an AI's ghost role once its player has left.</summary>
public enum WGAiRoleAfter : byte
{
    /// <summary>It isn't offered to ghosts.</summary>
    None,
    Opens,

    /// <summary>It opens once the core works again.</summary>
    OpensLater,

    /// <summary>The ship's owner closed the core.</summary>
    Closed,
}
