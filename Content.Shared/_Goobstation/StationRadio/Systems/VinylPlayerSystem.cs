using Content.Goobstation.Shared.StationRadio.Components;
using Content.Goobstation.Shared.StationRadio.Events;
using Content.Shared.Destructible;
using Content.Shared.DeviceLinking;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Station.Components; // WOLFGATE: a rig plays on its own station only
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Goobstation.Shared.StationRadio.Systems;

public sealed class VinylPlayerSystem : EntitySystem
{

    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedPowerReceiverSystem _power = default!;
    [Dependency] private readonly SharedDeviceLinkSystem _deviceLinkSystem = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VinylPlayerComponent, EntInsertedIntoContainerMessage>(OnVinylInserted);
        SubscribeLocalEvent<VinylPlayerComponent, EntRemovedFromContainerMessage>(OnVinylRemove);
        SubscribeLocalEvent<VinylPlayerComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<VinylPlayerComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnPowerChanged(EntityUid uid, VinylPlayerComponent comp, PowerChangedEvent args)
    {
        if (comp.SoundEntity != null && !args.Powered)
            comp.SoundEntity = _audio.Stop(comp.SoundEntity);

        // WOLFGATE START: power coming back stopped the radios too, and those of every other rig
        if (!args.Powered)
            WgStopRadios(uid);
        // WOLFGATE END
    }

    private void OnDestruction(EntityUid uid, VinylPlayerComponent comp, DestructionEventArgs args)
    {
        WgStopRadios(uid); // WOLFGATE: only the radios that play this one
    }

    private void OnVinylInserted(EntityUid uid, VinylPlayerComponent comp, EntInsertedIntoContainerMessage args)
    {
        if (!TryComp(args.Entity, out VinylComponent? vinylcomp) || _net.IsClient || vinylcomp.Song == null || !_power.IsPowered(uid))
            return;

        var audio = _audio.PlayPredicted(vinylcomp.Song, uid, uid, AudioParams.Default.WithVolume(3f).WithMaxDistance(4.5f));
        if (audio != null)
            comp.SoundEntity = audio.Value.Entity;

        // Used by VinylSummonRuleSystem
        var ev = new VinylInsertedEvent(args.Entity);
        RaiseLocalEvent(uid, ref ev);

        if (!CheckForRadioRig(uid))
            return;

        var query = EntityQueryEnumerator<StationRadioReceiverComponent>();
        while (query.MoveNext(out var receiver, out var receiverComponent))
        {
            // WOLFGATE START: a rig plays on the radios of its own station or ship, not on every radio in the game
            // if (!receiverComponent.SoundEntity.HasValue)
            if (!receiverComponent.SoundEntity.HasValue && WgSharesStation(uid, receiver))
            {
                RaiseLocalEvent(receiver, new StationRadioMediaPlayedEvent(vinylcomp.Song));
                receiverComponent.WGSource = uid;
            }
            // WOLFGATE END
        }
    }

    private void OnVinylRemove(EntityUid uid, VinylPlayerComponent comp, EntRemovedFromContainerMessage args)
    {
        if (comp.SoundEntity != null)
            comp.SoundEntity = _audio.Stop(comp.SoundEntity);

        // Used by VinylSummonRuleSystem
        var ev = new VinylRemovedEvent(args.Entity);
        RaiseLocalEvent(uid, ref ev);

        WgStopRadios(uid); // WOLFGATE: only the radios that play this one
    }

    // WOLFGATE START: a rig has the radios of its own station or ship
    /// <summary>Stops the radios that play this vinyl player's record.</summary>
    private void WgStopRadios(EntityUid player)
    {
        var query = EntityQueryEnumerator<StationRadioReceiverComponent>();
        while (query.MoveNext(out var receiver, out var comp))
        {
            if (comp.WGSource != player)
                continue;

            comp.WGSource = null;
            RaiseLocalEvent(receiver, new StationRadioMediaStoppedEvent());
        }
    }

    /// <summary>Whether two things are on one grid, or on grids of one station.</summary>
    private bool WgSharesStation(EntityUid player, EntityUid receiver)
    {
        if (Transform(player).GridUid is not { } ours || Transform(receiver).GridUid is not { } theirs)
            return false;

        return ours == theirs
            || TryComp<StationMemberComponent>(ours, out var station)
            && TryComp<StationMemberComponent>(theirs, out var other)
            && station.Station == other.Station;
    }
    // WOLFGATE END

    private bool CheckForRadioRig(EntityUid uid)
    {
        if (TryComp<DeviceLinkSourceComponent>(uid, out var source))
        {
            foreach (var linked in source.LinkedPorts.Keys)
            {
                if (HasComp<RadioRigComponent>(linked) && CheckForRadioServer(linked))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private bool CheckForRadioServer(EntityUid uid)
    {
        if (TryComp<DeviceLinkSinkComponent>(uid, out var source))
        {
            foreach (var linked in source.LinkedSources)
            {
                if (HasComp<StationRadioServerComponent>(linked))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // WOLFGATE START: forget a finished track's audio entity, whose uid would otherwise still be networked
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<VinylPlayerComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (comp.SoundEntity is { } sound && TerminatingOrDeleted(sound))
                comp.SoundEntity = null;
        }
    }
    // WOLFGATE END
}
