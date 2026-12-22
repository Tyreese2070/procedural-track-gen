using TrackGen.Core.Generation;
using TrackGen.Core.Storage;

namespace TrackGen.Core.Tests;

public class StorageTests
{
    [Fact]
    public void SavedTrackComesBackExactlyTheSame()
    {
        var a = TrackGenerator.Generate("save me", new TrackWeights(6, 16, 40, 60, 80), TestContext.Current.CancellationToken)!;
        string path = Path.Combine(Path.GetTempPath(), $"trackgen-{Guid.NewGuid():N}{TrackFile.Extension}");
        try
        {
            TrackFile.Save(a, path);
            var b = TrackFile.Load(path);

            Assert.Equal(a.X, b.X);
            Assert.Equal(a.Y, b.Y);
            Assert.Equal(a.Z, b.Z);
            Assert.Equal(a.Speed, b.Speed);
            Assert.Equal(a.LapTime, b.LapTime);
            Assert.Equal(a.Weights, b.Weights);
            Assert.Equal((a.Name, a.Seed, a.StartLine, a.Direction), (b.Name, b.Seed, b.StartLine, b.Direction));
            Assert.Equal(a.HeightChange, b.HeightChange);
            Assert.Equal(a.Corners.Select(c => (c.Number, c.Start, c.MinSpeed)), b.Corners.Select(c => (c.Number, c.Start, c.MinSpeed)));
            Assert.Equal(a.Elements.Select(e => (e.Kind, e.Length, e.Angle)), b.Elements.Select(e => (e.Kind, e.Length, e.Angle)));
            for (int i = -2000; i <= 2000; i += 250)
            {
                Assert.Equal(a.NaturalGround(i, i * 0.7), b.NaturalGround(i, i * 0.7));
            }

            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a track")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"format\": 99}")]
    [InlineData("{\"format\": 1, \"road\": {\"x\": [1, 2, 3]}}")]
    public void DamagedFilesGiveAClearError(string text) =>
        Assert.Throws<InvalidDataException>(() => TrackFile.FromJson(text));

    [Fact]
    public void SpaCannotBeSaved()
    {
        string file = ReferenceData.PathTo("spa.json");
        Assert.SkipUnless(File.Exists(file), "Spa data is optional");
        Assert.False(TrackFile.CanSave(SurveyedCircuit.Load(File.ReadAllText(file))));
    }
}
