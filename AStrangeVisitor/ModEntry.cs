using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace AStrangeVisitor;

internal sealed class ModEntry : Mod
{
    private const string SaveKey = "state";

    // set in Entry
    private ModConfig Config = null!;
    private Boosts Boosts = null!;
    private CheatCodes Codes = null!;
    private Hunt Hunt = null!;
    private Encounters Encounters = null!;
    private StrayCat StrayCat = null!;

    /// <summary>What last night's encounter does today, if anything.</summary>
    private SaveState? Today;

    public override void Entry(IModHelper helper)
    {
        this.Config = helper.ReadConfig<ModConfig>();
        this.Boosts = new Boosts(this.ModManifest.UniqueID, helper, this.Config);
        this.Codes = new CheatCodes(helper, this.Config, this.Monitor);
        this.Hunt = new Hunt(helper, this.Config, this.Monitor, key => this.ShowMessage(key));
        this.Encounters = new Encounters(helper.Translation, this.Config, this.Boosts, this.Codes, this.Hunt, this.Monitor);
        this.StrayCat = new StrayCat(helper, this.Monitor, this.OnStrayCatFound);
        EncounterMenu.DoorFolder = Path.Combine(helper.DirectoryPath, "assets", "door");

        SleepInterceptor.Apply(helper, this.ModManifest.UniqueID, this.Monitor, () => this.Encounters.HasVisitorTonight(), () => this.Encounters.Create(), this.Hunt, code => this.Encounters.CompleteCode(code));

        helper.Events.GameLoop.UpdateTicked += (_, _) => (Game1.activeClickableMenu as EncounterMenu)?.AfterGameUpdate();
        helper.Events.Display.RenderedStep += (_, e) =>
        {
            if (e.Step == StardewValley.Mods.RenderSteps.World_Sorted)
                (Game1.activeClickableMenu as EncounterMenu)?.DuringWorldDraw(e.SpriteBatch);
        };
        this.KeepWorldImage();
        helper.Events.GameLoop.SaveLoaded += this.OnSaveLoaded;
        helper.Events.GameLoop.Saving += this.OnSaving;
        helper.Events.GameLoop.DayStarted += this.OnDayStarted;
        helper.ConsoleCommands.Add(
            "cat_summon",
            "Starts an encounter right away, without sleeping. What happens in it still applies to the next day.\n\n"
            + "Usage: cat_summon <black|devil>\nUsage: cat_summon black <scratch|flee|stray>\nUsage: cat_summon devil <deal|code>",
            this.OnSummonCommand
        );
        helper.ConsoleCommands.Add("cat_code", "Shows today's cheat code.", (_, _) => this.OnCodeCommand(give: false));
        helper.ConsoleCommands.Add("cat_give", "Adds whatever you're missing for today's cheat code to your inventory.", (_, _) => this.OnCodeCommand(give: true));
    }

    /// <summary>At 100% zoom the game draws the world straight to the window, so there'd be no image of it to warp.</summary>
    private void KeepWorldImage()
    {
        try
        {
            new Harmony(this.ModManifest.UniqueID).Patch(
                AccessTools.Method(typeof(Game1), nameof(Game1.ShouldDrawOnBuffer)),
                postfix: new HarmonyMethod(typeof(ModEntry), nameof(After_ShouldDrawOnBuffer))
            );
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Couldn't patch the game's drawing, so the room won't warp at 100% zoom.\n{ex}", LogLevel.Warn);
        }
    }

    private static void After_ShouldDrawOnBuffer(ref bool __result)
    {
        if (Nightmare.HuntNeedsWorldImage || Game1.activeClickableMenu is EncounterMenu { NeedsWorldImage: true })
            __result = true;
    }

    private void OnSaveLoaded(object? sender, SaveLoadedEventArgs e)
    {
        this.Encounters.Tomorrow = null;
        this.Today = null;

        if (Context.IsMultiplayer)
            this.Monitor.Log("This mod only supports singleplayer, so it's disabled for this multiplayer save.", LogLevel.Warn);
        else
        {
            this.Today = this.Helper.Data.ReadSaveData<SaveState>(SaveKey);
            this.Codes.Load();
        }
    }

    /// <summary>Store last night's encounter with the new day, or clear the entry if there wasn't one.</summary>
    private void OnSaving(object? sender, SavingEventArgs e)
    {
        if (Context.IsMultiplayer)
            return;

        this.Today = this.Encounters.Tomorrow;
        this.Encounters.Tomorrow = null;
        this.Helper.Data.WriteSaveData(SaveKey, this.Today);
        this.Codes.Save();
    }

    /// <summary>Apply last night's encounter. This also runs after loading a save, which starts from full health and energy again.</summary>
    private void OnDayStarted(object? sender, DayStartedEventArgs e)
    {
        this.Boosts.Clear();
        this.StrayCat.Remove();
        if (!Context.IsMultiplayer)
            this.Codes.StartDay();

        SaveState? today = this.Today;
        this.Today = null;
        if (today == null || today.Day != Game1.stats.DaysPlayed || Context.IsMultiplayer)
            return;

        foreach (Boost boost in today.Boosts)
        {
            this.Boosts.Add(boost);
            this.ShowMessage("morning.boost", new { boost = this.Boosts.Describe(boost) });
        }
        this.TakePrices(today);

        if (today.CatStrayed && this.StrayCat.Hide() is GameLocation location)
            this.ShowMessage("morning.stray", new { location = location.DisplayName });
    }

    private void TakePrices(SaveState today)
    {
        Farmer player = Game1.player;

        int damage = today.ScratchDamage + (int)Math.Ceiling(player.health * today.HealthPricePercent / 100.0);
        int newHealth = LimitLoss(player.health, damage, player.maxHealth * this.Config.MinHealthPercent / 100);
        if (newHealth < player.health)
        {
            this.ShowMessage(today.ScratchDamage > 0 ? "morning.scratch" : "morning.health", new { amount = player.health - newHealth });
            player.health = newHealth;
        }

        int energy = (int)player.Stamina;
        int newEnergy = LimitLoss(energy, (int)Math.Ceiling(energy * today.EnergyPricePercent / 100.0), player.MaxStamina * this.Config.MinEnergyPercent / 100);
        if (newEnergy < energy)
        {
            this.ShowMessage("morning.energy", new { amount = energy - newEnergy });
            player.Stamina = newEnergy;
        }
    }

    /// <summary>Subtract a loss without going below a minimum. If the value is already below the minimum, it stays as is.</summary>
    private static int LimitLoss(int value, int loss, int minimum)
    {
        return Math.Min(value, Math.Max(value - Math.Max(0, loss), Math.Max(1, minimum)));
    }

    private void OnStrayCatFound()
    {
        Boost boost = this.Encounters.GetFoundBoost();
        this.Boosts.Add(boost);
        this.ShowMessage("stray.found", new { boost = this.Boosts.Describe(boost) });
    }

    private void ShowMessage(string key, object? tokens = null)
    {
        string text = Game1.parseText(this.Helper.Translation.Get(key, tokens), Game1.dialogueFont, 640);
        Game1.addHUDMessage(new HUDMessage(text) { noIcon = true, timeLeft = 7000 });
    }

    private void OnSummonCommand(string command, string[] args)
    {
        CatKind? kind = Parse<CatKind>(args.ElementAtOrDefault(0));
        BlackCatOutcome? outcome = Parse<BlackCatOutcome>(args.ElementAtOrDefault(1));
        DevilCatOffer? offer = Parse<DevilCatOffer>(args.ElementAtOrDefault(1));
        bool valid = args.Length == 1 ? kind != null : args.Length == 2 && (kind == CatKind.Black ? outcome != null : kind == CatKind.Devil && offer != null);

        if (!valid)
            this.Monitor.Log("Usage: cat_summon <black|devil>, cat_summon black <scratch|flee|stray>, or cat_summon devil <deal|code>", LogLevel.Error);
        else if (!Context.IsPlayerFree || Context.IsMultiplayer)
            this.Monitor.Log("Load a singleplayer save and close any menus first.", LogLevel.Error);
        else if (offer == DevilCatOffer.Code && this.Codes.Today == null)
            this.Monitor.Log("There's no code today, because you haven't found enough items yet.", LogLevel.Error);
        else
        {
            this.Hunt.Stop();
            Game1.activeClickableMenu = this.Encounters.Create(kind, outcome, offer);
        }
    }

    private void OnCodeCommand(bool give)
    {
        CheatCode? code = Context.IsWorldReady && !Context.IsMultiplayer ? this.Codes.Today : null;
        if (code == null)
        {
            this.Monitor.Log("There's no code. Load a singleplayer save first. If you did, you haven't found enough items yet.", LogLevel.Error);
            return;
        }

        this.Monitor.Log($"Today's code is {this.Codes.Describe(code)}.", LogLevel.Info);
        if (!give)
            return;
        foreach (CodeItem item in code.Items)
        {
            int missing = item.Amount - item.Carried;
            if (missing > 0 && !Game1.player.addItemToInventoryBool(ItemRegistry.Create(item.ItemId, missing)))
                this.Monitor.Log($"There's no room in your inventory for {missing} {item.Sample.DisplayName}.", LogLevel.Error);
        }
    }

    private static T? Parse<T>(string? value) where T : struct, Enum
    {
        return Enum.TryParse(value, ignoreCase: true, out T parsed) && Enum.IsDefined(parsed) ? parsed : null;
    }
}
