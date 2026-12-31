using System.Linq;
using System.Numerics;
using Content.Client._WG.CustomMarkings;
using Content.Client._WG.CustomMarkings.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.CharacterStudio.UI;

// Clothing mode: what each limb is dressed as, in all garments at once or one by one. The canvas colours the limbs as
// the human figure's parts they take cloth from, and hatches those that wear nothing.
public sealed partial class CharacterStudioWindow
{
    private const float OutfitHeight = 132;

    private static readonly Color HatchColour = Color.Black.WithAlpha(0.55f);

    /// <summary>What the dolls next to the figure wear, a garment of each sort, as what suits one may look wrong in another.</summary>
    private static readonly (ProtoId<StartingGearPrototype> Gear, string Name)[] Outfits =
    {
        ("WGStudioUniformGear", "wg-character-studio-worn-uniform"),
        ("WGStudioArmorGear", "wg-character-studio-worn-armor"),
        ("WGStudioHardsuitGear", "wg-character-studio-worn-hardsuit"),
        ("WGStudioCoatGear", "wg-character-studio-worn-coat"),
    };

    /// <summary>Whether garments are dressed one by one, rather than all at once.</summary>
    private bool _perGarment;

    /// <summary>The garment worked on then, an index in <see cref="BodyRigRules.WarpedSlots"/>.</summary>
    private int _garment;

    /// <summary>Per pixel of the body's canvas in the facing shown, the part on top, or -1.</summary>
    private int[] _clothingPixels = Array.Empty<int>();

    private readonly Button[] _garmentButtons = new Button[BodyRigRules.WarpedSlots.Length];
    private readonly EntityUid?[] _outfitDolls = new EntityUid?[Outfits.Length];
    private readonly StudioDollView[] _outfitViews = new StudioDollView[Outfits.Length];
    private Control _clothingPanel = default!;
    private Control _coloursCard = default!;
    private Label _clothingLimb = default!;
    private RichTextLabel _clothingNote = default!;
    private RichTextLabel _clothingMixed = default!;
    private RichTextLabel _clothingUnworn = default!;
    private StudioWearsFigure _figure = default!;
    private Button _clothingWrap = default!;
    private Button _clothingBare = default!;
    private Button _clothingUnder = default!;
    private Button _clothingAuto = default!;
    private Button _clothingEach = default!;
    private Control _garments = default!;

    private Control BuildClothingPanel()
    {
        var group = new ButtonGroup();
        _garments = Row();
        for (var s = 0; s < _garmentButtons.Length; s++)
        {
            var slot = s;
            _garmentButtons[s] = new Button
            {
                Text = Loc.GetString($"wg-character-studio-slot-{BodyRigRules.WarpedSlots[s].ToLowerInvariant()}"),
                ToggleMode = true,
                Group = group,
                Pressed = s == 0,
                HorizontalExpand = true,
                StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
            };
            _garmentButtons[s].OnPressed += _ => SetGarment(slot);
            _garments.AddChild(_garmentButtons[s]);
        }

        _clothingLimb = new Label { ClipText = true, StyleClasses = { StyleWolfgate.StyleClassCreatorHeading } };
        _clothingNote = new RichTextLabel { HorizontalExpand = true };
        _clothingMixed = new RichTextLabel { HorizontalExpand = true };
        _clothingUnworn = new RichTextLabel { HorizontalExpand = true };
        _figure = new StudioWearsFigure { ToolTip = Loc.GetString("wg-character-studio-wears-tooltip") };
        _figure.Picked += SetWear;
        _clothingWrap = TextButton("wg-character-studio-clothing-wrap", () => SetWear(BodyRigWear.Wrap));
        _clothingUnder = TextButton("wg-character-studio-clothing-under", () => SetWear(BodyRigWear.Under));
        _clothingBare = TextButton("wg-character-studio-clothing-bare", () => SetWear(BodyRigWear.None));
        _clothingAuto = TextButton("wg-character-studio-clothing-auto", SetWearByKind);
        foreach (var button in new[] { _clothingWrap, _clothingUnder, _clothingBare })
        {
            button.ToggleMode = true;
            button.AddStyleClass(StyleWolfgate.StyleClassCreatorToggle);
            button.HorizontalExpand = true;
        }

        _clothingAuto.HorizontalExpand = true;
        _clothingEach = new Button
        {
            Text = Loc.GetString("wg-character-studio-clothing-each"),
            ToolTip = Loc.GetString("wg-character-studio-clothing-each-tooltip"),
            ToggleMode = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorToggle },
        };
        _clothingEach.OnToggled += args => SetPerGarment(args.Pressed);

        var outfits = Row();
        for (var i = 0; i < Outfits.Length; i++)
        {
            _outfitViews[i] = new StudioDollView(_entMan, Direction.South, new Vector2((RightWidth - 48) / Outfits.Length, OutfitHeight));
            outfits.AddChild(new PanelContainer
            {
                ToolTip = Loc.GetString(Outfits[i].Name),
                MouseFilter = MouseFilterMode.Stop,
                Children = { _outfitViews[i] },
            });
        }

        return Column(
            Heading("wg-character-studio-mode-clothing"),
            _clothingLimb,
            _figure,
            Row(_clothingWrap, _clothingUnder, _clothingBare, _clothingAuto),
            _clothingNote,
            _clothingMixed,
            BuildClothSide(),
            outfits,
            _clothingEach,
            _garments,
            _clothingUnworn);
    }

    /// <summary>Dresses limbs garment by garment, or in all of them at once.</summary>
    public void SetPerGarment(bool on)
    {
        _perGarment = on;
        _clothingEach.Pressed = on;
        RebuildDolls();
    }

    /// <summary>Picks the garment the limbs are dressed in.</summary>
    public void SetGarment(int slot)
    {
        _garment = slot;
        RebuildDolls();
    }

    /// <summary>
    /// Has the picked limb wear a human part's clothing: its share of the garment worked on, or of all of them, with
    /// the hands and feet that go with it.
    /// </summary>
    public void SetWear(BodyRigWear wear)
    {
        if (_perGarment)
            EditPart(part => StudioBody.DressGarment(part, _garment, wear));
        else if (PickedPart != null)
            EditBody(body => StudioBody.Dress(body, _pick.Id, wear));
    }

    /// <summary>Has the picked limb wear what its kind and side do on a human; without one, every limb.</summary>
    private void SetWearByKind()
    {
        if (PickedPart == null)
            EditBody(StudioBody.DressAll);
        else if (_perGarment)
            EditPart(part => StudioBody.DressGarment(part, _garment, BodyRigRules.DefaultWear(part.Kind, part.Side)));
        else
            EditBody(body => StudioBody.DressByKind(body, _pick.Id));
    }

    /// <summary>What a part is shown to wear: of the garment worked on, or of the first that has anything for it.</summary>
    private BodyRigWear ShownWear(BodyRigPart part)
    {
        if (_perGarment)
            return part.Wears[_garment];

        for (var s = 0; s < part.Wears.Length; s++)
        {
            if (BodyRigRules.Covers(s, part.Wears[s]))
                return part.Wears[s];
        }

        return part.Wears[0];
    }

    private void FillClothing(BodyRigData body)
    {
        for (var s = 0; s < _garmentButtons.Length; s++)
        {
            _garmentButtons[s].Pressed = s == _garment;
        }

        var slot = BodyRigRules.WarpedSlots[_garment];
        var garment = Loc.GetString($"wg-character-studio-garment-{slot.ToLowerInvariant()}");
        var part = PickedPart;
        var wears = part == null ? null : _perGarment ? part.Wears[_garment] : StudioBody.DressedAs(body, _pick.Id);
        _garments.Visible = _perGarment;
        FillClothSide(part);
        _figure.Slot = _perGarment ? _garment : -1;
        _figure.Wears = wears ?? BodyRigWear.None;
        _figure.Locked = part == null;
        _clothingWrap.Pressed = wears == BodyRigWear.Wrap;
        _clothingUnder.Pressed = wears == BodyRigWear.Under;
        _clothingBare.Pressed = wears == BodyRigWear.None;
        var missing = part == null ? Loc.GetString("wg-character-studio-reason-pick-part") : null;
        var unwrappable = _perGarment && !BodyRigRules.Covers(_garment, BodyRigWear.Wrap)
            ? Loc.GetString("wg-character-studio-reason-wrap", ("garment", garment))
            : null;
        Allow(_clothingWrap, Loc.GetString("wg-character-studio-clothing-wrap-tooltip"), missing ?? unwrappable);
        Allow(_clothingUnder, Loc.GetString("wg-character-studio-clothing-under-tooltip"), missing);
        Allow(_clothingBare, Loc.GetString("wg-character-studio-clothing-bare-tooltip"), missing);
        _clothingAuto.Text = Loc.GetString(part == null ? "wg-character-studio-clothing-auto-every" : "wg-character-studio-clothing-auto");
        _clothingAuto.ToolTip = Loc.GetString(part == null ? "wg-character-studio-clothing-auto-every-tooltip" : "wg-character-studio-clothing-auto-tooltip");
        if (part == null)
        {
            _clothingLimb.Text = Loc.GetString("wg-character-studio-clothing-pick");
            _clothingNote.SetMessage(Loc.GetString("wg-character-studio-clothing-note"));
        }
        else
        {
            _clothingLimb.Text = PartName(_pick.Id);
            _clothingNote.SetMessage(_perGarment ? GarmentNote(body, garment) : LimbNote(body, part, wears));
        }

        var mixed = part == null ? string.Empty : MixedNote(part);
        _clothingMixed.Visible = mixed.Length > 0;
        _clothingMixed.SetMessage(mixed);

        // What nobody wears can't be seen on the dolls.
        var worn = _dolls[0] is { } doll && _entMan.System<InventorySystem>().TryGetSlotEntity(doll, slot, out _);
        _clothingUnworn.Visible = _perGarment && !worn;
        _clothingUnworn.SetMessage(Loc.GetString("wg-character-studio-clothing-unworn", ("garment", garment)));
    }

    /// <summary>What the garment worked on does on the picked limb.</summary>
    private string GarmentNote(BodyRigData body, string garment)
    {
        var twin = StudioBody.Twin(body, _pick.Id, _garment);
        var dressing = StudioBody.Dressing(body, _pick.Id, _garment).ToString().ToLowerInvariant();
        return Loc.GetString($"wg-character-studio-dressing-{dressing}",
            ("garment", garment),
            ("area", WearName(body.Parts[_pick.Id].Wears[_garment])),
            ("other", twin < 0 ? string.Empty : PartName(twin)));
    }

    /// <summary>What the picked limb is dressed as.</summary>
    private string LimbNote(BodyRigData body, BodyRigPart part, BodyRigWear? wears)
    {
        if (Array.TrueForAll(part.Depth, depth => depth != BodyRigDepth.Body))
            return Loc.GetString("wg-character-studio-dressing-unreachable");

        return wears switch
        {
            null when StudioBody.MixedGarments(part).Count == 0 => Loc.GetString("wg-character-studio-dressed-tips",
                ("parts", string.Join(", ", StudioBody.OddTips(body, _pick.Id).Select(PartName)))),
            null => Loc.GetString("wg-character-studio-dressed-mixed"),
            BodyRigWear.Wrap => Loc.GetString("wg-character-studio-dressed-wrap"),
            BodyRigWear.Under => Loc.GetString("wg-character-studio-dressed-under"),
            BodyRigWear.None => Loc.GetString("wg-character-studio-dressed-bare"),
            _ => Loc.GetString("wg-character-studio-dressed-as", ("area", WearName(wears.Value))),
        };
    }

    /// <summary>What a part wears of each garment, if it isn't the same of all.</summary>
    private static string MixedNote(BodyRigPart part)
    {
        return string.Join(", ", StudioBody.MixedGarments(part).Select(s =>
        {
            var wear = part.Wears[s] switch
            {
                BodyRigWear.Wrap => Loc.GetString("wg-character-studio-clothing-wrap"),
                BodyRigWear.Under => Loc.GetString("wg-character-studio-clothing-under"),
                BodyRigWear.None => Loc.GetString("wg-character-studio-clothing-bare"),
                var area => WearName(area),
            };
            return Loc.GetString("wg-character-studio-dressed-garment",
                ("garment", Loc.GetString($"wg-character-studio-slot-{BodyRigRules.WarpedSlots[s].ToLowerInvariant()}")),
                ("wear", wear));
        }));
    }

    private static string WearName(BodyRigWear wear)
    {
        return Loc.GetString($"wg-character-studio-wear-{wear.ToString().ToLowerInvariant()}");
    }

    /// <summary>Makes the dolls that show the body in other outfits.</summary>
    private void MakeOutfitDolls(HumanoidCharacterProfile bare)
    {
        if (_mode != StudioMode.Clothing)
            return;

        for (var i = 0; i < Outfits.Length; i++)
        {
            var doll = _lobby.LoadProfileEntity(bare, null, false);
            EquipGear(doll, Outfits[i].Gear);
            if (_raised.Pressed)
                Raise(doll);

            _outfitDolls[i] = doll;
            _outfitViews[i].Doll = doll;
            Dress(doll);
        }
    }

    /// <summary>Turns those dolls the way the canvas faces, with the body's art in the middle.</summary>
    private void FaceOutfitDolls()
    {
        var middle = _doc.Body is { } body ? StudioBody.Middle(body, Facing) : null;
        for (var i = 0; i < Outfits.Length; i++)
        {
            _outfitViews[i].Facing = Directions[Facing];
            _outfitViews[i].Middle = middle;
            if (_outfitDolls[i] is { } doll)
                _bodies.SetFacing(doll, Directions[Facing]);
        }
    }

    private void DeleteOutfitDolls()
    {
        for (var i = 0; i < Outfits.Length; i++)
        {
            if (_outfitDolls[i] is { } doll)
                _entMan.DeleteEntity(doll);

            _outfitDolls[i] = null;
            _outfitViews[i].Doll = null;
        }
    }

    /// <summary>Picks the limb drawn on top at a pixel of the canvas, past any marking.</summary>
    private void PickLimb(Vector2i pixel)
    {
        if (_doc.Body is not { } body)
            return;

        var at = Art.Size == body.Canvas ? pixel : pixel + new Vector2i(body.FrameX, body.FrameY);
        if (!CustomMarkingArt.InFrame(at.X, at.Y, body.Canvas))
            return;

        var part = _clothingPixels[at.Y * body.Canvas + at.X];
        if (part >= 0)
            Pick(StudioPick.Part(part));
    }

    private void UpdateClothingPixels()
    {
        if (_mode != StudioMode.Clothing || _doc.Body is not { } body)
        {
            _clothingPixels = Array.Empty<int>();
            return;
        }

        var pixels = new int[body.Canvas * body.Canvas];
        Array.Fill(pixels, -1);
        foreach (var part in CustomMarkingSystem.RigOrder(body, Facing))
        {
            if (_hidden.Contains(part))
                continue;

            for (var i = 0; i < pixels.Length; i++)
            {
                if (BodyRigRules.Opaque(body.Parts[part], body.Canvas, Facing, i % body.Canvas, i / body.Canvas))
                    pixels[i] = part;
            }
        }

        _clothingPixels = pixels;
    }

    private void DrawClothing(DrawingHandleScreen handle, BodyRigData body, float cell)
    {
        for (var i = 0; i < _clothingPixels.Length; i++)
        {
            var index = _clothingPixels[i];
            if (index < 0)
                continue;

            var part = body.Parts[index];
            int x = i % body.Canvas, y = i / body.Canvas;
            var at = FromBody(new Vector2i(x, y));
            var box = CustomMarkingCanvas.Cells((int) at.X, (int) at.Y, 1, cell);
            var picked = PickedPart != null && _pick.Id == index;
            var wear = ShownWear(part);
            if (part.Depth[Facing] == BodyRigDepth.Body && (_perGarment ? BodyRigRules.Covers(_garment, wear) : wear is not (BodyRigWear.None or BodyRigWear.Under)))
                handle.DrawRect(box, StudioWearsFigure.ColourOf(wear).WithAlpha(picked ? 0.85f : 0.5f));
            else if ((x + y) % 3 == 0 && (picked || wear != BodyRigWear.Under))
                handle.DrawRect(box, picked ? Color.White.WithAlpha(0.7f) : HatchColour);
        }
    }
}
