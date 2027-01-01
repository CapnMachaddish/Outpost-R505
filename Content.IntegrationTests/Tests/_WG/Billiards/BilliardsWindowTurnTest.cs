#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Billiards;
using Content.Client._WG.Billiards.UI;
using Content.Shared._WG.Billiards;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Billiards;

/// <summary>
/// The billiards window of a table seen upside down turns the balls half round, and reads the mouse to match, but
/// keeps the power meter and the pocketed-ball tube upright beside their labels.
/// </summary>
[TestFixture]
[TestOf(typeof(BilliardsTableControl))]
public sealed class BilliardsWindowTurnTest
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int PocketedBall = 3;

    private static readonly Vector2 Size = new(768f, 528f);
    private static readonly Vector2 Felt = new(BilliardsSimulation.Length, BilliardsSimulation.Width);
    private static readonly Vector2 Gutter = new(0.6f);

    [Test]
    public async Task OnlyTheBallsTurnOnATableSeenUpsideDown()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var map = await pair.CreateTestMap();
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var billiards = entMan.System<BilliardsTableSystem>();
            var eye = client.ResolveDependency<IEyeManager>().CurrentEye.Rotation;
            var table = entMan.SpawnAttachedTo("WGBilliardsTable", map.CGridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var balls = BilliardsSimulation.Rack();
            balls[BilliardsSimulation.CueBall] = new BilliardsBall(new Vector2(0.4f, 0.2f), false);
            balls[PocketedBall] = balls[PocketedBall] with { Pocketed = true };
            entMan.GetComponent<WGBilliardsTableComponent>(table).Balls = balls;

            var transform = entMan.System<SharedTransformSystem>();
            transform.SetWorldRotation(table, -eye);
            Assert.That(billiards.IsSeenUpsideDown(table), Is.False);
            var upright = Show(billiards, table);

            transform.SetWorldRotation(table, Angle.FromDegrees(180) - eye);
            Assert.That(billiards.IsSeenUpsideDown(table), Is.True);
            var turned = Show(billiards, table);

            Assert.Multiple(() =>
            {
                // The meter and the art are drawn by the shader and the texture, so they turn only if the control does.
                Assert.That(upright.ControlTurned, Is.False);
                Assert.That(turned.ControlTurned, Is.False, "The meter and the table art are drawn upside down.");

                AssertClose(turned.Balls[PocketedBall], upright.Balls[PocketedBall], "The tube moved.");
                Assert.That(turned.Balls[PocketedBall].X, Is.GreaterThan(Size.X * 0.8f), "The tube is not on the right.");

                for (var ball = 0; ball < BilliardsSimulation.BallCount; ball++)
                {
                    if (ball == PocketedBall)
                        continue;

                    AssertClose(turned.Balls[ball], Size - upright.Balls[ball], $"Ball {ball} is not turned half round.");
                    AssertClose(upright.Read[ball], balls[ball].Position, $"The mouse misses ball {ball} upright.");
                    AssertClose(turned.Read[ball], balls[ball].Position, $"The mouse misses ball {ball} turned.");
                }
            });

            entMan.DeleteEntity(table);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Draws a table's window once: where each ball is on it, and the place on the table the mouse reads there.</summary>
    private static Shown Show(BilliardsTableSystem billiards, EntityUid table)
    {
        billiards.FrameUpdate(0f);

        var control = new BilliardsTableControl { Table = table };
        control.Measure(Size);
        control.Arrange(UIBox2.FromDimensions(Vector2.Zero, Size));
        Assert.That((Vector2) control.PixelSize, Is.EqualTo(Size));

        var handle = new RecordingHandle();
        Method("FrameUpdate", typeof(FrameEventArgs)).Invoke(control, new object[] { new FrameEventArgs(0f) });
        Method("Draw", typeof(DrawingHandleScreen)).Invoke(control, new object[] { handle });
        Assert.That(handle.Draws, Is.EqualTo(3), "The window did not draw its backing, the table and the balls.");

        var drawn = (Vector2[]) typeof(BilliardsTableControl).GetField("_drawn", Private)!.GetValue(control)!;
        var onScreen = drawn.Select(ball => Vector2.Transform(ToPixels(ball), handle.LastTransform)).ToArray();
        var toTable = Method("ToTable", typeof(Vector2));
        var read = onScreen.Select(ball => (Vector2) toTable.Invoke(control, new object[] { ball })!).ToArray();
        return new Shown(onScreen, read, handle.LastTransform != Matrix3x2.Identity);
    }

    private static MethodInfo Method(string name, Type argument)
    {
        return typeof(BilliardsTableControl).GetMethod(name, Private, new[] { argument })!;
    }

    /// <summary>Where the shader puts a place on the table, before the control's own transform.</summary>
    private static Vector2 ToPixels(Vector2 position)
    {
        var share = (position + Gutter) / (Felt + Gutter * 2f);
        return new Vector2(share.X, 1f - share.Y) * Size;
    }

    private static void AssertClose(Vector2 actual, Vector2 expected, string message)
    {
        Assert.That(Vector2.Distance(actual, expected), Is.LessThan(0.01f), $"{message} Expected {expected}, got {actual}.");
    }

    private sealed record Shown(Vector2[] Balls, Vector2[] Read, bool ControlTurned);

    /// <summary>Notes the transform textures are drawn with, as the test client draws nothing.</summary>
    private sealed class RecordingHandle() : DrawingHandleScreen(Texture.White)
    {
        public int Draws;
        public Matrix3x2 LastTransform = Matrix3x2.Identity;
        private Matrix3x2 _transform = Matrix3x2.Identity;
        private ShaderInstance? _shader;

        public override void DrawTextureRectRegion(Texture texture, UIBox2 rect, UIBox2? subRegion = null, Color? modulate = null)
        {
            Draws++;
            LastTransform = _transform;
        }

        public override void UseShader(ShaderInstance? shader)
        {
            _shader = shader;
        }

        public override ShaderInstance? GetShader()
        {
            return _shader;
        }

        public override void SetTransform(in Matrix3x2 matrix)
        {
            _transform = matrix;
        }

        public override Matrix3x2 GetTransform()
        {
            return _transform;
        }

        public override void DrawRect(UIBox2 rect, Color color, bool filled = true)
        {
        }

        public override void DrawLine(Vector2 from, Vector2 to, Color color)
        {
        }

        public override void DrawPrimitives(DrawPrimitiveTopology primitiveTopology, Texture texture, ReadOnlySpan<DrawVertexUV2DColor> vertices)
        {
        }

        public override void DrawPrimitives(DrawPrimitiveTopology primitiveTopology, Texture texture, ReadOnlySpan<ushort> indices, ReadOnlySpan<DrawVertexUV2DColor> vertices)
        {
        }

        public override void RenderInRenderTarget(IRenderTarget target, Action a, Color? clearColor)
        {
        }

        public override void DrawEntity(EntityUid entity, Vector2 position, Vector2 scale, Angle? worldRot, Angle eyeRotation = default,
            Direction? overrideDirection = null, SpriteComponent? sprite = null, TransformComponent? xform = null,
            SharedTransformSystem? xformSystem = null, IReadOnlyList<SpriteComponent.PostShaderEntry>? postShaders = null)
        {
        }
    }
}
