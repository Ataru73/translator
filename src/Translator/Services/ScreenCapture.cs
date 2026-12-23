using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Translator.Services;

/// <summary>Immagine BGRA a 32 bit, senza padding tra le righe.</summary>
public sealed record CapturedImage(byte[] Pixels, int Width, int Height);

public static class ScreenCapture
{
    /// <summary>Cattura un'area dello schermo, ingrandendola se è piccola: l'OCR legge meglio.</summary>
    public static CapturedImage Capture(ScreenRect r, int maxDimension)
    {
        using var raw = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(raw))
            g.CopyFromScreen(r.X, r.Y, 0, 0, raw.Size);
        return Prepare(raw, maxDimension);
    }

    public static CapturedImage Prepare(Bitmap source, int maxDimension)
    {
        var longest = Math.Max(source.Width, source.Height);
        var scale = Math.Min(longest <= 1600 ? 2.0 : 1.0, (double)maxDimension / longest);
        var width = Math.Max(1, (int)(source.Width * scale));
        var height = Math.Max(1, (int)(source.Height * scale));

        using var scaled = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, width, height);
        }

        var data = scaled.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var pixels = new byte[width * height * 4];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return new CapturedImage(pixels, width, height);
        }
        finally { scaled.UnlockBits(data); }
    }
}
