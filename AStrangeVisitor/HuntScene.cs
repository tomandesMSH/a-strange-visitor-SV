using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Extensions;

namespace AStrangeVisitor;

/// <summary>What the player sees and hears while gathering a cheat code: they're awake, but the nightmare isn't over.</summary>
/// <remarks>All of this is only drawn. The cat doesn't exist in the world, so nothing can get into the save.</remarks>
internal sealed class HuntScene
{
    private const double WakeTime = 2600;
    private const double DarkFade = 300, DarkLength = 1700;
    private const double LeapLength = 380, BlackEnd = LeapLength + 900, EndLength = BlackEnd + 1200;

    /// <summary>Sounds from somewhere in the dark, with their pitch.</summary>
    private static readonly (string Cue, int Pitch)[] Noises = { ("doorCreak", 300), ("woodyHit", 200), ("woodyStep", 200), ("cat", 0) };

    private readonly Random Random = new();
    private readonly List<Watcher> Watchers = new();
    private readonly float Strength;

    private double Elapsed;
    private double? LeapStart;

    /// <summary>How close the time is to running out, from 0 to 1.</summary>
    private float Urgency;

    private double NextWatcher = WakeTime + 3000;
    private double NextNoise = WakeTime + 9000;
    private double DarkStart = WakeTime + 14000;

    // the cat which appears when the light returns
    private bool MovedCat;
    private GameLocation? CatLocation;
    private Vector2 CatTile;
    private double CatStart;

    public bool IsAwake => this.Elapsed >= WakeTime;
    public bool IsDone => this.Elapsed >= this.LeapStart + EndLength;

    public HuntScene(float strength)
    {
        this.Strength = strength;
    }

    /// <summary>Time ran out, so the cat comes to the player instead.</summary>
    public void Leap()
    {
        this.LeapStart = this.Elapsed;
        this.CatLocation = null;
        this.Watchers.Clear();
        Game1.playSound("cat", 100);
        Game1.playSound("batScreech", 500);
    }

    public void Update(double milliseconds, float urgency)
    {
        this.Elapsed += milliseconds;
        this.Urgency = urgency;
        Nightmare.SetMusic(this.LeapStart == null ? "Upper_Ambient" : "none");
        if (this.LeapStart != null)
            return;

        if (this.Elapsed >= this.NextNoise)
        {
            this.NextNoise = this.Elapsed + this.Random.Next(9000, 20000) * (1 - 0.5 * urgency);
            (string cue, int pitch) = this.Random.ChooseFrom(Noises);
            Game1.playSound(cue, pitch);
        }

        this.UpdateWatchers();
        this.UpdateCat();
    }

    /// <summary>Draw the cat. This must run while the game is drawing the world.</summary>
    public void DrawInWorld(SpriteBatch b)
    {
        if (this.LeapStart != null)
            return;

        if (this.CatLocation == Game1.currentLocation)
        {
            Rectangle area = this.GetCatArea();
            Vector2 position = Game1.GlobalToLocal(Game1.viewport, new Vector2(area.X, area.Y));
            Rectangle local = new((int)position.X, (int)position.Y, area.Width, area.Height);
            float depth = (this.CatTile.Y * Game1.tileSize + 40) / 10000f;
            b.Draw(CatSprites.Get(CatKind.Devil), local, CatSprites.GetFrame(CatSprites.SitFrame), Color.White, 0, Vector2.Zero, SpriteEffects.None, depth);
        }
    }

    /// <summary>Turn the finished image of the world into a nightmare. This must run before the HUD and menus are drawn, so those stay readable.</summary>
    public void DrawBehindHud(SpriteBatch b)
    {
        if (this.LeapStart != null)
            return;

        int width = Game1.uiViewport.Width, height = Game1.uiViewport.Height;
        double seconds = this.Elapsed / 1000;
        float strength = this.GetWarp();
        Nightmare.DrawWorld(b, width, height, seconds, strength, Vector2.One, 0.02f * strength * MathF.Sin((float)seconds * 0.5f));

        // the light gets smaller as time runs out
        float size = MathHelper.Lerp(1.6f, 1.05f, this.Urgency) * (1 + 0.06f * MathF.Sin((float)seconds * MathHelper.Lerp(1.1f, 3, this.Urgency)));
        Nightmare.DrawDarkness(b, width, height, size);

        float dark = this.GetDark();
        Fill(b, width, height, Color.Black * (0.97f * dark));

        Color eyes = CatSprites.GetEyeColor(CatKind.Devil);
        foreach (Watcher watcher in this.Watchers)
        {
            float open = (float)Math.Clamp(Math.Min((this.Elapsed - watcher.Start) / 250, (watcher.End - this.Elapsed) / 150), 0, 1);
            if (open > 0)
                CatEntrance.DrawEyes(b, this.GetScreenArea(new Rectangle((int)watcher.Position.X - 64, (int)watcher.Position.Y - 64, 128, 128)), CatSprites.SitFrame, eyes, 0.85f, open);
        }
        if (this.CatLocation == Game1.currentLocation)
            CatEntrance.DrawEyes(b, this.GetScreenArea(this.GetCatArea()), CatSprites.SitFrame, eyes, 1);

        // opening your eyes
        Fill(b, width, height, Color.Black * (float)Math.Clamp((WakeTime - this.Elapsed) / 1800, 0, 1));
    }

    /// <summary>Draw what covers everything, including the HUD and menus.</summary>
    public void DrawInFront(SpriteBatch b)
    {
        if (this.LeapStart == null)
            return;

        int width = Game1.uiViewport.Width, height = Game1.uiViewport.Height;
        double time = this.Elapsed - this.LeapStart.Value;
        Fill(b, width, height, Color.Black * (float)Math.Clamp(1 - (time - BlackEnd) / (EndLength - BlackEnd), 0, 1));
        if (time < LeapLength)
        {
            Rectangle screen = new(0, 0, width, height);
            CatEntrance.DrawLeap(b, CatSprites.Get(CatKind.Devil), screen, (float)(time / LeapLength), CatEntrance.GetCatArea(screen, 0.8f, 0, 0), CatSprites.GetEyeColor(CatKind.Devil));
        }
    }

    /// <summary>Open eyes just outside the light, and close them if the player gets near.</summary>
    private void UpdateWatchers()
    {
        this.Watchers.RemoveAll(p => p.End <= this.Elapsed || p.Location != Game1.currentLocation);
        foreach (Watcher watcher in this.Watchers)
        {
            if (Vector2.Distance(watcher.Position, Game1.player.Position) < 210)
                watcher.End = Math.Min(watcher.End, this.Elapsed + 150);
        }

        if (this.Elapsed < this.NextWatcher)
            return;
        this.NextWatcher = this.Elapsed + MathHelper.Lerp(4500, 450, this.Urgency) * (0.6 + this.Random.NextDouble() * 0.8);
        float angle = (float)(this.Random.NextDouble() * Math.PI * 2);
        Vector2 position = Game1.player.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * this.Random.Next(330, 560);
        this.Watchers.Add(new Watcher(Game1.currentLocation, position, this.Elapsed) { End = this.Elapsed + this.Random.Next(2200, 4800) });
    }

    /// <summary>Let the light die now and then, and move the cat while it's dark.</summary>
    private void UpdateCat()
    {
        // it's gone when you get to it
        if (this.CatLocation != null && (this.CatLocation != Game1.currentLocation || Vector2.Distance(this.CatTile, Game1.player.Tile) < 1.8f))
            this.CatLocation = null;

        double time = this.Elapsed - this.DarkStart;
        if (time >= 0 && !this.MovedCat && time >= DarkFade)
        {
            this.MovedCat = true;
            Game1.playSound("thudStep", 100);
            this.CatLocation = null;
            if (this.FindCatTile() is Vector2 tile)
            {
                this.CatLocation = Game1.currentLocation;
                this.CatTile = tile;
                this.CatStart = this.Elapsed;
            }
        }
        if (time >= DarkLength)
        {
            this.MovedCat = false;
            this.DarkStart = this.Elapsed + this.Random.Next(16000, 26000) * (1 - 0.55 * this.Urgency);
        }
    }

    /// <summary>Find a free tile at the edge of the light, closer when there's less time left.</summary>
    private Vector2? FindCatTile()
    {
        GameLocation location = Game1.currentLocation;
        Vector2 player = Game1.player.Tile;
        float farthest = MathHelper.Lerp(4.5f, 3.2f, this.Urgency);
        List<Vector2> tiles = new();
        for (int x = -5; x <= 5; x++)
        {
            for (int y = -4; y <= 4; y++)
            {
                Vector2 tile = player + new Vector2(x, y);
                float distance = Vector2.Distance(tile, player);
                if (distance >= 2.2f && distance <= farthest && location.isTileOnMap(tile) && location.CanItemBePlacedHere(tile))
                    tiles.Add(tile);
            }
        }
        return tiles.Count > 0 ? this.Random.ChooseFrom(tiles) : null;
    }

    /// <summary>Get where the cat is in the world. It slowly grows taller while the player doesn't come closer.</summary>
    private Rectangle GetCatArea()
    {
        const int size = CatSprites.FrameSize * Game1.pixelZoom;
        int extra = (int)(size * 0.9 * Math.Clamp((this.Elapsed - this.CatStart - DarkLength) / 12000, 0, 1));
        return new Rectangle((int)this.CatTile.X * Game1.tileSize - 32, (int)this.CatTile.Y * Game1.tileSize - 72 - extra, size, size + extra);
    }

    /// <summary>Convert an area in the world to the warped screen.</summary>
    private Rectangle GetScreenArea(Rectangle area)
    {
        Vector2 from = Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, new Vector2(area.X, area.Y)));
        Vector2 to = Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, new Vector2(area.Right, area.Bottom)));
        Vector2 size = to - from, screen = new(Game1.uiViewport.Width, Game1.uiViewport.Height);
        from -= Dream.GetOffset((from + to) / 2 / screen, this.Elapsed / 1000, this.GetWarp()) * screen;
        return new Rectangle(from.ToPoint(), size.ToPoint());
    }

    /// <summary>Get how much the room warps. It stays weak enough that clicking a chest still works.</summary>
    private float GetWarp()
    {
        return Math.Min(1, this.Strength * MathHelper.Lerp(0.4f, 0.8f, this.Urgency));
    }

    private float GetDark()
    {
        double time = this.Elapsed - this.DarkStart;
        return (float)Math.Clamp(Math.Min(time / DarkFade, (DarkLength - time) / DarkFade), 0, 1);
    }

    private static void Fill(SpriteBatch b, int width, int height, Color color)
    {
        if (color.A > 0)
            b.Draw(Game1.staminaRect, new Rectangle(0, 0, width, height), color);
    }

    /// <summary>A pair of eyes in the dark.</summary>
    private sealed record Watcher(GameLocation Location, Vector2 Position, double Start)
    {
        public double End { get; set; }
    }
}
