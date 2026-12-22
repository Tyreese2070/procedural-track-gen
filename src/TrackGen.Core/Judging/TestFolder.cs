using TrackGen.Core.Storage;
using TrackGen.Core.Track;

namespace TrackGen.Core.Judging;

/// <summary>
/// Keeps the results of the track test on disk: for each track a result file, and the exact track that was driven,
/// so later changes to the generator never separate the laps from their track.
/// </summary>
public sealed class TestFolder(string folder)
{
    private readonly Lock _writing = new();
    private Task _last = Task.CompletedTask;

    public string Folder { get; } = Path.Combine(folder, $"Track test {TrackTest.Round}");

    /// <summary>The results so far, one for every test track.</summary>
    public TestResult[] Load() => [.. TrackTest.Tracks.Select(Load)];

    /// <summary>The saved track, or null if it was never driven.</summary>
    public string? SavedTrack(int number) => File.Exists(TrackPath(number)) ? TrackPath(number) : null;

    public void KeepTrack(int number, Circuit track)
    {
        if (SavedTrack(number) is null)
        {
            Directory.CreateDirectory(Folder);
            TrackFile.Save(track, TrackPath(number));
        }
    }

    /// <summary>Saves in the background, always in the order asked for.</summary>
    /// <param name="result">What to save.</param>
    /// <param name="failed">Called with the reason if it could not be saved.</param>
    public void Save(TestResult result, Action<string> failed)
    {
        lock (_writing)
        {
            _last = _last.ContinueWith(
                _ =>
                {
                    try
                    {
                        Directory.CreateDirectory(Folder);
                        string path = ResultPath(result.Number), temporary = path + ".tmp";
                        File.WriteAllText(temporary, result.ToJson());
                        File.Move(temporary, path, overwrite: true);
                    }
                    catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
                    {
                        failed(problem.Message);
                    }
                },
                TaskScheduler.Default);
        }
    }

    /// <summary>Waits until everything is on disk.</summary>
    public void Finish()
    {
        lock (_writing)
        {
            _last.Wait();
        }
    }

    private string ResultPath(int number) => Path.Combine(Folder, $"{number:00}.json");

    private string TrackPath(int number) => Path.Combine(Folder, $"{number:00}{TrackFile.Extension}");

    private TestResult Load(TestTrack track)
    {
        string path = ResultPath(track.Number);
        if (File.Exists(path))
        {
            try
            {
                return TestResult.FromJson(File.ReadAllText(path));
            }
            catch (InvalidDataException)
            {
                File.Move(path, path + ".damaged", overwrite: true); // kept, in case it can be repaired
            }
        }

        return new TestResult(TrackTest.Round, track.Number, track.Seed, track.Weights);
    }
}
