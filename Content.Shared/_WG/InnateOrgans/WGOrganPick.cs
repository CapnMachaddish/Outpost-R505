using System.Linq;
using Content.Shared._WG.Augments;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>An organ picked for a character: which, where it goes and what was chosen about it. Never changed once made.</summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGOrganPick
{
    [DataField(required: true)]
    public ProtoId<WGOrganOptionPrototype> Option;

    [DataField]
    public WGAugmentPlace Host = WGAugmentSlot.Chest;

    /// <summary>What was chosen, by the id of the setting.</summary>
    [DataField]
    public Dictionary<string, string> Settings = new();

    private WGOrganPick()
    {
    }

    public WGOrganPick(ProtoId<WGOrganOptionPrototype> option, WGAugmentPlace host, Dictionary<string, string>? settings = null)
    {
        Option = option;
        Host = host;
        Settings = settings ?? new Dictionary<string, string>();
    }

    public WGOrganPick At(WGAugmentPlace host)
    {
        return new WGOrganPick(Option, host, Settings);
    }

    public WGOrganPick With(string setting, string value)
    {
        return new WGOrganPick(Option, Host, new Dictionary<string, string>(Settings) { [setting] = value });
    }

    /// <summary>Whether two picks come to the same organ.</summary>
    public bool Same(WGOrganPick other)
    {
        return Option == other.Option
               && Host == other.Host
               && Settings.Count == other.Settings.Count
               && Settings.All(s => other.Settings.TryGetValue(s.Key, out var value) && value == s.Value);
    }

    public static bool Same(IReadOnlyList<WGOrganPick> a, IReadOnlyList<WGOrganPick> b)
    {
        return a.Count == b.Count && a.Zip(b).All(p => p.First.Same(p.Second));
    }
}
