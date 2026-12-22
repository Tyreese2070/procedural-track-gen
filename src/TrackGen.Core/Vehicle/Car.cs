using TrackGen.Core.Land;
using TrackGen.Core.Track;

namespace TrackGen.Core.Vehicle;

/// <summary>What the driver asks for. Throttle and brake run from 0 to 1, steering from -1 (left) to 1 (right).</summary>
public readonly record struct CarInput(double Throttle, double Brake, double Steer);

/// <summary>Everything that changes while driving. Metres, radians and seconds.</summary>
public struct CarState
{
    public double X, Y, Z;

    /// <summary>Direction the nose points: 0 is east, and it grows as the car turns right.</summary>
    public double Heading;

    public double Forward, Sideways, Up, YawRate;

    /// <summary>Nose-up and right-side-down tilt.</summary>
    public double Pitch, Roll;

    public double Steer, Throttle, Brake, Revs;

    /// <summary>1 to 8, or -1 for reverse.</summary>
    public int Gear;

    public double ForwardAcceleration, SideAcceleration;

    public readonly double Speed => Maths.Hypot(Forward, Sideways);
}

/// <summary>What the driver would feel through the seat and pedals. Each runs from 0 to 1, except the two slips.</summary>
/// <param name="BrakeSlip">How far the brakes ask for more than the tyres can give.</param>
/// <param name="WheelSpin">The same for the throttle.</param>
/// <param name="CorneringUse">Share of the front tyres' cornering grip in use.</param>
/// <param name="FrontSlip">Slip of the front tyres, where 1 is the angle with the most grip and more is sliding.</param>
/// <param name="RearSlip">The same at the back.</param>
/// <param name="OffRoad">Share of wheels on grass or gravel.</param>
/// <param name="KerbLeft">How rough the kerb under the left wheels is.</param>
/// <param name="KerbRight">The same on the right.</param>
/// <param name="Scrape">How hard the car is rubbing along a barrier.</param>
/// <param name="Bump">Sharpness of a jolt from the ground.</param>
public readonly record struct CarFeel(double BrakeSlip, double WheelSpin, double CorneringUse, double FrontSlip, double RearSlip, double OffRoad, double Bump,
    double KerbLeft = 0, double KerbRight = 0, double Scrape = 0);

/// <summary>
/// A first, simple F1-like car. Four tyres share the car's weight and downforce, and cornering always gets grip
/// before braking or accelerating does. That makes it forgiving, like having strong ABS and traction control.
/// </summary>
public sealed class Car(TrackSurface surface)
{
    public const double StepTime = 1.0 / 240;
    public const double Wheelbase = 3.6;
    public const double MaxRevs = 12000;
    public const int Gears = 8;

    private const double Mass = 800;
    private const double NoseToMiddle = Wheelbase * 0.54; // centre of gravity to front axle
    private const double TailToMiddle = Wheelbase - NoseToMiddle;
    private const double HalfTrack = 0.8;
    private const double GravityHeight = 0.3;
    private const double Inertia = 1150;

    // Balance: a little more bite at the front in slow corners, and a rear that holds on slightly better at speed.
    private const double SlowFrontGrip = 0.08;
    private const double RearGrip = 1.1;

    // The most cornering grip the rear tyres give up when driving hard, which helps the car turn on the throttle.
    private const double ThrottleRotation = 0.12;

    private const double PeakSlip = 0.105;
    private const double FullLock = 0.5;
    // Tyres brake slightly less well than they corner, and put power down a little less well again.
    private const double BrakeGrip = 0.9;
    private const double DriveGrip = 0.78;
    private const double ShiftTime = 0.05;
    private const double StabilityHelp = 14;
    private const double SwingDamping = 8;
    private const double SpringRate = 1000;
    private const double DamperRate = 45;

    // Speed in m/s at the rev limit in each gear.
    private static readonly double[] GearSpeed = [25, 36, 46, 56, 66, 76, 86, 97];

    // Share of full power at 0, 1000, 2000... revs.
    private static readonly double[] PowerCurve = [0.05, 0.1, 0.18, 0.27, 0.36, 0.47, 0.58, 0.7, 0.82, 0.92, 0.98, 1, 0.97];

    // Space between the wheel centres and a barrier when the bodywork touches it.
    private const double BodyMargin = 0.55;
    private const double WallFriction = 0.3;

    private readonly int[] _near = [-1, -1, -1, -1];
    private double _shifting;
    private SurfacePoint _middle;
    private CarState _state;

    public CarState State => _state;

    public CarFeel Feel { get; private set; }

    /// <summary>True while the pit lane speed limiter is holding the car back.</summary>
    public bool Limiter { get; private set; }

    /// <summary>What is under each wheel: front left, front right, rear left, rear right.</summary>
    public SurfacePoint[] Wheels { get; } = new SurfacePoint[4];

    /// <summary>Where the middle of the car is on the lap.</summary>
    public double Distance => surface.At(_state.X, _state.Y, ref _near[0]).Distance;

    /// <summary>Stick position that asks for a steering angle: the reverse of what the car does with the stick.</summary>
    public double StickFor(double angle)
    {
        double share = Math.Min(1, Math.Abs(angle) / SteerLimit(Math.Sign(angle)));
        return Math.Sign(angle) * Math.Pow(share, 1 / StickCurve);
    }

    /// <summary>Puts the car down, standing still and facing along the lap.</summary>
    public void Place(TrackCurve curve, double distance, double offset = 0)
    {
        var p = curve.At(distance);
        _state = new CarState
        {
            X = p.X + (p.NormalX * offset),
            Y = p.Y + (p.NormalY * offset),
            Z = p.Z,
            Heading = Math.Atan2(p.TangentY, p.TangentX),
            Pitch = Math.Atan(p.Grade),
            Gear = 1,
        };
        Array.Fill(_near, surface.Sample(distance)); // known, because two roads can pass over the same spot
        _shifting = 0;
        Feel = default;
        ReadSurface();
    }

    /// <summary>Turns the car and sets it moving, for tests.</summary>
    internal void Launch(double speed, double turn)
    {
        _state.Heading += turn;
        _state.Forward = speed;
    }

    /// <summary>Moves the car on by one fixed step.</summary>
    public void Step(CarInput input)
    {
        const double dt = StepTime;
        ref var c = ref _state;
        c.Throttle = Math.Clamp(input.Throttle, 0, 1);
        c.Brake = Math.Clamp(input.Brake, 0, 1);

        // The wheel turns quickly but not instantly.
        double wanted = SteerAngle(Math.Clamp(input.Steer, -1, 1));
        double rate = Math.Max(0.25, SteerLimit(Math.Sign(input.Steer)) * Maths.Mix(5, 8, Slowness(c.Speed))) * dt;
        c.Steer += Math.Clamp(wanted - c.Steer, -rate, rate);

        ReadSurface();
        double hit = MeetBarriers(ref c);
        Span<double> kerbs = stackalloc double[4];
        for (int i = 0; i < 4; i++)
        {
            kerbs[i] = Wheels[i].Kind == SurfaceKind.Kerb ? surface.KerbHeight(Wheels[i].Distance, Wheels[i].Offset > 0) : 0;
        }

        double height = Wheels.Average(w => w.Height);
        double slopeForward = (Wheels[0].Height + Wheels[1].Height - Wheels[2].Height - Wheels[3].Height) / (2 * Wheelbase);
        double slopeRight = (Wheels[1].Height + Wheels[3].Height - Wheels[0].Height - Wheels[2].Height) / (4 * HalfTrack);
        double groundRise = (slopeForward * c.Forward) + (slopeRight * c.Sideways);

        // One spring for the whole car: crests make it light, dips press it down.
        double v2 = (c.Forward * c.Forward) + (c.Sideways * c.Sideways), push = CarData.Downforce * v2;
        double support = Math.Max(0, Maths.Gravity + push + (SpringRate * (height - c.Z)) + (DamperRate * (groundRise - c.Up)));
        c.Up += (support - Maths.Gravity - push) * dt;

        // Downforce adds load without adding weight to shift, so the shift is measured against the whole load.
        double pressing = Math.Max(support, 5);
        double frontShare = (TailToMiddle - (GravityHeight * c.ForwardAcceleration / pressing)) / Wheelbase;
        frontShare = Math.Clamp(frontShare, 0.2, 0.75);
        double leanRight = Math.Clamp(-GravityHeight * c.SideAcceleration / (2 * HalfTrack * pressing), -0.4, 0.4);

        double slow = Slowness(Math.Sqrt(v2));
        double friction = CarData.Friction(support), frontGrip = friction * (1 + (SlowFrontGrip * slow)), rearGrip = friction * RearGrip;
        var (drive, reversing) = Engine(ref c, dt);
        double braking = reversing ? 0 : c.Brake * CarData.BrakePower;
        Limiter = Wheels.All(w => w.Kind == SurfaceKind.PitLane) && surface.Pit!.Limited(Wheels[0].Distance);
        if (Limiter && c.Forward > PitLane.SpeedLimit)
        {
            (drive, braking) = (Math.Min(drive, 0), Math.Max(braking, 12));
        }

        double forward = 0, sideways = 0, turning = 0;
        double brakeOver = 0, driveOver = 0, frontUse = 0, frontSlip = 0, rearSlip = 0;
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2, right = i % 2 == 1;
            double along = front ? NoseToMiddle : -TailToMiddle, across = right ? HalfTrack : -HalfTrack;
            double share = (front ? frontShare : 1 - frontShare) * (right ? 0.5 + leanRight : 0.5 - leanRight);
            double load = support * share, grip = load * (front ? frontGrip : rearGrip) * SurfaceData.Grip(Wheels[i].Kind, kerbs[i]);

            // Movement of the tyre in the direction it points.
            double angle = front ? c.Steer : 0, cos = Math.Cos(angle), sin = Math.Sin(angle);
            double vx = c.Forward - (across * c.YawRate), vy = c.Sideways + (along * c.YawRate);
            double roll = (vx * cos) + (vy * sin), slide = (vy * cos) - (vx * sin);
            double slip = Math.Atan(slide / Math.Max(Math.Abs(roll), 5));
            double side = -grip * TyreCurve(slip * (front ? 1 : 1.1));

            if (!front && drive > 0)
            {
                side *= 1 - (ThrottleRotation * Math.Min(1, drive / 2 / Math.Max(grip, 0.1)));
            }

            double push2 = front ? 0 : drive / 2;
            double stop = (braking * share) + (SurfaceData.Drag(Wheels[i].Kind, Math.Sqrt(v2)) * share);
            push2 -= Math.Sign(roll) * Math.Min(stop, Math.Abs(roll) / dt * share);
            double spare = Math.Sqrt(Math.Max(0, (grip * grip) - (side * side)));
            spare = Math.Min(spare, grip * (push2 > 0 ? DriveGrip : BrakeGrip));
            double over = Math.Abs(push2) > spare ? 1 - (spare / Math.Abs(push2)) : 0;
            (brakeOver, driveOver) = push2 < 0 ? (brakeOver + (over * share), driveOver) : (brakeOver, driveOver + (over / 2));
            double slipShare = Math.Abs(slip) * (front ? 1 : 1.1) / PeakSlip / 2;
            (frontSlip, rearSlip) = front ? (frontSlip + slipShare, rearSlip) : (frontSlip, rearSlip + slipShare);
            frontUse += front ? Math.Abs(side) / Math.Max(grip, 0.1) / 2 : 0;
            push2 = Math.Clamp(push2, -spare, spare);

            double fx = (push2 * cos) - (side * sin), fy = (push2 * sin) + (side * cos);
            forward += fx;
            sideways += fy;
            turning += (along * fy) - (across * fx);
        }

        double speed = Math.Sqrt(v2);
        double settleFeel = 1 - Math.Exp(-dt * 120);
        double Follow(double now, double wanted) => now + ((wanted - now) * settleFeel);
        Feel = new CarFeel(
            Follow(Feel.BrakeSlip, c.Brake > 0.05 && !reversing ? brakeOver : 0),
            Follow(Feel.WheelSpin, driveOver),
            Follow(Feel.CorneringUse, speed > 4 ? frontUse : 0),
            Follow(Feel.FrontSlip, speed > 4 ? frontSlip : 0),
            Follow(Feel.RearSlip, speed > 4 ? rearSlip : 0),
            Wheels.Count(w => w.Kind is SurfaceKind.Grass or SurfaceKind.Gravel) / 4.0,
            Math.Max(Math.Clamp((Math.Abs(support - push - Maths.Gravity) - 12) / 40, 0, 1), hit),
            Math.Clamp(Math.Max(kerbs[0], kerbs[2]) / 0.09, 0, 1),
            Math.Clamp(Math.Max(kerbs[1], kerbs[3]) / 0.09, 0, 1),
            Follow(Feel.Scrape, hit > 0 ? 1 : 0));

        // At speed, resist the nose swinging faster than the car's path is bending. This stops twitches and wobbles
        // without changing how hard the car can corner.
        turning -= SwingDamping * (1 - slow) * (c.YawRate - (c.SideAcceleration / Math.Max(speed, 15)));

        // Stability help: once the rear tyres slide, turn the car back towards where it is being steered.
        double rearAngle = Math.Abs(Math.Atan2(c.Sideways - (TailToMiddle * c.YawRate), Math.Max(Math.Abs(c.Forward), 5)));
        double steered = Math.Clamp(c.Forward * Math.Tan(c.Steer) / Wheelbase, -1, 1) * Math.Min(1, CarData.Cornering(speed) / Math.Max(speed, 1));
        turning += StabilityHelp * Maths.SmoothStep((rearAngle - (0.6 * PeakSlip)) / PeakSlip) * (steered - c.YawRate);

        forward -= CarData.Drag * speed * c.Forward;
        sideways -= CarData.Drag * speed * c.Sideways;

        // Weight transfer follows what the tyres do, with a short delay.
        double settle = 1 - Math.Exp(-dt * 12);
        c.ForwardAcceleration += (forward - c.ForwardAcceleration) * settle;
        c.SideAcceleration += (sideways - c.SideAcceleration) * settle;

        forward -= Maths.Gravity * slopeForward;
        sideways -= Maths.Gravity * slopeRight;
        double oldForward = c.Forward;
        c.Forward += (forward + (c.Sideways * c.YawRate)) * dt;
        c.Sideways += (sideways - (oldForward * c.YawRate)) * dt;
        c.YawRate += turning * Mass / Inertia * dt;
        if (c.Throttle == 0 && !reversing && Math.Abs(c.Forward) < 0.3 && c.Brake > 0)
        {
            (c.Forward, c.Sideways, c.YawRate) = (0, 0, 0); // hold still on a slope
        }

        double ch = Math.Cos(c.Heading), sh = Math.Sin(c.Heading);
        c.X += ((c.Forward * ch) - (c.Sideways * sh)) * dt;
        c.Y += ((c.Forward * sh) + (c.Sideways * ch)) * dt;
        c.Z += c.Up * dt;
        c.Heading += c.YawRate * dt;

        double follow = 1 - Math.Exp(-dt * 25);
        c.Pitch += (Math.Atan(slopeForward) + (c.ForwardAcceleration * 0.0004) - c.Pitch) * follow;
        c.Roll += (-Math.Atan(slopeRight) - (c.SideAcceleration * 0.0005) - c.Roll) * follow;
    }

    /// <summary>
    /// How much the stick's middle is softened. Fast corners need tiny steering angles, so without this a quarter of
    /// the stick would already use most of the grip.
    /// </summary>
    private double StickCurve => Maths.Mix(1.5, 1, Slowness(_state.Speed));

    /// <summary>1 up to about 55 km/h, fading to 0 by about 215 km/h.</summary>
    private static double Slowness(double speed) => 1 - Maths.SmoothStep((speed - 15) / 45);

    /// <summary>Share of full sideways grip at a slip angle. Peaks at about 7 degrees, then fades gently.</summary>
    private static double TyreCurve(double slip) => Math.Sin(1.5 * Math.Atan(Math.Sqrt(3) * slip / PeakSlip));

    /// <summary>Largest useful steering angle to one side. More than this would only scrub the front tyres.</summary>
    private double SteerLimit(int side)
    {
        double v = Math.Max(_state.Speed, 1), slow = Slowness(v);
        double turn = Wheelbase * CarData.Cornering(v) / (v * v);

        // Allow more when steering into a slide to catch it, but never to make it worse.
        double sliding = Math.Atan2(_state.Sideways, Math.Max(Math.Abs(_state.Forward), 5)) * side;
        return Math.Min(FullLock, turn + Maths.Mix(0.03, 0.06, slow) + Math.Max(0, sliding));
    }

    private double SteerAngle(double stick) =>
        Math.Sign(stick) * Math.Pow(Math.Abs(stick), StickCurve) * SteerLimit(Math.Sign(stick));

    /// <summary>Picks gears and returns the push at the rear wheels, per kilogram of car.</summary>
    private (double Drive, bool Reversing) Engine(ref CarState c, double dt)
    {
        bool reversing = c.Brake > 0.1 && c.Throttle < 0.05 && c.Forward < 0.3 && c.Gear <= 1 && (c.Gear == -1 || c.Speed < 0.3);
        if (reversing)
        {
            c.Gear = -1;
            c.Revs = Math.Clamp(Math.Abs(c.Forward) / GearSpeed[0] * MaxRevs, 4000, MaxRevs);
            return (c.Forward > -8 ? -5 * c.Brake : 0, true);
        }

        c.Gear = Math.Max(c.Gear, 1);
        double v = Math.Max(0, c.Forward);
        _shifting = Math.Max(0, _shifting - dt);
        if (_shifting == 0)
        {
            if (c.Gear < Gears && v > GearSpeed[c.Gear - 1] * 0.975)
            {
                (c.Gear, _shifting) = (c.Gear + 1, ShiftTime);
            }
            else if (c.Gear > 1 && v < GearSpeed[c.Gear - 2] * 0.82)
            {
                c.Gear--;
            }
        }

        c.Revs = Math.Clamp(v / GearSpeed[c.Gear - 1] * MaxRevs, c.Throttle > 0 ? 6000 : 4000, MaxRevs);
        if (_shifting > 0)
        {
            return (0, false);
        }

        if (c.Throttle == 0)
        {
            return (-Math.Min(1.5, v), false); // engine braking
        }

        double k = Math.Min(c.Revs / 1000, 11.999);
        double power = CarData.Power * Maths.Mix(PowerCurve[(int)k], PowerCurve[(int)k + 1], k - (int)k);
        return (c.Throttle * power / (c.Revs / MaxRevs * GearSpeed[c.Gear - 1]), false);
    }

    /// <summary>
    /// Keeps the car inside the barriers. It slides along them, losing some speed, and a hit off-centre turns it.
    /// Returns how hard it hit, from 0 to 1.
    /// </summary>
    private double MeetBarriers(ref CarState c)
    {
        double hardest = 0, pushX = 0, pushY = 0, deepest = 0;
        double ch = Math.Cos(c.Heading), sh = Math.Sin(c.Heading);
        for (int i = 0; i < 4; i++)
        {
            var w = Wheels[i];
            if (w.PastEdge < 1)
            {
                continue;
            }

            int side = w.Offset > 0 ? 1 : -1;
            var (wall, slope) = surface.Wall(w.Distance, side);
            double depth = Math.Abs(w.Offset) + BodyMargin - wall, outward = side;
            if (surface.Pit is { } pit && pit.Side == side && pit.Limited(w.Distance))
            {
                // The pit wall can be met from either side.
                double centre = Math.Abs(_middle.Offset), pitWall = pit.Offset - PitLane.WallGap, gap = Math.Abs(w.Offset) - pitWall;
                bool inPit = centre > pitWall;
                double into = inPit ? BodyMargin - gap : gap + BodyMargin;
                if (into > 0)
                {
                    (depth, outward, slope) = (into, inPit ? -side : side, 0);
                }
            }

            if (depth <= 0)
            {
                continue;
            }

            // Direction straight into the barrier.
            var (ax, ay) = surface.Along(w.Distance);
            double nx = (-ay * outward) - (ax * slope), ny = (ax * outward) - (ay * slope), size = Maths.Hypot(nx, ny);
            (nx, ny) = (nx / size, ny / size);
            if (depth > deepest)
            {
                (deepest, pushX, pushY) = (depth, nx, ny);
            }

            // Speed of this corner of the car into and along the barrier.
            double along = i < 2 ? NoseToMiddle : -TailToMiddle, across = i % 2 == 1 ? HalfTrack : -HalfTrack;
            double rx = (along * ch) - (across * sh), ry = (along * sh) + (across * ch);
            double vx = (c.Forward * ch) - (c.Sideways * sh) - (c.YawRate * ry), vy = (c.Forward * sh) + (c.Sideways * ch) + (c.YawRate * rx);
            double inward = (vx * nx) + (vy * ny);
            if (inward <= 0)
            {
                continue;
            }

            double tx = -ny, ty = nx, sliding = (vx * tx) + (vy * ty), arm = (rx * ny) - (ry * nx), sideArm = (rx * ty) - (ry * tx);
            double stop = -1.1 * inward / ((1 / Mass) + (arm * arm / Inertia));
            double rub = Math.Min(WallFriction * -stop, Math.Abs(sliding) / ((1 / Mass) + (sideArm * sideArm / Inertia))) * -Math.Sign(sliding);
            double jx = (nx * stop) + (tx * rub), jy = (ny * stop) + (ty * rub);
            c.Forward += ((jx * ch) + (jy * sh)) / Mass;
            c.Sideways += ((jy * ch) - (jx * sh)) / Mass;
            c.YawRate += ((rx * jy) - (ry * jx)) / Inertia;
            hardest = Math.Max(hardest, Math.Clamp(inward / 8, 0.05, 1));
        }

        c.X -= pushX * deepest;
        c.Y -= pushY * deepest;
        return hardest;
    }

    private void ReadSurface()
    {
        double ch = Math.Cos(_state.Heading), sh = Math.Sin(_state.Heading);
        for (int i = 0; i < 4; i++)
        {
            double along = i < 2 ? NoseToMiddle : -TailToMiddle, across = i % 2 == 1 ? HalfTrack : -HalfTrack;
            Wheels[i] = surface.At(
                _state.X + (along * ch) - (across * sh), _state.Y + (along * sh) + (across * ch), ref _near[i]);
        }

        if (Wheels.Any(w => w.PastEdge > 1))
        {
            _middle = surface.At(_state.X, _state.Y, ref _near[0]);
        }
    }
}
