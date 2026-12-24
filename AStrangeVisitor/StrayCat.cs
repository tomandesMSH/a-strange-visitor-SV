using Microsoft.Xna.Framework;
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

    private readonly IModHelper Helper;
    private readonly IMonitor Monitor;
    private readonly Action OnFound;

    private string? LocationName;
    private Vector2 Tile;

    public StrayCat(IModHelper helper, IMonitor monitor, Action onFound)
    {
        this.Helper = helper;
        this.Monitor = monitor;
        this.OnFound = onFound;

        helper.Events.Display.RenderedStep += this.OnRenderedStep;
        helper.Events.Input.ButtonPressed += this.OnButtonPressed;
        helper.Events.GameLoop.TimeChanged += this.OnTimeChanged;
        helper.Events.GameLoop.DayEnding += (_, _) => this.Remove();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.Remove();
    }

    public void Remove()
    {
        this.LocationName = null;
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
            foreach (Point offset in new[] { new Point(0, -1), new Point(1, 0), new Point(0, 1), new Point(-1, 0) })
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

    private bool IsHere()
    {
        return this.LocationName != null && Context.IsWorldReady && Game1.currentLocation?.NameOrUniqueName == this.LocationName;
    }

    private void OnRenderedStep(object? sender, RenderedStepEventArgs e)
    {
        if (e.Step != RenderSteps.World_Sorted || !this.IsHere() || Game1.eventUp)
            return;

        // the sprite is two tiles wide, with the feet near the bottom
        Vector2 position = Game1.GlobalToLocal(Game1.viewport, this.Tile * Game1.tileSize + new Vector2(-32, -72));
        int frame = Game1.currentGameTime.TotalGameTime.TotalMilliseconds % 3200 > 3050 ? CatSprites.BlinkFrame : CatSprites.SitFrame;
        float depth = (this.Tile.Y * Game1.tileSize + 40) / 10000f;
        e.SpriteBatch.Draw(CatSprites.Get(CatKind.Black), position, CatSprites.GetFrame(frame), Color.White, 0, Vector2.Zero, Game1.pixelZoom, Microsoft.Xna.Framework.Graphics.SpriteEffects.None, depth);
    }

    private void OnButtonPressed(object? sender, ButtonPressedEventArgs e)
    {
        if (!this.IsHere() || !Context.CanPlayerMove || !e.Button.IsActionButton())
            return;

        bool clicked = e.Cursor.GrabTile == this.Tile || e.Cursor.Tile == this.Tile || e.Cursor.Tile == this.Tile - Vector2.UnitY;
        if (!clicked || Vector2.Distance(Game1.player.Tile, this.Tile) > 2)
            return;

        this.Helper.Input.Suppress(e.Button);
        this.Remove();
        Game1.playSound("cat");
        this.OnFound();
    }

    private void OnTimeChanged(object? sender, TimeChangedEventArgs e)
    {
        if (this.LocationName == null)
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
