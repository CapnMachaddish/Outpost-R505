using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.Caverns;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;

namespace Content.Server._WG.Caverns;

/// <summary>Tracks the previous stair direction across all cavern entrances for one walker.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGCavernReturnComponent : Component
{
    /// <summary>Last completed step, up or down.</summary>
    public int Direction;

    /// <summary>When the opposite step may begin.</summary>
    public TimeSpan Until;

    /// <summary>Whether the walker has seen the return warning.</summary>
    public bool Warned;
}

public sealed partial class WGCavernStairsSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SoundSpecifier Step = new SoundPathSpecifier("/Audio/Effects/Footsteps/catwalk2.ogg");

    /// <inheritdoc/>
    public override bool WaitForCrossing(EntityUid walker, EntityUid source, EntityUid destination, int direction)
    {
        var now = _timing.CurTime;
        if (TryComp<WGCavernReturnComponent>(walker, out var previous) &&
            previous.Direction != direction && now < previous.Until)
        {
            if (!previous.Warned)
            {
                previous.Warned = true;
                _popup.PopupEntity(Loc.GetString("wg-cavern-stairs-return"), walker, walker);
            }

            return true;
        }

        var tile = _transform.GetGridOrMapTilePosition(walker);
        var crossing = EnsureComp<WGCavernCrossingComponent>(walker);
        crossing.LastTick = _timing.CurTick;
        if (crossing.Source == source && crossing.Tile == tile)
            return now < crossing.Ready;

        crossing.Source = source;
        crossing.Tile = tile;
        crossing.Ready = now + TimeSpan.FromSeconds(direction > 0 ? 1.5 : 1);
        var position = _transform.GetWorldPosition(walker);
        var message = Loc.GetString(direction > 0 ? "wg-cavern-stairs-up" : "wg-cavern-stairs-down");
        Signal(new EntityCoordinates(source, position), message);
        Signal(new EntityCoordinates(destination, position), message);
        return true;
    }

    private void Signal(EntityCoordinates coordinates, string message)
    {
        _popup.PopupCoordinates(message, coordinates);
        _audio.PlayPvs(Step, coordinates);
    }

    /// <summary>Only a completed stair crossing starts the return delay.</summary>
    private void OnCrossed(Entity<WGCavernCrossingComponent> ent, ref CEZLevelMapMoveEvent args)
    {
        if (ent.Comp.LastTick == _timing.CurTick && _timing.CurTime >= ent.Comp.Ready)
        {
            var previous = EnsureComp<WGCavernReturnComponent>(ent);
            previous.Direction = args.Offset;
            previous.Until = _timing.CurTime + TimeSpan.FromSeconds(3);
            previous.Warned = false;
        }

        RemComp<WGCavernCrossingComponent>(ent);
    }

    /// <summary>Release displaced walkers, including those pulled off stairs or moved into a container.</summary>
    private void UpdateCrossings()
    {
        var active = EntityQueryEnumerator<WGCavernCrossingComponent>();
        while (active.MoveNext(out var walker, out var crossing))
        {
            if (crossing.LastTick.Value + 1 < _timing.CurTick.Value)
                RemComp<WGCavernCrossingComponent>(walker);
        }

        var returns = EntityQueryEnumerator<WGCavernReturnComponent>();
        while (returns.MoveNext(out var walker, out var previous))
        {
            if (previous.Until <= _timing.CurTime)
                RemComp<WGCavernReturnComponent>(walker);
        }
    }
}
