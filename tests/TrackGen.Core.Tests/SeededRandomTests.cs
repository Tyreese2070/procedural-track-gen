using TrackGen.Core.Generation;

namespace TrackGen.Core.Tests;

public class SeededRandomTests
{
    // Expected values come from makeRng in concept/generator.js and must match exactly.
    [Theory]
    [InlineData("layout:1:5.4:15:50:50", 0.909005185123533, 0.42562301363795996, 0.6737053096294403, 0.46013816772028804)]
    [InlineData("site:1", 0.9726833486929536, 0.8547585832420737, 0.10422789305448532, 0.21564525831490755)]
    [InlineData("", 0.41696262010373175, 0.9287681325804442, 0.7078936931211501, 0.9262458968441933)]
    [InlineData("Zürich 🏁", 0.8277291068807244, 0.06069267145358026, 0.39209513179957867, 0.9452145299874246)]
    public void MatchesBrowserConcept(string seed, double a, double b, double c, double d)
    {
        var random = new SeededRandom(seed);

        Assert.Equal([a, b, c, d], [random.Next(), random.Next(), random.Next(), random.Next()]);
    }

    [Fact]
    public void HelpersMatchBrowserConcept()
    {
        var random = new SeededRandom("mixed");

        Assert.Equal(4.312135078944266, random.Range(-5, 5));
        Assert.Equal(2, random.Int(1, 6));
        Assert.Equal("a", random.Pick(["a", "b", "c"]));

        int[] items = [1, 2, 3, 4, 5, 6];
        random.Shuffle(items);
        Assert.Equal([1, 6, 2, 3, 4, 5], items);
    }

    [Fact]
    public void ValuesStayInRange()
    {
        var random = new SeededRandom("range");

        for (int i = 0; i < 100_000; i++)
        {
            Assert.InRange(random.Next(), 0, 0.99999999999);
            Assert.InRange(random.Int(3, 5), 3, 5);
        }
    }
}
