using System.Linq;
using Content.Shared._WG.Companies;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>Stands in for the player's own radio channels while set, so tests need no headset.</summary>
    public List<RadioChannelPrototype>? WgRadioChannelsOverride;

    /// <summary>
    /// The radio channels the local player can speak on, with a key: those of the headset in their ears slot, a borg's
    /// built-in radio, and their company's. Sorted by name; the channel selector and the composer both list them in this order.
    /// </summary>
    public List<RadioChannelPrototype> WgRadioChannels()
    {
        if (WgRadioChannelsOverride != null)
            return WgRadioChannelsOverride.OrderBy(c => Loc.GetString(c.Name)).ToList();

        var channels = new List<RadioChannelPrototype>();
        if (_player.LocalEntity is not { } body)
            return channels;

        var ids = new HashSet<string>();
        if (_ent.System<InventorySystem>().TryGetSlotEntity(body, "ears", out var headset) &&
            _ent.TryGetComponent<EncryptionKeyHolderComponent>(headset, out var holder))
            ids.UnionWith(holder.Channels);

        if (_ent.TryGetComponent<IntrinsicRadioTransmitterComponent>(body, out var intrinsic))
        {
            foreach (var channel in intrinsic.Channels)
            {
                ids.Add(channel);
            }
        }

        if (_ent.TryGetComponent<WGCompanyRadioComponent>(body, out var company))
        {
            ids.Add(WGCompanyRadioComponent.Channel);
            if (company.Command)
                ids.Add(WGCompanyRadioComponent.CommandChannel);
        }

        foreach (var id in ids)
        {
            if (_prototypeManager.TryIndex<RadioChannelPrototype>(id, out var proto) && proto.KeyCode != default)
                channels.Add(proto);
        }

        return channels.OrderBy(c => Loc.GetString(c.Name)).ToList();
    }
}
