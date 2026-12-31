using System.Linq;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.Underwear;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

// The layer list: the body's parts as a tree, with the markings under it, and the buttons that add to and take from it.
public sealed partial class CharacterStudioWindow
{
    private StudioLayerTree _tree = default!;
    private BoxContainer _layers = default!;
    private StudioMenu _addMenu = default!;
    private Button _addPart = default!;
    private Button _addLoose = default!;
    private Button _addMarking = default!;
    private BaseButton _copyPart = default!;
    private BaseButton _mirrorPart = default!;
    private BaseButton _merge = default!;
    private BaseButton _remove = default!;

    /// <summary>Adds one of the character's species markings to a custom body, which shows none of them otherwise.</summary>
    private OptionButton _regular = default!;

    private readonly List<MarkingPrototype> _regularMarkings = new();

    /// <summary>The character whose markings are listed there.</summary>
    private HumanoidCharacterProfile? _regularOf;

    private Control BuildLayers()
    {
        _tree = new StudioLayerTree { CanDrop = CanDropPart };
        _tree.Picked += Pick;
        _tree.Dropped += DropPart;
        _tree.Hovered += pick => _hovered = pick;
        _tree.ShownToggled += SetShown;

        _copyPart = ToolRow("duplicate", GlyphButton("clone", CopyPart));
        _mirrorPart = ToolRow("mirror-copy", Command("mirror", "wg-character-studio-part-mirror", MirrorPart));
        _merge = ToolRow("merge", GlyphButton("arrows-down-to-line", Merge));
        _remove = ToolRow("remove", Command("trash", "wg-character-studio-part-remove", Remove));
        Mark("eye", _tree);
        Mark("drag", _tree);

        var buttons = Row(Wide(BuildAdd()), _copyPart, _mirrorPart, _merge, _remove);
        buttons.SeparationOverride = 0;
        _layers = Column(
            Heading("wg-character-studio-layers"),
            new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _tree } },
            buttons);
        _layers.SetWidth = LeftWidth;
        return Card(_layers);
    }

    /// <summary>The one button that adds layers, with a menu of what can be added.</summary>
    private Control BuildAdd()
    {
        _addMenu = new StudioMenu(Loc.GetString("wg-studio-add")) { ToolTip = Loc.GetString("wg-studio-add-tooltip") };
        _addPart = ToolButton("add-part", AddPart, _addMenu);
        _addMarking = ToolButton("add-marking", AddMarking, _addMenu);
        // Its arrow takes room that it doesn't ask for.
        _regular = new OptionButton { MinWidth = 180 };
        _regular.OnItemSelected += args =>
        {
            _regular.SelectId(0);
            if (args.Id <= 0)
                return;

            _addMenu.Close();
            AddRegular(_regularMarkings[args.Id - 1]);
        };
        _addLoose = ToolButton("add-library", () =>
        {
            OpenBrowser();
            _browser?.Show(StudioLibraryTab.MyParts);
        }, _addMenu);
        foreach (var control in new Control[] { _addPart, _addMarking, ToolRow("add-species", _regular, _addMenu), _addLoose })
        {
            _addMenu.Items.AddChild(control);
        }

        return _addMenu;
    }

    private void FillLayers()
    {
        _tree.Begin();
        var body = _doc.Body;
        _tree.Add(StudioPick.Body, 0, BodyTitle, string.Empty, Loc.GetString("wg-character-studio-body-tooltip"),
            _pick.Kind == StudioPickKind.Body, null);
        if (body != null)
            AddParts(body, -1, 1);
        else
            AddSpeciesParts();

        var counted = CustomMarkingRules.CountWorn(_doc.Markings.Select(m => m.Placement));
        _tree.AddNote(0, Loc.GetString("wg-character-studio-markings", ("count", counted), ("max", MaxWorn)),
            StyleWolfgate.StyleClassCreatorHeading);
        foreach (var marking in _doc.Markings)
        {
            var placement = Loc.GetString(CustomMarkingPlacementNames.Name(marking.Placement));
            _tree.Add(StudioPick.Marking(marking.Key), 0, MarkingName(marking), marking.Unsaved ? "*" : string.Empty,
                Loc.GetString("wg-custom-marking-tile-tooltip", ("name", MarkingName(marking)), ("placement", placement)),
                _pick == StudioPick.Marking(marking.Key), !_hiddenMarkings.Contains(marking.Key));
        }

        _tree.End();
        if (_hovered is { } hovered && _tree.Rows.All(row => row.Layer != hovered))
            _hovered = null;

        _addPart.Visible = _addLoose.Visible = _regular.Visible = body != null;
        _copyPart.Visible = _mirrorPart.Visible = BodiesEnabled;
        FillRegular();
        var full = NoRoom(1);
        var unpicked = PickedPart == null ? Loc.GetString("wg-character-studio-reason-pick-part") : null;
        Allow(_addPart, Loc.GetString("wg-character-studio-part-add"), full);
        // Copies take what hangs from the part along.
        var crowded = PickedPart != null ? NoRoom(StudioBody.Subtree(body!, _pick.Id).Count) : null;
        Allow(_regular, Loc.GetString("wg-character-studio-regular-tooltip"),
            full ?? (_regularMarkings.Count == 0 ? Loc.GetString("wg-character-studio-reason-regular") : null));
        Allow(_copyPart, Loc.GetString("wg-character-studio-part-copy"), unpicked ?? crowded);
        Allow(_mirrorPart, Loc.GetString("wg-character-studio-part-mirror"), unpicked ?? crowded);
        Allow(_addMarking, Loc.GetString("wg-custom-marking-tile-new-tooltip"),
            HasRoom(CustomMarkingPlacement.Skin) ? null : Loc.GetString("wg-custom-marking-reason-worn-full", ("max", MaxWorn)));
        Allow(_remove, Loc.GetString(PickedMarking != null ? "wg-character-studio-marking-remove-tooltip" : "wg-character-studio-part-remove"),
            PickedPart == null && PickedMarking == null ? Loc.GetString("wg-character-studio-reason-pick") : null);
        FillMerge();

        string? NoRoom(int parts) => body?.Parts.Count + parts > MaxParts
            ? Loc.GetString("wg-character-studio-reason-parts", ("max", MaxParts))
            : null;
    }

    /// <summary>Says what the picked layer merges into and what comes of it, or why it can't.</summary>
    private void FillMerge()
    {
        var tooltip = Loc.GetString("wg-character-studio-merge-tooltip");
        string? reason = null;
        if (PickedMarking is { } marking)
        {
            var onto = MarkingUnder(marking);
            if (onto != null)
                tooltip = Loc.GetString("wg-character-studio-merge-marking-tooltip", ("name", MarkingName(onto)));

            reason = onto == null ? Loc.GetString("wg-character-studio-reason-merge-under")
                : marking.Art == null || onto.Art == null ? Loc.GetString("wg-custom-marking-reason-loading")
                : !onto.Art.CanMerge(marking.Art) ? Loc.GetString("wg-character-studio-reason-merge-frames")
                : null;
        }
        else if (PickedPart is { } part && _doc.Body is { } body)
        {
            if (!StudioBody.CanMerge(body, _pick.Id))
            {
                reason = Loc.GetString(part.Visor ? "wg-visor-studio-reason-merge" : "wg-character-studio-reason-merge-part", VisorName); // WOLFGATE(RaceProtogen): a visor stays a part
            }
            else
            {
                tooltip = Loc.GetString("wg-character-studio-merge-part-tooltip", ("name", PartName(part.Parent)));
                if (StudioBody.MergeFixesColours(body, _pick.Id))
                    tooltip = $"{tooltip}\n{Loc.GetString("wg-character-studio-merge-colours", ("name", PartName(part.Parent)))}";
                if (StudioBody.MergeMovesDepth(body, _pick.Id))
                    tooltip = $"{tooltip}\n{Loc.GetString("wg-character-studio-merge-depth", ("name", PartName(part.Parent)))}";
            }
        }
        else
        {
            reason = Loc.GetString("wg-character-studio-reason-pick");
        }

        Allow(_merge, tooltip, reason);
    }

    /// <summary>The marking a marking is drawn right over: the last one before it in the list that goes in the same place.</summary>
    private StudioMarking? MarkingUnder(StudioMarking marking)
    {
        return _doc.Markings.TakeWhile(other => other.Key != marking.Key).LastOrDefault(other => other.Placement == marking.Placement && other.Sides == marking.Sides);
    }

    /// <summary>Draws the picked layer into the one under it and takes it away: a marking into the one before it, a part into the one it is attached to.</summary>
    private void Merge()
    {
        EndStroke();
        if (PickedMarking is { } marking)
        {
            if (marking.Art == null || MarkingUnder(marking) is not { Art: { } under } onto || !under.CanMerge(marking.Art))
                return;

            _doc.MergeMarking(marking.Key, onto.Key, under.Under(marking.Art));
            _pick = StudioPick.Marking(onto.Key);
            AfterEdit();
            DressBody();
        }
        else if (PickedPart != null && _doc.Body is { } body && StudioBody.CanMerge(body, _pick.Id))
        {
            _hidden.Clear();
            EditBody(edited => _pick = StudioPick.Part(StudioBody.Merge(edited, _pick.Id, Skin, Eyes)));
        }
    }

    /// <summary>Lists the markings the character has now. It can be given others while the studio is open.</summary>
    private void FillRegular()
    {
        ReadCharacter();
        if (_regularOf == _character && _regular.ItemCount > 0)
            return;

        _regularOf = _character;
        _regularMarkings.Clear();
        _regularMarkings.AddRange(_bodies.PartMarkings(_character?.Appearance.Markings ?? new List<Marking>()));
        _regular.Clear();
        _regular.AddItem(Loc.GetString("wg-character-studio-regular"), 0);
        for (var i = 0; i < _regularMarkings.Count; i++)
        {
            _regular.AddItem(Loc.GetString($"marking-{_regularMarkings[i].ID}"), i + 1);
        }
    }

    /// <summary>Adds a species marking to the body as decoration, on the limb it belongs on.</summary>
    private void AddRegular(MarkingPrototype prototype)
    {
        if (_doc.Body is not { } body || _character == null || body.Parts.Count >= MaxParts)
            return;

        var doll = MakeSpeciesDoll(_character);
        var marking = _bodies.MakeMarking(doll, prototype.ID, MaxParts - body.Parts.Count);
        _entMan.DeleteEntity(doll);
        if (marking == null)
        {
            SetStatus(Loc.GetString("wg-character-studio-regular-blank"), true);
            return;
        }

        var picked = PickedPart != null ? _pick.Id : -1;
        StudioBody.AddMarking(StudioDocument.Copy(body), marking, picked, out var cut);
        var grow = cut && body.Canvas < BodyRigRules.MaxCanvas && _bodies.Limits.MaxCanvas >= BodyRigRules.MaxCanvas;
        _hidden.Clear();
        EditBody(edited =>
        {
            if (grow)
                StudioBody.Resize(edited, BodyRigRules.MaxCanvas);

            _pick = StudioPick.Part(StudioBody.AddMarking(edited, marking, picked, out cut));
        });
        SetAdded(Loc.GetString($"marking-{prototype.ID}"), grow, cut);
    }

    /// <summary>Most parts a body can have here.</summary>
    private int MaxParts => Math.Min(_bodies.Limits.MaxParts, BodyRigRules.MaxPartsCap);

    private string SpeciesName => _character != null && _proto.TryIndex<SpeciesPrototype>(_character.Species, out var species)
        ? Loc.GetString(species.Name)
        : string.Empty;

    private string BodyTitle => _doc.Body == null
        ? Loc.GetString("wg-character-studio-body-species", ("species", SpeciesName))
        : Loc.GetString("wg-character-studio-body-custom", ("name", _doc.BodyName));

    private static string MarkingName(StudioMarking marking)
    {
        return string.IsNullOrWhiteSpace(marking.Name) ? Loc.GetString("wg-custom-marking-default-name") : marking.Name;
    }

    private string PartName(int index)
    {
        var name = _doc.Body!.Parts[index].Name;
        return string.IsNullOrWhiteSpace(name) ? Loc.GetString("wg-character-studio-part-default", ("number", index + 1)) : name;
    }

    /// <summary>Lists the parts attached to one, each with its own under it. What forms a loop is never reached.</summary>
    private void AddParts(BodyRigData body, int parent, int indent)
    {
        for (var i = 0; i < body.Parts.Count; i++)
        {
            var part = body.Parts[i];
            if (part.Parent != parent)
                continue;

            var chips = new List<string>();
            var kind = Loc.GetString($"wg-character-studio-kind-{part.Kind.ToString().ToLowerInvariant()}");
            if (BodyRigRules.Can(part, BodyRigAbility.Holds))
                chips.Add(Loc.GetString("wg-character-studio-chip-holds"));

            if (BodyRigRules.Can(part, BodyRigAbility.Moves))
                chips.Add(Loc.GetString("wg-character-studio-chip-moves"));

            if (BodyRigRules.Can(part, BodyRigAbility.Wing))
                chips.Add(Loc.GetString("wg-character-studio-chip-wing"));

            if (part.Mount.Length > 0)
                chips.Add(Loc.GetString("wg-character-studio-chip-mount"));

            // WOLFGATE(RaceProtogen)
            if (part.Visor)
                chips.Add(Loc.GetString("wg-visor-studio-chip", VisorName));

            if (part.Depth[Facing] != BodyRigDepth.Body)
                chips.Add(Loc.GetString($"wg-character-studio-chip-{part.Depth[Facing].ToString().ToLowerInvariant()}"));

            // The row may have no room for them.
            var about = string.Join(", ", chips.Prepend(kind).ToList());
            if (chips.Count == 0)
                chips.Add(kind);

            _tree.Add(StudioPick.Part(i), indent, PartName(i), string.Join(" ", chips),
                Loc.GetString("wg-character-studio-part-tooltip", ("name", PartName(i)), ("kind", about)),
                _pick == StudioPick.Part(i), !_hidden.Contains(i));
            AddParts(body, i, indent + 1);
        }
    }

    /// <summary>The species' own parts, which can be seen but not picked until the body is made a custom one.</summary>
    private void AddSpeciesParts()
    {
        if (!BodiesEnabled)
            return;

        foreach (var state in BodyRigHuman.States)
        {
            _tree.AddNote(1, Loc.GetString($"wg-body-rig-human-{state.Replace('_', '-')}"), StyleWolfgate.StyleClassCreatorFieldLabel);
        }
    }

    private void SetShown(StudioPick pick, bool shown)
    {
        var hidden = pick.Kind == StudioPickKind.Marking ? _hiddenMarkings : _hidden;
        if (shown)
            hidden.Remove(pick.Id);
        else
            hidden.Add(pick.Id);

        if (pick.Kind == StudioPickKind.Marking)
            DressBody();
        else
            UpdateStack();
    }

    /// <summary>Starts a custom body from the species' own, which keeps the markings worn.</summary>
    private void MakeCustom()
    {
        if (_doc.Body != null || !BodiesEnabled)
            return;

        EndStroke();
        var body = MakeTemplate();
        if (body == null)
        {
            SetStatus(Loc.GetString("wg-body-rig-error-failed"), true);
            return;
        }

        StopLoading();
        SetStatus(string.Empty, false);
        _hidden.Clear();
        _doc.NewBody(body, Loc.GetString("wg-character-studio-body-default"));
        _pick = StudioPick.Part(0);
        AfterEdit();
    }

    /// <summary>All the character looks like without a custom body, read off a doll of it.</summary>
    private BodyRigData? MakeTemplate()
    {
        ReadCharacter();
        if (_character is not { } character)
            return _bodies.Template(SharedHumanoidAppearanceSystem.DefaultSpecies, Sex.Male);

        var doll = MakeSpeciesDoll(character);
        var body = _bodies.Template(character.Species, character.Sex, doll);
        _entMan.DeleteEntity(doll);
        return body;
    }

    private EntityUid MakeSpeciesDoll(HumanoidCharacterProfile character)
    {
        return _lobby.LoadProfileEntity(character.WithBodyRig(null).WithCustomMarkings(new List<CustomMarking>()), null, false);
    }

    /// <summary>Goes back to the species' own body.</summary>
    private void MakeSpecies()
    {
        if (_doc.Body == null)
            return;

        Replace(() =>
        {
            StopLoading();
            _unread = null;
            _hidden.Clear();
            _doc.NewBody(null, string.Empty);
            AfterEdit();
        });
    }

    /// <summary>Adds an empty part to the picked one and picks it.</summary>
    private void AddPart()
    {
        AddTo(body => StudioBody.Add(body, PickedPart != null ? _pick.Id : 0,
            Loc.GetString("wg-character-studio-part-default", ("number", body.Parts.Count + 1))));
    }

    private void CopyPart()
    {
        if (PickedPart != null)
            AddTo(body => StudioBody.Duplicate(body, _pick.Id, name => Loc.GetString("wg-character-studio-part-copied", ("name", name)), _bodies.Limits.Caps),
                StudioBody.Subtree(_doc.Body!, _pick.Id).Count);
    }

    private void MirrorPart()
    {
        if (PickedPart != null)
            AddTo(body => StudioBody.Mirror(body, _pick.Id, name => Loc.GetString("wg-character-studio-part-mirrored", ("name", name)), _bodies.Limits.Caps),
                StudioBody.Subtree(_doc.Body!, _pick.Id).Count);
    }

    /// <summary>Adds parts to the body, if it has room for that many, and picks the first.</summary>
    private void AddTo(Func<BodyRigData, int> add, int count = 1)
    {
        if (_doc.Body == null || _doc.Body.Parts.Count + count > MaxParts)
            return;

        EditBody(body => _pick = StudioPick.Part(add(body)));
    }

    /// <summary>Takes the picked layer away.</summary>
    private void Remove()
    {
        if (PickedMarking != null)
            RemoveMarking();
        else
            RemovePart();
    }

    private void RemovePart()
    {
        if (PickedPart == null)
            return;

        _hidden.Clear();
        EditBody(body =>
        {
            StudioBody.Remove(body, _pick.Id);
            _pick = body.Parts.Count == 0 ? StudioPick.Body : StudioPick.Part(Math.Min(_pick.Id, body.Parts.Count - 1));
        });
    }

    private bool CanDropPart(int part, StudioPick onto, StudioDrop drop)
    {
        if (_doc.Body is not { } body || part >= body.Parts.Count)
            return false;

        if (onto.Kind != StudioPickKind.Part)
            return onto.Kind == StudioPickKind.Body;

        return onto.Id != part && StudioBody.CanAttach(body, part, drop == StudioDrop.Onto ? onto.Id : body.Parts[onto.Id].Parent);
    }

    /// <summary>Attaches a part to the row it was let go on, or moves it beside that row.</summary>
    private void DropPart(int part, StudioPick onto, StudioDrop drop)
    {
        _hidden.Clear();
        EditBody(body =>
        {
            // The body's own row is only ever dropped onto.
            body.Parts[part].Parent = onto.Kind == StudioPickKind.Body ? -1
                : drop == StudioDrop.Onto ? onto.Id
                : body.Parts[onto.Id].Parent;
            _pick = StudioPick.Part(drop == StudioDrop.Onto ? part
                : StudioBody.Place(body, part, onto.Id, drop == StudioDrop.After));
        });
    }

    /// <summary>Edits a worn drawing or starts one on this body's canvas in the selected slot.</summary>
    public void OpenGarment(UnderwearSlot slot)
    {
        if (slot is not (UnderwearSlot.Top or UnderwearSlot.Bottom or UnderwearSlot.Socks))
            return;

        LeaveFrame();
        SetRoom(StudioRoom.Paint);
        var placement = slot switch
        {
            UnderwearSlot.Top => CustomMarkingPlacement.UndergarmentTop,
            UnderwearSlot.Bottom => CustomMarkingPlacement.UndergarmentBottom,
            _ => CustomMarkingPlacement.UndergarmentSocks,
        };
        if (_doc.Markings.FirstOrDefault(m => m.Placement == placement) is { } current)
            Pick(StudioPick.Marking(current.Key));
        else if (_loading != null)
            SetStatus(Loc.GetString("wg-underwear-wait"), false);
        else
            AddMarking(placement);
    }

    private void AddMarking() => AddMarking(CustomMarkingPlacement.Skin);

    /// <summary>Adds a blank marking and picks it to draw on.</summary>
    private void AddMarking(CustomMarkingPlacement placement)
    {
        if (!HasRoom(placement))
        {
            SetStatus(Loc.GetString("wg-custom-marking-reason-worn-full", ("max", MaxWorn)), true);
            return;
        }

        EndStroke();
        // On a 64 custom body it reaches all of it; its size can't change once saved.
        var key = _doc.AddMarking(new StudioMarking { Art = new CustomMarkingArt(_doc.Body?.Canvas ?? CustomMarkingRules.FrameSize), Slot = _slot, Placement = placement });
        _pick = StudioPick.Marking(key);
        _layer = ArtLayer.Drawing;
        EnterRoom(StudioRoom.Paint);
        AfterEdit();
    }

    /// <summary>Takes the picked marking off. It stays in the library.</summary>
    private void RemoveMarking()
    {
        if (PickedMarking == null)
            return;

        EndStroke();
        _doc.RemoveMarking(_pick.Id);
        _pick = _doc.Markings.Count > 0 ? StudioPick.Marking(_doc.Markings.Last().Key) : StudioPick.Body;
        AfterEdit();
        DressBody();
    }
}
