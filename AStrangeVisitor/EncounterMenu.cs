using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace AStrangeVisitor;

/// <summary>The full-screen encounter: the room goes dark, a door opens, and something is out there.</summary>
/// <remarks>The game pauses time while a menu is open in singleplayer.</remarks>
internal sealed class EncounterMenu : IClickableMenu
{
    // timeline in milliseconds
    private const double DoorStart = 600;
    private const double WalkEnd = 2700;

    private readonly CatKind Kind;

    private double Elapsed;

    private bool IntroDone => this.Elapsed >= WalkEnd;

    public EncounterMenu(CatKind kind)
        : base(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height)
    {
        this.Kind = kind;
    }

    public override void update(GameTime time)
    {
        base.update(time);
        this.Elapsed += time.ElapsedGameTime.TotalMilliseconds;
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (this.IntroDone)
            this.exitThisMenu(playSound: false);
    }

    public override void draw(SpriteBatch b)
    {
        this.DrawScene(b);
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

        this.drawMouse(b);
    }

    private static void Fill(SpriteBatch b, Rectangle area, Color color)
    {
        b.Draw(Game1.staminaRect, area, color);
    }
}
