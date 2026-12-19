using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Lattice;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

#if DEBUG
namespace Content.Client._WG.Contracts;

/// <summary>Debug only. Opens the board on sample data and steps through its states; args: shots, quit, small, pda, admin.</summary>
public sealed partial class WGContractMapPreviewCommand : LocalizedCommands
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IGameController _controller = default!;
    [Dependency] private Robust.Client.UserInterface.IUserInterfaceManager _ui = default!;

    public override string Command => "wg_contract_map_preview";

    private const float StepSeconds = 1.4f;

    /// <summary>A state to show: its name, the viewer, the zoom in km, the contract picked, the tab and list view, one taken, and an anchor lost.</summary>
    private sealed record Shot(string Name, bool Veteran, float Reach, int? Pick, WGContractBoardWindow.Tab Tab = WGContractBoardWindow.Tab.Offers,
        bool List = false, bool Taken = false, int? Lost = null);

    private static readonly Shot[] Shots =
    {
        new("new_close", false, 3f, null),
        new("new_z0", false, 12f, null),
        new("new_z1", false, 24f, null),
        new("new_z2", false, 60f, null),
        new("new_z3", false, 140f, null),
        new("vet_pirate", true, 24f, 12),
        new("vet_courier", true, 24f, 3),
        new("new_restock", false, 12f, 1),
        new("vet_relays", true, 60f, 18),
        new("vet_landfall", true, 24f, 10),
        new("new_relic", false, 12f, 9),
        new("vet_taken", true, 24f, 12, Taken: true),
        new("vet_coda", true, 140f, 21),
        new("vet_list", true, 24f, 16, List: true),
        new("vet_stories", true, 24f, null, WGContractBoardWindow.Tab.Stories),
        new("vet_lost", true, 140f, null, Lost: 0),
        new("vet_lost_near", true, 60f, null, Lost: 0),
        new("vet_staged", true, 24f, 14),
        new("vet_rival", true, 24f, 5),
        new("vet_search", true, 60f, 20),
        new("vet_standing", true, 24f, null, WGContractBoardWindow.Tab.Standing),
        new("vet_favours", true, 24f, null, WGContractBoardWindow.Tab.Favours),
        new("vet_summary", true, 24f, null),
        new("vet_short", true, 24f, 15),
        new("vet_history", true, 24f, null, WGContractBoardWindow.Tab.History, List: true),
    };

    /// <summary>The PDA app's states: the tab, the chart or list, the contract open, and one taken.</summary>
    private static readonly Shot[] PdaShots =
    {
        new("pda_offers", false, 24f, null, List: true),
        new("pda_chart", false, 24f, null),
        new("pda_offer", true, 24f, 12, List: true),
        new("pda_locked", false, 24f, 9, List: true),
        new("pda_taken", true, 24f, null, WGContractBoardWindow.Tab.Accepted, List: true, Taken: true),
        new("pda_taken_page", true, 24f, 12, WGContractBoardWindow.Tab.Accepted, List: true, Taken: true),
        new("pda_stories", true, 24f, null, WGContractBoardWindow.Tab.Stories),
        new("pda_standing", true, 24f, null, WGContractBoardWindow.Tab.Standing),
        new("pda_favours", true, 24f, null, WGContractBoardWindow.Tab.Favours),
        new("pda_history", true, 24f, null, WGContractBoardWindow.Tab.History, List: true),
    };

    /// <summary>The room a PDA gives a program, inside its navigation bar and footer.</summary>
    private static readonly Vector2 PdaProgramSize = new(892f, 565f);

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var shots = args.Contains("shots");
        var quit = args.Contains("quit");
        _small = args.Contains("small");
        // A moment first, so a preview asked for at launch opens once the screen has its size.
        if (args.Contains("admin"))
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1.5), () => OpenAdmin(shots, quit));
        else if (args.Contains("pda"))
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1.5), () => OpenPda(shots, quit));
        else
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1.5), () => Open(shots, quit));
    }

    /// <summary>Closes the roadmap the lobby opens once a launch, which would cover the frames.</summary>
    private void HideRoadmap()
    {
        var roadmap = _ui.GetUIController<Content.Client._WG.Roadmap.RoadmapUIController>();
        if (roadmap.IsOpen)
            roadmap.ToggleRoadmap();
    }

    /// <summary>The PDA app on its own, at the size a PDA gives it, through each of its states.</summary>
    private void OpenPda(bool shots, bool quit)
    {
        var window = new Robust.Client.UserInterface.CustomControls.DefaultWindow { Title = Loc.GetString("wg-contract-pda-title"), Resizable = false };
        // The shots show every offer, whatever the session's filters were.
        WGContractFilters.Reset();
        var fragment = new ContractsUiFragment();
        window.Contents.AddChild(new Robust.Client.UserInterface.Control { SetSize = PdaProgramSize, Children = { fragment } });
        window.OpenCentered();
        for (var i = 0; i < PdaShots.Length; i++)
        {
            var shot = PdaShots[i];
            var at = 0.5f + i * StepSeconds;
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at), () =>
            {
                fragment.UpdateState(SampleState(shot.Veteran, shot.Taken, shot.Lost));
                fragment.ShowTab(shot.Tab);
                fragment.SetView(!shot.List);
                fragment.Map.Look(Vector2.Zero, shot.Reach * 1000f);
                if (shot.Pick is { } pick)
                    fragment.Open(pick);
            });

            if (shots)
            {
                Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at + 1f), () =>
                {
                    HideRoadmap();
                    var rect = window.GlobalPixelRect;
                    _clyde.Screenshot(ScreenshotType.Final,
                        image => Write($"contractmap_{shot.Name}_{rect.Left}_{rect.Top}_{rect.Right}_{rect.Bottom}", image));
                });
            }
        }

        Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1f + PdaShots.Length * StepSeconds), () =>
        {
            window.Close();
            if (quit)
                _controller.Shutdown("wg_contract_map_preview");
        });
    }

    /// <summary>The admin contracts window on each of its tabs, filled from the server it is connected to.</summary>
    private void OpenAdmin(bool shots, bool quit)
    {
        var window = new Admin.WGContractAdminWindow();
        window.OpenCentered();
        for (var tab = 0; tab < 3; tab++)
        {
            var shown = tab;
            var at = 1f + tab * StepSeconds;
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at), () => window.ShowTab(shown));
            if (shots)
            {
                Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at + 1f), () =>
                {
                    HideRoadmap();
                    var rect = window.GlobalPixelRect;
                    _clyde.Screenshot(ScreenshotType.Final,
                        image => Write($"contractmap_admin{shown}_{rect.Left}_{rect.Top}_{rect.Right}_{rect.Bottom}", image));
                });
            }
        }

        Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(2f + 3 * StepSeconds), () =>
        {
            window.Close();
            if (quit)
                _controller.Shutdown("wg_contract_map_preview");
        });
    }

    /// <summary>Whether the board opens at its smallest size, to check nothing wraps badly or runs off it.</summary>
    private bool _small;

    private void Open(bool shots, bool quit)
    {
        WGContractFilters.Reset();
        var window = new WGContractBoardWindow();
        if (_small)
            window.SetSize = window.MinSize;

        window.OpenCentered();
        for (var i = 0; i < Shots.Length; i++)
        {
            var shot = Shots[i];
            var at = 0.5f + i * StepSeconds;
            Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at), () =>
            {
                window.UpdateState(SampleState(shot.Veteran, shot.Taken, shot.Lost));
                window.ShowTab(shot.Tab);
                window.SetView(!shot.List);
                window.Map.Look(Vector2.Zero, shot.Reach * 1000f);
                window.Select(shot.Pick);
            });

            if (shots)
            {
                Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(at + 1f), () =>
                {
                    HideRoadmap();
                    var rect = window.GlobalPixelRect;
                    _clyde.Screenshot(ScreenshotType.Final,
                        image => Write($"contractmap_{shot.Name}_{rect.Left}_{rect.Top}_{rect.Right}_{rect.Bottom}", image));
                });
            }
        }

        Robust.Shared.Timing.Timer.Spawn(TimeSpan.FromSeconds(1f + Shots.Length * StepSeconds), () =>
        {
            window.Close();
            if (quit)
                _controller.Shutdown("wg_contract_map_preview");
        });
    }

    private void Write(string name, Image<Rgb24> image)
    {
        var dir = new ResPath("/WGPreview");
        if (!_resources.UserData.IsDir(dir))
            _resources.UserData.CreateDir(dir);

        using var file = _resources.UserData.Open(dir / $"{name}.png", FileMode.Create, FileAccess.Write, FileShare.None);
        image.SaveAsPng(file);
    }

    /// <summary>A point in km east and south of Kyphrus.</summary>
    private static Vector2 Km(float x, float y) => new(x * 1000f, -y * 1000f);

    /// <summary>A sample sector for a new player or a veteran.</summary>
    private static WGContractBoardState SampleState(bool veteran, bool taken, int? lost = null)
    {
        var map = new WGContractMapContext();
        var bands = new[] { ("Unison", 0f), ("Detune", 20000f), ("Dissonance", 34000f), ("Feedback", 50000f), ("the Coda", 66000f) };
        var cleared = veteran ? 3 : 0;
        for (var i = 0; i < bands.Length; i++)
        {
            map.Bands.Add(new WGContractMapBand(bands[i].Item1, bands[i].Item2) { Cleared = i <= cleared, Garbled = i == bands.Length - 1 });
        }

        map.Worlds.Add(World("Fervidus", 6.2f, 0.35f, 1.25f));
        map.Worlds.Add(World("Merak", 9.4f, 1.15f, 1.1f));
        map.Worlds.Add(World("Verda", 11.5f, 2.4f, 1f));
        map.Worlds.Add(World("Aerumna", 14f, 3.55f, 1.4f));
        map.Worlds.Add(World("Thrascias", 14.5f, 4.6f, 1.25f));
        map.Worlds.Add(World("Carcinoma", 14.5f, 0f, 0f, true));
        // The default profile's field: six anchors 3 km out from 30 degrees, reach 4 km, thresholds from the whole ring.
        var corners = WGLatticeMath.Corners(Vector2.Zero, 6, 3000f, 30f);
        var ideal = corners.Select(c => (c, 1f)).ToList();
        map.Reach = 4000f;
        map.Thresholds.AddRange(WGLatticeMath.Thresholds(bands.Select(b => b.Item2).ToList(), ideal, map.Reach, Vector2.Zero));
        for (var a = 0; a < corners.Count; a++)
        {
            map.AnchorPoints.Add(corners[a]);
            map.AnchorAlive.Add(a != lost);
            if (a == lost)
                continue;

            map.FieldAnchors.Add(corners[a]);
            map.FieldStrengths.Add(1f);
        }

        map.Anchors = 6;
        map.AnchorsStanding = lost == null ? 6 : 5;

        var stations = new (string Name, float X, float Y, bool Board)[]
        {
            ("Caelestinus Central", 0f, 0f, true), ("Halcyon", 2.86f, -1.65f, false), ("Stellar Blessing", -2.3f, -4.0f, false),
            ("Hokkaido", -4.5f, 4f, false), ("Sevastopol", 1.5f, -6.3f, false), ("Anomalous Lab", -7.8f, -4.5f, false),
            ("Anvilhold Drydock", 7.6f, 4.8f, false), ("Camelot", 6.5f, 9.5f, false), ("Lantern Post", 13f, -9.3f, false), ("Helios", -19f, 14.6f, false),
        };
        foreach (var (name, x, y, board) in stations)
        {
            map.Stations.Add(new WGContractMapStation(name, Color.White, Km(x, y), board));
        }

        Vector2 S(string name) => map.Stations.First(s => s.Name.StartsWith(name)).Position;

        var port = Color.FromHex("#3fb07f");
        var marshals = Color.FromHex("#5a9be6");
        var mmc = Color.FromHex("#d9d9d9");
        var blessing = Color.FromHex("#5fb0e0");
        var halcyon = Color.FromHex("#6b8cf0");
        var camelot = Color.FromHex("#e0664c");
        var lab = Color.FromHex("#a98aff");
        var asf = Color.FromHex("#a378ff");
        var cdo = Color.FromHex("#86b866");
        var vg = Color.FromHex("#d83030");
        var sector = Color.FromHex("#e8823e");
        var crew = veteran ? 3 : 1;

        var state = new WGContractBoardState
        {
            Map = map, CanHold = true, CrewSize = crew, MaxActive = veteran ? 2 : 1, NextSlotAt = 2, Location = "Caelestinus Central · Plaza",
            // The longest the header carries: the full rank name, and pay owed besides the crew and band.
            Character = "Ilse Marrow", Rank = veteran ? "Experienced Contractor" : "Applicant", Owed = veteran ? 12400 : 0,
        };

        var offers = new List<WGContractView>
        {
            Offer(1, "Restock the plaza vendors", "Caelestinus Port Authority", port, WGContractCategory.Errand, 1, 6000, crew, 20,
                "On foot at Caelestinus Central. The crates wait at the plaza pad.", new[] { "Nothing. No ship needed." }, route: new[] { S("Caelestinus") },
                bonuses: new[] { "Done inside 10 minutes: +20%" }, band: "Unison"),
            Offer(2, "Move crates between the dock arms", "Caelestinus Port Authority", port, WGContractCategory.Errand, 1, 5500, crew, 20,
                "On foot at Caelestinus Central, from dock arm 2 to dock arm 5.", new[] { "Nothing. No ship needed." }, route: new[] { S("Caelestinus") }, band: "Unison"),
            Offer(3, "Medical parcels to Sevastopol", "Caelestinus Port Authority", port, WGContractCategory.Delivery, 1, 18000, crew, 40,
                "Caelestinus Central to Sevastopol.", new[] { "Any shuttle" }, route: new[] { S("Caelestinus"), S("Sevastopol") },
                bonuses: new[] { "Parcels arrive undamaged: +10%" }, twist: true, band: "Unison"),
            Offer(4, "Mail round: Hokkaido, Camelot, Anvilhold", "Caelestinus Port Authority", port, WGContractCategory.Delivery, 1, 21500, crew, 50,
                "Three stops, one parcel each, in any order.", new[] { "Any shuttle" },
                route: new[] { S("Caelestinus"), S("Hokkaido"), S("Camelot"), S("Anvilhold") }, band: "Unison"),
            Offer(5, "Rations for the Stellar Blessing", "Stellar Blessing Colony Board", blessing, WGContractCategory.Supply, 1, 24000, crew, 45,
                "Buy at Central and deliver to the Stellar Blessing.", new[] { "A shuttle with a hold" }, route: new[] { S("Caelestinus"), S("Stellar") },
                bonuses: new[] { "Fresh food only: +15%" }, band: "Unison"),
            Offer(6, "Sweep the lanes past Lantern Post", "Caelestinus Marshals", marshals, WGContractCategory.Bounty, 1, 16000, crew, 30,
                "Three points inside the marked area. The next one shows as you go.", new[] { "Any shuttle" }, area: (Km(8, -15), 2500f), band: "Unison"),
            Offer(7, "Frost lichen from Thrascias", "ASF Field Research Office", asf, WGContractCategory.Planetary, 1, 22000, crew, 45,
                "It grows wild on Thrascias. Pick it, pack the manifest parcel and bring it home.", new[] { "A ship that can land", "Warm clothes" },
                world: "Thrascias", map: map, hazard: 1.25f, bonuses: new[] { "Every sample intact: +10%" }),
            Offer(8, "Collapse the dens at a Merak site", "Colonial Development Office", cdo, WGContractCategory.Planetary, 2, 70000, crew, 60,
                "A site on Merak, north-east of the landing zone.", new[] { "A ship that can land" }, world: "Merak", map: map, hazard: 1.1f,
                bonuses: new[] { "Every den down inside 20 minutes: +15%" }),
            Offer(9, "Relic core in the Fervidus caverns", "Anomalous Lab Directorate", lab, WGContractCategory.Planetary, 3, 96000, crew, 70,
                "A chamber off the cavern gate on Fervidus.", new[] { "A ship that can land" }, world: "Fervidus", map: map, hazard: 1.25f, minCrew: 2,
                locked: veteran ? null : "Needs the rank of Junior Contractor with this contractor."),
            Offer(10, "Landfall II: stake the claim", "Colonial Development Office", cdo, WGContractCategory.Planetary, 2, 60000, crew, 30,
                "The colony site on Verda. Set the two beacon kits down on it.", new[] { "A ship that can land" }, world: "Verda", map: map, story: ("Landfall", 2, 7)),
            Offer(11, "The chromite leviathan of Aerumna", "Viper Group", vg, WGContractCategory.Bounty, 4, 150000, crew, 90,
                "It roams the open ground of Aerumna. Where it is now, nobody can say.", new[] { "A ship that can land" }, world: "Aerumna", map: map,
                hazard: 1.4f, minCrew: 3, bonuses: new[] { "Photograph it first: +10%" }, locked: veteran ? null : "Needs a crew of 3."),
            Offer(12, "Pirate cutter off the Halcyon lanes", "TSFMC Logistics Command", halcyon, WGContractCategory.Bounty, 2, 52000, crew, 45,
                "The cutter will be somewhere inside the marked area.", new[] { "An armed ship" }, area: (Km(24, 6), 3000f), band: "Detune",
                bonuses: new[] { "Captain taken alive: +40%", "No crew deaths: +10%" }, twist: true,
                locked: veteran ? null : "Needs Detune clearance. Finish First steps to earn it."),
            Offer(13, "Black box from a freighter wreck", "Camelot Harbourmaster", camelot, WGContractCategory.Salvage, 2, 41000, crew, 45,
                "The wreck lies somewhere inside the marked area.", new[] { "A ship with a hold" }, area: (Km(-14, 20), 3000f), band: "Detune",
                bonuses: new[] { "Bring the manifest too: +12,000" }, twist: true, locked: veteran ? null : "Needs Detune clearance. Finish First steps to earn it."),
            Offer(14, "Anomaly survey on twin derelicts", "Anomalous Lab Directorate", lab, WGContractCategory.Science, 2, 47000, crew, 50,
                "Two derelicts 160 m apart, inside the marked area.", new[] { "An anomaly scanner" }, area: (Km(-6, -26), 3500f), band: "Detune",
                locked: veteran ? null : "Needs Detune clearance. Finish First steps to earn it."),
            Offer(15, "Tow a dead mining hulk to Hokkaido", "Mieyo Manufacturing Concern", mmc, WGContractCategory.Salvage, 2, 38000, crew, 55,
                "The hulk drifts inside the marked area. Bring it within 150 m of Hokkaido.", new[] { "A tow kit: a rope coil and a tether installer" },
                area: (Km(-25, -8), 3000f), band: "Detune", locked: veteran ? null : "Needs Detune clearance. Finish First steps to earn it."),
            Offer(16, "See the ore barge safely to Hokkaido", "Mieyo Manufacturing Concern", mmc, WGContractCategory.Escort, 2, 36000, crew, 40,
                "The barge waits at the start of the line, then flies to Hokkaido.", new[] { "An armed ship" }, route: new[] { Km(-21, 2), S("Hokkaido") },
                twist: true, band: "Detune", locked: veteran ? null : "Needs Detune clearance. Finish First steps to earn it."),
            Offer(17, "Hold the Camelot approach", "Caelestinus Marshals", marshals, WGContractCategory.Bounty, 3, 64000, crew, 45,
                "Hold position inside the marked area until you are relieved.", new[] { "An armed ship" }, area: (Km(10, 38), 2500f), band: "Dissonance",
                bonuses: new[] { "No raider reaches the lane: +20%" }, locked: veteran ? null : "Needs Dissonance clearance."),
            Offer(18, "Relay line into Dissonance", "Sector goal · every board", sector, WGContractCategory.Supply, 1, 900, crew, 0,
                "Deliver power cells and relay anchor kits at any board. Every crate counts toward the line.", new[] { "Anything that can carry a crate" },
                at: Km(-4, -42), band: "Dissonance", goal: 62,
                bonuses: new[] { "Top tenth of contributors: 120,000", "Goal met: the north stays anchored this round" }),
            Offer(19, "Finding what is lost IV: the last broadcast", "ASF Field Research Office", asf, WGContractCategory.Science, 4, 165000, crew, 60,
                "Bolt relays down until the colony's last signal comes through. FTL fails out here.", new[] { "Relay anchor kits" }, at: Km(44, -30),
                band: "Feedback", minCrew: 3, story: ("Finding what is lost", 4, 5), locked: veteran ? null : "Finish chapters 1 to 3 of Finding what is lost first."),
            Offer(20, "Reaver stronghold in cell P-09", "Caelestinus Marshals", marshals, WGContractCategory.Bounty, 4, 180000, crew, 75,
                "The stronghold holds a cell centre inside the marked area.", new[] { "Armed ships" }, area: (Km(-44, -34), 4000f), band: "Feedback",
                minCrew: 4, twist: true, bonuses: new[] { "Its commander taken alive: +25%" }, locked: "Needs a crew of 4."),
            Offer(21, "Fallowstone: what the survey left", "ASF Field Research Office", asf, WGContractCategory.Science, 5, 320000, crew, 120,
                "Somewhere past the Feedback edge. The Coda garbles the rest.", new[] { "Coda clearance", "A Drift stabiliser for every crew member" },
                area: (Km(-60, -46), 6000f), band: "the Coda", minCrew: 3, story: ("Finding what is lost", 5, 5),
                locked: "Finish chapters 1 to 4 of Finding what is lost first."),
        };

        // Depth, as a real round's board would send it: stages, a rival buyer, a search, and a taken job gone wrong.
        var survey = offers.First(o => o.Id == 14);
        survey.Stages.Add(new WGContractStageView("Scan the first derelict's anomalies", 50));
        survey.Stages.Add(new WGContractStageView("Bring back a sample from the second", 50));
        offers.First(o => o.Id == 5).Rival =
            "Anomalous Lab Directorate at the Anomalous Lab would pay 30% more for it. Take it there instead and the client loses 200 standing with you.";
        if (veteran)
        {
            // A regular of the Port Authority with favours owed; one offer held for them, one of their own taken.
            var courier = offers.First(o => o.Id == 3);
            courier.Perk = "+12% pay · Regular's rate +8% · Deposit waived";
            courier.Favours = 2;
            var rations = offers.First(o => o.Id == 5);
            rations.Favours = 1;
            rations.HeldUntil = TimeSpan.FromMinutes(8);
            var cutter = offers.First(o => o.Id == 12);
            cutter.Perk = "+8% pay";
            cutter.Favours = 1;
        }

        offers.First(o => o.Id == 20).Clues = "No waypoint at first. Sightings narrow the search as the clock runs.";
        foreach (var offer in offers)
        {
            if (taken && offer.Id == 12)
            {
                offer.Bonuses[1] = offer.Bonuses[1] with { State = WGContractBonusState.Lost };
                offer.TwistNote = "It happened. It pays 25% more.";
                offer.Status = WGContractStatus.Active;
                offer.Mine = true;
                offer.Locked = null;
                offer.Coordinates = Km(25.3f, 5.1f);
                offer.Deadline = TimeSpan.FromMinutes(44);
                state.Active.Add(offer);
                continue;
            }

            state.Offers.Add(offer);
        }

        var steps = new[] { "Deliver across the plaza on foot", "Buy a part from a vendor", "Get a shuttle, bought or loaned", "Fly a first courier run",
            "Do a first salvage", "Make a first landing" };
        if (!veteran)
        {
            state.Stories.Add(new WGContractStoryView("First steps", "Caelestinus Port Authority", port, "A newcomer's first jobs.",
                "Finishing them gives you a starter ship voucher and Detune clearance.", steps.Select(t => new WGContractChapterView(t, null)).ToList(), 2)
            {
                Newcomer = true,
            });
        }

        if (veteran)
        {
            state.Stories.Insert(0, new WGContractStoryView("The Long Dark", "Caelestinus Marshals", marshals,
                "A convoy gone quiet past Detune. Every board in the sector is calling for hands.",
                "The convoy found, and every contractor who helped paid a share.",
                new[] { "Find the convoy's last beacon", "Hold the wreck field", "Bring the survivors home" }.Select(t => new WGContractChapterView(t, null)).ToList(), 1)
            {
                Sector = true,
                Progress = "This chapter: 3 of 5 done across the sector.",
                Art = Art("fervidus", 0.84f, 0.3f, 140f, brightness: 0.7f),
            });
        }

        state.Stories.Add(Story("Landfall", "Colonial Development Office", cdo, "Raise a colony on Verda that the whole server builds over many rounds.",
            "A colony that stays, with its own field board, clinic and market.",
            new[] { "Survey the road in, solo", "Stake the claim", "Escort the settler ship", "Clear the dens", "Power and fabrication", "The first siege",
                "Commission it, as a sector goal" }, 1, Art("verda", 0.82f, 0.4f, 150f, brightness: 0.7f)));
        state.Stories.Add(Story("Finding what is lost", "ASF Field Research Office", asf, "The ASF's road to the Coda, one band further out each chapter.",
            "Coda clearance and the bluespace Drift stabiliser.",
            new[] { "A black box in Unison", "A signal in Detune", "A lost survey ship in Dissonance", "The last broadcast, in Feedback", "Fallowstone, in the Coda" },
            veteran ? 3 : 0, Art("kyphrus", 0.6f, 0.5f, 340f, true)));
        state.Stories.Add(Story("Ashfall", "Caelestinus Marshals", marshals, "Trace the Reaver raids on the colonies back to their citadel.",
            "The citadel falls, and the Reaver campaign with it.",
            new[] { "Raids on the colonies", "The supply line", "Undercover on the smugglers' run", "Find the stronghold", "Storm the citadel, as a crew" },
            veteran ? 2 : 0, Art("fervidus", 0.84f, 0.3f, 140f, brightness: 0.7f)));

        var portCard = new WGContractStandingView("Caelestinus Port Authority", "Runs Central's plaza, its docks and the parcels between stations.",
            port, veteran ? "Experienced Contractor" : "Applicant", veteran ? 2340 : 150, veteran ? 1750 : 0, veteran ? 3500 : 250, true)
        {
            Id = "WGContractorCaelPort", MaxFavours = 3,
        };
        portCard.Perks.AddRange(veteran
            ? new[] { "Tiers 1 to 5", "+12% pay", "No deposits", "8% off at Caelestinus Central", "8% off deposit boxes" }
            : new[] { "Tiers 1 to 2" });
        portCard.Next = veteran
            ? "Next, Senior Contractor: +16% pay, first look at new work, 12% off at Caelestinus Central, 12% off deposit boxes."
            : "Next, Junior Contractor: tiers 1 to 3, +3% pay, 2% off at Caelestinus Central, 2% off deposit boxes.";
        if (veteran)
        {
            portCard.Streak = "3 in a row · +30% standing · regular's rate";
            portCard.Favours = 2;
            portCard.Words.AddRange(new[] { "WGContractorCaelMarshals", "WGContractorAsfResearch" });
            portCard.Ledger.Add(new WGContractStandingChange(385, "A parcel run to Camelot: finished"));
            portCard.Ledger.Add(new WGContractStandingChange(-100, "Medical crates to Hokkaido: abandoned"));
            portCard.Ledger.Add(new WGContractStandingChange(25, "Dock sweep at Central: finished, beneath your rank"));
            portCard.Ledger.Add(new WGContractStandingChange(220, "Steel for the colony: finished"));
        }

        state.Standing.Add(portCard);
        var marshalCard = new WGContractStandingView("Caelestinus Marshals", "Keeps the lanes clear of raiders and claim jumpers.", marshals,
            veteran ? "Contractor" : "Applicant", veteran ? 980 : 0, veteran ? 750 : 0, veteran ? 1750 : 250, true)
        {
            Id = "WGContractorCaelMarshals", MaxFavours = 3,
        };
        marshalCard.Perks.AddRange(veteran ? new[] { "Tiers 1 to 4", "+8% pay", "No deposits" } : new[] { "Tiers 1 to 2" });
        marshalCard.Next = veteran ? "Next, Experienced Contractor: tiers 1 to 5, +12% pay." : "Next, Junior Contractor: tiers 1 to 3, +4% pay.";
        if (veteran)
            marshalCard.Ledger.Add(new WGContractStandingChange(-200, "Fired on a target Daniel Vance held"));
        state.Standing.Add(marshalCard);
        var asfCard = new WGContractStandingView("ASF Field Research Office", "Charts the bands from Lantern Post, one edge further out at a time.",
            asf, veteran ? "Partner" : "Applicant", veteran ? 6420 : 0, veteran ? 6000 : 0, veteran ? null : 250, true)
        {
            Id = "WGContractorAsfResearch", MaxFavours = 3, Favours = veteran ? 3 : 0,
        };
        asfCard.Perks.AddRange(veteran ? new[] { "Tiers 1 to 5", "+20% pay", "No deposits", "First look at new work" } : new[] { "Tiers 1 to 2" });
        asfCard.Next = veteran ? null : "Next, Junior Contractor: tiers 1 to 3, +3% pay.";
        state.Standing.Add(asfCard);
        if (veteran)
        {
            // The Favours tab: what the Port Authority, the Marshals and the ASF will do, some out of reach.
            state.ShortHanded = "Mieyo Manufacturing Concern is short of hands this shift. Finish a job for it and Hokkaido takes 15% off for you until the shift ends.";
            state.CallIns.Add(new WGContractCallInView("a", "WGContractorCaelPort", "A chit for the shops",
                "Good for a fifth off one purchase at its station's vending machines or traders' counters, up to 5,000 thalers. Anyone may use it, so it can be given or sold.",
                0, 150, null, 1, 2) { Rank = "Junior Contractor" });
            state.SaleDay = "It is sale day at the Anomalous Lab: 20% off every vending machine aboard until the shift ends.";
            state.CallIns.Add(new WGContractCallInView("k", "WGContractorCaelPort", "A recall beacon",
                "Set it off in hand and hold on; fifteen seconds later you are standing at their station. One use.", 0, 0, null, 0, 1)
            {
                Rank = "Contractor", Thalers = 4700,
            });
            state.CallIns.Add(new WGContractCallInView("b", "WGContractorCaelPort", "Tow gear",
                "Thirty metres of tow cable to keep, and a tether installer lent for 45 minutes.", 0, 75, null, 0, 1));
            state.CallIns.Add(new WGContractCallInView("c", "WGContractorCaelPort", "An advance on your pay",
                "Twenty thousand thalers into your account now, against standing you have banked.", 0, 300, "Already asked for this shift.", 1, 1)
            {
                Rank = "Contractor",
            });
            state.CallIns.Add(new WGContractCallInView("d", "WGContractorCaelMarshals", "Danger money",
                "A fifth more pay on a live contract of yours for them, once per contract.", 1, 0, "They need to owe you a favour first.", 0, 1)
            {
                Rank = "Contractor",
            });
            state.CallIns.Add(new WGContractCallInView("e", "WGContractorAsfResearch", "A Drift stabiliser on loan",
                "A Drift stabiliser flatpack, lent for an hour. Built or not, it goes back when the hour is up.", 2, 0, null, 0, 1)
            {
                Rank = "Senior Contractor",
            });
            offers.First(o => o.Id == 15).ShortHanded = true;
            offers.First(o => o.Id == 16).ShortHanded = true;

            var camelotCard = new WGContractStandingView("Freeport Camelot", "The Union's freeport, posting the station's own needs.", camelot,
                "Distrusted", -120, -500, 0, true)
            {
                Id = "WGContractorCamelot", MaxFavours = 3, Warning = "Pays 10% more at Freeport Camelot",
            };
            camelotCard.Perks.Add("Tier 1");
            camelotCard.Next = "Next, Applicant: tiers 1 to 2.";
            camelotCard.Ledger.Add(new WGContractStandingChange(-200, "Steel for the Halcyon: worked against them"));
            state.Standing.Add(camelotCard);
        }

        var vgCard = new WGContractStandingView("Viper Group", "Takes the bounties nobody else will.", vg, "Distrusted", -300, -500, 0, false)
        {
            Id = "WGContractorViperGroup", MaxFavours = 3,
        };
        vgCard.Perks.Add("Tier 1");
        vgCard.Next = "Next, Applicant: tiers 1 to 2.";
        vgCard.Ledger.Add(new WGContractStandingChange(100, "Mended since your last shift"));
        vgCard.Ledger.Add(new WGContractStandingChange(-100, "The Reaver at Hokkaido: failed"));
        state.Standing.Add(vgCard);
        if (veteran)
        {
            foreach (var (id, status) in new[] { (3, WGContractStatus.Completed), (13, WGContractStatus.Failed), (6, WGContractStatus.Void) })
            {
                var done = offers.First(o => o.Id == id);
                state.History.Add(new WGContractView
                {
                    Id = 100 + id, Title = done.Title, Contractor = done.Contractor, ContractorColor = done.ContractorColor, Category = done.Category,
                    Tier = done.Tier, Reward = done.Reward, Status = status, Map = done.Map,
                });
            }
        }

        return state;
    }

    private static WGContractStoryView Story(string name, string contractor, Color color, string blurb, string end, string[] chapters, int done,
        WGContractStoryArt? art = null)
    {
        return new WGContractStoryView(name, contractor, color, blurb, end, chapters.Select(t => new WGContractChapterView(t, null)).ToList(), done)
        {
            Art = art,
        };
    }

    /// <summary>A banner picture from the chart's art.</summary>
    private static WGContractStoryArt Art(string name, float x, float y, float width, bool coda = false, float brightness = 1f)
    {
        return new WGContractStoryArt
        {
            Texture = new ResPath($"/Textures/_WG/Contracts/Map/{name}.png"), At = new Vector2(x, y), Width = width, Coda = coda,
            Brightness = brightness,
        };
    }

    private static WGContractMapWorld World(string name, float km, float angle, float hazard, bool quarantined = false)
    {
        return new WGContractMapWorld(name, new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * km * 1000f, 1f, hazard, quarantined);
    }

    private static WGContractView Offer(int id, string title, string contractor, Color color, WGContractCategory category, int tier, int pay, int crew,
        int minutes, string where, string[] needs, (Vector2 Centre, float Radius)? area = null, Vector2[]? route = null, string? world = null,
        WGContractMapContext? map = null, Vector2? at = null, string? band = null, float hazard = 1f, int minCrew = 1, string[]? bonuses = null,
        bool twist = false, string? locked = null, (string Name, int Chapter, int Count)? story = null, int? goal = null)
    {
        var size = Math.Max(crew, minCrew);
        var pool = (int) (pay * hazard * (1f + (crew > minCrew ? 0.5f * (crew - minCrew) : 0f)));
        var view = new WGContractView
        {
            Id = id, Title = title, Contractor = contractor, ContractorColor = color, Category = category, Tier = tier, Reward = pay,
            Duration = TimeSpan.FromMinutes(minutes), Location = where, Briefing = where, Employer = contractor, Locked = locked, MinCrew = minCrew,
            PayCrew = size, PayPool = pool, PayEach = pool / size, Hazard = hazard, Twist = twist, Goal = goal, Map = new WGContractMapView { Band = band },
        };
        view.Requires.AddRange(needs);
        if (bonuses != null)
            view.Bonuses.AddRange(bonuses.Select(b => new WGContractBonusView(b, WGContractBonusState.Open)));
        if (story is { } chapter)
        {
            view.Story = chapter.Name;
            view.Chapter = chapter.Chapter;
            view.Chapters = chapter.Count;
        }

        if (area is { } a)
        {
            view.Map.Centre = a.Centre;
            view.Map.Radius = a.Radius;
        }

        if (route != null)
            view.Map.Route.AddRange(route);

        if (at is { } point)
            view.Map.Centre = point;

        if (world != null && map?.Worlds.FirstOrDefault(w => w.Name == world) is { } found)
        {
            view.Map.Centre = found.Position;
            view.Map.World = world;
            // Sample data, in English: the cavern offer says so where it lies.
            view.Map.Cavern = where.Contains("cavern", StringComparison.OrdinalIgnoreCase);
            view.Map.Band = "Unison";
            view.Site = WGContractSite.Planet;
        }

        return view;
    }
}
#endif
