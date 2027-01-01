using Content.Client._WG.AdultContent;
using Robust.Client.Player;

namespace Content.Client.VendingMachines.UI;

public sealed partial class VendingMachineMenu
{
    [Dependency] private IPlayerManager _wgPlayer = default!;

    /// <summary>The samples in <see cref="_dummies"/> that show an adult product as it is.</summary>
    private readonly HashSet<string> _wgAdultSamples = [];

    /// <summary>The name an adult machine lists a product under, whose sample then shows what it is; else the plain name.</summary>
    private string WgProductName(string id, EntityUid sample, string name)
    {
        if (WgVendor is not { } vendor
            || _entityManager.System<WGAdultContentClientSystem>().DressSample(vendor, id, sample) is not { } real)
        {
            return name;
        }

        _wgAdultSamples.Add(id);
        return real;
    }

    /// <summary>Titles an adult machine's window with its real name, for a viewer who may read it.</summary>
    private void WgAdultTitle()
    {
        if (WgVendor is { } vendor
            && _wgPlayer.LocalEntity is { } viewer
            && _entityManager.System<WGAdultContentClientSystem>().NameFor(vendor, viewer) is { } name)
        {
            Title = name;
        }
    }

    /// <summary>A row's icon comes from the product's prototype, which is plain, so an adult one takes its sample instead.</summary>
    private VendingMachineItem WgProductRow(VendingMachineItem row, string id)
    {
        if (_wgAdultSamples.Contains(id) && _dummies.TryGetValue(id, out var sample))
            row.WgShowSample(sample);

        return row;
    }
}
