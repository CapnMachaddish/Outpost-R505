using Content.Server.Damage.Systems;
using Content.Shared._Mono;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared.Damage.Components;

namespace Content.Server._WG.StationProtection;

/// <summary>
/// Gives and takes the protection of a station with GridGodMode or GridRaider. A part has it while it is on that station's
/// grid. Protection a part has from anything else is left alone.
/// </summary>
public sealed partial class WGStationProtectionSystem : EntitySystem
{
    [Dependency] private GodmodeSystem _godmode = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGStationProtectedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGStationProtectedComponent, MetaFlagRemoveAttemptEvent>(OnFlagRemoveAttempt);
        SubscribeLocalEvent<WGStationProtectedComponent, GridUidChangedEvent>(OnGridChanged);
    }

    /// <summary>Makes a part of a GridGodMode station undamageable; false if it already is, or isn't on one.</summary>
    public bool GiveGodmode(EntityUid part)
    {
        if (HasComp<GodmodeComponent>(part) || !HasComp<GridGodModeComponent>(Transform(part).GridUid))
            return false;

        _godmode.EnableGodmode(part);
        var mark = EnsureComp<WGStationProtectedComponent>(part);
        mark.Given |= WGStationProtection.Godmode;
        mark.Godmode = Comp<GodmodeComponent>(part);
        return true;
    }

    /// <summary>Keeps a part of a GridRaider station from being hacked or taken apart.</summary>
    public void GiveHardening(EntityUid part, bool noHack, bool noDeconstruct)
    {
        if (!HasComp<GridRaiderComponent>(Transform(part).GridUid))
            return;

        var given = WGStationProtection.None;
        if (noHack && !HasComp<NoHackComponent>(part))
        {
            AddComp<NoHackComponent>(part);
            given |= WGStationProtection.NoHack;
        }

        if (noDeconstruct && !HasComp<NoDeconstructComponent>(part))
        {
            AddComp<NoDeconstructComponent>(part);
            given |= WGStationProtection.NoDeconstruct;
        }

        if (given != WGStationProtection.None)
            EnsureComp<WGStationProtectedComponent>(part).Given |= given;
    }

    /// <summary>Takes back the godmode a station gave a part, unless it has been replaced since.</summary>
    public void TakeGodmode(EntityUid part)
    {
        if (!TryComp<WGStationProtectedComponent>(part, out var mark) || (mark.Given & WGStationProtection.Godmode) == 0)
            return;

        mark.Given &= ~WGStationProtection.Godmode;
        if (TryComp<GodmodeComponent>(part, out var godmode) && (mark.Godmode == null || mark.Godmode == godmode))
            _godmode.DisableGodmode(part, godmode);

        mark.Godmode = null;
    }

    private void OnStartup(Entity<WGStationProtectedComponent> ent, ref ComponentStartup args)
    {
        // Without the flag the engine raises no GridUidChangedEvent. It stays once the part has left: other systems set it too.
        _meta.AddFlag(ent, MetaDataFlags.ExtraTransformEvents);
    }

    private void OnFlagRemoveAttempt(Entity<WGStationProtectedComponent> ent, ref MetaFlagRemoveAttemptEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ToRemove &= ~MetaDataFlags.ExtraTransformEvents;
    }

    /// <summary>
    /// The part left its station: carried off, inside something that was, or on a piece cut from the hull. The move is still
    /// under way here, so nothing may touch the part's position.
    /// </summary>
    private void OnGridChanged(Entity<WGStationProtectedComponent> ent, ref GridUidChangedEvent args)
    {
        if (TerminatingOrDeleted(ent) || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        if (TryComp<GridGodModeComponent>(args.OldGrid, out var god))
            god.ProtectedEntities.Remove(ent);
        if (TryComp<GridRaiderComponent>(args.OldGrid, out var raider))
            raider.ProtectedEntities.Remove(ent);

        var given = ent.Comp.Given;
        TakeGodmode(ent);
        if ((given & WGStationProtection.NoHack) != 0)
            RemComp<NoHackComponent>(ent);
        if ((given & WGStationProtection.NoDeconstruct) != 0)
            RemComp<NoDeconstructComponent>(ent);

        RemCompDeferred(ent, ent.Comp);
    }
}
