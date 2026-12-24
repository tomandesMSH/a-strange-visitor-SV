using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace AStrangeVisitor;

/// <summary>How a cat gets from the empty hall to the threshold: the light keeps dying, and then something leaps at the player.</summary>
/// <remarks>All times are in milliseconds since the door is open. The light always fades, so nothing flashes.</remarks>
internal static class CatEntrance
{
    private const double FadeLength = 250;
    private const double FirstDark = 800, FirstLight = 1800;
    private const double SecondDark = 2600, SecondLight = 3600;
    private const double LastDark = 4500;
    private const double LeapStart = 6100, LeapEnd = 6480;
    private const double EyesReturn = 7300, LastLight = 7800;

    /// <summary>How long the entrance takes.</summary>
    public const double Length = LastLight + 600;

    /// <summary>The top of the doorway, as a fraction of the room height.</summary>
    private const float Lintel = 0.068f;

    /// <summary>Get the sounds to play, in order. A pitch of 1200 is normal, and 0 is an octave lower.</summary>
    public static IEnumerable<(double Time, string Cue, int Pitch)> GetSounds(CatKind kind)
    {
        // a slow heartbeat in the dark
        foreach (double start in new[] { FirstDark, SecondDark, LastDark, LastDark + 800 })
        {
            yield return (start + 200, "thudStep", 100);
            yield return (start + 480, "thudStep", 0);
        }
        if (kind == CatKind.Black)
            yield return (LastDark + 1150, "woodyHit", 500); // it drops to the floor
        yield return (LeapStart, "cat", 100);
        yield return (LeapStart + 30, "batScreech", 500);
        yield return (LastLight + 100, "cat", 1200);
    }

    /// <summary>Get how bright the hall is, from 0 to 1.</summary>
    public static float GetLight(double time)
    {
        double dark = Math.Max(GetDark(FirstDark, FirstLight), Math.Max(GetDark(SecondDark, SecondLight), GetDark(LastDark, LastLight)));
        return (float)(1 - dark);

        double GetDark(double from, double to) => Math.Min(Math.Clamp((time - from) / FadeLength, 0, 1), Math.Clamp(1 - (time - to) / FadeLength, 0, 1));
    }

    /// <summary>Get how much the room warps. It gets worse until the leap, and then calms down so the text is easy to read.</summary>
    public static float GetDream(double time)
    {
        return time < LeapEnd ? MathHelper.Lerp(0.9f, 1.8f, (float)Math.Clamp(time / LeapStart, 0, 1)) : 0.45f;
    }

    /// <summary>Get where a cat's sprite goes.</summary>
    /// <param name="near">0 is far down the hall, and 1 is on the threshold.</param>
    /// <param name="dream">How much the room is warped, so the cat stays on the floor.</param>
    public static Rectangle GetCatArea(Rectangle room, float near, double seconds, float dream)
    {
        int size = (int)MathHelper.Lerp(room.Height * 0.1f, room.Height * 0.36f, near);
        float feet = MathHelper.Lerp(0.56f, 0.87f, near);
        Vector2 sway = Dream.GetOffset(new Vector2(0.5f, feet), seconds, dream);
        int footPixels = size * 2 / CatSprites.FrameSize; // empty space below the feet
        return new Rectangle(
            room.X + room.Width / 2 - size / 2 - (int)(sway.X * room.Width),
            room.Y + (int)((feet - sway.Y) * room.Height) - size + footPixels,
            size, size
        );
    }

    /// <summary>Draw a cat on the floor, with a shadow falling toward the player because the light is behind it.</summary>
    public static void DrawCat(SpriteBatch b, Texture2D cat, Rectangle area, int frame, float near, float visible)
    {
        int footPixels = area.Width * 2 / CatSprites.FrameSize;
        b.Draw(cat, new Rectangle(area.X, area.Bottom - footPixels * 3, area.Width, (int)(area.Height * 0.8f)), CatSprites.GetFrame(frame), Color.Black * (0.45f * visible), 0, Vector2.Zero, SpriteEffects.FlipVertically, 0);
        b.Draw(cat, area, CatSprites.GetFrame(frame), Color.Lerp(new Color(120, 132, 165), Color.White, near) * visible);
    }

    public static void Draw(SpriteBatch b, Texture2D cat, CatKind kind, Rectangle room, double time, double seconds, float dreamStrength)
    {
        float light = GetLight(time);
        float dream = GetDream(time) * dreamStrength;
        Color eyes = CatSprites.GetEyeColor(kind);

        // it's just sitting there, as if nothing happened
        if (time >= LeapEnd)
        {
            Rectangle area = GetCatArea(room, 1, seconds, dream);
            DrawCat(b, cat, area, CatSprites.SitFrame, 1, light);
            DrawEyes(b, area, CatSprites.SitFrame, eyes, (float)Math.Clamp((time - EyesReturn) / 200, 0, 1));
            return;
        }

        if (time >= LeapStart)
        {
            DrawLeap(b, cat, room, (float)((time - LeapStart) / (LeapEnd - LeapStart)), GetCatArea(room, 0.8f, seconds, dream), eyes);
            return;
        }

        // the first time the light returns, it's sitting at the far end
        if (time is >= FirstDark + 400 and < SecondDark + 500)
        {
            Rectangle area = GetCatArea(room, 0.32f, seconds, dream);
            DrawCat(b, cat, area, CatSprites.SitFrame, 0.32f, light);
            DrawEyes(b, area, CatSprites.SitFrame, eyes, 1 - light);
        }
        else if (time >= SecondDark + 500 && kind == CatKind.Devil)
            DrawStalking(b, cat, room, time, seconds, dream, light, eyes);
        else if (time >= SecondLight + 250 && kind == CatKind.Black)
            DrawHanging(b, cat, room, time, seconds, dream, light, eyes);
    }

    /// <summary>The devil cat is closer and slowly grows taller. When the light dies again, more eyes open.</summary>
    private static void DrawStalking(SpriteBatch b, Texture2D cat, Rectangle room, double time, double seconds, float dream, float light, Color eyes)
    {
        const float near = 0.68f;
        Rectangle area = GetCatArea(room, near, seconds, dream);
        float grown = (float)Math.Clamp((time - SecondLight) / (LastDark + FadeLength - SecondLight), 0, 1);
        int extra = (int)(area.Height * 0.75f * grown);
        area = new Rectangle(area.X, area.Y - extra, area.Width, area.Height + extra);
        DrawCat(b, cat, area, CatSprites.SitFrame, near, light);
        DrawEyes(b, area, CatSprites.SitFrame, eyes, 1 - light);

        for (int i = 0; i < 22; i++)
        {
            float open = (float)Math.Clamp((time - LastDark - 350 - i * 45) / 180, 0, 1);
            if (open <= 0)
                break;

            // spread evenly, but keep the middle free for the real one
            float x = (0.07f + i * 0.6180340f) % 1, y = 0.08f + 0.84f * ((i * 0.7548777f + 0.2f) % 1);
            if (Math.Abs(x - 0.5f) < 0.1f)
                x += x < 0.5f ? -0.12f : 0.12f;
            Vector2 sway = Dream.GetOffset(new Vector2(x, y), seconds, dream);
            int size = (int)(room.Height * (0.14f + 0.05f * (i % 5)));
            Point center = new(room.X + (int)((x - sway.X) * room.Width), room.Y + (int)((y - sway.Y) * room.Height));
            DrawEyes(b, new Rectangle(center.X - size / 2, center.Y - size / 2, size, size), CatSprites.SitFrame, eyes, 0.8f, open);
        }
    }

    /// <summary>The black cat is gone, then peeks in upside down from above the door, and drops once it's dark.</summary>
    private static void DrawHanging(SpriteBatch b, Texture2D cat, Rectangle room, double time, double seconds, float dream, float light, Color eyes)
    {
        const double dropStart = LastDark + 800, dropEnd = LastDark + 1150;
        int size = (int)(room.Height * 0.36f);
        Vector2 sway = Dream.GetOffset(new Vector2(0.5f, Lintel), seconds, dream);
        int left = room.X + room.Width / 2 - size / 2 - (int)(sway.X * room.Width);
        int top = room.Y + (int)((Lintel - sway.Y) * room.Height);

        // only the part below the door frame is visible
        float peek = (float)Math.Clamp((time - SecondLight - 250) / 450, 0, 1);
        int rows = (int)MathHelper.Lerp(12, 28, peek);
        if (light > 0)
        {
            Rectangle source = CatSprites.GetFrame(CatSprites.SitFrame);
            source.Height = rows;
            b.Draw(cat, new Rectangle(left, top, size, size * rows / CatSprites.FrameSize), source, new Color(200, 206, 225) * light, 0, Vector2.Zero, SpriteEffects.FlipVertically, 0);
        }

        if (light < 1)
        {
            Rectangle hanging = new(left, top - size * (CatSprites.FrameSize - rows) / CatSprites.FrameSize, size, size);
            if (time < dropStart)
                DrawEyes(b, hanging, CatSprites.SitFrame, eyes, 1 - light, flipped: true);
            else
            {
                Rectangle floor = GetCatArea(room, 0.8f, seconds, dream);
                float fallen = (float)Math.Clamp((time - dropStart) / (dropEnd - dropStart), 0, 1);
                Point middle = Vector2.Lerp(hanging.Center.ToVector2(), floor.Center.ToVector2(), fallen * fallen).ToPoint();
                DrawEyes(b, new Rectangle(middle.X - floor.Width / 2, middle.Y - floor.Height / 2, floor.Width, floor.Height), CatSprites.SitFrame, eyes, 1, flipped: fallen < 0.5f);
            }
        }
    }

    /// <summary>The cat jumps at the player's face until there's nothing else to see.</summary>
    private static void DrawLeap(SpriteBatch b, Texture2D cat, Rectangle room, float progress, Rectangle start, Color eyes)
    {
        const int frame = 0;
        float close = progress * progress * progress;
        int width = (int)MathHelper.Lerp(start.Width, room.Height * 5, close);
        int height = (int)(width * (1 + 0.35f * MathF.Sin(MathF.PI * progress))); // stretched out in the air

        // the face rises in an arc, and ends up in the middle of the screen
        Vector2 face = Vector2.Lerp(start.Center.ToVector2(), room.Center.ToVector2(), progress);
        face.Y -= room.Height * 0.12f * MathF.Sin(MathF.PI * progress);
        Rectangle area = new((int)face.X - width / 2, (int)(face.Y - height * (CatSprites.GetEyeRow(frame) + 1) / (float)CatSprites.FrameSize), width, height);

        b.Draw(cat, area, CatSprites.GetFrame(frame), Color.White);
        DrawEyes(b, area, frame, eyes, 1);
        b.Draw(Game1.staminaRect, room, Color.Black * Math.Clamp((progress - 0.75f) * 4, 0, 1));
    }

    /// <summary>Draw only a cat's glowing eyes.</summary>
    /// <param name="area">Where the full sprite would be.</param>
    /// <param name="open">How open the eyes are, from 0 to 1.</param>
    private static void DrawEyes(SpriteBatch b, Rectangle area, int frame, Color color, float visible, float open = 1, bool flipped = false)
    {
        if (visible <= 0)
            return;

        float pixelX = area.Width / (float)CatSprites.FrameSize, pixelY = area.Height / (float)CatSprites.FrameSize;
        float row = CatSprites.GetEyeRow(frame) + 1; // the middle of the eyes
        if (flipped)
            row = CatSprites.FrameSize - row;
        int width = Math.Max(2, (int)Math.Ceiling(pixelX)), height = Math.Max(1, (int)(pixelY * 2 * open));
        foreach (int column in new[] { 14, 18 })
        {
            Rectangle eye = new(area.X + (int)(column * pixelX), area.Y + (int)(row * pixelY) - height / 2, width, height);
            Rectangle glow = eye;
            glow.Inflate(width / 2, width / 2);
            b.Draw(Game1.staminaRect, glow, color * (0.18f * visible));
            b.Draw(Game1.staminaRect, eye, color * visible);
        }
    }
}
