using System.Linq;
using Content.Server._WG.PlanetPois;
using Content.Shared._WG.Contracts;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>
/// Skipping the trip to a board or a hub for a remote site: a construct contract's kits come down by drop pod beside the
/// site, and a planetside recovery's finds can be lifted off their world by extraction beacon for less pay.
/// </summary>
public sealed partial class WGContractSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly EntProtoId DropPod = "WGContractDropPod";
    private static readonly EntProtoId ExtractionBeacon = "WGContractExtractionBeacon";
    private static readonly EntProtoId ExtractionEffect = "WGContractExtractionEffect";
    private static readonly SoundSpecifier DropPodSound = new SoundPathSpecifier("/Audio/Effects/explosion_small1.ogg");
    private static readonly SoundSpecifier ExtractionSound = new SoundPathSpecifier("/Audio/Items/Mining/fultext_launch.ogg");

    /// <summary>How far from the site's centre a drop pod lands, in tiles.</summary>
    public const int DropPodMinRange = 6;
    public const int DropPodMaxRange = 14;
    private const int DropPodTries = 64;

    /// <summary>What a recovery lifted off by beacon pays, against its full pay.</summary>
    public const float ExtractionPay = 0.85f;

    /// <summary>How far from the beacon a find may be to go up with it, in metres.</summary>
    public const float ExtractionRange = 2f;

    /// <summary>The mob whose contract is starting now, for the drop pod's choice.</summary>
    private EntityUid? _starting;

    private void InitializeDropPods()
    {
        SubscribeLocalEvent<WGContractBeaconComponent, UseInHandEvent>(OnBeaconUse);
        SubscribeLocalEvent<WGContractBeaconComponent, AfterInteractEvent>(OnBeaconAfterInteract);
    }

    /// <summary>
    /// Whether a construct contract's kits come down by pod: a chain's next link, or one taken on its world with no
    /// planetside board nearer the taker than the site.
    /// </summary>
    private bool DropPodWanted(WGContract contract)
    {
        if (contract.ReservedFor != null)
            return true;

        if (_starting is not { } mob || contract.PlanetGround is not { } ground || contract.Site is not { } site
            || WorldGround(mob) != ground)
            return false;

        var from = _transform.GetWorldPosition(mob);
        return FieldBoard(mob, ground) is not { } board
               || (_transform.GetWorldPosition(board) - from).Length() >= (site.Position - from).Length();
    }

    /// <summary>
    /// Lands a drop pod on a clear tile 6 to 14 tiles from the contract's site, off any other site; null if none is
    /// found. The ground out to that range is held with the site's, so the tile stands and stays put.
    /// </summary>
    private EntityUid? LandDropPod(WGContract contract, Entity<MapGridComponent> ground)
    {
        if (contract.SiteBounds is not { } bounds)
            return null;

        var centre = (bounds.BottomLeft + bounds.TopRight) / 2;
        TryComp<BiomeComponent>(ground, out var biome);
        if (biome != null)
        {
            var reach = new Vector2i(DropPodMaxRange + 1, DropPodMaxRange + 1);
            foreach (var chunk in _biome.WgHoldArea((ground, biome, ground.Comp), new Box2i(centre - reach, centre + reach)))
            {
                if (!contract.HeldChunks.Contains(chunk))
                    contract.HeldChunks.Add(chunk);
            }
        }

        TryComp<WGPlanetPoiComponent>(ground, out var record);
        for (var attempt = 0; attempt < DropPodTries; attempt++)
        {
            var offset = _random.NextAngle().ToVec() * _random.NextFloat(DropPodMinRange, DropPodMaxRange);
            var tile = centre + new Vector2i((int) MathF.Round(offset.X), (int) MathF.Round(offset.Y));
            var distance = (tile - centre).Length;
            if (distance < DropPodMinRange || distance > DropPodMaxRange || !IsClearTile(ground, ground.Comp, tile)
                || biome != null && _biome.WgIsWater((ground, biome), tile)
                || record != null && record.Sites.Where((_, i) => i != contract.PlanetSite).Any(site => site.Bounds.Contains(tile)))
                continue;

            var pod = SpawnAttachedTo(DropPod, _map.GridTileToLocal(ground, ground.Comp, tile));
            contract.Spawned.Add(pod);
            _audio.PlayPvs(DropPodSound, pod);
            if (contract.User is { } user)
            {
                var message = Loc.GetString("wg-contract-drop-pod-landed", ("title", Title(contract)), ("x", tile.X), ("y", tile.Y));
                foreach (var member in PaidCrew(new WGContractHolder(user, contract.Character)))
                {
                    Tell(member, message);
                }
            }

            return pod;
        }

        return null;
    }

    /// <summary>Hands a surface recovery's taker an extraction beacon, else leaves it with the board's other gear.</summary>
    private void HandBeacon(WGContract contract, Robust.Shared.Map.EntityCoordinates at)
    {
        var beacon = SpawnAttachedTo(ExtractionBeacon, at);
        EnsureComp<WGContractBeaconComponent>(beacon).Contract = contract.Id;
        contract.Beacon = beacon;
        if (_starting is { } mob)
            _hands.TryPickupAnyHand(mob, beacon, checkActionBlocker: false);
    }

    private void OnBeaconUse(Entity<WGContractBeaconComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryExtract(ent, args.User);
    }

    private void OnBeaconAfterInteract(Entity<WGContractBeaconComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || !HasComp<WGContractItemComponent>(args.Target))
            return;

        args.Handled = true;
        TryExtract(ent, args.User);
    }

    /// <summary>
    /// Lifts a recovery's finds off their world from beside its beacon, and completes it at
    /// <see cref="ExtractionPay"/> of its pay with the deposit back whole. False, with a popup, if it can't.
    /// </summary>
    public bool TryExtract(Entity<WGContractBeaconComponent> beacon, EntityUid user)
    {
        if (!_contracts.TryGetValue(beacon.Comp.Contract, out var contract) || contract.Status != WGContractStatus.Active)
        {
            _popup.PopupEntity(Loc.GetString("wg-contract-beacon-stale"), beacon, user);
            QueueDel(beacon);
            return false;
        }

        var left = contract.Items
            .Where(item => !TerminatingOrDeleted(item) && TryComp<WGContractItemComponent>(item, out var comp) && !comp.Delivered)
            .ToList();
        // The balloon needs open sky: only on the ground layer of a world, not in its caverns, air or orbit.
        var world = WorldGround(beacon);
        if (world == null || Transform(beacon).MapUid != world)
        {
            _popup.PopupEntity(Loc.GetString("wg-contract-beacon-not-surface"), beacon, user, PopupType.Medium);
            return false;
        }

        var at = _transform.GetMapCoordinates(beacon);
        if (left.Count == 0
            || left.Any(item => Transform(item).MapUid != world || !_transform.GetMapCoordinates(item).InRange(at, ExtractionRange)))
        {
            _popup.PopupEntity(Loc.GetString("wg-contract-beacon-not-near", ("count", left.Count)), beacon, user, PopupType.Medium);
            return false;
        }

        foreach (var item in left)
        {
            Comp<WGContractItemComponent>(item).Delivered = true;
            Spawn(ExtractionEffect, _transform.GetMapCoordinates(item));
        }

        _audio.PlayPvs(ExtractionSound, beacon);
        contract.Delivered = contract.Items.Count;
        // On top of what the pay already stands at, so a raise called in for it still counts.
        var factor = contract.PayFactor;
        contract.PayFactor *= ExtractionPay;
        if (contract.User is { } holder)
        {
            var message = Loc.GetString("wg-contract-extracted", ("title", Title(contract)), ("percent", (int) MathF.Round(ExtractionPay * 100)));
            foreach (var member in PaidCrew(new WGContractHolder(holder, contract.Character)))
            {
                Tell(member, message);
            }
        }

        Complete(contract);
        // A staged contract's stage is paid at the cut rate now; the stages after it are not lifted off.
        if (contract.StageDone)
        {
            NextStage(contract);
            contract.PayFactor = factor;
        }

        foreach (var item in left)
        {
            if (!TerminatingOrDeleted(item))
                QueueDel(item);
        }

        return true;
    }
}
