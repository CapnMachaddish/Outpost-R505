#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Content.Client._WG.Feedback;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Feedback;
using Content.Shared.Database;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>
/// A report carries the moment its form was opened, not the moment it was sent; a form that wasn't sent comes back; and a
/// report sent twice is stored once.
/// </summary>
[TestFixture]
public sealed class FeedbackMomentTest : InteractionTest
{
    private const string Description = "I was flying and the helm let go of me for no reason.";

    // One for each test: the server knows a report by its text, and a pooled pair keeps those of the test before.
    private string _title = string.Empty;
    private readonly List<FeedbackResultEvent> _answers = new();

    public override async Task Setup()
    {
        await base.Setup();
        _title = $"The helm let go of me {Guid.NewGuid()}";
    }

    [Test]
    public async Task TheReportCarriesTheMomentTheFormOpened()
    {
        var system = CEntMan.System<FeedbackSystem>();
        var log = Server.ResolveDependency<ILogManager>().GetSawmill("feedback.moment");
        await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Cooldown, 0));
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            var before = await Position();
            var window = await OpenForm();
            await Server.WaitPost(() =>
            {
                log.Warning("The helm took 17 ms");
                log.Warning("Something else");
                log.Warning("The helm took 18 ms");
            });
            var after = await Walk(3);

            await Client.WaitPost(() =>
            {
                Fill(window);
                window.FindControl<OptionButton>("WhenOption").SelectId((int) FeedbackWhen.Minutes);
                window.Submit();
            });
            var id = await Stored();
            using var context = await Context(id);
            var root = context.RootElement;
            var moment = root.GetProperty("moment");
            var opened = Time(moment, "opened_utc");
            var helm = Lines(root.GetProperty("server_log"), "The helm took").ToList();
            Assert.Multiple(() =>
            {
                Assert.That(moment.GetProperty("captured").GetString(), Is.EqualTo("open"));
                Assert.That(moment.GetProperty("when").GetString(), Is.EqualTo("minutes"));
                Assert.That(opened, Is.LessThan(Time(moment, "submitted_utc")));
                Assert.That(Time(moment, "server_started_utc"), Is.LessThan(opened));
                Assert.That(moment.GetProperty("round_id").GetInt32(), Is.EqualTo(moment.GetProperty("round_id_submitted").GetInt32()));

                Assert.That(ReportedPosition(root), Is.EqualTo(before.X).Within(0.5f), "The report has where the player was when they sent it.");
                Assert.That(helm, Has.Count.EqualTo(1), "The same line is there twice, or what was logged after the opening is not there.");
                Assert.That(helm[0].GetProperty("repeats").GetInt32(), Is.EqualTo(2));
                Assert.That(helm[0].GetProperty("message").GetString(), Is.EqualTo("The helm took 17 ms"));

                foreach (var name in new[] { "server", "client", "admin" })
                {
                    var part = root.GetProperty("log_window").GetProperty(name);
                    var from = Time(part, "from_utc");
                    Assert.That(from, Is.EqualTo(opened.AddMinutes(-20)).Within(TimeSpan.FromSeconds(70)), $"The {name} log starts elsewhere.");
                    Assert.That(Time(part, "to_utc"), Is.EqualTo(Time(moment, "submitted_utc")));
                    Assert.That(Time(part, "covered_from_utc"), Is.GreaterThanOrEqualTo(from));
                    Assert.That(part.GetProperty("dropped").GetInt32(), Is.GreaterThanOrEqualTo(0));
                }
            });

            // A moment the server never took down, which is what a client gets that names another player's.
            await Send(new FeedbackSubmitEvent { Title = $"{_title} again", Description = Description, Moment = Guid.NewGuid() });
            using var fallback = await Context(await Stored());
            moment = fallback.RootElement.GetProperty("moment");
            Assert.Multiple(() =>
            {
                Assert.That(moment.GetProperty("captured").GetString(), Is.EqualTo("submit"));
                Assert.That(moment.GetProperty("opened_utc").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(ReportedPosition(fallback.RootElement), Is.EqualTo(after.X).Within(0.5f));
            });
        }
        finally
        {
            system.Answered -= _answers.Add;
        }
    }

    [Test]
    public async Task AFormLeftOpenBeginsAnewWhenThePlayerWrites()
    {
        var system = CEntMan.System<FeedbackSystem>();
        var controller = UiMan.GetUIController<FeedbackUIController>();
        var freshFor = controller.FreshFor;
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            var window = await OpenForm();
            var opened = controller.Moment;
            var openedAt = DateTime.UtcNow;
            await Walk(2);

            // The server takes a player down once in five seconds.
            await WaitFor(() => DateTime.UtcNow - openedAt > Content.Server._WG.Feedback.FeedbackMoments.Interval, "Time stood still.");
            Assert.That(controller.Moment, Is.EqualTo(opened), "The moment moved with nothing written.");

            // Written soon enough after the opening, it is about the opening.
            await Client.WaitPost(() => Fill(window));
            await Look();
            Assert.That(controller.Moment, Is.EqualTo(opened), "The moment moved within a minute of the opening.");

            // Emptied, and written in again later.
            await Client.WaitPost(() =>
            {
                window.Clear();
                controller.FreshFor = TimeSpan.Zero;
            });
            await Look();
            Assert.That(controller.Moment, Is.EqualTo(opened));
            var here = await Position();
            var began = DateTime.UtcNow;
            await Client.WaitPost(() => Fill(window));
            await WaitFor(() => controller.Moment != opened, "The moment is still the one of the opening.");
            var moment = controller.Moment;
            await Look();
            await Walk(2);

            // With text in it the form keeps its moment, also when it is closed and taken up again.
            await Client.WaitPost(() => window.FindControl<TextEdit>("StepsEdit").TextRope = new Rope.Leaf("1. Fly."));
            await Look();
            await Client.WaitPost(() => window.Close());
            window = await OpenForm();
            await Look();
            Assert.That(controller.Moment, Is.EqualTo(moment), "A form with text in it lost its moment.");

            await Client.WaitPost(() => window.Submit());
            using var context = await Context(await Stored());
            var root = context.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("moment").GetProperty("captured").GetString(), Is.EqualTo("open"));
                Assert.That(Time(root.GetProperty("moment"), "opened_utc"), Is.GreaterThanOrEqualTo(began));
                Assert.That(ReportedPosition(root), Is.EqualTo(here.X).Within(0.5f));
            });
        }
        finally
        {
            controller.FreshFor = freshFor;
            system.Answered -= _answers.Add;
        }

        return;

        // Long enough for the form to look at itself.
        async Task Look()
        {
            var watch = Stopwatch.StartNew();
            await WaitFor(() => watch.Elapsed > TimeSpan.FromSeconds(1.5), "Time stood still.");
        }
    }

    [Test]
    public async Task NothingIsTakenDownWhileReportsAreOff()
    {
        var system = CEntMan.System<FeedbackSystem>();
        var id = Guid.NewGuid();
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Enabled, false));
            await Client.WaitPost(() => system.Open(id));
            await RunTicks(10);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Enabled, true));
            await Send(new FeedbackSubmitEvent { Title = _title, Description = Description, Moment = id });
            using var context = await Context(await Stored());
            Assert.That(context.RootElement.GetProperty("moment").GetProperty("captured").GetString(), Is.EqualTo("submit"));
        }
        finally
        {
            system.Answered -= _answers.Add;
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Enabled, true));
        }
    }

    [Test]
    public async Task AFormThatWasntSentComesBackAfterALostConnection()
    {
        var before = await Position();
        var window = await OpenForm();
        await Client.WaitPost(() => Fill(window));

        // Closed and opened again.
        await Client.WaitPost(() => window.Close());
        window = await OpenForm();
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.Read().Title, Is.EqualTo(_title));
            Assert.That(window.FindControl<BoxContainer>("DraftRow").Visible, Is.True);
        });
        await Walk(3);

        // The connection drops with the form open, and the player comes back under the same account.
        var name = ServerSession.Name;
        await Pair.Disconnect();
        var dropped = DateTime.UtcNow;
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await Pair.RunTicksSync(30);
        await WaitFor(() => Client.Session?.Status == Robust.Shared.Enums.SessionStatus.InGame, "The client did not come back.");

        var system = CEntMan.System<FeedbackSystem>();
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            window = await OpenForm();
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.Read().Title, Is.EqualTo(_title), "The text was lost with the connection.");
                Assert.That(window.Read().Description, Is.EqualTo(Description));
            });

            await Client.WaitPost(() => window.Submit());
            using var context = await Context(await Stored());
            var root = context.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(root.GetProperty("moment").GetProperty("captured").GetString(), Is.EqualTo("open"));
                Assert.That(Time(root.GetProperty("moment"), "opened_utc"), Is.LessThan(dropped));
                Assert.That(ReportedPosition(root), Is.EqualTo(before.X).Within(0.5f));
            });

            // Stored, so it isn't offered again.
            await Client.WaitAssertion(() => Assert.That(window.Read().HasText, Is.False, "The form was not emptied."));
            await Client.WaitPost(() => window.Close());
            window = await OpenForm();
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.Read().HasText, Is.False, "The report came back after it was stored.");
                Assert.That(window.FindControl<BoxContainer>("DraftRow").Visible, Is.False);
            });
            await Client.WaitPost(() => window.Close());
        }
        finally
        {
            system.Answered -= _answers.Add;
        }
    }

    [Test]
    public async Task ADamagedDraftLeavesAnEmptyForm()
    {
        var disk = Client.ResolveDependency<IResourceManager>().UserData;
        var folder = new ResPath("/Feedback");
        var window = await OpenForm();
        await Client.WaitPost(() =>
        {
            Fill(window);
            window.Close();
        });

        var files = disk.DirectoryEntries(folder).ToList();
        Assert.That(files, Is.Not.Empty, "Precondition: the form was kept on the disk.");
        await Client.WaitPost(() =>
        {
            foreach (var file in files)
            {
                disk.WriteAllText(folder / file, new string('\0', 200));
            }
        });

        window = await OpenForm();
        await Client.WaitPost(() =>
        {
            Assert.That(window.Read().HasText, Is.False);
            Fill(window);
            window.Close();
        });

        // The next one is kept as ever.
        window = await OpenForm();
        await Client.WaitPost(() =>
        {
            Assert.That(window.Read().Title, Is.EqualTo(_title));
            window.FindControl<LineEdit>("TitleEdit").Text = string.Empty;
            window.FindControl<TextEdit>("DescriptionEdit").TextRope = Rope.Leaf.Empty;
            window.Close();
        });
        Assert.That(disk.DirectoryEntries(folder), Is.Empty, "An emptied form is still on the disk.");
    }

    [Test]
    public async Task AReportSentAgainIsStoredOnce()
    {
        var system = CEntMan.System<FeedbackSystem>();
        var admins = Server.ResolveDependency<IAdminManager>();
        var key = Guid.NewGuid();
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            // The test player is an admin, whom the cooldown doesn't hold.
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(FeedbackCVars.Cooldown, 600);
                if (admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            });

            await Send(Again());
            var first = await Stored();
            await Send(Again());
            Assert.That(await Stored(), Is.EqualTo(first), "The report was stored twice.");

            // Without the key the server has only the database to go by, as after a restart.
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Cooldown, 0));
            key = Guid.NewGuid();
            await Send(Again());
            Assert.That(await Stored(), Is.EqualTo(first), "The report was stored again after the key was lost.");

            var more = Again();
            more.Steps = "1. Fly.";
            await Send(more);
            Assert.That(await Stored(), Is.Not.EqualTo(first), "What the player added was thrown away.");

            // The same words about another area, or worse than the player first said.
            foreach (var known in new[] { true, false })
            {
                if (!known)
                    key = Guid.NewGuid();
                await Send(Again());
                Assert.That(await Stored(), Is.EqualTo(first));
                var other = Again();
                (other.Severity, other.Category) = known ? (FeedbackSeverity.Blocking, other.Category) : (other.Severity, "medical");
                await Send(other);
                Assert.That(await Stored(), Is.Not.EqualTo(first), "A change of the area or the severity was thrown away.");
            }
        }
        finally
        {
            system.Answered -= _answers.Add;
            await Server.WaitPost(() =>
            {
                if (admins.IsAdmin(ServerSession, includeDeAdmin: true))
                    admins.ReAdmin(ServerSession);
            });
        }

        return;

        FeedbackSubmitEvent Again()
        {
            return new FeedbackSubmitEvent { Title = _title, Description = Description, Key = key };
        }
    }

    /// <summary>A form opened again before the server answered the last report waits for that, and keeps what is written meanwhile.</summary>
    [Test]
    public async Task AnotherReportWaitsForTheAnswer()
    {
        var system = CEntMan.System<FeedbackSystem>();
        await Server.WaitPost(() => Server.CfgMan.SetCVar(FeedbackCVars.Cooldown, 0));
        _answers.Clear();
        system.Answered += _answers.Add;
        try
        {
            var window = await OpenForm();
            await Client.WaitPost(() =>
            {
                Fill(window);
                window.Submit();
                window.Close();
                UiMan.GetUIController<FeedbackUIController>().ToggleWindow();
            });

            // Only the client goes on, so there is no answer yet.
            FeedbackWindow? again = null;
            for (var i = 0; i < 100 && again == null; i++)
            {
                await Client.WaitRunTicks(1);
                await Client.WaitPost(() => again = UiMan.WindowRoot.Children.OfType<FeedbackWindow>().FirstOrDefault());
            }

            Assert.That(again, Is.Not.Null, "The form did not open.");
            var changed = $"{_title}, twice";
            await Client.WaitAssertion(() =>
            {
                Assert.That(_answers, Is.Empty, "Precondition: the server has not answered.");
                Assert.That(again!.FindControl<Button>("SubmitButton").Disabled, Is.True);
                again.FindControl<LineEdit>("TitleEdit").Text = changed;
                again.Submit();
            });
            var first = await Stored();
            await Pair.RunTicksSync(20);
            Assert.That(_answers, Is.Empty, "The second one was sent before the first was answered.");

            await Client.WaitPost(() =>
            {
                Assert.That(again!.Read().Title, Is.EqualTo(changed), "The answer to the first took the second away.");
                Assert.That(again.FindControl<Button>("SubmitButton").Disabled, Is.False);
                again.Close();
            });
            window = await OpenForm();
            await Client.WaitPost(() =>
            {
                Assert.That(window.Read().Title, Is.EqualTo(changed), "The draft of the second is gone.");
                window.Submit();
            });
            Assert.That(await Stored(), Is.Not.EqualTo(first));
            await Client.WaitPost(() => window.Close());
        }
        finally
        {
            system.Answered -= _answers.Add;
        }
    }

    /// <summary>A draft that couldn't be written is written later, though nothing was typed since.</summary>
    [Test]
    public async Task ADraftThatCouldNotBeKeptIsTriedAgain()
    {
        var disk = Client.ResolveDependency<IResourceManager>().UserData;
        var folder = new ResPath("/Feedback");
        var window = await OpenForm();
        await Client.WaitPost(() =>
        {
            Fill(window);
            window.Close();
        });
        var kept = folder / disk.DirectoryEntries(folder).Single();
        var blocked = kept.WithName($"{kept.FilenameWithoutExtension}-new.{kept.Extension}");

        window = await OpenForm();
        var changed = $"{_title}, later";
        await Client.WaitPost(() =>
        {
            // Nothing can be written where there is a folder.
            disk.CreateDir(blocked);
            window.FindControl<LineEdit>("TitleEdit").Text = changed;
        });
        // It warns of that, which would fail the test.
        var failureLevel = Pair.ClientLogHandler.FailureLevel;
        Pair.ClientLogHandler.FailureLevel = LogLevel.Error;
        try
        {
            var watch = Stopwatch.StartNew();
            await WaitFor(() => watch.Elapsed > TimeSpan.FromSeconds(4), "Time stood still.");
        }
        finally
        {
            Pair.ClientLogHandler.FailureLevel = failureLevel;
        }

        await Client.WaitPost(() =>
        {
            Assert.That(disk.IsDir(blocked), Is.True, "Precondition: the draft could not be written.");
            disk.Delete(blocked);
            window.Close();
        });

        window = await OpenForm();
        await Client.WaitPost(() =>
        {
            Assert.That(window.Read().Title, Is.EqualTo(changed), "What was typed while the disk refused is gone.");
            window.FindControl<LineEdit>("TitleEdit").Text = string.Empty;
            window.FindControl<TextEdit>("DescriptionEdit").TextRope = Rope.Leaf.Empty;
            window.Close();
        });
        Assert.That(disk.DirectoryEntries(folder), Is.Empty);
    }

    private async Task<FeedbackWindow> OpenForm()
    {
        await Client.WaitPost(() => UiMan.GetUIController<FeedbackUIController>().ToggleWindow());
        FeedbackWindow? window = null;
        for (var i = 0; i < 100 && window == null; i++)
        {
            await Pair.RunTicksSync(2);
            await Client.WaitPost(() => window = UiMan.WindowRoot.Children.OfType<FeedbackWindow>().FirstOrDefault());
        }

        Assert.That(window, Is.Not.Null, "The form did not open.");
        return window!;
    }

    private void Fill(FeedbackWindow window)
    {
        window.FindControl<LineEdit>("TitleEdit").Text = _title;
        window.FindControl<TextEdit>("DescriptionEdit").TextRope = new Rope.Leaf(Description);
    }

    private async Task<Vector2> Position()
    {
        var position = Vector2.Zero;
        await Server.WaitPost(() => position = Transform.GetWorldPosition(SPlayer));
        return position;
    }

    /// <summary>Puts the player some tiles further, and returns where that is.</summary>
    private async Task<Vector2> Walk(float distance)
    {
        await Server.WaitPost(() => Transform.SetWorldPosition(SPlayer, Transform.GetWorldPosition(SPlayer) + new Vector2(distance, 0)));
        await RunTicks(2);
        return await Position();
    }

    private async Task Send(FeedbackSubmitEvent report)
    {
        await Client.WaitPost(() => CEntMan.System<FeedbackSystem>().Submit(report));
    }

    /// <summary>The number of the report the server says it has stored.</summary>
    private async Task<int> Stored()
    {
        await WaitFor(() => _answers.Count > 0, "The server did not answer the report.");
        var answer = _answers.Single();
        _answers.Clear();
        Assert.That(answer.Error, Is.Null);
        return answer.ReportId;
    }

    private async Task<JsonDocument> Context(int id)
    {
        var report = await Server.ResolveDependency<IServerDbManager>().GetFeedbackReportAsync(id);
        return JsonDocument.Parse(report!.Context);
    }

    private async Task WaitFor(Func<bool> done, string message)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            await Pair.RunTicksSync(5);
            await Task.Delay(10);
        }

        Assert.That(done(), Is.True, message);
    }

    private static float ReportedPosition(JsonElement root)
    {
        return root.GetProperty("character").GetProperty("position").GetProperty("world")[0].GetSingle();
    }

    private static IEnumerable<JsonElement> Lines(JsonElement log, string text)
    {
        return log.EnumerateArray().Where(line => line.GetProperty("message").GetString()!.Contains(text));
    }

    private static DateTime Time(JsonElement parent, string name)
    {
        return parent.GetProperty(name).GetDateTime();
    }
}

/// <summary>What the server took down when the form was opened, and the admin log, reach past the end of the round.</summary>
[TestFixture]
public sealed class FeedbackMomentRoundTest
{
    [Test]
    public async Task ARoundRestartKeepsTheMomentAndTheAdminLogOfTheRoundBefore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            AdminLogsEnabled = true,
            Dirty = true,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var db = server.ResolveDependency<IServerDbManager>();
        var system = pair.Client.System<FeedbackSystem>();
        var answers = new List<FeedbackResultEvent>();
        var id = Guid.NewGuid();

        system.Answered += answers.Add;
        await pair.Client.WaitPost(() => system.Open(id));
        await pair.RunTicksSync(10);

        var round = 0;
        await server.WaitPost(() =>
        {
            round = ticker.RoundId;
            ICommonSession session = server.PlayerMan.Sessions.Single();
            server.ResolveDependency<IAdminLogManager>().Add(LogType.Unknown, $"{session:player} was at the helm before the restart");
            ticker.RestartRound();
        });
        await pair.RunTicksSync(30);
        Assert.That(ticker.RoundId, Is.Not.EqualTo(round), "Precondition: the round is another one.");

        await pair.Client.WaitPost(() => system.Submit(new FeedbackSubmitEvent
        {
            Title = "The round ended on me",
            Description = "The helm let go of me and then the round was over.",
            Moment = id,
        }));

        var watch = Stopwatch.StartNew();
        while (answers.Count == 0 && watch.Elapsed < TimeSpan.FromSeconds(30))
        {
            await pair.RunTicksSync(5);
            await Task.Delay(10);
        }

        system.Answered -= answers.Add;
        Assert.That(answers, Has.Count.EqualTo(1), "The server did not answer the report.");
        Assert.That(answers[0].Error, Is.Null);

        var report = await db.GetFeedbackReportAsync(answers[0].ReportId);
        using var context = JsonDocument.Parse(report!.Context);
        var root = context.RootElement;
        var moment = root.GetProperty("moment");
        var admin = root.GetProperty("admin_log").EnumerateArray().Select(line => line.GetProperty("message").GetString()).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(moment.GetProperty("captured").GetString(), Is.EqualTo("open"));
            Assert.That(moment.GetProperty("round_id").GetInt32(), Is.EqualTo(round));
            Assert.That(moment.GetProperty("round_id_submitted").GetInt32(), Is.EqualTo(ticker.RoundId));
            Assert.That(root.GetProperty("server").GetProperty("round_id").GetInt32(), Is.EqualTo(round));
            Assert.That(admin, Has.Some.Contains("was at the helm before the restart"), "The admin log stops at the restart.");
        });

        await pair.CleanReturnAsync();
    }
}
