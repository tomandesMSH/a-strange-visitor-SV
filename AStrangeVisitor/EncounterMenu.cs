using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SkiaSharp;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace AStrangeVisitor;

/// <summary>A button in an encounter.</summary>
/// <param name="Label">The button text.</param>
/// <param name="OnChosen">Applies the choice, and returns the next page or <c>null</c> to end the encounter.</param>
internal sealed record EncounterChoice(string Label, Func<EncounterPage?> OnChosen);

/// <summary>An item listed on a page.</summary>
internal sealed record PageItem(Item Sample, string Text, bool IsOwned);

/// <summary>What the cat says, and how the player can respond. The last choice is the one used for Escape / B, so it should be the safe one.</summary>
internal sealed record EncounterPage(string Text, params EncounterChoice[] Choices)
{
    /// <summary>Whether the cat walks back out when this page is shown.</summary>
    public bool CatLeaves { get; init; }

    /// <summary>The items to list below the text.</summary>
    public PageItem[] Items { get; init; } = Array.Empty<PageItem>();
}

/// <summary>The full-screen encounter: the room goes dark, a prerendered door swings open, and a cat makes its entrance. At home, that starts with <see cref="WakeUpScene"/>.</summary>
/// <remarks>The game pauses time while a menu is open in singleplayer.</remarks>
internal sealed class EncounterMenu : IClickableMenu, IDisposable
{
    // timeline in milliseconds
    private const double DoorStart = 1100;
    private const double DoorFrameTime = 100;
    private const double CreakStart = DoorStart + 650;
    private const double EntranceStart = DoorStart + 2700;
    private const double EntranceEnd = EntranceStart + CatEntrance.Length;
    private const double LeaveTime = 1700;

    private const int Padding = 28;
    private const int FirstButtonId = 1000;
    private const int ItemRowHeight = 42;

    private readonly CatKind Kind;
    private readonly IMonitor Monitor;
    private readonly Texture2D Cat;

    /// <summary>The encoded door frames. Only the current one is decoded.</summary>
    private readonly byte[][] DoorFrames;
    private Texture2D? DoorTexture;
    private int DoorTextureIndex = -1;

    private readonly bool OldDisplayHud;

    /// <summary>How dreamlike everything looks, or 0 for none.</summary>
    private readonly float DreamStrength;

    /// <summary>The scene before the door, until it's done.</summary>
    private WakeUpScene? WakeUp;
    private readonly bool StartsBlack;

    private EncounterPage Page;
    private string WrappedText = "";
    private Rectangle Box;
    private int ItemsOffset;
    private double Elapsed;
    private double? LeaveStart;

    /// <summary>The sounds to play before the cat has settled, in order.</summary>
    private readonly (double Time, string Cue, int Pitch)[] Sounds;
    private int NextSound;

    private bool Failed;

    /// <summary>The visible buttons. This must be a public field so the game finds it for controller navigation.</summary>
    public List<ClickableComponent> Buttons = new();

    /// <summary>The folder containing the door frames.</summary>
    public static string DoorFolder { get; set; } = "";

    private bool IntroDone => this.Elapsed >= EntranceEnd;

    public EncounterMenu(CatKind kind, EncounterPage page, bool playWakeUp, float dreamStrength, IMonitor monitor)
        : base(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height)
    {
        this.Kind = kind;
        this.DreamStrength = Math.Clamp(dreamStrength, 0, 2);
        this.Page = page;
        this.Monitor = monitor;
        this.Cat = CatSprites.Get(kind);
        this.DoorFrames = Directory.GetFiles(DoorFolder, "*.png").OrderBy(p => p, StringComparer.Ordinal).Select(File.ReadAllBytes).ToArray();
        if (this.DoorFrames.Length == 0)
            throw new InvalidOperationException($"There are no door images in '{DoorFolder}'. Try reinstalling the mod.");
        this.Sounds = new[] { (DoorStart, "doorOpen", 500), (CreakStart, "doorCreak", 400) }
            .Concat(CatEntrance.GetSounds(kind).Select(p => (p.Time + EntranceStart, p.Cue, p.Pitch)))
            .OrderBy(p => p.Item1)
            .ToArray();
        this.LayOut();

        this.OldDisplayHud = Game1.displayHUD;
        if (playWakeUp)
        {
            try
            {
                this.WakeUp = WakeUpScene.TryCreate(this.DreamStrength);
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Couldn't prepare the wake-up scene, so it was skipped.\n{ex}", LogLevel.Warn);
            }
        }
        this.StartsBlack = this.WakeUp != null;
        this.Monitor.Log(this.WakeUp != null ? "Playing the wake-up scene." : "Skipping the wake-up scene: it's disabled, or there's no path from the bed to the door.", LogLevel.Trace);
    }

    /// <summary>Whether the game should keep the finished image of the world, so it can be warped.</summary>
    public bool NeedsWorldImage => this.WakeUp != null && this.DreamStrength > 0;

    /// <summary>Called while the game is drawing the world behind the menu.</summary>
    public void DuringWorldDraw(SpriteBatch b)
    {
        this.WakeUp?.DrawSleeper(b);
    }

    /// <summary>Called after the game has updated the world behind the menu.</summary>
    public void AfterGameUpdate()
    {
        this.RunWakeUp(scene => scene.PosePlayer());
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (this.Failed)
        {
            this.exitThisMenu(playSound: false);
            return;
        }

        Game1.displayHUD = false;
        if (this.WakeUp != null)
        {
            Nightmare.SetMusic("none");
            this.RunWakeUp(scene => scene.Update(time.ElapsedGameTime.TotalMilliseconds));
            if (this.WakeUp?.IsDone == true)
                this.EndWakeUp();
            return;
        }

        bool wasDone = this.IntroDone;
        this.Elapsed += time.ElapsedGameTime.TotalMilliseconds;

        // silence while the door is closed, then a low cave drone from the hall
        Nightmare.SetMusic(this.Elapsed < CreakStart ? "none" : "Upper_Ambient");

        while (this.NextSound < this.Sounds.Length && this.Elapsed >= this.Sounds[this.NextSound].Time)
        {
            (_, string cue, int pitch) = this.Sounds[this.NextSound++];
            Game1.playSound(cue, pitch);
        }
        if (!wasDone && this.IntroDone)
            this.ResetSnap();
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (!this.IntroDone)
        {
            this.SkipIntro();
            return;
        }

        int index = this.Buttons.FindIndex(p => p.containsPoint(x, y));
        if (index >= 0)
            this.Choose(index);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (!Game1.options.doesInputListContain(Game1.options.menuButton, key))
            base.receiveKeyPress(key);
        else if (!this.IntroDone)
            this.SkipIntro();
        else
            this.Choose(this.Buttons.Count - 1);
    }

    /// <summary>Whether the game may close the menu by itself. It only closes through a choice.</summary>
    public override bool readyToClose()
    {
        return false;
    }

    public override void snapToDefaultClickableComponent()
    {
        this.currentlySnappedComponent = this.getComponentWithID(FirstButtonId);
        this.snapCursorToCurrentSnappedComponent();
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        this.LayOut();
    }

    public override void draw(SpriteBatch b)
    {
        if (this.Failed)
            return;

        try
        {
            this.DrawScene(b);
        }
        catch (Exception ex)
        {
            // never leave the player stuck behind a broken screen
            this.Monitor.Log($"Couldn't draw the encounter, so it was skipped.\n{ex}", LogLevel.Error);
            this.Failed = true;
        }
    }

    /// <summary>Called by the game when the menu closes.</summary>
    public void Dispose()
    {
        this.EndWakeUp();
        Game1.displayHUD = this.OldDisplayHud;
        Nightmare.StopMusic();
        this.DoorTexture?.Dispose();
        this.DoorTexture = null;
        this.DoorTextureIndex = -1;
    }

    /// <summary>Do something with the wake-up scene, or skip to the door if it fails.</summary>
    private void RunWakeUp(Action<WakeUpScene> action)
    {
        if (this.WakeUp == null)
            return;

        try
        {
            action(this.WakeUp);
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"The wake-up scene failed, so it was skipped.\n{ex}", LogLevel.Error);
            this.EndWakeUp();
        }
    }

    private void EndWakeUp()
    {
        this.WakeUp?.Dispose();
        this.WakeUp = null;
    }

    /// <summary>Skip to the door, or past the door if it's already showing.</summary>
    private void SkipIntro()
    {
        if (this.WakeUp != null)
        {
            this.EndWakeUp();
            return;
        }

        this.Elapsed = EntranceEnd;
        this.NextSound = this.Sounds.Length;
        Game1.playSound("cat");
        this.ResetSnap();
    }

    private void Choose(int index)
    {
        Game1.playSound("smallSelect");

        EncounterPage? next = null;
        try
        {
            next = this.Page.Choices[index].OnChosen();
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Couldn't apply the encounter choice.\n{ex}", LogLevel.Error);
        }

        if (next == null)
        {
            this.exitThisMenu(playSound: false);
            return;
        }

        this.Page = next;
        if (next.CatLeaves)
            this.LeaveStart ??= this.Elapsed;
        this.LayOut();
        this.ResetSnap();
    }

    private void LayOut()
    {
        this.initialize(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height);

        // the panel sits on the wall to the right of the door
        SpriteFont font = Game1.smallFont;
        int boxWidth = Math.Clamp((int)(this.width * 0.33f), 400, 620);
        int textWidth = boxWidth - Padding * 2;
        this.WrappedText = Game1.parseText(this.Page.Text, font, textWidth);
        int buttonOffset = Padding + (int)font.MeasureString(this.WrappedText).Y + 20;
        this.ItemsOffset = buttonOffset;
        if (this.Page.Items.Length > 0)
            buttonOffset += this.Page.Items.Length * ItemRowHeight + 14;

        this.Buttons = new List<ClickableComponent>();
        for (int i = 0; i < this.Page.Choices.Length; i++)
        {
            string label = Game1.parseText(this.Page.Choices[i].Label, font, textWidth - 24);
            int height = (int)font.MeasureString(label).Y + 16;
            this.Buttons.Add(new ClickableComponent(new Rectangle(Padding, buttonOffset, textWidth, height), label)
            {
                myID = FirstButtonId + i,
                upNeighborID = i > 0 ? FirstButtonId + i - 1 : -1,
                downNeighborID = i < this.Page.Choices.Length - 1 ? FirstButtonId + i + 1 : -1
            });
            buttonOffset += height + 6;
        }

        int boxHeight = buttonOffset + Padding - 6;
        this.Box = new Rectangle(this.width - boxWidth - Math.Max(16, (int)(this.width * 0.03f)), Math.Max(8, (this.height - boxHeight) / 2), boxWidth, boxHeight);
        foreach (ClickableComponent button in this.Buttons)
            button.bounds.Offset(this.Box.X, this.Box.Y);
    }

    private void ResetSnap()
    {
        if (!Game1.options.SnappyMenus)
            return;
        this.populateClickableComponentList();
        this.snapToDefaultClickableComponent();
    }

    private void DrawScene(SpriteBatch b)
    {
        if (this.WakeUp != null)
        {
            this.WakeUp.Draw(b, this.width, this.height);
            return;
        }

        float fade = (float)Math.Clamp(this.Elapsed / DoorStart, 0, 1);
        Fill(b, new Rectangle(0, 0, this.width, this.height), Color.Black * (this.StartsBlack ? 1 : Math.Min(1, fade * 2)));

        // cover the screen with the room, cropping whatever doesn't fit
        this.LoadDoorFrame((int)((this.Elapsed - DoorStart) / DoorFrameTime));
        Texture2D door = this.DoorTexture!;
        float scale = Math.Max(this.width / (float)door.Width, this.height / (float)door.Height);
        int roomWidth = (int)Math.Ceiling(door.Width * scale), roomHeight = (int)Math.Ceiling(door.Height * scale);
        Rectangle room = new((this.width - roomWidth) / 2, (this.height - roomHeight) / 2, roomWidth, roomHeight);

        float brightness = fade * CatEntrance.GetLight(this.Elapsed - EntranceStart);
        if (this.DreamStrength > 0)
            Dream.Draw(b, door, room, this.Elapsed / 1000, this.GetDoorDream(), new Vector2(0.5f), Vector2.One, 0, brightness, SamplerState.PointClamp);
        else
            b.Draw(door, room, Color.White * brightness);

        this.DrawDust(b, room);
        this.DrawCat(b, room);

        // title
        float titleFade = (float)Math.Clamp((this.Elapsed - EntranceEnd + 300) / 900, 0, 1);
        if (titleFade > 0)
        {
            string title = this.Kind == CatKind.Devil ? "Meeting a Devil Cat" : "Meeting a Black Cat";
            int y = (int)(this.height * 0.05f);
            Fill(b, new Rectangle(0, y - 20, this.width, 88), Color.Black * (0.55f * titleFade));
            SpriteText.drawStringHorizontallyCenteredAt(b, title, this.width / 2, y, alpha: titleFade, color: Color.White);
        }

        if (this.IntroDone)
            this.DrawPage(b);

        this.drawMouse(b);
    }

    /// <summary>Get how much the door scene warps.</summary>
    private float GetDoorDream()
    {
        return this.DreamStrength * CatEntrance.GetDream(this.Elapsed - EntranceStart);
    }

    /// <summary>Decode a door frame if it isn't the current one.</summary>
    private void LoadDoorFrame(int index)
    {
        index = Math.Clamp(index, 0, this.DoorFrames.Length - 1);
        if (this.DoorTextureIndex == index)
            return;

        // SkiaSharp ships with the game, and decodes faster than Texture2D.FromStream
        using SKCodec codec = SKCodec.Create(new MemoryStream(this.DoorFrames[index]));
        using SKBitmap image = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        this.DoorTexture ??= new Texture2D(Game1.graphics.GraphicsDevice, image.Width, image.Height);
        byte[] pixels = image.Bytes;
        DoorLight.Darken(pixels, image.Width, image.Height);
        this.DoorTexture.SetData(pixels);
        this.DoorTextureIndex = index;
    }

    /// <summary>Draw dust floating in the light from the hall.</summary>
    private void DrawDust(SpriteBatch b, Rectangle room)
    {
        float light = (float)Math.Clamp((this.Elapsed - EntranceStart + 900) / 1500, 0, 1) * CatEntrance.GetLight(this.Elapsed - EntranceStart);
        if (light <= 0)
            return;

        double seconds = this.Elapsed / 1000;
        for (int i = 0; i < 45; i++)
        {
            double seed = i * 0.6180339887;
            double x = 0.42 + 0.17 * ((seed * 7.3 + seconds * 0.006 + Math.Sin(seconds * 0.35 + i) * 0.03 + 1) % 1);
            double y = 0.1 + 0.75 * ((seed * 3.1 + seconds * (0.008 + i % 5 * 0.002)) % 1);
            float glow = (float)(0.16 + 0.14 * Math.Sin(seconds * 0.9 + i * 2.4)) * light;
            int size = Math.Max(1, room.Height / 180);
            Fill(b, new Rectangle(room.X + (int)(room.Width * x), room.Y + (int)(room.Height * y), size, size), new Color(205, 220, 255) * glow);
        }
    }

    private void DrawCat(SpriteBatch b, Rectangle room)
    {
        if (this.Elapsed < EntranceStart)
            return;

        double seconds = this.Elapsed / 1000;
        if (!this.IntroDone)
        {
            CatEntrance.Draw(b, this.Cat, this.Kind, room, this.Elapsed - EntranceStart, seconds, this.DreamStrength);
            return;
        }

        // 0 is far down the hall, and 1 is on the threshold
        double walked = 1;
        int frame = this.Kind == CatKind.Black && this.Elapsed % 3200 > 3050 ? CatSprites.BlinkFrame : CatSprites.SitFrame; // the devil cat never blinks
        if (this.LeaveStart != null)
        {
            walked = 1 - (this.Elapsed - this.LeaveStart.Value) / LeaveTime;
            if (walked <= 0)
                return;
            frame = 8 + (int)(this.Elapsed / 140) % 4;
        }

        float near = (float)(walked * walked); // perspective: it seems to slow down as it gets further away
        CatEntrance.DrawCat(b, this.Cat, CatEntrance.GetCatArea(room, near, seconds, this.GetDoorDream()), frame, near, (float)Math.Clamp(walked * 5, 0, 1));
    }

    private void DrawPage(SpriteBatch b)
    {
        Fill(b, this.Box, Color.Black * 0.78f);
        Color textColor = new(232, 224, 210);
        b.DrawString(Game1.smallFont, this.WrappedText, new Vector2(this.Box.X + Padding, this.Box.Y + Padding), textColor);

        Vector2 position = new(this.Box.X + Padding, this.Box.Y + this.ItemsOffset);
        foreach (PageItem item in this.Page.Items)
        {
            Hunt.DrawIcon(b, item.Sample, position);
            b.DrawString(Game1.smallFont, item.Text, position + new Vector2(48, 2), item.IsOwned ? new Color(150, 230, 90) : new Color(255, 170, 40));
            position.Y += ItemRowHeight;
        }

        foreach (ClickableComponent button in this.Buttons)
        {
            bool hovered = button.containsPoint(Game1.getMouseX(), Game1.getMouseY());
            Fill(b, button.bounds, Color.White * (hovered ? 0.2f : 0.07f));
            b.DrawString(Game1.smallFont, button.name, new Vector2(button.bounds.X + 12, button.bounds.Y + 10), hovered ? Color.White : textColor);
        }
    }

    private static void Fill(SpriteBatch b, Rectangle area, Color color)
    {
        b.Draw(Game1.staminaRect, area, color);
    }
}
