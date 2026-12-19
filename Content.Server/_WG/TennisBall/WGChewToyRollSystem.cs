using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.TennisBall;
using Content.Shared.Damage;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.TennisBall;

/// <summary>
/// Rolls each chew of a worn chew toy (QOL 505): nearly always a squeak or crunch, sometimes a bitten tongue, a dropped
/// toy or a toy bitten clean through.
/// </summary>
public sealed partial class WGChewToyRollSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChewToyComponent, WGChewToyEvent>(OnChew);
    }

    private void OnChew(Entity<WGChewToyComponent> ent, ref WGChewToyEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Chew(ent, args.Performer, _random.NextFloat());
    }

    /// <summary>Resolves one chew by the wearer for a roll in [0, 1): break, then drop, then a bitten tongue, else a chew.</summary>
    public void Chew(Entity<WGChewToyComponent> ent, EntityUid wearer, float roll)
    {
        var comp = ent.Comp;
        var who = Identity.Entity(wearer, EntityManager);

        if (roll < comp.BreakChance)
        {
            _audio.PlayPvs(comp.BreakSound, wearer);
            Popup(wearer, "wg-chew-toy-break-self", "wg-chew-toy-break-others", who, ent, PopupType.MediumCaution);
            QueueDel(ent);
            return;
        }

        roll -= comp.BreakChance;
        if (roll < comp.DropChance)
        {
            if (_inventory.TryGetContainingSlot(ent.Owner, out var slot))
                _inventory.TryUnequip(wearer, slot.Name, silent: true, force: true);
            Popup(wearer, "wg-chew-toy-drop-self", "wg-chew-toy-drop-others", who, ent, PopupType.Small);
            return;
        }

        _audio.PlayPvs(comp.Squeak ? comp.SqueakSound : comp.ChewSound, wearer);

        roll -= comp.DropChance;
        if (roll < comp.BiteChance)
        {
            _damage.TryChangeDamage(wearer, comp.BiteDamage, origin: ent, canSever: false,
                targetPart: TargetBodyPart.Head);
            Popup(wearer, "wg-chew-toy-bite-self", "wg-chew-toy-bite-others", who, ent, PopupType.MediumCaution);
        }
    }

    private void Popup(EntityUid wearer, string self, string others, EntityUid who, EntityUid toy, PopupType type)
    {
        _popup.PopupEntity(Loc.GetString(self, ("toy", toy)), wearer, wearer, type);
        _popup.PopupEntity(Loc.GetString(others, ("wearer", who), ("toy", toy)), wearer, Filter.PvsExcept(wearer), true,
            type);
    }
}
