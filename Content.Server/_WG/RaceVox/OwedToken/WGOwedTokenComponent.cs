using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.OwedToken;

/// <summary>
/// A favour someone owes, scratched into metal. Everything on it is a data field and nothing points at an entity, so it
/// reads the same after a deposit box or a ship gives it back in a later round.
/// </summary>
[RegisterComponent, Access(typeof(WGOwedTokenSystem))]
public sealed partial class WGOwedTokenComponent : Component
{
    /// <summary>The maker's name, as it was that day.</summary>
    [DataField]
    public string Maker = string.Empty;

    [DataField]
    public string Favour = string.Empty;

    /// <summary>The day it was made, by the date on a PDA.</summary>
    [DataField]
    public string Day = string.Empty;

    /// <summary>The database's number for the maker's character. It is not an account, and nothing shows it to players.</summary>
    [DataField]
    public int? MakerProfile;

    /// <summary>The round it was made in, as only this round's tokens count against the maker's limit.</summary>
    [DataField]
    public int Round;

    /// <summary>Whether it has been bitten in half.</summary>
    [DataField]
    public bool Settled;

    /// <summary>What it turns into when its maker bites it.</summary>
    [DataField]
    public EntProtoId Bitten = "WGOwedTokenBitten";

    [DataField]
    public TimeSpan BiteTime = TimeSpan.FromSeconds(2);
}
