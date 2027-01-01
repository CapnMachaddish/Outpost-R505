using System.Numerics;
using Content.Shared._WG.BodyRig;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._WG.BodyRig;

// Limbs that came off a custom body: each shows the art it had there. Until the body's art is here, and if the server
// has none to show, it looks like any limb of its kind.
public sealed partial class BodyRigSystem
{
    private const string SeveredKey = "wg-body-rig-severed";

    /// <summary>Most looks of limbs kept for others like them; a limb that shows one keeps it anyway.</summary>
    private const int MaxSevered = 64;

    /// <summary>The limbs that show a body's art, each with the skin colour its species' art is drawn in.</summary>
    private readonly Dictionary<EntityUid, Color> _severed = new();

    private readonly Dictionary<(string Hash, int Part, ulong Present, ulong Tint), (RSI Art, Vector2 Offset)> _severedArt = new();

    private int _severedCount;

    private void InitializeSevered()
    {
        SubscribeLocalEvent<BodyRigSeveredComponent, AfterAutoHandleStateEvent>(OnSeveredState);
        SubscribeLocalEvent<BodyRigSeveredComponent, ComponentShutdown>(OnSeveredShutdown);
    }

    private void OnSeveredState(Entity<BodyRigSeveredComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ShowSevered(ent);
    }

    private void OnSeveredShutdown(Entity<BodyRigSeveredComponent> ent, ref ComponentShutdown args)
    {
        HideSevered(ent);
    }

    /// <summary>Has a limb look like any of its kind again.</summary>
    private void HideSevered(EntityUid uid)
    {
        if (!_severed.Remove(uid, out var skin) || TerminatingOrDeleted(uid) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.RemoveLayer((uid, sprite), SeveredKey, false);
        _sprite.SetColor((uid, sprite), skin);
        for (var i = 0; sprite.TryGetLayer(i, out _); i++)
        {
            _sprite.LayerSetVisible((uid, sprite), i, true);
        }
    }

    private void ShowSevered(Entity<BodyRigSeveredComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp))
            return;

        var sprite = new Entity<SpriteComponent?>(ent, spriteComp);
        if (SeveredArt(ent.Comp) is not { } look)
        {
            // Not here yet, or taken back by the server for a body it no longer shows.
            HideSevered(ent);
            return;
        }

        _sprite.RemoveLayer(sprite, SeveredKey, false);
        var index = _sprite.AddRsiLayer(sprite, BodyRigVariant.BodyState, look.Art);
        _sprite.LayerMapSet(sprite, SeveredKey, index);
        _sprite.LayerSetOffset(sprite, index, look.Offset);
        _severed.TryAdd(ent, spriteComp.Color);
        HideSpecies(ent);
    }

    /// <summary>Shows the limbs of a body again, once its art arrives or is taken back.</summary>
    private void RefreshSevered(string hash)
    {
        var query = AllEntityQuery<BodyRigSeveredComponent>();
        while (query.MoveNext(out var uid, out var severed))
        {
            if (severed.Hash == hash)
                ShowSevered((uid, severed));
        }
    }

    /// <summary>Keeps the species' art of the limbs hidden, which other systems show and colour as they please.</summary>
    private void UpdateSevered()
    {
        ForgetGone(_severed);
        foreach (var uid in _severed.Keys)
        {
            HideSpecies(uid);
        }
    }

    private void HideSpecies(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || !_sprite.LayerMapTryGet((uid, sprite), SeveredKey, out var own, false))
            return;

        // The limb's skin colour, which its art has already.
        if (sprite.Color != Color.White)
        {
            _severed[uid] = sprite.Color;
            _sprite.SetColor((uid, sprite), Color.White);
        }

        for (var i = 0; sprite.TryGetLayer(i, out var layer); i++)
        {
            if (i != own && layer.Visible)
                _sprite.LayerSetVisible((uid, sprite), i, false);
        }
    }

    /// <summary>A limb's art and where it goes so that its middle is the limb's; null while it isn't here.</summary>
    private (RSI Art, Vector2 Offset)? SeveredArt(BodyRigSeveredComponent limb)
    {
        if (!TryGetBody(limb.Hash, out var rig) || limb.Part < 0 || limb.Part >= rig.Parts.Count)
            return null;

        var key = (limb.Hash, limb.Part, limb.Present, TintOf(rig, limb.Skin, limb.Eyes));
        if (_severedArt.TryGetValue(key, out var known))
            return known;

        if (key.Item4 != 0 || BodyRigRules.Takes(rig, BodyRigTint.Custom))
            rig = BodyRigRules.Tint(rig, limb.Skin, limb.Eyes);

        var showing = new bool[rig.Parts.Count];
        for (var i = 0; i < showing.Length; i++)
        {
            showing[i] = (limb.Present & 1UL << i) != 0;
        }

        var sheet = new byte[BodyRigRules.SheetBytes(rig.Canvas)];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            foreach (var depth in Enum.GetValues<BodyRigDepth>())
            {
                BodyRigBaker.Composite(rig, BodyRigBaker.Ordered(rig, showing, f, depth), f, sheet);
            }
        }

        var name = $"s{++_severedCount}";
        var drawn = new BodyRigArt(rig.Canvas, new[] { new BodyRigState(BodyRigVariant.BodyState, new[] { sheet }) }, true);
        if (LoadRsi(name, $"A limb of custom body {limb.Hash}", drawn) is not { } art)
            return null;

        if (_severedArt.Count >= MaxSevered)
            ForgetSevered();

        return _severedArt[key] = (art, MiddleOf(rig, sheet));
    }

    /// <summary>Lets go of the looks no limb shows.</summary>
    private void ForgetSevered()
    {
        var shown = new HashSet<RSI>();
        foreach (var uid in _severed.Keys)
        {
            if (TryComp<SpriteComponent>(uid, out var sprite)
                && _sprite.LayerMapTryGet((uid, sprite), SeveredKey, out var index, false)
                && sprite[index] is SpriteComponent.Layer { ActualRsi: { } rsi })
            {
                shown.Add(rsi);
            }
        }

        foreach (var (key, look) in _severedArt)
        {
            if (shown.Contains(look.Art))
                continue;

            Forget(look.Art);
            _severedArt.Remove(key);
        }
    }

    /// <summary>The offset that puts the middle of what a sheet shows from the front, or else from all sides, at the entity.</summary>
    private static Vector2 MiddleOf(BodyRigData rig, byte[] sheet)
    {
        var (left, top, right, bottom) = (rig.Canvas, rig.Canvas, -1, -1);
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var y = 0; y < rig.Canvas; y++)
            {
                for (var x = 0; x < rig.Canvas; x++)
                {
                    if (sheet[BodyRigRules.PixelIndex(rig.Canvas, f, x, y) + 3] == 0)
                        continue;

                    (left, top) = (Math.Min(left, x), Math.Min(top, y));
                    (right, bottom) = (Math.Max(right, x), Math.Max(bottom, y));
                }
            }

            if (right >= 0)
                break;
        }

        if (right < 0)
            return Vector2.Zero;

        var half = rig.Canvas / 2f;
        return new Vector2(half - (left + right + 1) / 2f, (top + bottom + 1) / 2f - half) / EyeManager.PixelsPerMeter;
    }
}
