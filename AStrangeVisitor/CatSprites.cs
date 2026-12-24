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

        Texture2D result = new(Game1.graphics.GraphicsDevice, source.Width, source.Height);
        result.SetData(pixels);
        return result;
    }
}
