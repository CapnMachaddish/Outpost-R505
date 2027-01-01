using Content.Shared._WG.BodyRig;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Hash of this character's custom body, or null for the species' own.</summary>
    [DataField]
    public string? BodyRig { get; set; }

    public HumanoidCharacterProfile WithBodyRig(string? hash)
    {
        return new(this) { BodyRig = hash };
    }

    /// <summary>Whether the underwear picked as markings shows on this character's custom body.</summary>
    [DataField]
    public bool BodyRigUnderwear { get; set; }

    public HumanoidCharacterProfile WithBodyRigUnderwear(bool shown)
    {
        return new(this) { BodyRigUnderwear = shown };
    }

    private void EnsureBodyRigValid()
    {
        if (!BodyRigRules.IsValidHash(BodyRig))
            BodyRig = null;
    }
}
