// Ported from The Powder Toy (GPL-3.0), src/simulation/elements/STKM.cpp. See LICENSE.txt.

using static Content.Client._WG.PowderToy.Engine.PowderConfig;
using static Content.Client._WG.PowderToy.Engine.PowderMath;

namespace Content.Client._WG.PowderToy.Engine.Elements;

internal static class Stkm
{
    public static PowderElement Define() => new()
    {
        Name = "STKM",
        Colour = 0xFFE0A0,
        MenuVisible = true,
        MenuSection = PowderMenu.Special,
        Enabled = true,
        Advection = 0.5f,
        AirDrag = 0.00f * Cfds,
        AirLoss = 0.2f,
        Loss = 1.0f,
        Collision = 0.0f,
        Gravity = 0.0f,
        NewtonianGravity = 0.0f,
        Diffusion = 0.0f,
        HotAir = 0.00f * Cfds,
        Hardness = 0,
        Weight = 50,
        HeatConduct = 0,
        Properties = Props.Energy | Props.NoCtypeDraw,
        CarriesTypeIn = 1U << FieldCtype,
        HighTemperature = 620.0f,
        HighTemperatureTransition = Pt.FIRE,
        Update = Update,
        Graphics = Stkm.Graphics,
        CreateAllowed = CreateAllowed,
        ChangeType = ChangeType,
        Default =
        {
            Temp = RoomTemp + 14.6f + 273.15f,
            Life = 100,
            Ctype = Pt.NONE,
        },
    };

    // Field .tmp is used by FIGH

    // Normal gait (target 0.8f)
    private static readonly float[] ParamsBest = {10.99f, 0.707861f, 6.46488f, 0.57078f, -0.775594f, 0.756983f, 7.89624f, 0.208891f, 0.356459f, 0.366157f, 0.129568f, 0.953543f, -0.919775f};
    // Fast gait (target 1.2f)
    private static readonly float[] ParamsFast = {10.9053f, 0.696392f, 6.45738f, 0.684548f, -0.8f, 0.8f, 7.66924f, 0.386053f, 0.537031f, 0.0526862f, 0.176239f, 0.980492f, -1.01767f};
    // Slow gait (target 0.4f)
    private static readonly float[] ParamsSlow = {10.99f, 0.9f, 6.50731f, 0.384986f, -0.713069f, 0.740817f, 8.01324f, 0.262807f, 0.477572f, 0.25135f, 0.188304f, 0.732634f, -0.798867f};

    public static bool Update(PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        return Stkm.RunStickman(sim.Player, sim, i, x, y, surroundSpace, nt);
    }

    public static void Graphics(PowderRenderer ren, ref Particle cpart, int nx, int ny, ref ParticleLook look)
    {
        look.Red = look.Green = look.Blue = look.Alpha = 0;
        look.Mode = PixelMode.Stickman;
    }

    public static bool CreateAllowed(PowderSimulation sim, int i, int x, int y, int t)
    {
        return sim.ElementTotals[Pt.STKM] <= 0 && !sim.Player.Spwn;
    }

    public static void ChangeType(PowderSimulation sim, int i, int x, int y, int from, int to)
    {
        if (to == Pt.STKM)
        {
            Stkm.InitLegs(sim, sim.Player, i);
            sim.Player.Spwn = true;
        }
        else
            sim.Player.Spwn = false;
    }

    // Draw a line but coordinates are given by Vec
    public static void DrawLineVec(PowderSimulation sim, Vec2i start, Vec2i end, int type)
    {
        foreach (var pos in PowderLines.Between(start, end))
        {
            if (InBounds(pos.X, pos.Y) && sim.Map[pos.Y * XRes + pos.X] == 0)
                sim.CreatePart(-1, pos.X, pos.Y, type);
        }
    }

    // One step of Verlet integration
    public static void VerletStep(ref Vec2f curr, ref Vec2f old, Vec2f accel, float dt)
    {
        var newp = curr * 2.0f - old + accel * dt * dt;
        old = curr;
        curr = newp;
    }

    // Enforce a joint constraint between points end1 and end2. Legacy version
    public static void SimJointLegacy(ref Vec2f end1, ref Vec2f end2, float dist)
    {
        float dist2 = dist * dist;
        float d = (float) (dist2 / (Math.Pow(end1.X - end2.X, 2) + Math.Pow(end1.Y - end2.Y, 2) + dist2) - 0.5f); // Fast distance
        end2 -= (end1 - end2) * d; // This is incorrect since end2 is changed, but that's how legacy code does it
        end1 += (end1 - end2) * d;
    }

    // Vector length
    public static float LenVec(Vec2f vec)
    {
        return Hypot(vec.X, vec.Y);
    }

    // Normalize a vector
    public static void Normalize(ref Vec2f vec)
    {
        float len = LenVec(vec);
        if (len > 0)
            vec = vec * (1 / len);
    }

    // Enforce a joint constraint between points end1 and end2
    public static void SimJoint(ref Vec2f end1, ref Vec2f end2, float dist)
    {
        Vec2f diff = end1 - end2;
        float len = LenVec(diff);
        float perc = len < 0.001f ? -1.0f : (len - dist) / len;
        Vec2f adj = diff * (0.5f * perc);

        end1 -= adj;
        end2 += adj;
    }

    // Enforce a spring constraint between points end1 and end2.
    // Takes rest length, stiffness, returns acceleration
    public static Vec2f SimSpring(Vec2f end1, Vec2f end2, float rest, float stiff)
    {
        Vec2f diff = end1 - end2;
        float len = LenVec(diff);
        float perc = (len - rest) / rest;
        Vec2f adj = diff * (0.5f * stiff * perc);

        return adj;
    }

    // Scalar product of two vectors
    public static float ScalarProd(Vec2f a, Vec2f b)
    {
        return a.X * b.X + a.Y * b.Y;
    }

    // Cross product of two vectors, returns a scalar
    public static float CrossProd(Vec2f a, Vec2f b)
    {
        return a.X * b.Y - a.Y * b.X;
    }

    // Enforce an angle constraint, a-b-c can bend as ^ if dir is true, and v if dir is false
    public static void SimAngle(bool dir, Vec2f a, ref Vec2f b, ref Vec2f c)
    {
        float sgn = dir ? 1.0f : -1.0f;
        Vec2f ab = b - a;
        Vec2f ac = c - a;
        float lab = LenVec(ab);

        if (lab > 0.0001f)
        {
            float scProd = ScalarProd(ab, ac);
            float vcProd = CrossProd(ac, ab);
            Vec2f proj = a + (ab * (scProd / (lab * lab)));
            Vec2f adj = (proj - c) * 0.5f;

            if (sgn * vcProd < 0)
            {
                b -= adj;
                c += adj;
            }
        }
    }

    public static bool VecInBounds(Vec2f pos)
    {
        return InBounds(ToInt(pos.X), ToInt(pos.Y));
    }

    // Check if a point moving from prev to curr collides with something.
    // If "move" flag is true, we set curr to a collision point.
    // If "slip" flag is true, collisions will be computed with low friction
    public static bool Collide(PowderSimulation sim, int t, Vec2f prev, ref Vec2f curr, bool move = false, bool slip = false)
    {
        // A crude line-stepping algorithm
        var begin = new Vec2i(ToInt(prev.X), ToInt(prev.Y));
        var end = new Vec2i(ToInt(curr.X), ToInt(curr.Y));

        int steps = Max(Abs(end.X - begin.X), Abs(end.Y - begin.Y));
        // The original steps all the way, which takes minutes for a leg that a glitch has thrown far away.
        if (steps > 10000 || steps < 0)
            return false;

        Vec2f delta = curr - prev;
        bool slipAny = false;

        if (steps > 0)
        {
            delta = delta * (1.0f / ((float) steps));
            Vec2f p = prev + delta;
            Vec2f prevP = prev;

            for (int i = 0; i < steps; i++)
            {
                int ipx = ToInt(p.X);
                int ipy = ToInt(p.Y);

                bool hitSomething = false;

                // Check if we hit something
                if (InBounds(ipx, ipy))
                {
                    hitSomething = sim.EvalMove(t, ipx, ipy) == 0;

                    var tr = Typ(sim.Map[ipy * XRes + ipx]);
                    // When move flag is false (i.e. we are merely probing)
                    // we consider VOID etc transparent, in order to prevent stickmen jumping on VOID
                    if (!move && (tr == Pt.VOID || tr == Pt.PVOD || tr == Pt.BHOL || tr == Pt.NBHL))
                        hitSomething = false;
                }

                if (hitSomething)
                {
                    if (move)
                    {
                        var tr = Typ(sim.Map[ipy * XRes + ipx]);
                        bool slippery = tr == Pt.ICEI || tr == Pt.NICE || tr == Pt.RIME || tr == Pt.DRIC || tr == Pt.GLAS;

                        if (slip || slippery)
                        {
                            var dx = new Vec2f(delta.X, 0);
                            var dy = new Vec2f(0, delta.Y);

                            bool didSlip = false;
                            Vec2f slid = prevP;

                            // Do a step in the X direction
                            bool DoX()
                            {
                                if (sim.EvalMove(t, ToInt(prevP.X + delta.X), ToInt(prevP.Y)) != 0)
                                {
                                    slid = prevP + dx;
                                    return true;
                                }
                                return false;
                            }
                            // Do a step in the Y direction
                            bool DoY()
                            {
                                if (sim.EvalMove(t, ToInt(prevP.X), ToInt(prevP.Y + delta.Y)) != 0)
                                {
                                    slid = prevP + dy;
                                    return true;
                                }
                                return false;
                            }

                            if (Abs(delta.X) > Abs(delta.Y))
                            {
                                // First try X direction, then Y
                                didSlip = DoX() || DoY();
                            }
                            else
                            {
                                // First try Y direction, then X
                                didSlip = DoY() || DoX();
                            }

                            if (didSlip)
                            {
                                prevP = slid;
                                p = prevP + delta;
                                slipAny = true;

                                continue;
                            }
                        }

                        // Return previous safe point
                        curr = prevP;
                    }

                    return true;
                }
                else
                {
                    // Advance the point further
                    prevP = p;
                    p += delta;
                }
            }

            // Even if the point slipped all the way through,
            // we say that it "collided" with something
            if (slipAny)
            {
                curr = prevP;
                return true;
            }
        }

        return false;
    }

    // Check if a given position contains a liquid
    public static bool IsLiquid(PowderSimulation sim, Vec2f pos)
    {
        if (VecInBounds(pos))
        {
            var r = sim.Map[ToInt(pos.Y) * XRes + ToInt(pos.X)];

            if (r == 0)
                return false;

            var elements = sim.Elements;

            return (elements[Typ(r)].Properties & Props.Liquid) != 0;
        }
        else
            return false;
    }

    // Check if a given position is free (i.e. contains air)
    public static bool IsAir(PowderSimulation sim, Vec2f pos)
    {
        if (VecInBounds(pos))
        {
            var r = sim.Map[ToInt(pos.Y) * XRes + ToInt(pos.X)];

            if (r == 0)
                r = sim.Walls[ToInt(pos.Y) / Cell * XCells + ToInt(pos.X) / Cell];

            return r == 0;
        }
        return true;
    }

    public static void Die(PowderSimulation sim, Stickman playerp, int i)
    {
        int x = ToInt(sim.Parts[i].X + 0.5f);
        int y = ToInt(sim.Parts[i].Y + 0.5f);
        var elem = playerp.Elem;

        var elements = sim.Elements;

        // Don't do anything when we have FAN or solid power
        if (!playerp.Fan && (elements[elem].Properties & (Props.Powder | Props.Gas | Props.Liquid | Props.Energy)) != 0)
        {
            var hv = new Vec2i(x, y);
            Vec2f dwn = playerp.DownVec;
            int t = sim.Parts[i].Type;

            // This code follows the graphics code for drawing stickman's head
            if (t == Pt.FIGH)
            {
                var dv = new Vec2i(ToInt(Round(dwn.X * 2.0f)), ToInt(Round(dwn.Y * 2.0f)));
                var lv = new Vec2i(dv.Y, -dv.X); // dv rotated 90 degrees

                for (int eps1 = -1; eps1 < 2; eps1 += 2)
                    for (int eps2 = -1; eps2 < 2; eps2 += 2)
                        DrawLineVec(sim, hv + dv * eps1, hv + lv * eps2, elem);
            }
            else if (t == Pt.STKM)
            {
                // We use 2.1 here instead of "correct" 2.0 because it looks better that way
                var dv = new Vec2i(ToInt(Round((dwn.X - dwn.Y) * 2.1f)), ToInt(Round((dwn.X + dwn.Y) * 2.1f)));
                var lv = new Vec2i(dv.Y, -dv.X); // dv rotated 90 degrees

                for (int eps1 = -1; eps1 < 2; eps1 += 2)
                    for (int eps2 = -1; eps2 < 2; eps2 += 2)
                        DrawLineVec(sim, hv + dv * eps1, hv + lv * eps2, elem);
            }
            else if (t == Pt.STKM2)
            {
                // A pixelated circle
                DrawLineVec(sim, hv + new Vec2i(-1, -2), hv + new Vec2i(1, -2), elem);
                DrawLineVec(sim, hv + new Vec2i(-1, 2), hv + new Vec2i(1, 2), elem);
                DrawLineVec(sim, hv + new Vec2i(-2, -1), hv + new Vec2i(-2, 1), elem);
                DrawLineVec(sim, hv + new Vec2i(2, -1), hv + new Vec2i(2, 1), elem);
            }
        }

        // Clear just in case
        playerp.Spwn = false;

        // Kill the head particle
        sim.KillPart(i);
    }

    // STKM feet interaction
    public static void Interact(PowderSimulation sim, Stickman playerp, int i, int x, int y)
    {
        var elements = sim.Elements;
        int r;

        if (!InBounds(x, y) || sim.Parts[i].Type == 0)
            return;

        r = sim.Map[y * XRes + x];
        if (r != 0)
        {
            // Ignore PLSM if we're in rocket boots
            if (playerp.RocketBoots && Typ(r) == Pt.PLSM)
                return;

            int damage = 0;

            if (Typ(r) == Pt.SPRK && playerp.Elem != Pt.LIGH)
                damage++;

            // LIGH is a heat insulator for some reason, so we need to check this
            if (Typ(r) == Pt.LIGH)
                damage += 10;

            if (!sim.IsHeatInsulator(sim.Parts[Id(r)]) &&
                    ((playerp.Elem != Pt.LIGH && !playerp.RocketBoots && sim.Parts[Id(r)].Temp >= 373.15f) || sim.Parts[Id(r)].Temp <= 173.15f) &&
                    sim.Random.Chance(1, 5))
                damage++;

            if ((elements[Typ(r)].Properties & Props.Radioactive) != 0 && sim.Random.Chance(1, 5))
                damage++;

            if (Typ(r) == Pt.BASE)
            {
                // BASE's damage chance depends on its concentration
                if (sim.Parts[Id(r)].Life > 10 && sim.Random.Chance(sim.Parts[Id(r)].Life, 700))
                    damage++;
            }
            else if ((elements[Typ(r)].Properties & Props.Deadly) != 0)
                damage++;

            // DEST explosion
            if (Typ(r) == Pt.DEST)
            {
                sim.Parts[Id(r)].Life = sim.Random.Between(30, 49);
                sim.Parts[Id(r)].Temp = MaxTemp;
                sim.Air.Pressure[y / Cell * XCells + x / Cell] = Restrict(sim.Air.Pressure[y / Cell * XCells + x / Cell] + 140.0f, MinPressure, MaxPressure);
                damage += 10;
            }

            // BOMB explosion
            if (Typ(r) == Pt.BOMB)
            {
                sim.KillPart(Id(r));
                Bomb.Explode(sim, x, y);
                damage += 20;
            }

            // Shield eats some damage away
            if (playerp.Elem == Pt.SHLD1 && playerp.Frames > 0)
            {
                int m = Min(damage, (int) playerp.Frames);
                damage -= m;
                playerp.Frames -= (uint) m;
            }

            if (damage != 0)
                sim.Parts[i].Life = Max(0, sim.Parts[i].Life - damage);

            if (Typ(r) == Pt.AMTR)
            {
                // Give stickman PHOT power so it disintegrates into PHOT
                playerp.Elem = Pt.PHOT;
                sim.Parts[i].Ctype = Pt.PHOT;
                sim.Parts[i].Life = 0;
                return;
            }

            if (Typ(r) == Pt.BHOL || Typ(r) == Pt.NBHL)
            {
                sim.Parts[i].Life = 0;
                return;
            }

            if ((Typ(r) == Pt.VOID || (Typ(r) == Pt.PVOD && sim.Parts[Id(r)].Life == 10)) &&
                    (sim.Parts[Id(r)].Ctype == 0 || ((sim.Parts[Id(r)].Ctype == sim.Parts[i].Type) ? 1 : 0) != (sim.Parts[Id(r)].Tmp & 1)))
            {
                sim.Parts[i].Life = 0;
                return;
            }

            // This is old teleportation code from _legacy
            if (Typ(r) == Pt.PRTI && sim.Parts[i].Type != 0)
            {
                int nnx, count = 1;//gives rx=0, ry=1 in update_PRTO
                sim.Parts[Id(r)].Tmp = ToInt((sim.Parts[Id(r)].Temp - 73.15f) / 100 + 1);
                if (sim.Parts[Id(r)].Tmp >= Channels) sim.Parts[Id(r)].Tmp = Channels - 1;
                else if (sim.Parts[Id(r)].Tmp < 0) sim.Parts[Id(r)].Tmp = 0;
                for (nnx = 0; nnx < 80; nnx++)
                    if (sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx].Type == 0)
                    {
                        sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx] = sim.Parts[i];
                        sim.KillPart(i);
                        //stop new STKM/fighters being created to replace the ones in the portal:
                        playerp.Spwn = true;
                        if (sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx].Type == Pt.FIGH)
                            sim.FighterCount++;
                        break;
                    }
            }
        }
    }

    public static bool Movement(Stickman playerp, PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        float dt = 0.7f;
        int t = parts[i].Type;
        var grav = new Vec2f(0, 0);
        var headAcc = new Vec2f(0, 0);

        bool lrPressed = ((int) playerp.Comm & 3) != 0; // Are we going left or right?
        int direction = 0; // -1 left, 0 stay, 1 right

        // Determine walking direction
        if (((int) playerp.Comm & 1) != 0)
            direction = -1;
        if (((int) playerp.Comm & 2) != 0)
            direction = 1;

        // Overwrite previous direction
        if (direction != 0)
            playerp.Pdir = direction;

        // Set gravity vector
        sim.GetGravityField(ToInt(parts[i].X), ToInt(parts[i].Y), 1.0f, 1.0f, out grav.X, out grav.Y);

        // Antigravity mode
        if (playerp.Elem == Pt.GPMP)
            grav = grav * (-1.0f);

        // Set (normalized) down direction
        var downVec = new Vec2f(0, 0);
        float gravLen = LenVec(grav);

        if (gravLen > 0.01f)
            downVec = grav * (1 / gravLen);
        else if (playerp.IsSwimming)
            downVec = new Vec2f(0, 1);
        else if (Max(Abs(parts[i].Vx), Abs(parts[i].Vy)) > 0.01f)
        {
            float ang1 = Atan2(-parts[i].Vy, -parts[i].Vx);
            float ang2 = Atan2(playerp.DownVec.Y, playerp.DownVec.X);
            float ang = ang1 * 0.01f + ang2 * 0.99f; // Interpolate between angles

            downVec = new Vec2f(Cos(ang), Sin(ang));
        }
        else
            downVec = playerp.DownVec;

        playerp.DownVec = downVec;

        // Horizontal (normalized) direction vector
        var horizVec = new Vec2f(downVec.Y, -downVec.X);

        // horizVec will point in the moving direction (if there is one)
        if (direction != 0)
            horizVec = horizVec * ((float) direction);

        // Head floats up
        if (gravLen > 1.0f)
            headAcc -= downVec * (dt * dt); // Cap head's "antigravity force"
        else
            headAcc -= grav * (dt * dt);

        // Feet go down
        playerp.Accs[1] += grav;
        playerp.Accs[3] += grav;

        // Verlet integration
        for (int j = 0; j < 4; j++)
        {
            VerletStep(ref playerp.Legs[j], ref playerp.Legsp[j], playerp.Accs[j], dt);
            playerp.Accs[j] = new Vec2f(0, 0);
        }

        // Since STKM head is not a Verlet point, we create this "dummy" version and update vx/vy later
        var dummyHead = new Vec2f(parts[i].X, parts[i].Y);

        // Do several iterations of constraint solving
        for (int j = 0; j < 4; j++)
        {
            // Angle constraints
            if (direction != 0)
            {
                SimAngle(direction == (-1), dummyHead, ref playerp.Legs[0], ref playerp.Legs[1]);
                SimAngle(direction == (-1), dummyHead, ref playerp.Legs[2], ref playerp.Legs[3]);
            }

            // Simulation of joints
            SimJoint(ref playerp.Legs[0], ref playerp.Legs[1], 5.0f);
            SimJoint(ref playerp.Legs[2], ref playerp.Legs[3], 5.0f);

            SimJoint(ref dummyHead, ref playerp.Legs[0], 6.0f);
            SimJoint(ref dummyHead, ref playerp.Legs[2], 6.0f);
        }

        parts[i].Vx += dummyHead.X - parts[i].X;
        parts[i].Vy += dummyHead.Y - parts[i].Y;

        // Reset dummy head to current coords
        dummyHead = new Vec2f(parts[i].X, parts[i].Y);

        // Count limbs which are underwater
        bool swimming = false;
        bool newSwimming = false;
        int immersedLimb = 0;
        for (int j = 0; j < 4; j++)
        {
            if (IsLiquid(sim, playerp.Legs[j]))
                immersedLimb++;
        }

        swimming = immersedLimb > 2 || (immersedLimb == 2 && IsLiquid(sim, dummyHead));
        newSwimming = swimming;

        // Allow swimming for some time even if not enough limbs are underwater
        bool headAboveWater = IsAir(sim, dummyHead + downVec);
        if (!swimming && !headAboveWater && immersedLimb > 1)
        {
            if (playerp.SwimCounter > 0)
            {
                swimming = true;
                playerp.SwimCounter--;
            }
            else
                playerp.SwimCounter = 0; // Just in case we got a negative value somehow
        }

        playerp.IsSwimming = swimming;

        // Disable gravity for legs which are immersed in liquid
        if (swimming)
        {
            for (int j = 0; j < 4; j += 2)
                if (!IsAir(sim, playerp.Legs[j]) && !IsAir(sim, playerp.Legs[j + 1]))
                    playerp.Accs[j + 1] -= grav;
        }

        // Lazy leg has lower friction with the surfaces
        // Helps with STKM getting stuck in 1px ledges
        int lazyLeg = (playerp.GaitState == 0) ? 1 : 3;
        if (playerp.GaitState != 0 && playerp.GaitState != 2)
            lazyLeg = 10; // Junk value

        // Collision with obstacles
        for (int j = 1; j < 4; j += 2)
        {
            // If we are moving from the occupied spot, use the old collision method
            if (VecInBounds(playerp.Legsp[j]) && sim.EvalMove(t, ToInt(playerp.Legsp[j].X), ToInt(playerp.Legsp[j].Y)) == 0)
            {
                if (VecInBounds(playerp.Legs[j]) && sim.EvalMove(t, ToInt(playerp.Legs[j].X), ToInt(playerp.Legs[j].Y)) == 0)
                    playerp.Legs[j] = playerp.Legsp[j];
            }
            else
                Collide(sim, t, playerp.Legsp[j], ref playerp.Legs[j], true, swimming || j == lazyLeg);
        }

        if (swimming)
        {
            // Set the swimming "cooldown" counter
            if (newSwimming)
                playerp.SwimCounter = 100;

            playerp.IsJumping = false;

            // Disable head flying up
            if (gravLen > 1.0f)
                headAcc += downVec * (dt * dt);
            else
                headAcc += grav * (dt * dt);

            const float cCounter = 0.4f;

            // Swim left/right
            if (direction != 0)
            {
                headAcc += horizVec * (dt * dt);
                for (int j = 1; j < 4; j += 2)
                    playerp.Accs[j] -= horizVec * cCounter;
            }

            // Swim up
            if ((playerp.Comm & 4) != 0)
            {
                headAcc -= downVec * (dt * dt);
                for (int j = 1; j < 4; j += 2)
                    playerp.Accs[j] += downVec * cCounter;
            }

            // Swim down
            if ((playerp.Comm & 8) != 0)
            {
                headAcc += downVec * (dt * dt);
                for (int j = 1; j < 4; j += 2)
                    playerp.Accs[j] -= downVec * cCounter;
            }
        }
        else if (playerp.RocketBoots && (playerp.Comm & 0x04) != 0)
        {
            const float rBootsUp = 0.1f;
            const float rBootsSide = 0.14f;

            // Fly up
            headAcc -= downVec * (rBootsUp * dt * dt);
            for (int j = 1; j < 4; j += 2)
                playerp.Accs[j] -= grav * 0.5f + downVec * rBootsUp;

            // Fly left/right
            if (direction != 0 && (playerp.Comm & 3) != 3)
            {
                headAcc += horizVec * (rBootsSide * dt * dt);
                for (int j = 1; j < 4; j += 2)
                    playerp.Accs[j] += horizVec * rBootsSide;
            }

            // Keep legs apart
            var adj = SimSpring(playerp.Legs[1], playerp.Legs[3], 7, 0.2f);
            playerp.Accs[1] -= adj;
            playerp.Accs[3] += adj;

            // PLSM trail
            for (int j = 1; j < 4; j += 2)
            {
                Vec2f spwn = playerp.Legs[j] + downVec;
                int np = sim.CreatePart(-1, ToInt(spwn.X), ToInt(spwn.Y), Pt.PLSM);
                if (np >= 0)
                {
                    parts[np].Vx = parts[i].Vx + 20.0f * downVec.X;
                    parts[np].Vy = parts[i].Vy + 20.0f * downVec.Y;
                    parts[np].Life += 10;
                }
            }
        }
        else
        {
            // Select gait state when we start running or change direction
            if (lrPressed && (playerp.Comm & 3) != (playerp.Pcomm & 3))
            {
                Vec2f leg1 = playerp.Legs[1] - dummyHead;
                Vec2f leg3 = playerp.Legs[3] - dummyHead;
                float proj1 = ScalarProd(leg1, horizVec);
                float proj3 = ScalarProd(leg3, horizVec);

                if (proj1 > proj3)
                    playerp.GaitState = 1;
                else
                    playerp.GaitState = 3;
            }

            // Terminate jump on contact with the ground
            Vec2f downFoot1 = playerp.Legs[1] + downVec;
            Vec2f downFoot3 = playerp.Legs[3] + downVec;
            if (Collide(sim, t, playerp.Legs[1], ref downFoot1) || Collide(sim, t, playerp.Legs[3], ref downFoot3))
                playerp.IsJumping = false;

            // Try to keep legs apart
            if (playerp.IsJumping)
            {
                var adj = SimSpring(playerp.Legs[1], playerp.Legs[3], 7, 0.2f);
                playerp.Accs[1] -= adj;
                playerp.Accs[3] += adj;
            }

            if (playerp.GaitTimer > 0)
                playerp.GaitTimer--;

            // Gait parameters
            var gait = ParamsBest;
            switch (playerp.Elem)
            {
                case Pt.ACEL:
                    gait = ParamsFast;
                    break;
                case Pt.DCEL:
                    gait = ParamsSlow;
                    break;
                default:
                    gait = ParamsBest;
                    break;
            }

            // Locomotion state machine
            switch (playerp.GaitState)
            {
                case 0:
                case 2:
                    if (playerp.GaitTimer == 0)
                        playerp.GaitState++;
                    break;
                case 1:
                case 3:
                    {
                        int swingFoot = playerp.GaitState; // Swing foot number is the same as gaitState
                        Vec2f downFoot = playerp.Legs[swingFoot] + downVec;
                        if (lrPressed && Collide(sim, t, playerp.Legs[playerp.GaitState], ref downFoot))
                        {
                            playerp.GaitState = (playerp.GaitState + 1) % 4;
                            playerp.GaitTimer = ToInt(gait[6] / dt);
                        }
                    }
                    break;
                default:
                    break;
            }

            // Move the stickman
            if (!playerp.IsJumping && (playerp.GaitState == 0 || playerp.GaitState == 2))
            {
                int stanceFoot = (playerp.GaitState == 0 || playerp.GaitState == 1) ? 3 : 1;
                int swingFoot = (playerp.GaitState == 0 || playerp.GaitState == 1) ? 1 : 3;
                var adj = new Vec2f(0, 0);

                // Extend the stance leg
                adj = SimSpring(playerp.Legs[stanceFoot], dummyHead, gait[0], gait[1]);
                playerp.Accs[stanceFoot] -= adj;
                headAcc += adj * (dt * dt);

                // Contract the swing leg
                adj = SimSpring(playerp.Legs[swingFoot], dummyHead, gait[2], gait[3]);
                playerp.Accs[swingFoot] -= adj;
                headAcc += adj * (dt * dt);

                // Rotate the swing leg
                Vec2f swingVel = (playerp.Legs[swingFoot] - playerp.Legsp[swingFoot]) * (1.0f / dt); // Swing leg velocity
                Vec2f legVec = playerp.Legs[swingFoot] - dummyHead; // Radius-vector from the head to the swing leg

                var perpVec = new Vec2f(legVec.Y, -legVec.X); // (Normalized) perpendicular vector
                Normalize(ref perpVec);

                float angleRef = (float) direction * gait[7];
                float angleCurr = (legVec.X != 0 || legVec.Y != 0) ? Atan2(CrossProd(legVec, downVec), ScalarProd(legVec, downVec)) : 0;
                float omegaRef = (float) direction * gait[10];
                float omegaCurr = ScalarProd(perpVec, swingVel);
                float coeff = gait[8] * (angleRef - angleCurr) + gait[9] * (omegaRef - omegaCurr);

                adj = perpVec * coeff;
                playerp.Accs[swingFoot] += adj;
                headAcc -= adj * (dt * dt);

                // Rotate the stance leg (essentially move head only)
                var headVel = new Vec2f(parts[i].Vx / dt, parts[i].Vy / dt);
                legVec = playerp.Legs[stanceFoot] - dummyHead; // Radius-vector from the head to the stance leg
                perpVec = new Vec2f(legVec.Y, -legVec.X);
                Normalize(ref perpVec);

                angleRef = (float) direction * gait[12];
                angleCurr = (legVec.X != 0 || legVec.Y != 0) ? Atan2(CrossProd(legVec, downVec), ScalarProd(legVec, downVec)) : 0;
                omegaRef = (float) direction * gait[11];
                omegaCurr = ScalarProd(perpVec, headVel);
                coeff = gait[4] * (angleRef - angleCurr) + gait[5] * (omegaRef - omegaCurr);

                adj = perpVec * coeff;
                headAcc += adj * (dt * dt);
            }

            if ((playerp.Comm & 4) == 0)
            {
                // Reduce vertical velocity if we release the jumping key during the jump
                // Allows shorter jumps
                if (!playerp.JumpAllowed)
                {
                    const float redFactor = 0.5f;
                    var headVel = new Vec2f(parts[i].Vx, parts[i].Vy);

                    headVel = downVec * (redFactor * ScalarProd(headVel, downVec)) + horizVec * ScalarProd(headVel, horizVec);
                    parts[i].Vx = headVel.X;
                    parts[i].Vy = headVel.Y;

                    for (int j = 0; j < 4; j++)
                    {
                        Vec2f legVel = playerp.Legs[j] - playerp.Legsp[j];
                        playerp.Legsp[j] = playerp.Legs[j] - (downVec * (redFactor * ScalarProd(legVel, downVec)) + horizVec * ScalarProd(legVel, horizVec));
                    }
                }

                // Allow jumping only after we release the jumping key
                // If we press the key again during the jump, it will be "buffered"
                playerp.JumpAllowed = true;
            }

            // Jump
            if (playerp.JumpAllowed && !swimming && (playerp.Comm & 4) != 0)
            {
                // Coordinates used to check if feet touch a wall
                Vec2f dirFoot1 = playerp.Legs[1] - horizVec;
                Vec2f dirFoot3 = playerp.Legs[3] - horizVec;

                bool verticalJump = Collide(sim, t, playerp.Legs[1], ref downFoot1) || Collide(sim, t, playerp.Legs[3], ref downFoot3);
                bool wallJump = playerp.IsJumping && direction != 0 &&
                    (Collide(sim, t, playerp.Legs[1], ref dirFoot1) || Collide(sim, t, playerp.Legs[3], ref dirFoot3));

                // If we have contact with the ground or the wall
                if (verticalJump || wallJump)
                {
                    // Vertical and horizontal initial velocities
                    float verticalCoeff = wallJump ? 2.2f : 2.0f;
                    float horizontalCoeff = wallJump ? 0.3f : 0.2f;

                    // ACEL power boosts jumping height and length
                    if (playerp.Elem == Pt.ACEL)
                    {
                        verticalCoeff *= 1.2f;
                        horizontalCoeff *= 1.5f;
                    }
                    else if (playerp.Elem == Pt.DCEL) // DCEL reduces jump gait
                    {
                        verticalCoeff *= 0.7f;
                        horizontalCoeff *= 0.5f;
                    }

                    // Compute average velocity
                    var averageVel = new Vec2f(parts[i].Vx, parts[i].Vy);
                    for (int j = 0; j < 4; j++)
                        averageVel += playerp.Legs[j] - playerp.Legsp[j];
                    averageVel = averageVel * 0.2f;

                    // Target jumping velocities
                    Vec2f jumpingVel = downVec * (-verticalCoeff);
                    Vec2f horizVel = direction != 0 ? horizVec * horizontalCoeff : new Vec2f(0, 0);

                    // Preserve horizontal velocity if left/right isn't pressed
                    if (!lrPressed)
                        horizVel = horizVec * ScalarProd(averageVel, horizVec);

                    // Set the horizontal and vertical components
                    Vec2f newVel = jumpingVel + horizVel;
                    parts[i].Vx = newVel.X;
                    parts[i].Vy = newVel.Y;

                    for (int j = 0; j < 4; j++)
                        playerp.Legsp[j] = playerp.Legs[j] - newVel;

                    playerp.JumpAllowed = false;
                    playerp.IsJumping = true;
                    playerp.DashAllowed = true;
                }
            }

            // Nudge the horizontal velocity during the jump if left/right is pressed
            if (lrPressed && !playerp.JumpAllowed)
            {
                var headVel = new Vec2f(parts[i].Vx, parts[i].Vy);
                const float nudge = 0.1f;
                float maxVel = playerp.Elem == Pt.ACEL ? 1.2f : 0.9f;

                if (ScalarProd(headVel, horizVec) < maxVel)
                {
                    parts[i].Vx += horizVec.X * nudge * dt * dt;
                    parts[i].Vy += horizVec.Y * nudge * dt * dt;
                }

                for (int j = 0; j < 4; j++)
                {
                    Vec2f legVel = playerp.Legs[j] - playerp.Legsp[j];

                    if (ScalarProd(legVel, horizVec) < maxVel)
                        playerp.Accs[j] += horizVec * nudge;
                }
            }

            // Action key pressed
            if ((playerp.Comm & 8) != 0)
            {
                // Previous direction and the corresponding vector
                Vec2f prevHorizVec = new Vec2f(downVec.Y, -downVec.X) * (float) playerp.Pdir;

                // Coordinates where we will spawn particles
                Vec2f spawnCoord = new Vec2f(x, y) + prevHorizVec * 3.0f;
                int sx = ToInt(spawnCoord.X);
                int sy = ToInt(spawnCoord.Y);

                var elements = sim.Elements;

                var r = 0;
                if (InBounds(sx, sy))
                    r = pmap[sy * XRes + sx];

                // Spark conductive solids
                if (r != 0 && ((elements[Typ(r)].Properties & (Props.Solid | Props.Conducts)) == (Props.Solid | Props.Conducts) || Typ(r) == Pt.SPRK))
                {
                    sim.CreatePart(-1, sx, sy, Pt.SPRK);
                }
                else if (playerp.Fan) // FAN power
                {
                    int bx = sx / Cell, by = sy / Cell;

                    if (InCellBounds(bx, by))
                    {
                        const float fanVel = 5.0f;
                        sim.Air.Vx[by * XCells + bx] = prevHorizVec.X * fanVel;
                        sim.Air.Vy[by * XCells + bx] = prevHorizVec.Y * fanVel;

                        // Recoil
                        headAcc -= prevHorizVec * (fanVel * 0.02f);
                    }
                }
                else if (playerp.Elem == Pt.ARAY) // Dash
                {
                    if (playerp.DashAllowed && lrPressed)
                    {
                        int time = 1;
                        var dashVec = new Vec2f(0, 0);

                        // Determine the length of the dash
                        while (time < 40)
                        {
                            dashVec = horizVec * (float) time;

                            // Check if we hit a wall during the dash
                            bool slam = sim.TryMove(i, x, y, ToInt(x + dashVec.X), ToInt(y + dashVec.Y)) == 0;
                            for (int j = 0; j < 4; j++)
                            {
                                Vec2f legd = playerp.Legs[j] + dashVec;
                                slam = slam || Collide(sim, t, playerp.Legs[j], ref legd);
                            }

                            if (slam)
                            {
                                time -= 1;
                                break;
                            }
                            else
                                time += 1;
                        }

                        // Perform the dash
                        if (time > 0)
                        {
                            dashVec = horizVec * (float) time;

                            // Draw an EMBR trail
                            for (int tt = 0; tt < time - 1; tt += 5)
                            {
                                for (int j = 1; j < 4; j += 2)
                                {
                                    var embrPos = playerp.Legs[j] + horizVec * (float) tt;
                                    int ei = sim.CreatePart(-1, ToInt(embrPos.X), ToInt(embrPos.Y), Pt.EMBR);
                                    if (ei >= 0)
                                    {
                                        parts[ei].Temp = 22.0f + 273.15f;
                                        parts[ei].Life = 10;
                                    }
                                }
                            }

                            // Move the head and the limbs
                            var newHeadPos = dummyHead + dashVec;
                            if (sim.DoMove(i, x, y, newHeadPos.X, newHeadPos.Y) != 0)
                            {
                                // Project head velocity on the horizontal vector
                                // This is a bit incorrect since later we add headAcc, but it's good enough
                                float sp = ScalarProd(new Vec2f(parts[i].Vx, parts[i].Vy), horizVec);
                                parts[i].Vx = horizVec.X * sp;
                                parts[i].Vy = horizVec.Y * sp;

                                for (int j = 0; j < 4; j++)
                                {
                                    playerp.Legsp[j] += dashVec;
                                    playerp.Legs[j] += dashVec;

                                    // Project leg velocity on the horizontal vector
                                    Vec2f vp = playerp.Legsp[j] - playerp.Legs[j];
                                    sp = ScalarProd(vp, horizVec);
                                    playerp.Legsp[j] = playerp.Legs[j] + horizVec * sp;
                                }

                                if (sim.EdgeMode == EdgeLoop)
                                {
                                    // This repeats the looping code from do_move
                                    float nxf = newHeadPos.X, nyf = newHeadPos.Y;
                                    int nx = ToInt(nxf + 0.5f), ny = ToInt(nyf + 0.5f);
                                    bool x_ok = nx >= Cell && nx < XRes - Cell;
                                    bool y_ok = ny >= Cell && ny < YRes - Cell;

                                    if (!x_ok)
                                        nxf = Remainder(nxf - Cell + .5f, XRes - Cell * 2.0f) + Cell - .5f;
                                    if (!y_ok)
                                        nyf = Remainder(nyf - Cell + .5f, YRes - Cell * 2.0f) + Cell - .5f;

                                    nx = ToInt(nxf + 0.5f);
                                    ny = ToInt(nyf + 0.5f);

                                    // "Loop" the limbs
                                    if (!x_ok || !y_ok)
                                    {
                                        var loopVec = new Vec2f((float) (nx - x), (float) (ny - y));
                                        for (int j = 0; j < 4; j++)
                                        {
                                            playerp.Legs[j] += loopVec - dashVec;
                                            playerp.Legsp[j] += loopVec - dashVec;
                                        }
                                    }
                                }
                            }
                            playerp.DashAllowed = false;
                        }
                    }
                }
                else if (playerp.Elem == Pt.LIGH) // Lightning power
                {
                    int np = -1;

                    if (playerp.Frames > 0)
                        playerp.Frames--;
                    else
                        np = sim.CreatePart(-1, sx, sy, Pt.LIGH);

                    if (np >= 0)
                    {
                        int angle = ToInt(Atan2(-prevHorizVec.Y, prevHorizVec.X) * 180.0f / MathF.PI);
                        const int power = 50;

                        parts[np].Tmp = angle;
                        parts[np].Life = sim.Random.Between(0, 1 + power / 15) + power / 7;
                        parts[np].Temp = 273.15f + 500.0f;
                        parts[np].Tmp2 = 1;

                        playerp.Frames = 10; // LIGH cooldown
                    }
                }
                else if (playerp.Elem > 0 && playerp.Elem < ElementCount) // Spawn everything else
                {
                    if ((elements[playerp.Elem].Properties & (Props.Powder | Props.Gas | Props.Liquid | Props.Energy)) != 0)
                    {
                        bool isGas = (elements[playerp.Elem].Properties & Props.Gas) != 0;

                        // Spawn gases further away
                        if (isGas)
                        {
                            const float disp = 5.0f;

                            sx = ToInt(sx + (prevHorizVec.X * disp + downVec.X * disp));
                            sy = ToInt(sy + (prevHorizVec.Y * disp + downVec.Y * disp));
                        }

                        var np = sim.CreatePart(-1, sx, sy, playerp.Elem);
                        if (np >= 0)
                        {
                            float spawnVel = 4.0f;

                            parts[np].Vx = 0;
                            parts[np].Vy = 0;

                            // Shoot gases downwards
                            if (isGas)
                            {
                                spawnVel *= 3.0f;
                                parts[np].Vx = downVec.X * spawnVel;
                                parts[np].Vy = downVec.Y * spawnVel;

                                // Make horizontal velocity even larger
                                spawnVel *= 3.0f;
                            }

                            parts[np].Vx += prevHorizVec.X * spawnVel;
                            parts[np].Vy += prevHorizVec.Y * spawnVel;

                            // Recoil
                            headAcc -= prevHorizVec * (spawnVel * (float) elements[playerp.Elem].Weight * 0.0003f);
                        }
                    }
                }
            }
        }

        // Update head velocity
        parts[i].Vx += headAcc.X;
        parts[i].Vy += headAcc.Y;

        // Slow down STKM when swimming
        if (swimming)
        {
            parts[i].Vx *= 0.9f;
            parts[i].Vy *= 0.9f;
        }

        // Slow down STKM when pressing left and right in rocket boots
        if (playerp.RocketBoots && (playerp.Comm & 3) == 3)
        {
            parts[i].Vx *= 0.5f;
            parts[i].Vy *= 0.5f;

            // Keep legs apart
            var adj = SimSpring(playerp.Legs[1], playerp.Legs[3], 7, 0.2f);
            playerp.Accs[1] = adj * (-1.0f);
            playerp.Accs[3] = adj;

            // PLSM trail
            for (int j = 1; j < 4; j += 2)
            {
                Vec2f spwn = playerp.Legs[j] + downVec;
                int np = sim.CreatePart(-1, ToInt(spwn.X), ToInt(spwn.Y), Pt.PLSM);
                if (np >= 0)
                {
                    parts[np].Vx = parts[i].Vx + 10.0f * downVec.X;
                    parts[np].Vy = parts[i].Vy + 10.0f * downVec.Y;
                }
            }
        }

        // Charge detector wall
        for (int j = 0; j < 4; j++)
        {
            var leg = playerp.Legs[j];
            var dot = new Vec2i(ToInt(leg.X) / Cell, ToInt(leg.Y) / Cell);

            if (InCellBounds(dot.X, dot.Y) && sim.Walls[dot.Y * XCells + dot.X] == PowderWall.Detect)
                sim.SetEmap(dot.X, dot.Y);
        }

        // Check if feet touch something
        foreach (var j in new[] {1, 3 })
        {
            Stkm.Interact(sim, playerp, i, ToInt(playerp.Legs[j].X), ToInt(playerp.Legs[j].Y));

            // Compute a future foot position (to check what it collides with)
            var fvel = playerp.Legs[j] - playerp.Legsp[j];
            float fmax = Max(Abs(fvel.X), Abs(fvel.Y));

            if (fmax > 1.0f)
                fvel = fvel * (1.0f / fmax);

            var npos = new Vec2i(ToInt(playerp.Legs[j].X + fvel.X), ToInt(playerp.Legs[j].Y + fvel.Y));

            // Avoid getting damage for the same position twice
            if (npos.X != ToInt(playerp.Legs[j].X) || npos.Y != ToInt(playerp.Legs[j].Y))
                Stkm.Interact(sim, playerp, i, npos.X, npos.Y);
        }

        playerp.Pcomm = playerp.Comm;

        // _interact may kill stickman (for example, when teleporting)
        if (parts[i].Type == 0)
            return true;

        return false;
    }

    // Current STKM update function
    public static bool RunStickman(Stickman playerp, PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        // Fallback to legacy STKM update function when the flag is set
        if ((parts[i].Flags & FlagOldstkm) != 0)
        {
            playerp.Legacy = true;
            return Stkm.RunStickmanLegacy(playerp, sim, i, x, y, surroundSpace, nt);
        }
        else
            playerp.Legacy = false;

        // Extreme ambient temperature causes harm
        if (sim.AmbientHeat && (sim.Air.Heat[y / Cell * XCells + x / Cell] > (200.0f + 273.14f) || sim.Air.Heat[y / Cell * XCells + x / Cell] < (-100.0f + 273.15f)))
            parts[i].Life--;

        // Pressure causes harm unless we have FAN power
        if (!playerp.Fan && (sim.Air.Pressure[y / Cell * XCells + x / Cell] > 10.0f || sim.Air.Pressure[y / Cell * XCells + x / Cell] < -10.0f))
            parts[i].Life--;

        // Keep body temperature
        parts[i].Temp = 36.6f + 273.15f;

        // Set element power from ctype
        if (!playerp.Fan && parts[i].Ctype != 0 && sim.IsElementOrNone(parts[i].Ctype))
            Stkm.SetElement(sim, playerp, parts[i].Ctype);

        // Search for an element near the head
        for (int rx = -2; rx <= 2; rx++)
            for (int ry = -2; ry <= 2; ry++)
                if (InBounds(x + rx, y + ry) && (rx != 0 || ry != 0))
                {
                    var r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];

                    // Check powers given by walls
                    if (r == 0)
                    {
                        var bt = sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell];

                        if (bt == PowderWall.Fan)
                        {
                            playerp.Fan = true;
                            playerp.Elem = Pt.DUST;
                        }
                        else if (bt == PowderWall.ElectricHole)
                            playerp.RocketBoots = false;
                        else if (bt == PowderWall.Gravity)
                            playerp.RocketBoots = true;
                        else
                            continue;
                    }

                    // PLNT gives +5 HP
                    if (Typ(r) == Pt.PLNT && parts[i].Life < 100)
                    {
                        parts[i].Life = Min(100, parts[i].Life + 5);
                        sim.KillPart(Id(r));
                    }
                    else if (Typ(r) == Pt.GPMP && parts[Id(r)].Life != 10)
                        playerp.Elem = Pt.GPMP; // Disabled GPMP gives antigravity power
                    else if (playerp.RocketBoots && Typ(r) == Pt.PLSM)
                        continue; // Ignore PLSM when in rocket boots
                    else if ((sim.Elements[Typ(r)].Properties & (Props.Energy | Props.Deadly)) == (Props.Energy | Props.Deadly))
                    {
                        // Damage from some energy particles
                        float relVel = Hypot(parts[i].Vx - parts[Id(r)].Vx, parts[i].Vy - parts[Id(r)].Vy);
                        int damage = Clamp(ToInt(relVel + 0.5f), 0, 20);

                        if (sim.Random.Chance(1, 5))
                            parts[i].Life -= damage;
                    }

                    Stkm.SetElement(sim, playerp, Typ(r));

                    // Try to detect FIGH even when the head is covered by some other element in pmap
                    r = sim.Photons[(y + ry) * XRes + x + rx];
                    if (Typ(r) == Pt.FIGH)
                    {
                        // Zombie FIGH
                        if (parts[Id(r)].Ctype == Pt.DCEL && sim.Random.Chance(1, 20))
                        {
                            playerp.Elem = Pt.DCEL; // Get inftected from zombie FIGH
                            if (parts[i].Type != Pt.FIGH) // Zombies shouldn't harm each other
                            {
                                parts[i].Life -= 5;
                                parts[i].Vx += (float) sim.Random.Between(-1, 1) * 0.8f;
                                parts[i].Vy += (float) sim.Random.Between(-1, 1) * 0.8f;
                            }
                        }

                        // Fighters kicking STKM
                        if (parts[i].Type != Pt.FIGH && parts[Id(r)].Ctype != Pt.DCEL)
                        {
                            var fi = parts[Id(r)].Tmp;
                            if (fi >= 0 && fi < MaxFighters)
                            {
                                Stickman figh = sim.Fighters[(byte) fi];

                                if (Hypot(parts[i].Vx - parts[Id(r)].Vx, parts[i].Vy - parts[Id(r)].Vy) > 1.0f &&
                                        figh.IsJumping && sim.Random.Chance(1, 2))
                                {
                                    if (playerp.Elem == Pt.SHLD1 && playerp.Frames > 0)
                                        playerp.Frames--; // Shield takes damage
                                    else
                                    {
                                        parts[i].Life -= 1;
                                        parts[i].Vx += parts[Id(r)].Vx;
                                        parts[i].Vy += parts[Id(r)].Vy;
                                    }
                                }
                            }
                        }
                    }
                }

        // Kill STKM when not enough HP
        if (parts[i].Life <= 0)
        {
            Die(sim, playerp, i);
            return true;
        }

        if (playerp.Elem == Pt.SHLD1)
        {
            if (playerp.Frames < 0)
                playerp.Frames = 0;

            // Recharge the shield
            if (playerp.Frames < 10)
                playerp.Frames++;

            // Shield center
            Vec2f midpoint = (new Vec2f((float) x, (float) y) + playerp.Legs[1] + playerp.Legs[3]) * (1 / 3.0f);
            Vec2f center = midpoint - (playerp.DownVec * 3.0f);
            var cntr = new Vec2i(ToInt(center.X), ToInt(center.Y));

            // Repel particles inside the shield
            for (int rx = -8; rx <= 8; rx++)
                for (int ry = -8; ry <= 8; ry++)
                {
                    int cx = cntr.X + rx;
                    int cy = cntr.Y + ry;

                    if (InBounds(cx, cy) && (cx != x || cy != y) && rx * rx + ry * ry <= 64)
                    {
                        var r = pmap[cy * XRes + cx];
                        if (r == 0)
                            r = sim.Photons[cy * XRes + cx];

                        float power = (float) playerp.Frames / 10.0f;

                        if (r != 0 && (sim.Elements[Typ(r)].Properties & Props.Solid) == 0) {
                            parts[Id(r)].Vx = Restrict(parts[Id(r)].Vx + (float) Sign(rx) * power, -MaxVelocity, MaxVelocity);
                            parts[Id(r)].Vy = Restrict(parts[Id(r)].Vy + (float) Sign(ry) * power, -MaxVelocity, MaxVelocity);
                        }
                    }
                }
        }

        parts[i].Ctype = playerp.Elem;

        return Stkm.Movement(playerp, sim, i, x, y, surroundSpace, nt);
    }

    // Legacy feet interaction code
    public static void InteractLegacy(PowderSimulation sim, Stickman playerp, int i, int x, int y)
    {
        var elements = sim.Elements;
        int r;
        if (x < 0 || y < 0 || x >= XRes || y >= YRes || sim.Parts[i].Type == 0)
            return;
        r = sim.Map[y * XRes + x];
        if (r != 0)
        {
            int damage = 0;
            if (Typ(r) == Pt.SPRK && playerp.Elem != Pt.LIGH) //If on charge
            {
                damage += sim.Random.Between(32, 51);
            }

            if (!sim.IsHeatInsulator(sim.Parts[Id(r)]) && ((playerp.Elem != Pt.LIGH && sim.Parts[Id(r)].Temp >= 323) || sim.Parts[Id(r)].Temp <= 243) && (!playerp.RocketBoots || Typ(r) != Pt.PLSM))
            {
                damage += 2;
                playerp.Accs[1].Y -= 1;
            }

            if ((elements[Typ(r)].Properties & Props.Deadly) != 0)
                switch (Typ(r))
                {
                    case Pt.ACID:
                        damage += 5;
                        break;
                    default:
                        damage++;
                        break;
                }

            if ((elements[Typ(r)].Properties & Props.Radioactive) != 0)
                damage++;

            if (damage != 0)
            {
                if (damage > sim.Parts[i].Life)
                {
                    Die(sim, playerp, i);
                    return;
                }
                sim.Parts[i].Life -= damage;
            }

            if (Typ(r) == Pt.PRTI && sim.Parts[i].Type != 0)
            {
                int nnx, count = 1;//gives rx=0, ry=1 in update_PRTO
                sim.Parts[Id(r)].Tmp = ToInt((sim.Parts[Id(r)].Temp - 73.15f) / 100 + 1);
                if (sim.Parts[Id(r)].Tmp >= Channels) sim.Parts[Id(r)].Tmp = Channels - 1;
                else if (sim.Parts[Id(r)].Tmp < 0) sim.Parts[Id(r)].Tmp = 0;
                for (nnx = 0; nnx < 80; nnx++)
                    if (sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx].Type == 0)
                    {
                        sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx] = sim.Parts[i];
                        sim.KillPart(i);
                        //stop new STKM/fighters being created to replace the ones in the portal:
                        playerp.Spwn = true;
                        if (sim.Portals[sim.Parts[Id(r)].Tmp, count, nnx].Type == Pt.FIGH)
                            sim.FighterCount++;
                        break;
                    }
            }
            if ((Typ(r) == Pt.BHOL || Typ(r) == Pt.NBHL) && sim.Parts[i].Type != 0)
            {
                if (!sim.Legacy)
                {
                    sim.Parts[Id(r)].Temp = Restrict(sim.Parts[Id(r)].Temp + sim.Parts[i].Temp / 2, MinTemp, MaxTemp);
                }
                sim.KillPart(i);
            }
            if ((Typ(r) == Pt.VOID || (Typ(r) == Pt.PVOD && sim.Parts[Id(r)].Life == 10)) && (sim.Parts[Id(r)].Ctype == 0 || ((sim.Parts[Id(r)].Ctype == sim.Parts[i].Type) ? 1 : 0) != (sim.Parts[Id(r)].Tmp & 1)) && sim.Parts[i].Type != 0)
            {
                sim.KillPart(i);
            }
        }
    }

    // Legacy STKM update function, not maintained anymore
    public static bool RunStickmanLegacy(Stickman playerp, PowderSimulation sim, int i, int x, int y, int surroundSpace, int nt)
    {
        var parts = sim.Parts;
        var pmap = sim.Map;
        var elements = sim.Elements;
        int r, rx, ry;
        int t = parts[i].Type;
        float dt = 0.9f; ///(FPSB*FPSB);  //Delta time in square
        float gvx, gvy;
        float gx, gy, dl, dr;
        float rocketBootsHeadEffect = 0.35f;
        float rocketBootsFeetEffect = 0.15f;
        float rocketBootsHeadEffectV = 0.3f;// stronger acceleration vertically, to counteract gravity
        float rocketBootsFeetEffectV = 0.45f;

        if (!playerp.Fan && parts[i].Ctype != 0 && sim.IsElementOrNone(parts[i].Ctype))
            Stkm.SetElement(sim, playerp, parts[i].Ctype);
        playerp.Frames++;

        //Temperature handling
        if (parts[i].Temp < 243)
            parts[i].Life -= 1;
        if (parts[i].Temp < 309.6f && parts[i].Temp >= 243)
            parts[i].Temp += 1;

        //Death
        if (parts[i].Life < 1 || (sim.Air.Pressure[y / Cell * XCells + x / Cell] >= 4.5f && !playerp.Fan) ) //If his HP is less than 0 or there is very big wind...
        {
            Die(sim, playerp, i);
            return true;
        }

        // Follow gravity
        sim.GetGravityField(ToInt(parts[i].X), ToInt(parts[i].Y), 1.0f, 1.0f, out gvx, out gvy);

        float mvx = gvx;
        float mvy = gvy;
        bool rbLowGrav = false;
        float tmp = Abs(mvx) > Abs(mvy) ? Abs(mvx) : Abs(mvy);
        if (tmp < 0.001f)
        {
            rbLowGrav = true;
            mvx = -parts[i].Vx;
            mvy = -parts[i].Vy;
            tmp = Abs(mvx) > Abs(mvy) ? Abs(mvx) : Abs(mvy);
        }
        if (tmp < 0.001f)
        {
            mvx = 0;
            mvy = 1.0f;
            tmp = 1.0f;
        }
        else
            tmp = 1.0f / Sqrt(mvx * mvx + mvy * mvy);
        mvx *= tmp;// scale to a unit vector
        mvy *= tmp;

        var downDir = new Vec2f(mvx, mvy); // Down direction
        var leftDir = new Vec2f(-mvy, mvx); // Above, but rotated 90 clockwise

        if (rbLowGrav)
        {
            rocketBootsHeadEffectV = rocketBootsHeadEffect;
            rocketBootsFeetEffectV = rocketBootsFeetEffect;
        }

        parts[i].Vx -= gvx * dt;  //Head up!
        parts[i].Vy -= gvy * dt;

        // Verlet integration
        for (int j = 0; j < 4; j += 2)
        {
            VerletStep(ref playerp.Legs[j], ref playerp.Legsp[j], playerp.Accs[j], dt);
            VerletStep(ref playerp.Legs[j + 1], ref playerp.Legsp[j + 1], playerp.Accs[j + 1] + new Vec2f(gvx, gvy), dt);
        }

        // Reset acceleration to 0
        for (int j = 0; j < 4; j++)
            playerp.Accs[j] = new Vec2f(0, 0);

        gx = (playerp.Legs[1].X + playerp.Legs[3].X) / 2 - gvy;
        gy = (playerp.Legs[1].Y + playerp.Legs[3].Y) / 2 + gvx;
        dl = (float) (Math.Pow(gx - playerp.Legs[1].X, 2) + Math.Pow(gy - playerp.Legs[1].Y, 2));
        dr = (float) (Math.Pow(gx - playerp.Legs[3].X, 2) + Math.Pow(gy - playerp.Legs[3].Y, 2));

        // Go left or right
        if (((int) playerp.Comm & 0x01) == 0x01 || ((int) playerp.Comm & 0x02) == 0x02)
        {
            bool moved = false;
            bool goLeft = ((int) playerp.Comm & 0x01) == 0x01;
            var movingDir = goLeft ? leftDir : -leftDir;
            int movingLeg;

            if (goLeft)
                movingLeg = dl > dr ? 1 : 3;
            else
                movingLeg = dl < dr ? 1 : 3;

            if (VecInBounds(playerp.Legs[movingLeg]) && sim.EvalMove(t, ToInt(playerp.Legs[movingLeg].X), ToInt(playerp.Legs[movingLeg].Y)) == 0)
            {
                playerp.Accs[movingLeg] = movingDir * 3.0f - downDir * 3.0f; // Foot
                playerp.Accs[movingLeg - 1] = movingDir; // Knee
                moved = true;
            }

            if (!moved && playerp.RocketBoots)
            {
                parts[i].Vx += rocketBootsHeadEffect * movingDir.X;
                parts[i].Vy += rocketBootsHeadEffect * movingDir.Y;

                playerp.Accs[1] += movingDir * rocketBootsFeetEffect;
                playerp.Accs[3] += movingDir * rocketBootsFeetEffect;

                // PLSM trail
                for (int leg = 0; leg < 2; leg++)
                {
                    if (leg == 1 && ((int) playerp.Comm & 0x02) == 0x02)
                        continue;

                    int footX = ToInt(playerp.Legs[leg * 2 + 1].X), footY = ToInt(playerp.Legs[leg * 2 + 1].Y);
                    int np = sim.CreatePart(-1, footX, footY, Pt.PLSM);
                    if (np >= 0)
                    {
                        parts[np].Vx = parts[i].Vx - 25.0f * movingDir.X;
                        parts[np].Vy = parts[i].Vy - 25.0f * movingDir.Y;
                        parts[np].Life += 30;
                    }
                }
            }
        }

        if (playerp.RocketBoots && ((int) playerp.Comm & 0x03) == 0x03)
        {
            // Pressing left and right simultaneously with rocket boots on slows the stickman down
            // Particularly useful in zero gravity
            parts[i].Vx *= 0.5f;
            parts[i].Vy *= 0.5f;
            playerp.Accs[1] = new Vec2f(0, 0);
            playerp.Accs[3] = new Vec2f(0, 0);
        }

        //Jump
        if (((int) playerp.Comm & 0x04) == 0x04)
        {
            if (playerp.RocketBoots)
            {
                parts[i].Vx -= rocketBootsHeadEffectV * mvx;
                parts[i].Vy -= rocketBootsHeadEffectV * mvy;
                playerp.Accs[1] -= downDir * rocketBootsFeetEffectV;
                playerp.Accs[3] -= downDir * rocketBootsFeetEffectV;

                // PLSM trail
                for (int leg = 0; leg < 2; leg++)
                {
                    int footX = ToInt(playerp.Legs[leg * 2 + 1].X), footY = ToInt(playerp.Legs[leg * 2 + 1].Y);
                    int np = sim.CreatePart(-1, footX, footY + 1, Pt.PLSM);
                    if (np >= 0)
                    {
                        parts[np].Vx = parts[i].Vx + 30.0f * downDir.X;
                        parts[np].Vy = parts[i].Vy + 30.0f * downDir.Y;
                        parts[np].Life += 10;
                    }
                }
            }
            else if ((VecInBounds(playerp.Legs[1]) && sim.EvalMove(t, ToInt(playerp.Legs[1].X), ToInt(playerp.Legs[1].Y)) == 0) ||
                    (VecInBounds(playerp.Legs[3]) && sim.EvalMove(t, ToInt(playerp.Legs[3].X), ToInt(playerp.Legs[3].Y)) == 0))
            {
                parts[i].Vx -= 4 * downDir.X;
                parts[i].Vy -= 4 * downDir.Y;
                playerp.Accs[1] -= downDir;
                playerp.Accs[3] -= downDir;
            }
        }

        // Charge detector wall if a foot inside
        for (int j = 0; j < 2; j++)
        {
            var foot = playerp.Legs[2 * j + 1];

            if (InCellBounds(ToInt(foot.X + 0.5f) / Cell, ToInt(foot.Y + 0.5f) / Cell) && sim.Walls[ToInt(foot.Y + 0.5f) / Cell * XCells + ToInt(foot.X + 0.5f) / Cell] == PowderWall.Detect)
                sim.SetEmap(ToInt(foot.X) / Cell, ToInt(foot.Y) / Cell);
        }

        // Searching for particles near head
        for (rx = -2; rx < 3; rx++)
            for (ry = -2; ry < 3; ry++)
                if (InBounds(x + rx, y + ry) && (rx != 0 || ry != 0))
                {
                    r = pmap[(y + ry) * XRes + x + rx];
                    if (r == 0)
                        r = sim.Photons[(y + ry) * XRes + x + rx];

                    if (r == 0 && sim.Walls[(y + ry) / Cell * XCells + (x + rx) / Cell] == 0)
                        continue;

                    Stkm.SetElement(sim, playerp, Typ(r));
                    if (Typ(r) == Pt.PLNT && parts[i].Life < 100) //Plant gives him 5 HP
                    {
                        if (parts[i].Life <= 95)
                            parts[i].Life += 5;
                        else
                            parts[i].Life = 100;
                        sim.KillPart(Id(r));
                    }

                    if (Typ(r) == Pt.NEUT)
                    {
                        if (parts[i].Life <= 100) parts[i].Life -= (102 - parts[i].Life) / 2;
                        else parts[i].Life = ToInt(parts[i].Life * 0.9f);
                        sim.KillPart(Id(r));
                    }
                    if (sim.Walls[(ry + y) / Cell * XCells + (rx + x) / Cell] == PowderWall.Fan)
                        playerp.Fan = true;
                    else if (sim.Walls[(ry + y) / Cell * XCells + (rx + x) / Cell] == PowderWall.ElectricHole)
                        playerp.RocketBoots = false;
                    else if (sim.Walls[(ry + y) / Cell * XCells + (rx + x) / Cell] == PowderWall.Gravity /* && parts[i].type!=PT_FIGH */)
                        playerp.RocketBoots = true;
                    if (Typ(r) == Pt.PRTI)
                        Stkm.InteractLegacy(sim, playerp, i, rx, ry);
                    if (parts[i].Type == 0)//STKM_interact may kill STKM
                        return true;
                }

        //Head position
        rx = x + 3 * (((((int) playerp.Pcomm) & 0x02) == 0x02) ? 1 : 0) - 3 * (((((int) playerp.Pcomm) & 0x01) == 0x01) ? 1 : 0);
        ry = y - 3 * ((playerp.Pcomm == 0) ? 1 : 0);

        //Spawn
        if (((int) playerp.Comm & 0x08) == 0x08)
        {
            ry -= 2 * sim.Random.Between(0, 1) + 1;
            r = pmap[ry * XRes + rx];
            if ((elements[Typ(r)].Properties & Props.Solid) != 0)
            {
                sim.CreatePart(-1, rx, ry, Pt.SPRK);
                playerp.Frames = 0;
            }
            else
            {
                int np = -1;
                if (playerp.Fan)
                {
                    for (int j = -4; j < 5; j++)
                        for (int k = -4; k < 5; k++)
                        {
                            int airx = rx + 3 * (((((int) playerp.Pcomm) & 0x02) == 0x02) ? 1 : 0) - 3 * (((((int) playerp.Pcomm) & 0x01) == 0x01) ? 1 : 0) + j;
                            int airy = ry + k;
                            sim.Air.Pressure[airy / Cell * XCells + airx / Cell] += 0.03f;
                            if (airy + Cell < YRes)
                                sim.Air.Pressure[(airy / Cell + 1) * XCells + airx / Cell] += 0.03f;
                            if (airx + Cell < XRes)
                            {
                                sim.Air.Pressure[airy / Cell * XCells + airx / Cell + 1] += 0.03f;
                                if (airy + Cell < YRes)
                                    sim.Air.Pressure[(airy / Cell + 1) * XCells + airx / Cell + 1] += 0.03f;
                            }
                        }
                }
                else if (playerp.Elem == Pt.LIGH && playerp.Frames < 30)//limit lightning creation rate
                    np = -1;
                else
                    np = sim.CreatePart(-1, rx, ry, playerp.Elem);
                if ( np < MaxParticles && np >= 0)
                {
                    if (playerp.Elem == Pt.PHOT)
                    {
                        int random = Abs(sim.Random.Between(-1, 1)) * 3;
                        if (random == 0)
                        {
                            sim.KillPart(np);
                        }
                        else
                        {
                            parts[np].Vy = 0;
                            if ((((int) playerp.Pcomm) & (0x01 | 0x02)) != 0)
                                parts[np].Vx = (float) (((((((int) playerp.Pcomm) & 0x02) == 0x02) ? 1 : 0) - ((((int) playerp.Pcomm & 0x01) == 0x01) ? 1 : 0)) * random);
                            else
                                parts[np].Vx = (float) random;
                        }
                    }
                    else if (playerp.Elem == Pt.LIGH)
                    {
                        int angle;
                        int power = 100;
                        if (gvx != 0 || gvy != 0)
                            angle = ToInt(Atan2(mvx, mvy) * 180.0f / MathF.PI);
                        else
                            angle = sim.Random.Between(0, 359);
                        if ((((int) playerp.Pcomm) & 0x01) != 0)
                            angle += 180;
                        if (angle > 360)
                            angle -= 360;
                        if (angle < 0)
                            angle += 360;
                        parts[np].Tmp = angle;
                        parts[np].Life = sim.Random.Between(0, 1 + power / 15) + power / 7;
                        parts[np].Temp = (float) (parts[np].Life * power / 2.5);
                        parts[np].Tmp2 = 1;
                    }
                    else if (!playerp.Fan)
                    {
                        parts[np].Vx -= -mvy * (5 * (((((int) playerp.Pcomm) & 0x02) == 0x02) ? 1 : 0) - 5 * ((((int) playerp.Pcomm & 0x01) == 0x01) ? 1 : 0));
                        parts[np].Vy -= mvx * (5 * (((((int) playerp.Pcomm) & 0x02) == 0x02) ? 1 : 0) - 5 * ((((int) playerp.Pcomm & 0x01) == 0x01) ? 1 : 0));
                        parts[i].Vx -= (elements[(int) playerp.Elem].Weight * parts[np].Vx) / 1000;
                    }
                    playerp.Frames = 0;
                }
            }
        }

        // Simulation of joints
        SimJointLegacy(ref playerp.Legs[0], ref playerp.Legs[1], 5.0f);
        SimJointLegacy(ref playerp.Legs[2], ref playerp.Legs[3], 5.0f);

        Vec2f diff = playerp.Legs[0] - new Vec2f(parts[i].X, parts[i].Y);
        float d = (float) (36.0f / (Math.Pow(diff.X, 2) + Math.Pow(diff.Y, 2) + 36.0f) - 0.5f);
        parts[i].Vx -= diff.X * d;
        parts[i].Vy -= diff.Y * d;
        playerp.Legs[0] += diff * d;

        diff = playerp.Legs[2] - new Vec2f(parts[i].X, parts[i].Y);
        d = (float) (36.0f / (Math.Pow(diff.X, 2) + Math.Pow(diff.Y, 2) + 36.0f) - 0.5f);
        parts[i].Vx -= diff.X * d;
        parts[i].Vy -= diff.Y * d;
        playerp.Legs[2] += diff * d;

        for (int j = 1; j < 4; j += 2)
        {
            if (VecInBounds(playerp.Legs[j]) && sim.EvalMove(t, ToInt(playerp.Legs[j].X), ToInt(playerp.Legs[j].Y)) == 0)
                playerp.Legs[j] = playerp.Legsp[j];
        }

        // This makes stick man "pop" from obstacles
        for (int j = 1; j < 4; j += 2)
        {
            if (VecInBounds(playerp.Legs[j]) && sim.EvalMove(t, ToInt(playerp.Legs[j].X), ToInt(playerp.Legs[j].Y)) == 0)
            {
                var swap = playerp.Legs[j];
                playerp.Legs[j] = playerp.Legsp[j];
                playerp.Legsp[j] = swap;
            }
        }

        // Keeping legs distance
        for (int j = 0; j < 2; j++)
        {
            if ((Math.Pow(playerp.Legs[j].X - playerp.Legs[j + 2].X, 2) + Math.Pow(playerp.Legs[j].Y - playerp.Legs[j + 2].Y, 2)) < 16)
            {
                float tvx, tvy;
                tvx = -gvy;
                tvy = gvx;

                if (tvx != 0 || tvy != 0)
                {
                    float len = Hypot(tvx, tvy);
                    var tv = new Vec2f(0.2f * tvx / len, 0.2f * tvy / len);
                    playerp.Accs[j] -= tv;
                    playerp.Accs[j + 2] += tv;
                }
            }
        }

        // If feet touch something
        Stkm.InteractLegacy(sim, playerp, i, ToInt(playerp.Legs[1].X + 0.5), ToInt(playerp.Legs[1].Y + 0.5));
        Stkm.InteractLegacy(sim, playerp, i, ToInt(playerp.Legs[3].X + 0.5), ToInt(playerp.Legs[3].Y + 0.5));
        Stkm.InteractLegacy(sim, playerp, i, ToInt(playerp.Legs[1].X + 0.5), ToInt(playerp.Legs[1].Y));
        Stkm.InteractLegacy(sim, playerp, i, ToInt(playerp.Legs[3].X + 0.5), ToInt(playerp.Legs[3].Y));

        if (parts[i].Type == 0)
            return true;

        parts[i].Ctype = playerp.Elem;
        return false;
    }

    public static void InitLegs(PowderSimulation sim, Stickman playerp, int i)
    {
        float x, y;
        int xi, yi;

        xi = ToInt(sim.Parts[i].X + 0.5f);
        yi = ToInt(sim.Parts[i].Y + 0.5f);

        x = xi;
        y = yi;

        // Set default legs positions
        for (int j = 0; j < 4; j += 2)
        {
            float sign = j == 0 ? -1.0f : 1.0f;

            if ((sim.Parts[i].Flags & FlagOldstkm) != 0)
            {
                playerp.Legs[j] = new Vec2f(x + sign * 1, y + 6);
                playerp.Legsp[j] = new Vec2f(x + sign * 1, y + 6);

                playerp.Legs[j + 1] = new Vec2f(x + sign * 3, y + 12);
                playerp.Legsp[j + 1] = new Vec2f(x + sign * 3, y + 12);
            }
            else
            {
                playerp.Legs[j] = new Vec2f(x + sign * 2, y + 5);
                playerp.Legsp[j] = new Vec2f(x + sign * 2, y + 5);

                playerp.Legs[j + 1] = new Vec2f(x + sign * 3, y + 10);
                playerp.Legsp[j + 1] = new Vec2f(x + sign * 3, y + 10);
            }
        }

        // Default acceleration is zero
        for (int j = 0; j < 4; j++)
            playerp.Accs[j] = new Vec2f(0, 0);

        playerp.DownVec = new Vec2f(0, 1);

        playerp.Comm = 0;
        playerp.Pcomm = 0;
        playerp.Pdir = 1;
        playerp.Elem = Pt.DUST;
        playerp.Frames = 0;
        playerp.GaitState = 0;
        playerp.GaitTimer = 0;
        playerp.RocketBoots = false;
        playerp.Fan = false;
        playerp.Spwn = true;
        playerp.JumpAllowed = true;
        playerp.IsJumping = false;
        playerp.DashAllowed = false;
        playerp.SwimCounter = 0;
        playerp.IsSwimming = false;
        playerp.Legacy = (sim.Parts[i].Flags & FlagOldstkm) != 0;
    }

    public static void SetElement(PowderSimulation sim, Stickman playerp, int element)
    {
        var elements = sim.Elements;

        // This function is also used to set STKM's element with right-click selection where part id isn't available,
        // so we have to pass STKM's legacy state through a .legacy field in the playerst structure
        if (playerp.Legacy)
        { // Old STKM
            if ((element != Pt.STKM && element != Pt.STKM2 && element != Pt.FIGH) &&
                    (elements[element].Falldown != 0
                    || (elements[element].Properties & (Props.Gas | Props.Liquid | Props.Energy)) != 0
                    || element == Pt.LOLZ || element == Pt.LOVE))
            {
                if (!playerp.RocketBoots || element != Pt.PLSM)
                {
                    playerp.Elem = element;
                    playerp.Fan = false;
                }
            }
            if (element == Pt.TESC || element == Pt.LIGH)
            {
                playerp.Elem = Pt.LIGH;
                playerp.Fan = false;
            }
        }
        else
        { // New STKM
            bool goodElement = false;

            if (element != Pt.STKM && element != Pt.STKM2 && element != Pt.FIGH &&
                    (elements[element].Properties & (Props.Powder | Props.Gas | Props.Liquid | Props.Energy)) != 0)
            {
                if (playerp.RocketBoots && element == Pt.PLSM) // Ignore PLSM when in rocket boots
                    goodElement = false;
                else if (playerp.Elem == Pt.ARAY && element == Pt.EMBR) // Ignore EMBR in dash mode
                    goodElement = false;
                else
                    goodElement = true;
            }
            else if (element == Pt.TESC) // LIGH power is set from TESC only
            {
                element = Pt.LIGH;
                goodElement = true;
            }
            else if (element == Pt.ARAY || element == Pt.INVIS || element == Pt.ACEL || element == Pt.DCEL || element == Pt.SHLD1)
                goodElement = true;

            // Set elemental power
            if (goodElement)
            {
                playerp.Elem = element;
                playerp.Fan = false;
            }
        }
    }
}
