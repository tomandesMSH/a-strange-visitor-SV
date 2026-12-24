using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Mods;

namespace AStrangeVisitor;

/// <summary>The time the player has to gather a cheat code from their chests and get back to bed.</summary>
/// <remarks>The game's clock stands still during the hunt, so the player can't pass out from staying up late.</remarks>
internal sealed class Hunt
{
    private const int RowHeight = 40;
    private const int Padding = 16;

    private readonly ITranslationHelper Translations;
    private readonly ModConfig Config;
    private readonly IMonitor Monitor;
    private readonly Action<string> ShowMessage;

    private CheatCode? Code;
    private double TotalTime;
    private double TimeLeft;
    private double NextHeartbeat;
    private bool WasCarried;

    /// <summary>The nightmare around the hunt. When time runs out, it goes on for a moment after the hunt.</summary>
    private HuntScene? Scene;

    public bool IsActive => this.Code != null;

    public Hunt(IModHelper helper, ModConfig config, IMonitor monitor, Action<string> showMessage)
    {
        this.Translations = helper.Translation;
        this.Config = config;
        this.Monitor = monitor;
        this.ShowMessage = showMessage;

        helper.Events.GameLoop.UpdateTicking += this.OnUpdateTicking;
        helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
        helper.Events.GameLoop.DayEnding += (_, _) => this.Stop();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.Stop();
        helper.Events.Display.RenderedStep += (_, e) =>
        {
            if (e.Step == RenderSteps.World_Sorted && Game1.activeClickableMenu is not EncounterMenu)
                this.Scene?.DrawInWorld(e.SpriteBatch);
        };
        helper.Events.Display.RenderingHud += (_, e) =>
        {
            if (Game1.activeClickableMenu is not EncounterMenu)
                this.Scene?.DrawBehindHud(e.SpriteBatch);
        };
        helper.Events.Display.RenderedHud += (_, e) =>
        {
            if (Game1.activeClickableMenu != null)
                return;
            this.DrawList(e.SpriteBatch);
            this.Scene?.DrawInFront(e.SpriteBatch);
        };
        helper.Events.Display.RenderedActiveMenu += (_, e) =>
        {
            if (Game1.activeClickableMenu is ItemGrabMenu)
                this.DrawList(e.SpriteBatch);
            this.Scene?.DrawInFront(e.SpriteBatch);
        };
    }

    public void Start(CheatCode code)
    {
        this.Code = code;
        int seconds = Math.Clamp(this.Config.CodeSeconds, 10, 3600);
        this.TotalTime = this.TimeLeft = this.NextHeartbeat = seconds * 1000.0;
        this.Scene = new HuntScene((float)Math.Clamp(this.Config.DreamStrength, 0, 2));
        Nightmare.HuntNeedsWorldImage = this.Config.DreamStrength > 0;
        this.WasCarried = false;
        this.Monitor.Log($"The hunt starts, with {seconds} seconds on the clock.", LogLevel.Trace);
    }

    public void Stop()
    {
        this.Code = null;
        if (this.Scene != null)
        {
            this.Scene = null;
            Nightmare.HuntNeedsWorldImage = false;
            Nightmare.StopMusic();
        }
    }

    /// <summary>Finish the hunt if the player is carrying everything.</summary>
    /// <returns>The completed code, or <c>null</c> if something's missing.</returns>
    public CheatCode? TryFinish()
    {
        if (this.Code?.IsCarried != true)
            return null;

        CheatCode code = this.Code;
        this.Stop();
        return code;
    }

    private void OnUpdateTicking(object? sender, UpdateTickingEventArgs e)
    {
        if (this.IsActive)
            Game1.gameTimeInterval = 0;
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        // looking through a chest takes time, but pausing the game doesn't
        if (this.Scene == null || !Context.IsWorldReady || !Game1.game1.IsActive || Game1.activeClickableMenu is GameMenu or EncounterMenu)
            return;

        double milliseconds = Game1.currentGameTime.ElapsedGameTime.TotalMilliseconds;
        this.Scene.Update(milliseconds, (float)Math.Clamp(1 - this.TimeLeft / this.TotalTime, 0, 1));
        if (this.Scene.IsDone)
        {
            this.Stop();
            this.ShowMessage("hunt.over");
        }
        if (this.Code == null || this.Scene?.IsAwake != true)
            return;

        this.TimeLeft -= milliseconds;
        if (this.TimeLeft <= 0)
        {
            this.Code = null;
            this.Scene.Leap();
            this.Monitor.Log("The hunt is over: time ran out.", LogLevel.Trace);
            return;
        }

        // a heartbeat which gets faster in the last minute
        if (this.TimeLeft <= this.NextHeartbeat)
        {
            this.NextHeartbeat = this.TimeLeft - MathHelper.Lerp(500, 3000, (float)Math.Min(1, this.TimeLeft / 60000));
            Game1.playSound("thudStep", 0);
        }

        bool isCarried = this.Code.IsCarried;
        if (isCarried && !this.WasCarried)
        {
            Game1.playSound("cat", 400);
            this.ShowMessage("hunt.complete");
        }
        this.WasCarried = isCarried;
    }

    private void DrawList(SpriteBatch b)
    {
        if (this.Code == null || this.Scene?.IsAwake != true || Game1.eventUp)
            return;

        SpriteFont font = Game1.smallFont;
        string title = this.Translations.Get("hunt.title", new { time = TimeSpan.FromMilliseconds(this.TimeLeft).ToString(@"m\:ss") });
        string[] rows = this.Code.Items.Select(p => $"{p.Sample.DisplayName}  {Math.Min(p.Carried, p.Amount)}/{p.Amount}").ToArray();
        int width = Padding * 2 + (int)Math.Max(font.MeasureString(title).X, rows.Max(p => font.MeasureString(p).X) + RowHeight + 8);
        b.Draw(Game1.staminaRect, new Rectangle(16, 16, width, Padding * 2 + RowHeight * (rows.Length + 1)), Color.Black * 0.75f);

        Vector2 position = new(16 + Padding, 16 + Padding);
        b.DrawString(font, title, position, this.TimeLeft < 30000 ? new Color(255, 170, 40) : Color.White);
        for (int i = 0; i < rows.Length; i++)
        {
            position.Y += RowHeight;
            DrawIcon(b, this.Code.Items[i].Sample, position);
            bool done = this.Code.Items[i].Carried >= this.Code.Items[i].Amount;
            b.DrawString(font, rows[i], position + new Vector2(RowHeight + 8, 2), done ? new Color(150, 230, 90) : new Color(232, 224, 210));
        }
    }

    /// <summary>Draw an item in a 36-pixel square.</summary>
    public static void DrawIcon(SpriteBatch b, Item item, Vector2 position)
    {
        // items are drawn around the middle of a 64-pixel slot
        item.drawInMenu(b, position - new Vector2(14, 14), 0.55f, 1, 0.9f, StackDrawType.Hide, Color.White, drawShadow: false);
    }
}
