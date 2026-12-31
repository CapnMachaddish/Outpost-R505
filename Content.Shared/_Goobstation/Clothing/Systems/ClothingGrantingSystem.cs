using Content.Shared._Goobstation.Clothing.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory.Events;
using Content.Shared.Tag;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing; // WOLFGATE(Modsuits)
using YamlDotNet.Core.Tokens;

namespace Content.Shared._Goobstation.Clothing.Systems;
public sealed partial class ClothingGrantingSystem : EntitySystem
{
    [Dependency] private ISerializationManager _serializationManager = default!;
    [Dependency] private TagSystem _tagSystem = default!;
    [Dependency] private IGameTiming _timing = default!; // WOLFGATE(Modsuits)

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClothingGrantComponentComponent, GotEquippedEvent>(OnCompEquip);
        SubscribeLocalEvent<ClothingGrantComponentComponent, GotUnequippedEvent>(OnCompUnequip);

        SubscribeLocalEvent<ClothingGrantTagComponent, GotEquippedEvent>(OnTagEquip);
        SubscribeLocalEvent<ClothingGrantTagComponent, GotUnequippedEvent>(OnTagUnequip);
    }

    // Monolith Cleanup - Below
    private void OnCompEquip(EntityUid uid, ClothingGrantComponentComponent component, GotEquippedEvent args)
    {
        if (!TryComp<ClothingComponent>(uid, out var clothing))
            return;

        if (!clothing.Slots.HasFlag(args.SlotFlags))
            return;

        foreach (var (name, data) in component.Components)
        {
            var newComp = (Component) Factory.GetComponent(name);

            // WOLFGATE(Modsuits): a networked grant being applied from server state is the state's to add
            if (HasComp(args.Equipee, newComp.GetType()) || LeftToState(newComp.GetType()))
                continue;

            object? temp = newComp;
            _serializationManager.CopyTo(data.Component, ref temp);
            EntityManager.AddComponent(args.Equipee, (Component)temp!);

            component.Active[name] = true; // Goobstation
        }
    }

    private void OnCompUnequip(EntityUid uid, ClothingGrantComponentComponent component, GotUnequippedEvent args)
    {
        foreach (var (name, _) in component.Components)
        {
            if (!component.Active.TryGetValue(name, out var active) || !active) // WOLFGATE(AdminTech): the entry stays behind as false once a grant is taken back
                continue;

            var newComp = (Component) Factory.GetComponent(name);
            if (LeftToState(newComp.GetType())) // WOLFGATE(Modsuits): the server's state removes it
                continue;

            if (!WgPassOn(args.Equipee, uid, name)) // WOLFGATE(AdminTech): other worn clothing that grants it keeps it
                RemComp(args.Equipee, newComp.GetType());
            component.Active[name] = false;
        }
    }

    // WOLFGATE(Modsuits) START: a client resetting its prediction walks the wearer's networked components, so none may change
    /// <summary>Whether server state being applied carries this grant itself, being a networked component.</summary>
    private bool LeftToState(Type type)
    {
        return _timing.ApplyingState && Factory.GetRegistration(type).NetID != null;
    }
    // WOLFGATE END


    private void OnTagEquip(EntityUid uid, ClothingGrantTagComponent component, GotEquippedEvent args)
    {
        if (!TryComp<ClothingComponent>(uid, out var clothing))
            return;

        if (!clothing.Slots.HasFlag(args.SlotFlags))
            return;

        EnsureComp<TagComponent>(args.Equipee);
        _tagSystem.AddTag(args.Equipee, component.Tag);

        component.IsActive = true;
    }

    private void OnTagUnequip(EntityUid uid, ClothingGrantTagComponent component, GotUnequippedEvent args)
    {
        if (!component.IsActive)
            return;

        _tagSystem.RemoveTag(args.Equipee, component.Tag);

        component.IsActive = false;
    }
}
