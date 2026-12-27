using Content.Shared._WG.DockingTube;
using Robust.Shared.Audio;

namespace Content.Server._WG.DockingTube;

// What a tube shows and plays for what it is doing. The sprites, lights and sounds themselves are its style's.
public sealed partial class WGDockingTubeSystem
{
    private void SetState(Entity<WGDockingTubeComponent> ent, WGDockingTubeState state)
    {
        // Whatever it was pushing aside gets its own speed back, however the pushing ended.
        if (state != WGDockingTubeState.Extending)
            LetGo(ent);

        ent.Comp.State = state;
        Dress(ent);
        StopLoops(ent);
        StartLoops(ent);
    }

    /// <summary>Has every piece drawn for what the tube is doing now.</summary>
    private void Dress(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        var look = comp.State switch
        {
            WGDockingTubeState.Leaking => WGDockingTubeLook.Leaking,
            WGDockingTubeState.Stowed => comp.Torn ? WGDockingTubeLook.Torn : WGDockingTubeLook.Stowed,
            WGDockingTubeState.Out when comp.Strained => WGDockingTubeLook.Strained,
            WGDockingTubeState.Out => comp.Cutting ? WGDockingTubeLook.Cutting : WGDockingTubeLook.Out,
            WGDockingTubeState.Filling => WGDockingTubeLook.Filling,
            _ => WGDockingTubeLook.Moving,
        };

        _styles.SetLook(ent, look);
        foreach (var part in Parts(comp))
        {
            _styles.SetLook(part, look);
        }
    }

    /// <summary>Starts the sounds that go with moving and with leaking, unless they are playing.</summary>
    private void StartLoops(Entity<WGDockingTubeComponent> ent)
    {
        if (ent.Comp.Loops.Count > 0)
            return;

        var style = _styles.GetStyle(ent);
        switch (ent.Comp.State)
        {
            case WGDockingTubeState.Extending or WGDockingTubeState.Retracting:
                Loop(ent, style.MoveSound, ent);
                break;
            case WGDockingTubeState.Leaking:
                Loop(ent, style.AlarmSound, ent);
                Loop(ent, style.LeakSound, Middle(ent));
                break;
        }
    }

    private void Loop(Entity<WGDockingTubeComponent> ent, SoundSpecifier sound, EntityUid at)
    {
        if (_audio.PlayPvs(sound, at, sound.Params.WithLoop(true)) is { } playing)
            ent.Comp.Loops.Add(playing.Entity);
    }

    private void StopLoops(Entity<WGDockingTubeComponent> ent)
    {
        foreach (var loop in ent.Comp.Loops)
        {
            _audio.Stop(loop);
        }

        ent.Comp.Loops.Clear();
    }

    /// <summary>Plays a sound at the hatch and in the passage, so that it is heard at both ends.</summary>
    private void PlayInside(Entity<WGDockingTubeComponent> ent, SoundSpecifier sound)
    {
        _audio.PlayPvs(sound, ent);
        if (Middle(ent) is var middle && middle != ent.Owner)
            _audio.PlayPvs(sound, middle);
    }

    /// <summary>A piece halfway along the passage that is still there, or the housing.</summary>
    private EntityUid Middle(Entity<WGDockingTubeComponent> ent)
    {
        var parts = Parts(ent.Comp);
        return parts.Count == 0 ? ent : parts[parts.Count / 2];
    }
}
