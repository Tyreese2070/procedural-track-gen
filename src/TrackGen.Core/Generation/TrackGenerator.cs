using System.Globalization;
using TrackGen.Core.Land;
using TrackGen.Core.Line;
using TrackGen.Core.Track;

namespace TrackGen.Core.Generation;

/// <summary>Creates circuits. The same seed and weights always give the same circuit.</summary>
public static class TrackGenerator
{
    /// <summary>Goes up whenever a change makes old seeds give different circuits.</summary>
    public const int Version = 1;

    private const int Candidates = 40;
    private const int MaxTries = 8000;

    /// <summary>
    /// Creates a circuit, or returns null if nothing fits. Some weights contradict each other, such as 20 corners in
    /// 3.5 km with long straights. The number of corners then moves towards what the length can hold.
    /// </summary>
    public static Circuit? Generate(string seed, TrackWeights weights, CancellationToken cancel = default)
    {
        var track = GenerateWithPlanningCar(seed, weights, cancel);
        if (track is not null)
        {
            TrackDetailer.AddDetails(track, shapeRoad: true);
        }

        return track;
    }

    /// <summary>The track as the browser version makes it, with lap times from the simple planning car.</summary>
    internal static Circuit? GenerateWithPlanningCar(string seed, TrackWeights weights, CancellationToken cancel)
    {
        weights = weights.Clamped();
        var decided = weights.Decided(seed);
        int corners = weights.Corners, comfortable = Maths.Round(weights.Length * 2.8);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var track = GenerateOnce(seed, decided with { Corners = corners }, cancel);
            if (track is not null)
            {
                track.Weights = weights;
                track.RelaxedCorners = corners == weights.Corners ? null : corners;
                return track;
            }

            if (corners == comfortable)
            {
                return null;
            }

            corners += Math.Sign(comfortable - corners);
        }

        return null;
    }

    internal static SeededRandom LayoutRandom(string seed, TrackWeights w) =>
        new(string.Create(CultureInfo.InvariantCulture, $"layout:{seed}:{w.Length}:{w.Corners}:{w.Speed}:{w.Straights}{(w.Feature == TrackFeature.None ? "" : $":{w.Feature}")}"));

    internal static List<Circuit> CollectCandidates(SeededRandom random, TrackWeights w, CancellationToken cancel)
    {
        var valid = new List<Circuit>();
        for (int tries = 1; tries <= MaxTries && valid.Count < Candidates; tries++)
        {
            cancel.ThrowIfCancellationRequested();
            var elements = LayoutComposer.Compose(random, w);
            if (elements is null || !LoopCloser.Close(elements))
            {
                continue;
            }

            double length = elements.Sum(e => e.Length);
            if (Math.Abs((length / 1000 / w.Length) - 1) <= 0.06 + (tries / 200000.0)
                && LayoutBuilder.Build(elements) is { } track)
            {
                valid.Add(track);
            }
        }

        return valid;
    }

    private static Circuit? GenerateOnce(string seed, TrackWeights w, CancellationToken cancel)
    {
        // Elevation is not part of this seed on purpose: that slider keeps the same basic layout, bent to suit the land.
        var random = LayoutRandom(seed, w);
        var best = PickBest(CollectCandidates(random, w, cancel), w, cancel);
        if (best is null)
        {
            return null;
        }

        // Site it, then let the layout adapt to the ground it sits on.
        double hilliness = w.Elevation / 100;
        var siteRandom = new SeededRandom("site:" + seed);
        var land = SitePlanner.ChooseSite(best, hilliness, siteRandom, cancel);
        best = SitePlanner.FollowLand(best, land, hilliness, siteRandom, cancel);

        // Random orientation. About one in four circuits runs anticlockwise.
        double rotation = random.Range(0, Math.PI * 2);
        land = Orient(best, land, rotation, random.Next() < 0.25 ? -1 : 1);

        SitePlanner.Apply(best, land, hilliness);
        LapSimulator.Run(best);
        best.Seed = seed;
        best.GeneratorVersion = Version;
        best.Name = $"Track {seed}";
        best.StartLine = best.StartStraight * 0.55;
        return best;
    }

    private static Circuit? PickBest(List<Circuit> candidates, TrackWeights w, CancellationToken cancel)
    {
        // Scores are worked out in parallel but compared in order, so the result never depends on timing.
        var scores = new double[candidates.Count];
        Parallel.For(0, candidates.Count, new ParallelOptions { CancellationToken = cancel }, i =>
        {
            LapSimulator.Run(candidates[i], linePasses: 3); // a rough racing line is enough to compare
            scores[i] = LayoutScorer.Score(candidates[i], w);
        });

        Circuit? best = null;
        double bestScore = double.NegativeInfinity;
        for (int i = 0; i < scores.Length; i++)
        {
            if (scores[i] > bestScore)
            {
                (bestScore, best) = (scores[i], candidates[i]);
            }
        }

        return best;
    }

    /// <summary>Centres, turns and optionally mirrors the circuit. Returns the land turned to match.</summary>
    private static LandShape Orient(
        Circuit track, LandShape land, double rotation, int flip)
    {
        double c = Math.Cos(rotation), s = Math.Sin(rotation), cx = track.X.Average(), cy = track.Y.Average();
        for (int i = 0; i < track.Count; i++)
        {
            double x = track.X[i] - cx, y = (track.Y[i] - cy) * flip;
            track.X[i] = (x * c) - (y * s);
            track.Y[i] = (x * s) + (y * c);
            track.Curvature[i] *= flip;
        }

        for (int i = 0; i < track.Corners.Count; i++)
        {
            track.Corners[i].Angle *= flip;
            track.Corners[i].Number = i + 1;
        }

        track.Direction = flip;
        track.UpdateNormals();
        return land with { Rotation = rotation, Flip = flip, CentreX = cx, CentreY = cy };
    }
}
