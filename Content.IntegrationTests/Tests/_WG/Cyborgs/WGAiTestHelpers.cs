#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Gameplay;
using Content.Client.Verbs;
using Content.IntegrationTests.Pair;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Shared set-up for the AI tests.</summary>
public static class WGAiTestHelpers
{
    /// <summary>Spawns an AI core, bolts it down and returns the AI in it.</summary>
    public static EntityUid SpawnAi(IEntityManager entMan, EntityCoordinates coords, string proto = "PlayerStationAiVessel")
    {
        var core = entMan.SpawnAttachedTo(proto, coords);
        var xform = entMan.GetComponent<TransformComponent>(core);
        if (!xform.Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity((core, xform));

        Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain),
            "The core spawned empty.");
        return brain;
    }

    /// <summary>The right-click entry on an entity with which an AI's player leaves the core, or null if this user gets none.</summary>
    public static Verb? LeaveVerb(IEntityManager entMan, EntityUid target, EntityUid user)
    {
        return entMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb))
            .FirstOrDefault(verb => verb.Text == Loc.GetString("wg-ai-core-leave-title"));
    }

    /// <summary>
    /// What the client's own menu lists for a right-click in the middle of its screen. A headless client draws no view, so it is
    /// given one round its eye.
    /// </summary>
    public static async Task<List<EntityUid>> RightClickMiddle(TestPair pair)
    {
        var client = pair.Client;
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await pair.RunTicksSync(5);

        var listed = new List<EntityUid>();
        await client.WaitPost(() =>
        {
            client.EntMan.System<SharedEyeSystem>().FrameUpdate(0.01f);
            var eyes = client.ResolveDependency<IEyeManager>();
            var real = eyes.MainViewport;
            eyes.MainViewport = new View(eyes, client.ResolveDependency<IClyde>().ScreenSize);
            if (client.EntMan.System<VerbSystem>().TryGetEntityMenuEntities(eyes.CurrentEye.Position, out var found))
                listed = found;
            eyes.MainViewport = real;
        });
        return listed;
    }

    /// <summary>A screen of 32 pixels to a tile with the client's eye in its middle.</summary>
    private sealed class View(IEyeManager eyes, Vector2 size) : IViewportControl
    {
        public IClydeWindow? Window => null;

        public MapCoordinates ScreenToMap(Vector2 coords)
        {
            var away = (coords - size / 2f) / EyeManager.PixelsPerMeter;
            return eyes.CurrentEye.Position.Offset(away with { Y = -away.Y });
        }

        public MapCoordinates PixelToMap(Vector2 point) => ScreenToMap(point);
        public Vector2 WorldToScreen(Vector2 map) => Vector2.Zero;
        public Matrix3x2 GetWorldToScreenMatrix() => Matrix3x2.Identity;
        public Matrix3x2 GetLocalToScreenMatrix() => Matrix3x2.Identity;
    }

    /// <summary>Nobody looks through something that is deleted.</summary>
    public static void AssertNoDeadTargets(IEntityManager entMan)
    {
        var eyes = entMan.AllEntityQueryEnumerator<EyeComponent>();
        while (eyes.MoveNext(out var uid, out var eye))
        {
            Assert.That(eye.Target == null || entMan.EntityExists(eye.Target), Is.True, $"{entMan.ToPrettyString(uid)} looks through the deleted {eye.Target}.");
        }
    }
}
