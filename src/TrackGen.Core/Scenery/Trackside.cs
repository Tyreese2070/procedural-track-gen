using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Track;

namespace TrackGen.Core.Scenery;

/// <summary>
/// Everything built beside the track: fences, boards, marshal posts, gantries, stands, pits, paddock and service roads.
/// The same track always gets the same ones, and none of it changes how the track drives.
/// </summary>
public sealed partial class Trackside
{
    public const int Adverts = 8;
    public const int Teams = 10;

    // Metres behind the barrier.
    private const double PostGap = 1;
    private const double StandGap = 9;

    private readonly Circuit _track;
    private readonly TrackCurve _curve;
    private readonly CrossSection _beside;
    private readonly Plot _plot;
    private readonly List<Prop> _props = [];
    private readonly List<MeshData> _meshes = [];
    private readonly List<(double X, double Y, double Radius)> _clear = [];
    private readonly bool[][] _fenced;

    private Trackside(Circuit track, TrackCurve curve, GroundModel ground, CrossSection beside)
    {
        (_track, _curve, _beside) = (track, curve, beside);
        _plot = new Plot(track, curve, ground, beside);
        _fenced = [new bool[track.Count], new bool[track.Count]];
    }

    public IReadOnlyList<Prop> Props => _props;

    /// <summary>Fences, service roads and the paddock.</summary>
    public IReadOnlyList<MeshData> Meshes => _meshes;

    /// <summary>Where the garages stand along the lap. They take the place of the barrier.</summary>
    internal (double From, double To, int Side)? Garages { get; private set; }

    /// <summary>Circles where nothing may grow.</summary>
    internal IReadOnlyList<(double X, double Y, double Radius)> Clear => _clear;

    /// <summary>The side facing the pits, or the outside of the lap when there are none.</summary>
    private int Opposite => _track.Pit is { } pit ? -pit.Side : -_track.Direction;

    public static Trackside Create(
        Circuit track, TrackCurve curve, GroundModel ground, CrossSection beside, CancellationToken cancel = default)
    {
        var all = new Trackside(track, curve, ground, beside);
        Action[] steps =
        [
            all.AddPits, all.AddGantry, all.AddStands, all.AddMarshals, all.AddBrakeBoards,
            all.AddAdverts, all.AddBridge, all.AddFences, all.AddServiceRoad, all.AddCity,
        ];
        foreach (var step in steps)
        {
            cancel.ThrowIfCancellationRequested();
            step();
        }

        foreach (var prop in all._props.Where(p => p.Kind != PropKind.Building))
        {
            all.KeepTreesOff(prop);
        }

        return all;
    }

    private double Wall(double s, int side) => _curve.Read((side > 0 ? _track.Right : _track.Left).Wall, s);

    private bool HasWall(double s, int side) => Wall(s, side) < TrackSide.NoWall / 2;

    private bool BesidePits(double s, int side) => _track.Pit is { } pit && pit.Side == side && Within(s, pit.Start - 20, pit.End + 20);

    /// <summary>True on either road close to where the lap passes over itself.</summary>
    private bool BesideBridge(double s, double beyond) => _track.Bridge is { } b
        && (Within(s, b.Upper - _track.Crossing!.HalfSpan - beyond, b.Upper + _track.Crossing.HalfSpan + beyond) || Within(s, b.Lower - 22 - beyond, b.Lower + 22 + beyond));

    private bool Within(double s, double from, double to)
    {
        double past = (s - from) % _track.Length;
        return (past < 0 ? past + _track.Length : past) <= to - from;
    }

    /// <summary>An object beside the road with its back turned away from it.</summary>
    private Prop Facing(PropKind kind, double s, int side, double offset, double z, int variant = 0)
    {
        var p = _curve.At(s);
        return new Prop(kind, p.X + (p.NormalX * side * offset), p.Y + (p.NormalY * side * offset), z, p.NormalX * side, p.NormalY * side)
        {
            Slope = side * p.Grade,
            Variant = variant,
        };
    }

    /// <summary>An object that looks at the cars coming towards it.</summary>
    private Prop Oncoming(PropKind kind, double s, double across, double z, int variant = 0)
    {
        var p = _curve.At(s);
        return new Prop(kind, p.X + (p.NormalX * across), p.Y + (p.NormalY * across), z, p.TangentX, p.TangentY) { Variant = variant };
    }

    private double Foot(double s, int side, double offset)
    {
        var p = _curve.At(s);
        return _beside.HeightBeyond(p, s, side, offset - (side > 0 ? p.WidthRight : p.WidthLeft));
    }

    private void Place(in Prop prop)
    {
        _plot.Take(prop);
        _props.Add(prop);
    }

    /// <summary>The start lights hang from a gantry a little way past the line, where the front row can see them.</summary>
    private void AddGantry()
    {
        double s = _track.StartLine + 14;
        if (AddCrossing(s, variant: 0) is { } under)
        {
            _props.Add(Oncoming(PropKind.StartLights, s, 0, under));
        }
    }

    /// <summary>A bridge with an advert over the longest straight away from the start.</summary>
    private void AddBridge()
    {
        double from = 0, longest = 0;
        for (int i = 0; i + 1 < _track.Corners.Count; i++)
        {
            double length = _track.Corners[i + 1].Start - _track.Corners[i].End;
            if (length > longest)
            {
                (from, longest) = (_track.Corners[i].End, length);
            }
        }

        // Never where the lap itself crosses overhead.
        double[] parts = [0.45, 0.3, 0.6, 0.2, 0.75];
        double place = parts.Select(f => from + (longest * f)).FirstOrDefault(s => !BesideBridge(s, 45), -1);
        if (longest > 300 && place >= 0)
        {
            AddCrossing(place, variant: 3);
        }
    }

    /// <summary>Two uprights and a span across the whole track. Gives the height of its underside, or null if it does not fit.</summary>
    private double? AddCrossing(double s, int variant)
    {
        double Upright(int side) => _track.Pit is { } pit && pit.Side == side && pit.Limited(s)
            ? pit.Offset - PitLane.WallGap + 0.17
            : Wall(s, side) + 0.75;
        double right = Upright(1), left = Upright(-1);
        if (right > 32 || left > 32)
        {
            return null;
        }

        var p = _curve.At(s);
        double under = p.Z + (Math.Abs(p.Bank) * 8) + 6;
        var posts = new List<Prop>();
        foreach (int side in (int[])[1, -1])
        {
            double offset = side > 0 ? right : left, foot = Foot(s, side, offset) - 0.6;
            posts.Add(Oncoming(PropKind.Upright, s, side * offset, foot) with { ScaleZ = under + 1 - foot });
        }

        if (posts.Exists(post => !_plot.IsEmpty(post.X, post.Y, 0.5)))
        {
            return null;
        }

        posts.ForEach(post => Place(post));
        _props.Add(Oncoming(PropKind.Span, s, (right - left) / 2, under) with { ScaleX = right + left + 0.6 });
        _props.Add(Oncoming(PropKind.BridgeSign, s, 0, under, variant));
        return under;
    }

    /// <summary>Stands opposite the pits and on the outside of the corners with the most action.</summary>
    private void AddStands()
    {
        const int Most = 5;
        TryStand(_track.StartLine - 45, Opposite, 10);
        TryStand(_track.StartLine + 50, Opposite, 10);
        int built = 0;
        foreach (var corner in _track.Corners.OrderByDescending(c => c.ApproachSpeed - c.MinSpeed + (c.OvertakingSpot ? 20 : 0)))
        {
            int side = -Math.Sign(corner.Angle);
            double[] spots = [corner.Start - 20, corner.Start + 10, corner.Start - 60, corner.End + 30, corner.End + 70];
            if (built < Most && (spots.Any(s => TryStand(s, side, 7)) || spots.Any(s => TryStand(s, side, 4))))
            {
                built++;
            }
        }
    }

    private bool TryStand(double s, int side, int size)
    {
        if (BesidePits(s, side) || BesideBridge(s, 25) || !HasWall(s, side))
        {
            return false;
        }

        for (double back = StandGap; back < 24; back += 3)
        {
            var middle = Facing(PropKind.Grandstand, s, side, Wall(s, side) + back, 0) with { Slope = 0 };
            Prop[] stand = [.. Enumerable.Range(0, size).Select(i =>
            {
                var (x, y) = middle.At((i - ((size - 1) / 2.0)) * PropModels.StandWidth, 0);
                return middle with { X = x, Y = y, Variant = i };
            })];

            // One level for the whole stand, so its rows line up.
            double z = stand.Max(p => _plot.Height(p.X, p.Y)) + 0.1;
            stand = [.. stand.Select(p => p with { Z = z })];
            if (!stand.All(p => _plot.Fits(p, StandGap - 1, 4)))
            {
                continue;
            }

            foreach (var p in stand)
            {
                Place(p);

                // Nothing may grow in front of the seats.
                for (double d = 0; d < 40; d += 5)
                {
                    var (x, y) = p.At(0, -d);
                    _clear.Add((x, y, 6));
                }
            }

            double half = (size * PropModels.StandWidth / 2) + 15;
            Fence(s - half, s + half, side);
            return true;
        }

        return false;
    }

    /// <summary>A post with a light panel before every corner, and more along the straights.</summary>
    private void AddMarshals()
    {
        const double Furthest = 420;
        var corners = _track.Corners;
        var spots = corners.Select(c => (S: c.Start - 25, Side: -Math.Sign(c.Angle))).ToList();
        for (int i = 0; i < corners.Count; i++)
        {
            double from = spots[i].S, gap = (i + 1 < corners.Count ? spots[i + 1].S : spots[0].S + _track.Length) - from;
            int parts = (int)Math.Ceiling(gap / Furthest);
            for (int k = 1; k < parts; k++)
            {
                spots.Add((from + (k * gap / parts), spots[i].Side));
            }
        }

        var used = new List<double>();
        foreach (var (s, preferred) in spots.Where(p => HasWall(p.S, p.Side) && !BesideBridge(p.S, 12)))
        {
            if (used.Exists(u => Within(s, u - 110, u + 110)))
            {
                continue;
            }

            foreach (int side in (int[])[preferred, -preferred])
            {
                double offset = Wall(s, side) + PostGap;
                var post = Facing(PropKind.MarshalPost, s, side, offset, _plot.Top(s, side, offset + 0.8)) with { Slope = 0 };
                if (BesidePits(s, side) || !_plot.Fits(post, 0.3, 2.5))
                {
                    continue;
                }

                Place(post);
                double before = s - 3, panel = Wall(before, side) + 1.1;
                _props.Add(Oncoming(PropKind.FlagPanel, before, side * panel, _plot.Top(before, side, panel)));
                used.Add(s);
                break;
            }
        }
    }

    /// <summary>Boards at 150, 100 and 50 metres before the corners that need hard braking.</summary>
    private void AddBrakeBoards()
    {
        foreach (var corner in _track.Corners.Where(c => c.ApproachSpeed - c.MinSpeed > 24))
        {
            // Outside the corner, unless the barrier there is much further away on the way in.
            int outside = -Math.Sign(corner.Angle);
            double Far(int side) => ((double[])[150, 100, 50]).Max(d => BesidePits(corner.Start - d, side) ? 1000 : Wall(corner.Start - d, side));
            int side = Far(outside) < Far(-outside) + 8 ? outside : -outside;
            for (int i = 0; i < 3; i++)
            {
                double s = corner.Start - 150 + (i * 50), offset = Wall(s, side) + 1.05;
                bool turning = _track.Corners.Any(c => c != corner && Within(s, c.Start, c.End));
                if (!turning && !BesideBridge(s, 4) && !BesidePits(s, side) && HasWall(s, side))
                {
                    _props.Add(Oncoming(PropKind.BrakeBoard, s, side * offset, Foot(s, side, offset), i));
                }
            }
        }
    }

    /// <summary>Boards on top of the barriers, where cars and cameras look: outside the corners and along the start.</summary>
    private void AddAdverts()
    {
        const double Pitch = PropModels.BoardWidth + 0.25, Half = PropModels.BoardWidth / 2;
        var used = new List<(double X, double Y)>();
        for (int i = 0; i < 24; i++)
        {
            TryBoard(_track.StartLine - 80 + (i * Pitch), Opposite, i / 3);
        }

        foreach (var corner in _track.Corners)
        {
            int side = -Math.Sign(corner.Angle), count = (int)Math.Clamp((corner.End - corner.Start + 40) / Pitch, 3, 9);
            for (int i = 0; i < count; i++)
            {
                TryBoard(corner.Start + 5 + (i * Pitch), side, corner.Number * 5);
            }
        }

        void TryBoard(double s, int side, int advert)
        {
            if (BesideBridge(s, 6) || BesidePits(s, side) || !HasWall(s - Half, side) || !HasWall(s + Half, side))
            {
                return;
            }

            // Turned to follow the barrier, which can lean in or out along the lap.
            var (a, b) = (OnWall(s - Half, side), OnWall(s + Half, side));
            double dx = b.X - a.X, dy = b.Y - a.Y, size = Maths.Hypot(dx, dy), x = (a.X + b.X) / 2, y = (a.Y + b.Y) / 2;
            if (used.Exists(u => Maths.Hypot(u.X - x, u.Y - y) < Pitch - 0.4))
            {
                return;
            }

            used.Add((x, y));

            // A straight board on a curved barrier would stick out over the track in the middle, so move it back that far.
            double backX = -dy / size * side, backY = dx / size * side, back = 0;
            for (double d = -Half + 0.5; d < Half; d += 0.5)
            {
                var w = OnWall(s + d, side);
                back = Math.Max(back, ((w.X - x) * backX) + ((w.Y - y) * backY));
            }

            _props.Add(new Prop(PropKind.AdBoard, x + (backX * back), y + (backY * back), ((a.Z + b.Z) / 2) + 1.02, backX, backY)
            {
                Slope = side * (b.Z - a.Z) / size,
                Variant = advert % Adverts,
            });
        }
    }

    private (double X, double Y, double Z) OnWall(double s, int side)
    {
        var p = _curve.At(s);
        double offset = Wall(s, side) + 0.06;
        return (p.X + (p.NormalX * side * offset), p.Y + (p.NormalY * side * offset), Foot(s, side, offset));
    }

    private void KeepTreesOff(in Prop prop)
    {
        var (width, depth) = Prop.Size(prop.Kind);
        for (double x = -width / 2; x <= width / 2; x += Math.Clamp(width / 2, 0.2, 4))
        {
            for (double y = 0; y <= depth; y += Math.Clamp(depth, 0.1, 4))
            {
                var (east, south) = prop.At(x, y);
                _clear.Add((east, south, 6));
            }
        }
    }
}
