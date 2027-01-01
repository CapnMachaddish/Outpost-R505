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

    /// <summary>One of each kind of item a slot tells apart.</summary>
    private static readonly Dictionary<(BodyRigAnchorSlot, BodyRigItemKind), (string Rsi, string State)> Kinds = new()
    {
        [(BodyRigAnchorSlot.Back, BodyRigItemKind.Satchel)] = ("Clothing/Back/Satchels/satchel.rsi", "equipped-BACKPACK"),
        [(BodyRigAnchorSlot.Back, BodyRigItemKind.Duffel)] = ("Clothing/Back/Duffels/duffel.rsi", "equipped-BACKPACK"),
        [(BodyRigAnchorSlot.Back, BodyRigItemKind.Tank)] = ("Objects/Tanks/Jetpacks/blue.rsi", "equipped-BACKPACK"),
        [(BodyRigAnchorSlot.Back, BodyRigItemKind.LongWeapon)] = ("Objects/Weapons/Guns/Rifles/ak.rsi", "equipped-BACKPACK"),
        [(BodyRigAnchorSlot.SuitStorage, BodyRigItemKind.Tank)] = ("Objects/Tanks/oxygen.rsi", "equipped-SUITSTORAGE"),
        [(BodyRigAnchorSlot.SuitStorage, BodyRigItemKind.SmallTank)] = ("Objects/Tanks/emergency.rsi", "equipped-SUITSTORAGE"),
        [(BodyRigAnchorSlot.SuitStorage, BodyRigItemKind.ShortWeapon)] = ("Objects/Weapons/Guns/Pistols/mk58.rsi", "equipped-SUITSTORAGE"),
        [(BodyRigAnchorSlot.SuitStorage, BodyRigItemKind.LongWeapon)] = ("Objects/Weapons/Guns/Rifles/ak.rsi", "equipped-SUITSTORAGE"),
        [(BodyRigAnchorSlot.Neck, BodyRigItemKind.Cloak)] = ("Clothing/Neck/Cloaks/ce.rsi", "equipped-NECK"),
        [(BodyRigAnchorSlot.Neck, BodyRigItemKind.Scarf)] = ("Clothing/Neck/Scarfs/red.rsi", "equipped-NECK"),
    };

    private const string Held = "Objects/Tools/crowbar.rsi";
    private const string HeldWeapon = "Objects/Weapons/Guns/Rifles/ak.rsi";
    private const string HeldShort = "Objects/Weapons/Guns/Pistols/mk58.rsi";

    private readonly IResourceCache _res = IoCManager.Resolve<IResourceCache>();
    private readonly IClickMapManager _clickMap = IoCManager.Resolve<IClickMapManager>();
    private readonly IPrototypeManager _proto = IoCManager.Resolve<IPrototypeManager>();
    /// <summary>What a held weapon shows on a custom body in place of its art, whose gaps are closed there.</summary>
    public Func<RSI, RSI.State, (RSI Rsi, RSI.State State)?>? Whole;

    private readonly Dictionary<(RSI.State, int), Vector2?> _middles = new();
    private readonly Dictionary<(RSI.State, int), BodyRigItemArt> _arts = new();

    /// <summary>The item's sprite in a facing, if any, and where its middle is in the human frame.</summary>
    /// <param name="part">The part whose held item or gear mount it is, or null.</param>
    /// <param name="kind">Which of the slot's items to show one of.</param>
    public (List<(Texture Texture, Color Color)> Textures, Vector2 Middle) Get(
        BodyRigAnchorSlot slot,
        BodyRigPart? part,
        int facing,
        BodyRigItemKind kind = BodyRigItemKind.Any)
    {
        var centre = new Vector2(BodyRigRules.FrameSize, BodyRigRules.FrameSize) / 2;
        var textures = new List<(Texture, Color)>();
        if (StateOf(slot, part, kind) is not var (rsi, state))
            return (textures, centre);

        textures.Add((state.GetFrame(DirectionOf(state, facing), 0), Color.White));
        return (textures, Middle(rsi, state, facing) ?? centre);
    }

    /// <summary>What shows of the item from a side.</summary>
    /// <param name="human">The human held items are drawn for, to tell where one is gripped.</param>
    public BodyRigItemArt Art(BodyRigAnchorSlot slot, BodyRigPart? part, int facing, BodyRigItemKind kind = BodyRigItemKind.Any, BodyRigHuman? human = null)
    {
        if (StateOf(slot, part, kind) is not var (rsi, state))
            return new BodyRigItemArt(Vector2.Zero, Vector2.Zero, new List<Vector2>());

        if (_arts.TryGetValue((state, facing), out var known))
            return known;

        var half = (Vector2) rsi.Size / 2;
        var points = new List<Vector2>();
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        for (var y = 0; y < rsi.Size.Y; y++)
        {
            for (var x = 0; x < rsi.Size.X; x++)
            {
                if (!_clickMap.IsOpaque(rsi, state.StateId, DirectionOf(state, facing), 0, new Vector2i(x, y)))
                    continue;

                points.Add(new Vector2(x + 0.5f, y + 0.5f) - half);
                min = Vector2.Min(min, new Vector2(x, y) - half);
                max = Vector2.Max(max, new Vector2(x + 1, y + 1) - half);
            }
        }

        var grip = slot == BodyRigAnchorSlot.Hand && human != null
            ? BodyRigGrip.Point(human, facing, part?.Side == BodyRigSide.Left, kind == BodyRigItemKind.WieldedWeapon, points)
            : null;
        var both = kind == BodyRigItemKind.WieldedWeapon;
        var only = grip != null && both ? BodyRigGrip.OnlyHand(human!, facing, points) : null;
        return _arts[(state, facing)] = new BodyRigItemArt(min, max, points, grip, BodyRigGrip.LongAxis(points, both), OnlyHand: only);
    }

    private (RSI Rsi, RSI.State State)? StateOf(BodyRigAnchorSlot slot, BodyRigPart? part, BodyRigItemKind kind)
    {
        string path, name;
        switch (slot)
        {
            case BodyRigAnchorSlot.Hand:
                path = kind switch
                {
                    BodyRigItemKind.Any => Held,
                    BodyRigItemKind.ShortWeapon => HeldShort,
                    _ => HeldWeapon,
                };
                name = part?.Side == BodyRigSide.Left ? "inhand-left" : "inhand-right";
                if (kind == BodyRigItemKind.WieldedWeapon)
                    name = $"wielded-{name}";

                break;
            case BodyRigAnchorSlot.Mount:
                if (!_proto.TryIndex<WGGearMountPrototype>(part?.Mount ?? "", out var mount) || mount.SampleSprite is not { } sample)
                    return null;

                (path, name) = (sample.RsiPath.ToString(), sample.RsiState);
                break;
            default:
                (path, name) = Kinds.TryGetValue((slot, kind), out var one) ? one : Items[slot];
                break;
        }

        var found = Find(new ResPath($"/Textures/{path}"), name);
        return found is var (rsi, state) && slot == BodyRigAnchorSlot.Hand ? Whole?.Invoke(rsi, state) ?? found : found;
    }

    private static RsiDirection DirectionOf(RSI.State state, int facing)
    {
        return state.RsiDirections == RsiDirectionType.Dir1 ? RsiDirection.South : (RsiDirection) facing;
    }

    private (RSI Rsi, RSI.State State)? Find(ResPath path, string name)
    {
        return _res.TryGetResource<RSIResource>(path, out var resource) && resource.RSI.TryGetState(name, out var state)
            ? (resource.RSI, state)
            : null;
    }

    /// <summary>The middle of a sprite's art in a facing; null when it draws nothing.</summary>
    private Vector2? Middle(RSI rsi, RSI.State state, int facing)
    {
        if (!_middles.TryGetValue((state, facing), out var middle))
            _middles[(state, facing)] = middle = Measure(rsi, state.StateId, DirectionOf(state, facing));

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
