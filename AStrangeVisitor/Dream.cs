using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AStrangeVisitor;

/// <summary>Draws images as if they were seen in a fever dream: swaying, warping, and drifting in color.</summary>
internal static class Dream
{
    private const int Columns = 48;
    private const int Rows = 27;

    private static readonly VertexPositionColorTexture[] Vertices = new VertexPositionColorTexture[(Columns + 1) * (Rows + 1)];
    private static readonly short[] Indices = CreateIndices();
    private static BasicEffect? Effect;

    /// <summary>Get how far the image is shifted at a point, as a fraction of its size.</summary>
    /// <remarks>Everything moves slowly and nothing flashes.</remarks>
    public static Vector2 GetOffset(Vector2 point, double seconds, float strength)
    {
        float t = (float)seconds;
        return new Vector2(
            0.011f * MathF.Sin(point.Y * 8 + t * 0.9f) + 0.005f * MathF.Sin(point.Y * 19 - t * 1.3f + point.X * 5),
            0.012f * MathF.Sin(point.X * 7 - t * 0.7f) + 0.005f * MathF.Sin(point.X * 15 + t * 1.1f + point.Y * 4)
        ) * strength;
    }

    /// <summary>Draw a warped image. The sprite batch is restarted with the game's settings for menus.</summary>
    /// <param name="center">The point which zoom and tilt happen around, as a fraction of the image size.</param>
    /// <param name="zoom">How much to stretch the image in each direction.</param>
    /// <param name="tilt">The rotation in radians.</param>
    public static void Draw(SpriteBatch b, Texture2D image, Rectangle area, double seconds, float strength, Vector2 center, Vector2 zoom, float tilt, float opacity, SamplerState sampler)
    {
        float ratio = area.Width / (float)area.Height;
        float cos = MathF.Cos(tilt), sin = MathF.Sin(tilt);
        for (int row = 0; row <= Rows; row++)
        {
            for (int column = 0; column <= Columns; column++)
            {
                // the mesh stays still and the image moves inside it, so there are never gaps at the edges
                Vector2 point = new(column / (float)Columns, row / (float)Rows);
                Vector2 from = point - center;
                from = new Vector2(from.X * cos - from.Y / ratio * sin, from.X * ratio * sin + from.Y * cos) / zoom;
                Vector2 source = center + from + GetOffset(point, seconds, strength);
                Vector3 position = new(area.X + point.X * area.Width, area.Y + point.Y * area.Height, 0);
                Vertices[row * (Columns + 1) + column] = new(position, GetTint(point, seconds, strength) * opacity, source);
            }
        }

        b.End();
        try
        {
            GraphicsDevice device = b.GraphicsDevice;
            if (Effect == null || Effect.IsDisposed)
                Effect = new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true };
            Effect.Texture = image;
            Effect.Projection = Matrix.CreateOrthographicOffCenter(0, device.Viewport.Width, device.Viewport.Height, 0, -1, 1);

            device.BlendState = BlendState.AlphaBlend;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in Effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.SamplerStates[0] = sampler;
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, Vertices, 0, Vertices.Length, Indices, 0, Indices.Length / 3);
            }
        }
        finally
        {
            b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
        }
    }

    /// <summary>Get a color drifting between violet and a sickly green.</summary>
    private static Color GetTint(Vector2 point, double seconds, float strength)
    {
        float drift = 0.5f + 0.5f * MathF.Sin((float)seconds * 0.6f + point.X * 3 + point.Y * 2);
        Color tint = Color.Lerp(new Color(190, 150, 255), new Color(150, 240, 190), drift);
        return Color.Lerp(Color.White, tint, Math.Min(1, strength * 0.75f));
    }

    private static short[] CreateIndices()
    {
        List<short> indices = new();
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
            {
                int topLeft = row * (Columns + 1) + column, bottomLeft = topLeft + Columns + 1;
                foreach (int index in new[] { topLeft, topLeft + 1, bottomLeft, bottomLeft, topLeft + 1, bottomLeft + 1 })
                    indices.Add((short)index);
            }
        }
        return indices.ToArray();
    }
}
