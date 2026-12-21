using TrackGen.Core.Generation;

namespace TrackGen.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void CoreDoesNotReferenceGodot()
    {
        var references = typeof(SeededRandom).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, r => r.Name!.Contains("Godot", StringComparison.OrdinalIgnoreCase));
    }
}
