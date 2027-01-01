using Content.Server._Crescent.ShipShields;
using Content.Server._WG.Remade.Monolith;
using Content.Server._WG.ShipShields;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.Remade;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.Remade.Ward;

/// <summary>A breaking gun's hits crack a Ward, rooted or not, until it shatters.</summary>
public sealed partial class WGWardSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;

    private static readonly SoundSpecifier ShatterSound = new SoundCollectionSpecifier("GlassBreak", AudioParams.Default.WithVolume(6f));

    private void InitializeFracture()
    {
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldAttacked);
    }

    /// <summary>A breaking gun's hit on a Ward's field cracks it.</summary>
    private void OnShieldAttacked(ref WGShipShieldAttackedEvent args)
    {
        if (args.Weapon is not { } weapon
            || !TryComp<WGWardBreakerComponent>(weapon, out var breaker)
            || !TryComp<ShipShieldedComponent>(args.Grid, out var shielded)
            || shielded.Source is not { } source
            || !TryComp<WGWardComponent>(source, out var ward)
            || !TryComp<WGMonolithComponent>(source, out var monolith))
            return;

        Fracture((source, ward), monolith, breaker.Fracture);
    }

    /// <summary>Adds cracks to a stone's field, and shatters it at the limit. Returns whether it shattered.</summary>
    public bool Fracture(Entity<WGWardComponent> ent, WGMonolithComponent monolith, float cracks)
    {
        var now = _timing.CurTime;
        var ward = ent.Comp;
        if (cracks <= 0f || now < ward.ShatteredUntil || ward.Capacity <= 0f)
            return false;

        ward.Fracture += cracks;
        ward.LastFracture = now;
        var limit = monolith.Stage == WGMonolithStage.Crescendo ? ward.RootedFractureLimit : ward.FractureLimit;
        if (ward.Fracture < limit)
            return false;

        ward.Fracture = 0f;
        ward.ShatteredUntil = now + ward.ShatterTime;
        _audio.PlayPvs(ShatterSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-ward-shattered"), ent, PopupType.LargeCaution);
        // Drop the field now, and hold it down until the Ward's own tick takes over.
        ward.Next = now;
        if (TryComp<ShipShieldEmitterComponent>(ent, out var emitter))
        {
            emitter.Recharging = true;
            emitter.OverloadAccumulator = MathF.Max(emitter.OverloadAccumulator, (float) ward.ShatterTime.TotalSeconds);
            _shields.DropWolfgateField(ent, emitter, "ward shattered");
        }

        var shattered = new WGWardShatteredEvent();
        RaiseLocalEvent(ent, ref shattered);
        return true;
    }

    /// <summary>Whether the stone's field is shattered and down.</summary>
    public bool IsShattered(EntityUid scion) => TryComp<WGWardComponent>(scion, out var ward) && _timing.CurTime < ward.ShatteredUntil;

    /// <summary>Closes the cracks once no breaking gun has hit the field for a while.</summary>
    private void MendFracture(WGWardComponent ward, TimeSpan now)
    {
        if (ward.Fracture > 0f && now - ward.LastFracture >= ward.FractureQuiet)
            ward.Fracture = Math.Max(0f, ward.Fracture - ward.FractureMend * (float) TickRate.TotalSeconds);
    }
}
