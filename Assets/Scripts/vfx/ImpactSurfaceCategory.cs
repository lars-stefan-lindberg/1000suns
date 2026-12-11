using System.Collections.Generic;

/// <summary>
/// What an impact (like Eli's force push projectile) hit. Picks the impact particle colours from an ImpactColorPalette.
/// Values are explicit so serialized categories stay the same when new ones are added; only add to the end.
/// </summary>
public enum ImpactSurfaceCategory
{
    Default = 0,
    Ground = 1,
    Rock = 2,
    Roots = 3,
    Grass = 4,
    Wood = 5,
    TreeBranch = 6,
    Block = 7,
    FloatingPlatform = 8,
    BreakableWall = 9,
    Enemy = 10,
    PropellingPlatform = 11,
    MagicalOrb = 12,
    Spikes = 13,
    DreamWorldSurface = 14,
}

/// <summary>
/// Maps object tags to impact surface categories, for objects without an ImpactSurface component.
/// </summary>
public static class ImpactSurfaceCategories
{
    private static readonly Dictionary<string, ImpactSurfaceCategory> TagCategories = new Dictionary<string, ImpactSurfaceCategory>
    {
        { "Ground", ImpactSurfaceCategory.Ground },
        { "Rock", ImpactSurfaceCategory.Rock },
        { "Roots", ImpactSurfaceCategory.Roots },
        { "Grass", ImpactSurfaceCategory.Grass },
        { "Wood", ImpactSurfaceCategory.Wood },
        { "TreeBranch", ImpactSurfaceCategory.TreeBranch },
        { "Block", ImpactSurfaceCategory.Block },
        { "FloatingPlatform", ImpactSurfaceCategory.FloatingPlatform },
        { "BreakableWall", ImpactSurfaceCategory.BreakableWall },
        { "Enemy", ImpactSurfaceCategory.Enemy },
        { "UpwardsPropeller", ImpactSurfaceCategory.PropellingPlatform },
        { "HorizontalPropeller", ImpactSurfaceCategory.PropellingPlatform },
        { "DreamWorldSurface", ImpactSurfaceCategory.DreamWorldSurface },
    };

    /// <summary>
    /// Returns the category for an object tag, or Default if the tag has none.
    /// </summary>
    public static ImpactSurfaceCategory FromTag(string tag)
    {
        return TagCategories.TryGetValue(tag, out ImpactSurfaceCategory category) ? category : ImpactSurfaceCategory.Default;
    }
}
