using System.Linq;
using System.Text;
using Content.Server._WG.Headshot;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Shared._WG.CustomItems;
using Content.Shared._WG.ExamineCard;
using Content.Shared._WG.Genitals;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.Roles;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.CustomItems;

/// <summary>
/// The names and descriptions players give their loadout items: puts them on the item at spawn, logs them, and shows them
/// to whoever examines the item or its wearer.
/// </summary>
public sealed partial class WGCustomItemSystem : EntitySystem
{
    [Dependency] private GenitalCoverageSystem _coverage = default!;
    [Dependency] private HeadshotSystem _headshot = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private const string InnerSlot = "jumpsuit";
    private const string OuterSlot = "outerClothing";

    /// <summary>Every slot whose item shows on a person: the examine card's, then the ones it leaves out. Pockets and the wallet don't.</summary>
    public static readonly string[] VisibleSlots =
    [
        ..SharedExamineCardSystem.Slots,
        "neck2", "neck3", "balaclava", "leftarmband", "rightarmband", "helmetcover", "helmetattachment",
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGCustomItemComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCustomItemComponent, GetVerbsEvent<Verb>>(OnItemVerbs);
        SubscribeLocalEvent<WGCustomItemOwnerComponent, GetVerbsEvent<Verb>>(OnOwnerVerbs);
        SubscribeLocalEvent<WGCustomItemOwnerComponent, PlayerAttachedEvent>(OnOwnerAttached);
    }

    #region Spawning

    /// <summary>
    /// Puts a player's name and description on an item they spawned with, cleaned again, and logs it. Text with a blocked
    /// word leaves the item plain.
    /// </summary>
    public void Apply(EntityUid wearer, EntityUid item, string? name, string? description)
    {
        name = WGCustomItemRules.Clean(name, WGCustomItemRules.MaxNameLength);
        description = WGCustomItemRules.Clean(description, WGCustomItemRules.MaxDescriptionLength);
        if (name == null && description == null)
            return;

        var owner = EnsureComp<WGCustomItemOwnerComponent>(wearer);
        var note = new WGCustomItemNote(item, new WGCustomItemLine(RealName(item), name, description),
            IsBlocked(name) || IsBlocked(description));

        if (!note.Refused)
        {
            var custom = EnsureComp<WGCustomItemComponent>(item);
            custom.CustomName = name;
            custom.CustomDescription = description;
            owner.Items.Add(item);
        }

        if (TryComp<ActorComponent>(wearer, out var actor))
            Report(wearer, actor.PlayerSession, note);
        else
            owner.Pending.Add(note);
    }

    /// <summary>
    /// Puts a player's text on the items inside those they just spawned with, each on every copy of its item. The items in
    /// <paramref name="spawned"/> themselves are left alone, also when one lies in another.
    /// </summary>
    public void ApplyNested(EntityUid wearer, IReadOnlyCollection<EntityUid> spawned, IEnumerable<WGNestedItemText> texts)
    {
        var left = new Dictionary<string, WGNestedItemText>();
        foreach (var text in texts)
        {
            left.TryAdd(text.Item.Id, text);
        }

        var holders = spawned.ToList();
        for (var depth = 0; depth < WGCustomItemRules.MaxDepth; depth++)
        {
            var inside = holders
                .Where(h => !TerminatingOrDeleted(h) && HasComp<ContainerManagerComponent>(h))
                .SelectMany(h => _container.GetAllContainers(h))
                .SelectMany(c => c.ContainedEntities)
                .Where(i => !spawned.Contains(i))
                .ToList();

            foreach (var item in inside)
            {
                if (HasComp<WGCustomItemComponent>(item)
                    || MetaData(item).EntityPrototype?.ID is not { } id
                    || !left.TryGetValue(id, out var text))
                    continue;

                Apply(wearer, item, text.Name, text.Description);

                // Refused for a blocked word: the player is told once, not for every copy.
                if (!HasComp<WGCustomItemComponent>(item))
                    left.Remove(id);
            }

            holders = inside;
        }
    }

    private void OnOwnerAttached(Entity<WGCustomItemOwnerComponent> ent, ref PlayerAttachedEvent args)
    {
        foreach (var note in ent.Comp.Pending)
        {
            Report(ent, args.Player, note);
        }

        ent.Comp.Pending.Clear();
    }

    private void Report(EntityUid wearer, ICommonSession player, WGCustomItemNote note)
    {
        var line = note.Line;
        if (!note.Refused)
        {
            _adminLog.Add(LogType.Identity, LogImpact.Low,
                $"{ToPrettyString(wearer):player} spawned with {ToPrettyString(note.Uid):entity} named \"{line.Name}\" and described as \"{line.Description}\"");
            return;
        }

        _adminLog.Add(LogType.Identity, LogImpact.Medium,
            $"{ToPrettyString(wearer):player} was refused a blocked word on {ToPrettyString(note.Uid):entity}, named \"{line.Name}\" and described as \"{line.Description}\"");
        _chat.DispatchServerMessage(player, Loc.GetString("wg-custom-item-refused", ("item", line.Item)));
    }

    /// <summary>Whether text holds a word the server blocks, matched the way custom job titles are.</summary>
    private bool IsBlocked(string? text)
    {
        var blocked = _cfg.GetCVar(WGCustomItemCVars.BlockedWords);
        if (text == null || string.IsNullOrWhiteSpace(blocked))
            return false;

        // Any sign between two words splits them, so none can glue a blocked word to its neighbour.
        var words = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            words.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        return CustomJobTitleRules.ContainsAny(words.ToString(), blocked.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    #endregion

    #region Examining

    private void OnExamined(Entity<WGCustomItemComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !MayRead(ent, args.Examiner))
            return;

        using (args.PushGroup(nameof(WGCustomItemComponent), 10))
        {
            foreach (var line in LineOf(ent).ExamineLines())
            {
                args.PushMarkup(line);
            }
        }
    }

    /// <summary>Lists the custom items in view on a character in their examine text, for when the examine card is off.</summary>
    public void PushWorn(EntityUid wearer, ExaminedEvent args)
    {
        var items = InView(wearer);
        if (items.Count == 0)
            return;

        using (args.PushGroup(nameof(WGCustomItemOwnerComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-custom-item-worn-heading"));
            foreach (var line in items.SelectMany(i => i.WornLines()))
            {
                args.PushMarkup(line);
            }
        }
    }

    /// <summary>
    /// The custom items others can make out on a character: held, or worn in a slot that shows with nothing over
    /// it. None while their identity is hidden, as a name can give it away.
    /// </summary>
    public List<WGCustomItemLine> InView(EntityUid wearer)
    {
        var lines = new List<WGCustomItemLine>();
        if (!ShowsIdentity(wearer))
            return lines;

        foreach (var slot in VisibleSlots)
        {
            if (_inventory.TryGetSlotEntity(wearer, slot, out var worn)
                && TryComp<WGCustomItemComponent>(worn, out var custom)
                && !IsCovered(wearer, slot))
                lines.Add(LineOf((worn.Value, custom)));
        }

        if (!HasComp<HandsComponent>(wearer))
            return lines;

        foreach (var held in _hands.EnumerateHeld(wearer))
        {
            if (TryComp<WGCustomItemComponent>(held, out var custom))
                lines.Add(LineOf((held, custom)));
        }

        return lines;
    }

    /// <summary>
    /// Whether an examiner may read an item's text. On someone else it follows the same rules as their card. An item in a
    /// bag only gets here with the bag open, as the examine's details range asks for that.
    /// </summary>
    private bool MayRead(EntityUid item, EntityUid examiner)
    {
        var inner = item;
        while (_container.TryGetContainingContainer((inner, null, null), out var container))
        {
            var holder = container.Owner;
            if (holder == examiner)
                return true;

            if (HasComp<InventoryComponent>(holder) || HasComp<HandsComponent>(holder))
                return ShowsIdentity(holder) && (inner != item || InPlainView(holder, item));

            inner = holder;
        }

        return true;
    }

    private bool InPlainView(EntityUid holder, EntityUid item)
    {
        if (_hands.EnumerateHeld(holder).Contains(item))
            return true;

        return _inventory.TryGetContainingSlot(item, out var slot)
               && Array.IndexOf(VisibleSlots, slot.Name) >= 0
               && !IsCovered(holder, slot.Name);
    }

    /// <summary>The same rule as the character's description: their face shows, and so does their real name.</summary>
    private bool ShowsIdentity(EntityUid uid)
    {
        return _headshot.IsFaceVisible(uid) && Identity.Name(uid, EntityManager) == Name(uid);
    }

    /// <summary>Whether outer clothing hides the slot: a closed coat or suit hides the jumpsuit, a vest or open coat doesn't.</summary>
    private bool IsCovered(EntityUid wearer, string slot)
    {
        return slot == InnerSlot
               && _inventory.TryGetSlotEntity(wearer, OuterSlot, out var outer)
               && _coverage.GetItemRegions(outer.Value) == GenitalRegion.All;
    }

    private WGCustomItemLine LineOf(Entity<WGCustomItemComponent> ent)
    {
        return new WGCustomItemLine(RealName(ent), ent.Comp.CustomName, ent.Comp.CustomDescription);
    }

    /// <summary>What the item is by its prototype, whatever a label or a hand has renamed it to since.</summary>
    private string RealName(EntityUid uid)
    {
        return MetaData(uid).EntityPrototype?.Name ?? Name(uid);
    }

    #endregion

    #region Admin

    private void OnItemVerbs(Entity<WGCustomItemComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddClearVerb(args, "wg-custom-item-admin-clear", new List<EntityUid> { ent });
    }

    private void OnOwnerVerbs(Entity<WGCustomItemOwnerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddClearVerb(args, "wg-custom-item-admin-clear-all", ent.Comp.Items);
    }

    private void AddClearVerb(GetVerbsEvent<Verb> args, string text, List<EntityUid> items)
    {
        if (!items.Any(HasComp<WGCustomItemComponent>)
            || !TryComp<ActorComponent>(args.User, out var actor)
            || !_admin.HasAdminFlag(actor.PlayerSession, AdminFlags.Admin))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(text),
            Category = VerbCategory.Admin,
            Impact = LogImpact.Medium,
            ConfirmationPopup = true,
            Act = () =>
            {
                foreach (var item in items)
                {
                    Clear(item, user);
                }
            },
        });
    }

    /// <summary>Takes a player's name and description off an item for this round. Their saved loadout keeps them.</summary>
    public void Clear(EntityUid item, EntityUid user)
    {
        if (!TryComp<WGCustomItemComponent>(item, out var custom))
            return;

        _adminLog.Add(LogType.Identity, LogImpact.Medium,
            $"{ToPrettyString(user):actor} cleared the name \"{custom.CustomName}\" and description \"{custom.CustomDescription}\" from {ToPrettyString(item):target}");
        RemComp<WGCustomItemComponent>(item);
    }

    #endregion
}
