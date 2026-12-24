namespace AStrangeVisitor;

/// <summary>A boost to the player's stats.</summary>
/// <param name="Id">An ID in <see cref="Boosts"/>.</param>
/// <param name="Amount">How much to add, before the configured strength.</param>
internal sealed record Boost(string Id, int Amount);

/// <summary>What last night's encounter does today. This is the only thing stored in the save, and only for one day.</summary>
internal sealed class SaveState
{
    /// <summary>The <c>DaysPlayed</c> value for the day this applies to.</summary>
    public uint Day { get; set; }

    public List<Boost> Boosts { get; set; } = new();

    public int HealthPricePercent { get; set; }
    public int EnergyPricePercent { get; set; }
    public int ScratchDamage { get; set; }

    /// <summary>Whether the black cat is hiding somewhere today.</summary>
    public bool CatStrayed { get; set; }
}
