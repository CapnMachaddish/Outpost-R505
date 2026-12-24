using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cooking;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cooking;

/// <summary>
/// The hearth window: what fries in the pan on the hob and what bakes in the oven, each on a bar with a button to
/// take it out, and the minigames to flip the pan and tend the oven.
/// </summary>
public sealed class WGHearthWindow : DefaultWindow
{
    private static readonly Color HotColor = Color.FromHex("#E0B04F");
    private static readonly Color ColdColor = Color.FromHex("#8FA8C8");

    public event Action<NetEntity>? OnTake;
    public event Action<float>? OnTend;
    public event Action<float>? OnFlip;
    public event Action<float>? OnSteep;
    public event Action<float>? OnStir;

    /// <summary>The colour of what is in the pot on the hob, for the stirring minigame.</summary>
    public Color Soup = Color.FromHex("#A07040");

    private readonly Label _status;
    private readonly BoxContainer _main;
    private readonly Label _nothing;
    private readonly Section _pan;
    private readonly Section _oven;
    private readonly Vessel _pot;
    private readonly Vessel _kettle;
    private readonly WGMinigamePanel _game;
    private WGHearthState? _state;

    public WGHearthWindow()
    {
        Title = Loc.GetString("wg-hearth-title");
        MinSize = new Vector2(520, 400);
        SetSize = new Vector2(560, 500);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6), SeparationOverride = 4 };
        _status = new Label();
        root.AddChild(_status);

        _main = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, VerticalExpand = true, SeparationOverride = 8 };
        _nothing = new Label { Text = Loc.GetString("wg-hearth-nothing"), StyleClasses = { "LabelSubText" }, Visible = false };
        _main.AddChild(_nothing);
        _pan = new Section("wg-hearth-pan-heading", "wg-hearth-pan-empty", "wg-pan-flip", "wg-pan-flip-note");
        _pan.Mind.OnPressed += _ => StartFlipping();
        _pan.OnTake += item => OnTake?.Invoke(item);
        _main.AddChild(_pan);
        // The pot and the kettle have nothing to take out by hand: only what is in them, and the button to mind it.
        _pot = new Vessel("wg-hearth-pot-heading", "wg-hearth-pot-empty", "wg-hearth-pot-stewing", "wg-stir", "wg-stir-note");
        _pot.Mind.OnPressed += _ => StartStirring();
        _main.AddChild(_pot);
        _kettle = new Vessel("wg-hearth-kettle-heading", "wg-hearth-kettle-empty", "wg-hearth-kettle-steeping", "wg-steep", "wg-steep-note");
        _kettle.Mind.OnPressed += _ => StartSteeping();
        _main.AddChild(_kettle);

        _oven = new Section("wg-hearth-oven-heading", "wg-hearth-oven-empty", "wg-oven-tend", "wg-oven-tend-note");
        _oven.Mind.OnPressed += _ => StartTending();
        _oven.OnTake += item => OnTake?.Invoke(item);
        _main.AddChild(_oven);
        root.AddChild(new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Children = { _main } });

        // A minigame, shown in place of the lists while it is played.
        _game = new WGMinigamePanel();
        _game.OnLeft += ShowLists;
        root.AddChild(_game);

        Contents.AddChild(root);
    }

    /// <summary>The minigame on show, if any.</summary>
    public WGMinigame? Playing => _game.Game;

    /// <summary>Opens the heat-minding minigame over what is in the oven.</summary>
    public void StartTending()
    {
        var game = new WGBakeMinigame();
        foreach (var item in _state?.Baking ?? new List<WGHeatItemView>())
        {
            if (WGMinigameArt.Icon(item.Becomes ?? item.Prototype) is { } icon)
                game.Dishes.Add(icon);
        }

        Play(game, "wg-oven-game-title", "wg-oven-game-hint", score => OnTend?.Invoke(score));
    }

    /// <summary>Opens the pan-flipping minigame over what is in the pan.</summary>
    public void StartFlipping()
    {
        var frying = _state?.Frying.FirstOrDefault(i => i.Stage == WGHeatStage.Cooking) ?? _state?.Frying.FirstOrDefault();
        var game = new WGFlipMinigame { Dish = WGMinigameArt.Icon(frying?.Becomes ?? frying?.Prototype) };
        Play(game, "wg-flip-game-title", "wg-flip-game-hint", score => OnFlip?.Invoke(score));
    }

    /// <summary>Opens the stirring minigame over the pot.</summary>
    public void StartStirring()
    {
        Play(new WGStirMinigame { Soup = Soup }, "wg-stir-game-title", "wg-stir-game-hint", score => OnStir?.Invoke(score));
    }

    /// <summary>Opens the steeping minigame over the kettle.</summary>
    public void StartSteeping()
    {
        Play(new WGSteepMinigame(), "wg-steep-game-title", "wg-steep-game-hint", score => OnSteep?.Invoke(score));
    }

    private void Play(WGMinigame game, string title, string hint, Action<float> done)
    {
        game.OnFinished += score =>
        {
            ShowLists();
            done(score);
        };
        _main.Parent!.Visible = false;
        _game.Open(game, Loc.GetString(title), Loc.GetString(hint));
    }

    private void ShowLists()
    {
        _game.Close();
        _main.Parent!.Visible = true;
    }

    public void Update(WGHearthState state, IEntityManager entMan)
    {
        _state = state;
        _status.Text = Loc.GetString(state.Lit ? "wg-hearth-lit" : "wg-hearth-cold");
        _status.FontColorOverride = state.Lit ? HotColor : ColdColor;
        _nothing.Visible = !state.Pan && !state.Oven && !state.Kettle && !state.Pot;
        _pot.Visible = state.Pot;
        _pot.Update(state.Stewing, state.Stir);
        _kettle.Visible = state.Kettle;
        _kettle.Update(state.Steeping, state.Steep);
        _pan.Visible = state.Pan;
        _oven.Visible = state.Oven;
        _pan.Update(state.Frying, state.Flip, entMan);
        _oven.Update(state.Baking, state.Tend, entMan);
    }

    /// <summary>The pot's or the kettle's part of the window: a heading, what is in it by name, and the button to mind it.</summary>
    private sealed class Vessel : BoxContainer
    {
        public readonly Button Mind;
        private readonly Label _holding;
        private readonly Label _note;
        private readonly string _emptyKey;
        private readonly string _holdingKey;
        private readonly string _noteKey;

        public Vessel(string heading, string empty, string holding, string mind, string note)
        {
            Orientation = LayoutOrientation.Vertical;
            SeparationOverride = 4;
            Visible = false;
            _emptyKey = empty;
            _holdingKey = holding;
            _noteKey = note;

            AddChild(new Label { Text = Loc.GetString(heading), StyleClasses = { "LabelHeading" } });
            _holding = new Label { StyleClasses = { "LabelSubText" }, ClipText = true };
            AddChild(_holding);
            var foot = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8 };
            Mind = new Button { Text = Loc.GetString(mind), MinWidth = 130 };
            foot.AddChild(Mind);
            _note = new Label { StyleClasses = { "LabelSubText" }, HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center };
            foot.AddChild(_note);
            AddChild(foot);
        }

        public void Update(List<string> names, WGHearthMind mind)
        {
            _holding.Text = names.Count == 0 ? Loc.GetString(_emptyKey) : Loc.GetString(_holdingKey, ("names", string.Join(", ", names)));
            Mind.Disabled = mind != WGHearthMind.Ready;
            _note.Text = Loc.GetString(_noteKey + mind switch
            {
                WGHearthMind.Cold => "-cold",
                WGHearthMind.NothingCooking => "-nothing",
                WGHearthMind.TooSoon => "-wait",
                _ => "-ready",
            });
        }
    }

    /// <summary>The pan's or the oven's part of the window: a heading, its rows, and the button to mind it.</summary>
    private sealed class Section : BoxContainer
    {
        public readonly Button Mind;
        public event Action<NetEntity>? OnTake;

        private readonly Label _empty;
        private readonly Label _note;
        private readonly BoxContainer _rows;
        private readonly string _noteKey;
        private readonly Dictionary<NetEntity, Row> _byEntity = new();

        public Section(string heading, string empty, string mind, string note)
        {
            Orientation = LayoutOrientation.Vertical;
            SeparationOverride = 4;
            _noteKey = note;

            AddChild(new Label { Text = Loc.GetString(heading), StyleClasses = { "LabelHeading" } });
            _empty = new Label { Text = Loc.GetString(empty), StyleClasses = { "LabelSubText" } };
            AddChild(_empty);
            _rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
            AddChild(_rows);

            var foot = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8 };
            Mind = new Button { Text = Loc.GetString(mind), MinWidth = 130 };
            foot.AddChild(Mind);
            _note = new Label { StyleClasses = { "LabelSubText" }, HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center };
            foot.AddChild(_note);
            AddChild(foot);
        }

        public void Update(List<WGHeatItemView> items, WGHearthMind mind, IEntityManager entMan)
        {
            _empty.Visible = items.Count == 0;

            // Rows are kept from one update to the next, so a button under the mouse isn't swapped out mid-click.
            var present = items.Select(i => i.Entity).ToHashSet();
            foreach (var gone in _byEntity.Keys.Where(k => !present.Contains(k)).ToList())
            {
                _rows.RemoveChild(_byEntity[gone]);
                _byEntity.Remove(gone);
            }

            foreach (var item in items)
            {
                if (!_byEntity.TryGetValue(item.Entity, out var row))
                {
                    row = new Row(item, entMan);
                    var net = item.Entity;
                    row.Take.OnPressed += _ => OnTake?.Invoke(net);
                    _byEntity[item.Entity] = row;
                    _rows.AddChild(row);
                }

                row.Update(item);
            }

            Mind.Disabled = mind != WGHearthMind.Ready;
            _note.Text = Loc.GetString(_noteKey + mind switch
            {
                WGHearthMind.Cold => "-cold",
                WGHearthMind.NothingCooking => "-nothing",
                WGHearthMind.TooSoon => "-wait",
                _ => "-ready",
            });
        }
    }

    /// <summary>One thing on the heat: its picture, its name, how far along it is and a button to take it out.</summary>
    private sealed class Row : BoxContainer
    {
        public readonly Button Take;
        private readonly Label _name;
        private readonly Label _stage;
        private readonly WGHeatBar _bar;

        public Row(WGHeatItemView item, IEntityManager entMan)
        {
            Orientation = LayoutOrientation.Horizontal;
            SeparationOverride = 6;

            // The thing itself if this client can see it, else its prototype's icon.
            if (entMan.TryGetEntity(item.Entity, out var uid))
            {
                var view = new SpriteView { SetSize = new Vector2(32, 32) };
                view.SetEntity(uid);
                AddChild(view);
            }
            else
            {
                AddChild(new TextureRect
                {
                    Texture = WGMinigameArt.Icon(item.Prototype),
                    SetSize = new Vector2(32, 32),
                    Stretch = TextureRect.StretchMode.Scale,
                });
            }

            var middle = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, SeparationOverride = 2 };
            var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
            _name = new Label { HorizontalExpand = true, ClipText = true };
            _stage = new Label { StyleClasses = { "LabelSubText" } };
            top.AddChild(_name);
            top.AddChild(_stage);
            middle.AddChild(top);
            _bar = new WGHeatBar { HorizontalExpand = true };
            middle.AddChild(_bar);
            AddChild(middle);

            Take = new Button { Text = Loc.GetString("wg-hearth-take"), VerticalAlignment = VAlignment.Center };
            AddChild(Take);
        }

        public void Update(WGHeatItemView item)
        {
            _name.Text = item.Name;
            _bar.Set(item.Cook, item.Rate);
            _stage.Text = Loc.GetString(item.Stage switch
            {
                WGHeatStage.Cooking => item.Minded ? "wg-hearth-stage-cooking-minded" : "wg-hearth-stage-cooking",
                WGHeatStage.Done => "wg-hearth-stage-done",
                WGHeatStage.Smoking => "wg-hearth-stage-smoking",
                WGHeatStage.Burned => "wg-hearth-stage-burned",
                WGHeatStage.Paused => "wg-hearth-stage-paused",
                _ => "wg-hearth-stage-waiting",
            });
            _stage.FontColorOverride = item.Stage switch
            {
                WGHeatStage.Cooking when item.Minded => WGHeatBar.CookColor,
                WGHeatStage.Done => WGHeatBar.DoneColor,
                WGHeatStage.Smoking => WGHeatBar.SmokeColor,
                WGHeatStage.Burned => WGHeatBar.BurnColor,
                _ => null,
            };
        }
    }
}

/// <summary>How far along something on the heat is: a marker creeping through cooking, done and smoking toward burned.</summary>
public sealed class WGHeatBar : Control
{
    public static readonly Color CookColor = Color.FromHex("#E8B84A");
    public static readonly Color DoneColor = Color.FromHex("#6FCF6F");
    public static readonly Color SmokeColor = Color.FromHex("#E0914F");
    public static readonly Color BurnColor = Color.FromHex("#E05A4F");
    private static readonly Color TrackColor = Color.FromHex("#1B1B20");
    private static readonly Color EdgeColor = Color.FromHex("#0B0B0E");
    private static readonly Color MarkerColor = Color.FromHex("#FFFFFF");

    /// <summary>How much of the bar cooking takes, and how much being done; smoking takes the rest.</summary>
    private const float CookShare = 0.55f;
    private const float DoneShare = 0.25f;

    private float _cook;
    private float _rate;

    public WGHeatBar()
    {
        MinSize = new Vector2(160, 14);
    }

    /// <summary>Sets where it is (0 to 3, as <see cref="WGHeatItemView.Cook"/>) and how fast it moves each second.</summary>
    public void Set(float cook, float rate)
    {
        _cook = Math.Clamp(cook, 0f, 3f);
        _rate = rate;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        // Creep on between the server's updates, but never past the stage it last reported.
        var ceiling = MathF.Min(3f, MathF.Floor(_cook) + 0.999f);
        _cook = Math.Min(ceiling, _cook + _rate * args.DeltaSeconds);
    }

    /// <summary>How far along the bar a value sits, 0 to 1.</summary>
    private static float Along(float cook)
    {
        if (cook <= 1f)
            return cook * CookShare;
        if (cook <= 2f)
            return CookShare + (cook - 1f) * DoneShare;
        return CookShare + DoneShare + (Math.Min(cook, 3f) - 2f) * (1f - CookShare - DoneShare);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var size = PixelSize;
        var s = UIScale;
        var pad = 2f * s;
        var left = pad;
        var right = size.X - pad;
        var top = pad;
        var bottom = size.Y - pad;
        var width = right - left;
        var cookEnd = left + width * CookShare;
        var doneEnd = left + width * (CookShare + DoneShare);
        var at = left + width * Along(_cook);

        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), EdgeColor);
        handle.DrawRect(new UIBox2(left, top, right, bottom), TrackColor);

        // Cooking fills in gold as it goes; the stages past it wait dim until they are reached.
        handle.DrawRect(new UIBox2(left, top, Math.Min(at, cookEnd), bottom), CookColor.WithAlpha(0.9f));
        handle.DrawRect(new UIBox2(cookEnd, top, doneEnd, bottom), DoneColor.WithAlpha(_cook >= 1f ? 0.9f : 0.28f));
        handle.DrawRect(new UIBox2(doneEnd, top, right, bottom), (_cook >= 3f ? BurnColor : SmokeColor).WithAlpha(_cook >= 2f ? 0.9f : 0.28f));

        // A notch at each stage's start, and the marker.
        handle.DrawRect(new UIBox2(cookEnd - 0.5f * s, 0, cookEnd + 0.5f * s, size.Y), EdgeColor);
        handle.DrawRect(new UIBox2(doneEnd - 0.5f * s, 0, doneEnd + 0.5f * s, size.Y), EdgeColor);
        handle.DrawRect(new UIBox2(at - 1.5f * s, 0, at + 1.5f * s, size.Y), MarkerColor);
    }
}
