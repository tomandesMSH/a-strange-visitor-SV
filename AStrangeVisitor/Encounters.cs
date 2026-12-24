using StardewModdingAPI;
using StardewValley;
using StardewValley.Extensions;

namespace AStrangeVisitor;

internal enum BlackCatOutcome { Scratch, Flee, Stray }

/// <summary>Decides who visits, what they do, and what it means for the next day.</summary>
/// <remarks>Every roll is seeded by the save and day, so reloading doesn't change the visit.</remarks>
internal sealed class Encounters
{
    private const int VisitorSeed = 72101;
    private const int BlackCatSeed = 72103;
    private const int DealSeed = 72104;
    private const int FoundSeed = 72105;

    /// <summary>The possible deals: price key, amount, and whether it's paid in health (or energy).</summary>
    private static readonly (string Id, int Amount, bool PaidInHealth)[] Deals =
    {
        ("speed", 1, false),
        ("luck", 2, true),
        ("attack", 4, true),
        ("defense", 4, false),
        ("skill", 3, false),
        ("magnet", 64, true)
    };

    private readonly ITranslationHelper Translations;
    private readonly ModConfig Config;
    private readonly Boosts Boosts;
    private readonly IMonitor Monitor;

    /// <summary>What tonight's encounter will do tomorrow.</summary>
    public SaveState? Tomorrow { get; set; }

    public Encounters(ITranslationHelper translations, ModConfig config, Boosts boosts, IMonitor monitor)
    {
        this.Translations = translations;
        this.Config = config;
        this.Boosts = boosts;
        this.Monitor = monitor;
    }

    /// <summary>Get whether a cat visits tonight.</summary>
    public bool HasVisitorTonight()
    {
        Random random = Utility.CreateDaySaveRandom(VisitorSeed);
        random.NextDouble(); // the first roll picks which cat it is
        bool visits = random.NextDouble() < this.Config.VisitChance;
        if (!visits)
            this.Monitor.Log("No cat visits tonight.", LogLevel.Trace);
        return visits;
    }

    /// <summary>Create an encounter.</summary>
    /// <param name="kind">The visitor, or <c>null</c> for tonight's own.</param>
    /// <param name="outcome">What the black cat does, or <c>null</c> for tonight's own.</param>
    public EncounterMenu Create(CatKind? kind = null, BlackCatOutcome? outcome = null)
    {
        kind ??= Utility.CreateDaySaveRandom(VisitorSeed).NextDouble() < this.Config.BlackCatChance ? CatKind.Black : CatKind.Devil;
        EncounterPage page = kind == CatKind.Black
            ? this.CreateBlackCatPage(outcome ?? this.RollOutcome())
            : this.CreateDevilCatPage();

        this.Monitor.Log($"Starting an encounter with the {kind} cat.", LogLevel.Trace);
        return new EncounterMenu(kind.Value, page, this.Config.WakeUpScene, (float)this.Config.DreamStrength, this.Monitor);
    }

    /// <summary>Get the boost for finding the stray cat today.</summary>
    public Boost GetFoundBoost()
    {
        Random random = Utility.CreateDaySaveRandom(FoundSeed);
        return random.Next(4) switch
        {
            0 => new Boost("luck", 2),
            1 => new Boost("speed", 1),
            2 => new Boost("attack", 2),
            _ => new Boost(random.ChooseFrom(Boosts.Skills), 2)
        };
    }

    private BlackCatOutcome RollOutcome()
    {
        int scratch = Math.Max(0, this.Config.ScratchWeight), flee = Math.Max(0, this.Config.FleeWeight), stray = Math.Max(0, this.Config.StrayWeight);
        int roll = Utility.CreateDaySaveRandom(BlackCatSeed).Next(Math.Max(1, scratch + flee + stray));
        return roll < scratch ? BlackCatOutcome.Scratch
            : roll < scratch + flee || stray == 0 ? BlackCatOutcome.Flee
            : BlackCatOutcome.Stray;
    }

    private EncounterPage CreateBlackCatPage(BlackCatOutcome outcome)
    {
        return new EncounterPage(this.Translations.Get("black.greeting"), new EncounterChoice(this.Translations.Get("black.reach"), () =>
        {
            SaveState tomorrow = this.StartTomorrow();
            switch (outcome)
            {
                case BlackCatOutcome.Scratch:
                    tomorrow.ScratchDamage = this.Config.ScratchDamage;
                    Game1.playSound("slimeHit");
                    break;

                case BlackCatOutcome.Stray:
                    tomorrow.CatStrayed = true;
                    break;
            }
            this.Monitor.Log($"The black cat's outcome is {outcome}.", LogLevel.Trace);
            return this.CreateLastPage($"black.{outcome.ToString().ToLowerInvariant()}");
        }));
    }

    private EncounterPage CreateDevilCatPage()
    {
        Random random = Utility.CreateDaySaveRandom(DealSeed);
        List<EncounterChoice> choices = Deals
            .OrderBy(_ => random.Next())
            .Take(Math.Clamp(this.Config.DealCount, 1, 4))
            .ToArray()
            .Select(deal =>
            {
                Boost boost = new(deal.Id == "skill" ? random.ChooseFrom(Boosts.Skills) : deal.Id, deal.Amount);
                int price = Math.Clamp(this.Config.DealPrices.GetValueOrDefault(deal.Id, 25), 0, 100);
                string label = this.Translations.Get(deal.PaidInHealth ? "devil.deal-health" : "devil.deal-energy", new { boost = this.Boosts.Describe(boost), price });
                return new EncounterChoice(label, () => this.AcceptDeal(boost, price, deal.PaidInHealth));
            })
            .ToList();
        choices.Add(new EncounterChoice(this.Translations.Get("devil.refuse"), () => this.CreateLastPage("devil.refused")));

        return new EncounterPage(this.Translations.Get("devil.greeting"), choices.ToArray());
    }

    private EncounterPage AcceptDeal(Boost boost, int price, bool paidInHealth)
    {
        SaveState tomorrow = this.StartTomorrow();
        tomorrow.Boosts.Add(boost);
        if (paidInHealth)
            tomorrow.HealthPricePercent = price;
        else
            tomorrow.EnergyPricePercent = price;

        Game1.playSound("shadowDie");
        this.Monitor.Log($"Accepted a deal: {boost} for {price}% {(paidInHealth ? "health" : "energy")}.", LogLevel.Trace);
        return this.CreateLastPage("devil.accepted");
    }

    private SaveState StartTomorrow()
    {
        return this.Tomorrow = new SaveState { Day = Game1.stats.DaysPlayed + 1 };
    }

    private EncounterPage CreateLastPage(string textKey)
    {
        return new EncounterPage(this.Translations.Get(textKey), new EncounterChoice(this.Translations.Get("encounter.sleep"), () => null)) { CatLeaves = true };
    }
}
