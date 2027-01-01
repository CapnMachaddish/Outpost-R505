using System.Linq;
using Content.Server.Database;

namespace Content.Server._WG.BalanceStats;

/// <summary>How a weapon was used. Stored as the lower case name.</summary>
public enum WGFightKind : byte
{
    Melee,

    /// <summary>Fists, claws, bites and the attacks a creature makes with its own body.</summary>
    Natural,
    Gun,
    Hitscan,
    Thrown,
    Explosion,

    /// <summary>A gun fired from a ship's gunnery console, its blasts included.</summary>
    ShipGun,

    /// <summary>Anything else that names a tool, such as a vehicle running somebody over.</summary>
    Other,
}

/// <summary>Who was hit. Stored as the lower case name.</summary>
public enum WGFightTarget : byte
{
    /// <summary>A humanoid or cyborg with a player's mind.</summary>
    Player,

    /// <summary>A humanoid or cyborg without one.</summary>
    Npc,

    /// <summary>Every other creature, also when a player controls it.</summary>
    Mob,
}

/// <summary>Who attacked. Stored as the lower case name.</summary>
public enum WGFightSide : byte
{
    Player,
    Npc,

    /// <summary>A turret, a mine or nobody known.</summary>
    Other,
}

/// <summary>What the statistics count by: one row of a round.</summary>
public readonly record struct WGFightKey(
    string Weapon,
    string Ammo,
    WGFightKind Kind,
    WGFightTarget Target,
    string Outer,
    bool Hardsuit,
    WGFightSide Side,
    string Species,
    bool Friendly);

/// <summary>A row's numbers at one moment, copied so another thread can write them.</summary>
public readonly record struct WGFightTally(WGFightKey Key, int Hits, double Damage, int Downs, int Kills);

/// <summary>Turns a round's tallies into database rows.</summary>
public static class WGFightRows
{
    /// <summary>Stands in for the species of player attackers too few to stay unknown.</summary>
    public const string Rare = "Rare";

    /// <summary>A species with fewer different player attackers in a round than this is stored as <see cref="Rare"/>.</summary>
    public const int RareBelow = 3;

    private const int MaxId = 128;
    private const int MaxSpecies = 64;

    /// <summary>
    /// The rows of a round, sorted by weapon so their order says nothing about when things happened. Player attackers of
    /// a species in <paramref name="rare"/> are folded together.
    /// </summary>
    public static List<WolfgateBalanceFight> Build(int round, DateTime day, IReadOnlyList<WGFightTally> tallies, IReadOnlySet<string> rare)
    {
        var rows = new Dictionary<WGFightKey, WolfgateBalanceFight>(tallies.Count);
        foreach (var tally in tallies)
        {
            var key = tally.Key;
            if (key.Side == WGFightSide.Player && rare.Contains(key.Species))
                key = key with { Species = Rare };

            if (!rows.TryGetValue(key, out var row))
            {
                row = new WolfgateBalanceFight
                {
                    RoundId = round,
                    Day = day,
                    Weapon = Cut(key.Weapon, MaxId),
                    Ammo = Cut(key.Ammo, MaxId),
                    Kind = Name(key.Kind),
                    TargetKind = Name(key.Target),
                    TargetOuter = Cut(key.Outer, MaxId),
                    TargetHardsuit = key.Hardsuit,
                    AttackerKind = Name(key.Side),
                    AttackerSpecies = Cut(key.Species, MaxSpecies),
                    Friendly = key.Friendly,
                };
                rows[key] = row;
            }

            row.Hits += tally.Hits;
            row.Damage += tally.Damage;
            row.Downs += tally.Downs;
            row.Kills += tally.Kills;
        }

        return rows.Values
            .OrderBy(r => r.Weapon, StringComparer.Ordinal)
            .ThenBy(r => r.Ammo, StringComparer.Ordinal)
            .ThenBy(r => r.TargetKind, StringComparer.Ordinal)
            .ThenBy(r => r.TargetOuter, StringComparer.Ordinal)
            .ThenBy(r => r.AttackerSpecies, StringComparer.Ordinal)
            .ToList();
    }

    public static string Name(WGFightKind kind)
    {
        return kind switch
        {
            WGFightKind.Melee => "melee",
            WGFightKind.Natural => "natural",
            WGFightKind.Gun => "gun",
            WGFightKind.Hitscan => "hitscan",
            WGFightKind.Thrown => "thrown",
            WGFightKind.Explosion => "explosion",
            WGFightKind.ShipGun => "shipgun",
            _ => "other",
        };
    }

    public static string Name(WGFightTarget target)
    {
        return target switch
        {
            WGFightTarget.Player => "player",
            WGFightTarget.Npc => "npc",
            _ => "mob",
        };
    }

    public static string Name(WGFightSide side)
    {
        return side switch
        {
            WGFightSide.Player => "player",
            WGFightSide.Npc => "npc",
            _ => "other",
        };
    }

    private static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}
