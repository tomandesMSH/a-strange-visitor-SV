namespace AStrangeVisitor;

/// <summary>The settings in config.json.</summary>
internal sealed class ModConfig
{
    /// <summary>The chance (0 to 1) that a cat visits at all when you go to bed.</summary>
    public double VisitChance { get; set; } = 0.35;

    /// <summary>The chance (0 to 1) that a visitor is the black cat; otherwise it's the devil cat.</summary>
    public double BlackCatChance { get; set; } = 0.5;

    /// <summary>Whether to play the scene where you wake up and walk to the door. It can also be skipped with a click.</summary>
    public bool WakeUpScene { get; set; } = true;

    /// <summary>How much the cutscene sways and warps like a fever dream, from 0 (not at all) to 2. Lower it if it makes you dizzy.</summary>
    public double DreamStrength { get; set; } = 1;

    /// <summary>How likely each black cat outcome is, relative to the others.</summary>
    public int ScratchWeight { get; set; } = 35;
    public int FleeWeight { get; set; } = 35;
    public int StrayWeight { get; set; } = 30;

    /// <summary>The health lost to a scratch, taken in the morning because sleeping would heal it.</summary>
    public int ScratchDamage { get; set; } = 10;

    /// <summary>The chance (0 to 1) that the devil cat offers a cheat code instead of deals.</summary>
    public double CodeChance { get; set; } = 0.6;

    /// <summary>How long you have to gather a code, in real seconds.</summary>
    public int CodeSeconds { get; set; } = 180;

    /// <summary>Multiplies the amounts in a code.</summary>
    public double CodeDifficulty { get; set; } = 1;

    /// <summary>How many deals the devil cat offers.</summary>
    public int DealCount { get; set; } = 3;

    /// <summary>The price of each deal, as a percentage of the health or energy you wake up with.</summary>
    public Dictionary<string, int> DealPrices { get; set; } = new()
    {
        ["speed"] = 30,
        ["luck"] = 25,
        ["attack"] = 30,
        ["defense"] = 20,
        ["skill"] = 25,
        ["magnet"] = 15
    };

    /// <summary>The least health and energy a price or scratch can leave you with, as a percentage of your maximum.</summary>
    public int MinHealthPercent { get; set; } = 25;
    public int MinEnergyPercent { get; set; } = 30;

    /// <summary>Multiplies the strength of every boost.</summary>
    public double BoostStrength { get; set; } = 1;
}
