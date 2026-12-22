using TrackGen.Core.Generation;
using TrackGen.Core.Land;
using TrackGen.Core.Meshing;
using TrackGen.Core.Storage;
using TrackGen.Core.Track;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class DetailTests(ITestOutputHelper output)
{
    [Fact]
    public void DetailsFitOnManyTracks()
    {
        int pits = 0, early = 0, late = 0, walls = 0, samples = 0;
        double widest = 0, narrowest = 99, steepest = 0, runoff = 0;
        const int Tracks = 100;
        for (int i = 0; i < Tracks; i++)
        {
            var t = Generate(i);
            pits += t.Pit is null ? 0 : 1;
            early += t.Pit is { StartsBeforeLastCorner: true } ? 1 : 0;
            late += t.Pit is { EndsAfterFirstCorner: true } ? 1 : 0;
            foreach (var (side, sign, width) in new[] { (t.Right, 1, t.WidthRight), (t.Left, -1, t.WidthLeft) })
            {
                for (int k = 0; k < t.Count; k++)
                {
                    samples++;
                    (widest, narrowest) = (Math.Max(widest, width[k] * 2), Math.Min(narrowest, width[k] * 2));
                    runoff = Math.Max(runoff, side.Runoff[k]);
                    int next = (k + 1) % t.Count;
                    Assert.InRange(Math.Abs(width[next] - width[k]), 0, 0.2);
                    Assert.InRange(Math.Abs(t.Bank[next] - t.Bank[k]), 0, 0.02);
                    if (side.Wall[k] > TrackSide.NoWall)
                    {
                        continue;
                    }

                    walls++;
                    double outer = width[k] + side.Kerb[k] + (side.Runoff[k] > 0.3 ? side.Runoff[k] : 0);
                    Assert.True(side.Wall[k] > outer, $"Barrier inside the runoff at {k} on track {i}");
                    if (t.Pit is { } pit && pit.Side == sign && pit.At(k * t.Spacing) is { } lane)
                    {
                        Assert.True(side.Wall[k] > lane + PitLane.HalfWidth + 0.5, $"Barrier in the pit lane at {k} on track {i}");
                    }

                    // A barrier must never stand on another part of the lap.
                    double x = t.X[k] + (t.NormalX[k] * sign * side.Wall[k]), y = t.Y[k] + (t.NormalY[k] * sign * side.Wall[k]);
                    for (int j = 0; j < t.Count; j += 2)
                    {
                        double dx = t.X[j] - x, dy = t.Y[j] - y;
                        Assert.True((dx * dx) + (dy * dy) > 7.6 * 7.6, $"Barrier on the road at {k} on track {i}");
                    }
                }
            }

            steepest = Math.Max(steepest, t.Bank.Max(Math.Abs));
        }

        output.WriteLine($"{pits} of {Tracks} have pits, {early} start before the last corner, {late} end after the first, {walls * 100.0 / samples:F1}% walled, width {narrowest:F1}-{widest:F1} m, banking to {Math.Atan(steepest) * 57.3:F1} degrees, runoff to {runoff:F0} m");
        Assert.InRange(pits, 90, Tracks);
        Assert.InRange(narrowest, 12, 13.5);
        Assert.InRange(widest, 14.5, 15.1);
        Assert.InRange(Math.Atan(steepest) * 57.3, 2, 6);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("spa")]
    [InlineData("Crossover:1")]
    [InlineData("Crossover:2")]
    [InlineData("BankedCorner:1")]
    [InlineData("Corkscrew:1")]
    public void TheCarDrivesOnWhatIsDrawn(string seed)
    {
        var model = Model(seed);
        var surface = new TrackSurface(model);
        double worst = 0, jump = 0;
        string where = "";
        foreach (var mesh in model.Meshes.Where(m => m.Kind is MeshKind.Kerb or MeshKind.Runoff or MeshKind.Road || m.Name.StartsWith("GRASS")))
        {
            var used = mesh.Indices.ToHashSet();

            // Start on the right part of the lap, because two roads can pass over the same spot.
            int pieces = model.Meshes.Count(m => m.Kind == MeshKind.Road), piece = int.Parse(mesh.Name[^2..]), first = used.Count == 0 ? 0 : used.Min();
            int near = Enumerable.Range(piece * model.Track.Count / pieces, (model.Track.Count / pieces) + 1).Select(i => i % model.Track.Count)
                .MinBy(i => Maths.Hypot(model.Track.X[i] - mesh.Positions[first * 3], model.Track.Y[i] - mesh.Positions[(first * 3) + 1]));
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                if (!used.Contains(v))
                {
                    continue;
                }

                var found = surface.At(mesh.Positions[v * 3], mesh.Positions[(v * 3) + 1], ref near);
                double gap = Math.Abs(found.Height - mesh.Positions[(v * 3) + 2]);
                if (gap > worst)
                {
                    (worst, where) = (gap, $"{mesh.Name} at {found.Distance:F0} m, {found.PastEdge:F1} m past the edge");
                }
            }
        }

        // Rolling sideways off the road must never meet a step.
        for (double s = 0; s < model.Track.Length; s += 7)
        {
            var p = model.Curve.At(s);
            foreach (int side in new[] { 1, -1 })
            {
                double? last = null;
                int near = surface.Sample(s);
                double limit = Math.Min(surface.Wall(s, side).Offset, 45);
                for (double across = 5; across < limit; across += 0.1)
                {
                    double height = surface.At(p.X + (p.NormalX * across * side), p.Y + (p.NormalY * across * side), ref near).Height;
                    jump = Math.Max(jump, Math.Abs(height - (last ?? height)));
                    last = height;
                }
            }
        }

        output.WriteLine($"{seed}: drawn and driven differ by at most {worst * 100:F1} cm ({where}), largest step {jump * 100:F1} cm in 10 cm");
        Assert.InRange(worst, 0, 0.12);
        Assert.InRange(jump, 0, seed == "spa" ? 0.2 : 0.05); // La Source leaves almost no room on its inside
    }

    [Theory]
    [InlineData("1")]
    [InlineData("3")]
    [InlineData("spa")]
    [InlineData("Crossover:1")]
    [InlineData("Crossover:2")]
    public void BarriersCanNeverBePassed(string seed)
    {
        var model = Model(seed);
        var surface = new TrackSurface(model);
        int hits = 0, runs = 0;
        double stuck = 0, deepest = 0;
        for (double s = 20; s < model.Track.Length; s += model.Track.Length / 25)
        {
            foreach (double turn in new[] { -1.4, -0.7, -0.25, 0.25, 0.7, 1.4 })
            {
                var car = new Car(surface);
                car.Place(model.Curve, s);
                car.Launch(speed: 25 + (runs % 4 * 20), turn);
                runs++;
                bool hit = false;
                for (int i = 0; i < 240 * 4; i++)
                {
                    car.Step(new CarInput(0.8, 0, 0));
                    hit |= car.Feel.Scrape > 0;
                    var c = car.State;
                    Assert.True(double.IsFinite(c.X + c.Z + c.YawRate) && c.Speed < 110, "The car broke");
                    foreach (var w in car.Wheels)
                    {
                        deepest = Math.Max(deepest, Math.Abs(w.Offset) - surface.Wall(w.Distance, w.Offset > 0 ? 1 : -1).Offset);
                    }
                }

                hits += hit ? 1 : 0;

                // It must be possible to get away again, by backing off and turning.
                double x = car.State.X, y = car.State.Y;
                for (int i = 0; i < 240 * 4; i++)
                {
                    car.Step(new CarInput(0, 1, 0.5));
                }

                stuck += Math.Sqrt(Math.Pow(car.State.X - x, 2) + Math.Pow(car.State.Y - y, 2)) < 0.5 ? 1 : 0;
            }
        }

        output.WriteLine($"{seed}: {hits} of {runs} runs hit a barrier, furthest wheel {deepest:F2} m past it, stuck {stuck}");
        Assert.True(hits > runs / 3);
        Assert.InRange(deepest, -5, 0.3);
        Assert.InRange(stuck, 0, runs * 0.03);
    }

    [Fact]
    public void ScrapingAlongABarrierOnlySlowsTheCar()
    {
        var model = Model("1");
        var surface = new TrackSurface(model);
        var car = new Car(surface);
        car.Place(model.Curve, model.Track.StartLine);
        car.Launch(60, -model.Track.Pit!.Side * 0.12);
        double before = 0, after = 0;
        for (int i = 0; i < 240 * 3; i++)
        {
            before = car.Feel.Scrape == 0 && after == 0 ? car.State.Speed : before;
            car.Step(new CarInput(0.3, 0, 0));
            after = car.Feel.Scrape > 0.5 ? car.State.Speed : after;
        }

        output.WriteLine($"Shallow hit: {before * 3.6:F0} to {after * 3.6:F0} km/h");
        Assert.InRange(after, before * 0.5, before);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    [InlineData("drive")]
    public void ThePitLaneCanBeDriven(string seed)
    {
        var model = Model(seed);
        var pit = model.Track.Pit!;
        var surface = new TrackSurface(model);
        var car = new Car(surface);
        car.Place(model.Curve, pit.Start - 40 + model.Track.Length);
        double fastest = 0, time = 0;
        bool limited = false;
        int outside = 0;
        double Gone() => (car.Distance - pit.Start + model.Track.Length) % model.Track.Length;
        while (Gone() > 100)
        {
            Follow(12);
        }

        while (Gone() < pit.End - pit.Start - 1 && time < 120)
        {
            Follow(car.Distance > pit.From && car.Distance < pit.To ? 30 : 13);
            limited |= car.Limiter;
            outside += car.Wheels.All(w => !w.OnRoad) ? 1 : 0;
            Assert.Equal(0, car.Feel.Scrape);
            if (car.Distance > pit.From + 60 && car.Distance < pit.To - 5)
            {
                fastest = Math.Max(fastest, car.State.Speed);
            }
        }

        output.WriteLine($"{seed}: pit lane in {time:F0} s, fastest {fastest * 3.6:F0} km/h, side {pit.Side}, before the last corner {pit.StartsBeforeLastCorner}, after the first {pit.EndsAfterFirstCorner}");
        Assert.True(limited);
        Assert.Equal(0, outside);
        Assert.InRange(time, 5, 110);
        Assert.InRange(fastest * 3.6, 70, 82);

        void Follow(double speed)
        {
            double at = car.Distance + 8 + (car.State.Speed * 0.3);
            var p = model.Curve.At(at);
            double across = (pit.At(at % model.Track.Length) ?? 3.5) * pit.Side;
            double dx = p.X + (p.NormalX * across) - car.State.X, dy = p.Y + (p.NormalY * across) - car.State.Y;
            double right = (dy * Math.Cos(car.State.Heading)) - (dx * Math.Sin(car.State.Heading));
            double angle = Math.Atan(2 * Car.Wheelbase * right / ((dx * dx) + (dy * dy)));
            car.Step(new CarInput(Math.Clamp((speed - car.State.Speed) * 0.3, 0, 0.6), 0, car.StickFor(angle)));
            time += Car.StepTime;
        }
    }

    [Fact]
    public void GravelSlowsMuchMoreThanTarmacAndLetsYouOut()
    {
        double gravel = SurfaceData.Drag(SurfaceKind.Gravel, 40), grass = SurfaceData.Drag(SurfaceKind.Grass, 40), tarmac = SurfaceData.Drag(SurfaceKind.Tarmac, 40);
        Assert.True(gravel > 2 * grass && grass > 5 * tarmac);

        var model = Model("4");
        var side = model.Track.Right.Runoff.Max() > model.Track.Left.Runoff.Max() ? model.Track.Right : model.Track.Left;
        int sign = side == model.Track.Right ? 1 : -1;
        int at = Enumerable.Range(0, model.Track.Count).Where(i => side.Tarmac[i] == 0).MaxBy(i => side.Runoff[i]);
        double[] width = sign > 0 ? model.Track.WidthRight : model.Track.WidthLeft;
        var car = new Car(new TrackSurface(model));
        car.Place(model.Curve, at * model.Track.Spacing, sign * (width[at] + side.Kerb[at] + 2 + (side.Runoff[at] / 2)));
        Assert.All(car.Wheels, w => Assert.Equal(SurfaceKind.Gravel, w.Kind));
        for (int i = 0; i < 240 * 2; i++)
        {
            car.Step(new CarInput(1, 0, 0));
        }

        output.WriteLine($"Pulling away in gravel: {car.State.Speed * 3.6:F0} km/h after 2 s");
        Assert.InRange(car.State.Speed * 3.6, 3, 50);
    }

    [Fact]
    public void SavedTracksKeepTheirDetails()
    {
        var track = Generate(5);
        var back = TrackFile.FromJson(TrackFile.ToJson(track));
        Assert.Equal(track.Bank, back.Bank);
        Assert.Equal(track.Pit, back.Pit);
        Assert.Equal(track.Right.All, back.Right.All);
        Assert.Equal(track.Left.All, back.Left.All);
        Assert.Equal(track.LapTime, back.LapTime, 6);

        // A file from before tracks had details gets them on opening.
        string old = System.Text.RegularExpressions.Regex.Replace(TrackFile.ToJson(track), ",\"detail\":.*$", "}").Replace("\"format\":2", "\"format\":1");
        var upgraded = TrackFile.FromJson(old);
        Assert.NotNull(upgraded.Pit);
        Assert.Contains(upgraded.Right.Kerb, k => k > 1);
    }

    private static Circuit Generate(int i) => TrackGenerator.Generate(
        $"d{i}", new TrackWeights(3.5 + (i % 8 * 0.5), 9 + (i % 12), i * 7 % 101, i * 13 % 101, i * 29 % 101), TestContext.Current.CancellationToken)!;

    private static TrackModel Model(string seed)
    {
        Circuit track;
        if (seed == "spa")
        {
            string file = ReferenceData.PathTo("spa.json");
            Assert.SkipUnless(File.Exists(file), "Spa data is optional");
            track = SurveyedCircuit.Load(File.ReadAllText(file));
        }
        else
        {
            // "Crossover:1" is seed 1 with that feature.
            string[] parts = seed.Split(':');
            var weights = parts.Length < 2 ? new TrackWeights() : new TrackWeights(Feature: Enum.Parse<TrackFeature>(parts[0]));
            track = TrackGenerator.Generate(parts[^1], weights, TestContext.Current.CancellationToken)!;
        }

        return TrackMeshBuilder.Build(track, TestContext.Current.CancellationToken);
    }
}
