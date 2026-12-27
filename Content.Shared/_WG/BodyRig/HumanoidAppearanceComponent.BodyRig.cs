namespace Content.Shared.Humanoid;

public sealed partial class HumanoidAppearanceComponent
{
    /// <summary>
    /// Hash of the custom body this humanoid has in place of its species' look, or null. The client fetches it and
    /// draws it (BodyRigSystem).
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? BodyRig;

    /// <summary>Whether underwear markings are drawn over the custom body, refitted to it, and count as cover.</summary>
    [DataField, AutoNetworkedField]
    public bool BodyRigUnderwear;

    /// <summary>Bit i set while the body's part i is attached; a lost part and what hangs from it stop showing.</summary>
    [DataField, AutoNetworkedField]
    public ulong BodyRigPresent = ulong.MaxValue;
}
