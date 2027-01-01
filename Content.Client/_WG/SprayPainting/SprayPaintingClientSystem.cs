using Content.Shared._WG.SprayPainting.Components;
using Content.Shared.Decals;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.SprayPainting;

/// <summary>
/// Client side of Wolfgate's spray painting: decal catalogue and sprite recolouring.
/// </summary>
public sealed partial class SprayPaintingClientSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>
    /// Decals shown in the sandbox decal placer, reused for the spray painter.
    /// </summary>
    public List<SprayPaintingDecalEntry> DecalEntries { get; private set; } = new();

    public override void Initialize()
    {
        base.Initialize();

        CacheDecals();

        SubscribeLocalEvent<SprayPaintableComponent, ComponentStartup>(OnPaintableStartup);
        SubscribeLocalEvent<SprayPaintableComponent, AfterAutoHandleStateEvent>(OnPaintableState);
        SubscribeLocalEvent<SprayPaintableComponent, ComponentShutdown>(OnPaintableShutdown);

        _protos.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _protos.PrototypesReloaded -= OnPrototypesReloaded;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<DecalPrototype>())
            CacheDecals();
    }

    private void CacheDecals()
    {
        DecalEntries.Clear();

        foreach (var proto in _protos.EnumeratePrototypes<DecalPrototype>())
        {
            if (!proto.ShowMenu)
                continue;

            DecalEntries.Add(new SprayPaintingDecalEntry(
                proto.ID,
                _sprite.Frame0(proto.Sprite),
                proto.DefaultCustomColor));
        }

        DecalEntries.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.Ordinal));
    }

    private void OnPaintableStartup(Entity<SprayPaintableComponent> ent, ref ComponentStartup args)
    {
        ApplyColor(ent);
    }

    private void OnPaintableState(Entity<SprayPaintableComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        ApplyColor(ent);
    }

    private void OnPaintableShutdown(Entity<SprayPaintableComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.PaintSprite && TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetColor((ent, sprite), Color.White);
    }

    private void ApplyColor(Entity<SprayPaintableComponent> ent)
    {
        if (!ent.Comp.PaintSprite || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetColor((ent, sprite), ent.Comp.PaintedColor ?? Color.White);
    }
}

public sealed class SprayPaintingDecalEntry
{
    public string Id;
    public Texture Icon;
    public bool CustomColor;

    public SprayPaintingDecalEntry(string id, Texture icon, bool customColor)
    {
        Id = id;
        Icon = icon;
        CustomColor = customColor;
    }
}
