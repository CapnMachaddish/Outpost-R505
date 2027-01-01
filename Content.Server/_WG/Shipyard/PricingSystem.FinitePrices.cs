using Content.Shared.GameTicking;

namespace Content.Server.Cargo.Systems;

/// <summary>Keeps one price that isn't a finite number from spoiling the sum it is part of, such as a ship's sale.</summary>
public sealed partial class PricingSystem
{
    /// <summary>Prototypes already reported this round, as appraisals are frequent.</summary>
    private readonly HashSet<string> _wgUnpriceable = new();

    private void WgInitializeFinitePrices()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _wgUnpriceable.Clear());
    }

    /// <summary>An entity's own price, or 0 and an error in the log when it isn't finite.</summary>
    private double WgFinitePrice(EntityUid uid, double price)
    {
        if (double.IsFinite(price))
            return price;

        if (_wgUnpriceable.Add(MetaData(uid).EntityPrototype?.ID ?? string.Empty))
            Log.Error($"{ToPrettyString(uid)} has a price that isn't a number ({price}); it is counted as worth nothing.");

        return 0;
    }
}
