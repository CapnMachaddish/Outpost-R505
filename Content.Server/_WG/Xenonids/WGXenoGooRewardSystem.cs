using System.Threading.Tasks;
using Content.Server.Afk;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Xenonids;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids;

/// <summary>Banks black goo for active xenonid play on the character selected when joining the hive.</summary>
public sealed partial class WGXenoGooRewardSystem : EntitySystem
{
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const int PeriodSeconds = 600;
    private const int UnitsPerPeriod = 5;
    private const int RoundLimit = 150;
    private readonly Dictionary<NetUserId, Progress> _progress = new();
    private TimeSpan _nextSample;

    private sealed class Progress(int slot)
    {
        public readonly int Slot = slot;
        public int Seconds;
        public int Paid;
        public bool Saving;
        public bool WarnedFull;
        public TimeSpan RetryAt;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _progress.Clear();
            _nextSample = TimeSpan.Zero;
        });
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        if (_ticker.RunLevel == GameRunLevel.InRound && HasComp<XenoComponent>(args.Entity))
            Track(args.Player.UserId);
    }

    /// <summary>Evolution, a fresh larva and reconnects all keep the first slot and the same round limit.</summary>
    private Progress? Track(NetUserId user)
    {
        if (_progress.TryGetValue(user, out var progress))
            return progress;

        if (_preferences.GetPreferencesOrNull(user) is not { SelectedCharacter: HumanoidCharacterProfile } prefs)
            return null;

        return _progress[user] = new Progress(prefs.SelectedCharacterIndex);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (_ticker.RunLevel != GameRunLevel.InRound || now < _nextSample)
            return;

        if (_nextSample == TimeSpan.Zero)
        {
            _nextSample = now + TimeSpan.FromSeconds(1);
            return;
        }

        _nextSample += TimeSpan.FromSeconds(1);
        foreach (var session in _players.Sessions)
            _ = Sample(session, 1);
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    /// <summary>Only active play earns time. An earned deposit can still settle after death or a reconnect.</summary>
    internal Task Sample(ICommonSession session, int seconds)
    {
        if (session.Status != SessionStatus.InGame || _side.IsSide)
            return Task.CompletedTask;

        var user = session.UserId;
        if (session.AttachedEntity is { } body && HasComp<XenoComponent>(body) &&
            TryComp<MobStateComponent>(body, out var mob) && mob.CurrentState is MobState.Alive or MobState.Critical &&
            !_afk.IsAfk(session) && Track(user) is { } active)
        {
            active.Seconds = Math.Min(active.Seconds + seconds, RoundLimit / UnitsPerPeriod * PeriodSeconds);
        }

        if (!_progress.TryGetValue(user, out var progress) || progress.Saving || _timing.CurTime < progress.RetryAt)
            return Task.CompletedTask;

        var due = progress.Seconds / PeriodSeconds * UnitsPerPeriod - progress.Paid;
        if (due <= 0 || _preferences.GetPreferencesOrNull(user)?.Characters.GetValueOrDefault(progress.Slot)
            is not HumanoidCharacterProfile profile)
            return Task.CompletedTask;

        var amount = Math.Min(due, WGBioOrder.BankCapacity - profile.BankedGoo);
        if (amount > 0)
            return Deposit(session, progress, profile, amount);

        if (!progress.WarnedFull)
        {
            progress.WarnedFull = true;
            _chat.DispatchServerMessage(session, Loc.GetString("wg-xeno-goo-full", ("name", profile.Name)));
        }

        return Task.CompletedTask;
    }

    /// <summary>Use the ATM's slot lock and retain unpaid units if another transfer is in progress.</summary>
    private async Task Deposit(ICommonSession session, Progress progress, HumanoidCharacterProfile profile, int amount)
    {
        var user = session.UserId;
        progress.Saving = true;
        try
        {
            if (!await _preferences.TryChangeChemicalBalance(user, progress.Slot, profile, WGBankedChemical.BlackGoo, amount))
            {
                progress.RetryAt = _timing.CurTime + TimeSpan.FromSeconds(5);
                return;
            }

            progress.Paid += amount;
            progress.WarnedFull = false;
            if (session.Status != SessionStatus.InGame || _progress.GetValueOrDefault(user) != progress)
                return;

            _preferences.ResendPreferences(user);
            _chat.DispatchServerMessage(session, Loc.GetString("wg-xeno-goo-paid",
                ("amount", amount), ("name", profile.Name), ("total", profile.BankedGoo + amount),
                ("capacity", WGBioOrder.BankCapacity)));
        }
        catch (Exception e)
        {
            progress.RetryAt = _timing.CurTime + TimeSpan.FromSeconds(30);
            Log.Error($"Failed to process xenonid goo reward for {user}, slot {progress.Slot}: {e}");
        }
        finally
        {
            progress.Saving = false;
        }
    }
}
