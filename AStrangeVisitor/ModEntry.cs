using StardewModdingAPI;
using StardewValley;

namespace AStrangeVisitor;

internal sealed class ModEntry : Mod
{
    /// <summary>Keeps the choice of visitor independent from other random rolls made for the same day.</summary>
    private const int VisitorSeed = 72101;

    private ModConfig Config = null!; // set in Entry

    public override void Entry(IModHelper helper)
    {
        this.Config = helper.ReadConfig<ModConfig>();

        SleepInterceptor.Apply(helper, this.ModManifest.UniqueID, this.Monitor, () => this.CreateEncounter(this.PickVisitor()));

        helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            if (Context.IsMultiplayer)
                this.Monitor.Log("This mod only supports singleplayer, so it's disabled for this multiplayer save.", LogLevel.Warn);
        };
        helper.ConsoleCommands.Add("cat_summon", "Starts an encounter right away, without sleeping.\n\nUsage: cat_summon <black|devil>", this.OnSummonCommand);
    }

    /// <summary>Choose tonight's visitor. It only depends on the save and day, so reloading doesn't change it.</summary>
    private CatKind PickVisitor()
    {
        return Utility.CreateDaySaveRandom(VisitorSeed).NextDouble() < this.Config.BlackCatChance
            ? CatKind.Black
            : CatKind.Devil;
    }

    private EncounterMenu CreateEncounter(CatKind kind)
    {
        string text = this.Helper.Translation.Get(kind == CatKind.Black ? "encounter.black.text" : "encounter.devil.text");
        EncounterPage page = new(text, new EncounterChoice(this.Helper.Translation.Get("encounter.sleep"), () => null));
        this.Monitor.Log($"Starting an encounter with the {kind} cat.", LogLevel.Trace);
        return new EncounterMenu(kind, page, this.Monitor);
    }

    private void OnSummonCommand(string command, string[] args)
    {
        if (args.Length != 1 || !Enum.TryParse(args[0], ignoreCase: true, out CatKind kind) || !Enum.IsDefined(kind))
            this.Monitor.Log("Usage: cat_summon <black|devil>", LogLevel.Error);
        else if (!Context.IsPlayerFree || Context.IsMultiplayer)
            this.Monitor.Log("Load a singleplayer save and close any menus first.", LogLevel.Error);
        else
            Game1.activeClickableMenu = this.CreateEncounter(kind);
    }
}
