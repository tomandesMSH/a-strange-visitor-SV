namespace AStrangeVisitor;

/// <summary>The settings in config.json.</summary>
internal sealed class ModConfig
{
    /// <summary>The chance (0 to 1) that the nightly visitor is the black cat; otherwise it's the devil cat.</summary>
    public double BlackCatChance { get; set; } = 0.5;
}
