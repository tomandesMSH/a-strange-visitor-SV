using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Buffs;

namespace AStrangeVisitor;

/// <summary>Applies boosts as normal game buffs, and keeps them on for the whole day.</summary>
internal sealed class Boosts
{
    /// <summary>The boosts to a gathering skill, for picking one at random.</summary>
    public static readonly string[] Skills = { "mining", "fishing", "farming", "foraging" };

    private readonly string ModId;
    private readonly ITranslationHelper Translations;
    private readonly ModConfig Config;
    private readonly List<Boost> Active = new();

    public Boosts(string modId, IModHelper helper, ModConfig config)
    {
        this.ModId = modId;
        this.Translations = helper.Translation;
        this.Config = config;

        helper.Events.GameLoop.OneSecondUpdateTicked += this.OnOneSecondUpdateTicked;
        helper.Events.GameLoop.DayEnding += (_, _) => this.Active.Clear();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.Active.Clear();
    }

    /// <summary>Give the player a boost for the rest of the day.</summary>
    public void Add(Boost boost)
    {
        this.Active.RemoveAll(p => p.Id == boost.Id);
        this.Active.Add(boost);
        this.Apply(boost);
    }

    /// <summary>Forget the boosts from a previous day.</summary>
    public void Clear()
    {
        this.Active.Clear();
    }

    /// <summary>Get a label like "+2 luck".</summary>
    public string Describe(Boost boost)
    {
        return $"+{this.GetAmount(boost)} {this.Translations.Get($"boost.{boost.Id}")}";
    }

    private int GetAmount(Boost boost)
    {
        return Math.Max(1, (int)Math.Round(boost.Amount * this.Config.BoostStrength));
    }

    private void Apply(Boost boost)
    {
        int amount = this.GetAmount(boost);
        BuffEffects effects = new();
        int icon;
        switch (boost.Id)
        {
            case "speed": effects.Speed.Value = amount; icon = Buff.speed; break;
            case "luck": effects.LuckLevel.Value = amount; icon = Buff.luck; break;
            case "attack": effects.Attack.Value = amount; icon = Buff.attack; break;
            case "defense": effects.Defense.Value = amount; icon = Buff.defense; break;
            case "magnet": effects.MagneticRadius.Value = amount; icon = Buff.magneticRadius; break;
            case "mining": effects.MiningLevel.Value = amount; icon = Buff.mining; break;
            case "fishing": effects.FishingLevel.Value = amount; icon = Buff.fishing; break;
            case "farming": effects.FarmingLevel.Value = amount; icon = Buff.farming; break;
            case "foraging": effects.ForagingLevel.Value = amount; icon = Buff.foraging; break;
            default: throw new InvalidOperationException($"Unknown boost '{boost.Id}'.");
        }

        Game1.player.applyBuff(new Buff(
            id: this.GetBuffId(boost),
            displaySource: this.Translations.Get("boost.source"),
            duration: Buff.ENDLESS,
            iconTexture: Game1.buffsIcons,
            iconSheetIndex: icon,
            effects: effects,
            displayName: this.Translations.Get("boost.name")
        ));
    }

    private string GetBuffId(Boost boost)
    {
        return $"{this.ModId}/{boost.Id}";
    }

    /// <summary>Restore boosts if something cleared the player's buffs during the day.</summary>
    private void OnOneSecondUpdateTicked(object? sender, OneSecondUpdateTickedEventArgs e)
    {
        if (!Context.IsWorldReady || Game1.newDay)
            return;

        foreach (Boost boost in this.Active)
        {
            if (!Game1.player.hasBuff(this.GetBuffId(boost)))
                this.Apply(boost);
        }
    }
}
