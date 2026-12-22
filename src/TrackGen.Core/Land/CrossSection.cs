using TrackGen.Core.Track;

namespace TrackGen.Core.Land;

/// <summary>What a wheel can stand on.</summary>
public enum SurfaceKind
{
    Road,
    Kerb,
    Grass,
    Gravel,

    /// <summary>Tarmac runoff outside the track limits.</summary>
    Tarmac,
    PitLane,
}

/// <summary>
/// The shape of everything beside the road: kerbs, runoff, pit lane and verge. The 3D pieces and the car both use this,
/// so what is drawn is what is driven on.
/// </summary>
public sealed class CrossSection
{
    internal const double VergeWidth = 12;

    // Land under the road and its edges sits this much lower, so it can never poke through.
    private const double Tuck = 0.5;
    private const double VergeDrop = 0.7;
    private const double BridgeEdge = 1.7;
    private const double BridgeEnd = 5; // the bank still has the height of the road this far beyond the bridge

    private readonly Circuit _track;
    private readonly TrackCurve _curve;
    private readonly GroundModel _ground;
    private readonly double[] _reachRight;
    private readonly double[] _reachLeft;
    private readonly double[] _wantRight;
    private readonly double[] _wantLeft;

    public CrossSection(Circuit track, TrackCurve curve, GroundModel ground)
    {
        (_track, _curve, _ground) = (track, curve, ground);
        (_wantRight, _reachRight) = Reaches(track.Right, 1);
        (_wantLeft, _reachLeft) = Reaches(track.Left, -1);
    }

    private TrackSide Side(int side) => side > 0 ? _track.Right : _track.Left;

    /// <summary>How far from the road edge the shaped ground is drawn, before the open land takes over.</summary>
    public double Reach(double distance, int side) => Math.Max(0.2, _curve.Read(side > 0 ? _reachRight : _reachLeft, distance));

    /// <summary>Kerb width, start of the runoff and end of the runoff, all from the road edge.</summary>
    public (double Kerb, double From, double To, bool Tarmac) Zones(double distance, int side)
    {
        var s = Side(side);
        double kerb = _curve.Read(s.Kerb, distance), runoff = _curve.Read(s.Runoff, distance);
        bool tarmac = _curve.Read(s.Tarmac, distance) > 0.5;
        if (_track.OnBridge(distance, BridgeEnd))
        {
            return (0, 0, BridgeEdge, true);
        }

        double from = kerb + (tarmac ? 0 : TrackSide.GravelGap);
        return (kerb < 0.15 ? 0 : kerb, from, runoff > 0.3 ? from + runoff : from, tarmac);
    }

    /// <summary>What lies some way beyond the road edge.</summary>
    /// <param name="distance">Distance along the lap.</param>
    /// <param name="side">1 for the driver's right, -1 for the left.</param>
    /// <param name="past">Metres beyond the road edge.</param>
    /// <param name="offset">Metres from the centreline, always positive.</param>
    public SurfaceKind KindAt(double distance, int side, double past, double offset)
    {
        if (past <= 0)
        {
            return SurfaceKind.Road;
        }

        if (_track.Pit is { } pit && pit.Side == side && pit.At(distance) is { } lane
            && offset > lane - PitLane.HalfWidth && (offset < lane + PitLane.HalfWidth || pit.HasGarage(distance)))
        {
            return SurfaceKind.PitLane;
        }

        var (kerb, from, to, tarmac) = Zones(distance, side);
        return past < kerb ? SurfaceKind.Kerb
            : past >= from && past < to ? (tarmac ? SurfaceKind.Tarmac : SurfaceKind.Gravel)
            : SurfaceKind.Grass;
    }

    /// <summary>Height a wheel stands at, some way beyond the road edge.</summary>
    /// <param name="p">The centreline at this distance along the lap.</param>
    /// <param name="distance">Distance along the lap.</param>
    /// <param name="side">1 for the driver's right, -1 for the left.</param>
    /// <param name="past">Metres beyond the road edge.</param>
    public double HeightBeyond(in TrackPoint p, double distance, int side, double past)
    {
        if (_track.OnBridge(distance, BridgeEnd))
        {
            return p.HeightAcross(side * ((side > 0 ? p.WidthRight : p.WidthLeft) + past));
        }

        var (plane, land) = Around(p, side, past);
        double open = land - TuckDepth(past, Math.Max(VergeWidth, _curve.Read(side > 0 ? _wantRight : _wantLeft, distance)));
        double reach = Reach(distance, side);
        double height = past < reach ? Math.Max(Blend(plane, land, past, Outer(p, distance, side, past, reach)), open) : open;
        return Maths.Mix(plane, height, Maths.SmoothStep(past / 1.5)) + KerbRise(distance, side, past);
    }

    /// <summary>
    /// Height of the drawn ground beyond the road edge. It ends just below the open land, so the two always meet.
    /// </summary>
    internal double DrawnHeight(in TrackPoint p, double distance, int side, double past, double reach)
    {
        if (_track.OnBridge(distance, BridgeEnd))
        {
            return p.HeightAcross(side * ((side > 0 ? p.WidthRight : p.WidthLeft) + past));
        }

        var (plane, land) = Around(p, side, past);
        return Blend(plane, land, past, Outer(p, distance, side, past, reach)) + KerbRise(distance, side, past);
    }

    /// <summary>0 as far out as the runoff or pit lane goes, then rising to 1 where the open land takes over.</summary>
    private double Outer(in TrackPoint p, double distance, int side, double past, double reach)
    {
        double used = Zones(distance, side).To;
        if (_track.Pit is { } pit && pit.Side == side && pit.At(distance) is { } lane)
        {
            used = Math.Max(used, lane + PitLane.HalfWidth - (side > 0 ? p.WidthRight : p.WidthLeft));
        }

        used = Math.Min(used, reach * 0.8);
        return Math.Clamp((past - used) / (reach - used), 0, 1);
    }

    private static double Blend(double plane, double land, double past, double part)
    {
        double outer = part * part * part * part;
        return Maths.Mix(plane, land - (outer * (Tuck + VergeDrop)), Math.Max(outer, Maths.SmoothStep(past / 4)));
    }

    /// <summary>The road carried on in line, and the land at the same spot.</summary>
    private (double Plane, double Land) Around(in TrackPoint p, int side, double past)
    {
        double half = side > 0 ? p.WidthRight : p.WidthLeft, across = side * (half + past);
        return (p.Z - (p.Bank * side * (half + Math.Min(past, 3))), _ground.Height(p.X + (p.NormalX * across), p.Y + (p.NormalY * across)));
    }

    /// <summary>Kerbs rise away from the road, then drop at the back.</summary>
    private double KerbRise(double distance, int side, double past)
    {
        double kerb = Zones(distance, side).Kerb, part = kerb > 0 ? past / kerb : 1;
        return part is > 0 and < 1 ? _curve.Read(Side(side).KerbHeight, distance) * Math.Min(part / 0.7, (1 - part) / 0.3) : 0;
    }

    /// <summary>How far the open land is lowered to hide it under the shaped ground.</summary>
    internal double TuckAt(int sample, double offset)
    {
        double half = offset > 0 ? _track.WidthRight[sample] : _track.WidthLeft[sample];
        return TuckDepth(Math.Abs(offset) - half, (offset > 0 ? _wantRight : _wantLeft)[sample]);
    }

    private static double TuckDepth(double past, double reach) => Tuck * (1 - Maths.SmoothStep((past - (reach - 11)) / 11));

    private (double[] Wanted, double[] Reach) Reaches(TrackSide side, int sign)
    {
        int n = _track.Count;
        double[] wanted = new double[n], reach = new double[n];
        for (int i = 0; i < n; i++)
        {
            double half = sign > 0 ? _track.WidthRight[i] : _track.WidthLeft[i];
            double lane = _track.Pit is { } pit && pit.Side == sign ? pit.At(i * _track.Spacing) ?? 0 : 0;
            wanted[i] = VergeWidth + Math.Max(
                side.Kerb[i] + (side.Runoff[i] > 0 ? side.Runoff[i] + TrackSide.GravelGap : 0),
                lane > 0 ? Math.Max(0, lane + PitLane.HalfWidth - half) : 0);
            if (_track.Bridge is { } bridge)
            {
                // Nothing but the deck itself beside a road on a bridge, and little on the bank that leads up to it.
                double gone = Math.Abs((i * _track.Spacing) - bridge.Upper) - _track.Crossing!.HalfSpan - BridgeEnd - 1;
                double most = gone < 0 ? BridgeEdge : BridgeEdge + (gone * 1.2);
                wanted[i] = Math.Min(wanted[i], Math.Max(6, most));
                reach[i] = most;
            }
            else
            {
                reach[i] = double.PositiveInfinity;
            }

            double bend = _curve.TightestBend(i * _track.Spacing, sign);
            reach[i] = Math.Min(reach[i], bend > 0 ? Math.Clamp((0.85 / bend) - half, 0.2, wanted[i]) : wanted[i]); // never fold inside a hairpin
        }

        // Take the smallest nearby, so blending between samples never reaches too far.
        double[] least = [.. reach.Select((_, i) => Enumerable.Range(i - 2, 5).Min(j => reach[Maths.Wrap(j, n)]))];
        return (wanted, least);
    }
}
