using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace AStrangeVisitor;

/// <summary>A button in an encounter.</summary>
/// <param name="Label">The button text.</param>
/// <param name="OnChosen">Applies the choice, and returns the next page or <c>null</c> to end the encounter.</param>
internal sealed record EncounterChoice(string Label, Func<EncounterPage?> OnChosen);

/// <summary>What the cat says, and how the player can respond. The last choice is the one used for Escape / B, so it should be the safe one.</summary>
internal sealed record EncounterPage(string Text, params EncounterChoice[] Choices);

/// <summary>The full-screen encounter: the room goes dark, a door opens, and a cat walks in.</summary>
/// <remarks>The game pauses time while a menu is open in singleplayer.</remarks>
internal sealed class EncounterMenu : IClickableMenu
{
    // timeline in milliseconds
    private const double DoorStart = 600;
    private const double DoorEnd = 1500;
    private const double TitleStart = 1300;
    private const double WalkEnd = 2700;

    private const int ButtonHeight = 52;
    private const int Padding = 28;
    private const int FirstButtonId = 1000;

    private readonly CatKind Kind;
    private readonly IMonitor Monitor;
    private readonly Texture2D Cat;

    private EncounterPage Page;
    private string WrappedText = "";
    private Rectangle Box;
    private double Elapsed;
    private bool PlayedDoorSound;
    private bool PlayedCatSound;
    private bool Failed;

    /// <summary>The visible buttons. This must be a public field so the game finds it for controller navigation.</summary>
    public List<ClickableComponent> Buttons = new();

    private bool IntroDone => this.Elapsed >= WalkEnd;

    public EncounterMenu(CatKind kind, EncounterPage page, IMonitor monitor)
        : base(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height)
    {
        this.Kind = kind;
        this.Page = page;
        this.Monitor = monitor;
        this.Cat = CatSprites.Get(kind);
        this.LayOut();
    }

    public override void update(GameTime time)
    {
        base.update(time);
        if (this.Failed)
        {
            this.exitThisMenu(playSound: false);
            return;
        }

        bool wasDone = this.IntroDone;
        this.Elapsed += time.ElapsedGameTime.TotalMilliseconds;

        if (!this.PlayedDoorSound && this.Elapsed >= DoorStart)
        {
            this.PlayedDoorSound = true;
            Game1.playSound("doorCreak");
        }
        if (!this.PlayedCatSound && this.Elapsed >= DoorEnd)
        {
            this.PlayedCatSound = true;
            Game1.playSound("cat");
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

    private void SkipIntro()
    {
        this.Elapsed = WalkEnd;
        this.PlayedDoorSound = true;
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
        this.LayOut();
        this.ResetSnap();
    }

    private void LayOut()
    {
        this.initialize(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height);

        SpriteFont font = Game1.smallFont;
        int boxWidth = Math.Min(900, this.width - 64);
        this.WrappedText = Game1.parseText(this.Page.Text, font, boxWidth - Padding * 2);
        int textHeight = (int)font.MeasureString(this.WrappedText).Y;
        int boxHeight = Padding * 2 + textHeight + 12 + this.Page.Choices.Length * ButtonHeight;
        int boxY = Math.Min((int)(this.height * 0.66f), this.height - boxHeight - 16);
        this.Box = new Rectangle((this.width - boxWidth) / 2, Math.Max(8, boxY), boxWidth, boxHeight);

        this.Buttons = this.Page.Choices
            .Select((choice, i) => new ClickableComponent(
                new Rectangle(this.Box.X + Padding, this.Box.Y + Padding + textHeight + 12 + i * ButtonHeight, boxWidth - Padding * 2, ButtonHeight - 4),
                choice.Label
            )
            {
                myID = FirstButtonId + i,
                upNeighborID = i > 0 ? FirstButtonId + i - 1 : -1,
                downNeighborID = i < this.Page.Choices.Length - 1 ? FirstButtonId + i + 1 : -1
            })
            .ToList();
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
        // darkness
        float fade = (float)Math.Clamp(this.Elapsed / DoorStart, 0, 1);
        Fill(b, new Rectangle(0, 0, this.width, this.height), Color.Black * (0.93f * fade));

        // door
        int doorHeight = (int)(this.height * 0.36f);
        int doorWidth = (int)(doorHeight * 0.8f);
        Rectangle door = new((this.width - doorWidth) / 2, (int)(this.height * 0.2f), doorWidth, doorHeight);
        int frame = Math.Max(8, doorWidth / 10);
        Color stone = this.Kind == CatKind.Devil ? new Color(92, 28, 30) : new Color(78, 74, 88);
        Color glow = this.Kind == CatKind.Devil ? new Color(130, 20, 16) : new Color(38, 44, 74);
        Fill(b, new Rectangle(door.X - frame, door.Y - frame, door.Width + frame * 2, door.Height + frame), stone * fade);
        Fill(b, door, glow * fade);

        // door panels slide into the walls
        float open = (float)Math.Clamp((this.Elapsed - DoorStart) / (DoorEnd - DoorStart), 0, 1);
        int panel = (int)(door.Width / 2 * (1 - open));
        Color wood = new Color(70, 42, 28) * fade;
        Fill(b, new Rectangle(door.X, door.Y, panel, door.Height), wood);
        Fill(b, new Rectangle(door.Right - panel, door.Y, panel, door.Height), wood);

        // cat walks out of the doorway toward the player
        if (this.Elapsed >= DoorEnd)
        {
            float walk = (float)Math.Clamp((this.Elapsed - DoorEnd) / (WalkEnd - DoorEnd), 0, 1);
            int size = (int)MathHelper.Lerp(doorHeight * 0.4f, doorHeight * 0.8f, walk);
            int feet = (int)MathHelper.Lerp(door.Bottom, door.Bottom + this.height * 0.07f, walk);
            int spriteFrame = !this.IntroDone
                ? (int)(this.Elapsed / 130) % 4
                : this.Elapsed % 3200 > 3050 ? CatSprites.BlinkFrame : CatSprites.SitFrame;
            b.Draw(this.Cat, new Rectangle((this.width - size) / 2, feet - size, size, size), CatSprites.GetFrame(spriteFrame), Color.White);
        }

        // title
        if (this.Elapsed >= TitleStart)
        {
            string title = this.Kind == CatKind.Devil ? "Meeting a Devil Cat" : "Meeting a Black Cat";
            SpriteText.drawStringWithScrollCenteredAt(b, title, this.width / 2, (int)(this.height * 0.05f));
        }

        if (this.IntroDone)
            this.DrawPage(b);

        this.drawMouse(b);
    }

    private void DrawPage(SpriteBatch b)
    {
        SpriteFont font = Game1.smallFont;
        drawTextureBox(b, this.Box.X, this.Box.Y, this.Box.Width, this.Box.Height, Color.White);
        Utility.drawTextWithShadow(b, this.WrappedText, font, new Vector2(this.Box.X + Padding, this.Box.Y + Padding), Game1.textColor);

        foreach (ClickableComponent button in this.Buttons)
        {
            if (button.containsPoint(Game1.getMouseX(), Game1.getMouseY()))
                Fill(b, button.bounds, Color.SaddleBrown * 0.25f);
            int textY = button.bounds.Y + (button.bounds.Height - font.LineSpacing) / 2;
            Utility.drawTextWithShadow(b, "> " + button.name, font, new Vector2(button.bounds.X + 12, textY), Game1.textColor);
        }
    }

    private static void Fill(SpriteBatch b, Rectangle area, Color color)
    {
        b.Draw(Game1.staminaRect, area, color);
    }
}
