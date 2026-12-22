using TrackGen.Core.Track;

namespace TrackGen.Core.Generation;

/// <summary>Rates how interesting a layout is and how well it fits the weights. Higher is better.</summary>
internal static class LayoutScorer
{
    public static double Score(Circuit track, TrackWeights w)
    {
        int[] bands = [0, 0, 0];
        foreach (var c in track.Corners)
        {
            double kmh = c.MinSpeed * 3.6;
            bands[kmh < 125 ? 0 : kmh < 210 ? 1 : 2]++;
        }

        double variety = 0;
        foreach (int band in bands.Where(b => b > 0))
        {
            double share = (double)band / track.Corners.Count;
            variety -= share * Math.Log(share);
        }

        variety /= Math.Log(3);

        double area = 0, loop = 0;
        for (int i = 0; i < track.Count; i++)
        {
            int j = (i + 1) % track.Count;
            double piece = ((track.X[i] * track.Y[j]) - (track.X[j] * track.Y[i])) / 2;
            area += piece;
            loop += track.Crossing is { } c && i * track.Spacing > c.First && i * track.Spacing < c.Second ? piece : 0;
        }

        area = Math.Abs(area - loop) + Math.Abs(loop); // the two loops of a figure of eight turn opposite ways

        double roundness = 4 * Math.PI * Math.Abs(area) / (track.Length * track.Length); // 1 is a plain circle
        double width = track.X.Max() - track.X.Min(), height = track.Y.Max() - track.Y.Min();
        double aspect = Math.Max(width, height) / Math.Min(width, height);
        double spots = Maths.Mix(2, 5, w.Straights / 100), targetKmh = Maths.Mix(190, 250, w.Speed / 100);

        return (2.5 * Math.Min(track.OvertakingSpots, spots) / spots)
            + (1.5 * variety)
            - (4 * Math.Max(0, Math.Abs(roundness - 0.36) - 0.1))
            - (0.8 * Math.Max(0, aspect - 2.1))
            - (Math.Abs((track.AverageSpeed * 3.6) - targetKmh) / 20)
            - (Math.Abs(track.LongestStraight - w.LongestStraightTarget) / 180)
            - (Math.Abs((track.Length / 1000) - w.Length) * 3)
            - (Math.Abs(track.Corners.Count - w.Corners) * 0.3);
    }
}
