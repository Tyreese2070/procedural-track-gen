using TrackGen.Core.Track;
using static TrackGen.Core.Track.LayoutElement;

namespace TrackGen.Core.Generation;

/// <summary>Real corner types with realistic sizes. Everything is right-handed; the composer may flip it.</summary>
internal static class CornerLibrary
{
    public static bool IsBraking(CornerModule m) =>
        m is CornerModule.Hairpin or CornerModule.Heavy or CornerModule.Chicane or CornerModule.Combo or CornerModule.Corkscrew;

    /// <summary>How often a type may appear in one lap, or null for no particular limit.</summary>
    public static int? Limit(CornerModule m) => m switch
    {
        CornerModule.Hairpin or CornerModule.Chicane or CornerModule.Esses
            or CornerModule.DoubleApex or CornerModule.Combo => 2,
        CornerModule.Stadium or CornerModule.Compression or CornerModule.Banked or CornerModule.Corkscrew
            or CornerModule.LongCorner or CornerModule.Opening => 1,
        _ => null,
    };

    // How likely each type is, from technical (f = 0) to fast (f = 1). The order matters for repeatability.
    public static (CornerModule Module, double Odds)[] MiddleOdds(double f) =>
    [
        (CornerModule.Hairpin, Maths.Mix(1.2, 0.3, f)),
        (CornerModule.Heavy, Maths.Mix(1.5, 0.5, f)),
        (CornerModule.Medium, 1.1),
        (CornerModule.Sweep, Maths.Mix(0.3, 1.7, f)),
        (CornerModule.DoubleApex, 0.7),
        (CornerModule.Chicane, Maths.Mix(0.8, 0.3, f)),
        (CornerModule.Esses, Maths.Mix(0.3, 1.2, f)),
        (CornerModule.Compression, Maths.Mix(0.2, 0.6, f)),
        (CornerModule.Combo, Maths.Mix(0.9, 0.5, f)),
        (CornerModule.Stadium, Maths.Mix(0.9, 0.1, f)),
    ];

    public static (CornerModule Module, double Odds)[] FirstOdds(double f) =>
    [
        (CornerModule.Hairpin, 1),
        (CornerModule.Heavy, 1.2),
        (CornerModule.Combo, 1),
        (CornerModule.Medium, Maths.Mix(0.5, 1, f)),
        (CornerModule.Sweep, Maths.Mix(0.1, 0.8, f)),
    ];

    public static (CornerModule Module, double Odds)[] LastOdds(double f) =>
    [
        (CornerModule.Chicane, 0.8),
        (CornerModule.Heavy, 1.1),
        (CornerModule.Hairpin, Maths.Mix(0.6, 0.2, f)),
        (CornerModule.Medium, Maths.Mix(0.5, 1.2, f)),
    ];

    public static List<LayoutElement> Build(CornerModule module, SeededRandom r) => module switch
    {
        CornerModule.Hairpin => [Corner(r.Range(140, 175), r.Range(18, 30))],
        CornerModule.Heavy => [Corner(r.Range(80, 120), r.Range(26, 48))],
        CornerModule.Medium => [Corner(r.Range(50, 100), r.Range(60, 115))],
        CornerModule.Sweep => [Corner(r.Range(30, 65), r.Range(190, 340))],
        CornerModule.DoubleApex =>
        [
            Corner(r.Range(50, 75), r.Range(105, 150)), Gap(r, 40, 80),
            Corner(r.Range(45, 70), r.Range(100, 145)),
        ],
        CornerModule.Chicane =>
        [
            Corner(r.Range(55, 85), r.Range(22, 34)), Gap(r, 14, 30),
            Corner(-r.Range(55, 85), r.Range(22, 34)),
        ],
        CornerModule.Esses => Esses(r),

        // Dive in, climb out, like Eau Rouge and Raidillon.
        CornerModule.Compression =>
        [
            Corner(-r.Range(28, 42), r.Range(120, 160)), Gap(r, 12, 25),
            Corner(r.Range(50, 68), r.Range(125, 170)), Gap(r, 20, 40),
            Corner(-r.Range(22, 34), r.Range(190, 260)),
        ],

        // A braking zone into a right-left-right.
        CornerModule.Combo =>
        [
            Corner(r.Range(70, 100), r.Range(34, 55)), Gap(r, 25, 60),
            Corner(-r.Range(50, 85), r.Range(45, 80)), Gap(r, 40, 110),
            Corner(r.Range(45, 80), r.Range(60, 110)),
        ],

        // A slow technical complex.
        CornerModule.Stadium =>
        [
            Corner(r.Range(60, 90), r.Range(55, 85)), Gap(r, 60, 130),
            Corner(-r.Range(130, 165), r.Range(28, 42)), Gap(r, 70, 150),
            Corner(r.Range(35, 60), r.Range(70, 110)), Gap(r, 40, 90),
            Corner(r.Range(75, 110), r.Range(35, 55)),
        ],
        CornerModule.Banked => [Corner(r.Range(115, 165), r.Range(75, 115))],
        CornerModule.Corkscrew =>
        [
            Corner(-r.Range(60, 80), r.Range(28, 38)), Gap(r, 18, 32),
            Corner(r.Range(65, 85), r.Range(30, 42)),
        ],
        CornerModule.LongCorner =>
        [
            Corner(r.Range(36, 50), r.Range(130, 175)), Gap(r, 14, 26),
            Corner(r.Range(36, 50), r.Range(120, 160)), Gap(r, 14, 26),
            Corner(r.Range(36, 50), r.Range(120, 160)), Gap(r, 14, 26),
            Corner(r.Range(32, 46), r.Range(140, 190)),
        ],
        CornerModule.Opening =>
        [
            Corner(r.Range(80, 98), r.Range(68, 88)), Gap(r, 8, 14),
            Corner(r.Range(62, 80), r.Range(180, 240)),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(module)),
    };

    private static LayoutElement Gap(SeededRandom r, double a, double b) => Straight(r.Range(a, b), a * 0.6, b * 1.8);

    private static List<LayoutElement> Esses(SeededRandom r)
    {
        var result = new List<LayoutElement>();
        int n = r.Int(3, 5);
        double radius = r.Range(190, 230);
        for (int i = 0; i < n; i++)
        {
            if (i > 0)
            {
                result.Add(Gap(r, 15, 45));
            }

            result.Add(Corner((i % 2 == 1 ? -1 : 1) * r.Range(38, 66), radius));
            radius *= r.Range(0.72, 0.9); // tightens as it goes
        }

        return result;
    }
}
