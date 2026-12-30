using Content.Server._Mono.Company;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Reckoning;
using Content.Shared.Access.Components;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Reckoning;

/// <summary>Gives each new arrival their side's year on the PDA, a dated line on the ID card, and its papers.</summary>
public sealed partial class WGReckoningSystem : EntitySystem
{
    private const string IdSlot = "id";
    private const string BackSlot = "back";

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn, after: [typeof(CompanySystem)]);
        SubscribeLocalEvent<WGIdLineComponent, ExaminedEvent>(OnExamined);
    }

    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        Apply(args.Mob);
    }

    private void OnExamined(Entity<WGIdLineComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        // As text, so the year is not printed with a thousands separator.
        args.PushMarkup(Loc.GetString(ent.Comp.Line, ("year", ent.Comp.Year.ToString())));
    }

    /// <summary>The reckoning a company keeps: its own, else the fallback, else none.</summary>
    public WGReckoningPrototype? For(ProtoId<CompanyPrototype> company)
    {
        WGReckoningPrototype? fallback = null;
        foreach (var reckoning in _proto.EnumeratePrototypes<WGReckoningPrototype>())
        {
            if (reckoning.Companies.Contains(company))
                return reckoning;

            if (reckoning.Fallback)
                fallback = reckoning;
        }

        return fallback;
    }

    /// <summary>Today's day and month in a reckoning's year.</summary>
    public static DateTime Date(WGReckoningPrototype reckoning, DateTime today)
    {
        var year = Math.Clamp(reckoning.Year, 1, 9999);
        var day = Math.Min(today.Day, DateTime.DaysInMonth(year, today.Month));
        return new DateTime(year, today.Month, day);
    }

    /// <summary>Sets a body's PDA and ID card to its side's reckoning and issues its papers. Returns the reckoning used.</summary>
    public WGReckoningPrototype? Apply(EntityUid mob)
    {
        var company = CompOrNull<CompanyComponent>(mob)?.CompanyName ?? "None";
        if (For(company) is not { } reckoning)
            return null;

        if (_inventory.TryGetSlotEntity(mob, IdSlot, out var carried))
        {
            var card = carried;
            if (TryComp<PdaComponent>(carried, out var pda))
            {
                pda.DateOverride = Date(reckoning, DateTime.Today);
                card = pda.ContainedId;
            }

            if (reckoning.IdLine is { } line && HasComp<IdCardComponent>(card))
            {
                var dated = EnsureComp<WGIdLineComponent>(card.Value);
                dated.Line = line;
                dated.Year = _random.Next(reckoning.IdYears.X, Math.Max(reckoning.IdYears.X, reckoning.IdYears.Y) + 1);
            }
        }

        if (reckoning.Issue.Count > 0
            && _inventory.TryGetSlotEntity(mob, BackSlot, out var pack)
            && TryComp<StorageComponent>(pack, out var storage))
        {
            foreach (var issued in reckoning.Issue)
            {
                var item = SpawnAttachedTo(issued, Transform(mob).Coordinates);
                // A full pack gets nothing rather than papers on the floor.
                if (!_storage.Insert(pack.Value, item, out _, storageComp: storage, playSound: false))
                    QueueDel(item);
            }
        }

        return reckoning;
    }
}
