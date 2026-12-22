namespace TrackGen.Core.Generation;

/// <summary>Something special that some real circuits are known for. One per lap.</summary>
public enum TrackFeature
{
    None,

    /// <summary>The lap is a figure of eight and passes over itself on a bridge.</summary>
    Crossover,

    /// <summary>A long corner that leans far more than the others.</summary>
    BankedCorner,

    /// <summary>A left and right that drop steeply down a hill.</summary>
    Corkscrew,

    /// <summary>One very long corner with four apexes.</summary>
    LongCorner,

    /// <summary>The last corner starts tight and opens on to the start straight.</summary>
    OpeningCorner,

    /// <summary>The seed picks one of the others.</summary>
    Surprise,
}
