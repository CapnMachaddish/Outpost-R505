using System.Linq;
using Content.Client._WG.BodyRig;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Serialization.Manager;

namespace Content.Client.Hands.Systems;

// A custom body may have several hands on a side, and hands in the middle. Each hand remembers the layers of what it
// holds, and has keys of its own for them while another hand draws with the same side's art, so that one item's art
// neither replaces nor removes another's.
public sealed partial class HandsSystem
{
    [Dependency] private BodyRigSystem _wgBodies = default!;
    [Dependency] private ISerializationManager _wgSerialization = default!;

    /// <summary>Draws what somebody holds anew, for a body it has another place on.</summary>
    public void WgRefreshHands(EntityUid uid)
    {
        if (!TryComp<HandsComponent>(uid, out var hands))
            return;

        foreach (var hand in hands.Hands.Values)
        {
            if (hand.HeldEntity is { } held)
                UpdateHandVisuals(uid, held, hand, hands);
        }
    }

    /// <summary>The hand whose item is drawn with a set of layers, as a held item's visuals event has it.</summary>
    public Hand? WgHolderOf(EntityUid uid, HashSet<string> layers)
    {
        if (!TryComp<HandsComponent>(uid, out var hands))
            return null;

        foreach (var (name, held) in hands.WgHeldLayers)
        {
            if (ReferenceEquals(held, layers))
                return hands.Hands.GetValueOrDefault(name);
        }

        return null;
    }

    /// <summary>The layers of what a hand holds, which are its own rather than its side's.</summary>
    private static HashSet<string> WgLayersOf(HandsComponent hands, Hand hand)
    {
        if (!hands.WgHeldLayers.TryGetValue(hand.Name, out var layers))
            hands.WgHeldLayers[hand.Name] = layers = new HashSet<string>();

        return layers;
    }

    /// <summary>
    /// The side whose art a hand's item is drawn with. Items have none for the middle, so a custom body's hand there,
    /// such as a tail, uses the right side's.
    /// </summary>
    private HandLocation WgArtSide(EntityUid uid, Hand hand)
    {
        return hand.Location == HandLocation.Middle && WgSharesSides(uid) ? HandLocation.Right : hand.Location;
    }

    /// <summary>
    /// Gives the layers of what a hand holds keys of their own while another hand draws with its side's art, which
    /// would use the same ones.
    /// </summary>
    private void WgOwnKeys(EntityUid uid, HandsComponent hands, Hand hand, List<(string, PrototypeLayerData)> layers)
    {
        var side = WgArtSide(uid, hand);
        if (!hands.Hands.Values.Any(other => other != hand && WgArtSide(uid, other) == side))
            return;

        for (var i = 0; i < layers.Count; i++)
        {
            var (key, data) = layers[i];

            // The data may be the item's own, which other holders read.
            if (data.MapKeys != null)
            {
                data = _wgSerialization.CreateCopy(data, notNullableOverride: true);
                data.MapKeys = data.MapKeys!.Select(mapKey => WgOwnKey(hand, mapKey)).ToHashSet();
            }

            layers[i] = (WgOwnKey(hand, key), data);
        }
    }

    private static string WgOwnKey(Hand hand, string key)
    {
        return $"{key}-{hand.Name}";
    }

    /// <summary>Takes off the layers of what a hand held, for a hand that is gone before its item is.</summary>
    private void WgForgetHand(EntityUid uid, string hand, HandsComponent? hands)
    {
        if (!Resolve(uid, ref hands, false) || !hands.WgHeldLayers.Remove(hand, out var layers))
            return;

        if (TryComp<SpriteComponent>(uid, out var sprite))
        {
            foreach (var key in layers)
            {
                _sprite.RemoveLayer((uid, sprite), key, false);
            }
        }

        layers.Clear();
    }

    /// <summary>Whether somebody's hands may share sides, so that a side's layers aren't one hand's.</summary>
    private bool WgSharesSides(EntityUid uid)
    {
        return CompOrNull<HumanoidAppearanceComponent>(uid)?.BodyRig != null;
    }
}
