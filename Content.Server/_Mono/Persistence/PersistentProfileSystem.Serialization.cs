using System.IO;
using System.Linq;
using Content.Shared.Preferences;
using Robust.Shared.Player;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;

namespace Content.Server._Mono.Persistence;

public sealed partial class PersistentProfileSystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _wgSide = default!; // WOLFGATE(SideServer)

    private static DataNode Parse(string data)
    {
        using var reader = new StringReader(data);
        return DataNodeParser.ParseYamlStream(reader).Single().Root;
    }

    public void LoadPersistentData(
        EntityUid uid,
        HumanoidCharacterProfile profile,
        ICommonSession? session)
    {
        // WOLFGATE(SideServer) START: what is handed out here couldn't be taken out of storage, and would be there twice
        if (_wgSide.IsSide)
            return;
        // WOLFGATE END

        var components = LoadComponents(uid, profile.Components);
        var items = LoadItems(uid, profile.Items);
        if (session == null ||
            components.Count == profile.Components.Count && items.Count == profile.Items.Count ||
            !_preferences.TryGetCachedPreferences(session.UserId, out var preferences))
        {
            return;
        }

        var slot = preferences.IndexOfCharacter(profile);
        if (slot < 0)
            return;

        // WOLFGATE(ProfileSaves) START: what was loaded and isn't kept goes, and what was added since stays
        var usedComponents = profile.Components.Except(components).Select(entry => entry.Data).ToHashSet();
        var usedItems = profile.Items.Except(items).Select(entry => entry.Data).ToHashSet();
        SaveProfile(session, slot, latest => latest.WithPersistentData(latest.Flags,
            latest.Components.Where(entry => !usedComponents.Contains(entry.Data)).ToList(),
            latest.Items.Where(entry => !usedItems.Contains(entry.Data)).ToList()));
        // WOLFGATE END
    }
}
