using TrackGen.Core.Track;

namespace TrackGen.Core.Generation;

/// <summary>Strings corner modules and straights into a lap. The result does not close up yet.</summary>
internal static class LayoutComposer
{
    public static List<LayoutElement>? Compose(SeededRandom r, TrackWeights w)
    {
        double fast = w.Speed / 100;
        var names = new List<CornerModule>();
        var modules = new List<List<LayoutElement>>();
        int count = 0;

        CornerModule Draw((CornerModule Module, double Odds)[] odds)
        {
            var list = new List<(CornerModule Module, double Odds)>(odds.Length);
            double total = 0;
            foreach (var option in odds)
            {
                int? limit = CornerLibrary.Limit(option.Module);
                bool repeated = names.Count > 0 && names[^1] == option.Module && limit is not null;
                if (!repeated && names.Count(n => n == option.Module) < (limit ?? 9))
                {
                    list.Add(option);
                    total += option.Odds;
                }
            }

            double x = r.Next() * total;
            foreach (var (module, weight) in list)
            {
                x -= weight;
                if (x <= 0)
                {
                    return module;
                }
            }

            return list[0].Module;
        }

        void Add(CornerModule name)
        {
            var module = CornerLibrary.Build(name, r);
            foreach (var e in module.Where(e => e.Kind == ElementKind.Corner))
            {
                count++;
                if (name is not (CornerModule.Hairpin or CornerModule.Chicane))
                {
                    e.Radius *= Maths.Mix(0.85, 1.15, fast);
                }
            }

            names.Add(name);
            modules.Add(module);
        }

        Add(Draw(CornerLibrary.FirstOdds(fast)));
        CornerModule? special = w.Feature switch
        {
            TrackFeature.BankedCorner => CornerModule.Banked,
            TrackFeature.Corkscrew => CornerModule.Corkscrew,
            TrackFeature.LongCorner => CornerModule.LongCorner,
            _ => null,
        };
        int specialPlace = special is null ? -1 : r.Int(2, 4);
        while (count < w.Corners - 1 || names.Count < specialPlace)
        {
            Add(special is { } module && names.Count == specialPlace - 1 ? module : Draw(CornerLibrary.MiddleOdds(fast)));
        }

        Add(w.Feature == TrackFeature.OpeningCorner ? CornerModule.Opening : Draw(CornerLibrary.LastOdds(fast)));
        if (Math.Abs(count - w.Corners) > 1)
        {
            return null;
        }

        int[]? signs = ChooseDirections(r, modules, w.Feature == TrackFeature.Crossover);
        if (signs is null)
        {
            return null;
        }

        // Long straights go in front of braking corners, so they create overtaking spots.
        var slots = new List<int>();
        for (int i = 1; i < names.Count; i++)
        {
            if (CornerLibrary.IsBraking(names[i]) || names[i - 1] == CornerModule.Compression)
            {
                slots.Add(i);
            }
        }

        r.Shuffle(slots);
        int longCount = Math.Min(slots.Count, Maths.Round(Maths.Mix(0.4, 2.6, w.Straights / 100)));

        // Share out the straight metres left once the corners are paid for.
        double cornerMetres = 0;
        foreach (var e in modules.SelectMany(m => m))
        {
            cornerMetres += e.Length;
        }

        double main = w.LongestStraightTarget * r.Range(0.9, 1.1); // the signature straight; any others are shorter
        double start = Math.Max(580, main * r.Range(0.6, 0.95));
        var longs = new List<(int Slot, double Length)>();
        for (int i = 0; i < longCount; i++)
        {
            longs.Add((slots[i], i > 0 ? main * r.Range(0.6, 0.8) : main));
        }

        double Left()
        {
            double used = 0;
            foreach (var l in longs)
            {
                used += l.Length;
            }

            return ((w.Length * 1000) - cornerMetres - start - used) / Math.Max(1, names.Count - 1 - longs.Count);
        }

        while (Left() < 90 && longs.Count > 1)
        {
            longs.RemoveAt(longs.Count - 1);
        }

        if (Left() < 90)
        {
            start = 580;
        }

        double link = Left();
        if (link < 45 || link > 520)
        {
            return null;
        }

        var elements = new List<LayoutElement> { LayoutElement.Straight(start, 560, start * 1.15) };
        for (int i = 0; i < modules.Count; i++)
        {
            if (i > 0)
            {
                int at = longs.FindIndex(l => l.Slot == i);
                if (at >= 0)
                {
                    double length = longs[at].Length;
                    AddNaturalStraight(elements, r, length, length * 0.8, length * 1.2);
                }
                else
                {
                    double length = link * r.Range(0.5, 1.5);
                    AddNaturalStraight(elements, r, length, Math.Min(length, 45), (length * 1.6) + 40);
                }
            }

            foreach (var e in modules[i])
            {
                if (e.Kind == ElementKind.Corner)
                {
                    e.Angle *= signs[i];
                    e.OriginalAngle = e.Angle;
                    e.Module = names[i];
                }

                elements.Add(e);
            }
        }

        return elements;
    }

    /// <summary>
    /// Picks left or right per module so the lap turns through about one full circle, or not at all for a figure of eight.
    /// </summary>
    private static int[]? ChooseDirections(SeededRandom r, List<List<LayoutElement>> modules, bool figureOfEight)
    {
        double wanted = figureOfEight ? 0 : 2 * Math.PI, odds = figureOfEight ? 0.5 : 0.66;
        double[] net = [.. modules.Select(m => m.Aggregate(0.0, (sum, e) => sum + e.Angle))];
        for (int attempt = 0; attempt < 30; attempt++)
        {
            var signs = new int[net.Length];
            double total = 0;
            for (int j = 0; j < net.Length; j++)
            {
                signs[j] = j == 0 || r.Next() < odds ? 1 : -1;
                total += signs[j] * net[j];
            }

            if (Math.Abs(total - wanted) < 45 * Maths.Degree)
            {
                return signs;
            }
        }

        return null;
    }

    /// <summary>Real straights are rarely ruler-straight, so longer ones get gentle bends.</summary>
    private static void AddNaturalStraight(List<LayoutElement> target, SeededRandom r, double length, double min, double max)
    {
        int bends = length < 170 ? 0
            : length < 380 ? (r.Next() < 0.75 ? 1 : 0)
            : length < 800 ? r.Int(1, 2)
            : r.Int(2, 3);
        if (bends == 0)
        {
            target.Add(LayoutElement.Straight(length, min, max));
            return;
        }

        var cuts = new double[bends + 1];
        double sum = 0;
        for (int i = 0; i < cuts.Length; i++)
        {
            cuts[i] = r.Range(0.4, 1);
            sum += cuts[i];
        }

        var bendLengths = new double[bends];
        double bendTotal = 0;
        for (int i = 0; i < bends; i++)
        {
            bendLengths[i] = Math.Min(r.Range(90, 240), 0.6 * length / bends);
            bendTotal += bendLengths[i];
        }

        double rest = length - bendTotal;
        int side = r.Next() < 0.5 ? -1 : 1;
        for (int i = 0; i < cuts.Length; i++)
        {
            double l = rest * cuts[i] / sum;
            target.Add(LayoutElement.Straight(l, Math.Max(8, l * min / length), l * max / length));
            if (i < bends)
            {
                target.Add(LayoutElement.Bend(side * Math.Min(r.Range(3, 12), bendLengths[i] / 9), bendLengths[i]));
                if (r.Next() < 0.7)
                {
                    side = -side;
                }
            }
        }
    }
}
