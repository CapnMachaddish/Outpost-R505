using Content.Shared.Access.Components;

namespace Content.Shared._WG.Shipyard;

/// <summary>Whom a ship's deed would go to, by the name on the ID it is bought onto.</summary>
public static class WGDeedRecipient
{
    /// <summary>Whether an ID carries the buyer's own name, which a card cuts at its own, shorter limit.</summary>
    public static bool IsBuyer(string idName, string? buyerName)
    {
        var buyer = buyerName?.Trim() ?? string.Empty;
        if (buyer.Length > IdCardConsoleComponent.MaxFullNameLength)
            buyer = buyer[..IdCardConsoleComponent.MaxFullNameLength];

        return idName.Trim() == buyer.Trim();
    }
}
