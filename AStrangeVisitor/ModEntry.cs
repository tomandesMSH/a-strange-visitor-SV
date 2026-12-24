using StardewModdingAPI;

namespace AStrangeVisitor;

internal sealed class ModEntry : Mod
{
    private ModConfig Config = null!; // set in Entry

    public override void Entry(IModHelper helper)
    {
        this.Config = helper.ReadConfig<ModConfig>();
    }
}
