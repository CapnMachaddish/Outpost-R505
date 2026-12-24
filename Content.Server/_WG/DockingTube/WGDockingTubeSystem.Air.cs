using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;

namespace Content.Server._WG.DockingTube;

// The passage's air. It comes from the ship, by way of the housing's own tile, and goes into the housing when the
// passage is taken in, to be used again the next time. Nothing here makes any, and only what is over one atmosphere is lost.
public sealed partial class WGDockingTubeSystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;

    /// <summary>Pressure under which the housing warns that the passage is no place to breathe, in kPa.</summary>
    private const float ThinAir = 50f;

    /// <summary>How close to its source the passage's pressure has to come to count as full.</summary>
    private const float FullShare = 0.95f;

    private readonly List<GasMixture> _tanks = new();

    /// <summary>One pulse of air into the passage. True once it is full, or as full as the ship's own air makes it.</summary>
    private bool Fill(WGDockingTubeComponent comp, Mount mount)
    {
        if (!TryGetTanks(mount, comp.Sections.Count))
            return false;

        Pour(comp.Reserve, Wanted(comp, comp.Reserve.Temperature));

        var pressure = AveragePressure();
        if (pressure >= comp.FillPressure * FullShare)
            return true;

        if (_atmos.GetTileMixture(mount.Grid, Transform(mount.Grid).MapUid, mount.Base, true) is not { Immutable: false } room)
            return true;

        // Never past the point where the two are level, so a ship is not pumped empty into its own passage.
        var spare = (room.Pressure - pressure) / 2f * room.Volume / (Atmospherics.R * room.Temperature);
        if (spare > 0f)
            Pour(room, MathF.Min(spare, Wanted(comp, room.Temperature)));

        return AveragePressure() >= room.Pressure * FullShare;
    }

    /// <summary>Takes the air in the passage into the housing, up to one full passage of it. The rest is lost to space.</summary>
    private void TakeAirBack(WGDockingTubeComponent comp, Mount mount)
    {
        // One tile that can't be drained doesn't cost the air of the others.
        TryGetTanks(mount, comp.Sections.Count);
        foreach (var tank in _tanks)
        {
            _atmos.Merge(comp.Reserve, tank.RemoveRatio(1f));
        }

        var room = comp.FillPressure * comp.Reach * Atmospherics.CellVolume / (Atmospherics.R * MathF.Max(comp.Reserve.Temperature, Atmospherics.TCMB));
        if (comp.Reserve.TotalMoles > room)
            comp.Reserve.RemoveRatio(1f - room / comp.Reserve.TotalMoles);
    }

    /// <summary>Lets the air kept in a housing out where it stands, when the housing goes.</summary>
    private void ReleaseReserve(Entity<WGDockingTubeComponent> ent)
    {
        if (ent.Comp.Reserve.TotalMoles <= 0f || _atmos.GetTileMixture(ent.Owner, true) is not { Immutable: false } room)
            return;

        _atmos.Merge(room, ent.Comp.Reserve.RemoveRatio(1f));
    }

    private float PassagePressure(Mount mount, int length)
    {
        return TryGetTanks(mount, length) ? AveragePressure() : 0f;
    }

    /// <summary>
    /// Collects the passage's tile mixtures. False until atmospherics has caught up with all of them; those it has are
    /// collected all the same.
    /// </summary>
    private bool TryGetTanks(Mount mount, int length)
    {
        _tanks.Clear();
        var map = Transform(mount.Grid).MapUid;
        for (var i = 1; i <= length; i++)
        {
            if (_atmos.GetTileMixture(mount.Grid, map, mount.Tile(i), true) is { Immutable: false } tank)
                _tanks.Add(tank);
        }

        return length > 0 && _tanks.Count == length;
    }

    private float AveragePressure()
    {
        var sum = 0f;
        foreach (var tank in _tanks)
        {
            sum += tank.Pressure;
        }

        return sum / _tanks.Count;
    }

    /// <summary>Moles at a temperature that would bring the passage up to its pressure.</summary>
    private float Wanted(WGDockingTubeComponent comp, float temperature)
    {
        var volume = 0f;
        foreach (var tank in _tanks)
        {
            volume += tank.Volume;
        }

        return MathF.Max(0f, comp.FillPressure - AveragePressure()) * volume / (Atmospherics.R * MathF.Max(temperature, Atmospherics.TCMB));
    }

    /// <summary>Moves moles out of a mixture and shares them evenly over the passage.</summary>
    private void Pour(GasMixture source, float moles)
    {
        if (moles <= 0f || source.TotalMoles <= 0f)
            return;

        var portion = source.Remove(MathF.Min(moles, source.TotalMoles));
        for (var i = 0; i < _tanks.Count; i++)
        {
            _atmos.Merge(_tanks[i], portion.RemoveRatio(1f / (_tanks.Count - i)));
        }
    }
}
