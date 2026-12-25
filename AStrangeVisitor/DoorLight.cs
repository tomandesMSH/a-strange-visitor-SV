namespace AStrangeVisitor;

/// <summary>Turns the cozy, well-lit door images into the middle of the night.</summary>
internal static class DoorLight
{
    /// <summary>Darken an image in place: the lamp light turns cold, and everything away from the doorway sinks into black.</summary>
    /// <param name="pixels">The image as RGBA bytes.</param>
    public static void Darken(byte[] pixels, int width, int height)
    {
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            float red = pixels[i] / 255f, green = pixels[i + 1] / 255f, blue = pixels[i + 2] / 255f;
            float light = red * 0.3f + green * 0.6f + blue * 0.1f;

            // distance from the middle of the doorway, in visible steps like the light in the hall
            float x = (i / 4 % width + 0.5f) / width - 0.5f, y = (i / 4 / width + 0.5f) / height - 0.52f;
            float distance = Math.Clamp((MathF.Sqrt(x * x * 5.5f + y * y * 1.3f) - 0.26f) / 0.95f, 0, 1);
            float shade = 1 - MathF.Floor(distance * 10) / 10;

            // bright spots keep more of their light, so the cat still stands out against the hall
            float exposure = (0.55f + 0.3f * light) * shade * shade;
            pixels[i] = ToByte((red * 0.45f + light * 0.35f) * exposure);
            pixels[i + 1] = ToByte((green * 0.55f + light * 0.42f) * exposure);
            pixels[i + 2] = ToByte((blue * 0.6f + light * 0.5f) * exposure);
        }
    }

    private static byte ToByte(float value)
    {
        return (byte)Math.Clamp(value * 255, 0, 255);
    }
}
