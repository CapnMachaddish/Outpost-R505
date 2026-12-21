using System.Globalization;
using System.Linq;
using Content.Shared.Actions;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.BioAugments;

/// <summary>A character-wide genetic adaptation with three successive stages.</summary>
[Prototype("wgBioAugment")]
public sealed partial class WGBioAugmentPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public LocId Description;
    [DataField(required: true)] public SpriteSpecifier Icon = default!;
    /// <summary>Action per stage. The last entry also covers all further stages.</summary>
    [DataField] public EntProtoId[] Actions = Array.Empty<EntProtoId>();
    /// <summary>Chimera stages cost progenitor ichor in place of black goo.</summary>
    [DataField] public bool Chimera;
    [DataField] public int Fee = 25000;
    [DataField] public int[] Costs = { 30, 75, 150 };
    [DataField] public int[] Upkeep = { 5, 15, 40 };
}

/// <summary>Six hundred subdivisions represent both 0.01u chemistry and 120 upkeep ticks per hour exactly.</summary>
public sealed class WGBioReserve
{
    public const int Units = 600;
    public const int TickUnits = Units / 120;
    public const int Hundredth = Units / 100;
    public const int MaxDoses = 150;
    public const int Capacity = MaxDoses * Units;
    public const int SuppressionTicks = 30;
    public int Fuel;
    public int EmptyTicks;
    public int DormantTicks;
    public int HeartCooldown;
    public readonly Dictionary<string, int> Stages = new();

    /// <summary>Absorb stem cell serum up to the reserve cap without rounding away partial upkeep.</summary>
    public void Absorb(FixedPoint2 volume)
    {
        if (volume <= 0)
            return;

        Fuel = Math.Min(Capacity, Fuel + Math.Min(volume.Value, MaxDoses * 100) * Hundredth);
        EmptyTicks = 0;
    }

    /// <summary>Whole doses per hour before suppression.</summary>
    public int Rate(IPrototypeManager proto) =>
        Stages.Sum(pair => proto.Index<WGBioAugmentPrototype>(pair.Key).Upkeep[pair.Value - 1]);

    /// <summary>Benefits fade by one stage each half minute without fuel.</summary>
    public int Strength(string id) => DormantTicks > 0 ? 0 : Math.Max(0, Stages.GetValueOrDefault(id) - EmptyTicks);

    /// <summary>Spend one live tick and report whether rejection may progress.</summary>
    public bool Tick(int rate)
    {
        if (HeartCooldown > 0)
            HeartCooldown--;
        if (DormantTicks > 0)
        {
            DormantTicks--;
            return false;
        }

        if (Fuel == 0)
            EmptyTicks = Math.Min(30, EmptyTicks + 1);
        Fuel = Math.Max(0, Fuel - rate * TickUnits);
        return true;
    }

    private string PackStages() =>
        string.Join(",", Stages.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"));

    /// <summary>Character saves contain only the acquired mutation stages.</summary>
    public string PackDna() => Stages.Count == 0 ? "" : $"Bio:DNA:{PackStages()}";

    /// <summary>Live snapshots include metabolism for the owner HUD and temporary admin edits.</summary>
    public string Pack()
    {
        if (Stages.Count == 0)
            return "";
        // Preserve the saved 120ths format. Injections and bleeding can leave a smaller remainder.
        var fraction = Fuel % TickUnits;
        return $"Bio:{Fuel / TickUnits}:{EmptyTicks}:{DormantTicks}:{HeartCooldown}:" +
               PackStages() +
               (fraction == 0 ? "" : $":{fraction}");
    }

    /// <summary>Read a live snapshot or start a round with full serum, including from legacy profiles.</summary>
    public static WGBioReserve Read(string stored, IPrototypeManager proto, bool newRound = false)
    {
        var result = new WGBioReserve();
        var fields = stored.Split(':');
        var dna = fields is ["Bio", "DNA", _];
        if (!dna && (fields.Length is not (6 or 7) || fields[0] != "Bio"))
            return result;

        if (dna || newRound)
            result.Fuel = Capacity;
        else
        {
            static int Value(string text, int limit) => int.TryParse(text, out var n) ? Math.Clamp(n, 0, limit) : 0;
            var fraction = fields.Length == 7 ? Value(fields[6], TickUnits - 1) : 0;
            result.Fuel = Math.Min(Capacity, Value(fields[1], Capacity / TickUnits) * TickUnits + fraction);
            result.EmptyTicks = result.Fuel > 0 ? 0 : Value(fields[2], 30);
            result.DormantTicks = Value(fields[3], SuppressionTicks);
            result.HeartCooldown = Value(fields[4], 20);
        }

        foreach (var entry in fields[dna ? 2 : 5].Split(','))
        {
            var pair = entry.Split('=');
            if (pair.Length == 2 && proto.HasIndex<WGBioAugmentPrototype>(pair[0])
                && int.TryParse(pair[1], out var stage) && stage is >= 1 and <= 3)
                result.Stages[pair[0]] = stage;
        }
        return result;
    }

    /// <summary>Show up to two decimals, keeping the last fraction visible until depletion.</summary>
    public string DisplayUnits =>
        (Math.Ceiling(Fuel / (double) Hundredth) / 100).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Current metabolic state for the HUD and character creator.</summary>
    public string Condition() => Loc.GetString(DormantTicks > 0 ? "wg-bio-dormant" : Fuel == 0 ? "wg-bio-empty" :
        Fuel < Capacity / 5 ? "wg-bio-low" : "wg-bio-stable", ("time", DormantTicks * 30));

    /// <summary>Time to depletion at the current unsuppressed rate.</summary>
    public string Status(IPrototypeManager proto, int? activeRate = null)
    {
        if (Stages.Count == 0)
            return Loc.GetString("wg-bio-none");
        var rate = activeRate ?? Rate(proto);
        return Loc.GetString("wg-bio-status", ("fuel", DisplayUnits), ("rate", rate),
            ("minutes", rate > 0 ? Fuel / (2 * rate * TickUnits) : 0), ("state", Condition()));
    }
}

/// <summary>The character slot whose DNA is locked this round, sent only to its player.</summary>
[Serializable, NetSerializable]
public sealed class WGBioDeploymentEvent(int? slot, NetEntity? body) : EntityEventArgs
{
    public readonly int? Slot = slot;
    public readonly NetEntity? Body = body;
}

/// <summary>One heartbeat sample without an identity or entity reference.</summary>
[Serializable, NetSerializable]
public readonly record struct WGBioPulse(MapCoordinates Location, bool Critical);

/// <summary>Owner-only live state. Presence also excludes cyberware during dormancy or rejection.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGBioStatusComponent : Component
{
    [AutoNetworkedField] public string State = "";
    [AutoNetworkedField] public int Rate;
    [AutoNetworkedField] public int Muscle;
    [AutoNetworkedField] public int Surge;
    [AutoNetworkedField] public bool Weak;
    [AutoNetworkedField] public WGBioPulse[] Pulses = Array.Empty<WGBioPulse>();
    public override bool SendOnlyToOwner => true;
}

/// <summary>Temporarily increase sprint speed.</summary>
public sealed partial class WGBioSurgeEvent : InstantActionEvent;

/// <summary>Slow bleeding across the body.</summary>
public sealed partial class WGBioClotEvent : InstantActionEvent;

/// <summary>Track living pulses through walls.</summary>
public sealed partial class WGBioSenseEvent : InstantActionEvent;

/// <summary>Activate spine glands.</summary>
public sealed partial class WGBioSpinesEvent : WorldTargetActionEvent;

/// <summary>Activate abducting tendril.</summary>
public sealed partial class WGBioTendrilEvent : EntityTargetActionEvent;

/// <summary>Activate symbiotic transfusion.</summary>
public sealed partial class WGBioTransfusionEvent : EntityTargetActionEvent;

/// <summary>Activate corrosive secretion.</summary>
public sealed partial class WGBioAcidEvent : WorldTargetActionEvent;

/// <summary>Activate amber shroud.</summary>
public sealed partial class WGBioShroudEvent : WorldTargetActionEvent;

/// <summary>Activate blood boil.</summary>
public sealed partial class WGBioBoilEvent : WorldTargetActionEvent;

/// <summary>Grow a blade in the active hand.</summary>
public sealed partial class WGChimeraArmBladeEvent : InstantActionEvent;

/// <summary>Snatch the weapon in a target's active hand.</summary>
public sealed partial class WGChimeraSnatchEvent : EntityTargetActionEvent;

/// <summary>Spit a glob that blinds the first creature it hits.</summary>
public sealed partial class WGChimeraBileEvent : WorldTargetActionEvent;

/// <summary>Disorient creatures within earshot.</summary>
public sealed partial class WGChimeraShriekEvent : InstantActionEvent;

/// <summary>Raise temporary cover across the targeted floor.</summary>
public sealed partial class WGRibRampartEvent : WorldTargetActionEvent;

/// <summary>Mark a floor tile for a delayed Chimera strike.</summary>
public sealed partial class WGBioRuptureEvent : WorldTargetActionEvent;
