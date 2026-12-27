using System.Numerics;
using Content.Server._Mono.Drone.Components;
using Content.Server._WG.CombatConsole;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.GameTicking;
using Content.Shared._Mono;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.ShipCommand;
using Content.Shared._WG.ShipShields;
using Content.Shared.Projectiles;
using Content.Shared.Tiles;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SafeZones;

/// <summary>Who and what a safe zone leaves alone.</summary>
public sealed partial class WGSafeZoneSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGCrewAlertSystem _crews = default!;
    [Dependency] private WGEncounterZoneSystem _standings = default!;

    /// <summary>The company of the judges' patrols: whoever it is at war with is raiding when it attacks in a zone.</summary>
    private static readonly ProtoId<CompanyPrototype> Judges = "WGJudges";

    /// <summary>The flags a ship of the station's own flies.</summary>
    private static readonly HashSet<string> LawCompanies = new() { "Colonial", "WGJudges" };

    /// <summary>The purchase access of the vessels sold only to the station's judges and command.</summary>
    private static readonly HashSet<string> LawAccess = new() { "Caelestinus", "CaelestinusCommand" };

    /// <summary>How near an enemy missile has to be for a ship's fire to be taken for point defence, in metres.</summary>
    private const float MissileRange = 300f;

    /// <summary>What fires like a ship gun and is no ship weapon: mining lasers, flares and traps.</summary>
    private bool IsTool(EntityUid gun)
    {
        return HasComp<WGMiningBeamEmitterComponent>(gun) || HasComp<WGFlareLauncherComponent>(gun) || HasComp<WGSafeZoneToolComponent>(gun);
    }

    /// <summary>Whether a grid is a ship, rather than a rock, a wreck or a station.</summary>
    private bool IsShip(EntityUid grid)
    {
        return HasComp<VesselComponent>(grid) || HasComp<ShipOwnershipComponent>(grid);
    }

    /// <summary>Whether a ship is run by NPCs with no player aboard and nobody's own.</summary>
    private bool IsNpcShip(EntityUid ship)
    {
        if (HasComp<HostileDroneGridComponent>(ship))
            return true;

        if (HasComp<WGCrewSeizedHullComponent>(ship) || HasComp<ShipOwnershipComponent>(ship))
            return false;

        return HasComp<WGEncounterGridComponent>(ship) || _crews.NpcFlown(ship);
    }

    /// <summary>Whether an NPC ship is one of the judges' enemies, come to fight.</summary>
    private bool IsRaider(EntityUid ship)
    {
        if (HasComp<HostileDroneGridComponent>(ship))
            return true;

        return TryComp<CompanyComponent>(ship, out var company) && _standings.AtWar(Judges.Id, company.CompanyName.Id) && IsNpcShip(ship);
    }

    /// <summary>Whether a ship may fire in a zone: one under staff protection, an NPC ship, or the station's own.</summary>
    private bool IsExempt(EntityUid ship)
    {
        return IsStaffShip(ship) || IsNpcShip(ship) || IsLawShip(ship);
    }

    /// <summary>Whether staff protect a ship: the big admin vessels, and any ship they made indestructible or blastproof or freed from the FTL rules.</summary>
    private bool IsStaffShip(EntityUid ship)
    {
        return HasComp<WGShipCommandComponent>(ship) || HasComp<GridGodModeComponent>(ship) || HasComp<WGFtlUnrestrictedComponent>(ship)
               || TryComp<ProtectedGridComponent>(ship, out var guarded) && guarded.PreventExplosions;
    }

    /// <summary>
    /// Whether a ship is a judge's or the station command's: a hull sold only to them that flies no other flag. One bought
    /// on a card without a company, or spawned by staff, flies none at all.
    /// </summary>
    private bool IsLawShip(EntityUid ship)
    {
        if (!TryComp<VesselComponent>(ship, out var vessel) || !_prototypes.TryIndex(vessel.VesselId, out var design)
            || !LawAccess.Contains(design.Access))
            return false;

        var flag = CompOrNull<CompanyComponent>(ship)?.CompanyName.Id;
        return string.IsNullOrEmpty(flag) || flag == "None" || LawCompanies.Contains(flag);
    }

    /// <summary>
    /// Whether the station leaves everyone be: the Lattice is unstrung, the round is over, or its enemies attacked in the
    /// zone within the last minute.
    /// </summary>
    private bool StandsAside(Entity<WGSafeZoneComponent> zone)
    {
        return _timing.CurTime < zone.Comp.RaidUntil || _ticker.RunLevel == GameRunLevel.PostRound
               || TryComp<WGLatticeFieldComponent>(Transform(zone).MapUid, out var field) && (field.Unstrung || field.Tacet);
    }

    /// <summary>Whether another ship's missile is in flight near a ship, so its guns have something to shoot down.</summary>
    private bool UnderMissiles(EntityUid ship)
    {
        var map = Transform(ship).MapUid;
        var centre = Centre(ship);
        var missiles = EntityQueryEnumerator<WGShipMissileComponent, ProjectileComponent, TransformComponent>();
        while (missiles.MoveNext(out _, out _, out var projectile, out var xform))
        {
            if (xform.MapUid == map && (GridOf(projectile.Weapon) ?? GridOf(projectile.Shooter)) != ship
                && Vector2.DistanceSquared(TransformSystem.GetWorldPosition(xform), centre) <= MissileRange * MissileRange)
                return true;
        }

        return false;
    }

    private EntityUid? GridOf(EntityUid? entity)
    {
        return entity is { } uid && !TerminatingOrDeleted(uid) ? Transform(uid).GridUid : null;
    }
}
