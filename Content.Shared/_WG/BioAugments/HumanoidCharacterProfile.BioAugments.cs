using System.Linq;
using Content.Shared._WG.BioAugments;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Server-owned DNA. Serum and metabolic timers stay on the deployed body.</summary>
    [DataField] public string BioAugments { get; set; } = "";

    private int _bankedGoo;

    /// <summary>Whole doses of black goo banked for xenonid mutations.</summary>
    [DataField]
    public int BankedGoo
    {
        get => _bankedGoo;
        set => _bankedGoo = Math.Clamp(value, 0, WGBioOrder.BankCapacity);
    }

    /// <summary>Requested stage changes on the next save. Zero removes a mutation.</summary>
    [DataField] public Dictionary<string, int> BioOrder { get; set; } = new();

    /// <summary>Copy a pending creator order without changing any saved balances.</summary>
    public HumanoidCharacterProfile WithBioOrder(Dictionary<string, int> order) =>
        new(this) { BioOrder = new(order) };

    /// <summary>Replace the settled state and discard the pending order.</summary>
    public HumanoidCharacterProfile WithBioAugments(string state, int? bank = null) =>
        new(this) { BioAugments = state, BankedGoo = bank ?? BankedGoo, BioOrder = new() };

    private void CopyBio(HumanoidCharacterProfile other)
    {
        BioAugments = other.BioAugments;
        BankedGoo = other.BankedGoo;
        BioOrder = new(other.BioOrder);
    }

    private bool BioEqual(HumanoidCharacterProfile other) =>
        BioAugments == other.BioAugments && BankedGoo == other.BankedGoo
        && BioOrder.Count == other.BioOrder.Count
        && BioOrder.All(p => other.BioOrder.TryGetValue(p.Key, out var value) && value == p.Value);
}
