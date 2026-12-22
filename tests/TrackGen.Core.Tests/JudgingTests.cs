using TrackGen.Core.Generation;
using TrackGen.Core.Judging;
using TrackGen.Core.Meshing;
using TrackGen.Core.Vehicle;

namespace TrackGen.Core.Tests;

public class JudgingTests(ITestOutputHelper output)
{
    private static TrackModel Model(TestTrack t) =>
        TrackMeshBuilder.Build(TrackGenerator.Generate(t.Seed, t.Weights, TestContext.Current.CancellationToken)!, TestContext.Current.CancellationToken);

    /// <summary>Drives for a while. The tamper step can change what the driver does.</summary>
    private static List<RecordedLap> Drive(TrackModel model, LapRecorder recorder, double seconds, Func<double, CarInput, CarInput>? tamper = null)
    {
        var (car, driver) = (new Car(new TrackSurface(model)), new AutoDriver(model.Track, model.Curve));
        var timer = new LapTimer(model.Track.Length, model.Track.StartLine);
        var laps = new List<RecordedLap>();
        recorder.LapDone += laps.Add;
        car.Place(model.Curve, model.Track.StartLine - 8);
        for (double t = 0; t < seconds; t += Car.StepTime)
        {
            var input = driver.Drive(car);
            car.Step(tamper?.Invoke(t, input) ?? input);
            bool off = car.Wheels.All(w => !w.OnRoad);
            timer.Update(car.Distance, off, Car.StepTime);
            recorder.Step(car, timer, off);
        }

        return laps;
    }

    [Fact]
    public void EveryTestTrackCanBeMadeAndLapped()
    {
        Assert.Equal(12, TrackTest.Tracks.Count);
        foreach (var t in TrackTest.Tracks)
        {
            var model = Model(t);
            var c = model.Track;
            var laps = Drive(model, new LapRecorder(c), c.LapTime * 1.35);
            output.WriteLine($"{t.Number} {c.Name}: {c.Length:F0} m, {c.Corners.Count} corners, relaxed {c.RelaxedCorners}, est {c.LapTime:F1}, driver {(laps.Count > 0 ? laps[0].Time : 0):F1}, straight {c.LongestStraight:F0}, height {c.HeightChange:F0}, incidents {string.Join(",", laps.SelectMany(l => l.Incidents).Select(i => $"{i.Kind} T{i.Corner}"))}");
            Assert.Contains(laps, l => l.Finished);
        }
    }

    [Fact]
    public void LapsAreWrittenDownInFull()
    {
        var model = Model(TrackTest.Tracks[1]);
        var laps = Drive(model, new LapRecorder(model.Track), model.Track.LapTime * 2.5);

        Assert.True(laps.Count >= 2);
        Assert.True(laps[0].FromRest);
        Assert.False(laps[1].FromRest);
        foreach (var lap in laps)
        {
            Assert.True(lap is { Finished: true, Valid: true });
            Assert.InRange(lap.Trace.Speed.Length, (model.Track.Length / 10) - 2, (model.Track.Length / 10) + 2);
            Assert.Equal(lap.Trace.Time.Order(), lap.Trace.Time);
            Assert.InRange(lap.Time - lap.Trace.Time[^1], 0, 1);
            Assert.Equal(lap.Time, lap.Sectors.Sum(), 6);
        }
    }

    [Fact]
    public void LeavingTheTrackIsNotedWithItsPlace()
    {
        var model = Model(TrackTest.Tracks[1]);
        var recorder = new LapRecorder(model.Track);
        var laps = Drive(model, recorder, 45, (t, input) => t is > 14 and < 17 ? new CarInput(1, 0, 1) : input);
        recorder.GiveUp();

        var lap = Assert.Single(laps);
        Assert.False(lap.Finished || lap.Valid);
        var off = lap.Incidents.First(i => i.Kind == IncidentKind.TrackLimits);
        Assert.InRange(off.Corner, 1, model.Track.Corners.Count);
        Assert.True(off is { Seconds: > 0, Distance: > 100, Speed: > 20 });
        Assert.Equal(IncidentKind.GaveUp, lap.Incidents[^1].Kind);
    }

    [Fact]
    public void AShortAttemptIsNotKept()
    {
        var model = Model(TrackTest.Tracks[1]);
        var recorder = new LapRecorder(model.Track);
        var laps = Drive(model, recorder, 4);
        recorder.GiveUp();
        Assert.Empty(laps);
    }

    [Fact]
    public void CornersAreFoundByPlace()
    {
        var track = Model(TrackTest.Tracks[0]).Track;
        var recorder = new LapRecorder(track);
        foreach (var c in track.Corners)
        {
            Assert.Equal(c.Number, recorder.CornerNear(((c.Start + c.End) / 2) - track.StartLine));
        }
    }

    [Fact]
    public void ResultsAreKeptAndDamageIsNotOverwritten()
    {
        string place = Path.Combine(Path.GetTempPath(), $"trackgen-{Guid.NewGuid():N}");
        try
        {
            var folder = new TestFolder(place);
            var model = Model(TrackTest.Tracks[1]);
            folder.KeepTrack(2, model.Track);
            var lap = new RecordedLap(true, true, false, 80.5, [20, 30, 30.5], [new(IncidentKind.Spin, 50, 1, 90, 0.4, -1)], new([0], [200], [1], [0], [0], [0.5], [7]));
            var first = folder.Load()[1] with { Expected = Expected.From(model.Track), Laps = [lap] };
            string? failed = null;
            folder.Save(first, p => failed = p);
            var second = first with { Marks = [new(true, 400, 3, 180)], Rating = new(4, true, ["Great flow"], 3, null, "nice \"one\"") };
            folder.Save(second, p => failed = p);
            folder.Finish();

            Assert.Null(failed);
            var back = folder.Load();
            Assert.Equal(TrackTest.Tracks.Count, back.Length);
            Assert.Equal(second.ToJson(), back[1].ToJson());
            Assert.Equal((1, 80.5, 0), (back[1].CleanLaps, back[1].BestTime, back[1].TrackLimits));
            Assert.Null(back[0].Rating);
            Assert.NotNull(folder.SavedTrack(2));
            Assert.Null(folder.SavedTrack(3));

            string file = Path.Combine(folder.Folder, "02.json");
            File.WriteAllText(file, "broken");
            Assert.Empty(folder.Load()[1].Laps);
            Assert.True(File.Exists(file + ".damaged"));
        }
        finally
        {
            Directory.Delete(place, recursive: true);
        }
    }
}
