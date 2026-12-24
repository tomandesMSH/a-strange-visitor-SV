using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.GameData;

namespace AStrangeVisitor;

/// <summary>The warped, dark world and the eerie music shared by the cutscene and the hunt.</summary>
internal static class Nightmare
{
    /// <summary>The music layer. It hides whatever is playing below it, which resumes when the layer is removed.</summary>
    private const MusicContext MusicLayer = MusicContext.MiniGame;

    private const int LightSize = 256;
    private const int LightPixel = 5;
    private static readonly Color Dark = new(5, 6, 18);
    private static Texture2D? LightTexture;
    private static string? Music;

    /// <summary>Whether a hunt needs the game to keep the finished image of the world, so it can be warped.</summary>
    public static bool HuntNeedsWorldImage { get; set; }

    public static void SetMusic(string track)
    {
        if (Music == track)
            return;

        // the game remembers every track the player has heard, but this shouldn't leave anything in the save
        bool wasHeard = Game1.player.songsHeard.Contains(track);
        Game1.changeMusicTrack(track, track_interruptable: false, MusicLayer);
        if (!wasHeard)
            Game1.player.songsHeard.Remove(track);
        Music = track;
    }

    public static void StopMusic()
    {
        Music = null;
        Game1.stopMusicTrack(MusicLayer);
    }

    /// <summary>Draw a warped copy of the world over the real one, with double vision.</summary>
    public static void DrawWorld(SpriteBatch b, int width, int height, double seconds, float strength, Vector2 zoom, float tilt)
    {
        // the finished image of the world, which the game only keeps if it isn't drawing straight to the window
        RenderTarget2D? world = Game1.game1.screen;
        if (strength <= 0 || world == null || world.IsDisposed || Game1.game1.uiScreen == null || !Game1.game1.ShouldDrawOnBuffer())
            return;

        Rectangle area = new(0, 0, width, height);
        Vector2 center = GetPlayerOnScreen() / new Vector2(width, height);
        b.Draw(Game1.staminaRect, area, Color.Black);
        Dream.Draw(b, world, area, seconds, strength, center, zoom, tilt, 1, SamplerState.LinearClamp);
        Dream.Draw(b, world, area, seconds + 2.5, strength * 1.8f, center, zoom * 1.04f, -tilt, 0.3f * Math.Min(1, strength), SamplerState.LinearClamp);
    }

    /// <summary>Darken the world except for a small area around the player.</summary>
    public static void DrawDarkness(SpriteBatch b, int width, int height, float lightScale)
    {
        Vector2 center = GetPlayerOnScreen();
        int size = (int)(LightSize * LightPixel * lightScale);
        Rectangle area = new((int)center.X - size / 2, (int)center.Y - size / 2, size, size);
        b.Draw(GetLightTexture(), area, Color.White);

        Color outside = Dark * 0.97f;
        Fill(b, 0, 0, width, area.Top, outside);
        Fill(b, 0, area.Bottom, width, height, outside);
        Fill(b, 0, Math.Max(0, area.Top), area.Left, Math.Min(height, area.Bottom), outside);
        Fill(b, area.Right, Math.Max(0, area.Top), width, Math.Min(height, area.Bottom), outside);
    }

    private static void Fill(SpriteBatch b, int left, int top, int right, int bottom, Color color)
    {
        if (right > left && bottom > top)
            b.Draw(Game1.staminaRect, new Rectangle(left, top, right - left, bottom - top), color);
    }

    private static Vector2 GetPlayerOnScreen()
    {
        return Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, Game1.player.Position + new Vector2(32, -16)));
    }

    private static Texture2D GetLightTexture()
    {
        if (LightTexture is { IsDisposed: false })
            return LightTexture;

        Color[] pixels = new Color[LightSize * LightSize];
        for (int i = 0; i < pixels.Length; i++)
        {
            float x = i % LightSize - LightSize / 2f + 0.5f, y = i / LightSize - LightSize / 2f + 0.5f;
            float distance = MathF.Sqrt(x * x + y * y) / (LightSize * 0.26f);
            float darkness = MathF.Floor(Math.Min(1, distance) * 9) / 9; // visible steps, like the hall light
            pixels[i] = Dark * MathHelper.Lerp(0.42f, 0.97f, darkness);
        }

        LightTexture = new Texture2D(Game1.graphics.GraphicsDevice, LightSize, LightSize);
        LightTexture.SetData(pixels);
        return LightTexture;
    }
}
