using SkiaSharp;

namespace DocQa.Worker;

public static class Pictures
{
    private const int MaxSide = 1400;
    private const long MaxPixels = 40_000_000;   // a tiny file can claim to be a gigantic picture

    /// <summary>Draws the picture again as a JPEG on white, or returns null if it is too small or unreadable.</summary>
    public static byte[]? Redraw(byte[] original, int minWidth, int minHeight)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(original));
        if (codec is null || codec.Info.Width < minWidth || codec.Info.Height < minHeight
            || (long)codec.Info.Width * codec.Info.Height > MaxPixels)
            return null;

        using var bitmap = SKBitmap.Decode(codec);
        return bitmap is null ? null : ToJpeg(bitmap, new SKRectI(0, 0, bitmap.Width, bitmap.Height));
    }

    public static byte[] ToJpeg(SKBitmap source, SKRectI area)
    {
        var scale = Math.Min(1f, (float)MaxSide / Math.Max(area.Width, area.Height));
        var target = new SKRect(0, 0, Math.Max(1, area.Width * scale), Math.Max(1, area.Height * scale));

        using var surface = SKSurface.Create(new SKImageInfo((int)target.Width, (int)target.Height));
        surface.Canvas.Clear(SKColors.White);   // JPEG has no transparency
        using var image = SKImage.FromBitmap(source);
        surface.Canvas.DrawImage(image, area, target, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var drawn = surface.Snapshot();
        using var jpeg = drawn.Encode(SKEncodedImageFormat.Jpeg, 88);
        return jpeg.ToArray();
    }
}
