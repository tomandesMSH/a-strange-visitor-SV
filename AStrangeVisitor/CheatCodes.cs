using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Locations;
using StardewValley.Objects;

namespace AStrangeVisitor;

/// <summary>One line of a cheat code.</summary>
internal sealed record CodeItem(string ItemId, int Amount)
{
    /// <summary>An example of the item, for its name and icon.</summary>
    public Item Sample { get; } = ItemRegistry.Create(ItemId);

    /// <summary>How many the player is carrying.</summary>
    public int Carried => Game1.player.Items.Sum(p => p?.QualifiedItemId == this.ItemId ? p.Stack : 0);
}

/// <summary>A combination of items that earns a boost.</summary>
internal sealed record CheatCode(string Skill, CodeItem[] Items, Boost[] Boosts)
{
    public bool IsCarried => this.Items.All(p => p.Carried >= p.Amount);
}

/// <summary>Creates the daily cheat code from items the player has had before.</summary>
/// <remarks>The code is created when the day starts, from the save and day, so reloading doesn't change it.</remarks>
internal sealed class CheatCodes
{
    private const string SeenKey = "seen-items";
    private const int CodeSeed = 72106;
    private const int MinItems = 3;

    /// <summary>How likely each item is to be one the player had at home this morning, so most codes are possible.</summary>
    private const double AtHomeChance = 0.85;

    private const int FishAmount = 4;

    /// <summary>What proves each skill, with the amounts to ask for at level 10. Fishing also includes any fish the player has caught.</summary>
    private static readonly SkillCode[] Skills =
    {
        new("mining", Farmer.miningSkill, new Boost[] { new("mining", 4), new("luck", 2) }, new()
        {
            [60] = "378", [50] = "380", [45] = "382", [40] = "384", [15] = "386", [150] = "390",
            [10] = "334 335 80", [8] = "336 535 536 537", [6] = "749 86", [5] = "66 68 82 84", [4] = "337 62 70", [3] = "60 64", [2] = "72"
        }),
        new("fishing", Farmer.fishingSkill, new Boost[] { new("fishing", 4), new("luck", 1) }, new()
        {
            [40] = "685", [10] = "152 153", [5] = "372 718 719 720 723"
        }),
        new("farming", Farmer.farmingSkill, new Boost[] { new("farming", 4), new("magnet", 32) }, new()
        {
            [30] = "262 304 300", [20] = "258 282", [15] = "24 188 190 192 248 250 252 254 256 260 264 266 268 270 272 276 278 280 284 400 454",
            [8] = "174 176 184 186 442", [6] = "306 340 342 344 348 350 424 426 428 440", [4] = "430 432"
        }),
        new("foraging", Farmer.foragingSkill, new Boost[] { new("foraging", 4), new("speed", 1) }, new()
        {
            [200] = "388", [100] = "771 92", [40] = "709", [15] = "309 310 311", [10] = "296 399 410", [8] = "404",
            [5] = "16 18 20 22 88 90 257 259 281 283 396 398 402 406 408 412 414 416 418 420 422", [4] = "724 725 726"
        }),
        new("combat", Farmer.combatSkill, new Boost[] { new("attack", 4), new("defense", 3) }, new()
        {
            [60] = "766", [30] = "684 881", [20] = "767 768 769", [5] = "286 287", [3] = "288 814", [2] = "772 773"
        })
    };

    private readonly IModHelper Helper;
    private readonly ModConfig Config;
    private readonly IMonitor Monitor;

    /// <summary>The relevant items the player has picked up. The game doesn't remember most of them itself.</summary>
    private HashSet<string> Seen = new();

    /// <summary>Today's code, or <c>null</c> if the player hasn't seen enough items yet.</summary>
    public CheatCode? Today { get; private set; }

    public CheatCodes(IModHelper helper, ModConfig config, IMonitor monitor)
    {
        this.Helper = helper;
        this.Config = config;
        this.Monitor = monitor;

        helper.Events.Player.InventoryChanged += this.OnInventoryChanged;
    }

    public void Load()
    {
        this.Today = null;
        this.Seen = this.Helper.Data.ReadSaveData<HashSet<string>>(SeenKey) ?? new();
    }

    public void Save()
    {
        this.Helper.Data.WriteSaveData(SeenKey, this.Seen);
    }

    /// <summary>Create the code for a new day.</summary>
    public void StartDay()
    {
        this.Today = null;
        Dictionary<string, int> atHome = CountAtHome();
        HashSet<string> known = this.GetKnownItems(atHome.Keys);

        Random random = Utility.CreateDaySaveRandom(CodeSeed);
        foreach (SkillCode skill in Skills.OrderBy(_ => random.Next()).ToArray())
        {
            double level = Math.Clamp(Game1.player.GetUnmodifiedSkillLevel(skill.Index), 0, 10);
            double scale = (0.25 + level * 0.075) * Math.Clamp(this.Config.CodeDifficulty, 0.1, 5);
            List<CodeItem> options = skill.GetAmounts(known)
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new CodeItem(p.Key, RoundAmount(p.Value * scale * (0.8 + random.NextDouble() * 0.4))))
                .ToList();
            if (options.Count < MinItems)
                continue;

            List<CodeItem> items = new();
            for (int count = Math.Min(options.Count, random.Next(MinItems, MinItems + 2)); count > 0; count--)
            {
                CodeItem[] reachable = options.Where(p => atHome.GetValueOrDefault(p.ItemId) * 2 >= p.Amount).ToArray();
                bool pickReachable = random.NextDouble() < AtHomeChance && reachable.Length > 0;
                CodeItem item = random.ChooseFrom(pickReachable ? reachable : options.ToArray());
                options.Remove(item);
                items.Add(pickReachable ? new CodeItem(item.ItemId, Math.Min(item.Amount, atHome[item.ItemId])) : item);
            }

            this.Today = new CheatCode(skill.Id, items.ToArray(), skill.Boosts);
            break;
        }
        this.Monitor.Log(this.Today == null ? "There's no code today: you haven't found enough items yet." : $"Today's code: {this.Describe(this.Today)}.", LogLevel.Trace);
    }

    public string Describe(CheatCode code)
    {
        return $"{code.Skill} ({string.Join(", ", code.Items.Select(p => $"{p.Amount} {p.Sample.DisplayName}"))})";
    }

    /// <summary>Count the items the player is carrying or keeps at home: in the house, and in chests on the farm and in its buildings.</summary>
    public static Dictionary<string, int> CountAtHome()
    {
        List<GameLocation> locations = new();
        HashSet<IList<Item>> inventories = new(ReferenceEqualityComparer.Instance) { Game1.player.Items }; // linked chests share one inventory
        Farm farm = Game1.getFarm();
        FarmHouse house = Utility.getHomeOfFarmer(Game1.player);
        locations.Add(farm);
        locations.Add(house);
        foreach (string? name in new[] { house.GetCellarName(), "FarmCave" })
        {
            if (name != null && Game1.getLocationFromName(name) is GameLocation location)
                locations.Add(location);
        }
        foreach (var building in farm.buildings)
        {
            if (building.GetIndoors() is GameLocation indoors)
                locations.Add(indoors);
        }

        foreach (GameLocation location in locations.Distinct())
        {
            if (location.GetFridge() is Chest fridge)
                inventories.Add(fridge.GetItemsForPlayer());
            foreach (var obj in location.objects.Values)
            {
                if (obj is Chest chest && chest.playerChest.Value)
                    inventories.Add(chest.GetItemsForPlayer());
            }
        }

        Dictionary<string, int> counts = new();
        foreach (Item? item in inventories.SelectMany(p => p))
        {
            if (item != null)
                counts[item.QualifiedItemId] = counts.GetValueOrDefault(item.QualifiedItemId) + item.Stack;
        }
        return counts;
    }

    /// <summary>Get every item that proves a skill and that the player has had at some point.</summary>
    private HashSet<string> GetKnownItems(IEnumerable<string> atHome)
    {
        Farmer player = Game1.player;
        HashSet<string> known = new(this.Seen);
        known.UnionWith(atHome);
        Utility.iterateChestsAndStorage(item => known.Add(item.QualifiedItemId));
        foreach (string id in player.fishCaught.Keys.Concat(player.mineralsFound.Keys).Concat(player.basicShipped.Keys))
            known.Add(id.StartsWith('(') ? id : "(O)" + id);

        (uint Found, string Id)[] ores = { (Game1.stats.CopperFound, "(O)378"), (Game1.stats.IronFound, "(O)380"), (Game1.stats.GoldFound, "(O)384"), (Game1.stats.IridiumFound, "(O)386") };
        known.UnionWith(ores.Where(p => p.Found > 0).Select(p => p.Id));
        return known;
    }

    private void OnInventoryChanged(object? sender, InventoryChangedEventArgs e)
    {
        if (!e.IsLocalPlayer || Context.IsMultiplayer)
            return;
        foreach (Item item in e.Added)
        {
            if (Skills.Any(p => p.Includes(item.QualifiedItemId)))
                this.Seen.Add(item.QualifiedItemId);
        }
    }

    private static int RoundAmount(double amount)
    {
        return amount >= 20 ? (int)Math.Round(amount / 5) * 5 : Math.Max(1, (int)Math.Round(amount));
    }

    /// <summary>A skill to prove. To add another, add it to <see cref="Skills"/> and its name to the translations.</summary>
    /// <param name="ItemsByAmount">Object IDs by the amount to ask for.</param>
    private sealed record SkillCode(string Id, int Index, Boost[] Boosts, Dictionary<int, string> ItemsByAmount)
    {
        private readonly Dictionary<string, int> Amounts = ItemsByAmount
            .SelectMany(p => p.Value.Split(' ').Select(id => (Id: "(O)" + id, Amount: p.Key)))
            .ToDictionary(p => p.Id, p => p.Amount);

        public bool Includes(string itemId)
        {
            return this.Amounts.ContainsKey(itemId) || (this.Id == "fishing" && IsFish(itemId));
        }

        public IEnumerable<KeyValuePair<string, int>> GetAmounts(HashSet<string> known)
        {
            return known.Where(this.Includes).Where(ItemRegistry.Exists).Select(p => KeyValuePair.Create(p, this.Amounts.GetValueOrDefault(p, FishAmount)));
        }

        private static bool IsFish(string itemId)
        {
            ParsedItemData? data = ItemRegistry.GetData(itemId);
            return data?.Category == StardewValley.Object.FishCategory && !ItemContextTagManager.HasBaseTag(itemId, "fish_legendary");
        }
    }
}
