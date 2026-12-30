using Content.Server._WG.CoreUpload;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Access.Systems;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationRecords;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Keeps an AI to one name. Renaming its core, its brain or the cyborg it is out in renames all three, with its eye or
/// hologram, its mind, and the deed card and crew record in its core. A machine person visiting the core keeps the
/// character name on their mind.
/// </summary>
public sealed partial class WGAiNameSystem : EntitySystem
{
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private WGAiDeedSystem _deeds = default!;

    /// <summary>Whether a rename is being passed on, so that the names it sets don't start another.</summary>
    private bool _spreading;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntityRenamedEvent>(OnRenamed);
    }

    private void OnRenamed(ref EntityRenamedEvent ev)
    {
        if (_spreading || FindAi(ev.Uid) is not { } ai)
            return;

        _spreading = true;
        try
        {
            Spread(ai, ev.NewName);
        }
        finally
        {
            _spreading = false;
        }
    }

    /// <summary>The AI a core holds, a brain is, or a cyborg is being driven by.</summary>
    private EntityUid? FindAi(EntityUid uid)
    {
        if (HasComp<StationAiHeldComponent>(uid))
            return uid;

        if (TryComp<StationAiCoreComponent>(uid, out var core))
            return _stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(uid, core), out var held) ? held : null;

        return CompOrNull<AiRemoteControllerComponent>(uid)?.AiHolder is { } ai
            && !TerminatingOrDeleted(ai)
            && _stationAi.WGBodyOf(ai) == uid
                ? ai
                : null;
    }

    private void Spread(EntityUid ai, string name)
    {
        _metaData.SetEntityName(ai, name);

        var body = _stationAi.WGBodyOf(ai);
        _metaData.SetEntityName(body, name);
        // A visitor's contracts, standing and ship go by their character name, not by what the core is called.
        if (_mind.TryGetMind(body, out var mindId, out var mind)
            && !(TryComp<WGCoreMindComponent>(ai, out var visit) && visit.Mind == mindId))
        {
            mind.CharacterName = name;
            Dirty(mindId, mind);
        }

        if (!_stationAi.WGTryGetCore(ai, out var core))
            return;

        _metaData.SetEntityName(core.Owner, name);
        if (core.Comp?.RemoteEntity is { } eye && !TerminatingOrDeleted(eye))
            _metaData.SetEntityName(eye, name);

        if (!_deeds.TryGetStored(core.Owner, out var card))
            return;

        _idCard.TryChangeFullName(card, name);
        if (TryComp<StationRecordKeyStorageComponent>(card, out var storage)
            && storage.Key is { } key
            && HasComp<StationRecordsComponent>(key.OriginStation) // the station can be gone, and asking then logs an error
            && _records.TryGetRecord<GeneralStationRecord>(key, out var record))
        {
            record.Name = name;
            _records.Synchronize(key);
        }
    }
}
