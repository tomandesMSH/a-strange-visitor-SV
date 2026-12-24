using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace AStrangeVisitor;

internal enum CatKind { Black, Devil }

/// <summary>Creates placeholder cat sprites by recoloring the game's own cat at runtime.</summary>
internal static class CatSprites
{
    public const int FrameSize = 32;
    public const int SitFrame = 18;
    public const int BlinkFrame = 19;

    /// <summary>The top pixel of the eyes in each front-facing frame. Eyes are two pixels high, at X positions 14 and 18.</summary>
    private static readonly Dictionary<int, int> EyeRows = new() { [0] = 23, [1] = 24, [2] = 23, [3] = 24, [SitFrame] = 18 };

    private static readonly Dictionary<CatKind, Texture2D> Cache = new();

    public static Texture2D Get(CatKind kind)
    {
        if (!Cache.TryGetValue(kind, out Texture2D? texture) || texture.IsDisposed)
            Cache[kind] = texture = Create(kind);
        return texture;
    }

    public static Rectangle GetFrame(int frame)
    {
        return new Rectangle(frame % 4 * FrameSize, frame / 4 * FrameSize, FrameSize, FrameSize);
    }

    private static Texture2D Create(CatKind kind)
    {
        Texture2D source = Game1.content.Load<Texture2D>("Animals/cat");
        Color[] pixels = new Color[source.Width * source.Height];
        source.GetData(pixels);

        for (int i = 0; i < pixels.Length; i++)
        {
            Color pixel = pixels[i];
            if (pixel.A < 255)
                continue; // transparent, or the shadow

            float light = (pixel.R * 0.3f + pixel.G * 0.6f + pixel.B * 0.1f) / 255f;
            pixels[i] = kind == CatKind.Black
                ? new Color(0.05f + light * 0.24f, 0.05f + light * 0.23f, 0.08f + light * 0.32f)
                : new Color(0.12f + light * 0.75f, 0.01f + light * 0.12f, 0.04f + light * 0.12f);
        }

        Color eyes = kind == CatKind.Black ? new Color(150, 230, 90) : new Color(255, 225, 40);
        foreach ((int frame, int row) in EyeRows)
        {
            Rectangle area = GetFrame(frame);
            foreach (int x in new[] { 14, 18 })
            {
                for (int y = row; y < row + 2; y++)
                {
                    int index = (area.Y + y) * source.Width + area.X + x;
                    if (index < pixels.Length)
                        pixels[index] = eyes;
                }
            }
        }

        Texture2D result = new(Game1.graphics.GraphicsDevice, source.Width, source.Height);
        result.SetData(pixels);
        return result;
    }
}
