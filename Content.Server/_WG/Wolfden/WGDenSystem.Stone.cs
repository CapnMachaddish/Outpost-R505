using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Content.Server.Administration.Logs;
using Content.Server.Audio;
using Content.Shared._WG.Wolfden;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Robust.Server.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._WG.Wolfden;

/// <summary>Why the stone isn't asleep. The same name again takes the place of the last.</summary>
/// <param name="Until">When it ends, or null for when somebody takes it away.</param>
public readonly record struct WGDenCause(string Name, float Strength, TimeSpan? Until);

/// <summary>What was done to the stone this season. It has no worth to anybody, so it is a file and in no rollback.</summary>
public sealed class WGDenStoneMemory
{
    public int Season { get; set; }
    public float Wear { get; set; }
}

/// <summary>The stone: what hurts it, what heals it and what wakes it.</summary>
public sealed partial class WGDenSystem
{
    [Dependency] private AmbientSoundSystem _ambience = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private static readonly ResPath MemoryFolder = new("/wolfden");
    private static readonly ResPath MemoryFile = MemoryFolder / "stone.json";
    private static readonly ResPath NewMemoryFile = MemoryFolder / "stone.json.tmp";

    /// <summary>How often the same person striking it is noted.</summary>
    private static readonly TimeSpan NoteEvery = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan HealEvery = TimeSpan.FromMinutes(1);

    /// <summary>What the harm of earlier runs is put back as.</summary>
    private static readonly ProtoId<DamageTypePrototype> Harm = "Blunt";

    private readonly Dictionary<string, WGDenCause> _causes = new();
    private WGDenStoneMemory _memory = new();
    private TimeSpan _nextHeal;
    private bool _forgotten;

    /// <summary>Why the stone isn't asleep, if it isn't.</summary>
    public IReadOnlyCollection<WGDenCause> Causes => _causes.Values;

    /// <summary>What was done to the stone this season and hasn't healed yet.</summary>
    public float StoneWear => _memory.Wear;

    /// <summary>How awake the stone of the hub is.</summary>
    public WGDenStoneMood Mood
    {
        get
        {
            var query = EntityQueryEnumerator<WGDenStoneComponent, TransformComponent>();
            while (query.MoveNext(out _, out var stone, out var xform))
            {
                if (xform.MapUid == HubMap)
                    return stone.Mood;
            }

            return WGDenStoneMood.Asleep;
        }
    }

    private void InitializeStone()
    {
        SubscribeLocalEvent<WGDenStoneComponent, MapInitEvent>(OnStoneInit);
        SubscribeLocalEvent<WGDenStoneComponent, DamageChangedEvent>(OnStoneHurt);
        _memory = ReadMemory();
    }

    private void ShutdownStone()
    {
        WriteMemory();
    }

    /// <summary>Gives the stone a reason to stir, such as from the panel. Strength 1 makes it restless, 2 awake.</summary>
    public void Stir(string cause, float strength, TimeSpan? lasts = null)
    {
        _causes[cause] = new WGDenCause(cause, strength, _timing.CurTime + lasts);
        SetMoods();
    }

    /// <summary>Takes a reason away. False if there was none by that name.</summary>
    public bool Calm(string cause)
    {
        if (!_causes.Remove(cause))
            return false;

        SetMoods();
        return true;
    }

    private void OnStoneInit(Entity<WGDenStoneComponent> ent, ref MapInitEvent args)
    {
        ShowWear(ent);
        SetMood(ent);
    }

    /// <summary>Has the stone of a hub that is the one from now on look the way the last one did.</summary>
    private void TakeOver(EntityUid hub)
    {
        var season = _cfg.GetCVar(WGDenCVars.Season);
        if (_memory.Season != season)
        {
            _memory = new WGDenStoneMemory { Season = season };
            _forgotten = true;
        }

        var wear = _memory.Wear;
        var query = EntityQueryEnumerator<WGDenStoneComponent, DamageableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var damage, out var xform))
        {
            if (xform.MapUid != hub)
                continue;

            _damage.SetAllDamage(uid, damage, 0);
            if (wear > 0)
                _damage.TryChangeDamage(uid, new DamageSpecifier(_proto.Index(Harm), wear), ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }
    }

    private void OnStoneHurt(Entity<WGDenStoneComponent> ent, ref DamageChangedEvent args)
    {
        // The next hub's stone stands already while the last one can still be struck.
        if (HubMap is { } hub && Transform(ent).MapUid == hub)
        {
            _memory.Wear = args.Damageable.TotalDamage.Float();
            _forgotten = true;
        }

        ShowWear(ent);
        if (!args.DamageIncreased || args.Origin is not { } who)
            return;

        if (ent.Comp.Noted.TryGetValue(who, out var noted) && _timing.CurTime - noted < NoteEvery)
            return;

        ent.Comp.Noted[who] = _timing.CurTime;
        _adminLog.Add(LogType.Damaged, LogImpact.Medium, $"{ToPrettyString(who):actor} struck the hub's stone {ToPrettyString(ent):subject}, which has taken {args.Damageable.TotalDamage:damage} now");
    }

    private void ShowWear(Entity<WGDenStoneComponent> ent)
    {
        var taken = CompOrNull<DamageableComponent>(ent)?.TotalDamage.Float() ?? 0;
        var wear = taken >= ent.Comp.Scarred ? WGDenStoneWear.Scarred : taken >= ent.Comp.Marked ? WGDenStoneWear.Marked : WGDenStoneWear.Whole;
        _appearance.SetData(ent, WGDenStoneVisuals.Wear, wear);
    }

    /// <summary>Heals the stone a little, ends what has run its time, and remembers.</summary>
    private void UpdateStones()
    {
        foreach (var cause in _causes.Values.Where(cause => cause.Until <= _timing.CurTime).ToList())
        {
            Calm(cause.Name);
        }

        if (_timing.CurTime < _nextHeal)
            return;

        _nextHeal = _timing.CurTime + HealEvery;
        var heals = FixedPoint2.New(_cfg.GetCVar(WGDenCVars.StoneHeals) * HealEvery.TotalHours);
        var query = EntityQueryEnumerator<WGDenStoneComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out _, out var damage))
        {
            if (damage.TotalDamage <= 0 || heals <= 0)
                continue;

            // Evenly off whatever it has taken.
            var share = MathF.Min(1, heals.Float() / damage.TotalDamage.Float());
            _damage.TryChangeDamage(uid, damage.Damage * -share, ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }

        WriteMemory();
    }

    private void SetMoods()
    {
        var query = EntityQueryEnumerator<WGDenStoneComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            SetMood((uid, comp));
        }
    }

    private void SetMood(Entity<WGDenStoneComponent> ent)
    {
        var strength = _causes.Values.Sum(cause => cause.Strength);
        ent.Comp.Mood = strength >= ent.Comp.Awake ? WGDenStoneMood.Awake : strength >= ent.Comp.Restless ? WGDenStoneMood.Restless : WGDenStoneMood.Asleep;
        _appearance.SetData(ent, WGDenStoneVisuals.Mood, ent.Comp.Mood);
        _lights.SetEnabled(ent, ent.Comp.Mood != WGDenStoneMood.Asleep);
        _lights.SetEnergy(ent, ent.Comp.Mood == WGDenStoneMood.Awake ? 2f : 0.8f);
        _ambience.SetAmbience(ent, ent.Comp.Mood != WGDenStoneMood.Asleep);
    }

    private WGDenStoneMemory ReadMemory()
    {
        foreach (var file in new[] { MemoryFile, NewMemoryFile })
        {
            if (!_resources.UserData.Exists(file))
                continue;

            try
            {
                using var reader = new StreamReader(_resources.UserData.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read));
                if (JsonSerializer.Deserialize<WGDenStoneMemory>(reader.ReadToEnd()) is { } memory)
                    return memory;
            }
            catch (JsonException e)
            {
                Log.Warning($"{file} can't be read: {e.Message}");
            }
        }

        return new WGDenStoneMemory { Season = _cfg.GetCVar(WGDenCVars.Season) };
    }

    private void WriteMemory()
    {
        if (!_forgotten)
            return;

        try
        {
            var disk = _resources.UserData;
            disk.CreateDir(MemoryFolder);
            using (var writer = new StreamWriter(disk.Open(NewMemoryFile, FileMode.Create, FileAccess.Write, FileShare.None)))
            {
                writer.Write(JsonSerializer.Serialize(_memory));
            }

            disk.Delete(MemoryFile);
            disk.Rename(NewMemoryFile, MemoryFile);
            _forgotten = false;
        }
        catch (IOException e)
        {
            Log.Warning($"What was done to the stone could not be written down: {e.Message}");
        }
    }
}