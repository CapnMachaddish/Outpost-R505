using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.GearMounts;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>An everyday item for each anchor, drawn where the anchor puts it while anchors are being placed.</summary>
public sealed partial class StudioSamples
{
    private static readonly Dictionary<BodyRigAnchorSlot, (string Rsi, string State)> Items = new()
    {
        [BodyRigAnchorSlot.Undershirt] = ("_RMC14/Mobs/Customization/undershirt.rsi", "t_undershirt"),
        [BodyRigAnchorSlot.Bottoms] = ("Mobs/Customization/undergarments.rsi", "boxers"),
        [BodyRigAnchorSlot.Socks] = ("_WG/Humanoid/undergarment_socks.rsi", "Striped_Stockings"),
        [BodyRigAnchorSlot.Hair] = ("Mobs/Customization/human_hair.rsi", "a"),
        [BodyRigAnchorSlot.Head] = ("Clothing/Head/Hats/beret.rsi", "equipped-HELMET"),
        [BodyRigAnchorSlot.Eyes] = ("Clothing/Eyes/Glasses/glasses.rsi", "equipped-EYES"),
        [BodyRigAnchorSlot.Mask] = ("Clothing/Mask/gas.rsi", "equipped-MASK"),
        [BodyRigAnchorSlot.Ears] = ("Clothing/Ears/Headsets/base.rsi", "equipped-EARS"),
        [BodyRigAnchorSlot.Neck] = ("Clothing/Neck/Scarfs/red.rsi", "equipped-NECK"),
        [BodyRigAnchorSlot.Back] = ("Clothing/Back/Backpacks/backpack.rsi", "equipped-BACKPACK"),
        [BodyRigAnchorSlot.Belt] = ("Clothing/Belt/utility.rsi", "equipped-BELT"),
        [BodyRigAnchorSlot.Id] = ("Objects/Devices/pda.rsi", "equipped-IDCARD"),
        [BodyRigAnchorSlot.SuitStorage] = ("Objects/Tanks/emergency.rsi", "equipped-SUITSTORAGE"),
    };

    private const string Held = "Objects/Tools/crowbar.rsi";

    private readonly IResourceCache _res = IoCManager.Resolve<IResourceCache>();
    private readonly IClickMapManager _clickMap = IoCManager.Resolve<IClickMapManager>();
    private readonly IPrototypeManager _proto = IoCManager.Resolve<IPrototypeManager>();
    private readonly Dictionary<(RSI.State, int), Vector2?> _middles = new();

    /// <summary>The item's sprite in a facing, if any, and where its middle is in the human frame.</summary>
    /// <param name="part">The part whose held item or gear mount it is, or null.</param>
    public (List<(Texture Texture, Color Color)> Textures, Vector2 Middle) Get(BodyRigAnchorSlot slot, BodyRigPart? part, int facing)
    {
        var centre = new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
        var textures = new List<(Texture, Color)>();
        string path, name;
        switch (slot)
        {
            case BodyRigAnchorSlot.Hand:
                (path, name) = (Held, part?.Side == BodyRigSide.Left ? "inhand-left" : "inhand-right");
                break;
            case BodyRigAnchorSlot.Mount:
                if (!_proto.TryIndex<WGGearMountPrototype>(part?.Mount ?? "", out var mount) || mount.SampleSprite is not { } sample)
                    return (textures, centre);

                (path, name) = (sample.RsiPath.ToString(), sample.RsiState);
                break;
            default:
                (path, name) = Items[slot];
                break;
        }

        if (Find(new ResPath($"/Textures/{path}"), name) is not { } state)
            return (textures, centre);

        textures.Add((state.GetFrame(DirectionOf(state, facing), 0), Color.White));
        return (textures, Middle(state, facing) ?? centre);
    }

    private static RsiDirection DirectionOf(RSI.State state, int facing)
    {
        return state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : (RsiDirection) facing;
    }

    private RSI.State? Find(ResPath path, string name)
    {
        return _res.TryGetResource<RSIResource>(path, out var resource) && resource.RSI.TryGetState(name, out var state) ? state : null;
    }

    /// <summary>The middle of a sprite's art in a facing; null when it draws nothing.</summary>
    private Vector2? Middle(RSI.State state, int facing)
    {
        if (!_middles.TryGetValue((state, facing), out var middle))
            _middles[(state, facing)] = middle = Measure(state.RSI, state.StateId, DirectionOf(state, facing));

        return middle;
    }

    private Vector2? Measure(RSI rsi, RSI.StateId state, RsiDirection direction)
    {
        var sum = Vector2.Zero;
        var count = 0;
        for (var y = 0; y < rsi.Size.Y; y++)
        {
            for (var x = 0; x < rsi.Size.X; x++)
            {
                if (!_clickMap.IsOpaque(rsi, state, direction, 0, new Vector2i(x, y)))
                    continue;

                sum += new Vector2(x + 0.5f, y + 0.5f);
                count++;
            }
        }

        return count == 0 ? null : sum / count;
    }
}
