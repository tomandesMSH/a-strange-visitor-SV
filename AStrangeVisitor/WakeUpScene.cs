using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Pathfinding;

namespace AStrangeVisitor;

/// <summary>Plays before the door opens: the player falls asleep, dreams of knocking, and walks to the door in the dark while still lying in bed.</summary>
/// <remarks>
/// This moves the real player around their real house. The game keeps updating the player and location behind a menu, so
/// the player is posed again after each game update. They're back in the exact same spot in bed before the scene ends.
/// </remarks>
internal sealed class WakeUpScene : IDisposable
{
    // timeline in milliseconds
    private const double BlackTime = 1100;
    private const double RoomTime = 4900;
    private const double EyesOpenTime = 6700;
    private const double WalkTime = 7700;
    private const double StopLength = 1700;

    /// <summary>How far along the player stops, and how little they move while the room stretches afterwards.</summary>
    private const double StopAt = 0.55, StretchDistance = 0.08;
    private const double FadeOutLength = 1000;
    private const double SilenceLength = 700;
    private static readonly double[] Knocks = { 2500, 3150, 3800 };

    private const double StepFrameTime = 260;

    /// <summary>How often the sleeping body glitches, and for how long.</summary>
    private const double GlitchInterval = 1800, GlitchLength = 500;

    /// <summary>The walking animation frames when facing down, sideways, and up.</summary>
    private static readonly int[] DownFrames = { 1, 0, 2, 0 }, SideFrames = { 7, 6, 8, 6 }, UpFrames = { 13, 12, 14, 12 };

    private readonly GameLocation Location;
    private readonly List<Vector2> Path;
    private readonly float PathLength;
    private readonly double WalkLength;

    /// <summary>How long the room keeps the player from getting any closer to the door.</summary>
    private readonly double StretchLength;
    private readonly float Strength;

    // the state to restore
    private readonly Vector2 OldPosition;
    private readonly int OldDirection;
    private readonly Vector2 OldTouchTile;
    private readonly bool OldItemStowed;

    private double Elapsed;
    private int KnocksPlayed;
    private int LastStep = -1;
    private bool PlayedLastKnock;
    private bool IsRestored;

    private double ArriveTime => WalkTime + this.WalkLength + this.StretchLength + StopLength;

    public bool IsDone => this.Elapsed >= this.ArriveTime + FadeOutLength + SilenceLength;

    /// <summary>How far through the stretched part of the walk the player is, rising from 0 to 1 and back.</summary>
    private float Stretch => this.StretchLength == 0 ? 0 : (float)Math.Sin(Math.PI * Math.Clamp((this.GetWalkedTime() - this.WalkLength * StopAt) / this.StretchLength, 0, 1));

    private WakeUpScene(GameLocation location, List<Vector2> path, float strength)
    {
        Farmer player = Game1.player;
        this.Location = location;
        this.Path = path;
        for (int i = 1; i < path.Count; i++)
            this.PathLength += Vector2.Distance(path[i - 1], path[i]);

        // a slow walk, but don't let it drag on in a big house
        float tiles = this.PathLength / Game1.tileSize;
        this.WalkLength = tiles / Math.Clamp(tiles / 8, 1.7f, 3.2f) * 1000;

        this.Strength = strength;
        this.StretchLength = strength > 0 ? 4500 : 0;

        this.OldPosition = player.Position;
        this.OldDirection = player.FacingDirection;
        this.OldTouchTile = location.lastTouchActionLocation;
        this.OldItemStowed = player.netItemStowed.Value;
    }

    /// <summary>Create the scene if the player is at home and can walk from the bed to the door.</summary>
    /// <param name="strength">How dreamlike it looks, or 0 for a normal room.</param>
    public static WakeUpScene? TryCreate(float strength)
    {
        Farmer player = Game1.player;
        if (Game1.currentLocation is not FarmHouse house)
            return null;

        Vector2 start = player.isInBed.Value ? player.Position : house.GetPlayerBedSpot().ToVector2() * Game1.tileSize;
        Point startTile = player.isInBed.Value ? player.TilePoint : house.GetPlayerBedSpot();
        Stack<Point>? tiles = PathFindController.findPath(startTile, house.getEntryLocation(), PathFindController.isAtEndPoint, house, player, 3000);
        if (tiles == null || tiles.Count < 3)
            return null;

        List<Vector2> path = tiles.Select(p => p.ToVector2() * Game1.tileSize).ToList();
        path[0] = start;
        return new WakeUpScene(house, path, strength);
    }

    public void Update(double milliseconds)
    {
        this.Elapsed += milliseconds;

        if (this.KnocksPlayed < Knocks.Length && this.Elapsed >= Knocks[this.KnocksPlayed])
        {
            this.KnocksPlayed++;
            Game1.playSound("woodyHit", this.GetPitch(this.KnocksPlayed * 0.25f)); // each one sounds further away
        }

        // halfway there, whatever is outside knocks once more
        if (!this.PlayedLastKnock && this.Elapsed >= WalkTime + this.WalkLength * StopAt + StopLength * 0.4)
        {
            this.PlayedLastKnock = true;
            Game1.playSound("woodyHit", this.GetPitch(1));
        }

        // otherwise stepping off the bed could trigger its question again
        if (!this.IsRestored)
            this.Location.lastTouchActionLocation = Game1.player.Tile;

        if (this.Elapsed >= this.ArriveTime + FadeOutLength)
            this.Dispose();
    }

    /// <summary>Pose the player. This must run after the game's own update, which resets idle players.</summary>
    public void PosePlayer()
    {
        if (this.IsRestored || this.Elapsed < BlackTime)
            return;

        Farmer player = Game1.player;
        player.netItemStowed.Value = true; // no carrying a cauliflower to the door
        player.UpdateItemStow();

        double walked = this.GetWalkedTime();
        (Vector2 position, int direction) = this.GetPathPosition((float)this.GetProgress(walked) * this.PathLength);
        bool isWalking = this.Elapsed >= WalkTime && walked < this.WalkLength + this.StretchLength && !this.IsStopped();

        player.Position = position;
        player.faceDirection(this.Elapsed < WalkTime ? Game1.down : direction);

        int[] frames = player.FacingDirection switch { Game1.up => UpFrames, Game1.down => DownFrames, _ => SideFrames };
        int step = (int)(walked / StepFrameTime);
        player.FarmerSprite.setCurrentSingleFrame(isWalking ? frames[step % 4] : frames[1], flip: player.FacingDirection == Game1.left);
        player.FarmerSprite.UpdateSourceRect();
        if (isWalking && step != this.LastStep)
        {
            this.LastStep = step;
            if (step % 2 == 0)
                Game1.playSound("woodyStep", this.GetPitch(this.Stretch));
        }

        player.currentEyes = this.Elapsed < EyesOpenTime ? 1 : 0;
        player.blinkTimer = -4000;
    }

    /// <summary>Draw the player still asleep in bed after they got up, twitching and glitching now and then. This must run while the game is drawing the world.</summary>
    public void DrawSleeper(SpriteBatch b)
    {
        if (this.IsRestored || this.Strength <= 0 || this.Elapsed < WalkTime)
            return;

        Farmer player = Game1.player;
        bool glitch = (this.Elapsed - WalkTime) % GlitchInterval > GlitchInterval - GlitchLength;
        int step = (int)(this.Elapsed / 80);
        try
        {
            player.Position = this.Path[0];
            player.faceDirection(Game1.down);
            player.FarmerSprite.setCurrentSingleFrame(DownFrames[1]);
            player.FarmerSprite.UpdateSourceRect();
            player.currentEyes = 1;
            if (glitch)
            {
                // colored copies split off to the sides
                int split = 8 + step % 3 * 8;
                this.DrawSleeperCopy(b, new Vector2(-split, step % 2 * 4), new Color(190, 90, 255) * 0.5f);
                this.DrawSleeperCopy(b, new Vector2(split, step % 2 * -4), new Color(90, 255, 170) * 0.5f);

                // the body twitches, and its eyes open
                player.Position += new Vector2((step * 7 % 5 - 2) * 4, 0);
                player.currentEyes = step % 4 == 0 ? 1 : 0;
                if (step % 5 == 0)
                {
                    player.faceDirection(Game1.up);
                    player.FarmerSprite.setCurrentSingleFrame(UpFrames[1]);
                    player.FarmerSprite.UpdateSourceRect();
                }
            }
            player.draw(b);
        }
        finally
        {
            this.PosePlayer();
        }
    }

    private void DrawSleeperCopy(SpriteBatch b, Vector2 offset, Color color)
    {
        Farmer player = Game1.player;
        Vector2 origin = new(0, (128 - player.GetBoundingBox().Height / 2) / 4f + 4);
        player.FarmerRenderer.draw(
            b, new FarmerSprite.AnimationFrame(DownFrames[1], 100, false, false), DownFrames[1], new Rectangle(0, 0, 16, 32),
            Game1.GlobalToLocal(Game1.viewport, player.Position + offset), origin, player.StandingPixel.Y / 10000f - 0.0005f, Game1.down, color, 0, 1, player
        );
    }

    public void Draw(SpriteBatch b, int width, int height)
    {
        // black while asleep, and again after reaching the door
        double black = this.Elapsed < RoomTime
            ? this.Elapsed / BlackTime
            : Math.Max(1 - (this.Elapsed - RoomTime) / 1500, (this.Elapsed - this.ArriveTime) / FadeOutLength);
        float blackness = (float)Math.Clamp(black, 0, 1);

        if (blackness < 1 && this.Elapsed >= RoomTime)
        {
            this.DrawDream(b, width, height);
            Nightmare.DrawDarkness(b, width, height, 1 + 0.08f * Math.Min(1, this.Strength) * MathF.Sin((float)this.Elapsed / 900)); // the light breathes
        }
        b.Draw(Game1.staminaRect, new Rectangle(0, 0, width, height), Color.Black * blackness);
    }

    /// <summary>Put the player back exactly where they were.</summary>
    public void Dispose()
    {
        if (this.IsRestored)
            return;
        this.IsRestored = true;

        Farmer player = Game1.player;
        player.Position = this.OldPosition;
        player.faceDirection(this.OldDirection);
        player.netItemStowed.Value = this.OldItemStowed;
        player.UpdateItemStow();
        this.Location.lastTouchActionLocation = this.OldTouchTile == Vector2.Zero ? player.Tile : this.OldTouchTile;
    }

    private bool IsStopped()
    {
        double stop = WalkTime + this.WalkLength * StopAt;
        return this.Elapsed >= stop && this.Elapsed < stop + StopLength;
    }

    /// <summary>Get the time spent walking, without the stop along the way.</summary>
    private double GetWalkedTime()
    {
        double time = this.Elapsed - WalkTime;
        double stop = this.WalkLength * StopAt;
        if (time > stop)
            time = Math.Max(stop, time - StopLength);
        return Math.Clamp(time, 0, this.WalkLength + this.StretchLength);
    }

    /// <summary>Get how far along the path the player is, from 0 to 1.</summary>
    private double GetProgress(double walked)
    {
        double stop = this.WalkLength * StopAt;
        if (walked <= stop || this.StretchLength == 0)
            return walked / this.WalkLength;

        double stretched = StopAt + StretchDistance * Math.Min(1, (walked - stop) / this.StretchLength);
        double rest = Math.Max(0, walked - stop - this.StretchLength) / (this.WalkLength - stop);
        return stretched + (1 - StopAt - StretchDistance) * rest;
    }

    /// <summary>Get a sound pitch, where 1200 is normal and 0 is an octave lower.</summary>
    private int GetPitch(float depth)
    {
        return (int)(1200 - 900 * depth * Math.Min(1, this.Strength));
    }

    private (Vector2 Position, int Direction) GetPathPosition(float distance)
    {
        for (int i = 1; i < this.Path.Count; i++)
        {
            Vector2 from = this.Path[i - 1], to = this.Path[i];
            float length = Vector2.Distance(from, to);
            if (distance > length && i < this.Path.Count - 1)
            {
                distance -= length;
                continue;
            }

            Vector2 change = to - from;
            int direction = Math.Abs(change.X) > Math.Abs(change.Y)
                ? change.X > 0 ? Game1.right : Game1.left
                : change.Y < 0 ? Game1.up : Game1.down;
            return (length == 0 ? to : Vector2.Lerp(from, to, Math.Min(1, distance / length)), direction);
        }
        return (this.Path[^1], Game1.down);
    }

    /// <summary>Draw a warped copy of the room over the real one.</summary>
    private void DrawDream(SpriteBatch b, int width, int height)
    {
        double seconds = this.Elapsed / 1000;
        float stretch = this.Stretch;
        float buildUp = (float)Math.Clamp((this.Elapsed - RoomTime) / (WalkTime + this.WalkLength * StopAt - RoomTime), 0, 1);
        float strength = this.Strength * (0.4f + 0.6f * buildUp + 0.6f * stretch);

        Vector2 zoom = new(1 + 0.03f * this.Strength * MathF.Sin((float)seconds * 0.8f), 1 + 0.6f * this.Strength * stretch);
        float tilt = 0.035f * strength * MathF.Sin((float)seconds * 0.5f);
        Nightmare.DrawWorld(b, width, height, seconds, strength, zoom, tilt);
    }
}
