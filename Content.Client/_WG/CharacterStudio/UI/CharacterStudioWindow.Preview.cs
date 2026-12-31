using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.GearMounts;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Underwear;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client._WG.CharacterStudio.UI;

// The character as the game draws it: four dolls in an outfit, which also pick the facing, an undressed one the
// canvas draws under the art, and what the body can do and what is wrong with it.
public sealed partial class CharacterStudioWindow
{
    /// <summary>How long after an edit the dolls catch up with it.</summary>
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(120);

    /// <summary>Slots the preview can strip, in the order their toggles show.</summary>
    private static readonly string[] PreviewSlots =
        { "jumpsuit", "outerClothing", "gloves", "shoes", "head", "eyes", "mask", "ears", "neck", "back", "belt", "id" };

    /// <summary>What the plain outfit is made of, and where it is in the list.</summary>
    private static readonly ProtoId<StartingGearPrototype> PlainGear = "WGStudioPlainGear";

    private const int PlainOutfit = 1;

    private readonly EntityUid?[] _dolls = new EntityUid?[BodyRigRules.Facings];
    private readonly StudioDollView[] _views = new StudioDollView[BodyRigRules.Facings];
    private readonly ContainerButton[] _facingButtons = new ContainerButton[BodyRigRules.Facings];
    private readonly HashSet<string> _stripped = new();
    private readonly List<JobPrototype?> _outfits = new();

    /// <summary>The markings worn by the dolls that are not saved as they are, by key: the art and what it is kept under.</summary>
    private readonly Dictionary<int, (CustomMarkingArt Art, string? Key)> _drafts = new();

    private OptionButton _outfit = default!;
    private CheckBox _raised = default!;
    private CheckBox _hat = default!;
    private CheckBox _underwear = default!;

    /// <summary>The garments the dolls were made to keep on while the rest is hidden.</summary>
    private UnderwearSlot _keptOn;
    private Label _summary = default!;
    private Button _errorButton = default!;
    private Button _tasksButton = default!;
    private Label _status = default!;

    /// <summary>Opens the export folder, shown while the status says a file was saved there.</summary>
    private Button _openFolder = default!;

    /// <summary>The undressed doll the canvas draws, wearing every marking but the one picked.</summary>
    private EntityUid? _body;

    /// <summary>What the body is kept under for the dolls: the last one that could be drawn.</summary>
    private string? _localKey;

    private BodyRigData? _localBody;

    /// <summary>The character the dolls were made of.</summary>
    private HumanoidCharacterProfile? _dollsOf;

    /// <summary>Whether the dolls were made with a custom body.</summary>
    private bool _dollsCustom;

    private bool _previewDue;

    /// <summary>Whether the body open can't be drawn, so the dolls keep the last that could.</summary>
    private bool _stale;

    /// <summary>What is left to do on the body.</summary>
    private List<StudioTask> _taskList = new();

    /// <summary>The task the error shown is about.</summary>
    private StudioTask? _fault;

    /// <summary>What the checklist in the inspector shows, to make it again only when that changed.</summary>
    private readonly List<string> _taskTexts = new();

    private Control BuildPreview()
    {
        var group = new ButtonGroup();
        var row = Row();
        row.SeparationOverride = 8;
        for (var i = 0; i < BodyRigRules.Facings; i++)
        {
            var facing = i;
            _views[i] = new StudioDollView(_entMan, Directions[i]);
            _facingButtons[i] = new ContainerButton
            {
                StyleClasses = { ContainerButton.StyleClassButton, StyleWolfgate.StyleClassCreatorToggle },
                ToggleMode = true,
                Group = group,
                Pressed = i == 0,
                ToolTip = Loc.GetString(FacingNames[i]),
                Children = { _views[i] },
            };
            _facingButtons[i].OnPressed += _ => SetFacing(facing);
            row.AddChild(_facingButtons[i]);
        }

        _outfit = new OptionButton { MinWidth = 160 };
        _outfits.Add(null);
        _outfit.AddItem(Loc.GetString("wg-character-studio-outfit-none"), 0);
        _outfits.Add(null);
        _outfit.AddItem(Loc.GetString("wg-character-studio-outfit-plain"), PlainOutfit);
        foreach (var job in _proto.EnumeratePrototypes<JobPrototype>()
                     .Where(j => j.SetPreference && j.JobEntity == null && j.JobPreviewEntity == null && j.StartingGear != null)
                     .OrderBy(j => j.LocalizedName))
        {
            _outfit.AddItem(job.LocalizedName, _outfits.Count);
            _outfits.Add(job);
        }

        _outfit.OnItemSelected += args =>
        {
            _outfit.SelectId(args.Id);
            RebuildDolls();
        };

        _raised = Check("wg-character-studio-raised", "wg-character-studio-raised-tooltip", false, on =>
        {
            // It goes where the hat is.
            if (on)
            {
                _hat.Pressed = true;
                _stripped.Remove("head");
            }

            RebuildDolls();
        });

        _underwear = Check("wg-character-studio-underwear", "wg-character-studio-underwear-tooltip", true, _ => RebuildDolls());

        // Both separations are the same: GridContainer measures with them and then arranges with them swapped.
        var slots = new GridContainer { Columns = 6, HSeparationOverride = 6, VSeparationOverride = 6 };
        foreach (var slot in PreviewSlots)
        {
            var check = Check($"wg-character-studio-slot-{slot.ToLowerInvariant()}", "wg-character-studio-slot-tooltip", true, on =>
            {
                if (on)
                    _stripped.Remove(slot);
                else
                    _stripped.Add(slot);

                RebuildDolls();
            });
            slots.AddChild(check);
            if (slot == "head")
                _hat = check;
        }

        _summary = new Label { ClipText = true, HorizontalExpand = true, MouseFilter = MouseFilterMode.Pass };
        _errorButton = new Button { Visible = false, ClipText = true, HorizontalExpand = true, StyleClasses = { "Caution" } };
        _errorButton.OnPressed += _ =>
        {
            if (_fault is { } task)
                GoTo(task);
        };
        _tasksButton = TextButton("wg-character-studio-tasks-none", () =>
        {
            // The species' own body has no list in the inspector, as only organs can be wrong with it.
            SetMode(_doc.Body == null ? StudioMode.Organs : StudioMode.Draw);
            Pick(StudioPick.Body);
        });
        _status = new Label { ClipText = true, HorizontalExpand = true };
        _openFolder = TextButton("wg-character-studio-open-folder", () => _res.UserData.OpenOsWindow(ExportFolder));
        _openFolder.Visible = false;
        var side = Column(
            Row(FieldLabel("wg-character-studio-outfit"), _outfit, _raised, _underwear, _tasksButton, _statsButton),
            slots,
            _summary,
            _errorButton,
            Row(_status, _openFolder));
        side.HorizontalExpand = true;
        side.SeparationOverride = 2;
        row.AddChild(side);
        return row;
    }

    private void ShutdownPreview()
    {
        DeleteDolls();
        if (_localKey != null)
            _bodies.ForgetLocal(_localKey);

        _localKey = null;
        foreach (var (_, key) in _drafts.Values)
        {
            if (key != null)
                _markings.ForgetDraft(key);
        }

        _drafts.Clear();
        ForgetOldDrafts();
    }

    /// <summary>Has the dolls catch up with the document shortly, together with the edits made until then.</summary>
    private void SchedulePreview()
    {
        ScheduleDraft();
        if (_previewDue || _closed.IsCancellationRequested)
            return;

        _previewDue = true;
        Timer.Spawn(PreviewDelay, RefreshPreview, _closed.Token);
    }

    private void RefreshPreview()
    {
        _previewDue = false;
        if (_body == null || (_doc.Body != null) != _dollsCustom)
        {
            RebuildDolls();
            return;
        }

        _keptOn = WorkedGarment;
        var old = RegisterBody();
        foreach (var doll in _dolls.Concat(_outfitDolls).Append(_mover))
        {
            Dress(doll);
        }

        // Only a doll that wears a custom body can be turned, which these may do from now on.
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (_dolls[f] is { } doll)
                _bodies.SetFacing(doll, Directions[f]);
        }

        FinishDolls(old);
    }

    /// <summary>Dresses the canvas' doll after the others, forgets what they all wore before and shows them.</summary>
    /// <param name="old">What the body was kept under before, as <see cref="RegisterBody"/> gave it.</param>
    private void FinishDolls(string? old)
    {
        DressBody();
        _bodies.SetFacing(_body!.Value, Directions[Facing]);
        if (old != null)
            _bodies.ForgetLocal(old);

        ForgetOldDrafts();
        _bakedArt = _committed;
        OnBodyShown?.Invoke(); // WOLFGATE(RaceProtogen): the visor window shows the body too
        ShowPoses();
        FollowMover();
        UpdateStack();
        UpdateDrawing();
    }

    /// <summary>
    /// Keeps the body as it is now for the dolls to wear. One the rules refuse for anything but its size keeps the
    /// dolls in the last that could be drawn. Returns what the body was kept under before, to be forgotten.
    /// </summary>
    private string? RegisterBody()
    {
        if (_doc.Body is not { } body)
        {
            SetStale(false);
            var gone = _localKey;
            _localKey = null;
            _localBody = null;
            return gone;
        }

        if (ReferenceEquals(body, _localBody))
            return null;

        var drawable = BodyRigRules.IsDrawable(BodyRigRules.Validate(StudioDocument.Copy(body), BodyRigRules.Limits.Widest));
        SetStale(!drawable);
        if (!drawable)
            return null;

        var old = _localKey;
        _localKey = _bodies.RegisterLocal(body);
        _localBody = body;
        return old;
    }

    /// <summary>Says while the dolls show an older body than the one open, which nothing else would.</summary>
    private void SetStale(bool stale)
    {
        if (stale == _stale)
            return;

        _stale = stale;
        SetStatus(stale ? Loc.GetString("wg-character-studio-dolls-stale") : string.Empty, stale);
    }

    /// <summary>Makes every doll again, for what they are dressed in or the kind of body they have.</summary>
    private void RebuildDolls()
    {
        DeleteDolls();
        ReadCharacter();
        if (_character == null)
            return;

        _dollsOf = _character;
        _keptOn = WorkedGarment;
        var old = RegisterBody();
        _dollsCustom = _doc.Body != null;
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            var doll = MakeDoll();
            _dolls[f] = doll;
            _views[f].Doll = doll;
            _bodies.SetFacing(doll, Directions[f]);
        }

        if (_movementOpen && _doc.Body != null)
            _mover = MakeDoll();

        MakeOutfitDolls(Bare(_character));
        _body = _lobby.LoadProfileEntity(Bare(_character), null, false);
        FinishDolls(old);
        if (_doc.Body is { } body)
            FillClothing(body);

        // What anatomy there is to place is read off them.
        FillAnchors();
    }

    /// <summary>The character without its own body and markings, as the studio puts those it has open on the dolls.</summary>
    private static HumanoidCharacterProfile Bare(HumanoidCharacterProfile character)
    {
        return character.WithBodyRig(null).WithCustomMarkings(new List<CustomMarking>());
    }

    /// <summary>Makes a doll in the outfit picked, with the open body and markings on.</summary>
    private EntityUid MakeDoll()
    {
        var job = _outfits[_outfit.SelectedId];
        var inventory = _entMan.System<InventorySystem>();
        // The suit would cover the uniform worked on.
        var stripped = new HashSet<string>(_stripped);
        if (_mode == StudioMode.Clothing && _perGarment && BodyRigRules.WarpedSlots[_garment] != "outerClothing")
            stripped.Add("outerClothing");

        var doll = _lobby.LoadProfileEntity(Bare(_character!), job, job != null);
        if (_outfit.SelectedId == PlainOutfit)
            EquipGear(doll, PlainGear);

        foreach (var slot in stripped)
        {
            Strip(inventory, doll, slot);
        }

        if (_raised.Pressed)
            Raise(doll, stripped);

        Dress(doll);
        return doll;
    }

    private void EquipGear(EntityUid doll, ProtoId<StartingGearPrototype> gear)
    {
        var inventory = _entMan.System<InventorySystem>();
        foreach (var (slot, item) in _proto.Index(gear).Equipment)
        {
            Equip(inventory, doll, _entMan.Spawn(item, MapCoordinates.Nullspace), slot);
        }
    }

    /// <summary>
    /// Puts up what a doll's clothing has folded away, such as a hardsuit's helmet, in place of what is worn there. A
    /// doll's clothing has none of it, as only the server makes it.
    /// </summary>
    private void Raise(EntityUid doll, HashSet<string>? without = null)
    {
        var inventory = _entMan.System<InventorySystem>();
        var pieces = new Dictionary<string, EntProtoId>();
        var worn = inventory.GetSlotEnumerator(doll);
        while (worn.NextItem(out var item, out var slot))
        {
            if (_entMan.TryGetComponent<ModSuitComponent>(item, out var mod) && slot.Name == "back")
            {
                foreach (var (at, piece) in mod.Parts)
                {
                    pieces[at] = piece;
                }
            }

            if (!_entMan.TryGetComponent<ToggleableClothingComponent>(item, out var toggle) || (slot.SlotFlags & toggle.RequiredFlags) == 0)
                continue;

            foreach (var (at, piece) in toggle.ClothingPrototypes)
            {
                pieces[at] = piece;
            }

            if (toggle.ClothingPrototype is { } single && toggle.Slot.Length > 0)
                pieces.TryAdd(toggle.Slot, single);
        }

        foreach (var (slot, piece) in pieces)
        {
            if (without?.Contains(slot) == true)
                continue;

            Strip(inventory, doll, slot);
            var raised = _entMan.Spawn(piece, MapCoordinates.Nullspace);
            // A modsuit's parts are drawn sealed, as they are in use.
            if (_entMan.HasComponent<ModPartComponent>(raised))
                _entMan.System<SharedAppearanceSystem>().SetData(raised, ModSuitVisuals.Sealed, true);

            Equip(inventory, doll, raised, slot);
        }
    }

    /// <summary>Puts an item made for a doll on it, or deletes it when it doesn't go on.</summary>
    private void Equip(InventorySystem inventory, EntityUid doll, EntityUid item, string slot)
    {
        if (!inventory.TryEquip(doll, item, slot, true, true))
            _entMan.DeleteEntity(item);
    }

    /// <summary>Takes off what a doll wears in a slot and what that holds up, and deletes it.</summary>
    private void Strip(InventorySystem inventory, EntityUid doll, string slot)
    {
        if (!inventory.TryGetSlotEntity(doll, slot, out _) || !inventory.TryGetSlots(doll, out var slots))
            return;

        // It would come off along with it, and be left in nullspace.
        foreach (var held in slots)
        {
            if (held.DependsOn == slot)
                Strip(inventory, doll, held.Name);
        }

        if (inventory.TryUnequip(doll, slot, out var item, silent: true, force: true, reparent: false))
            _entMan.DeleteEntity(item.Value);
    }

    /// <summary>Has the canvas' doll wear what it should while this layer is picked.</summary>
    private void DressBody()
    {
        Dress(_body);
        UpdateBody();
    }

    /// <summary>Puts the open body and markings on a doll; the canvas' goes without hidden ones and the one drawn on.</summary>
    private void Dress(EntityUid? uid)
    {
        if (uid is not { } doll || !_entMan.TryGetComponent<HumanoidAppearanceComponent>(doll, out var humanoid))
            return;

        var worn = new List<CustomMarking>();
        foreach (var marking in _doc.Markings)
        {
            if (uid == _body && (marking.Key == PickedMarking?.Key || _hiddenMarkings.Contains(marking.Key))
                || !CustomMarkingRules.HasRoom(worn, marking.Placement, MaxWorn))
                continue;

            if (DraftOf(marking) is { } key)
                worn.Add(new CustomMarking(key, marking.Placement, marking.Sides));
        }

        humanoid.CustomMarkings = worn;
        humanoid.ClientSocksDrawn = uid == _body && PickedMarking?.Placement == CustomMarkingPlacement.UndergarmentSocks;
        humanoid.BodyRig = _doc.Body == null ? null : _localKey;
        if (_character != null)
        {
            humanoid.BodyRigUnderwear = _character.BodyRig == null || _character.BodyRigUnderwear;
            // For the view only: the character keeps what it starts the shift with.
            var shown = _underwear.Pressed ? _character : _character.WithUnderwearShown(UnderwearSlot.All & ~WorkedGarment, false);
            shown.ApplyUnderwearDefaults(humanoid);
        }

        humanoid.BodyRigPresent = ulong.MaxValue;
        _bodies.Refresh(doll);
        DressVisor(doll); // WOLFGATE(RaceProtogen): the visor as it was changed beside the studio
        if (uid != _body)
            DressMounts(doll);
    }

    /// <summary>The garment being drawn or fitted, which stays on while underwear is hidden.</summary>
    private UnderwearSlot WorkedGarment => PickedMarking != null
        ? UnderwearSlots.Of(Placement)
        : PickedAnchor?.Slot switch
        {
            BodyRigAnchorSlot.Undershirt => UnderwearSlot.Top,
            BodyRigAnchorSlot.Bottoms => UnderwearSlot.Bottom,
            BodyRigAnchorSlot.Socks => UnderwearSlot.Socks,
            _ => UnderwearSlot.None,
        };

    /// <summary>While underwear is hidden, has the dolls put on the garment worked on now and take off the one before.</summary>
    private void FollowGarment()
    {
        if (!_underwear.Pressed && _keptOn != WorkedGarment)
            RebuildDolls();
    }

    /// <summary>Puts gear on a doll's mounts, if it wears an outfit to go with it.</summary>
    private void DressMounts(EntityUid doll)
    {
        var mounts = _entMan.System<WGGearMountSystem>();
        var inventory = _entMan.System<InventorySystem>();
        var wanted = _localBody == null ? new List<WGGearMount>() : mounts.MountsOf(_localBody);
        if (_entMan.TryGetComponent<InventoryComponent>(doll, out var worn))
        {
            foreach (var slot in worn.WgMountSlots)
            {
                Strip(inventory, doll, slot.Name);
            }
        }

        mounts.SetMounts(doll, wanted);
        if (_outfit.SelectedId == 0)
            return;

        foreach (var mount in wanted)
        {
            if (_proto.Index(mount.Type).Sample is { } sample)
                Equip(inventory, doll, _entMan.Spawn(sample, MapCoordinates.Nullspace), mount.Slot);
        }
    }

    /// <summary>What a marking is drawn from: its hash while it is saved as it is, otherwise a draft made of its art.</summary>
    private string? DraftOf(StudioMarking marking)
    {
        if (marking.Hash != null)
            return marking.Hash;

        if (marking.Art is not { } art)
            return null;

        if (_drafts.TryGetValue(marking.Key, out var draft) && ReferenceEquals(draft.Art, art))
            return draft.Key;

        // The one before stays until every doll has moved on from it.
        if (draft.Key != null)
            _oldDrafts.Add(draft.Key);

        var key = art.IsBlank() && !art.HasErase() ? null : _markings.RegisterDraft(art);
        _drafts[marking.Key] = (art, key);
        return key;
    }

    private readonly List<string> _oldDrafts = new();

    private void ForgetOldDrafts()
    {
        foreach (var key in _oldDrafts)
        {
            _markings.ForgetDraft(key);
        }

        _oldDrafts.Clear();
    }

    private void DeleteDolls()
    {
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            if (_dolls[f] is { } doll)
                _entMan.DeleteEntity(doll);

            _dolls[f] = null;
            _views[f].Doll = null;
        }

        DeleteOutfitDolls();
        DeleteMover();
        var body = _body;
        _body = null;
        UpdateBody();
        if (body is { } undressed)
            _entMan.DeleteEntity(undressed);
    }

    /// <summary>Shows the canvas, the frames and the colour picker the doll as the view options have it.</summary>
    private void UpdateBody()
    {
        var shown = _showBody.Pressed ? _body : null;
        var erase = ErasesBody ? _erase : null;
        var hideHair = !_showHair.Pressed;
        _canvas.Body = shown;
        _canvas.Erase = erase;
        _canvas.HideHair = hideHair;
        _canvas.Placement = Placement;
        _sampler.Body = shown;
        _sampler.Erase = erase;
        _sampler.HideHair = hideHair;
        _sampler.Placement = Placement;
        foreach (var preview in _frameStrip.Previews)
        {
            SetUpPreview(preview);
        }

        FaceOutfitDolls();
        foreach (var view in _views.Concat(_outfitViews))
        {
            view.Canvas = _doc.Body?.Canvas ?? BodyRigRules.FrameSize;
            view.Frame = _doc.Body is { } body ? new Vector2i(body.FrameX, body.FrameY) : Vector2i.Zero;
        }
    }

    /// <summary>Shows a small picture over the body as the canvas shows it.</summary>
    private void SetUpPreview(CustomMarkingCanvas preview)
    {
        preview.Body = _canvas.Body;
        preview.Erase = _canvas.Erase;
        preview.HideHair = _canvas.HideHair;
        preview.Placement = _canvas.Placement;
        preview.Sections = _canvas.Sections;
    }

    /// <summary>
    /// Says what the body can do, the first thing wrong with what is open, as the server would, and in the inspector
    /// everything left to do.
    /// </summary>
    private void UpdateErrors()
    {
        var body = _doc.Body;
        _fault = null;
        _taskList.Clear();
        string? error = null;
        if (body == null)
        {
            _summary.Text = string.Empty;
            _summary.ToolTip = null;
        }
        else
        {
            var size = _cfg.GetCVar(BodyRigCVars.ShapeStats) ? Measures(body).Mass : 1f;
            _summary.Text = Loc.GetString("wg-character-studio-summary",
                ("size", Percent(size)),
                ("parts", body.Parts.Count),
                ("holders", BodyRigRules.Count(body, BodyRigAbility.Holds)),
                ("movers", BodyRigRules.Count(body, BodyRigAbility.Moves)),
                ("mounts", BodyRigRules.CountMounts(body)),
                ("head", BodyRigRules.Count(body, BodyRigKind.Head)),
                ("max", MaxParts),
                ("redrawn", BodyRigRules.CountRedrawn(body)),
                ("maxredrawn", _bodies.Limits.Caps.Redrawn),
                ("cost", BodyRigRules.Cost(body, _bodies.Limits.Costs)),
                ("budget", Math.Max(0, _bodies.Limits.Budget)));

            _summary.ToolTip = _summary.Text;
            _taskList = StudioChecklist.Of(body, _bodies.Limits);
            CheckGarments(body);
            var unknown = _entMan.System<WGGearMountSystem>().UnknownMount(body);
            if (unknown >= 0)
                _taskList.Add(new StudioTask("wg-body-rig-error-mount", true, unknown));

            foreach (var task in _taskList)
            {
                if (!task.Blocks)
                    continue;

                _fault = task;
                error = TaskText(task);
                break;
            }
        }

        CheckOrgans();
        FillStats();
        if (error == null && _erasedTooMuch)
            error = Loc.GetString("wg-custom-marking-editor-erase-too-much", ("percent", CustomMarkingErase.MinKeptPercent));

        if (error == null && !CustomMarkingRules.Fits(_doc.Markings.Select(m => m.Placement), MaxWorn))
            error = Loc.GetString("wg-character-studio-error-worn", ("max", MaxWorn));

        _errorButton.Visible = error != null;
        _errorButton.Text = error ?? string.Empty;
        _errorButton.ToolTip = _fault is { Part: >= 0 } ? Loc.GetString("wg-character-studio-error-pick") : error;

        _tasksButton.Visible = body != null || _taskList.Count > 0;
        _tasksButton.Text = Loc.GetString("wg-character-studio-tasks-count", ("count", _taskList.Count));
        _tasksButton.ToolTip = Loc.GetString("wg-character-studio-tasks-tooltip");
        FillTasks();
    }

    /// <summary>Warns about selected designs without a matching clothing area. A bad fit never uncovers anatomy.</summary>
    private void CheckGarments(BodyRigData body)
    {
        if (_character == null || _character.BodyRig != null && !_character.BodyRigUnderwear)
            return;

        foreach (var design in _character.Appearance.Markings)
        {
            if (!_proto.TryIndex<MarkingPrototype>(design.MarkingId, out var prototype))
                continue;

            var slot = UnderwearSlots.Of(prototype.MarkingCategory);
            if (slot == UnderwearSlot.None || (_character.HiddenUnderwear & slot) != 0)
                continue;

            var anchor = slot switch
            {
                UnderwearSlot.Top => BodyRigAnchorSlot.Undershirt,
                UnderwearSlot.Bottom => BodyRigAnchorSlot.Bottoms,
                _ => BodyRigAnchorSlot.Socks,
            };
            if (body.GetAnchor(anchor) != null)
                continue;

            var map = BodyRigRules.WarpedIndex(slot == UnderwearSlot.Socks ? "shoes" : "jumpsuit");
            var part = BodyRigRules.GarmentPart(body, anchor);
            var fitted = slot == UnderwearSlot.Socks
                ? body.Parts.Exists(p => BodyRigRules.Covers(map, p.Wears[map]))
                : part >= 0 && part < body.Parts.Count && body.Parts[part].Wears[map] == BodyRigWear.Torso;
            if (!fitted)
                _taskList.Add(new StudioTask($"wg-underwear-check-{slot.ToString().ToLowerInvariant()}", false, Mode: StudioMode.Anchors, Anchor: anchor));
        }
    }

    private static int Percent(float share)
    {
        return (int) MathF.Round(share * 100);
    }

    /// <summary>Lists what is left to do, each a button that goes there.</summary>
    private void FillTasks()
    {
        var texts = _taskList.ConvertAll(TaskText);
        if (_tasks.ChildCount > 0 && texts.SequenceEqual(_taskTexts))
            return;

        _taskTexts.Clear();
        _taskTexts.AddRange(texts);
        _tasks.RemoveAllChildren();
        if (texts.Count == 0)
            _tasks.AddChild(Note("wg-character-studio-tasks-none"));

        for (var i = 0; i < texts.Count; i++)
        {
            // Read when pressed: an edit may have changed the task but not what it says.
            var index = i;
            var button = new Button { Text = texts[i], ToolTip = texts[i], ClipText = true, HorizontalExpand = true };
            if (_taskList[i].Blocks)
                button.AddStyleClass("Caution");

            button.OnPressed += _ =>
            {
                if (index < _taskList.Count)
                    GoTo(_taskList[index]);
            };
            _tasks.AddChild(button);
        }
    }

    private string TaskText(StudioTask task)
    {
        if (task.Text is { } text)
            return text;

        return _bodies.ErrorText(task.Loc,
            ("part", task.Part >= 0 && _doc.Body is { } body && task.Part < body.Parts.Count ? PartName(task.Part) : string.Empty),
            ("number", task.Number),
            ("facing", task.Facing >= 0 ? Loc.GetString(FacingNames[task.Facing]) : string.Empty));
    }

    /// <summary>Goes to where a task is done: its part, mode and facing.</summary>
    private void GoTo(StudioTask task)
    {
        LeaveFrame();
        if (task.Part >= 0)
            Pick(StudioPick.Part(task.Part));

        if (task.Facing >= 0)
        {
            _facingButtons[task.Facing].Pressed = true;
            SetFacing(task.Facing);
        }

        if (task.Mode is { } mode)
            SetMode(mode);

        if (task.Anchor is { } anchor)
            PickAnchor((anchor, task.Part));
    }

    private void SetStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ToolTip = text;
        _openFolder.Visible = false;
        if (error)
            _status.AddStyleClass("Danger");
        else
            _status.RemoveStyleClass("Danger");
    }
}
