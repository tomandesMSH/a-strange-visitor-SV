using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Mods;

namespace AStrangeVisitor;

/// <summary>The black cat hiding somewhere in the valley for a day.</summary>
/// <remarks>It's only drawn, never added to the location as a character, so it can't end up in the save file.</remarks>
internal sealed class StrayCat
{
    private const int HidingSeed = 72102;
    private const int LeaveTime = 2000;
    private const int MinDistanceFromEntrance = 12;

    /// <summary>How long the cat smiles at the player before it runs, in milliseconds.</summary>
    private const double SmileLength = 1300;
    private const double RunSpeed = 9; // tiles per second
    private const int MaxRunLength = 26;
    private const int FadeTiles = 3;

    private static readonly Point[] Directions = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private readonly Action OnFound;

    private string? LocationName;
    private Vector2 Tile;

    /// <summary>The time in milliseconds since the player found the cat, or <c>null</c> while it's hiding.</summary>
    private double? FoundTime;

    /// <summary>The tiles the cat runs along once it's found, starting with its own.</summary>
    private List<Point> Escape = new();

    public StrayCat(IModHelper helper, IMonitor monitor, Action onFound)
    {
        this.Helper = helper;
        this.Monitor = monitor;
        this.OnFound = onFound;

        helper.Events.Display.RenderedStep += this.OnRenderedStep;
        helper.Events.Input.ButtonPressed += this.OnButtonPressed;
        helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
        helper.Events.GameLoop.TimeChanged += this.OnTimeChanged;
        helper.Events.GameLoop.DayEnding += (_, _) => this.Remove();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.Remove();
    }

    public void Remove()
    {
        this.LocationName = null;
        this.FoundTime = null;
    }

    /// <summary>Hide the cat somewhere the player can walk to.</summary>
    /// <returns>The location it's hiding in, or <c>null</c> if there's no good spot.</returns>
    public GameLocation? Hide()
    {
        this.Remove();

        // festivals replace or close some of the maps
        string[] names = Utility.isFestivalDay()
            ? new[] { "Farm", "BusStop" }
            : new[] { "Farm", "BusStop", "Town", "Forest", "Mountain", "Beach" };

        Random random = Utility.CreateDaySaveRandom(HidingSeed);
        foreach (string name in names.OrderBy(_ => random.Next()).ToArray())
        {
            GameLocation? location = Game1.getLocationFromName(name);
            if (location == null)
                continue;

            List<Vector2> spots = GetHidingSpots(location);
            if (spots.Count == 0)
                continue;

            this.LocationName = location.NameOrUniqueName;
            this.Tile = spots[random.Next(spots.Count)];
            this.Monitor.Log($"The stray cat is hiding in {this.LocationName} at {this.Tile}.", LogLevel.Trace);
            return location;
        }

        this.Monitor.Log("Couldn't find a hiding spot for the stray cat.", LogLevel.Warn);
        return null;
    }

    /// <summary>Find tiles which can be walked to from an entrance, are next to something, and aren't right at the entrance.</summary>
    private static List<Vector2> GetHidingSpots(GameLocation location)
    {
        Dictionary<Point, int> distances = new();
        Queue<Point> queue = new();
        foreach (GameLocation other in Game1.locations)
        {
            foreach (Warp warp in other.warps)
            {
                Point entrance = new(warp.TargetX, warp.TargetY);
                if (warp.TargetName == location.Name && location.isTileOnMap(entrance) && distances.TryAdd(entrance, 0))
                    queue.Enqueue(entrance);
            }
        }

        List<Vector2> spots = new();
        while (queue.TryDequeue(out Point tile))
        {
            int openSides = 0;
            foreach (Point offset in Directions)
            {
                Point next = tile + offset;
                if (!IsWalkable(location, next))
                    continue;
                openSides++;
                if (distances.TryAdd(next, distances[tile] + 1))
                    queue.Enqueue(next);
            }

            if (distances[tile] >= MinDistanceFromEntrance && openSides is > 0 and < 4 && location.CanSpawnCharacterHere(tile.ToVector2()))
                spots.Add(tile.ToVector2());
        }
        return spots;
    }

    private static bool IsWalkable(GameLocation location, Point tile)
    {
        Vector2 position = tile.ToVector2();
        return location.isTileOnMap(tile)
            && location.isTilePassable(position)
            && !location.isWaterTile(tile.X, tile.Y)
            && !location.IsTileOccupiedBy(position, CollisionMask.All & ~(CollisionMask.Characters | CollisionMask.Farmers), CollisionMask.All);
    }

    /// <summary>Find a way for the cat to run as far from the player as it can.</summary>
    private static List<Point> GetEscape(GameLocation location, Point start, Point player)
    {
        List<Point> path = Search(avoidPlayer: true);
        return path.Count > FadeTiles ? path : Search(avoidPlayer: false); // cornered, so it slips past the player

        List<Point> Search(bool avoidPlayer)
        {
            Dictionary<Point, (Point From, int Steps)> visited = new() { [start] = (start, 0) };
            Queue<Point> queue = new();
            queue.Enqueue(start);
            Point end = start;
            while (queue.TryDequeue(out Point tile))
            {
                if (GetDistance(tile) > GetDistance(end))
                    end = tile;
                int steps = visited[tile].Steps + 1;
                if (steps > MaxRunLength)
                    continue;
                foreach (Point offset in Directions)
                {
                    Point next = tile + offset;
                    if ((!avoidPlayer || next != player) && !visited.ContainsKey(next) && IsWalkable(location, next))
                    {
                        visited[next] = (tile, steps);
                        queue.Enqueue(next);
                    }
                }
            }

            List<Point> tiles = new() { end };
            while (tiles[^1] != start)
                tiles.Add(visited[tiles[^1]].From);
            tiles.Reverse();
            return tiles;
        }

        float GetDistance(Point tile) => Vector2.Distance(tile.ToVector2(), player.ToVector2());
    }

    private bool IsHere()
    {
        return this.LocationName != null && Context.IsWorldReady && Game1.currentLocation?.NameOrUniqueName == this.LocationName;
    }

    private void OnRenderedStep(object? sender, RenderedStepEventArgs e)
    {
        if (e.Step != RenderSteps.World_Sorted || !this.IsHere() || Game1.eventUp)
            return;

        Vector2 tile = this.Tile;
        int frame = Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 3200 > 3050 ? CatSprites.BlinkFrame : CatSprites.SitFrame;
        float visible = 1;
        if (this.FoundTime is double time)
        {
            frame = CatSprites.SitFrame;
            if (time >= SmileLength)
            {
                double run = Math.Min(GetRunDistance(time), this.Escape.Count - 1);
                int step = Math.Min((int)run, this.Escape.Count - 2);
                if (step < 0)
                    return; // there's nowhere to run

                Point from = this.Escape[step], to = this.Escape[step + 1];
                tile = Vector2.Lerp(from.ToVector2(), to.ToVector2(), (float)(run - step));
                int row = to.Y > from.Y ? 0 : to.X > from.X ? 1 : to.Y < from.Y ? 2 : 3;
                frame = row * 4 + (int)(time / 80) % 4;
                visible = (float)Math.Clamp((this.Escape.Count - 1 - run) / FadeTiles, 0, 1);
            }
        }

        // the sprite is two tiles wide, with the feet near the bottom
        Vector2 position = Game1.GlobalToLocal(Game1.viewport, tile * Game1.tileSize + new Vector2(-32, -72));
        float depth = (tile.Y * Game1.tileSize + 40) / 10000f;
        e.SpriteBatch.Draw(CatSprites.Get(CatKind.Black), position, CatSprites.GetFrame(frame), Color.White * visible, 0, Vector2.Zero, Game1.pixelZoom, SpriteEffects.None, depth);

        if (this.FoundTime < SmileLength)
            DrawSmile(e.SpriteBatch, position + new Vector2(32, -16), this.FoundTime.Value, depth + 0.0001f);
    }

    /// <summary>Draw the game's own happy emote, with the same timing.</summary>
    private static void DrawSmile(SpriteBatch b, Vector2 position, double time, float depth)
    {
        const double openLength = 80, faceLength = 1000;
        int frame = time < openLength ? (int)(time / 20) // the bubble pops up
            : time < openLength + faceLength ? Character.happyEmote + (int)((time - openLength) / 250)
            : 3 - (int)((time - openLength - faceLength) / 20);
        if (frame < 0)
            return;

        Texture2D emotes = Game1.emoteSpriteSheet;
        Rectangle source = new(frame * 16 % emotes.Width, frame * 16 / emotes.Width * 16, 16, 16);
        b.Draw(emotes, position, source, Color.White, 0, Vector2.Zero, Game1.pixelZoom, SpriteEffects.None, depth);
    }

    /// <summary>Get how many tiles the cat has run.</summary>
    private static double GetRunDistance(double time)
    {
        return Math.Max(0, time - SmileLength) / 1000 * RunSpeed;
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (this.FoundTime == null)
            return;

        bool escaped = this.FoundTime >= SmileLength && GetRunDistance(this.FoundTime.Value) >= this.Escape.Count - 1;
        if (escaped || !this.IsHere())
            this.Remove();
        else if (Game1.activeClickableMenu == null)
            this.FoundTime += Game1.currentGameTime.ElapsedGameTime.TotalMilliseconds;
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (this.FoundTime != null || !this.IsHere() || !Context.CanPlayerMove || !e.Button.IsActionButton())
            return;

        bool clicked = e.Cursor.GrabTile == this.Tile || e.Cursor.Tile == this.Tile || e.Cursor.Tile == this.Tile - Vector2.UnitY;
        if (!clicked || Vector2.Distance(Game1.player.Tile, this.Tile) > 2)
            return;

        this.Helper.Input.Suppress(e.Button);
        this.Escape = GetEscape(Game1.currentLocation, this.Tile.ToPoint(), Game1.player.TilePoint);
        this.FoundTime = 0;
        Game1.playSound("cat");
        this.OnFound();
    }

    private void OnTimeChanged(object? sender, TimeChangedEventArgs e)
    {
        if (this.LocationName == null || this.FoundTime != null)
            return;

        if (e.NewTime >= LeaveTime)
        {
            this.Remove();
            Game1.addHUDMessage(new HUDMessage(this.Helper.Translation.Get("stray.gone")) { noIcon = true });
        }
        else if (this.IsHere() && Context.IsPlayerFree && Vector2.Distance(Game1.player.Tile, this.Tile) <= 14)
            Game1.playSound("cat"); // every ten in-game minutes when close
    }
}
