using StardewModdingAPI;

namespace AStrangeVisitor;

internal sealed class ModEntry : Mod
{
    public override void Entry(IModHelper helper)
    {
        this.Monitor.Log("Loaded.", LogLevel.Trace);
    }
}
