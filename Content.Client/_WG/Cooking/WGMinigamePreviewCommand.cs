using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.Reagent;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.Cooking;

/// <summary>
/// Opens the cooking minigames playing themselves, one after another, so their looks can be checked without setting a
/// kitchen up. With <c>shots</c> it saves frames of each to the user data folder's WGPreview directory; with
/// <c>quit</c> it closes the client when the last is done. Client-side only.
/// </summary>
public sealed partial class WGMinigamePreviewCommand : LocalizedCommands
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IGameController _controller = default!;
    [Dependency] private IEntityManager _entMan = default!;

    public override string Command => "wg_minigame_preview";

    /// <summary>Every preview by name: what to put in the window.</summary>
    private static readonly Dictionary<string, Func<IEntityManager, Control>> Previews = new()
    {
        ["oven"] = _ =>
        {
            var game = new WGBakeMinigame();
            foreach (var dish in new[] { "FoodBreadPlain", "FoodPieApple", "WGFoodQuiche" })
            {
                if (WGMinigameArt.Icon(dish) is { } icon)
                    game.Dishes.Add(icon);
            }

            return game;
        },
        ["flip"] = _ => new WGFlipMinigame { Dish = WGMinigameArt.Icon("WGFoodOmelette") },
        ["stir"] = _ => new WGStirMinigame(),
        ["chop"] = _ =>
        {
            var game = new WGChopMinigame();
            game.Setup(WGMinigameArt.Icon("FoodPotato"), new UIBox2(0.25f, 0.3f, 0.75f, 0.72f), 3);
            return game;
        },
        ["knead"] = _ => new WGKneadMinigame(),
        ["roll"] = _ => new WGRollMinigame(),
        ["whisk"] = _ => new WGWhiskMinigame(),
        ["fillet"] = _ => new WGFilletMinigame { Fish = WGMinigameArt.Icon("WGFishCarp") },
        ["steep"] = _ => new WGSteepMinigame(),
        ["grind"] = _ => new WGGrindMinigame { Dish = WGMinigameArt.Icon("WGFoodOmelette") },
        ["plate"] = _ => new WGPlateMinigame { Dish = WGMinigameArt.Icon("WGFoodQuiche") },
        ["board"] = entMan =>
        {
            var window = new WGPrepBoardWindow();
            window.Update(new WGPrepBoardState(
                new List<WGPrepItemView>
                {
                    new(new NetEntity(900011), Named("FoodPotato"), "FoodPotato", 2, new List<string> { Named("WGFoodPotatoSliced") }, new List<int> { 2 }),
                    new(new NetEntity(900012), Named("FoodDough"), "FoodDough", 0, new List<string>(), new List<int>(),
                        new List<WGBoardWork> { WGBoardWork.Knead, WGBoardWork.Roll }),
                    new(new NetEntity(900013), Named("WGFishCarp"), "WGFishCarp", 1, new List<string> { Named("FoodMeatFish") }, new List<int> { 1 }, null, true),
                    // Nothing in the game cuts two ways yet; the window lays a choice out one to a line.
                    new(new NetEntity(900014), Named("FoodMeat"), "FoodMeat", 2,
                        new List<string> { Named("WGFoodMeatMince"), Named("FoodMeatCutlet") }, new List<int> { 2, 3 }),
                    new(new NetEntity(900015), Named("FoodCakeBatter"), "FoodCakeBatter", 0, new List<string>(), new List<int>(),
                        new List<WGBoardWork> { WGBoardWork.Whisk }),
                    new(new NetEntity(900016), Named("WGFoodGarlicClove"), "WGFoodGarlicClove", 0, new List<string>(), new List<int>()),
                },
                new List<WGPrepRecipeView>
                {
                    new(Named("FoodBreadPlain"), "FoodBreadPlain", new List<string> { Named("FoodDough") }, new List<string>(), true, "preview", true),
                    new(Named("WGFoodQuiche"), "WGFoodQuiche", new List<string> { Named("FoodDough") },
                        new List<string> { Named("FoodEgg"), Named("FoodCheeseSlice") }, true),
                    new(Named("FoodPieApple"), "FoodPieApple", new List<string>(), new List<string> { Named("FoodApple"), Named("FoodDoughPie") }, true),
                }), entMan);
            return window;
        },
        ["hearth"] = entMan =>
        {
            var window = new WGHearthWindow();
            window.Update(new WGHearthState(true, true,
                new List<WGHeatItemView>
                {
                    new(new NetEntity(900001), Named("WGRawOmelette"), "WGRawOmelette", "WGFoodOmelette", WGHeatStage.Cooking, 0.62f, 0.04f, true),
                    new(new NetEntity(900002), Named("WGFoodFriedEgg"), "WGFoodFriedEgg", null, WGHeatStage.Done, 1.4f, 0.03f, false),
                },
                WGHearthMind.Ready, true,
                new List<WGHeatItemView>
                {
                    new(new NetEntity(900003), Named("FoodDough"), "FoodDough", "FoodBreadPlain", WGHeatStage.Cooking, 0.35f, 0.02f, false),
                    new(new NetEntity(900004), Named("FoodPieApple"), "FoodPieApple", null, WGHeatStage.Smoking, 2.5f, 0.03f, false),
                    new(new NetEntity(900005), Named("WGFoodBurnedMess"), "WGFoodBurnedMess", null, WGHeatStage.Burned, 3f, 0f, false),
                },
                WGHearthMind.TooSoon, false, null, WGHearthMind.NothingCooking,
                true,
                new List<string>
                {
                    Soup("WGSoupPotatoSoup"), Soup("WGSoupHeartyStew"),
                    Robust.Shared.Localization.Loc.GetString("wg-hearth-pot-waiting", ("item", Named("WGFoodGarlicClove"))),
                },
                WGHearthMind.Ready), entMan);
            return window;
        },
    };

    /// <summary>A thing's name as the game gives it, for a preview that has no entity to ask.</summary>
    private static string Named(string id)
    {
        return IoCManager.Resolve<IPrototypeManager>().TryIndex<EntityPrototype>(id, out var proto) ? proto.Name : id;
    }

    private static string Soup(string id)
    {
        return IoCManager.Resolve<IPrototypeManager>().TryIndex<ReagentPrototype>(id, out var soup) ? soup.LocalizedName : id;
    }

    /// <summary>The heading a preview's game has in its real window.</summary>
    private static string Title(string name)
    {
        return name switch
        {
            "oven" => Robust.Shared.Localization.Loc.GetString("wg-oven-game-title"),
            "flip" => Robust.Shared.Localization.Loc.GetString("wg-flip-game-title"),
            "stir" => Robust.Shared.Localization.Loc.GetString("wg-stir-game-title"),
            "chop" => Robust.Shared.Localization.Loc.GetString("wg-chop-title", ("item", Named("FoodPotato"))),
            "knead" => Robust.Shared.Localization.Loc.GetString("wg-knead-game-title", ("item", Named("FoodDough"))),
            "roll" => Robust.Shared.Localization.Loc.GetString("wg-roll-game-title", ("item", Named("FoodDough"))),
            "whisk" => Robust.Shared.Localization.Loc.GetString("wg-whisk-game-title", ("item", Named("FoodCakeBatter"))),
            "fillet" => Robust.Shared.Localization.Loc.GetString("wg-fillet-game-title", ("item", Named("WGFishCarp"))),
            "steep" => Robust.Shared.Localization.Loc.GetString("wg-steep-game-title"),
            "grind" => Robust.Shared.Localization.Loc.GetString("wg-grind-game-title"),
            "plate" => Robust.Shared.Localization.Loc.GetString("wg-plate-game-title"),
            _ => name,
        };
    }

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var names = args.Where(a => Previews.ContainsKey(a)).ToList();
        if (names.Count == 0)
            names = Previews.Keys.ToList();

        var shots = args.Contains("shots");
        var quit = args.Contains("quit");
        // A moment first, so a preview asked for at launch opens once the screen has its size.
        var show = new Show(names, shots, quit, this);
        Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1.5), show.Step);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return CompletionResult.FromOptions(Previews.Keys.Append("shots").Append("quit"));
    }

    /// <summary>Saves the whole frame, named for the preview, the shot and where its window sits in it (left, top, right, bottom).</summary>
    private void Save(string name, int shot, UIBox2i window)
    {
        _clyde.Screenshot(ScreenshotType.Final, image => Write($"{name}_{shot}_{window.Left}_{window.Top}_{window.Right}_{window.Bottom}", image));
    }

    private void Write(string name, Image<Rgb24> image)
    {
        var dir = new ResPath("/WGPreview");
        if (!_resources.UserData.IsDir(dir))
            _resources.UserData.CreateDir(dir);
        using var file = _resources.UserData.Open(dir / $"{name}.png", FileMode.Create, FileAccess.Write, FileShare.None);
        image.SaveAsPng(file);
    }

    /// <summary>Runs the previews in turn: each gets a window for a while, with a picture taken now and then.</summary>
    private sealed class Show
    {
        /// <summary>Seconds between looks at the clock; windows open and close from a timer, never inside a frame update.</summary>
        private const float Tick = 0.1f;

        /// <summary>Seconds into a preview at which a picture is taken; the preview closes after the last.</summary>
        private static readonly float[] ShotAt = { 0.6f, 3f, 5.5f, 8.2f };

        private readonly List<string> _names;
        private readonly bool _shots;
        private readonly bool _quit;
        private readonly WGMinigamePreviewCommand _command;
        private DefaultWindow? _window;
        private int _index = -1;
        private int _shot;
        private float _time;

        public Show(List<string> names, bool shots, bool quit, WGMinigamePreviewCommand command)
        {
            _names = names;
            _shots = shots;
            _quit = quit;
            _command = command;
        }

        public void Step()
        {
            if (_index < 0)
            {
                if (!Next())
                    return;
            }
            else
            {
                _time += Tick;
                if (_shot >= ShotAt.Length)
                {
                    // A moment for the last picture to be written before the window goes.
                    if (_time > ShotAt[^1] + 0.6f && !Next())
                        return;
                }
                else if (_time >= ShotAt[_shot])
                {
                    if (_shots && _window != null)
                        _command.Save(_names[_index], _shot, _window.GlobalPixelRect);
                    _shot++;
                }
            }

            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(Tick), Step);
        }

        /// <summary>Opens the next preview; false when there are no more.</summary>
        private bool Next()
        {
            _window?.Close();
            _window = null;
            _index++;
            _shot = 0;
            _time = 0f;
            if (_index >= _names.Count)
            {
                if (_quit)
                    _command._controller.Shutdown("wg_minigame_preview");
                return false;
            }

            var content = Previews[_names[_index]](_command._entMan);
            if (content is DefaultWindow own)
            {
                _window = own;
            }
            else
            {
                var game = (WGMinigame) content;
                game.Demo = true;
                var panel = new WGMinigamePanel();
                var title = Title(_names[_index]);
                _window = new DefaultWindow { Title = title, MinSize = new Vector2(560, 440), SetSize = new Vector2(600, 480) };
                _window.Contents.AddChild(panel);
                panel.Open(game, title, string.Empty);
            }

            _window.OpenCentered();
            return true;
        }
    }
}
