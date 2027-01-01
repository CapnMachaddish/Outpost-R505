using Content.Shared.Storage;
using Content.Shared.Whitelist;

namespace Content.Shared._WG.Cleaning;

/// <summary>
/// Items a storage takes besides its own whitelist, but only when somebody puts that one item in. Sweeping an area and
/// magnets keep to <see cref="StorageComponent.Whitelist"/>.
/// </summary>
[RegisterComponent]
public sealed partial class WGHandInsertComponent : Component
{
    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();
}