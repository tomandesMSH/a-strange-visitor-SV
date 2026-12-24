using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace AStrangeVisitor;

/// <summary>Holds back the player's sleep until the nightly encounter is over.</summary>
/// <remarks>
/// Confirming sleep always ends up in the private <c>GameLocation.startSleep</c>, and passing out never does, so that's
/// the only method patched. Anything unexpected falls back to letting the player sleep.
/// </remarks>
internal sealed class SleepInterceptor
{
    private enum Phase
    {
        Idle,

        /// <summary>Sleep was confirmed, but the bed's question box is still closing.</summary>
        WaitingForMenu,

        InEncounter
    }

    private static SleepInterceptor? Instance;

    private readonly IMonitor Monitor;
    private readonly Func<bool> HasVisitor;
    private readonly Func<IClickableMenu> CreateEncounter;
    private readonly MethodInfo StartSleep;

    private Phase CurrentPhase = Phase.Idle;
    private GameLocation? SleepLocation;
    private bool HadEncounterToday;
    private bool IsResuming;

    private SleepInterceptor(MethodInfo startSleep, Func<bool> hasVisitor, Func<IClickableMenu> createEncounter, IMonitor monitor)
    {
        this.StartSleep = startSleep;
        this.HasVisitor = hasVisitor;
        this.CreateEncounter = createEncounter;
        this.Monitor = monitor;
    }

    /// <summary>Patch the game.</summary>
    /// <param name="hasVisitor">Gets whether there's an encounter tonight.</param>
    /// <param name="createEncounter">Creates the menu for tonight's encounter.</param>
    public static void Apply(IModHelper helper, string modId, IMonitor monitor, Func<bool> hasVisitor, Func<IClickableMenu> createEncounter)
    {
        MethodInfo? startSleep = AccessTools.Method(typeof(GameLocation), "startSleep", Type.EmptyTypes);
        if (startSleep == null)
        {
            monitor.Log("Can't find the game's sleep method, so cats won't visit. This mod probably needs an update for your game version.", LogLevel.Error);
            return;
        }

        Instance = new SleepInterceptor(startSleep, hasVisitor, createEncounter, monitor);
        new Harmony(modId).Patch(startSleep, prefix: new HarmonyMethod(typeof(SleepInterceptor), nameof(Before_StartSleep)));

        helper.Events.GameLoop.UpdateTicked += Instance.OnUpdateTicked;
        helper.Events.GameLoop.DayStarted += (_, _) => Instance.Reset();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => Instance.Reset();
    }

    /// <summary>Harmony prefix for <c>GameLocation.startSleep</c>.</summary>
    /// <returns>Whether to run the original method, i.e. fall asleep now.</returns>
    private static bool Before_StartSleep(GameLocation __instance)
    {
        return Instance?.TryDelaySleep(__instance) != true;
    }

    private bool TryDelaySleep(GameLocation location)
    {
        if (this.IsResuming)
            return false;
        if (this.CurrentPhase != Phase.Idle)
            return true; // already on it
        if (this.HadEncounterToday || !Context.IsWorldReady || Context.IsMultiplayer)
            return false;
        if (Game1.player.sleptInTemporaryBed.Value)
            return false; // a tent has no door
        if (!this.HasVisitor())
            return false;

        this.HadEncounterToday = true;
        this.SleepLocation = location;
        this.CurrentPhase = Phase.WaitingForMenu;
        return true;
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (this.CurrentPhase == Phase.Idle)
            return;

        // the day is ending some other way
        if (!Context.IsWorldReady || Game1.newDay)
        {
            this.CurrentPhase = Phase.Idle;
            return;
        }

        // wait for the question box or the encounter to close, no matter what closes it
        if (Game1.activeClickableMenu != null)
            return;

        if (this.CurrentPhase == Phase.WaitingForMenu)
        {
            try
            {
                Game1.activeClickableMenu = this.CreateEncounter();
                this.CurrentPhase = Phase.InEncounter;
                return;
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Couldn't start the encounter, so you'll just fall asleep.\n{ex}", LogLevel.Error);
            }
        }

        this.Sleep();
    }

    private void Sleep()
    {
        this.CurrentPhase = Phase.Idle;
        this.IsResuming = true;
        try
        {
            Game1.changeMusicTrack("none"); // don't bring the room's music back just for the fade to black
            this.StartSleep.Invoke(this.SleepLocation ?? Game1.currentLocation, null);
            this.Monitor.Log("The encounter is over, falling asleep.", LogLevel.Trace);
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Couldn't fall asleep after the encounter. Going to bed again will work normally.\n{ex}", LogLevel.Error);
        }
        finally
        {
            this.IsResuming = false;
            this.SleepLocation = null;
        }
    }

    private void Reset()
    {
        this.CurrentPhase = Phase.Idle;
        this.SleepLocation = null;
        this.HadEncounterToday = false;
    }
}
