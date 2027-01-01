using Content.Server._WG.Hailing;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.Hailing;
using Content.Shared._WG.Newbie;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AdBeacon;

/// <summary>Shows ships' adverts at the helm as broadcasts, which leave the console free to be hailed.</summary>
public sealed partial class WGHelmBroadcastSystem : EntitySystem, IWGAdChannel
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private HailingSystem _hailing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGAdBeaconSystem _ads = default!;
    [Dependency] private WGNewbieSystem _newbie = default!;

    private static readonly SoundSpecifier Chime =
        new SoundPathSpecifier("/Audio/_WG/Hailing/hail_broadcast.ogg", AudioParams.Default.WithVolume(-6f));

    private readonly HashSet<EntityUid> _reached = new();
    private int _nextId;

    public override void Initialize()
    {
        base.Initialize();

        _ads.ShipChannel = this;

        // ShuttleConsoleSystem owns this key's open and close events, so only new message types go here.
        Subs.BuiEvents<ShuttleConsoleComponent>(ShuttleConsoleUiKey.Key, subs =>
        {
            subs.Event<WGBroadcastDismissMessage>(OnDismiss);
            subs.Event<WGShipBlockAdsMessage>(OnBlockAds);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGShipBlockAdsComponent>();
        while (query.MoveNext(out var ship, out var block))
        {
            if (_timing.CurTime >= block.Until)
                RemCompDeferred(ship, block);
        }
    }

    public bool Reaches(EntityUid ship)
    {
        foreach (var pilot in _ads.GetAdPilots())
        {
            if (Receives(pilot, ship))
                return true;
        }

        return false;
    }

    public void Deliver(WGAdvert advert, EntityUid ship)
    {
        _reached.Clear();
        foreach (var pilot in _ads.GetAdPilots())
        {
            if (!Receives(pilot, ship))
                continue;

            _reached.Add(pilot.Helm);
            if (!HasComp<HailConsoleComponent>(pilot.Helm))
                _audio.PlayGlobal(Chime, pilot.Session);
        }

        foreach (var helm in _reached)
        {
            AddBroadcast(helm, advert);
        }
    }

    private bool Receives(WGAdPilot pilot, EntityUid ship)
    {
        return pilot.Ship == ship && this.IsPowered(pilot.Helm, EntityManager);
    }

    private void AddBroadcast(EntityUid helm, WGAdvert advert)
    {
        var comp = EnsureComp<WGHelmBroadcastsComponent>(helm);
        var named = _ads.NamesShip(advert);
        var id = _nextId++;

        // An advertiser's new advert replaces its last one, so one beacon doesn't fill the list.
        var advertiser = _ads.GetAdvertiser(advert.Ship, advert.Beacon);
        if (comp.Sources.TryGetValue(advertiser, out var last))
            Remove(comp, last);

        comp.Sources[advertiser] = id;
        comp.Broadcasts.Add(new WGHelmBroadcast(
            id,
            named
                ? _newbie.TagShipName(advert.Ship, _hailing.ShipLabel(helm, advert.Ship))
                : Loc.GetString("wg-ad-broadcast-anonymous"),
            advert.Text,
            _timing.CurTime,
            HasComp<HailConsoleComponent>(helm),
            named ? new WGBroadcastShip(GetNetEntity(advert.Ship), _ads.GetPosition(advert)) : null));

        if (comp.Broadcasts.Count > WGHelmBroadcastsComponent.MaxBroadcasts)
            Remove(comp, comp.Broadcasts[0].Id);

        Dirty(helm, comp);
    }

    private void OnDismiss(Entity<ShuttleConsoleComponent> helm, ref WGBroadcastDismissMessage args)
    {
        if (TryComp<WGHelmBroadcastsComponent>(helm, out var comp) && Remove(comp, args.Id))
            Dirty(helm, comp);
    }

    private void OnBlockAds(Entity<ShuttleConsoleComponent> helm, ref WGShipBlockAdsMessage args)
    {
        if (Transform(helm).GridUid is not { } ship)
            return;

        if (args.Blocked)
            EnsureComp<WGShipBlockAdsComponent>(ship).Until = _timing.CurTime + WGAdBeaconCVars.BlockAdsDuration;
        else
            RemComp<WGShipBlockAdsComponent>(ship);
    }

    private static bool Remove(WGHelmBroadcastsComponent comp, int id)
    {
        foreach (var (advertiser, source) in comp.Sources)
        {
            if (source == id)
                comp.Sources.Remove(advertiser);
        }

        return comp.Broadcasts.RemoveAll(broadcast => broadcast.Id == id) > 0;
    }
}
