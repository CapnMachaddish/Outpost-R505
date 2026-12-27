using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Content.Client.Harness.Protocol;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.Chat;
using Robust.Client;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.Harness;

// What the game is doing and has just said.
public sealed partial class HarnessCommands
{
    private const int MaxHeard = 500;

    private readonly List<Heard> _popups = [];
    private readonly List<Heard> _chat = [];
    private readonly List<string> _printed = [];
    private readonly ConditionalWeakTable<PopupSystem.PopupLabel, Heard> _seenPopups = new();

    private void StartListening()
    {
        _console.AddString += (_, args) => Print(args.Text);
        _console.AddFormatted += (_, args) => Print(args.Message);
        _uiManager.GetUIController<ChatUIController>().MessageAdded += OnChat;
    }

    private void Print(FormattedMessage message)
    {
        if (_printed.Count < MaxHeard)
            _printed.Add(message.ToString());
    }

    private void OnChat(ChatMessage message)
    {
        Remember(_chat, new Heard(_timing.RealTime, message.Channel.ToString(),
            FormattedMessage.RemoveMarkupPermissive(message.WrappedMessage)));
    }

    // A popup is gone in a second or two, so each one is noted as it comes up.
    private void Listen()
    {
        if (!_entities.TrySystem(out PopupSystem? popups))
            return;

        foreach (var label in popups.WorldLabels.Concat<PopupSystem.PopupLabel>(popups.CursorLabels))
        {
            if (_seenPopups.TryGetValue(label, out var seen))
            {
                if (seen.Text != label.Text)
                {
                    seen.Text = label.Text;
                    seen.Time = _timing.RealTime;
                }

                continue;
            }

            var heard = new Heard(_timing.RealTime, label.Type.ToString(), label.Text);
            _seenPopups.Add(label, heard);
            Remember(_popups, heard);
        }
    }

    private static void Remember(List<Heard> list, Heard heard)
    {
        list.Add(heard);
        if (list.Count > MaxHeard)
            list.RemoveAt(0);
    }

    private object[] Recent(List<Heard> list, float seconds)
    {
        var since = _timing.RealTime - TimeSpan.FromSeconds(seconds);
        return list.Where(h => h.Time >= since)
            .Select(h => (object) new { ago = Math.Round((_timing.RealTime - h.Time).TotalSeconds, 1), kind = h.Kind, text = h.Text })
            .ToArray();
    }

    private IEnumerator<object?> State(CommandLine line)
    {
        var seconds = line.Number("the seconds to look back", 15);
        var windows = _ui.Snapshot().SelectMany(n => n.All()).Where(n => n.Source is BaseWindow)
            .Select(n => new { type = n.Type, title = n.Text, path = n.Path, rect = n.Rect }).ToArray();

        yield return new
        {
            run = _client.RunLevel.ToString(),
            screen = ScreenName(),
            tick = _timing.CurTick.Value,
            fps = (int) Math.Round(_timing.FramesPerSecondAvg),
            user = _player.LocalSession?.Name,
            player = _player.LocalEntity is { } uid && _entities.EntityExists(uid) ? DescribeEntity(uid) : null,
            windows,
            popups = Recent(_popups, seconds),
            chat = Recent(_chat, seconds),
        };
    }

    private string ScreenName()
    {
        return _states.CurrentState.GetType().Name switch
        {
            "LobbyState" => "lobby",
            "GameplayState" => "game",
            var other => other,
        };
    }

    private IEnumerator<object?> WaitFor(CommandLine line)
    {
        var timeout = line.Option("timeout") is { } text ? CommandLine.ParseNumber(text, "--timeout") : 30;
        var kind = line.Need("what to wait for: ui, gone, screen, popup, chat, entity or recorded");
        var start = _timing.RealTime;
        Func<object?> check;
        switch (kind)
        {
            case "ui":
            case "gone":
                var selector = UiSelector.Parse(line.NeedRest("a selector"));
                check = kind == "ui"
                    ? () => selector.Find(_ui.Snapshot()).FirstOrDefault()?.Describe()
                    : () => selector.Find(_ui.Snapshot()).Count == 0 ? "gone" : null;
                break;
            case "screen":
                var screen = line.NeedRest("lobby or game");
                check = () => ScreenName() == screen ? screen : null;
                break;
            case "popup":
            case "chat":
                var part = CommandLine.Unquote(line.NeedRest("a part of the text"));
                var list = kind == "popup" ? _popups : _chat;
                // The line may already be there when the wait starts, a moment after what caused it.
                var since = start - TimeSpan.FromSeconds(2);
                check = () => list.LastOrDefault(h => h.Time >= since && h.Text.Contains(part, StringComparison.OrdinalIgnoreCase))?.Text;
                break;
            case "entity":
                var target = line.NeedRest("an entity");
                check = () => TryFindEntity(target, out var found) ? DescribeEntity(found) : null;
                break;
            case "recorded":
                check = () => _recording is { Busy: false } ? _recording.Report() : null;
                break;
            default:
                throw new HarnessException($"can't wait for '{kind}'; there are ui, gone, screen, popup, chat, entity and recorded");
        }

        while (true)
        {
            if (check() is { } found)
            {
                yield return new { found, after = Math.Round((_timing.RealTime - start).TotalSeconds, 1) };
                yield break;
            }

            if (_timing.RealTime - start > TimeSpan.FromSeconds(timeout))
                throw new HarnessException($"nothing after {timeout} s");

            yield return null;
        }
    }

    private sealed class Heard(TimeSpan time, string kind, string text)
    {
        public TimeSpan Time = time;
        public readonly string Kind = kind;
        public string Text = text;
    }
}
