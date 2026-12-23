using System.Linq;
using Content.Client._WG.PowderToy.Engine;
using Content.Client.Administration.Managers;
using Robust.Client;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Console;
using Robust.Shared.Timing;

namespace Content.Client._WG.PowderToy;

/// <summary>
/// Opens the game, for admins; players use the Gamehub. On a server the console checks <c>clientCommandPerms.yml</c>.
/// </summary>
public sealed partial class PowderToyCommand : LocalizedCommands
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override string Command => "powdertoy";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (Allowed(_admin, shell))
            _ui.GetUIController<PowderToyUIController>().Open();
    }

    /// <summary>
    /// Refuses anyone but an admin on the main menu too, where the console runs every command. A development build allows
    /// it there, for testing without a server.
    /// </summary>
    public static bool Allowed(IClientAdminManager admin, IConsoleShell shell)
    {
#if FULL_RELEASE
        if (!admin.IsActive())
        {
            shell.WriteError(Robust.Shared.Localization.Loc.GetString("cmd-powdertoy-not-admin"));
            return false;
        }
#endif
        return true;
    }
}

/// <summary>
/// Plays each fixed scene in the window for a few seconds and logs how long ticks and client frames took. With
/// <c>quit</c> it closes the client when done.
/// </summary>
public sealed partial class PowderToyBenchCommand : LocalizedCommands
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IGameController _controller = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override string Command => "powdertoy_bench";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (!PowderToyCommand.Allowed(_admin, shell))
            return;

        var bench = new Bench(_log.GetSawmill("powder.toy.bench"), args.Contains("quit") ? _controller : null);
        _ui.WindowRoot.AddChild(bench);
    }

    /// <summary>Drives the benchmark from the frame loop: first with no window, for comparison, then each scene.</summary>
    private sealed class Bench : Control
    {
        private const float SceneSeconds = 8f;

        // Loading a scene and settling isn't counted.
        private const float WarmUpSeconds = 1f;

        private readonly ISawmill _sawmill;
        private readonly IGameController? _quit;
        private readonly List<float> _frames = new();
        private readonly List<float> _uploads = new();
        private readonly List<float> _ticks = new();
        private readonly List<float> _draws = new();
        private PowderToyWindow? _window;
        private PowderToyTimes? _times;
        private int _scene = -1;
        private float _time;
        private bool _counting;
        private bool _switching;

        public Bench(ISawmill sawmill, IGameController? quit)
        {
            _sawmill = sawmill;
            _quit = quit;
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);

            if (_switching)
                return;

            // A long hitch, such as loading, counts as one frame.
            _time += Math.Min(args.DeltaSeconds, 0.1f);
            if (!_counting)
            {
                if (_time < WarmUpSeconds)
                    return;

                _counting = true;
                _frames.Clear();
                _uploads.Clear();
                if (_window?.Screen.Session is { } session)
                {
                    _times ??= session.Listen();
                    session.TakeTimes(_times, _ticks, _draws);
                }

                _ticks.Clear();
                _draws.Clear();
                return;
            }

            _frames.Add(args.DeltaSeconds * 1000f);
            if (_window != null)
            {
                _uploads.Add(_window.Screen.UploadTime);
                if (_times != null)
                    _window.Screen.Session?.TakeTimes(_times, _ticks, _draws);
            }

            if (_time < WarmUpSeconds + SceneSeconds)
                return;

            // Windows can't open or close while the UI tree is being updated.
            _switching = true;
            UserInterfaceManager.DeferAction(Finish);
        }

        private void Finish()
        {
            _switching = false;
            if (_scene < 0)
            {
                _sawmill.Info($"no window: frame {Summary(_frames)}");
                _window = new PowderToyWindow();
                _window.OpenCentered();
            }
            else
            {
                var particles = _window!.Screen.Session?.ParticleCount ?? 0;
                _sawmill.Info($"{PowderScenes.All[_scene].Name}: {particles} particles, " +
                              $"{_ticks.Count / SceneSeconds:0.0} ticks/s, " +
                              $"{_draws.Count / SceneSeconds:0.0} pictures/s, " +
                              $"simulate {Summary(_ticks)}, " +
                              $"draw {Summary(_draws)}, " +
                              $"upload {Summary(_uploads)}, frame {Summary(_frames)}");
            }

            _scene++;
            _time = 0;
            _counting = false;
            if (_scene < PowderScenes.All.Length)
            {
                var scene = _scene;
                _window!.Screen.Session?.Edit(sim => PowderScenes.Load(sim, scene));
                return;
            }

            _sawmill.Info("done");
            _window!.Close();
            Orphan();
            _quit?.Shutdown("powdertoy_bench");
        }

        private static string Summary(IEnumerable<float> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            return sorted.Count == 0
                ? "none"
                : $"fastest tenth {sorted[sorted.Count / 10]:0.00}, median {sorted[sorted.Count / 2]:0.00}, p95 {sorted[(int) (sorted.Count * 0.95f)]:0.00} ms";
        }
    }
}
