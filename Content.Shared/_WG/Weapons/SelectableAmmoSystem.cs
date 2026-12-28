using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.Shared._Goobstation.Weapons.AmmoSelector;

/// <summary>Plays an optional mode announcement alongside the selector click.</summary>
public sealed partial class SelectableAmmoSystem
{
    [Dependency] private IResourceManager _resources = default!;

    /// <summary>Returns the voice clip if one is installed for this mode.</summary>
    private SoundSpecifier? GetModeAnnouncement(ProtoId<SelectableAmmoPrototype> mode)
    {
        if (_protoManager.Index(mode).SoundSelect is { } path && _resources.ContentFileExists(path))
            return new SoundPathSpecifier(path);

        return null;
    }
}
